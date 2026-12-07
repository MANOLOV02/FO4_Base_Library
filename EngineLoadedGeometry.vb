Option Strict On
Option Explicit On

Imports OpenTK.Mathematics
Imports NiflySharp
Imports SysNumerics = System.Numerics
Imports NiflySharp.Blocks

''' <summary>THE GEOMETRY THE ENGINE HAS AFTER LOADING A NIF, BOTH GAMES (Ola SSE S6, paso 3.5b, rondas 6-10 - rv-52, rv-55, rv-58, rv-59 - and the
''' adenda of paso V, V10): the one owner of a BSGeometry as each game's model loader leaves it and the only place that applies the load rule of
''' its model sphere. Neutral: the game that loaded the NIF is NifSceneVisibility.TracedEngine(nif) (the one owner of P-r2-2, "por archivo"),
''' never the caller's; the Fallout 4 branch does not call SseLoaderLaw (a NIF of stream 130 never converts). Its readers: NifSceneVisibility's
''' C-NAN (BoundCull), the world radius and bound of a geometry (GeometryWorldRadius / GeometryBound, ExactGeometrySphere's two BSGeometry
''' callers), Fallout 4's actor list (Fo4ActorListCull), Fallout 4's BoundOf, fade list and frame leaf, Skyrim SE's geometry leaf, and
''' EngineWorldBound's unskinned world sphere and Fallout 4 layer of its own palette.
''' <para>Rules: (i) no memo - computed at each call; ComputeFromData runs only for a converted shape without skin (the corpus' largest of 2.544
''' vertices). (ii) Wardrobe Manager: it reads the NiTriShapeData's arrays in memory, the ones saving writes; without a memo there is nothing to
''' invalidate. (iii) Threads: a pure function of the NIF's data, without shared state; its readers call it on their own thread.</para></summary>
Friend Module EngineLoadedGeometry

    ''' <summary>One BSGeometry as the loader left it.</summary>
    Friend Structure LoadedGeometry
        ''' <summary>The object of the file: its flags are the converted shape's (0x140EE0D70, 0x14101BB18..BB1E); its local the one the load
        ''' leaves (ResetsSkinnedLocal: the identity for a Fallout 4 geometry whose skin the link resolves; else the file's, or the converted
        ''' shape's).</summary>
        Public ReadOnly Obj As NiAVObject
        ''' <summary>Skyrim SE's loader built it (SseLoaderLaw.LoaderBuiltGeometry: converted, or an emitter's NiTriStrips rebuilt).</summary>
        Public ReadOnly Converted As Boolean
        ''' <summary>Its skin (the converted shape keeps the old one's, 0x14101BB24..BB40).</summary>
        Public ReadOnly HasSkin As Boolean
        ''' <summary>The NiAVObject flags (copied whole to a converted shape, dword [+0xF4], 0x14101BB18..BB1E).</summary>
        Public ReadOnly Flags As UInteger
        ''' <summary>THE MODEL SPHERE AS LOADED. Nothing when the loader does not give one the readers may read: a converted shape with a
        ''' skin (its world bound comes from the bones - SSE 0x140EFC870 -&gt; 0x140F09CB0, the app's EngineWorldBound.SkinnedBound - and no
        ''' reader of the app reads the model sphere of a skinned shape; the engine's is written in the remarks of Of), or a converted shape
        ''' whose sphere depends on a load the host did not give (Of's <c>sseDynamicLoad</c> Nothing where the two loads differ) or on a vertex
        ''' array the data does not have.</summary>
        Public ReadOnly Sphere As EngineWorldBound.Sphere?
        ''' <summary>The load rule set the file's sphere to centre 0 radius 0 (Skyrim SE's BSGeometry::LoadBinary with a NaN, the C-NAN
        ''' notice: NifSceneVisibility.LoadedSphere).</summary>
        Public ReadOnly LoadedNaN As Boolean
        ''' <summary>The file's BSTriShape (the rule of LoadedSphere applied), not a geometry the loader built.</summary>
        Public ReadOnly FromFile As Boolean
        Friend Sub New(obj As NiAVObject, converted As Boolean, hasSkin As Boolean, sphere As EngineWorldBound.Sphere?, loadedNaN As Boolean, fromFile As Boolean)
            Me.Obj = obj : Me.Converted = converted : Me.HasSkin = hasSkin : Me.Flags = obj.Flags_ui
            Me.Sphere = sphere : Me.LoadedNaN = loadedNaN : Me.FromFile = fromFile
        End Sub
    End Structure

    ''' <summary>THE BSGEOMETRY <paramref name="obj"/> IS AFTER THE LOAD OF <paramref name="nif"/>, by its game (TracedEngine):
    ''' <list type="bullet">
    ''' <item>Skyrim SE: the file's BSTriShape (and its subclasses) with LoadBinary's rule (a NaN in any of the four floats: centre 0 radius 0,
    ''' 0x140EFC18B..21A); or a geometry the loader built (SseLoaderLaw.LoaderBuiltGeometry) with the sphere of its site (V10 b, the adenda's
    ''' five sites, below); any other object Nothing (a node, the old geometry the loader leaves, one it took out of its node, one the game
    ''' crashes on).</item>
    ''' <item>Fallout 4: the file's BSTriShape, LoadBinary keeping the file's sphere (0x1416D4EA0); any other Nothing.</item>
    ''' <item>No game traced (P-r2-2: "no law is applied"): the file's BSTriShape with its sphere as it is, no load rule.</item>
    ''' </list>
    ''' The sphere of a geometry Skyrim SE's loader built, by its site (NiBound::ComputeFromData = SseLoaderLaw.ComputeFromData over the old
    ''' data's vertices [data+0x28] and its count word [data+0x10]; without it the BSGeometry ctor's, centre NiPoint3::ZERO radius 0,
    ''' 0x140EFC4DD..C50F):
    ''' <list type="bullet">
    ''' <item>a mesh of a NiPSysMeshEmitter of the NIF (SseLoaderLaw.EmitterMeshes): recomputed always after the converter (0x14101B83F);</item>
    ''' <item>a BSSegmentedTriShape without skin -&gt; BSSubIndexTriShape (0x141018210): always (0x1410184BB);</item>
    ''' <item>without skin, static load (byte [args+9] = 0, 0x141017BB0): only with vertices and triangles (count word [data+0x10] != 0 and word
    ''' [data+0x68] != 0, 0x141017BDD..BE8; 0x141017E62), else the ctor's;</item>
    ''' <item>without skin, dynamic load ([args+9] = 1, 0x141017EE0): only when the vertex pointer is not null (0x1410181B9; 0x1410181CA), else the
    ''' ctor's;</item>
    ''' <item>with skin: dynamic, computed (0x140EFD7C0 -&gt; 0x140EFD8AB, the count word [shape+0x15A] = the vertices'); static, the ctor's
    ''' (0x14101B29A..2E2). The view gives Nothing for a skinned one (LoadedGeometry.Sphere).</item>
    ''' </list>
    ''' <paramref name="sseDynamicLoad"/> = the byte [args+9] of the load (GameAttachLaw.SseDynamicLoadOf: the FaceGen head and a head part 1, a
    ''' worn piece the host's IRenderableShape.EngineDynamicLoad, a loose NIF the world's 0); it decides only an unskinned shape with vertices
    ''' and no triangle. Nothing there (the host did not say) leaves the sphere undecided. A vertex count without the vertex array: every site
    ''' above that computes the sphere with it is a branch the game crashes on (SseLoaderLaw.VertexCountWithoutArrayCrashes, its one owner: an
    ''' emitter's mesh, a BSSegmentedTriShape without skin, the static load with triangles, the dynamic load) - no sphere (Nothing); the static load
    ''' with no triangle keeps the ctor's.</summary>
    Friend Function [Of](obj As NiAVObject, nif As NifFile, sseDynamicLoad As Boolean?) As LoadedGeometry?
        If obj Is Nothing OrElse nif Is Nothing Then Return Nothing
        Dim engine = NifSceneVisibility.TracedEngine(nif)
        Dim tri = TryCast(obj, BSTriShape)
        If tri IsNot Nothing Then
            Dim b = tri.Bounds
            If Not engine.HasValue Then
                Return New LoadedGeometry(obj, False, HasSkinOf(tri), New EngineWorldBound.Sphere(New Vector3(b.Center.X, b.Center.Y, b.Center.Z), b.Radius), False, True)
            End If
            Dim s = NifSceneVisibility.LoadedSphere(b.Center, b.Radius, engine.Value)
            Return New LoadedGeometry(obj, False, HasSkinOf(tri), New EngineWorldBound.Sphere(s.Center, s.Radius), s.NaN, True)
        End If
        If Not engine.HasValue OrElse Not engine.Value Then Return Nothing
        Dim forma = SseLoaderLaw.LoadedFormOf(obj, nif)
        If forma <> SseLoaderLaw.LoadedForm.Converted AndAlso forma <> SseLoaderLaw.LoadedForm.EmitterMeshRebuilt Then Return Nothing
        Dim shape = DirectCast(obj, INiShape)
        Dim conPiel = HasSkinOf(shape)
        If conPiel Then Return New LoadedGeometry(obj, True, True, Nothing, False, False)
        Return New LoadedGeometry(obj, True, False, ConvertedSphere(obj, nif, forma, sseDynamicLoad), False, False)
    End Function

    ''' <summary>The model sphere of an unskinned geometry Skyrim SE's loader built (Of's sites).</summary>
    Private Function ConvertedSphere(obj As NiAVObject, nif As NifFile, forma As SseLoaderLaw.LoadedForm, sseDynamicLoad As Boolean?) As EngineWorldBound.Sphere?
        Dim g = DirectCast(obj, NiGeometry)
        Dim data = TryCast(nif.GetBlock(g.DataRef), NiGeometryData)
        If data Is Nothing Then Return Nothing
        Dim n = CInt(data.NumVertices)
        Dim puntero = data.HasVertices AndAlso data.Vertices IsNot Nothing                   ' [data+0x28] not null
        Dim arregloCompleto = puntero AndAlso data.Vertices.Count >= n
        Dim tris = data.NumTriangles                                                            ' word [data+0x68]
        Dim calcula = Function() As EngineWorldBound.Sphere?
                          If n > 0 AndAlso Not arregloCompleto Then Return Nothing             ' a count without its array: a crash (VertexCountWithoutArrayCrashes)
                          Dim c = SseLoaderLaw.ComputeFromData(If(data.Vertices, New List(Of SysNumerics.Vector3)()), n)
                          Return New EngineWorldBound.Sphere(New Vector3(c.Center.X, c.Center.Y, c.Center.Z), c.Radius)
                      End Function
        Dim ctor As EngineWorldBound.Sphere? = New EngineWorldBound.Sphere(Vector3.Zero, 0.0F)
        ' always recomputed: an emitter's mesh (0x14101B83F) and a BSSegmentedTriShape without skin -> BSSubIndexTriShape (0x1410184BB)
        If forma = SseLoaderLaw.LoadedForm.EmitterMeshRebuilt OrElse SseLoaderLaw.EmitterMeshes(nif).Contains(obj) Then Return calcula()
        If TypeOf obj Is BSSegmentedTriShape Then Return calcula()
        Dim estatica = If(n <> 0 AndAlso tris <> 0, calcula(), ctor)                          ' 0x141017BDD..BE8, 0x141017E62
        Dim dinamica = If(puntero, calcula(), ctor)                                            ' 0x1410181B9, 0x1410181CA
        If sseDynamicLoad.HasValue Then Return If(sseDynamicLoad.Value, dinamica, estatica)
        If Igual(estatica, dinamica) Then Return estatica
        Return Nothing                                                                         ' the load decides it and the host did not give it
    End Function

    Private Function Igual(a As EngineWorldBound.Sphere?, b As EngineWorldBound.Sphere?) As Boolean
        If a.HasValue <> b.HasValue Then Return False
        If Not a.HasValue Then Return True
        Dim x = a.Value, y = b.Value
        Return Bits(x.Center.X) = Bits(y.Center.X) AndAlso Bits(x.Center.Y) = Bits(y.Center.Y) AndAlso Bits(x.Center.Z) = Bits(y.Center.Z) AndAlso
               Bits(x.Radius) = Bits(y.Radius)
    End Function

    Private Function Bits(f As Single) As Integer
        Return BitConverter.SingleToInt32Bits(f)
    End Function

    ''' <summary>THE LOCAL THE LOAD LEAVES ON A GEOMETRY WITH A SKIN (C:\RE-Tooling\docs\sombras\cait_crucifijo\ley_bound_skinned.md): True
    ''' when the engine's local of <paramref name="o"/> is the identity, not the file's - the one owner of "the engine's local" against "the
    ''' file's local" of a skinned geometry, by the game of the NIF (TracedEngine).
    ''' <list type="bullet">
    ''' <item>Fallout 4: BSGeometry::LinkObject 0x1416D4F10 (BSTriShape's slot 28 0x1416DA320 is a jmp to it; BSSubIndexTriShape's
    ''' 0x1417E6350 calls 0x1416DA320), for a stream of BS version &gt;= 0x70 (0x1416D4F32), calls SetSkinInstance 0x1416D5A70
    ''' (0x1416D4F3E) with the block's skin link; a non-null skin (0x1416D5AAF) has it write the local := the identity (0x1416D5AB9..5B09:
    ''' rows +0x30/+0x40/+0x50, translation +0x60..68, scale +0x6C from [0x143448460..49C], the identity the static init 0x140184FD0
    ''' writes). ProcessClone 0x1416D5780 calls it too (0x1416D5862 / 0x1416D58AB): a clone of the model (F4EE's layer, the connect point's
    ''' re-skin 0x141870A42) keeps the identity. A link that resolves to nothing leaves [geo+0x140] null and the file's local. A Fallout 4
    ''' NIF is BS version 130..139 (NiVersion.IsFO4).</item>
    ''' <item>Skyrim SE: LinkObject 0x140EFC290 (BSTriShape 0x140EF1E30, BSSubIndexTriShape 0x140FF6310) and ProcessClone 0x140EFC9F0 store
    ''' the skin at [geo+0x130] with no write of the local: the file's (or the converted shape's) stays.</item>
    ''' <item>No game traced (P-r2-2): no law.</item>
    ''' </list>
    ''' Its readers: NodeRestLayer.BaseLocal (every drawn chain: DrawnGlobal / DrawnLocal / ShapeGlobalTransform / LayerPlacementOf /
    ''' ConnectPointBaseLocal / ConnectPointRemountedWorld / WholeMountBind) and NodeRestLayer.FileGlobal (the unmounted world of
    ''' EngineWorldBound), and SkinningHelper.MountedShapeWorld - in every host (NPC Manager, Wardrobe Manager, Nif Explorer, a loose piece
    ''' too: user decision rv-68 of 5-dic-2026); never the paths that edit, save or build the NIF (they read the file's local).</summary>
    Friend Function ResetsSkinnedLocal(o As NiAVObject, nif As NifFile) As Boolean
        Dim sh = TryCast(o, INiShape)
        If sh Is Nothing OrElse nif Is Nothing OrElse Not HasSkinOf(sh) Then Return False
        If nif.GetBlock(sh.SkinInstanceRef) Is Nothing Then Return False                    ' the link resolves to null: no skin, no write
        Dim engine = NifSceneVisibility.TracedEngine(nif)
        If Not engine.HasValue OrElse engine.Value Then Return False
#If DEBUG Then
        ' ParityGate fo4-attach-law [skin-local] / OclusionRenderGate [cait] directed mutant: the file's local kept (the law before cait_crucifijo)
        If Fo4GBufferConstants.GateMutantOn("sk-file-local") Then Return False
#End If
        Return True
    End Function

    Private Function HasSkinOf(s As INiShape) As Boolean
        Return s.SkinInstanceRef IsNot Nothing AndAlso Not s.SkinInstanceRef.IsEmpty()
    End Function

End Module

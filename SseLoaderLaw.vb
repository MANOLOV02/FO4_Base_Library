Option Strict On
Option Explicit On

Imports System.Numerics
Imports NiflySharp
Imports NiflySharp.Blocks

''' <summary>THE LAW OF SKYRIM SE'S MODEL LOADER ON THE OBJECTS OF A NIF (Ola SSE S6, paso 3.5b, rondas 5-10; adenda del paso V, V10, P-V-1, P-V-2):
''' the one owner of what the loader leaves of each object, of the two class slots the laws of Skyrim SE and skee read
''' (GetAsBSGeometry vt+0x38, GetAsNiGeometry vt+0x68) and of NiBound::ComputeFromData. Nothing else lives here.
''' <para>The loader (BSModelDB's reader 0x140FC86E0, which after reading always calls BSShaderResourceManager vfunc +0x60 -&gt; 0x1410194E0
''' -&gt; 0x14101B9E0) walks a NIF of stream 72..100 (0x140EE5E3C / 0x140EE5E54: the window of the whole NiStream) child by child
''' (0x14101BA44..BA81): a child whose vt+0x18 (GetAsNiNode) is not null is walked (0x14101BA74); otherwise one whose vt+0x68 (GetAsNiGeometry)
''' is not null goes to the converter 0x14101B070, then to 0x14101B640 (the meshes of a NiPSysMeshEmitter). A node never reaches the
''' converter. The converter takes the object only when its slot 15 (vt+0x78, AsNiTriShape) returns it (0x14101B09E..0A7): NiTriShape, its
''' subclass BSSegmentedTriShape (a NiTriShape in NiflySharp too) and BSLODTriShape; NiTriStrips returns 0. The converted shape keeps the old
''' one's local, world and previous world (0x140EE0D70 called at 0x14101BAB8, +0x48..+0xE3), name, collision object, flags (0x14101BB18..BB1E),
''' skin (0x14101BB24..BB40) and index in its parent (0x14101BB94); not its controller chain nor its extra data (S6 V10 c). Sources: the
''' verifier's verdict RE-Tooling docs\s6\impl\verif\veredicto_V.md (V10 a-e and «V10 (b) y (a) - cierre»), out\v10*.txt next to it.</para></summary>
Friend Module SseLoaderLaw

    ''' <summary>What the loader leaves of an object of the NIF (LoadedFormOf).</summary>
    Friend Enum LoadedForm
        ''' <summary>Not touched by the loader (a node, a BSGeometry of the file, any object outside the window): the file's class.</summary>
        AsFile
        ''' <summary>The converter 0x14101B070 replaced it (Converts): a BSTriShape (static load, 0x141017BB0), a BSDynamicTriShape (dynamic
        ''' load, 0x141017EE0) or, a BSSegmentedTriShape without skin, a BSSubIndexTriShape (0x141018210, vtable 0x141A70F88). The three are
        ''' the Geometry row of NifSceneVisibility.SseClassTable (slot 44 0x140EFC6E0, slot 47 0x140EFC810, vt+0x28 null; V10 d).</summary>
        Converted
        ''' <summary>A NiTriStrips that is a mesh of a NiPSysMeshEmitter of the NIF: the converter returns 0 for it (0x14101B0A7 -&gt;
        ''' 0x14101B615) and 0x14101B640 builds a new BSTriShape in its place (0x14101B7E6..81A) - the Geometry row too.</summary>
        EmitterMeshRebuilt
        ''' <summary>P-V-1 (user decision of 4-dec-2026, "como el juego"): a NiTriStrips that is not an emitter mesh: the converter returns 0,
        ''' 0x14101B640 returns 0 (0x14101B66E -&gt; 0x14101B87D), the walk skips the copies (0x14101BAAC) and calls SetAt(i, null)
        ''' (0x14101BB89..B94): its parent's child is null and the object is released. It is not in the scene.</summary>
        RemovedFromItsNode
        ''' <summary>P-V-2 (user decision of 4-dec-2026; S6 audit r1 au-07, user decision of 5-dec-2026): a NiTriShape / BSLODTriShape whose
        ''' Data link is empty (-1). NiGeometry's LinkObject (0x140F0ABB0, reached from NiTriShape's 0x140F17BA0 -&gt; 0x140F1F380) stores the
        ''' link in [geom+0x120] with no class test (0x140F0ABCD..ABEC; 0x140EE5390 gives 0 for -1) and at once reads the data's bound
        ''' (0x140F0AC0A -&gt; 0x140EDBD10), with data = 0 the address 0x18 (0x140EDBD16): the game crashes loading the model, before the
        ''' converter (RE-Tooling docs\s6\impl\re\out\au07_re.txt). Audit r2 au-13 (4) (user decision of 5-dec-2026, "igual que -1"): a link
        ''' to no block of the file too - 0x140EE5390 tests only -1 and reads [[stream+0x220] + 8 i] with no test of the index against the
        ''' array's count (+0x228; 0x140EE53D0..53D7, RE-Tooling docs\s6\impl\re\out\au13_re.txt), and the bound read follows through what it
        ''' gives.</summary>
        CrashesTheGame
        ''' <summary>S6 audit r1 au-07 / r2 au-13 (3) (user decisions of 5-dec-2026): a NiTriShape / BSLODTriShape whose Data is a block of
        ''' another class than NiTriShapeData, but for the two NiTriStripsData cases that are Converted (with skin; with no triangle).
        ''' The converter tests no class of the data (its one test is the geometry's vt+0x78, 0x14101B09E) and each branch without skin
        ''' (static 0x141017BB0, dynamic 0x141017EE0, segmented 0x141018210) copies 6T bytes of triangles from [data+0x78] (0x14100B770 /
        ''' 0x14100C2F0, memcpy_s at 0x14100B8C3 / 0x14100C40F), which in a NiTriStripsData (0x88 bytes, 0x140F18962) is the array of its S
        ''' strip lengths, 2S bytes (0x140F185C6..5D4), null with S = 0 (memcpy_s's invalid-parameter call): the BSTriShape's indices are not
        ''' the file's triangles - the result is undefined; a block of any other class is read as a NiGeometryData of another layout
        ''' (0x14101B1A1..B1FB). RE-Tooling docs\s6\impl\re\out\au07_re.txt. The converter built the shape (LoaderBuiltGeometry); it is not
        ''' drawn in any view, with its notice (RenderableMesh.GeometryUndefinedReason) - but for the one the static load leaves empty
        ''' (LoadedWithoutTriangles).</summary>
        UndefinedIndices
    End Enum

    ''' <summary>The stream window the NiStream loads (0x140EE5E3C / 0x140EE5E54: 72..100; outside it the load fails, codes 3 / 4). Every
    ''' NIF the loader opens goes through its walk (V10, finding 3).</summary>
    Friend Function InLoaderWindow(nif As NifFile) As Boolean
        Dim bsver = nif?.Header?.Version?.StreamVersion
        Return bsver.HasValue AndAlso bsver.Value >= 72UI AndAlso bsver.Value <= 100UI
    End Function

    ''' <summary>The stream window Fallout 4's NiStream loads (0x1416DEF94 / 0x1416DEFAC: 72..130; outside it the load fails): the same question of the other
    ''' engine, beside this one (NifSceneVisibility.OutOfTheActorsGroup).</summary>
    Friend Function InFallout4LoaderWindow(nif As NifFile) As Boolean
        Dim bsver = nif?.Header?.Version?.StreamVersion
        Return bsver.HasValue AndAlso bsver.Value >= 72UI AndAlso bsver.Value <= 130UI
    End Function

    ''' <summary>The converter's class test: its slot 15 (vt+0x78, AsNiTriShape) returns the object (0x14101B09E..0A7) - NiTriShape (and
    ''' BSSegmentedTriShape, its subclass in NiflySharp as in the exe) and BSLODTriShape; NiTriStrips returns 0.</summary>
    Private Function ConverterTakes(o As NiObject) As Boolean
        Return TypeOf o Is NiTriShape OrElse TypeOf o Is BSLODTriShape
    End Function

    ''' <summary>The data block a converter-taken shape links (NiTriShapeData when present): the file's Data reference resolved.</summary>
    Private Function DataOf(o As NiObject, nif As NifFile) As NiGeometryData
        Dim g = TryCast(o, NiGeometry)
        If g Is Nothing OrElse g.DataRef Is Nothing OrElse g.DataRef.IsEmpty() Then Return Nothing
        Return TryCast(nif.GetBlock(g.DataRef), NiGeometryData)
    End Function

    ''' <summary>The block a geometry's Data link names, of any class (NiGeometry's LinkObject 0x140F0ABB0 stores it with no class test,
    ''' 0x140F0ABCD..ABEC); Nothing for an empty link (-1, 0x140EE5390 gives 0) or a link to no block of the file (0x140EE53D0..53D7: no
    ''' test against the array's count, out\au13_re.txt; audit r2 au-13 (4), user decision of 5-dec-2026: as -1, LoadedForm.CrashesTheGame).</summary>
    Private Function DataBlockOf(o As NiObject, nif As NifFile) As NiObject
        Dim g = TryCast(o, NiGeometry)
        If g Is Nothing OrElse g.DataRef Is Nothing OrElse g.DataRef.IsEmpty() Then Return Nothing
        Dim i = g.DataRef.Index
        Return If(i >= 0 AndAlso i < nif.Blocks.Count, TryCast(nif.Blocks(i), NiObject), Nothing)
    End Function

    ''' <summary>DOES THE CONVERTER 0x14101B070 REPLACE THIS GEOMETRY WITH ITS OWN TRIANGLES (P3, re_vertices.md 3; the law moved here from
    ''' NiTriShapeGeometry.EngineConvertsToBSTriShape, which calls it with its signature): the loader's law gives Converted (LoadedFormOf, one
    ''' answer since audit r2 au-13) - a NIF in the loader's window, a class the converter takes and a Data it reads as a NiGeometryData: a
    ''' NiTriShapeData, or a NiTriStripsData with skin (its triangles the skin's partitions) or with no triangle. Without a Data the game
    ''' crashes (CrashesTheGame, P-V-2); another data class is UndefinedIndices. The packer of v83 shapes (EngineVertexPacker, Render's
    ''' PackV83) and the skin / index / eye readers of NiTriShapeGeometry read the converted geometry through it.</summary>
    Friend Function Converts(shape As NiObject, nif As NifFile) As Boolean
        If shape Is Nothing OrElse nif Is Nothing Then Return False
        Return LoadedFormByLaw(shape, nif) = LoadedForm.Converted
    End Function

    ''' <summary>WHAT THE LOADER LEAVES OF <paramref name="o"/> (the one seat of the loader's law; GetAsBSGeometry, NifSceneVisibility.SseClassOf,
    ''' EngineLoadedGeometry and the draw gate of RenderableMesh read it). Outside the window, or a class the walk does not convert: AsFile.</summary>
    Friend Function LoadedFormOf(o As NiObject, nif As NifFile) As LoadedForm
        If o Is Nothing OrElse nif Is Nothing Then Return LoadedForm.AsFile
#If DEBUG Then
        ' ParityGate sse-loader-class (G6) directed mutant: the file's class everywhere (the law before S6 3.5b). It dies in (a), (c) and (e).
        If Fo4GBufferConstants.GateMutantOn("sse-loader-file-class") Then Return LoadedForm.AsFile
#End If
        Return LoadedFormByLaw(o, nif)
    End Function

    ''' <summary>LoadedFormOf's law (Converts reads it too, without the gate's mutant).</summary>
    Private Function LoadedFormByLaw(o As NiObject, nif As NifFile) As LoadedForm
        If Not InLoaderWindow(nif) Then Return LoadedForm.AsFile
        If ConverterTakes(o) Then
            Dim data = DataBlockOf(o, nif)
            If data Is Nothing Then Return LoadedForm.CrashesTheGame                                  ' -1 or no block: the bound read (0x140EDBD16)
            If TypeOf data Is NiTriShapeData Then Return LoadedForm.Converted
            ' a NiTriStripsData (the only other data class the NiStream's factory builds, au07_re.txt; audit r2 au-13, user decision of
            ' 5-dec-2026, each case as the game): (1) with skin the converter 0x14101AB30 reads only the base class's fields (0x14101AB4D..ABD2,
            ' [data+0x58] 0x14101ADF2..AE0F) and takes the triangles from the skin's partitions (0x14101AFE0..B00B -> 0x14100BAC0; it reads no
            ' [data+0x78] and calls no 0x140F17860) - Converted, drawn with them (NiTriShapeGeometry.EngineV83Indices); (2) without skin and with
            ' no triangle (word [data+0x68] = 0) every branch copies none (the static test 0x141017BDD..BE8, the dynamic and the segmented copy
            ' 3T = 0 entries) - Converted, an empty BSTriShape (LoadedWithoutTriangles); (3) without skin with triangles - UndefinedIndices
            Dim strips = TryCast(data, NiTriStripsData)
            If strips IsNot Nothing Then Return If(Not EngineSkinLaw.HasSkin(nif, TryCast(o, INiShape)) AndAlso strips.NumTriangles <> 0, LoadedForm.UndefinedIndices, LoadedForm.Converted)
            ' (3) a block of any other class: the link stores it with no class test (0x140F0ABCD..ABEC) and every branch reads the NiGeometryData
            ' fields (+0x10, +0x28, +0x30, +0x38, +0x40, word +0x16, 0x14101B1A1..B1FB) from an object of another layout - undefined
            Return LoadedForm.UndefinedIndices
        End If
        If TypeOf o Is NiTriStrips Then
            Return If(EmitterMeshes(nif).Contains(o), LoadedForm.EmitterMeshRebuilt, LoadedForm.RemovedFromItsNode)
        End If
        Return LoadedForm.AsFile
    End Function

    ''' <summary>S6 audit r2 au-13 (2) (user decision of 5-dec-2026, "sin triángulos -&gt; no se dibuja (vacía)"): DOES SKYRIM SE'S CONVERTER
    ''' BUILD <paramref name="o"/> WITH NO TRIANGLE WHILE ITS FILE DATA DRAWS SOME - a NiTriShape / BSLODTriShape without skin whose Data is a
    ''' NiTriStripsData (the app reads its strips, NiTriShapeGeometry.GetTriangles; a NiTriShapeData's list is already the count's). Each
    ''' branch without skin: the static one (byte [args+9] = 0, not segmented) builds an empty BSTriShape when V = 0 or T = 0 (word
    ''' [data+0x10] / [data+0x68], 0x141017BDD..BE8 -&gt; 0x141017E69); the dynamic one (0x141017EE0) and the segmented one (0x141018210) test
    ''' neither and copy 3T entries - empty only with T = 0 (with T &gt; 0 they are UndefinedIndices'). True / False as the branch; Nothing when
    ''' only the load decides it (V = 0, T &gt; 0, not segmented) and <paramref name="sseDynamicLoad"/> is Nothing (the host did not say).
    ''' Not drawn, no notice (RenderableMesh.GeometryLoadNotDrawn).</summary>
    Friend Function LoadedWithoutTriangles(o As NiObject, nif As NifFile, sseDynamicLoad As Boolean?) As Boolean?
        Dim forma = LoadedFormOf(o, nif)
        If forma <> LoadedForm.Converted AndAlso forma <> LoadedForm.UndefinedIndices Then Return False
        If EngineSkinLaw.HasSkin(nif, TryCast(o, INiShape)) Then Return False
        Dim strips = TryCast(DataBlockOf(o, nif), NiTriStripsData)
        If strips Is Nothing Then Return False
        If strips.NumTriangles = 0 Then Return True
        If strips.NumVertices <> 0 OrElse TypeOf o Is BSSegmentedTriShape Then Return False
        If sseDynamicLoad.HasValue Then Return Not sseDynamicLoad.Value                          ' V = 0, T > 0: empty only in the static load
        Return Nothing
    End Function

    ''' <summary>S6 (parada B of group 5, coordinator 5-dec-2026, P-V-2 "only if the crash is traced whole"): DOES THE GAME CRASH LOADING <paramref name="o"/>
    ''' WHEN ITS NiGeometryData COUNTS VERTICES WITHOUT ITS ARRAY (Num Vertices &gt; 0, Has Vertices 0). The ctor leaves [data+0x28] null
    ''' (0x140EFB97B, NiGeometryData 0x140EFB920 by NiTriShapeData 0x140F177F0), LoadBinary skips the allocation (0x140EF9DCF..DD3) and the converter
    ''' 0x14101B070 reads the null pointer (0x14101B1A8) with the file's count word [data+0x10]; each of its branches
    ''' (RE-Tooling docs\s6\impl\re\out\g6_vnulos_*.txt):
    ''' <list type="bullet">
    ''' <item>the vertex packer 0x141015CA0 tests the pointer (0x141015D16, 0x141016078): no read;</item>
    ''' <item>ComputeFromData 0x140EFE640 with a count &gt; 0 reads [r8] (0x140EFE693): a crash - an emitter's mesh (0x14101B83F, its rdi =
    ''' [data+0x28] 0x14101B727), a BSSegmentedTriShape without skin (0x1410184BB), a static one without skin with triangles (word [data+0x68] != 0,
    ''' 0x141017BDD..BE8, 0x141017E62);</item>
    ''' <item>the dynamic load (byte [args+9] = 1) copies the positions by 0x140EFD7C0 -&gt; vfunc +0x78 of [0x14331D7C0] (0x1420D9530, vtable
    ''' 0x141B4E7D8: 0x141582470) -&gt; 0x1410193C0, which reads [r8] with no test (0x141019459): a crash, with skin (0x14101B352) or without
    ''' (0x14101B52C);</item>
    ''' <item>a static one without skin and no triangle: an empty BSTriShape (0x141017E69..EB8), no read - no crash;</item>
    ''' <item>a static one with skin: the converter 0x14101AB30 keeps the pointer (0x14101AB6E -&gt; [rsp+0xB8] 0x14101AB7A, back in rsi 0x14101AD8F)
    ''' and hands it only to the packer (0x14101AE9A, 0x14101AEE7), whose reads are behind its test (0x14101605B..60C1 under 0x141016078); its
    ''' other reads of the old data are [data+0x58]'s [+0x20] / [+0x28] (0x14101ADF2..E0F -&gt; 0x140F1C2C0) - its triangles are the skin's
    ''' partitions' (0x14101AFE0..B00B), it reads no [data+0x78] and calls no 0x140F17860 (audit r2 au-13: the calls of 0x14101AB30 and of its
    ''' direct callees listed in RE-Tooling docs\s6\impl\re\out\au13_re.txt; the getter is called only by the unskinned branches, 0x14101B382 /
    ''' 0x14101B492): no read of the array - no crash; the BSTriShape it
    ''' builds has no position in its vertex description (0x141015D16..D1D), as the app's shape has no vertex.</item>
    ''' </list>
    ''' True / False as the branch; Nothing = not this case, or the load (<paramref name="sseDynamicLoad"/> Nothing: the host did not say) is the
    ''' only thing that decides it.</summary>
    Friend Function VertexCountWithoutArrayCrashes(o As NiObject, nif As NifFile, sseDynamicLoad As Boolean?) As Boolean?
        Dim forma = LoadedFormOf(o, nif)
        If forma <> LoadedForm.Converted AndAlso forma <> LoadedForm.EmitterMeshRebuilt Then Return Nothing
        Dim data = TryCast(DataOf(o, nif), NiGeometryData)
        If data Is Nothing OrElse data.NumVertices = 0 OrElse data.HasVertices Then Return Nothing
        If forma = LoadedForm.EmitterMeshRebuilt OrElse EmitterMeshes(nif).Contains(o) Then Return True
        Dim piel = EngineSkinLaw.HasSkin(nif, TryCast(o, INiShape))
        If Not piel AndAlso TypeOf o Is BSSegmentedTriShape Then Return True
        Dim estatica As Boolean? = Not piel AndAlso data.NumTriangles <> 0
        Const dinamica As Boolean = True
        If sseDynamicLoad.HasValue Then Return If(sseDynamicLoad.Value, dinamica, estatica)
        If estatica.HasValue AndAlso estatica.Value = dinamica Then Return estatica
        Return Nothing
    End Function

    ''' <summary>The loader took <paramref name="o"/> out of its node (P-V-1): its parent's child is null (SetAt(i, null), 0x14101BB89..B94) -
    ''' every walk of the loaded scene reads it as the null child it is.</summary>
    Friend Function RemovedByLoader(o As NiObject, nif As NifFile) As Boolean
        Return LoadedFormOf(o, nif) = LoadedForm.RemovedFromItsNode
    End Function

    ''' <summary>A geometry the loader leaves as a BSTriShape it built (LoadedForm Converted, EmitterMeshRebuilt or UndefinedIndices).</summary>
    Friend Function LoaderBuiltGeometry(o As NiObject, nif As NifFile) As Boolean
        Dim f = LoadedFormOf(o, nif)
        Return f = LoadedForm.Converted OrElse f = LoadedForm.EmitterMeshRebuilt OrElse f = LoadedForm.UndefinedIndices
    End Function

    ''' <summary>DO <paramref name="o"/>'S OWN CONTROLLER CHAIN AND ITS EXTRA DATA EXIST AFTER THE LOAD (S6 V10 c; audit r1 au-01) - the one owner
    ''' every reader of the loaded scene asks before it reads an object's own chain ([+0x18]) or its extra data. The walk replaces a geometry the
    ''' loader built (LoaderBuiltGeometry) by the new object, and its copies (0x140EE0D70 at 0x14101BAB8: local, world, previous world; the name
    ''' 0x14101BABD..AC4, the collision object 0x14101BAC9..BB12, the flags 0x14101BB18..BB1E, the skin 0x14101BB24..BB40, the index in the
    ''' parent 0x14101BB89..B94) carry neither the controller chain nor the extra data: the new object has none (veredicto_V.md:287-289). The
    ''' one thing the walk does after them is the root's NiControllerManager's re-hook (0x14101BB61..B83): GetAVObject (slot +0x128,
    ''' 0x140F00A70) and SetAVObject (slot +0x130, 0x140F01190) of NiDefaultAVObjectPalette (vtable 0x141A4AB00) on the manager's [+0xC0],
    ''' the old name mapped to the new object - a palette entry, not a chain (RE-Tooling docs\s6\impl\re\out\au01_re.txt). Every other object
    ''' (a node - never converted, V10 e -, a geometry of the file's class, any object of a Fallout 4 NIF): True. Audit r2 au-17: an object
    ''' the loader takes out of its node (RemovedByLoader, P-V-1: Skyrim SE's SetAt(i, null) SSE 0x14101BB89..B94 releases it) is in no loaded scene - no
    ''' chain, no extra data: False. Corpus (the 28.969 NIFs of Skyrim SE, out\au01_censo_sse.txt): 579 converted shapes, 0 controllers on
    ''' their chains, 4 extra data no law of the app reads; 0 NiTriStrips.</summary>
    Friend Function OwnChainAndExtraAfterLoad(o As NiObject, nif As NifFile) As Boolean
#If DEBUG Then
        ' ParityGate sse-loader-class [l] directed mutant: the converted shape keeps the file's chain and extra data (the law before the audit)
        If Fo4GBufferConstants.GateMutantOn("sse-loader-keeps-chain") Then Return True
#End If
        Return Not LoaderBuiltGeometry(o, nif) AndAlso Not RemovedByLoader(o, nif)
    End Function

    ''' <summary>THE MESHES OF THE NIF'S NiPSysMeshEmitter MODIFIERS, as 0x14101A9E0 lists them before the walk (0x1410195C0): from the root, an
    ''' object whose vt+0x80 (AsNiParticleSystem) is not null contributes the meshes [+0x90] (count word [+0x9A]) of each modifier of its list
    ''' [+0x168] whose RTTI derives from NiPSysMeshEmitter (NiRTTI 0x14331F3F8, 0x14101AA50..AA9E); an object whose vt+0x18 (AsNiNode) is not
    ''' null is walked child by child in order, a null child skipped (0x14101AAD0..AB19). In NiflySharp the system's Modifiers and the
    ''' emitter's EmitterMeshes are those lists. The walk starts at the model's root the loader hands to the shader manager (0x140FC89DC..89DF:
    ''' the kept root or the new node; audit r2 au-18): the objects it hangs, GameAttachLaw.LoaderRootObjects, in order.</summary>
    Friend Function EmitterMeshes(nif As NifFile) As HashSet(Of NiObject)
        Dim r As New HashSet(Of NiObject)(ReferenceEqualityComparer.Instance)
        Dim vistos As New HashSet(Of NiObject)(ReferenceEqualityComparer.Instance)
        Dim pila As New Stack(Of NiObject)
        Dim raices = GameAttachLaw.LoaderRootObjects(nif)
        Dim arbol = NifLinkLaw.Arbol(nif)
        For i = raices.Count - 1 To 0 Step -1                                   ' the stack pops them in the new node's order
            pila.Push(raices(i))
        Next
        While pila.Count > 0
            Dim o = pila.Pop()
            If o Is Nothing OrElse Not vistos.Add(o) Then Continue While
            Dim ps = TryCast(o, NiParticleSystem)
            If ps IsNot Nothing AndAlso ps.Modifiers IsNot Nothing Then
                For Each m In ps.Modifiers.References
                    Dim em = TryCast(nif.GetBlock(m), NiPSysMeshEmitter)
                    If em Is Nothing OrElse em.EmitterMeshes Is Nothing Then Continue For
                    For Each mesh In em.EmitterMeshes.References
                        Dim mo = TryCast(nif.GetBlock(mesh), NiObject)
                        If mo IsNot Nothing Then r.Add(mo)
                    Next
                Next
            End If
            Dim n = TryCast(o, NiNode)
            If n Is Nothing Then Continue While
            ' pre-S7 paso 9 (rv-36 table C): the loader walks the NiStream's linked scene - the children the engine holds (NifLinkLaw)
            Dim hijos = NifLinkLaw.EngineChildren(nif, arbol, n)
            For i = hijos.Count - 1 To 0 Step -1                                ' the stack pops them in the children's order
                If hijos(i) IsNot Nothing Then pila.Push(hijos(i))
            Next
        End While
        Return r
    End Function

    ''' <summary>SKYRIM SE'S GetAsBSGeometry (vt+0x38) ON THE MODEL THE LOADER LEFT (moved here from GameAttachLaw.SseGetAsBSGeometry, its one
    ''' owner): not null - 0x14026D4A0, mov rax, rcx - for BSGeometry, BSTriShape, BSDynamicTriShape, BSSubIndexTriShape, BSMeshLODTriShape (vtable
    ''' 0x141B4B4B8, measured 19-nov, out\s5f2\r2\vt38_bsmeshlod.txt), BSMultiStreamInstanceTriShape, BSInstanceTriShape, NiParticles,
    ''' NiParticleSystem, BSStripParticleSystem and NiMeshParticleSystem; null - 0x1401B4CB0, xor eax, eax - for NiTriShape, NiTriStrips,
    ''' BSLODTriShape and BSSegmentedTriShape (diseno_raiz\re\vt.py; out\s6v2r6_vt_geom.txt). In NiflySharp's classes: BSTriShape and its
    ''' subclasses and NiParticles and its subclasses - and, after the loader, a geometry it converted or rebuilt (LoaderBuiltGeometry); an
    ''' object it took out of its node is a null child (no object). Readers: the biped's dispatcher predicate (0x14021CD70), the attach's walk
    ''' (0x14021D504..55B), SkinningHelper.SseMountsSkin and skee's choice of a loaded model (SseOverlayMaterialFactory.SkeeFirstGeometry).</summary>
    Friend Function GetAsBSGeometry(o As NiObject, nif As NifFile) As Boolean
#If DEBUG Then
        ' ParityGate biped-fate-law directed mutant: the NiGeometry family counted as BSGeometry
        If Fo4GBufferConstants.GateMutantOn("bf-sse-nitri-counts") AndAlso TypeOf o Is NiGeometry Then Return True
#End If
        Select Case LoadedFormOf(o, nif)
            Case LoadedForm.Converted, LoadedForm.EmitterMeshRebuilt, LoadedForm.UndefinedIndices : Return True
            Case LoadedForm.RemovedFromItsNode : Return False
        End Select
        Return TypeOf o Is BSTriShape OrElse TypeOf o Is NiParticles
    End Function

    ''' <summary>SKYRIM SE'S GetAsNiGeometry (vt+0x68) ON OBJECTS THAT DID NOT GO THROUGH THE LOADER (a NiStream read by hand: skee's templates,
    ''' NifUtils.cpp:1172-1175): this in NiGeometry, NiTriBasedGeom, NiTriShape, NiTriStrips, BSLODTriShape and BSSegmentedTriShape; null in
    ''' NiParticles and its family and in BSGeometry and its family (out\s6v2r6_vt_geom.txt). In NiflySharp NiParticles derives from
    ''' NiGeometry: the family is excluded by class, not by inheritance.</summary>
    Friend Function GetAsNiGeometry(o As NiObject) As Boolean
        Return TypeOf o Is NiGeometry AndAlso TypeOf o IsNot NiParticles
    End Function

    ' ================================================================= NiBound::ComputeFromData (0x140EFE640)

    ''' <summary>NiPoint3::ZERO, the centre with no vertices ([0x14331C458], [0x14331C45C], [0x14331C460]: BSS, no writer).</summary>
    Private ReadOnly Zero As New Vector3(0.0F, 0.0F, 0.0F)

    ''' <summary>The 0.5 of the centre ([0x141B5BE14]).</summary>
    Private Const Half As Single = 0.5F

    ''' <summary>NiBound::ComputeFromData 0x140EFE640 (5 .pdata fragments, 0x140EFE640 to its ret at 0x140EFEC91, no calls) over <paramref name="n"/> vertices
    ''' of <paramref name="v"/> - the transcription the verifier fixed bit for bit against the executed machine code (14.684 cases, unicorn,
    ''' MXCSR &amp;H1F80: RE-Tooling docs\s6\impl\verif\veredicto_V.md V10 a, out\v10a_emulacion.txt). Everything in float32, each operation
    ''' rounded to float32, no FMA. minss / maxss (SseD3dx9.MinPs / MaxPs, the instruction's seat): dst &lt; src ? dst : src, the second
    ''' operand with a NaN or with +0 / -0; the operand order of each path is the exe's and decides -0 and NaN. The radius is never NaN (it
    ''' starts at +0 and maxss(d, acc) keeps acc when d is NaN); a NaN centre gives every d NaN and the radius 0. FTZ / DAZ off: DAZ is set by
    ''' nothing of the exe, FTZ only by the hkCpuJobThreadPool thread (0x1410E52D8..52F2), not the loader's («cierre» 2).</summary>
    Friend Function ComputeFromData(v As IReadOnlyList(Of Vector3), n As Integer) As (Center As Vector3, Radius As Single)
        If n <= 0 Then Return (Zero, 0.0F)                                     ' test edx, edx / jg 0x140EFE650..652; 0x140EFE654..688
        Dim mnX = v(0).X, mxX = v(0).X, mnY = v(0).Y, mxY = v(0).Y, mnZ = v(0).Z, mxZ = v(0).Z   ' 0x140EFE693..6C4
        Dim i = 1
        If n - 1 >= 8 Then                                                      ' 0x140EFE70E
            ' 8 accumulators per axis and per min / max in two groups of 4 lanes (A: vertex b+k, B: vertex b+4+k), all starting at v(0)
            Dim mnA(2, 3), mxA(2, 3), mnB(2, 3), mxB(2, 3) As Single
            For c = 0 To 2
                For k = 0 To 3
                    mnA(c, k) = Axis(v(0), c) : mxA(c, k) = mnA(c, k) : mnB(c, k) = mnA(c, k) : mxB(c, k) = mnA(c, k)
                Next
            Next
            Dim q = (n - 1) \ 8
            For j = 0 To q - 1                                                  ' 0x140EFE770..866
                Dim b = 1 + 8 * j
                For c = 0 To 2
                    For k = 0 To 3
                        mnA(c, k) = SseD3dx9.MinPs(mnA(c, k), Axis(v(b + k), c)) : mxA(c, k) = SseD3dx9.MaxPs(mxA(c, k), Axis(v(b + k), c))
                        mnB(c, k) = SseD3dx9.MinPs(mnB(c, k), Axis(v(b + 4 + k), c)) : mxB(c, k) = SseD3dx9.MaxPs(mxB(c, k), Axis(v(b + 4 + k), c))
                    Next
                Next
            Next
            ' the reduction of each axis (0x140EFE86C..929): L(k) = OP(A(k), B(k)); r0 = OP(L(2), L(0)); r1 = OP(L(3), L(1)); OP(r0, r1)
            mnX = Reduce(mnA, mnB, 0, False) : mxX = Reduce(mxA, mxB, 0, True)
            mnY = Reduce(mnA, mnB, 1, False) : mxY = Reduce(mxA, mxB, 1, True)
            mnZ = Reduce(mnA, mnB, 2, False) : mxZ = Reduce(mxA, mxB, 2, True)
            i = 1 + 8 * q
        End If
        While n - i >= 4                                                        ' by 4, the ACCUMULATOR first: 0x140EFE946..A17
            For k = 0 To 3
                Dim p = v(i + k)
                mxY = SseD3dx9.MaxPs(mxY, p.Y) : mnX = SseD3dx9.MinPs(mnX, p.X) : mnY = SseD3dx9.MinPs(mnY, p.Y)
                mnZ = SseD3dx9.MinPs(mnZ, p.Z) : mxZ = SseD3dx9.MaxPs(mxZ, p.Z) : mxX = SseD3dx9.MaxPs(mxX, p.X)
            Next
            i += 4
        End While
        While i < n                                                             ' by 1, the VERTEX first: 0x140EFEA22..A8F
            Dim p = v(i)
            mnX = SseD3dx9.MinPs(p.X, mnX) : mxX = SseD3dx9.MaxPs(p.X, mxX) : mnY = SseD3dx9.MinPs(p.Y, mnY)
            mxY = SseD3dx9.MaxPs(p.Y, mxY) : mnZ = SseD3dx9.MinPs(p.Z, mnZ) : mxZ = SseD3dx9.MaxPs(p.Z, mxZ)
            i += 1
        End While
        ' 0x140EFEAC5..B06: cy = (mnY + mxY) 0.5, cz = (mxZ + mnZ) 0.5, cx = (mnX + mxX) 0.5 - addss keeps the FIRST operand's NaN (Addss)
        Dim cy As Single = SseD3dx9.Addss(mnY, mxY) * Half
        Dim cz As Single = SseD3dx9.Addss(mxZ, mnZ) * Half
        Dim cx As Single = SseD3dx9.Addss(mnX, mxX) * Half
        Dim acc As Single = 0.0F                                                ' xorps xmm3
        For k = 0 To n - 1                                                      ' 0x140EFEB30..C69, every vertex in order
            Dim p = v(k)
            Dim dy As Single = p.Y - cy
            Dim dx As Single = p.X - cx
            Dim dz As Single = p.Z - cz
            Dim d As Single = ((dy * dy) + (dx * dx)) + (dz * dz)
            acc = SseD3dx9.MaxPs(d, acc)                                        ' d first: a NaN d is ignored
        Next
        Return (New Vector3(cx, cy, cz), MathF.Sqrt(acc))                       ' sqrtss 0x140EFEC80
    End Function

    Private Function Axis(p As Vector3, c As Integer) As Single
        Return If(c = 0, p.X, If(c = 1, p.Y, p.Z))
    End Function

    ''' <summary>The reduction of one axis of the by-8 loop (0x140EFE86C..929), OP = maxss (<paramref name="max"/>) or minss.</summary>
    Private Function Reduce(a(,) As Single, b(,) As Single, c As Integer, max As Boolean) As Single
        Dim op = If(max, New Func(Of Single, Single, Single)(AddressOf SseD3dx9.MaxPs), New Func(Of Single, Single, Single)(AddressOf SseD3dx9.MinPs))
        Dim l0 = op(a(c, 0), b(c, 0)), l1 = op(a(c, 1), b(c, 1)), l2 = op(a(c, 2), b(c, 2)), l3 = op(a(c, 3), b(c, 3))
        Return op(op(l2, l0), op(l3, l1))
    End Function

End Module

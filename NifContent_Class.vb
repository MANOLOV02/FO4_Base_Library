' Version Uploaded of Fo4Library 3.2.0
Imports System.IO
Imports System.Security.Cryptography.X509Certificates
Imports MaterialLib
Imports NiflySharp
Imports NiflySharp.Blocks
Imports NiflySharp.Enums
Imports NiflySharp.Structs
Imports OpenTK.Mathematics



Public Class Nifcontent_Class_Manolo
    Inherits NiflySharp.NifFile

    Sub New()
    End Sub

    ''' <summary>The NIF is a piece of an actor the host assembles - the same fact as its shapes' ActorAssembly (GameAttachLaw.IsActorPiece), written with it by the one writer of both, NPC
    ''' Manager (NpcRenderHost); False, the default, a loose piece. Read by the laws that see only the NIF (SseOwnGraphLaw: what a piece's own graph leaves empty).</summary>
    Public Property PutOnAnActor As Boolean

    ''' <summary>The NIF is an art object of an actor (ArtObjectLaw), written when it is loaded. Read by its own graph's law (SseOwnGraphLaw: what it runs without one) and by the notice of its
    ''' particles (NifRenderableShape.UntakenShapesOf).</summary>
    Public Property IsActorEffect As Boolean

    ''' <summary>For an art object of Skyrim SE: the editor IDs of the keywords of its actor's race, in their order (ArtObjectLaw: one can change what it hangs from); Nothing for any other NIF.</summary>
    Public Property RaceAttachKeywords As IReadOnlyList(Of String)

    ''' <summary>For an art object: the actor of this moment has it hung - one of the ARMA that bring it loads its model; an ability's, always. Written with the toggles (NpcRenderHost).</summary>
    Public Property ActorEffectHung As Boolean

    ''' <summary>Skyrim SE: the shader one of its actor's abilities keeps on the body (AbilityVisualsLaw), Nothing without one. Written when the piece is loaded, by NPC Manager's collector; which of the
    ''' shapes take it is the law's (ActorEffectShader.Touches).</summary>
    Public Property ActorShader As ActorEffectShader

    ''' <summary>The view shows <see cref="ActorShader"/> on the shapes of this NIF that take it: «Render effects / art objects» is on, and it puts something on the body - one with bit 0 has only particles.</summary>
    Public ReadOnly Property ShowsActorShader As Boolean
        Get
            Return ActorShader IsNot Nothing AndAlso Config_App.RenderEffectsEfectivo() AndAlso ActorShader.OnTheBody
        End Get
    End Property

    ''' <summary>The actor hangs this model with every box of the view on: it counts in the actor's bound, which <see cref="ActorShader"/> projects its texture over, whatever the boxes hide
    ''' (NpcRenderHost.EscribirEnsamblajeAntesDeCargar; PreviewModel.ActorShaderBound).</summary>
    Public Property InTheActorsBound As Boolean

    ''' <summary>For an art object: where it hangs from, read once (ArtObjectLaw.HangsOf, which writes it).</summary>
    Friend Property ArtObjectHangs As ArtObjectLaw.Hangs

    ''' <summary>The game hangs the NIF by a connect point (GameAttachKind.ConnectPoint): the graph its root names is not read (SseOwnGraphLaw.BuildModelRestOf). Written when
    ''' the piece is loaded, with its shapes' GameAttach, by NPC Manager's collector; False, the default, any other piece - the same file opened alone included.</summary>
    Public Property HungByConnectPoint As Boolean

    ''' <summary>pre-S7 paso 9 (F1-2, unidad 5; decisions P5 «Sí, entra» and P5-b «giro sólo al dibujar, sin aviso» of 2-dec): the camera of the
    ''' preview that draws this NIF (PreviewModel.CamaraDelCuadro, EngineCameraLaw.CameraWorld), read ONLY by the drawing path (NodeRestLayer's
    ''' drawn worlds: a NiBillboardNode turns to it, EngineCompositor.BillboardWorld). Nothing outside a preview (bakes, saves, tools, the
    ''' file's world Transform_Class.GetGlobalTransform): no camera, the file's rotation, without a notice.</summary>
    Friend Property CamaraDeDibujo As Func(Of Havok.Physics.NiTransformDelMotor?)

    Public Class RelatedMaterial_Class
        Public path As String
        Public material As FO4UnifiedMaterial_Class
    End Class

    ''' <summary>THE MATERIAL OF EACH SHAPE, one per BLOCK (never by name: two shapes of one name are legal in a NIF and each has its own).
    ''' Its owner is this class: the load fills it for the shapes it takes (<see cref="TakesShape"/>), a clone in the same file gets its copy
    ''' (<see cref="ClonarShapeConAnimacion"/>), <see cref="RemoveShape_Manolo"/> takes it out and a rename does not touch it. A shape cloned
    ''' from another file has none until its NIF is loaded.</summary>
    Private _materiales As New Dictionary(Of INiShape, RelatedMaterial_Class)(System.Collections.Generic.ReferenceEqualityComparer.Instance)

    ''' <summary>The material of <paramref name="shape"/> as the load read it and the edits left it; Nothing for a shape without one.</summary>
    Public Function MaterialDe(shape As INiShape) As RelatedMaterial_Class
        Dim rel As RelatedMaterial_Class = Nothing
#If DEBUG Then
        ' WmMismaEscenaGate --mode repeated-names [old view]: one material per name, the first shape's of that name
        If Fo4GBufferConstants.GateMutantOn("rn-material-by-name") Then shape = NifShapes.FirstOrDefault(Function(s) _materiales.ContainsKey(s) AndAlso String.Equals(s.Name?.String, shape?.Name?.String, StringComparison.OrdinalIgnoreCase))
#End If
        If shape Is Nothing OrElse Not _materiales.TryGetValue(shape, rel) Then Return Nothing
        Return rel
    End Function

    ''' <summary>Makes the material of <paramref name="shape"/> again from its block, as the load does.</summary>
    Public Sub ReleerMaterial(shape As INiShape)
        _materiales(shape) = GetRelatedMaterial(shape)
    End Sub

    ''' <summary>The NIF's shapes that have a material, by name and, for the same name, in block order.</summary>
    Public Function Materiales() As List(Of (Forma As INiShape, Material As RelatedMaterial_Class))
        Return NifShapes.Where(Function(s) _materiales.ContainsKey(s)).
            OrderBy(Function(s) If(s.Name?.String, ""), Comparer(Of String).Default).
            Select(Function(s) (s, _materiales(s))).ToList()
    End Function

    ''' <summary>Lets go of every material (the unload of a project).</summary>
    Public Sub VaciarMateriales()
        _materiales.Clear()
    End Sub

    ''' <summary>The material of a clone: its own wrapper and its own object (<see cref="FO4UnifiedMaterial_Class.DuplicarConEstado"/>) with the
    ''' original's path - an edit of one does not reach the other. An original without a material leaves the clone without one.</summary>
    Private Sub DuplicarMaterial(orig As INiShape, clon As INiShape)
        Dim suyo = MaterialDe(orig)
        If suyo IsNot Nothing Then _materiales(clon) = New RelatedMaterial_Class With {.path = suyo.path, .material = suyo.material?.DuplicarConEstado()}
    End Sub
    Public Sub Load_Manolo(Filename As String)
        Try
            Using fs As New FileStream(Filename, FileMode.Open, FileAccess.Read, FileShare.Read)
                Load_Manolo(fs)
            End Using
        Catch ex As Exception
            Throw New Exception(ex.Message)
        End Try
    End Sub

    Public Sub Load_Manolo(FileBytes As Byte())
        Try
            Using ms As New MemoryStream(FileBytes, False)
                Load_Manolo(ms)
            End Using
        Catch ex As Exception
            Throw New Exception(ex.Message)
        End Try
    End Sub

    Private Sub Load_Manolo(input As Stream)
        SseOwnGraphLaw.FilesMayHaveChanged()
        Try
            input.Position = 0
            MyBase.Load(input)
        Catch ex As Exception
            Throw New Exception(ex.Message)
        End Try

        ForgetPrecombined()
        Read_MaterialsDictionary()

        If HasUnknownBlocks Then
#If DEBUG Then
            Debugger.Break()
#End If
            Throw New Exception("Unknown blocks")
        End If
    End Sub
    Private Sub Read_MaterialsDictionary()
        _materiales.Clear()
        For Each shap In Me.GetShapes
            If TakesShape(shap) Then ReleerMaterial(shap)
        Next
    End Sub
    ''' <summary><paramref name="headPartsOnly"/>=True hace que OptimizeFor convierta los shapes a
    ''' BSDynamicTriShape en vez de BSTriShape (ver <c>NifFile.OptimizeFor</c>) — es lo que el CK hace con los head
    ''' parts de FaceGeom. Solo aplica en la conversión LE→SSE (OptimizeFor no-op si ya es SSE).</summary>
    Public Function Optimize(Game As Config_App.Game_Enum, Optional headPartsOnly As Boolean = False) As NifFileOptimizeResult
        Dim opt As NifFileOptimizeOptions
        Select Case Game
            Case Config_App.Game_Enum.Fallout4
                opt = New NifFileOptimizeOptions With {.TargetVersion = NiVersion.GetFO4}
            Case Config_App.Game_Enum.Skyrim
                opt = New NifFileOptimizeOptions With {.TargetVersion = NiVersion.GetSSE, .HeadPartsOnly = headPartsOnly}
            Case Else
#If DEBUG Then
                Debugger.Break()
#End If
                Throw New Exception
        End Select
        Dim result = Me.OptimizeFor(opt)

        ' A conversion replaces the shape blocks, and the materials are by block: they are read again.
        If Not result.VersionMismatch Then Read_MaterialsDictionary()

        Return result
    End Function

    ''' <summary>The shader classes the app has no material for and whose shapes the loader leaves out, each with its frame notice
    ''' (user decisions 20-oct-2026): the water shader and the sky shader, in both games. Skyrim SE's sky (BSSkyShaderProperty: group 0x11,
    ''' list 0xD with append after the billboards, 0x1415536C8, pass IDs 0x5C000062..64; s5\s5_re.md 6) takes the decision of Fallout 4's
    ''' since Ola SSE S5 F5.2: not drawn, with the notice, and the NIF loads (before, GetRelatedMaterial threw for it).</summary>
    Public Enum UnsupportedShader
        None
        Water
        Sky
    End Enum

    ''' <summary>The unsupported shader of <paramref name="shap"/> (UnsupportedShader), None for one the app has a material for.
    ''' BSWaterShaderProperty is the class both games' NIFs use for water, BSSkyShaderProperty for the sky (S5 F5.2: in both games).</summary>
    Public Function UnsupportedShaderOf(shap As INiShape) As UnsupportedShader
        Dim shad = GetShader(shap)
#If DEBUG Then
        ' Ola 7e tester (ParityGate notice-loader, ShadowGate --notice-classes): the water not classified; the sky not classified. S5 F5.2
        ' (ParityGate notice-loader [shader] / [load-sse], ShadowGate --sse-sky [sse-sky]): the sky classified only in a Fallout 4 NIF, as
        ' before S5 (a Skyrim SE NIF with the sky throws in GetRelatedMaterial).
        If Fo4GBufferConstants.GateMutantOn("ld-no-water") AndAlso TypeOf shad Is BSWaterShaderProperty Then Return UnsupportedShader.None
        If Fo4GBufferConstants.GateMutantOn("ld-no-sky") AndAlso TypeOf shad Is BSSkyShaderProperty Then Return UnsupportedShader.None
        If Fo4GBufferConstants.GateMutantOn("sky-fo4-only") AndAlso TypeOf shad Is BSSkyShaderProperty AndAlso Not Header.Version.IsFO4() Then Return UnsupportedShader.None
#End If
        If TypeOf shad Is BSWaterShaderProperty Then Return UnsupportedShader.Water
        If TypeOf shad Is BSSkyShaderProperty Then Return UnsupportedShader.Sky
        Return UnsupportedShader.None
    End Function

    ''' <summary>THE law of which shapes the app takes, one owner for every reader: the material dictionary here,
    ''' NifRenderableShape.FromNif / UntakenShapesOf, the preview's sink (PreviewModel.LoadShapeSafe, any host) and the hosts that build
    ''' projects or shape lists (Wardrobe Manager's Create from NIF and its project shapes). A class SupportedShape takes (every class
    ''' but the particles; one it does not know throws), whose geometry the reader reads (ShapeGeometryFactory.IsSupported), and a
    ''' shader the app has a material for (UnsupportedShaderOf = None).</summary>
    Public Function TakesShape(shap As INiShape) As Boolean
        Return SupportedShape(shap.GetType) AndAlso ShapeGeometryFactory.IsSupported(shap) AndAlso UnsupportedShaderOf(shap) = UnsupportedShader.None
    End Function

    Public Shared Function SupportedShape(shapetype As Type) As Boolean
        ' Ola 7e (7c-1): every particle class - NiParticles and each subclass NiflySharp has (NiParticleSystem, NiMeshParticleSystem,
        ' BSStripParticleSystem, NiAutoNormalParticles, NiRotatingParticles, NiParticleMeshes) - is not taken: the preview does not draw
        ' particles (the frame notice lists them, NifRenderableShape.UntakenShapesOf). Before, three exact types answered False and a
        ' NiMeshParticleSystem fell to Case Else: the whole NIF failed to load.
#If DEBUG Then
        ' Ola 7e tester (ParityGate notice-loader, ShadowGate --notice-classes s2): HEAD's three exact particle types; any other subclass
        ' falls to HEAD's Case Else (throws).
        If Fo4GBufferConstants.GateMutantOn("ld-supported-exact") AndAlso GetType(NiParticles).IsAssignableFrom(shapetype) AndAlso
           shapetype IsNot GetType(NiParticles) AndAlso shapetype IsNot GetType(BSStripParticleSystem) AndAlso shapetype IsNot GetType(NiParticleSystem) Then
            Throw New Exception
        End If
#End If
        If GetType(NiParticles).IsAssignableFrom(shapetype) Then Return False
        Select Case shapetype
            Case GetType(BSSubIndexTriShape)
                Return True
            Case GetType(BSTriShape)
                Return True
            Case GetType(BSLODTriShape)
                Return True
            Case GetType(BSSegmentedTriShape)
                Return True
            Case GetType(BSMeshLODTriShape)
                Return True
            Case GetType(BSDynamicTriShape)
                Return True
            Case GetType(NiTriShape)
                Return True
            Case GetType(NiTriStrips)
                Return True
            Case Else
#If DEBUG Then
                Debugger.Break()
#End If
                Throw New Exception
        End Select
        Return False
    End Function
    ''' <summary>Deja el archivo con EXACTAMENTE un BODYTRI, apuntando a <paramref name="triPath"/>.
    ''' <para>⛔ SYNC: <c>BodySlideApp.cpp:5113-5151</c> (<c>SetTriData</c>, commit ee268496). Son tres
    ''' pasos y los tres importan: (1) purgar TODO BODYTRI del archivo, cuelgue de donde cuelgue;
    ''' (2) elegir anfitrión — la raíz en FO4, y en Skyrim/SSE la PRIMERA shape con vértices en ORDEN
    ''' DE BLOQUE, sobre todas las shapes del NIF, no sólo las que lista el .osp; (3) estampar uno.</para>
    ''' <para>Antes esto era <c>AddTriData(shapeName, …)</c>: el anfitrión lo elegía el llamador por
    ''' orden alfabético y el estampado sólo miraba la lista que cuelga del anfitrión, así que un
    ''' BODYTRI heredado del NIF fuente y colgado de OTRO sitio sobrevivía al build. MEDIDO: de 3.198
    ''' NIF del corpus de FO4, 68 traen BODYTRI y 19 traen DOS, con la ruta vieja distinta de la
    ''' nueva.</para>
    ''' <para>El motor no se confunde con el duplicado —<c>NiObjectNET::GetExtraData</c>
    ''' (f4se NiObjects.cpp:23-37) es un barrido lineal que devuelve el primero por nombre, y ése es
    ''' el que se actualizaba—, así que esto NO era "la prenda sale sin morphs": era un bloque rancio
    ''' de más en la salida, con un desempate que no gobierna nadie.</para></summary>
    Public Sub SetTriData(triPath As String, toRoot As Boolean)
        PurgarTodosLosBodyTri()

        Dim target As NiAVObject = Nothing
        If toRoot Then
            target = GetRootNode()
        Else
            ' `GetShapes()` es `Blocks.OfType(Of INiShape)()` (NiflySharp NifFile.cs:1053-1056), o sea
            ' orden de bloque — el mismo que recorre el canónico con `for (auto& shape : nif.GetShapes())`
            ' (nifly NifFile.cpp:2251-2259).
            For Each s In GetShapes()
                If s IsNot Nothing AndAlso s.VertexCount > 0 Then
                    target = TryCast(s, NiAVObject)
                    If target IsNot Nothing Then Exit For
                End If
            Next
        End If

        If target Is Nothing Then Return
        AssignExtraData(target, triPath)
    End Sub

    ''' <summary>Saca del archivo TODOS los <c>NiStringExtraData</c> llamados BODYTRI, cuelguen de
    ''' donde cuelguen.
    ''' <para>⛔ SYNC: <c>BodySlideApp.cpp:5116-5127</c>. En orden DESCENDENTE, que es el
    ''' <c>obsoleteIds.rbegin()</c> del canónico: así los índices que quedan por visitar siguen siendo
    ''' válidos mientras se borra.</para>
    ''' <para>⛔ NADA DE <c>RemoveBlockRef</c>. `NiBlockRefArray.RemoveBlockRef(id)` hace
    ''' `_refs.RemoveAt(id)` (NiflySharp\BaseTypes\NiBlockRefArray.cs:90-97): el `id` es la POSICIÓN
    ''' dentro de la lista de referencias, NO el índice de bloque. Su único guard es `_refs.Count > id`,
    ''' así que falla en silencio de dos formas — si el índice de bloque cae fuera de la lista no hace
    ''' nada, y si cae dentro DESENGANCHA OTRO EXTRA DATA. MEDIDO sobre las 87 referencias BODYTRI del
    ''' corpus de FO4: 20 caían en `blockIndex &lt; listCount`; en 19 la víctima era el otro BODYTRI y se
    ''' acertaba de casualidad, y en 1 no — `ShapeData\Jackets - Coats\MScoat.nif` tiene la raíz con
    ''' `[ref -&gt; bloque 1 = BODYTRI, ref -&gt; bloque 2 = BSClothExtraData]`, así que se llevaba puesta la
    ''' FÍSICA DE TELA del abrigo. `NifFile.RemoveBlock(int)` (NifFile.cs:1223-1264) ya desengancha la
    ''' referencia correcta y reindexa el resto, igual que `NiHeader::DeleteBlock`
    ''' (nifly BasicTypes.cpp:238-267).</para></summary>
    Public Sub PurgarTodosLosBodyTri()
        For i As Integer = Blocks.Count - 1 To 0 Step -1
            Dim sed = TryCast(Blocks(i), NiStringExtraData)
            ' S6 audit r3 au-25: the game's name equality (folds case) - a "bodytri" left behind is the game's BODYTRI
            If sed IsNot Nothing AndAlso MismoNombreDeExtraData(sed.Name?.String, "BODYTRI") Then
                RemoveBlock(i)
            End If
        Next
    End Sub
    ''' <summary>
    ''' Prende el bit 0 (hidden) de NiAVObject.flags, que es lo que hace BodySlide con
    ''' <c>shape-&gt;flags |= 1</c> (BodySlideApp.cpp / <c>BuildBodies</c>) para una shape que quedaria
    ''' totalmente zapeada pero debe conservarse en el archivo.
    '''
    ''' NiAVObject serializa flags como uint32 con StreamVersion &gt; 26 y como uint16 en adelante
    ''' hacia atras (NiflySharp, <c>NiAVObject.Sync</c>). FO4 (130) y SSE (100) caen siempre en el
    ''' uint32; se escriben los dos para que el campo quede coherente sea cual sea el que se
    ''' serialice, ya que el no usado no se emite.
    ''' </summary>
    Public Sub SetShapeHidden(shape As INiShape)
        Dim avo = TryCast(shape, NiAVObject)
        If avo Is Nothing Then Exit Sub
        avo.Flags_ui = avo.Flags_ui Or 1UI
        avo.Flags_us = CUShort(avo.Flags_us Or 1US)
    End Sub

    ''' <summary>Quita el shader de la shape y borra su CLAUSURA huérfana. Es la operación "Make helper"
    ''' del editor de WM, pero vive ACÁ porque es cirugía sobre el grafo de bloques del NIF, no UI —
    ''' y porque así un probe puede ejercitar el CÓDIGO REAL en vez de una copia.
    ''' <para>NO se usa <c>RemoveUnreferencedBlocks</c>: es un barrido de ARCHIVO ENTERO que se lleva
    ''' puestos los huérfanos PREEXISTENTES del NIF del usuario (un <c>NiStringExtraData</c> suelto, un
    ''' alpha property desenganchado, controladores muertos — habituales en meshes editadas a mano).
    ''' Esto es el mismo barrido, acotado al subárbol del shader.</para>
    ''' <para>TODO POR OBJETO, nunca por índice: <c>RemoveBlock</c> hace <c>Blocks.RemoveAt</c> ANTES
    ''' del fixup y ahí decrementa todo <c>Index &gt; index</c>, así que un índice capturado a través de
    ''' un RemoveBlock apunta a OTRO bloque.</para>
    ''' <para>Se usa <c>shader.References</c> como fuente en vez de enumerar campos a mano: ya trae
    ''' texture set + controller + extraData + extraDataList, y el controlador además ENCADENA
    ''' (NextController → interpolador → NiFloatData). Una lista escrita a mano envejece mal.</para>
    ''' <para>CONSCIENTE DE CICLOS: un shader con controller se ve "referenciado" por el Target de su propio
    ''' controller (IsBlockReferenced cuenta punteros). La clausura se decide con <see cref="BorrarConClausura"/>:
    ''' se borra todo lo que sólo es alcanzado desde adentro de la propia clausura. El shader es CANDIDATO, no
    ''' raíz: si una shape hermana lo referencia, sobrevive él y todo lo que cuelga de él (la conducta de antes).</para>
    ''' <para>Devuelve la cantidad de bloques borrados (shader incluido). 0 = no había shader.</para></summary>
    Public Function RemoveShaderAndOrphanClosure(shape As INiShape) As Integer
        ' Las dos familias (BSTriShape y NiGeometry), siempre que ni el shader ni el alpha vengan por la lista
        ' Properties: ver AdmiteReapuntarPorRef, el predicado unico de re-apuntado.
        If Not AdmiteReapuntarPorRef(shape) Then
            Throw New NotSupportedException($"'{shape?.Name?.String}': the shape does not allow re-pointing its shader by reference.")
        End If
        Dim shaderRef = RefDeShaderEscribible(shape)
        Dim shader = TryCast(GetShader(shape), NiObject)
        ' Soltar el ref del shape ANTES de calcular la clausura. .Clear() deja Index = -1, que es EXACTAMENTE el
        ' estado que produce leer del disco un NIF con -1; con Nothing el ref sale de References y el Clone de la
        ' shape copia null, un estado que ningún NIF leído produce.
        If shaderRef IsNot Nothing Then shaderRef.Clear()
        If shader Is Nothing Then Return 0
        Return BorrarConClausura(Nothing, {shader})
    End Function

    ''' <summary>Quita el NiAlphaProperty de la shape (ref en Clear(), -1) y borra su clausura huérfana (cadena de
    ''' controllers, interpoladores) con la misma ley de ciclos. El bloque es CANDIDATO: si otra shape lo comparte,
    ''' queda para ella.</summary>
    Private Function RemoveAlphaAndOrphanClosure(shape As INiShape) As Integer
        Dim alp = GetBlock(Of NiAlphaProperty)(shape.AlphaPropertyRef)
        If alp Is Nothing Then Return 0
        shape.AlphaPropertyRef.Clear()
        Return BorrarConClausura(Nothing, {alp})
    End Function

    ''' <summary>Borra una shape y SOLO su clausura huérfana (lo que referenciaba y ya nadie de afuera alcanza), sin
    ''' el barrido de archivo entero de <c>RemoveUnreferencedBlocks</c>, que se llevaría los huérfanos PREEXISTENTES
    ''' del NIF. La shape es la RAÍZ: se borra incondicional (un ptr entrante a ella lo limpia RemoveBlock).</summary>
    Private Function RemoveShapeAndOrphanClosure(shape As INiShape) As Integer
        Dim obj = TryCast(shape, NiObject)
        If obj Is Nothing Then Return 0
        Dim hijos As New List(Of NiObject)
        For Each r In obj.References
            If r Is Nothing OrElse r.IsEmpty() Then Continue For
            Dim b = GetBlock(Of NiObject)(r)
            If b IsNot Nothing Then hijos.Add(b)
        Next
        Return BorrarConClausura(obj, hijos)
    End Function

    ''' <summary>⛔ LEY ÚNICA del borrado de una clausura, CONSCIENTE DE CICLOS.
    ''' <para>Candidato = todo lo alcanzable por REFS desde <paramref name="inicio"/> (sin pasar por la raíz).
    ''' Internos = candidato ∪ {raíz}. Punto fijo: sale del candidato todo bloque con una ref o un ptr ENTRANTE desde
    ''' un bloque que no sea interno (un hermano que comparte, un bloque preexistente). Se borra la raíz (si hay) y
    ''' lo que quede del candidato: el ciclo shader ↔ Target de su controller se va, lo compartido queda.</para>
    ''' <para>TODO POR OBJETO, nunca por índice: <c>RemoveBlock</c> reindexa todo <c>Index &gt; index</c>.</para></summary>
    Private Function BorrarConClausura(raiz As NiObject, inicio As IEnumerable(Of NiObject)) As Integer
        Dim candidato = ClausuraHuerfana(raiz, inicio)
        Dim borrados As Integer = 0
        If raiz IsNot Nothing AndAlso RemoveBlock(raiz) Then borrados += 1
        For Each b In candidato
            Dim idx As Integer
            If GetBlockIndex(b, idx) AndAlso RemoveBlock(b) Then borrados += 1
        Next
        Return borrados
    End Function

    ''' <summary>La DECISION de <see cref="BorrarConClausura"/>, pura (no muta nada): que bloques de la clausura de
    ''' <paramref name="inicio"/> se irian si se borrara <paramref name="raiz"/> (o si se soltara el ref que los
    ''' engancha, cuando la raiz es el dueño de ese ref). La usan el borrado real y los avisos que tienen que contar
    ''' exactamente lo que se va a borrar.</summary>
    Friend Function ClausuraHuerfana(raiz As NiObject, inicio As IEnumerable(Of NiObject)) As HashSet(Of NiObject)
        Dim cmp = System.Collections.Generic.ReferenceEqualityComparer.Instance
        Dim candidato As New HashSet(Of NiObject)(cmp)
        Dim pila As New Stack(Of NiObject)(inicio.Where(Function(x) x IsNot Nothing))
        While pila.Count > 0
            Dim b = pila.Pop()
            If Object.ReferenceEquals(b, raiz) OrElse Not candidato.Add(b) Then Continue While
            For Each r In b.References
                If r Is Nothing OrElse r.IsEmpty() Then Continue For
                Dim hijo = GetBlock(Of NiObject)(r)
                If hijo IsNot Nothing Then pila.Push(hijo)
            Next
        End While

        Dim entrantes As New Dictionary(Of NiObject, List(Of NiObject))(cmp)
        For Each x In Blocks.OfType(Of NiObject)()
            For Each r In x.References.Concat(x.Pointers)
                If r Is Nothing OrElse r.IsEmpty() Then Continue For
                Dim destino = GetBlock(Of NiObject)(r)
                If destino Is Nothing OrElse Not candidato.Contains(destino) Then Continue For
                Dim l As List(Of NiObject) = Nothing
                If Not entrantes.TryGetValue(destino, l) Then l = New List(Of NiObject) : entrantes(destino) = l
                l.Add(x)
            Next
        Next
        Dim cambio = True
        While cambio
            cambio = False
            For Each b In candidato.ToList()
                Dim l As List(Of NiObject) = Nothing
                If Not entrantes.TryGetValue(b, l) Then Continue For
                If l.Any(Function(x) Not (Object.ReferenceEquals(x, raiz) OrElse candidato.Contains(x))) Then
                    candidato.Remove(b)
                    cambio = True
                End If
            Next
        End While

        Return candidato
    End Function

    ''' <summary>Hermano simétrico de <see cref="SetShapeHidden"/>: APAGA el bit 0 (hidden).
    ''' Único par escritor del bit, para que no haya un <c>Or 1</c> suelto en ningún lado.
    ''' <para><c>And Not</c>, NUNCA asignar un literal: el valor normal lleva otros bits REALES —
    ''' <c>0x8000E</c> (NoAnimSyncS), <c>SaveExtGeom</c>, <c>MeshLOD_FO4</c>, <c>NoDecals</c>…
    ''' Pisar el campo entero borraría flags que nadie pidió tocar.</para></summary>
    Public Sub ClearShapeHidden(shape As INiShape)
        Dim avo = TryCast(shape, NiAVObject)
        If avo Is Nothing Then Exit Sub
        avo.Flags_ui = avo.Flags_ui And Not 1UI
        avo.Flags_us = CUShort(avo.Flags_us And Not 1US)
    End Sub

    Public Function AssignExtraData(target As NiAVObject, triPath As String) As UInteger
        If Not IsNothing(target.ExtraDataList) Then
            For Each ref As NiRef In target.ExtraDataList.References
                Dim ed As NiStringExtraData = TryCast(Blocks(ref.Index), NiStringExtraData)
                ' S6 audit r3 au-25: the game's name equality (folds case): an existing "BodyTri" is the one the game reads, it is replaced
                If Not IsNothing(ed) AndAlso MismoNombreDeExtraData(ed.Name?.String, "BODYTRI") Then
                    ed.StringData.String = triPath
                    Return ref.Index
                End If
            Next
        End If

        Dim triExtraData As New NiStringExtraData With {
            .Name = New NiStringRef("BODYTRI"),
            .StringData = New NiStringRef(triPath)
        }
        Dim extraDataId As UInteger = AddBlock(triExtraData)

        If IsNothing(target.ExtraDataList) Then
            target.ExtraDataList = New NiBlockRefArray(Of NiExtraData)
        End If
        target.ExtraDataList.AddBlockRef(extraDataId)

        Return extraDataId
    End Function

    ''' <summary>The shapes in the ENGINE's scene traversal order: pre-order from the root node, each node's
    ''' children in their stored order (skee64 VisitObjects, NifUtils.cpp:629-647 — what GetFirstShaderType
    ''' :900-927 walks to pick "the first" geometry of a shader type). Not the block order of the file. The walk is
    ''' ObjetosEnPreorden's (the one owner of that order) from the file's root, as a NiStream read by hand has it.</summary>
    Public Function ShapesEnOrdenDeEscena() As List(Of INiShape)
        Dim root = GetRootNode()
        If root Is Nothing Then Return New List(Of INiShape)
        Return ObjetosEnPreorden({root}, escenaCargada:=False).OfType(Of INiShape)().ToList()
    End Function

    ''' <summary>The objects under the stream's first root that is a node, in pre-order and without that node: what HHS.dll walks of a NIF it opens by hand
    ''' (0x18003A750: the first top object with vt+0x18, its children, 0x18003AA30; RE-Tooling docs\wm\avisos_pieza_suelta\hhs\re.md 2).</summary>
    Friend Function DescendientesDelPrimerNodo() As IEnumerable(Of NiAVObject)
        Dim nodo = GameAttachLaw.StreamRoots(Me).OfType(Of NiNode)().FirstOrDefault()
        If nodo Is Nothing Then Return {}
        Dim todos = ObjetosEnPreorden({nodo}, escenaCargada:=False)
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("hhs-root-extra") Then Return todos
#End If
        Return todos.Skip(1)
    End Function

    ''' <summary>S6 audit r3 au-24: THE LOADED SCENE'S OBJECTS IN skee64's VisitObjects ORDER (NifUtils.cpp:629-648), walked from the objects the
    ''' model loader hangs (GameAttachLaw.LoaderRootObjects, in order: the kept root alone, or the new node's children - the new node itself,
    ''' which the walk visits first, is no object of the file: no extra data, no chain) - a child Skyrim SE's loader took out of its node is the
    ''' null child the walk skips (SseLoaderLaw.RemovedByLoader). The readers that take "the first object of the loaded 3D" the way skee does
    ''' (PrimeraExtraDataDeEscenaCargada) walk this.</summary>
    Friend Function ObjetosEnOrdenDeEscenaCargada() As IEnumerable(Of NiAVObject)
        Return ObjetosEnPreorden(GameAttachLaw.LoaderRootObjects(Me), escenaCargada:=True)
    End Function

    ''' <summary>S6 audit r3 au-24: skee64's WALK OF THE LOADED 3D FOR AN EXTRA DATA - VisitObjects (ObjetosEnOrdenDeEscenaCargada) with a
    ''' functor that asks each object NifUtils::GetExtraData(object, <paramref name="nombre"/>) (NifUtils.cpp:1189-1205: the object's extra
    ''' data of that name) and ends the walk at the first object whose extra data of that name the caller's test <paramref name="acepta"/>
    ''' takes - the functor's own test, as each skee reader writes it; an object without one, or one the test refuses, leaves the walk going
    ''' on. <paramref name="acepta"/> Nothing = any class: FindExtraData (NifUtils.cpp:939-955) stops at the first object that has one and its
    ''' caller ni_casts it after. An object reads its extra data only if it carries it after the load (ExtraDataAfterLoad). (Nothing, Nothing)
    ''' when the walk ends without one. Readers:
    ''' <list type="bullet">
    ''' <item>the BODYTRI of Skyrim SE (BodyTriLaw.De): MorphCache::ApplyMorphs (BodyMorphInterface.cpp:694-708) - a
    ''' NiStringExtraData (ni_cast) whose TRI the cache holds after CacheFile (:701-706, :791); one whose TRI does not load leaves the walk going on;</item>
    ''' <item>HighHeels.HhOffsetOf: SkeletonExtender.cpp:162, FindExtraData(objectRoot, "HH_OFFSET") then ni_cast to NiFloatExtraData - the
    ''' first of any class decides.</item>
    ''' <item>GameAttachLaw.WholeMountOf (Fallout 4's Prn: 0x140360210 visits the clone in preorder, GetExtraData on each object, the first
    ''' object with one decides).</item>
    ''' </list>
    ''' Each object's extra data of that name is ExtraDataDeNombre's: the engine's GetExtraData, both games (the first of the object's list,
    ''' names folding case).</summary>
    Public Function PrimeraExtraDataDeEscenaCargada(nombre As String, Optional acepta As Func(Of NiExtraData, Boolean) = Nothing) As (Objeto As NiAVObject, Dato As NiExtraData)
        If Blocks Is Nothing Then Return (Nothing, Nothing)
        For Each o In ObjetosEnOrdenDeEscenaCargada()
            Dim ed = ExtraDataDeNombre(Me, o, nombre)
            If ed Is Nothing Then Continue For
            If acepta Is Nothing OrElse acepta(ed) Then Return (o, ed)
        Next                                                                ' the test refused the object's one: the walk goes on
        Return (Nothing, Nothing)
    End Function

    ''' <summary>S6 audit r3 au-25: NiObjectNET::GetExtraData(name) ON ONE OBJECT AS THE GAME LOADS IT, both games - the one owner of every
    ''' reader of an object's extra data by name (the library's laws, NPC Manager's skee and F4EE readers): the FIRST extra data of the
    ''' object's list whose name is <paramref name="nombre"/> (MismoNombreDeExtraData). RE-Tooling docs\s6\impl\re\out:
    ''' <list type="bullet">
    ''' <item>Skyrim SE (au25_getextradata.txt): LinkObject 0x140EEA710 adds the links in the file's order (AddExtraData 0x140EEAD40 ->
    ''' InsertExtraData 0x140EEB530), which keeps the array sorted by the name's pointer and DISCARDS a later one whose name is the same pointer
    ''' (0x140EEB658 -> 0x140EEB6A5); GetExtraData 0x140EEAE90 searches it - the first of the file's list.</item>
    ''' <item>Fallout 4 1.11.240 (au25_fo4_getextradata.txt): every extra data kept in the file's order, none discarded; GetExtraData
    ''' 0x1416BD5D0 -> 0x1416BC3A0 searches linearly and returns the first that matches (0x1416BC3E5..41E) - the first of the file's list.</item>
    ''' </list>
    ''' Nothing when the object carries no extra data after the load (SseLoaderLaw.OwnChainAndExtraAfterLoad: a geometry Skyrim SE's loader
    ''' built or took out of its node) or has none of that name; a link outside the blocks, or to a block NiflySharp reads as no NiExtraData,
    ''' is passed. (A NULL name gets "ED%03d" from AddExtraData, 0x140EEAD40: no reader of the app asks for such a name.)</summary>
    Public Shared Function ExtraDataDeNombre(nif As NifFile, o As NiObjectNET, nombre As String) As NiExtraData
        If nif?.Blocks Is Nothing OrElse o?.ExtraDataList?.References Is Nothing Then Return Nothing
        If Not SseLoaderLaw.OwnChainAndExtraAfterLoad(o, nif) Then Return Nothing
        For Each r In o.ExtraDataList.References
            If r Is Nothing OrElse r.Index < 0 OrElse r.Index >= nif.Blocks.Count Then Continue For
            Dim ed = TryCast(nif.Blocks(r.Index), NiExtraData)
            If ed IsNot Nothing AndAlso MismoNombreDeExtraData(ed.Name?.String, nombre) Then Return ed
        Next
        Return Nothing
    End Function

    ''' <summary>ExtraDataDeNombre on this NIF.</summary>
    Public Function ExtraDataDeNombre(o As NiObjectNET, nombre As String) As NiExtraData
        Return ExtraDataDeNombre(Me, o, nombre)
    End Function

    ''' <summary>S6 audit r3 au-25 (coordinator 6-dec-2026, under the user's "leer como RaceMenu/LooksMenu"): GetExtraData(name) ON THE
    ''' LOADED MODEL'S ROOT, both games - the one owner of the readers that ask the model's root alone:
    ''' <list type="bullet">
    ''' <item>BodyTriLaw.DeLaRaiz - Fallout 4's F4EE BodyMorphProcessor::Process (BodyMorphInterface.cpp:1350-1356:
    ''' *root then GetExtraData("BODYTRI")). F4EE replaces f4se's g_TESProcessor ([0x1430EB390], SetModelProcessor :1345-1347), whose
    ''' Process is vt+8; the model loader 0x1417B39B0 stores the model's root in its output (0x1417B3D16..3D22) and calls that Process with
    ''' root** = the output (0x1417B3D46..3D6A). RE-Tooling docs\s6\impl\re\out\au25_f4ee_raiz.txt.</item>
    ''' <item>GameAttachLaw.WholeMountOf, Skyrim SE's Prn (GetExtraData on the clone's own list, 0x14021F44F).</item>
    ''' </list>
    ''' The root is GameAttachLaw.LoaderKeptRoot (the file's root the loader keeps); when the loader builds a new node there is nothing:
    ''' that node is constructed with no extra data. The extra data is ExtraDataDeNombre's (the first of the root's list, names folding
    ''' case).</summary>
    Public Function ExtraDataDeRaizCargada(nombre As String) As NiExtraData
        Return ExtraDataDeNombre(Me, TryCast(GameAttachLaw.LoaderKeptRoot(Me), NiObjectNET), nombre)
    End Function

    ''' <summary>S6 audit r3 au-25: THE GAME'S EQUALITY OF TWO EXTRA DATA NAMES, the one owner (readers - ExtraDataDeNombre, HasPrecombinedData's
    ''' NiUnknown names - and the writers that look up their own extra data to replace or purge it). Both games intern the name in a
    ''' BSFixedString pool that folds case, so names that differ only in case are ONE string (RE-Tooling docs\s6\impl\re\out\
    ''' au25_pool_mayusculas.txt): Skyrim SE hashes each byte with a..z raised (CRC-16, 0x140EB0F90 at 0x140EB0FD0..0FE2) and compares with
    ''' _stricmp (0x140EB2C20); Fallout 4 builds with 0x14167C1E0 in mode 0, tolower (0x14167DDB0..DDD9) and _stricmp (0x14167DAE0). The fold
    ''' is the ASCII letters' (a..z / A..Z: the hash's range and the C locale's tolower / _stricmp); any other character compares as it is.
    ''' A NULL name equals no name.</summary>
    Public Shared Function MismoNombreDeExtraData(a As String, b As String) As Boolean
        If a Is Nothing OrElse b Is Nothing OrElse a.Length <> b.Length Then Return False
#If DEBUG Then
        ' ParityGate whole-mount-law [wm-case] directed mutant: the extra's name compared exactly
        If Fo4GBufferConstants.GateMutantOn("wm-case-exact") Then Return String.Equals(a, b, StringComparison.Ordinal)
#End If
        For i = 0 To a.Length - 1
            Dim x = a(i), y = b(i)
            If x >= "A"c AndAlso x <= "Z"c Then x = ChrW(AscW(x) + 32)
            If y >= "A"c AndAlso y <= "Z"c Then y = ChrW(AscW(y) + 32)
            If x <> y Then Return False
        Next
        Return True
    End Function

    ''' <summary>skee64's VisitObjects ORDER, the one owner (NifUtils.cpp:629-648): from each of <paramref name="raices"/> in order, the object,
    ''' then - a node (GetAsNiNode) - its children in the order of their array, a null child skipped (m_children up to m_emptyRunStart,
    ''' `if (object)`): pre-order, the node before its children. Only NiAVObjects (VisitObjects takes a NiAVObject*; nif.xml declares a
    ''' node's Children as Ref&lt;NiAVObject&gt;): a link to another class, or outside the blocks, is a null child. Each object once: an object
    ''' two parents list is met again later in the walk, after its first visit, and a cycle of the file's links ends there.
    ''' <paramref name="escenaCargada"/>: the scene Skyrim SE's model loader left - a child it took out of its node (P-V-1, SetAt(i, null)
    ''' 0x14101BB89..B94) is a null child.</summary>
    Private Iterator Function ObjetosEnPreorden(raices As IEnumerable(Of NiObject), escenaCargada As Boolean) As IEnumerable(Of NiAVObject)
        Dim vistos As New HashSet(Of NiObject)(System.Collections.Generic.ReferenceEqualityComparer.Instance)
        Dim pila As New Stack(Of NiAVObject)
        Dim apilar = Sub(lista As IList(Of NiAVObject))
                         For i = lista.Count - 1 To 0 Step -1                          ' the stack pops them in their order
                             pila.Push(lista(i))
                         Next
                     End Sub
        apilar(raices.Select(Function(r) TryCast(r, NiAVObject)).Where(Function(r) r IsNot Nothing).ToList())
        Dim arbol = NifLinkLaw.Arbol(Me)
        While pila.Count > 0
            Dim o = pila.Pop()
            If Not vistos.Add(o) Then Continue While
            If escenaCargada AndAlso SseLoaderLaw.RemovedByLoader(o, Me) Then Continue While
            Yield o
            Dim nodo = TryCast(o, NiNode)
            If nodo Is Nothing Then Continue While
            ' pre-S7 paso 9 (rv-36 table C, C15): skee walks the game's linked scene - the children the engine holds (NifLinkLaw: a block
            ' two parents list is under the last one only)
            Dim hijos As New List(Of NiAVObject)
            For Each ch In NifLinkLaw.EngineChildren(Me, arbol, nodo)
                Dim h = TryCast(ch, NiAVObject)
                If h IsNot Nothing Then hijos.Add(h)
            Next
            apilar(hijos)
        End While
    End Function

    ''' <summary>A NIF can hold <paramref name="text"/> as it is: it stores its texts in Latin-1 (NiflySharp, NiString.cs), and what is not in it is written as '?'.</summary>
    Public Shared Function TextFits(text As String) As Boolean
        Dim latin1 = System.Text.Encoding.Latin1
        Return String.Equals(latin1.GetString(latin1.GetBytes(text)), text, StringComparison.Ordinal)
    End Function

    ''' <summary>The material path the NIF declares for <paramref name="shap"/>: the Name of its BSShaderProperty, corrected
    ''' (FO4UnifiedMaterial_Class.CorrectMaterialPath) and without <see cref="MaterialsPrefix"/>; "" without a shader. The one place that
    ''' derives it: GetRelatedMaterial loads the shape's material from it, and ShapeMaterialOverrides.ApplyMaterialSwap looks every
    ''' substitution up by it - the engine's [prop+0x10], which no pass renames outside a SCOL member clone (0x140256677, resultado5 R1).</summary>
    Public Function NifMaterialPath(shap As INiShape) As String
        Dim shad = TryCast(GetShader(shap), BSShaderProperty)
        If shad Is Nothing Then Return ""
        Return FO4UnifiedMaterial_Class.CorrectMaterialPath(shad.Name.String).StripPrefix(MaterialsPrefix)
    End Function

    Public Function GetRelatedMaterial(shap As INiShape) As RelatedMaterial_Class
        Dim prefix = MaterialsPrefix
        Dim shad = GetShader(shap)

        ' Sin shader: material vacío desde shader nulo
        If IsNothing(shad) Then
            Dim mat As New FO4UnifiedMaterial_Class
            mat.Create_From_Shader(Me, shap, New BSLightingShaderProperty)
            Return New RelatedMaterial_Class With {.material = mat, .path = ""}
        End If

        ' Extraer solo lo que difiere entre tipos de shader
        Dim matType As Type
        Dim createFromShader As Action(Of FO4UnifiedMaterial_Class)

        Select Case shad.GetType
            Case GetType(BSLightingShaderProperty)
                Dim typed = CType(shad, BSLightingShaderProperty)
                matType = GetType(BGSM)
                createFromShader = Sub(m) m.Create_From_Shader(Me, shap, typed)
            Case GetType(BSEffectShaderProperty)
                Dim typed = CType(shad, BSEffectShaderProperty)
                matType = GetType(BGEM)
                createFromShader = Sub(m) m.Create_From_Shader(Me, shap, typed)
            Case Else
#If DEBUG Then
                Debugger.Break()
#End If
                Throw New Exception
        End Select

        Dim fullpath = NifMaterialPath(shap)


        Dim material As New FO4UnifiedMaterial_Class
        ' A named material file that does not resolve: the engine skips ApplyMaterialData (Fallout4.exe 0x1402565BE)
        ' and the shape keeps its NIF inline shader and alpha. Build from the shader; KEEP .path so a save does not
        ' erase the material name the NIF carries.
        If fullpath = "" OrElse Not MaterialResolver.IsMaterialFileResolvable(prefix & fullpath) Then
            createFromShader(material)
        Else
            ' Pass shap+Me so Deserialize can: (a) seed the three alpha fields from the NIF's
            ' NiAlphaProperty before applying the canonical-vs-Unknown rule (BGSM canonical
            ' wins, BGSM Unknown defers to NIF); (b) seed the block's Shader Type and bit 17, the inputs of
            ' FO4UnifiedMaterial_Class.NifShaderType (the factory's cascade with the file, the block's field without it).
            material.Deserialize(prefix & fullpath, matType, shap, Me)
        End If

        Return New RelatedMaterial_Class With {.material = material, .path = fullpath}
    End Function

    ''' <summary>Writes in the block of <paramref name="shap"/> ITS material (<see cref="MaterialDe"/>): no caller can give it another shape's.</summary>
    Public Sub SetRelatedMaterial(shap As INiShape)
        Dim suyo = MaterialDe(shap)
        If suyo Is Nothing Then Throw New InvalidOperationException($"SetRelatedMaterial on a shape without a material ('{shap?.Name?.String}').")
        Dim mat = suyo.material
        Dim MatPath = FO4UnifiedMaterial_Class.CorrectMaterialPath(suyo.path).StripPrefix(MaterialsPrefix)


        Dim shad = GetShader(shap)

        ' CONTRATO, y TIRA — no `Exit Sub`. GetRelatedMaterial (el LECTOR, arriba) sí tolera el shader
        ' nulo y sintetiza un material vacío; este es el ESCRITOR y su único caller es el camino de
        ' GUARDAR de WM (Editor_Form.Revisa_Material), que devuelve Boolean. Tragarlo en silencio haría
        ' que el usuario apriete Save, la UI cierre como si hubiera guardado, y el material no se escriba
        ' en ninguna parte. Lector con guard + escritor que traga = 00-reglas-paridad-canonica.
        ' El caller filtra las helper shapes ANTES y con aviso; esto es la red, no la política.
        If shad Is Nothing Then
            Throw New InvalidOperationException(
                $"SetRelatedMaterial on a shape with no BSShaderProperty ('{shap?.Name?.String}'). " &
                "It is a helper shape (collision/marker): the caller must filter it out first.")
        End If

        Select Case Config_App.Current.Game
            Case Config_App.Game_Enum.Fallout4
                Select Case shad.GetType
                    Case GetType(BSLightingShaderProperty)
                        DirectCast(shad, BSShaderProperty).Name.String = MatPath
                    Case GetType(BSEffectShaderProperty)
                        DirectCast(shad, BSEffectShaderProperty).Name.String = MatPath
                    Case Else
#If DEBUG Then
                        Debugger.Break()
#End If
                        Throw New Exception
                End Select
                ' FO4 path does not rewrite the full inline shader (the BGSM file owns it),
                ' but the NiAlphaProperty is shape-local — the BGSM serializer cannot carry
                ' the AlphaBlend on/off bit independently from the factors (Unknown's bytes
                ' are hardcoded by MaterialLib). The renderer (OS/NifSkope) reads from
                ' NiAlphaProperty, so we must sync the shape-local alpha state here too.
                mat.WriteAlphaPropertyToShape(shap, Me)

                ' Y EL SHADER TYPE CON LOS BITS QUE LO DECIDEN (decision 19-oct (b)): con el .bgsm el CK guarda la clase del factory y los
                ' flags mergeados (SaveBinary CK 0x142BD96C0, BSShaderProperty::SaveBinary CK 0x142BC3171..3181). Escritor unico:
                ' EscribirTipoEnBloque. El resto del shader inline no se toca (lo sigue mandando el archivo).
                Dim lighting = TryCast(shad, BSLightingShaderProperty)
                If lighting IsNot Nothing AndAlso TypeOf mat.Underlying_Material Is BGSM Then mat.EscribirTipoEnBloque(Me, lighting)

                ' Y EL BIT Cast_Shadows, POR EL MISMO MOTIVO QUE EL ALPHA: es shape-local y el archivo
                ' de material NO puede llevarlo. Sin esto el flag se LEIA del NIF (Deserialize lo siembra en
                ' `_castShadowsDelNif`) y no se ESCRIBIA NUNCA en Fallout 4 — el usuario lo cambiaba en la
                ' UI, guardaba, y al recargar volvia el valor viejo. Lector sin escritor: ver
                ' 00-reglas-paridad-canonica-como-no-cagarla.
                '
                ' SOLO PARA EL EFFECT SHADER (.bgem), a proposito. Un .bgsm SI tiene el campo
                ' CastShadows y es su duenio —el material es reemplazo total del NIF—, asi que escribir
                ' ademas el bit del shader duplicaria la sede del dato y moveria bytes de todo NIF con
                ' BGSM sin que nadie lo haya pedido. El .bgem no tiene ese campo: para el, el bit del NIF
                ' es la UNICA sede posible, que es justamente por lo que se abrio este camino.
                If TypeOf shad Is BSEffectShaderProperty Then
                    FO4UnifiedMaterial_Class.EscribirCastShadowsEnShader(shad, mat.CastShadows, fo4:=True)
                End If
            Case Config_App.Game_Enum.Skyrim
                EscribirMaterialEnShader(shap, shad, mat)
                DirectCast(shad, BSShaderProperty).Name.String = MatPath   ' común a ambos cases
        End Select
    End Sub

    ''' <summary>
    ''' Fix de build: el engine (FO4/SSE) resuelve el material de una shape leyendo el Name del
    ''' shader como path relativo a Data\, por lo que DEBE empezar con "Materials\" (las NIF vanilla
    ''' siempre lo llevan). WM guarda el path pelado internamente — ver SetRelatedMaterial, que hace
    ''' CorrectMaterialPath y luego StripPrefix(MaterialsPrefix) — así que una NIF grabada directo
    ''' desde ese estado se ve bien in-app (GetRelatedMaterial le vuelve a poner el prefijo al leer)
    ''' pero deja al engine buscando en Data\&lt;path pelado&gt; y el material nunca carga. Llamar
    ''' esto justo antes de grabar una NIF destinada al juego garantiza que cada Name lleve el prefijo.
    ''' Idempotente: no-op si el Name ya contiene el ancla "materials\" — tal cual la resuelve el
    ''' engine, sea prefijo limpio ("Materials\...") o path absoluto de build ("C:\...\Data\materials\...");
    ''' en ambos casos preservamos los bytes originales. Salta shapes cuyo shader no tiene material
    ''' (Name vacío) para no inventar uno. Sólo antepone cuando NO hay ancla (p.ej. "ManoloCloned\...").
    ''' </summary>
    Public Sub EnsureMaterialPrefixForGame()
        Dim anchor = MaterialsPrefix.ToLowerInvariant()   ' "materials\"
        For Each shap In NifShapes
            Dim shad = TryCast(GetShader(shap), BSShaderProperty)
            If shad Is Nothing OrElse shad.Name Is Nothing Then Continue For
            Dim name = shad.Name.String
            If String.IsNullOrEmpty(name) Then Continue For
            ' Ya trae el ancla (prefijo limpio o path absoluto): el engine la resuelve → no-op.
            If name.Replace("/"c, "\"c).ToLowerInvariant().Contains(anchor) Then Continue For
            ' Sin ancla: el engine buscaría en Data\<path pelado> y no encontraría el .bgsm/.bgem.
            shad.Name.String = MaterialsPrefix & name.TrimStart("\"c)
        Next
    End Sub

    ''' <summary>Escribe el NIF ENCIMA del que ya está. SIN copia de seguridad: éste es el camino de la
    ''' SALIDA REGENERABLE — el horneado escribe uno por NPC (miles por corrida) y el build de Wardrobe
    ''' Manager uno por peso por prenda. Para el guardado de un proyecto desde un editor, que es dato del
    ''' usuario, está <see cref="Save_As_Manolo_ConCopia"/>.</summary>
    Public Sub Save_As_Manolo(Filename As String, Overwrite As Boolean)
        RefusePrecombinedView()
        If IO.File.Exists(Filename) AndAlso Overwrite = False Then
            If MsgBox("NIF File already exists, replace?", vbYesNo, "Warning") = MsgBoxResult.No Then
                Exit Sub
            End If
        End If
        ' ⛔ El chequeo del codigo de retorno va ADENTRO del cuerpo. Afuera, el helper daria la escritura
        ' por buena (no hubo excepcion), borraria la copia, y recien despues saldria el Throw: NIF
        ' truncado y sin respaldo.
        BSA_BA2_Library_DLL.EscrituraEnElLugar.Escribir(
            Filename,
            Sub(fs)
                PrepararGuardadoComoElMotor()
                If MyBase.Save(fs) <> 0 Then Throw New Exception("Error saving NIF")
            End Sub)
    End Sub

    ''' <summary>pre-S7 paso 14a, P8-b (propuesta_pre_s7.md §2.5 F1-6; rv-69 / rv-70; decision del usuario del 4-dic,
    ''' pre_s7\decisiones_usuario.md:82: el guardado COMUN, un solo dueno): the engine's link of children WRITTEN in the file before
    ''' NiflySharp's save (<c>NifFile.Save</c>: FinalizeData, RemoveUnreferencedBlocks, PrettySortBlocks, NifFile.cs:356-371) -
    ''' <see cref="NifLinkLaw.EscribirEnlaceDelMotor"/>, the law of re_dospadres §1.1 (each block hangs from the LAST NiNode that links it,
    ''' the former parent's slot null; a reference out of range null; a NiSwitchNode's index the effective one). Afterwards every block has
    ''' ONE parent in the file too, so neither the reorder of the children that the save keeps (P-ORDEN, decision of 4-dic: as today, as
    ''' Outfit Studio; SortGraph NifFile.cs:1718) nor the preorder renumbering can change which parent a block hangs from: the file read back
    ''' links the same tree (ParityGate nif-link-law [ln-save]). Called by the three saves every NIF goes through (the bake FaceGenBuilder,
    ''' «Save scene NIF», Wardrobe Manager and the Tools): <see cref="Save_As_Manolo"/>, <see cref="Save_As_Manolo_ConCopia"/> and
    ''' <see cref="Save_To_Bytes_Manolo"/> with <c>normalizar</c> True (with False it is the simulation that must not touch the live NIF,
    ''' NifContent_ShaderFamily: the same criterion «without the save's normalizations»). Like the sort, it writes the live NIF: after the
    ''' save the editor holds the link the engine sees. Debug switch <c>p8b-off</c> (the A/B of the bake and of «Save scene NIF»: with the
    ''' corpus' 0 blocks under two parents, 0 reset indices and 0 NiSwitchNode in a facegendata NIF, the files are the same byte for byte).</summary>
    Private Sub PrepararGuardadoComoElMotor()
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("p8b-off") Then Return
#End If
        NifLinkLaw.EscribirEnlaceDelMotor(Me)
    End Sub

    ''' <summary>Igual, pero con copia previa y restauración automática: el guardado de un proyecto desde
    ''' el editor, o una exportación a una ruta que eligió el usuario. NO se usa en horneado ni en build.
    ''' <para><paramref name="lote"/> OPCIONAL: cuando este NIF es una ETAPA del guardado de un proyecto
    ''' de Wardrobe Manager (`.osd` + `.nif` + `.hht` + `.xml` de SMP + `.osp`), la copia de seguridad no se
    ''' borra al terminar ESTE archivo sino al confirmarse el conjunto — asi un fallo en una etapa posterior
    ''' puede devolver tambien a esta. Con <c>Nothing</c> (el default) la conducta es EXACTAMENTE la de
    ''' antes: <c>GuardarConCopia</c> a secas. Ver <c>EscrituraEnElLugar.NuevoLote</c>.</para></summary>
    Public Sub Save_As_Manolo_ConCopia(Filename As String, Overwrite As Boolean,
                                       Optional lote As BSA_BA2_Library_DLL.EscrituraEnElLugar.LoteConCopias = Nothing)
        RefusePrecombinedView()
        If IO.File.Exists(Filename) AndAlso Overwrite = False Then
            If MsgBox("NIF File already exists, replace?", vbYesNo, "Warning") = MsgBoxResult.No Then
                Exit Sub
            End If
        End If
        ' Ver Save_As_Manolo: el codigo de retorno se mira ADENTRO del cuerpo para que la restauracion
        ' automatica de GuardarConCopia se entere.
        BSA_BA2_Library_DLL.EscrituraEnElLugar.GuardarConCopia(
            Filename,
            Sub(fs)
                PrepararGuardadoComoElMotor()
                If MyBase.Save(fs) <> 0 Then Throw New Exception("Error saving NIF")
            End Sub,
            lote)
    End Sub

    ''' <summary>Serialize the NIF to a byte array (in-memory save) — used by headless bakes/compares that
    ''' don't want a disk file. Mirrors Save_As_Manolo but to a MemoryStream via NifFile.Save(Stream).</summary>
    ''' <param name="normalizar">False = NO aplicar las dos normalizaciones que NifFile.Save hace EN EL LUGAR sobre el
    ''' NIF vivo (NiflySharp NifFile.cs:367-371): RemoveUnreferencedBlocks y PrettySortBlocks. Las dos cambian los
    ''' indices de los bloques. Lo usa la simulacion de la conversion de shader: no puede alterar el NIF del editor si
    ''' el usuario cancela, y necesita que los indices de la copia coincidan con los del vivo. Default True = la
    ''' conducta de siempre.</param>
    Public Function Save_To_Bytes_Manolo(Optional normalizar As Boolean = True) As Byte()
        RefusePrecombinedView()
        Using ms As New IO.MemoryStream()
            If normalizar Then PrepararGuardadoComoElMotor()                                     ' pre-S7 paso 14a (P8-b): only with the save's normalizations
            If MyBase.Save(ms, New NiflySharp.NifFileSaveOptions With {.RemoveUnreferencedBlocks = normalizar, .SortBlocks = normalizar}) <> 0 Then Throw New Exception("Error saving NIF to bytes")
            Return ms.ToArray()
        End Using
    End Function

    ''' <summary>Runs a change on this NIF; if it throws, the blocks, the header and the materials go back to what they were and the exception goes on.
    ''' The blocks are the SAME objects, with the state they had: the editor's Cancel holds its shape's blocks by reference (BloquesAnotados). The
    ''' header is the same object too, with every field it had: NiHeader.Clone leaves out what depends on the blocks, and two of those are not
    ''' rebuilt - the roots of the footer and the group sizes, which have no setter.</summary>
    Public Sub ConReversion(cambio As Action)
        Dim suyos = Blocks.ToList(), antes = DirectCast(Clone(), NiflySharp.NifFile), materiales As New Dictionary(Of INiShape, RelatedMaterial_Class)(_materiales, _materiales.Comparer)
        Dim encabezado = Header, suEstado = CamposDe(encabezado.GetType()).Select(Function(f) (Campo:=f, Valor:=ListaPropia(f.GetValue(encabezado)))).ToList()
        Try
            cambio()
        Catch
            For i = 0 To suyos.Count - 1
                CopiarEstado(antes.Blocks(i), suyos(i))
            Next
            Header = encabezado
            For Each c In suEstado
                c.Campo.SetValue(encabezado, c.Valor)
            Next
            Blocks = suyos
            LinkGeometryData()   ' the copied state points to the copies' geometry data
            _materiales = materiales
            Throw
        End Try
    End Sub

    ''' <summary>Every field of <paramref name="origen"/>, those of its base classes included, into <paramref name="destino"/> (the same class).</summary>
    Private Shared Sub CopiarEstado(origen As INiObject, destino As INiObject)
        If origen.GetType() IsNot destino.GetType() Then Throw New InvalidOperationException($"{destino.GetType().Name} was copied as {origen.GetType().Name}.")
        For Each f In CamposDe(destino.GetType())
            f.SetValue(destino, f.GetValue(origen))
        Next
    End Sub

    ''' <summary>Every instance field of <paramref name="t"/>, private ones and those of its base classes included.</summary>
    Private Shared Iterator Function CamposDe(t As Type) As IEnumerable(Of Reflection.FieldInfo)
        While t IsNot Nothing
            For Each f In t.GetFields(Reflection.BindingFlags.Instance Or Reflection.BindingFlags.Public Or Reflection.BindingFlags.NonPublic Or Reflection.BindingFlags.DeclaredOnly)
                Yield f
            Next
            t = t.BaseType
        End While
    End Function

    ''' <summary>A list as another list with the same elements, which changing the first does not change; anything else as it is.</summary>
    Private Shared Function ListaPropia(valor As Object) As Object
        Return If(TypeOf valor Is System.Collections.IList, Activator.CreateInstance(valor.GetType(), valor), valor)
    End Function

    ''' <summary>
    ''' Shapes del NIF, o vacio si todavia no se cargo ninguno. <c>NifFile.GetShapes</c> hace
    ''' `Blocks.OfType(...)` sin guard y tira ArgumentNullException con un
    ''' Nifcontent recien construido — justo el estado de un sliderset antes de Load_and_Check_Shapedata.
    ''' Los callers lo usan como "dame las shapes que haya" (p. ej. el guard
    ''' `Not IsNothing(NIFContent.NifShapes)` de EnsureShapeDataLookupCacheCore, que al evaluar la
    ''' propiedad se llevaba por delante el chequeo que pretendia hacer).
    ''' </summary>
    Public ReadOnly Property NifShapes As IEnumerable(Of NiflySharp.INiShape)
        Get
            If Me.Blocks Is Nothing Then Return Array.Empty(Of NiflySharp.INiShape)()
            Return Me.GetShapes
        End Get
    End Property

    ''' <summary>Borra la shape y lo que quede sin referenciar. ANTES saca de las secuencias los ControlledBlock que
    ''' la animan y su entrada de todo NiDefaultAVObjectPalette (ley inversa de CopiarAnimacionAlClon, misma regla
    ''' de match): si no, esos bloques siguen referenciando sus controllers —que por eso no se van con
    ''' RemoveUnreferencedBlocks— con un NodeName que ya no existe y un palette que apunta a un puntero invalido.
    ''' Vale para TODOS los llamadores (WM y el export de escena de NPC Manager).
    ''' <para>La shape y su clausura se van con <see cref="RemoveShapeAndOrphanClosure"/> (consciente de ciclos: el
    ''' shader con controller ya no queda huérfano por el Target de su propio controller); el barrido de archivo entero
    ''' que seguía se conserva para no cambiar la conducta con los huérfanos PREEXISTENTES del NIF.</para>
    ''' <para>Su material (<see cref="MaterialDe"/>) se va con ella.</para></summary>
    Public Sub RemoveShape_Manolo(Shape As INiShape)
        _materiales.Remove(Shape)
        QuitarAnimacionDeShape(Shape)
        RemoveShapeAndOrphanClosure(Shape)
        Me.RemoveUnreferencedBlocks()
    End Sub
    Public Shared Sub Merge_Shapes_Original(DestNif As Nifcontent_Class_Manolo, SrcNif As Nifcontent_Class_Manolo, MergeClothesData As Boolean)
        SrcNif.GetRootNode().Name.String = "Scene Root"
        ' BSClothExtraData is used by both FO4 and SSE (vanilla Havok); sidecar XML (HDT-SMP) is handled separately by SliderSet_Class
        If Not MergeClothesData Then SrcNif.RemoveBlocksOfType(Of BSClothExtraData)()
        SrcNif.RemoveUnreferencedBlocks()
        For Each shap In SrcNif.GetShapes.ToList
            DestNif.CloneShape_Original(shap, shap.Name.String, SrcNif)
        Next
        If MergeClothesData Then CloneRootClothExtraData(DestNif, SrcNif)

    End Sub

    Private Shared Sub CloneRootClothExtraData(DestNif As Nifcontent_Class_Manolo, SrcNif As Nifcontent_Class_Manolo)
        Dim destRoot = DestNif.GetRootNode()
        Dim srcRoot = SrcNif.GetRootNode()
        If IsNothing(destRoot) OrElse IsNothing(srcRoot) Then Exit Sub

        Dim sourceCloth = GetRootExtraData(srcRoot, SrcNif).OfType(Of BSClothExtraData).ToList()
        If sourceCloth.Count = 0 Then
            sourceCloth = SrcNif.Blocks.OfType(Of BSClothExtraData).ToList()
        End If
        If sourceCloth.Count = 0 Then Exit Sub

        Dim destCloth = GetRootExtraData(destRoot, DestNif).OfType(Of BSClothExtraData).ToList()
        If destCloth.Count > 0 Then
            MsgBox("The destination mesh already has physics. Physics from the merged mesh will be omitted.", vbInformation, "Merge Physics")
            Exit Sub
        End If

        If IsNothing(destRoot.ExtraDataList) Then destRoot.ExtraDataList = New NiBlockRefArray(Of NiExtraData)

        For Each srcCloth In sourceCloth
            Dim cloned = TryCast(srcCloth.Clone(), BSClothExtraData)
            If IsNothing(cloned) Then Continue For
            If Not IsNothing(cloned.NextExtraData) Then cloned.NextExtraData.Clear()

            Dim blockId = DestNif.AddBlock(cloned)
            destRoot.ExtraDataList.AddBlockRef(blockId)

            If IsNothing(destRoot.ExtraData) Then
                destRoot.ExtraData = New NiBlockRef(Of NiExtraData) With {
                    .Index = blockId
                }
            End If
        Next
    End Sub

    ''' <summary>Copia el/los BSClothExtraData del root de <paramref name="srcNif"/> al root de Me.
    ''' Versión NO-interactiva (sin MsgBox) e IDEMPOTENTE de <see cref="CloneRootClothExtraData"/>:
    ''' si Me ya tiene un BSClothExtraData en el root, no hace nada. La usa el FaceGen bake para
    ''' preservar el cloth-physics del pelo (CloneShape_Original no transfiere el cloth extradata
    ''' porque es extradata del ROOT, no de la shape). El bloque es un blob HKX self-contained
    ''' (refs por índice a su propio hkaSkeleton), así que clonarlo tal cual es válido en el destino.</summary>
    Public Sub TransferRootClothExtraDataFrom(srcNif As Nifcontent_Class_Manolo)
        If srcNif Is Nothing Then Exit Sub
        Dim destRoot = Me.GetRootNode()
        If IsNothing(destRoot) Then Exit Sub

        Dim sourceCloth = srcNif.Blocks.OfType(Of BSClothExtraData).ToList()
        If sourceCloth.Count = 0 Then Exit Sub

        ' Idempotente: si el root del destino ya tiene cloth, no duplicar.
        Dim destCloth = GetRootExtraData(destRoot, Me).OfType(Of BSClothExtraData).ToList()
        If destCloth.Count > 0 Then Exit Sub

        If IsNothing(destRoot.ExtraDataList) Then destRoot.ExtraDataList = New NiBlockRefArray(Of NiExtraData)
        For Each srcCloth In sourceCloth
            Dim cloned = TryCast(srcCloth.Clone(), BSClothExtraData)
            If IsNothing(cloned) Then Continue For
            If Not IsNothing(cloned.NextExtraData) Then cloned.NextExtraData.Clear()
            Dim blockId = Me.AddBlock(cloned)
            destRoot.ExtraDataList.AddBlockRef(blockId)
            If IsNothing(destRoot.ExtraData) Then
                destRoot.ExtraData = New NiBlockRef(Of NiExtraData) With {.Index = blockId}
            End If
        Next
    End Sub

    Public Const SmpPhysicsExtraDataName As String = "HDT Skinned Mesh Physics Object"

    ''' <summary>True si el NiStringExtraData es el vínculo de física HDT-SMP de Skyrim (por nombre exacto).</summary>
    Private Shared Function IsSmpPhysicsExtraData(ed As NiStringExtraData) As Boolean
        Return ed IsNot Nothing AndAlso ed.Name IsNot Nothing AndAlso
               String.Equals(ed.Name.String, SmpPhysicsExtraDataName, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>Copia el NiStringExtraData "HDT Skinned Mesh Physics Object" (el vínculo HDT-SMP de
    ''' Skyrim: su StringData es la ruta Data-relative al XML de física) del ROOT de <paramref name="srcNif"/>
    ''' al root de Me. Paralelo SSE de <see cref="TransferRootClothExtraDataFrom"/> (que preserva el cloth de
    ''' FO4): el bake reconstruye el root desde cero y CloneShape_Original solo preserva el extradata de la
    ''' SHAPE, así que sin esto el vínculo SMP —que cuelga del ROOT— se pierde y el motor nunca carga el XML,
    ''' dejando el pelo sin física. IDEMPOTENTE: si el root del destino ya tiene el vínculo, no duplica (varias
    ''' partes fuente —pelo + hairline— suelen apuntar al mismo XML). Filtrado POR NOMBRE: no toca BODYTRI ni
    ''' otros NiStringExtraData. El XML NO se copia: la ruta es fija y ya está instalada con el mod. Reconstruye
    ''' el bloque (Name/StringData) en vez de Clone() para ser cross-file safe con la string table.</summary>
    Public Sub TransferRootSmpExtraDataFrom(srcNif As Nifcontent_Class_Manolo)
        If srcNif Is Nothing Then Exit Sub
        Dim destRoot = Me.GetRootNode()
        Dim srcRoot = srcNif.GetRootNode()
        If IsNothing(destRoot) OrElse IsNothing(srcRoot) Then Exit Sub

        ' Solo el NiStringExtraData de física SMP colgado del ROOT del source (no BODYTRI ni otros strings).
        Dim srcSmp = GetRootExtraData(srcRoot, srcNif).OfType(Of NiStringExtraData).FirstOrDefault(AddressOf IsSmpPhysicsExtraData)
        If IsNothing(srcSmp) Then Exit Sub

        ' Idempotente: si el root del destino ya tiene el vínculo SMP, no duplicar.
        If GetRootExtraData(destRoot, Me).OfType(Of NiStringExtraData).Any(AddressOf IsSmpPhysicsExtraData) Then Exit Sub

        Dim cloned As New NiStringExtraData With {
            .Name = New NiStringRef(SmpPhysicsExtraDataName),
            .StringData = New NiStringRef(If(srcSmp.StringData?.String, ""))
        }
        If IsNothing(destRoot.ExtraDataList) Then destRoot.ExtraDataList = New NiBlockRefArray(Of NiExtraData)
        Dim blockId = Me.AddBlock(cloned)
        destRoot.ExtraDataList.AddBlockRef(blockId)
        If IsNothing(destRoot.ExtraData) Then
            destRoot.ExtraData = New NiBlockRef(Of NiExtraData) With {.Index = blockId}
        End If
    End Sub

    ''' <summary>Devuelve el path (tal cual lo guarda el mod, Data-relative, p.ej.
    ''' "Data\meshes\KS Hairdo's\HDT\XML\Amor.xml") del XML de física HDT-SMP declarado por el
    ''' NiStringExtraData "HDT Skinned Mesh Physics Object" del ROOT, o Nothing si el NIF no trae ese
    ''' vínculo. Es la FUENTE AUTORITATIVA del link SMP: el sidecar same-basename es solo una convención
    ''' que no todos los mods siguen (KS Hairdos apunta a una subcarpeta). El caller resuelve el path.</summary>
    Public Function TryGetSmpPhysicsXmlPath() As String
        Dim root = Me.GetRootNode()
        If IsNothing(root) Then Return Nothing
        Dim smp = GetRootExtraData(root, Me).OfType(Of NiStringExtraData).FirstOrDefault(AddressOf IsSmpPhysicsExtraData)
        If IsNothing(smp) OrElse IsNothing(smp.StringData) Then Return Nothing
        Dim p = smp.StringData.String
        Return If(String.IsNullOrWhiteSpace(p), Nothing, p.Trim())
    End Function

    ''' <summary>Crea o actualiza el NiStringExtraData "HDT Skinned Mesh Physics Object" del ROOT para que
    ''' apunte a <paramref name="dataRelativeXmlPath"/> (el path que el motor leerá; convención KS =
    ''' "Data\meshes\...\x.xml"). Si ya existe, solo reescribe su StringData; si no, lo crea en el root.
    ''' Contraparte de <see cref="TryGetSmpPhysicsXmlPath"/>: WM lo usa al grabar/buildear para mantener el
    ''' link in-NIF sincronizado con dónde escribe el sidecar ("paths ajustados"). Sin esto, el motor lee el
    ''' path viejo del extra-data y el sidecar reubicado se ignora.</summary>
    Public Sub SetSmpPhysicsXmlPath(dataRelativeXmlPath As String)
        If String.IsNullOrWhiteSpace(dataRelativeXmlPath) Then Exit Sub
        Dim root = Me.GetRootNode()
        If IsNothing(root) Then Exit Sub

        Dim existing = GetRootExtraData(root, Me).OfType(Of NiStringExtraData).FirstOrDefault(AddressOf IsSmpPhysicsExtraData)
        If existing IsNot Nothing Then
            existing.StringData = New NiStringRef(dataRelativeXmlPath)
            Return
        End If

        Dim ed As New NiStringExtraData With {
            .Name = New NiStringRef(SmpPhysicsExtraDataName),
            .StringData = New NiStringRef(dataRelativeXmlPath)
        }
        If IsNothing(root.ExtraDataList) Then root.ExtraDataList = New NiBlockRefArray(Of NiExtraData)
        Dim blockId = Me.AddBlock(ed)
        root.ExtraDataList.AddBlockRef(blockId)
        If IsNothing(root.ExtraData) Then root.ExtraData = New NiBlockRef(Of NiExtraData) With {.Index = blockId}
    End Sub

    ''' <summary>Quita el/los NiStringExtraData "HDT Skinned Mesh Physics Object" del ROOT (si existen).
    ''' WM lo usa cuando el proyecto queda sin física (PhysicsXmlContent vacío) para no dejar un link
    ''' colgando a un XML inexistente.</summary>
    Public Sub RemoveSmpPhysicsExtraData()
        Dim root = Me.GetRootNode()
        If IsNothing(root) OrElse IsNothing(root.ExtraDataList) Then Exit Sub
        ' RemoveBlock suelta la referencia correcta (por bloque) y reindexa el resto. ⛔ Nada de RemoveBlockRef: borra
        ' por POSICION, no por indice de bloque (ver PurgarTodosLosBodyTri); con el indice de bloque soltaba OTRO extra
        ' data y RemoveUnreferencedBlocks lo borraba (Tools\ExtraDataUnlinkGate, MScoat.nif perdia la tela).
        For Each ed In GetRootExtraData(root, Me).OfType(Of NiStringExtraData).Where(AddressOf IsSmpPhysicsExtraData).ToList()
            RemoveBlock(ed)
        Next
        RemoveUnreferencedBlocks()
    End Sub

    ''' <summary>Copia el/los BSClothExtraData de <paramref name="srcNif"/> al ExtraDataList de la
    ''' SHAPE <paramref name="destShape"/> (en Me). Audit byte-fidelity vs CK: CK cuelga el cloth del
    ''' pelo de la SHAPE, no del root (256/256 NIFs FaceGen de CK; 0 en el root). CloneShape_Original
    ''' NO transfiere el cloth extradata, así que lo clonamos del NIF source y lo colgamos de la
    ''' dest-shape, replicando a CK. Idempotente: si la dest-shape ya tiene un BSClothExtraData no
    ''' duplica. Source-driven. NO setea el ref único ExtraData (igual que TransferShapeEyeCenterExtraData).</summary>
    Public Sub TransferShapeClothExtraDataFrom(srcNif As Nifcontent_Class_Manolo, destShape As INiShape)
        If srcNif Is Nothing OrElse destShape Is Nothing Then Exit Sub
        Dim destAv = TryCast(destShape, NiAVObject)
        If destAv Is Nothing Then Exit Sub

        Dim sourceCloth = srcNif.Blocks.OfType(Of BSClothExtraData).ToList()
        If sourceCloth.Count = 0 Then Exit Sub

        ' Idempotente: si la dest-shape ya tiene un BSClothExtraData, no duplicar.
        If destAv.ExtraDataList IsNot Nothing Then
            For Each di In destAv.ExtraDataList.Indices
                If di >= 0 AndAlso di < Blocks.Count AndAlso TypeOf Blocks(di) Is BSClothExtraData Then Exit Sub
            Next
        End If

        For Each srcCloth In sourceCloth
            Dim cloned = TryCast(srcCloth.Clone(), BSClothExtraData)
            If IsNothing(cloned) Then Continue For
            If Not IsNothing(cloned.NextExtraData) Then cloned.NextExtraData.Clear()
            Dim blockId = Me.AddBlock(cloned)
            If destAv.ExtraDataList Is Nothing Then destAv.ExtraDataList = New NiBlockRefArray(Of NiExtraData)
            destAv.ExtraDataList.AddBlockRef(blockId)
        Next
    End Sub

    ''' <summary>Preserva el/los BSEyeCenterExtraData('ECED') de la shape <paramref name="srcShape"/>
    ''' (en <paramref name="srcNif"/>) copiándolos al ExtraDataList de <paramref name="destShape"/> (en Me).
    ''' CloneShape no transfiere el extradata de la shape; CK SÍ lo preserva (el iris MaleEyes.nif trae
    ''' un ECED con Data constante; FemaleEyes.nif NO → female no recibe = CK). Idempotente: si la
    ''' dest-shape ya tiene un ECED no duplica. Source-driven → gender/parte correctos solos.
    ''' Ver 10-stack-arnes-de-medicion (#c ECED).</summary>
    Public Sub TransferShapeEyeCenterExtraData(srcNif As Nifcontent_Class_Manolo, srcShape As INiShape, destShape As INiShape)
        If srcNif Is Nothing OrElse srcShape Is Nothing OrElse destShape Is Nothing Then Exit Sub
        Dim srcAv = TryCast(srcShape, NiAVObject)
        Dim destAv = TryCast(destShape, NiAVObject)
        If srcAv Is Nothing OrElse destAv Is Nothing OrElse srcAv.ExtraDataList Is Nothing Then Exit Sub

        ' Idempotente: si la dest-shape ya tiene un ECED, no duplicar.
        If destAv.ExtraDataList IsNot Nothing Then
            For Each di In destAv.ExtraDataList.Indices
                If di >= 0 AndAlso di < Blocks.Count AndAlso TypeOf Blocks(di) Is BSEyeCenterExtraData Then Exit Sub
            Next
        End If

        For Each si In srcAv.ExtraDataList.Indices
            If si < 0 OrElse si >= srcNif.Blocks.Count Then Continue For
            Dim ece = TryCast(srcNif.Blocks(si), BSEyeCenterExtraData)
            If ece Is Nothing Then Continue For
            Dim cloned = TryCast(ece.Clone(), BSEyeCenterExtraData)
            If cloned Is Nothing Then Continue For
            Dim blockId = Me.AddBlock(cloned)
            If destAv.ExtraDataList Is Nothing Then destAv.ExtraDataList = New NiBlockRefArray(Of NiExtraData)
            destAv.ExtraDataList.AddBlockRef(blockId)
        Next
    End Sub

    Private Shared Iterator Function GetRootExtraData(root As NiNode, nif As Nifcontent_Class_Manolo) As IEnumerable(Of NiExtraData)
        If IsNothing(root) OrElse IsNothing(nif) Then Return

        Dim visited As New HashSet(Of Integer)
        If Not IsNothing(root.ExtraData) Then
            Dim current = nif.GetBlock(Of NiExtraData)(root.ExtraData)
            Do While Not IsNothing(current)
                Dim idx = nif.Blocks.IndexOf(current)
                If idx <> -1 AndAlso visited.Add(idx) = False Then Exit Do
                Yield current
                If IsNothing(current.NextExtraData) Then Exit Do
                current = nif.GetBlock(Of NiExtraData)(current.NextExtraData)
            Loop
        End If

        If IsNothing(root.ExtraDataList) Then Return

        For Each reference In root.ExtraDataList.References
            Dim extra = nif.GetBlock(Of NiExtraData)(reference)
            If IsNothing(extra) Then Continue For

            Dim idx = nif.Blocks.IndexOf(extra)
            If idx = -1 OrElse visited.Add(idx) Then Yield extra
        Next
    End Function

    Public Function CloneShape_Original(srcShape As INiShape, destShapeName As String, srcNif As Nifcontent_Class_Manolo) As INiShape
        ' El camino de clone de BSDynamicTriShape lo cubre el roundtrip TestNifFile_Skinned_Dynamic_SE:
        ' los _vertices dinámicos quedan en sync con vertData vía CalcDynamicData.
        Dim destShape = Me.CloneShape(srcShape, destShapeName, srcNif)

        ' A shape filled only for a view (PrecombinedLaw) makes a NIF only for a view of the one that takes it
        Dim filled = srcNif?.PrecombinedOf(srcShape)
        If destShape IsNot Nothing AndAlso filled IsNot Nothing Then
            NotePrecombined(destShape, filled)
            PrecombinedView = PrecombinedView OrElse srcNif.PrecombinedView
        End If

        ' MISMO ARCHIVO: punteros de la clausura clonada que siguen apuntando a la shape ORIGINAL pasan al clon.
        ' CloneBlocksRec (NiflySharp NifFile.cs:658-691, transcripcion 1:1 de nifly NifFile.cpp:1280-1319) sólo
        ' re-apunta los punteros que valen el índice del HIJO DIRECTO; un controller colgado de la propia shape
        ' (Target = shape) y el resto de la clausura quedan apuntando a la shape fuente — el clon nunca se anima.
        ' ⛔ SOLO srcNif Is Me: entre archivos el índice de la shape fuente no significa nada en el destino, y ese
        ' camino lo usa el bake (capítulo cerrado): deuda declarada, sin cambiar un byte.
        If destShape IsNot Nothing AndAlso Object.ReferenceEquals(srcNif, Me) Then
            Dim idxSrc As Integer, idxDest As Integer
            If GetBlockIndex(srcShape, idxSrc) AndAlso GetBlockIndex(destShape, idxDest) Then
                ReapuntarPunterosDeClausura(DirectCast(destShape, NiObject), idxSrc, idxDest)
            End If
        End If

        ' Preservar el ExtraDataList de la shape (REGLA GENERAL, no solo ECED). NiflySharp.CloneShape
        ' hace srcShape.Clone() que copia las REFS del ExtraDataList (índices) pero NO re-clona los
        ' BLOQUES cross-file → las refs apuntan a bloques del NIF source, quedan colgando en el destino
        ' y se pierden (RemoveUnreferencedBlocks las evicta). Verificado: el BSEyeCenterExtraData('ECED')
        ' de los ojos desaparecía. Afecta a TODO consumidor de CloneShape_Original (FaceGen bake, WM
        ' Merge_Shapes/SplitShape). Re-clonamos cada NiExtraData del source a Me y re-referenciamos,
        ' preservando el orden. Solo cross-file (same-file las refs ya son válidas). Las flags
        ' (NiAVObject.Flags) ya las preserva Clone(); el BSClothExtraData es root-level (aparte).
        If destShape IsNot Nothing AndAlso Not Object.ReferenceEquals(srcNif, Me) Then
            Dim srcAvEd = TryCast(srcShape, NiAVObject)
            Dim destAvEd = TryCast(destShape, NiAVObject)
            If srcAvEd IsNot Nothing AndAlso destAvEd IsNot Nothing AndAlso srcAvEd.ExtraDataList IsNot Nothing Then
                Dim rebuilt As New NiBlockRefArray(Of NiExtraData)
                For Each si In srcAvEd.ExtraDataList.Indices
                    If si < 0 OrElse si >= srcNif.Blocks.Count Then Continue For
                    Dim ed = TryCast(srcNif.Blocks(si), NiExtraData)
                    If ed Is Nothing Then Continue For
                    Dim clonedEd = TryCast(ed.Clone(), NiExtraData)
                    If clonedEd Is Nothing Then Continue For
                    If Not IsNothing(clonedEd.NextExtraData) Then clonedEd.NextExtraData.Clear()
                    rebuilt.AddBlockRef(Me.AddBlock(clonedEd))
                Next
                destAvEd.ExtraDataList = rebuilt
            End If
        End If

        ' Cross-file clone: NiflySharp.NifFile.CloneShape parents the cloned shape to destRoot,
        ' losing intermediate NiNodes between srcShape and srcRoot. Para
        ' shapes UNSKINNED la posición global se compone como shape.T/R/S × parent_chain — si
        ' había NiNodes intermedios con transform no-identidad, después del clone esa contribución
        ' desaparece y el shape aparece desplazado.
        '
        ' Se bakean SOLO los NiNodes intermedios entre srcShape y srcRoot. NO se
        ' bakea el srcRoot porque su transform suele representar contexto del NIF (heel offset,
        ' floor offset, body-height) que es accidental al fichero source y no se debe arrastrar
        ' al destino. Si srcShape cuelga directo de srcRoot (NIF flat), no se hace nada — el
        ' Clone ya preservó srcShape.T/R/S y eso basta.
        '
        ' Math: queremos render(destShape) = M_srcShape × M_intermediates (sin srcRoot, sin
        ' destRoot). Como render(destShape) = destShape.localT × destParentChain, despejando:
        '   destShape.localT = M_srcShape × M_intermediates × destParentChain^-1
        ' donde M_srcShape × M_intermediates = GetGlobalTransform(srcShape) × srcRoot^-1.
        '
        ' Skinned: NO se bakea. La posición de un skinned viene SOLO del bone palette y el
        ' skin data (xformSkinToBone embebido en BSSkin_BoneData / NiSkinData). SkinningHelper
        ' (ExtractSkinnedGeometry y RecomputeGPUBoneMatrices) arranca su GlobalTransform en
        ' Matrix4d.Identity — ignoran shape.T/R/S Y todo el parent chain. Paridad OS
        ' Anim.cpp / GetTransformShapeToGlobal (para skinned = inv(xformGlobalToSkin), sin
        ' recorrer parent chain). NiflySharp re-mapea los bone refs por nombre cross-file en
        ' NifFile.CloneShape, así que la palette llega coherente al destino. Si un skinned
        ' post-merge aparece mal posicionado, el problema es xformGlobalToSkin del source vs el
        ' esqueleto destino, no parent chain.
        '
        ' Same-file (srcNif == Me): NiflySharp parentea al mismo padre que srcShape, la posición se
        ' preserva sin baking.
        If destShape IsNot Nothing AndAlso Not destShape.IsSkinned AndAlso Not Object.ReferenceEquals(srcNif, Me) Then
            Dim srcParent = NifLinkLaw.EngineParentNode(srcNif, srcShape)                         ' pre-S7 paso 9 (rv-36 A): with GetGlobalTransform's parent
            Dim srcRoot = srcNif.GetRootNode()
            ' Sólo bakear si hay NiNodes intermedios. Si srcParent IS srcRoot (flat NIF), skip.
            If srcParent IsNot Nothing AndAlso Not Object.ReferenceEquals(srcParent, srcRoot) Then
                Dim oldShapeToWorld As Matrix4d = Transform_Class.GetGlobalTransform(srcShape, srcNif).ToMatrix4d()
                Dim srcRootMat As Matrix4d = If(srcRoot IsNot Nothing,
                    Transform_Class.GetGlobalTransform(srcRoot, srcNif).ToMatrix4d(),
                    Matrix4d.Identity)
                Dim srcRootInv As Matrix4d = srcRootMat
                srcRootInv.Invert()
                ' shapeWithoutRoot = M_srcShape × M_intermediates (sin srcRoot)
                Dim shapeWithoutRoot As Matrix4d = oldShapeToWorld * srcRootInv

                Dim destParentNode = NifLinkLaw.EngineParentNode(Me, destShape)                   ' pre-S7 paso 9 (rv-36 A): with GetGlobalTransform's parent
                Dim destParentToWorld As Matrix4d = If(destParentNode IsNot Nothing,
                    Transform_Class.GetGlobalTransform(destParentNode, Me).ToMatrix4d(),
                    Matrix4d.Identity)
                Dim destParentInverse As Matrix4d = destParentToWorld
                destParentInverse.Invert()
                Dim newLocalMat As Matrix4d = shapeWithoutRoot * destParentInverse
                Dim newLocal As New Transform_Class(newLocalMat)
                ' The full linear part in the 3x3, the uniform factor in Scale: Transform_Class.EscribirComoLocal (the one writer; why there).
                newLocal.EscribirComoLocal(DirectCast(destShape, NiAVObject))
            End If
        End If

        ' NO hace falta copiar a mano las listas de skin: el fork de NiflySharp las re-aloja en el
        ' código generado, así que un shape clonado NO comparte NiSkinData.BoneList[].VertexWeights ni
        ' particiones con el NIF fuente. Verificado en el generador —
        '   NiSkinData copy-ctor:      _boneList.ConvertAll(e => e.DeepClone())
        '   BoneData.DeepClone:        VertexWeights = new List<BoneVertData>(this.VertexWeights)
        '   NiSkinPartition copy-ctor: _partitions.ConvertAll(e => e.DeepClone())
        '   SkinPartition.DeepClone:   re-aloja sus OCHO listas (Bones, VertexMap, VertexWeights,
        '                              Strips, StripLengths, Triangles, BoneIndices, TrianglesCopy)
        ' ⇒ un shape clonado NO comparte listas de skin con el NIF fuente.

        Return destShape
    End Function


    ''' Returns the internal triParts list from a NiSkinPartition via reflection.
    ''' triParts is internal to NiflySharp; reflection lets us read/write it without
    ''' adding any public API to that library.
    Private Shared Function GetTriParts(skinPart As NiflySharp.Blocks.NiSkinPartition) As List(Of Integer)
        Static field As Reflection.FieldInfo = GetType(NiflySharp.Blocks.NiSkinPartition).GetField(
            "triParts", Reflection.BindingFlags.NonPublic Or Reflection.BindingFlags.Instance)
        Return CType(field.GetValue(skinPart), List(Of Integer))
    End Function

    ''' Removes partitions with no triangle assignments from NiSkinPartition.Partitions
    ''' and BSDismemberSkinInstance.Partitions, remapping triParts accordingly.
    ''' Prevents the NiflySharp null-partBones crash for empty partitions.
    Private Sub CompactEmptyPartitions(shape As INiShape)
        Dim skinInst = GetBlock(Of NiSkinInstance)(shape.SkinInstanceRef)
        If skinInst Is Nothing Then Return
        Dim skinPart = GetBlock(skinInst.SkinPartition)
        If skinPart Is Nothing OrElse skinPart.Partitions Is Nothing OrElse skinPart.Partitions.Count = 0 Then Return
        Dim triPartsField = GetTriParts(skinPart)

        Dim triCount(skinPart.Partitions.Count - 1) As Integer
        If triPartsField.Count > 0 Then
            ' triParts is populated — use it to count triangles per partition.
            For Each partIdx In triPartsField
                If partIdx >= 0 AndAlso partIdx < triCount.Length Then triCount(partIdx) += 1
            Next
        ElseIf skinPart.Partitions.Any(Function(p) p.TrianglesCopy IsNot Nothing) Then
            ' triParts was cleared (e.g., after RemapSkinPartitionTriangles) but TrianglesCopy
            ' is set — use TrianglesCopy counts directly.
            For i As Integer = 0 To skinPart.Partitions.Count - 1
                Dim p = skinPart.Partitions(i)
                triCount(i) = If(p.TrianglesCopy IsNot Nothing, p.TrianglesCopy.Count, 0)
            Next
        Else
            Return  ' truly fresh load; triParts not yet computed — let base handle
        End If

        Dim oldToNew(triCount.Length - 1) As Integer
        Dim newIdx As Integer = 0
        For i As Integer = 0 To triCount.Length - 1
            oldToNew(i) = If(triCount(i) > 0, newIdx, -1)
            If triCount(i) > 0 Then newIdx += 1
        Next
        If newIdx = triCount.Length Then Return  ' nothing to compact

        For i As Integer = 0 To triPartsField.Count - 1
            Dim p = triPartsField(i)
            If p >= 0 AndAlso p < oldToNew.Length Then triPartsField(i) = oldToNew(p)
        Next

        Dim newParts As New List(Of SkinPartition)(newIdx)
        For i As Integer = 0 To skinPart.Partitions.Count - 1
            If oldToNew(i) >= 0 Then newParts.Add(skinPart.Partitions(i))
        Next
        skinPart.Partitions = newParts
        skinPart.NumPartitions = CUInt(newParts.Count)

        Dim bsdSkinInst = TryCast(skinInst, BSDismemberSkinInstance)
        If bsdSkinInst?.Partitions IsNot Nothing Then
            Dim newBsdParts As New List(Of BodyPartList)(newIdx)
            For i As Integer = 0 To Math.Min(bsdSkinInst.Partitions.Count, oldToNew.Length) - 1
                If oldToNew(i) >= 0 Then newBsdParts.Add(bsdSkinInst.Partitions(i))
            Next
            bsdSkinInst.Partitions = newBsdParts
            bsdSkinInst.NumPartitions = CUInt(newBsdParts.Count)
        End If
    End Sub

    ''' <summary>
    ''' Shadows NifFile.UpdateSkinPartitions: compacts empty partitions first so the
    ''' unmodified NiflySharp code never encounters a null partBones entry.
    '''
    ''' ORDER CONTRACT (critical for correctness, especially NiTriShape family):
    '''   1. Any caller mutating per-vertex data (positions, per-vertex skin) MUST do so
    '''      via the IShapeGeometry adapter (SetVertexPositions, SetSkinning, SetTriangles)
    '''      BEFORE calling this.
    '''   2. For the NiTriShape family, the partition is regenerated from NiSkinData by
    '''      NiflySharp's UpdateSkinPartitions.  If the caller calls UpdateSkinPartitions
    '''      BEFORE SetSkinning, the partition is built from stale NiSkinData → saved NIF
    '''      has partition inconsistent with NiSkinData → skinning in-game corrupt.
    '''   3. SkinningHelper.InjectToTrishape + Wardrobe_Manager.BuildingForm follow this
    '''      order correctly (InjectToTrishape calls adapter.SetSkinning;
    '''      UpdateSkinPartitions is called later by BuildingForm).  Any new caller that
    '''      batches these operations must respect the same order.
    ''' </summary>
    Public Shadows Sub UpdateSkinPartitions(shape As INiShape)
        CompactEmptyPartitions(shape)
        MyBase.UpdateSkinPartitions(shape)
    End Sub

    ''' <summary>
    ''' Returns the BSDismemberBodyPartType value (cast to Integer) for each triangle in
    ''' the shape's skin partition, in triangle-list order.  Returns -1 for unassigned
    ''' triangles or when there is no BSDismemberSkinInstance.  Returns Nothing when the
    ''' shape has no NiSkinInstance or no NiSkinPartition (e.g. FO4 shapes).
    ''' </summary>
    Public Function GetTriangleBodyParts(shape As INiShape) As List(Of Integer)
        Dim tp = GetTrianglePartitions(shape)
        If tp.TriParts Is Nothing Then Return Nothing
        Dim result As New List(Of Integer)(tp.TriParts.Count)
        For Each partInd In tp.TriParts
            If partInd >= 0 AndAlso partInd < tp.Partitions.Count Then
                result.Add(CInt(tp.Partitions(partInd).BodyPart))
            Else
                result.Add(-1)
            End If
        Next
        Return result
    End Function

    ''' <summary>S5 F4: the partition of each triangle of <paramref name="shape"/> (the NiSkinPartition's triangle -&gt; partition list, in
    ''' GetTriangles' order) and the BSDismemberSkinInstance's partitions it indexes - the one reading GetTriangleBodyParts and the
    ''' loose piece's PartFlag law (PartFlagOffTriangles) share. (Nothing, Nothing) without a skin partition or without dismember
    ''' partitions (the reason is GetTriangleBodyParts' note below).</summary>
    Public Function GetTrianglePartitions(shape As INiShape) As (TriParts As List(Of Integer), Partitions As List(Of BodyPartList))
        Dim skinInst = GetBlock(Of NiSkinInstance)(shape.SkinInstanceRef)
        If skinInst Is Nothing Then Return (Nothing, Nothing)
        Dim skinPart = GetBlock(skinInst.SkinPartition)
        If skinPart Is Nothing Then Return (Nothing, Nothing)

        Dim tris = shape.Triangles.ToList()

        ' Guard against the NiflySharp Count>0 bug in PrepareTrueTriangles:
        ' only call it when TrianglesCopy is null (fresh load); skip if already set.
        Dim triPartsField = GetTriParts(skinPart)
        If triPartsField.Count <> tris.Count Then
            If skinPart.Partitions.Any(Function(p) p.TrianglesCopy Is Nothing) Then
                skinPart.PrepareTrueTriangles()
            End If
            skinPart.GenerateTriPartsFromTrueTriangles(tris)
        End If

        Dim bsdSkinInst = TryCast(skinInst, BSDismemberSkinInstance)
        Dim bsdParts = bsdSkinInst?.Partitions
        ' ⛔ SIN PARTICIONES NO HAY PASE. Si la malla trae un NiSkinInstance liso (o un dismember sin
        ' particiones) no existe información de body part, y el motor SALTEA el recorrido entero:
        ' 0x14021DB61 test edi,edi / 0x14021DB63 je 0x14021DD17. Devolver una lista de −1 por triángulo
        ' era inventar un body part fuera de banda, y por el camino de WORN ITEM «fuera de banda» significa
        ' OCULTO ⇒ la malla entera desaparecía.
        ' ⛔ Lo cazó el barrido masivo del visor, no una revisión de diff: en Skyrim se ocultaban ENTERAS
        ' 1570 líneas en ~400 NPC —mudcrab, liebre, Barbas y todos los perros, cabra, vaca, mamut, oso,
        ' atronachos de fuego y tormenta, caballos con montura, dragones—, o sea casi todas las criaturas,
        ' porque sus mallas no traen BSDismemberSkinInstance. El atronacho de HIELO no aparecía en la lista
        ' justamente porque es de las pocas que sí la trae (una partición [30]).
        ' ⛔ Esto NO es lo mismo que una partición cuyo body part cae fuera de [30,61] teniendo dismember:
        ' ésa sí se oculta por el camino de worn item, y se conserva (medido: 15 de 958 mallas ARMA de
        ' Skyrim declaran una partición en un slot que su BOD2 no trae).
        If bsdParts Is Nothing OrElse bsdParts.Count = 0 Then Return (Nothing, Nothing)
        Return (triPartsField, bsdParts)
    End Function

    ''' <summary>S5 F4.2 (X5 / P8, P-1; s5\s5_re.md 3.1-3.2): Skyrim SE's law for a LOOSE piece - no actor path rewrites the partitions
    ''' (the worn one 0x14021DAE0 and the head's 0x1403C2940 / 0x140EF6820 do), so each partition keeps the byte the load read: byte 0
    ''' of its entry at [skin+0x90] = the low byte of the file's PartFlag (load 0x140EF60D7..11C, sizes 1, 1, 2), and the draw of the
    ''' skin instance draws partition i only when that byte is not 0 (slot 37, 0x140EF69C0..9D9). <c>Hidden(ti)</c> = True: triangle ti
    ''' belongs to such a partition; <c>Partitions</c> = how many partitions with that byte 0 own a triangle. (Nothing, 0) without
    ''' dismember partitions (no partition entry, no per-partition draw).</summary>
    Public Function PartFlagOffTriangles(shape As INiShape) As (Hidden As Boolean(), Partitions As Integer)
        Dim tp = GetTrianglePartitions(shape)
        If tp.TriParts Is Nothing OrElse tp.TriParts.Count = 0 Then Return (Nothing, 0)
        Dim apagada(tp.Partitions.Count - 1) As Boolean
        For i = 0 To tp.Partitions.Count - 1
            apagada(i) = (CUShort(tp.Partitions(i).PartFlag) And &HFFUS) = 0US
        Next
        Dim hidden(tp.TriParts.Count - 1) As Boolean
        Dim conTriangulos As New HashSet(Of Integer)
        For ti = 0 To tp.TriParts.Count - 1
            Dim p = tp.TriParts(ti)
            If p >= 0 AndAlso p < apagada.Length AndAlso apagada(p) Then hidden(ti) = True : conTriangulos.Add(p)
        Next
        Return (hidden, conTriangulos.Count)
    End Function

    ''' <summary>S5 F4.6 (WornPartitionShown): how many dismember partitions own a triangle the worn law hides (<paramref name="hidden"/>,
    ''' ComputeHiddenTrianglesDismember's array).</summary>
    Public Function HiddenPartitionCount(shape As INiShape, hidden As Boolean()) As Integer
        If hidden Is Nothing Then Return 0
        Dim tp = GetTrianglePartitions(shape)
        If tp.TriParts Is Nothing Then Return 0
        Dim partes As New HashSet(Of Integer)
        For ti = 0 To Math.Min(hidden.Length, tp.TriParts.Count) - 1
            If hidden(ti) Then partes.Add(tp.TriParts(ti))
        Next
        Return partes.Count
    End Function

    ''' <summary>C-PC: the shape is a precombined one - an NiExtraData named "PCD" in its extra data list, the name Fallout4.exe looks
    ''' up (0x14048F3D0 -> 0x1416BD5D0, "PCD" at 0x142915148): BSPackedCombined[Shared]GeomDataExtra, or a block NiflySharp could not
    ''' read (NiUnknown), whose first field is NiExtraData's name, a string index. The 1,072,150 such shapes installed all name it "PCD"
    ''' and all have data size 0: PrecombinedLaw.Fill gives them their geometry. The lookup (S6 audit r3 au-25,
    ''' RE-Tooling docs\s6\impl\re\out\au25_fo4_getextradata.txt): 0x1416BC3A0 searches the list linearly, names from the pool that folds
    ''' case - MismoNombreDeExtraData, the one owner of the name equality (a NiUnknown block's name is read here, ExtraDataDeNombre sees only
    ''' NiflySharp's NiExtraData).</summary>
    Public Function HasPrecombinedData(shape As INiShape) As Boolean
        Dim net = TryCast(shape, NiObjectNET)
        If net?.ExtraDataList Is Nothing Then Return False
        For Each ref In net.ExtraDataList.References
            If ref Is Nothing OrElse ref.Index < 0 OrElse ref.Index >= Blocks.Count Then Continue For
            Dim block = Blocks(ref.Index)
            Dim name As String = Nothing
            Dim ed = TryCast(block, NiExtraData)
            If ed IsNot Nothing Then
                name = ed.Name?.String
            Else
                Dim raw = TryCast(block, NiUnknown)?.Data
                If raw IsNot Nothing AndAlso raw.Length >= 4 Then name = Header.GetString(BitConverter.ToInt32(raw, 0))
            End If
            If MismoNombreDeExtraData(name, "PCD") Then Return True
        Next
        Return False
    End Function

    ''' <summary>SSE per-partition skin occlusion — the engine-faithful analog of FO4's per-segment
    ''' <see cref="BSTriShapeGeometry.ComputeHiddenTriangles"/>. Byte-level RE of SkyrimSE.exe
    ''' (ApplyOcclusionToGeometry 0x1403CC770 → SetPartitionVisible 0x14021FE10, see
    ''' 23-armor-oclusion-sse-re): Skyrim hides a skinned shape PER-PARTITION — the
    ''' BSDismemberSkinInstance partition whose body-part biped slot is covered by a worn item is
    ''' hidden, its siblings stay visible. Returns a per-triangle "hidden" array aligned with the
    ''' shape's GetTriangles() order (same order geom.Indices / EnsureZapIndexBuffer consume), or
    ''' Nothing when the shape has no dismember partitions (caller falls back to whole-node hide, which
    ''' mirrors the engine's SetAppCulled fallback for non-dismember geometry).
    '''
    ''' Slot rule: el valor es un SBP de Skyrim, plegado por <see cref="BipedSlots.FoldPartitionBodyPart"/>
    ''' (la ley del plegado, que vive sola). Una partición cuyo slot plegado cae en [30,61] se oculta ⟺ su
    ''' bit (slot−30) está en <paramref name="coveredSlotsMask"/>.
    ''' Devuelve <c>Nothing</c> si la shape no tiene particiones dismember (el caller cae al whole-node hide,
    ''' que es el fallback <c>SetAppCulled</c> del motor). NO hay swap inverso N+100: eso es el mecanismo del
    ''' antebrazo del Pipboy, exclusivo de FO4.</summary>
    ''' <param name="hideOutOfBand">Qué hacer con una partición cuyo slot plegado NO cae en [30,61] — el
    ''' punto donde los dos caminos del motor son OPUESTOS, y por eso es un parámetro y no una constante:
    ''' <list type="bullet">
    ''' <item><b>False</b> = camino de <b>head parts</b> (SSE <c>ApplyOcclusionToGeometry 0x1403CC770</c>):
    ''' <c>visible = (folded == 30+B) ? !hide : 1</c>. El <c>cmovne ecx, r10d</c> con <c>r10d=1</c> fuerza
    ''' VISIBLE todo lo que no sea la partición del slot de pelo.</item>
    ''' <item><b>True</b> = camino de <b>worn items</b> (<c>0x14021DAE0</c> fase 1): la visibilidad nace en 0
    ''' (<c>xor r14b,r14b</c>) y el <c>lea eax,[rdi-0x1e] ; cmp ax,0x1f ; ja 0x14021DC66</c> salta al final
    ''' SIN encenderla ⇒ la partición queda OCULTA.</item>
    ''' </list>
    ''' Medido sobre 5.337 NIF sueltos con BSDismember: 18 particiones caen fuera de banda (BodyPart=0, en
    ''' <c>3BBBCollisionArmorP_*.nif</c>), así que el parámetro decide sobre casos reales, no hipotéticos.</param>
    Public Function ComputeHiddenTrianglesDismember(shape As INiShape, coveredSlotsMask As UInteger,
                                                    hideOutOfBand As Boolean) As Boolean()
        Dim bodyParts = GetTriangleBodyParts(shape)
        If bodyParts Is Nothing OrElse bodyParts.Count = 0 Then Return Nothing
        Dim result(bodyParts.Count - 1) As Boolean
        For ti = 0 To bodyParts.Count - 1
            result(ti) = ParticionOculta(bodyParts(ti), coveredSlotsMask, hideOutOfBand)
        Next
        Return result
    End Function

    ''' <summary>⭐ LA decisión, por UNA partición: ¿queda oculta la partición cuyo <c>BodyPart</c> es
    ''' <paramref name="bodyPart"/>? Extraída de <see cref="ComputeHiddenTrianglesDismember"/> para que la
    ''' ley se pueda ejercer sobre cualquier valor sin depender de que exista una malla con ese valor en el
    ''' disco; la versión de array es plomería que lee los BodyPart del NIF y llama a ésta.
    ''' <para>El plegado sale de <see cref="BipedSlots.FoldPartitionBodyPart"/> (⛔ no se reescribe acá), y
    ''' <paramref name="hideOutOfBand"/> es el default del camino del motor que corresponda — ver la doc del
    ''' método de array, que es donde está la cita de los dos defaults.</para></summary>
    Public Shared Function ParticionOculta(bodyPart As Integer, coveredSlotsMask As UInteger,
                                           hideOutOfBand As Boolean) As Boolean
        Dim slot As Integer = BipedSlots.FoldPartitionBodyPart(bodyPart)
        If slot >= 30 AndAlso slot <= 61 Then
            Return (coveredSlotsMask And (1UI << (slot - 30))) <> 0UI
        End If
        Return hideOutOfBand
    End Function

    ''' <summary>
    ''' Pre-sets body-part assignments per triangle before calling UpdateSkinPartitions.
    ''' triangleBodyParts(i) is the BSDismemberBodyPartType value (cast to Integer) for
    ''' triangle i; -1 means partition 0.  Missing body-part partitions are added to
    ''' BSDismemberSkinInstance automatically.  No-op for FO4 shapes.
    ''' </summary>
    Public Sub SetTriangleBodyParts(shape As INiShape, triangleBodyParts As IReadOnlyList(Of Integer))
        Dim skinInst = GetBlock(Of NiSkinInstance)(shape.SkinInstanceRef)
        If skinInst Is Nothing Then Return
        Dim skinPart = GetBlock(skinInst.SkinPartition)
        If skinPart Is Nothing Then Return

        Dim bsdSkinInst = TryCast(skinInst, BSDismemberSkinInstance)
        Dim bsdParts = bsdSkinInst?.Partitions

        ' Build body-part value → partition index map from existing partitions.
        Dim bpToPartIndex As New Dictionary(Of Integer, Integer)()
        If bsdParts IsNot Nothing Then
            For i As Integer = 0 To bsdParts.Count - 1
                bpToPartIndex(CInt(bsdParts(i).BodyPart)) = i
            Next
        End If

        ' Build TriParts, adding new partitions to bsdSkinInst as needed.
        Dim newTriParts As New List(Of Integer)(triangleBodyParts.Count)
        For Each bp In triangleBodyParts
            If bp < 0 Then
                newTriParts.Add(0)
                Continue For
            End If
            Dim partIdx As Integer
            If Not bpToPartIndex.TryGetValue(bp, partIdx) Then
                partIdx = If(bsdParts IsNot Nothing, bsdParts.Count, 0)
                bpToPartIndex(bp) = partIdx
                If bsdSkinInst IsNot Nothing Then
                    If bsdParts Is Nothing Then
                        bsdSkinInst.Partitions = New List(Of BodyPartList)()
                        bsdParts = bsdSkinInst.Partitions
                    End If
                    bsdParts.Add(New BodyPartList() With {
                        .PartFlag = BSPartFlag.PF_EDITOR_VISIBLE,
                        .BodyPart = CType(bp, BSDismemberBodyPartType)
                    })
                    bsdSkinInst.NumPartitions = CUInt(bsdParts.Count)
                End If
            End If
            newTriParts.Add(partIdx)
        Next

        ' Sync NiSkinPartition.Partitions count to match BSDismemberSkinInstance.
        Dim numParts As Integer
        If bsdParts IsNot Nothing Then
            numParts = bsdParts.Count
        Else
            numParts = Math.Max(1, If(newTriParts.Count > 0, newTriParts.Max() + 1, 1))
        End If
        If skinPart.Partitions Is Nothing Then skinPart.Partitions = New List(Of SkinPartition)()
        Do While skinPart.Partitions.Count < numParts
            skinPart.Partitions.Add(New SkinPartition())
        Loop
        skinPart.NumPartitions = CUInt(skinPart.Partitions.Count)

        ' Set TriParts directly so UpdateSkinPartitions skips PrepareTriParts.
        GetTriParts(skinPart).Clear()
        GetTriParts(skinPart).AddRange(newTriParts)
    End Sub

    ''' <summary>
    ''' Reindexa <c>NiSkinData.BoneList[].VertexWeights</c> al espacio de vértices posterior a una
    ''' compactación, descartando los pesos de los vértices que se cayeron.
    '''
    ''' <para>HACE FALTA AUNQUE YA SE HAYA LLAMADO A <c>SetSkinning</c>. En la familia BSTriShape
    ''' (FO4/SSE) el skin vive DOS VECES: por vértice dentro del vertex data (que es lo que
    ''' <c>BSTriShapeGeometry.SetSkinning</c> escribe) y otra vez en <c>NiSkinData.BoneList</c>, como
    ''' lista de pares (índice de vértice, peso). El adapter NO toca la segunda — sólo la familia
    ''' NiTriShape la reconstruye.</para>
    '''
    ''' <para>Y esa segunda copia no es decorativa: <c>UpdateSkinPartitions</c> regenera la partición
    ''' leyendo de ahí (<c>vertBoneWeights[bw.Index]</c> en NifFile.cs). Si los índices quedaron en el
    ''' espacio viejo, cada peso se aplica al vértice EQUIVOCADO y los que apuntan más allá del nuevo
    ''' conteo se pierden ⇒ la malla sale con vértices disparados. MEDIDO en un export con oclusión:
    ''' el shape pasó de 2434 a 1900 vértices y salió reventado, mientras el shape hermano del mismo
    ''' NIF —que no se compactó— salió intacto.</para>
    '''
    ''' <para>Llamar ANTES de <see cref="UpdateSkinPartitions"/>, junto con
    ''' <see cref="RemapSkinPartitionTriangles"/>.</para></summary>
    Public Sub RemapSkinDataVertexWeights(shape As INiShape, oldToNew As IReadOnlyDictionary(Of Integer, Integer))
        If shape Is Nothing Then Return
        Dim skinInst = GetBlock(Of NiSkinInstance)(shape.SkinInstanceRef)
        If skinInst Is Nothing Then Return
        Dim skinData = GetBlock(skinInst.Data)
        If skinData Is Nothing OrElse skinData.BoneList Is Nothing Then Return

        Dim newBoneList As New List(Of NiflySharp.Structs.BoneData)(skinData.BoneList.Count)
        For Each bone In skinData.BoneList
            Dim copy = bone   ' struct copy
            If bone.VertexWeights IsNot Nothing Then
                Dim remapped As New List(Of NiflySharp.Structs.BoneVertData)(bone.VertexWeights.Count)
                For Each vw In bone.VertexWeights
                    Dim ni As Integer
                    If oldToNew.TryGetValue(CInt(vw.Index), ni) AndAlso ni >= 0 Then
                        Dim c = vw   ' struct copy
                        c.Index = CUShort(ni)
                        remapped.Add(c)
                    End If
                Next
                copy.VertexWeights = remapped
                ' NumVertices de un BoneData es la cantidad de PESOS de ese hueso, no la del shape.
                copy.NumVertices = CUShort(remapped.Count)
            End If
            newBoneList.Add(copy)
        Next
        skinData.BoneList = newBoneList
    End Sub

    ''' <summary>
    ''' Remaps vertex indices in the shape's skin partition TrianglesCopy using oldToNew.
    ''' Triangles whose vertices are absent from the map are dropped.
    ''' Call before UpdateSkinPartitions whenever vertex compaction changes indices
    ''' (e.g. zap removal or shape splitting).
    ''' </summary>
    Public Sub RemapSkinPartitionTriangles(shape As INiShape, oldToNew As IReadOnlyDictionary(Of Integer, Integer))
        ' El caller obtiene el shape con `geom.Geometry?.BackingShape`, que puede dar Nothing para una
        ' SkinnedGeometry que no viene de un NIF. Sin este guard reventaba con NRE en vez de ser no-op,
        ' igual que los dos guards de abajo cuando no hay skin o no hay particion.
        If shape Is Nothing Then Return
        Dim skinInst = GetBlock(Of NiSkinInstance)(shape.SkinInstanceRef)
        If skinInst Is Nothing Then Return
        Dim skinPart = GetBlock(skinInst.SkinPartition)
        If skinPart Is Nothing Then Return

        ' Guard against the NiflySharp Count>0 bug: only call PrepareTrueTriangles
        ' when TrianglesCopy is null (fresh load); empty [] means intentionally zapped.
        If skinPart.Partitions.Any(Function(p) p.TrianglesCopy Is Nothing) Then
            skinPart.PrepareTrueTriangles()
        End If

        For i As Integer = 0 To skinPart.Partitions.Count - 1
            Dim p = skinPart.Partitions(i)
            If p.TrianglesCopy Is Nothing OrElse p.TrianglesCopy.Count = 0 Then Continue For
            Dim remapped As New List(Of Triangle)(p.TrianglesCopy.Count)
            For Each t In p.TrianglesCopy
                Dim nv1 As Integer, nv2 As Integer, nv3 As Integer
                If oldToNew.TryGetValue(CInt(t.V1), nv1) AndAlso
                   oldToNew.TryGetValue(CInt(t.V2), nv2) AndAlso
                   oldToNew.TryGetValue(CInt(t.V3), nv3) Then
                    remapped.Add(New Triangle(CUShort(nv1), CUShort(nv2), CUShort(nv3)))
                End If
            Next
            p.TrianglesCopy = remapped
            p.NumTriangles = CUShort(remapped.Count)
            skinPart.Partitions(i) = p
        Next
        GetTriParts(skinPart).Clear()
    End Sub

End Class

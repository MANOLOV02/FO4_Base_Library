Imports NiflySharp
Imports NiflySharp.Blocks
Imports OpenTK.Mathematics

''' <summary>Lo que el JUEGO deja de la visibilidad de una forma del NIF al cargar el archivo y en el reposo de la preview, leído de su
''' cadena de nodos, de sus bounds y de sus controladores de visibilidad (chunk C3, decisiones del usuario C-ANC / C-NAN; ola 0c ptos
''' 14 y 3a). Se evalúa sobre el NIF EN MEMORIA cada vez que se pregunta: el editor recalcula bounds (UpdateBounds) y el estado tiene
''' que seguirlo. El render lo memoiza por frame (RenderableMesh.SceneVisibility).
''' <para><b>C-ANC, ancestro oculto.</b> La cull de un nodo vuelve antes de sus hijos si está oculto (bit 0; NiCullingProcess SSE
''' 0x140F04AE0 / FO4 0x1416E6960, BSCullingProcess SSE 0x140FEDA70 / FO4 0x1417E1C60). Un nodo de rango (BSRangeNode y sus
''' subclases BSBlastNode, BSDamageStage, BSDebrisNode) reescribe su bit al cargar: LoadBinary (SSE 0x140FDD4D0, FO4 0x1417D35D0)
''' lee Min, Max, Current tras el NiNode y llama SetCurrent(Current) (SSE 0x140FDD820, FO4 0x1417D38D0): visible = Min &lt;= Current
''' &lt;= Max, bytes SIN signo (jb / ja), y el bit queda Not visible, diga lo que diga el archivo.</para>
''' <para><b>C-NAN, radio de mundo 0.</b> BSCullingProcess descarta un objeto cuyo radio de mundo es el PATRON DE BITS 0 (cmp dword:
''' -0.0 pasa) salvo el bit 11 (0x800): SSE 0x140FEDA82..0x140FEDA9F, FO4 0x1417E1C6D..0x1417E1C88. El radio de mundo de un
''' BSGeometry sin skin es radio del modelo x escala de mundo (SSE 0x140EFCFDF, FO4 0x1416D5FD0), y la escala de mundo la del padre
''' x la local (SSE 0x140F0303C, FO4 0x1416C8CAD -&gt; 0x140344966). Ley de los DOS juegos. BSGeometry::LoadBinary de Skyrim SE (0x140EFC18B..0x140EFC21A) reemplaza una esfera con NaN en
''' cualquiera de sus cuatro floats por centro 0 y radio 0; la de Fallout 4 (0x1416D4EA0 -&gt; 0x1416D71C0) la deja como está.</para>
''' <para><b>Pto 14, nodo de radio de mundo 0.</b> OnVisible (FO4 0x1416BF8C0 ranura 57, SSE 0x140EE2CC0 ranura 52; BSCullingProcess
''' FO4 0x1417E1C60 igual) no recorre los hijos de un nodo cuyo radio de mundo es el PATRON DE BITS 0 salvo el bit 11 (0x800). El bound
''' del nodo sale de la UpdateWorldBound de su clase (BoundOf); de una clase no transcripta no se decide nada.</para>
''' <para><b>Pto 3a, NiVisController en reposo.</b> El valor bool en reposo (ControllerRestLaw.BoolAtRest) escribe el bit 0 del
''' objeto = !valor (FO4 0x141744FD0, SSE 0x140F8A340): pisa el bit oculto del archivo. Oculto por él: motivo del aviso
''' (BoundCullReason); mostrado por él: el nodo no cuenta como ancestro oculto.</para>
''' <para>NO está acá (huecos declarados): el bound exacto de una forma con skin (SSE 0x140EFC870, FO4 0x1416D7D50; acá cuenta como
''' radio &gt; 0, resultado4 pto 14), el test de planos con bound NaN (FO4 0x1416E6A40), NiGeometry heredada, NiLODNode, las clases con
''' su propia ranura 48 (BSDamageStage, BSMasterParticleSystem, BSFaceGenNiNode) y las que no son dueñas de la ranura 51 (NiBillboardNode),
''' un nodo de lista de geometrías anidado (BSFadeNode / BSLeafAnimNode / BSTreeNode que no es la raíz), el BSMultiBound con datos
''' (vfunc +0x170) de Fallout 4, una forma con su propio
''' bit oculto que su NiVisController muestra (sigue siendo helper: IsHelperShape), el nodo nuevo que envuelve una raíz Wrapped (su
''' corte no se evalúa: la raíz vieja queda Unknown, rev-16), si los controladores de una raíz convertida pasan al nodo nuevo, y la
''' raíz de un NIF de pieza de actor (armadura, cuerpo): en el juego cuelga del esqueleto como nodo de lista ANIDADO (NOT TRACED) y
''' acá se trata como la raíz de su NIF (rev-21: el barrido mide esos cortes en los NIF con formas con skin).</para>
''' <para><b>Skyrim SE (Ola SSE S3, D-S3-4).</b> Una sola tabla clase -&gt; ley del slot 44 (UpdateDownwardPass, la actualización de cada
''' cuadro) para las 61 clases del censo por RTTI (SseClassTable) y una sola recursión (SseBoundOf) con la hoja como parámetro: el
''' recorte la lee con su hoja positiva / cero / desconocida, el centro del fade de refracción con la esfera del cuadro (SseFrameSphere).
''' El bit 13 de un nodo de ley NiNode deja la esfera del constructor, (0, 0, 0, 0) (0x140EE10B0 desde NiPoint3::ZERO, F0.2).</para></summary>
Public Module NifSceneVisibility

    ''' <summary>El estado de una forma. El default (Nothing) = visible: sin ancestro oculto y sin descarte del culling.</summary>
    Public Structure LoadState
        ''' <summary>C-ANC: algún nodo de su cadena queda oculto tras la carga (su bit de archivo o de nodo de rango; no uno cuyo
        ''' NiVisController escribe en reposo, pto 3a). Se muestra con la casilla "Render hidden shapes".</summary>
        Public ReadOnly HiddenByAncestor As Boolean
        ''' <summary>Por qué el culling del juego no la dibuja nunca, como lo dice el aviso de una vista COMPUESTA (no se dibuja): C-NAN,
        ''' un nodo de su cadena de radio de mundo 0 (pto 14) o un NiVisController que la oculta en reposo (pto 3a); Nothing = el juego
        ''' la dibuja.</summary>
        Public ReadOnly BoundCullReason As String
        ''' <summary>El mismo motivo como lo dice el aviso de una vista de PIEZA, que la dibuja para editarla
        ''' (RenderIntent.DrawEngineSkippedForEditing, C2 L5). Nothing exactamente cuando BoundCullReason es Nothing.</summary>
        Public ReadOnly BoundCullShown As String
        ''' <summary>Rev-18: when a node of radius 0 cuts it (pto 14), which branch of the law did (the sweep reads it); None otherwise.</summary>
        Friend ReadOnly NodeCause As NodeCullCause
        ''' <summary>Ola 7e: the frame notice of BoundCullReason (PreviewModel.FrameNoticeId, classified by PreviewModel.NoticeClass). Read
        ''' only when BoundCullReason is not Nothing.</summary>
        Friend ReadOnly BoundCullReasonId As PreviewModel.FrameNoticeId
        ''' <summary>Ola 7e: the frame notice of BoundCullShown. Read only when BoundCullShown is not Nothing.</summary>
        Friend ReadOnly BoundCullShownId As PreviewModel.FrameNoticeId
        ''' <summary>Ola 7b: why the biped's skinned attach leaves it out of the actor (GameAttachLaw.OutsideSkinnedAttach), as a
        ''' COMPOSITE view's notice says it; Nothing = the attach keeps it.</summary>
        Public ReadOnly OutsideAttachReason As String
        ''' <summary>The same reason as a PIECE view's notice says it (drawn for editing). Nothing exactly when OutsideAttachReason is.</summary>
        Public ReadOnly OutsideAttachShown As String
        ''' <summary>The game does not draw it: its culling (BoundCullReason) or the biped's attach (OutsideAttachReason). The one test the
        ''' draw gate, the occluder gate and the cull registration read.</summary>
        Public ReadOnly Property GameSkips As Boolean
            Get
                Return BoundCullReason IsNot Nothing OrElse OutsideAttachReason IsNot Nothing
            End Get
        End Property
        ''' <summary>Ola 7b: <paramref name="s"/> with the attach reason.</summary>
        Friend Sub New(s As LoadState, outsideAttachReason As String, outsideAttachShown As String)
            Me.HiddenByAncestor = s.HiddenByAncestor
            Me.BoundCullReason = s.BoundCullReason
            Me.BoundCullShown = s.BoundCullShown
            Me.NodeCause = s.NodeCause
            Me.BoundCullReasonId = s.BoundCullReasonId
            Me.BoundCullShownId = s.BoundCullShownId
            Me.OutsideAttachReason = outsideAttachReason
            Me.OutsideAttachShown = outsideAttachShown
        End Sub
        Public Sub New(hiddenByAncestor As Boolean, boundCullReason As String, boundCullShown As String)
            Me.HiddenByAncestor = hiddenByAncestor
            Me.BoundCullReason = boundCullReason
            Me.BoundCullShown = boundCullShown
        End Sub
        Friend Sub New(hiddenByAncestor As Boolean, boundCullReason As String, boundCullShown As String, nodeCause As NodeCullCause,
                       boundCullReasonId As PreviewModel.FrameNoticeId, boundCullShownId As PreviewModel.FrameNoticeId)
            Me.New(hiddenByAncestor, boundCullReason, boundCullShown)
            Me.NodeCause = nodeCause
            Me.BoundCullReasonId = boundCullReasonId
            Me.BoundCullShownId = boundCullShownId
        End Sub
    End Structure

    ''' <summary>Rev-18: the branch of the pto 14 law that leaves a node with radius 0.</summary>
    Friend Enum NodeCullCause
        None
        ''' <summary>NiNode with flag bit 13: the constructor's radius 0 (0x1416BF48F..495; 0x1416E7B59..B64).</summary>
        Bit13
        ''' <summary>NiNode's union: no child of radius dword &lt;&gt; 0, or a union of them of radius +0.0 (0x1416BF4A5..567).</summary>
        ChildrenRadius0
        ''' <summary>The root BSFadeNode: no geometry of its list with radius &gt; 0 (0x14217EE50).</summary>
        RootList
        ''' <summary>BSOrderedNode's static bound of radius 0 (FO4 0x142245150, SSE 0x1415707F0).</summary>
        StaticBound
        ''' <summary>NiSwitchNode: its active child's bound (FO4 0x1416CBF20; SSE 0x140EEDC40, or the constructor's with an index below 0
        ''' or a null child).</summary>
        ActiveChild
        ''' <summary>Skyrim SE's BSDamageStage hidden at the load (0x140FE0040): the constructor's bound, radius 0.</summary>
        HiddenStage
        ''' <summary>Skyrim SE's BSMultiBoundNode: its multibound shape's sphere of radius 0 (0x140FF2F50 -&gt; slot 43).</summary>
        MultiBound
        ''' <summary>Skyrim SE's BSMasterParticleSystem without an emitter object and without active particles: its update does not run
        ''' (0x140FFB6BF..6D3) and its bound stays the constructor's (the directed mutant sse-mps-emitters-empty).</summary>
        MasterParticlesIdle
    End Enum

    ''' <summary>Rev-16: what the model loader makes of a Fallout 4 NIF's root (load flag 0x10: 0x1417B39B0 -&gt; 0x14217C970).</summary>
    Friend Enum RootKind
        ''' <summary>A BSFadeNode root: kept as it is.</summary>
        Kept
        ''' <summary>Any other class: replaced by a new BSFadeNode built from it (0x1417B3BB8..BD6, 0x14217C970): flags = bits 10 and 12 of
        ''' the old node plus the constructor's 0xE (0x14217CA10..A5F; 0x1416C931D..925) - so no hidden bit, no 0x800, no bit 13 -, the
        ''' scale as |s| (andps 0x14217CDC0..DCD), the children moved to it (a NiSwitchNode's too: its active-child rule is gone).</summary>
        Converted
        ''' <summary>NiBillboardNode, BSMultiBoundNode and its subclasses, exactly BSMasterParticleSystem (RTTI tests 0x14217CA75 / A9B /
        ''' AB9 -&gt; 0x14217CC2D): the old root stays, as the child of a new node, with its own class's law.</summary>
        Wrapped
    End Enum

    ''' <summary>Rev-16: the RootKind of a Fallout 4 root node.</summary>
    Friend Function RootKindOf(root As NiNode) As RootKind
        ' rev-25: BSLeafAnimNode (vt 0x142903E50) and BSTreeNode (vt 0x1429040E0) have BSFadeNode's vt+0x30 0x14043FEC0: the loader keeps
        ' them (0x1417B3BAC..BB2).
        If TypeOf root Is BSFadeNode OrElse IsGeometryListClass(root) Then Return RootKind.Kept
        If TypeOf root Is NiBillboardNode OrElse TypeOf root Is BSMultiBoundNode OrElse root.GetType() Is GetType(BSMasterParticleSystem) Then Return RootKind.Wrapped
        Return RootKind.Converted
    End Function

    ''' <summary>Rev-16: the chain's top is a Fallout 4 root the loader converts (RootKindOf = Converted).</summary>
    Private Function IsConvertedRoot(chain As List(Of NiNode), isSse As Boolean) As Boolean
#If DEBUG Then
        If GateLoadLawsOnly Then Return False
#End If
        Return Not isSse AndAlso chain.Count > 0 AndAlso RootKindOf(chain(chain.Count - 1)) = RootKind.Converted
    End Function

#If DEBUG Then
    ''' <summary>GATE ONLY (sin UI): ShadowGate --scene-visibility, control negativo del pixel. True apaga las leyes de bound: C-NAN y el
    ''' corte de nodo de radio 0 (pto 14).</summary>
    Friend GateIgnoreBoundCull As Boolean = False
#End If

#If DEBUG Then
    ''' <summary>GATE ONLY (sin UI): ShadowGate --scene-visibility-sweep (rev-09). True evaluates only the load laws as they were before
    ''' the ola 0c (C-ANC, C-NAN): no NiVisController at rest (pto 3a), no node of radius 0 (pto 14), no root conversion (rev-16) - the
    ''' "before" of the sweep.</summary>
    Friend GateLoadLawsOnly As Boolean = False
#End If

    ''' <summary>Los motivos del aviso (inglés: UI), uno por rama de la ley, cada uno en sus dos formas (C2: compuesta = no se
    ''' dibuja, el motivo dice que el juego no la dibuja; pieza = se dibuja, el aviso antepone "Drawn by the preview, not by the
    ''' game"). El gate compara contra éstos.</summary>
    Friend Function NoticeNaN() As (Drawn As String, Undrawn As String)
        Return ("Skyrim SE: bounding sphere with NaN, loaded as radius 0",
                "Bounding sphere with NaN, loaded by Skyrim SE as radius 0: Skyrim SE does not draw it")
    End Function
    Friend Function NoticeRadius0(isSse As Boolean) As (Drawn As String, Undrawn As String)
        Return ($"{GameName(isSse)}: bounding sphere of radius 0",
                $"Bounding sphere of radius 0: {GameName(isSse)} does not draw it")
    End Function
    Friend Function NoticeScale0(isSse As Boolean) As (Drawn As String, Undrawn As String)
        Return ($"{GameName(isSse)}: world bound of radius 0 from the scales of its node chain",
                $"World bound of radius 0 from the scales of its node chain: {GameName(isSse)} does not draw it")
    End Function
    ''' <summary>Pto 14: a node of its chain has a world bound of radius 0 (OnVisible does not walk its children).</summary>
    Friend Function NoticeNodeRadius0(isSse As Boolean) As (Drawn As String, Undrawn As String)
        Return ($"{GameName(isSse)}: under a node whose world bound has radius 0",
                $"Under a node whose world bound has radius 0: {GameName(isSse)} does not draw it")
    End Function
    ''' <summary>Pto 3a: a NiVisController of the shape or of a node of its chain hides it at rest.</summary>
    Friend Function NoticeVisController(isSse As Boolean) As (Drawn As String, Undrawn As String)
        Return ($"{GameName(isSse)}: hidden by a visibility controller at rest",
                $"Hidden by a visibility controller at rest: {GameName(isSse)} does not draw it")
    End Function
    ''' <summary>Item 2b r19b-02: a geometry class Fallout 4's culling never registers (Fo4GeometryClass.NotRegistered).</summary>
    Friend Function NoticeFo4NotRegistered(className As String) As (Drawn As String, Undrawn As String)
        Return ($"Fallout 4: {className}, a NiGeometry class its culling never registers",
                $"{className}, a NiGeometry class Fallout 4's culling never registers: Fallout 4 does not draw it")
    End Function
    ''' <summary>Item 2b r19b-13: a geometry class whose registration by Fallout 4's culling is not traced (Fo4GeometryClass.Untraced).</summary>
    Friend Function NoticeFo4Untraced(className As String) As (Drawn As String, Undrawn As String)
        Return ($"Fallout 4: {className}, a geometry class whose registration by the culling is not traced",
                $"{className}: a geometry class whose registration by Fallout 4's culling is not traced - not drawn")
    End Function
    Private Function GameName(isSse As Boolean) As String
        Return If(isSse, "Skyrim SE", "Fallout 4")
    End Function

    ''' <summary>Ola 7e: a culling notice (its two forms, Notice*) with the frame notice of each form (PreviewModel.FrameNoticeId).</summary>
    Private Function WithIds(n As (Drawn As String, Undrawn As String), drawnId As PreviewModel.FrameNoticeId,
                             undrawnId As PreviewModel.FrameNoticeId) As (Drawn As String, Undrawn As String, DrawnId As PreviewModel.FrameNoticeId, UndrawnId As PreviewModel.FrameNoticeId)
#If DEBUG Then
        ' Ola 7e tester (ParityGate scene-visibility, CullIdsFails): each form with the other form's notice.
        If Fo4GBufferConstants.GateMutantOn("ntc-cull-ids-swapped") Then Return (n.Drawn, n.Undrawn, undrawnId, drawnId)
#End If
        Return (n.Drawn, n.Undrawn, drawnId, undrawnId)
    End Function

    ''' <summary>Item 2b r19b-02: the exact class of a Fallout 4 geometry as the engine builds it from the NIF, for the laws that read it
    ''' (Tools/re-docs/RE_FO4_TECHNIQUE_BUCKET_ORDER_2026-10-19, Addendum r19b-02; RTTI and vtables in re2\rtti.py).</summary>
    Friend Enum Fo4GeometryClass
        ''' <summary>A class this law does not trace (not one of the app's loadable shape classes, Nifcontent_Class_Manolo.SupportedShape).</summary>
        Untraced
        ''' <summary>NiTriShape (vtable 0x142688778), NiTriStrips (0x14268AC00), BSLODTriShape (0x14268AF70), BSSegmentedTriShape
        ''' (0x142687F28): NiTriBasedGeom : NiGeometry, not BSGeometry. Their OnVisible (slot 57) is 0x1416C9110 `ret` (BSSegmentedTriShape's
        ''' 0x1416E6EC0 only calls it): the culling (NiNode::OnVisible 0x1416BF8C0 -&gt; BSCullingProcess 0x1417E1C60 -&gt; the object's slot
        ''' 57, 0x1417E1D98 / 0x1417E1E45) never registers them in an accumulator - no pass, never drawn.</summary>
        NotRegistered
        ''' <summary>BSGeometry family: slot 57 = 0x1416D5720 registers the shape when it has a shader property (0x1416D5751..5764).</summary>
        BSTriShape
        BSDynamicTriShape
        BSMeshLODTriShape
        BSSubIndexTriShape
    End Enum

    ''' <summary>Item 2b r19b-02: <paramref name="shape"/>'s exact class (Fo4GeometryClass). The one table of the class names: the
    ''' z-prepass class law (MaterialData.Fo4PrepassGeometryClass), the type byte (MaterialData.Fo4GeometryType) and the culling
    ''' (Evaluate) read it.</summary>
    Friend Function Fo4GeometryClassOf(shape As INiShape) As Fo4GeometryClass
        If shape Is Nothing Then Return Fo4GeometryClass.Untraced
        Dim t = shape.GetType()
        If t Is GetType(BSTriShape) Then Return Fo4GeometryClass.BSTriShape
        If t Is GetType(BSDynamicTriShape) Then Return Fo4GeometryClass.BSDynamicTriShape
        If t Is GetType(BSMeshLODTriShape) Then Return Fo4GeometryClass.BSMeshLODTriShape
        If t Is GetType(BSSubIndexTriShape) Then Return Fo4GeometryClass.BSSubIndexTriShape
        If t Is GetType(NiTriShape) OrElse t Is GetType(NiTriStrips) OrElse t Is GetType(BSLODTriShape) OrElse t Is GetType(BSSegmentedTriShape) Then
            Return Fo4GeometryClass.NotRegistered
        End If
        Return Fo4GeometryClass.Untraced
    End Function

    Public Function Evaluate(shape As IRenderableShape) As LoadState
        If shape Is Nothing Then Return Nothing
        Return WithGameAttach(Evaluate(shape.NifContent, shape.NifShape), OutsideAttachOf(shape))
    End Function

    ''' <summary>Ola 7b: the biped's skinned attach leaves <paramref name="shape"/> out of the actor (GameAttachLaw.OutsideSkinnedAttach,
    ''' which the host's declared path decides, IRenderableShape.GameAttach) - the law's one caller. It reads only what a load fixes (the
    ''' NIF's tree and skin instances, the declared path): a mesh evaluates it once, when it is built (RenderableMesh), and each frame reads
    ''' that value (p7b-01).</summary>
    Friend Function OutsideAttachOf(shape As IRenderableShape) As Boolean
        Return GameAttachLaw.OutsideSkinnedAttach(shape)
    End Function

    ''' <summary>Ola 7b: <paramref name="state"/> plus the biped's skinned attach (<paramref name="outsideAttach"/>, OutsideAttachOf). The
    ''' NIF-only Evaluate overloads do not know the path and leave it out. LoadState is a structure: nothing is allocated.</summary>
    Friend Function WithGameAttach(state As LoadState, outsideAttach As Boolean) As LoadState
        If Not outsideAttach Then Return state
        Return New LoadState(state, GameAttachLaw.OutsideAttachNotice, GameAttachLaw.OutsideAttachShownNotice)
    End Function

    Public Function Evaluate(nif As Nifcontent_Class_Manolo, shape As INiShape) As LoadState
        Return Evaluate(nif, shape, Nothing)
    End Function

    ''' <summary>Evaluate with <paramref name="bounds"/> = the node bounds of this NIF in this frame (SceneBoundMemo.ForFrame, rev-13), or
    ''' Nothing for a map of this call only. <paramref name="cullingEngineIsSse"/> = the engine whose culling walks the scene (the
    ''' frame's: RenderableMesh.SceneVisibility, r19b-13); Nothing = the NIF's own game (TracedEngine), for a caller without a frame.
    ''' Only the geometry-class law reads it: the other laws stay the NIF's game's, as before.</summary>
    Friend Function Evaluate(nif As Nifcontent_Class_Manolo, shape As INiShape, bounds As Dictionary(Of NiAVObject, NodeBound),
                             Optional cullingEngineIsSse As Boolean? = Nothing) As LoadState
        If nif Is Nothing OrElse shape Is Nothing Then Return Nothing
        Dim chain = ParentChain(nif, shape)
#If DEBUG Then
        Dim engine = If(GateLoadLawsOnly, CType(Nothing, Boolean?), TracedEngine(nif))
#Else
        Dim engine As Boolean? = TracedEngine(nif)
#End If
        ' C-ANC, with pto 3a: a node whose NiVisController writes at rest takes that value instead of its load bit.
        Dim hidden = False
        Dim ancestorVis As (Drawn As String, Undrawn As String, DrawnId As PreviewModel.FrameNoticeId, UndrawnId As PreviewModel.FrameNoticeId) = Nothing
        ' Rev-16: a converted Fallout 4 root keeps no hidden bit (its flags are bits 10 / 12 + 0xE, 0x14217CA10..A5F).
        Dim tracedGame = TracedEngine(nif)
        Dim rootConverted = tracedGame.HasValue AndAlso IsConvertedRoot(chain, tracedGame.Value)
        For Each a In chain
            Dim v = If(engine.HasValue, VisibleAtRest(nif, a, engine.Value), CType(Nothing, Boolean?))
            If v.HasValue Then
                If Not v.Value AndAlso ancestorVis.Undrawn Is Nothing Then
                    ancestorVis = WithIds(NoticeVisController(engine.Value), PreviewModel.FrameNoticeId.VisControllerShown, PreviewModel.FrameNoticeId.VisControllerNotDrawn)
                End If
            ElseIf NodeHiddenAtLoad(a) AndAlso Not (rootConverted AndAlso a Is chain(chain.Count - 1)) Then
                hidden = True
            End If
        Next
        Dim own = If(engine.HasValue, VisibleAtRest(nif, TryCast(shape, NiAVObject), engine.Value), CType(Nothing, Boolean?))
        Dim cull As (Drawn As String, Undrawn As String, DrawnId As PreviewModel.FrameNoticeId, UndrawnId As PreviewModel.FrameNoticeId)
        Dim causa = NodeCullCause.None
        If own.HasValue AndAlso Not own.Value Then
            cull = WithIds(NoticeVisController(engine.Value), PreviewModel.FrameNoticeId.VisControllerShown, PreviewModel.FrameNoticeId.VisControllerNotDrawn)
        Else
            cull = BoundCull(nif, shape, chain)
            If cull.Undrawn Is Nothing Then cull = ancestorVis
            If cull.Undrawn Is Nothing Then
                Dim nc = NodeCull(nif, chain, engine, bounds)
                cull = WithIds((nc.Drawn, nc.Undrawn), PreviewModel.FrameNoticeId.NodeRadius0Shown, PreviewModel.FrameNoticeId.NodeRadius0NotDrawn)
                causa = nc.Cause
            End If
        End If
        ' Item 2b r19b-02 / r19b-13: when Fallout 4's culling walks the scene (the frame's engine; without a frame, the NIF's game) it
        ' reaches the object and calls its OnVisible (slot 57), which for the NiGeometry family is `ret` (Fo4GeometryClass.NotRegistered):
        ' the last cut of the walk, after the node and bound laws above. A class this law does not trace (Untraced; none the app loads,
        ' Nifcontent_Class_Manolo.SupportedShape): HUECO, declared in the notice, and not registered - no G-buffer pass is built for it.
#If DEBUG Then
        Dim culler = If(GateLoadLawsOnly, CType(Nothing, Boolean?), If(cullingEngineIsSse, engine))
#Else
        Dim culler = If(cullingEngineIsSse, engine)
#End If
        If cull.Undrawn Is Nothing AndAlso culler.HasValue AndAlso Not culler.Value Then
            Select Case Fo4GeometryClassOf(shape)
                Case Fo4GeometryClass.NotRegistered
#If DEBUG Then
                    ' Item 2b oracles' directed mutant (Fo4GBufferConstants.GateMutantOn): the law before r19b-02 - the culling registers
                    ' the NiGeometry family (with MaterialData.Fo4GeometryType's type byte 0: no packet). Here and not in Fo4GeometryClassOf:
                    ' since r19b-13 an Untraced class is not registered either, so a mutant returning Untraced no longer restores that law.
                    If Fo4GBufferConstants.GateMutantOn("geomclass-notreg-ignored") Then Exit Select
#End If
                    cull = WithIds(NoticeFo4NotRegistered(shape.GetType().Name), PreviewModel.FrameNoticeId.Fo4UnregisteredClassShown,
                                   PreviewModel.FrameNoticeId.Fo4UnregisteredClassNotDrawn)
                Case Fo4GeometryClass.Untraced
                    cull = WithIds(NoticeFo4Untraced(shape.GetType().Name), PreviewModel.FrameNoticeId.Fo4UntracedClassShown,
                                   PreviewModel.FrameNoticeId.Fo4UntracedClassNotDrawn)
            End Select
        End If
        Return New LoadState(hidden, cull.Undrawn, cull.Drawn, causa, cull.UndrawnId, cull.DrawnId)
    End Function

    ''' <summary>El bit oculto de un nodo tras su LoadBinary: el del archivo, salvo un nodo de rango, cuyo SetCurrent lo pisa con
    ''' Not (Min &lt;= Current &lt;= Max) (SSE 0x140FDD838..0x140FDD865, FO4 0x1417D38E8..0x1417D390B). Byte de VB = sin signo.</summary>
    Public Function NodeHiddenAtLoad(node As NiNode) As Boolean
        Dim rn = TryCast(node, BSRangeNode)
        If rn IsNot Nothing Then Return Not (rn.Min <= rn.Current AndAlso rn.Current <= rn.Max)
        Return (node.Flags_ui And 1UI) <> 0UI
    End Function

    ''' <summary>Pto 3a: the visibility a NiVisController of <paramref name="obj"/>'s controller chain writes at the preview's rest (FO4
    ''' Update 0x141744FD0, vt 0x14268E038 slot 42: SetAppCulled(!value), bit 0 of [obj+0x108]; SSE 0x140F8A340, vt 0x141A5C0E0 slot 39:
    ''' bit 0 of [obj+0xF4] = !value, 0x140F8A407..426): True = shown (value &lt;&gt; 0), False = hidden (value 0); Nothing when no
    ''' controller of the chain writes (ControllerRestLaw.BoolAtRest). Several: the last of the chain wins (UpdateControllers 0x1416CF440,
    ''' DEDUCED as in ControllerRestLaw). The chain is the object's own, the one its update walks (as MaterialAtRest reads the
    ''' property's); the controller's Target field is not read.</summary>
    Friend Function VisibleAtRest(nif As Nifcontent_Class_Manolo, obj As NiAVObject, isSse As Boolean) As Boolean?
        If obj Is Nothing Then Return Nothing
        Dim r As Boolean? = Nothing
        For Each c In nif.CadenaDeControllers(obj.Controller)
            Dim vc = TryCast(c, NiVisController)
            If vc Is Nothing Then Continue For
            Dim interp = nif.GetBlock(vc.Interpolator)
            Dim bi = TryCast(interp, NiBoolInterpolator)
            Dim data = If(bi Is Nothing, Nothing, nif.GetBlock(bi.Data))
            Dim v = ControllerRestLaw.BoolAtRest(vc, interp, data, isSse)
            If v.HasValue Then r = (v.Value <> 0)
        Next
        Return r
    End Function

    ''' <summary>The parents of <paramref name="obj"/>, from its direct parent to the root, by the app's parent law (NifFile.GetParentNode,
    ''' the one Transform_Class.GetGlobalTransform walks). The cycle guard is not a threshold: a malformed NIF with a cycle of Children
    ''' would hang the render.</summary>
    Friend Function ParentChain(nif As NifFile, obj As INiObject) As List(Of NiNode)
        Dim chain As New List(Of NiNode)
        Dim p = nif.GetParentNode(obj)
        While p IsNot Nothing AndAlso Not chain.Contains(p)
            chain.Add(p)
            p = nif.GetParentNode(p)
        End While
        Return chain
    End Function

    ''' <summary>The world scale of an object: its parents' scales from the root down, times its own, in Single (padre x local: SSE
    ''' 0x140F0303C..0x140F03049, FO4 0x1416C8CAD -&gt; 0x140344966). <paramref name="chain"/> = ParentChain; <paramref name="rootAbs"/> =
    ''' the root is a converted Fallout 4 root, whose scale enters as |s| (andps 0x14217CDC0..DCD, rev-16).</summary>
    Friend Function WorldScale(nif As NifFile, chain As List(Of NiNode), ownScale As Single, rootAbs As Boolean) As Single
        Dim ws As Single = 1.0F
        For i = chain.Count - 1 To 0 Step -1
            Dim s = DrawnScaleOf(nif, chain(i))
            ws = ws * If(rootAbs AndAlso i = chain.Count - 1, Math.Abs(s), s)
        Next
        Return ws * ownScale
    End Function

    ''' <summary>Ola 0c parte 2 (the connection): the scale <paramref name="o"/> is drawn with - what its NiTransformControllers write at
    ''' rest (NodeRestLayer.DrawnScale) - so the world scales and bounds of this module follow the drawn nodes. A NifFile that is not
    ''' the app's NIF content (no controller chain reader): the block's own.</summary>
    Private Function DrawnScaleOf(nif As NifFile, o As NiAVObject) As Single
        Dim m = TryCast(nif, Nifcontent_Class_Manolo)
        Return If(m Is Nothing, o.Scale, NodeRestLayer.DrawnScale(o, m))
    End Function

    ''' <summary>Ola 0c parte 2: the world <paramref name="o"/> is drawn with (NodeRestLayer.DrawnGlobal).</summary>
    Private Function DrawnWorldOf(nif As Nifcontent_Class_Manolo, o As NiAVObject) As Transform_Class
        Return NodeRestLayer.DrawnGlobal(o, nif)
    End Function

    ''' <summary>The depth-first walk of OnVisible from block <paramref name="root"/> (children 0..n-1: SSE 0x140EE2D10..D33, FO4
    ''' 0x1416BF910..930): each block with its parent's index (-1 for the root), in visit order. A block in <paramref name="visited"/> is
    ''' not visited again (a child under two parents: its first visit; a malformed cycle cannot hang). The walk of the registration
    ''' order (PreviewModel.NifWalkOrder).</summary>
    Friend Iterator Function WalkDepthFirst(nif As NifFile, root As Integer, visited As HashSet(Of Integer)) As IEnumerable(Of (Block As Integer, Parent As Integer))
        Dim stack As New Stack(Of (Block As Integer, Parent As Integer))
        stack.Push((root, -1))
        Do While stack.Count > 0
            Dim e = stack.Pop()
            If Not visited.Add(e.Block) Then Continue Do
            Yield e
            Dim n = TryCast(nif.Blocks(e.Block), NiNode)
            If n?.Children Is Nothing Then Continue Do
            Dim kids = n.Children.Indices.ToList()
            For j = kids.Count - 1 To 0 Step -1
                If kids(j) >= 0 AndAlso kids(j) < nif.Blocks.Count Then stack.Push((kids(j), e.Block))
            Next
        Loop
    End Function

    ''' <summary>The NiNode blocks no node lists as a child, in block order: the roots the walks start from (PreviewModel.NifWalkOrder and
    ''' PreviewModel.Fo4FadeNodes).</summary>
    Friend Function ParentlessNodes(nif As NifFile) As List(Of Integer)
        Dim hasParent As New HashSet(Of Integer)
        For Each b In nif.Blocks
            Dim n = TryCast(b, NiNode)
            If n?.Children Is Nothing Then Continue For
            For Each k In n.Children.Indices
                If k >= 0 Then hasParent.Add(k)
            Next
        Next
        Return Enumerable.Range(0, nif.Blocks.Count).Where(Function(i) TypeOf nif.Blocks(i) Is NiNode AndAlso Not hasParent.Contains(i)).ToList()
    End Function

    ''' <summary>Ola 0c ptos 25 / 14 (resultado5 item 2): the geometry list of a BSFadeNode root as 0x14217ED30 builds it - the recursive
    ''' visitor 0x14217F2C0 from <paramref name="root"/>: every BSGeometry (vt+0x40, 0x14217F315; it also writes [prop+0x48] = the root,
    ''' 0x14217F34E..357) appended in DFS pre-order by child index (0x14217F621..), the hidden ones included (0x14217F3AB..3E3), nested
    ''' BSFadeNodes walked (0x14217F501..51F), a NiSwitchNode walking only its active child [+0x144] (0x14217F531..58C). Each with its
    ''' parent's world scale (WorldScale's law, carried down; a converted root's scale as |s|, rev-16). A block already visited is not
    ''' visited again (the cycle guard of a malformed NIF; a block under two parents is listed once: NOT TRACED what the visitor does).
    ''' HasUnclassified (rev-17): the walk met a NiAVObject that is neither a NiNode nor a BSTriShape (a particle system, a light...),
    ''' whose membership in the list is not classified.</summary>
    Friend Function FadeListGeometries(nif As NifFile, root As Integer) As (Items As List(Of (Block As Integer, WsParent As Single)), HasUnclassified As Boolean)
        Dim out As New List(Of (Block As Integer, WsParent As Single))
        Dim unclassified = False
        Dim rootNode = TryCast(nif.Blocks(root), NiNode)
        Dim converted = rootNode IsNot Nothing AndAlso RootKindOf(rootNode) = RootKind.Converted
        Dim visited As New HashSet(Of Integer)
        Dim stack As New Stack(Of (Block As Integer, WsParent As Single))
        stack.Push((root, 1.0F))
        Do While stack.Count > 0
            Dim e = stack.Pop()
            If Not visited.Add(e.Block) Then Continue Do
            Dim o = TryCast(nif.Blocks(e.Block), NiAVObject)
            If o Is Nothing Then Continue Do
            If TypeOf o Is BSTriShape Then
                out.Add(e)
                Continue Do
            End If
            Dim n = TryCast(o, NiNode)
            If n Is Nothing Then
                unclassified = True
                Continue Do
            End If
            If n.Children Is Nothing Then Continue Do
            Dim ns = DrawnScaleOf(nif, n)
            Dim ws As Single = e.WsParent * If(converted AndAlso e.Block = root, Math.Abs(ns), ns)
            Dim kids = n.Children.Indices.ToList()
            Dim sw = TryCast(n, NiSwitchNode)
            If sw IsNot Nothing AndAlso Not (converted AndAlso e.Block = root) Then
                Dim activo = CLng(sw.Index)
                kids = If(activo < kids.Count, New List(Of Integer) From {kids(CInt(activo))}, New List(Of Integer))
            End If
            For j = kids.Count - 1 To 0 Step -1
                If kids(j) >= 0 AndAlso kids(j) < nif.Blocks.Count Then stack.Push((kids(j), ws))
            Next
        Loop
        Return (out, unclassified)
    End Function

    ''' <summary>The engine whose laws this module transcribes for <paramref name="nif"/>: True Skyrim SE, False Fallout 4, Nothing any
    ''' other (no law is applied). Also SkinningHelper.MountedSkin's engine.</summary>
    Friend Function TracedEngine(nif As NifFile) As Boolean?
        Dim ver = nif.Header?.Version
        If ver Is Nothing Then Return Nothing
        If ver.IsSSE() Then Return True
        If ver.IsFO4() Then Return False
        Return Nothing
    End Function

    ''' <summary>C-NAN. <paramref name="chain"/> = padres de la forma, del padre directo a la raíz.</summary>
    Private Function BoundCull(nif As NifFile, shape As INiShape, chain As List(Of NiNode)) As (Drawn As String, Undrawn As String, DrawnId As PreviewModel.FrameNoticeId, UndrawnId As PreviewModel.FrameNoticeId)
#If DEBUG Then
        If GateIgnoreBoundCull Then Return Nothing
#End If
        Dim engine = TracedEngine(nif)
        If Not engine.HasValue Then Return Nothing                           ' sólo los dos motores trazados
        Dim isSse = engine.Value
        Dim tri = TryCast(shape, BSTriShape)                                ' familia BSGeometry (0x140EFC150 / 0x1416D4EA0)
        If tri Is Nothing Then Return Nothing
        ' Con skin el bound de mundo sale de los huesos, no de la esfera del modelo (SSE 0x140EFC870, FO4 0x1416D5502).
        If shape.SkinInstanceRef IsNot Nothing AndAlso Not shape.SkinInstanceRef.IsEmpty() Then Return Nothing
        If (tri.Flags_ui And &H800UI) <> 0UI Then Return Nothing                      ' SSE 0x140FEDA9A, FO4 0x1417E1C82
        Dim g = GeometryWorldRadius(nif, tri, WorldScale(nif, chain, 1.0F, IsConvertedRoot(chain, isSse)), isSse)
        If BitConverter.SingleToInt32Bits(g.Radius) <> 0 Then Return Nothing           ' cmp dword ..., 0
        If g.NaNSphere Then Return WithIds(NoticeNaN(), PreviewModel.FrameNoticeId.BoundNaNShown, PreviewModel.FrameNoticeId.BoundNaNNotDrawn)
        If BitConverter.SingleToInt32Bits(tri.Bounds.Radius) = 0 Then
            Return WithIds(NoticeRadius0(isSse), PreviewModel.FrameNoticeId.BoundRadius0Shown, PreviewModel.FrameNoticeId.BoundRadius0NotDrawn)
        End If
        Return WithIds(NoticeScale0(isSse), PreviewModel.FrameNoticeId.ScaleZeroShown, PreviewModel.FrameNoticeId.ScaleZeroNotDrawn)
    End Function

    ''' <summary>C-NAN's world radius of a BSGeometry without skin (rev-10, the one owner for BoundCull and GeometryBound): model radius x
    ''' world scale (SSE 0x140EFCFDF, FO4 0x1416D5FD0), the world scale its parent's (<paramref name="wsParent"/>) x its own; the model
    ''' sphere as its game's LoadBinary keeps it (LoadedSphere).</summary>
    Private Function GeometryWorldRadius(nif As NifFile, tri As BSTriShape, wsParent As Single, isSse As Boolean) As (Radius As Single, NaNSphere As Boolean)
        Dim s = LoadedSphere(tri.Bounds.Center, tri.Bounds.Radius, isSse)
        Return (s.Radius * (wsParent * DrawnScaleOf(nif, tri)), s.NaN)
    End Function

    ''' <summary>THE SPHERE A GEOMETRY'S LoadBinary KEEPS FROM THE FILE - the one owner of the rule (probador S3 r2 H3: it was written twice, here
    ''' and in ExactGeometrySphere): Skyrim SE's BSGeometry::LoadBinary loads a sphere with NaN in any of its four floats as centre 0 radius 0
    ''' (_fdtest = 2, 0x140EFC18B..0x140EFC21A); Fallout 4's (0x1416D4EA0) keeps the file's (<paramref name="nanToZero"/> False). NaN = the
    ''' rule applied (the C-NAN notice).</summary>
    Private Function LoadedSphere(c As Numerics.Vector3, radius As Single, nanToZero As Boolean) As (Center As Vector3, Radius As Single, NaN As Boolean)
        Dim nan = nanToZero AndAlso (Single.IsNaN(c.X) OrElse Single.IsNaN(c.Y) OrElse Single.IsNaN(c.Z) OrElse Single.IsNaN(radius))
#If DEBUG Then
        ' ParityGate sse-fade-node [nan] (probador S3 r3 R3-3 / M9): the centre's y and z not looked at.
        If Fo4GBufferConstants.GateMutantOn("sse-nan-x-only") Then nan = nanToZero AndAlso (Single.IsNaN(c.X) OrElse Single.IsNaN(radius))
#End If
        Return (If(nan, Vector3.Zero, New Vector3(c.X, c.Y, c.Z)), If(nan, 0.0F, radius), nan)
    End Function

    ' ================================================================= pto 14: the world bound of a node, by its class

    ''' <summary>What this module knows of an object's world bound.</summary>
    Friend Enum BoundKind
        ''' <summary>Its class's UpdateWorldBound is not transcribed (or not classified): nothing is decided from it.</summary>
        Unknown
        ''' <summary>The engine's sphere, computed (only when its radius is not &gt; 0: the cut needs the exact bits).</summary>
        Exact
        ''' <summary>A radius &gt; 0: a geometry whose world radius is &gt; 0, a skinned geometry (its bound comes from the bones,
        ''' SSE 0x140EFC870 / FO4 0x1416D7D50, resultado4 pto 14), or a union holding one - MergeBound keeps a radius &gt; 0 (it
        ''' returns A, B, or (rB + dist + rA) / 2 with |rB - rA| &lt; dist) or NaN when a NaN enters: never the bits 0.</summary>
        Positive
    End Enum

    Friend Structure NodeBound
        Public ReadOnly Kind As BoundKind
        Public ReadOnly Sphere As EngineWorldBound.Sphere
        ''' <summary>Rev-18: the branch of the law that produced an Exact bound (the sweep's sub-cause).</summary>
        Public ReadOnly Cause As NodeCullCause
        Public Sub New(kind As BoundKind, sphere As EngineWorldBound.Sphere, Optional cause As NodeCullCause = NodeCullCause.None)
            Me.Kind = kind : Me.Sphere = sphere : Me.Cause = cause
        End Sub
    End Structure

    Private Function UnknownBound() As NodeBound
        Return New NodeBound(BoundKind.Unknown, New EngineWorldBound.Sphere())
    End Function
    Private Function PositiveBound() As NodeBound
        Return New NodeBound(BoundKind.Positive, New EngineWorldBound.Sphere())
    End Function
    ''' <summary>Radius 0 (its centre is not read: a union skips a radius dword 0), with the branch that gave it.</summary>
    Private Function ZeroBound(cause As NodeCullCause) As NodeBound
        Return New NodeBound(BoundKind.Exact, New EngineWorldBound.Sphere(Vector3.Zero, 0.0F), cause)
    End Function
    Private Function IsPositive(b As NodeBound) As Boolean
        Return b.Kind = BoundKind.Positive OrElse (b.Kind = BoundKind.Exact AndAlso b.Sphere.Radius > 0.0F)
    End Function

    ''' <summary>Pto 14: OnVisible (FO4 0x1416BF8C0 slot 57, SSE 0x140EE2CC0 slot 52; BSCullingProcess FO4 0x1417E1C60 the same) does not
    ''' walk the children of a node whose world radius is the bit pattern 0 (cmp dword) unless it has flag 0x800. <paramref name="chain"/>
    ''' = the shape's parents, direct parent first; walked from the root down, as OnVisible. A converted Fallout 4 root (rev-16) has no
    ''' 0x800 (its flags are bits 10 / 12 + 0xE) and its scale enters as |s|.</summary>
    Private Function NodeCull(nif As Nifcontent_Class_Manolo, chain As List(Of NiNode), engine As Boolean?,
                              bounds As Dictionary(Of NiAVObject, NodeBound)) As (Drawn As String, Undrawn As String, Cause As NodeCullCause)
#If DEBUG Then
        If GateIgnoreBoundCull Then Return (Nothing, Nothing, NodeCullCause.None)
#End If
        If Not engine.HasValue OrElse chain.Count = 0 Then Return (Nothing, Nothing, NodeCullCause.None)
        Dim memo = If(bounds, New Dictionary(Of NiAVObject, NodeBound)(ReferenceEqualityComparer.Instance))
        Dim root = chain(chain.Count - 1)
        Dim converted = IsConvertedRoot(chain, engine.Value)
        Dim wsParent As Single = 1.0F
        For i = chain.Count - 1 To 0 Step -1
            Dim n = chain(i)
            Dim esRaizConvertida = converted AndAlso i = chain.Count - 1
            ' Skyrim SE: the 0x800 its update leaves (a fade node with a BSMultiBoundNode child, SseCullFlag800).
            Dim f800 = If(engine.Value, SseCullFlag800(nif, n), (n.Flags_ui And &H800UI) <> 0UI)
            If esRaizConvertida OrElse Not f800 Then
                Dim b = BoundOf(nif, n, wsParent, root, engine.Value, memo)
                If b.Kind = BoundKind.Exact AndAlso BitConverter.SingleToInt32Bits(b.Sphere.Radius) = 0 Then
                    Dim nr = NoticeNodeRadius0(engine.Value)
                    Return (nr.Drawn, nr.Undrawn, b.Cause)
                End If
            End If
            Dim ns = DrawnScaleOf(nif, n)
            wsParent = wsParent * If(esRaizConvertida, Math.Abs(ns), ns)
        Next
        Return (Nothing, Nothing, NodeCullCause.None)
    End Function

    ''' <summary>GATE (ParityGate sse-bound-table, Ola SSE S3): the pto 14 cut of <paramref name="shape"/> alone (NodeCull over its chain, a memo of
    ''' this call), whatever the earlier stages of Evaluate decide - the gate counts the shapes whose node cut a class table changes.</summary>
    Friend Function GateNodeCull(nif As Nifcontent_Class_Manolo, shape As INiShape) As (Cut As Boolean, Cause As NodeCullCause)
        If nif Is Nothing OrElse shape Is Nothing Then Return (False, NodeCullCause.None)
        Dim nc = NodeCull(nif, ParentChain(nif, shape), TracedEngine(nif), Nothing)
        Return (nc.Undrawn IsNot Nothing, nc.Cause)
    End Function

    ''' <summary>The world bound <paramref name="obj"/> gets from its class's update (pto 14 / pto 16), memoized for one evaluation.
    ''' <paramref name="wsParent"/> = its parent's world scale (WorldScale's law, carried down). Classes (resultado5 item 3: the 26 owners
    ''' of FO4 slot 51 0x1416BF480 and the ones that change slot 48): the geometry-list nodes (IsGeometryListClass) at the root; NiSwitchNode
    ''' (slot 51 0x1416CC370); BSMultiBoundNode (0x1417E9A70); BSOrderedNode (0x1422450F0); the plain NiNode law (IsNiNodeLawClass). Skyrim
    ''' SE: its own table and recursion (SseBoundOf, the culling's reading, over the same memo). Anything else: unknown.</summary>
    Private Function BoundOf(nif As Nifcontent_Class_Manolo, obj As NiAVObject, wsParent As Single, root As NiNode, isSse As Boolean,
                             memo As Dictionary(Of NiAVObject, NodeBound)) As NodeBound
        If isSse Then Return SseBoundOf(nif, obj, wsParent, New SseBoundContext(False, memo, Nothing))
        Dim known As NodeBound
        If memo.TryGetValue(obj, known) Then Return known
        memo(obj) = UnknownBound()                                          ' a malformed cycle reads as unknown
        Dim r As NodeBound
        Dim tri = TryCast(obj, BSTriShape)
        Dim node = TryCast(obj, NiNode)
        Dim nodeScale = If(node Is Nothing, 1.0F, DrawnScaleOf(nif, node))
        If tri IsNot Nothing Then
            r = GeometryBound(nif, tri, wsParent, isSse)
        ElseIf node Is Nothing Then
            ' Another NiAVObject class (lights, particles, legacy NiGeometry): its bound is not classified (bound16_out.txt).
            r = UnknownBound()
        ElseIf node Is root Then
            ' The model loader 0x1417B39B0 with load flag 0x10 turns a root that is not a BSFadeNode into a BSFadeNode built from it
            ' (0x1417B3BB8..BD6, 0x14217C970, measured live); 0x14217DFC0 replaces its bound with its geometry list at the top-level
            ' update. Which loads set flag 0x10: REFR and actors measured live, the rest NOT TRACED. A wrapped root (rev-16) keeps its
            ' own class's law under a new node: unknown here.
            r = If(RootKindOf(node) = RootKind.Wrapped, UnknownBound(), FadeRootBound(nif, node))
        ElseIf IsGeometryListClass(node) Then
            ' A geometry-list node that is not the root: what 0x14217DFC0 does outside the top-level update is NOT TRACED.
            r = UnknownBound()
        ElseIf node.GetType() Is GetType(NiSwitchNode) Then
            r = SwitchBound(nif, DirectCast(node, NiSwitchNode), wsParent * nodeScale, root, memo)
        ElseIf node.GetType() Is GetType(BSMultiBoundNode) Then
            ' 0x1417E9A70: with a multibound ([+0x140]+0x18) the bound is its shape's vfunc +0x170 (NOT TRACED); without one, NiNode's.
            Dim mbo = nif.GetBlock(DirectCast(node, BSMultiBoundNode).MultiBound)
            r = If(mbo IsNot Nothing AndAlso mbo.Data IsNot Nothing AndAlso Not mbo.Data.IsEmpty(), UnknownBound(),
                   NiNodeBound(nif, node, wsParent * nodeScale, root, isSse, memo))
        ElseIf node.GetType() Is GetType(BSOrderedNode) Then
            r = OrderedBound(nif, DirectCast(node, BSOrderedNode), wsParent * nodeScale, root, memo)
        ElseIf IsNiNodeLawClass(node) Then
            r = NiNodeBound(nif, node, wsParent * nodeScale, root, isSse, memo)
        Else
            r = UnknownBound()
        End If
        memo(obj) = r
        Return r
    End Function

    ''' <summary>Fallout 4's NIF classes that keep NiNode's UpdateDownwardPass and its UpdateWorldBound (slot 51 0x1416BF480; resultado5
    ''' item 3): NiNode, BSValueNode, BSRangeNode, BSBlastNode, BSDebrisNode. BSDamageStage, BSMasterParticleSystem and BSFaceGenNiNode
    ''' have their own slot 48 (not transcribed: unknown).</summary>
    Private Function IsNiNodeLawClass(node As NiNode) As Boolean
        Dim t = node.GetType()
        Return t Is GetType(NiNode) OrElse t Is GetType(BSValueNode) OrElse t Is GetType(BSRangeNode) OrElse
               t Is GetType(BSBlastNode) OrElse t Is GetType(BSDebrisNode)
    End Function

    ''' <summary>The NIF classes whose slot 48 is 0x14217DFC0 (resultado5 item 3: BSFadeNode, BSLeafAnimNode, BSTreeNode; RootFacade is
    ''' not a NIF class): their bound is their geometry list's (0x14217EE50).</summary>
    Private Function IsGeometryListClass(node As NiNode) As Boolean
        Dim t = node.GetType()
        Return t Is GetType(BSFadeNode) OrElse t Is GetType(BSLeafAnimNode) OrElse t Is GetType(BSTreeNode)
    End Function

    ''' <summary>NiNode::UpdateWorldBound (FO4 0x1416BF480 slot 51, SSE 0x140EE2920 slot 47, resultado5 item 1): with flag bit 13 (0x2000)
    ''' it does not touch the bound (0x1416BF48F..495), which keeps the constructor's - radius 0.0 (NiAVObject ctor 0x1416C91F0 -&gt;
    ''' initializer 0x1416E7B00, 0x1416E7B59..B64; Skyrim SE's is SseNodeUnion's, F0.2); otherwise radius 0
    ''' (0x1416BF4A5), the first child whose world radius dword is not 0 copied whole (0x1416BF4C9..50D) and every later child whose
    ''' radius dword is not 0 merged in child-index order (0x1416BF550..567; MergeBound: FO4 0x1416E8350, SSE 0x140EFECA0 at
    ''' 0x140EE2A07). The filter is a dword compare: only +0.0 is left out; -0.0, negatives and NaN enter. A child of radius &gt; 0 keeps
    ''' the union off the bits 0 whatever follows (IsPositive).</summary>
    Private Function NiNodeBound(nif As Nifcontent_Class_Manolo, node As NiNode, wsNode As Single, root As NiNode, isSse As Boolean,
                                 memo As Dictionary(Of NiAVObject, NodeBound)) As NodeBound
        If (node.Flags_ui And &H2000UI) <> 0UI Then Return ZeroBound(NodeCullCause.Bit13)
        If node.Children Is Nothing Then Return ZeroBound(NodeCullCause.ChildrenRadius0)
        Dim exact As New List(Of EngineWorldBound.Sphere)
        Dim unknown = False
        For Each k In node.Children.Indices
            If k < 0 OrElse k >= nif.Blocks.Count Then Continue For
            Dim child = TryCast(nif.GetBlock(k), NiAVObject)
            If child Is Nothing Then Continue For
            Dim b = BoundOf(nif, child, wsNode, root, isSse, memo)
            If IsPositive(b) Then Return PositiveBound()
            If b.Kind = BoundKind.Unknown Then unknown = True : Continue For
            If BitConverter.SingleToInt32Bits(b.Sphere.Radius) <> 0 Then exact.Add(b.Sphere)
        Next
        If unknown Then Return UnknownBound()
        If exact.Count = 0 Then Return ZeroBound(NodeCullCause.ChildrenRadius0)
        Dim acc = exact(0)
        For i = 1 To exact.Count - 1
            acc = EngineWorldBound.MergeBound(acc, exact(i))
        Next
        Return New NodeBound(BoundKind.Exact, acc, NodeCullCause.ChildrenRadius0)
    End Function

    ''' <summary>NiSwitchNode (FO4 slot 51 0x1416CC370; vt 0x142685710, slot 48 0x1416CBF20): the active child's ([+0x144] = Index) bound,
    ''' copied (0x1416CBFC7..CC03A). An index outside the children: NOT TRACED (unknown).</summary>
    Private Function SwitchBound(nif As Nifcontent_Class_Manolo, sw As NiSwitchNode, wsNode As Single, root As NiNode,
                                 memo As Dictionary(Of NiAVObject, NodeBound)) As NodeBound
        If sw.Children Is Nothing Then Return UnknownBound()
        Dim kids = sw.Children.Indices.ToList()
        Dim idx = CLng(sw.Index)
        If idx >= kids.Count Then Return UnknownBound()
        Dim k = kids(CInt(idx))
        If k < 0 OrElse k >= nif.Blocks.Count Then Return UnknownBound()
        Dim child = TryCast(nif.GetBlock(k), NiAVObject)
        If child Is Nothing Then Return UnknownBound()
        Dim b = BoundOf(nif, child, wsNode, root, False, memo)
        If b.Kind <> BoundKind.Exact Then Return b
        Return New NodeBound(BoundKind.Exact, b.Sphere, NodeCullCause.ActiveChild)
    End Function

    ''' <summary>BSOrderedNode (slot 48 0x1422450F0 = NiNode's UpdateDownwardPass + 0x142245150, resultado5 item 3): with flag bit 13 and
    ''' [+0x150] (the NIF's Static Bound) not 0, the bound is its static bound (+0x140..14C, the NIF's Alpha Sort Bound) in world space -
    ''' the centre rotated and translated, the radius x the world scale (0x142245154..2BD); otherwise NiNode's.</summary>
    Private Function OrderedBound(nif As Nifcontent_Class_Manolo, o As BSOrderedNode, wsNode As Single, root As NiNode,
                                  memo As Dictionary(Of NiAVObject, NodeBound)) As NodeBound
        If (o.Flags_ui And &H2000UI) = 0UI OrElse o.StaticBound.RawValue = 0UI Then Return NiNodeBound(nif, o, wsNode, root, False, memo)
        Dim sb = o.AlphaSortBound
        Dim wr As Single = sb.W * wsNode
        If wr > 0.0F Then Return PositiveBound()
        Dim placed = EngineWorldBound.Place(DrawnWorldOf(nif, o), New EngineWorldBound.Sphere(New Vector3(sb.X, sb.Y, sb.Z), sb.W))
        Return New NodeBound(BoundKind.Exact, New EngineWorldBound.Sphere(placed.Center, wr), NodeCullCause.StaticBound)
    End Function

    ''' <summary>The root geometry-list node's bound (FO4 slot 48 0x14217DFC0 at the top-level update -&gt; 0x14217EE50 =
    ''' EngineWorldBound.FadeNodeBound, resultado5 item 2): radius &gt; 0 when a geometry of its list (FadeListGeometries) has a world
    ''' radius &gt; 0 (comiss, 0x14217EED0..EF1; the first copied, the rest merged: the union stays &gt; 0), else radius 0 - unknown when
    ''' the walk met an unclassified object and no geometry is &gt; 0 (rev-17).</summary>
    Private Function FadeRootBound(nif As Nifcontent_Class_Manolo, root As NiNode) As NodeBound
        Dim rootIndex As Integer
        If Not nif.GetBlockIndex(root, rootIndex) Then Return UnknownBound()
        Dim lista = FadeListGeometries(nif, rootIndex)
        For Each g In lista.Items
            Dim geo = DirectCast(nif.Blocks(g.Block), BSTriShape)
            If IsPositive(GeometryBound(nif, geo, g.WsParent, False)) Then Return PositiveBound()
        Next
        If lista.HasUnclassified Then Return UnknownBound()
        Return ZeroBound(NodeCullCause.RootList)
    End Function

    ''' <summary>A BSGeometry's world bound: skinned - Positive (from the bones); otherwise radius = model radius x world scale (C-NAN:
    ''' 0x140EFCFDF / 0x1416D5FD0), a Skyrim SE sphere with NaN loaded as centre 0 radius 0 (0x140EFC18B..0x140EFC21A); a radius &gt; 0 is
    ''' Positive, any other the exact sphere placed by its world (SSE 0x140EFC810 -&gt; 0x140EFCF20, FO4 0x1416D54A0 -&gt; 0x1416D5EF0).</summary>
    Private Function GeometryBound(nif As Nifcontent_Class_Manolo, tri As BSTriShape, wsParent As Single, isSse As Boolean) As NodeBound
        If tri.SkinInstanceRef IsNot Nothing AndAlso Not tri.SkinInstanceRef.IsEmpty() Then Return PositiveBound()
        Dim g = GeometryWorldRadius(nif, tri, wsParent, isSse)
        If g.Radius > 0.0F Then Return PositiveBound()
        Dim b = tri.Bounds
        Dim c = If(g.NaNSphere, Vector3.Zero, New Vector3(b.Center.X, b.Center.Y, b.Center.Z))
        Dim placed = EngineWorldBound.Place(DrawnWorldOf(nif, tri), New EngineWorldBound.Sphere(c, 0.0F))
        Return New NodeBound(BoundKind.Exact, New EngineWorldBound.Sphere(placed.Center, g.Radius))
    End Function

    ' ================================================================= Skyrim SE: the per-frame bound of every class (Ola SSE S3 F2.3, D-S3-4)

    ''' <summary>The per-frame bound law of a Skyrim SE NiAVObject class: the owner of its slot 44 (UpdateDownwardPass, vt +0x160, the update
    ''' the frame runs; s3f_slot44_laws.txt, s3f_slot44_rest.txt, s3f_node_updates.txt). 17 owners for the 61 classes of the RTTI census.</summary>
    Friend Enum SseUpdateLaw
        ''' <summary>A class outside the census: the loader makes no object of it (no vtable), nothing is decided.</summary>
        NotInCensus
        ''' <summary>0x140EE24D0, NiNode's: every child updated (0x140EE258C / 0x140EE261C) and the bound inline - without flag bit 13
        ''' radius 0 (0x140EE255B), the first child of radius dword != 0 copied whole (0x140EE25AB..25D9), the later ones of radius dword
        ''' != 0 merged (MergeBound 0x140EFECA0 at 0x140EE2646, the bit 13 re-read each time 0x140EE2622..262D); with bit 13 the bound
        ''' is left as it is (0x140EE2550..2555).</summary>
        NodeUnion
        ''' <summary>0x140439650 BSFaceGenNiNode: not hidden ([+0xF4] bit 0, 0x14043965F) its FaceGen update 0x14043A4E0 (no bound
        ''' write), then always NiNode's (jmp 0x140EE24D0, 0x14043968E).</summary>
        FaceGenNode
        ''' <summary>0x140EF4D10 BSFlattenedBoneTree: NiNode's (0x140EF4D19), then the bone tree 0x140EF4F50 (no bound write).</summary>
        FlattenedBoneTree
        ''' <summary>0x140FD8FC0 BSTempNodeManager: the temp nodes' life 0x140FD90B0 (no bound write) and NiNode's (0x140FD8FF9).</summary>
        TempNodeManager
        ''' <summary>0x140FCE410 BSMultiBoundRoom: NiNode's.</summary>
        MultiBoundRoom
        ''' <summary>0x140FFB660 BSMasterParticleSystem: NiNode's with the emitters' time (0x140FFB6D5..6FD) when its emitter count word
        ''' [+0x160] is above 0 or 0x140FFBE80 finds a particle system whose data has particles (0x140FFB6BF..6D3); else no update.</summary>
        MasterParticleSystem
        ''' <summary>0x141570720 BSOrderedNode: NiNode's, then 0x1415707F0 - with bit 13 and [+0x138] the Alpha Sort Bound placed.</summary>
        OrderedNode
        ''' <summary>0x140EEDC40 NiSwitchNode: Switch Node Flags bit 0 - only the active child [+0x12C] (signed; below 0 or a null child:
        ''' the bound left as it is, 0x140EEDCE7..D01) updated and its bound copied (0x140EEDD2E..D5A); without the bit NiNode's (0x140EEDD90).</summary>
        SwitchNode
        ''' <summary>0x140FE0040 BSDamageStage: hidden ([+0xF4] bit 0) nothing, else NiNode's.</summary>
        DamageStage
        ''' <summary>0x140FF3080 BSMultiBoundNode: its multibound's world shape (slot 46 with the inverse world, NiNode's, slot 46 with the
        ''' world, 0x140FF30A3..3302), its slot 47 0x140FF2F50 (the shape's sphere, slot 43; without a multibound the union of the
        ''' children's bounds without the bit 13 test), then its fade-node parent's flag bit 11 = (Culling Mode == 1) and, with mode 1,
        ''' that parent's radius 1.0 (0x140FF3314..358).</summary>
        MultiBoundNode
        ''' <summary>0x140EFC6E0 the BSGeometry family: slot 47 0x140EFC810 (the app's RenderableMesh.WorldBoundSphere / GeometryBound).</summary>
        Geometry
        ''' <summary>0x140F0B010 the NiGeometry family: slot 47 0x140F0C600 - skin [+0x128] from the bones, else its data block's Bounding
        ''' Sphere [data+0x18] placed by the world (0x140F0C7B4..7C6).</summary>
        NiGeometry
        ''' <summary>0x140F15D20 NiParticleMeshes: the time and the update flag (+0x168, +0x16C), then the geometry's (jmp 0x140EFC6E0).</summary>
        ParticleMeshes
        ''' <summary>0x141533BF0 BSParticleShaderGeometry: the geometry's (0x141533C02), then its dynamic vertex buffer (no bound write).</summary>
        ParticleShaderGeometry
        ''' <summary>0x140F99A30 NiParticleSystem / BSStripParticleSystem: the simulation 0x140F99F40, then the geometry's: the model sphere
        ''' +0x110 is the file's Bounding Sphere until the simulation changes it - the preview does not simulate (P6, 12-oct-2026).</summary>
        ParticleSystem
        ''' <summary>0x140F9E620 NiMeshParticleSystem: its slot 47 0x140F9E970 copies the sphere of the simulation's object [[+0x158]+0xA8]
        ''' (0x140F9E97E..9B8). That object IS built - the file's NiMeshPSysData - and without a simulation its sphere is the meshes node's
        ''' constructor's (0, 0, 0, 0) (s5\s5_re.md:191-212): the law is ZeroBound. It is applied in Ola SSE S5 (S5 F5.1) by the user's decision
        ''' of 15-nov-2026 on the reviewer's rev-11 («En S5», s3\diseno\s3_decisiones_usuario.md); until then SseBoundOf has no row for it
        ''' (Case Else, unknown) - 0 shapes of the corpus change (fxdragoncrashfurrow01.nif does not refract and its cut stays, s5_re 5.2).</summary>
        MeshParticleSystem
        ''' <summary>0x140EE0B30 NiAVObject (lights, cameras): its slot 47 - lights 0x140EE1320 `ret` (the constructor's sphere), cameras
        ''' 0x140EF1950 (the centre = the world translation, the constructor's radius 0).</summary>
        AVObject
    End Enum

    ''' <summary>One class of Skyrim SE's RTTI census (s3f_rtti_niavobject.txt): its slot 44 owner, its slot 47 and whether its slot 5
    ''' (AsFadeNode, vt +0x28) returns the object (0x1414E7290; the others 0x1401B4CA0 = xor eax, eax).</summary>
    Friend Structure SseClassRow
        Public ReadOnly Law As SseUpdateLaw
        Public ReadOnly Slot44 As ULong
        Public ReadOnly Slot47 As ULong
        Public ReadOnly AsFadeNode As Boolean
        Public Sub New(law As SseUpdateLaw, slot44 As ULong, slot47 As ULong, asFadeNode As Boolean)
            Me.Law = law : Me.Slot44 = slot44 : Me.Slot47 = slot47 : Me.AsFadeNode = asFadeNode
        End Sub
    End Structure

    ''' <summary>THE ONE TABLE class -&gt; per-frame bound law of Skyrim SE (D-S3-4: the cull and the refraction fade read it): the 61 classes
    ''' deriving NiAVObject of SkyrimSE.exe 1.7.104's RTTI (every CompleteObjectLocator x64 of .rdata with offset 0 and its bases,
    ''' s3f_rtti_niavobject.py), by their RTTI name, which is the NIF block name the loader builds (NiflySharp's class names are nif.xml's).
    ''' Gate: ParityGate sse-bound-table (against the census file).</summary>
    Friend ReadOnly SseClassTable As IReadOnlyDictionary(Of String, SseClassRow) = BuildSseClassTable()

    Private Function BuildSseClassTable() As IReadOnlyDictionary(Of String, SseClassRow)
        Dim t As New Dictionary(Of String, SseClassRow)(StringComparer.Ordinal)
        Dim add = Sub(law As SseUpdateLaw, s44 As ULong, s47 As ULong, fade As Boolean, names As String)
                      For Each n In names.Split(","c)
                          t.Add(n.Trim(), New SseClassRow(law, s44, s47, fade))
                      Next
                  End Sub
        add(SseUpdateLaw.NodeUnion, &H140EE24D0UL, &H140EE2920UL, False, "BGSDecalNode, BSBlastNode, BSClearZNode, BSDebrisNode, BSNiNode, BSParticleSystemManager, BSPortalSharedNode, BSRangeNode, BSSceneGraph, BSTempNode, BSValueNode, NiBSPNode, NiNode, SceneGraph, ShadowSceneNode")
        add(SseUpdateLaw.NodeUnion, &H140EE24D0UL, &H140EE2920UL, True, "BSFadeNode, BSLeafAnimNode, BSTreeNode")
        add(SseUpdateLaw.NodeUnion, &H140EE24D0UL, &H140F02ED0UL, False, "NiBillboardNode")
        add(SseUpdateLaw.FaceGenNode, &H140439650UL, &H140EE2920UL, False, "BSFaceGenNiNode")
        add(SseUpdateLaw.FlattenedBoneTree, &H140EF4D10UL, &H140EE2920UL, False, "BSFlattenedBoneTree")
        add(SseUpdateLaw.TempNodeManager, &H140FD8FC0UL, &H140EE2920UL, False, "BSTempNodeManager")
        add(SseUpdateLaw.MultiBoundRoom, &H140FCE410UL, &H140FCE250UL, False, "BSMultiBoundRoom")
        add(SseUpdateLaw.MasterParticleSystem, &H140FFB660UL, &H140EE2920UL, False, "BSMasterParticleSystem")
        add(SseUpdateLaw.OrderedNode, &H141570720UL, &H140EE2920UL, False, "BSOrderedNode")
        add(SseUpdateLaw.SwitchNode, &H140EEDC40UL, &H140EEE080UL, False, "NiSwitchNode")
        add(SseUpdateLaw.DamageStage, &H140FE0040UL, &H140EE2920UL, False, "BSDamageStage")
        add(SseUpdateLaw.MultiBoundNode, &H140FF3080UL, &H140FF2F50UL, False, "BSMultiBoundNode")
        add(SseUpdateLaw.Geometry, &H140EFC6E0UL, &H140EFC810UL, False, "BSDynamicLines, BSDynamicTriShape, BSGeometry, BSInstanceTriShape, BSLODMultiIndexTriShape, BSLines, BSMeshLODTriShape, BSMultiIndexTriShape, BSMultiStreamInstanceTriShape, BSSkinnedDecalTriShape, BSSubIndexLandTriShape, BSSubIndexTriShape, BSTriShape, NiParticles")
        add(SseUpdateLaw.NiGeometry, &H140F0B010UL, &H140F0C600UL, False, "BSLODTriShape, BSSegmentedTriShape, NiGeometry, NiTriBasedGeom, NiTriShape, NiTriStrips")
        add(SseUpdateLaw.ParticleMeshes, &H140F15D20UL, &H140EFC810UL, False, "NiParticleMeshes")
        add(SseUpdateLaw.ParticleShaderGeometry, &H141533BF0UL, &H140EFC810UL, False, "BSParticleShaderGeometry")
        add(SseUpdateLaw.ParticleSystem, &H140F99A30UL, &H140EFC810UL, False, "BSStripParticleSystem, NiParticleSystem")
        add(SseUpdateLaw.MeshParticleSystem, &H140F9E620UL, &H140F9E970UL, False, "NiMeshParticleSystem")
        add(SseUpdateLaw.AVObject, &H140EE0B30UL, &H140EE1320UL, False, "NiAVObject, NiAmbientLight, NiDirectionalLight, NiLight, NiPointLight, NiSpotLight")
        add(SseUpdateLaw.AVObject, &H140EE0B30UL, &H140EF1950UL, False, "BSCubeMapCamera, NiCamera")
        Return t
    End Function

    ''' <summary>The row of <paramref name="obj"/>'s class (SseClassTable); NotInCensus for a class the exe does not have.</summary>
    Friend Function SseClassOf(obj As NiAVObject) As SseClassRow
        Dim r As SseClassRow
        If obj IsNot Nothing AndAlso SseClassTable.TryGetValue(obj.GetType().Name, r) Then Return r
        Return New SseClassRow(SseUpdateLaw.NotInCensus, 0UL, 0UL, False)
    End Function

    ''' <summary>THE ONE TEST "is a fade node" of Skyrim SE: the slot 5 of the class (AsFadeNode, vt +0x28) returns the object only in
    ''' BSFadeNode, BSLeafAnimNode, BSTreeNode (0x1414E7290; the other 58 classes 0x1401B4CA0 = xor eax, eax: F0.1). The same set as the
    ''' "derives from BSFadeNode" test of the skinned-attach dispatcher (0x14021CEA2..EAB, NiRTTI 0x1433D3C88): the three classes that
    ''' derive from BSFadeNode in the census' hierarchy. Readers: SkinningHelper.SseMountsSkin, the refraction's fade node of a loose NIF
    ''' and of an actor (PreviewModel.FadeNodes, D-S3-3).</summary>
    Friend Function SseAsFadeNode(obj As NiAVObject) As Boolean
        Return SseClassOf(obj).AsFadeNode
    End Function

    ''' <summary>What a Skyrim SE bound evaluation reads (one recursion, the leaf as the parameter): <see cref="Frame"/> = False is the
    ''' culling's reading (Positive / Exact / Unknown: a radius above 0 is all the cut needs), True the frame's sphere (the refraction
    ''' fade's centre) with <see cref="MeshLeaf"/> giving the sphere of a geometry the preview draws (Nothing: computed from the NIF).</summary>
    Friend NotInheritable Class SseBoundContext
        Friend ReadOnly Frame As Boolean
        Friend ReadOnly Memo As Dictionary(Of NiAVObject, NodeBound)
        Friend ReadOnly MeshLeaf As Func(Of NiAVObject, EngineWorldBound.Sphere?)
        Friend Sub New(frame As Boolean, memo As Dictionary(Of NiAVObject, NodeBound), meshLeaf As Func(Of NiAVObject, EngineWorldBound.Sphere?))
            Me.Frame = frame
            Me.Memo = If(memo, New Dictionary(Of NiAVObject, NodeBound)(ReferenceEqualityComparer.Instance))
            Me.MeshLeaf = meshLeaf
        End Sub
    End Class

    ''' <summary>THE FRAME'S SPHERE of <paramref name="root"/> (Ola SSE S3 F2.3: the refraction fade's centre, 0x1414E7174..71BD reads the
    ''' fade node's world bound +0xE4..F0 as its own slot 44 leaves it): the slot 44 law of each class (SseClassTable), recursive from the
    ''' leaves; <paramref name="meshLeaf"/> = the sphere of a geometry the preview draws. Nothing when a class the law cannot decide is in
    ''' the way (NiMeshParticleSystem, a class outside the census, a switch index past its children).</summary>
    Friend Function SseFrameSphere(nif As Nifcontent_Class_Manolo, root As NiAVObject, meshLeaf As Func(Of NiAVObject, EngineWorldBound.Sphere?)) As EngineWorldBound.Sphere?
        If nif Is Nothing OrElse root Is Nothing Then Return Nothing
        Dim w = SseFrameWalk(nif, root, meshLeaf)
        If w.Bound.Kind <> BoundKind.Exact Then Return Nothing
        Return w.Bound.Sphere
    End Function

    ''' <summary>THE FRAME'S WALK of <paramref name="root"/> (the one seat of SseFrameSphere and of the gates' view GateSseFrameUnknown): the
    ''' root's parent world scale (WorldScale's law), then SseBoundOf in the frame's context; the context's memo holds every object's bound.</summary>
    Private Function SseFrameWalk(nif As Nifcontent_Class_Manolo, root As NiAVObject, meshLeaf As Func(Of NiAVObject, EngineWorldBound.Sphere?)) As (Bound As NodeBound, Ctx As SseBoundContext)
        Dim ctx As New SseBoundContext(True, Nothing, meshLeaf)
        Dim parent = nif.GetParentNode(root)
        Dim ws = If(parent Is Nothing, 1.0F, WorldScale(nif, ParentChain(nif, parent), DrawnScaleOf(nif, parent), False))
        Return (SseBoundOf(nif, root, ws, ctx), ctx)
    End Function

#If DEBUG Then
    ''' <summary>GATE ONLY (ShadowGate --sse-fade-census, reviewer rev-10): the objects SseFrameSphere's walk of <paramref name="root"/> leaves
    ''' undecided that decide it - an object whose bound is not exact (unknown or only positive) none of whose children is so (the class outside the law, the skinned leaf the preview
    ''' does not draw, the switch past its children...): "Class 'name'" each. Empty when the sphere is decided.</summary>
    Friend Function GateSseFrameUnknown(nif As Nifcontent_Class_Manolo, root As NiAVObject, meshLeaf As Func(Of NiAVObject, EngineWorldBound.Sphere?)) As List(Of String)
        Dim r As New List(Of String)
        If nif Is Nothing OrElse root Is Nothing Then Return r
        Dim w = SseFrameWalk(nif, root, meshLeaf)
        If w.Bound.Kind = BoundKind.Exact Then Return r
        Dim ctx = w.Ctx
        For Each kv In ctx.Memo
            If kv.Value.Kind = BoundKind.Exact Then Continue For
            Dim nodo = TryCast(kv.Key, NiNode)
            Dim hijoDesconocido = nodo IsNot Nothing AndAlso nodo.Children.References.Any(Function(c)
                                                                                              Dim o = TryCast(nif.GetBlock(c), NiAVObject)
                                                                                              Dim b As NodeBound
                                                                                              Return o IsNot Nothing AndAlso ctx.Memo.TryGetValue(o, b) AndAlso b.Kind <> BoundKind.Exact
                                                                                          End Function)
            If Not hijoDesconocido Then r.Add($"{kv.Key.GetType().Name} '{kv.Key.Name?.String}' ({kv.Value.Kind})")
        Next
        Return r
    End Function
#End If

    #If DEBUG Then
    ''' <summary>GATE ONLY (ParityGate sse-bound-table): True evaluates Skyrim SE with S2's table (SseBoundOf), the comparator of the corpus count.</summary>
    Friend GateSseOldTable As Boolean = False
#End If

    ''' <summary>The Skyrim SE bound of <paramref name="obj"/> by its class's slot 44 (SseClassTable), memoized in the context.
    ''' <paramref name="wsParent"/> = its parent's world scale (WorldScale's law, carried down).</summary>
    Friend Function SseBoundOf(nif As Nifcontent_Class_Manolo, obj As NiAVObject, wsParent As Single, ctx As SseBoundContext) As NodeBound
        Dim known As NodeBound
        If ctx.Memo.TryGetValue(obj, known) Then Return known
        ctx.Memo(obj) = UnknownBound()                                      ' a malformed cycle reads as unknown
        Dim row = SseClassOf(obj)
#If DEBUG Then
        ' ParityGate sse-bound-table: the table of S2 (only the exact class NiNode has the union, every other object but a BSTriShape unknown, NiNode
        ' with bit 13 unknown) - the gate's comparator (GateSseOldTable) and its directed mutant.
        If (GateSseOldTable OrElse Fo4GBufferConstants.GateMutantOn("sse-bound-table-old")) AndAlso TryCast(obj, BSTriShape) Is Nothing Then
            If obj.GetType() IsNot GetType(NiNode) OrElse (DirectCast(obj, NiNode).Flags_ui And &H2000UI) <> 0UI Then row = New SseClassRow(SseUpdateLaw.NotInCensus, 0UL, 0UL, False)
        End If
#End If
        Dim node = TryCast(obj, NiNode)
        Dim wsNode = wsParent * DrawnScaleOf(nif, obj)
        Dim r As NodeBound
        Select Case row.Law
            Case SseUpdateLaw.NodeUnion, SseUpdateLaw.FaceGenNode, SseUpdateLaw.FlattenedBoneTree, SseUpdateLaw.TempNodeManager, SseUpdateLaw.MultiBoundRoom
                r = If(node Is Nothing, UnknownBound(), SseNodeUnion(nif, node, wsNode, ctx, (node.Flags_ui And &H2000UI) <> 0UI))
            Case SseUpdateLaw.MasterParticleSystem
                r = If(node Is Nothing, UnknownBound(), SseMasterParticleBound(nif, node, wsNode, ctx))
            Case SseUpdateLaw.OrderedNode
                r = SseOrderedBound(nif, DirectCast(obj, BSOrderedNode), wsNode, ctx)
            Case SseUpdateLaw.SwitchNode
                r = SseSwitchBound(nif, DirectCast(obj, NiSwitchNode), wsNode, ctx)
            Case SseUpdateLaw.DamageStage
                ' 0x140FE0040 tests the bit 0 the range node's SetCurrent wrote at the load (SSE 0x140FDD838..865: NodeHiddenAtLoad), before the
                ' controllers' update - not the rest layer's visibility (VisibleAtRest): hidden, the bound is left as it is (the constructor's).
                Dim hidden = NodeHiddenAtLoad(node)
#If DEBUG Then
                ' ParityGate sse-bound-table's directed mutant: a hidden damage stage updated as a plain node.
                If Fo4GBufferConstants.GateMutantOn("sse-damage-stage-unhidden") Then hidden = False
#End If
                r = If(hidden, ZeroBound(NodeCullCause.HiddenStage), SseNodeUnion(nif, node, wsNode, ctx, (node.Flags_ui And &H2000UI) <> 0UI))
            Case SseUpdateLaw.MultiBoundNode
                r = SseMultiBoundNodeBound(nif, DirectCast(obj, BSMultiBoundNode), wsNode, ctx)
            Case SseUpdateLaw.Geometry, SseUpdateLaw.ParticleMeshes, SseUpdateLaw.ParticleShaderGeometry
                r = SseGeometryLeaf(nif, obj, wsParent, ctx)
            Case SseUpdateLaw.ParticleSystem
                r = SseParticleLeaf(nif, obj, wsParent, ctx)
            Case SseUpdateLaw.NiGeometry
                r = SseNiGeometryLeaf(nif, TryCast(obj, NiGeometry), wsParent, ctx)
            Case SseUpdateLaw.AVObject
                ' Lights: slot 47 `ret`, the constructor's (0, 0, 0, 0) (ctor 0x140EE10B0 from NiPoint3::ZERO, 0x140EE1116..115C; F0.2).
                ' Cameras: 0x140EF1950, the centre = the world translation and the constructor's radius 0.
                Dim c = If(TypeOf obj Is NiCamera, DrawnWorldTranslation(nif, obj), Vector3.Zero)
                r = New NodeBound(BoundKind.Exact, New EngineWorldBound.Sphere(c, 0.0F), NodeCullCause.ChildrenRadius0)
            Case Else
                r = UnknownBound()
        End Select
        ctx.Memo(obj) = r
        Return r
    End Function

    ''' <summary>The world translation the preview draws <paramref name="obj"/> at: NodeRestLayer.DrawnGlobal for a node or a shape (the blocks
    ''' its drawn chain covers); any other NiAVObject (a camera, 0x140EF1950's centre) is its parent's drawn world composed with its own file
    ''' local (Transform_Class.ComposeTransforms, as GetGlobalTransform composes a chain) - DrawnGlobal gives such a block the identity
    ''' (FileGlobal: neither node nor shape), not its world (Ola SSE S3, probador H4: the camera case of ParityGate sse-fade-node).</summary>
    Private Function DrawnWorldTranslation(nif As Nifcontent_Class_Manolo, obj As NiAVObject) As Vector3
        Dim w As Transform_Class
        If TypeOf obj Is NiNode OrElse TypeOf obj Is INiShape Then
            w = DrawnWorldOf(nif, obj)
        Else
            Dim local As New Transform_Class()
            local.Rotation = obj.Rotation : local.Translation = obj.Translation : local.Scale = obj.Scale
            Dim padre = nif.GetParentNode(obj)
            w = If(padre Is Nothing, local, DrawnWorldOf(nif, padre).ComposeTransforms(local))
        End If
        Return New Vector3(w.Translation.X, w.Translation.Y, w.Translation.Z)
    End Function

    ''' <summary>A bound radius that is the bits 0 (the dword compares of 0x140EE2592 / 0x140EE262F: -0.0, negatives and NaN enter).</summary>
    Private Function RadiusBitsZero(b As NodeBound) As Boolean
        Return b.Kind = BoundKind.Exact AndAlso BitConverter.SingleToInt32Bits(b.Sphere.Radius) = 0
    End Function

    ''' <summary>NiNode's 0x140EE24D0 over <paramref name="node"/>'s children in index order, as a state machine over the node's own bound
    ''' (the culling's kinds: a Positive child keeps the node off the bits 0 whatever follows; an Unknown one leaves it unknown unless a
    ''' Positive one follows). <paramref name="bit13"/>: the node's flag bit 13 (for BSOrderedNode the one its LoadBinary rewrote); with it
    ''' the bound is left as it is - the constructor's (0, 0, 0, 0) (F0.2) - and only the children are updated. A BSMultiBoundNode child of
    ''' a fade node writes its radius 1.0 when that child updates (0x140FF3358), in the middle of the loop.</summary>
    Private Function SseNodeUnion(nif As Nifcontent_Class_Manolo, node As NiNode, wsNode As Single, ctx As SseBoundContext, bit13 As Boolean) As NodeBound
        Dim st = ZeroBound(If(bit13, NodeCullCause.Bit13, NodeCullCause.ChildrenRadius0))
        Dim copied = False
        Dim fadeParent = SseAsFadeNode(node)
        If node.Children Is Nothing Then Return st
        Dim hijos As IEnumerable(Of Integer) = node.Children.Indices
#If DEBUG Then
        ' ShadowGate --sse-fade-node directed mutant: the children merged in reverse index order.
        If Fo4GBufferConstants.GateMutantOn("sse-fade-children-reversed") Then hijos = node.Children.Indices.Reverse()
#End If
        For Each k In hijos
            If k < 0 OrElse k >= nif.Blocks.Count Then Continue For             ' a null child (test rsi, rsi: 0x140EE257B / 0x140EE260B)
            Dim child = TryCast(nif.GetBlock(k), NiAVObject)
            If child Is Nothing Then Continue For
            Dim b = SseBoundOf(nif, child, wsNode, ctx)
            Dim mbn = TryCast(child, BSMultiBoundNode)
            If fadeParent AndAlso mbn IsNot Nothing AndAlso SseCullingModeAllPass(mbn) Then st = WithRadiusOne(st, ctx)
            If bit13 Then Continue For
            If b.Kind = BoundKind.Unknown Then
                If st.Kind <> BoundKind.Positive Then st = UnknownBound()
                Continue For
            End If
            If RadiusBitsZero(b) Then Continue For
            If st.Kind = BoundKind.Positive Then Continue For
            If b.Kind = BoundKind.Positive Then st = b : copied = True : Continue For
            If st.Kind = BoundKind.Unknown Then Continue For
            If Not copied Then
                st = New NodeBound(BoundKind.Exact, b.Sphere, NodeCullCause.ChildrenRadius0)
                copied = True
            Else
                st = New NodeBound(BoundKind.Exact, EngineWorldBound.MergeBound(st.Sphere, b.Sphere), NodeCullCause.ChildrenRadius0)
            End If
        Next
#If DEBUG Then
        ' ShadowGate --sse-fade-node directed mutant: NiBillboardNode's slot 47 0x140F02ED0 (off the per-frame path, F0.1) applied - with children
        ' (word [+0x124] != 0) the centre the world translation and the radius |old centre - translation| + the old radius (0x140F02EDA..F51).
        If Fo4GBufferConstants.GateMutantOn("sse-billboard-slot47") AndAlso TypeOf node Is NiBillboardNode AndAlso st.Kind = BoundKind.Exact AndAlso node.Children.Count > 0 Then
            Dim t = DrawnWorldTranslation(nif, node)
            Dim d = st.Sphere.Center - t
            st = New NodeBound(BoundKind.Exact, New EngineWorldBound.Sphere(t, MathF.Sqrt((d.X * d.X + d.Y * d.Y) + d.Z * d.Z) + st.Sphere.Radius), st.Cause)
        End If
#End If
        Return st
    End Function

    ''' <summary>The node's radius written to 1.0 by a BSMultiBoundNode child (0x140FF3358): an exact bound keeps its centre; a bound the
    ''' culling only knows as unknown becomes Positive there (its radius is now 1.0), and stays unknown for the frame's sphere (its centre).</summary>
    Private Function WithRadiusOne(st As NodeBound, ctx As SseBoundContext) As NodeBound
        Select Case st.Kind
            Case BoundKind.Exact : Return New NodeBound(BoundKind.Exact, New EngineWorldBound.Sphere(st.Sphere.Center, 1.0F), st.Cause)
            Case BoundKind.Positive : Return st
            Case Else : Return If(ctx.Frame, st, PositiveBound())
        End Select
    End Function

    ''' <summary>BSMultiBoundNode's Culling Mode (+0x130) is 1 (CULL_ALLPASS): its fade-node parent gets flag bit 11 and radius 1.0
    ''' (0x140FF3345..358).</summary>
    Private Function SseCullingModeAllPass(mbn As BSMultiBoundNode) As Boolean
        Return CInt(mbn.CullingMode) = 1
    End Function

    ''' <summary>The flag 0x800 the culling reads on a Skyrim SE node (OnVisible 0x140EE2CC0, BSCullingProcess 0x140FEDA9A): the file's, except
    ''' a fade node with BSMultiBoundNode children, whose update leaves bit 11 = (the last such child's Culling Mode == 1) (btr / bts /
    ''' cmovne 0x140FF333D..34F, in child order).</summary>
    Private Function SseCullFlag800(nif As Nifcontent_Class_Manolo, n As NiNode) As Boolean
        Dim f = (n.Flags_ui And &H800UI) <> 0UI
        If Not SseAsFadeNode(n) OrElse n.Children Is Nothing Then Return f
        For Each k In n.Children.Indices
            If k < 0 OrElse k >= nif.Blocks.Count Then Continue For
            Dim mbn = TryCast(nif.GetBlock(k), BSMultiBoundNode)
            If mbn IsNot Nothing Then f = SseCullingModeAllPass(mbn)
        Next
        Return f
    End Function

    ''' <summary>BSMasterParticleSystem 0x140FFB660 (slot 44): first 0x140FFBD50 prunes its emitter-object list [+0x128] (count [+0x138]: drops the
    ''' entries only the list holds, refcount 1, or flagged [+0xF4] bit 0) and writes word [+0x160] = min(count, word [+0x162] Max Emitter
    ''' Objects, 20 in the 93 masters of the SSE corpus) (0x140FFBE54..E68); NiNode's update (with the emitters' time, 0x140FFB6D5..6FD) runs when
    ''' that word is above 0 or a particle system of [+0x140] has active particles (0x140FFBE80 -> slot 38 0x140F151D0 = word [data+0x7C];
    ''' 0x140FFB6BF..6D3); otherwise the bound stays the constructor's (0, 0, 0, 0). The list is filled only by 0x140FFB870, from the addon-node
    ''' manager: 0x140FEF9D0 registers a BSValueNode (NiRTTI 0x143327880 = "BSValueNode", 0x1400E80B7) of a placed reference's 3D whose value
    ''' [+0x12C] indexes an addon form ([data handler+0xD28], 0x1401BA9D0) into the master of index [form+0x68] (walk 0x1402E5E10, 13 callers),
    ''' and 0x140FEFDA0 attaches a loaded master NIF to the manager and adds the emitters queued for it (0x140FEFEE0..EF4). The master NIFs hold
    ''' no BSValueNode of their own (0 of 93) and are the models of addon-node forms (91 ADDN MODL of the installed plugins, e.g. Skyrim.esm ADDN
    ''' 0006002E MPSMotesForest01, node index 59; one STAT, MPSSmokeBurningVol): the game shows a master attached by the manager with the
    ''' emitters the placed references register, so count >= 1, the word min(count, 20) > 0 and the update is NiNode's union (the state the
    ''' preview draws: rig aware, game aware). The directed mutant sse-mps-emitters-empty (no emitter: word 0, no active particles, the
    ''' constructor's bound) [sse-bound-table corpus].</summary>
    Private Function SseMasterParticleBound(nif As Nifcontent_Class_Manolo, node As NiNode, wsNode As Single, ctx As SseBoundContext) As NodeBound
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("sse-mps-emitters-empty") Then Return ZeroBound(NodeCullCause.MasterParticlesIdle)
        ' ParityGate sse-fade-node [mps] directed mutant (Ola SSE S3, probador H3 / P9): the union without its bit 13 test.
        If Fo4GBufferConstants.GateMutantOn("sse-mps-bit13-ignored") Then Return SseNodeUnion(nif, node, wsNode, ctx, False)
#End If
        Return SseNodeUnion(nif, node, wsNode, ctx, (node.Flags_ui And &H2000UI) <> 0UI)
    End Function

    ''' <summary>BSOrderedNode 0x141570720 = NiNode's, then 0x1415707F0: with bit 13 and [+0x138] the Alpha Sort Bound (+0x128..+0x134)
    ''' placed - centre R c s + t, radius w s (0x141570812..8FA). Its LoadBinary 0x1415702B0 rewrites bit 13 = Static Bound ([+0x138]) != 0
    ''' and the bound's w != 0 (ucomiss / je: 0, -0 and NaN clear it; 0x14157030B..340), the file's bit 13 never reaches the update. The
    ''' placement is the one Fallout 4's OrderedBound uses (EngineWorldBound.Place over the drawn world).</summary>
    Private Function SseOrderedBound(nif As Nifcontent_Class_Manolo, o As BSOrderedNode, wsNode As Single, ctx As SseBoundContext) As NodeBound
        Dim sb = o.AlphaSortBound
        Dim estatico = o.StaticBound.RawValue <> 0UI AndAlso sb.W <> 0.0F AndAlso Not Single.IsNaN(sb.W)
#If DEBUG Then
        ' ParityGate sse-bound-table / --sse-fade-node directed mutant: the static bound ignored (NiNode's always).
        If Fo4GBufferConstants.GateMutantOn("sse-ordered-no-static") Then estatico = False
#End If
        Dim u = SseNodeUnion(nif, o, wsNode, ctx, estatico)
        If Not estatico Then Return u
        Dim wr As Single = sb.W * wsNode
        If Not ctx.Frame AndAlso wr > 0.0F Then Return PositiveBound()
        Dim placed = EngineWorldBound.Place(DrawnWorldOf(nif, o), New EngineWorldBound.Sphere(New Vector3(sb.X, sb.Y, sb.Z), sb.W))
        Return New NodeBound(BoundKind.Exact, New EngineWorldBound.Sphere(placed.Center, wr), NodeCullCause.StaticBound)
    End Function

    ''' <summary>NiSwitchNode 0x140EEDC40: with Switch Node Flags bit 0 only the active child [+0x12C] is updated and its bound copied
    ''' (0x140EEDCE7..D5A); an index below 0 (signed, js 0x140EEDCEF) or a null child leaves the bound as it is (the constructor's); an
    ''' index past the children reads past the array (no bounds check): nothing is decided. Without the bit, NiNode's (0x140EEDD90).</summary>
    Private Function SseSwitchBound(nif As Nifcontent_Class_Manolo, sw As NiSwitchNode, wsNode As Single, ctx As SseBoundContext) As NodeBound
        Dim soloActivo = (CInt(sw.SwitchNodeFlags) And 1) <> 0
#If DEBUG Then
        ' ParityGate sse-fade-node [switch] directed mutant (Ola SSE S3, probador H3 / P2a): bit 0 ignored, the active child always.
        If Fo4GBufferConstants.GateMutantOn("sse-switch-bit0-ignored") Then soloActivo = True
#End If
        If Not soloActivo Then Return SseNodeUnion(nif, sw, wsNode, ctx, (sw.Flags_ui And &H2000UI) <> 0UI)
        Dim idx = BitConverter.ToInt32(BitConverter.GetBytes(sw.Index), 0)          ' the dword [+0x12C] read signed (test eax, eax / js)
        If idx < 0 Then Return ZeroBound(NodeCullCause.ActiveChild)
        Dim kids = If(sw.Children Is Nothing, New List(Of Integer), sw.Children.Indices.ToList())
        If idx >= kids.Count Then Return UnknownBound()
        Dim k = kids(idx)
        If k < 0 OrElse k >= nif.Blocks.Count Then Return ZeroBound(NodeCullCause.ActiveChild)
        Dim child = TryCast(nif.GetBlock(k), NiAVObject)
        If child Is Nothing Then Return ZeroBound(NodeCullCause.ActiveChild)
        Dim b = SseBoundOf(nif, child, wsNode, ctx)
        If b.Kind <> BoundKind.Exact Then Return b
        Return New NodeBound(BoundKind.Exact, b.Sphere, NodeCullCause.ActiveChild)
    End Function

    ''' <summary>BSMultiBoundNode 0x140FF3080: with its multibound [+0x128] and its data [+0x18] (and the update flag bit 3 clear: the
    ''' frame's) the data's slot 46 with the node's inverse world (built at 0x140FF30C7..325F: rotation transposed, translation
    ''' -(R^T t) / s, scale 1 / s), then NiNode's update (0x140FF32CF), then the data's slot 46 with the node's world (0x140FF32FB..302);
    ''' then its slot 47 0x140FF2F50: with the data, the shape's sphere (slot 43); without it, the union of the children's bounds without
    ''' the bit 13 test (0x140FF2F84..3065: the children are not updated again). The data starts as the file has it (its LoadBinary).</summary>
    Private Function SseMultiBoundNodeBound(nif As Nifcontent_Class_Manolo, n As BSMultiBoundNode, wsNode As Single, ctx As SseBoundContext) As NodeBound
        Dim mb = nif.GetBlock(n.MultiBound)
        Dim data = If(mb Is Nothing, Nothing, nif.GetBlock(mb.Data))
        Dim u = SseNodeUnion(nif, n, wsNode, ctx, (n.Flags_ui And &H2000UI) <> 0UI)
        If data Is Nothing Then
            ' 0x140FF2F84..3065: the union again, without the bit 13 test, over the children's bounds as their update left them.
            Return SseNodeUnion(nif, n, wsNode, ctx, False)
        End If
        Dim w = DrawnWorldOf(nif, n)
        Dim world = SseNiTransformOf(w)
        Dim shape = SseMultiBoundShape.FromFile(data)
        If shape Is Nothing Then Return UnknownBound()
        shape.ApplyWorld(SseInverseNiTransform(world))
        shape.ApplyWorld(world)
        Dim s = shape.Slot43()
        If Not ctx.Frame AndAlso s.Radius > 0.0F Then Return PositiveBound()
        Return New NodeBound(BoundKind.Exact, s, NodeCullCause.MultiBound)
    End Function

    ''' <summary>An NiTransform as the engine holds it (+0x7C rotation row-major, +0xA0 translation, +0xAC scale), in float32.</summary>
    Friend Structure SseNiXform
        Public R() As Single
        Public T As Vector3
        Public S As Single
    End Structure

    ''' <summary>The engine's NiTransform of a world the preview draws an object with (Transform_Class: Rotation M11..M33 row-major,
    ''' Translation, Scale).</summary>
    Private Function SseNiTransformOf(w As Transform_Class) As SseNiXform
        Dim m = w.Rotation
        Return New SseNiXform With {.R = {m.M11, m.M12, m.M13, m.M21, m.M22, m.M23, m.M31, m.M32, m.M33},
                                    .T = New Vector3(w.Translation.X, w.Translation.Y, w.Translation.Z), .S = w.Scale}
    End Function

    ''' <summary>The inverse BSMultiBoundNode's update builds (0x140FF30C7..325F): 1.0 / s ([0x141B5BE28] = 1.0), the rotation transposed,
    ''' translation_i = -(((t.y R1i) + (t.x R0i)) + (t.z R2i)) / s (each sum times 1 / s, then the sign flipped with 0x80000000).</summary>
    Private Function SseInverseNiTransform(x As SseNiXform) As SseNiXform
        Dim inv As Single = 1.0F / x.S
#If DEBUG Then
        ' ParityGate sse-fade-node [multibound] directed mutant (Ola SSE S3, probador H3 / P2b): the inverse keeps s instead of 1 / s.
        If Fo4GBufferConstants.GateMutantOn("sse-multibound-inverse-scale") Then inv = x.S
#End If
        Dim r = x.R
        Dim t0 As Single = -((((x.T.Y * r(3)) + (x.T.X * r(0))) + (x.T.Z * r(6))) * inv)
        Dim t1 As Single = -((((x.T.Y * r(4)) + (x.T.X * r(1))) + (x.T.Z * r(7))) * inv)
        Dim t2 As Single = -((((x.T.Y * r(5)) + (x.T.X * r(2))) + (x.T.Z * r(8))) * inv)
        Return New SseNiXform With {.R = {r(0), r(3), r(6), r(1), r(4), r(7), r(2), r(5), r(8)}, .T = New Vector3(t0, t1, t2), .S = inv}
    End Function

    ''' <summary>A BSMultiBound's data (BSMultiBoundAABB / OBB / Sphere) with its slots 46 (to world) and 43 (its sphere), in float32
    ''' (s3f_multibound.txt; impl\mb_slot46.txt, mb_slot46b.txt). A capsule's slot 43 is `ret` (0x1410027A0): no sphere is written.</summary>
    Private NotInheritable Class SseMultiBoundShape
        Private Kind As Integer           ' 0 AABB, 1 OBB, 2 sphere
        Private C As Vector3              ' AABB / OBB centre +0x1C, sphere +0x18
        Private E As Vector3              ' AABB / OBB extents +0x2C (OBB: its Size), sphere: X = radius +0x24
        Private M() As Single             ' OBB rotation +0x40..+0x60
        Private Aligned As Boolean        ' OBB +0x64

        Friend Shared Function FromFile(data As NiObject) As SseMultiBoundShape
            Dim aabb = TryCast(data, BSMultiBoundAABB)
            If aabb IsNot Nothing Then Return New SseMultiBoundShape With {.Kind = 0, .C = V(aabb.Position), .E = V(aabb.Extent)}
            Dim obb = TryCast(data, BSMultiBoundOBB)
            If obb IsNot Nothing Then
                Dim r = obb.Rotation
                Dim x = New SseMultiBoundShape With {.Kind = 1, .C = V(obb.Center), .E = V(obb.Size),
                                                     .M = {r.M11, r.M12, r.M13, r.M21, r.M22, r.M23, r.M31, r.M32, r.M33}}
                x.Aligned = AxisAligned(x.M)                                   ' LoadBinary 0x140FCF654..65E
                Return x
            End If
            Dim sph = TryCast(data, BSMultiBoundSphere)
            If sph IsNot Nothing Then Return New SseMultiBoundShape With {.Kind = 2, .C = V(sph.Center), .E = New Vector3(sph.Radius, 0, 0)}
            Return Nothing
        End Function

        Private Shared Function V(p As Numerics.Vector3) As Vector3
            Return New Vector3(p.X, p.Y, p.Z)
        End Function

        ''' <summary>0x140FD0AF0 (also AABB's test 0x140FCF338..3E0): each column sum of a rotation, ((m0j + m1j) + m2j), within 0.001
        ''' ([0x141B5BDC4]) of -1.0 ([0x1417E2820]) or of 1.0 ([0x141B5BE28]); comiss with a NaN takes the passing branch.</summary>
        Friend Shared Function AxisAligned(m() As Single) As Boolean
            For j = 0 To 2
                Dim col As Single = (m(3 + j) + m(j)) + m(6 + j)
                Dim a As Single = Math.Abs(col - BitConverter.Int32BitsToSingle(&HBF800000))
                If a > BitConverter.Int32BitsToSingle(&H3A83126F) Then
                    Dim b As Single = Math.Abs(col - BitConverter.Int32BitsToSingle(&H3F800000))
                    If b > BitConverter.Int32BitsToSingle(&H3A83126F) Then Return False
                End If
            Next
            Return True
        End Function

        ''' <summary>The centre every slot 46 writes through slot 45: (((c.y R1) + (c.x R0)) + (c.z R2)) s + t.x, and so on per row.</summary>
        Private Shared Function PlaceCentre(c As Vector3, x As SseNiXform) As Vector3
            Dim r = x.R
            Return New Vector3((((c.Y * r(1)) + (c.X * r(0))) + (c.Z * r(2))) * x.S + x.T.X,
                               (((c.Y * r(4)) + (c.X * r(3))) + (c.Z * r(5))) * x.S + x.T.Y,
                               (((c.Y * r(7)) + (c.X * r(6))) + (c.Z * r(8))) * x.S + x.T.Z)
        End Function

        ''' <summary>|R e| per row: (((R0 e.x) + (R1 e.y)) + (R2 e.z)) and its absolute value (0x140FCF3E9..46B, 0x140FD0A1A..AAC).</summary>
        Private Shared Function AbsRotated(e As Vector3, r() As Single) As Vector3
            Return New Vector3(Math.Abs(((r(0) * e.X) + (r(1) * e.Y)) + (r(2) * e.Z)),
                               Math.Abs(((r(3) * e.X) + (r(4) * e.Y)) + (r(5) * e.Z)),
                               Math.Abs(((r(6) * e.X) + (r(7) * e.Y)) + (r(8) * e.Z)))
        End Function

        ''' <summary>Slot 46: AABB 0x140FCF200, OBB 0x140FD0740, sphere 0x140FE5930.</summary>
        Friend Sub ApplyWorld(x As SseNiXform)
            C = PlaceCentre(C, x)
            Select Case Kind
                Case 0
                    E = New Vector3(x.S * E.X, x.S * E.Y, x.S * E.Z)
                    If AxisAligned(x.R) Then E = AbsRotated(E, x.R)
                Case 1
                    E = New Vector3(x.S * E.X, x.S * E.Y, x.S * E.Z)
                    Dim r = x.R, n(8) As Single
                    For i = 0 To 2
                        For j = 0 To 2
                            n(3 * i + j) = ((M(j) * r(3 * i)) + (M(3 + j) * r(3 * i + 1))) + (M(6 + j) * r(3 * i + 2))
                        Next
                    Next
                    M = n
                    Dim al = AxisAligned(M)
                    If Aligned AndAlso al Then E = AbsRotated(E, x.R)
                    Aligned = al
                Case 2
                    E = New Vector3(E.X * x.S, 0, 0)
            End Select
        End Sub

        ''' <summary>Slot 43: AABB / OBB 0x140FCF150 = (centre, sqrt(((e.y e.y) + (e.x e.x)) + (e.z e.z))); sphere 0x140FE58B0 = (centre, r).</summary>
        Friend Function Slot43() As EngineWorldBound.Sphere
            If Kind = 2 Then Return New EngineWorldBound.Sphere(C, E.X)
            Return New EngineWorldBound.Sphere(C, MathF.Sqrt(((E.Y * E.Y) + (E.X * E.X)) + (E.Z * E.Z)))
        End Function
    End Class

    ''' <summary>A BSGeometry-family leaf (slot 44 0x140EFC6E0 -&gt; slot 47 0x140EFC810): the culling's GeometryBound (C-NAN), or in the
    ''' frame the sphere of the drawn mesh (MeshLeaf, RenderableMesh) and else the NIF's sphere placed by its drawn world (skinned without
    ''' a mesh: nothing is decided).</summary>
    Private Function SseGeometryLeaf(nif As Nifcontent_Class_Manolo, obj As NiAVObject, wsParent As Single, ctx As SseBoundContext) As NodeBound
        Dim tri = TryCast(obj, BSTriShape)
        If Not ctx.Frame Then
            Return If(tri Is Nothing, UnknownBound(), GeometryBound(nif, tri, wsParent, True))
        End If
        If ctx.MeshLeaf IsNot Nothing Then
            Dim m = ctx.MeshLeaf(obj)
            If m.HasValue Then Return New NodeBound(BoundKind.Exact, m.Value)
        End If
        If tri Is Nothing OrElse (tri.SkinInstanceRef IsNot Nothing AndAlso Not tri.SkinInstanceRef.IsEmpty()) Then Return UnknownBound()
        Return ExactGeometrySphere(nif, obj, tri.Bounds.Center, tri.Bounds.Radius, wsParent, nanToZero:=True)
    End Function

    ''' <summary>A NIF sphere placed by <paramref name="obj"/>'s drawn world: centre placed (0x140EFCF20), radius x the world scale; the sphere
    ''' as LoadBinary keeps it (LoadedSphere, with <paramref name="nanToZero"/>: BSGeometry::LoadBinary's rule).</summary>
    Private Function ExactGeometrySphere(nif As Nifcontent_Class_Manolo, obj As NiAVObject, c As Numerics.Vector3, radius As Single, wsParent As Single, nanToZero As Boolean) As NodeBound
        Dim s = LoadedSphere(c, radius, nanToZero)
#If DEBUG Then
        ' ParityGate sse-fade-node [nan] (probador S3 r2 V1b): this seat without the rule, the file's sphere as it is.
        If Fo4GBufferConstants.GateMutantOn("sse-nan-sphere-exact-raw") Then s = (New Vector3(c.X, c.Y, c.Z), radius, False)
#End If
        Dim r As Single = s.Radius * (wsParent * DrawnScaleOf(nif, obj))
        Dim placed = EngineWorldBound.Place(DrawnWorldOf(nif, obj), New EngineWorldBound.Sphere(s.Center, 0.0F))
        Return New NodeBound(BoundKind.Exact, New EngineWorldBound.Sphere(placed.Center, r))
    End Function

    ''' <summary>NiParticleSystem / BSStripParticleSystem (0x140F99A30 -&gt; the geometry's): the file's Bounding Sphere (P6: no simulation),
    ''' a skin from the bones (Positive / nothing decided in the frame). One route: the app makes no mesh of an NiParticles
    ''' (NifContent_Class IsSupportedShape: every NiParticles subclass returns False), so a drawn mesh never stands for it - and does not
    ''' here (reviewer r2's note 1; ParityGate sse-fade-node [particles] holds the file's sphere with a drawn sphere offered, mutant
    ''' sse-particle-mesh-first). The particle laws are Ola SSE S5's (s5\s5_re.md; the user's decision «En S5» of 15-nov-2026 names
    ''' NiMeshParticleSystem, S5 F5.1): when the app draws particles this leaf is revisited there, with its law.</summary>
    Private Function SseParticleLeaf(nif As Nifcontent_Class_Manolo, obj As NiAVObject, wsParent As Single, ctx As SseBoundContext) As NodeBound
        Dim ps = TryCast(obj, NiParticleSystem)
        If ps Is Nothing Then Return UnknownBound()
#If DEBUG Then
        ' ParityGate sse-fade-node [particles] directed mutant: a drawn sphere taken before the file's (the consultation reviewer r2 removed).
        If Fo4GBufferConstants.GateMutantOn("sse-particle-mesh-first") AndAlso ctx.Frame AndAlso ctx.MeshLeaf IsNot Nothing Then
            Dim m = ctx.MeshLeaf(obj)
            If m.HasValue Then Return New NodeBound(BoundKind.Exact, m.Value)
        End If
#End If
        ' nif.xml's NiGeometry fields of NiParticleSystem (BS >= 100: Bounding Sphere, Skin), protected in NiflySharp without an accessor:
        ' read by the one reflection seat of the library (NiTriShapeGeometry.ResolveField, which throws when a NiflySharp bump renames them).
        Dim skin = TryCast(ParticleSkinField.GetValue(ps), INiRef)
        If skin IsNot Nothing AndAlso Not skin.IsEmpty() Then Return If(ctx.Frame, UnknownBound(), PositiveBound())
        Dim b = DirectCast(ParticleBoundField.GetValue(ps), NiflySharp.Structs.NiBound)
        Dim g = ExactGeometrySphere(nif, obj, b.Center, b.Radius, wsParent, nanToZero:=True)
        If Not ctx.Frame AndAlso g.Sphere.Radius > 0.0F Then Return PositiveBound()
        Return g
    End Function

    Private ReadOnly ParticleBoundField As Reflection.FieldInfo = NiTriShapeGeometry.ResolveField(GetType(NiGeometry), "_boundingSphere")
    Private ReadOnly ParticleSkinField As Reflection.FieldInfo = NiTriShapeGeometry.ResolveField(GetType(NiGeometry), "_skin")

    ''' <summary>The NiGeometry family (0x140F0B010 -&gt; 0x140F0C600): in the frame the sphere of the drawn mesh first (MeshLeaf, as
    ''' SseGeometryLeaf - reviewer rev-10: a skin's bound is its bones', which EngineWorldBound gives the drawn form); else a skin [+0x128]
    ''' from the bones (Positive / nothing decided in the frame), its data block's Bounding Sphere [data+0x18] placed by the world
    ''' (0x140F0C7B4..7C6). No data block: nothing decided.</summary>
    Private Function SseNiGeometryLeaf(nif As Nifcontent_Class_Manolo, g As NiGeometry, wsParent As Single, ctx As SseBoundContext) As NodeBound
        If g Is Nothing Then Return UnknownBound()
        Dim mallaPrimero = True
#If DEBUG Then
        ' ParityGate sse-fade-node [nigeometry-drawn] (reviewer rev-10): the skin tested before the drawn mesh, as before.
        If Fo4GBufferConstants.GateMutantOn("sse-nigeometry-skin-first") Then mallaPrimero = False
#End If
        If mallaPrimero AndAlso ctx.Frame AndAlso ctx.MeshLeaf IsNot Nothing Then
            Dim m = ctx.MeshLeaf(g)
            If m.HasValue Then Return New NodeBound(BoundKind.Exact, m.Value)
        End If
        If g.HasSkinInstance Then Return If(ctx.Frame, UnknownBound(), PositiveBound())
        Dim data = nif.GetBlock(g.DataRef)
        If data Is Nothing Then Return UnknownBound()
        Dim b = data.Bounds
        Dim r = ExactGeometrySphere(nif, g, b.Center, b.Radius, wsParent, nanToZero:=False)
        If Not ctx.Frame AndAlso r.Sphere.Radius > 0.0F Then Return PositiveBound()
        Return r
    End Function

    ''' <summary>Rev-13: the node bounds of one frame, one map per NIF, shared by every shape of that NIF (one walk per NIF and frame, not
    ''' one per shape). PreviewModel.FrameSceneBounds holds it; a new frame serial clears it.</summary>
    Friend NotInheritable Class SceneBoundMemo
        Private _serial As Integer = Integer.MinValue
        Private ReadOnly _porNif As New Dictionary(Of NifFile, Dictionary(Of NiAVObject, NodeBound))(ReferenceEqualityComparer.Instance)

        Friend Function ForFrame(serial As Integer, nif As NifFile) As Dictionary(Of NiAVObject, NodeBound)
            If serial <> _serial Then
                _porNif.Clear()
                _serial = serial
            End If
            Dim m As Dictionary(Of NiAVObject, NodeBound) = Nothing
            If Not _porNif.TryGetValue(nif, m) Then
                m = New Dictionary(Of NiAVObject, NodeBound)(ReferenceEqualityComparer.Instance)
                _porNif(nif) = m
            End If
            Return m
        End Function
    End Class

End Module

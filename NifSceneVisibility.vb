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
''' <para><b>Fallout 4, la 3D del actor (S5 F7d, D-S5-16; out\s5f7c\re6\re_t6.md 3-4).</b> C-NAN y pto 14 son la ley de BSCullingProcess
''' 0x1417E1C60 con el OnVisible de cada clase (NiNode 0x1416BF8C0; el de BSFadeNode es 0x14217CFD0, que recorre su lista: re_t6 3.3), que
''' no recorre la 3D de un actor: en el cuadro principal la raíz 3D de cada actor entra al grupo A (0x142F97C40) como nodo sin sala del
''' grafo de portales (bucle 0x1421F257E..26AD) y, raíz de lista (bit 14), su lista 0x1417E35F0 pone cada geometría no oculta (bit 0 propio
''' o heredado, 0x14217F3AB..3E3) con su esfera de mundo en el lote, probada SÓLO con los planos de la cámara (0x1417DF010: d = (((Y py +
''' X px) + Z pz) - pw) + R &gt;= 0 en los 6, cmpleps 0x1417DF319: NaN no pasa; byte1 = bit 11, 0x1417DEC23..C3C) y registrada sin otra
''' prueba (0x1417E28F0..29D2): ningún nodo intermedio ni geometría se recorta por radio; el radio de la raíz del actor sí cuenta (ucomiss
''' 0x1417E171A..173E; PreviewModel.Fo4ActorBoundOf). La pieza de un actor es de esa 3D (NPC Manager y sus editores por NpcRenderHost; la capa
''' F4EE, clon colgado de la misma raíz): Fo4CullPath.ActorList con RootLoad.AsLoaded (Fo4ActorListCull). La pieza suelta (Wardrobe Manager,
''' Nif Explorer, los selectores, Item Sorter, SafeScrap; decisión D-S5-19 del usuario) va por la ley de 0x1417E1C60, Fo4CullPath.CullingProcess,
''' con la raíz de su ARCHIVO en lo alto (RootLoad.AsFile, profundidad 1; GameAttachLaw.Fo4CullPathOf): sus cortes de radio 0 se dibujan con
''' el aviso (D-S5-19 Q5 y el recorte de la pieza suelta). La misma ley con RootLoad.LoaderFlag10 es la de la referencia colocada, que la app no
''' carga, y sus gates.</para>
''' <para><b>Pto 3a, NiVisController en reposo.</b> El valor bool en reposo (ControllerRestLaw.BoolAtRest) escribe el bit 0 del
''' objeto = !valor (FO4 0x141744FD0, SSE 0x140F8A340): pisa el bit oculto del archivo. Oculto por él: motivo del aviso
''' (BoundCullReason); mostrado por él: el nodo no cuenta como ancestro oculto.</para>
''' <para><b>Ítem por ítem, el par de cada juego (Ola SSE S5 F5.1, s5\s5_re.md 5.1 y 5.3).</b> (1) La esfera de una forma con skin:
''' Skyrim SE 0x140EFC870 -&gt; 0x140F09CB0 la arma de los huesos (radio dword 0 sólo si la unión de los huesos da 0), Fallout 4 0x1416D7D50;
''' el recorte la lee como radio &gt; 0 (Positive, resultado4 pto 14) y su centro es el de EngineWorldBound (la forma dibujada). (2) La
''' prueba de planos con bound NaN: Fallout 4 0x1416E6A40; Skyrim SE, C-NAN (decisión del 6-oct, arriba). (3) Una forma con su propio bit
''' oculto que su NiVisController muestra: el paso del NiVisController propio de Evaluate, igual en los dos juegos (S3 F0.5 B); sigue siendo
''' helper (IsHelperShape). (4) El nodo nuevo que envuelve una raíz Wrapped y los controladores de una raíz convertida son de la conversión
''' de raíz de Fallout 4 (rev-16: la raíz vieja lleva la ley de su clase debajo del nodo nuevo, BoundOf; el nodo nuevo no está en la cadena
''' del archivo), sólo en una carga con la bandera 0x10 (RootLoad.LoaderFlag10; S5 F7c: ninguna forma que dibuja la app, RootLoadOf - la de una pieza
''' de actor queda como se cargó y cuelga anidada bajo la raíz del actor, RootLoad.AsLoaded, D-S5-10; la de una pieza suelta es la de su
''' archivo, RootLoad.AsFile, D-S5-19); Skyrim SE no convierte la raíz: una raíz
''' NiNode usa el nodo de fade por defecto (s3_re 2.4). (5) NiGeometry heredada:
''' Skyrim SE 0x140F0B010 -&gt; 0x140F0C600, Fallout 4 la de S5 F2.3 (NiGeometryLeaf, la sede de los dos). (6) NiLODNode: la clase no está en
''' el RTTI de ninguno de los dos exes. (7) Las clases con su propia actualización (BSDamageStage, BSMasterParticleSystem, BSFaceGenNiNode):
''' Fallout 4 su ranura 48, Skyrim SE su ranura 44 en SseClassTable. (8) NiBillboardNode: Skyrim SE la ranura 44 de NiNode (OnVisible
''' 0x140F041D0 gira; su ranura 47 0x140F02ED0 no está en el camino del cuadro), Fallout 4 la ranura 48 de NiNode (S5 F2.3). (9) El nodo de
''' lista de geometrías anidado es de Fallout 4; Skyrim SE no tiene ese nodo (BSFadeNode / BSLeafAnimNode / BSTreeNode unen con la ley de
''' NiNode 0x140EE24D0). (10) BSMultiBound con datos: Fallout 4 vfunc +0x170, Skyrim SE SseMultiBoundNodeBound. (11) NiMeshParticleSystem:
''' sin simulación (P6) la esfera del ctor del nodo de mallas, (0, 0, 0, 0) - Skyrim SE ranura 47 0x140F9E970 sobre [[+0x158]+0xA8]
''' (0x140FA30F0, el NiMeshPSysData del archivo; ctor 0x140EE10B0), Fallout 4 ranura 51 0x14177F900 (NodeCullCause.MeshParticlesIdle).
''' S5 F2.3 (out\s5f2\re\bounds_restantes.md): las
''' clases de Fallout 4 que BoundOf dejaba sin clasificar tienen su ley (luces, NiCamera, BSDamageStage, BSMasterParticleSystem, el
''' BSMultiBoundNode con datos y el bit 11 que deja en su padre, el nodo de lista anidado, NiGeometry heredada, BSStripParticleSystem y
''' NiMeshParticleSystem); quedan sin decidir, con su evidencia en BoundOf: NiParticles sola (NiflySharp no lee lo que lee el exe, 0
''' bloques), la lectura del recorte de las clases de partículas (la simulación escribe su esfera en el juego) y la rama [+0x15C] &gt; 0
''' de las luces (ningún escritor en el estado que arma la preview; regla 13, br\lights_rule13.txt). Ninguno de los dos exes construye
''' NiLODNode, NiBone, NiPortal, NiRoom, NiRoomGroup, NiSortAdjustNode, CsNiNode, NiTextureEffect, NiLines ni NiScreenElements (sin vtable
''' ni RTTI: br\fo4_br_vts_legacy.txt, br\sse_br_vts.txt).</para>
''' <para><b>La pieza puesta de Fallout 4 (S5 F2.2, decisión del usuario 19-nov-2026 (3); RE_FO4_SKINNED_ATTACH_2026-10-19 re.md 1.1).</b>
''' Con alguna geometría con skin en su árbol, el attach del biped mueve cada geometría con skin hija directa de la raíz al padre del
''' attach o a un NiNode nuevo colgado de él (0x14035EEA3; el nodo nuevo, con dos o más, 0x14035EC52..ECCA, NiNode 0x1416BE500: flags
''' del ctor 0xE, 0x1416C9311..9325, y su bound la unión de esas geometrías con skin) y suelta la raíz del NIF (0x14035A719): para esa
''' forma ningún nodo de su NIF es ancestro (GameAttachLaw.KeptBySkinnedAttach; Evaluate con nifAncestors = False). Lo que está del
''' padre del attach para arriba es el árbol del actor, que la preview toma como raíz identidad dibujada (re.md H6). Sin geometría con
''' skin el NIF se cuelga entero (0x14035A4CF..A4F1 -&gt; 0x14035D4F0). S5 F2 P1 (propuesta_raiz.md L1 / L5 / L6, los dos juegos,
''' GameAttachLaw.BipedAttachFateOf / ChainOriginOf): la raíz del NIF puesto entero tiene local identidad (L1) y su bit 0 de carga no
''' oculta (L5); el attach con skin de Skyrim SE (S6b..S6d) deja Kept / Outside como el de Fallout 4; una raíz que no es nodo no se pone (L6).</para>
''' <para><b>Skyrim SE (Ola SSE S3, D-S3-4).</b> Una sola tabla clase -&gt; ley del slot 44 (UpdateDownwardPass, la actualización de cada
''' cuadro) para las 61 clases del censo por RTTI (SseClassTable) y una sola recursión (SseBoundOf) con la hoja como parámetro: el
''' recorte la lee con su hoja positiva / cero / desconocida, el centro del fade de refracción con la esfera del cuadro (SseFrameSphere).
''' El bit 13 de un nodo de ley NiNode deja la esfera del constructor, (0, 0, 0, 0) (0x140EE10B0 desde NiPoint3::ZERO, F0.2).</para></summary>
Public Module NifSceneVisibility

    ''' <summary>El estado de una forma. El default (Nothing) = visible: sin ancestro oculto y sin descarte del culling.</summary>
    Public Structure LoadState
        ''' <summary>C-ANC: algún nodo de su cadena queda oculto tras la carga (su bit de archivo o de nodo de rango; no uno cuyo
        ''' NiVisController escribe en reposo, pto 3a), o el cargador la oculta por ser un marcador del editor, ella o un nodo de arriba (EditorMarkerLaw). Se muestra con la casilla "Render hidden
        ''' shapes".</summary>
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
        ''' <summary>S5 F2 P1: the frame notices of OutsideAttachReason / OutsideAttachShown (GameAttachLaw.AttachNotice: Outside, or a model the
        ''' biped does not put on, NotMounted, by its cause). Read only when OutsideAttachReason is not Nothing.</summary>
        Friend ReadOnly OutsideAttachReasonId As PreviewModel.FrameNoticeId
        Friend ReadOnly OutsideAttachShownId As PreviewModel.FrameNoticeId
        ''' <summary>S5 F2 P1 (user decision 19-nov-2026, P1 point 1): the checkbox "Render hidden shapes" shows it in a composite view too
        ''' (GameAttachLaw.AttachNotice.ByCheckbox: an Outside shape, both games).</summary>
        Friend ReadOnly OutsideAttachByCheckbox As Boolean
        ''' <summary>S5 F7d (D-S5-16, the user's words "Fallout 4 draws it"): the Info notice of a shape Fallout 4 DRAWS where a reference's
        ''' culling would cut it - a world bound of radius 0 in the actor's list (Fo4ActorListCull, Fo4LayerStateOf); Nothing otherwise, and
        ''' always Nothing with a BoundCullReason (a cut shape has no such notice).</summary>
        Friend ReadOnly DrawnInfo As String
        ''' <summary>The frame notice of DrawnInfo (PreviewModel.FrameNoticeKind.DrawnAsTheGame; S5 F7f, D-S5-19: a loose piece's radius-0
        ''' cut drawn, DrawnForEditing). Read only when DrawnInfo is not Nothing.</summary>
        Friend ReadOnly DrawnInfoId As PreviewModel.FrameNoticeId
        ''' <summary>The notice of what the app shows because it has nothing else of the file to show: an editor's marker (EditorMarkerLaw.MarkerState.ShownAlone, MarkerShownNotice), or a loose
        ''' piece its own behavior graph leaves empty (SseOwnGraphLaw.ShownAsFile); Nothing otherwise.</summary>
        Friend ReadOnly MarkerShown As String
        Friend ReadOnly MarkerShownId As PreviewModel.FrameNoticeId
        ''' <summary>A visibility at rest (a NiVisController's or the own graph's hkVis slot) is all that cuts it: the checkbox "Render hidden shapes" shows it (S8, user
        ''' decision of 7-dec-2026).</summary>
        Friend ReadOnly VisCullAlone As Boolean
        ''' <summary>The notice of a shape under a node whose hkVis slot Fallout 4 gives no value to (SseOwnGraphLaw.Fo4UnwrittenSlot): shown or hidden as the file says;
        ''' Nothing otherwise.</summary>
        Friend ReadOnly UnwrittenSlot As String
        ''' <summary>The game does not draw it: its culling (BoundCullReason) or the biped's attach (OutsideAttachReason). The one test the
        ''' draw gate, the occluder gate and the cull registration read.</summary>
        Public ReadOnly Property GameSkips As Boolean
            Get
                Return BoundCullReason IsNot Nothing OrElse OutsideAttachReason IsNot Nothing
            End Get
        End Property
        ''' <summary>A composite view draws this shape the game skips because the checkbox "Render hidden shapes" (<paramref name="showHelpers"/>) shows every cause that
        ''' cuts it: an Outside shape (S5 F2 P1, user decision 19-nov-2026, P1 point 1) and a visibility at rest (<see cref="VisCullAlone"/>) - not when another law of its
        ''' culling cuts it too (drawn only by a piece view, C2 L5). The draw gate and the frame's notice read it.</summary>
        Friend Function ShownByCheckbox(showHelpers As Boolean) As Boolean
            Return showHelpers AndAlso GameSkips AndAlso (BoundCullReason Is Nothing OrElse VisCullAlone) AndAlso (OutsideAttachReason Is Nothing OrElse OutsideAttachByCheckbox)
        End Function
        ''' <summary>Ola 7b: <paramref name="s"/> with the attach notice <paramref name="attach"/> (S5 F2 P1: GameAttachLaw.AttachNotice).</summary>
        Friend Sub New(s As LoadState, attach As GameAttachLaw.AttachNotice)
            Me.HiddenByAncestor = s.HiddenByAncestor
            Me.BoundCullReason = s.BoundCullReason
            Me.BoundCullShown = s.BoundCullShown
            Me.NodeCause = s.NodeCause
            Me.BoundCullReasonId = s.BoundCullReasonId
            Me.BoundCullShownId = s.BoundCullShownId
            Me.OutsideAttachReason = attach.Reason
            Me.OutsideAttachShown = attach.Shown
            Me.OutsideAttachReasonId = attach.ReasonId
            Me.OutsideAttachShownId = attach.ShownId
            Me.OutsideAttachByCheckbox = attach.ByCheckbox
            Me.DrawnInfo = s.DrawnInfo
            Me.DrawnInfoId = s.DrawnInfoId
            Me.MarkerShown = s.MarkerShown
            Me.MarkerShownId = s.MarkerShownId
            Me.VisCullAlone = s.VisCullAlone
            Me.UnwrittenSlot = s.UnwrittenSlot
        End Sub
        ''' <summary><paramref name="s"/> with what the visibility at rest adds (VisCullAlone, UnwrittenSlot).</summary>
        Friend Sub New(s As LoadState, visCullAlone As Boolean, unwrittenSlot As String)
            Me.New(s, New GameAttachLaw.AttachNotice(s.OutsideAttachReason, s.OutsideAttachShown, s.OutsideAttachReasonId, s.OutsideAttachShownId, s.OutsideAttachByCheckbox))
            Me.VisCullAlone = visCullAlone
            Me.UnwrittenSlot = unwrittenSlot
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
        ''' <summary>S5 F7d: a state with the drawn shape's Info notice (DrawnInfo; Nothing when <paramref name="boundCullReason"/> is not).</summary>
        Friend Sub New(hiddenByAncestor As Boolean, boundCullReason As String, boundCullShown As String, nodeCause As NodeCullCause,
                       boundCullReasonId As PreviewModel.FrameNoticeId, boundCullShownId As PreviewModel.FrameNoticeId,
                       drawnInfo As String, drawnInfoId As PreviewModel.FrameNoticeId, Optional marker As (Text As String, Id As PreviewModel.FrameNoticeId) = Nothing)
            Me.New(hiddenByAncestor, boundCullReason, boundCullShown, nodeCause, boundCullReasonId, boundCullShownId)
            Me.MarkerShown = marker.Text
            Me.MarkerShownId = marker.Id
            If boundCullReason Is Nothing Then
                Me.DrawnInfo = drawnInfo
                Me.DrawnInfoId = drawnInfoId
            End If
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
        ''' <summary>NiSwitchNode with Switch Node Flags bit 0: its active child's bound, or radius 0 with an index below 0 or a null child (FO4 0x1416CC370 /
        ''' 0x1416CBF20, 0x1416CC3CE; SSE 0x140EEDC40, the constructor's).</summary>
        ActiveChild
        ''' <summary>BSDamageStage hidden at the load (SSE 0x140FE0040, FO4 0x1417D4160): the constructor's bound, radius 0.</summary>
        HiddenStage
        ''' <summary>BSMultiBoundNode: its multibound shape's sphere of radius 0 (SSE 0x140FF2F50 -&gt; slot 43; FO4 slot 51 0x1417E9A70 -&gt;
        ''' the data's slot 46).</summary>
        MultiBound
        ''' <summary>BSMasterParticleSystem without an emitter object and without active particles: its update does not run (SSE
        ''' 0x140FFB6BF..6D3, FO4 0x141806F07..6F4F) and its bound stays the constructor's (the directed mutants sse-mps-emitters-empty,
        ''' og-fo4-mps-idle).</summary>
        MasterParticlesIdle
        ''' <summary>NiMeshParticleSystem without a simulation: it copies its meshes node's sphere, the constructor's (0, 0, 0, 0) - Fallout 4
        ''' slot 51 0x14177F900 (out\s5f2\re\bounds_restantes.md 2.2); Skyrim SE slot 47 0x140F9E970 over [[+0x158]+0xA8] (0x140F9E97E..9B8;
        ''' the meshes node of the file's NiMeshPSysData, LinkObject 0x140FA30F0; constructor 0x140EE10B0; S5 F5.1, s5\s5_re.md 5 item 2).</summary>
        MeshParticlesIdle
        ''' <summary>S5 F7f (P-7d-4): a nested BSFadeNode-family node a NiNode::OnVisible walk reaches without its bit 15: 0x14217CFD0 goes to
        ''' PRUEBA over its own geometry list, which no writer builds below the update's depth 1 (count +0x178 = 0, 0x14217D275..27D -&gt; ACUM;
        ''' impl\out\s5f7f\re_p7d4\re_p7d4.md 1): nothing of its subtree is drawn.</summary>
        NestedFadeEmpty
        ''' <summary>D-S5-25 (user decision of 25-nov-2026): a Fallout 4 object of the BSCullingProcess walk whose world sphere has a NaN - its
        ''' own, or a union a NaN entered (BoundKind.NaN) -: Process 0x1417E1C60 goes to the plane test 0x1416E6840, which never passes a NaN
        ''' (!(d &gt; -r), 0x1416E68CD) while the frustum mask +0x9C holds a plane - always at the top of the walk (0x3F, the constructor
        ''' 0x1417E1B20; impl\out\s5f7f\re_p7d4\re_p7d4.md 2.1).</summary>
        PlaneNaN
        ''' <summary>D-S5-25: a Fallout 4 object under an inactive child of a NiSwitchNode of the BSCullingProcess walk: NiSwitchNode::OnVisible
        ''' 0x1416CC3F0 (vt 0x142685710 slot 57) hands only its child [+0x144] to 0x1416C90E0; D-S5-26: Skyrim SE's culling walk the same,
        ''' 0x140EEE100 (vt 0x141A480C8 slot 52) only its child [+0x12C] to 0x140EE0F30 (SwitchActiveChild).</summary>
        SwitchInactive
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

    ''' <summary>S5 F7c (D-S5-10; a loose piece's AsFile by D-S5-19): how the model loader 0x1417B39B0 leaves a Fallout 4 NIF's root - the load flag 0x10
    ''' (byte [args+8]) of the load that brought the NIF in (out\s5f7\re\re_huecos.md 1, impl\scripts\s5f7c\c1_omod*.txt).</summary>
    Friend Enum RootLoad
        ''' <summary>Without 0x10: the root stays as loaded - its class, its file flags and scale (0x1417B3B90..BD6 skipped) - and hangs
        ''' nested under the actor's root (depth 2 or more in 0x14217DFC0: a fade node root runs NiNode's slot 48, 0x14217E025).</summary>
        AsLoaded = 0
        ''' <summary>With 0x10: converted to a new BSFadeNode or wrapped (RootKindOf; 0x1417B3B9B..BD6, 0x14217C970, 0x14217CC2D), the
        ''' depth-1 fade node of its update that builds its geometry list.</summary>
        LoaderFlag10 = 1
        ''' <summary>S5 F7f (user decision D-S5-19 of 23-nov-2026): a loose piece - the root of its file, as loaded (its class, file flags and scale), at the
        ''' top of the walk (depth 1 of 0x14217DFC0: a geometry-list root builds its own list, 0x14217ED30; a NiNode root its union), with no
        ''' assumption of who loaded it (GameAttachLaw.RootLoadOf).</summary>
        AsFile = 2
    End Enum

    ''' <summary>S5 F7d (D-S5-16; out\s5f7c\re6\re_t6.md 3): which culling of Fallout 4 walks a shape (the header's paragraph).</summary>
    Friend Enum Fo4CullPath
        ''' <summary>The actor's 3D in the main frame: group A 0x142F97C40 (nodes without a room, 0x1421F257E..26AD), the root's geometry list
        ''' 0x1417E35F0, the plane test 0x1417DF010 - an actor's piece (Fo4ActorListCull; GameAttachLaw.Fo4CullPathOf).</summary>
        ActorList = 0
        ''' <summary>BSCullingProcess::Process 0x1417E1C60 with each class's OnVisible: C-NAN (BoundCull) and pto 14 (NodeCull) - a
        ''' reference's culling, and since D-S5-19 the loose piece's (RootLoad.AsFile, its file's root on top; its radius-0 cuts drawn with
        ''' the notice: GameAttachLaw.Fo4CullPathOf); the placed reference itself (RootLoad.LoaderFlag10) only by an explicit entry (the gates
        ''' of those laws).</summary>
        CullingProcess = 1
    End Enum

    ''' <summary>Rev-16 / S5 F7c: the chain's top is a Fallout 4 root the loader converts - loaded with 0x10 (<paramref name="rootLoad"/>) and
    ''' RootKindOf = Converted. The one predicate of the converted root (AncestorLaws, RootAbs, OrderedGroupNodeOf, Fo4CullFlag800).</summary>
    Private Function ConvertedRoot(chain As List(Of NiNode), isSse As Boolean, rootLoad As RootLoad) As Boolean
#If DEBUG Then
        If GateLoadLawsOnly Then Return False
#End If
        Return Not isSse AndAlso rootLoad = RootLoad.LoaderFlag10 AndAlso chain.Count > 0 AndAlso RootKindOf(chain(chain.Count - 1)) = RootKind.Converted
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
    ''' <summary>S8 (user decision of 7-dec-2026): a node whose hkVis slot the engine leaves without a value (SseOwnGraphLaw.Fo4UnwrittenSlot).</summary>
    Friend Function NoticeFo4UnwrittenSlot(node As String) As String
        Return $"Fallout 4 does not define whether this piece is shown (its behavior graph never writes hkVis:{node}): shown as the file says"
    End Function
    ''' <summary>S8 (user decision of 7-dec-2026): a piece whose animation hides the node it hangs from, drawn by the checkbox (RenderableMesh.HiddenByAnimation).</summary>
    Friend Function NoticeHiddenByAnimation(isSse As Boolean) As String
        Return $"{GameName(isSse)}: hidden by its animation"
    End Function
    ''' <summary>Item 2b r19b-02: a geometry class Fallout 4's culling never registers (Fo4GeometryClass.NotRegistered).</summary>
    Friend Function NoticeFo4NotRegistered(className As String) As (Drawn As String, Undrawn As String)
        Return ($"Fallout 4: {className}, a NiGeometry class its culling never registers",
                $"{className}, a NiGeometry class Fallout 4's culling never registers: Fallout 4 does not draw it")
    End Function
    ''' <summary>Ola SSE S6 3.5b (P-V-1, user decision of 4-dec-2026): a geometry Skyrim SE's model loader takes out of its node
    ''' (SseLoaderLaw.LoadedForm.RemovedFromItsNode: a NiTriStrips that is not a NiPSysMeshEmitter's mesh, SetAt(i, null) 0x14101BB89..B94) -
    ''' the pair of Fo4UnregisteredClass*: a class the game does not draw, named in the text.</summary>
    Friend Function NoticeSseLoaderRemoved(className As String) As (Drawn As String, Undrawn As String)
        Return ($"Skyrim SE: {className}, which its model loader takes out of its node",
                $"{className}: Skyrim SE's model loader takes it out of its node - Skyrim SE does not draw it")
    End Function
    ''' <summary>S6 P-I3-1: the Shader Type of <paramref name="shape"/>'s BSLightingShaderProperty when the factory of <paramref name="isSse"/>'s game
    ''' builds no material for it (the one owner of "the types a game builds", FO4UnifiedMaterial_Class.ElJuegoConstruyeElTipo: Skyrim SE
    ''' SseLightingConstants.FactoryClass, Fallout 4 Fo4EngineMaterial.InlineFeature); Nothing for any other shape. The block's own field: both
    ''' games' LoadBinary hands it to the factory before anything else of the block (SSE 0x1415188A7, FO4 0x142178C2E) - a Fallout 4 material file is
    ''' applied later; the game crashes there (P-I3-1 = P-V-2, coordinator 5-dec-2026: RenderableMesh.GeometryCrashReason). Corpus: 0 such blocks in either game (C:\RE-Tooling\docs\s6\diseno2\out\s6v2_corpus_tipos.txt, s6v2r2_fo4_st7.txt).</summary>
    Friend Function ShaderTypeWithoutMaterial(nif As Nifcontent_Class_Manolo, shape As INiShape, isSse As Boolean) As UInteger?
        If shape?.ShaderPropertyRef Is Nothing OrElse shape.ShaderPropertyRef.IsEmpty() Then Return Nothing
        Dim lsp = TryCast(nif.GetShader(shape), BSLightingShaderProperty)
        If lsp Is Nothing Then Return Nothing
        Dim t = CUInt(lsp.ShaderType_SK_FO4)
        If FO4UnifiedMaterial_Class.ElJuegoConstruyeElTipo(t, isSse) Then Return Nothing
        Return t
    End Function

    ''' <summary>Item 2b r19b-13: a geometry class whose registration by Fallout 4's culling is not traced (Fo4GeometryClass.Untraced).</summary>
    Friend Function NoticeFo4Untraced(className As String) As (Drawn As String, Undrawn As String)
        Return ($"Fallout 4: {className}, a geometry class whose registration by the culling is not traced",
                $"{className}: a geometry class whose registration by Fallout 4's culling is not traced - not drawn")
    End Function
    ''' <summary>S5 F7d (D-S5-16): a Fallout 4 geometry of the actor's list whose world sphere has a NaN (Fallout 4's LoadBinary keeps the
    ''' file's, 0x1416D4EA0): the plane test (cmpleps 0x1417DF319) never passes it, unless its bit 11.</summary>
    Friend Function NoticeFo4NaN() As (Drawn As String, Undrawn As String)
        Return ("Fallout 4: bounding sphere with NaN",
                "Bounding sphere with NaN: Fallout 4 does not draw it")
    End Function
    ''' <summary>S5 F7d (D-S5-16, the user's words "Fallout 4 draws it"): a Fallout 4 geometry of the actor's list with a world sphere of
    ''' radius 0 - its model's (<paramref name="scale"/> False) or its chain's scales' - is drawn: the plane test reads only its centre.</summary>
    Friend Function NoticeFo4Radius0Drawn(scale As Boolean) As String
        Return If(scale, "Fallout 4: world bound of radius 0 from the scales of its node chain - Fallout 4 draws it (its centre is tested against the view only)",
                  "Fallout 4: bounding sphere of radius 0 - Fallout 4 draws it (its centre is tested against the view only)")
    End Function
    ''' <summary>S5 F7d (D-S5-16): an F4EE overlay layer whose skin bound is not finite keeps its constructor's world sphere (0, 0, 0, 0)
    ''' (NoticeLayerSkinBound): in the actor's list it is drawn when that centre is in the view.</summary>
    Friend Function NoticeFo4LayerSkinBoundDrawn() As String
        Return "Fallout 4: overlay layer whose skin bound is not finite; it keeps its constructor's bound of radius 0 - Fallout 4 draws it (its centre is tested against the view only)"
    End Function
    ''' <summary>S5 F7d (D-S5-16): a geometry under an inactive child of a NiSwitchNode: the actor's list does not hold it (the visitor walks
    ''' only the active child [+0x144], 0x14217F531..58C).</summary>
    Friend Function NoticeFo4NotInActorList() As (Drawn As String, Undrawn As String)
        Return ("Fallout 4: under an inactive child of a switch node, outside the actor's geometry list",
                "Under an inactive child of a switch node, outside the actor's geometry list: Fallout 4 does not draw it")
    End Function
    ''' <summary>S5 F7f (P-7d-4, D-S5-19): the same membership law on a loose piece whose fade node root walks its own list (0x14217CFD0's
    ''' PRUEBA over the list the visitor 0x14217F2C0 built, 0x14217F531..58C).</summary>
    Friend Function NoticeFo4NotInRootList() As (Drawn As String, Undrawn As String)
        Return ("Fallout 4: under an inactive child of a switch node, outside its root's geometry list",
                "Under an inactive child of a switch node, outside its root's geometry list: Fallout 4 does not draw it")
    End Function
    ''' <summary>S5 F7f (P-7d-4): NodeCullCause.NestedFadeEmpty.</summary>
    Friend Function NoticeFo4NestedFadeEmpty() As (Drawn As String, Undrawn As String)
        Return ("Fallout 4: under a nested fade node whose own geometry list is empty",
                "Under a nested fade node whose own geometry list is empty: Fallout 4 does not draw it")
    End Function
    ''' <summary>D-S5-25 (user decision of 25-nov-2026, "the game does not draw it: an invalid sphere in the file"): NodeCullCause.PlaneNaN.
    ''' <paramref name="own"/>: the shape's own sphere has the NaN; else a node of its chain, whose union a NaN of another object of the file
    ''' entered. <paramref name="viewDependent"/>: a node above the first NaN of the walk passed the plane test with a sphere without NaN,
    ''' which takes out of the mask each plane the sphere lies wholly inside (+0x9C &amp;= ~bit when d &gt;= r, 0x1416E68D2..68DF); with no plane
    ''' left Process passes the object untested (0x1417E1E13..E1A): the game draws it when that node lies wholly inside the view.</summary>
    Friend Function NoticeFo4PlaneNaN(own As Boolean, viewDependent As Boolean) As (Drawn As String, Undrawn As String)
        Dim que = If(own, "bounding sphere with NaN in the file", "under a node whose world bound has a NaN from a bounding sphere in the file")
        Dim salvo = If(viewDependent, ", unless a node above it lies wholly inside the view", "")
        Return ($"Fallout 4: {que} - its culling's view test never passes it{salvo}",
                $"{Char.ToUpperInvariant(que(0))}{que.Substring(1)}: Fallout 4 does not draw it{salvo}")
    End Function
    ''' <summary>D-S5-25 (user decision of 25-nov-2026: as the engine, only the active child is drawn; an Info notice with how many children
    ''' are inactive) and D-S5-26 (26-nov-2026: Skyrim SE the same): NodeCullCause.SwitchInactive in the game <paramref name="isSse"/> names -
    ''' <paramref name="inactive"/> of the switch node's <paramref name="total"/> children are not walked (SwitchActiveChild: all of them when
    ''' the index is below 0 or names a null child).</summary>
    Friend Function NoticeSwitchInactive(isSse As Boolean, inactive As Integer, total As Integer) As (Drawn As String, Undrawn As String)
        Dim n = $"{inactive} of its {total} children inactive"
        Return ($"{GameName(isSse)}: under an inactive child of a switch node, which draws only its active child ({n})",
                $"Under an inactive child of a switch node ({n}; it draws only its active child): {GameName(isSse)} does not draw it")
    End Function
    ''' <summary>S5 F7d: a geometry under a BSDamageStage hidden at the load (DamageStageHidden) in the actor's list - its inherited bit 0
    ''' (0x14217F3AB..3E3) leaves it out of the batch; cut also with the checkbox "Render hidden shapes" on (D-S3-4, the user's decision of
    ''' 19-nov-2026 for Fallout 4).</summary>
    Friend Function NoticeFo4HiddenStage() As (Drawn As String, Undrawn As String)
        Return ("Fallout 4: under a damage stage hidden at the load",
                "Under a damage stage hidden at the load: Fallout 4 does not draw it")
    End Function
    ''' <summary>S5 F7d (D-S5-16): the actor's root - the list's FadeNodeBound (0x14217EE50) - has radius 0 or NaN (ucomiss
    ''' 0x1417E171A..172C) without bit 11: no shape of the actor is drawn (PreviewModel.Fo4ActorBoundOf).</summary>
    Friend Function NoticeFo4ActorBound0() As (Drawn As String, Undrawn As String)
        Return ("Fallout 4: the actor's bound has radius 0 (no geometry of its list with a radius above 0)",
                "The actor's bound has radius 0 (no geometry of its list with a radius above 0): Fallout 4 does not draw it")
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
        ''' 57, 0x1417E1D98 / 0x1417E1E45) never registers them in an accumulator - no pass, never drawn; the actor's list (S5 F7d,
        ''' Fo4CullPath.ActorList) never holds them either: its visitor 0x14217F2C0 takes only a BSGeometry (vt+0x40, 0x14217F315).</summary>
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
        Return WithGameAttach(Evaluate(shape.NifContent, shape.NifShape, Nothing, GameAttachLaw.ChainOriginOf(shape), GameAttachLaw.RootLoadOf(shape),
                                       GameAttachLaw.Fo4CullPathOf(shape), radiusCutsDrawn:=GameAttachLaw.RadiusCutsDrawnOf(shape),
                                       sseDynamicLoad:=GameAttachLaw.SseDynamicLoadOf(shape)), OutsideAttachOf(shape))
    End Function

    ''' <summary>Ola 7b: the biped's skinned attach leaves <paramref name="shape"/> out of the actor (GameAttachLaw.OutsideSkinnedAttach,
    ''' which the host's declared path decides, IRenderableShape.GameAttach) - the law's one caller. It reads only what a load fixes (the
    ''' NIF's tree and skin instances, the declared path): a mesh evaluates it once, when it is built (RenderableMesh), and each frame reads
    ''' that value (p7b-01).</summary>
    Friend Function OutsideAttachOf(shape As IRenderableShape) As GameAttachLaw.AttachNotice
        Return GameAttachLaw.AttachNoticeOf(shape)
    End Function

    ''' <summary>Ola 7b: <paramref name="state"/> plus the biped's attach (<paramref name="attach"/>, OutsideAttachOf; S5 F2 P1: Outside or
    ''' NotMounted, GameAttachLaw.AttachNotice). The NIF-only Evaluate overloads do not know the path and leave it out. LoadState is a
    ''' structure: nothing is allocated.</summary>
    Friend Function WithGameAttach(state As LoadState, attach As GameAttachLaw.AttachNotice) As LoadState
        If Not attach.Applies Then Return state
        Return New LoadState(state, attach)
    End Function

    ''' <summary>The NIF-only evaluation: no declared path, so a loose piece (user decision D-S5-19 of 23-nov-2026): the file's chain (NifChainOrigin.File),
    ''' no attach, its file's root (GameAttachLaw.RootLoadOf(GameAttachKind.Unknown) = AsFile) and BSCullingProcess with its radius-0 cuts
    ''' drawn with their notice - each from its one seat (rev-L4-4: GameAttachLaw.Fo4CullPathOf / RadiusCutsDrawnOf of a loose piece).</summary>
    Public Function Evaluate(nif As Nifcontent_Class_Manolo, shape As INiShape) As LoadState
        ' S6 audit r1 au-05: the load byte given, not defaulted - the world's load of a loose NIF, byte [args+9] = 0 (TESBoundObject slot 71 0x140276430, 0x140276853; veredicto_V.md «cierre» 1)
        Return Evaluate(nif, shape, Nothing, GameAttachLaw.NifChainOrigin.File, GameAttachLaw.RootLoadOf(GameAttachKind.Unknown),
                        GameAttachLaw.Fo4CullPathOf(actorPiece:=False), sseDynamicLoad:=False, radiusCutsDrawn:=GameAttachLaw.RadiusCutsDrawnOf(actorPiece:=False))
    End Function

    ''' <summary>Evaluate with <paramref name="bounds"/> = the node bounds of this NIF in this frame (SceneBoundMemo.ForFrame, rev-13), or
    ''' Nothing for a map of this call only. <paramref name="cullingEngineIsSse"/> = the engine whose culling walks the scene (the
    ''' frame's: RenderableMesh.SceneVisibility, r19b-13); Nothing = the NIF's own game (TracedEngine), for a caller without a frame.
    ''' Only the geometry-class law reads it: the other laws stay the NIF's game's, as before. <paramref name="origin"/> (S5 F2 P1,
    ''' GameAttachLaw.ChainOriginOf; obligatory): where the shape's chain starts - Remounted, the game hangs the shape outside its NIF (the
    ''' biped's skinned attach keeps it and releases the root), so no node of the NIF is in its chain and only its own laws (pto 3a of its
    ''' own controller, C-NAN, its class) are evaluated; MountedRoot / MountedFadeRoot, the worn whole NIF's root with the identity local
    ''' (L1) whose load bit 0 does not hide (L5); File, the file's chain. <paramref name="bounds"/> holds the node bounds of that origin and
    ''' <paramref name="rootLoad"/> (S5 F7c, obligatory): how the loader left the NIF's root (RootLoadOf). <paramref name="fo4Cull"/> (S5 F7d,
    ''' obligatory): the culling that walks it when Fallout 4's does (Fo4CullPath: the actor's list for an actor's piece, D-S5-16;
    ''' BSCullingProcess for a loose piece, D-S5-19; GameAttachLaw.Fo4CullPathOf). <paramref name="radiusCutsDrawn"/> (S5 F7f, D-S5-19 Q5
    ''' and the loose piece's culling; GameAttachLaw.RadiusCutsDrawnOf): the cuts of C-NAN and pto 14 are evaluated for the notice only -
    ''' the shape is drawn, with the piece view's text as its DrawnInfo; the other cuts (a NiVisController, a hidden ancestor, the geometry
    ''' class) stay. <paramref name="sseDynamicLoad"/> (Ola SSE S6 3.5b, adenda V10; GameAttachLaw.SseDynamicLoadOf): the byte [args+9] Skyrim
    ''' SE's model loader loads the NIF with, the load of every geometry of it (EngineLoadedGeometry); the NIF-only overloads load it as a loose
    ''' NIF, the world's 0. <paramref name="bounds"/> holds the node bounds of that load too (SceneBoundMemo.ForFrame).</summary>
    Friend Function Evaluate(nif As Nifcontent_Class_Manolo, shape As INiShape, bounds As Dictionary(Of NiAVObject, NodeBound),
                             origin As GameAttachLaw.NifChainOrigin, rootLoad As RootLoad, fo4Cull As Fo4CullPath, sseDynamicLoad As Boolean?,
                             Optional cullingEngineIsSse As Boolean? = Nothing, Optional radiusCutsDrawn As Boolean = False) As LoadState
        If nif Is Nothing OrElse shape Is Nothing Then Return Nothing
        Using NifStaticState.Ambito(nif)                                                             ' pre-S7 paso 9: one Link for the shape's walks (rv-37)
            Return EvaluateEnElAmbito(nif, shape, bounds, origin, rootLoad, fo4Cull, sseDynamicLoad, cullingEngineIsSse, radiusCutsDrawn)
        End Using
    End Function

    ''' <summary><see cref="Evaluate"/>'s body, inside the scope of the shape's walks (NifStaticState.Ambito).</summary>
    Private Function EvaluateEnElAmbito(nif As Nifcontent_Class_Manolo, shape As INiShape, bounds As Dictionary(Of NiAVObject, NodeBound),
                                        origin As GameAttachLaw.NifChainOrigin, rootLoad As RootLoad, fo4Cull As Fo4CullPath, sseDynamicLoad As Boolean?,
                                        cullingEngineIsSse As Boolean?, radiusCutsDrawn As Boolean, Optional withoutRestVisibility As Boolean = False) As LoadState
        Dim radiosPedidos = radiusCutsDrawn
        Dim chain = If(origin <> GameAttachLaw.NifChainOrigin.Remounted, ParentChain(nif, shape), New List(Of NiNode))
        Dim nodeOrigin = GameAttachLaw.NodeChainOrigin(origin)
#If DEBUG Then
        Dim engine = If(GateLoadLawsOnly, CType(Nothing, Boolean?), TracedEngine(nif))
#Else
        Dim engine As Boolean? = TracedEngine(nif)
#End If
        ' Ola SSE S6 3.5b (P-V-1, user decision of 4-dec-2026, "como el juego"): Skyrim SE's model loader takes a NiTriStrips that is not a
        ' NiPSysMeshEmitter's mesh out of its node (SetAt(i, null), 0x14101BB89..B94; SseLoaderLaw.LoadedForm.RemovedFromItsNode) - the loader of
        ' the NIF's game (P-r2-2): it is not in the scene, before any law of the walk. The class in the notice.
        If engine.HasValue AndAlso engine.Value AndAlso SseLoaderLaw.RemovedByLoader(TryCast(shape, NiObject), nif) Then
            Dim fuera = WithIds(NoticeSseLoaderRemoved(shape.GetType().Name), PreviewModel.FrameNoticeId.SseLoaderRemovedShown,
                                PreviewModel.FrameNoticeId.SseLoaderRemovedNotDrawn)
            Return New LoadState(False, fuera.Undrawn, fuera.Drawn, NodeCullCause.None, fuera.UndrawnId, fuera.DrawnId, Nothing, Nothing)
        End If
        ' C-ANC, with pto 3a: a node whose NiVisController writes at rest takes that value instead of its load bit.
        Dim anc = AncestorLaws(nif, chain, engine, nodeOrigin, rootLoad)
        ' the editor's markers (the shape itself or a node above it, EditorMarkerLaw): hidden bits the loader sets, so they count as the file's
        Dim marcador = EditorMarkerLaw.StateOf(nif, shape, chain, engine), hidden = anc.Hidden OrElse marcador = EditorMarkerLaw.MarkerState.Hidden
        Dim ancestorVis = If(withoutRestVisibility, Nothing, anc.Vis)
        ' pre-S7 T2 §3.7 (N17): the shape's own NiVisController through the one rule's seat (MotorOculta: it wins over the file's bit and the
        ' binding's); the file's bit and the binding are IsHelperShape's, read by the draw gate (HelperShapeGate)
        ' (Por = Controlador: the rule's controller half alone, ControladorDeLaRegla - it reads no material, so no binding is made for it)
        Dim porControlador = If(engine.HasValue AndAlso Not withoutRestVisibility, ControladorDeLaRegla(nif, shape, SseOwnGraphLaw.GraphReading.AsTheLaw), CType(Nothing, Boolean?))
        Dim own = If(porControlador.HasValue AndAlso Not porControlador.Value, CType(False, Boolean?), CType(Nothing, Boolean?))
        Dim cull As (Drawn As String, Undrawn As String, DrawnId As PreviewModel.FrameNoticeId, UndrawnId As PreviewModel.FrameNoticeId)
        Dim causa = NodeCullCause.None
        Dim info As (Text As String, Id As PreviewModel.FrameNoticeId) = (Nothing, Nothing)
        ' Item 2b r19b-13: the engine whose culling walks the scene (the frame's; without a frame, the NIF's game).
#If DEBUG Then
        Dim culler = If(GateLoadLawsOnly, CType(Nothing, Boolean?), If(cullingEngineIsSse, engine))
#Else
        Dim culler = If(cullingEngineIsSse, engine)
#End If
        If own.HasValue AndAlso Not own.Value Then
            cull = WithIds(NoticeVisController(engine.Value), PreviewModel.FrameNoticeId.VisControllerShown, PreviewModel.FrameNoticeId.VisControllerNotDrawn)
        ElseIf culler.HasValue AndAlso Not culler.Value AndAlso fo4Cull = Fo4CullPath.ActorList Then
            ' S5 F7d (D-S5-16): Fallout 4's culling of the actor's 3D - its list (Fo4ActorListCull); C-NAN and pto 14 are not on this path.
            Dim l = Fo4ActorListCull(nif, shape, chain, bounds, origin, rootLoad, ancestorVis, engine, rootList:=False, sseDynamicLoad:=sseDynamicLoad)
            cull = l.Cull : causa = l.Cause : info = (l.Info, l.InfoId)
        ElseIf culler.HasValue AndAlso Not culler.Value AndAlso fo4Cull = Fo4CullPath.CullingProcess AndAlso Fo4FileRootWalksList(chain, rootLoad) Then
            ' S5 F7f (P-7d-4, D-S5-19): BSCullingProcess over a loose piece whose root, as its file, is a BSFadeNode-family node without its
            ' bit 15 - Process 0x1417E1C60 on the root (its radius dword 0 without bit 11 leaves: the root's pto 14, NodeCull over the root
            ' alone; re_p7d4 2), then 0x14217CFD0's PRUEBA over the root's own list: the list's membership, the inherited bit 0, a NaN of the
            ' sphere (the plane test d &gt; -r, 0x14217D31D..349, never passes a NaN) and its bit 11 (the entry's bit 1, always registered); no
            ' node below the root is tested by its radius and no geometry by C-NAN (its OnVisible is called directly, 0x14217D35E..36D).
            Dim nr = Fo4ListRootCut(nif, chain, engine, bounds, nodeOrigin, rootLoad, TryCast(shape, NiAVObject), sseDynamicLoad)
            Dim rc = nr.Cull
            If rc.Undrawn IsNot Nothing AndAlso Not radiusCutsDrawn Then
                cull = rc : causa = nr.Cause
            Else
                If rc.Undrawn IsNot Nothing Then info = (rc.Drawn, rc.DrawnId)
                Dim l = Fo4ActorListCull(nif, shape, chain, bounds, origin, rootLoad, ancestorVis, engine, rootList:=True, sseDynamicLoad:=sseDynamicLoad)
                cull = l.Cull : causa = l.Cause
                If info.Text Is Nothing Then info = (l.Info, l.InfoId)
            End If
        Else
            ' D-S3-4 (user decision 19-nov-2026, both games): a shape under a damage stage hidden at the load stays cut also where a loose
            ' piece's radius cuts are drawn (D-S5-19 Q5) - the stage's ctor bound of radius 0 cuts it, or its parent's union of it.
            If radiusCutsDrawn AndAlso engine.HasValue AndAlso chain.Any(Function(a) a.GetType() Is GetType(BSDamageStage) AndAlso DamageStageHidden(a, engine.Value)) Then
                radiusCutsDrawn = False
            End If
            cull = BoundCull(nif, shape, chain, origin, rootLoad, sseDynamicLoad)
            If radiusCutsDrawn AndAlso cull.Undrawn IsNot Nothing Then
                info = (cull.Drawn, cull.DrawnId)
                cull = Nothing
            End If
            If cull.Undrawn Is Nothing Then cull = ancestorVis
            If cull.Undrawn Is Nothing Then
                ' S5 F7f (P-7d-4) / D-S5-25: on Fallout 4's BSCullingProcess the walk applies each node's OnVisible (a nested fade node's
                ' empty list, NodeCullCause.NestedFadeEmpty; a switch node's inactive children, SwitchInactive) and the plane test's NaN
                ' (PlaneNaN, the shape's own sphere too). A loose piece walks past its bound cuts - radius 0 and NaN, drawn with their notice
                ' (radiusCutsDrawn) - to the cuts of an OnVisible, which stay; a damage stage hidden at the load (D-S3-4) stays too.
                Dim nc = NodeCull(nif, chain, engine, bounds, nodeOrigin, rootLoad,
                                  fo4Process:=culler.HasValue AndAlso Not culler.Value AndAlso fo4Cull = Fo4CullPath.CullingProcess,
                                  shape:=TryCast(shape, NiAVObject), walkShape:=True, pastBoundCuts:=radiusCutsDrawn,
                                  sseWalk:=culler.HasValue AndAlso culler.Value, sseDynamicLoad:=sseDynamicLoad)
                cull = nc.Cull
                causa = nc.Cause
                If nc.Past.Undrawn IsNot Nothing AndAlso info.Text Is Nothing Then info = (nc.Past.Drawn, nc.Past.DrawnId)
            End If
        End If
        ' Item 2b r19b-02 / r19b-13: when Fallout 4's culling walks the scene (the frame's engine; without a frame, the NIF's game) it
        ' reaches the object and calls its OnVisible (slot 57), which for the NiGeometry family is `ret` (Fo4GeometryClass.NotRegistered):
        ' the last cut of the walk, after the node and bound laws above - the actor's list (S5 F7d) does not hold that family either
        ' (its visitor takes only a BSGeometry, vt+0x40). A class this law does not trace (Untraced; none the app loads,
        ' Nifcontent_Class_Manolo.SupportedShape): HUECO, declared in the notice, and not registered - no G-buffer pass is built for it.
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
        Dim estado As New LoadState(hidden, cull.Undrawn, cull.Drawn, causa, cull.UndrawnId, cull.DrawnId, info.Text, info.Id,
                             If(marcador = EditorMarkerLaw.MarkerState.ShownAlone, EditorMarkerLaw.MarkerShownNotice(nif, shape, chain, engine.Value),
                                If(engine.GetValueOrDefault(False) AndAlso SseOwnGraphLaw.ShownAsFile(nif), SseOwnGraphLaw.ShownAsFileNotice, Nothing)))
        If withoutRestVisibility Then Return estado
        ' S8: whether the visibility at rest is all that cuts it (the other laws, asked without it), and a slot the engine gives no value to
        Dim sola = cull.Undrawn IsNot Nothing AndAlso cull.UndrawnId = PreviewModel.FrameNoticeId.VisControllerNotDrawn AndAlso
                   EvaluateEnElAmbito(nif, shape, bounds, origin, rootLoad, fo4Cull, sseDynamicLoad, cullingEngineIsSse, radiosPedidos, withoutRestVisibility:=True).BoundCullReason Is Nothing
        Dim sinValor = If(engine.GetValueOrDefault(True), Nothing, SseOwnGraphLaw.Fo4UnwrittenSlot(nif, chain.Cast(Of NiAVObject)().Prepend(TryCast(shape, NiAVObject))))
        If Not sola AndAlso sinValor Is Nothing Then Return estado
        Return New LoadState(estado, sola, If(sinValor Is Nothing, Nothing, NoticeFo4UnwrittenSlot(sinValor.Name?.String)))
    End Function

    ' ================================================================= S5 F7d (D-S5-16): Fallout 4's culling of the actor's 3D

    ''' <summary>THE CULLING OF A FALLOUT 4 SHAPE IN THE ACTOR'S 3D (S5 F7d, D-S5-16; out\s5f7c\re6\re_t6.md 2-4; Fo4CullPath.ActorList). The
    ''' actor's root, a list root (bit 14), enters group A and its list 0x1417E35F0 (built by the visitor 0x14217F2C0 through nested nodes
    ''' and fade nodes) puts each entry whose bit 0 - its own or a hidden ancestor's, 0x14217F3AB..3E3 - is clear into the batch with its
    ''' world sphere; the batch test 0x1417DF010 passes a sphere when d = (((Y py + X px) + Z pz) - pw) + R &gt;= 0 for the six planes of the
    ''' view's camera (cmpleps 0x1417DF319: a NaN never passes) or its bit 11 (byte1, 0x1417DEC23..C3C), and the registration
    ''' (0x1417E28F0..29D2) tests nothing else. So, after the shape's own NiVisController (Evaluate) and the hidden ancestors (C-ANC, the
    ''' LoadState's HiddenByAncestor):
    ''' <list type="bullet">
    ''' <item>membership: a geometry under an inactive child of a NiSwitchNode is not in the list (Fo4InActorList; NoticeFo4NotInActorList);</item>
    ''' <item>a NiVisController of a node of its chain hiding at rest (pto 3a: it writes the node's bit 0, inherited by the entry);</item>
    ''' <item>a BSDamageStage of its chain hidden at the load: the inherited bit 0, cut as D-S3-4 decides for Fallout 4 (NoticeFo4HiddenStage);</item>
    ''' <item>its world sphere without skin and without bit 11: a NaN in the centre or the radius is cut (NoticeFo4NaN, Fallout 4's
    ''' LoadBinary keeps the file's NaN, 0x1416D4EA0); a radius of 0 (+0 or -0, the model's or its chain's scales') is drawn with the
    ''' Info notice "Fallout 4 draws it" (NoticeFo4Radius0Drawn) - the plane test reads only its centre. With a skin the sphere is the
    ''' bones' (0x1416D7D50), nothing to decide here.</item>
    ''' </list>
    ''' No node of the chain cuts by its radius (pto 14 is BSCullingProcess's). The actor root's own radius is the frame's
    ''' (PreviewModel.Fo4ActorBoundOf). The plane test against the view is the frame's (S5 F7f, P-7d-2: Fo4ActorInView, 0x1417DF010 over the
    ''' camera's planes 0x1416CFAC0, read by PreviewModel.InFrameView): the notice says so.</summary>
    Private Function Fo4ActorListCull(nif As Nifcontent_Class_Manolo, shape As INiShape, chain As List(Of NiNode), bounds As Dictionary(Of NiAVObject, NodeBound),
                                      origin As GameAttachLaw.NifChainOrigin, rootLoad As RootLoad,
                                      ancestorVis As (Drawn As String, Undrawn As String, DrawnId As PreviewModel.FrameNoticeId, UndrawnId As PreviewModel.FrameNoticeId),
                                      engine As Boolean?, rootList As Boolean, sseDynamicLoad As Boolean?) As (Cull As (Drawn As String, Undrawn As String, DrawnId As PreviewModel.FrameNoticeId, UndrawnId As PreviewModel.FrameNoticeId),
                                                              Cause As NodeCullCause, Info As String, InfoId As PreviewModel.FrameNoticeId)
        Dim nada As (Drawn As String, Undrawn As String, DrawnId As PreviewModel.FrameNoticeId, UndrawnId As PreviewModel.FrameNoticeId) = Nothing
        Dim enLista = Fo4InActorList(nif, TryCast(shape, NiAVObject), chain, origin, rootLoad)
#If DEBUG Then
        ' ParityGate fo4-actor-list-law [al-switch] directed mutant: the inactive children of a switch node in the list.
        If Fo4GBufferConstants.GateMutantOn("al-switch-all") Then enLista = True
#End If
        If Not enLista Then
            ' S5 F7f (P-7d-4): the same visitor builds a loose fade node root's own list (rootList)
            If rootList Then
                Return (WithIds(NoticeFo4NotInRootList(), PreviewModel.FrameNoticeId.Fo4NotInRootListShown, PreviewModel.FrameNoticeId.Fo4NotInRootListNotDrawn),
                        NodeCullCause.None, Nothing, Nothing)
            End If
            Return (WithIds(NoticeFo4NotInActorList(), PreviewModel.FrameNoticeId.Fo4NotInActorListShown, PreviewModel.FrameNoticeId.Fo4NotInActorListNotDrawn),
                    NodeCullCause.None, Nothing, Nothing)
        End If
        If ancestorVis.Undrawn IsNot Nothing Then Return (ancestorVis, NodeCullCause.None, Nothing, Nothing)
#If DEBUG Then
        If GateIgnoreBoundCull Then Return (nada, NodeCullCause.None, Nothing, Nothing)
#End If
        Dim nodeOrigin = GameAttachLaw.NodeChainOrigin(origin)
        Dim mountedRoot = If(IsMountedOrigin(nodeOrigin), GameAttachLaw.ModelRoot(nif), Nothing)
        Dim rootConverted = engine.HasValue AndAlso ConvertedRoot(chain, engine.Value, rootLoad)
        For Each a In chain
            If a.GetType() IsNot GetType(BSDamageStage) OrElse a Is mountedRoot OrElse (rootConverted AndAlso a Is chain(chain.Count - 1)) Then Continue For
            If DamageStageHidden(a, False) Then
                Return (WithIds(NoticeFo4HiddenStage(), PreviewModel.FrameNoticeId.Fo4HiddenStageShown, PreviewModel.FrameNoticeId.Fo4HiddenStageNotDrawn),
                        NodeCullCause.HiddenStage, Nothing, Nothing)
            End If
        Next
#If DEBUG Then
        ' ParityGate fo4-actor-list-law [al-radius0] / [al-node] directed mutants: C-NAN / pto 14 back on the actor's path (the law before F7d).
        If Fo4GBufferConstants.GateMutantOn("al-radius-cut") Then
            Dim bc = BoundCull(nif, shape, chain, origin, rootLoad, sseDynamicLoad)
            If bc.Undrawn IsNot Nothing Then Return (bc, NodeCullCause.None, Nothing, Nothing)
        End If
        If Fo4GBufferConstants.GateMutantOn("al-node-cut") Then
            Dim nc = NodeCull(nif, chain, engine, bounds, nodeOrigin, rootLoad, sseDynamicLoad:=sseDynamicLoad)
            If nc.Undrawn IsNot Nothing Then Return (nc.Cull, nc.Cause, Nothing, Nothing)
        End If
#End If
        ' Ola SSE S6 3.5b (rv-52, rv-58): the geometry as the NIF's game loaded it (EngineLoadedGeometry, the load rule of its sphere by
        ' TracedEngine as before; a Fallout 4 NIF: the file's BSTriShape, Fallout 4's LoadBinary keeping its sphere - the same reading).
        Dim vista = EngineLoadedGeometry.Of(TryCast(shape, NiAVObject), nif, sseDynamicLoad)
        If Not vista.HasValue OrElse Not engine.HasValue Then Return (nada, NodeCullCause.None, Nothing, Nothing)
        If vista.Value.HasSkin Then Return (nada, NodeCullCause.None, Nothing, Nothing)
        If (vista.Value.Flags And &H800UI) <> 0UI Then Return (nada, NodeCullCause.None, Nothing, Nothing)    ' byte1: registered untested
        If Not vista.Value.Sphere.HasValue Then Return (nada, NodeCullCause.None, Nothing, Nothing)           ' the loaded sphere undecided
        Dim g = GeometryWorldRadius(nif, vista.Value, WorldScale(nif, chain, RootAbs(chain, engine.Value, nodeOrigin, rootLoad), nodeOrigin), origin)
        Dim s = vista.Value.Sphere.Value
        Dim c = EngineWorldBound.Place(DrawnWorldOf(nif, vista.Value.Obj, origin), New EngineWorldBound.Sphere(s.Center, 0.0F)).Center
        If Single.IsNaN(c.X) OrElse Single.IsNaN(c.Y) OrElse Single.IsNaN(c.Z) OrElse Single.IsNaN(g.Radius) Then
            Return (WithIds(NoticeFo4NaN(), PreviewModel.FrameNoticeId.BoundNaNShown, PreviewModel.FrameNoticeId.BoundNaNNotDrawn), NodeCullCause.None, Nothing, Nothing)
        End If
        If (BitConverter.SingleToInt32Bits(g.Radius) And &H7FFFFFFF) = 0 Then
            Dim porEscala = (BitConverter.SingleToInt32Bits(s.Radius) And &H7FFFFFFF) <> 0
            Return (nada, NodeCullCause.None, NoticeFo4Radius0Drawn(porEscala),
                    If(porEscala, PreviewModel.FrameNoticeId.Fo4ScaleZeroDrawn, PreviewModel.FrameNoticeId.Fo4Radius0Drawn))
        End If
        Return (nada, NodeCullCause.None, Nothing, Nothing)
    End Function

    ''' <summary>S5 F7f (P-7d-4, user decision D-S5-19 of 23-nov-2026; impl\out\s5f7d\re7\re_t7.md 3.3, impl\out\s5f7f\re_p7d4\re_p7d4.md): a loose
    ''' piece's root as its file (RootLoad.AsFile) that is a BSFadeNode, BSLeafAnimNode or BSTreeNode (slot 57 = 0x14217CFD0, the two last
    ''' through 0x14217FA00) goes, in the steady frame (Fo4FadeNodeLaw.FileNodeOnVisible), to PRUEBA over its own list (True) unless its
    ''' file's bit 15 sends it to NiNode::OnVisible 0x1416BF8C0 (False: the walk of BoundCull / NodeCull). The PRUEBA exits on +0x1A0 / T
    ''' never apply in that frame (ParityGate fo4-fade-machine [fm-file-root]).</summary>
    ''' <para>With 0x10 (RootLoad.LoaderFlag10, a placed reference: RootKindOf) the depth-1 node is always of that family: a kept root
    ''' with its file's flags; a converted one the new BSFadeNode of 0x14217C970 (flags 0xE plus the old root's bits 10 / 12,
    ''' 0x14217CA10..A5F: no bit 15 - CEE0 clears it, re_p7d4 1); a wrapped one the new node over it (the ctor's flags).</para>
    Private Function Fo4FileRootWalksList(chain As List(Of NiNode), rootLoad As RootLoad) As Boolean
        If chain.Count = 0 Then Return False
        Dim raiz = chain(chain.Count - 1)
        Dim banderas As UInteger, hoja As Boolean
        If rootLoad = RootLoad.AsFile Then
            If Not IsGeometryListClass(raiz) Then Return False
            banderas = raiz.Flags_ui : hoja = IsLeafAnimClass(raiz)
        ElseIf rootLoad = RootLoad.LoaderFlag10 Then
            Select Case RootKindOf(raiz)
                Case RootKind.Kept : banderas = raiz.Flags_ui : hoja = IsLeafAnimClass(raiz)
                Case RootKind.Converted : banderas = CUInt(Fo4FadeNodeLaw.NiAVObjectCtorFlags) Or (raiz.Flags_ui And &H1400UI) : hoja = False
                Case Else : banderas = CUInt(Fo4FadeNodeLaw.NiAVObjectCtorFlags) : hoja = False
            End Select
        Else
            Return False
        End If
#If DEBUG Then
        ' ParityGate scene-visibility [p7d4-list] directed mutant: the fade node root walked as a NiNode (0x1416BF8C0, the law before P-7d-4).
        If Fo4GBufferConstants.GateMutantOn("p7d4-root-ninode") Then Return False
#End If
        Dim v = Fo4FadeNodeLaw.FileNodeOnVisible(banderas, hoja, 0.0F)
        Return v.Visit.Path = Fo4FadeNodeLaw.Fo4OnVisiblePath.ListTest AndAlso Fo4FadeNodeLaw.ListTestWalks(v.Visit, v.Fade)
    End Function

    ''' <summary>S5 F7f (P-7d-4): Process 0x1417E1C60 on the depth-1 fade node before its OnVisible (re_p7d4 2: radius dword 0 without bit 11
    ''' leaves) - NodeCull over the root alone (its list's FadeNodeBound, its 0x800 of Fo4CullFlag800); a wrapped root (LoaderFlag10,
    ''' RootKind.Wrapped) is the child of that node: the node's bound is the list built from it (FadeRootBound) and its 0x800 the one its
    ''' child leaves (a BSMultiBoundNode's Culling Mode, 0x1417E9CEA..9D37). D-S5-25: Process's plane test on that node too - its list's
    ''' bound carries a NaN centre (FadeRootBound, BoundKind.NaN): NodeCullCause.PlaneNaN, at the top of the walk (the full mask), the text
    ''' naming <paramref name="shape"/>'s own NaN.</summary>
    Private Function Fo4ListRootCut(nif As Nifcontent_Class_Manolo, chain As List(Of NiNode), engine As Boolean?, bounds As Dictionary(Of NiAVObject, NodeBound),
                                    origin As GameAttachLaw.NifChainOrigin, rootLoad As RootLoad, shape As NiAVObject, sseDynamicLoad As Boolean?) As NodeCut
        Dim raiz = chain(chain.Count - 1)
        If rootLoad <> RootLoad.LoaderFlag10 OrElse RootKindOf(raiz) <> RootKind.Wrapped Then
            Return NodeCull(nif, New List(Of NiNode) From {raiz}, engine, bounds, origin, rootLoad, fo4Process:=True, shape:=shape, ownChain:=chain,
                            sseDynamicLoad:=sseDynamicLoad)
        End If
#If DEBUG Then
        If GateIgnoreBoundCull Then Return Nothing
#End If
        Dim mbn = TryCast(raiz, BSMultiBoundNode)
        If mbn IsNot Nothing AndAlso CullingModeAllPass(mbn) Then Return Nothing
        Dim memo = If(bounds, New Dictionary(Of NiAVObject, NodeBound)(ReferenceEqualityComparer.Instance))
        Dim ctx As New BoundContext(False, memo, Nothing, origin, rootLoad, sseDynamicLoad)
        Dim b = FadeRootBound(nif, raiz, ctx)
        If b.Kind = BoundKind.Exact AndAlso BitConverter.SingleToInt32Bits(b.Sphere.Radius) = 0 Then Return RadiusCut(False, NodeCullCause.RootList)
        If b.Kind = BoundKind.NaN Then Return PlaneNaNCut(OwnSphereNaN(nif, shape, chain, False, origin, rootLoad, ctx), viewDependent:=False)
        Return Nothing
    End Function

    ''' <summary>BSLeafAnimNode and BSTreeNode: slot 57 = the prelude 0x14217FA00 (BSTreeNode's 0x1421803D0 jumps to it; re_t7 3.5).</summary>
    Friend Function IsLeafAnimClass(node As NiNode) As Boolean
        If node Is Nothing Then Return False
        Dim t = node.GetType()
        Return t Is GetType(BSLeafAnimNode) OrElse t Is GetType(BSTreeNode)
    End Function

    ''' <summary>S5 F7d (D-S5-16; re_t6.md 4): THE ACTOR ROOT'S TEST 0x1417E171A..173E - drawn when (bit 11 || !(radius =u 0)) &amp;&amp; !bit 0
    ''' (the fade conditions of the steady frame hold: +0x1A0 = +0x118 = 1, D-S5-15). The preview's actor root (an actor's: the skeleton's
    ''' root the loader converts with 0x10 - flags 0xE plus the old root's bits 10 / 12, 0x14217CA10..A5F; a loose piece has none since
    ''' D-S5-19: it goes by Fo4CullPath.CullingProcess) has neither bit 11 nor bit 0, so it fails when the radius of <paramref name="bound"/> - the list's FadeNodeBound
    ''' (0x14217EE50), Nothing when no member has a radius &gt; 0 (the radius 0 of 0x14217EE60) - is +0, -0 or NaN (ucomiss). Not
    ''' <paramref name="decided"/> (a member whose sphere the preview cannot build): not cut - nothing is decided. True = no shape of the
    ''' actor is drawn (Fo4ActorBoundCut). The root's plane test against the view is the frame's (S5 F7f, P-7d-2: Fo4ActorInView), as its
    ''' geometries'.</summary>
    Friend Function Fo4ActorRootCut(bound As EngineWorldBound.Sphere?, decided As Boolean) As Boolean
#If DEBUG Then
        ' ParityGate fo4-actor-list-law [al-root] directed mutant: the actor root's radius not read (every actor drawn).
        If Fo4GBufferConstants.GateMutantOn("al-root-ignored") Then Return False
#End If
        If Not decided Then Return False
        If Not bound.HasValue Then Return True
        Dim r = bound.Value.Radius
        Return Single.IsNaN(r) OrElse (BitConverter.SingleToInt32Bits(r) And &H7FFFFFFF) = 0
    End Function

    ''' <summary>S5 F7f (P-7d-2, out\s5f7f\re_p7d2\re_p7d2.md 2): 0x1417DF010, one lane (237 instructions): for the 6 planes of the batch
    ''' (lote+0x00..+0x5F, splat per component), d = ((((p.y Y) + (X p.x)) + (p.z Z)) - p.d) + R (mulps X p.x, p.y Y, p.z Z; addps
    ''' (p.y Y) + (X p.x); addps + p.z Z; subps - p.d; addps + R, 0x1417DF2F0..316); pass = (0 &lt;= d) (cmpleps 0, d, 0x1417DF319: not strict,
    ''' -0 passes; a NaN in the centre, the radius or the plane fails); t = product of the passes (0x1417DF31D..32B). No mask: the batch
    ''' holds only the 96 bytes of the planes (0x1417DFC60) and the loop is 6 (0x1417DF2B2). A radius 0 (+0 or -0) passes when the centre is
    ''' on or inside the six planes; a negative radius is added as it is.</summary>
    Friend Function Fo4SphereInPlanes(c As Vector3, radius As Single, planes As Vector4()) As Boolean
        Dim t = True
        For k = 0 To 5
            Dim p = planes(k)
            Dim d As Single = ((((p.Y * c.Y) + (c.X * p.X)) + (p.Z * c.Z)) - p.W) + radius
#If DEBUG Then
            ' ParityGate fo4-camera-planes directed mutants: the comparison strict (0 < d), a NaN that passes (Not (d < 0)).
            If Fo4GBufferConstants.GateMutantOn("p7d2-strict") Then
                If Not (0.0F < d) Then t = False
                Continue For
            End If
            If Fo4GBufferConstants.GateMutantOn("p7d2-nan-passes") Then
                If d < 0.0F Then t = False
                Continue For
            End If
#End If
            If Not (0.0F <= d) Then t = False
        Next
        Return t
    End Function

    ''' <summary>S5 F7f (P-7d-2, re_p7d2 2 / 4.2): THE VIEW TEST OF A FALLOUT 4 ACTOR'S GEOMETRY (group A, 0x1417E0270 with dl = 0 from
    ''' 0x1421F281F). The node batch (+0x98, 0x1417DF010 at 0x1417E0544): byte0(R) = bit11(R) | P(R) of the actor's root R, and 0x1417E15D0
    ''' walks R's list only when it passes; the geometry batch (+0xD8, 0x1417E0711): byte0(g) = bit11(g) | P(g), registered when it passes
    ''' (0x1417E2980..2995). 0x1417DF010's write is byte0 = byte1 | t with byte1 = the object's bit 11 (0x1417DF373..3B8, 0x1417DEC23..C3C);
    ''' its dl (a group of 4 already decided skipped) is 0 in its 8 callers: every lane is computed. <paramref name="root"/> =
    ''' PreviewModel.Fo4ActorBoundOf's Bound, <paramref name="rootDecided"/> its Decided: a root the preview cannot build (Decided False) is
    ''' not tested, as Fo4ActorRootCut decides nothing for it; a decided root without a sphere (the radius 0 of 0x14217EE60) is the cut
    ''' Fo4ActorRootCut already makes. The preview's actor root has no bit 11 (Fo4ActorListCull). <paramref name="geom"/> = the geometry's
    ''' (or its F4EE layer's) world sphere of the frame, <paramref name="geomBit11"/> its bit 11 (the layer copies its base's flags,
    ''' COPY_EXACT).</summary>
    Friend Function Fo4ActorInView(root As EngineWorldBound.Sphere?, rootDecided As Boolean, rootBit11 As Boolean,
                                   geom As EngineWorldBound.Sphere, geomBit11 As Boolean, planes As Vector4()) As Boolean
        Dim pruebaRaiz = rootDecided AndAlso Not rootBit11
        Dim bit11 = geomBit11
#If DEBUG Then
        ' ParityGate fo4-camera-planes directed mutants: the root's test not made; the geometry's bit 11 ignored.
        If Fo4GBufferConstants.GateMutantOn("p7d2-no-root") Then pruebaRaiz = False
        If Fo4GBufferConstants.GateMutantOn("p7d2-bit11-ignored") Then bit11 = False
#End If
        If pruebaRaiz Then
            If Not root.HasValue Then Return False
            If Not Fo4SphereInPlanes(root.Value.Center, root.Value.Radius, planes) Then Return False
        End If
        Return bit11 OrElse Fo4SphereInPlanes(geom.Center, geom.Radius, planes)
    End Function

    ''' <summary>S5 F7d (D-S5-16): <paramref name="state"/> of a shape whose actor's root fails its radius test (PreviewModel.Fo4ActorBoundOf,
    ''' 0x1417E171A..173E): no shape of the actor is drawn - the cull notice NoticeFo4ActorBound0, its hidden ancestors kept. A shape its own
    ''' culling already cut (BoundCullReason) keeps that state: the root's cut is read here, not by the callers (S5 F7f, fo4-attach-law-sources
    ''' [sin-copias]: no reader of BoundCullReason outside this module).</summary>
    Friend Function Fo4ActorBoundCut(state As LoadState) As LoadState
        If state.BoundCullReason IsNot Nothing Then Return state
        Dim n = WithIds(NoticeFo4ActorBound0(), PreviewModel.FrameNoticeId.Fo4ActorBound0Shown, PreviewModel.FrameNoticeId.Fo4ActorBound0NotDrawn)
        Return New LoadState(state.HiddenByAncestor, n.Undrawn, n.Drawn, NodeCullCause.None, n.UndrawnId, n.DrawnId)
    End Function

    ''' <summary>S5 F7d (D-S5-16): <paramref name="obj"/> is in the actor's geometry list - the visitor 0x14217F2C0 walks every child of a node
    ''' and of a nested fade node (0x14217F501..51F) and only the active child [+0x144] of a NiSwitchNode (0x14217F531..58C); a root the loader
    ''' converts (loaded with 0x10, not mounted) is a new BSFadeNode, no switch any more (FadeListGeometries' rule). <paramref name="chain"/> =
    ''' ParentChain (empty: the shape hangs outside its NIF, Remounted - in the list). The chain's walk is the visitor's for the tree's first
    ''' parent of each block - since pre-S7 paso 9 the engine's (ParentChain: NifLinkLaw, the LAST NiNode that links it).</summary>
    Friend Function Fo4InActorList(nif As NifFile, obj As NiAVObject, chain As List(Of NiNode), origin As GameAttachLaw.NifChainOrigin, rootLoad As RootLoad) As Boolean
        If obj Is Nothing OrElse chain.Count = 0 Then Return True
        Dim nodeOrigin = GameAttachLaw.NodeChainOrigin(origin)
        Dim root = chain(chain.Count - 1)
        Dim converted = rootLoad = RootLoad.LoaderFlag10 AndAlso RootKindOf(root) = RootKind.Converted AndAlso Not IsMountedOrigin(nodeOrigin)
        Dim child As NiAVObject = obj
        For i = 0 To chain.Count - 1
            Dim sw = TryCast(chain(i), NiSwitchNode)
            If sw IsNot Nothing AndAlso Not (converted AndAlso i = chain.Count - 1) AndAlso Not SwitchWalks(nif, sw, child) Then Return False
            child = chain(i)
        Next
        Return True
    End Function

    ''' <summary>D-S5-25 / D-S5-26: what NiSwitchNode's OnVisible walks - Fallout 4 0x1416CC3F0 (impl\out\s5lote\l44\sw57_dump.txt), Skyrim SE
    ''' 0x140EEE100 (impl\out\s5lote\d25\sw_vt_both.txt): the same code over the index (FO4 [+0x144], SSE [+0x12C]).</summary>
    Friend Enum SwitchChild
        ''' <summary>The index &gt;= 0 and a child there: that child alone (FO4 0x1416CC40E..41A then 0x1416C90E0 at 0x1416CC48B; SSE
        ''' 0x140EEE11E..12A then 0x140EE0F30 at 0x140EEE195).</summary>
        Active
        ''' <summary>No child: the index below 0 (test edx, edx / js: FO4 0x1416CC406..408, SSE 0x140EEE116..118; signed) or a null child
        ''' (test rdi, rdi / je: FO4 0x1416CC41E..421, SSE 0x140EEE12E..131).</summary>
        NoneWalked
        ''' <summary>The index at or past the file's children: the engine reads [children + 8 index] with no test against the count (FO4
        ''' 0x1416CC41A, SSE 0x140EEE12A), past the children the file gave - not traced, walked as none (the membership's rule before this
        ''' seat). Rule 13: 2 NIFs of the Fallout 4 corpus, both a switch node without children (nothing under it;
        ''' impl\out\s5lote\d25\d25_census.txt); Skyrim SE: impl\out\s5lote\d25\d26_census.txt.</summary>
        PastChildren
    End Enum

    ''' <summary>D-S5-25 / D-S5-26: THE ONE SEAT of a NiSwitchNode's active child, both games - the index is the file's Index (LoadBinary: FO4
    ''' slot 27 0x1416CB720 to [+0x144], SSE slot 24 0x140EED3C0 to [+0x12C], after the 2-byte Switch Node Flags) read as a signed dword (mov edx /
    ''' test edx / js: FO4 0x1416CC400..408, SSE 0x140EEE110..118): its kind and, Active, the child's block. Read by the visitor of Fallout 4's
    ''' actor list and fade node list (Fo4InActorList, FadeListGeometries: 0x14217F531..58C), the culling walk of both games (NodeCull) and
    ''' the switch's bound (SwitchBound FO4 0x1416CBF20, SseSwitchBound SSE 0x140EEDC40).</summary>
    Friend Function SwitchActiveChild(nif As NifFile, sw As NiSwitchNode) As (Kind As SwitchChild, Block As Integer)
        ' pre-S7 paso 9 (rv-36 table C, C3; re_dospadres §1.1): the index and the slots are the LINKED ones (NifLinkLaw) - the index the link
        ' leaves (-1 when its slot was taken by a later parent or is past the size, NiSwitchNode's DetachChild), the slots with the taken
        ' children null; the array the engine reads [children + 8 index] in is the one SetSize allocated for the file's children
        Dim tree = NifLinkLaw.Arbol(nif)
        Dim si As Integer
        If Not tree.IndexOf(sw, si) OrElse tree.Slots(si) Is Nothing Then Return (SwitchChild.NoneWalked, -1)
        Dim idx = tree.SwitchIndex(si)
        If idx < 0 Then Return (SwitchChild.NoneWalked, -1)
        Dim kids = tree.Slots(si)
        If idx >= kids.Length Then Return (SwitchChild.PastChildren, -1)
        Dim k = kids(idx)
        If k < 0 Then Return (SwitchChild.NoneWalked, -1)
        ' Ola SSE S6 3.5b (P-V-1): a child Skyrim SE's model loader took out of its node is the null child it leaves (SetAt(i, null),
        ' 0x14101BB89..B94; SseLoaderLaw.RemovedByLoader) - a NIF of Fallout 4 never has one (stream 130, outside the loader's window).
        If SseLoaderLaw.RemovedByLoader(TryCast(nif.Blocks(k), NiObject), nif) Then Return (SwitchChild.NoneWalked, -1)
        Return (SwitchChild.Active, k)
    End Function

    ''' <summary>D-S5-25 / D-S5-26: <paramref name="sw"/>'s OnVisible walks <paramref name="child"/> (SwitchActiveChild: Active, that block).</summary>
    Friend Function SwitchWalks(nif As NifFile, sw As NiSwitchNode, child As NiAVObject) As Boolean
        Dim a = SwitchActiveChild(nif, sw)
        Dim ci As Integer
        Return a.Kind = SwitchChild.Active AndAlso NifLinkLaw.Arbol(nif).IndexOf(child, ci) AndAlso ci = a.Block
    End Function

    ' ================================================================= S5 F2.2: the cull of an OVERLAY LAYER (re\hueco_capas.md)

    ''' <summary>S5 F2.2: what the game's culling leaves of an OVERLAY LAYER of a shape (F4EE's clone / skee's new shape: a geometry with its
    ''' own node chain, not the base shape's; out\s5f2\re\hueco_capas.md 1.6, 2.4). <see cref="Vis"/>: its hidden ancestors, its cull reason
    ''' (the culling notices' two forms) and the attach of its base; <see cref="HiddenOwn"/>: the layer's own bit 0, the part of the
    ''' checkbox "Render hidden shapes" a base shape's IsHelperShape is.</summary>
    Friend Structure LayerState
        Public ReadOnly Vis As LoadState
        Public ReadOnly HiddenOwn As Boolean
        Public Sub New(vis As LoadState, hiddenOwn As Boolean)
            Me.Vis = vis : Me.HiddenOwn = hiddenOwn
        End Sub
    End Structure

    ''' <summary>S5 F2.2 (c): an overlay layer of Fallout 4 whose skin bound is not finite keeps its constructor's world bound (0, 0, 0, 0)
    ''' (BSGeometry::UpdateWorldBound 0x1416D54A0: _isnan / _finite of the radius 0x1416D5563..557E keep the previous sphere,
    ''' 0x1416D559C..55A7, which a new clone has from the NiAVObject ctor 0x1416C922C..9272).</summary>
    Friend Function NoticeLayerSkinBound() As (Drawn As String, Undrawn As String)
        Return ("Fallout 4: overlay layer whose skin bound is not finite; it keeps its constructor's bound of radius 0",
                "Overlay layer whose skin bound is not finite (it keeps its constructor's bound of radius 0): Fallout 4 does not draw it")
    End Function

    ''' <summary>S5 F2.2: skee hangs every overlay under the actor skeleton's node "NPC Root [Root]" (skee64 OverlayInterface.cpp:505-512 for
    ''' the body, :562-569 for the face); without that node no layer is installed (the face task returns, :564-566; the body task reads the
    ''' null node, :507).</summary>
    Friend Function NoticeLayerWithoutNpcRoot() As (Drawn As String, Undrawn As String)
        Return ("Skyrim SE: the actor's skeleton has no 'NPC Root [Root]' node for the overlay layer",
                "No 'NPC Root [Root]' node in the actor's skeleton for the overlay layer: Skyrim SE does not draw it")
    End Function

    ''' <summary>THE ONE SEAT OF AN OVERLAY LAYER'S STATE (hidden / cut) in the frame, both games (its one reader:
    ''' RenderableMesh.LayerVisibility). A layer of a shape the host assembled into an actor (GameAttachLaw.IsActorPiece) is a plugin's, with
    ''' the plugin's law: Fallout 4 Fo4LayerStateOf (F4EE's clone), Skyrim SE SseLayerStateOf (skee's shape under NPC Root [Root]). A layer
    ''' on a loose piece is the app's (no plugin hangs one there, GameAttachLaw.LayerPlacementOf): it takes its base's state,
    ''' <paramref name="baseVis"/> with the base's helper test, as its place is its base's (user decision D-S5-13 of 22-nov-2026, L34C-5:
    ''' "misma regla - lugar Y estado los toma de su base").</summary>
    Friend Function LayerStateFor(shape As IRenderableShape, baseVis As LoadState, isSse As Boolean, skinBoundRadius As Single?,
                                  skeleton As Nifcontent_Class_Manolo, skinnedLayerUnderRoot As Boolean) As LayerState
        Dim actorPiece = GameAttachLaw.IsActorPiece(shape)
#If DEBUG Then
        ' ParityGate layer-cull-law [layer-loose] directed mutant: a loose piece's layer with the plugin's cut (the law from S5 F2.2 to F7b).
        If Fo4GBufferConstants.GateMutantOn("layer-loose-plugin-cut") Then actorPiece = shape IsNot Nothing
#End If
        If Not actorPiece Then Return New LayerState(baseVis, shape IsNot Nothing AndAlso shape.IsHelperShape)
        Return If(isSse, SseLayerStateOf(skeleton, skinnedLayerUnderRoot), Fo4LayerStateOf(shape, baseVis, skinBoundRadius, Fo4CullPath.ActorList))
    End Function

    ''' <summary>THE LAYER LAW OF FALLOUT 4 (re\hueco_capas.md 1.6): F4EE's layer is CreateClone COPY_EXACT of the base shape (OverlayInterface.cpp
    ''' :140-155; BSTriShape::CreateClone 0x1416D9F00) under "[slot][name]" -&gt; "[Overlays]" -&gt; its rootNode (:38-49, :112-117: new NiNodes,
    ''' flags 0xE, 0x1416C9311..9325, identity, 0x1416C921B). The clone keeps the base's own flags (0x1416C80BD..C4), local transform
    ''' (0x1416C80CB..814C), model sphere (0x1416D4E52..E88), controllers re-targeted to it (0x1416BCE81..EC3, 0x1416CA8F9..9F3) and skin
    ''' (:155); none of the base's NIF ancestors is in its chain. So, of the base's state (<paramref name="baseVis"/>):
    ''' <list type="bullet">
    ''' <item>the attach (OutsideAttachReason): no layer - F4EE's candidates are the attach's result (main.cpp:442, re.md 1.1) or the biped
    ''' slot's partClone (OverlayInterface.cpp:895, 0x14035A6D2..6DE): the same objects;</item>
    ''' <item>a class GetAsBSTriShape returns 0 for (0x1402398F0: the NiGeometry family) is never a candidate (:99);</item>
    ''' <item>its own bit 0 (HiddenOwn) and its own NiVisController at rest (VisibleAtRest, pto 3a);</item>
    ''' <item>without skin, the world radius = model radius x its rootNode's world scale (the actor's root, the preview's identity: re.md H6)
    ''' x its own local scale, cut at the bits 0 whatever its 0x800 (its parent "[slot][name]", no 0x800, is the union of radius-0 clones:
    ''' 0x1417E1C6D..C88);</item>
    ''' <item>with skin, the skin bound (<paramref name="skinBoundRadius"/>: 0x1416D7D50's, EngineWorldBound.Fo4SkinBoundRadius; Nothing when
    ''' the preview cannot build it, as for its base) not finite: the constructor's (0, 0, 0, 0) kept and placed, radius 0 x its world scale
    ''' (NoticeLayerSkinBound);</item>
    ''' </list>
    ''' and nothing of its ancestors' laws (C-ANC, pto 14, pto 3a of a node). S5 F7d (D-S5-16): the clone hangs in the actor's 3D, so on
    ''' <paramref name="fo4Cull"/> = ActorList its list holds it (the visitor walks "[Overlays]" and "[slot][name]", 0x14217F2C0): no radius
    ''' cut - a world sphere of radius 0 (also the kept (0, 0, 0, 0) of a skin bound that is not finite) is drawn with the Info notice, a
    ''' NaN is cut (0x1417DF010); the bullets on the bits 0 are BSCullingProcess's (CullingProcess, kept for its gates).</summary>
    Friend Function Fo4LayerStateOf(shape As IRenderableShape, baseVis As LoadState, skinBoundRadius As Single?, fo4Cull As Fo4CullPath) As LayerState
        Dim nif = shape?.NifContent
        Dim avo = TryCast(shape?.NifShape, NiAVObject)
        If nif Is Nothing OrElse avo Is Nothing Then Return Nothing
#If DEBUG Then
        ' S5 F2.2 directed mutant (ShadowGate --layer-cull [layer-fo4]): the layer takes its base shape's state (the law before S5 F2.2).
        If Fo4GBufferConstants.GateMutantOn("layer-base-state") Then Return New LayerState(baseVis, shape.IsHelperShape)
#End If
        ' pre-S7 T2 §3.7 (N18): the clone copies the template's [+0x108] whole (NiAVObject CopyMembers 0x1416C80BD..0C4), with the bit 0 the
        ' template's load left - its file's, its own controller's or the slot-42 fixer's (MotorOculta; censo_t2_21dic.md §2.4)
        Dim own = MotorOculta(nif, shape.NifShape, shape.ShapeMaterial?.material).Oculta
        If baseVis.OutsideAttachReason IsNot Nothing Then Return New LayerState(AttachOnly(baseVis), own)
        Dim ns = shape.NifShape
        Dim cls = Fo4GeometryClassOf(ns)
        If cls = Fo4GeometryClass.NotRegistered Then
            Return New LayerState(CullOnly(WithIds(NoticeFo4NotRegistered(ns.GetType().Name), PreviewModel.FrameNoticeId.Fo4UnregisteredClassShown,
                                                   PreviewModel.FrameNoticeId.Fo4UnregisteredClassNotDrawn)), own)
        End If
        If cls = Fo4GeometryClass.Untraced Then
            Return New LayerState(CullOnly(WithIds(NoticeFo4Untraced(ns.GetType().Name), PreviewModel.FrameNoticeId.Fo4UntracedClassShown,
                                                   PreviewModel.FrameNoticeId.Fo4UntracedClassNotDrawn)), own)
        End If
        Dim vis = VisibleAtRest(nif, avo, False)
        If vis.HasValue AndAlso Not vis.Value Then
            Return New LayerState(New LoadState(CullOnly(WithIds(NoticeVisController(False), PreviewModel.FrameNoticeId.VisControllerShown, PreviewModel.FrameNoticeId.VisControllerNotDrawn)),
                                                baseVis.VisCullAlone, Nothing), own)
        End If
        Dim tri = DirectCast(ns, BSTriShape)                                 ' the four candidate classes are BSTriShape's (Fo4GeometryClassOf)
        ' The layer's world scale: the scale of its world from the one law of where a plugin's layer is (GameAttachLaw.PluginLayerPlacementOf, L3:
        ' rootNode - identity, re.md H6 - x the clone's own drawn local; COPY_EXACT copies the base's local, 0x1416C80CB..814C).
        ' A Fallout 4 shape always has that world (the law gives Nothing only to a NIF of another game or a block that is not a shape), a
        ' loose piece's too: S5 F2.2 cuts every layer of a Fallout 4 NIF as the F4EE clone (LayerVisibility); where it is DRAWN is
        ' GameAttachLaw.LayerPlacementOf (a loose piece's layer on its base).
        Dim worldScale As Single = GameAttachLaw.PluginLayerPlacementOf(shape, Nothing).World.Scale
        Dim lista = fo4Cull = Fo4CullPath.ActorList
#If DEBUG Then
        ' ParityGate fo4-actor-list-law [al-radius0] / layer-cull-law [layer-fo4-list] directed mutant: C-NAN back on the actor's path.
        If Fo4GBufferConstants.GateMutantOn("al-radius-cut") Then lista = False
#End If
        If lista Then Return Fo4LayerListState(nif, tri, worldScale, skinBoundRadius, own)
        If Not EngineSkinLaw.HasSkin(nif, ns) Then   ' EngineSkinLaw.HasSkin, the one test of the engine's skin (skin sin huesos rev-skin-01)
            Dim r As Single = tri.Bounds.Radius * worldScale
            If BitConverter.SingleToInt32Bits(r) = 0 Then
                If BitConverter.SingleToInt32Bits(tri.Bounds.Radius) = 0 Then
                    Return New LayerState(CullOnly(WithIds(NoticeRadius0(False), PreviewModel.FrameNoticeId.BoundRadius0Shown, PreviewModel.FrameNoticeId.BoundRadius0NotDrawn)), own)
                End If
                Return New LayerState(CullOnly(WithIds(NoticeScale0(False), PreviewModel.FrameNoticeId.ScaleZeroShown, PreviewModel.FrameNoticeId.ScaleZeroNotDrawn)), own)
            End If
        ElseIf skinBoundRadius.HasValue AndAlso Not Single.IsFinite(skinBoundRadius.Value) Then
            ' The kept (0, 0, 0, 0) placed by the clone's world: radius = 0 x its world scale (mulss 0x1416D568C..5695).
            Dim kept As Single = 0.0F * worldScale
            If BitConverter.SingleToInt32Bits(kept) = 0 Then
                Return New LayerState(CullOnly(WithIds(NoticeLayerSkinBound(), PreviewModel.FrameNoticeId.LayerSkinBoundShown, PreviewModel.FrameNoticeId.LayerSkinBoundNotDrawn)), own)
            End If
        End If
        Return New LayerState(Nothing, own)
    End Function

    ''' <summary>S5 F7d (D-S5-16): the F4EE clone <paramref name="tri"/> in the actor's list (Fo4LayerStateOf): its bit 11 registers it
    ''' untested; without skin its world sphere (the model's, Fallout 4's LoadBinary keeping a NaN, x <paramref name="worldScale"/>, placed by its
    ''' world: the radius is what the test adds) - NaN cut, radius 0 drawn with the Info notice; with skin, a skin bound that is not finite
    ''' leaves the constructor's (0, 0, 0, 0) (0x1416D559C..55A7): radius 0, drawn with its Info notice; a finite one, nothing to decide.</summary>
    Private Function Fo4LayerListState(nif As NifFile, tri As BSTriShape, worldScale As Single, skinBoundRadius As Single?, own As Boolean) As LayerState
        If (tri.Flags_ui And &H800UI) <> 0UI Then Return New LayerState(Nothing, own)
        If Not EngineSkinLaw.HasSkin(nif, tri) Then   ' EngineSkinLaw.HasSkin, the one test of the engine's skin (skin sin huesos rev-skin-01)
            Dim c = tri.Bounds.Center
            Dim r As Single = tri.Bounds.Radius * worldScale
            If Single.IsNaN(c.X) OrElse Single.IsNaN(c.Y) OrElse Single.IsNaN(c.Z) OrElse Single.IsNaN(r) Then
                Return New LayerState(CullOnly(WithIds(NoticeFo4NaN(), PreviewModel.FrameNoticeId.BoundNaNShown, PreviewModel.FrameNoticeId.BoundNaNNotDrawn)), own)
            End If
            If (BitConverter.SingleToInt32Bits(r) And &H7FFFFFFF) = 0 Then
                Dim porEscala = (BitConverter.SingleToInt32Bits(tri.Bounds.Radius) And &H7FFFFFFF) <> 0
                Return New LayerState(InfoOnly(NoticeFo4Radius0Drawn(porEscala), If(porEscala, PreviewModel.FrameNoticeId.Fo4ScaleZeroDrawn, PreviewModel.FrameNoticeId.Fo4Radius0Drawn)), own)
            End If
        ElseIf skinBoundRadius.HasValue AndAlso Not Single.IsFinite(skinBoundRadius.Value) Then
            Return New LayerState(InfoOnly(NoticeFo4LayerSkinBoundDrawn(), PreviewModel.FrameNoticeId.Fo4LayerSkinBoundDrawn), own)
        End If
        Return New LayerState(Nothing, own)
    End Function

    ''' <summary>S5 F7d: a state with only the drawn shape's Info notice (an F4EE layer in the actor's list).</summary>
    Private Function InfoOnly(text As String, id As PreviewModel.FrameNoticeId) As LoadState
        Return New LoadState(False, Nothing, Nothing, NodeCullCause.None, Nothing, Nothing, text, id)
    End Function

    ''' <summary>THE LAYER LAW OF SKYRIM SE (re\hueco_capas.md 2.4): skee's layer is a NEW geometry (InstallOverlay, skee64
    ''' OverlayInterface.cpp:138-150: CreateBSTriShape / CreateBSDynamicTriShape, flags the ctor's 0xE | kAlwaysDraw 0x800: 0x140EE11A1..11AD;
    ''' its model sphere the ctor's (0, 0, 0, 0), 0x140EFC4DD..C50F; no controller) with the base's local transform and skin (:155, :186-187),
    ''' attached under the actor skeleton's "NPC Root [Root]" (:256-259, :505-512, :562-569). So nothing of the base's state enters: bit 11
    ''' passes BSCullingProcess without the radius and sphere tests (0x140FEDA82..A9F, 0x140FEDB5B..C87); its own bit 0 is clear. What cuts
    ''' it is the chain of NPC Root in <paramref name="skeleton"/> (the actor's skeleton NIF; SseNpcRootOf): C-ANC and pto 3a of NPC Root
    ''' and its ancestors (OnVisible's hidden child, 0x140EE0F30), and pto 14 of that chain with NPC Root's union holding the layers under
    ''' it - <paramref name="skinnedLayerUnderRoot"/>: some layer of the actor has a skin (its bound from the bones, radius &gt; 0; a layer
    ''' without skin adds the radius 0 of its ctor, which the union skips). The decision of the user of 19-nov-2026 (1): the magic face layer
    ''' under a piece that hides the head is hidden with the head (its base's RenderHide), skee copying the face node's bit 0 to it on the
    ''' path that synchronises (OverlayInterface.cpp:571-584; the engine writes that bit, UpdateHeadState 0x1403C29C5..2A07).</summary>
    Friend Function SseLayerStateOf(skeleton As Nifcontent_Class_Manolo, skinnedLayerUnderRoot As Boolean) As LayerState
        ' pre-S7 paso 9, rev9-01: one Link of the skeleton for NPC Root's chain and its culling walk
        Using NifStaticState.Ambito(skeleton)
            Return SseLayerStateOfEnElAmbito(skeleton, skinnedLayerUnderRoot)
        End Using
    End Function

    ''' <summary><see cref="SseLayerStateOf"/>'s body, inside the scope its wrapper opens (NifLinkLaw).</summary>
    Private Function SseLayerStateOfEnElAmbito(skeleton As Nifcontent_Class_Manolo, skinnedLayerUnderRoot As Boolean) As LayerState
        Dim npcRoot = SseNpcRootOf(skeleton)
        If npcRoot Is Nothing Then
            Return New LayerState(CullOnly(WithIds(NoticeLayerWithoutNpcRoot(), PreviewModel.FrameNoticeId.LayerWithoutNpcRootShown,
                                                   PreviewModel.FrameNoticeId.LayerWithoutNpcRootNotDrawn)), False)
        End If
#If DEBUG Then
        ' S5 F2.2 directed mutant (ShadowGate --layer-cull [layer-sse]): NPC Root's chain not read (the layer always registered).
        If Fo4GBufferConstants.GateMutantOn("layer-sse-no-root-chain") Then Return New LayerState(Nothing, False)
#End If
        Dim chain As New List(Of NiNode) From {npcRoot}
        chain.AddRange(ParentChain(skeleton, npcRoot))
        Dim anc = AncestorLaws(skeleton, chain, True, GameAttachLaw.NifChainOrigin.File, RootLoad.AsLoaded)        ' Skyrim SE converts no root
        Dim cull = anc.Vis
        If cull.Undrawn Is Nothing Then
            ' Pto 14 over NPC Root's chain: NPC Root's union holds the layers under it (AttachChild at the end of its children,
            ' 0x140EE1BE7..C25) - a skinned one keeps it off the bits 0 unless its bit 13 leaves the constructor's bound (SseNodeUnion).
            Dim memo As New Dictionary(Of NiAVObject, NodeBound)(ReferenceEqualityComparer.Instance)
            If skinnedLayerUnderRoot AndAlso SseClassOf(npcRoot, skeleton).Law = SseUpdateLaw.NodeUnion AndAlso (npcRoot.Flags_ui And &H2000UI) = 0UI Then
                memo(npcRoot) = PositiveBound()
            End If
            ' S6 audit r1 au-05: the skeleton's load byte is not traced (no path of veredicto_V.md «cierre» 1 names it): undecided - it decides only
            ' a converted geometry without skin, with vertices and no triangle (EngineLoadedGeometry), which a skeleton does not carry
            cull = NodeCull(skeleton, chain, True, memo, GameAttachLaw.NifChainOrigin.File, RootLoad.AsLoaded, sseDynamicLoad:=Nothing, sseWalk:=True).Cull
        End If
        Return New LayerState(New LoadState(anc.Hidden, cull.Undrawn, cull.Drawn, NodeCullCause.None, cull.UndrawnId, cull.DrawnId), False)
    End Function

    ''' <summary>The node "NPC Root [Root]" of the actor's skeleton NIF as skee finds it: GetObjectByName 0x140EE23A0 from the skeleton's root -
    ''' its own name (0x140EE0A40: the pooled BSFixedString's pointer, the same text the same entry), then each child 0..n-1 ([+0x118], count
    ''' [+0x122]) through its own GetObjectByName (vt +0x150): preorder. Nothing without a skeleton or without the node. The name compares
    ''' as the same text (Ordinal): whether Skyrim SE's string pool folds the case is not read (Fallout 4's does, 0x14167DDB8), and it changes
    ''' nothing installed (rule 13) - the 56 skeleton.nif of the installed Skyrim SE that have the node name it exactly "NPC Root [Root]", 56 of 56
    ''' (out\s5f2\re\sse_capas_census.txt, S5 F2 of 19-nov-2026).</summary>
    Friend Function SseNpcRootOf(skeleton As Nifcontent_Class_Manolo) As NiNode
        ' pre-S7 paso 9, rev9-01: one Link of the skeleton for the walk
        Using NifStaticState.Ambito(skeleton)
            Return SseNpcRootOfEnElAmbito(skeleton)
        End Using
    End Function

    ''' <summary><see cref="SseNpcRootOf"/>'s body, inside the scope its wrapper opens (NifLinkLaw).</summary>
    Private Function SseNpcRootOfEnElAmbito(skeleton As Nifcontent_Class_Manolo) As NiNode
        If skeleton Is Nothing OrElse skeleton.Blocks.Count = 0 Then Return Nothing
        Dim visited As New HashSet(Of Integer)
        For Each root In ParentlessNodes(skeleton)
            For Each v In WalkDepthFirst(skeleton, root, visited)
                Dim n = TryCast(skeleton.Blocks(v.Block), NiNode)
                If n IsNot Nothing AndAlso String.Equals(n.Name?.String, SseNpcRootName, StringComparison.Ordinal) Then Return n
            Next
        Next
        Return Nothing
    End Function

    ''' <summary>The node skee hangs its overlays from (skee64 OverlayInterface.cpp:505, :558).</summary>
    Friend Const SseNpcRootName As String = "NPC Root [Root]"

    ''' <summary>A state with only a cull reason (an overlay layer's: no hidden ancestor, no attach).</summary>
    Private Function CullOnly(c As (Drawn As String, Undrawn As String, DrawnId As PreviewModel.FrameNoticeId, UndrawnId As PreviewModel.FrameNoticeId)) As LoadState
        Return New LoadState(False, c.Undrawn, c.Drawn, NodeCullCause.None, c.UndrawnId, c.DrawnId)
    End Function

    ''' <summary>A state with only the attach notice of <paramref name="baseVis"/> (an overlay layer of a base the attach leaves out: no layer).</summary>
    Private Function AttachOnly(baseVis As LoadState) As LoadState
        Return New LoadState(Nothing, New GameAttachLaw.AttachNotice(baseVis.OutsideAttachReason, baseVis.OutsideAttachShown, baseVis.OutsideAttachReasonId,
                                                                     baseVis.OutsideAttachShownId, baseVis.OutsideAttachByCheckbox))
    End Function

    ''' <summary>C-ANC with pto 3a over <paramref name="chain"/> (a shape's parents, direct parent first, or the chain of the node a layer
    ''' hangs from, S5 F2.2 SseLayerStateOf): a node whose NiVisController writes at rest takes that value instead of its load bit -
    ''' hidden by it is the notice's reason (Vis), shown by it the node is not a hidden ancestor -, any other node hides by its load bit
    ''' (NodeHiddenAtLoad); rev-16: a converted Fallout 4 root keeps no hidden bit (its flags are bits 10 / 12 + 0xE, 0x14217CA10..A5F) - S5 F7c:
    ''' only with <paramref name="rootLoad"/> LoaderFlag10 (ConvertedRoot); a root loaded without 0x10 keeps its file bit.
    ''' <paramref name="engine"/> = the engine whose controllers are read (Nothing: none, GateLoadLawsOnly). S5 F2 P1 (L5): with a mounted
    ''' <paramref name="origin"/> (MountedRoot / MountedFadeRoot) the root's load bit 0 does not hide - the biped clears it (Fallout 4 F9,
    ''' SetAppCulled(false) vt+0x168 = 0x1416C86C0, 0x14035A446..449; Skyrim SE S4, and [rsi+0xF4], ~1 at 0x140219A1B, on the main path
    ''' 0x140218E50 that mounts the armours; the queued QueuedHelmet path, which does not clear it, is reached by no ARMA: propuesta_raiz.md
    ''' 2.4 S4a, 15) - and its NiVisController still does (it writes after, at its update).</summary>
    Private Function AncestorLaws(nif As Nifcontent_Class_Manolo, chain As List(Of NiNode), engine As Boolean?, origin As GameAttachLaw.NifChainOrigin,
                                  rootLoad As RootLoad) As (Hidden As Boolean, Vis As (Drawn As String, Undrawn As String, DrawnId As PreviewModel.FrameNoticeId, UndrawnId As PreviewModel.FrameNoticeId))
        Dim hidden = False
        Dim ancestorVis As (Drawn As String, Undrawn As String, DrawnId As PreviewModel.FrameNoticeId, UndrawnId As PreviewModel.FrameNoticeId) = Nothing
        Dim tracedGame = TracedEngine(nif)
        Dim rootConverted = tracedGame.HasValue AndAlso ConvertedRoot(chain, tracedGame.Value, rootLoad)
        Dim mountedRoot = If(IsMountedOrigin(origin), GameAttachLaw.ModelRoot(nif), Nothing)
#If DEBUG Then
        ' ParityGate worn-root-law [raiz-bit0] directed mutant: the mounted root's load bit 0 still hides (the law before P1)
        If Fo4GBufferConstants.GateMutantOn("wr-root-bit0-kept") Then mountedRoot = Nothing
#End If
        For Each a In chain
            Dim v = If(engine.HasValue, VisibleAtRest(nif, a, engine.Value), CType(Nothing, Boolean?))
            If v.HasValue Then
                If Not v.Value AndAlso ancestorVis.Undrawn Is Nothing Then
                    ancestorVis = WithIds(NoticeVisController(engine.Value), PreviewModel.FrameNoticeId.VisControllerShown, PreviewModel.FrameNoticeId.VisControllerNotDrawn)
                End If
            ElseIf NodeHiddenAtLoad(a) AndAlso Not (rootConverted AndAlso a Is chain(chain.Count - 1)) AndAlso a IsNot mountedRoot Then
                hidden = True
            End If
        Next
        Return (hidden, ancestorVis)
    End Function

    ''' <summary>El bit oculto de un nodo tras su LoadBinary: el del archivo, salvo un nodo de rango, cuyo SetCurrent lo pisa con
    ''' Not (Min &lt;= Current &lt;= Max) (SSE 0x140FDD838..0x140FDD865, FO4 0x1417D38E8..0x1417D390B). Byte de VB = sin signo.</summary>
    Public Function NodeHiddenAtLoad(node As NiNode) As Boolean
        Dim rn = TryCast(node, BSRangeNode)
        If rn IsNot Nothing Then Return Not (rn.Min <= rn.Current AndAlso rn.Current <= rn.Max)
        Return (node.Flags_ui And 1UI) <> 0UI
    End Function

    ''' <summary>Why the engine hides a shape (MotorOculta).</summary>
    Friend Enum OcultaPor
        Nada
        ''' <summary>Its own NiVisController writes it hidden at rest.</summary>
        Controlador
        ''' <summary>Bit 0 of its NiAVObject flags in the file.</summary>
        Archivo
        ''' <summary>The binding of its primary property: no texture coordinates.</summary>
        LigaduraSinUv
        ''' <summary>The binding of its primary property: no tangents and no model-space normals.</summary>
        LigaduraSinTangentes
    End Enum

    ''' <summary>THE ONE RULE «hidden for the engine» (propuesta_pre_s7.md §3.7 point 5), the bit 0 of the geometry the frame reads: the value its own
    ''' NiVisController writes at rest when one does (VisibleAtRest; it writes after the load - its first Update, lastTime -FLT_MAX from the ctor; the
    ''' lists after the load are a single `ret 0`, Skyrim SE 0x140F71BB0 / Fallout 4 0x14174F100: §3.7 point 2, censo_t2_21dic.md §2.1, §2.4);
    ''' else the file's bit 0 or the binding's: Skyrim SE, slot 39 of a lighting primary (SseRenderPassLaw.SseBindHides); Fallout 4, slot 42
    ''' (Fo4BindHides). <paramref name="m"/> = the shape's material as the caller draws or edits it (Nothing: the block's). One seat for
    ''' IsHelperShape (both hosts), ShapePaintLaw.ShowsAtRest, Evaluate and Fo4LayerStateOf; the file's half alone is OcultaEnElArchivo.</summary>
    Friend Function MotorOculta(nif As Nifcontent_Class_Manolo, shape As INiShape, m As FO4UnifiedMaterial_Class, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As (Oculta As Boolean, Por As OcultaPor, TambienArchivo As Boolean)
#If DEBUG Then
        NifStaticState.GateContar("MotorOculta")
#End If
        If nif IsNot Nothing AndAlso shape IsNot Nothing AndAlso lectura = SseOwnGraphLaw.GraphReading.AsTheLaw Then Return NifStaticState.De(nif).Material(shape, m).Motor()     ' the seat's (unit 5)
        Return MotorOcultaOfFile(nif, shape, m, lectura)
    End Function

    ''' <summary>NifStaticState's builder of MotorOculta: the rule above in <paramref name="lectura"/>, its parts from the seat (VisibleAtRest, the binding).</summary>
    Friend Function MotorOcultaOfFile(nif As Nifcontent_Class_Manolo, shape As INiShape, m As FO4UnifiedMaterial_Class, lectura As SseOwnGraphLaw.GraphReading) As (Oculta As Boolean, Por As OcultaPor, TambienArchivo As Boolean)
        Dim o = TryCast(shape, NiAVObject)
        If nif Is Nothing OrElse o Is Nothing Then Return (False, OcultaPor.Nada, False)
        Dim archivo = (o.Flags_ui And 1UI) <> 0UI
        Dim v = ControladorDeLaRegla(nif, shape, lectura)
        If v.HasValue Then Return (Not v.Value, If(v.Value, OcultaPor.Nada, OcultaPor.Controlador), archivo)
        Dim juego = TracedEngine(nif)
        Dim porLigadura = OcultaPor.Nada
        If juego.HasValue AndAlso juego.Value Then
            Dim b = SseRenderPassLaw.SseBindHides(nif, shape, m)
            If b.Hides Then porLigadura = If(b.NoTexcoords, OcultaPor.LigaduraSinUv, OcultaPor.LigaduraSinTangentes)
        ElseIf juego.HasValue Then
            porLigadura = Fo4BindHides(nif, shape, m)
        End If
        If archivo Then Return (True, OcultaPor.Archivo, True)
        Return (porLigadura <> OcultaPor.Nada, porLigadura, False)
    End Function

    ''' <summary>The controller half of the one rule (MotorOcultaOfFile): what the shape's own NiVisController writes at rest in the NIF's traced game
    ''' (VisibleAtRest), True shown / False hidden - it wins over the file's bit and the binding, so it reads no material -; Nothing when no controller of its
    ''' chain writes or the game is not traced. Evaluate (N17) reads this half alone.</summary>
    Friend Function ControladorDeLaRegla(nif As Nifcontent_Class_Manolo, shape As INiShape, lectura As SseOwnGraphLaw.GraphReading) As Boolean?
        Dim o = TryCast(shape, NiAVObject)
        If nif Is Nothing OrElse o Is Nothing Then Return Nothing
        Dim juego = TracedEngine(nif)
        If Not juego.HasValue Then Return Nothing
        Return VisibleAtRest(nif, o, juego.Value, lectura)
    End Function

    ''' <summary>The notice of a shape the binding of its primary property hides (MotorOculta: OcultaPor.LigaduraSinUv / LigaduraSinTangentes; a shape
    ''' the file or its controller hides has its own reasons), in the words of Skyrim SE's log line 0x1401C9850 ([0x141B3EA60]: "has no texcoords and will
    ''' not render (use the effect shader for an object with no texture)"); an editor's marker the marker law hides too says both causes in one line
    ''' (EditorMarkerLaw.Hides). The cause alone: the frame's line, that it is drawn by the checkbox, is <see cref="BindHiddenShownNotice"/>. Nothing: none.</summary>
    Friend Function BindHiddenNotice(shape As IRenderableShape) As String
        If shape?.NifShape Is Nothing OrElse shape.NifShader Is Nothing Then Return Nothing
        Dim nif = shape.NifContent
        Dim mo = MotorOculta(nif, shape.NifShape, shape.ShapeMaterial?.material)
        If mo.Por <> OcultaPor.LigaduraSinUv AndAlso mo.Por <> OcultaPor.LigaduraSinTangentes Then Return Nothing
        Dim juego = If(TracedEngine(nif) = True, "Skyrim SE", "Fallout 4")
        Dim causa = If(mo.Por = OcultaPor.LigaduraSinUv, "no texture coordinates (use an effect shader)", "no tangents and no model-space normals")
        Dim quien = If(EditorMarkerLaw.Hides(nif, shape.NifShape), "editor's marker, and the engine also hides it", "the engine hides this shape")
        Return $"{juego}: {quien}: {causa}"
    End Function

    ''' <summary>The frame's line of a shape the binding hides (<see cref="BindHiddenNotice"/>) and the checkbox draws (FrameNoticeId.BindHiddenShown).</summary>
    Friend Function BindHiddenShownNotice(shape As IRenderableShape) As String
        Dim causa = BindHiddenNotice(shape)
        Return If(causa Is Nothing, Nothing, causa & "; drawn because ""Render hidden shapes"" is on")
    End Function

    ''' <summary>The file's half of the rule (the half Wardrobe Manager's «Convert to renderable» / «Make helper» edit and «Save scene NIF» follows,
    ''' propuesta_pre_s7.md §3.4 F2-2, rv-41 D8): no shader, or bit 0 of the NiAVObject flags.</summary>
    Public Function OcultaEnElArchivo(shape As INiShape, shader As INiShader) As Boolean
        If shape Is Nothing Then Return False
        If shader Is Nothing Then Return True
        Dim avo = TryCast(shape, NiAVObject)
        Return avo IsNot Nothing AndAlso (avo.Flags_ui And 1UI) <> 0UI
    End Function

    ''' <summary>IRenderableShape.IsHelperShape of every host: the engine does not draw the shape - no shader (nothing to draw it with), or
    ''' MotorOculta over its material (ShapeMaterial).</summary>
    Public Function HelperParaElMotor(shape As IRenderableShape) As Boolean
        If shape Is Nothing OrElse shape.NifShape Is Nothing Then Return False
        If shape.NifShader Is Nothing Then Return True
        Return MotorOculta(shape.NifContent, shape.NifShape, shape.ShapeMaterial?.material).Oculta
    End Function

    ''' <summary><see cref="HelperParaElMotor"/> without the binding's half of the rule: no shader, the file's bit or the shape's own controller
    ''' (HelperShapeGate.IsUndrawnShapeListed).</summary>
    Friend Function HelperSinLaLigadura(shape As IRenderableShape) As Boolean
        If Not HelperParaElMotor(shape) Then Return False
        If shape.NifShader Is Nothing Then Return True
        Dim por = MotorOculta(shape.NifContent, shape.NifShape, shape.ShapeMaterial?.material).Por
        Return por <> OcultaPor.LigaduraSinUv AndAlso por <> OcultaPor.LigaduraSinTangentes
    End Function

    ''' <summary>Fallout 4: the slot-42 fixer's SetAppCulled on a lighting shape of the BSGeometry family, run twice on a load (censo_t2_21dic.md
    ''' §2.5): LinkObject with the block's flags (0x1416D4F5C; with no material file, the material in memory owns the bits it reads, InlineMaterialBits:
    ''' EngineState), and after a material file is applied with the file's (the model loader 0x1417B39B0: ApplyMaterialsToTree 0x1417B3DB6 -&gt;
    ''' ApplyMaterialData 0x1421715E0, applicator 0x14217167F then the fixer 0x1421716B8). SetAppCulled(true) only sets: either hides.</summary>
    Private Function Fo4BindHides(nif As Nifcontent_Class_Manolo, shape As INiShape, m As FO4UnifiedMaterial_Class) As OcultaPor
#If DEBUG Then
        NifStaticState.GateContar("Fo4BindHides")
#End If
        Return NifStaticState.De(nif).Material(shape, m).Fo4Hides                    ' the seat's, once per shape and material (unit 4)
    End Function

    ''' <summary>NifStaticState's builder of Fo4BindHides: the law above, from the file and <paramref name="m"/>.</summary>
    Friend Function Fo4BindHidesOfFile(nif As Nifcontent_Class_Manolo, shape As INiShape, m As FO4UnifiedMaterial_Class) As OcultaPor
        Dim l = TryCast(nif.GetShader(shape), BSLightingShaderProperty), tri = TryCast(shape, BSTriShape)
        If l Is Nothing OrElse tri Is Nothing Then Return OcultaPor.Nada
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("primary-bind-skipped") Then Return OcultaPor.Nada
#End If
        Dim desc = If(tri.VertexDesc Is Nothing, 0UL, tri.VertexDesc.Value)
        Dim raw = CULng(CUInt(l.ShaderFlags_F4SPF1)) Or (CULng(CUInt(l.ShaderFlags_F4SPF2)) << 32)
        Dim conArchivo = m IsNot Nothing AndAlso m.ArchivoFo4Aplicado()
        Dim enCarga = If(m Is Nothing OrElse conArchivo, raw, Fo4GBufferTechnique.AppliedFlags(raw, m, EngineSkinLaw.HasSkin(nif, shape), desc))
        Dim c = Fo4GBufferTechnique.Slot42HidesGeometry(desc, enCarga)
        If c = Fo4GBufferTechnique.Slot42Cull.None AndAlso conArchivo Then c = Fo4GBufferTechnique.Slot42HidesGeometry(desc, Fo4GBufferTechnique.AppliedFlags(raw, m, EngineSkinLaw.HasSkin(nif, shape), desc))
        Select Case c
            Case Fo4GBufferTechnique.Slot42Cull.NoTexcoords : Return OcultaPor.LigaduraSinUv
            Case Fo4GBufferTechnique.Slot42Cull.NoTangents : Return OcultaPor.LigaduraSinTangentes
            Case Else : Return OcultaPor.Nada
        End Select
    End Function

    ''' <summary>Pto 3a: the visibility a NiVisController of <paramref name="obj"/>'s controller chain writes at the preview's rest (FO4
    ''' Update 0x141744FD0, vt 0x14268E038 slot 42: SetAppCulled(!value), bit 0 of [obj+0x108]; SSE 0x140F8A340, vt 0x141A5C0E0 slot 39:
    ''' bit 0 of [obj+0xF4] = !value, 0x140F8A407..426): True = shown (value &lt;&gt; 0), False = hidden (value 0); Nothing when no
    ''' controller of the chain writes (ControllerRestLaw.BoolAtRest). Several: the last of the chain wins (UpdateControllers 0x1416CF440,
    ''' DEDUCED as in ControllerRestLaw).
    ''' <para>WITH AN hkVis SLOT of the model's own graph (S8, SseOwnGraphLaw.SlotOf) the first that gives a value wins, Skyrim SE: (1) a controller its manager drives
    ''' (bit 5) whose NiBlendBoolInterpolator a running sequence gives a value; (2) the slot; (3) any other controller; (4) the file. Every frame the slot is written in the
    ''' task «TES animation» (0x1406E4F20 -&gt; 0x1402CD200 -&gt; 0x140BDE460) and the sequence after it, in «Cell animations» (0x1406E54D0 -&gt; 0x1402B9E10 -&gt;
    ''' 0x140F8A340); without a running sequence the interpolator writes nothing (0x140F72C6F). A controller of its own with cycle CLAMP writes once and the slot covers it;
    ''' one that repeats would write every frame and win: the corpus has none (ParityGate graph-rest [gr-sse] fails when one appears). Fallout 4: the order of its tasks is
    ''' not traced; a controller's value stays as it was and the slot decides where there is none.</para>
    ''' The chain is the object's own, the one its update walks (as MaterialAtRest reads the
    ''' property's); the controller's Target field is not read. A geometry Skyrim SE's loader built has no chain after the load
    ''' (NifContent.LoadedOwnChain, SseLoaderLaw.OwnChainAndExtraAfterLoad, V10 c): Nothing.</summary>
    Friend Function VisibleAtRest(nif As Nifcontent_Class_Manolo, obj As NiAVObject, isSse As Boolean, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As Boolean?
        If obj Is Nothing OrElse nif Is Nothing Then Return Nothing
        Return NifStaticState.De(nif).VisibleAtRest(obj, isSse, lectura)          ' propuesta_rendimiento_nif unit 2: once per NIF, object, game and reading
    End Function

    ''' <summary>NifStaticState's builder of VisibleAtRest: the law above, from the file, in <paramref name="lectura"/> (Always or Never: the seat resolves AsTheLaw).</summary>
    Friend Function VisibleAtRestOfFile(nif As Nifcontent_Class_Manolo, obj As NiAVObject, isSse As Boolean, lectura As SseOwnGraphLaw.GraphReading) As Boolean?
        If obj Is Nothing Then Return Nothing
        Dim r As Boolean? = Nothing, manejado As Boolean? = Nothing
        For Each c In nif.LoadedOwnChain(obj)
            Dim vc = TryCast(c, NiVisController)
            If vc Is Nothing Then Continue For
            Dim interp = nif.GetBlock(vc.Interpolator)
            Dim v = ControllerRestLaw.BoolAtRest(vc, interp, nif, isSse, lectura)
            If Not v.HasValue Then Continue For
            r = (v.Value <> 0)
            If (CInt(vc.Flags.Value) And &H20) <> 0 AndAlso TypeOf interp Is NiBlendBoolInterpolator Then manejado = r
        Next
        Dim ranura = SseOwnGraphLaw.SlotOf(nif, obj, isSse, lectura)
        If Not ranura.HasValue Then Return r
#If DEBUG Then
        ' ParityGate graph-rest's directed mutants: the rest a controller gives, as before S8; the slot over a running sequence
        If Fo4GBufferConstants.GateMutantOn("graph-rest-uses-controller") Then Return r
        If Fo4GBufferConstants.GateMutantOn("graph-rest-slot-over-sequence") Then manejado = Nothing
#End If
        Return If(isSse, If(manejado, ranura), If(r, ranura))
    End Function

    ''' <summary>The parents of <paramref name="obj"/>, from its direct parent to the root, by the engine's link (pre-S7 paso 9, rv-36 table A:
    ''' <see cref="NifLinkLaw"/>, the LAST NiNode that links each block, the chain Transform_Class.GetGlobalTransform walks since P9), one Link
    ''' per chain (rv-37). The cycle guard is not a threshold: a malformed NIF with a cycle of Children would hang the render.</summary>
    Friend Function ParentChain(nif As NifFile, obj As INiObject) As List(Of NiNode)
        Dim chain As New List(Of NiNode)
        Dim tree = NifLinkLaw.Arbol(nif)
        Dim p = NifLinkLaw.EngineParentNode(nif, tree, obj)
        While p IsNot Nothing AndAlso Not chain.Contains(p)
            chain.Add(p)
            p = NifLinkLaw.EngineParentNode(nif, tree, p)
        End While
        Return chain
    End Function

    ''' <summary>The world scale of <paramref name="chain"/>(0) - the direct parent of the object the chain is of (<see cref="ParentChain"/>);
    ''' 1 for an empty chain - in Single, each level the S of its class's UpdateWorldData from the root down (pre-S7 paso 9, F1-2:
    ''' <see cref="EngineCompositor.UpdateWorldOf"/> over a local with the drawn scale): no parent, the local's (the root: no product); SSE
    ''' bit 9 of the flags, the parent's; else operator*'s S of the NIF's game - FO4 <c>(L.s · P.s) + 0,0</c> (<c>0x140344966</c>, through
    ''' <c>0x1416C8CAD</c>), SSE <c>L.s · P.s</c> (<c>0x1403059B8..9CD</c>, through <c>0x140EEC042</c>; the per-frame product SSE
    ''' 0x140F0303C..0x140F03049). <paramref name="rootAbs"/> = the root is a converted Fallout 4 root, whose scale enters as |s| (andps
    ''' 0x14217CDC0..DCD, rev-16); <paramref name="origin"/> = where the chain starts (S5 F2 P1: a mounted root's scale is 1 or its
    ''' controllers', written after the load's |s|, so RootAbs gives False). The object's own scale is not here: before paso 9 a caller could
    ''' pass it as one more product; the callers that need a node's world scale pass the node in the chain.</summary>
    Friend Function WorldScale(nif As NifFile, chain As List(Of NiNode), rootAbs As Boolean, origin As GameAttachLaw.NifChainOrigin) As Single
        Dim sse = TracedEngine(nif)
        Dim w As Havok.Physics.NiTransformDelMotor? = Nothing
        For i = chain.Count - 1 To 0 Step -1
            Dim s = DrawnScaleOf(nif, chain(i), origin)
            Dim l = EngineCompositor.ConstructorWorld
            l.S = If(rootAbs AndAlso i = chain.Count - 1, Math.Abs(s), s)
            w = EngineCompositor.UpdateWorldOf(chain(i), l, w, sse)
        Next
        Return If(w.HasValue, w.Value.S, 1.0F)
    End Function

    ''' <summary>Ola 0c parte 2 (the connection): the scale <paramref name="o"/> is drawn with - what its NiTransformControllers write at
    ''' rest (NodeRestLayer.DrawnScale) - so the world scales and bounds of this module follow the drawn nodes. A NifFile that is not
    ''' the app's NIF content (no controller chain reader): the block's own.</summary>
    Private Function DrawnScaleOf(nif As NifFile, o As NiAVObject, origin As GameAttachLaw.NifChainOrigin) As Single
        Dim m = TryCast(nif, Nifcontent_Class_Manolo)
        Return If(m Is Nothing, o.Scale, NodeRestLayer.DrawnScale(o, m, origin))
    End Function

    ''' <summary>Ola 0c parte 2: the world <paramref name="o"/> is drawn with (NodeRestLayer.DrawnGlobal, from <paramref name="origin"/>).</summary>
    Private Function DrawnWorldOf(nif As Nifcontent_Class_Manolo, o As NiAVObject, origin As GameAttachLaw.NifChainOrigin) As Transform_Class
        Return NodeRestLayer.DrawnGlobal(o, nif, origin)
    End Function

    ''' <summary>S5 F2 P1: the biped's identity root (L1) - MountedRoot or MountedFadeRoot.</summary>
    Private Function IsMountedOrigin(origin As GameAttachLaw.NifChainOrigin) As Boolean
        Return origin = GameAttachLaw.NifChainOrigin.MountedRoot OrElse origin = GameAttachLaw.NifChainOrigin.MountedFadeRoot
    End Function

    ''' <summary>The root's scale enters WorldScale as |s|: a converted Fallout 4 root (ConvertedRoot, S5 F7c: loaded with 0x10) whose local
    ''' the biped did not replace (S5 F2 P1: not a mounted origin).</summary>
    Private Function RootAbs(chain As List(Of NiNode), isSse As Boolean, origin As GameAttachLaw.NifChainOrigin, rootLoad As RootLoad) As Boolean
        Return ConvertedRoot(chain, isSse, rootLoad) AndAlso Not IsMountedOrigin(origin)
    End Function

    ''' <summary>The depth-first walk of OnVisible from block <paramref name="root"/> (children 0..n-1: SSE 0x140EE2D10..D33, FO4
    ''' 0x1416BF910..930): each block with its parent's index (-1 for the root), in visit order. A block in <paramref name="visited"/> is
    ''' not visited again (a malformed cycle cannot hang). pre-S7 paso 9 (rv-36 C4): the children are the engine's slots (NifLinkLaw): a child
    ''' under two parents is walked under the last one, where the link left it. The walk of the registration
    ''' order (PreviewModel.NifWalkOrder).</summary>
    Friend Iterator Function WalkDepthFirst(nif As NifFile, root As Integer, visited As HashSet(Of Integer)) As IEnumerable(Of (Block As Integer, Parent As Integer))
        Dim stack As New Stack(Of (Block As Integer, Parent As Integer))
        Dim tree = NifLinkLaw.Arbol(nif)                                                         ' pre-S7 paso 9 (rv-36 C4): the engine's slots
        stack.Push((root, -1))
        Do While stack.Count > 0
            Dim e = stack.Pop()
            If Not visited.Add(e.Block) Then Continue Do
            Yield e
            Dim kids = NifLinkLaw.EngineChildIndices(nif, tree, nif.Blocks(e.Block))
            For j = kids.Count - 1 To 0 Step -1
                stack.Push((kids(j), e.Block))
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
    ''' parent's world scale (WorldScale's law, carried down; a converted root's scale as |s|, rev-16 - S5 F7c: only with <paramref name="rootLoad"/>
    ''' LoaderFlag10; a root loaded without 0x10 is walked as the node it is, a NiSwitchNode its active child). A block already visited is not
    ''' visited again (the cycle guard of a malformed NIF). pre-S7 paso 9 (rv-36 C6): the children are the engine's slots (NifLinkLaw), so a
    ''' block under two parents is walked under the last one, where the link left it.
    ''' HasUnclassified (rev-17): the walk met a NiAVObject that is neither a NiNode nor a BSTriShape (a particle system, a light...),
    ''' whose membership in the list is not classified.</summary>
    Friend Function FadeListGeometries(nif As NifFile, root As Integer, origin As GameAttachLaw.NifChainOrigin, rootLoad As RootLoad) As (Items As List(Of (Block As Integer, WsParent As Single)), HasUnclassified As Boolean)
        Dim out As New List(Of (Block As Integer, WsParent As Single))
        Dim unclassified = False
        Dim rootNode = TryCast(nif.Blocks(root), NiNode)
        Dim converted = rootNode IsNot Nothing AndAlso rootLoad = RootLoad.LoaderFlag10 AndAlso RootKindOf(rootNode) = RootKind.Converted AndAlso Not IsMountedOrigin(origin)
        Dim visited As New HashSet(Of Integer)
        Dim tree = NifLinkLaw.Arbol(nif)                                                         ' pre-S7 paso 9 (rv-36 C6): the engine's slots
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
            Dim ns = DrawnScaleOf(nif, n, origin)
            Dim ws As Single = e.WsParent * If(converted AndAlso e.Block = root, Math.Abs(ns), ns)
            Dim kids = NifLinkLaw.EngineChildIndices(nif, tree, n)
            Dim sw = TryCast(n, NiSwitchNode)
            If sw IsNot Nothing AndAlso Not (converted AndAlso e.Block = root) Then
                Dim activo = SwitchActiveChild(nif, sw)
                kids = If(activo.Kind = SwitchChild.Active, New List(Of Integer) From {activo.Block}, New List(Of Integer))
            End If
            For j = kids.Count - 1 To 0 Step -1
                stack.Push((kids(j), ws))
            Next
        Loop
        Return (out, unclassified)
    End Function

    ''' <summary>THE game whose laws apply to <paramref name="nif"/>, by the file (S6 F3.2, user decision P-r2-2 of 4-dec-2026, "Por archivo,
    ''' v83 = Skyrim"; the one owner): True Skyrim SE, False Fallout 4, Nothing any other (no law is applied). Skyrim SE: bsver 100 and bsver 83
    ''' (NiflySharp NiVersion.IsSK, 20.2.0.7 stream 83) - SkyrimSE.exe loads a NIF of stream 83 and converts its NiTriShape at the load
    ''' (BSModelDB's reader 0x140FC86E0 -&gt; 0x1410194E0 -&gt; 0x14101B9E0; the NiStream accepts streams 72..100, 0x140EE5E3C / 0x140EE5E54);
    ''' Fallout 4: bsver 130..139. Every law of the library that asks a NIF's game reads it here (NifSceneVisibility, GameAttachLaw,
    ''' NodeRestLayer, SkinningHelper.MountedSkin, RenderableMesh's layer readers, MaterialData's rest law) - and NPC Manager's worn piece, whose
    ''' load byte (IRenderableShape.EngineDynamicLoad) it decides (S6 audit r1 au-06: Public for that host).</summary>
    Public Function TracedEngine(nif As NifFile) As Boolean?
        Return TracedEngine(nif.Header?.Version)
    End Function

    ''' <summary><see cref="TracedEngine"/> of a file by the version its header declares.</summary>
    Friend Function TracedEngine(ver As NiVersion) As Boolean?
        If ver Is Nothing Then Return Nothing
        If ver.IsSSE() Then Return True
        If ver.IsFO4() Then Return False
        If ver.IsSK() Then
#If DEBUG Then
            ' ParityGate biped-fate-law [bsver83]'s directed mutant (S6 F3.2, rv-18): a NIF of bsver 83 taken as Fallout 4's (the wrong law
            ' left possible); it dies in [bsver83], which expects Skyrim SE's fate.
            If Fo4GBufferConstants.GateMutantOn("bf-bsver83-traced") Then Return False
#End If
            Return True
        End If
        Return Nothing
    End Function

    ''' <summary>S9 (user decisions of 26-dec-2026): THE QUESTION "is this piece's file the other game's?" for a frame of the game <paramref name="frameIsSse"/> -
    ''' the piece is drawn in no view and its one line says so (HelperShapeGate.OtherGameReason).
    ''' <list type="bullet">
    ''' <item>A Skyrim SE frame: its own are the streams its loader takes (72..100, SseLoaderLaw.InLoaderWindow 0x140EE5E3C / 0x140EE5E54) - of a BSTriShape, only stream
    ''' 100: NiflySharp reads the vertices of no other in that window.</item>
    ''' <item>A Fallout 4 frame: its own are the ones TracedEngine says are Fallout 4's. A stream-100 BSTriShape passes that game's load but its vertices are copied raw
    ''' (0x141818910) and POSITION read as four halves (0x14182323F..25F) where the file has three floats; a NiTriShape never registers (OnVisible
    ''' 0x1416C9110 = ret). No game traced: not Fallout 4's.</item>
    ''' </list>
    ''' <paramref name="shape"/> Nothing: the file alone.</summary>
    Friend Function NifOfOtherGame(nif As NifFile, shape As INiShape, frameIsSse As Boolean) As Boolean
        If nif Is Nothing Then Return False
#If DEBUG Then
        ' ShadowGate --other-game [og-image] and ParityGate other-game-law [ogl-table] directed mutant: no file is the other game's.
        If Fo4GBufferConstants.GateMutantOn("other-game-drawn") Then Return False
#End If
        If frameIsSse Then Return Not (SseLoaderLaw.InLoaderWindow(nif) AndAlso (nif.Header.Version.IsSSE() OrElse Not TypeOf shape Is BSTriShape))
        Dim juego = TracedEngine(nif)
        Return Not (juego.HasValue AndAlso Not juego.Value)
    End Function

    ''' <summary>S9: a piece of <paramref name="nif"/> is not of the actor's group (PreviewModel.FadeGroups: the centre and the sphere the actor fades by): the other
    ''' game's file that the frame's game does not load - Skyrim SE outside 72..100, Fallout 4 outside 72..130 -, a model that is not in the scene. Fallout 4 loads the
    ''' streams 83 and 100: they count, as in the game.</summary>
    Friend Function OutOfTheActorsGroup(nif As NifFile, frameIsSse As Boolean) As Boolean
        Return NifOfOtherGame(nif, Nothing, frameIsSse) AndAlso Not If(frameIsSse, SseLoaderLaw.InLoaderWindow(nif), SseLoaderLaw.InFallout4LoaderWindow(nif))
    End Function

    ''' <summary>C-NAN. <paramref name="chain"/> = padres de la forma, del padre directo a la raíz.</summary>
    Private Function BoundCull(nif As NifFile, shape As INiShape, chain As List(Of NiNode), origin As GameAttachLaw.NifChainOrigin, rootLoad As RootLoad,
                               sseDynamicLoad As Boolean?) As (Drawn As String, Undrawn As String, DrawnId As PreviewModel.FrameNoticeId, UndrawnId As PreviewModel.FrameNoticeId)
#If DEBUG Then
        If GateIgnoreBoundCull Then Return Nothing
#End If
        Dim engine = TracedEngine(nif)
        If Not engine.HasValue Then Return Nothing                           ' sólo los dos motores trazados
        Dim isSse = engine.Value
        ' Ola SSE S6 3.5b: la familia BSGeometry tras la carga del juego del NIF (EngineLoadedGeometry, con el byte [args+9] de esa carga;
        ' 0x140EFC150 / 0x1416D4EA0): un NiTriShape que Skyrim SE convierte se corta como el BSTriShape que es, con la esfera que le calculó.
        Dim vista = EngineLoadedGeometry.Of(TryCast(shape, NiAVObject), nif, sseDynamicLoad)
        If Not vista.HasValue Then Return Nothing
        ' Con skin el bound de mundo sale de los huesos, no de la esfera del modelo (SSE 0x140EFC870, FO4 0x1416D5502).
        If vista.Value.HasSkin Then Return Nothing
        If (vista.Value.Flags And &H800UI) <> 0UI Then Return Nothing                   ' SSE 0x140FEDA9A, FO4 0x1417E1C82
        If Not vista.Value.Sphere.HasValue Then Return Nothing                          ' la esfera cargada sin decidir (EngineLoadedGeometry)
        Dim nodeOrigin = GameAttachLaw.NodeChainOrigin(origin)
        Dim g = GeometryWorldRadius(nif, vista.Value, WorldScale(nif, chain, RootAbs(chain, isSse, nodeOrigin, rootLoad), nodeOrigin), origin)
        If BitConverter.SingleToInt32Bits(g.Radius) <> 0 Then Return Nothing           ' cmp dword ..., 0
        If g.NaNSphere Then Return WithIds(NoticeNaN(), PreviewModel.FrameNoticeId.BoundNaNShown, PreviewModel.FrameNoticeId.BoundNaNNotDrawn)
        If BitConverter.SingleToInt32Bits(vista.Value.Sphere.Value.Radius) = 0 Then
            Return WithIds(NoticeRadius0(isSse), PreviewModel.FrameNoticeId.BoundRadius0Shown, PreviewModel.FrameNoticeId.BoundRadius0NotDrawn)
        End If
        Return WithIds(NoticeScale0(isSse), PreviewModel.FrameNoticeId.ScaleZeroShown, PreviewModel.FrameNoticeId.ScaleZeroNotDrawn)
    End Function

    ''' <summary>C-NAN's world radius of a BSGeometry without skin (rev-10, the one owner for BoundCull and GeometryBound): model radius x
    ''' world scale (SSE 0x140EFCFDF, FO4 0x1416D5FD0), the world scale its parent's (<paramref name="wsParent"/>) x its own; the model
    ''' sphere as its game's LoadBinary keeps it (LoadedSphere).</summary>
    Private Function GeometryWorldRadius(nif As NifFile, vista As EngineLoadedGeometry.LoadedGeometry, wsParent As Single, origin As GameAttachLaw.NifChainOrigin) As (Radius As Single, NaNSphere As Boolean)
        ' Ola SSE S6 3.5b (rv-59): the model sphere is the loaded one (EngineLoadedGeometry: the load rule applied there, LoadedNaN = its NaN);
        ' the callers rule out a skin and an undecided sphere before.
        Return (vista.Sphere.Value.Radius * (wsParent * DrawnScaleOf(nif, vista.Obj, origin)), vista.LoadedNaN)
    End Function

    ''' <summary>THE SPHERE A GEOMETRY'S LoadBinary KEEPS FROM THE FILE - the one owner of the rule (probador S3 r2 H3: it was written twice, here
    ''' and in ExactGeometrySphere): Skyrim SE's BSGeometry::LoadBinary loads a sphere with NaN in any of its four floats as centre 0 radius 0
    ''' (_fdtest = 2, 0x140EFC18B..0x140EFC21A); Fallout 4's (0x1416D4EA0) keeps the file's (<paramref name="nanToZero"/> False). NaN = the
    ''' rule applied (the C-NAN notice). Ola SSE S6 3.5b (rv-59): for a BSGeometry only the view applies it (EngineLoadedGeometry, by the NIF's
    ''' game); its other callers are other classes, each with its own load - Fallout 4's particles (Fo4ParticleBound), SseParticleLeaf and
    ''' NiGeometryLeaf (the old geometry no loader converts).</summary>
    Friend Function LoadedSphere(c As Numerics.Vector3, radius As Single, nanToZero As Boolean) As (Center As Vector3, Radius As Single, NaN As Boolean)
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
        ''' returns A, B, or (rB + dist + rA) / 2 with |rB - rA| &lt; dist) or NaN when a NaN enters (Fallout 4: BoundKind.NaN): never the
        ''' bits 0.</summary>
        Positive
        ''' <summary>D-S5-25: a Fallout 4 sphere of the culling's reading with a NaN in its centre or its radius and a radius dword not 0
        ''' (Fo4CullBound): it enters a union (the dword filter 0x1416BF4C9..567) and MergeBound 0x1416E8350 carries it - every comparison
        ''' with a NaN fails, so the centre or the radius out is a NaN -, a fade node's list too when its radius is above 0 (comiss
        ''' 0x14217EED0..EF1); the plane test never passes it (NodeCullCause.PlaneNaN). Skyrim SE's LoadBinary loads a geometry's NaN as
        ''' radius 0 (LoadedSphere): its reading has none.</summary>
        NaN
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

    ''' <summary>D-S5-25: THE CULLING'S READING OF A FALLOUT 4 SPHERE <paramref name="s"/> (Frame False), the one seat of its leaves
    ''' (GeometryBound, OrderedBound, Fo4MultiBoundNodeBound, Fo4LightBound, NiGeometryLeaf): radius dword 0 - Exact (a union skips it and
    ''' Process cuts by it; its centre is not read); a NaN in the centre or the radius - NaN (BoundKind.NaN); a radius above 0 - Positive;
    ''' otherwise the exact sphere, with <paramref name="cause"/>.</summary>
    Private Function Fo4CullBound(s As EngineWorldBound.Sphere, cause As NodeCullCause) As NodeBound
        If BitConverter.SingleToInt32Bits(s.Radius) = 0 Then Return New NodeBound(BoundKind.Exact, s, cause)
        If SphereHasNaN(s) Then Return New NodeBound(BoundKind.NaN, s, cause)
        If s.Radius > 0.0F Then Return PositiveBound()
        Return New NodeBound(BoundKind.Exact, s, cause)
    End Function

    Private Function SphereHasNaN(s As EngineWorldBound.Sphere) As Boolean
        Return Single.IsNaN(s.Radius) OrElse Single.IsNaN(s.Center.X) OrElse Single.IsNaN(s.Center.Y) OrElse Single.IsNaN(s.Center.Z)
    End Function

    ''' <summary>D-S5-25: a cut of the node walk (NodeCull) - its two notices with their ids (WithIds) and its branch - and Past, the first cut
    ''' by a bound law (a radius 0, a NaN) the walk went past (a loose piece's, drawn with its notice: NodeCull's pastBoundCuts).</summary>
    Private Structure NodeCut
        Public Cull As (Drawn As String, Undrawn As String, DrawnId As PreviewModel.FrameNoticeId, UndrawnId As PreviewModel.FrameNoticeId)
        Public Cause As NodeCullCause
        Public Past As (Drawn As String, Undrawn As String, DrawnId As PreviewModel.FrameNoticeId, UndrawnId As PreviewModel.FrameNoticeId)
        Public ReadOnly Property Drawn As String
            Get
                Return Cull.Drawn
            End Get
        End Property
        Public ReadOnly Property Undrawn As String
            Get
                Return Cull.Undrawn
            End Get
        End Property
        Public Sub New(cull As (Drawn As String, Undrawn As String, DrawnId As PreviewModel.FrameNoticeId, UndrawnId As PreviewModel.FrameNoticeId), cause As NodeCullCause)
            Me.Cull = cull : Me.Cause = cause
        End Sub
    End Structure

    ''' <summary>Pto 14's cut of a node of radius 0, with its branch <paramref name="cause"/>.</summary>
    Private Function RadiusCut(isSse As Boolean, cause As NodeCullCause) As NodeCut
        Return New NodeCut(WithIds(NoticeNodeRadius0(isSse), PreviewModel.FrameNoticeId.NodeRadius0Shown, PreviewModel.FrameNoticeId.NodeRadius0NotDrawn), cause)
    End Function

    ''' <summary>D-S5-25: the plane test's NaN cut (NodeCullCause.PlaneNaN; NoticeFo4PlaneNaN).</summary>
    Private Function PlaneNaNCut(own As Boolean, viewDependent As Boolean) As NodeCut
        Return New NodeCut(WithIds(NoticeFo4PlaneNaN(own, viewDependent), PreviewModel.FrameNoticeId.Fo4PlaneNaNShown, PreviewModel.FrameNoticeId.Fo4PlaneNaNNotDrawn),
                           NodeCullCause.PlaneNaN)
    End Function

    ''' <summary>D-S5-25: the culling's reading of <paramref name="shape"/>'s own world sphere (BoundOf over the walk's memo, its parent's world
    ''' scale by WorldScale's law) is a NaN - Fallout 4 only (<paramref name="isSse"/> False).</summary>
    Private Function OwnSphereNaN(nif As Nifcontent_Class_Manolo, shape As NiAVObject, chain As List(Of NiNode), isSse As Boolean,
                                  origin As GameAttachLaw.NifChainOrigin, rootLoad As RootLoad, ctx As BoundContext) As Boolean
        If isSse OrElse shape Is Nothing OrElse chain.Count = 0 Then Return False
#If DEBUG Then
        ' ParityGate scene-visibility [loose] directed mutant (D-S5-25): the shape's own NaN not read (every NaN cut named a node's).
        If Fo4GBufferConstants.GateMutantOn("d25-own-nan-ignored") Then Return False
#End If
        Dim ws = WorldScale(nif, chain, RootAbs(chain, False, origin, rootLoad), origin)
        Return BoundOf(nif, shape, ws, chain(chain.Count - 1), False, ctx).Kind = BoundKind.NaN
    End Function

    ''' <summary>Pto 14: OnVisible (FO4 0x1416BF8C0 slot 57, SSE 0x140EE2CC0 slot 52; BSCullingProcess FO4 0x1417E1C60 the same) does not
    ''' walk the children of a node whose world radius is the bit pattern 0 (cmp dword) unless it has flag 0x800. <paramref name="chain"/>
    ''' = the shape's parents, direct parent first; walked from the root down, as OnVisible. A converted Fallout 4 root (rev-16) has no
    ''' 0x800 (its flags are bits 10 / 12 + 0xE) and its scale enters as |s| - S5 F7c: only with <paramref name="rootLoad"/> LoaderFlag10.</summary>
    ''' <para>S5 F7f (P-7d-4) / D-S5-25: <paramref name="fo4Process"/> (Fallout 4's BSCullingProcess walk; re_p7d4 2.1): at each object Process
    ''' 0x1417E1C60 - the radius dword 0 without bit 11 (above), then bit 11 passes untested, a mask without a plane passes, and the plane
    ''' test 0x1416E6840 never passes a NaN (NodeCullCause.PlaneNaN: a node whose bound is BoundKind.NaN; with <paramref name="walkShape"/>
    ''' the shape's own sphere last; the text names <paramref name="shape"/>'s own NaN, NoticeFo4PlaneNaN) - then its OnVisible: a
    ''' BSFadeNode-family node below the root in the steady frame without its file's bit 15 walks its own list, empty below the update's
    ''' depth 1 (NodeCullCause.NestedFadeEmpty, Fo4FadeNodeLaw.FileNodeOnVisible; re_p7d4 1); a NiSwitchNode walks only its active child
    ''' (NodeCullCause.SwitchInactive, SwitchActiveChild; the child after chain(0) is <paramref name="shape"/> with walkShape) - a
    ''' converted root is no switch any more (RootKindOf). D-S5-26: <paramref name="sseWalk"/> (Skyrim SE's culling walk, a Skyrim SE NIF):
    ''' the same switch law, NiSwitchNode::OnVisible 0x140EEE100 (only its child [+0x12C]). <paramref name="pastBoundCuts"/> (a loose piece's radius cuts drawn, D-S5-19 Q5,
    ''' and its NaN, D-S5-25): the first cut of radius 0 or NaN is kept in Past and the walk goes on to the cuts of an OnVisible, which
    ''' stand (a damage stage hidden at the load stands too, D-S3-4). <paramref name="ownChain"/>: the shape's whole chain when
    ''' <paramref name="chain"/> is part of it (the root alone of Fo4ListRootCut), for the shape's own sphere's world scale.</para>
    Private Function NodeCull(nif As Nifcontent_Class_Manolo, chain As List(Of NiNode), engine As Boolean?,
                              bounds As Dictionary(Of NiAVObject, NodeBound), origin As GameAttachLaw.NifChainOrigin, rootLoad As RootLoad,
                              sseDynamicLoad As Boolean?,
                              Optional fo4Process As Boolean = False, Optional shape As NiAVObject = Nothing, Optional walkShape As Boolean = False,
                              Optional pastBoundCuts As Boolean = False, Optional ownChain As List(Of NiNode) = Nothing,
                              Optional sseWalk As Boolean = False) As NodeCut
#If DEBUG Then
        If GateIgnoreBoundCull Then Return Nothing
#End If
        If Not engine.HasValue OrElse chain.Count = 0 Then Return Nothing
        Dim memo = If(bounds, New Dictionary(Of NiAVObject, NodeBound)(ReferenceEqualityComparer.Instance))
        Dim ctx As New BoundContext(False, memo, Nothing, origin, rootLoad, sseDynamicLoad)
        Dim root = chain(chain.Count - 1)
        Dim converted = RootAbs(chain, engine.Value, origin, rootLoad)
        Dim rootConverted = ConvertedRoot(chain, engine.Value, rootLoad)
        Dim fo4 = fo4Process AndAlso Not engine.Value
        Dim propia As Boolean? = Nothing
        Dim own = Function() As Boolean
                      If Not propia.HasValue Then propia = OwnSphereNaN(nif, shape, If(ownChain, chain), engine.Value, origin, rootLoad, ctx)
                      Return propia.Value
                  End Function
        ' D-S5-25: a node above passed the plane test with a sphere without NaN (it may have emptied the mask: NoticeFo4PlaneNaN)
        Dim planos = False
        Dim pasado As NodeCut = Nothing
        ' a cut of a bound law: it stands, or (pastBoundCuts) the first is kept and the walk goes on
        Dim corta = Function(c As NodeCut) As Boolean
                        If Not pastBoundCuts OrElse c.Cause = NodeCullCause.HiddenStage Then Return True
                        If pasado.Undrawn Is Nothing Then pasado = c
                        Return False
                    End Function
        Dim wsParent As Single = 1.0F
        For i = chain.Count - 1 To 0 Step -1
            Dim n = chain(i)
            Dim esRaizConvertida = converted AndAlso i = chain.Count - 1
            ' The 0x800 the node's update leaves: a fade node with a BSMultiBoundNode child (SseCullFlag800, Fo4CullFlag800); a converted
            ' Fallout 4 root has none of its file's (bits 10 / 12 + 0xE).
            Dim f800 = If(engine.Value, SseCullFlag800(nif, n), Fo4CullFlag800(nif, n, rootConverted AndAlso i = chain.Count - 1))
            If Not f800 Then
                Dim b = BoundOf(nif, n, wsParent, root, engine.Value, ctx)
                If b.Kind = BoundKind.Exact AndAlso BitConverter.SingleToInt32Bits(b.Sphere.Radius) = 0 Then
                    Dim rc = RadiusCut(engine.Value, b.Cause)
                    If corta(rc) Then
                        rc.Past = pasado.Cull
                        Return rc
                    End If
                ElseIf fo4 AndAlso b.Kind = BoundKind.NaN Then
                    Dim nc = PlaneNaNCut(own(), planos)
#If DEBUG Then
                    ' ParityGate scene-visibility [loose] directed mutant (D-S5-25): the mask's state not read (every NaN cut certain).
                    If Fo4GBufferConstants.GateMutantOn("d25-nan-view-certain") Then nc = PlaneNaNCut(own(), False)
#End If
                    If corta(nc) Then Return nc
                Else
                    planos = True
                End If
            End If
            If fo4 AndAlso i < chain.Count - 1 AndAlso IsGeometryListClass(n) Then
                Dim v = Fo4FadeNodeLaw.FileNodeOnVisible(n.Flags_ui, IsLeafAnimClass(n), 0.0F)
#If DEBUG Then
                ' ParityGate scene-visibility [p7d4-nested] directed mutant: the nested fade node walked as a NiNode (its empty list not read).
                If Fo4GBufferConstants.GateMutantOn("p7d4-nested-ninode") Then v.Visit.Path = Fo4FadeNodeLaw.Fo4OnVisiblePath.NiNodeWalk
#End If
                If v.Visit.Path <> Fo4FadeNodeLaw.Fo4OnVisiblePath.NiNodeWalk AndAlso v.Visit.Path <> Fo4FadeNodeLaw.Fo4OnVisiblePath.Type6Walk Then
                    Dim ne = New NodeCut(WithIds(NoticeFo4NestedFadeEmpty(), PreviewModel.FrameNoticeId.Fo4NestedFadeEmptyShown,
                                                 PreviewModel.FrameNoticeId.Fo4NestedFadeEmptyNotDrawn), NodeCullCause.NestedFadeEmpty)
                    ne.Past = pasado.Cull
                    Return ne
                End If
            End If
            Dim sw = TryCast(n, NiSwitchNode)
            Dim siguiente As NiAVObject = If(i > 0, chain(i - 1), If(walkShape, shape, Nothing))
            Dim sse = sseWalk AndAlso engine.Value
            Dim regla = (fo4 OrElse sse) AndAlso sw IsNot Nothing AndAlso siguiente IsNot Nothing AndAlso Not (rootConverted AndAlso i = chain.Count - 1)
#If DEBUG Then
            ' ParityGate scene-visibility [loose] directed mutants: NiSwitchNode::OnVisible walking every child - both games (D-S5-25), Skyrim
            ' SE's alone (D-S5-26).
            If Fo4GBufferConstants.GateMutantOn("d25-switch-all-walked") Then regla = False
            If sse AndAlso Fo4GBufferConstants.GateMutantOn("d26-sse-switch-all-walked") Then regla = False
#End If
            If regla AndAlso Not SwitchWalks(nif, sw, siguiente) Then
                Dim activo = SwitchActiveChild(nif, sw)
                Dim swi As Integer
                Dim arbolSw = NifLinkLaw.Arbol(nif)
                arbolSw.IndexOf(sw, swi)
                Dim total = arbolSw.Size(swi)                                      ' pre-S7 paso 9 (rv-36 C7): the linked array's size
                Dim sc = New NodeCut(WithIds(NoticeSwitchInactive(engine.Value, total - If(activo.Kind = SwitchChild.Active, 1, 0), total),
                                             PreviewModel.FrameNoticeId.SwitchInactiveShown, PreviewModel.FrameNoticeId.SwitchInactiveNotDrawn),
                                     NodeCullCause.SwitchInactive)
                sc.Past = pasado.Cull
                Return sc
            End If
            Dim ns = DrawnScaleOf(nif, n, origin)
            wsParent = wsParent * If(esRaizConvertida, Math.Abs(ns), ns)
        Next
        ' D-S5-25: the shape's own Process (its radius 0 is BoundCull's C-NAN): bit 11 passes untested, a NaN never passes the planes
        If fo4 AndAlso walkShape AndAlso shape IsNot Nothing AndAlso (shape.Flags_ui And &H800UI) = 0UI AndAlso own() Then
            Dim pc = PlaneNaNCut(True, planos)
#If DEBUG Then
            If Fo4GBufferConstants.GateMutantOn("d25-nan-view-certain") Then pc = PlaneNaNCut(True, False)
#End If
            If corta(pc) Then Return pc
        End If
        Dim r As NodeCut = Nothing
        r.Past = pasado.Cull
        Return r
    End Function

    ''' <summary>GATE (ParityGate sse-bound-table, Ola SSE S3): the pto 14 cut of <paramref name="shape"/> alone (NodeCull over its chain, a memo of
    ''' this call), whatever the earlier stages of Evaluate decide - the gate counts the shapes whose node cut a class table changes. In
    ''' Fallout 4 it is BSCullingProcess's law (Fo4CullPath.CullingProcess, 0x1417E1C60): the actor's list cuts no node by its radius (S5 F7d).</summary>
    Friend Function GateNodeCull(nif As Nifcontent_Class_Manolo, shape As INiShape, rootLoad As RootLoad) As (Cut As Boolean, Cause As NodeCullCause)
        ' pre-S7 paso 9, rev9-01: one Link for the shape's chain and its culling walk
        Using NifStaticState.Ambito(nif)
            Return GateNodeCullEnElAmbito(nif, shape, rootLoad)
        End Using
    End Function

    ''' <summary><see cref="GateNodeCull"/>'s body, inside the scope its wrapper opens (NifLinkLaw).</summary>
    Private Function GateNodeCullEnElAmbito(nif As Nifcontent_Class_Manolo, shape As INiShape, rootLoad As RootLoad) As (Cut As Boolean, Cause As NodeCullCause)
        If nif Is Nothing OrElse shape Is Nothing Then Return (False, NodeCullCause.None)
        ' S6 audit r1 au-05: the gate's NIFs are loose ones - the world's load of a loose NIF, byte [args+9] = 0 (TESBoundObject slot 71 0x140276430, 0x140276853; veredicto_V.md «cierre» 1)
        Dim nc = NodeCull(nif, ParentChain(nif, shape), TracedEngine(nif), Nothing, GameAttachLaw.NifChainOrigin.File, rootLoad, sseDynamicLoad:=False)
        Return (nc.Undrawn IsNot Nothing, nc.Cause)
    End Function

    ''' <summary>The world bound <paramref name="obj"/> gets from its class's update (pto 14 / pto 16), memoized for one evaluation.
    ''' <paramref name="wsParent"/> = its parent's world scale (WorldScale's law, carried down). Classes (resultado5 item 3: the 26 owners
    ''' of FO4 slot 51 0x1416BF480 and the ones that change slot 48; S5 F2.3 the census of the NiAVObject classes of nif.xml a 20.2.0.7 NIF
    ''' can hold against Fallout4.exe's vtables, out\s5f2\re\bounds_restantes.md 0): the geometry-list nodes (IsGeometryListClass) at the
    ''' root, and nested ones (NiNode's slot 48); NiSwitchNode (slot 51 0x1416CC370); BSMultiBoundNode (slot 48 0x1417E9BA0, slot 51
    ''' 0x1417E9A70: Fo4MultiBoundNodeBound); BSOrderedNode (0x1422450F0); the plain NiNode law (IsNiNodeLawClass); NiBillboardNode (NiNode's
    ''' slot 48 0x1416BEFE0); BSDamageStage (0x1417D4160, DamageStageHidden); BSMasterParticleSystem (0x141806EC0, MasterParticleBound); a
    ''' root the loader wraps (RootKind.Wrapped: NiBillboardNode, BSMultiBoundNode, BSMasterParticleSystem) with its own class's law; the
    ''' objects that are not nodes by Fo4LeafBound. Skyrim SE: its own table and recursion (SseBoundOf, over the same memo).
    ''' <para>S5 F2.3: <paramref name="ctx"/> = the reading (BoundContext): the culling's (Frame False: Positive / Exact / Unknown) or Fallout
    ''' 4's frame sphere (Frame True, Fo4FrameSphere: every bound exact or unknown - the same laws, with the sphere a Positive hides).</para></summary>
    Private Function BoundOf(nif As Nifcontent_Class_Manolo, obj As NiAVObject, wsParent As Single, root As NiNode, isSse As Boolean,
                             ctx As BoundContext) As NodeBound
        If isSse Then Return SseBoundOf(nif, obj, wsParent, ctx)
        Dim memo = ctx.Memo
        Dim known As NodeBound
        If memo.TryGetValue(obj, known) Then Return known
        memo(obj) = UnknownBound()                                          ' a malformed cycle reads as unknown
        Dim r As NodeBound
        Dim tri = TryCast(obj, BSTriShape)
        Dim node = TryCast(obj, NiNode)
        Dim nodeScale = If(node Is Nothing, 1.0F, DrawnScaleOf(nif, node, ctx.Origin))
        ' S5 F7c: the root's conversion / wrap is the load with 0x10's (ctx.RootLoad); loaded without it the root is a nested node of its
        ' class, below the actor's root (0x14217DFC0 at depth 2 or more: NiNode's slot 48, 0x14217E025).
        Dim flag10Root = node IsNot Nothing AndAlso node Is root AndAlso ctx.RootLoad = RootLoad.LoaderFlag10
#If DEBUG Then
        ' ParityGate root-load-law [rl-nested] directed mutant: a fade node root loaded without 0x10 still builds its list (depth 1).
        If node IsNot Nothing AndAlso node Is root AndAlso IsGeometryListClass(node) AndAlso Fo4GBufferConstants.GateMutantOn("root-load-nested-list") Then flag10Root = True
#End If
        Dim wrapped = flag10Root AndAlso RootKindOf(node) = RootKind.Wrapped
        ' S5 F7f (D-S5-19): a loose piece's root as its file (RootLoad.AsFile) is the depth-1 node of the update: a geometry-list root builds
        ' its own list (0x14217DFC0 at depth 1 -&gt; 0x14217EE50), any other class its own law below.
        Dim asFileListRoot = node IsNot Nothing AndAlso node Is root AndAlso ctx.RootLoad = RootLoad.AsFile AndAlso IsGeometryListClass(node)
#If DEBUG Then
        ' ParityGate root-load-law [rl-asfile] directed mutant: the loose fade node root nested (AsLoaded's law).
        If asFileListRoot AndAlso Fo4GBufferConstants.GateMutantOn("root-load-asfile-nested") Then asFileListRoot = False
#End If
#If DEBUG Then
        ' ParityGate ordered-group-key [og-sphere] directed mutant: a wrapped root unclassified, as before S5 F2.3.
        If wrapped AndAlso Fo4GBufferConstants.GateMutantOn("og-fo4-wrapped-root-unknown") Then
            memo(obj) = UnknownBound()
            Return UnknownBound()
        End If
#End If
        If tri IsNot Nothing Then
            ' the class decides Fallout 4's law (the file's: a Fallout 4 NIF converts nothing); Ola SSE S6 3.5b: the sphere the loaded one
            ' (EngineLoadedGeometry, by the NIF's game - a Skyrim SE NIF walked by Fallout 4's culler loads by Skyrim SE's rule, P-r2-2)
            r = If(ctx.Frame, Fo4GeometryFrameLeaf(nif, tri, wsParent, ctx),
                   GeometryBound(nif, EngineLoadedGeometry.Of(tri, nif, ctx.SseDynamicLoad).Value, wsParent, isSse, ctx.Origin))
        ElseIf node Is Nothing Then
            r = Fo4LeafBound(nif, obj, wsParent, ctx)
        ElseIf (flag10Root AndAlso Not wrapped) OrElse asFileListRoot Then
            ' The model loader 0x1417B39B0 with load flag 0x10 turns a root that is not a BSFadeNode into a BSFadeNode built from it
            ' (0x1417B3BB8..BD6, 0x14217C970, measured live); 0x14217DFC0 replaces its bound with its geometry list at the top-level
            ' update. Who sets flag 0x10 (byte [args+8]; S5 F7, impl\out\s5f7\re\p1_census_table.txt; S5 F7c, impl\scripts\s5f7c\c1_omod*.txt):
            ' a placed reference / actor - Clone3D 0x140456C10 from the base form's slot 46 (0x1404570BE..E4: 1 for every base class, 0 for
            ' TESObject and TESObjectARMA); the biped's worn ARMA 0x140359BA0 (0x14035A20B..22C), the FaceGen head / head parts (0x2A) and an
            ' NPC_'s OMOD chunk (0x14050B92D..94C, 0x140435111..123) clear it; the biped's weapon and its mods set it only for WEAP. No shape
            ' the app draws comes from a load with it (RootLoadOf; D-S5-10 the actor's piece, D-S5-19 the loose one): this branch is the law of an explicit
            ' LoaderFlag10. A wrapped root (rev-16: the old root stays as the child of a new node, 0x14217CC2D) is updated by its own class's
            ' slot 48: the branches below, as a root loaded without 0x10.
            r = FadeRootBound(nif, node, ctx)
        ElseIf IsGeometryListClass(node) Then
            ' S5 F2.3 (bounds_restantes.md 4): a geometry-list node below the root. Its slot 48 0x14217DFC0 counts the fade nodes of the
            ' update ([data+0x18] += 1, 0x14217DFCA..E025): only the first (depth 1, the root) builds its list; deeper ones run only
            ' NiNode's slot 48 0x1416BEFE0 (0x14217E025), the union in line with its bit 13.
#If DEBUG Then
            ' ParityGate ordered-group-key [og-sphere] directed mutant: a nested geometry-list node unclassified, as before S5 F2.3.
            If Fo4GBufferConstants.GateMutantOn("og-fo4-nested-list-unknown") Then
                r = UnknownBound()
            Else
                r = NiNodeBound(nif, node, wsParent * nodeScale, root, isSse, ctx)
            End If
#Else
            r = NiNodeBound(nif, node, wsParent * nodeScale, root, isSse, ctx)
#End If
        ElseIf node.GetType() Is GetType(NiSwitchNode) Then
            r = SwitchBound(nif, DirectCast(node, NiSwitchNode), wsParent * nodeScale, root, ctx)
        ElseIf node.GetType() Is GetType(BSMultiBoundNode) Then
            r = Fo4MultiBoundNodeBound(nif, DirectCast(node, BSMultiBoundNode), wsParent * nodeScale, root, ctx)
        ElseIf node.GetType() Is GetType(BSOrderedNode) Then
            r = OrderedBound(nif, DirectCast(node, BSOrderedNode), wsParent * nodeScale, root, ctx)
        ElseIf IsNiNodeLawClass(node) Then
            r = NiNodeBound(nif, node, wsParent * nodeScale, root, isSse, ctx)
        ElseIf node.GetType() Is GetType(NiBillboardNode) Then
            ' S5 F2.3: NiBillboardNode (vt 0x1424DB2A0) keeps NiNode's slot 48 0x1416BEFE0, the union in line (children's slot 48 at
            ' 0x1416BF0AC / 0x1416BF13C, MergeBound 0x1416E8350), which never calls slot 51; its own slot 51 0x1416DBA50 (the sphere
            ' re-centred on the world translation) is only reached by an update that starts below it (UpdateUpwardPass, slot 66
            ' 0x1416BF440), not by the frame's from the root (re\fo4_particle_bound.md 6). Its slot 52 0x1416DBAE0 builds the children's
            ' world (the camera turn is its OnVisible's): the leaves are the drawn ones, as Skyrim SE's NiBillboardNode (SseClassTable).
#If DEBUG Then
            ' ParityGate ordered-group-key [og-sphere] directed mutant: NiBillboardNode unclassified, as before S5 F2.3.
            If Fo4GBufferConstants.GateMutantOn("og-fo4-billboard-unknown") Then
                r = UnknownBound()
            Else
                r = NiNodeBound(nif, node, wsParent * nodeScale, root, isSse, ctx)
            End If
#Else
            r = NiNodeBound(nif, node, wsParent * nodeScale, root, isSse, ctx)
#End If
        ElseIf node.GetType() Is GetType(BSDamageStage) Then
            ' S5 F2.3 (bounds_restantes.md 6): vt 0x14269E4F8, slot 48 0x1417D4160 - with bit 0 of [+0x108] `ret` (the constructor's
            ' (0, 0, 0, 0)), else NiNode's 0x1416BEFE0; its LoadBinary is BSRangeNode's 0x1417D35D0 (DamageStageHidden). Skyrim SE's law.
            r = If(DamageStageHidden(node, False), ZeroBound(NodeCullCause.HiddenStage), NiNodeBound(nif, node, wsParent * nodeScale, root, isSse, ctx))
        ElseIf node.GetType() Is GetType(BSMasterParticleSystem) Then
            r = MasterParticleBound(nif, node, wsParent * nodeScale, root, False, ctx)
        Else
            ' A NiNode class outside the census of bounds_restantes.md 0 (BSFaceGenNiNode is not in nif.xml: NiflySharp never builds it).
            r = UnknownBound()
        End If
        memo(obj) = r
        Return r
    End Function

    ''' <summary>S5 F2.3 (out\s5f2\re\bounds_restantes.md, re\fo4_particle_bound.md): the per-frame bound of a Fallout 4 object that is neither
    ''' a node nor a BSTriShape.
    ''' <list type="bullet">
    ''' <item>NiMeshParticleSystem (vt 0x142695930): slot 51 0x14177F900 = BSGeometry's 0x1416D54A0, then the copy of its meshes node's
    ''' world sphere [[+0x160]+0xB0]+0xB0..+0xBC (0x14177F909..F948); that node's sphere is written only by its slot 48 from
    ''' NiPSysMeshUpdateModifier 0x141783AB0 (0x141783C68), the simulation - without it the constructor's (0, 0, 0, 0) (MeshParticlesIdle).
    ''' Skyrim SE's law is the same (s5\s5_re.md 5 item 2): SseBoundOf's MeshParticleSystem row (S5 F5.1), in both readings.</item>
    ''' <item>NiParticleSystem and its subclass BSStripParticleSystem (Fallout 4 vt 0x142696248: LoadBinary 0x141780B30 = jmp 0x141775D40, ctor
    ''' 0x141776BD0, slots 48 / 51 / 52 NiParticleSystem's, br\fo4_br_vts.txt): Fo4ParticleBound.</item>
    ''' <item>The culling's reading of these classes stays unclassified (coordinator 19-nov): its claim is what the game draws, the preview
    ''' does not simulate (P6), and in the game the simulation - the system's update 0x141776420 (writes [+0x120] at 0x1417764AE /
    ''' 0x141776588), the bound modifier 0x141789FB0, the mesh update modifier 0x141783AB0 - writes the sphere of the live particles; the
    ''' file's would read "Fallout 4 does not draw it" for a system the game draws.</item>
    ''' <item>NiParticles alone (vt 0x142686E08; slots 48 / 51 / 52 BSGeometry's, LoadBinary 0x1416DAB40 -&gt; 0x1416D4EA0: BSTriShape's law)
    ''' is left undecided: NiflySharp's nif.xml reads a NiParticles that is no NiParticleSystem with the old NiGeometry layout (Data, Skin
    ''' Instance, Material Data; nif.xml 3863-3871, onlyT / excludeT) while the exe reads BSGeometry's (NiBound, three links, vertex desc),
    ''' so the app does not hold the sphere the engine loads (0 blocks in either corpus, br\census_fo4.txt / census_sse.txt). NiParticleMeshes
    ''' is nif.xml's until 10.0.1.0: NiflySharp never builds it from a 20.2.0.7 NIF.</item>
    ''' <item>The legacy NiGeometry family (NiTriShape, NiTriStrips, BSSegmentedTriShape, BSLODTriShape): NiGeometryLeaf.</item>
    ''' <item>The lights (NiPointLight, NiSpotLight, NiAmbientLight, NiDirectionalLight): Fo4LightBound.</item>
    ''' <item>NiCamera: CameraBound.</item>
    ''' </list></summary>
    Private Function Fo4LeafBound(nif As Nifcontent_Class_Manolo, obj As NiAVObject, wsParent As Single, ctx As BoundContext) As NodeBound
        If TypeOf obj Is NiMeshParticleSystem Then
#If DEBUG Then
            ' ParityGate ordered-group-key [og-sphere] directed mutant: the mesh particle system taken as a NiParticleSystem (its file sphere).
            If ctx.Frame AndAlso Fo4GBufferConstants.GateMutantOn("og-fo4-meshps-as-particles") Then Return Fo4ParticleBound(nif, DirectCast(obj, NiParticleSystem), wsParent, ctx)
#End If
            Return If(ctx.Frame, ZeroBound(NodeCullCause.MeshParticlesIdle), UnknownBound())
        End If
        If TypeOf obj Is NiParticleSystem Then
            Dim clase = True
#If DEBUG Then
            ' ParityGate ordered-group-key [og-sphere] directed mutant: only the exact class NiParticleSystem, as before S5 F2.3.
            If Fo4GBufferConstants.GateMutantOn("og-fo4-strip-exact-class") Then clase = obj.GetType() Is GetType(NiParticleSystem)
#End If
            Return If(ctx.Frame AndAlso clase, Fo4ParticleBound(nif, DirectCast(obj, NiParticleSystem), wsParent, ctx), UnknownBound())
        End If
        If TypeOf obj Is NiParticles Then Return UnknownBound()
        If TypeOf obj Is NiGeometry Then
#If DEBUG Then
            ' ParityGate ordered-group-key [og-sphere] directed mutant: the legacy NiGeometry family unclassified, as before S5 F2.3.
            If Fo4GBufferConstants.GateMutantOn("og-fo4-nigeometry-unknown") Then Return UnknownBound()
#End If
            Return NiGeometryLeaf(nif, DirectCast(obj, NiGeometry), wsParent, ctx, fo4:=True)
        End If
        If TypeOf obj Is NiLight Then Return Fo4LightBound(nif, DirectCast(obj, NiLight), ctx)
        If TypeOf obj Is NiCamera Then
#If DEBUG Then
            ' ParityGate ordered-group-key [og-sphere] directed mutant: NiCamera unclassified, as before S5 F2.3.
            If Fo4GBufferConstants.GateMutantOn("og-fo4-camera-unknown") Then Return UnknownBound()
#End If
            Return CameraBound(nif, obj, ctx.Origin)
        End If
        Return UnknownBound()
    End Function

    ''' <summary>S5 F2.3 (out\s5f2\re\bounds_restantes.md 1): a Fallout 4 light. NiLight (vt 0x142686890; NiPointLight 0x142685940, NiAmbientLight
    ''' 0x1426892F8, NiDirectionalLight 0x142687888, NiSpotLight 0x14268A438) keeps NiAVObject's slot 48 0x1416C8830, which runs the
    ''' controllers (0x1416C8869) before its slot 51 0x1416D9C20 (the four classes'). The radius: [+0x138] = the Specular Color's red
    ''' (LoadBinary 0x1416D9860: Specular -&gt; +0x138..+0x140), unless a NiLightRadiusController (vt 0x142691ED0, slot 42 0x14175C410) writes
    ''' its interpolated value v to [+0x138], [+0x13C], [+0x140] (0x14175C503..C50B) - its value at rest (ControllerRestLaw.FloatAtRest, as
    ''' the material reads its controllers); several: the last of the chain wins, a controller that writes nothing leaves the earlier value.
    ''' Slot 51 with [+0x15C] &lt;= 0 (comiss / jae 0x1416D9C33..9C70): centre = the world translation +0xA0..+0xA8, radius = [+0x138]
    ''' without the world scale (0x1416D9DAE..9DD2); NaN kept. [+0x15C] is -1.0 from the ctor 0x1416D9AD0 (0x1416D9BE0), LoadBinary
    ''' 0x1416D9860 does not write it and the clone 0x1416D97A0 copies it (0x1416D97B5..9847): every state the preview builds (load, clone,
    ''' update) takes this branch. The other one (centre R (+0x150..+0x158) s + t, radius not written, 0x1416D9C76..9DAC) needs a writer
    ''' outside the NIF's load and update (br\fo4_store_15c.txt: 155 functions not classified one by one); rule 13 - it changes nothing the
    ''' app reads: in the installed corpus a light is the only member keeping off the bits 0 the union of nodes with no geometry under them
    ''' (220 of 221 lights; the other one's ancestors all have another member, br\lights_rule13.txt), so no drawn shape's cut depends on its
    ''' radius, and the one light under a BSOrderedNode is in a group with no alpha member the preview takes (the census: 0 undecided spheres).</summary>
    Private Function Fo4LightBound(nif As Nifcontent_Class_Manolo, light As NiLight, ctx As BoundContext) As NodeBound
#If DEBUG Then
        ' ParityGate ordered-group-key [og-sphere] directed mutant: the light unclassified, as before S5 F2.3.
        If Fo4GBufferConstants.GateMutantOn("og-fo4-light-unknown") Then Return UnknownBound()
#End If
        Dim radio As Single = light.SpecularColor.R
        Dim controlador = True
#If DEBUG Then
        ' ParityGate ordered-group-key [og-sphere] directed mutant: the NiLightRadiusController not read (the file's Specular always).
        If Fo4GBufferConstants.GateMutantOn("og-fo4-light-controller-ignored") Then controlador = False
#End If
        If controlador Then
            For Each c In nif.CadenaDeControllers(light.Controller)
                Dim rc = TryCast(c, NiLightRadiusController)
                If rc Is Nothing Then Continue For
                Dim v = ControllerRestLaw.FloatAtRest(rc, nif.GetBlock(rc.Interpolator), nif)
                If v.HasValue Then radio = v.Value
            Next
        End If
        Dim s As New EngineWorldBound.Sphere(DrawnWorldTranslation(nif, light, ctx.Origin), radio)
        If Not ctx.Frame Then Return Fo4CullBound(s, NodeCullCause.ChildrenRadius0)
        Return New NodeBound(BoundKind.Exact, s, NodeCullCause.ChildrenRadius0)
    End Function

    ''' <summary>A camera's per-frame bound, the one seat of the two games: the centre = the world translation and the constructor's radius 0 -
    ''' Skyrim SE slot 47 0x140EF1950; Fallout 4 (vt 0x142685E80, out\s5f2\re\bounds_restantes.md 5) slot 51 0x1416D2A50 writes the centre
    ''' (0x1416D2A50..2A6E) and leaves the radius the ctor 0x1416D0A30 wrote through NiAVObject's (0x1416C9264..9272); slot 52 0x1416D2A20
    ''' (the frustum, 0x1416D25D0) and LoadBinary 0x1416D0370 do not touch +0xB0..+0xBC.</summary>
    Private Function CameraBound(nif As Nifcontent_Class_Manolo, cam As NiAVObject, origin As GameAttachLaw.NifChainOrigin) As NodeBound
        Return New NodeBound(BoundKind.Exact, New EngineWorldBound.Sphere(DrawnWorldTranslation(nif, cam, origin), 0.0F), NodeCullCause.ChildrenRadius0)
    End Function

    ''' <summary>The bit 0 a BSDamageStage's update tests, the one seat of the two games (SSE 0x140FE0040, FO4 slot 48 0x1417D4160: `ret`
    ''' when set, also its slots 49 0x1417D4180 and 50 0x1417D41A0): the bit the range node's SetCurrent wrote at the load (SSE
    ''' 0x140FDD838..865, FO4 0x1417D38E8..390B: NodeHiddenAtLoad), before the controllers' update - not the rest layer's visibility
    ''' (VisibleAtRest). The constructor's sphere it leaves (radius 0, NodeCullCause.HiddenStage) cuts the stage's shapes by pto 14 also with
    ''' the checkbox "Render hidden shapes" on: D-S3-4, the user's decision of 13-nov-2026 for Skyrim SE, extended to Fallout 4 by the user's
    ''' decision of 19-nov-2026 (one rule for the two games: a composite view does not draw them and lists them, a piece view draws them and
    ''' lists them; ShadowGate --scene-visibility [anc], SceneVisAncCut).</summary>
    Private Function DamageStageHidden(node As NiNode, isSse As Boolean) As Boolean
        Dim hidden = NodeHiddenAtLoad(node)
#If DEBUG Then
        ' Directed mutants: a hidden damage stage updated as a plain node - ParityGate sse-bound-table / sse-fade-node (Skyrim SE),
        ' ordered-group-key [og-sphere] (Fallout 4).
        If Fo4GBufferConstants.GateMutantOn(If(isSse, "sse-damage-stage-unhidden", "og-fo4-damage-stage-unhidden")) Then hidden = False
#End If
        Return hidden
    End Function

    ''' <summary>S5 F2.3 (out\s5f2\re\bounds_restantes.md 3; slots disassembled again in this step): Fallout 4's BSMultiBoundNode (vt 0x1426A07E0).
    ''' Slot 48 0x1417E9BA0: with the multibound [+0x140], its data [mb+0x18] and the update flag bit 3 clear, the data's slot 49 (+0x188)
    ''' with the inverse of the node's world before the update (0x1417E9BE4..9C91); NiNode's slot 48 0x1416BEFE0 (0x1417E9CA5); the data's
    ''' slot 49 with the new world +0x70 (0x1417E9CC7..9CD8); its slot 51 0x1417E9A70 (0x1417E9CE4): with the data `jmp [data+0x170]`, the
    ''' data's slot 46 over +0xB0 (the union replaced, MultiBoundShape.Fo4Sphere); without it radius 0 and the union of the children of
    ''' radius dword != 0 WITHOUT the bit 13 test (0x1417E9AA4..9B85). Then its parent's bit 11 (Fo4CullFlag800). The inverse of the world
    ''' before the first update is the ctor's identity (NiAVObject 0x1416C91F0): the data is placed once by the world (bounds_restantes.md 3,
    ''' "estado estable"); a later frame takes it back by the inverse and out by the same world. Rule 13: all 14 BSMultiBoundNode with data
    ''' of the Fallout 4 corpus have an identity local transform under an identity parent (br\details_fo4.txt), and none is under a
    ''' BSOrderedNode - the culling reads only whether the radius is the bits 0, which the placement does not change.</summary>
    Private Function Fo4MultiBoundNodeBound(nif As Nifcontent_Class_Manolo, n As BSMultiBoundNode, wsNode As Single, root As NiNode, ctx As BoundContext) As NodeBound
        Dim mb = nif.GetBlock(n.MultiBound)
        Dim data = If(mb Is Nothing, Nothing, nif.GetBlock(mb.Data))
        If data Is Nothing Then
            Dim bit13 = False
#If DEBUG Then
            ' ParityGate ordered-group-key [og-sphere] directed mutant: slot 51 without data with NiNode's bit 13 test, as before S5 F2.3.
            bit13 = Fo4GBufferConstants.GateMutantOn("og-fo4-multibound-nodata-bit13")
#End If
            Return NiNodeBound(nif, n, wsNode, root, False, ctx, testBit13:=bit13)
        End If
#If DEBUG Then
        ' ParityGate ordered-group-key [og-sphere] directed mutant: the multibound's data unclassified, as before S5 F2.3.
        If Fo4GBufferConstants.GateMutantOn("og-fo4-multibound-unknown") Then Return UnknownBound()
#End If
        Dim shape = MultiBoundShape.FromFile(data)
        If shape Is Nothing Then Return UnknownBound()                      ' a BSMultiBoundData class NiflySharp does not build
        Dim s = shape.Fo4Sphere(DrawnWorldOf(nif, n, ctx.Origin), wsNode)
        If Not ctx.Frame Then Return Fo4CullBound(s, NodeCullCause.MultiBound)
        Return New NodeBound(BoundKind.Exact, s, NodeCullCause.MultiBound)
    End Function

    ''' <summary>S5 F2.3: the flag 0x800 the culling reads on a Fallout 4 node (OnVisible 0x1416BF8C0, BSCullingProcess 0x1417E1C82): the file's -
    ''' none on a converted root (<paramref name="converted"/>: bits 10 / 12 + 0xE, 0x14217CA10..A5F) - except on a fade node whose geometry
    ''' list is built, whose every BSMultiBoundNode child's slot 48 rewrites it: parent [+0x28] with bit 14 of [+0x108] (the list built,
    ''' 0x14217ED3E) and AsFadeNode (vt +0x30 0x14043FEC0: BSFadeNode, BSLeafAnimNode, BSTreeNode, and the BSFadeNode a converted root
    ''' becomes) -&gt; bit 11 = (Culling Mode [+0x148] == 1) (bts / btr / cmovne 0x1417E9CEA..9D37), in child order (the last such child
    ''' wins). The list is built by the depth-1 fade node of the update, the root (<paramref name="isRoot"/>; 0x14217DFC0), at the first frame
    ''' after its children: from the second frame on - the steady frame the preview draws. With mode 1 the parent's radius is written 1.0
    ''' (0x1417E9D40) and lost when the root rebuilds its sphere from the list after its children (0x14217EE50 writes radius 0 at
    ''' 0x14217EE60). A nested fade node: its bit 14 at the first update is the clone's (BSFadeNode CreateClone 0x14217C790 ors 0x20004000,
    ''' 0x14217C83B; the biped 0x14035A3BE and the reference path 0x140458A70 clone) - the file's when not cloned (NiAVObject LoadBinary
    ''' keeps bits 0..23, 0x1416C823D..8254) -, so its BSMultiBoundNode children write its bit 11 in that update (0x1417E9CEA..9D37) before
    ''' the root's list build clears its bit 14 (visitor 0x14217F51F): the same steady 0x800 as the root's (S5 F7, re_huecos.md 3). S5 F7c: so the
    ''' rule holds for every geometry-list node, the depth-1 one and a nested one - also a fade node root loaded without 0x10, which hangs
    ''' nested under the actor's root (D-S5-10) - and for a converted root (<paramref name="convertedRoot"/>: the new BSFadeNode
    ''' takes the old root's children). 0 nested fade nodes in the Fallout 4 corpus (bounds_restantes.md 4).</summary>
    Private Function Fo4CullFlag800(nif As Nifcontent_Class_Manolo, n As NiNode, convertedRoot As Boolean) As Boolean
        Dim f = Not convertedRoot AndAlso (n.Flags_ui And &H800UI) <> 0UI
        If Not (convertedRoot OrElse IsGeometryListClass(n)) Then Return f
#If DEBUG Then
        ' ParityGate ordered-group-key [og-cull] directed mutant: the BSMultiBoundNode children's bit 11 not written, as before S5 F2.3.
        If Fo4GBufferConstants.GateMutantOn("og-fo4-multibound-parent-800") Then Return f
#End If
        Return MultiBoundChildrenFlag800(nif, n, f)
    End Function

    ''' <summary>The bit 11 a fade node's BSMultiBoundNode children leave it, the one walk of the two games (SseCullFlag800, Fo4CullFlag800):
    ''' each such child in child order writes (its Culling Mode == 1) (SSE 0x140FF333D..34F, FO4 0x1417E9D22..9D37); <paramref name="f"/> when
    ''' it has none.</summary>
    Private Function MultiBoundChildrenFlag800(nif As Nifcontent_Class_Manolo, n As NiNode, f As Boolean) As Boolean
        ' pre-S7 paso 9 (rv-36 C8): the children the engine holds (NifLinkLaw)
        For Each k In NifLinkLaw.EngineChildIndices(nif, NifLinkLaw.Arbol(nif), n)
            Dim mbn = TryCast(nif.Blocks(k), BSMultiBoundNode)
            If mbn IsNot Nothing Then f = CullingModeAllPass(mbn)
        Next
        Return f
    End Function

    ''' <summary>S5 F2.3: Fallout 4's NiParticleSystem (vt 0x142694D90; re\fo4_particle_bound.md) in the frame without simulation (decision
    ''' P6: StartAnimations postponed, the system's update 0x141776420 and its bound modifier 0x141789FB0 - the only writers of the model
    ''' sphere besides the ctor, the load and the clone - never run). Slot 48 0x1417768F0: 0x141776E50 writes the world - with World Space
    ''' ([+0x19E], LoadBinary 0x141775D83; ctor 1, 0x141776C3A) rotation identity, translation 0, scale [parent+0xAC] x [+0x6C]
    ''' (0x141776EBD..ECA); without it parent o local (0x1416D5A00 -&gt; 0x1416C8AC0, as DrawnWorldOf) - then slot 51 0x1416D54A0 (via
    ''' 0x1416D52E0 -&gt; 0x1416C8830; slot 52 is ret, 0x141776AF0): with a skin ([+0x140], LinkObject 0x1416D4F10) the bones' sphere
    ''' (0x1416D7D50; nothing decided without a drawn mesh; only the frame's reading calls this, BoundOf), else 0x1416D5EF0 over the model
    ''' sphere [+0x120] = the file's Bounding Sphere as LoadBinary 0x1416D4EA0 keeps it (NaN kept): centre R c s + t, radius r s. Bit 13
    ''' needs a radius already not 0 to keep the bound (0x1416D54F2..4FC); the ctor's is 0 (0x1416C9234..9272), so the first frame computes
    ''' this. A collision object's world ([+0x100], 0x1416C8AF0) is not modelled: the drawn world, as every Fallout 4 geometry here.</summary>
    Private Function Fo4ParticleBound(nif As Nifcontent_Class_Manolo, ps As NiParticleSystem, wsParent As Single, ctx As BoundContext) As NodeBound
        Dim skin = TryCast(ParticleSkinField.GetValue(ps), INiRef)
        If skin IsNot Nothing AndAlso Not skin.IsEmpty() Then Return UnknownBound()
        Dim b = DirectCast(ParticleBoundField.GetValue(ps), NiflySharp.Structs.NiBound)
        ' pre-S7 paso 9 (F1-2, P9): the world 0x141776E50 writes (World Space: R the identity, t = 0, s = the parent's world scale x the
        ' local's) is the system's drawn world itself - EngineCompositor.UpdateWorldOf, the one seat, reached through DrawnWorldOf since
        ' Transform_Class.GetGlobalTransform is the engine's - so 0x1416D5EF0 over the model sphere is ExactGeometrySphere with or without
        ' World Space (the inline copy of that world before paso 9 is gone; its mutant og-fo4-particle-placed lives in the seat).
        Dim s = LoadedSphere(b.Center, b.Radius, nanToZero:=False)                    ' its LoadBinary 0x1416D4EA0 keeps the file's
        Return ExactGeometrySphere(nif, ps, s.Center, s.Radius, wsParent, ctx.Origin)
    End Function

    ''' <summary>Fallout 4's NIF classes that keep NiNode's UpdateDownwardPass and its UpdateWorldBound (slot 51 0x1416BF480; resultado5
    ''' item 3): NiNode, BSValueNode, BSRangeNode, BSBlastNode, BSDebrisNode. BSDamageStage, BSMasterParticleSystem and BSFaceGenNiNode
    ''' have their own slot 48 (BoundOf: DamageStageHidden, MasterParticleBound; BSFaceGenNiNode is not in nif.xml, NiflySharp never builds
    ''' it).</summary>
    Private Function IsNiNodeLawClass(node As NiNode) As Boolean
        Dim t = node.GetType()
        Return t Is GetType(NiNode) OrElse t Is GetType(BSValueNode) OrElse t Is GetType(BSRangeNode) OrElse
               t Is GetType(BSBlastNode) OrElse t Is GetType(BSDebrisNode)
    End Function

    ''' <summary>The NIF classes whose slot 48 is 0x14217DFC0 (resultado5 item 3: BSFadeNode, BSLeafAnimNode, BSTreeNode; RootFacade is
    ''' not a NIF class): their bound is their geometry list's (0x14217EE50).</summary>
    Friend Function IsGeometryListClass(node As NiNode) As Boolean
        Dim t = node.GetType()
        Return t Is GetType(BSFadeNode) OrElse t Is GetType(BSLeafAnimNode) OrElse t Is GetType(BSTreeNode)
    End Function

    ''' <summary>NiNode::UpdateWorldBound (FO4 0x1416BF480 slot 51, SSE 0x140EE2920 slot 47, resultado5 item 1): with flag bit 13 (0x2000)
    ''' it does not touch the bound (0x1416BF48F..495), which keeps the constructor's - radius 0.0 (NiAVObject ctor 0x1416C91F0 -&gt;
    ''' initializer 0x1416E7B00, 0x1416E7B59..B64; Skyrim SE's is SseNodeUnion's, F0.2); otherwise radius 0
    ''' (0x1416BF4A5), the first child whose world radius dword is not 0 copied whole (0x1416BF4C9..50D) and every later child whose
    ''' radius dword is not 0 merged in child-index order (0x1416BF550..567; MergeBound: FO4 0x1416E8350, SSE 0x140EFECA0 at
    ''' 0x140EE2A07). The filter is a dword compare: only +0.0 is left out; -0.0, negatives and NaN enter. A child of radius &gt; 0 keeps
    ''' the union off the bits 0 whatever follows (IsPositive). In the frame's reading (S5 F2.3) there is no Positive: the union of the
    ''' exact children in that order, unknown when a child is. <paramref name="testBit13"/> False: the same union without the bit 13 test
    ''' (Fallout 4's BSMultiBoundNode slot 51 0x1417E9A70 without data, 0x1417E9AA4..9B85).</summary>
    Private Function NiNodeBound(nif As Nifcontent_Class_Manolo, node As NiNode, wsNode As Single, root As NiNode, isSse As Boolean,
                                 ctx As BoundContext, Optional testBit13 As Boolean = True) As NodeBound
        If testBit13 AndAlso (node.Flags_ui And &H2000UI) <> 0UI Then Return ZeroBound(NodeCullCause.Bit13)
        If node.Children Is Nothing Then Return ZeroBound(NodeCullCause.ChildrenRadius0)
        Dim exact As New List(Of EngineWorldBound.Sphere)
        Dim unknown = False, positive = False
        Dim nan As NodeBound? = Nothing
        ' pre-S7 paso 9 (rv-36 C9): the union over the children the engine holds (NifLinkLaw)
        For Each k In NifLinkLaw.EngineChildIndices(nif, NifLinkLaw.Arbol(nif), node)
            Dim child = TryCast(nif.Blocks(k), NiAVObject)
            If child Is Nothing Then Continue For
            Dim b = BoundOf(nif, child, wsNode, root, isSse, ctx)
            If b.Kind = BoundKind.NaN Then
#If DEBUG Then
                ' ParityGate scene-visibility [loose] directed mutant (D-S5-25): the NaN of a child left out of the union (read as a radius above 0).
                If Fo4GBufferConstants.GateMutantOn("d25-union-nan-dropped") Then positive = True : Continue For
#End If
                If Not nan.HasValue Then nan = b
                Continue For
            End If
            If Not ctx.Frame AndAlso IsPositive(b) Then positive = True : Continue For
            If b.Kind = BoundKind.Unknown Then unknown = True : Continue For
            If BitConverter.SingleToInt32Bits(b.Sphere.Radius) <> 0 Then exact.Add(b.Sphere)
        Next
        ' D-S5-25: a NaN that entered stays whatever else enters (MergeBound 0x1416E8350 with a NaN in gives a NaN out), before a radius above 0
        If nan.HasValue Then Return New NodeBound(BoundKind.NaN, nan.Value.Sphere, NodeCullCause.ChildrenRadius0)
        If positive Then Return PositiveBound()
        If unknown Then Return UnknownBound()
        If exact.Count = 0 Then Return ZeroBound(NodeCullCause.ChildrenRadius0)
        Dim acc = exact(0)
        For i = 1 To exact.Count - 1
            acc = EngineWorldBound.MergeBound(acc, exact(i))
        Next
        Return New NodeBound(BoundKind.Exact, acc, NodeCullCause.ChildrenRadius0)
    End Function

    ''' <summary>NiSwitchNode of Fallout 4 (vt 0x142685710; slot 51 0x1416CC370, the bound; slot 48 0x1416CBF20, the update), both by the Switch Node Flags
    ''' word [+0x140] (the file's, LoadBinary 0x1416CB720; the loader's OR 2 at 0x1416CB781 leaves bit 0 as the file has it):
    ''' <list type="bullet">
    ''' <item>without bit 0 (test byte ptr [rcx + 0x140], 1 / je: slot 51 0x1416CC370..377 -&gt; jmp 0x1416BF480, slot 48 0x1416CBF68..F77 -&gt; jmp 0x1416BEFE0):
    ''' NiNode's, the union of every child (NiNodeBound, with its bit-13 test: 0x1416BF48F..495 is inside 0x1416BF480) - D-S5-27 (1);</item>
    ''' <item>with bit 0, the active child ([+0x144] = Index read signed, SwitchActiveChild): its bound copied, centre and radius (0x1416CC395..3CD;
    ''' 0x1416CC00E..03A);</item>
    ''' <item>with bit 0 and an index below 0 (mov eax, [rcx + 0x144] / test eax, eax / js 0x1416CC3CE: 0x1416CC379..381) or a null child (test r8, r8 / je
    ''' 0x1416CC3CE: 0x1416CC390..393): radius 0 (0x1416CC3CE mov dword ptr [rcx + 0xBC], 0; the centre stays the constructor's) - D-S5-27 (2);</item>
    ''' <item>with bit 0 and an index at or past the children: the engine reads past the array with no bounds check (0x1416CC385..38C) - not traced.</item>
    ''' </list>
    ''' D-S5-27 (user decision 27-nov-2026, shadows v3 F1): the corpus has 63 switches, all with bit 0 and none in (2) (the writer's trace:
    ''' D:\WinTmp\rc\olasse\s456\impl\out\s5lote\i12\re\d_fo4_bound.txt, d_fo4_slot51_tail.txt); ParityGate fo4-switch-bound tests both branches on
    ''' synthetic NIFs.</summary>
    Private Function SwitchBound(nif As Nifcontent_Class_Manolo, sw As NiSwitchNode, wsNode As Single, root As NiNode,
                                 ctx As BoundContext) As NodeBound
        Dim soloActivo = (CInt(sw.SwitchNodeFlags) And 1) <> 0
#If DEBUG Then
        ' ParityGate fo4-switch-bound [no-bit0] directed mutant (D-S5-27 (1)): bit 0 ignored, the active child always.
        If Fo4GBufferConstants.GateMutantOn("switch-no-bit0-active-child") Then soloActivo = True
#End If
        If Not soloActivo Then Return NiNodeBound(nif, sw, wsNode, root, False, ctx)
        Dim activo = SwitchActiveChild(nif, sw)
        If activo.Kind = SwitchChild.PastChildren Then Return UnknownBound()
        Dim child = If(activo.Kind = SwitchChild.Active, TryCast(nif.GetBlock(activo.Block), NiAVObject), Nothing)
        If child Is Nothing Then
#If DEBUG Then
            ' ParityGate fo4-switch-bound [no-child] directed mutant (D-S5-27 (2)): no active child read as not traced, as before D-S5-27.
            If Fo4GBufferConstants.GateMutantOn("switch-bit0-invalid-child-unknown") Then Return UnknownBound()
#End If
            Return ZeroBound(NodeCullCause.ActiveChild)
        End If
        Dim b = BoundOf(nif, child, wsNode, root, False, ctx)
        If b.Kind <> BoundKind.Exact Then Return b
        Return New NodeBound(BoundKind.Exact, b.Sphere, NodeCullCause.ActiveChild)
    End Function

    ''' <summary>BSOrderedNode (slot 48 0x1422450F0 = NiNode's UpdateDownwardPass + 0x142245150, resultado5 item 3): with flag bit 13 and
    ''' [+0x150] (the NIF's Static Bound) not 0, the bound is its static bound (+0x140..14C, the NIF's Alpha Sort Bound) in world space -
    ''' the centre rotated and translated, the radius x the world scale (0x142245154..2BD); otherwise NiNode's. In the frame's reading
    ''' (S5 F2.3) the placed static sphere whatever its radius.</summary>
    Private Function OrderedBound(nif As Nifcontent_Class_Manolo, o As BSOrderedNode, wsNode As Single, root As NiNode,
                                  ctx As BoundContext) As NodeBound
        If (o.Flags_ui And &H2000UI) = 0UI OrElse o.StaticBound.RawValue = 0UI Then Return NiNodeBound(nif, o, wsNode, root, False, ctx)
        Dim sb = o.AlphaSortBound
        Dim wr As Single = sb.W * wsNode
        Dim placed = EngineWorldBound.Place(DrawnWorldOf(nif, o, ctx.Origin), New EngineWorldBound.Sphere(New Vector3(sb.X, sb.Y, sb.Z), sb.W))
        Dim s As New EngineWorldBound.Sphere(placed.Center, wr)
        If Not ctx.Frame Then Return Fo4CullBound(s, NodeCullCause.StaticBound)
        Return New NodeBound(BoundKind.Exact, s, NodeCullCause.StaticBound)
    End Function

    ''' <summary>The root geometry-list node's bound (FO4 slot 48 0x14217DFC0 at the top-level update -&gt; 0x14217EE50 =
    ''' EngineWorldBound.FadeNodeBound, resultado5 item 2): radius &gt; 0 when a geometry of its list (FadeListGeometries) has a world
    ''' radius &gt; 0 (comiss, 0x14217EED0..EF1; the first copied, the rest merged: the union stays &gt; 0), else radius 0 - unknown when
    ''' the walk met an unclassified object and no geometry is &gt; 0 (rev-17). In the frame's reading (S5 F2.3): FadeNodeBound over the
    ''' list's frame spheres (Fo4GeometryFrameLeaf), unknown when one of them or an unclassified object is, or when none has a radius &gt; 0
    ''' (0x14217EE60 writes the radius 0; the centre it leaves is not read here).</summary>
    Private Function FadeRootBound(nif As Nifcontent_Class_Manolo, root As NiNode, ctx As BoundContext) As NodeBound
        Dim rootIndex As Integer
        If Not NifLinkLaw.Arbol(nif).IndexOf(root, rootIndex) Then Return UnknownBound()
        Dim lista = FadeListGeometries(nif, rootIndex, ctx.Origin, ctx.RootLoad)
        If ctx.Frame Then
            If lista.HasUnclassified Then Return UnknownBound()
            Dim esferas As New List(Of EngineWorldBound.Sphere)
            For Each g In lista.Items
                Dim e = Fo4GeometryFrameLeaf(nif, DirectCast(nif.Blocks(g.Block), BSTriShape), g.WsParent, ctx)
                If e.Kind <> BoundKind.Exact Then Return UnknownBound()
                esferas.Add(e.Sphere)
            Next
            ' none of radius > 0: 0x14217EE60 writes the radius 0 and the centre this module has not read - nothing is decided
            Dim u = EngineWorldBound.FadeNodeBound(esferas)
            Return If(u.HasValue, New NodeBound(BoundKind.Exact, u.Value, NodeCullCause.RootList), UnknownBound())
        End If
        Dim positivo = False
        For Each g In lista.Items
            Dim geo = DirectCast(nif.Blocks(g.Block), BSTriShape)
            ' False: the culler that walks the list is Fallout 4's (rv-58: the literal stays here, not in the view); the load, the NIF's
            Dim b = GeometryBound(nif, EngineLoadedGeometry.Of(geo, nif, ctx.SseDynamicLoad).Value, g.WsParent, False, ctx.Origin)
            ' D-S5-25: the comiss radius &gt; 0 (0x14217EED0..EF1) lets a NaN centre in, which MergeBound carries; a NaN radius stays out
            If b.Kind = BoundKind.NaN AndAlso b.Sphere.Radius > 0.0F Then Return New NodeBound(BoundKind.NaN, b.Sphere, NodeCullCause.RootList)
            If IsPositive(b) Then positivo = True
        Next
        If positivo Then Return PositiveBound()
        If lista.HasUnclassified Then Return UnknownBound()
        Return ZeroBound(NodeCullCause.RootList)
    End Function

    ''' <summary>A BSGeometry's world bound: skinned - Positive (from the bones); otherwise radius = model radius x world scale (C-NAN:
    ''' 0x140EFCFDF / 0x1416D5FD0), a Skyrim SE sphere with NaN loaded as centre 0 radius 0 (0x140EFC18B..0x140EFC21A); a radius &gt; 0 is
    ''' Positive, any other the exact sphere placed by its world (SSE 0x140EFC810 -&gt; 0x140EFCF20, FO4 0x1416D54A0 -&gt; 0x1416D5EF0).
    ''' <para>Ola SSE S6 3.5b (rv-52, rv-58, rv-59): <paramref name="vista"/> = the geometry as the NIF's game loaded it (EngineLoadedGeometry: a
    ''' Skyrim SE sphere with NaN already centre 0 radius 0; a converted shape's computed sphere); <paramref name="cullerIsSse"/> = the game of
    ''' the culler that walks it (the literals False of the fade list, True of SseGeometryLeaf): it decides only how the culler reads a NaN
    ''' sphere (Fallout 4's, Fo4CullBound, D-S5-25), not the load. An undecided loaded sphere: nothing decided.</para></summary>
    Private Function GeometryBound(nif As Nifcontent_Class_Manolo, vista As EngineLoadedGeometry.LoadedGeometry, wsParent As Single, cullerIsSse As Boolean,
                                   origin As GameAttachLaw.NifChainOrigin) As NodeBound
        If vista.HasSkin Then Return PositiveBound()
        If Not vista.Sphere.HasValue Then Return UnknownBound()
        Dim g = GeometryWorldRadius(nif, vista, wsParent, origin)
        Dim b = vista.Sphere.Value
        ' D-S5-25: Fallout 4's LoadBinary keeps the file's NaN (0x1416D4EA0): its culling's reading carries it (Fo4CullBound)
        Dim fo4NaN = Not cullerIsSse AndAlso (Single.IsNaN(g.Radius) OrElse Single.IsNaN(b.Center.X) OrElse Single.IsNaN(b.Center.Y) OrElse Single.IsNaN(b.Center.Z))
        If g.Radius > 0.0F AndAlso Not fo4NaN Then Return PositiveBound()
        Dim placed = EngineWorldBound.Place(DrawnWorldOf(nif, vista.Obj, origin), New EngineWorldBound.Sphere(b.Center, 0.0F))
        Dim s As New EngineWorldBound.Sphere(placed.Center, g.Radius)
        If fo4NaN Then Return Fo4CullBound(s, NodeCullCause.None)
        Return New NodeBound(BoundKind.Exact, s)
    End Function

    ''' <summary>S5 F2.3: a Fallout 4 BSGeometry in the frame's reading (Fo4FrameSphere): the sphere of the drawn mesh (the context's MeshLeaf:
    ''' RenderableMesh.FrameSphereOrVertexBox - EngineWorldBound.WorldSphere, 0x1416D54A0 / 0x1416D7D50), else without skin the NIF sphere
    ''' as Fallout 4's LoadBinary keeps it (0x1416D4EA0: NaN kept) placed by its drawn world, the radius x the world scale (0x1416D5EF0 /
    ''' 0x1416D5FD0); with a skin and no drawn mesh nothing is decided (its bound comes from the bones).</summary>
    Private Function Fo4GeometryFrameLeaf(nif As Nifcontent_Class_Manolo, tri As BSTriShape, wsParent As Single, ctx As BoundContext) As NodeBound
        If ctx.MeshLeaf IsNot Nothing Then
            Dim m = ctx.MeshLeaf(tri)
            If m.HasValue Then Return New NodeBound(BoundKind.Exact, m.Value)
        End If
        If EngineSkinLaw.HasSkin(nif, tri) Then Return UnknownBound()   ' EngineSkinLaw.HasSkin, the one test of the engine's skin (skin sin huesos rev-skin-01)
        ' Ola SSE S6 3.5b: the sphere as the NIF's game loaded it (EngineLoadedGeometry; a Fallout 4 NIF keeps the file's NaN, the cross case
        ' loads by Skyrim SE's rule, P-r2-2)
        Dim vista = EngineLoadedGeometry.Of(tri, nif, ctx.SseDynamicLoad).Value
        Return ExactGeometrySphere(nif, vista.Obj, vista.Sphere.Value.Center, vista.Sphere.Value.Radius, wsParent, ctx.Origin)
    End Function

    ''' <summary>S5 F2.3: THE FRAME'S SPHERE of a Fallout 4 object <paramref name="obj"/> (the world bound its slot 48 leaves this frame: the
    ''' class laws of BoundOf in the frame's reading - NiNode's union 0x1416BF480, BSOrderedNode's static bound 0x142245150, NiSwitchNode's
    ''' active child 0x1416CC370, the root's geometry list 0x14217EE50, the geometry's 0x1416D54A0 / 0x1416D7D50); <paramref name="meshLeaf"/>
    ''' = the sphere of a geometry the preview draws. The object's parent world scale by WorldScale's law (a converted root's |s|, rev-16).
    ''' Nothing when an object the law cannot bound is in the way (BoundOf, Fo4LeafBound: a skinned geometry or particle system the preview
    ''' does not draw, a NiSwitchNode index past its children, NiParticles alone).</summary>
    Friend Function Fo4FrameSphere(nif As Nifcontent_Class_Manolo, obj As NiAVObject, meshLeaf As Func(Of NiAVObject, EngineWorldBound.Sphere?),
                                   origin As GameAttachLaw.NifChainOrigin, rootLoad As RootLoad) As EngineWorldBound.Sphere?
        If nif Is Nothing OrElse obj Is Nothing Then Return Nothing
        Dim ctx As New BoundContext(True, Nothing, meshLeaf, origin, rootLoad, sseDynamicLoad:=Nothing)       ' Fallout 4: no Skyrim SE load byte (au-05)
        Using NifStaticState.Ambito(nif)                                                             ' pre-S7 paso 9: one Link for the walk (rv-37)
            ' pre-S7 paso 9 (rv-36 table A): the engine's chain of obj (ParentChain: its direct parent first)
            Dim chain = ParentChain(nif, obj)
            Dim root As NiNode
            Dim ws As Single = 1.0F
            If chain.Count = 0 Then
                root = TryCast(obj, NiNode)
            Else
                root = chain(chain.Count - 1)
                ws = WorldScale(nif, chain, RootAbs(chain, False, origin, rootLoad), origin)
            End If
            Dim b = BoundOf(nif, obj, ws, root, False, ctx)
            If b.Kind <> BoundKind.Exact Then Return Nothing
            Return b.Sphere
        End Using
    End Function

    ''' <summary>S5 F2.3 (P-3 / D-S5-4): THE BSOrderedNode WHOSE GROUP <paramref name="shape"/> BELONGS TO in the game <paramref name="isSse"/>
    ''' names, or Nothing.
    ''' <list type="bullet">
    ''' <item>Skyrim SE: the nearest - each BSOrderedNode takes its own index (lock xadd [proc+0x301F0], 0x141570700..712) and passes it to
    ''' NiNode::OnVisible as r8d, which hands it to every child (0x140EE2D20); the geometry is queued with it (0x140FEDFE1..E03B) into its
    ''' ordered list (0x140FEE50C..590), and the list's group is the BSOrderedNode 0x141570780 finds walking up from the geometry by the
    ''' exact class (GetRTTI, 0x14157079E..7AA).</item>
    ''' <item>Fallout 4: the outermost - the node's OnVisible 0x142245050 opens a group only when no other is open (the TLS count +0x1564,
    ''' 0x14222157B..58C), the inner ones registering into the open one (0x1422214EF..50D); a root the model loader converts
    ''' (RootKindOf = Converted: a new BSFadeNode, 0x1417B3BB8..BD6; S5 F7c: only a load with 0x10, ConvertedRoot - a root loaded without it,
    ''' RootLoadOf of the shape's declared load, stays the BSOrderedNode it is) is no BSOrderedNode in the game; a shape the biped's skinned
    ''' attach keeps hangs outside its NIF.</item>
    ''' </list>
    ''' S5 F2 P1: a shape the biped's skinned attach keeps, in both games (GameAttachLaw.ChainOriginOf = Remounted: Fallout 4 0x14035EEA3,
    ''' Skyrim SE S6c 0x14021D851), has none of its NIF's nodes as its ancestor. Otherwise the chain is the file's nodes (ParentChain).</summary>
    Friend Function OrderedGroupNodeOf(shape As IRenderableShape, isSse As Boolean) As BSOrderedNode
        ' pre-S7 paso 9, rev9-01: one Link for the shape's chain
        Using NifStaticState.Ambito(shape?.NifContent)
            Return OrderedGroupNodeOfEnElAmbito(shape, isSse)
        End Using
    End Function

    ''' <summary><see cref="OrderedGroupNodeOf"/>'s body, inside the scope its wrapper opens (NifLinkLaw).</summary>
    Private Function OrderedGroupNodeOfEnElAmbito(shape As IRenderableShape, isSse As Boolean) As BSOrderedNode
        Dim nif = shape?.NifContent
        Dim ns = TryCast(shape?.NifShape, NiAVObject)
        If nif Is Nothing OrElse ns Is Nothing Then Return Nothing
        If GameAttachLaw.ChainOriginOf(shape) = GameAttachLaw.NifChainOrigin.Remounted Then Return Nothing
        Dim chain = ParentChain(nif, ns)
        If isSse Then
            For Each n In chain
                If n.GetType() Is GetType(BSOrderedNode) Then Return DirectCast(n, BSOrderedNode)
            Next
            Return Nothing
        End If
        Dim converted = ConvertedRoot(chain, False, GameAttachLaw.RootLoadOf(shape))
#If DEBUG Then
        ' ParityGate ordered-group-key [og-node] directed mutant: Fallout 4 grouping under the nearest node, as Skyrim SE.
        If Fo4GBufferConstants.GateMutantOn("og-fo4-nearest") Then
            For Each n In chain
                If n.GetType() Is GetType(BSOrderedNode) Then Return DirectCast(n, BSOrderedNode)
            Next
            Return Nothing
        End If
#End If
        For i = chain.Count - 1 To 0 Step -1
            If converted AndAlso i = chain.Count - 1 Then Continue For
            If chain(i).GetType() Is GetType(BSOrderedNode) Then Return DirectCast(chain(i), BSOrderedNode)
        Next
        Return Nothing
    End Function

    ''' <summary>S5 F2.3: the frame's sphere of <paramref name="obj"/> in the game <paramref name="isSse"/> names (SseFrameSphere / Fo4FrameSphere).</summary>
    Friend Function FrameSphere(nif As Nifcontent_Class_Manolo, obj As NiAVObject, meshLeaf As Func(Of NiAVObject, EngineWorldBound.Sphere?), isSse As Boolean,
                                origin As GameAttachLaw.NifChainOrigin, rootLoad As RootLoad, sseDynamicLoad As Boolean?) As EngineWorldBound.Sphere?
        Return If(isSse, SseFrameSphere(nif, obj, meshLeaf, origin, sseDynamicLoad), Fo4FrameSphere(nif, obj, meshLeaf, origin, rootLoad))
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
        ''' (0x140F9E97E..9B8). That object IS built - the file's NiMeshPSysData (its link [+0x158], stream 100: 0x140F051BB..1DD; the
        ''' meshes node [datos+0xA8], LinkObject 0x140FA30F0, 0x140FA3108..3122), a NiNode without children and without a parent - and its
        ''' sphere is written only by its own bound update, which only the simulation's mesh modifier calls; its slot 48 0x140F9E8D0 copies the
        ''' system's world transform to the node and runs the node's UpdateWorldData (0x140F9E95F -&gt; 0x140EEBF40: transform only). Without a
        ''' simulation (the preview does not simulate, P6) the node's sphere is its constructor's (0, 0, 0, 0) (0x140EE10B0), every frame:
        ''' ZeroBound with NodeCullCause.MeshParticlesIdle, in both readings (Ola SSE S5 F5.1, s5\s5_re.md 5 item 2; the user's decision «En
        ''' S5» of 15-nov-2026 on the reviewer's rev-11, s3\diseno\s3_decisiones_usuario.md). ParityGate sse-bound-table [nmps]
        ''' (fxdragoncrashfurrow01.nif, mutant nmps-unknown).</summary>
        MeshParticleSystem
        ''' <summary>0x140EE0B30 NiAVObject (lights, cameras): its slot 47 - lights 0x140EE1320 `ret` (the constructor's sphere), cameras
        ''' 0x140EF1950 (the centre = the world translation, the constructor's radius 0).</summary>
        AVObject
        ''' <summary>Ola SSE S6 3.5b (P-V-1): an object Skyrim SE's model loader took out of its node (SseLoaderLaw.LoadedForm.RemovedFromItsNode,
        ''' SetAt(i, null) 0x14101BB89..B94): no object - its parent's walks read the null child (SseNodeUnion, SwitchActiveChild); asked on its
        ''' own, nothing is decided. Not a row of SseClassTable: SseClassOf gives it. Last of the enum so the members before it keep their values.</summary>
        RemovedByLoader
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

    ''' <summary>The row of <paramref name="obj"/>'s class (SseClassTable) AFTER SKYRIM SE'S MODEL LOADER (Ola SSE S6 3.5b, rv-45 / rv-53, adenda
    ''' V10): a geometry the loader built (SseLoaderLaw.LoaderBuiltGeometry: a converted NiTriShape / BSLODTriShape / BSSegmentedTriShape, an
    ''' emitter's NiTriStrips rebuilt) is a BSTriShape, a BSDynamicTriShape or a BSSubIndexTriShape - the Geometry row (V10 d); an object the
    ''' loader took out of its node is no object (SseUpdateLaw.RemovedByLoader); any other its file's class; NotInCensus for a class the exe
    ''' does not have. It requires <paramref name="nif"/> (rv-53: no sentinel): Nothing throws.</summary>
    Friend Function SseClassOf(obj As NiAVObject, nif As NifFile) As SseClassRow
        If nif Is Nothing Then Throw New ArgumentNullException(NameOf(nif))
        Dim r As SseClassRow
        If obj Is Nothing Then Return New SseClassRow(SseUpdateLaw.NotInCensus, 0UL, 0UL, False)
        Select Case SseLoaderLaw.LoadedFormOf(obj, nif)
            Case SseLoaderLaw.LoadedForm.Converted, SseLoaderLaw.LoadedForm.EmitterMeshRebuilt, SseLoaderLaw.LoadedForm.UndefinedIndices
                Return SseClassTable("BSTriShape")
            Case SseLoaderLaw.LoadedForm.RemovedFromItsNode
                Return New SseClassRow(SseUpdateLaw.RemovedByLoader, 0UL, 0UL, False)
        End Select
        If SseClassTable.TryGetValue(obj.GetType().Name, r) Then Return r
        Return New SseClassRow(SseUpdateLaw.NotInCensus, 0UL, 0UL, False)
    End Function

    ''' <summary>THE ONE TEST "is a fade node" of Skyrim SE: the slot 5 of the class (AsFadeNode, vt +0x28) returns the object only in
    ''' BSFadeNode, BSLeafAnimNode, BSTreeNode (0x1414E7290; the other 58 classes 0x1401B4CA0 = xor eax, eax: F0.1). The same set as the
    ''' "derives from BSFadeNode" test of the skinned-attach dispatcher (0x14021CEA2..EAB, NiRTTI 0x1433D3C88): the three classes that
    ''' derive from BSFadeNode in the census' hierarchy. Readers: SkinningHelper.SseMountsSkin, the refraction's fade node of a loose NIF
    ''' and of an actor (PreviewModel.FadeNodes, D-S3-3).</summary>
    Friend Function SseAsFadeNode(obj As NiAVObject) As Boolean
        ' Ola SSE S6 3.5b (rv-53): the AsFadeNode column by the file's class, not through SseClassOf - the loader converts no node
        ' (0x14101BA44..BA81: a child whose vt+0x18 is not null is walked, never converted; V10 e), and for a geometry the rows before and
        ' after the conversion (NiGeometry, Geometry) both have AsFadeNode False.
        Dim r As SseClassRow
        Return obj IsNot Nothing AndAlso SseClassTable.TryGetValue(obj.GetType().Name, r) AndAlso r.AsFadeNode
    End Function

    ''' <summary>What a Skyrim SE bound evaluation reads (one recursion, the leaf as the parameter): <see cref="Frame"/> = False is the
    ''' culling's reading (Positive / Exact / Unknown: a radius above 0 is all the cut needs), True the frame's sphere (the refraction
    ''' fade's centre) with <see cref="MeshLeaf"/> giving the sphere of a geometry the preview draws (Nothing: computed from the NIF).</summary>
    Friend NotInheritable Class BoundContext
        Friend ReadOnly Frame As Boolean
        Friend ReadOnly Memo As Dictionary(Of NiAVObject, NodeBound)
        Friend ReadOnly MeshLeaf As Func(Of NiAVObject, EngineWorldBound.Sphere?)
        ''' <summary>S5 F2 P1: where the NIF's node chain starts (GameAttachLaw.NodeChainOrigin of its shapes): the drawn worlds and scales
        ''' of the walk read it (L1).</summary>
        Friend ReadOnly Origin As GameAttachLaw.NifChainOrigin
        ''' <summary>S5 F7c: how the loader left the NIF's root (RootLoadOf): Fallout 4's BoundOf converts / wraps it only with LoaderFlag10;
        ''' Skyrim SE converts no root and does not read it.</summary>
        Friend ReadOnly RootLoad As RootLoad
        ''' <summary>Ola SSE S6 3.5b (adenda V10): the byte [args+9] Skyrim SE's model loader loaded the NIF with (GameAttachLaw.SseDynamicLoadOf;
        ''' a loose NIF, the world's 0): the load of every geometry the walk reads through EngineLoadedGeometry.</summary>
        Friend ReadOnly SseDynamicLoad As Boolean?
        Friend Sub New(frame As Boolean, memo As Dictionary(Of NiAVObject, NodeBound), meshLeaf As Func(Of NiAVObject, EngineWorldBound.Sphere?),
                       origin As GameAttachLaw.NifChainOrigin, rootLoad As RootLoad, sseDynamicLoad As Boolean?)
            Me.Frame = frame
            Me.Memo = If(memo, New Dictionary(Of NiAVObject, NodeBound)(ReferenceEqualityComparer.Instance))
            Me.MeshLeaf = meshLeaf
            Me.Origin = origin
            Me.RootLoad = rootLoad
            Me.SseDynamicLoad = sseDynamicLoad
        End Sub
    End Class

    ''' <summary>THE FRAME'S SPHERE of <paramref name="root"/> (Ola SSE S3 F2.3: the refraction fade's centre, 0x1414E7174..71BD reads the
    ''' fade node's world bound +0xE4..F0 as its own slot 44 leaves it): the slot 44 law of each class (SseClassTable), recursive from the
    ''' leaves; <paramref name="meshLeaf"/> = the sphere of a geometry the preview draws. Nothing when a class the law cannot decide is in
    ''' the way (a class outside the census, a skinned leaf the preview does not draw, a switch index past its children).</summary>
    Friend Function SseFrameSphere(nif As Nifcontent_Class_Manolo, root As NiAVObject, meshLeaf As Func(Of NiAVObject, EngineWorldBound.Sphere?),
                                   origin As GameAttachLaw.NifChainOrigin, sseDynamicLoad As Boolean?) As EngineWorldBound.Sphere?
        If nif Is Nothing OrElse root Is Nothing Then Return Nothing
        Dim w = SseFrameWalk(nif, root, meshLeaf, origin, sseDynamicLoad)
        If w.Bound.Kind <> BoundKind.Exact Then Return Nothing
        Return w.Bound.Sphere
    End Function

    ''' <summary>THE FRAME'S WALK of <paramref name="root"/> (the one seat of SseFrameSphere and of the gates' view GateSseFrameUnknown): the
    ''' root's parent world scale (WorldScale's law), then SseBoundOf in the frame's context; the context's memo holds every object's bound.</summary>
    Private Function SseFrameWalk(nif As Nifcontent_Class_Manolo, root As NiAVObject, meshLeaf As Func(Of NiAVObject, EngineWorldBound.Sphere?),
                                  origin As GameAttachLaw.NifChainOrigin, sseDynamicLoad As Boolean?) As (Bound As NodeBound, Ctx As BoundContext)
        Dim ctx As New BoundContext(True, Nothing, meshLeaf, origin, RootLoad.AsLoaded, sseDynamicLoad)   ' Skyrim SE converts no root
        Using NifStaticState.Ambito(nif)                                                             ' pre-S7 paso 9: one Link for the walk (rv-37)
            ' pre-S7 paso 9 (rv-36 table A): the root's engine parent's world scale = WorldScale of the root's engine chain
            Dim ws = WorldScale(nif, ParentChain(nif, root), False, origin)
            Return (SseBoundOf(nif, root, ws, ctx), ctx)
        End Using
    End Function

#If DEBUG Then
    ''' <summary>GATE ONLY (ShadowGate --sse-fade-census, reviewer rev-10): the objects SseFrameSphere's walk of <paramref name="root"/> leaves
    ''' undecided that decide it - an object whose bound is not exact (unknown or only positive) none of whose children is so (the class outside the law, the skinned leaf the preview
    ''' does not draw, the switch past its children...): "Class 'name'" each. Empty when the sphere is decided.</summary>
    Friend Function GateSseFrameUnknown(nif As Nifcontent_Class_Manolo, root As NiAVObject, meshLeaf As Func(Of NiAVObject, EngineWorldBound.Sphere?)) As List(Of String)
        Dim r As New List(Of String)
        If nif Is Nothing OrElse root Is Nothing Then Return r
        Dim w = SseFrameWalk(nif, root, meshLeaf, GameAttachLaw.NifChainOrigin.File, sseDynamicLoad:=False)    ' a loose NIF of the census: the world's 0 (au-05)
        If w.Bound.Kind = BoundKind.Exact Then Return r
        Dim ctx = w.Ctx
        Dim tree = NifLinkLaw.Link(nif)                                                          ' pre-S7 paso 9: one Link for the walk (rv-37)
        For Each kv In ctx.Memo
            If kv.Value.Kind = BoundKind.Exact Then Continue For
            Dim nodo = TryCast(kv.Key, NiNode)
            ' pre-S7 paso 9 (rv-36 table C, C10): the children the engine holds (NifLinkLaw), the view of the frame's walk
            Dim hijoDesconocido = nodo IsNot Nothing AndAlso NifLinkLaw.EngineChildren(nif, tree, nodo).Any(Function(c)
                                                                                              Dim o = TryCast(c, NiAVObject)
                                                                                              Dim b As NodeBound
                                                                                              Return o IsNot Nothing AndAlso ctx.Memo.TryGetValue(o, b) AndAlso b.Kind <> BoundKind.Exact
                                                                                          End Function)
            If Not hijoDesconocido Then r.Add($"{kv.Key.GetType().Name} '{kv.Key.Name?.String}' ({kv.Value.Kind})")
        Next
        Return r
    End Function
#End If

#If DEBUG Then
    ''' <summary>GATE ONLY (ParityGate sse-bound-table [nmps], S5 F5.1): every object's Skyrim SE bound under <paramref name="root"/> as one
    ''' walk leaves it (SseBoundOf in a fresh context: <paramref name="frame"/> True the frame's reading, False the culling's; no drawn mesh
    ''' offered; the file's chain).</summary>
    Friend Function GateSseBounds(nif As Nifcontent_Class_Manolo, root As NiAVObject, frame As Boolean) As Dictionary(Of NiAVObject, NodeBound)
        Dim ctx As New BoundContext(frame, Nothing, Nothing, GameAttachLaw.NifChainOrigin.File, RootLoad.AsLoaded, sseDynamicLoad:=False)   ' Skyrim SE converts no root; a loose NIF, the world's 0 (au-05)
        Using NifStaticState.Ambito(nif)                                                             ' pre-S7 paso 9: one Link for the walk (rv-37)
            ' pre-S7 paso 9 (rv-36 table A): the view of the frame's walk (SseFrameWalk), the engine's chain
            Dim ws = WorldScale(nif, ParentChain(nif, root), False, ctx.Origin)
            SseBoundOf(nif, root, ws, ctx)
            Return ctx.Memo
        End Using
    End Function
#End If

    #If DEBUG Then
    ''' <summary>GATE ONLY (ParityGate sse-bound-table): True evaluates Skyrim SE with S2's table (SseBoundOf), the comparator of the corpus count.</summary>
    Friend GateSseOldTable As Boolean = False
#End If

    ''' <summary>The Skyrim SE bound of <paramref name="obj"/> by its class's slot 44 (SseClassTable), memoized in the context.
    ''' <paramref name="wsParent"/> = its parent's world scale (WorldScale's law, carried down).</summary>
    Friend Function SseBoundOf(nif As Nifcontent_Class_Manolo, obj As NiAVObject, wsParent As Single, ctx As BoundContext) As NodeBound
        Dim known As NodeBound
        If ctx.Memo.TryGetValue(obj, known) Then Return known
        ctx.Memo(obj) = UnknownBound()                                      ' a malformed cycle reads as unknown
        Dim row = SseClassOf(obj, nif)
#If DEBUG Then
        ' ParityGate sse-bound-table: the table of S2 (only the exact class NiNode has the union, every other object but a BSTriShape unknown, NiNode
        ' with bit 13 unknown) - the gate's comparator (GateSseOldTable) and its directed mutant.
        If (GateSseOldTable OrElse Fo4GBufferConstants.GateMutantOn("sse-bound-table-old")) AndAlso TryCast(obj, BSTriShape) Is Nothing Then
            If obj.GetType() IsNot GetType(NiNode) OrElse (DirectCast(obj, NiNode).Flags_ui And &H2000UI) <> 0UI Then row = New SseClassRow(SseUpdateLaw.NotInCensus, 0UL, 0UL, False)
        End If
#End If
        Dim node = TryCast(obj, NiNode)
        Dim wsNode = wsParent * DrawnScaleOf(nif, obj, ctx.Origin)
        Dim r As NodeBound
        Select Case row.Law
            Case SseUpdateLaw.NodeUnion, SseUpdateLaw.FaceGenNode, SseUpdateLaw.FlattenedBoneTree, SseUpdateLaw.TempNodeManager, SseUpdateLaw.MultiBoundRoom
                r = If(node Is Nothing, UnknownBound(), SseNodeUnion(nif, node, wsNode, ctx, (node.Flags_ui And &H2000UI) <> 0UI))
            Case SseUpdateLaw.MasterParticleSystem
                r = If(node Is Nothing, UnknownBound(), MasterParticleBound(nif, node, wsNode, Nothing, True, ctx))
            Case SseUpdateLaw.OrderedNode
                r = SseOrderedBound(nif, DirectCast(obj, BSOrderedNode), wsNode, ctx)
            Case SseUpdateLaw.SwitchNode
                r = SseSwitchBound(nif, DirectCast(obj, NiSwitchNode), wsNode, ctx)
            Case SseUpdateLaw.DamageStage
                ' 0x140FE0040: hidden (DamageStageHidden), the bound is left as it is (the constructor's).
                r = If(DamageStageHidden(node, True), ZeroBound(NodeCullCause.HiddenStage), SseNodeUnion(nif, node, wsNode, ctx, (node.Flags_ui And &H2000UI) <> 0UI))
            Case SseUpdateLaw.MultiBoundNode
                r = SseMultiBoundNodeBound(nif, DirectCast(obj, BSMultiBoundNode), wsNode, ctx)
            Case SseUpdateLaw.Geometry, SseUpdateLaw.ParticleMeshes, SseUpdateLaw.ParticleShaderGeometry
                r = SseGeometryLeaf(nif, obj, wsParent, ctx)
            Case SseUpdateLaw.ParticleSystem
                r = SseParticleLeaf(nif, obj, wsParent, ctx)
            Case SseUpdateLaw.MeshParticleSystem
                ' 0x140F9E970: the sphere of its meshes node, the constructor's (0, 0, 0, 0) without a simulation (SseUpdateLaw.MeshParticleSystem).
                r = ZeroBound(NodeCullCause.MeshParticlesIdle)
#If DEBUG Then
                ' ParityGate sse-bound-table [nmps] directed mutant: the class left without a row, as before S5 F5.1 (unknown).
                If Fo4GBufferConstants.GateMutantOn("nmps-unknown") Then r = UnknownBound()
#End If
            Case SseUpdateLaw.NiGeometry
                r = NiGeometryLeaf(nif, TryCast(obj, NiGeometry), wsParent, ctx, fo4:=False)
            Case SseUpdateLaw.AVObject
                ' Lights: slot 47 `ret`, the constructor's (0, 0, 0, 0) (ctor 0x140EE10B0 from NiPoint3::ZERO, 0x140EE1116..115C; F0.2).
                ' Cameras: CameraBound (0x140EF1950).
                r = If(TypeOf obj Is NiCamera, CameraBound(nif, obj, ctx.Origin), New NodeBound(BoundKind.Exact, New EngineWorldBound.Sphere(Vector3.Zero, 0.0F), NodeCullCause.ChildrenRadius0))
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
    Private Function DrawnWorldTranslation(nif As Nifcontent_Class_Manolo, obj As NiAVObject, origin As GameAttachLaw.NifChainOrigin) As Vector3
        Dim w As Transform_Class
        If TypeOf obj Is NiNode OrElse TypeOf obj Is INiShape Then
            w = DrawnWorldOf(nif, obj, origin)
        Else
            ' pre-S7 paso 9 (F1-2, rv-36 table A): its engine parent's drawn world x its file local by its class's UpdateWorldData
            ' (EngineCompositor.UpdateWorldOf, the NIF's game's operator*)
            Dim padre = NifLinkLaw.EngineParentNode(nif, NifLinkLaw.Arbol(nif), obj)
            Dim parW As Havok.Physics.NiTransformDelMotor? = Nothing
            If padre IsNot Nothing Then parW = EngineCompositor.ToEngine(DrawnWorldOf(nif, padre, origin))
            w = EngineCompositor.FromEngine(EngineCompositor.UpdateWorldOf(obj, parW, TracedEngine(nif)))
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
    Private Function SseNodeUnion(nif As Nifcontent_Class_Manolo, node As NiNode, wsNode As Single, ctx As BoundContext, bit13 As Boolean) As NodeBound
        Dim st = ZeroBound(If(bit13, NodeCullCause.Bit13, NodeCullCause.ChildrenRadius0))
        Dim copied = False
        Dim fadeParent = SseAsFadeNode(node)
        If node.Children Is Nothing Then Return st
        ' pre-S7 paso 9 (rv-36 C11 / C12): the slots the engine holds (NifLinkLaw); a null slot is skipped (test rsi, rsi: 0x140EE257B /
        ' 0x140EE260B) - a child a later parent took included
        Dim hijos As IEnumerable(Of Integer) = NifLinkLaw.EngineChildIndices(nif, NifLinkLaw.Arbol(nif), node)
#If DEBUG Then
        ' ShadowGate --sse-fade-node directed mutant: the children merged in reverse index order.
        If Fo4GBufferConstants.GateMutantOn("sse-fade-children-reversed") Then hijos = hijos.Reverse().ToList()
#End If
        For Each k In hijos
            Dim child = TryCast(nif.GetBlock(k), NiAVObject)
            If child Is Nothing Then Continue For
            ' Ola SSE S6 3.5b (P-V-1): a child the model loader took out of its node is the null child it leaves (SetAt(i, null),
            ' 0x14101BB89..B94; SseLoaderLaw.RemovedByLoader)
            If SseLoaderLaw.RemovedByLoader(child, nif) Then Continue For
            Dim b = SseBoundOf(nif, child, wsNode, ctx)
            Dim mbn = TryCast(child, BSMultiBoundNode)
            If fadeParent AndAlso mbn IsNot Nothing AndAlso CullingModeAllPass(mbn) Then st = WithRadiusOne(st, ctx)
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
        If Fo4GBufferConstants.GateMutantOn("sse-billboard-slot47") AndAlso TypeOf node Is NiBillboardNode AndAlso st.Kind = BoundKind.Exact AndAlso NifLinkLaw.EngineChildIndices(nif, NifLinkLaw.Arbol(nif), node).Count > 0 Then
            Dim t = DrawnWorldTranslation(nif, node, ctx.Origin)
            Dim d = st.Sphere.Center - t
            st = New NodeBound(BoundKind.Exact, New EngineWorldBound.Sphere(t, MathF.Sqrt((d.X * d.X + d.Y * d.Y) + d.Z * d.Z) + st.Sphere.Radius), st.Cause)
        End If
#End If
        Return st
    End Function

    ''' <summary>The node's radius written to 1.0 by a BSMultiBoundNode child (0x140FF3358): an exact bound keeps its centre; a bound the
    ''' culling only knows as unknown becomes Positive there (its radius is now 1.0), and stays unknown for the frame's sphere (its centre).</summary>
    Private Function WithRadiusOne(st As NodeBound, ctx As BoundContext) As NodeBound
        Select Case st.Kind
            Case BoundKind.Exact : Return New NodeBound(BoundKind.Exact, New EngineWorldBound.Sphere(st.Sphere.Center, 1.0F), st.Cause)
            Case BoundKind.Positive : Return st
            Case Else : Return If(ctx.Frame, st, PositiveBound())
        End Select
    End Function

    ''' <summary>BSMultiBoundNode's Culling Mode (SSE +0x130, FO4 +0x148) is 1 (CULL_ALLPASS): its fade-node parent gets flag bit 11 and radius
    ''' 1.0 (SSE 0x140FF3345..358, FO4 0x1417E9D2C..9D40).</summary>
    Private Function CullingModeAllPass(mbn As BSMultiBoundNode) As Boolean
        Return CInt(mbn.CullingMode) = 1
    End Function

    ''' <summary>The flag 0x800 the culling reads on a Skyrim SE node (OnVisible 0x140EE2CC0, BSCullingProcess 0x140FEDA9A): the file's, except
    ''' a fade node with BSMultiBoundNode children, whose update leaves bit 11 = (the last such child's Culling Mode == 1) (btr / bts /
    ''' cmovne 0x140FF333D..34F, in child order).</summary>
    Private Function SseCullFlag800(nif As Nifcontent_Class_Manolo, n As NiNode) As Boolean
        Dim f = (n.Flags_ui And &H800UI) <> 0UI
        If Not SseAsFadeNode(n) Then Return f
        Return MultiBoundChildrenFlag800(nif, n, f)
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
    ''' constructor's bound) [sse-bound-table corpus].
    ''' <para>Fallout 4 (vt 0x1426A25C8, out\s5f2\re\bounds_restantes.md 7), the same rule by the coordinator's decision of 19-nov-2026 ("la
    ''' misma regla que SSE ya usa, la unión, game aware", one rule for the two games): slot 48 0x141806EC0 prunes the emitter list [+0x140]
    ''' (0x1418076D0, count [+0x150]) and writes word [+0x178] = min(count, word [+0x17A] Max Emitter Objects) (0x1418077DF..7802); with that
    ''' word above 0 or a particle system of [+0x158] with active particles (0x141807820) the emitters' time [+0x174] and NiNode's slot 48
    ''' 0x1416BEFE0, else nothing (0x141806F07..6F4F). The list is filled only by AddEmitter 0x141807290, from 0x1417F4F20 &lt;- slot 42 (Update)
    ''' 0x1417F4C10 of BSPSysMultiTargetEmitterCtlr (0x1417F5142): in the game the controller registers the emitters and the update is
    ''' NiNode's union - the state the preview draws (without it: the constructor's bound and the children not updated, the directed mutant
    ''' og-fo4-mps-idle). The 182 masters of the Fallout 4 corpus are roots the loader wraps (RootKind.Wrapped): BoundOf gives them this law.
    ''' The list [+0x158] (count [+0x168]) is the file's: LinkObject slot 28 0x141806B20 (0x141806B48..BAF); 0x141807250 (empties and
    ''' refills it from the subtree, 0x141807261 / 0x141807C20) is called only by 0x1417E7A20, a factory with no caller (no call, qword, RVA
    ''' or rip reference; S5 F7, impl\out\s5f7\re\p2_mps.txt, verified independently out\s5f7\verif\verif_p2.md). Without a simulation
    ''' the list changes nothing: 0x141807820 asks each system's data for its active particles (vt+0x148, 0x141807856).</para></summary>
    Private Function MasterParticleBound(nif As Nifcontent_Class_Manolo, node As NiNode, wsNode As Single, root As NiNode, isSse As Boolean, ctx As BoundContext) As NodeBound
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn(If(isSse, "sse-mps-emitters-empty", "og-fo4-mps-idle")) Then Return ZeroBound(NodeCullCause.MasterParticlesIdle)
        ' ParityGate sse-fade-node [mps] directed mutant (Ola SSE S3, probador H3 / P9): the union without its bit 13 test.
        If isSse AndAlso Fo4GBufferConstants.GateMutantOn("sse-mps-bit13-ignored") Then Return SseNodeUnion(nif, node, wsNode, ctx, False)
#End If
        If Not isSse Then Return NiNodeBound(nif, node, wsNode, root, False, ctx)
        Return SseNodeUnion(nif, node, wsNode, ctx, (node.Flags_ui And &H2000UI) <> 0UI)
    End Function

    ''' <summary>BSOrderedNode 0x141570720 = NiNode's, then 0x1415707F0: with bit 13 and [+0x138] the Alpha Sort Bound (+0x128..+0x134)
    ''' placed - centre R c s + t, radius w s (0x141570812..8FA). Its LoadBinary 0x1415702B0 rewrites bit 13 = Static Bound ([+0x138]) != 0
    ''' and the bound's w != 0 (ucomiss / je: 0, -0 and NaN clear it; 0x14157030B..340), the file's bit 13 never reaches the update. The
    ''' placement is the one Fallout 4's OrderedBound uses (EngineWorldBound.Place over the drawn world).</summary>
    Private Function SseOrderedBound(nif As Nifcontent_Class_Manolo, o As BSOrderedNode, wsNode As Single, ctx As BoundContext) As NodeBound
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
        Dim placed = EngineWorldBound.Place(DrawnWorldOf(nif, o, ctx.Origin), New EngineWorldBound.Sphere(New Vector3(sb.X, sb.Y, sb.Z), sb.W))
        Return New NodeBound(BoundKind.Exact, New EngineWorldBound.Sphere(placed.Center, wr), NodeCullCause.StaticBound)
    End Function

    ''' <summary>NiSwitchNode 0x140EEDC40: with Switch Node Flags bit 0 only the active child [+0x12C] is updated and its bound copied
    ''' (0x140EEDCE7..D5A); an index below 0 (signed, js 0x140EEDCEF) or a null child leaves the bound as it is (the constructor's); an
    ''' index past the children reads past the array (no bounds check): nothing is decided. Without the bit, NiNode's (0x140EEDD90).</summary>
    Private Function SseSwitchBound(nif As Nifcontent_Class_Manolo, sw As NiSwitchNode, wsNode As Single, ctx As BoundContext) As NodeBound
        Dim soloActivo = (CInt(sw.SwitchNodeFlags) And 1) <> 0
#If DEBUG Then
        ' ParityGate sse-fade-node [switch] directed mutant (Ola SSE S3, probador H3 / P2a): bit 0 ignored, the active child always.
        If Fo4GBufferConstants.GateMutantOn("sse-switch-bit0-ignored") Then soloActivo = True
#End If
        If Not soloActivo Then Return SseNodeUnion(nif, sw, wsNode, ctx, (sw.Flags_ui And &H2000UI) <> 0UI)
        ' the dword [+0x12C] read signed (test eax, eax / js), the one seat of the index (SwitchActiveChild): below 0 or a null child the
        ' constructor's bound, past the children not traced
        Dim activo = SwitchActiveChild(nif, sw)
        If activo.Kind = SwitchChild.NoneWalked Then Return ZeroBound(NodeCullCause.ActiveChild)
        If activo.Kind = SwitchChild.PastChildren Then Return UnknownBound()
        Dim child = TryCast(nif.GetBlock(activo.Block), NiAVObject)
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
    Private Function SseMultiBoundNodeBound(nif As Nifcontent_Class_Manolo, n As BSMultiBoundNode, wsNode As Single, ctx As BoundContext) As NodeBound
        Dim mb = nif.GetBlock(n.MultiBound)
        Dim data = If(mb Is Nothing, Nothing, nif.GetBlock(mb.Data))
        Dim u = SseNodeUnion(nif, n, wsNode, ctx, (n.Flags_ui And &H2000UI) <> 0UI)
        If data Is Nothing Then
            ' 0x140FF2F84..3065: the union again, without the bit 13 test, over the children's bounds as their update left them.
            Return SseNodeUnion(nif, n, wsNode, ctx, False)
        End If
        Dim w = DrawnWorldOf(nif, n, ctx.Origin)
        Dim world = SseNiTransformOf(w)
        Dim shape = MultiBoundShape.FromFile(data)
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

    ''' <summary>A BSMultiBound's data (BSMultiBoundAABB / OBB / Sphere), the one seat of the two games: what the file holds (FromFile) and
    ''' each game's slots in float32 - Skyrim SE its slots 46 (to world) and 43 (its sphere) (s3f_multibound.txt; impl\mb_slot46.txt,
    ''' mb_slot46b.txt; a capsule's slot 43 is `ret`, 0x1410027A0: no sphere is written), Fallout 4 its slots 49 and 46 (Fo4Sphere). nif.xml
    ''' has no BSMultiBoundCapsule (Fallout 4 vt 0x1426A2C58, slot 46 0x14180A0A0 `ret 0`, slot 49 0x1417D6460 `mov al, 1`): NiflySharp
    ''' never builds one and FromFile returns Nothing for any other class.</summary>
    Private NotInheritable Class MultiBoundShape
        Private Kind As Integer           ' 0 AABB, 1 OBB, 2 sphere
        Private C As Vector3              ' AABB / OBB centre +0x1C, sphere +0x18
        Private E As Vector3              ' AABB / OBB extents +0x2C (OBB: its Size), sphere: X = radius +0x24
        Private M() As Single             ' OBB rotation +0x40..+0x60
        Private Aligned As Boolean        ' OBB +0x64

        Friend Shared Function FromFile(data As NiObject) As MultiBoundShape
            Dim aabb = TryCast(data, BSMultiBoundAABB)
            If aabb IsNot Nothing Then Return New MultiBoundShape With {.Kind = 0, .C = V(aabb.Position), .E = V(aabb.Extent)}
            Dim obb = TryCast(data, BSMultiBoundOBB)
            If obb IsNot Nothing Then
                Dim r = obb.Rotation
                Dim x = New MultiBoundShape With {.Kind = 1, .C = V(obb.Center), .E = V(obb.Size),
                                                     .M = {r.M11, r.M12, r.M13, r.M21, r.M22, r.M23, r.M31, r.M32, r.M33}}
                x.Aligned = AxisAligned(x.M)                                   ' LoadBinary 0x140FCF654..65E
                Return x
            End If
            Dim sph = TryCast(data, BSMultiBoundSphere)
            If sph IsNot Nothing Then Return New MultiBoundShape With {.Kind = 2, .C = V(sph.Center), .E = New Vector3(sph.Radius, 0, 0)}
            Return Nothing
        End Function

        Private Shared Function V(p As Numerics.Vector3) As Vector3
            Return New Vector3(p.X, p.Y, p.Z)
        End Function

        ''' <summary>Skyrim SE 0x140FD0AF0 (also AABB's test 0x140FCF338..3E0): each column sum of a rotation, ((m0j + m1j) + m2j), near a
        ''' unit (NearUnitSum).</summary>
        Friend Shared Function AxisAligned(m() As Single) As Boolean
            For j = 0 To 2
                If Not NearUnitSum((m(3 + j) + m(j)) + m(6 + j)) Then Return False
            Next
            Return True
        End Function

        ''' <summary>The test of an axis-aligned rotation's sum, the one seat of the two games: within 0.001 of -1.0 or of 1.0 - Skyrim SE
        ''' [0x141B5BDC4], [0x1417E2820], [0x141B5BE28]; Fallout 4 [0x1429293F8] = 0x3A83126F, [0x142929750] = -1.0, [0x142929458] = 1.0
        ''' (0x1417BA0B1..A118). `comiss` with a NaN takes the passing branch (jbe / ja).</summary>
        Private Shared Function NearUnitSum(sum As Single) As Boolean
            Dim eps = BitConverter.Int32BitsToSingle(&H3A83126F)
            If Not (Math.Abs(sum - BitConverter.Int32BitsToSingle(&HBF800000)) > eps) Then Return True
            Return Not (Math.Abs(sum - BitConverter.Int32BitsToSingle(&H3F800000)) > eps)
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

        ''' <summary>S5 F2.3 (out\s5f2\re\bounds_restantes.md 3; disassembled again in this step): Fallout 4's data placed by the node's world
        ''' <paramref name="w"/> of world scale <paramref name="s"/> (its slot 49, the first frame's - the inverse of the ctor's identity
        ''' world leaves the file's data, Fo4MultiBoundNodeBound), then its slot 46 (the sphere). The NiTransform's rows are the app's
        ''' rotation rows (the centre x'_j = sum_i c_i R_ij + t_j, as EngineWorldBound.Place).
        ''' <list type="bullet">
        ''' <item>AABB (vt 0x1424789C8) slot 49 0x1417B9FF0: centre Place(w, c) (0x1417B9FFA..A040, set by slot 48 0x1417B9500); e = e s
        ''' (0x1417BA04B..A080); when every row sum ((R_i1 + R_i0) + R_i2) is near a unit (NearUnitSum, 0x1417BA085..A118), e'_j =
        ''' |((e.x R_0j) + (e.y R_1j)) + (e.z R_2j)| (0x1417BA127..A171), else e stays.</item>
        ''' <item>OBB (vt 0x142478B68) slot 49 0x1417BB3E0: the centre as the AABB, e = e s, the box's rotation turned by the world's (not
        ''' read by the sphere).</item>
        ''' <item>AABB and OBB slot 46 0x1417B9D90: centre +0x20..+0x28; radius = sqrt((e.x e.x + e.z e.z) + e.y e.y) (shufps 0x66 / 0x55,
        ''' 0x1417B9D97..9DC9), 0 when it is +infinity ([0x142924730], cmpneqps / andps 0x1417B9DCC..9DD3).</item>
        ''' <item>Sphere (vt 0x14247AAA8) slot 49 0x1417DA3B0: the centre placed (0x1417DA3BC..A4A7), radius = r s (0x1417DA4AD..A4D7); slot 46
        ''' 0x1417DA330 copies centre +0x18..+0x20 and radius +0x24.</item>
        ''' </list></summary>
        Friend Function Fo4Sphere(w As Transform_Class, s As Single) As EngineWorldBound.Sphere
            Dim centre = EngineWorldBound.Place(w, New EngineWorldBound.Sphere(C, 0.0F)).Center
            If Kind = 2 Then Return New EngineWorldBound.Sphere(centre, E.X * s)
            Dim ext = New Vector3(E.X * s, E.Y * s, E.Z * s)
            If Kind = 0 Then
                Dim r = w.Rotation
                If NearUnitSum((r.M12 + r.M11) + r.M13) AndAlso NearUnitSum((r.M22 + r.M21) + r.M23) AndAlso NearUnitSum((r.M32 + r.M31) + r.M33) Then
                    ext = New Vector3(Math.Abs(((ext.X * r.M11) + (ext.Y * r.M21)) + (ext.Z * r.M31)),
                                      Math.Abs(((ext.X * r.M12) + (ext.Y * r.M22)) + (ext.Z * r.M32)),
                                      Math.Abs(((ext.X * r.M13) + (ext.Y * r.M23)) + (ext.Z * r.M33)))
                End If
            End If
            Dim radio = MathF.Sqrt(((ext.X * ext.X) + (ext.Z * ext.Z)) + (ext.Y * ext.Y))
            If radio = Single.PositiveInfinity Then radio = 0.0F
            Return New EngineWorldBound.Sphere(centre, radio)
        End Function
    End Class

    ''' <summary>A BSGeometry-family leaf (slot 44 0x140EFC6E0 -&gt; slot 47 0x140EFC810): the culling's GeometryBound (C-NAN), or in the
    ''' frame the sphere of the drawn mesh (MeshLeaf, RenderableMesh) and else the NIF's sphere placed by its drawn world (skinned without
    ''' a mesh: nothing is decided).</summary>
    Private Function SseGeometryLeaf(nif As Nifcontent_Class_Manolo, obj As NiAVObject, wsParent As Single, ctx As BoundContext) As NodeBound
        ' Ola SSE S6 3.5b: the geometry as the loader left it (EngineLoadedGeometry: the file's BSTriShape with the load rule, or the shape the
        ' loader converted with its computed sphere); GeometryBound's literal True is the culler's game (rv-58)
        Dim vista = EngineLoadedGeometry.Of(obj, nif, ctx.SseDynamicLoad)
        If Not ctx.Frame Then
            Return If(Not vista.HasValue, UnknownBound(), GeometryBound(nif, vista.Value, wsParent, True, ctx.Origin))
        End If
        If ctx.MeshLeaf IsNot Nothing Then
            Dim m = ctx.MeshLeaf(obj)
            If m.HasValue Then Return New NodeBound(BoundKind.Exact, m.Value)
        End If
        If Not vista.HasValue OrElse vista.Value.HasSkin OrElse Not vista.Value.Sphere.HasValue Then Return UnknownBound()
        Dim s = vista.Value.Sphere.Value
#If DEBUG Then
        ' ParityGate sse-fade-node [nan] (probador S3 r2 V1b): this seat without the load rule, the file's sphere as it is.
        If Fo4GBufferConstants.GateMutantOn("sse-nan-sphere-exact-raw") AndAlso vista.Value.FromFile Then
            Dim fb = DirectCast(obj, BSTriShape).Bounds
            s = New EngineWorldBound.Sphere(New Vector3(fb.Center.X, fb.Center.Y, fb.Center.Z), fb.Radius)
        End If
#End If
        Return ExactGeometrySphere(nif, vista.Value.Obj, s.Center, s.Radius, wsParent, ctx.Origin)
    End Function

    ''' <summary>A model sphere placed by <paramref name="obj"/>'s drawn world: centre placed (0x140EFCF20), radius x the world scale. Ola SSE S6
    ''' 3.5b (rv-59): the sphere comes loaded (<paramref name="c"/>, <paramref name="radius"/>) - for a BSGeometry the view's
    ''' (EngineLoadedGeometry), for the other classes each caller's own load (LoadedSphere with its rule).</summary>
    Private Function ExactGeometrySphere(nif As Nifcontent_Class_Manolo, obj As NiAVObject, c As Vector3, radius As Single, wsParent As Single,
                                         origin As GameAttachLaw.NifChainOrigin) As NodeBound
        Dim r As Single = radius * (wsParent * DrawnScaleOf(nif, obj, origin))
        Dim placed = EngineWorldBound.Place(DrawnWorldOf(nif, obj, origin), New EngineWorldBound.Sphere(c, 0.0F))
        Return New NodeBound(BoundKind.Exact, New EngineWorldBound.Sphere(placed.Center, r))
    End Function

    ''' <summary>NiParticleSystem / BSStripParticleSystem (0x140F99A30 -&gt; the geometry's): the file's Bounding Sphere (P6: no simulation),
    ''' a skin from the bones (Positive / nothing decided in the frame). One route: the app makes no mesh of an NiParticles
    ''' (NifContent_Class IsSupportedShape: every NiParticles subclass returns False), so a drawn mesh never stands for it - and does not
    ''' here (reviewer r2's note 1; ParityGate sse-fade-node [particles] holds the file's sphere with a drawn sphere offered, mutant
    ''' sse-particle-mesh-first). NiMeshParticleSystem is not this leaf: its slot 47 copies its meshes node's sphere (SseBoundOf's
    ''' MeshParticleSystem row, S5 F5.1).</summary>
    Private Function SseParticleLeaf(nif As Nifcontent_Class_Manolo, obj As NiAVObject, wsParent As Single, ctx As BoundContext) As NodeBound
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
        Dim s = LoadedSphere(b.Center, b.Radius, nanToZero:=True)                     ' BSGeometry::LoadBinary's rule (0x140EFC18B..21A)
        Dim g = ExactGeometrySphere(nif, obj, s.Center, s.Radius, wsParent, ctx.Origin)
        If Not ctx.Frame AndAlso g.Sphere.Radius > 0.0F Then Return PositiveBound()
        Return g
    End Function

    Private ReadOnly ParticleBoundField As Reflection.FieldInfo = NiTriShapeGeometry.ResolveField(GetType(NiGeometry), "_boundingSphere")
    Private ReadOnly ParticleSkinField As Reflection.FieldInfo = NiTriShapeGeometry.ResolveField(GetType(NiGeometry), "_skin")

    ''' <summary>The NiGeometry family, the one seat of the two games - Skyrim SE 0x140F0B010 -&gt; 0x140F0C600; Fallout 4 (S5 F2.3,
    ''' out\s5f2\re\bounds_restantes.md 8: NiTriShape, NiTriStrips, BSSegmentedTriShape, BSLODTriShape) slot 48 0x1416E8B10 = 0x1416C8830 +
    ''' 0x1416E8BD0, slot 51 0x1416EA270 (bit 13 keeps a radius already not 0: the ctor's is 0, the first frame computes it). In the frame
    ''' the sphere of the drawn mesh first (MeshLeaf, as SseGeometryLeaf - reviewer rev-10: a skin's bound is its bones', which
    ''' EngineWorldBound gives the drawn form); else a skin (SSE [+0x128], FO4 [+0x138] -&gt; 0x1416EF6D0) from the bones (Positive / nothing
    ''' decided in the frame), its data block's Bounding Sphere (SSE [data+0x18], 0x140F0C7B4..7C6; FO4 [[+0x130]+0x20] by 0x1416D5EF0, loaded
    ''' by NiGeometryData 0x1416D2C10 -&gt; 0x1416D71C0 with NaN kept, 0x1416D2E2E..2E35) placed by the world. No data block: nothing decided.
    ''' D-S5-25: <paramref name="fo4"/>, the culling's reading carries that NaN (Fo4CullBound).</summary>
    Private Function NiGeometryLeaf(nif As Nifcontent_Class_Manolo, g As NiGeometry, wsParent As Single, ctx As BoundContext, fo4 As Boolean) As NodeBound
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
        If EngineSkinLaw.HasSkin(nif, g) Then Return If(ctx.Frame, UnknownBound(), PositiveBound())   ' EngineSkinLaw.HasSkin, the one test of the engine's skin (skin sin huesos rev-skin-01)
        Dim data = nif.GetBlock(g.DataRef)
        If data Is Nothing Then Return UnknownBound()
        Dim b = data.Bounds
        Dim s = LoadedSphere(b.Center, b.Radius, nanToZero:=False)                   ' NiGeometryData's load keeps the file's (0x1416D2E2E..2E35)
        Dim r = ExactGeometrySphere(nif, g, s.Center, s.Radius, wsParent, ctx.Origin)
        If Not ctx.Frame AndAlso fo4 Then Return Fo4CullBound(r.Sphere, NodeCullCause.None)
        If Not ctx.Frame AndAlso r.Sphere.Radius > 0.0F Then Return PositiveBound()
        Return r
    End Function

    ''' <summary>Rev-13: the node bounds of one frame, one map per NIF, shared by every shape of that NIF (one walk per NIF and frame, not
    ''' one per shape). PreviewModel.FrameSceneBounds holds it; a new frame serial clears it. S5 F2 P1: one map per NIF and node-chain
    ''' origin (GameAttachLaw.NodeChainOrigin): the bounds of a worn whole NIF start from its identity root (L1). S5 F7c: and per root load
    ''' (RootLoad): a root converted or as loaded has another bound.</summary>
    Friend NotInheritable Class SceneBoundMemo
        Private _serial As Integer = Integer.MinValue
        Private ReadOnly _porNif As New Dictionary(Of NifFile, Dictionary(Of (Origin As GameAttachLaw.NifChainOrigin, Load As RootLoad, Dyn As Boolean?), Dictionary(Of NiAVObject, NodeBound)))(ReferenceEqualityComparer.Instance)

        ''' <summary>Ola SSE S6 3.5b: one map per Skyrim SE dynamic load too (<paramref name="sseDynamicLoad"/>, GameAttachLaw.SseDynamicLoadOf): a
        ''' converted geometry's sphere may differ between the two loads (EngineLoadedGeometry).</summary>
        Friend Function ForFrame(serial As Integer, nif As NifFile, origin As GameAttachLaw.NifChainOrigin, rootLoad As RootLoad,
                                 sseDynamicLoad As Boolean?) As Dictionary(Of NiAVObject, NodeBound)
            If serial <> _serial Then
                _porNif.Clear()
                _serial = serial
            End If
            Dim porOrigen As Dictionary(Of (Origin As GameAttachLaw.NifChainOrigin, Load As RootLoad, Dyn As Boolean?), Dictionary(Of NiAVObject, NodeBound)) = Nothing
            If Not _porNif.TryGetValue(nif, porOrigen) Then
                porOrigen = New Dictionary(Of (Origin As GameAttachLaw.NifChainOrigin, Load As RootLoad, Dyn As Boolean?), Dictionary(Of NiAVObject, NodeBound))()
                _porNif(nif) = porOrigen
            End If
            Dim carga = rootLoad
#If DEBUG Then
            ' ParityGate root-load-law [rl-memo] directed mutant: the memo keyed without the root load (one map for both loads of a NIF).
            If Fo4GBufferConstants.GateMutantOn("root-load-memo-key") Then carga = RootLoad.AsLoaded
#End If
            Dim key = (GameAttachLaw.NodeChainOrigin(origin), carga, sseDynamicLoad)
            Dim m As Dictionary(Of NiAVObject, NodeBound) = Nothing
            If Not porOrigen.TryGetValue(key, m) Then
                m = New Dictionary(Of NiAVObject, NodeBound)(ReferenceEqualityComparer.Instance)
                porOrigen(key) = m
            End If
            Return m
        End Function
    End Class

End Module

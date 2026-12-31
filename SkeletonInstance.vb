' Version Uploaded of Fo4Library 3.2.0
Imports NiflySharp.Blocks

''' <summary>The layers of a bone's world (<see cref="HierarchiBone_class.MundoConCapas"/>), from the bind outwards: Montaje = Original x Mount
''' (the bind with the chunk mount, <see cref="HierarchiBone_class.OriginalGetGlobalTransform"/>); SinPose = x Morph (the NPC's bone deformations,
''' at rest: user decision 22-dec-2026, rev-202, Export Model «with the NPC's bone deformations, at rest, without the Pose layer»); Vista = x Morph
''' x Pose x Physics (what the view draws, <see cref="HierarchiBone_class.GetGlobalTransform"/>).</summary>
Public Enum CapasDelHueso
    Montaje
    SinPose
    Vista
End Enum

''' <summary>
''' Single bone in a <see cref="SkeletonInstance"/>'s hierarchy. Carries bind transform
''' (<see cref="OriginalLocaLTransform"/>) and an optional pose <see cref="DeltaTransform"/>
''' that gets folded into <see cref="LocaLTransform"/> when present.
''' </summary>
Public Class HierarchiBone_class
    ''' <summary>
    ''' ⛔ La composición se escribe UNA sola vez: acá se agrega la física a
    ''' <see cref="LocaLTransformWithoutPhysics"/>, que es la que lista las otras cuatro capas.
    ''' Tenerlas duplicadas era drift garantizado y silencioso: el render compone con esta propiedad
    ''' y el delta de física se calcula contra la otra, así que agregar o reordenar una capa en una
    ''' sola de las dos movería la tela sin que nadie hubiera tocado el módulo de física.
    ''' </summary>
    Public ReadOnly Property LocaLTransform As Transform_Class
        Get
            Dim r As Transform_Class = LocaLTransformWithoutPhysics
            If PhysicsDeltaTransform IsNot Nothing Then r = r.ComposeTransforms(PhysicsDeltaTransform)
            Return r
        End Get
    End Property

    ''' <summary>
    ''' QUINTA capa: FÍSICA. Es la MÁS EXTERNA, después de la pose.
    ''' <para>Por qué acá y no pisando otra capa: la física se recalcula ENTERA cada frame a partir del
    ''' esqueleto ya posado y ya morfado. Si escribiera en <see cref="DeltaTransform"/> pelearía con
    ''' <c>ApplyPose</c>; si escribiera en <see cref="MorphDeltaTransform"/> borraría los morphs de
    ''' apariencia. Como capa propia, apagar la física es poner esto en Nothing y el resultado vuelve a
    ''' ser EXACTAMENTE el de antes — bit a bit, porque componer con Nothing es no-op.</para>
    ''' <para>Es un DELTA, no un absoluto: quien la escribe calcula
    ''' <c>PhysicsDelta = inv(OrigL × Mount × Morph × Delta) × localDeseado</c>, igual que hace el mount.</para>
    ''' <para>Sólo la escriben los huesos de cloth (Hair_C/L/R_Cloth*, y los que el
    ''' hclSimpleMeshBoneDeformOperator declare). El resto del esqueleto no se toca.</para>
    ''' </summary>
    Public PhysicsDeltaTransform As Transform_Class = Nothing

    ''' <summary>Effective local transform of this bone WITHOUT the physics layer, composed as 4 layers:
    ''' <c>OriginalLocaLTransform × MountDeltaTransform × MorphDeltaTransform × DeltaTransform</c>.
    ''' Es contra esto que se calcula el delta de física, igual que el mount se calcula contra el bind.
    ''' <para>
    ''' Capas (de bind hacia afuera):
    ''' <list type="bullet">
    ''' <item><c>OriginalLocaLTransform</c> — skeleton bind (jamás se muta).</item>
    ''' <item><c>MountDeltaTransform</c> — chunk-mount correction (delta multiplicativo
    ''' sobre el bind). Se computa como <c>MountDelta = inv(OrigL) × newLocal</c> donde
    ''' <c>newLocal = inv(parent.OriginalGetGlobalTransform) × desiredWorld</c>.</item>
    ''' <item><c>MorphDeltaTransform</c> — bone-morph de apariencia del NPC (race height,
    ''' body weight MWGT/NNAM/MRSV, face FMRI/FMRS, ARMA sculpt) escrito por
    ''' <c>ApplyBoneMorphPose</c>. Capa estructural como el mount: SOBREVIVE a un cambio de
    ''' pose/animación.</item>
    ''' <item><c>DeltaTransform</c> — pose/animación (HKX por frame, ScreenArcher, etc.)
    ''' escrito por <c>ApplyPose</c>. Aplica AL FINAL, libre para animar sin tocar el morph.</item>
    ''' </list>
    ''' </para>
    ''' <para>Componer con <c>Nothing</c> es no-op, así que una capa ausente no cuesta ni mueve bits.</para>
    ''' <para>Cascade: <c>GetGlobalTransform</c> compone parent chain con esta
    ''' <c>LocaLTransform</c>, propagando Mount/Morph/Delta del parent automáticamente.</para>
    ''' </summary>
    Public ReadOnly Property LocaLTransformWithoutPhysics As Transform_Class
        Get
            Dim r As Transform_Class = OriginalLocaLTransform
            If MountDeltaTransform IsNot Nothing Then r = r.ComposeTransforms(MountDeltaTransform)
            If MorphDeltaTransform IsNot Nothing Then r = r.ComposeTransforms(MorphDeltaTransform)
            If DeltaTransform IsNot Nothing Then r = r.ComposeTransforms(DeltaTransform)
            Return r
        End Get
    End Property
    ''' <summary>Capa de pose/animación únicamente (NULL = sin pose). Es la capa MÁS externa,
    ''' escrita por <c>ApplyPose</c>. Los morphs de apariencia del NPC ya NO viven aquí — van a
    ''' <see cref="MorphDeltaTransform"/> — para que la animación HKX pueda manejar esta capa
    ''' por frame sin borrarlos. Limpiada por <c>Reset()</c> y <c>ResetPose()</c>.</summary>
    Public DeltaTransform As Transform_Class = Nothing
    ''' <summary>Capa de bone-morph de apariencia del NPC (V3). NULL = sin morph. Va ENTRE
    ''' <see cref="MountDeltaTransform"/> y <see cref="DeltaTransform"/>: composición
    ''' <c>OrigL × MountDelta × Morph × Delta</c> ("skeleton + chunks + morph + pose").
    ''' Lleva race height, body weight (MWGT/NNAM/MRSV), face FMRI/FMRS y ARMA sculpt mergeados,
    ''' escritos por <c>ApplyBoneMorphPose</c>. Capa estructural: SOBREVIVE a un cambio de
    ''' pose/animación (igual que el mount). Excluida de <see cref="OriginalGetGlobalTransform"/>
    ''' (como <c>DeltaTransform</c>). Limpiada por <c>Reset()</c> y <c>ResetMorph()</c>.</summary>
    Public MorphDeltaTransform As Transform_Class = Nothing
    ''' <summary>Capa de MOUNT estructural (chunk mounting V2): corrección que lleva el hueso del bind
    ''' del rig a su posición ENSAMBLADA (la que exige el skin-bind del chunk vía socket). NULL = sin
    ''' mount. Escrita por el aplicador del mount plan del consumidor (NPC Manager
    ''' <c>OverrideActorBoneWorld</c>/<c>ApplyMountPlanForActor</c>), re-aplicada tras cada
    ''' <c>ApplyPose</c> (Reset la limpia). La animación HKX NO pelea con esta capa: el Δ se computa
    ''' contra el clipBase medido del clip (<c>HkxPoseImportSession.BindLiveSkeletonTracks</c> —
    ''' clips autoreados sobre el rig conservan el mount, clips autoreados sobre el ensamblado lo
    ''' traen en sus propios locales). Limpiada por <c>Reset()</c>.</summary>
    Public MountDeltaTransform As Transform_Class = Nothing
    ''' <summary>[NO-ANIM-SYNC] Máscara de los flags NiAVObject "No Anim Sync X/Y/Z/S" (bits 16-19 del campo Flags
    ''' del NIF) del nodo del CHUNK montado correspondiente a este hueso: bit0=X, bit1=Y, bit2=Z, bit3=S. La setea
    ''' <c>NpcMountingResolver.PlumbNoAnimSyncMasks</c> (lee <c>nn.Flags_ui</c> del chunk NIF; el esqueleto base = 0,
    ''' MEDIDO). La lee <c>HkxPoseImportSession.BuildPose</c>: para las componentes flagueadas mantiene la
    ''' traslación/escala ESTRUCTURAL (S = OriginalLocaL∘Mount = socket ensamblado) y solo aplica la ROTACIÓN del
    ''' clip = pose-writer del motor (Fallout4.exe 0x1413998F0, gate .data 0x2F3D628=0). 0 = sin flag ⇒ anim normal.</summary>
    Public NoAnimSyncMask As Byte = 0
    ''' <summary>pre-S7 paso 5 (<see cref="NodoConservado"/>, plan 5.2): the local of this bone's node of the 3D BEFORE any write - the
    ''' skeleton.nif's node (or the actor tree's), set by whoever creates the bone, before the skeleton's pass A or the root law change
    ''' <see cref="OriginalLocaLTransform"/>. It is the value of the components the engine's writer leaves alone (Fallout 4 the No-Anim-Sync
    ''' axes, Skyrim SE the scale). A bone that the rig's pass B adds, or a garment's injected bone, has no node in the .nif: its value is
    ''' the local it is created with.</summary>
    Public LocalDelNif As Transform_Class
    ''' <summary>pre-S7 paso 5: the flags of the skeleton.nif node this bone was built from (0 for a bone the .nif does not bring). The
    ''' No-Anim-Sync bits the engine's writer reads are the bound node's own (<see cref="NodoConservado.MascaraDelNodo"/>).</summary>
    Public BanderasDelNif As UInteger
    Public OriginalLocaLTransform As Transform_Class
    Public BoneName As String
    Public Parent As HierarchiBone_class
    Public Childrens As New List(Of HierarchiBone_class)
    ''' <summary>pre-S7 paso 10 (F1-3, propuesta_pre_s7.md §2.1.3): the node of the actor's 3D this bone stands for - the skeleton .nif's
    ''' NiNode it was built from (<see cref="SkeletonInstance"/>: its assembly and <see cref="SkeletonInstance.MergeAdditionalSkeleton"/>).
    ''' The engine's flattened bone tree copies the world of an entry with a node from that node (FO4 <c>0x1416C7287..7292</c> -&gt;
    ''' <c>0x1416C7486..</c>: <c>[entry+0x88]</c> not null, its world <c>[node+0x70..0xAC]</c> to <c>[entry+0x40..]</c>; SSE <c>0x140EF4F87..4F93</c>
    ''' -&gt; <c>0x140EF4FF1..5034</c>: <c>[entry+0x70]</c>, <c>[node+0x7C..0xAC]</c> to <c>[entry+0x34..]</c>), the world the node's own
    ''' UpdateWorldData wrote (<see cref="EngineCompositor.UpdateWorldOf"/>: its class and its file flags). Nothing: a bone with no node (the
    ''' animation skeleton's pass B, an injected bone), whose entry the pass composes with operator* (<see cref="MundoDeNivel"/>).</summary>
    Public NodoDelMotor As NiflySharp.Blocks.NiAVObject
    ''' <summary>This bone, or one above it, is a NiBillboardNode that turns: an Object Template piece brings it into the actor's tree (Fallout 4, the laser turret's beam; no race's skeleton has
    ''' one). Its drawn world follows the camera (SkinningHelper.MundoHaciaLaCamara). Written by <see cref="MarcarGiro"/>, where <see cref="NodoDelMotor"/> is and after the bone's parent's.</summary>
    Public ReadOnly Property TurnsToCamera As Boolean
        Get
            Return _turnsToCamera
        End Get
    End Property
    Private _turnsToCamera As Boolean

    ''' <summary>See <see cref="TurnsToCamera"/>.</summary>
    Public Sub MarcarGiro()
#If DEBUG Then
        ' CierreEnLoteNpcGate --mode export-scene [export-turning-notice]'s directed mutant (--lib-mutant): the bone a piece brings to the actor's tree, not marked
        If Fo4GBufferConstants.GateMutantOn("billboard-bone-not-marked") Then _turnsToCamera = False : Return
#End If
        _turnsToCamera = NodeRestLayer.ModoQueGira(NodoDelMotor).HasValue OrElse (Parent IsNot Nothing AndAlso Parent.TurnsToCamera)
    End Sub
    ''' <summary>pre-S7 paso 10 (F1-3): the game whose operator* composes this bone's chain - <c>NifSceneVisibility.TracedEngine</c> of the
    ''' skeleton .nif of its <see cref="SkeletonInstance"/> (<see cref="SkeletonInstance.JuegoDelEsqueleto"/>), the one SkinningHelper.
    ''' MovedBoneWorld composes the actor's bones with. Read on the chain's ROOT (a bone without <see cref="Parent"/>); the skeleton writes it on
    ''' every bone it builds. Nothing: a version of no traced game, composed with Fallout 4's (rv-26).</summary>
    Public JuegoDelMotor As Boolean?
    ''' <summary>pre-S7 paso 10 (F1-3; decision C1 of the user, 2-dec: «Sí, también» - the engine's compositor also on the skeleton):
    ''' the world of this bone with the layers the app draws (<see cref="LocaLTransform"/>): top-down from the chain's root by the engine's
    ''' flattened bone tree (<see cref="MundoDeNivel"/>), the game of the chain's root (<see cref="JuegoDelMotor"/>). The body of before
    ''' (<c>Parent.GetGlobalTransform.ComposeTransforms(LocaLTransform)</c>, the app's arithmetic) is gone whole; the layers themselves still
    ''' compose with the app's arithmetic (role (e), propuesta §2.4: they are the app's, not a product of the engine).</summary>
    Public ReadOnly Property GetGlobalTransform As Transform_Class
        Get
            Return EngineCompositor.FromEngine(MundoDelMotor(True))
        End Get
    End Property
    ''' <summary>Bind chain INCLUYENDO MountDeltaTransform pero EXCLUYENDO DeltaTransform (pose).
    ''' <para>⛔ MountDelta TIENE que propagarse por la cadena parent: un child que compute
    ''' <c>newLocal_child = inv(parent.OriginalGetGlobalTransform) × desiredWorld</c> no vería la corrección
    ''' de mount del parent y la cascade quedaría rota.</para>
    ''' <para>pre-S7 paso 10 (F1-3): the same law as <see cref="GetGlobalTransform"/> over <see cref="LocalDeMontaje"/>.</para></summary>
    Public ReadOnly Property OriginalGetGlobalTransform As Transform_Class
        Get
            Return EngineCompositor.FromEngine(MundoDelMotor(False))
        End Get
    End Property

    ''' <summary>This bone's world with the layers <paramref name="capas"/> (<see cref="CapasDelHueso"/>): the engine's world top-down from the
    ''' chain's root (<see cref="MundoDelMotor"/>) over each level's local with those layers (<see cref="LocalConCapas"/>).</summary>
    Public Function MundoConCapas(capas As CapasDelHueso) As Transform_Class
        Dim sse As Boolean? = Nothing
        Return EngineCompositor.FromEngine(MundoDelMotor(capas, sse))
    End Function

    ''' <summary>The local of one level with the layers <paramref name="capas"/>, composed in the order of <see cref="LocaLTransformWithoutPhysics"/>
    ''' (Original, Mount, Morph, Pose) and then the physics (<see cref="LocaLTransform"/>): Montaje = <see cref="LocalDeMontaje"/>, SinPose = it x
    ''' Morph, Vista = <see cref="LocaLTransform"/>.</summary>
    Friend Function LocalConCapas(capas As CapasDelHueso) As Transform_Class
        Select Case capas
            Case CapasDelHueso.Montaje
                Return LocalDeMontaje
            Case CapasDelHueso.SinPose
                Dim r = LocalDeMontaje
                If MorphDeltaTransform IsNot Nothing Then r = r.ComposeTransforms(MorphDeltaTransform)
                Return r
            Case Else
                Return LocaLTransform
        End Select
    End Function

    ''' <summary>The local of the bind with the mount (Original × Mount, the app's arithmetic: role (e)): what
    ''' <see cref="OriginalGetGlobalTransform"/> and SkeletonInstance.BuildGlobalTransformCacheForRenderPass compose.</summary>
    Friend ReadOnly Property LocalDeMontaje As Transform_Class
        Get
            Dim localBind As Transform_Class = OriginalLocaLTransform
            If MountDeltaTransform IsNot Nothing Then localBind = localBind.ComposeTransforms(MountDeltaTransform)
            Return localBind
        End Get
    End Property

    ''' <summary>pre-S7 paso 10 (F1-3): the engine's world of this bone, top-down from the chain's root: <paramref name="vista"/> True with
    ''' the layers drawn (<see cref="LocaLTransform"/>), False with the bind and the mount (<see cref="LocalDeMontaje"/>).</summary>
    Friend Function MundoDelMotor(vista As Boolean) As Havok.Physics.NiTransformDelMotor
        Dim sse As Boolean? = Nothing
        Return MundoDelMotor(vista, sse)
    End Function

    ''' <summary><see cref="MundoDelMotor"/> and the game of the chain (its root's <see cref="JuegoDelMotor"/>).</summary>
    Friend Function MundoDelMotor(vista As Boolean, ByRef sse As Boolean?) As Havok.Physics.NiTransformDelMotor
        Return MundoDelMotor(If(vista, CapasDelHueso.Vista, CapasDelHueso.Montaje), sse)
    End Function

    ''' <summary><see cref="MundoDelMotor"/> with the layers <paramref name="capas"/> of each level (<see cref="LocalConCapas"/>).</summary>
    Friend Function MundoDelMotor(capas As CapasDelHueso, ByRef sse As Boolean?) As Havok.Physics.NiTransformDelMotor
        Dim padre As Havok.Physics.NiTransformDelMotor? = Nothing
        If Parent Is Nothing Then sse = JuegoDelMotor Else padre = Parent.MundoDelMotor(capas, sse)
        Return MundoDeNivel(padre, LocalConCapas(capas), sse)
    End Function

    ''' <summary>pre-S7 paso 10 (F1-3, propuesta §2.1.3): ONE level of the engine's flattened bone tree - the one law of the bone's world, read
    ''' by the recursive worlds and by SkeletonInstance's render-pass cache (bit for bit the same).
    ''' <list type="bullet">
    ''' <item>A bone with a node (<see cref="NodoDelMotor"/>): the node's world, its UpdateWorldData (<see cref="EngineCompositor.UpdateWorldOf"/>
    ''' with the bone's local as the engine holds it now: the three branches - no parent the local, SSE bit 9 of the node's file flags the
    ''' parent's world, else operator* - and BSValueNode's), which the pass copies (FO4 <c>0x1416C7486..</c>, SSE <c>0x140EF4FF1..</c>).</item>
    ''' <item>A bone with no node: operator*(the parent entry's world, the entry's local) (FO4 inline <c>0x1416C72BF..747A</c> =
    ''' <c>0x140344820</c>, emu_fbt 20.000 / 20.000; SSE <c>call 0x1403059A0</c> at <c>0x140EF4FBB</c>: <see cref="EngineCompositor.Compose"/>);
    ''' without a parent in the app's tree, its local (NiAVObject's branch without parent, FO4 <c>0x1416C8BD6</c>, SSE <c>0x140EEBFE2</c>).</item>
    ''' </list>
    ''' The local goes in exactly (<see cref="EngineCompositor.ToEngine"/>: a per-axis scale of the app folded into the 3x3 by column, the
    ''' app's one convention).</summary>
    Friend Function MundoDeNivel(padre As Havok.Physics.NiTransformDelMotor?, local As Transform_Class, sse As Boolean?) As Havok.Physics.NiTransformDelMotor
        Dim l = EngineCompositor.ToEngine(local)
        If NodoDelMotor IsNot Nothing Then Return EngineCompositor.UpdateWorldOf(NodoDelMotor, l, padre, sse)
        Return EngineCompositor.UpdateWorld(padre, l, False, sse)
    End Function
End Class

''' <summary>Cache EFÍMERA (por pase de render) de los global transforms de un
''' <see cref="SkeletonInstance"/>. La construye <see cref="SkeletonInstance.BuildGlobalTransformCacheForRenderPass"/>
''' UNA vez por instancia antes del <c>Parallel.ForEach</c> de meshes, y se lee read-only durante el
''' loop. Dos mapas: <c>Display</c> (Original×Mount×Morph×Delta, = <c>GetGlobalTransform</c>) y
''' <c>BindMount</c> (Original×Mount, = <c>OriginalGetGlobalTransform</c>). NO persiste entre frames:
''' se reconstruye desde el estado actual de las capas → sin riesgo de invalidación stale (la
''' superficie de mutación incluye el mount escrito por la APP, así que un generation-counter sería
''' frágil). Si un hueso NO está en la cache (huérfano no alcanzable desde SkeletonStructure), el
''' caller cae al camino recursivo. Keyed por <see cref="HierarchiBone_class"/> (referencia) — el hot
''' path ya tiene el objeto bone.</summary>
Public NotInheritable Class SkeletonGlobalTransformCache
    Private ReadOnly _display As Dictionary(Of HierarchiBone_class, Transform_Class)
    Private ReadOnly _bindMount As Dictionary(Of HierarchiBone_class, Transform_Class)

    Friend Sub New(capacity As Integer)
        Dim cap = Math.Max(0, capacity)
        _display = New Dictionary(Of HierarchiBone_class, Transform_Class)(cap)
        _bindMount = New Dictionary(Of HierarchiBone_class, Transform_Class)(cap)
    End Sub

    Friend Sub Store(bone As HierarchiBone_class, display As Transform_Class, bindMount As Transform_Class)
        _display(bone) = display
        _bindMount(bone) = bindMount
    End Sub

    Friend Function TryGetDisplay(bone As HierarchiBone_class, ByRef value As Transform_Class) As Boolean
        Return _display.TryGetValue(bone, value)
    End Function

    Friend Function TryGetBindMount(bone As HierarchiBone_class, ByRef value As Transform_Class) As Boolean
        Return _bindMount.TryGetValue(bone, value)
    End Function
End Class

''' <summary>
''' Esqueleto cargado en memoria con su jerarquía, dict por nombre, bones inyectados (cloth)
''' y pose actual aplicada. Permite N esqueletos vivos simultáneos (multi-actor en una escena).
'''
''' <see cref="Default"/> es la instancia global usada por consumers que no necesitan
''' multi-actor. Apps que renderizan varios actores construyen sus propias instancias y las
''' entregan vía <see cref="SingleInstanceSkeletonResolver"/> o
''' <see cref="MultiInstanceSkeletonResolver"/>.
''' </summary>
Public Class SkeletonInstance

    ''' <summary>Singleton-esque default instance used by <see cref="DefaultSkeletonResolver"/>
    ''' and any consumer that does not need multi-actor isolation. Single-skeleton apps (WM)
    ''' use this exclusively. Multi-actor apps construct fresh <see cref="SkeletonInstance"/>
    ''' objects per actor.</summary>
    Public Shared ReadOnly [Default] As New SkeletonInstance()

    Public Property Skeleton As Nifcontent_Class_Manolo
    Public Property SkeletonStructure As New List(Of HierarchiBone_class)
    Public Property SkeletonDictionary As New Dictionary(Of String, HierarchiBone_class)(StringComparer.OrdinalIgnoreCase)
    ''' <summary>The bone built from the skeleton file's root node (NifFile.GetRootNode): the node that becomes the actor's 3D root.</summary>
    Private _raizDelArchivo As HierarchiBone_class

    ''' <summary>pre-S7 paso 5 (unit 25, plan 5.0): the actor's 3D root takes the local the engine gives it in the scene
    ''' (<see cref="RaizDelActor.LocalEnLaVista"/>; REFR::Load3D overwrites the .nif's local). ONLY NPC Manager's actor assembly calls it
    ''' (MainForm.PrepareSkeleton), after loading the skeleton and BEFORE <see cref="MergeHkxSkeleton"/>, so the pass A re-expresses the rig
    ''' under that root. Wardrobe Manager, FaceTint and the harnesses load the skeleton as the file and never call it.</summary>
    Public Sub PonerLaRaizDelActorEnEscena()
        SyncLock _lock
            If _raizDelArchivo Is Nothing Then Return
            _raizDelArchivo.OriginalLocaLTransform = RaizDelActor.LocalEnLaVista()
        End SyncLock
    End Sub
    Public ReadOnly Property InjectedBones As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    ''' <summary>pre-S7 paso 8 (prenda-huesos, user decision of 9-dic; re\prenda_huesos\re_prenda_huesos.md A.2, B.2): the NAME of the actor's
    ''' [biped+8], written by the actor's assembly (NPC Manager's MainForm.PrepareSkeleton, through GameAttachLaw.NodoDelBipedDelActor); Nothing
    ''' for a skeleton that is no actor's (Wardrobe Manager, FaceTint, the harnesses). Whether the actor's 3D has that node is
    ''' GameAttachLaw.AnclaDelBiped's question.</summary>
    Public Property NodoDelBiped As String
    ''' <summary>Some bone turns to the camera (<see cref="HierarchiBone_class.TurnsToCamera"/>).</summary>
    Friend ReadOnly Property TieneHuesosQueGiran As Boolean
        Get
            Return SkeletonDictionary.Values.Any(Function(b) b.TurnsToCamera)
        End Get
    End Property
    ''' <summary>pre-S7 paso 8 (F1-H5): the name of the bone built from the skeleton file's root node - the actor's 3D root, where the engine
    ''' writes the actor's scale (ActorHeightLaw.Pose); Nothing before a skeleton is loaded.</summary>
    Public ReadOnly Property NombreDeLaRaiz As String
        Get
            Return _raizDelArchivo?.BoneName
        End Get
    End Property
    ''' <summary>Pose/animación actualmente aplicada a la capa <c>DeltaTransform</c>
    ''' (source-of-truth de "¿hay pose?"). En NPC_Manager los morphs de apariencia NO van aquí
    ''' sino en <see cref="MorphPose"/>.</summary>
    Public Property Pose As Poses_class
    ''' <summary>Bone-morph de apariencia del NPC actualmente aplicado a la capa
    ''' <c>MorphDeltaTransform</c> (source-of-truth de "¿hay morph?"). Escrito por
    ''' <c>ApplyBoneMorphPose</c>. Independiente de <see cref="Pose"/>.</summary>
    Public Property MorphPose As Poses_class
    ''' <summary>pre-S7 paso 13 (F1-H6, E1): how many times the Morph layer (<c>MorphDeltaTransform</c>) was written on this instance -
    ''' <see cref="ApplyBoneMorphPose"/>, <see cref="ResetMorph"/>, <see cref="Reset"/>, its only writers. The pose session's deltas take the
    ''' Morph layer as part of their base (<c>HkxPoseImportSession.ArmarPose</c>: the engine's writer leaves on a written bone only the
    ''' Morph's scale), so its cache of poses is valid for one value of this counter.</summary>
    Public ReadOnly Property VersionDeLaMorph As Integer
        Get
            Return Threading.Volatile.Read(_versionDeLaMorph)
        End Get
    End Property
    Private _versionDeLaMorph As Integer
    Private ReadOnly _lock As New Object

    Public ReadOnly Property HasSkeleton As Boolean
        Get
            If Skeleton Is Nothing Then Return False
            If Skeleton.Blocks.Count = 0 Then Return False
            Return True
        End Get
    End Property

    ''' <summary>pre-S7 paso 10 (F1-3): the game whose operator* composes this skeleton's bones - <c>NifSceneVisibility.TracedEngine</c> of
    ''' <see cref="Skeleton"/> (the one owner of the game of a NIF; Nothing without a skeleton or for a version of no traced game: Fallout 4's,
    ''' rv-26). Written on every bone the skeleton builds (<see cref="HierarchiBone_class.JuegoDelMotor"/>) and read by SkinningHelper.
    ''' MovedBoneWorld for the actor's moved bones. Public since pre-S7 paso 14c: Wardrobe Manager's PhysicsWeightCollapseHelper composes the
    ''' bind of its anchor bone by this game (Transform_Class.ComposeDelMotor).</summary>
    Public ReadOnly Property JuegoDelEsqueleto As Boolean?
        Get
            Return If(Skeleton Is Nothing, CType(Nothing, Boolean?), NifSceneVisibility.TracedEngine(Skeleton))
        End Get
    End Property

    ''' <summary>Memoización #3: construye la cache de global transforms con un pase BFS parent-first
    ''' desde las raíces (<see cref="SkeletonStructure"/>). O(bones) en vez de O(bonesPalette ×
    ''' profundidad) por shape, y compartida por todos los shapes de la instancia.
    ''' <para><b>Bit-idéntico al recursivo</b>: pre-S7 paso 10 (F1-3), the same level of the engine's flattened bone tree
    ''' (<c>HierarchiBone_class.MundoDeNivel</c>) from the parent's engine world, with the game of the chain's root
    ''' (<c>display</c> over <c>LocaLTransform</c>, as <c>GetGlobalTransform</c>; <c>bindMount</c> over <c>LocalDeMontaje</c>, as
    ''' <c>OriginalGetGlobalTransform</c>). Las dos caches se construyen con locales DISTINTOS — bind
    ''' NO se deriva de display ni viceversa.</para>
    ''' <para><b>Precondición de orden</b>: llamar DESPUÉS de <c>ApplyPose</c> / <c>ApplyBoneMorphPose</c>
    ''' / el mount (<c>ApplyMountPlanForActor</c>, escrito por la app) / inyección de cloth-connect
    ''' bones — todos ocurren antes de <c>InvalidateRender</c> (render síncrono), así que al construir
    ''' la cache las capas ya están finales.</para>
    ''' <para>Huesos en <see cref="SkeletonDictionary"/> pero NO alcanzables desde
    ''' <see cref="SkeletonStructure"/> quedan fuera de la cache → el caller (RecomputeGPUBoneMatrices)
    ''' cae al camino recursivo para ellos (fallback seguro).</para>
    ''' <para><b>Contrato de threading (INVARIANTE — leer antes de tocar el lock)</b>: la
    ''' construcción toma <c>_lock</c> (abajo), pero los consumidores leen
    ''' <see cref="SkeletonDictionary"/> y el cache resultante SIN lock — el resolver serial las
    ''' resuelve por mesh y el <c>Parallel.ForEach</c> de la pose sólo lee
    ''' (<c>SkinningHelper.RecomputeGPUBoneMatrices</c> → <c>CachedBindMount</c>/<c>CachedDisplay</c>,
    ''' y <c>Render.PipelineStep_*</c>). La seguridad descansa en una invariante por convención:
    ''' <b>toda mutación del esqueleto (ApplyPose / ApplyBoneMorphPose / mount / inyección de
    ''' cloth-bones) y la construcción de esta cache COMPLETAN antes de que arranque cualquier
    ''' lectura de render</b>. No hay solapamiento mutación↔lectura, por eso los lectores no toman
    ''' lock. NO agregar locks en el lado lector (riesgo de perf/deadlock); preservar este orden
    ''' build-then-read es lo que mantiene la corrección.</para></summary>
    Friend Function BuildGlobalTransformCacheForRenderPass() As SkeletonGlobalTransformCache
        ' INVARIANTE de threading: ver la doc XML de la clase, arriba. El _lock acá serializa builds concurrentes,
        ' pero los lectores (render pass) corren lock-free confiando en "toda mutación + esta build
        ' completan antes de leer". No agregar locks en los read sites.
        SyncLock _lock
            Dim cache As New SkeletonGlobalTransformCache(SkeletonDictionary.Count)
            ' pre-S7 paso 10 (F1-3): the engine worlds of the bones already visited, and the game of each one's chain (its root's), for the
            ' children's level (HierarchiBone_class.MundoDeNivel); the cache keeps the Transform_Class its readers take
            Dim motor As New Dictionary(Of HierarchiBone_class, (Vista As Havok.Physics.NiTransformDelMotor, Montaje As Havok.Physics.NiTransformDelMotor, Sse As Boolean?))(SkeletonDictionary.Count)
            Dim queue As New Queue(Of HierarchiBone_class)
            For Each root In SkeletonStructure
                If root IsNot Nothing Then queue.Enqueue(root)
            Next
            While queue.Count > 0
                Dim bone = queue.Dequeue()

                Dim display As Havok.Physics.NiTransformDelMotor
                Dim bindMount As Havok.Physics.NiTransformDelMotor
                Dim sse As Boolean?
                Dim p As (Vista As Havok.Physics.NiTransformDelMotor, Montaje As Havok.Physics.NiTransformDelMotor, Sse As Boolean?) = Nothing
                If bone.Parent Is Nothing Then
                    sse = bone.JuegoDelMotor
                    display = bone.MundoDeNivel(Nothing, bone.LocaLTransform, sse)
                    bindMount = bone.MundoDeNivel(Nothing, bone.LocalDeMontaje, sse)
                ElseIf motor.TryGetValue(bone.Parent, p) Then
                    ' BFS parent-first → el padre ya está cacheado.
                    sse = p.Sse
                    display = bone.MundoDeNivel(p.Vista, bone.LocaLTransform, sse)
                    bindMount = bone.MundoDeNivel(p.Montaje, bone.LocalDeMontaje, sse)
                Else
                    ' Defensivo (no debería pasar en BFS bien ordenado): recursivo.
                    display = bone.MundoDelMotor(True, sse)
                    bindMount = bone.MundoDelMotor(False)
                End If

                motor(bone) = (display, bindMount, sse)
                cache.Store(bone, EngineCompositor.FromEngine(display), EngineCompositor.FromEngine(bindMount))
                For Each child In bone.Childrens
                    If child IsNot Nothing Then queue.Enqueue(child)
                Next
            End While
            Return cache
        End SyncLock
    End Function

    ''' <summary>Resuelve una entrada de <c>Poses_class.Transforms</c> al <c>Transform_Class</c>
    ''' que se guarda en el hueso, aplicando el manejo ScreenArcher (delta relativo al bind).
    ''' Compartido por <see cref="ApplyPose"/> y <see cref="ApplyBoneMorphPose"/>. Sin lock;
    ''' el caller debe tener <c>_lock</c>.</summary>
    Private Shared Function ResolvePoseTransform(bon As HierarchiBone_class,
                                                 value As PoseTransformData,
                                                 source As Poses_class.Pose_Source_Enum) As Transform_Class
        Dim posetrans = New Transform_Class(value, source)
        If source = Poses_class.Pose_Source_Enum.ScreenArcher Then
            Return bon.OriginalLocaLTransform.Inverse.ComposeTransforms(posetrans)
        End If
        Return posetrans
    End Function

    ''' <summary>Aplica una pose/animación a la capa <c>DeltaTransform</c> (la más externa).
    ''' Limpia SOLO esa capa (<see cref="ResetPose"/>): el bone-morph (<see cref="MorphPose"/>)
    ''' y el chunk-mount sobreviven, de modo que la animación HKX puede manejar esta capa por
    ''' frame sin recomputar la apariencia.</summary>
    Public Sub ApplyPose(pose As Poses_class)
        SyncLock _lock
            If Not HasSkeleton Then Exit Sub

            ResetPose()

            If pose Is Nothing Then
                Me.Pose = Nothing
                Exit Sub
            End If

            For Each posbon In pose.Transforms
                If Not SkeletonDictionary.ContainsKey(posbon.Key) Then Continue For
                Dim bon = SkeletonDictionary(posbon.Key)
                bon.DeltaTransform = ResolvePoseTransform(bon, posbon.Value, pose.Source)
                SkeletonDictionary(posbon.Key) = bon
            Next

            Me.Pose = pose
        End SyncLock
    End Sub

    ''' <summary>The pose applied hides <paramref name="node"/> or a node above it (Poses_class.HiddenNodes): the game hides everything that hangs from it.</summary>
    Friend Function HiddenByPose(node As String) As Boolean
        Dim ocultos = Pose?.HiddenNodes
        If ocultos Is Nothing OrElse node Is Nothing Then Return False
        Dim b As HierarchiBone_class = Nothing
        If Not SkeletonDictionary.TryGetValue(node, b) Then Return False
        While b IsNot Nothing
            If ocultos.Contains(b.BoneName) Then Return True
            b = b.Parent
        End While
        Return False
    End Function

    ''' <summary>Aplica los bone-morphs de apariencia del NPC (race height + body weight +
    ''' face FMRI/FMRS + ARMA sculpt mergeados) a la capa <c>MorphDeltaTransform</c>. Limpia
    ''' SOLO esa capa (<see cref="ResetMorph"/>): la pose/animación (<c>DeltaTransform</c>) y el
    ''' chunk-mount sobreviven. Espejo de <see cref="ApplyPose"/> pero sobre la capa morph.
    ''' <para>Patrón NPC: <c>ApplyBoneMorphPose(morph)</c> + <c>ApplyMountPlanForActor</c>
    ''' + (opcional) <c>ApplyPose(frame)</c> por frame de animación.</para></summary>
    Public Sub ApplyBoneMorphPose(pose As Poses_class)
        SyncLock _lock
            If Not HasSkeleton Then Exit Sub

            ResetMorph()

            If pose Is Nothing Then
                Me.MorphPose = Nothing
                Exit Sub
            End If

            For Each posbon In pose.Transforms
                If Not SkeletonDictionary.ContainsKey(posbon.Key) Then Continue For
                Dim bon = SkeletonDictionary(posbon.Key)
                bon.MorphDeltaTransform = ResolvePoseTransform(bon, posbon.Value, pose.Source)
                SkeletonDictionary(posbon.Key) = bon
            Next

            Me.MorphPose = pose
            Threading.Interlocked.Increment(_versionDeLaMorph)
        End SyncLock
    End Sub

    ''' <summary>Loads a skeleton from an explicit dictionary key. Falls back to the global skeleton path if the key is empty or not found.</summary>
    Public Function LoadFromKey(dictionaryKey As String) As Boolean
        If String.IsNullOrEmpty(dictionaryKey) Then Return LoadFromConfig(True, True)
        Dim loc As FilesDictionary_class.File_Location = Nothing
        If Not FilesDictionary_class.Dictionary.TryGetValue(dictionaryKey, loc) Then Return LoadFromConfig(True, True)
        Return LoadFromBytes(loc.GetBytes)
    End Function

    ''' <summary>THE SKELETON OF THE APP'S PIECE VIEWS AND OF EVERY USE THAT CANNOT WORK WITHOUT ONE (Wardrobe Manager's skeleton row when the
    ''' configuration names none, its pose import, the shadows harness's loose piece of no race, ShadowGate HarnessBoot.ClaveDeEsqueletoDeEscena):
    ''' THE GAME'S OWN SKELETON, relative to the game's Data and read through the app's file index (loose files win over the BA2 / BSA entries,
    ''' <see cref="FilesDictionary_class"/>): Fallout 4 <c>Meshes\Actors\Character\CharacterAssets\skeleton.nif</c>, Skyrim SE
    ''' <c>Meshes\Actors\Character\Character Assets Female\skeleton_female.nif</c>. pre-S7 paso 14c, decision of the user of 16-dic
    ''' (pre_s7\decisiones_usuario.md «16-dic (paso 14)», corrección): before, BodySlide's res\skeleton_fo4.nif / res\skeleton_female_sse.nif;
    ''' no path of BodySlide stays in the app. The one owner of that law: WM's Config_Form.EsqueletoPorDefecto (<see cref="PieceViewSkeletonPath"/>)
    ''' and <see cref="RutaDelEsqueletoParaUnUsoQueLoRequiere"/>.</summary>
    Public Shared Function PieceViewSkeletonDataRelative(game As Config_App.Game_Enum) As String
        Return If(game = Config_App.Game_Enum.Fallout4, "Meshes\Actors\Character\CharacterAssets\skeleton.nif",
                  "Meshes\Actors\Character\Character Assets Female\skeleton_female.nif")
    End Function

    ''' <summary><see cref="PieceViewSkeletonDataRelative"/> as a path under the Data folder next to the game's exe <paramref name="exeDelJuego"/>.
    ''' The file may live only inside an archive: the loaders resolve it through the file index (<see cref="LoadFromConfig"/>,
    ''' <see cref="HkxHermanoDelEsqueleto"/>, Config_App.Check_Skeleton), never extracted to disk.</summary>
    Public Shared Function PieceViewSkeletonPath(exeDelJuego As String, game As Config_App.Game_Enum) As String
        Return IO.Path.Combine(IO.Path.GetDirectoryName(exeDelJuego), "Data\" & PieceViewSkeletonDataRelative(game))
    End Function

    ''' <summary>pre-S7 paso 14c (decisions of the user of 16-dic): THE ONE PLACE that decides the skeleton, made explicit in its two answers.
    ''' <list type="bullet">
    ''' <item>THE CHOSEN SKELETON OR NOTHING: <see cref="Config_App.SkeletonFilePath"/>, the one <see cref="LoadFromConfig"/> loads into
    ''' <see cref="[Default]"/> («si no hay skeleton elegido es el NIF»: the space of the shapes, EspacioDeShape, uses the NIF's chain then).</item>
    ''' <item>A USE THAT CANNOT WORK WITHOUT ONE (this function: Wardrobe Manager's pose import and the skeleton picker's start, through
    ''' Wardrobe_Manager_Form.Directorios.SkeletonPath): the chosen one, else the game's own (<see cref="PieceViewSkeletonPath"/>).</item>
    ''' </list></summary>
    Public Shared Function RutaDelEsqueletoParaUnUsoQueLoRequiere() As String
        Dim elegido = Config_App.Current.SkeletonFilePath
        If Not String.IsNullOrEmpty(elegido) Then Return elegido
        If String.IsNullOrEmpty(Config_App.Current.FO4ExePath) Then Return ""
        Return PieceViewSkeletonPath(Config_App.Current.FO4ExePath, Config_App.Current.Game)
    End Function

    ''' <summary>Loads a skeleton from raw bytes.</summary>
    Public Function LoadFromBytes(data As Byte()) As Boolean
        If data Is Nothing OrElse data.Length = 0 Then Return False
        SyncLock _lock
            Try
                SkeletonStructure.Clear()
                SkeletonDictionary.Clear()
                Dim nif As New Nifcontent_Class_Manolo
                nif.Load_Manolo(data)
                Return LoadFromNif(nif)
            Catch ex As Exception
                ' Mismo motivo que el Catch de LoadFromConfig: devolver False deja a la app renderizando
                ' SIN esqueleto, y sin log el sintoma aparece lejisimos de la causa.
                Dim exL = ex
                Logger.LogLazy(Function() $"[SKEL] LoadFromBytes FALLO y deja el render SIN esqueleto: " &
                                          $"{exL.GetType().Name}: {exL.Message}")
                Skeleton = Nothing
                InjectedBones.Clear()
                Return False
            End Try
        End SyncLock
    End Function

    ''' <summary>The node tree of a NIF that is already loaded, read once (its blocks are not written).</summary>
    Public Function LoadFromNif(nif As Nifcontent_Class_Manolo) As Boolean
        If nif Is Nothing Then Return False
        SyncLock _lock
            Skeleton = nif
            SkeletonStructure.Clear()
            SkeletonDictionary.Clear()
            Return BuildSkeletonStructure()
        End SyncLock
    End Function

    ''' <summary>Loads the skeleton path configured in Config_App.Current. force=False reuses if already loaded. pre-S7 paso 14c: THE CHOSEN
    ''' SKELETON OR NOTHING - with the configuration empty it loads none (no fallback here: a use that cannot work without a skeleton asks
    ''' <see cref="RutaDelEsqueletoParaUnUsoQueLoRequiere"/>).</summary>
    Public Function LoadFromConfig(force As Boolean, relative As Boolean) As Boolean
        SyncLock _lock
            Try
                If force = False AndAlso HasSkeleton Then Return True
                Skeleton = New Nifcontent_Class_Manolo
                SkeletonStructure.Clear()
                SkeletonDictionary.Clear()
                Dim skeletonPath = Config_App.Current.SkeletonFilePath
                If relative = False AndAlso Not String.IsNullOrEmpty(skeletonPath) AndAlso IO.File.Exists(skeletonPath) Then
                    ' Loose file present on disk (or a skeleton outside the data folder): load it directly.
                    Skeleton.Load_Manolo(skeletonPath)
                ElseIf Not String.IsNullOrEmpty(skeletonPath) Then
                    ' relative load requested, OR the loose file is absent: resolve the configured skeleton
                    ' through the FilesDictionary so a BA2/BSA-packed skeleton is found too (loose entries
                    ' still win inside the dictionary). Keeps the WM "skeleton available" indicator
                    ' (HasSkeleton) correct when the skeleton lives only in an archive.
                    Dim relativestr = IO.Path.GetRelativePath(Config_App.Current.DataPath, skeletonPath)
                    Dim skel As FilesDictionary_class.File_Location = Nothing
                    If FilesDictionary_class.Dictionary.TryGetValue(relativestr, skel) Then
                        Skeleton.Load_Manolo(skel.GetBytes)
                    End If
                End If
                Dim built = BuildSkeletonStructure()
                If built Then
                    Dim siblingHkx = TryResolveConfiguredSkeletonHkxBytes()
                    If siblingHkx IsNot Nothing AndAlso siblingHkx.Length > 0 Then
                        Dim merged = MergeHkxSkeleton(siblingHkx)
                        Logger.LogLazy(Function() $"[SKEL-HKX] LoadFromConfig merged sibling skeleton.hkx: {merged} bone(s) re-positioned/added.")
                    End If
                End If
                Return built
            Catch ex As Exception
                ' El fallo TIENE que dejar rastro. Este Catch deja `Skeleton = Nothing` y devuelve False,
                ' o sea que la app sigue y RENDERIZA SIN ESQUELETO. Sin log, el sintoma (malla en bind,
                ' o sin skinning) aparece a mil lineas de la causa y no hay nada que grepear. El otro
                ' llamador del merge (MainForm, [PREP-SKEL]) ya logueaba; este no.
                Dim exL = ex
                Logger.LogLazy(Function() $"[SKEL-HKX] LoadFromConfig FALLO y deja el render SIN esqueleto: " &
                                          $"{exL.GetType().Name}: {exL.Message}")
                Skeleton = Nothing
                InjectedBones.Clear()
                Return False
            End Try
        End SyncLock
    End Function

    ''' <summary>Resolves the animation skeleton.hkx that sits next to the configured skeleton NIF
    ''' (<see cref="Config_App.SkeletonFilePath"/>), mirroring the resolver used by the Wardrobe Manager
    ''' pose importer. Candidates: the skeleton path with extension changed to .hkx, then a sibling
    ''' "skeleton.hkx" in the same folder. Each candidate is tried as a loose file first, then via the
    ''' data-relative <see cref="FilesDictionary_class.Dictionary"/> (BA2/loose). Returns the HKX bytes or
    ''' Nothing if none resolves. Any failure is swallowed (returns Nothing): the caller falls back to the
    ''' pure-NIF skeleton.</summary>
    Private Shared Function TryResolveConfiguredSkeletonHkxBytes() As Byte()
        Return HkxHermanoDelEsqueleto(Config_App.Current.SkeletonFilePath).Bytes
    End Function

    ''' <summary>pre-S7 paso 14c: THE ONE resolver of the animation skeleton.hkx next to a skeleton NIF <paramref name="skeletonNif"/> (before,
    ''' Wardrobe Manager's pose importer kept a copy, HkxPoseImport_Form.ResolveConfiguredSkeletonHkxBytes, «mirroring» this one). Candidates:
    ''' the path with the extension .hkx, then a sibling "skeleton.hkx"; each as a loose file first, then through the Data-relative file index
    ''' (BA2 / BSA / loose). (Nothing, Nothing) if none resolves; any failure is swallowed (the caller falls back to the NIF skeleton).</summary>
    Public Shared Function HkxHermanoDelEsqueleto(skeletonNif As String) As (Bytes As Byte(), Ruta As String)
        Try
            If String.IsNullOrWhiteSpace(skeletonNif) Then Return (Nothing, Nothing)

            Dim candidates As New List(Of String)
            candidates.Add(IO.Path.ChangeExtension(skeletonNif, ".hkx"))
            Dim skeletonDir = IO.Path.GetDirectoryName(skeletonNif)
            If String.IsNullOrWhiteSpace(skeletonDir) = False Then candidates.Add(IO.Path.Combine(skeletonDir, "skeleton.hkx"))

            Dim dataRoot = Config_App.Current.FO4EDataPath
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each candidate In candidates
                If String.IsNullOrWhiteSpace(candidate) OrElse seen.Add(candidate) = False Then Continue For

                If IO.File.Exists(candidate) Then
                    Dim bytes = IO.File.ReadAllBytes(candidate)
                    Logger.LogLazy(Function() $"[SKEL-HKX] resolved loose sibling skeleton.hkx '{candidate}' ({If(bytes Is Nothing, 0, bytes.Length)} bytes).")
                    Return (bytes, candidate)
                End If

                If String.IsNullOrWhiteSpace(dataRoot) Then Continue For
                Dim rel As String = ""
                Dim fullPath = IO.Path.GetFullPath(candidate)
                Dim fullRoot = IO.Path.GetFullPath(dataRoot)
                If fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase) Then
                    rel = IO.Path.GetRelativePath(fullRoot, fullPath).Correct_Path_Separator
                End If
                If String.IsNullOrEmpty(rel) Then Continue For

                Dim location As FilesDictionary_class.File_Location = Nothing
                If FilesDictionary_class.Dictionary.TryGetValue(rel, location) AndAlso location IsNot Nothing Then
                    Dim bytes = location.GetBytes()
                    If bytes IsNot Nothing AndAlso bytes.Length > 0 Then
                        Logger.LogLazy(Function() $"[SKEL-HKX] resolved dictionary sibling skeleton.hkx '{rel}' ({bytes.Length} bytes).")
                        Return (bytes, rel)
                    End If
                End If
            Next
            Return (Nothing, Nothing)
        Catch
            Return (Nothing, Nothing)
        End Try
    End Function

    ''' <summary>pre-S7 paso 10 (F1-3, rv-36 table B row B2 and table C row C13): the bone tree of the skeleton .nif as the ENGINE links it
    ''' (<see cref="NifLinkLaw"/>: a block hangs from the LAST NiNode that links it, the former parent's slot null), ONE Link per assembly
    ''' (rv-37: <see cref="NifStaticState.Ambito"/>): the parent of each node is the link's (it was the last writer of a map of the file's
    ''' references) and the walk down goes through the slots the engine holds (<see cref="NifLinkLaw.EngineChildIndices"/>; it went down the
    ''' file's references, and a block under two parents was built twice). The choice of the roots is the one of before.</summary>
    Private Function BuildSkeletonStructure() As Boolean
        Using NifStaticState.Ambito(Skeleton)
            Return BuildSkeletonStructureEnElAmbito(NifLinkLaw.Arbol(Skeleton))
        End Using
    End Function

    Private Function BuildSkeletonStructureEnElAmbito(arbol As LinkedTree) As Boolean
        Dim juego = JuegoDelEsqueleto

        ' ⛔⛔ LAS RAICES SE JUNTAN PRIMERO Y CADA UNA SE AGREGA UNA SOLA VEZ.
        '
        ' `AddBone(Nothing, x)` no agrega un hueso: construye el SUBARBOL ENTERO de x. Llamarlo una vez
        ' por cada hijo del root construye el esqueleto completo tantas veces como hijos tenga el root.
        '
        ' MEDIDO (Tools/ClothPhysicsGate --perf, skeleton.nif vanilla):
        '     Skyrim   99 nombres unicos / 297 nodos en el arbol / 3 raices   <- el mismo esqueleto x3
        '     Fallout 305 nombres unicos / 305 nodos en el arbol / 1 raiz
        '
        ' Pasa SOLO en Skyrim, y por eso paso desapercibido: el For de abajo compara el tipo EXACTO
        ' (`GetType(NiNode)`), asi que un `BSFadeNode` no se enumera nunca. En Fallout la raiz es un
        ' NiNode y entra por la rama `par Is Nothing` una sola vez; en Skyrim la raiz es un BSFadeNode,
        ' asi que NINGUN nodo tiene `par Is Nothing` y cada hijo directo del fade-node entraba por la
        ' rama que agrega al PADRE — una reconstruccion completa por hijo.
        '
        ' Lo que costaba: `SkeletonDictionary` se quedaba con una sola copia, asi que las otras dos eran
        ' huesos huerfanos que nadie puede resolver por nombre — pero SI los recorre todo lo que camina
        ' `SkeletonStructure`, y eso incluye `BuildGlobalTransformCacheForRenderPass`, que corre POR
        ' PASADA DE RENDER y compone dos transforms por nodo. En Skyrim eso era 3x el trabajo de
        ' esqueleto en cada frame, y el factor no es 3 fijo: es la cantidad de hijos directos del
        ' fade-node, o sea que con un esqueleto modeado (XPMSSE y companiaa) crece.
        _raizDelArchivo = Nothing
        Dim raices As New List(Of NiNode)
        Dim raicesVistas As New HashSet(Of Integer)
        For Each bon As NiNode In Skeleton.Blocks.Where(Function(pf) pf.GetType Is GetType(NiNode))
            Dim par As NiNode = NifLinkLaw.EngineParentNode(Skeleton, arbol, bon)   ' pre-S7 paso 10 (rv-36 B2): the engine's parent
            Dim raiz As NiNode = Nothing
            If IsNothing(par) Then
                raiz = bon
            ElseIf par.GetType Is GetType(NiflySharp.Blocks.BSFadeNode) Then
                raiz = par
            End If
            If raiz Is Nothing Then Continue For
            ' La deduplicacion es por INDICE DE BLOQUE, que es la identidad del nodo dentro del NIF.
            ' Si el indice no se puede resolver se agrega igual: perder una raiz seria peor que
            ' construirla dos veces, y es el comportamiento que habia.
            Dim raizIndex As Integer
            If Skeleton.GetBlockIndex(raiz, raizIndex) Then
                If Not raicesVistas.Add(raizIndex) Then Continue For
            End If
            raices.Add(raiz)
        Next
        For Each raiz In raices
            AddBone(Nothing, raiz, arbol, juego)
        Next
        Return SkeletonDictionary.Count <> 0
    End Function

    ''' <summary>Merge bones from an additional skeleton NIF (face skel, robot extension, etc.) into this instance.
    ''' The additional NIF references existing bones (e.g. HEAD) as anchors and adds its own children.
    ''' Idempotent: bones already present are reused as anchors, not duplicated.</summary>
    ''' <returns>Number of new bones added (0 if file failed or all already present).</returns>
    Public Function MergeAdditionalSkeleton(extraSkelBytes As Byte()) As Integer
        If extraSkelBytes Is Nothing OrElse extraSkelBytes.Length = 0 Then Return 0

        SyncLock _lock
            If Not HasSkeleton Then Return 0

            Dim faceNif As New Nifcontent_Class_Manolo
            Try
                faceNif.Load_Manolo(extraSkelBytes)
            Catch
                Return 0
            End Try

            ' pre-S7 paso 10 (F1-3, rv-36 table B row B2 and table C row C13): the extra skeleton's tree as the engine links it, ONE Link per
            ' merge (rv-37): the parent of each node is the link's (it was the last writer of a map of the file's references) and the walk
            ' down goes through the slots the engine holds (it went down the file's references: a block under two parents was visited twice
            ' and the first visit gave its parent)
            Using NifStaticState.Ambito(faceNif)
                Return MergeAdditionalSkeletonEnElAmbito(faceNif, NifLinkLaw.Arbol(faceNif))
            End Using
        End SyncLock
    End Function

    Private Function MergeAdditionalSkeletonEnElAmbito(faceNif As Nifcontent_Class_Manolo, arbol As LinkedTree) As Integer
        Dim juego = JuegoDelEsqueleto
        Dim addedCount As Integer = 0

        Dim walkNode As Action(Of NiNode, HierarchiBone_class) = Nothing
        walkNode = Sub(node As NiNode, parentBone As HierarchiBone_class)
                       If node Is Nothing Then Return
                       Dim name = If(node.Name?.String, "")
                       Dim currentBone As HierarchiBone_class = Nothing

                       If name <> "" Then
                           If SkeletonDictionary.TryGetValue(name, currentBone) Then
                               ' Existing bone — reuse as anchor; traverse its children
                           Else
                               currentBone = New HierarchiBone_class With {
                                   .BoneName = name,
                                   .Parent = parentBone,
                                   .DeltaTransform = Nothing,
                                   .OriginalLocaLTransform = New Transform_Class(node),
                                   .BanderasDelNif = node.Flags_ui,
                                   .NodoDelMotor = node,
                                   .JuegoDelMotor = juego
                               }
                               currentBone.LocalDelNif = currentBone.OriginalLocaLTransform
                               currentBone.MarcarGiro()
                               If parentBone IsNot Nothing Then
                                   parentBone.Childrens.Add(currentBone)
                               Else
                                   SkeletonStructure.Add(currentBone)
                               End If
                               SkeletonDictionary(name) = currentBone
                               addedCount += 1
                           End If
                       End If

                       For Each c In NifLinkLaw.EngineChildIndices(faceNif, arbol, node)
                           Dim childNode = TryCast(faceNif.Blocks(c), NiNode)
                           If childNode IsNot Nothing Then walkNode(childNode, If(currentBone, parentBone))
                       Next
                   End Sub

        For Each bon As NiNode In faceNif.Blocks.Where(Function(pf) pf.GetType Is GetType(NiNode))
            Dim par As NiNode = NifLinkLaw.EngineParentNode(faceNif, arbol, bon)   ' pre-S7 paso 10 (rv-36 B2): the engine's parent
            If IsNothing(par) OrElse par.GetType Is GetType(NiflySharp.Blocks.BSFadeNode) Then
                Dim startNode = If(par, bon)
                walkNode(startNode, Nothing)
            End If
        Next

        Return addedCount
    End Function

    ''' <summary>Hace AUTORITATIVO al HKX de animación (skeleton.hkx) sobre el skeleton base, en dos pasadas:
    ''' <para>Pass A — COMPARTIDOS: cada hueso que existe en el render-NIF Y en el HKX se RE-POSICIONA al world
    ''' del HKX (no-op cuando NIF==HKX = 100/113 razas; flipea oddballs como Behemoth/Turret a la orientación
    ''' del HKX, que es la correcta).</para>
    ''' <para>Pass B — SOLO-HKX: AGREGA todos los huesos que el HKX define y el NIF no tiene (Weapon/IK +
    ''' chunk-bones de robot + connect-points 'C-'), colgando de su padre HKX en el bind ensamblado. Esto deja
    ''' presentes los huesos solo-HKX para que la importación de pose los bindee nativamente.</para>
    ''' hkxBytes Nothing/vacío → no-op (fallback NIF puro). El skeleton de animación se elige porque su root
    ''' existe en el NIF base (el de ragdoll, 'Ragdoll_*', nunca).
    ''' Ver 24-anim-behavior-por-raza / 24-robots-mounting.</summary>
    ''' <returns>Cantidad de huesos re-posicionados (Pass A) más agregados (Pass B); 0 si no hay HKX/anim skel.</returns>
    Public Function MergeHkxSkeleton(hkxBytes As Byte()) As Integer
        If hkxBytes Is Nothing OrElse hkxBytes.Length = 0 Then Return 0

        SyncLock _lock
            If Not HasSkeleton Then Return 0

            ' ⭐ OBJETO GENERADO. `HkObj_HkaSkeleton` sale de la reflexion de los dos .exe y elige
            ' la tabla segun lo que el packfile DECLARA, asi que este codigo lee Fallout y Skyrim sin
            ' una sola rama por juego.
            ' ⛔ ACA DECIA "equivalencia con el parser viejo MEDIDA sobre 290 esqueletos de FO4 y 382
            ' de SSE … 0 diferencias". Esa medicion NO EXISTIA: el bloque de `--hkxsweep` que la
            ' producia comparaba la MISMA llamada contra si misma —`viejo` y `nuevo` eran el mismo
            ' `Leer(Of HkObj_HkaSkeleton)`— asi que las 0 diferencias eran ciertas por construccion y
            ' el numero no decia nada. Se borro el bloque y se borra la cita.
            ' Lo que SI esta medido, y se vuelve a medir solo: el barrido lee 148.354 objetos de
            ' 17.511 archivos de FO4 y 116.833 de 7.702 de SSE sin un fallo, y el A/B de la ley de
            ' esqueleto —que compara DOS leyes distintas— da 0 divergencias sobre 575 archivos.
            Dim sk As Havok.Canon.Objects.HkObj_HkaSkeleton = Nothing
            Try
                Dim sg = HkxObjectGraphParser_Class.BuildGraph(HkxPackfileParser_Class.Parse(hkxBytes))
                ' ⛔ LA LEY ES `EsqueletoDeAnimacion`, NO UNA COPIA. Lo unico propio de este consumidor
                ' es el desempate: si el root del esqueleto existe en el NIF vivo, ese es el bueno.
                sk = sg.EsqueletoDeAnimacion(Function(s) SkeletonDictionary.ContainsKey(HkxRootBoneName(s)))
            Catch ex As Exception
                ' Devolver 0 en silencio hacia que un HKX ilegible se viera igual que uno sin huesos.
                Logger.LogLazy(Function() $"[SKEL-HKX] no pude leer el esqueleto del HKX: {ex.GetType().Name}: {ex.Message}")
                Return 0
            End Try
            If sk Is Nothing OrElse sk.Bones.Count = 0 Then Return 0

            ' World bind por hueso del HKX (compose ReferencePose vía ParentIndices; orden topológico).
            ' pre-S7 paso 10 (F1-3, propuesta §2.5 F1-3 and the answer Q5: «la composición de MergeHkxSkeleton en la unidad 2»): the reference
            ' pose's locals compose as the engine composes the bones they are written to (the pose writer 0x1413998F0 writes the local, the
            ' reference pose for a bone without a track 0x141496DC0, §2.1.11; the flattened tree composes them, §2.1.3): EngineCompositor.Compose
            ' of the skeleton's game, top-down; a bone without a parent before it, its local. Not the app's ComposeTransforms.
            Dim nB = sk.Bones.Count
            Dim juego = JuegoDelEsqueleto
            Dim hWorldMotor(nB - 1) As Havok.Physics.NiTransformDelMotor
            Dim hWorld(nB - 1) As Transform_Class
            Dim hByName As New Dictionary(Of String, Transform_Class)(StringComparer.OrdinalIgnoreCase)
            For i = 0 To nB - 1
                Dim loc = EngineCompositor.ToEngine(HkxTransformConventionHelper.ToTransform(sk.ReferencePose(i)))
                Dim p = If(i < sk.ParentIndices.Count, CInt(sk.ParentIndices(i)), -1)
                hWorldMotor(i) = If(p < 0 OrElse p >= i, loc, EngineCompositor.Compose(hWorldMotor(p), loc, juego))
                hWorld(i) = EngineCompositor.FromEngine(hWorldMotor(i))
                Dim nm0 = sk.Bones(i).Name
                If Not String.IsNullOrEmpty(nm0) AndAlso Not hByName.ContainsKey(nm0) Then hByName(nm0) = hWorld(i)
            Next

            Dim changed As Integer = 0

            ' ⛔ TRANSACCIONAL. Las dos pasadas MUTAN el esqueleto vivo, y un throw en el medio dejaba un
            ' esqueleto MEDIO MERGEADO: Pass A ya habia pisado `OriginalLocaLTransform` de los huesos
            ' visitados, y Pass B ya habia colgado bones nuevos. Peor que no mergear, porque el llamador
            ' de MainForm loguea 'fallback NIF' y SIGUE usando ese esqueleto a medias.
            ' Se registra lo justo para deshacer: el valor previo de cada hueso tocado, y cada hueso
            ' agregado con su padre. Listas paralelas y no tuplas, para que el rollback se lea de un vistazo.
            Dim tocados As New List(Of HierarchiBone_class)
            Dim previos As New List(Of Transform_Class)
            Dim agregados As New List(Of HierarchiBone_class)
            Dim agregadosPadre As New List(Of HierarchiBone_class)
            Dim agregadosNombre As New List(Of String)
            Try

            ' Pass A — compartidos: override el world al del HKX, recorriendo la estructura NIF parent-first
            ' (así el world del parent ya está finalizado cuando computo el local del hijo).
            Dim stack As New Stack(Of HierarchiBone_class)(SkeletonStructure)
            While stack.Count > 0
                Dim b = stack.Pop()
                Dim hw As Transform_Class = Nothing
                If b.BoneName IsNot Nothing AndAlso hByName.TryGetValue(b.BoneName, hw) Then
                    Dim pw = If(b.Parent IsNot Nothing, b.Parent.OriginalGetGlobalTransform, New Transform_Class())
                    tocados.Add(b)
                    previos.Add(b.OriginalLocaLTransform)
                    b.OriginalLocaLTransform = pw.Inverse().ComposeTransforms(hw)
                    changed += 1
                End If
                For Each c In b.Childrens : stack.Push(c) : Next
            End While
            ' pre-S7 paso 5 (unit 8, cause 8 of the fixed control): the rest Original of each moved bone with what the bound node keeps
            ' (NodoConservado, the one owner: Skyrim SE the node's scale; Fallout 4 the pass A value as it is). After the whole pass, so
            ' every child was re-expressed under its parent's pass A world.
            For k = 0 To tocados.Count - 1
                tocados(k).OriginalLocaLTransform = NodoConservado.OriginalDeLaPasadaA(tocados(k).OriginalLocaLTransform, tocados(k).LocalDelNif)
            Next

            ' Pass B — solo-HKX: agregar TODOS los bones del HKX que el NIF no tiene (Weapon/IK + chunk-bones de
            ' robot + connect-points C-), colgando de su padre HKX en el bind ensamblado de CreateABot. Son BASE
            ' (no injected). Los chunk-mesh se RE-BINDEAN aparte para encastrar en estas posiciones (ver render).
            For i = 0 To nB - 1
                Dim nm = sk.Bones(i).Name
                If String.IsNullOrEmpty(nm) OrElse SkeletonDictionary.ContainsKey(nm) Then Continue For
                Dim p = If(i < sk.ParentIndices.Count, CInt(sk.ParentIndices(i)), -1)
                Dim parentBone As HierarchiBone_class = Nothing
                If p >= 0 AndAlso p < nB Then SkeletonDictionary.TryGetValue(sk.Bones(p).Name, parentBone)
                Dim pw = If(parentBone IsNot Nothing, parentBone.OriginalGetGlobalTransform, New Transform_Class())
                Dim nbone As New HierarchiBone_class With {
                    .BoneName = nm,
                    .Parent = parentBone,
                    .OriginalLocaLTransform = pw.Inverse().ComposeTransforms(hWorld(i)),
                    .JuegoDelMotor = juego
                }
                nbone.LocalDelNif = nbone.OriginalLocaLTransform
                If parentBone IsNot Nothing Then parentBone.Childrens.Add(nbone) Else SkeletonStructure.Add(nbone)
                SkeletonDictionary(nm) = nbone
                nbone.MarcarGiro()
                agregados.Add(nbone)
                agregadosPadre.Add(parentBone)
                agregadosNombre.Add(nm)
                changed += 1
            Next

            Return changed

            Catch ex As Exception
                ' ROLLBACK: se deshace en orden inverso y se deja el esqueleto EXACTAMENTE como estaba.
                For i = agregados.Count - 1 To 0 Step -1
                    If agregadosPadre(i) IsNot Nothing Then
                        agregadosPadre(i).Childrens.Remove(agregados(i))
                    Else
                        SkeletonStructure.Remove(agregados(i))
                    End If
                    SkeletonDictionary.Remove(agregadosNombre(i))
                Next
                For i = tocados.Count - 1 To 0 Step -1
                    tocados(i).OriginalLocaLTransform = previos(i)
                Next
                Dim exL = ex, nA = tocados.Count, nB2 = agregados.Count
                Logger.LogLazy(Function() $"[SKEL-HKX] MergeHkxSkeleton FALLO y se REVIRTIO " &
                                          $"({nA} hueso(s) repuestos, {nB2} agregado(s) quitados): " &
                                          $"{exL.GetType().Name}: {exL.Message}")
                Return 0
            End Try
        End SyncLock
    End Function

    ''' <summary>Nombre del root (bone con parent &lt; 0) de un hkaSkeleton parseado.</summary>
    Private Shared Function HkxRootBoneName(s As Havok.Canon.Objects.HkObj_HkaSkeleton) As String
        For i = 0 To s.Bones.Count - 1
            Dim p = If(i < s.ParentIndices.Count, s.ParentIndices(i), -1)
            If p < 0 OrElse p >= s.Bones.Count Then Return s.Bones(i).Name
        Next
        Return If(s.Bones.Count > 0, s.Bones(0).Name, "")
    End Function

    ''' <summary>Cloth-bone injection. If the caller passes a non-null <paramref name="pose"/>,
    ''' it is applied AFTER cloth-inject (correct order so transforms targeting cloth bones
    ''' land on the freshly re-injected instances). If <paramref name="pose"/> is Nothing the
    ''' caller is responsible for having already applied pose via <see cref="ApplyPose"/>;
    ''' this method does NOT auto-re-apply <see cref="Pose"/>, otherwise consumers that call
    ''' ApplyPose explicitly before invoking the render pipeline would pay double Reset+apply
    ''' work and could observe inconsistent intermediate state.</summary>
    Public Sub PrepareForShapes(shapes As IEnumerable(Of IRenderableShape), Optional pose As Poses_class = Nothing)
        SyncLock _lock
            If Not HasSkeleton Then Exit Sub

            ClearInjectedBones()
            Try
                For Each shape In shapes
                    SkeletonClothOverlayHelper_Class.InjectMissingBonesIntoLiveSkeleton(shape, Me)
                Next
            Catch ex As Exception
                ' `Debugger.Break()` es un instrumento de DEBUG: en Release no existe, asi que este fallo
                ' era MUDO justo en la build que se distribuye. El rollback (ClearInjectedBones) ya estaba;
                ' lo que faltaba era decir que ocurrio -- si no, la ropa aparece sin sus huesos y no hay
                ' nada que buscar en el log.
                Dim exL = ex
                Logger.LogLazy(Function() $"[SKEL-CLOTH] InjectMissingBonesIntoLiveSkeleton FALLO; se revierten " &
                                          $"los huesos inyectados: {exL.GetType().Name}: {exL.Message}")
#If DEBUG Then
                Debugger.Break()
#End If
                ClearInjectedBones()
            End Try

            If pose IsNot Nothing Then
                ApplyPose(pose)
            End If
        End SyncLock
    End Sub

    ''' <summary>The rest world a shape of <paramref name="nif"/> that nothing mounts binds <paramref name="bone"/> with: the view's one decision
    ''' (<see cref="SkinningHelper.MundoDeReposoDelHueso"/>), the bone of this skeleton of that name, else the file's node.</summary>
    Public Function MundoDeReposo(bone As NiflySharp.Blocks.NiNode, nif As Nifcontent_Class_Manolo) As Transform_Class
        Dim delEsqueleto As HierarchiBone_class = Nothing, asentado As Boolean, posado As Transform_Class = Nothing
        Return SkinningHelper.MundoDeReposoDelHueso(Me, Nothing, bone, nif, Nothing, False, Nothing, delEsqueleto, asentado, posado)
    End Function

    Public Function IsInjectedBone(boneName As String) As Boolean
        If String.IsNullOrWhiteSpace(boneName) Then Return False
        Return InjectedBones.Contains(boneName)
    End Function

    Private Sub ClearInjectedBones()
        If InjectedBones.Count = 0 Then Exit Sub

        Dim injectedNames As New List(Of String)(InjectedBones)
        For Each boneName In injectedNames
            Dim bone As HierarchiBone_class = Nothing
            If Not SkeletonDictionary.TryGetValue(boneName, bone) Then Continue For

            If IsNothing(bone.Parent) Then
                SkeletonStructure.Remove(bone)
            Else
                bone.Parent.Childrens.Remove(bone)
            End If

            SkeletonDictionary.Remove(boneName)
        Next

        InjectedBones.Clear()
    End Sub

    ''' <summary>Teardown total a bind: limpia las CUATRO capas
    ''' (<c>DeltaTransform</c> pose/animación, <c>MorphDeltaTransform</c> bone-morph,
    ''' <c>MountDeltaTransform</c> chunk mount, <c>PhysicsDeltaTransform</c> física). Tras esto,
    ''' <c>GetGlobalTransform</c> devuelve el bind puro. Lo usan los callers que quieren
    ''' "render bind regardless of pose" (p.ej. ShapeTypeValidator). Para limpiar una sola capa ver
    ''' <see cref="ResetPose"/> / <see cref="ResetMorph"/> / <see cref="ResetPhysics"/>.
    ''' <para>⛔ La capa de física TIENE que estar acá: sin ella "teardown total a bind" sería mentira
    ''' en cuanto la física hubiera corrido una vez, y el bind que devolviera llevaría el último frame
    ''' simulado encima.</para></summary>
    Public Sub Reset()
        SyncLock _lock
            For Each bon In SkeletonDictionary.Values
                bon.DeltaTransform = Nothing
                bon.MorphDeltaTransform = Nothing
                bon.MountDeltaTransform = Nothing
                bon.PhysicsDeltaTransform = Nothing
            Next
            Threading.Interlocked.Increment(_versionDeLaMorph)
        End SyncLock
    End Sub

    ''' <summary>
    ''' True desde que ALGUIEN escribió la capa de física en esta instancia. Existe para que
    ''' <see cref="ResetPhysics"/> sea O(1) mientras la física está apagada: el pase de render la llama
    ''' en CADA frame (tiene que hacerlo, para que apagar el interruptor a mitad de sesión limpie de
    ''' verdad), y sin esto pagaba un lock + una pasada sobre todos los huesos, por instancia y por
    ''' frame, en el mismo bucle donde se pelearon 1,16 ms/frame.
    ''' </summary>
    Friend Property HasPhysicsLayer As Boolean = False

    ''' <summary>Limpia SOLO la capa de física (<c>PhysicsDeltaTransform</c>). Es lo que hace apagar
    ''' el interruptor: el render vuelve a ser idéntico al de antes de que existiera la física, porque
    ''' componer con Nothing es no-op.</summary>
    Public Sub ResetPhysics()
        If Not HasPhysicsLayer Then Exit Sub      ' nunca se escribió: no hay nada que limpiar
        SyncLock _lock
            For Each bon In SkeletonDictionary.Values
                bon.PhysicsDeltaTransform = Nothing
            Next
            HasPhysicsLayer = False
        End SyncLock
    End Sub

    ''' <summary>La escribe el simulador cuando pone la capa en algún hueso. Ver <see cref="HasPhysicsLayer"/>.</summary>
    Friend Sub MarkPhysicsLayerWritten()
        HasPhysicsLayer = True
    End Sub

    ''' <summary>Limpia SOLO la capa de pose/animación (<c>DeltaTransform</c>). Deja intactas
    ''' las capas Morph y Mount. Llamado por <c>ApplyPose</c> antes de escribir el pose nuevo,
    ''' de modo que un cambio de pose/animación NO borra los morphs de apariencia ni el mount
    ''' de los chunks.</summary>
    Public Sub ResetPose()
        SyncLock _lock
            For Each bon In SkeletonDictionary.Values
                bon.DeltaTransform = Nothing
            Next
        End SyncLock
    End Sub

    ''' <summary>Limpia SOLO la capa de bone-morph (<c>MorphDeltaTransform</c>). Deja intactas
    ''' las capas Pose y Mount. Llamado por <c>ApplyBoneMorphPose</c> antes de reaplicar.</summary>
    Public Sub ResetMorph()
        SyncLock _lock
            For Each bon In SkeletonDictionary.Values
                bon.MorphDeltaTransform = Nothing
            Next
            Threading.Interlocked.Increment(_versionDeLaMorph)
        End SyncLock
    End Sub

    ''' <summary>One bone of the skeleton's tree and, below it, its subtree as the engine holds it (pre-S7 paso 10: the children are the
    ''' node's non-null slots after the link, <see cref="NifLinkLaw.EngineChildIndices"/> over the assembly's one <paramref name="arbol"/>);
    ''' the bone carries its node and the skeleton's game (<see cref="HierarchiBone_class.NodoDelMotor"/>, <see cref="HierarchiBone_class.JuegoDelMotor"/>).</summary>
    Private Sub AddBone(parent As HierarchiBone_class, bone As NiNode, arbol As LinkedTree, juego As Boolean?)
        Dim donde As HierarchiBone_class
        Dim nuevo As HierarchiBone_class
        If IsNothing(parent) Then
            donde = New HierarchiBone_class
            SkeletonStructure.Add(donde)
            nuevo = donde
        Else
            nuevo = New HierarchiBone_class
            parent.Childrens.Add(nuevo)
        End If
        nuevo.Parent = parent
        nuevo.BoneName = bone.Name.String
        nuevo.DeltaTransform = Nothing
        nuevo.OriginalLocaLTransform = New Transform_Class(bone)
        nuevo.LocalDelNif = nuevo.OriginalLocaLTransform
        nuevo.BanderasDelNif = bone.Flags_ui
        nuevo.NodoDelMotor = bone
        nuevo.MarcarGiro()
        nuevo.JuegoDelMotor = juego
        If parent Is Nothing AndAlso bone Is Skeleton.GetRootNode() Then _raizDelArchivo = nuevo
        ' pre-S7 paso 5 (rev-22): a name repeated in the 3D binds to the FIRST node of the preorder - the engine's law for everything that
        ' looks a name up in the actor's 3D: the animation binder (Fallout 4 0x1413994A0 -> 0x1416C6510; Skyrim SE the flattened tree's
        ' hash, inserted back to front and overwritten, 0x140EF4759..48A3, 0x140EF530E) and the skin (Fallout 4 0x14035F890 -> 0x1416C6510,
        ' 0x14035F900; re\paso5\re_paso5.md 4, 7.2). The dictionary keeps the first; the later copies stay in the structure.
        If Not SkeletonDictionary.ContainsKey(bone.Name.String) Then SkeletonDictionary(bone.Name.String) = nuevo
        For Each chil In NifLinkLaw.EngineChildIndices(Skeleton, arbol, bone)
            Dim childNode = TryCast(Skeleton.Blocks(chil), NiNode)
            If childNode IsNot Nothing Then AddBone(nuevo, childNode, arbol, juego)
        Next
    End Sub

    Public Function GetParentNodeNameSkeleton(boneName As String) As String
        Dim par = GetParentNodeSkeleton(boneName)
        If par Is Nothing Then Return ""
        Dim result = par.Name.String
        If IsNothing(result) Then Return ""
        Return result
    End Function

    ''' <summary>The NiNode the engine hangs the skeleton .nif's node <paramref name="boneName"/> from (pre-S7 paso 10, rv-36 table B row B1 and
    ''' table C row C14: <see cref="NifLinkLaw.EngineParentNode"/>, the LAST NiNode that links it; it was a copy of NiflySharp's first parent).
    ''' The node is the first block of that name (NiflySharp FindBlockByName). One Link per call, or the open <see cref="NifStaticState.Ambito"/>'s
    ''' of <see cref="Skeleton"/>: a caller that climbs the chain opens it once (rv-37).</summary>
    Public Function GetParentNodeSkeleton(boneName As String) As NiNode
        If Not HasSkeleton Then Return Nothing
        Return NifLinkLaw.EngineParentNode(Skeleton, Skeleton.FindBlockByName(Of NiNode)(boneName))
    End Function

End Class

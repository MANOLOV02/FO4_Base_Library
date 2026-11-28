''' <summary>
''' Resolves and prepares the skeleton(s) for a set of shapes before geometry extraction.
''' The caller is responsible for fully preparing each <see cref="SkeletonInstance"/>
''' (load + cloth-bone injection + ApplyPose) BEFORE invoking the render. The resolver
''' only orchestrates loading/cloth-injection of the global default for legacy single-actor
''' callers and exposes the per-shape lookup the pipeline uses for skinning.
''' </summary>
Public Interface ISkeletonResolver
    ''' <summary>Called once per frame BEFORE geometry extraction. Resolvers that own the
    ''' default instance use this to load + cloth-inject; resolvers receiving a pre-prepared
    ''' instance (Single/Multi) leave this as no-op.</summary>
    Sub ResolveSkeleton(shapes As IEnumerable(Of IRenderableShape))
    ''' <summary>Returns the SkeletonInstance that this shape's skinning should use.
    ''' Default implementations return <see cref="SkeletonInstance.Default"/>.
    ''' Multi-actor resolvers return a different instance per shape (or per shape group).</summary>
    Function ResolveFor(shape As IRenderableShape) As SkeletonInstance
End Interface

''' <summary>
''' Aggregates all decisions for a render pass (legacy push API).
''' Kept for backward compatibility — internally converted to RenderIntent.
''' Pose is NOT a field here: the caller applies it directly to the SkeletonInstance(s)
''' before invoking RenderShapes(request) and signals via RenderDirtyFlags.Pose.
''' </summary>
Public Class RenderRequest
    Public Property Shapes As IEnumerable(Of IRenderableShape)
    ''' <summary>Ver <see cref="RenderIntent.SourceNifs"/>. Nothing = only the shapes' own NIFs.</summary>
    Public Property SourceNifs As IEnumerable(Of Nifcontent_Class_Manolo) = Nothing
    Public Property SkeletonResolver As ISkeletonResolver = Nothing
    Public Property MorphResolver As IMorphResolver = Nothing
    ''' <summary>Ver <see cref="RenderIntent.BaseGeometryProvider"/>. Nothing = base del NIF.</summary>
    Public Property BaseGeometryProvider As IBaseGeometryProvider = Nothing
    Public Property GeometryModifiers As List(Of IGeometryModifier) = Nothing
    Public Property RecalculateNormals As Boolean = True
    Public Property ResetCamera As Boolean = True
    Public Property FloorOffset As Double = 0
    ''' <summary>When True, full reload preserves the GL texture cache + Textures_Dictionary +
    ''' raw bytes cache across the swap. Pending background uploads are still cancelled (the
    ''' part that's unsafe to skip when the shape set changes). Default False = legacy
    ''' behaviour (full clear on every reload). Set to True when callers know the new shape
    ''' set will mostly reuse textures from the previous one (e.g. NPC preset swap, outfit
    ''' change on the same actor). Trade-off: skips refresh of loose .dds/.bgsm files
    ''' modified on disk during the session, and lets unused textures linger in GPU memory
    ''' until the next non-preserving reload or control disposal.</summary>
    Public Property PreserveTextureCache As Boolean = False
End Class

''' <summary>
''' Default skeleton resolver that uses <see cref="SkeletonInstance.Default"/> (the global
''' single-actor instance). Loads the skeleton from a dictionary key (idempotent) and
''' performs cloth-bone injection on each ResolveSkeleton call. Pose application is the
''' CALLER's responsibility — call <c>SkeletonInstance.Default.ApplyPose(pose)</c> before
''' invoking the render. Apps that need multi-actor skeletons use
''' <see cref="SingleInstanceSkeletonResolver"/> or <see cref="MultiInstanceSkeletonResolver"/>.
''' </summary>
Public Class DefaultSkeletonResolver
    Implements ISkeletonResolver

    Private ReadOnly _skeletonKey As String

    Public Sub New(Optional skeletonKey As String = "")
        _skeletonKey = skeletonKey
    End Sub

    Public Sub ResolveSkeleton(shapes As IEnumerable(Of IRenderableShape)) Implements ISkeletonResolver.ResolveSkeleton
        If Not String.IsNullOrEmpty(_skeletonKey) Then
            SkeletonInstance.Default.LoadFromKey(_skeletonKey)
        End If
        SkeletonInstance.Default.PrepareForShapes(shapes)
    End Sub

    Public Function ResolveFor(shape As IRenderableShape) As SkeletonInstance Implements ISkeletonResolver.ResolveFor
        Return SkeletonInstance.Default
    End Function
End Class

''' <summary>
''' Resolver that returns the same caller-supplied <see cref="SkeletonInstance"/> for every shape.
''' The caller is fully responsible for the instance state (LoadFromKey + PrepareForShapes +
''' MergeAdditionalSkeleton + ApplyPose) BEFORE handing it over. <see cref="ResolveSkeleton"/>
''' is a no-op. Use this for single-actor scenes that want a distinct instance from
''' <see cref="SkeletonInstance.Default"/> (e.g. NPC previews with per-NPC bone multipliers).
''' </summary>
Public Class SingleInstanceSkeletonResolver
    Implements ISkeletonResolver

    Private ReadOnly _instance As SkeletonInstance

    Public Sub New(instance As SkeletonInstance)
        ArgumentNullException.ThrowIfNull(instance)
        _instance = instance
    End Sub

    Public ReadOnly Property Instance As SkeletonInstance
        Get
            Return _instance
        End Get
    End Property

    Public Sub ResolveSkeleton(shapes As IEnumerable(Of IRenderableShape)) Implements ISkeletonResolver.ResolveSkeleton
        ' No-op: instance is pre-prepared (load + merges + cloth-inject + ApplyPose) by caller.
    End Sub

    Public Function ResolveFor(shape As IRenderableShape) As SkeletonInstance Implements ISkeletonResolver.ResolveFor
        Return _instance
    End Function
End Class

''' <summary>
''' Resolver that maps each shape to its own <see cref="SkeletonInstance"/>. Use this when
''' rendering shapes that need DIFFERENT skeletons and/or poses in the same scene — e.g. two
''' NPCs with distinct race bone-multipliers, body+robot extension+face merges, or any
''' multi-actor composition. The caller fully prepares each instance (load + merges +
''' ApplyPose) BEFORE handing the map over.
''' </summary>
Public Class MultiInstanceSkeletonResolver
    Implements ISkeletonResolver

    Private ReadOnly _map As IReadOnlyDictionary(Of IRenderableShape, SkeletonInstance)
    Private ReadOnly _fallback As SkeletonInstance

    ''' <param name="map">Shape → SkeletonInstance lookup. Shapes not in the map fall back to
    ''' <paramref name="fallback"/> (or <see cref="SkeletonInstance.Default"/> if Nothing).</param>
    ''' <param name="fallback">Optional default instance for shapes not present in <paramref name="map"/>.</param>
    Public Sub New(map As IReadOnlyDictionary(Of IRenderableShape, SkeletonInstance), Optional fallback As SkeletonInstance = Nothing)
        ArgumentNullException.ThrowIfNull(map)
        _map = map
        _fallback = fallback
    End Sub

    Public Sub ResolveSkeleton(shapes As IEnumerable(Of IRenderableShape)) Implements ISkeletonResolver.ResolveSkeleton
        ' No-op: each instance is pre-prepared by the caller.
    End Sub

    Public Function ResolveFor(shape As IRenderableShape) As SkeletonInstance Implements ISkeletonResolver.ResolveFor
        Dim inst As SkeletonInstance = Nothing
        If _map.TryGetValue(shape, inst) AndAlso inst IsNot Nothing Then Return inst
        Return If(_fallback, SkeletonInstance.Default)
    End Function
End Class

' ──────────────────────────────────────────────────────────────────────
'  Pull-based pipeline types
' ──────────────────────────────────────────────────────────────────────

''' <summary>
''' Flags indicating what changed since the last pipeline execution.
''' Apps set these via RenderIntent.MarkDirty(); the pipeline reads them to decide work.
''' Multiple flags combine naturally: Pose Or Morphs = pose changed AND morphs need reapply.
''' </summary>
<Flags>
Public Enum RenderDirtyFlags
    None = 0
    ''' <summary>Geometry source changed — full reload (clean, skeleton, extract, upload).</summary>
    Shapes = 1
    ''' <summary>Pose changed — recompute bone matrices, re-prepare skeleton.</summary>
    Pose = 2
    ''' <summary>Morph weights changed — reapply morph plan per mesh.</summary>
    Morphs = 4
    ''' <summary>Textures need reprocessing (material change, texture swap).</summary>
    Textures = 8
    ''' <summary>Camera needs reset (new shapes, pose change).</summary>
    Camera = 16
    ''' <summary>Force full reload regardless of state diffing.</summary>
    Force = 32
End Enum

''' <summary>What a preview shows for its current request (PreviewControl.RenderState): THE observable a host that waits for "drawn"
''' waits on - it leaves Loading for Ready or Failed, never stays Loading after a failure.</summary>
Public Enum PreviewRenderState
    ''' <summary>The request has not run yet, or its textures are still loading.</summary>
    Loading = 0
    ''' <summary>The request ran and its texture set is ready.</summary>
    Ready = 1
    ''' <summary>A step of the request's run threw: the preview shows the card (PreviewControl.RenderFailure) until a content change of
    ''' the host (RenderIntent.ContentChanges).</summary>
    Failed = 2
End Enum

''' <summary>A frame readout (PreviewControl.CaptureBitmap, CaptureSceneLinear, FrameNotices) asked for while the preview shows a render
''' failure's card: there is no scene to read. The message is the card ("Render failed: reason").</summary>
Public NotInheritable Class RenderFailedException
    Inherits Exception
    Public Sub New(card As String)
        MyBase.New(card)
    End Sub
End Class

''' <summary>
''' Declarative render intent — the pull-based pipeline's input.
''' Apps set WHAT changed (dirty flags) and provide resolvers for HOW to handle it.
''' One instance per PreviewControl. Mutate, then call ctrl.InvalidateRender().
''' The timer-driven pipeline consumes it on the next tick.
'''
''' Pose state lives in the per-shape <see cref="SkeletonInstance"/> (via
''' <see cref="SkeletonInstance.ApplyPose"/>) — not in this intent. Callers signal pose
''' changes via <see cref="MarkDirty"/>(<see cref="RenderDirtyFlags.Pose"/>) optionally
''' restricted to specific shapes via <see cref="DirtyShapes"/>.
''' </summary>
Public Class RenderIntent
    ' ── Input state (set by apps) ──
    Public Property Shapes As IEnumerable(Of IRenderableShape)
    ''' <summary>The NIFs the host built <see cref="Shapes"/> from (S5 X16, s5_propuesta.md 267 / 389: a Skyrim SE sky NIF loads, is not
    ''' drawn and the frame says so). The shapes the loader leaves out of each of them (NifRenderableShape.UntakenShapesOf, the one
    ''' producer Nif Explorer and Create from NIF read too) go to the frame's notice together with those of the shapes' own NIFs, also
    ''' when a NIF gives no shape at all: a scene with no shape but with shapes left out is not empty - it loads nothing and its frame
    ''' carries the notice. Nothing (default) = only the shapes' own NIFs. Set with <see cref="Shapes"/> by every host that loads NIFs.</summary>
    Public Property SourceNifs As IEnumerable(Of Nifcontent_Class_Manolo)
    Public Property FloorOffset As Double = 0
    Public Property ResetCamera As Boolean = True
    Public Property RecalculateNormals As Boolean = True
    ''' <summary>The view draws, for editing, the shapes the game builds no pass for because of their material alpha 0 (C2 v3 L5,
    ''' MaterialData.PreviewAlpha): True in a piece / picker / record-editor view, where what the user picks or edits has to be seen;
    ''' False (default) in a composite view - an NPC or an outfit as the game shows it, a bake, a gate scene -, where they are not
    ''' drawn, as in the game (L1c). The frame's notice lists them either way. Set once by the host right after it creates the
    ''' control; ClearDirty does not touch it (user rule: composite = fidelity, piece / picker = editable with a notice).</summary>
    Public Property DrawEngineSkippedForEditing As Boolean = False

    ''' <summary>The view draws an actor's 3D (the NPC view): Skyrim SE's load of an actor's 3D sets flag 40 on all of it (0x1402EA5CD..5DA -&gt; 0x1414E81F0(node, 0x28, 1, 0), inside
    ''' 0x1402E9EE0), so every lighting shape takes technique bit 22 CharacterLight (s1_re.md 6, P5). False (default): a loose piece takes it only from its own NIF. Set once by the host
    ''' right after it creates the control; ClearDirty does not touch it.</summary>
    Public Property EngineActorView As Boolean = False

    ' ── Pluggable resolvers (Nothing = skip that step) ──
    Public Property SkeletonResolver As ISkeletonResolver
    ''' <summary>Provee la geometría BASE pre-skin de un shape antes de aplicar los morphs.
    ''' <c>Nothing</c> (default) = la base es la del NIF, comportamiento de siempre.
    ''' Ver <see cref="IBaseGeometryProvider"/> para el contrato completo.</summary>
    Public Property BaseGeometryProvider As IBaseGeometryProvider
    Public Property MorphResolver As IMorphResolver
    Public Property GeometryModifiers As List(Of IGeometryModifier)

    ' ── Optional callback for async texture prefetch before geometry load ──
    Public Property TexturePrefetchAction As Action

    ''' <summary>Texto que el pipeline deja en pantalla cuando <see cref="Shapes"/> viene vacío
    ''' (camino "no hay nada que dibujar"): limpia el modelo y pinta este cartel. <c>Nothing</c>
    ''' (default) = "Empty". Es estado POR RENDER: <see cref="ClearDirty"/> lo devuelve a Nothing,
    ''' igual que <see cref="PreserveTextureCache"/>, así un cartel puntual ("Unreadable...") no
    ''' se hereda al siguiente vaciado.</summary>
    Public Property EmptyStatusText As String = Nothing

    ''' <summary>One-shot callback invoked exactly once when this render's textures are ready
    ''' (<see cref="PreviewModel.SettlePostTextureUploadHook"/>, after every pipeline run whichever way it ends: right then when
    ''' nothing is left to load, else on the frame <see cref="PreviewModel.TexturesReady"/> becomes True - ProcessPendingTextureUploads).
    ''' Receives the <see cref="PreviewModel"/> so the callback can read / mutate
    ''' <c>Textures_Dictionary</c> entries that just got their GL TexIDs assigned.
    ''' <para>Use case: post-texture-bake passes (face tint compositor, skin softlight, body
    ''' morph diffuse bake) that mutate already-uploaded GL textures. Symmetric counterpart of
    ''' <see cref="TexturePrefetchAction"/> (which fires BEFORE texture loading starts).</para>
    ''' <para>Mutation contract: the callback MAY replace <c>Textures_Dictionary[path].Texture_ID</c>
    ''' (delete old, gen new). The pipeline calls <see cref="PreviewModel.MarkRenderBucketsDirty"/>
    ''' immediately after the callback returns, so any mesh sort by Texture_ID is rebuilt next
    ''' frame.</para>
    ''' <para>Lifecycle: NOT cleared by <see cref="ClearDirty"/> — survives across the pipeline
    ''' execution that triggers texture loading, until it fires on the textures being ready or
    ''' <see cref="PostTextureUploadTimeoutMs"/> elapses, whichever comes first. After firing
    ''' (or timing out) the property is reset to Nothing automatically; the caller registers a
    ''' fresh action per render that needs post-texture work.</para>
    ''' <para>Cases, each firing it once: a new load (on the frame its textures are uploaded); the same scene
    ''' reloaded while its load is in flight (on the frame that load's textures are uploaded - the reload does
    ''' not make them ready); a scene swap that cancels the loads (for the new scene's textures, its watchdog
    ''' restarted); a preserved or warm texture cache, or an empty scene (after the pipeline run: nothing to wait for). A run a
    ''' step throws in (the failure policy: the card "Render failed: reason", no run again until the host changes something) does
    ''' not fire it: it stays registered and the next run that completes settles it, its watchdog restarted.</para></summary>
    Public Property PostTextureUploadAction As Action(Of PreviewModel)

    ''' <summary>Watchdog timeout (ms) for <see cref="PostTextureUploadAction"/>. If the
    ''' textures are not ready by this deadline - counted from the end of the pipeline run that left the
    ''' hook waiting, restarted by the render after a cancellation of the loads - (BA2 corrupt,
    ''' FilesDictionary miss, a load that never finishes), the pipeline invokes
    ''' <see cref="PostTextureUploadTimeoutAction"/> instead of the success action and clears
    ''' both. 0 disables the watchdog (action waits forever).</summary>
    Public Property PostTextureUploadTimeoutMs As Integer = 7200

    ''' <summary>Fallback callback invoked instead of <see cref="PostTextureUploadAction"/> when
    ''' the watchdog deadline elapses without textures becoming ready. Typical use: reveal hidden
    ''' shapes so the user sees an untinted preview rather than a permanently-blank canvas.
    ''' Like the success action, this is one-shot and reset to Nothing after firing.</summary>
    Public Property PostTextureUploadTimeoutAction As Action(Of PreviewModel)

    ''' <summary>When True, full reload preserves the GL texture cache + Textures_Dictionary +
    ''' raw bytes cache across the swap. See <see cref="RenderRequest.PreserveTextureCache"/>
    ''' for trade-off details. Reset to False by <see cref="ClearDirty"/> — it's per-render
    ''' state, not an accumulating mode flag.</summary>
    Public Property PreserveTextureCache As Boolean = False

    ' ── Dirty flags + per-shape granularity ──
    Private _dirty As RenderDirtyFlags = RenderDirtyFlags.None

    Public ReadOnly Property DirtyFlags As RenderDirtyFlags
        Get
            Return _dirty
        End Get
    End Property

    ''' <summary>Optional subset of shapes affected by the current Pose/Morphs/Textures dirty
    ''' flags. Empty means "all shapes" (default — backward compatible). Populate to limit
    ''' recompute to specific shapes (typical multi-actor case where only one actor changed
    ''' pose). Cleared by <see cref="ClearDirty"/>.</summary>
    Public ReadOnly Property DirtyShapes As New HashSet(Of IRenderableShape)

    ''' <summary>True iff <paramref name="shape"/> should be processed for the current dirty
    ''' flags: empty <see cref="DirtyShapes"/> means all shapes pass; otherwise only shapes
    ''' present in the set pass.</summary>
    Public Function IsShapeDirty(shape As IRenderableShape) As Boolean
        If DirtyShapes.Count = 0 Then Return True
        Return DirtyShapes.Contains(shape)
    End Function

    ''' <summary>The dirty flags that change WHAT the preview shows - shapes, morphs, textures (materials included), a forced reload (the
    ''' apps' settings changes mark it) -: a content change of the host. Pose and Camera change how it is viewed, not what. Census of
    ''' <see cref="RenderDirtyFlags"/>: None, Shapes, Pose, Morphs, Textures, Camera, Force.</summary>
    Public Const ContentChanges As RenderDirtyFlags = RenderDirtyFlags.Shapes Or RenderDirtyFlags.Morphs Or RenderDirtyFlags.Textures Or RenderDirtyFlags.Force

    ''' <summary>Counts the host's content changes (a MarkDirty carrying a <see cref="ContentChanges"/> flag): a standing render failure
    ''' runs again only once this moved (PreviewControl.ExecuteRenderPipeline) - a pose or camera change never re-runs it.</summary>
    Public ReadOnly Property ContentSerial As Integer
        Get
            Return _contentSerial
        End Get
    End Property
    Private _contentSerial As Integer = 0

    ''' <summary>The one count of a MarkDirty: a content change moves <see cref="ContentSerial"/>.</summary>
    Private Sub CountChange(flags As RenderDirtyFlags)
        Dim content = (flags And ContentChanges) <> RenderDirtyFlags.None
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("render-failure-view-retries") Then content = True   ' the round-4 law: every MarkDirty
#End If
        If content Then _contentSerial += 1
    End Sub

    ''' <summary>Accumulate dirty flags (OR semantics — never clears existing flags).</summary>
    Public Sub MarkDirty(flags As RenderDirtyFlags)
        _dirty = _dirty Or flags
        CountChange(flags)
    End Sub

    ''' <summary>Mark dirty flags AND restrict the affected shapes. Useful for multi-actor
    ''' setups where only a subset of shapes changed pose/morphs. Subsequent calls accumulate
    ''' both flags (OR) and shapes (UnionWith).</summary>
    Public Sub MarkDirty(flags As RenderDirtyFlags, ParamArray shapes As IRenderableShape())
        _dirty = _dirty Or flags
        If shapes IsNot Nothing Then DirtyShapes.UnionWith(shapes)
        CountChange(flags)
    End Sub

    ''' <summary>Mark dirty flags AND restrict the affected shapes (collection overload).</summary>
    Public Sub MarkDirty(flags As RenderDirtyFlags, shapes As IEnumerable(Of IRenderableShape))
        _dirty = _dirty Or flags
        If shapes IsNot Nothing Then DirtyShapes.UnionWith(shapes)
        CountChange(flags)
    End Sub

    ''' <summary>Clear all dirty flags + shape subset after pipeline execution. Also resets
    ''' <see cref="PreserveTextureCache"/> back to False so the next render starts from the
    ''' safe default — opt-in must be explicit per-render.
    ''' <para>Does NOT touch <see cref="PostTextureUploadAction"/>,
    ''' <see cref="PostTextureUploadTimeoutAction"/> or <see cref="PostTextureUploadTimeoutMs"/>:
    ''' those have their own one-shot lifecycle managed by the post-texture-upload watchdog
    ''' inside the render loop, because the moment that fires them (this render's textures ready,
    ''' PreviewModel.SettlePostTextureUploadHook) comes asynchronously after this method has already
    ''' returned (background texture load completes over several frames).</para></summary>
    Public Sub ClearDirty()
        _dirty = RenderDirtyFlags.None
        DirtyShapes.Clear()
        PreserveTextureCache = False
        EmptyStatusText = Nothing
    End Sub

    ''' <summary>True if any dirty flag is set — the pipeline has work to do.</summary>
    Public ReadOnly Property HasWork As Boolean
        Get
            Return _dirty <> RenderDirtyFlags.None
        End Get
    End Property
End Class

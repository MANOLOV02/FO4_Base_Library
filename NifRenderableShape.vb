Imports NiflySharp
Imports NiflySharp.Blocks
Imports NiflySharp.Structs

''' <summary>
''' Lightweight IRenderableShape implementation that wraps any supported NIF shape directly
''' from a loaded NIF file.  No SliderSet/OSP dependency.  Used by NPC Manager and any consumer
''' that renders raw NIFs.
'''
''' Polymorphism: the constructor takes INiShape (BSTriShape, BSSubIndexTriShape,
''' BSDynamicTriShape, BSSegmentedTriShape, BSMeshLODTriShape, NiTriShape, BSLODTriShape) and
''' instantiates the matching IShapeGeometry adapter via ShapeGeometryFactory.  The factory
''' filter mirrors Nifcontent_Class_Manolo.SupportedShape — anything that returns True there
''' will produce a working renderable here.
''' </summary>
Public Class NifRenderableShape
    Implements IRenderableShape
    Implements IRuntimeSkinOverride

    Private ReadOnly _nif As Nifcontent_Class_Manolo
    Private ReadOnly _shape As INiShape
    Private ReadOnly _geometry As IShapeGeometry
    Private ReadOnly _index As Integer
    Private _bones As IReadOnlyList(Of NiNode)
    Private _boneTransforms As IReadOnlyList(Of Transform_Class)
    Private _material As Nifcontent_Class_Manolo.RelatedMaterial_Class

    ' Runtime synthetic skin override (see IRuntimeSkinOverride). Populated by
    ' ApplySyntheticAnchorSkin. When set, ShapeBones / ShapeBoneTransforms / IsSkinned
    ' return the synthetic data instead of the NIF-resolved data from ResolveSkinData.
    Private _syntheticBones As IReadOnlyList(Of NiNode)
    Private _syntheticTransforms As IReadOnlyList(Of Transform_Class)

    ' Whether the source NIF declares cloth physics (BSClothExtraData). The NIF is immutable
    ' for this shape's lifetime, so the block scan runs once in the constructor and the result
    ' is cached here instead of re-scanning Blocks on every HasPhysics access.
    Private ReadOnly _hasPhysics As Boolean

    Public Sub New(nif As Nifcontent_Class_Manolo, shape As INiShape, index As Integer)
        ArgumentNullException.ThrowIfNull(nif)
        ArgumentNullException.ThrowIfNull(shape)
        _nif = nif
        _shape = shape
        _geometry = ShapeGeometryFactory.[For](shape, nif)
        _index = index
        ResolveSkinData()
        _material = nif.GetRelatedMaterial(shape)
        _hasPhysics = nif.Blocks IsNot Nothing AndAlso nif.Blocks.Any(Function(b) TypeOf b Is BSClothExtraData)
    End Sub

    ''' <summary>
    ''' Resolves the shape's bone palette (NiNode list) and the per-bone bind transforms.
    ''' Per-vertex bone weights/indices are NOT resolved here — those live in
    ''' IShapeGeometry.GetSkinning() (BSTriShape inline or NiSkinPartition expansion).
    ''' </summary>
    Private Sub ResolveSkinData()
        Dim skin = NifSkin
        If skin Is Nothing Then
            _bones = New List(Of NiNode)
            _boneTransforms = New List(Of Transform_Class)
            Return
        End If

        ' Resolve bones: the links that name a node (EngineSkinLaw.ResolvedBones, the one reading of every host)
        _bones = EngineSkinLaw.ResolvedBones(_nif, skin)

        ' Resolve bone transforms: the bind of each bone as the file has it (EngineSkinLaw.BoneDataTransforms, the one reading of every host:
        ' BSSkin::Instance -> its BSSkin::BoneData, NiSkinInstance / BSDismemberSkinInstance -> its NiSkinData)
        Dim transforms = EngineSkinLaw.BoneDataTransforms(_nif, skin)
        _boneTransforms = transforms
        _boneTransformsOriginal = transforms   ' bind AUTORADO original (para rebind agnóstico; nunca se muta)
    End Sub

    ' --- IRenderableShape Implementation ---

    Public ReadOnly Property ShapeName As String Implements IRenderableShape.ShapeName
        Get
            Return If(_shape?.Name?.String, "")
        End Get
    End Property

    Public ReadOnly Property ShapeTarget As String Implements IRenderableShape.ShapeTarget
        Get
            Return ShapeName
        End Get
    End Property

    Public ReadOnly Property ShapeIndex As Integer Implements IRenderableShape.ShapeIndex
        Get
            Return _index
        End Get
    End Property

    Public ReadOnly Property NifContent As Nifcontent_Class_Manolo Implements IRenderableShape.NifContent
        Get
            Return _nif
        End Get
    End Property

    Public ReadOnly Property NifShape As INiShape Implements IRenderableShape.NifShape
        Get
            Return _shape
        End Get
    End Property

    Public ReadOnly Property Geometry As IShapeGeometry Implements IRenderableShape.Geometry
        Get
            Return _geometry
        End Get
    End Property

    Public ReadOnly Property NifSkin As INiSkin Implements IRenderableShape.NifSkin
        Get
            If _shape Is Nothing OrElse _shape.SkinInstanceRef Is Nothing OrElse _shape.SkinInstanceRef.Index = -1 Then Return Nothing
            If _shape.SkinInstanceRef.Index >= _nif.Blocks.Count Then Return Nothing
            Return TryCast(_nif.Blocks(_shape.SkinInstanceRef.Index), INiSkin)
        End Get
    End Property

    Public ReadOnly Property NifShader As INiShader Implements IRenderableShape.NifShader
        Get
            Return _nif.GetShader(_shape)
        End Get
    End Property

    ''' <summary>Los DEFAULTS del canónico. Este envoltorio representa una shape de un NIF suelto, sin
    ''' un <c>&lt;Shape&gt;</c> de un .osp detrás de donde leer los atributos, así que se comporta como un
    ''' <c>&lt;Shape&gt;</c> que no los declara: <c>SliderSet.cpp:255-257</c> arranca en false / true.
    ''' Ver <see cref="IRenderableShape.LockNormals"/>.</summary>
    Public ReadOnly Property LockNormals As Boolean Implements IRenderableShape.LockNormals
        Get
            Return False
        End Get
    End Property

    ''' <summary>Ver <see cref="IRenderableShape.SmoothSeamNormals"/>. Default del canónico: True.</summary>
    Public ReadOnly Property SmoothSeamNormals As Boolean Implements IRenderableShape.SmoothSeamNormals
        Get
            Return True
        End Get
    End Property

    ''' <summary>Ver <see cref="IRenderableShape.IsHelperShape"/> para la ley y las fuentes.
    ''' Sólo <c>Flags_ui</c>: <c>_flags_us</c> únicamente se serializa con <c>StreamVersion &lt;= 26</c>
    ''' (Morrowind) — FO4 (130), SSE (100) y Oldrim (83) van todos por el uint32.</summary>
    Public ReadOnly Property IsHelperShape As Boolean Implements IRenderableShape.IsHelperShape
        Get
            Return NifSceneVisibility.HelperParaElMotor(Me)
        End Get
    End Property

    ''' <summary>Ver <see cref="IRenderableShape.IsHiddenInFile"/>.</summary>
    Public ReadOnly Property IsHiddenInFile As Boolean Implements IRenderableShape.IsHiddenInFile
        Get
            Return NifSceneVisibility.OcultaEnElArchivo(_shape, NifShader)
        End Get
    End Property

    Public ReadOnly Property ShapeBones As IReadOnlyList(Of NiNode) Implements IRenderableShape.ShapeBones
        Get
            ' Synthetic override: return injected anchor bone instead of NIF-resolved palette.
            Return If(_syntheticBones, _bones)
        End Get
    End Property

    Public ReadOnly Property ShapeBoneTransforms As IReadOnlyList(Of Transform_Class) Implements IRenderableShape.ShapeBoneTransforms
        Get
            Return If(_syntheticTransforms, _boneTransforms)
        End Get
    End Property

    ''' <summary>Bind AUTORADO original del NIF (capturado en el ctor; NUNCA se muta). El rebind computa
    ''' newBind SIEMPRE desde acá ⇒ agnóstico/idempotente: recomputar N veces da lo mismo.</summary>
    Private _boneTransformsOriginal As IReadOnlyList(Of Transform_Class)
    Public ReadOnly Property AuthoredBoneTransforms As IReadOnlyList(Of Transform_Class)
        Get
            Return If(_boneTransformsOriginal, _boneTransforms)
        End Get
    End Property
    ''' <summary>Reemplaza el bind de render por el rebind (opción B). SkinningHelper lee ShapeBoneTransforms
    ''' (= esto). El autorado queda intacto en AuthoredBoneTransforms para recomputar.</summary>
    Public Sub SetChunkRebindTransforms(newBinds As IReadOnlyList(Of Transform_Class))
        If newBinds Is Nothing Then Return
        _boneTransforms = newBinds
    End Sub

    Public ReadOnly Property ShapeMaterial As Nifcontent_Class_Manolo.RelatedMaterial_Class Implements IRenderableShape.ShapeMaterial
        Get
            Return _material
        End Get
    End Property

#If DEBUG Then
    ''' <summary>GATE ONLY (ShadowGate --wire-layer [wl-form]): this shape with another material (an overlay layer's).</summary>
    Friend Sub GateSetMaterial(material As Nifcontent_Class_Manolo.RelatedMaterial_Class)
        _material = material
    End Sub
#End If

    Public ReadOnly Property IsSkinned As Boolean Implements IRenderableShape.IsSkinned
        Get
            ' Synthetic runtime override: a shape that's unskinned in the NIF but had
            ' ApplySyntheticAnchorSkin called on it reports as skinned for the downstream
            ' pipeline. See IRuntimeSkinOverride.
            If _syntheticBones IsNot Nothing Then Return True
            ' skin sin huesos (17-dec-2026): the engine's skin, the block's skin link (EngineSkinLaw.HasSkin) - not the vertex desc's Skinned
            ' bit (NiflySharp's BSTriShape.IsSkinned), which only lays out the input
#If DEBUG Then
            ' ParityGate skin-law [skin-scol] directed mutant: "has a skin" read from the vertex desc's Skinned bit (the law before the task)
            If Fo4GBufferConstants.GateMutantOn("skin-vertex-desc") Then Return _shape IsNot Nothing AndAlso _shape.IsSkinned
#End If
            Return EngineSkinLaw.HasSkin(_nif, _shape)
        End Get
    End Property

    ' ─────────────── IRuntimeSkinOverride ───────────────
    Public ReadOnly Property HasSyntheticSkin As Boolean Implements IRuntimeSkinOverride.HasSyntheticSkin
        Get
            Return _syntheticBones IsNot Nothing
        End Get
    End Property

    ''' <summary>
    ''' Inject runtime synthetic skin tying the entire shape to a single anchor bone
    ''' (weight 1.0 to bone 0 for every vertex). Does NOT mutate the NIF. After this call:
    '''   - ShapeBones returns [anchorBone]
    '''   - ShapeBoneTransforms returns [bindTransform]
    '''   - IsSkinned returns True
    '''   - Geometry.GetSkinning returns synthetic per-vertex data
    '''   - Geometry.IsSkinned returns True
    ''' </summary>
    Public Sub ApplySyntheticAnchorSkin(anchorBone As NiNode, bindTransform As Transform_Class) Implements IRuntimeSkinOverride.ApplySyntheticAnchorSkin
        ArgumentNullException.ThrowIfNull(anchorBone)
        ArgumentNullException.ThrowIfNull(bindTransform)
        If _geometry Is Nothing Then Throw New InvalidOperationException("Shape geometry is null")

        _syntheticBones = New List(Of NiNode) From {anchorBone}
        _syntheticTransforms = New List(Of Transform_Class) From {bindTransform}

        ' Build per-vertex synthetic skin data: every vertex weighted 1.0 to bone 0.
        Dim vc As Integer = _geometry.VertexCount
        Dim idx(vc * 4 - 1) As Byte                ' all zeros — bone palette index 0
        Dim wgt(vc * 4 - 1) As System.Half          ' slot 0 = 1.0, slots 1-3 = 0.0
        Dim one As System.Half = CType(1.0F, System.Half)
        For i = 0 To vc - 1
            wgt(i * 4) = one
        Next

        _geometry.SetSyntheticSkinning(New ShapeSkinningData With {
            .BoneIndices = idx,
            .BoneWeights = wgt,
            .WeightsPerVertex = 4,
            .VertexCount = vc,
            .BoneRefIndices = New Integer() {0}
        })
    End Sub

    Private _escalaPorHueso As BoneScaleArray.EntradaDeEscala()

    ''' <summary>pre-S7 paso 11: see IRuntimeSkinOverride.EscalaPorHueso.</summary>
    Public ReadOnly Property EscalaPorHueso As BoneScaleArray.EntradaDeEscala() Implements IRuntimeSkinOverride.EscalaPorHueso
        Get
            Return _escalaPorHueso
        End Get
    End Property

    ''' <summary>pre-S7 paso 11: the setter <c>0x1416D8570</c> keeps the array only when its count is the skin's bone count
    ''' (<c>[skin+0x38]</c>); otherwise it writes nothing (analisis_huesos §3.1). The same here against ShapeBones.</summary>
    Public Sub PonerEscalaPorHueso(arreglo As BoneScaleArray.EntradaDeEscala()) Implements IRuntimeSkinOverride.PonerEscalaPorHueso
        If arreglo IsNot Nothing AndAlso arreglo.Length <> ShapeBones.Count Then Return
        _escalaPorHueso = arreglo
    End Sub

    Private _wholeMount As GameAttachLaw.WholeMountResult?

    ''' <summary>S5 F2 P2 (L2): see IRuntimeSkinOverride.WholeMountResult.</summary>
    Public ReadOnly Property WholeMountResult As GameAttachLaw.WholeMountResult? Implements IRuntimeSkinOverride.WholeMountResult
        Get
            Return _wholeMount
        End Get
    End Property

    Public Sub RecordWholeMount(result As GameAttachLaw.WholeMountResult) Implements IRuntimeSkinOverride.RecordWholeMount
        _wholeMount = result
    End Sub

    Private _artObjectHang As IReadOnlyList(Of (Node As NiAVObject, Anchor As String))

    ''' <summary>See IRuntimeSkinOverride.ArtObjectHang.</summary>
    Public ReadOnly Property ArtObjectHang As IReadOnlyList(Of (Node As NiAVObject, Anchor As String)) Implements IRuntimeSkinOverride.ArtObjectHang
        Get
            Return _artObjectHang
        End Get
    End Property

    Public Sub RecordArtObjectHang(hang As IReadOnlyList(Of (Node As NiAVObject, Anchor As String))) Implements IRuntimeSkinOverride.RecordArtObjectHang
        _artObjectHang = hang
    End Sub

    Private _connectPointNotHung As String

    ''' <summary>pre-S7 paso 4: see IRuntimeSkinOverride.ConnectPointNotHung.</summary>
    Public ReadOnly Property ConnectPointNotHung As String Implements IRuntimeSkinOverride.ConnectPointNotHung
        Get
            Return _connectPointNotHung
        End Get
    End Property

    Public Sub RecordConnectPointNotHung(pieceAndCause As String) Implements IRuntimeSkinOverride.RecordConnectPointNotHung
        _connectPointNotHung = pieceAndCause
    End Sub

    Public ReadOnly Property HasPhysics As Boolean Implements IRenderableShape.HasPhysics
        Get
            Return _hasPhysics
        End Get
    End Property

    ' --- Display Flags (defaults for NPC rendering) ---
    Public Property ShowTexture As Boolean = True Implements IRenderableShape.ShowTexture
    Public Property ShowMask As Boolean = False Implements IRenderableShape.ShowMask
    Public Property ShowWeight As Boolean = False Implements IRenderableShape.ShowWeight
    Public Property ShowVertexColor As Boolean = True Implements IRenderableShape.ShowVertexColor
    Private _renderHide As Boolean
    ''' <summary>Out of the view: what the host hides, and an art object of the actor with «Render effects / art objects» off - the whole of what the game hangs on it (Nifcontent_Class_Manolo.IsActorEffect) -, read each time.</summary>
    Public Property RenderHide As Boolean Implements IRenderableShape.RenderHide
        Get
#If DEBUG Then
            ' EstadoAbGate and ShadowGate --render-effects' directed mutant
            If Fo4GBufferConstants.GateMutantOn("effects-box-ignored") Then Return _renderHide
#End If
            Return _renderHide OrElse (NifContent IsNot Nothing AndAlso NifContent.IsActorEffect AndAlso Not Config_App.RenderEffectsEfectivo())
        End Get
        Set(value As Boolean)
            _renderHide = value
        End Set
    End Property
    Public Property Wireframe As Boolean = False Implements IRenderableShape.Wireframe
    Public Property Wirecolor As Color = Color.LightGray Implements IRenderableShape.Wirecolor
    Public Property WireAlpha As Single = 0.5F Implements IRenderableShape.WireAlpha
    Public Property TintColor As Color = Color.White Implements IRenderableShape.TintColor
    Public Property ApplyZaps As Boolean = False Implements IRenderableShape.ApplyZaps
    Public Property CoveredSlotsMask As UInteger = 0 Implements IRenderableShape.CoveredSlotsMask
    ''' <summary>Ola 7b: the path the NIF was read from (a FilesDictionary key or a file), when the host knows it; Nothing otherwise.</summary>
    Public Property SourcePath As String
    Private _gameAttach As GameAttachKind = GameAttachKind.Unknown
    ''' <summary>See <see cref="IRenderableShape.GameAttach"/>.</summary>
    Public Property GameAttach As GameAttachKind Implements IRenderableShape.GameAttach
        Get
#If DEBUG Then
            ' ParityGate fo4-attach-law directed mutant: a shape no host declared is worn by default.
            If _gameAttach = GameAttachKind.Unknown AndAlso Fo4GBufferConstants.GateMutantOn("ga-default-biped") Then Return GameAttachLaw.Resolve(SourcePath, NifContent, GameAttachKind.BipedWorn)
#End If
            Return GameAttachLaw.Resolve(SourcePath, NifContent, _gameAttach)
        End Get
        Set(value As GameAttachKind)
            _gameAttach = value
        End Set
    End Property
    ''' <summary>S5 F2.1, see <see cref="IRenderableShape.ActorAssembly"/>: Loose (the default) until a host that assembles an actor writes
    ''' the fact (NPC Manager); Nif Explorer and the pickers leave it Loose.</summary>
    Public Property ActorAssembly As ActorAssembly = ActorAssembly.Loose Implements IRenderableShape.ActorAssembly
    ''' <summary>S5 F7g (D-S5-20): see <see cref="IRenderableShape.ConnectPointMount"/>. NPC Manager writes it for a connect point's chunk;
    ''' Nothing elsewhere.</summary>
    Public Property ConnectPointMount As ConnectPointMount Implements IRenderableShape.ConnectPointMount
    ''' <summary>Ola SSE S6 3.5b: see <see cref="IRenderableShape.EngineDynamicLoad"/>. NPC Manager writes it for a worn piece of Skyrim SE;
    ''' Nothing elsewhere.</summary>
    Public Property EngineDynamicLoad As Boolean? Implements IRenderableShape.EngineDynamicLoad
    ''' <summary>Ver <see cref="IRenderableShape.OccluderConDispositivo"/>. False = sin dispositivo.</summary>
    Public Property OccluderConDispositivo As Boolean = False Implements IRenderableShape.OccluderConDispositivo
    ''' <summary>Ver <see cref="IRenderableShape.OccluderSlotMask"/>. 0 = la raza no reserva ninguno.</summary>
    Public Property OccluderSlotMask As UInteger = 0 Implements IRenderableShape.OccluderSlotMask
    ''' <summary>Ver <see cref="IRenderableShape.OcclusionAsWornItem"/>. False = camino de head part.</summary>
    Public Property OcclusionAsWornItem As Boolean = False Implements IRenderableShape.OcclusionAsWornItem
    Public Property MaskedVertices As New HashSet(Of Integer)() Implements IRenderableShape.MaskedVertices
    ''' <summary>Render-only extra material layers drawn as coplanar decals over this shape's deformed
    ''' geometry (LooksMenu overlays/tattoos). Nothing/empty = no overlay (the default; WM never sets
    ''' it). The app attaches layers in a later phase; treated as empty everywhere when Nothing.</summary>
    Public Property OverlayLayers As IReadOnlyList(Of OverlayMaterialLayer) = Nothing Implements IRenderableShape.OverlayLayers

    ''' <summary>
    ''' Factory: instantiates a NifRenderableShape for every shape in <paramref name="nif"/>
    ''' that Nifcontent_Class_Manolo.SupportedShape and ShapeGeometryFactory both accept.
    ''' Previously this filtered to BSTriShape-only via a TryCast — that filter is gone, so
    ''' NiTriShape and BSLODTriShape are now rendered alongside the BSTriShape family.
    ''' </summary>
    Public Shared Function FromNif(nif As Nifcontent_Class_Manolo, Optional sourcePath As String = Nothing) As List(Of NifRenderableShape)
        Dim result As New List(Of NifRenderableShape)
        Dim idx = 0
        For Each shape In nif.GetShapes()
            If nif.TakesShape(shape) Then
                result.Add(New NifRenderableShape(nif, shape, idx) With {.SourcePath = sourcePath})
                idx += 1
            End If
        Next
        Return result
    End Function

    ''' <summary>Ola 7e: the shapes of <paramref name="nif"/> the loader does not take (Nifcontent_Class_Manolo.TakesShape, the one law: a
    ''' shape it leaves out is a particle system or one with an unsupported shader), each with its name, its NIF block and its frame
    ''' notice - a particle system (7c-1: the preview does not draw particles), a shape with the water shader or the sky shader (both
    ''' games since S5 F5.2; user decisions 20-oct-2026: "Water shader not supported", "Sky shader not supported"). The preview's notice (PreviewModel.LoadShapesParallel / ReportUndrawnShapes) and Nif Explorer's
    ''' status for a NIF with no other shape read them.</summary>
    Friend Shared Function UntakenShapesOf(nif As Nifcontent_Class_Manolo) As List(Of (Name As String, Block As Integer, Id As PreviewModel.FrameNoticeId, Reason As String))
        Dim result As New List(Of (Name As String, Block As Integer, Id As PreviewModel.FrameNoticeId, Reason As String))
        If nif Is Nothing Then Return result
        For Each shape In nif.GetShapes()
            If nif.TakesShape(shape) Then Continue For
            Dim block = -1
            nif.GetBlockIndex(shape, block)
            If TypeOf shape Is NiParticles AndAlso nif.IsActorEffect Then
                ' an actor's art object: said when the game shows them, Info - a thing the preview never draws (user decisions of 28-dec-2026 and 29-dec-2026)
                If ParticleRestLaw.EmitsAtRest(nif, TryCast(shape, NiAVObject)) Then result.Add((shape.Name?.String, block, PreviewModel.FrameNoticeId.ArtObjectParticlesNotDrawn, $"particle system ({shape.GetType().Name})"))
            ElseIf TypeOf shape Is NiParticles Then
                result.Add((shape.Name?.String, block, PreviewModel.FrameNoticeId.ParticleSystemNotDrawn, $"particle system ({shape.GetType().Name})"))
            ElseIf nif.UnsupportedShaderOf(shape) = Nifcontent_Class_Manolo.UnsupportedShader.Water Then
                result.Add((shape.Name?.String, block, PreviewModel.FrameNoticeId.WaterShaderNotSupported, PreviewModel.WaterShaderNotice))
            ElseIf nif.UnsupportedShaderOf(shape) = Nifcontent_Class_Manolo.UnsupportedShader.Sky Then
                result.Add((shape.Name?.String, block, PreviewModel.FrameNoticeId.SkyShaderNotSupported, PreviewModel.SkyShaderNotice))
            Else
                Throw New InvalidOperationException($"{shape.GetType().Name} '{shape.Name?.String}': left out by the loader for no reason it lists")
            End If
        Next
        Return result
    End Function

    ''' <summary>The reason of each shape of <paramref name="nif"/> the loader leaves out (UntakenShapesOf), for a host outside the
    ''' library (Nif Explorer's status for a NIF with no other shape).</summary>
    Public Shared Function UntakenShapeReasons(nif As Nifcontent_Class_Manolo) As List(Of String)
        Return UntakenShapesOf(nif).Select(Function(u) u.Reason).ToList()
    End Function

    ''' <summary>Ola 7e round 4 (r19k-02): the untaken shapes of <paramref name="nif"/> as a host shows them - each reason once, in first-seen
    ''' order, with its count ("Water shader not supported (1), particle system (NiParticleSystem) (3)"); empty when the loader takes
    ''' every shape. One owner for Nif Explorer's status and Wardrobe Manager's Create from NIF.</summary>
    Public Shared Function UntakenShapeSummary(nif As Nifcontent_Class_Manolo) As String
        Return String.Join(", ", UntakenShapeReasons(nif).GroupBy(Function(r) r).Select(Function(g) $"{g.Key} ({g.Count()})"))
    End Function

    ''' <summary>S5 X16: the loader leaves a shape out of one of <paramref name="nifs"/> (UntakenShapesOf): a preview scene built from them
    ''' is not empty even when none of their shapes is taken - its frame says why (RenderIntent.SourceNifs). The one test the pipeline
    ''' and the hosts that decide between loading and clearing the preview read.</summary>
    Public Shared Function LeavesShapesOut(nifs As IEnumerable(Of Nifcontent_Class_Manolo)) As Boolean
        Return nifs IsNot Nothing AndAlso nifs.Any(Function(n) n IsNot Nothing AndAlso UntakenShapesOf(n).Count > 0)
    End Function
End Class

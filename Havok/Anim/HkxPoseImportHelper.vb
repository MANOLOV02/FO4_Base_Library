Option Strict On
Option Explicit On

Imports System.IO
Imports System.Linq
Imports System.Collections.Generic
Imports System.Numerics

''' <summary>
''' Converts a cached Havok animation frame into a Wardrobe Manager delta pose.
''' The animation is parsed once; individual frames can then be previewed cheaply.
''' </summary>
Public NotInheritable Class HkxPoseImportHelper
    Private Sub New()
    End Sub

    Public NotInheritable Class ImportResult
        Public Property Pose As Poses_class
        Public Property AnimationTrackCount As Integer
        Public Property ImportedBoneCount As Integer
        Public Property SkippedMissingLiveBoneCount As Integer
        Public Property SkippedInvalidBindingCount As Integer
        Public Property SkeletonName As String
        Public Property SkeletonSource As String
    End Class

End Class

Public NotInheritable Class HkxPoseImportDiagnostics
    Public Property AnimationDisplayPath As String = ""
    Public Property SkeletonDisplayPath As String = ""
    Public Property MappingStrategy As String = ""
    Public Property SkeletonSource As String = ""
    Public Property SkeletonName As String = ""
    Public Property UsedAnimationTrackNames As Boolean
    Public Property Frames As Integer
    Public Property Tracks As Integer
    Public Property ImportedBones As Integer
    Public Property SkippedMissingLiveBones As Integer
    Public Property SkippedInvalidBindings As Integer
    Public Property MaxDeltaTranslation As Single
    Public Property MaxDeltaRotationDegrees As Single
    Public Property Warning As String = ""

End Class

''' <summary>pre-S7 paso 13 (user decisions of 16-dec, pre_s7\decisiones_usuario.md «16-dic (paso 13)»; the rule of rev12-04 of the bake): why
''' the app does NOT play a clip with which Skyrim SE's binder 0x140B1D750 works on memory it does not define
''' (<see cref="HkxPoseImportSession.MotivoQueSkyrimNoReproduce"/>).</summary>
Public Enum MotivoNoReproducible
    Ninguno = 0
    ''' <summary>The binder reads the clip's track-to-bone array past its end.</summary>
    PistaFueraDelArreglo = 1
    ''' <summary>A negative index: the binder copies the track outside the pose's buffer (and sets a bit outside its bitset).</summary>
    IndiceNegativo = 2
    ''' <summary>A repeated index: the binder takes the pose as complete and leaves a bone unwritten (Skyrim SE: memory it does not define;
    ''' Fallout 4: the sampler's zero, whose rotation the graph then normalizes to NaN).</summary>
    HuesoSinEscribir = 3
    ' The mirror (approved 16-dec; re\espejo\re_espejo.md 3.4): a FLAG_MIRROR clip whose mirrored skeleton or binding makes the game read or
    ' write memory it does not define, in either game (EsqueletoEspejado.Armar, HkxPoseImportSession.MotivoDelEspejo).
    ''' <summary>The character's bonePairMap is longer than its rig: the copy writes past the pair array (Skyrim SE 0x140BFC6E0, Fallout 4
    ''' 0x141541AF0).</summary>
    MapaDeParesLargo = 4
    ''' <summary>A pair outside the rig: building the invariants reads a model transform outside the pose (0x140BFC51A..543, 0x1415418FF..920).</summary>
    ParFueraDelRig = 5
    ''' <summary>A parent that is neither -1 nor before its bone: the model space reads a transform not yet written (0x140A9F510..695,
    ''' 0x1414BA930..A90).</summary>
    PadreFueraDeOrden = 6
    ''' <summary>Fallout 4: the character's partitionPairMap is longer than the rig's partitions (0x141541A70).</summary>
    MapaDeParticionesLargo = 7
    ''' <summary>A track bound to a bone past the rig: the binder reads its pair past the pair map (Skyrim SE 0x140B1D7FF -> 0x140BFC70C,
    ''' Fallout 4 0x1415598DA -> 0x141541B1E).</summary>
    PistaFueraDelMapaDePares = 8
End Enum

''' <summary>pre-S7 paso 13: a clip the app does not play (<see cref="MotivoNoReproducible"/>). Its message is the notice, in English, where the
''' app already tells of a clip it does not play: NPC Manager's log (MainForm.AbortarSeleccionDeClip), Wardrobe Manager's status bar
''' (HkxPoseImport_Form).</summary>
Public NotInheritable Class ClipNoReproducibleException
    Inherits Exception
    Public ReadOnly Property Motivo As MotivoNoReproducible
    ''' <summary>The track the reason is about (-1: none).</summary>
    Public ReadOnly Property Pista As Integer
    ''' <summary>The rig's bone the game would leave unwritten (Nothing for the other reasons).</summary>
    Public ReadOnly Property Hueso As String
    ''' <summary>Where the engine does it, for the log; the message, which the user reads, does not carry it.</summary>
    Public ReadOnly Property Cita As String
    Public Sub New(mensaje As String, motivo As MotivoNoReproducible, pista As Integer, hueso As String, Optional cita As String = "")
        MyBase.New(mensaje)
        Me.Cita = cita
        Me.Motivo = motivo
        Me.Pista = pista
        Me.Hueso = hueso
    End Sub
End Class

Public NotInheritable Class HkxPoseImportSession
    Private ReadOnly _animation As HkxAnimacionDescomprimida_Class
    Private ReadOnly _hkxSkeleton As Havok.Canon.Objects.HkObj_HkaSkeleton
    Private ReadOnly _liveSkeleton As SkeletonInstance
    Private ReadOnly _tracks As List(Of ResolvedTrack)
    Private ReadOnly _baseDiagnostics As HkxPoseImportDiagnostics
    ''' <summary>El clip es un overlay aditivo (GeneradorSincronizado.EsAditivo, el dueño único). Se resuelve UNA vez en
    ''' el constructor y lo leen BuildPose, BuildUnboundBoneWmData y BuildUnboundBoneSamData: una ley, un lugar.</summary>
    Private ReadOnly _esAditivo As Boolean
    ''' <summary>blendHint = 2 (ADDITIVE actual). Decide el ORDEN de composicion: S o add, en vez de add o S.</summary>
    Private ReadOnly _esAditivoActual As Boolean
    ''' <summary>
    ''' ⛔ LA UNICA CACHE DE POSES, Y LA CLAVE LLEVA EL NOMBRE.
    ''' <para>Estaba indexada SOLO por frame, y `HkxAnimationPlayer` tenia ENCIMA una segunda cache
    ''' sobre la misma llamada. El setter de `PoseName` limpiaba la del player "porque las poses
    ''' cacheadas llevan el nombre viejo" — y esta seguia devolviendo la vieja. Camino vivo:
    ''' `HkxPoseImport_Form.vb:319` setea `PoseName` y a la linea siguiente pide `PoseForFrame`.</para>
    ''' </summary>
    Private ReadOnly _previewPoseCache As New Dictionary(Of Integer, HkxPoseImportHelper.ImportResult)
    ''' <summary>El nombre con el que se cachearon las poses de arriba. ⛔ ACOTADA POR FRAMES: la
    ''' clave es el frame y el nombre se guarda aparte; al cambiar el nombre se TIRA la cache entera.
    ''' Meter el nombre en la clave la dejaba sin tope — el nombre sale de un TextBox, asi que cada
    ''' tecla sembraba una generacion entera de poses que no se liberaba en toda la sesion.</summary>
    Private _previewPoseNombre As String = Nothing
    ''' <summary>pre-S7 paso 13 (F1-H6, E1): the live skeleton's <see cref="SkeletonInstance.VersionDeLaMorph"/> the poses above were built
    ''' with. The delta's base carries the bone's Morph layer (<see cref="ArmarPose"/>), so a new Morph throws the cache away, as a new name.</summary>
    Private _previewPoseMorph As Integer = -1
    ''' <summary>The mirror (approved 16-dec): the character's mirrored skeleton when the clip generator has FLAG_MIRROR
    ''' (GeneradorSincronizado.Espejo), Nothing otherwise. With it every track is bound to its bone's pair and mirrored (Create, ArmarPose).</summary>
    Private ReadOnly _espejo As EsqueletoEspejado
    ''' <summary>The binder's byte of the mirrored transform: the clip additive by its binding's blendHint (EsqueletoEspejado.ByteAditivo).</summary>
    Private ReadOnly _aditivoDelEspejo As Boolean
    ''' <summary>Fallout 4, the graph's mirrors (approved 17-dec; GeneradorSincronizado.EspejosDelGrafo, re\espejo\re_espejo.md 6): the
    ''' character's mirrored skeleton the hkbMirrorModifiers use (the binder's same object), Nothing without them.</summary>
    Private ReadOnly _esqueletoDelGrafo As EsqueletoEspejado
    ''' <summary>Each modifier's isAdditive, in the order they apply (empty without them).</summary>
    Private ReadOnly _espejosDelGrafo As Boolean()
    ''' <summary>The clip generator's FLAG_FORCE_DENSE_POSE (read with the graph's mirrors only: re_espejo.md 6.3).</summary>
    Private ReadOnly _poseDensa As Boolean
    ''' <summary>Fallout 4: the binder's copies by index equal the rig's bones, so it writes 1.0 in the final weight (0x1415599A9..9E6) and no
    ''' fill runs afterwards (0x141496DCE..DD3) (<see cref="LigadoPorIndice"/>).</summary>
    Private ReadOnly _ligadoDenso As Boolean
    ''' <summary>The track the binder writes on each rig bone (-1: none), every bone of the rig (ResolveTracks).</summary>
    Private ReadOnly _pistasPorHueso As Integer()
    ''' <summary>The rig's first bone without a parent when the clip is paired (GeneradorSincronizado.Pareado): it stays at the centre, in every
    ''' frame (<see cref="FuenteDelHueso"/>); -1 otherwise.</summary>
    Private ReadOnly _raizAlCentro As Integer = -1
    ''' <summary>The hkVis slots of the rig, Nothing without any; the binding's list of slots and its blendHint, as the clip plays (a paired one by name: neither).</summary>
    Private ReadOnly _ranuras As RanurasHkVis
    Private ReadOnly _ranuraDeCadaPista As List(Of Integer)
    Private ReadOnly _blendHint As Integer

    Private Sub New(animation As HkxAnimacionDescomprimida_Class,
                    hkxSkeleton As Havok.Canon.Objects.HkObj_HkaSkeleton,
                    liveSkeleton As SkeletonInstance,
                    tracks As List(Of ResolvedTrack),
                    diagnostics As HkxPoseImportDiagnostics,
                    generador As GeneradorSincronizado,
                    espejo As EsqueletoEspejado,
                    pistasPorHueso As Integer(),
                    esqueletoDelGrafo As EsqueletoEspejado,
                    espejosDelGrafo As EspejosDelGrafo,
                    ligadoDenso As Boolean)
        _animation = animation
        _hkxSkeleton = hkxSkeleton
        _liveSkeleton = liveSkeleton
        _tracks = tracks
        _baseDiagnostics = diagnostics
        _espejo = espejo
        _pistasPorHueso = pistasPorHueso
        _esqueletoDelGrafo = esqueletoDelGrafo
        _espejosDelGrafo = If(esqueletoDelGrafo Is Nothing OrElse espejosDelGrafo Is Nothing, Array.Empty(Of Boolean)(), espejosDelGrafo.Aditivos.ToArray())
        _poseDensa = espejosDelGrafo IsNot Nothing AndAlso espejosDelGrafo.PoseDensa
        _ligadoDenso = ligadoDenso
        ' ⛔ ACA, DESPUES de `_animation = animation`: antes, el guard da bh = 0 y todo clip aditivo se procesaria como NORMAL. Compila, y los gates de
        ' poses quedan VERDES; lo que se rompe es el render (RudderAndFlaps.hkx: el timon vuela ~423 u).
        Dim bhCtor = generador.BlendHint(If(_animation IsNot Nothing AndAlso _animation.Binding IsNot Nothing, _animation.Binding.BlendHint, 0))
        _esAditivo = generador.EsAditivo(bhCtor)
        _blendHint = bhCtor
        _ranuras = RanurasHkVis.DelRig(hkxSkeleton)
        _ranuraDeCadaPista = If(generador.LigaPorNombre, Nothing, _animation?.Binding?.FloatTrackToFloatSlotIndices)
        _esAditivoActual = (bhCtor = 2)
        If generador.Pareado AndAlso hkxSkeleton IsNot Nothing Then _raizAlCentro = hkxSkeleton.ParentIndices.IndexOf(-1)
        _aditivoDelEspejo = EsqueletoEspejado.ByteAditivo(bhCtor)
    End Sub

    ''' <summary>The track the binder writes on each rig bone, -1 for none (ParityGate paired-bind).</summary>
    Friend ReadOnly Property PistasPorHueso As Integer()
        Get
            Return _pistasPorHueso
        End Get
    End Property

    ''' <summary>True when the session plays the clip mirrored (its generator's FLAG_MIRROR with the character's mirrored skeleton).</summary>
    Public ReadOnly Property Espejado As Boolean
        Get
            Return _espejo IsNot Nothing
        End Get
    End Property

    ''' <summary>How many of the graph's hkbMirrorModifiers the session applies after the binder (Fallout 4; 0 without them).</summary>
    Public ReadOnly Property EspejosDelGrafoAplicados As Integer
        Get
            Return _espejosDelGrafo.Length
        End Get
    End Property

    Public ReadOnly Property FrameCount As Integer
        Get
            Return If(_animation Is Nothing, 0, _animation.NumFrames)
        End Get
    End Property

    Public ReadOnly Property TrackCount As Integer
        Get
            Return If(_animation Is Nothing, 0, _animation.Animacion.NumberOfTransformTracks)
        End Get
    End Property

    Public ReadOnly Property FrameDuration As Single
        Get
            Return If(_animation Is Nothing, 0.0F, _animation.FrameDuration)
        End Get
    End Property

    ''' <summary>Duracion DECLARADA del clip, en segundos.
    ''' <para>⛔ NO es (FrameCount-1) x FrameDuration: son dos Single autorados por SEPARADO y no siempre
    ''' coinciden. Medido sobre 15.713 animaciones de FO4: 14.628 cumplen Duration ~ (N-1)*fd y 1.085
    ''' cumplen Duration ~ N*fd. El crop del hkbClipGenerator esta definido contra ESTE valor, asi que el
    ''' rango reproducible se deriva de aca y no del conteo de frames.</para></summary>
    Public ReadOnly Property Duration As Single
        Get
            Return If(_animation Is Nothing, 0.0F, _animation.Animacion.Duration)
        End Get
    End Property

    Public ReadOnly Property SkeletonSource As String
        Get
            Return _baseDiagnostics.SkeletonSource
        End Get
    End Property

    Public ReadOnly Property Diagnostics As HkxPoseImportDiagnostics
        Get
            Return CloneDiagnostics(_baseDiagnostics)
        End Get
    End Property

    ''' <summary>pre-S7 paso 5 (5.1; the contract S8 6.1 completes without changing the signature): the session of one clip on the live
    ''' skeleton.</summary>
    ''' <param name="rigDelPersonaje">THE one skeleton of the session: the character's rig (hkbCharacterSetup.m_animationSkeleton). The
    ''' game binds every clip against it - Fallout 4 0x1415595D0 (track i -> transformTrackToBoneIndices[i] of the character's rig), Skyrim
    ''' SE 0x140B1D750 - never against a skeleton the clip file embeds (none does: 0 of 15.767 clips in Fallout 4, 0 of 6.126 in Skyrim SE,
    ''' out\paso5_diseno\censos\c6_resumen.txt). Nothing / empty only for a caller with no rig (Wardrobe Manager with a skeleton that has no
    ''' sibling skeleton.hkx): then the clip's own track names bind it, as in the S6 base (user rule of 8-dec: nothing that works today breaks).</param>
    ''' <param name="generador">The synchronized generator the clip plays under, or <see cref="GeneradorSincronizado.SinGenerador"/>:
    ''' mandatory, no default (S8 6.1).</param>
    Public Shared Function Create(rigDelPersonaje As Byte(),
                                  animationHkxBytes As Byte(),
                                  liveSkeleton As SkeletonInstance,
                                  animationDisplayPath As String,
                                  skeletonDisplayPath As String,
                                  generador As GeneradorSincronizado) As HkxPoseImportSession
        If animationHkxBytes Is Nothing OrElse animationHkxBytes.Length = 0 Then Throw New ArgumentException("Animation HKX is empty.", NameOf(animationHkxBytes))
        If liveSkeleton Is Nothing OrElse liveSkeleton.HasSkeleton = False Then Throw New InvalidOperationException("A live NIF skeleton must be loaded before importing HKX poses.")
        If generador Is Nothing Then Throw New ArgumentNullException(NameOf(generador), "The synchronized generator is mandatory: the clip's own, or GeneradorSincronizado.SinGenerador.")

        Logger.LogLazy(Function() $"[HKX-POSE] Session create animation='{animationDisplayPath}' skeleton='{skeletonDisplayPath}' animBytes={animationHkxBytes.Length} rigBytes={If(rigDelPersonaje Is Nothing, 0, rigDelPersonaje.Length)} prefix='{generador.Prefijo}' liveBones={liveSkeleton.SkeletonDictionary.Count}")

        Dim animationPack = HkxPackfileParser_Class.Parse(animationHkxBytes)
        Dim animationGraph = HkxObjectGraphParser_Class.BuildGraph(animationPack)
        ' Spline (la mayoría) o, si no hay, lossless (paired/sync anims). Ambos producen el mismo
        ' HkxAnimacionDescomprimida_Class (TRS por frame+track) → el resto del pipeline es idéntico.
        Dim animation = animationGraph.Animaciones().FirstOrDefault()
        If animation Is Nothing OrElse animation.NumFrames <= 0 OrElse animation.Animacion.NumberOfTransformTracks <= 0 Then
            Throw New InvalidDataException("Animation HKX does not contain a readable hkaSplineCompressedAnimation or hkaLosslessCompressedAnimation.")
        End If

        Logger.LogLazy(Function() $"[HKX-POSE] Animation parsed frames={animation.NumFrames} tracks={animation.Animacion.NumberOfTransformTracks} duration={animation.Animacion.Duration:0.######} frameDuration={animation.FrameDuration:0.######} bindingTracks={If(animation.Binding?.TransformTrackToBoneIndices?.Count, 0)} trackNames={animation.TrackNames.Count}")

        Dim hkxSkeleton As Havok.Canon.Objects.HkObj_HkaSkeleton = Nothing
        Dim skeletonSource As String
        If rigDelPersonaje IsNot Nothing AndAlso rigDelPersonaje.Length > 0 Then
            ' El skeleton.hkx trae el esqueleto de ANIMACIÓN + uno de RAGDOLL; el binding se autoriza
            ' contra el de animación ⇒ la ley del grafo, no un FirstOrDefault (puede dar el ragdoll).
            hkxSkeleton = HkxObjectGraphParser_Class.BuildGraph(HkxPackfileParser_Class.Parse(rigDelPersonaje)).EsqueletoDeAnimacion()
            If IsValidSkeleton(hkxSkeleton) = False Then
                Throw New InvalidDataException("Skeleton HKX does not contain a readable hkaSkeleton with matching reference pose.")
            End If
            skeletonSource = "character-rig"
            Dim sk = hkxSkeleton
            Logger.LogLazy(Function() $"[HKX-POSE] Character rig name='{sk.Name}' bones={sk.Bones.Count} referencePose={sk.ReferencePose.Count}")
        Else
            ' Sin rig (Wardrobe Manager con un esqueleto sin skeleton.hkx hermano): los nombres de pista del clip, como la base S6.
            If animation.TrackNames.Any(Function(name) String.IsNullOrWhiteSpace(name) = False) = False Then
                Logger.LogLazy(Function() "[HKX-POSE] Cannot map tracks: no character rig and no annotation track names.")
                Throw New InvalidDataException("Animation HKX has no annotation track names. A matching skeleton.hkx is required to map animation tracks to NIF bones.")
            End If
            skeletonSource = "animation-track-names"
        End If

        ' pre-S7 paso 13 (user decisions of 16-dec): a clip with which Skyrim SE's binder works on memory it does not define is not played,
        ' with the notice, wherever the binder reads the binding's own index array (rev13-03, rev13-04; re\paso13\re_paso13.md 2.1, 2.2): the
        ' binding by index (a synchronized generator binds by name, 0x140BBC840), whatever the binding's skeleton name. The clip generator
        ' compares that name with the character's skeleton byte by byte (0x140AE8113..137, strcmp 0x140AA58F0): equal (or no name), no mapper
        ' (-> 0x140AE818B); different, it looks a retargeting mapper of that name up in the character setup (0x140AFFFE0) and without one
        ' jumps to the same place (0x140AE814C..14F -> 0x140AE818B): the binder gets the binding's array (0x140AEB2D3..2D8) in both. Skyrim SE
        ' builds every hkbCharacterSetup with that mapper array empty (its one constructor 0x140AFFCF0, [+0x10] null / [+0x18] 0; its two
        ' callers 0x140BCD240 and 0x140BE5C80 set only [+0x20] / [+0x40] / [+0x50]) and no character file names a mapper (0 of 353
        ' hkbCharacterStringData.retargetingSkeletonMapperFilenames, re\paso13\censo_mapeadores_sse.txt): the mapper's path (0x140BED6A0,
        ' the mapper's array 0x140AEB2DE) is never taken.
        ' The mirror (approved 16-dec, re\espejo\re_espejo.md): with the generator's FLAG_MIRROR and the character's mirroredSkeletonInfo the
        ' sampler hands the binder the character's mirrored skeleton (Skyrim SE 0x140AEB1BA..1D0 -> 0x140AFFEB0; Fallout 4 0x1414AFACB..AE0 ->
        ' 0x141489E40). It is built on the character's rig, so without a rig (Wardrobe Manager) there is no mirror: WM offers none.
        ' Fallout 4's hkbMirrorModifiers around the clip generator (approved 17-dec; re_espejo.md 6.2) ask the SAME object of the setup
        ' (0x1419D2647 -> 0x141489E40): one build serves both mirrors.
        Dim espejo As EsqueletoEspejado = Nothing
        Dim esqueletoDelGrafo As EsqueletoEspejado = Nothing
        ' The binding the binder reads: the file's, or a synchronized generator's local one, which without a match is an empty array (S8 3.3)
        Dim porNombre = If(generador.LigaPorNombre AndAlso hkxSkeleton IsNot Nothing, PistaDeCadaHuesoPorNombre(animation, hkxSkeleton, generador.Prefijo), Nothing)
        Dim t2bDelLigado As IReadOnlyList(Of Integer) = If(generador.LigaPorNombre, Nothing, animation.Binding?.TransformTrackToBoneIndices)
        Dim porIndice = hkxSkeleton IsNot Nothing AndAlso porNombre Is Nothing
        Dim infoDelEspejo = If(generador.Espejo, generador.EspejosDelGrafo?.Personaje)
        If infoDelEspejo IsNot Nothing AndAlso hkxSkeleton IsNot Nothing Then
            Dim armado = EsqueletoEspejado.Armar(hkxSkeleton, infoDelEspejo)
            If armado.Motivo <> MotivoNoReproducible.Ninguno Then Throw New ClipNoReproducibleException(MensajeDelEspejo(armado.Motivo, armado.Detalle, hkxSkeleton, animationDisplayPath), armado.Motivo, -1, Nothing)
            If generador.Espejo IsNot Nothing Then espejo = armado.Esqueleto
            If generador.EspejosDelGrafo IsNot Nothing Then esqueletoDelGrafo = armado.Esqueleto
        End If
        If espejo IsNot Nothing AndAlso porIndice Then
            Dim me5 = MotivoDelEspejo(animation.Animacion.NumberOfTransformTracks, t2bDelLigado, hkxSkeleton.Bones.Count)
            If me5.Motivo <> MotivoNoReproducible.Ninguno Then Throw New ClipNoReproducibleException(MensajeDelEspejo(me5.Motivo, me5.Pista, hkxSkeleton, animationDisplayPath), me5.Motivo, me5.Pista, Nothing)
        End If
        If porIndice AndAlso Config_App.Current.Game <> Config_App.Game_Enum.Fallout4 Then
            Dim t2bClip = t2bDelLigado
            Dim nPistasClip = animation.Animacion.NumberOfTransformTracks
            Dim r = MotivoQueSkyrimNoReproduce(nPistasClip, t2bClip, hkxSkeleton.Bones.Count, espejo)
            Select Case r.Motivo
                Case MotivoNoReproducible.PistaFueraDelArreglo
                    Throw New ClipNoReproducibleException($"Not played: with this clip Skyrim SE reads the clip's track-to-bone array past its end " &
                                                          $"({nPistasClip} tracks, {t2bClip.Count} indices). '{animationDisplayPath}'", r.Motivo, r.Pista, Nothing, cita:="SkyrimSE.exe 0x140B1D750")
                Case MotivoNoReproducible.IndiceNegativo
                    Throw New ClipNoReproducibleException($"Not played: with this clip Skyrim SE copies track {r.Pista} outside the pose's buffer " &
                                                          $"(a negative index, {t2bClip(r.Pista)}, in the clip's track-to-bone array). '{animationDisplayPath}'", r.Motivo, r.Pista, Nothing, cita:="SkyrimSE.exe 0x140B1D750")
                Case MotivoNoReproducible.HuesoSinEscribir
                    Dim nombre = hkxSkeleton.Bones(r.Hueso).Name
                    Throw New ClipNoReproducibleException($"Not played: with this clip Skyrim SE takes the pose as complete and leaves bone '{nombre}' unwritten " &
                                                          $"(a repeated index in the clip's track-to-bone array). '{animationDisplayPath}'", r.Motivo, -1, nombre, cita:="SkyrimSE.exe 0x140B1D750")
            End Select
        End If
        ' Fallout 4 (user decisions of 17-dec: the same rule as Skyrim SE): a track past the array, a negative index other than -1 and a repeated
        ' index whose bone ends in NaN are not played, with the notice (MotivoQueFallout4NoReproduce)
        Dim ligadoDenso = False
        If porIndice AndAlso Config_App.Current.Game = Config_App.Game_Enum.Fallout4 Then
            Dim t2bClip = t2bDelLigado
            Dim nPistasFo4 = animation.Animacion.NumberOfTransformTracks
            Dim r = MotivoQueFallout4NoReproduce(nPistasFo4, t2bClip, hkxSkeleton.Bones.Count, espejo)
            Select Case r.Motivo
                Case MotivoNoReproducible.PistaFueraDelArreglo
                    Throw New ClipNoReproducibleException($"Not played: with this clip Fallout 4 reads the clip's track-to-bone array past its end " &
                                                          $"({nPistasFo4} tracks, {t2bClip.Count} indices). '{animationDisplayPath}'", r.Motivo, r.Pista, Nothing, cita:="Fallout4.exe 0x1415595D0")
                Case MotivoNoReproducible.IndiceNegativo
                    Throw New ClipNoReproducibleException($"Not played: with this clip Fallout 4 copies track {r.Pista} outside the pose's buffer " &
                                                          $"(a negative index, {t2bClip(r.Pista)}, in the clip's track-to-bone array). '{animationDisplayPath}'", r.Motivo, r.Pista, Nothing, cita:="Fallout4.exe 0x1415595D0")
                Case MotivoNoReproducible.HuesoSinEscribir
                    Dim nombre = hkxSkeleton.Bones(r.Hueso).Name
                    Throw New ClipNoReproducibleException($"Not played: with this clip Fallout 4 takes the pose as complete and leaves bone '{nombre}' unwritten, " &
                                                          $"its rotation then NaN (a repeated index in the clip's track-to-bone array). '{animationDisplayPath}'", r.Motivo, -1, nombre, cita:="Fallout4.exe 0x1415595D0, 0x14147C2B0")
            End Select
            ' the binder's count: with as many copies as bones it writes 1.0 in the final weight (0x1415599A9..9E6), which the graph's mirrors
            ' read (PoseDeLaSalida)
            ligadoDenso = LigadoPorIndice(nPistasFo4, t2bClip, hkxSkeleton.Bones.Count, espejo).Copias = hkxSkeleton.Bones.Count
        End If
        Dim pistasPorHueso As Integer() = Nothing
        Dim tracks = ResolveTracks(animation, hkxSkeleton, skeletonSource, porNombre, t2bDelLigado, espejo, pistasPorHueso)
        BindLiveSkeletonTracks(tracks, hkxSkeleton, liveSkeleton)
        Dim diagnostics As New HkxPoseImportDiagnostics With {
            .AnimationDisplayPath = If(animationDisplayPath, ""),
            .SkeletonDisplayPath = If(skeletonDisplayPath, ""),
            .MappingStrategy = skeletonSource,
            .SkeletonSource = skeletonSource,
            .SkeletonName = If(If(hkxSkeleton?.Name, animation.Binding?.OriginalSkeletonName), ""),
            .UsedAnimationTrackNames = hkxSkeleton Is Nothing,
            .Frames = animation.NumFrames,
            .Tracks = animation.Animacion.NumberOfTransformTracks
        }

        Dim nGrafo = If(esqueletoDelGrafo Is Nothing, 0, generador.EspejosDelGrafo.Aditivos.Count)
        Logger.LogLazy(Function() $"[HKX-POSE] Track mapping strategy={skeletonSource} entries={tracks.Count} additive={generador.EsAditivo(If(animation.Binding?.BlendHint, 0))} paired={generador.Pareado} byName={porNombre IsNot Nothing} mirrored={espejo IsNot Nothing} graphMirrors={nGrafo} denseBinder={ligadoDenso}")
        Return New HkxPoseImportSession(animation, hkxSkeleton, liveSkeleton, tracks, diagnostics, generador, espejo, pistasPorHueso,
                                        esqueletoDelGrafo, generador.EspejosDelGrafo, ligadoDenso)
    End Function

    ''' <summary>The generators an animation of two actors can play under for this rig, for a tool that opens a file and has no graph (Wardrobe Manager; user, P-S8-8
    ''' (a)): two when either of the two actors can be this one, and the user says which. In Skyrim SE, one for each prefix that binds some bone, or the first
    ''' actor's, by index, when none does; in Fallout 4 each actor has its file, so one.</summary>
    Public Shared Function GeneradoresDelArchivoPareado(rigDelPersonaje As Byte(), animationHkxBytes As Byte()) As List(Of GeneradorSincronizado)
        If Config_App.Current.Game = Config_App.Game_Enum.Fallout4 Then Return New List(Of GeneradorSincronizado) From {New GeneradorSincronizado(Nothing, pareado:=True)}
        Dim r As New List(Of GeneradorSincronizado)
        Dim animation = HkxObjectGraphParser_Class.BuildGraph(HkxPackfileParser_Class.Parse(animationHkxBytes)).Animaciones().FirstOrDefault()
        Dim rig = If(rigDelPersonaje Is Nothing OrElse rigDelPersonaje.Length = 0, Nothing, HkxObjectGraphParser_Class.BuildGraph(HkxPackfileParser_Class.Parse(rigDelPersonaje)).EsqueletoDeAnimacion())
        If animation IsNot Nothing AndAlso IsValidSkeleton(rig) Then
            r.AddRange({"", GeneradorSincronizado.PrefijoDelSegundo}.Where(Function(p) PistaDeCadaHuesoPorNombre(animation, rig, p) IsNot Nothing).Select(Function(p) New GeneradorSincronizado(p)))
        End If
        If r.Count = 0 Then r.Add(New GeneradorSincronizado(""))
        Return r
    End Function

    ''' <summary>The notice of a FLAG_MIRROR clip the app does not play (<see cref="MotivoNoReproducible"/> 4 to 8; the rule of the user's
    ''' decision of 16-dec), in English, where the app already tells of a clip it does not play.</summary>
    Private Shared Function MensajeDelEspejo(motivo As MotivoNoReproducible, detalle As Integer, rig As Havok.Canon.Objects.HkObj_HkaSkeleton, ruta As String) As String
        Dim juego = If(Config_App.Current.Game = Config_App.Game_Enum.Fallout4, "Fallout 4", "Skyrim SE")
        Dim n = rig.Bones.Count
        Dim hueso = Function(i As Integer) If(i >= 0 AndAlso i < n, $"'{rig.Bones(i).Name}'", $"#{i}")
        Select Case motivo
            Case MotivoNoReproducible.MapaDeParesLargo
                Return $"Not played mirrored: the character's bone pair map has {detalle} entries and its rig {n} bones; {juego} would copy it past the end of the mirrored skeleton. '{ruta}'"
            Case MotivoNoReproducible.ParFueraDelRig
                Return $"Not played mirrored: the character pairs bone {hueso(detalle)} with a bone outside its rig ({n} bones); {juego} would read outside the pose to build the mirrored skeleton. '{ruta}'"
            Case MotivoNoReproducible.PadreFueraDeOrden
                Return $"Not played mirrored: bone {hueso(detalle)} of the character's rig has a parent that does not come before it; {juego} would read a transform it has not built. '{ruta}'"
            Case MotivoNoReproducible.MapaDeParticionesLargo
                Return $"Not played mirrored: the character's partition pair map has {detalle} entries, more than its rig's partitions; Fallout 4 would copy it past the end of the mirrored skeleton. '{ruta}'"
            Case Else
                Return $"Not played mirrored: track {detalle} is bound past the rig's {n} bones; {juego} would read its pair past the mirrored skeleton's pair map. '{ruta}'"
        End Select
    End Function

    ''' <summary>The mirror's condition on the binding by index (re_espejo.md 3.4 (e)): with the mirrored skeleton both binders take the pair of
    ''' every track's bone before testing it against the rig (Skyrim SE 0x140B1D7F9..80C; Fallout 4 0x1415598CF..EC), so a track bound to a
    ''' bone past the rig reads past the pair map (numBones int16; Skyrim SE 0x140BFC70C, Fallout 4 0x141541B1E). The first such track. The bone is the binding's
    ''' (track i -> bone i without an array); a track past a non-empty array binds nothing here (Skyrim SE: <see cref="MotivoQueSkyrimNoReproduce"/>
    ''' rejects the clip first); a negative index is the compuertas' (Skyrim SE's and Fallout 4's, <see cref="MotivoQueFallout4NoReproduce"/>;
    ''' Fallout 4 skips -1, 0x1415598C5..C9).</summary>
    Public Shared Function MotivoDelEspejo(nPistas As Integer, t2b As IReadOnlyList(Of Integer), nHuesos As Integer) As (Motivo As MotivoNoReproducible, Pista As Integer)
        Dim conArreglo = t2b IsNot Nothing AndAlso t2b.Count > 0
        For trackIndex = 0 To nPistas - 1
            If conArreglo AndAlso trackIndex >= t2b.Count Then Exit For
            Dim b = If(conArreglo, t2b(trackIndex), trackIndex)
            If b >= nHuesos Then Return (MotivoNoReproducible.PistaFueraDelMapaDePares, trackIndex)
        Next
        Return (MotivoNoReproducible.Ninguno, -1)
    End Function

    Public Function BuildPose(frameIndex As Integer,
                              poseName As String,
                              Optional collectDiagnostics As Boolean = False) As HkxPoseImportHelper.ImportResult
        Dim usedFrame = Math.Max(0, Math.Min(frameIndex, _animation.NumFrames - 1))
        If collectDiagnostics = False Then
            Dim cached As HkxPoseImportHelper.ImportResult = Nothing
            Dim versionMorph = _liveSkeleton.VersionDeLaMorph
            If Not String.Equals(_previewPoseNombre, poseName, StringComparison.Ordinal) OrElse versionMorph <> _previewPoseMorph Then
                _previewPoseCache.Clear()
                _previewPoseNombre = poseName
                _previewPoseMorph = versionMorph
            End If
            If _previewPoseCache.TryGetValue(usedFrame, cached) Then Return cached
        End If

        Dim result = ArmarPose(poseName, collectDiagnostics, $"frame={usedFrame}/{_animation.NumFrames - 1}",
                               Function(track) _animation.GetTransform(usedFrame, track),
                               Function(track) _animation.GetMask(usedFrame, track), Nothing)
        If result?.Pose IsNot Nothing Then result.Pose.HiddenNodes = NodosOcultos(usedFrame * _animation.FrameDuration)
        If collectDiagnostics = False Then _previewPoseCache(usedFrame) = result
        Return result
    End Function

    ''' <summary>The nodes the clip hides at <paramref name="t"/> (its hkVis slots); Nothing for none.</summary>
    Friend Function NodosOcultos(t As Single) As HashSet(Of String)
        If _ranuras Is Nothing Then Return Nothing
        Dim ocultos = _ranuras.Ocultos(_ranuras.Valores(_animation.Muestreador, _ranuraDeCadaPista, _blendHint, Config_App.Current.Game = Config_App.Game_Enum.Skyrim, t), _esAditivo)
        Return If(ocultos.Count = 0, Nothing, ocultos)
    End Function

    ''' <summary>
    ''' La pose a un TIEMPO del clip, muestreada por el `.exe` (`hkaSplineCompressedAnimation::sampleTracks`
    ''' 0x1419B1750, transcripto en <see cref="HkaSplineMuestreador"/>), y armada por el MISMO camino que
    ''' <see cref="BuildPose"/>: sólo cambia de dónde sale el `hkQsTransform` de cada track y la máscara
    ''' de componentes (la del bloque que el `.exe` leyó para ese tiempo). Sin caché: el tiempo es continuo.
    ''' <para>⛔ Sólo para clips spline. Un clip lossless no tiene muestreador del `.exe` transcripto y
    ''' tira: no se inventa una interpolación en su lugar.</para>
    ''' </summary>
    Public Function BuildPoseAtTime(t As Single, poseName As String,
                                    Optional collectDiagnostics As Boolean = False) As HkxPoseImportHelper.ImportResult
        Dim m = If(_animation Is Nothing, Nothing, _animation.Muestreador)
        If m Is Nothing Then Throw New InvalidOperationException("BuildPoseAtTime: the clip is not hkaSplineCompressedAnimation (there is no sampler of the .exe).")
        Dim s = m.PoseAtTime(t)
        Dim tr = s.Transforms
        Dim result = ArmarPose(poseName, collectDiagnostics, $"t={t:R} block={s.Bloque}",
                         Function(track)
                             If s.Bloque < 0 OrElse track < 0 OrElse track >= m.TransformTracks Then Return Nothing
                             Dim q(11) As Single
                             Array.Copy(tr, 12 * track, q, 0, 12)
                             Return q
                         End Function,
                         Function(track) m.MascaraDeContenido(s.Bloque, track), Nothing)
        If result?.Pose IsNot Nothing Then result.Pose.HiddenNodes = NodosOcultos(t)
        Return result
    End Function

    ''' <summary>pre-S7 paso 5 (the check «mismo cuerpo con y sin piezas», CierreEnLoteNpcGate --mode bones): per rig bone the local the
    ''' game's pose writer leaves in the frame (L, before the delta over S), the same values <see cref="BuildPose"/> composes, so a harness can
    ''' publish them and compare two runs of one clip by the law's local and not by its round trip over each run's S.</summary>
    Public Function LocalesEscritas(frameIndex As Integer) As Dictionary(Of String, Transform_Class)
        Dim usedFrame = Math.Max(0, Math.Min(frameIndex, _animation.NumFrames - 1))
        Dim escritas As New Dictionary(Of String, Transform_Class)(StringComparer.OrdinalIgnoreCase)
        ArmarPose("escritas", False, $"frame={usedFrame}", Function(track) _animation.GetTransform(usedFrame, track),
                  Function(track) _animation.GetMask(usedFrame, track), escritas)
        Return escritas
    End Function

    ''' <summary>El cuerpo común de <see cref="BuildPose"/>, <see cref="BuildPoseAtTime"/> y <see cref="LocalesEscritas"/>; con
    ''' <paramref name="escritas"/> (no Nothing) deja ahí la local escrita de cada hueso que recibe una.</summary>
    Private Function ArmarPose(poseName As String, collectDiagnostics As Boolean, cuando As String,
                               transformDe As Func(Of Integer, Single()),
                               mascaraDe As Func(Of Integer, Integer),
                               escritas As Dictionary(Of String, Transform_Class)) As HkxPoseImportHelper.ImportResult
        Dim diagnostics = If(collectDiagnostics, CloneDiagnostics(_baseDiagnostics), Nothing)

        Dim pose As New Poses_class With {
            .Name = If(String.IsNullOrWhiteSpace(poseName), "Imported HKX Pose", poseName.Trim()),
            .Skeleton = _baseDiagnostics.SkeletonName,
            .Version = 1,
            .Source = Poses_class.Pose_Source_Enum.WardrobeManager,
            .Transforms = New Dictionary(Of String, PoseTransformData)(Math.Max(0, _tracks.Count), StringComparer.OrdinalIgnoreCase)
        }

        Logger.LogLazy(Function() $"[HKX-POSE] BuildPose start pose='{pose.Name}' {cuando} tracks={_tracks.Count} skeletonSource={_baseDiagnostics.SkeletonSource} diagnostics={collectDiagnostics}")

        Dim skippedInvalidBindings = 0
        Dim sinPista = 0
        Dim droppedIdentity = 0
        Dim skippedMissingLiveBones = 0
        ' pre-S7 paso 5 (F1-H1, 5.1): la local que el escritor de pose del juego deja en cada hueso del rig.
        ' ── Hueso con pista: la componente que la pista declara (bits de BitDeTrack) sale del cuadro; la que no declara (Identity)
        '    vale 0 / identidad / 1 (muestreador FO4 0x1419B4A59..5E, 0x1419B4990..9C; SSE 0x140C4D79D..A2, 0x140C4D81D..22,
        '    0x140C4DF5A..69): LocalDelFrame, con el neutro adentro. Una pista sin contenido en el cuadro da el neutro entero (la pista
        '    tiene peso 1). Nunca S.
        ' ── Hueso del rig sin pista: la referencia local del rig (FO4 0x14147C2B0 -> 0x141497070 -> 0x141496DC0; SSE 0x140AD8720),
        '    en un clip NORMAL. En un ADITIVO nunca recibe la referencia: FO4 con FLAG_FORCE_DENSE_POSE identidad con peso 1
        '    (0x14155AAF4..B06 -> 0x141497070 con la referencia nula), sin ella peso 0 (0x14155A864..8E6); SSE identidad (0x140AECE40).
        '    En los dos casos el delta es la identidad exacta: el hueso no entra a la pose (re\paso5\re_paso5.md 7.1).
        ' ── Lo que el nodo ligado conserva (FO4 los ejes No-Anim-Sync del nodo; SSE la escala): NodoConservado.LocalEscrita.
        ' ── ADITIVOS: los tracks son DELTAS cerca de identidad, van DIRECTO a la capa Δ.
        ' NORMALES: Δ = inv(B) × la local escrita.
        ' ── pre-S7 paso 13 (F1-H6, E1 «como el juego», 3-dic; propuesta 2.10.7): la base del delta es B = S o Morph, las capas del hueso
        '    debajo de la pose: S = Original o Mount (capturada al crear la sesion) y la capa Morph leida AHORA (lo que un mod de apariencia
        '    escribio en el nodo: los node transforms de RaceMenu). Asi la local final (S o Morph o delta, LocaLTransformWithoutPhysics) es la
        '    que deja el escritor: T y R de la pose, lo que el nodo conserva de su local antes del escritor (NodoConservado.Conservada, que
        '    lleva la escala de la Morph). La T y la R de la Morph en un hueso escrito se pierden como en el juego (0x140BDFA20 las reescribe
        '    en cada pasada; skee las escribe una vez, NiTransformInterface.cpp:493 / :711). Sin capa Morph, B = S y su inversa capturada.
        '
        ' ES aditivo ⟺ blendHint ∈ {1,2} del binding con que se reproduce (GeneradorSincronizado.EsAditivo). Enum `hkaAnimationBinding::BlendHint`, leído de la
        ' reflexión de Fallout4.exe (.rdata 0x14263E428): NORMAL=0 · ADDITIVE_DEPRECATED=1 ·
        ' ADDITIVE=2. `hkbClipGenerator` (Fallout4.exe 0x1414AFEDD) lo lee en [binding+0x50] y marca aditivo con
        ' `(bh−1) ≤ 1` unsigned ⇒ SOLO 1 y 2 (bh=0 y bh≥3 no).
        '
        ' ⛔ CORRECCIÓN de la nota vieja, que decía «el motor COLAPSA 1 y 2 ⇒ procesamiento idéntico».
        ' Es FALSO. Colapsa sólo en el CLIP GENERATOR, que guarda un booleano «es aditivo». El BLEND los
        ' SEPARA: `hkbBlenderGeneratorUtils` (Fallout4.exe 0x1414C773D..B29) lleva las dos clases en bits distintos del
        ' pose-header y ABORTA si se mezclan (Fallout4.exe 0x1414C7A3B y 0x1414C7AE3) — cadena literal del binario: "Trying to mix deprecated and
        ' current additive animations in blend, this is not supported. Older assets must be re-exported."
        ' (hkbblendergeneratorutils.cpp; gemela en hkblayergeneratorutils.cpp, Fallout4.exe 0x141A5904D).
        ' ⛔ UNA ley, UN lugar: los dos se resuelven en el constructor y aca solo se leen. Antes se
        ' recalculaban aca, y BuildUnboundBoneWmData / BuildUnboundBoneSamData NO los calculaban en
        ' absoluto: por eso las dos emitian con semantica de clip NORMAL sobre clips aditivos.
        ' ORDEN de composicion del aditivo: lo DECLARA el binding; no se infiere en runtime ni se vota.
        ' Ver la ley, su DOMINIO y su evidencia en el sitio de uso, mas abajo.
        Dim additive = _esAditivo
        Dim additiveCurrent = _esAditivoActual
        ' Fallout 4, the graph's mirrors (approved 17-dec): the generator's whole output for this frame, once (PoseDeLaSalida)
        Dim salida = If(_espejosDelGrafo.Length = 0, Nothing, PoseDeLaSalida(transformDe, mascaraDe))

        For Each resolved In _tracks
            If resolved.LiveBone Is Nothing OrElse resolved.StructuralLocalInverse Is Nothing Then
                skippedMissingLiveBones += 1
                Logger.LogLazy(Function() $"[HKX-POSE] skip track={resolved.TrackIndex} bone='{resolved.BoneName}': not present in live NIF skeleton.")
                Continue For
            End If

            Dim delta As Transform_Class
            ' pre-S7 paso 13: B = S o Morph and its inverse (S's own, captured at Create, without a Morph layer)
            Dim morph = resolved.LiveBone.MorphDeltaTransform
            Dim baseInversa = If(morph Is Nothing, resolved.StructuralLocalInverse, resolved.StructuralLocal.ComposeTransforms(morph).Inverse())
            Dim fuente = FuenteDelHueso(resolved, salida, transformDe, mascaraDe)
            If fuente.SinPista Then
                ' hueso del rig sin pista: la referencia del rig en un clip normal; en un aditivo, la pose base que la app tiene (S, el reposo)
                ' con lo que el nodo conserva: sin capa Morph eso es S mismo y el delta la identidad exacta (rev-07); con capa Morph, el
                ' escritor tambien la pisa (pre-S7 paso 13, E1)
                sinPista += 1
                Dim escrita As Transform_Class
                If additive Then
                    If morph Is Nothing Then Continue For
                    escrita = NodoConservado.LocalEscritaDelAditivo(resolved.StructuralLocal, resolved.LiveBone)
                Else
                    Dim deRef = NodoConservado.PistaQueEscribe(resolved.ReferencePose, TodasLasComponentes, resolved.LiveBone)
                    escrita = NodoConservado.LocalEscrita(LocalDelEscritor(deRef.Qs, deRef.Mascara, resolved.ReferencePose), resolved.LiveBone)
                End If
                If escritas IsNot Nothing Then escritas(resolved.BoneName) = escrita
                delta = baseInversa.ComposeTransforms(escrita)
                If collectDiagnostics Then TrackDeltaDiagnostics(delta, diagnostics)
                Dim pdRef = ToPoseTransformData(delta)
                If pdRef.Isidentity = False Then pose.Transforms(resolved.BoneName) = pdRef Else droppedIdentity += 1
                Continue For
            End If

            Dim hkxTransform = fuente.Qs
            Dim hkxMask = fuente.Mascara
            If hkxTransform Is Nothing Then
                skippedInvalidBindings += 1
                Logger.LogLazy(Function() $"[HKX-POSE] skip track={resolved.TrackIndex} bone='{resolved.BoneName}': transform missing at {cuando}.")
                Continue For
            End If

            Dim escribe = NodoConservado.PistaQueEscribe(hkxTransform, hkxMask, resolved.LiveBone)
            Dim frameLocal = LocalDelFrame(escribe.Qs, escribe.Mascara)
#If DEBUG Then
            ' mutantes dirigidos del paso 5: pw-identity-from-S (pose-writer-law [pw-identidad]: la componente Identity toma la de S, la ley
            ' de la base) y control-rot-de-S (el control fijo contra la base: la rotacion de S en las pistas cuya escala es Identity)
            If Not additive AndAlso Fo4GBufferConstants.GateMutantOn("pw-identity-from-S") Then frameLocal = LocalDelFrameConFaltaDeS(hkxTransform, hkxMask, resolved.StructuralLocal)
            If Not additive AndAlso Fo4GBufferConstants.GateMutantOn("control-rot-de-S") AndAlso (hkxMask And (BitDeTrack.SX Or BitDeTrack.SY Or BitDeTrack.SZ)) = 0 Then frameLocal.Rotation = resolved.StructuralLocal.Rotation
#End If
            ' Los TRES caminos hacen lo MISMO: (1) armar el LOCAL ABSOLUTO del hueso en el frame,
            ' (2) re-basarlo a la skeleton viva ⇒ Δ = inv(S)∘absoluto (S = OriginalLocaL∘Mount).
            ' Difieren SOLO en cómo se arma el absoluto:
            '   • no-additive   : el clip YA es el absoluto (componente Identity ← 0 / identidad / 1; lo que el nodo ligado
            '                     conserva ← su LocalDelNif, NodoConservado).
            '   • additive bh=2 : S ∘ add   (el aditivo compone en el frame local del hueso).
            '   • additive bh=1 : add ∘ S   (el aditivo entra como PADRE).
            '
            ' ⭐ LEY: bh=2 ⇒ S∘add · TODO LO DEMÁS ⇒ add∘S. Contraejemplo de cada lado:
            '   add∘S (bh=1): Meshes\Actors\Vertibird\Animations\ForwardGlideInjured.hkx, LeftPropeller
            '        f110 — la traslación autorada (|addT| = 748,081, rotación 160,19°) CANCELA el arco de
            '        su propia rotación sobre una palanca de 414 u con residuo 0,225 (0,03 %). Con S∘add el
            '        propeller se va 748 u.
            '   S∘add (bh=2): Meshes\Actors\Vertibird\Animations\RudderAndFlaps.hkx — sus 71 tracks declaran
            '        la traslación Identity y aun así add∘S corre el ORIGEN de Rudder/LeftElevator/
            '        RightElevator 403,66 / 423,85 / 423,85 u (frame 0 bien, frame 1 volando: reportado en
            '        la app por el usuario).
            '
            ' De dónde sale la DIRECCIÓN de la ley, para que nadie la re-litigue con el RE en la mano:
            '   • El RE prueba que el motor tiene EXACTAMENTE estos dos órdenes y elige uno POR CLIP —
            '     helper 0x141543d40, misma función con los operandos cruzados: modo A∘B (out.T = A.T +
            '     rot(A.R, B.T), out.R = A.R·B.R) vs modo B∘A. A = pose acumulada, B = hijo aditivo.
            '   • El RE **NO** prueba cuál de los dos bits de clase corresponde a cuál blendHint. Eso NO se
            '     infirió: se MIDIÓ, con dos pruebas de imposibilidad de una sola dirección:
            '       – un track con la traslación declarada Identity y palanca no puede ser add∘S-autorado
            '         (autorar así con rotación EXIGE traslación compensatoria) ⇒ es S∘add;
            '       – una traslación que coincide con el arco de su propia rotación (error EXACTAMENTE 0 en
            '         decenas de tracks) es la firma de add∘S.
            '     Resultado: 316 determinaciones sobre 1.065 aditivas MEDIDAS, CERO contradicciones, cero
            '     archivos que activen las dos pruebas. Las ~749 restantes NO fueron determinadas: heredan
            '     la ley por el blendHint DECLARADO, que es justamente el punto del diseño.
            '
            ' Alcance medido (corpus completo del load order, sin filtro de carpeta):
            '   FO4 17.513 .hkx · bh1 108 · bh2 941. SSE 7.704 .hkx · bh1 21 · bh2 0 ⇒ el cambio es no-op
            '   para Skyrim EN EL CORPUS INSTALADO (es propiedad del corpus, no del código: un mod con bh=2
            '   recibiría una ley cuya evidencia es 100 % de FO4 — para SSE bh=2 la muestra es n=0).
            '   Total aditivas 1.070; 1.065 medidas (5 de FO4 sin esqueleto resoluble, nunca evaluadas).
            '   La SALIDA cambia para los ~941 bh=2; de esos, 443 tienen al menos un track «afectado» en el
            '   sentido estrecho (traslación declarada Identity y origen corrido > 1 u).
            '   29 archivos bh=2 (todos Character\_1stPerson\WPN*Add) miden mejor con el orden viejo; peor
            '   caso 2,096 u sobre COM (WPNAfterJiggleSneakDown f5). Se aceptan: son aditivos de viewmodel
            '   que el juego nunca muestra aislados. ⚠️ Ocultos POR DEFECTO en el selector de NPC Manager
            '   (BehaviorClipEnumerator, Is1stPersonOnly), pero el picker de Wardrobe Manager NO filtra
            '   carpeta (HkxPoseImport_Form: GetFilteredKeys("Meshes\", …)) ⇒ ahí están a la vista.
            '
            ' ⛔ NO-ANIM-SYNC: el mask se aplica al DELTA (structural = identidad), NO al absoluto. Se deja
            ' así a propósito, y con este alcance exacto:
            '   • Censo de los NIF vanilla replicando PlumbNoAnimSyncMasks (FO4 5.513 NIF / 75.161 nodos;
            '     SSE 6.152 / 44.905): las únicas máscaras que existen son 0, 7=X|Y|Z, 8=S y 15=X|Y|Z|S.
            '     CERO parciales ⇒ los bits de traslación vienen los tres juntos o ninguno.
            '   • Con máscara de traslación completa `honored.T = 0` ⇒ S∘honored da out.T = S.T EXACTO, que
            '     es lo que hace el pose-writer del motor (mantiene la traslación estructural del eje
            '     flagueado). Esto vale SEA CUAL SEA el orden del blend, así que para los chunks de robot el
            '     cambio es correcto con independencia de la ley del blendHint: el orden viejo entregaba
            '     rot(add.R, S.T), que está mal bajo cualquier orden.
            '   • Medición: 12.997.836 comparaciones pre-mask (app) vs post-mask (motor), mount con
            '     rotación. ⚠️ Las filas de mask=0 y mask=8 son CIRCULARES para el origen (la referencia usa
            '     la composición post, y mask=8 no toca la traslación: BuildNoAnimSyncLocal la decide con
            '     fx/fy/fz y `fs` sólo elige scaleSrc). No circulares en las TRES componentes: mask=7 y
            '     mask=15 ⇒ 1/3 de las comparaciones = 4.332.612 (el probe recorre las 6 máscaras una vez
            '     por (track, mount, frame) ⇒ 2.166.306 por máscara); los dos controles parciales son no
            '     circulares sólo en su eje. En las no circulares el orden nuevo da 0,000000 contra el motor
            '     y el viejo hasta 693,57 u.
            '   • ⛔ LATENTE, no arreglado: para bh=1 CON máscara, add∘S sigue entregando rot(add.R, S.T)
            '     donde el pose-writer entregaría S.T ⇒ bh=1 + mask queda engine-infiel. Único bh=1 en
            '     carpeta de robot: Meshes\Actors\CreateABot\Animations\SentryBot\CrippledNoise.hkx, con
            '     add.R ≈ I (maxAddT 0,474, desplazamiento medido 0) ⇒ arco ≈ 0. ⚠️ OJO al grepear
            '     "CrippledNoise": hay TRES archivos distintos y NO comparten blendHint — medido:
            '     CreateABot\Animations\{Assaultron,Protectron}\CrippledNoise\CrippledNoise.hkx son bh=2 y
            '     sólo el de SentryBot es bh=1 (por eso BehaviorClipEnumerator dice "=2 en …/CrippledNoise/…"
            '     y acá dice bh=1: hablan de archivos distintos). Con máscaras parciales (inexistentes en
            '     vanilla) el pre-mask también divergiría. Los dos casos quedan documentados acá.
            Dim absoluteLocal As Transform_Class
            If additive Then
                Dim honored = BuildNoAnimSyncLocal(frameLocal, New Transform_Class(), NodoConservado.MascaraEscrita(resolved.LiveBone))
                If additiveCurrent Then
                    absoluteLocal = resolved.StructuralLocal.ComposeTransforms(honored)   ' bh=2 : S ∘ add
                Else
                    absoluteLocal = honored.ComposeTransforms(resolved.StructuralLocal)   ' resto: add ∘ S
                End If
                ' pre-S7 paso 13: Skyrim SE keeps the node's scale on an additive too (NodoConservado.LocalEscritaDelAditivo)
                absoluteLocal = NodoConservado.LocalEscritaDelAditivo(absoluteLocal, resolved.LiveBone)
            Else
                absoluteLocal = NodoConservado.LocalEscrita(frameLocal, resolved.LiveBone)
            End If
            If escritas IsNot Nothing Then escritas(resolved.BoneName) = absoluteLocal
            delta = baseInversa.ComposeTransforms(absoluteLocal)
            If collectDiagnostics Then TrackDeltaDiagnostics(delta, diagnostics)

            Dim poseData = ToPoseTransformData(delta)
            If poseData.Isidentity = False Then
                pose.Transforms(resolved.BoneName) = poseData
            Else
                droppedIdentity += 1
            End If
        Next

        If collectDiagnostics Then
            diagnostics.ImportedBones = pose.Transforms.Count
            diagnostics.SkippedMissingLiveBones = skippedMissingLiveBones
            diagnostics.SkippedInvalidBindings = skippedInvalidBindings
            If diagnostics.MaxDeltaTranslation > 300.0F Then diagnostics.Warning = $"Large translation delta detected ({diagnostics.MaxDeltaTranslation:0.###}). Check skeleton/animation match."

            Logger.LogLazy(Function() $"[HKX-POSE] BuildPose result pose='{pose.Name}' {cuando} imported={diagnostics.ImportedBones} missingLive={diagnostics.SkippedMissingLiveBones} invalid={diagnostics.SkippedInvalidBindings} rigBonesWithoutTrack={sinPista} identity={droppedIdentity} maxDeltaT={diagnostics.MaxDeltaTranslation:0.###} maxDeltaR={diagnostics.MaxDeltaRotationDegrees:0.###} warning='{diagnostics.Warning}'")
        Else
            Logger.LogLazy(Function() $"[HKX-POSE] BuildPose result pose='{pose.Name}' {cuando} imported={pose.Transforms.Count} missingLive={skippedMissingLiveBones} invalid={skippedInvalidBindings} rigBonesWithoutTrack={sinPista} identity={droppedIdentity} entries={_tracks.Count}")
        End If

        Dim result = New HkxPoseImportHelper.ImportResult With {
            .Pose = pose,
            .AnimationTrackCount = _animation.Animacion.NumberOfTransformTracks,
            .ImportedBoneCount = pose.Transforms.Count,
            .SkippedMissingLiveBoneCount = skippedMissingLiveBones,
            .SkippedInvalidBindingCount = skippedInvalidBindings,
            .SkeletonName = _baseDiagnostics.SkeletonName,
            .SkeletonSource = _baseDiagnostics.SkeletonSource
        }

        Return result
    End Function

    ''' <summary>SAM (ScreenArcher) transforms for the bones the HKX animation defines but the LIVE
    ''' NIF skeleton does NOT have (LiveBone Is Nothing). Lets the SAM export carry those bones for
    ''' portability (applied later when the pose is loaded onto a skeleton that HAS them). Built from
    ''' the HKX rig directly (the frame transform with the Identity components at the neutral, pre-S7 paso 5), independent of the live
    ''' skeleton. Only bones the clip has a track for. Keyed by bone name.</summary>
    Public Function BuildUnboundBoneSamData(frameIndex As Integer) As Dictionary(Of String, PoseTransformData)
        Dim usedFrame = Math.Max(0, Math.Min(frameIndex, _animation.NumFrames - 1))
        Dim result As New Dictionary(Of String, PoseTransformData)(StringComparer.OrdinalIgnoreCase)
        Dim deFrame As Func(Of Integer, Single()) = Function(t) _animation.GetTransform(usedFrame, t)
        Dim mascaraDeFrame As Func(Of Integer, Integer) = Function(t) _animation.GetMask(usedFrame, t)
        Dim salida = If(_espejosDelGrafo.Length = 0, Nothing, PoseDeLaSalida(deFrame, mascaraDeFrame))

        For Each resolved In _tracks
            Try
                ' Only the MISSING live bones (LiveBone Is Nothing) whose value comes from a track of the clip (FuenteDelHueso: with the graph's
                ' mirrors, the track that reaches the bone through them). Need a name and a rig rest pose (refPose) to build a sensible
                ' absolute local — skip otherwise.
                If resolved Is Nothing OrElse resolved.LiveBone IsNot Nothing Then Continue For
                If String.IsNullOrWhiteSpace(resolved.BoneName) Then Continue For
                If resolved.ReferencePose Is Nothing Then Continue For

                Dim fuente = FuenteDelHueso(resolved, salida, deFrame, mascaraDeFrame)
                If fuente.SinPista OrElse Not fuente.DePista OrElse fuente.Qs Is Nothing Then Continue For
                Dim ht = fuente.Qs, htMask = fuente.Mascara

                ' Absolute LOCAL transform of the bone at this frame.
                ' ⛔ La ley la DECLARA el blendHint, igual que en BuildPose y en BuildUnboundBoneWmData.
                ' Un clip NORMAL da el local del frame (Identity = 0 / identidad / 1, LocalDelFrame). Sobre un clip ADITIVO eso
                ' seria un delta (~0 en traslacion) tomado como absoluto: el hueso se iria al ORIGEN en los ejes animados y la
                ' rotacion perderia R_rest.
                ' Contraejemplo: RudderAndFlaps.hkx (bh=2), hueso Rudder, abierto desde el picker de Wardrobe
                ' Manager (que NO filtra carpeta) con "Save SAM" tildado — el JSON salia con el timon en el
                ' origen. Era un bug VIVO, no un riesgo introducido por este cambio.
                ' ⛔ Aca se emite el ABSOLUTO, no el delta: esa es la diferencia con la gemela de formato WM,
                ' y por eso NO se puede copiar su expresion (le falta el inv(s)). Ver el remarks de mas abajo.
                ' ⛔ BuildNoAnimSyncLocal no se aplica, igual que en la gemela: el filtro de arriba es
                ' `LiveBone Is Nothing`, o sea que no hay NoAnimSyncMask que leer y seria passthrough.
                Dim tr As Transform_Class
                If _esAditivo Then
                    Dim sRest = HkxTransformConventionHelper.ToTransform(resolved.ReferencePose)
                    Dim add = LocalDelFrame(ht, htMask)
                    If _esAditivoActual Then
                        tr = sRest.ComposeTransforms(add)          ' bh=2 : S o add
                    Else
                        tr = add.ComposeTransforms(sRest)          ' resto: add o S
                    End If
                Else
                    tr = LocalDelFrame(ht, htMask)
                End If

                ' Escala COMPLETA: uniforme + per-eje. `BuildUnboundFrameLocal` ya NO promedia (usa
                ' `ResolveScaleVector`), así que el per-eje del clip llega hasta acá y hay que copiarlo
                ' o se pierde. Este triple Yaw/Pitch/Roll es EULER —lo decodifica la rama ScreenArcher
                ' de `Transform_Class.New(pd, Source)`—, a diferencia del de `ToPoseTransformData`, que
                ' es eje·ángulo. Ver su remarks: NO se pueden unificar.
                Dim nuevo As New PoseTransformData With {
                    .X = tr.Translation.X,
                    .Y = tr.Translation.Y,
                    .Z = tr.Translation.Z,
                    .Scale = tr.Scale,
                    .ScaleX = tr.ScaleVector.X,
                    .ScaleY = tr.ScaleVector.Y,
                    .ScaleZ = tr.ScaleVector.Z
                }
                Dim degs = Transform_Class.Matrix33ToEulerXYZ(tr.Rotation)
                nuevo.Yaw = degs.X
                nuevo.Pitch = degs.Y
                nuevo.Roll = degs.Z

                If Not result.ContainsKey(resolved.BoneName) Then result.Add(resolved.BoneName, nuevo)
            Catch ex As Exception
                Logger.LogLazy(Function() $"[HKX-POSE] BuildUnboundBoneSamData skip track={If(resolved Is Nothing, -1, resolved.TrackIndex)} bone='{If(resolved Is Nothing, "", resolved.BoneName)}': {ex.Message}")
            End Try
        Next

        Return result
    End Function

    ''' <summary>
    ''' ⛔⛔ LOS SIETE BITS DE LA MASCARA DE TRACK, EN UN SOLO LUGAR.
    ''' <para>Salen del bloque de mascaras del blob de spline (4 bytes por track — `lea rdi, [rdi+4]`
    ''' SIN condicion en `SkyrimSE.exe` 0x140C4CC4D). El bit dice si ESE componente viene en el frame;
    ''' si no viene, lo pone el llamador.</para>
    ''' <para>Estaban escritos como literales <c>1/2/4/8/16/32/64</c> en TRES funciones distintas de
    ''' este archivo, veintiuna veces.</para>
    ''' </summary>
    <Flags>
    Public Enum BitDeTrack
        TX = 1
        TY = 2
        TZ = 4
        Rotacion = 8
        SX = 16
        SY = 32
        SZ = 64
    End Enum

    ''' <summary>Every component of an hkQsTransform (translation, rotation, scale).</summary>
    Friend Const TodasLasComponentes As Integer = BitDeTrack.TX Or BitDeTrack.TY Or BitDeTrack.TZ Or BitDeTrack.Rotacion Or BitDeTrack.SX Or BitDeTrack.SY Or BitDeTrack.SZ

    ''' <summary>
    ''' ⛔ EL SELECTOR POR COMPONENTE, UNA SOLA VEZ, Y UN SOLO RELLENO. El local de un track en un frame: el `hkQsTransform`
    ''' son 12 floats con traslacion 0..2, rotacion 4..7 y escala 8..10; cada componente que el bit de <see cref="BitDeTrack"/>
    ''' declara sale del frame, y la que no declara (Identity) vale el NEUTRO 0 / identidad / 1, fijo adentro.
    ''' <para>pre-S7 paso 5 (unidad 5, rev-13, rev-23): es la ley del muestreador del juego para un clip normal Y para un aditivo
    ''' (FO4 0x1419B4A59..5E, 0x1419B4990..9C; SSE 0x140C4D79D..A2, 0x140C4D81D..22, 0x140C4DF5A..69), asi que el parametro
    ''' `falta` con el que cada llamador elegia su relleno (la referencia del rig o el neutro) salio: ningun llamador puede volver a
    ''' rellenar con la referencia. Una pista sin contenido en el cuadro (mascara 0) da el neutro entero.</para>
    ''' </summary>
    Public Shared Function LocalDelFrame(qs As Single(), msk As Integer) As Transform_Class
        Dim c = CuadroConNeutro(qs, msk)
        Return HkxTransformConventionHelper.ToTransformRaw(c(0), c(1), c(2), c(4), c(5), c(6), c(7), c(8), c(9), c(10))
    End Function

    ''' <summary>The 12 floats of the track's hkQsTransform as the sampler leaves them in its buffer: each component the track declares
    ''' (<see cref="BitDeTrack"/>) from the frame, each one it does not (Identity) at the neutral (the sampler's fill, FO4 0x1419B4A59..5E,
    ''' 0x1419B4990..9C; SSE 0x140C4D79D..A2, 0x140C4D81D..22, 0x140C4DF5A..69). The one owner of that fill: <see cref="LocalDelFrame"/> turns
    ''' it into the local, and the mirror (EsqueletoEspejado.Espejar) takes it whole, as the binder does with the sampler's buffer.</summary>
    Public Shared Function CuadroConNeutro(qs As Single(), msk As Integer) As Single()
        ' ⛔ EL NEUTRO DE UN `hkQsTransform` NO ES CERO. Aca habia `New Single(11) {}`, que da
        ' rotacion (0,0,0,0) y escala (0,0,0): un cuaternion de magnitud cero produce NaN al construir
        ' la matriz, y una escala cero colapsa el subarbol del hueso al origen. El neutro es
        ' T=(0,0,0), R=(0,0,0,1), S=(1,1,1) — las mismas constantes que el motor guarda en
        ' 0x142F3C730 (`[0,0,0,1]`) y 0x142F3C560 (`[1,1,1,1]`).
        ' El privado, sin clonar: no sale de la clase. `NeutroAditivo()` clona para los de afuera.
        Dim rp = _neutroAditivo
        Dim f = If(qs IsNot Nothing AndAlso qs.Length >= 12, qs, rp)
        Dim c(11) As Single
        c(0) = If((msk And BitDeTrack.TX) <> 0, f(0), rp(0))
        c(1) = If((msk And BitDeTrack.TY) <> 0, f(1), rp(1))
        c(2) = If((msk And BitDeTrack.TZ) <> 0, f(2), rp(2))
        Dim r = If((msk And BitDeTrack.Rotacion) <> 0, f, rp)
        c(4) = r(4) : c(5) = r(5) : c(6) = r(6) : c(7) = r(7)
        c(8) = If((msk And BitDeTrack.SX) <> 0, f(8), rp(8))
        c(9) = If((msk And BitDeTrack.SY) <> 0, f(9), rp(9))
        c(10) = If((msk And BitDeTrack.SZ) <> 0, f(10), rp(10))
        ' the w lanes of translation and scale go through as they come: no reader of the app takes them (ToTransformRaw reads 0..2, 4..7,
        ' 8..10; the mirror's w of the translation only reaches its own w)
        c(3) = f(3) : c(11) = f(11)
        Return c
    End Function

    ''' <summary>The track's transform as the binder writes it on its bone (<paramref name="resolved"/>.BoneIndex, the destination): as sampled
    ''' without the mirror; with it (<see cref="_espejo"/>), the sampler's whole buffer (<see cref="CuadroConNeutro"/>) mirrored for the
    ''' destination bone (Skyrim SE 0x140B1D80E..82A, Fallout 4 0x1415598EE..902), every component then the mirrored transform's. One
    ''' place for the three readers of a track (ArmarPose, BuildUnboundBoneSamData, BuildUnboundBoneWmData), so the exports agree with the view.</summary>
    Private Function PistaComoLaLigaElJuego(qs As Single(), mascara As Integer, hueso As Integer) As (Qs As Single(), Mascara As Integer)
        If _espejo Is Nothing OrElse qs Is Nothing OrElse hueso < 0 Then Return (qs, mascara)
        Return (CuadroLigado(qs, mascara, hueso), TodasLasComponentes)
    End Function

    ''' <summary>The 12 floats the binder leaves on bone <paramref name="hueso"/> for a track: the sampler's buffer
    ''' (<see cref="CuadroConNeutro"/>), mirrored for that destination bone with FLAG_MIRROR (Skyrim SE 0x140B1D80E..82A, Fallout 4
    ''' 0x1415598EE..902).</summary>
    Private Function CuadroLigado(qs As Single(), mascara As Integer, hueso As Integer) As Single()
        Dim c = CuadroConNeutro(qs, mascara)
        Return If(_espejo Is Nothing, c, _espejo.Espejar(c, hueso, _aditivoDelEspejo))
    End Function

    ''' <summary>Fallout 4 with the graph's mirrors (approved 17-dec; re\espejo\re_espejo.md 6): the generator output's pose track as the
    ''' engine hands it to the pose writer's caller, one entry per rig bone. In the engine's order:
    ''' <list type="number">
    ''' <item>the sampler: the pose in zero (0x142F3C550) and the weights in 0 (0x14155A864..8E6); the binder writes each bound bone's
    ''' track (<see cref="CuadroLigado"/>, the binder's own mirror inside) with weight 1 (0x141559927..95E) and the final weight 1 when its
    ''' copies are the rig's bones (0x1415599A9..9E6, <see cref="LigadoPorIndice"/>); with FLAG_FORCE_DENSE_POSE the fill with the
    ''' reference, or the identity for a clip additive by its binding (0x14155AAEB..B06, <see cref="RellenarPose"/>);</item>
    ''' <item>each hkbMirrorModifier, innermost first (0x1419D2D20, 0x1419D3710): <see cref="EsqueletoEspejado.EspejarPose"/>.</item>
    ''' </list>
    ''' The graph's last fill (0x14147C2B0 -&gt; 0x141497070) is the reader's: <see cref="FuenteDelHueso"/>.</summary>
    Private Function PoseDeLaSalida(transformDe As Func(Of Integer, Single()), mascaraDe As Func(Of Integer, Integer)) As SalidaDelGenerador
        Dim n = _hkxSkeleton.Bones.Count
        Dim r As New SalidaDelGenerador With {.Pose = New Single(n - 1)() {}, .Pesos = New Single(n) {}, .DePista = New Boolean(n - 1) {}}
        For b = 0 To n - 1
            Dim t = _pistasPorHueso(b)
            Dim qs = If(t >= 0, transformDe(t), Nothing)
            If qs Is Nothing Then r.Pose(b) = New Single(11) {} : Continue For
            r.Pose(b) = CuadroLigado(qs, mascaraDe(t), b)
            r.Pesos(b) = 1.0F
            r.DePista(b) = True
        Next
        r.Pesos(n) = If(_ligadoDenso, 1.0F, 0.0F)
        If _poseDensa Then RellenarPose(r.Pose, r.Pesos, If(_aditivoDelEspejo, Nothing, _hkxSkeleton.ReferencePose), r.DePista)
        For Each aditivoDelModificador In _espejosDelGrafo
            _esqueletoDelGrafo.EspejarPose(r.Pose, r.Pesos, _hkxSkeleton.ReferencePose, aditivoDelModificador, r.DePista)
        Next
        Return r
    End Function

    ''' <summary>The pose track of a generator's output (<see cref="PoseDeLaSalida"/>): n hkQsTransforms, n + 1 weights (the last, the final
    ''' weight) and, the app's bookkeeping for its exports, whether each value came from a track.</summary>
    Private NotInheritable Class SalidaDelGenerador
        Public Pose As Single()()
        Public Pesos As Single()
        Public DePista As Boolean()
    End Class

    ''' <summary>What the pose writer takes for one rig bone: its 12 floats and mask (<see cref="BitDeTrack"/>), or SinPista (the rig's
    ''' reference in a normal clip, nothing in an additive: ArmarPose's branch); DePista: the value came from a track (the exports' filter).
    ''' <list type="bullet">
    ''' <item>With the graph's mirrors (<paramref name="salida"/>): the output's entry, every component. The graph's last fill
    ''' (0x14147C2B0 -&gt; 0x141497070, re\paso5\re_paso5.md 7.1) gives a weight-0 bone the reference only when the final weight is 0
    ''' (0x141496DCE): under a non-zero final weight the bone keeps its entry (a bone no pair reaches keeps the modifier's fill,
    ''' re_espejo.md 6.2; a dense binder's unwritten bone never gets here, its clip is refused: MotivoQueFallout4NoReproduce). In an additive a
    ''' weight-0 bone gives nothing, as without the mirrors.</item>
    ''' <item>Without them: the track the binder writes on the bone (<see cref="PistaComoLaLigaElJuego"/>) or none.</item>
    ''' <item>The root of a paired clip (<see cref="_raizAlCentro"/>; user, 6 and 7-dec, both games): the identity, the last step of the pose, after the
    ''' graph's mirrors - what Skyrim SE does at the mark of a generator with bApplyMotionFromRoot (0x140BBCD70).</item>
    ''' </list></summary>
    Private Function FuenteDelHueso(resolved As ResolvedTrack, salida As SalidaDelGenerador, transformDe As Func(Of Integer, Single()),
                                    mascaraDe As Func(Of Integer, Integer)) As (Qs As Single(), Mascara As Integer, SinPista As Boolean, DePista As Boolean)
        If _raizAlCentro >= 0 AndAlso resolved.BoneIndex = _raizAlCentro Then Return (_identidadDelRelleno, TodasLasComponentes, False, True)
        If salida IsNot Nothing AndAlso resolved.BoneIndex >= 0 Then
            Dim b = resolved.BoneIndex
            If EsPesoCero(salida.Pesos(b)) AndAlso (_esAditivo OrElse EsPesoCero(salida.Pesos(salida.Pose.Length))) Then Return (Nothing, 0, True, False)
            Return (salida.Pose(b), TodasLasComponentes, False, salida.DePista(b))
        End If
        If resolved.TrackIndex < 0 Then Return (Nothing, 0, True, False)
        Dim qs = transformDe(resolved.TrackIndex)
        If qs Is Nothing Then Return (Nothing, 0, False, True)
        Dim ligada = PistaComoLaLigaElJuego(qs, mascaraDe(resolved.TrackIndex), resolved.BoneIndex)
        Return (ligada.Qs, ligada.Mascara, False, True)
    End Function

    ''' <summary>Fallout 4's fill of a generator output's pose (0x141497070 -&gt; 0x141496DC0; re\espejo\re_espejo.md 6.2), in place: nothing
    ''' when the final weight <paramref name="pesos"/>(n) is not 0 (0x141496DCE..DD3); otherwise every bone of weight 0 takes
    ''' <paramref name="referencia"/>(i), its 48 bytes (0x141496E21..F2B), or with no reference the identity T 0, R (0,0,0,1)
    ''' (0x142F3C730), S (1,1,1,1) (0x142F3C560) (0x141496DD9..E10), and then the n + 1 weights become 1.0 (0x1414970F7..10C). A weight is
    ''' 0 by ucomiss + jne: NaN counts as 0 (<see cref="EsPesoCero"/>). The sampler with FLAG_FORCE_DENSE_POSE (0x14155AB06), each
    ''' hkbMirrorModifier (0x141A5BD1E) and the graph's last step (0x14147C34E) call it.</summary>
    Public Shared Sub RellenarPose(pose As Single()(), pesos As Single(), referencia As IReadOnlyList(Of Single()), Optional dePista As Boolean() = Nothing)
        Dim n = pose.Length
        If Not EsPesoCero(pesos(n)) Then Return
        For i = 0 To n - 1
            If Not EsPesoCero(pesos(i)) Then Continue For
            pose(i) = CType(If(referencia Is Nothing, _identidadDelRelleno, referencia(i)).Clone(), Single())
            If dePista IsNot Nothing Then dePista(i) = False
        Next
        For i = 0 To n : pesos(i) = 1.0F : Next
    End Sub

    ''' <summary>The fill's identity: T 0 (xorps), R 0x142F3C730 (0,0,0,1), S 0x142F3C560 (1,1,1,1), the four lanes of each (0x141496DF7..E10).</summary>
    Private Shared ReadOnly _identidadDelRelleno As Single() = {0.0F, 0.0F, 0.0F, 0.0F, 0.0F, 0.0F, 0.0F, 1.0F, 1.0F, 1.0F, 1.0F, 1.0F}

    ''' <summary>The engine's test of a weight against 0: ucomiss 0, w then jne (0x141496DCE, 0x141496DF0, 0x1414970F7): equal or unordered.</summary>
    Friend Shared Function EsPesoCero(w As Single) As Boolean
        Return w = 0.0F OrElse Single.IsNaN(w)
    End Function

    ''' <summary>pre-S7 paso 5 (5.1): la local que el escritor de pose del juego da a un hueso del rig en un clip NORMAL, antes de lo que
    ''' conserva el nodo ligado (NodoConservado): con pista (<paramref name="qs"/> no es Nothing), el cuadro con Identity = neutro
    ''' (<see cref="LocalDelFrame"/>); sin pista, la referencia local del rig <paramref name="referencia"/> (FO4 0x14147C2B0 -&gt;
    ''' 0x141497070 -&gt; 0x141496DC0; SSE 0x140AD8720). El dueño único de «hueso sin pista → referencia» (rev-13: la segunda copia de
    ''' HkxLoadOrderAudit se borró y la usa).</summary>
    Public Shared Function LocalDelEscritor(qs As Single(), msk As Integer, referencia As Single()) As Transform_Class
        If qs Is Nothing Then Return HkxTransformConventionHelper.ToTransform(referencia)
        Return LocalDelFrame(qs, msk)
    End Function

#If DEBUG Then
    ''' <summary>DEBUG ONLY: the mutant pw-identity-from-S of ParityGate pose-writer-law [pw-identidad] - the S6 base's law, where a
    ''' component the track declares Identity took the live bone's structural S (translation, rotation, per-axis effective scale).</summary>
    Private Shared Function LocalDelFrameConFaltaDeS(qs As Single(), msk As Integer, s As Transform_Class) As Transform_Class
        Dim f = If(qs IsNot Nothing AndAlso qs.Length >= 12, qs, New Single(11) {})
        Dim se = s.EffectiveScale
        Dim tx = If((msk And BitDeTrack.TX) <> 0, f(0), s.Translation.X)
        Dim ty = If((msk And BitDeTrack.TY) <> 0, f(1), s.Translation.Y)
        Dim tz = If((msk And BitDeTrack.TZ) <> 0, f(2), s.Translation.Z)
        Dim sx = If((msk And BitDeTrack.SX) <> 0, f(8), se.X)
        Dim sy = If((msk And BitDeTrack.SY) <> 0, f(9), se.Y)
        Dim sz = If((msk And BitDeTrack.SZ) <> 0, f(10), se.Z)
        If (msk And BitDeTrack.Rotacion) <> 0 Then Return HkxTransformConventionHelper.ToTransformRaw(tx, ty, tz, f(4), f(5), f(6), f(7), sx, sy, sz)
        Return New Transform_Class With {.Translation = New Vector3(tx, ty, tz), .Rotation = s.Rotation, .Scale = 1.0F, .ScaleVector = New Vector3(sx, sy, sz)}
    End Function
#End If

    ''' <summary>WM-format DELTA transforms for the bones the HKX animation defines but the LIVE NIF
    ''' skeleton does NOT have (LiveBone Is Nothing). Mirrors <see cref="BuildUnboundBoneSamData"/>'s
    ''' track filtering, but encodes the WM delta (inv(rigRest) × frameLocal → Matrix33ToBSRotation via
    ''' ToPoseTransformData) instead of the SAM absolute local. Used by the EXPORT/save path only to
    ''' append the missing bones — NOT by BuildPose (per-frame playback). Identity deltas are skipped,
    ''' same criterion as BuildPose. Keyed by bone name; never Nothing.
    ''' <para>⛔ NO RAMIFICA POR ADITIVIDAD, y BuildPose SÍ (desde el fix del orden aditivo: bh=2 ⇒
    ''' S∘add). Consecuencia VERIFICABLE, no una magnitud estimada: en un mismo &lt;Pose&gt; del XML los
    ''' huesos LIGADOS salen con la ley del blendHint y los NO LIGADOS con <c>inv(refPose)∘frameLocal</c>
    ''' — semántica de clip NORMAL, no de delta aditivo. El archivo queda internamente ASIMÉTRICO para clips bh=2. Hueco PREEXISTENTE: el fix no
    ''' lo introduce. Arreglarlo = pasarle <c>additive</c>/<c>additiveCurrent</c>; fuera del alcance de
    ''' ese cambio a propósito.</para></summary>
    Public Function BuildUnboundBoneWmData(frameIndex As Integer) As Dictionary(Of String, PoseTransformData)
        Dim usedFrame = Math.Max(0, Math.Min(frameIndex, _animation.NumFrames - 1))
        Dim result As New Dictionary(Of String, PoseTransformData)(StringComparer.OrdinalIgnoreCase)
        Dim deFrame As Func(Of Integer, Single()) = Function(t) _animation.GetTransform(usedFrame, t)
        Dim mascaraDeFrame As Func(Of Integer, Integer) = Function(t) _animation.GetMask(usedFrame, t)
        Dim salida = If(_espejosDelGrafo.Length = 0, Nothing, PoseDeLaSalida(deFrame, mascaraDeFrame))

        For Each resolved In _tracks
            Try
                ' Only the MISSING live bones (LiveBone Is Nothing) whose value comes from a track of the clip (FuenteDelHueso), with a name
                ' and a rig rest pose.
                If resolved Is Nothing OrElse resolved.LiveBone IsNot Nothing Then Continue For
                If String.IsNullOrWhiteSpace(resolved.BoneName) Then Continue For
                If resolved.ReferencePose Is Nothing Then Continue For

                Dim fuente = FuenteDelHueso(resolved, salida, deFrame, mascaraDeFrame)
                If fuente.SinPista OrElse Not fuente.DePista OrElse fuente.Qs Is Nothing Then Continue For
                Dim ht = fuente.Qs, htMask = fuente.Mascara

                Dim s = HkxTransformConventionHelper.ToTransform(resolved.ReferencePose)   ' structural proxy = HKX rig rest
                ' MISMA ley que BuildPose (el orden lo declara el blendHint), con el round-trip
                ' inv(S)o(So add) algebraicamente CANCELADO: no es la misma expresion, es la misma ley.
                ' ⛔ Para bh=2 el delta ES el aditivo, exacto. Componer y descomponer seria un round-trip
                ' que solo agrega ruido, y PoseTransformData.Isidentity compara SIN epsilon
                ' (PoseClasses.vb:151), o sea que ese ruido DECIDE si el hueso entra al XML. Medido sobre
                ' 20.000 S sinteticos con add = identidad: sin round-trip fallan Isidentity 5.015/20.000;
                ' con round-trip 7.189/20.000 (+43 % de entradas espurias).
                ' ⛔ BuildNoAnimSyncLocal NO se aplica aca, y esta bien: el filtro de arriba es
                ' `LiveBone Is Nothing`, o sea que no hay NoAnimSyncMask que leer (se lee de resolved.LiveBone)
                ' y seria passthrough. Si manana cambia ese filtro, la asimetria vuelve callada.
                Dim delta As Transform_Class
                If _esAditivo Then
                    Dim add = LocalDelFrame(ht, htMask)
                    If _esAditivoActual Then
                        delta = add
                    Else
                        delta = s.Inverse().ComposeTransforms(add.ComposeTransforms(s))
                    End If
                Else
                    delta = s.Inverse().ComposeTransforms(LocalDelFrame(ht, htMask))
                End If
                Dim poseData = ToPoseTransformData(delta)              ' reuse → Matrix33ToBSRotation
                If Not poseData.Isidentity AndAlso Not result.ContainsKey(resolved.BoneName) Then result.Add(resolved.BoneName, poseData)
            Catch ex As Exception
                Logger.LogLazy(Function() $"[HKX-POSE] BuildUnboundBoneWmData skip track={If(resolved Is Nothing, -1, resolved.TrackIndex)} bone='{If(resolved Is Nothing, "", resolved.BoneName)}': {ex.Message}")
            End Try
        Next

        Return result
    End Function

    ''' <summary>
    ''' ⛔⛔ LOS BITS DE NO-ANIM-SYNC DEL `NiNode`, EN UN SOLO LUGAR. Son los bits 16..19 de
    ''' `NiNode.flags`, y dicen que componente del hueso NO sigue a la animacion.
    ''' <para>Estaban escritos como literales `&amp;H10000UI`..`&amp;H80000UI` en CINCO sitios distintos
    ''' (`NpcMountingResolver`, tres bloques de `FO4_FaceTint_CLI` y `FaceGenBuilder`), ninguno con
    ''' una constante con nombre.</para>
    ''' </summary>
    <Flags>
    Public Enum BitDeNoAnimSync As UInteger
        X = &H10000UI
        Y = &H20000UI
        Z = &H40000UI
        S = &H80000UI
    End Enum

    ''' <summary>La mascara compacta que consume <see cref="BuildNoAnimSyncLocal"/> (bits 1/2/4/8),
    ''' sacada de los bits 16..19 de `NiNode.flags`.</summary>
    Public Shared Function MascaraNoAnimSync(flags As UInteger) As Byte
        Dim m As Byte = 0
        If (flags And BitDeNoAnimSync.X) <> 0UI Then m = CByte(m Or 1)
        If (flags And BitDeNoAnimSync.Y) <> 0UI Then m = CByte(m Or 2)
        If (flags And BitDeNoAnimSync.Z) <> 0UI Then m = CByte(m Or 4)
        If (flags And BitDeNoAnimSync.S) <> 0UI Then m = CByte(m Or 8)
        Return m
    End Function

    ''' <summary>[NO-ANIM-SYNC] Local que produce el motor para un hueso con flag No Anim Sync: ROTACIÓN del clip
    ''' (siempre) + traslación/escala de <paramref name="structural"/> (S) para las componentes flagueadas
    ''' (mask bit0=X, 1=Y, 2=Z, 3=S), o del clip para las no flagueadas. = pose-writer 0x1413998F0 (mantiene
    ''' [out+0x30/34/38] existente por eje flagueado; escala en [out+0x3c]).</summary>
    Public Shared Function BuildNoAnimSyncLocal(clipLocal As Transform_Class, structural As Transform_Class, mask As Byte) As Transform_Class
        Dim ct = clipLocal.Translation, st = structural.Translation
        Dim fx = (mask And 1) <> 0, fy = (mask And 2) <> 0, fz = (mask And 4) <> 0, fs = (mask And 8) <> 0
        Dim scaleSrc = If(fs, structural, clipLocal)
        Return New Transform_Class With {
            .Rotation = clipLocal.Rotation,
            .Scale = scaleSrc.Scale,
            .ScaleVector = scaleSrc.ScaleVector,
            .Translation = New Vector3(If(fx, st.X, ct.X), If(fy, st.Y, ct.Y), If(fz, st.Z, ct.Z))
        }
    End Function

    ''' <summary>El neutro ADITIVO como `hkQsTransform`: cero en traslacion, identidad en rotacion
    ''' (0,0,0,1 en los slots 4..7) y uno en escala.
    ''' <para>⛔ UNA COPIA POR LLAMADA, NO EL ARREGLO COMPARTIDO. Estuvo como
    ''' `Public Shared ReadOnly ... As Single()`, y el `ReadOnly` de VB protege la REFERENCIA, no
    ''' los doce floats: un `NeutroAditivo(7) = 0.0F` en cualquier herramienta convertiria el
    ''' neutro en un cuaternion nulo y TODA pose aditiva saldria con rotacion identidad por la
    ''' guarda de `ToTransformRaw`. Los seis consumidores de hoy solo leen; el arreglo publico
    ''' compartido por todos los huesos, todos los frames y todos los hilos es la exposicion.</para>
    ''' </summary>
    Public Shared Function NeutroAditivo() As Single()
        Return CType(_neutroAditivo.Clone(), Single())
    End Function

    Private Shared ReadOnly _neutroAditivo As Single() =
        {0.0F, 0.0F, 0.0F, 0.0F, 0.0F, 0.0F, 0.0F, 1.0F, 1.0F, 1.0F, 1.0F, 0.0F}




    ''' <summary>pre-S7 paso 5 (unidades 3, 4 y 6): las entradas de la sesion. Con el rig del personaje, UNA POR HUESO DEL RIG (no por
    ''' pista): el escritor del juego recorre los huesos del rig hasta la cuenta del LOD de animacion, que con el actor visible y cerca son
    ''' todos (FO4 0x141496DC0 con word [grafo+0x3C0] de 0x14131CFF0; SSE 0x140AD8720 rellena hasta [esqueleto+0x30], 0x140BCC2C0;
    ''' re\paso5\re_paso5.md 1, 2). Cada hueso recibe su pista o queda «sin pista» (la referencia del rig, en ArmarPose).
    ''' El ligado pista -> hueso:
    '''  - todo Fallout 4, todo clip normal de Skyrim y un generador sincronizado con sAnimationBindingIndex distinto de -1: el del archivo, pista i ->
    '''    transformTrackToBoneIndices[i] del rig del personaje, copiado pista por pista, asi que si dos pistas dan el mismo hueso queda la
    '''    ultima (FO4 0x1415595D0, 0x1415597DE..80D; SSE 0x140B1D750). Sin arreglo de ligado, pista i -> hueso i (SSE 0x140B1D7D0..7D8).
    '''  - un generador sincronizado de Skyrim con sAnimationBindingIndex = -1 (<paramref name="porNombre"/>, <see cref="PistaDeCadaHuesoPorNombre"/>). Sin
    '''    ninguna pista con un nombre buscado el mapa queda vacio y el ligado es pista i -> hueso i (0x140BBC90C..914, 0x140B1D790..7D8).
    ''' Sin rig (Wardrobe Manager sin skeleton.hkx hermano): una entrada por pista con su nombre de anotacion, como la base S6.</summary>
    Private Shared Function ResolveTracks(animation As HkxAnimacionDescomprimida_Class,
                                          rig As Havok.Canon.Objects.HkObj_HkaSkeleton,
                                          skeletonSource As String,
                                          porNombre As Integer(), t2b As IReadOnlyList(Of Integer),
                                          espejo As EsqueletoEspejado,
                                          ByRef pistasPorHueso As Integer()) As List(Of ResolvedTrack)
        Dim result As New List(Of ResolvedTrack)
        Dim nPistas = animation.Animacion.NumberOfTransformTracks
        pistasPorHueso = Nothing

        If rig Is Nothing Then
            For trackIndex = 0 To nPistas - 1
                Dim nombre = If(trackIndex < animation.TrackNames.Count, animation.TrackNames(trackIndex), "")
                If String.IsNullOrWhiteSpace(nombre) Then
                    Dim ti = trackIndex
                    Logger.LogLazy(Function() $"[HKX-POSE] skip mapping track={ti}: empty bone name strategy={skeletonSource}.")
                    Continue For
                End If
                result.Add(New ResolvedTrack With {.TrackIndex = trackIndex, .BoneIndex = -1, .BoneName = nombre.Trim()})
            Next
            Return result
        End If

        Dim nHuesos = rig.Bones.Count
        Dim pistaDe = If(porNombre, PistaDeCadaHueso(nPistas, t2b, nHuesos))
        If espejo IsNot Nothing Then pistaDe = PistaDeCadaHuesoEspejado(pistaDe, espejo)
        pistasPorHueso = pistaDe

        For b = 0 To nHuesos - 1
            Dim nombre = rig.Bones(b).Name
            If String.IsNullOrWhiteSpace(nombre) Then Continue For
            result.Add(New ResolvedTrack With {.TrackIndex = pistaDe(b), .BoneIndex = b, .BoneName = nombre.Trim()})
        Next
        Return result
    End Function

    ''' <summary>The local binding of a Skyrim SE synchronized generator (S8 3.3; 0x140BB0A14 -> 0x140BBC840 -> 0x140BBD390, 0x140AA58F0): for each bone
    ''' of the rig, the FIRST track named <paramref name="prefijo"/> + the bone's name, compared byte by byte, -1 for none; a track without a bone moves
    ''' nothing (0x140BBC931, 0x140BBC9EA). Nothing = no bone found a track, so the map is empty and the binding is by index
    ''' (<see cref="PistaDeCadaHueso"/> without an array).</summary>
    Public Shared Function PistaDeCadaHuesoPorNombre(animation As HkxAnimacionDescomprimida_Class, rig As Havok.Canon.Objects.HkObj_HkaSkeleton, prefijo As String) As Integer()
        Dim primera As New Dictionary(Of String, Integer)(StringComparer.Ordinal)
        For trackIndex = 0 To Math.Min(animation.Animacion.NumberOfTransformTracks, animation.TrackNames.Count) - 1
            Dim nombre = animation.TrackNames(trackIndex)
            If nombre IsNot Nothing Then primera.TryAdd(nombre, trackIndex)
        Next
        Dim pistaDe(rig.Bones.Count - 1) As Integer
        Dim alguna = False
        For b = 0 To pistaDe.Length - 1
            Dim t As Integer
            pistaDe(b) = If(primera.TryGetValue(prefijo & rig.Bones(b).Name, t), t, -1)
            alguna = alguna OrElse pistaDe(b) >= 0
        Next
#If DEBUG Then
        ' ParityGate paired-bind's mutant: a synchronized generator binds by index (dies in [pb-sse])
        If Fo4GBufferConstants.GateMutantOn("paired-bind-by-index") Then Return Nothing
#End If
        Return If(alguna, pistaDe, Nothing)
    End Function

    ''' <summary>pre-S7 paso 5 (5.1, unidad 4) / paso 13 (ParityGate pose-writer-law [pw-sse-ligado]): the game's binding of a clip's tracks to
    ''' the character rig's bones BY INDEX, the one owner (<see cref="ResolveTracks"/> without a synchronized generator): for each of the
    ''' <paramref name="nHuesos"/> bones, the track that writes it, -1 for none. Track i goes to bone <paramref name="t2b"/>(i) (the binding's
    ''' int16 transformTrackToBoneIndices), copied track by track, so of two tracks on one bone the last wins; an index outside the rig binds
    ''' nothing; an empty (or absent) array maps track i to bone i. Fallout 4 0x1415595D0 (0x1415597DE..80D); Skyrim SE 0x140B1D750 (t2b
    ''' 0x140B1D7DA..7E1, the identity map 0x140B1D7D0..7D8, the copy 0x140B1D839..867), emulated on the exe against this function:
    ''' C:\RE-Tooling\docs\pre_s7_s7\oraculos\exportar_pw_sse_ligado.py. A track past the end of a non-empty array binds nothing.</summary>
    Public Shared Function PistaDeCadaHueso(nPistas As Integer, t2b As IReadOnlyList(Of Integer), nHuesos As Integer) As Integer()
        Dim pistaDe(Math.Max(0, nHuesos) - 1) As Integer
        For b = 0 To nHuesos - 1 : pistaDe(b) = -1 : Next
        For trackIndex = 0 To nPistas - 1
            Dim boneIndex = If(t2b IsNot Nothing AndAlso t2b.Count > 0, If(trackIndex < t2b.Count, t2b(trackIndex), -1), trackIndex)
            If boneIndex < 0 OrElse boneIndex >= nHuesos Then
                Dim ti = trackIndex, bi = boneIndex
                Logger.LogLazy(Function() $"[HKX-POSE] skip mapping track={ti}: bone index {bi} outside the rig's {nHuesos} bones.")
                Continue For
            End If
            pistaDe(boneIndex) = trackIndex
        Next
        Return pistaDe
    End Function

    ''' <summary>The mirror (approved 16-dec; re\espejo\re_espejo.md 3.3): the binding above taken through the character's mirrored skeleton.
    ''' Both binders take, track by track in order, the bone the binding gives and write the track on that bone's PAIR (Skyrim SE
    ''' 0x140B1D7F9..804 -> 0x140BFC700; Fallout 4 0x1415598CF..DF -> 0x141541B10), the last track winning on a bone. From the unmirrored
    ''' <paramref name="pistaDe"/> (by index or by name, the first track per bone): tracks in increasing order, each on the pair of every bone
    ''' it binds; two bones with one pair keep the later track, as the binder does. <see cref="EsqueletoEspejado.Armar"/> already holds every
    ''' pair inside the rig.</summary>
    Public Shared Function PistaDeCadaHuesoEspejado(pistaDe As Integer(), espejo As EsqueletoEspejado) As Integer()
        Dim n = pistaDe.Length
        Dim r(n - 1) As Integer
        For b = 0 To n - 1 : r(b) = -1 : Next
        Dim orden = Enumerable.Range(0, n).Where(Function(b) pistaDe(b) >= 0).OrderBy(Function(b) pistaDe(b)).ThenBy(Function(b) b).ToList()
        For Each b In orden
            r(espejo.Par(b)) = pistaDe(b)
        Next
        Return r
    End Function

    ''' <summary>The user's decisions of 17-dec (the mirror's report): Fallout 4 does not play, with the notice, a clip with which its binder's
    ''' simple path (Fallout4.exe 0x1415595D0, re\espejo\re_espejo.md 3.3) does what Skyrim SE's does in <see cref="MotivoQueSkyrimNoReproduce"/>
    ''' - the same rule. The first reason in this order:
    ''' <list type="number">
    ''' <item><see cref="MotivoNoReproducible.PistaFueraDelArreglo"/> (Pista: the first track past the end): the array is only tested for
    ''' being empty (Fallout 4 0x1415598B4..B7) and read per track up to the clip's track count (0x1415598BE..C1, the loop 0x141559984..99B), never
    ''' against its length.</item>
    ''' <item><see cref="MotivoNoReproducible.IndiceNegativo"/> (Pista: the first such track): only &HFFFF is skipped (Fallout 4 0x1415598C5..C9); any
    ''' other index is compared SIGNED with the pose's bone count (movsx / cmp / jge, Fallout 4 0x141559920..925), so a negative one is copied to pose +
    ''' index * 0x30 and its weight 1.0 to weights + index * 4, before both buffers (Fallout 4 0x141559927..95E); with the mirrored skeleton its pair is
    ''' -1 (Fallout 4 0x141541B18) and the same happens.</item>
    ''' <item><see cref="MotivoNoReproducible.HuesoSinEscribir"/> (Hueso: the first bone left unwritten, <see cref="LigadoPorIndice"/>): with a
    ''' repeated index the binder still counts as many copies as bones, writes 1.0 in the final weight (Fallout 4 0x1415599A9..9E6) and no fill runs
    ''' (Fallout 4 0x141496DCE..DD3: the sampler's with FLAG_FORCE_DENSE_POSE 0x14155AB06, the graph's 0x14147C34E), so that bone keeps the sampler's
    ''' zero (Fallout 4 0x142F3C550, 0x14155A864..8E6); the graph's last step then normalizes every rotation without a zero guard (0x14147C353..3B8):
    ''' rsqrt(0) = +inf, 0 * inf = NaN, and the bone reaches the writer with a NaN rotation (re_espejo.md 6.4).</item>
    ''' </list>
    ''' No clip of the corpus has any of these (re\espejo\censo_t2b_fo4.txt: 0 of 15.767 bindings with an index below -1, 0 with -1, 0 with
    ''' a track past the array, 0 with a repeated index). Its mutant is the compuerta's, pw-sse-sin-compuerta ([pw-sse-ligado] has the fixed
    ''' cases of both games).</summary>
    Public Shared Function MotivoQueFallout4NoReproduce(nPistas As Integer, t2b As IReadOnlyList(Of Integer), nHuesos As Integer,
                                                        Optional espejo As EsqueletoEspejado = Nothing) As (Motivo As MotivoNoReproducible, Pista As Integer, Hueso As Integer)
        Dim ninguno = (MotivoNoReproducible.Ninguno, -1, -1)
#If DEBUG Then
        ' the compuerta's mutant, both games: the compuerta gone
        If Fo4GBufferConstants.GateMutantOn("pw-sse-sin-compuerta") Then Return ninguno
#End If
        If t2b IsNot Nothing AndAlso t2b.Count > 0 Then
            If nPistas > t2b.Count Then Return (MotivoNoReproducible.PistaFueraDelArreglo, t2b.Count, -1)
            For trackIndex = 0 To nPistas - 1
                If t2b(trackIndex) < -1 Then Return (MotivoNoReproducible.IndiceNegativo, trackIndex, -1)
            Next
        End If
        Dim ligado = LigadoPorIndice(nPistas, t2b, nHuesos, espejo)
        Return If(ligado.SinEscribir.Length = 0, ninguno, (MotivoNoReproducible.HuesoSinEscribir, -1, ligado.SinEscribir(0)))
    End Function

    ''' <summary>pre-S7 paso 13 (user decisions of 16-dec: such a clip is NOT played, with the notice, the rule of rev12-04; ParityGate
    ''' pose-writer-law [pw-sse-ligado]): why Skyrim SE's binder 0x140B1D750 would work on memory it does not define with this clip, the
    ''' first reason in this order (the binder's every case, emulated: oraculos\exportar_pw_sse_ligado.py; re\paso13\re_paso13.md 2):
    ''' <list type="number">
    ''' <item><see cref="MotivoNoReproducible.PistaFueraDelArreglo"/> (Pista: the first track past the end): the loop runs every track of the
    ''' clip (inc bx / cmp [rsp+0x80], 0x140B1D8A5..8B2) and reads the index [data + bx*2] (0x140B1D7DA..7E1); the array is only tested
    ''' for being empty (0x140B1D790..794), never against its length.</item>
    ''' <item><see cref="MotivoNoReproducible.IndiceNegativo"/> (Pista: the first such track): the int16 index is compared SIGNED with the
    ''' pose's bone count (movsx / cmp ebp, r14d / jge, 0x140B1D831..837), so a negative one is copied to pose + index * 0x30, before the
    ''' buffer (0x140B1D83C..867), and its bit set before the bitset (movsxd / sar, 0x140B1D86E..885).</item>
    ''' <item><see cref="MotivoNoReproducible.HuesoSinEscribir"/> (Hueso: the first bone left unwritten): the binder counts COPIES (inc
    ''' [rsp+0x20], 0x140B1D888) and sets the dense bit when they equal the bone count (0x140B1D8E9..906); with a repeated index a bone is
    ''' never written and no fill runs (the graph's generate 0x140AC7C4D..C61; 0x140AD8720 / 0x140AECD20 on the dense bit): it keeps the
    ''' output buffer's content.</item>
    ''' </list>
    ''' With an empty array track i is bone i (0x140B1D7D0..7D8). The pose's count is the rig's (the actor near, rev-12). Fallout 4's binder
    ''' 0x1415595D0 writes a weight per bone and has no such count (re\paso13\d_fo4_1415595D0.txt). No clip of the corpus has any of the
    ''' three (re\paso13\censo_t2b_sse.txt). Create asks it wherever the binder reads the binding's array: every binding by index of Skyrim
    ''' SE, the setup having no retargeting mapper (0x140AE8113..18B; Create's comment). The binder's 8th argument is the character's mirrored
    ''' skeleton only for a generator with FLAG_MIRROR (bit 2 of [gen+0x73], 0x140AEB1BA..1D6 -> 0x140AFFEB0; with it 0x140BFC700 /
    ''' 0x140BFBF80 map each bone to its pair). With <paramref name="espejo"/> (the mirror, approved 16-dec) the binder counts the copy on the
    ''' bone's pair (0x140B1D7F9..809): the bone left unwritten is a pair's; a negative index still writes outside (its pair is -1,
    ''' 0x140BFC708). <see cref="MotivoDelEspejo"/> takes the indices past the rig, which with the mirror read past the pair map.</summary>
    Public Shared Function MotivoQueSkyrimNoReproduce(nPistas As Integer, t2b As IReadOnlyList(Of Integer), nHuesos As Integer,
                                                      Optional espejo As EsqueletoEspejado = Nothing) As (Motivo As MotivoNoReproducible, Pista As Integer, Hueso As Integer)
        Dim ninguno = (MotivoNoReproducible.Ninguno, -1, -1)
#If DEBUG Then
        ' ParityGate pose-writer-law's mutant: the compuerta gone (dies in [pw-sse-ligado])
        If Fo4GBufferConstants.GateMutantOn("pw-sse-sin-compuerta") Then Return ninguno
#End If
        Dim conArreglo = t2b IsNot Nothing AndAlso t2b.Count > 0
        If conArreglo AndAlso nPistas > t2b.Count Then Return (MotivoNoReproducible.PistaFueraDelArreglo, t2b.Count, -1)
        If conArreglo Then
            For trackIndex = 0 To nPistas - 1
                If t2b(trackIndex) < 0 Then Return (MotivoNoReproducible.IndiceNegativo, trackIndex, -1)
            Next
        End If
        Dim ligado = LigadoPorIndice(nPistas, t2b, nHuesos, espejo)
        Return If(ligado.SinEscribir.Length = 0, ninguno, (MotivoNoReproducible.HuesoSinEscribir, -1, ligado.SinEscribir(0)))
    End Function

    ''' <summary>The binder's count by index, the one owner for both games: the copies it makes (Skyrim SE inc [rsp+0x20], 0x140B1D888;
    ''' Fallout 4 0x141559936..939) and, when they equal the rig's <paramref name="nHuesos"/> (Skyrim SE: the dense bit, 0x140B1D8E9..906;
    ''' Fallout 4: 1.0 in the final weight, 0x1415599A9..9E6), the bones no copy reached, in increasing order (none otherwise). Track t
    ''' binds bone <paramref name="t2b"/>(t), or t with an empty array; a negative index copies nothing here (Fallout 4 skips &HFFFF,
    ''' 0x1415598C5..C9; any other negative is refused before, as in Skyrim SE), nor one past the rig (Skyrim SE 0x140B1D809..80C, Fallout 4
    ''' 0x1415598E5..EC); with <paramref name="espejo"/> the copy lands on the bone's pair (Skyrim SE 0x140B1D7F9..804, Fallout 4 0x1415598CF..DF).</summary>
    Public Shared Function LigadoPorIndice(nPistas As Integer, t2b As IReadOnlyList(Of Integer), nHuesos As Integer,
                                           espejo As EsqueletoEspejado) As (Copias As Integer, SinEscribir As Integer())
        If nHuesos <= 0 Then Return (0, Array.Empty(Of Integer)())
        Dim conArreglo = t2b IsNot Nothing AndAlso t2b.Count > 0
        Dim escrito(nHuesos - 1) As Boolean
        Dim copias = 0
        For trackIndex = 0 To nPistas - 1
            If conArreglo AndAlso trackIndex >= t2b.Count Then Exit For
            Dim b = If(conArreglo, t2b(trackIndex), trackIndex)
            If b < 0 OrElse b >= nHuesos Then Continue For
            copias += 1
            escrito(If(espejo Is Nothing, b, espejo.Par(b))) = True
        Next
        If copias <> nHuesos Then Return (copias, Array.Empty(Of Integer)())
        Return (copias, Enumerable.Range(0, nHuesos).Where(Function(b) Not escrito(b)).ToArray())
    End Function

    ''' <summary>Liga cada entrada al hueso del esqueleto vivo que el juego liga a ese nombre: el PRIMERO del preorden del 3D (FO4
    ''' 0x1413994A0 -> 0x1416C6510; SSE el hash del arbol aplanado, 0x140EF530E; re\paso5\re_paso5.md 4), que es el que guarda
    ''' SkeletonInstance.SkeletonDictionary. Captura S = Original o Mount (la base del delta de la capa Pose) y la referencia del rig.</summary>
    Private Shared Sub BindLiveSkeletonTracks(tracks As List(Of ResolvedTrack),
                                              rig As Havok.Canon.Objects.HkObj_HkaSkeleton,
                                              liveSkeleton As SkeletonInstance)
        If tracks Is Nothing OrElse liveSkeleton Is Nothing OrElse liveSkeleton.SkeletonDictionary Is Nothing Then Return

        For Each resolved In tracks
            If resolved Is Nothing OrElse String.IsNullOrWhiteSpace(resolved.BoneName) Then Continue For

            Dim liveBone As HierarchiBone_class = Nothing
            If liveSkeleton.SkeletonDictionary.TryGetValue(resolved.BoneName, liveBone) AndAlso liveBone IsNot Nothing Then
                resolved.LiveBone = liveBone
                Dim s = liveBone.OriginalLocaLTransform
                If liveBone.MountDeltaTransform IsNot Nothing Then s = s.ComposeTransforms(liveBone.MountDeltaTransform)
                resolved.StructuralLocal = s
                resolved.StructuralLocalInverse = s.Inverse()
            End If

            If rig IsNot Nothing AndAlso rig.ReferencePose IsNot Nothing AndAlso
               resolved.BoneIndex >= 0 AndAlso resolved.BoneIndex < rig.ReferencePose.Count Then
                resolved.ReferencePose = rig.ReferencePose(resolved.BoneIndex)
            End If
        Next
    End Sub

    Private Shared Function IsValidSkeleton(skeleton As Havok.Canon.Objects.HkObj_HkaSkeleton) As Boolean
        Return skeleton IsNot Nothing AndAlso
               skeleton.Bones IsNot Nothing AndAlso
               skeleton.ReferencePose IsNot Nothing AndAlso
               skeleton.Bones.Count > 0 AndAlso
               skeleton.ReferencePose.Count = skeleton.Bones.Count
    End Function

    Private Shared Sub TrackDeltaDiagnostics(delta As Transform_Class, diagnostics As HkxPoseImportDiagnostics)
        Dim translation = delta.Translation
        Dim translationLength = New Vector3(translation.X, translation.Y, translation.Z).Length()
        If translationLength > diagnostics.MaxDeltaTranslation Then diagnostics.MaxDeltaTranslation = translationLength

        Dim rot = delta.Rotation
        Dim trace = rot.M11 + rot.M22 + rot.M33
        Dim cosAngle = Math.Clamp((trace - 1.0F) * 0.5F, -1.0F, 1.0F)
        Dim degrees = CSng(Math.Acos(cosAngle) * 180.0 / Math.PI)
        If Single.IsFinite(degrees) AndAlso degrees > diagnostics.MaxDeltaRotationDegrees Then diagnostics.MaxDeltaRotationDegrees = degrees
    End Sub

    ''' <remarks>⛔⛔ EL TRIPLE <c>Yaw/Pitch/Roll</c> DE ESTA SALIDA ES EJE·ÁNGULO, no Euler. Quien
    ''' decide cómo se decodifica es <c>Poses_class.Source</c>, en
    ''' <c>Transform_Class.New(PoseTransformData, Pose_Source_Enum)</c>: la rama WardrobeManager usa
    ''' <c>BSRotationToMatrix33</c> y la ScreenArcher usa <c>EulerXYZToMatrix33</c>. Por eso esta función
    ''' y <c>BuildUnboundBoneSamData</c> NO se pueden unificar aunque llenen los mismos campos: la de
    ''' allá produce Euler porque su pose sale con <c>Source = ScreenArcher</c>.
    ''' <para>⛔ Copiaba sólo <c>Scale</c>, y eso era una BOMBA: mientras el HKX venía promediado, un
    ''' delta siempre salía uniforme y la línea funcionaba de casualidad. Al conservar el HKX su escala
    ''' per-eje, <c>ComposeTransforms</c> pasa a emitir <c>Scale = 1</c> con todo en <c>ScaleVector</c>
    ''' ⇒ esta función escribía 1 y tiraba la escala ENTERA. Peor: un hueso cuyo único cambio fuera la
    ''' escala quedaba <c>Isidentity = True</c> y NI SIQUIERA ENTRABA a la pose. El remarks viejo ya lo
    ''' predecía y daba tres razones para no arreglarlo — las tres CAÍDAS: <c>Clone</c> ahora copia el
    ''' per-eje, el XML ahora lo escribe, y el clip ya no se promedia.</para>
    ''' <para>⚠️ CONSECUENCIA DECLARADA: al copiarlo, huesos que antes se descartaban por
    ''' <c>Isidentity</c> ahora ENTRAN a la pose, y <c>SaveImportedHkxPoseXml</c> escribe más
    ''' <c>&lt;Bone&gt;</c>. El dato es legítimo (es la escala real del clip) y BodySlide ignora los
    ''' atributos que no conoce, pero cambia cuántos huesos trae una pose.</para></remarks>
    Public Shared Function ToPoseTransformData(source As Transform_Class) As PoseTransformData
        Dim rot = Transform_Class.Matrix33ToBSRotation(source.Rotation)
        Return New PoseTransformData With {
            .X = source.Translation.X,
            .Y = source.Translation.Y,
            .Z = source.Translation.Z,
            .Yaw = rot.X,
            .Pitch = rot.Y,
            .Roll = rot.Z,
            .Scale = source.Scale,
            .ScaleX = source.ScaleVector.X,
            .ScaleY = source.ScaleVector.Y,
            .ScaleZ = source.ScaleVector.Z
        }
    End Function

    Private Shared Function CloneDiagnostics(source As HkxPoseImportDiagnostics) As HkxPoseImportDiagnostics
        Return New HkxPoseImportDiagnostics With {
            .AnimationDisplayPath = source.AnimationDisplayPath,
            .SkeletonDisplayPath = source.SkeletonDisplayPath,
            .MappingStrategy = source.MappingStrategy,
            .SkeletonSource = source.SkeletonSource,
            .SkeletonName = source.SkeletonName,
            .UsedAnimationTrackNames = source.UsedAnimationTrackNames,
            .Frames = source.Frames,
            .Tracks = source.Tracks,
            .ImportedBones = source.ImportedBones,
            .SkippedMissingLiveBones = source.SkippedMissingLiveBones,
            .SkippedInvalidBindings = source.SkippedInvalidBindings,
            .MaxDeltaTranslation = source.MaxDeltaTranslation,
            .MaxDeltaRotationDegrees = source.MaxDeltaRotationDegrees,
            .Warning = source.Warning
        }
    End Function

    Private NotInheritable Class ResolvedTrack
        ''' <summary>La pista del clip que escribe este hueso; -1 = hueso del rig sin pista (recibe la referencia del rig en un
        ''' clip normal, nada en un aditivo).</summary>
        Public Property TrackIndex As Integer
        ''' <summary>El hueso del rig del personaje; -1 sin rig (ligado por nombre de pista).</summary>
        Public Property BoneIndex As Integer
        Public Property BoneName As String
        Public Property LiveBone As HierarchiBone_class
        ''' <summary>S_b = O×Mount del hueso vivo al crear la sesión: la base de la capa Pose, Δ = inv(S) × la local escrita; con capa Morph
        ''' la base es S × Morph, la Morph leída al armar cada pose (pre-S7 paso 13, ArmarPose).</summary>
        Public Property StructuralLocal As Transform_Class
        Public Property StructuralLocalInverse As Transform_Class
        ''' <summary>Pose de referencia del hueso: los 12 floats crudos del `hkQsTransform`,
        ''' que es lo que entrega el objeto generado. La conversion a `Transform_Class` la hace
        ''' `HkxTransformConventionHelper.ToTransform`.</summary>
        Public Property ReferencePose As Single()
    End Class
End Class

' =====================================================================================================================================
' GeneradorSincronizado - pre-S7 paso 5 (F1-H1, 5.1) and S8 (6.1, 6.2): the synchronized clip generator a clip plays under, or the explicit
' SinGenerador. Every caller of HkxPoseImportSession.Create passes one; there is no default.
'  - SinGenerador: a clip that is not paired - it binds by its file's binding (HkxPoseImportSession).
'  - A Skyrim BSSynchronizedClipGenerator (vtable 0x141A02DF8): its SyncAnimPrefix ([gen+0x58]), sAnimationBindingIndex ([gen+0x128]) and
'    bApplyMotionFromRoot ([gen+0x6E]). On activation (0x140BB0910), with index -1 it binds by name, prefix + bone name, the first matching track
'    (0x140BB0A14 -> 0x140BBC840 -> 0x140BBD390); with another index it plays the character's animationNames[index] with that file's binding.
'  - Fallout 4 has no such class: a paired clip is the one its graph plays on an event of SyncAnimData (Pareado; BehaviorClipEnumerator), a normal
'    clip that binds by its file.
' Every paired clip is shown with the rig's root at the centre, in both games (user, 6 and 7-dec).
' The mirror (approved 16-dec, «como el juego»; re\espejo\re_espejo.md): the hkbClipGenerator's FLAG_MIRROR (flags bit 2, Skyrim SE
' [gen+0x73], Fallout 4 [gen+0xBF]) with the character's mirroredSkeletonInfo (EspejoDelPersonaje): the sampler then hands the binder the
' character's mirrored skeleton (Skyrim SE 0x140AEB1BA..1D6, Fallout 4 0x1414AFACB..AE0) and the session binds through it (EsqueletoEspejado).
' The graph's mirrors (approved 17-dec, 6 u; re_espejo.md 6): Fallout 4's hkbMirrorModifiers around the clip generator (EspejosDelGrafo).
' =====================================================================================================================================
Public NotInheritable Class GeneradorSincronizado

    ''' <summary>No synchronized generator and no mirror: the clip binds by its file.</summary>
    Public Shared ReadOnly SinGenerador As New GeneradorSincronizado(Nothing)

    ''' <summary>The prefix of the tracks of the second actor of a file: with "", the only SyncAnimPrefix of Skyrim SE's 769 generators (S8 5.1).</summary>
    Public Const PrefijoDelSegundo As String = "2_"

    ''' <summary>The generator's SyncAnimPrefix ("" for the lead entry, "2_" for the partner); Nothing for no synchronized generator.</summary>
    Public ReadOnly Property Prefijo As String

    ''' <summary>The mirror the clip generator plays with: the character's mirroredSkeletonInfo when the hkbClipGenerator has FLAG_MIRROR and the
    ''' character has one; Nothing otherwise (the engine binds unmirrored: no flag, 0x140AEB1BE / 0x1414AFAD6; or no info, 0x140AFFEE0 /
    ''' 0x141489E7A). NPC Manager offers such an entry labelled «(mirrored)» (BehaviorClipEnumerator).</summary>
    Public ReadOnly Property Espejo As EspejoDelPersonaje

    ''' <summary>Fallout 4: the behavior graph's hkbMirrorModifiers that wrap the clip generator on the path the entry plays (re\espejo\re_espejo.md 6);
    ''' Nothing for none. They mirror the generator's whole output after the binder (<see cref="Espejo"/> is the binder's own mirror).</summary>
    Public ReadOnly Property EspejosDelGrafo As EspejosDelGrafo

    ''' <summary>The generator's sAnimationBindingIndex: -1 binds by name; another one plays the character's animationNames[index] with its file's binding.</summary>
    Public ReadOnly Property AnimationBindingIndex As Integer = -1

    ''' <summary>The generator's bApplyMotionFromRoot: at its mark the engine sets the pose of the first bone without a parent to the identity
    ''' (0x140BBCD70). The app does it for every paired clip (<see cref="Pareado"/>), so nothing reads it to decide a pose.</summary>
    Public ReadOnly Property ApplyMotionFromRoot As Boolean

    ''' <summary>An animation of two actors: every Skyrim synchronized generator, and Fallout 4's clips of SyncAnimData. The session puts its root at the
    ''' centre.</summary>
    Public ReadOnly Property Pareado As Boolean

    ''' <summary>The parts this entry plays (Skyrim SE; LeyDePareadosSse): the one the game sends the event to, its partner.</summary>
    Public ReadOnly Property Papel As PapelDelPareado

    ''' <summary>The event of the lead comes from an attack (LeyDePareadosSse): the parts are called attacker and victim.</summary>
    Public ReadOnly Property DeAtaque As Boolean

    Public Sub New(prefijo As String, Optional espejo As EspejoDelPersonaje = Nothing, Optional espejosDelGrafo As EspejosDelGrafo = Nothing,
                   Optional indice As Integer = -1, Optional movimientoDeLaRaiz As Boolean = False, Optional pareado As Boolean = False,
                   Optional papel As PapelDelPareado = PapelDelPareado.Ninguno, Optional deAtaque As Boolean = False)
        Me.Prefijo = prefijo
        Me.Espejo = espejo
        Me.EspejosDelGrafo = espejosDelGrafo
        AnimationBindingIndex = indice
        ApplyMotionFromRoot = movimientoDeLaRaiz
        Me.Pareado = pareado OrElse prefijo IsNot Nothing
        Me.Papel = papel
        Me.DeAtaque = deAtaque
    End Sub

    ''' <summary>Two generators the list shows as one entry: the parts of both, and paired when one is (Fallout 4: a file that some event of SyncAnimData plays, and
    ''' another path too, is a paired one, as it is for Wardrobe Manager, which only has the file).</summary>
    Friend Function UnidoA(otro As GeneradorSincronizado) As GeneradorSincronizado
        If (Papel Or otro.Papel) = Papel AndAlso (DeAtaque OrElse Not otro.DeAtaque) AndAlso (Pareado OrElse Not otro.Pareado) Then Return Me
        Return New GeneradorSincronizado(Prefijo, Espejo, EspejosDelGrafo, AnimationBindingIndex, ApplyMotionFromRoot, Pareado OrElse otro.Pareado, Papel Or otro.Papel, DeAtaque OrElse otro.DeAtaque)
    End Function

    ''' <summary>The clip binds with the generator's local binding, by name (index -1), not with its file's.</summary>
    Public ReadOnly Property LigaPorNombre As Boolean
        Get
            Return Prefijo IsNot Nothing AndAlso AnimationBindingIndex = -1
        End Get
    End Property

    ''' <summary>The blendHint of the binding the clip plays with: the local binding's is NORMAL (0x140BBC8BF), else <paramref name="delArchivo"/>, the
    ''' file's.</summary>
    Public Function BlendHint(delArchivo As Integer) As Integer
        Return If(LigaPorNombre, 0, delArchivo)
    End Function

    ''' <summary>THE ONE ANSWER to «is it additive?», for the session and for the picker's mark: 1 and 2 of the binding the clip plays with
    ''' (hkbClipGenerator, Fallout 4 0x1414AFEDD: (hint - 1) &lt;= 1, unsigned).</summary>
    Public Function EsAditivo(blendHintDelArchivo As Integer) As Boolean
        Dim bh = BlendHint(blendHintDelArchivo)
        Return bh = 1 OrElse bh = 2
    End Function

    ''' <summary>How many mirrors the entry plays with: the binder's (FLAG_MIRROR) and each modifier's. Each is one more application of the
    ''' engine's mirror (re_espejo.md 6.1: nothing recognizes two mirrors or cancels them), so the bar labels the count.</summary>
    Public ReadOnly Property CuantosEspejos As Integer
        Get
            Return If(Espejo Is Nothing, 0, 1) + If(EspejosDelGrafo Is Nothing, 0, EspejosDelGrafo.Aditivos.Count)
        End Get
    End Property

End Class

''' <summary>The parts of an animation of two actors: the one the game sends the event to (an IDLE's subject), and its partner, whose graph gets the event with
''' «pa_» added or taken off (0x14054F980).</summary>
<Flags>
Public Enum PapelDelPareado
    Ninguno = 0
    Iniciador = 1
    Companero = 2
End Enum

''' <summary>Fallout 4: the hkbMirrorModifiers of the behavior graph that wrap a clip generator, in the order they apply (re\espejo\re_espejo.md 6.1,
''' 6.6): hkbModifierGenerator::generate (0x1419D2D20) applies its modifier to its child's output, an hkbModifierList (0x1419D3710) its
''' modifiers in array order, each through the wrapper 0x14153F0F0 only when enabled; so the innermost applies first. Each one is
''' hkbMirrorModifier::modify (0x1419D2620 -> 0x141A5BC60) with the character's mirrored skeleton (0x141489E40, the binder's same object:
''' without the character's mirroredSkeletonInfo the modifier does nothing, 0x1419D264C, and the enumerator gives no chain).</summary>
Public NotInheritable Class EspejosDelGrafo
    ''' <summary>The character's mirroredSkeletonInfo the mirrored skeleton is built from (EsqueletoEspejado.Armar).</summary>
    Public ReadOnly Property Personaje As EspejoDelPersonaje
    ''' <summary>Each modifier's hkbMirrorModifier.isAdditive (+0x58), in application order (innermost first): the byte of the mirrored
    ''' transform (0x141A5C0A1..AF), not the clip's blendHint.</summary>
    Public ReadOnly Property Aditivos As IReadOnlyList(Of Boolean)
    ''' <summary>The clip generator's FLAG_FORCE_DENSE_POSE ([gen+0xBF] &amp; 8): the sampler fills the pose before the first modifier
    ''' (0x14155AAEB..B06; re_espejo.md 6.3). Read only here: without a modifier the result is the same either way (re\paso5\re_paso5.md 7.1).</summary>
    Public ReadOnly Property PoseDensa As Boolean

    Public Sub New(personaje As EspejoDelPersonaje, aditivos As IReadOnlyList(Of Boolean), poseDensa As Boolean)
        If personaje Is Nothing Then Throw New ArgumentNullException(NameOf(personaje))
        If aditivos Is Nothing OrElse aditivos.Count = 0 Then Throw New ArgumentException("A chain has at least one modifier.", NameOf(aditivos))
        Me.Personaje = personaje
        Me.Aditivos = aditivos.ToArray()
        Me.PoseDensa = poseDensa
    End Sub
End Class

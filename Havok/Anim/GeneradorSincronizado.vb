' =====================================================================================================================================
' GeneradorSincronizado - pre-S7 paso 5 (F1-H1, 5.1; the contract of HkxPoseImportSession.Create that S8 6.1 completes without changing
' the signature): the synchronized clip generator a clip plays under, or the explicit SinGenerador. Every caller of Create passes one;
' there is no default.
'  - SinGenerador: every Fallout 4 clip and every normal Skyrim clip - the clip binds by its file's binding (HkxPoseImportSession).
'  - A Skyrim BSSynchronizedClipGenerator (vtable 0x141A02DF8): its SyncAnimPrefix ([gen+0x58], HkObj_BSSynchronizedClipGenerator) - on
'    activation it binds by name, prefix + bone name, the first matching track (0x140BB0A14 -> 0x140BBC840 -> 0x140BBD390).
' S8 adds sAnimationBindingIndex, bApplyMotionFromRoot and the role to this same owner (S8 6.1, 6.2); paso 5 carries only the prefix and
' does not label (S8 does).
' The mirror (approved 16-dec, «como el juego»; re\espejo\re_espejo.md): the hkbClipGenerator's FLAG_MIRROR (flags bit 2, Skyrim SE
' [gen+0x73], Fallout 4 [gen+0xBF]) with the character's mirroredSkeletonInfo (EspejoDelPersonaje): the sampler then hands the binder the
' character's mirrored skeleton (Skyrim SE 0x140AEB1BA..1D6, Fallout 4 0x1414AFACB..AE0) and the session binds through it (EsqueletoEspejado).
' The graph's mirrors (approved 17-dec, 6 u; re_espejo.md 6): Fallout 4's hkbMirrorModifiers around the clip generator (EspejosDelGrafo).
' =====================================================================================================================================
Public NotInheritable Class GeneradorSincronizado

    ''' <summary>No synchronized generator and no mirror: the clip binds by its file.</summary>
    Public Shared ReadOnly SinGenerador As New GeneradorSincronizado(Nothing)

    ''' <summary>The generator's SyncAnimPrefix ("" for the lead entry, "2_" for the partner); Nothing for no synchronized generator.</summary>
    Public ReadOnly Property Prefijo As String

    ''' <summary>The mirror the clip generator plays with: the character's mirroredSkeletonInfo when the hkbClipGenerator has FLAG_MIRROR and the
    ''' character has one; Nothing otherwise (the engine binds unmirrored: no flag, 0x140AEB1BE / 0x1414AFAD6; or no info, 0x140AFFEE0 /
    ''' 0x141489E7A). NPC Manager offers such an entry labelled «(mirrored)» (BehaviorClipEnumerator).</summary>
    Public ReadOnly Property Espejo As EspejoDelPersonaje

    ''' <summary>Fallout 4: the behavior graph's hkbMirrorModifiers that wrap the clip generator on the path the entry plays (re\espejo\re_espejo.md 6);
    ''' Nothing for none. They mirror the generator's whole output after the binder (<see cref="Espejo"/> is the binder's own mirror).</summary>
    Public ReadOnly Property EspejosDelGrafo As EspejosDelGrafo

    Public Sub New(prefijo As String, Optional espejo As EspejoDelPersonaje = Nothing, Optional espejosDelGrafo As EspejosDelGrafo = Nothing)
        Me.Prefijo = prefijo
        Me.Espejo = espejo
        Me.EspejosDelGrafo = espejosDelGrafo
    End Sub

    ''' <summary>How many mirrors the entry plays with: the binder's (FLAG_MIRROR) and each modifier's. Each is one more application of the
    ''' engine's mirror (re_espejo.md 6.1: nothing recognizes two mirrors or cancels them), so the bar labels the count.</summary>
    Public ReadOnly Property CuantosEspejos As Integer
        Get
            Return If(Espejo Is Nothing, 0, 1) + If(EspejosDelGrafo Is Nothing, 0, EspejosDelGrafo.Aditivos.Count)
        End Get
    End Property

End Class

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

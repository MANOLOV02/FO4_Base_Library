Option Strict On
Option Explicit On

Imports FO4_Base_Library.Canon

''' <summary>WHAT AN ACTOR'S PERMANENT ABILITIES SHOW ON IT, SKYRIM SE (RE-Tooling docs\efectos_habilidad_sse\re.md 1): the ghosts' glow, the storm atronach's trail of fire. An ability of constant effect keeps
''' its magic effects active; each, once the actor has its 3D (0x1405BCDE0 -&gt; 0x1405BD6B0 -&gt; 0x1405DB1A0), hangs its art (ARTO, 0x1405DB287) and puts its shader (EFSH, 0x1405DB398).
''' <list type="bullet">
''' <item>Only for good with «FX Persist» (MGEF flag 12: 0x1405DC810, 0x1405DE71A, 0x1405D6A8D): without it the shader fades and the art leaves in seconds (0x14026CE29..CE6A, 0x1405D6D35..DBA). Never with
''' «No Hit Effect» (27, 0x1405BCFE5..ED).</item>
''' <item>A «Hit Visuals» (RFCT) replaces the art and the shader of the MGEF, one of them empty included (0x14014B740, 0x14014B700).</item>
''' <item>The game asks a condition, of the spell's effect or of the MGEF, while it plays: <see cref="Visual.Conditional"/>.</item>
''' <item>A leveled spell list gives no ability: the game gathers from it what the actor can cast and leaves the abilities out (0x1406FDAE0, 0x1406FDBAB..BB4); they come from the spells alone (0x1406D609C..12F).</item>
''' </list>
''' Gate: EstadoAbGate --ability-visuals, against censo_sse.tsv, counted apart; mutant (Debug) ability-persist-ignored.</summary>
Public Module AbilityVisualsLaw

    ''' <summary>One effect that stays: the ARTO and the EFSH it shows, 0 = none.</summary>
    Public Structure Visual
        Public MagicEffect As UInteger
        Public ArtObject As UInteger
        Public Shader As UInteger
        Public Conditional As Boolean

        ''' <summary>The view shows it.</summary>
        Public ReadOnly Property Shown As Boolean
            Get
                Return Not Conditional
            End Get
        End Property
    End Structure

    ''' <summary>Cast Type 0 = Constant Effect; PRKE\Type 1 = Ability.</summary>
    Private Const ConstantEffect As UInteger = 0UI
    Private Const PerkAbility As Byte = 1

    ''' <summary>The visuals of the actor whose spells are <paramref name="spells"/> (its own and its race's, in that order) and whose perks are <paramref name="perks"/>. The shader of the last one is the one on
    ''' the body (0x14026D4E0); no installed actor has two.</summary>
    Public Function VisualsOf(pm As PluginManager, spells As IEnumerable(Of UInteger), perks As IEnumerable(Of UInteger)) As List(Of Visual)
        Dim r As New List(Of Visual), seen As New HashSet(Of UInteger)
        For Each s In spells : AddSpell(pm, s, seen, r) : Next
        For Each p In perks
            Dim perk = TryCast(ViewOf(pm, p, "PERK", Function(rec) Canon.CanonRecords.Perk(rec, pm)), Canon.PerkSSE)
            If perk Is Nothing Then Continue For
            For Each e In perk.Effects.Cast(Of Canon.PerkSSE_Effects)()
                If e.HeaderType = PerkAbility Then AddSpell(pm, e.EffectDataAbility, seen, r)
            Next
        Next
        Return r
    End Function

    ''' <summary>A spell of that type (SPIT\Type) is put on the actor for good when it is built: a disease (1) and an ability (4), by the same way (0x1405CFDE0 and its mask 0x412, 0x140150310; an addiction, 10, is
    ''' left out, 0x1406D6083).</summary>
    Friend Function IsApplied(type As UInteger) As Boolean
#If DEBUG Then
        ' ParityGate ability-visuals [av-types]'s directed mutant
        If Fo4GBufferConstants.GateMutantOn("ability-not-disease") Then Return type = 4UI
#End If
        Return type = 1UI OrElse type = 4UI
    End Function

    ''' <summary>The record <paramref name="formID"/> of that signature by <paramref name="view"/>; Nothing for any other.</summary>
    Private Function ViewOf(pm As PluginManager, formID As UInteger, signature As String, view As Func(Of PluginRecord, Object)) As Object
        Dim rec = If(formID = 0UI, Nothing, pm.GetRecord(formID))
        Return If(rec Is Nothing OrElse rec.Header.Signature <> signature, Nothing, view(rec))
    End Function

    ''' <summary>A form of an actor's spell list: what an ability of it leaves on. <paramref name="seen"/>: the ones already added (the same ability twice is one, 0x1405D1470).</summary>
    Private Sub AddSpell(pm As PluginManager, formID As UInteger, seen As HashSet(Of UInteger), r As List(Of Visual))
        If Not seen.Add(formID) Then Return
        Dim spell = TryCast(ViewOf(pm, formID, "SPEL", Function(rec) Canon.CanonRecords.Spel(rec, pm)), Canon.SpelSSE)
        If spell Is Nothing OrElse Not IsApplied(spell.DataType) OrElse spell.DataCastType <> ConstantEffect Then Return
        For Each e In spell.Effects.Cast(Of Canon.SpelSSE_Effects)()
            Dim fx = TryCast(ViewOf(pm, e.EffectBaseEffect, "MGEF", Function(rec) Canon.CanonRecords.Mgef(rec, pm)), Canon.MgefSSE)
            If fx Is Nothing OrElse fx.DataFlagsNoHitEffect Then Continue For
            Dim stays = fx.DataFlagsFXPersist
#If DEBUG Then
            If Fo4GBufferConstants.GateMutantOn("ability-persist-ignored") Then stays = True
#End If
            If Not stays Then Continue For
            Dim v As New Visual With {.MagicEffect = e.EffectBaseEffect, .ArtObject = fx.DataHitEffectArt, .Shader = fx.DataHitShader,
                                      .Conditional = e.Conditions.Count > 0 OrElse fx.Conditions.Count > 0}
            Dim hit = TryCast(ViewOf(pm, fx.DataHitVisuals, "RFCT", Function(rec) Canon.CanonRecords.Rfct(rec, pm)), Canon.RfctSSE)
            If hit IsNot Nothing Then v.ArtObject = hit.EffectDataEffectArt : v.Shader = hit.EffectDataShader
            If Not IsRecord(pm, v.ArtObject, "ARTO") Then v.ArtObject = 0UI
            If Not IsRecord(pm, v.Shader, "EFSH") Then v.Shader = 0UI
            If v.ArtObject <> 0UI OrElse v.Shader <> 0UI Then r.Add(v)
        Next
    End Sub

    Private Function IsRecord(pm As PluginManager, formID As UInteger, signature As String) As Boolean
        Return formID <> 0UI AndAlso String.Equals(pm.GetRecord(formID)?.Header.Signature, signature, StringComparison.Ordinal)
    End Function

End Module

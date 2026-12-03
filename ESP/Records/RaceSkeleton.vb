Option Strict On
Option Explicit On

''' <summary>THE ONE CHOICE OF A RACE'S SKELETON BY SEX (shadows v3 §13.2, D8; user decision 15-nov-2026 «Sí, unificar»: the closed chapter of
''' animations touched only to unify, with the result of today). The text of the record's ANAM of the sex (RACE ANAM\Male Skeletal Model /
''' ANAM\Female Skeletal Model, the schema's fields; TESRace::skeletonModels[sex], +0x98); when that text is empty, the other sex's. The fallback
''' to the other sex is the rule both former choosers had (NpcStateResolver.ResolveSkeletonKey of NPC Manager, ResolvedRaceBehavior.Skeleton of the
''' library); it is NOT declared engine law: what the engine gives a female actor of a race whose ANAM names one sex is open (v2 D8, NPC Manager's
''' pending item, outside this wave). Returns the path as the record stores it ("" when neither sex brings one); each caller turns it into its own
''' key (NPC Manager: NameUtils.NormalizeDictionaryKeyWithMeshesPrefix and its warning). Gate: ParityGate race-skeleton-equivalence (every RACE ×
''' sex of both games' installed Data against both former bodies; mutant race-skeleton-no-fallback).</summary>
Public NotInheritable Class RaceSkeleton

    Private Sub New()
    End Sub

    ''' <summary>The skeleton path of <paramref name="race"/> for the sex (see the class).</summary>
    Public Shared Function Key(race As Canon.IRace, isFemale As Boolean) As String
        If race Is Nothing Then Return ""
        Return Key(race.MaleSkeletalModel, race.FemaleSkeletalModel, isFemale)
    End Function

    ''' <summary>The same choice over the two ANAM texts already read (ResolvedRaceBehavior keeps them as MaleSkeleton / FemaleSkeleton).</summary>
    Public Shared Function Key(maleAnam As String, femaleAnam As String, isFemale As Boolean) As String
        Dim propio = If(isFemale, femaleAnam, maleAnam)
#If DEBUG Then
        ' GATE (ParityGate race-skeleton-equivalence, its mutant): the sex's ANAM alone, without the other sex's when it is empty - what the
        ' one-sex records of the corpus tell apart (FO4 2, Skyrim SE 5 winning records, measured by the gate).
        If Fo4GBufferConstants.GateMutantOn("race-skeleton-no-fallback") Then Return propio
#End If
        Return If(propio <> "", propio, If(isFemale, maleAnam, femaleAnam))
    End Function
End Class

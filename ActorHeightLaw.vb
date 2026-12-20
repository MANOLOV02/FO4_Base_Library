' =====================================================================================================================================
' ActorHeightLaw - pre-S7 paso 8 (F1-H5; propuesta_pre_s7.md 2.10.6, the answer to Q15 (a) with the reviewer's ACUERDO; the user's decision
' of 2-dic, pre_s7\decisiones_usuario.md:57-59: «Debe respetarse y el azar en el medio»). THE ACTOR'S SCALE and where it goes. Citations:
' C:\RE-Tooling\docs\pre_s7_s7\re\paso8\re_altura.md (dumps d_*.txt there and in re\paso3).
'  - Fallout 4: 0x1404FF850 = the reference's scale (u16 [ref+0x108] x 0.01, 0x1404FF85A..877) x 0x14065A450(npc, ref, race), which is
'    (race height for the sex: [race+0x180 + sex*4], 0x14065A4CC; 1.0 when [npc+0x14] = 7, the player, 0x14065A49E..4AA, or with no race,
'    0x14065A4BB) x (the NPC's height: Height Min [npc+0x284] + (Height Max [npc+0x288] - Min) x a draw seeded with the reference's FormID,
'    0x14065A462..49A; no draw when the range is 0, 0x14065A48C). 0x1404FF8C0 writes it in the scale of the 3D root's local.
'  - Skyrim SE: 0x1402E6F30 = the reference's scale (u16 [ref+0x98] x 0.01) x 0x1403C65C0 = (race height for the sex [race+0xF8 + sex*4],
'    0x1403C65ED; 1.0 with no race, 0x1403C65D4..DF) x the NPC's Height [npc+0x1F8] (0x1403C65F6); no player test, no draw.
'  - Where the app has no reference (NPC Manager draws the NPC base): the reference's scale is 1 and where the game draws, the MIDDLE
'    (the user's decision) - the caller passes them.
'  - The 3D root is the skeleton.nif's own root (not in the hkx: the pose writer never writes it): Pose puts the factor on THAT bone's
'    Morph layer (SkeletonInstance.NombreDeLaRaiz), so it scales the whole actor around its origin, above every animated bone (the Morph
'    layer survives the animation; OriginalGetGlobalTransform, the mount's, does not carry it: RaizDelActor.LocalEnLaVista stays scale 1).
' =====================================================================================================================================
Public Module ActorHeightLaw

    ''' <summary>The NPC's height range as the engine holds it after loading the record (Fallout 4) - <paramref name="nam6"/> «Height Min» /
    ''' <paramref name="nam4"/> «Height Max», Nothing = the subrecord is absent:
    ''' <list type="bullet">
    ''' <item>the constructor puts both at 1.0 (0x14064ED10: 0x14064ED1A, 0x14064ED27);</item>
    ''' <item>NAM6, then NAM4, in the record's order (the schema's, WbSchemaGen_FO4 Rec_NPC_; measured 4.473 of 4.473 NPC_ of the installed
    ''' load order: out\paso8\censo_altura8.txt): NAM6 0 -&gt; 1.0 (0x14064F580..586) and Max raised to it when it is above
    ''' (0x14064F58F..59D); NAM4 0 -&gt; 1.0 (0x14064F3F9..3FF) and Min lowered to it when it is below (0x14064F408..416);</item>
    ''' <item>InitItem puts 1.0 where either is still 0 (0x140657834..850).</item>
    ''' </list>
    ''' Skyrim SE: NAM6 «Height» only (the constructor 1.0, 0x1403BBD9C; 0 -&gt; 1.0, 0x1403BC2F4..303); Max = Min.</summary>
    Public Function AlturasDelNpc(nam6 As Single?, nam4 As Single?, juego As Config_App.Game_Enum) As (Min As Single, Max As Single)
        If juego = Config_App.Game_Enum.Skyrim Then
            Dim h As Single = 1.0F
            If nam6.HasValue Then h = If(nam6.Value = 0.0F, 1.0F, nam6.Value)
            Return (h, h)
        End If
        Dim mn As Single = 1.0F, mx As Single = 1.0F
        If nam6.HasValue Then
            mn = If(nam6.Value = 0.0F, 1.0F, nam6.Value)
            If mn > mx Then mx = mn
        End If
        If nam4.HasValue Then
            mx = If(nam4.Value = 0.0F, 1.0F, nam4.Value)
            If mx < mn Then mn = mx
        End If
        If mn = 0.0F Then mn = 1.0F
        If mx = 0.0F Then mx = 1.0F
        Return (mn, mx)
    End Function

    ''' <summary>THE ACTOR'S SCALE (see the module): Fallout 4 = escalaRef x (race x NPC), the NPC's height with the draw at the middle;
    ''' Skyrim SE = escalaRef x (race x NAM6). <paramref name="raza"/> = the parsed RACE (Nothing: 1.0, as the engine without a race);
    ''' <paramref name="esMujer"/> = the raw sex of the NPC of the traits; <paramref name="esJugador"/> = the NPC is the player (FormID 7;
    ''' Fallout 4 only); <paramref name="heightMin"/> / <paramref name="heightMax"/> = AlturasDelNpc's (Skyrim SE: both the NAM6). Each
    ''' product in float32, in the engine's order.</summary>
    Public Function Factor(raza As Canon.IRace, esMujer As Boolean, esJugador As Boolean, heightMin As Single, heightMax As Single,
                           escalaRef As Single, juego As Config_App.Game_Enum) As Single
#If DEBUG Then
        ' mutant ah-one (pre-S7 paso 16, rev-p16-03: the sweep of NPCs with this law off): the actor without its height
        If Fo4GBufferConstants.GateMutantOn("ah-one") Then Return escalaRef
#End If
        Dim deRaza As Single = 1.0F
        If juego = Config_App.Game_Enum.Skyrim Then
            Dim rs = TryCast(raza, Canon.RaceSSE)
            If rs IsNot Nothing Then deRaza = If(esMujer, rs.FemaleHeight, rs.MaleHeight)
            Return escalaRef * (deRaza * heightMin)
        End If
        Dim npc As Single = heightMin
        Dim rango As Single = heightMax - heightMin
        If rango <> 0.0F Then npc = heightMin + 0.5F * rango
        Dim rf = TryCast(raza, Canon.RaceFO4)
        If Not esJugador AndAlso rf IsNot Nothing Then deRaza = If(esMujer, rf.DataFemaleHeight, rf.DataMaleHeight)
        Return escalaRef * (deRaza * npc)
    End Function

    ''' <summary>Where the actor's scale goes: the scale of the 3D root's local (Fallout 4 0x1404FF8C0, [3d+0x6C]; Skyrim SE 0x1403036A0,
    ''' [3d+0x78]) - a pose with that factor on <paramref name="raiz"/>, the skeleton file's root bone (SkeletonInstance.NombreDeLaRaiz),
    ''' for its Morph layer (SkeletonInstance.ApplyBoneMorphPose). Replaces NPC Manager's PoseMath.BuildRaceHeightPose: no key «Root» and no
    ''' gate of its own (a scale of 1 moves nothing). Debug mutant ah-root-bone: the factor on «Root» (ParityGate actor-height-law).</summary>
    Public Function Pose(factor As Single, raiz As String) As Poses_class
        Dim p As New Poses_class With {
            .Name = "Actor Height",
            .Source = Poses_class.Pose_Source_Enum.WardrobeManager,
            .Transforms = New Dictionary(Of String, PoseTransformData)(StringComparer.OrdinalIgnoreCase)
        }
        Dim clave = raiz
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("ah-root-bone") Then clave = "Root"
#End If
        If Not String.IsNullOrEmpty(clave) Then p.Transforms(clave) = New PoseTransformData With {.Scale = factor}
        Return p
    End Function

End Module

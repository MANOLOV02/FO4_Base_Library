' =====================================================================================================================================
' NodoConservado - pre-S7 paso 5 (F1-H1, plan_implementacion.md 5.2; rev-02, rev-14): THE one owner of «what the bound node keeps», the
' component of the actor's node that the engine's pose writer does NOT write, and the value it keeps. Both games, one place.
'  - Fallout 4: the No-Anim-Sync axes of the BOUND node's own flags (bits 16-18 translation, 19 scale): the writer 0x1413998F0 keeps the
'    node's local on each flagged axis (0x141399B13..BDC translation, 0x141399C50..C72 scale). The bound node is the skeleton's (or the
'    actor tree's) node that the name binds to (0x1413994A0 -> 0x1416C6510): a skinned garment's NiNode never enters the actor's 3D
'    (AttachSkinnedObject 0x14035E960 detaches every non-geometry child, 0x14035ED4D..EDB5; 0x14035F890 swaps each skin bone for the
'    skeleton's node of that name, 0x14035F915..93D), so its flags never reach the writer (re\paso5\re_paso5.md 7.2).
'  - Skyrim SE: the SCALE, always - the writer 0x140BDFA20 writes rotation and translation and never [node+0x78]; and no No-Anim-Sync axis
'    (Skyrim's lockTranslation 0x140AA01E0 is compiled with no caller).
'  - The kept value is LocalDelNif: the node's local before any write (the skeleton.nif's, or the actor tree's node), stored on the bone by
'    whoever creates it (HierarchiBone_class.LocalDelNif).
'  - pre-S7 paso 13 (F1-H6, E1): with what an appearance mod wrote on the node before the writer runs - RaceMenu's node transforms, the
'    bone's Morph layer (Conservada) - so on an animated bone of Skyrim SE only the transform's scale survives, as in the game.
' The Skyrim scale law (cause 8 of the fixed control) lives ONLY here: the writer side (LocalEscrita) and the rest side
' (OriginalDeLaPasadaA). CONFIRMED in the real game (8-dec-2026, vanilla Skyrim SE, Helgen, several animated women): the local scale of
' NPC L/R Hand reads 0.85168010 / 0.85167992 - the exact float of skeleton_female.nif - and does not change while animating; men read 1.0
' (C:\RE-Tooling\docs\pre_s7_s7\re\paso5\confirmacion_juego_sse\re.md). The Bone Colossus (NPC Root 0.9) could not be measured in the game:
' it follows the same cited law.
' Debug mutant (the fixed control's Skyrim oracle, plan 5.6b): "sse-escala-pasada-a" - the scale of the pass A Original instead of LocalDelNif.
' =====================================================================================================================================
Public Module NodoConservado

    ''' <summary>The hkQsTransform of the clip (12 floats: translation 0..2, rotation 4..7, scale 8..10) and the components the track
    ''' declares (<see cref="HkxPoseImportSession.BitDeTrack"/>) as the pose writer turns them into the node's local - a NiTransform: a
    ''' rotation matrix, a translation and ONE scale float. Both games' writers build the rotation from the normalized quaternion alone
    ''' (Fallout 4 0x1413999FA..141399B00, the 3x3 at [out+0..0x28]; Skyrim SE 0x140BDFA20) and:
    ''' <list type="bullet">
    ''' <item>a node that keeps its scale (Skyrim SE always: 0x140BDFA20 never writes [node+0x78]; Fallout 4 the No-Anim-Sync bit 19,
    ''' 0x141399C50..C6C) gets no scale of the clip: the clip's scale components are left out (neutral 1) and <see cref="LocalEscrita"/>
    ''' gives the node's;</item>
    ''' <item>any other node gets the clip's scale X only, as its one scale float ([out+0x3C] = [qs+0x20], 0x141399C6E..C72); Y and Z never
    ''' reach the node, so they take X's value (or the neutral when the track does not declare X).</item>
    ''' </list>
    ''' The app's local is one matrix (HkxTransformConventionHelper.ToTransformRaw: scale times rotation, split back by column norms); with
    ''' this the scale it gets is uniform, so the rotation it splits out is the quaternion's. A clip with a uniform scale is unchanged.</summary>
    Public Function PistaQueEscribe(qs As Single(), mascaraDeLaPista As Integer, hueso As HierarchiBone_class) As (Qs As Single(), Mascara As Integer)
        Dim escala = CInt(HkxPoseImportSession.BitDeTrack.SX Or HkxPoseImportSession.BitDeTrack.SY Or HkxPoseImportSession.BitDeTrack.SZ)
        If (MascaraEscrita(hueso) And 8) <> 0 Then Return (qs, mascaraDeLaPista And Not escala)
        If qs Is Nothing OrElse qs.Length < 12 Then Return (qs, mascaraDeLaPista)
        If (mascaraDeLaPista And HkxPoseImportSession.BitDeTrack.SX) = 0 Then Return (qs, mascaraDeLaPista And Not escala)
        Dim x = qs(8)
        If qs(9) = x AndAlso qs(10) = x AndAlso (mascaraDeLaPista And escala) = escala Then Return (qs, mascaraDeLaPista)
        Dim c = CType(qs.Clone(), Single())
        c(9) = x : c(10) = x
        Return (c, mascaraDeLaPista Or escala)
    End Function

    ''' <summary>The writer keeps the bound node's scale in this game (Skyrim SE, 0x140BDFA20).</summary>
    Private Function ConservaEscala() As Boolean
        Return Config_App.Current.Game <> Config_App.Game_Enum.Fallout4
    End Function

    ''' <summary>The No-Anim-Sync mask (bits 1/2/4/8 of <see cref="HkxPoseImportSession.MascaraNoAnimSync"/>) of the bound node with flags
    ''' <paramref name="banderas"/>: Fallout 4 its bits 16-19; Skyrim SE 0 (no No-Anim-Sync).</summary>
    Public Function MascaraDelNodo(banderas As UInteger) As Byte
        If ConservaEscala() Then Return 0
        Return HkxPoseImportSession.MascaraNoAnimSync(banderas)
    End Function

    ''' <summary>The local the engine's writer leaves on <paramref name="hueso"/> for the pose local <paramref name="local"/>: the components
    ''' the bound node keeps take the node's local before the writer (<see cref="Conservada"/>: Fallout 4 the bone's No-Anim-Sync axes;
    ''' Skyrim SE the scale), the rest the pose's.</summary>
    Public Function LocalEscrita(local As Transform_Class, hueso As HierarchiBone_class) As Transform_Class
        Dim mascara = MascaraEscrita(hueso)
        If mascara = 0 Then Return local
        Return HkxPoseImportSession.BuildNoAnimSyncLocal(local, Conservada(hueso), mascara)
    End Function

    ''' <summary>pre-S7 paso 13 (F1-H6; E1 «como el juego», user decision of 3-dec; propuesta_pre_s7.md 2.10.7): the local an ADDITIVE clip's
    ''' absolute leaves on <paramref name="hueso"/> (HkxPoseImportSession.ArmarPose: S o add or add o S, the rest S being the base pose the app
    ''' has). Skyrim SE: the scale is the node's (<see cref="Conservada"/>), additive or not - 0x140BDFA20 never writes [node+0x78].
    ''' Fallout 4: the absolute as it is - its No-Anim-Sync axes already took S's on the delta (ArmarPose, the paso-5 law for additives).</summary>
    Public Function LocalEscritaDelAditivo(absoluto As Transform_Class, hueso As HierarchiBone_class) As Transform_Class
        If Not ConservaEscala() Then Return absoluto
        Return HkxPoseImportSession.BuildNoAnimSyncLocal(absoluto, Conservada(hueso), 8)
    End Function

    ''' <summary>pre-S7 paso 13 (F1-H6, E1): the bound node's local just before the engine's pose writer writes it - the value of every
    ''' component the writer leaves alone. It is the .nif's local (<c>LocalDelNif</c>) with what an appearance mod wrote on the node:
    ''' RaceMenu's node transforms, <c>m_localTransform = (*baseTransform) * transform</c> (skee64 NiTransformInterface.cpp:493 and :711; the
    ''' base is the node of the race's skeleton file, :644-651 -&gt; NodeTransformCache::GetBaseTransform :845-916), written ONCE per event
    ''' (a preset PresetInterface.cpp:278 / :1641, Papyrus PapyrusNiOverride.cpp:1265 / :1295, an attach SkeletonExtender.cpp:181), never per
    ''' frame. The writer's every pass rewrites the rest, so on a written bone only the kept components of that write survive: in Skyrim SE
    ''' the scale (0x140BDFA20; skyrim_escritor.md 0, 6, 9). The app holds that write as the bone's Morph layer
    ''' (<c>MorphDeltaTransform</c>: NpcMorphPoseResolver.BuildSseNodeScalePose, Original o override as skee's base * override); here the
    ''' two compose by the engine's operator* (<see cref="EngineCompositor.Compose"/>: Skyrim SE 0x1403059A0, S = B.s * A.s, the product
    ''' skse64 NiTypes.cpp:214 takes too). Without a Morph layer, LocalDelNif itself.
    ''' <para>Fallout 4 (rev13-01): no bone of a rig has a Morph layer there - the app writes it on the skeleton file's root (the height) and on
    ''' the FMRS face bones of the race's FacialBoneRegions table, and none of them is a bone of any race's skeleton.hkx (226 (race, sex), 0
    ''' in the intersection: re\paso13\censo_morph_rig_fo4.txt). So in Fallout 4 this and the base S o Morph of ArmarPose are the paso-5
    ''' law, bit for bit; nothing here states what Fallout 4's writer 0x1413998F0 does with a morph, which no data of the corpus reaches.</para></summary>
    Public Function Conservada(hueso As HierarchiBone_class) As Transform_Class
        Dim delNif = hueso.LocalDelNif
#If DEBUG Then
        If ConservaEscala() AndAlso Fo4GBufferConstants.GateMutantOn("sse-escala-pasada-a") Then delNif = hueso.OriginalLocaLTransform
#End If
        If delNif Is Nothing Then Throw New InvalidOperationException($"Bone '{hueso.BoneName}' has no LocalDelNif: whoever creates a bone of the 3D sets it.")
        Dim morph = hueso.MorphDeltaTransform
        If morph Is Nothing Then Return delNif
        Return EngineCompositor.FromEngine(EngineCompositor.Compose(EngineCompositor.ToEngine(delNif), EngineCompositor.ToEngine(morph), ConservaEscala()))
    End Function

    ''' <summary>The components of <paramref name="hueso"/> the writer leaves alone, as the mask of BuildNoAnimSyncLocal (bits 1/2/4 translation,
    ''' 8 scale): the bone's No-Anim-Sync mask (the bound node's, <see cref="MascaraDelNodo"/>) and, in Skyrim SE, the scale. An additive
    ''' clip's delta takes it too (its kept components are the delta's identity, so S o delta keeps S's).</summary>
    Public Function MascaraEscrita(hueso As HierarchiBone_class) As Byte
        Dim mascara = hueso.NoAnimSyncMask
        If ConservaEscala() Then mascara = CByte(mascara Or 8)
        Return mascara
    End Function

    ''' <summary>The rest Original that the skeleton's pass A (SkeletonInstance.MergeHkxSkeleton: the rig's world re-expressed under the
    ''' node's parent) leaves on a bone it moves: in Skyrim SE with the node's own scale (LocalDelNif), since the writer never writes the
    ''' scale (0x140BDFA20); in Fallout 4 the pass A value as it is.</summary>
    Public Function OriginalDeLaPasadaA(pasadaA As Transform_Class, localDelNif As Transform_Class) As Transform_Class
        If Not ConservaEscala() OrElse localDelNif Is Nothing Then Return pasadaA
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("sse-escala-pasada-a") Then Return pasadaA
#End If
        Return New Transform_Class With {.Translation = pasadaA.Translation, .Rotation = pasadaA.Rotation, .Scale = localDelNif.Scale, .ScaleVector = localDelNif.ScaleVector}
    End Function

End Module

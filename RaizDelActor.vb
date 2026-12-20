' =====================================================================================================================================
' RaizDelActor - pre-S7 paso 5 (F1-H1, unit 25; plan_implementacion.md 5.0, rev-24; re\paso5\re_paso5.md 9, 10): THE one function that
' gives the local of the actor's 3D root - the skeleton.nif's own root node, never a node above it. The engine never keeps the local the
' .nif brings on it:
'  - Fallout 4: REFR::Load3D (0x14050AF40, slot 134 of TESObjectREFR) loads the skeleton with flag 0x10, turns a NiNode root into a
'    BSFadeNode that copies its local (0x1417B3B9B..BD6 -> 0x14217C970, 0x14217CD2D..CDCD) and then overwrites that local with the
'    reference's: translation = the ACHR position (0x14050B608..624), rotation = only the Z angle for an actor (0x140510690,
'    0x14050B631..6A2), scale = the reference's scale x the height (0x1404FF850, 0x14050B6AE..6BD); every position update writes it again
'    (0x140565F00; 0x1404F4640).
'  - Skyrim SE: Load3D (slot 106, 0x1402E9EE0) takes the clone of the skeleton.nif, which 0x140277E20 already set to the identity
'    (0x140278AD6..B25), and overwrites translation [ref+0x54..5C] (0x1402EA378..387), rotation with only the Z angle for an actor
'    (0x1402EA38A..3CD) and scale word [ref+0x98] * 0.01 x the height (0x1403C65C0; 0x1402EA507..53C); position updates rewrite
'    translation and rotation (0x1402DFD50).
' In the view the actor stands at the origin with no turn: translation 0 and rotation identity, and scale 1: the actor's scale (the height,
' pre-S7 paso 8, F1-H5) goes on this same root as its Morph layer (ActorHeightLaw.Pose; propuesta_pre_s7.md 2.10.6, Q15 (a)), so the mount
' (OriginalGetGlobalTransform) does not carry it and it is applied once (rev-24.2).
' Only the actor's assembly of NPC Manager uses it (MainForm.PrepareSkeleton through SkeletonInstance.PonerLaRaizDelActorEnEscena, and the
' actor tree in NpcMountingResolver.ColgarPorElArbolDelActor): Wardrobe Manager, FaceTint and the harnesses keep the skeleton as the file.
' =====================================================================================================================================
Public Module RaizDelActor

    ''' <summary>The local of the actor's 3D root in the view (see the module's header).</summary>
    Public Function LocalEnLaVista() As Transform_Class
        Return New Transform_Class()
    End Function

End Module

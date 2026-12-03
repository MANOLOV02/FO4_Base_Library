Imports OpenTK.Mathematics

''' <summary>THE DEFERRED LIGHTS AND COMPOSITE OF THE PREVIEW'S FALLOUT 4 FRAME (ola 4; D:\WinTmp\rc\ola4\re.md 1.3, 1.4, 2.3): which
''' transcribed b10 / b11 technique each pass draws with the exe's Settings defaults (.data, never an INI: user rule), and the constants
''' their writers write - BSDFLightShader::SetupGeometry 0x142246C20, BSDFCompositeShader SetupTechnique 0x142216AC0 / SetupGeometry
''' 0x1422174F0 - with the rig as the world: every rig light is a directional light drawn with the sun's program and its own shadow map
''' (decision of the PLAN, ola 4: the rig gives the lights, their directions, intensities and the map's area; the game the
''' computation; no positional light).</summary>
Friend Module Fo4DeferredLightLaw

    ''' <summary>The sun's technique (0x1421F5E71..638A) with the .data Settings: [0x142F97B44] (.data 1) -&gt; 0x202 | the filter
    ''' 0x142271530(min(uiOrthoShadowFilter, 5)) = 1 &lt;&lt; (3 + 18) = 0x200000 FILTER_POISSON (uiOrthoShadowFilter .data 3, 0x142F99450;
    ''' the min kept by the ctor at [0x142F99428], 0x142246830..852); iDirShadowSplits .data 2 (0x142F985B8): no DIRSPLITS=3 (bit 27,
    ''' 0x1421F5E92..E9B); BLENDSPLIT (bit 24) when [0x143E71D94] = max(fBlendSplitDirShadow, 0) &gt; 0 (fBlendSplitDirShadow .data 100,
    ''' 0x142F97B68; 0x142181A8D / AE7; 0x1421F6373..638A). Without shadow 0x201. AMBIENT (bit 17) fused when there is no tiled lighting
    ''' (at least iTiledLightingMinLights lights), the list [0x143E62198] is empty ([0x143E621A8] = 0) and [ssn + 0x150] = 0
    ''' (0x1421F5E9F..ECB): the preview runs none of those. Records: 0x01200202 rec3227, 0x01220202 rec3232, 0x201 rec3321, 0x20201
    ''' rec3109.</summary>
    Friend Function SunTechnique(shadow As Boolean, ambient As Boolean) As UInteger
        Dim t As UInteger = If(shadow, &H200000UI Or &H202UI Or &H1000000UI, &H201UI)
        If ambient Then t = t Or &H20000UI
#If DEBUG Then
        ' ShadowGate --fo4-light-law's mutants (Fo4GBufferConstants.GateMutantOn, the one switch).
        If Fo4GBufferConstants.GateMutantOn("dfl-sun-ini") Then t = If(shadow, &H8200202UI, t)          ' the INI permutation (rec3133)
        If Fo4GBufferConstants.GateMutantOn("dfl-no-blendsplit") AndAlso shadow Then t = t And Not &H1000000UI
#End If
        Return t
    End Function

    ''' <summary>The ambient alone (0x20000 rec3107, 0x1421F739E..7470): drawn when no light pass carries it fused.</summary>
    Friend Const AmbientTechnique As UInteger = &H20000UI

    ''' <summary>The composite's techniques (0x1421F82A0; RE_FO4_DEFERRED_FRAME 4.1, RE_SAO_BOTH 5.10): pass 1 0x88 (rec3432) into RT 2;
    ''' pass 2 (group 0xA ? 0x20 : 0x60) | 0x800 SSLR | 0x100 SSSSS | 0x200 APPLY_AO with the .data Settings (bScreenSpaceReflections 1
    ''' 0x142F97210, bScreenSpaceSubsurfaceScattering 1 0x142F97228, bSAOEnable 1 0x142F986D0): 0xB60 (rec3495); group 0xA is set only by
    ''' the interface forward 0x14217AEA0 (re.md H-4). With the post off (user rule 3-oct-2026: what is image space goes only with "Apply
    ''' post process") neither the SAO nor the SSLR chain runs: 0x160 (rec3505).</summary>
    Friend Const CompositePass1 As UInteger = &H88UI
    Friend Function CompositePass2(postOn As Boolean) As UInteger
        Return If(postOn, &HB60UI, &H160UI)
    End Function

    ''' <summary>The techniques the frame draws, built at the programs' start. The focus shadow's pass (rec3271, 0x00250202) left the frame with the app's shadow
    ''' (shadows v3 §2.1, §10.1): its program stays transcribed (rule 8), outside this list.</summary>
    Friend ReadOnly AppLightTechniques As UInteger() = {SunTechnique(True, True), SunTechnique(True, False), SunTechnique(False, True),
                                                        SunTechnique(False, False), AmbientTechnique}
    Friend ReadOnly AppCompositeTechniques As UInteger() = {CompositePass1, CompositePass2(True), CompositePass2(False)}

    ''' <summary>The default rig's softness (PreviewLightRig.DefaultPreset, "Portrait": 2.0, the value every preset has; shadows v3 §5.3 AppShadowLaw.DefaultSoftness,
    ''' the top of the floor by quality, PreviewLightRig.ShadowSoftnessFloor).</summary>
    Friend ReadOnly DefaultRigSoftness As Single = PreviewLightRig.DefaultPreset().Rig.ShadowSoftnessTexels

    ''' <summary>The composite's DynamicResolutionParams (cb2 name 5; 0x14221765F..659): (sx - 1 / W, sy - 1 / H, 1, 1), s = the dynamic
    ''' resolution scale [0x142F4E708] / [0x142F4E70C] (.data 1.0).</summary>
    Friend Function DynamicResolutionParams(w As Integer, h As Integer) As Vector4
        Return New Vector4(1.0F - 1.0F / w, 1.0F - 1.0F / h, 1.0F, 1.0F)
    End Function

    ''' <summary>The composite's SunColor.w (0x142217ACB..AD3) = [0x142F987D0], 8.0 in the .data; SunDirection.w (0x142217A30..A38) =
    ''' [0x143E5F10C], a .bss value only the sky update writes (0x1406C76D7 / 0x1406C7DE3): 0 without a sky (the preview has none).</summary>
    Friend Const SunColorW As Single = 8.0F
    Friend Const SunDirectionW As Single = 0.0F
End Module

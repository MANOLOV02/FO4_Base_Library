Imports NiflySharp
Imports NiflySharp.Blocks

''' <summary>HOW SKYRIM SE DRAWS ONE SHAPE IN THE WORLD RENDER: its pass group, whether its depth goes into the z-prepass and
''' with which alpha test, the depth function and write of its colour pass, the main-pass alpha test and the cb12[42].z its
''' lighting tail sees. One pure law (gate ParityGate `sse-pass-law`), read by RenderAll / Render / the prepass.
''' Sources (SkyrimSE.exe 1.7.104.0): Tools/re-docs/RE_SSE_PASS_GROUPS_DEPTH_2026-10-03.md (groups 1-2, lists and finishes
''' 3, final table 4, prepass alpha law 10, main-pass alpha 12, depth branches 11), RE_SSE_LIGHTING_PREPASS_FOGTAIL_2026-10-03.md
''' (slot 0x2B 1.2-1.5, EQUAL 4), RE_SSE_ZPREPASS_BGSM_JSON_2026-10-03.md (the prepass 0x141538FA0 and its copy).
''' <para>The preview's frame is a world render with early-Z on (default, [0x143336405] = 0), no fade (currentFade 1: no
''' fade node fades), not first person (acc+0xB9 = 0), camera above water, no particle draws and no LOD copies.</para></summary>
Friend Module SseRenderPassLaw

    ''' <summary>What the law reads from a shape: its shader property flags (SLSF1 / SLSF2 bits as nif.xml numbers them),
    ''' its NiAlphaProperty and its geometry.</summary>
    Friend Structure SseShapeInputs
        Public IsEffect As Boolean
        ''' <summary>BSEffect: baseColor.a (material+0x54); BSLighting: materialAlpha (+0x80). The fade is 1.</summary>
        Public Alpha As Single
        Public AlphaPropertyPresent As Boolean
        Public Blend As Boolean
        Public Test As Boolean
        ''' <summary>NiAlphaProperty threshold byte (+0x32).</summary>
        Public TestRef As Byte
        Public ZTest As Boolean          ' SLSF1 31
        Public ZWrite As Boolean         ' SLSF2 0
        Public Decal As Boolean          ' SLSF1 26
        Public DynamicDecal As Boolean   ' SLSF1 27
        Public HairSoftLighting As Boolean ' SLSF1 18 (clib kHairTint: the "decal that writes depth" bit)
        Public Refraction As Boolean     ' SLSF1 15
        Public TempRefraction As Boolean ' SLSF1 2
        Public Falloff As Boolean        ' SLSF1 6 (effect)
        Public Billboard As Boolean      ' SLSF2 13 (bit 45)
        Public NoTransparencyMultisampling As Boolean ' SLSF2 22 (bit 54)
        Public LodLandscape As Boolean   ' SLSF2 1
        Public ProjectedUV As Boolean    ' SLSF1 23
        Public ParallaxOcclusion As Boolean ' SLSF1 28
        Public MultiTextureLandscape As Boolean ' SLSF1 14
        Public MultiIndexSnow As Boolean ' SLSF2 9 (bit 41)
        Public Specular As Boolean       ' SLSF1 0
        Public Slsf1Bit30 As Boolean     ' SLSF1 30: the second snow test (0x14151AAD1..AD5)
        Public LodObjects As Boolean     ' SLSF2 2 (bit 34)
        Public NoLodLandBlend As Boolean ' SLSF2 14 (bit 46)
        Public Slsf2Bit28 As Boolean     ' SLSF2 28 (bit 60): the first snow test (0x14151AA9E..AABB)
        Public TreeAnim As Boolean       ' SLSF2 29 (bit 61)
        Public HdLodObjects As Boolean   ' SLSF2 31 (bit 63)
        ' The rest of the lighting technique-type selector (LitTechniqueType), of the cb2[6] write (LitViewVectorWritten) and the
        ' effect's BLOOD bit (SseEffectTechnique.Technique, its one owner).
        Public EnvMap As Boolean         ' SLSF1 7
        Public FaceGenDetail As Boolean  ' SLSF1 10
        Public Parallax As Boolean       ' SLSF1 11
        Public Eye As Boolean            ' SLSF1 17 (Eye_Environment_Mapping)
        Public FaceGenRgbTint As Boolean ' SLSF1 21
        Public GlowMap As Boolean        ' SLSF2 6 (bit 38)
        Public WeaponBlood As Boolean    ' SLSF2 17 (bit 49): effect technique bit 14 BLOOD (0x14152A3A3..3B6, 0x14152A580..595)
        Public MultiLayerParallax As Boolean ' SLSF2 24 (bit 56)
        Public SoftLighting As Boolean   ' SLSF2 25 (bit 57): descriptor bit 10
        Public RimLighting As Boolean    ' SLSF2 26 (bit 58): descriptor bit 11
        Public BackLighting As Boolean   ' SLSF2 27 (bit 59): descriptor bit 12
        ''' <summary>SLSF1 1 = the LIGHTING technique's bit 1 SKINNED (descriptor 0x14151A976..A985); the effect's bit 3 is
        ''' <see cref="Skinned"/>.</summary>
        Public LitSkinned As Boolean
        ''' <summary>The vertex declaration carries NORMAL (vertexDesc bit 47 or 57).</summary>
        Public HasNormals As Boolean
        ''' <summary>BSEffect with greyscale-to-palette-alpha and its palette texture (technique bit 15).</summary>
        Public PaletteAlpha As Boolean
        ''' <summary>The vertex colour stream the VS reads (vertexDesc COLOR / kVertexColors).</summary>
        Public HasVertexColors As Boolean
        ''' <summary>Effect technique bit 3: <see cref="EffectSkinnedBit"/> of the shape.</summary>
        Public Skinned As Boolean
        ' O-OP (chunk C8): the rest of the bits the pass ID, the sub-list and the slot read (PassId / SubList / OpaqueSlot). SseInputs
        ' fills each one from the material where Save_To_Shader writes the bit from it, else from the block (census of the SK path).
        Public VertexColorsFlag As Boolean ' SLSF2 5 (bit 37): descriptor bit 0, effect technique bit 0 (the save does not write it)
        Public ModelSpaceNormals As Boolean ' SLSF1 12: descriptor bit 2 (the save writes ModelSpace from ModelSpaceNormals)
        Public TwoSided As Boolean         ' SLSF2 4 (bit 36): batch sub-list bit 1 (the save writes DoubleSided from TwoSided)
        Public PackedTangent As Boolean    ' SLSF2 8 (bit 40): descriptor bit 22 (the save does not write it)
        ''' <summary>SLSF1 8 Receive_Shadows (bit 8 of the mask 0x800C000100, 0x14151A8D7; the save does not write it): see
        ''' <see cref="ReceivesShadowMask"/>.</summary>
        Public ReceiveShadows As Boolean
        ''' <summary>SLSF2 7 Assume_Shadowmask (bit 39 of the masks 0x800C000000, 0x14151A621 / 0x14151A6A7, and 0x800C000100; the save
        ''' does not write it): see <see cref="ReceivesShadowMask"/>.</summary>
        Public AssumeShadowmask As Boolean
        Public AnisoLighting As Boolean    ' SLSF2 21 (bit 53): descriptor bit 16 (the save writes it from AnisoLighting)
        Public Slsf2Bit23 As Boolean       ' SLSF2 23 (bit 55): the descriptor tail's bit 18 (0x14151AE2E..E56; the save does not write it)
        Public EffectLighting As Boolean   ' SLSF2 30 (bit 62) of a BSEffect: technique bit 16 (the BGEM save writes it from EffectLightingEnabled)
        ''' <summary>SLSF1 30 Soft_Effect of a BSEffect: technique bit 18 (the BGEM save writes it from SoftEnabled). The lighting reading
        ''' of the same bit (no writer: the block's) is <see cref="Slsf1Bit30"/>.</summary>
        Public SoftEffect As Boolean
        ''' <summary>BSEffect with greyscale-to-palette-colour (SLSF1 4) and its palette texture: technique bit 19 (0x14152A3D7..3F6, the
        ''' texture by 0x140EB12C0 on material+0x78). The alpha twin is <see cref="PaletteAlpha"/>.</summary>
        Public PaletteColor As Boolean
        ''' <summary>BSEffect: the base texture path is not empty (technique 0x42: 0x140EB12C0 on material+0x70; C4).</summary>
        Public EffectBaseTexture As Boolean
        ''' <summary>The NiAlphaProperty blend functions the effect technique reads (flags bits 1-4 and 5-8, 0x14152A4B9..4FD).</summary>
        Public AlphaSrc As Integer
        Public AlphaDst As Integer
        ''' <summary>Ola SSE S2: the geometry kind the effect technique 0x14152A2B0 reads - a particle system (its vfunc 0x80 non-null and
        ''' its RTTI not BSStripParticleSystem, 0x14152A329..350) or a strip system (RTTI BSStripParticleSystem, 0x14152A355..36F); Mesh
        ''' (0) for every shape the preview draws (particles: notice, user decision 12-oct-2026).</summary>
        Public EffectGeometry As SseEffectGeometry
        ''' <summary>Ola SSE S2: the sub-texture byte of 0x14152A492..4B7 - the geometry's vfunc 0x80 non-null and its particle data's
        ''' sub-texture count [[geom + 0x158] + 0x68] above 0 (NiPSysData's Subtexture Offsets); False for a mesh.</summary>
        Public ParticleSubTexture As Boolean
    End Structure

    ''' <summary>The geometry kinds of BSEffectShaderProperty's technique 0x14152A2B0 (SseShapeInputs.EffectGeometry).</summary>
    Friend Enum SseEffectGeometry
        Mesh = 0
        Particles = 1
        StripParticles = 2
    End Enum

    Friend Enum SseDepthFunc
        ''' <summary>Depth mode 0: DepthEnable off, no test and no write (0x14102B178).</summary>
        Off
        LessEqual
        ''' <summary>Depth mode 4: EQUAL, no write - the opaque batch against the prepass (0x14151EF40).</summary>
        Equal
    End Enum

    ''' <summary>The colour-pass list the shape lands in, in the order the two finishes draw them (3.2): the opaque
    ''' batch (EQUAL), the billboards (list 0xD), the opaque decals (list 3), the translucent decals (list 4), the
    ''' translucent list 0x10 (sorted back to front).</summary>
    Friend Enum SseList
        None
        OpaqueBatch
        Billboard
        DecalOpaque
        DecalTranslucent
        Translucent
        ''' <summary>List 5 (group 4, [acc+0x130]+0x98): the refraction normals, drawn by 0x141520A10 after the world (Ola SSE S3 F2.5).</summary>
        RefractionNormals
        ''' <summary>List 2 ([acc+0x130]+0x80, a batch: the holder ctor's +0x26 = 0 at 0x14155E576 before its store 0x14155E586): the passes
        ''' of a multi-index shape's SECOND PROPERTY ([geo+0x1B0]), group 0xC forced at registration (0x14151E7BE..817), drawn right after
        ''' list 3 by 0x14151FD60 (0x14151FE50..E8F). Only a STAT with a directional material reaches it (SecondPropertyGate); the preview
        ''' never registers one (Ola SSE S5 F3, rule 8: the law is written whole, gate ParityGate sse-list2).</summary>
        SecondProperty
    End Enum

    ''' <summary>Why a shape has no colour pass (SsePass.Drawn = False).</summary>
    Friend Enum SseNoPass
        None
        ''' <summary>Lighting with kRefraction or kTempRefraction: only the utility pass (0x14151A6BB..77E) - the refraction-normals
        ''' pass draws it (user decision 5-oct-2026: no notice).</summary>
        RefractionOnly
        ''' <summary>Effect with kTempRefraction and kDynamicDecal: no pass (0x141529DD7..DE5).</summary>
        EffectTempRefractionDynamicDecal
        ''' <summary>Lighting technique 6 (Hair) with DEPTH_WRITE_DECALS and without DO_ALPHA_TEST: no such PS in the cache,
        ''' SetupTechnique fails and the pass is skipped (RE_SSE_PASS_GROUPS_DEPTH 13.2).</summary>
        HairDepthWriteDecalWithoutAlphaTest
        ''' <summary>Lighting whose drawn alpha (MaterialData.PreviewAlpha) is 0 or NaN: no pass (0x14151A550 / 0x14151A554 -> 0x14151B185),
        ''' no decal exception, before the refraction branch (0x14151A6BB); the same list-clearing target is also reached from
        ''' 0x14151A55C, not modelled here (C2 L1c). The notice lists the shape under its alpha reason (AlphaZeroNotice).</summary>
        LightingAlphaZero
    End Enum

    Friend Structure SsePass
        Public Group As Integer
        Public List As SseList
        ''' <summary>The shape has a colour pass (refraction lighting has only its refraction-normals pass; an effect with
        ''' kTempRefraction + kDynamicDecal has none).</summary>
        Public Drawn As Boolean
        ''' <summary>Why Drawn is False (SseNoPass.None when it is True).</summary>
        Public NoPass As SseNoPass
        Public InPrepass As Boolean
        ''' <summary>The prepass PS has the alpha test (technique bit 7: the NiAlphaProperty test).</summary>
        Public PrepassAlphaTest As Boolean
        ''' <summary>thrG = cb2[2].x of the prepass (0x141567EC3..F27).</summary>
        Public PrepassThreshold As Single
        Public DepthFunc As SseDepthFunc
        Public DepthWrite As Boolean
        ''' <summary>Main colour pass discards alpha &lt; MainAlphaThreshold (lighting DO_ALPHA_TEST / effect PS).</summary>
        Public MainAlphaTest As Boolean
        Public MainAlphaThreshold As Single
        ''' <summary>BSEffect technique bit 26 (<see cref="EffectTechniqueBit26"/>): its PS has no alpha test; its output alpha
        ''' is the computed one (AUDIT_SSE_RE: idx 2359 writes o0.w = A, correcting RE_SSE_PASS_GROUPS 10.5).</summary>
        Public EffectNoAlphaTest As Boolean
        ''' <summary>cb12[42].z of the lighting tail (lists 7 / 0x10 are drawn with flags | 4).</summary>
        Public TailZ As Single
        ''' <summary>BSLighting technique 6 (Hair) with descriptor bit 15 (DEPTH_WRITE_DECALS): the main PS discards
        ''' a &lt; 4/255, then saturate(1.05 a) &lt; threshold, and outputs saturate(1.05 a) as its alpha (13.2, 13.3).</summary>
        Public HairDepthWriteDecal As Boolean
    End Structure

    ''' <summary>The engine's default alpha-test reference [0x1420CFCB8]: the immediate 0x3F008081 (128/255) written by the opaque
    ''' finish (0x14151F13B..156, after ucomiss against [0x141B3F23C] = the same bits); 0 only after a snow / rain emitter draws
    ''' (BSParticleShader 0x141579E48; the preview draws none). It reaches only a pass that turns the test on WITHOUT setting its
    ''' own reference (Tools/re-docs/AUDIT_SSE_RE_2026-10-03.md S2).</summary>
    Friend ReadOnly GlobalAlphaTestRef As Single = BitConverter.Int32BitsToSingle(&H3F008081)

    ''' <summary>cb11[0].x of a pass (AUDIT_SSE_RE S2, correcting RE_SSE_PASS_GROUPS 10.2 / 12, whose writer census missed
    ''' 0x141578930): a pass drawn with the alpha test that has a NiAlphaProperty sets its OWN reference right before drawing,
    ''' SubgroupRefThreshold(NiAlphaProperty.ref, prop+0x30) (0x141562270, 0x1415622C7..EB; prop+0x30 = materialAlpha * fade for
    ''' lighting, fade * baseColor.a for an effect; fade 1 here) - in the prepass, the opaque batch, the sorted list and the shadow
    ''' map (the utility SHADOWMAP PS test only cb11[0].x: idx 11306 / 11307, 34 of 34). The subgroup (0x141560D10) turns the test on
    ''' for NiAlphaProperty test or SLSF2 No_Transparency_Multisampling (bit 54); the latter without a NiAlphaProperty keeps the
    ''' default 128/255. No test: 0. The shadow map's own test decision: ShadowAlphaTest.</summary>
    Friend Function SubgroupThreshold(s As SseShapeInputs) As Single
        If s.AlphaPropertyPresent AndAlso s.Test Then Return SubgroupRefThreshold(s.TestRef, s.Alpha)
        If s.NoTransparencyMultisampling Then Return GlobalAlphaTestRef
        Return 0.0F
    End Function

    ''' <summary>The reference 0x141578930 computes, in the exe's ops: cvtdq2ps(ref) * prop+0x30 (float32 mulss, 0x14157893B..93E);
    ''' cvttss2si rcx, the 64-bit truncation toward zero (0x141578944; NaN or a product outside the int64 range give the integer
    ''' indefinite 0x8000000000000000); mov ecx, ecx keeps its low 32 bits (0x141578951); cvtsi2ss rcx (0x141578953); mulss
    ''' [0x141B5BDC8] = AlphaRefLaw.Inv255 (0x141578958). So a negative product wraps to 2^32 - n (a threshold far above 1: every
    ''' texel discarded) and NaN gives 0. Neither the double product (it truncates one lower where the float32 product rounds up
    ''' to an integer, e.g. 240 * 0x3F666666) nor n / 255 (126 of 256 n differ from n * K1). With 8-bit alpha k/255 it keeps
    ''' k &gt;= n + 1 for those 126 n (n * K1 is 1 ulp above float32(n / 255)) and k &gt;= n for the other 130.</summary>
    Friend Function SubgroupRefThreshold(ref As Byte, propAlpha As Single) As Single
        Dim p As Single = CSng(ref) * propAlpha
        Dim n As Long = EngineX86.Cvttss2si64(p)   ' cvttss2si rcx (0x141578944), the one seat (gd-12 §9, H3)
        Return AlphaRefLaw.Scaled(CSng(CUInt(n And &HFFFFFFFFL)))
    End Function

    ''' <summary>thrG = cb2[2].x of the z-prepass, BSUtilityShader::SetupGeometry 0x1415673F0, in the exe's float32 ops: a
    ''' NiAlphaProperty with blend (flags +0x30 bit 0) gives the immediate 0x3F7EFEFF (254/255, 0x141567EE7..EF5); else
    ''' AlphaRefLaw.ScaledBiased(ref +0x32) (0x141567EF7..F17) and, for ref 4, one more addss of the same [0x141B5BDC8] on the
    ''' stored sum (0x141567F1C..F27). With 8-bit alpha (k/255) it keeps k &gt;= ref + 1 for every ref except 4, which keeps
    ''' k &gt;= 6 (the only exception among the 256 refs). With effect data ([property +0x68] in the geometry branch with utility bit
    ''' 20, 0x1415678D3..8E1) the exe writes effectData+0x7C * 1/255 without bias (0x141567EC3..EE0): the whole .x / .w law of that
    ''' block is SseUtilityConstants.PrepassAlphaTestRef, which reads this one. The BSEffect writer 0x1415583F6..436 (technique bit
    ''' 23) uses this same arithmetic.</summary>
    Friend ReadOnly PrepassBlendThreshold As Single = BitConverter.Int32BitsToSingle(&H3F7EFEFF)

    Friend Function PrepassThrG(blend As Boolean, ref As Byte) As Single
        If blend Then Return PrepassBlendThreshold
        Dim t = AlphaRefLaw.ScaledBiased(ref)
        If ref = 4 Then t += AlphaRefLaw.Inv255
        Return t
    End Function

    ''' <summary>BSEffect technique bit 26 (0x14152A43A..47C): NORMAL ∧ (no NiAlphaProperty ∨ its test) ∧ ZTest ∧ ZWrite. Its PS has no alpha test (RE_SAO_BOTH 12.6.1) and writes the vertex normal to o2 (12.6.3).</summary>
    Friend Function EffectTechniqueBit26(s As SseShapeInputs) As Boolean
        Return s.HasNormals AndAlso (Not s.AlphaPropertyPresent OrElse s.Test) AndAlso s.ZTest AndAlso s.ZWrite
    End Function

    ''' <summary>BSLightingShaderProperty::GetRenderPasses 0x14151A160: prop+0x30 = material +0x80 * fade (0x14151A470..4AA; fade 1)
    ''' equal to 0 or unordered (NaN) clears the pass list: 0x14151A550 ucomiss / 0x14151A554 je 0x14151B185 -> 0x1414E77F0. No decal
    ''' exception. It comes before the refraction branch (0x14151A6BB). Effects have no such branch. Scalar, ONE formula: Classify applies
    ''' it to SseShapeInputs.Alpha, the alpha the preview draws (C2 v3 L1c); MaterialData.AlphaLawSkips to the raw alpha for the notice.</summary>
    Friend Function LightingAlphaSkipsPasses(isEffect As Boolean, alpha As Single) As Boolean
        Return Not isEffect AndAlso (Single.IsNaN(alpha) OrElse alpha = 0.0F)
    End Function

    ''' <summary>The filters of BSLightingShaderProperty slot 0x2B (0x14151B1E0) that do not look at the mode - the same code for
    ''' the z-prepass (0xC) and the shadow maps (0xD..0xF), all through 0x14151B2F5 (Tools/re-docs/
    ''' RE_SSE_LIGHTING_PREPASS_FOGTAIL_2026-10-03.md 1.2): a decal (bits 26 | 27) WITH bit 18 builds a pass only with
    ''' kZBufferWrite and a NiAlphaProperty that blends (0x14151B38D..3C0; a decal without bit 18 is not filtered here,
    ''' 0x14151B395 je 0x14151B3C3); currentFade x materialAlpha below 1.0 or NaN builds none (0x14151B3C3..3E3; the fade is
    ''' 1 and the stipple branch is mode 0xC only); kRefraction / kTempRefraction none (flags AND 0x8004, 0x14151B3E9); a
    ''' NiAlphaProperty that blends none, except the decal that writes depth (0x14151B3F6..405). Read by the prepass
    ''' (Classify), which adds its accumulator's registration filter (decalPasaFiltro, 0x14151EC1A..EC7D), and by the shadow
    ''' map (ShadowMapCasts).</summary>
    Friend Function LightingSlot2BPasses(s As SseShapeInputs) As Boolean
        Dim decal = s.Decal OrElse s.DynamicDecal
        Dim blend = s.AlphaPropertyPresent AndAlso s.Blend
        Dim depthWriteDecal = decal AndAlso s.HairSoftLighting AndAlso s.ZWrite AndAlso blend   ' r9b, 0x14151B3C0
        If decal AndAlso s.HairSoftLighting AndAlso Not depthWriteDecal Then Return False      ' 0x14151B38D..3BA
        If Not (s.Alpha >= 1.0F) Then Return False
        If s.Refraction OrElse s.TempRefraction Then Return False
        Return Not blend OrElse depthWriteDecal
    End Function

    ''' <summary>Does Skyrim SE draw this shape into the SHADOW MAP the mask reads? An effect: never - BSEffectShaderProperty slot 0x2B
    ''' (0x14152A0A0) returns null outside mode 0xC (0x14152A0C2; RE_FO4_PASS_GROUPS_DEPTH_2026-10-03.md 9.5). A lighting shape:
    ''' LightingSlot2BPasses and the shadow accumulators' registration of a decal (<see cref="ShadowMapCastsCut"/>).
    ''' <para>Cast_Shadows (SLSF1 bit 9, the caster filter reads the material's CastShadows): without it, in Skyrim SE, mode 0xE with [0x1420D6D00] = 2 and [acc+0x12E] builds the pass of group 8
    ''' (0x14151B42F..52C), registered in list 0xF (0x14151ED04..D0F, 0x141561610); the finish 0x1415206A0 draws that list only with flag 0x100 (0x1415207AE..803), the directional
    ''' light's first loop (r9 = 0x100, split +0x54 = 3, 0x14157EBC9..C2C), and +0x54 is the depth-stencil index the split draws into (0x14155D397, 0x141015670): index 3, not the
    ''' map. The second loop sets +0x54 = 2 (0x14157EC56) before the casters, and the mask binds t4 from that +0x54 of split 0 (0x1415680BA..C1 reads it after both loops): index 2.
    ''' So a shape without Cast_Shadows does not reach the map the mask reads.</para> Gate: `sse-pass-law`.</summary>
    Friend Function ShadowMapCasts(s As SseShapeInputs) As Boolean
        Return ShadowMapCastsCut(s) Is Nothing
    End Function

    ''' <summary>THE SAME LAW WITH ITS REASON (the one owner: ShadowMapCasts reads it): Nothing when the shape casts, else why slot
    ''' 0x2B leaves it out - the diagnostics (ShadowGate --casters) report it.</summary>
    Friend Function ShadowMapCastsCut(s As SseShapeInputs) As String
        If s.IsEffect Then Return "an effect (slot 0x2B null outside mode 0xC, 0x14152A0C2)"
        ' A decal (bits 26 | 27): the registration 0x14151EC10 lets one through only with [acc+0x12C] set, or [acc+0x12D] set with ZBuffer_Write (bit 32), bit 18 and a
        ' NiAlphaProperty that blends (0x14151EC24..C7D); the shadow accumulators have +0x12C = 0, +0x12D = 1 (0x14158161C / 2F, 0x14155D1FC / 20A, 0x141587DAC / DBE, 0x141588396 / 3A9).
        If (s.Decal OrElse s.DynamicDecal) AndAlso Not (s.ZWrite AndAlso s.HairSoftLighting AndAlso s.AlphaPropertyPresent AndAlso s.Blend) Then
            Return "a decal the shadow accumulators do not register (0x14151EC24..C7D: ZBuffer_Write, bit 18 and blend)"
        End If
        If Not LightingSlot2BPasses(s) Then Return "the lighting slot 0x2B builds no pass (LightingSlot2BPasses: blend, alpha, refraction)"
        Return Nothing
    End Function

    ''' <summary>b51 = byte [0x143436311] (RE_SSE_PASS_GROUPS_DEPTH 15): 1 only in an interior cell or a kNoSky / kFixedDimensions worldspace
    ''' (0x140657C90). The preview's weathers are exterior ones (the decision of Render.vb's decal bias): 0. The one seat of b51.</summary>
    Friend Const PreviewB51 As Boolean = False

    ''' <summary>ToggleDepthBias [0x1420D683A], .data 1 (the console's ToggleDepthBias only writes it): list 3 takes the bias index 6 + b51
    ''' (0x14151FDA8; 0 without it).</summary>
    Friend Const ToggleDepthBias As Boolean = True

    ''' <summary>The flags the finishes call 0x14151FF00 (list 4) with: the world's opaque finish 0x41 | cl &lt;&lt; 4 (0x14153A019..A02F: bit 4
    ''' at most, bit 5 never); the z-prepass 0x141538FA0 0x21; a shadow map's render 0x14155D270 r9 | 0x400 with r9 0 or 0x100 (0x14155D3C7..3D7:
    ''' 0x400 / 0x500, bit 5 never, s3_re.md 3.2).</summary>
    Friend Const WorldOpaqueFinishFlags As UInteger = &H41UI
    Friend Const PrepassFinishFlags As UInteger = &H21UI
    Friend Const ShadowFinishFlags As UInteger = &H400UI
    Friend Const ShadowFinishFlagsFirstLoop As UInteger = &H500UI

    ''' <summary>The state 0x14151FF00 draws list 4 with (0x14151FF25..FB6): DepthMode = the depth-stencil mode (table 0x143330230: 1 =
    ''' DepthEnable 1, WriteMask 0, LESS_EQUAL; 3 = with write), BiasIndex = the rasterizer bias index, Nothing = the one the caller left.</summary>
    Friend Structure SseList4State
        Public DepthMode As Integer
        Public BiasIndex As Integer?
    End Structure

    ''' <summary>THE ONE LAW OF LIST 4 (X11, Ola SSE S3 F2.6): flags AND 0x20 -&gt; depth 3, the bias untouched (0x14151FF25..F29); else depth 1
    ''' ([0x1420CFC88] = 1, 0x14151FF2B..F50) and bias 0xA + b51 (0x14151FF57..F7E). The z-prepass (0x21) keeps its decals' depth; the
    ''' world's colour frame and the shadow maps (bit 5 never) draw them without writing depth - a shadow map gets no mark from them.
    ''' After the list, depth 3 and bias 0 (0x14152001D..0B0).</summary>
    Friend Function List4DepthState(finishFlags As UInteger, b51 As Boolean) As SseList4State
        Dim bit5 = (finishFlags And &H20UI) <> 0UI
#If DEBUG Then
        ' ParityGate sse-list4-state's directed mutant: flags AND 0x20 ignored.
        If Fo4GBufferConstants.GateMutantOn("sse-list4-bit5-ignored") Then bit5 = False
#End If
        If bit5 Then Return New SseList4State With {.DepthMode = 3, .BiasIndex = Nothing}
        Dim idx = &HA + If(b51, 1, 0)
#If DEBUG Then
        ' ParityGate sse-list4-state's directed mutant: list 4 with list 3's bias index.
        If Fo4GBufferConstants.GateMutantOn("sse-list4-bias6") Then idx = 6 + If(b51, 1, 0)
        ' ShadowGate --sse-shadow-decals' directed mutant: list 4 writing depth (depth 3) in a shadow map's finish only (flags 0x400 /
        ' 0x500, ShadowFinishFlags / ShadowFinishFlagsFirstLoop) - X11 taken back alone; the world's colour finish (0x41) keeps depth 1,
        ' as before S3 (S2's colour list 4 did not write depth either), so the mutant does not move the colour frame.
        If Fo4GBufferConstants.GateMutantOn("sse-shadow-decal-writes") AndAlso (finishFlags And ShadowFinishFlags) <> 0UI Then Return New SseList4State With {.DepthMode = 3, .BiasIndex = idx}
#End If
        Return New SseList4State With {.DepthMode = 1, .BiasIndex = idx}
    End Function

    ''' <summary>The bias index of a colour decal list (RE_SSE_PASS_GROUPS_DEPTH 15): list 3 ToggleDepthBias ? 6 + b51 : 0 (0x14151FDA8); list 2
    ''' (the second property, drawn after list 3) ToggleDepthBias ? 8 + b51 : 0 (0x14151FE18..E4A); list 4 the world finish's List4DepthState;
    ''' any other list 0.</summary>
    Friend Function ColourBiasIndex(list As SseList, b51 As Boolean) As Integer
        Select Case list
            Case SseList.DecalOpaque
#If DEBUG Then
                ' ParityGate sse-list4-state [bias] directed mutant (Ola SSE S3, probador H3 / P12): list 3 without + b51.
                If Fo4GBufferConstants.GateMutantOn("sse-list3-no-b51") Then Return If(ToggleDepthBias, 6, 0)
#End If
                Return If(ToggleDepthBias, 6 + If(b51, 1, 0), 0)
            Case SseList.SecondProperty
                ' List 2, drawn after list 3 in the same finish 0x14151FD60: ToggleDepthBias ? 8 + b51 : 0 (0x14151FE18..E4A).
#If DEBUG Then
                ' ParityGate sse-list2 [list2-draw] directed mutant: list 2 drawn with list 3's bias index.
                If Fo4GBufferConstants.GateMutantOn("list2-bias-of-list3") Then Return If(ToggleDepthBias, 6 + If(b51, 1, 0), 0)
#End If
                Return If(ToggleDepthBias, 8 + If(b51, 1, 0), 0)
            Case SseList.DecalTranslucent : Return If(List4DepthState(WorldOpaqueFinishFlags, b51).BiasIndex, 0)
            Case Else : Return 0
        End Select
    End Function

    ''' <summary>One row of Skyrim SE's rasterizer bias table: DepthBias (int), SlopeScaledDepthBias, DepthBiasClamp of the descriptors
    ''' 0x14102B6C0 builds into 0x1433309B0 (index = ((fill x 3 + cull) x 12 + bias) x 2 + scissor), and the viewport offset
    ''' [0x143330200 + 4 bias] that 0x14102B680 writes and the flush 0x141010DE0 subtracts from MaxDepth (0x1410110B2..10D0).</summary>
    Friend Structure SseRasterBias
        Public DepthBias As Integer
        Public Slope As Single
        Public Clamp As Single
        Public ViewportOffset As Single
    End Structure

    ''' <summary>THE RASTERIZER BIAS TABLE (12 indices; impl\emu_bias_bits.txt: the two builders run under Unicorn, the copy of
    ''' s1\f3\verif\emu_states.py, bits exact). Clamp -100 (0xC2C80000) in every row.</summary>
    Friend Function RasterBias(index As Integer) As SseRasterBias
        Dim clamp = BitConverter.Int32BitsToSingle(&HC2C80000)
        Dim row = Function(db As Integer, slope As Integer, offset As Integer) New SseRasterBias With {
                      .DepthBias = db, .Slope = BitConverter.Int32BitsToSingle(slope), .Clamp = clamp, .ViewportOffset = BitConverter.Int32BitsToSingle(offset)}
        Select Case index
            Case 0 : Return row(0, 0, 0)
            Case 1 : Return row(-3, &HBECCCCCD, &H377BA882)
            Case 2 : Return row(-9, &HBF99999A, 0)
            Case 3 : Return row(-3, &HBECCCCCD, 0)
            Case 4 : Return row(3, &H3ECCCCCD, 0)
            Case 5 : Return row(6, &H3F4CCCCD, 0)
            Case 6 : Return row(-1, &HBF266666, &H37DA1A93)
            Case 7 : Return row(0, 0, &H377BA882)
            Case 8 : Return row(-1, &HBF266666, &H37EAE18B)
            Case 9 : Return row(0, 0, &H378E9B39)
            Case 10 : Return row(-1, &HBF266666, &H37FBA882)
            Case 11 : Return row(0, 0, &H379F6230)
            Case Else : Throw New ArgumentOutOfRangeException(NameOf(index), index, "Skyrim SE's rasterizer bias indices are 0..11")
        End Select
    End Function

    ''' <summary>The MaxDepth of a draw's viewport (the flush 0x141010DE0, F0.7): the viewport's base (1.0) for index 0, else base minus the
    ''' index's offset (subss 0x1410110BD), in float32.</summary>
    Friend Function ViewportMaxDepth(index As Integer) As Single
        If index = 0 Then Return 1.0F
        Dim off = RasterBias(index).ViewportOffset
#If DEBUG Then
        ' ParityGate sse-raster-bias / ShadowGate --sse-decal-viewport directed mutants: the offset off, and added instead of subtracted.
        If Fo4GBufferConstants.GateMutantOn("sse-viewport-offset-off") Then Return 1.0F
        If Fo4GBufferConstants.GateMutantOn("sse-viewport-offset-sign") Then Return 1.0F + off
#End If
        Return 1.0F - off
    End Function

    ''' <summary>The list of a shadow accumulator a caster lands in (slot 0x2B 0x14151B1E0 in modes 0xD..0xF, the registration 0x14151EC10):
    ''' a decal the shadow accumulator registers (ShadowMapCastsCut lets it through: ZBuffer_Write, bit 18 and blend) gets group 3
    ''' (0x14151B72E..733) -&gt; list 4 (0x14151ECF2..ECFD), drawn by 0x14151FF00 (List4DepthState); bit 61 group 0xB -&gt; list 9 (0x14151B71A..72A);
    ''' the rest the batch by technique (0x14151ED16..ED1D). The shadow finish 0x1415206A0 draws the batches, list 1, list 9 and list 4
    ''' last (0x1415206DE..7A7).</summary>
    Friend Enum SseShadowList
        Batch
        List9
        List4
    End Enum

    Friend Function ShadowMapList(s As SseShapeInputs) As SseShadowList
#If DEBUG Then
        ' ShadowGate attribution switch (S3 F6): X11 taken back whole - a registered decal drawn in the batch with the batch's state, as every
        ' caster was before S3 - to measure what X11 changes in a frame (sse-shadow-decal-writes takes back only list 4's depth write).
        If (s.Decal OrElse s.DynamicDecal) AndAlso Fo4GBufferConstants.GateMutantOn("sse-shadow-list4-batch") Then Return SseShadowList.Batch
        ' ParityGate sse-list4-state [depth] directed mutant (Ola SSE S3, probador H3 / P4): bit 61 decided before the decal. The engine tests
        ' bit 61 first (group 0xB, 0x14151B71A..72A) and the decal then overwrites it (group 3, 0x14151B72E..733): the decal wins.
        If s.TreeAnim AndAlso Fo4GBufferConstants.GateMutantOn("sse-shadowlist-tree-first") Then Return SseShadowList.List9
#End If
        ' The decal's group 3 overwrites bit 61's 0xB (0x14151B72A then 0x14151B733): a decal goes to list 4 whatever bit 61 holds.
        If s.Decal OrElse s.DynamicDecal Then Return SseShadowList.List4
        If s.TreeAnim Then Return SseShadowList.List9
        Return SseShadowList.Batch
    End Function

    ''' <summary>The lists of the opaque finish 0x14151EF40 in the order it draws them (RE_SSE_PASS_GROUPS_DEPTH 3.2): the batch
    ''' RenderBatches[1, 0x5C00002F], list 9 (group 0xB), list 8 (group 0xF), list 1 (group 7), list 0 (group 6).</summary>
    Friend Enum SseOpaqueSlot
        Batch = 0
        List9 = 1
        List8 = 2
        List1 = 3
        List0 = 4
    End Enum

    ''' <summary>Item 2b (Addendum r19b-4): how Skyrim SE's accumulator walks the list a pass lands in (EngineListWalk; the FO4 owner is
    ''' Fo4RenderPassLaw.ListWalk). Holder ctor SSE 0x14155E1C0: linked lists (bit 0) are 0, 0xD, 0xE, 0xF, 0x10 (0x14155E4CE, 0x14155E9A2,
    ''' 0x14155EA05..ACB), lists 1..0xC are batches (+0x26 = 0, 0x14155E51A..E99B).
    ''' <list type="bullet">
    ''' <item>Opaque batch and lists 9 / 8 / 1 (OpaqueSlot): batches - PassBatches. List 0 (group 6, LOD landscape): linked, append
    ''' (r9b = 0, 0x14151E6AD; 0x14155DDDC..E05) - Registration.</item>
    ''' <item>List 0xD (billboards): linked; group 0x12 prepends (r9b = 1, 0x14151E792 -&gt; 0x14151E77B; 0x14155DDBD..DD7) -
    ''' RegistrationReverse. Group 0x11 appends (0x14151E778) and is drawn after them; it is BSSkyShader's (0x1415536C8, Addendum
    ''' r19b-5), which the preview never produces: the preview's list 0xD holds group 0x12 only.</item>
    ''' <item>List 5 (the refraction normals, Ola SSE S3): a batch - PassBatches (0x141520BE5..BFD).</item>
    ''' <item>Lists 3 / 4 (decals): batches - PassBatches (0x141521190 with the list index, 0x14151FDDF..FE13 / 0x14151FFE8..20012).
    ''' Group 2 reaches list 3 only with byte [acc+0x12C] (0x14151E632): the world accumulator's ctor 0x14151DEA0 sets it to 1
    ''' (0x14151E0DD), only the console command ToggleDecals 0x140377E70 changes it (Addendum r19b-5) - Classify routes group 2 there.</item>
    ''' <item>The alpha list: AlphaSorted (0x141555540).</item>
    ''' </list></summary>
    Friend Function ListWalk(list As SseList, slot As SseOpaqueSlot) As EngineListWalk
        Select Case list
            Case SseList.OpaqueBatch : Return If(slot = SseOpaqueSlot.List0, EngineListWalk.Registration, EngineListWalk.PassBatches)
            Case SseList.Billboard
#If DEBUG Then
                ' Item 2b oracles' directed mutant (Fo4GBufferConstants.GateMutantOn): list 0xD walked as an appending list.
                If Fo4GBufferConstants.GateMutantOn("sse-0xd-ascending") Then Return EngineListWalk.Registration
#End If
                Return EngineListWalk.RegistrationReverse
            Case SseList.DecalOpaque, SseList.DecalTranslucent : Return EngineListWalk.PassBatches
            Case SseList.RefractionNormals
                ' List 5 is a batch (lists 1..0xC, holder ctor 0x14155E1C0): 0x141520A10 draws it with 0x141521190(acc, 1, 0x5C006074, 0,
                ' list 5) (0x141520BE5..BFD), the same subgroup law 0x14155FF40 as the opaque batch.
#If DEBUG Then
                ' ShadowGate --sse-refraction-order's directed mutant: list 5 in registration order.
                If Fo4GBufferConstants.GateMutantOn("sse-refr-mesh-order") Then Return EngineListWalk.Registration
#End If
                Return EngineListWalk.PassBatches
            Case SseList.Translucent : Return EngineListWalk.AlphaSorted
            Case SseList.SecondProperty
                ' List 2 is a batch (+0x26 = 0, 0x14155E576): 0x14151FD60 tests its bit 0 (0x14151FE63..E68) and draws it with
                ' 0x141521190(acc, 1, 0x5C006074, flags, 2) (0x14151FE76..E8F), the batch walk of list 3.
                Return EngineListWalk.PassBatches
            Case Else : Return EngineListWalk.None
        End Select
    End Function

    ''' <summary>The preview frame of the opaque order (D-L2): no point light and no shadow-casting light of the engine reach a shape
    ''' (AUDIT section 3: no point lights, the preview's own shadows), fade 1 (this module's header). So the descriptor's bits 3-8,
    ''' 13, 14 and 23 are 0, and [rsp+0x50] = [rsp+0x58] = 0 clear r9b (0x14151A8C3..8D3).</summary>
    Private Const PreviewHasEngineShadowLight As Boolean = False

    ''' <summary>[0x1420D6D70] (effect lighting), image value (read by SseEffectTechnique.Technique, 0x14152A38A).</summary>
    Friend Const EffectLightingOn As Boolean = True

    ''' <summary>O-OP: the list of the opaque finish a shape of the opaque batch list lands in. Lighting (0x14151ACB6..ACFF): bits
    ''' 33|34|63 -&gt; group 6 (bit 33) or 7; bit 61 -&gt; 0xB; no engine shadow (the preview frame) -&gt; 0xF; else 0. Effect: group 0 (batch).</summary>
    Friend Function OpaqueSlot(s As SseShapeInputs) As SseOpaqueSlot
        If s.IsEffect Then Return SseOpaqueSlot.Batch
        If s.LodLandscape OrElse s.LodObjects OrElse s.HdLodObjects Then Return If(s.LodLandscape, SseOpaqueSlot.List0, SseOpaqueSlot.List1)
        If s.TreeAnim Then Return SseOpaqueSlot.List9
        If Not PreviewHasEngineShadowLight Then Return SseOpaqueSlot.List8
        Return SseOpaqueSlot.Batch
    End Function

    ''' <summary>O-OP: the batch sub-list (0x141560D4F..D86): bit 54 -&gt; 4, else the NiAlphaProperty test bit | (bit 36 kTwoSided ? 2 : 0).</summary>
    Friend Function SubList(s As SseShapeInputs) As Integer
        If s.NoTransparencyMultisampling Then Return 4
        Return If(s.Test, 1, 0) Or If(s.TwoSided, 2, 0)
    End Function

    ''' <summary>O-OP: the pass ID the batch orders by. Lighting: the descriptor (0x14151A932..AE58) + 0x4800002D (0x14151AE58); effect:
    ''' the technique (0x14152A2B0) + 0x4000002C (0x141529E13).</summary>
    Friend Function PassId(s As SseShapeInputs) As UInteger
        If s.IsEffect Then Return SseEffectTechnique.Technique(s) + &H4000002CUI
        Return LitDescriptor(s) + &H4800002DUI
    End Function

    ''' <summary>The lighting descriptor in the preview frame (D-L2), transcribed from 0x14151A932..AE58 (dump of 7-oct-2026). Two
    ''' masks of the exe: the snow tests use 0x8000400600000000 (0x14151AA2C, 0x14151AADC; bits 63|46|34|33) and the tail
    ''' 0x8000000600000000 (0x14151AE2E; bits 63|34|33, NOT 46).</summary>
    Friend Function LitDescriptor(s As SseShapeInputs, Optional shadow As SseLitShadowState = SseLitShadowState.None) As UInteger
        Dim decal = s.Decal OrElse s.DynamicDecal                                   ' bits 26|27 (f &amp; 0xC000000)
        Dim translucent = LitTranslucent(s)                                         ' T, 0x14151A598..5B0 (fade 1)
        Dim tailLod = s.LodLandscape OrElse s.LodObjects OrElse s.HdLodObjects      ' 0x8000000600000000
        Dim snowLod = tailLod OrElse s.NoLodLandBlend                               ' 0x8000400600000000
        Dim d As UInteger = 0UI                                                     ' bits 3-8: lights, 0 in the preview frame
        If s.VertexColorsFlag Then d = d Or 1UI                                     ' bit 37, 0x14151A956..973
        If s.LitSkinned Then d = d Or 2UI                                           ' bit 1, 0x14151A976..988
        If s.ModelSpaceNormals Then d = d Or 4UI                                    ' bit 12, 0x14151A98B..99F
        If s.Specular OrElse s.MultiIndexSnow Then d = d Or &H200UI                 ' mask 0x20000000001, 0x14151A9A2..9BB
        If s.SoftLighting Then d = d Or &H400UI                                     ' bit 57, 0x14151A9BE..9D6
        If s.RimLighting Then d = d Or &H800UI                                      ' bit 58, 0x14151A9DA..9F1
        If s.BackLighting Then d = d Or &H1000UI                                    ' bit 59, 0x14151A9F5..A0E
        ' bits 14 (r9b: bts r8d, 0xe / cmove, 0x14151AA11..A1C) and 13 ([rsp+0x50]: bts r8d, 0xd, 0x14151AA20..A27): the frame's
        ' shadow state (SseLitShadowState; None = the preview frame before S1). The tail below clears bit 14 again for the LOD mask.
        If shadow <> SseLitShadowState.None Then d = d Or &H4000UI
        If shadow = SseLitShadowState.DirAndDefShadow Then d = d Or &H2000UI
        If s.ProjectedUV Then                                                       ' bit 23, 0x14151AA3E..A5F
            d = d Or &H8000UI
            If s.Slsf1Bit30 AndAlso Not snowLod AndAlso ImprovedSnowExeDefault Then d = d Or &H80000UI
        End If
        If s.AnisoLighting Then d = d Or &H10000UI                                  ' bit 53, 0x14151AA64..A7B
        If (decal AndAlso Not s.MultiIndexSnow) OrElse (translucent AndAlso s.Test) Then d = d Or &H100000UI   ' 0x14151AA7F..A9A (AT: early-Z on)
        If SnowTechnique(s, ImprovedSnowExeDefault) Then d = d Or &H200200UI        ' snow A or B, 0x14151AA9E..AF0 (group C's one rule)
        If s.PackedTangent Then d = d Or &H400000UI                                 ' bit 40, 0x14151AAF6..B0F
        ' bit 23: stipple, 0 at fade 1 (0x14151AB12..B1D)
        If decal AndAlso s.ZWrite AndAlso s.HairSoftLighting Then d = d Or &H8000UI ' bits 26|27, 32, 18: 0x14151AB20..B42
        d = (CUInt(LitTechniqueType(s)) << 24) Or d                                 ' selector 0x14151AB5E..ADB5 (group C), 0x14151ADB8..ADBD
        ' 0x14151ADC0..AE2A: needs [rsp+0x50] != 0: not in the preview frame.
        If tailLod Then                                                             ' 0x14151AE2E..AE56
            d = d And Not &H4000UI
            If s.Slsf2Bit23 Then d = d Or &H40000UI
        End If
        Return d
    End Function

    ''' <summary>T of GetRenderPasses 0x14151A160 ([rsp+0x54], 0x14151A598..5B0): the drawn alpha below 1 (alpha x fade, prop+0x30,
    ''' 0x14151A478..4AA; fade 1 in the preview frame) or the NiAlphaProperty's blend (flags bit 0, [rdi+0x30]). Read by the descriptor
    ''' (LitDescriptor) and by the shadow-mask rule (ReceivesShadowMask).</summary>
    Friend Function LitTranslucent(s As SseShapeInputs) As Boolean
        Return Not (s.Alpha >= 1.0F) OrElse s.Blend
    End Function

    ''' <summary>The shape side of the engine-shadow bits 13 / 14 of a lighting pass (GetRenderPasses 0x14151A160): does the shape read
    ''' the directional light's shadow mask when the frame's light has one. Two tests on the property flags r14 = [r15+0x38] (SLSF1 in
    ''' the low dword, SLSF2 in the high one):
    ''' <list type="number">
    ''' <item>r9b, 0x14151A669..6B2: [acc+0x178] (the frame's) AND ((alpha x fade &gt;= 1 AND no blend AND NOT flags &amp; 0x200000000
    ''' LOD_Landscape) OR flags &amp; 0x800C000000 - SLSF1 26 Decal, 27 Dynamic_Decal, SLSF2 7 Assume_Shadowmask). The other branch
    ''' (dl = [rsp+0x51] set: r9b = [acc+0x178] for a shape without blend, 0x14151A67E..68B) needs alpha x fade &lt; 1 at 0x14151A60A..60E
    ''' with the fade (xmm9) below 1: the preview frame's fade is 1, so dl = 0.</item>
    ''' <item>0x14151A8D7..8F7: flags AND 0x800C000100 (SLSF1 8 Receive_Shadows, 26, 27, SLSF2 7) = 0 and [r15+0xB8] = 0 clear r9b and
    ''' [rsp+0x50]; [r15+0xB8] is the shape's shadow-casting point lights, none in the preview (D-9).</item>
    ''' </list>
    ''' Directed mutants (ParityGate sse-technique-law [lit-mask]): sse-mask-no-translucent-rule (without test 1),
    ''' sse-mask-high-word-bits (the 0x0C taken in the high dword, S1 before 6-nov: SLSF1 8, SLSF2 2, 7; its SLSF2 3 has no field here).</summary>
    Friend Function ReceivesShadowMask(s As SseShapeInputs) As Boolean
        Dim decalOrAssume = s.Decal OrElse s.DynamicDecal OrElse s.AssumeShadowmask          ' flags AND 0x800C000000
        Dim keep = s.ReceiveShadows OrElse decalOrAssume                                    ' flags AND 0x800C000100
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("sse-mask-high-word-bits") Then keep = s.ReceiveShadows OrElse s.LodObjects OrElse s.AssumeShadowmask
        If Fo4GBufferConstants.GateMutantOn("sse-mask-no-translucent-rule") Then Return keep
#End If
        Dim opaqueNotLodLand = Not LitTranslucent(s) AndAlso Not s.LodLandscape             ' 0x14151A691..6A5
        Return (opaqueNotLodLand OrElse decalOrAssume) AndAlso keep
    End Function

    ''' <summary>The engine-shadow state the lighting descriptor sees for one pass (Ola SSE S1 F2.1; s1_re.md 4.3, 5): bit 14 DEFSHADOW =
    ''' r9b and bit 13 SHADOW_DIR = [rsp+0x50] of GetRenderPasses 0x14151A160 (0x14151AA11..A27). Three states only: r9b = 0 clears
    ''' [rsp+0x50] (0x14151A8B2..8BC), so bit 13 never comes without bit 14 (sse_law.lit_report enumerates the same three). Which state a
    ''' pass gets is the frame's (F3.4: pass k with the bits of light k, [acc+0x178]) AND the shape's (ReceivesShadowMask).</summary>
    Friend Function LitShadowState(s As SseShapeInputs, lightInMask As Boolean) As SseLitShadowState
        If Not lightInMask OrElse Not ReceivesShadowMask(s) Then Return SseLitShadowState.None
        Return SseLitShadowState.DirAndDefShadow
    End Function

    Friend Enum SseLitShadowState
        ''' <summary>Bits 13 and 14 clear: no engine shadow reaches the pass.</summary>
        None = 0
        ''' <summary>Bit 14 only (r9b set, [rsp+0x50] clear).</summary>
        DefShadow = 1
        ''' <summary>Bits 13 and 14: the directional light's shadow (the mask's t14.x, s1_re.md 4.3).</summary>
        DirAndDefShadow = 2
    End Enum

    ''' <summary>The bytes SetupTechnique 0x141547D20 tests before it picks the records (.data defaults of SkyrimSE.exe 1.7.104; their
    ''' runtime writers are not in the preview frame): [0x1420D681F] = 1 keeps technique type 0x12 (0x141547D43), [0x1420D8D60] = 0 turns
    ''' type 7 into type 0 (0x141547D68).</summary>
    Friend Const LodLandscapeKeepExeDefault As Boolean = True
    Friend Const ParallaxOcclusionExeDefault As Boolean = False

    ''' <summary>The lighting descriptor SetupTechnique 0x141547D20 draws with (0x141547D2C..D71): the pass ID minus 0x4800002D (the
    ''' descriptor LitDescriptor builds), with type 0x12 rewritten to (d And &amp;HC9FFFFFF) Or &amp;H9000000 when [0x1420D681F] = 0
    ''' (0x141547D4C..D52) and type 7 to type 0 when [0x1420D8D60] = 0 (and ebp, 0xC0FFFFFF at 0x141547D71). Gate: ParityGate
    ''' sse-technique-law against Tools\ShaderTranscription\sse-common\sse_law.py over the SSE corpus.</summary>
    Friend Function LitSetupTechnique(descriptor As UInteger) As UInteger
        Dim ty = descriptor And &H3F000000UI
        If ty = &H12000000UI AndAlso Not LodLandscapeKeepExeDefault Then Return (descriptor And &HC9FFFFFFUI) Or &H9000000UI
        If ty = &H7000000UI AndAlso Not ParallaxOcclusionExeDefault Then Return descriptor And &HC0FFFFFFUI
        Return descriptor
    End Function

    ''' <summary>The lighting VS key 0x1415896A0: (t And &amp;H48007), bit 9 when t And &amp;H20A00, and the type bits.</summary>
    Friend Function LitVsKey(t As UInteger) As UInteger
        Dim k = t And &H48007UI
        If (t And &H20A00UI) <> 0UI Then k = k Or &H200UI
        Return k Or (t And &H3F000000UI)
    End Function

    ''' <summary>The lighting PS key 0x1415896D0: t And (&amp;HFFFFFE05 Or ((t >> 1) And 2)), Or 1 - the light-count bits 3-8
    ''' dropped, bit 1 kept only with bit 2.</summary>
    Friend Function LitPsKey(t As UInteger) As UInteger
        Return (t And (&HFFFFFE05UI Or ((t >> 1) And 2UI))) Or 1UI
    End Function

    ''' <summary>rev-L4-8 of the S5 closing: THE group -&gt; list map of Classify (3.1), one seat the gate sse-list2 [list2-app] reads whole
    ''' (no group of the preview's pass law lands in list 2, SecondProperty: the map has no 0xC).</summary>
    Friend Function ListOfGroup(group As Integer) As SseList
#If DEBUG Then
        ' ParityGate sse-list2 [list2-app]'s directed mutant: group 0xC mapped to list 2
        If Fo4GBufferConstants.GateMutantOn("list2-classify-group-c") AndAlso group = &HC Then Return SseList.SecondProperty
#End If
        Select Case group
            Case 0, 6 : Return SseList.OpaqueBatch
            Case 1 : Return SseList.Translucent
            Case 2 : Return SseList.DecalOpaque   ' only with byte [acc+0x12C] (0x14151E632): 1 in the world accumulator (Addendum r19b-5)
            Case 3 : Return SseList.DecalTranslucent
            Case &H12 : Return SseList.Billboard
            Case Else : Return SseList.None
        End Select
    End Function

    Friend Function Classify(s As SseShapeInputs) As SsePass
        Dim r As New SsePass With {.Drawn = True}
        Dim decal = s.Decal OrElse s.DynamicDecal
        Dim blend = s.AlphaPropertyPresent AndAlso s.Blend
        Dim test = s.AlphaPropertyPresent AndAlso s.Test
        ' NaN alpha counts as below 1 (comiss ... jb, 0x141529EAE).
        Dim alphaBelowOne = Not (s.Alpha >= 1.0F)

        ' ---- group (1, 2) ----
        Dim translucentLighting = alphaBelowOne OrElse blend   ' T, 0x14151A598..5B0
        If s.IsEffect Then
            If s.TempRefraction AndAlso s.DynamicDecal Then r.Drawn = False : r.NoPass = SseNoPass.EffectTempRefractionDynamicDecal   ' 0x141529DD7..DE5
            If decal Then
                r.Group = If(blend, 3, 2)                                            ' 0x141529E5A..EA0
            ElseIf s.Billboard Then
                r.Group = &H12                                                       ' 0x141529E83..E92
            ElseIf alphaBelowOne OrElse blend OrElse s.Falloff Then
                r.Group = 1                                                          ' 0x141529EAE..EF2
            Else
                r.Group = 0
            End If
        Else
            If LightingAlphaSkipsPasses(False, s.Alpha) Then
                ' 0x14151A550 ucomiss / 0x14151A554 je 0x14151B185 -> 0x1414E77F0: no pass, before refraction (C2 v3 L1c). s.Alpha is the
                ' alpha the preview draws (MaterialData.PreviewAlpha).
                r.Drawn = False : r.NoPass = SseNoPass.LightingAlphaZero
            ElseIf s.Refraction OrElse s.TempRefraction Then
                r.Group = 4 : r.Drawn = False : r.NoPass = SseNoPass.RefractionOnly ' only the utility pass, 0x14151A6BB..77E
            ElseIf decal Then
                r.Group = If(translucentLighting, 3, 2)                              ' 0x14151A913..92A
            ElseIf translucentLighting Then
                r.Group = 1                                                          ' fade 1: 0x14151AC17..C1B
            ElseIf s.LodLandscape Then
                r.Group = 6
            Else
                r.Group = 0                                                          ' 0 / 0xF / 0xB / 7: the same depth rules; their list order is OpaqueSlot (C8)
            End If
        End If

        ' ---- list (3.1) ----
        r.List = ListOfGroup(r.Group)
        If Not r.Drawn Then r.List = SseList.None

        ' ---- prepass: slot 0x2B (FOGTAIL 1.2 / 1.3) and the registration filter (1.4) ----
        Dim decalPasaFiltro = Not decal OrElse (s.ZWrite AndAlso s.HairSoftLighting AndAlso blend)   ' 0x14151EC1A..C7D
        If s.IsEffect Then
            ' 0x14152A0C2..121 (slot 0x2B = the bit-26 condition). Its technique (SseUtilityTechnique.EffectSlot2BTechnique) without a record
            ' in the cache - &H2000A082 / &H2000A086, palette alpha with the test and no vertex colour - is the key law's (Ola SSE S2 F2.4: the
            ' prepass draw finds no program, DrawSseEnginePrepass, 0x1415667A2), not a rule here.
            r.InPrepass = decalPasaFiltro AndAlso EffectTechniqueBit26(s)
        Else
            ' Slot 0x2B's own filters (LightingSlot2BPasses, shared with the shadow map) and the prepass registration filter.
            r.InPrepass = LightingSlot2BPasses(s) AndAlso decalPasaFiltro
        End If
        ' The lighting slot 0x2B ORs bit 7 (alpha test) for the NiAlphaProperty test AND always 0x20080 for a decal
        ' (14151B606..14151B6D5; RE_SSE_LIGHTING_PREPASS_FOGTAIL 1.2): a hair decal that reaches the prepass (ZWrite + kHairTint +
        ' blend, e.g. the hairline) is alpha-tested there even when its NiAlphaProperty only blends.
        r.PrepassAlphaTest = r.InPrepass AndAlso (test OrElse (Not s.IsEffect AndAlso decal))
        If r.PrepassAlphaTest Then r.PrepassThreshold = PrepassThrG(blend, s.TestRef)   ' thrG, 0x141567EE2..F27

        ' ---- depth of the colour pass (3.2, 3.3, 11) ----
        If decal Then
            ' Decal lists draw with their default whatever the flags: list 3 = 3 (test + write, 0x14151FD7C..DA1); list 4 = List4DepthState of
            ' the world's opaque finish (flags 0x41 | cl &lt;&lt; 4, bit 5 never: depth 1, test without write).
            r.DepthFunc = SseDepthFunc.LessEqual
            r.DepthWrite = If(r.Group = 2, True, List4DepthState(WorldOpaqueFinishFlags, PreviewB51).DepthMode = 3)
        ElseIf Not s.ZTest Then
            r.DepthFunc = SseDepthFunc.Off                                           ' 0x141557D22 / 0x14154A769
        ElseIf Not s.ZWrite Then
            r.DepthFunc = SseDepthFunc.LessEqual                                     ' 0x141557CB0 / 0x14154A721
        ElseIf r.Group = 0 Then
            r.DepthFunc = SseDepthFunc.Equal                                         ' opaque batch, early-Z
        ElseIf r.Group = &H12 Then
            ' Billboards inherit the list's state: 3 for the first, 4 after another effect pass of the list
            ' (RestoreGeometry 0x141557FF1..8019). RenderAll resolves it in draw order (BillboardDepthAfterFirst).
            r.DepthFunc = SseDepthFunc.LessEqual
            r.DepthWrite = True
        Else
            r.DepthFunc = SseDepthFunc.LessEqual                                     ' list 0x10 / LOD land: 3
            r.DepthWrite = True
        End If

        ' ---- main-pass alpha test (12) ----
        Dim thrS = SubgroupThreshold(s)
        If s.IsEffect Then
            r.EffectNoAlphaTest = EffectTechniqueBit26(s)                             ' technique bit 26, 0x14152A43A..47C
            r.MainAlphaTest = Not r.EffectNoAlphaTest AndAlso (test OrElse s.NoTransparencyMultisampling)
            r.MainAlphaThreshold = thrS
        Else
            ' DO_ALPHA_TEST (bit 20): a decal without kMultiIndexSnow always (0x14151AA7F..A9A); otherwise early-Z off ∧ test,
            ' or T ∧ test (0x14151A5B4..5EA) - with early-Z, only the translucent ones.
            Dim doAlphaTest = If(decal AndAlso Not s.MultiIndexSnow, True, test AndAlso translucentLighting)
            ' Technique: the selector's later rules override the earlier (kHairTint -> 6, then kParallaxOcclusion -> 7, then
            ' kMultiTextureLandscape -> 8+; 0x14151AB5E..BC8, 0x14151AD1A..DB5). Descriptor bit 15 = kProjectedUV, or decal ∧
            ' kZBufferWrite ∧ kHairTint (0x14151AA3E..A45, 0x14151AB20..B42); in technique 6 it is DEPTH_WRITE_DECALS.
            Dim hairTechnique = LitTechniqueType(s) = 6   ' the full selector 0x14151AB5E..ADB5 (15.948 / 15.948 corpus shapes agree)
            Dim bit15 = s.ProjectedUV OrElse (decal AndAlso s.ZWrite AndAlso s.HairSoftLighting)
            r.HairDepthWriteDecal = hairTechnique AndAlso bit15
            ' No Hair + bit 15 PS without bit 20 is in the cache: SetupTechnique fails and the pass is skipped (13.2).
            ' A refraction shape keeps its reason: its refraction pass is drawn whatever its colour technique would be.
            If r.HairDepthWriteDecal AndAlso Not doAlphaTest Then
                r.Drawn = False : r.List = SseList.None
                If r.NoPass = SseNoPass.None Then r.NoPass = SseNoPass.HairDepthWriteDecalWithoutAlphaTest
            End If
            r.MainAlphaTest = doAlphaTest
            r.MainAlphaThreshold = thrS
            r.TailZ = If(r.Group = 1, 1.0F, 0.0F)
        End If
        ' No colour pass: no colour-pass depth state.
        If Not r.Drawn Then r.DepthFunc = SseDepthFunc.Off : r.DepthWrite = False
        Return r
    End Function

    ''' <summary>What the opaque pass writes to the SAO normals target (o2 of the opaque MRT, RE_SAO_BOTH 11-12).</summary>
    Friend Enum SseAoNormal
        None
        ''' <summary>Lighting: the normal-mapped view normal (PS 4255). Effect with technique bit 26: the interpolated vertex normal (VS 420).</summary>
        Normal
        ''' <summary>Effect without bit 26 outside the decal lists: its colour (o0), 1673 PS (RE_SAO_BOTH 8.2).</summary>
        Colour
    End Enum

    ''' <summary>RT2 write state of the opaque finish, in draw order (RE_SAO_BOTH 11): the list opens with its mode (opaque batch 1 = on,
    ''' list 3 0xA = on, list 4 0xB = off, list 0xD 0xB = off; 0x14151F18F / F212 / F239); a lighting decal of group 3 with ZWrite writes
    ''' during its draw (SetupGeometry 0x14154969D, Restore 0x14154A996); an effect decal without bit 26 does not write and its Restore
    ''' leaves the list ON (0x141557DE7 / 0x141558043).</summary>
    Friend Function AoNormalWrite(listOn As Boolean, s As SseShapeInputs, p As SsePass, ByRef listOnAfter As Boolean) As Boolean
        listOnAfter = listOn
        If p.List = SseList.Billboard Then Return False
        Dim decal = p.List = SseList.DecalOpaque OrElse p.List = SseList.DecalTranslucent
        If s.IsEffect AndAlso decal AndAlso Not p.EffectNoAlphaTest Then listOnAfter = True : Return False
        If Not s.IsEffect AndAlso p.List = SseList.DecalTranslucent AndAlso s.ZWrite Then Return True
        Return listOn
    End Function

    ''' <summary>[0x1420D6CE8] = bEnableImprovedSnow:Display, the byte both snow tests of the lighting descriptor read
    ''' (0x14151AA36): its .data value, 1. It is the value (+8) of the Setting 0x1420D6CE0 (vtable 0x1417EFB70
    ''' SettingT&lt;INIPrefSettingCollection&gt;, name 0x141B3E138), registered by the static initializer 0x1401004E0 in the
    ''' collection 0x1401B5310; its one writer is ReadSetting 0x140FD0E10 (type 'b', 0x140FC25D0; 0x140FD1128..114B), which the
    ''' INI files feed. User decision 3-oct-2026: app values / exe defaults, not the installed INI - so the .data value. The 6
    ''' RIP references of the byte are reads (Tools/re-docs/RE_SSE_PASS_GROUPS_DEPTH_2026-10-03.md 8.2).</summary>
    Friend Const ImprovedSnowExeDefault As Boolean = True

    ''' <summary>cb1[13] SnowRimLightParameters of the snow technique (SetupMaterial 0x141549267..2B7): x = fSnowRimLightIntensity
    ''' (.data 0x1420D8DF0 = 0.3), y = fSnowGeometrySpecPower (0x1420D8E08 = 3), z = fSnowNormalSpecPower (0x1420D8E20 = 2), w = 1.0
    ''' (0x1415488E7, [0x141B5BE28]) zeroed when bEnableSnowRimLighting [0x1420D8E38] is 0 (.data 1). Exe defaults, not the INI.</summary>
    Friend ReadOnly SnowRimLightParameters As New OpenTK.Mathematics.Vector4(0.3F, 3.0F, 2.0F, 1.0F)

    ''' <summary>The snow terms of the SAO composite (PS 16004, constants 0x141542DD9..FC9): EyePosition.w = [0x1420D6CE8]
    ''' (ImprovedSnowExeDefault) and SparklesParameters3.x = bDeactivateAOOnSnow (.data 0x1420D8940 = 1).</summary>
    Friend Const DeactivateAoOnSnowExeDefault As Single = 1.0F

    ''' <summary>The lighting descriptor's SNOW technique (`or edx, 0x200200` at 0x14151AAF0: bit 21 SNOW and bit 9 SPECULAR):
    ''' [0x1420D6CE8] (<see cref="ImprovedSnowExeDefault"/>) set and either test: (1) 0x14151AA9E..AACF: (flags and
    ''' 0x9000400600000000) = bit 60 (SLSF2 28 with none of the LOD bits 33 / 34 / 46 / 63) and not bit 61 (SLSF2 29); (2)
    ''' 0x14151AAD1..AEE: SLSF1 30 with none of the LOD bits (mask 0x8000400600000000). <paramref name="improvedSnow"/> =
    ''' ImprovedSnowExeDefault in the draw; a gate fixes it. Measured over sse_lit_shapes.pkl: bit 9 = Specular or
    ''' Multi_Index_Snow or this, on all 89.278 drawn lighting shapes (31 snow).</summary>
    Friend Function SnowTechnique(s As SseShapeInputs, improvedSnow As Boolean) As Boolean
        If s.LodLandscape OrElse s.LodObjects OrElse s.NoLodLandBlend OrElse s.HdLodObjects Then Return False
        If Not ((s.Slsf2Bit28 AndAlso Not s.TreeAnim) OrElse s.Slsf1Bit30) Then Return False
        Return improvedSnow
    End Function

    ''' <summary>Lighting technique bit 9 SPECULAR: SLSF1 Specular or SLSF2 Multi_Index_Snow (mask 0x20000000001 of the 64-bit
    ''' flags, 0x14151A9A2..A9BB), or the snow technique (<see cref="SnowTechnique"/>, 0x14151AAF0). It picks the two-stage
    ''' output tail (SseLitTailSource.sseLitOutput) and the specular selector cb2[7].w of the SAO normals target.
    ''' <paramref name="improvedSnow"/> = ImprovedSnowExeDefault in the draw; a gate fixes it.
    ''' <para>This is the whole law of the two-stage tail for what the engine draws. The shader cache holds two-stage PS for
    ''' bit 9, bit 17 AMBIENT_SPECULAR and technique 14 MultiIndexSnow (5208 of the 6924, the 1716 others one stage:
    ''' D:\WinTmp\scopeverify\re2\c5v3\ps_tail_census.py), but bit 17 never reaches a BSLighting technique (the descriptor
    ''' 0x14151A932..AE58 sets bits 0-16 and 18-23, never 17; SetupTechnique 0x141547D20 only clears type bits) and technique
    ''' 14 needs SLSF2 9 (0x14151AD8E..ADA7), which sets bit 9 (Tools/re-docs/RE_SSE_PASS_GROUPS_DEPTH_2026-10-03.md 8.1).</para></summary>
    Friend Function SpecularTechnique(s As SseShapeInputs, improvedSnow As Boolean) As Boolean
        Return s.Specular OrElse s.MultiIndexSnow OrElse SnowTechnique(s, improvedSnow)
    End Function

    ''' <summary>THE LIGHTING TECHNIQUE TYPE the descriptor builds (bits 24-29), the selector 0x14151AB5E..0x14151ADB5 in its order (a
    ''' later rule overrides an earlier one). The bypass before it ([0x1420D9668] != 0 -> type 0, 0x14151AB52..AB58) is off: the byte is
    ''' the value of the Setting bSimpleLighting:Display (object 0x1420D9660, its .data value 0; the static initializer 0x1417C7160
    ''' only registers it with the settings collection, 0x1417C7174..198, so only an INI could change it: the exe default, no INI).
    ''' Its one reader is 0x14151AB52 (ripx over .text). SetupTechnique 0x141547D2C..D71 then rewrites only 7 (parallax occlusion off) and 0x12,
    ''' never 3 or 11. The landscape branch (bit 14) walks the textures (0x14151ABD1..AD16) for descriptor bit 21, not the type. An
    ''' effect (BSEffectShader, its own descriptor 0x14152A2B0) has no lighting type: -1, so no caller tests IsEffect itself (rev-09).
    ''' The one selector of the type: Classify (Hair 6), the eye (16), TREE_ANIM (12), Parallax (3), MultiLayerParallax (11).</summary>
    Friend Function LitTechniqueType(s As SseShapeInputs) As Integer
        If s.IsEffect Then Return -1
        Dim t = If(s.EnvMap, 1, 0)                                      ' 0x14151AB5E..AB65 (flag 7)
        If s.GlowMap Then t = 2                                         ' 0x14151AB68..AB75 (bit 38)
        If s.Parallax AndAlso Not s.ParallaxOcclusion Then t = 3        ' 0x14151AB79..AB8C ((f & 0x10000800) = 0x800)
        If s.FaceGenDetail Then t = 4                                   ' 0x14151AB8F..AB99 (bit 10)
        If s.FaceGenRgbTint Then t = 5                                  ' 0x14151AB9C..ABA6 (bit 21)
        If s.HairSoftLighting Then t = 6                                ' 0x14151ABA9..ABB3 (bit 18)
        If s.ParallaxOcclusion Then t = 7                               ' 0x14151ABB6..ABC0 (bit 28)
        If s.MultiTextureLandscape Then t = 8                           ' 0x14151ABC3..ABCE (bit 14)
        If s.NoLodLandBlend Then t = &H13                               ' 0x14151AD1A..AD2C (bit 46)
        If s.LodLandscape Then t = &H12                                 ' 0x14151AD2F..AD41 (bit 33)
        If s.LodObjects Then t = &HD                                    ' 0x14151AD44..AD56 (bit 34)
        If s.HdLodObjects Then t = &HF                                  ' 0x14151AD59..AD61 (bit 63)
        If s.MultiLayerParallax Then t = &HB                            ' 0x14151AD64..AD76 (bit 56)
        If s.TreeAnim Then t = &HC                                      ' 0x14151AD79..AD8B (bit 61)
        If s.MultiIndexSnow AndAlso s.ProjectedUV Then t = &HE          ' 0x14151AD8E..ADA7 (bits 41 and 23)
        If s.Eye Then t = &H10                                          ' 0x14151ADAB..ADB5 (bit 17)
        Return t
    End Function

    ''' <summary>The lighting PS of technique type <paramref name="litType"/> works in WORLD space whatever SKINNED says: SetupGeometry
    ''' 0x141549550's case for types 1 (Envmap), 11 (MultiLayerParallax) and 16 (Eye) (jump table 0x14154A8A8 -> 0x141549705) clears
    ''' the model-space flag r15d = !SKINNED (xor r15d, r15d at 0x14154971E) that the directional light (0x141549B7D), the point lights
    ''' (0x141549BCB) and the camera cb2[6] (0x14154A640) test; their rigid VS hand the PS cb2[6] - World.pos and World.TBN.</summary>
    Friend Function LitPsWorldSpace(litType As Integer) As Boolean
        Return litType = 1 OrElse litType = &HB OrElse litType = &H10
    End Function

    ''' <summary>The DO_ALPHA_TEST of the lighting PS of technique type <paramref name="litType"/> multiplies the vertex alpha: the census of every PS of the cache
    ''' with descriptor bit 20 (2696 records, 2502 classes of SseLightingBlocks), the value each compares with cb11[0].x followed back to t0; no type mixes the two.
    ''' <list type="bullet">
    ''' <item>t0.a * cb2[3].z * v11.w: types 0 (900 records, rec 4255), 1 (480, rec 6427), 2 (216, rec 7531), 4 (168, rec 8167), 5 (144, rec 8623), 6 (360, rec 9019; with
    ''' DEPTH_WRITE_DECALS rec 9031), 11 (216, rec 9639) and 16 (48, rec 10763).</item>
    ''' <item>cb2[3].z * t0.a alone: types 12 TREE_ANIM (156, rec 10239 l. 120), 13 (4, rec 10579) and 15 (4, rec 10733), the LOD objects.</item>
    ''' </list>
    ''' The other types have no PS with bit 20 (SseLightingTechnique.MissingEnginePrograms: not drawn).</summary>
    Friend Function LitTestReadsVertexAlpha(litType As Integer) As Boolean
        Return Not (litType = &HC OrElse litType = &HD OrElse litType = &HF)
    End Function

    ''' <summary>SetupGeometry writes the VS camera cb2[6] (the PS's view vector v6 = cb2[6] - pos) only when [rbp+0x1E0] is set
    ''' (0x14154A61F..626): the type-1 / 11 / 16 case (0x141549725) or SPECULAR (0x14154A09C..A0AB) or technique &amp; 0x21C00 (bits
    ''' 10 soft, 11 rim, 12 back light; bit 17 never reaches a lighting descriptor) (0x14154A0C8..A0E5). Otherwise the PS reads what
    ''' the buffer held (S-P: shaderspheres02, user decision 6-oct-2026: notice).</summary>
    Friend Function LitViewVectorWritten(s As SseShapeInputs) As Boolean
        Return LitPsWorldSpace(LitTechniqueType(s)) OrElse SpecularTechnique(s, ImprovedSnowExeDefault) OrElse
               s.SoftLighting OrElse s.RimLighting OrElse s.BackLighting
    End Function

    ''' <summary>Lighting technique type 12 TREE_ANIM: LitTechniqueType (the full selector 0x14151AB5E..ADB5) gives &amp;HC - flag bit 61
    ''' (0x14151AD79..AD8B), not overridden by 41 + 23 (0xE) or 17 (0x10); an effect gives -1. The NIF shader type does not enter (the
    ''' 500 corpus shapes of type 12 have NIF type 0: tree_type_census_out.txt).</summary>
    Friend Function TreeAnimTechnique(s As SseShapeInputs) As Boolean
        Return LitTechniqueType(s) = &HC
    End Function

    ''' <summary>THE REST POSE OF THE TREE_ANIM VS: o2 of rec 3993 (and its family; the utility depth / shadow VS 11237..11282 the
    ''' same) = the raw local vertex plus its leaf offset, with the leaf constants of a draw without BSLeafAnimNode (0x141549885..9E1:
    ''' cb2[8] = (0, [[0x1420D68B0]+0x304], 1, 1), cb2[9] = (0, 0); user decision 6-oct-2026): phase 0, P = x + y + z + 0.5 of the RAW
    ''' vertex (local, before skinning), f = 2 frac(P) - 1, s = |f|^2 (3 - 2|f|), offset = ((0.1 s) + s) (vc.a * 1) * n, n the raw
    ''' UNORM8 normal b / 255 * 2 - 1, NOT normalized. Float32 in the bytecode's order; ParityGate sse-leaf-pose holds it bit for bit
    ''' against dxbc_eval of rec 3993 on real vertices.</summary>
    Friend Function LeafRestPosition(p As OpenTK.Mathematics.Vector3, rawNormal As OpenTK.Mathematics.Vector3, vertexAlpha As Single) As OpenTK.Mathematics.Vector3
        Dim t As Single = ((p.X + p.Y) + p.Z) + 0.5F                     ' dp3 v0, (1, 1, 1); + phase 0; + 0.5
        t = t - CSng(Math.Floor(t))                                       ' frc
        t = t * 2.0F + -1.0F
        Dim a As Single = Math.Abs(t)
        Dim s As Single = (a * a) * (-(a * 2.0F) + 3.0F)
        Dim m As Single = ((s * 0.1F) + s) * (vertexAlpha * 1.0F)         ' 0.1 = token 0x3DCCCCCD; cb2[8].z = 1
        Return New OpenTK.Mathematics.Vector3(m * rawNormal.X + p.X, m * rawNormal.Y + p.Y, m * rawNormal.Z + p.Z)   ' add r1.xyz, r1.xzwx, v0
    End Function

    ''' <summary>Effect technique bit 3 (0x14152A2EA..312): SLSF1 bit 1 (kSkinned) ∧ vertexDesc AND 0x1004000000000000 (bit 50 = VF_SKINNED &lt;&lt; 44, or bit 60;
    ''' RE_SAO_BOTH 12.7).</summary>
    Friend Function EffectSkinnedBit(slsf1 As UInteger, vertexDesc As ULong) As Boolean
        Return ((slsf1 >> 1) And 1UI) <> 0UI AndAlso (vertexDesc And &H1004000000000000UL) <> 0UL
    End Function

    ''' <summary>A billboard whose own flags leave the list's state (ZTest ∧ ZWrite without blend) after another effect pass
    ''' of the same list: RestoreGeometry left mode 4 (EQUAL); the first one of the list gets 3.</summary>
    Friend Function BillboardInheritsEqual(s As SseShapeInputs, afterAnotherEffectPass As Boolean) As Boolean
        Return afterAnotherEffectPass AndAlso s.ZTest AndAlso s.ZWrite AndAlso Not (s.AlphaPropertyPresent AndAlso s.Blend)
    End Function

    ' =====================================================================================================================================
    ' LIST 2: THE SECOND PROPERTY OF A STATIC WITH A DIRECTIONAL MATERIAL (E4, Ola SSE S5 F3; s5_re.md 2, s5\verif\veredicto_verif.md 1.2,
    ' re-read on SkyrimSE.exe 1.7.104.0 in s456\impl\out\s5f3\re). Rule 8: the preview loads no world reference, so no frame of the app
    ' reaches any of this (its census: informe_s5f3.md); the law is written whole and held by ParityGate sse-list2.
    ' =====================================================================================================================================

    ''' <summary>The form type byte [form+0x1A] of TESObjectSTAT that the load gate compares (cmp byte [rax+0x1A], 0x22: 0x14027822A in
    ''' 0x140277E20, 0x140276581 in 0x140276430).</summary>
    Friend Const StaticFormType As Byte = &H22

    ''' <summary>[0x1420D684D], .data 1, no RIP writer (s5\verif 1.2); its one reader 0x141533DD6: 0 skips the conversion walk
    ''' (0x141533DDD je 0x141533EB9, the converted flag stays 0).</summary>
    Friend Const DirectionalConversionExeDefault As Boolean = True

    ''' <summary>The group every pass of the second property is registered with (mov byte [pass+0x1C], 0xC, 0x14151E800).</summary>
    Friend Const SecondPropertyGroup As Integer = &HC

    ''' <summary>The depth-stencil mode list 2 is drawn with: the finish 0x14151FD60 sets mode 3 (test + write) before list 3
    ''' (0x14151FD7C..DA1) and nothing between list 3 and list 2 changes it (0x14151FE18..E8F).</summary>
    Friend Const SecondPropertyDepthMode As Integer = 3

    ''' <summary>The MATO's directional material as the engine holds it at [mato+0x48] (an object: a vtable at +0, its slot 1 called at
    ''' 0x141534967), the fields in the order of xEdit's TES5 MATO DATA (Falloff Scale, Falloff Bias, Noise UV Scale, Material UV Scale,
    ''' Projection Vector, Normal Dampener, Single Pass Color, Single Pass, Is Snow) from +0x08, which the exe's reads agree with: the vector
    ''' at +0x18..0x20 (0x141533DE3..E03, 0x140278A54), the colour at +0x28..0x30 (0x1402782CA..2D8), Single Pass at +0x34 (0x14027827A),
    ''' Is Snow at +0x38 (0x140278254, 0x1402782F5). Its writer: BGSMaterialObject::Load (slot 6, 0x1403212D0) on the 'DATA' subrecord
    ''' (0x140321361) reads 0x34 bytes to [mato+0x50] = [mato+0x48]+8 (0x1403213E2 -&gt; 0x140321A50, 0x140321AD8..ADE).</summary>
    Friend Structure SseDirectionalMaterial
        Public FalloffScale As Single                          ' +0x08
        Public FalloffBias As Single                           ' +0x0C
        Public NoiseUvScale As Single                          ' +0x10
        Public MaterialUvScale As Single                       ' +0x14
        Public Projection As OpenTK.Mathematics.Vector3        ' +0x18..0x20
        Public NormalDampenerBits As UInteger                  ' +0x24 (copied as a dword, 0x141534A53..A56)
        Public SinglePassColor As OpenTK.Mathematics.Vector3   ' +0x28..0x30
        Public SinglePass As UInteger                          ' +0x34
        Public IsSnow As UInteger                              ' +0x38
        ''' <summary>The material object's own properties ([mato+0x48]+0x40, count +0x50: 0x14153496A..97C), the source of every second
        ''' property (0x141534990..9E9).</summary>
        Public Properties As SseLightingPropertyState()
    End Structure

    ''' <summary>The base form the load gate reads: [base+0x1A] the form type, DNAM's Material [base+0x70] (the MATO; its data at +0x48) and
    ''' DNAM's Max Angle [base+0x68] (degrees; xEdit TES5 STAT DNAM "Max Angle (30-120)", "Material").</summary>
    Friend Structure SseDirectionalBase
        Public FormType As Byte
        Public HasMaterial As Boolean
        Public MaxAngle As Single
        Public Material As SseDirectionalMaterial
    End Structure

    ''' <summary>What the load of a reference does with its base's directional material (SecondPropertyGate).</summary>
    Friend Enum SseDirectionalPath
        ''' <summary>Not a STAT (0x14027822E jne 0x140278324) or a STAT without a DNAM Material (setne dl = 0 at 0x14027823B, then
        ''' 0x140278C2B / 0x140278A14 je): neither walk runs.</summary>
        None
        ''' <summary>Single Pass != 0 ([mato+0x48+0x34], 0x14027827A..286 sets [rbp+0x970]): the material is handed to the model's own
        ''' properties by 0x141516EE0 (0x140278310, 0x140278652; not list 2), the model is cached as ".Ds" (0x140278CCC) and neither the
        ''' conversion (0x140278D07..D0A, 0x1402786A2..6A5) nor the second property (0x140278A16..A19) runs.</summary>
        SinglePass
        ''' <summary>Single Pass 0: the conversion walk 0x141533D80 and the second-property walk 0x141533FC0 (SecondPropertyLoadSteps).</summary>
        SecondProperty
    End Enum

    ''' <summary>THE GATE of list 2 at load (TESObjectSTAT / TESBoundObject slot 64 = 0x140277E20 and slot 71 = 0x140276430, the only callers
    ''' of 0x141533D80 and 0x141533FC0, s5\verif 1.2): the reference's base [refr+0x40] is a STAT ([base+0x1A] = 0x22, 0x14027822A..22E /
    ''' 0x140276581..585) whose DNAM has a Material ([base+0x70] != 0, 0x140278234..23E / 0x140276587..58E), and the MATO's Single Pass picks
    ''' the path (0x14027826B..286 / 0x1402765C1..5CA).</summary>
    Friend Function SecondPropertyGate(base As SseDirectionalBase) As SseDirectionalPath
        Dim isStatic = base.FormType = StaticFormType
#If DEBUG Then
        ' ParityGate sse-list2 [list2-gate] directed mutant: any form with a DNAM Material passes.
        If Fo4GBufferConstants.GateMutantOn("list2-any-form") Then isStatic = True
#End If
        If Not isStatic OrElse Not base.HasMaterial Then Return SseDirectionalPath.None
        Dim singlePass = base.Material.SinglePass <> 0UI
#If DEBUG Then
        ' ParityGate sse-list2 [list2-gate] directed mutant: Single Pass ignored (the plan's gate before S5 F3's census).
        If Fo4GBufferConstants.GateMutantOn("list2-single-pass-ignored") Then singlePass = False
#End If
        Return If(singlePass, SseDirectionalPath.SinglePass, SseDirectionalPath.SecondProperty)
    End Function

    ''' <summary>Which load runs the two walks (TESObjectSTAT's vtable 0x141818E98, s456\impl\out\s5f3\re\v10).</summary>
    Friend Enum SseDirectionalLoadSite
        ''' <summary>Slot 64 0x140277E20 with the reference's scale = 1.0 (ucomiss / je 0x140278C29 at 0x140278324..327).</summary>
        Load3DScaleOne
        ''' <summary>Slot 64 0x140277E20 with another scale (0x14027832D..80C: the model cached under "%s.%.2f" with the scale).</summary>
        Load3DScaled
        ''' <summary>Slot 71 0x140276430: converts the cached model only (0x140276800..837); it never calls 0x141533FC0.</summary>
        CacheLoad
    End Enum

    Friend Structure SseDirectionalLoadSteps
        ''' <summary>The conversion walk 0x141533D80 runs on the model (SecondPropertyConversionWalk).</summary>
        Public RunConversion As Boolean
        ''' <summary>The second-property walk 0x141533FC0 runs (SecondPropertyAttachWalk).</summary>
        Public AttachSecondProperty As Boolean
    End Structure

    ''' <summary>The two walks of the SecondProperty path at each site. <paramref name="modelCached"/> = the model cache 0x140FC93D0 answered
    ''' for the name the site builds ("Data\Meshes\" + model, + ".Dm" for this path, 0x140278C6D..CFE / 0x1402784A5..532 / 0x14027666B..6F4;
    ''' at a scale other than 1 the first lookup is the "%s.%.2f" name, 0x1402783B8..465); <paramref name="convertedAny"/> = the walk's
    ''' returned flag (SecondPropertyConversionWalk). The cache's answer is an input of this law: the model cache is a law of its own
    ''' (lookup 0x140FC93D0, store 0x140FC9780 at 0x140278917), outside list 2.
    ''' <list type="bullet">
    ''' <item>Scale 1.0: cached -&gt; no conversion and bl = 1 (0x140278D05 jne 0x140278D61); not cached -&gt; conversion (0x140278D41),
    ''' bl = its flag (0x140278D46); then 0x141533FC0 when bl (0x140278A12..A2B).</item>
    ''' <item>Another scale: the scaled model cached -&gt; it is reused and the load returns without either walk (0x14027846C jne
    ''' 0x140278811 .. 0x14027889C jmp 0x140278C0C .. 0x140278C24 jmp 0x140278B3F); otherwise the conversion runs on the model
    ''' (0x1402786DE, [rsp+0x30] = its flag) and 0x141533FC0 when the flag is set (0x140278800 .. 0x140278A0A .. A2B).</item>
    ''' <item>Slot 71: not cached -&gt; conversion (0x1402767F5 / 0x140276800..837); never the second property.</item>
    ''' </list></summary>
    Friend Function SecondPropertyLoadSteps(site As SseDirectionalLoadSite, path As SseDirectionalPath, modelCached As Boolean,
                                            convertedAny As Boolean) As SseDirectionalLoadSteps
        Dim r As New SseDirectionalLoadSteps
        If path <> SseDirectionalPath.SecondProperty Then Return r
        Select Case site
            Case SseDirectionalLoadSite.Load3DScaleOne
                r.RunConversion = Not modelCached
                r.AttachSecondProperty = modelCached OrElse convertedAny
            Case SseDirectionalLoadSite.Load3DScaled
                If modelCached Then Return r
                r.RunConversion = True
                r.AttachSecondProperty = convertedAny
            Case SseDirectionalLoadSite.CacheLoad
                r.RunConversion = Not modelCached
        End Select
        Return r
    End Function

    ''' <summary>The context 0x141533D80 hands the converter ([rsp+0x50], 0x141533E5E..E8D): +0..+8 the direction, +0xC the angle's cosine,
    ''' +0x10 a pointer to the converted flag. The converter reads only +0xC (0x14153468D) and +0x10 (0x1415345FF).</summary>
    Friend Structure SseConversionContext
        Public Direction As OpenTK.Mathematics.Vector3
        Public AngleCos As Single
    End Structure

    ''' <summary>The context of 0x141533D80 from the reference and its base, in the exe's float32 ops: v = -Projection (xorps with
    ''' 0x80000000, 0x141533DE3..E03), Direction = v times the 3x3 the reference fills by 0x1402EEE20 (0x140278D21..D2B), normalized by
    ''' 0x141515490 (zero when the length is not above 1e-6, [0x141B5BDB0]); AngleCos = cosf(MaxAngle * 0.017453292 [0x1418121C8])
    ''' (0x141533E35..E40, the CRT's cosf through 0x1415A98E8), 0 when |cos| is not above 0.01 ([0x141B5BDD0], 0x141533E48..E5B).</summary>
    Friend Function SecondPropertyContext(base As SseDirectionalBase, rotation As Single()) As SseConversionContext
        Dim v As New OpenTK.Mathematics.Vector3(-base.Material.Projection.X, -base.Material.Projection.Y, -base.Material.Projection.Z)
        Dim a = MathF.Cos(base.MaxAngle * BitConverter.Int32BitsToSingle(&H3C8EFA35))
        If Not (Math.Abs(a) > BitConverter.Int32BitsToSingle(&H3C23D70A)) Then a = 0.0F
        Return New SseConversionContext With {.Direction = RotateNormalized(v, rotation), .AngleCos = a}
    End Function

    ''' <summary>0x141515490 in its float32 order: x' = (y m3 + x m0) + z m6, y' = (x m1 + y m4) + z m7, z' = (x m2 + y m5) + z m8; len =
    ''' sqrtss((x'^2 + y'^2) + z'^2); above 1e-6 each times 1 / len (0x141515529..53D), else (0, 0, 0) (0x141515543..549).</summary>
    Friend Function RotateNormalized(v As OpenTK.Mathematics.Vector3, m As Single()) As OpenTK.Mathematics.Vector3
        Dim x As Single = (v.Y * m(3) + v.X * m(0)) + v.Z * m(6)
        Dim y As Single = (v.X * m(1) + v.Y * m(4)) + v.Z * m(7)
        Dim z As Single = (v.X * m(2) + v.Y * m(5)) + v.Z * m(8)
        Dim len = MathF.Sqrt((x * x + y * y) + z * z)
        If Not (len > BitConverter.Int32BitsToSingle(&H358637BD)) Then Return New OpenTK.Mathematics.Vector3(0.0F, 0.0F, 0.0F)
        Dim inv As Single = 1.0F / len
        Return New OpenTK.Mathematics.Vector3(x * inv, y * inv, z * inv)
    End Function

    ''' <summary>The 19 classes whose RTTI hierarchy holds BSGeometry (s5\verif\geomclasses.py; s456\impl\out\s5f3\re\v5.txt, primary
    ''' vtables of every complete-object locator).</summary>
    Friend Enum SseGeometryClass
        BSGeometry
        BSTriShape
        BSDynamicTriShape
        BSInstanceTriShape
        BSMultiStreamInstanceTriShape
        BSMeshLODTriShape
        BSMultiIndexTriShape
        BSLODMultiIndexTriShape
        BSSkinnedDecalTriShape
        BSSubIndexTriShape
        BSSubIndexLandTriShape
        BSLines
        BSDynamicLines
        BSParticleShaderGeometry
        BSStripParticleSystem
        NiParticles
        NiParticleSystem
        NiMeshParticleSystem
        NiParticleMeshes
    End Enum

    ''' <summary>SLOT 53 (+0x1A8) of a geometry, the cast the accumulator (0x14151E58E) and the attach walk (0x14153493E) call: 0x141575450
    ''' (mov rax, rcx: the multi-index shape itself) in BSMultiIndexTriShape (vtable 0x141B4C5A0) and BSLODMultiIndexTriShape (0x141B4FCB0);
    ''' 0x14026D4B0 (xor eax, eax: null) in the other 17 (census v5.txt: 17 / 2).</summary>
    Friend Function SlotFiftyThreeIsMultiIndex(cls As SseGeometryClass) As Boolean
#If DEBUG Then
        ' ParityGate sse-list2 [list2-slot53] directed mutant: the LOD class without its slot 53.
        If cls = SseGeometryClass.BSLODMultiIndexTriShape AndAlso Fo4GBufferConstants.GateMutantOn("list2-slot53-lod-null") Then Return False
#End If
        Return cls = SseGeometryClass.BSMultiIndexTriShape OrElse cls = SseGeometryClass.BSLODMultiIndexTriShape
    End Function

    ''' <summary>One geometry the conversion walk reaches (an AsTriShape answer, slot 9 +0x48, 0x141534463..472).</summary>
    Friend Structure SseConversionGeometry
        ''' <summary>The exact class (GetRTTI, slot 2, compared with four NiRTTI objects: BSTriShape 0x14331C6A8, BSMultiIndexTriShape
        ''' 0x143698BD8, BSMeshLODTriShape 0x143698B88, BSLODMultiIndexTriShape 0x1436991C8, 0x141534478..4D8).</summary>
        Public Cls As SseGeometryClass
        ''' <summary>[geo+0x128] is a BSLightingShaderProperty (NiRTTI 0x1433D49D8, 0x141534501..524).</summary>
        Public LightingProperty As Boolean
        ''' <summary>SLSF1 26 Decal of that property (bit 26 of [prop+0x38], the mask &amp;H4000000, 0x141534530..534).</summary>
        Public Decal As Boolean
        ''' <summary>[geo+0x120] (the NiAlphaProperty) present, and its flags +0x30 bit 0 (blend) and bit 9 (test), 0x141534539..553.</summary>
        Public AlphaPropertyPresent As Boolean
        Public AlphaBlend As Boolean
        Public AlphaTest As Boolean
        ''' <summary>[[geo+0x138]+0x28] (the index data of the renderer data) not null (0x1415345BE..5CC).</summary>
        Public IndexDataPresent As Boolean
        ''' <summary>[geo+0x158] (u16), the triangle count (0x1415345CE).</summary>
        Public Triangles As UShort
        ''' <summary>The parent [geo+0x30] (0x1415346A6..6AD).</summary>
        Public HasParent As Boolean
        ''' <summary>The index buffer 0x14100D7E0 returned (0x1415345F6..5F9): False only when the pool fails.</summary>
        Public BufferAllocated As Boolean
    End Structure

    Friend Enum SseConversionAction
        ''' <summary>Left as it is (0x14153473B).</summary>
        Skip
        ''' <summary>Already a BSMultiIndexTriShape: it takes the buffer itself (0x141534613..627).</summary>
        InPlace
        ''' <summary>A BSTriShape: a new BSMultiIndexTriShape (0x1D8 bytes, ctor-from-shape 0x141575020, 0x141534630..64A) takes the buffer and
        ''' replaces it in its parent: the parent's DetachChild (slot 55, 0x1415346D0) then AttachChild (slot 53, firstAvailable = 1,
        ''' 0x1415346D6..6E2).</summary>
        Replace
        ''' <summary>A BSTriShape without a parent: the new shape is built, takes the buffer and is released (0x1415346AD je 0x14153470D,
        ''' 0x14153471D..737); the tree does not change, the converted flag is set.</summary>
        BuiltAndReleased
    End Enum

    Friend Structure SseConversionResult
        Public Action As SseConversionAction
        ''' <summary>The index count of the buffer: [geo+0x158] * 3 (lea r12d, [rax + rax*2], 0x1415345D5).</summary>
        Public IndexCount As UInteger
        ''' <summary>[mi+0x168] = IndexCount / 3 (mul 0xAAAAAAAB, shr edx, 1: 0x141534671..679; 0x1415752AE).</summary>
        Public BufferTriangles As UInteger
        ''' <summary>[mi+0x1C8] = the context's AngleCos (0x141534686..69F: the fourth float of +0x1BC).</summary>
        Public AngleCos As Single
        ''' <summary>The context's flag byte set to 1 (0x1415345FF..603) - before the shape is chosen, so also for BuiltAndReleased.</summary>
        Public SetsConvertedFlag As Boolean
    End Structure

    ''' <summary>THE CONVERTER 0x1415343E0 on one geometry, in its order: one of the four classes (0x1415344E9..4FB), a lighting property
    ''' (0x141534557..559), no alpha test (bit 9) and no blend (bit 0) (0x14153455F..56A), a decal only when already multi-index
    ''' (0x141534570..578), neither BSMeshLODTriShape nor BSLODMultiIndexTriShape (0x14153457E..58A), the index data and the buffer
    ''' (0x1415345C9..5F9). The walk over the tree is SecondPropertyConversionWalk.</summary>
    Friend Function SecondPropertyConversion(g As SseConversionGeometry, ctx As SseConversionContext) As SseConversionResult
        Dim r As New SseConversionResult With {.Action = SseConversionAction.Skip}
        Dim tri = g.Cls = SseGeometryClass.BSTriShape
        Dim multi = g.Cls = SseGeometryClass.BSMultiIndexTriShape
        Dim meshLod = g.Cls = SseGeometryClass.BSMeshLODTriShape
        Dim lodMulti = g.Cls = SseGeometryClass.BSLODMultiIndexTriShape
        If Not (tri OrElse multi OrElse meshLod OrElse lodMulti) Then Return r
        If Not g.LightingProperty Then Return r
        Dim blend = g.AlphaPropertyPresent AndAlso g.AlphaBlend
        Dim test = g.AlphaPropertyPresent AndAlso g.AlphaTest
#If DEBUG Then
        ' ParityGate sse-list2 [list2-convert] directed mutants: the alpha exclusion dropped; a decal BSTriShape converted; BSMeshLODTriShape converted.
        If Fo4GBufferConstants.GateMutantOn("list2-alpha-ok") Then blend = False : test = False
        If Fo4GBufferConstants.GateMutantOn("list2-decal-tri-ok") AndAlso tri Then multi = multi OrElse g.Decal
        If Fo4GBufferConstants.GateMutantOn("list2-meshlod-ok") Then meshLod = False
#End If
        If test OrElse blend Then Return r
        If g.Decal AndAlso Not multi Then Return r
        If meshLod OrElse lodMulti Then Return r
        If Not g.IndexDataPresent OrElse Not g.BufferAllocated Then Return r
        r.IndexCount = CUInt(g.Triangles) * 3UI
        r.BufferTriangles = r.IndexCount \ 3UI
        r.AngleCos = ctx.AngleCos
        r.SetsConvertedFlag = True
        r.Action = If(g.Cls = SseGeometryClass.BSMultiIndexTriShape, SseConversionAction.InPlace,
                      If(g.HasParent, SseConversionAction.Replace, SseConversionAction.BuiltAndReleased))
        Return r
    End Function

    ''' <summary>The converted flag of 0x141533D80 over a model's geometries (the converter recurses into every child of every node by
    ''' AsNode, slot 3 +0x18, and never stops early: a geometry returns 0, 0x14153473B): 0 when [0x1420D684D] is 0 (0x141533DD6..DDD),
    ''' else 1 when one geometry set it. After the walk 0x141533D80 calls 0x1414E7F80 on the root when it is a fade node (slot 5,
    ''' 0x141533E9F..EB3).</summary>
    Friend Function SecondPropertyConversionWalk(geometries As IEnumerable(Of SseConversionGeometry), ctx As SseConversionContext,
                                                 Optional conversionByte As Boolean = DirectionalConversionExeDefault) As Boolean
        If Not conversionByte Then Return False
        Dim flag = False
        For Each g In geometries
            If SecondPropertyConversion(g, ctx).SetsConvertedFlag Then flag = True
        Next
        Return flag
    End Function

    ''' <summary>A shader property as the list-2 code reads and writes it.</summary>
    Friend Structure SseLightingPropertyState
        ''' <summary>Its RTTI is BSLightingShaderProperty (0x1433D49D8).</summary>
        Public IsLighting As Boolean
        ''' <summary>[prop+0x38], SLSF1 in the low dword and SLSF2 in the high one.</summary>
        Public Flags As ULong
        ''' <summary>[prop+0x34], set to 0x7FFFFFFF by SetFlag when a bit changes (0x1414E7F11 / 0x1414E7F26).</summary>
        Public LastRenderPassState As Integer
        ''' <summary>[prop+0x60], the fade node (an identity; 0 = null).</summary>
        Public FadeNode As Long
        ''' <summary>[prop+0x70] (an identity; 0 = null) and the byte +0x20 of that object, which the accumulator copies (0x14151E5A8, 0x14151E7D4).</summary>
        Public Field70 As Long
        Public Field70Byte20 As Byte
        ''' <summary>[[prop+0x78]+0x58] (an identity; 0 = null).</summary>
        Public Material58 As Long
        ''' <summary>[[prop+0x78]+0x8C] and [[prop+0x78]+0x38..0x40], read by slot 39 for the specular bit (0x1415192DC..2F0).</summary>
        Public SpecularStrength As Single
        Public SpecularColor As OpenTK.Mathematics.Vector3
    End Structure

    ''' <summary>BSShaderProperty::SetFlag 0x1414E7EF0: bit <paramref name="bit"/> of [prop+0x38] set or cleared; when it changes, [prop+0x34] =
    ''' 0x7FFFFFFF.</summary>
    Friend Sub PropertySetFlag(ByRef p As SseLightingPropertyState, bit As Integer, value As Boolean)
        Dim m = 1UL << bit
        Dim had = (p.Flags And m) <> 0UL
        If value Then
            If Not had Then p.LastRenderPassState = &H7FFFFFFF
            p.Flags = p.Flags Or m
        Else
            If had Then p.LastRenderPassState = &H7FFFFFFF
            p.Flags = p.Flags And Not m
        End If
    End Sub

    ''' <summary>The geometry side slot 39 of BSLightingShaderProperty reads: [geo+0x148] the vertex desc, [geo+0x130] the skin instance, and
    ''' the NiAVObject flags [geo+0xF4] it writes.</summary>
    Friend Structure SseBindGeometry
        Public VertexDesc As ULong
        Public SkinInstance As Boolean
        Public AvFlags As UInteger
        ''' <summary>The log line 0x1401C9850 (category 0xA) was written: "%s : %s has no texcoords and will not render (use the effect
        ''' shader for an object with no texture)." ([0x141B3EA60]).</summary>
        Public LoggedNoTexcoords As Boolean
    End Structure

    ''' <summary>SLOT 39 (+0x138) of BSLightingShaderProperty, 0x1415191C0: a property bound to a geometry, in its order.
    ''' <list type="number">
    ''' <item>Bit 37 (SLSF2 5) := ((low dword of the vertex desc &gt;&gt; 22) AND 0x3C) != 0 (0x1415191D4..1EF).</item>
    ''' <item>Vertex desc AND 0x80200000000000 = 0 (bits 45 / 55): the log line and NiAVObject flag bit 0 (0x14151921D..24C).</item>
    ''' <item>Vertex desc AND 0x401000000000000 = 0 (bits 48 / 58) and SLSF1 12 clear: flag bit 0 (0x14151925A..274).</item>
    ''' <item>Bit 61 (SLSF2 29) without bit 37: bit 61 cleared (0x14151927B..2AA).</item>
    ''' <item>Bit 17 (SLSF1 17) without a skin instance: bit 17 cleared (0x1415192B3..2CF).</item>
    ''' <item>Bit 0 (SLSF1 0) with each of strength * colour r / g / b equal to 0 or unordered (ucomiss / jne against [0x14331D6F0..6F8] =
    ''' 0, NaN taken as equal): bit 0 cleared (0x1415192D8..332).</item>
    ''' </list>
    ''' The fade-node walk 0x1415191F4..21B only names the log line's object. The preview's own properties are not bound through this
    ''' slot today (informe_s5f3.md: a finding for the coordinator, outside list 2).</summary>
    Friend Sub LightingPropertyBind(ByRef p As SseLightingPropertyState, ByRef g As SseBindGeometry)
        BindVertexColours(p, g)
        If (g.VertexDesc And &H80200000000000UL) = 0UL Then
            g.LoggedNoTexcoords = True
            g.AvFlags = g.AvFlags Or 1UI
        End If
        If (g.VertexDesc And &H401000000000000UL) = 0UL AndAlso (p.Flags And &H1000UL) = 0UL Then g.AvFlags = g.AvFlags Or 1UI
        If (p.Flags And (1UL << 61)) <> 0UL AndAlso (p.Flags And (1UL << 37)) = 0UL Then PropertySetFlag(p, 61, False)
        If (p.Flags And &H20000UL) <> 0UL AndAlso Not g.SkinInstance Then PropertySetFlag(p, 17, False)
        If (p.Flags And 1UL) <> 0UL Then
            Dim s = p.SpecularStrength
            Dim r As Single = s * p.SpecularColor.X, gg As Single = s * p.SpecularColor.Y, b As Single = s * p.SpecularColor.Z
            If ZeroOrUnordered(r) AndAlso ZeroOrUnordered(gg) AndAlso ZeroOrUnordered(b) Then PropertySetFlag(p, 0, False)
        End If
    End Sub

    ''' <summary>ucomiss x, 0 followed by jne: not taken when equal or unordered.</summary>
    Private Function ZeroOrUnordered(x As Single) As Boolean
        Return x = 0.0F OrElse Single.IsNaN(x)
    End Function

    ''' <summary>The first step of slot 39 of BSLightingShaderProperty (0x1415191D4..1EF) and of BSEffectShaderProperty (0x141529B86..B9E), the same
    ''' test: bit 37 (SLSF2 5) := the vertex desc's colour nibble ((low dword &gt;&gt; 22) AND 0x3C) != 0, through SetFlag (0x1414E7EF0).</summary>
    Private Sub BindVertexColours(ByRef p As SseLightingPropertyState, g As SseBindGeometry)
        PropertySetFlag(p, 37, ((CUInt(g.VertexDesc And &HFFFFFFFFUL) >> 22) And &H3CUI) <> 0UI)
    End Sub

    ''' <summary>SLOT 39 (+0x138) of BSEffectShaderProperty, 0x141529B40 (propuesta_pre_s7.md §3.1), in its order: (1) bit 37 from the vertex desc
    ''' (0x141529B86..B9E); (2) with bit 62 and [prop+0x70] null, an object of 0x28 bytes in [prop+0x70] (0x141529BA3..BFF) - a runtime object, no flag;
    ''' (3) a walk of the geometry's parents whose result is not read (0x141529C03..C28); (4) the texture fill of a missing file
    ''' (0x141529C2A..C8A), which is EngineDefaultTextureLaw.SseEffect's. Only (1) writes what the app reads. It never writes the geometry's bit 0.</summary>
    Friend Sub EffectPropertyBind(ByRef p As SseLightingPropertyState, g As SseBindGeometry)
        BindVertexColours(p, g)
    End Sub

    ''' <summary>What SLOT 40 (+0x140) of BSLightingShaderProperty, FinishSetupGeometry 0x141519360 -&gt; 0x1415195D0, leaves on the material after the
    ''' texture fill (vt+0x50 at 0x14151968F, EngineDefaultTextureLaw.SseLighting), over the flags every slot-39 bind of the file left (BSGeometry::
    ''' PostLinkObject 0x140EFCB70, jmp [vt+0x140] at 0x140EFCBC8, after the whole LinkObject loop; the v83 converter 0x14101B60A after 0x14101B5BF).</summary>
    Friend Structure SseLightingFinish
        ''' <summary>(a) SLSF1 20 (0x100000): the texture at +0x48, the diffuse, := BSShader_DefHeightMap ([0x143336410], 0x14101DB23) and +0x70 := 3
        ''' (0x141519693..6D5).</summary>
        Public DiffuseDefHeightMap As Boolean
        ''' <summary>(c) bit 0 (Specular) and 0.0 &gt;= Glossiness (+0x88, comiss: a NaN does not enter): Glossiness := 1.0 (0x141519707..71B).</summary>
        Public GlossinessOne As Boolean
    End Structure

    ''' <summary>Slot 40 of BSLightingShaderProperty over <paramref name="flags"/> (the bound word) and the material's <paramref name="glossiness"/>. Its (b),
    ''' SLSF2 25 with +0x60 null -&gt; DefHeightMap (0x1415196DC..703), is never reached: the fill before it (0x141523F36..F72, every lighting material
    ''' class, census_matvf10_sse.txt) already gives +0x60 DefNormalMap with Rim or Soft (propuesta_pre_s7.md §3.4 F2-0).</summary>
    Friend Function LightingFinishSetup(flags As ULong, glossiness As Single) As SseLightingFinish
        Return New SseLightingFinish With {.DiffuseDefHeightMap = (flags And &H100000UL) <> 0UL,
                                           .GlossinessOne = (flags And 1UL) <> 0UL AndAlso 0.0F >= glossiness}
    End Function

    ''' <summary>The binding of a shape's primary property on load (SsePrimaryBind).</summary>
    Friend Structure SsePrimaryBound
        ''' <summary>The engine binds it: a shape of the BSTriShape family (the classes of 0x140EFC290: BSGeometry::LinkObject, slot 39 at
        ''' 0x140EFC308) or a v83 shape the converter takes (0x14101B5BF), with a BSLightingShaderProperty or a BSEffectShaderProperty (the
        ''' other primaries' slot 39 is `mov al,1; ret`, census_prop39_sse.txt).</summary>
        Public Bound As Boolean
        Public IsLighting As Boolean
        ''' <summary>[prop+0x38] after every bind of the file up to this shape, in block order.</summary>
        Public Flags As ULong
        ''' <summary>This shape's bind set the geometry's bit 0 ([geo+0xF4]): no texture coordinates (0x14151921D..24C, the log line) or no
        ''' tangents and no model-space normals (0x14151925A..274).</summary>
        Public HidesGeometry As Boolean
        Public NoTexcoords As Boolean
        Public Finish As SseLightingFinish
    End Structure

    ''' <summary>The state slot 39 reads of a primary property: the flags of the block as loaded, with the bits the material holds
    ''' (FO4UnifiedMaterial_Class: Specular 0, Model_Space_Normals 12, Eye_Environment_Mapping 17, Tree_Anim 61 - what Create_From_Shader reads and
    ''' Save_To_Shader writes, so an edit in Wardrobe Manager is the state the engine would load), and the specular strength and colour step 6 reads
    ''' (SSE 0x1415192DC..2F0: [[prop+0x78]+0x8C] and +0x38..0x40), the material's as the draw reads them (SpecularMult, ColorDelMotor).</summary>
    Friend Function SsePropertyStateOf(shader As INiShader, m As FO4UnifiedMaterial_Class) As SseLightingPropertyState
        Dim p As New SseLightingPropertyState With {.IsLighting = TypeOf shader Is BSLightingShaderProperty}
        Dim l = TryCast(shader, BSLightingShaderProperty), e = TryCast(shader, BSEffectShaderProperty)
        If l IsNot Nothing Then p.Flags = CULng(CUInt(l.ShaderFlags_SSPF1)) Or (CULng(CUInt(l.ShaderFlags_SSPF2)) << 32)
        If e IsNot Nothing Then p.Flags = CULng(CUInt(e.ShaderFlags_SSPF1)) Or (CULng(CUInt(e.ShaderFlags_SSPF2)) << 32)
        If l IsNot Nothing Then
            If m IsNot Nothing Then
                p.Flags = SetFlagBit(p.Flags, 0, m.SpecularEnabled)
                p.Flags = SetFlagBit(p.Flags, 12, m.ModelSpaceNormals)
                p.Flags = SetFlagBit(p.Flags, 17, m.EyeEnvironmentMapping)
                p.Flags = SetFlagBit(p.Flags, 61, m.Tree)
                p.SpecularStrength = m.SpecularMult
                p.SpecularColor = m.ColorDelMotor(FO4UnifiedMaterial_Class.ColorDelArchivo.Specular)
            Else
                p.SpecularStrength = l.SpecularStrength
                p.SpecularColor = New OpenTK.Mathematics.Vector3(l.SpecularColor.R, l.SpecularColor.G, l.SpecularColor.B)
            End If
        End If
        Return p
    End Function

    Private Function SetFlagBit(f As ULong, bit As Integer, v As Boolean) As ULong
        Return If(v, f Or (1UL << bit), f And Not (1UL << bit))
    End Function

    ''' <summary>The vertex desc slot 39 reads for <paramref name="shape"/>: a BSTriShape's as its block holds it (the engine copies it raw, 0x14100B530);
    ''' a v83 shape the converter takes, the packer's (EngineVertexPacker.V83BindDesc, P3's layout); Nothing when the engine binds no BSTriShape for it.</summary>
    Private Function BindDescOf(nif As Nifcontent_Class_Manolo, shape As INiShape) As ULong?
        Dim tri = TryCast(shape, BSTriShape)
        If tri IsNot Nothing Then Return If(tri.VertexDesc Is Nothing, 0UL, tri.VertexDesc.Value)
        If Not SseLoaderLaw.Converts(TryCast(shape, NiObject), nif) Then Return Nothing
        Return EngineVertexPacker.V83BindDesc(New NiTriShapeGeometry(shape, nif))
    End Function

    ''' <summary>THE BINDING of <paramref name="shape"/>'s primary property in Skyrim SE (propuesta_pre_s7.md §3.4 F2-1, §3.7): slot 39 of its class
    ''' (LightingPropertyBind / EffectPropertyBind) over the property's state (SsePropertyStateOf with <paramref name="m"/>, the material the caller draws
    ''' or edits; Nothing = the block's own), replayed over the shapes of the file that share the property, in block order (the LinkObject loop
    ''' 0x140EE64E1), up to this one; then slot 40 of a lighting property (LightingFinishSetup). <paramref name="m"/> is applied to the shared state
    ''' once, before the first bind. The skeleton's skin: EngineSkinLaw.HasSkin.</summary>
    ''' <remarks>SseBindHides (the geometry's bit 0 of this shape's bind alone): steps 2 and 3 read this shape's desc and bit 12 (SLSF1
    ''' Model_Space_Normals), which no step of slot 39 writes (steps 1, 4, 5, 6: bits 37, 61, 17, 0), so the binds of the shapes before it do not
    ''' change it - no replay; a property of another class does not hide (EffectPropertyBind: step 1 only).</remarks>
    Friend Function SseBindHides(nif As Nifcontent_Class_Manolo, shape As INiShape, m As FO4UnifiedMaterial_Class) As (Hides As Boolean, NoTexcoords As Boolean)
#If DEBUG Then
        NifStaticState.GateContar("SseBindHides")
#End If
        If nif Is Nothing OrElse shape Is Nothing Then Return (False, False)
        Return NifStaticState.De(nif).Material(shape, m).SseHides                    ' the seat's, once per shape and material (unit 4)
    End Function

    ''' <summary>NifStaticState's builder of SseBindHides: the law above, from the file and <paramref name="m"/>.</summary>
    Friend Function SseBindHidesOfFile(nif As Nifcontent_Class_Manolo, shape As INiShape, m As FO4UnifiedMaterial_Class) As (Hides As Boolean, NoTexcoords As Boolean)
        If nif Is Nothing OrElse shape Is Nothing Then Return (False, False)
        Dim sh = TryCast(nif.GetShader(shape), BSLightingShaderProperty)
        If sh Is Nothing Then Return (False, False)
        Dim d = BindDescOf(nif, shape)
        If d Is Nothing Then Return (False, False)
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("primary-bind-skipped") Then Return (False, False)
#End If
        Dim p = SsePropertyStateOf(sh, m)
        Dim g As New SseBindGeometry With {.VertexDesc = d.Value, .SkinInstance = EngineSkinLaw.HasSkin(nif, shape)}
        LightingPropertyBind(p, g)
        Return ((g.AvFlags And 1UI) <> 0UI, g.LoggedNoTexcoords)
    End Function

    ''' <summary>THE BINDING of <paramref name="shape"/>'s primary property with the material <paramref name="m"/> (see SsePrimaryBindOfFile): the NIF's seat keeps it, made
    ''' once per shape and material instance (NifStaticState.Material, propuesta_rendimiento_nif unit 4).</summary>
    Friend Function SsePrimaryBind(nif As Nifcontent_Class_Manolo, shape As INiShape, m As FO4UnifiedMaterial_Class) As SsePrimaryBound
#If DEBUG Then
        NifStaticState.GateContar("SsePrimaryBind")
#End If
        If nif Is Nothing OrElse shape Is Nothing Then Return New SsePrimaryBound
        Return NifStaticState.De(nif).Material(shape, m).SseBound
    End Function

    ''' <summary>NifStaticState's builder of SsePrimaryBind: the law, from the file and <paramref name="m"/>; the shapes that share the property, in block order, are the
    ''' seat's (NifStaticState.ShapesOfProperty).</summary>
    Friend Function SsePrimaryBindOfFile(nif As Nifcontent_Class_Manolo, shape As INiShape, m As FO4UnifiedMaterial_Class) As SsePrimaryBound
        Dim r As New SsePrimaryBound
        If nif Is Nothing OrElse shape Is Nothing Then Return r
        Dim sh = nif.GetShader(shape)
        If TypeOf sh IsNot BSLightingShaderProperty AndAlso TypeOf sh IsNot BSEffectShaderProperty Then Return r
        If BindDescOf(nif, shape) Is Nothing Then Return r
        Dim p = SsePropertyStateOf(sh, m)
#If DEBUG Then
        ' ParityGate sse-primary-bind [spb-corpus] directed mutant: no binding - the readers take the property's flags as loaded (the app before T2)
        If Fo4GBufferConstants.GateMutantOn("primary-bind-skipped") Then Return New SsePrimaryBound With {.Bound = True, .IsLighting = p.IsLighting, .Flags = p.Flags}
#End If
        Dim brillo = If(p.IsLighting, If(m IsNot Nothing, m.NifGlossiness, DirectCast(sh, BSLightingShaderProperty).Glossiness), 0.0F)
        Dim antes As New List(Of SseBindGeometry)
        For Each s In NifStaticState.De(nif).ShapesOfProperty(shape, sh)
            Dim d = BindDescOf(nif, s)
            If d Is Nothing Then Continue For
            antes.Add(New SseBindGeometry With {.VertexDesc = d.Value, .SkinInstance = EngineSkinLaw.HasSkin(nif, s)})
            If Object.ReferenceEquals(s, shape) Then Exit For
        Next
        For i = 0 To antes.Count - 1
            Dim g = antes(i)
            If p.IsLighting Then LightingPropertyBind(p, g) Else EffectPropertyBind(p, g)
            If i = antes.Count - 1 Then
                r.HidesGeometry = (g.AvFlags And 1UI) <> 0UI
                r.NoTexcoords = g.LoggedNoTexcoords
            End If
        Next
        r.Bound = True : r.IsLighting = p.IsLighting : r.Flags = p.Flags
        If p.IsLighting Then r.Finish = LightingFinishSetup(p.Flags, brillo)
        Return r
    End Function

    ''' <summary>The context of the attach walk 0x141534900 (0x141533FC0 builds it, 0x141534006..018): the MATO's data, the fade node (the
    ''' first ancestor of the root, the root included, whose AsFadeNode - slot 5 +0x28 - answers, 0x141533FE1..FFB; 0 when none) and the
    ''' snow byte (r8b of 0x141533FC0 = [mato+0x48+0x38] != 0, 0x14027825A / 0x140278A1F).</summary>
    Friend Structure SseAttachContext
        Public Material As SseDirectionalMaterial
        Public FadeNode As Long
        Public Snow As Boolean
    End Structure

    ''' <summary>The attach walk's context for a base (SecondPropertyAttachWalk's input).</summary>
    Friend Function SecondPropertyAttachContext(base As SseDirectionalBase, fadeNode As Long) As SseAttachContext
        Return New SseAttachContext With {.Material = base.Material, .FadeNode = fadeNode, .Snow = base.Material.IsSnow <> 0UI}
    End Function

    ''' <summary>The multi-index fields the attach walk writes from the MATO (0x1415349F0..A56), in float32: +0x1BC FalloffScale, +0x1C0
    ''' FalloffBias, +0x1C4 1 / NoiseUvScale (divss of [0x141B5BE28] = 1.0), +0x1C8 kept (the converter's AngleCos), +0x1CC maxss(1 /
    ''' MaterialUvScale, [0x1417ED698] = 1e-4: NaN gives the floor), +0x1D0 the NormalDampener dword.</summary>
    Friend Structure SseMultiIndexParams
        Public P1BC As Single
        Public P1C0 As Single
        Public P1C4 As Single
        Public P1C8 As Single
        Public P1CC As Single
        Public P1D0Bits As UInteger
    End Structure

    Friend Function SecondPropertyParams(m As SseDirectionalMaterial, angleCos As Single) As SseMultiIndexParams
        Dim u = 1.0F / m.MaterialUvScale
        Dim floor = BitConverter.Int32BitsToSingle(&H38D1B717)
        Return New SseMultiIndexParams With {.P1BC = m.FalloffScale, .P1C0 = m.FalloffBias, .P1C4 = 1.0F / m.NoiseUvScale, .P1C8 = angleCos,
                                             .P1CC = If(u > floor, u, floor), .P1D0Bits = m.NormalDampenerBits}
    End Function

    ''' <summary>THE SECOND PROPERTY of a multi-index shape from one property of the MATO's list: 0x141575320 (called by the attach walk at
    ''' 0x1415349A9 for each list entry whose RTTI is BSLightingShaderProperty, 0x141534990..9A1) and the two flags the walk adds after it:
    ''' <list type="number">
    ''' <item>Not a BSLightingShaderProperty: Nothing (0x141575344..351).</item>
    ''' <item>The clone 0x140EDC850; SetMaterial(clone, its material, 1) 0x1414E8000 (0x141575364..371).</item>
    ''' <item>With a lighting primary [geo+0x128]: bit 37 := the primary's bit 37 (0x14157539C..3B1); [[clone+0x78]+0x58] := the primary's
    ''' when that is not null (0x1415753B6..3D4); [clone+0x70] := the primary's (0x1415753EF..3F3).</item>
    ''' <item>Slot 39 with the geometry (LightingPropertyBind, 0x141575400); [geo+0x1B0] := the clone (0x141575416).</item>
    ''' <item>The walk: [second+0x60] := the context's fade node (0x1415349BD), bit 26 (SLSF1 26 Decal) set (0x1415349B8..C8), bit 60 (SLSF2
    ''' 28) := the snow byte (0x1415349D4..DD).</item>
    ''' </list>
    ''' A list with several lighting entries leaves the last one in [geo+0x1B0] (the store replaces the previous, 0x141575406..42F).</summary>
    Friend Function SecondPropertyOf(primary As SseLightingPropertyState, entry As SseLightingPropertyState, ByRef geo As SseBindGeometry,
                                     ctx As SseAttachContext) As SseLightingPropertyState?
        If Not entry.IsLighting Then Return Nothing
        Dim c = entry
        If primary.IsLighting Then
            PropertySetFlag(c, 37, (primary.Flags And (1UL << 37)) <> 0UL)
            If primary.Material58 <> 0 Then c.Material58 = primary.Material58
            c.Field70 = primary.Field70
            c.Field70Byte20 = primary.Field70Byte20
        End If
#If DEBUG Then
        ' ParityGate sse-list2 [list2-second] directed mutant: the clone not bound to the geometry (slot 39 skipped).
        If Not Fo4GBufferConstants.GateMutantOn("list2-bind-skipped") Then LightingPropertyBind(c, geo)
#Else
        LightingPropertyBind(c, geo)
#End If
        c.FadeNode = ctx.FadeNode
        PropertySetFlag(c, 26, True)
        PropertySetFlag(c, 60, ctx.Snow)
        Return c
    End Function

    ''' <summary>The second property the attach walk leaves on a geometry (0x141534900 on it: AsGeometry, slot 7 +0x38, then slot 53 non-null,
    ''' 0x14153492C..94A): every lighting entry of the MATO's list in order, the last one kept; Nothing when the geometry is not multi-index
    ''' or the list has no lighting entry. Nodes recurse into their children (0x141534A76..AC3), never stopping early.</summary>
    Friend Function SecondPropertyAttach(cls As SseGeometryClass, primary As SseLightingPropertyState, ByRef geo As SseBindGeometry,
                                         ctx As SseAttachContext) As SseLightingPropertyState?
        If Not SlotFiftyThreeIsMultiIndex(cls) Then Return Nothing
        Dim kept As SseLightingPropertyState? = Nothing
        If ctx.Material.Properties Is Nothing Then Return Nothing
        For Each e In ctx.Material.Properties
            Dim s = SecondPropertyOf(primary, e, geo, ctx)
            If s.HasValue Then kept = s
        Next
        Return kept
    End Function

    ''' <summary>One pass of list 2 as the world accumulator registers it.</summary>
    Friend Structure SseSecondPropertyPass
        Public Registered As Boolean
        Public Group As Integer
        Public List As SseList
        ''' <summary>The pass ID the batch orders by: the second property's own (PassId of its inputs, GetRenderPasses 0x14151A160 through its
        ''' slot 42 +0x150, 0x14151E7E2).</summary>
        Public PassId As UInteger
        ''' <summary>[[second+0x70]+0x20] := the primary's [[prop+0x70]+0x20], 0 when the primary's +0x70 is null (0x14151E594..5A8, 0x14151E7CA..7D4).</summary>
        Public Field70Byte20 As Byte
    End Structure

    ''' <summary>THE REGISTRATION of list 2 in the accumulator 0x14151E4E0, after the primary's passes: only when the primary passed the
    ''' accumulator's filters (0x14151E4FD..578) and its GetRenderPasses gave a non-empty list (0x14151E5C7..5D6 je 0x14151E825), the geometry's
    ''' slot 53 answers (0x14151E58E..59D) and [mi+0x1B0] is set (0x14151E7BE..7C8): each pass of the second property's own list
    ''' (0x14151E7E2..7F3; none when its drawn alpha is 0 or NaN) gets group 0xC and goes to list 2 with r9b = 1 (0x14151E800..817).</summary>
    Friend Function SecondPropertyRegistration(primaryRegistered As Boolean, primaryHasPasses As Boolean, cls As SseGeometryClass,
                                               second As SseShapeInputs?, primary As SseLightingPropertyState) As SseSecondPropertyPass
        Dim r As New SseSecondPropertyPass With {.List = SseList.None}
        Dim primaryOk = primaryRegistered AndAlso primaryHasPasses
#If DEBUG Then
        ' ParityGate sse-list2 [list2-register] directed mutant: list 2 registered without the primary's passes.
        If Fo4GBufferConstants.GateMutantOn("list2-without-primary") Then primaryOk = primaryRegistered
#End If
        If Not primaryOk OrElse Not SlotFiftyThreeIsMultiIndex(cls) OrElse Not second.HasValue Then Return r
        ' The second property's GetRenderPasses clears its list only for a drawn alpha of 0 or NaN (0x14151A550..554 -> 0x14151B185); a
        ' refraction or a hair-depth-write pass is in the list and is registered like any other (its draw is the pass's own: rule 13).
        If Classify(second.Value).NoPass = SseNoPass.LightingAlphaZero Then Return r
        r.Registered = True
        r.Group = SecondPropertyGroup
        r.List = SseList.SecondProperty
        r.PassId = PassId(second.Value)
        r.Field70Byte20 = If(primary.Field70 <> 0, primary.Field70Byte20, CByte(0))
        Return r
    End Function

    ''' <summary>List 2 is drawn only with byte [acc+0x12C] (0x14151FD6A..D76 je 0x14151FEE0, the same test as list 3): the world
    ''' accumulator's ctor sets it to 1 (0x14151E0DD), only ToggleDecals changes it (Addendum r19b-5).</summary>
    Friend Function SecondPropertyListDrawn(acc12C As Boolean) As Boolean
        Return acc12C
    End Function
End Module

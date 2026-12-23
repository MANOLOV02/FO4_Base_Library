''' <summary>THE DEFERRED TECHNIQUE OF A FALLOUT 4 LIGHTING SHAPE AND THE G-BUFFER PS RECORD IT SELECTS (Fallout4.exe 1.11.240.0).
''' <list type="bullet">
''' <item>The property flags the technique reads: the NIF's 64-bit BSLightingShaderProperty flags (LoadBinary 0x142178BF0 ->
''' 0x142168670), overwritten by the BGSM applicator 0x14216AF90 when a material file was applied (the app's condition:
''' FO4UnifiedMaterial_Class.ArchivoFo4Aplicado), then the slot-42 fixer 0x1421793F0 for every shape.</item>
''' <item>The technique: BSLightingShaderProperty::GetRenderPasses 0x14217A050, deferred branch (one If per bit, cited).</item>
''' <item>The programs: PS id = technique AND 0xFFFFEFE7 (0x142203591 -> 0x142273C10), VS id = 0x142273B80; the engine draws the
''' technique only when both are in the shader cache (BeginTechnique 0x142231AE0), i.e. in the source's closed lists of
''' Fo4GBufferSource (Records: the 470 b09 PS; VertexShaderIds: the 315 b09 VS).</item>
''' </list>
''' Sources: scratchpad opaque-fo4/transcripcion-gbuffer/notas.md 1.1 and census.py technique(); Tools/re-docs/
''' RE_FO4_DEFERRED_FRAME_2026-10-03.md 6-8, RE_FO4_WORLD_ENVMAP_2026-10-03.md 11-12. Gate: ShadowGate --fo4-technique-law (the 22 017
''' corpus shapes against the census).</summary>
Friend Module Fo4GBufferTechnique

    ''' <summary>The technique bits the G-buffer's SetupMaterial binds textures by (0x142204140) and C4's slot law reads
    ''' (EngineDefaultTextureLaw.Fo4LightingContext): one definition, used by Technique below and by MaterialData.</summary>
    Friend Const TechTexture As UInteger = 1UI << 1          ' t0 / t1 / t2 (0x14220442B..0x142204620)
    Friend Const TechEye As UInteger = 1UI << 6
    Friend Const TechGlowMap As UInteger = 1UI << 14         ' t3 (0x1422074DB..51F)
    Friend Const TechGradientRemap As UInteger = 1UI << 26   ' t5 (0x14220462A..706)
    Friend Const TechBoneTinting As UInteger = 1UI << 30     ' t13 / t14 (0x142205CD1..CDB, 0x142205E1E..F89)
    Friend Const TechFace As UInteger = 1UI << 31            ' t8 (0x142204EB0..FCC)

    ''' <summary>Bit <paramref name="n"/> of a property's 64-bit flags (shared with Fo4EffectTechnique, ola 3).</summary>
    ''' <summary>The slot-42 fixer's two calls to SetAppCulled(true) on the geometry (0x1421793F0: [geo vt+0x168] = 0x1416C86C0 with dl = 1, which only
    ''' sets bit 0 of [obj+0x108]): no texture coordinates, vertexDesc AND 0x80200000000000 = 0 (0x142179459..478); no tangents and no model-space
    ''' normals, vertexDesc AND 0x401000000000000 = 0 and [prop+0x30] bit 12 clear (0x14217947E..4A8). The fixer runs on LinkObject with the
    ''' block's flags (0x1416D4F5C) and again after a material file is applied, with the file's (ApplyMaterialData 0x1421715E0: 0x14217167F, then
    ''' 0x1421716B8; censo_t2_21dic.md §2.4-2.5): NifSceneVisibility.Fo4BindHides asks it of both. Which call: NoTexcoords is the first.</summary>
    Friend Function Slot42HidesGeometry(vertexDesc As ULong, f As ULong) As Slot42Cull
        If (vertexDesc And &H80200000000000UL) = 0UL Then Return Slot42Cull.NoTexcoords
        If (vertexDesc And &H401000000000000UL) = 0UL AndAlso Not Bit(f, 12) Then Return Slot42Cull.NoTangents
        Return Slot42Cull.None
    End Function

    ''' <summary>Which of the slot-42 fixer's two SetAppCulled calls hides the geometry (Slot42HidesGeometry).</summary>
    Friend Enum Slot42Cull
        None
        NoTexcoords
        NoTangents
    End Enum

    Friend Function Bit(v As ULong, n As Integer) As Boolean
        Return ((v >> n) And 1UL) <> 0UL
    End Function

    ''' <summary>The flags with bit <paramref name="n"/> set to <paramref name="value"/> (0x142169460's effect; shared with Fo4EffectTechnique).</summary>
    Friend Function SetBit(v As ULong, n As Integer, value As Boolean) As ULong
        Return If(value, v Or (1UL << n), v And Not (1UL << n))
    End Function

    ''' <summary>dword[geom+0x150] &gt;&gt; 22 AND 0x3C = the offset of the COLOR attribute in the vertex desc (0x14216B012..021).</summary>
    Friend Function ColorOffset(vertexDesc As ULong) As UInteger
        Return CUInt((vertexDesc And &HFFFFFFFFUL) >> 22) And &H3CUI
    End Function

    ''' <summary>The file byte +0x14A (Multi-layer parallax) the applicator turns into bit 56 and uses to clear bit 7. No .bgsm sets it: the
    ''' reader 0x14216BF20..0x14216D618 never touches +0x14A and the struct's ctor 0x14216A4E0 leaves it 0 (0x14216A4EF xor esi, esi;
    ''' 0x14216A69C mov [rdi+0x14A], sil). Tools\re-docs\RE_FO4_SHADER_TYPE_CK_SAVE_2026-10-19 hueco 2, closed here.</summary>
    Friend Const MultiLayerByteOfAFile As Boolean = False

    ''' <summary>The applicator 0x14216AF90's writes that FEED THE FACTORY'S CASCADE (bits 7, 56, 10, 21, 18, 38: Fo4EngineMaterial.
    ''' CascadaDelFactory), from the material's bytes (em\af90b.txt; reader 0x14216BF20) as the unified material holds them. Its own
    ''' function so the shader type (FO4UnifiedMaterial_Class.TipoDelFactory) reads only what decides it; MaterialFileBits applies it
    ''' with the rest. SetBit one by one, no table built per call: the type is read on the render's hot path.</summary>
    Friend Function MaterialFileTypeBits(f As ULong, mb As FO4UnifiedMaterial_Class) As ULong
        f = SetBit(f, 7, mb.EnvironmentMapping AndAlso Not MultiLayerByteOfAFile)  ' +0x17A and not +0x14A (0x14216B085..0x14216B0A7)
        f = SetBit(f, 56, MultiLayerByteOfAFile)                                   ' +0x14A (0x14216B203..0x14216B213)
        f = SetBit(f, 10, mb.Facegen)                                              ' +0x96
        f = SetBit(f, 21, mb.SkinTint)                                             ' +0x97
        f = SetBit(f, 18, mb.Hair)                                                 ' +0x98
        f = SetBit(f, 38, mb.Glowmap)                                              ' +0xA1
#If DEBUG Then
        ' Directed mutants of the gate fo4-shader-type: one write of the applicator dropped / added.
        If Fo4GBufferConstants.GateMutantOn("st-applier-env-ignored") Then f = SetBit(f, 7, False)
        If Fo4GBufferConstants.GateMutantOn("st-applier-glow-ignored") Then f = SetBit(f, 38, False)
        If Fo4GBufferConstants.GateMutantOn("st-applier-skin-ignored") Then f = SetBit(f, 21, False)
        If Fo4GBufferConstants.GateMutantOn("st-applier-ml-set") Then f = SetBit(f, 56, True)
#End If
        Return f
    End Function

    ''' <summary>The struct bytes the v2 reader never writes, which keep the ctor value 0 (0x14216A4E0): +0x95, +0x9D, +0x18F, +0x190,
    ''' +0x9B, +0x1A4, +0x1BD -&gt; bits 47, 62, 6, 8, 49, 30, 5 (Shared: no array per call).</summary>
    Private ReadOnly BitsQueElLectorNoEscribe As Integer() = {47, 62, 6, 8, 49, 30, 5}

    ''' <summary>A NIF-inline shape: the bits the unified material reads 1:1 from the SAME bit of the NIF's BSLightingShaderProperty
    ''' (FO4UnifiedMaterial_Class.Create_From_Shader, FO4 path) and owns afterwards - the app's edits included. Every other bit stays
    ''' the NIF's: 16 (RefractionFalloff), 19 (DissolveFade) and 27 (Dynamic_Decal) are not read by the NIF reader; BackLighting,
    ''' SubsurfaceLighting and RimLighting are derived from powers, not read from a bit. An unedited material gives back the NIF's
    ''' bits by construction (gate 8).</summary>
    Private Function InlineMaterialBits(mb As FO4UnifiedMaterial_Class) As (Bitn As Integer, Value As Boolean)()
        Return {(0, mb.SpecularEnabled),                ' HasSpecular
                (4, mb.GrayscaleToPaletteColor),        ' HasGreyscaleToPaletteColor
                (7, mb.EnvironmentMapping),             ' HasEnvironmentMapping
                (9, mb.CastShadows),                    ' CastShadowsFlagValue
                (10, mb.Facegen),                       ' F4SPF1 Face
                (12, mb.ModelSpaceNormals),             ' ModelSpace
                (15, mb.Refraction),                    ' RefractionFlagValue
                (17, mb.EyeEnvironmentMapping),         ' HasEyeEnvironmentMapping
                (18, mb.Hair),                          ' F4SPF1 Hair
                (20, mb.HideSecret),                    ' HideSecretFlagValue
                (21, mb.SkinTint),                      ' F4SPF1 Skin_Tint
                (22, mb.EmitEnabled),                   ' Emissive (Own_Emit)
                (25, mb.Tessellate),                    ' F4SPF1 Tessellate
                (26, mb.Decal),                         ' DecalFlagValue
                (29, mb.ExternalEmittance),             ' HasExternalEmittance
                (31, mb.ZBufferTest),                   ' ZBufferTestFlagValue
                (32, mb.ZBufferWrite),                  ' ZBufferWriteFlagValue
                (35, mb.DecalNoFade),                   ' NoFadeFlagValue
                (36, mb.TwoSided),                      ' DoubleSided
                (38, mb.Glowmap),                       ' HasGlowmap
                (53, mb.AnisoLighting),                 ' AnisotropicLightingFlagValue
                (54, mb.SkewSpecularAlpha),             ' F4SPF2 Skew_Specular_Alpha
                (61, mb.Tree)}                          ' HasTreeAnim
    End Function

    ''' <summary>THE APPLICATOR 0x14216AF90's writes that come from the material file (the geometry's bits 1 and 37 are the caller's): the
    ''' cascade's bits (MaterialFileTypeBits), the other bytes it copies (em\af90b.txt; MaterialLib Deserialize order), the decal pair, and
    ''' the struct bytes the v2 reader never writes, which keep the ctor value 0 (0x14216A4E0). The only copy: EngineState (the render)
    ''' calls it; FO4UnifiedMaterial_Class's shader type calls its cascade part.</summary>
    Friend Function MaterialFileBits(f As ULong, mb As FO4UnifiedMaterial_Class) As ULong
        f = MaterialFileTypeBits(f, mb)
        f = SetBit(f, 12, mb.ModelSpaceNormals)         ' +0x90
        f = SetBit(f, 15, mb.Refraction)                ' +0xBB
        f = SetBit(f, 16, mb.RefractionFalloff)         ' +0xC0
        f = SetBit(f, 31, mb.ZBufferTest)               ' +0xBA
        f = SetBit(f, 32, mb.ZBufferWrite)              ' +0xB9
        f = SetBit(f, 20, mb.HideSecret)                ' +0x93
        f = SetBit(f, 35, mb.DecalNoFade)               ' +0x94
        f = SetBit(f, 61, mb.Tree)                      ' +0x9A
        f = SetBit(f, 4, mb.GrayscaleToPaletteColor)    ' +0x1BC
        f = SetBit(f, 53, mb.AnisoLighting)             ' +0xB8
        f = SetBit(f, 9, mb.CastShadows)                ' +0x9E
        f = SetBit(f, 19, mb.DissolveFade)              ' +0xA0
        f = SetBit(f, 36, mb.TwoSided)                  ' +0x99
        f = SetBit(f, 0, mb.SpecularEnabled)            ' +0x8
        f = SetBit(f, 29, mb.ExternalEmittance)         ' +0x92
        f = SetBit(f, 25, mb.Tessellate)                ' +0xA6
        f = SetBit(f, 54, mb.SkewSpecularAlpha)         ' +0xA5
        ' +0x91 Decal -> bits 26 and 27 only when ApplyMaterialData's 3rd argument is 0 (0x14216B12A..0x14216B156: the
        ' 5th argument of 0x14216AF90 = r15b = ApplyMaterialData's r8b, 0x1421715FC / 0x142171671); a material swap or a
        ' LooksMenu overlay keeps the NIF's decal bits.
        If mb.EngineAppliesDecalBits() Then
            f = SetBit(f, 26, mb.Decal)
            f = SetBit(f, 27, mb.Decal)
        End If
        For Each b In BitsQueElLectorNoEscribe
            f = SetBit(f, b, False)
        Next
        Return f
    End Function

    ''' <summary>The flags GetRenderPasses reads and the material the G-buffer constants read (Fo4EngineMaterial).
    ''' <paramref name="nifFlags"/> = F4SPF1 | F4SPF2 &lt;&lt; 32 of the NIF's block as loaded (<paramref name="nifBlock"/>). Without a
    ''' material file the material in memory owns the bits it reads 1:1 (InlineMaterialBits) and every field (FromInlineMaterial).</summary>
    ''' <summary>The flags of the property after its material is applied and before the slot-42 fixer (EngineState's first part, its one copy): with a material
    ''' file the applicator's (MaterialFileBits; bit 1 the skin instance [geom+0x140], 0x14216B001..009 / 0x14216B05E; bit 37 the vertex colour offset,
    ''' 0x14216B012..021 / 0x14216B070), else the material in memory's own bits (InlineMaterialBits). What the fixer's SetAppCulled calls read
    ''' (Slot42HidesGeometry; NifSceneVisibility.Fo4BindHides) without building the engine material.</summary>
    Friend Function AppliedFlags(nifFlags As ULong, mb As FO4UnifiedMaterial_Class, hasSkin As Boolean, vertexDesc As ULong) As ULong
        Dim f = nifFlags
        If mb.ArchivoFo4Aplicado() Then
            f = MaterialFileBits(f, mb)
            f = SetBit(f, 1, hasSkin)
            f = SetBit(f, 37, ColorOffset(vertexDesc) <> 0UI)
        Else
            For Each b In InlineMaterialBits(mb) : f = SetBit(f, b.Bitn, b.Value) : Next
        End If
        Return f
    End Function

    Friend Function EngineState(nifFlags As ULong, mb As FO4UnifiedMaterial_Class, hasSkin As Boolean, vertexDesc As ULong,
                                nifBlock As NiflySharp.Blocks.BSLightingShaderProperty) As (Flags As ULong, Material As Fo4EngineLightingMaterial)
        Dim f = AppliedFlags(nifFlags, mb, hasSkin, vertexDesc)
        Dim m As Fo4EngineLightingMaterial
        If mb.ArchivoFo4Aplicado() Then
            m = Fo4EngineMaterial.FromMaterialFile(mb, f)       ' 0x14216B610, after the flags (0x14217168F)
        Else
            m = Fo4EngineMaterial.FromInlineMaterial(mb, f, nifBlock)
        End If
        ' rev-43 b (user decision): a FaceGen part of the NPC Manager preview draws with the wetness the bake writes.
        If mb.WetnessIsBaked() Then
            Dim w = mb.EngineWetness()
            m.Wetness = {w.SpecScale, w.SpecPowerScale, w.SpecMinvar, w.EnvMapScale, w.FresnelPower, w.Metalness}
        End If
        ' Slot-42 fixer 0x1421793F0 (every shape; dump_fixer_1421793F0.txt), in its order.
        f = SetBit(f, 37, ColorOffset(vertexDesc) <> 0UI)
        Fo4EngineMaterial.FixMaterial(m, f)                                                   ' 0x1421794FD..0x142179516
        If Bit(f, 61) AndAlso Not Bit(f, 37) Then f = SetBit(f, 61, False)                   ' 0x142179524..0x14217954F
        If Bit(f, 17) AndAlso Not hasSkin Then f = SetBit(f, 17, False)                       ' 0x142179558..0x142179575
        If Bit(f, 0) AndAlso Fo4EngineMaterial.SpecularIsZero(m) Then f = SetBit(f, 0, False) ' 0x14217957E..0x1421795D7
        If Bit(f, 38) AndAlso Bit(f, 7) Then f = SetBit(f, 38, False)                         ' 0x1421795E0..0x142179605
        f = SetBit(f, 40, False)                                                              ' 0x142179669..0x142179687
        Return (f, m)
    End Function

#If DEBUG Then
    ''' <summary>GATE ONLY (no UI): ShadowGate --fo4-gbuffer-scenes (10 z0). True leaves the alpha branch (0x14217A147) out of Technique,
    ''' so a lighting shape of drawn alpha 0 reaches the G-buffer with AdditionalAlphaMaskRef.z = 0 - a state the engine reaches only
    ''' for a decal through t130 (group 0/7) - to trace the record's dither at z = 0 (hallazgos v2-N2).</summary>
    Friend GateIgnoreAlphaBranch As Boolean = False
#End If

    ''' <summary>GetRenderPasses 0x14217A050, deferred constructor. <paramref name="alphaFlags"/> = the NiAlphaProperty flags after
    ''' the BGSM alpha law (0x1421718BD..9EE; the app's ResolveEngineAlpha), Nothing without the property. <paramref name="bted"/> =
    ''' the geometry carries the "BTED" extra data (0x142507510). The preview's runtime state (notas 1.1): fade 1, prop+0x64 = 1,
    ''' no effectData, clip-volume global [0x143E5E118] = 0, no LOD copy, not first person, never instanced (ENV 12.1).
    ''' Returns Nothing when the shape has no G-buffer pass, with the reason in <paramref name="noPass"/> (Fo4RenderPassLaw.Fo4NoPass:
    ''' the branch that returned; None with a technique).</summary>
    Friend Function Technique(f As ULong, hasSkin As Boolean, vertexDesc As ULong, alphaFlags As Integer?, matAlpha As Single, bted As Boolean,
                              ByRef group As Integer, Optional ByRef noPass As Fo4RenderPassLaw.Fo4NoPass = Fo4RenderPassLaw.Fo4NoPass.None) As UInteger?
        noPass = Fo4RenderPassLaw.Fo4NoPass.None
        Dim decal = (f And &HC000000UL) <> 0UL
        ' 0x14217A13E call [rax+0x198] (material +0x80) / 0x14217A144 ucomiss / 0x14217A147 je 0x14217A227 -> 0x14217A22A and r12d,
        ' 0xC000000 / jne: alpha 0 or NaN without decal bits clears the list (0x14217A237), BEFORE the blend and refraction branches
        ' below. matAlpha is the alpha the preview draws (MaterialData.PreviewAlpha): the raw one - no technique, as in the game - or,
        ' in a view that draws for editing, the shown one (C2 v3 L1c / L5).
        Dim ramaDeAlfa = True
#If DEBUG Then
        If GateIgnoreAlphaBranch Then ramaDeAlfa = False
#End If
        If ramaDeAlfa AndAlso Fo4RenderPassLaw.LightingAlphaSkipsPasses(False, matAlpha, decal) Then
            noPass = Fo4RenderPassLaw.Fo4NoPass.LightingAlphaZero
            Return Nothing
        End If
        Dim blend = alphaFlags.HasValue AndAlso (alphaFlags.Value And 1) <> 0
        ' 0x14217A16A..0x14217A184 (RE_FO4_PASS_GROUPS_DEPTH 8.1), measured in the running game (AUDIT row F-BD: empty pass list,
        ' never drawn); the shape is listed in the frame's notice.
        If blend AndAlso Not decal Then
            noPass = Fo4RenderPassLaw.Fo4NoPass.LightingBlendWithoutDecal
            Return Nothing
        End If
        If (f And &H8004UL) <> 0UL Then                                                   ' refraction: 0x14217A566..0x14217A668
            noPass = Fo4RenderPassLaw.Fo4NoPass.RefractionOnly
            Return Nothing
        End If
        Dim a = matAlpha
        If Not alphaFlags.HasValue AndAlso a >= 1.0F Then a = 1.0F                        ' 0x14217A457..0x14217A473
        Dim tAlpha = a < 1.0F                                                             ' 0x14217A485..0x14217A489
        Dim t52 = False, t130 = False                                                     ' [rsp+0x52] / [rsp+0x130], 0x14217A50C..0x14217A55E
        If tAlpha OrElse blend Then
            t52 = True
            If alphaFlags.HasValue Then
                If (alphaFlags.Value And &H1E) = 0 Then
                    t130 = True
                ElseIf (alphaFlags.Value And &H1E0) = 0 Then
                    t130 = True
                End If
            End If
        End If
        Dim t As UInteger = If(Bit(f, 12), &H2000UI Or TechTexture, &H18UI Or TechTexture)   ' 0x14217A721..0x14217A748 (0x2002 / 0x1A)
        If Bit(f, 1) Then t = t Or 4UI                                                    ' 0x14217A74B..0x14217A75F
        If Bit(f, 37) Then t = t Or 1UI                                                   ' 0x14217A762..0x14217A772
        If Bit(f, 14) Then t = t Or &H20UI                                                ' 0x14217A775..0x14217A788
        If Bit(f, 46) Then t = t Or (1UI << 25)                                           ' 0x14217A78B..0x14217A7AB
        If Bit(f, 33) Then t = t Or (1UI << 9)                                            ' 0x14217A7AE..0x14217A7C2
        ' bit 29: (F AND 0x600000000) and [0x143E5E118] <> 0: the preview's global is 0.
        If Bit(f, 1) AndAlso bted Then t = t Or (1UI << 30)                               ' 0x14217A802..0x14217A81B
        If Bit(f, 61) Then t = t Or (1UI << 10)                                           ' 0x14217A820..0x14217A841
        If alphaFlags.HasValue AndAlso ((alphaFlags.Value >> 9) And 1) <> 0 Then t = t Or (1UI << 8)   ' 0x14217A83A..0x14217A858
        If Bit(f, 38) Then t = t Or TechGlowMap                                           ' 0x14217A85C..0x14217A878
        If Bit(f, 55) Then t = t Or (1UI << 16)                                           ' 0x14217A87B..0x14217A894
        If Bit(f, 60) Then t = t Or (1UI << 23)                                           ' 0x14217A897..0x14217A8B0
        If Bit(f, 28) Then t = t Or (1UI << 12)                                           ' 0x14217A8B3..0x14217A8C3
        If Bit(f, 10) AndAlso (vertexDesc And &H4010000000000000UL) <> 0UL Then t = t Or TechFace Or TechEye   ' 0x14217A8CA..0x14217A8E8
        If Bit(f, 18) Then t = t Or (1UI << 17)                                           ' 0x14217A8EF..0x14217A90E
        If Bit(f, 21) Then t = t Or (1UI << 18)                                           ' 0x14217A912..0x14217A923
        If Bit(f, 54) Then t = t Or &H10800UI                                             ' 0x14217A926..0x14217A941
        If (f And &H800002000000UL) = &H800002000000UL Then t = t Or &H280040UI           ' 0x14217A944..0x14217A955
        If Bit(f, 40) Then t = t Or &H400040UI                                            ' 0x14217A958..0x14217A973
        ' bit 7: property RTTI 0x143E5F270 (grass), never a BSLightingShaderProperty.
        If (f And &H200410UL) = &H10UL Then t = t Or TechGradientRemap                    ' 0x14217A984..0x14217A997
        ' bit 24 from effectData: none; bits 27/28: geometry type <> 0xF and vfunc[0x1F8] null (ENV 12.1).
        If decal Then                                                                     ' 0x14217A9F6..0x14217AA37
            If Not t130 OrElse Bit(f, 49) Then
                If Not t52 AndAlso Not (1.0F > a) Then
                    group = 2
                Else
                    group = 3 : t = t Or (1UI << 15)
                End If
            Else
                group = If(Bit(f, 33), 7, 0)
            End If
        Else
            group = If(Bit(f, 33), 7, 0)                                                   ' 0x14217AA39..0x14217AA56
        End If
        If 1.0F > a AndAlso group <> 3 Then t = t Or (1UI << 24)                          ' 0x14217AA5A..0x14217AA67
        Return t
    End Function

    ''' <summary>id of the PS = technique AND 0xFFFFEFE7 (0x142203591 -> 0x142273C10: drops bits 3, 4 and 12).</summary>
    Friend Function PixelShaderId(technique As UInteger) As UInteger
        Return technique And &HFFFFEFE7UI
    End Function

    ''' <summary>id of the VS (0x142273B80): technique AND 0xFFFE27FF when bits 11 and 16 are both set, else AND 0xFFFF2FFF.</summary>
    Friend Function VertexShaderId(technique As UInteger) As UInteger
        Return technique And If((technique And &H10800UI) = &H10800UI, &HFFFE27FFUI, &HFFFF2FFFUI)
    End Function

    ''' <summary>The engine draws the technique: its PS and its VS are in the shader cache (BeginTechnique 0x142231AE0 looks both up
    ''' and fails when one is missing, 0x142231C45..0x142231C56 -> 0x142231CF6; SetupTechnique then aborts the draw, 0x1422035B3).</summary>
    Friend Function HasEnginePrograms(technique As UInteger) As Boolean
        Return MissingEnginePrograms(technique) Is Nothing
    End Function

    ''' <summary>The programs of the technique that are NOT in the shader cache (the source's closed lists: Fo4GBufferSource.Records,
    ''' the 470 b09 PS; Fo4GBufferSource.VertexShaderIds, the 315 b09 VS), named for the frame's notice ("pixel shader 0x..." and / or
    ''' "vertex shader 0x..."); Nothing when both are there.</summary>
    Friend Function MissingEnginePrograms(technique As UInteger) As String
        Dim ps = PixelShaderId(technique), vs = VertexShaderId(technique)
        Dim psIn = Fo4GBufferSource.Records.ContainsKey(ps)
        Dim vsIn = Fo4GBufferSource.VertexShaderIds.Contains(vs)
        If psIn AndAlso vsIn Then Return Nothing
        If Not psIn AndAlso Not vsIn Then Return $"pixel shader 0x{ps:X8} and vertex shader 0x{vs:X8}"
        Return If(psIn, $"vertex shader 0x{vs:X8}", $"pixel shader 0x{ps:X8}")
    End Function

    ''' <summary>Item 2b: what BSDFPrePassShader 0x142207C80 reads to build a G-buffer pass's cached draw packet (HasDrawPacket):
    ''' the pass's geometry, technique and group, and its property's state at registration (Tools/re-docs/
    ''' RE_FO4_TECHNIQUE_BUCKET_ORDER_2026-10-19 1.3).</summary>
    Friend Structure DrawPacketInputs
        ''' <summary>byte [geom+0x158] (0x142207CDE) of a geometry the culling registered: 3 BSTriShape (0x1416D9F93), 4 BSDynamicTriShape
        ''' (0x1416E4CCE), 5 BSMeshLODTriShape (0x1422433AC), 8 BSSubIndexTriShape (0x1417E6182) (MaterialData.Fo4GeometryType). The
        ''' NiGeometry family never gets here: its culling registers no pass (NifSceneVisibility, r19b-02).</summary>
        Public GeometryType As Integer
        ''' <summary>The pass's technique [pass+0x48] (Technique).</summary>
        Public Technique As UInteger
        ''' <summary>The pass's group [pass+0x4C] (Technique's group).</summary>
        Public Group As Integer
        ''' <summary>The property's flags [prop+0x30] (MaterialData.Fo4Flags: applicator and slot-42 fixer).</summary>
        Public Flags As ULong
        ''' <summary>[[geom+0x138]+0x18] &lt;&gt; 0: the BSLightingShaderProperty has a controller (NiObjectNET +0x18).</summary>
        Public PropertyController As Boolean
        ''' <summary>The geometry's NiAlphaProperty ([[pass+0x18]+0x130], 0x14221D620) exists and has a controller ([+0x18]).</summary>
        Public AlphaPropertyController As Boolean
        ''' <summary>The material's ([prop+0x58]) UV offset +0xC / +0x10 and scale +0x1C / +0x20 of copy i = [0x143E5E0B4] (the two
        ''' copies are equal after load: NIF 0x1421686C6..6FC, BGSM 0x14216BA90..BAE0; a controller writes them only on a property
        ''' that already has one).</summary>
        Public UvOffset As OpenTK.Mathematics.Vector2
        Public UvScale As OpenTK.Mathematics.Vector2
    End Structure

    ''' <summary>Item 2b: does BSDFPrePassShader 0x142207C80 build this G-buffer pass's cached draw packet [pass+0] (its only caller,
    ''' BSLightingShaderProperty::GetRenderPasses 0x14217AAA7, calls it in the world accumulator, byte [acc+0xB0] = 0; the preview draws
    ''' no first person, whose accumulator 0x1421F03B5 sets 1)? Every exit without one goes to 0x142208CEC (Tools/re-docs/
    ''' RE_FO4_TECHNIQUE_BUCKET_ORDER_2026-10-19 1.3). The packet decides the pass's place inside its technique
    ''' (PreviewModel.Fo4TechniqueBucketKeys). No BSEffectShaderProperty pass has one (1.2: no effect path calls a packet constructor).</summary>
    Friend Function HasDrawPacket(p As DrawPacketInputs) As Boolean
        Dim t = p.Technique
#If DEBUG Then
        ' Item 2b oracles' directed mutants (Fo4GBufferConstants.GateMutantOn, the one switch): one condition of 0x142207C80 dropped.
        If Fo4GBufferConstants.GateMutantOn("pkt-geomtype-ignored") Then p.GeometryType = 3
        If Fo4GBufferConstants.GateMutantOn("pkt-propctl-ignored") Then p.PropertyController = False
        If Fo4GBufferConstants.GateMutantOn("pkt-alphactl-ignored") Then p.AlphaPropertyController = False
        If Fo4GBufferConstants.GateMutantOn("pkt-uv-ignored") Then p.UvOffset = OpenTK.Mathematics.Vector2.Zero : p.UvScale = OpenTK.Mathematics.Vector2.One
        Dim uvAlways = Fo4GBufferConstants.GateMutantOn("pkt-uv-always")
        Dim programsIgnored = Fo4GBufferConstants.GateMutantOn("pkt-programs-ignored")
#Else
        Const uvAlways As Boolean = False, programsIgnored As Boolean = False
#End If
        Select Case p.GeometryType
            Case 3, 4, 5, 8                                                               ' 0x142207CDE..CF4
            Case Else : Return False
        End Select
        If (t And &H580000UI) <> 0UI Then Return False                                    ' 0x142207D09
        If (t And (1UI << 30)) <> 0UI Then Return False                                   ' 0x142207D15
        If p.Group = &HA Then Return False                                                ' 0x142207D1F
        If p.PropertyController Then Return False                                         ' 0x142207D2A
        If p.AlphaPropertyController Then Return False                                    ' 0x142207D35..D3F
        If (t And (1UI << 24)) <> 0UI Then Return False                                   ' 0x142207D45
        If Not Bit(p.Flags, 22) OrElse Bit(p.Flags, 49) Then Return False                ' 0x142207D4F..D6C
        If (t And &H20UI) <> 0UI Then Return False                                        ' 0x142207D72
        ' VS 0x142273B80 in the shader's table [+0xC0] and PS 0x142273C10 in [+0x150] (0x142207DAE..EAD): the tables BeginTechnique
        ' looks up (0x142231AF7 / 0x142231BF4) - HasEnginePrograms, the source's closed lists.
        If Not programsIgnored AndAlso Not HasEnginePrograms(t) Then Return False
        If (t And &H22UI) = 2UI OrElse uvAlways Then                                      ' 0x142207EC2..ED7
            ' ucomiss / jne: an unordered compare (NaN) sets ZF and passes as equal (0x142207EE3..F0D; 1.0 = [0x142929458]).
            If Not (UcomissEqual(p.UvOffset.X, 0.0F) AndAlso UcomissEqual(p.UvOffset.Y, 0.0F) AndAlso
                    UcomissEqual(p.UvScale.X, 1.0F) AndAlso UcomissEqual(p.UvScale.Y, 1.0F)) Then Return False
        End If
        Return True
    End Function

    ''' <summary>`ucomiss c, v` followed by `jne`: not taken when v = c or the compare is unordered (v NaN; c is never NaN here).</summary>
    Private Function UcomissEqual(v As Single, c As Single) As Boolean
        Return v = c OrElse Single.IsNaN(v)
    End Function

    ''' <summary>id of the HS and of the DS (0x142273BB0 / 0x142273BE0, same body): AND 0xFFFEF7FF when bits 11 and 16 are both set,
    ''' else the technique; 0 when bits 19 and 20 are clear (0x142273BC8..BD2).</summary>
    Friend Function HullShaderId(technique As UInteger) As UInteger
        Dim a = If((technique And &H10800UI) = &H10800UI, technique And &HFFFEF7FFUI, technique)
        Return If((a And &H180000UI) = 0UI, 0UI, a)
    End Function
End Module

''' <summary>A G-buffer technique (GetRenderPasses 0x14217A050). Its own type (revisor-25): a PS id (Fo4PsId) does not convert to it,
''' so no caller derives the four program ids from a PS id.</summary>
Friend Structure Fo4Technique
    Friend ReadOnly Value As UInteger
    Friend Sub New(value As UInteger)
        Me.Value = value
    End Sub
    ''' <summary>SetupTechnique's four ids (0x142203573..0x1422035A5).</summary>
    Friend Function Key() As (Vs As UInteger, Hs As UInteger, Ds As UInteger, Ps As UInteger)
        Dim h = Fo4GBufferTechnique.HullShaderId(Value)
        Return (Fo4GBufferTechnique.VertexShaderId(Value), h, h, Fo4GBufferTechnique.PixelShaderId(Value))
    End Function
End Structure

''' <summary>A G-buffer PS id (technique AND 0xFFFFEFE7): the key of Fo4GBufferSource.Records.</summary>
Friend Structure Fo4PsId
    Friend ReadOnly Value As UInteger
    Friend Sub New(value As UInteger)
        Me.Value = value
    End Sub
End Structure

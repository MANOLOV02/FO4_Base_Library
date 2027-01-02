''' <summary>HOW EACH GAME SAMPLES EACH MATERIAL TEXTURE: address mode (the material's clamp mode, or a fixed one) and filter, per
''' slot, per shader, per game (gate ParityGate `sampler-law`). Tools/re-docs/RE_TEXTURE_ADDRESS_MODES_2026-10-03.md.
''' <para>ADDR is the material clamp value 0..3 used directly (no remap): 0 clamp/clamp, 1 U clamp V wrap, 2 U wrap V clamp,
''' 3 wrap/wrap. FILT: 0 point (one mip), 1 bilinear of one mip (SSE mip 0; FO4 MinLOD = MaxLOD = the texture's LOD byte, 0),
''' 2 trilinear, 3 anisotropic 16 (SSE hard-coded; FO4 iMaxAnisotropy:Display default 16). A slot the shader binds without
''' writing FILT inherits the last value of that slot in the frame (reset to 3 each frame: SSE 0x141007B70, FO4 0x141816080).</para>
''' <para>Where the clamp comes from: lighting = mat+0x70, effect = SSE mat+0x80 / FO4 mat+0xB4. NIF: BSLightingShaderProperty
''' Texture Clamp Mode (SSE 0x1415241D0, FO4 0x1421CE880), BSEffectShaderProperty byte 0 of its clamp field (SSE 0x14152951B,
''' FO4 0x142176F30). FO4 material files override it with bTileU * 2 + bTileV (lighting 0x14216B5A0, effect 0x14216BB10). SSE has
''' no material-file reader.</para></summary>
Friend Module SamplerLaw

    ''' <summary>The texture units the app binds material textures to (Render.vb ApplyMaterial).</summary>
    Friend Enum AppUnit
        Diffuse = 0
        Normal = 1
        Cube = 2
        EnvMask = 3
        Specular = 4
        Greyscale = 5
        Glow = 6
        Lightmask = 7
        Detail = 8
        Height = 11
        InnerLayer = 12
        ''' <summary>The edit views (Shader_Class_EditView, both games): the z-prepass's t0 for the prepass's cut (ola 7f round 2, p7f-03;
        ''' Render ApplyEditViewDepthCut) - its own unit, so its sampler (UtilityDiffuse) does not replace the colour slot 0's.</summary>
        EditViewPrepassT0 = 13
        ''' <summary>Skyrim SE's debug views (Shader_Class_EditView, U5 of Ola SSE S2): the z-prepass's t7 of an effect - its palette, the utility
        ''' PS 11465 / 11466's - for the prepass's cut (Render ApplySseEditViewDepthCut), at its own unit.</summary>
        EditViewPrepassT7 = 14
        ''' <summary>Skyrim SE's utility PS t1 (the refraction normals' records, layout(binding = 1) of SseUtlPs_rec11290; Ola SSE S3 F2.4): a g7
        ''' draw binds each texture at its engine slot.</summary>
        UtilityRefractionT1 = 1
    End Enum

    Friend Const FiltInherit As Integer = -1

    Friend Structure SlotSampler
        Public Unit As AppUnit
        ''' <summary>The engine's PS slot (t0..t15): the slot whose filter is inherited / written.</summary>
        Public EngineSlot As Integer
        Public Addr As Integer
        Public Filt As Integer
        ''' <summary>MinLOD = MaxLOD for FILT 0 / 1 (the single mip sampled); FO4 effect env cube: EnvMapMinLOD.</summary>
        Public Lod As Single
    End Structure

    Friend Structure SamplerInputs
        Public IsSse As Boolean
        Public IsEffect As Boolean
        ''' <summary>The material's clamp value 0..3 (lighting mat+0x70 / effect mat+0x80 or +0xB4).</summary>
        Public Clamp As Integer
        ''' <summary>SSE: the FaceGen technique (tint t3, detail t4, subsurface t12 with FILT 3).</summary>
        Public Facegen As Boolean
        ''' <summary>FO4 effect env cube: the material's Env Map Min LOD byte (+0xB6).</summary>
        Public EnvMapMinLod As Integer
        ''' <summary>SSE lighting technique type (SseRenderPassLaw.LitTechniqueType): 3 Parallax binds t3, 11 MultiLayerParallax t8; -1 none.</summary>
        Public LitType As Integer
    End Structure

    Friend Function Slots(s As SamplerInputs) As List(Of SlotSampler)
        Dim r As New List(Of SlotSampler)
        Dim add = Sub(u As AppUnit, slot As Integer, addr As Integer, filt As Integer, lod As Single)
                      r.Add(New SlotSampler With {.Unit = u, .EngineSlot = slot, .Addr = addr, .Filt = filt, .Lod = lod})
                  End Sub
        Dim m = s.Clamp And 3
        If s.IsSse Then
            If s.IsEffect Then
                ' BSEffectShader 0x141556840 / 0x141556C40 / 0x141557090: t0 source (mat+0x80) / aniso; t4 palette 0 / bilinear mip 0.
                add(AppUnit.Diffuse, 0, m, 3, 0)
                add(AppUnit.Greyscale, 4, 0, 1, 0)
            Else
                ' BSLightingShader 0x141547D20 / 0x141548820 / 0x141549550.
                add(AppUnit.Diffuse, 0, m, 3, 0)
                add(AppUnit.Normal, 1, m, 3, 0)
                add(AppUnit.Specular, 2, m, 3, 0)
                add(AppUnit.Cube, 4, m, 3, 0)
                add(AppUnit.EnvMask, 5, m, 3, 0)
                ' glow t6; the FaceGen tint the app binds on the same unit is t3: both mat / aniso.
                add(AppUnit.Glow, If(s.Facegen, 3, 6), m, 3, 0)
                ' rim / soft / subsurface t12: FaceGen writes aniso, otherwise the slot keeps the frame's last filter.
                add(AppUnit.Lightmask, 12, m, If(s.Facegen, 3, FiltInherit), 0)
                add(AppUnit.Detail, 4, m, 3, 0)
                ' Parallax t3 height / MultiLayerParallax t8 inner layer: mat / aniso (0x141548A07, 0x141547F0A..F24; 0x141548EF5, 0x141547F8D..FE0).
                If s.LitType = 3 Then add(AppUnit.Height, 3, m, 3, 0)
                If s.LitType = 11 Then add(AppUnit.InnerLayer, 8, m, 3, 0)
            End If
        ElseIf s.IsEffect Then
            ' BSEffectShader 0x1422250D0 / 0x142225650: t0 base (mat+0xB4) / aniso; t4 palette 0 / one mip; t5 env cube 0 / one mip at
            ' max(texture LOD, EnvMapMinLOD); t7 env mask 3 / one mip (ENVMAP); t1 normal 3 / one mip (ENVMAP).
            add(AppUnit.Diffuse, 0, m, 3, 0)
            add(AppUnit.Greyscale, 4, 0, 1, 0)
            add(AppUnit.Cube, 5, 0, 1, Math.Max(0, s.EnvMapMinLod))
            add(AppUnit.EnvMask, 7, 3, 1, 0)
            add(AppUnit.Normal, 1, 3, 1, 0)
        Else
            ' FO4 world lighting = the G-buffer pass BSDFPrePassShader 0x142203560 / 0x142204140 / 0x142205540: t0 / t1 / t2 mat / aniso;
            ' t5 palette 0 / one mip; t3 glow 3 / one mip. The env cube is sampled by BSDFCompositeShader from the EnvMapArray at t8,
            ' ADDR 0 / FILT 3 (0x1422172EB..2FB, 0x142217321..331). The env mask texture is bound by neither pass (RE 6.4): no slot.
            add(AppUnit.Diffuse, 0, m, 3, 0)
            add(AppUnit.Normal, 1, m, 3, 0)
            add(AppUnit.Specular, 2, m, 3, 0)
            add(AppUnit.Greyscale, 5, 0, 1, 0)
            add(AppUnit.Glow, 3, 3, 1, 0)
            add(AppUnit.Cube, 8, 0, 3, 0)
        End If
        Return r
    End Function

    ''' <summary>BSEffectShader's MEMBRANE (0x141556C60..D45, 0x141558160): t0 the fill, wrapped, with the filter the slot keeps; t4 the palette (bits 19 / 20) 0 / bilinear mip 0; t1 the shape's normal when it is
    ''' in model space (bit 4 off) and t2 its diffuse for the alpha test (bit 23), both wrapped / aniso.</summary>
    Friend Function MembraneSlots(technique As UInteger) As List(Of SlotSampler)
        Dim r As New List(Of SlotSampler) From {New SlotSampler With {.Unit = AppUnit.Diffuse, .EngineSlot = 0, .Addr = 3, .Filt = FiltInherit}}
        If (technique And &H180000UI) <> 0UI Then r.Add(New SlotSampler With {.Unit = AppUnit.Greyscale, .EngineSlot = 4, .Addr = 0, .Filt = 1})
        If (technique And &H10UI) = 0UI Then r.Add(New SlotSampler With {.Unit = AppUnit.Normal, .EngineSlot = 1, .Addr = 3, .Filt = 3})
        If (technique And &H800000UI) <> 0UI Then r.Add(New SlotSampler With {.Unit = AppUnit.Diffuse, .EngineSlot = 2, .Addr = 3, .Filt = 3})
        Return r
    End Function

    ''' <summary>Skyrim SE's lighting draw over its own slots (DrawSseEngineLit: unit = EngineSlot): the slots Slots lists for the technique's type - t4 is the facegen detail or the cube, t3 the tint or the
    ''' height, never both - and t9 (the back light): SetupMaterial 0x141549232..25B writes its texture and the material's address, no writer of its filter (the slot keeps the frame's last). t14 and t11: the frame's (MaskSlot).</summary>
    Friend Function SseLitSlots(s As SamplerInputs) As List(Of SlotSampler)
        Dim r = Slots(s)
        r.RemoveAll(Function(x) x.Unit = If(s.Facegen, AppUnit.Cube, AppUnit.Detail))
        r.Add(New SlotSampler With {.Unit = AppUnit.Specular, .EngineSlot = 9, .Addr = s.Clamp And 3, .Filt = FiltInherit, .Lod = 0})
        Return r
    End Function

    ''' <summary>The class feature of BSLightingShaderMaterialLODLandscape (0xF0 bytes, ctor 0x1421D24F0): the factory 0x1421CEB20 builds it
    ''' for the block's Shader Type 9 and 18 (table 0x1421CEE7C; Fo4EngineMaterial.InlineFeature); a material file never does (0x14216B610's
    ''' cascade, Fo4EngineMaterial.CascadaDelFactory).</summary>
    Friend Const Fo4LodLandscapeFeature As Integer = &H12

    ''' <summary>One texture of a Fallout 4 LOD_LANDSCAPE bind: the slot's sampler (EngineSlot = its unit) and the engine texture it holds.</summary>
    Friend Structure Fo4LodLandscapeBind
        Public Sampler As SlotSampler
        Public Texture As EngineDefaultTextureLaw.EngineTexture
    End Structure

    ''' <summary>FALLOUT 4'S G-BUFFER LOD_LANDSCAPE BINDS (BSDFPrePassShader::SetupMaterial 0x142204D0B..EA6, technique bit 9 = the
    ''' property's flag 33, F4SPF2 bit 1 LOD_Landscape of the NIF, which no material file sets: fo4_suelta_re.md 7.1): t13 = [mat+0xD0],
    ''' t15 = [mat+0xD8], each its renderer texture [+0x38] or the NULL SRV when the pointer or that texture is null (0x142204D24..D3D,
    ''' 0x142204DD5..DEE); ADDR 3 on both (+0x394 0x142204DB7..DC7, +0x39C 0x142204E5D..E6D), FILT 3 on t15 (+0x3DC 0x142204E96..EA6); no
    ''' write of t13's filter (+0x3D4) there: t13 inherits the slot's last (<see cref="FiltInherit"/>). Only
    ''' BSLightingShaderMaterialLODLandscape has those members: its ctor puts DefaultTexture_NormalMap in +0xD0 (0x1421D2552..2570 from
    ''' [0x143D872A8] = [0x143D871A0]+0x108, created 1x1 R8G8B8A8_UNORM 0xFFFF8080 at 0x14182CABB..CB5B: EngineTexture.Fo4NormalMap) and 0 in
    ''' +0xD8 (0x1421D2579: EngineTexture.SrvNull); a file's material keeps them (only the terrain LOD loader 0x1407D12E9..132B writes Noise /
    ''' DetailNormals there). Returns: no bind without bit 9 (empty); the two binds on that class; Nothing on any other class - its +0xD0 /
    ''' +0xD8 are not textures (past the object or other fields, fo4_suelta_re.md 7.2) and the app binds neither, with its notice (user
    ''' decision D-S5-5, 15-nov-2026: "No atarlas y avisar"; FrameNoticeId.Fo4LodLandscapeOutsideMaterial).</summary>
    Friend Function Fo4LodLandscapeSlots(technique As UInteger, materialFeature As Integer) As Fo4LodLandscapeBind()
        If (technique And (1UI << 9)) = 0UI Then Return Array.Empty(Of Fo4LodLandscapeBind)()
#If DEBUG Then
        ' ParityGate sampler-law [lodland]: D-S5-5 ignored, the two binds on any class.
        If Fo4GBufferConstants.GateMutantOn("lodland-any-class") Then materialFeature = Fo4LodLandscapeFeature
#End If
        If materialFeature <> Fo4LodLandscapeFeature Then Return Nothing
        Dim r As New List(Of Fo4LodLandscapeBind) From {
            New Fo4LodLandscapeBind With {.Texture = EngineDefaultTextureLaw.EngineTexture.Fo4NormalMap,
                                          .Sampler = New SlotSampler With {.Unit = AppUnit.Diffuse, .EngineSlot = 13, .Addr = 3, .Filt = FiltInherit, .Lod = 0}},
            New Fo4LodLandscapeBind With {.Texture = EngineDefaultTextureLaw.EngineTexture.SrvNull,
                                          .Sampler = New SlotSampler With {.Unit = AppUnit.Diffuse, .EngineSlot = 15, .Addr = 3, .Filt = 3, .Lod = 0}}}
#If DEBUG Then
        ' ShadowGate --draw-order [unit-binds] and ParityGate sampler-law: t15's bind dropped (the app before S5 F6.2).
        If Fo4GBufferConstants.GateMutantOn("unit-binds-t15-unbound") Then r.RemoveAll(Function(b) b.Sampler.EngineSlot = 15)
#End If
        Return r.ToArray()
    End Function

    ''' <summary>t14, the mask of the colour pass (SetupTechnique 0x1415486F0..746): address 0, filter = iShadowMaskQuarter != 4 (cl, setne 0x141548731; Setting 0x1420D7300, .data 4, SseImageSpaceLaw.ShadowMaskQuarterExeDefault): 0, point.</summary>
    Friend ReadOnly MaskSlot As New SlotSampler With {.Unit = AppUnit.Diffuse, .EngineSlot = 14, .Addr = 0, .Filt = If(SseImageSpaceLaw.ShadowMaskQuarterExeDefault <> 4, 1, 0), .Lod = 0}

    ''' <summary>The utility draws' t0 (z-prepass alpha test, shadow maps, refraction normals): SSE lighting +0x70 / effect +0x80,
    ''' FILT 3 (0x141567010); FO4 always mat+0x48 with mat+0x70 - the shadow map's BSUtilityShader (0x142240F40) and the z-prepass's
    ''' own draw (0x141828FA3..90C: the entry's texture [mat+0x48], its sampler from the table 0x1438E25F0 of 0x141856390 at
    ''' address [mat+0x70], filter 3; RenderableMesh.DrawFo4EnginePrepass).</summary>
    Friend Function UtilityDiffuse(s As SamplerInputs) As SlotSampler
        Return New SlotSampler With {.Unit = AppUnit.Diffuse, .EngineSlot = 0, .Addr = s.Clamp And 3, .Filt = 3}
    End Function

    ''' <summary>Skyrim SE's utility t1 (BSUtilityShader::SetupMaterial 0x141567010, with technique bit 9 RENDER_NORMAL: 0x1415672A3..2C4): the
    ''' diffuse [material + 0x48] at slot 1, address [material + 0x70] (0x1415672CB..2DF), filter 3 (0x1415672E5..2FB). Ola SSE S3 F2.4.</summary>
    Friend Function UtilityRefraction(s As SamplerInputs) As SlotSampler
        Return New SlotSampler With {.Unit = AppUnit.UtilityRefractionT1, .EngineSlot = 1, .Addr = s.Clamp And 3, .Filt = 3}
    End Function
End Module

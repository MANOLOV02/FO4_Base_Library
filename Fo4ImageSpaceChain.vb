Imports OpenTK.Graphics.OpenGL4
Imports OpenTK.Mathematics

''' <summary>FALLOUT 4'S POST OF THE WORLD (ola 4; D:\WinTmp\rc\ola4\post\post.md 2): the ImageSpaceManager's effects the default chain
''' runs (0x1421FA200: range 0..13, then 15..21) with the exe's Settings and no IMAD, on the transcribed image-space programs
''' (Fo4ImageSpaceSource) - in order:
''' <list type="number">
''' <item>the engine's scene from the preview's (ImageSpaceAppSource.Fragment_Unpremultiply), turned to D3D rows (D-S4-5, S4 F4.5);</item>
''' <item>HDR (effect 3, ImageSpaceEffectHDR::Render 0x142209D70): HDRDownSample4 (i3706) of the scene into RT 0x46; the luminance
''' pyramid RGB2Lum (i3710) / 16Lum (i3708) to 1 x 1 - in the steady state of the PLAN's decision (the eye adaptation's reset form,
''' 0x14220A26B..274: the last level is 16Lum's, no 16LightAdapt) and over the actor's pixels (decision P3: two pyramids and their
''' ratio, ImageSpaceAppSource.Fragment_ActorMean); the bloom (effect 43, radius 7, BrightPassBlur15 i3768 then Blur15 i3736); the tonemap
''' HDRTonemapBlendCinematic (i3700);</item>
''' <item>ISRefraction (effect 5, i3658) when the frame drew refraction normals;</item>
''' <item>GammaCorrectLUT (effect 15, i3648) into the presentation target (RGBA8);</item>
''' <item>the preview's composite over the background (ImageSpaceAppSource.Fragment_Present), turned back to GL rows.</item>
''' </list>
''' Not run (declared): MotionBlur (effect 10: the identity with velocity 0, decision of the PLAN), TemporalAA (effect 18: decision
''' of the PLAN, P1), the eye adaptation's history (steady state). Every image-space pass draws the ImageSpaceManager's triangle
''' (ISM + 0x28: (-1, 1, 0) uv (0, 0), (-1, -3, 0) uv (0, 2), (3, 1, 0) uv (2, 0); 0x14218D4DD..5B6, chosen by 0x1421856EC..703)
''' under UPPER_LEFT: storage row r of each input maps to storage row r of each output, whatever the frame's row order - so the chain's
''' targets hold D3D rows, as the engine's (user decision D-S4-5 "Si, como el juego", 15-nov): the scene and the coverage are read turned
''' from the GL rows EndD3dRowsStage leaves, the refraction normals are turned back to D3D rows (FrameRowMirror.CopyMirrored), RT 0x1E
''' enters in its own D3D rows, and the display is written turned back to GL rows.</summary>
Friend NotInheritable Class Fo4ImageSpaceChain
    Inherits ImageSpaceChainBase
    ' ---- the image-space records the chain draws (Fo4DeferredPrograms.ImageSpaceProgram): named once, used by their passes and asked from
    ' the builder together before the chain runs (F9 r2 "Pedidos juntos": Records) ----
    Friend Const RecDownSample4 As UInteger = 3706UI      ' HDRDownSample4
    Friend Const RecRgb2Lum As UInteger = 3710UI          ' the pyramid's first level (RGB2Lum)
    Friend Const Rec16Lum As UInteger = 3708UI            ' the pyramid's next levels (16Lum)
    Friend Const RecBright As UInteger = 3768UI           ' the bloom's bright pass
    Friend Const RecBlur As UInteger = 3737UI             ' the bloom's blur
    Friend Const RecTonemap As UInteger = 3700UI          ' the HDR tonemap
    Friend Const RecRefraction As UInteger = 3658UI       ' ISRefraction (effect 5)
    Friend Const RecLut As UInteger = 3648UI              ' the LUT pass
    ''' <summary>The chain's closed list of records (the Rec* above).</summary>
    Friend Shared ReadOnly Records As UInteger() = {RecDownSample4, RecRgb2Lum, Rec16Lum, RecBright, RecBlur, RecTonemap, RecRefraction, RecLut}

    Private _w As Integer, _h As Integer

    ''' <param name="samplers">The control's sampler seat (ImageSpaceChainBase: every pass binds its inputs' pairs through it).</param>
    Friend Sub New(samplers As TextureSamplers)
        MyBase.New(samplers)
    End Sub

    Protected Overrides ReadOnly Property SamplerSite As String
        Get
            Return "fo4-image-space"
        End Get
    End Property

    ''' <summary>The ImageSpaceManager's triangle (ISM + 0x28, ImageSpaceChainBase.DrawIsmTriangle; see the class summary).</summary>
    Protected Overrides Sub DrawGeometry()
        DrawIsmTriangle()
    End Sub
    ''' <summary>RT 1 (W x H R11G11B10, 0x142233F0A), the actor's radiance and coverage (the pyramids' inputs), the tonemap's output, the
    ''' refraction's output, the presentation target (RGBA8).</summary>
    Private _drawn, _rt1, _actor, _weight, _tone, _refracted, _present As Integer
    ''' <summary>RT 0x46 (ceil(W / 4) x ceil(H / 4) R11G11B10, 0x142234CD5..D5E): HDRDownSample4 of the scene, the bloom's input.</summary>
    Private _rt46 As Integer, _rt46Size As (W As Integer, H As Integer)
    ''' <summary>The two pyramids (actor radiance, actor coverage): level 0 = their HDRDownSample4 (RT 0x46's size), then ceil(/ 4) to
    ''' 1 x 1 (0x14220A080..0F5), R11G11B10 each.</summary>
    Private ReadOnly _pyrActor As New List(Of (Tex As Integer, W As Integer, H As Integer))
    Private ReadOnly _pyrWeight As New List(Of (Tex As Integer, W As Integer, H As Integer))
    ''' <summary>The 1 x 1 mean (the eye adaptation's result: the tonemap's t2, the bright pass's t1).</summary>
    Private _avg As Integer
    ''' <summary>RT 0x44 / 0x45 ((W &gt;&gt; 2) x (H &gt;&gt; 2) R11G11B10, 0x142234190..1EC): the bloom's vertical and horizontal passes.</summary>
    Private _rt44, _rt45 As Integer
    ''' <summary>The LUT of the image space (SceneTargets.LutVolume) and the identity LUT the engine binds for an empty slot ([0x143D872C8],
    ''' 0x14183F500: 16^3 RGBA8, r, g, b = 17 k, a = 255).</summary>
    Private _lut As Integer, _lutPath As String, _identityLut As Integer
    ''' <summary>The texel of RT 0x1E's clear (alpha 1.0 = id 255, 0x1421F0BA0..BC1: no pixel bypasses), the tonemap's t3 for a frame whose
    ''' G-buffer stage did not run (see Run).</summary>
    Private _glossCleared As Integer
    ''' <summary>The refraction normals turned back to D3D rows (R11G11B10, RefractionTargets.NormalsFormat of Fallout 4): ISRefraction's t1.</summary>
    Private _normalsD3d As Integer
#If DEBUG Then
    ''' <summary>DEBUG ONLY (GateNoRowTurn, the A/B of S4 F4.1): RT 0x1E turned to GL rows like the unturned scene, S3's tonemap t3.</summary>
    Private _glossGlRows As Integer
#End If

    ''' <summary>The four taps of HDRDownSample4 / RGB2Lum (0x142F98300: (+-1, +-1) x texel, weight 0.25, static) and the sixteen of
    ''' 16Lum (0x142F98340: {-1.5, -0.5, 0.5, 1.5}^2, 0.0625), read from the exe's .data.</summary>
    Private Shared ReadOnly Offsets4 As Vector4() = {New Vector4(-1.0F, -1.0F, 0.25F, 0.0F), New Vector4(1.0F, -1.0F, 0.25F, 0.0F),
                                                     New Vector4(1.0F, 1.0F, 0.25F, 0.0F), New Vector4(-1.0F, 1.0F, 0.25F, 0.0F)}
    Private Shared ReadOnly Offsets16 As Vector4() = Enumerable.Range(0, 16).Select(
        Function(i) New Vector4(-1.5F + (i Mod 4), -1.5F + (i \ 4), 0.0625F, 0.0F)).ToArray()

    ''' <summary>The bloom's 15 weights: row 7 of the Gaussian table 0x142F98CF0 (sigma 3.5 texels; the static initializer 0x1401DE380,
    ''' emulated: D:\WinTmp\rc\ola4\v1\scripts\emu_kernel_bits.py) as 0x1422351F0 takes it with radius 7 (row 6 + (row 7 - row 6) x
    ''' 1.0 = row 7 bit for bit), the exact float bits.</summary>
    Private Shared ReadOnly BloomWeightBits As UInteger() = {&H3C827C32UI, &H3CDDD244UI, &H3D2DC3F7UI, &H3D7AE64BUI, &H3DA6F002UI,
        &H3DCCBB66UI, &H3DE7668BUI, &H3DF10A7FUI, &H3DE7668BUI, &H3DCCBB66UI, &H3DA6F002UI, &H3D7AE64BUI, &H3D2DC3F7UI,
        &H3CDDD244UI, &H3C827C32UI}

    ''' <summary>The rows of the bloom's offset tables (0x1422351F0 over the size of input 2, RT 0x44, 0x14223523A): tap i of 0..14 =
    ''' (float(i) - 7.0) x (1.0 / size) in float32, with its weight; vertical (0x143E71950) = (0, d, w, 0), horizontal (0x143E71860) =
    ''' (d, 0, w, 0) (the .w never written: the .bss 0).</summary>
    Friend Shared Function BloomOffsets(size As Integer, vertical As Boolean) As Vector4()
        Dim inv As Single = 1.0F / CSng(size)
        Dim r(14) As Vector4
        For i = 0 To 14
            Dim d As Single = (CSng(i) - 7.0F) * inv
            Dim w = BitConverter.UInt32BitsToSingle(BloomWeightBits(i))
#If DEBUG Then
            ' ShadowGate --fo4-post-law's mutants (Fo4GBufferConstants.GateMutantOn, the one switch).
            If Fo4GBufferConstants.GateMutantOn("post-offsets-no7") Then d = CSng(i) * inv
            If Fo4GBufferConstants.GateMutantOn("post-bloom-row6") Then w = GateRow6Weight(i)
#End If
            r(i) = If(vertical, New Vector4(0.0F, d, w, 0.0F), New Vector4(d, 0.0F, w, 0.0F))
        Next
        Return r
    End Function

    ''' <summary>Ceil(n / 4), at least 1 (0x14220A08E..0C1: sar 2, + 1 when n AND 3, min 1).</summary>
    Private Shared Function Quarter(n As Integer) As Integer
        Return Math.Max((n + 3) \ 4, 1)
    End Function

    Public Sub Ensure(w As Integer, h As Integer)
        If _fbo <> 0 AndAlso w = _w AndAlso h = _h Then Return
        Free()
        _rt1 = Tex(SizedInternalFormat.R11fG11fB10f, w, h)
        _drawn = Tex(SizedInternalFormat.R11fG11fB10f, w, h)
        _actor = Tex(SizedInternalFormat.R11fG11fB10f, w, h)
        _weight = Tex(SizedInternalFormat.R11fG11fB10f, w, h)
        _tone = Tex(ToneFormat, w, h)
        _refracted = Tex(ToneFormat, w, h)
        _present = Tex(SizedInternalFormat.Rgba8, w, h)
        _rt46Size = (Quarter(w), Quarter(h))
        _rt46 = Tex(SizedInternalFormat.R11fG11fB10f, _rt46Size.W, _rt46Size.H)
        For Each pyr In {_pyrActor, _pyrWeight}
            Dim lw = _rt46Size.W, lh = _rt46Size.H
            pyr.Add((Tex(SizedInternalFormat.R11fG11fB10f, lw, lh), lw, lh))
            While lw > 1 OrElse lh > 1
                lw = Quarter(lw) : lh = Quarter(lh)
                pyr.Add((Tex(SizedInternalFormat.R11fG11fB10f, lw, lh), lw, lh))
            End While
        Next
        _avg = Tex(SizedInternalFormat.R11fG11fB10f, 1, 1)
        _rt44 = Tex(SizedInternalFormat.R11fG11fB10f, Math.Max(w >> 2, 1), Math.Max(h >> 2, 1))
        _rt45 = Tex(SizedInternalFormat.R11fG11fB10f, Math.Max(w >> 2, 1), Math.Max(h >> 2, 1))
        _fbo = Gl43.CreateFramebuffer()
        _normalsD3d = Tex(SizedInternalFormat.R11fG11fB10f, w, h)
#If DEBUG Then
        _glossGlRows = Tex(SizedInternalFormat.Rgba8, w, h)
#End If
        _glossCleared = Tex(SizedInternalFormat.Rgba8, 1, 1)
        Dim clearedAlpha = Fo4DeferredTargets.GlossClearAlphaByte   ' the G-buffer's clear as RT 0x1E stores it, its one owner
        Gl43.TexSubImage2D(_glossCleared, TextureTarget.Texture2D, 0, 0, 0, 1, 1, PixelFormat.Rgba, PixelType.UnsignedByte, New Byte() {0, 0, 0, clearedAlpha})
        _w = w : _h = h
    End Sub

#If DEBUG Then
    ''' <summary>DEBUG ONLY, the mutant "post-bloom-row6" of ShadowGate --fo4-post-law: tap <paramref name="i"/> of row 6 of the static
    ''' initializer 0x1401DE380 (radius 6: 1 / 7.298055 (0x142F98CD4) x the constants 0x1429176A8 / B0 / C0 / CC / D8 / E8, the centre 1,
    ''' taps 0 and 14 zero).</summary>
    Private Shared Function GateRow6Weight(i As Integer) As Single
        Dim c = {1.0F, BitConverter.UInt32BitsToSingle(&H3F722A5EUI), BitConverter.UInt32BitsToSingle(&H3F4CFD1AUI), BitConverter.UInt32BitsToSingle(&H3F1B459EUI),
                 BitConverter.UInt32BitsToSingle(&H3ED27D46UI), BitConverter.UInt32BitsToSingle(&H3E7F5621UI), BitConverter.UInt32BitsToSingle(&H3E0A9542UI)}
        Dim k = Math.Abs(i - 7)
        If k = 7 Then Return 0.0F
        Dim s As Single = 1.0F / BitConverter.UInt32BitsToSingle(&H40E989ABUI)
        Return If(k = 0, s, s * c(k))
    End Function
#End If

    ''' <summary>HDRDownSample4 (i3705 / i3706, the HDR's sub-slot 4; 0x142209F93..A045): <paramref name="src"/> (the scene's size, FILT 1)
    ''' into <paramref name="dst"/> (RT 0x46's size), BlurScale = (1 / W, 1 / H, 0, 0) and DynamicResolutionParam = (1, 1, 1 - 0.5 /
    ''' W, 1 - 0.5 / H) of the scene (0x142209FED / 0x14220A034; the dynamic resolution [0x142F4E708 / 70C] = 1.0), the 4 taps.</summary>
    Private Sub DownSample4(progs As Fo4DeferredPrograms, src As Integer, dst As Integer)
        Dim p = progs.ImageSpaceProgram(RecDownSample4)
        p.Use()
        p.SetVector4("BlurScale", New Vector4(1.0F / _w, 1.0F / _h, 0.0F, 0.0F))
        p.SetVector4("DynamicResolutionParam", New Vector4(1.0F, 1.0F, 1.0F - 0.5F / _w, 1.0F - 0.5F / _h))
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("post-drp-zw1") Then p.SetVector4("DynamicResolutionParam", Vector4.One)
#End If
        p.SetVector4Array("BlurOffsets", TapRows(Offsets4))
        Pass(p, dst, _rt46Size.W, _rt46Size.H, {New ChainInput(0, src, 0, 1)})
    End Sub

    ''' <summary>One luminance pyramid from its level 0 (0x14220A080..263, the no-history form): each next level ceil(/ 4) of the previous,
    ''' RGB2Lum (i3710, the first, input FILT 1, 4 taps) then 16Lum (i3708, input FILT 0, 16 taps), BlurScale = (1 / w, 1 / h, 0, 0) of
    ''' the input level, DynamicResolutionParam (1, 1, 1, 1) (0x14220A215 / 0x14220A235), down to 1 x 1.</summary>
    Private Sub RunPyramid(progs As Fo4DeferredPrograms, pyr As List(Of (Tex As Integer, W As Integer, H As Integer)))
        For k = 1 To pyr.Count - 1
            Dim first = k = 1
            Dim p = progs.ImageSpaceProgram(If(first, RecRgb2Lum, Rec16Lum))
            p.Use()
            p.SetVector4("BlurScale", New Vector4(1.0F / pyr(k - 1).W, 1.0F / pyr(k - 1).H, 0.0F, 0.0F))
            p.SetVector4("DynamicResolutionParam", Vector4.One)
            p.SetVector4Array("BlurOffsets", TapRows(If(first, Offsets4, Offsets16)))
            Pass(p, pyr(k).Tex, pyr(k).W, pyr(k).H, {New ChainInput(0, pyr(k - 1).Tex, 0, If(first, 1, 0))})
        Next
    End Sub

    ''' <summary>Runs the chain over the scene target's radiance and coverage into <paramref name="displayFbo"/> (the display target):
    ''' see the class summary. <paramref name="imgs"/> = the frame's image space (its HNAM / CNAM / TNAM and LUT, PreviewImagingTable);
    ''' the tonemap's t3 is RT 0x1E with [0x142F984D4] = 1 (0x14220A56C..604; FILT 0, 0x14220A587..5A7): i3700 skips the tonemap
    ''' where its stored alpha is 4 (|t3.w 255 - 4| &lt; 0.25). Its writers in the world frame, census closed: the G-buffer clear (alpha
    ''' 1.0), the G-buffer draws (id 4 only from technique bit 23 without bit 10, Pipboy_Screen; the hair's blend layers leave
    ''' s^2 + (1 - s) d, which over base hair lands on 4 in a narrow band) and water (ids 2 / 3, not drawn by the preview); decals,
    ''' effects, lights, forward and post do not touch it (Tools/re-docs/RE_FO4_TONEMAP_BYPASS_PROPCOLOR_2026-10-19, tema 1).
    ''' <paramref name="gloss"/> = RT 0x1E of this frame's G-buffer in its D3D rows (Fo4DeferredTargets.GlossTexture) when the frame's
    ''' G-buffer stage ran, 0 otherwise (t3 = the clear's texel); <paramref name="refractionNormals"/> = the frame's refraction normals
    ''' target (in GL rows: EndD3dRowsStage turned it), 0 when the frame drew none (ISRefraction's IsActive [0x143E71D99]);
    ''' <paramref name="keepMean"/> = the eye adapted to the frame before (its mean stays), for two frames compared under one exposure (PreviewControl.MeasureVisibleReach);
    ''' <paramref name="refractionTint"/> its Tint (RefractionLaw.ImageSpaceConstants); <paramref name="rows"/> = the control's
    ''' FrameRowMirror (the turn of the normals); <paramref name="setBackground"/> uploads the background's uniforms to Fragment_Present;
    ''' <paramref name="floorLayer"/> = the floor, part of the background (SceneTargets.FloorLayerTexture, GL rows), 0 when the frame has none.</summary>
    Public Sub Run(progs As Fo4DeferredPrograms, app As ImageSpaceAppPrograms, imgs As Fo4ImageSpace, sceneTex As Integer, coverageTex As Integer, bgShadowTex As Integer,
                   refractionNormals As Integer, refractionTint As Vector4, displayFbo As Integer, setBackground As Action(Of Shader_Base_Class),
                   emptyVao As Integer, gloss As Integer, rows As FrameRowMirror, Optional keepMean As Boolean = False, Optional floorLayer As Integer = 0)
        Dim unpremultiply = app.Unpremultiply, actorMean = app.ActorMean, present = app.Present
        Dim origen = Gl43.Origin                                     ' the caller's origin, restored after the chain
        ' D-S4-5: the chain in D3D rows (ShadowGate --sse-refraction-rows mutant post-fo4-rows-gl: the chain on GL rows, as S3).
        Dim turn = TurnRows("post-fo4-rows-gl")
        Dim t3Frame = gloss
        Dim normals = refractionNormals
        If turn Then
            ' the normals EndD3dRowsStage turned to GL rows, back in the D3D rows the chain's targets hold
            If refractionNormals <> 0 Then
                rows.CopyMirrored(refractionNormals, ImageTarget.Texture2D, _normalsD3d, SizedInternalFormat.R11fG11fB10f)
                normals = _normalsD3d
            End If
#If DEBUG Then
            ' ShadowGate --fo4-h5-scene mutant: the chain reads RT 0x1E turned (GL rows) under its D3D rows.
            If gloss <> 0 AndAlso Fo4GBufferConstants.GateMutantOn("h5-gloss-flipped") Then
                rows.CopyMirrored(gloss, ImageTarget.Texture2D, _glossGlRows, SizedInternalFormat.Rgba8)
                t3Frame = _glossGlRows
            End If
#End If
#If DEBUG Then
        ElseIf gloss <> 0 Then
            ' the unturned chain (S3's rows): RT 0x1E turned to GL rows like the scene, as S3's copy of it was
            rows.CopyMirrored(gloss, ImageTarget.Texture2D, _glossGlRows, SizedInternalFormat.Rgba8)
            t3Frame = _glossGlRows
#End If
        End If
        Dim refraccion As Shader_Base_Class = Nothing
        Gl43.ClipControl(ClipOrigin.UpperLeft)
        Try
            ' 1. RT 1 and the pyramids' inputs.
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment0, _rt1, 0)
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment1, _actor, 0)
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment2, _weight, 0)
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment3, _drawn, 0)
            Gl43.DrawBuffers(_fbo, 4, {DrawBuffersEnum.ColorAttachment0, DrawBuffersEnum.ColorAttachment1, DrawBuffersEnum.ColorAttachment2, DrawBuffersEnum.ColorAttachment3})
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo)
            GL.Viewport(0, 0, _w, _h)
            unpremultiply.Use()
            unpremultiply.SetBool("turnRows", turn)
            Gl43.BindTextureUnit(0, TextureTarget.Texture2D, sceneTex) : Gl43.BindTextureUnit(1, TextureTarget.Texture2D, coverageTex)
            FullscreenPass.Draw(unpremultiply, emptyVao, 2)
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment1, 0, 0)
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment2, 0, 0)
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment3, 0, 0)
            ' 2. HDR: RT 0x46 (the bloom's input, of the scene as drawn), the actor's pyramids and their ratio.
            Dim drawn = _drawn
#If DEBUG Then
            ' ShadowGate --background-composition [bgc-bloom]'s mutant: the bloom of the scene divided by its weight
            If Fo4GBufferConstants.GateMutantOn("post-bloom-of-divided") Then drawn = _rt1
#End If
            DownSample4(progs, drawn, _rt46)
            DownSample4(progs, _actor, _pyrActor(0).Tex)
            DownSample4(progs, _weight, _pyrWeight(0).Tex)
            RunPyramid(progs, _pyrActor)
            RunPyramid(progs, _pyrWeight)
            actorMean.Use()
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment0, _avg, 0)
            Gl43.DrawBuffer(_fbo, DrawBufferMode.ColorAttachment0)
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo)
            GL.Viewport(0, 0, 1, 1)
            Gl43.BindTextureUnit(0, TextureTarget.Texture2D, _pyrActor(_pyrActor.Count - 1).Tex)
            Gl43.BindTextureUnit(1, TextureTarget.Texture2D, _pyrWeight(_pyrWeight.Count - 1).Tex)
            If Not keepMean Then FullscreenPass.Draw(actorMean, emptyVao, 2)
#If DEBUG Then
            ' ShadowGate --effect-exposure: another frame's mean in place of this one's (written right after ActorMean, so the bright pass
            ' and the tonemap read it; the value as the three channels R11G11B10 stores).
            If Fo4GBufferConstants.GateAvgLumOverride.HasValue Then
                Dim v = Fo4GBufferConstants.GateAvgLumOverride.Value
                Gl43.TexSubImage2D(_avg, TextureTarget.Texture2D, 0, 0, 0, 1, 1, PixelFormat.Rgb, PixelType.Float, New Single() {v, v, v})
            End If
            ' ShadowGate --fo4-frame-log (S4 F6/F7): the frame's mean as the bright pass and the tonemap read it, and whether it drew refraction
            If GateFrameLog IsNot Nothing Then GateFrameLog(GateReadMean(), refractionNormals <> 0)
#End If
            ' The bloom (effect 43, 0x14220A350..47D; Init 0x142234F10; constants 0x1422351F0): pass 1 BrightPassBlur15 (i3768)
            ' RT 0x46 (FILT 0) -> RT 0x44, BlurBrightPass = (BloomThreshold ISM + 0x88, BloomScale ISM + 0x8C, 0, 0) (0x1422357C6), the
            ' vertical offsets, t1 = the adaptation's result; pass 2 Blur15 (i3737) RT 0x44 -> RT 0x45, the horizontal offsets (both
            ' over RT 0x44's size).
            Dim bw = Math.Max(_w >> 2, 1), bh = Math.Max(_h >> 2, 1)
            Dim bright = progs.ImageSpaceProgram(RecBright)
            bright.Use()
            Dim bloomScale = imgs.BloomScale
#If DEBUG Then
            ' GATE (ShadowGate --fo4-post-scenes, gates-v5): BloomScale 0 - the frame without the bloom, its subject control
            If Fo4GBufferConstants.GateMutantOn("post-bloom-scale-zero") Then bloomScale = 0.0F
#End If
            bright.SetVector4("BlurBrightPass", New Vector4(imgs.BloomThreshold, bloomScale, 0.0F, 0.0F))
            bright.SetVector4Array("BlurOffsets", TapRows(BloomOffsets(bh, vertical:=True)))
            Pass(bright, _rt44, bw, bh, {New ChainInput(0, _rt46, 0, 0), New ChainInput(1, _avg, 0, 0)})
            Dim blur = progs.ImageSpaceProgram(RecBlur)
            blur.Use()
            blur.SetVector4Array("BlurOffsets", BloomOffsets(bw, vertical:=False))
            Pass(blur, _rt45, bw, bh, {New ChainInput(0, _rt44, 0, 0)})
            ' The tonemap HDRTonemapBlendCinematic (i3700; ImageSpaceEffectHDR slot 9 0x14220A730): Param, Cinematic, Tint
            ' (Fo4ImageSpace.UploadTonemap), DynamicResolutionParam (1, 1, 1, 1) (0x14220A921); t0 RT 1 (FILT 0), t1 the bloom RT 0x45
            ' (FILT 1, 0x14220A519), t2 the mean (FILT 0), t3 RT 0x1E (FILT 0, 0x14220A587..5A7; see Run).
            Dim t3 = If(t3Frame <> 0, t3Frame, _glossCleared)
#If DEBUG Then
            ' ShadowGate --fo4-post-law / --fo4-h5-scene mutant: the clear's texel whatever the frame's RT 0x1E (no pixel bypasses).
            If Fo4GBufferConstants.GateMutantOn("h5-t3-cleared") Then t3 = _glossCleared
#End If
            Dim tone = progs.ImageSpaceProgram(RecTonemap)
            tone.Use()
            imgs.UploadTonemap(tone)
            tone.SetVector4("DynamicResolutionParam", Vector4.One)
            Pass(tone, _tone, _w, _h, {New ChainInput(0, _rt1, 0, 0), New ChainInput(1, _rt45, 0, 1), New ChainInput(2, _avg, 0, 0), New ChainInput(3, t3, 0, 0)})
            ' 3. ISRefraction (effect 5, i3658; its own Render 0x142255B70, RE_REFRACTION_BOTH 4.6): t0 the tonemapped image with
            ' +0x1C = 1 (FILT 1, bilinear), t1 the refraction normals with +0x1C = 0 (POINT).
            Dim graded = _tone
            If normals = 0 Then FreeRefraction()
            If normals <> 0 Then
                Dim refr = progs.ImageSpaceProgram(RecRefraction)
                refr.Use()
                refr.SetVector4("Tint", refractionTint)
                Pass(refr, _refracted, _w, _h, {New ChainInput(0, _tone, 0, 1), New ChainInput(1, normals, 0, 0)})
                graded = _refracted
                RefractCoverage(app, refr, _tone, _refracted, ToneFormat, coverageTex, normals, _w, _h, rows, turn, False)
                refraccion = refr
            End If
            ' 4. GammaCorrectLUT (effect 15, i3648; writer 0x1421AA3A0): t0 the image (FILT 0), t3..t6 the four LUTs (ADDR 0, FILT 1),
            ' LUTWeights: one image space = one LUT with weight 1, the other three the identity with weight 0 (0x1406BFDF0,
            ' 0x1404AFE1A..E22); a LUT that does not load is the identity (0x14218DBFA / DCF8) with its weight.
            Dim lutPass = progs.ImageSpaceProgram(RecLut)
            lutPass.Use()
            lutPass.SetVector4("LUTWeights", New Vector4(1.0F, 0.0F, 0.0F, 0.0F))
#If DEBUG Then
            If Fo4GBufferConstants.GateMutantOn("post-lut-noweight") Then lutPass.SetVector4("LUTWeights", Vector4.Zero)
#End If
            Dim lut = EnsureLut(imgs.LutPath)
            For u = 3 To 6
                Dim t3d = If(u = 3 AndAlso lut <> 0, lut, IdentityLut())
                Gl43.BindTextureUnit(u, TextureTarget.Texture3D, t3d)
                Samplers.BindTo("fo4-lut", u, 0, 1, 0.0F, TextureSamplers.HasMips(t3d, TextureTarget.Texture3D))
#If DEBUG Then
                ' ShadowGate --fo4-post-law mutant (S5 closing, implementer 11): the LUTs read with FILT 0 instead of the descriptor's FILT 1
                ' (the bind above observed first; the law judges the unit's last bind, on the slot's texture3d target)
                If Fo4GBufferConstants.GateMutantOn("post-lut-filt0") Then Samplers.BindTo("fo4-lut", u, 0, 0, 0.0F, TextureSamplers.HasMips(t3d, TextureTarget.Texture3D))
#End If
            Next
            Pass(lutPass, _present, _w, _h, {New ChainInput(0, graded, 0, 0)})
            For u = 3 To 6 : Gl43.UnbindTextureUnit(u) : GL.BindSampler(u, 0) : Next
        Finally
            Gl43.ClipControl(origen)
        End Try
        ' 5. The preview's composite over the background, into the display target.
        PresentFrame(present, _present, coverageTex, bgShadowTex, floorLayer, refraccion, normals, refractionNormals, displayFbo, setBackground, emptyVao, _w, _h, rows, turn, False)
    End Sub

    ''' <summary>The image space's LUT as the engine samples it (SceneTargets.LutVolume: the loader's 16^3 volume, UNORM, linear,
    ''' clamped); 0 when the engine binds the identity instead. The verdict is kept per path; only NoFile is asked again next frame
    ''' (the data dictionary may not give the file yet).</summary>
    Private Function EnsureLut(path As String) As Integer
        If _lutPath IsNot Nothing AndAlso String.Equals(_lutPath, path, StringComparison.OrdinalIgnoreCase) Then Return _lut
        If _lut <> 0 Then GL.DeleteTexture(_lut) : _lut = 0
        _lutPath = Nothing
        Dim r = SceneTargets.LutVolume(path)
        If r.State = SceneTargets.LutLoad.NoFile Then Return 0
        If r.State = SceneTargets.LutLoad.Loaded Then _lut = Volume(r.Volume)
        _lutPath = path
        Return _lut
    End Function

    ''' <summary>The engine's identity LUT [0x143D872C8] (0x14183F500: 16^3 RGBA8, r, g, b = 17 k, a = 255; the alpha is not sampled
    ''' by i3648, RGB8 here as the file LUTs).</summary>
    Private Function IdentityLut() As Integer
        If _identityLut <> 0 Then Return _identityLut
        Dim vol(16 * 16 * 16 * 3 - 1) As Byte
        For b = 0 To 15
            For g = 0 To 15
                For r = 0 To 15
                    Dim i = ((b * 16 + g) * 16 + r) * 3
                    vol(i) = CByte(17 * r) : vol(i + 1) = CByte(17 * g) : vol(i + 2) = CByte(17 * b)
                Next
            Next
        Next
        _identityLut = Volume(vol)
        Return _identityLut
    End Function

    Private Shared Function Volume(vol As Byte()) As Integer
        Dim t = Gl43.CreateTexture(TextureTarget.Texture3D)
        Gl43.TexStorage3D(t, TextureTarget3d.Texture3D, 1, SizedInternalFormat.Rgb8, 16, 16, 16)
        Dim prevUnpack As Integer
        GL.GetInteger(GetPName.UnpackAlignment, prevUnpack)
        GL.PixelStore(PixelStoreParameter.UnpackAlignment, 1)
        Gl43.TexSubImage3D(t, TextureTarget.Texture3D, 0, 0, 0, 0, 16, 16, 16, PixelFormat.Rgb, PixelType.UnsignedByte, vol)
        GL.PixelStore(PixelStoreParameter.UnpackAlignment, prevUnpack)
        Return t
    End Function

#If DEBUG Then
    ''' <summary>GATE ONLY (ShadowGate --fo4-frame-log, S4 F6/F7: the regression against S3 frame by frame): called by every frame's chain
    ''' right after its mean (and the --effect-exposure override), with that mean and whether the frame drew refraction normals.</summary>
    Friend Shared GateFrameLog As Action(Of Single, Boolean) = Nothing

    ''' <summary>GATE ONLY (ShadowGate --effect-scenes' DumpHdr, --effect-exposure): the chain's mean of the last frame read back (its .r; 0
    ''' before Ensure).</summary>
    Friend Function GateReadMean() As Single
        If _avg = 0 Then Return 0.0F
        Dim v(3) As Single
        GL.PixelStore(PixelStoreParameter.PackAlignment, 4)
        Gl43.GetTexImage(_avg, TextureTarget.Texture2D, 0, PixelFormat.Rgba, PixelType.Float, 16, v)
        Return v(0)
    End Function

    ''' <summary>GATE ONLY: the chain's targets of the last frame (ShadowGate --fo4-post-law).</summary>
    Friend ReadOnly Property GateTextures As (Rt1 As Integer, Rt46 As Integer, Avg As Integer, Bloom As Integer, Tone As Integer, Present As Integer)
        Get
            Return (_rt1, _rt46, _avg, _rt45, _tone, _present)
        End Get
    End Property
#End If

    ''' <summary>The format of the tonemapped image and of ISRefraction's target.</summary>
    Private Const ToneFormat As SizedInternalFormat = SizedInternalFormat.R11fG11fB10f

    Public Sub Free()
        FreeRefraction()
        For Each t In {_drawn, _rt1, _actor, _weight, _tone, _refracted, _present, _rt46, _avg, _rt44, _rt45, _glossCleared, _normalsD3d}
            If t <> 0 Then GL.DeleteTexture(t)
        Next
#If DEBUG Then
        If _glossGlRows <> 0 Then GL.DeleteTexture(_glossGlRows) : _glossGlRows = 0
#End If
        For Each pyr In {_pyrActor, _pyrWeight}
            For Each l In pyr : GL.DeleteTexture(l.Tex) : Next
            pyr.Clear()
        Next
        _drawn = 0 : _rt1 = 0 : _actor = 0 : _weight = 0 : _tone = 0 : _refracted = 0 : _present = 0 : _rt46 = 0 : _avg = 0 : _rt44 = 0 : _rt45 = 0 : _glossCleared = 0 : _normalsD3d = 0
        If _fbo <> 0 Then GL.DeleteFramebuffer(_fbo) : _fbo = 0
        _w = 0 : _h = 0
    End Sub

    ''' <summary>Frees the frame's targets, the triangle and the LUTs (the context must be current; the samplers are the seat's).</summary>
    Public Sub FreeAll()
        Free()
        FreeIsmTriangle()
        If _lut <> 0 Then GL.DeleteTexture(_lut) : _lut = 0
        If _identityLut <> 0 Then GL.DeleteTexture(_identityLut) : _identityLut = 0
        _lutPath = Nothing
    End Sub
End Class

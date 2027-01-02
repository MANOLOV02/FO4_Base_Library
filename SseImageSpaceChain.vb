Imports OpenTK.Graphics.OpenGL4
Imports OpenTK.Mathematics

''' <summary>SKYRIM SE'S POST OF THE WORLD (S4 F4.5; s4_re 2 / 3, s4_propuesta.md F4.5): ProcessImageSpace 0x1414EDBF0(ISM, src = 1, dst)
''' with the exe's Settings and no IMAD, on the transcribed image-space programs (SseImageSpaceSource, the sse-is block), in D3D rows (the
''' engine's programs read and write their targets in D3D's row order, s4_re 7) - in order:
''' <list type="number">
''' <item>the engine's scene from the preview's (ImageSpaceAppSource.Fragment_Unpremultiply): the scene target's radiance and coverage
''' read turned from the GL rows EndD3dRowsStage leaves -&gt; RT 1 and the actor's coverage, in D3D rows;</item>
''' <item>ISRefraction (effect id 1 -&gt; shader 39 -&gt; load 5, PS 15822; IsActive [0x143698B31], 0x141565B30: the frame drew refraction
''' normals): t0 RT 1 FILT 1, t1 RT 0xD (the normals, turned back to D3D rows) FILT 0 -&gt; RT 2 ([ISM+0x60] = 2, 0x1414ED90A);</item>
''' <item>the HDR (effect id 30, 0x14153D120; [0x1420D75E4] .data 1) over its source - RT 2 when ISRefraction ran, RT 1 otherwise (the HDR
''' takes the last active effect's output, 0x1414EDBF0, s4_re 2): HDRDownSample4 (15852) -&gt; RT 0x1A; the luminance pyramid RGB2Lum
''' (15856) / 16Lum (15854) to the minimum of user decision D-S4-1 over the actor's pixels (decision P3 of FO4, ruling in SSE by the
''' user's order of 28-oct: two pyramids of the source's actorInputs and their ratio, ImageSpaceAppSource.Fragment_ActorMean) in the
''' steady state of the PLAN (D-10: the reset frame's form, the history := the last level, no 16LightAdapt); the bloom (effect id 0x17 + r,
''' SseImageSpaceLaw.BloomRadiusIndex: BrightPassBlur RT 0x1A -&gt; RT 0x16, Blur RT 0x16 -&gt; RT 0x18); the tonemap (15846, or 15848 with a
''' fade: SseImageSpaceLaw.TonemapRecord) into the presentation target (RGBA8: without TAA the HDR writes the final target, 0x1414EDD0E..D42);</item>
''' <item>the preview's composite over the background (ImageSpaceAppSource.Fragment_Present), turned back to GL rows.</item>
''' </list>
''' Not run (declared): TAA (decision of the PLAN, D-10), the deferred effects 3..7 (no IMAD), the IBLF / lens flare / volumetric / SIL of the
''' pre-HDR (the P-IS decision of 6-oct; SIL bIndEnable .data 0), 16LightAdapt (the steady state, D-10). Every engine pass draws the
''' ImageSpaceManager's square (IsmQuad, ISM + 0x48) under UPPER_LEFT; the app's passes draw the full-screen triangle (texelFetch at
''' gl_FragCoord: the geometry does not matter).</summary>
Friend NotInheritable Class SseImageSpaceChain
    Inherits ImageSpaceChainBase

    ' ---- the records of the chain (s4\out\censo_is_s4.tsv, estado_S4 "cadena" and "dependencia": s4_re 1.2, 64 + 3) ----
    Friend Const RecRefraction As UInteger = 15822UI      ' ISRefraction (effect id 1, shader 39, load 5)
    Friend Const RecDownSample4 As UInteger = 15852UI     ' ISHDRDownSample4 (the HDR's slot 4, shader 58, load 20)
    Friend Const Rec16Lum As UInteger = 15854UI           ' ISHDRDownSample16Lum (slot 6, shader 59, load 21)
    Friend Const RecRgb2Lum As UInteger = 15856UI         ' ISHDRDownSample4RGB2Lum (slot 5, shader 60, load 22)
    Friend Const RecLightAdapt As UInteger = 15862UI      ' ISHDRDownSample16LightAdapt (slot 8, shader 64, load 25): not run (D-10)
    Friend Const RecTonemap As UInteger = 15846UI         ' ISHDRTonemapBlendCinematic (slot 2, shader 55, load 17)
    Friend Const RecTonemapFade As UInteger = 15848UI     ' ISHDRTonemapBlendCinematicFade (slot 3, shader 56, load 18)

    ''' <summary>THE CHAIN'S CLOSED LIST (s4_re 1.2: "cadena del post / SAO / bloom 64 (16 + 20 + 28)" and the 3 dependencies), each VS and PS
    ''' (and the one CS) by record: ISCopy 15813 / 15814 (id 34), ISRefraction 15821 / 15822, the tonemaps 15845 / 15846 and 15847 / 15848,
    ''' HDRDownSample4 15851 / 15852, 16Lum 15853 / 15854, RGB2Lum 15855 / 15856, 16LightAdapt 15861 / 15862, Blur3..15 15865..15878,
    ''' BrightPassBlur3..15 15893..15906; the SAO's 15990..15993, 15996 / 15997, the composites 15999..16004, Minify 16005..16008, RawAO
    ''' 16009..16012; the dependencies ISCopySubRegionCS 15965 and ISSnowSSS 16022 / 16023. ParityGate sse-is-numbering checks it against the
    ''' census.</summary>
    Friend Shared ReadOnly Property Records As UInteger()
        Get
#If DEBUG Then
            ' ParityGate sse-is-numbering [chain]: one record of the closed list missing.
            If Fo4GBufferConstants.GateMutantOn("is-chain-record-dropped") Then Return ChainRecords.Skip(1).ToArray()
#End If
            Return ChainRecords
        End Get
    End Property
    Private Shared ReadOnly ChainRecords As UInteger() = {
        15813UI, 15814UI, 15821UI, 15822UI, 15845UI, 15846UI, 15847UI, 15848UI, 15851UI, 15852UI, 15853UI, 15854UI, 15855UI, 15856UI,
        15861UI, 15862UI,
        15865UI, 15866UI, 15867UI, 15868UI, 15869UI, 15870UI, 15871UI, 15872UI, 15873UI, 15874UI, 15875UI, 15876UI, 15877UI, 15878UI,
        15893UI, 15894UI, 15895UI, 15896UI, 15897UI, 15898UI, 15899UI, 15900UI, 15901UI, 15902UI, 15903UI, 15904UI, 15905UI, 15906UI,
        15990UI, 15991UI, 15992UI, 15993UI, 15996UI, 15997UI, 15999UI, 16000UI, 16001UI, 16002UI, 16003UI, 16004UI, 16005UI, 16006UI,
        16007UI, 16008UI, 16009UI, 16010UI, 16011UI, 16012UI,
        15965UI, 16022UI, 16023UI}

    ''' <summary>The bloom's PS records by radius index r (the run asks element r of each): pass 0 BrightPassBlur and pass 1 Blur, the ISM
    ''' shader ids of SseImageSpaceLaw.BloomShaders(r) (Setup 0x141583400) through the tail's numbering (PsOfId), for every r the radius
    ''' index takes - SseImageSpaceLaw.BloomRadiusIndex clamps it to 0..6 (0x14153D602..6FF) -: the law over its whole input, two closed
    ''' lists (S4 F4.2: ParityGate program-catalog-domain reads the run's requests as their elements).</summary>
    Friend Shared ReadOnly BloomBrightPassRecords As UInteger() = BloomRecordsOf(brightPass:=True)
    Friend Shared ReadOnly BloomBlurRecords As UInteger() = BloomRecordsOf(brightPass:=False)

    Private Shared Function BloomRecordsOf(brightPass As Boolean) As UInteger()
        Dim r(6) As UInteger
        For k = 0 To 6
            Dim ids = SseImageSpaceLaw.BloomShaders(k)
            r(k) = PsOfId(If(brightPass, ids.BrightPass, ids.Blur))
        Next
        Return r
    End Function

    ''' <summary>The PS records the post draws (asked from the builder together, F9 "Pedidos juntos"): ISRefraction, HDRDownSample4, RGB2Lum,
    ''' 16Lum, both tonemaps (the IMGS's fade picks one: SseImageSpaceLaw.TonemapRecord) and the 14 bloom passes (the IMGS's BloomBlurRadius
    ''' picks one pair of BloomBrightPassRecords / BloomBlurRecords). The SAO block, ISSnowSSS and the composite are SseSaoTargets'
    ''' (SseSaoPrograms.Records, SseSaoTargets.SnowCompositeRecords); ISCopy (id 34) runs only when the HDR is off or the pre-HDR changed the
    ''' destination, and 16LightAdapt only with an adaptation history: neither in the preview. ProgramCatalog's sse-imagespace family asks
    ''' for these (ProgramCatalog.SsePostImageSpaceRecords).</summary>
    Friend Shared ReadOnly DrawnRecords As UInteger() = DrawnRecordsOf()

    Private Shared Function DrawnRecordsOf() As UInteger()
        Dim r As New List(Of UInteger) From {RecRefraction, RecDownSample4, RecRgb2Lum, Rec16Lum, RecTonemap, RecTonemapFade}
        For k = 0 To 6
            r.Add(BloomBrightPassRecords(k)) : r.Add(BloomBlurRecords(k))
        Next
        Return r.ToArray()
    End Function

    ''' <summary>The PS record of ISM shader id <paramref name="id"/> (SseImageSpaceSource.ProgramOfId: id -&gt; object -&gt; load -&gt; PS).</summary>
    Private Shared Function PsOfId(id As Integer) As UInteger
        Dim p = SseImageSpaceSource.ProgramOfId(id)
        If Not p.HasValue OrElse p.Value.Ps = 0UI Then Throw New InvalidOperationException($"SSE image-space id {id} has no PS load")
        Return p.Value.Ps
    End Function

    Private _w As Integer, _h As Integer
    ''' <summary>RT 1 (kMAIN) and RT 2 (W x H, SseImageSpaceLaw.HdrFormat); the actor's coverage in D3D rows (Fragment_Unpremultiply's o2);
    ''' the two pyramid inputs (actorInputs of the source); the refraction normals turned back to D3D rows (RT 0xD, RGBA8); the presentation
    ''' target (RGBA8).</summary>
    Private _drawn, _rt1, _rt2, _cov, _actor, _weight, _normalsD3d, _present As Integer
    ''' <summary>The pyramid's targets as the Setup creates them (SseImageSpaceLaw.PyramidTargets, by RT id), one set per pyramid (actor
    ''' radiance, actor coverage): RT 0x1A first; the bloom's input is RT 0x1A of the source (_rt1A).</summary>
    Private ReadOnly _pyrActor As New Dictionary(Of Integer, (Tex As Integer, W As Integer, H As Integer))
    Private ReadOnly _pyrWeight As New Dictionary(Of Integer, (Tex As Integer, W As Integer, H As Integer))
    Private _rt1A As Integer, _rt1ASize As (W As Integer, H As Integer)
    ''' <summary>The pyramid's passes from RT 0x1A's size (SseImageSpaceLaw.PyramidLevels with D-S4-1's minimum).</summary>
    Private _levels As List(Of (Id As Integer, W As Integer, H As Integer, First As Boolean, Last As Boolean))
    ''' <summary>The 1 x 1 mean (the eye adaptation's result: the bright pass's t1, the tonemap's t2), HDR.</summary>
    Private _mean As Integer
    ''' <summary>RT 0x16 / RT 0x18 ((W &gt;&gt; 2) x (H &gt;&gt; 2), HDR): the bloom's two passes.</summary>
    Private _rt16, _rt18 As Integer, _bloomSize As (W As Integer, H As Integer)
#If DEBUG Then
    ''' <summary>DEBUG ONLY, mutant post-sse-mean-whole-frame: a coverage of 1 everywhere (the mean of the whole frame); mutant
    ''' post-sse-adapt-run: the 16LightAdapt pass's 1 x 1 output.</summary>
    Private _gateOnes, _gateAdapt As Integer
    ''' <summary>DEBUG ONLY: what the last frame's first HDRDownSample4 read, and what it had to: the scene as drawn, or that one through the refraction.</summary>
    Private _gateBloomInput As Integer
    Friend ReadOnly Property GateBloomInput As (Read As Integer, Drawn As Integer, Refracted As Integer)
        Get
            Return (_gateBloomInput, _drawn, GateRefractedDrawn)
        End Get
    End Property
#End If

    ''' <param name="samplers">The control's sampler seat (ImageSpaceChainBase: every pass binds its inputs' pairs through it).</param>
    Friend Sub New(samplers As TextureSamplers)
        MyBase.New(samplers)
    End Sub

    Protected Overrides ReadOnly Property SamplerSite As String
        Get
            Return "sse-image-space"
        End Get
    End Property

    ''' <summary>The ImageSpaceManager's square (ISM + 0x48, RenderEffect 0x1414EE060 with [ISM+0x58] = 0).</summary>
    Protected Overrides Sub DrawGeometry()
        DrawIsmQuad()
    End Sub

    ''' <summary>A target of the chain, cleared to 0 once (_fbo made first): a pass whose viewport is smaller than its target (the pyramid's
    ''' last levels of a small frame) leaves texels it does not write, and they read 0 - defined storage, never another frame's.</summary>
    Private Function NewTarget(fmt As SizedInternalFormat, w As Integer, h As Integer) As Integer
        Dim t = Tex(fmt, w, h)
        Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment0, t, 0)
        Gl43.DrawBuffer(_fbo, DrawBufferMode.ColorAttachment0)
        Gl43.ClearFramebuffer(_fbo, ClearBuffer.Color, 0, New Single() {0.0F, 0.0F, 0.0F, 0.0F})
        Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment0, 0, 0)
        Return t
    End Function

    Public Sub Ensure(w As Integer, h As Integer)
        If _fbo <> 0 AndAlso w = _w AndAlso h = _h Then Return
        Free()
        _fbo = Gl43.CreateFramebuffer()
        Dim hdr = SseImageSpaceLaw.HdrFormat(SseImageSpaceLaw.Use64BitHdrExeDefault)
        Dim rt1 = SseImageSpaceLaw.TargetSize(&H1, w, h), rt2 = SseImageSpaceLaw.TargetSize(&H2, w, h)
        _rt1 = NewTarget(rt1.Format, rt1.W, rt1.H)
        _rt2 = NewTarget(rt2.Format, rt2.W, rt2.H)
        _drawn = NewTarget(rt1.Format, rt1.W, rt1.H)
        _cov = NewTarget(hdr, w, h)
        _actor = NewTarget(hdr, w, h)
        _weight = NewTarget(hdr, w, h)
        Dim rtD = SseImageSpaceLaw.TargetSize(&HD, w, h)
        _normalsD3d = NewTarget(rtD.Format, rtD.W, rtD.H)
        _present = NewTarget(SizedInternalFormat.Rgba8, w, h)
        Dim targets = SseImageSpaceLaw.PyramidTargets(w, h)
        _rt1ASize = (targets(0).W, targets(0).H)
        _rt1A = NewTarget(hdr, _rt1ASize.W, _rt1ASize.H)
        For Each pyr In {_pyrActor, _pyrWeight}
            For Each t In targets
                pyr(t.Id) = (NewTarget(hdr, t.W, t.H), t.W, t.H)
            Next
        Next
        ' D-10: the steady state keeps no adaptation history, so the last level's twin (id + 2 x parity, [0x143436360]) is never read
        ' back; the pass writes the target of parity 0.
        _levels = SseImageSpaceLaw.PyramidLevels(_rt1ASize.W, _rt1ASize.H, SseImageSpaceLaw.PyramidMinimum(False), 0)
        _mean = NewTarget(hdr, 1, 1)
        Dim b16 = SseImageSpaceLaw.TargetSize(&H16, w, h)
        ' a frame narrower or lower than 4 pixels has a 0-sized RT 0x16 in the engine; GL has no 0-sized texture: 1
        _bloomSize = (Math.Max(b16.W, 1), Math.Max(b16.H, 1))
        _rt16 = NewTarget(b16.Format, _bloomSize.W, _bloomSize.H)
        _rt18 = NewTarget(SseImageSpaceLaw.TargetSize(&H18, w, h).Format, _bloomSize.W, _bloomSize.H)
#If DEBUG Then
        _gateOnes = Tex(SizedInternalFormat.Rgba8, w, h)
        Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment0, _gateOnes, 0)
        Gl43.DrawBuffer(_fbo, DrawBufferMode.ColorAttachment0)
        Gl43.ClearFramebuffer(_fbo, ClearBuffer.Color, 0, New Single() {1.0F, 1.0F, 1.0F, 1.0F})
        Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment0, 0, 0)
        _gateAdapt = NewTarget(hdr, 1, 1)
#End If
        _w = w : _h = h
    End Sub

    ''' <summary>HDRDownSample4 (slot 4, 0x14153D26C..303): <paramref name="src"/> (<paramref name="srcW"/> x <paramref name="srcH"/>, FILT 1)
    ''' into <paramref name="dst"/> (RT 0x1A's size), SseImageSpaceLaw.DownSample4Constants.</summary>
    Private Sub DownSample4(engine As SseEnginePrograms, src As Integer, srcW As Integer, srcH As Integer, dst As Integer)
        Dim p = engine.ImageSpaceProgram(RecDownSample4)
        p.Use()
        Dim k = SseImageSpaceLaw.DownSample4Constants(srcW, srcH)
        p.SetVector4("Flags", k.Flags)
        p.SetVector4("BlurScale", k.BlurScale)
        p.SetVector4Array("BlurOffsets", k.Offsets)
        SseDynamicResolutionRows(p)
        Dim filt = 1
#If DEBUG Then
        ' ShadowGate --sse-post-law [sse-post-inputs]: the source read with FILT 0 instead of the slot's FILT 1.
        If Fo4GBufferConstants.GateMutantOn("post-sse-down4-filt0") Then filt = 0
#End If
        Pass(p, dst, _rt1ASize.W, _rt1ASize.H, {New ChainInput(0, src, 0, filt)})
    End Sub

    ''' <summary>One luminance pyramid from its RT 0x1A (0x14153D33D..4FB, the reset frame's form): the passes of _levels, the first RGB2Lum
    ''' (slot 5, input FILT 1), the next 16Lum (slot 6, input FILT 0), each with SseImageSpaceLaw.PyramidLevelConstants over its input's
    ''' actual size, its viewport the computed size. Returns the last level's texture.</summary>
    Private Function RunPyramid(engine As SseEnginePrograms, pyr As Dictionary(Of Integer, (Tex As Integer, W As Integer, H As Integer))) As Integer
        Dim input = pyr(&H1A)
        For Each lv In _levels
            Dim p = engine.ImageSpaceProgram(If(lv.First, RecRgb2Lum, Rec16Lum))
            p.Use()
            Dim k = SseImageSpaceLaw.PyramidLevelConstants(lv.First, input.W, input.H)
            p.SetVector4("Flags", k.Flags)
            p.SetVector4("BlurScale", k.BlurScale)
            p.SetVector4Array("BlurOffsets", k.Offsets)
            SseDynamicResolutionRows(p)
            Dim dst = pyr(lv.Id)
            Pass(p, dst.Tex, lv.W, lv.H, {New ChainInput(0, input.Tex, 0, If(lv.First, 1, 0))})
            input = dst
        Next
        Return input.Tex
    End Function

    ''' <summary>Runs the chain over the scene target's radiance and coverage (GL rows) into <paramref name="displayFbo"/> (see the class
    ''' summary). <paramref name="imgs"/> = the frame's image space (its IMGS: SseImageSpace); <paramref name="refractionNormals"/> = the
    ''' frame's refraction normals target (GL rows: EndD3dRowsStage turned it), 0 when the frame drew none; <paramref name="rows"/> = the
    ''' control's FrameRowMirror (the turn of the normals); <paramref name="setBackground"/> uploads the background's uniforms to
    ''' Fragment_Present; <paramref name="emptyVao"/> = the attribute-less VAO of the app's full-screen triangle;
    ''' <paramref name="keepMean"/> = the eye adapted to the frame before (its mean stays), for two frames compared under one exposure (PreviewControl.MeasureVisibleReach);
    ''' <paramref name="floorLayer"/> = the floor, part of the background (SceneTargets.FloorLayerTexture, GL rows), 0 when the frame has none.</summary>
    Public Sub Run(engine As SseEnginePrograms, app As ImageSpaceAppPrograms, imgs As SseImageSpace, sceneTex As Integer, coverageTex As Integer,
                   bgShadowTex As Integer, refractionNormals As Integer, rows As FrameRowMirror, displayFbo As Integer,
                   setBackground As Action(Of Shader_Base_Class), emptyVao As Integer, Optional keepMean As Boolean = False, Optional floorLayer As Integer = 0)
        Dim unpremultiply = app.Unpremultiply, actorInputs = app.ActorInputs, actorMean = app.ActorMean, present = app.Present
        Dim origen = Gl43.Origin                                     ' the caller's origin, restored after the chain
        ' The chain in D3D rows (ShadowGate --sse-refraction-rows mutant post-sse-rows-gl: the chain on GL rows).
        Dim turn = TurnRows("post-sse-rows-gl")
        Dim normals = refractionNormals
        If turn AndAlso refractionNormals <> 0 Then
            rows.CopyMirrored(refractionNormals, ImageTarget.Texture2D, _normalsD3d, SizedInternalFormat.Rgba8)
            normals = _normalsD3d
        End If
        Dim refraccion As Shader_Base_Class = Nothing
        Gl43.ClipControl(ClipOrigin.UpperLeft)
        Try
            ' 1. RT 1 and the actor's coverage (Fragment_Unpremultiply's o0 / o2; its o1 is Fallout 4's pyramid input, not attached here).
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment0, _rt1, 0)
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment2, _cov, 0)
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment3, _drawn, 0)
            Gl43.DrawBuffers(_fbo, 4, {DrawBuffersEnum.ColorAttachment0, DrawBuffersEnum.None, DrawBuffersEnum.ColorAttachment2, DrawBuffersEnum.ColorAttachment3})
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo)
            GL.Viewport(0, 0, _w, _h)
            unpremultiply.Use()
            unpremultiply.SetBool("turnRows", turn)
            Gl43.BindTextureUnit(0, TextureTarget.Texture2D, sceneTex) : Gl43.BindTextureUnit(1, TextureTarget.Texture2D, coverageTex)
            FullscreenPass.Draw(unpremultiply, emptyVao, 2)
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment2, 0, 0)
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment3, 0, 0)
            Dim drawn = _drawn
            ' 2. ISRefraction (effect id 1; IsActive = the frame's refraction normals): t0 RT 1 FILT 1, t1 RT 0xD FILT 0 -> RT 2.
            Dim source = _rt1
            If normals = 0 Then FreeRefraction()
            If normals <> 0 Then
                Dim refr = engine.ImageSpaceProgram(RecRefraction)
                refr.Use()
                refr.SetVector4("Tint", RefractionLaw.ImageSpaceConstants(True))
                SseDynamicResolutionRows(refr)
                Dim t1 = normals
#If DEBUG Then
                ' ShadowGate --sse-post-law [sse-post-inputs]'s directed mutant (rev-L7-1): ISRefraction's t1 bound to another target
                If Fo4GBufferConstants.GateMutantOn("post-sse-refr-t1-wrong") Then t1 = _cov
#End If
                Pass(refr, _rt2, _w, _h, {New ChainInput(0, _rt1, 0, 1), New ChainInput(1, t1, 0, 0)})
                source = _rt2
                RefractCoverage(app, refr, _rt1, _rt2, SseImageSpaceLaw.TargetSize(&H2, _w, _h).Format, coverageTex, normals, _w, _h, rows, turn, True)
                RefractWeight(refr, _cov, normals, _w, _h)
                drawn = RefractDrawn(refr, _drawn, normals, _w, _h, True)
                refraccion = refr
            End If
            ' 3. The HDR over its source. The actor's pyramid inputs from the source (decision P3: the mean of the image the bloom and the
            '    tonemap read).
            Dim pyrSource = source, pyrCoverage = _cov
#If DEBUG Then
            ' ShadowGate --sse-post-law [sse-post-mean]: the pyramids from RT 1 with refraction active / over the whole frame.
            If Fo4GBufferConstants.GateMutantOn("post-sse-mean-pre-refraction") Then pyrSource = _rt1
            If Fo4GBufferConstants.GateMutantOn("post-sse-mean-whole-frame") Then pyrCoverage = _gateOnes
#End If
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment0, _actor, 0)
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment1, _weight, 0)
            Gl43.DrawBuffers(_fbo, 2, {DrawBuffersEnum.ColorAttachment0, DrawBuffersEnum.ColorAttachment1})
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo)
            GL.Viewport(0, 0, _w, _h)
            actorInputs.Use()
            Gl43.BindTextureUnit(0, TextureTarget.Texture2D, pyrSource) : Gl43.BindTextureUnit(1, TextureTarget.Texture2D, pyrCoverage)
            FullscreenPass.Draw(actorInputs, emptyVao, 2)
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment1, 0, 0)
            ' HDRDownSample4 of the scene as drawn -> RT 0x1A (the bloom's input), and of the two pyramid inputs -> their RT 0x1A.
#If DEBUG Then
            ' ShadowGate --sse-post-law [sse-post-inputs] and --background-composition [bgc-bloom]'s mutant: the bloom of the scene divided by its weight
            If Fo4GBufferConstants.GateMutantOn("post-bloom-of-divided") Then drawn = source
            _gateBloomInput = drawn
#End If
            DownSample4(engine, drawn, _w, _h, _rt1A)
            DownSample4(engine, _actor, _w, _h, _pyrActor(&H1A).Tex)
            DownSample4(engine, _weight, _w, _h, _pyrWeight(&H1A).Tex)
            Dim lastActor = RunPyramid(engine, _pyrActor)
            Dim lastWeight = RunPyramid(engine, _pyrWeight)
            actorMean.Use()
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment0, _mean, 0)
            Gl43.DrawBuffer(_fbo, DrawBufferMode.ColorAttachment0)
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo)
            GL.Viewport(0, 0, 1, 1)
            Gl43.BindTextureUnit(0, TextureTarget.Texture2D, lastActor) : Gl43.BindTextureUnit(1, TextureTarget.Texture2D, lastWeight)
            If Not keepMean Then FullscreenPass.Draw(actorMean, emptyVao, 2)
#If DEBUG Then
            GateMeanOverrides()
            ' ShadowGate --sse-post-law [sse-post-order]: 16LightAdapt drawn (the adaptation the steady state does not run).
            If Fo4GBufferConstants.GateMutantOn("post-sse-adapt-run") Then GateRunLightAdapt(engine, imgs, lastActor)
#End If
            ' The bloom (effect id 0x17 + r, 0x14153D602..6FF; Setup 0x141583400, UpdateParams 0x1415836D0): radius [eff+0x90] = r + 1,
            ' [0x143698F10] = float(r + 1) written by the HDR's Render (0x14153D670..67A); pass 0 BrightPassBlur RT 0x1A (slot 1) + the
            ' mean (slot 3) -> RT 0x16 (slot 2), pass 1 Blur RT 0x16 -> RT 0x18 (slot 0); every slot FILT 0; the tables over RT 0x16's size.
            Dim r = SseImageSpaceLaw.BloomRadiusIndex(imgs.BloomBlurRadius)
            Dim radius = r + 1
            Dim weights = SseImageSpaceLaw.BloomWeights(radius, CSng(radius))
            Dim g = SseImageSpaceLaw.InvFrameBufferRange
            Dim bloomScale = imgs.BloomScale
#If DEBUG Then
            ' ShadowGate --sse-post-law [sse-post-subject]: BloomScale 0 - the frame without the bloom, its subject control.
            If Fo4GBufferConstants.GateMutantOn("post-sse-bloom-scale-zero") Then bloomScale = 0.0F
#End If
            Dim bright = engine.ImageSpaceProgram(BloomBrightPassRecords(r))
            bright.Use()
            bright.SetVector4("BlurBrightPass", SseImageSpaceLaw.BlurBrightPass(imgs.BloomThreshold, bloomScale, SseImageSpaceLaw.MapMenuOpenInPreview))
            bright.SetVector4("BlurScale", SseImageSpaceLaw.BlurScale(False, g))
            bright.SetVector4Array("BlurOffsets", SseImageSpaceLaw.BloomTaps(radius, weights, _bloomSize.W, _bloomSize.H, vertical:=True))
            SseDynamicResolutionRows(bright)
            Pass(bright, _rt16, _bloomSize.W, _bloomSize.H, {New ChainInput(0, _rt1A, 0, 0), New ChainInput(1, _mean, 0, 0)})
            Dim blur = engine.ImageSpaceProgram(BloomBlurRecords(r))
            blur.Use()
            blur.SetVector4("BlurScale", SseImageSpaceLaw.BlurScale(False, g))
            blur.SetVector4Array("BlurOffsets", SseImageSpaceLaw.BloomTaps(radius, weights, _bloomSize.W, _bloomSize.H, vertical:=False))
            SseDynamicResolutionRows(blur)
            Pass(blur, _rt18, _bloomSize.W, _bloomSize.H, {New ChainInput(0, _rt16, 0, 0)})
            ' The tonemap (0x14153D705..7BD; UpdateParams 0x14153D860): t0 "Image" = RT 0x18 FILT 1, t1 "Blend" = the source FILT 0, t2 "Avg"
            ' = the mean FILT 1; Flags 0 (0x14153D9E0..9F9); the display exponent cb12[42].x (15846 / 15848 read only .x of row 42: the
            ' records' asm).
            Dim toneRec = SseImageSpaceLaw.TonemapRecord(imgs.Fade.X)
            Dim tone = engine.ImageSpaceProgram(toneRec)
            tone.Use()
            tone.SetVector4("Flags", Vector4.Zero)
            tone.SetVector4("Param", SseImageSpaceLaw.TonemapParam(imgs.ReceiveBloomThreshold, imgs.White, SseImageSpaceLaw.UseFilmicExeDefault))
            tone.SetVector4("Cinematic", SseImageSpaceLaw.Cinematic(imgs.Saturation, imgs.Contrast, imgs.Brightness, SseImageSpaceLaw.MapMenuOpenInPreview))
            tone.SetVector4("Tint", SseImageSpaceLaw.Tint(imgs.TintColor, imgs.TintAmount))
            If toneRec = RecTonemapFade Then tone.SetVector4("Fade", SseImageSpaceLaw.FadeConstant(imgs.Fade))
            tone.SetVector4("scb12_42", New Vector4(SseImageSpaceLaw.Cb12Row42X, 0.0F, 0.0F, 0.0F))
            SseDynamicResolutionRows(tone)
            Dim t0Filt = 1
#If DEBUG Then
            ' ShadowGate --sse-post-law [sse-post-inputs]: the bloom read with FILT 0 instead of the slot's FILT 1.
            If Fo4GBufferConstants.GateMutantOn("post-sse-tone-t0-filt0") Then t0Filt = 0
#End If
            Pass(tone, _present, _w, _h, {New ChainInput(0, _rt18, 0, t0Filt), New ChainInput(1, source, 0, 0), New ChainInput(2, _mean, 0, 1)})
        Finally
            Gl43.ClipControl(origen)
        End Try
        ' 4. The preview's composite over the background, into the display target (GL rows).
        PresentFrame(present, _present, coverageTex, bgShadowTex, floorLayer, refraccion, normals, refractionNormals, displayFbo, setBackground, emptyVao, _w, _h, rows, turn, True)
    End Sub

#If DEBUG Then
    ''' <summary>DEBUG ONLY: the gates' replacement of the frame's mean (written right after ActorMean, so the bright pass and the tonemap
    ''' read it): ShadowGate --effect-exposure (Fo4GBufferConstants.GateAvgLumOverride: another frame's mean). The value goes in as the
    ''' three channels (R11G11B10 stores each).</summary>
    Private Sub GateMeanOverrides()
        Dim v = Fo4GBufferConstants.GateAvgLumOverride
        If Not v.HasValue Then Return
        Gl43.TexSubImage2D(_mean, TextureTarget.Texture2D, 0, 0, 0, 1, 1, PixelFormat.Rgb, PixelType.Float, New Single() {v.Value, v.Value, v.Value})
    End Sub

    ''' <summary>DEBUG ONLY, mutant post-sse-adapt-run: 16LightAdapt (slot 8, 15862) drawn into a scratch 1 x 1 - t0 the pyramid's last level
    ''' FILT 1, t1 the history (the mean) FILT 0, Flags 0, BlurScale of its input, the 16 taps, Param of SseImageSpaceLaw.LightAdaptParam
    ''' with no frame time (the steady state has none) - so ShadowGate's order rule sees the pass the chain must not draw.</summary>
    Private Sub GateRunLightAdapt(engine As SseEnginePrograms, imgs As SseImageSpace, lastLevel As Integer)
        Dim p = engine.ImageSpaceProgram(RecLightAdapt)
        p.Use()
        Dim k = SseImageSpaceLaw.PyramidLevelConstants(False, 1, 1)
        p.SetVector4("Flags", Vector4.Zero)
        p.SetVector4("BlurScale", k.BlurScale)
        p.SetVector4Array("BlurOffsets", k.Offsets)
        p.SetVector4("Param", SseImageSpaceLaw.LightAdaptParam(imgs.EyeAdaptSpeed, imgs.EyeAdaptStrength, 0.0F, False))
        SseDynamicResolutionRows(p)
        Pass(p, _gateAdapt, 1, 1, {New ChainInput(0, lastLevel, 0, 1), New ChainInput(1, _mean, 0, 0)})
    End Sub

    ''' <summary>DEBUG ONLY (ShadowGate --sse-character-light mutant sse-t11-frame, --sse-post-law [sse-post-mean]): the chain's mean of the last
    ''' frame read back (its .r; 0 before Ensure).</summary>
    Friend Function GateReadMean() As Single
        If _mean = 0 Then Return 0.0F
        Dim v(3) As Single
        GL.PixelStore(PixelStoreParameter.PackAlignment, 4)
        Gl43.GetTexImage(_mean, TextureTarget.Texture2D, 0, PixelFormat.Rgba, PixelType.Float, 16, v)
        Return v(0)
    End Function

    ''' <summary>GATE ONLY: the chain's targets of the last frame (ShadowGate --sse-post-law); rev-L7-1: NormalsD3d, the D3D-rows copy of the
    ''' frame's refraction normals ISRefraction's t1 reads when the chain runs on D3D rows (the gate judges t1 against it, or against the
    ''' frame's own normals texture on GL rows).</summary>
    Friend ReadOnly Property GateTextures As (Rt1 As Integer, Rt2 As Integer, Coverage As Integer, Actor As Integer, Weight As Integer, Rt1A As Integer, Mean As Integer, Rt16 As Integer, Rt18 As Integer, Present As Integer, NormalsD3d As Integer)
        Get
            Return (_rt1, _rt2, _cov, _actor, _weight, _rt1A, _mean, _rt16, _rt18, _present, _normalsD3d)
        End Get
    End Property
#End If

    Public Sub Free()
        FreeRefraction()
        For Each t In {_drawn, _rt1, _rt2, _cov, _actor, _weight, _normalsD3d, _present, _rt1A, _mean, _rt16, _rt18}
            If t <> 0 Then GL.DeleteTexture(t)
        Next
        For Each pyr In {_pyrActor, _pyrWeight}
            For Each l In pyr.Values : GL.DeleteTexture(l.Tex) : Next
            pyr.Clear()
        Next
#If DEBUG Then
        If _gateOnes <> 0 Then GL.DeleteTexture(_gateOnes) : _gateOnes = 0
        If _gateAdapt <> 0 Then GL.DeleteTexture(_gateAdapt) : _gateAdapt = 0
#End If
        _drawn = 0 : _rt1 = 0 : _rt2 = 0 : _cov = 0 : _actor = 0 : _weight = 0 : _normalsD3d = 0 : _present = 0 : _rt1A = 0 : _mean = 0 : _rt16 = 0 : _rt18 = 0
        _levels = Nothing
        If _fbo <> 0 Then GL.DeleteFramebuffer(_fbo) : _fbo = 0
        _w = 0 : _h = 0
    End Sub

    ''' <summary>Frees the frame's targets and the square (the context must be current; the samplers are the seat's).</summary>
    Public Sub FreeAll()
        Free()
        FreeIsmQuad()
    End Sub
End Class

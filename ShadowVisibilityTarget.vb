Option Strict On
Option Explicit On

Imports OpenTK.Graphics.OpenGL4

''' <summary>THE FRAME'S SHADOW VISIBILITY TARGET (shadows v3 §3.3 / §3.4; generalized from Skyrim SE's mask target, which it replaces): RGBA16_UNORM of the screen's
''' size, cleared to (1, 1, 1, 1) every frame, channel k = 1 - Darkness (1 - V_k) of light k of ShadowMapMath.LuzDelRig, written by the visibility pass
''' (PreviewModel.DrawShadowVisibility: one draw for the four lights) and read by the consumers, both games:
''' <list type="bullet">
''' <item>Fallout 4: the sun's shadowed PS through the APP pair (Fo4DFLightSource.AppShadowVisibilityRanges), the texel of its light's channel at gl_FragCoord.</item>
''' <item>Skyrim SE: the Lighting PS's t14 of light k (<see cref="ChannelView"/>: R swizzled from channel k, the read of the game's mask untouched) and the
''' composite 16004's t5 (<see cref="Texture"/>: its .x = channel 0, the key; D-S4-4).</item>
''' </list>
''' 16 bits: after the tonemap, at the bottom of a penumbra without ambient (preset "Full moon", x ~ 0.02) a step dv shows ~3.8 dv: 8 bits would leave ~4 codes
''' of the screen per step (banding), 16 bits 0.015 (v3 §3.4). The target is cleared whether or not a light casts: with nothing cast every channel reads 1.</summary>
Friend NotInheritable Class ShadowVisibilityTarget
    Implements IDisposable

    Private _tex, _fbo, _w, _h, _emptyVao As Integer
    ''' <summary>The bytes of one pixel of the target: RGBA16_UNORM, 4 x 2 (GL 4.6 Table 8.12). The rig dialog's memory notice reads it (v3 §10.5 #8).</summary>
    Friend Const BytesPerPixel As Integer = 8
    ''' <summary>Skyrim SE's facet gradient and n_s (shadows v3 E-F0-6, adenda 11 rev-f37: AppShadowGlsl.FacetGradientFormat of the screen, D3D rows) and the
    ''' z-prepass's framebuffer: the frame's depth renderbuffer
    ''' (the depth CopySceneDepth copies) and the gradient at AppShadowGlsl.FacetGradientBuffer (BeginSsePrepass). Fallout 4's gradient is its G-buffer's
    ''' (Fo4DeferredTargets.FacetGradientTexture).</summary>
    Private _facet, _fboPrepass, _facetW, _facetH As Integer
    ''' <summary>The generation (SceneTargets.Generation) of the depth attached to _fboPrepass; 0 = none.</summary>
    Private _prepassGeneration As Long
#If DEBUG Then
    ''' <summary>GATE ONLY: the attached renderbuffer's name (mutant prepass-depth-by-name).</summary>
    Private _gatePrepassDepth As Integer
#End If
    Private ReadOnly _channel(PreviewShadowSettings.MaxShadowLights - 1) As Integer
    ''' <summary>The control's sampler seat (the visibility pass's reads, 11e).</summary>
    Private ReadOnly _samplers As TextureSamplers

    Friend Sub New(samplers As TextureSamplers)
        _samplers = TextureSamplers.Requerida(samplers, NameOf(ShadowVisibilityTarget))
    End Sub

    ''' <summary>The control's sampler seat (the visibility pass binds its map read and its screen reads through it).</summary>
    Friend ReadOnly Property Samplers As TextureSamplers
        Get
            Return _samplers
        End Get
    End Property

    ''' <summary>The target's texture (Skyrim SE's composite t5; Fallout 4's APP pair; a gate's read back).</summary>
    Friend ReadOnly Property Texture As Integer
        Get
            Return _tex
        End Get
    End Property

    Friend ReadOnly Property Framebuffer As Integer
        Get
            Return _fbo
        End Get
    End Property

    ''' <summary>The view of channel <paramref name="k"/> with R taken from it (Skyrim SE's t14 of light k).</summary>
    Friend ReadOnly Property ChannelView(k As Integer) As Integer
        Get
            Return _channel(k)
        End Get
    End Property

    ''' <summary>An empty VAO: the visibility pass's full-screen triangle is attribute-less (Fo4DeferredAppSource.Vertex_Fullscreen, FullscreenPass.Draw).</summary>
    Friend ReadOnly Property EmptyVao As Integer
        Get
            ' made with the first reader (the GL context current: a frame's pass): the debug view of the visibility (shadows v3 §10.6) can draw before any Ensure
            If _emptyVao = 0 Then _emptyVao = GL.GenVertexArray()
            Return _emptyVao
        End Get
    End Property

    ''' <summary>The target for a screen of <paramref name="w"/> x <paramref name="h"/>: created, or recreated with its views when the size changes.</summary>
    Friend Function Ensure(w As Integer, h As Integer) As Boolean
        If w <= 0 OrElse h <= 0 Then Return False
        If _emptyVao = 0 Then _emptyVao = GL.GenVertexArray()
        If _tex <> 0 AndAlso w = _w AndAlso h = _h Then Return True
        FreeTarget()
        _tex = Gl43.CreateTexture(TextureTarget.Texture2D)
        Gl43.TexStorage2D(_tex, TextureTarget2d.Texture2D, 1, SizedInternalFormat.Rgba16, w, h)    ' BytesPerPixel bytes a pixel
        Gl43.TexParameter(_tex, TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, CInt(TextureMinFilter.Linear))
        Gl43.TexParameter(_tex, TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, CInt(TextureMagFilter.Linear))
        Gl43.TexParameter(_tex, TextureTarget.Texture2D, TextureParameterName.TextureWrapS, CInt(TextureWrapMode.ClampToEdge))
        Gl43.TexParameter(_tex, TextureTarget.Texture2D, TextureParameterName.TextureWrapT, CInt(TextureWrapMode.ClampToEdge))
        Dim canales = {All.Red, All.Green, All.Blue, All.Alpha}
        For k = 0 To _channel.Length - 1
            _channel(k) = GL.GenTexture()
            GL.TextureView(_channel(k), TextureTarget.Texture2D, _tex, PixelInternalFormat.Rgba16, 0, 1, 0, 1)
            GL.BindTexture(TextureTarget.Texture2D, _channel(k))
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureSwizzleR, CInt(canales(k)))
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, CInt(TextureMinFilter.Linear))
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, CInt(TextureMagFilter.Linear))
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, CInt(TextureWrapMode.ClampToEdge))
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, CInt(TextureWrapMode.ClampToEdge))
            GL.BindTexture(TextureTarget.Texture2D, 0)
        Next
        Dim prev = GL.GetInteger(GetPName.FramebufferBinding)
        _fbo = GL.GenFramebuffer()
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo)
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, _tex, 0)
        GL.DrawBuffer(DrawBufferMode.ColorAttachment0)
        Dim status = GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer)
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, prev)
        If status <> FramebufferErrorCode.FramebufferComplete Then
            Logger.Log($"[SHADOW-VISIBILITY] incomplete framebuffer ({status}) at {w}x{h}")
            FreeTarget()
            Return False
        End If
        _w = w : _h = h
        Return True
    End Function

    ''' <summary>Skyrim SE's facet gradient (BeginSsePrepass), read by the visibility pass; 0 before the first prepass.</summary>
    Friend ReadOnly Property SseFacetGradient As Integer
        Get
            Return _facet
        End Get
    End Property

    ''' <summary>SKYRIM SE'S Z-PREPASS FRAMEBUFFER, bound (shadows v3 E-F0-6: the prepass writes the depth CopySceneDepth copies, so it writes the facet gradient
    ''' the visibility pass reads with it): <paramref name="depthRenderbuffer"/> - the frame's depth/stencil, the one the frame's framebuffers share (SceneTargets)
    ''' - as its depth and the gradient at AppShadowGlsl.FacetGradientBuffer, the only draw buffer (location FacetGradientBuffer -&gt; that attachment; the
    ''' engine PS's own output 0 has none: the prepass writes no colour, 0x1415390EC), the gradient cleared to 0. Created, or recreated with the screen's size and
    ''' re-attached when <paramref name="generation"/> (SceneTargets.Generation: which targets that renderbuffer is of) changes. Its name does not tell: GL gives the
    ''' name of a deleted object again (GL 4.3 5.1.2), and a framebuffer keeps a deleted attachment alive. False (nothing bound) when the framebuffer is incomplete; the caller binds its frame framebuffer again after
    ''' the prepass.</summary>
    Friend Function BeginSsePrepass(depthRenderbuffer As Integer, generation As Long, w As Integer, h As Integer) As Boolean
        If w <= 0 OrElse h <= 0 OrElse depthRenderbuffer = 0 Then Return False
        If _facet = 0 OrElse w <> _facetW OrElse h <> _facetH Then
            FreePrepass()
            _facet = Gl43.CreateTexture(TextureTarget.Texture2D)
            Gl43.TexStorage2D(_facet, TextureTarget2d.Texture2D, 1, AppShadowGlsl.FacetGradientFormat, w, h)
            _fboPrepass = Gl43.CreateFramebuffer()
            Gl43.FramebufferTexture(_fboPrepass, CType(FramebufferAttachment.ColorAttachment0 + AppShadowGlsl.FacetGradientBuffer, FramebufferAttachment), _facet, 0)
            Gl43.DrawBuffers(_fboPrepass, AppShadowGlsl.FacetGradientBuffer + 1, Enumerable.Range(0, AppShadowGlsl.FacetGradientBuffer + 1).Select(
                Function(i) If(i = AppShadowGlsl.FacetGradientBuffer, CType(DrawBuffersEnum.ColorAttachment0 + i, DrawBuffersEnum), DrawBuffersEnum.None)).ToArray())
            _facetW = w : _facetH = h
        End If
        Dim reatar = generation <> _prepassGeneration
#If DEBUG Then
        ' GATE (ShadowGate --paint-reentry, subject mutant): the attachment decided by the renderbuffer's name.
        If Fo4GBufferConstants.GateMutantOn("prepass-depth-by-name") Then reatar = depthRenderbuffer <> _gatePrepassDepth
        _gatePrepassDepth = depthRenderbuffer
#End If
        If reatar Then
            Gl43.FramebufferRenderbuffer(_fboPrepass, FramebufferAttachment.DepthStencilAttachment, RenderbufferTarget.Renderbuffer, depthRenderbuffer)
            _prepassGeneration = generation
        End If
        If Gl43.CheckFramebufferStatus(_fboPrepass, FramebufferTarget.Framebuffer) <> FramebufferStatus.FramebufferComplete Then Return False
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fboPrepass)
        GL.Viewport(0, 0, w, h)
        GL.ColorMask(AppShadowGlsl.FacetGradientBuffer, True, True, True, True)        ' a clear honours the colour mask (GL 4.3 17.4.3)
        Gl43.ClearFramebuffer(_fboPrepass, ClearBuffer.Color, AppShadowGlsl.FacetGradientBuffer, New Single() {0.0F, 0.0F, 0.0F, 0.0F})
        Return True
    End Function

    ''' <summary>THE VISIBILITY PASS (shadows v3 §3.1 (3); AppShadowGlsl.Fragment_ShadowVisibility): one full-screen draw into this target (ensured and cleared by
    ''' the caller this frame) with the frame's depth <paramref name="depth"/> (D24S8 sampled as depth), its facet gradient <paramref name="gradient"/> and the maps
    ''' <paramref name="maps"/> (ShadowMapTarget's array, read through the sampler row app-shadow-gather), POINT reads of the two screen textures (texelFetch).
    ''' The program's uniforms are the caller's (PreviewModel.DrawShadowVisibility). Leaves this target's framebuffer bound: the caller binds its own again.</summary>
    Friend Sub Draw(program As Shader_Base_Class, depth As Integer, gradient As Integer, maps As Integer)
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo)
        GL.Viewport(0, 0, _w, _h)
        GL.ColorMask(0, True, True, True, True)
        Gl43.BindTextureUnit(AppShadowGlsl.VisibilityDepthUnit, TextureTarget.Texture2D, depth)
        _samplers.BindTo("shadow-visibility-depth", AppShadowGlsl.VisibilityDepthUnit, 0, 0, 0.0F, TextureSamplers.HasMips(depth, TextureTarget.Texture2D))
        Gl43.BindTextureUnit(AppShadowGlsl.VisibilityGradientUnit, TextureTarget.Texture2D, gradient)
        _samplers.BindTo("shadow-visibility-gradient", AppShadowGlsl.VisibilityGradientUnit, 0, 0, 0.0F, TextureSamplers.HasMips(gradient, TextureTarget.Texture2D))
        Gl43.BindTextureUnit(AppShadowGlsl.VisibilityMapsUnit, TextureTarget.Texture2DArray, maps)
        _samplers.BindAppShadowGatherTo("shadow-visibility-maps", AppShadowGlsl.VisibilityMapsUnit)
        FullscreenPass.Draw(program, _emptyVao, AppShadowGlsl.VisibilityMapsUnit + 1)
        For u = 0 To AppShadowGlsl.VisibilityMapsUnit : GL.BindSampler(u, 0) : Next
    End Sub

#If DEBUG Then
    ''' <summary>GATE ONLY: the target's texels as the GPU holds them - RGBA16_UNORM, 4 UShort per texel (channel k = light k), its rows as stored (the frame's D3D
    ''' rows) - the one read of the gates (PreviewModel.GateWriteShadowTrace, ShadowGate's Harness.LeerVisibilidad). Nothing before the
    ''' target exists.</summary>
    Friend Function GateRead() As UShort()
        If _tex = 0 Then Return Nothing
        Dim m(_w * _h * 4 - 1) As UShort
        Gl43.GetTexImage(_tex, TextureTarget.Texture2D, 0, OpenTK.Graphics.OpenGL4.PixelFormat.Rgba, PixelType.UnsignedShort, m.Length * 2, m)
        Return m
    End Function

    ''' <summary>GATE ONLY (veredicto F0 r2 adenda 21 point 2, rev-f62): the frame's depth <paramref name="depth"/> as the visibility pass reads it - the same
    ''' texture on the pass's unit (AppShadowGlsl.VisibilityDepthUnit) through the pass's sampler ("shadow-visibility-depth", <see cref="Draw"/>'s bind),
    ''' read by <paramref name="program"/> (AppShadowGlsl.GateDepthAsPassFragment: the pass's texelFetch) into an R32UI target of this target's size: per
    ''' pixel the bits of the float the pass reads, rows as stored (the frame's D3D rows). The framebuffer, the viewport, the depth test / write and the
    ''' blend are put back. Nothing before the target exists.</summary>
    Friend Function GateReadDepthAsPass(program As Shader_Base_Class, depth As Integer) As UInteger()
        If _tex = 0 OrElse depth = 0 Then Return Nothing
        Dim prevFbo = GL.GetInteger(GetPName.FramebufferBinding)
        Dim vp(3) As Integer
        GL.GetInteger(GetPName.Viewport, vp)
        Dim depthTest = GL.IsEnabled(EnableCap.DepthTest), blend = GL.IsEnabled(EnableCap.Blend)
        Dim depthMask As Boolean
        GL.GetBoolean(GetPName.DepthWritemask, depthMask)
        Dim tex = Gl43.CreateTexture(TextureTarget.Texture2D)
        Gl43.TexStorage2D(tex, TextureTarget2d.Texture2D, 1, SizedInternalFormat.R32ui, _w, _h)
        Dim fbo = Gl43.CreateFramebuffer()
        Gl43.FramebufferTexture(fbo, FramebufferAttachment.ColorAttachment0, tex, 0)
        Gl43.DrawBuffers(fbo, 1, {DrawBuffersEnum.ColorAttachment0})
        Dim bits As UInteger() = Nothing
        If Gl43.CheckFramebufferStatus(fbo, FramebufferTarget.Framebuffer) = FramebufferStatus.FramebufferComplete Then
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, fbo)
            GL.Viewport(0, 0, _w, _h)
            GL.ColorMask(0, True, True, True, True)
            program.Use()
            Gl43.BindTextureUnit(AppShadowGlsl.VisibilityDepthUnit, TextureTarget.Texture2D, depth)
            _samplers.BindTo("shadow-visibility-depth", AppShadowGlsl.VisibilityDepthUnit, 0, 0, 0.0F, TextureSamplers.HasMips(depth, TextureTarget.Texture2D))
            FullscreenPass.Draw(program, _emptyVao, AppShadowGlsl.VisibilityDepthUnit + 1)
            GL.BindSampler(AppShadowGlsl.VisibilityDepthUnit, 0)
            ReDim bits(_w * _h - 1)
            Gl43.GetTexImage(tex, TextureTarget.Texture2D, 0, OpenTK.Graphics.OpenGL4.PixelFormat.RedInteger, PixelType.UnsignedInt, bits.Length * 4, bits)
        Else
            Logger.Log("[SHADOW-VISIBILITY] gate: the R32UI target of the depth as the pass reads it is incomplete")
        End If
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, prevFbo)
        GL.Viewport(vp(0), vp(1), vp(2), vp(3))
        If depthTest Then GL.Enable(EnableCap.DepthTest) Else GL.Disable(EnableCap.DepthTest)
        If blend Then GL.Enable(EnableCap.Blend) Else GL.Disable(EnableCap.Blend)
        GL.DepthMask(depthMask)
        GL.DeleteFramebuffer(fbo)
        GL.DeleteTexture(tex)
        Return bits
    End Function
#End If

    ''' <summary>The target cleared to (1, 1, 1, 1): every channel lit (v3 §3.4, every frame; with nothing cast, what every reader takes).</summary>
    Friend Sub Clear()
        GL.ColorMask(0, True, True, True, True)                    ' a clear honours the colour mask (GL 4.3 17.4.3)
        Gl43.ClearFramebuffer(_fbo, ClearBuffer.Color, 0, New Single() {1.0F, 1.0F, 1.0F, 1.0F})
    End Sub

    Private Sub FreeTarget()
        If _fbo <> 0 Then GL.DeleteFramebuffer(_fbo) : _fbo = 0
        For k = 0 To _channel.Length - 1
            If _channel(k) <> 0 Then GL.DeleteTexture(_channel(k)) : _channel(k) = 0
        Next
        If _tex <> 0 Then GL.DeleteTexture(_tex) : _tex = 0
        _w = 0 : _h = 0
    End Sub

    Private Sub FreePrepass()
        If _fboPrepass <> 0 Then GL.DeleteFramebuffer(_fboPrepass) : _fboPrepass = 0
        If _facet <> 0 Then GL.DeleteTexture(_facet) : _facet = 0
        _prepassGeneration = 0 : _facetW = 0 : _facetH = 0
#If DEBUG Then
        _gatePrepassDepth = 0
#End If
    End Sub

    ''' <summary>Every GL object deleted (the context current).</summary>
    Friend Sub Free()
        FreeTarget()
        FreePrepass()
        If _emptyVao <> 0 Then GL.DeleteVertexArray(_emptyVao) : _emptyVao = 0
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Free()
    End Sub
End Class

''' <summary>The visibility pass's program (shadows v3 §3.3: AppShadowGlsl.Fragment_ShadowVisibility on the app's full-screen triangle, Fo4DeferredAppSource
''' .Vertex_Fullscreen); a slot of the control (PreviewControl.SharedShadowVisibilityShader).</summary>
Public Class ShadowVisibility_Shader_Class
    Inherits Shader_Base_Class
    ''' <summary>F9: the program's spec (ProgramCatalog and the slot read it).</summary>
    Friend Shared ReadOnly Spec As ProgramSpec = SpecOf(Fo4DeferredAppSource.Vertex_Fullscreen, AppShadowGlsl.GateFragmentShadowVisibilityMutants(AppShadowGlsl.Fragment_ShadowVisibility))
    ''' <summary>F9: the program already built from Spec.</summary>
    Friend Sub New(programId As Integer)
        MyBase.New(programId, Spec)
    End Sub
End Class


''' <summary>THE DEBUG VIEW OF THE SHADOW VISIBILITY's program (AppShadowGlsl.Fragment_ShadowVisibilityView on the app's full-screen triangle, shadows v3 §10.6): a
''' slot of the control (PreviewControl.SharedShadowVisibilityViewShader), drawn by PreviewControl.DrawShadowVisibilityView at the end of a frame view's frame.</summary>
Public Class ShadowVisibilityView_Shader_Class
    Inherits Shader_Base_Class
    ''' <summary>F9: the program's spec (ProgramCatalog and the slot read it).</summary>
    Friend Shared ReadOnly Spec As ProgramSpec = SpecOf(Fo4DeferredAppSource.Vertex_Fullscreen, AppShadowGlsl.Fragment_ShadowVisibilityView)
    ''' <summary>F9: the program already built from Spec.</summary>
    Friend Sub New(programId As Integer)
        MyBase.New(programId, Spec)
    End Sub
End Class

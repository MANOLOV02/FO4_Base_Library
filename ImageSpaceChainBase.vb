Imports OpenTK.Graphics.OpenGL4
Imports OpenTK.Mathematics

''' <summary>The app's own passes of both games' post (Fo4ImageSpaceChain, SseImageSpaceChain), outside the engine's programs (S4 F4.1: the
''' FO4 ones become both games', the decisions of the PLAN for FO4 rule in SSE by the user's order of 28-oct). ASCII only (GLSL).</summary>
Friend Module ImageSpaceAppSource
    ''' <summary>THE ENGINE'S SCENE FROM THE PREVIEW'S (decisions of the PLAN, ola 4, P3 / P5 of D:\WinTmp\rc\ola4\post\post.md 6): the
    ''' scene target holds the radiance premultiplied by the composite's coverage (r) and the actor's coverage (g) (SceneTargets,
    ''' rev-19); the engine's RT 1 is the radiance itself. o0 = RT 1 = radiance / coverage (0 where nothing was drawn: the background
    ''' is UI, composited after the post); o1 = RT 1 x the actor's coverage and o2 = the actor's coverage (actorInputs): the two inputs of
    ''' the luminance pyramids the mean of the actor's pixels is the ratio of (decision P3: "only the actor, with the engine's box
    ''' pyramid"). Every pixel of the target is written (texelFetch at gl_FragCoord: the same texel whatever the clip origin).
    ''' <para>turnRows (S4 F4.5, D-S4-5 / D-S4-5b and the SSE chain): the scene and the coverage reach the post in GL rows (EndD3dRowsStage)
    ''' and the engine's programs read and write their targets in D3D rows (row 0 = top, s4_re 7): output row y reads input row H - 1 - y,
    ''' so the chain's targets hold D3D rows. False = the rows as they come (ImageSpaceChainBase.GateNoRowTurn, the A/B of S4 F4.1).</para></summary>
    Friend Const Fragment_Unpremultiply As String = "#version 430
layout(binding = 0) uniform sampler2D texScene;
layout(binding = 1) uniform sampler2D texCoverage;
uniform bool turnRows;
layout(location = 0) out vec4 oScene;
layout(location = 1) out vec4 oActor;
layout(location = 2) out vec4 oWeight;
" & ActorInputs_Helper & "
void main()
{
    ivec2 p = ivec2(gl_FragCoord.xy);
    if (turnRows) p.y = textureSize(texScene, 0).y - 1 - p.y;
    vec4 cov = texelFetch(texCoverage, p, 0);
    vec3 c = cov.r > 0.0 ? texelFetch(texScene, p, 0).rgb / cov.r : vec3(0.0);
    oScene = vec4(c, 1.0);
    actorInputs(c, cov.ga, oActor, oWeight);
}
"

    ''' <summary>THE ACTOR'S INPUTS OF THE LUMINANCE PYRAMIDS OVER ANY HDR SOURCE (decision P3, S4 F4.5: Skyrim SE's mean is taken after
    ''' ISRefraction, from the HDR source of the chain - RT 2 or RT 1): actorInputs(src, g) = (src x g.y, g.x) with g.x the actor's coverage
    ''' and g.y = g.x x the pixel's final weight / its accumulated one (SceneComposition.Weights_Glsl; equal but in a partly covered pixel with
    ''' light added over it), so the light the mean takes is the scene's x g / W whatever weight the pixel is divided by.
    ''' One function, the app's, used by Fragment_ActorInputs (Skyrim SE, over its RT) and Fragment_Unpremultiply (Fallout 4, over c in
    ''' float before the R11G11B10 of RT 1: user decision P-S4-6 "dejar FO4 como hoy"), as BackgroundFadeSource.Fade_Helper is a function
    ''' the passes include.</summary>
    Friend Const ActorInputs_Helper As String = "
void actorInputs(vec3 src, vec2 g, out vec4 actor, out vec4 weight)
{
    actor = vec4(src * g.y, 1.0);
    weight = vec4(g.x, g.y, g.x, 1.0);   // r and g: the 6-bit mantissas of R11F_G11F_B10F, the same bits when equal
}
"

    ''' <summary>The pass that writes the two pyramid inputs from the chain's HDR source (t0) and the composite's coverage (t1 = Fragment_Unpremultiply's
    ''' o2, r and g = actorInputs' g.x and g.y): o0 and o1 of actorInputs. Every pixel written (texelFetch at gl_FragCoord).</summary>
    Friend Const Fragment_ActorInputs As String = "#version 430
layout(binding = 0) uniform sampler2D texSource;
layout(binding = 1) uniform sampler2D texCoverage;
layout(location = 0) out vec4 oActor;
layout(location = 1) out vec4 oWeight;
" & ActorInputs_Helper & "
void main()
{
    ivec2 p = ivec2(gl_FragCoord.xy);
    actorInputs(texelFetch(texSource, p, 0).rgb, texelFetch(texCoverage, p, 0).rg, oActor, oWeight);
}
"

    ''' <summary>THE MEAN LUMINANCE OF THE ACTOR'S PIXELS (decision P3, app): the 1 x 1 level of the actor's radiance pyramid over the
    ''' 1 x 1 level of its coverage pyramid (both the engine's box pyramid); 0 without an actor pixel (the exposure law then takes it to
    ''' AutoExposureMax: MiddleGray / (0 + 0.001) clamped). Written where the engine's eye adaptation leaves its result (the tonemap's
    ''' t2 Avg, the bright pass's t1), in that level's format.</summary>
    Friend Const Fragment_ActorMean As String = "#version 430
layout(binding = 0) uniform sampler2D texActor;
layout(binding = 1) uniform sampler2D texWeight;
layout(location = 0) out vec4 oMean;
void main()
{
    float a = texelFetch(texActor, ivec2(0), 0).x;
    float w = texelFetch(texWeight, ivec2(0), 0).x;
    oMean = vec4(w > 0.0 ? a / w : 0.0);
}
"

    ''' <summary>THE PREVIEW'S COMPOSITE (declared, not engine: the background is UI): the presented image of the post - display values
    ''' in an RGBA8 target as the engine's presentation RT (post.md 2.6) - over the preview's background (with target 2 of SceneTargets:
    ''' the ground's shadow and the draws that multiply by colour) by the one composition law (SceneComposition.Present_Glsl). turnRows: the presented image is in the chain's D3D
    ''' rows (Fragment_Unpremultiply's turn) and the display, the coverage and the background in GL rows - display row y reads the
    ''' presented row H - 1 - y.</summary>
    Friend Const Fragment_Present As String = "#version 430
out vec4 FragColor;
" & BackgroundFadeSource.Fade_Helper & "
layout(binding = 0) uniform sampler2D texPresent;
layout(binding = 1) uniform sampler2D texCoverage;
layout(binding = 2) uniform sampler2D texBgShadow;
uniform bool turnRows;
" & SceneComposition.Present_Glsl & "
void main()
{
    ivec2 p = ivec2(gl_FragCoord.xy);
    vec4 cov = texelFetch(texCoverage, p, 0);
    vec3 bg = backgroundAt(gl_FragCoord.xy) * texelFetch(texBgShadow, p, 0).rgb;
    ivec2 q = p;
    if (turnRows) q.y = textureSize(texPresent, 0).y - 1 - q.y;
    vec3 o = texelFetch(texPresent, q, 0).rgb;
    FragColor = vec4(appCompose(bg, o, cov), 1.0);
}
"
End Module

''' <summary>WHAT BOTH GAMES' IMAGE-SPACE CHAINS SHARE (S4 F4.1, one seat): the pass (a program into one target with its inputs, each
''' with the engine's sampler pair (ADDR, FILT) bound through the control's TextureSamplers - rev-48 / 11d / 11g), the targets' textures,
''' the ImageSpaceManager's geometry of each game (the square of Skyrim SE, DrawIsmQuad; the triangle of Fallout 4, DrawIsmTriangle) and the
''' Debug observer of every pass (GatePassDone). Its owners: the two post chains, the SAO's targets (SseSaoTargets) and the direct frame's
''' ISRefraction (RefractionTargets, S4 F4.6).</summary>
Friend MustInherit Class ImageSpaceChainBase

    ''' <summary>One input of a pass: the texture at <see cref="Unit"/> and the engine's sampler pair the effect passes for it (ADDR = the
    ''' input descriptor's +0x20, FILT = its +0x1C; FO4 0x1422535D0, SSE the slot tables 0x1420CFCBC / 0x1420CFCFC).</summary>
    Friend Structure ChainInput
        Public Unit As Integer
        Public Texture As Integer
        Public Addr As Integer
        Public Filt As Integer
        Public Sub New(unit As Integer, texture As Integer, addr As Integer, filt As Integer)
            Me.Unit = unit : Me.Texture = texture : Me.Addr = addr : Me.Filt = filt
        End Sub
        ''' <summary>FILT other than 0 (POINT): the observers that print the filter as "linear" / "point".</summary>
        Public ReadOnly Property Linear As Boolean
            Get
                Return Filt <> 0
            End Get
        End Property
    End Structure

    ''' <summary>The control's sampler seat (TextureSamplers.Requerida: Nothing throws).</summary>
    Protected ReadOnly Samplers As TextureSamplers
    ''' <summary>The framebuffer every pass draws into (colour attachment 0 = the pass's target); made by the derived chain's Ensure.</summary>
    Protected _fbo As Integer

    Protected Sub New(samplers As TextureSamplers)
        Me.Samplers = TextureSamplers.Requerida(samplers, [GetType]().Name)
    End Sub

    ''' <summary>A single-level 2D texture of <paramref name="fmt"/>, <paramref name="w"/> x <paramref name="h"/> (the chain's render targets).</summary>
    Protected Shared Function Tex(fmt As SizedInternalFormat, w As Integer, h As Integer) As Integer
        Dim t = Gl43.CreateTexture(TextureTarget.Texture2D)
        Gl43.TexStorage2D(t, TextureTarget2d.Texture2D, 1, fmt, w, h)
        Return t
    End Function

    ''' <summary>The geometry of the chain's passes, drawn by <see cref="Pass"/>: FO4 the ImageSpaceManager's triangle (ISM + 0x28,
    ''' DrawIsmTriangle), SSE the square (ISM + 0x48, DrawIsmQuad).</summary>
    Protected MustOverride Sub DrawGeometry()

    ''' <summary>The site name the binds of this chain report to TextureSamplers.GateBound.</summary>
    Protected MustOverride ReadOnly Property SamplerSite As String

    ''' <summary>Draws image-space program <paramref name="p"/> into <paramref name="target"/> (w x h, colour attachment 0) with
    ''' <paramref name="inputs"/>, the chain's geometry, no depth, no blend; each input's sampler is the seat's object of its (ADDR, FILT)
    ''' for that texture (TextureSamplers.BindTo), computed at the bind. <paramref name="site"/> = the site the binds report to
    ''' TextureSamplers.GateBound (Nothing = the chain's <see cref="SamplerSite"/>): one owner that draws the passes of several engine
    ''' objects names each object's passes apart (SseSaoTargets: the SAO block, ISSnowSSS, the composite).</summary>
    Protected Sub Pass(p As Shader_Base_Class, target As Integer, w As Integer, h As Integer, inputs As ChainInput(), Optional site As String = Nothing)
        Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment0, target, 0)
        Gl43.DrawBuffer(_fbo, DrawBufferMode.ColorAttachment0)
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo)
        GL.Viewport(0, 0, w, h)
        For Each i In inputs
            Gl43.BindTextureUnit(i.Unit, TextureTarget.Texture2D, i.Texture)
            Dim filt = i.Filt
#If DEBUG Then
            ' ShadowGate --fo4-chain-ab [fo4-chain-ab]: every input with the seat's FILT 1 object instead of its own pair.
            If Fo4GBufferConstants.GateMutantOn("chain-base-sampler-seeded") Then filt = 1
#End If
            Samplers.BindTo(If(site, SamplerSite), i.Unit, i.Addr, filt, 0.0F, TextureSamplers.HasMips(i.Texture, TextureTarget.Texture2D))
        Next
        GL.Disable(EnableCap.DepthTest) : GL.DepthMask(False) : GL.Disable(EnableCap.Blend) : GL.Disable(EnableCap.CullFace)
        GL.ColorMask(True, True, True, True)
        DrawGeometry()
#If DEBUG Then
        GatePassDone?.Invoke(p, target, w, h, inputs)
#End If
        For Each i In inputs : Gl43.UnbindTextureUnit(i.Unit) : GL.BindSampler(i.Unit, 0) : Next
    End Sub

#If DEBUG Then
    ''' <summary>DEBUG ONLY (ShadowGate --fo4-post-law, --sse-post-law, --fo4-post-scenes --dump-passes, --fo4-chain-ab): called after each
    ''' pass's draw with its program, target, size and inputs, the inputs still bound - the gates' observer of the chains. Nothing in the
    ''' app. The bound samplers' state is read through TextureSamplers.GateBound.</summary>
    Friend Shared GatePassDone As Action(Of Shader_Base_Class, Integer, Integer, Integer, ChainInput())

    ''' <summary>DEBUG ONLY (ShadowGate --fo4-chain-ab, S4 F4.1 / F7 (1)): True = the chains do not turn the rows between GL's order and
    ''' D3D's (the turns of S4 F4.5: Unpremultiply / Present and the refraction normals), so the chain on the common base is compared
    ''' with the base build's dump pass by pass, bit for bit. The gate sets it and restores it in a Finally; nothing in the app.</summary>
    Friend Shared GateNoRowTurn As Boolean

    ''' <summary>DEBUG ONLY (ShadowGate --ab-rows [fo4-rows-ab reverse], S4 F4.5, coordinator 17-nov point 1): True = every vertical tap
    ''' offset of the chain's own tap tables uploaded with its y negated (TapRows), so the chain run without the row turn
    ''' (GateNoRowTurn) visits, tap by tap in the asm's order, the mirrored texels of the ones the turned chain visits: the same sums in
    ''' the same order over the mirrored rows. The gate sets it and restores it in a Finally; nothing in the app.</summary>
    Friend Shared GateTapsRowMirrored As Boolean
#End If

    ''' <summary>The tap table <paramref name="taps"/> (x, y, weight, 0 per row) as the chain uploads it: the table itself, but under the
    ''' Debug A/B's GateTapsRowMirrored (each non-zero y negated).</summary>
    Protected Shared Function TapRows(taps As Vector4()) As Vector4()
#If DEBUG Then
        If GateTapsRowMirrored Then Return taps.Select(Function(t) New Vector4(t.X, If(t.Y = 0.0F, t.Y, -t.Y), t.Z, t.W)).ToArray()
#End If
        Return taps
    End Function

    ''' <summary>Whether this frame's chain turns the rows between GL's order and D3D's (S4 F4.5: D-S4-5 / D-S4-5b for Fallout 4, the SSE
    ''' chain): always, but under the Debug A/B (GateNoRowTurn) and the chain's own mutant <paramref name="mutant"/> (ShadowGate
    ''' --sse-refraction-rows [refraction-rows]: the chain on GL rows, the vertical displacement mirrored).</summary>
    Protected Shared Function TurnRows(mutant As String) As Boolean
#If DEBUG Then
        If GateNoRowTurn OrElse Fo4GBufferConstants.GateMutantOn(mutant) Then Return False
#End If
        Return True
    End Function

    ' ---- the ImageSpaceManager's square of Skyrim SE (ISM + 0x48) ----

    Private _quadVao, _quadVbo, _quadEbo As Integer

    ''' <summary>The ImageSpaceManager's geometry of Skyrim SE: RenderEffect 0x1414EE060 draws [ISM + ([ISM+0x58] ? 0x50 : 0x48)] with
    ''' [ISM+0x58] = 0 from the ctor 0x1414ED3ED (0x1414EE13C..15A): the square made by 0x141017BB0 at 0x1414ED75D - 4 vertices
    ''' (-1, 1, 0) uv (0, 0), (-1, -1, 0) uv (0, 1), (1, -1, 0) uv (1, 1), (1, 1, 0) uv (1, 0) (0x141B3D4A0, 0x141B3D4B0, 0x141914600; uv
    ''' 0x1417EAB80, 0x14181FE60), indices (0, 1, 2) (0, 2, 3) (0x1414ED6DF..6FC). Position at location 0 (xyz), uv at 1, the tail's
    ''' pass-through VS (o0 = (v0.xyz, 1), o1 = v1.xy).</summary>
    Protected Sub DrawIsmQuad()
        If _quadVao = 0 Then
            _quadVao = GL.GenVertexArray() : _quadVbo = GL.GenBuffer() : _quadEbo = GL.GenBuffer()
            GL.BindVertexArray(_quadVao)
            GL.BindBuffer(BufferTarget.ArrayBuffer, _quadVbo)
            Dim v = {-1.0F, 1.0F, 0.0F, 0.0F, 0.0F, -1.0F, -1.0F, 0.0F, 0.0F, 1.0F, 1.0F, -1.0F, 0.0F, 1.0F, 1.0F, 1.0F, 1.0F, 0.0F, 1.0F, 0.0F}
            GL.BufferData(BufferTarget.ArrayBuffer, v.Length * 4, v, BufferUsageHint.StaticDraw)
            GL.EnableVertexAttribArray(0) : GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, False, 20, 0)
            GL.EnableVertexAttribArray(1) : GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, False, 20, 12)
            GL.BindBuffer(BufferTarget.ElementArrayBuffer, _quadEbo)
            Dim idx As UShort() = {0, 1, 2, 0, 2, 3}
            GL.BufferData(BufferTarget.ElementArrayBuffer, idx.Length * 2, idx, BufferUsageHint.StaticDraw)
            GL.BindVertexArray(0) : GL.BindBuffer(BufferTarget.ArrayBuffer, 0)
        End If
        GL.BindVertexArray(_quadVao)
        GL.DrawElements(PrimitiveType.Triangles, 6, DrawElementsType.UnsignedShort, 0)
        GL.BindVertexArray(0)
    End Sub

    ''' <summary>The square's GL objects deleted (the context current).</summary>
    Protected Sub FreeIsmQuad()
        If _quadVao <> 0 Then GL.DeleteVertexArray(_quadVao) : _quadVao = 0
        If _quadVbo <> 0 Then GL.DeleteBuffer(_quadVbo) : _quadVbo = 0
        If _quadEbo <> 0 Then GL.DeleteBuffer(_quadEbo) : _quadEbo = 0
    End Sub

    ' ---- the ImageSpaceManager's triangle of Fallout 4 (ISM + 0x28) ----

    Private _triVao, _triVbo As Integer

    ''' <summary>The ImageSpaceManager's geometry of Fallout 4: the triangle at ISM + 0x28 (0x14218D4DD..5B6, chosen by 0x1421856EC..703) -
    ''' 3 vertices (-1, 1, 0) uv (0, 0), (-1, -3, 0) uv (0, 2), (3, 1, 0) uv (2, 0). Position at location 0 (xyz), uv at 1. One seat for
    ''' both owners that draw it (Fo4ImageSpaceChain, RefractionTargets' direct frame of Fallout 4), each with its own objects.</summary>
    Protected Sub DrawIsmTriangle()
        If _triVao = 0 Then
            _triVao = GL.GenVertexArray() : _triVbo = GL.GenBuffer()
            GL.BindVertexArray(_triVao)
            GL.BindBuffer(BufferTarget.ArrayBuffer, _triVbo)
            Dim tri = {-1.0F, 1.0F, 0.0F, 0.0F, 0.0F, -1.0F, -3.0F, 0.0F, 0.0F, 2.0F, 3.0F, 1.0F, 0.0F, 2.0F, 0.0F}
            GL.BufferData(BufferTarget.ArrayBuffer, tri.Length * 4, tri, BufferUsageHint.StaticDraw)
            GL.EnableVertexAttribArray(0) : GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, False, 20, 0)
            GL.EnableVertexAttribArray(1) : GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, False, 20, 12)
            GL.BindVertexArray(0) : GL.BindBuffer(BufferTarget.ArrayBuffer, 0)
        End If
        GL.BindVertexArray(_triVao)
        GL.DrawArrays(PrimitiveType.Triangles, 0, 3)
        GL.BindVertexArray(0)
    End Sub

    ''' <summary>The triangle's GL objects deleted (the context current).</summary>
    Protected Sub FreeIsmTriangle()
        If _triVao <> 0 Then GL.DeleteVertexArray(_triVao) : _triVao = 0
        If _triVbo <> 0 Then GL.DeleteBuffer(_triVbo) : _triVbo = 0
    End Sub

    ''' <summary>cb12 rows 43 / 44 of Skyrim SE's image-space programs (the dynamic resolution, off: SseSaoConstants' one copy), by Skyrim SE's
    ''' names (asm2glsl.SSE_CB12: scb12_43, scb12_44) - every record of the post and of the direct frame's ISRefraction reads them.</summary>
    Protected Shared Sub SseDynamicResolutionRows(p As Shader_Base_Class)
        p.SetVector4("scb12_43", SseSaoConstants.Cb12_43)
        p.SetVector4("scb12_44", SseSaoConstants.Cb12_44)
    End Sub
End Class

''' <summary>The programs of the chains' app passes (ImageSpaceAppSource), one context, each built on its first use (S0-A, LazyProgram: a
''' failure aborts the frame) by the control's builder (F9), asked together. Creating the object builds nothing.</summary>
Friend NotInheritable Class ImageSpaceAppPrograms
    ''' <summary>F9: the specs of the passes (name, spec) - the one place each pairs its texts (the slots and ProgramCatalog).</summary>
    Friend Shared Function Specs() As (Name As String, Spec As ProgramSpec)()
        Return {("FO4 post Unpremultiply", Shader_Base_Class.SpecOf(Fo4DeferredAppSource.Vertex_Fullscreen, ImageSpaceAppSource.Fragment_Unpremultiply)),
                ("FO4 post ActorMean", Shader_Base_Class.SpecOf(Fo4DeferredAppSource.Vertex_Fullscreen, ImageSpaceAppSource.Fragment_ActorMean)),
                ("FO4 post Present", Shader_Base_Class.SpecOf(BackgroundFadeSource.Vertex_Background, ImageSpaceAppSource.Fragment_Present)),
                ("post ActorInputs", Shader_Base_Class.SpecOf(Fo4DeferredAppSource.Vertex_Fullscreen, ImageSpaceAppSource.Fragment_ActorInputs)),
                ("post Weights", Shader_Base_Class.SpecOf(Fo4DeferredAppSource.Vertex_Fullscreen, SceneComposition.Weights_Glsl))}
    End Function
    Private ReadOnly _unpremultiply, _actorMean, _present, _actorInputs, _weights As LazyProgram(Of Fo4_Deferred_Shader_Class)

    ''' <param name="builder">The builder of the control these passes are drawn in (mandatory, F9 r4 rev-19).</param>
    Friend Sub New(builder As ProgramBuilder)
        Dim s = Specs()
        Dim slot = Function(i As Integer) New LazyProgram(Of Fo4_Deferred_Shader_Class)(s(i).Name, builder, s(i).Spec, Function(id As Integer) New Fo4_Deferred_Shader_Class(id, s(i).Spec))
        _unpremultiply = slot(0)
        _actorMean = slot(1)
        _present = slot(2)
        _actorInputs = slot(3)
        _weights = slot(4)
    End Sub

    ''' <summary>F9 (r2 "Pedidos juntos"): the passes asked from the builder at once.</summary>
    Friend Sub RequestAll()
        For Each s In Slots : s.RequestOnly() : Next
    End Sub

    Friend ReadOnly Property Unpremultiply As Fo4_Deferred_Shader_Class
        Get
            RequestAll()
            Return _unpremultiply.GetProgram()
        End Get
    End Property
    Friend ReadOnly Property ActorMean As Fo4_Deferred_Shader_Class
        Get
            RequestAll()
            Return _actorMean.GetProgram()
        End Get
    End Property
    Friend ReadOnly Property Present As Fo4_Deferred_Shader_Class
        Get
            RequestAll()
            Return _present.GetProgram()
        End Get
    End Property
    Friend ReadOnly Property ActorInputs As Fo4_Deferred_Shader_Class
        Get
            RequestAll()
            Return _actorInputs.GetProgram()
        End Get
    End Property
    ''' <summary>The weights of the composition (SceneComposition.Weights_Glsl; only a frame with added light draws it).</summary>
    Friend ReadOnly Property Weights As Fo4_Deferred_Shader_Class
        Get
            RequestAll()
            Return _weights.GetProgram()
        End Get
    End Property
    ''' <summary>The slots (the control's program census and its release).</summary>
    Friend ReadOnly Property Slots As IReadOnlyList(Of IProgramSlot)
        Get
            Return {_unpremultiply, _actorMean, _present, _actorInputs, _weights}
        End Get
    End Property
    ''' <summary>Deletes the programs built so far; the next use builds them again.</summary>
    Friend Sub Dispose()
        For Each s In Slots
            s.Release()
        Next
    End Sub
End Class

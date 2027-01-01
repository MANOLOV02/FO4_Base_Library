Imports OpenTK.Graphics.OpenGL4

''' <summary>THE COMPOSITION OF THE FRAME WITH THE PREVIEW'S BACKGROUND (the app's, not the engine's: the engine has no background, the preview
''' paints one behind the scene and adds it after the post). One seat of the law for both games: the draws' side (what each blended draw leaves
''' in the HDR target's composition attachments, from its blend factors) and the present's (ImageSpaceAppSource.Fragment_Present).
''' <para>THE LAW. A draw with the factors (fs, fd) leaves C = src fs + C fd, linear in the destination: C = light + C d. The background is the
''' destination below everything, so it survives multiplied by the product of the d of every draw over it, whatever the order of the colours it
''' carries. The frame keeps three quantities of each pixel:</para>
''' <list type="bullet">
''' <item>W (coverage.r; g = the same for the actor's draws): the weight the scene's colour is premultiplied by. The post divides by it
''' (Fragment_Unpremultiply) and the present multiplies by it. Each draw brings W = max(K, the weight of its light): its alpha for SRC_ALPHA, the
''' largest channel of its light (up to 1) for a light without a weight of its own (ONE), 0 for none.</item>
''' <item>K (coverage.b): how much of the background the draws HIDE, 1 - the product of the scalar d: its alpha for INV_SRC_ALPHA, 1 for ZERO, 0
''' for ONE (an additive draw hides nothing).</item>
''' <item>A (attachment 6, only in a frame that has it): THE SCENE OF THE ADDED LIGHT ALONE - the same draws, the same format and the same blend as the
''' scene's target, each with the part of its light that hides nothing (all of an additive draw's, none of an opaque or alpha-blended one's). Every write
''' of the scene after the first additive draw has its own in A (its draws, the floor's cut, the ground's shadow, Skyrim SE's opaque composite), so where K = 0
''' A is the scene, bit for bit.</item>
''' <item>F (attachment 2, the target the ground's shadow multiplies too): the product of the COLOUR d (ZERO / SRC_COLOR, DST_COLOR / ZERO, ...),
''' in display values, as the background is.</item>
''' </list>
''' <para>THE FLOOR IS IN THE BACKGROUND (Floor_Shader_Class): in the scene it leaves its depth and, where it is drawn, W = K = A = 0 and F = 1, so every draw in front of it
''' composes over it by this same law.</para>
''' <para>WHAT REFRACTS SHOWS THE PIXEL OF ELSEWHERE, WHOLE (ImageSpaceChainBase.RefractCoverage, PresentFrame): the game's ISRefraction displaces its scene, and behind it the game always has
''' a world; here the scene is 0 where it is empty. So the coverage goes with the colour, and the background's part with them: pixel(p) = [background F (1 - K)](q) + [W present](q), q the
''' place the game's pass reads for p.</para>
''' <para>W IN A PARTLY COVERED PIXEL (0 &lt; K &lt; 1: a soft edge) with light added over it. The post is not linear: the part K of the
''' pixel is divided by K and the light over the rest by its own weight, and one evaluation serves both. W = K + (W - K) A / scene (their largest channels), the share of
''' the scene's light that was added (Weights_Glsl, resolved once before the post): all added light (K = 0) keeps W, none keeps K, and between them it is
''' continuous while the scene has light. A SCENE EXACTLY 0 IS 0 / 0: the law gives no value there and K chooses it. K &gt; 0 takes K (a black additive draw over a
''' layer that covers changes nothing); K = 0 keeps W (A is the scene, the rule above). So W JUMPS at two edges: K from 0 to any value over a scene of 0, and the
''' added light from any value to 0 over a black layer. It shows only where the post spreads light over exact black that is partly covered.</para>
''' <para>A SHAPE DRAWN IN SEVERAL PASSES (Skyrim SE's lighting shapes: the key and one fill per light of the rig, RenderableMesh.DrawSseEngineLit) is ONE
''' surface: its K is the key's and is written once. Every pass adds its own light to the scene and so to A (FillMode); a fill is SRC_ALPHA / ONE, its
''' weight the shape's alpha, the same in every pass: written once too, by the key when that is the key's weight, else by the first fill (FillWeighs).</para>
''' <para>pixel = background F (1 - K) + W present(scene / W). An opaque or alpha-blended draw brings W = K and F = 1:
''' mix(background, present, W), the composition of before this law, bit for bit (Present_Glsl adds background x 0).</para>
''' <para>Before it W did K's work too, so an additive draw attenuated the background by its alpha (it darkened what it should light) and a
''' multiplicative one left it untouched. Debug mutant: background-composition-one-coverage (that law).</para></summary>
Friend Module SceneComposition

    ''' <summary>The draw's blend as uCoverageMode: 0 = not blended (it covers), else 1 + code(src) + 11 code(dst), the codes being
    ''' NiAlphaProperty's (nif.xml AlphaFunction: ONE 0, ZERO 1, SRC_COLOR 2, INV_SRC_COLOR 3, DEST_COLOR 4, INV_DEST_COLOR 5, SRC_ALPHA 6,
    ''' INV_SRC_ALPHA 7, DEST_ALPHA 8, INV_DEST_ALPHA 9, SRC_ALPHA_SATURATE 10). the draw foot (DrawFoot_Sse_Glsl) decodes it.</summary>
    Friend Function ModeOf(src As BlendingFactor, dst As BlendingFactor) As Integer
#If DEBUG Then
        ' ShadowGate --background-composition: the law of before - one coverage, the draw's alpha unless its source factor lets no light of its own in.
        If OneCoverage() Then
            Select Case src
                Case BlendingFactor.Zero, BlendingFactor.DstColor, BlendingFactor.OneMinusDstAlpha, BlendingFactor.SrcAlphaSaturate : Return PairMode(BlendingFactor.Zero, BlendingFactor.One)
                Case Else : Return AlphaOver
            End Select
        End If
#End If
        Return PairMode(src, dst)
    End Function

#If DEBUG Then
    Private Function OneCoverage() As Boolean
        Return Fo4GBufferConstants.GateMutantOn("background-composition-one-coverage")
    End Function
#End If

    Private ReadOnly Factors As BlendingFactor() = {
        BlendingFactor.One, BlendingFactor.Zero, BlendingFactor.SrcColor, BlendingFactor.OneMinusSrcColor, BlendingFactor.DstColor, BlendingFactor.OneMinusDstColor,
        BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha, BlendingFactor.DstAlpha, BlendingFactor.OneMinusDstAlpha, BlendingFactor.SrcAlphaSaturate}

    Private Function PairMode(src As BlendingFactor, dst As BlendingFactor) As Integer
        Dim s = Array.IndexOf(Factors, src), d = Array.IndexOf(Factors, dst)
        If s < 0 OrElse d < 0 Then Throw New ArgumentException($"Blend factors without a composition law: {src} / {dst}")
        Return 1 + s + 11 * d
    End Function

    ''' <summary>The codes of the two factors of <paramref name="mode"/> (not 0).</summary>
    Private Function SrcOf(mode As Integer) As Integer
        Return ((mode - 1) Mod Pairs) Mod 11
    End Function
    Private Function DstOf(mode As Integer) As Integer
        Return ((mode - 1) Mod Pairs) \ 11
    End Function
    Private Const Pairs As Integer = 11 * 11

    ''' <summary>The mode of the later passes (SRC_ALPHA / ONE) of a shape whose first one has the blend <paramref name="key"/>: 0 = their light lies on what
    ''' the key hides (an opaque or alpha-blended key: nothing to add); else additive, + Pairs when the key hides 1 - its alpha (SRC_ALPHA on the
    ''' destination), where only what their weight exceeds that is added.</summary>
    Friend Function FillMode(key As Integer) As Integer
        If key = 0 Then Return 0
#If DEBUG Then
        ' ShadowGate --background-composition [bgc-weight]: the fills' light in the scene and not in A (the defect of review r1 of paso 16)
        If OneCoverage() OrElse Fo4GBufferConstants.GateMutantOn("background-composition-fills-out") Then Return 0
#End If
        Dim additive = PairMode(BlendingFactor.SrcAlpha, BlendingFactor.One)
        If ScalesByColour(key) Then Return additive
        Select Case DstOf(key)
            Case 1, 7, 9 : Return 0
            Case 6 : Return additive + Pairs
            Case Else : Return additive
        End Select
    End Function

    ''' <summary>The weight of the fills' light, the shape's alpha, is not in W yet after the key: the key's source factor is not SRC_ALPHA.</summary>
    Friend Function FillWeighs(key As Integer) As Boolean
        Return key <> 0 AndAlso SrcOf(key) <> 6
    End Function

    ''' <summary>SRC_ALPHA / ONE_MINUS_SRC_ALPHA: W = K = the draw's alpha (the mode of the translucent decals' base surface too).</summary>
    Friend ReadOnly AlphaOver As Integer = PairMode(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha)

    ''' <summary>The draw lets the destination through by COLOUR: it writes F (attachment 2).</summary>
    Friend Function ScalesByColour(mode As Integer) As Boolean
        If mode = 0 Then Return False
        Dim s = SrcOf(mode), d = DstOf(mode)
        Return s = 4 OrElse s = 5 OrElse d = 2 OrElse d = 3
    End Function

    ''' <summary>The draw hides part of the destination by a scalar: 1 (not blended, ZERO), its alpha (INV_SRC_ALPHA). What a decal adds to the
    ''' coverage of its base (RenderableMesh.DecalCoverageMode): an additive or multiplicative decal hides nothing the base does not.</summary>
    Friend Function Hides(mode As Integer) As Boolean
        If mode = 0 Then Return True
        Dim d = DstOf(mode)
        Return Not ScalesByColour(mode) AndAlso (d = 1 OrElse d = 7 OrElse d = 6 OrElse d = 9)
    End Function

    ''' <summary>The draw ONLY adds light: its destination factor is ONE and its source's is its alpha or ONE (RenderableMesh.DecalOnlyAddsLight).</summary>
    Friend Function OnlyAddsLight(src As BlendingFactor, dst As BlendingFactor) As Boolean
        Return dst = BlendingFactor.One AndAlso (src = BlendingFactor.SrcAlpha OrElse src = BlendingFactor.One)
    End Function

    ''' <summary>The draw brings no light of its own (its source factor is ZERO or the destination's): W stays.</summary>
    Friend Function BringsNoLight(mode As Integer) As Boolean
        If mode = 0 Then Return False
        Dim s = SrcOf(mode)
        Return s = 1 OrElse s = 4 OrElse s = 9 OrElse s = 10
    End Function

    ''' <summary>The draw adds light beyond what it hides (A): its weight is not its K.</summary>
    Friend Function AddsLight(mode As Integer) As Boolean
        If mode = 0 OrElse mode = AlphaOver OrElse BringsNoLight(mode) Then Return False
        Dim d = DstOf(mode)
        Return d <> 1 AndAlso d <> 9
    End Function

    ''' <summary>The blend of the composition attachments for the next draw (call it after the draw's own glBlendFunc, which sets every buffer):
    ''' W and K accumulate each in its own channel, X = x + X (1 - x) (ONE / ONE_MINUS_SRC_COLOR); F multiplies (ZERO / SRC_COLOR, its alpha kept);
    ''' A, the draw's own factors, as the scene.
    ''' Nothing for a draw that is not blended. A display target has neither buffer: inert.</summary>
    Friend Sub SetBlend(mode As Integer)
        If mode = 0 Then Exit Sub
        GL.BlendFuncSeparate(1, BlendingFactorSrc.One, BlendingFactorDest.OneMinusSrcColor, BlendingFactorSrc.One, BlendingFactorDest.OneMinusSrcAlpha)
        If ScalesByColour(mode) Then GL.BlendFuncSeparate(2, BlendingFactorSrc.Zero, BlendingFactorDest.SrcColor, BlendingFactorSrc.Zero, BlendingFactorDest.One)
        GL.BlendFunc(LightAttachment, CType(Factors(SrcOf(mode)), BlendingFactorSrc), CType(Factors(DstOf(mode)), BlendingFactorDest))
    End Sub

    ''' <summary>The same for a draw that covers with the blend enabled (the opaque base of a translucent decal): its values replace W, K and A.</summary>
    Friend Sub SetBlendCovers()
        GL.BlendFunc(1, BlendingFactorSrc.One, BlendingFactorDest.Zero)
        GL.BlendFunc(LightAttachment, BlendingFactorSrc.One, BlendingFactorDest.Zero)
    End Sub

    ''' <summary>The colour attachment (and fragment output) of A.</summary>
    Friend Const LightAttachment As Integer = 6

    ''' <summary>The draws' part of the law in GLSL: the three outputs and appCoverage(o0), called with the draw's final colour (its blend's source).
    ''' Split at the display encode of F (Fragment_GroundShadow's uDisplayExponent): Fallout 4 pow(1/2.2), Skyrim SE the raw value.</summary>
    Friend Const DrawFootHead_Glsl As String = "// THE DRAW'S PART OF THE COMPOSITION WITH THE PREVIEW'S BACKGROUND (SceneComposition): attachment 1 = (W, W of the actor, K), attachment 2 =
// F in display values, attachment 6 = the part of its light that hides nothing (rgb), its alpha (the factors of its blend). uCoverageMode: 0 covers, else 1 + src + 11 * dst of its blend (NiAlphaProperty's codes: 0 ONE, 1 ZERO, 2 SRC_COLOR,
// 3 INV_SRC_COLOR, 4 DEST_COLOR, 5 INV_DEST_COLOR, 6 SRC_ALPHA, 7 INV_SRC_ALPHA, 8 DEST_ALPHA, 9 INV_DEST_ALPHA, 10 SRC_ALPHA_SATURATE).
// + 121: a later pass (SRC_ALPHA / ONE) of a shape whose first one hides 1 - alpha. The target has no alpha: DEST_ALPHA reads 1.
uniform int uCoverageMode;
layout(location = 1) out vec4 coverageOut;
layout(location = 2) out vec4 backgroundFactorOut;
layout(location = 6) out vec4 addedLightOut;
void appCoverage(vec4 c)
{
    backgroundFactorOut = vec4(1.0);
    coverageOut = vec4(1.0);
    addedLightOut = vec4(0.0);
    if (uCoverageMode == 0) return;
    int pair = (uCoverageMode - 1) % 121;
    int s = pair % 11;
    int d = pair / 11;
    float k = (d == 7) ? c.a : (d == 6) ? 1.0 - c.a : (d == 1 || d == 9) ? 1.0 : 0.0;
    if (s == 4 || s == 5 || d == 2 || d == 3)
    {
        vec3 through = (d == 2) ? c.rgb : (d == 3) ? vec3(1.0) - c.rgb : vec3(1.0 - k);
        if (s == 4) through += c.rgb;
        if (s == 5) through -= c.rgb;
        through = clamp(through, 0.0, 1.0);
        backgroundFactorOut = vec4("
    Friend Const DrawFootTail_Glsl As String = ", 1.0);
        k = 0.0;
    }
    vec3 light = (s == 2) ? c.rgb * c.rgb : (s == 3) ? c.rgb * (vec3(1.0) - c.rgb) : c.rgb;
    float scale = (s == 6) ? c.a : (s == 7) ? 1.0 - c.a : 1.0;
    float top = max(light.r, max(light.g, light.b)) * scale;
    bool none = s == 1 || s == 4 || s == 9 || s == 10;
    float w = none ? 0.0 : (s == 6 || s == 7) ? scale : clamp(top, 0.0, 1.0);
    w = max(k, w);
    float added = k <= 0.0 ? 1.0 : (w > k ? 1.0 - k / w : 0.0);
    if (uCoverageMode > 121)
    {
        float hidden = 1.0 - c.a;
        added = c.a > hidden ? 1.0 - hidden / c.a : 0.0;
        w *= added;
    }
    coverageOut = vec4(w, w, k, w);
    vec3 a = c.rgb * added;
    if (s == 2) a = c.rgb * sqrt(added);
    if (s == 3 && added < 1.0) a = 0.5 * (vec3(1.0) - sqrt(max(vec3(1.0) - 4.0 * added * c.rgb * (vec3(1.0) - c.rgb), vec3(0.0))));
    addedLightOut = vec4(a, c.a);
}
"
    Friend Const DrawFoot_Sse_Glsl As String = DrawFootHead_Glsl & "through" & DrawFootTail_Glsl
    Friend Const DrawFoot_Fo4_Glsl As String = DrawFootHead_Glsl & "pow(through, vec3(" & Shader_Base_Class.EngineGammaEncodeGlsl & "))" & DrawFootTail_Glsl

    ''' <summary>W of the partly covered pixels (the summary above), written over the coverage once, after the frame's last draw and before the post: W, and
    ''' in a (the draws leave it equal to g) the actor's g scaled as W, for the light of the mean luminance (ImageSpaceAppSource.ActorInputs_Helper). t0 the scene, t1 the coverage, t2 A.
    ''' A pixel without any light (the scene exactly 0): over a layer that covers, a black additive draw changes nothing, W = K (rev-p16-08); where nothing covers, W stays the
    ''' accumulated one, the weight of the light the post spreads into the black gaps of an additive layer (without it they are holes in its glow).</summary>
    Friend Const Weights_Glsl As String = "#version 430
layout(binding = 0) uniform sampler2D texScene;
layout(binding = 1) uniform sampler2D texCoverage;
layout(binding = 2) uniform sampler2D texAdded;
layout(location = 0) out vec4 oCoverage;
void main()
{
    ivec2 p = ivec2(gl_FragCoord.xy);
    vec4 cov = texelFetch(texCoverage, p, 0);
    oCoverage = cov;
    if (cov.r <= cov.b) return;
    vec3 c = texelFetch(texScene, p, 0).rgb;
    vec3 a = texelFetch(texAdded, p, 0).rgb;
    float top = max(c.r, max(c.g, c.b));
    float added = max(a.r, max(a.g, a.b));
    float share = top > 0.0 ? (added >= top ? 1.0 : added / top) : (cov.b > 0.0 ? 0.0 : 1.0);
    float w = cov.b + (cov.r - cov.b) * share;
    oCoverage = vec4(w, cov.gb, cov.a * (w / cov.r));
}
"

    ''' <summary>The present's part: the display values of the scene (o) over the background (bg, with F already in it) by the pixel's coverage.
    ''' W = K adds background x 0: mix(bg, o, W) exactly.</summary>
    Friend Const Present_Glsl As String = "
vec3 appCompose(vec3 bg, vec3 o, vec4 coverage)
{
    return (coverage.r <= 0.0 ? bg : mix(bg, o, coverage.r)) + bg * max(coverage.r - coverage.b, 0.0);
}
"
End Module

Imports OpenTK.Graphics.OpenGL4
Imports OpenTK.Mathematics

''' <summary>THE FO4 IMAGE SPACE OF THE DEFAULT ROW OF THE PREVIEW'S WEATHER TABLE (PreviewImagingTable shows the row the
''' user picks): the post-process constants of one IMGS record.
''' <para>Canonical choice of the preview (a static studio has no weather): the DAY image space of the vanilla
''' weather CommonwealthClear (WTHR 0x0002B52A), IMGS <c>CW_ClearDAY_MAY19</c> (0x00216A9C) of Fallout4.esm.
''' Every value below is that record's data, read from the plugin (field order of HNAM per xEdit's IMGS
''' definition, mapped to the ImageSpaceManager offsets the engine reads, 0x14220A730):</para>
''' <list type="bullet">
''' <item>HNAM = (EyeAdaptSpeed 3.0, TonemapE 0.02, BloomThreshold 0.5, BloomScale 0.2, AutoExposureMax 3.25,
''' AutoExposureMin 1.6, SunlightScale 4.5, SkyScale 2.4, MiddleGray 0.18) - ISM+0x80..0xA0 (the eye-adaptation speed and the sky
''' scale are read by no pass the preview runs: the steady state, no sky).</item>
''' <item>CNAM = (Saturation 1, Brightness 1, Contrast 1) - ISM+0xA4/0xA8/0xAC; TNAM tint amount 0 - ISM+0xB0.</item>
''' <item>TX00 = <c>Textures\Effects\LUTs\LUT_CW_ClearDAY.DDS</c> (Fallout4 - Misc.ba2; 115 of the 293 vanilla
''' IMGS use it).</item>
''' </list>
''' <para>Ola 4: the post runs on the transcribed programs (Fo4ImageSpaceChain): the bloom with BloomThreshold / BloomScale, one LUT
''' with weight 1 (the law for one image space, D:\WinTmp\rc\ola4\post\post.md 2.5), the eye adaptation in its steady state (decision
''' of the PLAN: adapted = the current mean).</para></summary>
Friend NotInheritable Class Fo4ImageSpace
    Public ReadOnly TonemapE As Single
    Public ReadOnly AutoExposureMax As Single
    Public ReadOnly AutoExposureMin As Single
    Public ReadOnly MiddleGray As Single
    ''' <summary>HNAM SunlightScale (ISM+0x98): scales the sun's DLightColor (0x1422265DA..643).</summary>
    Public ReadOnly SunlightScale As Single
    Public ReadOnly Saturation As Single
    Public ReadOnly Brightness As Single
    Public ReadOnly Contrast As Single
    Public ReadOnly TintColor As Vector3
    Public ReadOnly TintAmount As Single
    Public ReadOnly LutPath As String
    ''' <summary>HNAM Bloom Threshold / Bloom Scale (ISM+0x88 / +0x8C; ENAM[2] / [3] -&gt; +0x28 / +0x2C, 0x1404AF863): copied to
    ''' [0x142F98CE8] / [0x142F98CEC] by the HDR's render (0x14220A38F..3B1), the bloom's BlurBrightPass (0x1422357C6,
    ''' Fo4ImageSpaceChain).</summary>
    Public ReadOnly BloomThreshold As Single
    Public ReadOnly BloomScale As Single

    Friend Sub New(tonemapE As Single, aeMax As Single, aeMin As Single, middleGray As Single, sunlightScale As Single,
                    saturation As Single, brightness As Single, contrast As Single,
                    tintColor As Vector3, tintAmount As Single, lutPath As String, bloomThreshold As Single, bloomScale As Single)
        Me.TonemapE = tonemapE : AutoExposureMax = aeMax : AutoExposureMin = aeMin : Me.MiddleGray = middleGray
        Me.SunlightScale = sunlightScale
        Me.Saturation = saturation : Me.Brightness = brightness : Me.Contrast = contrast
        Me.TintColor = tintColor : Me.TintAmount = tintAmount : Me.LutPath = lutPath
        Me.BloomThreshold = bloomThreshold : Me.BloomScale = bloomScale
    End Sub

    ''' <summary>IMGS CW_ClearDAY_MAY19 (Fallout4.esm 0x00216A9C). See the class summary.</summary>
    Public Shared ReadOnly PreviewDay As New Fo4ImageSpace(
        tonemapE:=0.02F, aeMax:=3.25F, aeMin:=1.6F, middleGray:=0.18F, sunlightScale:=4.5F,
        saturation:=1.0F, brightness:=1.0F, contrast:=1.0F,
        tintColor:=Vector3.Zero, tintAmount:=0.0F,
        lutPath:="Textures\Effects\LUTs\LUT_CW_ClearDAY.DDS", bloomThreshold:=0.5F, bloomScale:=0.2F)

    ''' <summary>The constants of the tonemap HDRTonemapBlendCinematic (i3700; ImageSpaceEffectHDR slot 9 0x14220A730, ctor names
    ''' 0x14219B4C0): Param = (AEMax, AEMin, MiddleGray, E) (0x14220A8AD), Cinematic = (Saturation, 0, Contrast, Brightness)
    ''' (0x14220A8CF), Tint = (TintColor x TintAmount, TintAmount) (premultiplied on the copy into the ISM 0x1421EFCD0, 0x14220A8F2).</summary>
    Public Sub UploadTonemap(p As Shader_Base_Class)
        p.SetVector4("Param", New Vector4(AutoExposureMax, AutoExposureMin, MiddleGray, EffectiveTonemapE))
        p.SetVector4("Cinematic", New Vector4(Saturation, 0.0F, Contrast, Brightness))
        p.SetVector4("Tint", New Vector4(TintColor * TintAmount, TintAmount))
    End Sub

    ''' <summary>The E the tonemap receives: the record's TonemapE when it is &lt;= 1, else 0.02
    ''' (0x14220A7B1..A838; 27 vanilla IMGS carry E &gt; 1 and get 0.02).</summary>
    Public ReadOnly Property EffectiveTonemapE As Single
        Get
            Return If(TonemapE <= 1.0F, TonemapE, 0.02F)
        End Get
    End Property
End Class

''' <summary>THE FO4 WEATHER OF THE DEFAULT ROW OF THE PREVIEW'S WEATHER TABLE (PreviewImagingTable), for what the effect
''' shader reads from it.
''' <para>Canonical choice of the preview: WTHR CommonwealthClear (Fallout4.esm 0x0002B52A), DAY, whose image
''' space is <see cref="Fo4ImageSpace.PreviewDay"/>. Its Effect Lighting colour for the day is (150, 150, 150) and its
''' Sunlight (225, 225, 225).</para>
''' <para>DLightColor (cb of the BSEffect PS, the LIGHTING technique's directional term) =
''' powf(sun colour, 2.2) * sun dimmer * ImageSpace SunlightScale (0x1422265DA..643, light+0x17C..0x184, +0x144,
''' ISM+0x98); the sun colour of an effect is the weather's Effect Lighting. The sun dimmer (NiLight+0x144) is 1.0, the value the app
''' takes (RE 21-oct-2026): the world's sun is Sky+0x38 (ShadowSceneNode::SetSunLight 0x1421BB7C0, called with [Sky+0x38] at
''' 0x140C37A60..A92), created by the sky's init with +0x144 = 1.0 (0x1406C6B61; the NiLight ctor also writes 1.0, 0x1416D9B4C); the
''' sky's per-frame update (0x1406C6ED0) writes +0x120 / +0x12C / +0x138 / +0x17C and not +0x144, and none of the 103 direct writers of
''' [reg + 0x144] (93 functions) touches the sun. The deferred sun reads the same field (pow(NiLight+0x12C..0x134, 2.2) x NiLight+0x144,
''' 0x1422475CD..635). Minor hole, declared: the 1,095 wide (qword / xmmword) writes that cover +0x144 are not classified by class (a
''' live read of [[[0x143E5DF60]+0x1F8]+0xB8]+0x144 would close it).</para>
''' <para>The sun's light (the directional the lit shaders receive) = powf(Sunlight, 2.2) * fade * SunlightScale
''' (0x14223C47F; Tools/re-docs/DISENO_CLIMA_Y_HORA_PREVIEW_2026-10-01.md 2.4): the same image-space factor as
''' DLightColor.</para></summary>
Friend NotInheritable Class Fo4PreviewWeather
    ''' <summary>Effect Lighting of the moment, as the record stores it (bytes 0..255).</summary>
    Public ReadOnly EffectLighting As Vector3
    ''' <summary>Sunlight of the moment (NAM0 colour type 4), bytes 0..255.</summary>
    Public ReadOnly Sunlight As Vector3

    ' The Effect Lighting argument stays FIRST: Tools/FabricGen/vbglsl.py reads the first Vector3 of CommonwealthClearDay.
    Friend Sub New(effectLighting As Vector3, sunlight As Vector3)
        Me.EffectLighting = effectLighting : Me.Sunlight = sunlight
    End Sub

    ''' <summary>WTHR CommonwealthClear (0x0002B52A), day.</summary>
    Public Shared ReadOnly CommonwealthClearDay As New Fo4PreviewWeather(New Vector3(150.0F, 150.0F, 150.0F), New Vector3(225.0F, 225.0F, 225.0F))

    ''' <summary>The effect shader's DLightColor under this weather and image space (linear).</summary>
    Public Function DLightColor(imgs As Fo4ImageSpace) As Vector3
        Dim lin = Shader_Base_Class.Vector_to_Linear(EffectLighting / 255.0F)
        Return lin * imgs.SunlightScale
    End Function

    ''' <summary>The sun's light under this weather and image space (linear, fade 1).</summary>
    Public Function SunLightColor(imgs As Fo4ImageSpace) As Vector3
        Return Shader_Base_Class.Vector_to_Linear(Sunlight / 255.0F) * imgs.SunlightScale
    End Function
End Class

''' <summary>THE SKYRIM SE WEATHER OF THE DEFAULT ROW OF THE PREVIEW'S WEATHER TABLE (PreviewImagingTable), for what the
''' effect shader reads from it.
''' <para>Canonical choice of the preview (user choice, 3-oct-2026): WTHR SkyrimClearSN_A (Skyrim.esm 0x0010E1F0), DAY
''' (NAM0 time-of-day 1), whose day image space (IMSP[1]) is IMGS ISSkyrimClearDAY_SN (0x0010A212). Data read from the
''' WINNING record of each (Update.esm for both; the winner is the last override, xEdit wbImplementation.pas), the
''' same read Tools/PreviewImagingTableGen does, which checks these literals against the plugins on every run:
''' Effect Lighting (NAM0 entry 9, xEdit wbDefinitionsCommon) day = (96, 104, 106); ISSkyrimClearDAY_SN HNAM
''' SunlightScale 2.1 (the rest of the image space: <see cref="SseImageSpace.SkyrimClearSnDay"/>).</para>
''' <para>The effect PS's light (cb2[7]) = sun colour(+0x14C) * sun fade(+0x134) * ISM+0xE0 (SetupGeometry
''' 0x141557435..748F); the Sky update copies the weather's Effect Lighting into sun+0x14C (0x14041C879..C88F);
''' ISM+0xE0 = HNAM SunlightScale (HNAM order: +0xD8 ReceiveBloomThreshold, +0xDC White, +0xE0 SunlightScale).
''' SSE's pipeline is raw: no powf. Holes, declared: the sun fade (1 when not fading) and the NAM0 -&gt; Sky
''' interpolation between times of day (the preview sits at the day key).</para>
''' <para>The sun's light = Sunlight * fade * SunlightScale, raw (DirLightColor, 0x141549AE5; Tools/re-docs/
''' DISENO_CLIMA_Y_HORA_PREVIEW_2026-10-01.md 2.4). Update.esm's day Sunlight = (159, 143, 132).</para></summary>
Friend NotInheritable Class SsePreviewWeather
    ''' <summary>Effect Lighting of the moment, bytes 0..255.</summary>
    Public ReadOnly EffectLighting As Vector3
    ''' <summary>HNAM SunlightScale of the moment's image space.</summary>
    Public ReadOnly SunlightScale As Single
    ''' <summary>Sunlight of the moment (NAM0 colour type 4), bytes 0..255.</summary>
    Public ReadOnly Sunlight As Vector3

    Friend Sub New(effectLighting As Vector3, sunlightScale As Single, sunlight As Vector3)
        Me.EffectLighting = effectLighting : Me.SunlightScale = sunlightScale : Me.Sunlight = sunlight
    End Sub

    ''' <summary>WTHR SkyrimClearSN_A (0x0010E1F0), day, with IMGS ISSkyrimClearDAY_SN (0x0010A212).</summary>
    Public Shared ReadOnly SkyrimClearSnDay As New SsePreviewWeather(New Vector3(96.0F, 104.0F, 106.0F), 2.1F, New Vector3(159.0F, 143.0F, 132.0F))

    ''' <summary>cb2[7] of the SSE effect PS under this weather (raw).</summary>
    Public ReadOnly Property EffectLight As Vector3
        Get
            Return EffectLighting / 255.0F * SunlightScale
        End Get
    End Property

    ''' <summary>The sun's light under this weather (raw, fade 1).</summary>
    Public ReadOnly Property SunLightColor As Vector3
        Get
            Return Sunlight / 255.0F * SunlightScale
        End Get
    End Property
End Class

''' <summary>THE SKYRIM SE IMAGE SPACE OF THE DEFAULT ROW OF THE PREVIEW'S WEATHER TABLE (PreviewImagingTable): IMGS ISSkyrimClearDAY_SN (Skyrim.esm 0x0010A212), the day
''' image space of WTHR SkyrimClearSN_A (<see cref="SsePreviewWeather"/>). Values read from the WINNING record
''' (Update.esm, see <see cref="SsePreviewWeather"/>): HNAM ReceiveBloomThreshold 0.8, White 1.075; CNAM Saturation
''' 2.0, Brightness 1.2, Contrast 1.35; TNAM amount 0.72, rgb (0.8862745, 0.9137255, 0.9137255).
''' <para>Mapped to the HDR PS record 15846 by ImageSpaceEffectHDR (0x14153D860, SetVector 0x14152B170 index k -&gt; cb2[k+1]):
''' cb2[2] = (ReceiveBloomThreshold ISM+0xD8, Reinhard 1 / (1.1 White)^2 (White ISM+0xDC), bUseFilmicCurve);
''' cb2[3] = (Saturation ISM+0xEC + [0x1420D7CF0], 0, Contrast ISM+0xF4 (-0.3 if byte 0x14343635E), Brightness
''' ISM+0xF0 (+0.25 if that byte)); cb2[4] = (tint rgb ISM+0xFC..0x104, amount ISM+0xF8). The filmic flag
''' [0x1420D7DC8] is 0 in the binary: Reinhard. fGlobalSaturationBoost:Display [0x1420D7CF0] is 0.0 in .data; the byte 0x14343635E is
''' written only by MapMenu (0x14099C451 = 1 when the map opens, 0x14099C473 = 0 when it closes; S4 F0.8): 0 in the preview. The display
''' exponent cb12[42].x = 1 / fGamma (SseImageSpaceLaw.Cb12Row42X, S4 F3.9).</para></summary>
Friend NotInheritable Class SseImageSpace
    Public ReadOnly ReceiveBloomThreshold As Single
    Public ReadOnly White As Single
    Public ReadOnly Saturation As Single
    Public ReadOnly Brightness As Single
    Public ReadOnly Contrast As Single
    Public ReadOnly TintColor As Vector3
    Public ReadOnly TintAmount As Single
    ''' <summary>The rest of the image space's HDR data (TESImageSpace::LoadForm 0x1402A62B0, S4 F0.7): HNAM (0x24 bytes to
    ''' form+0x20..+0x43, 0x1402A64F1..523) = EyeAdaptSpeed, BloomBlurRadius, BloomThreshold, BloomScale, ReceiveBloomThreshold, White,
    ''' SunlightScale, SkyScale, EyeAdaptStrength; ENAM (0x1402A652B..65C1) gives ENAM[0..3] to the first four and leaves
    ''' EyeAdaptStrength at the ctor's 3.5 (0x141536A42..AA5). The ISM copies them to +0xC8 / +0xCC / +0xD0 / +0xD4 / +0xE8 (0x141536F80):
    ''' the bloom's radius and threshold (SseImageSpaceLaw.BloomRadiusIndex / BlurBrightPass), the eye adaptation's speed and strength
    ''' (SseImageSpaceLaw.LightAdaptParam).</summary>
    Public ReadOnly EyeAdaptSpeed As Single
    Public ReadOnly BloomBlurRadius As Single
    Public ReadOnly BloomThreshold As Single
    Public ReadOnly BloomScale As Single
    Public ReadOnly EyeAdaptStrength As Single
    ''' <summary>The ISM's fade ISM+0x118..+0x124 as (w, r, g, b) = (+0x118, +0x11C, +0x120, +0x124): 0x141536F50 zeroes it and only an
    ''' IMAD writes it; the preview applies no IMAD: 0 (SseImageSpaceLaw.TonemapRecord / FadeConstant).</summary>
    Public ReadOnly Fade As Vector4 = Vector4.Zero

    Friend Sub New(receiveBloomThreshold As Single, white As Single, saturation As Single, brightness As Single,
                    contrast As Single, tintColor As Vector3, tintAmount As Single, eyeAdaptSpeed As Single, bloomBlurRadius As Single,
                    bloomThreshold As Single, bloomScale As Single, eyeAdaptStrength As Single)
        Me.ReceiveBloomThreshold = receiveBloomThreshold : Me.White = white : Me.Saturation = saturation
        Me.Brightness = brightness : Me.Contrast = contrast : Me.TintColor = tintColor : Me.TintAmount = tintAmount
        Me.EyeAdaptSpeed = eyeAdaptSpeed : Me.BloomBlurRadius = bloomBlurRadius : Me.BloomThreshold = bloomThreshold
        Me.BloomScale = bloomScale : Me.EyeAdaptStrength = eyeAdaptStrength
    End Sub

    ''' <summary>IMGS ISSkyrimClearDAY_SN (0x0010A212): HNAM EyeAdaptSpeed 35, BloomBlurRadius 7, BloomThreshold 0.8, BloomScale 4.0,
    ''' EyeAdaptStrength 5.0 (s4_re 3.4; PreviewImagingTableGen re-reads the winning record).</summary>
    Public Shared ReadOnly SkyrimClearSnDay As New SseImageSpace(
        receiveBloomThreshold:=0.8F, white:=1.075F, saturation:=2.0F, brightness:=1.2F, contrast:=1.35F,
        tintColor:=New Vector3(0.8862745F, 0.9137255F, 0.9137255F), tintAmount:=0.72F,
        eyeAdaptSpeed:=35.0F, bloomBlurRadius:=7.0F, bloomThreshold:=0.8F, bloomScale:=4.0F, eyeAdaptStrength:=5.0F)

End Class

''' <summary>GLSL OF THE FO4 POST PROCESS, IN ONE PLACE.
''' <para>ASCII ONLY AND NO DOUBLE QUOTES: these are VB <c>Const String</c>s (a quote closes the literal and a
''' non-ASCII character breaks the compile at runtime). The <c>glsl-ascii</c> gate sweeps them.</para></summary>
Friend Module PostProcessShaderSource

    ''' <summary>Luminance weights of the engine's image space shaders: the eye-adaptation CS (i3720/i3722)
    ''' and the cinematic stage of the HDR PS (i3700) both use (0.2125, 0.7154, 0.0721).</summary>
    Friend Const LumWeightsGlsl As String = "const vec3 LUM_W = vec3(0.2125, 0.7154, 0.0721);"

    ''' <summary>THE FO4 POST LAW: ImageSpace HDR (PS i3700) followed by GammaCorrectLUT (PS i3648), then the
    ''' UI composite over the preview background.
    ''' <para>i3700 (constants from ImageSpaceEffectHDR, 0x14220A730; cb2[1] = (AEMax, AEMin, MiddleGray, E)):
    ''' exposure = min(max(MG / (avgLum + 0.001), AEMin), AEMax); x = (scene + bloom) * exposure;
    ''' H(z) = (z (0.15 z + 0.05) + 0.2 E) / (z (0.15 z + 0.5) + 0.06) - E / 0.3; c = H(2x) / H(11.2) (the PS
    ''' carries W = 11.2 folded into the literals 19.376 and 0.040856); cinematic: l = dot(c, LUM_W);
    ''' c = lerp(l, c, Saturation); c = lerp(c, l * Tint, TintAmount); c = lerp(avgLum, Brightness * c, Contrast).</para>
    ''' <para>i3648: g = pow(c, the token 0x3EE8BA2F of rec3648 L38 = Shader_Base_Class.EngineGammaEncode); out = sum of LUT_i(g * 0.9375 + 0.03125) * w_i over 16^3 LUTs, written
    ''' to the UNORM swapchain (saturate). One LUT, weight 1 (weights NOT PROVEN); without a LUT, out = g.</para>
    ''' <para>Holes: bloom = 0; the t3.w bypass of i3700 (pixels flagged 4) has no analog here.</para>
    ''' <para>PREVIEW COMPOSITE (declared, not engine): the background is UI. The scene target carries the
    ''' coverage of what was drawn (r) and the ground-shadow factor that fell on the background (target 2);
    ''' the post maps the un-premultiplied radiance through the law and mixes it over the background in
    ''' display space with that coverage.</para></summary>
    Friend Const Fragment_PostFo4 As String =
"#version 430

out vec4 FragColor;
" & BackgroundFadeSource.Fade_Helper & "
uniform sampler2D texScene;
uniform sampler2D texCoverage;
uniform sampler2D texBgShadow;
uniform sampler3D texLut;
uniform float lutWeight;
// x AutoExposureMax, y AutoExposureMin, z MiddleGray, w TonemapE (cb2[1] of i3700)
uniform vec4 hdrExposure;
// x Saturation, y Brightness, z Contrast (cb2[2].x / .w / .z of i3700)
uniform vec3 hdrCinematic;
// rgb tint colour, w tint amount (cb2[3] of i3700)
uniform vec4 hdrTint;

layout(std430, binding = 8) readonly buffer LumResult { float avgLum; };

" & LumWeightsGlsl & "

vec3 hable(in vec3 z, in float e)
{
    return (z * (0.15 * z + 0.05) + 0.2 * e) / (z * (0.15 * z + 0.5) + 0.06) - e / 0.3;
}

void main()
{
    ivec2 p = ivec2(gl_FragCoord.xy);
    vec4 cov = texelFetch(texCoverage, p, 0);
    vec3 bg = backgroundAt(gl_FragCoord.xy) * texelFetch(texBgShadow, p, 0).rgb;
    if (cov.r <= 0.0)
    {
        FragColor = vec4(bg, 1.0);
        return;
    }
    vec3 scene = texelFetch(texScene, p, 0).rgb / cov.r;

    // ---- i3700: ImageSpace HDR ----
    float lavg = avgLum;
    float e = hdrExposure.w;
    float exposure = min(max(hdrExposure.z / (lavg + 0.001), hdrExposure.y), hdrExposure.x);
    vec3 x = scene * exposure;
    vec3 c = hable(2.0 * x, e) / hable(vec3(11.2), e);
    float l = dot(c, LUM_W);
    c = mix(vec3(l), c, hdrCinematic.x);
    c = mix(c, l * hdrTint.rgb, hdrTint.w);
    c = mix(vec3(lavg), hdrCinematic.y * c, hdrCinematic.z);

    // ---- i3648: GammaCorrectLUT ----
    // pow of a negative is NaN in the engine (HLSL) and undefined here; with the image space in use
    // (Contrast 1) c is never negative. The exponent is rec3648 L38's TOKEN (Shader_Base_Class.EngineGammaEncodeGlsl, S0-E),
    // not the decimal its disassembly prints (that one is 16 ulp below).
    vec3 g = pow(c, vec3(" & Shader_Base_Class.EngineGammaEncodeGlsl & "));
    vec3 o = (lutWeight > 0.0) ? texture(texLut, g * 0.9375 + 0.03125).rgb * lutWeight : g;
    o = clamp(o, 0.0, 1.0);

    FragColor = vec4(mix(bg, o, cov.r), 1.0);
}"

End Module

''' <summary>THE FULL-SCREEN TRIANGLE OF THE APP'S FULL-SCREEN PASSES (the chains' app passes - Unpremultiply, ActorInputs, ActorMean,
''' Present -, the decal base's mark and the gates' full-screen fragments), in one place: the caller binds its framebuffer, uses <paramref name="program"/> and sets its inputs; Draw turns the depth test, the
''' depth write, the blend and the culling off, draws the attribute-less triangle (the core profile needs a VAO bound), unbinds
''' texture units 0..unitsUsed-1 (targets are attachments again later: no unit may keep them, feedback loop) and leaves the program
''' unbound and the culling ENABLED, the state the scene draws expect. The depth test / write and the blend are restored by the
''' caller (each one knows what follows).</summary>
Friend NotInheritable Class FullscreenPass
    Private Sub New()
    End Sub

    ''' <param name="writesDepth">The program writes gl_FragDepth into the bound depth buffer: the depth test on with ALWAYS (GL updates
    ''' the depth buffer only while the test is enabled) and writes on. Otherwise depth off.</param>
    Friend Shared Sub Draw(program As Shader_Base_Class, emptyVao As Integer, unitsUsed As Integer, Optional writesDepth As Boolean = False)
        If writesDepth Then
            GL.Enable(EnableCap.DepthTest)
            GL.DepthFunc(DepthFunction.Always)
            GL.DepthMask(True)
        Else
            GL.Disable(EnableCap.DepthTest)
            GL.DepthMask(False)
        End If
        GL.Disable(EnableCap.Blend)
        GL.Disable(EnableCap.CullFace)
        GL.BindVertexArray(emptyVao)
        GL.DrawArrays(PrimitiveType.Triangles, 0, 3)
        GL.BindVertexArray(0)
        For u = 0 To unitsUsed - 1 : Gl43.UnbindTextureUnit(u) : Next
        GL.UseProgram(0)
        GL.Enable(EnableCap.CullFace)
    End Sub
End Class

''' <summary>A full-screen fragment of the gates of the Skyrim SE SAO (ShadowGate --sse-sao-law's harness programs): the library's one
''' full-screen VS (Fo4DeferredAppSource.Vertex_Fullscreen, S4 P-S4-d / 11c rev-44: v1 = the D3D uv of the pixel centre; its z = 1 is
''' not read - FullscreenPass.Draw turns the depth test off) + the fragment. The SAO itself runs the engine's records (SseSaoPrograms).</summary>
Public Class Sse_Sao_Pass_Shader_Class
    Inherits Shader_Base_Class
    ''' <summary>F9: the spec of the pass whose fragment is <paramref name="fragment"/>.</summary>
    Friend Shared Function SpecOfPass(fragment As String, Optional derivativeHint As OpenTK.Graphics.OpenGL4.HintMode = OpenTK.Graphics.OpenGL4.HintMode.DontCare) As ProgramSpec
        Return SpecOf(Fo4DeferredAppSource.Vertex_Fullscreen, fragment, DerivativeHint:=derivativeHint)
    End Function
    Sub New(fragment As String, Optional derivativeHint As OpenTK.Graphics.OpenGL4.HintMode = OpenTK.Graphics.OpenGL4.HintMode.DontCare)
        MyBase.New(SpecOfPass(fragment, derivativeHint))
    End Sub
    ''' <summary>F9: the program of <paramref name="spec"/> (SseSaoPrograms.Specs), built now.</summary>
    Friend Sub New(spec As ProgramSpec)
        MyBase.New(spec)
    End Sub
    ''' <summary>F9: the program already built from <paramref name="spec"/>.</summary>
    Friend Sub New(programId As Integer, spec As ProgramSpec)
        MyBase.New(programId, spec)
    End Sub
End Class

''' <summary>THE ENGINE'S PASSES OF THE SKYRIM SE SAO THE FRAME DRAWS, the engine's records (S4 F4.3, s4_re 6): CameraZ 100 (VS 15996 / PS 15997, with the
''' app's decision C of 3-oct-2026 marked in the sse-is block), Minify 105 (16005 / 16006), MinifyContrast 106 (16007 / 16008), RawAO
''' 108 (16011 / 16012, the user's decision of 5-nov) - the PS listed, each with the VS of its load (SseImageSpaceSource.Programs). The engine's
''' BlurH 96 (15990 / 15991) and BlurV 97 (15992 / 15993) stay transcribed and leave what the frame draws (shadows v3 §7.1, §10.1: AppAoBlurLaw in
''' their place). The control's passes are SseEnginePrograms' image-space family (ImageSpaceProgram:
''' asked together, built on their first use, a failure aborts the frame); a Debug gate's copy builds its own (ConMutacionDeGate).
''' Creating the object builds nothing.</summary>
Friend NotInheritable Class SseSaoPrograms
    ''' <summary>The PS records of the four passes, in pass order (CameraZ, Minify, MinifyContrast, RawAO).</summary>
    Friend Shared ReadOnly Records As UInteger() = {15997UI, 16006UI, 16008UI, 16012UI}

    ''' <summary>The control's programs (Nothing in a gate's copy).</summary>
    Private ReadOnly _engine As SseEnginePrograms
    ''' <summary>A gate's copy: its own six programs (Nothing for the control's).</summary>
    Private ReadOnly _slots As LazyProgram(Of Sse_Engine_Shader_Class)()

    ''' <param name="engine">The control's SseEnginePrograms (mandatory): the six records are its image-space family.</param>
    Friend Sub New(engine As SseEnginePrograms)
        If engine Is Nothing Then Throw New ArgumentNullException(NameOf(engine))
        _engine = engine
    End Sub

    Private Function PassProgram(k As Integer) As Shader_Base_Class
        RequestAll()
        If _slots IsNot Nothing Then Return _slots(k).GetProgram()
        Return _engine.ImageSpaceProgram(Records(k))
    End Function

    Friend ReadOnly Property CameraZ As Shader_Base_Class
        Get
            Return PassProgram(0)
        End Get
    End Property
    Friend ReadOnly Property Minify As Shader_Base_Class
        Get
            Return PassProgram(1)
        End Get
    End Property
    Friend ReadOnly Property MinifyContrast As Shader_Base_Class
        Get
            Return PassProgram(2)
        End Get
    End Property
    Friend ReadOnly Property RawAO As Shader_Base_Class
        Get
            Return PassProgram(3)
        End Get
    End Property

    ''' <summary>F9 (r2 "Pedidos juntos"): the four asked at once (the SAO runs them one after another).</summary>
    Friend Sub RequestAll()
        If _slots IsNot Nothing Then
            For Each s In _slots : s.RequestOnly() : Next
            Return
        End If
        _engine.RequestImageSpace(Records)
    End Sub

#If DEBUG Then
    ''' <summary>DEBUG ONLY (ShadowGate --sse-sao-law and its probe): the four passes with each record's fragment text through
    ''' <paramref name="gateMutation"/> (Nothing = the identity), built under <paramref name="derivativeHint"/> (F9 r8 rev-06), by
    ''' <paramref name="builder"/> - a copy of the gate's own, not the control's records.</summary>
    Friend Shared Function ConMutacionDeGate(builder As ProgramBuilder, gateMutation As Func(Of String, String),
                                             Optional derivativeHint As OpenTK.Graphics.OpenGL4.HintMode = OpenTK.Graphics.OpenGL4.HintMode.DontCare) As SseSaoPrograms
        Return New SseSaoPrograms(builder, If(gateMutation, Function(s As String) s), derivativeHint)
    End Function

    Private Sub New(builder As ProgramBuilder, m As Func(Of String, String), derivativeHint As OpenTK.Graphics.OpenGL4.HintMode)
        _slots = Array.ConvertAll(Specs(m, derivativeHint),
                                  Function(s) New LazyProgram(Of Sse_Engine_Shader_Class)(s.Name, builder, s.Spec, Function(id As Integer) New Sse_Engine_Shader_Class(id, s.Spec)))
    End Sub
#End If

    ''' <summary>The specs of the four passes in pass order (name, spec): with no mutation and the default hint, exactly the control's
    ''' (SseEnginePrograms.ImageSpaceSpec); a Debug gate passes its mutation <paramref name="m"/> of each fragment text and its
    ''' <paramref name="derivativeHint"/>.</summary>
    Friend Shared Function Specs(Optional m As Func(Of String, String) = Nothing,
                                 Optional derivativeHint As OpenTK.Graphics.OpenGL4.HintMode = OpenTK.Graphics.OpenGL4.HintMode.DontCare) As (Name As String, Spec As ProgramSpec)()
        Return Array.ConvertAll(Records,
                                Function(r) ($"SSE SAO rec{r}",
                                             If(m Is Nothing AndAlso derivativeHint = OpenTK.Graphics.OpenGL4.HintMode.DontCare,
                                                SseEnginePrograms.ImageSpaceSpec(r),
                                                SseEnginePrograms.ImageSpaceSpec(r, If(m, Function(s As String) s), derivativeHint))))
    End Function

    ''' <summary>Deletes a gate copy's programs built so far (the control's belong to SseEnginePrograms).</summary>
    Friend Sub Dispose()
        If _slots Is Nothing Then Return
        For Each s In _slots
            s.Release()
        Next
    End Sub
End Class

''' <summary>THE TARGETS AND THE RUN OF THE SKYRIM SE SAO (0x141541F40; Tools/re-docs/RE_SAO_BOTH_2026-10-03.md 1.3-1.6, S4 F0.5 / F4.3):
''' CameraZ into level 0 of the R32F pyramid (RT 0x31 / 0x32), Minify / MinifyContrast into every next level - the n levels of
''' [0x143436358] (SseSaoConstants.CameraZMipCount) -, RawAO 16012 into an RGBA8 target (RT 0x3E), BlurH into RT 0x42 and BlurV into
''' kSAO (RT 0x2E). Every pass is an ImageSpaceChainBase pass on the ImageSpaceManager's square (ISM + 0x48) under
''' glClipControl(UPPER_LEFT): the SAO targets and its two scene inputs (depth, normals) are in D3D row order (the frame's D3D-order
''' stage, PreviewControl.BeginD3dRowsStage), so every texture is read with the D3D uv as the engine reads it, no flip. Each input with
''' its pair from the block (all ADDR 0): CameraZ t0 FILT 0; Minify t0 FILT 0 for a level &lt;= 4, FILT 1 above (0x1415422AD..309);
''' RawAO t0 the whole pyramid FILT 2, t1 the normals FILT 1. The engine's BlurH into RT 0x42 and BlurV into kSAO leave the frame (shadows v3 §7.1):
''' AppAoBlurLaw's two levels run in their place (adenda 14 of the F0 r2 verdict) - its own program on the app's full-screen triangle, reading by texelFetch
''' the previous level, RawAO's target, CameraZ's level 0, the SAO's depth copy and the z-prepass's depth copy and facet gradient, one R16_UNORM intermediate,
''' the last level into kSAO (RunAppAoBlur). The caller's clip origin is restored after the passes.
''' <para>S4 F4.4: the same targets draw the two passes of the world render that follow the block over the opaque scene, on the same
''' square and in the same D3D rows: ISSnowSSS (the object ISM+0x1E8, RunSnowSss) into RT 0x71, and the composite, the block's own second
''' call (RunComposite), from RT 0x71 back into the scene; each reports its binds under its own site.</para></summary>
Friend NotInheritable Class SseSaoTargets
    Inherits ImageSpaceChainBase

    Private _w As Integer, _h As Integer, _levels As Integer
    Private _pyramid As Integer
    Private _views As Integer()
    Private _ao As Integer, _kSao As Integer
    ''' <summary>The AO blur's intermediate (AppAoBlurLaw: R16_UNORM, the first of its two levels) and the empty VAO of its full-screen triangle.</summary>
    Private _aoTmp As Integer
    Private _aoVao As Integer
    ''' <summary>RT 0x71 (SseImageSpaceLaw.TargetSize: W x H R11G11B10_FLOAT, 0x14153BA9F): what ISSnowSSS writes and the composite reads
    ''' as its t0 (S4 F4.4).</summary>
    Private _snowSss As Integer

#If DEBUG Then
    ''' <summary>GATE ONLY (ShadowGate --sse-sao-law mutant): run the passes under LOWER_LEFT instead of glClipControl(UPPER_LEFT).</summary>
    Friend Shared GateNoClipControl As Boolean
    ''' <summary>GATE ONLY (ShadowGate --sse-sao-scene --before, step (1) of S4 F4.3): the passes drawn on S3's full-screen triangle
    ''' ((-1,-1) (3,-1) (-1,3), uv = (x / 2 + 1/2, 1/2 - y / 2)) through the same engine VS, instead of the ISM's square. The gate sets it
    ''' and restores it in a Finally; nothing in the app.</summary>
    Friend Shared GateOldTriangle As Boolean
    Private _triVao, _triVbo As Integer
#End If

    Friend Sub New(samplers As TextureSamplers)
        MyBase.New(samplers)
    End Sub

    Protected Overrides ReadOnly Property SamplerSite As String
        Get
            Return "sse-sao"
        End Get
    End Property

    ''' <summary>The ImageSpaceManager's square (ISM + 0x48); S3's triangle only under the gate's GateOldTriangle.</summary>
    Protected Overrides Sub DrawGeometry()
#If DEBUG Then
        If GateOldTriangle Then
            If _triVao = 0 Then
                _triVao = GL.GenVertexArray() : _triVbo = GL.GenBuffer()
                GL.BindVertexArray(_triVao)
                GL.BindBuffer(BufferTarget.ArrayBuffer, _triVbo)
                Dim v = {-1.0F, -1.0F, 0.0F, 0.0F, 1.0F, 3.0F, -1.0F, 0.0F, 2.0F, 1.0F, -1.0F, 3.0F, 0.0F, 0.0F, -1.0F}
                GL.BufferData(BufferTarget.ArrayBuffer, v.Length * 4, v, BufferUsageHint.StaticDraw)
                GL.EnableVertexAttribArray(0) : GL.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, False, 20, 0)
                GL.EnableVertexAttribArray(1) : GL.VertexAttribPointer(1, 2, VertexAttribPointerType.Float, False, 20, 12)
                GL.BindBuffer(BufferTarget.ArrayBuffer, 0)
            End If
            GL.BindVertexArray(_triVao)
            GL.DrawArrays(PrimitiveType.Triangles, 0, 3)
            GL.BindVertexArray(0)
            Return
        End If
#End If
        DrawIsmQuad()
    End Sub

    ''' <summary>kSAO, in D3D row order (0 before the first Run).</summary>
    Public ReadOnly Property KSaoTexture As Integer
        Get
            Return _kSao
        End Get
    End Property

#If DEBUG Then
    ''' <summary>GATE ONLY: the CameraZ / Minify pyramid and the raw AO of the last Run.</summary>
    Friend ReadOnly Property PyramidTexture As Integer
        Get
            Return _pyramid
        End Get
    End Property
    Friend ReadOnly Property RawAoTexture As Integer
        Get
            Return _ao
        End Get
    End Property
#End If
    ''' <summary>The levels of the pyramid of the last Run (CameraZMipCount of its size).</summary>
    Friend ReadOnly Property Levels As Integer
        Get
            Return _levels
        End Get
    End Property

    Private Shared Function NewTex(fmt As SizedInternalFormat, levels As Integer, w As Integer, h As Integer) As Integer
        Dim t = Gl43.CreateTexture(TextureTarget.Texture2D)
        Gl43.TexStorage2D(t, TextureTarget2d.Texture2D, levels, fmt, w, h)
        Return t
    End Function

    ''' <summary>The levels of the pyramid of a W x H frame: the engine's n ([0x143436358], CameraZMipCount).</summary>
    Private Shared Function PyramidLevelsOf(w As Integer, h As Integer) As Integer
        Dim n = SseSaoConstants.CameraZMipCount(w, h)
#If DEBUG Then
        ' ShadowGate --sse-sao-scene [sse-sao-pyramid] / --sse-sao-law [sse-sao-law pyramid]: S3's crop to the levels RawAO reads (0..4).
        If Fo4GBufferConstants.GateMutantOn("sao-pyramid-5") OrElse Fo4GBufferConstants.GateMutantOn("sao-law-pyramid-5") Then n = Math.Min(5, n)
#End If
        Return n
    End Function

    Private Sub Ensure(w As Integer, h As Integer)
        If _fbo <> 0 AndAlso w = _w AndAlso h = _h Then Return
        Free()
        _levels = PyramidLevelsOf(w, h)
        _pyramid = NewTex(SizedInternalFormat.R32f, _levels, w, h)
        ReDim _views(_levels - 1)
        For i = 0 To _levels - 1
            _views(i) = GL.GenTexture()
            GL.TextureView(_views(i), TextureTarget.Texture2D, _pyramid, PixelInternalFormat.R32f, i, 1, 0, 1)
        Next
        _ao = NewTex(SizedInternalFormat.Rgba8, 1, w, h)
        _aoTmp = NewTex(SizedInternalFormat.R16, 1, w, h)
        _kSao = NewTex(SizedInternalFormat.Rgba8, 1, w, h)
        Dim rt71 = SseImageSpaceLaw.TargetSize(&H71, w, h)
        _snowSss = NewTex(rt71.Format, 1, rt71.W, rt71.H)
        _fbo = Gl43.CreateFramebuffer()
        _w = w : _h = h
    End Sub

    ''' <summary>cb12 rows 41, 43 and 44 of the passes (the rows the six PS read: 41.w by Minify / MinifyContrast, 43 and 44 by all; row
    ''' 42 is read by none of them; ISSnowSSS and the composite read 43 and 44), by Skyrim SE's names (asm2glsl.SSE_CB12: scb12_preveye,
    ''' scb12_43, scb12_44): SseSaoConstants' copy, the dynamic resolution off.</summary>
    Private Shared Sub Cb12(p As Shader_Base_Class)
        p.SetVector4("scb12_preveye", SseSaoConstants.Cb12_41)
        SseDynamicResolutionRows(p)
    End Sub

    ''' <summary>The passes of 0x141541F40 over <paramref name="depthTex"/> (the scene depth copy) and <paramref name="normalsTex"/>
    ''' (the SAO normals target), both in D3D rows (the frame's D3D-order stage), W x H; leaves kSAO. The caller rebinds its framebuffer
    ''' and viewport; its clip origin is restored. <paramref name="frustum"/> = NiCamera viewFrustum (left, right, top, bottom) of the
    ''' frame's projection; <paramref name="blur"/> = the AO blur's program (AppAoBlur_Shader_Class, the control's slot PreviewControl.SharedAppAoBlurShader);
    ''' <paramref name="prepassDepthTex"/> / <paramref name="facetGradientTex"/> = the z-prepass's depth copy and facet gradient of this frame (D3D rows), the
    ''' planes of the blur's test of the same surface; 0 when the frame has none (no prepass, no gradient target): then no level runs and kSAO is RawAO's
    ''' (one copy pass with BlurV 15993's law) - the frame's notice already says the gradient target is missing (PreviewModel.NoGradientTargetShadowsReason).</summary>
    Public Sub Run(progs As SseSaoPrograms, blur As Shader_Base_Class, depthTex As Integer, prepassDepthTex As Integer, facetGradientTex As Integer,
                   normalsTex As Integer, w As Integer, h As Integer, near As Single, far As Single, frustum As Vector4)
        If w <= 0 OrElse h <= 0 Then Return
        progs.RequestAll()
        Ensure(w, h)
        Dim origenDelLlamador = Gl43.Origin
        Gl43.ClipControl(OrigenDeLasPasadas())
        Try
            ' 1. CameraZ (15997) -> pyramid level 0; t0 the depth, ADDR 0 FILT 0.
            Dim cz = progs.CameraZ
            cz.Use()
            cz.SetVector4("g_ClipInfos", SseSaoConstants.CameraZClipInfos(near, far, SseSaoConstants.DofMaxDepthParticipation))
            Cb12(cz)
            Pass(cz, _views(0), w, h, {New ChainInput(0, depthTex, 0, 0)})

            ' 2. Minify / MinifyContrast (16006 / 16008) -> level i from level i-1 (one view per level: no feedback loop); t0 FILT 0 up to
            '    level 4, FILT 1 above (0x1415422AD..309).
            Dim contrastDone = False
            For i = 1 To _levels - 1
                Dim contrast = SseSaoConstants.MinifyUsesContrast(i, h, contrastDone)
                If contrast Then contrastDone = True
                Dim p = If(contrast, progs.MinifyContrast, progs.Minify)
                p.Use()
                Dim res As Vector4, dynBits As UInteger
                SseSaoConstants.MinifyConstants(i, w, h, res, dynBits)
                p.SetVector4("g_RenderTargetResolution", res)
                p.SetVector4("g_UseDynamicSampling", New Vector4(BitConverter.UInt32BitsToSingle(dynBits), 0.0F, 0.0F, 0.0F))
                If contrast Then p.SetVector4("g_ContrastParams", New Vector4(SseSaoConstants.ContrastScale(SseSaoConstants.DofCenterWeight), 0.0F, 0.0F, 0.0F))
                Cb12(p)
                Pass(p, _views(i), Math.Max(1, w >> i), Math.Max(1, h >> i), {New ChainInput(0, _views(i - 1), 0, If(i <= 4, 0, 1))})
            Next

            ' 3. RawAO (16012) -> _ao. t0 = the whole pyramid (FILT 2), t1 = the normals (FILT 1).
            Dim ao = progs.RawAO
            ao.Use()
            Dim k = SseSaoConstants.RawAOConstants(frustum.X, frustum.Y, frustum.Z, frustum.W, near, far, w, h)
            ao.SetVector4("g_ProjInfos", k.ProjInfos)
            ao.SetVector4("g_SSAOInfos", k.SsaoInfos)
            ao.SetVector4("g_ScreenInfos", k.ScreenInfos)
            ao.SetVector4("g_SSAOInfos2", k.SsaoInfos2)
            Cb12(ao)
            Pass(ao, _ao, w, h, {New ChainInput(0, _pyramid, 0, 2), New ChainInput(1, normalsTex, 0, 1)})

            ' 4. The AO blur (shadows v3 §7, adenda 14: AppAoBlurLaw) of RawAO's target into kSAO, in place of the engine's BlurH 15991 / BlurV 15993.
            Dim niveles = If(prepassDepthTex <> 0 AndAlso facetGradientTex <> 0, AppAoBlurLaw.LevelsOf(w, h), 0)
            RunAppAoBlur(blur, k.SsaoInfos.Y, _ao, _ao, _views(0), depthTex, prepassDepthTex, facetGradientTex, w, h, niveles, Nothing)
#If DEBUG Then
            ' shadows v3 F0 / F3 M-AO: the phase sweep - RawAO with phi + 2 pi j / M and the frame's levels of the blur, the gate's delegate after RawAO
            ' (level -1) and after each level; then phase 0 again so the frame goes on with its own kSAO.
            If GateAoSweep IsNot Nothing AndAlso SseImageSpaceSource.GateAoPhaseOn Then
                For j = 0 To GateAoPhases - 1
                    ao.Use()
                    ao.SetFloat("GateAoPhase", CSng(2.0 * Math.PI * j / GateAoPhases))
                    Pass(ao, _ao, w, h, {New ChainInput(0, _pyramid, 0, 2), New ChainInput(1, normalsTex, 0, 1)})
                    Dim jj = j
                    GateAoSweep(_ao, -1, w, h, jj)
                    RunAppAoBlur(blur, k.SsaoInfos.Y, _ao, _ao, _views(0), depthTex, prepassDepthTex, facetGradientTex, w, h, niveles, Sub(tex, nivel) GateAoSweep(tex, nivel, w, h, jj))
                    ' the measurement's queue drained every 256 phases (no long run of commands left queued on the board)
                    If (j And 255) = 255 Then GL.Finish()
                Next
                ao.Use()
                ao.SetFloat("GateAoPhase", 0.0F)
                Pass(ao, _ao, w, h, {New ChainInput(0, _pyramid, 0, 2), New ChainInput(1, normalsTex, 0, 1)})
                RunAppAoBlur(blur, k.SsaoInfos.Y, _ao, _ao, _views(0), depthTex, prepassDepthTex, facetGradientTex, w, h, niveles, Nothing)
            End If
#End If
        Finally
            Gl43.ClipControl(origenDelLlamador)
        End Try
    End Sub

    ''' <summary>The clip origin of the passes: UPPER_LEFT (D3D rows); LOWER_LEFT only under the gate's mutant GateNoClipControl
    ''' (set explicitly: the frame's stage is already UPPER_LEFT, so leaving the origin alone would not be the mutant).</summary>
    Private Shared Function OrigenDeLasPasadas() As ClipOrigin
#If DEBUG Then
        If GateNoClipControl Then Return ClipOrigin.LowerLeft
#End If
        Return ClipOrigin.UpperLeft
    End Function

    ''' <summary>THE AO BLUR (shadows v3 §7, adenda 14: AppAoBlurLaw): <paramref name="levels"/> levels of <paramref name="blur"/> over RawAO's target - level l
    ''' reads by texelFetch (POINT: the site sse-sao-app-blur) the previous level's AO (the first, RawAO's .x), RawAO's depth key, CameraZ's level 0 (the cap),
    ''' the SAO's depth copy <paramref name="depthTex"/>, the z-prepass's depth copy <paramref name="prepassDepthTex"/> and its facet gradient
    ''' <paramref name="facetGradientTex"/> (the planes of the test); the first level writes the R16_UNORM intermediate, the last kSAO with BlurV 15993's law in
    ''' the other components; no level (0) = one copy pass into kSAO with that law. <paramref name="k"/> = RawAO's constants (SsaoInfos.y: 16012's radius).
    ''' <paramref name="eachLevel"/> (Debug, the M-AO sweep): called after each level with the texture it wrote.
    ''' <para>shadows v3 F5: the inputs are the caller's (<paramref name="aoIn"/> the first level's AO in .r, <paramref name="rawTex"/> RawAO's target with
    ''' its depth key in .yz, <paramref name="zTex"/> CameraZ's level 0, <paramref name="radiusNum"/> 16012's g_SSAOInfos.y): Run passes its own (RawAO's target
    ''' twice and the pyramid's view 0), --sse-sao-law's blur law (GateRunAppAoBlur) its synthetic subject.</para></summary>
    Private Sub RunAppAoBlur(blur As Shader_Base_Class, radiusNum As Single, aoIn As Integer, rawTex As Integer, zTex As Integer, depthTex As Integer,
                             prepassDepthTex As Integer, facetGradientTex As Integer, w As Integer, h As Integer, levels As Integer,
                             eachLevel As Action(Of Integer, Integer))
        If _aoVao = 0 Then _aoVao = GL.GenVertexArray()
        blur.Use()
        blur.SetFloat("uRadiusNum", radiusNum)
        blur.SetFloat("uFrameDepthCode", CSng(AppShadowLaw.FrameDepthCode))
        blur.SetFloat("uGammaEps", CSng(AppShadowLaw.Gamma(AppAoBlurLaw.EpsOps)))
        Dim src = aoIn
        Dim n = Math.Max(levels, 1)
        For l = 0 To n - 1
            Dim ultimo = l = n - 1
            Dim dst = If(ultimo, _kSao, _aoTmp)
            blur.Use()
            blur.SetInt("uLevel", If(levels = 0, -1, l))
            blur.SetBool("uFinal", ultimo)
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment0, dst, 0)
            Gl43.DrawBuffer(_fbo, DrawBufferMode.ColorAttachment0)
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo)
            GL.Viewport(0, 0, w, h)
            GL.ColorMask(True, True, True, True)
            Dim entradas = {src, rawTex, zTex, depthTex, prepassDepthTex, facetGradientTex}
            For u = 0 To entradas.Length - 1
                Gl43.BindTextureUnit(u, TextureTarget.Texture2D, entradas(u))
                Samplers.BindTo("sse-sao-app-blur", u, 0, 0, 0.0F, False)
            Next
            FullscreenPass.Draw(blur, _aoVao, entradas.Length)
            For u = 0 To entradas.Length - 1 : GL.BindSampler(u, 0) : Next
            If levels > 0 Then eachLevel?.Invoke(dst, l)
            src = dst
        Next
    End Sub

#If DEBUG Then
    ''' <summary>GATE (shadows v3 F0 / F3 M-AO): the phase sweep's delegate (texture, level - -1 = RawAO's target, else the blur's level l output -, w, h,
    ''' phase index) and its phase count M; Nothing = no sweep (ShadowGate --ao-grid, CierreEnLoteNpcGate --ao-sweep: ShadowAoSweep.Accumulate).</summary>
    Friend Shared GateAoSweep As Action(Of Integer, Integer, Integer, Integer, Integer)
    Friend Shared GateAoPhases As Integer = 4096

    ''' <summary>GATE ONLY (ShadowGate --sse-sao-law [sse-sao-law ao-blur], shadows v3 F5): the AO blur alone (RunAppAoBlur, the app's code) over the gate's
    ''' synthetic subject - <paramref name="aoRawTex"/> both the first level's AO (.r) and RawAO's depth key (.yz), as Run passes RawAO's target twice -, under the
    ''' passes' clip origin; the targets of a W x H frame (Ensure). <paramref name="levels"/> as Run computes them (AppAoBlurLaw.LevelsOf, 0 = the copy).</summary>
    Friend Sub GateRunAppAoBlur(blur As Shader_Base_Class, radiusNum As Single, aoRawTex As Integer, zTex As Integer, depthTex As Integer, prepassDepthTex As Integer,
                                facetGradientTex As Integer, w As Integer, h As Integer, levels As Integer)
        Ensure(w, h)
        Dim origenDelLlamador = Gl43.Origin
        Gl43.ClipControl(OrigenDeLasPasadas())
        Try
            RunAppAoBlur(blur, radiusNum, aoRawTex, aoRawTex, zTex, depthTex, prepassDepthTex, facetGradientTex, w, h, levels, Nothing)
        Finally
            Gl43.ClipControl(origenDelLlamador)
        End Try
    End Sub

    ''' <summary>GATE ONLY (--sse-sao-law [sse-sao-law ao-blur]): the blur's R16_UNORM intermediate - after a run of two levels, the first level's output (the
    ''' second level's input).</summary>
    Friend ReadOnly Property GateAoBlurIntermediateTexture As Integer
        Get
            Return _aoTmp
        End Get
    End Property

    ''' <summary>GATE ONLY (ShadowGate --sse-sao-law, its probe over a larger window): the passes' geometry drawn with the program, the
    ''' framebuffer and the viewport the caller bound; no depth, no blend, no culling, as Pass draws it.</summary>
    Friend Sub GateDrawGeometry()
        GL.Disable(EnableCap.DepthTest) : GL.DepthMask(False) : GL.Disable(EnableCap.Blend) : GL.Disable(EnableCap.CullFace)
        DrawGeometry()
    End Sub

    ''' <summary>GATE ONLY (ShadowGate --sse-snow-sss): RT 0x71 of the last frame (ISSnowSSS's output, D3D rows).</summary>
    Friend ReadOnly Property GateSnowSssTexture As Integer
        Get
            Return _snowSss
        End Get
    End Property
#End If

    ' ==== S4 F4.4: ISSnowSSS and the composite (the world render 0x141539F10, 0x14153A107..1CA) ====

    ''' <summary>The PS record of ISSnowSSS: the ImageSpaceManager's load 114 (is114_ISSnowSSS: VS 16022, PS 16023), the shader the
    ''' render 0x141544AB0 draws (0x141565090(shader, 0), F0.1).</summary>
    Friend Const SnowSssRecord As UInteger = 16023UI

    ''' <summary>The composite's PS record (the block's second call 0x14153A1CA): SseImageSpaceLaw.CompositeVariant(bSAOEnable, a fog
    ''' object AND bSAOApplyFog); <paramref name="fog"/> = the fog property the engine's 0x1414EC040 returns (the preview's:
    ''' SseFogLaw.PreviewFog), so 16004 (ISSAOCompositeSAOFog); the variant's record from CompositeRecords.</summary>
    Friend Shared Function CompositeRecord(fog As SseFogLaw.SseFogProperty?) As UInteger
        Dim saoOn = SseImageSpaceLaw.SaoEnableExeDefault, fogOn = fog.HasValue AndAlso SseImageSpaceLaw.SaoApplyFogExeDefault
#If DEBUG Then
        ' ShadowGate --sse-copy-branches [copy-branches iscopy]: the variant with bSAOEnable and the fog off (ISCopy) forced.
        If GateForceIsCopy Then saoOn = False : fogOn = False
#End If
        Return CompositeRecords((saoOn, fogOn))
    End Function

    ''' <summary>The inputs of SseImageSpaceLaw.CompositeVariant, all four (bSAOEnable, a fog object AND bSAOApplyFog).</summary>
    Private Shared ReadOnly CompositeVariantKeys As (SaoEnable As Boolean, Fog As Boolean)() = {(True, True), (True, False), (False, True), (False, False)}

    ''' <summary>The composite's PS record of every variant (SseImageSpaceLaw.CompositeVariant over its whole input): 16004, 16000, 16002, and
    ''' the ISCopy variant's - ISM id 0x22 (0x1414EE060(ISM, 0x22, 0x71, 1)) through the tail's numbering (SseImageSpaceSource.ProgramOfId).
    ''' The closed table CompositeRecord reads (S4 F4.2: ParityGate program-catalog-domain reads the post's requests as its elements).</summary>
    Friend Shared ReadOnly CompositeRecords As IReadOnlyDictionary(Of (SaoEnable As Boolean, Fog As Boolean), UInteger) = CompositeRecordsOf()

    Private Shared Function CompositeRecordsOf() As IReadOnlyDictionary(Of (SaoEnable As Boolean, Fog As Boolean), UInteger)
        Dim r As New Dictionary(Of (SaoEnable As Boolean, Fog As Boolean), UInteger)
        For Each k In CompositeVariantKeys
            Dim v = SseImageSpaceLaw.CompositeVariant(k.SaoEnable, k.Fog)
            r(k) = If(v.Record <> 0UI, v.Record, SseImageSpaceSource.ProgramOfId(v.IsmCopyId).Value.Ps)
        Next
        Return r
    End Function

    ''' <summary>The PS record of the composite's ISCopy variant (bSAOEnable and the fog off: CompositeRecords).</summary>
    Friend Shared Function IsCopyRecord() As UInteger
        Return CompositeRecords((False, False))
    End Function

    ''' <summary>ISCopySubRegionCS (ISM+0x198), the copy of RT 1 into RT 0x71 when ISSnowSSS does not draw (SseImageSpaceLaw.SnowSssDraws):
    ''' CS record 15965 (is081_ISCopySubRegionCS).</summary>
    Friend Const CopySubRegionRecord As UInteger = 15965UI

    ''' <summary>F9: every record the frame after the block can draw, the closed list ProgramCatalog's sse-imagespace family asks for
    ''' (ProgramCatalog.SsePostImageSpaceRecords, with SseSaoPrograms.Records): ISSnowSSS and ISCopySubRegionCS (SseImageSpaceLaw.SnowSssDraws
    ''' picks one), then the four composites of CompositeRecords (16004, 16000, 16002 and ISCopy).</summary>
    Friend Shared ReadOnly SnowCompositeRecords As UInteger() = {SnowSssRecord, CopySubRegionRecord}.Concat(CompositeVariantKeys.Select(Function(k) CompositeRecords(k))).ToArray()

#If DEBUG Then
    ''' <summary>GATE ONLY (ShadowGate --sse-copy-branches): the entries the .data values never take, forced - ISCopySubRegionCS instead of
    ''' ISSnowSSS (GateForceCopyCs) and the composite's ISCopy variant (GateForceIsCopy). The gate sets them and restores them in a Finally.</summary>
    Friend Shared GateForceCopyCs As Boolean
    Friend Shared GateForceIsCopy As Boolean
#End If

    ''' <summary>ISCopySubRegionCS (0x14153A14E..196): 0x141540EF0(obj, 1, 0x71, 0) sets the mode +0x60 = 2 (render targets) with source RT 1
    ''' +0x30 and destination RT 0x71 +0x34; 0x141540F70(obj, 0, 0, [0x14333561C], [0x143335620], 0, 0) writes srcRect +0x40..+0x4C = (0, 0,
    ''' W, H) - the frame's size, the same globals the SAO block reads as W x H (0x141542006 / 0x14154200D) - and destOffset +0x50..+0x54 = 0,
    ''' +0x58 = 0 (0x141540F70..F92); 0x141540DB0 binds the source's SRV at t0 and the destination's UAV at u0 (mode 2, 0x141540E1A..E39),
    ''' uploads CB0 = the 0x20 bytes from +0x40 (0x141540E3E..E4F, 0x141010570) and dispatches ((W + 7) &gt;&gt; 3, (H + 7) &gt;&gt; 3, 1)
    ''' (0x141540E60..E81). The CB0 rows hold integers: their bits go up as the floats the uniforms carry (the text reads floatBitsToInt).</summary>
    Public Sub RunCopySubRegion(engine As SseEnginePrograms, sourceTex As Integer, w As Integer, h As Integer)
        If w <= 0 OrElse h <= 0 Then Return
        Ensure(w, h)
        Dim p = engine.ImageSpaceProgram(CopySubRegionRecord)
        p.Use()
        Dim sx = 0
#If DEBUG Then
        ' ShadowGate --sse-copy-branches [copy-branches cs]: the source rectangle one texel to the right.
        If Fo4GBufferConstants.GateMutantOn("sss-copy-cs-src-shift") Then sx = 1
#End If
        Dim i2f = Function(i As Integer) BitConverter.Int32BitsToSingle(i)
        p.SetVector4("srcRect", New Vector4(i2f(sx), i2f(0), i2f(w), i2f(h)))
        p.SetVector4("destOffset", New Vector4(i2f(0), i2f(0), i2f(0), i2f(0)))
        Gl43.BindTextureUnit(0, TextureTarget.Texture2D, sourceTex)
        GL.BindSampler(0, 0)
        GL.BindImageTexture(0, _snowSss, 0, False, 0, TextureAccess.WriteOnly, SizedInternalFormat.R11fG11fB10f)
        GL.DispatchCompute((w + 7) >> 3, (h + 7) >> 3, 1)
        GL.MemoryBarrier(MemoryBarrierFlags.TextureFetchBarrierBit Or MemoryBarrierFlags.ShaderImageAccessBarrierBit)
        GL.BindImageTexture(0, 0, 0, False, 0, TextureAccess.WriteOnly, SizedInternalFormat.R11fG11fB10f)
        Gl43.UnbindTextureUnit(0)
        GL.UseProgram(0)
    End Sub

    ''' <summary>The mip 0 of CameraZ (RT 0x32, the depth ISSnowSSS reads in its slot 0 [0x143333310], F0.1): the pyramid's level-0 view
    ''' of the last Run (0 before it).</summary>
    Friend ReadOnly Property CameraZLevel0Texture As Integer
        Get
            Return If(_views Is Nothing, 0, _views(0))
        End Get
    End Property

    ''' <summary>RT 0x71 (the composite's t0).</summary>
    Friend ReadOnly Property SnowSssTexture As Integer
        Get
            Return _snowSss
        End Get
    End Property

    ''' <summary>ISSnowSSS (0x141544AB0(obj, src, 0x71), F0.1): PS 16023 on the square into RT 0x71 with t0 = the mip 0 of CameraZ, t1 =
    ''' <paramref name="sourceTex"/> (RT src, the scene), t2 = <paramref name="snowSpecAlpha"/> (RT 0x70), each with the engine's pair
    ''' (SseImageSpaceLaw.SnowSssInputPairs); g_SSSDarkColor / g_SSSParameters = <paramref name="darkColor"/> / <paramref name="parameters"/>
    ''' (SseImageSpaceLaw.SnowSssDarkColor / SnowSssParameters); cb12 rows 43 / 44. Under the caller's D3D-order stage: every input in D3D
    ''' rows. The caller's clip origin is restored.</summary>
    Public Sub RunSnowSss(engine As SseEnginePrograms, sourceTex As Integer, snowSpecAlpha As Integer, w As Integer, h As Integer,
                          darkColor As Vector4, parameters As Vector4)
        If w <= 0 OrElse h <= 0 Then Return
        Ensure(w, h)
#If DEBUG Then
        ' ShadowGate --sse-snow-sss [snow-sss]: RT 0x71 a plain copy of the source instead of 16023 (the snow would not change).
        If Fo4GBufferConstants.GateMutantOn("sss-skip") Then
            GL.CopyImageSubData(sourceTex, ImageTarget.Texture2D, 0, 0, 0, 0, _snowSss, ImageTarget.Texture2D, 0, 0, 0, 0, w, h, 1)
            Return
        End If
#End If
        Dim origenDelLlamador = Gl43.Origin
        Gl43.ClipControl(OrigenDeLasPasadas())
        Try
            Dim p = engine.ImageSpaceProgram(SnowSssRecord)
            p.Use()
#If DEBUG Then
            ' ShadowGate --sse-snow-sss [snow-sss constants] directed mutant (rev-L6-4 of the S5 closing): fSnowSSSDarkColorIntensity x 2
            If Fo4GBufferConstants.GateMutantOn("snow-sss-dark-intensity") Then darkColor.W *= 2.0F
#End If
            p.SetVector4("g_SSSDarkColor", darkColor)
            p.SetVector4("g_SSSParameters", parameters)
            Cb12(p)
            Dim pr = SseImageSpaceLaw.SnowSssInputPairs
            Dim depthAddr = pr(0).Addr
#If DEBUG Then
            ' ShadowGate --sse-snow-sss [snow-sss sampler]: the depth read with ADDR 3 (wrap) instead of the block's ADDR 0.
            If Fo4GBufferConstants.GateMutantOn("sss-depth-addr3") Then depthAddr = 3
#End If
            Pass(p, _snowSss, w, h, {New ChainInput(0, CameraZLevel0Texture, depthAddr, pr(0).Filt),
                                     New ChainInput(1, sourceTex, pr(1).Addr, pr(1).Filt),
                                     New ChainInput(2, snowSpecAlpha, pr(2).Addr, pr(2).Filt)}, "sse-snow-sss")
        Finally
            Gl43.ClipControl(origenDelLlamador)
        End Try
    End Sub

    ''' <summary>The composite's inputs: t1 kSAO (RT 0x2E + bSAODownscaled 0), t2 the depth (DS [0x14333637C]), t3 the normals / SSR mask,
    ''' t4 RT 0x70, t5 the shadow mask (RT 0x12), t6 the SSR source (RT 0x6E / 0x6D: the NULL SRV, SSR is not drawn); t0 is RT 0x71 of
    ''' these targets; <see cref="Coverage"/> = the app's coverage (unit 7, the APP section of 16004).</summary>
    Friend Structure CompositeInputs
        Public KSao As Integer, Depth As Integer, Normals As Integer, SnowSpecAlpha As Integer, ShadowMask As Integer, SsrSource As Integer
        Public Coverage As Integer
    End Structure

    ''' <summary>The composite (the block's second call 0x14153A1CA, s4_re 5): PS <paramref name="rec"/> on the square into
    ''' <paramref name="target"/> (the scene), t0 = RT 0x71 and the inputs of <paramref name="inp"/> with the engine's pairs
    ''' (SseImageSpaceLaw.CompositeInputPairs), the coverage of the app at unit 7 (point, the pixel's own texel); its eleven registers
    ''' <paramref name="k"/> (SseImageSpaceLaw.CompositeConstantsOf) and the cb12 rows it reads (CompositeCb12). Under the caller's D3D-order
    ''' stage. The caller's clip origin is restored.</summary>
    Public Sub RunComposite(engine As SseEnginePrograms, rec As UInteger, inp As CompositeInputs, target As Integer, w As Integer, h As Integer,
                            k As SseImageSpaceLaw.CompositeConstants, fr As Fo4FrameRows)
        If w <= 0 OrElse h <= 0 Then Return
        Ensure(w, h)
        If rec = IsCopyRecord() Then
            ' The ISCopy variant: RenderEffect 0x1414EE060(ISM, 0x22, src 0x71, dst 1) - the effect's input (RT 0x71) with FILT 0 and ADDR 0
            ' (the descriptor's init, 11e R1), its output the scene; the PS reads t0 and cb12 43 / 44.
#If DEBUG Then
            ' ShadowGate --sse-copy-branches [copy-branches iscopy]: the copy not drawn.
            If Fo4GBufferConstants.GateMutantOn("comp-iscopy-skip") Then Return
#End If
            Dim origen = Gl43.Origin
            Gl43.ClipControl(OrigenDeLasPasadas())
            Try
                Dim c = engine.ImageSpaceProgram(rec)
                c.Use()
                Cb12(c)
                Pass(c, target, w, h, {New ChainInput(0, _snowSss, 0, 0)}, "sse-composite")
            Finally
                Gl43.ClipControl(origen)
            End Try
            Return
        End If
        Dim origenDelLlamador = Gl43.Origin
        Gl43.ClipControl(OrigenDeLasPasadas())
        Try
            Dim p = engine.ImageSpaceProgram(rec)
            p.Use()
            p.SetVector4("FogParam", k.FogParam)
            p.SetVector4("FogNearColor", k.FogNearColor)
            p.SetVector4("FogFarColor", k.FogFarColor)
            p.SetVector4("CameraNearFar", k.CameraNearFar)
            ' cb2[4] LightDirection (k.LightDirection, written by the engine 0x141542D33..DD6) is read by none of the composite's PS: 16004,
            ' 16000 and 16002 read cb2[0..3] and cb2[5..10] (is104 / is102 / is103 .asm, dcl CB2[11]), so their texts declare no uniform
            ' for it and nothing is uploaded (ParityGate uniform-census).
            p.SetVector4("EyePosition", k.EyePosition)
            p.SetVector4("SparklesParameters1", k.Sparkles1)
            p.SetVector4("SparklesParameters2", k.Sparkles2)
            p.SetVector4("SparklesParameters3", k.Sparkles3)
            p.SetVector4("SparklesParameters4", k.Sparkles4)
            p.SetVector4("SSRParams", k.SsrParams)
            Cb12(p)
            CompositeCb12(p, fr)
            Dim pr = SseImageSpaceLaw.CompositeInputPairs
            Dim t0Filt = pr(0).Filt
#If DEBUG Then
            ' ShadowGate --sse-composite [sse-composite sampler]: t0 read with FILT 1 instead of the second call's FILT 0.
            If Fo4GBufferConstants.GateMutantOn("comp-t0-filt1") Then t0Filt = 1
#End If
            Dim tex = {_snowSss, inp.KSao, inp.Depth, inp.Normals, inp.SnowSpecAlpha, inp.ShadowMask, inp.SsrSource}
            Dim entradas As New List(Of ChainInput)
            For u = 0 To 6
                entradas.Add(New ChainInput(u, tex(u), pr(u).Addr, If(u = 0, t0Filt, pr(u).Filt)))
            Next
            ' APP (decision of the PLAN, S4 F2.3): the composite's coverage, read at the pixel's own texel (point, clamped).
            entradas.Add(New ChainInput(7, inp.Coverage, 0, 0))
            Pass(p, target, w, h, entradas.ToArray(), "sse-composite")
        Finally
            Gl43.ClipControl(origenDelLlamador)
        End Try
    End Sub

    ''' <summary>The cb12 rows 16004 reads besides 43 / 44 (Cb12), Skyrim SE's (asm2glsl.SSE_CB12, the writer 0x14100AE80): rows 32..35
    ''' scb12_invviewproj (SseLightingConstants.Cb12InvViewProj) and row 40 scb12_eye (Cb12Eye), the frame's rows.</summary>
    Private Shared Sub CompositeCb12(p As Shader_Base_Class, fr As Fo4FrameRows)
        p.SetVector4Array("scb12_invviewproj", SseLightingConstants.Cb12InvViewProj(fr))
        p.SetVector4("scb12_eye", SseLightingConstants.Cb12Eye(fr))
    End Sub

    Public Sub Free()
        If _fbo <> 0 Then GL.DeleteFramebuffer(_fbo) : _fbo = 0
        If _views IsNot Nothing Then
            For Each v In _views
                If v <> 0 Then GL.DeleteTexture(v)
            Next
            _views = Nothing
        End If
        For Each t In {_pyramid, _ao, _aoTmp, _kSao, _snowSss}
            If t <> 0 Then GL.DeleteTexture(t)
        Next
        _pyramid = 0 : _ao = 0 : _aoTmp = 0 : _kSao = 0 : _snowSss = 0
        If _aoVao <> 0 Then GL.DeleteVertexArray(_aoVao) : _aoVao = 0
        FreeIsmQuad()
#If DEBUG Then
        If _triVao <> 0 Then GL.DeleteVertexArray(_triVao) : _triVao = 0
        If _triVbo <> 0 Then GL.DeleteBuffer(_triVbo) : _triVbo = 0
#End If
        _w = 0 : _h = 0 : _levels = 0
    End Sub
End Class

''' <summary>THE REFRACTION TARGETS OF ONE PREVIEW (Tools/re-docs/RE_REFRACTION_BOTH_2026-10-03.md).
''' <para>Normals: SSE RT 0xD kREFRACTION_NORMALS = R8G8B8A8_UNORM (0x14153B73F..759: saturates, 1/255 steps); FO4 logical RT
''' 0xE = R11G11B10_FLOAT (0x142233E88..ECC: no alpha - it samples as 1 -, negatives to 0). Cleared to (0.5, 0.5, 0, 0) on the
''' first bind of the frame; the pass tests against the frame's depth (the shared depth renderbuffer of the offscreen
''' targets, or a copy of the window's depth).</para>
''' <para>S4 F4.6 (user decision D-S4-5b, 15-nov, "Los dos, como el juego"): the direct frame's ISRefraction (post off) is the engine's
''' record of each game - Skyrim SE's PS 15822 on the ImageSpaceManager's square, Fallout 4's i3658 on its triangle - in the D3D rows the
''' engine's programs read and write (ApplyImageSpaceEngine); an ImageSpaceChainBase pass, so the samplers are the seat's and the gates
''' observe it (GatePassDone).</para></summary>
Friend NotInheritable Class RefractionTargets
    Inherits ImageSpaceChainBase

    Private _normalsTex As Integer, _normalsFmt As SizedInternalFormat, _normalsFbo As Integer
    Private _depthCopy As New SceneDepthCopy()
    Private _w As Integer, _h As Integer
    ''' <summary>The direct frame's pass (ApplyImageSpaceEngine), in D3D rows: the frame's colour turned (t0), the normals turned (t1) and
    ''' the pass's output (the frame's format), allocated for the frame's size and formats.</summary>
    Private _sceneD3d, _normalsD3d, _outD3d As Integer
#If DEBUG Then
    ''' <summary>GATE ONLY (rev-L7-1 of the S5 closing, ShadowGate --sse-post-law's direct case): the direct pass's inputs of the last frame -
    ''' the frame's colour in D3D rows (t0) and the normals (t1: their D3D-rows copy when the frame runs on D3D rows, else the normals target).</summary>
    Friend ReadOnly Property GateDirectInputs As (SceneD3d As Integer, NormalsD3d As Integer, Normals As Integer)
        Get
            Return (_sceneD3d, _normalsD3d, _normalsTex)
        End Get
    End Property
#End If
    Private _directW, _directH As Integer, _directFmt, _directNormalsFmt As SizedInternalFormat
    ''' <summary>The game of the pass being drawn (DrawGeometry: the square of Skyrim SE, the triangle of Fallout 4).</summary>
    Private _drawSse As Boolean

    ''' <param name="samplers">The control's sampler seat (ImageSpaceChainBase: the direct frame's pass binds its inputs' pairs through it).</param>
    Friend Sub New(samplers As TextureSamplers)
        MyBase.New(samplers)
    End Sub

    Protected Overrides ReadOnly Property SamplerSite As String
        Get
            Return "refraction-direct"
        End Get
    End Property

    ''' <summary>The ImageSpaceManager's geometry of the game being drawn: Skyrim SE's square (ISM + 0x48), Fallout 4's triangle (ISM + 0x28).</summary>
    Protected Overrides Sub DrawGeometry()
        If _drawSse Then DrawIsmQuad() Else DrawIsmTriangle()
    End Sub

    Public ReadOnly Property NormalsTexture As Integer
        Get
            Return _normalsTex
        End Get
    End Property

    ''' <summary>The normals target's format (BeginNormals: Skyrim SE RGBA8, Fallout 4 R11F_G11F_B10F): the row mirror of the frame's
    ''' D3D-order stage turns it in it (PreviewControl.EndD3dRowsStage).</summary>
    Public ReadOnly Property NormalsFormat As SizedInternalFormat
        Get
            Return _normalsFmt
        End Get
    End Property

    ''' <summary>Binds the normals target (allocated / reallocated for the game and size), with <paramref name="depthRb"/>
    ''' (the offscreen frame's depth renderbuffer) or, when 0, a copy of <paramref name="frameFbo"/>'s depth, and clears it.</summary>
    Public Sub BeginNormals(isSse As Boolean, w As Integer, h As Integer, depthRb As Integer, frameFbo As Integer)
        Dim fmt = If(isSse, SizedInternalFormat.Rgba8, SizedInternalFormat.R11fG11fB10f)
        If _normalsTex = 0 OrElse w <> _w OrElse h <> _h OrElse fmt <> _normalsFmt Then
            FreeNormals()
            _normalsTex = Gl43.CreateTexture(TextureTarget.Texture2D)
            Gl43.TexStorage2D(_normalsTex, TextureTarget2d.Texture2D, 1, fmt, w, h)
            For Each prm In {TextureParameterName.TextureMinFilter, TextureParameterName.TextureMagFilter}
                Gl43.TexParameter(_normalsTex, TextureTarget.Texture2D, prm, CInt(TextureMinFilter.Nearest))
            Next
            For Each prm In {TextureParameterName.TextureWrapS, TextureParameterName.TextureWrapT}
                Gl43.TexParameter(_normalsTex, TextureTarget.Texture2D, prm, CInt(TextureWrapMode.ClampToEdge))
            Next
            _normalsFbo = GL.GenFramebuffer()
            _normalsFmt = fmt : _w = w : _h = h
        End If
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _normalsFbo)
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, _normalsTex, 0)
        If depthRb <> 0 Then
            GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment, RenderbufferTarget.Renderbuffer, depthRb)
        Else
            _depthCopy.CopyFrom(frameFbo, w, h)
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _normalsFbo)
            GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment, TextureTarget.Texture2D, _depthCopy.Texture, 0)
        End If
        GL.DrawBuffer(DrawBufferMode.ColorAttachment0)
        GL.Viewport(0, 0, w, h)
        GL.ColorMask(True, True, True, True)
        GL.ClearBuffer(ClearBuffer.Color, 0, New Single() {0.5F, 0.5F, 0.0F, 0.0F})
    End Sub

    ''' <summary>The direct frame's targets in D3D rows for a <paramref name="w"/> x <paramref name="h"/> frame of format
    ''' <paramref name="sceneFmt"/> with normals of this frame's format (allocated / reallocated on a change; every texel is written by
    ''' each use: the blits and the pass cover the frame).</summary>
    Private Sub EnsureDirect(w As Integer, h As Integer, sceneFmt As SizedInternalFormat)
        If _fbo <> 0 AndAlso w = _directW AndAlso h = _directH AndAlso sceneFmt = _directFmt AndAlso _normalsFmt = _directNormalsFmt Then Return
        FreeDirect()
        _fbo = Gl43.CreateFramebuffer()
        _sceneD3d = Tex(sceneFmt, w, h)
        _outD3d = Tex(sceneFmt, w, h)
        _normalsD3d = Tex(_normalsFmt, w, h)
        _directW = w : _directH = h : _directFmt = sceneFmt : _directNormalsFmt = _normalsFmt
    End Sub

    ''' <summary>THE DIRECT FRAME'S ISREFRACTION, both games (S4 F4.6, D-S4-5b): the engine's record <paramref name="program"/> (Skyrim SE PS
    ''' 15822, effect id 1; Fallout 4 i3658, effect 5) over attachment 0 of <paramref name="targetFbo"/> (0 = the window's back buffer), whose
    ''' colour and the refraction normals are in GL rows (EndD3dRowsStage turned them; a frame into the window is drawn in GL rows). The
    ''' engine's programs read and write their targets in D3D rows (s4_re 7: ISRefraction adds o.y with v growing downward), so - as the
    ''' chains of the post (S4 F4.5) - the frame's colour is copied turned to D3D rows (t0) and the normals are copied turned (t1); the pass
    ''' runs under UPPER_LEFT on the game's geometry (the square of Skyrim SE, ISM + 0x48; the triangle of Fallout 4, ISM + 0x28) into a
    ''' target of the frame's format; and its output is written turned back to GL rows over the frame (FrameRowMirror: NEAREST blits of the
    ''' same size and format, nothing converted). The inputs' pairs: t0 FILT 1, t1 FILT 0, ADDR 0 - Skyrim SE the ones of the chain's
    ''' ISRefraction (t0 RT 1 FILT 1, t1 RT 0xD FILT 0: SseImageSpaceChain), Fallout 4 ImageSpaceEffectRefraction::Render 0x142255B70 (the
    ''' scene with +0x1C = 1, the normals with +0x1C = 0, RE_REFRACTION_BOTH 4.6). Constants: Tint = RefractionLaw.ImageSpaceConstants of the
    ''' game (cb2[0], both records); Skyrim SE's cb12 rows 43 / 44 (the dynamic resolution, off). The caller's clip origin is restored.</summary>
    Public Sub ApplyImageSpaceEngine(program As Shader_Base_Class, isSse As Boolean, targetFbo As Integer, sceneFmt As SizedInternalFormat,
                                     w As Integer, h As Integer, rows As FrameRowMirror)
        rows.Ensure(w, h)
        EnsureDirect(w, h, sceneFmt)
        ' D-S4-5b: in D3D rows (ShadowGate --sse-refraction-rows mutant refraction-direct-rows-gl: the pass on the GL rows, S3's Fallout 4).
        Dim turn = TurnRows("refraction-direct-rows-gl")
        Dim turnBack = turn
#If DEBUG Then
        ' ShadowGate --sse-refraction-rows mutant: the D3D-row output written over the frame without the turn back.
        If Fo4GBufferConstants.GateMutantOn("refraction-direct-write-unturned") Then turnBack = False
#End If
        rows.CopyFramebufferColour(targetFbo, _sceneD3d, turn)
        Dim normals = _normalsTex
        If turn Then
            rows.CopyMirrored(_normalsTex, ImageTarget.Texture2D, _normalsD3d, _normalsFmt)
            normals = _normalsD3d
        End If
        Dim origen = Gl43.Origin
        Gl43.ClipControl(ClipOrigin.UpperLeft)
        Try
            _drawSse = isSse
            program.Use()
            program.SetVector4("Tint", RefractionLaw.ImageSpaceConstants(isSse))
            If isSse Then SseDynamicResolutionRows(program)
            Dim t0Filt = 1
#If DEBUG Then
            ' ShadowGate --sse-refraction-rows [refraction-rows direct inputs]: the scene read with FILT 0 instead of the effect's FILT 1.
            If Fo4GBufferConstants.GateMutantOn("refraction-direct-t0-filt0") Then t0Filt = 0
#End If
            Pass(program, _outD3d, w, h, {New ChainInput(0, _sceneD3d, 0, t0Filt), New ChainInput(1, normals, 0, 0)})
        Finally
            Gl43.ClipControl(origen)
        End Try
        rows.WriteFramebufferColour(_outD3d, targetFbo, turnBack)
        ' the state the full-screen passes leave (FullscreenPass.Draw, then depth back on): what the frame draws next finds it as before
        GL.Enable(EnableCap.CullFace)
        GL.DepthMask(True)
        GL.Enable(EnableCap.DepthTest)
    End Sub

    Private Sub FreeNormals()
        If _normalsFbo <> 0 Then GL.DeleteFramebuffer(_normalsFbo) : _normalsFbo = 0
        If _normalsTex <> 0 Then GL.DeleteTexture(_normalsTex) : _normalsTex = 0
        _w = 0 : _h = 0
    End Sub

    Private Sub FreeDirect()
        For Each t In {_sceneD3d, _normalsD3d, _outD3d}
            If t <> 0 Then GL.DeleteTexture(t)
        Next
        _sceneD3d = 0 : _normalsD3d = 0 : _outD3d = 0
        If _fbo <> 0 Then GL.DeleteFramebuffer(_fbo) : _fbo = 0
        _directW = 0 : _directH = 0
    End Sub

    ''' <summary>Frees the targets and the two geometries (the context must be current; the samplers are the seat's).</summary>
    Public Sub Free()
        FreeNormals()
        FreeDirect()
        _depthCopy.Free()
        FreeIsmQuad()
        FreeIsmTriangle()
    End Sub
End Class

''' <summary>THE SCENE DEPTH THE EFFECT SHADERS' SOFT FADE READS (one GL context), as the engine binds it to t3: FO4 the
''' world's depth (logical depth-stencil 1, 0x1422250D0 -&gt; 0x14183A530), SSE the post-z-prepass copy (depth-stencil 7,
''' 0x141556AD5). Both hold the opaque geometry already drawn; the preview copies its depth after the OPAQUE and CUTOUT
''' groups (Render.RenderAll), with ONE mechanism for the three frame paths (HDR target, display target, window): a
''' copy from the framebuffer being drawn. A copy and not the live depth: FO4 effects in the alpha list write depth
''' (Fo4RenderPassLaw / RenderableMesh.ResolveColourDepthState), and sampling the attachment being written is a feedback loop; the engine reads a
''' read-only view (0x14183C863). Tools/re-docs/DISENO_SOFT_EFFECTS_2026-10-03.md.</summary>
Friend NotInheritable Class SceneDepthCopy
    Private _tex As Integer, _w As Integer, _h As Integer

    Public ReadOnly Property Texture As Integer
        Get
            Return _tex
        End Get
    End Property

    ''' <summary>Copies the depth of framebuffer <paramref name="fbo"/> (0 = the window), w x h from the origin.</summary>
    Public Sub CopyFrom(fbo As Integer, w As Integer, h As Integer)
        If w <= 0 OrElse h <= 0 Then Return
        If _tex = 0 OrElse w <> _w OrElse h <> _h Then
            Free()
            _tex = Gl43.CreateTexture(TextureTarget.Texture2D)
            ' Same format as the frame's depth (Depth24Stencil8, SceneTargets and the window): a depth copy needs it.
            Gl43.TexStorage2D(_tex, TextureTarget2d.Texture2D, 1, SizedInternalFormat.Depth24Stencil8, w, h)
            Gl43.TexParameter(_tex, TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, CInt(TextureMinFilter.Nearest))
            Gl43.TexParameter(_tex, TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, CInt(TextureMagFilter.Nearest))
            Gl43.TexParameter(_tex, TextureTarget.Texture2D, TextureParameterName.TextureWrapS, CInt(TextureWrapMode.ClampToEdge))
            Gl43.TexParameter(_tex, TextureTarget.Texture2D, TextureParameterName.TextureWrapT, CInt(TextureWrapMode.ClampToEdge))
            Gl43.TexParameter(_tex, TextureTarget.Texture2D, TextureParameterName.DepthStencilTextureMode, CInt(All.DepthComponent))
            _w = w : _h = h
        End If
        ' The read framebuffer is the one being drawn (RenderScene binds both): the copy reads its depth buffer.
        GL.BindFramebuffer(FramebufferTarget.ReadFramebuffer, fbo)
        Gl43.CopyTexSubImage2D(_tex, TextureTarget.Texture2D, 0, 0, 0, 0, 0, w, h)
    End Sub

    Public Sub Free()
        If _tex <> 0 Then GL.DeleteTexture(_tex) : _tex = 0
        _w = 0 : _h = 0
    End Sub
End Class

''' <summary>THE FRAME TARGETS OF ONE PREVIEW (one GL context).
''' <para>HDR target (the engine's forward target is R11G11B10_FLOAT, 0x142233F0A / 0x1421F9412):
''' attachment 0 = linear radiance R11F_G11F_B10F; attachment 1 = the composition's weights RGBA8 (r the
''' scene's, g the actor's, b how much of the background is hidden; SceneComposition); attachment 2 = RGBA8 factor on the
''' background in display values (UI, cleared to 1; multiplied by the ground's shadow and by the draws that let the
''' destination through by colour, SetCompositionOutputs); attachment 6 = R11F_G11F_B10F added light (SceneComposition's A), allocated by the
''' first frame with an additive draw. Display target: RGBA8, what is presented and what every read (capture, pixel probe) reads.
''' One depth/stencil renderbuffer (24/8, like the window's) is shared by both, so what is drawn after the
''' post (wireframes) depth-tests against the scene.</para>
''' <para>THE PICTURE THE WINDOW HAS IS KEPT while a frame is drawn (25-dec-2026): there are two display targets, and a frame is drawn into the one
''' the window is not showing (BeginFrame). The frame that cannot be finished (a program still being built) is let go (EndFrame) and the
''' kept picture is what is presented again, whatever Windows did with the window's contents meanwhile. A new size carries it over.</para>
''' <para>Allocated lazily by the first frame (a control that never renders allocates nothing), reallocated
''' on resize, freed with the control.</para></summary>
Friend NotInheritable Class SceneTargets
    Private _w As Integer, _h As Integer
    Private _hdrFbo As Integer, _displayFbo As Integer
    Private _sceneTex As Integer, _coverageTex As Integer, _bgShadowTex As Integer
    ''' <summary>Attachment 3: the SSE SAO normals target (o2 of the opaque MRT, R8G8B8A8_UNORM; RE_SAO_BOTH 7.1, 11).</summary>
    Private _aoNormalTex As Integer
    ''' <summary>Attachment 4: kSNOW_SPECALPHA (RT 0x70, R8G8_UNORM, 0x14153B87B..8A3 / 0x14153BA78..A89).</summary>
    Private _snowSpecAlphaTex As Integer
    Private _displayRb As Integer, _depthRb As Integer
    ''' <summary>The other display target: during a frame (_enCuadro) the one with the window's picture, else free.</summary>
    Private _otherFbo As Integer, _otherRb As Integer
    Private _enCuadro As Boolean

    ''' <summary>A picture was presented from these targets, and is in one of them.</summary>
    Friend ReadOnly Property HasShown As Boolean
        Get
            Return _hasShown
        End Get
    End Property
    Private _hasShown As Boolean

    ''' <summary>The kept picture was drawn at another size (CarryShown).</summary>
    Friend ReadOnly Property ShownResized As Boolean
        Get
            Return _shownResized
        End Get
    End Property
    Private _shownResized As Boolean

    Public ReadOnly Property HdrFramebuffer As Integer
        Get
            Return _hdrFbo
        End Get
    End Property

    Public ReadOnly Property DisplayFramebuffer As Integer
        Get
            Return _displayFbo
        End Get
    End Property

    ''' <summary>Attachment 0 of the HDR target, the linear radiance (0 before the first Ensure).</summary>
    Public ReadOnly Property SceneTexture As Integer
        Get
            Return _sceneTex
        End Get
    End Property

    ''' <summary>Attachment 1 of the HDR target, the coverage (0 before the first Ensure).</summary>
    Public ReadOnly Property CoverageTexture As Integer
        Get
            Return _coverageTex
        End Get
    End Property

    ''' <summary>Attachment 2 of the HDR target: the ground catcher's display-space factor on the background (RGBA8).</summary>
    Public ReadOnly Property BgShadowTexture As Integer
        Get
            Return _bgShadowTex
        End Get
    End Property

    ''' <summary>Attachment 3 of the HDR target, the SSE SAO normals (0 before the first Ensure).</summary>
    Public ReadOnly Property AoNormalTexture As Integer
        Get
            Return _aoNormalTex
        End Get
    End Property

    ''' <summary>Attachment 4 of the HDR target, kSNOW_SPECALPHA (RT 0x70, R8G8_UNORM; 0 before the first Ensure).</summary>
    Public ReadOnly Property SnowSpecAlphaTexture As Integer
        Get
            Return _snowSpecAlphaTex
        End Get
    End Property

    ''' <summary>The display target's colour renderbuffer (0 before the first Ensure).</summary>
    Public ReadOnly Property DisplayRenderbuffer As Integer
        Get
            Return _displayRb
        End Get
    End Property

    ''' <summary>The depth/stencil renderbuffer both targets share (0 before the first Ensure).</summary>
    Public ReadOnly Property DepthRenderbuffer As Integer
        Get
            Return _depthRb
        End Get
    End Property

    ''' <summary>Which targets these are: one more each time <see cref="Ensure"/> makes them (0 before the first). What attaches one of them to a framebuffer of its own compares this,
    ''' never the object's name, which GL gives again once the object is deleted.</summary>
    Public ReadOnly Property Generation As Long
        Get
            Return _generation
        End Get
    End Property
    Private _generation As Long

    ''' <summary>The targets at <paramref name="w"/> x <paramref name="h"/> (made when the size changed). <paramref name="backColor"/>: what a new
    ''' size shows of the kept picture where that picture did not reach.</summary>
    Public Function Ensure(w As Integer, h As Integer, backColor As Color) As Boolean
        If w <= 0 OrElse h <= 0 Then Return False
        If _displayFbo <> 0 AndAlso w = _w AndAlso h = _h Then Return True
        ' the window's picture outlives its targets (CarryShown), taken out of them before they are freed
        Dim enCuadro = _enCuadro, teniaImagen = _hasShown, wAntes = _w, hAntes = _h
        Dim fboImagen = 0, rbImagen = 0
        If teniaImagen Then
            If enCuadro Then
                fboImagen = _otherFbo : rbImagen = _otherRb
                _otherFbo = 0 : _otherRb = 0
            Else
                fboImagen = _displayFbo : rbImagen = _displayRb
                _displayFbo = 0 : _displayRb = 0
            End If
        End If
        FreeFrame()
        _generation += 1

        _depthRb = GL.GenRenderbuffer()
        GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _depthRb)
        GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, RenderbufferStorage.Depth24Stencil8, w, h)
        _displayRb = NewDisplayBuffer(w, h)
        _otherRb = NewDisplayBuffer(w, h)
        GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, 0)

        _sceneTex = NewTarget(SizedInternalFormat.R11fG11fB10f, w, h)
        _coverageTex = NewTarget(SizedInternalFormat.Rgba8, w, h)
        _bgShadowTex = NewTarget(SizedInternalFormat.Rgba8, w, h)
        _aoNormalTex = NewTarget(SizedInternalFormat.Rgba8, w, h)
        _snowSpecAlphaTex = NewTarget(SizedInternalFormat.Rg8, w, h)

        Dim ok = True
        _displayFbo = NewDisplayFramebuffer(_displayRb, ok)
        _otherFbo = NewDisplayFramebuffer(_otherRb, ok)

        _hdrFbo = GL.GenFramebuffer()
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _hdrFbo)
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, _sceneTex, 0)
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment1, TextureTarget.Texture2D, _coverageTex, 0)
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment2, TextureTarget.Texture2D, _bgShadowTex, 0)
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment3, TextureTarget.Texture2D, _aoNormalTex, 0)
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment4, TextureTarget.Texture2D, _snowSpecAlphaTex, 0)
        GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment, RenderbufferTarget.Renderbuffer, _depthRb)
        GL.DrawBuffers(2, SceneDrawBuffers)
        ok = ok AndAlso GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer) = FramebufferErrorCode.FramebufferComplete
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0)

        If ok Then
            _w = w : _h = h
            _enCuadro = enCuadro
            If teniaImagen Then CarryShown(fboImagen, wAntes, hAntes, backColor)
        Else
            FreeFrame()
        End If
        If fboImagen <> 0 Then GL.DeleteFramebuffer(fboImagen)
        If rbImagen <> 0 Then GL.DeleteRenderbuffer(rbImagen)
        Return ok
    End Function

    Private Shared Function NewDisplayBuffer(w As Integer, h As Integer) As Integer
        Dim rb = GL.GenRenderbuffer()
        GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, rb)
        GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, RenderbufferStorage.Rgba8, w, h)
        Return rb
    End Function

    ''' <summary>A display target of <paramref name="colour"/> with the shared depth; <paramref name="ok"/> False when it is not complete.</summary>
    Private Function NewDisplayFramebuffer(colour As Integer, ByRef ok As Boolean) As Integer
        Dim fbo = GL.GenFramebuffer()
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, fbo)
        GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, colour)
        GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment, RenderbufferTarget.Renderbuffer, _depthRb)
        ok = ok AndAlso GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer) = FramebufferErrorCode.FramebufferComplete
        Return fbo
    End Function

    ''' <summary>The window's picture (<paramref name="fbo"/>, of the size before) into the new targets, as the same view draws it at the new size: the
    ''' preview's field of view is vertical (PreviewControl.PreviewFovYDegrees), so the picture scales with the height and stays centred across
    ''' the width; what it did not reach has the back colour.</summary>
    Private Sub CarryShown(fbo As Integer, wAntes As Integer, hAntes As Integer, backColor As Color)
        Dim destino = If(_enCuadro, _otherFbo, _displayFbo)
        GL.ColorMask(True, True, True, True)
        Gl43.ClearFramebuffer(destino, ClearBuffer.Color, 0, New Single() {backColor.R / 255.0F, backColor.G / 255.0F, backColor.B / 255.0F, backColor.A / 255.0F})
        Dim ancho = CInt(Math.Round(CDbl(wAntes) * _h / hAntes)), x = (_w - ancho) \ 2
        GL.BindFramebuffer(FramebufferTarget.ReadFramebuffer, fbo)
        GL.BindFramebuffer(FramebufferTarget.DrawFramebuffer, destino)
        GL.BlitFramebuffer(0, 0, wAntes, hAntes, x, 0, x + ancho, _h, ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Linear)
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0)
        _hasShown = True
        _shownResized = True
    End Sub

    ''' <summary>The picture of the last frame drawn, kept by <paramref name="reach"/> (PreviewControl.MeasureVisibleReach): the frame was let go, so it is in the display target the window's picture is not in.</summary>
    Friend Sub KeepFor(reach As VisibleReach, withThem As Boolean)
        reach.Keep(_otherRb, withThem)
    End Sub

    ''' <summary>A frame starts: it is drawn into the display target the window's picture is not in.</summary>
    Public Sub BeginFrame()
        SwapDisplays()
        _enCuadro = True
    End Sub

    ''' <summary>The frame ended: its picture is the display target's (<paramref name="drawn"/>), or it is let go and the display target is the window's
    ''' picture again.</summary>
    Public Sub EndFrame(drawn As Boolean)
        If Not _enCuadro Then Return
        _enCuadro = False
        If Not drawn Then SwapDisplays()
    End Sub

    Private Sub SwapDisplays()
        Dim f = _displayFbo, r = _displayRb
        _displayFbo = _otherFbo : _displayRb = _otherRb
        _otherFbo = f : _otherRb = r
    End Sub

    Private Shared ReadOnly SceneDrawBuffers As DrawBuffersEnum() =
        {DrawBuffersEnum.ColorAttachment0, DrawBuffersEnum.ColorAttachment1, DrawBuffersEnum.ColorAttachment2, DrawBuffersEnum.ColorAttachment3,
         DrawBuffersEnum.ColorAttachment4}
    ''' <summary>An SSE frame with the post, from BeginHdr to the SAO: radiance, coverage, the SAO normals (draw buffer 3) and
    ''' kSNOW_SPECALPHA (draw buffer 4).</summary>
    Private Shared ReadOnly SceneDrawBuffersAo As DrawBuffersEnum() =
        {DrawBuffersEnum.ColorAttachment0, DrawBuffersEnum.ColorAttachment1, DrawBuffersEnum.None, DrawBuffersEnum.ColorAttachment3,
         DrawBuffersEnum.ColorAttachment4}

    Private Shared Function NewTarget(fmt As SizedInternalFormat, w As Integer, h As Integer) As Integer
        Dim t As Integer
        t = Gl43.CreateTexture(TextureTarget.Texture2D)
        Gl43.TexStorage2D(t, TextureTarget2d.Texture2D, 1, fmt, w, h)
        Gl43.TexParameter(t, TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, CInt(TextureMinFilter.Nearest))
        Gl43.TexParameter(t, TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, CInt(TextureMagFilter.Nearest))
        Gl43.TexParameter(t, TextureTarget.Texture2D, TextureParameterName.TextureWrapS, CInt(TextureWrapMode.ClampToEdge))
        Gl43.TexParameter(t, TextureTarget.Texture2D, TextureParameterName.TextureWrapT, CInt(TextureWrapMode.ClampToEdge))
        Return t
    End Function

    ''' <summary>Binds the HDR target and clears it: radiance 0, coverage 0, background shadow 1, SAO normals (0.5, 0.5, 0, 0)
    ''' (the engine's clear of the normals RT, RE_SAO_BOTH 7.1), kSNOW_SPECALPHA 0 (0x1406575EA..678), depth 1. Leaves attachments 0
    ''' and 1 as the draw buffers (2: SetGroundCatcherOutputs; 2 and 6: SetCompositionOutputs), plus 3 and 4 when <paramref name="aoNormals"/> (an SSE
    ''' frame: until the SAO runs).</summary>
    Public Sub BeginHdr(aoNormals As Boolean)
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _hdrFbo)
        GL.Viewport(0, 0, _w, _h)
        GL.DrawBuffers(5, SceneDrawBuffers)
        GL.ColorMask(4, True, True, True, True)   ' ClearBuffer honours the mask: the last draw of the previous frame may have masked it
        Dim radianciaVacia = 0.0F
#If DEBUG Then
        If GateClearRadiance.HasValue Then radianciaVacia = GateClearRadiance.Value
#End If
        GL.ClearBuffer(ClearBuffer.Color, 0, New Single() {radianciaVacia, radianciaVacia, radianciaVacia, 0.0F})
        GL.ClearBuffer(ClearBuffer.Color, 1, New Single() {0.0F, 0.0F, 0.0F, 0.0F})
        GL.ClearBuffer(ClearBuffer.Color, 2, New Single() {1.0F, 1.0F, 1.0F, 1.0F})
        GL.ClearBuffer(ClearBuffer.Color, 3, New Single() {0.5F, 0.5F, 0.0F, 0.0F})
        GL.ClearBuffer(ClearBuffer.Color, 4, New Single() {0.0F, 0.0F, 0.0F, 0.0F})   ' RT 0x70 cleared 0 (0x1406575EA..678)
        GL.Clear(ClearBufferMask.DepthBufferBit Or ClearBufferMask.StencilBufferBit)
        _aoOutputs = aoNormals
        _addedLight = False : _compositionOutputs = False
        If aoNormals Then GL.DrawBuffers(5, SceneDrawBuffersAo) Else GL.DrawBuffers(2, SceneDrawBuffers)
    End Sub

    ''' <summary>The HDR target's draw buffers have 3 and 4 (BeginHdr with the SAO normals, until SetGroundCatcherOutputs leaves 0 and 1).</summary>
    Private _aoOutputs As Boolean

#If DEBUG Then
    ''' <summary>GATE ONLY (ShadowGate --sse-composite, mutant comp-coverage-ignored): the radiance attachment 0 is cleared to (Nothing =
    ''' 0, the app's), so the pixels no mesh draws carry one the composite's coverage test must leave untouched. The gate sets it and
    ''' restores it in a Finally; nothing in the app.</summary>
    Friend Shared GateClearRadiance As Single?
#End If

    ''' <summary>The ground catcher also writes its display-space factor on the background (attachment 2).</summary>
    Public Sub SetGroundCatcherOutputs(enabled As Boolean)
        _aoOutputs = False
        If enabled AndAlso _addedLight Then
            ' the shadow scales the scene, the added light in it too (SceneComposition's A)
            Gl43.DrawBuffers(_hdrFbo, 7, {DrawBuffersEnum.ColorAttachment0, DrawBuffersEnum.ColorAttachment1, DrawBuffersEnum.ColorAttachment2, DrawBuffersEnum.None, DrawBuffersEnum.None, DrawBuffersEnum.None,
                                          DrawBuffersEnum.ColorAttachment6})
            GL.ColorMask(SceneComposition.LightAttachment, True, True, True, True)
            Return
        End If
        GL.DrawBuffers(If(enabled, 3, 2), SceneDrawBuffers)
    End Sub

    Private _floorTex, _floorFbo As Integer

    ''' <summary>THE FLOOR'S LAYER OF THE BACKGROUND (after <see cref="BeginFloorLayer"/>; 0 before the first): its display colour premultiplied by its fade, and the
    ''' fade (RGBA16F, GL rows). The whole floor the camera sees, whatever the scene hides of it: what refracts reads beside its own pixel.</summary>
    Public ReadOnly Property FloorLayerTexture As Integer
        Get
            Return _floorTex
        End Get
    End Property

    ''' <summary>Binds the floor's layer and clears it: no floor (made by its first use).</summary>
    Public Sub BeginFloorLayer()
        If _floorTex = 0 Then
            _floorTex = NewTarget(SizedInternalFormat.Rgba16f, _w, _h)
            _floorFbo = Gl43.CreateFramebuffer()
            Gl43.FramebufferTexture(_floorFbo, FramebufferAttachment.ColorAttachment0, _floorTex, 0)
            Gl43.DrawBuffer(_floorFbo, DrawBufferMode.ColorAttachment0)
        End If
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _floorFbo)
        GL.Viewport(0, 0, _w, _h)
        GL.ColorMask(True, True, True, True)
        GL.ClearBuffer(ClearBuffer.Color, 0, New Single() {0.0F, 0.0F, 0.0F, 0.0F})
    End Sub

    Private _addedLightTex, _weightsFbo As Integer
    ''' <summary>This frame has light added without hiding (attachment 6 cleared and written): every later draw scales or resets it.</summary>
    Private _addedLight As Boolean
    Private _compositionOutputs As Boolean

    ''' <summary>SceneComposition's A of this frame, 0 before its first additive draw.</summary>
    Public ReadOnly Property AddedLightTexture As Integer
        Get
            Return If(_addedLight, _addedLightTex, 0)
        End Get
    End Property
#If DEBUG Then
    ''' <summary>GATE ONLY (ShadowGate --sse-coplanar): the samples of this frame's weights pass (ResolveWeights, one full-screen draw), 0 in a frame
    ''' without added light. A count of the whole frame's samples has it in the frames with an additive draw only.</summary>
    Friend ReadOnly Property GateWeightsPassSamples As Long
        Get
            Return If(_addedLight, CLng(_w) * _h, 0L)
        End Get
    End Property
#End If

    ''' <summary>The composition outputs of the next draw (SceneComposition): <paramref name="factor"/> = it multiplies the factor on the background
    ''' (attachment 2); <paramref name="addsLight"/> = it adds light without hiding (attachment 6, allocated and cleared by the frame's first such
    ''' draw; from it on every draw has it). Nothing to write: the frame's draw buffers stay as they were. The HDR framebuffer by name: whatever
    ''' is bound. <see cref="EndCompositionOutputs"/> after the draw.</summary>
    Public Sub SetCompositionOutputs(factor As Boolean, addsLight As Boolean)
        If addsLight AndAlso Not _addedLight Then BeginAddedLight()
        If Not factor AndAlso Not _addedLight Then EndCompositionOutputs() : Return
        Dim b = {DrawBuffersEnum.ColorAttachment0, DrawBuffersEnum.ColorAttachment1, If(factor, DrawBuffersEnum.ColorAttachment2, DrawBuffersEnum.None),
                 If(_aoOutputs, DrawBuffersEnum.ColorAttachment3, DrawBuffersEnum.None), If(_aoOutputs, DrawBuffersEnum.ColorAttachment4, DrawBuffersEnum.None),
                 DrawBuffersEnum.None, If(_addedLight, DrawBuffersEnum.ColorAttachment6, DrawBuffersEnum.None)}
        Gl43.DrawBuffers(_hdrFbo, b.Length, b)
        GL.ColorMask(2, True, True, True, True)
        GL.ColorMask(SceneComposition.LightAttachment, True, True, True, True)
        _compositionOutputs = True
    End Sub

    Public Sub EndCompositionOutputs()
        If Not _compositionOutputs Then Return
        Gl43.DrawBuffers(_hdrFbo, If(_aoOutputs, 5, 2), If(_aoOutputs, SceneDrawBuffersAo, SceneDrawBuffers))
        _compositionOutputs = False
    End Sub

    Private Sub BeginAddedLight()
        If _addedLightTex = 0 Then
            _addedLightTex = NewTarget(SizedInternalFormat.R11fG11fB10f, _w, _h)
            Gl43.FramebufferTexture(_hdrFbo, FramebufferAttachment.ColorAttachment0 + SceneComposition.LightAttachment, _addedLightTex, 0)
        End If
        If _weightsFbo = 0 Then _weightsFbo = Gl43.CreateFramebuffer()
        Gl43.FramebufferTexture(_weightsFbo, FramebufferAttachment.ColorAttachment0, _addedLightTex, 0)
        Gl43.DrawBuffer(_weightsFbo, DrawBufferMode.ColorAttachment0)
        GL.ColorMask(0, True, True, True, True)
        Gl43.ClearFramebuffer(_weightsFbo, ClearBuffer.Color, 0, New Single() {0.0F, 0.0F, 0.0F, 0.0F})
        _addedLight = True
    End Sub

    ''' <summary>The weights of the frame's composition, after its last draw (SceneComposition.Weights_Glsl): the coverage rewritten through
    ''' <paramref name="scratch"/> (RGBA8, the frame's size). Nothing in a frame without added light. Leaves the HDR target bound.</summary>
    Public Sub ResolveWeights(program As Func(Of Shader_Base_Class), emptyVao As Integer, scratch As Integer)
        If Not _addedLight Then Return
        Dim p = program()
        Gl43.FramebufferTexture(_weightsFbo, FramebufferAttachment.ColorAttachment0, scratch, 0)
        Gl43.DrawBuffer(_weightsFbo, DrawBufferMode.ColorAttachment0)
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _weightsFbo)
        GL.Viewport(0, 0, _w, _h)
        GL.ColorMask(True, True, True, True)
        p.Use()
        Gl43.BindTextureUnit(0, TextureTarget.Texture2D, _sceneTex) : Gl43.BindTextureUnit(1, TextureTarget.Texture2D, _coverageTex)
        Gl43.BindTextureUnit(2, TextureTarget.Texture2D, _addedLightTex)
        FullscreenPass.Draw(p, emptyVao, 3)
        Gl43.FramebufferTexture(_weightsFbo, FramebufferAttachment.ColorAttachment0, 0, 0)
        GL.CopyImageSubData(scratch, ImageTarget.Texture2D, 0, 0, 0, 0, _coverageTex, ImageTarget.Texture2D, 0, 0, 0, 0, _w, _h, 1)
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _hdrFbo)
        GL.DepthMask(True)
        GL.Enable(EnableCap.DepthTest)
    End Sub

    ''' <summary>Binds the display target (viewport set, nothing cleared).</summary>
    Public Sub BindDisplay()
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _displayFbo)
        GL.Viewport(0, 0, _w, _h)
    End Sub

    ''' <summary>Copies the display target to the window's framebuffer (same size: 1:1, Nearest).</summary>
    Public Sub Present()
        GL.BindFramebuffer(FramebufferTarget.ReadFramebuffer, _displayFbo)
        GL.BindFramebuffer(FramebufferTarget.DrawFramebuffer, 0)
        GL.BlitFramebuffer(0, 0, _w, _h, 0, 0, _w, _h, ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Nearest)
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0)
        _hasShown = True
        _shownResized = False
    End Sub

    ''' <summary>What the FO4 LUT loader 0x14183D0F0 (called from 0x14218DCDE) makes of an image space's LUT file.</summary>
    Friend Enum LutLoad
        ''' <summary>The loader builds the 16^3 volume.</summary>
        Loaded
        ''' <summary>The data dictionary cannot give the file, or it is empty (stream size 0: 0x14183D14A -&gt; 0x14183D50A, no texture):
        ''' the engine binds its identity LUT [0x143D872C8] (0x14218DCF1..D12).</summary>
        NoFile
        ''' <summary>The header fails one of the loader's four tests (0x14183D1C4..1EB -&gt; 0x14183D4DB, no texture): the identity LUT.</summary>
        Rejected
        ''' <summary>Hole, declared: the file is shorter than the bytes the loader reads (its header fields or its 0x3000 texel bytes).
        ''' After the size-0 test the loader reads the buffer blindly (0x14183D199..1EB, 0x14183D260..3F9), so what the game samples is
        ''' not defined; the preview draws the identity LUT.</summary>
        Truncated
    End Enum

    ''' <summary>The image space's LUT as the FO4 loader 0x14183D0F0 builds it (<see cref="LutFromBytes"/>) from the file the data
    ''' dictionary gives for <paramref name="path"/>: THE one answer to "which LUT does the post sample", shared by
    ''' Fo4ImageSpaceChain (its LUT texture) and the Rendering tab.</summary>
    Friend Shared Function LutVolume(path As String) As (State As LutLoad, Volume As Byte())
        If String.IsNullOrEmpty(path) Then Return (LutLoad.NoFile, Nothing)
        Dim bytes As Byte() = Nothing
        Try : bytes = FilesDictionary_class.GetBytes(path) : Catch : Return (LutLoad.NoFile, Nothing) : End Try
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("lut-volume-nofile") Then Return (LutLoad.NoFile, Nothing)   ' ParityGate fo4-lut-loader
#End If
        Return LutFromBytes(bytes)
    End Function

    ''' <summary>The loader 0x14183D0F0 over the file's bytes. It checks no 'DDS ' signature and reads no colour mask: it rejects the
    ''' file unless the pixel-format flags (+0x50) carry DDPF_RGB 0x40 (0x14183D1C4), RGBBitCount (+0x58) is 24 (0x14183D1CD), the
    ''' width (+0x10) is 256 (0x14183D1D8) and the height (+0xC) is 16 (0x14183D1E6). The texels start at +0x94 when the flags carry
    ''' DDPF_FOURCC 4 and the FourCC (+0x54) is 'DX10' (0x30315844), else at +0x80 (0x14183D199..1C1); only the top level is read,
    ''' 0x3000 bytes. Row y (outer loop, dest + y * 0x40, 0x14183D250..255) is read as 16 steps of 16 pixels (0x30 bytes each, the
    ''' source continuous; dest + 0x400 per step, 0x14183D3EE..3F9), so pixel (X, y) of the 256 x 16 file is texel
    ''' (X mod 16, y, X div 16) of the volume, and each 3-byte pixel gives R = byte 2, G = byte 1, B = byte 0 (0x14183D260..271; the
    ''' fourth byte, alpha, is 0 and i3648 does not sample it). The volume is 16^3 R8G8B8A8_UNORM, one level (0x14183D1F1..21D); here
    ''' RGB8, x fastest. Corpus: the 51 LUTs of the vanilla BA2 all pass, and ColorLUT.dds is the identity (17 k per channel) byte for
    ''' byte (Tools/re-docs/RE_FO4_LUT_LOADER_2026-10-19).</summary>
    Friend Shared Function LutFromBytes(bytes As Byte()) As (State As LutLoad, Volume As Byte())
        If bytes Is Nothing OrElse bytes.Length = 0 Then Return (LutLoad.NoFile, Nothing)
        ' The header fields the loader reads: height +0xC .. bit count +0x58 (4 bytes).
        If bytes.Length < &H5C Then Return (LutLoad.Truncated, Nothing)
        Dim flags = BitConverter.ToUInt32(bytes, &H50)
        Dim dx10 = (flags And 4UI) <> 0 AndAlso BitConverter.ToUInt32(bytes, &H54) = &H30315844UI
        Dim texels = If(dx10, &H94, &H80)
        ' The four tests; each can be lifted only by its ParityGate mutant (Debug).
        Dim testFlags = True, testBits = True, testW = True, testH = True
#If DEBUG Then
        ' ParityGate fo4-lut-loader's directed mutants (Fo4GBufferConstants.GateMutantOn, the one switch).
        If Fo4GBufferConstants.GateMutantOn("lut-dx10-ignored") Then texels = &H80
        If Fo4GBufferConstants.GateMutantOn("lut-sig-check") AndAlso BitConverter.ToUInt32(bytes, 0) <> &H20534444UI Then Return (LutLoad.Rejected, Nothing)
        testFlags = Not Fo4GBufferConstants.GateMutantOn("lut-skip-flags") : testBits = Not Fo4GBufferConstants.GateMutantOn("lut-skip-bitcount")
        testW = Not Fo4GBufferConstants.GateMutantOn("lut-skip-width") : testH = Not Fo4GBufferConstants.GateMutantOn("lut-skip-height")
#End If
        If (testFlags AndAlso (flags And &H40UI) = 0) OrElse (testBits AndAlso BitConverter.ToUInt32(bytes, &H58) <> 24UI) OrElse
           (testW AndAlso BitConverter.ToUInt32(bytes, &H10) <> 256UI) OrElse (testH AndAlso BitConverter.ToUInt32(bytes, &HC) <> 16UI) Then Return (LutLoad.Rejected, Nothing)
#If DEBUG Then
        If bytes.Length < texels + &H3000 AndAlso Fo4GBufferConstants.GateMutantOn("lut-truncated-loaded") Then
            Dim padded(texels + &H3000 - 1) As Byte
            Array.Copy(bytes, padded, bytes.Length)
            bytes = padded
        End If
#End If
        If bytes.Length < texels + &H3000 Then Return (LutLoad.Truncated, Nothing)
        Dim vol(16 * 16 * 16 * 3 - 1) As Byte
        Dim src = texels
        For y = 0 To 15
            For z = 0 To 15
                For x = 0 To 15
                    Dim dst = ((z * 16 + y) * 16 + x) * 3
#If DEBUG Then
                    If Fo4GBufferConstants.GateMutantOn("lut-xz-transposed") Then dst = ((x * 16 + y) * 16 + z) * 3
#End If
                    vol(dst) = bytes(src + 2) : vol(dst + 1) = bytes(src + 1) : vol(dst + 2) = bytes(src)
#If DEBUG Then
                    If Fo4GBufferConstants.GateMutantOn("lut-no-swap") Then vol(dst) = bytes(src) : vol(dst + 2) = bytes(src + 2)
#End If
                    src += 3
                Next
            Next
        Next
        Return (LutLoad.Loaded, vol)
    End Function

    Private Sub FreeFrame()
        If _hdrFbo <> 0 Then GL.DeleteFramebuffer(_hdrFbo) : _hdrFbo = 0
        If _displayFbo <> 0 Then GL.DeleteFramebuffer(_displayFbo) : _displayFbo = 0
        If _sceneTex <> 0 Then GL.DeleteTexture(_sceneTex) : _sceneTex = 0
        If _coverageTex <> 0 Then GL.DeleteTexture(_coverageTex) : _coverageTex = 0
        If _bgShadowTex <> 0 Then GL.DeleteTexture(_bgShadowTex) : _bgShadowTex = 0
        If _aoNormalTex <> 0 Then GL.DeleteTexture(_aoNormalTex) : _aoNormalTex = 0
        If _weightsFbo <> 0 Then GL.DeleteFramebuffer(_weightsFbo) : _weightsFbo = 0
        If _floorFbo <> 0 Then GL.DeleteFramebuffer(_floorFbo) : _floorFbo = 0
        If _floorTex <> 0 Then GL.DeleteTexture(_floorTex) : _floorTex = 0
        If _addedLightTex <> 0 Then GL.DeleteTexture(_addedLightTex) : _addedLightTex = 0
        If _snowSpecAlphaTex <> 0 Then GL.DeleteTexture(_snowSpecAlphaTex) : _snowSpecAlphaTex = 0
        If _displayRb <> 0 Then GL.DeleteRenderbuffer(_displayRb) : _displayRb = 0
        If _otherFbo <> 0 Then GL.DeleteFramebuffer(_otherFbo) : _otherFbo = 0
        If _otherRb <> 0 Then GL.DeleteRenderbuffer(_otherRb) : _otherRb = 0
        _enCuadro = False : _hasShown = False : _shownResized = False
        If _depthRb <> 0 Then GL.DeleteRenderbuffer(_depthRb) : _depthRb = 0
        _w = 0 : _h = 0
    End Sub

    ''' <summary>Frees every GL object (the context must be current).</summary>
    Public Sub Free()
        FreeFrame()
    End Sub
End Class

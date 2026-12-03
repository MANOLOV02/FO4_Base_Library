Option Strict On
Option Explicit On

''' <summary>THE AO BLUR OF SKYRIM SE (shadows v3 §7, D:\WinTmp\rc\olasse\sombras\sombras_propuesta_v3.md, with the law of adenda 14 of the F0 r2 verdict,
''' revisor\veredicto_sombras_f0_r2.md, which replaces §7.3's per-level cubic model and §7.4's rule): the app's blur of RawAO 16012 in place of the engine's
''' BlurH 15991 / BlurV 15993 (§7.1: CameraZ, Minify / MinifyContrast, RawAO and the composite 16004 stay; the two blur records stay transcribed and leave what
''' the frame draws, SseSaoPrograms.Records).
''' <list type="bullet">
''' <item>The noise it removes (adenda 14, read from is108_ISSAORawAONoTemporal_PS_rec16012.asm): the spiral's rotation is an integer hash of the pixel,
''' phi = 10 ((3 x) XOR (y (x + 1))) - no noise texture, no tile -, and the 2 x 2 quad pair at the end ((x &amp; 1) - 1/2, (y &amp; 1) - 1/2 by deriv_rtx / rty)
''' is a pattern of period 2 on each axis.</item>
''' <item>A-trous 2D (Dammertz, Sewtz, Hanika, Lensch, HPG 2010) of TWO levels, <see cref="Levels"/>: level l takes the taps (i, j) 2^l px, i, j in -2 .. 2,
''' with the B3-spline weights [1, 4, 6, 4, 1] / 16 per axis (<see cref="B3"/>). The B3 of step 1 has an exact zero at period 2 (1 - 4 + 6 - 4 + 1 = 0): it
''' cancels 16012's 2 x 2 pattern by construction; the step 2 does the same with period 4 and averages the hash's noise. No more levels: past them the test
''' below rejects the side taps on a curved flank and the filter turns 1-D (the vertical streaks F3 measured, adenda 14 (2)).</item>
''' <item>The test of the same surface, BINARY and without sigma: the continuity of planes of a5-1 (the verdict's adenda 5) between the centre u and the tap
''' v, each with the EXACT plane of its own facet in the window depth, Pi_q(s) = w_q + g_q . (s - c_q) (w = the depth of the SAO's own copy, g = the facet
''' gradient E-F0-6 of the z-prepass, ShadowVisibilityTarget's RGBA32F target: the window depth is affine on the screen over a plane, so Pi_q is exact on its
''' triangle): C(u, v) &lt;=&gt; both have a plane and NOT [(D(c_u) &gt; eps and D(c_v) &gt; eps) or (D(c_u) &lt; -eps and D(c_v) &lt; -eps)], D = Pi_u - Pi_v. The two
''' planes cross (or touch within the readings' errors) between the two centres: one continuous surface with at most a fold between them, concave or convex;
''' a plane in front of the other along the whole span is a silhouette or a contact. A tap that is not continuous weighs 0; the centre always is (D = 0).</item>
''' <item>eps, the bound of each computed D (a5-6: "todo en profundidad de ventana", its eps = delta_u + delta_v of the two readings): one code of the D24
''' depth per reading (E-F0-4's Delta d, <see cref="AppShadowLaw.FrameDepthCode"/>), plus the rounding of D's evaluation in binary32 (Higham 2002 3.1 / 4.2:
''' the sum of the four terms w_u, w_v and the two products g . o with their rounding, gamma_4 of the sum of their magnitudes) and of each depth's conversion
''' from its code (gamma_1 each): gamma_5 (|w_u| + |w_v| + |g_x o_x| + |g_y o_y|); the bound raised by its own evaluation (1 + gamma_5). g is taken as the
''' plane's gradient, as the visibility pass takes it (E-F0-6; the margin of AppShadowGlsl counts no error of g); the offset o is an integer of pixels
''' (exact).</item>
''' <item>A reading has a plane when it is inside the image, not empty by BlurV 15993's rule (the depth key of RawAO's .yz equal to 1, L34-35), not the
''' background (w = 1, the clear) and its depth is the z-prepass's (the gradient is written by the prepass only, with its depth: where an opaque draw outside
''' the prepass left another depth, the gradient there is another surface's, so the pixel has no known plane). Without a plane the centre keeps its value.</item>
''' <item>The cap (§7.5): level l applies where its support 2 (2^(l + 1) - 1) px does not pass 16012's own radius rD = g_SSAOInfos.y / z (L58), z = CameraZ's
''' level 0, the z 16012 reads.</item>
''' <item>The last level writes kSAO with BlurV 15993's law in the other components (an empty centre (0, key.y, key.z, 0), else (ao, ao, ao, ao): 15993 L54-57
''' / L103); the composite 16004 reads .x (t1, L44). The first of the two levels goes through one R16_UNORM intermediate.</item>
''' </list></summary>
Friend NotInheritable Class AppAoBlurLaw
    Private Sub New()
    End Sub

    ''' <summary>The B3-spline per axis (Dammertz et al. 2010): [1, 4, 6, 4, 1] / 16.</summary>
    Friend Shared ReadOnly B3 As Double() = {1.0 / 16.0, 4.0 / 16.0, 6.0 / 16.0, 4.0 / 16.0, 1.0 / 16.0}

    ''' <summary>The bytes of one pixel of the blur's intermediate: R16_UNORM, 2 (GL 4.6 Table 8.12; SseSaoTargets._aoTmp). The rig dialog's memory notice reads it
    ''' (v3 §10.5 #8).</summary>
    Friend Const IntermediateBytesPerPixel As Integer = 2

    ''' <summary>The levels of the blur (adenda 14 (2): steps 1 and 2, support 13 x 13).</summary>
    Friend Const Levels As Integer = 2

    ''' <summary>The bits of BlurV 15993's key constants (FO4_L_0_996109_3F7F00FF, FO4_L_0_003891_3B7F00FF: dot(yz, .) of RawAO's depth key, L34).</summary>
    Friend Const KeyX As UInteger = &H3F7F00FFUI
    Friend Const KeyY As UInteger = &H3B7F00FFUI

    ''' <summary>The terms of eps's rounding (the type's summary): the four-term sum of D with its two products (gamma_4) and the two conversions (gamma_1).</summary>
    Friend Const EpsOps As Integer = 5

    ''' <summary>The levels run over a w x h frame: <see cref="Levels"/>, never past the levels whose support fits the frame.</summary>
    Friend Shared Function LevelsOf(w As Integer, h As Integer) As Integer
        Return Math.Min(Levels, LevelsInFrame(w, h))
    End Function

    ''' <summary>The support of level l in pixels (the chain up to it: 2 (2^(l + 1) - 1), §7.5).</summary>
    Friend Shared Function Support(l As Integer) As Integer
        Return 2 * ((2 << l) - 1)
    End Function

    ''' <summary>The levels whose support fits in a w x h frame.</summary>
    Friend Shared Function LevelsInFrame(w As Integer, h As Integer) As Integer
        Dim n = 0
        While Support(n) < Math.Max(w, h)
            n += 1
        End While
        Return n + 1
    End Function

    Private Shared Function GlslFloats(nombre As String, v As Double()) As String
        Dim inv = Globalization.CultureInfo.InvariantCulture
        Dim lit = Function(x As Double)
                      Dim s = CSng(x).ToString("R", inv)
                      Return If(s.Contains("."c) OrElse s.Contains("E"c), s, s & ".0")
                  End Function
        Return $"const float {nombre}[{v.Length}] = float[{v.Length}](" & String.Join(", ", v.Select(lit)) & ");" & vbLf
    End Function

    ''' <summary>THE FRAGMENT OF ONE LEVEL (ASCII; the app's full-screen triangle, Fo4DeferredAppSource.Vertex_Fullscreen, inside the SAO's D3D-row stage:
    ''' gl_FragCoord is the pixel of the D3D rows the SAO's targets, the depth copies and the facet gradient hold).</summary>
    Friend Shared ReadOnly Fragment As String = "#version 430
// APP (shadows v3 section 7, adenda 14 of the F0 r2 verdict): one level of the AO blur of Skyrim SE (AppAoBlurLaw). A-trous 2D with the B3 spline, two
// levels (steps 1 and 2); each tap weighed by the binary test of the same surface, the continuity of planes of a5-1 between the centre and the tap, with
// the exact plane of each facet in the window depth (the facet gradient of the z-prepass).
layout(binding = 0) uniform sampler2D uAo;            // the previous level's AO in .r (level 0: RawAO 16012's target)
layout(binding = 1) uniform sampler2D uRaw;           // RawAO 16012's target: .yz = the depth key (L41-45)
layout(binding = 2) uniform sampler2D uZ;             // CameraZ 15997's level 0: the view depth z 16012 reads (the cap)
layout(binding = 3) uniform sampler2D uDepth;         // the SAO's depth copy: the window depth (D24)
layout(binding = 4) uniform sampler2D uPrepassDepth;  // the z-prepass's depth copy: the depth the facet gradient goes with
layout(binding = 5) uniform sampler2D uFacetGradient; // the z-prepass's facet gradient: .xy = (dFdx, dFdy) of the window depth (E-F0-6), D3D rows
uniform float uRadiusNum;     // 16012's g_SSAOInfos.y: rD = uRadiusNum / z, its radius in pixels (L58)
uniform float uFrameDepthCode;// one code of the D24 depth, 1 / (2^24 - 1) (AppShadowLaw.FrameDepthCode)
uniform float uGammaEps;      // gamma_5 = 5 u / (1 - 5 u), u = 2^-24 (AppShadowLaw.Gamma): the rounding of D and of the two conversions
uniform int uLevel;           // l (taps 2^l px apart); -1: no level (the copy)
uniform bool uFinal;          // the last pass: kSAO with BlurV 15993's law in the other components
layout(location = 0) out vec4 oAo;
" & GlslFloats("appAoB3", B3) & "ivec2 gAoSize;

// BlurV 15993's empty pixel: the depth key of RawAO's .yz (dot with its two constants, L34) equal to 1 (L35)
bool appAoEmpty(ivec2 q)
{
    vec2 k = texelFetch(uRaw, q, 0).yz;
    return dot(k, vec2(uintBitsToFloat(" & KeyX.ToString(Globalization.CultureInfo.InvariantCulture) & "u), uintBitsToFloat(" & KeyY.ToString(Globalization.CultureInfo.InvariantCulture) & "u))) == 1.0;
}

// The reading of pixel q: its window depth w and its facet's gradient g. False = no plane: outside the image, empty by 15993's key, the background (the
// clear 1.0), or a depth the z-prepass did not leave (the gradient there is another surface's).
bool appAoPlane(ivec2 q, out float w, out vec2 g)
{
    w = 1.0;
    g = vec2(0.0);
    if (q.x < 0 || q.y < 0 || q.x >= gAoSize.x || q.y >= gAoSize.y) return false;
    if (appAoEmpty(q)) return false;
    w = texelFetch(uDepth, q, 0).r;
    if (w == 1.0 || texelFetch(uPrepassDepth, q, 0).r != w) return false;
    g = texelFetch(uFacetGradient, q, 0).xy;
    return true;
}

// a5-1 between the centre u and the tap v, o = c_v - c_u in pixels: D(s) = Pi_u(s) - Pi_v(s) at the two centres, each against the bound of its own
// evaluation (one code per reading and gamma_5 of the magnitudes, raised by the bound's own rounding). Continuous unless both lie beyond it on one side.
bool appAoContinuous(float wu, vec2 gu, float wv, vec2 gv, vec2 o)
{
    precise float tv = gv.x * o.x + gv.y * o.y;
    precise float tu = gu.x * o.x + gu.y * o.y;
    precise float du = wu - (wv - tv);
    precise float dv = (wu + tu) - wv;
    float eu = (2.0 * uFrameDepthCode + uGammaEps * (wu + wv + abs(gv.x * o.x) + abs(gv.y * o.y))) * (1.0 + uGammaEps);
    float ev = (2.0 * uFrameDepthCode + uGammaEps * (wu + wv + abs(gu.x * o.x) + abs(gu.y * o.y))) * (1.0 + uGammaEps);
    return !((du > eu && dv > ev) || (du < -eu && dv < -ev));
}

void main()
{
    gAoSize = textureSize(uRaw, 0);
    ivec2 c = ivec2(gl_FragCoord.xy);
    vec4 raw = texelFetch(uRaw, c, 0);
    float ao = texelFetch(uAo, c, 0).r;
    bool empty = appAoEmpty(c);
    float wc;
    vec2 gc;
    if (uLevel >= 0 && appAoPlane(c, wc, gc))
    {
        // the cap of section 7.5: the level applies where its support does not pass 16012's radius
        float z = texelFetch(uZ, c, 0).x;
        if (float(2 * ((2 << uLevel) - 1)) <= uRadiusNum / z)
        {
            int st = 1 << uLevel;
            float sw = 0.0;
            float sa = 0.0;
            for (int j = -2; j <= 2; ++j)
            {
                for (int i = -2; i <= 2; ++i)
                {
                    ivec2 d = ivec2(i, j) * st;
                    float wq;
                    vec2 gq;
                    if (!appAoPlane(c + d, wq, gq)) continue;
                    if (!appAoContinuous(wc, gc, wq, gq, vec2(d))) continue;
                    float w = appAoB3[i + 2] * appAoB3[j + 2];
                    sw += w;
                    sa += w * texelFetch(uAo, c + d, 0).r;
                }
            }
            ao = sa / sw;
        }
    }
    if (uFinal) oAo = empty ? vec4(0.0, raw.y, raw.z, 0.0) : vec4(ao);
    else oAo = vec4(ao, 0.0, 0.0, 0.0);
}
"
End Class

''' <summary>The AO blur's program (AppAoBlurLaw.Fragment on the app's full-screen triangle); a slot of the control (PreviewControl.SharedAppAoBlurShader), drawn by
''' SseSaoTargets.Run.</summary>
Public Class AppAoBlur_Shader_Class
    Inherits Shader_Base_Class
    ''' <summary>F9: the program's spec (ProgramCatalog and the slot read it).</summary>
    Friend Shared ReadOnly Spec As ProgramSpec = SpecOf(Fo4DeferredAppSource.Vertex_Fullscreen, AppAoBlurLaw.Fragment)
    ''' <summary>F9: the program already built from Spec.</summary>
    Friend Sub New(programId As Integer)
        MyBase.New(programId, Spec)
    End Sub
End Class

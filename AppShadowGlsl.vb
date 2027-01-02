Option Strict On
Option Explicit On

''' <summary>THE APP'S SHADOW GLSL (shadows v3 §3.3, D:\WinTmp\rc\olasse\sombras\sombras_propuesta_v3.md; F1 step D1b): the texts of the app's shadow path that
''' run on the GPU, ASCII only.
''' <list type="bullet">
''' <item><see cref="FacetGradientGlsl"/>: the output of the facet gradient (E-F0-6 "La salida del gradiente") and of the smooth normal n_s (adenda 11 rev-f37),
''' one text for every program that writes the depth the visibility pass reads (Fallout 4: the G-buffer records' AppMain, the effects' AppMain, the translucent
''' decals' base surface; Skyrim SE: the z-prepass's g7 programs, SseEnginePrograms.PrepassProgram); n_s comes from their vertex stages' feet
''' (<see cref="Fo4ShadowNormalFootGlsl"/>, <see cref="SseShadowNormalFootGlsl"/>).</item>
''' <item><see cref="Fragment_ShadowVisibility"/>: the visibility pass (§3.1 (3), §5.2, §6), one draw for the four rig lights into ShadowVisibilityTarget.</item>
''' </list></summary>
Friend Module AppShadowGlsl

    ''' <summary>The fragment output location (and the draw buffer) of the facet gradient: a location no program of the frame writes (the G-buffer records write
    ''' 0..4, the decals' base its coverage at 5 - Fo4DeferredAppSource.SurfaceCoverageLocationGlsl -, the records' motion vectors would take 6 and are never
    ''' compiled, Fo4GBufferSource.AppMain; GL_MAX_DRAW_BUFFERS is at least 8, GL 4.6 Table 23.53). Written once as text (a VB Const String cannot concatenate an
    ''' Integer constant; the pattern of Fo4DeferredAppSource.SurfaceCoverageLocationGlsl).</summary>
    Friend Const FacetGradientLocationGlsl As String = "7"

    ''' <summary>The draw buffer of the facet gradient (<see cref="FacetGradientLocationGlsl"/>): the framebuffers that hold the gradient attach it at this colour
    ''' attachment and map this location to it (Fo4DeferredTargets, DecalBaseTarget, ShadowVisibilityTarget's z-prepass framebuffer).</summary>
    Friend ReadOnly FacetGradientBuffer As Integer = Integer.Parse(FacetGradientLocationGlsl, Globalization.CultureInfo.InvariantCulture)

    ''' <summary>THE FACET GRADIENT AND THE SMOOTH NORMAL (E-F0-6, rev-f02: the plane of the receiver's own facet comes from the depth gradient of its triangle,
    ''' not from the neighbours' depths, which on an edge or a silhouette are another triangle's; adenda 11 rev-f37 / adenda 12, law E2rwS: the attached shadow,
    ''' the tent's centre and the smooth plane come from n_s): .xy = g = (dFdx, dFdy) of the window depth gl_FragCoord.z (Gl43.ClipGlsl makes it the D3D z / w),
    ''' unchanged; .zw = n_s in the octahedral encoding (Cigolle, Donow, Evangelakos, Mara, McGuire, Meyer 2014, "A Survey of Efficient Representations for
    ''' Independent Unit Vectors", JCGT 3(2), the oct mapping: <see cref="OctahedralEncodeGlsl"/>; the pass decodes it, <see cref="OctahedralDecodeGlsl"/>).
    ''' n_s = the interpolated normal of the drawn vertices (appShadowNormal, the vertex stage's foot: <see cref="ShadowNormalVertexGlsl"/>), in the rig's world
    ''' axes, turned to the side the camera sees as gl_FrontFacing says (a back face shows its back: -n_s). Written into the RGBA32F target of the screen
    ''' (<see cref="FacetGradientFormat"/>) by the pass that writes the depth, with the same depth test. The entry calls appWriteFacetGradient() first: in
    ''' uniform control flow and before any discard (GLSL 4.60 8.14.1: derivatives are undefined in non-uniform control flow). The rows are the frame's D3D
    ''' rows (every writer draws inside PreviewControl.BeginD3dRowsStage: dFdy grows downward, rev-f16) and so are the reader's. A pass whose depth does not
    ''' stay (a decal that tests without writing) has this buffer masked (glColorMaski, its four channels): the gradient and the normal left are the ones of
    ''' the triangle whose depth is left.</summary>
    Friend Const FacetGradientGlsl As String = "// APP (shadows v3 E-F0-6, adenda 11 rev-f37): the depth gradient of this fragment's triangle in the frame's D3D rows and its smooth normal
// n_s (octahedral, the side the camera sees), for the visibility pass.
layout(location = " & FacetGradientLocationGlsl & ") out vec4 appFacetGradient;
in vec3 appShadowNormal;
" & OctahedralEncodeGlsl & "void appWriteFacetGradient()
{
    vec3 ns = gl_FrontFacing ? appShadowNormal : -appShadowNormal;
    appFacetGradient = vec4(dFdx(gl_FragCoord.z), dFdy(gl_FragCoord.z), appOctEncode(ns));
}
"

    ''' <summary>The internal format of the facet gradient's target (its two owners: Fo4DeferredTargets, ShadowVisibilityTarget; DecalBaseTarget attaches
    ''' Fallout 4's): RGBA32F, .xy the gradient, .zw n_s (<see cref="FacetGradientGlsl"/>; adenda 11 rev-f37: "pasa de RG32F a RGBA32F, una sede").</summary>
    Friend Const FacetGradientFormat As OpenTK.Graphics.OpenGL4.SizedInternalFormat = OpenTK.Graphics.OpenGL4.SizedInternalFormat.Rgba32f

    ''' <summary>THE OCTAHEDRAL ENCODING of a unit vector (Cigolle et al. 2014, JCGT 3(2), listing 1: float32x3_to_oct with signNotZero): the vector
    ''' projected onto the octahedron |x| + |y| + |z| = 1, the lower half folded over the diagonals. The one encoder (<see cref="FacetGradientGlsl"/>).</summary>
    Friend Const OctahedralEncodeGlsl As String = "// The octahedral encoding (Cigolle et al. 2014, JCGT 3(2), listing 1: float32x3_to_oct).
" & OctahedralSignGlsl & "vec2 appOctEncode(vec3 v)
{
    vec2 p = v.xy * (1.0 / (abs(v.x) + abs(v.y) + abs(v.z)));
    return (v.z <= 0.0) ? ((1.0 - abs(p.yx)) * appOctSignNotZero(p)) : p;
}
"

    ''' <summary>signNotZero of the octahedral mapping (Cigolle et al. 2014, listing 1), one text of its encoder and its decoder.</summary>
    Friend Const OctahedralSignGlsl As String = "vec2 appOctSignNotZero(vec2 v)
{
    return vec2((v.x >= 0.0) ? 1.0 : -1.0, (v.y >= 0.0) ? 1.0 : -1.0);
}
"

    ''' <summary>THE OCTAHEDRAL DECODING (Cigolle et al. 2014, JCGT 3(2), listing 1: oct_to_float32x3): the fold undone and the vector normalized. The one
    ''' decoder (the visibility pass, <see cref="Fragment_ShadowVisibility"/>).</summary>
    Friend Const OctahedralDecodeGlsl As String = "// The octahedral decoding (Cigolle et al. 2014, JCGT 3(2), listing 1: oct_to_float32x3).
" & OctahedralSignGlsl & "vec3 appOctDecode(vec2 e)
{
    vec3 v = vec3(e.xy, 1.0 - abs(e.x) - abs(e.y));
    if (v.z < 0.0) v.xy = (1.0 - abs(v.yx)) * appOctSignNotZero(v.xy);
    return normalize(v);
}
"

    ''' <summary>THE SMOOTH NORMAL n_s OF THE DRAWN VERTEX for the facet gradient's target (adenda 11 rev-f37: "la normal interpolada de los VERTICES dibujados,
    ''' la que el material recibe ANTES de su mapa de normales"): the foot of every vertex stage whose fragment writes the gradient calls appWriteShadowNormal()
    ''' after engine_main. appShadowNormal = the normal the material's vertex stage computes for the same vertex, with ONE source and ONE law whoever skins: the
    ''' mesh's own normal - not the engine vertex's NORMAL0, which a model-space-normal shape of Skyrim SE does not carry (its 4,917 shapes) - as the byte the
    ''' engine buffer holds, decoded as the VS decodes it, through the app's skin law and the model's normal matrix (appModelNormal: the rig's world frame):
    ''' <list type="bullet">
    ''' <item>the view skins on the GPU: here (the stage writer's byte, <see cref="EngineNormalByteGlsl"/>: the VS reads NORMAL0 as UNORM8, x * 2 - 1; then
    ''' AppSkinLaw.SurfaceNormalGlsl's appSurfaceNormalOf: the bone palette by vertex and AppSkinLaw's normal matrix, D2 / revisor-22; the game's blend, D4 / D21);</item>
    ''' <item>the view skins on the CPU (uAppShadowCpuNormal): on the CPU, with the same two laws (EngineVertexPacker.NormalAsTheVsReads, FastSkin.Normal:
    ''' RenderableMesh.vboShadowNormal at SSBO 15). Until 19-dec-2026 this route read N' of the engine's CPU stream, the decoded NORMAL0: constant on those
    ''' shapes, and their shadow with it.</item>
    ''' </list>
    ''' uAppShadowNormal: on in the draws that bind those buffers
    ''' (RenderableMesh.BindAppSurfaceNormal); any other draw of the same program writes 0 (its fragments reach no gradient target: none attached, or masked).
    ''' The tessellated stages carry it as they carry the edit views' varyings (Fo4GBufferSource.AppTessControlFoot / AppTessEvalFoot). Included after the
    ''' game's GPU blend, AppSkinLaw.SurfaceNormalGlsl and the game's byte law (<see cref="Fo4ShadowNormalFootGlsl"/>, <see cref="SseShadowNormalFootGlsl"/>).
    ''' ShadowGate --shadow-sample --shadow-normal-gate measures it, by transform feedback, against the material's own vertex normal.</summary>
    Friend Const ShadowNormalVertexGlsl As String = "// APP (shadows v3 adenda 11 rev-f37): n_s, the material's smooth normal of the drawn vertex, for the facet gradient's target (AppShadowGlsl).
uniform bool uAppShadowNormal;
uniform bool uAppShadowCpuNormal;
out vec3 appShadowNormal;
void appWriteShadowNormal()
{
    if (!uAppShadowNormal)
    {
        appShadowNormal = vec3(0.0);
        return;
    }
    int i = gl_VertexID;
    if (uAppShadowCpuNormal) appShadowNormal = appModelNormal * appSurfaceRawNormal(i);
    else appShadowNormal = appSurfaceNormalOf(appEngineNormalByte(appSurfaceRawNormal(i)), i);
}
"

    ''' <summary>THE ENGINE BUFFER'S NORMAL BYTE AS THE VERTEX STAGE READS IT, per component, decoded as UNORM8 (D3D11.3 3.2.3.6: b / 255) and x * 2 - 1 (rec2304
    ''' L117, rec3902 L154). Its writer is the stage's (RenderableMesh's engine stage), in both games: a BSTriShape's vertex holds the NIF's own bytes or, edited,
    ''' the NIF writer's EngineVertexPacker.NormalByte - (byte)Math.Round((c + 1) / 2 * 255), a tie away from zero (GLSL's round leaves it to the implementation: floor plus the fraction's test, exact), in Single first (the division by 2 exact: a product by 0.5
    ''' here); a Skyrim SE v83 NiTriShape's (uAppNormalBytePacker: RenderableMesh's _engineV83) the engine's converter, EngineVertexPacker.EnginePackByte(n, -1,
    ''' +1) - (x - mn) * (255 / (mx - mn)) in Single, truncated (cvttss2si). The VS's own normalisation before the skin (rec2304 L118-120) changes no direction:
    ''' AppSkinLaw's appSkinRotate normalises after.</summary>
    Friend Const EngineNormalByteGlsl As String = "// The engine buffer's normal byte as the VS reads it (UNORM8 * 2 - 1): the NIF writer's (EngineVertexPacker.NormalByte) or the v83 converter's
// (EnginePackByte(n, -1, +1), uAppNormalBytePacker).
uniform bool uAppNormalBytePacker;
vec3 appEngineNormalByte(vec3 c)
{
    vec3 w = (c + 1.0) * 0.5 * 255.0, m = abs(w), t = floor(m);
    uvec3 b = uAppNormalBytePacker ? (uvec3(ivec3((c + 1.0) * 127.5)) & 0xFFu) : (uvec3(ivec3(sign(w) * (t + step(0.5, m - t)))) & 0xFFu);
    return vec3(b) / 255.0 * 2.0 - 1.0;
}
"

    ''' <summary>The shadow normal's part of a Fallout 4 engine foot (the G-buffer records', the effects', the translucent decals' base surfaces'): Fallout 4's
    ''' GPU blend (AppSkinLaw.Fo4GpuBlendGlsl), the app's normal by vertex (AppSkinLaw.SurfaceNormalGlsl), the engine buffer's normal byte and
    ''' <see cref="ShadowNormalVertexGlsl"/>. AppSkinLaw.Glsl comes before it in the vertex text (Fo4GBufferSource.StageOf, Fo4EffectSource.VertexOf).</summary>
    Friend Const Fo4ShadowNormalFootGlsl As String = AppSkinLaw.Fo4GpuBlendGlsl & AppSkinLaw.SurfaceNormalGlsl & EngineNormalByteGlsl & ShadowNormalVertexGlsl

    ''' <summary>The shadow normal's part of Skyrim SE's z-prepass foot (SseUtilitySource.PrepassVertexOf): Skyrim SE's GPU blend (AppSkinLaw.SseGpuBlendGlsl),
    ''' the app's normal by vertex (AppSkinLaw.SurfaceNormalGlsl), the engine buffer's normal byte and <see cref="ShadowNormalVertexGlsl"/>. AppSkinLaw.Glsl comes
    ''' before it.</summary>
    Friend Const SseShadowNormalFootGlsl As String = AppSkinLaw.SseGpuBlendGlsl & AppSkinLaw.SurfaceNormalGlsl & EngineNormalByteGlsl & ShadowNormalVertexGlsl

#If DEBUG Then
    ''' <summary>GATE ONLY (shadows v3 adenda 11 rev-f41, the census "píxeles donde la profundidad y el gradiente vienen de triángulos distintos"; ShadowGate
    ''' --shadow-sample --facet-census, CierreEnLoteNpcGate --facet-census): set before any program is built, every program that writes the facet gradient is
    ''' built with <see cref="GateFacetCensusGlsl"/> in place of <see cref="FacetGradientGlsl"/> (ProgramCompiler.Build, the one place a stage's text is
    ''' taken), the gradient targets are RGBA32F (Fo4DeferredTargets, ShadowVisibilityTarget) and each draw that writes it names itself
    ''' (PreviewModel.GateCensusDraw). Release has neither the switch nor the text.</summary>
    Friend GateFacetCensus As Boolean = False

    ''' <summary>GATE ONLY (rev-f41): the census's writer of location 7 - the fragment's own window depth (gl_FragCoord.z, the value its depth test and
    ''' write take), its primitive (gl_PrimitiveID: GLSL 4.60 7.1.4, the primitives the vertex stages processed since the draw began, or the geometry's
    ''' output) and its draw (appGateDrawId, PreviewModel.GateCensusDraw), and 1 = written. The same location, the same masks and the same place in each
    ''' entry as the gradient: what is left at a pixel is the writer the gradient's law leaves there.</summary>
    Friend Const GateFacetCensusGlsl As String = "// GATE ONLY (shadows v3 adenda 11 rev-f41 census): who left the facet gradient at this pixel.
layout(location = " & FacetGradientLocationGlsl & ") out vec4 appFacetGradient;
uniform int appGateDrawId;
void appWriteFacetGradient()
{
    appFacetGradient = vec4(gl_FragCoord.z, float(gl_PrimitiveID), float(appGateDrawId), 1.0);
}
"

    ''' <summary>GATE ONLY (rev-f41): <paramref name="source"/> with the census writer in place of the gradient's (unchanged when it has none), declared as the
    ''' harness's own text (Gl43.GateHarnessText: outside the catalog's manifest by design).</summary>
    Friend Function GateFacetCensusText(source As String) As String
        ' veredicto F0 r2 adenda 26b: inside ProgramCompiler.Build the stage's text is in its LF form (ProgramSpec), so the gradient's text is found and
        ' replaced in that form (this file is CRLF)
        Dim gradiente = Gl43.Lf(FacetGradientGlsl)
        Dim i = source.IndexOf(gradiente, StringComparison.Ordinal)
        If i < 0 Then Return source
        Return Gl43.GateHarnessText("shadows v3 rev-f41 facet census", source.Replace(gradiente, Gl43.Lf(GateFacetCensusGlsl)))
    End Function
#End If

    ''' <summary>The texture units of the visibility pass (ShadowVisibilityTarget.Draw binds them, the fragment declares them).</summary>
    Friend Const VisibilityDepthUnit As Integer = 0
    Friend Const VisibilityGradientUnit As Integer = 1
    Friend Const VisibilityMapsUnit As Integer = 2

    ''' <summary>THE VISIBILITY FILTER (shadows v3 §3.3 VisibilityFilter, §5.2, §6; law E2rwS, adenda 11 rev-f37 / adenda 12): the one text of the reading
    ''' of a light's map by a receiver, shared by the frame's visibility pass (<see cref="Fragment_ShadowVisibility"/>: the receiver rebuilt from the
    ''' frame's depth) and the ground receiver (<see cref="Fragment_GroundShadow"/>, v3 §4.6 "la misma ley de lectura (mismo r_w, Darkness, Bias)": the
    ''' floor's plane, exact) - the maps' sampler (unit <see cref="VisibilityMapsUnit"/>), each light's uniforms (layer, receiver rows relative to the eye,
    ''' basis, r_w, r_t,ef, T / code), the format's (uMapCodes, uInvMapSize), the margin's (the gammas, 1 / the comparison's unit, the stored value's step
    ''' and appDeltaPos, the receiver's position error that each receiver sets before reading), Darkness, the planes of the reference, the margin and appLightVisibility
    ''' (k, P, n_f, n_s). The receiver's own inputs and its main are each program's. The rig's Bias (v3 §6.6): beta in the comparison's unit of each light (uBias,
    ''' PreviewModel.UploadVisibilityFilter), added on top of each plane's margin - its one place is this text.</summary>
    Friend Const VisibilityFilterGlsl As String = "layout(binding = 2) uniform sampler2DArray uShadowMaps;  // one layer per casting light, read 2 x 2 by textureGather (sampler app-shadow-gather)
uniform int uLayer[4];         // the layer of rig light k, -1 = no shadow this frame
uniform vec4 uRowU[4];         // the receiver's rows relative to the eye (AppShadowLaw.ReceiverRows): u, v in texels, q in codes
uniform vec4 uRowV[4];
uniform vec4 uRowQ[4];
uniform vec3 uAx[4];           // the light's basis (AppShadowLaw.Basis); Az = surface to light
uniform vec3 uAy[4];
uniform vec3 uAz[4];
uniform float uRw[4];          // r_w(s), game units
uniform float uRtTent[4];      // r' = sqrt(r_t,ef^2 - 1), texels: the tent of kernel C (adenda 15 rev-f50), r_t,ef = max(r_t, 1)
uniform float uTexelInCodes[4];// T / code
uniform float uBias[4];        // the rig's Bias beta (design section 6.6) in the comparison's unit of light k: beta / code (D16) or beta / R_z (D32F)
uniform ivec4 uCasterTexels[4];// the texels the casters can cover in light k's layer (i_min, j_min, i_max, j_max; AppShadowLaw.CasterTexels): the rest holds 1.0
uniform float uMapCodes;       // 2^b - 1 of the format
uniform float uInvMapSize;     // 1 / M
uniform float uDarkness;       // the rig's Darkness
// THE MARGIN OF THE REFERENCE, one law for both formats (adenda 11 rev-f39 for D32F, adenda 16 rev-f57 for D16): AppShadowGlsl.FloatMarginSelfOpsGlsl, term by
// term, in the comparison's unit (D16: codes; D32F: R_z, the window depth itself, uMapCodes = 1).
uniform float uGamma[" & FloatMarginGammaCountGlsl & "];  // gamma_k = k u / (1 - k u), u = 2^-24 (AppShadowLaw.Gamma)
uniform float uInvQUnit[4];    // 1 / the comparison's unit of light k (AppShadowLaw.LightFrame.QUnit: the code for D16, R_z for D32F; a power of 2)
uniform float uMapStep;        // the step of the stored value's grid in that unit (AppShadowLaw.LightFrame.StoredStep): one code for D16, none (0) for D32F
float appDeltaPos;             // the receiver's position error at this pixel, game units (E-F0-4)
// A plane of the reference (rev-f37): through its point (up, vp, qp) - the point's projection, u, v in texels and q in the comparison's unit - with its
// normal's components on the light's axes nx = n . Ax, ny = n . Ay, its cos psi c = n . Az > 0, T / code t, and its margin mu (appFloatMargin, in the
// comparison's unit). Its slopes per texel are su = t nx / c, sv = t ny / c.
struct AppRefPlane
{
    float up;
    float vp;
    float qp;
    float nx;
    float ny;
    float c;
    float t;
    float mu;
    float u0;   // P's own projection and light depth, the rows at P (SL2, adenda 18 rev-f60): the same for both planes, set once per light
    float v0;
    float q0;
    float q0r;  // SL3 (adenda 19): the cap of the lift, q0 - rho, rho = the kernel's support R in codes (R uTexelInCodes), set once per light
};

// The plane at the texel centre (cx, cy) minus its margin, THE NUMERATOR FIRST (adenda 15 rev-f55): q_p + t ((cx - u_p) nx + (cy - v_p) ny) / c. With
// cos psi positive and tiny the slopes t nx / c overflow to inf, and the column through the point itself (cx - u_p = 0 exactly) gave inf 0 = NaN; written
// this way that column's numerator is 0 exactly and 0 / c = 0 (a column off the point may give +-inf: the grazing plane). precise (GLSL 4.60 4.7.1: no
// reassociation, no contraction): the float map's margin counts these operations (AppShadowGlsl.FloatMarginSelfOpsGlsl, term (7)).
// SL2 (adenda 18 rev-f60, AppShadowGlsl.RefLiftLine): the same plane through P, Pi0(c) = q_P + t ((cx - u_P) nx + (cy - v_P) ny) / c; on its side
// Pi0(c) >= q_P - the numerator through P >= 0, t / c > 0 - the own surface, if it is the plane, lies farther from the light than P, so a map value nearer
// the light than P there is an occluder. SL3 (adenda 19 rev-f60): the reference does not trust the plane beyond one footprint in front of P,
// max(Pi_corr(c), q_P - rho), rho = R uTexelInCodes (the kernel's lateral support R T carried to depth: the one length the filter declares). Then
// the margin (AppShadowGlsl.MarginLine); with an infinite margin the plane is the trivial lower bound -inf (adenda 17 rev-f59,
// AppShadowGlsl.InfiniteMarginLine): it asserts nothing and occludes nothing.
float appZRef(float cx, float cy, AppRefPlane p)
{
    " & PlaneAtColumnLine & "
    " & RefLiftLine & "
    " & MarginLine & "
    " & InfiniteMarginLine & "
}

// z_ref(c) of E2rwS (adenda 11 rev-f37, adenda 12): the envelope min(Pi_s(c), Pi_f(c) when the facet faces the light) - in the window depth, which grows away
// from the light, the min is the plane nearer to the light - each minus its own margin, so the computed reference is at most the exact envelope's. min
// returns one of its arguments (exact).
float appZRefEnvelope(float cx, float cy, AppRefPlane ps, AppRefPlane pf, bool facet)
{
    float zs = appZRef(cx, cy, ps);
    return facet ? min(zs, appZRef(cx, cy, pf)) : zs;
}

// THE MARGIN OF THE REFERENCE for one plane of light k at this pixel, in the comparison's unit (rev-f39; rev-f57: D16 too; AppShadowGlsl
// .FloatMarginSelfOpsGlsl): the plane through Pq = P + d n with normal n (Pi_s: n_s, P_s'; Pi_f: n_f, P_f'), cos psi = n . Az: (1) the step of the stored
// value at the largest |z_ref| the read rectangle reaches, the coarser of binary32's ulp there and the format's grid (uMapStep); (2) delta_pos,
// (3) the offset's error and (4) Pq's rounding, lengths carried to the reference by |dz_ref / dP| = 1 / (R_z cos psi); (5) the rows' dot products; (6) the
// slopes' error times |c - u_p| <= rr; (7) the plane's own evaluation (appZRef) and the lift's cap q0 - rho (SL3: r = a + 1 and the subtraction; the product by uTexelInCodes, a power of 2, is exact; gamma_2
// lift, lift = |q0| + rho); the sum raised by its own evaluation, gamma_" & FloatMarginSelfOpsGlsl & ".
// rr bounds |c - u_p| and |c - v_p| over the columns read around the kernel's centre: R + 1 for the plane through the centre (Pi_s), R + 1 + the distance
// from its point's projection to the centre's for the other (Pi_f); R = r' + 1, the support of kernel C (adenda 15 rev-f50).
float appFloatMargin(int k, vec3 P, vec3 n, vec3 Pq, float cosf, float qp, float su, float sv, float rr, float lift)
{
    vec3 an = abs(n);
    vec3 az = abs(uAz[k]);
    float sinf = length(cross(n, uAz[k]));
    float cxs = an.y * az.z + an.z * az.y + an.z * az.x + an.x * az.z + an.x * az.y + an.y * az.x;
    float invc = 1.0 / cosf;
    precise float len = appDeltaPos + uRw[k] * (uGamma[12] * sinf + uGamma[2] * cxs) + uGamma[2] * dot(an, abs(P) + (uRw[k] * sinf) * an);
    precise float e = len * (1.0 + uGamma[7]) * invc * uInvQUnit[k];
    vec3 aq = abs(Pq);
    e += uGamma[4] * (dot(abs(uRowQ[k].xyz), aq) + abs(uRowQ[k].w));
    e += uGamma[4] * (abs(su) * (dot(abs(uRowU[k].xyz), aq) + abs(uRowU[k].w)) + abs(sv) * (dot(abs(uRowV[k].xyz), aq) + abs(uRowV[k].w)));
    float sz = dot(an, az);
    float tq = uTexelInCodes[k] * invc;
    precise float dsu = tq * uGamma[4] * (dot(an, abs(uAx[k])) + abs(dot(n, uAx[k])) * sz * invc) + uGamma[5] * abs(su);
    precise float dsv = tq * uGamma[4] * (dot(an, abs(uAy[k])) + abs(dot(n, uAy[k])) * sz * invc) + uGamma[5] * abs(sv);
    e += (dsu + dsv) * rr;
    e += uGamma[3] * abs(qp) + uGamma[5] * (abs(su) + abs(sv)) * rr;
    e += uGamma[2] * lift;
    precise float zbar = (max(abs(qp) + (abs(su) + abs(sv)) * rr, lift) + e) * (1.0 + uGamma[" & FloatMarginSelfOpsGlsl & "]);
    uint eb = (floatBitsToUint(zbar) >> 23) & 0xFFu;
    float ulpz = max(uintBitsToFloat((max(eb, 24u) - 23u) << 23), uMapStep);
    precise float mu = (e + ulpz) * (1.0 + uGamma[" & FloatMarginSelfOpsGlsl & "]);
    return mu;
}

// lit: the texel cleared (1.0, nothing occludes) or its depth in codes at or past z_ref.
bool appLit(float zc, float zref)
{
    float zs = zc * uMapCodes;
    return (zc == 1.0) || (zs >= zref);
}

// THE KERNEL C (adenda 15 rev-f50, the optimized PCF of Castano 2013): the per-axis weight of the texel at x = c - u_p is (h * t_a)(x), the hat of one
// texel h(x) = max(1 - |x|, 0) (the bilinear reconstruction of the comparisons) convolved with the tent t_a of radius a = r' = sqrt(r_t,ef^2 - 1): the
// variances add, a^2 / 6 + 1 / 6 = r_t,ef^2 / 6, the second moment of the tent of r_t,ef (the fixed measure of rev-t04). Its support is |x| < a + 1.
// a = 0 (r_t <= 1, design 5.4): the hat alone, the edge the grid can draw. Closed form, cube(t) = max(t, 0)^3:
//   a >= 1: a^2 (h * t_a)(x) = a - |x| - cube(1 - |x|) / 3 + H(|x| - a) + H(-|x| - a), H(b) = (cube(b + 1) - 2 cube(b) + cube(b - 1)) / 6 (the hat's second
//           primitive), terms of size <= a + 1;
//   a < 1:  (h * t_a)(x) = h(x) + E(|x| + 1) - 2 E(|x|) + E(|x| - 1), E(t) = e (e / a)^2 / 6, e = max(a - |t|, 0) (each E <= a / 6; e > 0 implies a > 0).
// One light uses one branch, so the scale a^2 of the first cancels in V = sum w lit / sum w (scripts f5e nucleo_c.py: both forms against quadrature).
float appCube(float t)
{
    float p = max(t, 0.0);
    return p * p * p;
}

float appHatH(float b)
{
    return (appCube(b + 1.0) - 2.0 * appCube(b) + appCube(b - 1.0)) / 6.0;
}

float appTentE(float t, float a)
{
    float e = max(a - abs(t), 0.0);
    if (e <= 0.0) return 0.0;
    float q = e / a;
    return e * q * q / 6.0;
}

float appKernelWeight(float x, float a)
{
    " & KernelFirstLine & "
    if (a >= 1.0) return max(a - ax - appCube(1.0 - ax) / 3.0 + appHatH(ax - a) + appHatH(-ax - a), 0.0);
    return max(max(1.0 - ax, 0.0) + appTentE(ax + 1.0, a) - 2.0 * appTentE(ax, a) + appTentE(ax - 1.0, a), 0.0);
}

// One texel c = (cx, cy) of the kernel centred on (ps.up, ps.vp) with its weight w = w(cx - up) w(cy - vp): its test against the envelope of E2rwS.
void appVisibilityTexel(float zc, float w, float cx, float cy, AppRefPlane ps, AppRefPlane pf, bool facet, inout float sw, inout float sl)
{
    bool lit = appLit(zc, appZRefEnvelope(cx, cy, ps, pf, facet));
    sw += w;
    sl += lit ? w : 0.0;
}

// A plane of light k with normal n (cos psi = n . Az > 0) through its corrected point Pq = P + d n, d = r_w(s) sin psi (the normal offset scaled with the
// filter's radius and modulated by sin psi: Holbert 2011, The Witness, EEVEE-Next): its point's projection and its slopes; the margin is the caller's.
AppRefPlane appPlaneThrough(int k, vec3 P, vec3 n, float cosn, out vec3 Pq)
{
    AppRefPlane p;
    Pq = P + (uRw[k] * length(cross(n, uAz[k]))) * n;
    p.up = dot(uRowU[k].xyz, Pq) + uRowU[k].w;
    p.vp = dot(uRowV[k].xyz, Pq) + uRowV[k].w;
    p.qp = dot(uRowQ[k].xyz, Pq) + uRowQ[k].w;
    p.nx = dot(n, uAx[k]);
    p.ny = dot(n, uAy[k]);
    p.c = cosn;
    p.t = uTexelInCodes[k];
    p.mu = 0.0;   // the caller sets each plane's margin (appFloatMargin)
    p.u0 = 0.0;   // and P's rows (SL2)
    p.v0 = 0.0;
    p.q0 = 0.0;
    p.q0r = 0.0;
    return p;
}

// V_k of the receiver at P (relative to the eye) with its facet normal n and its smooth normal ns (both on the camera's side), law E2rwS (adenda 11
// rev-f37, adenda 12: without rev-f17, without Hanika, without -sa).
float appLightVisibility(int k, vec3 P, vec3 n, vec3 ns)
{
    // the attached shadow by the smooth normal: its border is the curve N_s . L = 0, never a triangle's edge
    float coss = dot(ns, uAz[k]);
    if (coss <= 0.0) return 0.0;
    // kernel C: the tent's radius r' and the support r' + 1 (adenda 15 rev-f50)
    float a = uRtTent[k];
    float r = a + 1.0;
    // Pi_s: the plane through P_s' = P + r_w sin psi_s n_s with normal n_s; the tent is centred on P_s''s projection
    vec3 Ps;
    AppRefPlane ps = appPlaneThrough(k, P, ns, coss, Ps);
    // the texels the kernel reads: the gathers at (i, j), i = i0, i0 + 2, ... <= i1, read the columns i0 .. i0 + ((i1 - i0) | 1), the rows likewise
    float up = ps.up;
    float vp = ps.vp;
    int i0 = int(ceil(up - r - 0.5));
    int i1 = int(floor(up + r - 0.5));
    int j0 = int(ceil(vp - r - 0.5));
    int j1 = int(floor(vp + r - 0.5));
    // NO CASTER UNDER THE KERNEL (F6b): every texel read outside the rectangle the casters can cover (uCasterTexels, AppShadowLaw.CasterTexels) holds the
    // cleared 1.0 (or the border's 1.0), lit whatever the reference: the loop below would add each weight to sw and to sl in the same order, and
    // sl / sw = 1 exactly. The ground's quad reaches far outside each light's footprint; on the character every receiver is a caster.
    ivec4 ct = uCasterTexels[k];
    if (i0 + ((i1 - i0) | 1) < ct.x || i0 > ct.z || j0 + ((j1 - j0) | 1) < ct.y || j0 > ct.w) return 1.0;
    // Pi_f: the facet's plane through P_f' = P + r_w sin psi_f n_f (E2rw's), in the envelope only when the facet faces the light
    float cosf = dot(n, uAz[k]);
    " & FacetInEnvelopeLine & "
    // THE SAME NORMAL (F6b): with n == n_s the facet's plane IS Pi_s - the same point P + r_w sin psi n, the same slopes, the same margin (its rr gains
    // max(|pf.up - ps.up|, |pf.vp - ps.vp|) = 0) - and min(z, z) = z: the envelope is Pi_s alone, bit for bit. The ground receiver (n = n_s = +Z,
    // Fragment_GroundShadow) always is: evaluating it twice there was measured (F6b point 3); the compiler did not merge it.
    facet = facet && any(notEqual(n, ns));
    vec3 Pf = P;
    AppRefPlane pf = ps;
    if (facet) pf = appPlaneThrough(k, P, n, cosf, Pf);
    // SL2 (adenda 18 rev-f60): P's own projection and light depth, the rows at P, once per light, for both planes
    ps.u0 = dot(uRowU[k].xyz, P) + uRowU[k].w;
    ps.v0 = dot(uRowV[k].xyz, P) + uRowV[k].w;
    ps.q0 = dot(uRowQ[k].xyz, P) + uRowQ[k].w;
    // SL3 (adenda 19): the cap q0 - rho, rho = R uTexelInCodes (R = r, the kernel's support), and its magnitude for the margin's term (7)
    precise float rho = r * uTexelInCodes[k];
    precise float q0r = ps.q0 - rho;
    ps.q0r = q0r;
    float lift = abs(ps.q0) + rho;
    pf.u0 = ps.u0;
    pf.v0 = ps.v0;
    pf.q0 = ps.q0;
    pf.q0r = ps.q0r;
    float rr = r + 1.0;
    ps.mu = appFloatMargin(k, P, ns, Ps, coss, ps.qp, ps.t * ps.nx / ps.c, ps.t * ps.ny / ps.c, rr, lift);
    if (facet) pf.mu = appFloatMargin(k, P, n, Pf, cosf, pf.qp, pf.t * pf.nx / pf.c, pf.t * pf.ny / pf.c, rr + max(abs(pf.up - ps.up), abs(pf.vp - ps.vp)), lift);
    // the Bias (design section 6.6): beta ON TOP of each plane's margin, z_ref = plane - margin - beta; beta >= 0 and the sum rounds monotonically, so the
    // margin is never reduced (0 = attached and clean; beta = 0 leaves the margin bit for bit)
    ps.mu += uBias[k];
    pf.mu += uBias[k];
    float layer = float(uLayer[k]);
    float sw = 0.0;
    float sl = 0.0;
    for (int j = j0; j <= j1; j += 2)
    {
        float cy0 = float(j) + 0.5;
        // the kernel is separable: a row's weight once per row of the gather pair
        float wy0 = appKernelWeight(cy0 - vp, a);
        float wy1 = appKernelWeight(cy0 + 1.0 - vp, a);
        for (int i = i0; i <= i1; i += 2)
        {
            // the 2 x 2 texels around the corner (i + 1, j + 1): x = (i, j + 1), y = (i + 1, j + 1), z = (i + 1, j), w = (i, j) (GLSL 4.60 8.9.4)
            vec4 z = textureGather(uShadowMaps, vec3(vec2(float(i + 1), float(j + 1)) * uInvMapSize, layer), 0);
            float cx0 = float(i) + 0.5;
            float wx0 = appKernelWeight(cx0 - up, a);
            float wx1 = appKernelWeight(cx0 + 1.0 - up, a);
            appVisibilityTexel(z.w, wx0 * wy0, cx0, cy0, ps, pf, facet, sw, sl);
            appVisibilityTexel(z.z, wx1 * wy0, cx0 + 1.0, cy0, ps, pf, facet, sw, sl);
            appVisibilityTexel(z.x, wx0 * wy1, cx0, cy0 + 1.0, ps, pf, facet, sw, sl);
            appVisibilityTexel(z.y, wx1 * wy1, cx0 + 1.0, cy0 + 1.0, ps, pf, facet, sw, sl);
        }
    }
    return sl / sw;
}

"

    ''' <summary>THE VISIBILITY PASS (shadows v3 §3.1 (3); the law E2rwS of the F0 r2 verdict, adenda 11 rev-f37 chosen by adenda 12 - over E2rw, adenda 2 /
    ''' adenda 10 rev-f35: without slope bias, without contact shadows, without rev-f17, without Hanika, without -sa). One full-screen draw for the four rig lights, channel k = light k (ShadowMapMath.LuzDelRig), inside the D3D-rows
    ''' stage (texel = pixel by gl_FragCoord, as the frame's depth and the gradient were written).
    ''' <list type="number">
    ''' <item>The receiver relative to the eye (E-F0-3, E-F0-4): z_v = B / ((A - 1) + (1 - d)) - the frame's projection d = A - B / z_v (EngineCameraLaw.Perspective:
    ''' A = -M33, B = -M43), 1 - d exact for d &gt;= 1/2 (Sterbenz), A - 1 exact (A in [1, 2]) - and P_rel = z_v (-Z + x tanH X + y tanV Y) with (x, y) the NDC of the
    ''' pixel centre in D3D rows (y = 1 - 2 y_w / H, clip origin UPPER_LEFT) and the eye never added. A pixel at the clear depth 1.0 has no receiver: 1.</item>
    ''' <item>n_f, the facet's own normal (E-F0-6) from the gradient g: the tangents of the facet's plane at P, t_x = dP/dt of P(x + t, y, d + t g_x) at t = 0 and the
    ''' same for y (1 / z_v is affine on the screen for a plane, so these span the plane E-F0-6's one-pixel differences P(x + 1, y, d + g_x) - P span, written without
    ''' their cancellation and without their pole at d + g_x = A): t_x = z_v (2 / W) tanH X + (dz_v / dd) g_x dir, dz_v / dd = z_v / ((A - 1) + (1 - d)); n_f =
    ''' norm(t_x x t_y) turned to the side the camera sees.</item>
    ''' <item>n_s, the smooth normal of the drawn vertices (FacetGradientGlsl's .zw, octahedral: OctahedralDecodeGlsl), on the camera's side.</item>
    ''' <item>Per light (E2rwS): cos psi_s = n_s . L; cos psi_s &lt;= 0 -&gt; V = 0 (the attached shadow by the smooth normal - the shading's own, Chiang et al.
    ''' 2019 -: its border is the curve N_s . L = 0, never a triangle's edge; the map is not read). Else d_s = r_w(s) sin psi_s, P_s' = P + d_s n_s (the normal
    ''' offset by the interpolated vertex normal, scaled with the filter's radius and modulated by sin psi: Holbert 2011, The Witness, EEVEE-Next; continuous
    ''' between triangles, as n_s and P are); the tent centred on P_s''s projection (u_p, v_p), w(c) = max(0, 1 - |c.x - u_p| / r_t,ef) max(0, 1 - |c.y - v_p| /
    ''' r_t,ef) over the texel centres c (§5.2), read 2 x 2 by textureGather (Castano 2013) through the sampler row app-shadow-gather (CLAMP_TO_BORDER 1.0, no
    ''' comparison); z_ref(c) = min(Pi_s(c) - mu_s, Pi_f(c) - mu_f if cos psi_f &gt; 0) - beta, each plane's margin mu derived (appFloatMargin, adenda 16
    ''' rev-f57: the same law for D16 and D32F) (receiver planes, Isidoro 2006 / Dou 2014): Pi_s the plane
    ''' through P_s' with normal n_s, Pi_f the facet's plane through P_f' = P + r_w sin psi_f n_f (E2rw's), each q(c) = q_p + (T / code) ((c.x - u_p) n.Ax +
    ''' (c.y - v_p) n.Ay) / cos psi of its own point and normal, in codes (AppShadowLaw.ReceiverRows: u, v in texels, q in codes of the map); the min is the
    ''' plane nearer to the light (the window depth grows away from it): the envelope, which on a face toward the light never lies below E2rw's reference.
    ''' lit(c) = [texel cleared, 1.0] OR [z_c (2^b - 1) &gt;= z_ref(c)]; V = sum w lit / sum w. Bias beta (shadows v3 §6.6): the rig's separation, on top of each
    ''' plane's margin.</item>
    ''' <item>channel_k = 1 - Darkness (1 - V_k) (§6.5); a light without a layer this frame keeps 1.</item>
    ''' </list>
    ''' The kernel (adenda 15 rev-f50): kernel C, the tent of r' = sqrt(r_t,ef^2 - 1) convolved with the hat of one texel (appKernelWeight), support r' + 1. Its
    ''' reads are bounded by construction: r_t,ef &lt;= r_cap = sqrt(n_cap^2 + 1) (AppShadowLaw.KernelCapTexels, Fit's k_tope; adenda 17 rev-f58), so r' &lt;= n_cap
    ''' and the columns with their centre within r' + 1 of u_p are at most floor(2 (n_cap + 1)) + 1 = 2 n_cap + 3 a side, n_cap + 2 gathers of 2 x 2: at most
    ''' (n_cap + 2)^2 gathers per pixel and light (§4.4's G; ParityGate app-shadow-law [cap]). Its program compiles it through <see cref="GateFragmentShadowVisibilityMutants"/> (rev-f37's controls of the instrument).</summary>
    Friend Const Fragment_ShadowVisibility As String = "#version 430
// APP (shadows v3): THE VISIBILITY PASS, law E2rwS (F0 r2 verdict adenda 11 rev-f37, adenda 12). One draw, channel k = rig light k.
layout(binding = 0) uniform sampler2D uSceneDepth;       // the frame's depth (window depth = D3D z / w), D3D rows
layout(binding = 1) uniform sampler2D uFacetGradient;    // (dFdx, dFdy) of gl_FragCoord.z of the triangle whose depth stays (E-F0-6) and its n_s (octahedral, rev-f37), D3D rows
uniform vec2 uScreen;          // W, H of the frame
uniform vec2 uTan;             // tanH = 1 / M11, tanV = 1 / M22 of the frame's projection
uniform vec2 uDepthLin;        // (B, A - 1) of the frame's projection: z_v = B / ((A - 1) + (1 - d))
uniform vec3 uCamX;            // the camera's axes in the world (the GL view looks along -Z)
uniform vec3 uCamY;
uniform vec3 uCamZ;
layout(location = 0) out vec4 oVisibility;
uniform float uFrameDepthCode; // one code of the frame's D24 depth, 1 / (2^24 - 1) (AppShadowLaw.FrameDepthCode)
" & VisibilityFilterGlsl & OctahedralDecodeGlsl & "
// delta_pos of the receiver (E-F0-4, as written): Delta d / cos r + gamma_10 sqrt(3) z_v (1 + |x| tanH + |y| tanV), gamma_11 when d < 1/2 (1 - d not
// exact). Delta d = one code of the frame's D24 depth in view distance, z_v^2 / B = dzdd (E-F0-3); / cos r = |dir| (dir has the unit -Z component);
// sqrt(3) by the float above it, 1.7320509 (1.73205089569...).
float appReceiverDeltaPos(float d, float zv, float dzdd, vec2 ndc, vec3 dir)
{
    float g = (d >= 0.5) ? uGamma[10] : uGamma[11];
    precise float dp = dzdd * uFrameDepthCode * length(dir) + 1.7320509 * zv * g * (1.0 + abs(ndc.x) * uTan.x + abs(ndc.y) * uTan.y);
    return dp;
}

void main()
{
    ivec2 ip = ivec2(gl_FragCoord.xy);
    float d = texelFetch(uSceneDepth, ip, 0).r;
    if (d == 1.0)
    {
        oVisibility = vec4(1.0);
        return;
    }
    vec4 gn = texelFetch(uFacetGradient, ip, 0);
    vec2 g = gn.xy;
    vec3 ns = appOctDecode(gn.zw);   // n_s, the side the camera sees (FacetGradientGlsl)
    float den = uDepthLin.y + (1.0 - d);
    float zv = uDepthLin.x / den;
    vec2 ndc = vec2(gl_FragCoord.x * (2.0 / uScreen.x) - 1.0, 1.0 - gl_FragCoord.y * (2.0 / uScreen.y));
    vec3 dir = -uCamZ + (ndc.x * uTan.x) * uCamX + (ndc.y * uTan.y) * uCamY;
    vec3 P = zv * dir;
    float dzdd = zv / den;
    appDeltaPos = appReceiverDeltaPos(d, zv, dzdd, ndc, dir);
    vec3 tx =(zv * (2.0 / uScreen.x) * uTan.x) * uCamX + (dzdd * g.x) * dir;
    vec3 ty = (-zv * (2.0 / uScreen.y) * uTan.y) * uCamY + (dzdd * g.y) * dir;
    vec3 n = normalize(cross(tx, ty));
    if (dot(n, P) > 0.0) n = -n;
    vec4 v = vec4(1.0);
    for (int k = 0; k < 4; k++)
    {
        if (uLayer[k] >= 0) v[k] = 1.0 - uDarkness * (1.0 - appLightVisibility(k, P, n, ns));
    }
    oVisibility = v;
}"

    ''' <summary>The line of the visibility pass that puts the facet's plane in E2rwS's envelope (rev-f37; the mutant e2rws-attached-facet puts rev-f17 back
    ''' before it: R-T1's mutant, the battery's terminator_cross, f1\scripts\f5\rt1.sh; shadows v3 F5: the instrument's other control,
    ''' e2rws-envelope-no-facet, left - one mutant per gate).</summary>
    Private Const FacetInEnvelopeLine As String = "bool facet = cosf > 0.0;"

    ''' <summary>THE PLANE OF THE REFERENCE AT A COLUMN, the numerator first (adenda 15 rev-f55): appZRef's one statement, written once - the pass compiles it
    ''' and ParityGate app-shadow-law [grazing] evaluates this very expression in binary32 with cos psi = the least normal float and Delta = 0 (the column
    ''' through the plane's point must not be NaN).</summary>
    Friend Const PlaneAtColumnLine As String = "precise float z = p.qp + (p.t * ((cx - p.up) * p.nx + (cy - p.vp) * p.ny)) / p.c;"

    ''' <summary>SL2, THE REFERENCE NEVER RISES ABOVE P ON THE SIDE WHERE THE OWN SURFACE DESCENDS (veredicto F0 r2 adenda 18 rev-f60): appZRef's statement after
    ''' <see cref="PlaneAtColumnLine"/>. The same plane through P (its rows at P, u0, v0, q0: AppRefPlane, set once per light by appLightVisibility),
    ''' Pi0(c) = q_P + t ((cx - u_P) nx + (cy - v_P) ny) / c: Pi0(c) &gt;= q_P exactly where the numerator through P is &gt;= 0 (t / c &gt; 0), so the test reads
    ''' the numerator - no division, no overflow at a grazing cos psi. There the own (plane) surface lies farther from the light than P - the corrected
    ''' point's cushion r_w tan psi along the light covers only how far the surface leaves its plane - and a map value nearer the light than P is an
    ''' occluder. SL3 (veredicto F0 r2 adenda 19): the cap is lowered by the kernel's support, the reference is max(Pi_corr(c), q_P - rho) with rho = R
    ''' uTexelInCodes[k] (R = r' + 1, the support of kernel C, appLightVisibility's r: the lateral footprint R T carried to depth by the codes of one texel,
    ''' the one length the filter declares): the reference does not trust the plane more than one footprint in front of P (SL2, rho = 0, darkened every layer
    ''' just in front of P; E2rwS, no cap, let the grazing cushion pass light). q0r = q0 - rho once per light (precise: r = a + 1 and the subtraction - the product by uTexelInCodes, a power of 2, is exact - inside
    ''' the margin's term (7), gamma_2 (|q0| + rho)); the max is exact. q_P's error is inside the plane's margin (appFloatMargin: (2) carries delta_pos /
    ''' (R_z cos psi) &gt;= delta_pos / R_z; (5) bounds the rows at P' = P + d n, and the rows at P differ from it by at most gamma_4 d sum |Az_i| |n_i| / R_z
    ''' &lt;= gamma_12 d / (R_z cos psi), inside (3)). The mutants: ref-lift-descending takes the line out (the filaments of p1 come back), ref-lift-rho-zero
    ''' puts q0 back (<see cref="RefLiftRhoZeroLine"/>, SL2: the folds and layers in front of P darken); ParityGate app-shadow-law [ref-lift] evaluates it
    ''' in binary32.</summary>
    Friend Const RefLiftLine As String = "precise float side = (cx - p.u0) * p.nx + (cy - p.v0) * p.ny; if (side >= 0.0) z = max(z, p.q0r);"

    ''' <summary>GATE (adenda 19): <see cref="RefLiftLine"/> with the cap at P itself (rho = 0, F6c's SL2): the text of the mutant ref-lift-rho-zero, and the
    ''' trace's key refLiftRhoZero (PreviewModel.GateWriteShadowTrace) reads it.</summary>
    Friend Const RefLiftRhoZeroLine As String = "precise float side = (cx - p.u0) * p.nx + (cy - p.v0) * p.ny; if (side >= 0.0) z = max(z, p.q0);"

    ''' <summary>appZRef's margin, after the plane and its lift (<see cref="RefLiftLine"/>): z_ref = (the plane, lifted) - mu, one subtraction (the term (7)
    ''' of <see cref="FloatMarginSelfOpsGlsl"/> counts it; the lift's max is exact, its cap q0r carries its own two roundings into the same term). Then
    ''' <see cref="InfiniteMarginLine"/>.</summary>
    Friend Const MarginLine As String = "z = z - p.mu;"

    ''' <summary>appZRef's return, THE PLANE WITH AN INFINITE MARGIN IS THE TRIVIAL LOWER BOUND (veredicto F0 r2 adenda 17 rev-f59): the computed plane minus its
    ''' margin mu is, by the margin's construction (appFloatMargin), a lower bound of the exact reference; with mu = +inf (appFloatMargin's 1 / cos psi^2 overflows
    ''' below cos psi = 2^-64) that bound is -inf: the plane asserts nothing and occludes nothing - the case of the definition, not a clamp. Without it the
    ''' plane's own term may be +inf as well (t N / c overflowed) and z = +inf - inf = NaN, which appLit took as shadow. With mu finite z is finite or +-inf,
    ''' never NaN (<see cref="PlaneAtColumnLine"/>: the numerator first); with mu infinite the result no longer depends on z. isinf: GLSL 4.60 8.3; -inf
    ''' written as -(the bits 0x7F800000, +inf; IEEE 754 binary32): GLSL has no infinity literal. ParityGate app-shadow-law [grazing] evaluates this very
    ''' line in binary32 after <see cref="PlaneAtColumnLine"/>.</summary>
    Friend Const InfiniteMarginLine As String = "return isinf(p.mu) ? -uintBitsToFloat(0x7F800000u) : z;"

    ''' <summary>The first statement of the kernel's per-axis weight (appKernelWeight, kernel C of adenda 15 rev-f50): the mutant vis-kernel-tent-a puts
    ''' kernel A back after it.</summary>
    Private Const KernelFirstLine As String = "float ax = abs(x);"

    ''' <summary>The unit of the visibility target the debug view reads (PreviewControl.DrawShadowVisibilityView binds it, the fragment declares it).</summary>
    Friend Const VisibilityViewUnit As Integer = 0

    ''' <summary>The back light's hatch of the combined view (<see cref="Fragment_ShadowVisibilityView"/>): one diagonal line of <see cref="HatchWidthGlsl"/> pixels
    ''' every <see cref="HatchPeriodGlsl"/> - a drawing choice of the debug view (UI), written once as text.</summary>
    Friend Const HatchPeriodGlsl As String = "6"
    Friend Const HatchWidthGlsl As String = "2"

    ''' <summary>THE DEBUG VIEW OF THE SHADOW VISIBILITY (shadows v3 §10.6; user decisions 26-nov (6), 29-nov ~11:20 and ~11:35): one full-screen draw at the end of
    ''' the frame, over the presented image, of the frame's visibility target (ShadowVisibilityTarget: RGBA16, channel k = 1 - Darkness (1 - V_k) of rig light k,
    ''' ShadowMapMath.LuzDelRig's order; "what the material receives"), no post, no tonemap:
    ''' <list type="bullet">
    ''' <item>uChannel 0..3 (key, left fill, right fill, back): grey = round(v 255) / 255 of that channel as stored (an RGBA8 target keeps it exactly: GL 4.6
    ''' 2.3.5.2, the conversion of k / 255).</item>
    ''' <item>uChannel 4 (all four): red = key, green = left fill, blue = right fill, each round(v 255) / 255; the back light as a grey diagonal hatch on top -
    ''' the pixels with (x + y) mod <see cref="HatchPeriodGlsl"/> &lt; <see cref="HatchWidthGlsl"/> mixed toward mid grey by 1 - V_back, so the hatch shows where the
    ''' back light is in shadow and how much, and no colour is confused.</item>
    ''' </list>
    ''' The rows: the target is in the frame's D3D rows (written in the D3D-order stage, never turned); the presented image is in GL rows after the stage
    ''' (PreviewControl.EndD3dRowsStage): uRowsFlip reads row H - 1 - y. Without a target this frame the view is white (uHasTarget: nothing cast, the cleared 1).</summary>
    Friend Const Fragment_ShadowVisibilityView As String = "#version 430
// APP (shadows v3 design section 10.6): THE DEBUG VIEW OF THE SHADOW VISIBILITY TARGET, over the presented image at the end of the frame.
layout(binding = 0) uniform sampler2D uVisibility;  // the frame's visibility target, channel k = rig light k (key, fill left, fill right, back), D3D rows
uniform int uChannel;       // 0..3: one light as grey; 4: key / fill left / fill right as RGB and the back light as a grey hatch
uniform bool uHasTarget;    // false: no target this frame, the view is white
uniform bool uRowsFlip;     // the presented image is in GL rows, the target in D3D rows
layout(location = 0) out vec4 oColor;
float appViewByte(float v)
{
    return floor(clamp(v, 0.0, 1.0) * 255.0 + 0.5) / 255.0;
}
void main()
{
    ivec2 p = ivec2(gl_FragCoord.xy);
    vec4 v = vec4(1.0);
    if (uHasTarget)
    {
        ivec2 sz = textureSize(uVisibility, 0);
        ivec2 q = uRowsFlip ? ivec2(p.x, sz.y - 1 - p.y) : p;
        v = texelFetch(uVisibility, q, 0);
    }
    if (uChannel < 4)
    {
        float g = appViewByte(v[uChannel]);
        oColor = vec4(g, g, g, 1.0);
        return;
    }
    vec3 c = vec3(appViewByte(v.x), appViewByte(v.y), appViewByte(v.z));
    bool hatch = ((p.x + p.y) % " & HatchPeriodGlsl & ") < " & HatchWidthGlsl & ";
    if (hatch) c = mix(c, vec3(0.5), 1.0 - clamp(v.w, 0.0, 1.0));
    oColor = vec4(c, 1.0);
}
"

    ''' <summary>THE GROUND RECEIVER (shadows v3 §4.6 "Receptor": the multiplicative quad of the ground catcher, the same reading law as the visibility pass -
    ''' <see cref="VisibilityFilterGlsl"/>, the same r_w, Darkness and Bias - with the receiver's surface EXACT: the floor's plane, normal +Z, curvature 0).
    ''' <list type="bullet">
    ''' <item>P relative to the frame's eye (E-F0-4): the quad's point gRel = (centre - eye) + corner x half, the centre minus the eye taken in double on the CPU
    ''' and rounded once (PreviewModel.DrawGroundReceiver); its z is the uniform's (FloorOffset - eye.z, the same float on every fragment: the plane, not an
    ''' interpolated value). n_f = n_s = +Z (the plane faces the camera: the quad is culled from below).</item>
    ''' <item>The margin (both formats, adenda 16 rev-f57): appDeltaPos = gamma_1 |P.z|. The margin's term (2)
    ''' (<see cref="FloatMarginSelfOpsGlsl"/>: |delta z_ref| = |n . delta P| / (R_z n . Az)) reads the error of P along n only - a move of P inside its
    ''' own plane moves no reference -, and n . P = P.z is the double FloorOffset - eye.z rounded once to binary32: |delta| &lt;= u |P.z| &lt;= gamma_1 |P.z|
    ''' (Higham 2002 2.2). The rest of the margin is the filter's, term by term.</item>
    ''' <item>Per light k with a ground layer this frame (uLayer[k] &gt;= 0: a light above the horizon whose footprint meets the floor, RenderShadowPass),
    ''' the light's contribution to a +Z plane (uGroundContrib[k], PreviewModel.SubirAporteDelSuelo) is lost by Darkness (1 - V_k): the per-light
    ''' composition of the lit passes, for one fixed normal.</item>
    ''' <item>Its edge: the quad's own fade (GROUND_FADE_START, ShadowMapMath.GroundFadeStart: the footprint is 1 / GroundQuadMargin of the quad, so it is
    ''' inert where the shadow is) times the declared floor's edge (Floor_Shader_Class.FloorEdgeFadeGlsl, the floor's own law): what falls outside the floor
    ''' square has no ground to show on (v3 §4.6), with the floor drawn or not.</item>
    ''' </list></summary>
    Friend ReadOnly Fragment_GroundShadow As String = "#version 430
// APP (shadows v3, 4.6): THE GROUND RECEIVER, the visibility filter of the frame (law E2rwS) on the floor's plane.
" & VisibilityFilterGlsl & "
in vec3 gRel;                  // the quad's point relative to the frame's eye (its z replaced by uGroundEyeZ)
in vec3 gWorldPos;             // the quad's point in the world (the floor's edge)
in vec2 gLocal;                // the quad's local coordinate, [-1, 1] per axis
uniform float uGroundEyeZ;     // FloorOffset - eye.z, in double and rounded once: the plane's P.z
uniform float uFloorHalfSize;  // the declared floor's half side (FloorRenderer.DeclaredHalfSize)
// What reaches a +Z plane, per channel, in LINEAR radiance, from the live rig (PreviewModel.SubirAporteDelSuelo): everything (ambient sky + every light)
// and what rig light k puts on it.
uniform vec3 uGroundTotal;
uniform vec3 uGroundContrib[4];
// true: the HDR target of the game's post: the ratio multiplies the scene (attachment 0) in the scene's own values, the coverage is left (attachment 1, times 1)
// and the DISPLAY-space factor multiplies the background-shadow target (attachment 2). false: display target, the display-space factor multiplies it.
uniform bool bHdrTarget;
uniform bool bSceneInDisplay;  // the scene's values: Fallout 4's are linear (false), Skyrim SE's are display ones (true)
layout(location = 0) out vec4 fragColor;
layout(location = 1) out vec4 coverageOut;
layout(location = 2) out vec4 backgroundShadowOut;
layout(location = 6) out vec4 addedLightOut;   // SceneComposition's A: scaled as the scene
" & Floor_Shader_Class.FloorEdgeFadeGlsl & "
void main()
{
    // GROUND_FADE_START = ShadowMapMath.GroundFadeStart (1 / GroundQuadMargin), emitted from that constant -- gate ground-catcher.
    #define GROUND_FADE_START " & GroundShadowShaderSource.GroundFadeStartGlsl() & "
    float edge = (1.0 - smoothstep(GROUND_FADE_START, 1.0, max(abs(gLocal.x), abs(gLocal.y)))) * floorEdgeFade(gWorldPos.xy, uFloorHalfSize);
    if (edge <= 0.0)
        discard;
    vec3 P = vec3(gRel.xy, uGroundEyeZ);
    appDeltaPos = uGamma[1] * abs(P.z);
    vec3 up = vec3(0.0, 0.0, 1.0);
    vec3 lost = vec3(0.0);
    for (int k = 0; k < 4; k++)
    {
        if (uLayer[k] < 0)
            continue;
        lost += uGroundContrib[k] * (uDarkness * (1.0 - appLightVisibility(k, P, up, up)));
    }
    vec3 lin = clamp((uGroundTotal - lost) / max(uGroundTotal, vec3(1e-4)), 0.0, 1.0);
    // A CHANNEL WITH NO LIGHT AT ALL CANNOT BE SHADOWED: it stays at 1 (a fully dark rig would otherwise give (0 - 0) / 1e-4 = 0, a black ground).
    lin = mix(vec3(1.0), lin, step(vec3(1e-4), uGroundTotal));
    // ENCODED TO DISPLAY BEFORE LEAVING: the quad multiplies an encoded destination (the clear colour or the floor, neither through the tonemap). The preview's
    // own encode, the floor's, in both games: the same rig leaves the same factor.
    vec3 fac = pow(lin, vec3(" & Shader_Base_Class.EngineGammaEncodeGlsl & "));
    if (all(greaterThan(fac, vec3(0.998))))
        discard;
    if (bHdrTarget)
    {
        fragColor = vec4(mix(vec3(1.0), bSceneInDisplay ? fac : lin, edge), 1.0);
        coverageOut = vec4(1.0);
        addedLightOut = fragColor;
        backgroundShadowOut = vec4(mix(vec3(1.0), fac, edge), 1.0);
        return;
    }
    fragColor = vec4(mix(vec3(1.0), fac, edge), 1.0);
}
"

    ''' <summary>The size of the float map's uGamma array (gamma_0 .. gamma_63, AppShadowLaw.Gamma; uploaded by PreviewModel.DrawShadowVisibility): above the
    ''' largest k the margin reads (<see cref="FloatMarginSelfOpsGlsl"/>, 32). Written once as text (the pattern of FacetGradientLocationGlsl).</summary>
    Friend Const FloatMarginGammaCountGlsl As String = "64"
    Friend ReadOnly FloatMarginGammaCount As Integer = Integer.Parse(FloatMarginGammaCountGlsl, Globalization.CultureInfo.InvariantCulture)

    ''' <summary>THE MARGIN OF THE REFERENCE, DERIVED (adenda 11 rev-f39: "ulp(z_ref) + delta_pos |Az . ...| llevado a profundidad de luz (E-F0-4) + el error de
    ''' evaluar el plano (gamma_k sum |terms|)"; appFloatMargin, appReceiverDeltaPos), ONE LAW FOR BOTH FORMATS (veredicto F0 r2 adenda 16 rev-f57: D16's one
    ''' code is the format's quantization, not the error of evaluating the reference - where |z_c - z_ref| is below that error the rounding decides; the margin
    ''' takes those decisions to the lit side). z_ref = plane(c) - mu with mu, per pixel and light, in the comparison's unit (LightFrame.QUnit: codes for D16, R_z
    ''' for D32F, whose map compares z_c &gt;= z_ref in the window depth itself) (the inputs: P, n, Pq = P', cos psi_f, q_p, u_p, v_p, su, sv and
    ''' R = r' + 1, the support of kernel C (adenda 15 rev-f50), as the pass computed them - su = t nx / c and sv = t ny / c computed for the margin alone,
    ''' two roundings of a first-order term, second order; d = r_w sin psi_f, sin psi_f = |n x Az|):
    ''' <list type="number">
    ''' <item>THE REPRESENTATION, the step of the stored value at the largest |z_ref| the read rectangle reaches, Zbar = max(|q_p| + (|su| + |sv|)(R + 1), |q0| + rho)
    ''' + mu' (SL3's lifted value q0 - rho is at most |q0| + rho in magnitude; the max exact; |c - u_p| &lt;= R + 1 over
    ''' the columns read: i0 = ceil(u_p - R - 1/2), the last column i0 + ((i1 - i0) | 1) &lt;= u_p + R + 1/2, its centre + 1/2): ulp(x) = 2^(e - 23) for x in
    ''' [2^e, 2^(e+1)) (binary32, 23 fraction bits; GL 4.6 14.6.5's r = 2^(e - n)). It covers the stored value's rounding (GL 4.6 13.8.1: z_w stored as a float)
    ''' in either direction (GLSL 4.60 4.7.1: the rounding mode "must not affect the result by more than 1 ULP"). A D16 map stores codes (GL 4.6 2.3.5.2: the
    ''' conversion to fixed point): its grid's step is one code (LightFrame.StoredStep, uMapStep), above binary32's ulp at any Zbar below 2^24 codes; the step is
    ''' the coarser of the two, max(ulp(Zbar), uMapStep) - one of its arguments, exact (no rounding: S below is unchanged) -, and for D32F (uMapStep = 0) ulp(Zbar)
    ''' bit for bit.</item>
    ''' <item>THE RECEIVER'S POSITION (E-F0-4), delta_pos = Delta d / cos r + gamma_10 sqrt(3) z_v (1 + |x| tanH + |y| tanV), gamma_11 for d &lt; 1/2, Delta d =
    ''' one code of the frame's D24 depth in view distance, z_v^2 / B (AppShadowLaw.FrameDepthCode), / cos r = |dir|. CARRIED TO THE REFERENCE: z_ref(c) =
    ''' Q(P') + su (c_x - U(P')) + sv (c_y - V(P')), Q = (WNear - Az . p) / R_z, U = Ax . p / T, su = (T / R_z)(n . Ax) / (n . Az): dz_ref / dP = -(1 / (R_z
    ''' n . Az)) [(n . Az) Az + (n . Ax) Ax + (n . Ay) Ay] = -n / (R_z n . Az) (the basis orthonormal), so |delta z_ref| = |n . delta P| / (R_z n . Az) &lt;=
    ''' delta_pos ||n|| / (R_z cos psi_f) - a move of P along its own plane moves no reference (the plane is the same plane); ||n|| &lt;= 1 + gamma_7 (normalize:
    ''' a dot of three, inversesqrt 2 ULP, one product).</item>
    ''' <item>THE OFFSET d = r_w length(cross(n, Az)): the cross product's components n_j a_k - n_k a_j, gamma_2 (|n_j a_k| + |n_k a_j|) each, so ||delta c|| &lt;=
    ''' gamma_2 C, C = sum over j != i of |n_j| |Az_i| (summed term by term: no cancellation); length relative gamma_11 (the dot's gamma_3 halved by the root:
    ''' 2; sqrt "inherited from 1.0 / inversesqrt()": 2 ULP + 2.5 ULP = 9 u) and the product by r_w: |delta d| &lt;= r_w (gamma_12 sin psi_f + gamma_2 C). d
    ''' moves P' along n: |delta z_ref| = |delta d| / (R_z cos psi_f).</item>
    ''' <item>P' = P + d n ROUNDED, per component a product and a sum: |delta P'_i| &lt;= gamma_2 (|P_i| + d |n_i|); carried as in (2): gamma_2 sum |n_i| (|P_i| +
    ''' d |n_i|) / (R_z cos psi_f).</item>
    ''' <item>THE ROWS (Higham 2002 3.1, (3.5): |fl(x^T y) - x^T y| &lt;= gamma_n |x|^T |y|), q_p = row_Q . P' + w_Q, a dot of three plus the constant: gamma_4
    ''' (sum |row_Q,i P'_i| + |w_Q|); u_p and v_p the same, through the slopes: |su| gamma_4 (...U...) + |sv| gamma_4 (...V...).</item>
    ''' <item>THE SLOPES su = (T / R_z)(n . Ax) / cos psi_f (T / R_z a power of 2: exact): n . Ax and cos psi_f = n . Az each gamma_4 (three products, two adds,
    ''' the axis rounded once from double), the division 2.5 ULP (GLSL 4.60 4.7.1, 5 u): |delta su| &lt;= (T / (R_z cos psi_f)) gamma_4 (sum |n_i| |Ax_i| +
    ''' |n . Ax| sum |n_i| |Az_i| / cos psi_f) + gamma_5 |su| (sv with Ay); times |c - u_p| &lt;= R + 1. The pass divides once per column, the numerator first
    ''' (rev-f55, PlaneAtColumnLine): t (Delta u nx + Delta v ny) / c - the same exact function of the inputs, so the inputs' part is the same, and its one
    ''' division's 2.5 ULP on |t N / c| &lt;= (|su| + |sv|)(R + 1) is the gamma_5 (|su| + |sv|)(R + 1) above.</item>
    ''' <item>THE PLANE AT THE COLUMN (appZRef, precise, <see cref="PlaneAtColumnLine"/>: qp + t ((cx - up) nx + (cy - vp) ny) / c - mu; t a power of 2: exact):
    ''' the numerator a subtraction, a product and a sum per term (3), q_p through two adds (2): within gamma_3 |q_p| + gamma_5 (|su| + |sv|)(R + 1), the bound
    ''' this term carried for the form before rev-f55 (q_p through three adds, each slope term a subtraction, a product and at most three adds), kept. AND SL3's
    ''' CAP (adenda 19; adenda 20 §4): q0r = q0 - rho, rho = r uTexelInCodes. The product is EXACT: uTexelInCodes = T / QUnit is a power of 2 by construction
    ''' (AppShadowLaw.Fit: T = 2^K, QUnit = 2^M for D16 or 2^(Bits + M) for D32F; ParityGate app-shadow-law [texel-codes] checks it on every frame). The
    ''' two roundings are r = a + 1 (one, at most u rho once multiplied) and the subtraction (at most u |q0 - rho|), precise (GLSL 4.60 4.7.1): against the law
    ''' rho = (a + 1) uTexelInCodes in double, |delta| &lt;= u rho + u |q0 - rho| &lt;= gamma_2 (|q0| + rho), the pass's lift; the max that takes it is exact (q0's own error is the rows' at P, inside (2), (3) and (5):
    ''' <see cref="RefLiftLine"/>).</item>
    ''' </list>
    ''' mu' = (1) + [(2) + (3) + (4)] / (R_z cos psi_f) + (5) + (6) + (7), to first order (the products of two errors, O(u^2), out: Higham's practice). THE
    ''' BOUND'S OWN EVALUATION (every term non negative, precise in the pass: no reassociation, no contraction; a product by a power of 2 - 1 / R_z, T / R_z -
    ''' exact): its deepest rounding path is delta_pos's length(dir) - length (11), the product (1), the sum with delta_pos's second term (1), the two sums of
    ''' len (2), the product by (1 + gamma_7) (1), by 1 / cos psi_f (1 + 5: the reciprocal 2.5 ULP), the five sums of e (5: SL3's gamma_2 lift is the fifth,
    ''' adenda 19), + ulp (1) = 28 - then mu = mu' (1 + gamma_S) with the factor's own two roundings (gamma_S rounded from double, 1 + gamma_S) and the product
    ''' (3), and one more for the subtraction of mu in appZRef (z_ref's own rounding of mu, 1): S = 28 + 3 + 1 = 32, so the computed mu is at least the exact
    ''' mu' / (1 - u) to first order. Zbar is raised by the same factor before its exponent is read (its path: e's 27 + 1 sum), so its binade is never below
    ''' the exact one.
    ''' <para>OUTSIDE THIS MARGIN (rev-f39 names these three terms only; measured with the PNG and counted, not added here): the emitter's vertex-stage error
    ''' (E-F0-2's cota of emitter-eye-same, gamma_mE sum |terms|), the receiver's vertex-stage error and e_lt (E-F0-4's eps_vs, e_lt), and the facet normal's
    ''' error from the gradient (v3 §6.3 e_n). With D16 the margin is at least one code (~2e-3 u on a body), which covers them; with D32F it is two orders
    ''' smaller.</para></summary>
    Friend Const FloatMarginSelfOpsGlsl As String = "32"

    ''' <summary>S of the margin (<see cref="FloatMarginSelfOpsGlsl"/>) as a number: the shadow trace writes it (its reader re-derives the margin with it).</summary>
    Friend ReadOnly FloatMarginSelfOps As Integer = Integer.Parse(FloatMarginSelfOpsGlsl, Globalization.CultureInfo.InvariantCulture)

    ''' <summary>DEBUG / GATE (adenda 11 rev-f37; ShadowGate --gate-mutant, CierreEnLoteNpcGate --lib-mutant): <paramref name="text"/> - the visibility pass,
    ''' <see cref="Fragment_ShadowVisibility"/> - under rev-f37's control e2rws-attached-facet (R-T1's mutant), unchanged
    ''' otherwise. The text ShadowVisibility_Shader_Class.Spec compiles, listed as APP-SHADOW-VISIBILITY-FRAGMENT-SPEC in FaceTintCompositor.AllShaderSources (the
    ''' pattern of Shader_Class_EditView.GateSseAlphaTestMutants).</summary>
    Friend Function GateFragmentShadowVisibilityMutants(text As String) As String
#If DEBUG Then
        Dim t = GateVisibilityMutantsOnly(text)
        Return If(GateTexelProbe, GateTexelProbeText(t), t)
#Else
        Return text
#End If
    End Function

#If DEBUG Then
    ''' <summary>GATE ONLY (veredicto F0 r2 adenda 20 point 3, rev-f62): THE TEXEL PROBE of the visibility pass - set before any program is built (ShadowGate
    ''' --texel-probe x,y), the pass's text writes, for the one pixel <see cref="GateTexelProbePixel"/> (gl_FragCoord in the frame's D3D rows), every texel its
    ''' kernel reads into the SSBO <see cref="GateTexelProbeBinding"/>: (cx, cy, z_c as gathered, z_ref of the envelope), (w, lit, mu_s, mu_f or -1 without the
    ''' facet's plane), (Pi_s's z_ref, Pi_f's or 0, the light k, Pi_s's q_p) and, in the header, the window depth the pass read (gatePad0, its bits) - the same expressions the pass evaluates, so a comparison with the law (m_traza.nucleo)
    ''' goes texel by texel. Render.DrawShadowVisibility binds the buffer; GateWriteShadowTrace writes it (_trace_probe.f32.gz). Release has neither.</summary>
    Friend GateTexelProbe As Boolean = False
    ''' <summary>The probe's harness declaration (Gl43.GateHarnessText): ShadowGate's [gl43-glsl-coverage] takes a run whose visibility program carries it as
    ''' a DIAGNOSTIC run when the operator asked for the probe (--texel-probe), and as red otherwise (the probe leaked into an ordinary run: the mutant
    ''' texel-probe-leak, adenda 21 point 4).</summary>
    Friend Const GateTexelProbeSite As String = "shadows v3 rev-f62 texel probe"
    Friend GateTexelProbePixel As (X As Integer, Y As Integer) = (-1, -1)
    Friend Const GateTexelProbeBinding As Integer = 21
    ''' <summary>The probe's capacity in texels (three vec4 each): above the most a pixel reads, four lights of the cap's support ((n_cap + 2)^2 gathers of 2 x 2).</summary>
    Friend Const GateTexelProbeTexels As Integer = 4096

    ''' <summary>The probe's anchor in the pass's text (a GLSL line: FaceTintCompositor.AllShaderSources lists it as APP-SHADOW-GATE-PROBE-DECL, so glsl-ascii
    ''' sweeps it; veredicto F0 r2 adenda 23 §2).</summary>
    Friend Const GateProbeDeclAnchor As String = "layout(location = 0) out vec4 oVisibility;"
    Private Const GateProbeTexelAnchor As String = "    bool lit = appLit(zc, appZRefEnvelope(cx, cy, ps, pf, facet));"
    Private Const GateProbeLightAnchor As String = "if (uLayer[k] >= 0) v[k] = 1.0 - uDarkness"
    Private Const GateProbeDepthAnchor As String = "    float d = texelFetch(uSceneDepth, ip, 0).r;"

    ''' <summary>GATE ONLY: <paramref name="text"/> with the texel probe (<see cref="GateTexelProbe"/>), declared as the harness's own text.</summary>
    Private Function GateTexelProbeText(text As String) As String
        For Each a In {GateProbeDeclAnchor, GateProbeTexelAnchor, GateProbeLightAnchor, GateProbeDepthAnchor}
            Dim i0 = text.IndexOf(a, StringComparison.Ordinal)
            If i0 < 0 OrElse i0 <> text.LastIndexOf(a, StringComparison.Ordinal) Then Throw New InvalidOperationException("texel probe: the visibility pass no longer has once: " & a)
        Next
        Dim n = GateTexelProbeTexels.ToString(Globalization.CultureInfo.InvariantCulture)
        Dim t = text.Replace(GateProbeDeclAnchor, GateProbeDeclAnchor & "
layout(std430, binding = " & GateTexelProbeBinding.ToString(Globalization.CultureInfo.InvariantCulture) & ") buffer GateTexelProbeBuffer { uint gateN; uint gatePad0; uint gatePad1; uint gatePad2; vec4 gateRec[]; };
uniform ivec2 uGateProbePixel;
int gateLight;")
        t = t.Replace(GateProbeTexelAnchor, "    float gateZr = appZRefEnvelope(cx, cy, ps, pf, facet);
    bool lit = appLit(zc, gateZr);
    if (ivec2(gl_FragCoord.xy) == uGateProbePixel)
    {
        uint gi = atomicAdd(gateN, 1u);
        if (gi < " & n & "u)
        {
            gateRec[3u * gi] = vec4(cx, cy, zc, gateZr);
            gateRec[3u * gi + 1u] = vec4(w, lit ? 1.0 : 0.0, ps.mu, facet ? pf.mu : -1.0);
            gateRec[3u * gi + 2u] = vec4(appZRef(cx, cy, ps), facet ? appZRef(cx, cy, pf) : 0.0, float(gateLight), ps.qp);
        }
    }")
        t = t.Replace(GateProbeLightAnchor, "gateLight = k; " & GateProbeLightAnchor)
        ' the header: the window depth the pass read at the probed pixel (its bits), the receiver's first input
        t = t.Replace(GateProbeDepthAnchor, GateProbeDepthAnchor & " if (ip == uGateProbePixel) gatePad0 = floatBitsToUint(d);")
        Return Gl43.GateHarnessText(GateTexelProbeSite, t)
    End Function

    ''' <summary>The pass's line of its pixel, once in <see cref="Fragment_ShadowVisibility"/> (<see cref="GateDepthAsPassFragment"/> takes it);
    ''' FaceTintCompositor.AllShaderSources lists it as APP-SHADOW-GATE-DEPTH-PIXEL (glsl-ascii, veredicto F0 r2 adenda 23 §2).</summary>
    Friend Const GateDepthPixelLine As String = "    ivec2 ip = ivec2(gl_FragCoord.xy);"

    ''' <summary>GATE ONLY (veredicto F0 r2 adenda 21 point 2, rev-f62): THE FRAME'S DEPTH AS THE VISIBILITY PASS READS IT - a full-screen fragment made of
    ''' the pass's own lines (its declaration of uSceneDepth, its pixel <see cref="GateDepthPixelLine"/> and its read <see cref="GateProbeDepthAnchor"/>, each
    ''' once in <see cref="Fragment_ShadowVisibility"/>) that writes the bits of the value read (floatBitsToUint) into an R32UI target
    ''' (ShadowVisibilityTarget.GateReadDepthAsPass: the same texture on the same unit through the pass's sampler). The shadow trace stores that float as
    ''' it is (PreviewModel.GateWriteShadowTrace) and its reader models no conversion of the driver. Declared as the harness's own text.</summary>
    Friend Function GateDepthAsPassFragment() As String
        ' F7h: the pass's text joins literals with CRLF (this file) and LF line breaks - its lines are taken with either break (the anchors are whole lines;
        ' rev-f63: Gl43.Lf, the one seat of that normalisation)
        Dim lineas = Gl43.Lf(Fragment_ShadowVisibility).Split(ChrW(10))
        Dim decl = lineas.Where(Function(l) l.Contains("uniform sampler2D uSceneDepth;")).ToList()
        If decl.Count <> 1 Then Throw New InvalidOperationException("depth as the pass reads it: the visibility pass no longer declares uSceneDepth once")
        For Each a In {GateDepthPixelLine, GateProbeDepthAnchor}
            If lineas.Count(Function(l) l = a) <> 1 Then Throw New InvalidOperationException("depth as the pass reads it: the visibility pass no longer has once: " & a)
        Next
        Return Gl43.GateHarnessText("shadows v3 rev-f62 depth as the pass reads it", "#version 430" & ChrW(10) & decl(0) & ChrW(10) &
            "layout(location = 0) out uint oDepthBits;" & ChrW(10) & "void main()" & ChrW(10) & "{" & ChrW(10) & GateDepthPixelLine & ChrW(10) &
            GateProbeDepthAnchor & ChrW(10) & "    oDepthBits = floatBitsToUint(d);" & ChrW(10) & "}" & ChrW(10))
    End Function

    ''' <summary>The mutants of <see cref="GateFragmentShadowVisibilityMutants"/> (each returns its text; none: the text).</summary>
    Private Function GateVisibilityMutantsOnly(text As String) As String
        ' rev-f37's controls of the instrument: rev-f17 back (the attached shadow by the facet as well), and the envelope without the facet's plane (Pi_s only)
        If Fo4GBufferConstants.GateMutantOn("e2rws-attached-facet") Then Return text.Replace(FacetInEnvelopeLine, "if (cosf <= 0.0) return 0.0; " & FacetInEnvelopeLine)
        ' adenda 15 rev-f50, vis-kernel-tent-a (--shadow-knobs' one mutant, F5e): the weight of kernel A back - the tent of r_t,ef = sqrt(r'^2 + 1) at the
        ' texel's centre - inside the support of C (r' + 1 >= r_t,ef): the GPU against the law of C must fail, and its frames are the sheets' "A before"
        If Fo4GBufferConstants.GateMutantOn("vis-kernel-tent-a") Then
            Dim i0 = text.IndexOf(KernelFirstLine, StringComparison.Ordinal)
            If i0 < 0 OrElse i0 <> text.LastIndexOf(KernelFirstLine, StringComparison.Ordinal) Then Throw New InvalidOperationException("vis-kernel-tent-a: the kernel's weight no longer has its first line once")
            Return text.Replace(KernelFirstLine, KernelFirstLine & " return max(0.0, 1.0 - ax / sqrt(a * a + 1.0));")
        End If
        ' adenda 18 rev-f60, ref-lift-descending (p1's filaments, F6c): SL2's lift out - the reference of E2rwS of before on both sides
        If Fo4GBufferConstants.GateMutantOn("ref-lift-descending") Then Return GateLineOnce(text, RefLiftLine, "", "ref-lift-descending")
        ' adenda 19, ref-lift-rho-zero (R-T2's mutant, F6d): the cap at P itself (F6c's SL2) - folds and layers just in front of P darken
        If Fo4GBufferConstants.GateMutantOn("ref-lift-rho-zero") Then Return GateLineOnce(text, RefLiftLine, RefLiftRhoZeroLine, "ref-lift-rho-zero")
        ' shadows v3 §11.9 vis-channel-shift (--shadow-consumers' one mutant, F5d): light k written into the channel of light k + 1
        If Fo4GBufferConstants.GateMutantOn("vis-channel-shift") Then
            Const canal As String = "if (uLayer[k] >= 0) v[k] = 1.0 - uDarkness"
            Dim i0 = text.IndexOf(canal, StringComparison.Ordinal)
            If i0 < 0 OrElse i0 <> text.LastIndexOf(canal, StringComparison.Ordinal) Then Throw New InvalidOperationException("vis-channel-shift: the visibility pass no longer has its channel write once")
            Return text.Replace(canal, "if (uLayer[k] >= 0) v[(k + 1) & 3] = 1.0 - uDarkness")
        End If
        Return text
    End Function

    ''' <summary>GATE ONLY: <paramref name="text"/> with its one <paramref name="line"/> replaced (a mutant of <see cref="GateFragmentShadowVisibilityMutants"/>);
    ''' throws when the line is not there once.</summary>
    Private Function GateLineOnce(text As String, line As String, replacement As String, mutant As String) As String
        Dim i0 = text.IndexOf(line, StringComparison.Ordinal)
        If i0 < 0 OrElse i0 <> text.LastIndexOf(line, StringComparison.Ordinal) Then Throw New InvalidOperationException(mutant & ": the visibility pass no longer has its line once: " & line)
        Return text.Replace(line, replacement)
    End Function
#End If

End Module

''' <summary>THE APP'S SKIN IN GLSL. The skinned-normal law is ONE text, NormalLawGlsl (user decisions D2 and revisor-22, 12-oct-2026), the
''' line-by-line transcription of the VB law FastSkin.MatrizDeNormales / EsDegenerada / Rotar: cofactors / determinant, identity when degenerate (three guards,
''' EpsDetRel), zero-length vector kept. It names its operators (appMul, appAdd, appSub, appSum3, appDiv, appSqrt, appMatVec) and its two constants, and the
''' text before it says what they are:
'''  * GpuOperatorsGlsl - the GPU's own (Glsl = the two): the transcribed engine VS, the shadow normal of the engine feet and Skyrim SE's translucent decals' base (the
'''    effects' surface foot; Shader_Class_SSE.Vertex_SseDecalBase);
'''  * AppIeeeGlsl - the CPU's, bit by bit: the edit views (pre-S7 T3, C4: their GPU skin and their CPU skin are one arithmetic).
''' ASCII, no double quotes (VB Const Strings).</summary>
Friend Module AppSkinLaw
    ''' <summary>THE LAW'S OPERATORS ON THE GPU'S OWN ARITHMETIC (GLSL 4.60 4.7.1: + - * correctly rounded but free to fuse and reorder, a / b within 2.5
    ''' ULP): the readers of the skinned-normal law that are not the edit views (Glsl). They are MACROS, not functions: the law's expressions are then the plain
    ''' ones of those stages, so the compiler fuses and orders them as it does without the names (measured, a function around each operator changed the machine
    ''' code of the 3565 engine stages that hold the law). Each argument is read once.</summary>
    Friend Const GpuOperatorsGlsl As String = "
// The operators of the app's skin law on the GPU's own arithmetic.
#define APP_SKIN_THIRD (1.0 / 3.0)
#define APP_SKIN_EPS2 (0.00001 * 0.00001)   // FastSkin.EpsDetRel squared
#define appMul(a, b) ((a) * (b))
#define appAdd(a, b) ((a) + (b))
#define appSub(a, b) ((a) - (b))
#define appSum3(a, b, c) ((a) + (b) + (c))
#define appDiv(a, b) ((a) / (b))
#define appSqrt(x) sqrt(x)
#define appMatVec(e, v) ((e) * (v))
#define ftz(x) (x)                          // what the GPU does with a subnormal is its own
"

    ''' <summary>THE CPU'S SINGLE ARITHMETIC IN GLSL (pre-S7 T3, D1 / D3 / D8 / D9), the one under the edit views' skin (EditViewBlendGlsl, NormalLawGlsl,
    ''' EditViewSkinGlsl): every operator gives the bits of its x64 instruction under FTZ + DAZ (SkinArithScope, the arithmetic the view's CPU skin runs
    ''' with), a NaN as a NaN (GL fixes no payload, GLSL 4.60 4.7.1).
    ''' <para>+ - *: correctly rounded in GLSL; precise in each operator keeps them from fusing into an fma and from being reordered (4.9; precise does not
    ''' reach the functions a precise expression calls). / and sqrt: 2.5 ULP and inherited in GLSL, so their exact quotient, root and remainder are taken on
    ''' integers from the GPU's own estimate, whose error GLSL bounds (ieeeDiv, ieeeSqrt:
    ''' IEEE 754 binary32, round to nearest even; uint + - &lt;&lt; &gt;&gt; and comparisons are exact, 4.1.3).</para>
    ''' <para>SUBNORMALS, one rule for both sides: a subnormal input and a subnormal result are a zero of their sign. GL lets a GPU flush them and obliges
    ''' none to keep them, so it is the one rule every board can follow; ftz states it on every result, and whoever reads an input (a buffer, a vertex
    ''' attribute) flushes it before the first operator.</para>
    ''' <para>Measured (C:\RE-Tooling\docs\pre_s7\out\t3gl_ops.txt, 500,000 pairs; ShadowGate --edit-skin-twin): 0 differences in + - * / sqrt.</para></summary>
    Friend Const AppIeeeGlsl As String = "
// THE CPU'S SINGLE ARITHMETIC: IEEE 754 binary32, round to nearest even, subnormals flushed to a signed zero (input and result). The operands
// of every app* operator are flushed already (ftz where a buffer or an attribute is read); every result leaves flushed.
const float APP_SKIN_THIRD = uintBitsToFloat(0x3EAAAAABu);    // 1F / 3F
const float APP_SKIN_EPS2 = uintBitsToFloat(0x2EDBE6FEu);     // FastSkin.EpsDetRel * FastSkin.EpsDetRel
// It runs hundreds of times a vertex: one comparison and one masked instruction. A NaN is not under the least normal number: it stays.
float ftz(float x) { if (abs(x) < uintBitsToFloat(0x00800000u)) x = uintBitsToFloat(floatBitsToUint(x) & 0x80000000u); return x; }
vec3 ftz(vec3 v) { return vec3(ftz(v.x), ftz(v.y), ftz(v.z)); }
// divss
float ieeeDiv(float a, float b)
{
    uint ua = floatBitsToUint(a), ub = floatBitsToUint(b), sgn = (ua ^ ub) & 0x80000000u;
    uint aa = ua & 0x7FFFFFFFu, ab = ub & 0x7FFFFFFFu, bits;
    if (aa - 0x00800000u >= 0x7F000000u || ab - 0x00800000u >= 0x7F000000u)          // an operand that is a zero, an infinity or a NaN
    {
        if (aa > 0x7F800000u || ab > 0x7F800000u || aa == ab) bits = 0xFFC00000u;    // NaN; 0 / 0; inf / inf
        else bits = (aa == 0x7F800000u || ab == 0u) ? (sgn | 0x7F800000u) : sgn;
    }
    else
    {
        // The significands, integers with their leading one at bit 23, and the exponent of a quotient in [1, 2).
        uint ma = (aa & 0x7FFFFFu) | 0x800000u, mb = (ab & 0x7FFFFFu) | 0x800000u, up = uint(ma < mb);
        int e = int(aa >> 23u) - int(ab >> 23u) + 127 - int(up);
        ma <<= up;
        // q = floor(ma * 2^24 / mb), in [2^24, 2^25), and its remainder r. The float quotient is a reciprocal (2.5 ULP) and a product (0.5; GLSL 4.60 4.7.1),
        // so its q is within 12 of it and ma * 2^24 - q * mb fits an int (32-bit wrapping arithmetic is exact on it); k takes q to within 1, and the two
        // steps after it (one more, one less, by the sign of what is left) to it.
        precise float inv = 1.0 / float(mb);
        uint q = uint(float(ma) * inv * 16777216.0);
        int d = int(mb), r = int((ma << 24u) - q * mb), k = int(floor(float(r) * inv));
        q += uint(k); r -= k * d;
        int s = r >> 31; r += d & s; q += uint(s);
        s = (d - 1 - r) >> 31; r -= d & s; q -= uint(s);
        // To nearest even: 24 bits and the round bit in q. The rounding carries to no 25th bit (the largest quotient of two significands is 2 - 2^-23,
        // exact), so a result under 2^-126 is one whose rounded value is, the divss rule of FTZ; past the largest exponent, infinity.
        int u = (min(e, 255) - 1) * 0x800000 + int((q + (uint(r != 0) | ((q >> 1u) & 1u))) >> 1u);
        bits = sgn | uint(min(u, 0x7F800000) & ~((u - 0x00800000) >> 31));
    }
    return uintBitsToFloat(bits);
}
// sqrtss
float ieeeSqrt(float x)
{
    uint bits = floatBitsToUint(x);
    if (bits - 0x00800000u >= 0x7F000000u)                                    // +-0 and inf stay; a negative or a NaN: NaN
    {
        if ((bits & 0x7FFFFFFFu) != 0u && bits != 0x7F800000u) bits = 0xFFC00000u;
    }
    else
    {
        int E = int(bits >> 23u) + 127;                                       // the unbiased exponent + 254: x = m * 2^(E - 254 - 23)
        uint m = ((bits & 0x7FFFFFu) | 0x800000u) << uint(E & 1);             // an even exponent
        // q = floor(sqrt(m * 2^25)), in [2^24, 2^25), and its remainder r = m * 2^25 - q * q. 2 m * inversesqrt(2 m) * 2^12 is that root, inversesqrt
        // within 2 ULP and a product within 0.5 (GLSL 4.60 4.7.1), so its q is within 12 of it and r fits an int (32-bit wrapping arithmetic is exact on
        // it); k takes q to within 1, and the two steps after it to it.
        float m2 = float(m) * 2.0;
        precise float y = inversesqrt(m2);
        uint q = uint(m2 * y * 4096.0);
        int r = int((m << 25u) - q * q), k = int(floor(float(r) * y * (1.0 / 8192.0)));
        r -= k * (2 * int(q) + k); q += uint(k);
        int s = r >> 31; q += uint(s); r += (2 * int(q) + 1) & s;
        s = (2 * int(q) - r) >> 31; r -= (2 * int(q) + 1) & s; q -= uint(s);
        // to nearest even; a carry goes to the exponent, and the root of a normal number is a normal number
        bits = (uint(E >> 1) - 1u) * 0x800000u + ((q + (uint(r != 0) | ((q >> 1u) & 1u))) >> 1u);
    }
    return uintBitsToFloat(bits);
}
float appMul(float a, float b) { precise float r = a * b; return ftz(r); }
float appAdd(float a, float b) { precise float r = a + b; return ftz(r); }
float appSub(float a, float b) { precise float r = a - b; return ftz(r); }
float appSum3(float a, float b, float c) { return appAdd(appAdd(a, b), c); }
float appDiv(float a, float b) { return ieeeDiv(a, b); }
float appSqrt(float x) { return ieeeSqrt(x); }
vec3 appMul(vec3 a, float s) { precise vec3 r = a * s; return ftz(r); }
vec3 appAdd(vec3 a, vec3 b) { precise vec3 r = a + b; return ftz(r); }
// FastSkin.Rotar's sums: each component (v.x * e1i + v.y * e2i) + v.z * e3i (column c of e = row c of the CPU's matrix).
vec3 appMatVec(mat3 e, vec3 v) { return appAdd(appAdd(appMul(e[0], v.x), appMul(e[1], v.y)), appMul(e[2], v.z)); }
"

    ''' <summary>The skinned-normal law on the GPU's own arithmetic: the readers that are not the edit views (the module's summary).</summary>
    Friend Const Glsl As String = GpuOperatorsGlsl & NormalLawGlsl

    ''' <summary>THE SKINNED-NORMAL LAW, one text (the module's summary): the operators it names come from the text before it.</summary>
    Friend Const NormalLawGlsl As String = "
// APP SKIN LAW (FastSkin.UnVertice): N' = normalize(cofactor(M) / det * N), identity when degenerate. M given by ROWS r0, r1, r2
// (M * v = (dot(r0,v), dot(r1,v), dot(r2,v))); OpenTK m = transpose(M): mIJ = r(J-1)[I-1].
mat3 appSkinNormalMatrix(vec3 r0, vec3 r1, vec3 r2)
{
    float m11 = r0.x, m12 = r1.x, m13 = r2.x, m21 = r0.y, m22 = r1.y, m23 = r2.y, m31 = r0.z, m32 = r1.z, m33 = r2.z;
    float c11 = appSub(appMul(m22, m33), appMul(m23, m32)), c12 = appSub(appMul(m23, m31), appMul(m21, m33)), c13 = appSub(appMul(m21, m32), appMul(m22, m31));
    float det = appSum3(appMul(m11, c11), appMul(m12, c12), appMul(m13, c13));
    float c21 = appSub(appMul(m13, m32), appMul(m12, m33)), c22 = appSub(appMul(m11, m33), appMul(m13, m31)), c23 = appSub(appMul(m12, m31), appMul(m11, m32));
    float c31 = appSub(appMul(m12, m23), appMul(m13, m22)), c32 = appSub(appMul(m13, m21), appMul(m11, m23)), c33 = appSub(appMul(m11, m22), appMul(m12, m21));
    float r = appDiv(1.0, det);
    // the nine squares, added one by one in this order
    float f2 = appSum3(appSum3(appSum3(appSum3(appMul(m11, m11), appMul(m12, m12), appMul(m13, m13)), appMul(m21, m21), appMul(m22, m22)),
                               appMul(m23, m23), appMul(m31, m31)), appMul(m32, m32), appMul(m33, m33));
    float t = appMul(f2, APP_SKIN_THIRD);
    float q = appDiv(det, t);
    bool degenerate = !(t > 0.0) || !(abs(det) <= uintBitsToFloat(0x7F7FFFFFu)) || !(abs(r) <= uintBitsToFloat(0x7F7FFFFFu))
                      || (appMul(q, q) <= appMul(APP_SKIN_EPS2, t));
    if (degenerate) return mat3(1.0);
    // rows of E = c * r; GLSL column-major mat3 N with N * v = v * E (FastSkin.Rotar is v * E)
    return mat3(appMul(c11, r), appMul(c12, r), appMul(c13, r),  appMul(c21, r), appMul(c22, r), appMul(c23, r),  appMul(c31, r), appMul(c32, r), appMul(c33, r));
}
vec3 appSkinRotate(mat3 e, vec3 v)
{
    vec3 w = appMatVec(e, v);
    float len2 = appSum3(appMul(w.x, w.x), appMul(w.y, w.y), appMul(w.z, w.z));
    if (len2 == 0.0) return w;                  // FastSkin.Rotar: zero length kept
    float inv = appDiv(1.0, appSqrt(len2));
    return vec3(appMul(w.x, inv), appMul(w.y, inv), appMul(w.z, inv));
}
vec3 appSkinNormal(vec3 r0, vec3 r1, vec3 r2, vec3 n) { return appSkinRotate(appSkinNormalMatrix(r0, r1, r2), n); }
"

    ''' <summary>THE BONE PALETTE of the app's GPU skin, one declaration: SSBO 0 (SkinnedGeometry.GPUBoneMatrices, SkinningHelper.RecomputeGPUBoneMatrices), the
    ''' route (bGPUSkinning) and the palette's length.</summary>
    Friend Const PaletteGlsl As String = "
layout(std430, binding = 0) buffer BoneMatrices {
    mat4 bones[];
};
uniform bool bGPUSkinning;
uniform int uBoneCount;
"

    ''' <summary>SKYRIM SE'S GPU BLEND OF THE APP'S SKIN (D4, EngineSkin; rec 3902 L62-108) for the feet of the engine's
    ''' vertex stages that read the app's own vertices (the edit views' blend is EditViewBlendGlsl): the base surface foot of Skyrim SE's effect decals
    ''' (SseEffectSource.AppSurfaceVertexFoot, Ola SSE S2 F3.8) and the z-prepass's shadow normal (SseUtilitySource.PrepassVertexOf,
    ''' shadows v3 adenda 11 rev-f37). The bone palette (SSBO 0, SkinningHelper.
    ''' RecomputeGPUBoneMatrices), the four weights raw - no normalisation, no clamp, no weight dropped, zero and negative included -, each
    ''' bone times its weight, added ((w0 M0 + w1 M1) + w2 M2) + w3 M3; a bone outside the palette adds nothing (a row past the bound buffer
    ''' reads 0, D3D11.3 7.5). The normal matrix of the blend is Glsl's (included before this text). ASCII, no double quotes.</summary>
    Friend Const SseGpuBlendGlsl As String = PaletteGlsl & "mat4 sseAppSkinMatrix(ivec4 bIdx, vec4 bWgt)
{
    mat4 b0 = (bIdx.x >= 0 && bIdx.x < uBoneCount) ? bones[bIdx.x] : mat4(0.0);
    mat4 b1 = (bIdx.y >= 0 && bIdx.y < uBoneCount) ? bones[bIdx.y] : mat4(0.0);
    mat4 b2 = (bIdx.z >= 0 && bIdx.z < uBoneCount) ? bones[bIdx.z] : mat4(0.0);
    mat4 b3 = (bIdx.w >= 0 && bIdx.w < uBoneCount) ? bones[bIdx.w] : mat4(0.0);
    mat4 skinMatrix = b0 * bWgt.x + b1 * bWgt.y;
    skinMatrix = skinMatrix + b2 * bWgt.z;
    skinMatrix = b3 * bWgt.w + skinMatrix;
    return skinMatrix;
}
" & BlendNormalMatrixGlsl & "
// The normal matrix of the blend: AppSkinLaw over its rows (appBlendNormalMatrix, the one text of both games).
mat3 sseAppSkinNormalMatrix(mat4 skinMatrix)
{
    return appBlendNormalMatrix(skinMatrix);
}
// The game's normal matrix of the blend of a vertex's bones (AppSkinLaw.SurfaceNormalGlsl reads it): Skyrim SE's law.
mat3 appGameSkinNormalMatrix(ivec4 bIdx, vec4 bWgt)
{
    return sseAppSkinNormalMatrix(sseAppSkinMatrix(bIdx, bWgt));
}
"

    ''' <summary>THE NORMAL MATRIX OF A BLENDED BONE MATRIX, one text of both games' GPU blends (SseGpuBlendGlsl, Fo4GpuBlendGlsl,
    ''' EditViewBlendGlsl): appSkinNormalMatrix (NormalLawGlsl, included before it) over the rows of the blend's 3 x 3 (M * v = (dot(r0,v), dot(r1,v), dot(r2,v))). ASCII, no double
    ''' quotes.</summary>
    Friend Const BlendNormalMatrixGlsl As String = "// APP SKIN LAW: the normal matrix of a blended bone matrix (the rows of its 3 x 3), one text of both games.
mat3 appBlendNormalMatrix(mat4 skinMatrix)
{
    vec3 sr0 = vec3(skinMatrix[0][0], skinMatrix[1][0], skinMatrix[2][0]), sr1 = vec3(skinMatrix[0][1], skinMatrix[1][1], skinMatrix[2][1]), sr2 = vec3(skinMatrix[0][2], skinMatrix[1][2], skinMatrix[2][2]);
    return appSkinNormalMatrix(sr0, sr1, sr2);
}
"

    ''' <summary>FALLOUT 4'S GPU BLEND OF THE APP'S SKIN (D21, user decision 12-oct-2026: the engine's law, Fo4EngineSkin) for the shadow
    ''' normal of Fallout 4's engine feet (SurfaceNormalGlsl through AppShadowGlsl.ShadowNormalVertexGlsl: shadows v3 adenda 11 rev-f37; the edit views'
    ''' blend is EditViewBlendGlsl). The bone palette
    ''' (SSBO 0, SkinningHelper.RecomputeGPUBoneMatrices), the weights the engine's (Fo4EngineSkin.EngineWeights: w3 = 1 - sat(w0 + w1 + w2), in the
    ''' buffer already, SkinningHelper.ExtractSkinnedGeometry), added in the engine VS's order - slot 1, 0, 2, 3 (rec2304 L54-61) - in Single; a zero
    ''' weight or a bone outside the palette adds nothing (the engine reads 0 past the bound rows, D3D11.3 7.5; the CPU blends skip them too). The
    ''' normal matrix of the blend: BlendNormalMatrixGlsl. Glsl is included before this text. ASCII, no double quotes.</summary>
    Friend Const Fo4GpuBlendGlsl As String = PaletteGlsl & "mat4 fo4AppSkinMatrix(ivec4 bIdx, vec4 bWgt)
{
    mat4 skinMatrix = mat4(0.0);
    if (bWgt.y != 0.0 && bIdx.y >= 0 && bIdx.y < uBoneCount) skinMatrix = bones[bIdx.y] * bWgt.y + skinMatrix;
    if (bWgt.x != 0.0 && bIdx.x >= 0 && bIdx.x < uBoneCount) skinMatrix = bones[bIdx.x] * bWgt.x + skinMatrix;
    if (bWgt.z != 0.0 && bIdx.z >= 0 && bIdx.z < uBoneCount) skinMatrix = bones[bIdx.z] * bWgt.z + skinMatrix;
    if (bWgt.w != 0.0 && bIdx.w >= 0 && bIdx.w < uBoneCount) skinMatrix = bones[bIdx.w] * bWgt.w + skinMatrix;
    return skinMatrix;
}
" & BlendNormalMatrixGlsl & "
// The game's normal matrix of the blend of a vertex's bones (AppSkinLaw.SurfaceNormalGlsl reads it): Fallout 4's law.
mat3 appGameSkinNormalMatrix(ivec4 bIdx, vec4 bWgt)
{
    return appBlendNormalMatrix(fo4AppSkinMatrix(bIdx, bWgt));
}
"

    ''' <summary>THE APP'S NORMAL OF THE DRAWN VERTEX, read by vertex from the app's own buffers - ONE text for the feet that need the shape's smooth vertex
    ''' normal where the engine stage they run on carries none for every technique: the base surface foot of Skyrim SE's effect decals
    ''' (SseEffectSource.AppSurfaceVertexFoot, Ola SSE S2 F3.8: Vertex_SSE's normal, "lit as today") and the shadow normal of the engine feet that write the
    ''' facet gradient (AppShadowGlsl.ShadowNormalVertexGlsl, shadows v3 adenda 11 rev-f37). SSBO 15 = the normals (vboNormal, 3 floats: the raw NIF's on the
    ''' GPU route, the CPU-skinned ones on the CPU route), 16 = the bone indices (vboBoneIndices, 4 bytes), 17 = the bone weights (vboBoneWeights, 4 floats),
    ''' the palette SSBO 0; gl_VertexID = the element buffer's index, the vertex order of the engine stage (RenderableMesh.PackOne packs vertex i of the app's
    ''' arrays). On the GPU route (bGPUSkinning) the normal goes through the game's normal matrix of the blend (appGameSkinNormalMatrix: SseGpuBlendGlsl or
    ''' Fo4GpuBlendGlsl, included before this text) by AppSkinLaw's appSkinRotate, then through the model's normal matrix (appModelNormal: the inverse
    ''' transpose of the shape's transform, MeshData.Transform): the rig's world frame. RenderableMesh binds the buffers and sets the uniforms
    ''' (BindAppSurfaceNormal). Its parts (appSurfaceRawNormal, appSurfaceNormalOf) serve the shadow normal, which starts from the engine buffer's byte of the
    ''' same vector (AppShadowGlsl.ShadowNormalVertexGlsl). ASCII, no double quotes.</summary>
    Friend Const SurfaceNormalGlsl As String = "// The app's vertex buffers by vertex (RenderableMesh.BindAppSurfaceNormal): SSBO 15 = the normals (vboNormal, 3 floats), 16 = the
// bone indices (vboBoneIndices, 4 bytes), 17 = the bone weights (vboBoneWeights, 4 floats); the palette: SSBO 0 (the game's GPU blend).
layout(std430, binding = 15) readonly buffer AppSurfaceNormals { float appSurfaceNormalF[]; };
layout(std430, binding = 16) readonly buffer AppSurfaceBoneIndices { uint appSurfaceBoneIdx[]; };
layout(std430, binding = 17) readonly buffer AppSurfaceBoneWeights { vec4 appSurfaceBoneWgt[]; };
uniform mat3 appModelNormal;
// The normal buffer's vector of vertex i.
vec3 appSurfaceRawNormal(int i)
{
    return vec3(appSurfaceNormalF[3 * i], appSurfaceNormalF[3 * i + 1], appSurfaceNormalF[3 * i + 2]);
}
// nrm of vertex i through the draw's skin (the game's GPU law when bGPUSkinning) and the model's normal matrix.
vec3 appSurfaceNormalOf(vec3 nrm, int i)
{
    if (bGPUSkinning)
    {
        uint b = appSurfaceBoneIdx[i];
        ivec4 idx = ivec4(int(b & 0xFFu), int((b >> 8) & 0xFFu), int((b >> 16) & 0xFFu), int(b >> 24));
        nrm = appSkinRotate(appGameSkinNormalMatrix(idx, appSurfaceBoneWgt[i]), nrm);
    }
    return appModelNormal * nrm;
}
vec3 appSurfaceNormal()
{
    return appSurfaceNormalOf(appSurfaceRawNormal(gl_VertexID), gl_VertexID);
}
"

    ''' <summary>THE EDIT VIEWS' BLEND of <paramref name="game"/> (pre-S7 T3, D1 / D6 / D7 / P7; P-S7-1): the palette's declaration, the normal matrix of a
    ''' blended bone matrix and <c>mat4 appEditViewBlend(ivec4 bIdx, vec4 bWgt)</c>, EngineSkin.Blend transcribed: the engine's row index of a bone byte is
    ''' 3 * the byte (EngineSkin.RowIndex, measured over the 256 bytes), so the three rows of a slot are the bone's; a bone past the palette is three zero
    ''' rows (EngineSkin.PaletteRow, D3D11.3 7.5); every slot is multiplied, a zero weight too; the order of the sum is the game's (EngineSkin.BlendRow).
    ''' There is no fallback for four zero weights: the engine has none. One definition per game, included as it is by the edit views'
    ''' vertex stage (Shader_Class_EditView.VertexSkinOf, EditViewSkinProbe.VertexOf through it) and by Shader_Class_SSE.Vertex_SSE. AppIeeeGlsl and NormalLawGlsl go before it.</summary>
    Friend Function EditViewBlendGlsl(game As Config_App.Game_Enum) As String
        Return If(game = Config_App.Game_Enum.Skyrim, EditViewBlendSseGlsl, EditViewBlendFo4Glsl)
    End Function

    ''' <summary>What the two games' EditViewBlendGlsl share: the palette, its read and the normal matrix.</summary>
    Friend Const EditViewPaletteGlsl As String = PaletteGlsl & BlendNormalMatrixGlsl & "// Column c of bone b: component r of it is number c of the bone's cb10 row r (EngineSkin.PaletteRow: past the palette, 0).
vec3 appBoneColumn(int b, int c) { return (b >= 0 && b < uBoneCount) ? ftz(bones[b][c].xyz) : vec3(0.0); }
"

    ''' <summary>EditViewBlendGlsl of Fallout 4: slot 1 multiplied, then slots 0, 2 and 3 multiplied and added to it (rec2304 L54-61).</summary>
    Friend Const EditViewBlendFo4Glsl As String = EditViewPaletteGlsl & "// The blend of a vertex's four bones, EngineSkin.BlendRow of Fallout 4 on the three rows at once, one column at a time.
mat4 appEditViewBlend(ivec4 bIdx, vec4 bWgt)
{
    float w0 = ftz(bWgt.x), w1 = ftz(bWgt.y), w2 = ftz(bWgt.z), w3 = ftz(bWgt.w);
    mat4 skinMatrix;
    for (int c = 0; c < 4; c++)
    {
        vec3 x = appMul(appBoneColumn(bIdx.y, c), w1);
        x = appAdd(appMul(appBoneColumn(bIdx.x, c), w0), x);
        x = appAdd(appMul(appBoneColumn(bIdx.z, c), w2), x);
        x = appAdd(appMul(appBoneColumn(bIdx.w, c), w3), x);
        skinMatrix[c] = vec4(x, c == 3 ? 1.0 : 0.0);
    }
    return skinMatrix;
}
"

    ''' <summary>EditViewBlendGlsl of Skyrim SE: ((slot 0 + slot 1) + slot 2) + slot 3, each multiplied first (rec 3902 L62-108).</summary>
    Friend Const EditViewBlendSseGlsl As String = EditViewPaletteGlsl & "// The blend of a vertex's four bones, EngineSkin.BlendRow of Skyrim SE on the three rows at once, one column at a time.
mat4 appEditViewBlend(ivec4 bIdx, vec4 bWgt)
{
    float w0 = ftz(bWgt.x), w1 = ftz(bWgt.y), w2 = ftz(bWgt.z), w3 = ftz(bWgt.w);
    mat4 skinMatrix;
    for (int c = 0; c < 4; c++)
    {
        vec3 x = appAdd(appMul(appBoneColumn(bIdx.x, c), w0), appMul(appBoneColumn(bIdx.y, c), w1));
        x = appAdd(x, appMul(appBoneColumn(bIdx.z, c), w2));
        x = appAdd(appMul(appBoneColumn(bIdx.w, c), w3), x);
        skinMatrix[c] = vec4(x, c == 3 ? 1.0 : 0.0);
    }
    return skinMatrix;
}
"

    ''' <summary>THE EDIT VIEWS' SKIN BLOCK, one text (pre-S7 T3; P-S7-1): statements of main() that declare skinnedPos, skinnedNormal, skinnedTangent and
    ''' skinnedBitangent and write them and v_msnMatrix, on both routes. GPU: the blend (EditViewBlendGlsl), the position as FastSkin.Punto adds it, the normal by
    ''' the matrix of normals and the tangent and bitangent by the blended 3x3 (FastSkin.UnVerticeCon). CPU: the buffers hold those results.
    ''' <para>The four vectors are precise: what a head adds to skinnedPos after the block (Skyrim SE's eye term) is a product and a sum, in the order written
    ''' (GLSL 4.60 4.9). The eye term is no part of the block: the CPU twin leaves it out (EngineSkin), and a zero added to a position of -0 would make it
    ''' +0.</para>
    ''' <para>Reads the attributes vertexPosition / vertexNormal / vertexTangent / vertexBitangent / boneIndicesF / boneWeightsIn, bGPUSkinning, bModelSpace
    ''' and mv_normalMatrix of the head that includes it. ASCII, no double quotes.</para></summary>
    Friend Const EditViewSkinGlsl As String = "
	// THE EDIT VIEWS' SKIN (AppSkinLaw.EditViewSkinGlsl): the same bits on both routes.
	precise vec3 skinnedPos;
	precise vec3 skinnedNormal;
	precise vec3 skinnedTangent;
	precise vec3 skinnedBitangent;
	precise mat3 skinNormalMat = mat3(1.0);   // the matrix of normals, object to world
	if (bGPUSkinning) {
	    precise mat4 skinMatrix = appEditViewBlend(ivec4(boneIndicesF), boneWeightsIn);
	    vec3 p = ftz(vertexPosition);
	    // FastSkin.Punto: ((x * row 1 + y * row 2) + z * row 3) + row 4
	    skinnedPos = appAdd(appAdd(appAdd(appMul(skinMatrix[0].xyz, p.x), appMul(skinMatrix[1].xyz, p.y)), appMul(skinMatrix[2].xyz, p.z)), skinMatrix[3].xyz);
	    skinNormalMat = appBlendNormalMatrix(skinMatrix);
	    skinnedNormal = appSkinRotate(skinNormalMat, ftz(vertexNormal));
	    // THE TANGENT AND THE BITANGENT GO WITH THE BLENDED MATRIX, not with the matrix of normals: they are directions ALONG the surface and move
	    // as the geometry moves. The inverse transpose is the law of the normal and of nothing else: on the tangent it takes it out of the tangent
	    // plane as soon as there is shear, and a blend of two different rotations (an elbow, a knee, a shoulder) always has shear.
	    skinnedTangent = appSkinRotate(mat3(skinMatrix), ftz(vertexTangent));
	    skinnedBitangent = appSkinRotate(mat3(skinMatrix), ftz(vertexBitangent));
	} else {
	    // The CPU skinned them (RenderableMesh.UpdateSkinBuffers_GL).
	    skinnedPos = vertexPosition;
	    skinnedNormal = vertexNormal;
	    skinnedTangent = vertexTangent;
	    skinnedBitangent = vertexBitangent;
	    // Model space normals: the three buffers hold the columns of the matrix of normals instead (FastSkin.UnVerticeCon, msn).
	    if (bModelSpace) skinNormalMat = mat3(vertexNormal, vertexTangent, vertexBitangent);
	}
	// The normal of a model space normal map, object to view: one product for both routes.
	v_msnMatrix = mv_normalMatrix;
	if (bGPUSkinning || bModelSpace) { precise mat3 msn = mv_normalMatrix * skinNormalMat; v_msnMatrix = msn; }
"
End Module

''' <summary>THE EDIT VIEWS' SKIN ALONE IN A VERTEX STAGE (pre-S7 T3; P-S7-1, rv-106): the texts the edit views' vertex stage joins (Shader_Class_EditView.VertexSkinOf) -
''' AppIeeeGlsl, NormalLawGlsl, the game's EditViewBlendGlsl and EditViewSkinGlsl - behind a main that hands their results to transform feedback. The gate of the CPU twin
''' (ShadowGate --edit-skin-twin) compiles this text, so it runs the law the views run and holds no copy of it.</summary>
Friend Module EditViewSkinProbe
    ''' <summary>The stage's outputs, in the order transform feedback writes them (interleaved, 33 floats a vertex): the three blended rows (12), position,
    ''' normal, tangent, bitangent (12) and the matrix of normals by columns (9).</summary>
    Friend ReadOnly Varyings As String() = {"oRow0", "oRow1", "oRow2", "oPosition", "oNormal", "oTangent", "oBitangent", "oNormalMatrix"}
    Friend Const FloatsPerVertex As Integer = 33

    Friend Function VertexOf(game As Config_App.Game_Enum) As String
        Return Shader_Class_EditView.VertexSkinOf(game, Head, MainOpen, MainClose)
    End Function

    Friend Const Head As String = "
#version 430
uniform mat3 mv_normalMatrix;
uniform bool bModelSpace;
layout(location = 0) in vec3 vertexPosition;
layout(location = 1) in vec3 vertexNormal;
layout(location = 2) in vec3 vertexTangent;
layout(location = 3) in vec3 vertexBitangent;
layout(location = 9) in vec4 boneIndicesF;
layout(location = 10) in vec4 boneWeightsIn;
mat3 v_msnMatrix;
out vec4 oRow0;
out vec4 oRow1;
out vec4 oRow2;
out vec3 oPosition;
out vec3 oNormal;
out vec3 oTangent;
out vec3 oBitangent;
out mat3 oNormalMatrix;
"
    Friend Const MainOpen As String = "
void main(void)
{"
    Friend Const MainClose As String = "
	mat4 blended = appEditViewBlend(ivec4(boneIndicesF), boneWeightsIn);
	oRow0 = vec4(blended[0][0], blended[1][0], blended[2][0], blended[3][0]);
	oRow1 = vec4(blended[0][1], blended[1][1], blended[2][1], blended[3][1]);
	oRow2 = vec4(blended[0][2], blended[1][2], blended[2][2], blended[3][2]);
	oPosition = skinnedPos;
	oNormal = skinnedNormal;
	oTangent = skinnedTangent;
	oBitangent = skinnedBitangent;
	oNormalMatrix = skinNormalMat;
}
"
End Module

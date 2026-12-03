''' <summary>THE APP'S SKINNED-NORMAL LAW in GLSL - ONE text for the three vertex stages that skin (the transcribed engine VS,
''' Fallout 4's edit views (Shader_Class_Fo4EditView), Vertex_SSE; user decisions D2 and revisor-22, 12-oct-2026). It is the line-by-line transcription of the VB law
''' FastSkin.UnVertice / EsDegenerada / Rotar (FastSkin.vb:139-188, 256-293, 519-538): cofactors / determinant, identity when
''' degenerate (three guards, EpsDetRel), zero-length vector kept. ASCII, no double quotes (a VB Const String).</summary>
Friend Module AppSkinLaw
    Friend Const Glsl As String = "
// APP SKIN LAW (FastSkin.UnVertice): N' = normalize(cofactor(M) / det * N), identity when degenerate. M given by ROWS r0, r1, r2
// (M * v = (dot(r0,v), dot(r1,v), dot(r2,v))); OpenTK m = transpose(M): mIJ = r(J-1)[I-1].
mat3 appSkinNormalMatrix(vec3 r0, vec3 r1, vec3 r2)
{
    float m11 = r0.x, m12 = r1.x, m13 = r2.x, m21 = r0.y, m22 = r1.y, m23 = r2.y, m31 = r0.z, m32 = r1.z, m33 = r2.z;
    float c11 = m22 * m33 - m23 * m32, c12 = m23 * m31 - m21 * m33, c13 = m21 * m32 - m22 * m31;
    float det = m11 * c11 + m12 * c12 + m13 * c13;
    float c21 = m13 * m32 - m12 * m33, c22 = m11 * m33 - m13 * m31, c23 = m12 * m31 - m11 * m32;
    float c31 = m12 * m23 - m13 * m22, c32 = m13 * m21 - m11 * m23, c33 = m11 * m22 - m12 * m21;
    float r = 1.0 / det;
    float f2 = m11 * m11 + m12 * m12 + m13 * m13 + m21 * m21 + m22 * m22 + m23 * m23 + m31 * m31 + m32 * m32 + m33 * m33;
    float t = f2 * (1.0 / 3.0);
    float q = det / t;
    bool degenerate = !(t > 0.0) || !(abs(det) <= uintBitsToFloat(0x7F7FFFFFu)) || !(abs(1.0 / det) <= uintBitsToFloat(0x7F7FFFFFu))
                      || (q * q <= (0.00001 * 0.00001) * t);
    if (degenerate) return mat3(1.0);
    // rows of E = c * r; GLSL column-major mat3 N with N * v = v * E (FastSkin.Rotar is v * E)
    return mat3(c11 * r, c12 * r, c13 * r,  c21 * r, c22 * r, c23 * r,  c31 * r, c32 * r, c33 * r);
}
vec3 appSkinRotate(mat3 e, vec3 v)
{
    vec3 w = e * v;
    float len2 = w.x * w.x + w.y * w.y + w.z * w.z;
    if (len2 == 0.0) return w;                  // FastSkin.Rotar: zero length kept
    float inv = 1.0 / sqrt(len2);
    return vec3(w.x * inv, w.y * inv, w.z * inv);
}
vec3 appSkinNormal(vec3 r0, vec3 r1, vec3 r2, vec3 n) { return appSkinRotate(appSkinNormalMatrix(r0, r1, r2), n); }
"

    ''' <summary>SKYRIM SE'S GPU BLEND OF THE APP'S SKIN (D4, EngineSkin; rec 3902 L62-108) - ONE text for the vertex stages that skin
    ''' the app's own vertices on Skyrim SE's law: Vertex_SSE, the base surface foot of Skyrim SE's effect decals (SseEffectSource.
    ''' AppSurfaceVertexFoot, Ola SSE S2 F3.8: the surface's normal is Vertex_SSE's) and the z-prepass's shadow normal (SseUtilitySource.PrepassVertexOf,
    ''' shadows v3 adenda 11 rev-f37). The bone palette (SSBO 0, SkinningHelper.
    ''' RecomputeGPUBoneMatrices), the four weights raw - no normalisation, no clamp, no weight dropped, zero and negative included -, each
    ''' bone times its weight, added ((w0 M0 + w1 M1) + w2 M2) + w3 M3; a bone outside the palette adds nothing (a row past the bound buffer
    ''' reads 0, D3D11.3 7.5). The normal matrix of the blend is Glsl's (included before this text). ASCII, no double quotes.</summary>
    Friend Const SseGpuBlendGlsl As String = "
layout(std430, binding = 0) buffer BoneMatrices {
    mat4 bones[];
};
uniform bool bGPUSkinning;
uniform int uBoneCount;
mat4 sseAppSkinMatrix(ivec4 bIdx, vec4 bWgt)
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

    ''' <summary>THE NORMAL MATRIX OF A BLENDED BONE MATRIX, one text of both games' GPU blends (SseGpuBlendGlsl, Fo4GpuBlendGlsl): AppSkinLaw's
    ''' appSkinNormalMatrix (Glsl, included before it) over the rows of the blend's 3 x 3 (M * v = (dot(r0,v), dot(r1,v), dot(r2,v))). ASCII, no double
    ''' quotes.</summary>
    Friend Const BlendNormalMatrixGlsl As String = "// APP SKIN LAW: the normal matrix of a blended bone matrix (the rows of its 3 x 3), one text of both games.
mat3 appBlendNormalMatrix(mat4 skinMatrix)
{
    vec3 sr0 = vec3(skinMatrix[0][0], skinMatrix[1][0], skinMatrix[2][0]), sr1 = vec3(skinMatrix[0][1], skinMatrix[1][1], skinMatrix[2][1]), sr2 = vec3(skinMatrix[0][2], skinMatrix[1][2], skinMatrix[2][2]);
    return appSkinNormalMatrix(sr0, sr1, sr2);
}
"

    ''' <summary>FALLOUT 4'S GPU BLEND OF THE APP'S SKIN (D21, user decision 12-oct-2026: the engine's law, Fo4EngineSkin) - ONE text for the two vertex
    ''' stages that skin the app's own vertices on Fallout 4's law: Fallout 4's edit views (Shader_Class_Fo4EditView.Vertex_Fo4EditView) and the shadow
    ''' normal of Fallout 4's engine feet (SurfaceNormalGlsl through AppShadowGlsl.ShadowNormalVertexGlsl: shadows v3 adenda 11 rev-f37). The bone palette
    ''' (SSBO 0, SkinningHelper.RecomputeGPUBoneMatrices), the weights the engine's (Fo4EngineSkin.EngineWeights: w3 = 1 - sat(w0 + w1 + w2), in the
    ''' buffer already, SkinningHelper.ExtractSkinnedGeometry), added in the engine VS's order - slot 1, 0, 2, 3 (rec2304 L54-61) - in Single; a zero
    ''' weight or a bone outside the palette adds nothing (the engine reads 0 past the bound rows, D3D11.3 7.5; the CPU blends skip them too). The
    ''' normal matrix of the blend: BlendNormalMatrixGlsl. Glsl is included before this text. ASCII, no double quotes.</summary>
    Friend Const Fo4GpuBlendGlsl As String = "
layout(std430, binding = 0) buffer BoneMatrices {
    mat4 bones[];
};
uniform bool bGPUSkinning;
uniform int uBoneCount;
mat4 fo4AppSkinMatrix(ivec4 bIdx, vec4 bWgt)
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
End Module

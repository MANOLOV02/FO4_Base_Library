''' <summary>THE EDIT VIEWS OF BOTH GAMES: the wireframe and the shader debug views (ShaderDebugView), ONE app program (Ola SSE S7 F1; Fallout 4's of ola 7f
''' generalised, user decisions 21-oct-2026: a small vector program without lighting or shadow, the wireframe drawn on top of the frame). Every shape the
''' game draws goes through the game's transcribed programs; this one draws only what the game has no counterpart for: a shape in wireframe
''' (RenderableMesh.ColourDrawProgram, any frame) and every shape of a frame with a debug view (PreviewModel.FrameUsesFo4Deferred / FrameSseEngineLit False).
''' PreviewControl.CurrentShader is the variant of the frame's game.
''' <para>TWO SPECS, NO PREPROCESSOR: VertexOf(game) and FragmentOf(game) are concatenations of named texts. What the two games share is written once; what is
''' a law of one game is in a text of that game only (Fo4... / Sse...), and the other game's spec does not carry it. The fragment's shared main calls six
''' functions each game's texts define: editViewPrepassKills (the z-prepass's cut, the game's own PS text), editViewUv (Skyrim SE's parallax),
''' editViewTangentNormal (the decode of a tangent-space texel), editViewOutputAlpha, and editViewTestTexel with editViewColourPassKills (the colour pass's alpha test).</para>
''' <para>Its vertex stage is the app's skinning (AppSkinLaw's edit view texts, VertexSkinOf), shared with EditViewSkinProbe, the subject of the CPU twin's
''' gate. The GLSL is PURE ASCII and has NO double quote (it lives in VB strings); the glsl-ascii gate covers every text.</para></summary>
Public Class Shader_Class_EditView
    Inherits Shader_Base_Class

    ' ---------------------------------------------------------------------------------------------------------------------
    ' The vertex stage
    ' ---------------------------------------------------------------------------------------------------------------------

    Friend Const VertexHead As String = "
#version 430
" & Gl43.ClipGlsl & "// THE EDIT VIEWS (Shader_Class_EditView): the wireframe and the shader debug views. Not the engine's: the game's shapes are
// drawn by its transcribed programs.
// invariant: gl_Position is fixed by its expression and its inputs, whatever else a program computes (GLSL 4.60 4.8.1) - the
// expression below is the one the edit views always had, so the geometry they draw does not move when the program changes.
invariant gl_Position;
uniform mat4 matProjection;
uniform mat4 matView;
uniform mat4 matModelView;
uniform mat3 mv_normalMatrix;
uniform vec3 color;          // the shape's wire colour (IRenderableShape.Wirecolor)

uniform bool bModelSpace;   // Model Space Normals: needs the object->view matrix in the VS (MSN CPU-skin path)
uniform bool bShowMask;
uniform bool bShowVertexColor;
uniform bool bShowVertexAlpha;
uniform bool bApplyZap;
// The prepass's cut: the UV row of the shape's z-prepass VS (Fallout 4: cb2[4], MaterialData.Fo4PrepassTexcoord; Skyrim SE: TexcoordOffset) and
// whether that draw's vertex stream carries the vertex alpha.
uniform vec4 uPrepassTexcoord;
uniform bool bPrepassVertexAlpha;

layout(location = 0) in vec3 vertexPosition;
layout(location = 1) in vec3 vertexNormal;
layout(location = 2) in vec3 vertexTangent;
layout(location = 3) in vec3 vertexBitangent;
layout(location = 4) in vec3 vertexColors;
layout(location = 5) in float vertexAlpha;
layout(location = 6) in vec2 vertexUV;
layout(location = 7) in float vertexMask;
layout(location = 9) in vec4 boneIndicesF;   // bone palette indices as float (cast to int in shader)
layout(location = 10) in vec4 boneWeightsIn; // the weights as the game's engine VS reads them (SkinningHelper.ExtractSkinnedGeometry)

// The bone palette (SSBO 0), bGPUSkinning, uBoneCount, the game's blend and the skin block: AppSkinLaw's edit view texts, included below.
// SYNC: CPU/GPU skinning (AppSkinLaw.EditViewSkinGlsl). The two routes give the same bits (ShadowGate --edit-skin-twin); a change of law goes to all:
//   1. The GPU: AppSkinLaw.EditViewBlendGlsl (the game's blend) and AppSkinLaw.EditViewSkinGlsl (the vertex), one text for the two games
//   2. EngineSkin.Blend and FastSkin           (the CPU's blend and vertex law, transcribed by 1)
//   3. SkinningHelper.RecomputeGPUBoneMatrices (bone matrix composition -> SSBO)
//   4. SkinningHelper.ExtractSkinnedGeometry   (GPU arrays: idx/weights)
//   5. RenderableMesh.UpdateSkinBuffers_GL     (CPU pre-skin path)
//   + CkBakeVertex / FaceGenBuildPipeline      (the bake: Fallout 4 only, the Creation Kit's SkinBlend 0x142B822E0 in float32, P4-b of 2-dec:
//      slot 3 = 1 - ((0 + w0) + w1) + w2 unsaturated, a slot enters only with weight > 0, ONE palette (the source's) inverted for the
//      destination record; NOT the engine's law of this list; Skyrim SE's bake does not skin)
// Fallout 4 (D21, user decision 12-oct-2026): the VIEW uses the engine's law (Fo4EngineSkin: w3 = 1 - sat(...); it blends in its
// order 1, 0, 2, 3, in Single), always; the bake uses the CK's (above).
//   - N goes by the inverse-transpose of the blended 3x3 and T/B by the blended 3x3, in BOTH routes (AppSkinLaw.NormalLawGlsl, FastSkin).

// The rig's light directions (ApplyMaterial, PreviewModel.FrameLights): the TBN error view (DebugMode 4) measures the light
// each TBN would give along them. Nothing is lit here.
struct RigLightDirection
{
	vec3 direction;
};

uniform RigLightDirection frontal;
uniform RigLightDirection directional0;
uniform RigLightDirection directional1;
uniform RigLightDirection directional2;

out vec3 lightFrontal;
out vec3 lightDirectional0;
out vec3 lightDirectional1;
out vec3 lightDirectional2;

out mat3 mv_tbn;
out mat3 v_msnMatrix;   // MSN: object->view normal matrix (skinning+view), used by the fragment's MSN branch

out float maskFactor;
flat out int ZappedVert;

out vec4 vColor;
out vec2 vUV;
out vec3 vPrepassTexcoord;   // what the z-prepass VS hands its PS, for the prepass's cut in the fragment stage

" & AppEditViewsSource.MaskFactor

    ''' <summary>Fallout 4's own declaration of the vertex stage: the eye of the skin's eye term (S7 F2).</summary>
    Friend Const VertexFo4Declarations As String = "// The eye of the skin's eye term (EngineSkin): the engine VS adds -cb12[40] (the eye) to each bone row's w before weighting
// (rec2304 L52-53), so the drawn vertex is sum(w M v) + (1 - S) eye, S = the sum of the four weights. The frame's camera
// in the view (RenderableMesh.DrawMaterial).
uniform vec3 uSkinEye;

"

    ''' <summary>Skyrim SE's own declarations of the vertex stage: the eye of the skin's eye term, the view vector of the parallax and what the colour pass's VS hands
    ''' its alpha test (S7 F1b).</summary>
    Friend Const VertexSseDeclarations As String = "// The eye of the skin's eye term (D4, s1_re.md 13.1; EngineSkin): the engine VS adds -cb12[40] (the eye) to each bone row's w before
// weighting (rec 3902 L62 / L82), so the drawn vertex is sum(w M v) + (1 - S) eye, S = the sum of the four weights. The frame's camera
// in the view (RenderableMesh.DrawMaterial).
uniform vec3 uSkinEye;
out vec3 viewDirRaw;   // the unnormalised interpolant of the view vector (the parallax normalises it per pixel, as the engine)
// The colour pass's alpha test (S7 F1b): TEXCOORD0 and COLOR0 of the shape's engine stage, the bytes and formats the engine VS reads
// (RenderableMesh.BindEditViewEngineStage); without a stage the attributes are off and the fragment does not read the varying (bSseTestEngineStage).
layout(location = 12) in vec2 engineTexcoord0;
layout(location = 13) in vec4 engineColor0;
uniform vec4 uTestTexcoord;       // TexcoordOffset, the colour pass's (SseLightingConstants.TexcoordOffset)
uniform bool bSseTestVertexAlpha; // the technique's stream carries the vertex colour and the user shows it (MaterialData.SseVertexAlphaStream)
out vec3 vTestTexcoord;           // xy = the engine VS's TEXCOORD0, z = its COLOR0.w

"

    Friend Const VertexMainOpen As String = "
void main(void)
{
	// Initialization
	maskFactor = 1.0;
    ZappedVert = 0;
    if (bApplyZap)
    {
     if (vertexMask<0)
      ZappedVert = 1;
    }
	if (bShowMask)
	{
		maskFactor = appMaskFactor(vertexMask, bApplyZap);
	}
	vColor = vec4(1.0, 1.0, 1.0, 1.0);
	vUV = vertexUV;
	// The z-prepass VS's texture coordinate and its vertex alpha, per vertex as the prepass computes them.
	// Fallout 4 (rec3929 L47-48: mad o1.xy, v1.xyxx, cb2[4].zwzz, cb2[4].xyxx / mov o1.z, v2.w): the alpha-test layout always carries COLOR0
	// (the engine ORs its bit in, Fo4EngineVertexLayout.PrepassAlphaDesc): the vertex alpha with a colour stream; without one, the
	// bytes at the desc's colour offset, which cb2[0].y = 10000 cancels - as any value in [0, 1] here. The 1.0 branch is for a
	// layout without COLOR0 (GL's current generic attribute, (0, 0, 0, 1), GL 4.6 10.2), which the owner no longer builds.
	// Skyrim SE (the g7 depth VS rec 11025 l. 70-71): TEXCOORD2.zw = TEXCOORD0.xy * TexcoordOffset.zw + TexcoordOffset.xy, TEXCOORD4.x =
	// COLOR0.w (a stage without colours reads 1), so bPrepassVertexAlpha is always set.
	vPrepassTexcoord = vec3(vertexUV * uPrepassTexcoord.zw + uPrepassTexcoord.xy, bPrepassVertexAlpha ? vertexAlpha : 1.0);

	if (bShowVertexColor)
	{
		vColor.rgb = vertexColors;
	}

	if (bShowVertexAlpha)
	{
		vColor.a = vertexAlpha;
	}

"

    ''' <summary>Fallout 4's eye term, after the skin block (the frame's: neither route's skin has it, q = sum(w M v)). S7 F2.</summary>
    Friend Const VertexFo4EyeTerm As String = "
	// The eye term's factor t = 1 - S: S = w3 + (w2 + (w0 + w1)), the engine's chain (rec2304 L54-61; EngineSkin.WeightSum). The weights are the
	// engine's as the VS reads them on both routes (SkinningHelper.ExtractSkinnedGeometry: GPUBoneWeights, w3 = 1 - sat((w1 + w0) + w2)); a rigid
	// shape's are (1, 0, 0, 0): t = 0, as its rigid VS has no eye.
	precise float fo4EyeS = boneWeightsIn.y; fo4EyeS = boneWeightsIn.x + fo4EyeS; fo4EyeS = boneWeightsIn.z + fo4EyeS; fo4EyeS = boneWeightsIn.w + fo4EyeS;
	precise float fo4EyeT = 1.0 - fo4EyeS;
	skinnedPos = skinnedPos + fo4EyeT * uSkinEye;
"

    ''' <summary>Skyrim SE's eye term, after the skin block (the frame's: neither route's skin has it, q = sum(w M v)).</summary>
    Friend Const VertexSseEyeTerm As String = "
	// The eye term's factor t = 1 - S (D4): S = ((w0 + w1) + w2) + w3, the engine's chain (rec 3902 L66-78). The weights are the
	// engine's as the VS reads them on both routes (SkinningHelper.ExtractSkinnedGeometry: GPUBoneWeights); a rigid shape's are
	// (1, 0, 0, 0): t = 0, as its rigid VS has no eye.
	precise float sseEyeT = 1.0 - (((boneWeightsIn.x + boneWeightsIn.y) + boneWeightsIn.z) + boneWeightsIn.w);
	skinnedPos = skinnedPos + sseEyeT * uSkinEye;
"

    Friend Const VertexPosition As String = "
	// Eye-coordinate position of vertex (now using skinned position)
	vec3 vPos = vec3(matModelView * vec4(skinnedPos, 1.0));
	gl_Position = gl43ClipToGl(matProjection * vec4(vPos, 1.0));
"

    Friend Const VertexSseViewVector As String = "	viewDirRaw = normalize(-vPos);
"

    ''' <summary>Skyrim SE: the outputs of the lighting VS its alpha test reads. The uv: `mad o1.xy, v1.xyxx, cb1[0].zwzz, cb1[0].xyxx` (rec 3906 l. 119; the same
    ''' product and sum in the 71 VS classes). The alpha: COLOR0.w (39 classes, descriptor bit 0), 1.0 in the 32 without it (rec 3900 l. 139) - and with the user's
    ''' toggle off, as the colour draw's white attribute (DrawSseEngineLit).</summary>
    Friend Const VertexSseTestTexcoord As String = "	vTestTexcoord.xy = engineTexcoord0.xy * uTestTexcoord.zw + uTestTexcoord.xy;
	vTestTexcoord.z = bSseTestVertexAlpha ? engineColor0.w : 1.0;
"

    Friend Const VertexMainClose As String = "
	// TBN in view space
	vec3 mv_normal = mv_normalMatrix * skinnedNormal;
	vec3 mv_tangent = mv_normalMatrix * skinnedTangent;
	vec3 mv_bitangent = mv_normalMatrix * skinnedBitangent;

    mv_tbn = mat3(mv_tangent.x,   mv_tangent.y,   mv_tangent.z,
              mv_bitangent.x, mv_bitangent.y, mv_bitangent.z,
              mv_normal.x,    mv_normal.y,    mv_normal.z);

	lightFrontal = normalize(mat3(matView) * frontal.direction);
	lightDirectional0 = normalize(mat3(matView) * directional0.direction);
	lightDirectional1 = normalize(mat3(matView) * directional1.direction);
	lightDirectional2 = normalize(mat3(matView) * directional2.direction);

	// The wire colour tints the line (rgb); the .w is the literal 1.0, so vColor.a stays the vertex alpha the alpha test reads.
	vColor *= clamp(vec4(color, 1.0), 0.0, 1.0);
}
"

    ''' <summary>A VERTEX STAGE THAT RUNS THE EDIT VIEWS' SKIN of <paramref name="game"/> between its own texts: the skin's laws (AppIeeeGlsl, NormalLawGlsl, the
    ''' game's EditViewBlendGlsl) after <paramref name="head"/> and the block (EditViewSkinGlsl) after <paramref name="mainOpen"/>, each once and in that
    ''' order. The one place that joins them: the views' own stage (VertexOf) and the CPU twin's probe (EditViewSkinProbe.VertexOf).</summary>
    Friend Shared Function VertexSkinOf(game As Config_App.Game_Enum, head As String, mainOpen As String, afterBlock As String) As String
        Return head & AppSkinLaw.AppIeeeGlsl & AppSkinLaw.NormalLawGlsl & AppSkinLaw.EditViewBlendGlsl(game) & mainOpen & AppSkinLaw.EditViewSkinGlsl & afterBlock
    End Function

    ''' <summary>The vertex stage of <paramref name="game"/>'s edit views.</summary>
    Friend Shared Function VertexOf(game As Config_App.Game_Enum) As String
        If game = Config_App.Game_Enum.Skyrim Then
            Return VertexSkinOf(game, VertexHead & VertexSseDeclarations, VertexMainOpen, VertexSseEyeTerm & VertexPosition & VertexSseViewVector & VertexSseTestTexcoord & VertexMainClose)
        End If
        Return VertexSkinOf(game, VertexHead & VertexFo4Declarations, VertexMainOpen, VertexFo4EyeTerm & VertexPosition & VertexMainClose)
    End Function

    ' ---------------------------------------------------------------------------------------------------------------------
    ' The fragment stage
    ' ---------------------------------------------------------------------------------------------------------------------

    Friend Shared ReadOnly FragmentHead As String = "
#version 430

// THE EDIT VIEWS (Shader_Class_EditView). What it draws, and nothing else:
//  * a WIREFRAME (bWireframe): the line in the shape's wire colour (or its diffuse with the texture on) times the mask view, with
//    the shape's WireAlpha; drawn on top of the frame (PreviewModel.RenderDisplayOverlays after the post, or in the display target).
//  * a SHADER DEBUG VIEW (DebugMode 1..5, ShaderDebugView): the shape's vectors as RGB - no lighting, no shadow. Each shape keeps the
//    fragments the frame keeps: the hide / zap discards and the cut of its depth in the frame (ola 7f round 2, p7f-03, user
//    decision 21-oct-2026; Skyrim SE: Ola SSE S1 F4, S2 U5) - a shape the z-prepass draws (bPrepassCut) keeps the prepass's
//    fragments: the game's own depth PS text on the prepass VS's outputs and the prepass's t0 and constants (editViewPrepassKills);
//    any other shape, the alpha test of its colour pass (bAlphaTest / alphaThreshold: the game's pass law; editViewColourPassKills) - and
//    the output alpha its blend reads (a lighting shape's material alpha, an effect's 1.0; editViewOutputAlpha).
// ONE COLOUR OUTPUT: the views draw into a target of one colour buffer (the display target, or the window).
// The program has no output for a filled shape without a debug view: ColourDrawProgram never draws one with it.
// ALSO: this GLSL lives inside a VB String. PURE ASCII, and NO double quote. The glsl-ascii gate in Tools/ParityGate enforces both.

uniform sampler2D texDiffuse;
uniform sampler2D texNormal;

uniform bool bShowTexture;
uniform bool bWireframe;
uniform bool bApplyZap;
uniform bool bHide;
uniform bool bNormalMap;
uniform bool bModelSpace;
uniform bool bAlphaTest;
uniform bool bIsEffectShader;

uniform float DebugMode;
uniform vec2 uvOffset;
uniform vec2 uvScale;
uniform float alpha;
uniform float WireAlpha;
uniform float alphaThreshold;

in vec3 lightFrontal;
in vec3 lightDirectional0;
in vec3 lightDirectional1;
in vec3 lightDirectional2;

in mat3 mv_tbn;
in mat3 v_msnMatrix;   // MSN: object->view normal matrix from the vertex shader

in float maskFactor;
flat in int ZappedVert;

in vec4 vColor;
in vec2 vUV;

layout(location = 0) out vec4 fragColor;

// THE Z-PREPASS'S CUT (RenderableMesh.ApplyEditViewDepthCut): the shape is one the prepass draws; its t0 (the material's base texture with
// SamplerLaw.UtilityDiffuse, at SamplerLaw.AppUnit.EditViewPrepassT0) and what the prepass VS hands its PS.
uniform bool bPrepassCut;
layout(binding = " & CStr(CInt(SamplerLaw.AppUnit.EditViewPrepassT0)) & ") uniform sampler2D t0;
in vec3 vPrepassTexcoord;
" & D3d11SemanticsSource.Glsl

    ''' <summary>Fallout 4: the z-prepass's alpha test, its PS's own text (Fo4GBufferSource.PrepassAlphaKill).</summary>
    Friend Shared ReadOnly FragmentFo4PrepassCut As String = "// FALLOUT 4'S Z-PREPASS CUT (ApplyFo4EditViewDepthCut) - from Fo4RenderPassLaw.Classify (InPrepass, PrepassAlphaTest: the 0x1A entry), the
// prepass's PS constants (cb2[0] of rec3930: MaterialData.Fo4PrepassPsConstants, the prepass draw's own writer) and its t0.
uniform bool bFo4PrepassAlphaTest;
uniform vec4 cb2_ps0;
// The prepass PS's input TEXCOORD0 (rec3929), set from vPrepassTexcoord before Fo4GPre_rec3930 reads it.
vec4 gbuf_TEXCOORD0;
" & Fo4GBufferSource.PrepassAlphaKill() & "
// An entry without the test cuts nothing.
bool editViewPrepassKills()
{
	bool prepassKill = false;
	if (bFo4PrepassAlphaTest)
	{
		gbuf_TEXCOORD0 = vec4(vPrepassTexcoord, 0.0);
		Fo4GPre_rec3930(prepassKill);
	}
	return prepassKill;
}
"

    ''' <summary>Fallout 4: the views sample at the material's uv; its tangent-space decode (z rebuilt).</summary>
    Friend Const FragmentFo4Normal As String = "
vec2 editViewUv(in vec2 uv)
{
	return uv;
}

// Tangent-space normal of a two-channel normal-map texel: xy = rg * 2 - 1, z = sqrt(1 - min(x^2 + y^2, 1)). The game clamps
// before the root in every b05 PS that rebuilds z (202 of 202: `dp2 / min r, r, l(1.0) / add -r, 1 / sqrt`, e.g. rec0828):
// a texel outside the unit disk gives z = 0, not NaN. The TBN error view decodes the map with it (gate fo4-effect-ps-law).
vec3 fo4TangentNormal(in vec3 texel)
{
	vec2 xy = texel.rg * 2.0 - 1.0;
	return vec3(xy, sqrt(1.0 - min(dot(xy, xy), 1.0)));
}
vec3 editViewTangentNormal(in vec3 texel)
{
	return fo4TangentNormal(texel);
}
"

    ''' <summary>Fallout 4: the output alpha and its colour pass's alpha test.</summary>
    Friend Const FragmentFo4AlphaTest As String = "
// The G-buffer's alpha test multiplies the vertex alpha only with technique bit 0 (F4SF2 Vertex_Colors) and without
// bits 10 / 6 (Tree_Anim; Tessellate + Dismemberment, Meatcuff, Face + eye data): Fo4RenderPassLaw.
uniform bool bFo4GBufferTestVertexAlpha;
float editViewOutputAlpha(in float a)
{
	return a;
}
// A lighting shape tests its texture alpha [x the vertex alpha under the G-buffer's gate], without the material's; an effect tests
// the value the view writes (1.0).
bool editViewColourPassKills(in float texAlpha, in float outAlpha)
{
	return (bIsEffectShader ? outAlpha : texAlpha * (bFo4GBufferTestVertexAlpha ? vColor.a : 1.0)) < alphaThreshold;
}
// The texel it tests is the view's own (texDiffuse at the material's uv).
float editViewTestTexel(in float baseAlpha)
{
	return baseAlpha;
}
"

    ''' <summary>Skyrim SE: the z-prepass's cut, the depth PS's own text of the shape's technique (SseUtilityTechnique.PrepassAlphaKill).</summary>
    Friend Shared ReadOnly FragmentSsePrepassCut As String = SseUtilitySource.Literals & "
// SKYRIM SE'S Z-PREPASS CUT (ApplySseEditViewDepthCut; SseRenderPassLaw InPrepass): uSsePrepassPs = the record of the shape's depth
// PS (SseUtilityTechnique.Slot2BTechnique mode 0xC, PixelShaderKey; 0 = the null PS, no cut), run with its own text
// (SseUtilityTechnique.PrepassAlphaKill), its constants (AlphaTestRef, cb11_AlphaTestRef: RenderableMesh.SetSseUtilityPsConstants, the
// prepass draw's own writer) and its t0, on the prepass VS's TEXCOORD2.zw / TEXCOORD4.x (vPrepassTexcoord: rec 11025 l. 70-71).
uniform int uSsePrepassPs;
uniform vec4 AlphaTestRef;
uniform vec4 cb11_AlphaTestRef;
// An effect's prepass PS (Ola SSE S2, U5: 11464 / 11465 / 11466, technique bit 29) read BaseColor, PropertyColor and the palette t7.
uniform vec4 BaseColor;
uniform vec4 PropertyColor;
layout(binding = " & CStr(CInt(SamplerLaw.AppUnit.EditViewPrepassT7)) & ") uniform sampler2D t7;
vec4 sutl_TEXCOORD2;
vec4 sutl_TEXCOORD4;
" & SseUtilityTechnique.PrepassAlphaKill() & "
bool ssePrepassCutKills()
{
	sutl_TEXCOORD2 = vec4(0.0, 1.0, vPrepassTexcoord.xy);
	sutl_TEXCOORD4 = vec4(vPrepassTexcoord.z, 0.0, 0.0, 0.0);
	vec4 o;
	bool k = false;
" & SseUtilityTechnique.PrepassAlphaKillDispatch("uSsePrepassPs") & "
	return k;
}
bool editViewPrepassKills()
{
	return uSsePrepassPs != 0 && ssePrepassCutKills();
}
"

    ''' <summary>Skyrim SE: the parallax's shifted uv (technique type 3) and its tangent-space decode (the three channels as they are).</summary>
    Friend Const FragmentSseNormal As String = "
// SKYRIM SE PARALLAX (technique type 3; the 72 type-3 PS of the cache, rec 8047 l. 66-73): uv' = v1 + normalize(v6).xy * (t3.r * 0.08 - 0.04),
// v6 = cb2[6] - pos in the PS space (model: the type-3 VS 03000001 / 03000201 write o6 = cb2[6] - v0 and none is SKINNED),
// .xy taken after the 3D normalize; t0 and t1 are sampled at uv', t3 at v1. The z-prepass's cut keeps v1 (BSUtilityShader).
// texHeight = slot 3 (PS t3); uSseLitSpace = the space the lighting PS works in, as a rotation of an app-WORLD direction
// (Render.vb SseLitSpace: the inverse of the matrix the app places the shape with, its model space).
uniform bool bSseParallax;
uniform sampler2D texHeight;
uniform mat3 uSseLitSpace;
uniform mat4 matModel;
uniform mat4 matModelViewInverse;
in vec3 viewDirRaw;

// VIEW-space direction -> WORLD.
vec3 toWorldDir(in vec3 v)
{
	return normalize(vec3(matModel * (matModelViewInverse * vec4(v, 0.0))));
}

vec2 editViewUv(in vec2 uv)
{
	if (bSseParallax && bShowTexture && !bWireframe)
	{
		vec3 viewDir = normalize(viewDirRaw);   // engine: rsq(dot(v6, v6)) per pixel; the interpolation loses the unit length
		uv += normalize(uSseLitSpace * toWorldDir(viewDir)).xy * (texture(texHeight, uv).r * 0.08 - 0.04);
	}
	return uv;
}

// Skyrim SE does not rebuild the blue channel: its lighting PS decode the three channels of the map as they are.
vec3 editViewTangentNormal(in vec3 texel)
{
	return texel * 2.0 - 1.0;
}
"

    ''' <summary>Skyrim SE: the output alpha (Hair with DEPTH_WRITE_DECALS) and its colour pass's alpha test, the lighting PS's own (S7 F1b, user decision P-S7-2).</summary>
    Friend Const FragmentSseAlphaTest As String = "
// SSE BSLighting Hair technique with DEPTH_WRITE_DECALS (descriptor bit 15; SseRenderPassLaw): a < 4/255 is discarded, then the alpha is
// saturate(1.05 a) for the test (editViewColourPassKills) AND for the output (idx 9031 l. 62-69, 96; Tools/re-docs/RE_SSE_PASS_GROUPS_DEPTH_2026-10-03.md 13).
uniform bool bSseHairDepthWriteDecal;
// l(-0.015686) of that discard (PS idx 9031: mad r0.w, a, v11.w, l(-0.015686)) is the token 0xBC808081 = -4/255 in float32;
// the printed decimal would be 0xBC807FED. A macro, not a const: glslang rejects uintBitsToFloat in a global const initializer.
#define SSE_L_M0_015686 uintBitsToFloat(0xBC808081u)
float editViewOutputAlpha(in float a)
{
	if (bSseHairDepthWriteDecal)
		a = clamp(1.05 * a, 0.0, 1.0);
	return a;
}
// SSE, define DO_ALPHA_TEST (the 2696 PS records with descriptor bit 20):
//   mul r0.w, r0.w, cb2[3].z          ; the material's alpha
//   mad r0.x, r0.w, v11.w, -cb11[0].x ; (texAlpha * matAlpha * COLOR0.w) - AlphaTestRef
//   lt r0.x, r0.x, l(0.000000) ; discard_nz r0.x
// It multiplies the material's alpha BEFORE the test (cb2[3].z), where Fallout 4 tests without it. The PS of TREE_ANIM and of the LOD objects leave the
// vertex alpha out (SseRenderPassLaw.LitTestReadsVertexAlpha): mad r0.x, cb2[3].z, r0.w, -cb11[0].x (rec 10239 l. 120).
in vec3 vTestTexcoord;
uniform bool bSseTestEngineStage;   // the shape has the engine's buffer (RenderableMesh.HasEngineStage); without it the test takes no texture and no
                                    // vertex alpha, 1.0 x the material's (user decision P-S7-4; a piece of this game: RenderableMesh.EngineStageGap)
uniform bool bSseTestReadsVertexAlpha;
// t0.a at the colour pass's uv, with the views' textures before any discard; the flat view's t0 is white (SseLitTextures).
float editViewTestTexel(in float baseAlpha)
{
	if (!bIsEffectShader && bShowTexture && bSseTestEngineStage)
		return texture(texDiffuse, vTestTexcoord.xy).a;
	return 1.0;
}
// An effect tests the 1.0 the view writes (user decision 10-nov-2026, U5).
bool editViewColourPassKills(in float texAlpha, in float outAlpha)
{
	if (bIsEffectShader)
		return outAlpha < alphaThreshold;
	if (!(bSseTestReadsVertexAlpha && bSseTestEngineStage) && !bSseHairDepthWriteDecal)
		return alpha * texAlpha + -alphaThreshold < 0.0;
	float t = texAlpha * alpha;
	float va = bSseTestEngineStage ? vTestTexcoord.z : 1.0;
	if (bSseHairDepthWriteDecal)
	{
		if (t * va + SSE_L_M0_015686 < 0.0)
			return true;
		return clamp(t * va * 1.05, 0.0, 1.0) + -alphaThreshold < 0.0;
	}
	return t * va + -alphaThreshold < 0.0;
}
"

    Friend Const FragmentMain As String = "
void main(void)
{
	// The z-prepass's cut of a prepass shape (uniform control flow: the texture reads of the depth PS keep their derivatives).
	bool prepassKill = false;
	if (!bWireframe && bPrepassCut)
		prepassKill = editViewPrepassKills();

	vec2 uv = editViewUv(vUV * uvScale + uvOffset);
	// Every texture is read here, before any discard: the implicit derivatives stay defined (uniform branches only).
	vec4 baseMap = vec4(1.0);
	if (bShowTexture)
		baseMap = texture(texDiffuse, uv);
	vec4 normalTexel = vec4(0.5, 0.5, 1.0, 1.0);
	if (bShowTexture && bNormalMap)
		normalTexel = texture(texNormal, uv);
	bool colourPassTest = !bWireframe && bAlphaTest && !bPrepassCut;
	float testTexel = 1.0;
	if (colourPassTest)
		testTexel = editViewTestTexel(baseMap.a);

	if (bWireframe)
	{
		vec3 shaded = bShowTexture ? baseMap.rgb : vColor.rgb;
		fragColor = vec4(shaded * maskFactor, WireAlpha);
	}

//====================DEBUG MODE==========================
if (DebugMode > 0.0) {
    // THE VIEWS ARE MODEL-SPACE AWARE. On an MSN shape mv_tbn is DEGENERATE: the normal comes from the map through the
    // object->view matrix (v_msnMatrix), as the games' MSN programs decode it (Fallout 4's prepass VS rec2215 -> PS rec2698: the VS
    // passes the object->view rows, the PS reorders the sampled (R,G,B) = (X,Z,Y) -> .rbg before the transform; Skyrim SE's _msn
    // maps store (X, Z, Y) too).
    vec3 dbgNormal;
    if (bModelSpace) {
        // ON MSN THE GEOMETRY NORMAL IS THE MAP'S: the seed v_msnMatrix * (0,0,1) is the object's +Z, a constant direction per
        // shape; the map stores the object-space normal, so decoding it IS reading the geometry normal.
        if (bShowTexture && bNormalMap) {
            dbgNormal = normalize(v_msnMatrix * (normalTexel.rbg * 2.0 - 1.0));
        } else {
            dbgNormal = normalize(v_msnMatrix * vec3(0.0, 0.0, 1.0));
        }
    } else {
        dbgNormal = normalize(mv_tbn * vec3(0.0, 0.0, 1.0));
    }

    // Flat grey = this view does NOT APPLY to this shape: tangent, bitangent and TBN error exist only with a tangent basis,
    // and a model-space shape has none.
    vec4 noAplica = vec4(0.5, 0.5, 0.5, 1.0);

    if (abs(DebugMode - 1.0) < 0.5) {
        // Mode 1: the GEOMETRIC normal in view space (the normal map only where it is the geometry: MSN, above).
        fragColor = vec4(dbgNormal * 0.5 + 0.5, 1.0);
    }
    else if (abs(DebugMode - 2.0) < 0.5) {
        // Mode 2: tangents. Tangent space only.
        if (bModelSpace) {
            fragColor = noAplica;
        } else {
            fragColor = vec4(normalize(mv_tbn * vec3(1.0, 0.0, 0.0)) * 0.5 + 0.5, 1.0);
        }
    }
    else if (abs(DebugMode - 3.0) < 0.5) {
        // Mode 3: bitangents. Tangent space only.
        if (bModelSpace) {
            fragColor = noAplica;
        } else {
            fragColor = vec4(normalize(mv_tbn * vec3(0.0, 1.0, 0.0)) * 0.5 + 0.5, 1.0);
        }
    }
    else if (abs(DebugMode - 4.0) < 0.5) {
        // Mode 4: TBN error - the NIF's TBN against a Gram-Schmidt one, in the normal and in the light each gives along the rig's
        // directions. NOT APPLICABLE in model space: there is no TBN to compare. Like every view it keeps the frame's discards
        // and alpha test below (it used to return here and skip them).
        if (bModelSpace) {
            fragColor = noAplica;
        } else {
            vec3 Tm = normalize(mv_tbn * vec3(1.0, 0.0, 0.0));
            vec3 Bm = normalize(mv_tbn * vec3(0.0, 1.0, 0.0));
            vec3 Nm = normalize(mv_tbn * vec3(0.0, 0.0, 1.0));

            vec3 Tgs = normalize(Tm - Nm * dot(Nm, Tm));
            vec3 Bx  = normalize(cross(Nm, Tgs));
            float h  = sign(dot(Bm, Bx));
            mat3 tbn_fixed = mat3(Tgs, Bx * h, Nm);

            vec3 n_ts = vec3(0.0, 0.0, 1.0);
            if (bShowTexture && bNormalMap) {
                n_ts = editViewTangentNormal(normalTexel.rgb);   // the game's decode
            }
            vec3 nA = normalize(mv_tbn   * n_ts);
            vec3 nB = normalize(tbn_fixed * n_ts);

            float errN = 0.5 * length(nA - nB);

            float IA = max(dot(nA, lightFrontal), 0.0)
                     + max(dot(nA, lightDirectional0), 0.0)
                     + max(dot(nA, lightDirectional1), 0.0)
                     + max(dot(nA, lightDirectional2), 0.0);

            float IB = max(dot(nB, lightFrontal), 0.0)
                     + max(dot(nB, lightDirectional0), 0.0)
                     + max(dot(nB, lightDirectional1), 0.0)
                     + max(dot(nB, lightDirectional2), 0.0);

            float errL = abs(IA - IB);

            float E = clamp(max(errN, errL), 0.0, 1.0);

            float good = 1.0 - smoothstep(0.0, 0.15, E);
            float bad  = smoothstep(0.0, 0.15, E);
            float hvis = h * 0.5 + 0.5;

            fragColor = vec4(bad, good, hvis, 1.0);
        }
    }
    else if (abs(DebugMode - 5.0) < 0.5) {
        // Mode 5: THE RAW NORMAL MAP, as the sampler returns it: not decoded, no rebuilt Z, never through the TBN. Without a
        // normal map, the neutral plane (0.5, 0.5, 1.0) a tangent-space map holds where the surface does not deviate.
        fragColor = vec4(normalTexel.rgb, 1.0);
    }
}
//===================END DEBUG MODE=======================

	if (bHide)
		discard;
	if (bApplyZap && ZappedVert == 1)
		discard;

	if (!bWireframe)
	{
		// The output alpha the draw's blend reads: a lighting shape's material alpha (then the game's hair rule), an effect's 1.0 (the views
		// write no effect colour; user decisions 21-oct and 10-nov-2026).
		if (!bIsEffectShader)
			fragColor.a *= alpha;
		fragColor.a = editViewOutputAlpha(fragColor.a);
		// THE CUT OF THE SHAPE'S DEPTH IN THE FRAME. A shape the z-prepass draws: the prepass's fragments. Any other shape: its colour
		// pass's test (both engines discard if value < ref, the equality KEPT) on the game's tested value.
		if (bPrepassCut)
		{
			if (prepassKill)
				discard;
		}
		else if (colourPassTest && editViewColourPassKills(testTexel, fragColor.a))
			discard;
	}
}
"

    ''' <summary>The fragment stage of <paramref name="game"/>'s edit views.</summary>
    Friend Shared Function FragmentOf(game As Config_App.Game_Enum) As String
        If game = Config_App.Game_Enum.Skyrim Then Return FragmentHead & FragmentSsePrepassCut & FragmentSseNormal & GateSseAlphaTestMutants(FragmentSseAlphaTest) & FragmentMain
        Return FragmentHead & FragmentFo4PrepassCut & FragmentFo4Normal & FragmentFo4AlphaTest & FragmentMain
    End Function

    ''' <summary>DEBUG / GATE (ShadowGate --sse-effect-edit-frames, rev-13): Skyrim SE's test under the mutant sse-dbg-eff-computed-alpha - an effect in a debug
    ''' view cut by its computed alpha (the base texture's alpha times the material's against the threshold: the effect branch S2 retired) instead of the
    ''' test of its colour pass on the 1.0 the view writes (U5). (ShadowGate --ola-sse-s7) sse-debug-cut-one - a lighting shape tested on the alpha the view writes, 1.0 x
    ''' the material's, as before S7 F1b. The text unchanged otherwise.</summary>
    Private Shared Function GateSseAlphaTestMutants(text As String) As String
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("sse-dbg-eff-computed-alpha") Then
            Return text.Replace("	return 1.0;", "	return bIsEffectShader ? baseAlpha : 1.0;").Replace("		return outAlpha < alphaThreshold;", "		return texAlpha * alpha < alphaThreshold;")
        End If
        If Fo4GBufferConstants.GateMutantOn("sse-debug-cut-one") Then Return text.Replace("	if (bIsEffectShader)", "	if (true)")
#End If
        Return text
    End Function

    ' ---------------------------------------------------------------------------------------------------------------------
    ' The two specs (F9: ProgramCatalog and the slots read them)
    ' ---------------------------------------------------------------------------------------------------------------------

    Friend Shared ReadOnly SpecFo4 As ProgramSpec = SpecOf(VertexOf(Config_App.Game_Enum.Fallout4), FragmentOf(Config_App.Game_Enum.Fallout4))
    Friend Shared ReadOnly SpecSse As ProgramSpec = SpecOf(VertexOf(Config_App.Game_Enum.Skyrim), FragmentOf(Config_App.Game_Enum.Skyrim))

    ''' <summary>F9: the program already built from <paramref name="spec"/> (SpecFo4 / SpecSse).</summary>
    Friend Sub New(programId As Integer, spec As ProgramSpec)
        MyBase.New(programId, spec)
    End Sub
#If DEBUG Then
    ''' <summary>GATE ONLY (ShadowGate --sse-effect-wireframe's mutant): <paramref name="game"/>'s vertex stage with another fragment text (the gate declares
    ''' it, Gl43.GateHarnessText).</summary>
    Friend Sub New(game As Config_App.Game_Enum, gateFragment As String)
        MyBase.New(VertexOf(game), gateFragment)
    End Sub
#End If
End Class

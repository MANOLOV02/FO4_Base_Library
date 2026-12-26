' Version Uploaded of Fo4Library 3.2.0
Imports OpenTK.Graphics.OpenGL4
Imports OpenTK.Mathematics


''' <summary>EL FONDO RADIAL DEL PREVIEW, EN UN SOLO LUGAR.
''' <para>El GLSL de <c>backgroundAt()</c> lo comparten DOS programas: el quad de fondo
''' (<see cref="Background_Shader_Class"/>) y el piso (<c>Floor_Shader_Class.Fragment_Floor</c>), que se
''' funde contra el fondo en el horizonte. Si cada uno tuviera su copia, cambiar la curva en uno dejaria
''' una COSTURA visible en la linea donde el piso se funde — que es exactamente el defecto que este
''' Const compartido existe para hacer imposible.</para>
''' <para>El GLSL va en ASCII PURO y SIN COMILLAS DOBLES, como el resto del archivo: vive en un
''' <c>Const String</c> de VB y una comilla cierra el literal. El gate <c>glsl-ascii</c> lo cubre.</para>
''' </summary>
Friend Module BackgroundFadeSource

    ''' <summary>Declaracion de los uniforms del fondo + la funcion que lo evalua. Se INYECTA en los dos
    ''' fragments; por eso declara <c>backgroundColor</c> aca y no en el bloque de uniforms del piso.</summary>
    Friend Const Fade_Helper As String =
"
// ---- FONDO RADIAL ---------------------------------------------------------------------------
// backFade: -1..+1. En 0 el fondo es PLANO y vale exactamente backgroundColor en toda la pantalla
// (y ademas el quad ni se dibuja: ver PreviewControl.PaintBackground). Por encima de 0 las esquinas
// van a NEGRO, por debajo van a BLANCO. El centro conserva backgroundColor con cualquier fade.
// El radio se normaliza por SEMI-EJE, no por pixel: la iso-linea sigue la forma del viewport en vez
// de salir aplastada en un panel ancho. Y se divide por sqrt(2) para que la ESQUINA valga 1 exacto,
// que es lo que significa -al 100 % las esquinas quedan negras-.
uniform vec3 backgroundColor;
uniform float backFade;
uniform vec2 viewportSize;
// Se declara tambien en Vertex_Floor: un uniform puede declararse en los dos stages y linkea a uno solo.
uniform mat4 matView;
// NETO del rig en MUNDO (unitario) y DIRECCIONALIDAD del rig (0..1). Los dos los calcula
// ResolveFrameLights sobre las luces YA RESUELTAS -- o sea con follow-camera aplicado cuando la casilla
// esta prendida. Por eso aca no hay rama por ese setting: transformar por matView da una direccion de
// vista CONSTANTE al orbitar con la casilla prendida, y una que acompania al mundo con la casilla
// apagada. Los dos comportamientos salen de la misma cuenta.
// Se apunta al NETO y no a la key: si el fill pesa casi tanto, el punto claro va ENTRE las dos.
uniform vec3 netDirWorld;
uniform float rigDirectionality;
// True while the frame draws in D3D row order (the engine frame's D3D-order stage, both games; PreviewControl.SubirUniformsDeFondo): the window
// rows then count from the top and the background is a function of the display's rows, y = H - y.
uniform bool backgroundRowsD3D;

vec3 backgroundAt(in vec2 fragXYIn)
{
    vec2 fragXY = backgroundRowsD3D ? vec2(fragXYIn.x, viewportSize.y - fragXYIn.y) : fragXYIn;
    vec2 semi = max(viewportSize * 0.5, vec2(1.0));
    vec2 d = (fragXY - semi) / semi;
    float r = clamp(length(d) * 0.70710678, 0.0, 1.0);

    // FONDO DIRECCIONAL: el degradado se abre hacia donde esta la luz y se cierra del lado opuesto.
    // [!] SE DOBLA EL EXPONENTE, NO EL RADIO. pow(1, g) = 1 para cualquier g > 0, asi que las CUATRO
    // esquinas siguen valiendo exactamente 1 pase lo que pase con la direccion: +100 % sigue dando
    // esquinas negras exactas y -100 % blancas exactas. Lo unico que se mueve son las iso-lineas del
    // interior. Mover el CENTRO del radial en vez del exponente habria roto ese contrato.
    float gain = 1.0;
    if (rigDirectionality > 0.0)
    {
        vec2 netScreen = (matView * vec4(netDirWorld, 0.0)).xy;
        float nl = length(netScreen);
        if (nl > 0.00001)
        {
            // LA CANTIDAD NO ES UNA CONSTANTE: sale de cuanto se cancelan las luces entre si
            // (rigDirectionality) por cuanto de ese neto se PROYECTA en pantalla (nl, que es el seno del
            // angulo contra el eje de camara). Una luz que apunta justo a la camara no tiene direccion en
            // pantalla y no dobla nada -- eso es una ley, no un guard.
            float amount = rigDirectionality * nl;
            vec2 toPixel = d / max(length(d), 0.00001);
            float toward = dot(toPixel, netScreen / nl);
            // El signo del fade decide que significa -mas luz-: con fade > 0 (esquinas al negro) el lado
            // iluminado se oscurece MENOS; con fade < 0 (esquinas al blanco) blanquea MAS. En los dos
            // casos el fondo queda mas luminoso donde apunta la luz, que es la unica lectura coherente.
            gain = 1.0 + amount * toward * sign(backFade);
        }
    }

    float rd = pow(r, max(gain, 0.05));
    float t = smoothstep(0.0, 1.0, rd) * abs(backFade);
    vec3 target = (backFade >= 0.0) ? vec3(0.0) : vec3(1.0);
    return mix(backgroundColor, target, t);
}
"

    ''' <summary>Triangulo de pantalla completa SIN atributos: los tres vertices salen de
    ''' <c>gl_VertexID</c>. Por eso el draw es <c>DrawArrays(Triangles, 0, 3)</c> con un VAO vacio y no
    ''' hace falta ni VBO ni geometria. Un triangulo, no dos: evita la costura por la diagonal.</summary>
    Friend Const Vertex_Background As String =
"#version 430
" & Gl43.ClipGlsl & "
void main()
{
    vec2 p = vec2(float((gl_VertexID << 1) & 2), float(gl_VertexID & 2));
    gl_Position = gl43ClipToGl(vec4(p * 2.0 - 1.0, 0.0, 1.0));
}"

    Friend Const Fragment_Background As String =
"#version 430

out vec4 FragColor;
" & Fade_Helper & "
void main()
{
    FragColor = vec4(backgroundAt(gl_FragCoord.xy), 1.0);
}"

End Module

''' <summary>Programa del quad de fondo. Se dibuja SOLO cuando el fade no es 0.</summary>
Public Class Background_Shader_Class
    Inherits Shader_Base_Class
    ''' <summary>F9: the program's spec (ProgramCatalog and the slot read it).</summary>
    Friend Shared ReadOnly Spec As ProgramSpec = SpecOf(BackgroundFadeSource.Vertex_Background, BackgroundFadeSource.Fragment_Background)
    Sub New()
        MyBase.New(Spec)
    End Sub
    ''' <summary>F9: the program already built from Spec.</summary>
    Friend Sub New(programId As Integer)
        MyBase.New(programId, Spec)
    End Sub
End Class

Public Class Floor_Shader_Class
    Inherits Shader_Base_Class
    ''' <summary>THE DECLARED FLOOR'S EDGE (the floor's own law, its fade into the background before the finite square reads as a plate): 1 inside, falling
    ''' to 0 between 0.58 and 0.98 of the half side by the Chebyshev distance to the floor's centre (the world's origin, FloorRenderer). One text: the floor
    ''' (Fragment_Floor) and the ground receiver (AppShadowGlsl.Fragment_GroundShadow, shadows v3 §4.6: what falls outside the declared floor has no ground
    ''' to show on) read it.</summary>
    Friend Const FloorEdgeFadeGlsl As String = "
float floorEdgeFade(in vec2 xy, in float halfSize)
{
    float edgeCoord = max(abs(xy.x), abs(xy.y)) / max(halfSize, 0.001);
    return 1.0 - smoothstep(0.58, 0.98, edgeCoord);
}
"
    Friend Const Vertex_Floor As String =
"#version 430
" & Gl43.ClipGlsl & "layout(location = 0) in vec3 vertexPosition;

uniform mat4 matProjection;
uniform mat4 matView;
uniform mat4 matModel;

out vec3 worldPos;

void main()
{
    vec4 wp = matModel * vec4(vertexPosition, 1.0);
    worldPos = wp.xyz;
    gl_Position = gl43ClipToGl(matProjection * matView * wp);
}"

    Friend Const Fragment_Floor As String =
"#version 430

in vec3 worldPos;

uniform float tileStep;
uniform float floorHalfSize;
uniform vec3 backgroundLinear;
uniform vec3 groutColorLinear;
uniform vec3 cameraPosition;
uniform float floorExposure;
uniform vec3 ambientSky;
uniform vec3 ambientGround;
uniform vec3 lightDiffuse[4];
uniform vec3 lightDirection[4];
// true: the frame goes through the game's post (PostProcess.vb). The floor then writes its radiance in the
// scene space, premultiplied by its fade, and the fade as coverage: the post exposes, tonemaps and composites
// it over the background like the rest of the frame (floorExposure arrives as 1). false: the display target
// of a frame without post (post off, debug views): the floor applies the 2.3.8 tail (LegacyDisplaySource) and
// fades to the background itself.
uniform bool bHdrTarget;
// Exponent from the scene space to linear for the 2.3.8 curve: FO4 1 (linear scene), SSE 2.2 (raw scene).
// 2.3.8 fed the floor linear colours in both games (old Render.vb:6698). Shader_Base_Class.SceneToLinearExponent.
uniform float uSceneToLinear;

layout(location = 0) out vec4 FragColor;
layout(location = 1) out vec4 CoverageOut;
layout(location = 6) out vec4 AddedLightOut;
" & BackgroundFadeSource.Fade_Helper & LegacyDisplaySource.Tonemap_Glsl & FloorEdgeFadeGlsl & "

vec3 lightAt(in vec3 nrm, in vec3 viewDir, in float detail)
{
    vec3 diffuse = mix(ambientGround, ambientSky, clamp(nrm.z * 0.5 + 0.5, 0.0, 1.0));
    for (int i = 0; i < 4; ++i)
        diffuse += lightDiffuse[i] * max(dot(nrm, lightDirection[i]), 0.0);

    // One restrained key-light highlight is enough to read as tile without four pow calls per pixel.
    float keyNdl = max(dot(nrm, lightDirection[0]), 0.0);
    vec3 keyHalf = normalize(lightDirection[0] + viewDir);
    float highlight = pow(max(dot(nrm, keyHalf), 0.0), 36.0) * keyNdl;
    return diffuse + lightDiffuse[0] * highlight * (0.075 * detail);
}

void main()
{
    float safeStep = max(tileStep, 0.001);
    vec2 tile = worldPos.xy / safeStep;
    vec2 cell = fract(tile);
    vec2 cellId = floor(tile);
    vec2 edgeDistance = min(cell, 1.0 - cell);
    vec2 footprint = max(fwidth(tile), vec2(0.00001));
    float pixelSpan = max(footprint.x, footprint.y);

    // Three-stage LOD: relief and tile variation go first, then grout, then the whole floor merges
    // into the background. This avoids leaving a smooth lit plate after the tile pattern is gone.
    float detail = 1.0 - smoothstep(0.16, 0.62, pixelSpan);
    float pattern = 1.0 - smoothstep(0.38, 0.95, pixelSpan);
    float surfaceLod = 1.0 - smoothstep(0.70, 1.65, pixelSpan);
    float jointHalfWidth = 0.045;
    float nearestEdge = min(edgeDistance.x, edgeDistance.y);
    float aa = max(fwidth(nearestEdge), 0.0005);
    float joint = (1.0 - smoothstep(jointHalfWidth - aa, jointHalfWidth + aa, nearestEdge)) * pattern;

    // Signed bevel walls: opposite sides of a groove tilt in opposite directions.
    float wallT = clamp(nearestEdge / jointHalfWidth, 0.0, 1.0);
    float bevelBand = (1.0 - abs(wallT * 2.0 - 1.0)) * detail;
    vec2 bevel = vec2(0.0);
    if (edgeDistance.x < edgeDistance.y)
        bevel.x = sign(cell.x - 0.5) * bevelBand;
    else
        bevel.y = sign(cell.y - 0.5) * bevelBand;
    vec3 nrm = normalize(vec3(bevel * 0.68, 1.0));

    vec3 viewDir = normalize(cameraPosition - worldPos);
    vec3 lighting = lightAt(nrm, viewDir, detail);

    // Cheap stable seven-state variation. No texture, trigonometry or high-frequency random noise.
    float tileState = mod(cellId.x * 3.0 + cellId.y * 5.0, 7.0) / 6.0;
    float tileVariation = 1.0 + (tileState - 0.5) * (0.04 * pattern);
    vec3 tileLinear = backgroundLinear * lighting * floorExposure * tileVariation;
    vec3 groutLinear = groutColorLinear * lighting * floorExposure * 0.72;
    vec3 linearColor = mix(tileLinear, groutLinear, joint);
    // The narrow center is below both bevel walls. This contact occlusion makes the groove read as
    // recessed even under a nearly vertical rig, where the two wall normals alone are subtle.
    float grooveCore = (1.0 - smoothstep(0.0, jointHalfWidth * 0.30 + aa, nearestEdge)) * detail;
    linearColor *= mix(1.0, 0.48, grooveCore);

    // Grazing fade hides the projected horizon before the finite quad can read as a flat plate.
    // The floor stays opaque: it is mixed to the known clear color instead of using alpha blending.
    float grazingFade = smoothstep(0.012, 0.28, abs(viewDir.z));
    float edgeFade = floorEdgeFade(worldPos.xy, floorHalfSize);
    float floorFade = surfaceLod * grazingFade * edgeFade;
    if (bHdrTarget)
    {
        FragColor = vec4(linearColor * floorFade, 1.0);
        CoverageOut = vec4(floorFade, 0.0, floorFade, 0.0);   // W = K = its fade, no actor (SceneComposition)
        AddedLightOut = vec4(0.0);   // it replaces the scene: none of it is added light
        return;
    }
    vec3 displayColor = legacyLitDisplay(linearColor, uSceneToLinear);
    // EL FONDO SE EVALUA EN ESTE PIXEL, no como color plano: con el fade radial encendido el quad de
    // fondo detras del piso no es uniforme, y fundir contra una constante dejaba una COSTURA justo en
    // la banda del horizonte. Misma funcion, mismas coordenadas de pantalla, mismo resultado.
    FragColor = vec4(mix(backgroundAt(gl_FragCoord.xy), displayColor, floorFade), 1.0);
}"
    ''' <summary>F9: the program's spec (ProgramCatalog and the slot read it).</summary>
    Friend Shared ReadOnly Spec As ProgramSpec = SpecOf(Vertex_Floor, Fragment_Floor)
    Sub New()
        MyBase.New(Spec)
    End Sub
    ''' <summary>F9: the program already built from Spec.</summary>
    Friend Sub New(programId As Integer)
        MyBase.New(programId, Spec)
    End Sub
End Class

''' <summary>SSE invFrameBufferRange and THE OUTPUT TAIL OF THE SSE LIGHTING PS, in one place (SseBaseSurfaceSource.SurfaceFragment calls it; the
''' gate ShadowGate --lit-tail runs this same text). Tools/re-docs/RE_SSE_LIGHTING_PREPASS_FOGTAIL_2026-10-03.md 2.
''' ASCII only (GLSL).</summary>
Friend Module SseBaseSurfaceSource
    ''' <summary>THE LIGHT OF THE PLAIN SURFACE OF SKYRIM SE'S TRANSLUCENT DECALS' BASE (user decision 7-oct-2026; an app law), the one text
    ''' SurfaceFragment calls for the two types of decal: the rig's four directional lights' N.L (no specular, back, soft or rim light) plus the
    ''' app's hemisphere ambient. ASCII (GLSL).</summary>
    Friend Const Light_Glsl As String = "// THE BASE SURFACE'S LIGHT (SseBaseSurfaceSource): the rig's four directional lights' N.L plus the hemisphere ambient - sky from world
// up (+Z), ground from world down, blended by the up component of the normal in world space (worldUp). n and the light directions in one
// frame (SurfaceFragment: the rig's world frame).
// The including text declares frontal, directional0..2, ambientSky and ambientGround.
vec3 sseBaseSurfaceLight(in vec3 n, in vec3 lF, in vec3 l0, in vec3 l1, in vec3 l2, in float worldUp)
{
	vec3 d = max(dot(n, lF), 0.0) * frontal.diffuse;
	d += max(dot(n, l0), 0.0) * directional0.diffuse;
	d += max(dot(n, l1), 0.0) * directional1.diffuse;
	d += max(dot(n, l2), 0.0) * directional2.diffuse;
	return d + mix(ambientGround, ambientSky, clamp(worldUp * 0.5 + 0.5, 0.0, 1.0));
}
"

    ''' <summary>S7 F3: what the surface feet write for SurfaceFragment, one text for the two feet (SseLightingSource.AppSurfaceVertexFoot and
    ''' SseEffectSource.AppSurfaceVertexFoot, both generated). ASCII (GLSL).</summary>
    Friend Const SurfaceVertexOut_Glsl As String = "// What the base surface's fragment reads (SseBaseSurfaceSource.SurfaceFragment).
out mat3 appNormalToWorld;   // the normal m the engine's PS starts from -> the rig's world: n = appNormalToWorld * m
out vec2 appNormalMapUv;     // the uv the PS samples t0 and t1 at
out vec3 appViewWorld;       // the view vector, world (read by the snow's rim only)
"

    ''' <summary>THE BASE SURFACE OF A SKYRIM SE TRANSLUCENT DECAL, ONE fragment for its two types (S7 F3), behind the decal's own engine VS with its surface foot, so its position is the one of the decal's
    ''' depth and colour draws. The plain surface of the user's decision of 7-oct-2026: albedo = the preview's background at the pixel, normal = the GEOMETRIC
    ''' normal, light = Light_Glsl, the lighting tail without specular, the mask / weight views, post off the 2.3.8 display law of a lit surface, opacity
    ''' uBaseOpacity: 0 -&gt; 1, 1 -&gt; the alpha the decal's depth draw wrote with the engine's PS (tBaseAlpha: RenderableMesh.DecalBaseOpacity; RGBA32F, the
    ''' shader's float alpha: the blend of the target clamps it or not, GL 4.6 17.3.6).
    ''' <para>The normal is the one the engine's PS builds (SseLightingSource): n = rows . m, with m the texel of t1 decoded .xzy * 2 - 1 when the technique has
    ''' model space normals (PS rec4029 L61-70, rec4028 L55-59: the map's normal IS the geometry's) and m = (0, 0, 1) otherwise (PS rec4027 L59-64: the normal
    ''' column of the tangent frame, the map left out). No fragment of the engine flips it on a back face; the base does, for a two-sided material, as before S7.</para>
    ''' <para>A snow technique also writes its o3 (technique bit 21; PS rec4435 L136-142, L169: dot(rim, (0.3, 0.59, 0.11)), t0.a). RenderableMesh.DrawSseBaseSurface
    ''' draws it; the programs: SseEnginePrograms.LightingSurfaceSpec / EffectSurfaceSpec. ASCII (GLSL).</para></summary>
    Friend Const SurfaceFragment As String = "#version 430
// THE BASE SURFACE OF A SKYRIM SE TRANSLUCENT DECAL (SseBaseSurfaceSource.SurfaceFragment).
" & BackgroundFadeSource.Fade_Helper & LegacyDisplaySource.Tonemap_Glsl & SseLitTailSource.Tail_Glsl & "
in mat3 appNormalToWorld;
in vec2 appNormalMapUv;
in vec3 appViewWorld;
in float maskFactor;
in vec3 weightColor;
struct DirectionalLight
{
    vec3 diffuse;
    vec3 direction;
};
uniform DirectionalLight frontal;
uniform DirectionalLight directional0;
uniform DirectionalLight directional1;
uniform DirectionalLight directional2;
uniform vec3 ambientSky;
uniform vec3 ambientGround;
uniform bool bDoubleSided;
uniform bool bModelSpace;             // the technique has model space normals (technique bit 2); never set for an effect
uniform bool bSseSnow;                // the technique is the snow's (technique bit 21); never set for an effect
uniform vec4 SnowRimLightParameters;  // cb1[13] of the snow PS, by the engine's name (RenderableMesh.BindSseLitPass writes it)
uniform bool bShowMask;
uniform bool bShowWeight;
uniform bool bLegacyDisplay;
uniform float uSceneToLinear;
uniform int uBaseOpacity;
layout(binding = 0) uniform sampler2D tBase;       // t0 of the lighting PS: its alpha, the snow's o3.y
layout(binding = 1) uniform sampler2D tNormal;     // t1 of the lighting PS: read only with model space normals
layout(binding = 2) uniform sampler2D tBaseAlpha;  // DecalBaseTarget.AlphaTexture
layout(location = 0) out vec4 fragColor;
" & SceneComposition.DrawFoot_Sse_Glsl & "layout(location = 4) out vec4 snowSpecAlphaOut;
" & Light_Glsl & "void main()
{
    vec3 m = bModelSpace ? texture(tNormal, appNormalMapUv).xzy * 2.0 - 1.0 : vec3(0.0, 0.0, 1.0);
    vec3 n = normalize(appNormalToWorld * m);
    if (bDoubleSided && !gl_FrontFacing) n = -n;
    vec3 lit = backgroundAt(gl_FragCoord.xy) * sseBaseSurfaceLight(n, normalize(frontal.direction), normalize(directional0.direction),
                                                                   normalize(directional1.direction), normalize(directional2.direction), n.z);
    vec3 c = sseLitOutput(lit, vec3(0.0), 1.0, sseLitTailZ);
    if (bSseSnow)
    {
        // The surface has one normal: the engine's two, the geometry's (y) and the map's (z), are it.
        float nv = clamp(dot(n, normalize(appViewWorld)), 0.0, 1.0);
        float rim = (SnowRimLightParameters.w > 0.00001 ? SnowRimLightParameters.x : 0.0)
            * pow(1.0 - nv, SnowRimLightParameters.y) * pow(1.0 - nv, SnowRimLightParameters.z);
        snowSpecAlphaOut = vec4(dot(vec3(rim), vec3(0.3, 0.59, 0.11)), texture(tBase, appNormalMapUv).a, 0.0, 0.0);
    }
    if (bShowMask) c *= maskFactor;
    if (bShowWeight) c *= weightColor;
    if (bLegacyDisplay) c = legacyLitDisplay(c, uSceneToLinear);
    float a = (uBaseOpacity == 0) ? 1.0 : texelFetch(tBaseAlpha, ivec2(gl_FragCoord.xy), 0).a;
    fragColor = vec4(c, a);
    appCoverage(fragColor);
}
"
End Module

Friend Module SseLitTailSource
    Friend Const Tail_Glsl As String = "
// invFrameBufferRange k (BSShaderManager::State+0x9C, Address Library 390951; world value 1/1.2, .data 0x1420D694C).
// Effect PS: the VS passes it (cb0[1].w -> TEXCOORD5) and 3207 of the 3216 effect PS multiply rgb by it - all but the
// MULTBLEND (7) and MULTBLEND_DECAL (2) ones; alpha untouched (Tools/re-docs/RE_EFFECT_PARTICLE_ENVCUBE_2026-10-03.md
// Q3). Lighting PS: cb0[0].w (0x14154C010), read by sseLitTailStage.
uniform float sseInvFramebufferRange;
// The two clamps of the lighting tail, both written by SetupTechnique 0x141547D20 (0x141548619..656; Render.vb
// SseLightingOutputClamp*): cb0[1].x = fLightingOutputColourClampPostLit, cb0[1].z = fLightingOutputColourClampPostSpec.
uniform float sseLitClampPostLit;
uniform float sseLitClampPostSpec;
// Technique bit 9 SPECULAR (SLSF1 Specular or SLSF2 Multi_Index_Snow, 0x14151A9A2..A9BB, or the snow technique,
// 0x14151AAF0; SseRenderPassLaw.SpecularTechnique): the PS runs the tail in TWO stages, otherwise in ONE (sseLitOutput
// below). The cache also holds two-stage PS for bit 17 AMBIENT_SPECULAR and technique 14; the engine never reaches them
// without bit 9 (SseRenderPassLaw.SpecularTechnique).
uniform bool bSseSpecularTech;
// Z of the tail = cb12[42].z of the list the shape is drawn in: 0 in the opaque world pass (render flags 0x41 / 0x51),
// 1 in the alpha finish's lists 7 (group 9) and 0x10 (group 1, the translucent lighting pass), which are drawn with
// flags | 4 (0x14151F87E..F88C, 0x14151FB80; Tools/re-docs/RE_SSE_PASS_GROUPS_DEPTH_2026-10-03.md 3). Render.vb
// SseLitTailZ decides it per shape.
uniform float sseLitTailZ;

// The tail of all 6924 SSE lighting PS, in the bytecode's order. One STAGE (sseLitTailStage):
//   t = x - f*k ; m = min(t*Y + C, x)
// x = the colour so far, f = lerp(x, COLOR1.rgb, COLOR1.a) (the fog), Y = cb12[42].y = (flags & 2) ? 0 : 1,
// Z = cb12[42].z = (flags & 4) ? 1 : 0 (0x14100AE80). World render: Y = 1 in every list (bit 1 never set).
// The whole tail (sseLitOutput); lit = albedo * S (+ the envmap term), spec = the accumulated specular:
//   no SPECULAR (PS 0x00000001, rec 4027): out = m(lit, PostLit) - t*Y*Z
//   SPECULAR    (PS 0x00000201, rec 4030): A = m(lit, PostLit), NO Z term ; B = A + spec ;
//                                          out = m(B, PostSpec) - tB*Y*Z
//   (`mad r1, r1, cb12[42].y, cb0[1].x ; min r0, r0, r1 ; mad r0, r3, cb1[4].xyz, r0 ; ... ;
//   mad r1, r1, cb12[42].y, cb0[1].z ; min r0, r0, r1 ; mad r1, -r3, cb12[42].z, r0`.)
vec3 sseLitTailStage(vec3 x, vec3 f, float Y, float C, out vec3 tY)
{
	tY = (x - f * sseInvFramebufferRange) * Y;
	return min(tY + vec3(C), x);
}

// No fog in the preview (user decision, 3-oct-2026): f = the colour of each stage.
vec3 sseLitOutput(vec3 lit, vec3 spec, float Y, float Z)
{
	vec3 tY;
	vec3 a = sseLitTailStage(lit, lit, Y, sseLitClampPostLit, tY);
	if (!bSseSpecularTech)
		return a - tY * Z;
	vec3 b = a + spec;
	vec3 o = sseLitTailStage(b, b, Y, sseLitClampPostSpec, tY);
	return o - tY * Z;
}
"
End Module

''' <summary>THE DISPLAY CURVE OF 2.3.8 (Hable, A..F = .15/.50/.10/.20/.02/.30) and its lit tail, in ONE place (each
''' fragment keeps its own effect tail, since 2.3.8 treated the effect differently per game). It is NOT the
''' engine: the game tonemaps in its post (PostProcess.vb). It is the law of the frames that do not go through
''' that post - the floor of a direct frame and the post-off tail of the base surface of Skyrim SE's translucent decals and of Fallout 4's direct resolve
''' (Fo4DeferredTargets) - and it is
''' the curve those frames had in 2.3.8 (user decision, 2-oct-2026). ASCII only, no double quotes.</summary>
Friend Module LegacyDisplaySource
    Friend Const Tonemap_Glsl As String = "
vec3 tonemap(in vec3 x)
{
    const float A = 0.15;
    const float B = 0.50;
    const float C = 0.10;
    const float D = 0.20;
    const float E = 0.02;
    const float F = 0.30;
    return ((x * (A * x + C * B) + D * E) / (x * (A * x + B) + D * F)) - E / F;
}

// THE 2.3.8 DISPLAY TAIL OF A LIT VALUE: 2.3.8 shaded lit surfaces and the floor in LINEAR, tonemapped them with
// Hable / Hable(1) and encoded 1/2.2 - with the engine's encode token (rec3648 L38, Shader_Base_Class.EngineGammaEncodeGlsl;
// user decision 30-oct, S0-E P1). toLinear = exponent from the current scene space to linear: 1 for FO4
// (linear scene), 2.2 for SSE (raw scene).
vec3 legacyLitDisplay(in vec3 x, in float toLinear)
{
    vec3 lin = pow(max(x, vec3(0.0)), vec3(toLinear));
    return pow(max(tonemap(lin) / tonemap(vec3(1.0)), vec3(0.0)), vec3(" & Shader_Base_Class.EngineGammaEncodeGlsl & "));
}
"
End Module

''' <summary>Receptor de sombra del SUELO ("shadow catcher"): un quad en el plano del piso que NO pinta
''' superficie, solo OSCURECE lo que ya haya detras segun la sombra que le llega.
'''
''' <para>EL BLEND ES MULTIPLICATIVO (<c>ZERO, SRC_COLOR</c> ⇒ <c>resultado = destino x fuente</c>), no
''' alpha sobre negro. La diferencia importa: el previewer no tiene suelo real, asi que detras del quad
''' puede haber el color de fondo, la grilla, o nada — pintar "negro con alpha" tine el fondo de un color
''' que el usuario eligio. Multiplicar lo OSCURECE sea cual sea, que es lo que hace una sombra.</para>
'''
''' <para>El quad se desvanece en el borde (<c>smoothstep</c> sobre el radio) para que no se lea como una
''' chapa rectangular apoyada en el aire.</para></summary>
Friend Module GroundShadowShaderSource

    Friend Const Vertex_Ground As String = "
#version 430
" & Gl43.ClipGlsl & "layout(location = 0) in vec2 aCorner;   // unit quad, [-1..1] on both axes

uniform mat4 matViewProj;      // camera view * projection (same convention as the rest of the render)
uniform vec3 uGroundCenter;    // world-space centre of the catcher
uniform vec3 uGroundCenterRel; // the same centre relative to the frame's eye, in double and rounded once (E-F0-4)
uniform vec2 uGroundHalf;      // world-space half-extents, per axis

out vec3 gWorldPos;
out vec3 gRel;
out vec2 gLocal;

void main(void)
{
	gLocal = aCorner;
	gWorldPos = uGroundCenter + vec3(aCorner * uGroundHalf, 0.0);
	gRel = uGroundCenterRel + vec3(aCorner * uGroundHalf, 0.0);
	gl_Position = gl43ClipToGl(matViewProj * vec4(gWorldPos, 1.0));
}
"

    ''' <summary>ShadowMapMath.GroundFadeStart as a GLSL literal: its G9 decimal (9 significant digits round-trip a binary32, IEEE
    ''' 754-2019 5.12.2; the GLSL conversion is correctly rounded, GLSL 4.60 4.1.4), so the shader's float IS the constant's. ASCII.
    ''' A function, not a field: module fields initialise in textual order and the ground receiver (AppShadowGlsl.Fragment_GroundShadow) reads it.</summary>
    Friend Function GroundFadeStartGlsl() As String
        Return ShadowMapMath.GroundFadeStart.ToString("G9", Globalization.CultureInfo.InvariantCulture)
    End Function
End Module

''' <summary>Programa del receptor de suelo (shadows v3 §4.6: AppShadowGlsl.Fragment_GroundShadow over a D16 map).</summary>
Public Class Ground_Shadow_Shader_Class
    Inherits Shader_Base_Class
    ''' <summary>F9: the program's spec (ProgramCatalog and the slot read it).</summary>
    Friend Shared ReadOnly Spec As ProgramSpec = SpecOf(GroundShadowShaderSource.Vertex_Ground, AppShadowGlsl.Fragment_GroundShadow)
    Sub New()
        MyBase.New(Spec)
    End Sub
    ''' <summary>F9: the program already built from Spec.</summary>
    Friend Sub New(programId As Integer)
        MyBase.New(programId, Spec)
    End Sub
#If DEBUG Then
    ''' <summary>DEBUG ONLY (ShadowGate [suelo-capa-muerta] mutants, ola 9): the ground catcher with another fragment text (the gate
    ''' declares it, Gl43.GateHarnessText).</summary>
    Friend Sub New(gateFragment As String)
        MyBase.New(GroundShadowShaderSource.Vertex_Ground, gateFragment)
    End Sub
#End If
End Class

''' <summary>Las vistas de depuracion del fragment shader. Cada valor es el numero que el bloque
''' <c>DEBUG MODE</c> compara adentro del GLSL, en los DOS juegos: <c>Shader_Class_EditView.FragmentMain</c> (linea del
''' <c>if (DebugMode &gt; 0.0)</c>).
''' <para>⛔ LOS NUMEROS SON EL CONTRATO CON EL GLSL. El uniform <c>DebugMode</c> es un <c>float</c> y el
''' shader decide con <c>abs(DebugMode - N) &lt; 0.5</c>: renumerar o reordenar este enum cambia lo que
''' dibuja cada opcion, sin error de compilacion y sin que nada falle. Agregar una vista nueva es UNA
''' rama de GLSL en <c>FragmentMain</c> mas el item del combo en <c>LightRigForm</c>.</para></summary>
Public Enum ShaderDebugView
    ''' <summary>Render normal. Es el UNICO valor con el que el bloque de debug no corre: el GLSL entra
    ''' con <c>if (DebugMode &gt; 0.0)</c>.</summary>
    None = 0
    ''' <summary>La normal interpolada, en espacio de vista, mapeada de -1..1 a RGB.</summary>
    Normals = 1
    ''' <summary>La tangente, en espacio de vista, mapeada a RGB.</summary>
    Tangents = 2
    ''' <summary>La bitangente, en espacio de vista, mapeada a RGB.</summary>
    Bitangents = 3
    ''' <summary>Rojo/verde = cuanto difiere la TBN del NIF de una TBN re-ortogonalizada por
    ''' Gram-Schmidt; azul = el signo de la handedness.</summary>
    TbnError = 4
    ''' <summary>La textura de normales CRUDA, tal cual se muestrea.</summary>
    NormalMap = 5
    ''' <summary>shadows v3 §10.6: the key light's channel of the frame's shadow visibility target, as grey (a FRAME view: ShaderDebugViewLaw.IsFrameView).</summary>
    ShadowKey = 6
    ''' <summary>shadows v3 §10.6: the left fill light's channel, as grey (a frame view).</summary>
    ShadowFillLeft = 7
    ''' <summary>shadows v3 §10.6: the right fill light's channel, as grey (a frame view).</summary>
    ShadowFillRight = 8
    ''' <summary>shadows v3 §10.6: the back light's channel, as grey (a frame view).</summary>
    ShadowBack = 9
    ''' <summary>shadows v3 §10.6 (user decision 29-nov ~11:35): the four lights at once - key red, left fill green, right fill blue, and the back light as a
    ''' grey diagonal hatch on top where it is in shadow (the hatch's strength 1 - V_back), so no colour is confused (a frame view).</summary>
    ShadowAll = 10
End Enum

''' <summary>THE TWO KINDS OF DEBUG VIEW (shadows v3 §10.6), one owner: a SHADER view (Normals .. NormalMap) changes each shape's program and takes the frame out
''' of the game's (the edit views' frame: no prepass, no engine lit frame, its DebugMode block); a FRAME view (ShadowKey .. ShadowAll) leaves the game's frame
''' whole - visibility pass included - and only replaces the presented image with a channel of the shadow visibility target at the end (PreviewControl's
''' ShadowVisibilityView pass). Everything that decides the frame from the debug view reads <see cref="ShaderView"/>.</summary>
Public Module ShaderDebugViewLaw
    ''' <summary>Is <paramref name="v"/> a frame view (ShadowKey .. ShadowAll)?</summary>
    Public Function IsFrameView(v As ShaderDebugView) As Boolean
#If DEBUG Then
        ' the mutant of ShadowGate --shadow-debug-view (v3 §11.9 debugview-shader-view): the frame views taken as shader views
        If Fo4GBufferConstants.GateMutantOn("debugview-shader-view") Then Return False
#End If
        Return v >= ShaderDebugView.ShadowKey AndAlso v <= ShaderDebugView.ShadowAll
    End Function

    ''' <summary>THE SHADER VIEW THE FRAME DRAWS WITH: the process's debug view (Shader_Base_Class.DebugView), None for a frame view. The one reader of the frame's
    ''' predicates (FrameSseEngineLit, FrameUsesFo4Deferred, FramePrepassRuns' inputs, FramePostOn, the D3D rows of the views) and of the programs' DebugMode.</summary>
    Public ReadOnly Property ShaderView As ShaderDebugView
        Get
            Dim v = Shader_Base_Class.DebugView
            Return If(IsFrameView(v), ShaderDebugView.None, v)
        End Get
    End Property

    ''' <summary>The frame view's channel of the visibility target: 0..3 for key, left fill, right fill, back (ShadowMapMath.LuzDelRig's order), 4 = the four at once
    ''' (ShadowAll); -1 when <paramref name="v"/> is no frame view.</summary>
    Public Function FrameViewChannel(v As ShaderDebugView) As Integer
        If Not IsFrameView(v) Then Return -1
        Return CInt(v) - CInt(ShaderDebugView.ShadowKey)
    End Function
End Module

Public MustInherit Class Shader_Base_Class
    Implements IDisposable

    Private disposedValue As Boolean

    Private program As Integer

#If DEBUG Then
    ''' <summary>El id del programa GL. Friend y de SOLO LECTURA: lo consume el arnes Tools/ShadowGate
    ''' para verificar que el GLSL LINKEO de verdad — un shader que no compila deja esto en 0 y el render
    ''' se degrada en silencio (el error va por Logger, apagado en Release). No cambia la API distribuida.</summary>
    Friend ReadOnly Property ProgramId As Integer
        Get
            Return program
        End Get
    End Property
#End If

    ' Método público para liberar recursos.
    Private ReadOnly UniformLocationCache As New Dictionary(Of String, Integer)
    Public Sub Dispose() Implements IDisposable.Dispose
        Dispose(disposing:=True)
        GC.SuppressFinalize(Me)
    End Sub

    Protected Overridable Sub Dispose(disposing As Boolean)
        If Not disposedValue Then
            If program > 0 And disposing Then
                UniformLocationCache.Clear()
                GL.DeleteProgram(program)
#If DEBUG Then
                PreviewControl.GateProg(Me.GetType().Name, False)
#End If
                program = 0
            End If
        End If
        disposedValue = True
    End Sub

    Protected Overrides Sub Finalize()
        Dispose(disposing:=False)
        MyBase.Finalize()
    End Sub

    ''' <param name="TransformFeedbackVaryings">GATE ONLY (ShadowGate G5b): the outputs the program captures by transform feedback,
    ''' interleaved (OpenGL 4.6 11.1.2.1: declared before the link).</param>
    ''' <summary>F9: the spec of a vertex + fragment (+ tessellation) program - the one place a class pairs its texts.</summary>
    Friend Shared Function SpecOf(VertexShaderSource As String, FragmentShaderSource As String, Optional TessControlSource As String = Nothing,
                                  Optional TessEvaluationSource As String = Nothing, Optional TransformFeedbackVaryings As String() = Nothing,
                                  Optional DerivativeHint As HintMode = HintMode.DontCare) As ProgramSpec
        ' A class's Spec is a shared field: a text field declared after it would still be Nothing here (VB initialises shared fields in
        ' text order) - said, not built with half a program.
        If VertexShaderSource Is Nothing OrElse FragmentShaderSource Is Nothing Then Throw New ArgumentNullException(If(VertexShaderSource Is Nothing, NameOf(VertexShaderSource), NameOf(FragmentShaderSource)))
        Dim stages As New List(Of (Type As ShaderType, Source As String)) From {(ShaderType.VertexShader, VertexShaderSource),
                                                                             (ShaderType.FragmentShader, FragmentShaderSource)}
        If TessControlSource IsNot Nothing Then stages.Add((ShaderType.TessControlShader, TessControlSource))
        If TessEvaluationSource IsNot Nothing Then stages.Add((ShaderType.TessEvaluationShader, TessEvaluationSource))
        Return New ProgramSpec(stages, TransformFeedbackVaryings, DerivativeHint)
    End Function

    ''' <summary>F9: the spec of a compute program.</summary>
    Friend Shared Function ComputeSpecOf(computeShaderSource As String) As ProgramSpec
        Return New ProgramSpec(New List(Of (Type As ShaderType, Source As String)) From {(ShaderType.ComputeShader, computeShaderSource)})
    End Function

    ''' <summary>F9 r2 §1.2: the program <paramref name="programId"/>, already built from <paramref name="spec"/> (by the builder or by
    ''' ProgramCompiler.Build), wrapped - no GL call here.</summary>
    Private Protected Sub New(programId As Integer, spec As ProgramSpec)
        program = programId
#If DEBUG Then
        PreviewControl.GateProg(Me.GetType().Name, True)
#End If
        HasTessellation = spec.Stages.Any(Function(s) s.Type = ShaderType.TessControlShader)
    End Sub

    ''' <summary>The program of <paramref name="spec"/>, built now in the current context (ProgramCompiler.Build).</summary>
    Private Protected Sub New(spec As ProgramSpec)
        Me.New(ProgramCompiler.Build(spec), spec)
    End Sub

    Public Sub New(VertexShaderSource As String, FragmentShaderSource As String, Optional TessControlSource As String = Nothing,
                   Optional TessEvaluationSource As String = Nothing, Optional TransformFeedbackVaryings As String() = Nothing,
                   Optional DerivativeHint As HintMode = HintMode.DontCare)
        ' Ola 2: the engine's HS / DS of a tessellated technique (0x14181D4A0 binds them; topology 0x23, 0x14181D60E) - SpecOf.
        Me.New(SpecOf(VertexShaderSource, FragmentShaderSource, TessControlSource, TessEvaluationSource, TransformFeedbackVaryings, DerivativeHint))
    End Sub
    ''' <summary>The program draws GL_PATCHES of 3 control points (D3D11_PRIMITIVE_TOPOLOGY 0x23).</summary>
    Public ReadOnly Property HasTessellation As Boolean

    ''' <summary>A compute program (one stage), with the same build (ProgramCompiler) and uniform API.</summary>
    Protected Sub New(computeShaderSource As String)
        Me.New(ComputeSpecOf(computeShaderSource))
    End Sub

    Public Sub Use()
        Gl43.UseProgram(program)
    End Sub
    Private Function GetUniformLocationCached(name As String) As Integer
        Dim loc As Integer
        If UniformLocationCache.TryGetValue(name, loc) Then Return loc

        loc = GL.GetUniformLocation(program, name)
        UniformLocationCache(name) = loc
        Return loc
    End Function

    ''' <summary>LA VISTA DE DEPURACION DEL SHADER: UNA SOLA PARA TODO EL PROCESO Y PARA LOS DOS JUEGOS.
    ''' La sube <c>PreviewControl.ApplyMaterial</c> al uniform <c>DebugMode</c> y la elige el usuario en el
    ''' combo "Shader debug view" de la pestana Rendering de <c>LightRigForm</c>.
    ''' <para>⛔ <c>Shared</c> A PROPOSITO, Y ESO ARREGLA UN DEFECTO. Antes era un campo de INSTANCIA
    ''' (<c>Public Debugmode As Integer</c>) y el unico que lo escribia —el atajo F1..F5 de Wardrobe
    ''' Manager, y solo bajo <c>#If DEBUG</c>— lo hacia sobre <c>CurrentShader</c>, o sea sobre el programa
    ''' del JUEGO ACTIVO. Como el programa de cada juego es otra instancia,
    ''' con su propio campo, cambiar de juego dejaba la vista atras sin decir nada.
    ''' Compartida, la eleccion vale para los dos, que es lo que el combo promete.</para>
    ''' <para>NO SE PERSISTE, y es deliberado: no vive en <c>Config_App</c> ni en ningun archivo. Arranca
    ''' en <see cref="ShaderDebugView.None"/> en cada corrida y el boton "Reset rendering to defaults" la
    ''' devuelve a None. Es una ayuda de inspeccion, no un ajuste del usuario.</para>
    ''' <para>ALCANCE, MEDIDO Y NO SUPUESTO. Lo leen <c>ApplyMaterial</c> (el uniform <c>DebugMode</c>),
    ''' <c>PreviewModel.FrameUsesFo4Deferred</c> (un cuadro FO4 con vista de depuracion no es el diferido: lo dibuja
    ''' <c>Shader_Class_EditView</c>) y <c>PreviewControl.FramePostOn</c> (sin post), todos bajo <c>RenderScene</c>
    ''' —su unico camino de entrada—, que no se llama desde ningun camino de bake. EL BAKE NO PASA POR ACA: <c>BakeAllRunner</c> crea un <c>PreviewControl</c> solo
    ''' para tener contexto GL, le PARA el <c>RenderTimer</c> ("no queremos renders del control") y compone
    ''' contra FBOs con los shaders propios de <c>FaceTintCompositor</c>, que no tienen este uniform. Lo
    ''' que SI la ve es <c>CaptureBitmap</c> —los dos "Save render screenshot" y la captura opcional del
    ''' wizard de FOMOD—, y eso es correcto: las tres capturan lo que la pantalla esta mostrando.</para>
    ''' </summary>
    Public Shared Property DebugView As ShaderDebugView = ShaderDebugView.None

    ''' <summary>Luma Rec.709 de un color de luz. UNA sola definicion: la comparten el auto-exposure del
    ''' piso (<c>floorExposure</c>) y la direccionalidad del rig que consume el fondo. Tener dos copias de
    ''' estos tres pesos es como empiezan a divergir dos partes del mismo cuadro.</summary>
    Public Shared Function Luma(v As Vector3) As Single
        Return v.X * 0.2126F + v.Y * 0.7152F + v.Z * 0.0722F
    End Function

    Public Shared Function Color_to_Vector(color As Color) As Vector3
        Return New Vector3(color.R / 255.0F, color.G / 255.0F, color.B / 255.0F)
    End Function

    ''' <summary>THE ENGINE'S COLOUR GAMMA: the FLOAT 2.2f at 0x14247D3B8 (0x400CCCCD = 2.2000000476837158203125). Every
    ''' powf(colour, 2.2) of Fallout 4's material and geometry setup loads it and calls powf 0x1422C47F8: the effect base colour
    ''' (0x142225AA8..AD8), the skin tint (0x142206AA2), the emissive (0x142207459, the same register of that function) and the sun
    ''' (0x142226589). Ola 9 (decision del usuario 29-oct): the ONE owner of that exponent; Math.Pow widens it to CDbl(2.2F), not to
    ''' the decimal 2.2 (up to 2 ulp apart, ParityGate effect-engine-law / effect-vs-key-law).
    ''' <para>The same binary32 DECODES in the engine's shaders (Shaders011.fxp, the one shader file of Fallout 4 and of its Creation
    ''' Kit; S0-E, X20): BSFaceCustomizationShader's PS rec3582, the soft-light log * 2.2 * exp (L1370 L1437 L1522 L1589 L1674 L1741
    ''' L1826 L1893); the G-buffer VS rec2288 L120 and the effect PS rec513 L33, the vertex colour's law. And in the Creation Kit's
    ''' facetint builder: CreationKit.exe FUN_140ED6820 decodes every tint colour byte with powf(byte / 255, [0x142FA9864] =
    ''' 0x400CCCCD) (CreationKit.exe 0x140ED6D88 loads it, 0x140ED744F..0x140ED7491 pass it to powf 0x142D78172).
    ''' FastPow.G22 reads it from here; the app's GLSL from <see cref="EngineGammaGlsl"/>.</para></summary>
    Public Const EngineGamma As Single = 2.2F

    ''' <summary>THE ENGINE'S GAMMA ENCODE (linear -&gt; gamma 2.2), the binary32 token 0x3EE8BA2F (0.4545454680919647216796875) that
    ''' the engine's shaders multiply between log and exp (Shaders011.fxp, SHA-256 13569a49..., the only file of Fallout4 -
    ''' Shaders.ba2, which Fallout4.exe and CreationKit.exe both load as 'SHADERSFX/Shaders%03u.fxp' with version 11: CreationKit.exe
    ''' global 0x143C72D24 read at 0x142BDE7DB, Fallout4.exe global 0x142F97550 read at 0x142180E48):
    ''' BSFaceCustomizationShader's PS rec3582 (59 components: the coverage pow(mask, 1/2.2) L1308 L1316 L1468 L1620 L1772, the
    ''' soft-light encodes, the diffuse output o0 = pow(acc, 1/2.2) L1974) and GammaCorrectLUT's PS rec3648 L38 (the post's
    ''' g = pow(c, 1/2.2), PostProcess.Fragment_PostFo4). A token of its OWN, written by its bits: NOT 1 / <see cref="EngineGamma"/>
    ''' (1.0F / 2.2F rounds to 0x3EE8BA2E) and NOT the decimal the disassembler prints (l(0.454545) is 0x3EE8BA1F).</summary>
    Public Const EngineGammaEncodeBits As Integer = &H3EE8BA2F

    ''' <summary><see cref="EngineGammaEncodeBits"/> as the binary32 it is. FastPow.InvG22 reads it from here.</summary>
    Public Shared ReadOnly EngineGammaEncode As Single = BitConverter.Int32BitsToSingle(EngineGammaEncodeBits)

    ''' <summary><see cref="EngineGamma"/> as the GLSL expression of its bits (the uintBitsToFloat form of the transcriptions'
    ''' FO4_L_ macros: no decimal printing in between). A Const, so the shader texts that are Consts (and the readers of the VB
    ''' source, Tools/FabricGen vbglsl) concatenate it; ParityGate facetint-compose-exponents proves it is the same bits.</summary>
    Public Const EngineGammaGlsl As String = "uintBitsToFloat(0x400CCCCDu)"

    ''' <summary><see cref="EngineGammaEncode"/> as the GLSL expression of its bits (see <see cref="EngineGammaGlsl"/>).</summary>
    Public Const EngineGammaEncodeGlsl As String = "uintBitsToFloat(0x3EE8BA2Fu)"

    ''' <summary>powf(x, <see cref="EngineGamma"/>) as the engine computes it, rounded to binary32.</summary>
    Public Shared Function EnginePowGamma(x As Single) As Single
        Return CSng(Math.Pow(x, EngineGamma))
    End Function

    ''' <summary>Color sRGB-&gt;lineal (powf 2.2f, <see cref="EngineGamma"/>), como sube el engine los colores de material al CB
    ''' (Fallout4.exe SetupMaterial). Usar SOLO cuando LinearPipeline esta ON;
    ''' gateado en los call-sites de Render.vb (MaterialColor, la rama de Fallout 4).</summary>
    Public Shared Function Color_to_Vector_Linear(color As Color) As Vector3
        Return New Vector3(EnginePowGamma(color.R / 255.0F), EnginePowGamma(color.G / 255.0F), EnginePowGamma(color.B / 255.0F))
    End Function

    ''' <summary>A material/rig colour as the GAME's pipeline consumes it: FO4 powf(2.2f) (SetupMaterial,
    ''' <see cref="EngineGamma"/>), SSE raw (its setup has no gamma constant).</summary>
    Public Shared Function MaterialColor(color As Color, isSSE As Boolean) As Vector3
        Return If(isSSE, Color_to_Vector(color), Color_to_Vector_Linear(color))
    End Function

    ''' <summary>THE GAME'S DISPLAY ENCODE as an exponent, for the ground shadow and the SSE post: FO4 the encode of
    ''' GammaCorrectLUT, rec3648 L38 = <see cref="EngineGammaEncode"/> (the same token Fragment_PostFo4 raises to, S0-E), SSE
    ''' cb12[42].x of PS record 15846 = 1 / fGamma (SseImageSpaceLaw.Cb12Row42X, S4 F3.9).</summary>
    Public Shared Function DisplayExponent(isSSE As Boolean) As Single
        Return If(isSSE, SseImageSpaceLaw.Cb12Row42X, EngineGammaEncode)
    End Function

    ''' <summary>FROM THE GAME'S SCENE SPACE TO LINEAR, as an exponent: FO4 1 (the scene is linear: MaterialColor uses
    ''' Color_to_Vector_Linear), SSE <see cref="EngineGamma"/> (the scene is raw: MaterialColor uses Color_to_Vector; user decision
    ''' 30-oct, S0-E P2: the 2.3.8 tail's decode is the engine's 2.2f, from its owner). It feeds the 2.3.8 tail of
    ''' the frames without post (LegacyDisplaySource.legacyLitDisplay): fragments and floor read it from here.</summary>
    Public Shared Function SceneToLinearExponent(isSSE As Boolean) As Single
        Return If(isSSE, EngineGamma, 1.0F)
    End Function

    ''' <summary>Vector3 sRGB-&gt;lineal (powf 2.2f, <see cref="EngineGamma"/>) por componente. Para el light-rig (Ambient/diffuse,
    ''' autorizado en espacio perceptual) al subirlo cuando LinearPipeline esta ON: deja el termino
    ''' difuso identico al render legacy (luz_lin*albedo_lin, luego encode C3) y evita el sobre-brillo
    ''' de ambient/specular. Gateado en los call-sites de Render.vb.</summary>
    Public Shared Function Vector_to_Linear(v As Vector3) As Vector3
        Return New Vector3(EnginePowGamma(v.X), EnginePowGamma(v.Y), EnginePowGamma(v.Z))
    End Function
    Public Sub SetFloat(name As String, value As Single)
        Dim loc As Integer = GetUniformLocationCached(name)
        If loc <> -1 Then
            GL.Uniform1(loc, value)
        End If
    End Sub

    Public Sub SetInt(name As String, value As Integer)
        Dim loc As Integer = GetUniformLocationCached(name)
        If loc <> -1 Then
            GL.Uniform1(loc, value)
        End If
    End Sub

    Public Sub SetBool(name As String, value As Boolean)
        SetInt(name, If(value, 1, 0))
    End Sub

    Public Sub SetVector2(name As String, value As Vector2)
        Dim loc As Integer = GetUniformLocationCached(name)
        If loc <> -1 Then
            GL.Uniform2(loc, value.X, value.Y)
        End If
    End Sub

    Public Sub SetVector3(name As String, value As Vector3)
        Dim loc As Integer = GetUniformLocationCached(name)
        If loc <> -1 Then
            GL.Uniform3(loc, value.X, value.Y, value.Z)
        End If
    End Sub

    Public Sub SetVector4Array(name As String, values As Vector4())
        Dim loc As Integer = GetUniformLocationCached(name)
        If loc = -1 OrElse values Is Nothing OrElse values.Length = 0 Then Exit Sub
        ' The caller's own array: a Vector4 is its 4 Single in a row (OpenTK, StructLayout Sequential).
        GL.Uniform4(loc, values.Length, values(0).X)
    End Sub

    ''' <summary>A uvec4 array uniform (glUniform4uiv): <paramref name="words"/> = 4 words per element, kept bit for bit (ola 2b:
    ''' BoneTintIndices, the engine's integer rows; decision of 13-oct-2026: a vec4 upload does not keep every bit pattern).</summary>
    Public Sub SetUVector4Array(name As String, words As UInteger())
#If DEBUG Then
        ' rev-B12: the caller's words are the closed rows of Fo4GBufferConstants (16 words): checked in Debug only
        If words Is Nothing OrElse words.Length = 0 OrElse words.Length Mod 4 <> 0 Then Throw New ArgumentException("4 words per uvec4", NameOf(words))
#End If
        Dim loc As Integer = GetUniformLocationCached(name)
        If loc <> -1 Then GL.Uniform4(loc, words.Length \ 4, words)
    End Sub

    Public Sub SetVector4(name As String, value As Vector4)
        Dim loc As Integer = GetUniformLocationCached(name)
        If loc <> -1 Then
            GL.Uniform4(loc, value.X, value.Y, value.Z, value.W)
        End If
    End Sub

    Public Sub SetMatrix3(name As String, value As Matrix3)
        Dim loc As Integer = GetUniformLocationCached(name)
        If loc <> -1 Then
            GL.UniformMatrix3(loc, False, value)
        End If
    End Sub

    Public Sub SetMatrix4(name As String, value As Matrix4)
        Dim loc As Integer = GetUniformLocationCached(name)
        If loc <> -1 Then
            GL.UniformMatrix4(loc, False, value)
        End If
    End Sub

    ''' <summary>Sube un array de matrices de una sola llamada.
    ''' <para>RESUELVE LA LOCATION DEL ELEMENTO [0] Y SUBE N DE CORRIDO. La alternativa —armar
    ''' <c>"nombre[" &amp; i &amp; "]"</c> por elemento— aloca strings en el camino de dibujo, que es
    ''' justo lo que este archivo evita en todos lados. GLSL garantiza locations consecutivas para los
    ''' elementos de un array de uniforms, asi que una sola llamada con count=N es correcta.</para>
    ''' <para>El caller pasa un array REUTILIZADO de floats; no se aloca nada aca.</para>
    ''' <para>⛔ EL NOMBRE LLEGA YA CON EL <c>[0]</c>. Recibir <c>"uGroundContrib"</c> y hacer
    ''' <c>name &amp; "[0]"</c> adentro aloca una String POR LLAMADA en el camino de dibujo, que es
    ''' exactamente lo que este metodo existe para evitar. Con el literal completo desde el caller, la
    ''' String es una constante internada.</para></summary>
    Public Sub SetMatrix4Array(nombreElemento0 As String, valores As Single(), count As Integer)
        If count <= 0 Then Exit Sub
        Dim loc As Integer = GetUniformLocationCached(nombreElemento0)
        If loc <> -1 Then
            GL.UniformMatrix4(loc, count, False, valores)
        End If
    End Sub

    Public Sub SetFloatArray(nombreElemento0 As String, valores As Single(), count As Integer)
        If count <= 0 Then Exit Sub
        Dim loc As Integer = GetUniformLocationCached(nombreElemento0)
        If loc <> -1 Then
            GL.Uniform1(loc, count, valores)
        End If
    End Sub

    Public Sub SetIntArray(nombreElemento0 As String, valores As Integer(), count As Integer)
        If count <= 0 Then Exit Sub
        Dim loc As Integer = GetUniformLocationCached(nombreElemento0)
        If loc <> -1 Then
            GL.Uniform1(loc, count, valores)
        End If
    End Sub

    ''' <summary>Idem para ivec4 (el array viene aplanado, 4 enteros por elemento).</summary>
    Public Sub SetIVector4Array(nombreElemento0 As String, valores As Integer(), count As Integer)
        If count <= 0 Then Exit Sub
        Dim loc As Integer = GetUniformLocationCached(nombreElemento0)
        If loc <> -1 Then
            GL.Uniform4(loc, count, valores)
        End If
    End Sub

    ''' <summary>Idem para vec3 (el array viene aplanado, 3 floats por elemento).</summary>
    Public Sub SetVector3Array(nombreElemento0 As String, valores As Single(), count As Integer)
        If count <= 0 Then Exit Sub
        Dim loc As Integer = GetUniformLocationCached(nombreElemento0)
        If loc <> -1 Then
            GL.Uniform3(loc, count, valores)
        End If
    End Sub

    ''' <summary>Bindea una TEXTURE_2D_ARRAY. Existe aparte de <see cref="BindTexture"/> porque el target
    ''' es parte del ESTADO de la unidad, no del uniform: bindear un array con el metodo de 2D deja el
    ''' sampler leyendo un target que no tiene nada, y el sintoma es una sombra que no aparece nunca.
    ''' <para>LAS UNIDADES 14 Y 15 SON EXCLUSIVAS DE SOMBRAS. Una unidad puede tener bindeados los dos
    ''' targets a la vez y el sampler elige por su tipo; mezclar ahi un texture2D de otro pase es como se
    ''' arma un bug que solo aparece con ciertos materiales.</para></summary>
    Public Sub BindTextureArray(uniformName As String, textureID As Integer, unit As TextureUnit)
        GL.ActiveTexture(unit)
        GL.BindTexture(TextureTarget.Texture2DArray, textureID)
        SetInt(uniformName, unit - TextureUnit.Texture0)
    End Sub

    Public Sub BindTexture(uniformName As String, textureID As Integer, unit As TextureUnit)
        GL.ActiveTexture(unit)
        GL.BindTexture(TextureTarget.Texture2D, textureID)
        SetInt(uniformName, unit - TextureUnit.Texture0)
    End Sub

    Public Sub BindCubeMap(uniformName As String, textureID As Integer, unit As TextureUnit)
        GL.ActiveTexture(unit)
        GL.BindTexture(TextureTarget.TextureCubeMap, textureID)
        SetInt(uniformName, unit - TextureUnit.Texture0)
    End Sub
End Class

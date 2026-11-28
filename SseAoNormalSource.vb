' GLSL constants GENERATED from Tools\ShaderTranscription\sse-sao\SseAoNormalSource.app.glsl.txt by Tools\ShaderTranscription\common\gen_transcription_vb.py (--check): do not edit the GLSL by hand.
''' <summary>WHAT THE SSE OPAQUE PASS WRITES TO THE SAO NORMALS TARGET (o2), transcribed (RE_SAO_BOTH 7.1, 12.1, 12.5-12.7): the
''' PS 4255 encode from the normal the app lights with (user decision 3-oct-2026); the normalisation and encode are the engine's.
''' The bit-26 effect part (VS 420 / 425 / 431, PS 2357, the engine-frame adapter) left the app in Ola SSE S2 F4: Skyrim SE's effects
''' draw with the engine's g5 programs, which write o2 themselves (SseEffectSource). ASCII only (GLSL).</summary>
Friend Module SseAoNormalSource
    ''' <summary>The o2 encode of PS 4255 (lighting) (AONRM_PS).</summary>
    Friend Const Ps_Glsl As String = "#define SSE_O2_EIGHT      8.0
#define SSE_O2_SQRT_FLOOR uintBitsToFloat(0x3A83126Fu)   // l(0.001000) token 0x3A83126F
#define SSE_O2_SPEC_BIAS  uintBitsToFloat(0xB727C5ACu)   // l(-0.000010) token 0xB727C5AC (PS 4255 l.98)

// PS 4255 (lighting) o2 from the normal the app lights with (user decision 3-oct-2026: the app's recalculated normals stay):
//   nE    = that normal in engine view space (x, y, -z_gl); it stands for the result of lines 92..94 (the TBN rows)
//   m     = the SSR-mask source of this PS class (RE 12.1: t1.w)
//   cb2_7 = SSRParams (RE 12.1/12.5): (fSpecMaskBegin, fSpecMaskBegin + fSpecMaskSpan, selector, specularLODFade); the
//           world pass has selector cb2[7].z = 0 (RE 12.5), so the l.114 movc keeps r1 (the colour select is not written).
vec4 SseAoN_PS4255_N(vec3 nE, float m, vec4 cb2_7)
{
    vec3 n = nE;
    float l = dot(n, n);                                           // l.95  dp3 r0.w
    l = d3d_rsq(l);                                                // l.96  rsq
    n = vec3(l) * n;                                               // l.97  mul r0.xyz, r0.wwww, r0.xyzx
    float a = cb2_7.x + SSE_O2_SPEC_BIAS;                          // l.98  add r0.w, cb2[7].x, l(-0.00001)
    float span = -a + cb2_7.y;                                     // l.99  add r1.x, -r0.w, cb2[7].y
    float t = -a + m;                                              // l.100 add r0.w, -r0.w, r1.w
    float inv = 1.0 / span;                                        // l.101 div r1.x, l(1), r1.x
    t = d3d_sat(t * inv);                                          // l.102 mul_sat r0.w, r0.w, r1.x
    float k = t * -2.0 + 3.0;                                      // l.103 mad r1.x, r0.w, l(-2), l(3)
    t = t * t;                                                     // l.104 mul r0.w, r0.w, r0.w
    t = t * k;                                                     // l.105 mul r0.w, r0.w, r1.x
    float w = t * cb2_7.w;                                         // l.106 mul r1.w, r0.w, cb2[7].w
    float d = n.z * (-SSE_O2_EIGHT) + SSE_O2_EIGHT;                // l.107 mad r0.z, r0.z, l(-8), l(8)
    d = d3d_sqrt(d);                                               // l.108 sqrt
    d = d3d_max(d, SSE_O2_SQRT_FLOOR);                             // l.109 max l(0.001)
    vec2 e = n.xy / vec2(d);                                       // l.110 div r0.xy, r0.xyxx, r0.zzzz
    return vec4(e + 0.5, 0.0, w);                                  // l.111 add r1.xy, l(0.5) ; l.113 mov r1.z, l(0) ; l.114 movc -> r1
}
"

End Module

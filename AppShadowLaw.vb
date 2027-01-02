Option Strict On
Option Explicit On

Imports OpenTK.Mathematics

''' <summary>THE APP'S SHADOW LAW, CPU AND PURE (shadows v3, D:\WinTmp\rc\olasse\sombras\sombras_propuesta_v3.md §3.3; F1 step D1): the one owner of the framing
''' of each rig light's shadow map and of the numbers the visibility pass reads. The path of the shadow is the app's and is declared (user decision 25-nov-2026 (2)): the
''' game keeps the law of the material (the emitter's technique, its alpha test, skin and cull; the receiver's lighting), the app frames, draws one map per light and
''' filters it (v3 §2.3, §3.1).
''' <list type="bullet">
''' <item>The light's basis (v3 §4.1), the drawn box and its diameter D, the step k of the texel T = 2^k and its cap (§4.2, §4.4), the window anchored to the world's
''' origin on the light's axes and the depth anchored per format (§4.3), the softness radius r_w(s) (§5.3).</item>
''' <item>The emitter's rows relative to the frame's eye E (E-F0-2: the map is skinned with the same eye as the frame) and the receiver's rows relative to it
''' (E-F0-4): built in double and rounded once.</item>
''' <item>The bytes the maps reserve (v3 §10.5 #8): one owner for the render's reservation and the rig dialog's notice.</item>
''' </list>
''' No GL, no state, no config: a gate exercises the same arithmetic the frame runs.</summary>
Friend Module AppShadowLaw

    ''' <summary>r_w2, the softness radius of s = 2 in game units (v3 §5.3, "Medida fija", user decision 26-nov-2026 rev-t04): r_w2 = r_ref · 2 · r_std / lado(d_std),
    ''' the radius of the tent with the same second moment as today's 16-tap focus filter of Fallout 4 (r_ref = sqrt(6 (sigma^2 + 1/6)) = 4.410660 texels) times the
    ''' focus texel 2 r_std / lado(d_std) on the standard body in its default framing (r_std = 67.32402 u, d_std = 170.03079 u, lado = min(trunc(128 · 2^max(0, (1800 - d)
    ''' / 450)), 2048) = 1576). Fixed by F0 on the CPU with today's functions before they were removed (D:\WinTmp\rc\olasse\sombras\impl\informe_f0.md §1: 0.376832 u);
    ''' ParityGate re-derives it from those inputs.</summary>
    Friend Const SoftnessRadius2 As Double = 0.376832

    ''' <summary>n_cap, THE SUPPORT OF THE KERNEL'S CAP: 9, THE USER'S DECISION of 1-dic-2026 («Tope 9», sombras_decisiones_usuario.md; veredicto F0 r2 adenda 23
    ''' rev-f58, which withdrew adenda 17's «t_vis &lt;= 20 ms» as a chosen number). The cap exists to bound the reads per pixel, which grow as the support
    ''' squared - (2 ceil(r') + 2)^2 texels per light in kernel C - so it is whole in n = ceil(r') (adenda 17: the cost depends on r' only through the
    ''' support's integer limits). The user chose it on the worst draw of the visibility pass, measured with this source (Release, the measurement build of the
    ''' cap, shadows v3 F7a / F7b): the subject with the most receivers at the zoom limit among those the cap bites (wm_fo4_10_DonEb14n_t_shirt_v1, D 54.96,
    ''' the whole 1920 x 1061 window), 4096, 4 casting lights, at the Softness s* whose support is n exactly, D16 / D32F: n = 12 -&gt; 21.61 / 21.84 ms,
    ''' n = 11 -&gt; 18.27 / 18.36, n = 10 -&gt; 15.28 / 15.43, n = 9 -&gt; 12.61 / 12.75 (D:\WinTmp\rc\olasse\sombras\f1\out\f7a\costo_tope). With n = 9 the
    ''' cap changes, on small pieces and only on stretches of the Softness slider, the map's step by one octave (the penumbra's width r_w does not change);
    ''' Softness 2, 3, 4 and the floor keep their frame on every subject (adenda 23 §1); below 9 Softness 3 itself would change. The caps before: 12 (F5h's
    ''' bisection against adenda 17's 20 ms) and (0.5 · 131070 / pi^2)^(1/3) = 18.8 (refuted, adenda 15 rev-f49; ~46 ms).</summary>
    Friend Const KernelCapSupport As Integer = 9

    ''' <summary>The cap of support <paramref name="n"/> (veredicto F0 r2 adenda 17 rev-f58): r_cap = sqrt(n^2 + 1), so kernel C's tent radius at the cap is
    ''' r' = sqrt(r_cap^2 - 1) = n - the support's edge on a whole column, none read in part. The one expression of the cap and of its measurement's override.</summary>
    Friend Function KernelCapOfSupport(n As Integer) As Double
        Return Math.Sqrt(CDbl(n) * n + 1.0)
    End Function

#If DEBUG OrElse KERNEL_CAP_SWEEP Then
    ''' <summary>THE MEASUREMENT'S OVERRIDE of the cap (adenda 17 rev-f58 (b): «la bisección de n con un override de Debug de KernelCapTexels»): the support n
    ''' the frame's cap takes instead of the law's (<see cref="KernelCapOfSupport"/>); 0 = the law's. Compiled only with DEBUG or with KERNEL_CAP_SWEEP, the
    ''' constant of the measurement build alone (shadows v3 F5h, scripts\f5h: Release with that one constant more): the shipped Release has neither the
    ''' field nor the branch. ShadowGate --shadow-cost-grid --kernel-cap-support sets it.</summary>
    Friend GateKernelCapSupport As Integer = 0
#End If

    ''' <summary>r_cap = sqrt(n_cap^2 + 1) = sqrt(82) = 9.0554, the kernel's cap in texels (<see cref="KernelCapSupport"/>, <see cref="KernelCapOfSupport"/>; v3
    ''' §4.4's k_tope); with the measurement's override, the cap of its support.</summary>
    Friend ReadOnly Property KernelCapTexels As Double
        Get
#If DEBUG OrElse KERNEL_CAP_SWEEP Then
            If GateKernelCapSupport > 0 Then Return KernelCapOfSupport(GateKernelCapSupport)
#End If
            Return KernelCapOfSupport(KernelCapSupport)
        End Get
    End Property

    ''' <summary>r_w(s) = (s / 2) r_w2, the soft edge's radius in game units for the rig's Softness s, the same on any subject (v3 §5.3).</summary>
    Friend Function SoftnessRadius(softness As Double) As Double
        Return (softness / 2.0) * SoftnessRadius2
    End Function

    ''' <summary>The rig's default Softness, the value of every preset (v3 §5.3: "el 2 = el calibrado"; user decision 26-nov (3)): the knob's floor never goes
    ''' above it (§5.3 "nunca por encima del defecto 2").</summary>
    Friend Const DefaultSoftness As Double = 2.0

    ''' <summary>D_std, the diameter of the drawn box of the standard body (v3 §5.3 "Cuerpo estándar": Fallout 4's CBBEBody.nif without its head, GetSceneBounds):
    ''' 137.568 u, fixed by F0 on the CPU (D:\WinTmp\rc\olasse\sombras\impl\informe_f0.md §1).</summary>
    Friend Const StandardBodyDiameter As Double = 137.568

    ''' <summary>The step exponent of the texel of a map of side <paramref name="mapSize"/> for an extension <paramref name="extension"/> = D + 2 r_w (v3 §4.2): the
    ''' least k with 2^k (M - 4) &gt;= D + 2 r_w. The one rule of <see cref="Fit"/> and of the standard body's texel (<see cref="StandardBodyTexel"/>).</summary>
    Private Function FitStep(extension As Double, mapSize As Integer) As Integer
        Return CeilLog2(extension / (mapSize - 4))
    End Function

    ''' <summary>T_std(M), the texel the standard body receives with a map of side <paramref name="mapSize"/> at the default Softness (v3 §5.3: "el texel que el cuerpo
    ''' estándar recibe con ese tamaño (escalón de §4.2)"): <see cref="Fit"/>'s step over D_std with r_w(2), and its cap (§4.4).</summary>
    Friend Function StandardBodyTexel(mapSize As Integer) As Double
        Dim rw = SoftnessRadius(DefaultSoftness)
        Dim k = Math.Max(FitStep(StandardBodyDiameter + 2.0 * rw, mapSize), CeilLog2(rw / KernelCapTexels))
        Return Math.Pow(2.0, k)
    End Function

    ''' <summary>THE FLOOR OF THE SOFTNESS KNOB FOR A MAP OF SIDE <paramref name="mapSize"/> (v3 §5.3 "El mínimo de la perilla, por calidad"; user decision of
    ''' 30-nov-2026 on rev-f51, option (A) of veredicto F0 r2 adenda 15: "el mínimo de Medium y High baja al representable, r_t,ef = 1, como en Low"): s_rep(M) =
    ''' 2 T_std(M) / r_w2 (r_t = 1 on the standard body, the finest edge the grid can draw, §5.4) on every size, never above the default 2. The «clean edge» floor
    ''' of Medium and High (r_t,limpio = 2.957) left with it: its bound 0.5 / (pi^2 r_t^3) was false (adenda 15 rev-f49). F0's table (informe_f0.md §1, s_rep):
    ''' 256 -&gt; 2, 512 -&gt; 2, 1024 -&gt; 1.3269, 2048 -&gt; 0.663, 4096 -&gt; 0.332. Low values draw a stepped edge (the knob's help says so).</summary>
    Friend Function SoftnessFloor(mapSize As Integer) As Double
#If DEBUG Then
        ' the mutant of ParityGate softness-floor (v3 §11.9 softness-floor-ignores-size): one floor for every size (High's)
        If Fo4GBufferConstants.GateMutantOn("softness-floor-ignores-size") Then mapSize = 4096
#End If
        Dim sRep = 2.0 * StandardBodyTexel(mapSize) / SoftnessRadius2
        Return Math.Min(sRep, DefaultSoftness)
    End Function

    ''' <summary>β_max, the top of the Bias (v3 §6.6 "Tope β_max"): the separation the game itself gives a character - Skyrim SE's sun margin (AlphaTestRef.y,
    ''' SseUtilityConstants.MaskAlphaTestRef of the sun's constructor, 0.0045) in game units with the range of its first split on the standard framing of §5.3:
    ''' 3.75722 u, fixed by F0 on the CPU before those functions left (informe_f0.md §1).</summary>
    Friend Const BiasSeparationMax As Double = 3.75722

    ''' <summary>m_juego, the part of each game's old shadow bias that was equal on every surface, on the standard framing (v3 §6.6 "Guardado", informe_f0.md §1):
    ''' Fallout 4 0.275 + 12 · 15851.43 / 65535 = 3.17753 u (the receiver's 0.275 and the 12 D16 codes of its split's range); Skyrim SE AlphaTestRef.y in units
    ''' = 3.75722 u. A rig saved with the old deviation d &gt; 0 translates to β = d m_juego.</summary>
    Friend Function GameBiasMargin(isSse As Boolean) As Double
        Return If(isSse, BiasSeparationMax, 3.17753)
    End Function

    ''' <summary>β in game units of the rig's stored Bias v in [0, 1] (v3 §6.6: β = v β_max).</summary>
    Friend Function BiasSeparation(v As Single) As Double
        Return CDbl(v) * BiasSeparationMax
    End Function

    ''' <summary>The maps have a place in the frame: the rig's Darkness is above 0 (v3 §6.5: D = 0 gives every channel 1, so no map and no filter). It replaces the
    ''' focus predicate in the render and in the dialog's notice.</summary>
    Friend Function ShadowMapsNeeded(darkness As Single) As Boolean
        Return darkness > 0.0F
    End Function

    ''' <summary>THE MAP'S FORMAT IS FLOATING POINT (adenda 11 rev-f39): Depth16 = no draws the maps in DEPTH_COMPONENT32F (ShadowMapTarget.MapFormat), the
    ''' standard representation of a 32-bit depth, and the visibility pass compares in the window depth itself (GL 4.6 13.8.1: "a floating-point
    ''' representation must be used if the draw framebuffer has a floating-point depth buffer" - z_w is stored as the float it is, no conversion to fixed point;
    ''' 18.2.5: "No conversion is necessary if the depth buffer uses a floating-point representation"). Depth16 = sí keeps D16 (v3 §4.5).</summary>
    Friend Function FloatDepth(depth16 As Boolean) As Boolean
        Return Not depth16
    End Function

    ''' <summary>THE BITS OF THE MAP'S CODE GRID (v3 §4.3's depth anchoring): b = 16 for D16; for D32F (rev-f39) b = 24, the binary32 significand's precision
    ''' p (Higham 2002 2.1, t = 24): GL 4.6 14.6.5 gives a float depth no single resolvable difference but r = 2^(e - n) with e the exponent of the largest z and
    ''' n = 23 mantissa bits, so in the coarsest binade of [0, 1), [1/2, 1), r = 2^-24 - one code of a range 2^24 codes wide (Fit: R_z = 2^24 2^m).</summary>
    Friend Function DepthBits(depth16 As Boolean) As Integer
        Return If(depth16, 16, 24)
    End Function

    ''' <summary>The bytes of one texel of the map: 2 for D16, 4 for D32F (GL 4.6 Table 8.13 / 8.27: DEPTH_COMPONENT32F, f32; v3 §4.5, §8.1) - the 4 the 24-bit
    ''' format had (stored in 32 bits by desktop drivers), so the rig dialog's notice does not change (rev-f39).</summary>
    Friend Function DepthBytes(depth16 As Boolean) As Integer
        Return If(depth16, 2, 4)
    End Function

    ''' <summary>ONE CODE OF THE FRAME'S DEPTH (E-F0-3, E-F0-4: Delta d = d^2 (f - n) / (f n (2^24 - 1))): the frame's depth/stencil is D24S8 in both games
    ''' (SceneTargets' renderbuffer, PostProcess.vb; Fallout 4's G-buffer depth and its copy, Fo4DeferredTargets), a 24-bit unsigned normalized depth: one code
    ''' is 1 / (2^24 - 1) of the window depth (GL 4.6 2.3.5.1, eq. 2.1). The visibility pass of a float map reads it (the receiver's delta_pos, rev-f39).</summary>
    Friend ReadOnly FrameDepthCode As Double = 1.0 / (Math.Pow(2.0, 24.0) - 1.0)

    ''' <summary>gamma_k = k u / (1 - k u), u = 2^-24 (Higham 2002 Lemma 3.1; GLSL 4.60 4.7.1: a + b, a - b, a * b correctly rounded), the bound of k rounded
    ''' operations, each (1 + delta), |delta| &lt;= u. The visibility pass's margin of a float map reads gamma_0 .. gamma_63 (its uniform array uGamma,
    ''' AppShadowGlsl.FloatMarginGammaCount; the derivation: AppShadowGlsl.FloatMarginSelfOpsGlsl; rev-f39).</summary>
    Friend Function Gamma(k As Integer) As Double
        Dim u = Math.Pow(2.0, -24.0)
        Return k * u / (1.0 - k * u)
    End Function

    ''' <summary>THE BYTES THE SHADOW MAPS RESERVE (v3 §10.5 #8): one layer of M x M per light that casts for real (ShadowMapMath.SlotsDeSombra's predicate,
    ''' PreviewLight.CasteaDeVerdad) in the format of the selector, and with the ground catcher one more such layer per light (v3 §4.6: "Reserva: una capa por luz de
    ''' M x M en el formato del selector"). Zero with the master off or with Darkness 0 (§6.5). The one owner of the render's reservation
    ''' (PreviewModel.RenderShadowPass, ShadowMapTarget.Ensure) and of the rig dialog's notice (LightRigForm.ActualizarCartelDeVram). The game does not enter: both
    ''' games reserve one layer per light.</summary>
    Friend Function ShadowReservedBytes(settings As PreviewShadowSettings, rig As PreviewLightRig, withGround As Boolean) As Long
        Dim s = settings.Sanitized()
        If Not s.Enabled OrElse Not ShadowMapsNeeded(rig.ShadowDarkness) Then Return 0L
        Dim n = CastingLights(rig)
        Dim layers = CLng(n) * If(withGround, 2L, 1L)
        Return layers * CLng(s.MapSize) * CLng(s.MapSize) * DepthBytes(s.Depth16)
    End Function

    ''' <summary>How many rig lights cast for real (PreviewLight.CasteaDeVerdad, ShadowMapMath.LuzDelRig's order): the layers of the character's map.</summary>
    Friend Function CastingLights(rig As PreviewLightRig) As Integer
        Dim n = 0
        For i = 0 To PreviewShadowSettings.MaxShadowLights - 1
            If ShadowMapMath.LuzDelRig(rig, i).CasteaDeVerdad() Then n += 1
        Next
        Return n
    End Function

    ''' <summary>The framing of one rig light's map (v3 §4): everything a frame needs to draw it and to read it, all in double. Valid = False when there is nothing to
    ''' frame (no caster, a box that is not finite, a light without direction).</summary>
    Friend Structure LightFrame
        Public Valid As Boolean
        ''' <summary>The light's basis (§4.1): Az = surface to light, Ax = norm(Z x Az) (Y in place of Z only when Z x Az = 0 exactly), Ay = Az x Ax.</summary>
        Public Ax As Vector3d, Ay As Vector3d, Az As Vector3d
        ''' <summary>D, the diameter of the sphere of the drawn box (§4.2), and D_fit = D + 2 (r_w + 2 T).</summary>
        Public D As Double, DFit As Double
        ''' <summary>k_fit (the least k with M 2^k &gt;= D_fit), k_tope (the least k with r_w / 2^k &lt;= r_t,max; k_fit when r_w = 0, the cap does not bind), k = max of the two, T = 2^k (§4.2, §4.4).</summary>
        Public KFit As Integer, KCap As Integer, K As Integer, T As Double
        ''' <summary>r_w(s) in game units, r_t = r_w / T and r_t,ef = max(r_t, 1) in texels (§4.4, §5.2).</summary>
        Public Rw As Double, Rt As Double, RtEf As Double
        ''' <summary>r' = sqrt(r_t,ef^2 - 1), texels: the tent of kernel C (veredicto F0 r2 adenda 15 rev-f50, AppShadowGlsl.appKernelWeight), convolved with the hat
        ''' of one texel. The variances add (the tent of radius r has r^2 / 6, the hat 1 / 6), so the kernel keeps the second moment of the tent of r_t,ef, the fixed
        ''' measure of rev-t04 (the rule v3 §5.3 calibrated r_w2 with: the tent of equal second moment). r_t &lt;= 1 (r_t,ef = 1, §5.4): r' = 0, the hat alone, the
        ''' edge the grid can draw. Its support is r' + 1.</summary>
        Public RtTent As Double
        ''' <summary>The window (§4.3): its corner in texels of the grid anchored to the world's origin on (Ax, Ay), and its side, the viewport ceil(D_fit / T).</summary>
        Public I0 As Long, J0 As Long, Side As Integer
        ''' <summary>The depth anchoring (§4.3): b bits, the code 2^m, the near on Az (the light depth of code 0, an integer multiple of the code) and R_z = (2^b - 1) 2^m
        ''' (D16) or 2^b 2^m (D32F, rev-f39).</summary>
        Public Bits As Integer, M As Integer, Code As Double, WNear As Double, RangeZ As Double
        ''' <summary>THE FORMAT AND THE UNIT OF THE COMPARISON (rev-f39): IsFloat = the map is D32F; QUnit = the unit of the receiver's Q row and of z_ref (the code
        ''' for D16, R_z for D32F: the window depth itself); MapScale = what takes a map value to that unit (2^b - 1 for D16, whose value is code / (2^b - 1); 1
        ''' for D32F, whose value is the window depth). StoredStep (adenda 16 rev-f57) = the step of the stored value's grid in that unit, the margin's term (1)
        ''' (AppShadowGlsl.FloatMarginSelfOpsGlsl): one code for D16 (Code / QUnit = 1: the map stores codes, GL 4.6 2.3.5.2), none for D32F (0: its stored value
        ''' is a binary32 whose step is its own ulp, which the margin takes).</summary>
        Public IsFloat As Boolean, QUnit As Double, MapScale As Double, StoredStep As Double
    End Structure

    ''' <summary>THE BASIS OF THE LIGHT (v3 §4.1): z = the direction surface to light, x = norm(Z x L), y = L x x; only when Z x L = 0 exactly, Y in place of Z. In
    ''' double, from the frame's direction (FrameLights.DirDeLuz).</summary>
    Friend Function Basis(dirToLight As Vector3, ByRef ax As Vector3d, ByRef ay As Vector3d, ByRef az As Vector3d) As Boolean
        Dim l As New Vector3d(dirToLight.X, dirToLight.Y, dirToLight.Z)
        Dim len = l.Length
        If Not (len > 0.0) OrElse Double.IsInfinity(len) OrElse Double.IsNaN(len) Then Return False
        az = l / len
        Dim c = Vector3d.Cross(Vector3d.UnitZ, az)
        If c.X = 0.0 AndAlso c.Y = 0.0 AndAlso c.Z = 0.0 Then c = Vector3d.Cross(Vector3d.UnitY, az)
        ax = c.Normalized()
        ay = Vector3d.Cross(az, ax)
        Return True
    End Function

    ''' <summary>The least integer k with 2^k &gt;= x (x &gt; 0), exact: the log2 guess corrected against the power itself.</summary>
    Private Function CeilLog2(x As Double) As Integer
        Dim k = CInt(Math.Ceiling(Math.Log2(x)))
        While Math.Pow(2.0, k) < x : k += 1 : End While
        While Math.Pow(2.0, k - 1) >= x : k -= 1 : End While
        Return k
    End Function

    ''' <summary>THE FRAMING OF ONE LIGHT (v3 §4.2-§4.4), a function of (the drawn box, the casters' depth extent on the light, the selector, the rig's Softness) and of
    ''' nothing else: no camera, no history (§4.2 "Sin histéresis"); with "follow" the light turns and D does not change.
    ''' <list type="bullet">
    ''' <item><paramref name="drawnMin"/> / <paramref name="drawnMax"/>: the casters' box (ShadowCasterCut) united with the one of what the frame draws and receives (PreviewModel.ReceivesShadow; user decision of 31-dec-2026),
    ''' their final positions (§4.2; not the engine's sphere).</item>
    ''' <item><paramref name="casterMin"/> / <paramref name="casterMax"/>: the box the emitter's vertex stage can reach from the frame's eye (adenda 11 rev-f40:
    ''' the casters' boxes WITH the eye term of E-F0-2, P = M p + (1 - s) E, t = 1 - s ranging over [t_min, t_max] of each caster's referenced vertices as the VS
    ''' chains its weights - RenderableMesh.CasterBoxForEye, SkinningHelper.EyeTermBox: the bound derived from the chain, exact for each caster, not the
    ''' measured 3.662e-4 - united over the casters); the depth extent on Az is the exact projection of its corners (§4.3 "la extensión de los emisores en la
    ''' luz"), so the anchored near lies past every vertex the emitter rasterizes (the depth clamp of PreviewModel.RenderDepthInto stays as a net, GL 4.6
    ''' 13.7; its Debug count, PreviewModel.GateClampedFragments, must be 0). The near therefore follows the eye in steps of one code (E-F0-5: the eye is in the
    ''' map's key already); D, k, T and the window stay camera-free (<paramref name="drawnMin"/> / <paramref name="drawnMax"/> carry no eye term).</item>
    ''' </list>
    ''' D32F (rev-f39, <see cref="FloatDepth"/>): b = 24 (<see cref="DepthBits"/>), the same law for m and the near, and R_z = 2^24 2^m (a power of two, so
    ''' z_w = (WNear - w) / R_z is an exact scaling of the light depth and the code 2^m is exactly the float step of z_w in [1/2, 1), GL 4.6 14.6.5): the
    ''' anchoring keeps its meaning - the near moves only by whole codes, and a whole code is a whole number of float steps in every binade of [0, 1) (the step
    ''' halves with each binade below 1/2), so a still emitter keeps its value while m and the near do not change. Codes in (0, ext / code + 1] with (2^24 - 2)
    ''' 2^m &gt; ext stay below 2^24 - 1, z_w below 1 - 2^-24 (the largest float below 1): the clear 1.0 belongs to an empty texel only.
    ''' Step: T = 2^max(k_fit, k_tope), k_fit the least k with M 2^k &gt;= D + 2 (r_w + 2 2^k), i.e. 2^k (M - 4) &gt;= D + 2 r_w; k_tope the least k with r_w / 2^k &lt;=
    ''' r_t,max (§4.4). Window: the square of side D_fit centred on the sphere's centre, its corner taken down to the grid of step T anchored to the world's origin
    ''' on (Ax, Ay), drawn in a viewport of ceil(D_fit / T) texels (§4.3); since T (M - 4) &gt;= D + 2 r_w, that side is at most M. Depth: with b bits, the code is 2^m
    ''' and the near the least multiple of it strictly above the casters' top (WNear in (top, top + code]); the casters then hold codes (WNear - w) / code in
    ''' (0, extent / code + 1], and for the clear value 1.0 (code 2^b - 1) to belong to an empty texel only, m is the least integer with (2^b - 2) 2^m &gt; extent
    ''' (§4.3: "m el menor entero que cubre la extensión de los emisores en la luz más un código"; the strict form covers the near's rounding to the grid of codes).
    ''' A flat caster set (extent 0) has no extent to cover: m is that of the float32 grid of its light depth (the unit roundoff of max |w|), below which a code
    ''' would not be representable in the emitter's arithmetic.</summary>
    Friend Function Fit(dirToLight As Vector3, drawnMin As Vector3, drawnMax As Vector3, casterMin As Vector3, casterMax As Vector3,
                        mapSize As Integer, softness As Double, depth16 As Boolean) As LightFrame
        Dim f As New LightFrame With {.Valid = False}
        If mapSize <= 4 Then Return f
        If Not (Finite(drawnMin) AndAlso Finite(drawnMax) AndAlso Finite(casterMin) AndAlso Finite(casterMax)) Then Return f
        If drawnMax.X < drawnMin.X OrElse drawnMax.Y < drawnMin.Y OrElse drawnMax.Z < drawnMin.Z Then Return f
        If casterMax.X < casterMin.X OrElse casterMax.Y < casterMin.Y OrElse casterMax.Z < casterMin.Z Then Return f
        If Not Basis(dirToLight, f.Ax, f.Ay, f.Az) Then Return f

        Dim bMin = New Vector3d(drawnMin.X, drawnMin.Y, drawnMin.Z), bMax = New Vector3d(drawnMax.X, drawnMax.Y, drawnMax.Z)
        f.D = (bMax - bMin).Length
        f.Rw = SoftnessRadius(softness)
        ' k_fit: the least k with 2^k (M - 4) >= D + 2 r_w. With D + 2 r_w = 0 (every vertex in one point and no soft edge) nothing has an extent on the map:
        ' there is no least k (every k qualifies down to -infinity), so there is no frame (Valid False).
        Dim extension = f.D + 2.0 * f.Rw
        If Not (extension > 0.0) Then Return f
        f.KFit = FitStep(extension, mapSize)
        ' k_tope: the least k with r_w / 2^k <= r_t,max (§4.4). With r_w = 0 (Softness 0) r_t = 0 for every k: the cap does not bind and T is k_fit's
        ' alone (§4.2); KCap then holds k_fit, the k the cap leaves.
        f.KCap = If(f.Rw > 0.0, CeilLog2(f.Rw / KernelCapTexels), f.KFit)
#If DEBUG Then
        ' ParityGate app-shadow-law, its one mutant (v3 §11.9 fit-no-kernel-cap): the step without its cap (k_tope)
        If Fo4GBufferConstants.GateMutantOn("fit-no-kernel-cap") Then f.KCap = f.KFit
#End If
        f.K = Math.Max(f.KFit, f.KCap)
        f.T = Math.Pow(2.0, f.K)
        f.DFit = f.D + 2.0 * (f.Rw + 2.0 * f.T)
        f.Rt = f.Rw / f.T
        f.RtEf = Math.Max(f.Rt, 1.0)
        f.RtTent = Math.Sqrt(f.RtEf * f.RtEf - 1.0)

        Dim c = (bMin + bMax) * 0.5
        Dim cu = Vector3d.Dot(c, f.Ax), cv = Vector3d.Dot(c, f.Ay)
        f.I0 = CLng(Math.Floor((cu - f.DFit / 2.0) / f.T))
        f.J0 = CLng(Math.Floor((cv - f.DFit / 2.0) / f.T))
        f.Side = CInt(Math.Ceiling(f.DFit / f.T))
        If f.Side > mapSize Then Return f

        ' the casters' depth extent on Az: the projection of each corner of their box
        Dim wTop = Double.MinValue, wBot = Double.MaxValue
        For i = 0 To 7
            Dim p As New Vector3d(If((i And 1) = 0, casterMin.X, casterMax.X), If((i And 2) = 0, casterMin.Y, casterMax.Y), If((i And 4) = 0, casterMin.Z, casterMax.Z))
            Dim w = Vector3d.Dot(p, f.Az)
            wTop = Math.Max(wTop, w) : wBot = Math.Min(wBot, w)
        Next
        f.Bits = DepthBits(depth16)
        Dim ext = wTop - wBot
        Dim codes = Math.Pow(2.0, f.Bits) - 2.0
        If ext > 0.0 Then
            ' the least m with (2^b - 2) 2^m > ext
            f.M = CInt(Math.Floor(Math.Log2(ext / codes))) - 1
            While codes * Math.Pow(2.0, f.M) <= ext : f.M += 1 : End While
            While codes * Math.Pow(2.0, f.M - 1) > ext : f.M -= 1 : End While
        Else
            ' the unit roundoff of the light depth in float32 (Higham 2002 2.2: u = 2^-24 relative)
            f.M = CeilLog2(Math.Max(Math.Max(Math.Abs(wTop), Math.Abs(wBot)), 1.0) * Math.Pow(2.0, -24))
        End If
        f.Code = Math.Pow(2.0, f.M)
        f.WNear = f.Code * (Math.Floor(wTop / f.Code) + 1.0)
        f.IsFloat = FloatDepth(depth16)
        If f.IsFloat Then
            f.RangeZ = Math.Pow(2.0, f.Bits) * f.Code
            f.QUnit = f.RangeZ
            f.MapScale = 1.0
            f.StoredStep = 0.0
        Else
            f.RangeZ = (Math.Pow(2.0, f.Bits) - 1.0) * f.Code
            f.QUnit = f.Code
            f.MapScale = Math.Pow(2.0, f.Bits) - 1.0
            f.StoredStep = f.Code / f.QUnit
        End If
        f.Valid = True
        Return f
    End Function

    ''' <summary>THE GROUND RECEIVES A LIGHT (v3 §4.6 "Corte: el horizonte (L.z &gt; 0, el límite geométrico)"): the direction surface to light rises above the
    ''' floor's plane. The one predicate of the render (RenderShadowPass), of the rig dialog (LightRigForm.ActualizarAvisoDeSuelo) and of the presets' rule
    ''' (ParityGate studio-rig): it replaces the 11.54 degrees cut of before (a quality cut chosen by eye, v3 §10.1).</summary>
    Friend Function GroundLit(dirToLight As Vector3) As Boolean
        Return dirToLight.Z > 0.0F
    End Function

    ''' <summary>THE GROUND'S FOOTPRINT OF ONE LIGHT (v3 §4.6 "Encuadre por luz" and "Cotas numéricas"): the box of what casts or receives (<see cref="Fit"/>'s drawn box) united with the shadow of
    ''' each of its 8 corners on the floor's plane z = <paramref name="groundZ"/> - p = c - L t, t = (c.z - groundZ) / L.z, in double, the corners with
    ''' t &gt; 0 -, each projected point clipped to the declared floor square (centre the world's origin, half side <paramref name="floorHalf"/>, FloorRenderer)
    ''' BEFORE it becomes a binary32 of a large world, and z extended to the plane. Lo que cae fuera del cuadrado no tiene suelo donde verse. So its
    ''' diameter is at most sqrt 2 x the floor's side + the drawn box's (the bound of §4.6), at any elevation above the horizon. The construction is the one
    ''' F0 measured (D:\WinTmp\rc\olasse\sombras\impl\tool\ShadowOracle.vb LuzDeSuelo; impl\informe_f0.md §3: D = 335.87 u at 5, 1 and 0.1 degrees on the
    ''' standard body, a floor of 400 u). False below or on the horizon (<see cref="GroundLit"/>) and for a box that is not one.</summary>
    Friend Function GroundFootprint(dirToLight As Vector3, drawnMin As Vector3, drawnMax As Vector3, groundZ As Double, floorHalf As Double,
                                    ByRef fpMin As Vector3, ByRef fpMax As Vector3) As Boolean
        If Not GroundLit(dirToLight) Then Return False
        If Not (Finite(drawnMin) AndAlso Finite(drawnMax)) Then Return False
        If drawnMax.X < drawnMin.X OrElse drawnMax.Y < drawnMin.Y OrElse drawnMax.Z < drawnMin.Z Then Return False
        If Not (floorHalf > 0.0) OrElse Double.IsInfinity(floorHalf) OrElse Double.IsNaN(groundZ) OrElse Double.IsInfinity(groundZ) Then Return False
        Dim ax As Vector3d, ay As Vector3d, az As Vector3d
        If Not Basis(dirToLight, ax, ay, az) Then Return False
        Dim mn As New Vector3d(drawnMin.X, drawnMin.Y, drawnMin.Z), mx As New Vector3d(drawnMax.X, drawnMax.Y, drawnMax.Z)
        Dim recortar = True
#If DEBUG Then
        ' ParityGate shadow-ground, mutant ground-footprint-unclipped (v3 §11.9): the footprint not clipped to the floor (the world coordinates of 10^6 u
        ' near the horizon come back).
        If Fo4GBufferConstants.GateMutantOn("ground-footprint-unclipped") Then recortar = False
#End If
        For i = 0 To 7
            Dim cx = If((i And 1) = 0, CDbl(drawnMin.X), CDbl(drawnMax.X))
            Dim cy = If((i And 2) = 0, CDbl(drawnMin.Y), CDbl(drawnMax.Y))
            Dim cz = If((i And 4) = 0, CDbl(drawnMin.Z), CDbl(drawnMax.Z))
            Dim t = (cz - groundZ) / az.Z
            If Not (t > 0.0) Then Continue For
            Dim px = cx - az.X * t, py = cy - az.Y * t
            If recortar Then px = Math.Clamp(px, -floorHalf, floorHalf) : py = Math.Clamp(py, -floorHalf, floorHalf)
            mn.X = Math.Min(mn.X, px) : mx.X = Math.Max(mx.X, px)
            mn.Y = Math.Min(mn.Y, py) : mx.Y = Math.Max(mx.Y, py)
        Next
        mn.Z = Math.Min(mn.Z, groundZ) : mx.Z = Math.Max(mx.Z, groundZ)
        fpMin = New Vector3(CSng(mn.X), CSng(mn.Y), CSng(mn.Z))
        fpMax = New Vector3(CSng(mx.X), CSng(mx.Y), CSng(mx.Z))
        Return Finite(fpMin) AndAlso Finite(fpMax)
    End Function

    ''' <summary>THE FRAMING OF ONE LIGHT'S GROUND MAP (v3 §4.6): <see cref="Fit"/> - the same octave step, cap and anchors of §4.2-§4.4 - over the light's
    ''' footprint (<see cref="GroundFootprint"/>), with the same casters' box with the eye term for the depth (<paramref name="casterMin"/> /
    ''' <paramref name="casterMax"/>, the character's). Valid = False when the light does not reach the ground (below the horizon) or there is nothing to
    ''' frame. <paramref name="fpMin"/> / <paramref name="fpMax"/>: the footprint (the receiver's quad covers their union, ShadowMapMath.GroundQuadFromFootprint).
    ''' It replaces the ground's sizing of before (a texel ratio to the character's map chosen by eye, v3 §10.1) and its bounding-sphere fit.</summary>
    Friend Function GroundFit(dirToLight As Vector3, drawnMin As Vector3, drawnMax As Vector3, casterMin As Vector3, casterMax As Vector3,
                              groundZ As Double, floorHalf As Double, mapSize As Integer, softness As Double, depth16 As Boolean,
                              ByRef fpMin As Vector3, ByRef fpMax As Vector3) As LightFrame
        If Not GroundFootprint(dirToLight, drawnMin, drawnMax, groundZ, floorHalf, fpMin, fpMax) Then Return New LightFrame With {.Valid = False}
        Return Fit(dirToLight, fpMin, fpMax, casterMin, casterMax, mapSize, softness, depth16)
    End Function

    ''' <summary>THE EMITTER'S VIEW AND PROJECTION RELATIVE TO THE FRAME'S EYE (E-F0-2, E-F0-4): the engine's emitter VS takes clip = (p - eye) R P (Fo4GBufferConstants
    ''' .EngineFrameRows: R the view's rotation, its translation cleared), so the view is the light's basis as a rotation and the orthographic box is expressed relative
    ''' to <paramref name="eye"/>: l = I0 T - Ax . eye, r = l + Side T, b = J0 T - Ay . eye, t = b + Side T, near n = -(WNear - Az . eye), far = n + R_z (the GL view
    ''' looks along -Az: the light depth Az . p = WNear is depth 0). The matrix is the engine's orthographic branch (EngineCameraLaw.Orthographic: M11 = 2 / (r - l),
    ''' M41 = -(l + r) / (r - l), M22 = 2 / (t - b), M42 = -(t + b) / (t - b), M33 = -1 / (f - n), M43 = -(n / (f - n))) with each entry computed in double and rounded
    ''' once (E-F0-4).</summary>
    Friend Sub EmitterMatrices(f As LightFrame, eye As Vector3, ByRef view As Matrix4, ByRef proj As Matrix4)
        Dim e As New Vector3d(eye.X, eye.Y, eye.Z)
        ' OpenTK row-vector: p_view = p V, the columns of V are Ax, Ay, Az (a rotation: the world's origin maps to the origin)
        view = New Matrix4(CSng(f.Ax.X), CSng(f.Ay.X), CSng(f.Az.X), 0.0F,
                           CSng(f.Ax.Y), CSng(f.Ay.Y), CSng(f.Az.Y), 0.0F,
                           CSng(f.Ax.Z), CSng(f.Ay.Z), CSng(f.Az.Z), 0.0F,
                           0.0F, 0.0F, 0.0F, 1.0F)
        Dim w = f.Side * f.T
        Dim l = f.I0 * f.T - Vector3d.Dot(f.Ax, e), r = l + w
        Dim b = f.J0 * f.T - Vector3d.Dot(f.Ay, e), t = b + w
        Dim n = -(f.WNear - Vector3d.Dot(f.Az, e))
        proj = New Matrix4(CSng(2.0 / w), 0.0F, 0.0F, 0.0F,
                           0.0F, CSng(2.0 / w), 0.0F, 0.0F,
                           0.0F, 0.0F, CSng(-1.0 / f.RangeZ), 0.0F,
                           CSng(-(l + r) / w), CSng(-(t + b) / w), CSng(-(n / f.RangeZ)), 1.0F)
    End Sub

    ''' <summary>T / QUnit, ONE TEXEL IN THE COMPARISON'S UNIT (the visibility pass's uTexelInCodes: the planes' slopes and SL3's rho = r uTexelInCodes): a power of
    ''' 2 by construction - T = 2^K (<see cref="Fit"/>), QUnit = Code = 2^M (D16) or RangeZ = 2^(Bits + M) (D32F) - so the pass's product by it is exact (veredicto
    ''' F0 r2 adenda 20 §4) and its binary32 is the value itself. The one owner (Render's upload; ParityGate app-shadow-law [texel-codes] checks the power of
    ''' 2 on every frame of its grid, with the mutant texel-codes-not-pow2: 3 times the value).</summary>
    Friend Function TexelInCodes(f As LightFrame) As Double
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("texel-codes-not-pow2") Then Return 3.0 * f.T / f.QUnit
#End If
        Return f.T / f.QUnit
    End Function

    ''' <summary>THE RECEIVER'S ROWS OF ONE LIGHT RELATIVE TO THE FRAME'S EYE (E-F0-4: the visibility pass rebuilds P_rel = P - eye and never adds the eye): three rows
    ''' (xyz . P_rel + w) built in double and rounded once -
    ''' <list type="bullet">
    ''' <item>U, V: the texel coordinate on the map's grid, s = (Ax . p - I0 T) / T (texel i of the window covers [i, i + 1), its centre i + 1/2; T a power of 2, so
    ''' Ax / T is exact);</item>
    ''' <item>Q: the light depth in the unit of the comparison (LightFrame.QUnit), q = (WNear - Az . p) / QUnit - D16: in codes of the format (the value the map
    ''' holds times 2^b - 1; the code a power of 2); D32F (rev-f39): in units of R_z, the window depth the map holds itself (R_z a power of 2: the rows are the
    ''' code rows times 2^-24 exactly, and its constant is the emitter projection's M43 - EmitterMatrices: CSng((WNear - Az . E) / R_z) - the same float).</item>
    ''' </list></summary>
    Friend Sub ReceiverRows(f As LightFrame, eye As Vector3, ByRef rowU As Vector4, ByRef rowV As Vector4, ByRef rowQ As Vector4)
        Dim e As New Vector3d(eye.X, eye.Y, eye.Z)
        rowU = New Vector4(CSng(f.Ax.X / f.T), CSng(f.Ax.Y / f.T), CSng(f.Ax.Z / f.T), CSng(Vector3d.Dot(f.Ax, e) / f.T - f.I0))
        rowV = New Vector4(CSng(f.Ay.X / f.T), CSng(f.Ay.Y / f.T), CSng(f.Ay.Z / f.T), CSng(Vector3d.Dot(f.Ay, e) / f.T - f.J0))
        rowQ = New Vector4(CSng(-f.Az.X / f.QUnit), CSng(-f.Az.Y / f.QUnit), CSng(-f.Az.Z / f.QUnit), CSng((f.WNear - Vector3d.Dot(f.Az, e)) / f.QUnit))
    End Sub

    ''' <summary>THE TEXELS THE CASTERS CAN COVER IN ONE LIGHT'S LAYER (F6b; the visibility filter's reading, AppShadowGlsl.VisibilityFilterGlsl, uCasterTexels):
    ''' the layer is cleared to 1.0 and the emitter rasterizes only the casters (Render.RenderShadowPass), every vertex of which lies in the casters' box with the
    ''' frame eye's term (<paramref name="boxMin"/> / <paramref name="boxMax"/>: RenderableMesh.CasterBoxForEye, "the box the engine's skinned VS can reach from
    ''' that camera", the box the maps' culling and their near anchoring take, rev-f40). U and V are linear in p (the rows of <see cref="ReceiverRows"/>: u =
    ''' (Ax . p) / T - I0, the layer's texel i covering [i, i + 1)), so the box's projection is the min / max over its 8 corners, in double; a triangle covers a
    ''' texel only where the texel's centre i + 1/2 lies inside it (GL 4.6 14.6.1), so the covered columns lie in [ceil(u_min - 1/2), floor(u_max - 1/2)] and
    ''' the rows likewise. Widened by ONE TEXEL on each side, for the GPU's own rounding of a vertex's projection (binary32 of |p| / T: orders of magnitude
    ''' below one texel; the eye term E-F0-2 is already inside the box). The rectangle changes no pixel: a texel outside it holds the cleared 1.0, which is lit
    ''' (appLit) whatever the reference - it only says what the reading may skip. (i_min, j_min, i_max, j_max), clamped to the Integer range.</summary>
    Friend Function CasterTexels(f As LightFrame, boxMin As Vector3, boxMax As Vector3) As (IMin As Integer, JMin As Integer, IMax As Integer, JMax As Integer)
        Dim uMin = Double.PositiveInfinity, uMax = Double.NegativeInfinity, vMin = Double.PositiveInfinity, vMax = Double.NegativeInfinity
        For i = 0 To 7
            Dim p As New Vector3d(If((i And 1) = 0, boxMin.X, boxMax.X), If((i And 2) = 0, boxMin.Y, boxMax.Y), If((i And 4) = 0, boxMin.Z, boxMax.Z))
            Dim u = Vector3d.Dot(f.Ax, p) / f.T - f.I0, v = Vector3d.Dot(f.Ay, p) / f.T - f.J0
            uMin = Math.Min(uMin, u) : uMax = Math.Max(uMax, u) : vMin = Math.Min(vMin, v) : vMax = Math.Max(vMax, v)
        Next
        Return (TexelIndex(Math.Ceiling(uMin - 0.5) - 1.0), TexelIndex(Math.Ceiling(vMin - 0.5) - 1.0),
                TexelIndex(Math.Floor(uMax - 0.5) + 1.0), TexelIndex(Math.Floor(vMax - 0.5) + 1.0))
    End Function

    ''' <summary>A whole texel index in Double clamped to the Integer range (<see cref="CasterTexels"/>; a box far outside the window stays outside).</summary>
    Private Function TexelIndex(x As Double) As Integer
        Return CInt(Math.Clamp(x, CDbl(Integer.MinValue), CDbl(Integer.MaxValue)))
    End Function

    Private Function Finite(v As Vector3) As Boolean
        Return Single.IsFinite(v.X) AndAlso Single.IsFinite(v.Y) AndAlso Single.IsFinite(v.Z)
    End Function

End Module

Imports System.Collections.Generic
Imports NiflySharp.Blocks
Imports NiflySharp.Structs
Imports NiflySharp.Enums

''' <summary>THE VALUE A MATERIAL CONTROLLER GIVES AT THE PREVIEW'S REST (ScaledTimeAtRest: the clock's zero, CLAMP held at its end - user decisions 6-oct and 12-oct-2026; 6-oct: the
''' animated material still, with the game's value at t = 0). Transcribed from Fallout4.exe 1.11.240.0 / SkyrimSE.exe (identical
''' code; scripts and disassembly: scratchpad grupo-e\re_ctrl).
''' <para>The clock: every controller of the corpus that writes is APP_TIME (flags bit 0 clear), so its scaled time follows the
''' engine's global clock (FO4 0x1430E8940, from 0 at launch, + the frame delta, 0x1402D1B40): the game has no fixed instant per
''' object. The preview uses the clock's origin, 0 - the first update with lastTime = -FLT_MAX gives t * freq + phase
''' (0x1416CB23C..2AF / 0x140EF86D0) = phase.</para>
''' <para>Holes, declared: StartAnimations (0x1416CB020) activates inactive controllers; which loads call it is NOT TRACED - an
''' inactive controller writes nothing here (its Update returns at bit 3). A manager-controlled controller writes what the sequences
''' that run put in its NiBlend* interpolator: the ones the model's own behavior graph holds at rest, in both games (SseOwnGraphLaw; Fallout 4
''' 0x1413A7ED0 -&gt; 0x14080B980 -&gt; 0x141735BB0, RE-Tooling docs\art_object\re.md 1.6); without one the count is 0 (0x1417442D7)
''' and it writes nothing. TBC keys: the tangents the load fills (FloatTbcTangents, Point3Coefficients; ola 0c parte 2,
''' resultado5 R2). Several controllers on one variable: the chain order of UpdateControllers (0x1416CF440), last one wins -
''' DEDUCED from the call order. The controller's time: ControllerTimeAtRest, the one preamble of every Update; the derived key
''' data: KeyFillLaw; the NiTransformController's transform at rest: TransformRestLaw.</para></summary>
Friend Module ControllerRestLaw

    Private ReadOnly NegMax As Single = BitConverter.Int32BitsToSingle(&HFF7FFFFF)
    Private ReadOnly PosMax As Single = BitConverter.Int32BitsToSingle(&H7F7FFFFF)
    ''' <summary>pi / 180 as the exe writes it (0x14224BB57 / 0x14157BFF7: cos(v * 0.0174532924)).</summary>
    Private ReadOnly DegToRad As Single = BitConverter.Int32BitsToSingle(&H3C8EFA35)

    ''' <summary>NiTimeController::ComputeScaledTime (FO4 0x1416CB210, SSE 0x140EF86D0) at the preview's rest. LOOP / REVERSE at the
    ''' FIRST update with clock 0 (user decision 6-oct-2026): st = (0 * freq + 0) + phase (APP_INIT: delta 0, the same), then the
    ''' cycle when [lo, hi] is set (hi &lt;&gt; -FLT_MAX and lo &lt;&gt; +FLT_MAX): LOOP st = fmodf(st - lo, span) + lo, + span if below lo;
    ''' REVERSE x = fmodf(st, 2 span), + 2 span if negative, lo + (2 span - x) past span else lo + x; a zero span gives lo. CLAMP
    ''' (cycle 2, and 3 on the same path) has no cycle, so the value the game holds once the clock T (0x1430E8940, + the frame
    ''' delta at 0x1402D1B61) has taken st = T * freq + phase out of [lo, hi] (user decision 12-oct-2026): past hi for freq &gt; 0,
    ''' below lo for freq &lt; 0, phase for freq = 0. Then r = st &gt; hi ? hi : max(lo, st), and backwards (bit 4)
    ''' r = hi - (r - lo). fmodf of the CRT (0x1422C47BC).</summary>
    Friend Function ScaledTimeAtRest(c As NiTimeController) As Single
        Dim fl = CInt(c.Flags.Value)
        Dim r = CycleAtRest((fl >> 1) And 3, c.Frequency, c.Phase, c.StartTime, c.StopTime)
        If (fl And &H10) <> 0 Then r = c.StopTime - (r - c.StartTime)
        Return r
    End Function

    ''' <summary>ScaledTimeAtRest without the backwards bit, of a <paramref name="cycle"/> (0 LOOP, 1 REVERSE, 2 and 3 CLAMP) between <paramref name="lo"/> and
    ''' <paramref name="hi"/>: the one law of the time at rest, of a controller and of a NiControllerSequence (SseOwnGraphLaw.SequenceTimeAtRest).</summary>
    Friend Function CycleAtRest(cycle As Integer, frequency As Single, phase As Single, lo As Single, hi As Single) As Single
        Dim st = (0.0F * frequency + 0.0F) + phase
        If hi <> NegMax AndAlso lo <> PosMax Then
            Select Case cycle
                Case 0
                    Dim span = hi - lo
                    If span = 0.0F Then
                        st = lo
                    Else
                        st = FModF(st - lo, span) + lo
                        If Not (st >= lo) Then st += span
                    End If
                Case 1
                    Dim span = hi - lo
                    If span = 0.0F Then
                        st = lo
                    Else
                        Dim two = span + span
                        Dim x = FModF(st, two)
                        If Not (x >= 0.0F) Then x += two
                        st = If(x > span, lo + (two - x), lo + x)
                    End If
                Case Else
                    If frequency > 0.0F Then
                        st = PosMax
                    ElseIf frequency < 0.0F Then
                        st = NegMax
                    End If
            End Select
        End If
        Return If(st > hi, hi, Math.Max(lo, st))
    End Function

    ''' <summary>THE time a controller's Update runs its interpolator at, on the controller's first update - the one preamble every
    ''' Update the rest laws read shares, compared instruction by instruction (D:\WinTmp\rc\ola0c\re7\preamble.py: identical): FO4
    ''' 0x14224A7C0 lighting float, 0x14224B420 lighting colour, 0x14224BA30 effect float, 0x14224C080 effect colour, 0x14224C5C0
    ''' NiAlphaProperty TestRef, 0x141744FD0 NiVisController, 0x141745490 NiTransformController; SSE 0x14157AC20, 0x14157B890,
    ''' 0x14157BED0, 0x14157C540, 0x14157CA50, 0x140F8A340, 0x140F69760 (FO4 0x1417454A3..53A). Bit 5 (manager-controlled): -FLT_MAX
    ''' ([0x14268C5A4]). Bit 3 clear (inactive): the interpolator's vt+0x1C8 / vt+0x1B8 refuses (FO4 0x14174B430 / SSE 0x140F6CD60,
    ''' `xor al, al`, the entry of every float / Point3 / bool / transform / blend / path interpolator), Nothing = no write. Active, the
    ''' update time differs from [+0x28] (-FLT_MAX from the ctor FO4 0x1416CADB7 / SSE 0x140EF8277 at the first update); with bit 6
    ''' (ComputeScaledTime) the scaled time (vt+0x170 / vt+0x158 = ScaledTimeAtRest), which, equal to the stored [+0x30] (-FLT_MAX from
    ''' the ctor, 0x1416CADBE / 0x140EF827E) or unordered without bit 7 (ForceUpdate), refuses as above; without bit 6 the stored
    ''' [+0x30], -FLT_MAX.</summary>
    Friend Function ControllerTimeAtRest(c As NiTimeController) As Single?
        Dim fl = CInt(c.Flags.Value)
        If (fl And &H20) <> 0 Then Return NegMax
        If (fl And 8) = 0 Then Return Nothing
        If (fl And &H40) = 0 Then Return NegMax
        Dim st = ScaledTimeAtRest(c)
        If SameOrUnordered(st, NegMax) AndAlso (fl And &H80) = 0 Then Return Nothing
        Return st
    End Function

    ''' <summary>The CRT fmodf the exe imports (IAT 0x142441108): C fmod semantics (sign of the dividend), which .NET's % on Single
    ''' implements (ECMA-335 rem = C fmod).</summary>
    Private Function FModF(a As Single, b As Single) As Single
        Return a Mod b
    End Function

    ''' <summary>GenInterp of a float key group (FO4 0x14174C400 = SSE 0x140F6ECB0) from lastIdx 0: one key or t = -FLT_MAX (or
    ''' unordered: `ucomiss; je`) =&gt; key 0; i advances while t &gt; key(i+1).time; past the last key =&gt; its value; u = (t - t_i) /
    ''' (t_i+1 - t_i). The key function of the type (table FO4 0x14344A080 / SSE 0x14331E040): LINEAR (1 - u) v0 + u v1 (0x141775810 /
    ''' 0x140F98A10); CONST/step u &gt;= 1 ? v1 : v0 (0x141770230 / 0x140F92DC0); QUADRATIC Hermite with D0 = the SECOND file tangent of
    ''' key i (Backward) and D1 = the FIRST of key i+1 (Forward) (load 0x14176A770 / 0x140F8DD00; 0x141775840 / 0x140F98A40); TBC the
    ''' same Hermite (0x1417758B0 / 0x140F98AB0) with D0 = DD of key i and D1 = DS of key i+1 (0x141771760 / 0x140F94550), the tangents
    ''' the load fills (KeyFillLaw.FloatTangents); type 0 (0x14174C3A0 / 0x140F6EC50: ret, the caller's stack) and any other: Nothing = no
    ''' write.</summary>
    Friend Function FloatAt(kg As KeyGroup(Of Single), t As Single) As Single?
        Dim k = kg.Keys
        If k Is Nothing OrElse k.Count = 0 Then Return Nothing
        Dim n = k.Count
        If n = 1 OrElse SameOrUnordered(t, NegMax) Then Return k(0).Value
        Dim i = 0
        While i + 1 <= n - 1 AndAlso t > k(i + 1).Time
            i += 1
        End While
        If i + 1 >= n Then Return k(i).Value
        Dim u = (t - k(i).Time) / (k(i + 1).Time - k(i).Time)
        Dim v0 = k(i).Value, v1 = k(i + 1).Value
        Select Case kg.Interpolation
            Case KeyType.LINEAR_KEY : Return (1.0F - u) * v0 + u * v1
            Case KeyType.CONST_KEY : Return If(u >= 1.0F, v1, v0)
            Case KeyType.QUADRATIC_KEY : Return Hermite(v0, v1, k(i).Backward, k(i + 1).Forward, u)
            Case KeyType.TBC_KEY
                Dim tg = KeyFillLaw.FloatTangents(k)
                Return Hermite(v0, v1, tg(i).DD, tg(i + 1).DS, u)
        End Select
        Return Nothing
    End Function

    ''' <summary>Point3 GenInterp (FO4 0x14174D500 = SSE 0x140F6FDB0): one key or t = -FLT_MAX (or unordered) =&gt; key 0; from lastIdx 0
    ''' i advances while t &gt; key(i+1).time, j = min(i + 1, n - 1), u = 1 when t_j = t_i or unordered (`ucomiss; je`), else
    ''' (t - t_i) / (t_j - t_i). The key function of the type (table FO4 0x14344A0B0 / SSE 0x14331E070): LINEAR u P_j + (1 - u) P_i
    ''' per component (0x14176E930 / 0x140F912D0); CONST u &gt;= 1 ? P_j : P_i (0x141770850 / 0x140F934A0); QUADRATIC and TBC the
    ''' polynomial ((C u + B) u + D) u + P_i on the coefficients the load fills for key i (0x14176B8B0 / 0x140F8EF40, 0x141772450 /
    ''' 0x140F953C0; KeyFillLaw.Point3Coefficients) - past the last key (i = n - 1) its B / C were never written (the fill stops at n - 2; the key
    ''' array is the allocator's, 0x141771FA0 / 0x140F94EA0): Nothing; type 0 the zero vector (0x14174DB90 / 0x140F70470).</summary>
    Friend Function Point3At(kg As KeyGroup(Of System.Numerics.Vector3), t As Single) As System.Numerics.Vector3?
        Dim k = kg.Keys
        If k Is Nothing OrElse k.Count = 0 Then Return Nothing
        Dim n = k.Count
        If n = 1 OrElse SameOrUnordered(t, NegMax) Then Return k(0).Value
        Dim i = 0
        While i + 1 <= n - 1 AndAlso t > k(i + 1).Time
            i += 1
        End While
        Dim j = Math.Min(i + 1, n - 1)
        Dim u = If(SameOrUnordered(k(j).Time, k(i).Time), 1.0F, (t - k(i).Time) / (k(j).Time - k(i).Time))
        Dim a = k(i), b = k(j)
        Select Case kg.Interpolation
            Case KeyType.LINEAR_KEY
                Return New System.Numerics.Vector3(u * b.Value.X + (1.0F - u) * a.Value.X, u * b.Value.Y + (1.0F - u) * a.Value.Y, u * b.Value.Z + (1.0F - u) * a.Value.Z)
            Case KeyType.CONST_KEY
                Return If(u >= 1.0F, b.Value, a.Value)
            Case KeyType.QUADRATIC_KEY, KeyType.TBC_KEY
                If i = n - 1 Then Return Nothing
                Dim c = KeyFillLaw.Point3Coefficients(k, kg.Interpolation)(i)
                Return New System.Numerics.Vector3(((c.C.X * u + c.B.X) * u + c.D.X) * u + a.Value.X,
                                                   ((c.C.Y * u + c.B.Y) * u + c.D.Y) * u + a.Value.Y,
                                                   ((c.C.Z * u + c.B.Z) * u + c.D.Z) * u + a.Value.Z)
            Case CType(0UI, KeyType)
                Return System.Numerics.Vector3.Zero
        End Select
        Return Nothing
    End Function

    ''' <summary>`ucomiss a, b` with `je`: equal or unordered (the exe's test against -FLT_MAX and between key times).</summary>
    Friend Function SameOrUnordered(a As Single, b As Single) As Boolean
        Return Not (a < b OrElse a > b)
    End Function

    ''' <summary>The exe's Hermite (0x141775840): a = D0 + D1; b = (D0 + D0) + D1; d = P1 - P0; c3 = d * 3 - b; c2 = a - (d + d);
    ''' r = ((c2 u + c3) u + D0) u + P0.</summary>
    Private Function Hermite(p0 As Single, p1 As Single, d0 As Single, d1 As Single, u As Single) As Single
        Dim a = d0 + d1
        Dim b = (d0 + d0) + d1
        Dim d = p1 - p0
        Dim c3 = d * 3.0F - b
        Dim c2 = a - (d + d)
        Return ((c2 * u + c3) * u + d0) * u + p0
    End Function

    ''' <summary>The interpolator's output for the controller's first update: its float value slot (FloatValueAt, the Update of each
    ''' class) at the controller's time at rest (ControllerTimeAtRest). Nothing = it writes nothing, or not determinable. A NiBlend*
    ''' interpolator with no sequence writes nothing (count 0, 0x1417442D7; BlendTermsAt). Manager-controlled (bit 5):
    ''' Update evaluates at the interpolator's initial lastTime (-FLT_MAX) =&gt; the pose. Inactive (bit 3 clear): nothing. A scaled
    ''' time equal to the stored -FLT_MAX: nothing (0x14224BA30 / 0x14157BED0 and the other three Updates).
    ''' <para>S6 F2: <paramref name="nif"/> is the NIF the interpolator lives in - the one resolution of what it links (its key data, a
    ''' blend's items, a B-spline's data and basis), for every caller.</para>
    ''' <para>Why the manager-controlled path gives the pose (rev-06, scratchpad grupo-e/re_e3v2/ctor_lastTime.py): Update returns the
    ''' stored value +0x18 when t equals lastTime +0x10 (FO4 0x14173D558 / 0x141762288, SSE 0x140F616B8). +0x10 = -FLT_MAX from the
    ''' NiInterpolator constructor (FO4 0x14174B455, SSE 0x140F6CD85), which every NiFloatInterpolator / NiPoint3Interpolator
    ''' constructor reaches through NiKeyBasedInterpolator's (FO4 0x14174BEC0, SSE 0x140F6E9C0; float FO4 0x14173D3D0 / 0x14173D490 /
    ''' 0x14173D4F0 / 0x14173D910, SSE 0x140F61520 / 0x140F615F0 / 0x140F61650 / 0x140F61A70; point3 FO4 0x1417620D0 / 0x1417621B0 /
    ''' 0x141762220 / 0x141762740, SSE 0x140F84B50 / 0x140F84C30 / 0x140F84CA0 / 0x140F851C0). LoadBinary does not write it: float FO4
    ''' 0x14173D210 / SSE 0x140F61340 write +0x18 (the pose) and +0x20 (data), point3 FO4 0x141761F40 / SSE 0x140F849C0 write
    ''' +0x18..0x20 and +0x28; their base LoadBinary (FO4 0x14174BC00 -&gt; 0x14174B230 -&gt; 0x1416BAC60, SSE 0x140F6E5B0 -&gt; 0x140F6CBB0
    ''' -&gt; 0x140EDC790) is a bare ret, and LinkObject (FO4 0x14174BC10 -&gt; 0x1416BAC70) as well.</para></summary>
    Friend Function FloatAtRest(c As NiSingleInterpController, interp As NiInterpolator, nif As NiflySharp.NifFile, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As Single?
        Dim t = ControllerTimeAtRest(c)
        If Not t.HasValue Then Return Nothing
        Dim hole As String = Nothing
        Return FloatValueAt(interp, t.Value, nif, hole, Nothing, lectura)
    End Function

    ''' <summary>FloatAtRest's law with the Point3 value slot (Point3ValueAt).</summary>
    Friend Function Point3AtRest(c As NiSingleInterpController, interp As NiInterpolator, nif As NiflySharp.NifFile, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As System.Numerics.Vector3?
        Dim t = ControllerTimeAtRest(c)
        If Not t.HasValue Then Return Nothing
        Dim hole As String = Nothing
        Return Point3ValueAt(interp, t.Value, nif, hole, Nothing, lectura)
    End Function

    ''' <summary>S6 F2: THE float value slot of an interpolator - its Update at time <paramref name="t"/> from the state the load leaves
    ''' (FO4 vt+0x160, slot 44; SSE vt+0x148) - over the closed list of the classes with code of their own (SSE s6_re 2; FO4
    ''' impl\re\out\g1_re_k_fo4_ranuras.txt, the same four): NiFloatInterpolator (FO4 0x14173D540, SSE 0x140F616A0), NiBlendFloatInterpolator
    ''' (FO4 0x1417442C0 / SSE 0x140F68A10, BlendFloatAt), NiBSplineFloatInterpolator (FO4 0x141757940 / SSE 0x140F7A750) and NiBSplineCompFloatInterpolator
    ''' (0x141756220 / 0x140F78FA0) (BSplineAt); any other class is the base's `xor al, al` (FO4 0x14174B2B0, SSE 0x140F6CC30): no write. The
    ''' one seat of every reader of a float interpolator (the material controllers, NiLightRadiusController, the Look At's children).
    ''' Nothing = no write, or not determinable with the reason in <paramref name="hole"/>.</summary>
    Friend Function FloatValueAt(interp As NiInterpolator, t As Single, nif As NiflySharp.NifFile, ByRef hole As String, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As Single?
        Return FloatValueAt(interp, t, nif, hole, Nothing, lectura)
    End Function

    Private Function FloatValueAt(interp As NiInterpolator, t As Single, nif As NiflySharp.NifFile, ByRef hole As String,
                                  enCurso As HashSet(Of NiInterpolator), lectura As SseOwnGraphLaw.GraphReading) As Single?
        Select Case True
            Case TypeOf interp Is NiBSplineFloatInterpolator          ' and NiBSplineCompFloatInterpolator, its subclass (nif.xml:4118)
                Dim v = BSplineAt(DirectCast(interp, NiBSplineInterpolator), t, nif, hole)
                Return If(v Is Nothing, CType(Nothing, Single?), v(0))
            Case TypeOf interp Is NiBlendFloatInterpolator
                Return BlendFloatAt(DirectCast(interp, NiBlendFloatInterpolator), t, nif, hole, enCurso, lectura)
            Case TypeOf interp Is NiFloatInterpolator
                Dim fi = DirectCast(interp, NiFloatInterpolator)
                Dim v = FloatInterpolatorAt(fi, nif.GetBlock(fi.Data), t)
                If Not v.HasValue Then hole = "a key of type 0 (the caller's stack) or of an unknown type: not determinable" : Return Nothing
                ' D6 (S6 F2.1): an INVALID result - equal to -FLT_MAX or unordered (NaN): ucomiss / je - writes nothing, the pose (SSE
                ' 0x140F616C4..D0, FO4 0x14173D564..570) and GenInterp's (SSE 0x140F6171C..728, FO4 0x14173D5C1..5C8) alike.
                If SameOrUnordered(v.Value, NegMax) Then Return Nothing
                Return v
        End Select
        Return Nothing
    End Function

    ''' <summary>S6 F2: THE Point3 value slot (FO4 vt+0x150, slot 42; SSE vt+0x138), as FloatValueAt over its closed list: NiPoint3Interpolator
    ''' (FO4 0x141762270, SSE 0x140F84CF0), NiBlendPoint3Interpolator (FO4 0x141751330 / SSE 0x140F73DC0, BlendPoint3At), NiBSplinePoint3Interpolator
    ''' (FO4 0x141758010 / SSE 0x140F7AE70) and NiBSplineCompPoint3Interpolator (FO4 0x141756860 / SSE 0x140F79610) (BSplineAt); any other class the base's
    ''' (FO4 0x14174B2D0, SSE 0x140F6CC50): no write.</summary>
    Friend Function Point3ValueAt(interp As NiInterpolator, t As Single, nif As NiflySharp.NifFile, ByRef hole As String, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As System.Numerics.Vector3?
        Return Point3ValueAt(interp, t, nif, hole, Nothing, lectura)
    End Function

    Private Function Point3ValueAt(interp As NiInterpolator, t As Single, nif As NiflySharp.NifFile, ByRef hole As String,
                                   enCurso As HashSet(Of NiInterpolator), lectura As SseOwnGraphLaw.GraphReading) As System.Numerics.Vector3?
        Select Case True
            Case TypeOf interp Is NiBSplinePoint3Interpolator         ' and NiBSplineCompPoint3Interpolator, its subclass (nif.xml:4130)
                Dim v = BSplineAt(DirectCast(interp, NiBSplineInterpolator), t, nif, hole)
                Return If(v Is Nothing, CType(Nothing, System.Numerics.Vector3?), New System.Numerics.Vector3(v(0), v(1), v(2)))
            Case TypeOf interp Is NiBlendPoint3Interpolator
                Return BlendPoint3At(DirectCast(interp, NiBlendPoint3Interpolator), t, nif, hole, enCurso, lectura)
            Case TypeOf interp Is NiPoint3Interpolator
                Dim pi = DirectCast(interp, NiPoint3Interpolator)
                Dim v = Point3InterpolatorAt(pi, nif.GetBlock(pi.Data), t)
                If Not v.HasValue Then hole = "past its last key or of an unknown type: not determinable" : Return Nothing
                ' D6 (S6 F2.1): INVALID only when x, y and z are each equal to -FLT_MAX or unordered (the pose SSE 0x140F84D22..D52, FO4
                ' FO4 0x1417622AA..2D2; GenInterp's SSE 0x140F84DB2..DDA, FO4 0x141762337..35A; the -FLT_MAX of each from .data SSE 0x1420CF2C0..C8).
                Dim p = v.Value
                If SameOrUnordered(p.X, NegMax) AndAlso SameOrUnordered(p.Y, NegMax) AndAlso SameOrUnordered(p.Z, NegMax) Then Return Nothing
                Return v
        End Select
        Return Nothing
    End Function

    ' ---- S6 F2.2 (D7): the B-spline interpolators ----

    ''' <summary>1/3 and 1/6 as the basis reads them (SSE .rdata 0x141895364 / 0x141869DD8, FO4 0x1424D727C / 0x142478F10).</summary>
    Private ReadOnly OneThird As Single = BitConverter.Int32BitsToSingle(&H3EAAAAAB)
    Private ReadOnly OneSixth As Single = BitConverter.Int32BitsToSingle(&H3E2AAAAB)
    ''' <summary>The decoder's scale of a compressed control point (SSE 0x14156B205 mulss [0x141A24258], FO4 0x1422C9810 [0x14262FAE0]:
    ''' 0x38000100 = 1 / 32767).</summary>
    Private ReadOnly CompactScale As Single = BitConverter.Int32BitsToSingle(&H38000100)

    ''' <summary>S6 F2.2 (D7): THE Update of the four B-spline interpolators, one seat (the value they write, one float or three):
    ''' NiBSplineFloatInterpolator SSE 0x140F7A750 / FO4 0x141757940, NiBSplineCompFloatInterpolator SSE 0x140F78FA0 / FO4 0x141756220,
    ''' NiBSplinePoint3Interpolator SSE 0x140F7AE70 / FO4 0x141758010, NiBSplineCompPoint3Interpolator SSE 0x140F79610 / FO4 0x141756860. t equal (or
    ''' unordered) to the lastTime [+0x10] (-FLT_MAX from the NiInterpolator ctor, FloatAtRest's para) =&gt; the stored value [+0x30] (the
    ''' file's Value: the loads SSE 0x140F7A481 / 0x140F7ABB8); the handle [+0x34] (Point3 [+0x3C]) = &amp;HFFFF =&gt; the same; else
    ''' NiBSplineData::GetValue (SSE 0x140F77110 = FO4 0x141754470; compressed SSE 0x140F77460 = FO4 0x1417547C0, with the offset [+0x38] and
    ''' the half range [+0x3C], Point3 [+0x40] / [+0x44]) at u = (t - start [+0x18]) / (stop [+0x1C] - start), into [+0x30]. Always writes
    ''' (returns true, SSE 0x140F7A7C8, FO4 0x1417579B8). GetValue, its compressed form, the basis and the decoder are the same code in the two
    ''' exes (impl\re\out\g1_re_b.txt, 0 differences), and this transcription is the exes' result bit for bit (impl\re\scripts\g1_emu_bspline.py:
    ''' the four Updates of both exes run, 5,019 cases). Nothing = not determinable (<paramref name="hole"/>): the exe reads memory the file
    ''' does not fix - a basis never computed (fewer than 4 control points, BSplineBasis) or a control point outside the data's array - or
    ''' follows a null data / basis link.</summary>
    Friend Function BSplineAt(bi As NiBSplineInterpolator, t As Single, nif As NiflySharp.NifFile, ByRef hole As String) As Single()
        Dim valor As Single(), handle As UInteger, comp = False, offset = 0.0F, halfRange = 0.0F
        Select Case True
            Case TypeOf bi Is NiBSplineCompFloatInterpolator
                Dim x = DirectCast(bi, NiBSplineCompFloatInterpolator)
                valor = {x.Value} : handle = x.Handle : comp = True : offset = x.FloatOffset : halfRange = x.FloatHalfRange
            Case TypeOf bi Is NiBSplineFloatInterpolator
                Dim x = DirectCast(bi, NiBSplineFloatInterpolator)
                valor = {x.Value} : handle = x.Handle
            Case TypeOf bi Is NiBSplineCompPoint3Interpolator
                Dim x = DirectCast(bi, NiBSplineCompPoint3Interpolator)
                valor = {x.Value.X, x.Value.Y, x.Value.Z} : handle = x.Handle : comp = True : offset = x.PositionOffset : halfRange = x.PositionHalfRange
            Case TypeOf bi Is NiBSplinePoint3Interpolator
                Dim x = DirectCast(bi, NiBSplinePoint3Interpolator)
                valor = {x.Value.X, x.Value.Y, x.Value.Z} : handle = x.Handle
            Case Else
                Return Nothing                                            ' no float / Point3 slot of its own (s6_re 2; g1_re_k)
        End Select
        If SameOrUnordered(t, NegMax) Then Return valor                ' ucomiss t, [+0x10]; jne: SSE 0x140F7A768..776, FO4 0x141757958..964
        If handle = &HFFFFUI Then Return valor                          ' cmp eax, 0xFFFF; je: SSE 0x140F7A789..78E, FO4 0x141757979..97E
        Dim sd = nif.GetBlock(bi.SplineData), bd = nif.GetBlock(bi.BasisData)
        If sd Is Nothing OrElse bd Is Nothing Then
            hole = "a B-spline interpolator without its data or its basis (a null link): not determinable" : Return Nothing
        End If
        Dim u = (t - bi.StartTime) / (bi.StopTime - bi.StartTime)      ' SSE 0x140F7A790..7BA, FO4 0x141757980..9AA
        Dim d = valor.Length                                            ' r9d = 1 / 3: SSE 0x140F7A7A7, 0x140F7AED6
        Dim mn As Integer, b(3) As Single
        If Not BSplineBasis(EngineX86.Int32Of(CLng(bd.NumControlPoints)), u, mn, b) Then
            hole = $"a B-spline basis of {bd.NumControlPoints} control points: the exe computes no value below 4 (its ctor leaves them unset): not determinable"
            Return Nothing
        End If
        ' GetValue: the 4 d control points from min * d (imul r32) + the handle (zero-extended), SSE 0x140F7715F..181 / 0x140F774B1..4F4
        Dim inicio As Long = (CLng(EngineX86.Int32Of(CLng(mn) * d)) And &HFFFFFFFFL) + CLng(handle)
        Dim cuenta As Long = If(comp, If(sd.CompactControlPoints?.Count, 0), If(sd.FloatControlPoints?.Count, 0))
        If inicio + 4 * d > cuenta Then
            hole = $"a B-spline reading control points {inicio}..{inicio + 4 * d - 1} of {cuenta}: memory the file does not fix, not determinable"
            Return Nothing
        End If
        Dim c(4 * d - 1) As Single
        For k = 0 To 4 * d - 1
            If comp Then
                ' the decoder SSE 0x14156B200 = FO4 0x1422C9810: float(short) * (half range * 1/32767) + offset (0x14156B340..353)
                c(k) = CSng(sd.CompactControlPoints(CInt(inicio + k))) * (halfRange * CompactScale) + offset
            Else
                c(k) = sd.FloatControlPoints(CInt(inicio + k))
            End If
        Next
        ' out = B0 c0, then out = Bk ck + out for k = 1..3 (SSE 0x140F7716B..2AC, 0x140F772D0..433; compressed 0x140F774FD..5AF, 0x140F775D0..69C)
        Dim r(d - 1) As Single
        For e = 0 To d - 1
            r(e) = b(0) * c(e)
        Next
        For k = 1 To 3
            For e = 0 To d - 1
                r(e) = b(k) * c(k * d + e) + r(e)
            Next
        Next
        Return r
    End Function

    ''' <summary>NiBSplineBasis&lt;float,3&gt;::Compute (SSE 0x140F77880 = FO4 0x141754BB0, the same code) of a basis with <paramref name="n"/>
    ''' control points (the dword NiBSplineBasisData +0x10, its load SSE 0x140F7668C / FO4 0x141753A9C; compared signed) at
    ''' <paramref name="u"/>: the index = n - 1 when u &gt;= 1 (comiss / jae, 1.0), else cvttss2si((n - 3) u) + 3 (SSE 0x140F778C4..8FA); min =
    ''' index - 3 (SSE 0x140F778FE); x = (n - 3) u (0x140F7791D); then the four values of the open uniform cubic basis by the exe's four paths,
    ''' each with its order of operations: n &gt;= 7 (SSE 0x140F7792A..ADE), n = 6 (0x140F77AE3..C9E), n = 5 (0x140F77CA3..D86), n = 4
    ''' (SSE 0x140F77D88..DDC). Constants (.rdata SSE / FO4): 0.25 SSE 0x141B5BE00 / FO4 0x14292942C, 0.5 SSE 0x141B5BE14 / FO4 0x142929448, 1 SSE 0x141B5BE28 /
    ''' FO4 0x142929458, 2 SSE 0x141B5BE44 / FO4 0x142929498, 3 SSE 0x141B5BE60 / FO4 0x1429294B0, OneThird, OneSixth. False: n &lt; 4, no path writes a value
    ''' (SSE 0x140F77D8B -&gt; 0x140F77DE1). The cache of the last u (+0x24, -1.0 from the ctor 0x140F76AC4) hands back the last computation's
    ''' values: for the same n and u the same as computing them; at -1.0 with no computation before, min = 3 - n is outside the array or
    ''' n &lt; 4 - not determinable either way.</summary>
    Private Function BSplineBasis(n As Integer, u As Single, ByRef mn As Integer, b As Single()) As Boolean
        Dim n3 = EngineX86.Int32Of(CLng(n) - 3)
        Dim fn3 = CSng(n3)                                               ' cvtdq2ps (0x140F778E0..8E5)
        Dim ecx = If(u >= 1.0F, EngineX86.Int32Of(CLng(n) - 1), EngineX86.Int32Of(CLng(EngineX86.Cvttss2si(fn3 * u)) + 3))
        mn = EngineX86.Int32Of(CLng(ecx) - 3)
        Dim x = fn3 * u
        Dim nm1 = EngineX86.Int32Of(CLng(n) - 1), nm2 = EngineX86.Int32Of(CLng(n) - 2)
        If n >= 7 Then
            Dim x13 = If(ecx > 5, CSng(ecx - 5), 0.0F), x2 = If(ecx > 4, CSng(ecx - 4), 0.0F)
            Dim x15 = CSng(EngineX86.Int32Of(CLng(ecx) - 3)), x14 = CSng(EngineX86.Int32Of(CLng(ecx) - 2))
            Dim x11 = If(ecx < nm2, CSng(EngineX86.Int32Of(CLng(ecx) - 1)), fn3), x9 = If(ecx < n3, CSng(ecx), fn3)
            Dim c12 = If(ecx = 3, 1.0F, 0.5F), c4 = If(ecx = nm1, 1.0F, 0.5F)
            Dim c3 = If(ecx = 3, 1.0F, If(ecx = 4, 0.5F, OneThird))
            Dim c10 = If(ecx = 3 OrElse ecx = nm1, 0.5F, OneThird)
            Dim c8 = If(ecx = nm1, 1.0F, If(ecx = nm2, 0.5F, OneThird))
            Dim a14 = x14 - x, a6 = x - x15, a5 = x - x2, a11 = x11 - x, a9 = x9 - x
            Dim p0 = a14 * c12, p1 = a6 * c4, p2 = a14 * c3, p3 = a6 * c8
            Dim q2 = p2 * p0, q3 = p3 * p1, q4 = p1 * a11, a1 = x - x13, q0 = p0 * a5
            Dim r9 = a9 * q3, s4 = q4 + q0, r1 = a1 * q2, r3 = q3 * a6, r0 = q2 * a14
            Dim t4 = s4 * c10, u0 = t4 * a11, u4 = t4 * a5
            b(0) = r0 : b(1) = r1 + u0 : b(2) = r9 + u4 : b(3) = r3
            Return True
        End If
        If n = 6 Then
            If ecx = 3 Then
                Dim b8 = 1.0F - x, b3 = 2.0F - x, b6 = 3.0F - x, b5 = x * 0.25F, xx = x * x
                Dim b0 = b8 * x, c2 = xx * OneSixth, c0 = b0 * 0.5F, c5 = b5 * b3, c4 = b8 * b8
                Dim d5 = c5 + c0, d6 = b6 * c2, e4 = c4 * x, e0 = c4 * b8, e5 = d5 * x, e1 = d5 * b3
                b(0) = e0 : b(1) = e1 + e4 : b(2) = d6 + e5 : b(3) = c2 * x
                Return True
            End If
            Dim g9 = x - 1.0F, g5 = 3.0F - x
            Dim y1, y3, y2, y6 As Single
            If ecx = 4 Then
                Dim h0 = x * 0.5F, h3 = g9 * 0.5F, h8 = 1.0F - h0, h6 = g9 * g9, i3 = h3 * g5, i0 = 2.0F - x
                Dim i6 = h6 * 0.25F, i2 = h8 * h8, i8 = h8 * x, j0 = i0 * i2, j3 = i3 + i8, j0b = i6 * g9, k3 = j3 * OneThird
                b(0) = j0 : y1 = k3 : y3 = k3 * x : y2 = i2 : y6 = i6 : b(3) = j0b
            Else
                Dim m0 = g5 * 0.5F, m4 = x - 2.0F, m2 = g5 * OneThird, n2 = m2 * m0, n0 = m0 * g9, n3b = g5 * m4
                Dim n6 = m4 * m4, o3 = n3b + n0, o0 = n2 * g5, p3 = o3 * 0.5F, p0 = n6 * m4
                b(0) = o0 : y1 = p3 : y3 = p3 * g9 : y2 = n2 : y6 = n6 : b(3) = p0
            End If
            b(1) = y1 * g5 + y2 * x : b(2) = y6 * g5 + y3                ' 0x140F77C7B..C8B
            Return True
        End If
        If n = 5 Then
            Dim w4 = 2.0F - x, w2 = x * 0.5F
            Dim z0, z1 As Single
            If ecx = 3 Then
                Dim w8 = 1.0F - x, ya = w4 * w2, yb = x * x, yc = w8 * x, z2 = yb * 0.25F, zz = ya + yc
                Dim z3 = w8 * w8, a1 = zz * 0.5F, a2 = z2 * w4, a5 = z2 * x, a0 = a1 * x
                b(0) = z3 * w8 : z0 = z3 : z1 = a1 : b(2) = a2 + a0 : b(3) = a5
            Else
                Dim v0 = x - 1.0F, v8 = 1.0F - w2, v1 = w2 + v0, v2 = v0 * v0, v3 = v8 * v8, v1b = v1 * v8
                Dim v5 = v2 * v0, v2b = v2 * w4, v0b = v1b * x
                b(0) = v3 * w4 : z0 = v3 : z1 = v1b : b(2) = v2b + v0b : b(3) = v5
            End If
            b(1) = z1 * w4 + z0 * x                                       ' 0x140F77D6B..D73
            Return True
        End If
        If n = 4 Then
            Dim q8 = 1.0F - x, q4 = x * x, q1 = x * 3.0F, q3 = q8 * q8
            b(0) = q3 * q8 : b(1) = q1 * q3 : b(2) = q4 * 3.0F * q8 : b(3) = q4 * x
            Return True
        End If
        Return False
    End Function

    ' ---- S6 F2.3 (D7, D12): the blend interpolators ----

    ''' <summary>S6 F2.3: a NiBlendInterpolator as its load leaves it (SSE 0x140F5B9C0, FO4 0x141748C40) - what ComputeNormalizedWeights and
    ''' the three Updates read. The fields' offsets: flags +0x18, item count +0x1A, single index +0x1B, priorities +0x1C / +0x1D, items
    ''' +0x20 (0x20 bytes each), threshold +0x30, the sums +0x38 / +0x3C, the high ease spinner +0x40.</summary>
    Friend NotInheritable Class BlendState
        Friend Flags As Byte
        Friend Count As Byte
        Friend SingleIndex As Byte
        Friend HighPriority As Byte
        Friend NextHighPriority As Byte
        Friend WeightThreshold As Single
        Friend HighSumOfWeights As Single
        Friend NextHighSumOfWeights As Single
        Friend HighEaseSpinner As Single
        Friend Items As BlendItem() = Array.Empty(Of BlendItem)()
    End Class

    ''' <summary>An item of BlendState (+0 the interpolator, +8 weight, +0xC normalized weight, +0x10 priority, +0x14 ease spinner, +0x18 its own time, read
    ''' only with bit 0 of the flags). Interpolator Nothing = the null pointer.</summary>
    Friend NotInheritable Class BlendItem
        Friend Interpolator As NiInterpolator
        Friend Weight As Single
        Friend NormalizedWeight As Single
        Friend Priority As Byte
        Friend EaseSpinner As Single
        Friend Time As Single = NegMax
    End Class

    ''' <summary>A manager-controlled blend interpolator before any sequence runs: the ctor's values (SSE 0x140F5CD05..D3A, FO4 0x141749E3A..E6A) over its flags and
    ''' threshold, and <paramref name="size"/> items without interpolator.</summary>
    Friend Function ManagedBlend(flags As Byte, threshold As Single, size As Integer) As BlendState
        Return New BlendState With {.Flags = flags, .WeightThreshold = threshold, .Count = 0, .SingleIndex = &HFF, .HighPriority = &H80, .NextHighPriority = &H80,
                                    .HighSumOfWeights = NegMax, .NextHighSumOfWeights = NegMax, .HighEaseSpinner = NegMax,
                                    .Items = Enumerable.Range(0, size).Select(Function(k) New BlendItem()).ToArray()}
    End Function

    ''' <summary>NiBlendInterpolator::AddInterpInfo (SSE 0x140F5C410) and the frame's writes of a running sequence (NiControllerSequence::Update, SSE
    ''' 0x140F57670..6E1): the first free item (0x140F5C439..452; a full array grows, 0x140F5CD50, to 4 or 2 more: 0x140F5CD86..97) takes the interpolator, its
    ''' weight, its priority, an ease spinner of 1 and the sequence's time; the two highest priorities are kept apart, compared signed (0x140F5C4D4..4EE); one item
    ''' is the single one, more leave none (0x140F5C4F2..50B); the weights are normalized again (bit 2, the sums -FLT_MAX: 0x140F5C515..527).</summary>
    Friend Sub AddInterpInfo(s As BlendState, i As SseOwnGraphLaw.ActiveItem)
        Dim k = Array.FindIndex(s.Items, Function(x) x.Interpolator Is Nothing)
        If k < 0 Then
            k = s.Items.Length
            s.Items = s.Items.Concat(Enumerable.Range(0, Math.Max(4, k + 2) - k).Select(Function(x) New BlendItem())).ToArray()
        End If
        s.Items(k) = New BlendItem With {.Interpolator = i.Interpolator, .Weight = i.Weight, .Priority = i.Priority, .EaseSpinner = 1.0F, .Time = i.Time}
        If SignedByte(i.Priority) > SignedByte(s.NextHighPriority) Then
            If SignedByte(i.Priority) > SignedByte(s.HighPriority) Then
                s.NextHighPriority = s.HighPriority : s.HighPriority = i.Priority
            ElseIf i.Priority <> s.HighPriority Then
                s.NextHighPriority = i.Priority
            End If
        End If
        s.Count = CByte(s.Count + 1)
        s.SingleIndex = If(s.Count = 1, CByte(k), CByte(&HFF))
        s.Flags = CByte(s.Flags Or 4)
        s.HighSumOfWeights = NegMax : s.NextHighSumOfWeights = NegMax : s.HighEaseSpinner = NegMax
    End Sub

    Private Function SignedByte(v As Byte) As Integer
        Return If(v >= 128, CInt(v) - 256, CInt(v))
    End Function

    ''' <summary>A signed byte's bits (the engine compares priorities as bytes).</summary>
    Private Function ByteOf(v As SByte) As Byte
        Return CByte(If(v < 0, CInt(v) + 256, CInt(v)))
    End Function

    ''' <summary>S6 F2.3: BlendState from the file, as the load leaves it. The flags lose bit 2 (COMPUTE_NORMALIZED_WEIGHTS, `and [+0x18],
    ''' 0xFB`: SSE 0x140F5BA17, FO4 0x141748C88). With bit 0 (MANAGER_CONTROLLED) the load stops after the threshold (SSE 0x140F5BB08..B0C,
    ''' FO4 0x141748D56..D5A) and the ctor's values stay: count 0, single index 0xFF, priorities 0x80, sums -FLT_MAX (SSE 0x140F5CD05..D3A,
    ''' FO4 0x141749E3A..E6A), items without interpolator (SSE 0x140F5D44C, FO4 0x141748D10) - until a sequence of the manager runs: the ones the
    ''' model's own graph holds at rest (SseOwnGraphLaw.ActiveItems; pre-S7, the list of 19-dec point 3). Without it the file's count, index,
    ''' priorities, sums and items. Nothing = not determinable: an item's link to a block that is not an interpolator (the exe calls its
    ''' value slot all the same).</summary>
    Friend Function BlendStateAtLoad(bl As NiBlendInterpolator, nif As NiflySharp.NifFile, ByRef hole As String, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As BlendState
        Dim fl = CByte(bl.Flags)
        Dim s As New BlendState With {.Flags = CByte(fl And &HFB), .WeightThreshold = bl.WeightThreshold}
        If (fl And 1) <> 0 Then
            s = ManagedBlend(s.Flags, s.WeightThreshold, bl.ArraySize_by)
            Dim activos = SseOwnGraphLaw.ActiveItems(nif, bl, lectura)
            If activos IsNot Nothing Then
                For Each i In activos : AddInterpInfo(s, i) : Next
            End If
            Return s
        End If
        s.Count = bl.InterpCount_by : s.SingleIndex = bl.SingleIndex_by
        s.HighPriority = ByteOf(bl.HighPriority_sb) : s.NextHighPriority = ByteOf(bl.NextHighPriority_sb)
        s.HighSumOfWeights = bl.HighWeightsSum : s.NextHighSumOfWeights = bl.NextHighWeightsSum : s.HighEaseSpinner = bl.HighEaseSpinner
        Dim items As New List(Of BlendItem)
        For Each it In If(bl.InterpArrayItems, New List(Of NiflySharp.Structs.InterpBlendItem))
            Dim i As NiInterpolator = Nothing
            If it.Interpolator IsNot Nothing AndAlso it.Interpolator.Index >= 0 Then
                i = nif.GetBlock(it.Interpolator)
                If i Is Nothing Then hole = $"a blend item linking block {it.Interpolator.Index}, not an interpolator: not determinable" : Return Nothing
            End If
            items.Add(New BlendItem With {.Interpolator = i, .Weight = it.Weight, .NormalizedWeight = it.NormalizedWeight,
                                          .Priority = it.Priority_by, .EaseSpinner = it.EaseSpinner})
        Next
        s.Items = items.ToArray()
        Return s
    End Function

    ''' <summary>S6 F2.3: NiBlendInterpolator::ComputeNormalizedWeights (SSE 0x140F5C720 = FO4 0x141749810; the case of 2 items SSE
    ''' 0x140F5CF10 = FO4 0x14174A090, the same code, impl\re\out\g1_re_d.txt / g1_re_l.txt), transcribed whole: without bit 2 of the flags it
    ''' returns at once (SSE 0x140F5C727) - the state every load leaves (BlendStateAtLoad), so at rest the weights are the file's; with it, clears
    ''' it, then: count 1 =&gt; the single item's weight 1 (SSE 0x140F5C73C -&gt; 97C); count 2 =&gt; ComputeNormalizedWeightsFor2; else the sums by
    ''' priority (rebuilt when the high sum is -FLT_MAX, SSE 0x140F5C755..7D5), the normalization by (1 - he) nhs + he hs (0x140F5C7DB..880), the
    ''' threshold (SSE 0x140F5C882..8D5), the renormalization (0x140F5C8D7..927) and ONLY_USE_HIGHEST_WEIGHT, bit 1 (0x140F5C929..984, the -1.0
    ''' of SSE 0x1417E2820). Run on both exes against this transcription: 9,842 cases equal bit for bit (impl\re\scripts\g1_emu_bool_cnw.py).
    ''' False = the exe writes or reads outside the item array (a single index or the highest one past the array, fewer than two items for
    ''' the case of 2): not determinable.</summary>
    Friend Function ComputeNormalizedWeights(s As BlendState) As Boolean
        If (s.Flags And 4) = 0 Then Return True
        s.Flags = CByte(s.Flags And &HFB)
        Dim it = s.Items
        If s.Count = 1 Then
            If s.SingleIndex >= it.Length Then Return False
            it(s.SingleIndex).NormalizedWeight = 1.0F
            Return True
        End If
        If s.Count = 2 Then Return ComputeNormalizedWeightsFor2(s)
        Dim cero = 0.0F, hs = s.HighSumOfWeights
        If SameOrUnordered(hs, NegMax) Then                               ' ucomiss [+0x38], [0x1417F4248]; jne
            s.HighSumOfWeights = 0.0F : s.NextHighSumOfWeights = 0.0F : s.HighEaseSpinner = 0.0F : hs = 0.0F
            For Each k In it
                If k.Interpolator Is Nothing Then Continue For
                Dim w = k.Weight * k.EaseSpinner
                If k.Priority = s.HighPriority Then
                    s.HighSumOfWeights = w + s.HighSumOfWeights
                    If k.EaseSpinner > s.HighEaseSpinner Then s.HighEaseSpinner = k.EaseSpinner
                ElseIf k.Priority = s.NextHighPriority Then
                    s.NextHighSumOfWeights = w + s.NextHighSumOfWeights
                End If
            Next
            hs = s.HighSumOfWeights
        End If
        Dim he = s.HighEaseSpinner, uno = 1.0F - he
        Dim total = uno * s.NextHighSumOfWeights + he * hs
        Dim inv = If(total > cero, 1.0F / total, cero)
        For Each k In it
            If k.Interpolator Is Nothing Then Continue For
            If k.Priority = s.HighPriority Then
                k.NormalizedWeight = k.Weight * he * k.EaseSpinner * inv
            ElseIf k.Priority = s.NextHighPriority Then
                k.NormalizedWeight = uno * k.Weight * k.EaseSpinner * inv
            Else
                k.NormalizedWeight = 0.0F
            End If
        Next
        Dim suma = 1.0F
        If Not (cero >= s.WeightThreshold) Then                           ' comiss 0, [+0x30]; jae
            suma = 0.0F
            For Each k In it
                If k.Interpolator Is Nothing Then Continue For
                Dim w = k.NormalizedWeight
                If SameOrUnordered(w, cero) Then Continue For
                If Not (w >= s.WeightThreshold) Then k.NormalizedWeight = 0.0F : w = cero
                suma = suma + w
            Next
        End If
        If Not SameOrUnordered(suma, 1.0F) Then                          ' ucomiss sum, 1.0; je
            Dim inv2 = If(suma > cero, 1.0F / suma, cero)
            For Each k In it                                               ' every item, with or without interpolator (0x140F5C900..927)
                If Not SameOrUnordered(k.NormalizedWeight, cero) Then k.NormalizedWeight = k.NormalizedWeight * inv2
            Next
        End If
        If (s.Flags And 2) <> 0 Then
            Dim mx = -1.0F, mejor = &HFF
            For idx = 0 To it.Length - 1
                Dim w = it(idx).NormalizedWeight
                it(idx).NormalizedWeight = 0.0F
                If w > mx Then mejor = idx                                  ' comiss; cmovbe keeps the best on <= or unordered
                mx = If(w > mx, w, mx)                                      ' maxss w, mx
            Next
            If mejor >= it.Length Then Return False
            it(mejor).NormalizedWeight = 1.0F
        End If
        Return True
    End Function

    ''' <summary>The one item of a blend a reader that takes only one reads (FO4 0x141749A90, the particle emitter's): the single one, or the first of the highest normalized weight above 0; Nothing
    ''' without any.</summary>
    Friend Function HighestItem(s As BlendState) As BlendItem
        If s.Count = 1 Then Return If(s.SingleIndex < s.Items.Length, s.Items(s.SingleIndex), Nothing)
        Dim best As BlendItem = Nothing
        For Each it In s.Items
            If it.Interpolator IsNot Nothing AndAlso it.NormalizedWeight > If(best Is Nothing, 0.0F, best.NormalizedWeight) Then best = it
        Next
        Return best
    End Function

    ''' <summary>ComputeNormalizedWeightsFor2 (SSE 0x140F5CF10, FO4 0x14174A090): the first two items with an interpolator (SSE 0x140F5CF40..F67);
    ''' w = ease spinner * weight; both 0 (or unordered) =&gt; both 0; else by priority (compared signed, SSE 0x140F5CFBC jle / 0x140F5D00E jge): the
    ''' higher's ease spinner 1 =&gt; it 1, the other 0; else the eased pair normalized (SSE 0x140F5CFDF..D06D); equal priorities =&gt; w / (w1 + w2);
    ''' then ONLY_USE_HIGHEST_WEIGHT (SSE 0x140F5D073..0BC) or the threshold (0x140F5D0BD..0E6).</summary>
    Private Function ComputeNormalizedWeightsFor2(s As BlendState) As Boolean
        Dim dos = s.Items.Where(Function(k) k.Interpolator IsNot Nothing).Take(2).ToArray()
        If dos.Length < 2 Then Return False                              ' a null item pointer read: not determinable
        Dim a = dos(0), b = dos(1)
        Dim e1 = a.EaseSpinner, e2 = b.EaseSpinner, w1 = e1 * a.Weight, w2 = e2 * b.Weight
        If SameOrUnordered(w1, 0.0F) AndAlso SameOrUnordered(w2, 0.0F) Then a.NormalizedWeight = 0.0F : b.NormalizedWeight = 0.0F : Return True
        Dim p1 = CInt(a.Priority), p2 = CInt(b.Priority)
        If p1 >= 128 Then p1 -= 256
        If p2 >= 128 Then p2 -= 256
        Dim n2 As Single
        If p1 > p2 Then
            If SameOrUnordered(e1, 1.0F) Then a.NormalizedWeight = 1.0F : b.NormalizedWeight = 0.0F : Return True
            Dim x2 = e1 * w1, x4 = (1.0F - e1) * w2, inv = 1.0F / (x4 + x2)
            a.NormalizedWeight = x2 * inv : n2 = x4 * inv
        ElseIf p1 < p2 Then
            If SameOrUnordered(e2, 1.0F) Then a.NormalizedWeight = 0.0F : b.NormalizedWeight = 1.0F : Return True
            Dim x1 = (1.0F - e2) * w1, x2 = e2 * w2, inv = 1.0F / (x2 + x1)
            a.NormalizedWeight = x1 * inv : n2 = w2 * b.EaseSpinner * inv
        Else
            Dim inv = 1.0F / (w2 + w1)
            n2 = inv * w2 : a.NormalizedWeight = inv * w1
        End If
        b.NormalizedWeight = n2
        If (s.Flags And 2) <> 0 Then
            If n2 > a.NormalizedWeight Then a.NormalizedWeight = 0.0F : b.NormalizedWeight = 1.0F Else a.NormalizedWeight = 1.0F : b.NormalizedWeight = 0.0F
            Return True
        End If
        Dim thr = s.WeightThreshold
        If Not (thr > 0.0F) Then Return True
        Dim reducido = False
        If thr > a.NormalizedWeight Then a.NormalizedWeight = 0.0F : reducido = True
        If thr > b.NormalizedWeight OrElse reducido Then b.NormalizedWeight = 1.0F
        Return True
    End Function

    ''' <summary>The value slot of a blend's child, by the value type (FloatValueAt / Point3ValueAt / BoolValueAt).</summary>
    Private Delegate Function ChildUpdate(Of T As Structure)(i As NiInterpolator, time As Single, nif As NiflySharp.NifFile, ByRef hole As String,
                                                           enCurso As HashSet(Of NiInterpolator), lectura As SseOwnGraphLaw.GraphReading) As T?

    ''' <summary>S6 F2.3: THE part the three blend Updates share (float SSE 0x140F68A10 / FO4 0x1417442C0, Point3 SSE 0x140F73DC0 / FO4 0x141751330,
    ''' bool SSE 0x140F72C00 / FO4 0x141750150; impl\re\out\g1_re_d.txt), from the state the load leaves (BlendStateAtLoad): the count 0 =&gt; no write
    ''' (SSE 0x140F68A92..A94); 1 with bit 0 (a sequence put it there) =&gt; the single item's value as it is, at its own time, whatever its weight (SSE
    ''' 0x140F68A3C..A6A); 1 without it =&gt; the single interpolator [+0x28], which the load reads from a link after the items (SSE 0x140F5BD91..D99, FO4
    ''' 0x141748F25..F2D) that NiflySharp does not read in a 20.2.0.7 file (nif.xml's Single Interpolator ends at 10.1.0.111): not determinable
    ''' (S6 stop, reported to the coordinator); more =&gt; ComputeNormalizedWeights (0x140F68AB4: at rest without bit 2, the file's weights),
    ''' then each item in array order with an interpolator and a normalized weight &gt; 0 (comiss / jbe, SSE 0x140F68AF1..AFA): its child's value
    ''' slot at the blend's time (with bit 0 the item's own time, SSE 0x140F68AFC..B11) gives a term (w, v), or its weight leaves
    ''' the denominator 1 - Σ (SSE 0x140F68B4E; also at time -FLT_MAX or unordered, 0x140F68B11..B18); no term =&gt; no write (0x140F68B7E..B9C).
    ''' A blend inside its own children: the exe recurses without end - not determinable.</summary>
    Private Function BlendTermsAt(Of T As Structure)(bl As NiBlendInterpolator, time As Single, nif As NiflySharp.NifFile, ByRef hole As String,
                                                   enCurso As HashSet(Of NiInterpolator), lectura As SseOwnGraphLaw.GraphReading, child As ChildUpdate(Of T)) As (Terms As List(Of (W As Single, V As T)), Den As Single, One As T?)?
        If enCurso Is Nothing Then enCurso = New HashSet(Of NiInterpolator)(ReferenceEqualityComparer.Instance)
        If Not enCurso.Add(bl) Then hole = "a blend interpolator inside its own children: the exe recurses without end, not determinable" : Return Nothing
        Try
            Dim s = BlendStateAtLoad(bl, nif, hole, lectura)
            If s Is Nothing OrElse s.Count = 0 Then Return Nothing
            Dim propio = (s.Flags And 1) <> 0                               ' each item at its own time
            If s.Count = 1 AndAlso propio Then
                Dim u = s.Items(s.SingleIndex)
                If SameOrUnordered(u.Time, NegMax) Then Return Nothing
                Dim v = child(u.Interpolator, u.Time, nif, hole, enCurso, lectura)
                If Not v.HasValue Then Return Nothing
                Return (Nothing, 1.0F, v)
            End If
            If s.Count = 1 Then
                hole = "a blend interpolator with one item: its single interpolator is a link NiflySharp does not read (SSE 0x140F5BD91, FO4 0x141748F25): not determinable"
                Return Nothing
            End If
            If Not ComputeNormalizedWeights(s) Then hole = "a blend interpolator whose normalization reads or writes outside its items: not determinable" : Return Nothing
            Dim terms As New List(Of (W As Single, V As T))
            Dim den = 1.0F                                                  ' [0x141B5BE28] / FO4 [0x142929458] (0x140F68AB9)
            For Each it In s.Items
                If it.Interpolator Is Nothing OrElse Not (it.NormalizedWeight > 0.0F) Then Continue For
                Dim tt = If(propio, it.Time, time)
                If SameOrUnordered(tt, NegMax) Then den = den - it.NormalizedWeight : Continue For
                Dim ch As String = Nothing
                Dim v = child(it.Interpolator, tt, nif, ch, enCurso, lectura)
                If ch IsNot Nothing Then hole = ch : Return Nothing
                If v.HasValue Then terms.Add((it.NormalizedWeight, v.Value)) Else den = den - it.NormalizedWeight
            Next
            If terms.Count = 0 Then Return Nothing
            Return (terms, den, CType(Nothing, T?))
        Finally
            enCurso.Remove(bl)
        End Try
    End Function

    ''' <summary>NiBlendFloatInterpolator::Update (SSE 0x140F68A10, FO4 0x1417442C0): Σ w v accumulated as w v + acc in item order
    ''' (0x140F68B39..B47), divided by the denominator (divss, 0x140F68B70). The exes run against it: impl\re\scripts\g1_emu_blend.py.</summary>
    Private Function BlendFloatAt(bl As NiBlendFloatInterpolator, time As Single, nif As NiflySharp.NifFile, ByRef hole As String,
                                  enCurso As HashSet(Of NiInterpolator), lectura As SseOwnGraphLaw.GraphReading) As Single?
        Dim r = BlendTermsAt(Of Single)(bl, time, nif, hole, enCurso, lectura, AddressOf FloatValueAt)
        If Not r.HasValue Then Return Nothing
        If r.Value.One.HasValue Then Return r.Value.One
        Dim acc = 0.0F
        For Each x In r.Value.Terms
            acc = x.W * x.V + acc
        Next
        Return acc / r.Value.Den
    End Function

    ''' <summary>NiBlendPoint3Interpolator::Update (SSE 0x140F73DC0, FO4 0x141751330): from the zero vector (.data 0x14331C458..460), each
    ''' component w v + acc (SSE 0x140F73F66..F97); then multiplied by 1 / denominator (0x140F7400C..4033) - not divided as the float one.</summary>
    Private Function BlendPoint3At(bl As NiBlendPoint3Interpolator, time As Single, nif As NiflySharp.NifFile, ByRef hole As String,
                                   enCurso As HashSet(Of NiInterpolator), lectura As SseOwnGraphLaw.GraphReading) As System.Numerics.Vector3?
        Dim r = BlendTermsAt(Of System.Numerics.Vector3)(bl, time, nif, hole, enCurso, lectura, AddressOf Point3ValueAt)
        If Not r.HasValue Then Return Nothing
        If r.Value.One.HasValue Then Return r.Value.One
        Dim ax = 0.0F, ay = 0.0F, az = 0.0F
        For Each x In r.Value.Terms
            ax = x.W * x.V.X + ax : ay = x.W * x.V.Y + ay : az = x.W * x.V.Z + az
        Next
        Dim s = 1.0F / r.Value.Den
        Return New System.Numerics.Vector3(s * ax, s * ay, s * az)
    End Function

    ''' <summary>The term a bool child's byte gives in NiBlendBoolInterpolator::Update, by game (T2-3 of the verifier): Skyrim SE
    ''' float(byte) * w (cvtdq2ps, 0x140F72D27..D39), Fallout 4 (byte &lt;&gt; 0 ? 1.0 : 0.0) * w (0x141750287..2A2). A bool child's Update
    ''' gives 0 / 1 (setne), so the two agree on every reachable byte; G1 (19) reads this with a 2.</summary>
    Friend Function BlendBoolTerm(valor As Byte, w As Single, isSse As Boolean) As Single
        If isSse Then Return CSng(valor) * w
        Return If(valor <> 0, 1.0F, 0.0F) * w
    End Function

    ''' <summary>NiBlendBoolInterpolator::Update (SSE 0x140F72C00, FO4 0x141750150): Σ of BlendBoolTerm as acc + term (0x140F72D3F), divided
    ''' by the denominator (SSE 0x140F72D93), &gt;= 0.5 (comiss / jae, [0x141B5BE14]: 0x140F72D99..DB0) =&gt; 1, else 0 (NaN too).</summary>
    Private Function BlendBoolAt(bl As NiBlendBoolInterpolator, time As Single, nif As NiflySharp.NifFile, isSse As Boolean, ByRef hole As String,
                                 enCurso As HashSet(Of NiInterpolator), lectura As SseOwnGraphLaw.GraphReading) As Byte?
        Dim hijo As ChildUpdate(Of Byte) = Function(i As NiInterpolator, tt As Single, n As NiflySharp.NifFile, ByRef h As String, ec As HashSet(Of NiInterpolator), le As SseOwnGraphLaw.GraphReading) BoolValueAt(i, tt, n, isSse, h, ec, le)
        Dim r = BlendTermsAt(Of Byte)(bl, time, nif, hole, enCurso, lectura, hijo)
        If Not r.HasValue Then Return Nothing
        If r.Value.One.HasValue Then Return r.Value.One
        Dim acc = 0.0F
        For Each x In r.Value.Terms
            acc = acc + BlendBoolTerm(x.V, x.W, isSse)
        Next
        Return CByte(If(acc / r.Value.Den >= 0.5F, 1, 0))
    End Function

    ''' <summary>S5 F7f (task 4): NiFloatInterpolator::Update's value at time <paramref name="t"/> from the state the load leaves (FO4
    ''' 0x14173D540 = SSE 0x140F616A0): t equal to its lastTime -FLT_MAX (or unordered) =&gt; the pose ([+0x18]); otherwise the keys
    ''' (FloatAt, the GenInterp) or, without keys, the pose. Nothing = a key of type 0 (FloatAt's: the caller's stack). The validity of the
    ''' value is each caller's (FloatAtRest: equal to -FLT_MAX; NiLookAtInterpolator's child: ucomiss / je, FO4 0x14173D56C..570).</summary>
    Friend Function FloatInterpolatorAt(fi As NiFloatInterpolator, data As NiFloatData, t As Single) As Single?
        If SameOrUnordered(t, NegMax) Then Return fi.Value
        Return If(data IsNot Nothing AndAlso data.Data.Keys IsNot Nothing AndAlso data.Data.Keys.Count > 0, FloatAt(data.Data, t), fi.Value)
    End Function

    ''' <summary>S5 F7f (task 4): NiPoint3Interpolator::Update's value at time <paramref name="t"/> (FO4 0x141762270 = SSE 0x140F84CF0), as
    ''' FloatInterpolatorAt with the Point3 GenInterp (Point3At). Nothing = past its last key or of an unknown type (not determinable).</summary>
    Friend Function Point3InterpolatorAt(pi As NiPoint3Interpolator, data As NiPosData, t As Single) As System.Numerics.Vector3?
        If SameOrUnordered(t, NegMax) Then Return pi.Value
        Return If(data IsNot Nothing AndAlso data.Data.Keys IsNot Nothing AndAlso data.Data.Keys.Count > 0, Point3At(data.Data, t), pi.Value)
    End Function

    ''' <summary>cos of a falloff angle as the effect controller writes it (vars 1 and 2: cos(v * 0.0174532924), 0x14224BB57).</summary>
    Friend Function FalloffCos(v As Single) As Single
        Return MathF.Cos(v * DegToRad)
    End Function

    ''' <summary>Ola 0c pto 13: the threshold byte a BSNiAlphaPropertyTestRefController writes from its value (FO4 0x14224C5C0, SSE
    ''' 0x14157CA50): clamped to [0, 255] (FO4 [0x1429295E8] = SSE [0x141B5BF6C] = 255.0) and truncated (cvttss2si) into the
    ''' NiAlphaProperty's threshold (FO4 +0x2A, 0x14224C69F / 6B7; SSE +0x32, 0x14157CB2F / B47). A NaN value gives 0: `comiss v, 255;
    ''' jbe` takes the unordered branch and `comiss v, 0; jae` does not, so v = 0 (FO4 0x14224C685..6B7, SSE 0x14157CB15..B47;
    ''' resultado5 item 5).</summary>
    Friend Function TestRefAtRest(v As Single) As Single
        If Single.IsNaN(v) Then Return 0.0F
        ' The clamp leaves v in [0, 255], so the truncation's out-of-range guard is unreachable here (gd-12 §9, I).
        Return CSng(EngineX86.Cvttss2si(Math.Min(Math.Max(v, 0.0F), 255.0F)))
    End Function

    ''' <summary>Ola 0c pto 3a, S6 F2.5 (D10): the bool value a NiVisController's interpolator gives for the controller's first update - its
    ''' bool value slot (BoolValueAt) at the controller's time at rest (ControllerTimeAtRest: manager-controlled (bit 5) the stored -FLT_MAX,
    ''' inactive (bit 3 clear) nothing) - in the two games: the law is the same code (SSE NiBoolInterpolator::Update 0x140F75B20 = FO4
    ''' FO4 0x141752F60, the query SSE 0x140F8FE00 = FO4 0x14176C6C0, the step SSE 0x140F920C0 = FO4 0x14176F640; impl\re\out\g1_re_d.txt, 0 differences; the
    ''' tables SSE 0x14331E130 / FO4 0x14344A170, V1 / V2 of the verifier). Census (resultado5 item 6, every installed BA2): FO4 6,117
    ''' NiBoolData, all key type 5; SSE: the 178 NiBoolInterpolator of NiVisController (s6v2_sse_remedicion.txt) of type 5. Nothing = no
    ''' write (or not determinable).</summary>
    Friend Function BoolAtRest(c As NiSingleInterpController, interp As NiInterpolator, nif As NiflySharp.NifFile, isSse As Boolean, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As Byte?
#If DEBUG Then
        ' ParityGate scene-visibility V8 / worn-root-law [raiz-vis] directed mutant (S6 G4): Skyrim SE's NiVisController not applied, as before S6.
        If isSse AndAlso Fo4GBufferConstants.GateMutantOn("sse-vis-nothing") Then Return Nothing
#End If
        Dim t = ControllerTimeAtRest(c)
        If Not t.HasValue Then Return Nothing
        Dim hole As String = Nothing
        Return BoolValueAt(interp, t.Value, nif, isSse, hole, Nothing, lectura)
    End Function

    ''' <summary>S6 F2.4-2.5: THE bool value slot of an interpolator (FO4 vt+0x168, slot 45; SSE vt+0x150) over its closed list (SSE s6_re 2b,
    ''' FO4 g1_re_k: the same three): NiBoolTimelineInterpolator (SSE 0x140F76330, FO4 0x141753750; tested before NiBoolInterpolator, its base
    ''' in NiflySharp, nif.xml:3291), NiBoolInterpolator (SSE 0x140F75B20 / FO4 0x141752F60), NiBlendBoolInterpolator (SSE 0x140F72C00 / FO4 0x141750150);
    ''' any other class the base's `xor al, al` (SSE 0x140F6CC20, FO4 0x14174B2A0). The byte written: 0 / 1. <paramref name="isSse"/>: the
    ''' blend's term (BlendBoolTerm).</summary>
    Friend Function BoolValueAt(interp As NiInterpolator, t As Single, nif As NiflySharp.NifFile, isSse As Boolean, ByRef hole As String, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As Byte?
        Return BoolValueAt(interp, t, nif, isSse, hole, Nothing, lectura)
    End Function

    Private Function BoolValueAt(interp As NiInterpolator, t As Single, nif As NiflySharp.NifFile, isSse As Boolean, ByRef hole As String,
                                 enCurso As HashSet(Of NiInterpolator), lectura As SseOwnGraphLaw.GraphReading) As Byte?
        Select Case True
            Case TypeOf interp Is NiBoolTimelineInterpolator
                Return BoolTimelineAt(DirectCast(interp, NiBoolTimelineInterpolator), t, nif, hole)
            Case TypeOf interp Is NiBoolInterpolator
                Return BoolInterpolatorAt(DirectCast(interp, NiBoolInterpolator), t, nif, hole)
            Case TypeOf interp Is NiBlendBoolInterpolator
                Return BlendBoolAt(DirectCast(interp, NiBlendBoolInterpolator), t, nif, isSse, hole, enCurso, lectura)
        End Select
        Return Nothing
    End Function

    ''' <summary>NiBoolInterpolator::Update (SSE 0x140F75B20, FO4 0x141752F60, the same code): t equal (or unordered) to the lastTime [+0x10]
    ''' (-FLT_MAX from the ctor, SSE 0x140F6CD85 / FO4 0x14174B455) =&gt; the pose [+0x18] (PoseAtRest; SSE 0x140F75B38..B4F, FO4 0x141752F78..F92);
    ''' with data and keys ([+0x20], its count +0x10 &lt;&gt; 0) the query (BoolQuery) from the index [+0x28] = 0 (ctor SSE 0x140F75AB9), its
    ''' byte normalized by `setne` and stored as the new pose (SSE 0x140F75B92..B9C, FO4 0x141752FD2..FDC) - never 2, so it always writes;
    ''' without, the pose. Run on both exes against this transcription: impl\re\scripts\g1_emu_bool_cnw.py.</summary>
    Private Function BoolInterpolatorAt(bi As NiBoolInterpolator, t As Single, nif As NiflySharp.NifFile, ByRef hole As String) As Byte?
        Dim pose = CByte(bi.Value.RawValue And &HFFUI)
        If SameOrUnordered(t, NegMax) Then Return PoseAtRest(pose)
        Dim data = nif.GetBlock(bi.Data)
        If data IsNot Nothing AndAlso data.Data.Keys IsNot Nothing AndAlso data.Data.Keys.Count > 0 Then
            Dim idx = 0
            Dim kv = BoolQuery(data.Data, t, idx, hole)
            If Not kv.HasValue Then Return Nothing
            Return CByte(If(kv.Value <> 0, 1, 0))
        End If
        Return PoseAtRest(pose)
    End Function

    ''' <summary>S6 F2.4 (D11): NiBoolTimelineInterpolator::Update (SSE 0x140F76330, FO4 0x141753750, the same code) - NiBoolInterpolator's, but
    ''' the query's byte stays RAW (no `setne`) and the pulse: the previous index [+0x30] := [+0x28] (SSE 0x140F763C1; both 0 from the ctors, SSE
    ''' 0x140F762C5 and 0x140F75AB9) and, when the new byte equals the previous one [+0x34] (0 from the ctor, 0x140F762D2), a key with the
    ''' OPPOSITE byte (sete: 1 for 0, else 0; compared byte to byte, 0x140F76415) between the previous index + 1 and the new one - wrapping
    ''' through the end when the new one is not past it (0x140F763FD..445) - gives the opposite (0x140F763DE..477); stored as the pose and
    ''' the previous byte (0x140F7647B..47F). A raw 2 then writes nothing (cmp, [0x141A55908], 0x140F7648A), else 0 / 1 (setne 0x140F764B8).
    ''' At rest (the first update): a 0 turns 1 when a key in 1 .. new index - 1 holds 1. Run on both exes against this transcription
    ''' (impl\re\scripts\g1_emu_bool_cnw.py).</summary>
    Private Function BoolTimelineAt(bi As NiBoolTimelineInterpolator, t As Single, nif As NiflySharp.NifFile, ByRef hole As String) As Byte?
        Dim pose = CByte(bi.Value.RawValue And &HFFUI)
        If SameOrUnordered(t, NegMax) Then Return PoseAtRest(pose)      ' SSE 0x140F76346..364
        Dim r10 = pose
        Dim data = nif.GetBlock(bi.Data)
        If data IsNot Nothing AndAlso data.Data.Keys IsNot Nothing AndAlso data.Data.Keys.Count > 0 Then
            Dim k = data.Data.Keys, n = k.Count
            Dim idx = 0, prevIdx = 0, prevVal As Byte = 0
            prevIdx = idx
            Dim kv = BoolQuery(data.Data, t, idx, hole)
            If Not kv.HasValue Then Return Nothing
            Dim al = kv.Value
            r10 = al
            If al = prevVal Then
                Dim opp As Byte = CByte(If(al = 0, 1, 0))
                Dim e = prevIdx + 1, hallada = False
                If prevIdx = idx Then
                    ' 0x140F7644F: e > the new index, nothing to look at
                ElseIf e <= idx Then
                    Do While e < idx AndAlso e < n                          ' 0x140F76452..46B
                        If k(e).Value = opp Then hallada = True : Exit Do
                        e += 1
                    Loop
                Else
                    Do While e < n                                          ' 0x140F763FD..420
                        If k(e).Value = opp Then hallada = True : Exit Do
                        e += 1
                    Loop
                    If Not hallada AndAlso al <> opp Then                   ' 0x140F76422..443
                        For c = 0 To idx - 1
                            If k(c).Value = opp Then hallada = True : Exit For
                        Next
                    End If
                End If
                If hallada Then r10 = opp
            End If
        End If
        If r10 = 2 Then Return Nothing
        Return CByte(If(r10 <> 0, 1, 0))
    End Function

    ''' <summary>The pose of a NiBoolInterpolator as Update returns it: 2 (FO4 [0x14268EAB8], SSE [0x141A55908]; FO4 0x141752FE5, SSE
    ''' 0x140F75B42..B48) = invalid, nothing is written; any other byte normalized to 0 / 1 (setne).</summary>
    Private Function PoseAtRest(pose As Byte) As Byte?
        If pose = 2 Then Return Nothing
        Return CByte(If(pose <> 0, 1, 0))
    End Function

    ''' <summary>The bool key query (SSE 0x140F8FE00 = FO4 0x14176C6C0, the same code), the byte it returns and the index it leaves in
    ''' <paramref name="lastIdx"/>: one key, or t = -FLT_MAX or unordered ([SSE 0x1417F4248]) =&gt; key 0, the index untouched (0x140F8FE0D..E1E
    ''' -&gt; SSE 0x140F8FF8C); else from the stored index when its time &lt;= t (comiss / cmovbe, 0x140F8FE3F..E5B), the search advances while
    ''' t &gt; t(i+1) (SSE 0x140F8FE66..F12), j = min(i + 1, n - 1) (0x140F8FF1C..F26), ratio = (t - t_i) / (t_j - t_i), 1.0 when they are equal or
    ''' unordered (SSE 0x140F8FF31..F45), the index := i (0x140F8FF65), and the function of the key type from the table (SSE 0x14331E130, FO4
    ''' 0x14344A170; movsxd of the type): type 0 (0x140F90070 / 0x14176C930) the .bss byte [0x14331F048] / [0x14344AF78] = 0, its only writer
    ''' without callers (V1) - also past the last key; type 5 (SSE 0x140F920C0 / FO4 0x14176F640) a step: ratio &gt;= 1.0 (comiss / jae) =&gt; key j,
    ''' else key i. Types 1 to 4: null entries, no writer (V2) - not applied, no notice (user decision P-v2-4, 2-dic-2026). Any other type
    ''' reads past the six entries: not determinable.</summary>
    Friend Function BoolQuery(kg As KeyGroup(Of Byte), t As Single, ByRef lastIdx As Integer, ByRef hole As String) As Byte?
        Dim k = kg.Keys, n = k.Count
        If n = 1 OrElse SameOrUnordered(t, NegMax) Then Return k(0).Value
        If lastIdx >= n Then hole = "a bool key query from an index past its keys: not determinable" : Return Nothing
        Dim tl = k(lastIdx).Time
        Dim x1 = If(t >= tl, tl, k(0).Time)
        Dim i = If(tl > t, 0, lastIdx)
        Dim x0 = 0.0F
        Dim c = i + 1
        Do While c < n
            x0 = k(c).Time
            If Not (t > x0) Then Exit Do
            x1 = x0 : i += 1 : c += 1
        Loop
        Dim j = If(c < n, c, n - 1)
        Dim ratio = If(SameOrUnordered(x0, x1), 1.0F, (t - x1) / (x0 - x1))
        Dim tipo = CLng(kg.Interpolation)
        If tipo >= 1 AndAlso tipo <= 4 Then Return Nothing
        If tipo <> 0 AndAlso tipo <> 5 Then hole = $"a bool key of type {tipo}: outside the six entries of the table, not determinable" : Return Nothing
        lastIdx = i
        If tipo = 0 Then Return 0
        Return If(ratio >= 1.0F, k(j).Value, k(i).Value)
    End Function
End Module

''' <summary>The material variables a shader-property controller can move, as the preview names them (the app's material field
''' each one replaces; the engine's destination offset from the update tables FO4 0x14224BB90 / 0x14224A940 / 0x14224B550, SSE
''' 0x14157C030 / 0x14157AD60 / 0x14157B9C0).</summary>
Friend Enum RestVariable
    UOffset
    VOffset
    UScale
    VScale
    ''' <summary>Effect var 0 (material +0x84 FO4 / +0x6C SSE) = the app's BaseColorScale.</summary>
    EffectEmissiveMultiple
    ''' <summary>Effect colour var 0 (material +0x48..0x50) = the app's BaseColor.</summary>
    EffectEmissiveColor
    FalloffStartAngle
    FalloffStopAngle
    FalloffStartOpacity
    FalloffStopOpacity
    ''' <summary>Lighting var 11 (prop+0xC8 FO4 / +0xF8 SSE) = EmittanceMult.</summary>
    LightingEmissiveMultiple
    ''' <summary>Lighting colour var 1 (*(prop+0xB8) FO4 / *(prop+0xF0) SSE) = EmittanceColor.</summary>
    LightingEmissiveColor
    ''' <summary>Lighting colour var 0 (material +0x38) = SpecularColor.</summary>
    SpecularColor
    ''' <summary>Lighting var 0 (+0x84) = RefractionPower.</summary>
    Refraction
    ''' <summary>Lighting var 8 (+0xD0 FO4, feature 1 only; +0xB0 SSE) = EnvironmentMappingMaskScale. Fallout 4: also lighting var 2 on an
    ''' effect, its +0xB0 env mask scale (load 0x1421770F6; read by the effect's EnvmapScale).</summary>
    EnvMapScale
    ''' <summary>Lighting var 9 (+0x88) = Smoothness / glossiness.</summary>
    Glossiness
    ''' <summary>Lighting var 10 (+0x8C) = SpecularMult.</summary>
    SpecularStrength
    ''' <summary>Ola 0c pto 19: lighting var 12 (material +0x80, FO4 0x14224A9FD / SSE 0x14157AE1D) and effect var 5 (tables FO4
    ''' 0x14224BB90 / SSE 0x14157C030) = the material Alpha.</summary>
    Alpha
    ''' <summary>Ola 0c pto 13: the NiAlphaProperty's threshold a BSNiAlphaPropertyTestRefController writes (FO4 +0x2A, SSE +0x32),
    ''' held as the byte's value (ControllerRestLaw.TestRefAtRest).</summary>
    AlphaTestRef
    ' ---- S6 F3.2: the fields of Skyrim SE's matrix (ShaderControllerMatrix, generated from the exe; s6d_matrix.out lists each one's
    ' ctor / load evidence). Members after AlphaTestRef so the ones before keep their values.
    ''' <summary>Lighting var 1, Skyrim SE +0x90 Lighting Effect 1 (the subsurface rolloff; load 0x1415242E5, LightingEffectParams
    ''' 0x141549115..205); Fallout 4 +0xAC the rolloff (load 0x1421CE948; the G-buffer reads it, Fo4EngineLightingMaterial.Rolloff; S6 F3-FO4.2).</summary>
    LightingEffect1
    ''' <summary>Lighting var 2, Skyrim SE +0x94 Lighting Effect 2 (the rim power; load 0x141524317); Fallout 4 +0xB0 rim power (load
    ''' 0x1421CE976; no reader: FO4UnifiedMaterial_Class.vb:1917).</summary>
    LightingEffect2
    ''' <summary>Lighting var 4 on MultiLayerParallax, +0xB8 (load 0x141528A21; MultiLayerParallaxData .x). Fallout 4: vars 4..7 on its
    ''' MultiLayerParallax (class 0xB only, 0x14224A8F6), +0xD8 / +0xDC / +0xE0 / +0xE4 in the file's order (load 0x1421D31F1..324D); no reader
    ''' in the G-buffer (the forward's MultiLayerParallaxData is postponed, E2).</summary>
    InnerLayerThickness
    ''' <summary>Lighting var 5 on MultiLayerParallax, +0xBC (load 0x141528A49; .y).</summary>
    RefractionScale
    ''' <summary>Lighting var 6 on MultiLayerParallax, +0xC0 (load 0x141528A7B; .z).</summary>
    InnerTextureScaleU
    ''' <summary>Lighting var 7 on MultiLayerParallax, +0xC4 (load 0x141528AAD; .w).</summary>
    InnerTextureScaleV
    ''' <summary>Lighting var 4 on Eye, +0xB8: the left eye centre's y (load 0x14152583C, NiPoint3 at +0xB4; LeftEyeCenter .y).</summary>
    LeftEyeCentreY
    ''' <summary>Lighting var 5 on Eye, +0xBC: the left eye centre's z.</summary>
    LeftEyeCentreZ
    ''' <summary>Lighting var 6 on Eye, +0xC0: the right eye centre's x (load 0x14152584B, NiPoint3 at +0xC0; RightEyeCenter .x).</summary>
    RightEyeCentreX
    ''' <summary>Lighting var 7 on Eye, +0xC4: the right eye centre's y.</summary>
    RightEyeCentreY
    ''' <summary>Lighting vars 16 / 17 / 18 on FacegenTint (Shader Type 5) and HairTint (6): +0xA0 / +0xA4 / +0xA8, the tint's R / G / B (load
    ''' 0x141527025 / 0x141527245, NiColor; TintColor) - a colour, written by component.</summary>
    TintColor
    ''' <summary>Lighting var 16 on Snow (Shader Type 10 / 14), +0xA0: the sparkle parameters' x (load 0x141528175, NiColorA; SparkleParams).</summary>
    SparkleX
    ''' <summary>Lighting var 17 on Snow, +0xA4.</summary>
    SparkleY
    ''' <summary>Lighting var 18 on Snow, +0xA8.</summary>
    SparkleZ
    ''' <summary>Lighting vars 3 / 19 on Snow, +0xAC.</summary>
    SparkleW
    ''' <summary>Lighting var 18 on ParallaxOcc (Shader Type 7), +0xA8: Max Passes (load 0x1415266E1); no reader (the technique 7 becomes 0,
    ''' 0x141547D68).</summary>
    ParallaxMaxPasses
    ''' <summary>Lighting vars 3 / 19 on ParallaxOcc, +0xAC: Scale (load 0x141526709); no reader. Fallout 4 (user decision P-v2-7, F3-FO4.6
    ''' with addendum V6): lighting var 3 with the class 7 (0x14224A8E8), +0xCC = Scale (load 0x1421D0D0B..D28). The G-buffer does not read it
    ''' (no G-buffer technique has bit 20; DisplacementData 0xFF in every VS / HS / DS of its group); the forward does
    ''' (BSLightingShader::SetupMaterial 0x14223A8D0, +0xC8 / +0xCC at 0x14223AB60 / 0x14223AB68 into PS constant 20), and the forward's draw is
    ''' postponed (E2): written at rest with no reader in the app.</summary>
    ParallaxScale
    ''' <summary>Lighting var 4 on LODLandscape (Shader Type 9 / 18), +0xB8 (ctor 0x141527ABF: 0; LODTexParams .x).</summary>
    LodTexParamX
    ''' <summary>Lighting var 5 on LODLandscape, +0xBC (LODTexParams .y).</summary>
    LodTexParamY
    ''' <summary>Lighting var 6 on LODLandscape, +0xC0 (ctor 0x141527AC6: 0; LODTexParams .w).</summary>
    LodTexParamW
    ''' <summary>Lighting var 16 on Landscape (Shader Type 8 / 19), +0xA0: the dword the ctor writes 0 (0x1415272A6) and SetupMaterial
    ''' compares as the landscape's texture count (0x141548B61, 0x141548C63) - held as the float bits the controller writes.</summary>
    LandscapeTextureCount
    ''' <summary>Lighting var 12 on an effect writes the dword +0x80 of the effect material: its byte 0 is the byte +0x80, the texture clamp
    ''' mode (load 0x141529520; ctor 3, word 0xFF03 at 0x14155610E) - held as the byte's value. Its bytes +0x82..+0x83 have no writer: padding,
    ''' not written and told (P-S6-1, coordinator 5-dec).</summary>
    EffectTextureClampByte
    ''' <summary>Byte 1 of the same dword, the byte +0x81: the lighting influence (load 0x141529531, only when the file's is not 0; ctor 0xFF)
    ''' - held as the byte's value.</summary>
    EffectLightingInfluenceByte
    ''' <summary>S6 F3-FO4.2: lighting var 12 on a Fallout 4 effect writes the effect material's +0x80, the soft depth (ctor 100.0
    ''' 0x1422243BF, load 0x14217705C; read by the effect's SoftMaterialVSParams and LightingInfluence).</summary>
    EffectSoftDepth
End Enum

''' <summary>S6 F3.2: the class of a controller's Target property as the matrix reads it.</summary>
Friend Enum RestTargetKind
    EffectProperty
    LightingProperty
    AlphaProperty
    ''' <summary>Any other class - another property (a sky or water shader property...: user decision P-I2-2 of 5-dec-2026) or no property at
    ''' all (a node, a NiExtraData, a BSShaderTextureSet: P-I2-1): no row; a controller that writes at rest is not applied and is told with the
    ''' class (MaterialRest.NoteOutside; Nifcontent_Class_Manolo.ControladoresFueraDeSusProperties for the frame).</summary>
    Other
End Enum

''' <summary>S6 F3.2 (the one contract of the two games): THE Target of a shape's shader controllers - the class of its shader property and the
''' class of its material: Skyrim SE the factory's (SseLightingConstants.FactoryClass by the file's Shader Type), Fallout 4 the one vfunc +0x28
''' of the game's material gives (Fo4EngineState().Material.Feature; Fo4EngineMaterial.InlineFeature without a frame). MaterialClass -1: no
''' material (a Shader Type the factory does not build).</summary>
Friend Structure RestTarget
    Friend ReadOnly Kind As RestTargetKind
    Friend ReadOnly ClassName As String
    Friend ReadOnly MaterialClass As Integer
    Friend Sub New(kind As RestTargetKind, className As String, materialClass As Integer)
        Me.Kind = kind : Me.ClassName = className : Me.MaterialClass = materialClass
    End Sub

    ''' <summary>The Target of <paramref name="shader"/>'s controllers: <paramref name="fo4Feature"/> is Fallout 4's material class (the caller's:
    ''' the drawn material's, or InlineFeature).</summary>
    Friend Shared Function ForShader(shader As NiflySharp.Blocks.BSShaderProperty, isSse As Boolean, fo4Feature As Integer) As RestTarget
        If TypeOf shader Is BSEffectShaderProperty Then Return New RestTarget(RestTargetKind.EffectProperty, NameOf(BSEffectShaderProperty), 0)
        Dim lsp = TryCast(shader, BSLightingShaderProperty)
        If lsp Is Nothing Then Return New RestTarget(RestTargetKind.Other, If(shader?.GetType().Name, ""), -1)
        If Not isSse Then Return New RestTarget(RestTargetKind.LightingProperty, NameOf(BSLightingShaderProperty), fo4Feature)
        Dim c = SseLightingConstants.FactoryClass(CUInt(lsp.ShaderType_SK_FO4))
        Return New RestTarget(RestTargetKind.LightingProperty, NameOf(BSLightingShaderProperty), If(c.HasValue, CInt(c.Value), -1))
    End Function
End Structure

''' <summary>S6 F3.2 (user decisions P-S6-1, 14-nov-2026, and P-r2-1, 4-dec-2026): a controller whose write at rest the app does not apply -
''' the engine writes outside the material's fields, or a BSNiAlphaPropertyTestRefController whose Target is not a NiAlphaProperty. Kept by
''' MaterialRest for the frame's notice (MaterialData.RestOutsideNotices, FrameNoticeId.ControllerWritesOutsideMaterial).</summary>
Friend Structure RestOutsideWrite
    Friend ReadOnly Controller As String
    ''' <summary>The variable; Nothing for a TestRef (no variable).</summary>
    Friend ReadOnly Variable As UInteger?
    Friend ReadOnly Target As String
    ''' <summary>half of a pointer | padding | past the object | outside the table; Nothing for a TestRef on another class (P-r2-1) and for a
    ''' float / colour controller whose Target is not a lighting or effect shader property (RestTargetKind.Other: P-I2-1 / P-I2-2).</summary>
    Friend ReadOnly Reason As String
    Friend Sub New(controller As String, variable As UInteger?, target As String, reason As String)
        Me.Controller = controller : Me.Variable = variable : Me.Target = target : Me.Reason = reason
    End Sub

    ''' <summary>The notice's text (UI in English): which controller, and what it is on. What the engine does there is its detail.</summary>
    Friend Function Text() As String
        Return $"{Controller}{If(Variable.HasValue, $" var {Variable}", "")} does not belong on {Target} - not applied"
    End Function

    ''' <summary>The notice's detail: what the engine writes there, the game named.</summary>
    Friend Function Detail(isSse As Boolean) As String
        Dim game = If(isSse, "Skyrim SE", "Fallout 4")
        If Reason Is Nothing AndAlso Not Variable.HasValue Then Return $"{Controller} on {Target}: {game} writes the alpha test threshold into a {Target}, not a NiAlphaProperty - not applied"
        ' S6 (user decisions P-I2-1 / P-I2-2 of 5-dec-2026): the Update writes [Target + the material's offset] with no type test (LinkObject SSE
        ' 0x140EF7FC8..FD0, FO4 0x1416CAB60): what that is in a class that is not a lighting or effect shader property is not traced - the class named
        If Reason Is Nothing Then Return $"{Controller} var {Variable} on {Target}: {game} writes into a {Target}, not a lighting or effect shader property - not applied"
        Return $"{Controller} var {Variable} on {Target}: {game} writes outside the material's fields here ({Reason}) - not applied"
    End Function
End Structure

''' <summary>A shape's material at rest: the variables its active shader controllers and its NiAlphaProperty's controllers write at
''' clock 0, nothing for the rest. The alpha (lighting var 12, effect var 5) is here (ola 0c pto 19, user decision 12-oct-2026: the
''' same rest rule as every other controller), and the alpha-test threshold (ola 0c pto 13).</summary>
Friend NotInheritable Class MaterialRest
    Public Shared ReadOnly None As New MaterialRest()
    ''' <summary>S6 F3.2: the floats written, by (variable, component) - a colour's R / G / B are components 0 / 1 / 2, any other variable
    ''' component 0; the last write of a component wins (the chain order of the frame, ControladoresPorTarget).
    ''' <para>By component, then by variable (RestVariable numbers its members from 0): a draw and the frame's notice ask every variable of every shape at every frame,
    ''' and a component nothing writes has no array.</para></summary>
    Private ReadOnly _f(2)() As Single?
    Private Shared ReadOnly VariableCount As Integer = [Enum].GetValues(Of RestVariable)().Length
    Private ReadOnly _outside As New List(Of RestOutsideWrite)

    Friend Sub SetValue(v As RestVariable, x As Single)
        SetComponent(v, 0, x)
    End Sub
    Friend Sub SetComponent(v As RestVariable, component As Integer, x As Single)
        If _f(component) Is Nothing Then _f(component) = New Single?(VariableCount - 1) {}
        _f(component)(v) = x
    End Sub
    Friend Sub SetColour(v As RestVariable, x As OpenTK.Mathematics.Vector3)
        SetComponent(v, 0, x.X) : SetComponent(v, 1, x.Y) : SetComponent(v, 2, x.Z)
    End Sub
    ''' <summary>What is written on a component of a variable; Nothing: nothing.</summary>
    Private Function Written(v As RestVariable, component As Integer) As Single?
        Dim c = _f(component)
        Return If(c Is Nothing, CType(Nothing, Single?), c(v))
    End Function
    ''' <summary>S6 F3.2 (P-S6-1 / P-r2-1): a controller whose write is not applied, kept for the frame's notice.</summary>
    Friend Sub NoteOutside(w As RestOutsideWrite)
        _outside.Add(w)
    End Sub

    ''' <summary>The value at rest (component 0), or <paramref name="material"/> when no controller writes it.</summary>
    Public Function Value(v As RestVariable, material As Single) As Single
        Return Written(v, 0).GetValueOrDefault(material)
    End Function

    ''' <summary>The colour at rest when a controller wrote its three components (0..1 floats, as the controller writes them), else Nothing -
    ''' a colour written by component composes over the material's through ColourAt.</summary>
    Public Function Colour(v As RestVariable) As OpenTK.Mathematics.Vector3?
        Dim r = Written(v, 0), g = Written(v, 1), b = Written(v, 2)
        If Not (r.HasValue AndAlso g.HasValue AndAlso b.HasValue) Then Return Nothing
        Return New OpenTK.Mathematics.Vector3(r.Value, g.Value, b.Value)
    End Function

    ''' <summary>S6 F3.2: THE colour at rest composed by component - each component a controller wrote over <paramref name="material"/>'s
    ''' (effect float 1 / 2 / 3 on a lighting material write the specular's R / G / B alone, 0x14157BFCD..C01B).</summary>
    Public Function ColourAt(v As RestVariable, material As OpenTK.Mathematics.Vector3) As OpenTK.Mathematics.Vector3
        Return New OpenTK.Mathematics.Vector3(Written(v, 0).GetValueOrDefault(material.X), Written(v, 1).GetValueOrDefault(material.Y),
                                              Written(v, 2).GetValueOrDefault(material.Z))
    End Function

    ''' <summary>Is component <paramref name="component"/> of <paramref name="v"/> written?</summary>
    Public Function HasComponent(v As RestVariable, component As Integer) As Boolean
        Return Written(v, component).HasValue
    End Function

    ''' <summary>No variable written (the controllers not applied are not writes).</summary>
    Public ReadOnly Property IsEmpty As Boolean
        Get
            Return _f(0) Is Nothing AndAlso _f(1) Is Nothing AndAlso _f(2) Is Nothing
        End Get
    End Property

    ''' <summary>Does a controller write <paramref name="v"/> (any component)?</summary>
    Public Function Has(v As RestVariable) As Boolean
        Return Written(v, 0).HasValue OrElse Written(v, 1).HasValue OrElse Written(v, 2).HasValue
    End Function

    ''' <summary>S6 F3.2: the controllers not applied (P-S6-1 / P-r2-1), in the frame's order.</summary>
    Friend ReadOnly Property OutsideWrites As IReadOnlyList(Of RestOutsideWrite)
        Get
            Return _outside
        End Get
    End Property

    ''' <summary>The variables that are colours (three components, read through ColourAt).</summary>
    Friend Shared Function IsColour(v As RestVariable) As Boolean
        Return v = RestVariable.SpecularColor OrElse v = RestVariable.LightingEmissiveColor OrElse v = RestVariable.EffectEmissiveColor OrElse
               v = RestVariable.TintColor
    End Function

    ''' <summary>THE material field each float variable replaces (the one map; the destinations in RestVariable's summaries). Glossiness
    ''' is Skyrim SE's raw glossiness (NifGlossiness, +0x88) and Fallout 4's smoothness (+0x88). Colours have no Single field: they go
    ''' through Colour.</summary>
    Friend Shared Function MaterialValue(mb As FO4UnifiedMaterial_Class, v As RestVariable, isSse As Boolean,
                                         shader As NiflySharp.Blocks.BSShaderProperty) As Single
        Dim lsp = TryCast(shader, BSLightingShaderProperty)
        Select Case v
            ' S6 F3.2: the fields of the matrix - the block's (F3.2: the NiflySharp blocks are read through the MaterialData's shape) or the
            ' ctor's where no load writes them.
            Case RestVariable.LightingEffect1 : Return mb.SubsurfaceLightingRolloff
            Case RestVariable.LightingEffect2 : Return mb.RimPower
            Case RestVariable.InnerLayerThickness : Return If(lsp Is Nothing, 0.0F, lsp.ParallaxInnerLayerThickness)
            Case RestVariable.RefractionScale : Return If(lsp Is Nothing, 0.0F, lsp.ParallaxRefractionScale)
            Case RestVariable.InnerTextureScaleU : Return If(lsp Is Nothing, 0.0F, lsp.ParallaxInnerLayerTextureScale.U)
            Case RestVariable.InnerTextureScaleV : Return If(lsp Is Nothing, 0.0F, lsp.ParallaxInnerLayerTextureScale.V)
            Case RestVariable.LeftEyeCentreY : Return If(lsp Is Nothing, 0.0F, lsp.LeftEyeReflectionCenter.Y)
            Case RestVariable.LeftEyeCentreZ : Return If(lsp Is Nothing, 0.0F, lsp.LeftEyeReflectionCenter.Z)
            Case RestVariable.RightEyeCentreX : Return If(lsp Is Nothing, 0.0F, lsp.RightEyeReflectionCenter.X)
            Case RestVariable.RightEyeCentreY : Return If(lsp Is Nothing, 0.0F, lsp.RightEyeReflectionCenter.Y)
            Case RestVariable.SparkleX, RestVariable.SparkleY, RestVariable.SparkleZ, RestVariable.SparkleW
                ' Shader Type 14: the block's Sparkle Parameters (nif.xml:6645); type 10 (user decision P-v2-8, NiflySharp does not declare its
                ' 16 bytes): the Snow ctor's 1, 1, 1, 1 ([0x1420CEED0], 0x141524823..82A).
                If lsp Is Nothing OrElse CUInt(lsp.ShaderType_SK_FO4) <> 14UI Then Return 1.0F
                Dim sp = lsp.SparkleParameters
                Return If(v = RestVariable.SparkleX, sp.X, If(v = RestVariable.SparkleY, sp.Y, If(v = RestVariable.SparkleZ, sp.Z, sp.W)))
            Case RestVariable.ParallaxMaxPasses : Return If(lsp Is Nothing, 0.0F, lsp.MaxPasses)
            Case RestVariable.ParallaxScale : Return If(lsp Is Nothing, 0.0F, lsp.Scale)
            Case RestVariable.LodTexParamX, RestVariable.LodTexParamY, RestVariable.LodTexParamW
                Return 0.0F                                         ' the LODLandscape ctor's 0 (0x141527ABF..AC6); no load writes them
            Case RestVariable.LandscapeTextureCount : Return 0.0F    ' the Landscape ctor's dword 0 (0x1415272A6)
            Case RestVariable.EffectTextureClampByte
                ' the load's byte (0x141529520); without the block the ctor's 3 (0x14155610E)
                Dim esp = TryCast(shader, BSEffectShaderProperty)
                Return If(esp Is Nothing, 3.0F, CSng(esp.TextureClampMode))
            Case RestVariable.EffectLightingInfluenceByte
                ' the load writes the file's byte only when it is not 0 (0x14152952D..531); else (and without the block) the ctor's 0xFF
                Dim esp = TryCast(shader, BSEffectShaderProperty)
                Return If(esp Is Nothing OrElse esp.LightingInfluence = 0, 255.0F, CSng(esp.LightingInfluence))
            Case RestVariable.EffectSoftDepth : Return mb.SoftDepth
            Case RestVariable.UOffset : Return mb.UOffset
            Case RestVariable.VOffset : Return mb.VOffset
            Case RestVariable.UScale : Return mb.UScale
            Case RestVariable.VScale : Return mb.VScale
            Case RestVariable.EffectEmissiveMultiple : Return mb.BaseColorScale
            Case RestVariable.FalloffStartAngle : Return mb.FalloffStartAngle
            Case RestVariable.FalloffStopAngle : Return mb.FalloffStopAngle
            Case RestVariable.FalloffStartOpacity : Return mb.FalloffStartOpacity
            Case RestVariable.FalloffStopOpacity : Return mb.FalloffStopOpacity
            Case RestVariable.LightingEmissiveMultiple : Return mb.EmittanceMult
            Case RestVariable.Refraction : Return mb.RefractionPower
            Case RestVariable.EnvMapScale : Return mb.EnvironmentMappingMaskScale
            Case RestVariable.Glossiness : Return If(isSse, mb.NifGlossiness, mb.Smoothness)
            Case RestVariable.SpecularStrength : Return mb.SpecularMult
            Case RestVariable.Alpha : Return mb.Alpha
            Case RestVariable.AlphaTestRef : Return CSng(mb.ResolveEngineAlpha().Threshold)
        End Select
        Throw New ArgumentOutOfRangeException(NameOf(v), v, "a colour variable has no Single field (ColourAt)")
    End Function

    ''' <summary>Fallout 4's BONE_TINTING clock in the frame's notice (user decision 10-nov-2026: listed with the values driven at rest,
    ''' MaterialData.RestDrivenNotice; UI in English).</summary>
    Friend Const BoneTintingTimingName As String = "bone tinting timing"

    ''' <summary>The variable's name in the frame's notice (rev-04; UI in English).</summary>
    Friend Shared Function DisplayName(v As RestVariable, isSse As Boolean) As String
        Select Case v
            Case RestVariable.UOffset : Return "U offset"
            Case RestVariable.VOffset : Return "V offset"
            Case RestVariable.UScale : Return "U scale"
            Case RestVariable.VScale : Return "V scale"
            Case RestVariable.EffectEmissiveMultiple : Return "base color scale"
            Case RestVariable.EffectEmissiveColor : Return "base color"
            Case RestVariable.FalloffStartAngle : Return "falloff start angle"
            Case RestVariable.FalloffStopAngle : Return "falloff stop angle"
            Case RestVariable.FalloffStartOpacity : Return "falloff start opacity"
            Case RestVariable.FalloffStopOpacity : Return "falloff stop opacity"
            Case RestVariable.LightingEmissiveMultiple : Return "emittance multiple"
            Case RestVariable.LightingEmissiveColor : Return "emittance color"
            Case RestVariable.SpecularColor : Return "specular color"
            Case RestVariable.Refraction : Return "refraction power"
            Case RestVariable.EnvMapScale : Return "environment map scale"
            Case RestVariable.Glossiness : Return If(isSse, "glossiness", "smoothness")
            Case RestVariable.SpecularStrength : Return "specular strength"
            Case RestVariable.Alpha : Return "alpha"
            Case RestVariable.AlphaTestRef : Return "alpha test threshold"
            Case RestVariable.LightingEffect1 : Return If(isSse, "lighting effect 1", "subsurface rolloff")
            Case RestVariable.LightingEffect2 : Return If(isSse, "lighting effect 2", "rim power")
            Case RestVariable.InnerLayerThickness : Return "inner layer thickness"
            Case RestVariable.RefractionScale : Return "refraction scale"
            Case RestVariable.InnerTextureScaleU : Return "inner texture scale U"
            Case RestVariable.InnerTextureScaleV : Return "inner texture scale V"
            Case RestVariable.LeftEyeCentreY : Return "left eye center Y"
            Case RestVariable.LeftEyeCentreZ : Return "left eye center Z"
            Case RestVariable.RightEyeCentreX : Return "right eye center X"
            Case RestVariable.RightEyeCentreY : Return "right eye center Y"
            Case RestVariable.TintColor : Return "tint color"
            Case RestVariable.SparkleX : Return "sparkle X"
            Case RestVariable.SparkleY : Return "sparkle Y"
            Case RestVariable.SparkleZ : Return "sparkle Z"
            Case RestVariable.SparkleW : Return "sparkle W"
            Case RestVariable.ParallaxMaxPasses : Return "parallax max passes"
            Case RestVariable.ParallaxScale : Return "parallax scale"
            Case RestVariable.LodTexParamX : Return "LOD texture parameter X"
            Case RestVariable.LodTexParamY : Return "LOD texture parameter Y"
            Case RestVariable.LodTexParamW : Return "LOD texture parameter W"
            Case RestVariable.LandscapeTextureCount : Return "landscape texture count"
            Case RestVariable.EffectTextureClampByte : Return "texture clamp mode"
            Case RestVariable.EffectLightingInfluenceByte : Return "lighting influence"
            Case RestVariable.EffectSoftDepth : Return "soft depth"
        End Select
        Throw New ArgumentOutOfRangeException(NameOf(v))
    End Function
End Class

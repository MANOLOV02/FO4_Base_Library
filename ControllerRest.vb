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
''' inactive controller writes nothing here (its Update returns at bit 3). Whether the engine starts a NiControllerSequence by
''' itself is NOT TRACED: a manager-controlled controller whose interpolator is a NiBlend* with no sequence (count 0,
''' 0x1417442D7) writes nothing. TBC keys: the tangents the load fills (FloatTbcTangents, Point3Coefficients; ola 0c parte 2,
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
        Dim lo = c.StartTime, hi = c.StopTime
        Dim st = (0.0F * c.Frequency + 0.0F) + c.Phase
        If hi <> NegMax AndAlso lo <> PosMax Then
            Select Case (fl >> 1) And 3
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
                    If c.Frequency > 0.0F Then
                        st = PosMax
                    ElseIf c.Frequency < 0.0F Then
                        st = NegMax
                    End If
            End Select
        End If
        Dim r = If(st > hi, hi, Math.Max(lo, st))
        If (fl And &H10) <> 0 Then r = hi - (r - lo)
        Return r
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

    ''' <summary>The interpolator's output for the controller's first update (NiFloatInterpolator::Update 0x14173D540 = SSE
    ''' 0x140F616A0; NiPoint3Interpolator 0x141762270): with keys, GenInterp(t); without, the pose; an INVALID result (-FLT_MAX)
    ''' writes nothing. A NiBlend* interpolator with no sequence writes nothing (count 0, 0x1417442D7). Manager-controlled (bit 5):
    ''' Update evaluates at the interpolator's initial lastTime (-FLT_MAX) =&gt; the pose. Inactive (bit 3 clear): nothing. A scaled
    ''' time equal to the stored -FLT_MAX: nothing (0x14224BA30 / 0x14157BED0 and the other three Updates).
    ''' <para>Why the manager-controlled path gives the pose (rev-06, scratchpad grupo-e/re_e3v2/ctor_lastTime.py): Update returns the
    ''' stored value +0x18 when t equals lastTime +0x10 (FO4 0x14173D558 / 0x141762288, SSE 0x140F616B8). +0x10 = -FLT_MAX from the
    ''' NiInterpolator constructor (FO4 0x14174B455, SSE 0x140F6CD85), which every NiFloatInterpolator / NiPoint3Interpolator
    ''' constructor reaches through NiKeyBasedInterpolator's (FO4 0x14174BEC0, SSE 0x140F6E9C0; float FO4 0x14173D3D0 / 0x14173D490 /
    ''' 0x14173D4F0 / 0x14173D910, SSE 0x140F61520 / 0x140F615F0 / 0x140F61650 / 0x140F61A70; point3 FO4 0x1417620D0 / 0x1417621B0 /
    ''' 0x141762220 / 0x141762740, SSE 0x140F84B50 / 0x140F84C30 / 0x140F84CA0 / 0x140F851C0). LoadBinary does not write it: float FO4
    ''' 0x14173D210 / SSE 0x140F61340 write +0x18 (the pose) and +0x20 (data), point3 FO4 0x141761F40 / SSE 0x140F849C0 write
    ''' +0x18..0x20 and +0x28; their base LoadBinary (FO4 0x14174BC00 -&gt; 0x14174B230 -&gt; 0x1416BAC60, SSE 0x140F6E5B0 -&gt; 0x140F6CBB0
    ''' -&gt; 0x140EDC790) is a bare ret, and LinkObject (FO4 0x14174BC10 -&gt; 0x1416BAC70) as well.</para></summary>
    Friend Function FloatAtRest(c As NiSingleInterpController, interp As NiInterpolator, data As NiFloatData) As Single?
        Dim fi = TryCast(interp, NiFloatInterpolator)
        If fi Is Nothing Then Return Nothing
        Dim t = ControllerTimeAtRest(c)
        If Not t.HasValue Then Return Nothing
        Dim v = FloatInterpolatorAt(fi, data, t.Value)
        If v.HasValue AndAlso v.Value = NegMax Then Return Nothing
        Return v
    End Function

    Friend Function Point3AtRest(c As NiSingleInterpController, interp As NiInterpolator, data As NiPosData) As System.Numerics.Vector3?
        Dim pi = TryCast(interp, NiPoint3Interpolator)
        If pi Is Nothing Then Return Nothing
        Dim invalid = Function(p As System.Numerics.Vector3) p.X = NegMax AndAlso p.Y = NegMax AndAlso p.Z = NegMax
        Dim t = ControllerTimeAtRest(c)
        If Not t.HasValue Then Return Nothing
        Dim v = Point3InterpolatorAt(pi, data, t.Value)
        If v.HasValue AndAlso invalid(v.Value) Then Return Nothing
        Return v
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
        Return MathF.Truncate(Math.Min(Math.Max(v, 0.0F), 255.0F))
    End Function

    ''' <summary>Ola 0c pto 3a: a NiBoolInterpolator's output for the controller's first update (FO4 NiBoolInterpolator::Update
    ''' 0x141752F60): without keys the pose [+0x18]; with keys the query 0x14176C870 (t before key 0 -&gt; key 0, t after the last -&gt; the
    ''' last, else the search 0x14176C6C0: one key -&gt; key 0, else the segment [k_i, k_i+1] with ratio = (t - t_i) / (t_i+1 - t_i)) and
    ''' the function of the key type from the table 0x14344A170 (measured live): type 5 = 0x14176F640, a step - ratio &lt; 1.0
    ''' ([0x142929458]) -&gt; key i, else key i+1 (BoolAt); the keyed value normalized to 0 / 1 (setne 0x141752FD9). The pose: raw 2
    ''' ([0x14268EAB8]) = invalid, nothing is written, else 0 / 1 (PoseAtRest); manager-controlled (bit 5) or t = -FLT_MAX: the pose;
    ''' inactive (bit 3 clear): nothing -
    ''' FloatAtRest's rule. Census (resultado5 item 6, boolkeys.py, every installed BA2): 6,117 NiBoolData, all key type 5; type 0
    ''' (0x14176C930: the .bss byte [0x14344AF78] = 0, no writer) and the null entries are used by no FO4 NIF: Nothing (no write).
    ''' Skyrim SE's NiBoolInterpolator: PENDIENTE DE CITA.</summary>
    Friend Function BoolAtRest(c As NiSingleInterpController, interp As NiInterpolator, data As NiBoolData, isSse As Boolean) As Byte?
        If isSse Then Return Nothing                                           ' PENDIENTE DE CITA: SSE NiBoolInterpolator::Update
        Dim bi = TryCast(interp, NiBoolInterpolator)
        If bi Is Nothing Then Return Nothing
        Dim pose = CByte(bi.Value.RawValue And &HFFUI)
        Dim t = ControllerTimeAtRest(c)
        If Not t.HasValue Then Return Nothing
        If SameOrUnordered(t.Value, NegMax) Then Return PoseAtRest(pose)   ' t = [+0x10] (ctor 0x14174B455): cached pose, 0x141752F78..F92
        If data IsNot Nothing AndAlso data.Data.Keys IsNot Nothing AndAlso data.Data.Keys.Count > 0 Then
            Dim kv = BoolAt(data.Data, t.Value)
            Return If(kv.HasValue, CByte(If(kv.Value <> 0, 1, 0)), CType(Nothing, Byte?))   ' setne 0x141752FD9: never 2
        End If
        Return PoseAtRest(pose)
    End Function

    ''' <summary>The pose of a NiBoolInterpolator as Update returns it: 2 ([0x14268EAB8], 0x141752FE5) = invalid, nothing is written;
    ''' any other byte normalized to 0 / 1.</summary>
    Private Function PoseAtRest(pose As Byte) As Byte?
        If pose = 2 Then Return Nothing                           ' [0x14268EAB8] = 2, 0x141752FE5
        Return CByte(If(pose <> 0, 1, 0))
    End Function

    ''' <summary>The keyed value of BoolAtRest (FO4 Update 0x141752F60 -&gt; 0x14176C6C0 (0x141752FD2) -&gt; table 0x14344A170): one key -&gt; key 0; the
    ''' segment search advances while t &gt; t(i+1); past the last key -&gt; the last; ratio = (t - t_i) / (t_i+1 - t_i), 1.0 for equal
    ''' times; key type 5 (0x14176F640): ratio &gt;= 1.0 -&gt; key i+1, else key i. Any other key type: Nothing (no FO4 NIF uses one,
    ''' resultado5 item 6).</summary>
    Private Function BoolAt(kg As KeyGroup(Of Byte), t As Single) As Byte?
        Dim k = kg.Keys
        Dim n = k.Count
        If n = 1 Then Return k(0).Value                            ' 0x14176C6CD -> 0x14176C84C
        If CInt(kg.Interpolation) <> 5 Then Return Nothing
        Dim i = 0
        While i + 1 < n AndAlso t > k(i + 1).Time                  ' 0x14176C740..7D2
            i += 1
        End While
        If i + 1 >= n Then Return k(n - 1).Value
        Dim t0 = k(i).Time, t1 = k(i + 1).Time
        Dim ratio As Single = If(t1 = t0, 1.0F, (t - t0) / (t1 - t0))   ' 0x14176C7D4..805
        Return If(ratio >= 1.0F, k(i + 1).Value, k(i).Value)       ' 0x14176F640: comiss ratio, 1.0; jae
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
    ''' <summary>Lighting var 8 (+0xD0 FO4, feature 1 only; +0xB0 SSE) = EnvironmentMappingMaskScale.</summary>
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
End Enum

''' <summary>A shape's material at rest: the variables its active shader controllers and its NiAlphaProperty's controllers write at
''' clock 0, nothing for the rest. The alpha (lighting var 12, effect var 5) is here (ola 0c pto 19, user decision 12-oct-2026: the
''' same rest rule as every other controller), and the alpha-test threshold (ola 0c pto 13).</summary>
Friend NotInheritable Class MaterialRest
    Public Shared ReadOnly None As New MaterialRest()
    Private ReadOnly _f As New Dictionary(Of RestVariable, Single)
    Private ReadOnly _c As New Dictionary(Of RestVariable, OpenTK.Mathematics.Vector3)

    Friend Sub SetValue(v As RestVariable, x As Single)
        _f(v) = x
    End Sub
    Friend Sub SetColour(v As RestVariable, x As OpenTK.Mathematics.Vector3)
        _c(v) = x
    End Sub

    ''' <summary>The value at rest, or <paramref name="material"/> when no controller writes it.</summary>
    Public Function Value(v As RestVariable, material As Single) As Single
        Dim x As Single
        Return If(_f.TryGetValue(v, x), x, material)
    End Function

    ''' <summary>The colour at rest (0..1 floats, as the controller writes them), or Nothing when no controller writes it.</summary>
    Public Function Colour(v As RestVariable) As OpenTK.Mathematics.Vector3?
        Dim x As OpenTK.Mathematics.Vector3
        Return If(_c.TryGetValue(v, x), x, CType(Nothing, OpenTK.Mathematics.Vector3?))
    End Function

    Public ReadOnly Property IsEmpty As Boolean
        Get
            Return _f.Count = 0 AndAlso _c.Count = 0
        End Get
    End Property

    ''' <summary>Does a controller write <paramref name="v"/> (a value or a colour)?</summary>
    Public Function Has(v As RestVariable) As Boolean
        Return _f.ContainsKey(v) OrElse _c.ContainsKey(v)
    End Function

    ''' <summary>THE material field each float variable replaces (the one map; the destinations in RestVariable's summaries). Glossiness
    ''' is Skyrim SE's raw glossiness (NifGlossiness, +0x88) and Fallout 4's smoothness (+0x88). Colours have no Single field: they go
    ''' through Colour.</summary>
    Friend Shared Function MaterialValue(mb As FO4UnifiedMaterial_Class, v As RestVariable, isSse As Boolean) As Single
        Select Case v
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
        Throw New ArgumentOutOfRangeException(NameOf(v), v, "a colour variable has no Single field")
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
        End Select
        Throw New ArgumentOutOfRangeException(NameOf(v))
    End Function
End Class

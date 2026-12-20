Imports System.Numerics

''' <summary>A quaternion in the engine's memory order: w at +0, then x, y, z (NiQuaternion; the file's four floats in that order,
''' loaded sequentially by FO4 0x1416CDA40 / SSE 0x140F60100). NiflySharp reads the same four floats into System.Numerics.Quaternion
''' X, Y, Z, W (NiStreamReversible.Sync(ref Quaternion), NiStreamReversible.cs:292-299), so the file's w is .X there: FromFile.</summary>
Friend Structure EngineQuat
    Friend W As Single
    Friend X As Single
    Friend Y As Single
    Friend Z As Single

    Friend Sub New(w As Single, x As Single, y As Single, z As Single)
        Me.W = w : Me.X = x : Me.Y = y : Me.Z = z
    End Sub

    Friend Shared Function FromFile(q As Quaternion) As EngineQuat
        Return New EngineQuat(q.X, q.Y, q.Z, q.W)
    End Function
End Structure

''' <summary>THE quaternion and sin / cos arithmetic of the engine's animation code (ola 0c parte 2): each function compared FO4 /
''' SSE instruction by instruction (D:\WinTmp\rc\ola0c\re7\cmpr.py: identical) and transcribed in the exe's operation order.</summary>
Friend Module QuaternionLaw

    ''' <summary>q made unit as the blend of transforms writes it (SSE 0x140F67D97..E1A = 0x140F68457..4DC): q (1 / sqrt(((w w + x x) + y y) + z z)).</summary>
    Friend Function Unit(q As EngineQuat) As EngineQuat
        Dim f = 1.0F / MathF.Sqrt(((q.W * q.W + q.X * q.X) + q.Y * q.Y) + q.Z * q.Z)
        Return New EngineQuat(q.W * f, q.X * f, q.Y * f, q.Z * f)
    End Function

    ''' <summary>a b (FO4 0x1416CDC20 = SSE 0x140EF96E0): x = ((bw ax + bx aw) + bz ay) - by az, y = ((by aw + bw ay) + bx az) - bz ax,
    ''' z = ((bw az + bz aw) + by ax) - bx ay, w = ((bw aw - bx ax) - by ay) - bz az.</summary>
    Friend Function QMul(a As EngineQuat, b As EngineQuat) As EngineQuat
        Return New EngineQuat(((b.W * a.W - b.X * a.X) - b.Y * a.Y) - b.Z * a.Z,
                              ((b.W * a.X + b.X * a.W) + b.Z * a.Y) - b.Y * a.Z,
                              ((b.Y * a.W + b.W * a.Y) + b.X * a.Z) - b.Z * a.X,
                              ((b.W * a.Z + b.Z * a.W) + b.Y * a.X) - b.X * a.Y)
    End Function

    ''' <summary>The conjugate (FO4 0x1416CD300 = SSE 0x140EF8D30): (w, -x, -y, -z).</summary>
    Friend Function QConj(q As EngineQuat) As EngineQuat
        Return New EngineQuat(q.W, -q.X, -q.Y, -q.Z)
    End Function

    ''' <summary>Log (FO4 0x1416CD340 = SSE 0x140EF8D70): theta = pi (0x40490FDB) when not w &gt; -1, 0 when w &gt;= 1, else acosf(w);
    ''' k = theta / sinf(theta) when |sinf(theta)| &gt;= 0.001 (0x3A83126F), else 1; (0, k x, k y, k z). acosf / sinf: the UCRT's (FO4
    ''' imports at 0x142441240 / 0x142441198, SSE 0x1417C8DE8 / 0x1417C8EC0), the ones MathF.Acos / MathF.Sin call on Windows.</summary>
    Friend Function QLog(q As EngineQuat) As EngineQuat
        Dim th As Single
        If Not (q.W > -1.0F) Then
            th = BitConverter.Int32BitsToSingle(&H40490FDB)
        ElseIf q.W >= 1.0F Then
            th = 0.0F
        Else
            th = MathF.Acos(q.W)
        End If
        Dim s = MathF.Sin(th)
        Dim k = 1.0F
        If MathF.Abs(s) >= BitConverter.Int32BitsToSingle(&H3A83126F) Then k = th / s
        Return New EngineQuat(0.0F, k * q.X, k * q.Y, k * q.Z)
    End Function

    ''' <summary>Exp (FO4 0x1416E8490 = SSE 0x140F0A820): theta = sqrt((x x + y y) + z z), (s, c) = SinCos(theta), k = s / theta when
    ''' |s| &gt;= 0.001, else 1; (c, x k, y k, z k). rev-107 of the S5 closing: never Nothing (SinCos is the whole exe function since S5 F7g,
''' its range reduction included), so it returns the quaternion and its callers have no dead branch.</summary>
    Friend Function QExp(v As EngineQuat) As EngineQuat
        Dim th = MathF.Sqrt((v.X * v.X + v.Y * v.Y) + v.Z * v.Z)
        Dim sc = SinCos(th)
        Dim k = If(MathF.Abs(sc.S) >= BitConverter.Int32BitsToSingle(&H3A83126F), sc.S / th, 1.0F)
        Return New EngineQuat(sc.C, v.X * k, v.Y * k, v.Z * k)
    End Function

    ''' <summary>Slerp as the exe computes it (FO4 0x1416CD100 = SSE 0x140EF8B30), a corrected lerp with no sign test (the load aligned
    ''' the keys): dot = ((q.x p.x + q.w p.w) + p.y q.y) + p.z q.z; k = (1 - dot c1)^2 c2 (c1 0x3F52A2D1, c2 0x3F15E2D1); t' = for t &gt;
    ''' 0.5, u = 1 - t, 1 - (((((u + u) - 3) (k u) + 1) + k) u), else ((((t + t) - 3) (k t) + 1) + k) t; o = (q - p) t' + p per lane;
    ''' then o x (1 / sqrt(((ow ow + ox ox) + oy oy) + oz oz)).</summary>
    Friend Function Slerp(t As Single, p As EngineQuat, q As EngineQuat) As EngineQuat
        Dim dot = ((q.X * p.X + q.W * p.W) + p.Y * q.Y) + p.Z * q.Z
        Dim k = 1.0F - dot * BitConverter.Int32BitsToSingle(&H3F52A2D1)
        k = (k * k) * BitConverter.Int32BitsToSingle(&H3F15E2D1)
        Dim tt As Single
        If t > 0.5F Then
            Dim u = 1.0F - t
            tt = 1.0F - (((((u + u) - 3.0F) * (k * u) + 1.0F) + k) * u)
        Else
            tt = ((((t + t) - 3.0F) * (k * t) + 1.0F) + k) * t
        End If
        Dim ow = (q.W - p.W) * tt + p.W, ox = (q.X - p.X) * tt + p.X, oy = (q.Y - p.Y) * tt + p.Y, oz = (q.Z - p.Z) * tt + p.Z
        Dim inv = 1.0F / MathF.Sqrt(((ow * ow + ox * ox) + oy * oy) + oz * oz)
        Return New EngineQuat(inv * ow, inv * ox, inv * oy, inv * oz)
    End Function

    ''' <summary>Squad (FO4 0x1416CD560 = SSE 0x140EF8F90): Slerp((t + t)(1 - t), Slerp(t, p, q), Slerp(t, a, b)).</summary>
    Friend Function Squad(t As Single, p As EngineQuat, a As EngineQuat, b As EngineQuat, q As EngineQuat) As EngineQuat
        Return Slerp((t + t) * (1.0F - t), Slerp(t, p, q), Slerp(t, a, b))
    End Function

    ''' <summary>The exe's sin / cos (FO4 0x1422BF150 = SSE 0x1415A8050). S5 F7g (regla 5): ONE seat, Havok.Motor.SenoDelMotor.SinCos - the
    ''' whole function (|x| &lt; 2^-13 or unordered: (x, 1 - (|x| |x|) 0.5), 0x1422BF17D..195; else the kernel 0x1422BFFF0 over the lanes
    ''' x and |x| + pi/2 with its three paths: the main one 0x1422C0049..0D3, the double one beyond 10000, the table one beyond 0x4E800000).
    ''' The other two lanes of the register are 0 in every caller (movss loads, the sqrt into a cleared register: 0x14176D3D3..3E8,
    ''' 0x1416E84DA..EE), as SenoDelMotor.SinCos passes them.</summary>
    Friend Function SinCos(x As Single) As (S As Single, C As Single)
        Dim s, c As Single
        Havok.Motor.SenoDelMotor.SinCos(x, s, c)
        Return (s, c)
    End Function

    ''' <summary>S5 F7f (task 4, out\s5f7f\re_lookat\re_lookat.md 2.6): Fallout 4's own sin / cos 0x1404E8390(rcx = &amp;sin, rdx = &amp;cos,
    ''' xmm2 = a) - NiLookAtInterpolator's roll; not 0x1422BF150. x1 = a / (2 pi) [0x3E22F983], minus 0.5 when a &lt; 0 or unordered (comiss;
    ''' jb), else plus 0.5; n = cvttss2si(x1) (truncation; out of int32 or NaN: 0x80000000); r = a - n 2pi [0x40C90FDB]; r &gt; pi/2: r = pi -
    ''' r, sign -1; r below -pi/2 (or unordered): r = -pi - r, sign -1; the two polynomials in r2 = r r with the constants of
    ''' re_lookat 1.2 (sin: 0x3638B88E, 0x32CD365B, 0x39500BF1, 0x3C088886, 0x3E2AAAAB; cos: 0x348BDD11, 0x37CFB4C2, 0x3AB609AA,
    ''' 0x3D2AAAA3), in the exe's order; cos times the sign.</summary>
    Friend Function Fo4RollSinCos(a As Single) As (S As Single, C As Single)
        Dim f = Function(b As UInteger) BitConverter.UInt32BitsToSingle(b)
        Dim x1 As Single = a * f(&H3E22F983UI)
        If a < 0.0F OrElse Single.IsNaN(a) Then x1 = x1 - 0.5F Else x1 = x1 + 0.5F
        Dim n As Integer
        n = EngineX86.Cvttss2si(x1)   ' cvttss2si (truncation; out of int32 or NaN: 0x80000000), the one seat (gd-12 §9)
        Dim r As Single = a - CSng(n) * f(&H40C90FDBUI)
        Dim sg As Single = 1.0F
        If r > f(&H3FC90FDBUI) Then
            r = f(&H40490FDBUI) - r : sg = -1.0F
        ElseIf Not (r >= f(&HBFC90FDBUI)) Then
            r = f(&HC0490FDBUI) - r : sg = -1.0F
        End If
        Dim r2 As Single = r * r
        Dim x0 As Single = r2 * f(&H348BDD11UI)
        Dim s As Single = f(&H3638B88EUI) - r2 * f(&H32CD365BUI)
        s = s * r2 : s = s - f(&H39500BF1UI) : s = s * r2 : s = s + f(&H3C088886UI) : s = s * r2
        s = s - f(&H3E2AAAABUI) : s = s * r2 : s = s + 1.0F
        Dim c As Single = f(&H37CFB4C2UI) - x0
        c = c * r2 : c = c - f(&H3AB609AAUI) : c = c * r2 : c = c + f(&H3D2AAAA3UI) : c = c * r2
        c = c - 0.5F : c = c * r2 : c = c + 1.0F
        Return (s * r, c * sg)
    End Function

End Module

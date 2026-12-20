Imports OpenTK.Mathematics

''' <summary>THE WORLD CAMERA'S DEPTH LAW OF BOTH ENGINES (ola 1, 12-oct-2026; RE in D:\WinTmp\rc\conv\conv.md and ola1.md): its near
''' and far without a world, SetViewFrustum's near, and the projection matrices the renderer builds, in the [0, 1] depth of D3D the
''' whole frame is drawn with (OpenGL 4.3: every vertex stage writes gl43ClipToGl, z = 2 z - w, Gl43.ClipGlsl; the window depth is
''' z / w of these matrices). Read by PreviewControl.UpdateProjection, ShadowMap.Fit
''' and the frame's notice (PreviewModel.ReportUndrawnShapes). Gate: ParityGate `camera-law`.</summary>
Friend Module EngineCameraLaw

    ''' <summary>fNearDistance:Display, the world SceneGraph's near getter: 15.0 (FO4 Setting 0x142F4CF28, value +8, getter
    ''' 0x1417EEFA0; SSE 0x1420CF9A8 / 0x140FF4BB0).</summary>
    Friend Const NearDistance As Single = 15.0F

    ''' <summary>The world camera's far without a world loaded: the far getter's branch for a null [0x1432DD158] (FO4 0x140C439C0 -&gt;
    ''' 0x140C43A4A, 353840.0 at 0x1426A0BD8; SSE 0x140665740 -&gt; 0x1406657C8, 0x141A70458). bAutoViewDistance:Display = 0
    ''' (0x142F4CF88) keeps it from frame to frame (0x1417EEFC8).</summary>
    Friend Const FarWithoutWorld As Single = 353840.0F

    ''' <summary>The world SceneGraph's NiCamera minNear: 1.0 (FO4 0x1417EED11, SSE 0x140FF4939).</summary>
    Friend Const MinNear As Single = 1.0F

    ''' <summary>NiCamera::SetViewFrustum (FO4 0x1416D0B70, SSE 0x140EEFAE0): near = max(n, f / ratio, minNear), ratio = f / n as
    ''' SetCameraFOV sets it from the same getters (FO4 0x1421C8D71, SSE 0x140EF182B). With that ratio it is max(n, 1.0) but for the
    ''' rounding of f / (f / n), which the float sequence keeps (camera-law: bit-equal to n for 15, 7, 0.5, 1 - the app's definition).</summary>
    Friend Function FrustumNear(n As Single, f As Single) As Single
        Dim ratio = f / n
        Dim near = n
        Dim porRatio = f / ratio
        If near < porRatio Then near = porRatio
        If near < MinNear Then near = MinNear
        Return near
    End Function

    ''' <summary>The engine's perspective (FO4 0x14182D8A4..0x14182D9C1, SSE 0x14101D48E..0x14101D585): inv = 1 / (f - n), M22 = f inv,
    ''' M32 = -((n f) inv), M23 = 1, M33 = 0, depth z / w in [0, 1]; for the app's GL view (-z forward, v_engine = (x, y, -z_gl), as
    ''' BuildFo4DeferredFrame) in OpenTK's row-vector layout: M33 = -f inv, M43 = -((n f) inv), M34 = -1, M44 = 0. A symmetric frustum:
    ''' M11 = 1 / tanH, M22 = 1 / tanV (the engine's 2 / (r - l), 2 / (t - b)); the field of view is the editor's
    ''' (PreviewControl.PreviewFovYDegrees).</summary>
    Friend Function Perspective(fovY As Single, aspect As Single, n As Single, f As Single) As Matrix4
        Dim tanV = MathF.Tan(fovY * 0.5F)
        Dim inv = 1.0F / (f - n)
        Return New Matrix4(1.0F / (aspect * tanV), 0.0F, 0.0F, 0.0F,
                           0.0F, 1.0F / tanV, 0.0F, 0.0F,
                           0.0F, 0.0F, -(f * inv), -1.0F,
                           0.0F, 0.0F, -((n * f) * inv), 0.0F)
    End Function

    ''' <summary>The engine's orthographic branch of the same builder (FO4 0x14182D947..0x14182D96A, SSE 0x14101D516..0x14101D537):
    ''' M00 = 2 / (r - l), M30 = -(l + r) / (r - l), M11 = 2 / (t - b), M31 = -(t + b) / (t - b), M22 = 1 / (f - n),
    ''' M32 = -(n / (f - n)), M33 = 1; for a GL view (-z forward) M33 = -1 / (f - n), M43 = -(n / (f - n)). The app's shadow map
    ''' (ShadowMap.Fit) draws with it, so the whole context has one depth convention.</summary>
    Friend Function Orthographic(l As Single, r As Single, b As Single, t As Single, n As Single, f As Single) As Matrix4
        Dim ix = 1.0F / (r - l), iy = 1.0F / (t - b), iz = 1.0F / (f - n)
        Return New Matrix4(ix + ix, 0.0F, 0.0F, 0.0F,
                           0.0F, iy + iy, 0.0F, 0.0F,
                           0.0F, 0.0F, -iz, 0.0F,
                           -((l + r) * ix), -((t + b) * iy), -(n * iz), 1.0F)
    End Function

    ''' <summary>S5 F7f (P-7d-2, out\s5f7f\re_p7d2\re_p7d2.md 1.1): Fallout 4's NiCamera frustum, +0x160..+0x178 (left, right, top, bottom,
    ''' near, far, ortho; the ctor 0x1416D0A30, the setter 0x1416D0B70). The preview's own is ViewFrustum's.</summary>
    Friend Structure Fo4CameraFrustum
        Public Left, Right, Top, Bottom, Near, Far As Single
        Public Ortho As Boolean
    End Structure

    ''' <summary>S5 F7f (P-7d-2, re_p7d2 3.1): the app's view as the engine's frustum - tanV / tanH exactly as Perspective builds M22 / M11
    ''' (the editor's field of view, PreviewControl.PreviewFovYDegrees; the engine's 2 / (r - l), 2 / (t - b) of a symmetric frustum), near
    ''' and far the frame's (FrustumNear, FarWithoutWorld), perspective (+0x178 = 0).</summary>
    Friend Function ViewFrustum(fovY As Single, aspect As Single, near As Single, far As Single) As Fo4CameraFrustum
        Dim tanV = MathF.Tan(fovY * 0.5F)
        Dim tanH = aspect * tanV
        Return New Fo4CameraFrustum With {.Left = -tanH, .Right = tanH, .Top = tanV, .Bottom = -tanV, .Near = near, .Far = far, .Ortho = False}
    End Function

    ''' <summary>0x1416CF1C0(out, normal, point) (re_p7d2 1.2, 17 instructions, not normalized): out.xyz = n; out.d =
    ''' ((p.y n.y) + (n.x p.x)) + (p.z n.z) (0x1416CF1D3..1F6).</summary>
    Private Function PlaneOf(n As Vector3, p As Vector3) As Vector4
        Dim d As Single = ((p.Y * n.Y) + (n.X * p.X)) + (p.Z * n.Z)
        Return New Vector4(n.X, n.Y, n.Z, d)
    End Function

    ''' <summary>S5 F7f (P-7d-2): 0x1416CFAC0(planes, camera+0x160, camera+0x70) (re_p7d2 1.3, 364 instructions), the six planes of Fallout 4's
    ''' camera, normal INWARD (inside = n . x - d &gt;= 0): <paramref name="d"/> = the +0x70 row (the view direction), <paramref name="u"/> = +0x80
    ''' (up), <paramref name="r"/> = +0x90 (right), <paramref name="t"/> = +0xA0 (the eye; the scale +0xAC is not read). 0 near (D through
    ''' D near + T), 1 far (-D through D far + T); ortho: R, -R, -U, U through X field + T; perspective: through T with k(x) = 1 / sqrt(x x + 1)
    ''' (movaps, mulss, addss 1.0, sqrtss, divss). Each component is (first k-term) + (second a-term), the operand order of the exe (float
    ''' addition and multiplication are commutative: the grouping is what rounds). The group's planes (0x1421CCCC0 -&gt; 0x1417DFC60) copy only
    ''' these 96 bytes: the mask 0x3F at +0x60 / +0x64 reaches neither the group nor its batches.</summary>
    Friend Function Fo4CameraPlanes(f As Fo4CameraFrustum, d As Vector3, u As Vector3, r As Vector3, t As Vector3) As Vector4()
        Dim p(5) As Vector4
#If DEBUG Then
        ' ParityGate fo4-camera-planes directed mutants (Fo4GBufferConstants.GateMutantOn): near through the eye (no D near), the normals
        ' outward, left and right swapped, the perspective normals without k.
        Dim sinNear = Fo4GBufferConstants.GateMutantOn("p7d2-near-no-dnear")
        Dim afuera = Fo4GBufferConstants.GateMutantOn("p7d2-normals-out")
        If Fo4GBufferConstants.GateMutantOn("p7d2-lr-swapped") Then
            Dim l0 = f.Left : f.Left = f.Right : f.Right = l0
        End If
        Dim sinK = Fo4GBufferConstants.GateMutantOn("p7d2-no-k")
#Else
        Const sinNear As Boolean = False, afuera As Boolean = False, sinK As Boolean = False
#End If
        Dim nearPt = If(sinNear, t, New Vector3(d.X * f.Near + t.X, d.Y * f.Near + t.Y, d.Z * f.Near + t.Z))
        p(0) = PlaneOf(d, nearPt)                                                                              ' 0x1416CFB43..BED
        p(1) = PlaneOf(-d, New Vector3(d.X * f.Far + t.X, d.Y * f.Far + t.Y, d.Z * f.Far + t.Z))               ' 0x1416CFBC4..C4B
        If f.Ortho Then                                                                                         ' 0x1416CFC4E
            p(2) = PlaneOf(r, New Vector3(r.X * f.Left + t.X, r.Y * f.Left + t.Y, r.Z * f.Left + t.Z))          ' 0x1416CFC5C..CDD
            p(3) = PlaneOf(-r, New Vector3(r.X * f.Right + t.X, r.Y * f.Right + t.Y, r.Z * f.Right + t.Z))      ' 0x1416CFCE0..D66
            p(4) = PlaneOf(-u, New Vector3(u.X * f.Top + t.X, u.Y * f.Top + t.Y, u.Z * f.Top + t.Z))            ' 0x1416CFD69..DDB
            p(5) = PlaneOf(u, New Vector3(u.X * f.Bottom + t.X, u.Y * f.Bottom + t.Y, u.Z * f.Bottom + t.Z))    ' 0x1416CFDDE..E0D, D005A..D0081
        Else
            Dim k As Single = If(sinK, 1.0F, 1.0F / MathF.Sqrt(f.Left * f.Left + 1.0F))
            Dim a As Single = -(f.Left * k)                                                                     ' 0x1416CFE12..E53
            p(2) = PlaneOf(New Vector3(r.X * k + d.X * a, r.Y * k + d.Y * a, r.Z * k + d.Z * a), t)             ' 0x1416CFE42..EC2
            k = If(sinK, 1.0F, 1.0F / MathF.Sqrt(f.Right * f.Right + 1.0F)) : a = f.Right * k
            Dim nk As Single = -k                                                                               ' 0x1416CFEC5..EE6
            p(3) = PlaneOf(New Vector3(r.X * nk + d.X * a, r.Y * nk + d.Y * a, r.Z * nk + d.Z * a), t)          ' 0x1416CFEE9..F44
            k = If(sinK, 1.0F, 1.0F / MathF.Sqrt(f.Top * f.Top + 1.0F)) : a = f.Top * k : nk = -k               ' 0x1416CFF47..F81
            p(4) = PlaneOf(New Vector3(u.X * nk + d.X * a, u.Y * nk + d.Y * a, u.Z * nk + d.Z * a), t)          ' 0x1416CFF84..FF1
            k = If(sinK, 1.0F, 1.0F / MathF.Sqrt(f.Bottom * f.Bottom + 1.0F)) : a = -(f.Bottom * k)             ' 0x1416CFFF4..D001D
            p(5) = PlaneOf(New Vector3(u.X * k + d.X * a, u.Y * k + d.Y * a, u.Z * k + d.Z * a), t)             ' 0x1416D0011..D0081
        End If
        If afuera Then
            For i = 0 To 5 : p(i) = -p(i) : Next
        End If
        Return p
    End Function

    ''' <summary>pre-S7 paso 9 (F1-2, unidad 5): THE AXES OF THE ENGINE'S NiCamera for the view the app draws (a design input of the app, rig
    ''' aware, propuesta_pre_s7.md §2.1.6 «La cámara es la de la vista de la app»), the one seat both readers take them from (the frustum planes
    ''' of Fallout 4 and the billboard's turn): the view direction (<see cref="EngineWorldBound.ViewDirection"/>), up = (M12, M22, M32), right =
    ''' (M11, M21, M31) of <paramref name="view"/>, and the eye. The engine's layout of them (<see cref="CameraWorld"/>).</summary>
    Friend Function CameraAxes(view As Matrix4, eye As Vector3) As (D As Vector3, U As Vector3, R As Vector3, T As Vector3)
        Return (EngineWorldBound.ViewDirection(view), New Vector3(view.M12, view.M22, view.M32), New Vector3(view.M11, view.M21, view.M31), eye)
    End Function

    ''' <summary>pre-S7 paso 9 (F1-2, unidad 5): NiCamera's world as the engine holds it, for <see cref="EngineCompositor.BillboardWorld"/>:
    ''' the rotation's three rows of the app's M (NiTransformDelMotor F0 / F1 / F2) = the direction, up, right of <see cref="CameraAxes"/>, the
    ''' translation the eye, scale 1. Fallout 4: the planes builder reads the world's rows +0x70 (direction), +0x80 (up), +0x90 (right) and
    ''' +0xA0 (the eye) (<c>0x1416CFAC0</c>, <see cref="Fo4CameraPlanes"/>) - F0, F1, F2 and T of the struct (LoadBinary's rows, EngineCompositor.
    ''' LocalOf). Skyrim SE: NiCamera's world-to-camera (<c>0x140EF1310</c>) takes the depth row from column 0 of the world rotation
    ''' (<c>[+0x7C]</c>, <c>[+0x88]</c>, <c>[+0x94]</c> against the eye <c>[+0xA0..A8]</c>, negated: <c>0x140EF138F..1488</c>), pairs column 2
    ''' (<c>[+0x84]</c>, <c>[+0x90]</c>, <c>[+0x9C]</c>) with the frustum's left / right (<c>[+0x150]</c> / <c>[+0x154]</c>) and column 1
    ''' (<c>[+0x80]</c>, <c>[+0x8C]</c>, <c>[+0x98]</c>) with its top / bottom (<c>[+0x158]</c> / <c>[+0x15C]</c>): direction, right, up - and Skyrim
    ''' SE's row-major NiMatrix3 is the app's M transposed (EngineCompositor.Packed: packed[3i + j] = M(j, i)), so its column k is the app's row k
    ''' (RE: C:\RE-Tooling\docs\pre_s7_s7\re\paso9\re_camara_sse.md, with the sweep and the dumps of 0x140EF1310 and 0x141577A10, the same split):
    ''' the same F0 / F1 / F2 as Fallout 4.</summary>
    Friend Function CameraWorld(view As Matrix4, eye As Vector3) As Havok.Physics.NiTransformDelMotor
        Dim a = CameraAxes(view, eye)
        Dim w As Havok.Physics.NiTransformDelMotor
        w.F0 = System.Runtime.Intrinsics.Vector128.Create(a.D.X, a.D.Y, a.D.Z, 0.0F)
        w.F1 = System.Runtime.Intrinsics.Vector128.Create(a.U.X, a.U.Y, a.U.Z, 0.0F)
        w.F2 = System.Runtime.Intrinsics.Vector128.Create(a.R.X, a.R.Y, a.R.Z, 0.0F)
        w.T = System.Runtime.Intrinsics.Vector128.Create(a.T.X, a.T.Y, a.T.Z, 0.0F)
        w.S = 1.0F
        Return w
    End Function
End Module

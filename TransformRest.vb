Imports System.Collections.Generic
Imports System.Numerics
Imports NiflySharp.Blocks
Imports NiflySharp.Structs
Imports NiflySharp.Enums

''' <summary>THE LOCAL TRANSFORM A NiTransformController WRITES AT THE PREVIEW'S REST (ola 0c parte 2), transcribed from Fallout4.exe
''' 1.11.240.0 and SkyrimSE.exe (the interpolator side is the same code in both: D:\WinTmp\rc\ola0c\re7\cmpr.py, pairs1-3.txt;
''' resultado5 R2). The time: ControllerRestLaw.ControllerTimeAtRest; the derived key data: KeyFillLaw; the quaternion arithmetic:
''' QuaternionLaw.
''' <para>A controller whose interpolator is a NiPathInterpolator (FO4 7, SSE 28 in the corpus): its rest on the path is postponed
''' (user order 20-oct-2026) - nothing is written, its block keeps the file's position, and `onPath` says so (the frame notice
''' PathControllerAtRest).</para>
''' <para>S5 F7f (task 4, user decision D-S5-12 of 22-nov-2026; out\s5f7f\re_lookat\re_lookat.md): a NiLookAtInterpolator (SSE 5 in the
''' corpus, FO4 0) is the law LookAtAtRest over the drawn worlds of its controlled object's parent and of its Look At, which only the
''' drawing layer knows (NodeRestLayer: LookAtInputs); called without them it is a hole that says so.</para>
''' <para>Holes, declared: a Point3
''' QUADRATIC / TBC channel evaluated past its last key reads that
''' key's B / C coefficients, which the load never writes (KeyFillLaw.Point3Coefficients; the key array comes from the allocator
''' 0x141657DE0 with only the time set, 0x141771FA0): not determinable; a float key of type 0 returns the caller's stack (0x14174C3A0 = SSE 0x140F6EC50: ret): not determinable. Each
''' gives Nothing with the reason in `hole`.</para></summary>
Friend Module TransformRestLaw

    Private ReadOnly NegMax As Single = BitConverter.Int32BitsToSingle(&HFF7FFFFF)

    ''' <summary>What the controller writes at rest: each component only when the interpolator's output is valid for it (FO4
    ''' 0x1417455BA..5E9 / 0x1417455EE..5FD / 0x14174573D..759, SSE 0x140F6987C..9A, 0x140F698B0..BF, 0x140F699F4..A10): the
    ''' translation, the rotation matrix built from the quaternion (RotationMatrix) and the scale as |s| (andps 0x141745752 /
    ''' 0x140F69A09). Nothing = that component is not written (the NIF's own stays).</summary>
    Friend Structure TransformRest
        Friend Translation As Vector3?
        Friend Rotation As Matrix33?
        Friend Scale As Single?
    End Structure

    ''' <summary>A component the controller treats as valid: not the marker -FLT_MAX ([0x14246849C] FO4 / SSE [0x1417F4248] SSE) and
    ''' ordered (`ucomiss v, marker; je` skips equal and unordered alike).</summary>
    Private Function Valid(v As Single) As Boolean
        Return Not (v = NegMax OrElse Single.IsNaN(v))
    End Function

    ''' <summary>rev-L3-3 of the S5 closing: THE one seat of what the controller writes from an interpolator's output (TransformRest's law:
    ''' FO4 0x1417455BA..5E9 / 0x1417455EE..5FD / 0x14174573D..759, SSE 0x140F6987C..9A, 0x140F698B0..BF, 0x140F699F4..A10) - each valid
    ''' component (Valid of T.x / R.x / S): the translation, the rotation matrix of the quaternion (RotationMatrix) and the scale as |s|
    ''' (andps 0x141745752 / 0x140F69A09). The NiTransformInterpolator branch and the NiLookAtInterpolator branch of TransformAtRest both call
    ''' it.</summary>
    Private Function EscrituraValida(t As Vector3, r As EngineQuat, s As Single) As TransformRest
        Dim w As New TransformRest()
        If Valid(t.X) Then w.Translation = t
        If Valid(r.X) Then w.Rotation = RotationMatrix(r)
        If Valid(s) Then w.Scale = BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(s) And &H7FFFFFFF)
        Return w
    End Function

    ''' <summary>NiTransformController::Update (FO4 0x141745490, SSE 0x140F69760) at the controller's first update: its time from
    ''' ControllerRestLaw.ControllerTimeAtRest (Nothing = no write), the interpolator's output (TransformInterpolatorAt) written per
    ''' valid component. <paramref name="hole"/> = why nothing is determinable (Nothing when the law simply writes nothing).
    ''' <paramref name="onPath"/> = a path controller the game updates at rest (its time has a value) and the preview does not
    ''' evaluate: nothing written, the file's position stays.</summary>
    Friend Function TransformAtRest(c As NiTransformController, interp As NiInterpolator, data As NiTransformData, ByRef hole As String,
                                    Optional ByRef onPath As Boolean = False, Optional lookAt As LookAtInputs? = Nothing) As TransformRest?
        hole = Nothing
        onPath = False
        Dim t = ControllerRestLaw.ControllerTimeAtRest(c)
        ' S5 F7f (task 4, re_lookat 2.5): the controller's "do not update" preamble (FO4 0x14174551C, SSE 0x140F697E5: inactive, or the time
        ' equal to the stored one) asks the interpolator vt+0x1C8 / vt+0x1B8, which NiLookAtInterpolator answers True (FO4 0x14175E7A0 / SSE
        ' 0x140F81050: mov al, 1; ret) - it updates every frame, the controller inactive too, with the time [ctrl+0x30]: the controller's time
        ' at rest, or the -FLT_MAX of the ctor (0x1416CADBE / 0x140EF827E) when the preamble never wrote it.
        Dim la = TryCast(interp, NiLookAtInterpolator)
        If la IsNot Nothing Then
            If Not lookAt.HasValue Then
                hole = $"{interp.GetType().Name}: its law needs the drawn worlds of the controlled object's parent and of its Look At (NodeRestLayer)"
                Return Nothing
            End If
            Dim sal = LookAtAtRest(la, If(t.HasValue, t.Value, NegMax), lookAt.Value, hole)
            If Not sal.HasValue Then Return Nothing
            Return EscrituraValida(sal.Value.T, sal.Value.R, sal.Value.S)
        End If
        If Not t.HasValue Then Return Nothing
#If DEBUG Then
        ' Ola 7e tester (ParityGate transform-rest-law (12), ShadowGate --notice-classes c5 / s4): HEAD's law, the path a hole.
        If Fo4GBufferConstants.GateMutantOn("rest-path-dropped") AndAlso TypeOf interp Is NiPathInterpolator Then
            hole = $"{interp.GetType().Name}: NOT TRACED"
            Return Nothing
        End If
#End If
        If TypeOf interp Is NiPathInterpolator Then
            onPath = True
            Return Nothing
        End If
        Dim ti = TryCast(interp, NiTransformInterpolator)
        If ti Is Nothing Then Return Nothing
        Dim o = TransformInterpolatorAt(ti, data, t.Value, hole)
        If Not o.HasValue Then Return Nothing
        Dim v = o.Value
        Return EscrituraValida(v.T, v.R, v.S)
    End Function

    ''' <summary>What a NiMultiTargetTransformController writes on a target from its NiBlendTransformInterpolator <paramref name="s"/>, every item at its own time
    ''' (NiMultiTargetTransformController::Update SSE 0x140F5DB00: T, R and S each when valid, 0x140F5DC34..DD77 = EscrituraValida). The interpolator's Update
    ''' (SSE 0x140F67D10): no item =&gt; nothing; one =&gt; its output, the quaternion made unit (q / sqrt(q.q), 0x140F67D85..E1A), whatever its weight; more =&gt; the
    ''' normalized weights (ControllerRestLaw.ComputeNormalizedWeights) and 0x140F68010 (BlendTransforms). <paramref name="onPath"/>: an item is a path, which the
    ''' preview does not evaluate (the file's position stays, as TransformAtRest's).</summary>
    Friend Function BlendTransformAtRest(s As ControllerRestLaw.BlendState, nif As NiflySharp.NifFile, ByRef hole As String, ByRef onPath As Boolean) As TransformRest?
        If s.Count = 0 Then Return Nothing
        onPath = s.Items.Any(Function(i) TypeOf i.Interpolator Is NiPathInterpolator)
        If onPath Then Return Nothing
        If s.Count = 1 Then
            Dim u = s.Items(s.SingleIndex)
            If ControllerRestLaw.SameOrUnordered(u.Time, NegMax) Then Return Nothing
            Dim o = ItemTransformAt(u, nif, hole)
            If Not o.HasValue Then Return Nothing
            Return EscrituraValida(o.Value.T, If(Valid(o.Value.R.X), QuaternionLaw.Unit(o.Value.R), o.Value.R), o.Value.S)
        End If
        If Not ControllerRestLaw.ComputeNormalizedWeights(s) Then hole = "a blend interpolator whose normalization reads or writes outside its items: not determinable" : Return Nothing
        Dim b = BlendTransforms(s, nif, hole)
        If Not b.HasValue Then Return Nothing
        Return EscrituraValida(b.Value.T, b.Value.R, b.Value.S)
    End Function

    ''' <summary>The transform value slot (SSE vt+0x128) of a blend's item at its own time: a NiTransformInterpolator's; a class this law does not read is a hole.</summary>
    Private Function ItemTransformAt(i As ControllerRestLaw.BlendItem, nif As NiflySharp.NifFile, ByRef hole As String) As (T As Vector3, R As EngineQuat, S As Single)?
        Dim ti = TryCast(i.Interpolator, NiTransformInterpolator)
        If ti Is Nothing Then hole = $"{i.Interpolator.GetType().Name} in a sequence: not determinable" : Return Nothing
        Return TransformInterpolatorAt(ti, nif.GetBlock(ti.Data), i.Time, hole)
    End Function

    ''' <summary>NiBlendTransformInterpolator's blend (SSE 0x140F68010): each item with a normalized weight w &gt; 0, in order, at its own time. No output, or a
    ''' time of -FLT_MAX, takes w from both denominators (0x140F68171, 0x140F68353); T valid adds w T, else its denominator loses w (0x140F681E0..234); R valid
    ''' adds w q, from the second on with q negated when its dot with the sum is below 0 (0x140F68273..318); S valid adds w S, else its denominator loses w
    ''' (0x140F6831D..34C). Then T (1 / den) when |den| &gt; 1e-4 (0x140F68402..41B, [0x1417ED698]), the sum of q made unit (0x140F68457..4DC), S / den when den
    ''' &gt;= 1e-4 (compared as doubles, 0x140F683F1..40D, [0x141829418]); a component not given stays -FLT_MAX, and none given writes nothing (0x140F684F3..55A).</summary>
    Friend Function BlendTransforms(s As ControllerRestLaw.BlendState, nif As NiflySharp.NifFile, ByRef hole As String) As (T As Vector3, R As EngineQuat, S As Single)?
        Dim denT = 1.0F, denS = 1.0F, tx = 0.0F, ty = 0.0F, tz = 0.0F, sc = 0.0F
        Dim q As New EngineQuat(0.0F, 0.0F, 0.0F, 0.0F)
        Dim hayT = False, hayR = False, hayS = False
        For Each i In s.Items
            If i.Interpolator Is Nothing OrElse Not (i.NormalizedWeight > 0.0F) Then Continue For
            Dim w = i.NormalizedWeight
            Dim o As (T As Vector3, R As EngineQuat, S As Single)? = Nothing
            If Not ControllerRestLaw.SameOrUnordered(i.Time, NegMax) Then
                o = ItemTransformAt(i, nif, hole)
                If hole IsNot Nothing Then Return Nothing
            End If
            If Not o.HasValue Then denT -= w : denS -= w : Continue For
            Dim v = o.Value
            If Valid(v.T.X) Then
                tx += v.T.X * w : ty += v.T.Y * w : tz += v.T.Z * w : hayT = True
            Else
                denT -= w
            End If
            If Valid(v.R.X) Then
                Dim r = v.R
                If hayR AndAlso Not (((r.W * q.W + r.X * q.X) + r.Y * q.Y) + r.Z * q.Z >= 0.0F) Then r = New EngineQuat(-r.W, -r.X, -r.Y, -r.Z)
                q = New EngineQuat(q.W + r.W * w, q.X + r.X * w, q.Y + r.Y * w, q.Z + r.Z * w) : hayR = True
            End If
            If Valid(v.S) Then
                sc += v.S * w : hayS = True
            Else
                denS -= w
            End If
        Next
        If Not hayT AndAlso Not hayR AndAlso Not hayS Then Return Nothing
        Dim t As New Vector3(NegMax, NegMax, NegMax), rq As New EngineQuat(NegMax, NegMax, NegMax, NegMax), es = NegMax
        If hayT AndAlso Math.Abs(denT) > BitConverter.Int32BitsToSingle(&H38D1B717) Then
            Dim inv = 1.0F / denT
            t = New Vector3(tx * inv, ty * inv, tz * inv)
        End If
        If hayR Then rq = QuaternionLaw.Unit(q)
        If hayS AndAlso CDbl(denS) >= BitConverter.Int64BitsToDouble(&H3F1A36E2EB1C432DL) Then es = sc / denS
        Return (t, rq, es)
    End Function

    ''' <summary>NiTransformInterpolator::Update (FO4 0x14173F610 = SSE 0x140F63840) at time <paramref name="t"/> from the state the
    ''' load leaves: the pose = the NIF's Transform ([+0x18] translation, [+0x24] quaternion w x y z, [+0x34] scale; LoadBinary FO4
    ''' 0x14173F1F0 = SSE 0x140F63410), lastTime = -FLT_MAX (NiInterpolator ctor FO4 0x14174B455 / SSE 0x140F6CD85), the key caches 0.
    ''' bPose ([+0x46] = 1: no data and not all three components invalid, 0x14173F24E..28D) =&gt; the pose; t = lastTime (or unordered:
    ''' `ucomiss; jne`) =&gt; the pose (0x14173F65C..6AC); otherwise each channel WITH keys is evaluated - translation by the Point3
    ''' GenInterp (0x14174D500 / 0x140F6FDB0), rotation by the rotation GenInterp (0x14174CFB0 / 0x140F6F860), scale by the float
    ''' GenInterp (0x14174C400 / 0x140F6ECB0) - and a channel without keys keeps the pose's. All three invalid (S, R.x, T.x =
    ''' -FLT_MAX) =&gt; no write (0x14173F7EC..809).</summary>
    Friend Function TransformInterpolatorAt(ti As NiTransformInterpolator, data As NiTransformData, t As Single, ByRef hole As String) As (T As Vector3, R As EngineQuat, S As Single)?
        Dim p = ti.Transform
        Dim tr = p.Translation
        Dim rq = EngineQuat.FromFile(p.Rotation)
        Dim sc = p.Scale
        Dim todasInvalidas = Function() Not Valid(sc) AndAlso Not Valid(rq.X) AndAlso Not Valid(tr.X)
        If data Is Nothing AndAlso Not todasInvalidas() Then Return (tr, rq, sc)
        If ControllerRestLaw.SameOrUnordered(t, NegMax) Then
            If todasInvalidas() Then Return Nothing
            Return (tr, rq, sc)
        End If
        If data IsNot Nothing Then
            Dim tk = data.Translations
            If tk.Keys IsNot Nothing AndAlso tk.Keys.Count > 0 Then
                Dim v = ControllerRestLaw.Point3At(tk, t)
                If Not v.HasValue Then
                    hole = $"translation {tk.Interpolation} past its last key or of an unknown type: not determinable"
                    Return Nothing
                End If
                tr = v.Value
            End If
            If data.NumRotationKeys <> 0UI Then
                Dim q = RotationAt(data, t, hole)
                If Not q.HasValue Then Return Nothing
                rq = q.Value
            End If
            Dim sk = data.Scales
            If sk.Keys IsNot Nothing AndAlso sk.Keys.Count > 0 Then
                Dim v = ControllerRestLaw.FloatAt(sk, t)
                If Not v.HasValue Then
                    hole = "scale key of type 0 (0x14174C3A0: the caller's stack)"
                    Return Nothing
                End If
                sc = v.Value
            End If
        End If
        If todasInvalidas() Then Return Nothing
        Return (tr, rq, sc)
    End Function

    ''' <summary>The rotation GenInterp (FO4 0x14174CFB0 = SSE 0x140F6F860) over the keys the load filled (KeyFillLaw.RotationKeysFilled):
    ''' XYZ (type 4) -&gt; XyzRotation at t; one key or t = -FLT_MAX (or unordered) -&gt; key 0; else from lastIdx 0, i advances while
    ''' t &gt; t(i+1), j = min(i+1, n-1), u = 1 when t(j) = t(i) or unordered (`ucomiss; je`), else (t - t_i) / (t_j - t_i); then the
    ''' key function of the type (table FO4 0x14344A0E0 / SSE 0x14331E0A0): 1 Slerp(u, q_i, q_j) (0x14176F060 / 0x140F91A20); 2
    ''' Squad(u, q_i, a_i, a_j, q_j) with the intermediates (0x14176C1F0 / 0x140F8F8C0); 3 Squad(u, q_i, A_i, B_j, q_j) (0x141773390 /
    ''' 0x140F96400); 5 u &gt;= 1 ? q_j : q_i (0x141770F70 / 0x140F93BE0); 0 the identity (1, 0, 0, 0) (0x14174CD10 / 0x140F6F5C0).</summary>
    Private Function RotationAt(d As NiTransformData, t As Single, ByRef hole As String) As EngineQuat?
        Dim typ = CInt(d.RotationType)
        If typ = 4 Then Return XyzRotation(d.XYZRotations, t, hole)
        Dim keys = d.QuaternionKeys
        If keys Is Nothing OrElse keys.Count = 0 Then Return Nothing
        Dim n = keys.Count
        Dim f = KeyFillLaw.RotationKeysFilled(keys, d.RotationType)
        If f.Q Is Nothing Then
            hole = f.Hole
            Return Nothing
        End If
        If n = 1 OrElse ControllerRestLaw.SameOrUnordered(t, NegMax) Then Return f.Q(0)
        Dim i = 0
        While i + 1 < n AndAlso t > keys(i + 1).Time
            i += 1
        End While
        Dim j = Math.Min(i + 1, n - 1)
        Dim ti0 = keys(i).Time, tj0 = keys(j).Time
        Dim u = If(ControllerRestLaw.SameOrUnordered(tj0, ti0), 1.0F, (t - ti0) / (tj0 - ti0))
        Select Case typ
            Case 1 : Return QuaternionLaw.Slerp(u, f.Q(i), f.Q(j))
            Case 2 : Return QuaternionLaw.Squad(u, f.Q(i), f.A(i), f.A(j), f.Q(j))
            Case 3 : Return QuaternionLaw.Squad(u, f.Q(i), f.A(i), f.B(j), f.Q(j))
            Case 5 : Return If(u >= 1.0F, f.Q(j), f.Q(i))
            Case 0 : Return New EngineQuat(1.0F, 0.0F, 0.0F, 0.0F)
        End Select
        hole = $"rotation key type {typ}: not in the exe's table"
        Return Nothing
    End Function

    ''' <summary>The XYZ rotation (FO4 0x14176D330 = SSE 0x140F6E150): each axis's float curve by the float GenInterp (0x14174C400,
    ''' ControllerRestLaw.FloatAt, its cache at 0 from the ctor 0x14176D146), 0 without keys; (s, c) = SinCos(0.5 a) per axis; the
    ''' quaternion qZ qY qX: w = (cz cy) cx + (sz sy) sx, x = (cz cy) sx - (sz sy) cx, y = (cz sy) cx + (sz cy) sx, z = (sz cy) cx -
    ''' (cz sy) sx (0x14176D44E..4D4).</summary>
    Private Function XyzRotation(axes As KeyGroup(Of Single)(), t As Single, ByRef hole As String) As EngineQuat?
        Dim h(2) As Single
        For ax = 0 To 2
            Dim kg = axes(ax)
            Dim a = 0.0F
            If kg.Keys IsNot Nothing AndAlso kg.Keys.Count > 0 Then
                Dim v = ControllerRestLaw.FloatAt(kg, t)
                If Not v.HasValue Then
                    hole = $"XYZ axis {ax}: key of type 0 (0x14174C3A0: the caller's stack)"
                    Return Nothing
                End If
                a = v.Value
            End If
            h(ax) = a * 0.5F
        Next
        Dim x = QuaternionLaw.SinCos(h(0)), y = QuaternionLaw.SinCos(h(1)), z = QuaternionLaw.SinCos(h(2))
        Dim sx = x.S, cx = x.C, sy = y.S, cy = y.C, sz = z.S, cz = z.C
        Return New EngineQuat(((cz * cy) * cx) + ((sz * sy) * sx), ((cz * cy) * sx) - ((sz * sy) * cx),
                              ((cz * sy) * cx) + ((sz * cy) * sx), ((sz * cy) * cx) - ((cz * sy) * sx))
    End Function

    ''' <summary>S5 F7f (task 4): what NodeRestLayer gives NiLookAtInterpolator's law - the drawn worlds of the frame (re_lookat 3.3: the
    ''' stable frame's value is the law over the drawn worlds of the parent and of the Look At).</summary>
    Friend Structure LookAtInputs
        ''' <summary>The NIF, for the child interpolators' blocks.</summary>
        Friend Nif As Nifcontent_Class_Manolo
        ''' <summary>The Look At's world translation ([look+0xA0..A8]); Nothing = the file's Look At pointer resolves to no object.</summary>
        Friend LookT As Vector3?
        ''' <summary>The Look At is the controlled object itself: its world is built by the same expression as the position w (SSE
        ''' 0x1403059A0, FO4 0x140344820), so d = (0, 0, 0) exactly (re_lookat 3.3).</summary>
        Friend LookIsSelf As Boolean
        ''' <summary>The controlled object's parent's drawn world ([obj+0x28] / [obj+0x30]: R, t, s); Nothing = no parent.</summary>
        Friend Parent As Transform_Class
        ''' <summary>The controlled object's local translation at the update ([obj+0x60] / [obj+0x6C]): what the earlier controllers of its
        ''' chain wrote, else its base local's.</summary>
        Friend LocalT As Vector3
        ''' <summary>Skyrim SE's law (its roll by sincosf of the negated angle); False = Fallout 4's (0x1404E8390).</summary>
        Friend IsSse As Boolean
    End Structure

    ''' <summary>S5 F7f (task 4): NiLookAtInterpolator::Update (FO4 0x14175DBB0, 437 instructions; SSE 0x140F80500, 404; re_lookat 2) at time
    ''' <paramref name="t"/> from the state the load leaves: its cache = the file's NiQuatTransform (T, R w x y z, S; FO4 0x14173B630 / SSE
    ''' 0x140F60100). No Look At: nothing (FO4 0x14175DBDB..DC0C). The position: the translation child's value (vt+0x150 / vt+0x138; a failed
    ''' child leaves nothing, FO4 0x14175DC92..CA0) or the object's local translation, into the parent's world (LookAtLocalRotation). The roll
    ''' child and the scale child likewise (FO4 0x14175E219 / 0x14175DF45). Valid when any of the cache's three is not -FLT_MAX
    ''' (FO4 0x14175E37C..3CF). S6 F2.6 (coordinator decision P-v2-2, 2-dic-2026): each child is its interpolator's value slot at the slots the
    ''' Look At calls (FO4 vt+0x150 / vt+0x160, SSE vt+0x138 / vt+0x148; re_lookat 1.4) - ControllerRestLaw.Point3ValueAt / FloatValueAt, the
    ''' one seat of the Update of every class (NiPoint3 / NiFloat, NiBlend*, NiBSpline*); a child of any other class is the base's Update, False
    ''' (FO4 0x14174B2D0 / 0x14174B2B0). The validity test stays the Look At's (Valid). A child the seat cannot determine is a hole with its
    ''' reason.</summary>
    Friend Function LookAtAtRest(li As NiLookAtInterpolator, t As Single, inp As LookAtInputs, ByRef hole As String) As (T As Vector3, R As EngineQuat, S As Single)?
        If Not inp.LookT.HasValue AndAlso Not inp.LookIsSelf Then Return Nothing
        Dim nif = inp.Nif
        Dim tr = li.Transform
        Dim cT = tr.Translation, cR = EngineQuat.FromFile(tr.Rotation), cS = tr.Scale
        ' a child: Nothing = no child; (Ok False) = its Update returned false (or a hole, with the reason in hole)
        Dim hijo = Function(r As NiflySharp.NiRef) As NiInterpolator
                       If r Is Nothing OrElse r.Index < 0 OrElse nif Is Nothing Then Return Nothing
                       Return nif.GetBlock(Of NiInterpolator)(r.Index)
                   End Function
        ' --- the position (2.2)
        Dim p As Vector3
        Dim ti = hijo(li.Interpolator_Translation)
        If ti IsNot Nothing Then
            Dim h As String = Nothing
            Dim v = ControllerRestLaw.Point3ValueAt(ti, t, nif, h)
            If h IsNot Nothing Then hole = $"Look At translation {ti.GetType().Name}: {h}" : Return Nothing
            If v.HasValue AndAlso Not Valid(v.Value.X) Then v = Nothing
            If Not v.HasValue Then Return Nothing                                   ' 0x14175DC92..CA0: the cache invalid, nothing written
            p = v.Value : cT = p
        Else
            p = inp.LocalT
        End If
        ' --- the roll (2.6): its child is updated only on the path that builds the base (0x14175E219 / 0x140F80A4F, after B A^T)
        Dim ri = hijo(li.Interpolator_Roll)
        Dim holaRoll As String = Nothing
        Dim leerRoll As Func(Of (Fail As Boolean, Roll As Single?)) = Nothing
        If ri IsNot Nothing Then
            leerRoll = Function()
                           Dim h As String = Nothing
                           Dim v = ControllerRestLaw.FloatValueAt(ri, t, nif, h)
                           If h IsNot Nothing Then holaRoll = $"Look At roll {ri.GetType().Name}: {h}" : Return (True, Nothing)
                           If Not v.HasValue OrElse Not Valid(v.Value) Then Return (True, Nothing)
                           Return (False, v)
                       End Function
        End If
        Dim q = LookAtLocalRotation(CUShort(li.Flags), If(inp.LookT, New Vector3()), inp.LookIsSelf, inp.Parent, p, leerRoll, inp.IsSse, hole)
        If holaRoll IsNot Nothing Then hole = holaRoll
        If Not q.HasValue Then Return Nothing
        cR = q.Value
        ' --- the scale
        Dim si = hijo(li.Interpolator_Scale)
        If si IsNot Nothing Then
            Dim h As String = Nothing
            Dim v = ControllerRestLaw.FloatValueAt(si, t, nif, h)
            If h IsNot Nothing Then hole = $"Look At scale {si.GetType().Name}: {h}" : Return Nothing
            If v.HasValue AndAlso Not Valid(v.Value) Then v = Nothing
            If Not v.HasValue Then Return Nothing
            cS = v.Value
        End If
        If ControllerRestLaw.SameOrUnordered(cS, NegMax) AndAlso ControllerRestLaw.SameOrUnordered(cR.X, NegMax) AndAlso
           ControllerRestLaw.SameOrUnordered(cT.X, NegMax) Then Return Nothing
        Return (cT, cR, cS)
    End Function

    ''' <summary>w, the controlled object's position <paramref name="p"/> in its parent's world as NiLookAtInterpolator::Update builds it
    ''' (((p.x A11 + p.y A21) + p.z A31) s + t.x, ...; no parent: w = p; the exe's expression, re_lookat 2.0). LookAtLocalRotation's and
    ''' NodeRestLayer's (S5 F7g: the descendant Look At's |d|^2) one expression.</summary>
    Friend Function LookAtPosition(parent As Transform_Class, p As Vector3) As Vector3
        If parent Is Nothing Then Return p
        Dim m = parent.Rotation
        Dim s = parent.Scale, pt = parent.Translation
        Return New Vector3((((p.X * m.M11) + (p.Y * m.M21)) + (p.Z * m.M31)) * s + pt.X,
                           (((p.X * m.M12) + (p.Y * m.M22)) + (p.Z * m.M32)) * s + pt.Y,
                           (((p.X * m.M13) + (p.Y * m.M23)) + (p.Z * m.M33)) * s + pt.Z)
    End Function

    ''' <summary>|d|^2 = ((dy dy + dx dx) + dz dz), d = Look At - w component by component (re_lookat 2.0).</summary>
    Friend Function LookAtDistance2(d As Vector3) As Single
        Return ((d.Y * d.Y) + (d.X * d.X)) + (d.Z * d.Z)
    End Function

    ''' <summary>The identity path of NiLookAtInterpolator::Update: |d|^2 not &gt;= 0.001 [0x3A83126F] (NaN too; 0x14175DED7 / 0x140F8079D).</summary>
    Friend Function LookAtIdentityPath(l2 As Single) As Boolean
        Return Not (l2 >= BitConverter.UInt32BitsToSingle(&H3A83126FUI))
    End Function

    ''' <summary>S5 F7f (task 4, re_lookat 2.0 / 2.3 / 2.4 / 2.6): the rotation NiLookAtInterpolator writes into its cache [+0x3C], in the
    ''' app's Matrix33 (FO4's memory as is, SSE's transposed: the two games run the same operations in the same order, but for the roll).
    ''' <paramref name="rollOf"/>: the roll child's Update, called only on the base's path (Nothing = no roll child). w = the position <paramref name="p"/> in the parent's world (((p.x A11 + p.y A21) + p.z A31) s + t.x, ...; no parent: A = I, w = p);
    ''' d = Look At - w; |d|^2 = ((dy dy + dx dx) + dz dz) not &gt;= 0.001 [0x3A83126F] (NaN too) =&gt; the identity, no parent space and no roll
    ''' (FO4 0x14175DED7, 0x14175DEE4..F08); else n = d / |d| (1 / sqrtss, divss; |d| &lt;= 1e-6 [0x358637BD]: 0), the up Y when 0.999 &lt; nz &lt; 1.001
    ''' or -1.001 &lt; nz &lt; -0.999 (FO4 0x14175DFA7..DFCE) else Z, u = up - n (n . up) normalized (1e-6), Flags bit 0 clear: n negated
    ''' (FO4 0x14175E09A..0A0), c = u x n, the rows by the axis (Flags &gt;&gt; 1) &amp; 3: 0 (n, u, -c), 1 (c, n, -u), 2 (c, u, n), 3 the exe
    ''' reads its own uninitialised stack (FO4 0x14175E0F5 / SSE 0x140F80951: the engine has no value - a hole); L = B A^T (FO4 0x1416B8520 / SSE
    ''' 0x140EDEBF0); the roll: FO4 0x1404E8390 (QuaternionLaw.Fo4RollSinCos) with its rows (sn a2 + cs a1) + 0 a3, (cs a2 + (-sn) a1) + 0 a3,
    ''' (0 a2 + 0 a1) + 1 a3 (0x14175E23F..36A); SSE sincosf of the NEGATED angle (SenoDelMotor.SinCos, 0x140F80A5D..A6D) with a1 c +
    ''' a2 (-s), a2 c + a1 s (0x140F80A72..B7F); then matrix -&gt; quaternion (0x1416CD820 = 0x140EF9250).</summary>
    Friend Function LookAtLocalRotation(fl As UShort, lookT As Vector3, lookIsSelf As Boolean, parent As Transform_Class, p As Vector3,
                                        rollOf As Func(Of (Fail As Boolean, Roll As Single?)), isSse As Boolean, ByRef hole As String) As EngineQuat?
        Dim f = Function(u As UInteger) BitConverter.UInt32BitsToSingle(u)
        Dim a(2, 2) As Single
        If parent IsNot Nothing Then
            Dim m = parent.Rotation
            a(0, 0) = m.M11 : a(0, 1) = m.M12 : a(0, 2) = m.M13
            a(1, 0) = m.M21 : a(1, 1) = m.M22 : a(1, 2) = m.M23
            a(2, 0) = m.M31 : a(2, 1) = m.M32 : a(2, 2) = m.M33
        Else
            a(0, 0) = 1.0F : a(1, 1) = 1.0F : a(2, 2) = 1.0F                      ' .data 0x142F4C490..4BC / 0x1420CED98..DBB
        End If
        Dim w = LookAtPosition(parent, p)
        If lookIsSelf Then lookT = w                                               ' the same expression: d = (0, 0, 0) exactly
        Dim dx As Single = lookT.X - w.X, dy As Single = lookT.Y - w.Y, dz As Single = lookT.Z - w.Z
        Dim l2 = LookAtDistance2(New Vector3(dx, dy, dz))
        Dim lm(2, 2) As Single
        Dim identidad = LookAtIdentityPath(l2)
#If DEBUG Then
        ' ParityGate lookat-law directed mutant: the identity base of |d|^2 < 0.001 not taken.
        If Fo4GBufferConstants.GateMutantOn("lookat-no-identity") Then identidad = False
#End If
        If identidad Then
            lm(0, 0) = 1.0F : lm(1, 1) = 1.0F : lm(2, 2) = 1.0F                  ' 0x14175DEE4..F03: no parent space, no roll
            Return MatrixToQuaternion(lm)
        End If
        Dim ln = MathF.Sqrt(l2)
        Dim nx = 0.0F, ny = 0.0F, nz = 0.0F
        Dim eps = f(&H358637BDUI)
        If ln > eps Then
            Dim inv As Single = 1.0F / ln
            nx = inv * dx : ny = inv * dy : nz = inv * dz
        End If
        Dim arribaY = (Not (nz >= f(&H3F8020C5UI)) AndAlso nz > f(&H3F7FBE77UI)) OrElse (nz > f(&HBF8020C5UI) AndAlso Not (nz >= f(&HBF7FBE77UI)))
        Dim upx As Single = 0.0F, upy As Single = 0.0F, upz As Single = 0.0F, dt As Single
        If arribaY Then
            upy = 1.0F : dt = ny
        Else
            upz = 1.0F : dt = nz
        End If
        Dim ux As Single = upx - (nx * dt), uy As Single = upy - (ny * dt), uz As Single = upz - (nz * dt)
        Dim ul = MathF.Sqrt(((uy * uy) + (ux * ux)) + (uz * uz))
        If ul > eps Then
            Dim k As Single = 1.0F / ul
            ux = k * ux : uy = k * uy : uz = k * uz
        Else
            ux = 0.0F : uy = 0.0F : uz = 0.0F
        End If
        Dim niega = (fl And 1US) = 0US
#If DEBUG Then
        ' ParityGate lookat-law directed mutant: Flags bit 0 ignored (the direction never negated).
        If Fo4GBufferConstants.GateMutantOn("lookat-sign") Then niega = False
#End If
        If niega Then nx = -nx : ny = -ny : nz = -nz
        Dim cx As Single = (nz * uy) - (ny * uz), cy As Single = (nx * uz) - (nz * ux), cz As Single = (ny * ux) - (nx * uy)
        Dim b(2, 2) As Single
        Dim fila = Sub(i As Integer, x As Single, y As Single, z As Single)
                       b(i, 0) = x : b(i, 1) = y : b(i, 2) = z
                   End Sub
        Dim eje = (CInt(fl) >> 1) And 3
#If DEBUG Then
        ' ParityGate lookat-law directed mutant: the axis read from bit 0 (Flags And 3).
        If Fo4GBufferConstants.GateMutantOn("lookat-axis") Then eje = CInt(fl) And 3
#End If
        Select Case eje
            Case 0 : fila(0, nx, ny, nz) : fila(1, ux, uy, uz) : fila(2, -cx, -cy, -cz)
            Case 1 : fila(0, cx, cy, cz) : fila(1, nx, ny, nz) : fila(2, -ux, -uy, -uz)
            Case 2 : fila(0, cx, cy, cz) : fila(1, ux, uy, uz) : fila(2, nx, ny, nz)
            Case Else
                hole = "Look At Flags axis 3: the exe reads its own uninitialised stack (0x14175E0F5 / 0x140F80951): the engine has no value"
                Return Nothing
        End Select
        For i = 0 To 2
            For j = 0 To 2
                lm(i, j) = ((b(i, 0) * a(j, 0)) + (b(i, 1) * a(j, 1))) + (b(i, 2) * a(j, 2))      ' L = B A^T
            Next
        Next
        Dim roll As Single? = Nothing
        If rollOf IsNot Nothing Then
            Dim rr = rollOf()
            If rr.Fail Then Return Nothing                                         ' 0x14175DF53..63 / 0x140F80BBC..CC: nothing written
            roll = rr.Roll
        End If
        Dim conRoll = roll.HasValue
#If DEBUG Then
        ' ParityGate lookat-law directed mutant: the roll child ignored.
        If Fo4GBufferConstants.GateMutantOn("lookat-no-roll") Then conRoll = False
#End If
        If conRoll Then
            If Not isSse Then
                Dim sc = QuaternionLaw.Fo4RollSinCos(roll.Value)
                Dim sn = sc.S, cs = sc.C
                For j = 0 To 2
                    Dim a1 = lm(0, j), a2 = lm(1, j), a3 = lm(2, j)
                    lm(0, j) = ((sn * a2) + (cs * a1)) + (0.0F * a3)
                    lm(1, j) = ((cs * a2) + ((-sn) * a1)) + (0.0F * a3)
                    lm(2, j) = ((0.0F * a2) + (0.0F * a1)) + (1.0F * a3)
                Next
            Else
                Dim s, c As Single
                Havok.Motor.SenoDelMotor.SinCos(-roll.Value, s, c)
                For j = 0 To 2
                    Dim a1 = lm(0, j), a2 = lm(1, j)
                    lm(0, j) = (a1 * c) + (a2 * (-s))
                    lm(1, j) = (a2 * c) + (a1 * s)
                Next
            End If
        End If
        Return MatrixToQuaternion(lm)
    End Function

    ''' <summary>S5 F7f (task 4, re_lookat 2.4): matrix -&gt; quaternion (FO4 0x1416CD820 = SSE 0x140EF9250, the same operations; m 0-based
    ''' rows of the app's Matrix33). trace (m00 + m11) + m22 &gt; 0 (comiss; jbe: NaN goes below): s = sqrt(tr + 1), w = s 0.5, k = 0.5 / s,
    ''' x = (m12 - m21) k, y = (m20 - m02) k, z = (m01 - m10) k; else i = m11 &gt; m00 ? 1 : 0 (cmova), m22 &gt; m(i,i) ? 2, j = next(i),
    ''' k = next(j) with next = {1, 2, 0} (.data 0x142F4C600 / 0x1420CF028), s = sqrt(((m(i,i) - m(j,j)) - m(k,k)) + 1), q(i) = s 0.5,
    ''' k2 = 0.5 / s, w = (m(j,k) - m(k,j)) k2, q(j) = (m(j,i) + m(i,j)) k2, q(k) = (m(i,k) + m(k,i)) k2.</summary>
    Friend Function MatrixToQuaternion(m As Single(,)) As EngineQuat
        Dim tr As Single = (m(0, 0) + m(1, 1)) + m(2, 2)
        If tr > 0.0F Then
            Dim s = MathF.Sqrt(tr + 1.0F)
            Dim k As Single = 0.5F / s
            Return New EngineQuat(s * 0.5F, (m(1, 2) - m(2, 1)) * k, (m(2, 0) - m(0, 2)) * k, (m(0, 1) - m(1, 0)) * k)
        End If
        Dim sig = {1, 2, 0}
        Dim i = If(m(1, 1) > m(0, 0), 1, 0)
        If m(2, 2) > m(i, i) Then i = 2
        Dim j = sig(i), kk = sig(j)
        Dim s2 = MathF.Sqrt(((m(i, i) - m(j, j)) - m(kk, kk)) + 1.0F)
        Dim q(2) As Single
        q(i) = s2 * 0.5F
        Dim k2 As Single = 0.5F / s2
        Dim qw As Single = (m(j, kk) - m(kk, j)) * k2
        q(j) = (m(j, i) + m(i, j)) * k2
        q(kk) = (m(i, kk) + m(kk, i)) * k2
        Return New EngineQuat(qw, q(0), q(1), q(2))
    End Function

    ''' <summary>The rotation matrix the controller writes into the node (FO4 0x1417455EE..73A into [+0x30] by rows; SSE 0x140F698B0..9EF
    ''' into [+0x48] in the file's order), in NiflySharp's Matrix33 names (its Sync reads the file as M11 M21 M31 M12 M22 M32 M13 M23
    ''' M33, NiMain.Matrix33.g.cs:114-122; FO4 loads that file order transposed into its rows, 0x1416B92A0, SSE as is, 0x140EDFAE0 -
    ''' both games give the same M): with x2 = x + x, y2 = y + y, z2 = z + z: M11 = 1 - ((z z2) + (y y2)), M12 = (x y2) + (w z2),
    ''' M13 = (x z2) - (w y2), M21 = (x y2) - (w z2), M22 = 1 - ((z z2) + (x x2)), M23 = (y z2) + (w x2), M31 = (x z2) + (w y2),
    ''' M32 = (y z2) - (w x2), M33 = 1 - ((y y2) + (x x2)).</summary>
    Friend Function RotationMatrix(q As EngineQuat) As Matrix33
        Dim x2 = q.X + q.X, y2 = q.Y + q.Y, z2 = q.Z + q.Z
        Return New Matrix33 With {
            .M11 = 1.0F - ((q.Z * z2) + (q.Y * y2)), .M12 = (q.X * y2) + (q.W * z2), .M13 = (q.X * z2) - (q.W * y2),
            .M21 = (q.X * y2) - (q.W * z2), .M22 = 1.0F - ((q.Z * z2) + (q.X * x2)), .M23 = (q.Y * z2) + (q.W * x2),
            .M31 = (q.X * z2) + (q.W * y2), .M32 = (q.Y * z2) - (q.W * x2), .M33 = 1.0F - ((q.Y * y2) + (q.X * x2))}
    End Function
End Module

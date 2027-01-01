Imports System.Runtime.CompilerServices
Imports NiflySharp
Imports NiflySharp.Blocks

''' <summary>THE DRAWING LAYER OF THE NODE TRANSFORMS AT REST (ola 0c parte 2, the connection; user decision 12-oct-2026, option 1 of
''' parte2 section 5): the preview draws a node with the local transform the game holds after its NiTransformControllers' first update
''' (TransformRestLaw.TransformAtRest, its time from ControllerRestLaw.ControllerTimeAtRest) instead of the one stored in the NIF. A
''' DRAWING layer: nothing here writes a block - the NIF the editors show, edit (gizmos: Wardrobe_Manager EspacioDeShape) and save keeps
''' its own transforms; the bakes and builds read the file (Transform_Class.GetGlobalTransform, SkinnedGeometry.BoneMatsBind /
''' BoneMatsPose). The render reads it through its world-transform seats - SkinningHelper.ShapeGlobalTransform, SkinningHelper.NifOwnWorld / NifOwnDrawnWorld
''' (a NIF-own bone and the skin root), EngineWorldBound and NifSceneVisibility - so the drawn vertices, the world cache (picking, mask
''' brush, scene bounds, occlusion) and the culling bounds read the same position.
''' <para>The controllers of a node: its own chain as the loaded scene has it (NifContent.LoadedOwnChain: none on a geometry Skyrim SE's loader built, au-01), in chain order - the order of the
''' engine's UpdateControllers walk, the same walk NifSceneVisibility.VisibleAtRest reads its NiVisControllers by; each
''' NiTransformController writes its valid components over the ones the earlier wrote (FO4 0x1417455BA..759, SSE 0x140F6987C..A10: the
''' translation, the rotation, |s|).</para>
''' <para>When it is evaluated: with the mesh - SkinningHelper.ExtractSkinnedGeometry and RecomputeGPUBoneMatrices of the dirty meshes
''' (and the bounds that read their result) - not on every frame; the culling bounds (NifSceneVisibility, once per NIF and frame through
''' PreviewModel.FrameSceneBounds) read it too. The node's own NIF local is read at that moment (an edit to it shows on the mesh's next
''' recompute). The stamp spares the law: what a controller writes is memoized per controller with every input TransformAtRest reads
''' (RestMemo: the controller's flags / frequency / phase / start / stop, its interpolator and pose, the data block - the key lists
''' themselves have no writer in the app, KeyFillLaw), and recomputed only when one of them changed.</para></summary>
Friend Module NodeRestLayer

    ''' <summary>What one NiTransformController writes at rest and the inputs it was computed from (the stamp).</summary>
    Private NotInheritable Class RestMemo
        Friend Flags As UShort
        Friend Frequency As Single
        Friend Phase As Single
        Friend StartTime As Single
        Friend StopTime As Single
        Friend Interp As NiInterpolator
        Friend PoseT As System.Numerics.Vector3
        Friend PoseR As System.Numerics.Quaternion
        Friend PoseS As Single
        Friend Data As NiTransformData
        Friend Rest As TransformRestLaw.TransformRest?
        Friend Hole As String
        Friend OnPath As Boolean

        Friend Function Matches(c As NiTransformController, interp As NiInterpolator, data As NiTransformData) As Boolean
            If c.Flags.Value <> Flags OrElse Not Same(c.Frequency, Frequency) OrElse Not Same(c.Phase, Phase) OrElse
               Not Same(c.StartTime, StartTime) OrElse Not Same(c.StopTime, StopTime) Then Return False
            If interp IsNot Me.Interp OrElse data IsNot Me.Data Then Return False
            Dim ti = TryCast(interp, NiTransformInterpolator)
            If ti Is Nothing Then Return True
            Dim p = ti.Transform
            Return Same(p.Translation.X, PoseT.X) AndAlso Same(p.Translation.Y, PoseT.Y) AndAlso Same(p.Translation.Z, PoseT.Z) AndAlso
                   Same(p.Rotation.X, PoseR.X) AndAlso Same(p.Rotation.Y, PoseR.Y) AndAlso Same(p.Rotation.Z, PoseR.Z) AndAlso
                   Same(p.Rotation.W, PoseR.W) AndAlso Same(p.Scale, PoseS)
        End Function

        ''' <summary>Bit equality (a NaN input equals itself: a stamp, not arithmetic).</summary>
        Private Shared Function Same(a As Single, b As Single) As Boolean
            Return BitConverter.SingleToInt32Bits(a) = BitConverter.SingleToInt32Bits(b)
        End Function
    End Class

    Private ReadOnly Memo As New ConditionalWeakTable(Of NiTransformController, RestMemo)()

    ''' <summary>pre-S7 paso 9 (F1-2, rv-36 table A): the NiNode the engine hangs <paramref name="o"/> from - <see cref="NifLinkLaw"/>, the LAST
    ''' NiNode that links it ([obj+0x28] FO4 / [obj+0x30] SSE, re_dospadres §1.3) - read from the walk's Link (<see cref="NifLinkLaw.Arbol"/>;
    ''' the layer's entry points open its scope, one Link per walk, rv-37).</summary>
    Private Function Padre(nif As Nifcontent_Class_Manolo, o As NiAVObject) As NiAVObject
        Return NifLinkLaw.EngineParentNode(nif, NifLinkLaw.Arbol(nif), o)
    End Function

    ''' <summary>pre-S7 paso 9 (F1-2, propuesta_pre_s7.md §2.5: «NodeRestLayer compone de arriba hacia abajo con Compose»): the world the
    ''' engine's update gives <paramref name="o"/> with the local <paramref name="local"/> under <paramref name="parentWorld"/> (Nothing: no
    ''' parent) - its class's UpdateWorldData (<see cref="EngineCompositor.UpdateWorldOf"/>: the three branches, a particle system's World
    ''' Space, BSValueNode's BillboardWorldZ) with the product of the NIF's game (<paramref name="sse"/>, TracedEngine). Every chain of the
    ''' layer is folded top-down through it: the root's identity local moves no bit (operator* by the identity is exact).</summary>
    Private Function MundoDeNivel(o As NiAVObject, local As Transform_Class, parentWorld As Havok.Physics.NiTransformDelMotor?,
                                  sse As Boolean?) As Havok.Physics.NiTransformDelMotor
        Return EngineCompositor.UpdateWorldOf(o, EngineCompositor.ToEngine(local), parentWorld, sse)
    End Function

    ''' <summary>pre-S7 paso 9 (F1-2, unidad 5; P5 / P5-b): one level of a DRAWN chain - a NiBillboardNode under the preview's camera
    ''' (<paramref name="camara"/>, the drawn NIF's Nifcontent_Class_Manolo.CamaraDeDibujo) turns to it, EngineCompositor.BillboardWorld (SSE
    ''' RotateToCamera 0x140F030A0 from OnVisible 0x140F041D0, FO4 0x1416DBC80 from UpdateWorldData 0x1416DBAE0 with a camera; mode = the
    ''' file's Billboard Mode, FO4 [+0x140] / SSE [+0x128] &amp; 7), and its subtree composes under the turned world (FO4 inside the update;
    ''' SSE the children's update vt+0x160 after the turn); every other level, and every level without a camera or of a NIF of no traced
    ''' game, MundoDeNivel.</summary>
    Private Function NivelDibujado(o As NiAVObject, local As Transform_Class, parentWorld As Havok.Physics.NiTransformDelMotor?,
                                   sse As Boolean?, camara As Havok.Physics.NiTransformDelMotor?) As Havok.Physics.NiTransformDelMotor
        Dim bb = TryCast(o, NiBillboardNode)
        If bb IsNot Nothing AndAlso camara.HasValue AndAlso sse.HasValue Then
            Return EngineCompositor.BillboardWorld(parentWorld, EngineCompositor.ToEngine(local), CUShort(bb.BillboardMode), camara.Value, sse.Value)
        End If
        Return MundoDeNivel(o, local, parentWorld, sse)
    End Function

    ''' <summary>The camera of the question this thread is answering (<see cref="DrawnGlobalDesde"/>), in place of the drawn NIF's for every world read to answer it;
    ''' Nothing: no question.</summary>
    <ThreadStatic> Private _camaraPreguntada As Func(Of Havok.Physics.NiTransformDelMotor?)

    ''' <summary>pre-S7 paso 9 (unidad 5): the drawn NIF's camera (Nifcontent_Class_Manolo.CamaraDeDibujo), Nothing outside a preview; the asked one inside
    ''' <see cref="DrawnGlobalDesde"/>.</summary>
    Friend Function CamaraDe(nif As Nifcontent_Class_Manolo) As Havok.Physics.NiTransformDelMotor?
        Dim f = If(_camaraPreguntada, nif?.CamaraDeDibujo)
        Return If(f Is Nothing, CType(Nothing, Havok.Physics.NiTransformDelMotor?), f())
    End Function

    ''' <summary>A CHAIN THE ACTOR DRAWS, ready to turn: what it starts from, already in the world, and each node below it with the local it is drawn with (a piece's bones, with their mount, morph
    ''' and pose; the S6f seat's steps). A step without a node is a bone of the app with none (HierarchiBone_class.NodoDelMotor).</summary>
    Friend Structure CadenaColgada
        Friend Arranque As Havok.Physics.NiTransformDelMotor?
        Friend Pasos As IReadOnlyList(Of (Nodo As NiAVObject, Local As Transform_Class))
        Friend Sse As Boolean?
    End Structure

    ''' <summary>The world of the last step of <paramref name="c"/> with its NiBillboardNodes turned to <paramref name="camara"/> (Nothing: none turns): level by level, the law of every drawn chain
    ''' (<see cref="NivelDibujado"/>); a bone without a node, by operator* (HierarchiBone_class.MundoDeNivel). <paramref name="cada"/>: each step with its world.</summary>
    Friend Function MundoDeCadena(c As CadenaColgada, camara As Havok.Physics.NiTransformDelMotor?, Optional cada As Action(Of NiAVObject, Havok.Physics.NiTransformDelMotor) = Nothing) As Havok.Physics.NiTransformDelMotor
        Dim w = c.Arranque
        For Each p In c.Pasos
            If p.Nodo Is Nothing Then
                w = EngineCompositor.UpdateWorld(w, EngineCompositor.ToEngine(p.Local), False, c.Sse)
            Else
                w = NivelDibujado(p.Nodo, p.Local, w, c.Sse, camara)
            End If
            If cada IsNot Nothing Then cada(p.Nodo, w.Value)
        Next
        Return w.Value
    End Function

    ''' <summary>The mode &amp; 7 of <paramref name="o"/> when it is a NiBillboardNode that turns (0 to 5; 6 and 7 do not); Nothing for any other.</summary>
    Friend Function ModoQueGira(o As NiAVObject) As UShort?
        Dim bb = TryCast(o, NiBillboardNode)
        If bb Is Nothing Then Return Nothing
        Dim modo = CUShort(bb.BillboardMode) And 7US
        Return If(modo < 6US, modo, CType(Nothing, UShort?))
    End Function

    ''' <summary>A step of <paramref name="c"/> turns to the camera (a chain of no traced game does not: NivelDibujado).</summary>
    Friend Function Gira(c As CadenaColgada) As Boolean
        Return c.Sse.HasValue AndAlso c.Pasos.Any(Function(p) ModoQueGira(p.Nodo).HasValue)
    End Function

    ''' <summary>pre-S7 paso 9 (unidad 5): a block of <paramref name="o"/>'s engine chain (the block and its parents) is a NiBillboardNode.</summary>
    Friend Function ChainHasBillboard(o As NiAVObject, nif As Nifcontent_Class_Manolo) As Boolean
        If o Is Nothing OrElse nif Is Nothing Then Return False
        Using NifStaticState.Ambito(nif)
            Dim cur As NiAVObject = o
            Dim vistos As New HashSet(Of NiAVObject)(ReferenceEqualityComparer.Instance)
            While cur IsNot Nothing AndAlso vistos.Add(cur)
                If TypeOf cur Is NiBillboardNode Then Return True
                cur = Padre(nif, cur)
            End While
            Return False
        End Using
    End Function

    ''' <summary><paramref name="w"/> as the engine's NiTransform, Nothing for Nothing.</summary>
    Private Function MotorDe(w As Transform_Class) As Havok.Physics.NiTransformDelMotor?
        If w Is Nothing Then Return Nothing
        Return EngineCompositor.ToEngine(w)
    End Function

    ''' <summary>What <paramref name="c"/> writes at rest (TransformRestLaw.TransformAtRest), from the memo while its inputs are the same.</summary>
    Private Function ControllerRest(nif As Nifcontent_Class_Manolo, c As NiTransformController, ByRef hole As String, ByRef onPath As Boolean) As TransformRestLaw.TransformRest?
        Dim interp = nif.GetBlock(c.Interpolator)
        Dim ti = TryCast(interp, NiTransformInterpolator)
        Dim data = If(ti Is Nothing, Nothing, nif.GetBlock(ti.Data))
        Dim m As RestMemo = Nothing
        If Memo.TryGetValue(c, m) AndAlso m.Matches(c, interp, data) Then
            hole = m.Hole
            onPath = m.OnPath
            Return m.Rest
        End If
        Dim h As String = Nothing
        Dim p As Boolean
        Dim r = TransformRestLaw.TransformAtRest(c, interp, data, h, p)
        m = New RestMemo With {.Flags = c.Flags.Value, .Frequency = c.Frequency, .Phase = c.Phase, .StartTime = c.StartTime,
                               .StopTime = c.StopTime, .Interp = interp, .Data = data, .Rest = r, .Hole = h, .OnPath = p}
        If ti IsNot Nothing Then
            m.PoseT = ti.Transform.Translation
            m.PoseR = ti.Transform.Rotation
            m.PoseS = ti.Transform.Scale
        End If
        Memo.AddOrUpdate(c, m)
        hole = h
        onPath = p
        Return r
    End Function

    ''' <summary>S5 F7f (task 4): the objects whose NiLookAtInterpolator is being evaluated on this thread (a Look At's world reads the
    ''' layer again: a cycle through Look Ats is detected here), and whether one was met.</summary>
    <ThreadStatic> Private _lookAtEnCurso As HashSet(Of NiAVObject)
    <ThreadStatic> Private _lookAtCiclo As Boolean
#If DEBUG Then
    ''' <summary>rev-L1-4 (DEBUG ONLY, no bound - rule 1): the passes of this thread's last LookAtBelowRest evaluation (each Update over the
    ''' engine's worlds, step (3)) and the size of its state set (`visto`), read and printed by ParityGate lookat-node-law [ln-below-axis] and
    ''' its corpus measurement; Release pays nothing.</summary>
    <ThreadStatic> Friend GateLookAtPasadas As Integer
    <ThreadStatic> Friend GateLookAtVisto As Integer
#End If

    ''' <summary>S5 F7f (task 4, user decision D-S5-12; out\s5f7f\re_lookat\re_lookat.md 3): what the NiTransformController
    ''' <paramref name="tc"/> of <paramref name="o"/> with a NiLookAtInterpolator writes in the steady frame - TransformRestLaw.TransformAtRest
    ''' over the DRAWN worlds (3.3: the law over the drawn worlds of the parent and of the Look At, stable from the second frame for a Look At on
    ''' another branch or an ancestor). The parent's: DrawnGlobal of o's parent from <paramref name="origin"/> (Remounted: the mount's parent,
    ''' SkinningHelper.MountParentWorld; no parent: none); the Look At's: its DrawnGlobal translation; the object's local translation at the
    ''' update: <paramref name="localT"/> / <paramref name="localS"/>, what its earlier controllers wrote over its base local. The Look At = the
    ''' object itself: d = 0 (identity). S5 F7g (out\s5f7g\verif_lookat\verif_lookat.md): the Look At's translation without its rotation
    ''' (LookTargetTranslation: no false cycle between Look Ats that look at each other); a Look At below the object: its |d| does not turn
    ''' with the object, so below 0.001 the identity path is a value, else LookAtBelowRest (S5 F7h: on its axis, the pass iterated from the
    ''' first update's state; off it, or a period above 1, a hole); a cycle where an object depends on another's rotation: a
    ''' hole (the engine's pass iterates to a fixed point or alternates). The game is the NIF's (TracedEngine).</summary>
    Private Function LookAtRest(o As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin, tc As NiTransformController,
                                li As NiLookAtInterpolator, localT As System.Numerics.Vector3, localS As Single, ByRef hole As String,
                                Optional cp As ConnectPointMount = Nothing) As TransformRestLaw.TransformRest?
        Dim look = If(li.LookAt Is Nothing OrElse li.LookAt.Index < 0, Nothing, nif.GetBlock(Of NiAVObject)(li.LookAt.Index))
        Dim mismo = look IsNot Nothing AndAlso look Is o
        Dim debajo = look IsNot Nothing AndAlso Not mismo AndAlso IsBelow(look, o, nif)
#If DEBUG Then
        ' ParityGate lookat-node-law directed mutant: every Look At below the object a hole (F7f-B's law)
        If debajo AndAlso Fo4GBufferConstants.GateMutantOn("lookat-below-hole") Then
            hole = "NiLookAtInterpolator: its Look At is below the object it turns: not determinable"
            Return Nothing
        End If
#End If
        Dim motor = NifSceneVisibility.TracedEngine(nif)
        If Not motor.HasValue Then
            hole = "NiLookAtInterpolator in a NIF of no traced game: not determinable"
            Return Nothing
        End If
        If _lookAtEnCurso Is Nothing Then _lookAtEnCurso = New HashSet(Of NiAVObject)(ReferenceEqualityComparer.Instance)
        If Not _lookAtEnCurso.Add(o) Then
            _lookAtCiclo = True
            hole = "NiLookAtInterpolator: a cycle through Look Ats where an object depends on another's rotation - the engine's pass reaches a fixed point or alternates (out\s5f7g\verif_lookat 3b), an iteration the law does not bound: not determinable"
            Return Nothing
        End If
        Dim cicloAntes = _lookAtCiclo
        _lookAtCiclo = False
        Try
            ' S5 F7g: in a model a connect point hangs (cp), the parent's and the Look At's worlds are that mount's (LookParentWorld).
            Dim parW = LookParentWorld(o, nif, origin, cp)
            Dim lookT As System.Numerics.Vector3? = Nothing
            If debajo Then
                ' S5 F7g (out\s5f7g\verif_lookat\verif_lookat.md 2): a Look At below the object. The Update reads its world of the previous
                ' pass (controllers -&gt; world -&gt; children, FO4 0x1416BF029 -&gt; 0x1416BF046 -&gt; 0x1416BF0AC, SSE 0x140EE2509 -&gt; 0x140EE2526
                ' -&gt; 0x140EE258C), which turns with the object; |d| does not (d = the object's rotation of c, c the Look At in the object's
                ' space): |d|^2 not &gt;= 0.001 takes the identity path every frame (FO4 0x14175DED7 / SSE 0x140F8079D) - a value. Else, away from the
                ' axis no fixed point, on it the direction of the first update iterated (LookAtBelowRest, S5 F7h: its initial state traced).
                Dim oI As New Transform_Class With {.Translation = localT, .Scale = localS}
                ' pre-S7 paso 9 (F1-2): X's world as the engine's update makes it, top-down - o's with oI under its parent's, then each block of
                ' the chain below with its drawn local (MundoDeNivel), not the app's ComposeTransforms bottom-up.
                Dim xE = MundoDeNivel(o, oI, MotorDe(parW), motor)
                For Each nivel In LocalesDebajo(look, o, nif, origin, cp)
                    xE = MundoDeNivel(nivel.Obj, nivel.Local, xE, motor)
                Next
                Dim xW = EngineCompositor.FromEngine(xE)
                If Not TransformRestLaw.LookAtIdentityPath(TransformRestLaw.LookAtDistance2(xW.Translation - TransformRestLaw.LookAtPosition(parW, localT))) Then
                    ' S5 F7h (out\s5f7h\re_lookat_init\re_lookat_init.md 2.6 / 3; verif_lookat 2.3): off the identity path.
                    Return LookAtBelowRest(o, look, nif, origin, tc, li, localT, localS, cp, motor.Value, hole)
                End If
                lookT = xW.Translation
            ElseIf look IsNot Nothing AndAlso Not mismo Then
                lookT = LookTargetTranslation(look, nif, origin, cp, hole)
#If DEBUG Then
                ' ParityGate lookat-node-law directed mutant: the Look At's whole drawn world (F7f-B's law: its rotation evaluated, a false cycle)
                If Fo4GBufferConstants.GateMutantOn("lookat-false-cycle") Then lookT = If(cp IsNot Nothing, ConnectPointWorld(look, nif, cp), DrawnGlobal(look, nif, origin)).Translation
#End If
                If Not lookT.HasValue Then Return Nothing
            End If
            If _lookAtCiclo Then
                hole = "NiLookAtInterpolator: a cycle through Look Ats where an object depends on another's rotation - the engine's pass reaches a fixed point or alternates (out\s5f7g\verif_lookat 3b), an iteration the law does not bound: not determinable"
                Return Nothing
            End If
            Dim inp As New TransformRestLaw.LookAtInputs With {.Nif = nif, .LookT = lookT, .LookIsSelf = mismo, .Parent = parW, .LocalT = localT, .IsSse = motor.Value}
            Dim enCamino As Boolean
            Return TransformRestLaw.TransformAtRest(tc, li, Nothing, hole, enCamino, inp)
        Finally
            _lookAtEnCurso.Remove(o)
            _lookAtCiclo = _lookAtCiclo OrElse cicloAntes
        End Try
    End Function

    ''' <summary>The drawn world of <paramref name="o"/>'s parent the Look At law reads ([obj+0x28]): a connect point's mount
    ''' (<paramref name="cp"/>: ConnectPointWorld; the root's parent is the point's parent P); Remounted: the mount's parent
    ''' (SkinningHelper.MountParentWorld); else DrawnGlobal of the parent from <paramref name="origin"/>; no parent: none.</summary>
    Private Function LookParentWorld(o As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin,
                                     cp As ConnectPointMount) As Transform_Class
        Dim par = Padre(nif, o)
        If cp IsNot Nothing Then Return If(par Is Nothing, cp.ParentWorld, ConnectPointWorld(par, nif, cp))
        If origin = GameAttachLaw.NifChainOrigin.Remounted Then Return SkinningHelper.MountParentWorld()
        Return If(par Is Nothing, Nothing, DrawnGlobal(par, nif, origin))
    End Function

    ''' <summary>S5 F7h (out\s5f7h\re_lookat_init\re_lookat_init.md; out\s5f7g\verif_lookat\verif_lookat.md 2.3): the steady value of the
    ''' NiLookAtInterpolator of <paramref name="o"/> whose Look At <paramref name="look"/> is BELOW it, off the identity path. Each pass the
    ''' Update reads X's world of the previous pass (controllers -&gt; world -&gt; children), so the rotation turns X with it:
    ''' (1) c = X in o's space (the chain's drawn locals). The new axis is +-dir(d) and the angle between c and the axis's row stays: only
    ''' with c ON the axis of Flags ((Flags &gt;&gt; 1) And 3; bit 0 set: +axis, clear: -axis, the row n of 0x14175E09A..0A0 / its sign) is there a
    ''' fixed point; c on the axis with the other sign turns 180 degrees each pass (period 2); anywhere else the axis turns each pass and
    ''' never repeats (verif_lookat 2.2 / 2.3): both holes with the reason. Axis 3: the Update's own hole (one evaluation).
    ''' (2) On the axis the value is the direction of the FIRST update, iterated: the initial state of [X+0xA0] (re_lookat_init 2.6) is the
    ''' ctor's world (T = 0, 0x1416C91F0 / 0x140EE10B0) when the first pass that runs controllers is the animation start of Load3D on a root
    ''' with a NiControllerManager (Fallout 4 0x14051120B: any controller of the root's list, 0x1417308B0 - and not a BSFadeNode root, whose
    ''' InitFade 0x14217E2EE, with the file's byte 0x142F97304 = 1, runs a world-only pass first; Skyrim SE 0x1402EF344: the root's FIRST
    ''' controller, 0x1402EF1A8, RTTI 0x14331DD58), else "pre" (a world-only pass with the locals of that moment before it: Fallout 4
    ''' 0x14051138C / 0x14217E2EE, Skyrim SE 0x1402EF47D; an actor's piece: the attach's world-only pass, Fallout 4 0x14035D98D, Skyrim SE
    ''' 0x1403C535E): X's world composed of the base locals (no controller written yet). The actor's path is taken by a piece the app mounts
    ''' on an actor - a connect point's mount, or a chain origin that is not the file's. rev-102: every other block takes the reference's path
    ''' above, and that includes an actor's piece whose chain origin IS the file's - a head part, a shape of the skeleton's tree: their initial
    ''' state is NOT TRACED (re_lookat_init traces the reference's start and the attach's world-only pass of a mounted piece only; 0 cases in
    ''' both corpora, pendientes_cierre_s5 28 (a)).
    ''' (3) The pass, repeated until a state repeats (exact: the state is the rotation's bits, a finite set; no bound): the Update over the
    ''' engine's worlds composed top down node by node (Fallout 4 0x140344820, Skyrim SE 0x1403059A0: Havok.Physics.ConjuntoDeTransforms.
    ''' ComponerNiTransform, the same products - re_lookat_init 3), then o's world with what it wrote and X's under it. Period 1: that value
    ''' (what the game draws from that frame on); period p &gt; 1: the engine alternates between p values - a hole with that reason.</summary>
    Private Function LookAtBelowRest(o As NiAVObject, look As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin,
                                     tc As NiTransformController, li As NiLookAtInterpolator, localT As System.Numerics.Vector3, localS As Single,
                                     cp As ConnectPointMount, isSse As Boolean, ByRef hole As String) As TransformRestLaw.TransformRest?
        Const Motivo As String = "NiLookAtInterpolator: its Look At is below the object it turns"
        ' the chain from o's child down to X: each block's drawn local and its base local (top-down)
        Dim drawn = LocalesDebajo(look, o, nif, origin, cp)
        Dim base As New List(Of (Obj As NiAVObject, Local As Transform_Class))
        For Each nivel In drawn
            Dim bc = False
            base.Add((nivel.Obj, If(If(cp IsNot Nothing, ConnectPointBaseLocal(nivel.Obj, nif, cp, bc), BaseLocal(nivel.Obj, nif, origin, bc)), New Transform_Class())))
        Next
        ' pre-S7 paso 9 (F1-2): the products are the NIF's game's operator* (EngineCompositor.Compose: Skyrim SE without Fallout 4's +0,0),
        ' not Fallout 4's for both
        Dim componer = Function(w As Havok.Physics.NiTransformDelMotor?, l As Transform_Class) As Havok.Physics.NiTransformDelMotor
                           Return If(w.HasValue, EngineCompositor.Compose(w.Value, EngineCompositor.ToEngine(l), isSse), EngineCompositor.ToEngine(l))
                       End Function
        ' (1) c in o's space, and the axis of Flags
        Dim c As Havok.Physics.NiTransformDelMotor? = Nothing
        For Each nivel In drawn : c = componer(c, nivel.Local) : Next
        Dim fl = CInt(li.Flags)
        Dim eje = (fl >> 1) And 3
        If eje <> 3 Then
            Dim ct = c.Value.ATransform().Translation
            Dim cv = {ct.X, ct.Y, ct.Z}
            Dim enEje = True
            For k = 0 To 2
                If k <> eje AndAlso cv(k) <> 0.0F Then enEje = False
            Next
            If Not enEje OrElse cv(eje) = 0.0F OrElse Single.IsNaN(cv(eje)) Then
                hole = $"{Motivo}, off its axis: the engine turns the axis toward the Look At's previous place each frame and never repeats (verif_lookat 2.3): not determinable"
                Return Nothing
            End If
            If (cv(eje) > 0.0F) <> ((fl And 1) <> 0) Then
                hole = $"{Motivo}, on its axis with the other sign: the engine turns it 180 degrees each frame, alternating between 2 values (verif_lookat 2.3): not determinable"
                Return Nothing
            End If
        End If
        ' the parent's engine world (top down from the root; a connect point's P, or the biped's mount parent, above)
        Dim par = Padre(nif, o)
        Dim parE As Havok.Physics.NiTransformDelMotor? = Nothing
        If cp IsNot Nothing Then parE = EngineCompositor.ToEngine(cp.ParentWorld)
        If cp Is Nothing AndAlso origin = GameAttachLaw.NifChainOrigin.Remounted Then parE = EngineCompositor.ToEngine(SkinningHelper.MountParentWorld())
        If par IsNot Nothing AndAlso Not (cp Is Nothing AndAlso origin = GameAttachLaw.NifChainOrigin.Remounted) Then
            Dim arriba As New List(Of NiAVObject)
            Dim a As NiAVObject = par
            While a IsNot Nothing
                arriba.Insert(0, a)
                a = Padre(nif, a)
            End While
            For Each n In arriba
                Dim driven = False, ch = False
                Dim h As String = Nothing, onPath As String = Nothing
                ' pre-S7 paso 9 (F1-2): each ancestor's world by its class's UpdateWorldData (MundoDeNivel)
                parE = MundoDeNivel(n, If(DrawnLocalOf(n, nif, origin, driven, h, onPath, ch, cp), New Transform_Class()), parE, isSse)
            Next
        End If
        Dim parT = If(parE.HasValue, parE.Value.ATransform(), Nothing)
        Dim mundoDeX = Function(oLocal As Transform_Class, cadena As List(Of (Obj As NiAVObject, Local As Transform_Class))) As System.Numerics.Vector3
                           Dim w = MundoDeNivel(o, oLocal, parE, isSse)
                           For Each nivel In cadena : w = MundoDeNivel(nivel.Obj, nivel.Local, w, isSse) : Next
                           Return w.ATransform().Translation
                       End Function
        ' (2) the initial state - the actor's path for a mounted piece; the reference's path for every other block, a head part or a shape of
        ' the skeleton's tree included (their initial state NOT TRACED: rev-102, see the summary)
        Dim caminoDelActor = cp IsNot Nothing OrElse origin <> GameAttachLaw.NifChainOrigin.File
        Dim ctor = False
        If Not caminoDelActor Then
            Dim raiz = TryCast(GameAttachLaw.ModelRoot(nif), NiNode)
            Dim ctrls = nif.LoadedOwnChain(raiz)
            If isSse Then
                ctor = ctrls.Count > 0 AndAlso TypeOf ctrls(0) Is NiControllerManager
            Else
                ctor = raiz IsNot Nothing AndAlso Not NifSceneVisibility.IsGeometryListClass(raiz) AndAlso ctrls.Any(Function(x) TypeOf x Is NiControllerManager)
            End If
        End If
#If DEBUG Then
        ' ParityGate lookat-node-law [ln-below-axis] directed mutant: every first update from the ctor's world
        If Fo4GBufferConstants.GateMutantOn("lookat-init-ctor") Then ctor = True
#End If
        Dim lookT As System.Numerics.Vector3
        If ctor Then
            lookT = New System.Numerics.Vector3(0.0F, 0.0F, 0.0F)
        Else
            Dim bo = False
            Dim oBase = If(If(cp IsNot Nothing, ConnectPointBaseLocal(o, nif, cp, bo), BaseLocal(o, nif, origin, bo)), New Transform_Class())
            lookT = mundoDeX(oBase, base)
        End If
        ' (3) the passes until a state repeats
        Dim visto As New Dictionary(Of String, Integer)(StringComparer.Ordinal)
        Dim estados As New List(Of TransformRestLaw.TransformRest)
#If DEBUG Then
        GateLookAtPasadas = 0 : GateLookAtVisto = 0
#End If
        Do
#If DEBUG Then
            GateLookAtPasadas += 1
#End If
            Dim inp As New TransformRestLaw.LookAtInputs With {.Nif = nif, .LookT = lookT, .LookIsSelf = False, .Parent = parT, .LocalT = localT, .IsSse = isSse}
            Dim enCamino As Boolean
            Dim h As String = Nothing
            Dim r = TransformRestLaw.TransformAtRest(tc, li, Nothing, h, enCamino, inp)
            If Not r.HasValue OrElse Not r.Value.Rotation.HasValue Then hole = h : Return r
            Dim m = r.Value.Rotation.Value
            Dim clave = String.Join(",", {m.M11, m.M12, m.M13, m.M21, m.M22, m.M23, m.M31, m.M32, m.M33}.Select(Function(v) BitConverter.SingleToInt32Bits(v).ToString("X8")))
            Dim desde As Integer
            If visto.TryGetValue(clave, desde) Then
                Dim periodo = estados.Count - desde
                If periodo = 1 Then Return estados(desde)
                hole = $"{Motivo}, on its axis: from its first update ({If(ctor, "the ctor's world", "the locals before the controllers")}) the engine alternates between {periodo} values (re_lookat_init 4): not determinable"
                Return Nothing
            End If
            visto(clave) = estados.Count
#If DEBUG Then
            GateLookAtVisto = visto.Count
#End If
            estados.Add(r.Value)
            Dim oLocal As New Transform_Class With {.Rotation = m, .Translation = If(r.Value.Translation, localT), .Scale = If(r.Value.Scale, localS)}
            lookT = mundoDeX(oLocal, drawn)
        Loop
    End Function

    ''' <summary>Is <paramref name="x"/> below <paramref name="o"/> (a descendant)?</summary>
    Private Function IsBelow(x As NiAVObject, o As NiAVObject, nif As Nifcontent_Class_Manolo) As Boolean
        Dim a = Padre(nif, x)
        While a IsNot Nothing
            If a Is o Then Return True
            a = Padre(nif, a)
        End While
        Return False
    End Function

    ''' <summary>pre-S7 paso 9 (F1-2): the blocks from <paramref name="o"/>'s child down to <paramref name="x"/> with their drawn locals,
    ''' TOP-DOWN (the order the engine's update composes them; the callers fold them with <see cref="MundoDeNivel"/> or operator*).</summary>
    Private Function LocalesDebajo(x As NiAVObject, o As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin,
                                   cp As ConnectPointMount) As List(Of (Obj As NiAVObject, Local As Transform_Class))
        Dim r As New List(Of (Obj As NiAVObject, Local As Transform_Class))
        Dim cur As NiAVObject = x
        While cur IsNot Nothing AndAlso cur IsNot o
            Dim driven = False, baseChanged = False
            Dim h As String = Nothing, onPath As String = Nothing
            r.Insert(0, (cur, If(DrawnLocalOf(cur, nif, origin, driven, h, onPath, baseChanged, cp), New Transform_Class())))
            cur = Padre(nif, cur)
        End While
        Return r
    End Function

    ''' <summary>S5 F7g (out\s5f7g\verif_lookat\verif_lookat.md 3a): the Look At's world translation the Update reads ([look+0xA0], FO4
    ''' 0x14175DC57..C69, SSE 0x140F80599..5BD): its parent's world applied to its own drawn translation, t = ((t_local R_parent) s_parent) +
    ''' t_parent - without its own rotation or scale. So a Look At that has its own NiLookAtInterpolator (two siblings looking at each other)
    ''' is read without evaluating its rotation (DrawnTranslation): no false cycle. Nothing with the reason in <paramref name="hole"/>.</summary>
    Private Function LookTargetTranslation(look As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin,
                                           cp As ConnectPointMount, ByRef hole As String) As System.Numerics.Vector3?
        Dim t = DrawnTranslation(look, nif, origin, cp, hole)
        If Not t.HasValue Then Return Nothing
        Dim parW = LookParentWorld(look, nif, origin, cp)
        If parW Is Nothing Then Return t.Value
        ' pre-S7 paso 9 (F1-2): the translation of the engine's operator* of the NIF's game (its T does not read the local's R or S)
        Return EngineCompositor.FromEngine(EngineCompositor.Compose(EngineCompositor.ToEngine(parW),
                                           EngineCompositor.ToEngine(New Transform_Class With {.Translation = t.Value}),
                                           NifSceneVisibility.TracedEngine(nif))).Translation
    End Function

    ''' <summary>S5 F7g: the blocks whose translation is being evaluated on this thread (DrawnTranslation; a cycle through Look Ats'
    ''' translations is detected here).</summary>
    <ThreadStatic> Private _trasEnCurso As HashSet(Of NiAVObject)

    ''' <summary>S5 F7g: the translation <paramref name="o"/> is drawn with - its base local's, with each NiTransformController of its chain
    ''' writing its translation at rest (DrawnLocalOf's order) - without evaluating a rotation that does not reach it. A NiLookAtInterpolator
    ''' writes its translation only when its Update is valid (TransformRestLaw.LookAtAtRest); that validity depends on its own Look At only
    ''' through the roll child (asked only off the identity path, 0x14175E219 / 0x140F80A4F) or the axis 3 (off the identity path, a
    ''' hole): without both the Update's translation is the same on any path (read on the identity path), with either its Look At's
    ''' translation is read (LookTargetTranslation) - a cycle there is a hole.</summary>
    Private Function DrawnTranslation(o As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin,
                                      cp As ConnectPointMount, ByRef hole As String) As System.Numerics.Vector3?
        Dim baseChanged = False
        Dim local = If(cp IsNot Nothing, ConnectPointBaseLocal(o, nif, cp, baseChanged), BaseLocal(o, nif, origin, baseChanged))
        If local Is Nothing Then Return New System.Numerics.Vector3()
        Dim t = local.Translation
        Dim grafo = SseOwnGraphLaw.TransformWriteOf(nif, o)
        If Not nif.HasLoadedOwnChain(o) AndAlso grafo Is Nothing Then Return t                 ' the loaded scene's chain (au-01)
        If _trasEnCurso Is Nothing Then _trasEnCurso = New HashSet(Of NiAVObject)(ReferenceEqualityComparer.Instance)
        If Not _trasEnCurso.Add(o) Then
            hole = "NiLookAtInterpolator: a cycle through Look Ats' translations (each read through the other's roll or axis 3) - the engine's pass reaches a fixed point or alternates, an iteration the law does not bound: not determinable"
            Return Nothing
        End If
        Try
            Dim motor = NifSceneVisibility.TracedEngine(nif)
            Dim cadena = nif.LoadedOwnChain(o)
            If grafo IsNot Nothing AndAlso Not cadena.Contains(grafo.Controller) AndAlso grafo.Rest?.Translation IsNot Nothing Then t = grafo.Rest.Value.Translation.Value
            For Each c In cadena
                If grafo IsNot Nothing AndAlso c Is grafo.Controller AndAlso grafo.Rest?.Translation IsNot Nothing Then t = grafo.Rest.Value.Translation.Value
                Dim tc = TryCast(c, NiTransformController)
                If tc Is Nothing Then Continue For
                Dim h As String = Nothing
                Dim p As Boolean
                Dim li = TryCast(nif.GetBlock(tc.Interpolator), NiLookAtInterpolator)
                Dim r As TransformRestLaw.TransformRest?
                If li Is Nothing Then
                    r = ControllerRest(nif, tc, h, p)
                Else
                    If Not motor.HasValue Then Continue For
                    Dim look = If(li.LookAt Is Nothing OrElse li.LookAt.Index < 0, Nothing, nif.GetBlock(Of NiAVObject)(li.LookAt.Index))
                    If look Is Nothing Then Continue For                                 ' no Look At: nothing written (0x14175DBDB..DC0C)
                    Dim pideLook = (li.Interpolator_Roll IsNot Nothing AndAlso li.Interpolator_Roll.Index >= 0) OrElse ((CInt(li.Flags) >> 1) And 3) = 3
                    Dim inp As New TransformRestLaw.LookAtInputs With {.Nif = nif, .Parent = LookParentWorld(o, nif, origin, cp), .LocalT = t, .IsSse = motor.Value}
                    If Not pideLook OrElse look Is o Then
                        inp.LookIsSelf = True
                    ElseIf IsBelow(look, o, nif) Then
                        hole = $"{If(o.Name?.String, "")}: NiLookAtInterpolator: its translation depends on a Look At below it (through its roll or axis 3): not determinable"
                        Return Nothing
                    Else
                        inp.LookT = LookTargetTranslation(look, nif, origin, cp, h)
                        If Not inp.LookT.HasValue Then hole = h : Return Nothing
                    End If
                    Dim enCamino As Boolean
                    r = TransformRestLaw.TransformAtRest(tc, li, Nothing, h, enCamino, inp)
                End If
                If h IsNot Nothing AndAlso Not r.HasValue Then Continue For
                If r.HasValue AndAlso r.Value.Translation.HasValue Then t = r.Value.Translation.Value
            Next
            Return t
        Finally
            _trasEnCurso.Remove(o)
        End Try
    End Function

    ''' <summary>The local transform <paramref name="o"/> is drawn with: its base local (BaseLocal: the NIF local, or what the biped writes
    ''' over it for <paramref name="origin"/>) with each component a NiTransformController of its chain writes at rest.
    ''' <paramref name="driven"/> = some controller of the chain writes a component; <paramref name="hole"/> gets the reason a controller of
    ''' the chain is not determinable (its components are not written); <paramref name="onPath"/> the block's name when one of its
    ''' controllers is a path controller at rest (TransformRestLaw.TransformAtRest: nothing written, the file's position stays). Nothing
    ''' when the block is not a NiNode or a shape. <paramref name="cambio"/> (rev-100, user decision D-S5-22): a component some controller
    ''' writes differs IN BITS from the file's local of the block (the notice's rule, NoteDriven; <paramref name="driven"/> keeps governing
    ''' what is drawn).</summary>
    Friend Function DrawnLocal(o As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin, ByRef driven As Boolean,
                               ByRef hole As String, Optional ByRef onPath As String = Nothing, Optional ByRef cambio As Boolean = False) As Transform_Class
        Dim baseChanged = False
        Using NifStaticState.Ambito(nif)                                                             ' pre-S7 paso 9: one Link for the walk (rv-37)
            Return DrawnLocalOf(o, nif, origin, driven, hole, onPath, baseChanged, cambio:=cambio)
        End Using
    End Function

    ''' <summary>S5 F2 P1 (L1, propuesta_raiz.md 3 / 5.1): the local of <paramref name="o"/> before its controllers' rest layer. The NIF
    ''' local, except where the biped writes it (GameAttachLaw.NifChainOrigin): MountedRoot / MountedFadeRoot, the NIF's root (ModelRoot)
    ''' takes the identity (Fallout 4 0x14035A3EC..441, Skyrim SE 0x1402199CE..A14); MountedFadeRoot, a direct child of the root takes
    ''' translation 0 with its rotation and scale (S6e, 0x14021D26B..28F). Its controllers write after, at their update, so they go on top
    ''' (L1: the rest layer of its own controllers on top). <paramref name="changed"/> = the base differs in bits from the NIF local.</summary>
    Private Function BaseLocal(o As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin, ByRef changed As Boolean) As Transform_Class
        Dim local As Transform_Class
        Dim sh = TryCast(o, INiShape)
        If sh IsNot Nothing Then
            local = New Transform_Class(sh)
            ' The load's local (EngineLoadedGeometry.ResetsSkinnedLocal: a Fallout 4 geometry with a skin keeps the identity from its link on).
            If EngineLoadedGeometry.ResetsSkinnedLocal(o, nif) Then
                changed = Not IsIdentityBits(local)
                Return New Transform_Class()
            End If
        Else
            Dim n = TryCast(o, NiNode)
            If n Is Nothing Then Return Nothing
            local = New Transform_Class(n)
        End If
        If origin = GameAttachLaw.NifChainOrigin.ArtObject Then
            If Not ArtObjectLaw.IsHungNode(nif, o) Then Return local
            changed = Not IsIdentityBits(local)
            Return New Transform_Class()
        End If
        If origin <> GameAttachLaw.NifChainOrigin.MountedRoot AndAlso origin <> GameAttachLaw.NifChainOrigin.MountedFadeRoot Then Return local
        Dim root = GameAttachLaw.ModelRoot(nif)
        If o Is root Then
            Dim keepFile = False
#If DEBUG Then
            ' ParityGate worn-root-law directed mutants: the root keeps its file local / its controllers write over the file local
            If Fo4GBufferConstants.GateMutantOn("wr-root-file-local") Then keepFile = True
            If Fo4GBufferConstants.GateMutantOn("wr-root-ctrl-over-file") AndAlso o.Controller IsNot Nothing AndAlso Not o.Controller.IsEmpty() Then keepFile = True
#End If
            If keepFile Then Return local
            changed = Not IsIdentityBits(local)
            Return New Transform_Class()
        End If
        If origin = GameAttachLaw.NifChainOrigin.MountedFadeRoot AndAlso root IsNot Nothing AndAlso Padre(nif, o) Is root Then
            Dim t = local.Translation
            changed = BitConverter.SingleToInt32Bits(t.X) <> 0 OrElse BitConverter.SingleToInt32Bits(t.Y) <> 0 OrElse BitConverter.SingleToInt32Bits(t.Z) <> 0
            local.Translation = New System.Numerics.Vector3(0.0F, 0.0F, 0.0F)
        End If
        Return local
    End Function

    ''' <summary>The identity in bits (rotation 1 / +0, translation +0, scale 1): the local whose composition gives the file's world unchanged.</summary>
    Private Function IsIdentityBits(t As Transform_Class) As Boolean
        Dim b = Function(v As Single, want As Single) BitConverter.SingleToInt32Bits(v) = BitConverter.SingleToInt32Bits(want)
        Dim r = t.Rotation
        Return b(r.M11, 1.0F) AndAlso b(r.M12, 0.0F) AndAlso b(r.M13, 0.0F) AndAlso b(r.M21, 0.0F) AndAlso b(r.M22, 1.0F) AndAlso
               b(r.M23, 0.0F) AndAlso b(r.M31, 0.0F) AndAlso b(r.M32, 0.0F) AndAlso b(r.M33, 1.0F) AndAlso
               b(t.Translation.X, 0.0F) AndAlso b(t.Translation.Y, 0.0F) AndAlso b(t.Translation.Z, 0.0F) AndAlso b(t.Scale, 1.0F)
    End Function

    ''' <summary>S5 F7g (out\s5f7g\re_skinbound\re_skinbound.md 1.4): the local of <paramref name="o"/> before its controllers' rest layer in a
    ''' model Fallout 4's connect point hangs with Skinned = 1 (GameAttachLaw.Fo4ConnectPointSkin.UnderPoint): the model's root (the clone)
    ''' takes the identity (CP3, 0x14186E442..4C6: [0x143448460..49C], written by the static init 0x140184FD0); every direct child of the
    ''' root takes the point's transform (CP4, 0x14186E3C0..438: [clone+0x128], count [clone+0x132]); any other block keeps its NIF local.
    ''' The mount writes before the controllers' update, so they go on top (DrawnLocalOf).</summary>
    Private Function ConnectPointBaseLocal(o As NiAVObject, nif As Nifcontent_Class_Manolo, cp As ConnectPointMount,
                                           ByRef changed As Boolean) As Transform_Class
        Dim fileLocal = BaseLocal(o, nif, GameAttachLaw.NifChainOrigin.File, changed)
        If fileLocal Is Nothing Then Return Nothing
        Dim root = GameAttachLaw.ModelRoot(nif)
        If o Is root Then changed = Not IsIdentityBits(fileLocal) : Return New Transform_Class()
        If root IsNot Nothing AndAlso Padre(nif, o) Is root Then
            changed = True
            Return CopyOf(cp.PointLocal)
        End If
        Return fileLocal
    End Function

    ''' <summary>A new Transform_Class with the bits of <paramref name="t"/> (the layer writes its controllers' components over the copy).</summary>
    Private Function CopyOf(t As Transform_Class) As Transform_Class
        Return New Transform_Class With {.Rotation = t.Rotation, .Translation = t.Translation, .Scale = t.Scale}
    End Function

    ''' <summary>S5 F7g (re_skinbound.md 1.6): THE WORLD of <paramref name="o"/> in a model Fallout 4's connect point hangs with Skinned = 1:
    ''' the point's parent P (<paramref name="cp"/>.ParentWorld, 0x14186E32A: P-&gt;AttachChild(clone)) x the chain from the root down, each
    ''' block's local by ConnectPointBaseLocal with its controllers' rest on top - composed as the layer composes every chain
    ''' (pre-S7 paso 9: top-down by the engine's update, MundoDeNivel). EngineWorldBound.WorldBound's geometry world and skin root of an
    ''' UnderPoint geometry.</summary>
    Friend Function ConnectPointWorld(o As NiAVObject, nif As Nifcontent_Class_Manolo, cp As ConnectPointMount) As Transform_Class
        If o Is Nothing OrElse nif Is Nothing OrElse cp Is Nothing Then Return Nothing
        Using NifStaticState.Ambito(nif)
            ' pre-S7 paso 9 (F1-2): the chain up by the engine's parents, then folded TOP-DOWN from P's world, each level by its class's
            ' UpdateWorldData (MundoDeNivel) - the engine's update, not the app's ComposeTransforms bottom-up
            Dim cadena As New List(Of (Obj As NiAVObject, Local As Transform_Class))
            Dim cur As NiAVObject = o
            While cur IsNot Nothing
                Dim driven = False, baseChanged = False
                Dim hole As String = Nothing, onPath As String = Nothing
                Dim local = DrawnLocalOf(cur, nif, GameAttachLaw.NifChainOrigin.File, driven, hole, onPath, baseChanged, cp)
                If local Is Nothing Then Exit While
                cadena.Insert(0, (cur, local))
                cur = Padre(nif, cur)
            End While
            If cadena.Count = 0 Then Return Nothing
            Dim sse = NifSceneVisibility.TracedEngine(nif)
            Dim camara = CamaraDe(nif)
            Dim w = MotorDe(cp.ParentWorld)
            For Each nivel In cadena
                w = NivelDibujado(nivel.Obj, nivel.Local, w, sse, camara)
            Next
            Return EngineCompositor.FromEngine(w.Value)
        End Using
    End Function

    ''' <summary>S5 F7g (re_skinbound.md 1.4): the world of a geometry Fallout 4's connect point re-skins (GameAttachLaw.Fo4ConnectPointSkin.
    ''' Remounted): hung from R (0x141870AE4; R = the actor's root, SkinningHelper.MountParentWorld) with its local the identity and its own
    ''' controllers' rest on top. The identity is the load's (BaseLocal -&gt; EngineLoadedGeometry.ResetsSkinnedLocal): the re-skin calls the
    ''' same SetSkinInstance (0x141870A42 -&gt; 0x1416D5A70) the load already called, and Fo4ConnectPointSkinOf asks the same resolved skin.</summary>
    Friend Function ConnectPointRemountedWorld(o As NiAVObject, nif As Nifcontent_Class_Manolo) As Transform_Class
        If o Is Nothing OrElse nif Is Nothing Then Return Nothing
        Dim driven = False, baseChanged = False
        Dim hole As String = Nothing, onPath As String = Nothing
        Using NifStaticState.Ambito(nif)
            Dim local = DrawnLocalOf(o, nif, GameAttachLaw.NifChainOrigin.Remounted, driven, hole, onPath, baseChanged)
            If local Is Nothing Then Return Nothing
            ' pre-S7 paso 9 (F1-2): R's world x the local by o's UpdateWorldData (MundoDeNivel), the NIF's game's operator*
            Return EngineCompositor.FromEngine(MundoDeNivel(o, local, MotorDe(SkinningHelper.MountParentWorld()), NifSceneVisibility.TracedEngine(nif)))
        End Using
    End Function

    ''' <summary>DrawnLocal with <paramref name="baseChanged"/> = BaseLocal's changed. <paramref name="cp"/> (S5 F7g): the block is in a model a
    ''' connect point hangs (ConnectPointBaseLocal); <paramref name="baseOverride"/>: the base local the mount writes (a copy is taken).
    ''' <paramref name="cambio"/> (rev-100): set when a written component differs in bits from the file's local (DifiereDelArchivo).</summary>
    Private Function DrawnLocalOf(o As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin, ByRef driven As Boolean,
                                  ByRef hole As String, ByRef onPath As String, ByRef baseChanged As Boolean,
                                  Optional cp As ConnectPointMount = Nothing, Optional baseOverride As Transform_Class = Nothing,
                                  Optional ByRef cambio As Boolean = False) As Transform_Class
        Dim escritoT = False, escritoR = False, escritoS = False
        Dim local As Transform_Class
        If baseOverride IsNot Nothing Then
            If TryCast(o, INiShape) Is Nothing AndAlso TryCast(o, NiNode) Is Nothing Then Return Nothing
            local = CopyOf(baseOverride)
        ElseIf cp IsNot Nothing Then
            local = ConnectPointBaseLocal(o, nif, cp, baseChanged)
        Else
            local = BaseLocal(o, nif, origin, baseChanged)
        End If
        If local Is Nothing Then Return Nothing
        Dim grafo = SseOwnGraphLaw.TransformWriteOf(nif, o)
        If Not nif.HasLoadedOwnChain(o) AndAlso grafo Is Nothing Then Return local             ' the loaded scene's chain (au-01)
        Dim escribir = Sub(r As TransformRestLaw.TransformRest?)
                           If Not r.HasValue Then Return
                           Dim v = r.Value
                           If v.Translation.HasValue Then local.Translation = v.Translation.Value : escritoT = True
                           If v.Rotation.HasValue Then local.Rotation = v.Rotation.Value : escritoR = True
                           If v.Scale.HasValue Then local.Scale = v.Scale.Value : escritoS = True
                       End Sub
        ' What the model's own graph writes (SseOwnGraphLaw; the address, Skyrim SE's): by the NiMultiTargetTransformController on the root's chain, which the frame's update
        ' runs before it goes down to the target (0x140EE24D0: an object's controllers, then its children) - so before the target's own controllers; on the
        ' root itself, at the controller's place in the chain.
        Dim cadena = nif.LoadedOwnChain(o)
        If grafo IsNot Nothing Then
            If grafo.Hole IsNot Nothing Then hole = $"{If(o.Name?.String, "")}: {grafo.Hole}"
            If grafo.OnPath Then onPath = If(o.Name?.String, "")
            If Not cadena.Contains(grafo.Controller) Then escribir(grafo.Rest)
        End If
        For Each c In cadena
            If grafo IsNot Nothing AndAlso c Is grafo.Controller Then escribir(grafo.Rest)
            Dim tc = TryCast(c, NiTransformController)
            If tc Is Nothing Then Continue For
            Dim h As String = Nothing
            Dim p As Boolean
            ' S5 F7f (task 4): a NiLookAtInterpolator reads the drawn worlds of the frame (LookAtRest), not only its own inputs: no memo.
            Dim li = TryCast(nif.GetBlock(tc.Interpolator), NiLookAtInterpolator)
            Dim r = If(li IsNot Nothing, LookAtRest(o, nif, origin, tc, li, local.Translation, local.Scale, h, cp), ControllerRest(nif, tc, h, p))
            If h IsNot Nothing Then hole = $"{If(o.Name?.String, "")}: {h}"
            If p Then onPath = If(o.Name?.String, "")
            escribir(r)
        Next
        driven = driven OrElse escritoT OrElse escritoR OrElse escritoS
        If driven Then cambio = cambio OrElse DifiereDelArchivo(o, local, escritoT, escritoR, escritoS)
#If DEBUG Then
        ' ParityGate transform-rest-law [driven-bits] / WmMismaEscenaGate wm_note01's directed mutant (rev-100): the rule before D-S5-22 - every
        ' written component noted, the same bits as the file's included.
        If Fo4GBufferConstants.GateMutantOn("driven-identical-noted") Then cambio = cambio OrElse driven
        ' WmMismaEscenaGate wm_note01 [wm-driven-bits]'s directed mutant (rev-100, D-S5-24): a block drawn off the file's bits not noted
        If Fo4GBufferConstants.GateMutantOn("driven-differing-unnoted") Then cambio = False
#End If
        Return local
    End Function

    ''' <summary>rev-100 of the S5 closing (user decision D-S5-22 of 25-nov-2026: "Transform set by its animation" only when what is
    ''' drawn differs from the file, in bits): does a component a controller wrote on <paramref name="drawn"/> differ from <paramref name="o"/>'s
    ''' local in the file (New Transform_Class of the shape / node) - the translation's x / y / z, the 9 of the rotation, the scale, each by
    ''' BitConverter.SingleToInt32Bits.</summary>
    Private Function DifiereDelArchivo(o As NiAVObject, drawn As Transform_Class, t As Boolean, r As Boolean, s As Boolean) As Boolean
        Dim sh = TryCast(o, INiShape)
        Dim archivo As Transform_Class
        If sh IsNot Nothing Then
            archivo = New Transform_Class(sh)
        Else
            Dim n = TryCast(o, NiNode)
            If n Is Nothing Then Return True
            archivo = New Transform_Class(n)
        End If
        Dim bits = Function(a As Single, b As Single) BitConverter.SingleToInt32Bits(a) <> BitConverter.SingleToInt32Bits(b)
        If t AndAlso (bits(drawn.Translation.X, archivo.Translation.X) OrElse bits(drawn.Translation.Y, archivo.Translation.Y) OrElse
                      bits(drawn.Translation.Z, archivo.Translation.Z)) Then Return True
        If r Then
            Dim a = drawn.Rotation, b = archivo.Rotation
            If bits(a.M11, b.M11) OrElse bits(a.M12, b.M12) OrElse bits(a.M13, b.M13) OrElse bits(a.M21, b.M21) OrElse bits(a.M22, b.M22) OrElse
               bits(a.M23, b.M23) OrElse bits(a.M31, b.M31) OrElse bits(a.M32, b.M32) OrElse bits(a.M33, b.M33) Then Return True
        End If
        Return s AndAlso bits(drawn.Scale, archivo.Scale)
    End Function

    ''' <summary>rev-100 (D-S5-22): THE one seat that lists a block in a chain report's Driven - the blocks a controller at rest moves off the
    ''' file's bits (<paramref name="cambio"/>, DrawnLocal), the notice "Transform set by its animation" and NoteExcluded's probe
    ''' (which reads Driven) both read it. Its callers: DrawnGlobalOrNothing (the Remounted branch and the chain walk) and
    ''' GameAttachLaw.MovedBoneWorlds.</summary>
    Friend Sub NoteDriven(report As ChainReport, o As NiAVObject, cambio As Boolean)
        If report Is Nothing OrElse Not cambio Then Return
        report.Driven.Add(If(o?.Name?.String, ""))
    End Sub

    ''' <summary>A block whose value at rest is not determinable, with why (DrawnLocal's hole; Nothing: none).</summary>
    Friend Sub NoteHole(report As ChainReport, o As NiAVObject, hole As String)
        If report Is Nothing OrElse hole Is Nothing Then Return
        report.Holes.Add(hole)
        report.HoleNodes.Add(If(o?.Name?.String, ""))
    End Sub

    ''' <summary>What the layer does to the chain of a block (the block and its parents): the names of the blocks some controller
    ''' writes, in chain order from the block up, and the holes. Empty without controllers.</summary>
    Friend NotInheritable Class ChainReport
        Friend ReadOnly Driven As New List(Of String)
        Friend ReadOnly Holes As New List(Of String)
        ''' <summary>The blocks of Holes, by name alone (NoteHole): the frame's line names them; why is its detail.</summary>
        Friend ReadOnly HoleNodes As New List(Of String)
        ''' <summary>Ola 7e (user order 20-oct-2026): the blocks of the chain with a path controller at rest, drawn at the file's position.</summary>
        Friend ReadOnly Paths As New List(Of String)
        ''' <summary>Blocks the layer would move on a chain the shape draws as the file (SkinningHelper.NifOwnDrawnWorld: a skinned shape
        ''' mounted on the skeleton). Ola 7b ronda 3: noted where the rest law is not traced (NoteMounted, RestLawTrace.Untraced: Skyrim SE,
        ''' Fallout 4's head parts) - the notice as before 7b.</summary>
        Friend ReadOnly Excluded As New List(Of String)
        ''' <summary>rev-99 of the S5 closing: the same blocks on a LOOSE piece (NoteMounted, RestLawTrace.Loose: drawn as its file by the
        ''' user's decision D-S5-19), listed apart under the Info notice LooseMountedAtRest, which says nothing of the game.</summary>
        Friend ReadOnly LooseExcluded As New List(Of String)
    End Class

    ''' <summary>What the layer did to one shape, for the frame's notice (RenderableMesh.ReportUndrawn): the driven blocks drawn at rest,
    ''' the excluded ones, the holes - each the distinct names joined in first-seen order, Nothing when none. S5 F2 P2 (S6f): the
    ''' re-parented bones of Ola 7b (F2, "drawn as the file") are gone - the seat draws a moved bone with its own controllers' rest
    ''' (GameAttachLaw.MovedBoneWorlds), which is what the game writes, so they are Driven.</summary>
    Friend NotInheritable Class ShapeLayer
        Friend Driven As String
        Friend Excluded As String
        ''' <summary>rev-99: ChainReport.LooseExcluded, joined.</summary>
        Friend LooseExcluded As String
        Friend Hole As String
        ''' <summary>ChainReport.HoleNodes, joined.</summary>
        Friend HoleNodes As String
        Friend Path As String
    End Class

    ''' <summary>The shape's ShapeLayer from the report its drawing collected; Nothing when the layer did nothing to it.</summary>
    Friend Function Summary(rep As ChainReport) As ShapeLayer
        If rep Is Nothing Then Return Nothing
        Dim join = Function(l As List(Of String)) If(l.Count = 0, Nothing, String.Join(", ", l.Distinct(StringComparer.Ordinal)))
        Dim r As New ShapeLayer With {.Driven = join(rep.Driven), .Excluded = join(rep.Excluded), .LooseExcluded = join(rep.LooseExcluded),
                                      .Hole = join(rep.Holes), .HoleNodes = join(rep.HoleNodes), .Path = join(rep.Paths)}
        If r.Driven Is Nothing AndAlso r.Excluded Is Nothing AndAlso r.LooseExcluded Is Nothing AndAlso r.Hole Is Nothing AndAlso r.Path Is Nothing Then Return Nothing
        Return r
    End Function

    ''' <summary>The world transform <paramref name="o"/> is drawn with, or Nothing when it is the file's (Transform_Class.GetGlobalTransform).
    ''' The DrawnLocal of the block and of each engine parent (NifLinkLaw), composed as Transform_Class.GetGlobalTransform composes the
    ''' file's since pre-S7 paso 9 (P9): top-down by the engine's update (MundoDeNivel), from <paramref name="origin"/> (GameAttachLaw.NifChainOrigin, S5 F2 P1);
    ''' Remounted: the kept shape alone under the mount's parent, SkinningHelper.MountParentWorld x its DrawnLocal, none of its NIF's
    ''' nodes (Fallout 4 0x14035EEA3, Skyrim SE 0x14021D851). <paramref name="report"/> (optional) collects the driven blocks and the holes.
    ''' <para>The contract (propuesta_raiz.md 5.1): Nothing only when the drawn world IS the file's by construction - File, or a mounted
    ''' root whose NIF local is already the identity in bits (and, with S6e, direct children already at translation 0), with no controller
    ''' writing on the chain; Remounted always composes. Its readers: NoteExcluded / GateNoteChain read only Driven; NifOwnWorld falls back
    ''' to the file only on Nothing; TransformRestSweep passes File.</para></summary>
    Friend Function DrawnGlobalOrNothing(o As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin,
                                         Optional report As ChainReport = Nothing) As Transform_Class
        If o Is Nothing OrElse nif Is Nothing Then Return Nothing
        Using NifStaticState.Ambito(nif)
            Dim sse = NifSceneVisibility.TracedEngine(nif)
            If origin = GameAttachLaw.NifChainOrigin.Remounted Then
#If DEBUG Then
                ' ParityGate biped-fate-law [fate-origin] directed mutant: the kept shape with its NIF's root and its controllers (the file's chain)
                If Fo4GBufferConstants.GateMutantOn("bf-kept-with-root") Then Return DrawnGlobalOrNothing(o, nif, GameAttachLaw.NifChainOrigin.File, report)
#End If
                Dim drivenK = False, cambioK = False
                Dim holeK As String = Nothing
                Dim onPathK As String = Nothing
                Dim localK = DrawnLocal(o, nif, origin, drivenK, holeK, onPathK, cambioK)
                If localK Is Nothing Then Return Nothing
                NoteDriven(report, o, cambioK)
                NoteHole(report, o, holeK)
                If onPathK IsNot Nothing Then report?.Paths.Add(onPathK)
                ' pre-S7 paso 9 (F1-2): the mount's parent x the local by o's UpdateWorldData (MundoDeNivel)
                Return EngineCompositor.FromEngine(MundoDeNivel(o, localK, MotorDe(SkinningHelper.MountParentWorld()), sse))
            End If
            Dim siempreMundo = False
#If DEBUG Then
            ' ParityGate worn-root-law [contrato]'s directed mutant (rev-L5a-2): the contract lost - a world always, never Nothing
            siempreMundo = Fo4GBufferConstants.GateMutantOn("wr-contract-always-world")
#End If
            ' pre-S7 paso 9 (unidad 5): a NiBillboardNode of the chain under the preview's camera turns: the drawn world is not the file's
            Dim camara = CamaraDe(nif)
            Dim giro = camara.HasValue AndAlso sse.HasValue AndAlso ChainHasBillboard(o, nif)
            If origin = GameAttachLaw.NifChainOrigin.File AndAlso Not ChainHasController(o, nif) AndAlso Not giro AndAlso Not siempreMundo Then Return Nothing
            ' pre-S7 paso 9 (F1-2): the chain up by the engine's parents (NifLinkLaw), then folded TOP-DOWN, each level by its class's
            ' UpdateWorldData (MundoDeNivel) - the engine's update, not the app's ComposeTransforms bottom-up
            Dim cadena As New List(Of (Obj As NiAVObject, Local As Transform_Class))
            Dim anyDriven = False
            Dim cur As NiAVObject = o
            While cur IsNot Nothing
                Dim driven = False
                Dim hole As String = Nothing
                Dim onPath As String = Nothing
                Dim baseChanged = False
                Dim cambio = False
                Dim local = DrawnLocalOf(cur, nif, origin, driven, hole, onPath, baseChanged, cambio:=cambio)
                If local Is Nothing Then Exit While
                NoteDriven(report, cur, cambio)
                anyDriven = anyDriven OrElse driven OrElse baseChanged
                NoteHole(report, cur, hole)
                If onPath IsNot Nothing Then report?.Paths.Add(onPath)
                cadena.Insert(0, (cur, local))
                cur = Padre(nif, cur)
            End While
            If Not (anyDriven OrElse giro OrElse siempreMundo) OrElse cadena.Count = 0 Then Return Nothing
            Dim w As Havok.Physics.NiTransformDelMotor? = Nothing
            For Each nivel In cadena
                w = NivelDibujado(nivel.Obj, nivel.Local, w, sse, camara)
            Next
            Return EngineCompositor.FromEngine(w.Value)
        End Using
    End Function

    ''' <summary>Does a block of <paramref name="o"/>'s chain (the block and its parents) carry a controller? The cheap test before any
    ''' evaluation: no allocation, one walk up the parents.</summary>
    Friend Function ChainHasController(o As NiAVObject, nif As Nifcontent_Class_Manolo) As Boolean
        If o Is Nothing OrElse nif Is Nothing Then Return False
        Using NifStaticState.Ambito(nif)
            Dim cur As NiAVObject = o
            While cur IsNot Nothing
                If nif.HasLoadedOwnChain(cur) OrElse SseOwnGraphLaw.TransformWriteOf(nif, cur) IsNot Nothing Then Return True    ' the loaded scene's chain (au-01)
                cur = Padre(nif, cur)                                                            ' pre-S7 paso 9: the engine's parent (rv-36 A)
            End While
            Return False
        End Using
    End Function

    ''' <summary>The blocks the layer would move on <paramref name="o"/>'s chain, added to <paramref name="report"/>.Excluded: a chain the
    ''' shape does not draw with the layer (a skinned shape mounted on the skeleton: its NIF-own bones and skin root drawn as the file,
    ''' its resolved bones drawn by the skeleton). Ola 7b ronda 3: the note where the rest law is not traced (NoteMounted). rev-99:
    ''' <paramref name="loose"/> = a loose piece's (RestLawTrace.Loose): the same blocks into report.LooseExcluded.</summary>
    Friend Sub NoteExcluded(o As NiAVObject, nif As Nifcontent_Class_Manolo, report As ChainReport, Optional loose As Boolean = False)
        If report Is Nothing OrElse Not ChainHasController(o, nif) Then Return
        Dim probe As New ChainReport()
        If DrawnGlobalOrNothing(o, nif, GameAttachLaw.NifChainOrigin.File, probe) IsNot Nothing Then
            If loose Then report.LooseExcluded.AddRange(probe.Driven) Else report.Excluded.AddRange(probe.Driven)
        End If
    End Sub

    ''' <summary>Ola 7b ronda 3 (r19i-01): THE note of a node of a skinned shape mounted on the skeleton - a skin bone the skeleton resolves,
    ''' one it does not (<paramref name="unresolvedBone"/>), the skin root - by the shape's rest trace (<paramref name="trace"/>,
    ''' GameAttachLaw.RestTraceOf, its one owner): Untraced (Skyrim SE, Fallout 4's head parts, loose NIFs, *_faceBones files) the chain as
    ''' before 7b (NoteExcluded, the V1 notice); Biped (Fallout 4's biped) nothing - a resolved bone, an ancestor and the skin root reach
    ''' no skin (0x14035F890 -&gt; 0x1416C6510, 0x14035EE98), and a skin bone the skeleton does not resolve of a shape the attach mounts goes
    ''' by the S6f seat (GameAttachLaw.MovedBoneWorlds, S5 F2 P2: drawn with its own controllers' rest, the F2 notice of Ola 7b gone; a
    ''' shape the attach does not mount is not in the game's actor); ConnectPoint (Fallout 4's connect point) nothing (re.md 9.6).
    ''' <paramref name="unresolvedBone"/>: the node is a skin bone the skeleton does not resolve (the callers' fact, read by no trace since
    ''' S6f).</summary>
    Friend Sub NoteMounted(o As NiAVObject, nif As Nifcontent_Class_Manolo, report As ChainReport, trace As RestLawTrace, unresolvedBone As Boolean)
#If DEBUG Then
        ' ParityGate fo4-attach-law [reposo-hueso-propio]'s directed mutant (rev-103): Fallout 4's biped noted as untraced
        If Fo4GBufferConstants.GateMutantOn("biped-as-untraced") AndAlso trace = RestLawTrace.Biped Then trace = RestLawTrace.Untraced
#End If
        Select Case trace
            Case RestLawTrace.Biped, RestLawTrace.ConnectPoint, RestLawTrace.ArtObject
                ' traced: the biped, the connect point and the art object note nothing
            Case Else
                ' Untraced: the V1 notice ("the game NOT TRACED"); Loose (rev-99): the same blocks, apart, for the Info notice
                NoteExcluded(o, nif, report, loose:=trace = RestLawTrace.Loose)
        End Select
    End Sub

#If DEBUG Then
    ''' <summary>DEBUG ONLY (ShadowGate --attach-law, mutant "ga-f1-annotated"): the notice of a chain the layer would move, as Ola 0c
    ''' parte 2 gave it (NoteExcluded: the whole chain of a bone the skeleton resolves), for Fallout 4's biped, whose resolved bones note
    ''' nothing (F1: 0x14035F890 -&gt; 0x1416C6510).</summary>
    Friend Sub GateNoteChain(o As NiAVObject, nif As Nifcontent_Class_Manolo, report As ChainReport)
        If report Is Nothing OrElse Not ChainHasController(o, nif) Then Return
        Dim probe As New ChainReport()
        If DrawnGlobalOrNothing(o, nif, GameAttachLaw.NifChainOrigin.File, probe) IsNot Nothing Then report.Excluded.AddRange(probe.Driven)
    End Sub
#End If

    ''' <summary>A BOUND OF THE PLACES A POINT CAN TAKE while the NiBillboardNodes above it turn to a camera (EngineCompositor.BillboardWorld: every turn is about
    ''' the node's pivot and keeps the distances), as a box (<see cref="Barrer"/>). By the mode of the node, &amp; 7: 1 leaves its Y where it is and 5 takes
    ''' the world's rotation instead of its own, so its Z is the world's - the point goes around that axis -; 0 and 2 to 4 leave no axis - the sphere on the
    ''' pivot -; 6 and 7 do not turn. Under more than one node, the sphere on the outermost pivot whose radius is the point's distance to the nearest pivot
    ''' plus each pivot's to the next one up, as the engine's own bound of the class adds them (FO4 0x1416DBA50, SSE 0x140F02ED0: centre = the node's world
    ''' translation, radius = the distance to its children's bound + their radius). The points and the worlds are those without a turn (DrawnGlobalSinGiro),
    ''' so the answer is the same bits whatever camera drew last.</summary>
    Friend NotInheritable Class TodoGiro
        Private ReadOnly _pivote As OpenTK.Mathematics.Vector3d
        Private ReadOnly _centro As OpenTK.Mathematics.Vector3d
        Private ReadOnly _suma As Double
        Private ReadOnly _conEje As Boolean
        Private ReadOnly _eje As OpenTK.Mathematics.Vector3d
        Private ReadOnly _ejeAlGirar As OpenTK.Mathematics.Vector3d
        Private ReadOnly _ancho As OpenTK.Mathematics.Vector3d

        Friend Sub New(nodos As List(Of (Modo As UShort, Mundo As Transform_Class)))
            Dim punto = Function(t As Transform_Class) New OpenTK.Mathematics.Vector3d(t.Translation.X, t.Translation.Y, t.Translation.Z)
            _pivote = punto(nodos(0).Mundo)
            _centro = _pivote
            For k = 1 To nodos.Count - 1
                Dim siguiente = punto(nodos(k).Mundo)
                _suma += (siguiente - _centro).Length
                _centro = siguiente
            Next
            Dim modo = nodos(0).Modo
            If nodos.Count > 1 OrElse (modo <> 1US AndAlso modo <> 5US) Then Return
            Dim r = nodos(0).Mundo.Rotation                    ' v * M: row k = where the local axis k points
            _conEje = True
            _eje = If(modo = 1US, New OpenTK.Mathematics.Vector3d(r.M21, r.M22, r.M23), New OpenTK.Mathematics.Vector3d(r.M31, r.M32, r.M33)).Normalized()
            _ejeAlGirar = If(modo = 1US, _eje, OpenTK.Mathematics.Vector3d.UnitZ)
            ' the circle of radius 1 around the axis, along each axis of the world
            _ancho = New OpenTK.Mathematics.Vector3d(Math.Sqrt(Math.Max(0.0, 1.0 - _ejeAlGirar.X * _ejeAlGirar.X)), Math.Sqrt(Math.Max(0.0, 1.0 - _ejeAlGirar.Y * _ejeAlGirar.Y)),
                                                     Math.Sqrt(Math.Max(0.0, 1.0 - _ejeAlGirar.Z * _ejeAlGirar.Z)))
        End Sub

        Friend Sub Barrer(p As OpenTK.Mathematics.Vector3d, ByRef mn As OpenTK.Mathematics.Vector3d, ByRef mx As OpenTK.Mathematics.Vector3d)
            Dim d = p - _pivote
            If _conEje Then
                Dim h = OpenTK.Mathematics.Vector3d.Dot(d, _eje)
                Dim c = _pivote + _ejeAlGirar * h, r = _ancho * Math.Sqrt(Math.Max(0.0, d.LengthSquared - h * h))
                mn = c - r : mx = c + r
            Else
                Dim r As New OpenTK.Mathematics.Vector3d(d.Length + _suma)
                mn = _centro - r : mx = _centro + r
            End If
        End Sub
    End Class

    ''' <summary>The NiBillboardNodes that turn <paramref name="o"/> when its drawn world is composed from <paramref name="origin"/> (DrawnGlobalOrNothing), from
    ''' the nearest up, with their mode &amp; 7; empty: none does - no NiBillboardNode above it that turns, a NIF of no traced game (its nodes do not turn,
    ''' NivelDibujado), or a shape hung from the mount without its NIF's nodes (Remounted).</summary>
    Friend Function NodosQueGiran(o As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin) As List(Of (Modo As UShort, Nodo As NiBillboardNode))
        Dim nodos As New List(Of (Modo As UShort, Nodo As NiBillboardNode))
        If o Is Nothing OrElse nif Is Nothing OrElse origin = GameAttachLaw.NifChainOrigin.Remounted OrElse Not NifSceneVisibility.TracedEngine(nif).HasValue Then Return nodos
        Using NifStaticState.Ambito(nif)
            Dim vistos As New HashSet(Of NiAVObject)(ReferenceEqualityComparer.Instance)
            Dim cur As NiAVObject = o
            While cur IsNot Nothing AndAlso vistos.Add(cur)
                Dim modo = ModoQueGira(cur)
                If modo.HasValue Then nodos.Add((modo.Value, DirectCast(cur, NiBillboardNode)))
                cur = Padre(nif, cur)
            End While
            Return nodos
        End Using
    End Function

    ''' <summary>The turns that move <paramref name="o"/> (<see cref="NodosQueGiran"/>); Nothing: none does.</summary>
    Friend Function TodoGiroDe(o As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin) As TodoGiro
        Dim nodos = NodosQueGiran(o, nif, origin)
        If nodos.Count = 0 Then Return Nothing
        Using NifStaticState.Ambito(nif)
            Return New TodoGiro(nodos.Select(Function(n) (n.Modo, DrawnGlobalSinGiro(n.Nodo, nif, origin))).ToList())
        End Using
    End Function

    ''' <summary>The turns that move the last step of <paramref name="c"/>, from the nearest up; Nothing: none does.</summary>
    Friend Function TodoGiroDe(c As CadenaColgada) As TodoGiro
        If Not Gira(c) Then Return Nothing
        Dim nodos As New List(Of (Modo As UShort, Mundo As Transform_Class))
        MundoDeCadena(c, Nothing, Sub(o, w)
                                      Dim modo = ModoQueGira(o)
                                      If modo.HasValue Then nodos.Insert(0, (modo.Value, EngineCompositor.FromEngine(w)))
                                  End Sub)
        Return New TodoGiro(nodos)
    End Function

    ''' <summary>DrawnGlobalOrNothing, or the file's world when it gives Nothing (the file's bits).</summary>
    Friend Function DrawnGlobal(o As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin,
                                Optional report As ChainReport = Nothing) As Transform_Class
        If o Is Nothing OrElse nif Is Nothing Then Return New Transform_Class()
        Return If(DrawnGlobalOrNothing(o, nif, origin, report), FileGlobal(o, nif))
    End Function

    ''' <summary><see cref="DrawnGlobal"/> as drawn from <paramref name="camara"/> and not from the drawn NIF's: the NiBillboardNodes of its chain, and of every world its
    ''' controllers read (a NiLookAtInterpolator's), turned to that camera - of a view not drawn yet (PreviewControl's framing) - or to none when it answers Nothing
    ''' (<see cref="SinCamara"/>).</summary>
    Friend Function DrawnGlobalDesde(o As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin,
                                     camara As Func(Of Havok.Physics.NiTransformDelMotor?)) As Transform_Class
        Dim deAfuera = _camaraPreguntada
        _camaraPreguntada = camara
        Try
            Return DrawnGlobal(o, nif, origin)
        Finally
            _camaraPreguntada = deAfuera
        End Try
    End Function

    ''' <summary>No camera (<see cref="DrawnGlobalDesde"/>): no NiBillboardNode turns.</summary>
    Friend ReadOnly SinCamara As Func(Of Havok.Physics.NiTransformDelMotor?) = Function() Nothing

    ''' <summary><see cref="DrawnGlobal"/> without the turn of its NiBillboardNodes: the world of a preview before its first frame, the same bits whatever
    ''' camera drew last.</summary>
    Friend Function DrawnGlobalSinGiro(o As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin) As Transform_Class
        Return DrawnGlobalDesde(o, nif, origin, SinCamara)
    End Function

    ''' <summary>The file's world transform of <paramref name="o"/> (Transform_Class.GetGlobalTransform, by the block's kind), with the local the
    ''' load leaves on a geometry (EngineLoadedGeometry.ResetsSkinnedLocal: a Fallout 4 geometry with a skin is the identity under its file
    ''' parents).</summary>
    Friend Function FileGlobal(o As NiAVObject, nif As Nifcontent_Class_Manolo) As Transform_Class
        Dim sh = TryCast(o, INiShape)
        If sh IsNot Nothing AndAlso EngineLoadedGeometry.ResetsSkinnedLocal(o, nif) Then
            ' pre-S7 paso 9 (F1-2): the identity local the load leaves, under the engine's parent (NifLinkLaw), by the geometry's UpdateWorldData
            ' (operator* of the NIF's game by the identity: the parent's world, the +0,0 of Fallout 4's scale included)
            Using NifStaticState.Ambito(nif)
                Dim tree = NifLinkLaw.Arbol(nif)
                Dim sse = NifSceneVisibility.TracedEngine(nif)
                Dim par = TryCast(NifLinkLaw.EngineParentNode(nif, tree, o), NiAVObject)
                Dim parW As Havok.Physics.NiTransformDelMotor? = Nothing
                If par IsNot Nothing Then parW = EngineCompositor.World(nif, tree, par, sse)
                Return EngineCompositor.FromEngine(EngineCompositor.UpdateWorldOf(o, EngineCompositor.ConstructorWorld, parW, sse))
            End Using
        End If
        If sh IsNot Nothing Then Return Transform_Class.GetGlobalTransform(sh, nif)
        Dim n = TryCast(o, NiNode)
        If n IsNot Nothing Then Return Transform_Class.GetGlobalTransform(n, nif)
        Return New Transform_Class()
    End Function

    ''' <summary>The scale <paramref name="o"/> is drawn with (DrawnLocal's from <paramref name="origin"/>: a mounted root's is 1 or its
    ''' controllers'), for the world-scale products of NifSceneVisibility.</summary>
    Friend Function DrawnScale(o As NiAVObject, nif As Nifcontent_Class_Manolo, origin As GameAttachLaw.NifChainOrigin) As Single
        If o Is Nothing Then Return 1.0F
        Dim noCtrl = Not nif.HasLoadedOwnChain(o) AndAlso SseOwnGraphLaw.TransformWriteOf(nif, o) Is Nothing      ' the loaded scene's chain (au-01)
        If noCtrl AndAlso origin <> GameAttachLaw.NifChainOrigin.MountedRoot AndAlso origin <> GameAttachLaw.NifChainOrigin.MountedFadeRoot AndAlso
           origin <> GameAttachLaw.NifChainOrigin.ArtObject Then Return o.Scale
#If DEBUG Then
        ' ParityGate worn-root-law [raiz-escala] directed mutant: the mounted root's scale read from the file
        If Fo4GBufferConstants.GateMutantOn("wr-root-scale-file") AndAlso o Is GameAttachLaw.ModelRoot(nif) Then Return o.Scale
#End If
        Dim driven = False
        Dim hole As String = Nothing
        Dim l = DrawnLocal(o, nif, origin, driven, hole)
        Return If(l Is Nothing, o.Scale, l.Scale)
    End Function

End Module

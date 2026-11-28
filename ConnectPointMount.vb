''' <summary>S5 F7g (out\s5f7g\re_skinbound\re_skinbound.md 1.4; user decision D-S5-20 of 23-nov-2026): the point Fallout 4's connect point
''' hangs a model from, in the preview's frame - the world of its parent node P (0x14186E2AC -&gt; 0x14186E170: P by name, 0x1417A0F50) and
''' the point's transform (PointLocalOf). The input an UnderPoint geometry's world bound needs (NodeRestLayer.ConnectPointWorld); the host
''' that mounts the model writes it (IRenderableShape.ConnectPointMount).
''' S5 F7h (out\s5f7g\re_npc_cp\re_npc_cp.md 2.3; coordinator 23-nov, the contract of D-S5-20): the engine reads P's world in every frame
''' (0x1416D54A0 -&gt; 0x1416D7D50 at each UpdateWorldBound), so the mount names P (ParentBoneName) and the preview takes P's world per frame
''' from the same skeleton and cache as the bones (SkinningHelper.ConnectPointParentWorld -&gt; SkinnedGeometry.ConnectPointParentPose);
''' ParentWorld is P's world when the host mounted the model, the value for a P that is not a bone of the actor's skeleton.</summary>
Public NotInheritable Class ConnectPointMount
    Public ReadOnly ParentWorld As Transform_Class
    Public ReadOnly PointLocal As Transform_Class
    ''' <summary>The name of P in the actor's skeleton; Nothing = P is not a bone of the actor's skeleton (ParentWorld in every frame).</summary>
    Public ReadOnly ParentBoneName As String

    Public Sub New(parentWorld As Transform_Class, pointLocal As Transform_Class, parentBoneName As String)
        Me.ParentWorld = parentWorld : Me.PointLocal = pointLocal : Me.ParentBoneName = parentBoneName
    End Sub

    ''' <summary>The same point with P's world of this frame (<paramref name="frameParentWorld"/>, SkinnedGeometry.ConnectPointParentPose):
    ''' what NodeRestLayer.ConnectPointWorld composes the model's chain under.</summary>
    Friend Function AtParentWorld(frameParentWorld As Transform_Class) As ConnectPointMount
        Return New ConnectPointMount(frameParentWorld, PointLocal, ParentBoneName)
    End Function

    ''' <summary>The point's transform as 0x14186E2BD..312 builds it: the rotation of 0x1403C59C0 over the CPA's quaternion
    ''' (w, x, y, z at [rsi+0x18]) in float32 in its order (z2 = z + z, y2 = y + y, x2 = x + x; row 0 = (1 - (z z2 + y y2), x y2 + w z2,
    ''' x z2 - w y2), row 1 = (x y2 - w z2, 1 - (z z2 + x x2), y z2 + w x2), row 2 = (x z2 + w y2, y z2 - w x2, 1 - (y y2 + x x2));
    ''' out\s5f7g\re_skinbound\d_quat.txt), the translation [rsi+0x28..0x30] and the scale [rsi+0x34].</summary>
    Public Shared Function PointLocalOf(w As Single, x As Single, y As Single, z As Single, t As System.Numerics.Vector3, s As Single) As Transform_Class
#If DEBUG Then
        ' ParityGate cp-skin-bound [cp-quat] directed mutant (rev-L3-8 of the S5 closing): the conjugate quaternion (the rotation transposed)
        If Fo4GBufferConstants.GateMutantOn("cp-quat-conjugate") Then w = -w
#End If
        Dim z2 As Single = z + z, y2 As Single = y + y, x2 As Single = x + x
        Dim r As New NiflySharp.Structs.Matrix33 With {
            .M11 = 1.0F - (z * z2 + y * y2), .M12 = x * y2 + w * z2, .M13 = x * z2 - w * y2,
            .M21 = x * y2 - w * z2, .M22 = 1.0F - (z * z2 + x * x2), .M23 = y * z2 + w * x2,
            .M31 = x * z2 + w * y2, .M32 = y * z2 - w * x2, .M33 = 1.0F - (y * y2 + x * x2)}
        Return New Transform_Class With {.Rotation = r, .Translation = t, .Scale = s}
    End Function
End Class

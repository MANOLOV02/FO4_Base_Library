Imports NiflySharp.Blocks

''' <summary>S5 F4 (plan_impl_s456.md 6 F4, rows 4.2, 4.4, 4.5, 4.6; s5_propuesta.md Fase 4; decisions P-1 14-nov, D-S5-3 / P-S5-9 15-nov):
''' THE one seat of which triangles of a shape its segments (Fallout 4) or partitions (Skyrim SE) leave out of the draw, by game, by
''' view (<c>Not GameAttachLaw.IsActorPiece</c>, the one seat: rev-109) and by the checkbox "Render hidden segments" of that view class (Config_App.DrawHiddenSegmentsEfectivo(loose), rev-98),
''' with the frame's notices that say what the game hides. RenderableMesh.EnsureZapIndexBuffer filters the element buffer with
''' <see cref="Result.Hidden"/> and RenderableMesh.ReportUndrawn lists <see cref="Result.Notices"/>: both read the same evaluation.
''' <list type="bullet">
''' <item>Checkbox ON (D-S5-3): everything is drawn, with the notice of what the game hides. OFF: hidden as the game hides it.</item>
''' <item>Fallout 4, loose piece (fo4_suelta_re 1.3): no segment nor sub-segment is hidden (the 160 included); the triangles no range of
''' the draw covers (BSTriShapeGeometry.OutsideSegmentTriangles) are not drawn by the game in ANY view - a defect of the file the game
''' reproduces (fo4_suelta_re 10.5) - unless the shape draws whole (BSTriShapeGeometry.Fo4DrawsWholeShape, VATS_Target).</item>
''' <item>Fallout 4, composite (NPC Manager): the worn resolver 0x14035E3B0 (BSTriShapeGeometry.ComputeHiddenTriangles) plus the same
''' outside triangles (user decision 14-nov: "como el juego"; with the checkbox on, drawn + notice), plus the parent segment's triangles
''' a hidden sub-segment leaves (BSTriShapeGeometry.WornParentUncoveredTriangles, S5 F7f task 3, user decision D-S5-9): not drawn with the
''' checkbox off, drawn + notice with it on; a loose piece (Wardrobe Manager, Nif Explorer, the selectors) counts them with its host's
''' masks and draws them, with the notice.</item>
''' <item>Skyrim SE, loose piece (s5_re 3.2 "Suelto"): the partitions whose PartFlag low byte is 0 (Nifcontent_Class_Manolo.PartFlagOffTriangles).</item>
''' <item>Skyrim SE, composite: the worn / head law already transcribed (ComputeHiddenTrianglesDismember, NpcRenderHost; s5_re 3.3), which
''' rewrites every partition, so the file's byte is not read there.</item>
''' </list>
''' A triangle hidden for the file's data (outside every range, PartFlag off) is listed in both forms, as the culling notices are (user
''' decision 5-oct-2026: never a silent "not drawn"; the class of its cause, Info, 20-oct-2026): not drawn with the checkbox off, drawn for
''' editing with it on. What the worn resolver hides is listed only with the checkbox on (WornSegmentShown / WornPartitionShown, s5_propuesta
''' F4.6, rev-29): with it off the game's conduct on every dressed NPC is not a notice.</summary>
Friend Module SegmentVisibilityLaw

    ''' <summary>The evaluation of one shape: the data triangles left out of the draw (Nothing = none) and the frame notices.</summary>
    Friend Structure Result
        Public Hidden As Boolean()
        Public Notices As List(Of (Id As PreviewModel.FrameNoticeId, Text As String))
    End Structure

    ''' <summary>The reason texts (English, the app's UI), one owner. The loose piece's "drawn" suffix and the composite view's are the
    ''' design's (s5_propuesta.md F4.2, F4.4, F4.6).</summary>
    Friend Const DrawnHereSuffix As String = "; drawn here for editing"
    Friend Const DrawnByCheckboxSuffix As String = "; drawn because Render hidden segments is on"

    Friend Function Fo4OutsideText(n As Integer, zeroArea As Integer) As String
        Return $"Fallout 4 does not draw {n} triangle(s) of this shape (outside every segment; {zeroArea} of them with zero area)"
    End Function

    Friend Const Fo4NoRangesText As String = "Fallout 4 does not draw this shape (its segments have no triangles)"

    ''' <summary>S5 F7f (task 3, D-S5-9; diseno_t3.md 2): the parent segment's triangles no visible sub-segment covers.</summary>
    Friend Function Fo4ParentSegmentText(n As Integer) As String
        Return $"Fallout 4 does not draw {n} triangle(s) of this piece when worn (a segment whose sub-segment is hidden draws only its visible sub-segments)"
    End Function

    Friend Function SsePartFlagText(n As Integer) As String
        Return $"Skyrim SE hides {n} partition(s) of this loose piece (PartFlag off in the file)"
    End Function

    Friend Function WornSegmentText(n As Integer) As String
        Return $"Fallout 4 hides {n} segment(s) of this piece when worn (another worn item covers their slot, or the Pip-Boy's 60 / 160 swap)" & DrawnByCheckboxSuffix
    End Function

    Friend Function WornPartitionText(n As Integer) As String
        Return $"Skyrim SE hides {n} partition(s) of this piece when worn (another worn item covers their slot)" & DrawnByCheckboxSuffix
    End Function

    ''' <summary>The law for <paramref name="shape"/>: <paramref name="isSse"/> the frame's game (the Skyrim SE branch, as the preview chose
    ''' it before S5: a dismember skin of a Skyrim SE frame), <paramref name="loose"/> = Not GameAttachLaw.IsActorPiece(shape) (rev-109),
    ''' <paramref name="drawHidden"/> = Config_App.DrawHiddenSegmentsEfectivo(loose) (rev-98: the box of that view class).</summary>
    Friend Function Evaluate(shape As IRenderableShape, isSse As Boolean, loose As Boolean, drawHidden As Boolean) As Result
        Dim r As New Result With {.Hidden = Nothing, .Notices = New List(Of (Id As PreviewModel.FrameNoticeId, Text As String))}
        If shape Is Nothing OrElse shape.NifShape Is Nothing Then Return r
        Dim subIdx = TryCast(shape.NifShape, BSSubIndexTriShape)
        If subIdx IsNot Nothing Then
            Fo4(shape, subIdx, loose, drawHidden, r)
        ElseIf isSse AndAlso shape.NifContent IsNot Nothing Then
            Sse(shape, loose, drawHidden, r)
        End If
        Return r
    End Function

    Private Function MutanteOn(nombre As String) As Boolean
#If DEBUG Then
        Return Fo4GBufferConstants.GateMutantOn(nombre)
#Else
        Return False
#End If
    End Function

    Private Sub Fo4(shape As IRenderableShape, subIdx As BSSubIndexTriShape, loose As Boolean, drawHidden As Boolean, ByRef r As Result)
        ' The worn resolver runs only for a shape of an actor (a loose piece has no biped table: fo4_suelta_re 1.3, 2). "loose-hide-160"
        ' (ShadowGate --loose-piece-notices): the loose piece through the resolver with its host's masks - WM's 160 before S5.
        Dim worn As Boolean() = Nothing
        If Not loose OrElse MutanteOn("loose-hide-160") Then
            worn = BSTriShapeGeometry.ComputeHiddenTriangles(subIdx, shape.CoveredSlotsMask, shape.OccluderSlotMask, shape.OccluderConDispositivo)
        End If
        Dim entera = BSTriShapeGeometry.Fo4DrawsWholeShape(shape.NifShader)
        Dim fuera As Boolean() = If(entera, Nothing, BSTriShapeGeometry.OutsideSegmentTriangles(subIdx))
        Dim nFuera = 0, nCero = 0
        If fuera IsNot Nothing AndAlso fuera.Length > 0 Then
            Dim pos = shape.Geometry?.GetVertexPositions()
            Dim tris = shape.Geometry?.GetTriangles()
            For ti = 0 To fuera.Length - 1
                If Not fuera(ti) Then Continue For
                nFuera += 1
                If pos IsNot Nothing AndAlso tris IsNot Nothing AndAlso ti < tris.Count AndAlso AreaCero(pos, tris(ti)) Then nCero += 1
            Next
        End If
        ' "outside-drawn" (--fo4-outside-segments): the outside triangles drawn in a composite view with the checkbox off - the app before S5.
        Dim ocultaFuera = Not drawHidden AndAlso nFuera > 0 AndAlso Not (Not loose AndAlso MutanteOn("outside-drawn"))
        If loose AndAlso Not drawHidden AndAlso MutanteOn("toggle-loose-off-draws-all") Then ocultaFuera = False
        Dim ocultaPuesta = worn IsNot Nothing AndAlso (Not drawHidden OrElse MutanteOn("toggle-npc-on-hides") OrElse (loose AndAlso MutanteOn("loose-hide-160")))
        If ocultaFuera OrElse ocultaPuesta Then
            Dim h(subIdx.TriangleCount - 1) As Boolean
            For ti = 0 To h.Length - 1
                h(ti) = (ocultaFuera AndAlso ti < fuera.Length AndAlso fuera(ti)) OrElse (ocultaPuesta AndAlso ti < worn.Length AndAlso worn(ti))
            Next
            r.Hidden = h
        End If
        If nFuera > 0 Then
            Dim sinRangos = nFuera = fuera.Length
            Dim texto = If(sinRangos, Fo4NoRangesText, Fo4OutsideText(nFuera, nCero))
            If drawHidden Then
                r.Notices.Add((If(sinRangos, PreviewModel.FrameNoticeId.Fo4NoSegmentRangesShown, PreviewModel.FrameNoticeId.Fo4OutsideSegmentsShown),
                               texto & If(loose, DrawnHereSuffix, DrawnByCheckboxSuffix)))
            Else
                r.Notices.Add((If(sinRangos, PreviewModel.FrameNoticeId.Fo4NoSegmentRangesNotDrawn, PreviewModel.FrameNoticeId.Fo4OutsideSegmentsNotDrawn), texto))
            End If
        End If
        ' S5 F7f (task 3, user decision D-S5-9 of 22-nov-2026; diseno_t3.md 2): the parent segment's triangles a hidden sub-segment leaves
        ' undrawn (0x1416C3538..3595 + 0x1416C3E40). The worn piece (NPC Manager) as the game with the checkbox off (hidden + notice),
        ' drawn + notice with it on; the loose piece counts them with its host's masks only for the notice and draws them.
        If Not entera Then
            Dim padre = BSTriShapeGeometry.WornParentUncoveredTriangles(subIdx, shape.CoveredSlotsMask, shape.OccluderSlotMask, shape.OccluderConDispositivo)
            Dim nPadre = 0
            For ti = 0 To padre.Length - 1
                If padre(ti) Then nPadre += 1
            Next
            If nPadre > 0 Then
                If Not loose AndAlso Not drawHidden Then
                    If r.Hidden Is Nothing Then
                        Dim h0(subIdx.TriangleCount - 1) As Boolean
                        r.Hidden = h0
                    End If
                    For ti = 0 To Math.Min(padre.Length, r.Hidden.Length) - 1
                        If padre(ti) Then r.Hidden(ti) = True
                    Next
                    r.Notices.Add((PreviewModel.FrameNoticeId.Fo4ParentSegmentNotDrawn, Fo4ParentSegmentText(nPadre)))
                Else
                    r.Notices.Add((PreviewModel.FrameNoticeId.Fo4ParentSegmentShown, Fo4ParentSegmentText(nPadre) & If(loose, DrawnHereSuffix, DrawnByCheckboxSuffix)))
                End If
            End If
        End If
        If Not loose AndAlso drawHidden AndAlso worn IsNot Nothing AndAlso Not MutanteOn("toggle-worn-notice-missing") Then
            Dim n = BSTriShapeGeometry.HiddenSegmentEntries(subIdx, worn)
            If n > 0 Then r.Notices.Add((PreviewModel.FrameNoticeId.WornSegmentShown, WornSegmentText(n)))
        End If
    End Sub

    Private Sub Sse(shape As IRenderableShape, loose As Boolean, drawHidden As Boolean, ByRef r As Result)
        Dim nif = shape.NifContent
        If loose Then
            Dim pf = nif.PartFlagOffTriangles(shape.NifShape)
            If pf.Partitions = 0 Then Return
            ' "loose-sse-partflag-hides" (--loose-piece-notices): the partitions hidden with the checkbox on too;
            ' "toggle-loose-off-draws-all" (--hidden-segments-toggle): drawn with it off.
            Dim oculta = (Not drawHidden AndAlso Not MutanteOn("toggle-loose-off-draws-all")) OrElse MutanteOn("loose-sse-partflag-hides")
            If oculta Then r.Hidden = pf.Hidden
            If drawHidden Then
                r.Notices.Add((PreviewModel.FrameNoticeId.SsePartFlagOffShown, SsePartFlagText(pf.Partitions) & DrawnHereSuffix))
            Else
                r.Notices.Add((PreviewModel.FrameNoticeId.SsePartFlagOffNotDrawn, SsePartFlagText(pf.Partitions)))
            End If
            Return
        End If
        ' The worn / head-part law, as the preview ran it before S5 (a mask, or the worn path: hideOutOfBand = OcclusionAsWornItem).
        If shape.CoveredSlotsMask = 0UI AndAlso Not shape.OcclusionAsWornItem Then Return
        Dim worn = nif.ComputeHiddenTrianglesDismember(shape.NifShape, shape.CoveredSlotsMask, shape.OcclusionAsWornItem)
        If worn Is Nothing Then Return
        If Not drawHidden OrElse MutanteOn("toggle-npc-on-hides") Then r.Hidden = worn
        If drawHidden AndAlso Not MutanteOn("toggle-worn-notice-missing") Then
            Dim n = nif.HiddenPartitionCount(shape.NifShape, worn)
            If n > 0 Then r.Notices.Add((PreviewModel.FrameNoticeId.WornPartitionShown, WornPartitionText(n)))
        End If
    End Sub

    ''' <summary>A triangle of zero area in the file's positions (the cross product of two edges is the zero vector, exactly: a
    ''' degenerate by index or by position). "M of them with zero area" (s5_propuesta F4.4, decision of 14-nov: separated).</summary>
    Private Function AreaCero(pos As List(Of System.Numerics.Vector3), t As NiflySharp.Structs.Triangle) As Boolean
        If t.V1 >= pos.Count OrElse t.V2 >= pos.Count OrElse t.V3 >= pos.Count Then Return False
        Dim c = System.Numerics.Vector3.Cross(pos(t.V2) - pos(t.V1), pos(t.V3) - pos(t.V1))
        Return c.X = 0.0F AndAlso c.Y = 0.0F AndAlso c.Z = 0.0F
    End Function
End Module

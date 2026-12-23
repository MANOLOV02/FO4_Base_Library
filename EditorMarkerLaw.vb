Option Strict On
Option Explicit On

Imports NiflySharp
Imports NiflySharp.Blocks

''' <summary>THE EDITOR'S MARKERS, both games, one seat: which shapes of a NIF the game's model loader hides because they are the editor's help (arrows, boxes, furniture figures).
''' <list type="bullet">
''' <item>Only a file whose root carries the extra data "BSX" (BSXFlags) with bit 5, 0x20 (Skyrim SE <c>0x14022396F..977</c>, Fallout 4 <c>0x14036595E..966</c>).</item>
''' <item>The object named EditorMarker - a node or a geometry - and everything under it, without regard to case: in Skyrim SE the whole name (_stricmp, <c>0x1402267BA..7C7</c>); in Fallout 4 the name
''' CONTAINS it (<c>0x140367360</c>, <c>0x1402568E0</c>). The game is the NIF's (NifSceneVisibility.TracedEngine), not the session's.</item>
''' <item>It sets the object's hidden bit at the load (<c>0x1402267D3..807</c>), so a NiVisController that writes at rest wins over it, as over any hidden bit of the file (pto 3a).</item>
''' </list>
''' App rule (user decision, 19-dec): a file where the app has nothing else to show shows its markers, with a notice. And they follow the checkbox "Render hidden shapes" like every shape the game hides; the file is
''' never changed.
''' Gate: ParityGate <c>editor-marker-law</c>. Debug mutants: marker-without-bit, marker-contains-in-sse, marker-invisible-counts, marker-refraction-counts.</summary>
Public Module EditorMarkerLaw

    Private Const MarkerName As String = "EditorMarker"
    Private Const MarkerBit As UInteger = &H20UI

    ''' <summary>What the law says of a shape.</summary>
    Friend Enum MarkerState
        ''' <summary>The game does not hide it as a marker.</summary>
        NotMarker
        ''' <summary>The game hides it as a marker, and the app has something else of the file to show.</summary>
        Hidden
        ''' <summary>The game hides it as a marker; the app shows it, with the notice MarkerShownNotice, because it has nothing else of the file to show.</summary>
        ShownAlone
    End Enum

    ''' <summary>The app hides <paramref name="shape"/> as an editor's marker, as the game does: it has something else of the file to show.</summary>
    Public Function Hides(nif As Nifcontent_Class_Manolo, shape As INiShape) As Boolean
        If nif Is Nothing OrElse shape Is Nothing Then Return False
        Using NifStaticState.Ambito(nif)
            Return StateOf(nif, shape, NifSceneVisibility.ParentChain(nif, shape), NifSceneVisibility.TracedEngine(nif)) = MarkerState.Hidden
        End Using
    End Function

    ''' <summary>The notice of a marker shown alone (LoadState.MarkerShown): drawn, or - when the marker itself paints nothing (ShapePaintLaw.PaintsNothing) - that the file has nothing to show.</summary>
    Friend Function MarkerShownNotice(nif As Nifcontent_Class_Manolo, shape As INiShape, chain As List(Of NiNode), isSse As Boolean) As (Text As String, Id As PreviewModel.FrameNoticeId)
        Dim juego = If(isSse, "Skyrim SE", "Fallout 4")
        If ShapePaintLaw.PaintsNothing(nif, shape, chain, isSse) Then
            Return ($"{juego}: editor's marker whose material paints nothing, and this file has nothing else to show", PreviewModel.FrameNoticeId.OnlyMarkersPaintNothing)
        End If
        Return ($"{juego}: editor's marker, shown because the preview has nothing else of this file to show", PreviewModel.FrameNoticeId.OnlyMarkersShown)
    End Function

    ''' <summary>The same inside the scope of the shape's walks, with its <paramref name="chain"/> (its parents that stay with it) and the NIF's game.</summary>
    Friend Function StateOf(nif As Nifcontent_Class_Manolo, shape As INiShape, chain As List(Of NiNode), isSse As Boolean?) As MarkerState
        If Not isSse.HasValue OrElse Not IsMarked(nif, shape, chain, isSse.Value) Then Return MarkerState.NotMarker
        ' only a LOOSE piece shows its markers when its file has nothing else to show (user decisions of 19-dec-2026: the loose view's exception, with its notice);
        ' put on an actor (Nifcontent_Class_Manolo.PutOnAnActor, the fact SseOwnGraphLaw.LeavesLooseEmpty reads) a marker is hidden, as in the game
        Dim puesta = nif.PutOnAnActor
#If DEBUG Then
        ' WmMismaEscenaGate --mode parallel-load [grafo-vacio-puesta] directed mutant: the marker of a piece put on shown alone (the law before 22-dec)
        If Fo4GBufferConstants.GateMutantOn("marker-shown-put-on") Then puesta = False
#End If
        If puesta Then Return MarkerState.Hidden
        ' a file with only markers: what counts as something to show is ShapePaintLaw.ShowsAtRest's, and another marker does not - the NIF's one
        ' answer, made once (NifStaticState.SomethingToShow, propuesta_rendimiento_nif unit 3: <paramref name="shape"/> is a marker, so it is not among them)
        Return If(NifStaticState.De(nif).SomethingToShow(isSse.Value, SseOwnGraphLaw.GraphReading.AsTheLaw), MarkerState.Hidden, MarkerState.ShownAlone)
    End Function

    ''' <summary>The shape is one of the editor's markers of the NIF, whatever else the file has to show.</summary>
    Friend Function IsMarked(nif As Nifcontent_Class_Manolo, shape As INiShape, chain As List(Of NiNode), isSse As Boolean, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As Boolean
        If Not IsNamed(nif, TryCast(shape, NiAVObject), isSse, lectura) AndAlso Not chain.Any(Function(n) IsNamed(nif, n, isSse, lectura)) Then Return False
        Dim root = nif.GetRootNode()
        Dim bsx = If(root Is Nothing, Nothing, TryCast(Nifcontent_Class_Manolo.ExtraDataDeNombre(nif, root, "BSX"), BSXFlags))
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("marker-without-bit") Then Return True
#End If
        Return bsx IsNot Nothing AndAlso (CUInt(bsx.IntegerData) And MarkerBit) <> 0UI
    End Function

    ''' <summary><paramref name="obj"/> has the marker's name and nothing at rest writes its visibility.</summary>
    Private Function IsNamed(nif As Nifcontent_Class_Manolo, obj As NiAVObject, isSse As Boolean, lectura As SseOwnGraphLaw.GraphReading) As Boolean
        Dim name = If(obj?.Name?.String, "")
        Dim exact = isSse
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("marker-contains-in-sse") Then exact = False
#End If
        If Not If(exact, String.Equals(name, MarkerName, StringComparison.OrdinalIgnoreCase), name.Contains(MarkerName, StringComparison.OrdinalIgnoreCase)) Then Return False
        Return Not NifSceneVisibility.VisibleAtRest(nif, obj, isSse, lectura).HasValue
    End Function

End Module

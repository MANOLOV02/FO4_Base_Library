Imports OpenTK.Graphics.OpenGL4

''' <summary>THE GPU CLOCK OF THE FRAME'S STAGES (shadows v3 §8.2 / §11.7, D:\WinTmp\rc\olasse\sombras\sombras_propuesta_v3.md; written in F0 for the cost
''' grid, impl\copia, and brought into F1 step M with the stages of v3). Off by default: with <see cref="Enabled"/> False no query is created and the draw path
''' is exactly as before. The one GPU stage timer of the library: it replaces PreviewModel.MedirPaseDeProfundidad (the maps' pass, a TIME_ELAPSED read one
''' frame late) and FloorRenderer.MedirCostoGpu (the floor's draw), which F0 said F1 would fold into it.
''' <para>GL timestamps (glQueryCounter GL_TIMESTAMP, GL 4.6 4.3), not TIME_ELAPSED: the stages nest (every stage inside the frame) and TIME_ELAPSED queries
''' cannot. The measuring code calls <see cref="Collect"/> after its GL.Finish: the frame's marks in order with their GPU time; the queries go back to the
''' pool.</para>
''' <para>Stages: frame (DrawSceneFrame), maps (RenderShadowPass), visibility (PreviewModel.DrawShadowVisibility: the visibility pass, both games), fo4lights
''' (Fo4DeferredTargets.RunLights), ground (the ground receiver's quad), sao (SseSaoTargets.Run), floor (FloorRenderer.Render). A stage is Mark(name, True) ..
''' Mark(name, False).</para></summary>
Friend NotInheritable Class GpuStageClock
    Private Sub New()
    End Sub

    Friend Shared Property Enabled As Boolean = False

    Private Shared ReadOnly _marks As New List(Of (Name As String, Begin As Boolean, Id As Integer))
    Private Shared ReadOnly _pool As New Stack(Of Integer)

    Friend Shared Sub Mark(name As String, begin As Boolean)
        If Not Enabled Then Return
        Dim id = If(_pool.Count > 0, _pool.Pop(), GL.GenQuery())
        GL.QueryCounter(id, QueryCounterTarget.Timestamp)
        _marks.Add((name, begin, id))
    End Sub

    ''' <summary>The marks since the last call, in order, each with its GPU timestamp in ns (blocking read: call it after GL.Finish).</summary>
    Friend Shared Function Collect() As List(Of (Name As String, Begin As Boolean, Ns As Long))
        Dim r As New List(Of (Name As String, Begin As Boolean, Ns As Long))(_marks.Count)
        For Each m In _marks
            Dim t As Long = 0
            GL.GetQueryObject(m.Id, GetQueryObjectParam.QueryResult, t)
            r.Add((m.Name, m.Begin, t))
            _pool.Push(m.Id)
        Next
        _marks.Clear()
        Return r
    End Function

    ''' <summary>The GPU ms of stage <paramref name="name"/> in <paramref name="marks"/> (one frame's <see cref="Collect"/>): the sum of its begin .. end
    ''' spans; 0 when the stage did not run.</summary>
    Friend Shared Function StageMs(marks As List(Of (Name As String, Begin As Boolean, Ns As Long)), name As String) As Double
        Dim ns As Long = 0, open As Long = -1
        For Each m In marks
            If m.Name <> name Then Continue For
            If m.Begin Then
                open = m.Ns
            ElseIf open >= 0 Then
                ns += m.Ns - open : open = -1
            End If
        Next
        Return ns / 1000000.0
    End Function
End Class

Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Runtime.CompilerServices

''' <summary>The class of a notice of what was resolved to draw an actor (user decisions of 28-dec-2026 and 29-dec-2026), the same rule as the frame's notices: Fault - something is broken or missing
''' in the view; Warning - what is seen may not be the game's; Info - as in the game. In the order of its gravity.</summary>
Public Enum ResolutionSeverity
    Info
    Warning
    Fault
End Enum

''' <summary>A notice of the resolution: its text and its class, given where it is born.</summary>
Public NotInheritable Class ResolutionNotice
    Public ReadOnly Text As String
    Public ReadOnly Severity As ResolutionSeverity
    ''' <summary>The ARMO the notice is about, 0 when it is about no single garment (an outfit, a list, a slot). One that another garment took off says nothing (user decision of 31-dec-2026): who shows the notices asks what is worn.</summary>
    Public ReadOnly Garment As UInteger
    ''' <summary>The notice is about an effect the game hangs on the actor - Skyrim SE, of an ability; Fallout 4, of a piece -: a view that shows no effects does not say it (user decisions of 1-jan-2027).</summary>
    Public ReadOnly AboutEffects As Boolean

    Private Sub New(text As String, severity As ResolutionSeverity, Optional garment As UInteger = 0UI, Optional aboutEffects As Boolean = False)
        Me.Text = text : Me.Severity = severity : Me.Garment = garment : Me.AboutEffects = aboutEffects
    End Sub

    ''' <summary>This notice, about the garment <paramref name="armo"/>.</summary>
    Public Function OfGarment(armo As UInteger) As ResolutionNotice
        Return New ResolutionNotice(Text, Severity, armo, AboutEffects)
    End Function

    ''' <summary>This notice, about the effects the game hangs on the actor.</summary>
    Public Function OfEffects() As ResolutionNotice
        Return New ResolutionNotice(Text, Severity, Garment, aboutEffects:=True)
    End Function

    Public Shared Function Info(text As String) As ResolutionNotice
        Return New ResolutionNotice(text, ResolutionSeverity.Info)
    End Function

    Public Shared Function Warning(text As String) As ResolutionNotice
        Return New ResolutionNotice(text, ResolutionSeverity.Warning)
    End Function

    Public Shared Function Fault(text As String) As ResolutionNotice
        Return New ResolutionNotice(text, ResolutionSeverity.Fault)
    End Function

    Public Overrides Function ToString() As String
        Return Text
    End Function
End Class

Public Module ResolutionNotices

    ''' <summary>Adds <paramref name="notice"/> unless its text is there, the case ignored; given twice with two classes, the gravest one stays.</summary>
    <Extension>
    Public Sub AddOnce(notices As List(Of ResolutionNotice), notice As ResolutionNotice)
        Dim i = notices.FindIndex(Function(n) String.Equals(n.Text, notice.Text, StringComparison.OrdinalIgnoreCase))
        If i < 0 Then
            notices.Add(notice)
        ElseIf notice.Severity > notices(i).Severity Then
            notices(i) = notice
        End If
    End Sub

    <Extension>
    Public Sub AddOnce(notices As List(Of ResolutionNotice), more As IEnumerable(Of ResolutionNotice))
        For Each n In more : notices.AddOnce(n) : Next
    End Sub

    ''' <summary>One line for a status bar: <paramref name="text"/> and the notices that fit after it (<paramref name="fits"/>), the gravest first, and how many are left out. When not one fits after
    ''' the text, the notices go without it: what is wrong is worth more than what was drawn.</summary>
    Public Function StatusLine(text As String, notices As IReadOnlyList(Of ResolutionNotice), fits As Func(Of String, Boolean)) As String
        If notices Is Nothing OrElse notices.Count = 0 Then Return text
        Dim ordered = ByGravity(notices)
        For Each head As String In {text, ""}.Distinct()
            For shown = ordered.Count To 1 Step -1
                Dim parts = ordered.Take(shown).Select(Function(n) n.Text)
                If head <> "" Then parts = parts.Prepend(head)
                Dim line = String.Join(" | ", parts) & If(shown = ordered.Count, "", $" (+{ordered.Count - shown} more)")
                If fits(line) Then Return line
            Next
        Next
        Return ordered(0).Text
    End Function

    ''' <summary>All of it, for the bar's tooltip and the log: the text and each notice with its class, one per line.</summary>
    Public Function FullText(text As String, notices As IReadOnlyList(Of ResolutionNotice)) As String
        If notices Is Nothing OrElse notices.Count = 0 Then Return ""
        Dim lines = ByGravity(notices).Select(Function(n) $"{If(n.Severity = ResolutionSeverity.Fault, "ERROR", n.Severity.ToString().ToUpperInvariant())}: {n.Text}")
        If text <> "" Then lines = lines.Prepend(text)
        Return String.Join(Environment.NewLine, lines)
    End Function

    Private Function ByGravity(notices As IReadOnlyList(Of ResolutionNotice)) As List(Of ResolutionNotice)
        Return notices.OrderByDescending(Function(n) n.Severity).ToList()
    End Function

End Module

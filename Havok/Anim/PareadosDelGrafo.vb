Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports System.Linq
Imports FO4_Base_Library.Havok.Canon.Objects

' =====================================================================================================================================
' PareadosDelGrafo - what a behavior graph plays when the game sends it an event, for the animations of two actors of both games (S8 5.3, 5.5):
'  - Skyrim SE: each BSSynchronizedClipGenerator with the events that reach it.
'  - Fallout 4: the clip generators that an event of SyncAnimData (BGSSynchronizedAnimationManager, 0x140813770) reaches.
' An event reaches what is under the state its transition goes to, of each hkbStateMachine (the transitions of its states and the wildcard ones), down every
' pointer. A state machine on the way is entered by its start state (every one of its states when it chooses it at run time), or by toNestedStateId when the
' transition says so (FLAG_TO_NESTED_STATE_ID_IS_VALID).
' =====================================================================================================================================
Friend NotInheritable Class PareadoDelGrafo
    Public Nombre As String
    ''' <summary>SyncAnimPrefix, sAnimationBindingIndex and bApplyMotionFromRoot (GeneradorSincronizado).</summary>
    Public Prefijo As String
    Public Indice As Integer
    Public MovimientoDeLaRaiz As Boolean
    ''' <summary>The RelativeOffset of its pClipGenerator.</summary>
    Public Clip As Integer
    ''' <summary>The events that reach it.</summary>
    Public ReadOnly Eventos As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    Private Const FLAG_TO_NESTED_STATE_ID_IS_VALID As Integer = 8192      ' hkbStateMachineTransitionInfo.TransitionFlags, of the reflection of both games

    ''' <summary>Skyrim SE's synchronized generators of the graph, in the file's order.</summary>
    Public Shared Function DelGrafo(graph As HkxObjectGraph_Class) As List(Of PareadoDelGrafo)
        Dim r As New List(Of PareadoDelGrafo), porOffset As New Dictionary(Of Integer, PareadoDelGrafo)
        For Each o In graph.GetObjectsByClassName(HkObj_BSSynchronizedClipGenerator.NombreDeClase)
            Dim s = HkObj_BSSynchronizedClipGenerator.Read(graph, o)
            If s Is Nothing OrElse s.PClipGenerator Is Nothing Then Continue For
            Dim p As New PareadoDelGrafo With {.Nombre = If(s.Name, ""), .Prefijo = If(s.SyncAnimPrefix, ""), .Indice = s.SAnimationBindingIndex, .MovimientoDeLaRaiz = s.BApplyMotionFromRoot,
                                               .Clip = s.PClipGenerator.RelativeOffset}
            r.Add(p)
            porOffset(o.RelativeOffset) = p
        Next
        If r.Count = 0 Then Return r
        For Each a In Alcance(graph, Nothing)
            Dim p As PareadoDelGrafo = Nothing
            If porOffset.TryGetValue(a.Objeto.RelativeOffset, p) Then p.Eventos.Add(a.Evento)
        Next
        Return r
    End Function

    ''' <summary>Skyrim SE: the RelativeOffsets of the hkbClipGenerators a synchronized generator plays.</summary>
    Public Shared Function ClipsSincronizados(graph As HkxObjectGraph_Class) As HashSet(Of Integer)
        Return graph.GetObjectsByClassName(HkObj_BSSynchronizedClipGenerator.NombreDeClase).Select(Function(o) HkObj_BSSynchronizedClipGenerator.Read(graph, o)?.PClipGenerator).
                     Where(Function(c) c IsNot Nothing).Select(Function(c) c.RelativeOffset).ToHashSet()
    End Function

    ''' <summary>Fallout 4: the RelativeOffsets of the hkbClipGenerators and hkbBehaviorReferenceGenerators that <paramref name="eventos"/> reach.</summary>
    Public Shared Function ClipsQueAlcanzan(graph As HkxObjectGraph_Class, eventos As HashSet(Of String)) As HashSet(Of Integer)
        Return Alcance(graph, eventos).Where(Function(a) a.Objeto.ClassName = HkObj_HkbClipGenerator.NombreDeClase OrElse a.Objeto.ClassName = HkObj_HkbBehaviorReferenceGenerator.NombreDeClase).
                                       Select(Function(a) a.Objeto.RelativeOffset).ToHashSet()
    End Function

    ''' <summary>Every object each event reaches; only <paramref name="eventos"/> when given.</summary>
    Private Shared Iterator Function Alcance(graph As HkxObjectGraph_Class, eventos As HashSet(Of String)) As IEnumerable(Of (Evento As String, Objeto As HkxVirtualObjectGraph_Class))
        Dim sd = graph.GetObjectsByClassName(HkObj_HkbBehaviorGraphStringData.NombreDeClase).FirstOrDefault()
        Dim nombres = If(sd Is Nothing, Nothing, HkObj_HkbBehaviorGraphStringData.Read(graph, sd)?.EventNames)
        If nombres Is Nothing Then Return
        Dim maquinas As New Dictionary(Of Integer, HkObj_HkbStateMachine)
        For Each o In graph.GetObjectsByClassName(HkObj_HkbStateMachine.NombreDeClase)
            maquinas(o.RelativeOffset) = HkObj_HkbStateMachine.Read(graph, o)
        Next
        For Each sm In maquinas.Values
            Dim estados = sm.States.Where(Function(s) s IsNot Nothing).ToList()
            For Each t In estados.Select(Function(s) s.TransitionsObj).Append(sm.WildcardTransitionsObj).Where(Function(l) l IsNot Nothing).SelectMany(Function(l) l.Transitions)
                If t Is Nothing OrElse t.EventId < 0 OrElse t.EventId >= nombres.Count OrElse nombres(t.EventId) Is Nothing Then Continue For
                If eventos IsNot Nothing AndAlso Not eventos.Contains(nombres(t.EventId)) Then Continue For
                Dim idDestino = t.ToStateId
                Dim destino = estados.FirstOrDefault(Function(s) s.StateId = idDestino)
                If destino Is Nothing Then Continue For
                Dim vistos As New HashSet(Of Integer), hallados As New List(Of HkxVirtualObjectGraph_Class)
                Bajar(graph, destino.Generator, If((t.Flags And FLAG_TO_NESTED_STATE_ID_IS_VALID) <> 0, t.ToNestedStateId, New Integer?()), maquinas, vistos, hallados)
                For Each h In hallados : Yield (nombres(t.EventId), h) : Next
            Next
        Next
    End Function

    Private Shared Sub Bajar(graph As HkxObjectGraph_Class, o As HkxVirtualObjectGraph_Class, anidado As Integer?, maquinas As Dictionary(Of Integer, HkObj_HkbStateMachine),
                             vistos As HashSet(Of Integer), hallados As List(Of HkxVirtualObjectGraph_Class))
        If o Is Nothing OrElse Not vistos.Add(o.RelativeOffset) Then Return
        Dim sm As HkObj_HkbStateMachine = Nothing
        If maquinas.TryGetValue(o.RelativeOffset, sm) Then
            Dim elige = sm.StartStateChooser IsNot Nothing OrElse sm.StartStateIdSelector IsNot Nothing
            For Each s In sm.States
                If s Is Nothing Then Continue For
                If If(anidado.HasValue, s.StateId = anidado.Value, elige OrElse s.StateId = sm.StartStateId) Then Bajar(graph, s.Generator, Nothing, maquinas, vistos, hallados)
            Next
            Return
        End If
        ' a state or a list of transitions is walked only from its machine
        If o.ClassName = HkObj_HkbStateMachineStateInfo.NombreDeClase OrElse o.ClassName = HkObj_HkbStateMachineTransitionInfoArray.NombreDeClase Then Return
        hallados.Add(o)
        For Each a In graph.Apuntados(o) : Bajar(graph, a.Destino, Nothing, maquinas, vistos, hallados) : Next
    End Sub
End Class

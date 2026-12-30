Imports System.Collections.Concurrent
Imports System.Collections.Generic
Imports System.Linq
Imports System.Runtime.CompilerServices
Imports NiflySharp
Imports NiflySharp.Blocks
Imports Hk = FO4_Base_Library.Havok.Canon.Objects

''' <summary>SKYRIM SE: THE PIECE'S OWN BEHAVIOR GRAPH AT REST (pre-S7, the list of 19-dec point 3; RE-Tooling docs\pre_s7_s7\propuesta_lista_19dic.md 3
''' and re\lista_19dic). A model whose root carries a BSBehaviorGraphExtraData named "BGED" gets a graph of its own when the game hangs it
''' (SkyrimSE.exe 0x140218E50 -&gt; 0x14021E080 -&gt; 0x14021E4D0 -&gt; 0x140549600), and that graph says which sequences of the model's
''' NiControllerManager run: BGSGamebryoSequenceGenerator activates one by its NAME (0x14054C830). The preview holds the model in the state the graph
''' settles in with nothing but what the two files declare - the NIF and its graph -, the same rule for every piece, worn or loose, and no script, no
''' list of names (user decisions of 20-dec-2026: "No quiero que copies guiones o adivines nada hardcodeado"; "Si, leerlo en todas"). What a script of
''' the game sends to a graph is therefore not shown.
''' <para>THE REST (<see cref="RestOf"/>): from hkbBehaviorGraph.rootGenerator down through what is ACTIVE only, the time run by the events that are born
''' by themselves - the text keys of a running sequence (0x14054CAD0), the triggers of a running clip, the enter and exit events of a state - until none
''' is left to be born. The classes that are active in the 1,320 installed graphs, the closed list: hkbStateMachine (the generator of its current
''' state; it starts in startStateId, or in the initial value of the variable bound to it), BGSGamebryoSequenceGenerator (a sequence and its weight,
''' 0x140BAFA60), hkbClipGenerator (a Havok animation: it writes the hkVis float slots of the graph; nothing else on the NIF; its triggers and its length count), hkbBlenderGenerator (every
''' child), hkbModifierGenerator (its generator; a hkbDampingModifier's damped variable ends in the value it chases), hkbManualSelectorGenerator (the
''' selected child). Any other: nothing of it is applied, and the log says so.</para>
''' <para>WHAT THE SEQUENCES WRITE (<see cref="ActiveItems"/>, <see cref="TransformWriteOf"/>): each controlled block of an active sequence puts its
''' interpolator in the blend interpolator of its controller (0x140F57D50 -&gt; AddInterpInfo 0x140F5C410; the weight and the time of every frame,
''' 0x140F57670..6E1); from there the value is the blend's own law (ControllerRestLaw / TransformRestLaw). Nothing here touches a block of the file.</para>
''' <para>WHAT THE CLIPS WRITE (<see cref="ReadSlots"/>; S8, user decision of 7-dec-2026): the hkVis:&lt;node&gt; float slots of the graph's rig (RanurasHkVis), each one the
''' visibility of ONE node, the first of that name from the root down (0x140BDD1A0 -&gt; 0x140FDDAC0 -&gt; 0x140EE23A0). Who wins over a NiVisController of the same node is in
''' NifSceneVisibility.VisibleAtRestOfFile. Fallout 4 has the same slots (<see cref="BuildFo4Slots"/>): only they are read of its graphs.</para></summary>
Friend Module SseOwnGraphLaw

    ' ---- the graph ----

    Friend Enum GraphNodeKind
        StateMachine
        Selector
        Blender
        ModifierGenerator
        Sequence
        Clip
        Other
    End Enum

    ''' <summary>A transition of a state machine: its event (lower case), its target state, and whether it carries a condition (taken, and counted).</summary>
    Friend Structure GraphTransition
        Friend EventName As String
        Friend ToState As Integer
        Friend Conditional As Boolean
    End Structure

    Friend NotInheritable Class GraphState
        Friend Name As String
        Friend Generator As GraphNode
        Friend Transitions As New List(Of GraphTransition)
        Friend EnterEvents As New List(Of String)
        Friend ExitEvents As New List(Of String)
    End Class

    ''' <summary>One generator of a graph, with what its class's rule reads (resolved: the packfile is not kept).</summary>
    Friend NotInheritable Class GraphNode
        Friend Kind As GraphNodeKind = GraphNodeKind.Other
        Friend ClassName As String
        Friend Name As String
        ''' <summary>StateMachine: startStateId; Selector: selectedGeneratorIndex - the file's value, or the variable bound to it (-1: none).</summary>
        Friend Start As Integer
        Friend StartVariable As Integer = -1
        Friend States As New Dictionary(Of Integer, GraphState)
        Friend Wildcards As New List(Of GraphTransition)
        ''' <summary>Selector / Blender: the children in order; ModifierGenerator: its generator. Nothing = a null link.</summary>
        Friend Children As GraphNode() = Array.Empty(Of GraphNode)()
        ''' <summary>ModifierGenerator: the hkbDampingModifiers it applies, (the variable it reads, the variable it writes).</summary>
        Friend Dampers As New List(Of (Raw As Integer, Damped As Integer))
        ''' <summary>Sequence: the name (+0x48), eBlendModeFunction (+0x50), fPercent (+0x54) and the variable bound to it (-1: none).</summary>
        Friend Sequence As String
        Friend BlendFunction As Integer
        Friend Percent As Single
        Friend PercentVariable As Integer = -1
        ''' <summary>Clip: its length (Nothing: its animation is not installed), whether it repeats, its triggers by time.</summary>
        Friend Duration As Double?
        Friend Loops As Boolean
        Friend Triggers As New List(Of (Time As Double, EventName As String))
        ''' <summary>Clip: what it leaves at its rest in each hkVis slot of the rig (OwnGraph.Slots); Nothing: no slot, or its animation is not installed.</summary>
        Friend SlotValues As Single()
        ''' <summary>Clip: additive (RanurasHkVis.CuentaEnMezcla).</summary>
        Friend Additive As Boolean
    End Class

    Friend NotInheritable Class OwnGraph
        Friend Root As GraphNode
        Friend Variables As Integer()
        Friend VariableNames As String()
        ''' <summary>The hkVis slots of its rig; Nothing without any.</summary>
        Friend Slots As RanurasHkVis
    End Class

    ''' <summary>hkbStateMachine::TransitionInfo, FLAG_DISABLED.</summary>
    Private Const DisabledTransition As Integer = 32
    ''' <summary>hkbClipGenerator::PlaybackMode, MODE_LOOPING.</summary>
    Private Const ModeLooping As Integer = 1
    Private Const ModeSinglePlay As Integer = 0
    Private Const ModeUserControlled As Integer = 2

    ''' <summary>The graph of a project file, from the same reading of project, character and behavior the actors' graphs use
    ''' (BehaviorClipEnumerator.GrafoDelProyecto). Nothing = one of the files is not there.</summary>
    Friend Function ReadGraph(project As String, loader As Func(Of String, Byte()), Optional isFallout4 As Boolean = False) As OwnGraph
        Dim p = BehaviorClipEnumerator.GrafoDelProyecto(project, loader, isFallout4)
        If p.Behavior Is Nothing Then Return Nothing
        Dim bg = Hk.HkObj_HkbBehaviorGraph.Todos(p.Behavior).FirstOrDefault()
        If bg Is Nothing OrElse bg.RootGenerator Is Nothing Then Return Nothing
        Dim rig = BehaviorClipEnumerator.LoadFirstHkxCandidate(loader, p.Rig)
        Dim slots = If(rig Is Nothing, Nothing, RanurasHkVis.DelRig(HkxObjectGraphParser_Class.BuildGraph(HkxPackfileParser_Class.Parse(rig)).EsqueletoDeAnimacion()))
        Dim lector As New GraphReader(project, p.Behavior, p.ArchivoDelClip, loader, bg, slots, isFallout4)
        Return New OwnGraph With {
            .Root = lector.Read(bg.RootGenerator),
            .Slots = slots,
            .Variables = If(lector.Initials, New List(Of Hk.HkObj_HkbVariableValue)).Select(Function(v) If(v Is Nothing, 0, v.Value)).ToArray(),
            .VariableNames = If(bg.DataObj?.StringDataObj?.VariableNames, New List(Of String)).ToArray()}
    End Function

    ''' <summary>The generators of one behavior file, each read once by its place in the file (a link back finds the one already there).</summary>
    Private NotInheritable Class GraphReader
        Private ReadOnly _project As String
        Private ReadOnly _g As HkxObjectGraph_Class
        Private ReadOnly _clipFile As Func(Of String, String)
        Private ReadOnly _loader As Func(Of String, Byte())
        Private ReadOnly _events As String()
        Private ReadOnly _nodes As New Dictionary(Of Integer, GraphNode)
        Private ReadOnly _slots As RanurasHkVis
        Private ReadOnly _isFallout4 As Boolean
        Friend ReadOnly Initials As List(Of Hk.HkObj_HkbVariableValue)

        Friend Sub New(project As String, g As HkxObjectGraph_Class, clipFile As Func(Of String, String), loader As Func(Of String, Byte()), bg As Hk.HkObj_HkbBehaviorGraph,
                       slots As RanurasHkVis, isFallout4 As Boolean)
            _project = project : _g = g : _clipFile = clipFile : _loader = loader : _slots = slots : _isFallout4 = isFallout4
            Initials = bg.DataObj?.VariableInitialValuesObj?.WordVariableValues
            _events = If(bg.DataObj?.StringDataObj?.EventNames, New List(Of String)).Select(Function(e) If(e, "").ToLowerInvariant()).ToArray()
        End Sub

        ''' <summary>The event of a number, in lower case (the game's names ignore the case); Nothing = no such event: nothing sends it.</summary>
        Private Function EventOf(id As Integer) As String
            Return If(id >= 0 AndAlso id < _events.Length, _events(id), Nothing)
        End Function

        Private Function TransitionsOf(t As Hk.HkObj_HkbStateMachineTransitionInfoArray) As List(Of GraphTransition)
            Dim r As New List(Of GraphTransition)
            If t Is Nothing Then Return r
            For Each x In t.Transitions
                If x Is Nothing OrElse (x.Flags And DisabledTransition) <> 0 Then Continue For
                Dim e = EventOf(x.EventId)
                If e IsNot Nothing Then r.Add(New GraphTransition With {.EventName = e, .ToState = x.ToStateId, .Conditional = x.Condition IsNot Nothing})
            Next
            Return r
        End Function

        Private Function EventsOf(a As Hk.HkObj_HkbStateMachineEventPropertyArray) As List(Of String)
            If a Is Nothing Then Return New List(Of String)
            Return a.Events.Where(Function(x) x IsNot Nothing).Select(Function(x) EventOf(x.Id)).Where(Function(x) x IsNot Nothing).ToList()
        End Function

        Friend Function Read(o As HkxVirtualObjectGraph_Class) As GraphNode
            If o Is Nothing Then Return Nothing
            Dim n As GraphNode = Nothing
            If _nodes.TryGetValue(o.RelativeOffset, n) Then Return n
            n = New GraphNode With {.ClassName = o.ClassName}
            _nodes(o.RelativeOffset) = n
            Dim sm = Hk.HkObj_HkbStateMachine.Leer(_g, o)
            If sm IsNot Nothing Then ReadMachine(n, sm) : Return n
            Dim mg = Hk.HkObj_HkbModifierGenerator.Leer(_g, o)
            If mg IsNot Nothing Then ReadModifiers(n, mg) : Return n
            Dim ms = Hk.HkObj_HkbManualSelectorGenerator.Leer(_g, o)
            If ms IsNot Nothing Then
                n.Kind = GraphNodeKind.Selector : n.Name = ms.Name
                n.Start = ms.SelectedGeneratorIndex : n.StartVariable = BoundVariable(ms.VariableBindingSetObj, "selectedGeneratorIndex")
                n.Children = ms.Generators.Select(Function(x) Read(x?.Source)).ToArray()
                Return n
            End If
            Dim bl = Hk.HkObj_HkbBlenderGenerator.Leer(_g, o)
            If bl IsNot Nothing Then
                n.Kind = GraphNodeKind.Blender : n.Name = bl.Name
                n.Children = bl.Children.Select(Function(x) Read(x?.Generator)).ToArray()
                Return n
            End If
            Dim sq = Hk.HkObj_BGSGamebryoSequenceGenerator.Leer(_g, o)
            If sq IsNot Nothing Then
                n.Kind = GraphNodeKind.Sequence : n.Name = sq.Name
                n.Sequence = If(sq.PSequence, "") : n.BlendFunction = sq.EBlendModeFunction
                n.Percent = sq.FPercent : n.PercentVariable = BoundVariable(sq.VariableBindingSetObj, "fPercent")
                Return n
            End If
            Dim cl = Hk.HkObj_HkbClipGenerator.Leer(_g, o)
            If cl IsNot Nothing Then ReadClip(n, cl) : Return n
            NotApplied("generator", o.ClassName)
            Return n
        End Function

        Private Sub ReadMachine(n As GraphNode, sm As Hk.HkObj_HkbStateMachine)
            n.Kind = GraphNodeKind.StateMachine : n.Name = sm.Name
            n.Start = sm.StartStateId : n.StartVariable = BoundVariable(sm.VariableBindingSetObj, "startStateId")
            n.Wildcards = TransitionsOf(sm.WildcardTransitionsObj)
            For Each s In sm.States
                If s Is Nothing Then Continue For
                n.States(s.StateId) = New GraphState With {.Name = s.Name, .Generator = Read(s.Generator), .Transitions = TransitionsOf(s.TransitionsObj),
                                                           .EnterEvents = EventsOf(s.EnterNotifyEventsObj), .ExitEvents = EventsOf(s.ExitNotifyEventsObj)}
            Next
        End Sub

        Private Sub ReadModifiers(n As GraphNode, mg As Hk.HkObj_HkbModifierGenerator)
            n.Kind = GraphNodeKind.ModifierGenerator : n.Name = mg.Name
            n.Children = {Read(mg.Generator)}
            For Each m In BehaviorClipEnumerator.ModificadoresEncendidos(_g, mg.Modifier, Initials, New HashSet(Of Integer))
                Dim d = Hk.HkObj_HkbDampingModifier.Leer(_g, m)
                If d Is Nothing Then NotApplied("modifier", m.ClassName) : Continue For
                If Not d.EnableScalarDamping Then Continue For
                Dim raw = BoundVariable(d.VariableBindingSetObj, "rawValue"), damped = BoundVariable(d.VariableBindingSetObj, "dampedValue")
                If raw >= 0 AndAlso damped >= 0 Then n.Dampers.Add((raw, damped))
            Next
        End Sub

        ''' <summary>A clip: its length is the animation's without the cropped ends, at its speed; a trigger counts from the start, or from the end of the clip.</summary>
        Private Sub ReadClip(n As GraphNode, cl As Hk.HkObj_HkbClipGenerator)
            n.Kind = GraphNodeKind.Clip : n.Name = If(cl.AnimationName, "")
            n.Loops = cl.Mode = ModeLooping
            Dim v = If(cl.PlaybackSpeed = 0.0F, 1.0R, CDbl(cl.PlaybackSpeed))
            Dim a = BehaviorClipEnumerator.AnimacionDelArchivo(_clipFile(n.Name), _loader), total = a.Duracion
            If total.HasValue Then n.Duration = (total.Value - cl.CropStartAmountLocalTime - cl.CropEndAmountLocalTime) / v
            If total.HasValue AndAlso _slots IsNot Nothing Then
                Dim ligado = a.Grafo.BindingPrincipal()
                n.Additive = ligado IsNot Nothing AndAlso GeneradorSincronizado.SinGenerador.EsAditivo(ligado.BlendHint)
                n.SlotValues = _slots.Valores(a.Grafo.MuestreadorDe(a.Objeto), ligado?.FloatTrackToFloatSlotIndices, If(ligado Is Nothing, 0, ligado.BlendHint), Not _isFallout4, ClipTimeAtRest(cl, total.Value))
            End If
            If cl.TriggersObj Is Nothing Then Return
            For Each t In cl.TriggersObj.Triggers
                Dim e = If(t?.Event Is Nothing, Nothing, EventOf(t.Event.Id))
                If e Is Nothing OrElse (t.RelativeToEndOfClip AndAlso Not n.Duration.HasValue) Then Continue For
                n.Triggers.Add((If(t.RelativeToEndOfClip, n.Duration.Value, 0.0R) + t.LocalTime / v, e))
            Next
            n.Triggers = n.Triggers.OrderBy(Function(t) t.Time).ToList()
        End Sub

        ''' <summary>The time of the animation a clip holds at the preview's rest: a user controlled one, the fraction it carries; one played once, the end it reached; one that
        ''' repeats, its start (as SequenceTimeAtRest). In the installed corpus every clip of a graph with hkVis slots is at 0: 100 user controlled, with fraction 0, and 3 that
        ''' repeat.</summary>
        Private Shared Function ClipTimeAtRest(cl As Hk.HkObj_HkbClipGenerator, duration As Single) As Single
            Select Case cl.Mode
                Case ModeUserControlled : Return cl.UserControlledTimeFraction * duration
                Case ModeSinglePlay : Return duration - cl.CropEndAmountLocalTime
                Case Else : Return cl.StartTime + cl.CropStartAmountLocalTime
            End Select
        End Function

        Private Sub NotApplied(what As String, className As String)
            Dim p = _project
            Logger.LogLazy(Function() $"[OWN-GRAPH] {p}: a {what} of class {className} is not applied")
        End Sub
    End Class

    ''' <summary>The graph variable bound to a member (hkbVariableBindingSet: memberPath, BINDING_TYPE_VARIABLE, the whole value); -1 = none.</summary>
    Private Function BoundVariable(bs As Hk.HkObj_HkbVariableBindingSet, member As String) As Integer
        If bs Is Nothing Then Return -1
        For Each b In bs.Bindings
            If b IsNot Nothing AndAlso b.BindingType = 0 AndAlso b.BitIndex = -1 AndAlso String.Equals(b.MemberPath, member, StringComparison.Ordinal) Then Return b.VariableIndex
        Next
        Return -1
    End Function

    ' ---- the rest ----

    ''' <summary>What the rest reads of a NiControllerSequence, in seconds of the graph: its length, whether it repeats (cycle LOOP, 0x14054C9A7..AE) and its
    ''' text keys by time.</summary>
    Friend NotInheritable Class SequenceTiming
        Friend Length As Double
        Friend Loops As Boolean
        Friend Keys As New List(Of (Time As Double, EventName As String))
    End Class

    ''' <summary>A generator the graph holds: a sequence with its name and weight, a clip, or Other - a class not applied, a null link (Node Nothing) or a state
    ''' that does not exist.</summary>
    Friend Structure GraphLeaf
        Friend Node As GraphNode
        Friend Kind As GraphNodeKind
        Friend Name As String
        Friend Weight As Single
    End Structure

    Friend NotInheritable Class GraphRest
        Friend Leaves As New List(Of GraphLeaf)
        ''' <summary>False = the graph never settles (a ring of states): the model stays as its file.</summary>
        Friend Settled As Boolean
        ''' <summary>A blender is on the way of what it holds.</summary>
        Friend Mixed As Boolean
        ''' <summary>Every step the graph took: its time and the leaves it held.</summary>
        Friend ReadOnly History As New List(Of (Time As Double, Leaves As List(Of GraphLeaf)))
        Friend ConditionsTaken As Integer
    End Class

    ''' <summary>The weight of a sequence each frame (0x140BAFA60, written at 0x14054CA69): 1; fPercent with eBlendModeFunction 1; 1 - fPercent with 2;
    ''' held to [0, 1] (0x140BAFA91..A96). fPercent is the bound variable's value (its bits) when one is bound.</summary>
    Friend Function SequenceWeight(n As GraphNode, variables As Integer()) As Single
        Dim p = n.Percent
        If n.PercentVariable >= 0 AndAlso n.PercentVariable < variables.Length Then p = BitConverter.Int32BitsToSingle(variables(n.PercentVariable))
        Dim w = If(n.BlendFunction = 1, p, If(n.BlendFunction = 2, 1.0F - p, 1.0F))
        Return Math.Min(1.0F, Math.Max(0.0F, w))
    End Function

    ''' <summary>The graph being run: its variables, the current state of each machine, and what one walk finds active.</summary>
    Private NotInheritable Class Walker
        Private ReadOnly _variables As Integer()
        Friend ReadOnly Current As New Dictionary(Of GraphNode, Integer)(ReferenceEqualityComparer.Instance)
        ''' <summary>The active machines, from the root down.</summary>
        Friend ReadOnly Machines As New List(Of GraphNode)
        Friend ReadOnly Leaves As New List(Of GraphLeaf)
        ''' <summary>The machines this walk started.</summary>
        Friend ReadOnly Started As New List(Of GraphNode)
        Friend Mixed As Boolean
        Private ReadOnly _dampers As New List(Of (Raw As Integer, Damped As Integer))
        Private ReadOnly _path As New HashSet(Of GraphNode)(ReferenceEqualityComparer.Instance)

        Friend Sub New(variables As Integer())
            _variables = variables
        End Sub

        Private Function ValueOf(variable As Integer, own As Integer) As Integer
            Return If(variable >= 0 AndAlso variable < _variables.Length, _variables(variable), own)
        End Function

        ''' <summary>What is active from <paramref name="root"/>. A damped variable ends in the one it chases (hkbDampingModifier, whatever its speed), so the
        ''' walk is repeated with it until nothing changes: one pass per damper is the longest chain of them. A machine that is no longer active is forgotten:
        ''' it starts again in its start state when it comes back.</summary>
        Friend Sub Walk(root As GraphNode)
            Started.Clear()
            Dim pasada = 0
            Do
                Machines.Clear() : Leaves.Clear() : _dampers.Clear() : Mixed = False
                Visit(root)
                Dim cambio = False
                For Each d In _dampers
                    If d.Raw >= _variables.Length OrElse d.Damped >= _variables.Length OrElse _variables(d.Raw) = _variables(d.Damped) Then Continue For
                    _variables(d.Damped) = _variables(d.Raw) : cambio = True
                Next
                pasada += 1
                If Not cambio OrElse pasada > _dampers.Count Then Exit Do
            Loop
#If DEBUG Then
            ' ParityGate own-graph-rest's directed mutant: the machines of the states that are not active run too
            If Fo4GBufferConstants.GateMutantOn("og-inactive-machines") Then
                Dim i = 0
                While i < Machines.Count
                    For Each s In Machines(i).States.Values
                        If s.Generator IsNot Nothing AndAlso s.Generator.Kind = GraphNodeKind.StateMachine AndAlso Not Machines.Contains(s.Generator) Then Visit(s.Generator)
                    Next
                    i += 1
                End While
            End If
#End If
            For Each m In Current.Keys.Where(Function(x) Not Machines.Contains(x)).ToList() : Current.Remove(m) : Next
        End Sub

        Private Sub Visit(n As GraphNode)
            If n Is Nothing Then Leaves.Add(New GraphLeaf With {.Kind = GraphNodeKind.Other}) : Return
            If Not _path.Add(n) Then Return                                            ' a generator inside itself: the file's loop is not followed
            Select Case n.Kind
                Case GraphNodeKind.StateMachine
                    Machines.Add(n)
                    If Not Current.ContainsKey(n) Then
                        Current(n) = ValueOf(n.StartVariable, n.Start)
                        Started.Add(n)
                    End If
                    Dim s As GraphState = Nothing
                    If n.States.TryGetValue(Current(n), s) Then Visit(s.Generator) Else Leaves.Add(New GraphLeaf With {.Kind = GraphNodeKind.Other})
                Case GraphNodeKind.ModifierGenerator
                    _dampers.AddRange(n.Dampers)
                    Visit(n.Children(0))
                Case GraphNodeKind.Selector
                    Dim i = ValueOf(n.StartVariable, n.Start)
                    Visit(If(i >= 0 AndAlso i < n.Children.Length, n.Children(i), Nothing))
                Case GraphNodeKind.Blender
                    Mixed = True
                    For Each c In n.Children : Visit(c) : Next
                Case GraphNodeKind.Sequence
                    Leaves.Add(New GraphLeaf With {.Node = n, .Kind = n.Kind, .Name = n.Sequence, .Weight = SequenceWeight(n, _variables)})
                Case Else
                    Leaves.Add(New GraphLeaf With {.Node = n, .Kind = n.Kind, .Name = n.Name})
            End Select
            _path.Remove(n)
        End Sub
    End Class

    ''' <summary>THE STATE THE GRAPH SETTLES IN by itself (the module's doc). <paramref name="sequences"/>: the model's, by name - the game asks for them by a
    ''' BSFixedString, which ignores the case (0x140EB0FD0..FE2, 0x140EB2C20), and so do its events: the text key "end" IS the event "End".
    ''' <paramref name="variables"/>: initial values given by a gate (Nothing: the graph's).
    ''' <para>Each turn: the enter / exit events waiting, in order; with none, the first text key or trigger of a running leaf some active machine listens to (a
    ''' sequence or clip that does not repeat gives each once). Every active machine hears the event, from the root down: the transitions of its state, then its
    ''' wildcards. The same states meeting the same event from the same source twice = a ring: not settled.</para></summary>
    Friend Function RestOf(g As OwnGraph, sequences As IReadOnlyDictionary(Of String, SequenceTiming), Optional variables As Integer() = Nothing) As GraphRest
        Dim r As New GraphRest()
        Dim w As New Walker(CType(If(variables, g.Variables).Clone(), Integer()))
        Dim t = 0.0R
        Dim since As New Dictionary(Of Object, Double)                                  ' what runs (a sequence by its name, a clip by itself): when it started
        Dim waiting As New List(Of String)
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        Dim ids As New Dictionary(Of GraphNode, Integer)(ReferenceEqualityComparer.Instance)
        Dim idOf = Function(n As GraphNode) As Integer
                       Dim i As Integer
                       If Not ids.TryGetValue(n, i) Then i = ids.Count : ids(n) = i
                       Return i
                   End Function
        Do
            w.Walk(g.Root)
            For Each m In w.Started
                Dim s As GraphState = Nothing
                If m.States.TryGetValue(w.Current(m), s) Then waiting.AddRange(s.EnterEvents)
            Next
            Dim running As New List(Of (Key As Object, Length As Double?, Loops As Boolean, Keys As List(Of (Time As Double, EventName As String))))
            Dim keys As New HashSet(Of Object)
            For Each h In w.Leaves
                Dim q As SequenceTiming = Nothing
                If h.Kind = GraphNodeKind.Sequence AndAlso sequences.TryGetValue(h.Name, q) Then
                    Dim k As Object = h.Name.ToLowerInvariant()
                    If keys.Add(k) Then running.Add((k, q.Length, q.Loops, q.Keys))
                ElseIf h.Kind = GraphNodeKind.Clip AndAlso keys.Add(h.Node) Then
                    running.Add((h.Node, h.Node.Duration, h.Node.Loops, h.Node.Triggers))
                End If
            Next
            For Each k In since.Keys.Where(Function(x) Not keys.Contains(x)).ToList() : since.Remove(k) : Next
            For Each k In keys
                If Not since.ContainsKey(k) Then since(k) = t
            Next
            r.Leaves = New List(Of GraphLeaf)(w.Leaves) : r.Mixed = w.Mixed
            r.History.Add((t, r.Leaves))
            Dim listeners As New Dictionary(Of String, List(Of (Machine As GraphNode, Transition As GraphTransition)))(StringComparer.Ordinal)
            For Each m In w.Machines
                Dim s As GraphState = Nothing
                Dim own = If(m.States.TryGetValue(w.Current(m), s), s.Transitions.Concat(m.Wildcards), m.Wildcards)
                For Each x In own
                    If x.ToState = w.Current(m) Then Continue For
                    Dim l As List(Of (Machine As GraphNode, Transition As GraphTransition)) = Nothing
                    If Not listeners.TryGetValue(x.EventName, l) Then l = New List(Of (Machine As GraphNode, Transition As GraphTransition)) : listeners(x.EventName) = l
                    l.Add((m, x))
                Next
            Next
            waiting.RemoveAll(Function(e) Not listeners.ContainsKey(e))
            Dim nextEvent As String = Nothing, source = "", at = t
            If waiting.Count > 0 Then
                nextEvent = waiting(0)
                waiting.RemoveAt(0)
            Else
                For Each c In running
                    For Each k In c.Keys
                        If Not listeners.ContainsKey(k.EventName) Then Continue For
                        Dim u = since(c.Key) + k.Time
                        If u < t Then
                            If Not c.Loops OrElse Not (c.Length.GetValueOrDefault() > 0.0R) Then Continue For            ' given already
                            u += c.Length.Value * Math.Ceiling((t - u) / c.Length.Value)
                        End If
                        If nextEvent IsNot Nothing AndAlso Not (u < at) Then Continue For
                        nextEvent = k.EventName : at = u
                        Dim nodo = TryCast(c.Key, GraphNode)
                        source = If(nodo Is Nothing, "s" & CStr(c.Key), "c" & idOf(nodo).ToString(Globalization.CultureInfo.InvariantCulture))
                    Next
                Next
            End If
            If nextEvent Is Nothing Then r.Settled = True : Return r
            t = Math.Max(t, at)
            Dim states = w.Current.Select(Function(kv) (Id:=idOf(kv.Key), State:=kv.Value)).OrderBy(Function(x) x.Id).Select(Function(x) $"{x.Id}:{x.State}")
            If Not seen.Add($"{String.Join(",", states)}|{nextEvent}|{source}") Then Return r
            Dim moved As New HashSet(Of GraphNode)(ReferenceEqualityComparer.Instance)
            For Each x In listeners(nextEvent)
                If Not moved.Add(x.Machine) Then Continue For
                If x.Transition.Conditional Then r.ConditionsTaken += 1
                Dim s As GraphState = Nothing
                If x.Machine.States.TryGetValue(w.Current(x.Machine), s) Then waiting.AddRange(s.ExitEvents)
                If x.Machine.States.TryGetValue(x.Transition.ToState, s) Then waiting.AddRange(s.EnterEvents)
                w.Current(x.Machine) = x.Transition.ToState
            Next
        Loop
    End Function

    ' ---- the graphs read, and the model's rest ----

    ''' <summary>A graph and the identity of every file it was read from (FilesDictionary's own rule of validity): a file that changes, appears or goes renews it.</summary>
    Private NotInheritable Class GraphMemo
        Friend Graph As OwnGraph
        Friend Files As List(Of (Path As String, Id As FilesDictionary_class.IdentidadDeLectura))
        Friend Function Valid() As Boolean
            Return Files.All(Function(f) FilesDictionary_class.IdentidadDeLectura.Iguales(f.Id, FilesDictionary_class.IdentidadDeLecturaDe(f.Path)))
        End Function
    End Class

    Private ReadOnly _graphs As New ConcurrentDictionary(Of String, GraphMemo)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>The graph of a project file of the load order, read once while its files stay the same (safe across threads: the worst case reads it twice).</summary>
    Friend Function GraphOf(project As String) As OwnGraph
        Return GraphOf(project, False)
    End Function

    ''' <summary>The same for a graph of either game.</summary>
    Private Function GraphOf(project As String, isFallout4 As Boolean) As OwnGraph
        Dim m As GraphMemo = Nothing
        If _graphs.TryGetValue(project, m) AndAlso m.Valid() Then Return m.Graph
        Dim files As New Dictionary(Of String, FilesDictionary_class.IdentidadDeLectura)(StringComparer.OrdinalIgnoreCase)
        Dim loader = Function(p As String) As Byte()
                         If Not files.ContainsKey(p) Then files(p) = FilesDictionary_class.IdentidadDeLecturaDe(p)
                         Return FilesDictionary_class.GetBytes(p)
                     End Function
        Dim g As OwnGraph = Nothing
        Try
            g = ReadGraph(project, loader, isFallout4)
        Catch ex As Exception
            Dim msg = ex.Message
            Logger.LogLazy(Function() $"[OWN-GRAPH] {project}: not readable ({msg}); the model stays as its file")
        End Try
        _graphs(project) = New GraphMemo With {.Graph = g, .Files = files.Select(Function(f) (f.Key, f.Value)).ToList()}
        Return g
    End Function

    ''' <summary>What a controlled block of an active sequence puts in a blend interpolator.</summary>
    Friend Structure ActiveItem
        Friend Interpolator As NiInterpolator
        Friend Weight As Single
        Friend Priority As Byte
        Friend Time As Single
    End Structure

    ''' <summary>What a NiMultiTargetTransformController writes on one of its targets at rest.</summary>
    Friend NotInheritable Class TransformWrite
        Friend Controller As NiMultiTargetTransformController
        Friend Items As List(Of ActiveItem)
        Friend Rest As TransformRestLaw.TransformRest?
        Friend Hole As String
        Friend OnPath As Boolean
    End Class

    Friend NotInheritable Class ModelRest
        Friend Project As String
        ''' <summary>Why the model keeps its file's state (Nothing: its graph speaks).</summary>
        Friend Reason As String
        Friend Graph As GraphRest
        ''' <summary>The active sequences of the model (weight, time), in activation order.</summary>
        Friend ReadOnly Active As New List(Of (Sequence As NiControllerSequence, Weight As Single, Time As Single))
        Friend ReadOnly Items As New Dictionary(Of NiBlendInterpolator, List(Of ActiveItem))(ReferenceEqualityComparer.Instance)
        Friend ReadOnly Transforms As New Dictionary(Of NiAVObject, TransformWrite)(ReferenceEqualityComparer.Instance)
        ''' <summary>The node of each hkVis slot the graph writes, and whether it shows it.</summary>
        Friend ReadOnly Slots As New Dictionary(Of NiAVObject, Boolean)(ReferenceEqualityComparer.Instance)
        ''' <summary>Fallout 4: the nodes whose slot the engine leaves without a value (ReadSlots).</summary>
        Friend ReadOnly UnwrittenSlots As New HashSet(Of NiAVObject)(ReferenceEqualityComparer.Instance)
        ''' <summary>The graph writes nothing on the model.</summary>
        Friend ReadOnly Property WritesNothing As Boolean
            Get
                Return Items.Count = 0 AndAlso Transforms.Count = 0 AndAlso Slots.Count = 0
            End Get
        End Property
    End Class

    ''' <summary>How a reader reads the model's own graph (propuesta_rendimiento_nif.md §3.10, rni-06: an argument, never the thread's state): AsTheLaw - the law's
    ''' answer, the graph unless it leaves a loose piece with nothing to see (the seat's NifStaticState.GraphLeavesLooseEmpty); Always - with the graph; Never -
    ''' without it (the file's state). The two readings LeavesLooseEmpty and TurnsOff compare.</summary>
    Friend Enum GraphReading
        AsTheLaw
        Always
        Never
    End Enum

    ''' <summary>The rest the model's own graph gives in <paramref name="lectura"/>: Nothing for a NIF that is not Skyrim SE's (TracedEngine), Never, and - as the law
    ''' reads - for a loose piece its graph leaves empty (<see cref="ShownAsFile"/>).</summary>
    Friend Function RestOfModel(nif As Nifcontent_Class_Manolo, Optional lectura As GraphReading = GraphReading.AsTheLaw) As ModelRest
        If nif Is Nothing OrElse lectura = GraphReading.Never Then Return Nothing
        If Not NifSceneVisibility.TracedEngine(nif).GetValueOrDefault(False) Then Return Nothing     ' no own graph outside Skyrim SE (BuildModelRestOf's first test), without asking the scope
        Dim e = NifStaticState.De(nif)
        Dim m = e.ModelRest
        If m Is Nothing OrElse lectura = GraphReading.Always OrElse Not e.GraphLeavesLooseEmpty Then Return m
        Return Nothing
    End Function

    ''' <summary>A LOOSE piece its own graph leaves with nothing to see - the blood of a dragon that is not hurt - is shown as the file has it, with a notice (user decision of
    ''' 20-dec-2026, "Mostrarlos con aviso"); put on an actor (GameAttachLaw.IsActorPiece, Nifcontent_Class_Manolo.PutOnAnActor) it stays empty, as in the game.</summary>
    Friend Function ShownAsFile(nif As Nifcontent_Class_Manolo) As Boolean
        If nif Is Nothing Then Return False
        Dim e = NifStaticState.De(nif)
        Return e.ModelRest IsNot Nothing AndAlso e.GraphLeavesLooseEmpty
    End Function

    ''' <summary>The notice of ShownAsFile (LoadState.MarkerShown).</summary>
    Friend ReadOnly Property ShownAsFileNotice As (Text As String, Id As PreviewModel.FrameNoticeId)
        Get
            Return ("Skyrim SE: at rest the game shows nothing of this piece, which its own behavior graph turns on and off; shown as the file has it", PreviewModel.FrameNoticeId.OwnGraphLeavesEmpty)
        End Get
    End Property

    ''' <summary>NifStaticState's builder of GraphLeavesLooseEmpty: with the graph nothing of the file is there to see (NifStaticState.SomethingToShow, Always), and without it
    ''' something is (Never). A piece put on an actor, or one whose graph writes nothing, is not.</summary>
    Friend Function LeavesLooseEmpty(nif As Nifcontent_Class_Manolo, m As ModelRest) As Boolean
        If m Is Nothing OrElse nif.PutOnAnActor OrElse m.WritesNothing Then Return False
        Dim e = NifStaticState.De(nif)
        Return Not e.SomethingToShow(True, GraphReading.Always) AndAlso e.SomethingToShow(True, GraphReading.Never)
    End Function

    ''' <summary>The piece's own graph turns <paramref name="shape"/> off: there would be something of it to see without the graph, and with it there is not
    ''' (NifStaticState.TurnedOffByGraph, made once). The export of the scene leaves it out, like the editor's markers (HelperShapeGate.IsHelperOrMarker).</summary>
    Friend Function TurnsOff(nif As Nifcontent_Class_Manolo, shape As INiShape) As Boolean
        If nif Is Nothing OrElse shape Is Nothing Then Return False
        Return NifStaticState.De(nif).TurnedOffByGraph(shape)
    End Function

    ''' <summary>NifStaticState's builder of TurnedOffByGraph: the shapes that show without the graph and not with it.</summary>
    Friend Function ShapesTurnedOff(nif As Nifcontent_Class_Manolo, m As ModelRest) As HashSet(Of INiShape)
        Dim r As New HashSet(Of INiShape)(ReferenceEqualityComparer.Instance)
        If m Is Nothing OrElse m.WritesNothing Then Return r
        For Each s In nif.GetShapes()
            Dim chain = NifSceneVisibility.ParentChain(nif, s)
            If Not ShapePaintLaw.ShowsAtRest(nif, s, chain, True, GraphReading.Always) AndAlso ShapePaintLaw.ShowsAtRest(nif, s, chain, True, GraphReading.Never) Then r.Add(s)
        Next
        Return r
    End Function

    ''' <summary>NifStaticState's builder of ModelRest: the model's rest - the graph, the sequences and their keys have no writer in the app; an edit makes the seat
    ''' again (NifStaticState.Editado). Nothing for a NIF that is not Skyrim SE's.</summary>
    Friend Function BuildModelRestOf(nif As Nifcontent_Class_Manolo) As ModelRest
        If nif Is Nothing OrElse nif.Blocks Is Nothing OrElse Not NifSceneVisibility.TracedEngine(nif).GetValueOrDefault(False) Then Return Nothing
#If DEBUG Then
        ' ParityGate own-graph-rest's directed mutant: the model's own graph not read, as before this law
        If Fo4GBufferConstants.GateMutantOn("og-not-read") Then Return Nothing
#End If
        Return BuildModelRest(nif, AddressOf GraphOf)
    End Function

#If DEBUG Then
    ''' <summary>DEBUG ONLY (ParityGate own-graph-rest): the rest a gate built for a NIF in memory, read by the laws as the model's own (a new version of its seat).</summary>
    Friend Sub PlaceForGate(nif As Nifcontent_Class_Manolo, m As ModelRest)
        NifStaticState.PlaceModelRestForGate(nif, m)
    End Sub
#End If

    ''' <summary>The graph the model carries, given by <paramref name="graphOfProject"/>; Nothing, with the reason in <paramref name="m"/>, when it has none that speaks.</summary>
    Private Function GraphOfModel(nif As Nifcontent_Class_Manolo, m As ModelRest, graphOfProject As Func(Of String, OwnGraph)) As OwnGraph
        Dim bged = TryCast(nif.ExtraDataDeRaizCargada("BGED"), BSBehaviorGraphExtraData)              ' on the root, one, in the 1,320 of the installed corpus
        If bged Is Nothing Then m.Reason = "no graph of its own" : Return Nothing
        m.Project = If(bged.BehaviourGraphFile?.String, "")
        ' Controls Base Skeleton: the graph is tied to the actor's 3D, not to the piece's (0x14021E417..43C)
        If (bged.ControlsBaseSkeleton.RawValue And &HFFUI) <> 0UI Then m.Reason = "its graph drives the actor's skeleton" : Return Nothing
        Dim g = graphOfProject(m.Project)
        If g Is Nothing Then m.Reason = "its graph is not installed" : Return Nothing
        Return g
    End Function

    ''' <summary>THE hkVis SLOTS at the graph's rest: the node of each one, hidden when every clip the graph holds leaves its slot at 0 (the ones that count,
    ''' RanurasHkVis.CuentaEnMezcla), shown otherwise.
    ''' <para>With no clip on the way no one fills the slot. Fallout 4: a blender's zero tracks fill it with the mark, which shows it (0x1414C73C0); without one, the output its
    ''' controllers read is not initialized - the engine gives it no value (<see cref="ModelRest.UnwrittenSlots"/>). Skyrim SE: not traced, none in the corpus; not
    ''' applied.</para></summary>
    Private Sub ReadSlots(nif As Nifcontent_Class_Manolo, g As OwnGraph, m As ModelRest, isFallout4 As Boolean)
        If g.Slots Is Nothing Then Return
        Dim clips = m.Graph.Leaves.Where(Function(h) h.Kind = GraphNodeKind.Clip).ToList(), pn = m.Project
        If clips.Any(Function(h) h.Node.SlotValues Is Nothing) Then
            Logger.LogLazy(Function() $"[OWN-GRAPH] {pn}: a clip of its rest is not installed: its hkVis slots are not applied")
            Return
        End If
        For i = 0 To g.Slots.Nodos.Length - 1
            Dim k = i, nombre = g.Slots.Nodos(i).Nodo
            Dim o = nif.ObjetosEnOrdenDeEscenaCargada().FirstOrDefault(Function(x) String.Equals(If(x.Name?.String, ""), nombre, StringComparison.OrdinalIgnoreCase))
            If o Is Nothing Then Continue For
            If clips.Count > 0 Then
                Dim valores = clips.Where(Function(h) RanurasHkVis.CuentaEnMezcla(h.Node.SlotValues(k), m.Graph.Mixed AndAlso h.Node.Additive)).Select(Function(h) h.Node.SlotValues(k)).ToList()
                m.Slots(o) = valores.Count = 0 OrElse valores.Any(Function(v) v <> 0.0F)
            ElseIf isFallout4 AndAlso m.Graph.Mixed Then
                m.Slots(o) = True
            ElseIf isFallout4 Then
                m.UnwrittenSlots.Add(o)
            Else
                Logger.LogLazy(Function() $"[OWN-GRAPH] {pn}: no clip of its rest writes hkVis:{nombre}: not applied")
            End If
        Next
    End Sub

    ''' <summary>NifStaticState's builder of Fo4Slots: the hkVis slots of a Fallout 4 model's own graph, and only them; Nothing for a NIF of another game.</summary>
    Friend Function BuildFo4Slots(nif As Nifcontent_Class_Manolo, Optional graphOfProject As Func(Of String, OwnGraph) = Nothing) As ModelRest
        If nif Is Nothing OrElse nif.Blocks Is Nothing OrElse NifSceneVisibility.TracedEngine(nif).GetValueOrDefault(True) Then Return Nothing
        Dim m As New ModelRest()
        Dim g = GraphOfModel(nif, m, If(graphOfProject, Function(p As String) GraphOf(p, True)))
        If g?.Slots Is Nothing Then Return m
        m.Graph = RestOf(g, New Dictionary(Of String, SequenceTiming))
        If m.Graph.Settled Then ReadSlots(nif, g, m, isFallout4:=True) Else m.Reason = "its graph never settles"
        Return m
    End Function

    ''' <summary>What the hkVis slot of <paramref name="o"/> says of it at the graph's rest, True shown / False hidden; Nothing: it has none that is written.</summary>
    Friend Function SlotOf(nif As Nifcontent_Class_Manolo, o As NiAVObject, isSse As Boolean, lectura As GraphReading) As Boolean?
        Dim m = If(isSse, RestOfModel(nif, lectura), NifStaticState.De(nif).Fo4Slots)
        Dim v As Boolean
        If m Is Nothing OrElse m.Slots.Count = 0 OrElse Not m.Slots.TryGetValue(o, v) Then Return Nothing
        Return v
    End Function

    ''' <summary>Fallout 4: the first of <paramref name="objetos"/> whose hkVis slot the engine leaves without a value; Nothing without any.</summary>
    Friend Function Fo4UnwrittenSlot(nif As Nifcontent_Class_Manolo, objetos As IEnumerable(Of NiAVObject)) As NiAVObject
        Dim m = NifStaticState.De(nif).Fo4Slots
        If m Is Nothing OrElse m.UnwrittenSlots.Count = 0 Then Return Nothing
        Return objetos.FirstOrDefault(Function(o) o IsNot Nothing AndAlso m.UnwrittenSlots.Contains(o))
    End Function

    ''' <summary>RestOfModel without its memo; <paramref name="graphOfProject"/> gives the graph of a project file (the load order's, or a gate's own) and
    ''' <paramref name="variables"/> its initial values when a gate sets them.</summary>
    Friend Function BuildModelRest(nif As Nifcontent_Class_Manolo, graphOfProject As Func(Of String, OwnGraph),
                                   Optional variables As Func(Of OwnGraph, Integer()) = Nothing) As ModelRest
        Dim m As New ModelRest()
        Dim g = GraphOfModel(nif, m, graphOfProject)
        If g Is Nothing Then Return m
        Dim raiz = TryCast(GameAttachLaw.ModelRoot(nif), NiObjectNET)
        Dim manager = If(raiz Is Nothing, Nothing, nif.LoadedOwnChain(raiz).OfType(Of NiControllerManager)().FirstOrDefault())     ' 0x14054C8B5
        Dim seqs = SequencesOf(nif, manager)
        m.Graph = RestOf(g, seqs.ToDictionary(Function(s) s.Key, Function(s) TimingOf(nif, s.Value), StringComparer.OrdinalIgnoreCase), variables?.Invoke(g))
        If Not m.Graph.Settled Then m.Reason = "its graph never settles" : Return m
        ReadSlots(nif, g, m, isFallout4:=False)
        For Each h In m.Graph.Leaves
            Dim s As NiControllerSequence = Nothing
            If h.Kind <> GraphNodeKind.Sequence OrElse Not seqs.TryGetValue(h.Name, s) Then Continue For             ' 0x14054C969: no sequence, nothing done
            ' a sequence already running is not activated again (0x140F57D65); two generators of one sequence write its weight one after the other
            Dim ya = m.Active.FindIndex(Function(a) a.Sequence Is s)
            If ya >= 0 Then m.Active(ya) = (s, h.Weight, m.Active(ya).Time) Else m.Active.Add((s, h.Weight, SequenceTimeAtRest(s)))
        Next
        Dim porDestino As New Dictionary(Of NiAVObject, (Controller As NiMultiTargetTransformController, Items As List(Of ActiveItem)))(ReferenceEqualityComparer.Instance)
        For Each a In m.Active
            For Each cb In If(a.Sequence.ControlledBlocks, New List(Of NiflySharp.Structs.ControlledBlock))
                Dim interp = If(cb.Interpolator Is Nothing, Nothing, nif.GetBlock(cb.Interpolator))
                Dim ctl = If(cb.Controller Is Nothing, Nothing, nif.GetBlock(cb.Controller))
                If interp Is Nothing OrElse ctl Is Nothing Then Continue For                                          ' 0x140F57DFD..E09
                ' the priority: the block's, or with 0xFF the one the sequence is activated with, 0 (0x140F57E0B..1D, 0x14054C98D)
                Dim it As New ActiveItem With {.Interpolator = interp, .Weight = a.Weight, .Priority = If(cb.Priority = &HFF, CByte(0), cb.Priority), .Time = a.Time}
                Dim mt = TryCast(ctl, NiMultiTargetTransformController)
                If mt IsNot Nothing Then
                    Dim o = TargetOf(nif, mt, cb.NodeName?.String)
                    If o Is Nothing Then Continue For
                    Dim d As (Controller As NiMultiTargetTransformController, Items As List(Of ActiveItem)) = Nothing
                    If Not porDestino.TryGetValue(o, d) Then d = (mt, New List(Of ActiveItem)) : porDestino(o) = d
                    d.Items.Add(it)
                    Continue For
                End If
                Dim sc = TryCast(ctl, NiSingleInterpController)
                Dim bl = If(sc?.Interpolator Is Nothing, Nothing, TryCast(nif.GetBlock(sc.Interpolator), NiBlendInterpolator))
                If bl Is Nothing Then
                    Dim cn = ctl.GetType().Name, sn = a.Sequence.Name?.String, pn = m.Project
                    Logger.LogLazy(Function() $"[OWN-GRAPH] {pn}: sequence '{sn}' drives a {cn} without a blend interpolator: not applied")
                    Continue For
                End If
                Dim l As List(Of ActiveItem) = Nothing
                If Not m.Items.TryGetValue(bl, l) Then l = New List(Of ActiveItem) : m.Items(bl) = l
                l.Add(it)
            Next
        Next
        For Each d In porDestino
            m.Transforms(d.Key) = WriteOf(nif, d.Value.Controller, d.Value.Items)
        Next
        Return m
    End Function

    ''' <summary>The manager's sequences by name, ignoring the case (a name given twice: the last one, as a map written in order).</summary>
    Private Function SequencesOf(nif As Nifcontent_Class_Manolo, manager As NiControllerManager) As Dictionary(Of String, NiControllerSequence)
        Dim r As New Dictionary(Of String, NiControllerSequence)(StringComparer.OrdinalIgnoreCase)
        If manager?.ControllerSequences Is Nothing Then Return r
        For Each ref In manager.ControllerSequences.References
            Dim s = TryCast(nif.GetBlock(ref), NiControllerSequence)
            If s IsNot Nothing Then r(If(s.Name?.String, "")) = s
        Next
        Return r
    End Function

    Private Function TimingOf(nif As Nifcontent_Class_Manolo, s As NiControllerSequence) As SequenceTiming
        Dim f = If(s.Frequency = 0.0F, 1.0R, CDbl(s.Frequency)), ini = CDbl(s.StartTime)
        Dim r As New SequenceTiming With {.Length = (s.StopTime - ini) / f, .Loops = s.CycleType = NiflySharp.Enums.CycleType.CYCLE_LOOP}
        Dim tk = If(s.TextKeys_NiBlockRef_NTKED Is Nothing, Nothing, nif.GetBlock(s.TextKeys_NiBlockRef_NTKED))
        If tk?.TextKeys Is Nothing Then Return r
        For Each k In tk.TextKeys
            r.Keys.Add(((k.Time - ini) / f, If(k.Value?.String, "").ToLowerInvariant()))
        Next
        r.Keys = r.Keys.OrderBy(Function(k) k.Time).ToList()
        Return r
    End Function

    ''' <summary>NiControllerSequence::ComputeScaledTime (0x140F58A80) at the preview's rest: a LOOP at the clock's zero, any other cycle held at the end it
    ''' reached (0x140F58AC4: only LOOP wraps) - ControllerRestLaw.CycleAtRest, the rule of every controller.</summary>
    Friend Function SequenceTimeAtRest(s As NiControllerSequence) As Single
        Dim cycle = If(s.CycleType = NiflySharp.Enums.CycleType.CYCLE_LOOP, 0, 2)
#If DEBUG Then
        ' ParityGate own-graph-rest's directed mutant: a LOOP held at its end
        If Fo4GBufferConstants.GateMutantOn("og-loop-at-end") Then cycle = 2
#End If
        Return ControllerRestLaw.CycleAtRest(cycle, s.Frequency, 0.0F, s.StartTime, s.StopTime)
    End Function

    ''' <summary>The target of a controlled block in a NiMultiTargetTransformController: the first of its targets by that name (0x140F5DEC0: BSFixedString
    ''' pointers, the case ignored), which the controller writes only when active (bit 3 of its flags, 0x140F5DB0F..1E) and the object carries bit 1 of its flags
    ''' ([obj+0xF4], 0x140F5DBF1..BFC). A geometry the loader rebuilt is no longer the object the controller points at (SseLoaderLaw). Nothing = not written.</summary>
    Private Function TargetOf(nif As Nifcontent_Class_Manolo, mt As NiMultiTargetTransformController, name As String) As NiAVObject
        If (mt.Flags.Value And 8) = 0 Then Return Nothing
        Dim o = FirstTargetNamed(nif, mt, name)
        Return If(o IsNot Nothing AndAlso (o.Flags_ui And 2UI) <> 0UI AndAlso SseLoaderLaw.OwnChainAndExtraAfterLoad(o, nif), o, Nothing)
    End Function

    ''' <summary>The object a sequence's block names in a NiMultiTargetTransformController: the first of its targets by that name, the case ignored (BSFixedString
    ''' pointers), or Nothing. The same function in both games: Skyrim SE 0x140F5DEC0, Fallout 4 0x14173C010 (slot 53 of the class's table 0x14268C128). Its readers:
    ''' TargetOf and Nifcontent_Class_Manolo.BloquesQueAnimanA.</summary>
    Friend Function FirstTargetNamed(nif As Nifcontent_Class_Manolo, mt As NiMultiTargetTransformController, name As String) As NiAVObject
        If name Is Nothing OrElse mt?.ExtraTargets Is Nothing Then Return Nothing
        For Each ref In mt.ExtraTargets.References
            Dim o = TryCast(nif.GetBlock(ref), NiAVObject)
            If o IsNot Nothing AndAlso String.Equals(If(o.Name?.String, ""), name, StringComparison.OrdinalIgnoreCase) Then Return o
        Next
        Return Nothing
    End Function

    ''' <summary>The target's blend interpolator in the controller, filled as the game fills it (AddInterpInfo), and what the controller writes from it.</summary>
    Private Function WriteOf(nif As Nifcontent_Class_Manolo, mt As NiMultiTargetTransformController, items As List(Of ActiveItem)) As TransformWrite
        Dim s = ControllerRestLaw.ManagedBlend(CByte(1), 0.0F, items.Count)
        For Each i In items : ControllerRestLaw.AddInterpInfo(s, i) : Next
        Dim w As New TransformWrite With {.Controller = mt, .Items = items}
        w.Rest = TransformRestLaw.BlendTransformAtRest(s, nif, w.Hole, w.OnPath)
        Return w
    End Function

    ''' <summary>The items the active sequences put in <paramref name="bl"/>, in activation order; Nothing = none (the blend writes nothing).</summary>
    Friend Function ActiveItems(nif As NiflySharp.NifFile, bl As NiBlendInterpolator, Optional lectura As GraphReading = GraphReading.AsTheLaw) As List(Of ActiveItem)
        Dim m = RestOfModel(TryCast(nif, Nifcontent_Class_Manolo), lectura)
        Dim l As List(Of ActiveItem) = Nothing
        If m Is Nothing OrElse m.Items.Count = 0 OrElse Not m.Items.TryGetValue(bl, l) Then Return Nothing
        Return l
    End Function

    ''' <summary>What the model's graph writes on <paramref name="o"/>'s local transform; Nothing = nothing.</summary>
    Friend Function TransformWriteOf(nif As Nifcontent_Class_Manolo, o As NiAVObject, Optional lectura As GraphReading = GraphReading.AsTheLaw) As TransformWrite
        If o Is Nothing Then Return Nothing
        Dim m = RestOfModel(nif, lectura)
        Dim w As TransformWrite = Nothing
        If m Is Nothing OrElse m.Transforms.Count = 0 OrElse Not m.Transforms.TryGetValue(o, w) Then Return Nothing
        Return w
    End Function

End Module

Imports System.Collections.Concurrent
Imports System.Collections.Generic
Imports System.Linq
Imports System.Runtime.CompilerServices
Imports NiflySharp
Imports NiflySharp.Blocks
Imports Hk = FO4_Base_Library.Havok.Canon.Objects

''' <summary>THE PIECE'S OWN BEHAVIOR GRAPH AT REST, IN BOTH GAMES (the names keep the Sse of the first version, which read Skyrim SE's only; pre-S7, the list of
''' 19-dec point 3; RE-Tooling docs\pre_s7_s7\propuesta_lista_19dic.md 3 and re\lista_19dic; Fallout 4: docs\art_object\re.md 1.6 and
''' docs\grafo_propio_fo4\re.md). A model whose root carries a BSBehaviorGraphExtraData named "BGED" gets a graph of its own when the game hangs it
''' (SkyrimSE.exe 0x140218E50 -&gt; 0x14021E080 -&gt; 0x14021E4D0 -&gt; 0x140549600; Fallout4.exe 0x14035F020: its BGED 0x14035F3B0, its graph 0x14081C810
''' and 0x14081C8B0, tied to the model 0x14081C910 -&gt; 0x140819930), and that graph says which sequences of the model's NiControllerManager run:
''' BGSGamebryoSequenceGenerator activates one by its NAME (0x14054C830; Fallout 4 0x14080B980 -&gt; 0x141735BB0). A piece Fallout 4 hangs by a connect
''' point has no graph of its own (Nifcontent_Class_Manolo.HungByConnectPoint). The preview holds the model in the state the graph
''' settles in with nothing but what the two files declare - the NIF and its graph -, the same rule for every piece, worn or loose, and no script, no
''' list of names (user decisions of 20-dec-2026: "No quiero que copies guiones o adivines nada hardcodeado"; "Si, leerlo en todas"). What a script of
''' the game sends to a graph is therefore not shown.
''' <para>THE REST (<see cref="RestOf"/>): from hkbBehaviorGraph.rootGenerator down through what is ACTIVE only, the time run by the events that are born
''' by themselves - the text keys of a running sequence (0x14054CAD0; Fallout 4 0x14080B510), the triggers of a running clip, the enter and exit events
''' of a state - until none is left to be born. The classes that are active in the installed graphs (1,320 NIFs of Skyrim SE, 1,219 of Fallout 4), the
''' closed list: hkbStateMachine (the generator of its current state; where it starts, Walker.StartOf), BGSGamebryoSequenceGenerator (a sequence, its
''' weight, 0x140BAFA60 and Fallout 4 0x1413A8380, and in Fallout 4 the part of its length it is held at, TimePercentOf),
''' hkbClipGenerator (a Havok animation: it writes the hkVis float slots of the graph; nothing else on the NIF; its triggers and its length count), hkbBlenderGenerator (every
''' child), hkbModifierGenerator (its generator, and its modifiers that move a variable or send an event: GraphModifier), hkbManualSelectorGenerator (the
''' selected child). Any other: nothing of it is applied, and the log says so.</para>
''' <para>WHAT THE SEQUENCES WRITE (<see cref="ActiveItems"/>, <see cref="TransformWriteOf"/>): each controlled block of an active sequence puts its
''' interpolator in the blend interpolator of its controller (0x140F57D50 -&gt; AddInterpInfo 0x140F5C410; the weight and the time of every frame,
''' 0x140F57670..6E1; Fallout 4 0x141735C6B..7D -&gt; 0x141749500, 0x141735420..5486); from there the value is the blend's own law (ControllerRestLaw /
''' TransformRestLaw). Nothing here touches a block of the file.</para>
''' <para>WHAT THE CLIPS WRITE (<see cref="ReadSlots"/>; S8, user decision of 7-dec-2026): the hkVis:&lt;node&gt; float slots of the graph's rig (RanurasHkVis), each one the
''' visibility of ONE node, the first of that name from the root down (0x140BDD1A0 -&gt; 0x140FDDAC0 -&gt; 0x140EE23A0). Who wins over a NiVisController of the same node is in
''' NifSceneVisibility.VisibleAtRestOfFile. Fallout 4 has the same slots, read with the rest of its graph.</para></summary>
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
        ''' <summary>Its place among the machine's states, and whether it is enabled (+0x70): what Walker.StartOf asks.</summary>
        Friend Index As Integer
        Friend Enabled As Boolean = True
        Friend Generator As GraphNode
        Friend Transitions As New List(Of GraphTransition)
        Friend EnterEvents As New List(Of String)
        Friend ExitEvents As New List(Of String)
    End Class

    ''' <summary>The modifiers that move a variable of the graph or send it an event, and the list that holds them.</summary>
    Friend Enum GraphModifierKind
        List
        Assign
        Damping
        Interpolate
        RangeEvents
        Timer
        EventOnDeactivate
        EventDriven
        ModifyOnce
    End Enum

    ''' <summary>One modifier of a hkbModifierGenerator, with what its class's rule reads. It runs while its generator is active: it binds its inputs in, does its own step and binds its
    ''' outputs out, on entering (Fallout 4 0x1414819F0), every frame (0x14153F460 the ones with an update, 0x1419D2D20 -&gt; 0x14153F0F0 the ones with a step of their own) and on
    ''' leaving (0x141481C20). An output is never read in: its variable takes the modifier's value again every frame. Switched off (enable), it still enters and leaves, but has no
    ''' step and its outputs are bound out on entering and leaving only. By class:
    ''' <list type="bullet">
    ''' <item>List, hkbModifierList: its elements in order, none when it is off (Fallout 4 0x1419D3520).</item>
    ''' <item>Assign, BSAssignVariablesModifier (Fallout 4): on entering, each floatVariable / intVariable takes its value - the file's, or its variable's at that moment - and holds
    ''' it; off, it holds the file's own floatVariable / intVariable (0x1419E70E0).</item>
    ''' <item>Damping, hkbDampingModifier: on entering its variable is 0 (Fallout 4 0x1419BA970, Skyrim SE 0x140B07130), and every frame it moves by kP x error + kI x sum of the errors
    ''' + kD x change of the error (0x141A55FE0; 0x140B071B0): it ends in the one it chases when that series does (SseOwnGraphLaw.DampingRest), and never rests otherwise.</item>
    ''' <item>Interpolate, BSInterpValueModifier (Fallout 4 0x1419ECE80): its result is its source and a part of the way to its target, gain x 30 x seconds of the frame held to 0..1,
    ''' or the whole way with a gain of 1 (0x141A5F710). When its result is its own source it ends in the target.</item>
    ''' <item>RangeEvents, hkbEventsFromRangeModifier (Fallout 4 0x1419BEE80): the event of the first range whose upper bound reaches the input, from the lower bound up; sent
    ''' when the input enters it, on entering too, or in every step with EVENT_MODE_SEND_WHEN_IN_RANGE.</item>
    ''' <item>Timer: its event when its time has gone since it entered. hkbTimerModifier once (Fallout 4 0x1419D7F40); BSTimerModifier again and again with resetAlarm, which puts its
    ''' clock back to 0 (0x1419F6990, 0x1419F6A67..6A75).</item>
    ''' <item>EventOnDeactivate, BSEventOnDeactivateModifier (Fallout 4 0x1419EBB30; Skyrim SE 0x140BB75C0): its event on leaving, also when it is off.</item>
    ''' <item>EventDriven, hkbEventDrivenModifier (Fallout 4 0x1419BE540, 0x1419BE640, 0x1419BE780): its modifier, only between its two events.</item>
    ''' <item>ModifyOnce, BSModifyOnceModifier: one modifier on entering, when it is on (Fallout 4 0x1419F26B0), and another on leaving (0x1419F2870): each entered, updated with no time
    ''' gone (0x14153F460) and left. A step of its generator's is not done there, and a list or an event driven one does nothing.</item>
    ''' </list></summary>
    Friend NotInheritable Class GraphModifier
        Friend Kind As GraphModifierKind
        ''' <summary>enable, or its variable (-1: none).</summary>
        Friend Enabled As Boolean = True
        Friend EnableVariable As Integer = -1
        ''' <summary>The variables it writes (Assign: all of its own; Damping, Interpolate: one): the variable, what it holds on entering switched off or before its step (bits), and the
        ''' value it takes or goes to (bits) or its variable (-1: none).</summary>
        Friend Outputs As New List(Of (Variable As Integer, Own As Integer, Value As Integer, ValueVariable As Integer))
        ''' <summary>Interpolate: the source, or its variable.</summary>
        Friend Source As Integer
        Friend SourceVariable As Integer = -1
        ''' <summary>Damping: kP, kI and kD; Interpolate: its gain - each the file's, or its variable's (-1: none).</summary>
        Friend Gains As New List(Of (Own As Single, Variable As Integer))
        ''' <summary>RangeEvents: the input, or its variable; the lower bound; each range (its upper bound, its event, whether it is sent all the time it is in).</summary>
        Friend Input As Single
        Friend InputVariable As Integer = -1
        Friend LowerBound As Single
        Friend Ranges As New List(Of (UpperBound As Single, EventName As String, WhileIn As Boolean))
        ''' <summary>Timer: its seconds, or their variable, and whether its clock goes back to 0 when it sends the event.</summary>
        Friend Seconds As Single
        Friend SecondsVariable As Integer = -1
        Friend Repeats As Boolean
        ''' <summary>Timer / EventOnDeactivate: the event; Nothing = none.</summary>
        Friend EventName As String
        ''' <summary>EventDriven: the event that switches its modifier on, the one that switches it off, and how it enters.</summary>
        Friend OnEvent As String
        Friend OffEvent As String
        Friend OnByDefault As Boolean
        ''' <summary>List: its elements; EventDriven: its modifier; ModifyOnce: the one of its entry.</summary>
        Friend Children As New List(Of GraphModifier)
        ''' <summary>ModifyOnce: the one of its exit.</summary>
        Friend OnLeaving As New List(Of GraphModifier)
    End Class

    ''' <summary>Where a hkbDampingModifier that starts at 0 ends; Nothing = it never rests. Its step (GraphModifier, Damping) makes the error, what it chases minus where it is,
    ''' e(n+1) = (1 - kP - kD) e(n) + kD e(n-1) without kI, and e(n+1) = (2 - kP - kI - kD) e(n) - (1 - kP - 2 kD) e(n-1) - kD e(n-2) with it: it goes to 0 when every root of that
    ''' recurrence is inside the unit circle, Jury's conditions on its coefficients. With kD alone it is kD x error at every step: it ends in kD / (1 + kD) of what it chases.</summary>
    Friend Function DampingRest(chased As Double, kP As Double, kI As Double, kD As Double) As Double?
        If Not Math.Abs(kD) < 1.0R Then Return Nothing
        If kI = 0.0R AndAlso kP = 0.0R Then Return chased * kD / (1.0R + kD)
        Dim a = kP + kI + kD - 2.0R, b = 1.0R - kP - 2.0R * kD
        Dim llega = If(kI = 0.0R, kP > 0.0R AndAlso 2.0R - kP - 2.0R * kD > 0.0R,
                       kI > 0.0R AndAlso 1.0R - a + b - kD > 0.0R AndAlso 1.0R - kD * kD > Math.Abs(b - a * kD))
        Return If(llega, chased, CType(Nothing, Double?))
    End Function

    ''' <summary>One generator of a graph, with what its class's rule reads (resolved: the packfile is not kept).</summary>
    Friend NotInheritable Class GraphNode
        Friend Kind As GraphNodeKind = GraphNodeKind.Other
        Friend ClassName As String
        Friend Name As String
        ''' <summary>StateMachine: startStateId; Selector: selectedGeneratorIndex - the file's value, or the variable bound to it (-1: none).</summary>
        Friend Start As Integer
        Friend StartVariable As Integer = -1
        ''' <summary>StateMachine: startStateMode, and syncVariableIndex (-1: none).</summary>
        Friend StartMode As Integer
        Friend SyncVariable As Integer = -1
        Friend States As New Dictionary(Of Integer, GraphState)
        Friend Wildcards As New List(Of GraphTransition)
        ''' <summary>Selector / Blender: the children in order; ModifierGenerator: its generator. Nothing = a null link.</summary>
        Friend Children As GraphNode() = Array.Empty(Of GraphNode)()
        ''' <summary>ModifierGenerator: the modifiers it applies, in order.</summary>
        Friend Modifiers As New List(Of GraphModifier)
        ''' <summary>Sequence: the name (+0x48), eBlendModeFunction (+0x50), fPercent (+0x54) and the variable bound to it (-1: none).</summary>
        Friend Sequence As String
        Friend BlendFunction As Integer
        Friend Percent As Single
        Friend PercentVariable As Integer = -1
        ''' <summary>Sequence, Fallout 4: eUseTimePercentage (+0x98), fTimePercent (+0x9C) and the variable bound to it (-1: none). Skyrim SE's class has neither
        ''' member.</summary>
        Friend UsesTimePercent As Boolean
        Friend TimePercent As Single
        Friend TimePercentVariable As Integer = -1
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
        ''' <summary>The names of its events, in lower case (the game's names ignore the case).</summary>
        Friend Events As New HashSet(Of String)(StringComparer.Ordinal)
        ''' <summary>The hkVis slots of its rig; Nothing without any.</summary>
        Friend Slots As RanurasHkVis
        ''' <summary>The sequences it can come to play, by name (PlayableOf).</summary>
        Friend Playable As HashSet(Of String)

        ''' <summary>The event a text key sends: the one its whole text names or, when the graph has none by that name, the one named by the text before its first
        ''' point - what follows is the event's payload (Skyrim SE 0x14054CB5E..CBC2 and 0x14054CC72..CD1F; Fallout 4 0x14080B5AD..5FC and
        ''' 0x14080B707..7E2).</summary>
        Friend Function EventOfKey(text As String) As String
            If Events.Contains(text) Then Return text
            Dim i = text.IndexOf("."c)
            Return If(i < 0, text, text.Substring(0, i))
        End Function
    End Class

    ''' <summary>hkbStateMachine::TransitionInfo, FLAG_DISABLED.</summary>
    Private Const DisabledTransition As Integer = 32
    ''' <summary>hkbClipGenerator::PlaybackMode, MODE_LOOPING.</summary>
    Private Const ModeLooping As Integer = 1
    Private Const ModeSinglePlay As Integer = 0
    Private Const ModeUserControlled As Integer = 2
    ''' <summary>hkbStateMachine::StartStateMode, START_STATE_MODE_SYNC and START_STATE_MODE_CHOOSER.</summary>
    Private Const StartSync As Integer = 1
    Private Const StartChooser As Integer = 3
    ''' <summary>hkbEventRangeData::EventRangeMode, EVENT_MODE_SEND_WHEN_IN_RANGE.</summary>
    Private Const WhileInRange As Integer = 1
    ''' <summary>hkbNode.userData, the bit of a node the generate step skips (Fallout 4 0x14153F1A2).</summary>
    Private Const NoGenerate As Long = 2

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
        Dim g As New OwnGraph With {
            .Root = lector.Read(bg.RootGenerator),
            .Events = New HashSet(Of String)(lector.EventNames, StringComparer.Ordinal),
            .Slots = slots,
            .Variables = If(lector.Initials, New List(Of Hk.HkObj_HkbVariableValue)).Select(Function(v) If(v Is Nothing, 0, v.Value)).ToArray(),
            .VariableNames = If(bg.DataObj?.StringDataObj?.VariableNames, New List(Of String)).ToArray()}
        g.Playable = PlayableOf(g)
        Return g
    End Function

    ''' <summary>The generators of one behavior file, each read once by its place in the file (a link back finds the one already there).</summary>
    Private NotInheritable Class GraphReader
        Private ReadOnly _project As String
        Private ReadOnly _g As HkxObjectGraph_Class
        Private ReadOnly _clipFile As Func(Of String, String)
        Private ReadOnly _loader As Func(Of String, Byte())
        Private ReadOnly _events As String()
        Private ReadOnly _nodes As New Dictionary(Of Integer, GraphNode)
        Private ReadOnly _modifiers As New Dictionary(Of Integer, GraphModifier)
        Private ReadOnly _slots As RanurasHkVis
        Private ReadOnly _isFallout4 As Boolean
        Friend ReadOnly Initials As List(Of Hk.HkObj_HkbVariableValue)
        ''' <summary>The classes of the installed graphs of Fallout 4 that write the pose of the Havok skeleton and nothing else - no variable, no event -, so nothing of them
        ''' reaches the NIF at rest (RE-Tooling docs\grafo_propio_fo4\re.md 6, with the address of each). Any other class is noted (NotApplied).</summary>
        Private Shared ReadOnly _fo4WithoutEffect As New HashSet(Of String)(StringComparer.Ordinal) From {Hk.HkObj_HkbReferencePoseGenerator.NombreDeClase, Hk.HkObj_BSRootTwistModifier.NombreDeClase}

        ''' <summary>The names of the graph's events, in lower case.</summary>
        Friend ReadOnly Property EventNames As IEnumerable(Of String)
            Get
                Return _events
            End Get
        End Property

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
                n.UsesTimePercent = sq.EUseTimePercentage <> 0
                n.TimePercent = sq.FTimePercent : n.TimePercentVariable = BoundVariable(sq.VariableBindingSetObj, "fTimePercent")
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
            n.StartMode = sm.StartStateMode : n.SyncVariable = sm.SyncVariableIndex
            ' a chooser is a class of its own that is not read (no installed graph of a piece has one): the machine starts in startStateId, as when it gives -1
            If n.StartMode = StartChooser Then NotApplied("start state chooser", If(sm.StartStateIdSelector, sm.StartStateChooser)?.ClassName)
            n.Wildcards = TransitionsOf(sm.WildcardTransitionsObj)
            Dim place = 0
            For Each s In sm.States
                If s Is Nothing Then Continue For
                n.States(s.StateId) = New GraphState With {.Name = s.Name, .Index = place, .Enabled = s.Enable, .Generator = Read(s.Generator),
                                                           .Transitions = TransitionsOf(s.TransitionsObj),
                                                           .EnterEvents = EventsOf(s.EnterNotifyEventsObj), .ExitEvents = EventsOf(s.ExitNotifyEventsObj)}
                place += 1
            Next
        End Sub

        Private Sub ReadModifiers(n As GraphNode, mg As Hk.HkObj_HkbModifierGenerator)
            n.Kind = GraphNodeKind.ModifierGenerator : n.Name = mg.Name
            n.Children = {Read(mg.Generator)}
            n.Modifiers = ModifiersOf(mg.Modifier)
        End Sub

        Private Function ModifiersOf(ParamArray ms As HkxVirtualObjectGraph_Class()) As List(Of GraphModifier)
            Return ms.Select(AddressOf ModifierOf).Where(Function(x) x IsNot Nothing).ToList()
        End Function

        ''' <summary>A modifier with its class's rule (GraphModifier), read once by its place in the file; Nothing = a null link, or a class without a rule here, which is noted.</summary>
        Private Function ModifierOf(x As HkxVirtualObjectGraph_Class) As GraphModifier
            Dim r As GraphModifier = Nothing
            If x Is Nothing OrElse _modifiers.TryGetValue(x.RelativeOffset, r) Then Return r
            r = New GraphModifier()
            _modifiers(x.RelativeOffset) = r
            If Not (ReadModifier(r, x) OrElse (_isFallout4 AndAlso ReadFallout4Modifier(r, x))) Then
                _modifiers(x.RelativeOffset) = Nothing
                NotApplied("modifier", x.ClassName)
                Return Nothing
            End If
            Dim m = Hk.HkObj_HkbModifier.Leer(_g, x)
            r.Enabled = m.Enable : r.EnableVariable = BoundVariable(m.VariableBindingSetObj, "enable")
            Return r
        End Function

        ''' <summary>The classes of both games.</summary>
        Private Function ReadModifier(r As GraphModifier, x As HkxVirtualObjectGraph_Class) As Boolean
            Dim l = Hk.HkObj_HkbModifierList.Leer(_g, x)
            If l IsNot Nothing Then
                r.Kind = GraphModifierKind.List
                r.Children = ModifiersOf(l.Modifiers.Select(Function(e) e?.Source).ToArray())
                Return True
            End If
            Dim d = Hk.HkObj_HkbDampingModifier.Leer(_g, x)
            If d IsNot Nothing Then
                Dim bs = d.VariableBindingSetObj
                r.Kind = GraphModifierKind.Damping
                r.Outputs.Add((BoundVariable(bs, "dampedValue"), 0, BitConverter.SingleToInt32Bits(d.RawValue), BoundVariable(bs, "rawValue")))
                ' without enableScalarDamping (0x141A55FE0), or with the bit of its userData that spares it the step (0x14153F1A2), it does not move
                If d.EnableScalarDamping AndAlso (d.UserData And NoGenerate) = 0L Then r.Gains.AddRange({(d.KP, BoundVariable(bs, "kP")), (d.KI, BoundVariable(bs, "kI")), (d.KD, BoundVariable(bs, "kD"))})
                Return True
            End If
            Dim salida = Hk.HkObj_BSEventOnDeactivateModifier.Leer(_g, x)
            If salida Is Nothing Then Return False
            r.Kind = GraphModifierKind.EventOnDeactivate : r.EventName = EventOf(salida.Event.Id)
            Return True
        End Function

        ''' <summary>The classes whose rule is read from Fallout4.exe; no installed graph of a piece of Skyrim SE has one.</summary>
        Private Function ReadFallout4Modifier(r As GraphModifier, x As HkxVirtualObjectGraph_Class) As Boolean
            Dim a = Hk.HkObj_BSAssignVariablesModifier.Leer(_g, x)
            If a IsNot Nothing Then
                r.Kind = GraphModifierKind.Assign
                Dim bits = Function(v As Single) BitConverter.SingleToInt32Bits(v)
                Dim reales = {(a.FloatVariable1, a.FloatValue1), (a.FloatVariable2, a.FloatValue2), (a.FloatVariable3, a.FloatValue3), (a.FloatVariable4, a.FloatValue4), (a.FloatVariable5, a.FloatValue5),
                              (a.FloatVariable6, a.FloatValue6), (a.FloatVariable7, a.FloatValue7), (a.FloatVariable8, a.FloatValue8), (a.FloatVariable9, a.FloatValue9), (a.FloatVariable10, a.FloatValue10),
                              (a.FloatVariable11, a.FloatValue11), (a.FloatVariable12, a.FloatValue12), (a.FloatVariable13, a.FloatValue13), (a.FloatVariable14, a.FloatValue14), (a.FloatVariable15, a.FloatValue15),
                              (a.FloatVariable16, a.FloatValue16), (a.FloatVariable17, a.FloatValue17), (a.FloatVariable18, a.FloatValue18), (a.FloatVariable19, a.FloatValue19), (a.FloatVariable20, a.FloatValue20)}
                Dim enteros = {(a.IntVariable1, a.IntValue1), (a.IntVariable2, a.IntValue2), (a.IntVariable3, a.IntValue3), (a.IntVariable4, a.IntValue4)}
                For Each par In reales.Select(Function(v, i) (Tipo:="float", Lugar:=i + 1, Propio:=bits(v.Item1), Valor:=bits(v.Item2))).
                         Concat(enteros.Select(Function(v, i) (Tipo:="int", Lugar:=i + 1, Propio:=v.Item1, Valor:=v.Item2)))
                    Dim destino = BoundVariable(a.VariableBindingSetObj, $"{par.Tipo}Variable{par.Lugar}")
                    If destino >= 0 Then r.Outputs.Add((destino, par.Propio, par.Valor, BoundVariable(a.VariableBindingSetObj, $"{par.Tipo}Value{par.Lugar}")))
                Next
                Return True
            End If
            Dim unaVez = Hk.HkObj_BSModifyOnceModifier.Leer(_g, x)
            If unaVez IsNot Nothing Then
                r.Kind = GraphModifierKind.ModifyOnce
                r.Children = ModifiersOf(unaVez.POnActivateModifier) : r.OnLeaving = ModifiersOf(unaVez.POnDeactivateModifier)
                Return True
            End If
            Dim s = Hk.HkObj_BSInterpValueModifier.Leer(_g, x)
            If s IsNot Nothing Then
                Dim bs = s.VariableBindingSetObj
                r.Kind = GraphModifierKind.Interpolate
                r.Outputs.Add((BoundVariable(bs, "result"), BitConverter.SingleToInt32Bits(s.Result), BitConverter.SingleToInt32Bits(s.Target), BoundVariable(bs, "target")))
                r.Source = BitConverter.SingleToInt32Bits(s.Source_) : r.SourceVariable = BoundVariable(bs, "source")
                r.Gains.Add((s.Gain, BoundVariable(bs, "gain")))
                Return True
            End If
            Dim rangos = Hk.HkObj_HkbEventsFromRangeModifier.Leer(_g, x)
            If rangos IsNot Nothing Then
                r.Kind = GraphModifierKind.RangeEvents
                r.Input = rangos.InputValue : r.InputVariable = BoundVariable(rangos.VariableBindingSetObj, "inputValue") : r.LowerBound = rangos.LowerBound
                If rangos.EventRangesObj IsNot Nothing Then r.Ranges.AddRange(rangos.EventRangesObj.EventData.Select(Function(e) (e.UpperBound, EventOf(e.Event.Id), e.EventMode = WhileInRange)))
                Return True
            End If
            Dim reloj = Hk.HkObj_BSTimerModifier.Leer(_g, x)
            If reloj IsNot Nothing Then
                r.Kind = GraphModifierKind.Timer : r.EventName = EventOf(reloj.AlarmEvent.Id) : r.Repeats = reloj.ResetAlarm
                r.Seconds = reloj.AlarmTimeSeconds : r.SecondsVariable = BoundVariable(reloj.VariableBindingSetObj, "alarmTimeSeconds")
                Return True
            End If
            Dim relojHkb = Hk.HkObj_HkbTimerModifier.Leer(_g, x)
            If relojHkb IsNot Nothing Then
                r.Kind = GraphModifierKind.Timer : r.EventName = EventOf(relojHkb.AlarmEvent.Id)
                r.Seconds = relojHkb.AlarmTimeSeconds : r.SecondsVariable = BoundVariable(relojHkb.VariableBindingSetObj, "alarmTimeSeconds")
                Return True
            End If
            Dim porEvento = Hk.HkObj_HkbEventDrivenModifier.Leer(_g, x)
            If porEvento Is Nothing Then Return False
            r.Kind = GraphModifierKind.EventDriven : r.OnByDefault = porEvento.ActiveByDefault
            r.OnEvent = EventOf(porEvento.ActivateEventId) : r.OffEvent = EventOf(porEvento.DeactivateEventId)
            r.Children = ModifiersOf(porEvento.Modifier)
            Return True
        End Function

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
            If _isFallout4 AndAlso _fo4WithoutEffect.Contains(If(className, "")) Then Return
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

    ''' <summary>A generator the graph holds: a sequence with its name, its weight and the part of its length it is held at (TimePercentOf), a clip, or Other - a
    ''' class not applied, a null link (Node Nothing) or a state that does not exist.</summary>
    Friend Structure GraphLeaf
        Friend Node As GraphNode
        Friend Kind As GraphNodeKind
        Friend Name As String
        Friend Weight As Single
        Friend TimePercent As Single?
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

    ''' <summary>A float member a variable can be bound to: the variable's value (its bits) when one is bound, else the file's.</summary>
    Private Function BoundSingle(own As Single, variable As Integer, variables As Integer()) As Single
        Return If(variable >= 0 AndAlso variable < variables.Length, BitConverter.Int32BitsToSingle(variables(variable)), own)
    End Function

    ''' <summary>The part of its length a sequence is held at: fTimePercent, or its variable, with eUseTimePercentage (Fallout 4 0x1413A7FBA..7FD4,
    ''' 0x1413A8179..818A). Nothing: its time runs with the clock.</summary>
    Friend Function TimePercentOf(n As GraphNode, variables As Integer()) As Single?
        If Not n.UsesTimePercent Then Return Nothing
        Return BoundSingle(n.TimePercent, n.TimePercentVariable, variables)
    End Function

    ''' <summary>The weight of a sequence each frame (0x140BAFA60, written at 0x14054CA69; Fallout 4 0x1413A8380, written at 0x14080B4A9): 1; fPercent with
    ''' eBlendModeFunction 1; 1 - fPercent with 2; held to [0, 1] (0x140BAFA91..A96).</summary>
    Friend Function SequenceWeight(n As GraphNode, variables As Integer()) As Single
        Dim p = BoundSingle(n.Percent, n.PercentVariable, variables)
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
        ''' <summary>The events its modifiers sent in this walk, in order.</summary>
        Friend ReadOnly Raised As New List(Of String)
        ''' <summary>The modifiers that are running, by generator from the deepest up - the order the game generates them -, and what each keeps while it runs.</summary>
        Private ReadOnly _modifiers As New List(Of GraphModifier)
        Private ReadOnly _running As New Dictionary(Of GraphModifier, ModifierState)(ReferenceEqualityComparer.Instance)
        Private ReadOnly _path As New HashSet(Of GraphNode)(ReferenceEqualityComparer.Instance)

        Friend Sub New(variables As Integer())
            _variables = variables
        End Sub

        Friend Function ValueOf(variable As Integer, own As Integer) As Integer
            Return If(variable >= 0 AndAlso variable < _variables.Length, _variables(variable), own)
        End Function

        ''' <summary>The state a machine starts in, the same function in both games (SkyrimSE.exe 0x140AF8D30, Fallout4.exe 0x1414A86E0): startStateId; synchronized
        ''' (startStateMode 1), the value of its variable when it is the number of a state (0x140AF8EB7..F0E; 0x1414A887B..8D3); random (2), one of the enabled ones,
        ''' and here startStateId, which is one of them in every installed graph. When that state does not exist or is not enabled, the first enabled one, or the
        ''' first (0x140AF8F13..F46; 0x1414A88DB..891C, 0x1414A89C2..89FE).</summary>
        Friend Function StartOf(n As GraphNode) As Integer
            Dim id = ValueOf(n.StartVariable, n.Start)
            If n.StartMode = StartSync AndAlso n.SyncVariable >= 0 AndAlso n.SyncVariable < _variables.Length Then
                Dim v = _variables(n.SyncVariable), exists = n.States.ContainsKey(v)
#If DEBUG Then
                ' ParityGate own-graph-rest's directed mutant: the variable's value taken without asking whether it is a state
                If Fo4GBufferConstants.GateMutantOn("og-sync-unchecked") Then exists = True
#End If
                If exists Then id = v
            End If
            Dim s As GraphState = Nothing
            If n.States.Count = 0 OrElse (n.States.TryGetValue(id, s) AndAlso s.Enabled) Then Return id
            Dim inOrder = n.States.OrderBy(Function(x) x.Value.Index).ToList()
            Return inOrder.Where(Function(x) x.Value.Enabled).Append(inOrder(0)).First().Key
        End Function

        ''' <summary>What a running modifier keeps: whether it is on, the values of its outputs, the range its input is in (RangeEvents; -1: none), whether it is switched on
        ''' (EventDriven) and whether it has sent its event (Timer).</summary>
        Private NotInheritable Class ModifierState
            Friend Enabled As Boolean
            Friend Held As Integer()
            Friend Range As Integer = -1
            Friend SwitchedOn As Boolean
            Friend Sent As Boolean
        End Class

        ''' <summary>A running modifier never comes to rest (GraphModifier, Damping and Interpolate): the graph does not settle.</summary>
        Friend Unsettled As Boolean

        ''' <summary>The timers that are running and still send their event, with their seconds - one below 0 never does - and whether they send it again.</summary>
        Friend ReadOnly Iterator Property Timers As IEnumerable(Of (Modifier As GraphModifier, Seconds As Single, Repeats As Boolean))
            Get
                For Each m In _modifiers
                    If m.Kind <> GraphModifierKind.Timer OrElse m.EventName Is Nothing OrElse _running(m).Sent OrElse Not IsOn(m) Then Continue For
                    Dim s = BoundSingle(m.Seconds, m.SecondsVariable, _variables)
                    Dim repite = m.Repeats
#If DEBUG Then
                    ' ParityGate own-graph-rest-fo4's directed mutant: a timer that puts its clock back sends its event once
                    If Fo4GBufferConstants.GateMutantOn("og-timer-once") Then repite = False
#End If
                    If s >= 0.0F Then Yield (m, s, repite)
                Next
            End Get
        End Property

        Friend Sub TimerSent(m As GraphModifier)
            _running(m).Sent = True
        End Sub

        ''' <summary>A running hkbEventDrivenModifier waits for this event: on when it is off, off when it is on (0x1419BE640).</summary>
        Friend Function Hears(eventName As String) As Boolean
            Return _modifiers.Any(Function(m) Switches(m, eventName))
        End Function

        Private Function Switches(m As GraphModifier, eventName As String) As Boolean
            Return m.Kind = GraphModifierKind.EventDriven AndAlso String.Equals(If(_running(m).SwitchedOn, m.OffEvent, m.OnEvent), eventName, StringComparison.Ordinal)
        End Function

        Friend Sub Hear(eventName As String)
            For Each m In _modifiers.Where(Function(x) Switches(x, eventName)).ToList()
                _running(m).SwitchedOn = Not _running(m).SwitchedOn
            Next
        End Sub

        ''' <summary>The variables and the switched modifiers, as text: with the machines' states, where the graph is.</summary>
        Friend Function Situation() As String
            Return String.Join(",", _variables) & "|" & String.Concat(_modifiers.Where(Function(m) m.Kind = GraphModifierKind.EventDriven).Select(Function(m) If(_running(m).SwitchedOn, "1", "0")))
        End Function

        Private Function IsOn(m As GraphModifier) As Boolean
            Return ValueOf(m.EnableVariable, If(m.Enabled, 1, 0)) <> 0
        End Function

        Private Sub BindOut(m As GraphModifier, held As Integer())
            For i = 0 To held.Length - 1
                Dim v = m.Outputs(i).Variable
                If v >= 0 AndAlso v < _variables.Length Then _variables(v) = held(i)
            Next
        End Sub

        ''' <summary>The outputs a modifier has when it has just entered.</summary>
        Private Function EnteringValues(m As GraphModifier) As Integer()
            Dim toma = m.Kind = GraphModifierKind.Assign AndAlso IsOn(m)
#If DEBUG Then
            ' ParityGate own-graph-rest-fo4's directed mutant: a BSAssignVariablesModifier does not take its values
            If Fo4GBufferConstants.GateMutantOn("og-assign-not-applied") Then toma = False
#End If
            Return m.Outputs.Select(Function(o) If(toma, ValueOf(o.ValueVariable, o.Value), o.Own)).ToArray()
        End Function

        ''' <summary>The result of a BSInterpValueModifier that is updated once with no time gone (<paramref name="frame"/> False), or frame after frame.</summary>
        Private Function Interpolated(m As GraphModifier, frame As Boolean) As Integer
            Dim o = m.Outputs(0), g = BoundSingle(m.Gains(0).Own, m.Gains(0).Variable, _variables)
            Dim propio = m.SourceVariable >= 0 AndAlso m.SourceVariable = o.Variable
            If g = 1.0F OrElse (frame AndAlso propio AndAlso g > 0.0F) Then Return ValueOf(o.ValueVariable, o.Value)
            If frame AndAlso g > 0.0F AndAlso o.Variable >= 0 Then Unsettled = True                       ' a part of the way that depends on the length of the frame
            Return ValueOf(m.SourceVariable, m.Source)
        End Function

        ''' <summary>What a hkbDampingModifier ends in (DampingRest); where it entered, when it has no step.</summary>
        Private Function Damped(m As GraphModifier) As Integer
            Dim o = m.Outputs(0)
            If m.Gains.Count = 0 Then Return o.Own
            Dim g = m.Gains.Select(Function(x) CDbl(BoundSingle(x.Own, x.Variable, _variables))).ToArray(), chased = ValueOf(o.ValueVariable, o.Value)
            Dim v = BitConverter.Int32BitsToSingle(chased), d = DampingRest(v, g(0), g(1), g(2))
            If Not d.HasValue Then
                If o.Variable >= 0 Then Unsettled = True
                Return o.Own
            End If
            Return If(d.Value = v, chased, BitConverter.SingleToInt32Bits(CSng(d.Value)))
        End Function

        ''' <summary>The modifiers of a BSModifyOnceModifier: each entered, updated with no time gone and left (Fallout 4 0x1419F2776..284B).</summary>
        Private Sub Once(ms As List(Of GraphModifier))
            For Each m In ms
                Dim held = EnteringValues(m), enciende = IsOn(m)
                If m.Kind = GraphModifierKind.ModifyOnce AndAlso enciende Then Once(m.Children)
                If m.Kind = GraphModifierKind.Interpolate AndAlso enciende Then held = {Interpolated(m, frame:=False)}
                If m.Kind = GraphModifierKind.RangeEvents AndAlso enciende Then Send(m.Ranges.ElementAtOrDefault(RangeOf(m)).EventName)
                Exiting(m)
                BindOut(m, held)
            Next
        End Sub

        Private Sub Send(eventName As String)
            If eventName IsNot Nothing Then Raised.Add(eventName)
        End Sub

        ''' <summary>What a modifier does on leaving, on or off.</summary>
        Private Sub Exiting(m As GraphModifier)
            If m.Kind = GraphModifierKind.EventOnDeactivate Then Send(m.EventName)
            If m.Kind = GraphModifierKind.ModifyOnce Then Once(m.OnLeaving)
        End Sub

        Private Sub Enter(m As GraphModifier)
            Dim s As New ModifierState With {.Enabled = IsOn(m), .SwitchedOn = m.OnByDefault, .Held = EnteringValues(m)}
            _running(m) = s
            If m.Kind = GraphModifierKind.ModifyOnce AndAlso s.Enabled Then Once(m.Children)
            BindOut(m, s.Held)
        End Sub

        Private Sub Leave(m As GraphModifier)
            Dim s = _running(m)
            _running.Remove(m)
            Exiting(m)
            BindOut(m, s.Held)
        End Sub

        ''' <summary>One step of the running modifiers over the variables, in the order they are generated. One that has just been switched off leaves and enters again, off
        ''' (Fallout 4 0x14153F790).</summary>
        Private Sub StepVariables()
            For Each m In _modifiers
                Dim s = _running(m), enciende = IsOn(m)
                If s.Enabled AndAlso Not enciende Then
                    Leave(m) : Enter(m)
                    Continue For
                End If
                s.Enabled = enciende
                If Not enciende Then Continue For
                If m.Kind = GraphModifierKind.Damping Then s.Held = {Damped(m)}
                If m.Kind = GraphModifierKind.Interpolate Then s.Held = {Interpolated(m, frame:=True)}
                BindOut(m, s.Held)
            Next
        End Sub

        ''' <summary>The range the input of a hkbEventsFromRangeModifier is in; -1: none.</summary>
        Private Function RangeOf(m As GraphModifier) As Integer
            Dim v = BoundSingle(m.Input, m.InputVariable, _variables)
            Return If(m.LowerBound <= v, m.Ranges.FindIndex(Function(x) x.UpperBound >= v), -1)
        End Function

        ''' <summary>The events of the ranges the inputs are in (GraphModifier, RangeEvents).</summary>
        Private Sub SendRanges()
            For Each m In _modifiers.Where(Function(x) x.Kind = GraphModifierKind.RangeEvents AndAlso IsOn(x))
                Dim s = _running(m), i = RangeOf(m)
                If i >= 0 AndAlso (i <> s.Range OrElse m.Ranges(i).WhileIn) Then Send(m.Ranges(i).EventName)
                s.Range = i
            Next
        End Sub

        ''' <summary>What is active from <paramref name="root"/>, with its modifiers. A variable they move can change what is active, so the walk is repeated until nothing
        ''' changes: one pass per modifier that runs or leaves is the longest chain of them. A machine or a modifier that is no longer active is forgotten: it starts again when it comes back.</summary>
        Friend Sub Walk(root As GraphNode)
            Started.Clear() : Raised.Clear()
            Dim pasada = 0, tope = 0
            Do
                Machines.Clear() : Leaves.Clear() : _modifiers.Clear() : Mixed = False
                Visit(root)
                Dim antes = CType(_variables.Clone(), Integer())
                Dim salen = _running.Keys.Where(Function(x) Not _modifiers.Contains(x)).ToList()
                tope = Math.Max(tope, _modifiers.Count + salen.Count)
                ' what comes in enters before what goes out leaves (Fallout 4 0x141481F70)
                Dim entran = _modifiers.Where(Function(x) Not _running.ContainsKey(x)).ToList()
#If DEBUG Then
                ' ParityGate own-graph-rest-fo4's directed mutant: what goes out leaves first
                If Fo4GBufferConstants.GateMutantOn("og-leave-first") Then
                    For Each m In salen : Leave(m) : Next
                    salen.Clear()
                End If
#End If
                For Each m In entran : Enter(m) : Next
                For Each m In salen : Leave(m) : Next
                Unsettled = False
                StepVariables()
                ' a switch that enters on brings its modifier with it: it is found in the next pass
                Dim faltan = _modifiers.Any(Function(m) m.Kind = GraphModifierKind.EventDriven AndAlso IsOn(m) AndAlso _running(m).SwitchedOn AndAlso m.Children.Any(Function(c) Not _modifiers.Contains(c)))
                pasada += 1
                If Not faltan AndAlso (antes.SequenceEqual(_variables) OrElse pasada > tope) Then Exit Do
            Loop
            SendRanges()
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
                        Current(n) = StartOf(n)
                        Started.Add(n)
                    End If
                    Dim s As GraphState = Nothing
                    If n.States.TryGetValue(Current(n), s) Then Visit(s.Generator) Else Leaves.Add(New GraphLeaf With {.Kind = GraphNodeKind.Other})
                Case GraphNodeKind.ModifierGenerator
                    Visit(n.Children(0))
                    AddModifiers(n.Modifiers)
                Case GraphNodeKind.Selector
                    Dim i = ValueOf(n.StartVariable, n.Start)
                    Visit(If(i >= 0 AndAlso i < n.Children.Length, n.Children(i), Nothing))
                Case GraphNodeKind.Blender
                    Mixed = True
                    For Each c In n.Children : Visit(c) : Next
                Case GraphNodeKind.Sequence
                    Leaves.Add(New GraphLeaf With {.Node = n, .Kind = n.Kind, .Name = n.Sequence, .Weight = SequenceWeight(n, _variables),
                                                   .TimePercent = TimePercentOf(n, _variables)})
                Case Else
                    Leaves.Add(New GraphLeaf With {.Node = n, .Kind = n.Kind, .Name = n.Name})
            End Select
            _path.Remove(n)
        End Sub

        Private Sub AddModifiers(ms As List(Of GraphModifier))
            For Each m In ms
                If _modifiers.Contains(m) Then Continue For
                _modifiers.Add(m)
                Dim s As ModifierState = Nothing
                If Not IsOn(m) Then Continue For
                If m.Kind = GraphModifierKind.List OrElse (m.Kind = GraphModifierKind.EventDriven AndAlso _running.TryGetValue(m, s) AndAlso s.SwitchedOn) Then AddModifiers(m.Children)
            Next
        End Sub
    End Class

    ''' <summary>The sequences a graph can come to play whatever events come: the ones of the states it starts in, with its variables as its file has them, and of the states the transitions lead to from there. What nothing here
    ''' says is ever passed does not count: a transition with a condition, a state that is not enabled, a choice a variable would have to change, a sequence of weight 0.</summary>
    Private Function PlayableOf(g As OwnGraph) As HashSet(Of String)
        Dim r As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase), vistos As New HashSet(Of GraphNode)(ReferenceEqualityComparer.Instance), faltan As New Stack(Of GraphNode), w As New Walker(g.Variables)
        faltan.Push(g.Root)
        While faltan.Count > 0
            Dim n = faltan.Pop()
            If n Is Nothing OrElse Not vistos.Add(n) Then Continue While
            Select Case n.Kind
                Case GraphNodeKind.Sequence
                    If SequenceWeight(n, g.Variables) > 0.0F Then r.Add(If(n.Sequence, ""))
                Case GraphNodeKind.Selector
                    faltan.Push(n.Children.ElementAtOrDefault(w.ValueOf(n.StartVariable, n.Start)))
                Case GraphNodeKind.StateMachine
                    Dim ids As New List(Of Integer) From {w.StartOf(n)}, i = 0
                    While i < ids.Count
                        Dim s As GraphState = Nothing, d As GraphState = Nothing
                        If n.States.TryGetValue(ids(i), s) Then
                            faltan.Push(s.Generator)
                            For Each t In s.Transitions.Concat(n.Wildcards)
                                If Not t.Conditional AndAlso Not ids.Contains(t.ToState) AndAlso n.States.TryGetValue(t.ToState, d) AndAlso d.Enabled Then ids.Add(t.ToState)
                            Next
                        End If
                        i += 1
                    End While
                Case Else
                    For Each c In n.Children : faltan.Push(c) : Next
            End Select
        End While
        Return r
    End Function

    ''' <summary>THE STATE THE GRAPH SETTLES IN by itself (the module's doc). <paramref name="sequences"/>: the model's, by name - the game asks for them by a
    ''' BSFixedString, which ignores the case (0x140EB0FD0..FE2, 0x140EB2C20), and so do its events: the text key "end" IS the event "End".
    ''' <paramref name="variables"/>: initial values given by a gate (Nothing: the graph's).
    ''' <para>Each turn: the events waiting (the states' enter / exit ones, then the ones their modifiers sent), in order; with none, the first text key or trigger of a
    ''' running leaf, or the first timer, some active machine or modifier listens to (a sequence or clip that does not repeat, and a timer, give each once). Every active machine
    ''' hears the event, from the root down: the transitions of its state, then its wildcards. The same states, with the same variables, meeting the same event from the same
    ''' source twice = a ring: not settled.</para></summary>
    Friend Function RestOf(g As OwnGraph, sequences As IReadOnlyDictionary(Of String, SequenceTiming), Optional variables As Integer() = Nothing) As GraphRest
        Dim r As New GraphRest()
        Dim w As New Walker(CType(If(variables, g.Variables).Clone(), Integer()))
        Dim t = 0.0R
        Dim since As New Dictionary(Of Object, Double)                                  ' what runs (a sequence by its name, a clip by itself): when it started
        Dim waiting As New List(Of String)
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        Dim ids As New Dictionary(Of Object, Integer)(ReferenceEqualityComparer.Instance)
        Dim idOf = Function(n As Object) As Integer
                       Dim i As Integer
                       If Not ids.TryGetValue(n, i) Then i = ids.Count : ids(n) = i
                       Return i
                   End Function
        Do
            w.Walk(g.Root)
            If w.Unsettled Then Return r
            For Each m In w.Started
                Dim s As GraphState = Nothing
                If m.States.TryGetValue(w.Current(m), s) Then waiting.AddRange(s.EnterEvents)
            Next
            waiting.AddRange(w.Raised)
            Dim running As New List(Of (Key As Object, Length As Double?, Loops As Boolean, Keys As List(Of (Time As Double, EventName As String))))
            Dim keys As New HashSet(Of Object)
            For Each h In w.Leaves
                Dim q As SequenceTiming = Nothing
                If h.Kind = GraphNodeKind.Sequence AndAlso sequences.TryGetValue(h.Name, q) Then
                    Dim k As Object = h.Name.ToLowerInvariant()
                    If keys.Add(k) Then
                        ' a sequence held at a part of its length does not run with the clock and sends none of its keys (Fallout 4 0x1413A7F26..2D, 0x1413A8040..47)
                        Dim held = h.TimePercent.HasValue
#If DEBUG Then
                        ' ParityGate own-graph-rest-fo4's directed mutant: its keys are sent
                        If Fo4GBufferConstants.GateMutantOn("og-percent-keys") Then held = False
#End If
                        Dim sent = If(held, New List(Of (Time As Double, EventName As String)),
                                      q.Keys.Select(Function(z) (Time:=z.Time, EventName:=g.EventOfKey(z.EventName))).ToList())
                        running.Add((k, q.Length, q.Loops, sent))
                    End If
                ElseIf h.Kind = GraphNodeKind.Clip AndAlso keys.Add(h.Node) Then
                    running.Add((h.Node, h.Node.Duration, h.Node.Loops, h.Node.Triggers))
                End If
            Next
            For Each m In w.Timers
                keys.Add(m.Modifier)
                ' one that repeats with no time rings in every frame
                If m.Repeats AndAlso m.Seconds = 0.0F Then since(m.Modifier) = t
                running.Add((m.Modifier, If(m.Repeats, CType(m.Seconds, Double?), Nothing), m.Repeats, New List(Of (Time As Double, EventName As String)) From {(m.Seconds, m.Modifier.EventName)}))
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
            Dim escucha = Function(e As String) listeners.ContainsKey(e) OrElse w.Hears(e)
            waiting.RemoveAll(Function(e) Not escucha(e))
            Dim nextEvent As String = Nothing, source = "", at = t, reloj As GraphModifier = Nothing, relojRepite = False
            If waiting.Count > 0 Then
                nextEvent = waiting(0)
                waiting.RemoveAt(0)
            Else
                For Each c In running
                    For Each k In c.Keys
                        If Not escucha(k.EventName) Then Continue For
                        Dim u = since(c.Key) + k.Time
                        If u < t Then
                            If Not c.Loops OrElse Not (c.Length.GetValueOrDefault() > 0.0R) Then Continue For            ' given already
                            u += c.Length.Value * Math.Ceiling((t - u) / c.Length.Value)
                        End If
                        If nextEvent IsNot Nothing AndAlso Not (u < at) Then Continue For
                        nextEvent = k.EventName : at = u
                        reloj = TryCast(c.Key, GraphModifier) : relojRepite = c.Loops
                        source = If(TypeOf c.Key Is String, "s" & CStr(c.Key), "c" & idOf(c.Key).ToString(Globalization.CultureInfo.InvariantCulture))
                    Next
                Next
            End If
            If nextEvent Is Nothing Then r.Settled = True : Return r
            t = Math.Max(t, at)
            Dim states = w.Current.Select(Function(kv) (Id:=idOf(kv.Key), State:=kv.Value)).OrderBy(Function(x) x.Id).Select(Function(x) $"{x.Id}:{x.State}")
            If Not seen.Add($"{String.Join(",", states)}|{w.Situation()}|{nextEvent}|{source}") Then Return r
            If reloj IsNot Nothing Then
                If relojRepite Then since(reloj) = t Else w.TimerSent(reloj)
            End If
            w.Hear(nextEvent)
            Dim moved As New HashSet(Of GraphNode)(ReferenceEqualityComparer.Instance)
            Dim oyen As List(Of (Machine As GraphNode, Transition As GraphTransition)) = Nothing
            If Not listeners.TryGetValue(nextEvent, oyen) Then Continue Do
            For Each x In oyen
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

    ''' <summary>A graph and the identity of every file it was read from (FilesDictionary's own rule of validity): a file that changes, appears or goes renews it, the first time the graph is asked
    ''' for in a later operation that reads files (<see cref="FilesMayHaveChanged"/>).</summary>
    Private NotInheritable Class GraphMemo
        Friend Graph As OwnGraph
        Friend Files As List(Of (Path As String, Id As FilesDictionary_class.IdentidadDeLectura))
        ''' <summary>The operation its files were last looked at in.</summary>
        Friend LookedAtIn As Long
        Friend Function Valid() As Boolean
#If DEBUG Then
            Threading.Interlocked.Increment(GateFilesLookedAt)
#End If
            Return Files.All(Function(f) FilesDictionary_class.IdentidadDeLectura.Iguales(f.Id, FilesDictionary_class.IdentidadDeLecturaDe(f.Path)))
        End Function
    End Class

    Private _operation As Long
#If DEBUG Then
    ''' <summary>DEBUG ONLY (ParityGate own-graph-rest-fo4 [of-files]): how many times the files of a graph were looked at.</summary>
    Friend GateFilesLookedAt As Integer
#End If

    ''' <summary>An operation that reads files starts - a NIF is opened (Nifcontent_Class_Manolo.Load_Manolo; the bake opens its own), the scene is exported (NifStaticState.FilesMayHaveChanged) -:
    ''' the graphs kept look at their files again, each once. A frame reads none, and asks the disk nothing.</summary>
    Friend Sub FilesMayHaveChanged()
        Threading.Interlocked.Increment(_operation)
    End Sub

    Private ReadOnly _graphs As New ConcurrentDictionary(Of String, GraphMemo)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>The graph of a project file of the load order, for a NIF of that game, read once while its files stay the same (safe across threads: the worst case
    ''' reads it twice; the operation is read before the files, so one that starts meanwhile makes the next call look again).</summary>
    Friend Function GraphOf(project As String, isFallout4 As Boolean) As OwnGraph
        Dim m As GraphMemo = Nothing
        Dim clave = If(isFallout4, "fo4|", "sse|") & project
        Dim operation = Threading.Interlocked.Read(_operation)
        If _graphs.TryGetValue(clave, m) Then
            Dim looked = Threading.Interlocked.Read(m.LookedAtIn) = operation
#If DEBUG Then
            ' ParityGate own-graph-rest-fo4 [of-files]'s directed mutant: the files looked at every time the graph is asked for
            If Fo4GBufferConstants.GateMutantOn("og-files-each-time") Then looked = False
#End If
            If looked Then Return m.Graph
            If m.Valid() Then
                Threading.Interlocked.Exchange(m.LookedAtIn, operation)
                Return m.Graph
            End If
        End If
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
        _graphs(clave) = New GraphMemo With {.Graph = g, .LookedAtIn = operation, .Files = files.Select(Function(f) (f.Key, f.Value)).ToList()}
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
        ''' <summary>The sequences of the model its graph can come to play (OwnGraph.Playable).</summary>
        Friend ReadOnly CanRun As New HashSet(Of NiControllerSequence)(ReferenceEqualityComparer.Instance)
        ''' <summary>The active sequences held at a part of their length (GraphLeaf.TimePercent): their time does not go on, whatever their cycle.</summary>
        Friend ReadOnly HeldByPercent As New HashSet(Of NiControllerSequence)(ReferenceEqualityComparer.Instance)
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

    ''' <summary>The rest the model's own graph gives in <paramref name="lectura"/>: Nothing for a NIF of neither game (TracedEngine) or hung by a connect point
    ''' (BuildModelRestOf), Never, and - as the law reads - for a loose piece its graph leaves empty (<see cref="ShownAsFile"/>).</summary>
    Friend Function RestOfModel(nif As Nifcontent_Class_Manolo, Optional lectura As GraphReading = GraphReading.AsTheLaw) As ModelRest
        If nif Is Nothing OrElse lectura = GraphReading.Never Then Return Nothing
        If nif.HungByConnectPoint OrElse Not NifSceneVisibility.TracedEngine(nif).HasValue Then Return Nothing     ' BuildModelRestOf's tests, without asking the scope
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

    ''' <summary>The notice of ShownAsFile (LoadState.MarkerShown), with the NIF's game.</summary>
    Friend Function ShownAsFileNotice(nif As Nifcontent_Class_Manolo) As (Text As String, Id As PreviewModel.FrameNoticeId)
        Dim juego = If(IsSseNif(nif), "Skyrim SE", "Fallout 4")
        Return ($"{juego}: at rest the game shows nothing of this piece, which its own behavior graph turns on and off; shown as the file has it", PreviewModel.FrameNoticeId.OwnGraphLeavesEmpty)
    End Function

    ''' <summary>The game of a NIF whose own graph is read (BuildModelRestOf reads no other): True Skyrim SE, False Fallout 4.</summary>
    Private Function IsSseNif(nif As Nifcontent_Class_Manolo) As Boolean
        Return NifSceneVisibility.TracedEngine(nif).GetValueOrDefault(False)
    End Function

    ''' <summary>NifStaticState's builder of GraphLeavesLooseEmpty: with the graph nothing of the file is there to see (NifStaticState.SomethingToShow, Always), and without it
    ''' something is (Never). A piece put on an actor, or one whose graph writes nothing, is not.</summary>
    Friend Function LeavesLooseEmpty(nif As Nifcontent_Class_Manolo, m As ModelRest) As Boolean
        If m Is Nothing OrElse nif.PutOnAnActor OrElse m.WritesNothing Then Return False
        Dim e = NifStaticState.De(nif), sse = IsSseNif(nif)
        Return Not e.SomethingToShow(sse, GraphReading.Always) AndAlso e.SomethingToShow(sse, GraphReading.Never)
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
        Dim sse = IsSseNif(nif)
        For Each s In nif.GetShapes()
            Dim chain = NifSceneVisibility.ParentChain(nif, s)
            If Not ShapePaintLaw.ShowsAtRest(nif, s, chain, sse, GraphReading.Always) AndAlso ShapePaintLaw.ShowsAtRest(nif, s, chain, sse, GraphReading.Never) Then r.Add(s)
        Next
        Return r
    End Function

    ''' <summary>NifStaticState's builder of ModelRest: the model's rest - the graph, the sequences and their keys have no writer in the app; an edit makes the seat
    ''' again (NifStaticState.Editado). Nothing for a NIF of neither game, and for a piece the game hangs by a connect point: no one reads its BGED - only the root's
    ''' is looked at (Fallout 4 0x14035F3B0) - and its sequences go to the root's manager (0x14186F6C5..7D6), which the root's graph moves.</summary>
    Friend Function BuildModelRestOf(nif As Nifcontent_Class_Manolo) As ModelRest
        If nif Is Nothing OrElse nif.Blocks Is Nothing OrElse nif.HungByConnectPoint OrElse Not NifSceneVisibility.TracedEngine(nif).HasValue Then Return Nothing
#If DEBUG Then
        ' ParityGate own-graph-rest's directed mutant: the model's own graph not read, as before this law
        If Fo4GBufferConstants.GateMutantOn("og-not-read") Then Return Nothing
#End If
        Dim fo4 = Not IsSseNif(nif)
        Return BuildModelRest(nif, Function(p As String) GraphOf(p, fo4))
    End Function

#If DEBUG Then
    ''' <summary>DEBUG ONLY (ParityGate own-graph-rest): the rest a gate built for a NIF in memory, read by the laws as the model's own (a new version of its seat).</summary>
    Friend Sub PlaceForGate(nif As Nifcontent_Class_Manolo, m As ModelRest)
        NifStaticState.PlaceModelRestForGate(nif, m)
    End Sub
#End If

    ''' <summary>The graph the model carries, given by <paramref name="graphOfProject"/>; Nothing, with the reason in <paramref name="m"/>, when it has none that speaks.</summary>
    Private Function GraphOfModel(nif As Nifcontent_Class_Manolo, m As ModelRest, graphOfProject As Func(Of String, OwnGraph)) As OwnGraph
        ' on the root; one, in the 1,320 of Skyrim SE and in 1,217 of the 1,219 of Fallout 4: the other two (the boat's arrival and departure) carry two of one graph
        Dim bged = TryCast(nif.ExtraDataDeRaizCargada("BGED"), BSBehaviorGraphExtraData)
        If bged Is Nothing Then m.Reason = "no graph of its own" : Return Nothing
        m.Project = If(bged.BehaviourGraphFile?.String, "")
        ' Controls Base Skeleton: the graph is tied to the actor's 3D, not to the piece's (0x14021E417..43C; Fallout 4 0x14035F1F4..20C)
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

    ''' <summary>What the hkVis slot of <paramref name="o"/> says of it at the graph's rest, True shown / False hidden; Nothing: it has none that is written.</summary>
    Friend Function SlotOf(nif As Nifcontent_Class_Manolo, o As NiAVObject, lectura As GraphReading) As Boolean?
        Dim m = RestOfModel(nif, lectura)
        Dim v As Boolean
        If m Is Nothing OrElse m.Slots.Count = 0 OrElse Not m.Slots.TryGetValue(o, v) Then Return Nothing
        Return v
    End Function

    ''' <summary>Fallout 4: the first of <paramref name="objetos"/> whose hkVis slot the engine leaves without a value; Nothing without any.</summary>
    Friend Function Fo4UnwrittenSlot(nif As Nifcontent_Class_Manolo, objetos As IEnumerable(Of NiAVObject)) As NiAVObject
        Dim m = RestOfModel(nif)
        If m Is Nothing OrElse m.UnwrittenSlots.Count = 0 Then Return Nothing
        Return objetos.FirstOrDefault(Function(o) o IsNot Nothing AndAlso m.UnwrittenSlots.Contains(o))
    End Function

    ''' <summary>RestOfModel without its memo; <paramref name="graphOfProject"/> gives the graph of a project file (the load order's, or a gate's own) and
    ''' <paramref name="variables"/> its initial values when a gate sets them.</summary>
    Friend Function BuildModelRest(nif As Nifcontent_Class_Manolo, graphOfProject As Func(Of String, OwnGraph),
                                   Optional variables As Func(Of OwnGraph, Integer()) = Nothing) As ModelRest
        Dim m As New ModelRest()
        Dim g = GraphOfModel(nif, m, graphOfProject)
        ' An art object without a graph runs one sequence, by its name; the others are stopped (Fallout 4 0x140B90CFC..D71; Skyrim SE 0x1405D7DCB..E6D)
        Dim soloElImpacto = g Is Nothing AndAlso nif.IsActorEffect AndAlso nif.ExtraDataDeRaizCargada("BGED") Is Nothing
        If g Is Nothing AndAlso Not soloElImpacto Then Return m
        Dim raiz = TryCast(GameAttachLaw.ModelRoot(nif), NiObjectNET)
        Dim manager = If(raiz Is Nothing, Nothing, nif.LoadedOwnChain(raiz).OfType(Of NiControllerManager)().FirstOrDefault())     ' 0x14054C8B5; Fallout 4 0x14080B9A0
        Dim seqs = SequencesOf(nif, manager)
        If soloElImpacto Then
            Dim impacto As NiControllerSequence = Nothing
            If Not seqs.TryGetValue("SpecialIdle_HitEffect", impacto) Then Return m
            m.Active.Add((impacto, 1.0F, SequenceTimeAtRest(impacto)))
            AplicarActivas(nif, m)
            Return m
        End If
        m.Graph = RestOf(g, seqs.ToDictionary(Function(s) s.Key, Function(s) TimingOf(nif, s.Value), StringComparer.OrdinalIgnoreCase), variables?.Invoke(g))
        If Not m.Graph.Settled Then m.Reason = "its graph never settles" : Return m
        If g.Playable IsNot Nothing Then m.CanRun.UnionWith(seqs.Where(Function(s) g.Playable.Contains(s.Key)).Select(Function(s) s.Value))
        ReadSlots(nif, g, m, isFallout4:=Not IsSseNif(nif))
        For Each h In m.Graph.Leaves
            Dim s As NiControllerSequence = Nothing
            If h.Kind <> GraphNodeKind.Sequence OrElse Not seqs.TryGetValue(h.Name, s) Then Continue For             ' 0x14054C969, Fallout 4 0x14080BA57: no sequence, nothing done
            ' a sequence already running is not activated again (0x140F57D65); two generators of one sequence write its weight one after the other
            Dim ya = m.Active.FindIndex(Function(a) a.Sequence Is s)
            If ya >= 0 Then
                m.Active(ya) = (s, h.Weight, m.Active(ya).Time)
            Else
                m.Active.Add((s, h.Weight, If(h.TimePercent.HasValue, SequenceTimeAtPercent(s, h.TimePercent.Value), SequenceTimeAtRest(s))))
                If h.TimePercent.HasValue Then m.HeldByPercent.Add(s)
            End If
        Next
        AplicarActivas(nif, m)
        Return m
    End Function

    ''' <summary>What the active sequences of <paramref name="m"/> put in the blend interpolators and in the targets of the model.</summary>
    Private Sub AplicarActivas(nif As Nifcontent_Class_Manolo, m As ModelRest)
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
    End Sub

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

    ''' <summary>The time of a sequence held at <paramref name="percent"/> of its length (TimePercentOf): that part of (end - begin) / frequency (Fallout 4
    ''' 0x1413A8179..818A; the length, 0x14080B4CD..D9), by its frequency, and into its range as NiControllerSequence::ComputeScaledTime (0x141736B60): a LOOP wraps,
    ''' but for a whole length, which stays at the end (0x141736BE1..BE4); any other cycle is held between its two ends (0x141736C11..C20).</summary>
    Friend Function SequenceTimeAtPercent(s As NiControllerSequence, percent As Single) As Single
        Dim lo = s.StartTime, hi = s.StopTime
        Dim st = ((hi - lo) / s.Frequency * percent) * s.Frequency
        If s.CycleType = NiflySharp.Enums.CycleType.CYCLE_LOOP Then
            If hi <> lo AndAlso st - lo = hi - lo Then Return hi
            Return ControllerRestLaw.CycleAtRest(0, s.Frequency, st, lo, hi)
        End If
        Return If(st > hi, hi, Math.Max(lo, st))
    End Function

    ''' <summary>NiControllerSequence::ComputeScaledTime (0x140F58A80; Fallout 4 0x141736B60) at the preview's rest: a LOOP at the clock's zero, any other cycle held at the end it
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
    ''' pointers, the case ignored), which the controller writes only when active (bit 3 of its flags, 0x140F5DB0F..1E; Fallout 4 0x14173BC0C..1B) and the object
    ''' carries bit 1 of its flags ([obj+0xF4], 0x140F5DBF1..BFC; Fallout 4 [obj+0x108], 0x14173BD01..0D). A geometry the loader rebuilt is no longer the object the
    ''' controller points at (SseLoaderLaw). Nothing = not written.</summary>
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

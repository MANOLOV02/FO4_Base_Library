Option Strict On
Option Explicit On

Imports NiflySharp
Imports NiflySharp.Blocks

''' <summary>pre-S7 T1 F1-1 (propuesta_pre_s7.md §2.5 F1-1, re_dospadres §1.1 / §1.6): WHO IS THE PARENT OF A BLOCK, as the engine links it -
''' ONE SEAT for both games. NiStream links each NiNode in block order (SSE <c>0x140EE64A4..64F8</c>, FO4 <c>0x1416DF420..44E</c>): its
''' LinkObject sets the size of its array (SSE <c>0x140EE15D6</c>, FO4 <c>0x1416BE1D6</c>) and calls the class's SetAt for each slot (SSE
''' <c>vt+0x1E0</c>, FO4 <c>vt+0x208</c>); SetAt's SetParent detaches the child from a former parent (DetachChild / DetachChildAt / RemoveAt,
''' NiSwitchNode's override resets its index). So <b>a block hangs from the LAST NiNode that links it</b>, the former parent's slot stays
''' null (not compacted, its size drops by one when it was its last), a NiSwitchNode whose active slot is now null or past its size gets
''' index −1, and one parent listing a child twice keeps the later slot. Proven with the exe as the oracle (re_dospadres <c>emu_link</c>:
''' 3.006 graphs per game, 0 differences). NiflySharp's <c>NifFile.GetParentNode</c> answers the FIRST by block index (<c>NifFile.cs:1025-1032</c>):
''' not the engine.
''' <para>One pass over the children of every NiNode, no index map (a consulted object's index comes from <c>GetBlockIndex</c>, once per
''' query); no cache (WM edits the NIF): one <see cref="Link"/> per walk, never one per step (rv-37). A reference −1 or out of
''' <c>Blocks.Count</c> is a null slot (the engine does not check the range, SSE <c>0x140EE53D0</c>: an index out of it is a broken file).</para>
''' Gate: ParityGate <c>nif-link-law</c> (re_dospadres §1.6 item 3, the 7 checks) against the exe's link of the fixed graphs
''' (<c>C:\RE-Tooling\docs\pre_s7_s7\oraculos\exportar_ec.py</c> exp_link -&gt; <c>ln_link.tsv</c> in the oracles' folder (ParityGate OraculosPreS7: C:\RE-Tooling\docs\pre_s7_s7\oraculos\tsv)). Mutant (Debug):
''' <c>ln-first-parent</c> (the parent is the first by index, today's law of the app).</summary>
Public Module NifLinkLaw

    ''' <summary>The writer of <see cref="Link"/>: re_dospadres §1.1 (<c>emu_link.link_law</c>), each step with its addresses.</summary>
    Public Function Link(nif As NifFile) As LinkedTree
        Dim n = nif.Blocks.Count
        Dim t As New LinkedTree(n)
        For b = 0 To n - 1
            Dim node = TryCast(nif.Blocks(b), NiNode)
            If node Is Nothing OrElse node.Children Is Nothing Then Continue For
            Dim refs = node.Children.Indices.ToArray()
            t.Slots(b) = Enumerable.Repeat(-1, refs.Length).ToArray()   ' SetSize(k): k null slots, size 0
            t.Size(b) = 0
            Dim sw = TryCast(node, NiSwitchNode)
            ' NiSwitchNode's index, read as int32 by LoadBinary (SSE 0x140EED3C0 [+0x12C], FO4 0x1416CB720 [+0x144]): the file's uint
            If sw IsNot Nothing Then t.SwitchIndex(b) = BitConverter.ToInt32(BitConverter.GetBytes(sw.Index), 0)
            For i = 0 To refs.Length - 1
                Dim c = refs(i)
                If c < 0 OrElse c >= n Then c = -1                     ' GetObjectFromLinkID: -1 -> null (SSE 0x140EE53C8..53CF, FO4 0x1416DE588..58F)
                If c >= 0 Then
                    Dim p = t.Parent(c)
                    If p >= 0 Then
#If DEBUG Then
                        ' ParityGate nif-link-law's directed mutant: the parent is the first that lists the block (NiflySharp GetParentNode, the
                        ' app's law before pre-S7): the later parent lists it too and nobody detaches it.
                        If Fo4GBufferConstants.GateMutantOn("ln-first-parent") Then
                            t.Slots(b)(i) = c
                            If i >= t.Size(b) Then t.Size(b) = i + 1
                            Continue For
                        End If
#End If
                        ' SetParent (SSE 0x140EE0F00..0F0F, FO4 0x1416C9090..909F) -> DetachChild: the child's slot in the former parent (SSE
                        ' [c+0x38], 0x140EE1D8E..1DA0; FO4 the first equal slot, 0x1416BE8F0..909: the same slot) is nulled by RemoveAt (SSE
                        ' 0x140EE3760, FO4 0x1416C02F0), the size drops by one when it was the last
                        Dim j = Array.IndexOf(t.Slots(p), c)
                        t.Slots(p)(j) = -1
                        If j = t.Size(p) - 1 Then t.Size(p) -= 1
                        ' NiSwitchNode's DetachChild / DetachChildAt (SSE 0x140EED87F..8A7 / 0x140EED9F3..A1B, FO4 0x1416CBB6B..B93 /
                        ' 0x1416CBCD9..D01): an index above -1 past the size or on a null slot becomes -1
                        If TypeOf nif.Blocks(p) Is NiSwitchNode Then
                            Dim si = t.SwitchIndex(p)
                            If si > -1 AndAlso (si >= t.Size(p) OrElse t.Slots(p)(si) = -1) Then t.SwitchIndex(p) = -1
                        End If
                        t.Parent(c) = -1                               ' SSE 0x140EE1F69, FO4 0x1416C91E0
                    End If
                    t.Parent(c) = b                                    ' SSE 0x140EE0F15, FO4 0x1416C90A5
                    t.SlotOf(c) = i                                    ' SSE [c+0x38] := i (0x140EE2196 / 0x140EE1608)
                End If
                t.Slots(b)(i) = c                                      ' SetAt: SSE 0x140EE3880..38F1, FO4 0x1416C0410..0481
                If i >= t.Size(b) Then t.Size(b) = i + 1
            Next
        Next
        Return t
    End Function

    ''' <summary>The NiNode the engine hangs <paramref name="obj"/> from (<see cref="Link"/>'s parent), Nothing without one or when
    ''' <paramref name="obj"/> is not a block of <paramref name="nif"/>. One Link per call (or the open <see cref="Ambito"/>'s): a walk up a
    ''' chain makes its own Link once and reads <see cref="LinkedTree.Parent"/> (rv-37).</summary>
    Public Function EngineParentNode(nif As NifFile, obj As INiObject) As NiNode
        Return EngineParentNode(nif, Arbol(nif), obj)
    End Function

    ''' <summary><see cref="EngineParentNode"/> over a Link the caller already made.</summary>
    Public Function EngineParentNode(nif As NifFile, tree As LinkedTree, obj As INiObject) As NiNode
        Dim idx As Integer
        If obj Is Nothing OrElse Not nif.GetBlockIndex(obj, idx) Then Return Nothing
        Dim p = tree.Parent(idx)
        Return If(p < 0, Nothing, TryCast(nif.Blocks(p), NiNode))
    End Function

    ''' <summary>pre-S7 paso 9 (rv-36 table C, D1: the other face of the same law): the children the engine holds in <paramref name="node"/>,
    ''' in slot order - its non-null slots after the link (<see cref="LinkedTree.Slots"/>: a block a later parent took is null here, a
    ''' reference out of range is null, one listed twice by the same parent only in the later slot). Empty for a block that is not a NiNode of
    ''' <paramref name="nif"/>. The ONE seat of every downward walk of the engine's tree (rv-36 C, rv-78).</summary>
    Public Function EngineChildren(nif As NifFile, tree As LinkedTree, node As INiObject) As List(Of NiObject)
        Dim r As New List(Of NiObject)
        Dim idx As Integer
        If node Is Nothing OrElse Not nif.GetBlockIndex(node, idx) OrElse tree.Slots(idx) Is Nothing Then Return r
        For Each c In tree.Slots(idx)
            If c >= 0 Then r.Add(TryCast(nif.Blocks(c), NiObject))
        Next
        Return r
    End Function

    ''' <summary><see cref="EngineChildren"/> by block index (the walks that read indices).</summary>
    Public Function EngineChildIndices(nif As NifFile, tree As LinkedTree, node As INiObject) As List(Of Integer)
        Dim r As New List(Of Integer)
        Dim idx As Integer
        If node Is Nothing OrElse Not nif.GetBlockIndex(node, idx) OrElse tree.Slots(idx) Is Nothing Then Return r
        For Each c In tree.Slots(idx)
            If c >= 0 Then r.Add(c)
        Next
        Return r
    End Function

    ' ---------------------------------------------------------------------------------------------------------------------------------
    ' One Link per walk (rv-37): the scope of a walk
    ' ---------------------------------------------------------------------------------------------------------------------------------

    ''' <summary>The Links of the walks open on this thread, by NIF, with how many scopes of that NIF are open (nested entry points share
    ''' the outermost one's Link). A NIF is not edited while a walk over it runs (WM edits between walks, on its UI thread), so the Link
    ''' of the outermost scope is the NIF's for the whole walk; closing the outermost drops it (no cache outlives a walk).</summary>
    <ThreadStatic> Private _ambitos As Dictionary(Of NifFile, (Tree As LinkedTree, Depth As Integer))

    ''' <summary>The Link of <paramref name="nif"/> for this walk: the open <see cref="Ambito"/>'s (this thread), else the open
    ''' <see cref="AmbitoDeVariosHilos"/>'s (a pass whose walks run on several threads), else a new one (one per call).</summary>
    Public Function Arbol(nif As NifFile) As LinkedTree
        Dim a As (Tree As LinkedTree, Depth As Integer) = Nothing
        If _ambitos IsNot Nothing AndAlso _ambitos.TryGetValue(nif, a) Then Return a.Tree
        Dim c As (Tree As LinkedTree, Refs As Integer) = Nothing
        If _compartidos.TryGetValue(nif, c) Then Return c.Tree
#If DEBUG Then
        _gateSueltos.AddOrUpdate(GateIdDe(nif), 1, Function(k, v) v + 1)                         ' rev9-01: a Link outside every scope
        Dim quien = New Diagnostics.StackFrame(1).GetMethod()
        _gateSueltosDonde.AddOrUpdate($"{quien?.DeclaringType?.Name}.{quien?.Name}", 1, Function(k, v) v + 1)
#End If
        Return Link(nif)
    End Function

    ''' <summary>pre-S7 paso 9, rev9-01 (revisor implementacion_paso9_r1.md «Ronda 9»): the Links of the passes whose walks run on several
    ''' threads (the render's pose pass: Parallel.ForEach over the dirty meshes), by NIF, with how many such scopes hold each. A LinkedTree is
    ''' immutable once made, so one tree is read by every thread of the pass; the NIF is not edited while the pass runs (the editors edit
    ''' between frames, on the UI thread).</summary>
    Private ReadOnly _compartidos As New System.Collections.Concurrent.ConcurrentDictionary(Of NifFile, (Tree As LinkedTree, Refs As Integer))(ReferenceEqualityComparer.Instance)
    Private ReadOnly _compartidosCerrojo As New Object()

    ''' <summary>pre-S7 paso 9, rev9-01: opens ONE scope over <paramref name="nifs"/> that every thread sees (Using ... End Using): each NIF's
    ''' Link is made here, once, on the calling thread (or the enclosing scope's is kept), and read by <see cref="Arbol"/> on any thread until
    ''' the scope closes. For a pass whose walks run in parallel (one Link per NIF and pass, not one per thread or per walk).</summary>
    Public Function AmbitoDeVariosHilos(nifs As IEnumerable(Of NifFile)) As IDisposable
        Dim abiertos As New List(Of NifFile)
        SyncLock _compartidosCerrojo
            Try
                For Each nif In nifs.Where(Function(x) x IsNot Nothing).Distinct(ReferenceEqualityComparer.Instance).Cast(Of NifFile)()
                    Dim c As (Tree As LinkedTree, Refs As Integer) = Nothing
                    If _compartidos.TryGetValue(nif, c) Then
                        _compartidos(nif) = (c.Tree, c.Refs + 1)
                    Else
                        _compartidos(nif) = (Link(nif), 1)
#If DEBUG Then
                        _gateAmbitos.AddOrUpdate(GateIdDe(nif), 1, Function(k, v) v + 1)         ' rev9-01: the scope's one Link
#End If
                    End If
                    abiertos.Add(nif)
                Next
            Catch
                ' a NIF of the list that cannot be linked: the scope does not open, so nothing of it stays (the NIFs before it would keep
                ' this Link for good, stale at their first edit; ParityGate nif-link-law [ln-scope])
                Devolver(abiertos)
                Throw
            End Try
        End SyncLock
        Return New CierreDeVariosHilos(abiertos)
    End Function

    ''' <summary>One hold of a scope over several threads given back on each NIF of <paramref name="nifs"/>; the last one drops its Link.
    ''' Under _compartidosCerrojo.</summary>
    Private Sub Devolver(nifs As List(Of NifFile))
        For Each nif In nifs
            Dim c = _compartidos(nif)
            If c.Refs <= 1 Then
                Dim sacado As (Tree As LinkedTree, Refs As Integer) = Nothing
                _compartidos.TryRemove(nif, sacado)
            Else
                _compartidos(nif) = (c.Tree, c.Refs - 1)
            End If
        Next
    End Sub

    Private NotInheritable Class CierreDeVariosHilos
        Implements IDisposable
        Private ReadOnly _nifs As List(Of NifFile)
        Private _cerrado As Boolean
        Friend Sub New(nifs As List(Of NifFile))
            _nifs = nifs
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            If _cerrado Then Return
            _cerrado = True
            SyncLock _compartidosCerrojo
                Devolver(_nifs)
            End SyncLock
        End Sub
    End Class

#If DEBUG Then
    ''' <summary>DEBUG ONLY (ParityGate nif-link-law [ln-scope]): how many scopes over several threads hold <paramref name="nif"/> now.</summary>
    Friend Function GateAmbitosAbiertos(nif As NifFile) As Integer
        Dim c As (Tree As LinkedTree, Refs As Integer) = Nothing
        Return If(_compartidos.TryGetValue(nif, c), c.Refs, 0)
    End Function

    ''' <summary>rev9-01's check (DEBUG ONLY; CierreEnLoteNpcGate --mode bones reads it by reflection after each frame): the Links made by
    ''' the scopes that opened (one per NIF and scope, by construction) and the Links made by <see cref="Arbol"/> OUTSIDE every scope (a Link
    ''' per call: what rv-37 forbids on a walk), per NIF, since the last <see cref="GateTomarLinks"/>.
    ''' <para>pre-S7 paso 10 (order of the coordinator, 13-dic): a NIF is counted by its identity (<see cref="GateIdDe"/>), NEVER held: the counters
    ''' kept each NifFile as a strong key until GateTomarLinks, which only CierreEnLoteNpcGate --mode bones calls, so a Debug gate that walks the
    ''' corpus (ParityGate sse-editor-box, sse-bound-table: one scope per shape since paso 9) kept the whole corpus alive (measured: p9r and p10b,
    ''' a 6,28 GB plateau and then ~2 GB every 16 s, out\paso10\memoria_sse-bound-table_p9r.tsv). The counts do not change: one per NIF and
    ''' scope, the NIF alive or not when they are taken.</para></summary>
    Private ReadOnly _gateAmbitos As New System.Collections.Concurrent.ConcurrentDictionary(Of Long, Integer)()
    Private ReadOnly _gateSueltos As New System.Collections.Concurrent.ConcurrentDictionary(Of Long, Integer)()
    ''' <summary>The identity of each NIF the counters saw: a weak key (ConditionalWeakTable does not extend the NIF's life; its entry goes with
    ''' the NIF) to a number given once.</summary>
    Private ReadOnly _gateIds As New System.Runtime.CompilerServices.ConditionalWeakTable(Of NifFile, System.Runtime.CompilerServices.StrongBox(Of Long))()
    Private _gateUltimoId As Long

    ''' <summary>The counters' key of <paramref name="nif"/>: its number, given the first time and the same while the NIF lives.</summary>
    Private Function GateIdDe(nif As NifFile) As Long
        Return _gateIds.GetValue(nif, Function(k) New System.Runtime.CompilerServices.StrongBox(Of Long)(System.Threading.Interlocked.Increment(_gateUltimoId))).Value
    End Function
    Private ReadOnly _gateSueltosDonde As New System.Collections.Concurrent.ConcurrentDictionary(Of String, Integer)(StringComparer.Ordinal)

    ''' <summary>Where the Links outside every scope were made (Arbol's caller, with how many), since the last call; reset.</summary>
    Friend Function GateTomarSueltosDonde() As String
        Dim r = String.Join(", ", _gateSueltosDonde.OrderByDescending(Function(kv) kv.Value).Select(Function(kv) $"{kv.Key} {kv.Value}"))
        _gateSueltosDonde.Clear()
        Return r
    End Function

    ''' <summary>(NIFs with a scope's Link, the scopes' Links, NIFs with a Link outside every scope, those Links) since the last call; reset.</summary>
    Friend Function GateTomarLinks() As (NifsEnAmbito As Integer, LinksEnAmbito As Integer, NifsSueltos As Integer, LinksSueltos As Integer)
        Dim r = (_gateAmbitos.Count, _gateAmbitos.Values.Sum(), _gateSueltos.Count, _gateSueltos.Values.Sum())
        _gateAmbitos.Clear()
        _gateSueltos.Clear()
        Return r
    End Function
#End If

    ''' <summary>Opens the scope of one walk over <paramref name="nif"/> (Using ... End Using): every <see cref="Arbol"/> of that NIF on this
    ''' thread inside it reads ONE Link, made here (or the enclosing scope's).</summary>
    Public Function Ambito(nif As NifFile) As IDisposable
        If nif Is Nothing Then Return New CierreDeAmbito(Nothing)                                ' no NIF, no walk: nothing to close
        If _ambitos Is Nothing Then _ambitos = New Dictionary(Of NifFile, (Tree As LinkedTree, Depth As Integer))(ReferenceEqualityComparer.Instance)
        Dim a As (Tree As LinkedTree, Depth As Integer) = Nothing
        If _ambitos.TryGetValue(nif, a) Then
            _ambitos(nif) = (a.Tree, a.Depth + 1)
        Else
            ' rev9-01: a pass's scope over several threads (AmbitoDeVariosHilos) already holds this NIF's Link: this walk reads that one
            Dim c As (Tree As LinkedTree, Refs As Integer) = Nothing
            If _compartidos.TryGetValue(nif, c) Then
                _ambitos(nif) = (c.Tree, 1)
                Return New CierreDeAmbito(nif)
            End If
            _ambitos(nif) = (Link(nif), 1)
#If DEBUG Then
            _gateAmbitos.AddOrUpdate(GateIdDe(nif), 1, Function(k, v) v + 1)                     ' rev9-01: the scope's one Link
#End If
        End If
        Return New CierreDeAmbito(nif)
    End Function

    Private NotInheritable Class CierreDeAmbito
        Implements IDisposable
        Private ReadOnly _nif As NifFile
        Private _cerrado As Boolean
        Friend Sub New(nif As NifFile)
            _nif = nif
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            If _cerrado OrElse _nif Is Nothing Then Return
            _cerrado = True
            Dim a = _ambitos(_nif)
            If a.Depth <= 1 Then _ambitos.Remove(_nif) Else _ambitos(_nif) = (a.Tree, a.Depth - 1)
        End Sub
    End Class

    ''' <summary>The slot of <paramref name="child"/> in its engine parent (−1 without a parent): the one a writer that edits the parent's
    ''' array writes (SSE keeps it in the child, <c>[c+0x38]</c>; FO4 finds the first equal slot - the same slot, emu_link).</summary>
    Public Function RanuraDelHijo(nif As NifFile, tree As LinkedTree, child As INiObject) As Integer
        Dim idx As Integer
        If child Is Nothing OrElse Not nif.GetBlockIndex(child, idx) Then Return -1
        Return If(tree.Parent(idx) < 0, -1, tree.SlotOf(idx))
    End Function

    ''' <summary>P8-b (§2.5 F1-6, rv-69 / rv-70): the engine's link WRITTEN in the file, so that each block has one parent in the file too. In
    ''' every NiNode, each slot <see cref="Link"/> leaves null whose reference in the file points to a block is written NPOS (the former parent
    ''' loses that link; the same parent listing a child twice keeps the later); a reference out of range is written NPOS (else NiflySharp's
    ''' SortGraph drops it: GetBlock null and not NPOS enters none of its lists); <c>NiSwitchNode.Index</c> := the effective
    ''' <see cref="LinkedTree.SwitchIndex"/> (−1 -&gt; <c>&amp;HFFFFFFFF</c>). Called by the common save (F1-6, paso 14a).</summary>
    Public Sub EscribirEnlaceDelMotor(nif As NifFile)
        Dim t = Link(nif)
        Dim n = nif.Blocks.Count
        For b = 0 To n - 1
            Dim node = TryCast(nif.Blocks(b), NiNode)
            If node Is Nothing OrElse node.Children Is Nothing OrElse t.Slots(b) Is Nothing Then Continue For
            Dim refs = node.Children.Indices.ToArray()
            For i = 0 To refs.Length - 1
                If t.Slots(b)(i) = -1 AndAlso refs(i) <> NiRef.NPOS Then node.Children.SetBlockRef(i, NiRef.NPOS)
            Next
            Dim sw = TryCast(node, NiSwitchNode)
            If sw IsNot Nothing Then sw.Index = If(t.SwitchIndex(b) < 0, &HFFFFFFFFUI, CUInt(t.SwitchIndex(b)))
        Next
    End Sub

End Module

''' <summary>The engine's tree of a NIF (<see cref="NifLinkLaw.Link"/>), by block index.</summary>
Public NotInheritable Class LinkedTree
    ''' <summary>The engine parent of each block (−1 none).</summary>
    Public ReadOnly Parent As Integer()
    ''' <summary>Each NiNode's slots (−1 = null), Nothing for a block that is not a NiNode.</summary>
    Public ReadOnly Slots As Integer()()
    ''' <summary>Each NiNode's size (the array's count after the link; 0 for a block that is not a NiNode).</summary>
    Public ReadOnly Size As Integer()
    ''' <summary>Each NiSwitchNode's effective index (the file's as int32, −1 if the link reset it); 0 for any other block.</summary>
    Public ReadOnly SwitchIndex As Integer()
    ''' <summary>Each block's slot in its engine parent (−1 none).</summary>
    Public ReadOnly SlotOf As Integer()

    Friend Sub New(n As Integer)
        Parent = Enumerable.Repeat(-1, n).ToArray()
        Slots = New Integer(n - 1)() {}
        Size = New Integer(n - 1) {}
        SwitchIndex = New Integer(n - 1) {}
        SlotOf = Enumerable.Repeat(-1, n).ToArray()
    End Sub
End Class

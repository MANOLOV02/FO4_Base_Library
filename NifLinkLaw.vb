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
''' <para>One pass over the children of every NiNode, with the index of the blocks (<see cref="LinkedTree.IndexOf"/>: an object's index without
''' walking the list, propuesta_rendimiento_nif.md D1). The walks read it from the NIF's scope (<see cref="Arbol"/>, NifStaticState: made once per
''' operation - a load, a frame, a query - and dropped when it closes: no data outlives it, so an edit needs no signal), never one per step. A reference −1 or out of
''' <c>Blocks.Count</c> is a null slot (the engine does not check the range, SSE <c>0x140EE53D0</c>: an index out of it is a broken file).</para>
''' Gate: ParityGate <c>nif-link-law</c> (re_dospadres §1.6 item 3, the 7 checks) against the exe's link of the fixed graphs
''' (<c>C:\RE-Tooling\docs\pre_s7_s7\oraculos\exportar_ec.py</c> exp_link -&gt; <c>ln_link.tsv</c> in the oracles' folder (ParityGate OraculosPreS7: C:\RE-Tooling\docs\pre_s7_s7\oraculos\tsv)). Mutant (Debug):
''' <c>ln-first-parent</c> (the parent is the first by index, today's law of the app).</summary>
Public Module NifLinkLaw

    ''' <summary>The writer of <see cref="Link"/>: re_dospadres §1.1 (<c>emu_link.link_law</c>), each step with its addresses.</summary>
    Public Function Link(nif As NifFile) As LinkedTree
        Return Link(nif, Nothing)
    End Function

    ''' <summary><see cref="Link"/> into the storage of <paramref name="reusar"/> when it is of a tree of the same number of blocks (propuesta_rendimiento_nif,
    ''' revisor ambito_contra_sede r1: reuse MEMORY, never DATA - every array and the index are written again here, nothing of the tree before is read).</summary>
    Friend Function Link(nif As NifFile, reusar As LinkedTree) As LinkedTree
        Dim n = nif.Blocks.Count
        Dim t = If(reusar IsNot Nothing AndAlso reusar.Parent.Length = n, reusar.Rehecho(nif.Blocks), New LinkedTree(n, nif.Blocks))
        For b = 0 To n - 1
            Dim node = TryCast(nif.Blocks(b), NiNode)
            If node Is Nothing OrElse node.Children Is Nothing Then t.Slots(b) = Nothing : Continue For
            Dim k = node.Children.Count
            ' SetSize(k): k null slots, size 0 (a reused array of the same length, written whole)
            Dim refs = If(t.Slots(b) IsNot Nothing AndAlso t.Slots(b).Length = k, t.Slots(b), New Integer(k - 1) {})
            Array.Fill(refs, -1)
            t.Slots(b) = refs
            t.Size(b) = 0
            Dim sw = TryCast(node, NiSwitchNode)
            ' NiSwitchNode's index, read as int32 by LoadBinary (SSE 0x140EED3C0 [+0x12C], FO4 0x1416CB720 [+0x144]): the file's uint
            If sw IsNot Nothing Then t.SwitchIndex(b) = BitConverter.ToInt32(BitConverter.GetBytes(sw.Index), 0)
            For i = 0 To k - 1
                Dim c = node.Children.GetBlockRef(i)                   ' the file's reference i (Children.Indices, in order)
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
        If obj Is Nothing OrElse Not tree.IndexOf(obj, idx) Then Return Nothing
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
        If node Is Nothing OrElse Not tree.IndexOf(node, idx) OrElse tree.Slots(idx) Is Nothing Then Return r
        For Each c In tree.Slots(idx)
            If c >= 0 Then r.Add(TryCast(nif.Blocks(c), NiObject))
        Next
        Return r
    End Function

    ''' <summary><see cref="EngineChildren"/> by block index (the walks that read indices).</summary>
    Public Function EngineChildIndices(nif As NifFile, tree As LinkedTree, node As INiObject) As List(Of Integer)
        Dim r As New List(Of Integer)
        Dim idx As Integer
        If node Is Nothing OrElse Not tree.IndexOf(node, idx) OrElse tree.Slots(idx) Is Nothing Then Return r
        For Each c In tree.Slots(idx)
            If c >= 0 Then r.Add(c)
        Next
        Return r
    End Function

    ''' <summary>The engine's tree of <paramref name="nif"/> for this walk: its scope's (NifStaticState.De - the one the open scope took, made once per scope;
    ''' outside a scope, one for the call, counted in Debug). A walk never makes a Link of its own.</summary>
    Public Function Arbol(nif As NifFile) As LinkedTree
        Return NifStaticState.De(nif).Tree
    End Function

    ''' <summary>The slot of <paramref name="child"/> in its engine parent (−1 without a parent): the one a writer that edits the parent's
    ''' array writes (SSE keeps it in the child, <c>[c+0x38]</c>; FO4 finds the first equal slot - the same slot, emu_link).</summary>
    Public Function RanuraDelHijo(nif As NifFile, tree As LinkedTree, child As INiObject) As Integer
        Dim idx As Integer
        If child Is Nothing OrElse Not tree.IndexOf(child, idx) Then Return -1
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

    ''' <summary>The index of each block of the NIF the tree was made from, by reference (the blocks' own equality: NiflySharp's blocks do not
    ''' override Equals), so that a walk finds an object's index without NifFile.GetBlockIndex's walk of the list (Blocks.IndexOf).</summary>
    Private ReadOnly _indice As Dictionary(Of INiObject, Integer)

    ''' <summary>The index of <paramref name="obj"/> among the NIF's blocks when the tree was made (False: not a block of it) - NifFile.GetBlockIndex's
    ''' answer, from the index.</summary>
    Public Function IndexOf(obj As INiObject, ByRef idx As Integer) As Boolean
        If obj IsNot Nothing AndAlso _indice.TryGetValue(obj, idx) Then Return True
        idx = -1                                                                                ' GetBlockIndex's -1
        Return False
    End Function

    Friend Sub New(n As Integer, blocks As IList(Of INiObject))
        _indice = New Dictionary(Of INiObject, Integer)(n, ReferenceEqualityComparer.Instance)
        For i = 0 To n - 1
            If blocks(i) IsNot Nothing AndAlso Not _indice.ContainsKey(blocks(i)) Then _indice(blocks(i)) = i     ' the first, as IndexOf
        Next
        Parent = Enumerable.Repeat(-1, n).ToArray()
        Slots = New Integer(n - 1)() {}
        Size = New Integer(n - 1) {}
        SwitchIndex = New Integer(n - 1) {}
        SlotOf = Enumerable.Repeat(-1, n).ToArray()
    End Sub

    ''' <summary>This storage written as a new tree's before NifLinkLaw.Link fills it: the index of <paramref name="blocks"/> again, every parent and slot -1,
    ''' every size and switch index 0, the slots of a block that is not a node Nothing (the node's are written by Link). Nothing of the tree before stays.</summary>
    Friend Function Rehecho(blocks As IList(Of INiObject)) As LinkedTree
        Dim n = Parent.Length
        _indice.Clear()
        For i = 0 To n - 1
            If blocks(i) IsNot Nothing AndAlso Not _indice.ContainsKey(blocks(i)) Then _indice(blocks(i)) = i
        Next
        Array.Fill(Parent, -1)
        Array.Fill(SlotOf, -1)
        Array.Clear(Size)
        Array.Clear(SwitchIndex)
        Return Me
    End Function
End Class

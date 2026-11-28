''' <summary>S5 F2.3 (BSOrderedNode, P-3 / D-S5-4 "as the game", both games): THE ALPHA LIST'S DRAW - the sorted passes and the pool of
''' ordered groups, interleaved by their keys. One law, two exes, transcribed from impl\out\s5f2\re\ (sse_ordered_group_key.txt,
''' fo4_alpha_groups_142221940.txt, fo4_ordered_onvisible_142245050.txt, fo4_slot43_1421D67E0.txt) and the reads of this module's
''' citations:
''' <list type="bullet">
''' <item>The pool: one group per BSOrderedNode, created in the order the game meets them (Skyrim SE: the ordered lists 0..[proc+0x301F0]
''' registered after the array, 0x140FEE2B6..3AA, a group per list holding geometry, 0x141561650; Fallout 4: the node's OnVisible,
''' 0x142245050 -&gt; slot 43 0x1421D67E0 -&gt; 0x142221540), its key the alpha key of the node's world-bound centre
''' (EngineWorldBound.AlphaSortKey; SSE 0x141561707..74C, FO4 0x142221681..6AD; the radius only with [acc+0x51], which the world
''' accumulator never sets).</item>
''' <item>Before the draw, the pool sorted by the CRT's qsort (UcrtQsort) with the comparator (int)(a.key - b.key) (GroupKeyCompare;
''' FO4 0x142221800 -&gt; 0x142222810 from 0x1421D7193, SSE 0x1415606F0 -&gt; 0x141561B60 from 0x14151FC33): ascending, the top of the pool
''' (its last element) the one drawn first.</item>
''' <item>The draw (Interleave): the passes in their sorted order (descending, stable), and at each step the top group drawn whole when its
''' key beats the head pass's, else the pass - each exe with its own compares, NaN included (SSE 0x1415618B0 under 0x14151FC85..FCC6, FO4
''' 0x142221940 under 0x1421D71DF..D721F).</item>
''' </list></summary>
Friend Module EngineAlphaList

    ''' <summary>-FLT_MAX (SSE [0x1417F4248], FO4 [0x14246849C]: 0xFF7FFFFF): the merge's floor.</summary>
    Friend ReadOnly FloorKey As Single = BitConverter.Int32BitsToSingle(&HFF7FFFFF)

    ''' <summary>-0.001 (SSE [0x1417EAB78], FO4 [0x142470E50]: 0xBA83126F): added to the threshold the inner draw receives
    ''' (SSE 0x1415618FD, FO4 0x142221981).</summary>
    Friend ReadOnly ThresholdStep As Single = BitConverter.Int32BitsToSingle(&HBA83126F)

    ''' <summary>Fallout 4's pool capacity: 0x1FF entries (0x1422215AB..15D1): with the pool full the next open reuses entry 0x1FE, its
    ''' lists cleared (0x1422215F4..1667), and the count stays.</summary>
    Friend Const Fo4PoolCapacity As Integer = &H1FF

    ''' <summary>cvttss2si r32 (Intel SDM vol. 2A, CVTTSS2SI): truncation toward zero; NaN or a value outside the int32 range gives the
    ''' integer indefinite 0x80000000.</summary>
    Friend Function Cvttss2si(x As Single) As Integer
        If Single.IsNaN(x) OrElse x >= 2147483648.0F OrElse x < -2147483648.0F Then Return Integer.MinValue
        Return CInt(MathF.Truncate(x))
    End Function

    ''' <summary>The pool's qsort comparator, one law in both exes: movss xmm0, [a+key]; subss xmm0, [b+key]; cvttss2si eax, xmm0 (FO4
    ''' 0x142222810, key at +0x18; SSE 0x141561B60, key at +0x20). Keys closer than 1 compare equal.</summary>
    Friend Function GroupKeyCompare(a As Single, b As Single) As Integer
        Dim d As Single = a - b
#If DEBUG Then
        ' ParityGate ordered-group-key [og-compare] / [og-qsort] directed mutant: the float's sign, not the truncation.
        If Fo4GBufferConstants.GateMutantOn("og-compare-sign") Then Return If(d > 0.0F, 1, If(d < 0.0F, -1, 0))   ' NaN: 0 (Math.Sign throws on it)
#End If
        Return Cvttss2si(d)
    End Function

    ''' <summary>Fallout 4's pool after the cull (0x142221540 opens, 0x142221720 closes): <paramref name="visits"/> = the outermost
    ''' BSOrderedNodes in the order their OnVisible runs, <paramref name="alphaPasses"/> = how many alpha passes each one's group receives.
    ''' Each open takes the next entry - the count + 1 while below Fo4PoolCapacity, else the last entry again, its lists cleared
    ''' (0x1422215AB..1667) -, and each close drops the entry when no alpha pass entered (0x142221771..789: 0x142202230 = [g+0x1c] &gt; 0, in
    ''' the world's mode [0x143E6245C] = 0). The pool from the bottom.</summary>
    Friend Function Fo4Pool(Of T)(visits As IEnumerable(Of T), alphaPasses As Func(Of T, Integer)) As List(Of T)
        Dim slots(Fo4PoolCapacity - 1) As T
        Dim count = 0
        Dim capacidad = Fo4PoolCapacity
#If DEBUG Then
        ' ParityGate ordered-group-key [og-pool-fo4] directed mutant: a pool without the capacity.
        If Fo4GBufferConstants.GateMutantOn("og-fo4-pool-unbounded") Then
            Dim todos = visits.Where(Function(g) alphaPasses(g) > 0).ToList()
            Return todos
        End If
#End If
        For Each g In visits
            If count < capacidad Then count += 1
            slots(count - 1) = g
            If alphaPasses(g) <= 0 Then count -= 1
        Next
        Dim r As New List(Of T)(count)
        For k = 0 To count - 1
            r.Add(slots(k))
        Next
        Return r
    End Function

    ''' <summary>The pool sorted as the game sorts it before the draw (UcrtQsort with GroupKeyCompare over <paramref name="keyOf"/>).</summary>
    Friend Sub SortPool(Of T)(pool As IList(Of T), keyOf As Func(Of T, Single))
        UcrtQsort.Sort(pool, Function(a, b) GroupKeyCompare(keyOf(a), keyOf(b)))
    End Sub

    ''' <summary>One step of the alpha list's draw: a pass (its index in the sorted pass list) or a group (its index in the sorted pool).</summary>
    Friend Structure AlphaStep
        Public IsGroup As Boolean
        Public Index As Integer
    End Structure

    ''' <summary>THE DRAW ORDER of the alpha list: <paramref name="passKeys"/> = each pass's key as the merge reads it, in the sorted order
    ''' (MergeKey); <paramref name="poolKeys"/> = the pool's keys after SortPool (index 0 the bottom, the last the top). Every pass and every
    ''' group the game draws, in the game's order; what the game does not reach (a NaN or -infinity key stops the draw) is left out.</summary>
    Friend Function Interleave(isSse As Boolean, passKeys As IReadOnlyList(Of Single), poolKeys As IReadOnlyList(Of Single)) As List(Of AlphaStep)
#If DEBUG Then
        ' ShadowGate --draw-order [alpha-cut subject]'s directed mutant (rev-L6-4 of the S5 closing): a key the draw does not reach read as 0
        If Fo4GBufferConstants.GateMutantOn("alpha-list-no-cut") Then
            passKeys = passKeys.Select(Function(k) If(Single.IsNaN(k) OrElse k <= FloorKey, 0.0F, k)).ToList()
        End If
#End If
        Dim st As New DrawState With {.PassKeys = passKeys, .PoolKeys = poolKeys, .Count = poolKeys.Count, .Out = New List(Of AlphaStep)}
        If isSse Then
            ' Skyrim SE 0x14151FC8A..FCC6: the floor -FLT_MAX (xmm6) as the inner draw's threshold argument, the loop while the max key is above it
            Dim m = SseMaxKey(st)
            While m > FloorKey
                SseInner(st, FloorKey)
                m = SseMaxKey(st)
            End While
        Else
            ' 0x1421D71DF..D721F: the max key as the threshold argument, the loop while it is above -FLT_MAX
            Dim m = Fo4MaxKey(st)
            While m > FloorKey
                Fo4Inner(st, m)
                m = Fo4MaxKey(st)
            End While
        End If
        Return st.Out
    End Function

    ''' <summary>The draw's state: the pass list's head (Head; past the end = empty) and the pool's count (its top = Count - 1).</summary>
    Private NotInheritable Class DrawState
        Public PassKeys As IReadOnlyList(Of Single)
        Public PoolKeys As IReadOnlyList(Of Single)
        Public Head As Integer
        Public Count As Integer
        Public Out As List(Of AlphaStep)
        Public ReadOnly Property HasHead As Boolean
            Get
                Return Head < PassKeys.Count
            End Get
        End Property
    End Class

    ''' <summary>SSE 0x1415617F0 (flag 0 in xmm2): the head pass's key, against the top group's with MAXSS (dest the group); no pass: the
    ''' top group's key, or -FLT_MAX with no group.</summary>
    Private Function SseMaxKey(st As DrawState) As Single
        If st.HasHead Then
            Dim pk = st.PassKeys(st.Head)
            If st.Count = 0 Then Return pk
            Return SseD3dx9.MaxPs(st.PoolKeys(st.Count - 1), pk)
        End If
        If st.Count <> 0 Then Return st.PoolKeys(st.Count - 1)
        Return FloorKey
    End Function

    ''' <summary>FO4 0x142221890: the same (the head pass's key, MAXSS against the top group, the top group alone, -FLT_MAX).</summary>
    Private Function Fo4MaxKey(st As DrawState) As Single
        If Not st.HasHead Then
            If st.Count <> 0 Then Return st.PoolKeys(st.Count - 1)
            Return FloorKey
        End If
        Dim pk = st.PassKeys(st.Head)
        If st.Count <> 0 Then Return SseD3dx9.MaxPs(st.PoolKeys(st.Count - 1), pk)
        Return pk
    End Function

    ''' <summary>SSE 0x1415618B0 (xmm7 = <paramref name="thresholdArg"/> + -0.001): at each step the top group is drawn when the head pass's
    ''' key is below its key or unordered with it (comiss xmm6, [g+0x20]; jb, 0x1415619BC..19C2) or there is no pass, and only when the
    ''' threshold is not above its key (comiss xmm7, [g+0x20]; ja, 0x1415619D5..19DB); a pass is drawn when its key is not below the
    ''' threshold nor unordered with it (comiss xmm6, xmm7; jb, 0x141561A15..1A18); the loop ends when a step draws nothing
    ''' (sil, 0x141561934..1944).</summary>
    Private Sub SseInner(st As DrawState, thresholdArg As Single)
        Dim thr As Single = thresholdArg + ThresholdStep
        Dim pk As Single = 0.0F                      ' xorps xmm6, xmm6 (0x1415618F7): kept when the list has no pass
        Dim progreso = True                          ' sil = 1 (0x1415618FA)
        Do
            If Not st.HasHead AndAlso st.Count = 0 Then Exit Do      ' 0x141561921..92E
            If Not progreso Then Exit Do                             ' 0x141561934..937
            progreso = False
            Dim hayPase = st.HasHead
            If hayPase Then pk = st.PassKeys(st.Head)
            Dim alPase = False
            If st.Count <> 0 Then
                Do
                    Dim gk = st.PoolKeys(st.Count - 1)
                    Dim alPaseSi = Not (pk < gk OrElse Single.IsNaN(pk) OrElse Single.IsNaN(gk)) AndAlso hayPase
#If DEBUG Then
                    ' ParityGate ordered-group-key [og-merge] directed mutant: on equal keys the group before the pass.
                    If Fo4GBufferConstants.GateMutantOn("og-merge-group-on-tie") Then alPaseSi = Not (pk <= gk OrElse Single.IsNaN(pk) OrElse Single.IsNaN(gk)) AndAlso hayPase
#End If
                    If alPaseSi Then alPase = True : Exit Do
                    If thr > gk Then Exit Do                         ' ja 0x141561A0C
                    st.Out.Add(New AlphaStep With {.IsGroup = True, .Index = st.Count - 1})
                    st.Count -= 1
                Loop While st.Count <> 0
            End If
            If Not alPase AndAlso Not hayPase Then Continue Do       ' 0x141561A0C..A0F -> 0x141561921
            If pk < thr OrElse Single.IsNaN(pk) OrElse Single.IsNaN(thr) Then Continue Do   ' jb 0x141561921
            st.Out.Add(New AlphaStep With {.IsGroup = False, .Index = st.Head})
            st.Head += 1
            progreso = True
        Loop
    End Sub

    ''' <summary>FO4 0x142221940 (xmm7 = <paramref name="thresholdArg"/> + -0.001): at each step the top group is drawn when its key is
    ''' above the head pass's (comiss [g+0x18], xmm6; ja, 0x142221A4E..A57) or there is no pass, and only when its key is not below the
    ''' threshold nor unordered with it (comiss [g+0x18], xmm7; jb, 0x142221A62..A65); a pass when its key is not below the threshold nor
    ''' unordered with it (comiss xmm6, xmm7; jb, 0x142221C55..C58); the loop ends when a step draws nothing (r12b, 0x1422219C2..9D2).</summary>
    Private Sub Fo4Inner(st As DrawState, thresholdArg As Single)
        Dim thr As Single = thresholdArg + ThresholdStep
        Dim pk As Single = 0.0F                      ' xorps xmm6, xmm6 (0x14222196B)
        Dim progreso = True                          ' r12b = 1 (0x142221989)
        Do
            If Not st.HasHead AndAlso st.Count = 0 Then Exit Do      ' 0x1422219B0..9BC
            If Not progreso Then Exit Do                             ' 0x1422219C2..9C5
            progreso = False
            Dim hayPase = st.HasHead
            If hayPase Then pk = st.PassKeys(st.Head)
            Dim alPase = False
            If st.Count <> 0 Then
                Do
                    Dim gk = st.PoolKeys(st.Count - 1)
                    Dim alPaseSi = Not (gk > pk) AndAlso hayPase
#If DEBUG Then
                    If Fo4GBufferConstants.GateMutantOn("og-merge-group-on-tie") Then alPaseSi = Not (gk >= pk) AndAlso hayPase
#End If
                    If alPaseSi Then alPase = True : Exit Do
                    If gk < thr OrElse Single.IsNaN(gk) OrElse Single.IsNaN(thr) Then Exit Do   ' jb 0x142221C28
                    st.Out.Add(New AlphaStep With {.IsGroup = True, .Index = st.Count - 1})
                    st.Count -= 1
                Loop While st.Count <> 0
            End If
            If Not alPase AndAlso Not hayPase Then Continue Do       ' 0x142221C39..C3C -> 0x1422219B0
            If pk < thr OrElse Single.IsNaN(pk) OrElse Single.IsNaN(thr) Then Continue Do   ' jb 0x1422219B0
            st.Out.Add(New AlphaStep With {.IsGroup = False, .Index = st.Head})
            st.Head += 1
            progreso = True
        Loop
    End Sub

    ''' <summary>The key a pass is read with by the draw (SSE 0x141561957..19B, FO4 0x1422219E4..A25; and the max key 0x1415617F0 /
    ''' 0x142221890): the alpha key minus the flag [acc+0x51] times the world radius - the world accumulator's flag is 0 (EngineWorldBound.
    ''' AlphaSortKey), so 0 x radius: the key itself, NaN when the radius is infinite or NaN.</summary>
    Friend Function MergeKey(sortKey As Single, worldRadius As Single) As Single
        Dim flag As Single = 0.0F
        Return sortKey - flag * worldRadius
    End Function

End Module

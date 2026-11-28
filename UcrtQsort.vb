''' <summary>THE CRT'S qsort, transcribed: the function both games sort their alpha group pool with before the alpha list's draw - the
''' import api-ms-win-crt-utility-l1-1-0.dll!qsort (the Universal CRT, ucrtbase.dll): Fallout4.exe IAT 0x1424416D0, called by
''' 0x142221800 (jmp at 0x14222181A, from 0x1421D7193); SkyrimSE.exe IAT 0x1417C9268, called by 0x1415606F0 (jmp at 0x14156070A, from
''' 0x14151FC33). Source: Windows SDK 10.0.26100.0 ucrt\stdlib\qsort.cpp (10.0.22621.0 the same algorithm: it lacks only the Arm64EC entry
''' and the CFG check), the non-context qsort:
''' <list type="bullet">
''' <item>fewer than 2 elements: nothing;</item>
''' <item>a sub-array of at most CUTOFF = 8 elements: shortsort - while hi &gt; lo, the maximum of lo..hi (a later element replaces it only
''' when comp(p, max) &gt; 0) swapped with hi, hi one back;</item>
''' <item>else the median of the first, middle (lo + (size / 2)) and last, sorted by three compares and swaps; the partition with its doubled
''' loops (loguy up while comp(loguy, mid) &lt;= 0, stopping at mid then past it to hi; higuy down while higuy &gt; mid and comp(higuy, mid)
''' &gt; 0), a swap that follows the partition element (mid = loguy when mid = higuy); the run equal to the partition element skipped
''' (higuy down while comp(higuy, mid) = 0, first above mid then above lo); the smaller side sorted first, the larger pushed on a stack of
''' STKSIZ = 8 * sizeof(void*) - 2 = 62 entries (x64), popped when a side is done.</item>
''' </list>
''' Not stable: the order it leaves equal elements in is the one this walk leaves. ParityGate ordered-group-key holds it against the
''' ucrtbase.dll the machine runs (the oracle: the real qsort by P/Invoke).</summary>
Friend Module UcrtQsort

    ''' <summary>CUTOFF (qsort.cpp): a sub-array of this many elements or fewer goes to shortsort.</summary>
    Private Const Cutoff As Integer = 8

    ''' <summary>STKSIZ (qsort.cpp) on x64: 8 * sizeof(void*) - 2.</summary>
    Private Const StackSize As Integer = 8 * 8 - 2

    ''' <summary>qsort(base, num, width, comp) over <paramref name="a"/> in place; <paramref name="comp"/> = the caller's comparator, called
    ''' with the same arguments in the same order as the CRT calls it.</summary>
    Friend Sub Sort(Of T)(a As IList(Of T), comp As Func(Of T, T, Integer))
        Dim num = a.Count
        If num < 2 Then Return
#If DEBUG Then
        ' ParityGate ordered-group-key [og-qsort] directed mutant: a stable sort (insertion) in place of the CRT's.
        If Fo4GBufferConstants.GateMutantOn("og-qsort-stable") Then
            For i = 1 To num - 1
                Dim x = a(i)
                Dim j = i - 1
                While j >= 0 AndAlso comp(a(j), x) > 0
                    a(j + 1) = a(j) : j -= 1
                End While
                a(j + 1) = x
            Next
            Return
        End If
#End If
        Dim lostk(StackSize - 1) As Integer
        Dim histk(StackSize - 1) As Integer
        Dim stkptr = 0
        Dim lo = 0
        Dim hi = num - 1
        Do
            ' recurse:
            Dim size = hi - lo + 1
            If size <= Cutoff Then
                ShortSort(a, lo, hi, comp)
            Else
                Dim mid = lo + (size \ 2)
                If comp(a(lo), a(mid)) > 0 Then Swap(a, lo, mid)
                If comp(a(lo), a(hi)) > 0 Then Swap(a, lo, hi)
                If comp(a(mid), a(hi)) > 0 Then Swap(a, mid, hi)
                Dim loguy = lo
                Dim higuy = hi
                Do
                    If mid > loguy Then
                        Do
                            loguy += 1
                        Loop While loguy < mid AndAlso comp(a(loguy), a(mid)) <= 0
                    End If
                    If mid <= loguy Then
                        Do
                            loguy += 1
                        Loop While loguy <= hi AndAlso comp(a(loguy), a(mid)) <= 0
                    End If
                    Do
                        higuy -= 1
                    Loop While higuy > mid AndAlso comp(a(higuy), a(mid)) > 0
                    If higuy < loguy Then Exit Do
                    Swap(a, loguy, higuy)
                    If mid = higuy Then mid = loguy
                Loop
                higuy += 1
                If mid < higuy Then
                    Do
                        higuy -= 1
                    Loop While higuy > mid AndAlso comp(a(higuy), a(mid)) = 0
                End If
                If mid >= higuy Then
                    Do
                        higuy -= 1
                    Loop While higuy > lo AndAlso comp(a(higuy), a(mid)) = 0
                End If
                If higuy - lo >= hi - loguy Then
                    If lo < higuy Then
                        lostk(stkptr) = lo : histk(stkptr) = higuy : stkptr += 1
                    End If
                    If loguy < hi Then
                        lo = loguy
                        Continue Do
                    End If
                Else
                    If loguy < hi Then
                        lostk(stkptr) = loguy : histk(stkptr) = hi : stkptr += 1
                    End If
                    If lo < higuy Then
                        hi = higuy
                        Continue Do
                    End If
                End If
            End If
            stkptr -= 1
            If stkptr < 0 Then Return
            lo = lostk(stkptr)
            hi = histk(stkptr)
        Loop
    End Sub

    ''' <summary>shortsort (qsort.cpp): the selection of the maximum into the end, lo..hi inclusive.</summary>
    Private Sub ShortSort(Of T)(a As IList(Of T), lo As Integer, hi As Integer, comp As Func(Of T, T, Integer))
        While hi > lo
            Dim max = lo
            For p = lo + 1 To hi
                If comp(a(p), a(max)) > 0 Then max = p
            Next
            Swap(a, max, hi)
            hi -= 1
        End While
    End Sub

    ''' <summary>swap (qsort.cpp): nothing when both are the same element.</summary>
    Private Sub Swap(Of T)(a As IList(Of T), i As Integer, j As Integer)
        If i = j Then Return
        Dim tmp = a(i)
        a(i) = a(j)
        a(j) = tmp
    End Sub

End Module

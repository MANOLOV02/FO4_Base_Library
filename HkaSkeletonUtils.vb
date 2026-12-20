Option Strict On
Option Explicit On

Imports System.Runtime.Intrinsics
Imports System.Runtime.Intrinsics.X86

''' <summary>pre-S7 paso 12g (ronda 12-2 del revisor, rev12-08): <c>hkaSkeletonUtils::transformLocalPoseToModelPose</c>, ONE seat for the two
''' binaries that compile it the same: the game, FO4 <c>0x1414920E0</c> (the physics, <c>Havok.Motor.Descomposicion.PoseDeModelo</c>, from
''' FO4 <c>0x141491BA0</c>), and the Creation Kit, CK <c>0x141E70430</c> (the cloth of model A of the bake, <see cref="CkTelaDelModeloA"/>,
''' from CK <c>0x141E6FEF0</c>): the revisor's diff of the two listings gives the same 98 instructions in the same order, and the same constants (the
''' root FO4 <c>.data 0x142F3DFB0</c> = CK <c>.data 0x143C3C9B0</c>, the 0,5 FO4 <c>.data 0x142F3C650</c> = CK <c>.data 0x143C3B400</c>).
''' Measured: the physics' former transcription gave the CK's bits in the 2.014 skeletons / 43.857 bones of <c>ck_tela_modelo.tsv.gz</c>
''' (out\paso12g\rev12_08\posemodelo_fisica_vs_ck.txt, 0 different). Every lane operation is one instruction, written with the SSE intrinsic that
''' IS that instruction; the CK address at the end of each line. Gates: ParityGate engine-compositor [ec-tela-modelo] (the CK's bits) and
''' [ec-tela-escena] (the propagation of Nothing); directed mutants (Debug) ec-tela-modelo-orden-t and ec-tela-sin-propagar.</summary>
Public Module HkaSkeletonUtils

    ''' <summary>CK <c>.data 0x143C3B400</c> = FO4 <c>.data 0x142F3C650</c>: 0,5 in the four lanes (data of the image, read by CK
    ''' <c>0x141E704D3</c>).</summary>
    Private ReadOnly K143C3B400 As Vector128(Of Single) = Vector128.Create(&H3F000000UI, &H3F000000UI, &H3F000000UI, &H3F000000UI).AsSingle()
    ''' <summary>CK <c>.data 0x143C3C9B0</c> = FO4 <c>.data 0x142F3DFB0</c>: the root (T 0, R (0, 0, 0, 1), S (1, 1, 1, 0); data of the image with
    ''' no writer, re_cloth_12e.md §3).</summary>
    Private ReadOnly RaizT As Vector128(Of Single) = Vector128.Create(0UI, 0UI, 0UI, 0UI).AsSingle()
    Private ReadOnly RaizR As Vector128(Of Single) = Vector128.Create(0UI, 0UI, 0UI, &H3F800000UI).AsSingle()
    Private ReadOnly RaizS As Vector128(Of Single) = Vector128.Create(&H3F800000UI, &H3F800000UI, &H3F800000UI, 0UI).AsSingle()

    ''' <summary>One step of the loop (CK <c>0x141E7047D..568</c>): the model transform of a bone from its parent's model transform
    ''' <paramref name="padre"/> and its local <paramref name="local"/> (12 floats each, T xyzw, R xyzw, S xyzw). For a caller with its own
    ''' conduct where the loop reads memory it does not define (the physics' envelope, Descomposicion.PoseDeModelo).</summary>
    Public Function PasoDeModelo(padre As Single(), local As Single()) As Single()
        Dim sT, sR, sS As Vector128(Of Single)
        Componer(Vector128.Create(padre(0), padre(1), padre(2), padre(3)), Vector128.Create(padre(4), padre(5), padre(6), padre(7)),
                 Vector128.Create(padre(8), padre(9), padre(10), padre(11)),
                 Vector128.Create(local(0), local(1), local(2), local(3)), Vector128.Create(local(4), local(5), local(6), local(7)),
                 Vector128.Create(local(8), local(9), local(10), local(11)), sT, sR, sS)
        Dim o(11) As Single
        sT.CopyTo(o, 0) : sR.CopyTo(o, 4) : sS.CopyTo(o, 8)
        Return o
    End Function

    ''' <summary>The root of the loop as 12 floats (CK <c>.data 0x143C3C9B0</c> = FO4 <c>.data 0x142F3DFB0</c>).</summary>
    Public Function RaizDeLaPose() As Single()
        Dim o(11) As Single
        RaizT.CopyTo(o, 0) : RaizR.CopyTo(o, 4) : RaizS.CopyTo(o, 8)
        Return o
    End Function

    ''' <summary>CK <c>0x141E6FEF0</c> -&gt; CK <c>0x141E70430</c>: the model pose of an hkaSkeleton from its local pose (12 floats per bone, T
    ''' xyzw, R xyzw, S xyzw), bone by bone in order (CK <c>0x141E70463..573</c>): the parent's output if the parent index is not -1, else
    ''' the root of CK <c>.data 0x143C3C9B0</c>. A parent index that is neither -1 nor before its bone (a malformed file) reads an entry of the
    ''' output buffer the CK has not written (an index from the bone on: the buffer CK <c>0x1420EA52A..5AD</c> reserves is not initialised) or
    ''' memory outside it (an index past the bones or below -1): memory the CK does not define. That bone's entry is Nothing, and so is the entry
    ''' of every bone whose parent's entry is Nothing (its chain reads it); the CK's caller does not bake what reads them (the user's decision of
    ''' 15-dec, the principle of rev12-04); the physics keeps its own conduct in its envelope (Descomposicion.PoseDeModelo).</summary>
    Public Function PoseDeModelo(padres As IList(Of Integer), locales As IList(Of Single())) As List(Of Single())
        Dim n = locales.Count
        Dim sT(n - 1) As Vector128(Of Single), sR(n - 1) As Vector128(Of Single), sS(n - 1) As Vector128(Of Single)
        Dim r As New List(Of Single())(n)
        For i = 0 To n - 1
            Dim p = If(i < padres.Count, padres(i), -1)
            Dim pT, pR, pS As Vector128(Of Single)
            Dim sinPropagar = False
#If DEBUG Then
            ' ParityGate engine-compositor's directed mutant of the fixed case of [ec-tela-escena] (rev12-09): a parent whose entry has no value
            ' composed against the root, as if the CK had written it (the propagation of Nothing lost).
            sinPropagar = Fo4GBufferConstants.GateMutantOn("ec-tela-sin-propagar") AndAlso p >= 0 AndAlso p < i AndAlso r(p) Is Nothing
#End If
            If p = -1 OrElse sinPropagar Then
                pT = RaizT : pR = RaizR : pS = RaizS                    ' CK 0x141E70463..7A (the root)
            ElseIf p < 0 OrElse p >= i OrElse r(p) Is Nothing Then
                r.Add(Nothing)                                          ' memory the CK does not define (above)
                Continue For
            Else
                pT = sT(p) : pR = sR(p) : pS = sS(p)                    ' CK 0x141E70463..7A (the parent's output)
            End If
            Dim q = locales(i)
            Dim lT = Vector128.Create(q(0), q(1), q(2), q(3)), lR = Vector128.Create(q(4), q(5), q(6), q(7)), lS = Vector128.Create(q(8), q(9), q(10), q(11))
            Componer(pT, pR, pS, lT, lR, lS, sT(i), sR(i), sS(i))
            Dim o(11) As Single
            sT(i).CopyTo(o, 0) : sR(i).CopyTo(o, 4) : sS(i).CopyTo(o, 8)
            r.Add(o)
        Next
        Return r
    End Function

    ''' <summary>One step of CK <c>0x141E70430</c> (the parent's model transform P and the bone's local L to the bone's model transform).</summary>
    Private Sub Componer(pT As Vector128(Of Single), pR As Vector128(Of Single), pS As Vector128(Of Single),
                         lT As Vector128(Of Single), lR As Vector128(Of Single), lS As Vector128(Of Single),
                         ByRef salT As Vector128(Of Single), ByRef salR As Vector128(Of Single), ByRef salS As Vector128(Of Single))
        ' T
        Dim r = pR                                                 ' CK 141E7047D movaps xmm2, [rax+0x10]
        Dim t = lT                                                 ' CK 141E70484 movaps xmm3, [local+0]
        Dim a0 = Sse.Multiply(Sse.Shuffle(r, r, CByte(&HC9)), t)   ' CK 141E7048D..94 shufps xmm0, xmm0, 0xC9; mulps xmm0, xmm3
        Dim m1 = Sse.Multiply(t, r)                                ' CK 141E70497..9A movaps xmm1, xmm3; mulps xmm1, xmm2
        Dim w = Sse.Shuffle(r, r, CByte(&HFF))                     ' CK 141E7049D..A0 shufps xmm6, xmm6, 0xFF
        Dim c = Sse.Multiply(Sse.Shuffle(t, t, CByte(&HC9)), r)    ' CK 141E704A4..A8 shufps xmm5, xmm5, 0xC9; mulps xmm5, xmm2
        Dim d4 = Sse.Shuffle(m1, m1, CByte(&H55))                  ' CK 141E704AB..AE shufps xmm4, xmm4, 0x55
        c = Sse.Subtract(c, a0)                                    ' CK 141E704B2 subps xmm5, xmm0
        d4 = Sse.Add(d4, Sse.Shuffle(m1, m1, CByte(&H0)))          ' CK 141E704B5..BC shufps 0x00; addps xmm4
        Dim m1z = Sse.Shuffle(m1, m1, CByte(&HAA))                 ' CK 141E704BF shufps xmm1, xmm1, 0xAA
        Dim ww = Sse.Multiply(w, w)                                ' CK 141E704C3..C6 mulps
        c = Sse.Shuffle(c, c, CByte(&HC9))                         ' CK 141E704C9 shufps xmm5, xmm5, 0xC9
        d4 = Sse.Add(d4, m1z)                                      ' CK 141E704CD addps xmm4, xmm1
        c = Sse.Multiply(c, w)                                     ' CK 141E704D0 mulps xmm5, xmm6
        ww = Sse.Subtract(ww, K143C3B400)                          ' CK 141E704D3 subps xmm0, [.data 0x143C3B400]
        d4 = Sse.Multiply(d4, r)                                   ' CK 141E704D6 mulps xmm4, xmm2
        ww = Sse.Multiply(ww, t)                                   ' CK 141E704D9 mulps xmm0, xmm3
#If DEBUG Then
        ' ParityGate engine-compositor's directed mutant of [ec-tela-modelo]: the two sums of T in the other order, (d4 + c) + ww instead of
        ' the CK's (d4 + ww) + c (dies where the float32 rounding of the two orders differs).
        Dim d4Mutante = Sse.Add(Sse.Add(d4, c), ww)
#End If
        d4 = Sse.Add(d4, ww)                                       ' CK 141E704E8 addps xmm4, xmm0
        d4 = Sse.Add(d4, c)                                        ' CK 141E704EB addps xmm4, xmm5
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("ec-tela-modelo-orden-t") Then d4 = d4Mutante
#End If
        d4 = Sse.Add(d4, d4)                                       ' CK 141E704F8 addps xmm4, xmm4
        salT = Sse.Add(d4, pT)                                       ' CK 141E704FB addps xmm4, [rax]; 141E704FE -> [rbx-0x10]
        ' R
        Dim l = lR                                                 ' CK 141E704DC movaps xmm3, [local+0x10]
        Dim p = pR                                                 ' CK 141E70502 movaps xmm2, [rax+0x10]
        Dim x6 = Sse.Multiply(Sse.Shuffle(l, l, CByte(&HC9)), p)   ' CK 141E704E1..E4, 141E70506 mulps xmm6, xmm2
        Dim x0 = Sse.Multiply(Sse.Shuffle(p, p, CByte(&HC9)), l)   ' CK 141E70509..0C, 141E70513 mulps xmm0, xmm3
        Dim x1 = Sse.Multiply(Sse.Shuffle(l, l, CByte(&HFF)), p)   ' CK 141E704F1..F5, 141E70516 mulps xmm1, xmm2
        Dim pw = Sse.Shuffle(p, p, CByte(&HFF))                    ' CK 141E70510..19 shufps 0xFF
        x6 = Sse.Subtract(x6, x0)                                  ' CK 141E7051D subps xmm6, xmm0
        Dim x5 = Sse.Multiply(Sse.Shuffle(l, l, CByte(&HFF)), pw)  ' CK 141E70520 mulps xmm5, xmm4
        x0 = Sse.Multiply(pw, l)                                   ' CK 141E70523..26 mulps xmm0, xmm3
        Dim x3 = Sse.Multiply(l, p)                                ' CK 141E70529 mulps xmm3, xmm2
        x6 = Sse.Shuffle(x6, x6, CByte(&HC9))                      ' CK 141E7052C shufps xmm6, xmm6, 0xC9
        x6 = Sse.Add(x6, x0)                                       ' CK 141E70530 addps xmm6, xmm0
        x0 = Sse.Shuffle(x3, x3, CByte(&H0))                       ' CK 141E70533..36 shufps 0x00
        x6 = Sse.Add(x6, x1)                                       ' CK 141E7053A addps xmm6, xmm1
        x1 = Sse.Add(Sse.Shuffle(x3, x3, CByte(&H55)), x0)         ' CK 141E7053D..44 shufps 0x55; addps xmm1, xmm0
        x1 = Sse.Add(x1, Sse.Shuffle(x3, x3, CByte(&HAA)))         ' CK 141E70547..4E shufps 0xAA; addps
        x5 = Sse.Subtract(x5, x1)                                  ' CK 141E70551 subps xmm5, xmm1
        salR = Sse.Shuffle(x6, Sse.UnpackHigh(x6, x5), CByte(&HC4))  ' CK 141E70554 unpckhps; 141E70557 shufps 0xC4; 141E70561 -> [rbx]
        ' S
        salS = Sse.Multiply(lS, pS)                                  ' CK 141E7055B..64 mulps [local+0x20], [rax+0x20]; 141E70568 -> [rbx+0x10]
    End Sub

End Module

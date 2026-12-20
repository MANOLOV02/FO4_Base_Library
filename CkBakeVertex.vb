Option Strict On
Option Explicit On

Imports System.Runtime.Intrinsics
Imports System.Runtime.Intrinsics.X86

''' <summary>pre-S7 T1 F1-5, unit 1 (plan_implementacion.md §4 "12"; propuesta_pre_s7.md §2.1.10, §2.5 F1-5; decision P4-b of 2-dec, "float32
''' like the CK"): THE VERTEX OF THE FACEGEN BAKE OF THE FALLOUT 4 CREATION KIT (CreationKit.exe ts 0x6A727ED8), one seat for the bake and
''' FaceTint. Every lane operation below is one instruction of the CK, written with the SSE intrinsic that IS that instruction; the address
''' is at the end of each line.
''' <list type="bullet">
''' <item><see cref="SkinBlend"/>: CK <c>0x142B822E0</c> (thunk <c>0x140079B7C</c>): the four half weights of the vertex record (half to
''' float <c>0x14039ED60</c>, exact); slots 0-2 weigh w_k and slot 3 weighs 1 - ((0 + w0) + w1) + w2 (<c>addss</c> from +0, <c>subss</c>
''' from 1,0 of <c>.rdata 0x142F9BFD4</c>; the record's fourth half is read and not used); a slot enters only with weight &gt; 0
''' (<c>comiss</c> / <c>jbe</c>: NaN does not); rows acc_r += w * P[bone].row_r (<c>mulps</c> then <c>addps</c>, from +0; 0x40 bytes
''' per bone, bone = byte [record + 8 + k]); with the flag, (acc0, acc1, acc2, (0, 0, 0, 1)) is inverted by <see cref="Inversa"/>; then
''' the vector times the three rows, <see cref="Cola"/>.</item>
''' <item><see cref="Inversa"/>: <c>0x140915100</c> (thunk <c>0x14001D633</c>), DirectXMath's XMMatrixInverse, SSE path, the range
''' CK <c>0x14091512B..0x1409153DD</c> (the saves and restores of xmm6-xmm14 and the determinant store to [rcx] are not lane arithmetic).</item>
''' <item><see cref="Cola"/>: CK <c>0x142B8252E..0x142B825CB</c>, the dot products by shuffle and add; lane 3 of the result is lane 0's sum.</item>
''' <item><see cref="VerticeDelHorneado"/>: <c>ApplyCustomizationRemap</c> CK <c>0x142B7E7F0</c>, per vertex <c>0x142B7E8E0..0x142B7E9F0</c>.</item>
''' </list>
''' The two SSE listings are the ones the design proved under unicorn (pre_s7\out\d_ckfo4_inv4.txt, d_ckfo4_skinblend.txt; emu_skinblend:
''' 20.000 / 20.000); their VB lines were written one per instruction by C:\RE-Tooling\docs\pre_s7_s7\scripts\paso12\gen_ck_sse_vb.py
''' (out\paso12\gen_ck_sse_vb.txt). Gate: ParityGate engine-compositor [ec-bake-vertex] against the CK's bits of the 20.000 cases of
''' emu_skinblend (oraculos\exportar_skinblend.py, ec_bake_vertex.tsv.gz). Public: NPC Manager and FaceTint are not friend assemblies.</summary>
Public Module CkBakeVertex

    Private ReadOnly K142F9C280 As Vector128(Of Single) = Vector128.Create(&H3F800000UI, &H3F800000UI, &H3F800000UI, &H3F800000UI).AsSingle()   ' CK .rdata 0x142F9C280
    Private ReadOnly K14351C7B0 As Vector128(Of Single) = Vector128.Create(&H0UI, &HFFFFFFFFUI, &HFFFFFFFFUI, &H0UI).AsSingle()   ' CK .rdata 0x14351C7B0
    Private ReadOnly K14351C7D0 As Vector128(Of Single) = Vector128.Create(&H0UI, &H0UI, &HFFFFFFFFUI, &H0UI).AsSingle()   ' CK .rdata 0x14351C7D0
    ''' <summary>The 1,0 of SkinBlend's slot 3 and of the w := 1 of ApplyCustomizationRemap (CK <c>.rdata 0x142F9BFD4</c>).</summary>
    Private Const UnoDelCk As Single = 1.0F

    ''' <summary>CK <c>0x142B822E0</c>: one vertex record (four half weights and four bone bytes, read at <paramref name="base"/> of the flat
    ''' arrays of the shape's skin, four slots per vertex) against a palette of four rows per bone (<see cref="PaletaDelHorneado"/>), the
    ''' vector <paramref name="v"/> times the blended rows, or times their inverse with <paramref name="invertir"/>.</summary>
    Public Function SkinBlend(v As Vector128(Of Single), pesos As Half(), huesos As Byte(), base As Integer, paleta As Vector128(Of Single)(),
                              invertir As Boolean) As Vector128(Of Single)
        Dim acc0 = Vector128(Of Single).Zero, acc1 = Vector128(Of Single).Zero, acc2 = Vector128(Of Single).Zero ' CK 0x142B8235A / 363 / 389 xorps
        Dim pw = PesosDelRegistro(pesos, base)
        For k = 0 To 3
            Dim w = pw(k)
            If Not RanuraQuePesa(w) Then Continue For
            Dim b = CInt(huesos(base + k)) * 4                                                     ' movzx eax, byte [rcx + rdi + 8]; shl rax, 6
            Dim x1 = Vector128.Create(w)                                                           ' shufps xmm1, xmm1, 0
            acc0 = Sse.Add(acc0, Sse.Multiply(x1, paleta(b)))                                      ' mulps xmm0, [rax + rbx]; addps xmm3, xmm0
            acc1 = Sse.Add(acc1, Sse.Multiply(paleta(b + 1), x1))                                  ' movups xmm0, [rax + rbx + 0x10]; mulps xmm0, xmm1; addps xmm5
            acc2 = Sse.Add(acc2, Sse.Multiply(paleta(b + 2), x1))                                  ' movups xmm0, [rax + rbx + 0x20]; mulps xmm0, xmm1; addps xmm6
        Next
        If invertir Then                                                                           ' cmp byte [rsp + 0xF0], 0 (CK 0x142B82504)
            Dim r = Inversa(acc0, acc1, acc2, Vector128.Create(0.0F, 0.0F, 0.0F, UnoDelCk))        ' xmm10 = (0, 0, 0, 1) (CK 0x142B82348..38C); 0x142B82520
            acc0 = r.X0 : acc1 = r.X1 : acc2 = r.X2                                                ' CK 0x142B82525..2B
        End If
        Return Cola(acc0, acc1, acc2, v)
    End Function

    ''' <summary>CK <c>0x142B822E0</c>: the four weights of one vertex record as SkinBlend computes them: slots 0-2 the record's halves
    ''' (CK <c>0x142B8231E..343</c> -&gt; <c>0x14039ED60</c>, exact), slot 3 = 1 - ((0 + w0) + w1) + w2 (the <c>addss</c> chain from the +0
    ''' of CK <c>0x142B82395</c> at CK <c>0x142B823B1</c> / <c>408</c> / <c>45F</c>; <c>subss</c> from the 1,0 of <c>.rdata 0x142F9BFD4</c> at
    ''' CK <c>0x142B824BB..BE</c>; the record's fourth half is read and not used).</summary>
    Private Function PesosDelRegistro(pesos As Half(), base As Integer) As Single()
        Dim w(3) As Single
        Dim suma As Single = 0.0F                                                                  ' CK 0x142B82395 xorps xmm4
        For k = 0 To 2
            w(k) = CType(pesos(base + k), Single)                                                 ' CK 0x142B8231E..343 -> 0x14039ED60
            suma = suma + w(k)                                                                     ' CK 0x142B823B1 / 408 / 45F addss xmm4
        Next
        w(3) = UnoDelCk - suma                                                                     ' CK 0x142B824BB..BE subss
        Return w
    End Function

    ''' <summary>CK <c>0x142B823BE..C2</c> (<c>comiss xmm0, xmm8</c> / <c>jbe</c>): a slot enters SkinBlend, and its bone byte addresses the
    ''' palette, only with weight &gt; 0 (NaN does not).</summary>
    Private Function RanuraQuePesa(w As Single) As Boolean
        Return w > 0.0F
    End Function

    ''' <summary>The first slot of one vertex record whose bone byte SkinBlend (CK <c>0x142B822E0</c>) would read OUTSIDE a palette of
    ''' <paramref name="huesosEnLaPaleta"/> bones, or -1: the slots that weigh (<see cref="RanuraQuePesa"/>, the same weights as
    ''' <see cref="SkinBlend"/>), bone = byte [record + 8 + k] (CK <c>movzx eax, byte [rcx + rdi + 8]</c>; the CK does not bound it, so a byte
    ''' past the palette reads memory the bake did not define: the user's decision rev12-04 of 14-dec, that piece is not baked).</summary>
    Public Function RanuraFueraDeLaPaleta(pesos As Half(), huesos As Byte(), base As Integer, huesosEnLaPaleta As Integer) As Integer
        Dim pw = PesosDelRegistro(pesos, base)
        For k = 0 To 3
            If RanuraQuePesa(pw(k)) AndAlso CInt(huesos(base + k)) >= huesosEnLaPaleta Then Return k
        Next
        Return -1
    End Function

    ''' <summary>The FO4 Creation Kit's float to half, one component: CK <c>0x140FA1810</c> (DirectXMath XMConvertFloatToHalfStream; the
    ''' bake writes its vertex with it, CK <c>0x142B7EA33..69</c>, and through CK <c>0x1424C8FB0</c>), the body CK <c>0x140FA1861..0x140FA18F6</c>
    ''' (listing re\paso12\d_ck_140FA1810_half.txt):
    ''' <list type="bullet">
    ''' <item>sign = (bits &gt;&gt; 16) AND &amp;H8000; e = bits with bit 31 cleared (<c>btr edx, 31</c>);</item>
    ''' <item>e &gt; &amp;H477FE000 (above 65504): &amp;H7FFF if NaN, else &amp;H7C00 (<c>cmove eax, r15d</c>, r15d = &amp;H7C00): from 65504 to 65520 and
    ''' for infinities the result is the infinity;</item>
    ''' <item>e = 0: 0 (with the sign);</item>
    ''' <item>e &lt; &amp;H38800000 (below 2^-14): e = (&amp;H800000 OR mantissa) &gt;&gt; (&amp;H71 - exponent), the count taken mod 32 like
    ''' <c>shr edx, cl</c> (it TRUNCATES: the bits shifted out are lost before rounding);</item>
    ''' <item>else e = e + &amp;HC8000000 (the exponent rebiased);</item>
    ''' <item>half = ((e + &amp;HFFF + ((e &gt;&gt; 13) AND 1)) &gt;&gt; 13) AND &amp;H7FFF, OR the sign.</item>
    ''' </list></summary>
    Public Function HalfDelCk(x As Single) As Half
        Dim bits = BitConverter.SingleToUInt32Bits(x)
        Dim signo = (bits >> 16) And &H8000UI                                                     ' shr r8d, 0x10 ; and r8d, 0x8000
        Dim e = bits And &H7FFFFFFFUI                                                              ' btr edx, 0x1F
        Dim h As UInteger
        If e > &H477FE000UI Then                                                                   ' cmp edx, 0x477FE000 ; jbe
            h = If((e And &H7FFFFFUI) <> 0UI AndAlso (e And &H7F800000UI) = &H7F800000UI, &H7FFFUI, &H7C00UI)  ' setne / sete / test / cmove
        ElseIf e = 0UI Then                                                                        ' test edx, edx ; xor eax, eax
            h = 0UI
        Else
            If e < &H38800000UI Then                                                               ' cmp edx, 0x38800000 ; jae
                Dim cuenta = CInt((&H71UI - (e >> 23)) And 31UI)                                   ' mov ecx, 0x71 ; sub ecx, eax ; shr edx, cl (cl AND 31)
                e = ((e And &H7FFFFFUI) Or &H800000UI) >> cuenta                                   ' and edx, 0x7FFFFF ; bts edx, 0x17 ; shr edx, cl
            Else
                e = CUInt((CULng(e) + &HC8000000UL) And &HFFFFFFFFUL)                              ' add edx, 0xC8000000 (32-bit wrap)
            End If
            h = ((((e >> 13) And 1UI) + &HFFFUI + e) >> 13) And &H7FFFUI                           ' shr / and 1 / add 0xFFF / add / shr 0xD / and 0x7FFF
        End If
        Return BitConverter.UInt16BitsToHalf(CUShort(signo Or h))                                  ' or r8w, ax
    End Function

    ''' <summary>CK <c>0x140915100</c> (XMMatrixInverse, SSE): the rows x0..x3 in, the rows of the inverse out (xmm0..xmm3 at the ret).</summary>
    Public Function Inversa(x0 As Vector128(Of Single), x1 As Vector128(Of Single), x2 As Vector128(Of Single), x3 As Vector128(Of Single)) _
        As (X0 As Vector128(Of Single), X1 As Vector128(Of Single), X2 As Vector128(Of Single), X3 As Vector128(Of Single))
        Dim x4, x5, x6, x7, x8, x9, x10, x11, x12, x13, x14 As Vector128(Of Single)
        x12 = x0                                                      ' 14091512B movaps xmm12, xmm0
        x12 = Sse.Shuffle(x12, x1, CByte(&H44))                       ' 14091512F shufps xmm12, xmm1, 0x44
        x13 = x0                                                      ' 14091513A movaps xmm13, xmm0
        x13 = Sse.Shuffle(x13, x1, CByte(&HEE))                       ' 14091513E shufps xmm13, xmm1, 0xee
        x1 = x2                                                       ' 140915143 movaps xmm1, xmm2
        x1 = Sse.Shuffle(x1, x3, CByte(&H44))                         ' 140915146 shufps xmm1, xmm3, 0x44
        x10 = x13                                                     ' 14091514A movaps xmm10, xmm13
        x2 = Sse.Shuffle(x2, x3, CByte(&HEE))                         ' 14091514E shufps xmm2, xmm3, 0xee
        x10 = Sse.Shuffle(x10, x2, CByte(&H88))                       ' 140915152 shufps xmm10, xmm2, 0x88
        x13 = Sse.Shuffle(x13, x2, CByte(&HDD))                       ' 140915157 shufps xmm13, xmm2, 0xdd
        x0 = x13                                                      ' 140915161 movaps xmm0, xmm13
        x0 = Sse.Shuffle(x0, x13, CByte(&H50))                        ' 140915165 shufps xmm0, xmm13, 0x50
        x14 = x12                                                     ' 14091516A movaps xmm14, xmm12
        x12 = Sse.Shuffle(x12, x1, CByte(&HDD))                       ' 14091516E shufps xmm12, xmm1, 0xdd
        x11 = x13                                                     ' 140915173 movaps xmm11, xmm13
        x14 = Sse.Shuffle(x14, x1, CByte(&H88))                       ' 140915177 shufps xmm14, xmm1, 0x88
        x9 = x12                                                      ' 14091517C movaps xmm9, xmm12
        x11 = Sse.Shuffle(x11, x13, CByte(&HEE))                      ' 140915180 shufps xmm11, xmm13, 0xee
        x1 = x10                                                      ' 140915185 movaps xmm1, xmm10
        x1 = Sse.Shuffle(x1, x10, CByte(&HEE))                        ' 140915189 shufps xmm1, xmm10, 0xee
        x4 = x13                                                      ' 14091518E movaps xmm4, xmm13
        x1 = Sse.Multiply(x1, x0)                                     ' 140915192 mulps xmm1, xmm0
        x0 = x10                                                      ' 140915195 movaps xmm0, xmm10
        x0 = Sse.Shuffle(x0, x10, CByte(&H50))                        ' 140915199 shufps xmm0, xmm10, 0x50
        x11 = Sse.Multiply(x11, x0)                                   ' 14091519E mulps xmm11, xmm0
        x0 = x12                                                      ' 1409151A2 movaps xmm0, xmm12
        x0 = Sse.Shuffle(x0, x12, CByte(&H50))                        ' 1409151A6 shufps xmm0, xmm12, 0x50
        x9 = Sse.Shuffle(x9, x12, CByte(&HEE))                        ' 1409151AB shufps xmm9, xmm12, 0xee
        x4 = Sse.Shuffle(x4, x12, CByte(&HDD))                        ' 1409151B0 shufps xmm4, xmm12, 0xdd
        x11 = Sse.Subtract(x11, x1)                                   ' 1409151B5 subps xmm11, xmm1
        x1 = x14                                                      ' 1409151B9 movaps xmm1, xmm14
        x1 = Sse.Shuffle(x1, x14, CByte(&HEE))                        ' 1409151BD shufps xmm1, xmm14, 0xee
        x1 = Sse.Multiply(x1, x0)                                     ' 1409151C2 mulps xmm1, xmm0
        x0 = x14                                                      ' 1409151C5 movaps xmm0, xmm14
        x0 = Sse.Shuffle(x0, x14, CByte(&H50))                        ' 1409151C9 shufps xmm0, xmm14, 0x50
        x9 = Sse.Multiply(x9, x0)                                     ' 1409151CE mulps xmm9, xmm0
        x7 = x11                                                      ' 1409151D2 movaps xmm7, xmm11
        x0 = x13                                                      ' 1409151D6 movaps xmm0, xmm13
        x2 = x11                                                      ' 1409151DA movaps xmm2, xmm11
        x0 = Sse.Shuffle(x0, x12, CByte(&H88))                        ' 1409151DE shufps xmm0, xmm12, 0x88
        x9 = Sse.Subtract(x9, x1)                                     ' 1409151E3 subps xmm9, xmm1
        x1 = x10                                                      ' 1409151E7 movaps xmm1, xmm10
        x1 = Sse.Shuffle(x1, x14, CByte(&HDD))                        ' 1409151EB shufps xmm1, xmm14, 0xdd
        x1 = Sse.Multiply(x1, x0)                                     ' 1409151F0 mulps xmm1, xmm0
        x0 = x10                                                      ' 1409151F3 movaps xmm0, xmm10
        x0 = Sse.Shuffle(x0, x14, CByte(&H88))                        ' 1409151F7 shufps xmm0, xmm14, 0x88
        x4 = Sse.Multiply(x4, x0)                                     ' 1409151FC mulps xmm4, xmm0
        x8 = x9                                                       ' 1409151FF movaps xmm8, xmm9
        x0 = x12                                                      ' 140915203 movaps xmm0, xmm12
        x3 = x9                                                       ' 140915207 movaps xmm3, xmm9
        x0 = Sse.Shuffle(x0, x12, CByte(&H49))                        ' 14091520B shufps xmm0, xmm12, 0x49
        x4 = Sse.Subtract(x4, x1)                                     ' 140915210 subps xmm4, xmm1
        x7 = Sse.Shuffle(x7, x4, CByte(&H5D))                         ' 140915213 shufps xmm7, xmm4, 0x5d
        x5 = x7                                                       ' 140915217 movaps xmm5, xmm7
        x8 = Sse.Shuffle(x8, x4, CByte(&HFD))                         ' 14091521A shufps xmm8, xmm4, 0xfd
        x6 = x8                                                       ' 14091521F movaps xmm6, xmm8
        x5 = Sse.Shuffle(x5, x11, CByte(&H32))                        ' 140915223 shufps xmm5, xmm11, 0x32
        x5 = Sse.Multiply(x5, x0)                                     ' 140915228 mulps xmm5, xmm0
        x0 = x14                                                      ' 14091522B movaps xmm0, xmm14
        x0 = Sse.Shuffle(x0, x14, CByte(&H12))                        ' 14091522F shufps xmm0, xmm14, 0x12
        x7 = Sse.Shuffle(x7, x11, CByte(&H99))                        ' 140915234 shufps xmm7, xmm11, 0x99
        x7 = Sse.Multiply(x7, x0)                                     ' 140915239 mulps xmm7, xmm0
        x0 = x13                                                      ' 14091523C movaps xmm0, xmm13
        x0 = Sse.Shuffle(x0, x13, CByte(&H49))                        ' 140915240 shufps xmm0, xmm13, 0x49
        x6 = Sse.Shuffle(x6, x9, CByte(&H32))                         ' 140915245 shufps xmm6, xmm9, 0x32
        x6 = Sse.Multiply(x6, x0)                                     ' 14091524A mulps xmm6, xmm0
        x0 = x10                                                      ' 14091524D movaps xmm0, xmm10
        x0 = Sse.Shuffle(x0, x10, CByte(&H12))                        ' 140915251 shufps xmm0, xmm10, 0x12
        x8 = Sse.Shuffle(x8, x9, CByte(&H99))                         ' 140915256 shufps xmm8, xmm9, 0x99
        x8 = Sse.Multiply(x8, x0)                                     ' 14091525B mulps xmm8, xmm0
        x2 = Sse.Shuffle(x2, x4, CByte(&H4))                          ' 14091525F shufps xmm2, xmm4, 4
        x3 = Sse.Shuffle(x3, x4, CByte(&HA4))                         ' 140915263 shufps xmm3, xmm4, 0xa4
        x1 = x11                                                      ' 140915267 movaps xmm1, xmm11
        x0 = x12                                                      ' 14091526B movaps xmm0, xmm12
        x1 = Sse.Shuffle(x1, x2, CByte(&H93))                         ' 14091526F shufps xmm1, xmm2, 0x93
        x0 = Sse.Shuffle(x0, x12, CByte(&H9E))                        ' 140915273 shufps xmm0, xmm12, 0x9e
        x1 = Sse.Multiply(x1, x0)                                     ' 140915278 mulps xmm1, xmm0
        x0 = x14                                                      ' 14091527B movaps xmm0, xmm14
        x0 = Sse.Shuffle(x0, x14, CByte(&H7B))                        ' 14091527F shufps xmm0, xmm14, 0x7b
        x12 = Sse.Shuffle(x12, x12, CByte(&H33))                      ' 140915284 shufps xmm12, xmm12, 0x33
        x5 = Sse.Subtract(x5, x1)                                     ' 140915289 subps xmm5, xmm1
        x1 = x11                                                      ' 14091528C movaps xmm1, xmm11
        x1 = Sse.Shuffle(x1, x2, CByte(&H26))                         ' 140915290 shufps xmm1, xmm2, 0x26
        x1 = Sse.Multiply(x1, x0)                                     ' 140915294 mulps xmm1, xmm0
        x0 = x13                                                      ' 140915297 movaps xmm0, xmm13
        x0 = Sse.Shuffle(x0, x13, CByte(&H9E))                        ' 14091529B shufps xmm0, xmm13, 0x9e
        x13 = Sse.Shuffle(x13, x13, CByte(&H33))                      ' 1409152A0 shufps xmm13, xmm13, 0x33
        x7 = Sse.Subtract(x7, x1)                                     ' 1409152A5 subps xmm7, xmm1
        x1 = x9                                                       ' 1409152A8 movaps xmm1, xmm9
        x1 = Sse.Shuffle(x1, x3, CByte(&H93))                         ' 1409152AC shufps xmm1, xmm3, 0x93
        x1 = Sse.Multiply(x1, x0)                                     ' 1409152B0 mulps xmm1, xmm0
        x0 = x10                                                      ' 1409152B3 movaps xmm0, xmm10
        x0 = Sse.Shuffle(x0, x10, CByte(&H7B))                        ' 1409152B7 shufps xmm0, xmm10, 0x7b
        x10 = Sse.Shuffle(x10, x10, CByte(&H8D))                      ' 1409152BC shufps xmm10, xmm10, 0x8d
        x2 = x7                                                       ' 1409152C1 movaps xmm2, xmm7
        x6 = Sse.Subtract(x6, x1)                                     ' 1409152C4 subps xmm6, xmm1
        x1 = x9                                                       ' 1409152C7 movaps xmm1, xmm9
        x1 = Sse.Shuffle(x1, x3, CByte(&H26))                         ' 1409152CB shufps xmm1, xmm3, 0x26
        x1 = Sse.Multiply(x1, x0)                                     ' 1409152CF mulps xmm1, xmm0
        x0 = x11                                                      ' 1409152D2 movaps xmm0, xmm11
        x0 = Sse.Shuffle(x0, x4, CByte(&H4A))                         ' 1409152D6 shufps xmm0, xmm4, 0x4a
        x0 = Sse.Shuffle(x0, x0, CByte(&H2C))                         ' 1409152DA shufps xmm0, xmm0, 0x2c
        x12 = Sse.Multiply(x12, x0)                                   ' 1409152DE mulps xmm12, xmm0
        x0 = x14                                                      ' 1409152E2 movaps xmm0, xmm14
        x0 = Sse.Shuffle(x0, x14, CByte(&H8D))                        ' 1409152E6 shufps xmm0, xmm14, 0x8d
        x8 = Sse.Subtract(x8, x1)                                     ' 1409152EB subps xmm8, xmm1
        x11 = Sse.Shuffle(x11, x4, CByte(&H4C))                       ' 1409152EF shufps xmm11, xmm4, 0x4c
        x1 = x9                                                       ' 1409152F4 movaps xmm1, xmm9
        x1 = Sse.Shuffle(x1, x4, CByte(&HEA))                         ' 1409152F8 shufps xmm1, xmm4, 0xea
        x9 = Sse.Shuffle(x9, x4, CByte(&HEC))                         ' 1409152FC shufps xmm9, xmm4, 0xec
        x4 = x6                                                       ' 140915301 movaps xmm4, xmm6
        x1 = Sse.Shuffle(x1, x1, CByte(&H2C))                         ' 140915304 shufps xmm1, xmm1, 0x2c
        x13 = Sse.Multiply(x13, x1)                                   ' 140915308 mulps xmm13, xmm1
        x1 = x5                                                       ' 14091530C movaps xmm1, xmm5
        x11 = Sse.Shuffle(x11, x11, CByte(&H93))                      ' 14091530F shufps xmm11, xmm11, 0x93
        x5 = Sse.Subtract(x5, x12)                                    ' 140915314 subps xmm5, xmm12
        x11 = Sse.Multiply(x11, x0)                                   ' 140915318 mulps xmm11, xmm0
        x0 = x14                                                      ' 14091531C movaps xmm0, xmm14
        x9 = Sse.Shuffle(x9, x9, CByte(&H93))                         ' 140915320 shufps xmm9, xmm9, 0x93
        x1 = Sse.Add(x1, x12)                                         ' 140915325 addps xmm1, xmm12
        x9 = Sse.Multiply(x9, x10)                                    ' 140915329 mulps xmm9, xmm10
        x4 = Sse.Add(x4, x13)                                         ' 14091532D addps xmm4, xmm13
        x6 = Sse.Subtract(x6, x13)                                    ' 140915331 subps xmm6, xmm13
        x2 = Sse.Subtract(x2, x11)                                    ' 140915335 subps xmm2, xmm11
        x1 = Sse.Shuffle(x1, x5, CByte(&HD8))                         ' 140915339 shufps xmm1, xmm5, 0xd8
        x5 = x8                                                       ' 14091533D movaps xmm5, xmm8
        x1 = Sse.Shuffle(x1, x1, CByte(&HD8))                         ' 140915341 shufps xmm1, xmm1, 0xd8
        x5 = Sse.Subtract(x5, x9)                                     ' 140915345 subps xmm5, xmm9
        x0 = Sse.Multiply(x0, x1)                                     ' 140915349 mulps xmm0, xmm1
        x7 = Sse.Add(x7, x11)                                         ' 14091534C addps xmm7, xmm11
        x4 = Sse.Shuffle(x4, x6, CByte(&HD8))                         ' 140915350 shufps xmm4, xmm6, 0xd8
        x8 = Sse.Add(x8, x9)                                          ' 140915354 addps xmm8, xmm9
        x4 = Sse.Shuffle(x4, x4, CByte(&HD8))                         ' 140915358 shufps xmm4, xmm4, 0xd8
        x14 = Sse.Shuffle(x14, x0, CByte(&H40))                       ' 14091535C shufps xmm14, xmm0, 0x40
        x2 = Sse.Shuffle(x2, x7, CByte(&HD8))                         ' 140915361 shufps xmm2, xmm7, 0xd8
        x14 = Sse.Add(x14, x0)                                        ' 140915365 addps xmm14, xmm0
        x5 = Sse.Shuffle(x5, x8, CByte(&HD8))                         ' 140915369 shufps xmm5, xmm8, 0xd8
        x2 = Sse.Shuffle(x2, x2, CByte(&HD8))                         ' 14091536E shufps xmm2, xmm2, 0xd8
        x5 = Sse.Shuffle(x5, x5, CByte(&HD8))                         ' 140915372 shufps xmm5, xmm5, 0xd8
        x0 = Sse.Shuffle(x0, x14, CByte(&H30))                        ' 140915376 shufps xmm0, xmm14, 0x30
        x0 = Sse.Add(x0, x14)                                         ' 14091537B addps xmm0, xmm14
        x0 = Sse.Shuffle(x0, x0, CByte(&HAA))                         ' 14091537F shufps xmm0, xmm0, 0xaa
        x3 = K142F9C280                                               ' 14091538B movaps xmm3, xmmword ptr [rip + 0x2686eee]
        x3 = Sse.Divide(x3, x0)                                       ' 1409153C8 divps xmm3, xmm0
        x0 = x3                                                       ' 1409153CB movaps xmm0, xmm3
        x0 = Sse.Multiply(x0, x1)                                     ' 1409153CE mulps xmm0, xmm1
        x1 = x3                                                       ' 1409153D1 movaps xmm1, xmm3
        x1 = Sse.Multiply(x1, x2)                                     ' 1409153D4 mulps xmm1, xmm2
        x2 = x3                                                       ' 1409153D7 movaps xmm2, xmm3
        x2 = Sse.Multiply(x2, x4)                                     ' 1409153DA mulps xmm2, xmm4
        x3 = Sse.Multiply(x3, x5)                                     ' 1409153DD mulps xmm3, xmm5
        Return (x0, x1, x2, x3)
    End Function

    ''' <summary>CK <c>0x142B8252E..0x142B825CB</c>: the vector <paramref name="v"/> ([rsi]) times the rows x3, x5, x6; the result is xmm1.</summary>
    Private Function Cola(x3 As Vector128(Of Single), x5 As Vector128(Of Single), x6 As Vector128(Of Single), v As Vector128(Of Single)) As Vector128(Of Single)
        Dim x0, x1, x2, x4 As Vector128(Of Single)
        x0 = v                                                        ' 142B8252E movups xmm0, xmmword ptr [rsi]
        x2 = K14351C7D0                                               ' 142B82539 movaps xmm2, xmmword ptr [rip + 0x99a290]
        x4 = x3                                                       ' 142B82540 movaps xmm4, xmm3
        x1 = x6                                                       ' 142B82547 movaps xmm1, xmm6
        x1 = Sse.Multiply(x1, x0)                                     ' 142B82562 mulps xmm1, xmm0
        x4 = Sse.Multiply(x4, x0)                                     ' 142B82565 mulps xmm4, xmm0
        x6 = Sse.Shuffle(x6, x1, CByte(&H40))                         ' 142B82568 shufps xmm6, xmm1, 0x40
        x6 = Sse.Add(x6, x1)                                          ' 142B8256C addps xmm6, xmm1
        x3 = Sse.Shuffle(x3, x4, CByte(&H40))                         ' 142B8256F shufps xmm3, xmm4, 0x40
        x3 = Sse.Add(x3, x4)                                          ' 142B82573 addps xmm3, xmm4
        x1 = Sse.Shuffle(x1, x6, CByte(&H30))                         ' 142B82576 shufps xmm1, xmm6, 0x30
        x1 = Sse.Add(x1, x6)                                          ' 142B8257A addps xmm1, xmm6
        x4 = Sse.Shuffle(x4, x3, CByte(&H30))                         ' 142B82582 shufps xmm4, xmm3, 0x30
        x4 = Sse.Add(x4, x3)                                          ' 142B82586 addps xmm4, xmm3
        x3 = x5                                                       ' 142B82589 movaps xmm3, xmm5
        x3 = Sse.Multiply(x3, x0)                                     ' 142B8258C mulps xmm3, xmm0
        x1 = Sse.Shuffle(x1, x1, CByte(&HAA))                         ' 142B8258F shufps xmm1, xmm1, 0xaa
        x1 = Sse.And(x1, K14351C7D0)                                  ' 142B82593 andps xmm1, xmmword ptr [rip + 0x99a236]
        x4 = Sse.Shuffle(x4, x4, CByte(&HAA))                         ' 142B8259A shufps xmm4, xmm4, 0xaa
        x5 = Sse.Shuffle(x5, x3, CByte(&H40))                         ' 142B8259E shufps xmm5, xmm3, 0x40
        x5 = Sse.Add(x5, x3)                                          ' 142B825A2 addps xmm5, xmm3
        x3 = Sse.Shuffle(x3, x5, CByte(&H30))                         ' 142B825A5 shufps xmm3, xmm5, 0x30
        x3 = Sse.Add(x3, x5)                                          ' 142B825A9 addps xmm3, xmm5
        x3 = Sse.Shuffle(x3, x3, CByte(&HAA))                         ' 142B825AC shufps xmm3, xmm3, 0xaa
        x2 = Sse.AndNot(x2, x3)                                       ' 142B825B0 andnps xmm2, xmm3
        x2 = Sse.Or(x2, x1)                                           ' 142B825B3 orps xmm2, xmm1
        x1 = K14351C7B0                                               ' 142B825B6 movaps xmm1, xmmword ptr [rip + 0x99a1f3]
        x2 = Sse.Shuffle(x2, x2, CByte(&HE4))                         ' 142B825BD shufps xmm2, xmm2, 0xe4
        x1 = Sse.AndNot(x1, x4)                                       ' 142B825C1 andnps xmm1, xmm4
        x2 = Sse.And(x2, K14351C7B0)                                  ' 142B825C4 andps xmm2, xmmword ptr [rip + 0x99a1e5]
        x1 = Sse.Or(x1, x2)                                           ' 142B825CB orps xmm1, xmm2
        Return x1                                                     ' 142B825CE movups [rbp], xmm1
    End Function

    ''' <summary>CK <c>ApplyCustomizationRemap</c> <c>0x142B7E7F0</c>, one vertex (<c>0x142B7E8E0..0x142B7E9F0</c>): the source position's three
    ''' halves (the source geometry's vertex at its stride, <c>0x142B7E8E0..912</c> -&gt; <c>0x14039ED60</c>; the fourth half is replaced by
    ''' the 1,0 of <c>.rdata 0x142F9BFD4</c> through the shuffles <c>0x142B7E917..94F</c>) blended with the SOURCE record and palette
    ''' (<c>0x142B7E97A</c>, flag 0); w := 1 (<c>0x142B7E97F..991</c>); blended with the DESTINATION record and inverted (<c>0x142B7E9CE</c>,
    ''' flag 1). With CustomizationRemapData the destination record is the remap's (<c>r13 + 12 i</c>, <c>0x142B7E9AA..B2</c>) and the
    ''' palette is the source's (<c>r9 = rbx</c>, <c>0x142B7E9B5</c>; the second palette is not built, <c>0x142B7E859..873</c>); without it,
    ''' the destination's own record and palette (<c>0x142B7E9BA..CA</c>, built at <c>0x142B7E884</c>). Returns x, y, z (the stores
    ''' <c>0x142B7E9D3..9F0</c>); lane 3 is not stored.</summary>
    Public Function VerticeDelHorneado(x As Half, y As Half, z As Half,
                                       pesosOrigen As Half(), huesosOrigen As Byte(), baseOrigen As Integer, paletaOrigen As Vector128(Of Single)(),
                                       pesosDestino As Half(), huesosDestino As Byte(), baseDestino As Integer, paletaDestino As Vector128(Of Single)()) As System.Numerics.Vector3
        Dim v = Vector128.Create(CType(x, Single), CType(y, Single), CType(z, Single), UnoDelCk)    ' CK 0x142B7E8ED..94F
        Dim o = SkinBlend(v, pesosOrigen, huesosOrigen, baseOrigen, paletaOrigen, False)          ' CK 0x142B7E97A
        o = o.WithElement(3, UnoDelCk)                                                             ' CK 0x142B7E97F..991
        o = SkinBlend(o, pesosDestino, huesosDestino, baseDestino, paletaDestino, True)           ' CK 0x142B7E9CE
        Return New System.Numerics.Vector3(o.GetElement(0), o.GetElement(1), o.GetElement(2))     ' CK 0x142B7E9D3..9F0
    End Function

    ''' <summary>The four rows of one bone in the CK's bake palette (<c>0x142B81F90</c>): the skin palette UpdateBoneMatrices
    ''' <c>0x142B76F40</c> leaves (<see cref="EngineCompositor.PaletteFo4"/>: the bone's world, its BoneData, its entry of the skin's scale array
    ''' <c>[skin+0x50]</c> or Nothing without the array) with the geometry's world translation <c>[geo+0xA0]</c> taken out
    ''' (<see cref="EngineCompositor.BakePaletteFo4"/>). The one seat of the bake's palette.</summary>
    Public Function PaletaDelHorneado(mundoDelHueso As Transform_Class, boneData As Transform_Class, entrada As BoneScaleArray.EntradaDeEscala?,
                                      traslacionDeLaGeometria As System.Numerics.Vector3) As Vector128(Of Single)()
        Dim e As (S0 As Single, S1 As Single, S2 As Single)? = Nothing
        If entrada.HasValue Then e = (entrada.Value.S0, entrada.Value.S1, entrada.Value.S2)
        Dim filas = EngineCompositor.PaletteFo4(EngineCompositor.ToEngine(mundoDelHueso), EngineCompositor.ToEngine(boneData), e)
        Return EngineCompositor.BakePaletteFo4(filas, Vector128.Create(traslacionDeLaGeometria.X, traslacionDeLaGeometria.Y, traslacionDeLaGeometria.Z, 0.0F))
    End Function

    ' ================================================================================================================================
    ' pre-S7 paso 12g (ronda 12-2 del revisor, rev12-10): the index of a bone in CreateCustomizationRemap, counted in ONE BYTE
    ' ================================================================================================================================

    ''' <summary>What <see cref="IndiceDelRemapCreado"/> gives.</summary>
    Public Enum ResultadoDelIndiceDelRemap
        ''' <summary>A bone of the source skin (the palette's own bones).</summary>
        Propio
        ''' <summary>A bone already appended to the palette.</summary>
        Anexado
        ''' <summary>Not found: the CK looks it up in the scene of model A and appends it; the index is the one the CK writes.</summary>
        Nuevo
        ''' <summary>The byte counter wraps without leaving its loop (256 or more bones and the name not among the first 255): the CK never ends.</summary>
        NoTermina
    End Enum

    ''' <summary><c>CreateCustomizationRemap</c> (CK <c>0x142B7EB90</c>, <c>re\paso12\d_ck_142B7EB90_crear_remap.txt</c>), the index in the
    ''' source palette of the destination bone <paramref name="nombre"/>, as the CK counts it, in ONE BYTE (re_paso12.md §8.2):
    ''' <list type="number">
    ''' <item>the own bones of the source skin (<paramref name="propios"/>), the counter <c>dil</c> from 0 (CK <c>0x142B7ED0A</c>), the names
    ''' compared as BSFixedString identity (CK <c>0x142B7ED60..6B</c>: the pool interns without case); on a match, 255 is «not found» (CK
    ''' <c>0x142B7ED7B..7F</c>), any other value is the index; else <c>inc dil</c> and on while <c>movzx(dil)</c> &lt; the count (CK
    ''' <c>0x142B7ED6D..77</c>);</item>
    ''' <item>the bones already appended (<paramref name="anexados"/>), the counter <c>r14b</c> (CK <c>0x142B7ED91..DFC</c>); on a match the index
    ''' is the byte of own count + k (CK <c>0x142B7EE00</c> <c>lea edi, [r14 + r12]</c>), 255 again «not found» (CK <c>0x142B7EE04..08</c>);</item>
    ''' <item>not found: the CK appends it (CK <c>0x142B7EF3F</c>) and its index is the byte of (own count − 1) + the appended count after the
    ''' append (CK <c>0x142B7F179..182</c>); 255 only warns («failed to find matching bone in destination skin and failed adding to new list»,
    ''' CK <c>0x142B7F186..1AB</c>) and is written (CK <c>0x142B7F1C1</c>).</item>
    ''' </list>
    ''' With 256 or more bones in a list and the name not before the wrap, the byte goes back to 0 and the loop never leaves: memory the CK
    ''' reads is defined (indices below 256 of its own array), the bake never ends.</summary>
    Public Function IndiceDelRemapCreado(nombre As String, propios As IList(Of String), anexados As IList(Of String)) As (Resultado As ResultadoDelIndiceDelRemap, Indice As Integer)
        Dim nP = propios.Count, nA = anexados.Count
        If nP > 0 Then
            Dim d = 0
            Do
                If String.Equals(propios(d), nombre, StringComparison.OrdinalIgnoreCase) Then
                    If d <> 255 Then Return (ResultadoDelIndiceDelRemap.Propio, d)     ' CK 0x142B7ED7B..7F
                    Exit Do
                End If
                d = (d + 1) And &HFF                                                    ' CK 0x142B7ED6D inc dil
                If d >= nP Then Exit Do                                                 ' CK 0x142B7ED70..77
                If d = 0 Then Return (ResultadoDelIndiceDelRemap.NoTermina, -1)
            Loop
        End If
        If nA > 0 Then
            Dim d = 0
            Do
                If String.Equals(anexados(d), nombre, StringComparison.OrdinalIgnoreCase) Then
                    Dim i = (d + nP) And &HFF                                           ' CK 0x142B7EE00
                    If i <> 255 Then Return (ResultadoDelIndiceDelRemap.Anexado, i)     ' CK 0x142B7EE04..08
                    Exit Do
                End If
                d = (d + 1) And &HFF                                                    ' CK 0x142B7EDF2 inc r14b
                If d >= nA Then Exit Do                                                 ' CK 0x142B7EDF5..FC
                If d = 0 Then Return (ResultadoDelIndiceDelRemap.NoTermina, -1)
            Loop
        End If
#If DEBUG Then
        ' ParityGate engine-compositor's directed mutant of [ec-remap-byte]: the index of the appended bone not counted in a byte.
        If Fo4GBufferConstants.GateMutantOn("ec-remap-sin-byte") Then Return (ResultadoDelIndiceDelRemap.Nuevo, nP + nA)
#End If
        Return (ResultadoDelIndiceDelRemap.Nuevo, (nP + nA) And &HFF)                   ' CK 0x142B7F179..182
    End Function

End Module

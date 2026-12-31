Option Strict On
Option Explicit On

Imports FO4_Base_Library.Canon

''' <summary>THE NUMERIC PROPERTIES OF AN OBJECT TEMPLATE INSTANCE, FALLOUT 4: what one property of the record is once loaded (0x14043A630) and the two accounts its handlers do with it, the whole
''' one (<see cref="OpEntera"/>, 0x14043A120: the AddonIndex) and the float one (<see cref="OpFloat"/>, 0x14043A0B0: the ColorRemappingIndex). They share the loader, the step, the rank and the
''' operation codes, and are not the same function: one cannot be asked for the other. RE-Tooling docs\omod_muladd\re.md. The order the properties come in is
''' <see cref="OmodResolutionApplier.PropiedadesEnOrdenDelMotor"/>'s.</summary>
Public Module InstancePropertyLaw

    ''' <summary>C- = [0x14248F8B4] = 0xBC23D70A (-0.01) and C+ = [0x142929400] = 0x3C23D70A (+0.01), the constants of 0x14043A120 and 0x14043A0B0.</summary>
    Private ReadOnly CNeg As Single = BitConverter.Int32BitsToSingle(CInt(&HBC23D70AUI - &H100000000L))
    Private ReadOnly CPos As Single = BitConverter.Int32BitsToSingle(&H3C23D70A)
    ''' <summary>100.0 = [0x142929588] (0x42C80000), the step's scale in the loader 0x14043A630.</summary>
    Private Const Cien As Single = 100.0F
    ''' <summary>FLT_MAX ([0x142466444]): an instance with no color remapping index. A new one is born with it - ARMO 0x140461329, NPC_ 0x140652EFE -, and so is the ARMO's base instance, which no
    ''' loader writes (0x14046152A, 0x140461594, 0x140461898).</summary>
    Public Const SinIndice As Single = Single.MaxValue

    ''' <summary>The Form Version the bytes of <paramref name="nodo"/> were parsed with: the first node up the tree that carries it (the
    ''' record's root, or the graft of a template's field, CanonHerencia.Materializar). A tree created in memory (-1) is a new record: the
    ''' version the CK / xEdit stamp on one (WbCore VersionPorDefecto, wbImplementation.pas:10145-10152, 131 in Fallout 4).</summary>
    Public Function VersionDelNodo(nodo As Canon.WbNode) As UShort
        Dim n = nodo
        While n IsNot Nothing
            If n.ParsedFormVersion >= 0 Then Return CUShort(n.ParsedFormVersion)
            n = n.Parent
        End While
        Return Canon.WbContext.VersionPorDefecto(Canon.WbGame.Fallout4)
    End Function

    ''' <summary>The loader 0x14043A630's [p+0xC]: the low 16 bits of cvttss2si(step * 100.0f) (0x14043A79C, 0x14043A7D2..7D6), from Form
    ''' Version 0x58 (24-byte properties); before, 20 bytes and the step is 0.0 (0x14043A640..643, 0x14043A74E..757).</summary>
    Public Function Paso16(paso As Single, versionDelForm As UShort) As Short
        If versionDelForm < &H58US Then Return 0S
        Dim x As Single = paso * Cien
        Dim v = EngineX86.Cvttss2si(x) And &HFFFF
        Return CShort(If(v >= &H8000, v - &H10000, v))
    End Function

    ''' <summary>The rank the properties of <paramref name="include"/> (its place among the resolution's included OMOD) are applied with, r9b: 1 for the combination and its mothers (-1; 0x140463981),
    ''' its entry's for an included OMOD (0x140463CDE..D08).</summary>
    Public Function RangoDe(res As ObjectTemplateResolver.CombinationResolution, include As Integer) As Byte
        If include < 0 Then Return 1
        If include >= res.IncludedOmodRank.Count Then
            Throw New InvalidOperationException($"InstancePropertyLaw.RangoDe: include {include} has no rank (the resolution lists {res.IncludedOmodRank.Count}); every resolution carries one rank per include (OmodRankLaw)")
        End If
        Return res.IncludedOmodRank(include)
    End Function

    ''' <summary>0x14043A120, entire (rv-75 §1.3): op = function &amp; 3 (the loader's [p+8] bits 11..12); rm1 = rank - 1 (0 with rank 0);
    ''' s = the step as int16; everything in float32 (cvtdq2ps, mulss, addss) and truncated by cvttss2si (EngineX86.Cvttss2si), with 32-bit
    ''' wrapping integers; the exe does not look at the value type: SET and ADD read [p] as an integer, MUL_ADD as a float.
    ''' <list type="bullet">
    ''' <item>0 SET: [p] - cvttss2si((s * C-) * rm1) (0x14043A1C5..1FC);</item>
    ''' <item>2 ADD: ([p] - cvttss2si((s * C-) * rm1)) + actual (0x14043A141..17B);</item>
    ''' <item>1 MUL_ADD: cvttss2si(((s * C+) * rm1 + [p] as float) * float(base)) + actual (0x14043A17F..1C4);</item>
    ''' <item>3: actual (0x14043A13F -&gt; 0x14043A17C).</item>
    ''' </list>
    ''' The handler 0x1404632D0 keeps the low 16 bits (<see cref="ArmoAddonLaw.Guardado"/>).</summary>
    Public Function OpEntera(valor1 As UInteger, funcion As Byte, paso16 As Short, actual As UShort, base As UShort, rango As Byte) As UInteger
        Dim op = funcion And CByte(3)
#If DEBUG Then
        ' mutant addon-ley-escrita (ParityGate object-template-law [addon-ley]): the law written before round 4 (pre_s7\scripts\emu_addon.py
        ' Law.op_written): SET = value, ADD = actual + value, MUL_ADD = actual + value * base (integers), no step
        If Fo4GBufferConstants.GateMutantOn("addon-ley-escrita") Then
            If op = 0 Then Return valor1
            If op = 2 Then Return CUInt((CLng(actual) + valor1) And &HFFFFFFFFL)
            If op = 1 Then Return CUInt((CLng(actual) + CLng(BitConverter.ToInt32(BitConverter.GetBytes(valor1), 0)) * base) And &HFFFFFFFFL)
            Return actual
        End If
#End If
        If op = 3 Then Return actual
        Dim rm1 As Integer = If(rango <> 0, CInt(rango) - 1, 0)
        Dim s As Single = CSng(paso16)
        Dim t As Single = CSng(CSng(s * If(op = 1, CPos, CNeg)) * CSng(rm1))
        If op = 1 Then
            Dim x As Single = CSng(CSng(t + BitConverter.UInt32BitsToSingle(valor1)) * CSng(CInt(base)))
            Return CUInt((CLng(EngineX86.Cvttss2si(x)) + actual) And &HFFFFFFFFL)
        End If
        Dim r = CUInt((CLng(valor1) - EngineX86.Cvttss2si(t)) And &HFFFFFFFFL)
        Return If(op = 0, r, CUInt((CLng(r) + actual) And &HFFFFFFFFL))
    End Function

    ''' <summary>0x14043A0B0, entire (the handlers of fColorRemappingIndex: ARMO 0x140463370, NPC_ 0x1406600D0, WEAP 0x14047EB60; 12.000 cases run by the exe's code): everything in float32,
    ''' t = (s * C+) * rm1 + [p] as a float (0x14043A0B3..E0), whatever the value type says, and no limit. SET: t (0x14043A10D); MUL_ADD: actual + t * base (0x14043A101..109); ADD: actual + t
    ''' (0x14043A0F9); 3: actual.</summary>
    Public Function OpFloat(valor1 As Single, funcion As Byte, paso16 As Short, actual As Single, base As Single, rango As Byte) As Single
        Dim rm1 As Integer = If(rango <> 0, CInt(rango) - 1, 0)
        Dim t As Single = CSng(CSng(CSng(CSng(paso16) * CPos) * CSng(rm1)) + valor1)
        Select Case funcion And CByte(3)
            Case 0 : Return t
            Case 1 : Return CSng(actual + CSng(t * base))
            Case 2 : Return CSng(actual + t)
            Case Else : Return actual
        End Select
    End Function

End Module

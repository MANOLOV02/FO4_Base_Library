Option Strict On
Option Explicit On

''' <summary>pre-S7 paso 7d (P-ADDON, user decision of 4-dic: as the game; rv-75; propuesta §2.10.13 «El AddonIndex de la ropa puesta»;
''' pre_s7\out\r4_rv75_rv81.md §1; pre_s7\rv30\piel_obts_para_propuesta.md §8; C:\RE-Tooling\docs\pre_s7_s7\re\paso4\re_pa_npc.md C.3;
''' C:\RE-Tooling\docs\pre_s7_s7\re\paso7d): THE ONE SEAT of which ARMA models an ARMO loads, for the skin and the worn clothes.
''' <list type="bullet">
''' <item>the requested index (<see cref="PedidoAddon"/>): the instance's [inst+0x56] - born with the ARMO's base instance (its FNAM,
''' 0x1404612B0, 0x140460A93..97) and folded by the AddonIndex properties of the SAME combination resolution the material uses, in the
''' engine's order (<see cref="OmodResolutionApplier.PropiedadesEnOrdenDelMotor"/>, the one owner of the order, rv-81) with each one's rank
''' (<see cref="OmodRankLaw"/>); with no instance (the skin, 0x140359739 -&gt; 0x140436B50 with r8 = 0) the FNAM (0x1405237D0..E5,
''' 0x14035973E);</item>
''' <item>the operation (<see cref="AddonIndexOp"/>): 0x1404632D0 -&gt; 0x14043A120, entire;</item>
''' <item>the groups (<see cref="GruposCargados"/>): the rule of 0x1404629D0.</item>
''' </list>
''' The slot rule (which loaded ARMA keeps each biped slot, P-RANURA) is pre-S7 paso 7e's.</summary>
Public Module ArmoAddonLaw

    ''' <summary>The AddonIndex property's index in the ARMO's handler table (0x142EE1570 + 7 * 0x30 = 0x142EE16C0 -&gt; 0x1404632D0).</summary>
    Public Const PropiedadAddonIndex As UShort = 7US

    ''' <summary>C- = [0x14248F8B4] = 0xBC23D70A (-0.01) and C+ = [0x142929400] = 0x3C23D70A (+0.01), the constants of 0x14043A120.</summary>
    Private ReadOnly CNeg As Single = BitConverter.Int32BitsToSingle(CInt(&HBC23D70AUI - &H100000000L))
    Private ReadOnly CPos As Single = BitConverter.Int32BitsToSingle(&H3C23D70A)
    ''' <summary>100.0 = [0x142929588] (0x42C80000), the step's scale in the loader 0x14043A630.</summary>
    Private Const Cien As Single = 100.0F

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

    ''' <summary>0x14043A120, entire (rv-75 §1.3): op = function &amp; 3 (the loader's [p+8] bits 11..12); rm1 = rank - 1 (0 with rank 0);
    ''' s = the step as int16; everything in float32 (cvtdq2ps, mulss, addss) and truncated by cvttss2si (EngineX86.Cvttss2si), with 32-bit
    ''' wrapping integers; the exe does not look at the value type: SET and ADD read [p] as an integer, MUL_ADD as a float.
    ''' <list type="bullet">
    ''' <item>0 SET: [p] - cvttss2si((s * C-) * rm1) (0x14043A1C5..1FC);</item>
    ''' <item>2 ADD: ([p] - cvttss2si((s * C-) * rm1)) + actual (0x14043A141..17B);</item>
    ''' <item>1 MUL_ADD: cvttss2si(((s * C+) * rm1 + [p] as float) * float(base)) + actual (0x14043A17F..1C4);</item>
    ''' <item>3: actual (0x14043A13F -&gt; 0x14043A17C).</item>
    ''' </list>
    ''' The handler 0x1404632D0 keeps the low 16 bits (<see cref="Guardado"/>).</summary>
    Public Function AddonIndexOp(valor1 As UInteger, funcion As Byte, paso16 As Short, actual As UShort, base As UShort, rango As Byte) As UInteger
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

    ''' <summary>What 0x1404632D0 stores in [inst+0x56]: the low 16 bits of the operation (0x14046331B..33E).</summary>
    Public Function Guardado(resultado As UInteger) As UShort
        Return CUShort(resultado And &HFFFFUI)
    End Function

    ''' <summary>The ARMO's base instance's AddonIndex: the FNAM «Base Addon Index» (TESObjectARMO::Load 0x140461E40..57 -&gt; [armo+0x2A6] =
    ''' the base instance [armo+0x250]'s +0x56), 0 when the record has no FNAM (the constructor zeroes it, 0x140461536: dword [+0x250+0x54]).
    ''' It is the request with no instance and the «base» of MUL_ADD (0x1404632F1..319: word [form-&gt;vfunc(+0x2B8)() + 0x56]).</summary>
    Public Function PedidoBase(armo As Canon.ArmoFO4) As UShort
        If armo Is Nothing OrElse Not armo.BaseAddonIndexPresente Then Return 0US
        Return armo.BaseAddonIndex
    End Function

    ''' <summary>The requested index of a worn ARMO: from its base instance (<see cref="PedidoBase"/>), each AddonIndex property (index 7) of
    ''' <paramref name="res"/> in the engine's order (0x140463930: priorities, passes, the combination and its mothers with rank 1 and every
    ''' included OMOD with its entry's rank, 0x140463981 / 0x140463CDE..D08) folded by <see cref="AddonIndexOp"/>. An empty resolution (the
    ''' skin, an ARMO without Object Template) gives the FNAM.</summary>
    Public Function PedidoAddon(armo As Canon.ArmoFO4, res As ObjectTemplateResolver.CombinationResolution) As UShort
        Dim baseIdx = PedidoBase(armo)
        Dim actual = baseIdx
        If res Is Nothing Then Return actual
        For Each x In OmodResolutionApplier.PropiedadesEnOrdenDelMotor(res, "ARMO")
            Dim p = x.Propiedad
            If p Is Nothing OrElse p.[Property] <> PropiedadAddonIndex Then Continue For
            Dim rango As Byte = 1
            If x.Include >= 0 Then
                If x.Include >= res.IncludedOmodRank.Count Then
                    Throw New InvalidOperationException($"ArmoAddonLaw.PedidoAddon: include {x.Include} has no rank (the resolution lists {res.IncludedOmodRank.Count}); every resolution carries one rank per include (OmodRankLaw)")
                End If
                rango = res.IncludedOmodRank(x.Include)
            End If
            Dim valor1 = BitConverter.SingleToUInt32Bits(Canon.CanonInterpretacion.LeerPropiedad(p).Value1)
            actual = Guardado(AddonIndexOp(valor1, p.PropertyFunctionType, Paso16(p.PropertyStep, VersionDelNodo(p.Node)), actual, baseIdx, rango))
        Next
        Return actual
    End Function

    ''' <summary>0x1404629D0 (re_pa_npc.md C.3; the skin oracle rv30_piel_addon.py motor()): over the ARMO's models in order (entries
    ''' {INDX, ARMA}, [armo+0x2A8]), only those valid for the race (0x14045EF70: <paramref name="razaOk"/>):
    ''' <list type="number">
    ''' <item>first pass (0x140462A20..8C): INDX 0 or INDX = the request -&gt; loaded; and bp = the largest INDX not above the request;</item>
    ''' <item>second pass (0x140462A93..AFF): with bp &lt;&gt; 0 and bp &lt;&gt; the request, also every valid one with INDX = bp.</item>
    ''' </list>
    ''' The ARMA in the order they are loaded (the first pass in the models' order, then the second).</summary>
    Public Function GruposCargados(modelos As IReadOnlyList(Of ARMO_AddonEntry), pedido As UShort, razaOk As Func(Of UInteger, Boolean)) As List(Of UInteger)
        Dim r As New List(Of UInteger)
        If modelos Is Nothing Then Return r
#If DEBUG Then
        ' mutant addon-grupos-viejos (NpcModelMaterialGate --actor-material-law [ot-addon] groups): the rule of before pre-S7 paso 7d
        ' (NpcMeshCollector: the models with INDX = the request, else those with the lowest INDX, and the race test after)
        If Fo4GBufferConstants.GateMutantOn("addon-grupos-viejos") Then
            Dim sel = modelos.Where(Function(m) m IsNot Nothing AndAlso CInt(m.AddonIndex) = CInt(pedido)).ToList()
            If sel.Count = 0 AndAlso modelos.Any(Function(m) m IsNot Nothing) Then
                Dim mn = modelos.Where(Function(m) m IsNot Nothing).Min(Function(m) CInt(m.AddonIndex))
                sel = modelos.Where(Function(m) m IsNot Nothing AndAlso CInt(m.AddonIndex) = mn).ToList()
            End If
            Return sel.Where(Function(m) razaOk(m.ArmaFormID)).Select(Function(m) m.ArmaFormID).ToList()
        End If
#End If
        Dim validos = modelos.Where(Function(m) m IsNot Nothing AndAlso razaOk(m.ArmaFormID)).ToList()
        Dim bp As Integer = 0
        For Each m In validos
            Dim i = CInt(m.AddonIndex)
            If i = 0 OrElse i = CInt(pedido) Then r.Add(m.ArmaFormID)
            If i <= CInt(pedido) AndAlso i > bp Then bp = i
        Next
        If bp <> 0 AndAlso bp <> CInt(pedido) Then
            For Each m In validos
                If CInt(m.AddonIndex) = bp Then r.Add(m.ArmaFormID)
            Next
        End If
        Return r
    End Function

    ''' <summary>pre-S7 paso 7e (P-RANURA, user decision of 4-dic; propuesta §2.10.13 :607, rv-86): THE SLOT PRIORITY of an ARMA for the
    ''' writer of the attach - the DNAM byte of the NPC's sex, [arma + 0x40 + sexo] (Fallout4.exe 0x140359A34..54, 0x140359A6F..7A; Skyrim SE
    ''' 0x140218D00.. with rbx = the sex), DNAM «Male Priority» / «Female Priority». <paramref name="esMujer"/> is the RAW sex of the NPC
    ''' (FO4 0x1406448B0: [npc+0x70] &amp; 1, asked again at 0x140359A39), never the animation's.</summary>
    Public Function PrioridadDeRanura(arma As Canon.IArma, esMujer As Boolean) As Integer
        If arma Is Nothing Then Return 0
        Return If(esMujer, arma.DataFemalePriority, arma.DataMalePriority)
    End Function

    ''' <summary>THE SKIN TEXTURE an ARMA hands to the writer of the attach (a TXST; 0 = none): the one of the sex whose MODEL is put on, NAM0 the man's, NAM1 the woman's - a woman takes the man's
    ''' model, and its skin with it, when the ARMA has none of hers (Skyrim SE 0x14027CE10..27, 0x14027CE4F..5A; Fallout 4 0x14045F2E6..304, 0x14045F32F). No fall from an empty one to the other sex's.
    ''' (The lists NAM2 / NAM3, a skin texture by the actor's weight, ask for more than one entry, Skyrim SE 0x14027CE70: none installed has.)</summary>
    Public Function PielDeRanura(arma As Canon.IArma, esMujer As Boolean) As UInteger
        If arma Is Nothing Then Return 0UI
        Return If(esMujer AndAlso arma.FemaleModelFilename <> "", arma.FemaleSkinTexture, arma.MaleSkinTexture)
    End Function

    ''' <summary>pre-S7 paso 7e (P-RANURA; propuesta §2.10.13 :607): THE RULE OF THE SLOT - whether the ARMA being attached takes biped slot b
    ''' from its occupant, the loop 2 of the writer of the attach, slot by slot (Fallout4.exe 0x1403597E0, 0x140359A20..85; Skyrim SE
    ''' 0x140218AE0, 0x140218D44..83): an empty slot, or the same ARMA (FO4 0x140359A6A cmp / je), is taken; with the «occupant wins by having MORE»
    ''' test on (<paramref name="chequeaMayor"/>: the caller's, by game - FO4 0x140359A2A / 0x140359A30 with its one-shot, SSE 0x140218D44)
    ''' an occupant of higher priority keeps it (FO4 0x140359A54 ja; SSE 0x140218D5F); a different priority is taken in any direction
    ''' (FO4 0x140359A7A jne); at equal priority the occupant keeps it UNLESS its NAM2, the male skin texture swap list, has entries
    ''' (<paramref name="ocupanteConSwapDePiel"/>: FO4 0x140359A7C passes edx = 0 to 0x14045FDA0, [arma + 0x1E0], the male list for both sexes;
    ''' SSE 0x140218D83 -&gt; 0x14027D200). The one seat: NpcMeshCollector.TablaDeDuenosPorSlot (the render, the outfit tournament and the
    ''' collector's sister ARMA) asks it.</summary>
    Public Function GanaLaRanura(ocupada As Boolean, mismaArma As Boolean, chequeaMayor As Boolean, prioridadOcupante As Integer,
                                 prioridadEntrante As Integer, ocupanteConSwapDePiel As Boolean) As Boolean
        If Not ocupada OrElse mismaArma Then Return True
        If chequeaMayor AndAlso prioridadOcupante > prioridadEntrante Then Return False
        If prioridadOcupante <> prioridadEntrante Then Return True
        Return ocupanteConSwapDePiel
    End Function

End Module

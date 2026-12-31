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
''' <item>the operation (<see cref="InstancePropertyLaw.OpEntera"/>): 0x1404632D0 -&gt; 0x14043A120, entire;</item>
''' <item>the groups (<see cref="GruposCargados"/>): the rule of 0x1404629D0.</item>
''' </list>
''' The slot rule (which loaded ARMA keeps each biped slot, P-RANURA) is pre-S7 paso 7e's.</summary>
Public Module ArmoAddonLaw

    ''' <summary>The AddonIndex property's index in the ARMO's handler table (0x142EE1570 + 7 * 0x30 = 0x142EE16C0 -&gt; 0x1404632D0).</summary>
    Public Const PropiedadAddonIndex As UShort = 7US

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
    ''' included OMOD with its entry's rank, InstancePropertyLaw.RangoDe) folded by <see cref="InstancePropertyLaw.OpEntera"/>. An empty resolution (the
    ''' skin, an ARMO without Object Template) gives the FNAM.</summary>
    Public Function PedidoAddon(armo As Canon.ArmoFO4, res As ObjectTemplateResolver.CombinationResolution) As UShort
        Dim baseIdx = PedidoBase(armo)
        Dim actual = baseIdx
        If res Is Nothing Then Return actual
        For Each x In OmodResolutionApplier.PropiedadesEnOrdenDelMotor(res, "ARMO")
            Dim p = x.Propiedad
            If p Is Nothing OrElse p.[Property] <> PropiedadAddonIndex Then Continue For
            Dim valor1 = BitConverter.SingleToUInt32Bits(Canon.CanonInterpretacion.LeerPropiedad(p).Value1)
            Dim paso = InstancePropertyLaw.Paso16(p.PropertyStep, InstancePropertyLaw.VersionDelNodo(p.Node))
            actual = Guardado(InstancePropertyLaw.OpEntera(valor1, p.PropertyFunctionType, paso, actual, baseIdx, InstancePropertyLaw.RangoDe(res, x.Include)))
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

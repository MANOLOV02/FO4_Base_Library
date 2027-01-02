' =====================================================================================
' LeveledListLaw - pre-S7 paso 6b (P-LVLN, rv-94; plan_implementacion.md «6b»): THE GAME'S LEVELED NPC LIST, one seat for both games.
' Transcription of C:\RE-Tooling\docs\pre_s7\rv31fo4\lvln_ley.py (validated against both exes: out\emu_lvln.txt, 0 differences; cited in
' r5_lvln_ley.md (FO4), r5_lvln_sse.md (SSE), r8_epica.md (the epic branch)):
'   FO4: 0x140317DE0 -> 0x140317630 (the list's calculation) -> 0x140319310 (one roll); no leaf -> the caller puts the default object
'        FallBackLeveledActorBase_DO (0x140309F2E; see HojaPorDefecto).
'   SSE: 0x1401E9530 -> 0x1401E90F0 -> 0x1401E8D20; no leaf -> the reference is deleted (0x1401DCEE0): «no actor».
' Two halves, the same law:
'   - Sortear: ONE concrete calculation with the game's generator (GeneradorDelJuego), in the exe's call order, run WHOLE (a «Use All» list
'     or an entry with a count keeps drawing after its first NPC: cutting earlier would shift every later draw of the resolution). The
'     result is the FIRST NPC added (the actor keeps the first, r5_lvln_ley.md §1), the path of lists by which it came (outermost first:
'     the LLKC context, FO4 0x140319310 -> 0x140316CD0) and the epic keyword the epic branch added (FO4 0x14031A2C7..2F3).
'   - HojasPosibles: the SET of first results the law can give at that level (Ley.lista), the NPC in the order of a depth-first walk of
'     the entries in the file's order, and whether «nothing» can come out.
' The data the law reads, all from the record (the xEdit schema transcribed in Canon): LVLD chance none, LVLF flags, LVLG global (FO4
' UseGlobal / SSE Global), LVLO level u16 +0, reference +4, count u16 +8, chance none u8 +0xA (FO4 only: TES5's LVLO has none), and LVSG
' (FO4, the epic chance GLOB: the exe's plugin reader takes it from any list, 0x140450D96..DB3; xEdit's schema declares it only on LVLI,
' so it is read raw; no LVLN of the corpus brings it, so the oracle's epic column is 0 everywhere: the epic branch is transcribed and
' unexercised by the corpus - an open point, to be judged with a synthetic list).
' The Settings: iLevCharLevelDifferenceMax (FO4 [0x142EE0F50], SSE [0x14207ACC0], 0 in both exes, no GMST in the corpus) and the epic ones
' (FO4 0x14031A210; exe .data values below), from the winning GMST (AjustesDelJuego, never the INI).
' The player's level of the epic level (FO4 0x140C633E0) is the session's «List level» (P-NIVEL: the one level the app has; the sonda's
' Ley(..., pl=N), sonda_paso6\sonda6.py:123).
' pre-S7 paso 6, rev6-36 (diseno\rev6_36_atuendo_ley.md; decisions pre_s7\decisiones_usuario.md:150-151): the WHOLE TESLeveledList, LVLN and
' LVLI, one seat (Calcular), transcribed from the oracle lvln_ley.py Ley.calcular, validated against both exes in unicorn (emu_lvln.py,
' rev6-36 U3). Citations «L<n>» = pre_s7\rv31fo4\d_140317630_lvlcalc.txt:<n>, «P<n>» = d_140319310_pick.txt:<n>, «A<n>» =
' pre_s7_s7\re\rev6_36\d_fo4_140318190.txt:<n>. Added to the LVLN law: the tope at the player's level (P64..70), the context of each result
' (level of the innermost roll, the epic flag, the LLKC pairs: P138..243, L200..226, L288..293), the alta with its merge (A1..229), LVLM
' (L325..362: the walk STOPS when the list's own output reaches LVLM), the owner (vfunc +0x50: ONAM of an LVLI, L52..61), COED as the
' extra's identity, the WEAP's ammo list (A202..208), «can be added» (vfunc +0x170: every TESBoundObject, out\rev6_36\vt_censo_fo4.txt),
' iLevItemLevelDifferenceMax for an LVLI (vfunc +0x48 0x1404514C0), and SSE's tope and «Special Loot» (0x1401E8D95..8EC1).
' rev6-43: a calculation also returns the forms a chosen entry brings that resolve and are neither a list nor «can be added» (the vfunc
' false), where the exe drops them, touching no roll (the outfit's «unsupported» notice). rev6-56 (revisor implementacion_paso6_r1.md:
' 326-329; re\rev6_53\re.md): a list's entries are what the game holds after LOADING (ComoLoLeeElExe: every LVLO, sorted by level as the
' alta inserts them, the count in a byte, FO4's chance none at 0 below version 0x45, the entries that do not resolve dropped with a notice);
' an entry that does not resolve never reaches the calculation. rev6-44, THE APP'S DECISION
' (pre_s7\decisiones_usuario.md:152, «Rama vacia con aviso»): a list already on the stack of the walk (it contains itself: a mod or a draft)
' is not calculated - that branch gives nothing and draws nothing, the rest goes on with the same draws - and the bar says
' «<EDID>: leveled list contains itself; the game cannot calculate it.» (the exe has no guard: FO4 0x140317630 / SSE 0x1401E90F0 call themselves
' without end, pre_s7\out\emu_lvln_rev636.txt «ciclo exe no termina»). ONE guard, <see cref="Reentra"/>, for every walk of the law.
' pre-S7 paso 6, U6b-1 / U6b-2 (diseno\rev6_36_reconocedor_rapido.md; revisor implementacion_paso6_r1.md:286-299): the body of the
' calculation is written ONCE (Evaluador), with two modes - the concrete one (Calcular / Sortear: the generator, one value per draw) and
' the recognition one (Reconocer: every class of every draw over sets of states with a memo, the cost bounded); the context is a value in
' both. rev6-50: the epic and «Special Loot» tables in a cache per load order (TablasDeLaCarga). rev6-57: every LVLO as the plugin
' reader takes it, whatever its size (LvloDelLector). rev6-58: no list ever holds 256 entries (the count wraps at reading), so SSE's
' division by the group's count in a byte is never by 0 (a Debug.Assert in PickSse; rev6-49 withdrawn, decisiones_usuario.md:154).
' =====================================================================================
Imports System.Collections.Concurrent
Imports System.Runtime.CompilerServices
Imports System.Runtime.InteropServices

Public NotInheritable Class LeveledListLaw
    Public Enum Juego
        Fallout4
        SkyrimSE
    End Enum

    ''' <summary>rev6-36: an entry's extra (COED: owner +0, global / rank +4, item condition +8), the identity 0x140271380 compares (owner,
    ''' the second field, the condition; A30..43). <see cref="Vacio"/> = no COED (0x140271210: owner 0, condition 1.0).</summary>
    Friend Structure Extra
        Public Presente As Boolean
        Public Dueno As UInteger
        Public Rango As UInteger
        Public Condicion As Single
        ''' <summary>0x1402713D0: «empty» = owner 0 and condition 1.0 (the second field is not looked at).</summary>
        Public ReadOnly Property EsVacio As Boolean
            Get
                Return Not Presente OrElse (Dueno = 0UI AndAlso Condicion = 1.0F)
            End Get
        End Property
        ''' <summary>0x140271380 equal (owner, second field, condition); an absent one is {0, 0, 1.0} (0x140271210).</summary>
        Public Function Igual(o As Extra) As Boolean
            Return Lleno().Dueno = o.Lleno().Dueno AndAlso Lleno().Rango = o.Lleno().Rango AndAlso Lleno().Condicion = o.Lleno().Condicion
        End Function
        ''' <summary>L457..458: going up, the extra travels by pointer to the element's (never null; an empty one is {0, 0, 1.0}).</summary>
        Public Function Lleno() As Extra
            If Presente Then Return Me
            Return New Extra With {.Presente = True, .Dueno = 0UI, .Rango = 0UI, .Condicion = 1.0F}
        End Function
    End Structure

    ''' <summary>An LVLO entry: level u16 +0, reference +4, count u16 +8, chance none u8 +0xA (FO4); rev6-36: its COED (the extra).</summary>
    Friend Structure Entrada
        Public Nivel As Integer
        Public Forma As UInteger
        Public Cantidad As Integer
        Public ChanceNone As Integer
        Public Extra As Extra
    End Structure

    ''' <summary>A list as the law reads it. rev6-36: an LVLI also brings LVLM, LLKC and ONAM (the owner of its results, vfunc +0x50).</summary>
    Friend NotInheritable Class Lista
        Public ChanceNone As Integer
        Public Flags As Integer
        Public [Global] As UInteger
        Public Epica As UInteger
        Public Entradas As Entrada()
        Public EsLvli As Boolean
        Public MaxCount As Integer
        Public Llkc As (Palabra As UInteger, Chance As UInteger)() = Array.Empty(Of (Palabra As UInteger, Chance As UInteger))()
        ''' <summary>vfunc +0x50 (L52..61): LVLN 0x140319E60 -> null; LVLI 0x1404514D0 -> its ONAM (a BSFixedString: equal text = equal
        ''' pointer). Nothing = null.</summary>
        Public Dueno As String
        ''' <summary>rev6-44: the record's EDID, for the cycle notice (Nothing if it has none).</summary>
        Public EditorId As String
        ''' <summary>rev6-56: the entries the reading dropped because their form does not resolve (InitComponent, FO4 0x140318880 ->
        ''' 0x140317EE0, SSE 0x1401E9D60 -> 0x1401E9610; re\rev6_53\re.md §3), in the order read: the notice of each.</summary>
        Public NoResueltas As UInteger() = Array.Empty(Of UInteger)()
    End Class

    ''' <summary>rev6-43: a form a chosen entry brings that the calculation drops (it resolves - rev6-56: the reading drops the rest - and is not a list
    ''' nor «can be added»), with the path of
    ''' lists it was met on (outermost first).</summary>
    Public NotInheritable Class Descartada
        Public ReadOnly Forma As UInteger
        Public ReadOnly Camino As IReadOnlyList(Of UInteger)
        Friend Sub New(forma As UInteger, camino As IReadOnlyList(Of UInteger))
            Me.Forma = forma : Me.Camino = camino
        End Sub
    End Class

    ''' <summary>rev6-36 / rev6-43 / rev6-44 / rev6-56: one whole calculation (<see cref="Calcular"/>): its output, the dropped forms and the
    ''' law's notices for the bar (one per list, kind and form, in the order met: a list that contained itself, rev6-44; an entry the
    ''' reading dropped, rev6-56).</summary>
    Public NotInheritable Class Calculado
        Public ReadOnly Salidas As IReadOnlyList(Of Salida)
        Public ReadOnly Descartadas As IReadOnlyList(Of Descartada)
        Public ReadOnly Avisos As IReadOnlyList(Of ResolutionNotice)
        Friend Sub New(salidas As IReadOnlyList(Of Salida), descartadas As IReadOnlyList(Of Descartada), avisos As IReadOnlyList(Of ResolutionNotice))
            Me.Salidas = salidas : Me.Descartadas = descartadas : Me.Avisos = avisos
        End Sub
    End Class

    ''' <summary>rev6-36: one result of a calculation (an element of the output array, A181..201): the form, its count, its context (the
    ''' level of the innermost roll that gave it or L of a «Use All», the epic flag, the LLKC pairs outermost first: what the Object
    ''' Template selector reads) and the path of lists by which it was first added (outermost first; the app's bookkeeping, not part of the
    ''' engine's identity). SSE has no context (re\paso6\prenda_sin_instancia\re.md §2): <see cref="ObjectTemplateSelectorLaw.Contexto.Nulo"/>.</summary>
    Public NotInheritable Class Salida
        Public ReadOnly Forma As UInteger
        Public ReadOnly Cantidad As Integer
        Public ReadOnly Contexto As ObjectTemplateSelectorLaw.Contexto
        Public ReadOnly Camino As IReadOnlyList(Of UInteger)
        Friend Sub New(forma As UInteger, cantidad As Integer, contexto As ObjectTemplateSelectorLaw.Contexto, camino As IReadOnlyList(Of UInteger))
            Me.Forma = forma : Me.Cantidad = cantidad : Me.Contexto = contexto : Me.Camino = camino
        End Sub
    End Class

    ''' <summary>One calculation of an LVLN: the first NPC (0 = none), the path of lists it came by (outermost first; empty without NPC), the
    ''' epic keywords the calculation added (0x14031A2C7..2F3, chance 100) and, rev6-37, the context of that NPC's result (the projection of
    ''' <see cref="Calcular"/>: its level is the innermost roll's, 0x14031956C, or the epic one, 0x1403193D6).</summary>
    Public NotInheritable Class Resultado
        Public ReadOnly Hoja As UInteger
        Public ReadOnly Camino As IReadOnlyList(Of UInteger)
        Public ReadOnly PalabrasEpicas As IReadOnlyList(Of UInteger)
        Public ReadOnly Contexto As ObjectTemplateSelectorLaw.Contexto
        ''' <summary>rev6-44 / rev6-56: the law's notices of the calculation (the caller puts them in the bar).</summary>
        Public ReadOnly Avisos As IReadOnlyList(Of ResolutionNotice)
        Friend Sub New(hoja As UInteger, camino As IReadOnlyList(Of UInteger), palabras As IReadOnlyList(Of UInteger), contexto As ObjectTemplateSelectorLaw.Contexto,
                       avisos As IReadOnlyList(Of ResolutionNotice))
            Me.Hoja = hoja : Me.Camino = camino : Me.PalabrasEpicas = palabras : Me.Contexto = contexto : Me.Avisos = avisos
        End Sub
    End Class

    ' FO4 0x140317630 / SSE 0x1401E90F0 rule differences (lvln_ley.py REGLA)
    Private ReadOnly _juego As Juego
    Private ReadOnly _pm As PluginManager
    Private ReadOnly _nivel As Integer
    Private ReadOnly _abrir As Func(Of UInteger, Canon.ILvln)
    Private ReadOnly _abrirLvli As Func(Of UInteger, Canon.ILvli)
    Private ReadOnly _firmaDeBorrador As Func(Of UInteger, String)
    Private ReadOnly _levDiff As Integer
    Private ReadOnly _levDiffItem As Integer
    Private ReadOnly _gmSl As Dictionary(Of String, Single)
    Private ReadOnly _kwEpica As UInteger
    Private ReadOnly _gm As Dictionary(Of String, Single)
    Private ReadOnly _iEpicKwChance As Integer
    Private ReadOnly _listas As New Dictionary(Of UInteger, Lista)
    Private ReadOnly _firmas As New Dictionary(Of UInteger, String)
    Private ReadOnly _memo As New Dictionary(Of String, HashSet(Of UInteger))

    ''' <summary>«nothing» in a set of first results (a real form is never 0).</summary>
    Private Const Vacio As UInteger = 0UI

    ''' <param name="nivel">The list level of the calculation (the session's «List level», P-NIVEL); it is also the player's level of the epic
    ''' level (FO4 0x140C633E0), of the tope (P64..70) and of SSE's «Special Loot» (0x1406797A0).</param>
    ''' <param name="abrirLvln">Where an LVLN already parsed comes from (MainForm's cache); Nothing = opened from the record.</param>
    ''' <param name="abrirLvli">rev6-36: an LVLI the PluginManager does not have or must not be read from (NPC Manager's drafts,
    ''' OutfitResolver.LeveledListResolver); asked first; Nothing = the record.</param>
    ''' <param name="firmaDeBorrador">rev6-36: the signature of a form the PluginManager does not have (an ARMO draft), for «can be
    ''' added»; Nothing = none.</param>
    Public Sub New(pm As PluginManager, juego As Juego, nivel As Integer, Optional abrirLvln As Func(Of UInteger, Canon.ILvln) = Nothing,
                   Optional abrirLvli As Func(Of UInteger, Canon.ILvli) = Nothing, Optional firmaDeBorrador As Func(Of UInteger, String) = Nothing)
        _pm = pm : _juego = juego : _nivel = nivel : _abrir = abrirLvln : _abrirLvli = abrirLvli : _firmaDeBorrador = firmaDeBorrador
        ' iLevCharLevelDifferenceMax: FO4 0x140451020 -> [0x142EE0F50], SSE 0x140271820 -> [0x14207ACC0]; 0 in both exes (r5_lvln_ley.md:25,
        ' r5_lvln_sse.md:27)
        _levDiff = AjustesDelJuego.SettingEntero(pm, "iLevCharLevelDifferenceMax", 0)
        ' rev6-36: an LVLI's vfunc +0x48 reads iLevItemLevelDifferenceMax (FO4 0x1404514C0 -> [0x142EE0FB0], SSE 0x140272110 ->
        ' [0x14207ACE8]; 0 in both exes, out\rev6_36: re\rev6_36\scripts\nm.py)
        _levDiffItem = AjustesDelJuego.SettingEntero(pm, "iLevItemLevelDifferenceMax", 0)
        _gmSl = New Dictionary(Of String, Single)(StringComparer.Ordinal)
        If juego = Juego.SkyrimSE Then
            ' rev6-36: «Special Loot» (LVLF 0x08), 0x1401E8DC4..8E4A; the exe's .data values (out\rev6_36\sse_special_loot_settings.txt)
            For Each st In {("fSpecialLootMinZoneLevelMult", 0.5F), ("fSpecialLootMinPCLevelMult", 0.5F), ("fSpecialLootMinPCLevelBase", 0.0F),
                            ("fSpecialLootMinZoneLevelBase", 0.0F), ("fSpecialLootMaxPCLevelMult", 1.0F), ("fSpecialLootMaxPCLevelBase", 0.0F),
                            ("fSpecialLootMaxZoneLevelBase", 0.0F), ("fSpecialLootMaxZoneLevelMult", 1.5F), ("fSpecialLootWeighting", 4.0F)}
                _gmSl(st.Item1) = AjustesDelJuego.SettingFlotante(pm, st.Item1, st.Item2)
            Next
        End If
        _gm = New Dictionary(Of String, Single)(StringComparer.Ordinal)
        If juego = Juego.Fallout4 Then
            ' 0x14031A210's Settings, the exe's .data values (lvln_ley.py EPICA_EXE; Fallout4.esm's GMST 03F1E7 / 05F42C override two)
            For Each s In {("fEpicLootMinZoneLevelMult", 0.5F), ("fEpicLootMinPCLevelMult", 0.5F), ("fEpicLootMinPCLevelBase", 0.0F),
                           ("fEpicLootMinZoneLevelBase", 0.0F), ("fEpicLootMaxPCLevelMult", 1.0F), ("fEpicLootMaxPCLevelBase", 0.0F),
                           ("fEpicLootMaxZoneLevelBase", 0.0F), ("fEpicLootMaxZoneLevelMult", 1.5F), ("fEpicLootWeighting", 4.0F)}
                _gm(s.Item1) = AjustesDelJuego.SettingFlotante(pm, s.Item1, s.Item2)
            Next
            _iEpicKwChance = AjustesDelJuego.SettingEntero(pm, "iEpicLootEpicKeywordChance", 20)   ' 0x142EDCC40
            ' EpicLootEpicKeyword ([0x1430EBF70], registered as a KYWD at 0x14006A64B..65C)
            _kwEpica = AjustesDelJuego.ObjetoPorDefecto(pm, "EpicLootEpicKeyword", "KYWD")
        End If
    End Sub

    ''' <summary>The game of a list record (its Canon class: the schema of its game).</summary>
    Public Shared Function JuegoDe(lvln As Canon.ILvln) As Juego
        Return If(TypeOf lvln Is Canon.LvlnSSE, Juego.SkyrimSE, Juego.Fallout4)
    End Function

    ''' <summary>FO4: the default object the spawn puts when the lists give no leaf (0x140309F2E: FallBackLeveledActorBase_DO, registered as
    ''' an NPC_ at 0x140069E9B..EAC); SSE: 0, «no actor» (the reference is deleted, 0x1401DCEE0).</summary>
    Public Shared Function HojaPorDefecto(pm As PluginManager, juego As Juego) As UInteger
        If juego = Juego.SkyrimSE Then Return 0UI
        Return AjustesDelJuego.ObjetoPorDefecto(pm, "FallBackLeveledActorBase_DO", "NPC_")
    End Function

    ''' <summary>pre-S7 paso 6c (rv-83): the game of the session's load order (Config_App), for the callers that hold no list record yet.
    ''' The ONE place that maps the session's game to the law's rule (MainForm's names row, the leaf without a screen, the Tools).</summary>
    Public Shared Function JuegoDeLaSesion() As Juego
        Return If(Config_App.Current IsNot Nothing AndAlso Config_App.Current.Game = Config_App.Game_Enum.Skyrim, Juego.SkyrimSE, Juego.Fallout4)
    End Function

    ''' <summary>pre-S7 paso 6c (rv-83, «lo que puede salir»): <see cref="HojasPosibles"/> of the session's game at level
    ''' <paramref name="nivel"/>, as a list -> leaves function with its memo (one law instance; the memo lives as long as the delegate: the
    ''' caller decides its freshness, one pass). The ONE place every «can come out» site of the app and the Tools asks.</summary>
    Public Shared Function HojasPosiblesPorLista(pm As PluginManager, nivel As Integer,
                                                 Optional abrirLvln As Func(Of UInteger, Canon.ILvln) = Nothing) As Func(Of UInteger, List(Of UInteger))
        Dim ley As New LeveledListLaw(pm, JuegoDeLaSesion(), nivel, abrirLvln)
        Dim memo As New Dictionary(Of UInteger, List(Of UInteger))
        Return Function(lista As UInteger) As List(Of UInteger)
                   Dim hs As List(Of UInteger) = Nothing
                   If Not memo.TryGetValue(lista, hs) Then
                       hs = ley.HojasPosibles(lista).Hojas
                       memo(lista) = hs
                   End If
                   Return hs
               End Function
    End Function

    ''' <summary>pre-S7 paso 6d (rv-83, the leaf without a screen; decision of 5-dic: List level 1): the FIRST NPC <see cref="HojasPosibles"/>
    ''' gives at the law's level (the depth-first file order); if the list can give no NPC at that level, what the spawn puts
    ''' (<see cref="HojaPorDefecto"/>: FO4 the default object, 0x140309F2E; SSE 0, «no actor», 0x1401DCEE0). 0 if <paramref name="lista"/>
    ''' is not a readable LVLN (the chain walker treats it as unreadable, as before).</summary>
    Public Function PrimeraHoja(lista As UInteger) As UInteger
        If ListaDe(lista) Is Nothing Then Return 0UI
        Dim hs = HojasPosibles(lista).Hojas
        If hs.Count > 0 Then Return hs(0)
        Return HojaPorDefecto(_pm, _juego)
    End Function

    ' ------------------------------------------------------------------------------------------------------------ the records
    Private Function Firma(fid As UInteger) As String
        Dim f As String = Nothing
        If _firmas.TryGetValue(fid, f) Then Return f
        ' rev6-36: a draft first (it lives only in memory; OutfitResolver's armoResolver / leveledResolver, as before)
        If fid <> 0UI AndAlso _abrirLvli IsNot Nothing AndAlso _abrirLvli(fid) IsNot Nothing Then
            f = "LVLI"
        ElseIf fid <> 0UI AndAlso _firmaDeBorrador IsNot Nothing Then
            f = _firmaDeBorrador(fid)
        End If
        If String.IsNullOrEmpty(f) Then
            Dim r = If(fid = 0UI, Nothing, _pm.GetRecord(fid))
            f = If(r Is Nothing, "", r.Header.Signature)
        End If
        _firmas(fid) = f
        Return f
    End Function

    ''' <summary>rev6-36: «can be added» (FO4 vfunc +0x170, L154..158 / L281..285 / L402..406; SSE +0x138, 0x1401E9296): TRUE
    ''' (FO4 0x140262650 / SSE 0x1401468A0) for every TESBoundObject class, FALSE (FO4 0x140267600 / SSE 0x14014C8E0) for the rest of TESForm - the closed census of every
    ''' class of the exe (pre_s7_s7\out\rev6_36\vt_censo_fo4.txt, vt_censo_sse.txt; re\rev6_36\scripts\vt_censo.py), by each class's record
    ''' signature. Lists are recursed before this is asked.</summary>
    Private Function Agregable(fid As UInteger) As Boolean
        Return FirmasAgregables(_juego).Contains(Firma(fid))
    End Function

    ''' <summary>The record signatures whose forms «can be added» (TESBoundObject) in <paramref name="juego"/>: the one table, for the law
    ''' and for whoever must load those records to ask it (the gates).</summary>
    Public Shared Function FirmasAgregables(juego As Juego) As IReadOnlyCollection(Of String)
        Return If(juego = Juego.Fallout4, AgregablesFo4, AgregablesSse)
    End Function

    ''' <summary>The TESBoundObject signatures of FO4 (vt_censo_fo4.txt: AlchemyItem, BGSAcousticSpace, BGSAddonNode, BGSArtObject,
    ''' BGSBendableSpline, BGSComponent, BGSDualCastData, BGSExplosion, BGSHazard, BGSIdleMarker, BGSMovableStatic, BGSNote, BGSProjectile,
    ''' BGSStaticCollection, BGSTalkingActivator, BGSTerminal, BGSTextureSet, EnchantmentItem, IngredientItem, ScrollItem, SpellItem,
    ''' TESAmmo, TESFlora, TESFurniture, TESGrass, TESKey, TESNPC, TESObjectACTI/ARMO/BOOK/CONT/DOOR/LIGH/MISC/STAT/TREE/WEAP, TESSoulGem,
    ''' TESSound; the lists are recursed first).</summary>
    Private Shared ReadOnly AgregablesFo4 As New HashSet(Of String)(StringComparer.Ordinal) From {
        "ALCH", "ASPC", "ADDN", "ARTO", "BNDS", "CMPO", "DUAL", "EXPL", "HAZD", "IDLM", "MSTT", "NOTE", "PROJ", "SCOL", "TACT", "TERM", "TXST",
        "ENCH", "INGR", "SCRL", "SPEL", "AMMO", "FLOR", "FURN", "GRAS", "KEYM", "NPC_", "ACTI", "ARMO", "BOOK", "CONT", "DOOR", "LIGH", "MISC",
        "STAT", "TREE", "WEAP", "SLGM", "SOUN"}
    ''' <summary>The TESBoundObject signatures of SSE (vt_censo_sse.txt: the same classes as FO4 less BGSBendableSpline, BGSComponent,
    ''' BGSMovableStatic and BGSTerminal, plus BGSApparatus).</summary>
    Private Shared ReadOnly AgregablesSse As New HashSet(Of String)(StringComparer.Ordinal) From {
        "ALCH", "ASPC", "ADDN", "APPA", "ARTO", "DUAL", "EXPL", "HAZD", "IDLM", "NOTE", "PROJ", "SCOL", "TACT", "TXST", "ENCH", "INGR", "SCRL",
        "SPEL", "AMMO", "FLOR", "FURN", "GRAS", "KEYM", "NPC_", "ACTI", "ARMO", "BOOK", "CONT", "DOOR", "LIGH", "MISC", "STAT", "TREE", "WEAP",
        "SLGM", "SOUN"}

    Private Function EsNpc(fid As UInteger) As Boolean
        Return Firma(fid) = "NPC_"
    End Function

    Private Function EsLista(fid As UInteger) As Boolean
        Return ListaDe(fid) IsNot Nothing
    End Function

    ''' <summary>The list as the law reads it, or Nothing if <paramref name="fid"/> is not a readable LVLN or LVLI (rev6-36).</summary>
    Friend Function ListaDe(fid As UInteger) As Lista
        Dim l As Lista = Nothing
        If _listas.TryGetValue(fid, l) Then Return l
        If Firma(fid) = "LVLI" Then
            l = ListaDeLvli(fid)
            _listas(fid) = l
            Return l
        End If
        Dim c As Canon.ILvln = Nothing
        If Firma(fid) = "LVLN" Then
            If _abrir IsNot Nothing Then c = _abrir(fid)
            If c Is Nothing Then
                Try
                    c = Canon.CanonRecords.Lvln(_pm.GetRecord(fid), _pm)
                Catch
                    c = Nothing
                End Try
            End If
        End If
        If c IsNot Nothing Then
            l = New Lista With {.ChanceNone = c.ChanceNone, .Flags = c.Flags, .EditorId = c.EditorID}
            Dim fo4 = TryCast(c, Canon.LvlnFO4)
            Dim sse = TryCast(c, Canon.LvlnSSE)
            If fo4 IsNot Nothing AndAlso fo4.UseGlobalPresente Then l.Global = fo4.UseGlobal
            If sse IsNot Nothing AndAlso sse.GlobalPresente Then l.Global = sse.Global
            Dim rec = _pm.GetRecord(fid)            ' an LVLN is always a record here (MainForm's cache or the PluginManager)
            If fo4 IsNot Nothing Then
                ' rev6-36: LVLM (MaxCount, byte [comp+0x2C]: «Use All» stops at it, L325..362) and LLKC (raw: Canon's LVLN view does not
                ' expose it; [comp+0x10], P156..180 / 0x140317270) - the same component as an LVLI's. 0 LVLN of the corpus bring LVLM.
                If fo4.MaxCountPresente Then l.MaxCount = fo4.MaxCount
                l.Llkc = ObjectTemplateSelectorLaw.LlkcDe(rec, _pm).ToArray()
                ' LVSG (the epic chance GLOB): the plugin reader puts ANY list that brings it in the map list -> GLOB (0x140450D96..DB3 ->
                ' 0x140317210; r5_lvln_ley.md §1 «0x140319310» 2: «corre en cualquier LVLN que traiga LVSG»). xEdit's schema declares it
                ' only on LVLI, so it is read raw from the record: a FormID in the record's plugin space. 0 in the corpus's LVLN.
                Dim lvsg = If(rec Is Nothing, Nothing, rec.GetSubrecord("LVSG"))
                If lvsg.HasValue AndAlso lvsg.Value.Data IsNot Nothing AndAlso lvsg.Value.Data.Length >= 4 Then
                    l.Epica = _pm.ResolveReferencedFormID(rec.SourcePluginName, BitConverter.ToUInt32(lvsg.Value.Data, 0))
                End If
            End If
            ' rev6-57: the entries from the record's BYTES
            Dim subs As IList(Of SubrecordData) = If(rec Is Nothing, Array.Empty(Of SubrecordData)(), rec.Subrecords)
            ComoLoLeeElExe(l, subs, ResolvedorDelRegistro(rec), ReservadasDelRegistro(subs), DirectCast(c, Canon.CanonView).Context.FormVersion)
        End If
        _listas(fid) = l
        Return l
    End Function

    ''' <summary>rev6-36: an LVLI as the law reads it (the xEdit schema in Canon: LVLD, LVLF, LVLG (FO4 UseGlobal / SSE Global), LVLM
    ''' (MaxCount, byte [comp+0x2C]), LVSG (EpicLootChance), LLKC (FilterKeywordChances, [comp+0x10]), ONAM (OverrideName), LVLO with its chance
    ''' none and COED); a draft by <c>abrirLvli</c> first.</summary>
    Private Function ListaDeLvli(fid As UInteger) As Lista
        Dim c As Canon.ILvli = Nothing
        If _abrirLvli IsNot Nothing Then c = _abrirLvli(fid)
        Dim borrador = c IsNot Nothing
        If c Is Nothing Then
            Try
                Dim rec = _pm.GetRecord(fid)
                If rec IsNot Nothing AndAlso rec.Header.Signature = "LVLI" Then c = Canon.CanonRecords.Lvli(rec, _pm)
            Catch
                c = Nothing
            End Try
        End If
        If c Is Nothing Then Return Nothing
        Dim l As New Lista With {.ChanceNone = c.ChanceNone, .Flags = c.Flags, .EsLvli = True, .EditorId = c.EditorID}
        Dim fo4 = TryCast(c, Canon.LvliFO4)
        Dim sse = TryCast(c, Canon.LvliSSE)
        If fo4 IsNot Nothing Then
            If fo4.UseGlobalPresente Then l.Global = fo4.UseGlobal
            If fo4.EpicLootChancePresente Then l.Epica = fo4.EpicLootChance
            If fo4.MaxCountPresente Then l.MaxCount = fo4.MaxCount
            If fo4.OverrideNamePresente AndAlso Not String.IsNullOrEmpty(fo4.OverrideName) Then l.Dueno = fo4.OverrideName
            l.Llkc = fo4.FilterKeywordChances.Select(Function(x) (x.FilterKeyword, x.FilterChance)).ToArray()
        End If
        If sse IsNot Nothing AndAlso sse.GlobalPresente Then l.Global = sse.Global
        Dim version = DirectCast(c, Canon.CanonView).Context.FormVersion
        If borrador Then
            ' a draft is read as the game will read it once saved (rev6-57): the bytes the writer emits for its entries (SaveNpcEspWriter
            ' writes the record from its tree, LvliRecordEntry.Record; every LVLO and COED by WbSubrecordDef.Emit), its LLCT the writer's
            ' (WbWriter.SyncCounters, WbWriter.vb:125-145: the count of entries, emitted u8 by the schema, WbSchemaGen_FO4.vb:1736) and its
            ' version the one SaveNpcEspWriter writes (its context's, SaveNpcEspWriter.vb:1395-1400). The tree's references are already in
            ' the load order's space (the draft's tree is normalized, Borradores.ExigirPluginsNormalizados), so they are read as they are.
            Dim subs = BytesDelBorrador(c)
            ComoLoLeeElExe(l, subs, Function(x) x, c.LeveledListEntries.Count And &HFF, version)
        Else
            Dim rec = _pm.GetRecord(fid)
            ComoLoLeeElExe(l, rec.Subrecords, ResolvedorDelRegistro(rec), ReservadasDelRegistro(rec.Subrecords), version)
        End If
        Return l
    End Function

    ''' <summary>rev6-56 (re\rev6_53\re.md §1): the LLCT the plugin reader honours - it reserves its count of empty entries ONLY while the
    ''' list has no array yet (FO4 0x140450B6D..B79 `cmp qword [r15+0x80], 0` / `jne`; SSE 0x1402713F3), so only an LLCT read before every
    ''' LVLO and every other LLCT counts (with 0 the array is still created: FO4 0x140450BDB..BEB -> 0x140450E7B..E7F); its value is ONE byte
    ''' (FO4 0x140450B75 `movzx esi, byte [rbp+0x30]`). 0 when the record brings none before its first LVLO.</summary>
    Private Shared Function ReservadasDelRegistro(subs As IList(Of SubrecordData)) As Integer
        For Each s In subs
            If s.Signature = "LVLO" Then Return 0
            If s.Signature = "LLCT" Then Return If(s.Data IsNot Nothing AndAlso s.Data.Length >= 1, CInt(s.Data(0)), 0)
        Next
        Return 0
    End Function

    ''' <summary>rev6-57: a record's FormID as the game finds it - InitComponent maps the entry's FormID with the masters of ITS file
    ''' (0x1403136E0) before looking it up (0x140311B80); the app's one translation of a reference of a record to the load order's space is
    ''' <see cref="PluginManager.ResolveReferencedFormID"/> (PluginManager.vb:622-641, the same law that normalizes a Canon tree). 0 stays 0.</summary>
    Private Function ResolvedorDelRegistro(rec As PluginRecord) As Func(Of UInteger, UInteger)
        Dim plugin = If(rec Is Nothing, Nothing, rec.SourcePluginName)
        Return Function(x As UInteger) _pm.ResolveReferencedFormID(plugin, x)
    End Function

    ''' <summary>rev6-57: the LVLO and COED of a draft as SaveNpcEspWriter will write them: each subrecord of each entry emitted by its own
    ''' definition (WbMemberDef.Emit -> WbSubrecordDef.Emit, WbMemberDefs.vb: the parsed members AND the «Undescribed bytes» of a subrecord
    ''' shorter or longer than its declaration, so a draft copied from a record (LeveledListDraft.Edicion) keeps that record's bytes; an
    ''' entry the editor adds is created whole, WbEdit.AgregarElemento -> WbStructDef.CreateDefault: 12 bytes), read back by the plugin
    ''' reader (PluginReader.ParseSubrecords). Read-only: nothing in the draft's tree is written (WbWriter.EmitBody would sync its
    ''' counters).</summary>
    Private Shared Function BytesDelBorrador(c As Canon.ILvli) As IList(Of SubrecordData)
        Dim ctx = DirectCast(c, Canon.CanonView).Context
        Using ms As New IO.MemoryStream()
            Using bw As New IO.BinaryWriter(ms)
                For Each e In c.LeveledListEntries
                    For Each sr In e.Node.Children
                        DirectCast(sr.Def, Canon.WbMemberDef).Emit(sr, bw, ctx)
                    Next
                Next
            End Using
            Return PluginReader.ParseSubrecords(ms.ToArray())
        End Using
    End Function

    ''' <summary>rev6-57 (revisor implementacion_paso6_r1.md:337): one LVLO as the plugin reader takes it, WHATEVER its size: the caller
    ''' zeroes a 12-byte buffer (FO4 0x140450EA9..EB6, LVLI 0x1404519DA..9E7; SSE 0x140271679..67F) and the subrecord reader (FO4
    ''' 0x1402F89F0, SSE 0x1401CDD10) copies the subrecord into it: size 0 nothing (FO4 0x1402F8A06..A16), size above 12 only 11 bytes and a 0
    ''' in the last (FO4 0x1402F8A79..A94), else all of it (FO4 0x1402F8B4D..B79); the rest stays 0. Then level u16 +0, FormID +4, count u16 +8 and
    ''' (FO4 only) chance none u8 +0xA (0x140450EC2..EE6; SSE 0x1402716BC..6D2 passes no chance none). So an LVLO of 8 bytes has count 0,
    ''' one of 9 the count of its byte 8, and one under 8 bytes its level and a partial or zero FormID - added all the same
    ''' (pre_s7\out\emu_lectura.txt, class g: 0 differences against both exes). <paramref name="crudo"/> = the FormID as written.</summary>
    Private Function LvloDelLector(datos As Byte(), ByRef crudo As UInteger) As Entrada
        Dim b = BufferDelLectorDeLvlo(datos)
        crudo = BitConverter.ToUInt32(b, 4)
        Return New Entrada With {.Nivel = BitConverter.ToUInt16(b, 0), .Cantidad = BitConverter.ToUInt16(b, 8),
                                 .ChanceNone = If(_juego = Juego.Fallout4, CInt(b(10)), 0)}
    End Function

    ''' <summary>rev6-57: the 12 bytes the plugin reader leaves for one LVLO, WHATEVER its size (the caller's zeroed buffer, FO4
    ''' 0x140450EA9..EB6, LVLI 0x1404519DA..9E7, SSE 0x140271679..67F; the subrecord reader FO4 0x1402F89F0, SSE 0x1401CDD10): size 0
    ''' nothing (FO4 0x1402F8A06..A16), size above 12 only 11 bytes and a 0 in the last (FO4 0x1402F8A79..A94), else all of it (FO4 0x1402F8B4D..B79);
    ''' the rest stays 0. THE ONE PLACE: <see cref="LvloDelLector"/> reads the entry from it, and the user's decision of 11-dic
    ''' (pre_s7\decisiones_usuario.md:157, «Guardar como la lee el juego») makes LeveledListDraft.Edicion write a draft's LVLO as these 12
    ''' bytes. The FormID at +4 is still the one AS WRITTEN (the file's master space).</summary>
    Public Shared Function BufferDelLectorDeLvlo(datos As Byte()) As Byte()
        Dim b(11) As Byte
        If datos IsNot Nothing Then Array.Copy(datos, b, If(datos.Length > 12, 11, datos.Length))
        Return b
    End Function

    ''' <summary>rev6-57: a COED as the format declares it (xEdit's schema, WbSchemaGen_FO4.vb:1719/1737, WbSchemaGen_TES5.vb:1611/1627:
    ''' Owner FormID +0; +4 the union decided by the owner, WbDecidersImpl.ItemExtraDataOwner (WbDecidersImpl.vb:214-231) - an NPC_ owner a
    ''' Global Variable FormID, a FACT owner a Required Rank s32, any other unused; Item Condition float +8), each field only if its bytes
    ''' are there (a COED under 4 bytes brings none: no extra), the condition 1.0 when absent (FO4 0x140271210). The values the law took from
    ''' the Canon view until rev6-57, now from the same bytes the LVLO is read from.</summary>
    Private Function ExtraDelCoed(datos As Byte(), resolver As Func(Of UInteger, UInteger)) As Extra
        If datos Is Nothing OrElse datos.Length < 4 Then Return New Extra()
        Dim x As New Extra With {.Presente = True, .Dueno = resolver(BitConverter.ToUInt32(datos, 0)), .Condicion = 1.0F}
        If datos.Length >= 8 Then
            Dim f = If(x.Dueno = 0UI, "", Firma(x.Dueno))
            If f = "NPC_" Then x.Rango = resolver(BitConverter.ToUInt32(datos, 4))
            If f = "FACT" Then x.Rango = BitConverter.ToUInt32(datos, 4)
        End If
        If datos.Length >= 12 Then x.Condicion = BitConverter.ToSingle(datos, 8)
        Return x
    End Function

    ''' <summary>An entry while the list is read: what the alta wrote and the FormID as written (the alta and InitComponent look at that
    ''' one: a hole is FormID 0).</summary>
    Private NotInheritable Class Leida
        Public Entrada As Entrada
        Public Crudo As UInteger
    End Class

    ''' <summary>rev6-56 (re\rev6_53\re.md §1-§3; revisor implementacion_paso6_r1.md:326-329) and rev6-57 (:337): THE ONE PLACE a list's
    ''' entries become what the game holds after loading, for every list the law reads (LVLN, LVLI, drafts), from the BYTES of its
    ''' subrecords in the file's order (<paramref name="subs"/>: the record's, or the ones a draft's writer emits); <paramref name="resolver"/>
    ''' takes a FormID as written to the load order's space, <paramref name="reservadas"/> is the LLCT the reader honours and
    ''' <paramref name="version"/> the record header's Form Version (u16 at +0x14, RecordHeader.Version, PluginStructures.vb:163/185; the
    ''' view's Context.FormVersion, CanonBridge.vb:28).
    ''' <list type="number">
    ''' <item>Every LVLO through the reader's buffer (<see cref="LvloDelLector"/>). FO4: the reader puts the entry's chance none at 0 when
    ''' the record's version is below 0x45 (0x140450ECA..EDB `cmp word [r13+0x2B0], 0x45` / `cmovb edx, r14d`; LVLI 0x1404519FB..A0C).</item>
    ''' <item>Every LVLO is added (no counter against LLCT) by the alta (FO4 0x1403173A0, SSE 0x1401E8A60, the same code): it walks the
    ''' entries 0 .. count-1 and stops at the first of HIGHER level (FO4 0x140317418..41E) or the first whose FormID is 0 (FO4 0x140317420..425); at
    ''' a FormID 0 it writes in place (FO4 0x1403174BE -> 0x1403174CB..513), else it inserts there and the count, ONE byte, goes up
    ''' (FO4 0x1403175E5 `inc byte [r14+0x29]`; SSE 0x1401E8CB7): the array is sorted by level, stable. The 256th entry takes the count to 0:
    ''' the list is left with no entries and the next alta starts a new array of one (FO4 0x140317521..555).</item>
    ''' <item>A COED hangs its extra on the entry the last alta returned (FO4 0x140450EF9 keeps it, 0x140450F05..F7B; SSE 0x1402716D7,
    ''' 0x1402716E3..; <see cref="ExtraDelCoed"/>).</item>
    ''' <item>InitComponent drops every entry whose form does not resolve (FO4 0x140318880: 0x1403136E0 + 0x140311B80, 0x14031894E..99D,
    ''' then 0x140317EE0 keeps the others in their order; SSE 0x1401E9D60 -> 0x1401E9610). «Resolves» in the app = the form is in the load
    ''' order or the drafts' resolver knows it (<see cref="Firma"/>; revisor :329). A reserved entry never filled has FormID 0: dropped too,
    ''' without a notice (the record declares no form there).</item></list></summary>
    Private Sub ComoLoLeeElExe(l As Lista, subs As IList(Of SubrecordData), resolver As Func(Of UInteger, UInteger), reservadas As Integer,
                               version As Integer)
        Dim arr As New List(Of Leida)
        For i = 1 To reservadas : arr.Add(New Leida()) : Next           ' the reader's memset: level 0, FormID 0 (0x140450E7B..E8F)
        Dim ultima As Leida = Nothing
        For Each s In subs
            If s.Signature = "COED" Then
                If ultima IsNot Nothing Then ultima.Entrada.Extra = ExtraDelCoed(s.Data, resolver)
                Continue For
            End If
            If s.Signature <> "LVLO" Then Continue For
            Dim crudo As UInteger
            Dim en = LvloDelLector(s.Data, crudo)
            en.Forma = If(crudo = 0UI, 0UI, resolver(crudo))
            If _juego = Juego.Fallout4 AndAlso version < &H45 Then en.ChanceNone = 0
            Dim nueva As New Leida With {.Entrada = en, .Crudo = crudo}
            Dim i = 0
            While i < arr.Count AndAlso arr(i).Entrada.Nivel <= en.Nivel AndAlso arr(i).Crudo <> 0UI
                i += 1
            End While
            If i < arr.Count AndAlso arr(i).Entrada.Nivel <= en.Nivel Then
                arr(i) = nueva                                             ' an entry with FormID 0: written in place
            Else
                arr.Insert(i, nueva)
                If arr.Count = 256 Then arr.Clear()                        ' the count byte 255 -> 0
            End If
            ultima = nueva
        Next
        Dim quedan As New List(Of Entrada), noResueltas As New List(Of UInteger)
        For Each x In arr
            If x.Crudo = 0UI Then Continue For
            If Firma(x.Entrada.Forma) <> "" Then
                quedan.Add(x.Entrada)
            Else
                noResueltas.Add(x.Entrada.Forma)
            End If
        Next
        l.Entradas = quedan.ToArray()
        l.NoResueltas = noResueltas.ToArray()
    End Sub

    ' ------------------------------------------------------------------------------------------------------------ arithmetic of the exe
    ''' <summary>cvttss2si r32: truncation toward 0; NaN or outside [-2^31, 2^31) -> 0x80000000.</summary>
    Private Shared Function Cvtt(x As Single) As Integer
        If Single.IsNaN(x) OrElse x >= 2147483648.0F OrElse x < -2147483648.0F Then Return Integer.MinValue
        Return CInt(Math.Truncate(CDbl(x)))
    End Function

    ''' <summary>cvttss2si r64: truncation toward 0; NaN or outside [-2^63, 2^63) -> 0x8000000000000000.</summary>
    Private Shared Function Cvtt64(x As Single) As Long
        If Single.IsNaN(x) OrElse x >= 9.223372E+18F OrElse x < -9.223372E+18F Then Return Long.MinValue
        Return CLng(Math.Truncate(CDbl(x)))
    End Function

    ''' <summary>ucrtbase!powf: the exe calls it through its IAT (0x1422C47F8 = jmp [IAT] -> ucrtbase!powf). The power in double rounded to
    ''' float differs from it by 1 ulp in 1.511 of the 2^24 values of Flt() with weight 4 (lvln_ley.py:59-73), so the CRT itself is called.</summary>
    <DllImport("ucrtbase.dll", CallingConvention:=CallingConvention.Cdecl, EntryPoint:="powf")>
    Private Shared Function PowfCrt(x As Single, y As Single) As Single
    End Function

    ''' <summary>The list's chance none (vfunc «GetChanceNone»: the LVLG GLOB's value through cvttss2si if it exists, else LVLD; FO4
    ''' 0x1403170A0, SSE 0x1401E8880); the callers use only the low BYTE (FO4 0x14031934A / 0x14031791B, SSE 0x1401E8D5C / 0x1401E92FC).</summary>
    Private Function ChanceNoneDe(d As Lista) As Integer
        If d.Global <> 0UI Then
            Dim v = ValorDeGlobal(d.Global)
            If v.HasValue Then Return Cvtt(v.Value) And &HFF
        End If
        Return d.ChanceNone And &HFF
    End Function

    ''' <summary>The eligible group of ONE roll (FO4 0x140319461..4C9 = SSE 0x1401E8F30..8FAC), mode 0; N is the roll's level (epic or with
    ''' the tope). The lower bound r9 (FO4 0x140319401..42B): with «all levels» the CALL's N - the list's level difference Setting (rev6-36: ebx =
    ''' movzx di, P32, 'sub ebx, eax' P82; SSE 0x1401E8EE9), or -1 if that Setting is 0; else the roll's N (P72).</summary>
    Private Function Grupo(d As Lista, n As Integer, nLlamada As Integer) As (Primera As Integer, Cuantas As Integer)
        Dim ents = d.Entradas, flags = d.Flags
        Dim esi = n
        Dim levDiff = If(d.EsLvli, _levDiffItem, _levDiff)            ' vfunc +0x48: LVLN 0x140451020, LVLI 0x1404514C0 (P79..81)
        Dim r9 As Integer = If((flags And 1) <> 0, If(levDiff <> 0, nLlamada - levDiff, -1), n)
        Dim r8 = 0, edi = -1, bl = 1
        Dim r10 = False
        For dl = 0 To ents.Length - 1
            Dim lvl = ents(dl).Nivel
            If lvl > esi Then Exit For
            If lvl <= r8 Then bl += 1 : Continue For
            If r8 <> 0 AndAlso r10 Then bl += 1 : Continue For
            r10 = r10 OrElse lvl >= r9
            bl = 1 : edi = dl : r8 = lvl
        Next
        If edi < 0 Then Return (-1, 0)
        Return (edi, bl)
    End Function

    ''' <summary>0x14031A210: the epic level with the player's level pl, the list's level n and u = Flt(); float32 in the exe's order
    ''' (0x14031A21A..2C1); powf 0x1422C47F8. rev6-36: SSE's «Special Loot» level is the same computation with its own Settings
    ''' (0x1401E8DC4..8EA0: <paramref name="gm"/> = _gmSl, prefix fSpecialLoot) and u = f32(u32) * 2^-32.</summary>
    Private Shared Function NivelEpico(gm As Dictionary(Of String, Single), prefijo As String, pl As Integer, n As Integer, u As Single) As Integer
        Dim x2 As Single = CSng(n), x1 As Single = CSng(pl)
        Dim x0 As Single = gm(prefijo & "MinZoneLevelMult") * x2
        Dim x8 As Single = gm(prefijo & "MinPCLevelMult") * x1
        Dim x7 As Single = gm(prefijo & "MaxPCLevelMult") * x1
        x8 = x8 + gm(prefijo & "MinPCLevelBase") : x7 = x7 + gm(prefijo & "MaxPCLevelBase")
        x8 = x8 + gm(prefijo & "MinZoneLevelBase") : x7 = x7 + gm(prefijo & "MaxZoneLevelBase")
        x8 = x8 + x0
        Dim xm As Single = gm(prefijo & "MaxZoneLevelMult") * x2
        x7 = x7 + xm
        Dim p As Single = PowfCrt(u, gm(prefijo & "Weighting"))
        Dim d As Single = x7 - x8
        Dim pd As Single = p * d
        Return Cvtt(pd + x8)
    End Function

    ''' <summary>pre-S7 paso 6e: the values <see cref="HojasConOtroValorDeGlobal"/> gives some globals of the chain (GLOB -> value) in ONE
    ''' instance of the law; Nothing = every global with its value at the start of a game.</summary>
    Private _globales As IReadOnlyDictionary(Of UInteger, Single)

    ''' <summary>THE ONE PLACE the law reads a global's value (LVLG FO4 0x1403170A0 / SSE 0x1401E8880; LVSG FO4 0x140317190): the value
    ''' <see cref="HojasConOtroValorDeGlobal"/> gives it, else the winning GLOB's at the start of a game
    ''' (<see cref="AjustesDelJuego.ValorDeGlobal"/>; Nothing if it is not a GLOB of the load order).</summary>
    Private Function ValorDeGlobal(g As UInteger) As Single?
        Dim v As Single
        If _globales IsNot Nothing AndAlso _globales.TryGetValue(g, v) Then Return v
        Return AjustesDelJuego.ValorDeGlobal(_pm, g)
    End Function

    ''' <summary>pre-S7 paso 6e (propuesta_pre_s7.md §2.10.4 «El desplegable Variant», the user's decisions of 5-dic,
    ''' pre_s7\decisiones_usuario.md:98, :100): the classes of a global's EFFECTIVE INTEGER that decide what a list can give (rev6e-10: of
    ''' the integer the engine compares, not of the float value). LVLG: the chance none is the low byte of cvttss2si(value) (FO4
    ''' 0x1403170A0 -> 0x14031934A / 0x14031791B; SSE 0x1401E8880 -> 0x1401E8D5C / 0x1401E92FC; <see cref="ChanceNoneDe"/>), in 0..255,
    ''' and the roll compares strictly against an integer in [0, 100) (jl / jb): byte 0 never empties the list, 1..99 sometimes, 100..255
    ''' always - so the value 256 is class 0, 300 is class 1..99 and -1 (byte 255) always. LVSG: r &lt; the low 32 bits of
    ''' cvttss2si64(value), unsigned (FO4 0x1403193BC..3C5), with r in [0, 100): 0 never, 1..99 sometimes, 100 or more (a negative value
    ''' included: it compares as a huge unsigned number) always. The three classes of each are 0, 1..99 and 100 or more; the values 0, 50
    ''' and 100 give one effective integer of each.</summary>
    Private Shared ReadOnly ClasesDeValor As Single() = {0.0F, 50.0F, 100.0F}

    ''' <summary>pre-S7 paso 6e, «puede salir con algún valor» (propuesta_pre_s7.md §2.10.4; decisiones_usuario.md:98, :100): the NPC
    ''' <see cref="HojasPosibles"/> gives with some value of the globals of the list's chain - the LVLG of the list and of its sublists and
    ''' (FO4) their LVSG (rv-94) - each in each of its three classes (<see cref="ClasesDeValor"/>), one at a time and combined, and that it
    ''' does NOT give with the values at the start of a game: the «[after quest]» leaves, in the depth-first file order of
    ''' <see cref="HojasPosibles"/>. A Constant GLOB (record flag 0x40: RecordFlagNames of GLOB, WbSchemaGen_FO4.vb:688 /
    ''' WbSchemaGen_TES5.vb:611; the native SetValue does not write it, FO4 0x141145EDA..EE8, SSE 0x140A39EC0..EC9, rv-105) keeps its value
    ''' and does not enter; nor does a form that is not a GLOB of the load order (the list map keeps only GLOB that exist, FO4 0x140317210).
    ''' Every assignment is a law of its own at this law's level (<see cref="_globales"/>).</summary>
    Public Function HojasConOtroValorDeGlobal(lista As UInteger) As List(Of UInteger)
        Dim globales = GlobalesDeLaCadena(lista)
        Dim out As New List(Of UInteger)
        If globales.Count = 0 Then Return out
        Dim base As New HashSet(Of UInteger)(HojasPosibles(lista).Hojas)
        Dim union As New HashSet(Of UInteger)
#If DEBUG Then
        ' paso 6e: mutant otro-global-una-a-la-vez - each global in its classes alone, the others at their start value (no combinations):
        ' the leaves that need two globals at once are lost; dies in ParityGate leveled-list-law [lvln-otro-global] (15 FO4 rows,
        ' re\paso6e\mutantes_variant.py; one class less instead bites 0 rows)
        If Fo4GBufferConstants.GateMutantOn("otro-global-una-a-la-vez") Then
            For Each g In globales
                For Each c In ClasesDeValor
                    Dim sola As New LeveledListLaw(_pm, _juego, _nivel, _abrir, _abrirLvli, _firmaDeBorrador) With {._globales = New Dictionary(Of UInteger, Single) From {{g, c}}}
                    union.UnionWith(sola.HojasPosibles(lista).Hojas)
                Next
            Next
            union.ExceptWith(base)
            Return EnOrdenDelArchivo(lista, union)
        End If
#End If
        Dim valores(globales.Count - 1) As Integer                     ' the class index of each global, counted in base 3
        Do
            Dim asignados As New Dictionary(Of UInteger, Single)
            For i = 0 To globales.Count - 1 : asignados(globales(i)) = ClasesDeValor(valores(i)) : Next
            Dim otra As New LeveledListLaw(_pm, _juego, _nivel, _abrir, _abrirLvli, _firmaDeBorrador) With {._globales = asignados}
            union.UnionWith(otra.HojasPosibles(lista).Hojas)
            Dim k = 0
            While k < valores.Length
                valores(k) += 1
                If valores(k) < ClasesDeValor.Length Then Exit While
                valores(k) = 0 : k += 1
            End While
            If k = valores.Length Then Exit Do
        Loop
        union.ExceptWith(base)
        If union.Count = 0 Then Return out
        Return EnOrdenDelArchivo(lista, union)
    End Function

    ''' <summary>The globals a calculation of <paramref name="lista"/> can read (the LVLG of the list and of every sublist it reaches and,
    ''' FO4, their LVSG), that exist in the load order and are not Constant (see <see cref="HojasConOtroValorDeGlobal"/>), in the order
    ''' of a depth-first walk, without repeating.</summary>
    Private Function GlobalesDeLaCadena(lista As UInteger) As List(Of UInteger)
        Dim out As New List(Of UInteger)
        Dim vistas As New HashSet(Of UInteger)
        Dim agregar = Sub(g As UInteger)
                          If g = 0UI OrElse out.Contains(g) Then Return
                          Dim r = _pm.GetRecord(g)
                          If r Is Nothing OrElse r.Header.Signature <> "GLOB" OrElse (r.Header.Flags And &H40UI) <> 0UI Then Return
                          out.Add(g)
                      End Sub
        Dim rec As Action(Of UInteger) = Nothing
        rec = Sub(l As UInteger)
                  If Not vistas.Add(l) Then Return
                  Dim d = ListaDe(l)
                  If d Is Nothing Then Return
                  agregar(d.Global)
                  Dim conEpica = _juego = Juego.Fallout4
#If DEBUG Then
                  ' 6e round 2 (rev6e-06): mutant otro-global-sin-epica - the chain's LVSG left out; dies in ParityGate leveled-list-law
                  ' [lvln-otro-global] on the synthetic LVSG lists (rows marcadas-sint fo4)
                  If Fo4GBufferConstants.GateMutantOn("otro-global-sin-epica") Then conEpica = False
#End If
                  If conEpica Then agregar(d.Epica)
                  For Each e In d.Entradas
                      If EsLista(e.Forma) Then rec(e.Forma)
                  Next
              End Sub
        rec(lista)
        Return out
    End Function

    ''' <summary>The largest Flt() (u0 = 1.0): f32(1.0 * f32(0.99999)).</summary>
    Private Shared ReadOnly UMax As Single = 1.0F * 0.99999F

    ''' <summary>0x140317190: the GLOB of the list's LVSG (the map only keeps GLOB that exist), as its 32 low bits of cvttss2si r64
    ''' (0x1403193BC / 0x1403193C2 cmp, jae: unsigned), or Nothing. FO4 only.</summary>
    Private Function UmbralEpico(d As Lista) As UInteger?
        If _juego <> Juego.Fallout4 OrElse d.Epica = 0UI Then Return Nothing
        Dim v = ValorDeGlobal(d.Epica)
        If Not v.HasValue Then Return Nothing
        Return CUInt(Cvtt64(v.Value) And &HFFFFFFFFL)
    End Function

    ' ------------------------------------------------------------------------------------------------------------ HojasPosibles (Ley.lista)
    ''' <summary>The NPC the law can give FIRST from <paramref name="lista"/> at the law's level, in the order of a depth-first walk of the
    ''' entries in the file's order (sublists in their place), without repeating; and whether «nothing» can come out
    ''' (sonda_paso6\sonda6.py hojas_posibles on lvln_ley.py Ley.lista).</summary>
    Public Function HojasPosibles(lista As UInteger) As (Hojas As List(Of UInteger), PuedeVacio As Boolean)
        Dim pos = Posibles(lista, _nivel, New List(Of UInteger)())
        Return (EnOrdenDelArchivo(lista, pos), pos.Contains(Vacio))
    End Function

    ''' <summary>The NPC of <paramref name="incluir"/> that the entries of <paramref name="lista"/> name, in the order of a depth-first walk
    ''' of the entries in the file's order (sublists in their place; a list already on the path is not entered again, rev6-44), without
    ''' repeating (sonda_paso6\sonda6.py hojas_posibles). The one walk of <see cref="HojasPosibles"/> and
    ''' <see cref="HojasConOtroValorDeGlobal"/>.</summary>
    Private Function EnOrdenDelArchivo(lista As UInteger, incluir As ICollection(Of UInteger)) As List(Of UInteger)
        Dim out As New List(Of UInteger)
        Dim vis As New HashSet(Of UInteger)
        Dim rec As Action(Of UInteger, HashSet(Of UInteger)) = Nothing
        rec = Sub(l As UInteger, pila As HashSet(Of UInteger))
                  If Reentra(pila, l) Then Return                          ' rev6-44
                  Dim d = ListaDe(l)
                  If d Is Nothing Then Return
                  Dim p2 As New HashSet(Of UInteger)(pila) From {l}
                  For Each e In d.Entradas
                      If EsNpc(e.Forma) Then
                          If incluir.Contains(e.Forma) AndAlso vis.Add(e.Forma) Then out.Add(e.Forma)
                      ElseIf EsLista(e.Forma) Then
                          rec(e.Forma, p2)
                      End If
                  Next
              End Sub
        If ListaDe(lista) IsNot Nothing Then rec(lista, New HashSet(Of UInteger)())
        Return out
    End Function

    Private Function NivelesDeTirada(d As Lista, n As Integer) As List(Of Integer)
        Dim t = UmbralEpico(d)
        Dim out As New List(Of Integer)
        If Not t.HasValue OrElse t.Value <= 99UI Then out.Add(n)
        If t.HasValue AndAlso t.Value >= 1UI Then
            Dim a = NivelEpico(_gm, "fEpicLoot", _nivel, n, 0.0F), b = NivelEpico(_gm, "fEpicLoot", _nivel, n, UMax)
            For x = Math.Min(a, b) To Math.Max(a, b) : out.Add(x) : Next
        End If
        Return out
    End Function

    Private Function EntradaPosibles(e As Entrada, n As Integer, pila As List(Of UInteger)) As HashSet(Of UInteger)
        Dim out As New HashSet(Of UInteger)
        ' count 0: no result (FO4 0x1403177EF / 0x140317A19; SSE 0x1401E9255 / 0x1401E935D)
        If e.Cantidad = 0 Then out.Add(Vacio) : Return out
        If _juego = Juego.Fallout4 AndAlso e.ChanceNone <> 0 Then
            out.Add(Vacio)
            If e.ChanceNone >= 99 Then Return out
        End If
        If EsNpc(e.Forma) Then
            out.Add(e.Forma)
        ElseIf EsLista(e.Forma) Then
            out.UnionWith(Posibles(e.Forma, n, pila))
        Else
            out.Add(Vacio)
        End If
        Return out
    End Function

    Private Function Posibles(lk As UInteger, n As Integer, pila As List(Of UInteger)) As HashSet(Of UInteger)
        Dim clave = $"{lk:X8}|{n}|{String.Join(",", pila)}"
        Dim r As HashSet(Of UInteger) = Nothing
        If Not _memo.TryGetValue(clave, r) Then
            r = PosiblesSinMemo(lk, n, pila)
            _memo(clave) = r
        End If
        Return New HashSet(Of UInteger)(r)
    End Function

    Private Function PosiblesSinMemo(lk As UInteger, n0 As Integer, pila0 As List(Of UInteger)) As HashSet(Of UInteger)
        Dim out As New HashSet(Of UInteger)
        If Reentra(pila0, lk) Then out.Add(Vacio) : Return out            ' rev6-44: the branch gives nothing
        Dim pila As New List(Of UInteger)(pila0) From {lk}
        Dim d = ListaDe(lk)
        If d Is Nothing Then out.Add(Vacio) : Return out
        Dim n = Math.Max(1, n0)
        Dim cn = ChanceNoneDe(d)
        If cn > 0 Then
            out.Add(Vacio)
            If cn >= 100 Then Return out
        End If
        Dim ents = d.Entradas
        If (d.Flags And 4) <> 0 AndAlso (d.Flags And 2) = 0 Then
            ' Calculate All / Use All (after «for each», looked at first: FO4 0x14031771A, SSE 0x1401E91F1): the first entry that gives
            ' something. FO4 with LVSG: the comparison level and the sublists' N are the epic one in 16 bits (0x140317988 movzx edx, word
            ' [rbp+0x4f]; 0x1403179C8 cmp dx; 0x140317A88 / 0x140317AC7)
            Dim niveles = If(_juego = Juego.Fallout4, NivelesDeTirada(d, n), New List(Of Integer) From {n})
            For Each l In niveles
                Dim l16 = If(l <> n, l And &HFFFF, n)
                Dim dio = False
                For Each e In ents
                    If _juego = Juego.Fallout4 AndAlso e.Nivel > l16 Then Continue For   ' FO4 0x1403179C8..9CE; SSE all entries
                    Dim r = EntradaPosibles(e, l16, pila)
                    For Each x In r
                        If x <> Vacio Then out.Add(x)
                    Next
                    If Not r.Contains(Vacio) Then dio = True : Exit For
                Next
                If Not dio Then out.Add(Vacio)
            Next
            Return out
        End If
        Dim ng = n
        ' SSE: with «all levels» and mode 0, N := min(N, the entries' highest level) (0x1401E914C..919B)
        If _juego = Juego.SkyrimSE AndAlso (d.Flags And 1) <> 0 AndAlso ents.Length > 0 Then ng = Math.Min(n, ents.Max(Function(e) e.Nivel))
        For Each l In If(_juego = Juego.Fallout4, NivelesDeTirada(d, ng), New List(Of Integer) From {ng})
            Dim g = Grupo(d, l, ng)
            If g.Primera < 0 Then out.Add(Vacio) : Continue For
            ' the sublist receives the ORIGINAL N (FO4 0x140317836 / 0x140317C9E, SSE 0x1401E9285)
            For i = g.Primera To g.Primera + g.Cuantas - 1
                out.UnionWith(EntradaPosibles(ents(i), n, pila))
            Next
        Next
        Return out
    End Function

    ''' <summary>rev6-44, THE APP'S DECISION (pre_s7\decisiones_usuario.md:152, «Rama vacia con aviso»): THE one guard of every walk of the
    ''' law (the calculation, LVLN and LVLI, drafts included; HojasPosibles; the outfit recognizer): <paramref name="lista"/> is already on
    ''' the walk's stack, so it is not walked again - that branch gives nothing and draws nothing. The exe has no guard (0x140317630 /
    ''' 0x1401E90F0 call themselves without end; pre_s7\out\emu_lvln_rev636.txt «ciclo exe no termina»); the oracle's is lvln_ley.py
    ''' Ley._ciclo, validated against the exe on the unrolled world (emu_lvln.py ciclicos).</summary>
    Private Shared Function Reentra(pila As ICollection(Of UInteger), lista As UInteger) As Boolean
        Return pila.Contains(lista)
    End Function

    ' ------------------------------------------------------------------------------------------------------------ the calculation (Ley.calcular)
    ''' <summary>rev6-36; U6b-1 (diseno\rev6_36_reconocedor_rapido.md §2.6): [ctx] of a calculation (FO4) as a VALUE - +0 the level (dword),
    ''' +4 / +5 (always 0: L25..28), +6 the epic flag, +8 the (keyword, chance) pairs in order. The exe copies it (0x140319B00 / 0x140319780)
    ''' and a roll writes its copy back into its input (P227..243); that write is never read after the callee returns (L119..138 drops c2,
    ''' L273..275 passes a copy, L388..428 ends), so a value gives every alta the same context ([lvln-ley], [lvln-epica] and [lvli-ley] judge
    ''' each output and its context against the oracle). Immutable, with structural equality (the recognizer's states and memo).</summary>
    Private NotInheritable Class Ctx
        Public ReadOnly Nivel As Integer
        Public ReadOnly Epica As Boolean
        Public ReadOnly Pares As (Palabra As UInteger, Chance As UInteger)()
        Private ReadOnly _hash As Integer
        ''' <summary>L33..40: no context -> a local one in zero.</summary>
        Public Shared ReadOnly Cero As New Ctx(0, False, Array.Empty(Of (Palabra As UInteger, Chance As UInteger))())
        Private Sub New(nivel As Integer, epica As Boolean, pares As (Palabra As UInteger, Chance As UInteger)())
            Me.Nivel = nivel : Me.Epica = epica : Me.Pares = pares
            Dim h = HashCode.Combine(nivel, epica, pares.Length)
            For Each p In pares : h = HashCode.Combine(h, p.Palabra, p.Chance) : Next
            _hash = h
        End Sub
        Public Function ConNivel(n As Integer) As Ctx
            Return If(n = Nivel, Me, New Ctx(n, Epica, Pares))
        End Function
        Public Function ConEpica() As Ctx
            Return If(Epica, Me, New Ctx(Nivel, True, Pares))
        End Function
        ''' <summary>0x140316CD0 (d_fo4_140316CD0.txt): appended unless the keyword is already there (the outermost wins).</summary>
        Public Function ConPar(kw As UInteger, chance As UInteger) As Ctx
            For Each x In Pares
                If x.Palabra = kw Then Return Me
            Next
            Dim p2(Pares.Length) As (Palabra As UInteger, Chance As UInteger)
            Array.Copy(Pares, p2, Pares.Length)
            p2(Pares.Length) = (kw, chance)
            Return New Ctx(Nivel, Epica, p2)
        End Function
        ''' <summary>A70..109: level, +4, +5, +6, the count of pairs and each pair in order.</summary>
        Public Function Igual(o As Ctx) As Boolean
            If Nivel <> o.Nivel OrElse Epica <> o.Epica OrElse Pares.Length <> o.Pares.Length Then Return False
            For i = 0 To Pares.Length - 1
                If Pares(i).Palabra <> o.Pares(i).Palabra OrElse Pares(i).Chance <> o.Pares(i).Chance Then Return False
            Next
            Return True
        End Function
        Public Overrides Function Equals(obj As Object) As Boolean
            Dim o = TryCast(obj, Ctx)
            Return o IsNot Nothing AndAlso o._hash = _hash AndAlso Igual(o)
        End Function
        Public Overrides Function GetHashCode() As Integer
            Return _hash
        End Function
        Public Function ComoContexto() As ObjectTemplateSelectorLaw.Contexto
            Return ObjectTemplateSelectorLaw.Contexto.DelCalculo(CUInt(Nivel And &HFFFFFFFFL), Epica, Pares)
        End Function
    End Class

    ''' <summary>P156..180 / 0x140317270: the list's LLKC into a context, in order (KYWD forms only: P173 / 0x1403172AB).</summary>
    Private Function ConLlkc(c As Ctx, d As Lista) As Ctx
        For Each kv In d.Llkc
            If kv.Palabra <> 0UI AndAlso EsPalabra(kv.Palabra) Then c = c.ConPar(kv.Palabra, kv.Chance)
        Next
        Return c
    End Function

    ''' <summary>rev6-36: an element of an output array (0x58 bytes, A181..201): form +0, owner +8 (the list's ONAM, vfunc +0x50), count
    ''' +0x10, extra +0x18, context +0x30; and the path of its first addition (the app's bookkeeping).</summary>
    Private NotInheritable Class Elemento
        Public Forma As UInteger
        Public Dueno As String
        Public Cantidad As Integer
        Public Extra As Extra
        Public Ctx As Ctx
        Public Camino As UInteger()
    End Class

    ''' <summary>0x140318190's identity of an element against an alta (A28..109), the ONE place both modes compare it: the same form (A28);
    ''' the extra (A30..43: an absent one must meet an empty element, 0x1402713D0; else 0x140271380); the owner (A44..49, only if the alta's
    ''' is not null); the context (A70..109).</summary>
    Private Shared Function MismaIdentidad(forma As UInteger, extra As Extra, dueno As String, ctx As Ctx,
                                           f As UInteger, ex As Extra, duenoAlta As String, ctxAlta As Ctx) As Boolean
        If forma <> f Then Return False
        If Not ex.Presente Then
            If Not extra.EsVacio Then Return False
        ElseIf Not extra.Igual(ex) Then
            Return False
        End If
        If duenoAlta IsNot Nothing AndAlso Not String.Equals(dueno, duenoAlta, StringComparison.Ordinal) Then Return False
        Return ctx.Igual(ctxAlta)
    End Function

    ''' <summary>0x140318190 (A1..229) on a real array: an element with the same identity (<see cref="MismaIdentidad"/>) gets the count
    ''' added (A110..112, 32 bits); else a new one at the end (A181..201). True when it appended (a NEW element: A202..208 then calculates a
    ''' WEAP's ammo list).</summary>
    Private Shared Function Alta(vec As List(Of Elemento), f As UInteger, cnt As Integer, ex As Extra, ctx As Ctx, dueno As String, camino As UInteger()) As Boolean
        For Each e In vec
            If Not MismaIdentidad(e.Forma, e.Extra, e.Dueno, e.Ctx, f, ex, dueno, ctx) Then Continue For
            e.Cantidad = Envolver(CLng(e.Cantidad) + cnt)
            Return False
        Next
        vec.Add(New Elemento With {.Forma = f, .Dueno = dueno, .Cantidad = cnt, .Extra = ex, .Ctx = ctx, .Camino = camino})
        Return True
    End Function

    ''' <summary>The WEAP's LNAM «NPC Add Ammo List» ([weap+0x1F8], A202..208; the one LVLI a WEAP declares: WbSchemaGen_FO4 WEAP LNAM), read
    ''' raw; 0 if <paramref name="f"/> is not a WEAP or has none.</summary>
    Private Function MunicionDe(f As UInteger) As UInteger
        If _juego <> Juego.Fallout4 OrElse Firma(f) <> "WEAP" Then Return 0UI
        Dim m As UInteger
        If _municion.TryGetValue(f, m) Then Return m
        Dim rec = _pm.GetRecord(f)
        Dim sr = If(rec Is Nothing, Nothing, rec.GetSubrecord("LNAM"))
        If sr.HasValue AndAlso sr.Value.Data IsNot Nothing AndAlso sr.Value.Data.Length >= 4 Then
            Dim l = _pm.ResolveReferencedFormID(rec.SourcePluginName, BitConverter.ToUInt32(sr.Value.Data, 0))
            If ListaDe(l) IsNot Nothing Then m = l
        End If
        _municion(f) = m
        Return m
    End Function
    Private ReadOnly _municion As New Dictionary(Of UInteger, UInteger)

    ''' <summary>The form a list entry gives (L253..260 / P156..158): itself if it is a list or can be added, else 0 (nothing).</summary>
    Private Function Valida(f As UInteger) As UInteger
        Return If(f <> 0UI AndAlso (EsLista(f) OrElse Agregable(f)), f, 0UI)
    End Function

    ''' <summary>A dword of the exe kept in an Integer (the counts: imul / add in 32 bits).</summary>
    Private Shared Function Envolver(v As Long) As Integer
        Dim w = v And &HFFFFFFFFL
        Return If(w >= &H80000000L, CInt(w - &H100000000L), CInt(w))
    End Function

    ''' <summary>A KYWD form (the LLKC loop's type check, P173 / 0x1403172AB: byte [form+0x1A] = 4).</summary>
    Private Function EsPalabra(fid As UInteger) As Boolean
        Return Firma(fid) = "KYWD"
    End Function

#If DEBUG Then
    ''' <summary>rev6-36 mutants: <c>lvli-sin-tope</c> (the roll does not apply the tope; ParityGate [lvli-ley]) and <c>atuendo-sin-nivel</c>
    ''' (in an LVLI the group and «Use All» ignore the level; EstadoAbGate [atuendo-ley] and the 6.C); rev6-39 <c>reconocedor-sin-nivel</c>.</summary>
    Private Shared Function Mutante(nombre As String) As Boolean
        Return Fo4GBufferConstants.GateMutantOn(nombre)
    End Function
#End If

    ' ------------------------------------------------------------------------------------------------------------ the law's notices
    ''' <summary>The kinds of notice the calculation gives (rev6-44: a decision of the app where the exe cannot calculate; rev6-56: what
    ''' the game's reading drops).</summary>
    Private Enum TipoDeAviso
        ''' <summary>rev6-44 (decisiones_usuario.md:152): a list already on the walk's stack.</summary>
        Ciclo
        ''' <summary>rev6-56 (revisor implementacion_paso6_r1.md:328): an entry whose form does not resolve, dropped by the reading
        ''' (<see cref="ComoLoLeeElExe"/>, InitComponent 0x140318880 / 0x1401E9D60).</summary>
        NoResuelve
    End Enum

    ''' <summary>The bar's text of a notice (THE one place each text lives): rev6-44 «contains itself» (decisiones_usuario.md:152) and
    ''' rev6-56 «does not resolve» (the reviewer's text, implementacion_paso6_r1.md:328; <paramref name="forma"/> the entry's form).</summary>
    Private Function TextoDeAviso(tipo As TipoDeAviso, lista As UInteger, forma As UInteger) As String
        Dim d = ListaDe(lista)
        Dim edid = If(d IsNot Nothing AndAlso Not String.IsNullOrEmpty(d.EditorId), d.EditorId, lista.ToString("X8"))
        If tipo = TipoDeAviso.NoResuelve Then Return $"{edid}: entry {forma:X8} does not resolve; the game drops it."
        Return $"{edid}: leveled list contains itself; the game cannot calculate it."
    End Function

    ''' <summary>rev6-44: the bar's notice for a list that contains itself (the decision's text, decisiones_usuario.md:152).</summary>
    Public Function AvisoDeCiclo(lista As UInteger) As String
        Return TextoDeAviso(TipoDeAviso.Ciclo, lista, 0UI)
    End Function

    ''' <summary>rev6-56: the bar's notice for an entry of <paramref name="lista"/> whose form <paramref name="forma"/> does not resolve.</summary>
    Public Function AvisoDeNoResuelve(lista As UInteger, forma As UInteger) As String
        Return TextoDeAviso(TipoDeAviso.NoResuelve, lista, forma)
    End Function

    ' ------------------------------------------------------------------------------------------------------------ rev6-50: the shared tables
    ''' <summary>rev6-50 (revisor implementacion_paso6_r1.md:297): the tables of a law's levels that depend only on the load order's
    ''' Settings, the player's level and N - FO4's epic levels (0x14031A210) and SSE's «Special Loot» raw outputs (0x1401E8DC4..8EA0) - in an
    ''' immutable cache per load order (one per PluginManager: every load builds a new one, NPC Manager Program.vb / BakeAllRunner.vb, the
    ''' same contract as <see cref="AjustesDelJuego"/>; the weak table drops it with its load order), safe between threads
    ''' (ConcurrentDictionary + Lazy: each table is computed once). The calculation's memos stay per law instance (per call).</summary>
    Private NotInheritable Class TablasDeLaCarga
        Public ReadOnly Epicas As New ConcurrentDictionary(Of (J As Juego, Pl As Integer, N As Integer), Lazy(Of Integer()))
        Public ReadOnly Especiales As New ConcurrentDictionary(Of (J As Juego, Pl As Integer, N As Integer), Lazy(Of UInteger()))
    End Class
    Private Shared ReadOnly _tablas As New ConditionalWeakTable(Of PluginManager, TablasDeLaCarga)()

    ''' <summary>rev6-39 / rev6-50: every epic level 0x14031A210 gives at list level <paramref name="n"/> with the law's player level, in
    ''' order - one per change of the monotone level over the raw outputs (u = GeneradorDelJuego.FltDe, the Flt() of a raw output), found by
    ''' bisection.</summary>
    Private Function NivelesEpicos(n As Integer) As Integer()
        Dim t = _tablas.GetValue(_pm, Function(p) New TablasDeLaCarga())
        Dim gm = _gm, pl = _nivel
        Dim crear As Func(Of (J As Juego, Pl As Integer, N As Integer), Lazy(Of Integer())) =
            Function(k) New Lazy(Of Integer())(Function() TablaEpica(gm, pl, n))
        Return t.Epicas.GetOrAdd((_juego, pl, n), crear).Value
    End Function

    Private Shared Function TablaEpica(gm As Dictionary(Of String, Single), pl As Integer, n As Integer) As Integer()
        Dim nivel As Func(Of UInteger, Integer) = Function(x As UInteger) NivelEpico(gm, "fEpicLoot", pl, n, GeneradorDelJuego.FltDe(x))
        Return Fronteras(nivel).Select(nivel).Distinct().ToArray()
    End Function

    ''' <summary>rev6-39 / rev6-50: one raw output for every «Special Loot» level (0x1401E8DC4..8EA0) at list level <paramref name="n"/>.</summary>
    Private Function XsEspeciales(n As Integer) As UInteger()
        Dim t = _tablas.GetValue(_pm, Function(p) New TablasDeLaCarga())
        Dim gm = _gmSl, pl = _nivel
        Dim crear As Func(Of (J As Juego, Pl As Integer, N As Integer), Lazy(Of UInteger())) =
            Function(k) New Lazy(Of UInteger())(Function() Fronteras(Function(x As UInteger) NivelEpico(gm, "fSpecialLoot", pl, n, USpecialLoot(x))).ToArray())
        Return t.Especiales.GetOrAdd((_juego, pl, n), crear).Value
    End Function

    ''' <summary>The raw outputs 0 and every x where the monotone <paramref name="nivel"/> changes (bisection on [0, 2^32 - 1]).</summary>
    Private Shared Function Fronteras(nivel As Func(Of UInteger, Integer)) As List(Of UInteger)
        Dim r As New List(Of UInteger) From {0UI}
        Dim rec As Action(Of UInteger, UInteger, Integer, Integer) = Nothing
        rec = Sub(a As UInteger, b As UInteger, la As Integer, lb As Integer)
                  If la = lb Then Return
                  If b - a = 1UI Then r.Add(b) : Return
                  Dim m = a + (b - a) \ 2UI
                  Dim lm = nivel(m)
                  rec(a, m, la, lm) : rec(m, b, lm, lb)
              End Sub
        rec(0UI, UInteger.MaxValue, nivel(0UI), nivel(UInteger.MaxValue))
        Return r
    End Function

    ''' <summary>0x1401E8E6D..8E75: «Special Loot»'s u of a raw output (cvtsi2ss rax, mulss 2^-32).</summary>
    Private Shared Function USpecialLoot(x As UInteger) As Single
        Return CSng(CDbl(x)) * CSng(2.0 ^ -32)
    End Function

    ' ------------------------------------------------------------------------------------------------------------ U6b-1: the one evaluator
    ''' <summary>The outcome classes of a draw r in [0, 100) compared with a threshold: «r &lt; umbral» (lists, the epic roll: P21..28,
    ''' L197..199, P47..51) or «r &lt;= umbral» (an entry's chance none: P148..155, L243..251). 0 and 99 are the two sides; one value when both
    ''' give the same.</summary>
    Private Shared Function Clases(umbral As Integer, menorOIgual As Boolean) As UInteger()
        Dim cae = Function(r As Integer) If(menorOIgual, r <= umbral, r < umbral)
        Return If(cae(0) = cae(99), {0UI}, {0UI, 99UI})
    End Function

    ''' <summary>Every index of a group of <paramref name="cuantas"/>.</summary>
    Private Shared Function Indices(cuantas As UInteger) As UInteger()
        Return Enumerable.Range(0, CInt(cuantas)).Select(Function(x) CUInt(x)).ToArray()
    End Function

    ''' <summary>One pass with no draw (an entry without chance none, a group of one in FO4: P143..147 hi = 0).</summary>
    Private Shared ReadOnly SinTirada As UInteger() = {0UI}

    ''' <summary>R4 (diseno §2.4): which epic results of a roll the recognizer enumerates. <c>Nada</c> = all (and the only mode of the
    ''' concrete calculation, which draws one).</summary>
    Private Enum ModoR4
        Nada
        Niveles
        Todo
    End Enum

    ''' <summary>One outcome of a roll (0x140319310): the chosen form (0 = nothing, or neither a list nor «can be added»), its count, its
    ''' extra, rev6-43 the entry's raw form, and the context the roll gives (P182, P227..243).</summary>
    Private Structure Eleccion
        Public Forma As UInteger
        Public Cantidad As Integer
        Public Extra As Extra
        Public Crudo As UInteger
        Public Ctx As Ctx
        Public Shared ReadOnly Nada As New Eleccion()
    End Structure

    ''' <summary>U6b-1 (diseno\rev6_36_reconocedor_rapido.md §2.6; revisor implementacion_paso6_r1.md:288 «un solo evaluador con dos modos, sin
    ''' segunda ley»): THE ONE BODY of FO4 0x140317630 / 0x140319310 and SSE 0x1401E90F0 / 0x1401E8D20, rule by rule with its citation,
    ''' written once over BRANCHES <typeparamref name="T"/>. A draw gives the outcomes it can take (<see cref="Tirar"/>) and the body follows
    ''' each one; a sublist is a call. The two modes only say what a branch is:
    ''' <list type="bullet"><item><see cref="Concreto"/> (<see cref="Calcular"/>, <see cref="Sortear"/>): one branch, one value per draw from
    ''' the game's generator, the real arrays with their counts, the altas, the dropped forms, the notices and the epic keywords;</item>
    ''' <item><see cref="Reconocimiento"/> (<see cref="Reconocer"/>): a set of states (i, P) - how many garments of the target already came
    ''' out and the content of the arrays the exe looks at - every class of every draw, a call with memo.</item></list></summary>
    Private MustInherit Class Evaluador(Of T As Class)
        Protected ReadOnly Ley As LeveledListLaw
        Protected ReadOnly Tope As Boolean
        Protected Sub New(ley As LeveledListLaw, tope As Boolean)
            Me.Ley = ley : Me.Tope = tope
        End Sub

        ' ---- what a branch is (the mode)
        ''' <summary>A draw: its outcomes from the branch (concrete: the generator's one value; recognizer: every class).</summary>
        Protected MustOverride Function Tirar(r As T, clases As UInteger(), sacar As Func(Of GeneradorDelJuego, UInteger)) As UInteger()
        ''' <summary>The epic levels 0x14031A210 gives from the branch (concrete: the level of one Flt(); recognizer: R4).</summary>
        Protected MustOverride Function NivelesEpicosDe(r As T, n As Integer, lk As UInteger, d As Lista, modo As ModoR4) As IEnumerable(Of Integer)
        ''' <summary>R4's mode of a roll (concrete: always <see cref="ModoR4.Nada"/>).</summary>
        Protected MustOverride Function ModoDeLaTirada(r As T, lk As UInteger, enTirada As Boolean) As ModoR4
        ''' <summary>The epic keyword was added (concrete: the calculation's list, Resultado.PalabrasEpicas).</summary>
        Protected MustOverride Sub AnotarPalabraEpica(r As T)
        ''' <summary>A call of a list that is neither empty, absent nor on the stack (concrete: the body; recognizer: the memo, §2.5).</summary>
        Protected MustOverride Function Llamar(lk As UInteger, d As Lista, n0 As Integer, count As Integer, ctx As Ctx, dueno As String,
                                               pila As UInteger(), r As T) As HashSet(Of T)
        ''' <summary>L38..51: the call's local array.</summary>
        Protected MustOverride Function Abrir(r As T, lk As UInteger, d As Lista, count As Integer) As T
        ''' <summary>The call ends: L429..445 (each count times the asked count, unless «for each», L151..153) and L446..469 (the local array
        ''' goes up into the caller's, element by element, with the extra «full» L457..458 and the element's owner).</summary>
        Protected MustOverride Function Cerrar(estados As HashSet(Of T), r As T, lk As UInteger, multiplicar As Boolean, count As Integer) As HashSet(Of T)
        ''' <summary>A direct alta into the call's array (0x140318190): each resulting branch and whether the element is NEW (A202..208).</summary>
        Protected MustOverride Function AltaFo4(r As T, f As UInteger, cnt As Integer, ex As Extra, ctx As Ctx, dueno As String,
                                                camino As UInteger()) As IEnumerable(Of (Rama As T, Nueva As Boolean))
        ''' <summary>SSE: the alta (vfunc +0x138, 0x1401E98E0; SSE has no context).</summary>
        Protected MustOverride Function AltaSse(r As T, f As UInteger, cnt As Integer, camino As UInteger()) As IEnumerable(Of T)
        ''' <summary>L325..338: the «Use All» list's own array reached LVLM.</summary>
        Protected MustOverride Function Lleno(r As T, d As Lista) As Boolean
        ''' <summary>L339..361: the array is cut to its first LVLM.</summary>
        Protected MustOverride Function Cortar(r As T, d As Lista) As T
        ''' <summary>A «Use All» walk passes to the entry <paramref name="pos"/> (recognizer: the identities that can no longer merge go).</summary>
        Protected MustOverride Function Avanzar(r As T, lk As UInteger, pos As Integer) As T
        ''' <summary>rev6-44 / rev6-56: a notice of the law (concrete: once per list, kind and form, in the order met).</summary>
        Protected MustOverride Sub Avisar(r As T, tipo As TipoDeAviso, lk As UInteger, Optional forma As UInteger = 0UI)
        ''' <summary>rev6-43: a dropped form with the path of lists it was met on.</summary>
        Protected MustOverride Sub Descartar(r As T, forma As UInteger, camino As UInteger())
        ''' <summary>rev6-39 mutant reconocedor-sin-nivel (Debug): the recognizer ignores the level of an LVLI.</summary>
        Protected Overridable ReadOnly Property IgnoraNivel As Boolean
            Get
                Return False
            End Get
        End Property

        Protected Shared Function Uno(r As T) As HashSet(Of T)
            Return New HashSet(Of T) From {r}
        End Function

        Protected Shared Function Mas(pila As UInteger(), lk As UInteger) As UInteger()
            Dim p2(pila.Length) As UInteger
            Array.Copy(pila, p2, pila.Length)
            p2(pila.Length) = lk
            Return p2
        End Function

        ''' <summary>The group of a roll (P71..136 / 0x1401E8EC4..8F30) with the Debug mutants that ignore an LVLI's level.</summary>
        Protected Function GrupoDeTirada(d As Lista, esi As Integer, n As Integer) As (Primera As Integer, Cuantas As Integer)
            Dim g = Ley.Grupo(d, esi, n)
            If IgnoraNivelDe(d) Then g = If(d.Entradas.Length = 0, (-1, 0), (0, d.Entradas.Length))
            Return g
        End Function

        ''' <summary>Debug: <c>atuendo-sin-nivel</c> or <c>reconocedor-sin-nivel</c> on an LVLI (the group and «Use All» ignore the level).</summary>
        Protected Function IgnoraNivelDe(d As Lista) As Boolean
#If DEBUG Then
            Return d.EsLvli AndAlso (Mutante("atuendo-sin-nivel") OrElse IgnoraNivel)
#Else
            Return False
#End If
        End Function

        ''' <summary>The tope at the player's level (P64..70 / 0x1401E8EA6..8EC1), as the caller asks; Debug mutant lvli-sin-tope.</summary>
        Protected Function ConTope() As Boolean
#If DEBUG Then
            If Mutante("lvli-sin-tope") Then Return False
#End If
            Return Tope
        End Function

        ' ---- FO4 0x140317630
        ''' <summary>FO4 0x140317630(list, N, count, output, mode 0, tope, context) from the branch <paramref name="r"/>.</summary>
        Public Function CalcFo4(lk As UInteger, n0 As Integer, count As Integer, ctx As Ctx, dueno As String, pila As UInteger(), r As T) As HashSet(Of T)
            If count = 0 Then Return Uno(r)                                    ' L2..3
            Dim d = Ley.ListaDe(lk)
            If d Is Nothing Then Return Uno(r)
            AvisosDeLectura(r, lk, d)                                          ' rev6-56
            If Reentra(pila, lk) Then Avisar(r, TipoDeAviso.Ciclo, lk) : Return Uno(r)   ' rev6-44 (the app's decision)
            Return Llamar(lk, d, n0, count, ctx, dueno, pila, r)
        End Function

        ''' <summary>rev6-56: the notices of the entries the READING of <paramref name="d"/> dropped (<see cref="Lista.NoResueltas"/>, written
        ''' once by <see cref="ComoLoLeeElExe"/>), raised by every calculation that reaches the list (once per list and form, like rev6-44's):
        ''' the reading draws nothing and the calculation never sees those entries.</summary>
        Private Sub AvisosDeLectura(r As T, lk As UInteger, d As Lista)
            For Each f In d.NoResueltas
                Avisar(r, TipoDeAviso.NoResuelve, lk, f)
            Next
        End Sub

        ''' <summary>The body of one call (the game's rule).</summary>
        Protected Function Cuerpo(lk As UInteger, d As Lista, n0 As Integer, count As Integer, ctx As Ctx, dueno As String, pila As UInteger(), r As T) As HashSet(Of T)
            If Ley._juego = Juego.Fallout4 Then Return CuerpoFo4(lk, d, n0, count, ctx, dueno, pila, r)
            Return CuerpoSse(lk, d, n0, count, pila, r)
        End Function

        Private Function CuerpoFo4(lk As UInteger, d As Lista, n0 As Integer, count As Integer, ctx0 As Ctx, dueno0 As String, pila As UInteger(), r As T) As HashSet(Of T)
            Dim pila2 = Mas(pila, lk)
            Dim n = Math.Max(1, n0) And &HFFFF                                 ' L15..20: r13w = max(1, N)
            Dim ctx = If(ctx0, LeveledListLaw.Ctx.Cero)                                       ' L33..40: no context -> a local one in zero
            Dim dueno = If(String.IsNullOrEmpty(dueno0), d.Dueno, dueno0)      ' L52..61: the caller's if not null nor empty, else vfunc +0x50
            Dim r0 = Abrir(r, lk, d, count)                                    ' L38..51: the local array [rsp+0x60]
            If (d.Flags And 2) <> 0 Then                                       ' L62..66: vfunc +0x40 = 0x140317110 (LVLF 0x02)
                Dim estados = Uno(r0)
                For k = 1 To count                                             ' L67..150 (L89..104: a fresh copy of the context per iteration)
                    Dim nuevos As New HashSet(Of T)
                    For Each st In estados
                        For Each p In PickFo4(lk, d, n, ctx, st)               ' L112
                            nuevos.UnionWith(Elegido(p, n, dueno, pila2, st))   ' L113..138 / L154..180
                        Next
                    Next
                    estados = nuevos
                Next
                Return Cerrar(estados, r, lk, False, count)                    ' L151..153 -> L446..469: no multiplication
            End If
            Dim fin As New HashSet(Of T)
            If (d.Flags And 4) <> 0 Then                                       ' L186..191: «Use All»
                Dim cn = Ley.ChanceNoneDe(d)                                   ' L192..196
                For Each v In Tirar(r0, Clases(cn, False), Function(g) g.Rango(0UI, 100UI))   ' L197..199 (always draws)
                    If v < CUInt(cn) Then fin.Add(r0) : Continue For
                    Dim c0 = Ley.ConLlkc(ctx, d)                               ' L200..202: 0x140317270 into the INPUT context
                    Dim prologos As New List(Of (L As Integer, Ctx As Ctx))
                    Dim umbral = Ley.UmbralEpico(d)                                 ' L204
                    If umbral.HasValue Then
                        For Each e In Tirar(r0, Clases(CInt(Math.Min(umbral.Value, 100UI)), False), Function(g) CUInt(g.Ent(100)))   ' L211 (only if the list is in the map)
                            If e < umbral.Value Then                                ' L215..218
                                For Each x In Epica(r0, n, c0, lk, d, False)
                                    prologos.Add((x.Nivel And &HFFFF, x.Ctx.ConEpica()))   ' L223..226 (movzx edx, word; the epic flag)
                                Next
                            Else
                                prologos.Add((n, c0))
                            End If
                        Next
                    Else
                        prologos.Add((n, c0))
                    End If
                    For Each pr In prologos
                        fin.UnionWith(UsarTodas(lk, d, pr.L, pr.Ctx, dueno, pila2, r0))
                    Next
                Next
            Else
                For Each p In PickFo4(lk, d, n, ctx, r0)                       ' L369..381 (with the INPUT context)
                    fin.UnionWith(Elegido(p, n, dueno, pila2, r0))             ' L382..428
                Next
            End If
            Return Cerrar(fin, r, lk, True, count)                             ' L429..445 (imul, 32 bits) -> L446..469
        End Function

        ''' <summary>L239..367: the entries of a «Use All» list at the level <paramref name="l"/> with the input context <paramref name="cin"/>.</summary>
        Private Function UsarTodas(lk As UInteger, d As Lista, l As Integer, cin As Ctx, dueno As String, pila2 As UInteger(), r0 As T) As HashSet(Of T)
            Dim cl = cin.ConNivel(l)                                           ' L288..293: the INPUT context's level := L (a direct alta)
            Dim vivos = Uno(r0)
            Dim hechos As New HashSet(Of T)
            Dim ignora = IgnoraNivelDe(d)
            For i = 0 To d.Entradas.Length - 1                                 ' L239..367
                Dim en = d.Entradas(i)
                Dim nuevos As New HashSet(Of T)
                For Each st In vivos
                    If Not ignora AndAlso l < en.Nivel Then nuevos.Add(st) : Continue For   ' L241..242
                    For Each v In If(en.ChanceNone <> 0, Tirar(st, Clases(en.ChanceNone, True), Function(g) g.Rango(0UI, 100UI)), SinTirada)
                        If en.ChanceNone <> 0 AndAlso v <= CUInt(en.ChanceNone) Then nuevos.Add(st) : Continue For   ' L243..251
                        If en.Forma = 0UI OrElse en.Cantidad = 0 Then nuevos.Add(st) : Continue For   ' L253..260
                        Dim f = Ley.Valida(en.Forma)
                        If f = 0UI Then Descartar(st, en.Forma, pila2) : nuevos.Add(st) : Continue For   ' L281..285 (cannot be added: nothing); rev6-43
                        Dim res = If(Ley.EsLista(f),
                                     CalcFo4(f, l, en.Cantidad, cin, dueno, pila2, st),   ' L273..317 (N = L; a fresh copy, 0x140319B00)
                                     AltaDirecta(st, f, en.Cantidad, en.Extra, cl, dueno, l, pila2))   ' L294..317
                        For Each s2 In res
                            If Lleno(s2, d) Then hechos.Add(Cortar(s2, d)) Else nuevos.Add(s2)   ' L325..362: at LVLM the array is cut and the walk ends
                        Next
                    Next
                Next
                Dim siguiente = i + 1
                vivos = New HashSet(Of T)(nuevos.Select(Function(s) Avanzar(s, lk, siguiente)))
            Next
            vivos.UnionWith(hechos)
            Return vivos
        End Function

        ''' <summary>The chosen form of a roll: L113..138 / L154..180 («for each») and L382..428 (a roll).</summary>
        Private Function Elegido(p As Eleccion, n As Integer, dueno As String, pila2 As UInteger(), st As T) As HashSet(Of T)
            If p.Forma = 0UI OrElse p.Cantidad = 0 Then                         ' L113..118 / L382..387
                If p.Cantidad <> 0 Then Descartar(st, p.Crudo, pila2)           ' rev6-43 (L154..158 / L402..406: cannot be added)
                Return Uno(st)
            End If
            If Ley.EsLista(p.Forma) Then Return CalcFo4(p.Forma, n, p.Cantidad, p.Ctx, dueno, pila2, st)   ' L119..138 / L388..401 (the ORIGINAL N)
            Return AltaDirecta(st, p.Forma, p.Cantidad, p.Extra, p.Ctx, dueno, n, pila2)   ' L154..180 / L402..428
        End Function

        ''' <summary>A direct alta (L159..167 / L288..299 / L410..417) and, when it appended a WEAP that has one, its ammo list calculated with
        ''' the same N, count and context into the same array (L168..180 / L300..317 / L418..428, A202..208; its owner is asked again:
        ''' [rsp+0x38] = 0).</summary>
        Private Function AltaDirecta(r As T, f As UInteger, cnt As Integer, ex As Extra, ctx As Ctx, dueno As String, n As Integer, pila2 As UInteger()) As HashSet(Of T)
            Dim out As New HashSet(Of T)
            For Each a In AltaFo4(r, f, cnt, ex, ctx, dueno, pila2)
                Dim m = If(a.Nueva, Ley.MunicionDe(f), 0UI)
                If m = 0UI Then out.Add(a.Rama) Else out.UnionWith(CalcFo4(m, n, cnt, ctx, Nothing, pila2, a.Rama))
            Next
            Return out
        End Function

        ''' <summary>0x14031A210 whole: [(level, context)] - the epic level of u = Flt() (0x14031A21A..2C1) and the keyword filter (0x14031A2C7..2F3:
        ''' if the default object is set and Ent(100) &lt; iEpicLootEpicKeywordChance, 0x140316CD0(context, keyword, 100)).</summary>
        Private Function Epica(r As T, n As Integer, ctx As Ctx, lk As UInteger, d As Lista, enTirada As Boolean) As List(Of (Nivel As Integer, Ctx As Ctx))
            Dim modo = ModoDeLaTirada(r, lk, enTirada)
            Dim out As New List(Of (Nivel As Integer, Ctx As Ctx))
            For Each l In NivelesEpicosDe(r, n, lk, d, modo).ToList()
                If Ley._kwEpica = 0UI Then out.Add((l, ctx)) : Continue For
                Dim ch = Math.Max(Ley._iEpicKwChance, 0)
                Dim cls = Clases(Math.Min(ch, 100), False)
                If modo = ModoR4.Todo Then cls = {cls(0)}                       ' R4: nobody compares the pairs, either side gives the same
                For Each v In Tirar(r, cls, Function(g) CUInt(g.Ent(100)))
                    If v < CUInt(ch) Then
                        AnotarPalabraEpica(r)
                        out.Add((l, ctx.ConPar(Ley._kwEpica, 100UI)))
                    Else
                        out.Add((l, ctx))
                    End If
                Next
            Next
            Return out
        End Function

        ''' <summary>0x140319310, mode 0 (P18..243): every outcome of the roll from the branch <paramref name="r"/>.</summary>
        Private Function PickFo4(lk As UInteger, d As Lista, n As Integer, ctx As Ctx, r As T) As List(Of Eleccion)
            Dim out As New List(Of Eleccion)
            Dim cn = Ley.ChanceNoneDe(d)
            If cn <> 0 Then
                Dim sigue = False
                For Each v In Tirar(r, Clases(cn, False), Function(g) g.Rango(0UI, 100UI))   ' P18..28
                    If v < CUInt(cn) Then out.Add(Eleccion.Nada) Else sigue = True
                Next
                If Not sigue Then Return out
            End If
            Dim umbral = Ley.UmbralEpico(d)                                         ' P45
            Dim es As UInteger()
#If DEBUG Then
            ' §3q (rev6-23 of the reviewer): mutant epica-solo-en-el-mapa - the epic roll drawn only for a list with LVSG (in the map), instead
            ' of always (0x14031938C): the sequence of every other list shifts; dies in ParityGate leveled-list-law [lvln-ley]
            If Fo4GBufferConstants.GateMutantOn("epica-solo-en-el-mapa") AndAlso Not umbral.HasValue Then
                es = SinTirada
            Else
                es = Tirar(r, ClasesEpicas(umbral), Function(g) CUInt(g.Ent(100)))  ' P36: ALWAYS, in the map or not
            End If
#Else
            es = Tirar(r, ClasesEpicas(umbral), Function(g) CUInt(g.Ent(100)))      ' P36: ALWAYS, in the map or not
#End If
            Dim niveles As New List(Of (Esi As Integer, EsEpica As Boolean, Ctx As Ctx))
            For Each e In es
                If umbral.HasValue AndAlso e < umbral.Value Then                         ' P47..51
                    For Each x In Epica(r, n, ctx, lk, d, True)                ' P52..56 (the INPUT context)
                        niveles.Add((x.Nivel, True, x.Ctx.ConEpica()))         ' P57..59
                    Next
                Else
                    niveles.Add((n, False, ctx))                               ' P30..35; [rbp+0x77] = 0 from every caller (L102, L375)
                End If
            Next
            For Each nv In niveles
                Dim esi = nv.Esi
                If ConTope() AndAlso Not nv.EsEpica Then esi = Math.Min(esi, Ley._nivel And &HFFFF)   ' P64..70: cmovl with the player's level (0x140C633E0)
                Dim g = GrupoDeTirada(d, esi, n)                               ' P71..136
                If g.Primera < 0 Then out.Add(Eleccion.Nada) : Continue For    ' P141..142
                Dim cuantas = CUInt(g.Cuantas And &HFF)
                For Each ix In If(cuantas = 0UI, SinTirada, Tirar(r, Indices(cuantas), Function(gg) gg.Rango(0UI, cuantas)))   ' P143..147 (hi = 0: no draw)
                    Dim en = d.Entradas(CInt(ix) + g.Primera)
                    For Each v In If(en.ChanceNone <> 0, Tirar(r, Clases(en.ChanceNone, True), Function(gg) gg.Rango(0UI, 100UI)), SinTirada)
                        If en.ChanceNone <> 0 AndAlso v <= CUInt(en.ChanceNone) Then out.Add(Eleccion.Nada) : Continue For   ' P148..155
                        ' P138..140 the copy, P156..180 the list's LLKC into it, P182 its level, P227..243 it goes back to the input context
                        out.Add(New Eleccion With {.Forma = Ley.Valida(en.Forma), .Cantidad = en.Cantidad, .Extra = en.Extra, .Crudo = en.Forma,
                                                   .Ctx = Ley.ConLlkc(nv.Ctx, d).ConNivel(esi)})
                    Next
                Next
            Next
            Return out
        End Function

        ''' <summary>The classes of the always-drawn Ent(100) of a roll (P36): the epic threshold's sides, one class without LVSG.</summary>
        Private Shared Function ClasesEpicas(umbral As UInteger?) As UInteger()
            Return If(umbral.HasValue, Clases(CInt(Math.Min(umbral.Value, 100UI)), False), SinTirada)
        End Function

        ' ---- SSE 0x1401E90F0
        ''' <summary>SSE 0x1401E90F0(list, N, count, output, mode 0, tope) from the branch <paramref name="r"/>.</summary>
        Public Function CalcSse(lk As UInteger, n0 As Integer, count As Integer, pila As UInteger(), r As T) As HashSet(Of T)
            If count = 0 Then Return Uno(r)
            Dim d = Ley.ListaDe(lk)
            If d Is Nothing Then Return Uno(r)
            AvisosDeLectura(r, lk, d)                                          ' rev6-56
            If Reentra(pila, lk) Then Avisar(r, TipoDeAviso.Ciclo, lk) : Return Uno(r)   ' rev6-44 (the app's decision)
            Return Llamar(lk, d, n0, count, Nothing, Nothing, pila, r)
        End Function

        Private Function CuerpoSse(lk As UInteger, d As Lista, n0 As Integer, count As Integer, pila As UInteger(), r As T) As HashSet(Of T)
            Dim pila2 = Mas(pila, lk)
            Dim n1 = Math.Max(1, n0)
            Dim ng = n1
            If (d.Flags And 1) <> 0 Then                                       ' 0x1401E914C..919B (mode 0): N := min(N, the entries' highest level)
                Dim mx = 0
                For Each en In d.Entradas : mx = Math.Max(mx, en.Nivel) : Next
                ng = Math.Min(n1, mx)
            End If
            If (d.Flags And 2) <> 0 Then                                       ' 0x1401E91F1
                Dim estados = Uno(r)
                For k = 1 To count
                    Dim nuevos As New HashSet(Of T)
                    For Each st In estados
                        For Each p In PickSse(d, ng, st)
                            nuevos.UnionWith(AgregarSse(p.Forma, p.Cantidad, n1, pila2, st))
                        Next
                    Next
                    estados = nuevos
                Next
                Return estados
            End If
            Dim fin As New HashSet(Of T)
            If (d.Flags And 4) <> 0 Then                                       ' 0x1401E92D4
                Dim cn = Ley.ChanceNoneDe(d)
                For Each v In Tirar(r, Clases(cn, False), Function(g) g.U32())   ' 0x1401E92DF..9312 (always draws)
                    If CLng(v Mod 100UI) < cn Then fin.Add(r) : Continue For
                    Dim estados = Uno(r)
                    For Each en In d.Entradas                                  ' without looking at the level
                        If en.Forma = 0UI OrElse en.Cantidad = 0 Then Continue For
                        Dim nuevos As New HashSet(Of T)
                        For Each st In estados
                            nuevos.UnionWith(AgregarSse(en.Forma, en.Cantidad, n1, pila2, st))
                        Next
                        estados = nuevos
                    Next
                    fin.UnionWith(estados)
                Next
                Return fin
            End If
            For Each p In PickSse(d, ng, r)
                fin.UnionWith(AgregarSse(p.Forma, p.Cantidad, n1, pila2, r))
            Next
            Return fin
        End Function

        ''' <summary>SSE: a sublist with the call's N and the tope (0x1401E9273 / 0x1401E9382); else the alta (vfunc +0x138, 0x1401E98E0); else
        ''' nothing (rev6-43: dropped).</summary>
        Private Function AgregarSse(f As UInteger, cnt As Integer, n As Integer, pila2 As UInteger(), r As T) As HashSet(Of T)
            If f = 0UI OrElse cnt = 0 Then Return Uno(r)
            If Ley.EsLista(f) Then Return CalcSse(f, n, cnt, pila2, r)
            If Ley.Agregable(f) Then Return New HashSet(Of T)(AltaSse(r, f, cnt, pila2))
            Descartar(r, f, pila2)
            Return Uno(r)
        End Function

        ''' <summary>0x1401E8D20, mode 0: every outcome (form, count) of the roll from the branch <paramref name="r"/>.</summary>
        Private Function PickSse(d As Lista, n As Integer, r As T) As List(Of (Forma As UInteger, Cantidad As Integer))
            Dim out As New List(Of (Forma As UInteger, Cantidad As Integer))
            Dim cn = Ley.ChanceNoneDe(d)
            If cn <> 0 Then
                Dim sigue = False
                For Each v In Tirar(r, Clases(cn, False), Function(g) g.U32())   ' 0x1401E8D56..8D8F
                    If CLng(v Mod 100UI) < cn Then out.Add((0UI, 0)) Else sigue = True
                Next
                If Not sigue Then Return out
            End If
            Dim niveles As New List(Of Integer)
            If (d.Flags And 8) <> 0 Then                                       ' 0x1401E8D95: «Special Loot», without tope
                For Each x In Tirar(r, Ley.XsEspeciales(n), Function(g) g.U32())   ' 0x1401E8E56..8E63
                    niveles.Add(NivelEpico(Ley._gmSl, "fSpecialLoot", Ley._nivel, n, USpecialLoot(x)))   ' 0x1401E8DC4..8EA0 (0x1406797A0: the player's level)
                Next
            Else
                Dim ebx = n
                If ConTope() AndAlso (Ley._nivel And &HFFFF) < n Then ebx = Ley._nivel And &HFFFF   ' 0x1401E8EA6..8EC1: cmovb
                niveles.Add(ebx)
            End If
            For Each ebx In niveles
                Dim g = GrupoDeTirada(d, ebx, n)                               ' 0x1401E8EC4..8F30
                If g.Primera < 0 Then out.Add((0UI, 0)) : Continue For
                Dim m = CUInt(g.Cuantas And &HFF)                              ' 0x1401E8FA3: the count in a byte
#If DEBUG Then
                ' rev6-58: the exe divides by it (0x1401E8FCE..FD2 movzx ecx, dil / div ecx), and it is never 0: a group lies inside the
                ' list, whose count is also a byte that wraps while the list is read (0x1403175E5 / SSE 0x1401E8CB7 inc byte;
                ' ComoLoLeeElExe), so no list ever holds 256 entries (the synthetic 000A08, 256 LVLO, is read empty: [lvli-ley])
                Debug.Assert(m <> 0UI, "LeveledListLaw: an SSE group of 256 entries; the reading cannot give one")
#End If
                For Each ix In Tirar(r, Indices(m), Function(gg) gg.U32())     ' 0x1401E8FBA..8FD4
                    Dim en = d.Entradas(CInt(ix Mod m) + g.Primera)
                    out.Add((en.Forma, en.Cantidad))                           ' AgregarSse looks at the form (a list, +0x138, or nothing)
                Next
            Next
            Return out
        End Function
    End Class

    ' ------------------------------------------------------------------------------------------------------------ the concrete mode
    ''' <summary>The one branch of a concrete calculation: the game's generator, the local arrays of the calls on the stack (innermost on
    ''' top), the output, every direct alta in order (L167 / L299 / L417; SSE 0x1401E92AF / 0x1401E93BC), the epic keywords added
    ''' (FO4 0x14031A2C7..2F3), rev6-43 the dropped forms and rev6-44 / rev6-56 the notices (each list, kind and form once, in the order met).</summary>
    Private NotInheritable Class RamaConcreta
        Public ReadOnly Gen As GeneradorDelJuego
        Public ReadOnly Locales As New Stack(Of List(Of Elemento))
        Public ReadOnly Salida As New List(Of Elemento)
        Public ReadOnly Altas As New List(Of (Forma As UInteger, Cantidad As Integer, Ctx As Ctx, Camino As UInteger()))
        Public ReadOnly Epicas As New List(Of UInteger)
        Public ReadOnly Descartadas As New List(Of Descartada)
        Public ReadOnly Avisos As New List(Of (Tipo As TipoDeAviso, Lista As UInteger, Forma As UInteger))
        Public Sub New(gen As GeneradorDelJuego)
            Me.Gen = gen
        End Sub
    End Class

    ''' <summary>U6b-1: the concrete mode of <see cref="Evaluador(Of T)"/> - one value per draw from the game's generator, in the exe's call
    ''' order, the calculation run whole.</summary>
    Private NotInheritable Class Concreto
        Inherits Evaluador(Of RamaConcreta)
        Public Sub New(ley As LeveledListLaw, tope As Boolean)
            MyBase.New(ley, tope)
        End Sub
        Protected Overrides Function Tirar(r As RamaConcreta, clases As UInteger(), sacar As Func(Of GeneradorDelJuego, UInteger)) As UInteger()
            Return {sacar(r.Gen)}
        End Function
        Protected Overrides Function NivelesEpicosDe(r As RamaConcreta, n As Integer, lk As UInteger, d As Lista, modo As ModoR4) As IEnumerable(Of Integer)
            Return {NivelEpico(Ley._gm, "fEpicLoot", Ley._nivel, n, r.Gen.Flt())}   ' 0x14031A21A..2C1
        End Function
        Protected Overrides Function ModoDeLaTirada(r As RamaConcreta, lk As UInteger, enTirada As Boolean) As ModoR4
            Return ModoR4.Nada
        End Function
        Protected Overrides Sub AnotarPalabraEpica(r As RamaConcreta)
            r.Epicas.Add(Ley._kwEpica)
        End Sub
        Protected Overrides Function Llamar(lk As UInteger, d As Lista, n0 As Integer, count As Integer, ctx As Ctx, dueno As String,
                                            pila As UInteger(), r As RamaConcreta) As HashSet(Of RamaConcreta)
            Return Cuerpo(lk, d, n0, count, ctx, dueno, pila, r)
        End Function
        Protected Overrides Function Abrir(r As RamaConcreta, lk As UInteger, d As Lista, count As Integer) As RamaConcreta
            r.Locales.Push(New List(Of Elemento))
            Return r
        End Function
        Protected Overrides Function Cerrar(estados As HashSet(Of RamaConcreta), r As RamaConcreta, lk As UInteger, multiplicar As Boolean, count As Integer) As HashSet(Of RamaConcreta)
            Dim loc = r.Locales.Pop()
            If multiplicar Then
                For Each e In loc                                              ' L429..445: each count times the asked count (imul, 32 bits)
                    e.Cantidad = Envolver(CLng(e.Cantidad) * count)
                Next
            End If
            Dim arriba = If(r.Locales.Count > 0, r.Locales.Peek(), r.Salida)
            For Each e In loc                                                  ' L446..469
                Alta(arriba, e.Forma, e.Cantidad, e.Extra.Lleno(), e.Ctx, e.Dueno, e.Camino)
            Next
            Return estados
        End Function
        Protected Overrides Function AltaFo4(r As RamaConcreta, f As UInteger, cnt As Integer, ex As Extra, ctx As Ctx, dueno As String,
                                             camino As UInteger()) As IEnumerable(Of (Rama As RamaConcreta, Nueva As Boolean))
            r.Altas.Add((f, cnt, ctx, camino))
            Return {(r, Alta(r.Locales.Peek(), f, cnt, ex, ctx, dueno, camino))}
        End Function
        Protected Overrides Function AltaSse(r As RamaConcreta, f As UInteger, cnt As Integer, camino As UInteger()) As IEnumerable(Of RamaConcreta)
            r.Altas.Add((f, cnt, LeveledListLaw.Ctx.Cero, camino))
            Return {r}
        End Function
        Protected Overrides Function Lleno(r As RamaConcreta, d As Lista) As Boolean
            Return d.MaxCount <> 0 AndAlso r.Locales.Peek().Count >= d.MaxCount   ' L325..338: the new elements counted from the empty array
        End Function
        Protected Overrides Function Cortar(r As RamaConcreta, d As Lista) As RamaConcreta
            Dim loc = r.Locales.Peek()
            If loc.Count > d.MaxCount Then loc.RemoveRange(d.MaxCount, loc.Count - d.MaxCount)
            Return r
        End Function
        Protected Overrides Function Avanzar(r As RamaConcreta, lk As UInteger, pos As Integer) As RamaConcreta
            Return r
        End Function
        Protected Overrides Sub Avisar(r As RamaConcreta, tipo As TipoDeAviso, lk As UInteger, Optional forma As UInteger = 0UI)
            If Not r.Avisos.Contains((tipo, lk, forma)) Then r.Avisos.Add((tipo, lk, forma))
        End Sub
        Protected Overrides Sub Descartar(r As RamaConcreta, forma As UInteger, camino As UInteger())
            If forma <> 0UI Then r.Descartadas.Add(New Descartada(forma, camino))   ' 0 = no form (L253..260 / L113..118): nothing to report
        End Sub
    End Class

    ''' <summary>rev6-36: the WHOLE output of one calculation of <paramref name="lista"/> (LVLN or LVLI) with count 1 and N =
    ''' <paramref name="n"/> - FO4 0x140317630(list, N, 1, output, mode 0, <paramref name="tope"/>, null context), SSE 0x1401E90F0 - with
    ''' <paramref name="gen"/>, run whole; the player's level is the law's level (P-NIVEL). FO4: the output array in its order (each result
    ''' merged by 0x140318190); SSE: the altas in order (SSE has no context and the outfit takes each ARMO at its first appearance, which is
    ''' the merged output's order). The caller holds <c>gen.Bloque</c> if the resolution must be one uninterrupted sequence. rev6-43 /
    ''' rev6-44 / rev6-56: with the dropped forms and the notices.</summary>
    Public Function Calcular(lista As UInteger, n As Integer, tope As Boolean, gen As GeneradorDelJuego) As Calculado
        Dim r = Ejecutar(lista, n, tope, gen)
        Dim salidas As IReadOnlyList(Of Salida)
        If _juego = Juego.Fallout4 Then
            salidas = r.Salida.Select(Function(e) New Salida(e.Forma, e.Cantidad, e.Ctx.ComoContexto(), e.Camino)).ToList()
        Else
            salidas = r.Altas.Select(Function(a) New Salida(a.Forma, a.Cantidad, ObjectTemplateSelectorLaw.Contexto.Nulo, a.Camino)).ToList()
        End If
        Return New Calculado(salidas, r.Descartadas.ToArray(), AvisosDe(r))
    End Function

    Private Function Ejecutar(lista As UInteger, n As Integer, tope As Boolean, gen As GeneradorDelJuego) As RamaConcreta
        Dim ev As New Concreto(Me, tope)
        Dim r As New RamaConcreta(gen)
        If _juego = Juego.Fallout4 Then
            ev.CalcFo4(lista, n, 1, Nothing, Nothing, Array.Empty(Of UInteger)(), r)
        Else
            ev.CalcSse(lista, n, 1, Array.Empty(Of UInteger)(), r)
        End If
        Return r
    End Function

    ''' <summary>Both say that the plugin is broken: Fault.</summary>
    Private Function AvisosDe(r As RamaConcreta) As IReadOnlyList(Of ResolutionNotice)
        Return r.Avisos.Select(Function(a) ResolutionNotice.Fault(TextoDeAviso(a.Tipo, a.Lista, a.Forma))).ToArray()
    End Function

    ''' <summary>One calculation of an LVLN with count 1 at the law's level, without tope (the spawn's caller 0x140317DE0), run whole: the
    ''' projection of <see cref="Calcular"/> on its first NPC alta (the actor keeps the first, r5_lvln_ley.md §1), with that alta's path and
    ''' context (rev6-37) and the epic keywords of the calculation. The caller holds <c>gen.Bloque</c>.</summary>
    Public Function Sortear(lista As UInteger, gen As GeneradorDelJuego) As Resultado
        Dim r = Ejecutar(lista, _nivel, False, gen)
        For Each a In r.Altas
            If EsNpc(a.Forma) Then
                Dim ctx = If(_juego = Juego.Fallout4, a.Ctx.ComoContexto(), ObjectTemplateSelectorLaw.Contexto.Nulo)
                Return New Resultado(a.Forma, a.Camino, r.Epicas.ToArray(), ctx, AvisosDe(r))
            End If
        Next
        Return New Resultado(0UI, Array.Empty(Of UInteger)(), Array.Empty(Of UInteger)(), ObjectTemplateSelectorLaw.Contexto.Vacio, AvisosDe(r))
    End Function

#If DEBUG Then
    ''' <summary>The library's mutant <c>cantidad-pondera</c> is in force (control 6.C runs it with --lib-mutant; EstadoAbGate [lvln-app]).</summary>
    Public Shared ReadOnly Property MutanteCantidadPondera As Boolean
        Get
            Return Fo4GBufferConstants.GateMutantOn("cantidad-pondera")
        End Get
    End Property

    ''' <summary>The mutant <c>cantidad-pondera</c> (sonda_paso6\sonda6.py base_pick in mode cantidad-pondera): the rule of the base S6
    ''' (NpcStateResolver.PickWeightedRandomFromLVLN of the base: every NPC entry weighted by its count, each sublist entry rolls inside
    ''' «count» times, no level, no chance none) with the game's generator, Ent(count). No path, no epic keyword. Not the law: only the
    ''' mutant uses it, for a slot's roll (not the section-2 gesture's, which the sonda keeps on the law).</summary>
    Public Function SortearPonderadoPorCantidad(lista As UInteger, gen As GeneradorDelJuego) As Resultado
        Return New Resultado(Ponderado(lista, gen, New HashSet(Of UInteger)()), Array.Empty(Of UInteger)(), Array.Empty(Of UInteger)(),
                             ObjectTemplateSelectorLaw.Contexto.Vacio, Array.Empty(Of String)())
    End Function

    Private Function Ponderado(lk As UInteger, gen As GeneradorDelJuego, vis As HashSet(Of UInteger)) As UInteger
        Dim d = ListaDe(lk)
        If d Is Nothing OrElse Not vis.Add(lk) Then Return 0UI
        Dim pesadas As New List(Of UInteger)
        For Each e In d.Entradas
            If e.Forma = 0UI Then Continue For
            Dim w = Math.Max(e.Cantidad, 1)
            If EsNpc(e.Forma) Then
                For k = 1 To w : pesadas.Add(e.Forma) : Next
            ElseIf EsLista(e.Forma) Then
                For k = 1 To w
                    Dim s = Ponderado(e.Forma, gen, New HashSet(Of UInteger)(vis))
                    If s <> 0UI Then pesadas.Add(s)
                Next
            End If
        Next
        If pesadas.Count = 0 Then Return 0UI
        Return pesadas(gen.Ent(pesadas.Count))
    End Function
#End If

    ' ------------------------------------------------------------------------------------------------------------ rev6-39 / U6b-2: «can it come out»
    ''' <summary>rev6-39: one worn garment of a realization, as the recognizer compares it: the terminal ARMO, the path of lists of its
    ''' first alta (outermost first), and the epic flag with its level (a non-epic result's level is the roll's, N with the outfit's tope
    ''' and N = the player = the List level, P64..70 / P182 / L288..293: it is re-levelled with the List level, Contexto.ConNivel).</summary>
    Public Structure PrendaObjetivo
        Public Terminal As UInteger
        Public Camino As IReadOnlyList(Of UInteger)
        Public Epica As Boolean
        Public NivelEpico As UInteger
    End Structure

    ''' <summary>rev6-39 (P36-2 (a), decisiones_usuario.md:151); U6b-2 (diseno\rev6_36_reconocedor_rapido.md §2): THE MEMBERSHIP TEST - the
    ''' calculation's body (<see cref="Evaluador(Of T)"/>, the same one <see cref="Calcular"/> runs: no second law) in its recognition mode:
    ''' every class of every draw (a threshold's two sides, every index of a group, every epic or «Special Loot» level), over SETS of
    ''' states (i, P) with a memo per target (§2.2-2.5). Each alta that reaches the output in its final order is checked against
    ''' <paramref name="objetivo"/> from <paramref name="desde"/> (a terminal already worn is the outfit's merge, 0x140504103..16F: the
    ''' first wins; a form that is not an ARMO, <paramref name="terminalDe"/> 0, is not worn), and a branch that cannot give it ends there.
    ''' Returns every index of <paramref name="objetivo"/> the list can end at. Successive calls with the same target (the INAM of one
    ''' outfit, OutfitResolver.PuedeSalir) share the memo. The cycle guard is the calculation's (<see cref="Reentra"/>).</summary>
    Public Function Reconocer(lista As UInteger, n As Integer, tope As Boolean, objetivo As IReadOnlyList(Of PrendaObjetivo), desde As Integer,
                              terminalDe As Func(Of UInteger, UInteger)) As HashSet(Of Integer)
        If _reconocimiento Is Nothing OrElse Not _reconocimiento.EsPara(objetivo, terminalDe, tope) Then
            _reconocimiento = New Reconocimiento(Me, tope, objetivo, terminalDe)
        End If
        Dim r0 As New Estado(desde, Array.Empty(Of Arreglo)())
        Dim fin = If(_juego = Juego.Fallout4,
                     _reconocimiento.CalcFo4(lista, n, 1, Nothing, Nothing, Array.Empty(Of UInteger)(), r0),
                     _reconocimiento.CalcSse(lista, n, 1, Array.Empty(Of UInteger)(), r0))
        Return New HashSet(Of Integer)(fin.Select(Function(s) s.I))
    End Function
    Private _reconocimiento As Reconocimiento

    Private Function Iguala(o As PrendaObjetivo, t As UInteger, ctx As Ctx, camino As UInteger()) As Boolean
        If o.Terminal <> t OrElse o.Camino.Count <> camino.Length Then Return False
        For k = 0 To camino.Length - 1
            If o.Camino(k) <> camino(k) Then Return False
        Next
        Dim epica = _juego = Juego.Fallout4 AndAlso ctx.Epica
        If o.Epica <> epica Then Return False
        Return Not epica OrElse o.NivelEpico = CUInt(ctx.Nivel And &HFFFFFFFFL)
    End Function

    ''' <summary>A sequence of FormIDs with structural equality (a stack, a path prefix, a set of lists in order): the memo's keys.</summary>
    Private NotInheritable Class Secuencia
        Public ReadOnly Valores As UInteger()
        Private ReadOnly _hash As Integer
        Public Sub New(valores As UInteger())
            Me.Valores = valores
            Dim h = valores.Length
            For Each v In valores : h = HashCode.Combine(h, v) : Next
            _hash = h
        End Sub
        Public Overrides Function Equals(obj As Object) As Boolean
            Dim o = TryCast(obj, Secuencia)
            Return o IsNot Nothing AndAlso o._hash = _hash AndAlso o.Valores.SequenceEqual(Valores)
        End Function
        Public Overrides Function GetHashCode() As Integer
            Return _hash
        End Function
    End Class

    ''' <summary>§2.3: the identity 0x140318190 compares of an element of a watched array - form, owner, extra (kept «full»: an absent one is
    ''' the empty {0, 0, 1.0}, 0x140271210, which compares the same: <see cref="Extra.EsVacio"/> / <see cref="Extra.Igual"/>) and context.</summary>
    Private NotInheritable Class Identidad
        Public ReadOnly Forma As UInteger
        Public ReadOnly Dueno As String
        Public ReadOnly Extra As Extra
        Public ReadOnly Ctx As Ctx
        Private ReadOnly _hash As Integer
        Public Sub New(forma As UInteger, dueno As String, extra As Extra, ctx As Ctx)
            Me.Forma = forma : Me.Dueno = dueno : Me.Extra = extra.Lleno() : Me.Ctx = ctx
            _hash = HashCode.Combine(forma, If(dueno, ""), Me.Extra.Dueno, Me.Extra.Rango, Me.Extra.Condicion, ctx.GetHashCode())
        End Sub
        Public Overrides Function Equals(obj As Object) As Boolean
            Dim o = TryCast(obj, Identidad)
            Return o IsNot Nothing AndAlso o._hash = _hash AndAlso o.Forma = Forma AndAlso String.Equals(o.Dueno, Dueno, StringComparison.Ordinal) AndAlso
                   o.Extra.Dueno = Extra.Dueno AndAlso o.Extra.Rango = Extra.Rango AndAlso o.Extra.Condicion.Equals(Extra.Condicion) AndAlso o.Ctx.Equals(Ctx)
        End Function
        Public Overrides Function GetHashCode() As Integer
            Return _hash
        End Function
    End Class

    ''' <summary>§2.3: one watched array of P - its list, the entry the «Use All» walk is at (0..: «Use All»; -1 a roll or a «for each» of one
    ''' turn; -2 a «for each» of two or more), its LVLM (0 = none), how many elements it has (counted only with LVLM, L325..338) and the
    ''' identities still able to merge.</summary>
    Private NotInheritable Class Arreglo
        Public ReadOnly Lk As UInteger
        Public ReadOnly Pos As Integer
        Public ReadOnly Mx As Integer
        Public ReadOnly Cuantos As Integer
        Public ReadOnly Ids As Identidad()
        Private ReadOnly _hash As Integer
        Public Sub New(lk As UInteger, pos As Integer, mx As Integer, cuantos As Integer, ids As Identidad())
            Me.Lk = lk : Me.Pos = pos : Me.Mx = mx : Me.Cuantos = cuantos : Me.Ids = ids
            Dim h = HashCode.Combine(lk, pos, mx, cuantos, ids.Length)
            Dim x = 0
            For Each i In ids : x = x Xor i.GetHashCode() : Next   ' a set: the order of its elements does not count
            _hash = HashCode.Combine(h, x)
        End Sub
        Public Overrides Function Equals(obj As Object) As Boolean
            Dim o = TryCast(obj, Arreglo)
            If o Is Nothing OrElse o._hash <> _hash OrElse o.Lk <> Lk OrElse o.Pos <> Pos OrElse o.Mx <> Mx OrElse o.Cuantos <> Cuantos OrElse
               o.Ids.Length <> Ids.Length Then Return False
            Return New HashSet(Of Identidad)(Ids).SetEquals(o.Ids)
        End Function
        Public Overrides Function GetHashCode() As Integer
            Return _hash
        End Function
    End Class

    ''' <summary>§2.3: a state of the recognizer - i, the garments of the target that already came out, and P, the watched arrays from the
    ''' outermost.</summary>
    Private NotInheritable Class Estado
        Public ReadOnly I As Integer
        Public ReadOnly P As Arreglo()
        Private ReadOnly _hash As Integer
        Public Sub New(i As Integer, p As Arreglo())
            Me.I = i : Me.P = p
            Dim h = HashCode.Combine(i, p.Length)
            For Each a In p : h = HashCode.Combine(h, a.GetHashCode()) : Next
            _hash = h
        End Sub
        Public Overrides Function Equals(obj As Object) As Boolean
            Dim o = TryCast(obj, Estado)
            If o Is Nothing OrElse o._hash <> _hash OrElse o.I <> I OrElse o.P.Length <> P.Length Then Return False
            For k = 0 To P.Length - 1
                If Not o.P(k).Equals(P(k)) Then Return False
            Next
            Return True
        End Function
        Public Overrides Function GetHashCode() As Integer
            Return _hash
        End Function
    End Class

    ''' <summary>§2.5: the key of a call in the memo - (list, N, count, the context without its level, owner, pila′, cycle, state).</summary>
    Private NotInheritable Class ClaveMemo
        Private ReadOnly Lk As UInteger, N0 As Integer, Count As Integer, CtxSinNivel As Ctx, Dueno As String
        Private ReadOnly Pila As Secuencia, Ciclo As Secuencia, Est As Estado
        Private ReadOnly _hash As Integer
        Public Sub New(lk As UInteger, n0 As Integer, count As Integer, ctxSinNivel As Ctx, dueno As String, pila As Secuencia, ciclo As Secuencia, est As Estado)
            Me.Lk = lk : Me.N0 = n0 : Me.Count = count : Me.CtxSinNivel = ctxSinNivel : Me.Dueno = dueno : Me.Pila = pila : Me.Ciclo = ciclo : Me.Est = est
            _hash = HashCode.Combine(lk, n0, count, If(ctxSinNivel Is Nothing, 0, ctxSinNivel.GetHashCode()), If(dueno, ""),
                                     If(pila Is Nothing, 0, pila.GetHashCode()), ciclo.GetHashCode(), est.GetHashCode())
        End Sub
        Public Overrides Function Equals(obj As Object) As Boolean
            Dim o = TryCast(obj, ClaveMemo)
            Return o IsNot Nothing AndAlso o._hash = _hash AndAlso o.Lk = Lk AndAlso o.N0 = N0 AndAlso o.Count = Count AndAlso
                   Object.Equals(o.CtxSinNivel, CtxSinNivel) AndAlso String.Equals(o.Dueno, Dueno, StringComparison.Ordinal) AndAlso
                   Object.Equals(o.Pila, Pila) AndAlso o.Ciclo.Equals(Ciclo) AndAlso o.Est.Equals(Est)
        End Function
        Public Overrides Function GetHashCode() As Integer
            Return _hash
        End Function
    End Class

    ''' <summary>U6b-2 (diseno\rev6_36_reconocedor_rapido.md §2.2-2.5): the recognition mode of <see cref="Evaluador(Of T)"/> - every class of
    ''' every draw, over sets of states (i, P), with a memo that lives one target (one OutfitResolver.PuedeSalir). The observer is the one of
    ''' rev6-39: a terminal already worn is the outfit's merge, a form that is not an ARMO is not worn, else it must be the next garment.
    ''' The four reductions of the state are exact (§2.3-2.4, each with its citation): R1 an element goes up into the caller's array when it
    ''' is new in its own (L446..469 in the same order, the caller suspended); R2 the outermost LVLM list's own output is judged element by
    ''' element as it enters, the first LVLM (L339..361 keep the first); R3 a full LVLM array changes nothing more (L339..362); R4 the epic
    ''' levels of a roll with the same group and the same answer to «is it a garment's epic level» are one (P71..136, L119..138 /
    ''' L388..401: the sublist receives the ORIGINAL N; Iguala). Only the identities whose form can still reach an array are kept (A28).</summary>
    Private NotInheritable Class Reconocimiento
        Inherits Evaluador(Of Estado)
        Private ReadOnly _objetivo As IReadOnlyList(Of PrendaObjetivo)
        Private ReadOnly _terminalDe As Func(Of UInteger, UInteger)
        Private ReadOnly _previos As HashSet(Of UInteger)()
        Private ReadOnly _prefijos As New HashSet(Of Secuencia)
        Private ReadOnly _nivelesObjetivo As HashSet(Of Integer)
        Private ReadOnly _memo As New Dictionary(Of ClaveMemo, HashSet(Of Estado))
        Private ReadOnly _terminales As New Dictionary(Of UInteger, UInteger)
#If DEBUG Then
        Private ReadOnly _ignoraNivel As Boolean = Mutante("reconocedor-sin-nivel")   ' rev6-39 mutant (EstadoAbGate --selector [atuendo-puede-salir])
        Protected Overrides ReadOnly Property IgnoraNivel As Boolean
            Get
                Return _ignoraNivel
            End Get
        End Property
#End If

        Public Sub New(ley As LeveledListLaw, tope As Boolean, objetivo As IReadOnlyList(Of PrendaObjetivo), terminalDe As Func(Of UInteger, UInteger))
            MyBase.New(ley, tope)
            _objetivo = objetivo : _terminalDe = terminalDe
            _previos = Enumerable.Range(0, objetivo.Count + 1).Select(Function(i) New HashSet(Of UInteger)(objetivo.Take(i).Select(Function(o) o.Terminal))).ToArray()
            For Each o In objetivo
                For q = 0 To o.Camino.Count : _prefijos.Add(New Secuencia(o.Camino.Take(q).ToArray())) : Next
            Next
            _nivelesObjetivo = New HashSet(Of Integer)(objetivo.Where(Function(o) o.Epica).Select(Function(o) CInt(o.NivelEpico)))
        End Sub

        ''' <summary>The same target, observer and tope (the memo is valid).</summary>
        Public Function EsPara(objetivo As IReadOnlyList(Of PrendaObjetivo), terminalDe As Func(Of UInteger, UInteger), tope As Boolean) As Boolean
            Return objetivo Is _objetivo AndAlso terminalDe Is _terminalDe AndAlso tope = Me.Tope
        End Function

        ' ---- the observer (rev6-39)
        Private Function Terminal(f As UInteger) As UInteger
            Dim t As UInteger
            If Not _terminales.TryGetValue(f, t) Then t = _terminalDe(f) : _terminales(f) = t
            Return t
        End Function
        ''' <summary>The next i, or -1 (the branch cannot give the target).</summary>
        Private Function Observar(i As Integer, f As UInteger, ctx As Ctx, camino As UInteger()) As Integer
            Dim t = Terminal(f)
            If t = 0UI OrElse _previos(i).Contains(t) Then Return i
            If i < _objetivo.Count AndAlso Ley.Iguala(_objetivo(i), t, ctx, camino) Then Return i + 1
            Return -1
        End Function

        ' ---- the mode
        Protected Overrides Function Tirar(r As Estado, clases As UInteger(), sacar As Func(Of GeneradorDelJuego, UInteger)) As UInteger()
            Return clases
        End Function
        Protected Overrides Sub AnotarPalabraEpica(r As Estado)
        End Sub
        Protected Overrides Sub Avisar(r As Estado, tipo As TipoDeAviso, lk As UInteger, Optional forma As UInteger = 0UI)
        End Sub
        Protected Overrides Sub Descartar(r As Estado, forma As UInteger, camino As UInteger())
        End Sub

        ''' <summary>§2.5: the call with its memo.</summary>
        Protected Overrides Function Llamar(lk As UInteger, d As Lista, n0 As Integer, count As Integer, ctx As Ctx, dueno As String,
                                            pila As UInteger(), r As Estado) As HashSet(Of Estado)
            ' pila′: the whole stack if a garment's path starts with it or P is not empty (the elements keep their path); else «ajena»: no
            ' garment can come out from below, so every alta of a terminal not worn prunes and the rest do not change i, whatever the stack
            Dim sp = If(r.P.Length > 0 OrElse _prefijos.Contains(New Secuencia(Mas(pila, lk))), New Secuencia(pila), Nothing)
            Dim alc = Alcanza(lk)
            Dim ciclo = New Secuencia(pila.Where(Function(l) alc.Contains(l)).OrderBy(Function(l) l).ToArray())   ' all Reentra looks at
            ' the context without its level: the epic flag and the pairs are read (Iguala, 0x140318190); the input level never (every alta
            ' writes it first: P182, L288..293; the sublist receives the ORIGINAL N, L119..138 / L388..401)
            Dim clave As New ClaveMemo(lk, n0, count, If(ctx Is Nothing, Nothing, ctx.ConNivel(0)), dueno, sp, ciclo, r)
            Dim res As HashSet(Of Estado) = Nothing
            If Not _memo.TryGetValue(clave, res) Then
                res = Cuerpo(lk, d, n0, count, ctx, dueno, pila, r)
                _memo(clave) = res
            End If
            Return res
        End Function

        Protected Overrides Function Abrir(r As Estado, lk As UInteger, d As Lista, count As Integer) As Estado
            If Not Mira(r, lk) Then Return r
            Dim mx = If(EsLvlm(lk), d.MaxCount And &HFF, 0)
            Dim usoTodo = (d.Flags And 2) = 0 AndAlso (d.Flags And 4) <> 0
            Dim pos0 = If(usoTodo, 0, If((d.Flags And 2) <> 0 AndAlso count >= 2, -2, -1))
            Dim p2(r.P.Length) As Arreglo
            Array.Copy(r.P, p2, r.P.Length)
            p2(r.P.Length) = New Arreglo(lk, pos0, mx, 0, Array.Empty(Of Identidad)())
            Return New Estado(r.I, p2)
        End Function

        ''' <summary>The call watches its array: it is under a watched one, or the exe looks at its own (LVLM, L325..362; a WEAP with LNAM,
        ''' A202..208).</summary>
        Private Function Mira(r As Estado, lk As UInteger) As Boolean
            Return r.P.Length > 0 OrElse MiraContenido(lk)
        End Function

        ''' <summary>R1 already sent every new element up: the call's own array goes.</summary>
        Protected Overrides Function Cerrar(estados As HashSet(Of Estado), r As Estado, lk As UInteger, multiplicar As Boolean, count As Integer) As HashSet(Of Estado)
            If Not Mira(r, lk) Then Return estados
            Return New HashSet(Of Estado)(estados.Select(Function(s) New Estado(s.I, s.P.Take(s.P.Length - 1).ToArray())))
        End Function

        Protected Overrides Function AltaFo4(r As Estado, f As UInteger, cnt As Integer, ex As Extra, ctx As Ctx, dueno As String,
                                             camino As UInteger()) As IEnumerable(Of (Rama As Estado, Nueva As Boolean))
            Dim i = r.I
            ' without an LVLM on the stack the alta is judged at once (an LVLM on the stack <=> an LVLM array in P: every LVLM watches)
            If Not r.P.Any(Function(a) a.Mx <> 0) Then
                i = Observar(i, f, ctx, camino)
                If i < 0 Then Return Array.Empty(Of (Rama As Estado, Nueva As Boolean))()
            End If
            If r.P.Length = 0 Then Return {(New Estado(i, r.P), True)}     ' no watched array: no WEAP with LNAM in this list
            Return Subir(i, r.P, f, ex, dueno, ctx, camino)
        End Function

        Protected Overrides Function AltaSse(r As Estado, f As UInteger, cnt As Integer, camino As UInteger()) As IEnumerable(Of Estado)
            Dim i = Observar(r.I, f, LeveledListLaw.Ctx.Cero, camino)                     ' SSE: no context, no LVLM
            If i < 0 Then Return Array.Empty(Of Estado)()
            Return {New Estado(i, r.P)}
        End Function

        ''' <summary>R1-R3: the alta of (f, ex, owner, context) in the own array (the last of P) and, while it is new, in the ones above (with
        ''' the extra «full» and the element's owner, L446..469 / L457..458); R2: at the outermost LVLM array it is judged.</summary>
        Private Function Subir(i As Integer, p As Arreglo(), f As UInteger, ex As Extra, dueno As String, ctx As Ctx, camino As UInteger()) As IEnumerable(Of (Rama As Estado, Nueva As Boolean))
            Dim q = p.ToArray()
            Dim nueva = False
            Dim primeraLvlm = Array.FindIndex(q, Function(arr) arr.Mx <> 0)
            Dim exE = ex
            For lv = q.Length - 1 To 0 Step -1
                Dim a = q(lv)
                If a.Mx <> 0 AndAlso a.Cuantos >= a.Mx Then Exit For          ' R3: what enters is cut
                Dim seFunde = False
                For Each x In a.Ids
                    If MismaIdentidad(x.Forma, x.Extra, x.Dueno, x.Ctx, f, exE, dueno, ctx) Then seFunde = True : Exit For
                Next
                If seFunde Then Exit For                                        ' merged: it does not go up
                Dim ids = a.Ids
                If Guardar(a.Lk, a.Pos, f) Then
                    Dim id As New Identidad(f, dueno, exE, ctx)
                    If Not ids.Contains(id) Then ids = ids.Append(id).ToArray()
                End If
                q(lv) = New Arreglo(a.Lk, a.Pos, a.Mx, If(a.Mx <> 0, a.Cuantos + 1, 0), ids)
                If lv = q.Length - 1 Then nueva = True
                If lv = primeraLvlm Then                                       ' R2: the outermost LVLM list's own output, in order
                    i = Observar(i, f, ctx, camino)
                    If i < 0 Then Return Array.Empty(Of (Rama As Estado, Nueva As Boolean))()
                End If
                exE = exE.Lleno()                                              ' L457..458: it goes up «full», with the element's owner
            Next
            Return {(New Estado(i, q), nueva)}
        End Function

        Protected Overrides Function Lleno(r As Estado, d As Lista) As Boolean
            If r.P.Length = 0 Then Return False
            Dim a = r.P(r.P.Length - 1)
            Return a.Mx <> 0 AndAlso a.Cuantos >= a.Mx                           ' L325..338
        End Function
        Protected Overrides Function Cortar(r As Estado, d As Lista) As Estado
            Return r                                                           ' R3: nothing beyond LVLM was ever counted
        End Function
        Protected Overrides Function Avanzar(r As Estado, lk As UInteger, pos As Integer) As Estado
            If r.P.Length = 0 Then Return r
            Dim a = r.P(r.P.Length - 1)
            Dim fut = Futuras(a.Lk, pos)
            Dim q = r.P.ToArray()
            q(q.Length - 1) = New Arreglo(a.Lk, pos, a.Mx, a.Cuantos, a.Ids.Where(Function(x) fut.Contains(x.Forma)).ToArray())
            Return New Estado(r.I, q)
        End Function

        ' ---- R4
        Protected Overrides Function ModoDeLaTirada(r As Estado, lk As UInteger, enTirada As Boolean) As ModoR4
            If Not enTirada Then Return ModoR4.Nada                            ' «Use All»: its epic level is the sublists' N (L223..225 -> L273..317)
            If r.P.Length = 0 AndAlso SinArregloDebajo(lk) Then Return ModoR4.Todo   ' nobody compares identities
            Dim k = (lk, New Secuencia(r.P.SelectMany(Function(a) {a.Lk, CUInt(a.Pos And &HFFFFFFFFL)}).ToArray()))
            Dim m As ModoR4
            If Not _r4.TryGetValue(k, m) Then
                Dim directas = Ley.ListaDe(lk).Entradas.Select(Function(e) e.Forma).Where(Function(g) EsAgregableForma(g)).ToList()
                m = If(r.P.All(Function(a) directas.All(Function(g) Not Guardar(a.Lk, a.Pos, g))), ModoR4.Niveles, ModoR4.Nada)
                _r4(k) = m
            End If
            Return m
        End Function
        Private ReadOnly _r4 As New Dictionary(Of (UInteger, Secuencia), ModoR4)

        Protected Overrides Function NivelesEpicosDe(r As Estado, n As Integer, lk As UInteger, d As Lista, modo As ModoR4) As IEnumerable(Of Integer)
            Dim todos = Ley.NivelesEpicos(n)
            If modo = ModoR4.Nada Then Return todos
            Dim reps As Integer() = Nothing
            If Not _reps.TryGetValue((lk, n), reps) Then
                ' one level per (group, «is it a garment's epic level»): the group is all the rest of the roll looks at (P71..136)
                Dim vistos As New Dictionary(Of (Integer, Integer, Integer), Integer)
                For Each l In todos
                    Dim g = GrupoDeTirada(d, l, n)
                    Dim kk = (g.Primera, g.Cuantas, If(_nivelesObjetivo.Contains(l), l, Integer.MinValue))
                    If Not vistos.ContainsKey(kk) Then vistos(kk) = l
                Next
                reps = vistos.Values.ToArray()
                _reps((lk, n)) = reps
            End If
            Return reps
        End Function
        Private ReadOnly _reps As New Dictionary(Of (UInteger, Integer), Integer())

        ' ---- what the lists can do (static: a property of the lists, §2.3)
        Private Function EsAgregableForma(f As UInteger) As Boolean
            Return f <> 0UI AndAlso Not Ley.EsLista(f) AndAlso Ley.Agregable(f)
        End Function

        ''' <summary>The lists the calculation of <paramref name="lk"/> can open (entries and a WEAP's ammo list), <paramref name="lk"/> included.</summary>
        Private Function Alcanza(lk As UInteger) As HashSet(Of UInteger)
            Dim r As HashSet(Of UInteger) = Nothing
            If _alcanza.TryGetValue(lk, r) Then Return r
            r = New HashSet(Of UInteger)
            Dim pila As New Stack(Of UInteger)
            pila.Push(lk)
            While pila.Count > 0
                Dim l = pila.Pop()
                If r.Contains(l) OrElse Not Ley.EsLista(l) Then Continue While
                r.Add(l)
                For Each e In Ley.ListaDe(l).Entradas
                    If Ley.EsLista(e.Forma) Then pila.Push(e.Forma)
                    Dim m = Ley.MunicionDe(e.Forma)
                    If m <> 0UI Then pila.Push(m)
                Next
            End While
            _alcanza(lk) = r
            Return r
        End Function
        Private ReadOnly _alcanza As New Dictionary(Of UInteger, HashSet(Of UInteger))

        ''' <summary>The forms (not lists) an entry of form <paramref name="f"/> can add: itself, or what its lists reach; and a WEAP's ammo.</summary>
        Private Function FormasDe(f As UInteger) As HashSet(Of UInteger)
            Dim r As HashSet(Of UInteger) = Nothing
            If _formas.TryGetValue(f, r) Then Return r
            r = New HashSet(Of UInteger)
            Dim ls As New HashSet(Of UInteger)
            If Ley.EsLista(f) Then ls.UnionWith(Alcanza(f))
            If EsAgregableForma(f) Then
                r.Add(f)
                Dim m = Ley.MunicionDe(f)
                If m <> 0UI Then ls.UnionWith(Alcanza(m))
            End If
            For Each l In ls
                For Each e In Ley.ListaDe(l).Entradas
                    If EsAgregableForma(e.Forma) Then r.Add(e.Forma)
                Next
            Next
            _formas(f) = r
            Return r
        End Function
        Private ReadOnly _formas As New Dictionary(Of UInteger, HashSet(Of UInteger))

        ''' <summary>The forms that can still enter the local array of <paramref name="lk"/>: «Use All» at the entry <paramref name="pos"/> -> the
        ''' entries from there; a roll or a «for each» (pos &lt; 0) -> every entry (each turn draws over all).</summary>
        Private Function Futuras(lk As UInteger, pos As Integer) As HashSet(Of UInteger)
            Dim r As HashSet(Of UInteger) = Nothing
            If _futuras.TryGetValue((lk, pos), r) Then Return r
            r = New HashSet(Of UInteger)
            Dim ents = Ley.ListaDe(lk).Entradas
            For q = Math.Max(pos, 0) To ents.Length - 1
                If ents(q).Forma <> 0UI Then r.UnionWith(FormasDe(ents(q).Forma))
            Next
            _futuras((lk, pos)) = r
            Return r
        End Function
        Private ReadOnly _futuras As New Dictionary(Of (UInteger, Integer), HashSet(Of UInteger))

        ''' <summary>How many altas of each form an ENTRY of form <paramref name="f"/> and count <paramref name="cnt"/> can give - a bound from
        ''' above, saturated at 2, that ignores levels and chance none (keeping more only costs: no answer changes). A list already in
        ''' <paramref name="vis"/> gives nothing (Reentra). «for each» = cnt turns of a roll; «Use All» = the sum of its entries; a roll = the
        ''' maximum; a WEAP adds its ammo.</summary>
        Private Function Mult(f As UInteger, cnt As Integer, vis As UInteger()) As Dictionary(Of UInteger, Integer)
            Dim k = (f, Math.Min(cnt, 2), New Secuencia(vis))
            Dim out As Dictionary(Of UInteger, Integer) = Nothing
            If _mult.TryGetValue(k, out) Then Return out
            out = New Dictionary(Of UInteger, Integer)
            Dim suma = Sub(a As Dictionary(Of UInteger, Integer), b As Dictionary(Of UInteger, Integer))
                           For Each kv In b
                               Dim x As Integer
                               a.TryGetValue(kv.Key, x)
                               a(kv.Key) = Math.Min(2, x + kv.Value)
                           Next
                       End Sub
            Dim maxi = Sub(a As Dictionary(Of UInteger, Integer), b As Dictionary(Of UInteger, Integer))
                           For Each kv In b
                               Dim x As Integer
                               a.TryGetValue(kv.Key, x)
                               a(kv.Key) = Math.Max(x, kv.Value)
                           Next
                       End Sub
            If f = 0UI OrElse cnt = 0 Then
            ElseIf Ley.EsLista(f) Then
                If Array.IndexOf(vis, f) < 0 Then
                    Dim d = Ley.ListaDe(f)
                    Dim v2 = vis.Append(f).OrderBy(Function(x) x).ToArray()
                    If (d.Flags And 2) <> 0 Then
                        Dim una As New Dictionary(Of UInteger, Integer)
                        For Each e In d.Entradas : maxi(una, Mult(e.Forma, e.Cantidad, v2)) : Next
                        For q = 1 To Math.Min(cnt, 2) : suma(out, una) : Next
                    ElseIf (d.Flags And 4) <> 0 Then
                        For Each e In d.Entradas : suma(out, Mult(e.Forma, e.Cantidad, v2)) : Next
                    Else
                        For Each e In d.Entradas : maxi(out, Mult(e.Forma, e.Cantidad, v2)) : Next
                    End If
                End If
            ElseIf EsAgregableForma(f) Then
                out(f) = 1
                Dim m = Ley.MunicionDe(f)
                If m <> 0UI Then suma(out, Mult(m, cnt, vis))
            End If
            _mult(k) = out
            Return out
        End Function
        Private ReadOnly _mult As New Dictionary(Of (UInteger, Integer, Secuencia), Dictionary(Of UInteger, Integer))

        ''' <summary>§2.3 <c>guardar</c>: the identity of an alta of form <paramref name="f"/> in the array (<paramref name="lk"/>,
        ''' <paramref name="pos"/>) is kept if ANOTHER alta of f can reach it later (A28: it merges only with the same form): «Use All» at the
        ''' entry k -> f in a later entry, or the entry k can give f twice; a «for each» of two turns or more -> f in some entry; a roll or a
        ''' «for each» of one turn -> some entry can give f twice.</summary>
        Private Function Guardar(lk As UInteger, pos As Integer, f As UInteger) As Boolean
            Dim r As Boolean
            If _guardar.TryGetValue((lk, pos, f), r) Then Return r
            Dim ents = Ley.ListaDe(lk).Entradas
            Dim v = {lk}
            Dim dos = Function(e As Entrada)
                          Dim x As Integer
                          Mult(e.Forma, e.Cantidad, v).TryGetValue(f, x)
                          Return x >= 2
                      End Function
            If pos >= 0 Then
                r = Futuras(lk, pos + 1).Contains(f) OrElse (pos < ents.Length AndAlso dos(ents(pos)))
            ElseIf pos = -2 Then
                r = Futuras(lk, -1).Contains(f)
            Else
                r = ents.Any(Function(e) dos(e))
            End If
            _guardar((lk, pos, f)) = r
            Return r
        End Function
        Private ReadOnly _guardar As New Dictionary(Of (UInteger, Integer, UInteger), Boolean)

        ''' <summary>«Use All» (0x04 without 0x02) with LVLM.</summary>
        Private Function EsLvlm(l As UInteger) As Boolean
            Dim d = Ley.ListaDe(l)
            Return d IsNot Nothing AndAlso (d.Flags And 2) = 0 AndAlso (d.Flags And 4) <> 0 AndAlso (d.MaxCount And &HFF) <> 0
        End Function

        ''' <summary>The exe looks at the local array of <paramref name="l"/>: LVLM (L325..362) or a WEAP with LNAM among its entries (A202..208).</summary>
        Private Function MiraContenido(l As UInteger) As Boolean
            Return EsLvlm(l) OrElse Ley.ListaDe(l).Entradas.Any(Function(e) Ley.MunicionDe(e.Forma) <> 0UI)
        End Function

        ''' <summary>No list the calculation of <paramref name="lk"/> can open watches its array: below it nobody compares contexts.</summary>
        Private Function SinArregloDebajo(lk As UInteger) As Boolean
            Dim r As Boolean
            If Not _sinArreglo.TryGetValue(lk, r) Then
                r = Not Alcanza(lk).Any(Function(l) MiraContenido(l))
                _sinArreglo(lk) = r
            End If
            Return r
        End Function
        Private ReadOnly _sinArreglo As New Dictionary(Of UInteger, Boolean)
    End Class
End Class

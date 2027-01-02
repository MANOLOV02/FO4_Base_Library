' =====================================================================================
' ObjectTemplateSelectorLaw - pre-S7 paso 6a (F1-H3; plan_implementacion.md «6a», pre_s7\propuesta_pre_s7.md §2.10.4): THE ENGINE'S ELECTION
' OF ONE COMBINATION of an Object Template and of the members of its «Don't Use All» collections. The one seat: NPC Manager's view (the NPC
' and every worn ARMO), the bake with screen (the elections of the view), and the gates.
'   - the context (0x140316CD0, filled by the leveled-list calculation 0x140319310 for every list of the chain; 0x140316D28..38: an entry
'     already there is kept, so THE OUTERMOST LIST WINS): its level (0x140319649: the list's level), the epic flag ([ctx+6], the epic branch
'     0x1403193DE) and the (keyword, chance) pairs of the LLKC (rv-66, pre_s7\propuesta_pre_s7.md:603). A directly chosen NPC has the
'     EMPTY context; the ARMO callers pass a NULL one (0x14034FC7F..88);
'   - the candidates (0x1402550F0): the non-Default combinations that pass the LLKC filter (0x140253F50: (a) every RESTRICTED keyword - bit
'     15 of [kw+0x10] - of the combination and its mother is in the context with chance != 0, 0x1402555B0 -> 0x140316DA0; (b) every
'     keyword of the context with chance >= 100 is in the combination or its mother, 0x140253FBF, 0x1402559A0) and the level filter
'     (0x140255344..3F1: the context's low byte against the chain's min / max, 0x1402540A0 / 0x1402540E0; passes with a null context or the
'     byte 0); if none, the Default ones; if none, the 0 (0x14025546A..4AB). «Only Default» (0x1402552C2..2C6) is asked only by the NPC
'     callers with the EMPTY context (0x14030A18D..1A8, 0x1402E5963..97F, 0x140563BF2..C09); the ARMO callers never ask it;
'   - the election: Ent(n) over the candidates in the record's order (0x14025547C / 0x14025549D -> 0x14165B2B0; n <= 1 draws nothing);
'   - «Don't Use All» (0x1402520DC..0x1402524D0; re\paso6\scripts\dua_ley.py, validated in unicorn against the exe, 2.800 / 0): see
'     <see cref="ElegirMiembroDeLaLey"/>;
'   - the list of pieces of the elected one: ObjectTemplateResolver.ResolucionDeLaCombinacion (F1-H2, with the context's level).
' Draw order inside one resolution (plan 6.0.2): the combination's Ent(n) first, then its «Don't Use All» in the list's walk order.
' An anchored election (a gesture that is not a draw: NPCVisualState.ObjectTemplateEleccion / EleccionesDeRopa) is kept while it can come
' out; one that can no longer come out is drawn again with a notice (user decision P6-2, 9-dic, pre_s7\decisiones_usuario.md:138).
' =====================================================================================
Imports System.Linq

Public Module ObjectTemplateSelectorLaw

    ''' <summary>Who asks for the combination: the NPC callers (0x140255040) or the ARMO ones (0x14034FC7F, 0x140522F40, 0x140502E47).</summary>
    Public Enum Llamador
        Npc
        Armo
    End Enum

    ''' <summary>The selector's context ([ctx]: the level's low byte, +6 the epic flag, the keyword entries). Immutable.</summary>
    Public NotInheritable Class Contexto
        Public ReadOnly Nivel As UInteger
        Public ReadOnly Epica As Boolean
        Public ReadOnly Entradas As IReadOnlyList(Of (Palabra As UInteger, Chance As UInteger))
        Public ReadOnly EsNulo As Boolean

        Private Sub New(nivel As UInteger, epica As Boolean, entradas As IReadOnlyList(Of (Palabra As UInteger, Chance As UInteger)), esNulo As Boolean)
            Me.Nivel = nivel : Me.Epica = epica : Me.Entradas = entradas : Me.EsNulo = esNulo
        End Sub

        ''' <summary>A directly chosen NPC: an empty context (level 0, no epic flag, no entries) - the one that asks «only Default».</summary>
        Public Shared ReadOnly Vacio As New Contexto(0UI, False, Array.Empty(Of (Palabra As UInteger, Chance As UInteger))(), False)
        ''' <summary>The ARMO callers' null context (0x14034FC7F..88): the LLKC filter runs with an empty one (0x1402552CC..336), the level filter
        ''' passes (0x140255344..347).</summary>
        Public Shared ReadOnly Nulo As New Contexto(0UI, False, Array.Empty(Of (Palabra As UInteger, Chance As UInteger))(), True)

        ''' <summary>The context of a chain of leveled lists, from the OUTERMOST to the innermost: each list's LLKC pairs, an entry already there
        ''' kept (0x140316D28..38: the outermost wins); <paramref name="nivel"/> the list's level; <paramref name="palabrasEpicas"/> the keywords
        ''' the epic branch added with chance 100 (0x14031A2C7..2F3, if_Epic_Restricted).</summary>
        Public Shared Function DeLaCadena(llkcDeCadaLista As IEnumerable(Of IEnumerable(Of (Palabra As UInteger, Chance As UInteger))),
                                          nivel As UInteger, palabrasEpicas As IEnumerable(Of UInteger)) As Contexto
            Dim d As New List(Of (Palabra As UInteger, Chance As UInteger))
            Dim vistas As New HashSet(Of UInteger)
            If llkcDeCadaLista IsNot Nothing Then
                For Each lista In llkcDeCadaLista
                    If lista Is Nothing Then Continue For
                    For Each e In lista
                        If e.Palabra <> 0UI AndAlso vistas.Add(e.Palabra) Then d.Add(e)
                    Next
                Next
            End If
            Dim epica = False
            If palabrasEpicas IsNot Nothing Then
                For Each kw In palabrasEpicas
                    epica = True
                    If kw <> 0UI AndAlso vistas.Add(kw) Then d.Add((kw, 100UI))
                Next
            End If
            Return New Contexto(nivel, epica, d.AsReadOnly(), False)
        End Function

        ''' <summary>rev6-36 / rev6-37: the context of one result of the leveled-list calculation (LeveledListLaw.Calcular, the one seat):
        ''' its level (the innermost roll's, 0x14031956C, or the epic one, 0x1403193D6; L of a «Use All», 0x140317A80..A93), its epic flag
        ''' ([ctx+6], 0x1403193DE / 0x140317990) and its (keyword, chance) pairs in the engine's order (0x140316CD0).</summary>
        Public Shared Function DelCalculo(nivel As UInteger, epica As Boolean, pares As IEnumerable(Of (Palabra As UInteger, Chance As UInteger))) As Contexto
            Return New Contexto(nivel, epica, If(pares, Enumerable.Empty(Of (Palabra As UInteger, Chance As UInteger))()).ToList().AsReadOnly(), False)
        End Function

        ''' <summary>The same context of a chain (its entries and its epic flag) at another level of the list (pre-S7 paso 6c, rv-87: the
        ''' «List level» changed and the leaf that gave this context is kept). The level is the list's (0x140317DE0: max(1, level),
        ''' 0x140317E81..E91), so it is never below 1. The empty context of a directly chosen NPC (level 0, «only Default»,
        ''' 0x1402552C2..2C6) and the null one have no list level: they come back unchanged. rev6-37: an EPIC context keeps its level - it
        ''' is the epic roll's (0x14031A210 -> 0x1403193D6), not the list's (the tope is skipped for it, 0x1403193F5..3F7).</summary>
        Public Function ConNivel(nivel As UInteger) As Contexto
            If EsNulo OrElse Me.Nivel = 0UI OrElse Epica Then Return Me
            Dim n = Math.Max(1UI, nivel)
            If n = Me.Nivel Then Return Me
            Return New Contexto(n, Epica, Entradas, False)
        End Function

        ''' <summary>The chance of a keyword in this context (0x140316DA0): a null context gives 0; an entry's chance; else 0 for a restricted
        ''' keyword and iDefaultLLKeywordChance for the rest (Setting 0x142EDCC58, 50 in the exe; from the winning GMST).</summary>
        Friend Function ChanceDe(kw As UInteger, pm As PluginManager) As Integer
            If EsNulo Then Return 0
            For Each e In Entradas
                If e.Palabra = kw Then Return CInt(Math.Min(e.Chance, CUInt(Integer.MaxValue)))
            Next
            Return If(EsRestringida(kw, pm), 0, AjustesDelJuego.SettingEntero(pm, "iDefaultLLKeywordChance", 50))
        End Function
    End Class

    ''' <summary>One election: the combination's index in the record's order and the members of its «Don't Use All» collections, in the list's
    ''' walk order (-1 = none, an Optional collection), and (pre-S7 paso 7d, Q7d-1b, user decision of 12-dic) the RANK of every entry of
    ''' the engine's list, in its order (the OMOD and its rank: the byte +5 of the extra 0x35 entry, drawn ONCE when the instance is born,
    ''' 0x1402506E0 -&gt; 0x140434870, and kept by it). Immutable.</summary>
    Public NotInheritable Class Eleccion
        Public ReadOnly Indice As Integer
        Public ReadOnly Dua As IReadOnlyList(Of (Coleccion As UInteger, Miembro As Integer))
        Public ReadOnly Rangos As IReadOnlyList(Of (Omod As UInteger, Rango As Byte))
        Public Sub New(indice As Integer, dua As IEnumerable(Of (Coleccion As UInteger, Miembro As Integer)),
                       Optional rangos As IEnumerable(Of (Omod As UInteger, Rango As Byte)) = Nothing)
            Me.Indice = indice
            Me.Dua = If(dua Is Nothing, New List(Of (Coleccion As UInteger, Miembro As Integer))(), dua.ToList()).AsReadOnly()
            Me.Rangos = If(rangos Is Nothing, New List(Of (Omod As UInteger, Rango As Byte))(), rangos.ToList()).AsReadOnly()
        End Sub
        ''' <summary>«k[/coleccion=miembro;...][#omod=rango;...]» (FormIDs en hex de 8 cifras). pre-S7 paso 7d (nota del revisor, Ronda 7d): los
        ''' rangos van en el texto, para que re-anclar desde él no vuelva a sortearlos (<see cref="Desde"/>).</summary>
        Public Overrides Function ToString() As String
            Return Indice.ToString(Globalization.CultureInfo.InvariantCulture) &
                   If(Dua.Count = 0, "", "/" & String.Join(";", Dua.Select(Function(d) $"{d.Coleccion:X8}={d.Miembro}"))) &
                   If(Rangos.Count = 0, "", "#" & String.Join(";", Rangos.Select(Function(r) $"{r.Omod:X8}={r.Rango}")))
        End Function

        ''' <summary>The election written as «k[/coleccion=miembro;...][#omod=rango;...]» - the form of <see cref="ToString"/> and of the
        ''' harness's --ot-eleccion / --eleccion-ropa (CierreEnLoteNpcGate), whose forms are «plugin:id»: <paramref name="forma"/> turns a
        ''' token into a FormID. The ranks, when present, are kept by the selector if they are for the same list (RangosDeLaLista).</summary>
        Public Shared Function Desde(texto As String, forma As Func(Of String, UInteger)) As Eleccion
            Dim conRangos = texto.Split("#"c)
            Dim partes = conRangos(0).Split("/"c)
            Dim dua As New List(Of (Coleccion As UInteger, Miembro As Integer))
            If partes.Length > 1 Then
                For Each x In partes(1).Split(";"c)
                    If x.Trim() = "" Then Continue For
                    Dim kv = x.Split("="c)
                    dua.Add((forma(kv(0)), Integer.Parse(kv(1), Globalization.CultureInfo.InvariantCulture)))
                Next
            End If
            Dim rangos As New List(Of (Omod As UInteger, Rango As Byte))
            If conRangos.Length > 1 Then
                For Each x In conRangos(1).Split(";"c)
                    If x.Trim() = "" Then Continue For
                    Dim kv = x.Split("="c)
                    rangos.Add((forma(kv(0)), Byte.Parse(kv(1), Globalization.CultureInfo.InvariantCulture)))
                Next
            End If
            Return New Eleccion(Integer.Parse(partes(0), Globalization.CultureInfo.InvariantCulture), dua, rangos)
        End Function
    End Class

    ''' <summary>A keyword is RESTRICTED by bit 15 of [kw+0x10] (the KYWD record's flags, 0x8000).</summary>
    Friend Function EsRestringida(kw As UInteger, pm As PluginManager) As Boolean
        If kw = 0UI OrElse pm Is Nothing Then Return False
        Dim r = pm.GetRecord(kw)
        Return r IsNot Nothing AndAlso r.Header.Signature = "KYWD" AndAlso (r.Header.Flags And &H8000UI) <> 0UI
    End Function

    ''' <summary>The LLKC (keyword, chance) pairs of a leveled list (LVLN or LVLI), in the record's order; global FormIDs.</summary>
    Public Function LlkcDe(lista As PluginRecord, pm As PluginManager) As List(Of (Palabra As UInteger, Chance As UInteger))
        Dim r As New List(Of (Palabra As UInteger, Chance As UInteger))
        If lista Is Nothing OrElse pm Is Nothing Then Return r
        For Each sr In lista.GetSubrecords("LLKC")
            If sr.Data Is Nothing Then Continue For
            For q = 0 To sr.Data.Length - 8 Step 8
                Dim kw = pm.ResolveReferencedFormID(lista.SourcePluginName, BitConverter.ToUInt32(sr.Data, q))
                r.Add((kw, BitConverter.ToUInt32(sr.Data, q + 4)))
            Next
        Next
        Return r
    End Function

    ''' <summary>The keywords of a combination and its mothers (0x140253F50 reads the combination and its chain).</summary>
    Private Function PalabrasDeLaCadena(combos As IReadOnlyList(Of Canon.IBloque_Combinations), i As Integer) As HashSet(Of UInteger)
        Dim r As New HashSet(Of UInteger)
        For Each c In ObjectTemplateResolver.CadenaDeCombinaciones(combos, i)
            Dim cb = combos(c)
            If cb?.Keywords Is Nothing Then Continue For
            For Each k In cb.Keywords
                If k.Keyword <> 0UI Then r.Add(k.Keyword)
            Next
        Next
        Return r
    End Function

    ''' <summary>0x1402540A0 / 0x1402540E0: the combination's own min / max level byte, else its mother's, up the chain.</summary>
    Private Function NivelDeLaCadena(combos As IReadOnlyList(Of Canon.IBloque_Combinations), i As Integer, maximo As Boolean) As Byte
        For Each c In ObjectTemplateResolver.CadenaDeCombinaciones(combos, i)
            Dim cb = combos(c)
            If cb Is Nothing Then Continue For
            Dim v = If(maximo, cb.ObjectModTemplateItemLevelMax, cb.ObjectModTemplateItemLevelMin)
            If v <> 0 Then Return v
        Next
        Return 0
    End Function

    ''' <summary>The LLKC filter 0x140253F50 for combination <paramref name="i"/>.</summary>
    Private Function PasaElFiltro(combos As IReadOnlyList(Of Canon.IBloque_Combinations), i As Integer, ctx As Contexto, pm As PluginManager) As Boolean
        Dim kc = PalabrasDeLaCadena(combos, i)
        For Each kw In kc
            If EsRestringida(kw, pm) AndAlso ctx.ChanceDe(kw, pm) = 0 Then Return False
        Next
        If Not ctx.EsNulo Then
            For Each e In ctx.Entradas
                If e.Chance >= 100UI AndAlso Not kc.Contains(e.Palabra) Then Return False
            Next
        End If
        Return True
    End Function

    ''' <summary>The level filter 0x140255344..3F1 (pre_s7\scripts\emu_nivel.py, 3.811 / 3.811 against the exe).</summary>
    Friend Function PasaElNivel(combos As IReadOnlyList(Of Canon.IBloque_Combinations), i As Integer, ctx As Contexto) As Boolean
        If ctx.EsNulo Then Return True
        Dim lb = CByte(ctx.Nivel And &HFFUI)
        If lb = 0 Then Return True
        Dim mn = NivelDeLaCadena(combos, i, False), mx = NivelDeLaCadena(combos, i, True)
        If mx <> 0 AndAlso lb > mx Then Return False
        If mn <> 0 AndAlso lb < mn Then Return False
        Return True
    End Function

    ''' <summary>THE CANDIDATES of 0x1402550F0, in the record's order (see the module's header).</summary>
    Public Function Candidatas(combos As IReadOnlyList(Of Canon.IBloque_Combinations), ctx As Contexto, quien As Llamador,
                               pm As PluginManager) As List(Of Integer)
        Dim r As New List(Of Integer)
        If combos Is Nothing OrElse combos.Count = 0 Then Return r
        Dim soloDefault = quien = Llamador.Npc AndAlso Not ctx.EsNulo AndAlso ctx.Entradas.Count = 0 AndAlso ctx.Nivel = 0UI AndAlso Not ctx.Epica
        If Not soloDefault Then
            For i = 0 To combos.Count - 1
                Dim c = combos(i)
                If c Is Nothing OrElse c.ObjectModTemplateItemDefault Then Continue For
                If PasaElFiltro(combos, i, ctx, pm) AndAlso PasaElNivel(combos, i, ctx) Then r.Add(i)
            Next
        End If
        If r.Count = 0 Then
            For i = 0 To combos.Count - 1
                If combos(i) IsNot Nothing AndAlso combos(i).ObjectModTemplateItemDefault Then r.Add(i)
            Next
        End If
        If r.Count = 0 Then r.Add(0)
        Return r
    End Function

    ''' <summary>How many combinations can come out. The random button reads <see cref="LaEleccionDelNpcPuedeVariar"/> (rev6-14).</summary>
    Public Function CantidadDeCandidatas(combos As IReadOnlyList(Of Canon.IBloque_Combinations), ctx As Contexto, quien As Llamador,
                                         pm As PluginManager) As Integer
        If combos Is Nothing OrElse combos.Count = 0 Then Return 0
        Return Candidatas(combos, ctx, quien, pm).Count
    End Function

    ''' <summary>A member's chance and whether the context has no opinion on it (0x140433420; a member's words are its FNAM, [mod+0xB0],
    ''' loaded by 0x14043428D..2FC): a restricted word of the member with chance 0 in the context -> 0; then for each (word, chance) of the
    ''' context in order: chance 0 and the member has it -> 0; chance &gt;= 100: the member has it -> 100, the collection has it and the member
    ''' not -> 0; 1..99: the member has it -> the largest of the chances, only the collection has it -> the largest of (100 - chance); no
    ''' opinion -> iDefaultObjectModKeywordChance (Setting 0x142EE0788, 50 in the exe; from the winning GMST).</summary>
    Private Function ChanceDeMiembro(miembro As HashSet(Of UInteger), coleccion As HashSet(Of UInteger), ctx As Contexto,
                                     pm As PluginManager) As (Chance As Integer, SinOpinion As Boolean)
        For Each kw In miembro
            If EsRestringida(kw, pm) AndAlso ctx.ChanceDe(kw, pm) = 0 Then Return (0, False)
        Next
        Dim v = -1
        If Not ctx.EsNulo Then
            For Each e In ctx.Entradas
                Dim ch = CInt(Math.Min(e.Chance, CUInt(Integer.MaxValue)))
                Dim tiene = miembro.Contains(e.Palabra)
                If ch = 0 Then
                    If tiene Then Return (0, False)
                ElseIf ch >= 100 Then
                    If tiene Then
                        v = 100
                    ElseIf coleccion.Contains(e.Palabra) Then
                        Return (0, False)
                    End If
                Else
                    If tiene Then
                        v = If(v = -1, ch, Math.Max(v, ch))
                    ElseIf coleccion.Contains(e.Palabra) Then
                        v = If(v = -1, 100 - ch, Math.Max(v, 100 - ch))
                    End If
                End If
            Next
        End If
        If v = -1 Then Return (AjustesDelJuego.SettingEntero(pm, "iDefaultObjectModKeywordChance", 50), True)
        Return (v, False)
    End Function

    ''' <summary>The FNAM words of an OMOD (global FormIDs).</summary>
    Private Function PalabrasDeOmod(omod As Canon.IOmod) As HashSet(Of UInteger)
        Dim r As New HashSet(Of UInteger)
        If omod?.FilterKeywords Is Nothing Then Return r
        For Each k In omod.FilterKeywords
            If k IsNot Nothing AndAlso k.Keyword <> 0UI Then r.Add(k.Keyword)
        Next
        Return r
    End Function

    ''' <summary>0x140251A60: with the context's epic flag and the group's highest level above iLootJoyEpicCollectionLevelsAllowedBelow
    ''' (Setting 0x142ED8A90, 5 in the exe, 8 in Fallout4.esm's GMST: from the winning GMST), RangoConSigno among those of level &gt;= highest -
    ''' that value (0x140251AEE..C0C); else RangoConSigno(0, |G|) (0x140251C40..C51).</summary>
    Private Function ElegirDeGrupo(g As List(Of Integer), niveles As IReadOnlyList(Of Byte), ctx As Contexto, gen As GeneradorDelJuego,
                                   pm As PluginManager) As Integer
        Dim posibles = PosiblesDeGrupo(g, niveles, ctx, pm)
        Return posibles(gen.RangoConSigno(0, posibles.Count))
    End Function

    ''' <summary>The members <see cref="ElegirDeGrupo"/> draws among (0x140251AEE..C0C / 0x140251C40..C51): with the context's epic flag and the
    ''' group's highest level above iLootJoyEpicCollectionLevelsAllowedBelow, those of level &gt;= highest - that value (if any); else the
    ''' whole group. RangoConSigno(0, n) reaches every index 0..n-1 (Flt in [0, 0.99999), 0x14165B460).</summary>
    Private Function PosiblesDeGrupo(g As List(Of Integer), niveles As IReadOnlyList(Of Byte), ctx As Contexto, pm As PluginManager) As List(Of Integer)
        If ctx.Epica AndAlso g.Count > 0 Then
            Dim mx = g.Max(Function(i) CInt(niveles(i)))
            Dim lim = AjustesDelJuego.SettingEntero(pm, "iLootJoyEpicCollectionLevelsAllowedBelow", 5)
            If mx > lim Then
                Dim sub_ = g.Where(Function(i) CInt(niveles(i)) >= mx - lim).ToList()
                If sub_.Count > 0 Then Return sub_
            End If
        End If
        Return g
    End Function

    ''' <summary>The groups of the «Don't Use All» law for one collection BEFORE the draw r = Ent(100) (0x140252223..3E1): A (every member that
    ''' enters at the context's level), B (no opinion, not Optional), C (chance &gt; 0) with each one's chance, E (chance &gt;= 100); D is
    ''' the members of C with r &lt;= chance, so it depends on r. One classification for the draw and for «can vary».</summary>
    Private Function ClasesDeMiembros(coleccion As Canon.IOmod, opcional As Boolean, miembros As IReadOnlyList(Of Canon.IOmod_Includes),
                                      ctx As Contexto, pm As PluginManager) As (A As List(Of Integer), B As List(Of Integer), C As List(Of (Miembro As Integer, Chance As Integer)),
                                                                                E As List(Of Integer), Niveles As List(Of Byte))
        Dim palCol = PalabrasDeOmod(coleccion)
        Dim a As New List(Of Integer), b As New List(Of Integer), c As New List(Of (Miembro As Integer, Chance As Integer)), e As New List(Of Integer)
        Dim niveles As New List(Of Byte)
        For i = 0 To miembros.Count - 1
            niveles.Add(miembros(i).IncludeMinimumLevel)
        Next
        For i = 0 To miembros.Count - 1
            If ctx.Nivel <> 0UI AndAlso niveles(i) > ctx.Nivel Then Continue For
            a.Add(i)
            Dim rec = pm.GetRecord(miembros(i).IncludeMod)
            Dim om = If(rec Is Nothing, Nothing, Canon.CanonRecords.Omod(rec, pm))
            Dim ch = ChanceDeMiembro(PalabrasDeOmod(om), palCol, ctx, pm)
            If ch.SinOpinion AndAlso Not opcional Then b.Add(i) : Continue For
            If ch.Chance = 0 Then Continue For
            c.Add((i, ch.Chance))
            If ch.Chance >= 100 Then e.Add(i)
        Next
        Return (a, b, c, e, niveles)
    End Function

    ''' <summary>THE LAW OF «DON'T USE ALL» (0x1402520DC..0x1402524D0; re\paso6\scripts\dua_ley.py, 2.800 runs against the exe in unicorn, 0
    ''' different): r = Ent(100) ALWAYS (0x140252202..207); each member (in order; with the context's level != 0, one whose byte +8 is higher
    ''' does not enter, 0x140252223..238) enters A, and by its chance: no opinion and the collection not Optional -> B; else chance &gt; 0 -> C,
    ''' r &lt;= chance -> D, chance &gt;= 100 -> E (0x1402522B3..3E1). The election (0x140252403..496): E, else D, else (Optional -> none), else
    ''' B, C, A, each by <see cref="ElegirDeGrupo"/>; all empty -> RangoConSigno(0, members) (0x14025248C..491). -1 = none.</summary>
    Public Function ElegirMiembroDeLaLey(coleccion As Canon.IOmod, opcional As Boolean, miembros As IReadOnlyList(Of Canon.IOmod_Includes),
                                         ctx As Contexto, gen As GeneradorDelJuego, pm As PluginManager) As Integer
#If DEBUG Then
        ' mutant dua-primero (6a, ParityGate object-template-law [ot-dua]): the app before paso 6, the member 0 without a draw
        If Fo4GBufferConstants.GateMutantOn("dua-primero") Then Return 0
#End If
        Dim r = gen.Ent(100)
        Dim k = ClasesDeMiembros(coleccion, opcional, miembros, ctx, pm)
        Dim d = k.C.Where(Function(x) r <= x.Chance).Select(Function(x) x.Miembro).ToList()
        If k.E.Count > 0 Then Return ElegirDeGrupo(k.E, k.Niveles, ctx, gen, pm)
        If d.Count > 0 Then Return ElegirDeGrupo(d, k.Niveles, ctx, gen, pm)
        If opcional Then Return -1
        For Each g In {k.B, k.C.Select(Function(x) x.Miembro).ToList(), k.A}
            If g.Count > 0 Then Return ElegirDeGrupo(g, k.Niveles, ctx, gen, pm)
        Next
        Return gen.RangoConSigno(0, miembros.Count)
    End Function

    ''' <summary>pre-S7 paso 6 §3q (rev6-14 of the reviewer, implementacion_paso6_r1.md): EVERY member the law of
    ''' <see cref="ElegirMiembroDeLaLey"/> can give for this collection in this context (-1 = none, an Optional collection), in order: the
    ''' union over every r that Ent(100) gives (0..99: 0x14165B2C5..303 with Flt in [0, 0.99999)) of what the election takes - E, else D(r),
    ''' else (Optional) none, else B, C, A - each group by <see cref="PosiblesDeGrupo"/>; all empty, every member (RangoConSigno(0, members),
    ''' 0x14025248C..491). The same classification as the draw (<see cref="ClasesDeMiembros"/>), no second law.</summary>
    Public Function MiembrosPosibles(coleccion As Canon.IOmod, opcional As Boolean, miembros As IReadOnlyList(Of Canon.IOmod_Includes),
                                     ctx As Contexto, pm As PluginManager) As List(Of Integer)
        Dim k = ClasesDeMiembros(coleccion, opcional, miembros, ctx, pm)
        Dim r As New SortedSet(Of Integer)
        Dim agregar = Sub(g As List(Of Integer))
                          For Each i In PosiblesDeGrupo(g, k.Niveles, ctx, pm) : r.Add(i) : Next
                      End Sub
        If k.E.Count > 0 Then agregar(k.E) : Return r.ToList()
        Dim cs = k.C.Select(Function(x) x.Miembro).ToList()
        Dim resto As List(Of Integer) = Nothing
        For Each g In {k.B, cs, k.A}
            If g.Count > 0 Then resto = g : Exit For
        Next
        For x = 0 To 99
            Dim xr = x
            Dim d = k.C.Where(Function(m) xr <= m.Chance).Select(Function(m) m.Miembro).ToList()
            If d.Count > 0 Then
                agregar(d)
            ElseIf opcional Then
                r.Add(-1)
            ElseIf resto IsNot Nothing Then
                agregar(resto)
            Else
                For i = 0 To miembros.Count - 1 : r.Add(i) : Next
            End If
        Next
        Return r.ToList()
    End Function

    ''' <summary>pre-S7 paso 6 §3q (rev6-14): WHETHER THE ELECTION CAN VARY - the random button of a direct NPC (rv-67, P6-4: «el azar del NPC
    ''' re-sortea») is active when it does. True with more than one candidate (<see cref="Candidatas"/>); else when the walk of the one
    ''' candidate's list (ObjectTemplateResolver.ResolucionDeLaCombinacion, the engine's phase 1) reaches a «Don't Use All» collection with two
    ''' or more possible results (<see cref="MiembrosPosibles"/>). The walk follows the first possible member of each collection: while every
    ''' collection reached has one result the walk is the only one, so the first collection with two or more is reached on it.</summary>
    Public Function LaEleccionPuedeVariar(combos As IReadOnlyList(Of Canon.IBloque_Combinations), ctx As Contexto, quien As Llamador,
                                          pm As PluginManager, semilla As IEnumerable(Of UInteger)) As Boolean
        If combos Is Nothing OrElse combos.Count = 0 Then Return False
        Dim cand = Candidatas(combos, ctx, quien, pm)
        If cand.Count > 1 Then Return True
        Dim varia = False
        Dim elegir As ObjectTemplateResolver.ElegirMiembro =
            Function(col As Canon.IOmod, opcional As Boolean, miembros As IReadOnlyList(Of Canon.IOmod_Includes)) As Integer
                Dim p = MiembrosPosibles(col, opcional, miembros, ctx, pm)
                If p.Count > 1 Then varia = True
                Return If(p.Count = 0, -1, p(0))
            End Function
        ObjectTemplateResolver.ResolucionDeLaCombinacion(combos, cand(0), pm, semilla, If(ctx.EsNulo, 0UI, ctx.Nivel), elegir)
        Return varia
    End Function

    ''' <summary>The NPC's <see cref="LaEleccionPuedeVariar"/> (the NPC callers; the seed of phase 2 is the NPC's APPR and its race's APPA).</summary>
    Public Function LaEleccionDelNpcPuedeVariar(combos As IReadOnlyList(Of Canon.IBloque_Combinations), attachParentSlots As IEnumerable(Of UInteger),
                                                raceFormID As UInteger, ctx As Contexto, pm As PluginManager) As Boolean
        Return LaEleccionPuedeVariar(combos, ctx, Llamador.Npc, pm, ObjectTemplateResolver.SemillaNpc(attachParentSlots, raceFormID, pm))
    End Function

    ''' <summary>pre-S7 paso 7d (rv-75; Q7d-1 / Q7d-1b, user decisions of 12-dic): THE RANKS of the entries of the engine's list of
    ''' combination <paramref name="indice"/> - the ones <paramref name="guardados"/> carries when they are for that same list (the same OMOD
    ''' in the same place: the instance keeps them), else OmodRankLaw.Rango for each entry in the list's order with the instance's context
    ''' (OmodRankLaw.ContextoDelExtra) and <paramref name="sorteo"/> (0x14165B460): the session's generator when electing, its lowest value
    ''' (lo, so the rank is lo + 1) for an election with no draw. The forms with an Object Template (ARMO, NPC_) always have the OBJT component
    ''' (0x140460973..97F, 0x14066018A..195 -&gt; 0x140262540). <paramref name="salida"/> receives the ranks given.</summary>
    Private Function RangosDeLaLista(combos As IReadOnlyList(Of Canon.IBloque_Combinations), indice As Integer, ctx As Contexto, pm As PluginManager,
                                     sorteo As Func(Of Integer, Integer, Integer), guardados As IReadOnlyList(Of (Omod As UInteger, Rango As Byte)),
                                     salida As List(Of (Omod As UInteger, Rango As Byte))) As Func(Of IReadOnlyList(Of Canon.IOmod), IReadOnlyList(Of Byte))
        Return Function(lista As IReadOnlyList(Of Canon.IOmod)) As IReadOnlyList(Of Byte)
                   Dim r As New List(Of Byte)
                   Dim mismos = guardados IsNot Nothing AndAlso guardados.Count = lista.Count AndAlso
                                Enumerable.Range(0, lista.Count).All(Function(i) lista(i) IsNot Nothing AndAlso guardados(i).Omod = lista(i).FormID)
                   If mismos Then
                       r.AddRange(guardados.Select(Function(g) g.Rango))
                   Else
                       Dim cx = OmodRankLaw.ContextoDelExtra(combos, indice, InstancePropertyLaw.VersionDelNodo(combos(indice).Node), If(ctx, Contexto.Nulo), pm)
                       Dim aj = OmodRankLaw.AjustesDe(pm)
                       For Each o In lista
                           r.Add(OmodRankLaw.Rango(o, If(o Is Nothing, 0US, InstancePropertyLaw.VersionDelNodo(o.Node)), cx, True, aj, sorteo))
                       Next
                   End If
                   If salida IsNot Nothing Then
                       salida.Clear()
                       For i = 0 To lista.Count - 1
                           salida.Add((If(lista(i) Is Nothing, 0UI, lista(i).FormID), r(i)))
                       Next
                   End If
                   Return r
               End Function
    End Function

    ''' <summary>THE ELECTION WITHOUT A DRAW, its one seat (pre-S7 paso 6d, rv-82, user decision of 5-dic: member 0 of every «Don't Use
    ''' All» collection; paso 7d, Q7d-1b, 12-dic: the draw's lowest value lo, so the rank lo + 1). Used by the election with no screen
    ''' (<see cref="ElegirSinPantallaNpc"/>) and by every QUERY of an election already made (<see cref="ResolucionDe"/>: the render of the
    ''' published election, the outfit picker's row, the bake, the save, the panel) for what the stored election cannot answer - a list that
    ''' is not the stored one (another «List level» or load order) and a collection it does not name. A query never takes a value from the
    ''' session's generator: only <see cref="Resolver"/> draws (rev7a-04: a gesture that is not a draw does not move the sequence; the
    ''' coordinator's answer of 12-dic to the row's finding, rev7d-03).</summary>
    Private Const MiembroSinSorteo As Integer = 0
    Private ReadOnly RangoSinSorteo As Func(Of Integer, Integer, Integer) = Function(lo As Integer, hi As Integer) lo

    ''' <summary>THE ONE ENTRY: the election of the combination (anchored or drawn) and its resolution (the pieces, the Properties).
    ''' <paramref name="ancla"/>: the election in the published state (a gesture that is not a draw), or Nothing to draw. An anchored
    ''' combination that is no longer a candidate is drawn again and <paramref name="aviso"/> says so (P6-2); an anchored «Don't Use All»
    ''' member is kept, a collection the anchor does not name is drawn. <paramref name="semilla"/>: the form's points for phase 2
    ''' (ObjectTemplateResolver.SemillaNpc / SemillaArmo).</summary>
    Public Function Resolver(combos As IReadOnlyList(Of Canon.IBloque_Combinations), ctx As Contexto, quien As Llamador, ancla As Eleccion,
                             gen As GeneradorDelJuego, pm As PluginManager, semilla As IEnumerable(Of UInteger),
                             ByRef aviso As String) As (Eleccion As Eleccion, Resolucion As ObjectTemplateResolver.CombinationResolution)
        aviso = Nothing
        If combos Is Nothing OrElse combos.Count = 0 Then Return (Nothing, New ObjectTemplateResolver.CombinationResolution())
        Dim cand = Candidatas(combos, ctx, quien, pm)
        Dim indice As Integer
        Dim anclasDua As New Dictionary(Of UInteger, Integer)
        Dim rangosAnclados As IReadOnlyList(Of (Omod As UInteger, Rango As Byte)) = Nothing
        If ancla IsNot Nothing AndAlso cand.Contains(ancla.Indice) Then
            indice = ancla.Indice
            rangosAnclados = ancla.Rangos
            For Each x In ancla.Dua
                anclasDua(x.Coleccion) = x.Miembro
            Next
        Else
            If ancla IsNot Nothing Then aviso = $"combination {ancla.Indice} cannot come out; re-rolled."
            indice = cand(gen.Ent(cand.Count))
        End If
        Dim elegidas As New List(Of (Coleccion As UInteger, Miembro As Integer))
        Dim elegir As ObjectTemplateResolver.ElegirMiembro =
            Function(col As Canon.IOmod, opcional As Boolean, miembros As IReadOnlyList(Of Canon.IOmod_Includes)) As Integer
                Dim j As Integer
                If anclasDua.TryGetValue(col.FormID, j) AndAlso j >= -1 AndAlso j < miembros.Count Then
                    ' anchored
                Else
                    j = ElegirMiembroDeLaLey(col, opcional, miembros, ctx, gen, pm)
                End If
                elegidas.Add((col.FormID, j))
                Return j
            End Function
        ' the ranks, after the «Don't Use All» of this resolution (Q7d-1): kept from the anchor when they are for the same list, else drawn
        Dim rangos As New List(Of (Omod As UInteger, Rango As Byte))
        Dim res = ObjectTemplateResolver.ResolucionDeLaCombinacion(combos, indice, pm, semilla, If(ctx.EsNulo, 0UI, ctx.Nivel), elegir,
                                                                   RangosDeLaLista(combos, indice, ctx, pm, Function(lo, hi) gen.RangoConSigno(lo, hi), rangosAnclados, rangos))
        Return (New Eleccion(indice, elegidas, rangos), res)
    End Function

    ''' <summary>The NPC's election (the NPC callers, 0x140255040): the seed of phase 2 is the NPC's APPR and its race's APPA
    ''' (ObjectTemplateResolver.SemillaNpc).</summary>
    Public Function ResolverNpc(combos As IReadOnlyList(Of Canon.IBloque_Combinations), attachParentSlots As IEnumerable(Of UInteger),
                                raceFormID As UInteger, ctx As Contexto, ancla As Eleccion, gen As GeneradorDelJuego, pm As PluginManager,
                                ByRef aviso As String) As Eleccion
        Return Resolver(combos, ctx, Llamador.Npc, ancla, gen, pm, ObjectTemplateResolver.SemillaNpc(attachParentSlots, raceFormID, pm), aviso).Eleccion
    End Function

    ''' <summary>A worn ARMO's election (the ARMO callers; the seed of phase 2 is the ARMO's own APPR, ObjectTemplateResolver.SemillaArmo).</summary>
    Public Function ResolverArmo(armo As Canon.ArmoFO4, ctx As Contexto, ancla As Eleccion, gen As GeneradorDelJuego, pm As PluginManager,
                                 ByRef aviso As String) As Eleccion
        If armo?.Combinations Is Nothing OrElse armo.Combinations.Count = 0 Then aviso = Nothing : Return Nothing
        Return Resolver(armo.Combinations, ctx, Llamador.Armo, ancla, gen, pm, ObjectTemplateResolver.SemillaArmo(armo), aviso).Eleccion
    End Function

    ''' <summary>The pieces and Properties of an election already made (a QUERY: no draw, no generator). Every collection the list reaches
    ''' was recorded when the election was made and its ranks are kept for the same list; a collection it does not name and the ranks of a
    ''' list that is not the stored one take the election without a draw (<see cref="MiembroSinSorteo"/>, <see cref="RangoSinSorteo"/>).</summary>
    Private Function ResolucionDe(combos As IReadOnlyList(Of Canon.IBloque_Combinations), eleccion As Eleccion, nivel As UInteger, pm As PluginManager,
                                  semilla As IEnumerable(Of UInteger), ctx As Contexto) As ObjectTemplateResolver.CombinationResolution
        If eleccion Is Nothing OrElse combos Is Nothing OrElse combos.Count = 0 Then Return New ObjectTemplateResolver.CombinationResolution()
        Dim anclas As New Dictionary(Of UInteger, Integer)
        For Each x In eleccion.Dua
            anclas(x.Coleccion) = x.Miembro
        Next
        Dim elegir As ObjectTemplateResolver.ElegirMiembro =
            Function(col As Canon.IOmod, opcional As Boolean, miembros As IReadOnlyList(Of Canon.IOmod_Includes)) As Integer
                Dim j As Integer
                If anclas.TryGetValue(col.FormID, j) AndAlso j >= -1 AndAlso j < miembros.Count Then Return j
                Return MiembroSinSorteo
            End Function
        ' the ranks the election keeps; a list that is not the same takes them without a draw
        Return ObjectTemplateResolver.ResolucionDeLaCombinacion(combos, eleccion.Indice, pm, semilla, nivel, elegir,
                                                                RangosDeLaLista(combos, eleccion.Indice, ctx, pm, RangoSinSorteo, eleccion.Rangos, Nothing))
    End Function

    ''' <summary>The NPC's pieces for its published election.</summary>
    Public Function ResolucionDeNpc(combos As IReadOnlyList(Of Canon.IBloque_Combinations), attachParentSlots As IEnumerable(Of UInteger),
                                    raceFormID As UInteger, eleccion As Eleccion, ctx As Contexto,
                                    pm As PluginManager) As ObjectTemplateResolver.CombinationResolution
        Return ResolucionDe(combos, eleccion, If(ctx.EsNulo, 0UI, ctx.Nivel), pm, ObjectTemplateResolver.SemillaNpc(attachParentSlots, raceFormID, pm), ctx)
    End Function

    ''' <summary>The one entry of the gates, probes and console that measure «what the app draws» without a view: the NPC's election with
    ''' the game's generator seeded with <paramref name="semilla"/> (seed(s) of the standard: the same sequence every run) and the pieces of
    ''' that election.</summary>
    Public Function ElegirYArmarNpc(combos As IReadOnlyList(Of Canon.IBloque_Combinations), attachParentSlots As IEnumerable(Of UInteger),
                                    raceFormID As UInteger, ctx As Contexto, semilla As UInteger,
                                    pm As PluginManager) As (Eleccion As Eleccion, Resolucion As ObjectTemplateResolver.CombinationResolution)
        Dim gen As New GeneradorDelJuego(semilla)
        Dim aviso As String = Nothing
        Dim e = ResolverNpc(combos, attachParentSlots, raceFormID, ctx, Nothing, gen, pm, aviso)
        Return (e, ResolucionDeNpc(combos, attachParentSlots, raceFormID, e, ctx, pm))
    End Function

    ''' <summary>pre-S7 paso 6d (rv-82, RENDER == BAKE; propuesta §2.10.4 «El horneado, el guardado y los tintes con la misma eleccion que la
    ''' vista», decision of the user of 5-dic): the NPC's election WITHOUT A SCREEN (Bake All, the CLI, a bake of an NPC that is not on
    ''' screen): no draw, «the combination and "Don't Use All", the first candidate in the engine's order» - the first of
    ''' <see cref="Candidatas"/> (0x1402550F0's order, the record's) and member 0 of every «Don't Use All» collection its list reaches.</summary>
    Public Function ElegirSinPantallaNpc(combos As IReadOnlyList(Of Canon.IBloque_Combinations), attachParentSlots As IEnumerable(Of UInteger),
                                         raceFormID As UInteger, ctx As Contexto, pm As PluginManager) As Eleccion
        If combos Is Nothing OrElse combos.Count = 0 Then Return Nothing
        Dim indice = Candidatas(combos, ctx, Llamador.Npc, pm)(0)
        Dim elegidas As New List(Of (Coleccion As UInteger, Miembro As Integer))
        Dim elegir As ObjectTemplateResolver.ElegirMiembro =
            Function(col As Canon.IOmod, opcional As Boolean, miembros As IReadOnlyList(Of Canon.IOmod_Includes)) As Integer
                elegidas.Add((col.FormID, MiembroSinSorteo))
                Return MiembroSinSorteo
            End Function
        ' Q7d-1b (user decision of 12-dic): an election with no draw takes the LOWEST rank (the seat of the election without a draw)
        Dim rangos As New List(Of (Omod As UInteger, Rango As Byte))
        ObjectTemplateResolver.ResolucionDeLaCombinacion(combos, indice, pm, ObjectTemplateResolver.SemillaNpc(attachParentSlots, raceFormID, pm),
                                                         If(ctx.EsNulo, 0UI, ctx.Nivel), elegir, RangosDeLaLista(combos, indice, ctx, pm, RangoSinSorteo, Nothing, rangos))
        Return New Eleccion(indice, elegidas, rangos)
    End Function

    ''' <summary>The same for a worn ARMO (<paramref name="ctx"/> null when the outfit brings it directly).</summary>
    Public Function ElegirYArmarArmo(armo As Canon.ArmoFO4, ctx As Contexto, semilla As UInteger,
                                     pm As PluginManager) As (Eleccion As Eleccion, Resolucion As ObjectTemplateResolver.CombinationResolution)
        Dim gen As New GeneradorDelJuego(semilla)
        Dim aviso As String = Nothing
        Dim e = ResolverArmo(armo, ctx, Nothing, gen, pm, aviso)
        Return (e, ResolucionDeArmo(armo, e, ctx, pm))
    End Function

    ''' <summary>A worn ARMO's pieces for its published election.</summary>
    Public Function ResolucionDeArmo(armo As Canon.ArmoFO4, eleccion As Eleccion, ctx As Contexto,
                                     pm As PluginManager) As ObjectTemplateResolver.CombinationResolution
        If armo?.Combinations Is Nothing Then Return New ObjectTemplateResolver.CombinationResolution()
        Return ResolucionDe(armo.Combinations, eleccion, If(ctx.EsNulo, 0UI, ctx.Nivel), pm, ObjectTemplateResolver.SemillaArmo(armo), ctx)
    End Function
End Module

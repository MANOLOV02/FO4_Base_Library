Imports System.Linq
Imports System.Text
Imports FO4_Base_Library
Imports FO4_Base_Library.Canon.CanonInterpretacion

''' <summary>
''' Canonical resolver for ARMO/NPC_ ObjectTemplate (OBTE/OBTS) combinations.
''' </summary>
''' <remarks>Ojo: NO se importa <c>FO4_Base_Library.Canon</c> entero, sin calificar. Ese namespace
''' trae módulos DSL del generador de esquema (<c>WbDsl</c>) con funciones cortas como <c>Fid(...)</c>
''' que VB promueve a global — "Fid" colisiona (case-insensitive) con variables de loop tan
''' comunes como <c>fid</c> en este mismo archivo. Se referencia como <c>Canon.IOmod</c> etc. El
''' import de arriba es puntual (el módulo <c>CanonInterpretacion</c>, no todo <c>Canon</c>): trae
''' los extension methods de lectura/escritura de records (<c>ReadAttachParentSlots</c> etc.) sin traer
''' <c>WbDsl</c>.</remarks>
Public Module ObjectTemplateResolver

    ''' <summary>Resolved combination payload in engine application order.</summary>
    Public Class CombinationResolution
        Public AppliedCombinations As New List(Of Canon.IBloque_Combinations)
        Public DirectProperties As New List(Of Canon.IBloque_Properties4)
        Public IncludedOmods As New List(Of Canon.IOmod)
        Public IncludedOmodApIdx As New List(Of Byte)
        Public IncludedOmodHostFormID As New List(Of UInteger)
        Public IncludedOmodHostApIdx As New List(Of Byte)
        Public IncludedOmodInstanceOrdinal As New List(Of Integer)
        Public IncludedOmodHostInstanceOrdinal As New List(Of Integer)
        ''' <summary>pre-S7 paso 7d (rv-75): the rank of each include (the byte +5 of its entry in the extra 0x35, 0x140250E70..8C), in
        ''' <see cref="IncludedOmods"/>' order: OmodRankLaw.Rango, the r9b its properties are applied with (ArmoAddonLaw.PedidoAddon).</summary>
        Public IncludedOmodRank As New List(Of Byte)
    End Class

    ''' <summary>A member chooser of «Don't Use All» for the list's phase 1: given the collection OMOD, whether the include that brought it is
    ''' Optional, and its OMOD includes in order, the member index or -1 (none). The law's chooser is ObjectTemplateSelectorLaw's (the
    ''' game's draw, or the anchored election); <see cref="MiembroCero"/> is the engine-list oracles' fixed member (ParityGate [ot-lista],
    ''' [ot-armo]: h01d_listas_motor.py / armo_lista_detalle.py take the first).</summary>
    Public Delegate Function ElegirMiembro(coleccion As Canon.IOmod, opcional As Boolean, miembros As IReadOnlyList(Of Canon.IOmod_Includes)) As Integer

    ''' <summary>The first member (the engine-list oracles' convention; see <see cref="ElegirMiembro"/>).</summary>
    Public ReadOnly MiembroCero As ElegirMiembro = Function(c, o, m) 0

    ''' <summary>The points an ARMO offers its pieces before any piece (the seed of the list's phase 2): ITS OWN APPA. The three ARMO callers
    ''' of the combination's list (0x14034FC02..88 the CNTO, 0x140502CB4 / 0x140502E55 the outfit, 0x140522F35..4A the inventory) pass the
    ''' item as the first argument of 0x1402550F0, which hands it to 0x1402474C0 (0x1402554EC..FC) and to 0x1402506E0 (0x14024766E..677),
    ''' which reads its APPA (0x140250781..789). One place (pre-S7 F1-H2): ObjectTemplateSelectorLaw (the ARMO callers) and ParityGate object-template-law
    ''' [ot-armo].</summary>
    Friend Function SemillaArmo(armo As Canon.ArmoFO4) As HashSet(Of UInteger)
        Dim initialPool As New HashSet(Of UInteger)
        If armo Is Nothing Then Return initialPool
        For Each fid In armo.ReadAttachParentSlots()
            If fid <> 0UI Then initialPool.Add(fid)
        Next
        Return initialPool
    End Function
    ''' <summary>The points an NPC offers its pieces before any piece (the seed of phase 1/2, 0x14025077C..7CF: the APPA of the form the
    ''' selector gets, [npc+0x220], getter 0x140660170 at 0x14066019C..1AB). That array is the NPC's APPR (loader 0x14024E610 from
    ''' 0x1406504DB) followed by every point of its RACE's APPA ([race+0x388]) not already in it: 0x140657D80 (0x140657F30..04F, find
    ''' 0x140665C50, append 0x14061EB20), called by TESNPC::InitItemImpl (0x1406573FA) and when slot 0 of the templates changes the race
    ''' (0x140658336). With "Use Traits" the whole APPA is COPIED from the slot-0 leaf (0x140658482..49A, CopyComponent 0x14024E9E0) - so the
    ''' callers pass the leaf's APPR and the leaf's race (NpcTemplateMaterializer.MaterializeTraits; NpcStateFactory). Order and repeats do
    ''' not matter: the engine seeds the available points with 0x140251770, which adds a point only if absent (0x1402507C5) - a set.
    ''' The leaves' InitItem (data handler pass 0x1402ECB50, NPC_ group 0x1402ECF95, barrier 0x1402ECFA7..FB3) runs before the template pass
    ''' over all NPC_ (0x1402F2630 -> 0x1402EEA10, after the barrier 0x1402ED034..040): C:\RE-Tooling\docs\pre_s7_s7\re\paso3\semilla\re.md.
    ''' One place (pre-S7 F1-H2): ObjectTemplateSelectorLaw (the NPC callers) and ParityGate object-template-law [ot-madre], [ot-semilla-union], [ot-semilla-traits].</summary>
    Friend Function SemillaNpc(attachParentSlots As IEnumerable(Of UInteger), raceFormID As UInteger, pm As PluginManager) As HashSet(Of UInteger)
        Dim initialPool As New HashSet(Of UInteger)
        If attachParentSlots IsNot Nothing Then
            For Each fid In attachParentSlots
                If fid <> 0UI Then initialPool.Add(fid)
            Next
        End If
#If DEBUG Then
        ' ParityGate object-template-law: ot-semilla-sin-raza (the race's points left out) dies in [ot-semilla-traits]; ot-semilla-o-raza
        ' (the race only when the APPR is empty: a fallback instead of the engine's union) dies in [ot-semilla-union].
        If Fo4GBufferConstants.GateMutantOn("ot-semilla-sin-raza") OrElse
           (Fo4GBufferConstants.GateMutantOn("ot-semilla-o-raza") AndAlso initialPool.Count > 0) Then Return initialPool
#End If
        If raceFormID <> 0UI AndAlso pm IsNot Nothing Then
            Dim raceRec = pm.GetRecord(raceFormID)
            If raceRec IsNot Nothing AndAlso raceRec.Header.Signature = "RACE" Then
                Dim raceFo4 = TryCast(Canon.CanonRecords.Race(raceRec, pm), Canon.RaceFO4)
                If raceFo4 IsNot Nothing Then
                    For Each a In raceFo4.AttachParentSlots
                        If a.Keyword <> 0UI Then initialPool.Add(a.Keyword)
                    Next
                End If
            End If
        End If
        Return initialPool
    End Function


    Public Function KywdEditorIdSafe(fid As UInteger, pm As PluginManager) As String
        If fid = 0UI Then Return "-"
        If pm Is Nothing Then Return "?"
        Try
            Dim r = pm.GetRecord(fid)
            If r Is Nothing Then Return "?MISSING"
            If r.Header.Signature <> "KYWD" Then Return "?" & r.Header.Signature
            Return If(r.EditorID, "?NOEDID")
        Catch ex As Exception
            Return "?EX:" & ex.GetType().Name
        End Try
    End Function

    ''' <summary>THE RESOLUTION OF ONE COMBINATION (pre-S7 paso 6: the engine applies ONE, the one ObjectTemplateSelectorLaw elects,
    ''' 0x1402550F0): the combination, the Properties of its chain (<see cref="PropiedadesDeLaCadena"/>) and the engine's list of its chain
    ''' (<see cref="ListaDeCombinaciones"/>, with <paramref name="nivel"/> and the «Don't Use All» chooser). The interim of paso 3 (every
    ''' applicable combination walked as one list) is gone. Friend: the selector's seat is the only caller in the app.
    ''' <para>pre-S7 paso 7d (rv-75, Q7d-1 / Q7d-1b, user decisions of 12-dic): <paramref name="rangos"/> gives the rank of every entry of the
    ''' engine's list (<see cref="ListaDeCombinaciones"/>.Lista, in its order, after the «Don't Use All» of phase 1 and phase 2: 0x1402506E0
    ''' ranks them at 0x140250E70..8C after 0x140250884); the ranks of the included OMODs go to
    ''' <see cref="CombinationResolution.IncludedOmodRank"/>. Nothing: no rank (a walk that only asks what the list reaches).</para></summary>
    Friend Function ResolucionDeLaCombinacion(combos As IReadOnlyList(Of Canon.IBloque_Combinations), indice As Integer, pm As PluginManager,
                                              semilla As IEnumerable(Of UInteger), nivel As UInteger,
                                              elegir As ElegirMiembro,
                                              Optional rangos As Func(Of IReadOnlyList(Of Canon.IOmod), IReadOnlyList(Of Byte)) = Nothing) As CombinationResolution
        Dim result As New CombinationResolution()
        If combos Is Nothing OrElse indice < 0 OrElse indice >= combos.Count OrElse combos(indice) Is Nothing Then Return result
        result.AppliedCombinations.Add(combos(indice))
        result.DirectProperties.AddRange(PropiedadesDeLaCadena(combos, indice))
        Dim l = ListaDeCombinaciones(combos, indice, pm, semilla, nivel, elegir)
        Dim rangoDe As Dictionary(Of Integer, Byte) = Nothing
        If rangos IsNot Nothing Then
            Dim r = rangos(l.Lista.Select(Function(e) e.Omod).ToList())
            If r Is Nothing OrElse r.Count <> l.Lista.Count Then Throw New InvalidOperationException($"ResolucionDeLaCombinacion: {If(r?.Count, 0)} ranks for {l.Lista.Count} entries of the list")
            rangoDe = New Dictionary(Of Integer, Byte)
            For i = 0 To l.Lista.Count - 1
                If l.Lista(i).InstanceOrdinal > 0 Then rangoDe(l.Lista(i).InstanceOrdinal) = r(i)
            Next
        End If
        VolcarEnResultado(l.Entradas, l.SinPunto, semilla, result, pm, rangoDe)
        If Logger.Enabled Then
            Dim il = indice, nl = l.Entradas.Count
            Logger.LogLazy(Function() $"[OBTE-RESOLVE] combinacion={il} entradas={nl} (la elegida por ObjectTemplateSelectorLaw)")
        End If
        Return result
    End Function

    ''' <summary>One entry of the engine's list: the OMOD, the index it was hung at (the include's byte +8) and the app's instance ordinal
    ''' (the counter the consumers key the pieces by).</summary>
    Friend Structure EntradaDeLista
        Public Omod As Canon.IOmod
        Public ApIdx As Byte
        Public InstanceOrdinal As Integer
    End Structure

    ''' <summary>THE CHAIN of a combination (Fallout4.exe 0x1402474C0, 0x1402475D4..664; 0x140254210 gives the mother): the combination, then
    ''' its mother, grandmother... (Parent Combination Index); a link already walked ends it. One walk for the includes
    ''' (<see cref="ListaDeCombinaciones"/>) and the Properties (<see cref="PropiedadesDeLaCadena"/>).</summary>
    Friend Function CadenaDeCombinaciones(combos As IReadOnlyList(Of Canon.IBloque_Combinations), indice As Integer) As List(Of Integer)
        Dim cadena As New List(Of Integer)
        If combos Is Nothing Then Return cadena
        Dim vistos As New HashSet(Of Integer)
        Dim c = indice
        While c >= 0 AndAlso c < combos.Count AndAlso vistos.Add(c)
            cadena.Add(c)
            Dim cb = combos(c)
            c = If(cb Is Nothing, -1, CInt(cb.ObjectModTemplateItemParentCombinationIndex))
        End While
        Return cadena
    End Function

    ''' <summary>THE PROPERTIES OF THE CHAIN, in the order the engine applies them (pre-S7 F1-H2; C:\RE-Tooling\docs\pre_s7_s7\re\paso3): the
    ''' instance's appliers take the combination of the instance (0x1402478D0: the extra's index +0x20 into the form's Object Template) and
    ''' apply ITS Properties, then its mother's, grandmother's... (0x140254210 and back: ARMO 0x140463ACE..C08 in 0x140463930, NPC
    ''' 0x1406624CE..608 in 0x140662330; pre_s7\out\r4_rv75_rv81.md §2.2). Each link's Properties in the record's order. The passes by
    ''' operation type, the NAM1 priorities and the OMODs' Properties are the applier's (OmodResolutionApplier, plan step 7c), not this.
    ''' <para>Friend for ParityGate object-template-law [ot-madre-props].</para></summary>
    Friend Function PropiedadesDeLaCadena(combos As IReadOnlyList(Of Canon.IBloque_Combinations), indice As Integer) As List(Of Canon.IBloque_Properties4)
        Dim r As New List(Of Canon.IBloque_Properties4)
        For Each ci In CadenaDeCombinaciones(combos, indice)
            Dim cb = combos(ci)
            If cb?.Properties Is Nothing Then Continue For
            For Each prop In cb.Properties
                r.Add(prop)
            Next
        Next
        Return r
    End Function

    ''' <summary>THE ENGINE'S LIST OF A COMBINATION (pre-S7 F1-H2; transcribed from analisis_huesos\scripts3\h01d_listas_motor.py, which
    ''' transcribes Fallout4.exe 1.11.240 - its dumps in analisis_huesos\out3\d_fo4_*.txt):
    ''' <list type="number">
    ''' <item>the list (0x1402474C0): the includes of the combination, then those of its mother, grandmother... (Parent Combination Index,
    ''' the child first, 0x1402475D4..664), a link already walked ends the chain;</item>
    ''' <item>phase 1 (0x1402506E0 walks it FORWARD, 0x140250800..899, with 0x140251D90; <see cref="Expandir"/>): the index of a combination's
    ''' include is its byte +8 (Attach Point Index, 0x140251DF2..DFA); if the pair (the OMOD's point keyword [mod+0xC0], index) is already
    ''' occupied the include is DISCARDED WHOLE, its own includes with it and with no draw (0x140251E2B..E79 -> 0x140252563): THE FIRST WINS;
    ''' an OMOD that is not a collection (record flag bit 7, Mod Collection, [mod+0x10] 0x140251E7F..8C) occupies its pair; every OMOD enters
    ''' the output (0x140251F6F..75) and the points it offers (its APPA) join the available ones unless already there (0x140251F7A..FD4 ->
    ''' 0x140251770, <see cref="AgregarSiFalta"/>); its own includes ([mod+0x88], 0x140251FD6..0D7) are walked in order, skipping those whose
    ''' byte +8 exceeds the context's level (0x140252070..07F; level 0 = no filter), each with ITS byte +8 (the OMOD include's Minimum Level
    ''' field) as index (override -1, 0x14025208B), or ONE is chosen (Don't Use All, 0x140252202: <paramref name="elegir"/>, the law of
    ''' ObjectTemplateSelectorLaw);</item>
    ''' <item>phase 2 (0x1402508B0..A10; <see cref="Fase2"/>): available = the set of the form's APPA (0x14025077C..7CF: <paramref name="semilla"/>,
    ''' each point once, 0x1402507C5 -> 0x140251770) and every entry's APPA; an entry whose point is not available is deleted WITHOUT
    ''' reordering, its APPA leave the available ones (0x140250913..9B4) and the walk starts over.</item>
    ''' </list>
    ''' The engine chooses when the include's Don't Use All is set OR bit 1 of the OMOD's [mod+0xC6] (0x140252039..04C):
    ''' <see cref="SorteaLosIncludes"/>.
    ''' <para>Output: the entries with a point (ApIdx = the index the pair was occupied at), in the list's order after phase 2; the containers
    ''' without a point that carry Properties go to <c>SinPunto</c> (the unslotted bucket); the instance ordinals count from 1 in the walk's
    ''' order. pre-S7 paso 7d (rv-75): <c>Lista</c> is THE ENGINE'S LIST ENTIRE - every OMOD that entered the output (0x140251F6F..75: with
    ''' or without a point, with or without Properties, collections too) in the walk's order, after phase 2 - the entries 0x1402506E0 ranks
    ''' one by one (0x140250E70..8C, OmodRankLaw); the objects of <c>Entradas</c> / <c>SinPunto</c> are the same ones.</para>
    ''' <para>Friend for ParityGate object-template-law ([ot-lista], [ot-armo], [ot-madre], [ot-semilla-union], [ot-semilla-traits],
    ''' [ot-fase2-conjunto]).</para></summary>
    Friend Function ListaDeCombinaciones(combos As IReadOnlyList(Of Canon.IBloque_Combinations),
                                         indice As Integer,
                                         pm As PluginManager,
                                         semilla As IEnumerable(Of UInteger),
                                         nivel As UInteger,
                                         elegir As ElegirMiembro) As (Entradas As List(Of EntradaDeLista), SinPunto As List(Of EntradaDeLista), Lista As List(Of EntradaDeLista))
        Dim salida As New List(Of EntradaDeLista)
        Dim sinPunto As New List(Of EntradaDeLista)
        Dim lista As New List(Of EntradaDeLista)
        If combos Is Nothing Then Return (salida, sinPunto, lista)
        ' (1) the chain (0x1402474C0)
        Dim cadena = CadenaDeCombinaciones(combos, indice)
        Dim contador As Integer = 0
        ' (2) phase 1
        Dim ocupados As New HashSet(Of (UInteger, Byte))
        Dim disponibles As New List(Of UInteger)
        If semilla IsNot Nothing Then
            For Each k In semilla
                If k <> 0UI Then AgregarSiFalta(disponibles, k)
            Next
        End If
        Dim camino As New HashSet(Of (UInteger, Byte))
        For Each ci In cadena
            Dim cb = combos(ci)
            If cb?.Includes Is Nothing Then Continue For
            For Each inc In cb.Includes
                If inc Is Nothing OrElse inc.IncludeMod = 0UI Then Continue For
                Expandir(inc.IncludeMod, inc.IncludeAttachPointIndex, inc.IncludeDonTUseAll, inc.IncludeOptional, pm, ocupados, salida, sinPunto,
                         lista, disponibles, camino, nivel, elegir, contador)
            Next
        Next
        ' (3) phase 2
        Fase2(salida, lista, disponibles, pm)
        Return (salida, sinPunto, lista)
    End Function

    ''' <summary>Whether phase 1 draws ONE of an OMOD's own includes instead of walking them all (Fallout4.exe 0x140252039..04C): the include's
    ''' Don't Use All (bit 1 of [include+9], 0x140252039) or bit 1 of the OMOD's [mod+0xC6] (0x140252044). [mod+0xC6] bit 1 is written by
    ''' 0x1404330D0 (0x1404330FE..117: the byte's bit 0 moved to bit 1) from the second of the two bytes that follow the DATA's two counts
    ''' (0x140433D8A..94, form version &gt;= 0x30; xEdit "Unknown Bool 2"): only its bit 0 counts (<paramref name="byteDeSorteo"/> is the raw
    ''' byte, <see cref="CanonInterpretacion.ByteDeSorteoDeIncludes"/>). Measured 7-dic on the installed load order: 0 of 4729 winning OMODs
    ''' (all of form version 0x83) have that byte non-zero (C:\RE-Tooling\docs\pre_s7_s7\re\paso3\medir_c6_y_madres.txt).
    ''' <para>Friend for ParityGate object-template-law [ot-mod-sortea].</para></summary>
    Friend Function SorteaLosIncludes(dontUseAll As Boolean, byteDeSorteo As Long) As Boolean
        Return dontUseAll OrElse (byteDeSorteo And 1L) <> 0L
    End Function

    ''' <summary>Phase 1's step for one include (0x140251D90; see <see cref="ListaDeCombinaciones"/>): <paramref name="idx"/> is the include's
    ''' byte +8, <paramref name="dontUseAll"/> its Don't Use All, <paramref name="opcional"/> its Optional (bit 0 of [include+9], what the
    ''' «Don't Use All» law reads, 0x1402522B3), <paramref name="nivel"/> the context's level.</summary>
    Private Sub Expandir(omodFid As UInteger, idx As Byte, dontUseAll As Boolean, opcional As Boolean, pm As PluginManager,
                         ocupados As HashSet(Of (UInteger, Byte)), salida As List(Of EntradaDeLista), sinPunto As List(Of EntradaDeLista),
                         lista As List(Of EntradaDeLista), disponibles As List(Of UInteger), camino As HashSet(Of (UInteger, Byte)), nivel As UInteger, elegir As ElegirMiembro,
                         ByRef contador As Integer)
        If omodFid = 0UI OrElse pm Is Nothing Then Return
        Dim logEnabled = Logger.Enabled
        ' A record that includes itself down its own path would never end (the app's guard; the engine's data has none: not a law)
        If Not camino.Add((omodFid, idx)) Then
            If logEnabled Then
                Dim fl = omodFid, al = idx
                Logger.LogLazy(Function() $"[OBTE-CYCLE] omod=0x{fl:X8} apIdx={al} already in current path - cycle skipped")
            End If
            Return
        End If
        Try
            Dim rec = pm.GetRecord(omodFid)
            If rec Is Nothing OrElse rec.Header.Signature <> "OMOD" Then Return
            Dim omod = Canon.CanonRecords.Omod(rec, pm)
            If omod Is Nothing Then Return ' record malformado para el esquema: se saltea, no se adivina.
            Dim ap = omod.DataAttachPoint
            If ap <> 0UI Then
                If ocupados.Contains((ap, idx)) Then
#If DEBUG Then
                    ' ParityGate object-template-law [ot-lista]: the app before F1-H2 - the LAST of a point wins (the earlier entry replaced).
                    If Fo4GBufferConstants.GateMutantOn("ot-last-wins") Then
                        Dim previa = salida.FindIndex(Function(e) e.Omod.DataAttachPoint = ap AndAlso e.ApIdx = idx)
                        If previa >= 0 Then lista.Remove(salida(previa)) : salida.RemoveAt(previa)
                    Else
#End If
                    If logEnabled Then
                        Dim el = omod.EditorID, il = idx
                        Logger.LogLazy(Function() $"[OBTE-LISTA] descartado {el}:{il} (punto ya ocupado, gana la primera: 0x140251E2B..E79)")
                    End If
                    Return
#If DEBUG Then
                    End If
#End If
                End If
                If Not omod.ModCollection Then ocupados.Add((ap, idx))
                contador += 1
                Dim entrada = New EntradaDeLista With {.Omod = omod, .ApIdx = idx, .InstanceOrdinal = contador}
                salida.Add(entrada) : lista.Add(entrada)
                If logEnabled Then
                    Dim el = omod.EditorID, il = idx, ol = contador
                    Logger.LogLazy(Function() $"[OBTE-CAND] omod={el}(0x{omodFid:X8}) ord={ol} ap=0x{ap:X8}({KywdEditorIdSafe(ap, pm)}) apIdx={il} model='{omod.ModelFileName}'")
                End If
            ElseIf omod.Properties IsNot Nothing AndAlso omod.Properties.Count > 0 Then
                ' A container's own Properties: the unslotted bucket, as before (its includes are walked below whatever it carries).
                contador += 1
                Dim entrada = New EntradaDeLista With {.Omod = omod, .ApIdx = idx, .InstanceOrdinal = contador}
                sinPunto.Add(entrada) : lista.Add(entrada)
            Else
                ' pre-S7 paso 7d: an OMOD with no point and no Properties enters the engine's list too (0x140251F6F..75) - it draws its rank
                lista.Add(New EntradaDeLista With {.Omod = omod, .ApIdx = idx, .InstanceOrdinal = 0})
            End If
            For Each s In omod.AttachParentSlots
                If s.Keyword <> 0UI Then AgregarSiFalta(disponibles, s.Keyword)
            Next
            ' the OMOD's own includes: only those that are OMOD records (the engine resolves each; h01d_listas_motor.py «s['k'] in omod»)
            If omod.Includes Is Nothing OrElse omod.Includes.Count = 0 Then Return
            Dim subs As New List(Of Canon.IOmod_Includes)
            For Each inc In omod.Includes
                If inc Is Nothing OrElse inc.IncludeMod = 0UI Then Continue For
                Dim r = pm.GetRecord(inc.IncludeMod)
                If r IsNot Nothing AndAlso r.Header.Signature = "OMOD" Then subs.Add(inc)
            Next
            If subs.Count = 0 Then Return
            If SorteaLosIncludes(dontUseAll, omod.ByteDeSorteoDeIncludes()) Then
                ' ONE member, or none (0x140252202..496): the law's chooser (ObjectTemplateSelectorLaw: the game's draw or the anchored
                ' election), called only for a collection that phase 1 reached (a discarded include does not draw)
                Dim j = elegir(omod, opcional, subs)
                If logEnabled Then
                    Dim el = omod.EditorID, jl = j, nl = subs.Count
                    Logger.LogLazy(Function() $"[OBTE-DONTUSEALL-PICK] parent={el} picks idx={jl} (of {nl})")
                End If
                If j >= 0 Then
                    Expandir(subs(j).IncludeMod, subs(j).IncludeMinimumLevel, subs(j).IncludeDonTUseAll, subs(j).IncludeOptional, pm, ocupados, salida,
                             sinPunto, lista, disponibles, camino, nivel, elegir, contador)
                End If
            Else
                For Each s In subs
                    ' a member whose byte +8 exceeds the context's level is skipped (0x140252070..07F; level 0 = no filter)
                    If nivel <> 0UI AndAlso s.IncludeMinimumLevel > nivel Then Continue For
                    Expandir(s.IncludeMod, s.IncludeMinimumLevel, s.IncludeDonTUseAll, s.IncludeOptional, pm, ocupados, salida, sinPunto, lista,
                             disponibles, camino, nivel, elegir, contador)
                Next
            End If
        Finally
            camino.Remove((omodFid, idx))
        End Try
    End Sub

    ''' <summary>Phase 2 (0x1402508B0..A10; see <see cref="ListaDeCombinaciones"/>): available = the form's APPA and every entry's APPA, a
    ''' set (<see cref="AgregarSiFalta"/>, 0x140251770); the first entry whose point is not available is deleted without reordering, its
    ''' APPA leave the available ones (0x140250930..9B4: the first, and only, occurrence of each - so the point goes even when the seed or
    ''' another entry also offers it), and the walk starts over from the first entry.</summary>
    Private Sub Fase2(salida As List(Of EntradaDeLista), lista As List(Of EntradaDeLista), disponibles As List(Of UInteger), pm As PluginManager)
        Dim i = 0
        While i < salida.Count
            Dim e = salida(i)
            If Not disponibles.Contains(e.Omod.DataAttachPoint) Then
                For Each s In e.Omod.AttachParentSlots
                    If s.Keyword <> 0UI Then disponibles.Remove(s.Keyword)
                Next
                If Logger.Enabled Then
                    Dim el = e.Omod.EditorID, apl = e.Omod.DataAttachPoint
                    Logger.LogLazy(Function() $"[OBTE-POOL-REJECT] omod={el} ap=0x{apl:X8}({KywdEditorIdSafe(apl, pm)}) (fase 2: el punto no lo ofrece nadie)")
                End If
                salida.RemoveAt(i)
                lista.Remove(e)
                i = 0
                Continue While
            End If
            i += 1
        End While
    End Sub

    ''' <summary>Adds a point to the available ones only if it is not there (Fallout4.exe 0x140251770: looks the keyword up, 0x1402517A0..C3,
    ''' and appends only when absent, 0x1402517C5..805), for the seed (0x1402507A0..C5) and for each included OMOD's APPA (0x140251F7A..FD4):
    ''' the available points are a set, in the order they arrive (C:\RE-Tooling\docs\pre_s7_s7\re\paso3\semilla\re.md). The one place for
    ''' both. Measured 7-dic on the installed load order: 0 lists differ from a multiset (2663 NPC pairs, 447 ARMO).</summary>
    Private Sub AgregarSiFalta(disponibles As List(Of UInteger), k As UInteger)
#If DEBUG Then
        ' ParityGate object-template-law [ot-fase2-conjunto]: ot-disp-multiconjunto adds the point even when it is there (the app before).
        If Fo4GBufferConstants.GateMutantOn("ot-disp-multiconjunto") Then disponibles.Add(k) : Return
#End If
        If Not disponibles.Contains(k) Then disponibles.Add(k)
    End Sub

    ''' <summary>The lists into the resolution, in their order: each entry with its host - the provider of its point among the form's APPA
    ''' (ordinal 0) and the APPA of the other entries, by the app's rule of before F1-H2 (the first provider whose own index is the entry's,
    ''' else the first) taken over the final list in its order (hanging is step 4, F1-H0) -, then the unslotted containers (host 0).</summary>
    Private Sub VolcarEnResultado(entradas As List(Of EntradaDeLista), sinPunto As List(Of EntradaDeLista), semilla As IEnumerable(Of UInteger),
                                  result As CombinationResolution, pm As PluginManager, rangoDe As Dictionary(Of Integer, Byte))
        Dim proveedores As New Dictionary(Of UInteger, List(Of (HostOrdinal As Integer, HostFid As UInteger, HostApIdx As Byte)))
        Dim agregar = Sub(k As UInteger, p As (Integer, UInteger, Byte))
                          Dim l As List(Of (HostOrdinal As Integer, HostFid As UInteger, HostApIdx As Byte)) = Nothing
                          If Not proveedores.TryGetValue(k, l) Then l = New List(Of (HostOrdinal As Integer, HostFid As UInteger, HostApIdx As Byte)) : proveedores(k) = l
                          l.Add(p)
                      End Sub
        If semilla IsNot Nothing Then
            For Each k In semilla.Where(Function(x) x <> 0UI).Distinct()
                agregar(k, (0, 0UI, CByte(0)))
            Next
        End If
        For Each e In entradas
            For Each s In e.Omod.AttachParentSlots
                If s.Keyword <> 0UI Then agregar(s.Keyword, (e.InstanceOrdinal, e.Omod.FormID, e.ApIdx))
            Next
        Next
        For Each e In entradas
            Dim host As (HostOrdinal As Integer, HostFid As UInteger, HostApIdx As Byte) = (0, 0UI, CByte(0))
            Dim lista As List(Of (HostOrdinal As Integer, HostFid As UInteger, HostApIdx As Byte)) = Nothing
            If proveedores.TryGetValue(e.Omod.DataAttachPoint, lista) Then
                Dim otros = lista.Where(Function(p) p.HostOrdinal <> e.InstanceOrdinal).ToList()
                If otros.Count > 0 Then
                    Dim mismo = otros.FindIndex(Function(p) p.HostApIdx = e.ApIdx)
                    host = If(mismo >= 0, otros(mismo), otros(0))
                End If
            End If
            result.IncludedOmods.Add(e.Omod)
            result.IncludedOmodApIdx.Add(e.ApIdx)
            result.IncludedOmodInstanceOrdinal.Add(e.InstanceOrdinal)
            result.IncludedOmodHostInstanceOrdinal.Add(host.HostOrdinal)
            result.IncludedOmodHostFormID.Add(host.HostFid)
            result.IncludedOmodHostApIdx.Add(host.HostApIdx)
            If rangoDe IsNot Nothing Then result.IncludedOmodRank.Add(rangoDe(e.InstanceOrdinal))
        Next
        For Each e In sinPunto
            result.IncludedOmods.Add(e.Omod)
            result.IncludedOmodApIdx.Add(e.ApIdx)
            result.IncludedOmodInstanceOrdinal.Add(e.InstanceOrdinal)
            result.IncludedOmodHostInstanceOrdinal.Add(0)
            result.IncludedOmodHostFormID.Add(0UI)
            result.IncludedOmodHostApIdx.Add(CByte(0))
            If rangoDe IsNot Nothing Then result.IncludedOmodRank.Add(rangoDe(e.InstanceOrdinal))
        Next
        If Logger.Enabled Then
            Dim nl = entradas.Count, ul = sinPunto.Count
            Logger.LogLazy(Function() $"[OBTE-RESOLVE] entradas={nl} sinPunto={ul} (lista del motor, F1-H2)")
        End If
    End Sub

    ''' <summary>DATA\Form Type decodificado como 4 caracteres ASCII (NONE si vale cero). La vista
    ''' generada expone el UInteger crudo, asi que el calculo vive ACA, compartido con
    ''' OmodResolutionApplier, que necesita el mismo para filtrar por FormType.</summary>
    Public Function OmodFormTypeSignature(dataFormType As UInteger) As String
        If dataFormType = 0UI Then Return "NONE"
        Dim bytes = BitConverter.GetBytes(dataFormType)
        Return Encoding.ASCII.GetString(bytes, 0, 4).TrimEnd(ChrW(0))
    End Function

End Module

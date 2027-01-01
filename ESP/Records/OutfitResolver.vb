Imports FO4_Base_Library.Canon.CanonInterpretacion
Imports System.Linq

''' <summary>Realización de un outfit: por cada ARMO terminal equipada, su camino de LVLI y el CONTEXTO de su resultado de la ley de las
''' listas (<see cref="CaminoDeLvli"/>: los pares (palabra, chance) de los LLKC en el orden del motor, el nivel, la marca épica). Caso
''' típico: outfit Gunner Boss → LVLI con LLKC `if_tmp_armor_Heavy chance=100` → ARMO Combat_Torso: el selector del Object Template elige
''' con ese contexto la combinación que trae la palabra (ObjectTemplateSelectorLaw) y su OMOD AddonIndex pide el grupo Heavy
''' (ArmoAddonLaw.PedidoAddon). pre-S7 paso 7d (rev6-13, rv-66): las palabras sorteadas de la transición (ContextKeywords) se borraron;
''' el contexto tiene un solo dueño.</summary>
Public Class OutfitArmorPick
    Public ArmoFormID As UInteger
    ''' <summary>pre-S7 paso 6 (rev6-13, rv-66; rev6-36): the chain of LVLI the ARMO came out of and the context of its result of the
    ''' leveled-list law; <see cref="CaminoDeLvli.Vacio"/> when the outfit brings the ARMO directly (the selector's null context). The one
    ''' context the Object Template selector reads (NPCVisualState.ContextoLlkcDeRopa).</summary>
    Public Camino As CaminoDeLvli = CaminoDeLvli.Vacio
End Class

''' <summary>pre-S7 paso 6 (rev6-13; rev6-36): the chain of LVLI from the outfit to a worn ARMO, outermost first (the path of its first
''' alta: the app's bookkeeping), and the CONTEXT the engine gives it - the context of its result of <see cref="LeveledListLaw.Calcular"/>
''' (the innermost roll's level or the epic one, the epic flag, the LLKC pairs in the engine's order), which the alta 0x140504040 hands to
''' the selector (0x140504419..445). Immutable.</summary>
Public NotInheritable Class CaminoDeLvli
    Public ReadOnly Listas As IReadOnlyList(Of UInteger)
    Public ReadOnly Contexto As ObjectTemplateSelectorLaw.Contexto
    Public Sub New(listas As IEnumerable(Of UInteger), contexto As ObjectTemplateSelectorLaw.Contexto)
        Me.Listas = New List(Of UInteger)(listas).AsReadOnly() : Me.Contexto = contexto
    End Sub
    ''' <summary>The context's (keyword, chance) pairs.</summary>
    Public ReadOnly Property Pares As IReadOnlyList(Of (Palabra As UInteger, Chance As UInteger))
        Get
            Return Contexto.Entradas
        End Get
    End Property
    ''' <summary>An ARMO the outfit brings directly: no chain, the null context (0x140508776..799: 0x140502C70 with a null context).</summary>
    Public Shared ReadOnly Vacio As New CaminoDeLvli(Array.Empty(Of UInteger)(), ObjectTemplateSelectorLaw.Contexto.Nulo)
End Class

''' <summary>Resolver canónico de outfits (OTFT) para los consumidores del stack (FO4_NPC_Manager hoy; Wardrobe_Manager o futuras apps).
'''
''' pre-S7 paso 6, rev6-36 (diseno\rev6_36_atuendo_ley.md; decisiones pre_s7\decisiones_usuario.md:150-151): EL ATUENDO SE SORTEA CON LA
''' LEY DEL MOTOR, no con un muestreador propio. Por cada INAM del OTFT (FO4 0x1405045B0 -> 0x1405085B0 por item; SSE 0x14023C380 ->
''' 0x14023FA80):
'''   * ARMO -> la ARMO terminal (cadena TNAM), con el contexto NULO (FO4 0x140508776..799);
'''   * LVLI -> <see cref="LeveledListLaw.Calcular"/>: la llamada del motor (FO4 0x140508651..678: cantidad 1, modo 0, TOPE 1) con N = el List
'''     level de la sesion, que es tambien el nivel del jugador (P36-1, «el List level directo»: DECISION DE LA APP, decisiones_usuario.md:151;
'''     el juego usa el nivel del actor FO4 0x14030A7E0 / SSE 0x1401DD3B0 y el tope al del jugador, que la app no aplica); cada resultado ARMO
'''     con el contexto de su resultado (FO4 0x140504040 -> 0x140502C70, 0x140504419..445); los que no son ARMO se descartan DESPUES del calculo,
'''     con el aviso de siempre (el atuendo de la app dibuja ARMO; ninguna tirada cambia).
''' El generador es el de la sesion (GeneradorDelJuego, rev6-19 / rev6-27): una OTFT entera es una sucesion sin cortes bajo su Bloque.
''' Ya no hay System.Random ni SetSeed: una semilla del arnes es la de la sesion (NpcStateResolver.SetSeed).</summary>
Public Module OutfitResolver

    ''' <summary>Maps a FormID to its leveled-list view (<see cref="LVLI_Data"/>) when the caller knows that
    ''' FormID as a leveled list — the hook that teaches the law about lists that DON'T live in the
    ''' PluginManager (e.g. NPC_Manager's in-memory LVLI drafts, provisional FormIDs the engine can't resolve).
    ''' Returns Nothing when the FormID is not such a list, so the law falls back to the real record.
    ''' When no resolver is supplied the law is purely record-based.</summary>
    Public Delegate Function LeveledListResolver(formID As UInteger) As Canon.ILvli

    ''' <summary>The notice of an outfit the load order does not have, or has as another record.</summary>
    Public Function MissingOutfit(otftFormID As UInteger) As ResolutionNotice
        Return ResolutionNotice.Fault($"Outfit {otftFormID:X8} missing or not OTFT")
    End Function

    ''' <summary>One realization of the outfit <paramref name="otftFormID"/> with the leveled-list law: per worn terminal ARMO (the first
    ''' appearance wins, 0x140504103..16F) its chain and context. <paramref name="gen"/> is the session's generator (its Bloque is held for
    ''' the whole OTFT); <paramref name="nivel"/> the session's List level (P36-1).</summary>
    Public Function SampleOutfitWithKeywords(otftFormID As UInteger,
                                             pluginManager As PluginManager,
                                             gen As GeneradorDelJuego,
                                             nivel As Integer,
                                             Optional warnings As List(Of ResolutionNotice) = Nothing,
                                             Optional leveledResolver As LeveledListResolver = Nothing,
                                             Optional armoResolver As Func(Of UInteger, Canon.IArmo) = Nothing) As List(Of OutfitArmorPick)
        Dim picks As New List(Of OutfitArmorPick)
        If otftFormID = 0UI OrElse pluginManager Is Nothing Then Return picks

        Dim rec = pluginManager.GetRecord(otftFormID)
        If rec Is Nothing OrElse rec.Header.Signature <> "OTFT" Then
            If warnings IsNot Nothing Then warnings.AddOnce(MissingOutfit(otftFormID))
            Return picks
        End If

        Dim otft = Canon.CanonRecords.Otft(rec, pluginManager)
        Dim ley = LeyDelAtuendo(pluginManager, nivel, leveledResolver, armoResolver)
        SyncLock gen.Bloque
            For Each itemFormID In otft.Prendas()
                PrendasDelItem(itemFormID, pluginManager, ley, gen, nivel, picks, warnings, leveledResolver, armoResolver)
            Next
        End SyncLock
        Return FundirPorArmo(picks)
    End Function

    ''' <summary>UNA realización de un solo item (ARMO o LVLI), con la misma ley que <see cref="SampleOutfitWithKeywords"/>: para el
    ''' editor de outfits, cuando el usuario agrega una LVLI como pieza se cachea su realización (re-sorteable con Reroll) mientras el
    ''' borrador guarda el FormID de la LVLI. <paramref name="armoResolver"/> es el ESPEJO de <paramref name="leveledResolver"/> para los
    ''' ARMO de borrador.</summary>
    Public Function SampleItemWithKeywords(itemFormID As UInteger,
                                           pluginManager As PluginManager,
                                           gen As GeneradorDelJuego,
                                           nivel As Integer,
                                           Optional warnings As List(Of ResolutionNotice) = Nothing,
                                           Optional leveledResolver As LeveledListResolver = Nothing,
                                           Optional armoResolver As Func(Of UInteger, Canon.IArmo) = Nothing) As List(Of OutfitArmorPick)
        Dim picks As New List(Of OutfitArmorPick)
        If itemFormID = 0UI OrElse pluginManager Is Nothing Then Return picks
        Dim ley = LeyDelAtuendo(pluginManager, nivel, leveledResolver, armoResolver)
        SyncLock gen.Bloque
            PrendasDelItem(itemFormID, pluginManager, ley, gen, nivel, picks, warnings, leveledResolver, armoResolver)
        End SyncLock
        Return FundirPorArmo(picks)
    End Function

    ''' <summary>pre-S7 paso 6, rev6-39 (P36-2 (a), decisiones_usuario.md:151): can the outfit <paramref name="otftFormID"/> give the
    ''' realization <paramref name="armos"/> (the worn terminal ARMO in order, each with its chain and context, <paramref name="caminos"/>;
    ''' a missing one is the outfit's own ARMO, the null context) at List level <paramref name="nivel"/>? The INAM in order (FO4 0x1405085B0),
    ''' each LVLI by <see cref="LeveledListLaw.Reconocer"/> (the same calculation as <see cref="SampleOutfitWithKeywords"/>: count 1, mode 0,
    ''' tope 1, N = the player = the List level, P36-1), each ARMO by its terminal with the null context; a terminal already worn is the
    ''' merge (the first wins, 0x140504103..16F); a form that is not an ARMO is not worn. Exact: no sampling.</summary>
    Public Function PuedeSalir(otftFormID As UInteger, armos As IReadOnlyList(Of UInteger), caminos As IReadOnlyDictionary(Of UInteger, CaminoDeLvli),
                               pluginManager As PluginManager, nivel As Integer,
                               Optional leveledResolver As LeveledListResolver = Nothing,
                               Optional armoResolver As Func(Of UInteger, Canon.IArmo) = Nothing) As Boolean
        Dim rec = If(otftFormID = 0UI OrElse pluginManager Is Nothing, Nothing, pluginManager.GetRecord(otftFormID))
        If rec Is Nothing OrElse rec.Header.Signature <> "OTFT" Then Return armos.Count = 0
        Dim otft = Canon.CanonRecords.Otft(rec, pluginManager)
        Dim ley = LeyDelAtuendo(pluginManager, nivel, leveledResolver, armoResolver)
        Dim objetivo As New List(Of LeveledListLaw.PrendaObjetivo)
        For Each a In armos
            Dim cam As CaminoDeLvli = Nothing
            If caminos Is Nothing OrElse Not caminos.TryGetValue(a, cam) Then cam = CaminoDeLvli.Vacio
            objetivo.Add(New LeveledListLaw.PrendaObjetivo With {.Terminal = a, .Camino = cam.Listas, .Epica = cam.Contexto.Epica, .NivelEpico = cam.Contexto.Nivel})
        Next
        Dim terminalDe As Func(Of UInteger, UInteger) = Function(f As UInteger) As UInteger
                             If f = 0UI Then Return 0UI
                             Dim esArmo = (armoResolver IsNot Nothing AndAlso armoResolver(f) IsNot Nothing) OrElse
                                          (pluginManager.GetRecord(f)?.Header.Signature = "ARMO")
                             Return If(esArmo, ResolveTerminalArmorFormID(f, pluginManager, armoResolver), 0UI)
                         End Function
        Dim estados As New HashSet(Of Integer) From {0}
        For Each item In otft.Prendas()
            If item = 0UI Then Continue For
            Dim nuevos As New HashSet(Of Integer)
            Dim esLista = ResolveLeveled(item, pluginManager, leveledResolver) IsNot Nothing
            For Each i In estados
                If esLista Then
                    nuevos.UnionWith(ley.Reconocer(item, Math.Max(1, nivel), True, objetivo, i, terminalDe))
                    Continue For
                End If
                Dim t = terminalDe(item)
                If t = 0UI OrElse objetivo.Take(i).Any(Function(o) o.Terminal = t) Then
                    nuevos.Add(i)
                ElseIf i < objetivo.Count AndAlso objetivo(i).Terminal = t AndAlso objetivo(i).Camino.Count = 0 AndAlso Not objetivo(i).Epica Then
                    nuevos.Add(i + 1)
                End If
            Next
            estados = nuevos
        Next
        Return estados.Contains(objetivo.Count)
    End Function

    ''' <summary>The leveled-list law of an outfit's resolution: the session's game (LeveledListLaw.JuegoDeLaSesion), the List level as the
    ''' player's level (P36-1), the drafts first (the LVLI drafts by <paramref name="leveledResolver"/>, the ARMO drafts as «ARMO» for «can be
    ''' added»).</summary>
    Private Function LeyDelAtuendo(pm As PluginManager, nivel As Integer, leveledResolver As LeveledListResolver,
                                   armoResolver As Func(Of UInteger, Canon.IArmo)) As LeveledListLaw
        Dim abrirLvli As Func(Of UInteger, Canon.ILvli) = Nothing
        If leveledResolver IsNot Nothing Then abrirLvli = Function(fid As UInteger) leveledResolver(fid)
        Dim firma As Func(Of UInteger, String) = Nothing
        If armoResolver IsNot Nothing Then firma = Function(fid As UInteger) If(armoResolver(fid) IsNot Nothing, "ARMO", Nothing)
        Return New LeveledListLaw(pm, LeveledListLaw.JuegoDeLaSesion(), Math.Max(1, nivel), Nothing, abrirLvli, firma)
    End Function

    ''' <summary>One INAM (FO4 0x1405085B0): an LVLI is calculated by the law with the outfit caller's arguments (0x140508651..678: count 1,
    ''' mode 0, tope 1) and each ARMO result is added with the context of its result; an ARMO is added with the null context. rev6-43: the
    ''' forms the calculation dropped (they resolve and are not an ARMO) get the outfit's notice of always, after the calculation (no draw
    ''' changes); rev6-44 / rev6-56: the law's notices (decisiones_usuario.md:152; an LVLO whose form does not resolve, dropped
    ''' by the game's reading: «&lt;EDID&gt;: entry &lt;FormID&gt; does not resolve; the game drops it.», revisor implementacion_paso6_r1.md:328).
    ''' rev6-56, the INAM itself (re\rev6_53\inam_otft.md): BGSOutfit's init (FO4 0x1404377A0, SSE 0x140264B90) REMOVES every item that
    ''' does not resolve or is neither an ARMO nor an LVLI (FO4 0x14043784E..8A9), without a draw; here such an item gives nothing and draws
    ''' nothing either, with the outfit's notice (<see cref="AgregarArmo"/>): the same result.</summary>
    Private Sub PrendasDelItem(formID As UInteger, pm As PluginManager, ley As LeveledListLaw, gen As GeneradorDelJuego, nivel As Integer,
                               picks As List(Of OutfitArmorPick), warnings As List(Of ResolutionNotice),
                               leveledResolver As LeveledListResolver, armoResolver As Func(Of UInteger, Canon.IArmo))
        If formID = 0UI Then Return
        If ResolveLeveled(formID, pm, leveledResolver) IsNot Nothing Then
            Dim calc = ley.Calcular(formID, Math.Max(1, nivel), True, gen)
            For Each r In calc.Salidas
                AgregarArmo(r.Forma, pm, New CaminoDeLvli(r.Camino, r.Contexto), picks, warnings, armoResolver)
            Next
            For Each d In calc.Descartadas
                AgregarArmo(d.Forma, pm, CaminoDeLvli.Vacio, picks, warnings, armoResolver)
            Next
            If warnings IsNot Nothing Then warnings.AddOnce(calc.Avisos)
            Return
        End If
        AgregarArmo(formID, pm, CaminoDeLvli.Vacio, picks, warnings, armoResolver)
    End Sub

    ''' <summary>Why an item of an outfit that is not a leveled list gives no garment: the load order does not have it, or has it as another record. Nothing for an ARMO, a draft
    ''' (<paramref name="armoResolver"/>, asked first) included.</summary>
    Public Function NoGarmentNotice(formID As UInteger, pm As PluginManager, armoResolver As Func(Of UInteger, Canon.IArmo)) As ResolutionNotice
        If armoResolver IsNot Nothing AndAlso armoResolver(formID) IsNot Nothing Then Return Nothing
        Dim rec = pm.GetRecord(formID)
        If rec Is Nothing Then Return ResolutionNotice.Fault($"Outfit item {formID:X8} missing")
        Return If(rec.Header.Signature = "ARMO", Nothing, ResolutionNotice.Fault($"Unsupported outfit item {rec.Header.Signature} [{formID:X8}]"))
    End Function

    ''' <summary>A form the outfit gives: its terminal ARMO (the identity is ALWAYS the terminal, also for a draft: an override draft keeps the
    ''' TNAM); a form that is not an ARMO is not drawn (<see cref="NoGarmentNotice"/>).</summary>
    Private Sub AgregarArmo(formID As UInteger, pm As PluginManager, camino As CaminoDeLvli, picks As List(Of OutfitArmorPick),
                            warnings As List(Of ResolutionNotice), armoResolver As Func(Of UInteger, Canon.IArmo))
        ' ⛔ ANTES de darlo por perdido: un ARMO BORRADOR no está en ningún archivo (GetRecord da Nothing); NoGarmentNotice le pregunta primero al resolvedor.
        Dim falta = NoGarmentNotice(formID, pm, armoResolver)
        If falta IsNot Nothing Then
            If warnings IsNot Nothing Then warnings.AddOnce(falta)
            Return
        End If
        Dim terminal = ResolveTerminalArmorFormID(formID, pm, armoResolver)
        If terminal <> 0UI Then picks.Add(New OutfitArmorPick With {.ArmoFormID = terminal, .Camino = camino})
    End Sub

    ''' <summary>The same ARMO twice in one outfit: the first appearance wins with its chain and context (0x140504103..16F).</summary>
    Private Function FundirPorArmo(picks As List(Of OutfitArmorPick)) As List(Of OutfitArmorPick)
        Dim merged As New Dictionary(Of UInteger, OutfitArmorPick)
        Dim orden As New List(Of UInteger)
        For Each p In picks
            If Not merged.ContainsKey(p.ArmoFormID) Then merged(p.ArmoFormID) = p : orden.Add(p.ArmoFormID)
        Next
        Return orden.Select(Function(a) merged(a)).ToList()
    End Function

    ''' <summary>Determinista: enumera TODOS los ARMO terminales posibles de un OTFT, tratando cada
    ''' LVLI como UseAll e ignorando ChanceNone. Sin RNG — pensado para filtros y listas estables
    ''' (¿este outfit puede producir alguna pieza válida para la raza X?), NO para el render (que usa
    ''' <see cref="SampleOutfitWithKeywords"/> con sampleo aleatorio). Cada LVLI se expande una sola
    ''' vez (visited permanente) para evitar blow-up exponencial en cadenas anidadas/diamante; los
    ''' ARMO terminales se deduplican por FormID.</summary>
    Public Function EnumerateAllTerminalArmos(otftFormID As UInteger,
                                              pluginManager As PluginManager,
                                              Optional leveledResolver As LeveledListResolver = Nothing,
                                              Optional armoResolver As Func(Of UInteger, Canon.IArmo) = Nothing) As List(Of UInteger)
        Dim result As New List(Of UInteger)
        If otftFormID = 0UI OrElse pluginManager Is Nothing Then Return result

        Dim rec = pluginManager.GetRecord(otftFormID)
        If rec Is Nothing OrElse rec.Header.Signature <> "OTFT" Then Return result

        Dim otft = Canon.CanonRecords.Otft(rec, pluginManager)
        Dim seen As New HashSet(Of UInteger)        ' ARMO terminales ya emitidos (dedup)
        Dim expandedLvli As New HashSet(Of UInteger) ' LVLI ya expandidas (anti-ciclo + anti-blowup)
        For Each itemFormID In otft.Prendas()
            EnumerateItemAllTerminal(itemFormID, pluginManager, expandedLvli, result, seen, leveledResolver, armoResolver)
        Next
        Return result
    End Function

    ''' <summary>Determinista: enumera todos los ARMO terminales de UN solo item (ARMO o LVLI), no de un
    ''' OTFT. <see cref="EnumerateAllTerminalArmos"/> exige un OTFT (parsea INAM); este sirve para una LVLI
    ''' suelta — p.ej. la lista de ítems del editor que ofrece una LVLI como pieza y necesita saber qué
    ''' terminales (y slots) puede producir. ARMO → la ARMO terminal; LVLI → expansión recursiva.</summary>
    Public Function EnumerateItemTerminalArmos(itemFormID As UInteger,
                                               pluginManager As PluginManager,
                                               Optional leveledResolver As LeveledListResolver = Nothing,
                                               Optional armoResolver As Func(Of UInteger, Canon.IArmo) = Nothing) As List(Of UInteger)
        Dim result As New List(Of UInteger)
        If itemFormID = 0UI OrElse pluginManager Is Nothing Then Return result
        EnumerateItemAllTerminal(itemFormID, pluginManager, New HashSet(Of UInteger)(), result, New HashSet(Of UInteger)(), leveledResolver, armoResolver)
        Return result
    End Function

    Private Sub EnumerateItemAllTerminal(formID As UInteger,
                                         pluginManager As PluginManager,
                                         expandedLvli As HashSet(Of UInteger),
                                         result As List(Of UInteger),
                                         seen As HashSet(Of UInteger),
                                         leveledResolver As LeveledListResolver,
                                         armoResolver As Func(Of UInteger, Canon.IArmo))
        If formID = 0UI Then Return

        ' Leveled list? Ask the resolver first (it sees drafts that aren't in the PluginManager); fall back to
        ' the real record. Nothing → not a leveled list → treat as an ARMO terminal.
        Dim lvli = ResolveLeveled(formID, pluginManager, leveledResolver)
        If lvli Is Nothing Then
            ' ⛔ El MISMO resolver de borradores que el camino de muestreo: sin esto el camino
            ' DETERMINISTA -el que decide la marca «no aplica» y el footprint de la fila- pierde el ARMO
            ' propio y la fila lo tacha mientras el preview lo dibuja.
            Dim terminalID = ResolveTerminalArmorFormID(formID, pluginManager, armoResolver)
            If terminalID <> 0UI AndAlso seen.Add(terminalID) Then result.Add(terminalID)
            Return
        End If

        ' Expand-once: si ya la recorrimos por otra rama, sus descendientes ya están en result.
        If Not expandedLvli.Add(formID) Then Return
        For Each entry In lvli.LeveledListEntries
            EnumerateItemAllTerminal(entry.LeveledListEntryItem, pluginManager, expandedLvli, result, seen, leveledResolver, armoResolver)
        Next
    End Sub

    ''' <summary>Resuelve la ARMO terminal siguiendo la cadena de templates TNAM.
    ''' <para>MK <paramref name="armoResolver"/> se consulta PRIMERO en CADA eslabón: un borrador no está
    ''' en ningún archivo, así que sin él la cadena se corta en cuanto uno de los eslabones es propio.</para>
    ''' <para>⛔ EL RECORRIDO NO VIVE ACÁ: lo hace <see cref="Canon.CanonHerencia.TerminalFormID"/>, que es
    ''' la única caminata de la cadena en el árbol. Acá quedó lo que SÍ es de esta clase: cómo se ENCUENTRA
    ''' un ARMO (el borrador primero, después el archivo) y el contrato de devolver <c>0</c> cuando el
    ''' FormID no es un ARMO, que es lo que miran los llamadores.</para>
    ''' <para><b>Por qué se mudó.</b> Había DOS caminatas y ante una cadena CÍCLICA cada una contestaba la
    ''' pregunta de la OTRA: ésta devolvía el primer nodo re-visitado (identidad) y la de
    ''' <c>CanonHerencia</c> devolvía el último eslabón resuelto (materialización), pero las dos se usaban
    ''' para ambas cosas. Como de este FormID sale la IDENTIDAD de la prenda, el selector podía agrupar por
    ''' una y el render dibujar la otra: vista previa, agrupamiento y clon de la misma armadura,
    ''' incoherentes entre sí.</para>
    ''' <para><b>Nada cambió de conducta acá</b>: la cara de identidad de la caminata única devuelve
    ''' exactamente lo que devolvía esta función —el primer nodo re-visitado, que agrupa la cola con el
    ''' ciclo (<c>A→B→C→B</c> ⇒ <c>A</c> y <c>B</c> dan <c>B</c>)—. Lo que cambió es que ya no es una
    ''' segunda implementación. La justificación completa, con la separación de las dos preguntas y su
    ''' marca de DESEMPATE DE APP sin cita del motor, está en <c>CanonHerencia.CaminarCadena</c>.</para></summary>
    Public Function ResolveTerminalArmorFormID(armoFormID As UInteger,
                                               pluginManager As PluginManager,
                                               Optional armoResolver As Func(Of UInteger, Canon.IArmo) = Nothing) As UInteger
        If armoFormID = 0UI OrElse pluginManager Is Nothing Then Return 0UI
        ' La regla de RESOLUCIÓN —borrador primero, después el archivo— es de esta clase y se arma una vez
        ' acá; la caminata la hace CanonHerencia con este mismo delegado en CADA eslabón.
        Dim resolverDeArmo =
            Function(fid As UInteger) As Canon.IArmo
                If fid = 0UI Then Return Nothing
                If armoResolver IsNot Nothing Then
                    Dim borrador = armoResolver(fid)
                    If borrador IsNot Nothing Then Return borrador
                End If
                Dim rec = pluginManager.GetRecord(fid)
                If rec Is Nothing OrElse rec.Header.Signature <> "ARMO" Then Return Nothing
                Return Canon.CanonRecords.Armo(rec, pluginManager)
            End Function
        Return Canon.CanonHerencia.TerminalFormID(armoFormID, resolverDeArmo)
    End Function

    ''' <summary>Resolve a FormID to its leveled-list view: the injected resolver first (so caller-known
    ''' lists outside the PluginManager — e.g. drafts — are seen), then the real record. Nothing when the
    ''' FormID is not a leveled list (the caller then treats it as an ARMO terminal).</summary>
    Private Function ResolveLeveled(formID As UInteger, pluginManager As PluginManager, leveledResolver As LeveledListResolver) As Canon.ILvli
        If formID = 0UI Then Return Nothing
        If leveledResolver IsNot Nothing Then
            Dim v = leveledResolver(formID)
            If v IsNot Nothing Then Return v
        End If
        Dim rec = pluginManager.GetRecord(formID)
        If rec IsNot Nothing AndAlso rec.Header.Signature = "LVLI" Then Return Canon.CanonRecords.Lvli(rec, pluginManager)
        Return Nothing
    End Function

    ''' <summary>¿El sorteo de <paramref name="itemFormID"/> puede pasar por <paramref name="targetFormID"/>?
    ''' — o sea, ¿bajando por las listas por nivel desde el item se llega a ese FormID? Recorre lo MISMO que
    ''' el sampler y por la MISMA puerta (<see cref="ResolveLeveled"/>): el resolvedor inyectado primero, el
    ''' record real después, en CADA eslabón.
    '''
    ''' <para>⛔ <b>VIVE ACÁ, PEGADO AL SAMPLER, A PROPÓSITO.</b> Quien edita el contenido de una lista tiene
    ''' que volver a sortear todo lo que dependa de ella; si esa pregunta se contesta con un recorrido
    ''' PROPIO, los dos se separan y la respuesta deja de valer. Ya pasó: una versión que sólo bajaba por
    ''' BORRADORES daba False para una lista vanilla que contiene a la editada — y el sampler sí entraba,
    ''' porque un borrador de OVERRIDE conserva el FormID REAL del record y las listas vanilla lo siguen
    ''' nombrando. Compartiendo <c>ResolveLeveled</c> eso no se puede volver a escribir distinto.</para>
    '''
    ''' <para>Es PURA y <c>Public</c> para que un gate la corra: la ley que decide qué se re-sortea no puede
    ''' vivir adentro de un formulario, donde ningún testigo la alcanza.</para>
    ''' <para><paramref name="visited"/> corta ciclos —el árbol puede traer uno de antes— y hace que cada
    ''' nodo se recorra una sola vez. La arista se compara ANTES de bajar, así que un destino ya visitado se
    ''' detecta igual.</para></summary>
    Public Function ItemReachesLeveledList(itemFormID As UInteger,
                                           targetFormID As UInteger,
                                           pluginManager As PluginManager,
                                           Optional leveledResolver As LeveledListResolver = Nothing,
                                           Optional visited As HashSet(Of UInteger) = Nothing) As Boolean
        If itemFormID = 0UI OrElse targetFormID = 0UI OrElse pluginManager Is Nothing Then Return False
        If visited Is Nothing Then visited = New HashSet(Of UInteger)()
        If Not visited.Add(itemFormID) Then Return False
        Dim lvli = ResolveLeveled(itemFormID, pluginManager, leveledResolver)
        If lvli Is Nothing Then Return False          ' no es una lista: no hay por dónde bajar
        For Each e In lvli.LeveledListEntries
            Dim it = e.LeveledListEntryItem
            If it = targetFormID Then Return True
            If ItemReachesLeveledList(it, targetFormID, pluginManager, leveledResolver, visited) Then Return True
        Next
        Return False
    End Function

End Module

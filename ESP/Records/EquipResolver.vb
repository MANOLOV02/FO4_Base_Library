Imports FO4_Base_Library.Canon.CanonInterpretacion
Imports System.Linq

''' <summary>LEY ÚNICA DE EQUIP. Quién sobrevive cuando dos prendas se pisan, y con qué máscara se
''' decide. Vive acá —al lado de <see cref="OutfitResolver"/>, que resuelve OTFT→ARMO— porque es ley del
''' MOTOR sobre registros: no necesita UI, ni GL, ni mallas, ni estado de ninguna app. ⛔ NO recalcular
''' la máscara a mano en el render, el bake, el editor de outfits, el gate de piel, el chequeo de raza ni
''' el editor de ARMO: seis copias de la misma cuenta divergen entre sí.
'''
''' ══ LA UNIDAD ES EL ARMO, NUNCA LA ARMA ══
''' RE del Fallout4.exe instalado (VAs re-localizadas por patrón; las de las memorias viejas ya no
''' resuelven en este build):
'''   · <c>SlotsOverlap 0x1402FCB00</c> = `mov eax,[rdx+8]; test [rcx+8],eax; setne al` — AND crudo, any-bit.
'''   · <c>AsBipedObjectForm 0x1402FCB60</c>: ARMO (`cmp al,0x1d`) → `+0x1E0` · ARMA (`cmp al,0x69`) → `+0x30`.
'''   · Tiene EXACTAMENTE 3 callers en todo el binario. Los dos de equip gatean `cmp byte [rcx+0x1a],0x1d`
'''     (sólo ARMO) y el walk `0x140990C70` compara `+0x1E0` contra `+0x1E0`: los DOS lados son el
'''     subobjeto biped del ARMO. Una ARMA nunca está en la lista de equipados.
''' ⇒ el mutex se decide con el BOD2 del ARMO (<see cref="ArmoFootprint.EquipMask"/>). Los bits que sólo
''' declara la ARMA (34 Forearms, 38 Calves, 41 LongHair…) gobiernan PARTICIONES, no equip.
'''
''' ══ LAS TRES MÁSCARAS ══ (⛔ NO colapsarlas en un solo campo: cada lector entiende otra cosa)
'''   · <see cref="ArmoFootprint.EquipMask"/>      BOD2 crudo del ARMO      → mutex de equip.
'''   · <see cref="ArmoFootprint.GeometryMask"/>   unión de ARMA válidas    → particiones, segmentos, dedup.
'''   · <see cref="ArmoFootprint.OcclusionMask"/>  geometría ∪ (ARMO ∩ headwear) → oclusión de head-parts,
'''     categoría Headwear del toggle de render y UI de outfits. Es la que el render usa como
''' `candidate.SlotMask` — salvo que el render le suma además los slots de oclusión que declara la
'''     RACE (`headOcclGate`, en <c>NpcMeshCollector.CollectArmoCandidates</c>), así que para razas
'''     modeadas su candidate.SlotMask puede traer bits que este footprint no tiene. ⛔ NO migrar el
'''     render a este campo sin contemplarlo.
''' ⛔ Si la PIEL se dibuja NO sale de ninguna de estas máscaras: sale de la tabla de dueños del
'''     attach (<c>NpcMeshCollector.EntradaQueCargaElModelo</c>). Y la geometría NO sube a EquipMask:
'''     el mutex del motor es sobre el BOD2 del ARMO.
'''
''' ══ EL JUEGO ENTRA UNA SOLA VEZ ══
''' Ni <see cref="Resolve"/> ni <see cref="BuildFootprint"/> reciben el juego por parámetro: lo leen de
''' <c>Config_App.Current.Game</c>, que es de donde ya lo lee <see cref="BipedSlots"/>. Pasarlo por
''' parámetro habilitaría construir con un juego y resolver con otro sin que nada falle ruidosamente.
''' </summary>
Public Module EquipResolver

    ' ════════════════════════════════════════════════════════════════════════════════════════════════
    ' LA LEY, VERIFICADA EN LOS DOS MOTORES (RE sobre los binarios instalados)
    ' ════════════════════════════════════════════════════════════════════════════════════════════════

    ' Gana el ÚLTIMO equipado: el ítem nuevo entra y el motor DESEQUIPA al viejo con el que
    ' choca. Verificado por desensamblado en LOS DOS juegos, no heredado de notas:
    '
    ' · FO4 (`Fallout4.exe` instalado, base 0x140000000) — resolver `0x140988CD0`: recorre los equipados
    '   del actor (`[actor+0xF8]+0x58` datos / `+0x68` count, stride 0x10) y por cada uno llama a
    '   `SlotsOverlap 0x1402FCB00`. Al solapar guarda el puntero del ítem **YA EQUIPADO** y baja el flag
    '   de "sin conflicto"; en `0x140988EE8` le pasa ESE (el viejo) al despachador `0x140992FF0`, que por
    '   la vtable del actor (`+0x368` → `0x140C9ACD0`) llega a `0x140D323B0`, que busca el nodo
    '   `(forma, slot)` en la lista de ítems adjuntos y lo DESENLAZA Y LIBERA. El ítem nuevo queda.
    '
    ' · Skyrim SE 1.6.1170.0 (desempacado con Steamless; VAs cruzadas contra la Address Library
    '   `versionlib-1-6-1170-0.bin`) — `Actor::AddWornItem 0x1406B3650` (slot 0x2B8 de la vtable de Actor):
    '   recorre los 32 slots del caché de equipados y por cada ocupante que solapa llama a
    '   `ActorEquipManager::UnequipObject 0x1406DCB00` sobre EL VIEJO, y después marca el nuevo como worn.
    '   El motor tiene además dos particularidades: (a) el ARMO de PIEL está exento de ser tratado como
    '   ocupante desplazable — eso la app SÍ lo cumple, la piel ni entra al torneo
    '   (`NpcMeshCollector.SelectWinningCandidates`); (b) si el ocupante viejo está protegido por quest la
    ' llamada ABORTA y se rechaza el ítem NUEVO — eso la app NO lo modela: no hay estado de quest en
    '   un editor, y la app siempre deja ganar al nuevo. PENDIENTE declarado, no cubierto.
    '
    ' ⛔ NO volver a first-wins en Skyrim: deja a `Beem-Ja` (`dunIronbindBarrowBeemJaOutfit`) con el
    ' torso desnudo — su INAM es botas[37], circlet[42], guantes[33], anillo y túnica de mago[31,32,42],
    ' y el circlet reclama el 42 tirando la túnica ENTERA. 98 de 2382 realizaciones vanilla SSE
    ' dependen de esto.
    '
    ' Y el ORDEN con el que se resuelve el torneo ES el del INAM, ascendente — también
    ' verificado con bytes (SSE 1.6.1170.0), porque con last-wins el resultado depende enteramente de él:
    ' `InitOutfitItems 0x140233F90` → worker `0x14023FA80` recorre `BGSOutfit::outfitItems`
    ' (data `+0x20`, count `+0x30`) hacia ADELANTE (`add rsi,8` / `cmp rsi,end`), y por cada ítem inserta
    ' en el `entryList` de `InventoryChanges` con `0x140240B70`, que camina hasta `next==NULL` y hace
    ' `[tail+8] = nuevo`: es APPEND, no prepend. Después `AddWornOutfit 0x1402E8070` recorre ese mismo
    ' `entryList` de cabeza a cola equipando cada entrada tageada con el FormID del outfit. Leer-adelante
    ' + insertar-al-final + recorrer-adelante ⇒ el orden del INAM se preserva de punta a punta.
    '
    ' Lo que ESO todavía no explica: `DA13MissileOutfit` (30 NPC, los Afflicted de Bthardamz) lleva el
    ' LVLI de sombrero DESPUÉS del de cuerpo, así que con last-wins un sombrero {31,42} desequipa una
    ' túnica con capucha {31,32,42} y el NPC queda sin torso en el 3,2 % de las realizaciones. El orden es
    ' el correcto y la dirección también, así que falta OTRA regla del motor. Único candidato vivo: una
    ' pasada posterior de "el NPC se pone lo de mayor valor" en `0x1403C4440`, gateada por un contador
    ' persistente del NPC_ (`TESNPC+0x241`, que arranca en 1, no en 0) y por un predicado virtual del
    ' actor; no está confirmado que corra al instanciar un NPC genérico. Divergencia conocida y medida.

    ''' <summary>CON QUÉ MÁSCARA se decide el mutex: el BOD2 CRUDO DEL ARMO, en los DOS juegos. La ARMA
    ''' NUNCA entra — sus bits (34 Forearms, 38 Calves, 41 LongHair…) gobiernan particiones, no equip.
    '''
    ''' · FO4: `SlotsOverlap 0x1402FCB00` = `mov eax,[rdx+8]; test [rcx+8],eax; setne al`; sus llamadores de
    '''   equip gatean `cmp byte [rcx+0x1a],0x1d` (sólo ARMO) y `AsBipedObjectForm 0x1402FCB60` mapea
    '''   ARMO → `+0x1E0`.
    ''' · SSE: `SlotsOverlap 0x1401D2160` (un único call-site en los 24 MB de `.text`, `0x1403C4662`) y
    '''   `AsBipedObjectForm 0x1401D21C0` mapea ARMO(0x1A) → `+0x1B0` y ARMA(0x66) → `+0x30`, offsets que
    '''   coinciden byte a byte con `BGSBipedObjectForm` en CommonLibSSE. `Actor::AddWornItem` compara la
    '''   máscara propia del ítem nuevo contra la de cada ocupante; nunca toca `armorAddons`.
    '''
    ''' Lo único que se le saca es el slot 60, y SÓLO en FO4: es coexist-by-design (el Pip-Boy es el único
    ''' ítem 60-solo y equipa salteando la resolución de conflicto; ~todo outfit declara 60 para el swap
    ''' 60/160 y mutexea igual por el 33). En Skyrim el 60 es un slot MOD genérico y no se toca.</summary>
    Public Function MutexMaskOf(it As EquipItem) As UInteger
        If Config_App.Current.Game = Config_App.Game_Enum.Skyrim Then Return it.EquipMask
        Return it.EquipMask And Not BipedSlots.SLOT_PIPBOY
    End Function

    ' ════════════════════════════════════════════════════════════════════════════════════════════════
    ' FOOTPRINT — un solo recorrido de los armatures de un ARMO
    ' ════════════════════════════════════════════════════════════════════════════════════════════════

    ''' <summary>De dónde sale la malla que se dibuja para un armature.</summary>
    Public Enum FuenteDeMalla
        ''' <summary>Ni la ARMA ni el ARMO declaran malla: no se dibuja nada.</summary>
        Ninguna = 0
        ''' <summary>La declara la ARMA (el caso normal de una armadura humanoide).</summary>
        Arma = 1
        ''' <summary>La ARMA no la declara y sale del WORLD MODEL del ARMO — el patrón de los robots.</summary>
        Armo = 2
    End Enum

    ''' <summary>DÓNDE está la malla de este armature para este género, y cuál es. ÉSTA es la ley, y
    ''' está UNA sola vez: la usan el colector para dibujar y <see cref="BuildFootprint"/> para clasificar.
    ''' <para>⛔ Antes estaba escrita DOS veces con criterios distintos: `BuildFootprint` miraba sólo la
    ''' ARMA, y el colector caía al world model del ARMO. Divergen exactamente en el patrón de los
    ''' robots —malla en el ARMO, ARMA sin malla propia—, y nada garantizaba que siguieran de acuerdo:
    ''' el comentario de abajo avisaba de la diferencia, pero avisar no es garantizar.</para>
    ''' <para>Devuelve la FUENTE, no un sí/no, porque los consumidores preguntan cosas distintas sobre la
    ''' misma respuesta: el render dibuja si la fuente no es <c>Ninguna</c>; el gate de oclusión del bake
    ''' sólo ocluye si es <c>Arma</c>. Así la diferencia entre los dos es una LECTURA declarada y no dos
    ''' implementaciones que se desincronizan.</para>
    ''' <para>El orden —género pedido, el otro género, y recién después el ARMO— es el del colector, que
    ''' es el que dibuja.</para>
    ''' <para><c>Alternas</c>: las texturas alternativas del MODELO ELEGIDO (Skyrim SE: ARMA MO2S / MO3S, ARMO MO2S / MO4S; Nothing en Fallout 4, donde ese subregistro es el swap de material). La
    ''' lista es del modelo, no del actor: Skyrim SE <c>0x14027CD90</c> toma modelo y lista del mismo sexo, y con el de mujer vacío los dos del sexo 0 (<c>0x14027CE23..27</c>). Las otras dos caídas de acá, del
    ''' hombre a la mujer y al modelo de mundo del ARMO, son de la app y no del juego: ahí también va la lista del modelo que se dibuja.</para></summary>
    Public Function ResolverMalla(arma As Canon.IArma, armo As Canon.IArmo,
                                  isFemale As Boolean) As (Ruta As String, Fuente As FuenteDeMalla, Alternas As IEnumerable(Of Canon.IBloque_AlternateTextures))
        If arma IsNot Nothing Then
            Dim mujer = If(isFemale, arma.FemaleModelFilename <> "", arma.MaleModelFilename = "")
            Dim deLaArma = If(mujer, arma.FemaleModelFilename, arma.MaleModelFilename)
            Dim sse = TryCast(arma, Canon.ArmaSSE)
            If deLaArma <> "" Then Return (deLaArma, FuenteDeMalla.Arma, If(sse Is Nothing, Nothing, If(mujer, DirectCast(sse.AlternateTextures2, IEnumerable(Of Canon.IBloque_AlternateTextures)), sse.AlternateTextures)))
        End If
        If armo IsNot Nothing Then
            Dim mujer = If(isFemale, armo.WorldModelModelFilename2 <> "", armo.WorldModelModelFilename = "")
            Dim delArmo = If(mujer, armo.WorldModelModelFilename2, armo.WorldModelModelFilename)
            Dim sse = TryCast(armo, Canon.ArmoSSE)
            If delArmo <> "" Then Return (delArmo, FuenteDeMalla.Armo, If(sse Is Nothing, Nothing, If(mujer, DirectCast(sse.AlternateTextures2, IEnumerable(Of Canon.IBloque_AlternateTextures)), sse.AlternateTextures)))
        End If
        Return ("", FuenteDeMalla.Ninguna, Nothing)
    End Function

    ''' <summary>Resultado por armature del recorrido único. El render lo consume para NO volver a decidir
    ''' slots por su cuenta: itera esta lista en vez de <c>armo.ArmorAddons</c> y sigue resolviendo por su
    ''' lado lo que es suyo (mallas, material swaps, facebones, bone scale).</summary>
    Public Class ArmaFootprint
        Public ArmaFormID As UInteger
        ''' <summary><c>arma.SlotMask</c>, o el del ARMO cuando la ARMA no declara ninguno. Es la regla
        ''' ÚNICA de footprint por armature.</summary>
        Public GeometryMask As UInteger
        ''' <summary>La ARMA matchea la raza (RaceFormID o AdditionalRaces, con el redirect RNAM ya
        ''' resuelto por el caller en <see cref="EquipContext.EffectiveArmorRaces"/>).</summary>
        Public RaceOk As Boolean
        ''' <summary>Hay malla para el género pedido EN LA ARMA. Es exactamente <c>Fuente = Arma</c>, y se
        ''' conserva porque de él sale <see cref="ArmoFootprint.Valid"/>, que SÍ es lo que lee el gate de
        ''' oclusión del bake. Fuera de este módulo no lo lee nadie.</summary>
        Public HasGenderMesh As Boolean
        ''' <summary>De dónde sale la malla de este armature. La respuesta ÚNICA, de
        ''' <see cref="ResolverMalla"/>; las dos lecturas de abajo salen de acá.</summary>
        Public Fuente As FuenteDeMalla
    End Class

    ''' <summary>Footprint completo de un ARMO para una (raza, género). Producido por UN recorrido.</summary>
    Public Class ArmoFootprint
        Public ArmoFormID As UInteger
        Public EquipMask As UInteger
        Public GeometryMask As UInteger
        ''' <summary>Unión de la geometría de TODOS los armatures que resuelven, SIN filtrar por raza ni
        ''' género (con el mismo fallback al BOD2 del ARMO cuando ninguno resuelve). Es el footprint del
        ''' REGISTRO, independiente del actor: lo consume el gate de piel, que pregunta "¿este ARMO cubre
        ''' el slot de cuerpo?" sobre el registro y no sobre lo que este actor puede ponerse.</summary>
        Public RecordGeometryMask As UInteger
        Public OcclusionMask As UInteger
        ''' <summary>Al menos un armature matchea raza Y tiene malla del género ⇒ este ARMO aporta algo a
        ''' ESTE actor. Es un GATE, no un adorno: el bake (ResolveOutfitHeadwearSlots) sólo ocluye
        ''' pelo/barba con footprints válidos, porque las máscaras de abajo caen a un fallback de display
        ''' cuando no hay ningún addon aplicable y ocluir con eso tapa pelo que el motor no tapa.</summary>
        Public Valid As Boolean

        ''' <summary>Descartado por el gate de power-armor (pieza de PA sobre una raza que no es de PA).
        ''' El render no lo colecta, así que tampoco compite.</summary>
        Public PowerArmorRejected As Boolean
        Public Addons As New List(Of ArmaFootprint)

        ''' <summary>La lectura del RENDER: algún armature matchea la raza y hay malla, venga de la ARMA o
        ''' del WORLD MODEL del ARMO. Es lo que decide si el colector emite candidato.
        ''' <para>Se DERIVA de <see cref="ArmaFootprint.Fuente"/> en vez de guardarse: así no puede quedar
        ''' desincronizada de <see cref="Valid"/>, que es la otra lectura de la misma respuesta.</para>
        ''' <para>⚠️ LÍMITE: el colector además emite geometría por chunk-mount de OMOD antes de mirar los
        ''' armatures. Eso no se deriva de acá, así que esto es un SUBCONJUNTO de lo que dibuja.</para>
        '''
        ''' <para>⛔ <b>API pública SIN CONSUMIDORES, y se conserva a propósito.</b> Hoy no la llama nadie:
        ''' quedó como la DEFINICIÓN de ese subconjunto, y dos casos de <c>Tools\OutfitDraftSaveGate</c>
        ''' —<b>C14</b> sobre <c>OutfitPicker_Form.BuildEquipUnits</c> y <b>C15</b> sobre
        ''' <c>AplicaAEsteNpc</c>— <b>prohíben su NOMBRE</b> en el texto de esos dos miembros
        ''' (<c>codigo.Contains("DibujaAlgunArmature")</c>). No comparan contra ella: le vetan la vuelta.
        ''' El motivo es el LÍMITE de arriba — <b>sirve para AFIRMAR, nunca para DESCARTAR</b>: como filtro
        ''' se come prendas que la ventana principal sí dibuja, porque no ve el carril de chunk-mount.</para>
        ''' <para>⚠️ Y que quede dicho con precisión, porque la redacción anterior de esta nota era falsa:
        ''' <b>borrar esta propiedad NO rompería C14 ni C15</b>. Seguirían en verde, buscando un texto que ya
        ''' no podría aparecer. Se conserva porque es la definición que esos casos citan en su mensaje de
        ''' error, no porque ellos la ejecuten.</para></summary>
        Public ReadOnly Property DibujaAlgunArmature As Boolean
            Get
                Return Addons.Any(Function(a) a.RaceOk AndAlso a.Fuente <> FuenteDeMalla.Ninguna)
            End Get
        End Property

    End Class

    ''' <summary>Lo que la ley necesita del mundo de afuera. Los resolvedores se INYECTAN (mismo patrón que
    ''' <see cref="OutfitResolver.LeveledListResolver"/>): así la librería no conoce la app y los drafts en
    ''' memoria del editor se resuelven por el mismo camino que los registros reales. Sin ellos se cae al
    ''' <see cref="PluginManager"/>.</summary>
    Public Class EquipContext
        Public PluginManager As PluginManager
        Public RaceFormID As UInteger
        Public IsFemale As Boolean
        ''' <summary>Raza del NPC + la cadena de redirect RACE.RNAM ("Armor Race"). La calcula el caller
        ''' porque la cadena es suya; el match por ARMA es aditivo (ver 23-armor-race-redirect-rnam).</summary>
        Public EffectiveArmorRaces As ICollection(Of UInteger)
        Public ArmoResolver As Func(Of UInteger, Canon.IArmo)
        Public ArmaResolver As Func(Of UInteger, Canon.IArma)
        ''' <summary>Gate de power-armor del caller (necesita el catálogo de keywords, que es suyo).
        ''' Nothing ⇒ sin gate.
        ''' <para>⛔ Recibe la VISTA, no el FormID. Lee <c>KWDA</c>, que se hereda en los dos juegos
        ''' (SSE <c>+0x1D8</c>, FO4 <c>+0x208</c>), asi que con el FormID el caller lo resolvia por su
        ''' cuenta y podia resolverlo distinto: dentro de <c>CollectArmoCandidates</c> la linea que
        ''' pregunta «existe esta prenda» contestaba sobre el HIJO mientras la que dibuja usaba la
        ''' EFECTIVA. Dos respuestas a la misma pregunta en la misma funcion, y la que decide si la
        ''' prenda existe era la equivocada.</para></summary>
        Public IsPowerArmorArmo As Func(Of UInteger, Canon.IArmo, Boolean)
        Public IsPowerArmorRace As Boolean

        Friend Function Armo(fid As UInteger) As Canon.IArmo
            If ArmoResolver IsNot Nothing Then
                Dim a = ArmoResolver(fid)
                If a IsNot Nothing Then Return a
            End If
            If PluginManager Is Nothing Then Return Nothing
            Dim rec = PluginManager.GetRecord(fid)
            If rec Is Nothing OrElse rec.Header.Signature <> "ARMO" Then Return Nothing
            Return Canon.CanonRecords.Armo(rec, PluginManager)
        End Function

        Friend Function Arma(fid As UInteger) As Canon.IArma
            If ArmaResolver IsNot Nothing Then
                Dim a = ArmaResolver(fid)
                If a IsNot Nothing Then Return a
            End If
            If PluginManager Is Nothing Then Return Nothing
            Dim rec = PluginManager.GetRecord(fid)
            If rec Is Nothing OrElse rec.Header.Signature <> "ARMA" Then Return Nothing
            Return Canon.CanonRecords.Arma(rec, PluginManager)
        End Function
    End Class

    ''' <summary>El footprint de <paramref name="armoFid"/> para el contexto dado. ÚNICA fuente de las tres
    ''' máscaras: nadie más recorre armatures para calcular slots.
    ''' <paramref name="addonFormIDs"/> acota el recorrido a esos armatures, en ese orden — es lo que pasa el
    ''' render, que antes del footprint ya resolvió el AddonIndex efectivo (OBTS/OMOD) y sólo dibuja el grupo
    ''' con ese INDX. Nothing ⇒ todos los Models del ARMO, que es lo que quieren el catálogo, el editor y el
    ''' bake (footprint del ítem, independiente de qué variante toque).</summary>
    Public Function BuildFootprint(armoFid As UInteger, ctx As EquipContext,
                                   Optional addonFormIDs As ICollection(Of UInteger) = Nothing) As ArmoFootprint
        Dim fp As New ArmoFootprint With {.ArmoFormID = armoFid}
        If armoFid = 0UI OrElse ctx Is Nothing Then Return fp

        ' ⛔ El ARMO se abre PRIMERO, y el descarte de power-armor va DESPUES: el gate necesita la
        ' vista para leer `KWDA`, que es un campo heredado.
        ' El estado observable no cambia, y no es una opinion: `PowerArmorRejected` tiene UN solo lector
        ' -el bucle de borradores de `MainForm`- y para llegar al caso nuevo harian falta
        ' `IsPowerArmorArmo = True` y `ctx.Armo = Nothing` A LA VEZ. Imposible: el gate solo da True si
        ' el ARMO abrio, y `CanonHerencia.ArmoEfectivo` TIRA si la materializacion falla en vez de
        ' devolver Nothing. Si alguien instala un predicado que NO abra el ARMO -el campo es publico-,
        ' el caso del gate se pone rojo y la decision vuelve a la mesa con sujeto.
        Dim armo = ctx.Armo(armoFid)
        If armo Is Nothing Then Return fp

        If ctx.IsPowerArmorArmo IsNot Nothing AndAlso Not ctx.IsPowerArmorRace Then
            If ctx.IsPowerArmorArmo(armoFid, armo) Then
                fp.PowerArmorRejected = True
                Return fp
            End If
        End If

        Dim mascaraDelArmo = armo.SlotMaskDe()
        fp.EquipMask = mascaraDelArmo
        Dim headwearBits As UInteger = mascaraDelArmo And BipedSlots.HeadwearMaskForGame()

        ' recordSlot = footprint del REGISTRO (todos los armatures, sin filtrar por raza/género): sirve de
        ' fallback de DISPLAY para que un ítem no se lea "(none)" sólo porque este actor no lo puede usar.
        ' raceSlot = lo que el render efectivamente colecta. Se prefiere raceSlot; Valid sale de él.
        Dim recordSlot As UInteger = 0UI
        Dim raceSlot As UInteger = 0UI

        Dim walk As IEnumerable(Of UInteger)
        If addonFormIDs Is Nothing Then
            walk = armo.ComplementosDe()
        Else
            walk = addonFormIDs
        End If

        For Each armaFid In walk
            Dim arma As Canon.IArma = Nothing
            Try
                arma = ctx.Arma(armaFid)
            Catch
                Continue For
            End Try
            If arma Is Nothing Then Continue For

            Dim af As New ArmaFootprint With {.ArmaFormID = armaFid}
            af.GeometryMask = ArmaGeometryMask(arma, mascaraDelArmo)
            recordSlot = recordSlot Or af.GeometryMask

            af.RaceOk = ArmaMatchesRace(arma, ctx.RaceFormID, ctx.EffectiveArmorRaces)
            ' ⛔ La malla la resuelve la LEY, no una copia local. `HasGenderMesh` es exactamente
            ' «la fuente es la ARMA», que es lo que pedía el criterio anterior.
            af.Fuente = ResolverMalla(arma, armo, ctx.IsFemale).Fuente
            af.HasGenderMesh = (af.Fuente = FuenteDeMalla.Arma)

            If af.RaceOk AndAlso af.HasGenderMesh Then
                fp.Valid = True
                ' El footprint de MÁSCARAS es la UNIÓN de los armatures aplicables. El dedup intra-ARMO
                ' (qué armature DIBUJA cada slot) NO vive acá: es del colector, que además acepta mallas que
                ' vienen del ARMO (robots) y el bypass del editor de ARMA. Escribirlo también acá sería una
                ' segunda copia de la misma regla, con otro criterio.
                raceSlot = raceSlot Or af.GeometryMask
            End If
            fp.Addons.Add(af)
        Next

        fp.RecordGeometryMask = If(recordSlot <> 0UI, recordSlot, mascaraDelArmo)
        fp.GeometryMask = If(raceSlot <> 0UI, raceSlot, fp.RecordGeometryMask)
        fp.OcclusionMask = fp.GeometryMask Or headwearBits
        Return fp
    End Function

    ''' <summary>Footprint geométrico de UN armature: su propio BOD2, o el del ARMO dueño cuando la ARMA no
    ''' declara ninguno. Átomo compartido — lo usan <see cref="BuildFootprint"/> y el editor de ARMO, que
    ''' muestra el slot efectivo de un addon contra el BOD2 que el usuario está editando (todavía sin
    ''' registro). Una sola definición de la regla ARMA-primero.</summary>
    Public Function ArmaGeometryMask(arma As Canon.IArma, owningArmoSlotMask As UInteger) As UInteger
        If arma Is Nothing Then Return owningArmoSlotMask
        Return If(arma.SlotMaskDe() <> 0UI, arma.SlotMaskDe(), owningArmoSlotMask)
    End Function

    ''' <summary>Match de raza por ARMA: la propia o AdditionalRaces, contra la raza del NPC más la cadena
    ''' de redirect que el caller ya resolvió. raza 0 ⇒ sin filtro (evita que un NPC cuya raza no resolvió
    ''' se renderice desnudo). Ver 23-armor-race-redirect-rnam.</summary>
    Public Function ArmaMatchesRace(arma As Canon.IArma, npcRaceFormID As UInteger,
                                    effectiveArmorRaces As ICollection(Of UInteger)) As Boolean
        If arma Is Nothing Then Return False
        Return ArmaMatchesRace(arma.Race, arma.RazasAdicionalesDe(), npcRaceFormID, effectiveArmorRaces)
    End Function

    ''' <summary>La misma regla, sobre los VALORES sueltos en vez de sobre un record.
    ''' <para>La necesita el editor: mientras el usuario está tocando los paneles todavía no hay
    ''' record que leer, y el identificador seguiría resolviendo a los valores de ANTES de la edición.
    ''' Que la forma con record delegue en ésta es lo que evita tener la ley escrita dos veces.</para></summary>
    Public Function ArmaMatchesRace(armaRace As UInteger, razasAdicionales As IEnumerable(Of UInteger),
                                    npcRaceFormID As UInteger,
                                    effectiveArmorRaces As ICollection(Of UInteger)) As Boolean
        If npcRaceFormID = 0UI Then Return True
        Dim razas As New List(Of UInteger)
        If razasAdicionales IsNot Nothing Then razas.AddRange(razasAdicionales)
        ' pre-S7 paso 7e (user decision of 13-dic): the ARMA fits when its race or one of its additional races is one of THE RACES THE ENGINE
        ' TESTS (RazasQuePruebaElMotor, the caller's EquipContext.EffectiveArmorRaces): FO4 the race and its Armor Race chain, SSE the Armor
        ' Race alone when it is set. No other race: in Skyrim the actor's own race is not tested when it has an Armor Race (0x14027CA80).
        Dim prueba As IEnumerable(Of UInteger) = If(effectiveArmorRaces, CType({npcRaceFormID}, IEnumerable(Of UInteger)))
        For Each r In prueba
            If armaRace = r OrElse razas.Contains(r) Then Return True
        Next
        Return False
    End Function

    ''' <summary>pre-S7 paso 7e (user decision of 13-dic, «la prueba de raza de SSE pasa a la del exe de SSE»): THE RACES THE ENGINE TESTS an
    ''' ARMA against for an actor of <paramref name="raza"/> (its race, or one of its additional races, has to be one of them:
    ''' <see cref="ArmaMatchesRace"/>), by game - the one seat (NpcRenderContext.GetEffectiveArmorRaces / WalkArmorRaceChain asks it):
    ''' <list type="bullet">
    ''' <item>Fallout 4, 0x14045EF70 (pre_s7_s7\re\paso4\d_fo4_14045EF70.txt; called by 0x1404629D0 at 0x140462A3A / 0x140462AC9): the race
    ''' and, if the ARMA does not take it, its Armor Race [raza+0x608] again (0x14045EFA8..B4): ADDITIVE and in CHAIN - the race and every
    ''' Armor Race down the chain;</item>
    ''' <item>Skyrim SE, 0x14027CA80 (pre_s7_s7\re\paso7e\d_sse_14027CA80.txt, re.md; called by 0x14027EAE0 at 0x14027EB2B): the Armor Race
    ''' [race+0x440] when it is set, else the race itself (0x14027CA88..94), and that one only: NO chain and NOT the race itself when it has
    ''' an Armor Race.</item>
    ''' </list>
    ''' <paramref name="armorRaceDe"/> gives a race's Armor Race (RACE.RNAM; 0 = none). The visited guard of the chain is the app's (only a
    ''' cycle in the data would need it). Debug mutant raza-sse-como-fo4: Skyrim with Fallout 4's law.</summary>
    Public Function RazasQuePruebaElMotor(raza As UInteger, armorRaceDe As Func(Of UInteger, UInteger), juego As Config_App.Game_Enum) As HashSet(Of UInteger)
        Dim razas As New HashSet(Of UInteger)()
        If raza = 0UI Then Return razas
        Dim comoFo4 = (juego <> Config_App.Game_Enum.Skyrim)
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("raza-sse-como-fo4") Then comoFo4 = True
#End If
        If Not comoFo4 Then
            Dim ar = armorRaceDe(raza)
            razas.Add(If(ar <> 0UI, ar, raza))
            Return razas
        End If
        Dim cur = raza
        While cur <> 0UI AndAlso razas.Add(cur)
            cur = armorRaceDe(cur)
        End While
        Return razas
    End Function

    ' ════════════════════════════════════════════════════════════════════════════════════════════════
    ' LA LEY — mutex entre ARMO equipados
    ' ════════════════════════════════════════════════════════════════════════════════════════════════

    ''' <summary>Un ARMO equipado. <see cref="Tag"/> es identidad del caller (el candidate del render, la
    ''' fila del editor): la ley no lo mira, lo devuelve.</summary>
    Public Class EquipItem
        Public ArmoFormID As UInteger
        ''' <summary>Secuencia de equipado: el orden del INAM del outfit. Ascendente = antes.</summary>
        Public Order As Integer
        Public EquipMask As UInteger
        Public GeometryMask As UInteger
        Public OcclusionMask As UInteger
        Public Tag As Object

    End Class

    ''' <summary>Reglas que NO son del motor y por eso se piden explícitamente.</summary>
    Public Class EquipOptions
        ''' <summary>Excepción "underarmor extendido" (caso Bridget/DCGuard, pedida por el usuario contra el
        ''' clipping): una pieza que declara capa de abajo (BODY o [U]) Y ADEMÁS bits [A] reserva esos [A] y
        ''' blinda su máscara, así que una pieza [A]-pura posterior que los pise se descarta entera.
        ''' NO es ley del motor. Medido sobre 581 realizaciones vanilla FO4: se activa en 45, elimina a
        ''' alguien que el any-bit puro no eliminaría en 30, y en 12 el veredicto final difiere del motor.
        ''' Clasifica con <see cref="EquipItem.GeometryMask"/> porque su premisa es geométrica ("esta malla
        ''' ya cubre el brazo"): moverla a EquipMask hace calificar a ~105 ARMO vanilla que hoy no y empeora
        ''' 22 realizaciones, todas en contra. Inerte en Skyrim (no tiene capas [U]/[A]).</summary>
        Public ExtendedUnderarmorException As Boolean = True
    End Class

    Public Class EquipResolution
        Public ReadOnly Winners As New List(Of EquipItem)
        Public ReadOnly Losers As New List(Of EquipItem)
    End Class

    ''' <summary>Resuelve el mutex entre los ARMO de un loadout. Any-bit sobre <see cref="EquipItem.EquipMask"/>
    ''' en los DOS juegos (ver el encabezado del módulo); la dirección la da <see cref="LastEquippedWins"/>.
    ''' EquipMask = 0 ⇒ el ítem NUNCA conflictúa: el motor hace `test` con 0 y da 0. (Medido: 0 ARMO con
    ''' BOD2=0 alcanzables desde un OTFT en Skyrim.esm y en Fallout4.esm; los que existen entran como piel,
    ''' que ni siquiera participa del torneo.)</summary>
    Public Function Resolve(items As IEnumerable(Of EquipItem), Optional options As EquipOptions = Nothing) As EquipResolution
        Dim res As New EquipResolution
        If items Is Nothing Then Return res
        Dim opts = If(options, New EquipOptions())
        Dim list = items.ToList()

        ' Sin bits con los que chocar, no hay torneo: entran verbatim y aportan su ocupación.
        For Each it In list.Where(Function(x) MutexMaskOf(x) = 0UI)
            res.Winners.Add(it)
        Next
        Dim contenders = list.Where(Function(x) MutexMaskOf(x) <> 0UI).ToList()

        Dim occupied As UInteger = 0UI      ' bits de EQUIP ya reclamados
        Dim reservedA As UInteger = 0UI
        Dim shielded As UInteger = 0UI
        Dim accepted As New List(Of EquipItem)

        ' Pasada 1a — underarmor extendido (regla nuestra, no del motor). Ascendente por Order.
        ' Clasifica y blinda con la GEOMETRÍA; reserva sobre los bits [A] geométricos.
        Dim aMask As UInteger = BipedSlots.RegionMask(BipedSlots.BipedRegion.Over)
        Dim uMask As UInteger = BipedSlots.RegionMask(BipedSlots.BipedRegion.Under)
        Const BODY_MASK As UInteger = &H8UI     ' bit 3 = slot 33 (FO4). En Skyrim aMask=0 ⇒ toda la pasada es inerte.
        Dim extendedSet As New HashSet(Of EquipItem)
        If opts.ExtendedUnderarmorException AndAlso aMask <> 0UI Then
            For Each it In contenders.OrderBy(Function(x) x.Order)
                Dim g = it.GeometryMask
                Dim hasUnderlayer = (g And BODY_MASK) <> 0UI OrElse (g And uMask) <> 0UI
                If Not (hasUnderlayer AndAlso (g And aMask) <> 0UI) Then Continue For
                extendedSet.Add(it)
                Dim m = MutexMaskOf(it)
                ' La MISMA máscara que acumula `occupied`. Mezclar las dos (EquipMask acá y MutexMaskOf
                ' allá) deja el bit 60 fuera de `occupied` para siempre ⇒ `freeBits` nunca da 0 para un
                ' ítem que lo declare y el guard de abajo queda decorativo: dos underarmor extendidos con
                ' BOD2 idéntico {33,41,60} ganan LOS DOS (dos torsos dibujados uno sobre otro). Sin
                ' alcance vanilla (0 de 79 extended-underarmor de FO4 declaran el 60), pero alcanzable con
                ' mods y tildando el slot a mano en el editor de ARMO.
                Dim freeBits = m And Not occupied
                If freeBits = 0UI Then
                    res.Losers.Add(it)
                    Continue For
                End If
                occupied = occupied Or m
                shielded = shielded Or g
                reservedA = reservedA Or (g And aMask)
                accepted.Add(it)
            Next
        End If

        ' Pasada 1b — mutex atómico any-bit. Descendente por Order = gana el último equipado, que es la ley
        ' verificada en LOS DOS motores (ver el bloque "LA LEY, VERIFICADA EN LOS DOS MOTORES", arriba en
        ' este archivo). Que `Order` sea el orden del INAM del outfit es premisa NUESTRA: el RE estableció
        ' la DIRECCIÓN, no en qué orden el motor equipa los ítems de un outfit.
        Dim ordered = contenders.Where(Function(x) Not extendedSet.Contains(x)).
                                 OrderByDescending(Function(x) x.Order).ToList()
        Dim acceptedRest As New List(Of EquipItem)
        For Each it In ordered
            If (it.GeometryMask And reservedA) <> 0UI Then res.Losers.Add(it) : Continue For
            If (it.GeometryMask And shielded) <> 0UI Then res.Losers.Add(it) : Continue For
            Dim m = MutexMaskOf(it)
            If (m And occupied) <> 0UI Then res.Losers.Add(it) : Continue For
            occupied = occupied Or m
            acceptedRest.Add(it)
        Next
        accepted.AddRange(acceptedRest)

        res.Winners.AddRange(accepted)
        Dim sorted = res.Winners.OrderBy(Function(x) x.Order).ToList()
        res.Winners.Clear()
        res.Winners.AddRange(sorted)
        Return res
    End Function

End Module

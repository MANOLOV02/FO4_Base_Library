Option Strict On

Imports System.Collections.Concurrent
Imports System.Linq
Imports FO4_Base_Library.Canon.CanonInterpretacion

''' <summary>BUILDER del face-tint de SSE: resuelve QUÉ hornea el CreationKit en
''' <c>FaceGenData\FaceTint\&lt;plugin&gt;\&lt;fid&gt;.dds</c> — las capas, su orden, su color y su cobertura, más
''' el seed. NO compone: el compose lo hace <see cref="FaceTintCpuCompositor.ComposeChannelAccum"/>, el
''' mismo que usa Fallout. Este módulo aporta DATOS y su set de defaults; cómo se compone es único.
''' <para>MODELO DEL MOTOR (verificado en CreationKit.exe, no curve-fit): BSFaceGenUtils arma un float4[16] de
''' {color x 1/255, interp} por mascara de tint y se lo pasa a un pixel shader de image-space. NUNCA lee un
''' campo de "tipo": TODA capa es el mismo lerp gateado por cobertura, no hay blend-op por tipo. Por capa,
''' <c>coverage = maskR x TINV</c> y <c>acc = lerp(acc, color, coverage)</c>.</para>
''' <para>La base es el color de piel del NPC (QNAM) PLANO: medido, la region de piel del _d que hornea el CK
''' es plana e igual al QNAM. El DETALLE del diffuse lo agrega el shader en RENDER, asi que no esta en el _d
''' horneado (usar el head diffuse como base da ~52/255, mal).</para>
''' <para>⚠ï¸ SOBRE LA PALABRA "LINEAR" EN ESTE MODULO (anotado, NO renombrado): ni DecodeDds ni
''' DecodeTextureRgba aplican la curva sRGB a lineal, devuelven <c>byte/255</c> CRUDO. "linear RGBA" en las
''' firmas de este modulo, de SseOverlayCompositor y de SseSkeeMaskReader significa "valor de ALMACENAMIENTO
''' normalizado a [0,1]", no "en espacio lineal". El fold (<see cref="SseFaceGenBaker.FoldFacetintIntoDiffuse"/>)
''' tampoco linealiza por su cuenta: convierte entre los espacios del bucket Fold, que en la ley SSE coinciden.</para>
''' <para>Las mascaras de tatuaje (TINI 65-74) traen TINT pero no TINP: igual tienen que registrarse
''' (flush-on-new-TINI) o los NPC con war-paint se van a ~74/255.</para>
''' <para>Es el analogo SSE de <see cref="FaceTintInputBuilder"/> (FO4) y es SSE-only: los callers gatean por
''' juego. Ver 31-sse-facetint-spec.</para></summary>
Public Module SseFaceTintComposer
    ''' <summary>CAPACIDAD DECLARADA del espejo CPU de ESTE camino, para los call sites GL que lo tienen de
    ''' espejo. El espejo es <see cref="FaceTintCpuCompositor"/>, que implementa la ley de los cuatro espacios
    ''' completa: siembra EN AccumSpace, compone entero ahí y hace UN solo pase AccumSpace→OutputSpace al
    ''' cerrar el canal.
    ''' <para>La constante sigue viviendo acá y no se reemplaza por la de <c>FaceTintCpuCompositor</c> en
    ''' los call sites: lo que declara no es "qué compositor corre" sino "qué CAMINO se está espejando", y el
    ''' del facetint de SSE es distinto del de la cara de FO4 aunque hoy los dos terminen en la misma función.
    ''' Ver <see cref="FaceTintConvention.FaceTintCpuMirrorCapability"/>.</para>
    ''' <para>NO degradarla a OutputSpaceOnly: el GL comparte ApplyFaceTintPipeline con FO4, asi que con el CPU
    ''' sin implementar la ley hay que SUPRIMIR el flag del lado GL para que no divergan — apagar el sintoma en
    ''' un lado en vez de cerrar el hueco en el otro. "SSE es all-linear asi que da igual" tampoco vale: es una
    ''' COINCIDENCIA de configuracion (alcanza con poner os=G22 en CharGen Options para romperla).</para></summary>
    Public Const AccumSpaceCapability As FaceTintConvention.FaceTintCpuMirrorCapability =
        FaceTintConvention.FaceTintCpuMirrorCapability.FourSpaceAccumulator

    ''' <summary>LA ETAPA DEL COMPOSE DE LA CARA BASE de SSE (el facetint), UN valor para los cinco sitios que la componen: el
    ''' bake y el render CPU (<see cref="ComposeLinearRgba"/>), el render GPU por defecto y su replica CPU de paridad
    ''' (FO4_NPC_Manager SseFoldLayerStack), NpcFaceTintResolver y el sandbox _2b de FaceGenBuilder. Nothing = cada canal
    ''' su etapa de tint (el contrato de <see cref="FaceTintCompositor.ApplyFaceTintPipeline"/>, Nullable a proposito).
    ''' ParityGate qnam-face compara ESTE valor contra la etapa del pliegue del QNAM del cuerpo (gates debiles de sombras, 3-dic).</summary>
    Public ReadOnly FaceComposeStage As FaceTintConvention.FaceTintStage? = Nothing

    ''' <summary>One RACE tint-layer preset: a named colour swatch the CK's tinting dropdown offers for this layer.
    ''' The NPC record selects one by its <see cref="Tirs"/> value stored in the layer's TIAS field (TIAS = TIRS →
    ''' the preset's CLFM colour; TIAS = -1 → the layer uses a custom RGB, not a preset). Verified against vanilla
    ''' Skyrim.esm: for every NPC skin-tone layer with TIAS≥0, its TINC == the CLFM colour of the preset whose
    ''' TIRS == TIAS (1673/1673, zero exceptions).</summary>
    Public Structure SseTintPreset
        Public Tirs As Integer       ' TIRS — the preset's index; the NPC's TIAS references this value
        Public Clfm As UInteger      ' TINC (RACE preset) — the CLFM formID whose CNAM colour this preset applies
        Public Value As Double       ' TINV (RACE preset) — the preset's default coverage (FLOAT 0-1)
    End Structure

    ''' <summary>One RACE tint mask: the greyscale mask texture path + its TINP mask type (-1 when the layer
    ''' omits TINP, e.g. tattoos). Type is retained for tooling/diagnostics only — the blend is uniform.</summary>
    Public Structure SseTintMask
        Public Index As Integer      ' TINI — the layer's index (NPC tints reference the RACE layer by this)
        Public Path As String        ' TINT — greyscale mask texture path
        Public MaskType As Integer   ' TINP — mask type (-1 when omitted). Diagnostic only; blend is uniform.
        Public DefaultClfm As UInteger ' TIND — CLFM formID of the default preset (colour for unauthored layers)
        Public DefaultValue As Double  ' the default preset's TINV (coverage for unauthored layers)
        Public Presets As List(Of SseTintPreset) ' the CK dropdown's swatches for this layer (TIRS→CLFM/value); may be empty
    End Structure

    ' CONCURRENTDICTIONARY, NO Dictionary. Estos cuatro caches los tocan DOS HILOS a la vez:
    '   • el BAKE corre en el ThreadPool (MainForm.RunChargenBake / BuildCharGenSingle / el batch loose hacen
    '     `Await Task.Run(...)` cuando WriteGPUSandboxOutput=False, que es el caso de RELEASE), y
    '   • el RENDER corre en el hilo UI — que sigue bombeando mensajes DURANTE ese await, así que un WM_PAINT
    '     entra a NpcFaceTintResolver → ComposeLinearRgba/DecodeTextureRgba → acá, en paralelo con el bake.
    ' Un Dictionary en escritura concurrente no da "un valor raro": puede colgar el proceso en un bucle infinito
    ' dentro de Insert() al re-hashear. Con ConcurrentDictionary el patrón de uso (TryGetValue + indexer set) es
    ' idéntico, así que no cambia ni la lógica ni el resultado — sólo deja de ser una bomba de tiempo.
    ' Per-race+gender ORDERED tint-layer list cache (identical across NPCs of the same race). The engine
    ' composes cb2[0..15] in this RACE order (builder @0x1915DD0). Keyed "<raceFid><F|M>".
    Private ReadOnly _layersCache As New ConcurrentDictionary(Of String, List(Of SseTintMask))
    ' La cache de decode+resample NO vive aca: es el NIVEL 2 de FaceTintCpuCompositor (CachedUnitDecode), cuya
    ' clave lleva el tamaño destino y que consulta el techo `BatchDecodeCacheBudgetBytes` mientras hay lote
    ' activo. Ver DecodeMask.
    ' Resolved CLFM formID -> linear RGB [0,1] (race-default colours), cached.
    Private ReadOnly _clfmCache As New ConcurrentDictionary(Of UInteger, Double())

    ' LOS DOS CACHES DE ACA son datos de RECORD, no texturas: no consultan techo porque no pesan, y su vida es
    ' la del LOAD ORDER (ClearCaches). El que pesa —y el que el techo gobierna— no vive en este modulo.

    ''' <summary>Suelta el cache de TEXTURA, el que pesa: el resultado decodificado y resampleado.
    ''' <para>VIDA PER-NPC, igual que del lado FO4: se conserva entre recargas del MISMO NPC -para que la
    ''' edicion viva siga rapida al segundo click- y se suelta al cambiar de NPC raiz. Las mascaras del RACE se
    ''' comparten entre NPCs de esa raza, asi que soltarlas cuesta re-decode y re-resample en el proximo cambio;
    ''' se paga a proposito para que la app no acumule memoria navegando.</para>
    ''' <para>⛔ NO toca <see cref="_layersCache"/> ni <see cref="_clfmCache"/>: son datos de RECORD (lista
    ''' ordenada de capas por raza+genero, CLFM a RGB), no pesan y re-parsearlos en cada cambio de NPC seria
    ''' churn puro. Su vida es la del LOAD ORDER y la maneja <see cref="ClearCaches"/>.</para>
    ''' <para>Suelta SOLO el cache de SESION (el que sobrevive entre refrescos de la edicion viva). El BARRIDO
    ''' del bake no pasa por aca: usa el cache de LOTE, que abren y cierran Begin/EndBatchDecodeCache, asi que
    ''' ahi la reutilizacion entre NPCs de la misma raza se conserva, que es donde mas rinde.</para>
    ''' <para>El cache vive en FaceTintCpuCompositor; aca queda el nombre por el que lo llaman los callers del
    ''' otro repositorio.</para></summary>
    Public Sub ClearTextureCaches()
        FaceTintCpuCompositor.ClearSessionUnitCache()
    End Sub

    ''' <summary>Drop the per-race layer + decoded-texture + CLFM caches (call on FilesDictionary rebuild).</summary>
    Public Sub ClearCaches()
        _layersCache.Clear()
        ClearTextureCaches()
        _clfmCache.Clear()
    End Sub

    ''' <summary>Compose the SSE face tint for an NPC into a W×H linear RGBA buffer ([0,1], length W*H*4,
    ''' order R,G,B,A). Returns Nothing when the race/face-texture/QNAM can't be resolved. Pure — no GL, no
    ''' file writes. The caller encodes to DXT5 (bake) or uploads to GL (render).</summary>
    ''' <param name="npcRec">The NPC_ record (source of QNAM + the TINI/TINC/TINV/TIAS tint layer list).</param>
    ''' <param name="race">Parsed RACE (source of the default face TXST + the per-gender tint masks).</param>
    ''' <param name="npcTintLayers">Las capas de tinte del record canónico (TINI/TINC/TINV/TIAS). Cuando
    ''' vienen, el mapa de tints autorados sale de ACÁ y no de npcRec.Subrecords — así las ediciones vivas
    ''' (Edit Face → Face Tints), que aterrizan en el record de la sombra, entran al render y al horneado.
    ''' Nothing = se lee el PluginRecord crudo.</param>
    Public Function ComposeLinearRgba(pm As PluginManager, npcRec As PluginRecord, race As Canon.IRace,
                                      raceFormID As UInteger, isFemale As Boolean,
                                      Optional w As Integer = 512, Optional h As Integer = 512,
                                      Optional baseImg As Single() = Nothing,
                                      Optional npcTintLayers As IReadOnlyList(Of Canon.NpcSSE_TintLayers) = Nothing,
                                      Optional tintTexOverride As Dictionary(Of Integer, String) = Nothing) As Single()
        If pm Is Nothing OrElse npcRec Is Nothing OrElse race Is Nothing Then Return Nothing
        If w <= 0 OrElse h <= 0 Then Return Nothing
        Dim npix = w * h

        ' ENGINE-EXACT — decoded 100% from (a) the facegen-tint pixel shader (ps_5_0, DXBC @0x40033A8) and
        ' (b) the cb2-source builder @0x1915DD0. Shader: base = 0.5; per layer acc = lerp(acc, colour,
        ' mask.r × interp); out.w = 1; UNIFORM, no per-type branch. Builder: iterate the RACE's tint layers
        ' IN RACE ORDER — for each, colour+interp come from the NPC's authored tint for that layer INDEX if
        ' present, else the RACE default (TIND→CLFM colour). interp = value_byte × 0.01 (both confirmed in the
        ' binary). The RACE order (not NPC subrecord order) is what fills cb2[0..15]; lerp is not commutative.
        ' Esa ley NO se ejecuta acá: vive en la convención (bucket SSE) y la aplica el compositor compartido.
        ' Este módulo aporta los DATOS — qué capas, en qué orden, con qué color y cobertura.

        ' CAPAS: la MISMA fuente que el camino GPU (BuildLayerInputs). NO reimplementar acá ni la resolución de
        ' capas ni el loop de compose: dos implementaciones del mismo camino divergen sin que nadie se equivoque
        ' en la matemática. Las capas viajan con sus BYTES y el compositor las decodifica y muestrea — el MISMO
        ' camino que Fallout, sin excepción para este juego. La capa que no decodifica la descarta el compositor.
        Dim layers = BuildLayerInputs(pm, npcRec, race, raceFormID, isFemale, npcTintLayers, tintTexOverride)
        If layers Is Nothing Then Return Nothing

        ' SEED: la baseImg del caller (modo diagnóstico del probe) gana; si no, la ley del bucket.
        Dim seed = If(baseImg IsNot Nothing AndAlso baseImg.Length >= npix * 4,
                      FaceTintCpuCompositor.FaceTintSeedSpec.FromBuffer(baseImg),
                      BuildSeedSpec())
        ' El ALPHA: con baseImg viaja el del caller (Passthrough, que es lo que hacía el Array.Copy); con el
        ' seed de la ley el facetint sale opaco (out.w = 1 del shader del motor).
        Dim alphaPolicy = If(seed.Kind = FaceTintCpuCompositor.FaceTintSeedKind.Provided,
                             FaceTintCpuCompositor.FaceTintAlphaPolicy.Passthrough,
                             FaceTintCpuCompositor.FaceTintAlphaPolicy.Opaque)

        ' Sin region swaps: el facetint de SSE es tint-only.
        Dim acc = FaceTintCpuCompositor.ComposeChannelAccum(seed, w, h, FaceTintChannel.Diffuse,
                                                            layers, Nothing, Nothing, alphaPolicy, stage:=FaceComposeStage)
        ' AoS float y NO bytes: el fold amplifica ×255/64, así que cuantizar acá es una regresión MEDIDA.
        Return FaceTintCpuCompositor.AccumToRgbaAos(acc)
    End Function

    ''' <summary>Las capas de tinte que trae el record del NPC. Vacio -y no Nothing- cuando el
    ''' record no es de Skyrim: Nothing significa que no hay record canonico y hay que leer el crudo,
    ''' que es otra cosa.</summary>
    Public Function CapasDeTinteSse(npc As Canon.INpc) As IReadOnlyList(Of Canon.NpcSSE_TintLayers)
        Dim ns = TryCast(npc, Canon.NpcSSE)
        If ns Is Nothing Then Return Array.Empty(Of Canon.NpcSSE_TintLayers)()
        Return ns.TintLayers
    End Function

    ''' <summary>El SEED del acumulador del facetint SSE, resuelto desde la LEY (el bucket de CharGen
    ''' Options) y no desde un literal. Hermano de <see cref="BuildLayerInputs"/>: el builder de este juego
    ''' aporta las capas Y el seed, que son los dos DATOS que el compositor compartido necesita.
    ''' <para>Va como función aparte y no como segundo valor de retorno de <see cref="BuildLayerInputs"/> porque
    ''' <c>BuildLayerInputs</c> tiene cuatro call sites en el OTRO repositorio y los dos repos no tienen commit
    ''' atómico. La fuente sigue siendo única — es este módulo.</para>
    ''' <para>Con <c>SeedMode = BaseTexture</c> devuelve el modo de textura SIN textura, y el compose sale
    ''' Nothing: el facetint del CK es TINT-ONLY, no hay base de donde sembrar. NO taparlo con el constante —ese
    ''' literal es justo el que esconde el bug— y el caller ya REPORTA el fallo (el slot 6 depende de que
    ''' esto no sea Nothing). Un config viejo no puede llegar acá: lo corrige el upgrade de versión
    ''' (<see cref="FaceTintConvention.FaceTintConventionSettings.UpgradeInPlace"/>).</para></summary>
    Public Function BuildSeedSpec() As FaceTintCpuCompositor.FaceTintSeedSpec
        If FaceTintConvention.SeedModeValue <> FaceTintConvention.FaceTintSeedMode.Constant Then
            Return FaceTintCpuCompositor.FaceTintSeedSpec.FromTextureSource(Nothing)
        End If
        Dim k = FaceTintConvention.SeedConstantValue()
        Return FaceTintCpuCompositor.FaceTintSeedSpec.FromConstant(k(0), k(1), k(2))
    End Function

    ''' <summary>El seed del facetint SSE como TERNA RGB [0,1], para los caminos que lo siembran como
    ''' TEXTURA PLANA (los cuatro de GPU: el facetint del render plegado y del NO plegado, y los sandboxes
    ''' <c>_2b</c>/<c>_2d</c> del bake). Sale de <see cref="BuildSeedSpec"/> — la MISMA ley que consumen el
    ''' compose CPU y el QNAM del cuerpo —, no de un literal.
    ''' <para>NO cablear el 0,5 en los call sites (ni como <c>0.5F</c> ni como el byte <c>128</c> = 0,50196): así
    ''' el seed de CharGen Options entra por el camino CPU y NO por el GPU —que es el que corre por default
    ''' (<c>Setting_GPUSkinning</c>)—, mover el seed no cambia el render, y CPU y GPU componen desde números
    ''' distintos sin que ningún instrumento lo vea.</para>
    ''' <para>DEVUELVE Nothing —y NO 0,5— cuando la ley no pide seed constante. El facetint del CK es
    ''' TINT-ONLY: no hay textura base de donde sembrar, así que el caller tiene que ABORTAR con log, que es
    ''' exactamente lo que hace el camino CPU (<see cref="ComposeLinearRgba"/> devuelve Nothing). Taparlo con
    ''' un constante reintroduce el literal que esconde el bug.</para></summary>
    Public Function TryGetFlatSeedRgb() As Single()
        Dim spec = BuildSeedSpec()
        If spec.Kind <> FaceTintCpuCompositor.FaceTintSeedKind.Constant Then Return Nothing
        Return New Single() {spec.R, spec.G, spec.B}
    End Function

    ''' <summary>Mapa de tints AUTORADOS del NPC: indice de capa -> {R, G, B (TINC/255), t de la capa (L1-L2 del CK)}, armado
    ''' COMO LO ARMA EL CK SSE (gd-12 §11e, gd12-09; volcados del CK SSE gd12\re\dis_ck_capa_ctor_0x14191D320.txt, dis_ck_capa_por_indice.txt,
    ''' dis_ck_tinv_load_0x14190AC53.txt):
    ''' <list type="bullet">
    ''' <item>cada TINI abre una capa NUEVA con el constructor 0x14191D320: color 0xFFFFFFFF (0x14191D32F) = (1, 1, 1), indice el
    ''' TINI (0x14191D33F), preset &amp;HFFFF (0x14191D34D) y TINV 0 (0x14191D356) = t 0;</item>
    ''' <item>TINC y TINV escriben en la ULTIMA capa abierta (TINC 0x14190C023.., TINV 0x14190BEF0..BF85), sin arrastre de una capa
    ''' a la siguiente; antes del primer TINI no escriben nada;</item>
    ''' <item>la capa existe aunque no traiga TIAS (el TIAS sólo escribe el preset, 0x14190BF8D.., que este mapa no lleva);</item>
    ''' <item>buscar por indice (0x141025F6C -> 0x141915940) devuelve la PRIMERA capa con ese indice (el lazo corta en
    ''' 0x14191597A..980): con un indice repetido el mapa guarda la primera.</item>
    ''' </list>
    ''' La t es la del builder del CK SSE 0x141915DD0 (<see cref="TDeLaCapaDelCk"/>), entregada como el Double exacto de ese float: la
    ''' cara (<see cref="TintLayerInput"/>, <c>CSng(iv)</c>) y el cuerpo (<see cref="ResolveSkinToneQnam"/>) reciben el MISMO float
    ''' (decision del usuario gd12-15 (a), 4-dic). El color sigue como TINC/255 en Double (L5: 0/256 distintos de f32(b)/255f).
    ''' <para>Medido sobre el corpus (gd12\re\capas_ck.txt): el armado del CK da los mismos mapas de capa que el de antes de gd-12
    ''' (que confirmaba la capa en el TIAS, arrastraba color y TINV y dejaba ganar la ultima) en base + CC: 0 distintos. Lo que
    ''' cambia es la t (gd12\re\t_cara.txt: 922 + 85 capas), con las 4 huellas iguales (§14.1). ParityGate qnam-ck [qnam-ck-capa]
    ''' prueba el armado contra la transcripcion del CK en records sinteticos (sin TINC, sin TINV, sin TIAS, indice repetido).</para>
    ''' <para>FUENTE UNICA de las DOS replicas de la cara: la CPU (<see cref="ComposeLinearRgba"/>) y la GPU
    ''' (<see cref="BuildLayerInputs"/>) llaman ACA, y el cuerpo (<see cref="ResolveSkinToneQnam"/>) tambien. ⛔ NO volver a
    ''' inlinearlo en cada una: dos copias divergen en el VALOR entre CPU y GPU, en silencio.</para>
    ''' <para><paramref name="npcTintLayers"/> = las capas del record CANONICO, que es donde aterrizan las ediciones del editor y
    ''' del preset; Nothing = se leen del PluginRecord crudo, que es el camino de los arneses, que no arman un record canonico.</para>
    ''' <para>⚠️ La t NO se acota A PROPOSITO: el CK no la acota (L1-L2 dan de −1,28 a 1,27). Con TINV de 101 a 127 la t pasa de 1 y
    ''' las dos replicas de la cara divergen (el GPU acota la cobertura y el CPU no): se avisa (<see cref="AvisarTinvFueraDeSpec"/>),
    ''' no se acota.</para></summary>
    Friend Function BuildNpcAuthoredTintMap(npcRec As PluginRecord,
                                             npcTintLayers As IReadOnlyList(Of Canon.NpcSSE_TintLayers)) As Dictionary(Of Integer, Double())
        Dim npcMap As New Dictionary(Of Integer, Double())
        ' Sin capas Y sin record ⇒ no hay tints autorados: mapa vacío (lo usa ResolveSkinToneQnam, que sólo
        ' tiene la lista cruda `npc.SseTintRaw` y puede venir Nothing).
        If npcTintLayers Is Nothing AndAlso npcRec Is Nothing Then Return npcMap
        ' La capa abierta: la que crea el último TINI (Nothing antes del primero: TINC y TINV no escriben nada).
        Dim abierta As Double() = Nothing
        Dim idxAbierta As Integer = -1
        Dim abrir = Sub(idx As Integer)
                        abierta = New Double() {1.0, 1.0, 1.0, 0.0}   ' 0x14191D320: color 0xFFFFFFFF, TINV 0
                        idxAbierta = idx
                        If Not npcMap.ContainsKey(idx) Then npcMap(idx) = abierta   ' 0x141915940: gana la PRIMERA con ese indice
                    End Sub
        Dim ponerTinv = Sub(dword As UInteger)
                            If abierta Is Nothing Then Return
                            abierta(3) = TDeLaCapaDelCk(dword)
                            AvisarTinvFueraDeSpec(dword, idxAbierta)
                        End Sub

        ' El record CANONICO: cada elemento agrupa los campos que siguen a un TINI. Un elemento sin TINI es la continuación del
        ' anterior en el archivo: sus TINC / TINV escriben en la capa abierta, como en el CK.
        If npcTintLayers IsNot Nothing Then
            For Each capa In npcTintLayers
                If capa Is Nothing Then Continue For
                If capa.LayerTintIndexPresente Then abrir(CInt(capa.LayerTintIndex))
                ' El color entra sólo cuando vienen los TRES componentes (un TINC truncado no trae color que escribir).
                If abierta IsNot Nothing AndAlso capa.TintColorRedPresente AndAlso capa.TintColorGreenPresente AndAlso capa.TintColorBluePresente Then
                    abierta(0) = capa.TintColorRed / 255.0
                    abierta(1) = capa.TintColorGreen / 255.0
                    abierta(2) = capa.TintColorBlue / 255.0
                End If
                If capa.LayerInterpolationValuePresente Then ponerTinv(capa.LayerInterpolationValue)
            Next
            Return npcMap
        End If

        ' Guardas de nulidad/longitud: sólo evitan excepciones con datos malformados; con datos bien formados
        ' el resultado es idéntico ⇒ no tocan el bake.
        For Each sr In npcRec.Subrecords
            Select Case sr.Signature
                Case "TINI" : If sr.Data IsNot Nothing AndAlso sr.Data.Length >= 2 Then abrir(BitConverter.ToUInt16(sr.Data, 0))
                Case "TINC"
                    If abierta IsNot Nothing AndAlso sr.Data IsNot Nothing AndAlso sr.Data.Length >= 3 Then
                        abierta(0) = sr.Data(0) / 255.0 : abierta(1) = sr.Data(1) / 255.0 : abierta(2) = sr.Data(2) / 255.0
                    End If
                Case "TINV" : If sr.Data IsNot Nothing AndAlso sr.Data.Length >= 4 Then ponerTinv(BitConverter.ToUInt32(sr.Data, 0))
            End Select
        Next
        Return npcMap
    End Function

    ''' <summary>LA t DE UNA CAPA AUTORADA, COMO LA ARMA EL CK (gd-12 L1-L2), devuelta como el Double exacto del float:
    ''' <list type="bullet">
    ''' <item>L1, la carga del TINV (CK SSE 0x14190AC53 case 'TINV' -> 0x14190BEF0..BF85): lee el dword, <c>max(dword con signo, 0)</c>
    ''' (0x141021CA0 -> 0x1413839A0) y guarda el BYTE BAJO en la capa (+8): un dword de 2^31 en adelante es negativo y da 0;</item>
    ''' <item>L2, el builder 0x141915DD0: <c>movsx</c> del byte (0x141915F26, int8), <c>cvtsi2ss</c> (F2A) y <c>mulss</c> por
    ''' [0x1430154D8] = 0x3C23D70A = 0.0099999998 (F2E).</item>
    ''' </list>
    ''' Asi un TINV de 128 da −1,28, 200 da −0,56 y 300 da 0,44 (ningun vanilla llega ahi; se transcribe igual). La lee
    ''' <see cref="BuildNpcAuthoredTintMap"/>, el unico dueño de la t de la capa para la cara y el cuerpo (gd12-15).</summary>
    Friend Function TDeLaCapaDelCk(dword As UInteger) As Double
        Dim b8 As Integer = If(dword < 2147483648UI, CInt(dword And &HFFUI), 0)
        Dim s8 As Integer = If(b8 > 127, b8 - 256, b8)
        Return CDbl(CSng(s8) * 0.01F)
    End Function

    ''' <summary>Aviso de TINV fuera de spec (mas de 100: la t del CK pasa de 1, o el byte bajo / el int8 de L1-L2 la cambian). Ver
    ''' la nota de <see cref="BuildNpcAuthoredTintMap"/>: no se acota, sólo se avisa.</summary>
    Private Sub AvisarTinvFueraDeSpec(dword As UInteger, idx As Integer)
        If dword <= 100UI Then Return
        Dim vLog = dword, idxLog = idx, tLog = TDeLaCapaDelCk(dword)
        Logger.LogLazy(Function() $"[SSE-TINT] TINV FUERA DE SPEC: idx={idxLog} TINV={vLog} (>100) -> t del CK {tLog:R} " &
                                  "(L1-L2: max(dword con signo, 0), byte bajo, int8, x0.01f). Con t > 1 la cara CPU y GPU divergen " &
                                  "(el GPU acota la cobertura, el CPU no).")
    End Sub

    ''' <summary>Contraparte GPU de <see cref="ComposeLinearRgba"/>: resuelve las capas de tint del NPC como
    ''' <see cref="FaceTintLayerInput"/> (PaletteMask) para el compositor GL (<c>ApplyFaceTintPipeline</c>). La
    ''' resolución es IDÉNTICA a ComposeLinearRgba (RACE order, color authored-vs-default, TINV, override de máscara),
    ''' de modo que componer estas capas sobre un base PLANO = seed (0.5) por GL reproduce el compose CPU del <c>_2</c>
    ''' → el par <c>_2</c> vs <c>_2b</c> mide la paridad CPU==GPU del facetint base. Los bytes de máscara salen del
    ''' FilesDictionary (el pipeline GL los decodea/sube). Nothing si no resuelve race/npc. SSE-only (debug sandbox).</summary>
    Public Function BuildLayerInputs(pm As PluginManager, npcRec As PluginRecord, race As Canon.IRace,
                                     raceFormID As UInteger, isFemale As Boolean,
                                     Optional npcTintLayers As IReadOnlyList(Of Canon.NpcSSE_TintLayers) = Nothing,
                                     Optional tintTexOverride As Dictionary(Of Integer, String) = Nothing) As List(Of FaceTintLayerInput)
        If pm Is Nothing OrElse npcRec Is Nothing OrElse race Is Nothing Then Return Nothing

        ' Tints AUTORADOS del NPC — MISMA FUENTE que la réplica CPU (ComposeLinearRgba). No re-inlinear:
        ' estaban duplicados y una edición en un solo sitio hacía divergir CPU y GPU en silencio.
        Dim npcMap = BuildNpcAuthoredTintMap(npcRec, npcTintLayers)

        Dim layers = SortSseTintLayers(GetRaceLayersOrdered(pm, raceFormID, isFemale), npcMap)   ' orden configurable, default RaceMenu
        ' Canal de la máscara según la ley SSE (default R). El shader GL PaletteMask lo lee por uniform (FO4=verde).
        Dim maskCh As Integer = MaskChannelIndex(FaceTintConvention.ActiveSettings().Diffuse)
        Dim outp As New List(Of FaceTintLayerInput)
        For Each layer In layers
            Dim cr As Double, cg As Double, cbb As Double, iv As Double
            Dim authored As Double() = Nothing
            If npcMap.TryGetValue(layer.Index, authored) Then
                cr = authored(0) : cg = authored(1) : cbb = authored(2) : iv = authored(3)
            Else
                Dim dc = ResolveClfmColor(pm, layer.DefaultClfm)
                cr = dc(0) : cg = dc(1) : cbb = dc(2) : iv = layer.DefaultValue
            End If
            Dim maskPath = layer.Path
            Dim custPath As String = Nothing
            If tintTexOverride IsNot Nothing AndAlso tintTexOverride.TryGetValue(layer.Index, custPath) AndAlso Not String.IsNullOrEmpty(custPath) Then
                maskPath = custPath
            End If
            If iv <= 0.0 OrElse String.IsNullOrEmpty(maskPath) Then Continue For
            Dim key = NormalizeTextureKey(maskPath)   ' MISMA normalización que el CPU (ver NormalizeTextureKey)
            If String.IsNullOrEmpty(key) Then Continue For
            Dim mb = FilesDictionary_class.GetBytes(key)
            If mb Is Nothing Then Continue For
            outp.Add(TintLayerInput(layer, cr, cg, cbb, iv, mb, key, maskCh))
        Next
        Return outp
    End Function

    ''' <summary>LA CAPA DE ENTRADA del compositor para UNA capa de tinte de la RACE de SSE, escrita UNA vez: su Kind, su
    ''' BlendOp y su TextureSet (los argumentos de la convencion de la capa, FaceTintConvention.LayerConvention), su color y
    ''' su cobertura. La usan <see cref="BuildLayerInputs"/> (las capas de la cara, CPU y GPU) y ParityGate qnam-face (la
    ''' capa de skin-tone de la cara contra el pliegue del QNAM del cuerpo).</summary>
    Friend Function TintLayerInput(layer As SseTintMask, cr As Double, cg As Double, cbb As Double, iv As Double,
                                   maskBytes As Byte(), key As String, maskCh As Integer) As FaceTintLayerInput
        Dim entrada = New FaceTintLayerInput With {
                .Kind = FaceTintLayerKind.PaletteMask,
                .LayerDdsBytes = maskBytes, .LayerCacheKey = key,
                .R = ClampByteLocal(CSng(cr * 255.0)), .G = ClampByteLocal(CSng(cg * 255.0)), .B = ClampByteLocal(CSng(cbb * 255.0)),
                .Opacity = CSng(iv), .BlendOp = 0, .Slot = 0US, .IsTextureSet = False,
                .PaletteMaskChannel = maskCh,
                .DebugName = $"sse-tint idx={layer.Index}"}
#If DEBUG Then
        ' GATE (ParityGate qnam-face, subject mutant): la capa de SKIN-TONE de la cara (TINP MaskType 6) con BlendOp Multiply
        If Fo4GBufferConstants.GateMutantOn("qnam-skin-blendop") AndAlso layer.MaskType = 6 Then entrada.BlendOp = 1
#End If
        Return entrada
    End Function

    ''' <summary>Clamp a double a byte [0,255] con redondeo. Local (SseFaceTintComposer no comparte el de FaceGenBuilder).</summary>
    Private Function ClampByteLocal(v As Single) As Byte
        If v < 0.0F Then Return 0
        If v > 255.0F Then Return 255
        Return CByte(MathF.Round(v, MidpointRounding.ToEven))
    End Function

    ''' <summary>Índice de canal (0..3) de la máscara según la ley del bucket. ByKind en SSE = R (todas las
    ''' capas facegen-tint usan el canal rojo, verificado en los .fx type==1). R/G/B/A = ese canal explícito.</summary>
    Private Function MaskChannelIndex(bucket As FaceTintConvention.FaceTintBucketConvention) As Integer
        If bucket Is Nothing Then Return 0
        Select Case bucket.MaskChannel
            Case FaceTintConvention.FaceTintMaskChannel.G : Return 1
            Case FaceTintConvention.FaceTintMaskChannel.B : Return 2
            Case FaceTintConvention.FaceTintMaskChannel.A : Return 3
            Case Else : Return 0   ' R y ByKind → canal rojo (SSE)
        End Select
    End Function

    ''' <summary>SSE analogue of FO4's <c>DeriveSkinToneQnam</c>: the QNAM (TextureLighting) colour the CREATION KIT recomputes
    ''' for an NPC from the RACE's SKIN-TONE tint layer (CK SSE 1.7.99 0x14190EBC0; gd-12, gd12\propuesta_final.md §1 and §3).
    ''' SSE QNAM has NO alpha: the intensity is FOLDED INTO the colour. Returned A = 255.
    ''' <list type="bullet">
    ''' <item>L4: the FIRST race layer with TINP 6 (0x14190ECB4), in RACE order (<see cref="GetRaceLayersOrdered"/>).</item>
    ''' <item>(c, t): the NPC's authored layer for that INDEX if present, with the t of L1-L2 from the one layer reader
    ''' (<see cref="BuildNpcAuthoredTintMap"/>, the same map and the same float the face gets, gd12-15 (a)); else the RACE default
    ''' (L3, 0x141915F51..F9C): the TIND CLFM colour and the default preset's float. c = TINC/255 (L5).</item>
    ''' <item>The fold and the byte: <see cref="FoldSkinChannel"/> (L6-L9).</item>
    ''' <item>A race WITHOUT a TINP 6 layer (or without layers) gives <b>(128, 128, 128)</b>: the recompute's 0x80 (0x14190EF5D /
    ''' EF6C / EF7B; both sub-branches end there, 0x14190EEF5..EF55). Nothing only when the race does not resolve (no RACE record):
    ''' there is no data.</item>
    ''' </list>
    ''' The body and the face share the INPUTS (the same map, the same layer resolution, the same seed and stage: ParityGate
    ''' qnam-face compares them); the QNAM's ARITHMETIC is the CK's (its one engine writer), the face's is the FaceTint compose.
    ''' ParityGate qnam-ck judges this function against the vanilla corpus (3391/3391 NPC, the game's byte G1), the closed domain
    ''' ([qnam-ck-dominio]) and the races without the layer ([qnam-ck-sin-capa]).
    ''' <para><paramref name="offset"/> = the BODY's manual tone adjustment (the body editor): an app function with no engine writer.
    ''' It is applied AFTER (c, t) are in the CK's form: <c>offset.ApplyToRgb01</c> on c and <c>offset.ApplyToIntensity01</c> on t
    ''' (sum and clamp to [0,1], as before gd-12). Nothing / zero ⇒ the CK's inputs untouched. In a race without the layer
    ''' (decision gd12-07, an APP law, declared so): with no adjustment the CK's 128; with one, c = 128/255 per channel and
    ''' t = <c>ApplyToIntensity01(1.0)</c>, then the same fold and byte. Only the BODY/save call sites pass it (the save's derivation,
    ''' the body's preview); the FACE's compositor does not. The skee −2 sentinels no longer call this function: they read the QNAM the
    ''' save leaves (the bake, from the shadow) or the state (the preview), which carries the adjustment when the save recomputes.</para></summary>
    Public Function ResolveSkinToneQnam(pm As PluginManager, npc As NPC_Data, race As Canon.IRace,
                                        raceFid As UInteger, isFemale As Boolean,
                                        Optional offset As SkinToneQnamOffset = Nothing) As Nullable(Of System.Drawing.Color)
        If pm Is Nothing OrElse npc Is Nothing Then Return Nothing
        ' Sin record RACE no hay dato: Nothing (GetRaceLayersOrdered devuelve la lista vacía también en ese caso, así que se mira el
        ' record acá).
        Dim rr = pm.GetRecord(raceFid)
        If rr Is Nothing OrElse rr.Header.Signature <> "RACE" Then Return Nothing

        ' L4: the FIRST race layer with TINP 6 (0x14190ECB4).
        Dim layers = GetRaceLayersOrdered(pm, raceFid, isFemale)
        Dim skin As SseTintMask? = Nothing
        For Each layer In layers
            If layer.MaskType = 6 Then skin = layer : Exit For
        Next
        Dim q = QnamFoldInputs()
        Dim c As Single(), t As Single
        Dim authored As Double() = Nothing
        If Not skin.HasValue Then
            ' Raza sin capa tipo 6: el recálculo del CK SSE escribe 0x80 (0x14190EF5D / EF6C / EF7B).
            If offset Is Nothing OrElse offset.IsZero Then
                If Logger.Enabled Then
                    Dim nLayers = layers.Count
                    Logger.LogLazy(Function() $"[SSE-QNAM] raceFid=0x{raceFid:X8} female={isFemale} -> NO skin-tone layer (TINP 6) among {nLayers} race layers -> QNAM=(128,128,128) (CK SSE 0x14190EF5D)")
                End If
                Return System.Drawing.Color.FromArgb(255, 128, 128, 128)
            End If
            ' gd12-07: el ajuste sobre el neutro del CK, ley de la app (sin escritor en el motor).
            Dim r0 = 128.0 / 255.0, g0 = 128.0 / 255.0, b0 = 128.0 / 255.0
            offset.ApplyToRgb01(r0, g0, b0)
            c = New Single() {CSng(r0), CSng(g0), CSng(b0)}
            t = CSng(offset.ApplyToIntensity01(1.0))
        Else
            ' Tints AUTORADOS del NPC: el lector común de capas (BuildNpcAuthoredTintMap), el MISMO de la cara, con la t de L1-L2.
            ' Sólo hay lista cruda (npc.SseTintRaw), sin PluginRecord ⇒ se pasa como override; Nothing ⇒ mapa vacío.
            Dim npcMap = BuildNpcAuthoredTintMap(Nothing, CapasDeTinteSse(npc.Record))
            Dim cr As Double, cg As Double, cbb As Double
            If npcMap.TryGetValue(skin.Value.Index, authored) Then
                cr = authored(0) : cg = authored(1) : cbb = authored(2)
                t = CSng(authored(3))                      ' L1-L2: el Double viene de un float, la vuelta es exacta
            Else
                Dim dc = ResolveClfmColor(pm, skin.Value.DefaultClfm)   ' L3: color de la CLFM del TIND
                cr = dc(0) : cg = dc(1) : cbb = dc(2)
                t = CSng(skin.Value.DefaultValue)          ' L3: el float del preset por defecto (0 sin preset)
            End If
            ' Ajuste manual del CUERPO (ley de la app): DESPUÉS, sobre (c, t) ya en la forma del CK.
            If offset IsNot Nothing AndAlso Not offset.IsZero Then
                offset.ApplyToRgb01(cr, cg, cbb)
                t = CSng(offset.ApplyToIntensity01(CDbl(t)))
            End If
            c = New Single() {CSng(cr), CSng(cg), CSng(cbb)}   ' L5: CSng(b/255.0) = f32(b)/255f en 256/256
        End If

        Dim rB = FoldSkinChannel(c(0), t, q.SeedRgb(0), q.Conv)
        Dim gB = FoldSkinChannel(c(1), t, q.SeedRgb(1), q.Conv)
        Dim bB = FoldSkinChannel(c(2), t, q.SeedRgb(2), q.Conv)
        If Logger.Enabled Then
            Dim skIdx = If(skin.HasValue, skin.Value.Index, -1)
            Dim wasAuthored = (authored IsNot Nothing)
            Dim crL = c(0), cgL = c(1), cbL = c(2), tL = t, rBL = rB, gBL = gB, bBL = bB
            Logger.LogLazy(Function() $"[SSE-QNAM] raceFid=0x{raceFid:X8} female={isFemale} skinLayerIdx={skIdx} authored={wasAuthored} c=({crL:R},{cgL:R},{cbL:R}) t={tL:R} -> QNAM=({rBL},{gBL},{bBL})")
        End If
        Return System.Drawing.Color.FromArgb(255, rB, gB, bB)
    End Function

    ''' <summary>EL QNAM QUE CARGA SKYRIM SE para un NPC, el lector UNICO del QNAM del juego (gd-12 §10.2.2, §11d, §14.3). El juego
    ''' usa para un NPC el QNAM que cargo, no lo recalcula (solo el jugador se recalcula desde la capa):
    ''' <list type="bullet">
    ''' <item>por canal, el BYTE BAJO de <c>cvttss2si(f·255f)</c>, sin clamp (SkyrimSE 1.7.104 0x1403BD00E / D027 / D040, 255.0 en
    ''' 0x141B5BF6C; <c>mov byte [r12+0x246], al</c> en 0x1403BD01A): NaN o fuera de rango dan el indefinido, byte bajo 0
    ''' (<see cref="EngineX86.Cvttss2si"/>, la sede unica);</item>
    ''' <item>si el record no trae QNAM, queda el de la ULTIMA version anterior, en orden de carga, que lo trae: el cargador aplica
    ''' cada version sobre el formulario que ya existe sin reiniciarlo (0x1401C1ECC -> 0x1401B67A0 -> Load en 0x1401B67C1, sin
    ''' InitializeData ni ClearData), y Load solo escribe +0x246..0x248 en el caso QNAM;</item>
    ''' <item>si ninguna version lo trae, <b>(0,0,0)</b>: InitializeData 0x1403BBEB5 / 0x1403BBEBE.</item>
    ''' </list>
    ''' <para>Desde donde se recorre (§14.3): <paramref name="npc"/> es el NPC_Data que tiene el estado (la sombra, que conserva
    ''' <c>PluginName</c>, o un borrador). Si su record trae QNAM, ese. Si no y su <c>PluginName</c> esta cargado en
    ''' <paramref name="pm"/>, las versiones ANTERIORES a la posicion de ese plugin; si <c>PluginName</c> esta vacio o no esta
    ''' cargado (un borrador de la app, que carga ultimo), TODAS las versiones en disco de ese FormID. Las versiones salen de la
    ''' primitiva unica <see cref="PluginManager.VersionesEnOrdenDeCarga"/> sin filtro: el juego carga todo el orden de carga.</para>
    ''' <para>Devuelve siempre un color (el juego siempre tiene bytes), con <b>A = 255</b>: el QNAM de SSE no tiene alfa, y el
    ''' soft-light del cuerpo usa A/255 como opacidad (1). Fallout 4 conserva su lector (CanalDeColorNormalizado y su alfa): esto
    ''' es solo de Skyrim SE. Lo usan el estado (NpcStateFactory.CreateOwnTraitsState), la sombra del bake (skee −2) y el tono sin
    ''' recalculo de la vista previa; EstadoAbGate --qnam-preview lo juzga contra su propio lazo y OraculoX86.</para></summary>
    Public Function QnamCargadoPorElJuego(pm As PluginManager, npc As NPC_Data) As System.Drawing.Color
        If pm Is Nothing Then Throw New ArgumentNullException(NameOf(pm))
        If npc Is Nothing OrElse npc.Record Is Nothing Then Throw New ArgumentNullException(NameOf(npc))
        If npc.Record.TextureLightingRedPresente Then
            Return ColorDelQnamCargado(npc.Record.TextureLightingRed, npc.Record.TextureLightingGreen, npc.Record.TextureLightingBlue)
        End If
        Dim versiones = pm.VersionesEnOrdenDeCarga(npc.FormID, Nothing)
        ' El tope: la posicion del plugin del NPC en el orden de carga (cuentan sus versiones ANTERIORES); sin plugin, o con uno que
        ' no esta cargado, todas. Posiciones en pm.Plugins, el mismo orden que recorre la primitiva.
        Dim posiciones = pm.RunUnderRecordsReadLock(
            Function()
                Dim tope = -1
                If Not String.IsNullOrEmpty(npc.PluginName) Then
                    tope = pm.Plugins.FindIndex(Function(r) r IsNot Nothing AndAlso String.Equals(r.FileName, npc.PluginName, StringComparison.OrdinalIgnoreCase))
                End If
                Dim deCadaVersion = versiones.Select(Function(v) pm.Plugins.IndexOf(v.Lector)).ToArray()
                Return (Tope:=If(tope < 0, Integer.MaxValue, tope), DeCadaVersion:=deCadaVersion)
            End Function)
        For i = versiones.Count - 1 To 0 Step -1
            If posiciones.DeCadaVersion(i) >= posiciones.Tope Then Continue For
            Dim q = versiones(i).Record.GetSubrecord("QNAM")
            If q.HasValue AndAlso q.Value.Data IsNot Nothing AndAlso q.Value.Data.Length >= 12 Then
                Dim d = q.Value.Data
                Return ColorDelQnamCargado(BitConverter.ToSingle(d, 0), BitConverter.ToSingle(d, 4), BitConverter.ToSingle(d, 8))
            End If
        Next
        Return System.Drawing.Color.FromArgb(255, 0, 0, 0)   ' InitializeData 0x1403BBEB5 / 0x1403BBEBE
    End Function

    ''' <summary>G1 por canal (SkyrimSE 0x1403BD00E / D027 / D040 + 0x1403BD01A): el byte bajo de cvttss2si(f·255f), A = 255.</summary>
    Private Function ColorDelQnamCargado(r As Single, g As Single, b As Single) As System.Drawing.Color
        Dim canal = Function(f As Single) EngineX86.Cvttss2si(f * 255.0F) And &HFF
        Return System.Drawing.Color.FromArgb(255, canal(r), canal(g), canal(b))
    End Function

    ''' <summary>LAS ENTRADAS del pliegue del QNAM del cuerpo: la etapa, el TextureSet y el BlendOp con que se resuelve su
    ''' convencion, la convencion resuelta y el seed por canal.</summary>
    Friend Structure QnamFold
        Friend Stage As FaceTintConvention.FaceTintStage
        Friend IsTextureSet As Boolean
        Friend BlendOp As Integer
        Friend SeedRgb As Single()
        Friend Conv As FaceTintConvention.FaceTintConventionSet
    End Structure

    ''' <summary>LAS ENTRADAS del pliegue del QNAM, escritas UNA vez (las lee <see cref="ResolveSkinToneQnam"/> y ParityGate
    ''' qnam-face, que las compara contra las de la cara: la etapa <see cref="FaceComposeStage"/>, la capa de
    ''' <see cref="TintLayerInput"/> y el seed de <see cref="BuildSeedSpec"/>). El seed es el de la ley; sin seed constante
    ''' (la cara no compone: <see cref="BuildSeedSpec"/> devuelve textura sin textura) cae al default del campo,
    ''' <see cref="FaceTintConvention.SeedConstantValue"/>, que es de donde sale el 0,5.</summary>
    Friend Function QnamFoldInputs() As QnamFold
        Dim q As QnamFold
        q.Stage = FaceTintConvention.FaceTintStage.TintDiffuse
        q.IsTextureSet = False
        q.BlendOp = 0
        q.Conv = FaceTintConvention.ResolveConvention(q.Stage, FaceTintChannel.Diffuse, q.IsTextureSet, q.BlendOp)
        Dim qSeed = BuildSeedSpec()
        q.SeedRgb = New Single() {qSeed.R, qSeed.G, qSeed.B}
        If qSeed.Kind <> FaceTintCpuCompositor.FaceTintSeedKind.Constant Then
            ' Sin seed constante no hay un número plano del que partir (el facetint es tint-only): se usa el
            ' default del campo, que es de donde sale el 0,5.
            Dim k = FaceTintConvention.SeedConstantValue()
            q.SeedRgb = New Single() {k(0), k(1), k(2)}
        End If
        Return q
    End Function

    ''' <summary>True iff the RACE (for this gender) has a SKIN-TONE tint layer (TINP mask type == 6). The SSE
    ''' body-softlight guard uses this in place of FO4's slot-12 catalog check. SSE-only.</summary>
    Public Function RaceHasSkinToneLayer(pm As PluginManager, raceFid As UInteger, isFemale As Boolean) As Boolean
        If pm Is Nothing Then Return False
        Dim layers = GetRaceLayersOrdered(pm, raceFid, isFemale)
        If layers Is Nothing Then Return False
        For Each layer In layers
            If layer.MaskType = 6 Then Return True
        Next
        Return False
    End Function

    ''' <summary>LA CONVENCION DEL CK para el pliegue del QNAM: la forma que tiene L7 (CK SSE 0x14190ED90..EDFF: <c>q = c·t + (1 − max(0,t))·0,5</c>,
    ''' un Replace sobre el seed en espacio lineal). Son los campos que <see cref="FaceTintCpuCompositor.ComposePixel"/> LEE para una capa
    ''' (FaceTintCpuCompositor.ComposeOne, rama OverPrev): <c>Blend = Replace</c>, <c>Framework = OverPrev</c> (las otras ramas usan el
    ''' ancla <c>base</c> o el neutro del blend) y Linear en <c>WorkingSpace</c> (Replace NO lo cancela bit a bit: la fuente pasa por
    ''' <c>Cvt1(Cvt1(src, ss, ws), ws, cs)</c>, dos potencias), <c>CompositeSpace</c>, <c>SrcSpace</c> y <c>AccumSpace</c> (el acumulador).
    ''' <c>OutputSpace</c> no entra: ComposePixel pasa <c>accSpace:=AccumSpace</c> y ComposeOne usa <c>os</c> sólo si <c>accSpace &lt; 0</c>
    ''' (<c>asp = If(accSpace &lt; 0, os, accSpace)</c>), así que en este camino no se lee. Con estos campos el compose de una capa es el
    ''' lerp literal sobre el seed (lo que ParityGate qnam-face barría antes de gd-12). Escrita UNA vez: la usan
    ''' <see cref="FoldSkinChannel"/>, ParityGate qnam-face (la guarda de su segunda mitad) y qnam-ck (la configuración de fábrica).</summary>
    Friend Function EsConvencionDelCk(conv As FaceTintConvention.FaceTintConventionSet) As Boolean
        Return conv.Blend = FaceTintConvention.FaceTintBlend.Replace AndAlso
               conv.Framework = FaceTintConvention.FaceTintFramework.OverPrev AndAlso
               conv.WorkingSpace = FaceTintConvention.FaceTintWorkingSpace.Linear AndAlso
               conv.CompositeSpace = FaceTintConvention.FaceTintWorkingSpace.Linear AndAlso
               conv.SrcSpace = FaceTintConvention.FaceTintWorkingSpace.Linear AndAlso
               conv.AccumSpace = FaceTintConvention.FaceTintWorkingSpace.Linear
    End Function

    ''' <summary>Pliega la t del skin-tone en UN canal de color y devuelve el byte 0..255, como el recálculo del QNAM del CK
    ''' (CK SSE 1.7.99 0x14190EBC0; gd-12 §1):
    ''' <list type="bullet">
    ''' <item>con la convencion del CK SSE (<see cref="EsConvencionDelCk"/>): L6 <c>om = 1 − max(0, t)</c> (0x14190ED6E -> 0x14128A910,
    ''' 0x14190ED7B) y L7 <c>q = c·t + om·seed</c> como dos productos y una suma, en ese orden y sin FMA (0x14190ED90..EDA9 R,
    ''' EDB3..EDD4 G, EDDE..EDFF B). Con el seed de fabrica (0,5, el de <see cref="BuildSeedSpec"/>) esto ES L7; el seed sigue siendo
    ''' el de la cara (el diseño vigente: qnam-face compara las entradas);</item>
    ''' <item>con otra convencion (el usuario movio el bucket: el motor no tiene escritor con otra), la extension de la app:
    ''' <c>q = ComposePixel(seed, c, t, conv)</c>;</item>
    ''' <item>en los dos casos el byte del CK SSE: L8 <c>v = cvttss2si(q·255)</c> (0x14190EE09..EE2F / EE56..EE7C / EEA3..EEC9; en IEEE
    ''' <c>((q − 0)·1)·255 + 0</c> da los mismos bits que <c>q·255</c>) con la sede unica <see cref="EngineX86.Cvttss2si"/>, y L9 el
    ''' clamp ENTERO <c>min(max(v, 0), 255)</c> (0x14190EE37 -> 0x141021CA0, 0x14190EE43 -> 0x1410258FF). Sin clamp previo de q:
    ''' con L9 el byte queda igual para todo q, y el CK no lo tiene.</item>
    ''' </list>
    ''' ParityGate qnam-ck lo juzga contra el corpus vanilla (el byte que usa el juego, G1) y contra la transcripcion de L1-L10 en el
    ''' dominio cerrado.</summary>
    Private Function FoldSkinChannel(cNorm As Single, t As Single, seedChannel As Single,
                                     conv As FaceTintConvention.FaceTintConventionSet) As Integer
        Dim q As Single
        If EsConvencionDelCk(conv) Then
            Dim om As Single = 1.0F - If(0.0F > t, 0.0F, t)     ' L6
            Dim ct As Single = cNorm * t                         ' L7: mulss c·t
            Dim os As Single = om * seedChannel                  ' L7: mulss om·seed
            q = ct + os                                          ' L7: addss
        Else
            q = FaceTintCpuCompositor.ComposePixel(seedChannel, cNorm, t, conv)
        End If
#If DEBUG Then
        ' GATE (ParityGate qnam-ck, mutante propio): el paso a byte de antes de gd-12, clamp de q a [0,1] y redondeo half-even.
        If Fo4GBufferConstants.GateMutantOn("qnam-byte-round") Then
            Dim qc = If(q < 0.0F, 0.0F, If(q > 1.0F, 1.0F, q))
            Return CInt(MathF.Round(qc * 255.0F, MidpointRounding.ToEven))
        End If
#End If
        Dim v = EngineX86.Cvttss2si(q * 255.0F)                  ' L8
        Return Math.Min(Math.Max(v, 0), 255)                     ' L9
    End Function

    ''' <summary>Color de una CLFM (CNAM). EL FALLO NO PUEDE SER SILENCIOSO: BLANCO es un color perfectamente
    ''' valido, asi que devolverlo callado disfraza un fallo de RESOLUCION de resultado — con la capa SkinTone a
    ''' cobertura 1,0 eso pinta la cara ENTERA de blanco (es como el bug de remapeo de TIND, ver
    ''' <see cref="GetRaceLayersOrdered"/>, pudo sobrevivir sin una linea de log).
    ''' El VALOR del fallback NO se cambia: no esta RE-ado que hace el motor con una CLFM irresoluble, e inventar
    ''' otro color seria cambiar el bake sin fuente. Se LOGUEA con el FormID y la causa, una sola vez por FormID
    ''' (la cache evita el spam). `clfmFid = 0` NO se loguea: es "esta capa no declara color por defecto",
    ''' condicion normal del corpus (las capas de warpaint) y ademas siempre viene con cobertura 0 ⇒ inerte.</summary>
    Private Function ResolveClfmColor(pm As PluginManager, clfmFid As UInteger) As Double()
        If clfmFid = 0 Then Return New Double() {1.0, 1.0, 1.0}
        Dim cached As Double() = Nothing
        If _clfmCache.TryGetValue(clfmFid, cached) Then Return cached
        Dim col = New Double() {1.0, 1.0, 1.0}
        Dim rec = pm.GetRecord(clfmFid)
        Dim why As String = Nothing
        If rec Is Nothing Then
            why = "el record NO EXISTE (¿FormID sin remapear a los masters del plugin?)"
        ElseIf rec.Header.Signature <> "CLFM" Then
            why = $"el record es '{rec.Header.Signature}', no CLFM"
        Else
            Dim found = False
            For Each sr In rec.Subrecords
                If sr.Signature = "CNAM" AndAlso sr.Data.Length >= 3 Then
                    col = New Double() {sr.Data(0) / 255.0, sr.Data(1) / 255.0, sr.Data(2) / 255.0}
                    found = True
                    Exit For
                End If
            Next
            If Not found Then why = "la CLFM no trae CNAM"
        End If
        If why IsNot Nothing Then
            Dim fidLog = clfmFid, whyLog = why
            Logger.LogLazy(Function() $"[SSE-TINT] CLFM 0x{fidLog:X8} NO RESUELVE: {whyLog}. Se usa BLANCO (1,1,1) " &
                                      "como fallback SIN FUENTE — si esta capa tiene cobertura > 0 el resultado " &
                                      "esta MAL. Ver ResolveClfmColor.")
        End If
        _clfmCache(clfmFid) = col
        Return col
    End Function

    ' NO hay loop de capas propio de SSE: el recorrido, el acumulador AoS, el early-out de bloque, el
    ' prólogo/cola de alineación y la protección del alpha viven UNA sola vez, en
    ' `FaceTintCpuCompositor.ComposeChannelAccum`. `ComposeLinearRgba` es una fachada (builder → accum) y sus
    ' ejes de test están en ComposeVectorSelfTest / PhaseAVectorSelfTest.
    ' LIMITACIÓN DECLARADA, cobertura NaN: el compositor compartido gatea con `cov > 0` ⇒ con NaN SALTEA, igual
    ' que el GLSL (un guard `a <= 0` compondría). NO mueve bytes: la cobertura sale de máscaras de 8 bits ×
    ' TINV, y por ahí el NaN no es alcanzable.

    ''' <summary>Aplica el orden configurable SSE (<c>Setting_FaceTintSort_SSE.TintRules</c>, claves
    ''' <see cref="FaceTintSseTintSortKey"/>) sobre las capas del RACE que devuelve <see cref="GetRaceLayersOrdered"/>.
    ''' DEFAULT = <c>[Race_Order asc]</c> = IDENTIDAD ⇒ orden RaceMenu (posición en el RACE) ⇒ compose byte-idéntico.
    ''' El sort tiene tiebreak final por posición original (orden RACE), así claves iguales preservan RaceMenu. El
    ''' lerp NO es conmutativo ⇒ cualquier regla != default DESVÍA de RaceMenu (elección explícita del usuario).</summary>
    Public Function SortSseTintLayers(layers As List(Of SseTintMask), npcMap As Dictionary(Of Integer, Double())) As List(Of SseTintMask)
        If layers Is Nothing OrElse layers.Count <= 1 Then Return layers
        Dim cfg = Config_App.Current?.Setting_FaceTintSort_SSE
        Dim rules = If(cfg IsNot Nothing, cfg.TintRules, Nothing)
        Dim placement = If(cfg IsNot Nothing, cfg.SkinTonePlacement, CInt(FaceTintSkinTonePlacement.Positional))
        Dim hasRules = (rules IsNot Nothing AndAlso rules.Count > 0)
        ' Sin reglas Y con el placement en su default no hay nada que reordenar ⇒ lista tal cual (orden RACE).
        If Not hasRules AndAlso placement = CInt(FaceTintSkinTonePlacement.Positional) Then Return layers
        Dim items As New List(Of (Layer As SseTintMask, Pos As Integer))
        For i = 0 To layers.Count - 1 : items.Add((layers(i), i)) : Next
        If hasRules Then
            items.Sort(Function(a, b)
                           For Each r In rules
                               Dim c = SseTintKey(a.Layer, a.Pos, npcMap, r.Key).CompareTo(SseTintKey(b.Layer, b.Pos, npcMap, r.Key))
                               If r.Descending Then c = -c
                               If c <> 0 Then Return c
                           Next
                           Return a.Pos.CompareTo(b.Pos)   ' tiebreak estable = orden RACE (RaceMenu)
                       End Function)
        End If
        ' SkinTonePlacement — la MISMA ley que FO4 (FaceTintInputBuilder.OrderMergedLayers): GANA sobre las
        ' reglas y saca la capa de SKIN-TONE del orden para forzarla al frente (queda al fondo) o al final
        ' (queda encima). En SSE la capa de piel es la de TINP MaskType == 6 — no hay slot 12 —, la MISMA que
        ' identifica ResolveSkinToneQnam, así que la cara y el QNAM del cuerpo hablan de la misma capa.
        ' Default = Positional ⇒ byte-inerte mientras no se toque.
        If placement = CInt(FaceTintSkinTonePlacement.FirstOfAll) Then
            items = items.Where(Function(x) x.Layer.MaskType = 6).Concat(items.Where(Function(x) x.Layer.MaskType <> 6)).ToList()
        ElseIf placement = CInt(FaceTintSkinTonePlacement.LastOfAll) Then
            items = items.Where(Function(x) x.Layer.MaskType <> 6).Concat(items.Where(Function(x) x.Layer.MaskType = 6)).ToList()
        End If
        Return items.Select(Function(x) x.Layer).ToList()
    End Function

    Private Function SseTintKey(layer As SseTintMask, pos As Integer, npcMap As Dictionary(Of Integer, Double()), key As Integer) As Double
        Select Case CType(key, FaceTintSseTintSortKey)
            Case FaceTintSseTintSortKey.Tint_Index : Return layer.Index
            Case FaceTintSseTintSortKey.Mask_Type : Return layer.MaskType
            Case FaceTintSseTintSortKey.Authored : Return If(npcMap IsNot Nothing AndAlso npcMap.ContainsKey(layer.Index), 1.0, 0.0)
            Case FaceTintSseTintSortKey.Coverage
                Dim authored As Double() = Nothing
                If npcMap IsNot Nothing AndAlso npcMap.TryGetValue(layer.Index, authored) Then Return authored(3)
                Return layer.DefaultValue
            Case Else : Return pos   ' Race_Order (default) = posición en el RACE
        End Select
    End Function

    Public Function GetRaceLayersOrdered(pm As PluginManager, raceFid As UInteger, female As Boolean) As List(Of SseTintMask)
        Dim key = raceFid.ToString() & If(female, "F", "M")
        Dim cached As List(Of SseTintMask) = Nothing
        If _layersCache.TryGetValue(key, cached) Then Return cached
        Dim layers As New List(Of SseTintMask)
        Dim rr = pm.GetRecord(raceFid)
        If rr IsNot Nothing Then
            ' RACE tint layer: TINI, TINT, TINP, TIND(default preset formID), then a preset LIST of
            ' [TINC(CLFM formID), TINV(FLOAT 0-1), TIRS(idx)]×N. The default = the preset whose TINC==TIND;
            ' its TINV is the race-default coverage. (Gender: the head-data MNAM/FNAM markers precede the
            ' male/female TINI blocks — the earlier movement MNAM/FNAM are before any TINI so are harmless.)
            Dim inFemale = False, ci = -1, cp = "", ct = -1
            Dim cd As UInteger = 0
            ' preset list: [CLFM formID, TINV float, TIRS id] per preset (default value + TIAS→value lookup)
            Dim presets As New List(Of (Clfm As UInteger, Val As Double, Tirs As Integer))
            Dim lastClfm As UInteger = 0, lastVal As Double = 0
            Dim flush = Sub()
                            If female = inFemale AndAlso ci >= 0 AndAlso cp <> "" Then
                                ' default preset = the one whose CLFM == TIND; its TINV = default coverage (engine-
                                ' verified: CK SSE 0x10190AF/0x102039B find the TIND-matching preset; ColorAverage@0 = off).
                                Dim dval As Double = 0
                                For Each pr In presets
                                    If pr.Clfm = cd Then dval = pr.Val : Exit For
                                Next
                                ' Snapshot the layer's preset swatches (TIRS→CLFM/value) for the editor's dropdown. Same
                                ' list the default-value lookup above reads; copied so the shared 'presets' can be reused.
                                Dim presetSnap As New List(Of SseTintPreset)(presets.Count)
                                For Each pr In presets
                                    presetSnap.Add(New SseTintPreset With {.Tirs = pr.Tirs, .Clfm = pr.Clfm, .Value = pr.Val})
                                Next
                                layers.Add(New SseTintMask With {.Index = ci, .Path = cp, .MaskType = ct, .DefaultClfm = cd, .DefaultValue = dval, .Presets = presetSnap})
                            End If
                        End Sub
            For Each sr In rr.Subrecords
                Select Case sr.Signature
                    Case "MNAM" : flush() : inFemale = False : ci = -1 : cp = "" : ct = -1 : cd = 0 : presets.Clear()
                    Case "FNAM" : flush() : inFemale = True : ci = -1 : cp = "" : ct = -1 : cd = 0 : presets.Clear()
                    Case "TINI" : flush() : ci = BitConverter.ToUInt16(sr.Data, 0) : cp = "" : ct = -1 : cd = 0 : presets.Clear()
                    Case "TINT" : cp = sr.AsStringGeneral
                    Case "TINP" : ct = BitConverter.ToUInt16(sr.Data, 0)
                    ' ⛔ REMAPEO DE MASTERS OBLIGATORIO. El TIND y el TINC de la RACE son FormIDs, y el FormID
                    ' guardado usa el indice LOCAL de masters del plugin que lo escribio: leerlo con
                    ' BitConverter a secas devuelve un FormID de OTRO plugin.
                    ' Medido: una RACE con TIND local que es AUTO-REFERENCIA (indice local == cantidad de
                    ' masters) resolvia a un plugin ajeno, no existia, y ResolveClfmColor degradaba a BLANCO -
                    ' la unica capa con cobertura completa pintaba la cara entera de blanco.
                    ' ⛔ Ojo con la ambiguedad de TINC: a nivel RACE es un FormID de CLFM (esto), a nivel NPC son
                    ' 3 bytes RGB (BuildNpcAuthoredTintMap). Los del NPC NO se remapean, no son FormIDs.
                    Case "TIND" : If sr.Data.Length >= 4 Then cd = pm.ResolveReferencedFormID(rr.SourcePluginName, BitConverter.ToUInt32(sr.Data, 0))
                    Case "TINC" : If sr.Data.Length >= 4 Then lastClfm = pm.ResolveReferencedFormID(rr.SourcePluginName, BitConverter.ToUInt32(sr.Data, 0))  ' RACE preset: CLFM formID
                    Case "TINV" : If sr.Data.Length >= 4 Then lastVal = BitConverter.ToSingle(sr.Data, 0)   ' RACE TINV = FLOAT 0-1
                    Case "TIRS" : If sr.Data.Length >= 2 Then presets.Add((lastClfm, lastVal, BitConverter.ToUInt16(sr.Data, 0)))
                End Select
            Next
            flush()
        End If
        _layersCache(key) = layers
        Return layers
    End Function

    ''' <summary>LA normalizacion de una ruta de textura a clave del FilesDictionary, para TODO el SSE. Delega
    ''' en <see cref="FO4UnifiedMaterial_Class.CorrectTexturePath"/>, la MISMA que ya usaba el camino GPU.
    ''' <para>⛔ UNA sola ley de normalizacion para el MISMO path: con dos, una resuelve y la otra no, y eso se
    ''' manifiesta como "el overlay aparece en un camino y desaparece en el otro" - rompe la paridad CPU==GPU en
    ''' el ORIGEN, antes de componer un pixel. Caso concreto que solo fallaba en CPU: un path que ya trae el
    ''' prefijo <c>data\</c> daba <c>textures\data\textures\...</c>.</para></summary>
    Public Function NormalizeTextureKey(texPath As String) As String
        Return FO4UnifiedMaterial_Class.CorrectTexturePath(texPath)
    End Function

    ''' <summary>Decode a texture (FilesDictionary key) to linear RGBA[0,1] at exactly W×H (bilinear). Public
    ''' wrapper over <see cref="DecodeMask"/> so other SSE compositors (overlays into the per-NPC diffuse) reuse
    ''' the SAME decode+resize+cache path. Nothing when the file is missing/undecodable.</summary>
    Public Function DecodeTextureRgba(texPath As String, w As Integer, h As Integer) As Single()
        Return DecodeMask(texPath, w, h)
    End Function

    ''' <summary>Decode de un NORMAL MAP a RGBA[0,1] en exactamente W x H: el MISMO camino de decode + resize +
    ''' cache que <see cref="DecodeTextureRgba"/>, mas la reconstruccion del eje Z cuando la fuente trae 2
    ''' canales (BC5/R8G8).
    ''' <para>⛔ Por que no alcanza con el de color: <c>DecodeDds</c> empaqueta las fuentes de 2 canales como
    ''' B=0, A=1. Leido como color es inocuo; leido como VECTOR da z = -1, o sea la normal del tatuaje apuntando
    ''' hacia adentro y el lighting invertido en toda la zona cubierta. Y BC5 es justamente el formato estandar
    ''' de los normales tangent-space de SSE, que es lo que traen los face-paint de RaceMenu.</para>
    ''' <para>El cache usa un NAMESPACE PROPIO (sufijo |nrm): la misma ruta puede pedirse como color y como
    ''' normal, y servir una por la otra devolveria un buffer con el B equivocado.</para></summary>
    Public Function DecodeNormalRgba(texPath As String, w As Integer, h As Integer) As Single()
        Return DecodeMask(texPath, w, h, asNormalMap:=True)
    End Function

    ''' <summary>Decode a mask texture (FilesDictionary key) to linear RGBA[0,1] at exactly W×H (bilinear).
    ''' Cached at ANY size — la clave lleva el tamaño destino, así que no hay ningún tamaño hardcodeado. La
    ''' memoria la acotan DOS cosas: la VIDA del caché (per-NPC fuera del lote, ver
    ''' <see cref="ClearTextureCaches"/>) y, con lote activo, el techo que aplica
    ''' <c>FaceTintCpuCompositor.CachedUnitDecode</c>. Nothing when the file is missing/undecodable.</summary>
    ''' <param name="asNormalMap">True ⇒ la fuente se interpreta como VECTOR: si trae 2 canales se despeja el eje
    ''' Z tras el resample (ver <see cref="DecodeNormalRgba"/>). False (default) = se interpreta como COLOR.</param>
    Private Function DecodeMask(texPath As String, w As Integer, h As Integer,
                                Optional asNormalMap As Boolean = False) As Single()
        ' El cuerpo —clave, negativos, decode, atajo de identidad, resample bilineal y reconstruccion de Z— es
        ' FaceTintCpuCompositor.CachedUnitDecode: una sola implementacion, y su clave lleva el eje de POLITICA
        ' DE MIP. NO reimplementarlo aca sobre un cache de modulo propio.
        ' La NORMALIZACION del path se queda aca: es la misma que usa el camino GPU (ver NormalizeTextureKey),
        ' y lo que se comparte con el GL es el normalizador, NO la clave completa (agregarle WxH a la clave del
        ' cache GL fragmentaria VRAM: el GL guarda la textura con todos sus mips y elige nivel en el shader).
        Return FaceTintCpuCompositor.CachedUnitDecode(NormalizeTextureKey(texPath), w, h, asNormalMap)
    End Function

End Module

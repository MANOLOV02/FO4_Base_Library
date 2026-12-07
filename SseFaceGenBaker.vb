Option Strict On

Imports System.Runtime.CompilerServices
Imports System.Numerics

''' <summary>
''' SSE (Skyrim Special Edition) FaceGen BAKE — the single source of truth for producing the two vanilla
''' facegen artifacts the engine consumes, mirroring FO4's bake seam (FaceTintInputBuilder + FaceGenBuilder):
'''  (1) the FaceTint <c>_d.dds</c> (512² BC3, tint-only) — <see cref="BakeFaceTintDds"/>, and
'''  (2) the FaceGeom <c>.nif</c> head texture set (complexion FTST slots + facetint slot) — see the NIF bake.
'''
''' ENGINE-VERIFIED (re_sseck disasm of the CK SSE bake builder @0x1915DD0 + DXBC of the tint pixel shader):
'''  - The facetint _d is TINT-ONLY: base 0.5 + per-layer uniform lerp(acc, TINC, maskR×t), t = int8(TINV low byte)×0.01f (L1-L2,
'''    SseFaceTintComposer.TDeLaCapaDelCk), RACE order.
'''    It does NOT include the complexion — proven: FaceGeom NIF slot[6]=facetint, while the complexion (FTST
'''    TX00/01/03/04/07) is written to head slots [0,1,2,3,7] and combined at RENDER, not in the _d.
'''  - So the bake has TWO products (as FO4): the _d overlay AND the NIF whose head texture set references the
'''    NPC's FTST complexion in [0,1,2,3,7] plus the facetint in [6].
'''
''' SSE-ONLY. Callers gate on <c>Config_App.Current.Game = Config_App.Game_Enum.Skyrim</c>; the FO4 path stays
''' byte-identical. See 31-sse-facetint-spec / 22-morphs-sse-nam9-map.
''' </summary>
Public Module SseFaceGenBaker

    ''' <summary>Lanes de un Vector(Of Single) en ESTA maquina (8 con AVX2, 4 con SSE2). Tamano de bloque
    ''' de todos los loops vectoriales de este modulo.</summary>
    Private ReadOnly lanes As Integer = FastPow.LaneCount

    ' Exponente sRGB: vive partido en FastPow.InvG24. Se calcula en Double y RECIEN AHI se angosta;
    ' escribirlo 1.0F/2.4F daria OTRO float y por lo tanto otra imagen.

    ''' <summary>Bake the SSE FaceTint <c>_d.dds</c> for an NPC: compose the tint (engine-exact, tint-only) and
    ''' encode to 512² BC3 (DXT5) with mips — the exact format CK writes to
    ''' <c>FaceGenData\FaceTint\&lt;plugin&gt;\&lt;fid&gt;.dds</c>. Returns Nothing when the tint can't be
    ''' composed (race/QNAM unresolved). Pure — no file writes; the caller writes/uploads the bytes.</summary>
    ''' <param name="dxgiFormat">Formato de salida. -1 = BC3 (el del facetint vanilla). NO hardcodear en el caller:
    ''' pasar el elegido por el usuario (CharGen Options → Diffuse), para que TODOS los artefactos del bake salgan
    ''' con el mismo formato.</param>
    Public Function BakeFaceTintDds(pm As PluginManager, npcRec As PluginRecord, race As Canon.IRace,
                                    raceFormID As UInteger, isFemale As Boolean,
                                    Optional w As Integer = 512, Optional h As Integer = 512,
                                    Optional npcTintLayers As IReadOnlyList(Of Canon.NpcSSE_TintLayers) = Nothing,
                                    Optional tintTexOverride As Dictionary(Of Integer, String) = Nothing,
                                    Optional dxgiFormat As Integer = -1,
                                    Optional ByRef accOut As Single() = Nothing) As Byte()
        ' accOut devuelve el ACUMULADOR ya compuesto: el caller que ademas vuelca el TGA ("Generate TGA" de
        ' CharGen Options, que NO es un flag de debug) NO debe recomponer — eso compone el facetint de cada
        ' NPC de SSE dos veces.
        Dim acc = ComposeFacetintAcc(pm, npcRec, race, raceFormID, isFemale, w, h, npcTintLayers, tintTexOverride)
        accOut = acc
        If acc Is Nothing Then Return Nothing
        Return EncodeLinearRgbaToBc3(acc, w, h, dxgiFormat)
    End Function

    ''' <summary>El facetint es TINT-ONLY por construcción: NO lleva overlays ni skee-masks. Los overlays de
    ''' RaceMenu y las máscaras skee (MASKT) se componen sobre el DIFFUSE (en el fold, ver
    ''' <c>FaceGenBuilder.WriteSseFaceDiffuseWithOverlays</c>), no acá — porque el engine las aplica sobre el ALBEDO
    ''' ya tintado, y el albedo sólo existe después de plegar.</summary>
    Public Function ComposeFacetintAcc(pm As PluginManager, npcRec As PluginRecord, race As Canon.IRace,
                                       raceFormID As UInteger, isFemale As Boolean,
                                       Optional w As Integer = 512, Optional h As Integer = 512,
                                       Optional npcTintLayers As IReadOnlyList(Of Canon.NpcSSE_TintLayers) = Nothing,
                                       Optional tintTexOverride As Dictionary(Of Integer, String) = Nothing) As Single()
        Return SseFaceTintComposer.ComposeLinearRgba(pm, npcRec, race, raceFormID, isFemale, w, h, Nothing, npcTintLayers, tintTexOverride)
    End Function

    ''' <summary>Convert a linear RGBA accumulator ([0,1], length w*h*4) to BGRA bytes (opaque alpha) — the same
    ''' byte order <see cref="EncodeLinearRgbaToBc3"/> feeds the encoder, for a lossless TGA dump.</summary>
    Public Function LinearRgbaToBgra(acc As Single(), w As Integer, h As Integer) As Byte()
        If acc Is Nothing OrElse acc.Length < w * h * 4 Then Return Nothing
        Return RgbaFloatToBgraBytes(acc, w * h)
    End Function

    ''' <summary>RGBA float [0,1] → BGRA byte (alpha opaco). Fuente ÚNICA de
    ''' <see cref="LinearRgbaToBgra"/> y <see cref="EncodeLinearRgbaToBc3"/>. El cuerpo es puramente por píxel
    ''' con escrituras disjuntas ⇒ paralelizarlo es bit-idéntico (sólo cambia qué thread lo ejecuta).
    ''' <para>FIDELIDAD DEL NaN: el escalar hace <c>CByte(Max(0, Min(255, Round(v*255))))</c>, y con NaN eso
    ''' TIRA <c>OverflowException</c>. El camino vectorial NO puede "arreglarlo" devolviendo 0 en silencio —
    ''' sería degradar una condición anómala a un default. Por eso el bloque que contenga un NaN cae al escalar
    ''' y tira <c>OverflowException</c> igual que él.</para></summary>
    Private Function RgbaFloatToBgraBytes(acc As Single(), npix As Integer) As Byte()
        Dim bgra(npix * 4 - 1) As Byte
        Dim pixPerBlock = lanes \ 4                 ' LaneCount es multiplo de 4 => cubre pixeles ENTEROS
        System.Threading.Tasks.Parallel.ForEach(
            System.Collections.Concurrent.Partitioner.Create(0, npix),
            Sub(range)
                Dim i = range.Item1
                ' Ancho VARIABLE: el runtime elige 8 lanes (AVX2) o 4 (SSE2). Gatear por Accelerated256 dejaba
                ' el byte-pack de la cara ENTERA (hasta 4096²) 100 % escalar en una maquina SSE2.
                If FastPow.AcceleratedV AndAlso pixPerBlock >= 1 Then   ' guard simetrico con el pack de FO4
                    Dim tmp(lanes - 1) As Single
                    While i + pixPerBlock <= range.Item2
                        Dim e = i * 4
                        Dim v = New Vector(Of Single)(acc, e)
                        ' MISMO orden que el escalar: Round primero, DESPUES Min(255), DESPUES Max(0).
                        Dim s = Vector.Multiply(v, New Vector(Of Single)(255.0F))
                        Dim mg = New Vector(Of Single)(12582912.0F)             ' 1.5*2^23: round-half-to-even
                        Dim rr = Vector.Subtract(Vector.Add(s, mg), mg)
                        If Not Vector.EqualsAll(rr, rr) Then Exit While          ' hay NaN -> que lo tire el escalar
                        rr = Vector.Min(rr, New Vector(Of Single)(255.0F))
                        rr = Vector.Max(rr, Vector(Of Single).Zero)
                        rr.CopyTo(tmp, 0)
                        For p = 0 To pixPerBlock - 1
                            Dim o = e + p * 4, t = p * 4
                            bgra(o) = CByte(tmp(t + 2))          ' B
                            bgra(o + 1) = CByte(tmp(t + 1))      ' G
                            bgra(o + 2) = CByte(tmp(t))          ' R
                            bgra(o + 3) = 255                    ' A
                        Next
                        i += pixPerBlock
                    End While
                End If
                While i < range.Item2
                    bgra(i * 4) = ClampByte(acc(i * 4 + 2))       ' B
                    bgra(i * 4 + 1) = ClampByte(acc(i * 4 + 1))   ' G
                    bgra(i * 4 + 2) = ClampByte(acc(i * 4))       ' R
                    bgra(i * 4 + 3) = 255                          ' A
                    i += 1
                End While
            End Sub)
        Return bgra
    End Function

    ''' <summary>Encode a linear RGBA buffer ([0,1], length w*h*4) to DDS bytes with mips. Default format = BC3
    ''' (DXT5), el formato del facetint: BGRA byte order + BC3 = lo que escribe el CK (round-trip validado ≈ piso
    ''' del DXT5) y lo que trae el vanilla (medido: los 3.158 facetint del BSA son DXT5 512² 9 mips).
    ''' <paramref name="dxgiFormat"/> permite seguir el formato elegido por el usuario (CharGen Options → Diffuse)
    ''' en vez de hardcodear; -1 = BC3.</summary>
    Public Function EncodeLinearRgbaToBc3(acc As Single(), w As Integer, h As Integer,
                                          Optional dxgiFormat As Integer = -1) As Byte()
        Dim bgra = RgbaFloatToBgraBytes(acc, w * h)
        Dim fmt = If(dxgiFormat >= 0, dxgiFormat, DirectXTextureConversionHelper.DxgiFormatBc3Unorm)
        Return DirectXTextureConversionHelper.Bgra32BytesToDdsBytes(w, h, bgra, fmt, generateMipMaps:=True)
    End Function

    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Function ClampByte(v As Single) As Byte
        Return CByte(MathF.Max(0.0F, MathF.Min(255.0F, MathF.Round(v * 255.0F, MidpointRounding.ToEven))))
    End Function

    ' === LEY DEL ENGINE para el albedo facegen SSE (Shader_Class.vb, DXBC + RE SkyrimSE.exe, VERIFICADO) ===
    '     albedo = softlight(diffuse, TINT) * ((DETAIL + (1/255,0,1/255)) * 255/64)
    ' TINT   = texture-set slot 6 (facetint) -> material+0xA0 -> PS t3   (entra por SOFT-LIGHT)
    ' DETAIL = texture-set slot 3            -> material+0xA8 -> PS t4   (entra por el AMPLIFY de abajo)
    ' NO invertir los operandos: el x255/64 normaliza el DETAIL (neutro 64 -> 1.0 exacto), NO el facetint.
    ' Con el tint pasando por el amplify, un skin tone saturado aplasta R/B y el cuello sale mucho más
    ' saturado que el pecho (in-game matchean).
    ' Ver SetupMaterial 0x141548820 / rama facegen 0x141548A52 / OnLoadTextureSet 0x141526B00.
    ' ÚNICA fuente de la op para render Y bake (WYSIWYG): ambos pliegan igual por construcción.
    Public Const FgTintAmp As Single = 255.0F / 64.0F            ' = 3.984375
    Public Const FgTintOffR As Single = 1.0F / 255.0F
    Public Const FgTintOffG As Single = 0.0F
    Public Const FgTintOffB As Single = 1.0F / 255.0F

    ''' <summary>Default del engine para el slot 3 (DETAIL) cuando está VACÍO: <c>BSShader_DefFacegenDetail</c>,
    ''' textura UNIFORME <c>0x40</c> = 64/255 = 0.251. RE byte-level SkyrimSE.exe: la init de defaults
    ''' @0x14101D750 la crea con fill <c>0x40404040</c> y la guarda en manager+0x98 (singleton 0x33363A0 ⇒
    ''' 0x3336438 = el default que el material facegen mete en +0xA8 @0x141526CD0). = vanilla blankdetailmap.dds.
    ''' NO es la Bayer 8×8 media 0.1235: esa es <c>BSShader_DitheringNoise</c>, creada en la MISMA función
    ''' unas instrucciones antes — citar sólo la dirección de la función es ambiguo entre las dos.</summary>
    Public Const EngineDefaultDetail As Single = 64.0F / 255.0F

    ''' <summary>Default del engine para el slot 6 (TINT) cuando no hay facetint: <c>DefaultGreyMap</c>, uniforme
    ''' <c>0x80</c> = 128/255 = 0.50196. RE: misma init @0x14101D750 (fill <c>0x80808080</c>), manager+0x80 =
    ''' 0x3336420 = el default que el material facegen mete en +0xA0. Es (casi) la IDENTIDAD del soft-light:
    ''' con b = 0.5 EXACTO <c>a² + 2·a·0.5·(1−a) = a</c>, pero a 8 bits el valor representable es 128/255, y el
    ''' residuo queda acotado por <c>|softlight(a,128/255) − a| = 2·a·(1−a)·(1/510) ≤ 0.00098</c> (&lt; 1/4 de byte).
    ''' Se usa el valor BYTE-EXACTO, no 0.5: es lo que hace el motor, y es también lo único que sobrevive a un
    ''' DDS de 8 bits — así el neutro que escribe el bake, el que instala el preview y el default del engine son
    ''' EL MISMO número en los cuatro caminos.</summary>
    Public Const EngineDefaultTint As Single = 128.0F / 255.0F

    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Function FgOff(ch As Integer) As Single
        Return If(ch = 1, FgTintOffG, If(ch = 2, FgTintOffB, FgTintOffR))
    End Function

    ''' <summary>El multiplicador amplificado de UN canal (0=R,1=G,2=B) a partir del DETAIL crudo [0,1]:
    ''' <c>(v+off)·(255/64)</c>. Se aplica al DETAIL (slot 3 → t4), NO al facetint. El detail NEUTRAL
    ''' (multiplicador = 1) es (63,64,63)/255; el default del engine 0.251 da (1.015625, 1.0, 1.015625).</summary>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Public Function FgTintChannel(dChannel As Single, ch As Integer) As Single
        Return (dChannel + FgOff(ch)) * FgTintAmp
    End Function

    ''' <summary>DOMINIO LEGAL DEL AMPLIFY — la política para <c>amp ≤ 0</c>, escrita UNA vez acá y
    ''' replicada LITERAL en el GLSL.
    '''
    ''' <para><b>SIN PISO. El motor NO acota</b>: el desensamblado no tiene <c>_sat</c> en ningún paso de la
    ''' cadena, y el shader del preview tampoco. Un <c>max(amp, 0.25)</c> inventado hace que la cadena deje de
    ''' reproducir al motor justo donde el detail es oscuro.</para>
    '''
    ''' <para><b>La DIRECTA no acota</b>: multiplica por el amp real, sea el que sea.</para>
    ''' <para><b>La INVERSA, con <c>amp ≤ 0</c>, NO divide y devuelve el valor tal cual.</b> Justificación: con
    ''' <c>amp = 0</c> la directa multiplica por 0 y DESTRUYE la información — ninguna política la recupera,
    ''' así que la única definida y no explosiva es la identidad. Y es la misma en los dos lenguajes, a
    ''' diferencia de dividir por 0 (±Inf) o de <c>clamp(NaN)</c>, que en GLSL es implementation-defined.
    ''' <c>amp = 0</c> es ALCANZABLE exacto en el canal verde, porque su offset es 0.</para></summary>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Public Function FgAmpInverse(y As Single, dChannel As Single, ch As Integer) As Single
        Dim a = FgTintChannel(dChannel, ch)
        If a <= 0.0F Then Return y      ' dominio ilegal: la inversa NO divide (ver arriba)
        Return y / a
    End Function

    ''' <summary>Valor crudo del DETAIL que hace el amplify IDENTIDAD (multiplicador = 1) por canal — para dejar el
    ''' slot 3 no-op cuando la cadena ya se plegó en el diffuse. (v+off)·(255/64)=1 ⇒ v = 64/255 − off.
    ''' R,B=63/255; G=64/255.</summary>
    Public Function DetailNeutralChannel(ch As Integer) As Single
        Return 64.0F / 255.0F - FgOff(ch)
    End Function

    ' El bake NO neutraliza los slots 3 ni 6 del NIF: los deja con su contenido REAL y cancela la cadena del
    ' motor con PreCompensateEngineChain. DetailNeutralChannel queda porque documenta el valor de identidad
    ' del amplify y lo verifica el probe NpcSseRoundtripProbe.

    ''' <summary>LOS ESPACIOS DEL PLIEGUE, leidos de la convencion (bucket <c>Fold</c> de CharGen Options) y no
    ''' escritos en la ley. Cada campo dice en que espacio ESTA un buffer de la cadena; la ley convierte entre ellos
    ''' con la MISMA conversion del compositor (CPU <c>Cvt1</c>/<c>CvtV</c>, GLSL <c>cvt</c>), que con dos
    ''' espacios iguales devuelve la entrada tal cual.
    ''' <para>Con la ley de SSE (<see cref="FaceTintConvention.FaceTintConventionSettings.DefaultsFor"/>) los cuatro
    ''' coinciden y la cadena corre sobre los valores CRUDOS, que es lo que hace el motor: el loader de SSE no
    ''' promueve a sRGB (0x14101FED0; un DDS _SRGB de autor se respeta, 0x14101F616) y el PS facegen no tiene
    ''' constantes de gamma. Corpus medido: 336 DDS de cabeza/complexion (71 sueltos + 265 en BSA), CERO _SRGB.</para></summary>
    Public Structure FoldSpaces
        ''' <summary>Fold.SrcSpace: el espacio en que esta ALMACENADO el complexion (slot 0) — y por lo tanto el
        ''' del diffuse pre-compensado que lo reemplaza (la inversa devuelve a este espacio).</summary>
        Public Src As Integer
        ''' <summary>Fold.WorkingSpace: donde corren el soft-light y el amplify.</summary>
        Public Working As Integer
        ''' <summary>Fold.OutputSpace: el del albedo plegado — lo que se entrega a la etapa Overlay y lo que lee la
        ''' inversa.</summary>
        Public Output As Integer
        ''' <summary>El del facetint (slot 6) TAL COMO SE ALMACENA: el OutputSpace del canal Diffuse, que es donde
        ''' lo deja el compose del facetint (pase final del compositor) y lo que el bake escribe en su DDS.</summary>
        Public Tint As Integer
    End Structure

    ''' <summary>Los espacios del pliegue segun el config ACTIVO. Se resuelven UNA vez por llamada (fuera del loop
    ''' de pixeles), igual que el modelo de soft-light, y la directa y la inversa los toman del MISMO resolver.</summary>
    Public Function ResolveFoldSpaces() As FoldSpaces
        Dim c = FaceTintConvention.ResolveConvention(FaceTintConvention.FaceTintStage.Fold, FaceTintChannel.Diffuse,
                                                     isTextureSet:=False, blendOp:=0)
        Return New FoldSpaces With {.Src = CInt(c.SrcSpace), .Working = CInt(c.WorkingSpace), .Output = CInt(c.OutputSpace),
                                    .Tint = CInt(FaceTintConvention.OutputSpaceForChannel(FaceTintChannel.Diffuse))}
    End Function

    ''' <summary>Los espacios de la LEY DEL MOTOR: los del set por defecto de SSE, no literales. Los usan los golden
    ''' absolutos, que miden la ley del motor y no pueden moverse con lo que el usuario elija en el bucket Fold.</summary>
    Public Function EngineFoldSpaces() As FoldSpaces
        Dim d = FaceTintConvention.FaceTintConventionSettings.DefaultsFor(Config_App.Game_Enum.Skyrim)
        Return New FoldSpaces With {.Src = CInt(d.Fold.SrcSpace), .Working = CInt(d.Fold.WorkingSpace),
                                    .Output = CInt(d.Fold.OutputSpace), .Tint = CInt(d.Diffuse.OutputSpace)}
    End Function

    ''' <summary>El espacio en que la etapa Overlay (skee MASKT + Face [Ovl]) lee y deja su acumulador: el del
    ''' acumulador del canal Diffuse con la capacidad del espejo CPU de SSE — el MISMO valor que usa
    ''' <see cref="SseOverlayCompositor.ApplyOverlays"/> y el compositor GL.</summary>
    Public Function OverlayBaseSpace() As Integer
        Return CInt(FaceTintConvention.AccumSpaceForChannel(FaceTintChannel.Diffuse, SseFaceTintComposer.AccumSpaceCapability))
    End Function

    ''' <summary>Entrega el albedo plegado a la etapa Overlay: <c>Fold.OutputSpace</c> → espacio del acumulador de
    ''' capas (RGB; el alpha no se toca). Su par es <see cref="OverlayBaseToFolded"/>, que hace falta porque la
    ''' inversa lee en <c>Fold.OutputSpace</c>. El GPU hace el MISMO par (seed de la pipeline y un convert final).</summary>
    Public Sub FoldedToOverlayBase(acc As Single(), npix As Integer, sp As FoldSpaces)
        FaceTintCpuCompositor.ConvertSpaceRgbAosInPlace(acc, npix, sp.Output, OverlayBaseSpace())
    End Sub

    ''' <summary>Devuelve el resultado de la etapa Overlay al espacio del pliegue (<c>Fold.OutputSpace</c>), por el
    ''' MISMO camino que el GPU: el pipeline de capas cierra SIEMPRE con su pase final acumulador → OutputSpace del
    ''' canal (<see cref="FoldSpaces.Tint"/>), y de ahí se lleva a <c>Fold.OutputSpace</c>. Hacerlo en un salto
    ''' directo daría lo mismo en álgebra pero no en los clamps de las curvas cuando los espacios difieren.</summary>
    Public Sub OverlayBaseToFolded(acc As Single(), npix As Integer, sp As FoldSpaces)
        FaceTintCpuCompositor.ConvertSpaceRgbAosInPlace(acc, npix, OverlayBaseSpace(), sp.Tint)
        FaceTintCpuCompositor.ConvertSpaceRgbAosInPlace(acc, npix, sp.Tint, sp.Output)
    End Sub

    ''' <summary>Pliega la cadena de albedo facegen DENTRO del complexion (in place): reproduce la op del engine
    ''' <c>albedo = softlight(complexion, TINT) × ((DETAIL + off)·255/64)</c> en el espacio de trabajo del bucket
    ''' Fold, y deja el resultado en <c>Fold.OutputSpace</c>.
    ''' <para>El resultado de ESTA función es la BASE sobre la que van los overlays (sin teñir): ése es el
    ''' orden de RaceMenu y es lo que el preview muestra. Para que el juego muestre lo MISMO, el caller debe
    ''' después llamar a <see cref="PreCompensateEngineChain"/> — ver la nota ahí.</para>
    ''' <para>ESPACIOS (ver <see cref="FoldSpaces"/>): complexion en <c>Src</c>, facetint en <c>Tint</c>, la cuenta
    ''' en <c>Working</c>, la salida en <c>Output</c>. El detail (slot 3) entra CRUDO: el amplify es la ley del motor
    ''' sobre el valor muestreado (dato, no color). Antes el complexion se pasaba a lineal con una curva escrita
    ''' acá ("el engine opera en linear"): eso contradice al motor (ver <see cref="FoldSpaces"/>) y salteaba el
    ''' config.</para>
    ''' RGB; alpha intacto. Buffers [0,1] w*h*4, mismo tamaño.
    ''' RÉPLICA EXACTA del pase GPU del pliegue (<c>FaceTintCompositor.ApplySseFoldPass</c>, rama uFgTintFold del
    ''' shader) — si tocás una, tocá la otra: el sandbox de paridad mide esa paridad.</summary>
    ''' <param name="softLightModelOverride">-1 (default) = el modelo sale de la CONVENCIÓN
    ''' (<see cref="FoldSoftLightModel"/>). Un valor explícito la pisa. Existe para los GOLDEN ABSOLUTOS,
    ''' que miden la LEY DEL MOTOR y por lo tanto NO pueden depender de lo que el usuario elija en el bucket
    ''' Fold: con el modelo leído del config, mover ese bucket hace fallar <c>fold-golden</c> y ABORTA el
    ''' bake. Un golden que se mueve con una opción no es un golden.</param>
    ''' <param name="spacesOverride">Nothing (default) = los espacios del config (<see cref="ResolveFoldSpaces"/>).
    ''' Mismo motivo que el modelo: los golden pasan <see cref="EngineFoldSpaces"/>.</param>
    Public Sub FoldFacetintIntoDiffuse(complexionRgba As Single(), facetintRgba As Single(), npix As Integer,
                                       Optional detailRgba As Single() = Nothing,
                                       Optional softLightModelOverride As Integer = -1,
                                       Optional spacesOverride As FoldSpaces? = Nothing)
        If complexionRgba Is Nothing OrElse facetintRgba Is Nothing Then Return
        ' Engine EXACTO: albedo = softlight(complexion, facetint) × amplify(detail), en Fold.WorkingSpace.
        ' NO invertir los operandos (softlight con el detail y amplify sobre el facetint): el x255/64
        ' normaliza el DETAIL, no el tint. Ver el bloque de la ley arriba.
        ' Slot vacío ⇒ default del engine, NO identidad arbitraria:
        '   detail  vacío -> EngineDefaultDetail 0.251 -> amplify (1.015625, 1.0, 1.015625)
        '   facetint vacío -> EngineDefaultTint  0.5    -> softlight identidad
        ' (mods que borran el TX04 del TXST, ej. Enhanced Khajiit, caen en el primero).
        ' NO neutralizar los slots 3 y 6 del NIF: quedan con su contenido REAL y el caller cancela la cadena
        ' del motor con PreCompensateEngineChain. Neutralizarlos ROMPE el resultado (doble cancelación).
        ' PARALELO por rangos de píxeles: cada píxel lee/escribe SOLO sus propios índices (sin estado compartido,
        ' sin acumulación cruzada) ⇒ resultado BIT-IDÉNTICO al loop serial (sólo cambia qué thread lo ejecuta).
        ' El fold corre a la resolución NATIVA del complexion (4096² con COtR).
        ' EL MODELO DE SOFT-LIGHT Y LOS ESPACIOS, RESUELTOS UNA VEZ Y ACA (no por píxel): salen del bucket Fold
        ' de la convención; default = pegtop y espacios iguales = la ley del motor. Lo verifica `fold-golden`.
        Dim slModel As Integer = If(softLightModelOverride >= 0, softLightModelOverride, FoldSoftLightModel())
        Dim sp As FoldSpaces = If(spacesOverride.HasValue, spacesOverride.Value, ResolveFoldSpaces())
        System.Threading.Tasks.Parallel.ForEach(
            System.Collections.Concurrent.Partitioner.Create(0, npix),
            Sub(range)
                Dim lo = range.Item1 * 4, hi = range.Item2 * 4      ' indices de ELEMENTO, no de pixel
                Dim i = lo
        ' lanes LOCAL: `Vector(Of Single).Count` es constante para el JIT y deja plegar los limites
        ' del loop; leerlo del campo de modulo lo vuelve una carga de memoria y mata la optimizacion.
        Dim lanes = Vector(Of Single).Count

                ' LOS RANGOS DEL PARTITIONER NO VIENEN ALINEADOS. `lo` es multiplo de 4 (4 elementos por
                ' pixel) pero es multiplo de 8 solo si el pixel inicial es PAR, o sea la MITAD de las veces.
                ' Por eso hay PROLOGO escalar hasta alinear, cuerpo vectorial, y COLA escalar — las tres
                ' partes corriendo la MISMA ley, que es lo que hace que el resultado no dependa de donde
                ' cayo el corte de la particion.
                ' UN SOLO camino: el ancho lo elige el runtime (8 lanes con AVX2, 4 con SSE2).
                ' LOS CUATRO MODELOS VAN ACELERADOS. El cuerpo vectorial no tiene gate por modelo: el
                ' dispatch compartido (BlendDispatchV → SoftLightV) los cubre a todos, Illusions incluido
                ' (exponente variable por lane vía FastPow.PowVarV).
                If FastPow.AcceleratedV Then
                    While (i And (lanes - 1)) <> 0 AndAlso i < hi
                        FoldOne(complexionRgba, facetintRgba, detailRgba, i, slModel, sp)
                        i += 1
                    End While
                    i = FoldRangeV(complexionRgba, facetintRgba, detailRgba, i, hi, slModel, sp)
                End If

                ' COLA. Omitirla dejaba pixeles SIN PLEGAR y eso se midio: |byte delta| = 124.
                While i < hi
                    FoldOne(complexionRgba, facetintRgba, detailRgba, i, slModel, sp)
                    i += 1
                End While
            End Sub)
    End Sub

    ''' <summary>Modelo de soft-light del PLIEGUE (índice de <see cref="FaceTintConvention.FaceTintSoftLight"/>),
    ''' leído del bucket <c>Fold</c> de la convención. Default = pegtop = la ley del motor (DXBC).
    ''' <para>Se resuelve UNA vez por llamada, fuera del loop de píxeles: <c>ResolveConvention</c> lee el
    ''' config y no es gratis. Y va acá, no en <see cref="FoldOne"/>, para que el fold y su INVERSA
    ''' (<see cref="PreCompensateEngineChain"/>) no puedan resolver modelos distintos — si divergen, la cadena
    ''' del motor deja de cancelar y el render muestra algo que el juego no dibuja.</para></summary>
    Public Function FoldSoftLightModel() As Integer
        Return CInt(FaceTintConvention.ResolveConvention(FaceTintConvention.FaceTintStage.Fold,
                                                         FaceTintChannel.Diffuse,
                                                         isTextureSet:=False, blendOp:=0).SoftLight)
    End Function

    ''' <summary>El modelo del MOTOR (pegtop). Es el default del bucket Fold.</summary>
    Friend Const PEGTOP_MODEL As Integer = 3

    ''' <summary>El fold de UN elemento. Es la LEY ESCALAR, y la usan el prologo y la cola de cada rango;
    ''' el cuerpo vectorial de abajo es su espejo exacto. Una sola definicion ⇒ no puede haber deriva.</summary>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Sub FoldOne(comp As Single(), tint As Single(), detail As Single(), i As Integer, slModel As Integer,
                        sp As FoldSpaces)
        Dim ch = i And 3
        If ch = 3 Then Return                                        ' el alpha no se toca
        Dim cw = FaceTintCpuCompositor.Cvt1(comp(i), sp.Src, sp.Working)      ' slot 0 -> t0, al working space
        Dim tv = FaceTintCpuCompositor.Cvt1(tint(i), sp.Tint, sp.Working)     ' slot 6 -> t3, al working space
        Dim det = If(detail IsNot Nothing, detail(i), EngineDefaultDetail)   ' slot 3 -> t4
        ' EL DISPATCH COMPARTIDO, no una expresion propia. Es la MISMA cuenta —la forma del motor es la del
        ' modelo 3— pero escrita en UN solo lugar. Hereda ademas los Clamp01 de entrada del dispatch: inerte
        ' en la practica (complexion y tint vienen de bytes, o sea [0,1]), se DECLARA.
        ' El MODELO viene del bucket Fold (ver FoldSoftLightModel), NO es el literal 3. Su inversa analitica
        ' esta en FaceTintCpuCompositor.BlendSoftLightModelInverse y la verifica `softlight-inv`.
        Dim sl = FaceTintCpuCompositor.BlendChannel(3, slModel, cw, tv)    ' softlight(complexion, tint)
        ' SIN PISO: la DIRECTA multiplica por el amp REAL — el motor no acota. Ver FgAmpInverse.
        comp(i) = FaceTintCpuCompositor.Cvt1(sl * FgTintChannel(det, ch), sp.Working, sp.Output)
    End Sub

    ' ---------------------------------------------------------------------------------------------
    ' Cuerpo VECTORIAL del fold. Entra en un indice YA alineado y devuelve el primero que no proceso.
    '
    ' POR QUE EL AoS NO ESTORBA. El acumulador es intercalado (i*4+ch) y la intuicion dice "gather".
    ' No hace falta: la op es ELEMENTO A ELEMENTO POR CANAL, asi que 8 floats = 2 pixeles EXACTOS y el
    ' patron de canal se repite R,G,B,A,R,G,B,A. Tanto el offset por canal (FgOff difiere R/G/B) como la
    ' mascara "no tocar el alpha" son VECTORES CONSTANTES en ese layout. Cero gather, cero shuffle, y NO
    ' hace falta convertir el acumulador a SoA. Eso si: el enganche TIENE que estar alineado a 8 (V256) o
    ' a 4 (V128), o las constantes por canal quedarian corridas — de ahi el prologo del caller.
    ' Se usa FastPow.VBroadcastS(arr, idx) / CopyTo en vez de LoadUnsafe porque VB no tiene locals ByRef.
    ' ---------------------------------------------------------------------------------------------
    ''' <summary>Cuerpo vectorial del fold, de ANCHO VARIABLE: la ley se escribe UNA sola vez y el runtime
    ''' elige el ancho — NO volver a partirlo en un cuerpo V256 y otro V128.
    ''' <para>Los patrones por canal (offsets del engine, y la mascara 'no toques el alpha') son de PERIODO 4,
    ''' asi que se generan para el ancho de la maquina en vez de ser literales de 8 lanes.</para></summary>
    Private Function FoldRangeV(comp As Single(), tint As Single(), detail As Single(),
                                lo As Integer, hi As Integer, slModel As Integer, sp As FoldSpaces) As Integer
        Dim i = lo
        ' lanes LOCAL: `Vector(Of Single).Count` es constante para el JIT y deja plegar los limites
        ' del loop; leerlo del campo de modulo lo vuelve una carga de memoria y mata la optimizacion.
        Dim lanes = Vector(Of Single).Count
        Dim offV = FastPow.VPerChannel(FgTintOffR, FgTintOffG, FgTintOffB, 0.0F)
        Dim rgbMask = FastPow.VPerChannelMask(-1, -1, -1, 0)
        Dim ampV = New Vector(Of Single)(FgTintAmp)
        Dim oneV = New Vector(Of Single)(1.0F)
        Dim twoV = New Vector(Of Single)(2.0F)
        Dim defDet = New Vector(Of Single)(EngineDefaultDetail)
        While i + lanes <= hi
            Dim c = New Vector(Of Single)(comp, i)
            Dim cw = FaceTintCpuCompositor.CvtV(c, sp.Src, sp.Working)
            Dim t = FaceTintCpuCompositor.CvtV(New Vector(Of Single)(tint, i), sp.Tint, sp.Working)
            Dim d = If(detail Is Nothing, defDet, New Vector(Of Single)(detail, i))
            ' El MISMO dispatch que el escalar, en su espejo vectorial. Ver FoldOne.
            Dim sl = FaceTintCpuCompositor.BlendDispatchV(3, slModel, cw, t)
            ' FgTintChannel(d, ch) = (d + FgOff(ch)) * FgTintAmp. SIN piso: espejo exacto de FoldOne.
            Dim amp = Vector.Multiply(Vector.Add(d, offV), ampV)
            Dim res = FaceTintCpuCompositor.CvtV(Vector.Multiply(sl, amp), sp.Working, sp.Output)
            Vector.ConditionalSelect(rgbMask, res, c).CopyTo(comp, i)
            i += lanes
        End While
        Return i
    End Function




    ''' <summary>PRE-COMPENSACIÓN de la cadena del motor. Lee el buffer (in place) en <c>Fold.OutputSpace</c>,
    ''' invierte <c>amplify(detail)</c> y el soft-light del facetint en <c>Fold.WorkingSpace</c> y lo devuelve en
    ''' <c>Fold.SrcSpace</c> (el espacio del complexion al que reemplaza), para que cuando el motor lo multiplique por ESE MISMO amplify desde el
    ''' slot 3 el resultado sea EXACTAMENTE el buffer que entró — o sea, lo que muestra el preview.
    '''
    ''' <para><b>Por qué hace falta.</b> El fold deja en el slot 0 la base ya amplificada CON los overlays encima
    ''' (orden RaceMenu: el overlay NO lleva tint ni detail). NEUTRALIZAR el slot 3 del NIF NO alcanza: la nota de
    ''' RE del repo (<c>50-facetint-leyes-y-compositor</c>) registra que <c>RegenerateHead 0x140433120</c> empuja
    ''' <c>_sk</c>/detail al material (<c>+0xB0</c>/<c>+0xA8</c>) desde el TXST RESUELTO al attachear la cabeza ⇒ el
    ''' neutro del NIF se descarta y el amplify se aplica DOS VECES. Con el detail medido de un NPC real
    ''' (0,256/0,241/0,245) el amplify es (1,036, 0,960, 0,992); al cuadrado (1,073, 0,922, 0,984) ⇒ ~2% más oscuro
    ''' en luminancia, verde −8% — y el PREVIEW se ve bien igual, porque respeta su propio neutro.</para>
    '''
    ''' <para><b>Por qué pre-compensar y no dejar de plegar el detail.</b> Sacar el amplify del fold arregla la
    ''' base pero se lo aplica AL OVERLAY, que en RaceMenu va limpio. Pre-compensar preserva el orden exacto: el
    ''' motor calcula <c>((base×amp) ⊕ overlay)/amp × amp</c> = el buffer original, overlay intacto.</para>
    '''
    ''' <para><b>Robusto ante la incógnita del motor.</b> El slot 3 queda con el detail REAL. Si el motor lo
    ''' reinstala, reinstala EL MISMO archivo; si lo respeta, es el mismo también. En los dos casos multiplica por
    ''' el amplify que acá dividimos ⇒ no depende de que un neutro sobreviva, y no hace falta un
    ''' <c>facedetailneutral.dds</c> COMPARTIDO por plugin entre NPCs/ESPs.</para>
    '''
    ''' <para><paramref name="detailRgba"/> DEBE ser el MISMO buffer que recibió
    ''' <see cref="FoldFacetintIntoDiffuse"/>, al mismo tamaño. <c>Nothing</c> NO es no-op: se usa el default del
    ''' engine (0,251), el mismo que usó la directa — ver la nota de <see cref="PreCompOne"/>.
    ''' El divisor NO se acota (<see cref="FgAmpInverse"/>: con <c>amp ≤ 0</c> no divide) y el resultado se satura
    ''' a 1: donde <c>amp &lt; 1</c> la división sube el valor y un LDR de 8 bits no tiene cabecera.</para></summary>
    Public Sub PreCompensateEngineChain(buffer As Single(), facetintRgba As Single(), detailRgba As Single(),
                                        npix As Integer)
        If buffer Is Nothing Then Return
        ' MISMO modelo que la DIRECTA, resuelto por la MISMA función y una sola vez: si el fold y su inversa
        ' resolvieran modelos distintos, la cadena del motor no cancelaría y el render mostraría algo que el
        ' juego no dibuja. Ver FoldSoftLightModel.
        Dim slModel As Integer = FoldSoftLightModel()
        Dim sp As FoldSpaces = ResolveFoldSpaces()
        System.Threading.Tasks.Parallel.ForEach(
            System.Collections.Concurrent.Partitioner.Create(0, npix),
            Sub(range)
                Dim lo = range.Item1 * 4, hi = range.Item2 * 4      ' indices de ELEMENTO, no de pixel
                Dim i = lo
        ' lanes LOCAL: `Vector(Of Single).Count` es constante para el JIT y deja plegar los limites
        ' del loop; leerlo del campo de modulo lo vuelve una carga de memoria y mata la optimizacion.
        Dim lanes = Vector(Of Single).Count
                ' Prologo / cuerpo vectorial / cola — misma estructura y mismo motivo que el fold: los
                ' rangos del Partitioner no vienen alineados y las tres partes corren la MISMA ley.
                ' LOS CUATRO MODELOS ACELERADOS, igual que la directa: BlendSoftLightModelInverseV cubre
                ' pegtop, GIMP, Illusions y la cúbica de W3C (Cardano con FastPow.CbrtV).
                If FastPow.AcceleratedV Then
                    While (i And (lanes - 1)) <> 0 AndAlso i < hi
                        PreCompOne(buffer, facetintRgba, detailRgba, i, slModel, sp)
                        i += 1
                    End While
                    i = PreCompRangeV(buffer, facetintRgba, detailRgba, i, hi, slModel, sp)
                End If
                While i < hi
                    PreCompOne(buffer, facetintRgba, detailRgba, i, slModel, sp)
                    i += 1
                End While
            End Sub)
    End Sub

    ''' <summary>La pre-compensacion de UN elemento: la LEY ESCALAR, usada por el prologo y la cola. El
    ''' cuerpo vectorial es su espejo exacto.</summary>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Sub PreCompOne(buf As Single(), tint As Single(), detail As Single(), i As Integer, slModel As Integer,
                           sp As FoldSpaces)
        Dim ch = i And 3
        If ch = 3 Then Return                                        ' el alpha no se toca
        Dim y = FaceTintCpuCompositor.Cvt1(buf(i), sp.Output, sp.Working)

        ' 1) invertir el AMPLIFY del detail (slot 3): y /= amp
        ' DETAIL AUSENTE ⇒ el default del MOTOR, NO "no dividir": con el slot 3 vacio el motor usa
        ' EngineDefaultDetail (0,251 ⇒ amp = 1,015625/1,0/1,015625, que NO es 1), asi que saltear la division
        ' aplica el amplify DOS veces en esos NPC. La inversa usa el MISMO default que la directa (FoldOne)
        ' y que el GLSL ⇒ la cadena cancela.
        Dim det = If(detail IsNot Nothing, detail(i), EngineDefaultDetail)
        y = FgAmpInverse(y, det, ch)

        ' 2) invertir el SOFT-LIGHT del facetint (slot 6) — POR MODELO, con la inversa ANALITICA compartida.
        ' FUENTE UNICA: FaceTintCpuCompositor.BlendSoftLightModelInverse, con la derivacion cerrada de los
        ' cuatro modelos y su gate (`softlight-inv`, que exige Inv(Fwd(d,s),s) = d a menos de 1 byte). NO
        ' reescribirla a mano: una copia de la de pegtop deja de cancelar apenas el bucket Fold elija otro.
        If tint IsNot Nothing Then
            Dim b = FaceTintCpuCompositor.Cvt1(tint(i), sp.Tint, sp.Working)   ' el MISMO tint que vio la directa
            y = FaceTintCpuCompositor.BlendSoftLightModelInverse(slModel, y, b)
        End If

        If Single.IsNaN(y) Then y = 0.0F
        If y < 0.0F Then y = 0.0F
        If y > 1.0F Then y = 1.0F
        buf(i) = FaceTintCpuCompositor.Cvt1(y, sp.Working, sp.Src)
    End Sub

    ' Cuerpo vectorial de la pre-compensacion. Las dos ramas condicionales del escalar se vuelven SELECTS:
    '   · `If Abs(k) > 1e-6` -> se calcula la inversa en TODOS los lanes y se elige. En los lanes con k~0 la
    '     division puede dar +-Inf o NaN, pero ese lane se DESCARTA (y .NET no lanza excepciones de FP).
    '   · `If disc < 0 OrElse IsNaN(disc) Then disc = 0` -> `Select(disc >= 0, disc, 0)`: para NaN la
    '     comparacion es falsa, con lo que cae en 0 igual que el escalar. Es equivalencia exacta, no
    '     aproximada — por eso el test de paridad exige 0 diferencias contra la cola escalar.
    Private Function PreCompRangeV(buf As Single(), tint As Single(), detail As Single(),
                                      lo As Integer, hi As Integer, slModel As Integer, sp As FoldSpaces) As Integer
        Dim i = lo
        ' lanes LOCAL: `Vector(Of Single).Count` es constante para el JIT y deja plegar los limites
        ' del loop; leerlo del campo de modulo lo vuelve una carga de memoria y mata la optimizacion.
        Dim lanes = Vector(Of Single).Count
        Dim offV = FastPow.VPerChannel(FgTintOffR, FgTintOffG, FgTintOffB, 0.0F)
        Dim rgbMask = FastPow.VPerChannelMask(-1, -1, -1, 0)
        Dim ampV = FastPow.VBroadcastS(FgTintAmp)
        Dim defDetV = FastPow.VBroadcastS(EngineDefaultDetail)
        Dim zero = Vector(Of Single).Zero
        Dim one = FastPow.VBroadcastS(1.0F)
        Dim two = FastPow.VBroadcastS(2.0F)
        Dim eps = FastPow.VBroadcastS(0.000001F)
        While i + lanes <= hi
            Dim orig = FastPow.VBroadcastS(buf, i)
            Dim y = FaceTintCpuCompositor.CvtV(orig, sp.Output, sp.Working)

            ' Espejo EXACTO de FgAmpInverse: default del motor cuando falta el detail y, con amp <= 0, NO se
            ' divide — se deja el valor. El select replica ese `If`.
            Dim dv = If(detail Is Nothing, defDetV, FastPow.VBroadcastS(detail, i))
            Dim amp = Vector.Multiply(Vector.Add(dv, offV), ampV)
            y = Vector.ConditionalSelect(Vector.GreaterThan(amp, zero), Vector.Divide(y, amp), y)

            ' La inversa POR MODELO, espejo exacto de PreCompOne: las dos leen la única definición.
            If tint IsNot Nothing Then
                Dim b = FaceTintCpuCompositor.CvtV(FastPow.VBroadcastS(tint, i), sp.Tint, sp.Working)
                y = FaceTintCpuCompositor.BlendSoftLightModelInverseV(slModel, y, b)
            End If

            y = Vector.ConditionalSelect(Vector.Equals(Of Single)(y, y), y, zero)      ' NaN -> 0
            y = Vector.Min(Vector.Max(y, zero), one)
            Vector.ConditionalSelect(rgbMask, FaceTintCpuCompositor.CvtV(y, sp.Working, sp.Src), orig).CopyTo(buf, i)
            i += lanes
        End While
        Return i
    End Function


    ''' <summary>sRGB→linear por canal (curva estándar IEC 61966-2-1), envoltorio de la curva COMPARTIDA del
    ''' compositor. La ley del pliegue ya NO la llama: convierte con <c>Cvt1</c>/<c>CvtV</c> entre los espacios del
    ''' bucket Fold (<see cref="FoldSpaces"/>). La mide <c>FaceTintCpuCompositor.SrgbCurveShapeReport</c>.</summary>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Public Function Srgb2Lin(c As Single) As Single
        Return FaceTintCpuCompositor.SrgbToLinShared(c)
    End Function

    ''' <summary>linear→sRGB por canal (curva estándar), clamp [0,1]. Ver la nota de <see cref="Srgb2Lin"/>.</summary>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Public Function Lin2Srgb(c As Single) As Single
        Return FaceTintCpuCompositor.LinToSrgbShared(c)
    End Function

    ' =================================================================================================
    ' GOLDEN VECTORS del fold — la salida ABSOLUTA, congelada.
    '
    ' POR QUE HACIA FALTA: todos los tests del fold que ya existian son RELATIVOS (escalar-vs-vector,
    ' fold-vs-inversa). Un cambio de ley que entre en las DOS ramas los deja verdes a los dos. Estos
    ' vectores fijan el numero, no la coincidencia entre dos copias del mismo numero.
    '
    ' NO hace early-return sin SIMD: ejercita la ley ESCALAR, que corre en toda maquina. Los siete tests
    ' de espejo vectorial si salen vacios sin SIMD, y por eso el gate reporta cobertura POR EJE.
    '
    ' El buffer es de 37 pixeles (impar y no multiplo del ancho) para que el MISMO caso pase por prologo
    ' escalar, cuerpo vectorial y cola escalar, y las tres partes tengan que dar lo mismo.
    ' =================================================================================================

    ''' <summary>Las ternas (complexion, tint, detail) del golden. Incluye las esquinas: amp=0 exacto (sólo
    ''' alcanzable en VERDE, cuyo offset es 0), los dos lados de amp≈0,25, tint 0 y 1, complexion 0 y 1, el codo
    ''' de la curva sRGB, los defaults del engine, y un caso con amp alto que deja el albedo por encima de 1 (el
    ''' motor no satura la cadena: sin _sat en el PS).</summary>
    Public ReadOnly FoldGoldenCases As (Comp As Single, Tint As Single, Detail As Single)() = {
        (0.5F, EngineDefaultTint, EngineDefaultDetail),   ' el caso neutro del engine
        (0.0F, 0.0F, 0.0F),                               ' amp=0 exacto en VERDE
        (1.0F, 1.0F, 1.0F),
        (0.5F, 0.0F, EngineDefaultDetail),                ' tint=0
        (0.5F, 1.0F, EngineDefaultDetail),                ' tint=1
        (0.5F, 0.5F, 0.0F),                               ' amp=0 en verde, con complexion medio
        (0.5F, 0.5F, 0.06F),                              ' amp = 0,2391 — el par de borde alrededor de 0,25
        (0.5F, 0.5F, 0.07F),                              ' amp = 0,2789
        (0.04045F, 0.5F, EngineDefaultDetail),            ' codo de la curva sRGB
        (0.25F, 0.75F, 0.5F),                             ' interior generico
        (0.9F, 0.1F, 0.9F)                                ' albedo > 1: la directa no acota
    }

    ''' <summary>Salida congelada, como PATRONES DE BITS de Single (no decimales: un literal decimal no
    ''' round-trippea garantizado y el test se volveria aproximado justo donde tiene que ser exacto).
    ''' Una fila por caso, tres columnas = canales R, G, B.</summary>
    ''' <remarks>`Friend` y no `Private` para que el gate de BUILD `fold-golden` (Tools/ParityGate) pueda
    ''' contrastar contra estos literales. No amplía la API distribuida. Se re-congelan con
    ''' <see cref="FoldGoldenDump"/> cuando un cambio de ley los mueve A PROPÓSITO.</remarks>
    Friend ReadOnly FoldGoldenBits As Integer(,) = {
        {&H3F024141I, &H3F004040I, &H3F024141I},   ' 0,5088082 0,5009804 0,5088082 — softlight(0,5, 128/255) x amp(0,251)
        {&H00000000I, &H00000000I, &H00000000I},   ' 0 0 0  — comp=0 anula el amplify
        {&H40800000I, &H407F0000I, &H40800000I},   ' 4 3,984375 4 — amp(1) sin techo: la directa no acota
        {&H3E820000I, &H3E800000I, &H3E820000I},   ' 0,25390625 0,25 0,25390625 — tint=0: 0,25 x amp
        {&H3F430000I, &H3F400000I, &H3F430000I},   ' 0,76171875 0,75 0,76171875 — tint=1: 0,75 x amp
        {&H3C000000I, &H00000000I, &H3C000000I},   ' det=0: amp=0 EXACTO en verde ⇒ 0. R/B con amp=1/64. SIN piso
        {&H3E026667I, &H3DF4CCCCI, &H3E026667I},   ' det=0,06: amp real (0,2547 / 0,2391)
        {&H3E16CCCDI, &H3E0ECCCDI, &H3E16CCCDI},   ' det=0,07: amp real (0,2945 / 0,2789)
        {&H3D2845A2I, &H3D25AEE6I, &H3D2845A2I},   ' 0,041082032 0,04045 0,041082032
        {&H3F30B000I, &H3F2F5000I, &H3F30B000I},   ' 0,69018555 0,68481445 0,69018555 — 0,34375 x amp(0,5)
        {&H403EDA9FI, &H403E06A7I, &H403EDA9FI}    ' 2,9820936 2,969156 2,9820936 — albedo > 1, sin _sat
    }

    ''' <summary>GATE del espejo escalar-vs-vectorial del fold Y del unfold PARA LOS CUATRO MODELOS de
    ''' soft-light. El self-test `baker` sólo cubre el modelo que diga el config (en la práctica, el default
    ''' pegtop), así que los otros tres espejos vectoriales quedarían SIN GATE — y una divergencia ahí no se
    ''' ve: sale una cara levemente distinta, no un fallo.
    ''' <para>Compara <c>FoldRangeV</c> vs <c>FoldOne</c> y <c>PreCompRangeV</c> vs <c>PreCompOne</c> BIT A BIT.
    ''' Sin SIMD devuelve "" (no hay espejo que comparar; el gate lo reporta por eje).</para>
    ''' <para>El buffer es múltiplo exacto de <c>lanes</c> a propósito: acá se mide el CUERPO vectorial contra
    ''' la ley escalar, no el prólogo/cola (eso ya lo cubre `baker` con tamaños impares).</para></summary>
    Public Function FoldSoftLightModelsVectorSelfTest() As String
        If Not FastPow.AcceleratedV Then Return ""
        Dim lanes = Vector(Of Single).Count
        Dim n = lanes * 8 * 4
        Dim comp(n - 1) As Single, tint(n - 1) As Single, det(n - 1) As Single
        ' Relleno DETERMINISTA y con periodos coprimos entre sí y con 4 (el ancho del píxel), para que cada
        ' canal vea combinaciones distintas y se crucen las ramas de los cuatro modelos (s por encima y por
        ' debajo de 0,5, d por encima y por debajo de 0,25).
        For i = 0 To n - 1
            comp(i) = CSng((i * 7 Mod 251) / 250.0)
            tint(i) = CSng((i * 13 Mod 257) / 256.0)
            det(i) = CSng((i * 5 Mod 241) / 240.0)
        Next
        ' Los ESPACIOS tambien se barren: la ley del motor (todos iguales ⇒ las conversiones cortocircuitan) y dos
        ' juegos con conversiones reales, para que el espejo vectorial de CvtV quede bajo gate en las cuatro
        ' posiciones donde la cadena convierte (complexion, tint, salida de la directa, salida de la inversa).
        ' Son VECTORES DE PRUEBA, no ley: lo que se exige es escalar == vectorial bit a bit.
        Dim spaceSets = New FoldSpaces() {
            EngineFoldSpaces(),
            New FoldSpaces With {.Src = 1, .Working = 0, .Output = 1, .Tint = 0},
            New FoldSpaces With {.Src = 2, .Working = 0, .Output = 1, .Tint = 2}}
        For Each sp In spaceSets
        For model = 0 To 3
            Dim fv(n - 1) As Single, fs(n - 1) As Single
            Array.Copy(comp, fv, n) : Array.Copy(comp, fs, n)
            FoldRangeV(fv, tint, det, 0, n, model, sp)
            For i = 0 To n - 1
                FoldOne(fs, tint, det, i, model, sp)
            Next
            For i = 0 To n - 1
                If BitConverter.SingleToInt32Bits(fv(i)) <> BitConverter.SingleToInt32Bits(fs(i)) Then
                    Return $"Fold model={model} spaces=({sp.Src},{sp.Working},{sp.Output},{sp.Tint}) vector MISMATCH i={i} " &
                           $"escalar=0x{BitConverter.SingleToInt32Bits(fs(i)):X8} vector=0x{BitConverter.SingleToInt32Bits(fv(i)):X8}"
                End If
            Next

            Dim uv(n - 1) As Single, us(n - 1) As Single
            Array.Copy(comp, uv, n) : Array.Copy(comp, us, n)
            PreCompRangeV(uv, tint, det, 0, n, model, sp)
            For i = 0 To n - 1
                PreCompOne(us, tint, det, i, model, sp)
            Next
            For i = 0 To n - 1
                If BitConverter.SingleToInt32Bits(uv(i)) <> BitConverter.SingleToInt32Bits(us(i)) Then
                    Return $"Unfold model={model} spaces=({sp.Src},{sp.Working},{sp.Output},{sp.Tint}) vector MISMATCH i={i} " &
                           $"escalar=0x{BitConverter.SingleToInt32Bits(us(i)):X8} vector=0x{BitConverter.SingleToInt32Bits(uv(i)):X8}"
                End If
            Next
        Next
        Next
        Return ""
    End Function

    ''' <summary>Corre el fold REAL (la entrada pública, con su prólogo/cuerpo/cola) sobre un caso y devuelve
    ''' los tres canales. La usan el gate y el volcado de <c>--paritygate --dump-golden</c>, que es como se
    ''' re-congelan los literales cuando un cambio de ley los mueve a propósito.</summary>
    Public Function FoldGoldenActual(caseIndex As Integer) As Single()
        Const NPIX As Integer = 37                     ' impar y no múltiplo del ancho: fuerza las tres partes
        Dim k = FoldGoldenCases(caseIndex)
        Dim n = NPIX * 4
        Dim comp(n - 1) As Single, tint(n - 1) As Single, det(n - 1) As Single
        For i = 0 To n - 1
            comp(i) = k.Comp : tint(i) = k.Tint : det(i) = k.Detail
        Next
        ' MODELO PINEADO EN PEGTOP, no el de la convención: este golden mide la LEY DEL MOTOR, y una ley no
        ' puede moverse porque el usuario elija otra cosa en el bucket Fold. Leyéndolo del config, poner
        ' `Fold.SoftLight` en W3C/GIMP/Illusions hace fallar el gate y ABORTA el bake entero.
        ' Y LOS ESPACIOS TAMBIEN PINEADOS a los del motor (EngineFoldSpaces), por la misma razon.
        FoldFacetintIntoDiffuse(comp, tint, NPIX, det, softLightModelOverride:=PEGTOP_MODEL, spacesOverride:=EngineFoldSpaces())
        ' Todos los píxeles llevan la misma terna ⇒ si prólogo, cuerpo y cola no coinciden, esto lo delata.
        For p = 1 To NPIX - 1
            For c = 0 To 2
                If BitConverter.SingleToInt32Bits(comp(p * 4 + c)) <> BitConverter.SingleToInt32Bits(comp(c)) Then
                    Return Nothing                     ' Nothing = las tres partes del loop NO coinciden
                End If
            Next
        Next
        Return New Single() {comp(0), comp(1), comp(2)}
    End Function

    ' El gate `fold-golden` vive en Tools/ParityGate (LawGates.FoldGoldenGate). Es un GOLDEN ABSOLUTO: el
    ' único eje que atrapa un cambio de ley que entra por igual en el escalar y en el vectorial. Se
    ' re-congela con `FoldGoldenDump()`, que sí está acá.

    ''' <summary>Vuelca los golden en el formato exacto de <c>FoldGoldenBits</c>, para re-congelarlos cuando
    ''' un cambio de ley los mueva A PROPÓSITO. Es un volcado, no un gate.</summary>
    Public Function FoldGoldenDump() As String
        Dim sb As New Text.StringBuilder()
        For ci = 0 To FoldGoldenCases.Length - 1
            Dim got = FoldGoldenActual(ci)
            If got Is Nothing Then
                sb.AppendLine($"        {{ *** case {ci}: prologue/body/tail diverge *** }},")
            Else
                sb.AppendLine($"        {{&H{BitConverter.SingleToInt32Bits(got(0)):X8}I, " &
                              $"&H{BitConverter.SingleToInt32Bits(got(1)):X8}I, " &
                              $"&H{BitConverter.SingleToInt32Bits(got(2)):X8}I}},   ' {got(0):R} {got(1):R} {got(2):R}")
            End If
        Next
        Return sb.ToString()
    End Function

    ''' <summary>SELF-TEST de los tres caminos vectorizados de ESTE módulo: el fold, la pre-compensación de
    ''' la cadena del engine, y el byte-pack. Devuelve "" si todo coincide BIT A BIT con la ley escalar.
    ''' Es lo que impide que la próxima edición del cuerpo vectorial se desincronice de <see cref="FoldOne"/> /
    ''' <see cref="PreCompOne"/> / <see cref="ClampByte"/> en silencio.
    ''' <para>Los largos se eligen para que los rangos NO caigan alineados: el fold y la pre-compensación
    ''' tienen prólogo escalar + cuerpo vectorial + cola escalar, y el bug clásico vive justo ahí (omitir la
    ''' cola dio <c>|byte delta| = 124</c>). Se barren también <c>detail = Nothing</c> (que usa el default del
    ''' engine) y los bordes: 0, 1, fuera de rango, y el <c>k → 0</c> de la inversa, que es su singularidad.</para>
    ''' <para>NaN NO se barre en el byte-pack a propósito: ahí el contrato es que TIRE
    ''' <c>OverflowException</c>, y eso se verifica aparte al final.</para></summary>
    Public Function BakerVectorSelfTest() As String
        If Not FastPow.AcceleratedV Then Return ""
        Dim seed As UInteger = 1357911UI

        For Each npix In New Integer() {1, 2, 3, 5, 9, 17, 1021}
            Dim n = npix * 4

            ' ---------- FOLD ----------
            Dim comp(n - 1) As Single, tint(n - 1) As Single, det(n - 1) As Single
            For i = 0 To n - 1
                comp(i) = NextU(seed) : tint(i) = NextU(seed) : det(i) = NextU(seed)
            Next
            If n >= 8 Then
                comp(0) = 0.0F : comp(1) = 1.0F : comp(2) = -0.25F : comp(3) = 1.5F
                tint(4) = 0.0F : tint(5) = 1.0F : det(6) = 0.0F : det(7) = 1.0F
            End If
            For Each withDetail In New Boolean() {True, False}
                Dim dv = If(withDetail, det, Nothing)
                Dim got(n - 1) As Single, want(n - 1) As Single
                Array.Copy(comp, got, n) : Array.Copy(comp, want, n)
                FoldFacetintIntoDiffuse(got, tint, npix, dv)   ' npix va TERCERO; detail es el opcional
                ' El espejo escalar se corre con EL MISMO modelo que resolvió la entrada pública, no con un
                ' literal: si el config trajera otro, el test compararía dos leyes distintas y daría rojo por
                ' el motivo equivocado.
                For i = 0 To n - 1
                    FoldOne(want, tint, dv, i, FoldSoftLightModel(), ResolveFoldSpaces())
                Next
                For i = 0 To n - 1
                    If BitConverter.SingleToInt32Bits(got(i)) <> BitConverter.SingleToInt32Bits(want(i)) Then
                        Return $"Fold vector MISMATCH: npix={npix} detail={withDetail} i={i} " &
                               $"escalar=0x{BitConverter.SingleToInt32Bits(want(i)):X8} vector=0x{BitConverter.SingleToInt32Bits(got(i)):X8}"
                    End If
                Next
            Next

            ' ---------- PRE-COMPENSACIÓN (la inversa de la cadena) ----------
            Dim buf(n - 1) As Single
            For i = 0 To n - 1
                buf(i) = NextU(seed)
            Next
            If n >= 8 Then
                buf(0) = 0.0F : buf(1) = 1.0F
                ' k = 1 - 2b -> 0 es la SINGULARIDAD de la inversa (la fórmula daría 0/0 y el límite es x = y)
                tint(2) = 0.5F : tint(3) = 0.5F
            End If
            For Each withDetail In New Boolean() {True, False}
                Dim dv = If(withDetail, det, Nothing)
                Dim got2(n - 1) As Single, want2(n - 1) As Single
                Array.Copy(buf, got2, n) : Array.Copy(buf, want2, n)
                PreCompensateEngineChain(got2, tint, dv, npix)
                For i = 0 To n - 1
                    PreCompOne(want2, tint, dv, i, FoldSoftLightModel(), ResolveFoldSpaces())
                Next
                For i = 0 To n - 1
                    If BitConverter.SingleToInt32Bits(got2(i)) <> BitConverter.SingleToInt32Bits(want2(i)) Then
                        Return $"PreComp vector MISMATCH: npix={npix} detail={withDetail} i={i} " &
                               $"escalar=0x{BitConverter.SingleToInt32Bits(want2(i)):X8} vector=0x{BitConverter.SingleToInt32Bits(got2(i)):X8}"
                    End If
                Next
            Next

            ' ---------- BYTE-PACK ----------
            Dim acc(n - 1) As Single
            For i = 0 To n - 1
                acc(i) = NextU(seed)
            Next
            If n >= 8 Then
                ' los bordes de redondeo half-to-even, que son los que deciden el byte
                acc(0) = 0.0F : acc(1) = 1.0F : acc(2) = -0.5F : acc(3) = 1.5F
                acc(4) = 0.5F / 255.0F : acc(5) = 1.5F / 255.0F : acc(6) = 2.5F / 255.0F : acc(7) = 254.5F / 255.0F
            End If
            Dim gotB = RgbaFloatToBgraBytes(acc, npix)
            For i = 0 To npix - 1
                Dim wB = ClampByte(acc(i * 4 + 2)), wG = ClampByte(acc(i * 4 + 1)), wR = ClampByte(acc(i * 4))
                If gotB(i * 4) <> wB OrElse gotB(i * 4 + 1) <> wG OrElse gotB(i * 4 + 2) <> wR OrElse gotB(i * 4 + 3) <> 255 Then
                    Return $"RgbaFloatToBgraBytes MISMATCH: npix={npix} px={i} " &
                           $"escalar=({wB},{wG},{wR},255) vector=({gotB(i * 4)},{gotB(i * 4 + 1)},{gotB(i * 4 + 2)},{gotB(i * 4 + 3)})"
                End If
            Next
        Next

        ' ---------- el contrato del NaN en el byte-pack: TIENE que explotar ----------
        ' El vector NO puede "arreglar" un NaN devolviendo 0: sería degradar una anomalía a un default.
        Dim nanAcc(15) As Single
        nanAcc(6) = Single.NaN
        Try
            RgbaFloatToBgraBytes(nanAcc, 4)
            Return "RgbaFloatToBgraBytes: a NaN did NOT throw OverflowException (the vector path swallowed it)"
        Catch ex As Exception
            If TypeOf ex IsNot OverflowException AndAlso
               Not (TypeOf ex Is AggregateException AndAlso
                    DirectCast(ex, AggregateException).InnerExceptions.Any(Function(e) TypeOf e Is OverflowException)) Then
                Return $"RgbaFloatToBgraBytes: NaN threw {ex.GetType().Name}, OverflowException was expected"
            End If
        End Try
        Return ""
    End Function

    ''' <summary>xorshift32 → [0,1). Determinista: el gate tiene que dar lo mismo en cada corrida y máquina.</summary>
    Private Function NextU(ByRef s As UInteger) As Single
        s = s Xor (s << 13) : s = s Xor (s >> 17) : s = s Xor (s << 5)
        Return CSng(s Mod 1000000UI) / 1000000.0F
    End Function

End Module

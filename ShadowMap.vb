Imports System.Runtime.CompilerServices
Imports OpenTK.Graphics.OpenGL4
Imports OpenTK.Mathematics

' Sombras proyectadas del previewer (FO4 + SSE). Un shadow map ortografico POR LUZ QUE CASTEE, en un
' array de texturas. Por default castea solo la key; el usuario puede prender las otras tres.
'
' LA COMPOSICION OCURRE EN EL ACUMULADOR DE LUZ, NO EN UN BUFFER DE SOMBRA. Cada luz multiplica SU
' PROPIO `diffuse` por SU PROPIA oclusion antes de entrar a directionalLight(). Combinar las N
' oclusiones en un escalar y multiplicar todo el acumulador —que es la otra lectura posible de
' "componer las sombras"— oscurece luz que viene de una direccion NO BLOQUEADA, y ademas pierde el
' color: con esta ley, la sombra de una key calida sobre un piso al que llega un fill frio queda
' AZULADA, que es lo que pasa de verdad.
'
' LA LEY QUE SE REPLICA, y es la unica. Medida en los dos motores (ver memoria
' 21-render-sombras-re-y-corpus):
'   · FO4 forward b06_BSLighting_PS_rec1498: L142/L154 multiplican TODO el acumulador de la
'     direccional por el lookup, L193 multiplica el ESPECULAR, y el ambiente se suma DESPUES
'     (L281 `add r0.xyz, r6.xzwx, cb2[3].yzwy`) => el ambiente NO se sombrea. El loop de luces
'     puntuales (L199-280) tampoco.
'   · SSE (defines SHADOW_DIR/DEFSHADOW): `mul r2.yzw, r4.xxxx, cb2[1].xxyz` = mascara x color de la
'     direccional, y el ambiente (`dp4 cb2[11..13].vec4(N,1)` + `cb2[4].yzw`) se suma despues. Igual.
' En el shader eso se implementa escalando `light.diffuse` de la key ANTES de entrar a
' directionalLight(): asi quedan multiplicados sus cuatro terminos (Oren-Nayar, rim, transmision,
' subsurface) y el especular, y hemiAmbient() queda intacto. Con sombra binaria es identico al motor;
' con PCF es la generalizacion suave (el doble multiply del motor es artefacto de un termino 0/1, no ley).
'
' EL MOTOR TIENE UNA SOLA DIRECCIONAL (el sol) y por eso sombrea una sola. Las cuatro del preview no
' son cuatro soles: son un set de estudio para leer la malla. Que las cuatro PUEDAN castear es una
' herramienta del previewer, no una afirmacion de fidelidad — la ley fiel es "cada direccional que
' castea ocluye su propio difuso y especular, y el ambiente jamas", y esa se respeta con N igual que
' con 1. Y `isKeyLight` (transmision + rolloff de subsurface) sigue siendo SOLO la key: castear y
' hacer-de-sol son dos cosas distintas.
' EL MECANISMO NO se replica, a proposito. FO4 usa 4 CASCADAS con un tap duro y SSE una MASCARA
' SCREEN-SPACE de 4 canales; las dos existen porque el motor cubre una celda entera con varias luces.
' Aca hay UN personaje y a lo sumo cuatro luces => un mapa POR LUZ ajustado al AABB de la escena da texeles
' sub-milimetricos. Meter cascadas seria complejidad sin nada que la compre.
Public Structure PreviewShadowSettings

    ''' <summary>Dibuja el shadow map y aplica la oclusion. False = la feature entera queda inerte
    ''' (ni FBO, ni pase, ni uniform distinto de "todo iluminado").</summary>
    Public Property Enabled As Boolean

    ''' <summary>Lado del mapa en texeles. **CENTINELA**: 0 = la clave no estaba en el config.json, y
    ''' Config_App.LoadConfig lo repara con Defaults(). Un mapa de 0 texeles no es un valor legitimo,
    ''' que es justo lo que se le pide a un centinela (ver memoria 10-stack-json-structure-defaults).</summary>
    Public Property MapSize As Integer
    ''' <summary>THE STORED CHOICE OF 16-BIT DEPTH. The render does not read it: both games draw their maps in 16 bits always
    ''' (<see cref="ShadowMapMath.MapDepth16"/>, user decision 14-oct-2026, rev-E08), and the dialog's box shows that fixed state. It stays
    ''' a field because the saved configs carry it and the config gates use it as the canary of the key rename (Config_App
    ''' Setting_ShadowMaps16_*: a missing key loads it False, the opposite of the default). What follows is the measurement that chose
    ''' 16 bits.
    ''' <para>16 bits de profundidad en vez de 24 ⇒ **la MITAD de VRAM** en los dos arrays. Default
    ''' **True** (16 bits) — ver <see cref="Defaults"/>.</para>
    '''
    ''' <para>POR QUE ES DEFENDIBLE Y ESTA MEDIDO: la cuantizacion no la fija la precision del formato
    ''' sino el RANGO. Este ortho abarca ~161 u, asi que 16 bits dan 161/65536 = <b>0,0025 u</b> de escalon
    ''' contra un TEXEL de <b>0,0748 u</b> a 2048 — 30 veces mas fino que la huella del texel, y todavia 15
    ''' veces mas fino a 4096. Lo que arruina un mapa de 16 bits en un juego es la NO LINEALIDAD del depth
    ''' en proyeccion PERSPECTIVA; un ortho de rango corto no la tiene.</para>
    ''' <para>Medido: en el mapa del SUELO no mueve un solo pixel. En el del PERSONAJE mueve <b>244 px de
    ''' 648.000 (0,038 %) con delta exactamente 1</b> — el bit menos significativo del encode, en la banda
    ''' de PCF.</para>
    ''' <para>Y lo que compra no es "menos memoria" sino poder gastarla en RESOLUCION, que es lo unico
    ''' que se ve en el borde: 16 bits a 4096 (texel 0,0374 u) contra 24 a 2048 (texel 0,0748 u) cuesta el
    ''' doble y se ve el doble de fino; 16 a 4096 se ve igual que 24 a 4096 por la MITAD.</para>
    ''' <para>⚠️ Structure SIN CENTINELA: un config guardado antes de que existiera este campo lo
    ''' deserializa en False, o sea en el valor CONTRARIO al default. No hay forma de distinguir "el
    ''' usuario eligio 24 bits" de "la clave no estaba" (ver Config_App.Setting_ShadowMaps_*).</para></summary>
    Public Property Depth16 As Boolean

    ''' <summary>Tope del radio de PCF. No es configurable: acota el costo del kernel en el fragment.</summary>
    Public Const MaxPcfRadius As Integer = 4

    ''' <summary>Desplazamiento del punto de muestreo a lo largo de la normal, en TEXELES del mapa. Es el
    ''' anti-acne principal: escala con el tamano real del texel, asi que no hay que re-tunearlo al cambiar
    ''' MapSize.
    ''' <para>ES UNA <c>Const</c> Y NO SE PERSISTE, y eso es un cambio deliberado: era una propiedad que
    ''' viajaba al config.json y **no tenia ningun control en el dialogo**. O sea una clave que sólo se
    ''' podia tocar editando el JSON a mano, ocupando lugar en el archivo de todos los usuarios. Un bias mal
    ''' puesto no es una preferencia estetica: da acne o peter-panning. Si algun dia hace falta tunearlo,
    ''' que sea con una perilla de verdad y una medicion, no con una clave fantasma.</para></summary>
    Public Const NormalBiasTexels As Single = 2.0F

    ''' <summary>Bias constante restado a la profundidad de referencia, en TEXELES (se convierte a unidades
    ''' de profundidad con el rango del mapa). Tapa el residuo de cuantizacion del depth del caster.
    ''' Misma razon que <see cref="NormalBiasTexels"/> para ser <c>Const</c>.</summary>
    Public Const DepthBiasTexels As Single = 1.5F

    ''' <summary>Cuantas luces del rig pueden castear a la vez. Es la cantidad de luces que tiene
    ''' <see cref="PreviewLightRig"/> (key + 2 fills + back), no un presupuesto: no hay tope, las cuatro
    ''' pueden. El numero existe para dimensionar los arrays del GLSL y de los uniforms, y tiene que
    ''' quedar igual al <c>MAX_SHADOW_LIGHTS</c> del shader — el gate `shadow-slots` compara los dos.</summary>
    Public Const MaxShadowLights As Integer = 4

    Public Shared Function Defaults() As PreviewShadowSettings
        Return New PreviewShadowSettings With {
            .Enabled = True,
            .MapSize = 2048,
            .Depth16 = True}
    End Function

    ''' <summary>Copia con los valores acotados al rango que el render sabe ejecutar. Lo llama el render
    ''' en vez de confiar en el config: un MapSize absurdo cargado a mano no puede tirar la app.
    ''' <para>⛔ ACOTA CAMPO POR CAMPO Y NO REEMPLAZA LA ESTRUCTURA. Devolver <c>Defaults()</c> entero
    ''' cuando un campo viene mal es otra cosa: <c>Defaults()</c> trae <c>Enabled = True</c>, asi que
    ''' <c>New PreviewShadowSettings With {.Enabled = False}</c> —que deja MapSize en 0 por ser el default
    ''' del TIPO— saldria del sanitizado CON LAS SOMBRAS PRENDIDAS, y un brazo de A/B construido asi se
    ''' dibujaria con la feature que dice apagar.</para>
    ''' <para>Y hay un consumidor que NO sanitiza: <c>Render.vb</c> lee <c>ActiveShadows().Enabled</c>
    ''' crudo para decidir si recalcula bounds en Play, mientras el pase de sombra lee
    ''' <c>.Sanitized().Enabled</c>. Acotando en vez de reemplazar, <c>Enabled</c> no puede cambiar de valor
    ''' al sanitizar y los dos coinciden por construccion; si algun dia esta funcion vuelve a tocarlo, esos
    ''' dos se separan y el pase corre con bounds congelados.</para></summary>
    Public Function Sanitized() As PreviewShadowSettings
        Dim s = Me
        ' MapSize 0 es el default del TIPO (una estructura recien construida), no una eleccion del usuario:
        ' se lo lleva al default de la feature. `Enabled` y el resto se respetan tal como vinieron.
        If s.MapSize <= 0 Then s.MapSize = Defaults().MapSize
        s.MapSize = Math.Clamp(RoundToPowerOfTwo(s.MapSize), 256, MaxMapSize)
        Return s
    End Function

    ''' <summary>The largest map side (user decision 6-nov-2026): with the engine's sun box every casting light takes two layers in both
    ''' games, and 8192 put Fallout 4's character map at 1 GiB with four lights; the quality combo offers up to it (LightRigForm).</summary>
    Public Const MaxMapSize As Integer = 4096

    ''' <summary>THE SETTINGS WITH THEIR MAP SIZE IN RANGE: a saved side above <see cref="MaxMapSize"/> is brought to it, where a value ENTERS
    ''' the settings - the config's load (Config_App.LoadConfig, which logs the change and saves the file once), the way
    ''' PreviewLightRig.WithShadowBiasInRange keeps the bias. The type's 0 (the key missing) is the sentinel Sanitized repairs: untouched.
    ''' Pure: a gate tests it without the user's config.</summary>
    Public Shared Function WithMapSizeInRange(s As PreviewShadowSettings) As PreviewShadowSettings
#If DEBUG Then
        ' ParityGate shadow-settings: the rule without the range (a side saved above it stays).
        If Fo4GBufferConstants.GateMutantOn("shadow-mapsize-no-range") Then Return s
#End If
        If s.MapSize > MaxMapSize Then s.MapSize = MaxMapSize
        Return s
    End Function

    ''' <summary>Potencia de 2 mas cercana (hacia abajo en el punto medio geometrico). El FBO no lo
    ''' exige, pero mantiene el paso de texel exacto en binario y hace el snap reproducible.</summary>
    Friend Shared Function RoundToPowerOfTwo(v As Integer) As Integer
        If v <= 1 Then Return 1
        ' Tope en 2^30: mas arriba `hi` no entra en un Integer, y ningun shadow map real se acerca.
        Const MaxPow As Integer = 1 << 30
        If v >= MaxPow Then Return MaxPow
        Dim lo As Integer = 1
        While lo * 2 <= v
            lo *= 2
        End While
        Dim hi As Integer = lo * 2
        ' CLng OBLIGATORIO: `v * v` desborda Integer a partir de v = 46341, y MapSize lo puede escribir
        ' el usuario a mano en el config.json. Lo cazo el gate `shadow-degenerate` con Sanitized(999999),
        ' que tiraba OverflowException — o sea la app se caia al cargar un config editado.
        Return If(CLng(v) * v <= CLng(lo) * hi, lo, hi)
    End Function

End Structure


''' <summary>La matematica del encuadre de la luz. **Pura**: sin GL, sin estado, sin config.
''' <para>Vive separada del renderer a proposito: su resultado no depende de la maquina de nadie, asi
''' que su gate es un self-test de BUILD (Tools/ParityGate, slug <c>shadow-fit</c>) y no puede viajar
''' adentro del binario. Ver memoria 00-reglas-self-tests-no-van-en-el-binario.</para></summary>
Friend Module ShadowMapMath

    ''' <summary>THE LAYERS ONE CASTING LIGHT RESERVES IN THE CHARACTER'S MAP: the one owner of the shape the render reserves
    ''' (PreviewModel.RenderShadowPass) and of the memory the rig dialog shows (LightRigForm.ActualizarCartelDeVram). User decision
    ''' 10-nov-2026: the shape is a function of the config only, never of the camera (a shape that followed the camera recreated the
    ''' whole texture when the view crossed the second split). Each split of the game's sun has its own layer - Skyrim SE iNumSplits
    ''' .data 2 (SseUtilityConstants.EngineSplitCount), Fallout 4 iDirShadowSplits .data 2 (EngineSunBox.Fo4SplitCount) - and, with the
    ''' focus shadow (the rig's Darkness above 0, the knob PreviewModel's focus needs), the focus map has one more of its own.</summary>
    Friend Function CharacterLayersPerLight(isSse As Boolean, darkness As Single) As Integer
        Return SunSplitLayers(isSse) + If(FocusReserved(darkness), 1, 0)
    End Function

    ''' <summary>THE FOCUS SHADOW HAS A PLACE IN THE FRAME: the rig's Darkness is above 0 (at 0 every shadow factor is 1, the focus contributes nothing:
    ''' Fo4DeferredLightLaw.RigShadowLift). The one predicate: the layer the character's map reserves (<see cref="CharacterLayersPerLight"/>), the
    ''' render's focus of the frame (PreviewModel, with a subject to fit) and the dialog's memory notice.</summary>
    Friend Function FocusReserved(darkness As Single) As Boolean
#If DEBUG Then
        ' ShadowGate --fo4-rig-knobs [rig 3] (probador S3 r2 N3): Darkness 0 reserving the focus too.
        If Fo4GBufferConstants.GateMutantOn("focus-reserved-ge0") Then Return darkness >= 0.0F
#End If
        Return darkness > 0.0F
    End Function

    ''' <summary>The layers of a light's sun splits (see <see cref="CharacterLayersPerLight"/>).</summary>
    Friend Function SunSplitLayers(isSse As Boolean) As Integer
        Return If(isSse, SseUtilityConstants.EngineSplitCount, EngineSunBox.Fo4SplitCount)
    End Function

    ''' <summary>The precision of every shadow map array of both games: 16-bit depth, the games' D16_UNORM (Fallout 4: the shadow
    ''' maps' DS descriptors 0x142234B8E..BEA, created by 0x141822330 as R16_TYPELESS / D16_UNORM; Skyrim SE: s1_propuesta F3.2; user
    ''' decision 14-oct-2026, rev-E08: fixed). The one owner: the render's arrays (PreviewModel.MapaEn16Bits), the dialog's box and its
    ''' memory notice.</summary>
    Friend Const MapDepth16 As Boolean = True
    ''' <summary>The bytes of one texel of <see cref="MapDepth16"/>.</summary>
    Friend Const MapDepthBytes As Integer = 2

    ''' <summary>Cuanto MAS GRANDE que su huella se dibuja el quad receptor. El margen existe para que
    ''' el desvanecido del borde tenga donde ocurrir SIN comerse la sombra.
    ''' <para>El fade es INERTE por construccion —la sombra nunca entra en la banda, porque la huella es
    ''' exactamente 1/margen del quad— asi que el margen no compra nitidez: compra seguro, y se paga al
    ''' cuadrado en fragmentos del quad, cada uno con el PCF completo. A 1,05 cuesta 10 % y sigue habiendo
    ''' banda; a 1,25 costaria 56 %.</para></summary>
    Friend Const GroundQuadMargin As Single = 1.05F

    ''' <summary>Donde arranca el desvanecido, en coordenadas locales del quad ([-1..1] por eje).
    ''' <para>ES EXACTAMENTE <c>1 / GroundQuadMargin</c>, y esa igualdad ES el invariante: la huella
    ''' ocupa <c>1/margen</c> del quad, asi que empezar a desvanecer justo ahi garantiza que TODA la
    ''' sombra se dibuja a intensidad plena y el degrade cae en el margen, donde nunca hay sombra.</para>
    ''' <para>El GLSL lo recibe DE ACA (<c>#define GROUND_FADE_START</c>, emitido por
    ''' GroundShadowShaderSource.GroundFadeStartGlsl como su literal G9; ola 9, decision del usuario 29-oct: antes estaba escrito a
    ''' mano como 0.952380952, un ulp por debajo). El gate `ground-catcher` sigue comparando los dos por bits.</para></summary>
    Friend Const GroundFadeStart As Single = 1.0F / GroundQuadMargin

    ''' <summary>Reparte las capas del shadow map entre las luces del rig que castean.
    '''
    ''' <para>EL ORDEN ES FIJO Y ES PARTE DEL CONTRATO: key, fill izquierdo, fill derecho, back. La
    ''' capa que le toca a cada luz entra en un uniform que el fragment indexa por LUZ, asi que si el
    ''' orden dependiera de algo (un diccionario, un filtro con Where, el orden de un ConcurrentBag) dos
    ''' frames identicos podrian repartir distinto y la sombra saltaria de luz sin que nada avise. Este
    ''' repo ya se comio el gemelo exacto de eso con el orden de dibujo.</para>
    '''
    ''' <para>Una luz que no aporta luz NO recibe capa aunque tenga la casilla puesta: ver
    ''' <see cref="PreviewLight.CasteaDeVerdad"/>, donde esta el argumento de por que eso es una
    ''' identidad y no una heuristica.</para></summary>
    ''' <param name="slots">Salida, longitud <c>PreviewShadowSettings.MaxShadowLights</c>: para cada luz,
    ''' su capa, o -1 si no castea. El caller provee el array (se llama por frame: alocarlo aca seria
    ''' basura de GC en el camino de dibujo).</param>
    ''' <returns>Cuantas capas hacen falta. 0 = ninguna luz castea y la feature queda inerte.</returns>
    Friend Function SlotsDeSombra(rig As PreviewLightRig, slots() As Integer) As Integer
        If slots Is Nothing OrElse slots.Length < PreviewShadowSettings.MaxShadowLights Then Return 0
        Dim n As Integer = 0
        For i = 0 To PreviewShadowSettings.MaxShadowLights - 1
            slots(i) = -1
            If LuzDelRig(rig, i).CasteaDeVerdad() Then
                slots(i) = n
                n += 1
            End If
        Next
        Return n
    End Function

    ''' <summary>La luz i del rig, en el ORDEN CANONICO (0 key, 1 fill izq, 2 fill der, 3 back).
    ''' <para>Es la UNICA traduccion indice→luz del proyecto y todo lo demas la usa: el reparto de
    ''' capas, las direcciones que encuadran cada mapa, las contribuciones del receptor de suelo y los
    ''' uniforms del fragment. Con dos tablas de orden distintas la sombra de una luz se aplicaria a
    ''' otra, y eso se ve como "la sombra viene de donde no hay luz" — un sintoma que no apunta aca.</para></summary>
    Friend Function LuzDelRig(rig As PreviewLightRig, i As Integer) As PreviewLight
        Select Case i
            Case 0 : Return rig.KeyLight
            Case 1 : Return rig.FillLeft
            Case 2 : Return rig.FillRight
            Case Else : Return rig.BackLight
        End Select
    End Function

    ''' <summary>El encuadre resuelto: las dos matrices, la combinada que consume el fragment, y el
    ''' tamano de un texel en unidades de mundo (que es lo que escala los dos bias).</summary>
    Friend Structure LightFit
        Public View As Matrix4
        Public Proj As Matrix4
        ''' <summary>`View * Proj`, en ESE orden. Es la misma convencion que ya usa el render para el
        ''' culling (<c>Dim vp As Matrix4 = viewMatrix * projection</c>, Render.RenderAll), y la que hace
        ''' que en GLSL —que lee la matriz de OpenTK transpuesta— quede `proj_glsl * view_glsl * v`.
        ''' Invertir el orden compila, no tira, y proyecta a cualquier lado.</summary>
        Public ViewProj As Matrix4
        Public TexelWorld As Single
        Public Radius As Single
        Public Center As Vector3
        ''' <summary>The world translate of the camera of View: the emitter's eye (cb12[40], H-S3 0x14101C738..762). Fit anchors its view at the
        ''' world origin (zero); EngineSunBox at the split camera.</summary>
        Public Origin As Vector3
        ''' <summary>The step of the sun box's grid (EngineSunBox): SSE k = trunc([split + 0xCC]) = 1 on the light axes (a, b, D); FO4 the texel
        ''' 1 / k or n the camera and the frustum's left / bottom are snapped to. 0 for Fit (no grid).</summary>
        Public SnapStep As Single
        ''' <summary>Rango de profundidad del ortho (far - near). Convierte el bias de texeles a
        ''' unidades de profundidad normalizada.</summary>
        Public DepthRange As Single
        ''' <summary>near / far del ortho (las distancias sobre -Z de la vista de la luz que recibe
        ''' EngineCameraLaw.Orthographic): el (near, far) del frustum de la cascada que el receptor del
        ''' juego lee en ShadowWorldScale.zw (Fo4DeferredLightLaw.ShadowWorldScale).</summary>
        Public ZNear As Single
        Public ZFar As Single
        ''' <summary>The orthographic frustum (l, r, b, t) Proj is built from (EngineCameraLaw.Orthographic): the camera's +0x160 /
        ''' +0x164 / +0x16C / +0x168 the receiver's ShadowWorldScale.xy subtracts (Fo4DeferredLightLaw.ShadowWorldScale).</summary>
        Public FrustumLeft As Single
        Public FrustumRight As Single
        Public FrustumBottom As Single
        Public FrustumTop As Single
        Public Valid As Boolean
    End Structure

    ''' <summary>Encuadra la luz sobre el AABB de la escena.
    '''
    ''' <para>EL EXTENT SALE DE LA ESFERA ENVOLVENTE, no del AABB proyectado. La esfera es INVARIANTE A
    ''' LA ROTACION, asi que el ortho no cambia de tamano cuando la luz gira. Eso importa en TRES gestos:
    ''' arrastrar un slider del rig, cada frame de una animacion (el AABB se mueve solo), y —desde que
    ''' <c>Setting_LightsFollowCamera</c> es el default— <b>ORBITAR</b>, que rota las cuatro luces. En los
    ''' tres, un extent que se re-ajusta hace que el borde de la sombra "hierva".</para>
    ''' <para>⚠️ Esto vale para el mapa AJUSTADO. El mapa ANCHO del receptor de suelo NO es invariante a la
    ''' rotacion: su AABB sale de proyectar la escena sobre el plano a lo largo de la luz
    ''' (<see cref="ExpandForGroundShadow"/>), asi que mover la key le cambia el radio y con el la grilla
    ''' del snap. Y ORBITAR MUEVE LA KEY: con el default de luces-siguen-camara eso pasa en cada frame de un
    ''' arrastre de camara, no solo al tocar un slider. Ver el analisis cuantificado en
    ''' <see cref="GroundMapSize"/>.</para>
    '''
    ''' <para>Y el centro se SNAPEA a multiplos de texel en espacio de luz por la misma razon: sin eso
    ''' el borde de la sombra parpadea un texel para adelante y para atras en cada frame.</para></summary>
    ''' <param name="lightDir">Direccion SUPERFICIE→LUZ, normalizada, en mundo (la convencion del rig,
    ''' ver PreviewLight.Direction). La luz mira hacia <c>-lightDir</c>.</param>
    Friend Function Fit(lightDir As Vector3, sceneMin As Vector3, sceneMax As Vector3, mapSize As Integer) As LightFit
        Dim r As New LightFit With {.Valid = False}
        If mapSize <= 0 Then Return r

        ' Escena degenerada o sin cargar: minimo/maximo invertidos o no finitos.
        If Not (IsFinite(sceneMin) AndAlso IsFinite(sceneMax)) Then Return r
        If sceneMax.X < sceneMin.X OrElse sceneMax.Y < sceneMin.Y OrElse sceneMax.Z < sceneMin.Z Then Return r

        Dim lenSq = lightDir.LengthSquared
        If lenSq < 0.000001F OrElse Single.IsNaN(lenSq) Then Return r
        Dim L = Vector3.Normalize(lightDir)

        r.Center = (sceneMin + sceneMax) * 0.5F
        r.Origin = Vector3.Zero
        ' Radio de la ESFERA envolvente = media diagonal. Cubre el AABB desde cualquier direccion.
        r.Radius = (sceneMax - sceneMin).Length * 0.5F
        ' Escena de tamano cero (una sola shape degenerada): sin esto el ortho es singular.
        If r.Radius < 0.0001F Then r.Radius = 0.0001F
        ' +2 texeles de margen para que el SNAP de mas abajo —que corre la ventana hasta un texel— no
        ' pueda dejar afuera una esquina del AABB, que sobre la esfera envolvente esta JUSTO en el borde.
        ' Cuesta 2/mapSize de resolucion (0,1 % a 2048) y convierte la contencion en un invariante exacto,
        ' que es lo que verifica el gate `shadow-fit`.
        r.Radius *= (1.0F + 2.0F / mapSize)

        ' `up` no puede ser paralelo a L o LookAt devuelve NaN. El mundo del previewer es Z-up
        ' (ver hemiAmbient y PreviewLight.Direction), asi que el caso degenerado es la luz cenital.
        Dim up As Vector3 = If(Math.Abs(L.Z) > 0.999F, New Vector3(0, 1, 0), New Vector3(0, 0, 1))

        Dim pad As Single = r.Radius * 0.05F + 0.01F

        ' LA VIEW SE ANCLA AL ORIGEN DEL MUNDO, NO AL CENTRO DE LA ESCENA. Si mirara al centro, ese
        ' centro caeria SIEMPRE en (0,0) de espacio de luz y el snap de abajo seria un NO-OP: literalmente
        ' incapaz de cambiar nada, y con el una ley del gate incapaz de fallar. Lo destapo el CONTROL
        ' NEGATIVO de `shadow-fit`: sacando el snap el gate seguia verde. Anclada al origen, la grilla de
        ' texeles queda fija en el mundo y el snap SI la mueve de a un texel entero — que es lo que evita
        ' que el borde de la sombra hierva cuando el AABB se traslada (cada frame de una animacion lo mueve).
        r.View = Matrix4.LookAt(Vector3.Zero, -L, up)

        r.TexelWorld = (2.0F * r.Radius) / mapSize

        Dim centerLS As Vector3 = Vector3.TransformPosition(r.Center, r.View)
        Dim sx As Single = CSng(Math.Floor(centerLS.X / r.TexelWorld)) * r.TexelWorld
        Dim sy As Single = CSng(Math.Floor(centerLS.Y / r.TexelWorld)) * r.TexelWorld

        ' Profundidad alrededor del centro. En una LookAt right-handed lo que esta DELANTE tiene Z
        ' negativa, y el ortho toma near/far como distancias sobre -Z; por eso el signo. Pueden salir
        ' negativas si la escena queda "detras" del origen y esta bien: un ortho es un mapeo lineal y no
        ' exige near > 0.
        Dim distToCenter As Single = -centerLS.Z
        Dim zNear As Single = distToCenter - r.Radius - pad
        Dim zFar As Single = distToCenter + r.Radius + pad
        r.DepthRange = zFar - zNear
        r.ZNear = zNear : r.ZFar = zFar
        r.FrustumLeft = sx - r.Radius : r.FrustumRight = sx + r.Radius
        r.FrustumBottom = sy - r.Radius : r.FrustumTop = sy + r.Radius
        r.Proj = EngineCameraLaw.Orthographic(r.FrustumLeft, r.FrustumRight, r.FrustumBottom, r.FrustumTop, zNear, zFar)
        r.ViewProj = r.View * r.Proj
        r.Valid = True
        Return r
    End Function

    ''' <summary>Seno de la elevacion minima de la key para que el receptor de suelo tenga sentido. La UI
    ''' la lee de aca: es la MISMA cantidad que decide el render, no una copia redondeada.</summary>
    Friend Const SenoDeElevacionMinima As Single = 0.2F

    ''' <summary>Esa misma elevacion, en grados, para mostrarla. Se calcula, no se transcribe.</summary>
    Friend ReadOnly Property ElevacionMinimaGrados As Single
        Get
            Return CSng(Math.Asin(SenoDeElevacionMinima) * 180.0 / Math.PI)
        End Get
    End Property

    ''' <summary>Agranda el AABB para que quepa TAMBIEN la sombra proyectada sobre el plano del suelo.
    '''
    ''' <para>SIN ESTO EL RECEPTOR DE SUELO SALE CORTADO, y el sintoma no apunta al encuadre: la sombra
    ''' de la cabeza cae LEJOS del personaje —a <c>altura / tan(elevacion)</c> del pie— y con el mapa
    ''' ajustado a la esfera del cuerpo eso cae afuera, donde la textura devuelve el borde blanco = "sin
    ''' ocluir". Resultado: una sombra que se corta en seco a media distancia.</para>
    '''
    ''' <para>Se proyectan las 8 esquinas del AABB sobre el plano a lo largo de <c>-lightDir</c> y se une
    ''' todo. El costo es un radio mayor —o sea texeles mas grandes—, por eso solo se llama cuando el
    ''' receptor de suelo esta encendido.</para>
    '''
    ''' <para>Devuelve el AABB sin tocar si la luz esta en el horizonte o por debajo (<c>L.Z</c> chico o
    ''' negativo): ahi la sombra se va al infinito y no hay encuadre finito que la contenga. El receptor
    ''' de suelo se apaga solo en ese caso, via <paramref name="valid"/>.</para></summary>
    Friend Sub ExpandForGroundShadow(ByRef sceneMin As Vector3, ByRef sceneMax As Vector3,
                                     lightDir As Vector3, groundZ As Single, ByRef valid As Boolean)
        valid = False
        If Not (IsFinite(sceneMin) AndAlso IsFinite(sceneMax)) Then Exit Sub
        If sceneMax.X < sceneMin.X OrElse sceneMax.Y < sceneMin.Y OrElse sceneMax.Z < sceneMin.Z Then Exit Sub
        If lightDir.LengthSquared < 0.000001F Then Exit Sub
        Dim L = Vector3.Normalize(lightDir)
        ' Elevacion minima: por debajo de este corte la sombra se estira tanto que el mapa pierde toda la
        ' resolucion util. Es un corte de calidad, no de correccion.
        ' ⛔ LA CONSTANTE SE EXPONE (SenoDeElevacionMinima) porque el DIALOGO la necesita para deshabilitar
        ' la casilla y para decir el numero. NO transcribirla en grados: copiada como "11.54F ' asin(0.2)"
        ' —11,5370 redondeado PARA ARRIBA— deja una banda muerta en [11,5370 , 11,54) donde el motor SI
        ' dibuja y la casilla esta gris, y el texto a un decimal muestra "11,5", con el que la casilla se
        ' deshabilita sola. Por eso los grados se CALCULAN (ver ElevacionMinimaGrados).
        If L.Z < SenoDeElevacionMinima Then Exit Sub

        Dim mn = sceneMin, mx = sceneMax
        ' Los 8 vertices sin `For Each {…}`: en VB ese literal materializa un array POR ENTRADA al bucle
        ' (1 + 2 + 4 = 7 por frame). Son bytes, pero este metodo corre en el camino de dibujo y la politica
        ' de este mismo archivo es no dejar basura de GC ahi (ver _shadowCasters en Render.vb).
        For i = 0 To 7
            Dim cx As Single = If((i And 1) = 0, sceneMin.X, sceneMax.X)
            Dim cy As Single = If((i And 2) = 0, sceneMin.Y, sceneMax.Y)
            Dim cz As Single = If((i And 4) = 0, sceneMin.Z, sceneMax.Z)
            ' Un punto p proyecta su sombra sobre z = groundZ recorriendo -L hasta el plano.
            Dim t As Single = (cz - groundZ) / L.Z
            If t <= 0.0F Then Continue For          ' ya esta en el plano o por debajo
            Dim px As Single = cx - L.X * t
            Dim py As Single = cy - L.Y * t
            mn.X = Math.Min(mn.X, px) : mx.X = Math.Max(mx.X, px)
            mn.Y = Math.Min(mn.Y, py) : mx.Y = Math.Max(mx.Y, py)
        Next
        mn.Z = Math.Min(mn.Z, groundZ)
        mx.Z = Math.Max(mx.Z, groundZ)

        If Not (IsFinite(mn) AndAlso IsFinite(mx)) Then Exit Sub
        sceneMin = mn
        sceneMax = mx
        valid = True
    End Sub

    ''' <summary>Resolucion del mapa ANCHO del receptor de suelo, a partir de los dos radios.
    ''' <para>El radio del encuadre del suelo depende de la ELEVACION de la key —la sombra mide
    ''' <c>altura / tan(elev)</c>—, asi que una fraccion fija de <paramref name="mapSize"/> hacia variar el
    ''' texel del suelo ~2x entre presets: Studio 0,36 u y Portrait 0,73, o sea que el preset que MAS
    ''' muestra la sombra en el piso era el que peor la dibujaba. Aca se apunta a una relacion de texeles
    ''' constante contra el mapa del personaje.</para>
    ''' <para>ES PURA, y vive aca y no en el render, porque tiene dos trampas que un gate SI puede
    ''' cubrir y un A/B de pixeles no: (1) el minimo no puede ser mayor que el maximo —<c>Sanitized()</c>
    ''' deja pasar <c>MapSize = 256</c>, y un <c>Math.Clamp(x, 512, 256)</c> tira ArgumentException en el
    ''' camino de dibujo, cada frame; (2) el producto tiene que caber en un Integer, y una shape
    ''' degenerada da un radio de personaje de 1e-4 contra uno proyectado de cientos de unidades.</para>
    ''' <para>ESTE NUMERO DIMENSIONA EL VIEWPORT, NO LA TEXTURA. La textura se reserva siempre al maximo y
    ''' la capa se dibuja adentro con un viewport de este tamano (ver <see cref="UvScaleDeCapa"/> y el bloque
    ''' del mapa ancho de <c>PreviewModel.RenderShadowPass</c>): misma rasterizacion, mismo texel, y cero
    ''' recreaciones de textura al cruzar una frontera de potencia de dos.</para>
    ''' <para>⛔ SIN HISTERESIS, Y ES UNA DECISION. Conservar el tamano vigente mientras este dentro de un
    ''' factor 2 del pedido hace que el resultado dependa de la HISTORIA: la misma escena con la misma config
    ''' se dibuja con dos nitideces distintas segun de que preset se venga (nada libera el target al cambiar
    ''' de luces), y eso invalida cualquier A/B de pixeles sobre el receptor. Un frame tiene que ser funcion
    ''' de (escena, config) y nada mas.</para>
    ''' <para>POR QUE HIZO FALTA RESOLVERLO ASI, cuantificado: las fronteras de salida con
    ''' <c>MapSize = 2048</c> caen en ratio 1,7688 y 3,5364. Con <c>Setting_LightsFollowCamera</c> —que ES EL
    ''' DEFAULT— ORBITAR rota la key, asi que <c>L.Z</c> cambia en CADA FRAME del arrastre: barriendo L.Z de
    ''' 0,87 a 0,21 sobre un cuerpo de 180 u la huella va de ~104 a ~850 u y el ratio recorre ~1 a ~4,5,
    ''' cruzando LAS DOS fronteras en un solo gesto. Con tamano de textura adaptativo eso era un
    ''' <c>Release()</c> + <c>TexImage3D</c> + <c>CheckFramebufferStatus</c> por cruce, o sea dos
    ''' sincronizaciones con el driver por frame en el camino de dibujo.</para></summary>
    Friend Function GroundMapSize(charRadius As Single, groundRadius As Single, mapSize As Integer) As Integer
        If mapSize <= 0 Then Return 0
        Dim minimo As Integer = Math.Min(512, mapSize)
        ' El IsNaN va DESPUES del Clamp: Math.Clamp propaga NaN en Single, asi que chequear antes no
        ' cubre el NaN que puede nacer de la division.
        Dim ratio As Single = Math.Clamp(groundRadius / Math.Max(charRadius, 0.0001F), 1.0F, 64.0F)
        If Single.IsNaN(ratio) Then ratio = 1.0F
        Dim pedido As Integer = PreviewShadowSettings.RoundToPowerOfTwo(CInt(mapSize * ratio / GroundTexelRatioTarget))
        Return Math.Clamp(pedido, minimo, mapSize)
    End Function

    ''' <summary>Escala de UV de una capa que se dibujo en un VIEWPORT mas chico que la textura.
    '''
    ''' <para>ES LA MITAD DE LA SOLUCION AL CHURN DEL MAPA ANCHO. La otra mitad es reservar siempre el
    ''' tamano maximo. El tamano que pide el encuadre del suelo depende de <c>altura / tan(elevacion)</c>
    ''' y ORBITAR mueve esa elevacion en cada frame del arrastre: con el tamano adaptativo, el ratio
    ''' cruzaba las fronteras de potencia de dos varias veces por gesto y cada cruce era Release() +
    ''' TexImage3D + CheckFramebufferStatus, o sea dos sincronizaciones con el driver en el camino de
    ''' dibujo. Reservando fijo y dibujando en un viewport chico la imagen es LA MISMA —misma
    ''' rasterizacion, mismo texel— y no se recrea nada.</para>
    ''' <para>Y NO REINTRODUCE HISTORIA: el tamano reservado sale de la config, no de por donde paso el
    ''' usuario. Esa era la unica objecion contra la histeresis, y esta solucion no la tiene.</para>
    ''' <para>La region de la textura fuera del viewport NO es basura: el pase la limpia entera (glClear
    ''' ignora el viewport) a profundidad 1.0 = nada ocluye, que es lo mismo que devuelve el borde
    ''' blanco. Un kernel de PCF que se pase del borde logico lee iluminado, igual que hoy.</para></summary>
    Friend Function UvScaleDeCapa(tamanoLogico As Integer, tamanoReservado As Integer) As Single
        If tamanoReservado <= 0 OrElse tamanoLogico <= 0 Then Return 1.0F
        If tamanoLogico > tamanoReservado Then Return 1.0F
        Return CSng(tamanoLogico) / CSng(tamanoReservado)
    End Function

    ''' <summary>Relacion de texeles a la que se apunta entre el mapa del suelo y el del personaje.
    ''' Es un OBJETIVO, no una cota: RoundToPowerOfTwo redondea al mas cercano, asi que la relacion real
    ''' puede llegar a 5*raiz(2) = 7,07. Redondear hacia arriba la acotaria de verdad, al precio de
    ''' duplicar la VRAM del mapa ancho en la mitad de los casos.</summary>
    Friend Const GroundTexelRatioTarget As Single = 5.0F

    ''' <summary>De la huella que devuelve <see cref="ExpandForGroundShadow"/> al quad receptor:
    ''' centro en el plano del piso y semi-extensiones POR EJE, con el margen del desvanecido.
    ''' <para>Vive aca y no en el render para que el gate `ground-catcher` ejercite exactamente la
    ''' cuenta que corre en el frame. Un gate que re-implementa la formula que quiere verificar solo
    ''' comprueba que sabe copiar.</para></summary>
    Friend Sub GroundQuadFromFootprint(fpMin As Vector3, fpMax As Vector3, groundZ As Single,
                                       ByRef center As Vector3, ByRef half As Vector2)
        center = New Vector3((fpMin.X + fpMax.X) * 0.5F, (fpMin.Y + fpMax.Y) * 0.5F, groundZ)
        half = New Vector2((fpMax.X - fpMin.X) * 0.5F, (fpMax.Y - fpMin.Y) * 0.5F) * GroundQuadMargin
        ' PISO POSITIVO EN LOS DOS EJES. Una escena plana en un eje (una sola shape degenerada, o un plano)
        ' da semi-extension 0, y entonces el quad no dibuja nada — pero recien DESPUES de que el pase de
        ' profundidad ancho ya corrio y de dejar el programa del suelo bindeado. ⛔ Y el gate NO lo ve: divide
        ' por esa semi-extension, la comparacion da NaN, y NaN > 0.8 es False ⇒ verde.
        half.X = Math.Max(half.X, 0.0001F)
        half.Y = Math.Max(half.Y, 0.0001F)
    End Sub

    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Function IsFinite(v As Vector3) As Boolean
        Return Not (Single.IsNaN(v.X) OrElse Single.IsNaN(v.Y) OrElse Single.IsNaN(v.Z) OrElse
                    Single.IsInfinity(v.X) OrElse Single.IsInfinity(v.Y) OrElse Single.IsInfinity(v.Z))
    End Function

End Module


''' <summary>El FBO de profundidad y su textura. Solo recursos GL + ciclo de vida; el encuadre lo
''' resuelve <see cref="ShadowMapMath"/> y el dibujo lo hace PreviewModel (que es quien tiene las mallas).
''' <para>Sin color attachment: <c>DrawBuffer(None)</c> + <c>ReadBuffer(None)</c>, o el FBO queda
''' incompleto en algunos drivers.</para></summary>
Friend Class ShadowMapTarget
    Implements IDisposable

    Private _fbo As Integer
    ''' <summary>Which allocation holds the map (never 0 once allocated; a texture name can come back after a release).</summary>
    Friend ReadOnly Property StorageSerial As Long
        Get
            Return _storageSerial
        End Get
    End Property
    Private _storageSerial As Long
    Private Shared _storages As Long
    Private _tex As Integer
    Private _size As Integer
    Private _layers As Integer
    ''' <summary>16 bits de profundidad (el <c>media</c> de <see cref="Ensure"/>): parte de la clave del cache, como el lado y las
    ''' capas. Sin esto, un pedido con otra precision devolvia la textura vieja.</summary>
    Private _media As Boolean
    ''' <summary>Una vista por capa (glTextureView, GL 4.3 8.18): un TEXTURE_2D_ARRAY de UNA capa sobre la capa i, creada con la
    ''' textura. Es lo que el receptor de Fallout 4 liga como su t5 (el Texture2DArray del DS de la cascada, re.md 2.3): el
    ''' programa del juego indexa la cascada como coordenada de capa, y la capa de cada luz del rig es la cascada 0 de su vista.</summary>
    Private _views As Integer() = Array.Empty(Of Integer)()
    ''' <summary>One view per light over its <c>_splits</c> consecutive layers (its sun splits): what an engine receiver binds as its
    ''' cascades (SSE's mask t4, FO4's sun t5), the split index picking the layer. Made with the texture (GL 4.3 8.18).</summary>
    Private _splitViews As Integer() = Array.Empty(Of Integer)()
    Private _splits As Integer = 1
    ''' <summary>The layers one light takes in the array: its splits, then what else it has (the focus map, EngineSunBox.FocusFit).</summary>
    Private _stride As Integer = 1
    ''' <summary>Que capa esta attacheada al FBO ahora mismo. -1 = ninguna (recien creado o liberado).
    ''' Tiene que resetearse en <see cref="Release"/> Y quedar en 0 despues del attach de
    ''' <see cref="Ensure"/>: si mintiera, <see cref="BindForWrite"/> saltearia el attach y el pase
    ''' escribiria la profundidad de una luz ENCIMA de la capa de otra.</summary>
    Private _capaAttachada As Integer = -1
    ''' <summary>La ultima combinacion (lado, capas) con la que <see cref="Ensure"/> fallo, para no
    ''' reintentarla en cada frame. -1/-1 = no hay ninguna. Ver el comentario de Ensure.</summary>
    Private _falloSize As Integer = -1
    Private _falloLayers As Integer = -1
    Private _falloMedia As Boolean

    Friend ReadOnly Property Texture As Integer
        Get
            Return _tex
        End Get
    End Property

    Friend ReadOnly Property Size As Integer
        Get
            Return _size
        End Get
    End Property

    Friend ReadOnly Property Layers As Integer
        Get
            Return _layers
        End Get
    End Property

    ''' <summary>La vista de UNA capa de <paramref name="layer"/> (ver <c>_views</c>); 0 fuera de rango.</summary>
    Friend Function LayerView(layer As Integer) As Integer
        Return If(layer >= 0 AndAlso layer < _views.Length, _views(layer), 0)
    End Function

    ''' <summary>The last layer of light <paramref name="capa"/>: its focus map (with two layers a light, the second split's when no pixel reads that split).</summary>
    Friend Function FocusLayer(capa As Integer) As Integer
        Return capa * _stride + _stride - 1
    End Function

    ''' <summary>The first layer of light <paramref name="capa"/> (split 0).</summary>
    Friend Function FirstLayer(capa As Integer) As Integer
        Return capa * _stride
    End Function

    ''' <summary>The view of light <paramref name="capa"/>'s split layers (see <c>_splitViews</c>); 0 out of range.</summary>
    Friend Function SplitsView(capa As Integer) As Integer
        Return If(capa >= 0 AndAlso capa < _splitViews.Length, _splitViews(capa), 0)
    End Function

    ''' <summary>Cuantas veces se creo la textura desde que arranco el proceso. **ES UN INSTRUMENTO**, no
    ''' un estado del render: nadie lo lee para decidir nada.
    ''' <para>EXISTE PORQUE LA AFIRMACION QUE HAY QUE PROBAR ES NEGATIVA: "orbitar no recrea nada". Eso no
    ''' se puede ver en un pixel ni medir en un A/B de imagen —el frame sale igual se haya recreado o no—,
    ''' y en ms se pierde adentro del ruido. Lo unico que lo demuestra es CONTAR. El arnes barre la camara
    ''' por el rango que hacia cruzar las dos fronteras de potencia de dos y exige que este contador no se
    ''' mueva; sin el, el arreglo del churn seria una afirmacion sin gate, que es como se cuela una
    ''' regresion que nadie ve hasta que alguien se queja de tirones.</para>
    ''' <para>Un Integer compartido alcanza: el pase de sombra corre en el hilo de GL y nada mas lo toca.</para>
    ''' <para>ES <c>Shared</c>, asi que SUMA LOS DOS TARGETS (el del personaje y el del receptor de suelo).
    ''' Un arranque con el suelo prendido cuenta 2, no 1. El check tiene que afirmar que no se MUEVE, no un
    ''' valor absoluto.</para>
    ''' <para>ESTO VIAJA EN EL BINARIO QUE SE DISTRIBUYE, contra la regla de que los self-tests no viajan
    ''' — y es a proposito. La regla tiene su excepcion declarada: lo que depende del rig AJENO (driver, GPU)
    ''' no puede ser un gate de build y necesita medirse en el proceso real. Lo que viaja es UN incremento en
    ''' el camino de creacion de una textura, que ocurre cero veces por frame en regimen; la LOGICA del check
    ''' vive en Tools/ShadowGate y no se distribuye.</para></summary>
    Friend Shared Property VecesRecreada As Integer

    Friend ReadOnly Property Ready As Boolean
        Get
            Return _fbo > 0 AndAlso _tex > 0
        End Get
    End Property

    ''' <summary>(Re)crea el target si cambio el tamano o la cantidad de capas. Devuelve False si el FBO
    ''' no queda completo — el caller tiene que degradar a "sin sombras", NO dibujar igual.
    ''' <para>ES UN <c>TEXTURE_2D_ARRAY</c> Y NO N TEXTURAS SUELTAS, por tres razones medidas:
    ''' (1) las unidades de textura son un recurso escaso —el render ya usa 0..8 y 10, y quedan 11-13 y
    ''' 15— y cuatro luces con receptor de suelo pedirian OCHO; con el array son dos (14 y 15).
    ''' (2) todas las capas comparten tamano, filtro, bias y borde POR CONSTRUCCION: el extent de
    ''' <c>ShadowMapMath.Fit</c> sale de la esfera envolvente, que es invariante a la rotacion, asi que
    ''' <c>TexelWorld</c> y <c>DepthRange</c> son identicos para las cuatro luces y lo unico que cambia
    ''' es la ViewProj. (3) la capa es una COORDENADA del sampler, no un indice de sampler: no hay
    ''' indexado dinamico de samplers, que es la trampa que tendria la version con N texturas.
    ''' Un ATLAS 2x2 en una sola textura 2D estaba descartado por correctitud: el kernel de PCF cruza
    ''' el borde del tile y lee la profundidad del vecino.</para></summary>
    ''' <param name="media">16 bits de profundidad en vez de 24 (que el driver guarda en 32) ⇒ **la MITAD de
    ''' VRAM**. La justificacion medida vive en <see cref="PreviewShadowSettings.Depth16"/>, que es de donde
    ''' sale el valor.
    ''' <para>Hoy lo pasan LOS DOS arrays con el mismo valor; el parametro existe para poder volver atras uno
    ''' solo. ⚠️ Separarlos hace que el mapa del personaje y el del suelo cuanticen distinto, y el borde donde
    ''' se tocan es justo la banda de PCF.</para></param>
    ''' <param name="splits">The layers of one light (its sun splits): the views <see cref="SplitsView"/> group them.</param>
    ''' <param name="stride">The layers of one light, its splits and its focus map (0: only its splits).</param>
    Friend Function Ensure(size As Integer, layers As Integer, Optional media As Boolean = False, Optional splits As Integer = 1, Optional stride As Integer = 0) As Boolean
        If stride = 0 Then stride = splits
        If size <= 0 OrElse layers <= 0 OrElse splits <= 0 OrElse stride < splits OrElse layers Mod stride <> 0 Then Return False
        If _fbo > 0 AndAlso _tex > 0 AndAlso _size = size AndAlso _layers = layers AndAlso _media = media AndAlso _splits = splits AndAlso _stride = stride Then Return True
        ' NO SE REINTENTA UNA COMBINACION QUE YA FALLO. Sin esto, una reserva que no entra en la placa
        ' se reintenta ENTERA EN CADA FRAME: GenTexture + TexImage3D + GenFramebuffer +
        ' CheckFramebufferStatus + DeleteTexture + una linea de log, decenas de veces por segundo mientras
        ' el usuario arrastra la camara. Se ve como un cuelgue, y el log dice "FBO incompleto", que no
        ' apunta a la causa real (no entra en VRAM).
        ' Y NO ES TEORICO: la reserva es lado^2 x 2 (D16) x CAPAS (ShadowMapMath.CharacterLayersPerLight por luz: las dos divisiones del
        ' sol y la del foco) mas el array del suelo (una por luz); con MaxMapSize = 4096, las cuatro luces casteando y el foco son
        ' 384 MiB + 128 MiB del suelo (8192 ya no se acepta: user decision 6-nov-2026).
        ' El centinela se limpia solo en cuanto cambia el pedido, asi que bajar la calidad o destildar una
        ' luz vuelve a intentar en el frame siguiente.
        ' PERO SOBREVIVE A UN CICLO DE APAGAR/PRENDER con los MISMOS (lado, capas): `Release()` no lo
        ' toca, y el camino de apagado pasa justo por ahi. O sea que si el usuario libera VRAM y vuelve a
        ' tildar "Cast shadows" sin cambiar nada mas, sigue sin reintentar. Es deliberado: limpiarlo en
        ' `Release()` seria el arreglo obvio y el equivocado, porque el propio camino de FALLO llama a
        ' SoltarMapasDeSombra() -> Release() en cada frame, y con eso vuelve exactamente la tormenta de
        ' reintentos que este centinela existe para cortar. La salida es cambiar la calidad o una casilla de
        ' luz, que es justo lo que dice el log.
        If size = _falloSize AndAlso layers = _falloLayers AndAlso media = _falloMedia Then Return False
        Release()

        ' Instrumento del arnes, no logica: ver VecesRecreada. Se incrementa donde REALMENTE se paga el
        ' costo (crear la textura + el FBO), no en la entrada del metodo, que sale antes por el fast-path.
        VecesRecreada += 1
        ' ALMACENAMIENTO INMUTABLE (TexStorage3D, core 4.2): glTextureView exige una textura inmutable (GL 4.3 8.18:
        ' INVALID_OPERATION si TEXTURE_IMMUTABLE_FORMAT es FALSE). Un solo nivel, como el TexImage3D de antes.
        Dim fmt = If(media, SizedInternalFormat.DepthComponent16, SizedInternalFormat.DepthComponent24)
        _storages += 1L : _storageSerial = _storages
        _tex = Gl43.CreateTexture(TextureTarget.Texture2DArray)
        Gl43.TexStorage3D(_tex, TextureTarget3d.Texture2DArray, 1, fmt, size, size, layers)
        GL.BindTexture(TextureTarget.Texture2DArray, _tex)
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, CInt(TextureMinFilter.Linear))
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, CInt(TextureMagFilter.Linear))
        ' CLAMP_TO_BORDER + borde 1.0 => todo lo que cae FUERA del mapa lee "sin ocluir". Con CLAMP_TO_EDGE
        ' el borde del mapa se estira y proyecta una sombra falsa por toda la escena. En un array el wrap
        ' aplica a S y T; la tercera coordenada es la capa y no se filtra.
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, CInt(TextureWrapMode.ClampToBorder))
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, CInt(TextureWrapMode.ClampToBorder))
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureBorderColor, New Single() {1.0F, 1.0F, 1.0F, 1.0F})
        ' Modo comparacion: el sampler2DArrayShadow del fragment devuelve el PCF por hardware.
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureCompareMode, CInt(TextureCompareMode.CompareRefToTexture))
        GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureCompareFunc, CInt(All.Lequal))
        GL.BindTexture(TextureTarget.Texture2DArray, 0)
        ' Las vistas por capa (nombres nuevos sin ligar: glTextureView los exige asi, GL 4.3 8.18). Su muestreo lo pone el sampler
        ' que liga el lector (Fo4DeferredTargets: el s5 del juego), no estos parametros.
        ReDim _views(layers - 1)
        For i = 0 To layers - 1
            _views(i) = GL.GenTexture()
            GL.TextureView(_views(i), TextureTarget.Texture2DArray, _tex, CType(fmt, PixelInternalFormat), 0, 1, i, 1)
        Next
        ReDim _splitViews(layers \ stride - 1)
        For i = 0 To _splitViews.Length - 1
            _splitViews(i) = GL.GenTexture()
            GL.TextureView(_splitViews(i), TextureTarget.Texture2DArray, _tex, CType(fmt, PixelInternalFormat), 0, 1, i * stride, splits)
        Next
        _splits = splits
        _stride = stride

        Dim prevFbo As Integer = GL.GetInteger(GetPName.FramebufferBinding)
        _fbo = GL.GenFramebuffer()
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo)
        ' Se attachea la capa 0 solo para poder verificar completeness aca: el pase re-attachea la capa
        ' que va a escribir antes de cada dibujo (BindForWrite). El completeness no depende de la capa.
        GL.FramebufferTextureLayer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, _tex, 0, 0)
        _capaAttachada = 0
        GL.DrawBuffer(DrawBufferMode.None)
        GL.ReadBuffer(ReadBufferMode.None)
        Dim status = GL.CheckFramebufferStatus(FramebufferTarget.Framebuffer)
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, prevFbo)

        If status <> FramebufferErrorCode.FramebufferComplete Then
            Logger.Log($"[SHADOW] FBO incompleto ({status}) con size={size} layers={layers} " &
                       $"({CLng(size) * size * 4L * layers \ (1024L * 1024L)} MB): sombras desactivadas. " &
                       "No se reintenta con estos valores hasta que cambien (calidad o cantidad de luces).")
            Release()
            _falloSize = size
            _falloLayers = layers
            _falloMedia = media
            Return False
        End If

        _size = size
        _layers = layers
        _media = media
        _falloSize = -1
        _falloLayers = -1
        Return True
    End Function

    ''' <summary>Bindea el FBO apuntando a UNA capa y deja el viewport en el tamano del mapa. NO consulta
    ''' el estado previo: el caller lo captura UNA vez antes del primer mapa y lo restaura despues del
    ''' ultimo, asi que un glGet por pase seria un resultado que se descarta. Y los glGet de framebuffer
    ''' son justo los que fuerzan a varios drivers a vaciar la lista de comandos diferida.
    ''' <para>NO se re-verifica completeness por capa: cambiar de capa dentro del mismo array no puede
    ''' volver incompleto un FBO que ya lo estaba, y ese <c>CheckFramebufferStatus</c> por capa seria un
    ''' punto de sincronizacion con el driver por luz y por frame.</para></summary>
    ''' <param name="viewport">Lado del area que se dibuja, en texeles. Menor que <see cref="Size"/> cuando
    ''' la capa se reservo mas grande de lo que necesita — ver ShadowMapMath.UvScaleDeCapa. El resto de la
    ''' capa lo deja el Clear del pase en profundidad 1.0 = nada ocluye.</param>
    Friend Sub BindForWrite(layer As Integer, viewport As Integer)
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo)
        ' EL ATTACH SOLO SI LA CAPA CAMBIO. Cambiar un attachment es de las llamadas que fuerzan
        ' revalidacion del FBO en varios drivers — la misma clase de costo que este mismo metodo se toma el
        ' trabajo de evitar mas abajo rechazando un glGet y un CheckFramebufferStatus por capa. Re-attachear
        ' incondicionalmente costaba una revalidacion por capa y por frame, y en el caso POR DEFAULT (una
        ' sola luz, siempre la capa 0) las 60 del segundo eran todas redundantes.
        If layer <> _capaAttachada Then
            GL.FramebufferTextureLayer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, _tex, 0, layer)
            _capaAttachada = layer
        End If
        ' EL VIEWPORT VA DESDE (0,0) Y ES CUADRADO. El encuadre de la luz mapea su NDC a [0,1] de la
        ' region logica, y la escala de UV del fragment asume justo eso: origen en la esquina y lado
        ' igual en los dos ejes. Centrar la region, o usar lados distintos, obliga a subir un offset
        ' ademas de la escala y el sintoma seria una sombra corrida media pantalla.
        GL.Viewport(0, 0, viewport, viewport)
    End Sub

    Friend Sub Release()
        If _fbo > 0 Then
            Try : GL.DeleteFramebuffer(_fbo) : Catch : End Try
            _fbo = 0
        End If
        For Each v In _views
            If v > 0 Then
                Try : GL.DeleteTexture(v) : Catch : End Try
            End If
        Next
        _views = Array.Empty(Of Integer)()
        For Each v In _splitViews
            If v > 0 Then
                Try : GL.DeleteTexture(v) : Catch : End Try
            End If
        Next
        _splitViews = Array.Empty(Of Integer)()
        _splits = 1
        If _tex > 0 Then
            Try : GL.DeleteTexture(_tex) : Catch : End Try
            _tex = 0
        End If
        _size = 0
        _layers = 0
        _media = False
        _capaAttachada = -1
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Release()
        GC.SuppressFinalize(Me)
    End Sub

End Class


''' <summary>El quad del receptor de suelo. Dos triangulos y nada mas: toda la logica esta en el
''' fragment (ver <see cref="GroundShadowShaderSource"/>).
''' <para>Se dibuja DESPUES de opaco/cutout/decal y ANTES de blended: asi el personaje lo tapa por
''' depth-test donde corresponde, y lo blended (pelo alpha-blend, ojos) compone encima. Con
''' <c>DepthMask(False)</c>, porque un plano gigante escribiendo profundidad arruinaria el orden del
''' pase blended que viene despues.</para></summary>
Friend Class GroundShadowQuad
    Implements IDisposable

    Private _vao As Integer
    Private _vbo As Integer

    ''' <summary>Quad unitario en XY, dos triangulos. Las coordenadas van de -1 a 1 y el vertex shader las
    ''' escala; asi el buffer nunca cambia aunque la escena si.</summary>
    Private Shared ReadOnly Corners As Single() = {
        -1.0F, -1.0F, 1.0F, -1.0F, 1.0F, 1.0F,
        -1.0F, -1.0F, 1.0F, 1.0F, -1.0F, 1.0F}

    Private Sub EnsureBuffers()
        If _vao > 0 Then Return
        _vao = GL.GenVertexArray()
        _vbo = GL.GenBuffer()
        GL.BindVertexArray(_vao)
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vbo)
        GL.BufferData(BufferTarget.ArrayBuffer, Corners.Length * 4, Corners, BufferUsageHint.StaticDraw)
        GL.EnableVertexAttribArray(0)
        GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, False, 0, 0)
        GL.BindVertexArray(0)
        GL.BindBuffer(BufferTarget.ArrayBuffer, 0)
    End Sub

    ''' <param name="viewProj">`view * projection` de la CAMARA, en la convencion del render.</param>
    ''' <param name="center">Centro del quad en mundo (con Z = el plano del suelo).</param>
    ''' <param name="half">Semi-extensiones en X e Y, en unidades de mundo.</param>
    ''' <summary>Dibuja el receptor. <paramref name="half"/> son las semi-extensiones EN X e Y por
    ''' separado, no un radio.
    ''' <para>⛔ NO PASAR UN ESCALAR, Y MENOS <c>LightFit.Radius</c>: es la media diagonal de la esfera
    ''' envolvente 3D, o sea que mete la ALTURA de la escena en el tamano de un quad que vive en el plano XY,
    ''' y RECORTA LA CABEZA. Con el preset Studio (key a 25,88 grados) un cuerpo de 180 u proyecta una sombra
    ''' de ~430 u: la punta cae a 0,90 del radio, el desvanecido arranca en 0,72 y la sombra de la CABEZA se
    ''' dibuja al ~28 %, apagandose antes de terminar — el mismo sintoma que ExpandForGroundShadow existe
    ''' para evitar, reintroducido dos capas mas abajo.</para>
    ''' <para>La huella es MUY anisotropa (~430 x 100 en ese mismo caso): un solo numero no puede
    ''' describirla sin sobrar en un eje y faltar en el otro.</para></summary>
    Friend Sub Render(shader As Shader_Base_Class, viewProj As Matrix4, center As Vector3, half As Vector2)
        If shader Is Nothing OrElse half.X <= 0.0F OrElse half.Y <= 0.0F Then Exit Sub
        EnsureBuffers()
        If _vao = 0 Then Exit Sub

        shader.Use()
        shader.SetMatrix4("matViewProj", viewProj)
        shader.SetVector3("uGroundCenter", center)
        shader.SetVector2("uGroundHalf", half)

        GL.Enable(EnableCap.DepthTest)
        GL.DepthFunc(DepthFunction.Lequal)
        GL.DepthMask(False)
        ' El receptor comparte el plano exacto del piso. Se rasteriza como decal y se acerca
        ' apenas en depth, sin mover su posicion fisica ni separarlo del contacto de los pies.
        GL.Enable(EnableCap.PolygonOffsetFill)
        GL.PolygonOffset(-0.4F, -3.0F)
        GL.Enable(EnableCap.CullFace)
        GL.CullFace(TriangleFace.Back)
        GL.Enable(EnableCap.Blend)
        ' MULTIPLICATIVO: resultado = destino x fuente. Ver el doc del fragment.
        GL.BlendFunc(BlendingFactor.Zero, BlendingFactor.SrcColor)

        GL.BindVertexArray(_vao)
        GL.DrawArrays(PrimitiveType.Triangles, 0, 6)
        GL.BindVertexArray(0)

        GL.Disable(EnableCap.Blend)
        GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha)
        GL.Disable(EnableCap.PolygonOffsetFill)
        GL.DepthMask(True)
        GL.CullFace(TriangleFace.Back)
    End Sub

    Friend Sub Release()
        If _vbo > 0 Then
            Try : GL.DeleteBuffer(_vbo) : Catch : End Try
            _vbo = 0
        End If
        If _vao > 0 Then
            Try : GL.DeleteVertexArray(_vao) : Catch : End Try
            _vao = 0
        End If
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Release()
        GC.SuppressFinalize(Me)
    End Sub

End Class

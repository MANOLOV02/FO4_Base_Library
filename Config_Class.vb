' Version Uploaded of Fo4Library 3.2.0
Imports System.IO
Imports System.Numerics
Imports System.Text.Json
Imports FO4_Base_Library.RecalcTBN
Public Class Config_App
    Public Structure CameraSettings
        Public Property ResetAngles As Boolean
        Public Property ResetZoom As Boolean
        Public Property FreezeCamera As Boolean
    End Structure
    ' BuildSettings struct moved to WM_Config
    Public Structure RenderGridSettings
        Public Property Size As Single
        Public Property Enabled As Boolean
        Public Property StepSize As Single
    End Structure

    Public Property FO4ExePath As String = ""

    ' Estado del memo. Va ANTES del doc para que el resumen quede pegado a la PROPIEDAD: dos
    ' bloques de doc seguidos hacen que el primero se lo lleve el campo y la propiedad quede sin
    ' documentar, que es justo la explicacion que evita que alguien "limpie" el memo.
    Private _dataPathMemoExePropio As String = Nothing
    Private _dataPathMemoExeActual As String = Nothing
    Private _dataPathMemoValido As Boolean = False
    Private _dataPathMemoValor As String = ""

    ''' <summary>Carpeta Data del juego, o "" si el exe configurado no está o no tiene Data al lado.
    '''
    ''' <para><b>MEMOIZADA, y no por prolijidad.</b> Sin el memo esta propiedad hace
    ''' <c>File.Exists</c> + <c>Directory.Exists</c> —dos transiciones al kernel— cada vez que se la
    ''' lee, y hay un camino que la lee POR REFERENCIA de FormID:
    ''' <c>PluginManager.ResolveFormID</c> la pasa como argumento a <c>AllowsHardcodedRange</c>, y VB
    ''' evalúa los argumentos siempre, aunque la rama que lo usa no se tome. MEDIDO en el rig del
    ''' usuario: <b>12-30 µs por lectura</b>, y 60.820 referencias con object id &lt; 0x800 sólo en la
    ''' pasada de los NPC. Mismo patrón que <c>PluginManager.IsVrBuild</c>, memoizado por esta misma
    ''' razón.</para>
    '''
    ''' <para>La clave son las DOS rutas de exe de las que depende la respuesta, guardadas y
    ''' comparadas POR SEPARADO: armar una clave concatenada asignaba un string en cada lectura, y
    ''' una lectura que asigna no es un memo — medido, 3,19 µs por llamada contra los ~10 ns de
    ''' comparar los dos campos. Cambiar de juego o de exe lo recalcula solo, que es la única
    ''' mutación que importa.</para></summary>
    Public ReadOnly Property FO4EDataPath As String
        Get
            ' Hacen falta las dos porque el cuerpo depende de las dos: el valor sale de
            ' `Me.FO4ExePath` y la validación (`Check_FOFolder`) mira `Current.FO4ExePath`. En la
            ' práctica son la misma instancia, pero atar el memo a una sola dejaría una respuesta
            ' pegada si cambiara la otra.
            Dim propio = FO4ExePath
            ' `Current` sin guarda a propósito: `Check_FOFolder`, ocho líneas más abajo, lo
            ' desreferencia igual. Una guarda acá no evitaría nada y haría creer que sí.
            Dim actual = Current.FO4ExePath
            ' ⛔ La lectura de la bandera es VOLÁTIL y la publicación también. Esto lo lee el
            ' `Parallel.For` que parsea los plugins (PluginReader.ReadTES4 → IsLightSlot), así que
            ' hay varios hilos acá a la vez. Sin las dos barreras, el modelo de memoria permite ver
            ' la bandera en verdadero con el valor todavía en su valor inicial: un dataPath vacío
            ' haría que un .esl se clasifique con slot FULL y corra el byte alto de ese plugin y de
            ' todos los completos que vengan después. En x64 no pasa por el orden del procesador —
            ' pero entonces el comentario estaría afirmando una garantía que el código no da.
            ' Comparación ordinal: el memo es una identidad de cadena, no una comparación de rutas.
            If Threading.Volatile.Read(_dataPathMemoValido) AndAlso
               String.Equals(propio, _dataPathMemoExePropio, StringComparison.Ordinal) AndAlso
               String.Equals(actual, _dataPathMemoExeActual, StringComparison.Ordinal) Then
                Return _dataPathMemoValor
            End If
            ' ⛔ SOLO se memoiza el resultado POSITIVO. Cachear el fracaso deja "" pegado a una clave
            ' que no va a cambiar —la ruta del exe es la misma— y no hay forma de invalidarlo sin
            ' reiniciar: la carpeta Data puede aparecer TARDE (el sistema de archivos virtual de un
            ' gestor de mods que engancha después, una unidad de red, archivos bajo demanda), y a
            ' partir de ahí la carga de plugins y el montaje de archives correrían con una ruta
            ' vacía, devolviendo una lista vacía sin un solo error. En una sesión que llega a
            ' parsear algo el resultado es positivo, así que los 60.820 accesos siguen dando en el
            ' memo; lo único que se repite es el caso en que no hay juego.
            If Not Check_FOFolder() Then Return ""
            Dim valor = IO.Path.Combine(IO.Path.GetDirectoryName(FO4ExePath), "Data")
            ' El valor y las claves se publican ANTES de marcar el memo como válido: un lector
            ' concurrente ve "no válido" (y recalcula) o un juego completo, nunca una mezcla.
            _dataPathMemoValor = valor
            _dataPathMemoExePropio = propio
            _dataPathMemoExeActual = actual
            Threading.Volatile.Write(_dataPathMemoValido, True)
            Return valor
        End Get
    End Property
    Public ReadOnly Property DataPath As String
        Get
            Return FO4EDataPath
        End Get
    End Property
    Public ReadOnly Property SkeletonFilePath As String
        Get
            If SkeletonPath = "" Then Return ""
            Return SkeletonPath
        End Get
    End Property
    ' BsPath, SliderSize enum, Bodytipe, BSExePath, OSExePath moved to WM_Config
    Public Enum Game_Enum
        Fallout4 = 0
        Skyrim = 1
    End Enum
    Public Property Game As Game_Enum = Game_Enum.Skyrim
    Public Property SkeletonPath As String = ""

    ' ==========================================================================================
    ' Rutas del juego fijadas A MANO — dos slots por juego, uno por juego
    ' ==========================================================================================
    ' El nombre de la carpeta que el motor usa para Plugins.txt y para los .ini es una constante compilada
    ' dentro del exe, y cada tienda la cambia (la edición de GOG de Skyrim SE usa "Skyrim Special Edition
    ' GOG"). GamePathsResolver la deriva sola para las variantes que están VERIFICADAS; para todo lo demás
    ' —Epic, Microsoft Store, un juego bajo un mod manager— la única respuesta correcta es que la elija el
    ' usuario. Estas cuatro claves son esa elección.
    '
    ' "" = AUTOMÁTICO, y es el default. Un config.json existente no trae las claves ⇒ deserializan a ""
    '    ⇒ resolución automática. Cero migración y cero cambio de comportamiento para quien ya funciona.
    ' ≠ "" = pisado por el usuario: GANA SIEMPRE y ni siquiera se toca el disco para comprobarlo.
    ' POR JUEGO, como el rig de luces y las sombras (ver Setting_LightRig_* y ActiveLights()). Alguien que
    '    alterna FO4 y Skyrim tiene DOS load orders reales y distintos; un slot único haría que configurar
    '    uno destruyera el otro en silencio.
    ' NO se persiste el valor AUTOMÁTICO, sólo el pisado. Guardar el derivado lo dejaría podrido en cuanto
    '    el usuario mueva el juego, y volveríamos a tener una ruta que miente sin que nadie la haya elegido.

    ''' <summary>Ruta COMPLETA del Plugins.txt de Fallout 4 fijada por el usuario. "" = automático.</summary>
    Public Property Setting_PluginsTxtPath_FO4 As String = ""
    ''' <summary>Ruta COMPLETA del Plugins.txt de Skyrim fijada por el usuario. "" = automático.</summary>
    Public Property Setting_PluginsTxtPath_SSE As String = ""
    ''' <summary>CARPETA de los .ini de Fallout 4 fijada por el usuario. "" = automático. Es la carpeta y no
    ''' un archivo porque son tres (Fallout4.ini, Fallout4Custom.ini, Fallout4Prefs.ini).</summary>
    Public Property Setting_GameIniDir_FO4 As String = ""
    ''' <summary>CARPETA de los .ini de Skyrim fijada por el usuario. "" = automático.</summary>
    Public Property Setting_GameIniDir_SSE As String = ""

    ''' <summary>El Plugins.txt fijado a mano para el juego ACTIVO, o "" si va por automático.</summary>
    Public Function ActivePluginsTxtOverride() As String
        Return If(Game = Game_Enum.Skyrim, Setting_PluginsTxtPath_SSE, Setting_PluginsTxtPath_FO4)
    End Function

    ''' <summary>Escribe el slot del juego ACTIVO. "" lo devuelve a automático.</summary>
    Public Sub SetActivePluginsTxtOverride(value As String)
        Dim v = If(value, "").Trim()
        If Game = Game_Enum.Skyrim Then Setting_PluginsTxtPath_SSE = v Else Setting_PluginsTxtPath_FO4 = v
        GamePathsResolver.Invalidate()
    End Sub

    ''' <summary>La carpeta de .ini fijada a mano para el juego ACTIVO, o "" si va por automático.</summary>
    Public Function ActiveGameIniDirOverride() As String
        Return If(Game = Game_Enum.Skyrim, Setting_GameIniDir_SSE, Setting_GameIniDir_FO4)
    End Function

    ''' <summary>Escribe el slot del juego ACTIVO. "" lo devuelve a automático.</summary>
    Public Sub SetActiveGameIniDirOverride(value As String)
        Dim v = If(value, "").Trim()
        If Game = Game_Enum.Skyrim Then Setting_GameIniDir_SSE = v Else Setting_GameIniDir_FO4 = v
        GamePathsResolver.Invalidate()
    End Sub

    ' The executable of each game: the last one its setup window was accepted with (user, 27-dec-2026). <see cref="FO4ExePath"/> stays the one in
    ' use; these two only give it back when the user changes the game.
    ''' <summary>Fallout 4's executable, the last one accepted. "" = none yet.</summary>
    Public Property Setting_ExePath_FO4 As String = ""
    ''' <summary>Skyrim's executable, the last one accepted. "" = none yet.</summary>
    Public Property Setting_ExePath_SSE As String = ""

    ''' <summary>The game an executable is by its file name; Nothing when the name is neither game's.</summary>
    Public Shared Function GameOfExe(exePath As String) As Game_Enum?
        Dim name = IO.Path.GetFileName(If(exePath, ""))
        If name.Contains("fallout4", StringComparison.OrdinalIgnoreCase) Then Return Game_Enum.Fallout4
        If name.Contains("skyrim", StringComparison.OrdinalIgnoreCase) OrElse name.Contains("sse", StringComparison.OrdinalIgnoreCase) Then Return Game_Enum.Skyrim
        Return Nothing
    End Function

    ''' <summary>Is the executable in use, by its name, the other game's?</summary>
    Public Shared Function ExeIsOfTheOtherGame() As Boolean
        Dim g = GameOfExe(Current.FO4ExePath)
        Return g.HasValue AndAlso g.Value <> Current.Game
    End Function

    ''' <summary>The executable remembered for <paramref name="game"/>, "" when there is none.</summary>
    Public Function RememberedExe(game As Game_Enum) As String
        Return If(If(game = Game_Enum.Skyrim, Setting_ExePath_SSE, Setting_ExePath_FO4), "")
    End Function

    ''' <summary>Remembers the executable in use for the game in use. Called when a setup window was accepted and what it checks passed
    ''' (LoadOrderPreflight_Form with its load done; Wardrobe Manager's Config_Form uses <see cref="RememberExeOf"/>). An executable of the other game,
    ''' by its name, is not remembered: it would come back on the next change of game.</summary>
    Public Shared Sub RememberExe()
        If Not Check_FOFolder() OrElse ExeIsOfTheOtherGame() Then Return
        Current.RememberExeOf(Current.Game, Current.FO4ExePath)
    End Sub

    ''' <summary>An executable already known to be good for <paramref name="game"/> (<see cref="RememberExe"/>; Config_Form, for a game left valid in its
    ''' window that is not the one in use).</summary>
    Public Sub RememberExeOf(game As Game_Enum, exe As String)
        If game = Game_Enum.Skyrim Then Setting_ExePath_SSE = exe Else Setting_ExePath_FO4 = exe
    End Sub

    ' The skeleton of each game (user, 27-dec-2026), as the executables: <see cref="SkeletonPath"/> is the one in use.
    ''' <summary>Fallout 4's skeleton, the last one accepted. "" = none yet.</summary>
    Public Property Setting_SkeletonPath_FO4 As String = ""
    ''' <summary>Skyrim's skeleton, the last one accepted. "" = none yet.</summary>
    Public Property Setting_SkeletonPath_SSE As String = ""

    ''' <summary>The skeleton remembered for <paramref name="game"/>, "" when there is none.</summary>
    Public Function RememberedSkeleton(game As Game_Enum) As String
        Return If(If(game = Game_Enum.Skyrim, Setting_SkeletonPath_SSE, Setting_SkeletonPath_FO4), "")
    End Function

    Public Sub RememberSkeletonOf(game As Game_Enum, path As String)
        If game = Game_Enum.Skyrim Then Setting_SkeletonPath_SSE = path Else Setting_SkeletonPath_FO4 = path
    End Sub

    ''' <summary>The game the paths in use are of: the one of the executable's name, or the game in use.</summary>
    Public Shared Function GameOfThePathsInUse() As Game_Enum
        Return If(GameOfExe(Current.FO4ExePath), Current.Game)
    End Function

    ''' <summary>A config.json from before these keys: the executable in use, when it is valid, and its skeleton are the remembered ones of their
    ''' game. In memory: they are written with the next save.</summary>
    Friend Shared Sub SeedRememberedPaths()
        If Not Check_FOFolder() Then Return
        Dim g = GameOfThePathsInUse()
        If Current.RememberedExe(g) = "" Then Current.RememberExeOf(g, Current.FO4ExePath)
        If Current.RememberedSkeleton(g) = "" Then Current.RememberSkeletonOf(g, If(Current.SkeletonPath, ""))
    End Sub

    ''' <summary>The folder a Browse of the executable opens in: the remembered one's of the game in use, or that of
    ''' <paramref name="shown"/>; "" when neither exists.</summary>
    Public Shared Function FolderToBrowseExe(shown As String) As String
        For Each p In {Current.RememberedExe(Current.Game), If(shown, "")}
            Dim dir = If(p = "", "", IO.Path.GetDirectoryName(p))
            If Not String.IsNullOrEmpty(dir) AndAlso IO.Directory.Exists(dir) Then Return dir
        Next
        Return ""
    End Function
    ' BSAFiles, BSAFiles_Clonables, Allowed_To_Clone, and all WM-only settings moved to WM_Config
    ''' <summary>The box «Single bone skinning». Read it only through <see cref="SingleBoneSkinningEfectivo"/>.</summary>
    Public Property Setting_SingleBoneSkinning As Boolean = False

    ''' <summary>Does this app have the view of one bone? Declared by the host before its <see cref="LoadConfig"/>, as
    ''' <see cref="DefaultDrawHiddenSegments"/>: NPC Manager False (it always draws with every bone; user decision 25-dec-2026); an app that
    ''' declares nothing has it (Wardrobe Manager, Nif Explorer). The dialog's box is enabled by it.</summary>
    Public Shared Property SingleBoneViewAvailable As Boolean = True

    ''' <summary>The box's tooltip, by <see cref="SingleBoneViewAvailable"/>.</summary>
    Public Shared Function SingleBoneTip() As String
        Return If(SingleBoneViewAvailable, "Draw each shape rigid, with its first bone at rest: the pose is ignored.",
                  "Single bone skinning is not available in this app: characters are always drawn with all their bones.")
    End Function

    ''' <summary>The one reading of <see cref="Setting_SingleBoneSkinning"/>: what the user chose, or False in an app without the view (a
    ''' config.json that holds True draws with every bone and shows the box unchecked). Read by the preview's model, the dialog and
    ''' Wardrobe Manager's build.</summary>
    Public Shared Function SingleBoneSkinningEfectivo() As Boolean
        Return SingleBoneViewAvailable AndAlso Current IsNot Nothing AndAlso Current.Setting_SingleBoneSkinning
    End Function

    ''' <summary>The box «Render effects / art objects» (user decisions of 1-jan-2027): one value for every view of the app, on unless the user turns it off. Read it only through <see cref="RenderEffectsEfectivo"/>; written by
    ''' <see cref="SetRenderEffects"/>.</summary>
    Public Property Setting_RenderEffects As Boolean = True

    ''' <summary>Does this app draw characters with what the game hangs on them? Declared by the host before its <see cref="LoadConfig"/>, as <see cref="SingleBoneViewAvailable"/>: NPC Manager True; an app that declares
    ''' nothing has none (Wardrobe Manager, Nif Explorer): the box is shown disabled, and hides nothing.</summary>
    Public Shared Property ActorEffectsAvailable As Boolean = False

    ''' <summary>The box's tooltip, in the preview's menu and in the lights window, by <see cref="ActorEffectsAvailable"/>.</summary>
    Public Shared Function RenderEffectsTip() As String
        Return If(ActorEffectsAvailable, "What the game hangs on a character: glows and flames, such as a glowing ghoul's halo or a ghost's glow, and also objects, such as a blood bug's abdomen or a behemoth's cart. Off hides all of it, in every view.",
                  "Render effects / art objects is not available in this app: it shows models, not characters with what the game hangs on them.")
    End Function

    ''' <summary>The one reading of <see cref="Setting_RenderEffects"/>, each time something is drawn or told (NifRenderableShape.RenderHide, Nifcontent_Class_Manolo.ShowsActorShader).</summary>
    Public Shared Function RenderEffectsEfectivo() As Boolean
        Return Not ActorEffectsAvailable OrElse Current Is Nothing OrElse Current.Setting_RenderEffects
    End Function

    ''' <summary>«Render effects / art objects» changed: every open view draws again (PreviewControl), and NPC Manager writes its bar again.</summary>
    Public Shared Event RenderEffectsChanged()

    ''' <summary>The one writing of <see cref="Setting_RenderEffects"/>: the preview's menu, the lights window and its Reset.</summary>
    Public Shared Sub SetRenderEffects(value As Boolean)
        If Current.Setting_RenderEffects = value Then Return
        Current.Setting_RenderEffects = value
        RaiseEvent RenderEffectsChanged()
    End Sub

    Public Property Setting_GPUSkinning As Boolean = True

    ' ==========================================================================================
    ' FÍSICA HAVOK (cloth de BSClothExtraData). FO4 únicamente: Skyrim no tiene ese sistema.
    ' ==========================================================================================
    ''' <summary>⭐ Interruptor de la física de tela. False (default) = el render es idéntico al de
    ''' antes de que existiera el módulo: la capa `PhysicsDeltaTransform` del hueso queda en Nothing y
    ''' componer con Nothing es no-op. Se aplica a `Havok.Physics.HavokPhysicsSettings.Enabled`.</summary>
    Public Property Setting_HavokPhysics As Boolean = False
    ''' <summary>0 = Off · 1 = DeformOnly (sin integración; no puede explotar) · 2 = FullSimulation.</summary>
    Public Property Setting_HavokPhysicsMode As Integer = 2

    ''' <summary>
    ''' Vuelca las tres claves de config al módulo estático de física. Idempotente y barata; llamarla
    ''' cuando se carga o se cambia la config. Vive acá y no en el módulo de física para que la
    ''' librería de render no dependa del config: el módulo es una perilla, el config es su persistencia.
    ''' </summary>
    Public Sub ApplyHavokPhysicsSettings()
        ' ⛔ EL GATE DE JUEGO VA ACÁ, y en un solo lugar. Sin él la ley "FO4 únicamente" era un
        ' comentario que nadie aplicaba: `config.json` es COMPARTIDO entre los dos juegos y `Game`
        ' viene en Skyrim por defecto. Y `IRenderableShape.HasPhysics` de Wardrobe Manager devuelve
        ' True para sliders de SSE que sólo tienen XML de HDT-SMP (OSP_Clases: "SSE can have
        ' BSClothExtraData AND/OR sidecar HDT-SMP XML"), así que esas shapes entraban igual al motor
        ' de cloth de FO4 — pagando el scan de bloques por shape y por frame, y corriendo el solver
        ' equivocado si el NIF traía un BSClothExtraData portado.
        ' Havok Cloth es EXCLUSIVO de FO4: SkyrimSE.exe no declara ni una sola clase hcl (medido).
        ' ⛔⛔ SOLO EN DEBUG, AUNQUE EL FLAG ESTE PERSISTIDO.
        ' La fisica de cloth esta EN DESARROLLO y la app SE DISTRIBUYE. `Setting_HavokPhysics` vive en
        ' config.json como cualquier otra perilla, asi que un config con la fisica prendida viajaria
        ' con el usuario y le cambiaria el render de una build publicada.
        ' ⛔ EL CONTRATO, dicho por el usuario el 2026-09-04: en Release **NO SE EJECUTA NUNCA y NO CUESTA
        ' PERFORMANCE**. Que el codigo este incluido en el binario ESTA BIEN.
        ' ⛔⛔ ACA DECIA "El compilador la saca del binario de Release: no es una perilla en runtime, no
        ' esta", Y ERA FALSO. El `#If DEBUG` de abajo protege LA ASIGNACION de `Enabled`, no la presencia
        ' de los tipos: el .vbproj solo excluye `Shared/**`, no `Havok/Physics/**`, asi que las clases del
        ' solver SI viajan en el DLL de Publish. La afirmacion no cambiaba nada del comportamiento, pero
        ' mandaba a cualquiera que la leyera a auditar un contrato que no era el real.
        ' LO QUE SIGUE ABIERTO, y es la mitad que el contrato SI exige: `HclClothPackageParser.vb:259`
        ' recorre `Havok.Motor.Declarado.OperadoresQueEjecuta` SIN condicional (ese archivo no tiene ni un
        ' `#If DEBUG`), asi que hay que trazar si ese camino se alcanza en Release y que cuesta.
        ' Con esto apagado, `Render` ni siquiera arma el diccionario de instancias por frame.
#If DEBUG Then
        Havok.Physics.HavokPhysicsSettings.Enabled = Setting_HavokPhysics AndAlso Game = Game_Enum.Fallout4
#Else
        Havok.Physics.HavokPhysicsSettings.Enabled = False
#End If
        ' ⛔ EL TECHO SALE DEL ENUM, NO DE UN NÚMERO A MANO. Acá decía `Math.Min(2, …)`, de cuando el
        ' enum terminaba en `FullSimulation`. Al agregarse `MotorCanonico = 3` el recorte lo devolvió
        ' a 2 EN SILENCIO: el arnés de física pedía el motor canónico, corría el viejo, y el A/B daba
        ' "idénticos" — la conclusión más creíble y la más falsa. Un techo escrito a mano al lado de
        ' un enum que crece es una medición falsa esperando.
        Havok.Physics.HavokPhysicsSettings.Mode =
            CType(Math.Max(0, Math.Min(Havok.Physics.RangoDeModo.Maximo, Setting_HavokPhysicsMode)),
                  Havok.Physics.HavokPhysicsMode)
    End Sub
    ''' <summary>S5 F4.6: la casilla "Render hidden segments" (D-S5-3, usuario 15-nov-2026): una sola ley, los dos juegos, las tres apps -
    ''' PRENDIDA se dibuja todo, con el aviso de lo que el juego oculta; APAGADA se oculta como el juego (SegmentVisibilityLaw).
    ''' <para><c>Nothing</c> = el usuario nunca la toco: vale el default de la app (<see cref="DefaultDrawHiddenSegments"/>), y la eleccion,
    ''' una vez hecha, se RECUERDA (P-S5-9: "Recordar"; la config es por app, config.json junto al exe). Mismo patron que
    ''' <see cref="Setting_ShowHelperShapes"/>: se resuelve en LECTURA, nunca al cargar.</para>
    ''' <para>⛔ La lee SOLO <see cref="DrawHiddenSegmentsEfectivo"/> (r3 rev-35: en VB un <c>If x</c> sobre un <c>Boolean?</c> compila y toma
    ''' <c>Nothing</c> como False). Es Public porque JsonConfigIO serializa con System.Text.Json las propiedades publicas. ParityGate
    ''' hidden-segments-source lo exige en todas las .vb del repo.</para>
    ''' <para>rev-98 del cierre S5 (P-1 del 14-nov nombra a los selectores: «se dibujan + aviso»; coordinador 25-nov): la casilla guarda UN
    ''' valor POR CLASE DE VISTA (<see cref="HiddenSegmentsView"/>). Esta clave es la de la vista COMPUESTA (las piezas de un actor: NPC
    ''' Manager y sus editores por NpcRenderHost); la de la vista SUELTA es <see cref="Setting_DrawHiddenSegmentsLoose"/>.</para></summary>
    Public Property Setting_DrawHiddenSegments As Boolean? = Nothing

    ''' <summary>rev-98 del cierre S5: la casilla "Render hidden segments" de la vista SUELTA (una forma que ningun actor se puso:
    ''' <c>Not GameAttachLaw.IsActorPiece</c>; Wardrobe Manager, Nif Explorer, los selectores de NPC Manager, Item Sorter, SafeScrap). Su
    ''' inicial es True en toda app (<see cref="LooseViewDefault"/>, P-1: la pieza suelta entera, con aviso). Mismo contrato que la compuesta:
    ''' <c>Nothing</c> = el usuario nunca la toco; la eleccion se recuerda (P-S5-9); la lee SOLO <see cref="DrawHiddenSegmentsEfectivo"/> y
    ''' la escribe SOLO <see cref="SetDrawHiddenSegments"/>.</summary>
    Public Property Setting_DrawHiddenSegmentsLoose As Boolean? = Nothing

    ''' <summary>rev-98 del cierre S5: el inicial de la vista suelta, el mismo en toda app (P-1 del 14-nov: WM, Nif Explorer y selectores
    ''' dibujan todo con el aviso de lo que el juego oculta; Item Sorter y SafeScrap ya iban por la reserva True). No es un default por app:
    ''' ningun host lo declara.</summary>
    Public Const LooseViewDefault As Boolean = True

    ''' <summary>S5 F4.6: el default POR APP de <see cref="Setting_DrawHiddenSegments"/> (la vista COMPUESTA, rev-98), que el HOST que arma
    ''' actores declara antes de su <see cref="LoadConfig"/> (D-S5-3, P-S5-b): NPC Manager False (como el juego). Wardrobe Manager y Nif
    ''' Explorer no lo declaran desde rev-98: no tienen vista compuesta (su vista es suelta y lee <see cref="Setting_DrawHiddenSegmentsLoose"/>).
    ''' Un host que no lo declara vale la reserva True, la conducta de antes de S5 (plan 11b P-S5-b). Nullable, como
    ''' <see cref="DefaultShowHelperShapes"/>: un host que resuelve la vista compuesta sin haberlo declarado queda delatado en el log, una vez,
    ''' por <see cref="DrawHiddenSegmentsEfectivo"/> (rev-98 punto 4: la linea queda solo para la clase compuesta).</summary>
    Public Shared Property DefaultDrawHiddenSegments As Boolean? = Nothing

    ''' <summary>rev-98: la linea del log del default compuesto no declarado ya salio en este proceso (una vez, no en cada cuadro).</summary>
    Private Shared _avisoCompuestoNoDeclarado As Boolean = False

    ''' <summary>Default POR APP de <see cref="Setting_ShowHelperShapes"/>. Lo declara el HOST antes de
    ''' <see cref="LoadConfig"/>: Wardrobe Manager = True (es un editor, muestra todo, como OutfitStudio);
    ''' NPC Manager y ShadowGate = False (son visores).
    ''' <para>Nullable a propósito: si un host se olvida de declararlo, <c>LoadConfig</c> lo registra
    ''' RUIDOSAMENTE en vez de asumir en silencio. Un default que se puede olvidar sin ruido es peor que
    ''' no tenerlo.</para>
    ''' <para>NO es un ajuste del usuario: es el valor que se usa cuando la clave no está, y el que
    ''' repone el botón Reset del diálogo compartido (que es de la LIBRERÍA y no sabe en qué app corre).</para></summary>
    Public Shared Property DefaultShowHelperShapes As Boolean? = Nothing

    ''' <summary>S5 F4.6: la descripcion de la casilla, una sede para sus dos lugares (el menu contextual del preview y la pestana
    ''' Rendering del dialogo del rig): el tooltip del diseno (s5_propuesta.md F4.6).</summary>
    Public Const DrawHiddenSegmentsTip As String = "On: draw everything, with a notice of what the game hides. Off: hide what the game hides."

    ''' <summary>S5 F4.6 (D-S5-3: "habilitada" en las tres apps): la casilla esta habilitada siempre. Una sede para el menu y el dialogo;
    ''' el mutante "toggle-npc-disabled" (ShadowGate --hidden-segments-toggle) devuelve la conducta de antes de S5: deshabilitada en la app
    ''' cuyo default es apagada (NPC Manager, el viejo AllowDrawHiddenSegments).</summary>
    Public Shared Function HiddenSegmentsCheckboxEnabled() As Boolean
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("toggle-npc-disabled") AndAlso DefaultDrawHiddenSegments.HasValue AndAlso
           Not DefaultDrawHiddenSegments.Value Then Return False
#End If
        Return True
    End Function

    ''' <summary>Casilla "Show helper shapes" (ver <see cref="HelperShapeGate"/>).
    ''' <para><c>Nothing</c> = el usuario NUNCA tocó la casilla. NO se resuelve al cargar: se resuelve
    ''' en LECTURA (<see cref="ShowHelperShapesEfectivo"/>) y sólo se escribe cuando el usuario la toca.
    ''' Así cambiar el default por app es cambiar UNA CONSTANTE — sin llave de versión, sin pisar lo que
    ''' el usuario eligió, y sin un segundo write-on-load (ver el aviso de JsonConfigIO sobre por qué
    ''' escribir al cargar es peligroso: si el Save falla, la migración re-dispara en cada arranque).</para>
    ''' <para>Funciona porque es una propiedad de la CLASE, no de una Structure: System.Text.Json
    ''' serializa el Nothing como <c>null</c> y lo devuelve como Nothing, o sea que "no eligió" es un
    ''' estado persistente y round-trippeable.</para></summary>
    Public Property Setting_ShowHelperShapes As Boolean? = Nothing

    ''' <summary>ÚNICA resolución del fallback, leída por el gate Y por la casilla del diálogo. Si cada
    ''' uno resolviera por su lado, el viewport podría mostrar helpers mientras la casilla se pinta
    ''' destildada — un control mudo y mentiroso.
    ''' <para>NO usar el ternario <c>If(...)</c> con un Nullable: devuelve HasValue=True.</para></summary>
    Public Shared Function ShowHelperShapesEfectivo() As Boolean
        If Current Is Nothing Then Return ResolverPorApp(Nothing, DefaultShowHelperShapes)
        Return ResolverPorApp(Current.Setting_ShowHelperShapes, DefaultShowHelperShapes)
    End Function

    ''' <summary>S5 F4.6: la UNICA lectura de <see cref="Setting_DrawHiddenSegments"/> y de <see cref="Setting_DrawHiddenSegmentsLoose"/>
    ''' (r3 rev-35): lo que el usuario eligio para la clase de vista, o si nunca la toco su inicial - la vista suelta
    ''' <see cref="LooseViewDefault"/>, la compuesta el default de su app (<see cref="DefaultDrawHiddenSegments"/>) o la reserva True. La leen
    ''' el dibujo (RenderableMesh.EnsureZapIndexBuffer / SegmentLaw, con la clase de cada forma: <paramref name="loose"/> = Not
    ''' GameAttachLaw.IsActorPiece), el menu y el dialogo (con la clase de su vista). <paramref name="cfg"/> = la config a resolver (Nothing =
    ''' <see cref="Current"/>; ParityGate hidden-segments-resolver la resuelve sobre configs leidas de archivo sin tocar la de la app).
    ''' rev-98: no queda la firma sin vista.</summary>
    Public Shared Function DrawHiddenSegmentsEfectivo(loose As Boolean, Optional cfg As Config_App = Nothing) As Boolean
        Dim c = If(cfg, Current)
#If DEBUG Then
        ' ShadowGate --hidden-segments-toggle [loose-view-default]'s mutant (rev-98): the view class ignored - every view reads the composite
        ' class, the behaviour before rev-98.
        If Fo4GBufferConstants.GateMutantOn("loose-view-app-default") Then loose = False
        ' ParityGate hidden-segments-resolver's mutant: the host's default ignored (the reserve value for every app).
        If Fo4GBufferConstants.GateMutantOn("resolver-default-ignored") Then
            If c Is Nothing Then Return True
            If loose Then Return c.Setting_DrawHiddenSegmentsLoose.GetValueOrDefault(True)
            Return c.Setting_DrawHiddenSegments.GetValueOrDefault(True)
        End If
#End If
        If loose Then Return ResolverPorApp(If(c Is Nothing, Nothing, c.Setting_DrawHiddenSegmentsLoose), LooseViewDefault)
        If Not DefaultDrawHiddenSegments.HasValue AndAlso Not _avisoCompuestoNoDeclarado Then
            _avisoCompuestoNoDeclarado = True
            AvisarDefaultNoDeclarado(DefaultDrawHiddenSegments, "DefaultDrawHiddenSegments", "dibujar los segmentos ocultos de la vista compuesta, con su aviso")
        End If
        Return ResolverPorApp(If(c Is Nothing, Nothing, c.Setting_DrawHiddenSegments), DefaultDrawHiddenSegments)
    End Function

    ''' <summary>rev-98 del cierre S5: la UNICA escritura de la casilla "Render hidden segments": el valor de la clase de vista
    ''' <paramref name="loose"/> (True = <see cref="Setting_DrawHiddenSegmentsLoose"/>, False = <see cref="Setting_DrawHiddenSegments"/>) en
    ''' <see cref="Current"/>. <paramref name="value"/> = la eleccion del usuario (P-S5-9: se recuerda), o Nothing (el Reset del dialogo: vuelve
    ''' el inicial de su clase). La otra clase no se toca. La llaman el menu del preview, el dialogo (su Reset y su aplicar) y el bake (que sigue
    ''' al juego, plan 11b P-S5-b); ParityGate hidden-segments-source lo exige.</summary>
    Public Shared Sub SetDrawHiddenSegments(loose As Boolean, value As Boolean?)
        If loose Then
            Current.Setting_DrawHiddenSegmentsLoose = value
        Else
            Current.Setting_DrawHiddenSegments = value
        End If
    End Sub

    ''' <summary>La regla de los ajustes con default por app (S5 F4.6: una sola forma para los dos, plan 6 F4 fila 4.6): lo guardado, o el
    ''' default que declaro el host, o la reserva True. NO usar el ternario If(...) con un Nullable: devuelve HasValue=True.</summary>
    Private Shared Function ResolverPorApp(guardado As Boolean?, porApp As Boolean?) As Boolean
        Return guardado.GetValueOrDefault(porApp.GetValueOrDefault(True))
    End Function

    ''' <summary>Casilla "Show errors" (pestaña Rendering del diálogo de luces, grupo Notices; decisiones del usuario 6-oct,
    ''' 12-oct y 20-oct-2026): muestra u oculta las líneas de ERROR del aviso del cuadro (PreviewModel.SeverityOf; dibujo en
    ''' PreviewControl.DrawPreviewGapNotice). Sólo el DIBUJO: el censo del cuadro (PreviewModel.FrameNoticeLines) corre igual.
    ''' Default True en todas las apps; una config sin la clave deserializa a este default (ParityGate preview-notice-laws).</summary>
    Public Property Setting_ShowErrors As Boolean = True

    ''' <summary>Casilla "Show warnings" (mismo grupo; decisión del usuario 12-oct-2026): lo mismo que Setting_ShowErrors para las
    ''' líneas de ADVERTENCIA del aviso. Default True; una config sin la clave deserializa a este default.</summary>
    Public Property Setting_ShowWarnings As Boolean = True

    ''' <summary>Casilla "Show info" (mismo grupo y menú "Show messages"; ola 7e, decisión del usuario 20-oct-2026): lo mismo para las
    ''' líneas de INFORMACIÓN del aviso (PreviewModel.SeverityOf = Info). Default True, y una config sin la clave deserializa a este
    ''' default: esas líneas (controlador y transformada en reposo, lo que el archivo oculta a propósito) se veían
    ''' por default antes de la ola como avisos o errores, así que una config vieja las sigue viendo (ParityGate preview-notice-laws).</summary>
    Public Property Setting_ShowInfo As Boolean = True

    ''' <summary>«Glow cut-off» (user decision of 31-dec-2026): how many levels of 255 an effect that fades out has to change the image to be fitted in view when the scene is framed; 0, room for the whole effect. Its own property and not
    ''' one of CameraSettings, a structure: a configuration saved without it takes this default (PreviewControl.MeasureVisibleReach).</summary>
    Public Property Setting_GlowCutoff As Integer
        Get
            Return _glowCutoff
        End Get
        Set(value As Integer)
            _glowCutoff = Math.Clamp(value, 0, MaxGlowCutoff)                                       ' a file edited by hand: shown and used the same
        End Set
    End Property
    Private _glowCutoff As Integer = Default_GlowCutoff
    Public Const Default_GlowCutoff As Integer = 3
    Public Const MaxGlowCutoff As Integer = 10

    Public Property Setting_RecalculateNormals As Boolean = True

    ''' <summary>pre-S7 paso 6c (P-NIVEL, decided by the user on 4-dic; rv-87): NPC Manager's «List level», the view's preference (never
    ''' written to a plugin): the level of the leveled lists the view rolls (P-LVLN) and of the Object Template selector's context. Default
    ''' 1: without a reference, encounter zone or worldspace, 0x140562AA0 gives the player's level (0x140562B5E..B6A), 1 in a new game
    ''' (Fallout4.esm:000007 / Skyrim.esm:000007 level 1, without PC Level Mult), and the list's level is never below 1 (FO4 0x140317E81..E91).
    ''' A config without the key deserializes to 1. Only the view reads it; Bake All, the CLI and every path without a screen use 1 (rv-82).</summary>
    Public Property Setting_ListLevel As Integer = 1

    ''' <summary>El rig de luces gira CON la cámara en vez de quedar fijo al mundo.
    ''' <para>EL DEFAULT ES <b>True</b> por decisión del usuario: un config sin la clave estrena el rig
    ''' pegado a la cámara. Es intencional; queda dicho acá porque es la clase de cambio que después se
    ''' reporta como "se me movieron las luces solas".</para>
    ''' <para>Son dos modelos y sirven para cosas distintas. <b>Fijo al mundo</b> (False) es lo que hace el
    ''' motor: la luz está en la escena, orbitar gira al personaje DENTRO de la luz y le ves la espalda a
    ''' contraluz — que es lo que hay que juzgar si querés saber cómo va a verse en el juego. <b>Pegado a la
    ''' cámara</b> (True) es lo que hacen los visores de malla (Substance, Marmoset, el viewport de Blender):
    ''' la luz te acompaña y el modelo se ve siempre igual de iluminado, que es lo que querés para inspeccionar
    ''' una prenda. Por eso es una opción y no una decisión.</para>
    ''' <para>CON FALSE NO SE EJECUTA UNA SOLA LÍNEA NUEVA. La rama que rota las direcciones está detrás de
    ''' este flag en <c>ResolveFrameLights</c>, así que la paridad con el comportamiento anterior es EXACTA por
    ''' construcción y no por redondeo — que importa, porque `right*d.X + Forward*d.Y + upPlane*d.Z` con la
    ''' base identidad suma ceros y eso convierte un -0.0 en +0.0 (la trampa que ya documenta
    ''' <c>ParentGlobalTransform</c>). El gate [luces-camara] verifica las dos ramas.</para>
    ''' <para>La sombra lo sigue SOLA: <c>RenderShadowPass</c> se encuadra sobre <c>_frameLights.KeyDir</c>,
    ''' que es la misma dirección que va a los uniforms. No hay una segunda ley que mantener en sincronía.</para>
    ''' </summary>
    Public Property Setting_LightsFollowCamera As Boolean = True

    Public Property Setting_KeepPhysics As Boolean = True
    Public Property theme As AppTheme = AppTheme.Light

    ' === CharGen / FaceGen bake output settings (botón "CharGen Options") ===
    ' Tamaño del bake + compresión del diffuse de salida. Persistidos junto al resto del config
    ' (config.json). Default = All + Inherit + BC3 = comportamiento actual / byte-comparable a gen3.
    ' Lógica de tamaño:
    '   Setting_FaceGenPerLayerResolution = False (ALL, default): los 3 canales usan el tamaño Diffuse
    '       (N/S heredan de Diffuse, deshabilitados en la UI). Cubre "heredar las 3" (Diffuse=Inherit) y
    '       "unificar a X" (Diffuse=enum).
    '   = True (PER LAYER): cada canal usa su propio tamaño (los 3 habilitados en la UI).
    ' Tamaño por canal: Inherit (MIP0 nativo, sin downgrade) o un enum (512/1024/2048/4096/8192).
    ' Compresión por canal (misma sincronía All/Per-layer que el tamaño): Diffuse BC3(default)/BC7/Uncompressed,
    ' N/S BC5(default)/Uncompressed. En All, N/S siguen al Diffuse (Uncompressed si lo es, sino BC5).
    Public Property Setting_FaceGenPerLayerResolution As Boolean = False
    Public Property Setting_FaceGenDiffuseResolution As FaceTintConvention.FaceTintChannelResolution = FaceTintConvention.FaceTintChannelResolution.Inherit
    Public Property Setting_FaceGenNormalResolution As FaceTintConvention.FaceTintChannelResolution = FaceTintConvention.FaceTintChannelResolution.Inherit
    Public Property Setting_FaceGenSpecularResolution As FaceTintConvention.FaceTintChannelResolution = FaceTintConvention.FaceTintChannelResolution.Inherit
    ' Compresiones PER-GAME (sets separados, como convención/sort → no se filtra el valor al cambiar de juego). El bake
    ' lee la del juego activo via OutputSettings. FO4 y SSE tienen DEFAULTS DISTINTOS del normal (ver abajo).
    Public Property Setting_FaceGenDiffuseCompression As FaceTintConvention.FaceTintDiffuseCompression = FaceTintConvention.FaceTintDiffuseCompression.Bc3
    Public Property Setting_FaceGenDiffuseCompression_SSE As FaceTintConvention.FaceTintDiffuseCompression = FaceTintConvention.FaceTintDiffuseCompression.Bc3
    ' Normal FO4 = BC5 (DEFAULT): el _n vanilla de FaceCustomization es tangent-space 2-canales = BC5 (y el modo All lo
    ' deriva del diffuse via NsCompressionFromDiffuse).
    ' Normal SSE = UNCOMPRESSED (DEFAULT) — el _msn es MODEL-SPACE (3 canales INDEPENDIENTES X/Y/Z). Cualquier BCn
    ' comprime RGB a una línea por bloque 4×4 y DESTRUYE la dirección de la normal. MEDIDO (probe --reencodetest, mismo
    ' encoder del bake, MaleHead_msn 1024²): BC3 → RGB RMS 5.07/255, max B 148/255, 97.5% de pixels alterados;
    ' UNCOMPRESSED → RMS 0.000 = round-trip EXACTO (pixel-idéntico al vanilla, que ES Uncompressed 32bpp, medido del BSA).
    ' El shader facegen lee el G-buffer de normales (o2.xy) de este slot ⇒ un normal degradado rompe lighting/sombras/
    ' reflexiones de TODA la cara. No hace falta BC7 (lento) para evitar la pérdida: Uncompressed es lossless Y
    ' rápido (no comprime). Costo: ~5.6 MB vs 1.4 MB = el mismo tamaño que usa el vanilla.
    Public Property Setting_FaceGenNormalCompression As FaceTintConvention.FaceTintNormalSpecularCompression = FaceTintConvention.FaceTintNormalSpecularCompression.Bc5
    Public Property Setting_FaceGenNormalCompression_SSE As FaceTintConvention.FaceTintNormalSpecularCompression = FaceTintConvention.FaceTintNormalSpecularCompression.Uncompressed
    Public Property Setting_FaceGenSpecularCompression As FaceTintConvention.FaceTintNormalSpecularCompression = FaceTintConvention.FaceTintNormalSpecularCompression.Bc5
    Public Property Setting_FaceGenGenerateTga As Boolean = False
    ''' <summary>OFF (default) = el compositor toma el MIP STORED del tamaño destino. ON = parte del mip 0 y
    ''' baja con un bilineal, mas lento (4096 → 1024 desempaqueta 16x los pixeles, y la clave del cache lleva
    ''' el tamaño ⇒ un decode por canal). Lo consume <c>FaceTintCpuCompositor.DownsizeFromMip0</c>, que gatea
    ''' la ley de los DOS compositores a la vez.</summary>
    Public Property Setting_FaceGenDownsizeFromMip0 As Boolean = False

    ' === Fixes (botón "CharGen Options" → tab "Fixes") ===
    ' Eyebrows fixed-color override (SkipEyebrowsTone.ini → LUT sintética Dark->Light). Requiere AMBOS: este
    ' toggle persistido Y el archivo en el appdir. Default True ⇒ con el archivo presente, el override aplica.
    ' Vive en Config_App (no NPC_Config) porque lo consume FaceTintInputBuilder en la librería, que lee
    ' Config_App.Current directamente (igual que Setting_FaceTintSort). Ver BuildSyntheticEyebrowLut.
    Public Property Setting_ApplyEyebrowsFixedColor As Boolean = True

    ' Mouth vanilla fix for BaseFemaleHeadChargen.tri. Vanilla ships spurious mouth-region deltas baked
    ' into DefaultFaceType0 + EyesLowLidUp + EyesLowSunken (measured: 22 shared verts below the nose tip,
    ' up to 0.73u). When True, those 22 deltas are zeroed at TRI read time (render AND bake), ONLY for that
    ' file. Consumed in the library by ChargenMouthFix (NpcMorphResolver.TryLoadTriHead + FaceGenBuildPipeline.
    ' ParseHeadTri), which reads Config_App.Current directly — hence Config_App, not NPC_Config. Default False
    ' (= pure vanilla). Cache is key-suffixed on this flag so toggling re-reads instead of serving a stale head.
    Public Property Setting_ApplyMouthVanillaFix As Boolean = False

    ' CharGen Options → tab Fixes (ambos juegos). OFF por defecto = cada material de piel usa su PROPIO
    ' subsurface (flag + rolloff) como viene autorado (engine-faithful; medido: cara y cuerpo difieren a
    ' propósito en varios casos — SSE argonian-F 0.3/0.4, FO4 basehuman-M flag OFF/ON, cryohuman 0.6/0.4).
    ' ON = MatchBodySkinSubsurfaceToFace copia SOLO el FLAG on/off de la cara al cuerpo (nunca el rolloff,
    ' que queda siempre autorado). Útil p.ej. FO4 macho (head OFF/body ON) para quien quiera igualarlos.
    Public Property Setting_MatchHeadSubsurfaceFlagToBody As Boolean = False

    ' SSE (CharGen Options → tab Fixes, SSE-only): bakear los overlays de RaceMenu de la CARA (Face [Ovl]
    ' face-paint) DENTRO de un diffuse por-NPC (slot 0 del FaceGeom). El engine los renderiza en vivo y NO los
    ' hornea; con esto quedan en la textura (WYSIWYG). Default True. GATEADO: NPCs sin overlays de cara no emiten
    ' diffuse (slot 0 sigue el complexion vanilla compartido). Lo lee FaceGenBuilder.WriteSseFaceDiffuseWithOverlays.
    Public Property Setting_BakeSseRaceMenuOverlays As Boolean = True

    ' SSE (CharGen Options → tab Fixes, SSE-only): redirect de los .tri de morph de CABEZA a High Poly Head
    ' (KouLeifoh) cuando el record apunta a un .tri que NO resuelve o cuya topología NO coincide con la malla de
    ' la cabeza, y la cabeza es EXACTAMENTE una cabeza HPH (Female=3832 / Male=3598 verts). Caso típico: followers/
    ' replacers construidos sobre HPH cuyo HDPT dejó los slots RaceMorph (NAM0=0) y ChargenMorph (NAM0=2) apuntando
    ' a la ruta vanilla `Actors\Character\Character Assets\FemaleHeadRaces/CharGen.tri` (996 verts) en vez de a
    ' `meshes\KL\High Poly Head\` (3832). El motor no lo nota (usa el bake); un rebuild fiel-al-record aplicaría
    ' deltas de 996 a una cabeza de 3832 → cara destrozada en el editor. Con esto, si HPH está instalado, el resolver
    ' toma el .tri correcto de HPH (mismo basename). GUARD EXACTO por vertex-count ⇒ nunca toca una cabeza no-HPH, y
    ' solo redirige cuando el .tri del record falta o su topología no matchea (un .tri presente y compatible se
    ' respeta). Default False (opt-in). Lo lee NpcMorphResolver.LoadTriForShape (camino de render/preview).
    Public Property Setting_SseResolveHighPolyHeadTri As Boolean = False

    ' === FaceTint convention (botón "CharGen Options" → tab "FaceTint Conventions") ===
    ' La convención de composición FaceTint por bucket (Diffuse / Normal+Specular / Swaps), valores
    ' CONCRETOS. Los defaults los pone el constructor de FaceTintConventionSettings = la ley derivada
    ' (byte-match con CK si no se tocan). El usuario los edita acá o desde la UI y ESOS pasan a ser la ley:
    ' FaceTintConvention.ResolveConvention los lee SIEMPRE. Blend NO está (record-driven / Replace, read-only).
    ' Un config.json viejo sin la key deserializa al default del constructor.
    ' El SETTER es el punto por el que el set ENTRA al sistema: la deserialización de System.Text.Json
    ' escribe por acá, y también los `--config` del CLI y FaceTintConvention.SetActiveSettings. Por eso el
    ' upgrade de versión va acá y no en cada lectura (ver FaceTintConventionSettings.UpgradeInPlace): un set
    ' de la versión 0 trae SeedMode/SeedConstant con el default del CONSTRUCTOR, que es el de Fallout.
    Private _faceTintConvention As FaceTintConvention.FaceTintConventionSettings =
        FaceTintConvention.FaceTintConventionSettings.DefaultsFor(Game_Enum.Fallout4)
    Public Property Setting_FaceTintConvention As FaceTintConvention.FaceTintConventionSettings
        Get
            Return _faceTintConvention
        End Get
        Set(value As FaceTintConvention.FaceTintConventionSettings)
            FaceTintConvention.FaceTintConventionSettings.UpgradeInPlace(value, Game_Enum.Fallout4)
            _faceTintConvention = value
        End Set
    End Property

    ' La ley SSE (facegen-tint del CreationKit): seed constante 0.5, lerp uniforme por cobertura (sin blend-op
    ' por tipo), todo LINEAR, máscara por canal ROJO. Set SEPARADO del de FO4 para no tocar sus valores byte-
    ' exactos. Default = FaceTintConventionSettings.DefaultsFor(Skyrim). FaceTintConvention.ActiveSettings elige
    ' este cuando Game=Skyrim. Un config.json viejo sin la key deserializa a la ley SSE por default (abajo).
    ' Mismo upgrade que el slot de FO4, con el juego de ESTE slot (ver el comentario de arriba). Es el caso
    ' que lo motiva: un config de Skyrim de la versión 0 pide sembrar desde una textura base que el facetint
    ' de Skyrim no tiene.
    Private _faceTintConventionSse As FaceTintConvention.FaceTintConventionSettings =
        FaceTintConvention.FaceTintConventionSettings.DefaultsFor(Game_Enum.Skyrim)
    Public Property Setting_FaceTintConvention_SSE As FaceTintConvention.FaceTintConventionSettings
        Get
            Return _faceTintConventionSse
        End Get
        Set(value As FaceTintConvention.FaceTintConventionSettings)
            FaceTintConvention.FaceTintConventionSettings.UpgradeInPlace(value, Game_Enum.Skyrim)
            _faceTintConventionSse = value
        End Set
    End Property

    ' === FaceTint sort order (botón "CharGen Options" → tab "Tint Order") ===
    ' Orden de composición configurable (multi-clave asc/desc) de tints y swaps + placement del SkinTone.
    ' Default = comportamiento previo (tints PhysIndex desc, swaps forward, skintone Positional); editar
    ' acá o en la UI cambia el orden con que el builder compone las capas. Ver FaceTintSortSettings.
    Public Property Setting_FaceTintSort As New FaceTintSortSettings()
    ' Orden SSE SEPARADO (estructura distinta: tints = capas del RACE, "swaps" = overlays Face[Ovl]). Default =
    ' RaceMenu-fiel (tints [Race_Order asc], overlays [Ovl_Index asc], skintone Positional) = IDENTIDAD ⇒ el
    ' compose SSE queda byte-idéntico. Claves interpretadas como FaceTintSseTintSortKey/FaceTintSseOverlaySortKey.
    ' Set aparte para no tocar el de FO4 (Setting_FaceTintSort). ActiveSort() elige por Game.
    Public Property Setting_FaceTintSort_SSE As FaceTintSortSettings = FaceTintSortSettings.DefaultsForSse()
    ' (El compositor GPU/CPU NO es una preferencia persistida: es una REGLA derivada — render = GPU si
    '  skinning=GPU, sino CPU ; chargen = siempre CPU (async, no toca GL). Ver FaceGenBuilder.)

    ' === Rig de luces del previewer, SEPARADO POR JUEGO (misma convención que las opciones de CharGen) ===
    ' Nadie lee estas dos directamente: el render y LightRigForm van por ActiveLights()/SetActiveLights(),
    ' así cambiar Game cambia el rig sin que el caller se entere. Ver PreviewLightRig.vb.
    ' ⛔ Los colores van en RigColor (PROPIEDADES) y no en System.Numerics.Vector3: X/Y/Z son CAMPOS y
    ' System.Text.Json los escribe como `{}` ⇒ al releer vuelven (0,0,0) = ambient negro. Ver PreviewLightRig.vb.
    ''' <summary>EL NOMBRE DE LA PROPIEDAD **ES** LA VERSION DEL ESQUEMA, y por eso no hay ninguna.
    '''
    ''' <para>REGLA: cuando el SIGNIFICADO del rig guardado cambia —y cambia entero, no hay recomposicion
    ''' posible— la clave se RENOMBRA en vez de versionarse y repararse. MEDIDO sobre el config.json real:
    ''' System.Text.Json ignora al cargar la clave que no conoce, la propiedad nueva se queda con su
    ''' inicializador (o sea <c>Defaults()</c>, porque Config_App es una CLASS y sus inicializadores SI
    ''' corren), y al re-guardar se escribe sólo lo que existe hoy ⇒ <b>la clave vieja desaparece sola del
    ''' archivo</b>.</para>
    '''
    ''' <para>Lo que esto compra: CERO guards. No hay <c>SchemaVersion</c>, ni funcion de reparacion, ni
    ''' centinela, ni rama que pueda no dispararse. Un config viejo no se "detecta y repara": directamente
    ''' no se lee. Un centinela no puede distinguir "nunca existio" de "existio con otro significado"; una
    ''' clave que no existe no puede leerse mal.</para>
    '''
    ''' <para>EL PRECIO, y hay que saberlo: esto sirve UNA VEZ POR NOMBRE. Si mañana cambia otra vez el
    ''' significado del rig hay que RENOMBRAR DE NUEVO; si alguien edita la semantica y se olvida, el dato
    ''' viejo se reinterpreta en silencio y no hay version que lo delate. El gate
    ''' <c>config-esquema-borrado</c> verifica las dos mitades: que la clave vieja se ignore y que no
    ''' sobreviva al guardado.</para></summary>
    Public Property Setting_LightRig_FO4 As PreviewLightRig = PreviewLightRig.Defaults()
    Public Property Setting_LightRig_SSE As PreviewLightRig = PreviewLightRig.Defaults()

    ''' <summary>El rig del juego activo. Value-type: devuelve una COPIA (editarla no persiste nada;
    ''' para escribir usar <see cref="SetActiveLights"/>).</summary>
    Public Function ActiveLights() As PreviewLightRig
        Return If(Game = Game_Enum.Skyrim, Setting_LightRig_SSE, Setting_LightRig_FO4)
    End Function

    ''' <summary>Escribe el rig en el slot del juego activo.</summary>
    Public Sub SetActiveLights(rig As PreviewLightRig)
        If Game = Game_Enum.Skyrim Then
            Setting_LightRig_SSE = rig
        Else
            Setting_LightRig_FO4 = rig
        End If
    End Sub

    ' === Sombras proyectadas del previewer, POR JUEGO (misma convención que el rig de luces) ===
    ' Nadie las lee directo: Render y LightRigForm van por ActiveShadows()/SetActiveShadows().
    ' Se invalidan RENOMBRANDO, igual que el rig (ver el bloque de Setting_LightRig_*): sin la clave, la
    ' propiedad se queda con el `Defaults()` completo, así que en LoadConfig no hay centinela ni reparación.
    '
    ' ⛔ RENOMBRADAS A `...16_...` EL 2026-08-22, y por qué importa: cuando se agregó `Depth16` NO se
    ' renombró, y esta es una Structure. Un `config.json` guardado antes de que ese campo existiera trae
    ' la clave con el campo ausente, así que el deserializador lo deja en el default del CLR —False, o
    ' sea 24 bits— que es el valor CONTRARIO al de `Defaults()`. Resultado medido: los usuarios que ya
    ' tenían config quedaban en 24 bits y los nuevos en 16, sin que nada lo dijera y sin forma de
    ' distinguir "eligió 24" de "la clave no estaba" (lo admite el doc de `PreviewShadowSettings.Depth16`).
    ' Con el nombre nuevo la clave vieja no matchea, la propiedad se queda con `Defaults()` COMPLETO y
    ' todos arrancan igual. Precio aceptado, el mismo de `RepararOpcionesTBN`: se pierden los ajustes de
    ' sombra que el usuario hubiera tocado. AL AGREGAR UN CAMPO ACÁ: renombrar, o repetís este defecto.
    ' El clamp de PreviewShadowSettings.Sanitized() NO se va: eso defiende el camino de dibujo de un
    ' config editado a mano, que es otro problema.
    '
    ' ⛔ SHADOWS V3 (v3 §4.5, user decision 26-nov-2026 (2)): RENAMED AGAIN, `...16_...` -> `...V3_...` (the file's convention for a change of meaning):
    ' Depth16 now CHANGES what is drawn - the render reads it, D16 / D32F (AppShadowLaw.FloatDepth; D24 before adenda 11 rev-f39) - where before the render drew 16 bits whatever the field
    ' said. A config.json saved before can hold Depth16 = False (chosen before 14-oct, or the CLR's default when the field was missing) that the user always
    ' saw as 16 bits; read as it is it would turn into 32 bits in silence (twice the maps' VRAM). So the OLD key is read ONCE (MigrateShadowMapsV3): with the
    ' new key missing and the old one there, the old one's MapSize and Enabled as they are and Depth16 = True (what the user saw), a [CFG] line and one save;
    ' the old key is never written again. A NEW key with Depth16 = False IS 24 bits: a choice made with the live box.
    ' The old key is read from the file's raw JSON (JsonConfigIO.TryOpenRaw, "para las migraciones que necesitan claves que el tipo actual ya no tiene"):
    ' the type no longer has it, and the raw text says exactly which of the two keys the file holds.
    Public Property Setting_ShadowMapsV3_FO4 As PreviewShadowSettings = PreviewShadowSettings.Defaults()
    Public Property Setting_ShadowMapsV3_SSE As PreviewShadowSettings = PreviewShadowSettings.Defaults()

    ''' <summary>THE MIGRATION OF THE SHADOWS' KEY (shadows v3 §4.5) over a Config_App just deserialized from the JSON whose root is <paramref name="raw"/>
    ''' (<see cref="LoadConfig"/> runs it right after the load with JsonConfigIO.TryOpenRaw of the same file; ParityGate shadow-settings-migration over its
    ''' fixtures): per game, when the file has the old key Setting_ShadowMaps16_* and not the v3 one, the old settings once with Depth16 = True and their
    ''' MapSize and Enabled as they are (PreviewShadowSettings.FromShadowMaps16). The type has no old key, so the next save never writes it. The [CFG]
    ''' lines it returns: one per game migrated - any line means the caller saves the config once.</summary>
    Public Shared Function MigrateShadowMapsV3(cfg As Config_App, raw As JsonElement) As List(Of String)
        Dim lineas As New List(Of String)
        If raw.ValueKind <> JsonValueKind.Object Then Return lineas
        Dim inv = Globalization.CultureInfo.InvariantCulture
        For Each esSse In {False, True}
            Dim sufijo = If(esSse, "SSE", "FO4")
            Dim vieja As JsonElement
            If Not raw.TryGetProperty("Setting_ShadowMaps16_" & sufijo, vieja) Then Continue For
            Dim nueva As JsonElement
            If raw.TryGetProperty("Setting_ShadowMapsV3_" & sufijo, nueva) Then Continue For
            Dim juego = If(esSse, "Skyrim SE", "Fallout 4")
            Dim o = JsonSerializer.Deserialize(Of PreviewShadowSettings)(vieja.GetRawText())
            Dim m = PreviewShadowSettings.FromShadowMaps16(o)
            If esSse Then cfg.Setting_ShadowMapsV3_SSE = m Else cfg.Setting_ShadowMapsV3_FO4 = m
            lineas.Add($"[CFG] {juego} shadows: the key before shadows v3 (Setting_ShadowMaps16_{sufijo}: Enabled {o.Enabled}, MapSize {o.MapSize.ToString(inv)}, " &
                       $"Depth16 {o.Depth16}) read once as Setting_ShadowMapsV3_{sufijo} (Enabled {m.Enabled}, MapSize {m.MapSize.ToString(inv)}, Depth16 {m.Depth16}: " &
                       "the 16 bits the render drew); the config is saved.")
        Next
        Return lineas
    End Function

    ''' <summary>THE SHADOWS AND THE RIG OF SHADOWS V3 AS THE LOAD READS THEM, one rule for the app's load (<see cref="LoadConfig"/>, which logs the lines and saves
    ''' once) and the read-only readers of a user's config (ShadowGate / CierreEnLoteNpcGate --userconfig, in memory): the shadows' key (§4.5,
    ''' <see cref="MigrateShadowMapsV3From"/>), the map size in range, the Bias key (§6.6, <see cref="MigrateShadowBiasV3From"/>), then each rig's Softness in the
    ''' range of its saved map size (§5.3) and its Bias in range - in that order: the Softness floor depends on the map size. Returns the [CFG] lines (any line:
    ''' something changed).</summary>
    Public Shared Function MigrateShadowsAndRig(cfg As Config_App, path As String) As List(Of String)
        Dim lineas As New List(Of String)
        ' The shadows' key of v3 (§4.5): the old key read once with Depth16 = True (MigrateShadowMapsV3, the pure rule), logged and saved once. FIRST: the
        ' Softness floor below depends on the saved map size.
        For Each l In MigrateShadowMapsV3From(cfg, path)
            lineas.Add(l)
        Next
        ' The shadow map's side above PreviewShadowSettings.MaxMapSize (8192 left the options: user decision 6-nov-2026) is brought to
        ' it, logged and saved once (PreviewShadowSettings.WithMapSizeInRange, the pure rule).
        For Each esSse In {False, True}
            Dim guardadas = If(esSse, cfg.Setting_ShadowMapsV3_SSE, cfg.Setting_ShadowMapsV3_FO4)
            Dim enRango = PreviewShadowSettings.WithMapSizeInRange(guardadas)
            If enRango.MapSize <> guardadas.MapSize Then
                Dim juego = If(esSse, "Skyrim SE", "Fallout 4"), antes = guardadas.MapSize, despues = enRango.MapSize
                lineas.Add($"[CFG] {juego} shadows: map size {antes} -> {despues}, brought into its range (PreviewShadowSettings.WithMapSizeInRange); the config is saved.")
                If esSse Then cfg.Setting_ShadowMapsV3_SSE = enRango Else cfg.Setting_ShadowMapsV3_FO4 = enRango
            End If
        Next
        ' The Bias key of v3 (§6.6: ShadowBiasDeviation -> ShadowBiasSeparation, a change of meaning): the old key translated once (MigrateShadowBiasV3,
        ' the pure rule), logged and saved once.
        For Each l In MigrateShadowBiasV3From(cfg, path)
            lineas.Add(l)
        Next
        ' Un cambio de SIGNIFICADO del rig y de las sombras del preview se resuelve por RENOMBRE de la clave (ver el bloque de `Setting_LightRig_*`;
        ' arriba, la traduccion una vez de la clave vieja del Bias). Lo que tiene rama aca es un cambio de RANGO con el mismo significado, que no tira
        ' el rig del usuario: la blandura de la sombra, cuyo minimo depende del tamaño del mapa (shadows v3 §5.3, decisiones del usuario 26-nov (6) y
        ' (7)): un valor guardado por debajo del minimo de SU tamaño guardado se lleva al minimo. La regla es PURA y vive en
        ' PreviewLightRig.WithShadowSoftnessInRange; aca se aplica a los dos rigs, se registra en el log y se graba UNA vez. Lo mismo para el
        ' rango del Bias (PreviewLightRig.WithShadowBiasInRange).
        For Each esSse In {False, True}
            Dim guardado = If(esSse, cfg.Setting_LightRig_SSE, cfg.Setting_LightRig_FO4)
            Dim juego = If(esSse, "Skyrim SE", "Fallout 4")
            Dim lado = If(esSse, cfg.Setting_ShadowMapsV3_SSE, cfg.Setting_ShadowMapsV3_FO4).Sanitized().MapSize
            Dim enRango = PreviewLightRig.WithShadowSoftnessInRange(guardado, lado)
            If enRango.ShadowSoftnessTexels <> guardado.ShadowSoftnessTexels Then
                Dim antes = guardado.ShadowSoftnessTexels, despues = enRango.ShadowSoftnessTexels
                lineas.Add($"[CFG] {juego} light rig: Softness {antes.ToString(Globalization.CultureInfo.InvariantCulture)} -> {despues.ToString(Globalization.CultureInfo.InvariantCulture)}, brought into the range of its {lado} map (PreviewLightRig.WithShadowSoftnessInRange); the config is saved.")
            End If
            Dim conBias = PreviewLightRig.WithShadowBiasInRange(enRango)
            If conBias.ShadowBiasSeparation <> enRango.ShadowBiasSeparation Then
                Dim antes = enRango.ShadowBiasSeparation, despues = conBias.ShadowBiasSeparation
                lineas.Add($"[CFG] {juego} light rig: Shadow Bias {antes.ToString(Globalization.CultureInfo.InvariantCulture)} -> {despues.ToString(Globalization.CultureInfo.InvariantCulture)}, brought into its range (PreviewLightRig.WithShadowBiasInRange); the config is saved.")
            End If
            If Not conBias.Equals(guardado) Then
                If esSse Then cfg.Setting_LightRig_SSE = conBias Else cfg.Setting_LightRig_FO4 = conBias
            End If
        Next
        Return lineas
    End Function

    ''' <summary>THE TRANSLATION OF THE BIAS KEY (shadows v3 §6.6 "Guardado", rev-t20) over a Config_App just deserialized from the JSON whose root is
    ''' <paramref name="raw"/>: per game, when the rig key Setting_LightRig_* holds the old ShadowBiasDeviation and not the v3 ShadowBiasSeparation, the old
    ''' deviation d once through PreviewLightRig.ShadowBiasSeparationOfDeviation (d = 0 -&gt; 0, d &gt; 0 -&gt; min(d m_juego / beta_max, 1), d &lt; 0 -&gt; 0) into the rig the
    ''' deserializer left (it ignores the old key: the property was renamed, so the next save never writes it). The [CFG] lines it returns: one per game
    ''' translated (game, the old value, the new one, the rule) - any line means the caller saves the config once. ParityGate shadow-bias-range runs it over its
    ''' fixtures.</summary>
    Public Shared Function MigrateShadowBiasV3(cfg As Config_App, raw As JsonElement) As List(Of String)
        Dim lineas As New List(Of String)
        If raw.ValueKind <> JsonValueKind.Object Then Return lineas
#If DEBUG Then
        ' the mutant of ParityGate shadow-bias-range (v3 §11.9 bias-legacy-silent): the old deviation left to the deserializer, untranslated
        If Fo4GBufferConstants.GateMutantOn("bias-legacy-silent") Then Return lineas
#End If
        Dim inv = Globalization.CultureInfo.InvariantCulture
        For Each esSse In {False, True}
            Dim clave = "Setting_LightRig_" & If(esSse, "SSE", "FO4")
            Dim rig As JsonElement, vieja As JsonElement, nueva As JsonElement
            If Not raw.TryGetProperty(clave, rig) OrElse rig.ValueKind <> JsonValueKind.Object Then Continue For
            If Not rig.TryGetProperty("ShadowBiasDeviation", vieja) OrElse vieja.ValueKind <> JsonValueKind.Number Then Continue For
            If rig.TryGetProperty("ShadowBiasSeparation", nueva) Then Continue For
            Dim d = vieja.GetSingle()
            Dim v = PreviewLightRig.ShadowBiasSeparationOfDeviation(d, esSse)
            Dim r = If(esSse, cfg.Setting_LightRig_SSE, cfg.Setting_LightRig_FO4)
            r.ShadowBiasSeparation = v
            If esSse Then cfg.Setting_LightRig_SSE = r Else cfg.Setting_LightRig_FO4 = r
            Dim regla = If(d > 0.0F, $"d > 0: beta = d x {AppShadowLaw.GameBiasMargin(esSse).ToString(inv)} u (the game's bias margin), v = min(beta / {AppShadowLaw.BiasSeparationMax.ToString(inv)}, 1)",
                           If(d = 0.0F, "d = 0: attached", "d < 0: attached"))
            lineas.Add($"[CFG] {If(esSse, "Skyrim SE", "Fallout 4")} light rig: the Bias key before shadows v3 (ShadowBiasDeviation {d.ToString("R", inv)}) read once as ShadowBiasSeparation " &
                       $"{v.ToString("R", inv)} ({regla}); the config is saved.")
        Next
        Return lineas
    End Function

    ''' <summary><see cref="MigrateShadowBiasV3"/> over the raw JSON of the file <paramref name="path"/> (JsonConfigIO.TryOpenRaw), as
    ''' <see cref="MigrateShadowMapsV3From"/>.</summary>
    Public Shared Function MigrateShadowBiasV3From(cfg As Config_App, path As String) As List(Of String)
        Using crudo = JsonConfigIO.TryOpenRaw(path)
            If crudo Is Nothing Then Return New List(Of String)
            Return MigrateShadowBiasV3(cfg, crudo.RootElement)
        End Using
    End Function

    ''' <summary><see cref="MigrateShadowMapsV3"/> over the raw JSON of the file <paramref name="path"/> <paramref name="cfg"/> was read from
    ''' (JsonConfigIO.TryOpenRaw): LoadConfig's, and the read-only readers of a user's config (ShadowGate / CierreEnLoteNpcGate --userconfig), which keep it
    ''' in memory. No lines when the file cannot be opened as JSON.</summary>
    Public Shared Function MigrateShadowMapsV3From(cfg As Config_App, path As String) As List(Of String)
        Using crudo = JsonConfigIO.TryOpenRaw(path)
            If crudo Is Nothing Then Return New List(Of String)
            Return MigrateShadowMapsV3(cfg, crudo.RootElement)
        End Using
    End Function

    ''' <summary>Los ajustes de sombra del juego activo. Value-type: devuelve una COPIA (para escribir,
    ''' <see cref="SetActiveShadows"/>).</summary>
    Public Function ActiveShadows() As PreviewShadowSettings
        Return If(Game = Game_Enum.Skyrim, Setting_ShadowMapsV3_SSE, Setting_ShadowMapsV3_FO4)
    End Function

    ''' <summary>Escribe los ajustes de sombra en el slot del juego activo.</summary>
    Public Sub SetActiveShadows(s As PreviewShadowSettings)
        If Game = Game_Enum.Skyrim Then
            Setting_ShadowMapsV3_SSE = s
        Else
            Setting_ShadowMapsV3_FO4 = s
        End If
    End Sub

    ' === Imagen del preview, POR JUEGO (misma convención que el rig y las sombras): clima+hora, post y luz de
    ' efectos. Clave nueva: un config.json que no la trae se queda con Defaults() completo. ⛔ Es una Structure:
    ' al agregarle un campo, RENOMBRAR la clave (ver Setting_ShadowMapsV3_*).
    ' JSON keys renamed (2): the struct changed a field (EffectLightFromRig -> EffectLightVsKey), and an old key would
    ' read the new Single as 0. The property names stay (other tools set them by name).
    <System.Text.Json.Serialization.JsonPropertyName("Setting_PreviewImaging2_FO4")>
    Public Property Setting_PreviewImaging_FO4 As PreviewImagingSettings = PreviewImagingSettings.Defaults(False)
    <System.Text.Json.Serialization.JsonPropertyName("Setting_PreviewImaging2_SSE")>
    Public Property Setting_PreviewImaging_SSE As PreviewImagingSettings = PreviewImagingSettings.Defaults(True)

    ''' <summary>La imagen del preview de un juego. Value-type: devuelve una COPIA.</summary>
    Public Function PreviewImaging(isSse As Boolean) As PreviewImagingSettings
        Return If(isSse, Setting_PreviewImaging_SSE, Setting_PreviewImaging_FO4)
    End Function

    Public Sub SetPreviewImaging(isSse As Boolean, s As PreviewImagingSettings)
        If isSse Then
            Setting_PreviewImaging_SSE = s
        Else
            Setting_PreviewImaging_FO4 = s
        End If
    End Sub

    Private _color As Color = Default_Background().Color
    ''' <summary>THE ONE FACTORY BACKGROUND OF THE PREVIEW: Gainsboro, fading 50 % towards the corners and bending towards the light (user, 1-jan-2027; it was
    ''' DarkGray, flat). A new config starts on it and the lighting tab's Reset goes back to it (<see cref="ResetBackground"/>); a config.json keeps what it
    ''' showed (<see cref="KeepBackgroundOfOldConfig"/>).</summary>
    Public Shared Function Default_Background() As (Color As Color, Fade As Integer, Directional As Boolean)
        Return (Color.Gainsboro, 50, True)
    End Function
    ''' <summary>The background back to <see cref="Default_Background"/>.</summary>
    Public Sub ResetBackground()
        Dim d = Default_Background()
        Setting_BackColorName = d.Color.Name
        Setting_BackFade = d.Fade
        Setting_BackFadeDirectional = d.Directional
    End Sub
    ''' <summary>A CONFIG.JSON SAVED BEFORE ONE OF THE BACKGROUND'S KEYS EXISTED KEEPS THE BACKGROUND IT SHOWED, over a Config_App just deserialized from the JSON
    ''' whose root is <paramref name="raw"/>: the deserializer leaves the factory value in a key the file does not have, and the factory values changed on
    ''' 1-jan-2027. A missing key gets what it was worth until then: DarkGray, no fade, not directional. Returns the [CFG] line; any line means the caller
    ''' saves the config once.</summary>
    Public Shared Function KeepBackgroundOfOldConfig(cfg As Config_App, raw As JsonElement) As List(Of String)
        Dim faltan As New List(Of String)
        If raw.ValueKind <> JsonValueKind.Object Then Return faltan
#If DEBUG Then
        ' the mutant of ParityGate background-default: the missing keys left on the factory values
        If Fo4GBufferConstants.GateMutantOn("background-old-config") Then Return faltan
#End If
        Dim v As JsonElement
        If Not raw.TryGetProperty(NameOf(Setting_BackColorName), v) Then cfg.Setting_BackColorName = Color.DarkGray.Name : faltan.Add(NameOf(Setting_BackColorName))
        If Not raw.TryGetProperty(NameOf(Setting_BackFade), v) Then cfg.Setting_BackFade = 0 : faltan.Add(NameOf(Setting_BackFade))
        If Not raw.TryGetProperty(NameOf(Setting_BackFadeDirectional), v) Then cfg.Setting_BackFadeDirectional = False : faltan.Add(NameOf(Setting_BackFadeDirectional))
        If faltan.Count = 0 Then Return faltan
        Return New List(Of String) From {
            $"[CFG] background: a config saved without {String.Join(", ", faltan)} keeps the one it showed ({cfg.Setting_BackColorName}, fade {cfg.Setting_BackFade}, directional {cfg.Setting_BackFadeDirectional}); the config is saved."}
    End Function
    ''' <summary><see cref="KeepBackgroundOfOldConfig"/> over the raw JSON of the file <paramref name="path"/> (JsonConfigIO.TryOpenRaw): LoadConfig's, and the
    ''' read-only reader of a user's config (ShadowGate), which keeps it in memory.</summary>
    Public Shared Function KeepBackgroundOfOldConfigFrom(cfg As Config_App, path As String) As List(Of String)
        Using crudo = JsonConfigIO.TryOpenRaw(path)
            If crudo Is Nothing Then Return New List(Of String)
            Return KeepBackgroundOfOldConfig(cfg, crudo.RootElement)
        End Using
    End Function
    ''' <summary>The colour of the floor's tiles (Setting_RenderFloorColor; user, 1-jan-2027: chosen apart from the background's). A config without the key starts on
    ''' Default_RenderFloorColor.</summary>
    Private _colorPiso As Color = Default_RenderFloorColor()
    ''' <summary>The colour of the floor's grout (Setting_RenderGridColor). A config without the key starts on Default_RenderGridColor; a colour the
    ''' user saved, the factory White of an older config included, is kept: no migration (user, pre_s7\decisiones_usuario.md:112-113).</summary>
    Private _colorGrod As Color = Default_RenderGridColor()

    Public Function Setting_BackColor() As Color
        If _color = Color.Empty Then _color = Color.FromName(Setting_BackColorName)
        Return _color
    End Function
    Public Function RenderFloorColor() As Color
        If _colorPiso = Color.Empty Then _colorPiso = Color.FromName(Setting_RenderFloorColor)
        Return _colorPiso
    End Function
    Public Property Setting_RenderFloorColor As String
        Get
            Return _colorPiso.Name
        End Get
        Set(value As String)
            _colorPiso = Color.FromName(value)
        End Set
    End Property
    Public Function RenderGridColor() As Color
        If _colorGrod = Color.Empty Then _colorGrod = Color.FromName(Setting_RenderGridColor)
        Return _colorGrod
    End Function
    Public Property Setting_RenderGridColor As String
        Get
            Return _colorGrod.Name
        End Get
        Set(value As String)
            _colorGrod = Color.FromName(value)
        End Set
    End Property
    Public Property Setting_BackColorName As String
        Get
            Return _color.Name
        End Get
        Set(value As String)
            _color = Color.FromName(value)
        End Set
    End Property

    Private _backFade As Integer = Default_Background().Fade

    ''' <summary>FADE RADIAL DEL FONDO DEL PREVIEW, en porcentaje entero de -100 a 100.
    ''' <para><b>0 = plano</b>: el fondo vale <see cref="Setting_BackColor"/> en toda la pantalla. Ese caso
    ''' no dibuja nada nuevo — ver <c>PreviewControl.PaintBackground</c>.</para>
    ''' <para><b>&gt;0 oscurece</b> hacia las esquinas hasta NEGRO puro en +100; <b>&lt;0 aclara</b> hasta
    ''' BLANCO puro en -100. El CENTRO conserva el color elegido con cualquier valor.</para>
    ''' <para>El default es el de <see cref="Default_Background"/>. Un config.json anterior a la opcion no cambia de aspecto: la clave que
    ''' le falta vale lo que mostraba, 0 (<see cref="KeepBackgroundOfOldConfig"/>).</para>
    ''' <para>Vive en el config GLOBAL y no en el slot por juego, igual que el color contra el que opera:
    ''' es una preferencia de como se mira el preview, no un dato del contenido.</para></summary>
    Public Property Setting_BackFade As Integer
        Get
            Return _backFade
        End Get
        Set(value As Integer)
            _backFade = Math.Clamp(value, -100, 100)
        End Set
    End Property

    ''' <summary>FONDO DIRECCIONAL: el punto claro del degradado se corre hacia donde apunta el rig, en vez
    ''' de quedar centrado.
    ''' <para>Apagado = viñeta CENTRADA. El default es el de <see cref="Default_Background"/>.</para>
    ''' <para>No hay rama por <see cref="Setting_LightsFollowCamera"/>: la direccion que consume el shader
    ''' es <c>LightRigUniforms.KeyDir</c>, que <c>ResolveFrameLights</c> ya entrega ROTADA cuando la casilla
    ''' esta prendida. Transformarla por <c>matView</c> da, con la casilla prendida, una direccion de vista
    ''' constante al orbitar (el punto claro no se desliza) y, con la casilla apagada, una que acompaña al
    ''' mundo. Los dos comportamientos salen de la misma cuenta.</para></summary>
    Public Property Setting_BackFadeDirectional As Boolean = Default_Background().Directional


    Public Property Settings_Camara As CameraSettings = Default_CameraSettings()
    ' Settings_Build moved to WM_Config
    Public Property Settings_RenderGrid As RenderGridSettings = Default_RenderGrid_Settings()
    ''' <summary>THE ONE DEFAULT OF THE FLOOR (the floor has one owner, the config: FloorRenderer reads it every time). Size 2000 (user,
    ''' pre_s7\decisiones_usuario.md:111, "Ok 2.000"; it was 400), step 20 (the config's, kept), off. Not the engine's: the game has no floor.</summary>
    Public Shared Function Default_RenderGrid_Settings() As RenderGridSettings
        Return New RenderGridSettings With {.Enabled = False, .Size = 2000, .StepSize = 20}
    End Function
    ''' <summary>THE ONE DEFAULT COLOUR OF THE FLOOR'S TILES: WhiteSmoke, a lighter grey than the background's (user, 1-jan-2027).</summary>
    Public Shared Function Default_RenderFloorColor() As Color
        Return Color.FromKnownColor(KnownColor.WhiteSmoke)
    End Function
    ''' <summary>THE ONE DEFAULT COLOUR OF THE FLOOR'S GROUT: LightGray, the Rendering tab's reset (user, pre_s7\decisiones_usuario.md:112, Q17). It
    ''' replaces the config's White and FloorRenderer's own ControlLight; LightRigForm's reset reads it.</summary>
    Public Shared Function Default_RenderGridColor() As Color
        Return Color.FromKnownColor(KnownColor.LightGray)
    End Function
    ' Default_Build_Settings moved to WM_Config
    Public Shared Function Default_CameraSettings() As CameraSettings
        Return New CameraSettings With {.ResetAngles = True, .ResetZoom = True, .FreezeCamera = False}
    End Function
    Public Property Setting_TBN As TBNOptions = DefaultTBNOptions()

    ' Instancia única accesible desde cualquier parte
    Public Shared Property Current As Config_App = New Config_App()

    ' Ruta fija al archivo de configuración en la carpeta de la aplicación
    Private Shared ReadOnly ConfigFilePath As String = Path.Combine(Application.StartupPath, "config.json")

    ''' <summary>The program binary cache's folder (ProgramBinaryCache, S0-A): ShaderCache next to config.json, the app's own folder -
    ''' never the GL driver's cache (user order 27-oct-2026).</summary>
    Friend Shared ReadOnly ShaderCacheDirectory As String = Path.Combine(Path.GetDirectoryName(ConfigFilePath), "ShaderCache")

    Public Sub New()
        Try
            If FO4ExePath = "" Then
                FO4ExePath = IO.Path.Combine(IO.Path.GetDirectoryName(IO.Path.GetDirectoryName(IO.Path.GetDirectoryName(IO.Path.GetDirectoryName(Application.ExecutablePath)))), "Fallout4.exe")
            End If
            ' BS/OS auto-detection moved to WM_Config.AutoDetectBSPaths()
        Catch ex As Exception
        End Try
    End Sub

    ' Allowed_To_Clone moved to WM_Config

    Public Shared Sub SaveConfig()
        JsonConfigIO.Save(Current, ConfigFilePath, "configuration")
    End Sub

    ''' <summary>El aviso de un host que no declaro el default por app de un ajuste (S5 F4.6: una sola forma para los dos ajustes): una
    ''' linea en el log, no un error; vale la reserva True (ResolverPorApp).</summary>
    Private Shared Sub AvisarDefaultNoDeclarado(valor As Boolean?, nombre As String, queHace As String)
        If valor.HasValue Then Return
        Logger.LogLazy(Function() $"[CFG] {nombre} no declarado por el host; se asume True ({queHace}).")
    End Sub

    Public Shared Sub LoadConfig()
        Dim cfg = JsonConfigIO.Load(Of Config_App)(ConfigFilePath, "configuration")
        If cfg IsNot Nothing Then
            Current = cfg
            SeedRememberedPaths()   ' in memory only, so it does not count for hayQueGrabar
            ' TODA rama que MUTE `Current` aca tiene que marcar `hayQueGrabar`: la de TBN corre UNA VEZ por
            ' version, asi que no hay "grabado gratis" del que colgarse — sin la marca, la reparacion queda
            ' SOLO EN MEMORIA y se rehace el mismo trabajo en cada arranque.
            Dim hayQueGrabar As Boolean = False
            ' NO se resuelve ni se graba Setting_ShowHelperShapes acá: `Nothing` es un estado
            ' persistente y round-trippeable, y resolverlo en lectura evita la llave de versión y el
            ' write-on-load. Ver el doc de esa propiedad. Lo único que se hace es DELATAR al host que no
            ' declaró su default, porque el fallback silencioso sería "mostrar" en un visor.
            AvisarDefaultNoDeclarado(DefaultShowHelperShapes, "DefaultShowHelperShapes", "mostrar helper shapes")
            ' (rev-98: el default de la vista compuesta lo delata DrawHiddenSegmentsEfectivo cuando una vista compuesta lo resuelve sin
            ' declaracion; aca delataria a Wardrobe Manager y Nif Explorer, que no tienen vista compuesta)
            If Current.Settings_RenderGrid.Size = 0 Then
                Current.Settings_RenderGrid = Default_RenderGrid_Settings()
                hayQueGrabar = True
            End If
            ' The shadows and the rig of v3 as one rule (MigrateShadowsAndRig: the keys renamed, the ranges), logged and saved once.
            For Each l In MigrateShadowsAndRig(Current, ConfigFilePath)
                Logger.LogLazy(Function() l)
                hayQueGrabar = True
            Next
            ' The background a config saved before its keys showed (KeepBackgroundOfOldConfig), logged and saved once.
            For Each l In KeepBackgroundOfOldConfigFrom(Current, ConfigFilePath)
                Logger.LogLazy(Function() l)
                hayQueGrabar = True
            Next
            ' MIGRACION POR VERSION DE OPCIONES. Una opcion NUEVA no esta en el config.json de un
            ' usuario existente, y TBNOptions es una Structure: el deserializador la deja en False/0, o sea
            ' que la estrenaria APAGADA sin haberlo pedido. Si el archivo declara una version anterior,
            ' `RepararOpcionesTBN` repone los defaults COMPLETOS — SI, eso pisa lo que el usuario haya
            ' elegido; es decision suya y esta explicada en el doc de esa funcion.
            ' La migracion es PURA y vive alla: aca solo se decide si hace falta, se aplica y se graba.
            ' Separarla es lo que permite que el gate `weld-epsilon` la pruebe sin tocar el config del
            ' usuario ni el disco.
            If Current.Setting_TBN.OptionsVersion < RecalcTBN.VersionDeOpcionesTBN Then
                Current.Setting_TBN = RepararOpcionesTBN(Current.Setting_TBN)
                hayQueGrabar = True
            End If
            If hayQueGrabar Then SaveConfig()
        End If
    End Sub

    ''' <summary>CONFIG VIEJO ⇒ DEFAULTS COMPLETOS. Sin ramas, sin centinelas, sin casos por campo.
    '''
    ''' <para><b>Decisión expresa del usuario.</b> PROHIBIDO volver a las ramas por versión con un
    ''' centinela por campo: no hay valor libre que sirva de centinela —el ángulo 0 SÍ es elegible desde la
    ''' UI, y usarlo como "no elegido" revierte en silencio lo que el usuario eligió— y cada versión nueva
    ''' agrega una rama que se puede olvidar.</para>
    '''
    ''' <para>La regla es una línea: <b>si el archivo declara una versión anterior a la vigente, se
    ''' reponen TODOS los defaults.</b> Sí, eso pisa lo que el usuario hubiera elegido en esos campos —
    ''' es el precio, y está aceptado: un cambio de versión significa que los criterios cambiaron, y
    ''' arrancar con los defaults nuevos es preferible a arrastrar una mezcla que nadie eligió.</para>
    '''
    ''' <para>Al agregar una opción: subir <c>RecalcTBN.VersionDeOpcionesTBN</c> y listo. No hay rama
    ''' que escribir, así que tampoco hay rama que olvidarse.</para>
    '''
    ''' <para>ES PURA a propósito: no lee ni escribe <c>Current</c> ni el disco, así que el gate
    ''' <c>weld-epsilon</c> la puede probar sin arrancar la app con un config fabricado.</para></summary>
    Friend Shared Function RepararOpcionesTBN(original As RecalcTBN.TBNOptions) As RecalcTBN.TBNOptions
        If original.OptionsVersion >= RecalcTBN.VersionDeOpcionesTBN Then Return original
        Return RecalcTBN.DefaultTBNOptions()
    End Function


    Public Shared Function Check_FOFolder() As Boolean
        If IO.File.Exists(Current.FO4ExePath) = False Then Return False
        If IO.Directory.Exists(IO.Path.Combine(IO.Path.GetDirectoryName(Current.FO4ExePath), "Data")) = False Then Return False
        Return True
    End Function
    ' Check_BSFolder, Check_OsFolder, Check_All_Folder moved to WM_Config
    ''' <summary>¿Se puede CARGAR el esqueleto configurado? ⛔⛔ Tiene que contestar lo MISMO que el
    ''' loader, porque es la misma pregunta: acá decía sólo <c>IO.File.Exists</c> —disco y nada más—
    ''' mientras <c>SkeletonInstance.LoadFromConfig</c> resuelve el archivo suelto Y, si no está, la
    ''' entrada del diccionario (BA2/BSA), con el comentario explícito de que lo hace para «mantener
    ''' correcto el indicador de esqueleto disponible».
    ''' <para>Con las dos sedes discrepando, un esqueleto que vive SÓLO dentro de un archive —el caso
    ''' normal en vanilla— se cargaba perfecto y este chequeo decía que no estaba: cruz roja en el
    ''' diálogo de configuración, y peor, el auto-detector de rutas lo tomaba como «falta» y PISABA la
    ''' elección del usuario con el de BodySlide, sin avisar. El defecto no lo trajo el selector nuevo;
    ''' el selector nuevo lo hizo alcanzable desde el diálogo donde este chequeo se mira.</para></summary>
    Public Shared Function Check_Skeleton() As Boolean
        Return SkeletonState().GetValueOrDefault(False)
    End Function

    ''' <summary><see cref="Check_Skeleton"/> with its third answer: Nothing = not known yet. The skeleton is not a loose file and the files loaded are
    ''' not those of the configured Data (a setup window with the other game chosen, before they are loaded): it may be in one of its archives. Outside that
    ''' Data there is no archive to wait for: a file that is not there is missing.</summary>
    Public Shared Function SkeletonState() As Boolean?
        Dim ruta = Current.SkeletonPath
        If String.IsNullOrEmpty(ruta) Then Return False
        If IO.File.Exists(ruta) Then Return True
        Dim data = Current.DataPath
        If data = "" Then Return False
        ' Mismo camino que el loader: la clave del diccionario es la ruta RELATIVA a Data.
        Try
            Dim clave = IO.Path.GetRelativePath(data, ruta)
            If IO.Path.IsPathRooted(clave) OrElse clave = ".." OrElse clave.StartsWith("..\", StringComparison.Ordinal) Then Return False
            If Not FilesDictionary_class.IsMountedData(data) Then Return Nothing
            Return FilesDictionary_class.Dictionary.ContainsKey(clave)
        Catch
            Return False
        End Try
    End Function
End Class

''' <summary>rev-98 del cierre S5 (P-1 del 14-nov; coordinador 25-nov): la clase de vista de la casilla "Render hidden segments", que guarda
''' un valor por clase (<see cref="Config_App.DrawHiddenSegmentsEfectivo"/> / <see cref="Config_App.SetDrawHiddenSegments"/>). La clase de
''' una forma sale de su ensamblaje (<c>GameAttachLaw.IsActorPiece</c>, la sede de rev-109); la de un control, de sus formas
''' (<see cref="PreviewModel.HiddenSegmentsViewOf"/>); la del dialogo del rig, de su anfitrion (constructor de <see cref="LightRigForm"/>).</summary>
Public Enum HiddenSegmentsView
    ''' <summary>Una pieza suelta: ninguna forma es pieza de un actor (Wardrobe Manager, Nif Explorer, los selectores, Item Sorter,
    ''' SafeScrap). Inicial <see cref="Config_App.LooseViewDefault"/> en toda app.</summary>
    Loose = 0
    ''' <summary>Las piezas de un actor (NPC Manager y sus editores por NpcRenderHost). Inicial
    ''' <see cref="Config_App.DefaultDrawHiddenSegments"/> de la app.</summary>
    Composite = 1
End Enum

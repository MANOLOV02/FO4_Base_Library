Imports System.IO
Imports System.Threading.Tasks
Imports FO4_Base_Library

''' <summary>Preflight COMPARTIDO (NPC Manager, Item_Sorter): una sola sede para elegir el juego, las rutas
''' (exe, Plugins.txt, INIs) y los plugins a cargar, validar masters, cargar y montar el diccionario de Data.
''' Lo propio de cada app entra por las propiedades de configuracion y los hooks Protected Overridable
''' (LoadSavedSelection, SaveSelection, SavePathsConfig, OnGameCommitted, RunPostLoadStepsAsync); los defaults
''' son neutros. Mudado de FO4_NPC_Manager\Preflight_Form.vb (que queda como subclase) SIN cambiar su conducta.
'''
''' Preflight dialog: el usuario apunta a Fallout4.exe y elige qué plugins cargar
''' (activos pre-tickeados; inactivos también tickeables). Implicit masters (Fallout4.esm + DLCs)
''' salen pre-tickeados pero NO bloqueados — si el usuario los destilda problema suyo.
'''
''' On OK: persiste FO4ExePath, dispara la carga de plugins + BA2/BSA con progress bar visible
''' (UI no se congela: Task.Run + IProgress(Of T) marshaling). Cuando termina, expone
''' <see cref="LoadedPluginManager"/> + <see cref="LoadedDataPath"/> para que MainForm los consuma
''' sin re-cargar.</summary>
Partial Public Class LoadOrderPreflight_Form

    ' Fixed resolution for the byte-progress (Detail) bar in BOTH phases (plugin bytes, then mounted-
    ' archive bytes). BytesDone/BytesTotal are Longs whose total can exceed Int32 (Fallout4.esm alone
    ' ~300MB, full set > 2GB), so we map the ratio onto this fixed Integer scale instead of feeding raw
    ' byte counts into ProgressBar.Value.
    Private Const DetailBarScale As Integer = 1000

    ' The game's load order for this installation (Plugins.txt, the .ccc and the plugins of Data): what the rows start
    ' from, what the notes about the game come from and what the selection is ordered with. Nothing while there is no Data.
    Private _game As EngineLoadOrder.Resolution = Nothing

    ' Master list of plugins found in Data\, in stable display order (actives first per load
    ' order, then inactives alphabetical). Survives filter changes so OK can rebuild
    ' SelectedPlugins in load order even when the ListView only contains filtered rows.
    Private ReadOnly _allRows As New List(Of PluginRow)

    ' Set of currently-checked plugin filenames (case-insensitive). Kept in sync with the
    ' ListView checks but lives separately so filtering can hide/show rows without losing
    ' check state — ListView re-populate during filter would otherwise wipe Checked flags.
    Private ReadOnly _checkedPlugins As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ' Re-entrancy guard around programmatic ItemChecked: set during ApplyFilter's bulk repopulate
    ' and during Mark/Unmark loops so the user-driven OnItemChecked handler doesn't double-track
    ' or fight the source-of-truth update.
    Private _suspendItemChecked As Boolean = False

    ' Checked plugins that have at least one direct master not satisfied (missing on disk OR not
    ' checked), or whose header could not be read. Drives the red row color and the OK gate. Recomputed
    ' in-memory on every check change.
    Private ReadOnly _brokenPlugins As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    Private Structure PluginRow
        Public Name As String
        Public IsActive As Boolean
    End Structure

    ''' <summary>Plugins picked by the user, in the order they appear in the ListView.</summary>
    Public ReadOnly Property SelectedPlugins As New List(Of String)

    ''' <summary>PluginManager fully loaded with the user's selection. Null until OK + load completes.</summary>
    Public Property LoadedPluginManager As PluginManager

    ''' <summary>Data path resolved from FO4ExePath. Empty until OK + load completes.</summary>
    Public Property LoadedDataPath As String = ""

    ' ============================================================================================== configuracion de la app

    ''' <summary>Titulo de la ventana (la app le pone su nombre y version).</summary>
    Public Property WindowTitle As String = "Setup"

    ''' <summary>Juegos que la app admite. Nothing = los dos. Con UN solo juego el selector queda fijo en el y la
    ''' auto-deteccion por nombre de exe no lo mueve.</summary>
    Public Property AllowedGames As Config_App.Game_Enum() = Nothing

    ''' <summary>Carpeta de las caches del diccionario de Data.</summary>
    Public Property CacheDirectory As String = IO.Path.Combine(Application.StartupPath, "Caches")

    ''' <summary>Firmas a leer de los plugins. Nothing = el filtro por defecto del lector (el de NPC Manager).</summary>
    Public Property SignatureFilter As HashSet(Of String) = Nothing

    ''' <summary>Idioma de los STRINGS forzado por la app (p. ej. -l:). Nothing = el del Fallout4.ini.</summary>
    Public Property LanguageOverride As String = Nothing

    ''' <summary>False = la app no guarda la seleccion: se oculta la casilla «Remember».</summary>
    Public Property RememberSelectionSupported As Boolean = True

    ' ============================================================================================== hooks (defaults neutros)

    ''' <summary>La ultima seleccion confirmada para ese juego (su orden literal), o vacio.</summary>
    Protected Overridable Function LoadSavedSelection(game As Config_App.Game_Enum) As IEnumerable(Of String)
        Return Array.Empty(Of String)()
    End Function

    ''' <summary>Guarda la seleccion (orden literal de la grilla) o la BORRA con Nothing (el usuario destildo «Remember»).</summary>
    Protected Overridable Sub SaveSelection(game As Config_App.Game_Enum, literalOrNothing As List(Of String))
    End Sub

    ''' <summary>Persiste las rutas (exe, overrides de Plugins.txt e INIs) que viven en Config_App.</summary>
    Protected Overridable Sub SavePathsConfig()
        Config_App.SaveConfig()
    End Sub

    ''' <summary>El juego queda FIJADO (antes de cargar): la app aplica lo que depende del juego.</summary>
    Protected Overridable Sub OnGameCommitted(game As Config_App.Game_Enum)
    End Sub

    ''' <summary>Pasos propios de la app despues de cargar plugins y montar Data, dentro del mismo Try (un error cae en el
    ''' mismo «Load failed»). setStatus escribe la linea de progreso.</summary>
    Protected Overridable Function RunPostLoadStepsAsync(pm As PluginManager, dataPath As String,
                                                        selected As IReadOnlyList(Of String),
                                                        setStatus As Action(Of String)) As Task
        Return Task.CompletedTask
    End Function

    Private ReadOnly Property SingleGame As Boolean
        Get
            Return AllowedGames IsNot Nothing AndAlso AllowedGames.Length = 1
        End Get
    End Property

    Private Sub Preflight_Form_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        ' La version, TAMBIEN aca: esta es la PRIMERA ventana que ve el usuario de NPC Manager, y es la
        ' que estaba en pantalla en el reporte de instalacion mezclada. El nombre sigue saliendo del
        ' Designer; aca solo se le intercala el numero antes del guion.
        Me.Text = WindowTitle
        CheckBoxPersistSelection.Visible = RememberSelectionSupported
        WireOrderTooltips()
        If SingleGame Then Config_App.Current.Game = AllowedGames(0)
        ' Seed the game selector from the persisted config, then let an already-configured exe filename
        ' auto-correct it (Fallout4.exe → FO4, SkyrimSE.exe → Skyrim). This keeps returning FO4 users on
        ' FO4 even though the shared library's Game default is Skyrim. SelectedIndexChanged persists the
        ' choice back into Config_App.Current.Game.
        ComboBoxGame.SelectedIndex = CInt(Config_App.Current.Game)
        ComboBoxGame.Enabled = Not SingleGame
        AutoDetectGameFromExe(Config_App.Current.FO4ExePath)
        TextBoxExePath.Text = Config_App.Current.FO4ExePath
        RefreshPathRows()
        RefreshPluginList()
    End Sub

    Private Sub ButtonBrowse_Click(sender As Object, e As EventArgs) Handles ButtonBrowse.Click
        Dim chosen = BrowseForExe(Config_App.FolderToBrowseExe(TextBoxExePath.Text), Config_App.Current.Game)
        If String.IsNullOrEmpty(chosen) Then Return
        ' Sync the game combo to the exe the user just picked (a Skyrim exe flips the selector to SSE).
        AutoDetectGameFromExe(chosen)
        UseExe(chosen)
    End Sub

    ''' <summary>The executable the user picked, or the one remembered for the game the user changed to, becomes the one in use.</summary>
    Private Sub UseExe(exePath As String)
        Config_App.Current.FO4ExePath = exePath
        TextBoxExePath.Text = exePath
        ' El exe es de donde sale la variante (plana / VR) y por lo tanto los candidatos de carpeta, así que
        ' las dos filas de abajo se recalculan. Un override que el usuario haya fijado NO se toca: lo fijó
        ' porque el automático no le servía, y borrárselo al re-elegir el exe sería pisarle la config.
        RefreshPathRows()
        RefreshPluginList()
    End Sub

    ' ==============================================================================================
    ' Plugins.txt / carpeta de INIs — automático con opción de fijarlo a mano, persistido POR JUEGO
    ' ==============================================================================================

    ''' <summary>Vuelca en las dos filas lo que resolvió <see cref="GamePathsResolver"/> y deja dicho de
    ''' dónde salió cada valor. Es barato: la resolución está memoizada por (exe, juego, overrides), así que
    ''' llamar a esto en cada cambio de la UI no vuelve a tocar el disco.</summary>
    Private Sub RefreshPathRows()
        Dim r = GamePathsResolver.Resolve()

        FillPathRow(TextBoxPluginsTxt, ButtonAutoPluginsTxt, r.PluginsTxtPath, r.PluginsTxtOrigin)
        FillPathRow(TextBoxIniDir, ButtonAutoIniDir, r.IniDir, r.IniDirOrigin)

        LabelPathsStatus.Text = r.StatusLine
        LabelPathsStatus.ForeColor = If(r.Problem <> "", Color.Firebrick, SystemColors.GrayText)
    End Sub

    ''' <summary>Una fila. El COLOR es el que dice si el valor es del usuario o derivado: gris = lo dedujo la
    ''' app, negro = lo fijaste vos. "Auto" sólo se habilita cuando hay algo que devolver a automático, así
    ''' que un usuario sin override no puede tocar un botón que no haría nada.</summary>
    Private Shared Sub FillPathRow(box As TextBox, autoButton As Button, value As String,
                                   origin As GamePathsResolver.PathOrigin)
        Select Case origin
            Case GamePathsResolver.PathOrigin.UserOverride
                box.Text = value
                box.ForeColor = SystemColors.WindowText
                autoButton.Enabled = True
            Case GamePathsResolver.PathOrigin.AutoTable
                box.Text = value
                box.ForeColor = SystemColors.GrayText
                autoButton.Enabled = False
            Case Else
                box.Text = ""
                box.PlaceholderText = "Not found — click Browse..."
                box.ForeColor = SystemColors.GrayText
                autoButton.Enabled = False
        End Select
    End Sub

    Private Sub ButtonBrowsePluginsTxt_Click(sender As Object, e As EventArgs) Handles ButtonBrowsePluginsTxt.Click
        Using dlg As New OpenFileDialog()
            dlg.Title = "Select the game's Plugins.txt"
            dlg.Filter = "Plugins.txt|Plugins.txt|Text files (*.txt)|*.txt|All files (*.*)|*.*"
            dlg.CheckFileExists = True
            dlg.CheckPathExists = True
            dlg.Multiselect = False
            Dim start = InitialDirFor(TextBoxPluginsTxt.Text)
            If start <> "" Then dlg.InitialDirectory = start
            If dlg.ShowDialog() <> DialogResult.OK Then Return
            Config_App.Current.SetActivePluginsTxtOverride(dlg.FileName)
        End Using
        RefreshPathRows()
        ' El load order acaba de cambiar ⇒ la clasificación activo/inactivo de la lista ya no vale.
        RefreshPluginList()
    End Sub

    Private Sub ButtonAutoPluginsTxt_Click(sender As Object, e As EventArgs) Handles ButtonAutoPluginsTxt.Click
        Config_App.Current.SetActivePluginsTxtOverride("")
        RefreshPathRows()
        RefreshPluginList()
    End Sub

    Private Sub ButtonBrowseIniDir_Click(sender As Object, e As EventArgs) Handles ButtonBrowseIniDir.Click
        Using dlg As New FolderBrowserDialog()
            dlg.Description = $"Select the folder holding {GamePathsResolver.IniBaseName(Config_App.Current.Game)}.ini"
            dlg.UseDescriptionForTitle = True
            Dim start = If(TextBoxIniDir.Text <> "" AndAlso Directory.Exists(TextBoxIniDir.Text), TextBoxIniDir.Text, "")
            If start <> "" Then dlg.SelectedPath = start
            If dlg.ShowDialog() <> DialogResult.OK Then Return
            Config_App.Current.SetActiveGameIniDirOverride(dlg.SelectedPath)
        End Using
        RefreshPathRows()
    End Sub

    Private Sub ButtonAutoIniDir_Click(sender As Object, e As EventArgs) Handles ButtonAutoIniDir.Click
        Config_App.Current.SetActiveGameIniDirOverride("")
        RefreshPathRows()
    End Sub

    ''' <summary>Carpeta desde la que abrir el diálogo, o "" si no hay ninguna usable. El valor de la caja
    ''' puede ser una ruta que NO existe (el automático la compone igual para poder mostrarla), así que se
    ''' comprueba antes de pasársela al diálogo.</summary>
    Private Shared Function InitialDirFor(currentPath As String) As String
        If String.IsNullOrEmpty(currentPath) Then Return ""
        Try
            Dim dir = IO.Path.GetDirectoryName(currentPath)
            If Not String.IsNullOrEmpty(dir) AndAlso Directory.Exists(dir) Then Return dir
        Catch
        End Try
        Return ""
    End Function

    ''' <summary>Game selector changed: persist the choice into Config_App.Current.Game. The plugin list
    ''' depends on the Data folder (derived from the exe path), not the game, so it is NOT re-enumerated
    ''' here — a game switch on the same exe keeps the list; picking the other game's exe re-lists via
    ''' ButtonBrowse. The final encoding init for the chosen game happens in ButtonOk before loading.</summary>
    Private Sub ComboBoxGame_SelectedIndexChanged(sender As Object, e As EventArgs) Handles ComboBoxGame.SelectedIndexChanged
        If ComboBoxGame.SelectedIndex < 0 Then Return
        Config_App.Current.Game = CType(ComboBoxGame.SelectedIndex, Config_App.Game_Enum)
        ' Plugins.txt y los .ini SÍ dependen del juego, y los overrides son por juego: cambiar de juego
        ' cambia de slot, así que las dos filas se repintan con lo que corresponda al juego nuevo.
        RefreshPathRows()
    End Sub

    ''' <summary>The USER changed the game: the executable remembered for it, if it still exists, becomes the one in use, as if picked with Browse;
    ''' without one nothing else changes. This event is only the user's: the changes of the form itself (the seed at Load, the detection from
    ''' the exe) raise SelectedIndexChanged alone, so the two never answer each other.</summary>
    Private Sub ComboBoxGame_SelectionChangeCommitted(sender As Object, e As EventArgs) Handles ComboBoxGame.SelectionChangeCommitted
        Dim game = CType(ComboBoxGame.SelectedIndex, Config_App.Game_Enum)
        If ComboBoxGame.SelectedIndex < 0 OrElse game = Config_App.Current.Game Then Return
        Config_App.Current.Game = game
        Dim exe = Config_App.Current.RememberedExe(game)
        If exe <> "" AndAlso File.Exists(exe) Then UseExe(exe)
    End Sub

    ''' <summary>Set the game combo from an exe filename (<see cref="Config_App.GameOfExe"/>). No-op when the name is neither
    ''' game's, so a non-standard exe name leaves the current selection intact.</summary>
    Private Sub AutoDetectGameFromExe(exePath As String)
        If SingleGame Then Return
        Dim game = Config_App.GameOfExe(exePath)
        If game.HasValue Then ComboBoxGame.SelectedIndex = CInt(game.Value)
    End Sub

    Private Shared Function BrowseForExe(initialDir As String, game As Config_App.Game_Enum) As String
        Dim exeName = If(game = Config_App.Game_Enum.Skyrim, "SkyrimSE.exe", "Fallout4.exe")
        Using dlg As New OpenFileDialog()
            dlg.Title = $"Select {exeName}"
            dlg.Filter = $"{exeName}|{exeName}|EXE files (*.exe)|*.exe"
            dlg.CheckFileExists = True
            dlg.CheckPathExists = True
            dlg.Multiselect = False
            If Not String.IsNullOrEmpty(initialDir) AndAlso Directory.Exists(initialDir) Then
                dlg.InitialDirectory = initialDir
            End If
            If dlg.ShowDialog() = DialogResult.OK Then Return dlg.FileName
        End Using
        Return ""
    End Function

    ''' <summary>Re-scan Data\ for plugins, classify each (active / inactive), pre-check the active
    ''' ones. Order: active load order first (engine order), then inactives sorted alphabetically — or the
    ''' last confirmed selection on top (<see cref="EngineLoadOrder.ApplySaved"/>, the same call the headless bake makes).
    ''' Result is cached in _allRows + _checkedPlugins; ApplyFilter renders the visible subset.
    ''' <para>The headers of the plugins are read here, once per version of each file, in parallel; every validation after this is a lookup in
    ''' <see cref="_game"/>.</para></summary>
    Private Sub RefreshPluginList()
        _allRows.Clear()
        _checkedPlugins.Clear()
        _brokenPlugins.Clear()
        _game = Nothing
        ListViewPlugins.Items.Clear()
        ButtonOk.Enabled = False
        LabelStatus.Text = ""

        If Not Config_App.Check_FOFolder() Then
            LabelStatus.Text = "Pick the game .exe to enumerate plugins."
            Return
        End If

        _game = PluginManager.ResolveLoadOrder()

        ' Last selection the user confirmed with OK for THIS game wins over the actives default (see
        ' LoadSavedSelection; in NPC Manager NPC_Config.PreflightSelection_FO4/_SSE), with its order: it is the user's own
        ' Plugins.txt, that they may have arranged by hand with ▲/▼. A plugin saved last run and since uninstalled just drops
        ' out; if nothing survives, the actives stay ticked, so the first run and a moved install both open on the game's order.
        '
        ' The checkbox MIRRORS what we found: ticked = "there was a stored selection and you're looking
        ' at it" (so pressing OK keeps it up to date), unticked = "nothing stored, this is the actives
        ' default". Unticking it and pressing OK is the opt-out — see ButtonOk_Click.
        Dim seleccion = EngineLoadOrder.ApplySaved(_game, LoadSavedSelection(Config_App.Current.Game))
        Dim activos As New HashSet(Of String)(_game.Active, StringComparer.OrdinalIgnoreCase)
        _allRows.AddRange(seleccion.Rows.Select(Function(n) New PluginRow With {.Name = n, .IsActive = activos.Contains(n)}))
        _checkedPlugins.UnionWith(seleccion.Checked)
        ' The stored order is the one the user left, so from here on the grid is THEIRS: the reset button is the only way back to
        ' the game's order.
        _orderIsUserDefined = seleccion.FromSaved
        CheckBoxPersistSelection.Checked = seleccion.FromSaved

        RebuildPlan()
        RecomputeValidation()
        ApplyFilter()
    End Sub

    ''' <summary>Recompute which CHECKED plugins have an unsatisfied direct master — i.e. a master
    ''' missing on disk OR present but not checked — then repaint row colors and gate OK. Pure
    ''' in-memory lookups, so it's cheap to call on every single
    ''' check toggle and once after each bulk operation.</summary>
    Private Sub RecomputeValidation()
        If _game Is Nothing Then
            ButtonOk.Enabled = False
            ButtonCheckMasters.Visible = False
            Return
        End If

        _brokenPlugins.Clear()
        For Each pluginName In _checkedPlugins
            ' Nothing = its header could not be read, so its dependencies are UNKNOWN. Unknown counts
            ' as broken: letting it load means every reference it owns resolves against a master list
            ' we never saw. Un master sin resolver contagia igual a cualquier plugin que dependa de él.
            Dim masters = _game.Data.Find(pluginName).Masters
            If masters Is Nothing OrElse masters.Any(Function(m) Not _checkedPlugins.Contains(m)) Then _brokenPlugins.Add(pluginName)
        Next

        For Each it As ListViewItem In ListViewPlugins.Items
            ApplyRowColor(it)
        Next

        ' OK requires at least one plugin checked (empty selection has nothing to load), no checked
        ' plugin with unsatisfied masters, and no circle of masters among the checked ones: there is no order to load it in, and
        ' LoadAllPlugins rejects it. Every other note is a warning.
        ButtonOk.Enabled = (_checkedPlugins.Count > 0 AndAlso _brokenPlugins.Count = 0 AndAlso _plan.Cycle Is Nothing)
        ' "Check Masters" affordance: shown whenever a checked plugin is broken. Clicking ticks the
        ' fixable masters (present on disk) transitively and reports any that are missing on disk.
        ButtonCheckMasters.Visible = (_brokenPlugins.Count > 0)
        UpdateStatusLabel()
    End Sub

    ''' <summary>Walk the master dependency graph of every CHECKED plugin (following only masters
    ''' present on disk, so the walk stops at missing ones) and split the requirements into:
    ''' <paramref name="toCheck"/> = present-on-disk masters not yet checked (the transitive set the
    ''' "Check Masters" button will tick), and <paramref name="missing"/> = masters not present on
    ''' disk, mapped to the plugins that require them. Pure in-memory over the cached master lists.</summary>
    Private Sub CollectMasterClosure(ByRef toCheck As List(Of String),
                                     ByRef missing As Dictionary(Of String, List(Of String)))
        toCheck = New List(Of String)
        missing = New Dictionary(Of String, List(Of String))(StringComparer.OrdinalIgnoreCase)
        Dim toCheckSet As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim queue As New Queue(Of String)
        For Each pluginName In _checkedPlugins : queue.Enqueue(pluginName) : Next

        While queue.Count > 0
            Dim p = queue.Dequeue()
            If Not seen.Add(p) Then Continue While
            Dim masters = _game.Data.Find(p)?.Masters
            If masters Is Nothing Then Continue While
            For Each m In masters
                If _game.Data.Find(m) IsNot Nothing Then
                    ' Present on disk → fixable. Tick if not already checked; follow its own chain.
                    If Not _checkedPlugins.Contains(m) AndAlso toCheckSet.Add(m) Then toCheck.Add(m)
                    queue.Enqueue(m)
                Else
                    ' Missing on disk → can't be ticked; record which plugin needs it.
                    Dim reqs As List(Of String) = Nothing
                    If Not missing.TryGetValue(m, reqs) Then
                        reqs = New List(Of String)
                        missing(m) = reqs
                    End If
                    If Not reqs.Contains(p) Then reqs.Add(p)
                End If
            Next
        End While
    End Sub

    ''' <summary>Resolve the masters of the checked selection: tick every fixable (present-on-disk)
    ''' master transitively so the broken plugins go green, then — if any required master is missing
    ''' from Data\ — inform the user which files are missing and which plugins need them.</summary>
    Private Sub ButtonCheckMasters_Click(sender As Object, e As EventArgs) Handles ButtonCheckMasters.Click
        Dim toCheck As List(Of String) = Nothing
        Dim missing As Dictionary(Of String, List(Of String)) = Nothing
        CollectMasterClosure(toCheck, missing)

        If toCheck IsNot Nothing AndAlso toCheck.Count > 0 Then
            For Each m In toCheck : _checkedPlugins.Add(m) : Next
            ' Cambió el SET de tildados ⇒ la grilla se reconstruye (diferido) para que los checkboxes lo
            ' reflejen, además de recolorear y re-evaluar OK.
            RevalidateAfterCheckChange(checkSetChanged:=True)
        End If

        If missing IsNot Nothing AndAlso missing.Count > 0 Then
            Dim sb As New System.Text.StringBuilder()
            sb.AppendLine("These master files are missing from your Data folder and can't be selected:")
            sb.AppendLine()
            For Each kvp In missing.OrderBy(Function(k) k.Key, StringComparer.OrdinalIgnoreCase)
                sb.AppendLine($"  • {kvp.Key}   (required by: {String.Join(", ", kvp.Value)})")
            Next
            sb.AppendLine()
            sb.AppendLine("Install/enable these plugins, or untick the plugins that depend on them.")
            MessageBox.Show(sb.ToString(), "Missing masters", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End If
    End Sub

    ''' <summary>Color a row from its current state: red if it's a checked plugin with an
    ''' unsatisfied master, orange if its Note column says something, gray if inactive, default otherwise. Row.IsActive is carried in
    ''' it.Tag by ApplyFilter so this stays a pure lookup.</summary>
    Private Sub ApplyRowColor(it As ListViewItem)
        If _brokenPlugins.Contains(it.Text) Then
            it.ForeColor = Color.Red
        ElseIf it.SubItems.Count > COL_NOTE AndAlso it.SubItems(COL_NOTE).Text <> "" Then
            it.ForeColor = Color.DarkOrange
        ElseIf TypeOf it.Tag Is Boolean AndAlso Not CBool(it.Tag) Then
            it.ForeColor = SystemColors.GrayText
        Else
            it.ForeColor = SystemColors.WindowText
        End If
    End Sub

    ''' <summary>Repopulate the ListView from _allRows filtered by TextBoxFilter.Text (case-
    ''' insensitive substring on filename). Restores check state from _checkedPlugins so a
    ''' filter pass doesn't wipe what the user has ticked. Suspends ItemChecked event handling
    ''' during the bulk set so the user-driven handler doesn't fire on every programmatic check.</summary>
    Private Sub ApplyFilter()
        Dim filter As String = If(TextBoxFilter.Text, "").Trim()
        _suspendItemChecked = True
        ListViewPlugins.BeginUpdate()
        Try
            ListViewPlugins.Items.Clear()
            ' Columna "#": el indice EFECTIVO del motor, no el de la grilla. Hace visible la particion, que si
            ' no seria sorpresiva (mover un .esp arriba de un .esm no cambia nada, y con el numero a la vista
            ' se entiende por que). "-" = no tildado, o sea que no entra al load order.
            For Each row In _allRows
                If filter.Length > 0 AndAlso row.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 Then Continue For
                Dim it As New ListViewItem(row.Name)
                it.SubItems.Add(If(row.IsActive, "Active", "Inactive"))
                it.SubItems.Add(LoadNumberOf(row.Name))
                it.SubItems.Add(NoteOf(row.Name))
                it.ToolTipText = it.SubItems(COL_NOTE).Text
                it.Tag = row.IsActive
                it.Checked = _checkedPlugins.Contains(row.Name)
                ApplyRowColor(it)
                ListViewPlugins.Items.Add(it)
            Next
            FillWithTheNoteColumn()
        Finally
            ListViewPlugins.EndUpdate()
            _suspendItemChecked = False
        End Try

        UpdateStatusLabel()
    End Sub

#Region "Orden de carga — la grilla ES un Plugins.txt virtual"

    ' NINGUNA ley vive acá. La grilla del Preflight es un Plugins.txt virtual: las filas tildadas SON el load
    ' order y su posición es la de su línea. Resolver eso al orden en que se cargan y decir qué pasa con cada una es trabajo de
    ' `EngineLoadOrder`, en la librería, donde entra todo por parámetro y el probe puede llamarlo. Este region es UI: mover filas, pintar y
    ' avisar. Las filas no se mueven solas: el orden del juego se ve en la columna "Load #".

    ''' <summary>The order the ticked rows load in. Recomputed on every change of ticks or of order; the "Load #" and "Note" columns and
    ''' the status line come from here, so the UI derives nothing on its own.</summary>
    Private _plan As EngineLoadOrder.SelectionOrder = Nothing
    Private ReadOnly _loadNumber As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>Índices de las columnas en los SubItems (0 = Plugin, 1 = State).
    ''' Nombrados para que reordenar columnas en el Designer no deje un número suelto en el código.</summary>
    Private Const COL_ORDER As Integer = 2
    Private Const COL_NOTE As Integer = 3

    ''' <summary>The last column takes what the others leave (LVSCW_AUTOSIZE_USEHEADER).</summary>
    Private Sub FillWithTheNoteColumn() Handles ListViewPlugins.SizeChanged
        ColumnHeaderNote.Width = -2
    End Sub

    Private Function LoadNumberOf(name As String) As String
        Dim n As Integer
        Return If(_loadNumber.TryGetValue(name, n), n.ToString(), "-")
    End Function

    Private Function NoteOf(name As String) As String
        Return If(_plan Is Nothing, "", _plan.NoteOf(name, _checkedPlugins.Contains(name)))
    End Function

    ''' <summary>El orden de la grilla lo definió el USUARIO (movió filas, o se restauró el que había guardado)
    ''' y no sale del load order del juego. Se muestra en la barra de estado: si no se ve en ningún lado, el
    ''' usuario no tiene forma de saber que lo que mira ya no es el orden del juego, ni de qué le devuelve el
    ''' botón de reset.</summary>
    Private _orderIsUserDefined As Boolean = False

    ''' <summary>Índice de una fila por nombre en <c>_allRows</c>, o -1. Hace falta porque <c>PluginRow</c> es una
    ''' Structure (:58): no se puede comparar por referencia ni usar <c>Is Nothing</c>, y <c>List.IndexOf</c>
    ''' compararía por VALOR con el <c>Equals</c> reflexivo de <c>ValueType</c>.</summary>
    Private Function IndexOfRow(name As String) As Integer
        For i = 0 To _allRows.Count - 1
            If String.Equals(_allRows(i).Name, name, StringComparison.OrdinalIgnoreCase) Then Return i
        Next
        Return -1
    End Function

    ''' <summary>The order of the ticked rows, by the game's law (<see cref="EngineLoadOrder.Order"/>). It never moves a row.</summary>
    Private Sub RebuildPlan()
        _loadNumber.Clear()
        _plan = Nothing
        If _game Is Nothing Then Return
        _plan = EngineLoadOrder.Order(_game, _allRows.Where(Function(r) _checkedPlugins.Contains(r.Name)).Select(Function(r) r.Name))
        For i = 0 To _plan.Loaded.Count - 1
            _loadNumber(_plan.Loaded(i)) = i
        Next
    End Sub

    ''' <summary>Refresca las columnas "Load #" y "Note" y los colores SIN reconstruir la lista.
    ''' <para>Existe por un CRASH REAL que metí: llamar a <see cref="ApplyFilter"/> (que hace
    ''' <c>Items.Clear()</c>) desde adentro del handler <c>ItemChecked</c> desprende el propio
    ''' <c>ListViewItem</c> que el ListView está procesando, y al pedirle su objeto de accesibilidad tira
    ''' <c>InvalidOperationException: no se puede obtener el objeto accessibility cuando ListViewItem no está
    ''' asociado a listView</c>. O sea: un click en un tilde volteaba la app.</para>
    ''' <para>Regla que queda: <b>nunca reconstruir la grilla desde adentro de un evento del ListView</b>. Lo
    ''' que se puede actualizar en el lugar, se actualiza en el lugar; lo que exige reconstruir se difiere con
    ''' <c>BeginInvoke</c> para que corra cuando el evento ya terminó.</para></summary>
    Private Sub RefreshPlanColumnsInPlace()
        ListViewPlugins.BeginUpdate()
        Try
            For Each it As ListViewItem In ListViewPlugins.Items
                Dim texto = LoadNumberOf(it.Text), nota = NoteOf(it.Text)
                If it.SubItems(COL_ORDER).Text <> texto Then it.SubItems(COL_ORDER).Text = texto
                If it.SubItems(COL_NOTE).Text <> nota Then it.SubItems(COL_NOTE).Text = nota : it.ToolTipText = nota
                ApplyRowColor(it)
            Next
        Finally
            ListViewPlugins.EndUpdate()
        End Try
    End Sub

    ''' <summary>Tildar/destildar cambia el load order (la lista tildada ES el load order): se recalcula y se repinta en el lugar. Ver
    ''' <see cref="RefreshPlanColumnsInPlace"/> para por qué no se reconstruye acá mismo.</summary>
    ''' <param name="checkSetChanged">True cuando cambió QUÉ está tildado por fuera del propio ListView (los
    ''' botones "Only actives" / "Check Masters"). En ese caso hay que RECONSTRUIR
    ''' la grilla para que los checkboxes reflejen <c>_checkedPlugins</c>.
    ''' <para>Sin esto la grilla MENTÍA: los bulk buttons rellenan <c>_checkedPlugins</c> pero
    ''' <see cref="RefreshPlanColumnsInPlace"/> nunca toca
    ''' <c>it.Checked</c>. El usuario veía sus tildes viejos y OK cargaba otra cosa.</para></param>
    Private Sub RevalidateAfterCheckChange(Optional checkSetChanged As Boolean = False)
        RebuildPlan()
        RefreshPlanColumnsInPlace()
        RecomputeValidation()
        ' Diferido SIEMPRE: reconstruir la grilla desde adentro de un evento del ListView desprende el
        ' item que el control está procesando. Ver RefreshPlanColumnsInPlace.
        If checkSetChanged AndAlso Not IsDisposed AndAlso IsHandleCreated Then
            BeginInvoke(Sub()
                            If IsDisposed Then Return
                            ApplyFilter()
                        End Sub)
        End If
    End Sub

    ''' <summary>Vuelve el orden de la grilla al que dicta el JUEGO — exactamente el mismo criterio con el que se arma el diálogo la primera
    ''' vez (<see cref="EngineLoadOrder.ApplySaved"/> sin nada guardado).
    ''' <para>Toca el ORDEN y nada más: no cambia qué está tildado. Son dos ejes independientes y mezclarlos
    ''' haría que "ordenar" borre una selección curada a mano.</para></summary>
    Private Sub ResetOrderToGameLoadOrder()
        If _game Is Nothing Then Return
        Dim porNombre = _allRows.ToDictionary(Function(r) r.Name, Function(r) r, StringComparer.OrdinalIgnoreCase)
        Dim nuevo = EngineLoadOrder.ApplySaved(_game, Nothing).Rows.Select(Function(n) porNombre(n)).ToList()
        _allRows.Clear()
        _allRows.AddRange(nuevo)
        _orderIsUserDefined = False
        RebuildPlan()
        RecomputeValidation()
        ApplyFilter()
    End Sub

    ''' <summary>Los tres botones de orden son simbolos; sin tooltip no se entiende ninguno.</summary>
    Private Sub WireOrderTooltips()
        ' Se registra en components para que lo libere el Dispose del formulario: un ToolTip por apertura del
        ' diálogo, sin dueño, es una fuga chica pero real.
        If components Is Nothing Then components = New System.ComponentModel.Container()
        Dim tip As New ToolTip(components)
        tip.SetToolTip(ButtonMoveUp, "Move up (Alt+Up)")
        tip.SetToolTip(ButtonMoveDown, "Move down (Alt+Down)")
        tip.SetToolTip(ButtonResetOrder, "Reset order to the game load order (Plugins.txt)")
    End Sub

    Private Sub ButtonResetOrder_Click(sender As Object, e As EventArgs) Handles ButtonResetOrder.Click
        ResetOrderToGameLoadOrder()
    End Sub

    ''' <summary>Mueve las filas seleccionadas una posición arriba (<paramref name="delta"/> = -1) o abajo (+1)
    ''' dentro de <c>_allRows</c>, que es el orden literal de este Plugins.txt virtual.
    ''' <para>El movimiento es RELATIVO AL VECINO VISIBLE, no al índice crudo: con un filtro puesto, "subir"
    ''' tiene que dejar la fila arriba de la que el usuario VE arriba, saltando las ocultas. Moviendo de a un
    ''' índice crudo el botón parecería no hacer nada cuando la fila de al lado está filtrada.</para>
    ''' <para>Después de mover se re-resuelve el orden de carga. La selección se conserva.</para></summary>
    Private Sub MoveSelection(delta As Integer)
        If ListViewPlugins.SelectedItems.Count = 0 Then Return

        Dim selNames As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each it As ListViewItem In ListViewPlugins.SelectedItems
            selNames.Add(it.Text)
        Next

        ' Índices en _allRows de lo que se ve ahora, en orden.
        Dim filter As String = If(TextBoxFilter.Text, "").Trim()
        Dim visible As New List(Of Integer)()
        For i = 0 To _allRows.Count - 1
            If filter.Length > 0 AndAlso _allRows(i).Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 Then Continue For
            visible.Add(i)
        Next

        ' Posiciones DENTRO de `visible` que están seleccionadas.
        Dim selVis = Enumerable.Range(0, visible.Count).
                                Where(Function(k) selNames.Contains(_allRows(visible(k)).Name)).ToList()
        If selVis.Count = 0 Then Return

        Dim anchorVis As Integer
        If delta < 0 Then
            anchorVis = selVis.First() - 1
            If anchorVis < 0 Then Return                      ' ya está arriba de todo lo visible
        Else
            anchorVis = selVis.Last() + 1
            If anchorVis > visible.Count - 1 Then Return      ' ya está abajo de todo lo visible
        End If

        ' Sacar el bloque conservando su orden interno y reinsertarlo en la posición del vecino visible.
        Dim block = selVis.Select(Function(k) _allRows(visible(k))).ToList()
        Dim anchorName = _allRows(visible(anchorVis)).Name
        For Each idx In selVis.Select(Function(k) visible(k)).OrderByDescending(Function(i) i)
            _allRows.RemoveAt(idx)
        Next
        Dim at = IndexOfRow(anchorName)
        If at < 0 Then Return
        If delta > 0 Then at += 1
        _allRows.InsertRange(at, block)

        _orderIsUserDefined = True
        RebuildPlan()
        RecomputeValidation()
        ApplyFilter()

        ' Devolver la selección y dejar la primera a la vista.
        ListViewPlugins.SelectedItems.Clear()
        For Each it As ListViewItem In ListViewPlugins.Items
            If selNames.Contains(it.Text) Then it.Selected = True
        Next
        If ListViewPlugins.SelectedItems.Count > 0 Then
            ListViewPlugins.SelectedItems(0).EnsureVisible()
        End If
        ListViewPlugins.Focus()
    End Sub

    Private Sub ButtonMoveUp_Click(sender As Object, e As EventArgs) Handles ButtonMoveUp.Click
        MoveSelection(-1)
    End Sub

    Private Sub ButtonMoveDown_Click(sender As Object, e As EventArgs) Handles ButtonMoveDown.Click
        MoveSelection(1)
    End Sub

    ''' <summary>Alt+↑ / Alt+↓ hacen lo mismo que los botones. Alt y no ↑/↓ pelados porque ésas son la navegación
    ''' normal del ListView y pisarlas rompería el teclado de la grilla.</summary>
    Private Sub ListViewPlugins_KeyDown(sender As Object, e As KeyEventArgs) Handles ListViewPlugins.KeyDown
        If Not e.Alt Then Return
        Dim delta As Integer = 0
        If e.KeyCode = Keys.Up Then
            delta = -1
        ElseIf e.KeyCode = Keys.Down Then
            delta = 1
        Else
            Return
        End If
        ' Se marca Handled ANTES y el movimiento se DIFIERE. MoveSelection llama a ApplyFilter, que hace
        ' Items.Clear(): hacerlo acá adentro desprende el item que el ListView está procesando y después el
        ' WndProc base sigue trabajando contra él — es la misma InvalidOperationException de accesibilidad que
        ' ya rompió el click en un tilde. La regla vale para TODOS los eventos del control, no sólo ItemChecked.
        e.Handled = True
        e.SuppressKeyPress = True
        If IsDisposed OrElse Not IsHandleCreated Then Return
        BeginInvoke(Sub()
                        If IsDisposed Then Return
                        MoveSelection(delta)
                    End Sub)
    End Sub

#End Region

    ''' <summary>Refresh the status line: counts of shown/total/active/checked plus a warning
    ''' suffix when some checked plugins have missing masters. Single source for the label so the
    ''' filter, check toggles and bulk buttons all read consistently.</summary>
    Private Sub UpdateStatusLabel()
        Dim activeCount As Integer = _allRows.Where(Function(r) r.IsActive).Count()
        Dim filter As String = If(TextBoxFilter.Text, "").Trim()
        Dim brokenSuffix As String = If(_brokenPlugins.Count > 0,
                                        $" — ⚠ {_brokenPlugins.Count} with missing master(s)", "")
        Dim ordenSuffix As String = If(_orderIsUserDefined,
                                       " — order: yours (⟲ resets it to the game load order)",
                                       " — order: game load order")
        ' What stops the game (its own list) and what stops this load (the ticked ones).
        Dim avisos = If(_game Is Nothing, New List(Of String), _game.StopNotes())
        If _plan?.Cycle IsNot Nothing Then
            avisos.Add("The checked plugins can't be loaded: " & If(_plan.Cycle.First = _plan.Cycle.Second, $"{_plan.Cycle.First} lists itself as a master",
                                                                   $"{_plan.Cycle.First} and {_plan.Cycle.Second} are masters of each other"))
        End If
        Dim aviso = String.Concat(avisos.Select(Function(t) "⛔ " & t & " — "))
        LabelStatus.ForeColor = If(aviso <> "", Color.Firebrick, SystemColors.ControlText)
        If filter.Length > 0 Then
            LabelStatus.Text = $"{aviso}{ListViewPlugins.Items.Count} shown / {_allRows.Count} total ({activeCount} active) — {_checkedPlugins.Count} checked{ordenSuffix}{brokenSuffix}."
        Else
            LabelStatus.Text = $"{aviso}{_allRows.Count} plugins found ({activeCount} active, {_allRows.Count - activeCount} inactive) — {_checkedPlugins.Count} checked{ordenSuffix}{brokenSuffix}."
        End If
    End Sub

    Private Sub TextBoxFilter_TextChanged(sender As Object, e As EventArgs) Handles TextBoxFilter.TextChanged
        ApplyFilter()
    End Sub

    Private Sub ListViewPlugins_ItemChecked(sender As Object, e As ItemCheckedEventArgs) Handles ListViewPlugins.ItemChecked
        If _suspendItemChecked Then Return
        If e.Item.Checked Then
            _checkedPlugins.Add(e.Item.Text)
        Else
            _checkedPlugins.Remove(e.Item.Text)
        End If
        ' One in-memory validation pass: repaints affected rows, gates OK, refreshes status counts.
        RevalidateAfterCheckChange()
    End Sub

    Private Sub ButtonMarkAll_Click(sender As Object, e As EventArgs) Handles ButtonMarkAll.Click
        SetCheckStateOnVisible(True)
    End Sub

    Private Sub ButtonUnmarkAll_Click(sender As Object, e As EventArgs) Handles ButtonUnmarkAll.Click
        SetCheckStateOnVisible(False)
    End Sub

    ''' <summary>Reset selection to the engine default: every active plugin checked, everything else
    ''' unchecked. GLOBAL operation (touches _allRows, not just the filtered subset). This is the way
    ''' BACK from a restored selection — the dialog now opens pre-ticked with whatever the user last
    ''' confirmed for this game (LoadSavedSelection), so "actives" is no longer necessarily
    ''' the initial state. ApplyFilter then re-renders the currently-visible subset with the new check
    ''' map. The reset is only persisted if the user then presses OK.</summary>
    Private Sub ButtonSelectActives_Click(sender As Object, e As EventArgs) Handles ButtonSelectActives.Click
        _checkedPlugins.Clear()
        For Each row In _allRows
            If row.IsActive Then _checkedPlugins.Add(row.Name)
        Next
        ' Single validation pass after the bulk selection change (not per-row).
        RevalidateAfterCheckChange(checkSetChanged:=True)
    End Sub

    ''' <summary>Apply <paramref name="checkedState"/> to every row currently visible in the
    ''' ListView (i.e. the filter result). _checkedPlugins is updated alongside so hidden rows
    ''' keep their state and a subsequent filter clear / change reflects the bulk operation.</summary>
    Private Sub SetCheckStateOnVisible(checkedState As Boolean)
        _suspendItemChecked = True
        ListViewPlugins.BeginUpdate()
        Try
            For Each it As ListViewItem In ListViewPlugins.Items
                it.Checked = checkedState
                If checkedState Then
                    _checkedPlugins.Add(it.Text)
                Else
                    _checkedPlugins.Remove(it.Text)
                End If
            Next
        Finally
            ListViewPlugins.EndUpdate()
            _suspendItemChecked = False
        End Try

        ' checkSetChanged:=False A PROPÓSITO: este camino YA puso `it.Checked` en cada item visible, así
        ' que la grilla no miente y reconstruirla sería tirar y rehacer N ListViewItem para llegar al mismo
        ' estado — con los 1500 plugins del Case19, 1500 items por click en "Mark all". El flag es para los
        ' que tocan `_checkedPlugins` SIN tocar el ListView.
        RevalidateAfterCheckChange()
    End Sub

    Private Async Sub ButtonOk_Click(sender As Object, e As EventArgs) Handles ButtonOk.Click
        If Not Config_App.Check_FOFolder() Then
            MessageBox.Show("Pick a valid game .exe before continuing.", "Setup",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        ' Sin Plugins.txt no se sigue. Este es el modo de falla que motivó todo el rediseño de rutas y es
        ' MUDO: ReadActiveLoadOrder devuelve los masters implícitos y nada más, o sea una lista válida que
        ' describe un juego sin un solo mod. Además arrastra el mount de archives (FilesDictionary usa el
        ' mismo load order para la prioridad de BA2/BSA), así que cada mod se vería como vanilla. Cargar así
        ' produce un resultado convincente y equivocado; cortar acá y pedir la ruta es lo honesto.
        Dim loadOrderProblem = PluginManager.LoadOrderSourceProblem()
        If loadOrderProblem <> "" Then
            MessageBox.Show(
                loadOrderProblem & vbCrLf & vbCrLf &
                "Without it the app cannot tell which plugins the game loads, nor which mod wins a file " &
                "conflict — every modded mesh and texture would silently fall back to vanilla." & vbCrLf & vbCrLf &
                "Set ""Plugins.txt"" above (Browse...) and try again. The choice is remembered for this game.",
                "Load order not found", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        ' Guard the silent-corruption trap: the selected game must match the exe/Data we're about to
        ' parse. NPC_/RACE byte layouts (ACBS offsets, tint, sounds) differ between FO4 and SSE, so
        ' loading a Skyrim Data folder while "Fallout 4" is selected (or vice-versa) mis-reads records.
        ' Warn on an obvious filename mismatch but let the user proceed (non-standard exe names exist).
        If Config_App.ExeIsOfTheOtherGame() Then
            Dim gameName = If(Config_App.Current.Game = Config_App.Game_Enum.Skyrim, "Skyrim SE", "Fallout 4")
            If MessageBox.Show(
                $"You selected {gameName} but the executable is '{IO.Path.GetFileName(Config_App.Current.FO4ExePath)}'." & vbCrLf & vbCrLf &
                "This usually means the game selector and the Data folder don't match, which corrupts record parsing. Continue anyway?",
                "Game / executable mismatch", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) <> DialogResult.Yes Then
                Return
            End If
        End If

        ' El juego queda FIJADO acá ⇒ re-aplicar el gate por juego de la ley opt-in del CK (blend de skin
        ' NO normalizado). Sin esto, arrancar en FO4 con el toggle en True y cambiar a Skyrim en el
        ' selector dejaría la ley encendida en un motor donde NO está verificada por RE.
        OnGameCommitted(Config_App.Current.Game)

        ' Iterate _allRows (master, load-order-preserving) instead of ListViewPlugins.Items —
        ' the latter only contains rows matching the current filter, which would drop checked
        ' plugins hidden by an active filter at OK time.
        Dim literalSelection = _allRows.Where(Function(r) _checkedPlugins.Contains(r.Name)).Select(Function(r) r.Name).ToList()

        ' Lo que se PERSISTE es el orden LITERAL de la grilla — el Plugins.txt virtual tal como el usuario lo
        ' dejo — y no el de carga. Guardar el de carga haria que al reabrir se viera un orden
        ' que el usuario nunca tipeo. Es la misma separacion que hace el motor: Plugins.txt guarda el literal,
        ' el orden efectivo se deriva.
        ' Lo que se CARGA es el orden que muestra la columna "Load #": el del juego con la selección en el lugar de Plugins.txt. De ahí salen
        ' la precedencia de los overrides y la de los BA2 (BuildArchivePriority la asigna por posición en ESTA lista).
        SelectedPlugins.Clear()
        SelectedPlugins.AddRange(EngineLoadOrder.Order(_game, literalSelection).Loaded)

        SavePathsConfig()

        ' Remember this selection for the next preflight of THIS game (npc_config.json, per-game slot),
        ' or CLEAR that slot when the user opted out — an unticked box means "stop remembering", so the
        ' stored list has to go, otherwise the next open would restore it and silently re-tick the box.
        ' Only this game's slot is touched; the other game's stored selection isn't on screen and isn't
        ' the user's to discard here.
        ' Written BEFORE the load: if the load blows up on one of these plugins, reopening the dialog
        ' still shows the same tick set so the user can untick the culprit instead of re-curating from
        ' the actives default.
        SaveSelection(Config_App.Current.Game,
                      If(RememberSelectionSupported AndAlso CheckBoxPersistSelection.Checked, literalSelection, Nothing))

        ' Finalize plugin text encoding for the game the user settled on. Program.Main ran this once at
        ' startup against the persisted default; the user may have switched games in this dialog, so redo
        ' it here — BEFORE LoadAllPlugins below — respetando el orden: configurar encoding → cargar → editar.
        PluginEncodingSettings.InitializeForGame(Config_App.Current.Game)
        PluginEncodingSettings.SetLanguage(If(String.IsNullOrEmpty(LanguageOverride), PluginEncodingSettings.ReadLanguageFromIni(), LanguageOverride))
        PluginEncodingSettings.ApplyOverrideIni(AppDomain.CurrentDomain.BaseDirectory)

        SetLoadingMode(True)

        Try
            LoadedDataPath = Config_App.Current.FO4EDataPath

            ' --- Plugin load: the lib's LoadAllPlugins reports a rich PluginLoadProgress (file
            ' count + byte-weighted progress + current plugin name) from its parallel parse, marshaled
            ' to the UI thread via the Progress(Of T) we build here. Two bars:
            '   Overall = per-file (FilesDone / FilesTotal).
            '   Detail  = bytes within the whole plugin set (BytesDone / BytesTotal), mapped onto a
            '             fixed 0..1000 scale because BytesTotal is a Long that can exceed Int32 and
            '             ProgressBar.Value is an Integer.
            ProgressBarOverall.Style = ProgressBarStyle.Continuous
            ProgressBarOverall.Maximum = Math.Max(1, SelectedPlugins.Count)
            ProgressBarOverall.Value = 0
            ProgressBarDetail.Style = ProgressBarStyle.Continuous
            ProgressBarDetail.Maximum = DetailBarScale   ' fixed byte-progress scale (see DetailBarScale)
            ProgressBarDetail.Value = 0
            LabelProgress.Text = "Loading plugins..."

            Dim pm As New PluginManager()
            Dim pluginProgress As New Progress(Of PluginLoadProgress)(
                Sub(p)
                    ' Overall = per-file count. FilesTotal arrives with the first report; trust it
                    ' over the pre-set SelectedPlugins.Count if they differ (lib skips missing files).
                    If p.FilesTotal > 0 AndAlso ProgressBarOverall.Maximum <> p.FilesTotal Then
                        ProgressBarOverall.Maximum = p.FilesTotal
                    End If
                    ProgressBarOverall.Value = Math.Max(0, Math.Min(p.FilesDone, ProgressBarOverall.Maximum))

                    ' Detail = bytes on the fixed 0..DetailBarScale scale. Long math so the
                    ' multiply can't overflow Int32; clamp into range.
                    Dim detail As Integer = 0
                    If p.BytesTotal > 0 Then
                        detail = CInt(Math.Min(CLng(DetailBarScale), p.BytesDone * CLng(DetailBarScale) \ p.BytesTotal))
                    End If
                    ProgressBarDetail.Value = Math.Max(0, Math.Min(detail, ProgressBarDetail.Maximum))

                    LabelProgress.Text = If(String.IsNullOrEmpty(p.CurrentName),
                                            $"Parsing plugins — ({p.FilesDone}/{p.FilesTotal})",
                                            $"Parsing plugins — {p.CurrentName} ({p.FilesDone}/{p.FilesTotal})")
                End Sub)

            Await Task.Run(Sub() pm.LoadAllPlugins(LoadedDataPath, SelectedPlugins, pluginProgress, SignatureFilter))

            ' La validación de arriba exige la clausura de masters entre los tildados, así que esto debería
            ' venir vacío. Si NO viene vacío, algo cambió entre validar y cargar (el archivo del master
            ' desapareció, o falló su parseo) y el usuario tiene que enterarse: seguir en silencio con menos
            ' plugins de los que tildó es justo el modo de falla mudo que se está eliminando.
            If pm.LastExcludedForMissingMasters IsNot Nothing AndAlso pm.LastExcludedForMissingMasters.Count > 0 Then
                MessageBox.Show(
                    "These plugins were NOT loaded because a master they require is missing:" & Environment.NewLine &
                    Environment.NewLine & "  " & String.Join(Environment.NewLine & "  ", pm.LastExcludedForMissingMasters) &
                    Environment.NewLine & Environment.NewLine &
                    "The rest of the load order was loaded. Anything these plugins add or override will not be visible.",
                    "Plugins skipped", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End If

            LoadedPluginManager = pm
            ' The preview's weather/moment table: the rows it has take this load order's winners.
            PreviewImagingTable.RefreshFromLoadOrder(pm, Config_App.Current.Game = Config_App.Game_Enum.Skyrim)

            ' --- Archive load: Fill_DictionaryAsync reports (stage, value, max) and discovers the
            ' archive+loose count itself from the Data folder, emitting it on its first tick (which
            ' arrives almost immediately). Two bars:
            '   Overall = per-file count (archives + loose), a real value (NO marquee).
            '   Detail  = mounted-archive bytes (BytesDone / BytesTotal) of the BA2/BSA set, mapped
            '             onto the fixed 0..DetailBarScale scale (same Long math as the plugin phase,
            '             since BytesTotal is a Long that can exceed Int32). Loose files aren't byte-
            '             counted, so Detail reaches 100% when the archives finish (loose are fast).
            Dim cacheDir = CacheDirectory
            IO.Directory.CreateDirectory(cacheDir)
            FilesDictionary_class.CacheDirectory = cacheDir
            ProgressBarDetail.Visible = True
            ProgressBarDetail.Style = ProgressBarStyle.Continuous
            ProgressBarDetail.Maximum = DetailBarScale   ' fixed byte-progress scale (see DetailBarScale)
            ProgressBarDetail.Value = 0
            ProgressBarOverall.Style = ProgressBarStyle.Continuous
            ProgressBarOverall.Maximum = 1
            ProgressBarOverall.Value = 0
            LabelProgress.Text = "Mounting archives..."

            Dim archiveProgress As New Progress(Of (Stepn As String, Value As Integer, Max As Integer))(
                Sub(info)
                    If info.Max > 0 Then
                        ProgressBarOverall.Maximum = info.Max
                        ProgressBarOverall.Value = Math.Max(0, Math.Min(info.Value, info.Max))
                    End If
                    If Not String.IsNullOrEmpty(info.Stepn) Then LabelProgress.Text = info.Stepn
                End Sub)

            ' Detail = mounted-archive bytes on the fixed 0..DetailBarScale scale. Long math so the
            ' multiply can't overflow Int32; clamp into range. b.Total=0 (all loose) leaves it at 0.
            Dim archiveByteProg As New Progress(Of (Done As Long, Total As Long))(
                Sub(b)
                    Dim detail As Integer = 0
                    If b.Total > 0 Then detail = CInt(Math.Min(CLng(DetailBarScale), b.Done * CLng(DetailBarScale) \ b.Total))
                    ProgressBarDetail.Value = Math.Max(0, Math.Min(detail, ProgressBarDetail.Maximum))
                End Sub)

            ' Task.Run is NOT redundant despite Fill_DictionaryAsync being Async: its first Await sits far
            ' down the body (after the .ba2/.bsa scan, the recursive loose-file walk of the WHOLE Data tree —
            ' once per supported extension — and BuildArchivePriority). An Async method runs SYNCHRONOUSLY
            ' until its first await, so awaiting it directly from here executed that entire walk ON THE UI
            ' THREAD: no message pump, so the "Mounting archives..." label set above never repainted and the
            ' window stayed frozen on the last painted frame ("Parsing plugins — <esm> (7/7)", bar full) while
            ' Windows marked it "Not responding". On a big modded Data folder that is minutes of dead UI.
            ' Offloading the whole call keeps the pump alive; the progress handlers still marshal back here
            ' because Progress(Of T) captured this SynchronizationContext at construction.
            ' loadedPlugins:=SelectedPlugins — ONE notion of "what is loaded" for this session, shared by records
            ' and assets. The list is pre-checked with the active load order, so the default run is engine-faithful;
            ' if the user unticks a plugin, its records AND its archives both drop out. Previously the archives were
            ' keyed off Plugins.txt no matter what the user ticked, so an unticked plugin still had its assets
            ' indexed while anything keyed off the ticked set (e.g. the RaceMenu slider config) skipped it — two
            ' different answers to the same question, and a silently half-loaded mod.
            Await Task.Run(Function() FilesDictionary_class.Fill_DictionaryAsync(LoadedDataPath, archiveProgress,
                                                                                archiveByteProgress:=archiveByteProg,
                                                                                loadedPlugins:=SelectedPlugins))

            ' No-op unless the app was launched with --diagnoseLoad (see WritePreflightDiagnostics): a normal
            ' run writes nothing at all. NOT wired to Logger.Enabled — that flag also drives
            ' FaceGenBuilder.DebugMode, so using it as a profiling switch would silently change FaceGen bakes.
            WritePreflightDiagnostics(FilesDictionary_class.LastScanDiagnostics)

            ' Archive phase done — fill both bars to their max for the final scans. Detail stays visible.
            ProgressBarOverall.Value = ProgressBarOverall.Maximum
            ProgressBarDetail.Value = ProgressBarDetail.Maximum

            ' Pasos propios de la app (NPC Manager: plugins autogenerados y sidecars .bssliders).
            Await RunPostLoadStepsAsync(pm, LoadedDataPath, SelectedPlugins, Sub(msg) LabelProgress.Text = msg)

            ' The load is done: this executable is the last good one of its game
            Config_App.RememberExe()
            SavePathsConfig()

            DialogResult = DialogResult.OK
            Close()
        Catch ex As Exception
            SetLoadingMode(False)
            ' SetLoadingMode re-enabled OK unconditionally; re-gate it against the master validation.
            RecomputeValidation()
            LabelProgress.Text = ""
            ProgressBarOverall.Visible = False
            ProgressBarDetail.Visible = False
            LabelProgress.Visible = False
            MessageBox.Show(ex.ToString(), "Load failed", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    ''' <summary>Write the last dictionary scan's phase breakdown to <c>preflight.log</c> next to the exe —
    ''' ONLY when the app was launched with <c>--diagnoseLoad</c>. A normal run writes NOTHING and does
    ''' not touch the disk: shipping software does not leave logs behind, and the fix for a slow preflight
    ''' is a fast preflight, not a log we ask the user to mail us. This exists purely as an opt-in switch we
    ''' can drive OURSELVES when profiling a rig.
    '''
    ''' <para>OVERWRITE, not append: the file is FRESHLY created on every diagnosed run and holds exactly
    ''' the last one's line — no history to grow unbounded and no stale line to be mistaken for the current
    ''' run's. (A load reloads the dictionary at most once, so there is only ever one line to write.)</para></summary>
    Private Shared Sub WritePreflightDiagnostics(summary As String)
        If String.IsNullOrEmpty(summary) Then Return
        If Not Environment.GetCommandLineArgs().
                Any(Function(a) String.Equals(a, "--diagnoseLoad", StringComparison.OrdinalIgnoreCase)) Then Return

        Try
            ' Fecha en cultura INVARIANTE, por el mismo motivo que en CrashReport: con un calendario no
            ' gregoriano (ar-SA / th-TH) la marca de tiempo de un log de diagnostico sale con un anio que
            ' no cruza con ninguna otra evidencia.
            IO.File.WriteAllText(IO.Path.Combine(Application.StartupPath, "preflight.log"),
                                 Date.Now.ToString("yyyy-MM-dd HH:mm:ss", Globalization.CultureInfo.InvariantCulture) &
                                 $" [{Config_App.Current.Game}] {summary}" & Environment.NewLine)
        Catch
            ' Read-only install dir, locked file, whatever — diagnostics never break the load they diagnose.
        End Try
    End Sub


    ''' <summary>Lock the form into "loading" mode while the async load runs: disable the controls
    ''' that would mutate state, show the progress bar + label. Cancel stays enabled so the user
    ''' can still bail. Closing while loading just lets the dialog close — the Task itself can't
    ''' be cleanly cancelled mid-archive, so we let it finish and discard the result.</summary>
    Private Sub SetLoadingMode(loading As Boolean)
        TextBoxExePath.Enabled = Not loading
        ButtonBrowse.Enabled = Not loading
        ListViewPlugins.Enabled = Not loading
        TextBoxFilter.Enabled = Not loading
        ButtonSelectActives.Enabled = Not loading
        ButtonMarkAll.Enabled = Not loading
        ButtonUnmarkAll.Enabled = Not loading
        ButtonCheckMasters.Enabled = Not loading
        CheckBoxPersistSelection.Enabled = Not loading
        ButtonOk.Enabled = Not loading
        ProgressBarOverall.Visible = loading
        ProgressBarDetail.Visible = loading
        LabelProgress.Visible = loading
        LabelStatus.Visible = Not loading
        Cursor = If(loading, Cursors.WaitCursor, Cursors.Default)
    End Sub
End Class

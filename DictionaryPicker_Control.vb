' Version Uploaded of Fo4Library 3.2.0
Imports System.IO

Public Class DictionaryPicker_Control
    ' Entradas (ya normalizadas/filtradas antes de crear el form)
    Private _allKeys As List(Of String)
    Private _allKeysSet As HashSet(Of String)
    Private _keysByDirectory As Dictionary(Of String, List(Of String))
    Private _rootPrefix As String
    Private _allowedExts As HashSet(Of String)
    ' Control de repoblado y selección diferida
    Private _suspendPopulate As Boolean = False
    Private _pendingSelectKey As String = Nothing

    ' ----------------- The rows of the list (virtual) -----------------
    ''' <summary>A row of the folder in sight: a file the host can take or, under it with «Show overrides», one it overrides, which cannot be chosen.</summary>
    Private Structure Fila
        Public Key As String
        Public Source As String
        Public Loose As Boolean
        ''' <summary>0, the file itself; n, the n-th one it overrides.</summary>
        Public Overridden As Integer
    End Structure
    ''' <summary>The rows, by their key and then by <see cref="Fila.Overridden"/>: the list asks for the ones in sight (LvFiles_RetrieveVirtualItem). Meshes\PreCombined has more than a hundred thousand.</summary>
    Private _filas As New List(Of Fila)
    Private _carpeta As String = ""
    ''' <summary>The rows are being changed: what the list says of its selection is not the user's.</summary>
    Private _cambiandoFilas As Boolean
    Public Event OkClicked()
    Public Event CancelClicked()
    Public Event SelectionChanged(Key As String)
    Public Event Cloned(Key As String)

    ' ----------------- OK: one decision, two halves (ola 7g, p7e-11) -----------------
    ''' <summary>The control's half of OK: exactly one real file is selected. Written only where the selection changes.</summary>
    Private _selectionReady As Boolean = False
    Private _hostAllowsOk As Boolean = True

    ''' <summary>The HOST's half of OK: its verdict on the selected file (Create from NIF: the NIF has a shape the app can use;
    ''' HKX pose import: the animation loaded and there is a project to pose). True by default: a host that does not validate
    ''' (DictionaryFilePicker_Form, NPC Manager's MeshPicker_Form) leaves OK to the selection. A host sets THIS, never
    ''' btnOk.Enabled: OK = one real file selected AND this verdict, written only by ApplyOkEnabled - so the control's own
    ''' selection steps (SelectFileByKey after SelectionChanged) can no longer overwrite the host's decision - and the double
    ''' click accepts under the same rule.</summary>
    Public Property HostAllowsOk As Boolean
        Get
            Return _hostAllowsOk
        End Get
        Set(value As Boolean)
            _hostAllowsOk = value
            ApplyOkEnabled()
        End Set
    End Property

    Private Sub SetSelectionReady(ready As Boolean)
        _selectionReady = ready
        ApplyOkEnabled()
    End Sub

    ''' <summary>The one writer of btnOk.Enabled (ButtonClone follows it, BtnOk_EnabledChanged).</summary>
    Private Sub ApplyOkEnabled()
        btnOk.Enabled = _selectionReady AndAlso _hostAllowsOk
    End Sub

    Sub New()

        InitializeComponent()

        Select Case Config_App.Current.Game
            Case Config_App.Game_Enum.Skyrim
                RootStr = "(Skyrim SE data)"
            Case Config_App.Game_Enum.Fallout4
                RootStr = "(Fallout 4 data)"
        End Select
    End Sub
    Public Sub Initialize(keys As List(Of String), rootPrefix As String, allowedExts As HashSet(Of String))
        ArgumentNullException.ThrowIfNull(keys)
        ArgumentNullException.ThrowIfNull(allowedExts)

        _allKeys = keys
        _allKeysSet = New HashSet(Of String)(_allKeys, StringComparer.OrdinalIgnoreCase)
        _rootPrefix = rootPrefix
        _allowedExts = allowedExts

        BuildDirectoryIndex()

        SetSelectionReady(False)
        lblRoot.Text = If(String.IsNullOrEmpty(_rootPrefix), "Filtered: (all)", "Filtered: " & _rootPrefix)

        AddHandler tvDirs.AfterSelect, AddressOf TvDirs_AfterSelect
        AddHandler lvFiles.SelectedIndexChanged, AddressOf LvFiles_SelectedIndexChanged
        AddHandler lvFiles.DoubleClick, AddressOf LvFiles_DoubleClick
        AddHandler lvFiles.RetrieveVirtualItem, AddressOf LvFiles_RetrieveVirtualItem
        AddHandler lvFiles.SearchForVirtualItem, AddressOf LvFiles_SearchForVirtualItem
        AddHandler btnOk.Click, AddressOf BtnOk_Click
        AddHandler chkShowOverrides.CheckedChanged, AddressOf ChkShowOverrides_CheckedChanged
        If Me.ParentForm IsNot Nothing Then AddHandler Me.ParentForm.Shown, AddressOf DictionaryFilePickerForm_Shown

        BuildTree()
    End Sub
    Private Sub BuildDirectoryIndex()
        _keysByDirectory = New Dictionary(Of String, List(Of String))(StringComparer.OrdinalIgnoreCase)

        For Each k In _allKeys
            Dim dirPath = GetDirectoryPath(k)
            Dim bucket As List(Of String) = Nothing

            If _keysByDirectory.TryGetValue(dirPath, bucket) = False Then
                bucket = New List(Of String)
                _keysByDirectory.Add(dirPath, bucket)
            End If

            bucket.Add(k)
        Next

        For Each bucket In _keysByDirectory.Values
            bucket.Sort(StringComparer.OrdinalIgnoreCase)
        Next
    End Sub
    ' ----------------- API pública -----------------

    Public ReadOnly Property SelectedKey As String
        Get
            Dim i = lvFiles.ChosenRow
            Return If(i < 0 OrElse _filas(i).Overridden > 0, Nothing, _filas(i).Key)
        End Get
    End Property

    Public Sub Preselect(initialKey As String)
        initialKey = initialKey.Correct_Path_Separator
        _pendingSelectKey = initialKey
        If Not String.IsNullOrEmpty(initialKey) Then
            SelectFileByKey(initialKey, setFocus:=False)
        End If
    End Sub
    Public Function SelectFileByKey(fullKey As String, Optional setFocus As Boolean = True) As Boolean
        If String.IsNullOrEmpty(fullKey) Then Return False

        Dim norm = fullKey

        If IsNothing(_allKeysSet) OrElse _allKeysSet.Contains(norm) = False Then Return False
        Dim match = norm

        Dim dirPath = GetDirectoryPath(match)
        Dim node = FindOrExpandNodeByPath(dirPath)
        If node Is Nothing Then Return False

        ' Setear SelectedNode dispara AfterSelect → PopulateFilesForNode: el guard evita el repoblado doble.
        ' No agregar un Populate suelto afuera del Try.
        Try
            _suspendPopulate = True
            tvDirs.SelectedNode = node
            PopulateFilesForNode(node)
        Finally
            _suspendPopulate = False
        End Try

        Dim fila = _filas.BinarySearch(New Fila With {.Key = match}, PorClave)
        If fila < 0 Then Return False
        lvFiles.ChooseRow(fila)
        txtPath.Text = match
        If setFocus Then lvFiles.Focus()
        SetSelectionReady(True)
#If DEBUG Then
        ' Ola 7g tester (WmMismaEscenaGate --ola7g and --create-from-nif, case 23): HEAD's SelectFileByKey - it wrote the button,
        ' over the host's verdict.
        If Fo4GBufferConstants.GateMutantOn("g7-bykey-writes-ok") Then btnOk.Enabled = True
#End If
        Return True
    End Function

    Private Shared ReadOnly PorClave As Comparer(Of Fila) = Comparer(Of Fila).Create(
        Function(a, b)
            Dim c = StringComparer.OrdinalIgnoreCase.Compare(a.Key, b.Key)
            Return If(c <> 0, c, a.Overridden.CompareTo(b.Overridden))
        End Function)
    ' ----------------- Construcción del árbol -----------------
    Private RootStr As String = "(Fallout 4 data)"
    Private Sub BuildTree()
        tvDirs.BeginUpdate()
        tvDirs.Nodes.Clear()

        Dim rootNode As New TreeNode(RootStr)
        tvDirs.Nodes.Add(rootNode)

        Dim nodeIndex As New Dictionary(Of String, TreeNode)(StringComparer.OrdinalIgnoreCase) From {
        {"", rootNode}
    }

        For Each dirPath In _keysByDirectory.Keys.OrderBy(Function(p) p, StringComparer.OrdinalIgnoreCase)
            Dim segments As String() = If(String.IsNullOrEmpty(dirPath), Array.Empty(Of String)(), dirPath.Split(separator, StringSplitOptions.RemoveEmptyEntries))
            Dim currentPath As String = ""
            Dim parentNode As TreeNode = rootNode

            For Each seg In segments
                currentPath = If(currentPath = "", seg, currentPath & "\" & seg)

                Dim childNode As TreeNode = Nothing
                If Not nodeIndex.TryGetValue(currentPath, childNode) Then
                    childNode = New TreeNode(seg)
                    parentNode.Nodes.Add(childNode)
                    nodeIndex(currentPath) = childNode
                End If

                parentNode = childNode
            Next
        Next

        rootNode.Expand()
        tvDirs.EndUpdate()

        tvDirs.SelectedNode = rootNode
        PopulateFilesForNode(rootNode)
    End Sub

    Private Shared Function GetDirectoryPath(fullPath As String) As String
        If String.IsNullOrEmpty(fullPath) Then Return ""
        Dim idx = fullPath.LastIndexOf("\"c)
        If idx <= 0 Then Return "" ' en raíz o sin separador
        Return fullPath.Substring(0, idx)
    End Function

    Private ReadOnly separator As String() = New String() {"\"}
    Private Function FindOrExpandNodeByPath(dirPath As String) As TreeNode
        ' --- Precondiciones del TreeView ---
        If tvDirs Is Nothing Then Return Nothing
        If tvDirs.Nodes Is Nothing OrElse tvDirs.Nodes.Count = 0 Then
            Return Nothing
        End If

        ' --- Normalizar dirPath a "\" y sin barra al final ---
        Dim p As String = If(dirPath, String.Empty).Replace("/"c, "\"c)
        Do
            Dim r = p.Replace("\\", "\")
            If r = p Then Exit Do
            p = r
        Loop
        p = p.TrimStart("\"c).TrimEnd("\"c)

        Dim node As TreeNode = tvDirs.Nodes(0)
        If String.IsNullOrEmpty(p) Then
            Return node
        End If

        Dim segments = p.Split(separator, StringSplitOptions.RemoveEmptyEntries)

        For Each seg In segments
            If node Is Nothing Then Return Nothing ' seguridad extra

            Dim found As TreeNode = Nothing
            For Each child As TreeNode In node.Nodes
                If child.Text.Equals(seg, StringComparison.OrdinalIgnoreCase) Then
                    found = child
                    Exit For
                End If
            Next

            If found Is Nothing Then
                Return Nothing
            End If

            node = found
            node.Expand()
        Next

        Return node
    End Function

    ' ----------------- Poblado de archivos -----------------

    Private Sub PopulateFilesForNode(node As TreeNode)
        Dim currentPath As String = GetFullPathOfNode(node)
        Dim keysInDirectory As List(Of String) = Nothing, filas As New List(Of Fila)

        If _keysByDirectory.TryGetValue(currentPath, keysInDirectory) Then
            For Each k In keysInDirectory
                Dim location As FilesDictionary_class.File_Location = Nothing
                If FilesDictionary_class.Dictionary.TryGetValue(k, location) = False OrElse IsNothing(location) Then
                    Continue For
                End If

                filas.Add(New Fila With {.Key = k, .Loose = location.IsLosseFile, .Source = OrigenDe(location)})

                ' Show overridden entries below the active one
                If chkShowOverrides.Checked Then
                    Dim overrideds = FilesDictionary_class.GetOverriddenEntries(k)
                    For idx = 0 To overrideds.Length - 1
                        filas.Add(New Fila With {.Key = k, .Loose = overrideds(idx).IsLosseFile, .Source = OrigenDe(overrideds(idx)), .Overridden = idx + 1})
                    Next
                End If
            Next
        End If

        ' none of the folder before is left chosen, with the focus nor scrolled: a virtual list keeps the three by their row (no row at all takes them away)
        _cambiandoFilas = True
        Try
            Dim vacia = True
#If DEBUG Then
            ' WmMismaEscenaGate --create-from-nif --picker [pk-same]'s directed mutant
            If Fo4GBufferConstants.GateMutantOn("picker-keeps-the-index") Then vacia = False
#End If
            If vacia Then lvFiles.VirtualListSize = 0
            _filas = filas
            _carpeta = currentPath
            lvFiles.VirtualListSize = filas.Count
            lvFiles.Invalidate()
        Finally
            _cambiandoFilas = False
        End Try

        txtPath.Text = If(String.IsNullOrEmpty(currentPath), RootStr, currentPath)
        SetSelectionReady(lvFiles.ChosenRow >= 0)
    End Sub

    Private Shared Function OrigenDe(location As FilesDictionary_class.File_Location) As String
        Return If(location.IsLosseFile, "Loose", IO.Path.GetExtension(location.BA2File))
    End Function

    Private Shared Function NombreDe(f As Fila) As String
        Return If(f.Overridden > 0, "   ", "") & IO.Path.GetFileName(f.Key)
    End Function

    Private Sub LvFiles_RetrieveVirtualItem(sender As Object, e As RetrieveVirtualItemEventArgs)
        Dim f = _filas(e.ItemIndex)
        e.Item = New ListViewItem({NombreDe(f), f.Source, If(f.Overridden > 0, "overridden #" & f.Overridden.ToString, If(_carpeta = "", RootStr, _carpeta))}) With {
            .ForeColor = If(f.Overridden > 0, Color.Gray, If(f.Loose, Color.Blue, Color.Brown))}
    End Sub

    ''' <summary>A name typed over the list: the first row that starts with it from the one the list asks from, going round.</summary>
    Private Sub LvFiles_SearchForVirtualItem(sender As Object, e As SearchForVirtualItemEventArgs)
        If Not e.IsTextSearch OrElse _filas.Count = 0 Then Return
#If DEBUG Then
        ' WmMismaEscenaGate --create-from-nif --picker [pk-same]'s directed mutant
        If Fo4GBufferConstants.GateMutantOn("picker-no-search") Then Return
#End If
        For i = 0 To _filas.Count - 1
            Dim fila = (e.StartIndex + i) Mod _filas.Count
            If NombreDe(_filas(fila)).StartsWith(e.Text, StringComparison.CurrentCultureIgnoreCase) Then e.Index = fila : Return
        Next
    End Sub

    Private Shared Function GetFullPathOfNode(node As TreeNode) As String
        If node Is Nothing Then Return ""
        If node.Parent Is Nothing Then Return "" ' root virtual
        Dim parts As New Stack(Of String)
        Dim cur = node
        While cur IsNot Nothing AndAlso Not (cur.Parent Is Nothing)
            parts.Push(cur.Text)
            cur = cur.Parent
        End While
        Return String.Join("\", parts.ToArray())
    End Function

    ' ----------------- Eventos UI -----------------

    Private Sub TvDirs_AfterSelect(sender As Object, e As TreeViewEventArgs)
        If _suspendPopulate Then Return
        PopulateFilesForNode(e.Node)
    End Sub

    Private Sub LvFiles_SelectedIndexChanged(sender As Object, e As EventArgs)
        If _cambiandoFilas Then Return
        Dim i = lvFiles.ChosenRow, pisada = i >= 0 AndAlso _filas(i).Overridden > 0
#If DEBUG Then
        ' WmMismaEscenaGate --create-from-nif --picker [pk-same]'s directed mutant
        If Fo4GBufferConstants.GateMutantOn("picker-override-chosen") Then pisada = False
#End If
        If pisada Then
            ' Override item — deselect it
            lvFiles.SelectedIndices.Remove(i)
            Return
        End If
        SetSelectionReady(i >= 0)
        If i >= 0 Then
            txtPath.Text = _filas(i).Key
            RaiseEvent SelectionChanged(_filas(i).Key)
        Else
            Dim currentPath As String = GetFullPathOfNode(tvDirs.SelectedNode)
            txtPath.Text = If(String.IsNullOrEmpty(currentPath), RootStr, currentPath)
            RaiseEvent SelectionChanged("")
        End If
    End Sub

    Private Sub LvFiles_DoubleClick(sender As Object, e As EventArgs)
#If DEBUG Then
        ' Ola 7g tester (WmMismaEscenaGate --ola7g and --create-from-nif, cases 24 and 26): HEAD's double click - it accepts one
        ' selected file whatever OK says.
        If Fo4GBufferConstants.GateMutantOn("g7-dblclick-ignores-ok") Then
            If lvFiles.ChosenRow >= 0 Then RaiseEvent OkClicked()
            Return
        End If
#End If
        ' The same decision as OK (ola 7g, p7e-11): a file the host refuses is not accepted by a double click either.
        If lvFiles.ChosenRow >= 0 AndAlso btnOk.Enabled Then
            RaiseEvent OkClicked()
        End If
    End Sub

    Private Sub BtnOk_Click(sender As Object, e As EventArgs)

        If lvFiles.ChosenRow >= 0 Then
            RaiseEvent OkClicked()
        End If
    End Sub
    Private Sub ChkShowOverrides_CheckedChanged(sender As Object, e As EventArgs)
        If tvDirs.SelectedNode IsNot Nothing Then PopulateFilesForNode(tvDirs.SelectedNode)
    End Sub


    Private Sub DictionaryFilePickerForm_Shown(sender As Object, e As EventArgs)
        If Not String.IsNullOrEmpty(_pendingSelectKey) Then
            ' Reaplicar selección cuando el handle ya existe (asegura que "pinte")
            SelectFileByKey(_pendingSelectKey, setFocus:=False)
        End If
    End Sub

    Private Sub BtnCancel_Click(sender As Object, e As EventArgs) Handles btnCancel.Click
        RaiseEvent CancelClicked()
    End Sub

    Private _AllowClone As Boolean = True
    Public Property AllowClone As Boolean
        Get
            Return _AllowClone
        End Get
        Set(value As Boolean)
            _AllowClone = value
            ButtonClone.Enabled = btnOk.Enabled AndAlso _AllowClone
        End Set
    End Property

    Private Sub BtnOk_EnabledChanged(sender As Object, e As EventArgs) Handles btnOk.EnabledChanged
        ButtonClone.Enabled = btnOk.Enabled AndAlso AllowClone
    End Sub

    Private Sub ButtonClone_Click(sender As Object, e As EventArgs) Handles ButtonClone.Click
        Try
            Dim fil = IO.Path.Combine(Config_App.Current.DataPath, SelectedKey)
            Dim dir = IO.Path.GetDirectoryName(fil)
            Dim ext = Path.GetExtension(fil).ToLower
            Dim filtro As String = "Unknwown files (*.*)|*.*"
            If ext <> "" Then filtro = ext.Remove(0, 1).ToUpper + " files (*" + ext + ")|*" + ext
            Dim Creado As Boolean = False
            If IO.Directory.Exists(dir) = False Then
                IO.Directory.CreateDirectory(dir)
                Creado = True
            End If
            Using sd As New SaveFileDialog With {.AddExtension = True, .OverwritePrompt = True, .AddToRecent = False, .DefaultExt = ext, .Filter = filtro, .InitialDirectory = dir, .FileName = IO.Path.GetFileName(fil), .Title = "Clone dictionary file"}
                If sd.ShowDialog = DialogResult.OK Then
                    Dim cloneLoc As FilesDictionary_class.File_Location = Nothing
                    If Not FilesDictionary_class.Dictionary.TryGetValue(SelectedKey, cloneLoc) Then Throw New Exception("Key no longer exists in dictionary")
                    ' ⛔ NI `File.WriteAllBytes` (pide CREATE_ALWAYS: sobre un destino OCULTO da
                    ' ACCESS_DENIED, y bajo Mod Organizer / Vortex un archivo nuevo rompe el VFS y el
                    ' hardlink) NI `Escribir`: esto es UN archivo por click del usuario, a una ruta que
                    ' el eligio, y el diálogo trae `OverwritePrompt = True` — o sea que el destino puede
                    ' ser un archivo suyo que ya existe. `dir` cuelga de `Config_App.Current.DataPath`
                    ' (ver arriba), asi que el destino vive bajo el gestor de mods. Mismo reparto que
                    ' `FO4UnifiedMaterial_Class.Save_To_Bgsm`: la red la pone `GuardarConCopia`.
                    Dim clonedBytes = cloneLoc.GetBytes()
                    BSA_BA2_Library_DLL.EscrituraEnElLugar.GuardarConCopia(
                        sd.FileName, Sub(fs) fs.Write(clonedBytes, 0, clonedBytes.Length))
                    RaiseEvent Cloned(sd.FileName)
                Else
                    If Creado Then IO.Directory.Delete(dir)
                End If
            End Using
        Catch ex As Exception
            ' ⛔ EL MOTIVO VA EN EL CARTEL. Antes decia sólo "Error cloning archive" y tiraba `ex` a la
            ' basura: ahora este camino pasa por `GuardarConCopia`, que falla A PROPOSITO con un mensaje
            ' accionable cuando no pudo respaldar el destino ("free up disk space or close whatever is
            ' holding that file"). Esconderlo dejaba al usuario sin la unica frase que le dice que hacer.
            MsgBox("Could not clone the archive:" & vbCrLf & vbCrLf & ex.Message, vbCritical, "Error")
        End Try
    End Sub
End Class

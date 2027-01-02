Imports System.Windows.Forms

''' <summary>The file list of <see cref="DictionaryPicker_Control"/>: virtual, with one row chosen at most. A virtual list keeps which row is chosen in its window; a list with items keeps it itself, so it still
''' answers once its window is gone - and Form.ShowDialog ends the window before it returns: who opens a picker reads the chosen file after that. This list answers as that one does: the row its last window had,
''' whatever ended it, until the rows change (<see cref="NoRows"/>) or there is another window. A window made again (RecreateHandle) has the row chosen, and told; the one of a form shown another time has none. Before
''' the first window none is: the file a form opens with is chosen when the form is shown (DictionaryPicker_Control.Preselect).</summary>
Friend Class PickerFileList
    Inherits ListView

    ''' <summary>The row chosen in the window that ended; -1 = none. Without a window it is the answer.</summary>
    Private _ofTheOldWindow As Integer = -1

    ''' <summary>THE ONE ANSWER to which row is chosen; -1 = none.</summary>
    Friend ReadOnly Property ChosenRow As Integer
        Get
            If Not IsHandleCreated Then Return _ofTheOldWindow
            Return If(SelectedIndices.Count = 1, SelectedIndices(0), -1)
        End Get
    End Property

    ''' <summary>No row at all, so none chosen, with the focus nor scrolled, with a window or without one.</summary>
    Friend Sub NoRows()
        _ofTheOldWindow = -1
        VirtualListSize = 0
    End Sub

    ''' <summary>Chooses row <paramref name="i"/>, with the focus and in sight.</summary>
    Friend Sub ChooseRow(i As Integer)
        If Not IsHandleCreated Then Return
        SelectedIndices.Add(i)
        FocusedItem = Items(i)
        EnsureVisible(i)
    End Sub

    ''' <summary>After the base's, not in the HandleCreated event: .NET 8's ListView.OnHandleCreated raises the event first and tells the window how many rows it has (LVM_SETITEMCOUNT) near its end; before that there is no row to choose.</summary>
    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        Dim i = _ofTheOldWindow
        _ofTheOldWindow = -1
#If DEBUG Then
        ' WmMismaEscenaGate --create-from-nif --picker [pk-same]'s directed mutant
        If Fo4GBufferConstants.GateMutantOn("picker-loses-the-row") Then i = -1
#End If
        If RecreatingHandle AndAlso i >= 0 Then SelectedIndices.Add(i)
    End Sub

    Protected Overrides Sub OnHandleDestroyed(e As EventArgs)
        _ofTheOldWindow = ChosenRow
#If DEBUG Then
        ' the directed mutant of WmMismaEscenaGate --create-from-nif --picker [pk-same] and --mode editor-errors «picker ...», and of CierreEnLoteNpcGate --mode pickers: the list of the deliveries 9 to 11
        If Fo4GBufferConstants.GateMutantOn("picker-loses-the-closed-row") AndAlso Not RecreatingHandle Then _ofTheOldWindow = -1
#End If
        MyBase.OnHandleDestroyed(e)
    End Sub

End Class

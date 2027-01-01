Imports System.Windows.Forms

''' <summary>The file list of <see cref="DictionaryPicker_Control"/>: virtual, with one row chosen at most. A virtual list keeps which row is chosen in its window: when the window is made again (a handle recreated) the row is
''' chosen in the new one, and told, as a list with items does. Before the first window none is: the file a form opens with is chosen when the form is shown (DictionaryPicker_Control.Preselect).</summary>
Friend Class PickerFileList
    Inherits ListView

    ''' <summary>The row that was chosen in the window being made again; -1 = none.</summary>
    Private _ofTheOldWindow As Integer = -1

    ''' <summary>THE ONE ANSWER to which row is chosen; -1 = none, or no window yet.</summary>
    Friend ReadOnly Property ChosenRow As Integer
        Get
            Return If(IsHandleCreated AndAlso SelectedIndices.Count = 1, SelectedIndices(0), -1)
        End Get
    End Property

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
        If i >= 0 Then SelectedIndices.Add(i)
    End Sub

    Protected Overrides Sub OnHandleDestroyed(e As EventArgs)
        If RecreatingHandle Then _ofTheOldWindow = ChosenRow
        MyBase.OnHandleDestroyed(e)
    End Sub

End Class

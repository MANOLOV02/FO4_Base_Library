Option Strict On
Option Explicit On

Imports System.IO
Imports NiflySharp
Imports NiflySharp.Blocks

''' <summary>A PROJECT MADE FROM A PRECOMBINED MESH OF FALLOUT 4: a common mesh with the geometry the view has (PrecombinedLaw.Fill), which the game loads by its path, hangs and draws as any
''' other (0x14048F544 -&gt; 0x14048F5F1; RE-Tooling docs\precombinados_fo4\re.md 9). It is made on a copy: what is seen, and the file it came from, are not touched.
''' <list type="bullet">
''' <item>The shapes, their class, their place, their triangles by level of detail, the nodes and the collision: as the file and the view have them. Nothing is moved to the origin.</item>
''' <item>Out: the PCD (0x1421EA29D), and bit 9 of the shape's flags - its geometry is elsewhere -, which the game turns off when it fills it (0x1421EA288).</item>
''' <item>The palette (PrecombinedLaw.PaletteToProject): without a PCD the game takes the material's scale again. What does not fit in the colour takes a material of its own, with scale 1:
''' <c>Materials\&lt;project&gt;\&lt;shape&gt;.bgsm</c>.</item>
''' </list></summary>
Public NotInheritable Class PrecombinedProject

    Private ReadOnly _nif As Nifcontent_Class_Manolo
    ''' <summary>The material files to write, by their key in the game's data.</summary>
    Private ReadOnly _materials As New List(Of (Key As String, Material As FO4UnifiedMaterial_Class))
    Private ReadOnly _written As New List(Of (Key As String, File As String))
    ''' <summary>The folder <see cref="WriteMaterials"/> made; Nothing when it was there.</summary>
    Private _folderMade As String

    ''' <summary>The common mesh.</summary>
    Public ReadOnly Property Nif As Nifcontent_Class_Manolo
        Get
            Return _nif
        End Get
    End Property

    ''' <summary>How many materials of its own it takes.</summary>
    Public ReadOnly Property NewMaterials As Integer
        Get
            Return _materials.Count
        End Get
    End Property

    ''' <summary>Why no project can be made of <paramref name="view"/>: one of its shapes has no geometry. Nothing when it can.</summary>
    Public Shared Function WhyNot(view As Nifcontent_Class_Manolo) As String
        Select Case view.GetShapes().Select(Function(s) view.PrecombinedOf(s)).Where(Function(p) p IsNot Nothing).Select(Function(p) p.Fault).FirstOrDefault(Function(f) f <> PrecombinedFault.None)
            Case PrecombinedFault.None : Return Nothing
            Case PrecombinedFault.FileMissing : Return PreviewModel.RenderableMesh.PrecombinedMissing & ": no project created."
            Case PrecombinedFault.FileInArchive : Return PreviewModel.RenderableMesh.PrecombinedPacked & ": no project created."
            Case PrecombinedFault.FileMismatch : Return PreviewModel.RenderableMesh.PrecombinedMismatch & ": no project created."
            Case Else : Return PreviewModel.RenderableMesh.PrecombinedDamaged & ": no project created."
        End Select
    End Function

    ''' <param name="view">The NIF as the view has it, filled.</param>
    ''' <param name="project">The project's name, valid in a file's. Whether it serves for its materials, <see cref="Refusal"/>.</param>
    Public Sub New(view As Nifcontent_Class_Manolo, project As String)
        Dim why = WhyNot(view)
        If why IsNot Nothing Then Throw New InvalidOperationException(why)
        Dim copy = view.CopyOfPrecombinedView(), names As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each shape In copy.GetShapes().OfType(Of BSTriShape)().Where(Function(s) copy.PrecombinedOf(s) IsNot Nothing).ToList()
            copy.RemoveBlock(copy.ExtraDataDeNombre(shape, "PCD"))
            shape.Flags_ui = shape.Flags_ui And Not &H200UI
            If PrecombinedLaw.PaletteToProject(copy, shape) Then GiveItsOwnMaterial(copy, shape, project, names)
        Next
        copy.ForgetPrecombined()
        _nif = copy
    End Sub

    ''' <summary>A material with the palette scale at 1. A shape whose material file is not there has its material in the NIF, in a block of its own.</summary>
    Private Sub GiveItsOwnMaterial(nif As Nifcontent_Class_Manolo, shape As BSTriShape, project As String, names As HashSet(Of String))
        Dim light = DirectCast(nif.GetShader(shape), BSLightingShaderProperty), its = nif.MaterialDe(shape)
        If its.path = "" OrElse Not MaterialResolver.IsMaterialFileResolvable(MaterialsPrefix & its.path) Then
            light.GrayscaleToPaletteScale = 1.0F
            Return
        End If
        Dim clean = String.Join("_", If(shape.Name?.String, "").Split(Path.GetInvalidFileNameChars())), name = clean, n = 1     ' Wardrobe Manager gives every shape a name
        While Not names.Add(name)
            n += 1
            name = $"{clean}_{n}"
        End While
        Dim material = its.material.DuplicarConEstado(), key = $"{MaterialsPrefix}{project}\{name}.bgsm"
        material.GrayscaleToPaletteScale = 1.0F
        light.Name.String = key
        _materials.Add((key, material))
    End Sub

    ''' <summary>What the user has to change before its materials can be written in <paramref name="data"/>, to be shown as it is; Nothing when they can. The project's name goes in the NIF with
    ''' each material's path, and a NIF cannot hold every text; and a material that is there is another's - on the disk, or in the game's data: a loose file covers the one an archive
    ''' has.</summary>
    Public Function Refusal(data As String) As String
        If _materials.Any(Function(m) Not Nifcontent_Class_Manolo.TextFits(m.Key)) Then Return "The project name can only use Latin-1 characters."
        For Each m In _materials
            If FilesDictionary_class.Dictionary.ContainsKey(m.Key) OrElse File.Exists(Path.Combine(data, m.Key)) Then Return "Material already exists: " & m.Key
        Next
        Return Nothing
    End Function

    ''' <summary>Writes its materials in <paramref name="data"/>, and gives them to the files' dictionary, without which the app would not find them until it is opened again. What it wrote is
    ''' undone by <see cref="UndoMaterials"/>, also when it threw in the middle. With a <see cref="Refusal"/> it throws and writes nothing.</summary>
    Public Sub WriteMaterials(data As String)
        Dim why = Refusal(data)
        If why IsNot Nothing Then Throw New InvalidOperationException(why)
        For Each m In _materials
            Dim target = Path.Combine(data, m.Key), folder = Path.GetDirectoryName(target)
            If Not Directory.Exists(folder) Then
                Directory.CreateDirectory(folder)
                _folderMade = folder
            End If
            _written.Add((m.Key, target))
            m.Material.Save_To_Bgsm(target)
            FilesDictionary_class.AddOrUpdateDictionaryEntry(m.Key, New FilesDictionary_class.File_Location With {
                .BA2File = "", .Index = -1, .FullPath = m.Key, .SourceOrder = Integer.MaxValue, .FileDate = File.GetLastWriteTime(target)})
        Next
    End Sub

    ''' <summary>Takes away what <see cref="WriteMaterials"/> put: the files, their entries, and the folder it made when nothing else is in it. The project was not made. It does not throw:
    ''' what it cannot delete goes to the log.</summary>
    Public Sub UndoMaterials()
        For Each w In _written
            Try
                For Each its In {w.File, w.File & ".json"}      ' and what the .bgsm cannot hold (FO4UnifiedMaterial_Class.Save_To_Bgsm)
                    If File.Exists(its) Then File.Delete(its)
                Next
#If DEBUG Then
                ' ParityGate precombined-project [pp-material] directed mutant: the file deleted and its entry left
                If Fo4GBufferConstants.GateMutantOn("pp-undo-entry-kept") Then Continue For
#End If
                FilesDictionary_class.RemoveLooseEntry(w.Key)
            Catch ex As Exception
                Logger.LogLazy(Function() $"[PRECOMBINED] '{w.File}' could not be deleted: {ex.Message}")
            End Try
        Next
        _written.Clear()
        If _folderMade Is Nothing Then Return
        Try
            If Directory.Exists(_folderMade) AndAlso Not Directory.EnumerateFileSystemEntries(_folderMade).Any() Then Directory.Delete(_folderMade)
        Catch ex As Exception
            Logger.LogLazy(Function() $"[PRECOMBINED] '{_folderMade}' could not be deleted: {ex.Message}")
        End Try
        _folderMade = Nothing
    End Sub

End Class

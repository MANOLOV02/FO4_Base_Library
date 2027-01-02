Option Strict On
Option Explicit On

Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Threading.Tasks
Imports NiflySharp
Imports NiflySharp.Blocks
Imports NiflySharp.Structs
Imports SysNumerics = System.Numerics

''' <summary>FALLOUT 4'S PRECOMBINED MESHES (RE-Tooling docs\precombinados_fo4\re.md). A NIF of Meshes\PreCombined brings its shapes empty, each with an extra data named "PCD"
''' (BSPackedCombinedSharedGeomDataExtra, 0x1421EB790; BSPackedCombinedGeomDataExtra, 0x1421E89D0): a list of pieces, where each copy of a piece goes, and - the first class - the hash of
''' the name of a .csg file and the place in it the piece is read from. <see cref="PrecombinedLaw.Fill"/> gives the shapes their geometry in memory, as the game does when it hangs the NIF
''' (0x14048F3D0 -&gt; 0x1421E9360), and only for the view that asks for it. No plugin is read, nor its name used: the hash is compared with the names of the geometry files in the root of
''' the game's data, which FilesDictionary_class knows. Why a shape stays empty:</summary>
Public Enum PrecombinedFault
    ''' <summary>It does not: it has its geometry.</summary>
    None
    ''' <summary>The view did not ask for it (<see cref="PrecombinedLaw.Fill"/> was not called).</summary>
    NotRead
    ''' <summary>No file of the root of the game's data has the hash the NIF names.</summary>
    FileMissing
    ''' <summary>Its file is inside an archive. The game does not take it from there either: it opens it (0x1417BBAD0) from the places of 0x1416A8410 -&gt; 0x1416AAF50, which are the folders of
    ''' the loose files (0x1416B0C30) and its copies of whole archives (0x1416B4430); nothing else registers one (0x1416A83C0).</summary>
    FileInArchive
    ''' <summary>The file has no such piece, or one that is not as the NIF says.</summary>
    FileMismatch
    ''' <summary>The file cannot be read: not a .csg, cut short, or its packed data broken.</summary>
    FileDamaged
End Enum

''' <summary>What <see cref="PrecombinedLaw.Fill"/> left of one shape. The view reads it when it draws and when it lists its notices; nothing of it is written to a file.</summary>
Friend NotInheritable Class PrecombinedShape
    Friend Fault As PrecombinedFault
    ''' <summary>The vertices carry each copy's palette scale, and the material's counts as 1 (0x1421ECC8F..CF3, 0x1421EA232).</summary>
    Friend PaletteInVertex As Boolean
    ''' <summary>The palette scale of all its copies; Nothing when they have several.</summary>
    Friend PaletteScale As Single?
    ''' <summary>The shape had no vertex colours and got them for the palette (0x1421EA132..179). Its Vertex_Colors flag needs nothing of its own: it follows the vertex layout
    ''' (0x1421793F0, Fo4GBufferTechnique.EngineState).</summary>
    Friend ColourAdded As Boolean
    ''' <summary>How many pieces the shape has. The game puts them in an order that depends on its memory (0x1421EC210); here, the file's.</summary>
    Friend Pieces As Integer
    ''' <summary>It has triangles of the second or the third level of detail.</summary>
    Friend DetailLevels As Boolean
End Class

''' <summary>A shape stays empty, and why.</summary>
Friend NotInheritable Class PrecombinedException
    Inherits Exception
    Friend ReadOnly Fault As PrecombinedFault
    Friend Sub New(fault As PrecombinedFault, message As String)
        MyBase.New(message)
        Me.Fault = fault
    End Sub
End Class

''' <summary>A piece as a .csg keeps it: its vertices, of the desc's stride, then its indices (0x1417BB7A0).</summary>
Friend NotInheritable Class PrecombinedGeometry
    Friend Desc As ULong
    Friend Vertices As Integer
    Friend Indices As Integer
    Friend Data As Byte()
    ''' <summary>Why it could not be read; Nothing when it was.</summary>
    Friend Failure As PrecombinedException
End Class

''' <summary>The index of one .csg (0x1417BD720: "bcsg", the chunks, the records of 0x1417BF320) or .psg ("bpsg", the records and the data as it is). It keeps no open file.</summary>
Friend NotInheritable Class PrecombinedArchive
    Friend Const ChunkSize As Integer = &H10000
    Private Const Packed As UInteger = &H67736362UI, Plain As UInteger = &H67737062UI

    Friend ReadOnly FilePath As String
    Friend ReadOnly Length As Long
    Friend ReadOnly LastWrite As Date
    Private ReadOnly _records As New Dictionary(Of UInteger, (Desc As ULong, Vertices As UInteger, Indices As UInteger))
    ''' <summary>The packed size and the place of each chunk; Nothing for a .psg.</summary>
    Private ReadOnly _chunks As (Size As UInteger, Offset As UInteger)()
    ''' <summary>.psg: where offset 0 of the records is.</summary>
    Private ReadOnly _dataStart As Long

    Friend Sub New(info As FileInfo)
        FilePath = info.FullName : Length = info.Length : LastWrite = info.LastWriteTimeUtc
        Using f = OpenShared(FilePath), r As New BinaryReader(f)
            If f.Length < 12 Then Throw Damaged("too short")
            Dim magic = r.ReadUInt32()
            If magic <> Packed AndAlso magic <> Plain Then Throw Damaged("not a geometry file")
            Dim records = r.ReadUInt32(), chunks = If(magic = Packed, r.ReadUInt32(), 0UI)
            If f.Position + 8L * chunks + 20L * records > f.Length Then Throw Damaged("its index does not fit in it")
            If magic = Packed Then
                Dim table(CInt(chunks) - 1) As (Size As UInteger, Offset As UInteger)
                For i = 0 To table.Length - 1
                    table(i) = (r.ReadUInt32(), r.ReadUInt32())
                Next
                _chunks = table
            End If
            For i = 1L To records
                Dim offset = r.ReadUInt32()
                _records(offset) = (r.ReadUInt64(), r.ReadUInt32(), r.ReadUInt32())
            Next
            _dataStart = f.Position
        End Using
    End Sub

    ''' <summary>Opened so that another program can write or delete it meanwhile.</summary>
    Friend Shared Function OpenShared(filePath As String) As FileStream
        Return New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
    End Function

    Private Function Damaged(what As String) As PrecombinedException
        Return New PrecombinedException(PrecombinedFault.FileDamaged, $"{Path.GetFileName(FilePath)}: {what}")
    End Function

    ''' <summary>The piece at <paramref name="offset"/>. The offsets are of the unpacked data: the chunk is the offset / 0x10000 (CsgStream::Read 0x1417C11F0), and
    ''' <paramref name="chunkOf"/> gives it (<see cref="ReadChunk"/>, kept by the store).</summary>
    Friend Function Read(f As FileStream, offset As UInteger, chunkOf As Func(Of Integer, Byte())) As PrecombinedGeometry
        Dim rec As (Desc As ULong, Vertices As UInteger, Indices As UInteger) = Nothing
        If Not _records.TryGetValue(offset, rec) Then Throw New PrecombinedException(PrecombinedFault.FileMismatch, $"{Path.GetFileName(FilePath)}: no piece at {offset}")
        Dim total = CLng((rec.Desc << 2) And &H3CUL) * rec.Vertices + 2L * rec.Indices
        Dim room = If(_chunks Is Nothing, f.Length - _dataStart, CLng(_chunks.Length) * ChunkSize)
        If offset + total > room Then Throw Damaged($"the piece at {offset} goes past the end of the data")
        Dim data(CInt(total) - 1) As Byte
        If _chunks Is Nothing Then
            f.Position = _dataStart + offset
            f.ReadExactly(data, 0, data.Length)
        Else
            Dim done = 0
            While done < data.Length
                Dim at = CLng(offset) + done, inside = CInt(at And &HFFFFL), c = chunkOf(CInt(at >> 16)), n = Math.Min(c.Length - inside, data.Length - done)
                If n <= 0 Then Throw Damaged($"chunk {at >> 16} is too short")
                Buffer.BlockCopy(c, inside, data, done, n)
                done += n
#If DEBUG Then
                ' ParityGate precombined [pc-file] directed mutant: a piece cut at the end of its first chunk
                If Fo4GBufferConstants.GateMutantOn("pc-first-chunk-only") Then Exit While
#End If
            End While
        End If
        Return New PrecombinedGeometry With {.Desc = rec.Desc, .Vertices = CInt(rec.Vertices), .Indices = CInt(rec.Indices), .Data = data}
    End Function

    ''' <summary>Chunk <paramref name="k"/>, unpacked: a zlib stream of its own that gives 0x10000 bytes, or fewer in the last one (0x1417C13A0..1C).</summary>
    Friend Function ReadChunk(f As FileStream, k As Integer) As Byte()
        Dim c = _chunks(k)
        If CLng(c.Offset) + c.Size > f.Length Then Throw Damaged($"chunk {k} goes past the end of the file")
        Dim packedBytes(CInt(c.Size) - 1) As Byte
        f.Position = c.Offset
        f.ReadExactly(packedBytes, 0, packedBytes.Length)
        Dim data(ChunkSize - 1) As Byte, n = 0
        Using ms As New MemoryStream(packedBytes), z As New ZLibStream(ms, CompressionMode.Decompress)
            Dim got = z.Read(data, 0, ChunkSize)
            While got > 0
                n += got
                got = z.Read(data, n, ChunkSize - n)
            End While
        End Using
        If n < ChunkSize Then
            If k < _chunks.Length - 1 Then Throw Damaged($"chunk {k} is too short")
            ReDim Preserve data(n - 1)
        End If
        Return data
    End Function

End Class

''' <summary>The geometry files a program has read, and the unpacked chunks read last: one per program, for all its files. Which files there are, and which of two of one name wins, is
''' FilesDictionary_class's answer, asked in each <see cref="PrecombinedLaw.Fill"/>; from it comes only where the file is - a .csg has hundreds of megabytes and is never read whole -, and a
''' file whose size or date changed is read again.</summary>
Public NotInheritable Class PrecombinedStore
    ''' <summary>The extensions of a geometry file, packed and plain (0x1424742A8, 0x142474298).</summary>
    Public Shared ReadOnly Extensions As String() = {".csg", ".psg"}
    ''' <summary>The chunks kept, of all the files together: the number the game keeps of each file (0x1417BD8F7).</summary>
    Private Const ChunksKept As Integer = 256

    Private ReadOnly _lock As New Object()
    Private ReadOnly _archives As New Dictionary(Of String, PrecombinedArchive)(StringComparer.OrdinalIgnoreCase)
    Private ReadOnly _chunks As New Dictionary(Of (Archive As PrecombinedArchive, Index As Integer), LinkedListNode(Of (Archive As PrecombinedArchive, Index As Integer, Data As Byte())))
    ''' <summary>The chunks from the one used last.</summary>
    Private ReadOnly _recent As New LinkedList(Of (Archive As PrecombinedArchive, Index As Integer, Data As Byte()))

    ''' <summary>The name of a .csg as the NIF names it: a reflected CRC-32 from 0, without the last inversion (0x1416591A0, its table 0x14267B390), of the name without folder nor extension
    ''' (0x14169BB10), in lower case (0x14169BCB0).</summary>
    Friend Shared Function HashOf(nameWithoutExtension As String) As UInteger
        Dim h = 0UI
        For Each b In Encoding.Latin1.GetBytes(nameWithoutExtension)
            Dim capital = b >= &H41 AndAlso b <= &H5A
#If DEBUG Then
            ' ParityGate precombined [pc-name] directed mutant: the name in the case the disk has it
            If Fo4GBufferConstants.GateMutantOn("pc-name-case") Then capital = False
#End If
            h = h Xor If(capital, CUInt(b) + &H20UI, CUInt(b))
            For i = 1 To 8
                h = If((h And 1UI) <> 0UI, (h >> 1) Xor &HEDB88320UI, h >> 1)
            Next
        Next
        Return h
    End Function

    ''' <summary>The pieces <paramref name="wanted"/>, read in the order they have in their files, so that each chunk is unpacked once. A piece that
    ''' cannot be read says why (<see cref="PrecombinedGeometry.Failure"/>) and stops no other.</summary>
    Friend Function Read(wanted As IEnumerable(Of (Hash As UInteger, Offset As UInteger))) As Dictionary(Of (Hash As UInteger, Offset As UInteger), PrecombinedGeometry)
        Dim result As New Dictionary(Of (Hash As UInteger, Offset As UInteger), PrecombinedGeometry)
        Dim byFile = wanted.Distinct().GroupBy(Function(w) w.Hash).ToList()
        If byFile.Count = 0 Then Return result
        SyncLock _lock
            Dim files = GeometryFiles()
            For Each g In byFile
                Dim failure = ReadFile(g.OrderBy(Function(w) w.Offset).ToList(), files, result)
                If failure Is Nothing Then Continue For
                For Each w In g.Where(Function(x) Not result.ContainsKey(x)).ToList()
                    result(w) = New PrecombinedGeometry With {.Failure = failure}
                Next
            Next
        End SyncLock
        Return result
    End Function

    ''' <summary>The pieces of one file into <paramref name="result"/>; what kept the whole file from being read, Nothing when it was.</summary>
    Private Function ReadFile(pieces As List(Of (Hash As UInteger, Offset As UInteger)), files As Dictionary(Of UInteger, FilesDictionary_class.File_Location), result As Dictionary(Of (Hash As UInteger, Offset As UInteger), PrecombinedGeometry)) As PrecombinedException
        Dim entry As FilesDictionary_class.File_Location = Nothing
        If Not files.TryGetValue(pieces(0).Hash, entry) Then Return New PrecombinedException(PrecombinedFault.FileMissing, $"no geometry file of hash {pieces(0).Hash:X8} in the game's data")
        Dim packed = Not entry.IsLosseFile
#If DEBUG Then
        ' ParityGate precombined-files [pi-archive] directed mutant: one inside an archive looked for as a loose one
        If Fo4GBufferConstants.GateMutantOn("pc-packed-as-loose") Then packed = False
#End If
        If packed Then Return New PrecombinedException(PrecombinedFault.FileInArchive, $"{entry.FullPath} is inside {entry.BA2File}")
        Try
            Dim info As New FileInfo(Path.Combine(FilesDictionary_class.FO4Path, entry.FullPath))
            If Not info.Exists Then Return New PrecombinedException(PrecombinedFault.FileMissing, $"{entry.FullPath} is no longer there")
            Dim a = ArchiveOf(info)
            Using f = PrecombinedArchive.OpenShared(a.FilePath)
                For Each w In pieces
                    Try
                        result(w) = a.Read(f, w.Offset, Function(k) ChunkOf(a, f, k))
                    Catch ex As Exception
                        result(w) = New PrecombinedGeometry With {.Failure = AsFault(ex)}
                    End Try
                Next
            End Using
            Return Nothing
        Catch ex As Exception
            Return AsFault(ex)
        End Try
    End Function

    ''' <summary>What went wrong, as a reason of the shape: broken packed data, and a file the system does not let read, are a file that cannot be read.</summary>
    Friend Shared Function AsFault(ex As Exception) As PrecombinedException
        Return If(TryCast(ex, PrecombinedException), New PrecombinedException(PrecombinedFault.FileDamaged, $"{ex.GetType().Name}: {ex.Message}"))
    End Function

    ''' <summary>The geometry files of the root of the game's data (where the game looks for them: "&lt;plugin&gt; - Geometry.csg", 0x1402EEFF0), by the hash of their name.</summary>
    Private Shared Function GeometryFiles() As Dictionary(Of UInteger, FilesDictionary_class.File_Location)
        Dim r As New Dictionary(Of UInteger, FilesDictionary_class.File_Location)
        For Each key In FilesDictionary_class.GetFilesInDirectory("", Extensions)
            Dim entry = FilesDictionary_class.TryGetEntry(key)
            If entry IsNot Nothing Then r.TryAdd(HashOf(Path.GetFileNameWithoutExtension(key)), entry)
        Next
        Return r
    End Function

    Private Function ArchiveOf(info As FileInfo) As PrecombinedArchive
        Dim a As PrecombinedArchive = Nothing
        If _archives.TryGetValue(info.FullName, a) Then
            If a.Length = info.Length AndAlso a.LastWrite = info.LastWriteTimeUtc Then Return a
            _archives.Remove(info.FullName)
            For Each k In _chunks.Keys.Where(Function(x) x.Archive Is a).ToList()
                _recent.Remove(_chunks(k))
                _chunks.Remove(k)
            Next
        End If
        a = New PrecombinedArchive(info)
        _archives(info.FullName) = a
        Return a
    End Function

    Private Function ChunkOf(a As PrecombinedArchive, f As FileStream, k As Integer) As Byte()
        Dim node As LinkedListNode(Of (Archive As PrecombinedArchive, Index As Integer, Data As Byte())) = Nothing
        If _chunks.TryGetValue((a, k), node) Then
            _recent.Remove(node)
            _recent.AddFirst(node)
            Return node.Value.Data
        End If
        Dim data = a.ReadChunk(f, k)
        _chunks((a, k)) = _recent.AddFirst((a, k, data))
        If _recent.Count > ChunksKept Then
            Dim last = _recent.Last.Value
            _recent.RemoveLast()
            _chunks.Remove((last.Archive, last.Index))
        End If
        Return data
    End Function

End Class

''' <summary>The law of a precombined shape; its sources, in <see cref="PrecombinedFault"/>'s header.</summary>
Public Module PrecombinedLaw

    ''' <summary>One piece of a shape: its counts as the PCD gives them - triangles and first index per level of detail - and its copies.</summary>
    Private NotInheritable Class Piece
        Friend Desc As ULong
        Friend Vertices As Integer
        Friend Triangles As Integer()
        Friend FirstIndex As Integer()
        Friend Copies As List(Of BSPackedGeomDataCombined)
        ''' <summary>Where its geometry is; Nothing when the PCD brings it.</summary>
        Friend Source As (Hash As UInteger, Offset As UInteger)?
        Friend Vertex As BSVertexData()
        Friend Index As UShort()

        ''' <param name="levels">Triangles and first index of each level, as the file has them.</param>
        Friend Sub New(desc As ULong, vertices As UInteger, copies As List(Of BSPackedGeomDataCombined), levels As UInteger())
            Me.Desc = desc : Me.Vertices = CInt(vertices) : Me.Copies = copies
            Triangles = {CInt(levels(0)), CInt(levels(2)), CInt(levels(4))}
            FirstIndex = {CInt(levels(1)), CInt(levels(3)), CInt(levels(5))}
        End Sub
    End Class

    ''' <summary>A step of a byte of a normal, and of a colour, as the game unpacks them (0x141831B60): one over (255 / the range).</summary>
    Private ReadOnly SignedStep As Single = 1.0F / (255.0F / 2.0F), UnitStep As Single = 1.0F / 255.0F

    ''' <summary>The precombined shapes of a Fallout 4 NIF that have no geometry: what <see cref="Fill"/> fills.</summary>
    Public Function EmptyShapes(nif As Nifcontent_Class_Manolo) As List(Of BSTriShape)
        If nif?.Header?.Version Is Nothing OrElse Not nif.Header.Version.IsFO4() Then Return New List(Of BSTriShape)
        Return nif.GetShapes().OfType(Of BSTriShape)().Where(Function(s) s.VertexCount = 0 AndAlso nif.HasPrecombinedData(s)).ToList()
    End Function

    ''' <summary>FILLS the precombined shapes of <paramref name="nif"/> that are empty, from the geometry files of the game's data, and marks the NIF as one to look at
    ''' (<see cref="Nifcontent_Class_Manolo.PrecombinedView"/>). For a view, before it takes the shapes; a NIF without precombined shapes is left as it is. It throws for no file: a shape
    ''' that cannot be filled stays empty with its reason, and the others are drawn.</summary>
    Public Sub Fill(nif As Nifcontent_Class_Manolo, store As PrecombinedStore)
        ArgumentNullException.ThrowIfNull(store)
        Dim shapes = EmptyShapes(nif).ToArray()
        If shapes.Length = 0 Then Exit Sub
        Dim pieces(shapes.Length - 1) As List(Of Piece), states(shapes.Length - 1) As PrecombinedShape, wanted As New List(Of (Hash As UInteger, Offset As UInteger))
        For i = 0 To shapes.Length - 1
            states(i) = New PrecombinedShape()
            Try
                pieces(i) = PiecesOf(nif, shapes(i))
                wanted.AddRange(pieces(i).Where(Function(p) p.Source.HasValue).Select(Function(p) p.Source.Value))
            Catch ex As Exception
                Fail(states(i), shapes(i), New PrecombinedException(PrecombinedFault.FileMismatch, ex.Message))
            End Try
        Next
        Dim read = store.Read(wanted)
        Parallel.For(0, shapes.Length,
            Sub(i)
                If pieces(i) Is Nothing Then Return
                Try
                    FillShape(nif, shapes(i), pieces(i), read, states(i))
                Catch ex As Exception
                    Fail(states(i), shapes(i), PrecombinedStore.AsFault(ex))
                End Try
            End Sub)
        For i = 0 To shapes.Length - 1
            nif.NotePrecombined(shapes(i), states(i))
        Next
        nif.PrecombinedView = True
#If DEBUG Then
        ' GATE ONLY (WmMismaEscenaGate --create-from-nif [pc-same-image]): the view with the palette its project has, so that nothing else can tell the two images apart
        If Fo4GBufferConstants.GateMutantOn("pc-view-as-project") Then
            For i = 0 To shapes.Length - 1
                If states(i).PaletteInVertex Then states(i).PaletteInVertex = PaletteToProject(nif, shapes(i))
            Next
        End If
#End If
    End Sub

    ''' <summary>THE PALETTE OF A SHAPE WITHOUT ITS PCD. The game takes the material's scale S again, and the row of the palette is S - (1 - red) (the pixel's law, b09 rec2962 and rec2963); in the
    ''' view it is the red alone. Of the filled <paramref name="shape"/> of <paramref name="nif"/>:
    ''' <list type="bullet">
    ''' <item>it had no colours and S is the scale of all its copies: the colours it got go away, and the row is S;</item>
    ''' <item>else the red becomes red + 255 (1 - S), to the nearest byte: the same row. Only the red, which is all the palette reads;</item>
    ''' <item>and when some red does not fit in a byte that way, nothing is changed and the answer is True: it needs a material with S = 1.</item>
    ''' </list></summary>
    Friend Function PaletteToProject(nif As Nifcontent_Class_Manolo, shape As BSTriShape) As Boolean
        Dim p = nif.PrecombinedOf(shape)
        If p Is Nothing OrElse Not p.PaletteInVertex Then Return False
        Dim scale = nif.MaterialDe(shape).material.GrayscaleToPaletteScale
        If p.ColourAdded AndAlso p.PaletteScale.HasValue AndAlso p.PaletteScale.Value = scale Then
            shape.HasVertexColors = False
            shape.CalcDataSizes(nif.Header.Version)
            Return False
        End If
        If p.ColourAdded Then       ' the file says it too; the game follows the vertex layout (0x1421793F0)
            Dim light = DirectCast(nif.GetShader(shape), BSLightingShaderProperty)
            light.ShaderFlags_F4SPF2 = light.ShaderFlags_F4SPF2 Or NiflySharp.Enums.Fallout4ShaderPropertyFlags2.Vertex_Colors
        End If
        Dim lift = 255.0R * (1.0R - scale), data = shape.VertexData
#If DEBUG Then
        ' ParityGate precombined-project [pp-corpus] directed mutant: the red as the view has it
        If Fo4GBufferConstants.GateMutantOn("pp-red-as-view") Then lift = 0
#End If
        Dim red = Function(b As Byte) Math.Floor(b + lift + 0.5R)
        If data.Any(Function(v) red(v.VertexColors.R) < 0 OrElse red(v.VertexColors.R) > 255) Then Return True
        For i = 0 To data.Count - 1
            Dim v = data(i)
            v.VertexColors.R = CByte(red(v.VertexColors.R))
            data(i) = v
        Next
        Return False
    End Function

    Private Sub Fail(state As PrecombinedShape, shape As BSTriShape, ex As PrecombinedException)
        state.Fault = ex.Fault
        Logger.LogLazy(Function() $"[PRECOMBINED] '{shape.Name?.String}': {ex.Fault}: {ex.Message}")
    End Sub

    ''' <summary>The pieces of the shape's PCD, in the file's order. Those of the class that brings its geometry have it here.</summary>
    Private Function PiecesOf(nif As Nifcontent_Class_Manolo, shape As BSTriShape) As List(Of Piece)
        Dim extra = nif.ExtraDataDeNombre(shape, "PCD"), r As New List(Of Piece), wantedVertices, wantedTriangles As UInteger
        Dim inFile = TryCast(extra, BSPackedCombinedSharedGeomDataExtra), inside = TryCast(extra, BSPackedCombinedGeomDataExtra)
        If inFile IsNot Nothing Then
            For i = 0 To inFile.ObjectData.Count - 1
                Dim o = inFile.ObjectData(i), at = inFile.[Object](i)
                r.Add(New Piece(o.VertexDesc.Value, o.NumVerts, o.Combined, {o.TriCountLOD0, o.TriOffsetLOD0, o.TriCountLOD1, o.TriOffsetLOD1, o.TriCountLOD2, o.TriOffsetLOD2}) With {.Source = (at.FilenameHash, at.DataOffset)})
            Next
            wantedVertices = inFile.NumVertices : wantedTriangles = inFile.NumTriangles
        ElseIf inside IsNot Nothing Then
            For Each o In inside.ObjectData
                r.Add(New Piece(o.VertexDesc.Value, o.NumVerts, o.Combined, {o.TriCountLOD0, o.TriOffsetLOD0, o.TriCountLOD1, o.TriOffsetLOD1, o.TriCountLOD2, o.TriOffsetLOD2}) With {
                    .Vertex = o.VertexData.ToArray(), .Index = o.Triangles.SelectMany(Function(t) New UShort() {t.V1, t.V2, t.V3}).ToArray()})
            Next
            wantedVertices = inside.NumVertices : wantedTriangles = inside.NumTriangles
        Else
            Throw New PrecombinedException(PrecombinedFault.FileMismatch, "its PCD is of another class")
        End If
        Dim vertices = r.Sum(Function(p) CLng(p.Vertices) * p.Copies.Count), triangles = r.Sum(Function(p) p.Triangles.Sum(Function(t) CLng(t)) * p.Copies.Count)
        If vertices <> wantedVertices OrElse triangles <> wantedTriangles OrElse vertices = 0 Then
            Throw New PrecombinedException(PrecombinedFault.FileMismatch, $"its pieces give {vertices} vertices and {triangles} triangles, its header says {wantedVertices} and {wantedTriangles}")
        End If
        If vertices > UShort.MaxValue Then Throw New PrecombinedException(PrecombinedFault.FileMismatch, $"{vertices} vertices in one shape")
        Return r
    End Function

    ''' <summary>The shape as 0x1421E9360 leaves it: level of detail by level, and in each its pieces with their copies; a piece's vertices go in the first time it comes (0x1421EC770). The
    ''' game puts the centre of the pieces as the shape's translation and takes it from the vertices; here the translation is the file's, so every vertex ends in the same place.</summary>
    Private Sub FillShape(nif As Nifcontent_Class_Manolo, shape As BSTriShape, pieces As List(Of Piece), read As Dictionary(Of (Hash As UInteger, Offset As UInteger), PrecombinedGeometry), state As PrecombinedShape)
        Dim desc = shape.VertexDesc.Value
        For Each p In pieces
            If p.Source.HasValue Then
                Dim g = read(p.Source.Value)
                If g.Failure IsNot Nothing Then Throw g.Failure
                If g.Desc <> p.Desc OrElse g.Vertices <> p.Vertices OrElse g.Indices <> 3 * p.Triangles.Sum() Then Throw New PrecombinedException(PrecombinedFault.FileMismatch, $"the piece at {p.Source.Value.Offset} is not as the NIF says")
                Unpack(g, p)
            End If
            ' the pieces are in half precision and the shape in full, with the same channels: the only layouts the files have
            If ((p.Desc >> 44) And &H400UL) <> 0UL OrElse ((p.Desc >> 44) Or &H400UL) <> (desc >> 44) Then Throw New PrecombinedException(PrecombinedFault.FileMismatch, $"vertex layouts {p.Desc:X16} and {desc:X16}")
            Dim nv = p.Vertices, ni = p.Index.Length
            If p.Vertex.Length <> nv OrElse p.Index.Any(Function(x) x >= nv) Then Throw New PrecombinedException(PrecombinedFault.FileMismatch, "an index past the vertices")
            For k = 0 To 2
                If CLng(p.FirstIndex(k)) + 3L * p.Triangles(k) > ni Then Throw New PrecombinedException(PrecombinedFault.FileMismatch, "a level of detail goes past the indices")
            Next
        Next
        ' 0x1421E9936..947: the palette is SLSF1 bit 4 or 5 of a lighting shader
        Dim light = TryCast(nif.GetShader(shape), BSLightingShaderProperty)
        Dim palette = light IsNot Nothing AndAlso (CUInt(light.ShaderFlags_F4SPF1) And &H30UI) <> 0UI
        Dim coloured = shape.HasVertexColors
        Dim vertices As New List(Of BSVertexData)(), triangles As New List(Of Triangle)(), first As New Dictionary(Of Piece, Integer)()
        Dim order = Enumerable.Range(0, 3).SelectMany(Function(k) pieces.Select(Function(p) (Piece:=p, Level:=k)))
#If DEBUG Then
        ' ParityGate precombined [pc-corpus] directed mutant: every level of a piece together, not every piece of a level
        If Fo4GBufferConstants.GateMutantOn("pc-piece-major") Then order = pieces.SelectMany(Function(p) Enumerable.Range(0, 3).Select(Function(k) (Piece:=p, Level:=k)))
#End If
        For Each x In order
            Dim p = x.Piece, count = p.Triangles(x.Level), start = 0
            If count = 0 Then Continue For
            If Not first.TryGetValue(p, start) Then
                start = vertices.Count
                first(p) = start
                For Each c In p.Copies
                    For Each v In p.Vertex
                        vertices.Add(PlaceVertex(v, c, shape, palette, coloured))
                    Next
                Next
            End If
            For copy = 0 To p.Copies.Count - 1
                Dim b = start + copy * p.Vertices
                For t = p.FirstIndex(x.Level) To p.FirstIndex(x.Level) + 3 * count - 1 Step 3
                    triangles.Add(New Triangle(CUShort(b + p.Index(t)), CUShort(b + p.Index(t + 1)), CUShort(b + p.Index(t + 2))))
                Next
            Next
        Next
        If palette AndAlso Not coloured Then shape.HasVertexColors = True
        shape.SetTriangles(nif.Header.Version, triangles)
        shape.SetVertexData(vertices)
        shape.CalcDataSizes(nif.Header.Version)
        state.PaletteInVertex = palette
        Dim scales = pieces.Where(Function(p) p.Triangles.Sum() > 0).SelectMany(Function(p) p.Copies).Select(Function(c) c.GrayscaletoPaletteScale).Distinct().Take(2).ToList()
        If scales.Count = 1 Then state.PaletteScale = scales(0)
        state.ColourAdded = palette AndAlso Not coloured
        state.Pieces = pieces.Count
        state.DetailLevels = pieces.Any(Function(p) p.Triangles(1) > 0 OrElse p.Triangles(2) > 0)
    End Sub

    ''' <summary>The bytes of a .csg piece as vertices, by their desc's offsets, and its indices.</summary>
    Private Sub Unpack(g As PrecombinedGeometry, p As Piece)
        Dim d = g.Data, stride = CInt((g.Desc << 2) And &H3CUL), flags = g.Desc >> 44
        Dim uv = OffsetAt(g.Desc, 2), normal = OffsetAt(g.Desc, 4), tangent = OffsetAt(g.Desc, 5), colour = OffsetAt(g.Desc, 6)
        Dim vertices(g.Vertices - 1) As BSVertexData, indices(g.Indices - 1) As UShort
        For i = 0 To g.Vertices - 1
            Dim o = i * stride, v As New BSVertexData()
            v.VertexHalf.X = BitConverter.ToHalf(d, o) : v.VertexHalf.Y = BitConverter.ToHalf(d, o + 2) : v.VertexHalf.Z = BitConverter.ToHalf(d, o + 4)
            If (flags And &H10UL) <> 0UL Then v.BitangentXHalf = BitConverter.ToHalf(d, o + 6)
            If (flags And &H2UL) <> 0UL Then v.UV.U = BitConverter.ToHalf(d, o + uv) : v.UV.V = BitConverter.ToHalf(d, o + uv + 2)
            If (flags And &H8UL) <> 0UL Then
                v.Normal.X = Signed(d(o + normal)) : v.Normal.Y = Signed(d(o + normal + 1)) : v.Normal.Z = Signed(d(o + normal + 2)) : v.BitangentY = Signed(d(o + normal + 3))
            End If
            If (flags And &H18UL) = &H18UL Then
                v.Tangent.X = Signed(d(o + tangent)) : v.Tangent.Y = Signed(d(o + tangent + 1)) : v.Tangent.Z = Signed(d(o + tangent + 2)) : v.BitangentZ = Signed(d(o + tangent + 3))
            End If
            If (flags And &H20UL) <> 0UL Then
                v.VertexColors.R = d(o + colour) : v.VertexColors.G = d(o + colour + 1) : v.VertexColors.B = d(o + colour + 2) : v.VertexColors.A = d(o + colour + 3)
            End If
            vertices(i) = v
        Next
        For i = 0 To g.Indices - 1
            indices(i) = BitConverter.ToUInt16(d, g.Vertices * stride + 2 * i)
        Next
        p.Vertex = vertices : p.Index = indices
    End Sub

    ''' <summary>The offset nibble <paramref name="nibble"/> of a vertex desc says, in bytes.</summary>
    Private Function OffsetAt(desc As ULong, nibble As Integer) As Integer
        Return CInt((desc >> (4 * nibble)) And &HFUL) * 4
    End Function

    ''' <summary>A vertex of a piece in the place of one of its copies (0x1421EC970): the position by the copy's turn, scale and place (0x1416B61F0, in its order of operations), then from the
    ''' shape's translation; the normal, the tangent and the bitangent by the turn alone, neither scaled nor made of length 1; the colour, with a palette, times the copy's scale, its alpha
    ''' as it is. The bytes are packed again by cutting the decimals, with no limits (0x141831A00).</summary>
    Private Function PlaceVertex(v As BSVertexData, c As BSPackedGeomDataCombined, shape As BSTriShape, palette As Boolean, coloured As Boolean) As BSVertexData
        Dim r = c.Transform.Rotation, s = c.Transform.Scale, t = c.Transform.Translation, centre = shape.Translation, w = v
        Dim p = Turn(r, CSng(v.VertexHalf.X), CSng(v.VertexHalf.Y), CSng(v.VertexHalf.Z))
        w.Vertex = New SysNumerics.Vector3(p.X * s + t.X - centre.X, p.Y * s + t.Y - centre.Y, p.Z * s + t.Z - centre.Z)
        If shape.HasNormals Then
            Dim n = Turn(r, FromSigned(v.Normal.X), FromSigned(v.Normal.Y), FromSigned(v.Normal.Z))
            w.Normal.X = ToSigned(n.X) : w.Normal.Y = ToSigned(n.Y) : w.Normal.Z = ToSigned(n.Z)
        End If
        If shape.HasTangents Then
            Dim g = Turn(r, FromSigned(v.Tangent.X), FromSigned(v.Tangent.Y), FromSigned(v.Tangent.Z))
            Dim b = Turn(r, CSng(v.BitangentXHalf), FromSigned(v.BitangentY), FromSigned(v.BitangentZ))
            w.Tangent.X = ToSigned(g.X) : w.Tangent.Y = ToSigned(g.Y) : w.Tangent.Z = ToSigned(g.Z)
            w.BitangentX = b.X : w.BitangentY = ToSigned(b.Y) : w.BitangentZ = ToSigned(b.Z)
        End If
        If palette Then
            Dim k = c.GrayscaletoPaletteScale
            w.VertexColors.R = Cut(Tone(v.VertexColors.R, coloured) * k * 255.0F)
            w.VertexColors.G = Cut(Tone(v.VertexColors.G, coloured) * k * 255.0F)
            w.VertexColors.B = Cut(Tone(v.VertexColors.B, coloured) * k * 255.0F)
            w.VertexColors.A = Cut(Tone(v.VertexColors.A, coloured) * 255.0F)
        End If
        Return w
    End Function

    ''' <summary>A byte of colour as the game unpacks it; a shape without colours takes white.</summary>
    Private Function Tone(b As Byte, coloured As Boolean) As Single
        Return If(coloured, b * UnitStep, 1.0F)
    End Function

    Private Function Turn(r As Matrix33, x As Single, y As Single, z As Single) As SysNumerics.Vector3
        Return New SysNumerics.Vector3(x * r.M11 + y * r.M21 + z * r.M31, x * r.M12 + y * r.M22 + z * r.M32, x * r.M13 + y * r.M23 + z * r.M33)
    End Function

    ''' <summary>NiflySharp keeps the bytes of a normal as signed ones: the same bits.</summary>
    Private Function Signed(b As Byte) As SByte
        Return CSByte(If(b > 127, b - 256, CInt(b)))
    End Function

    Private Function FromSigned(b As SByte) As Single
        Return (CInt(b) And 255) * SignedStep - 1.0F
    End Function

    Private Function ToSigned(x As Single) As SByte
        Return Signed(Cut((x + 1.0F) * (255.0F / 2.0F)))
    End Function

    ''' <summary>cvttss2si, and its low byte.</summary>
    Private Function Cut(x As Single) As Byte
        Return CByte(CInt(MathF.Truncate(x)) And 255)
    End Function

    ''' <summary>The palette scale the draw of <paramref name="shape"/> takes: 1 when its vertices carry the scale of each copy, else the material's. Read at each draw, so it does not matter
    ''' how many times a program reads the material again.</summary>
    Friend Function PaletteScaleOf(shape As IRenderableShape, materialScale As Single) As Single
        Dim p = shape?.NifContent?.PrecombinedOf(shape.NifShape)
        If p Is Nothing OrElse Not p.PaletteInVertex Then Return materialScale
#If DEBUG Then
        ' ParityGate precombined [pc-palette] directed mutant: the material's scale on top of the copies'
        If Fo4GBufferConstants.GateMutantOn("pc-palette-twice") Then Return materialScale
#End If
        Return 1.0F
    End Function

End Module

Partial Public Class Nifcontent_Class_Manolo

    Private ReadOnly _precombined As New Dictionary(Of INiShape, PrecombinedShape)(System.Collections.Generic.ReferenceEqualityComparer.Instance)

    ''' <summary>The NIF is one to look at: its precombined shapes got their geometry in memory (<see cref="PrecombinedLaw.Fill"/>). The three saves refuse it, and so they do a NIF that took
    ''' a copy of one of its shapes. False, the default, any other NIF - a project made from a precombined mesh before included.</summary>
    Public Property PrecombinedView As Boolean

    ''' <summary>The NIF is another file's from now on (its load), or a common mesh (PrecombinedProject).</summary>
    Friend Sub ForgetPrecombined()
        _precombined.Clear()
        PrecombinedView = False
    End Sub

    ''' <summary>Another NIF with everything this one has, its filled shapes included: what a project is made on. By the bytes of a save without its normalizations, so each block keeps its
    ''' place; this one is not touched and nothing goes to a file.</summary>
    Friend Function CopyOfPrecombinedView() As Nifcontent_Class_Manolo
        Dim copy As New Nifcontent_Class_Manolo()
        Using ms As New MemoryStream()
            If MyBase.Save(ms, New NifFileSaveOptions With {.RemoveUnreferencedBlocks = False, .SortBlocks = False}) <> 0 Then Throw New InvalidDataException("the NIF cannot be copied")
            copy.Load_Manolo(ms.ToArray())
        End Using
        For i = 0 To Blocks.Count - 1
            Dim p = PrecombinedOf(TryCast(Blocks(i), INiShape))
            If p IsNot Nothing Then copy.NotePrecombined(DirectCast(copy.Blocks(i), INiShape), p)
        Next
        Return copy
    End Function

    ''' <summary>What <see cref="PrecombinedLaw.Fill"/> left of <paramref name="shape"/>; Nothing for a shape it did not see.</summary>
    Friend Function PrecombinedOf(shape As INiShape) As PrecombinedShape
        Dim p As PrecombinedShape = Nothing
        If shape Is Nothing OrElse Not _precombined.TryGetValue(shape, p) Then Return Nothing
        Return p
    End Function

    Friend Sub NotePrecombined(shape As INiShape, state As PrecombinedShape)
        _precombined(shape) = state
    End Sub

    ''' <summary>Why the precombined <paramref name="shape"/> has no geometry.</summary>
    Friend Function PrecombinedFaultOf(shape As INiShape) As PrecombinedFault
        Dim p = PrecombinedOf(shape)
        Return If(p Is Nothing, PrecombinedFault.NotRead, p.Fault)
    End Function

    ''' <summary>The first thing each save does.</summary>
    Private Sub RefusePrecombinedView()
#If DEBUG Then
        ' ParityGate precombined [pc-save] directed mutant: a NIF to look at saved as any other
        If Fo4GBufferConstants.GateMutantOn("pc-save-allowed") Then Return
#End If
        If PrecombinedView Then Throw New InvalidOperationException("This precombined mesh is open for viewing only: it cannot be saved.")
    End Sub

End Class

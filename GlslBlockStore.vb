Option Strict On
Option Explicit On
Imports System.Collections.Concurrent
Imports System.IO
Imports System.IO.Compression
Imports System.Security.Cryptography
Imports System.Text

''' <summary>ONE BLOCK OF GENERATED STAGE TEXTS (Ola SSE S1, fase GZ; user decision Q1: the generated GLSL is stored compressed; format 2,
''' user decision 2-jan-2027: groups of classes in Brotli, 50 MB of the library became 10). The format is
''' Tools\ShaderTranscription\common\glslgz.py (its writer, reader and check G0): <c>&lt;block&gt;.glsl.br</c> = one Brotli stream per group of
''' consecutive classes, the group's text being its classes' texts with their BEGIN / END lines; <c>&lt;block&gt;.glsl.idx</c> = ASCII, LF, the
''' header <c>GLSLGZ 2 &lt;block&gt; &lt;classes&gt; &lt;groups&gt; &lt;sha256 of the text&gt;</c>, one line per group (part file, offset, compressed
''' length, classes, text length) and one line per class (key, text length, sha256 of its text).
''' <para>Text(key) reads the index once and then ONLY that class's group: Seek to its offset, a stream bounded to its compressed
''' length inside BrotliStream, the class's text into a ConcurrentDictionary (thread-safe; a class is read once). The group's bytes are
''' held by a WeakReference: the classes of one group asked for together decompress it once, and the heap keeps only the texts asked for.
''' In Debug every read is checked against the index (length, sha256, its BEGIN / END lines, the block the index names): closed data,
''' checked by the gate (D-19), not in Release.</para>
''' <para>The bytes come from an opener (part or index file name -&gt; stream): the library's embedded resources (GlslBlockStore) or a
''' folder (a gate's snapshot of a block, InFolder).</para></summary>
Friend NotInheritable Class GlslBlock

    ''' <summary>The first word of an index (glslgz.MAGIC).</summary>
    Friend Const Magic As String = "GLSLGZ"
    ''' <summary>The format's version (glslgz.VERSION): an index of another version is refused.</summary>
    Friend Const FormatVersion As Integer = 2
    Friend Const PartExtension As String = ".glsl.br"
    Friend Const IndexExtension As String = ".glsl.idx"

    ''' <summary>One group of the index: where its Brotli stream is, which classes it holds (ClassCount from FirstClass) and its text's
    ''' length. Its decompressed bytes are kept while the collector allows it (GroupBytes).</summary>
    Friend NotInheritable Class IndexGroup
        Friend Part As String
        Friend Offset As Long
        Friend CompressedLength As Integer
        Friend FirstClass As Integer
        Friend ClassCount As Integer
        Friend TextLength As Integer
        Friend ReadOnly Gate As New Object()
        Friend Bytes As WeakReference(Of Byte())
    End Class

    ''' <summary>One class of the index: its group, where its text starts in the group's text and what it holds.</summary>
    Friend Structure IndexRow
        Friend Key As String
        Friend Group As Integer
        Friend TextOffset As Integer
        Friend TextLength As Integer
        Friend Sha256 As String
    End Structure

    ''' <summary>The index read: the header and the rows in order (and by key).</summary>
    Friend NotInheritable Class IndexData
        Friend Block As String
        Friend Version As Integer
        Friend TextSha256 As String
        Friend Groups As IndexGroup()
        Friend Rows As IndexRow()
        Friend ByKey As Dictionary(Of String, Integer)
    End Class

    ''' <summary>The block's name (e.g. Fo4GBufferBlocks).</summary>
    Friend ReadOnly Name As String
    Private ReadOnly _open As Func(Of String, Stream)
    Private ReadOnly _index As Lazy(Of IndexData)
    Private ReadOnly _texts As New ConcurrentDictionary(Of String, String)(StringComparer.Ordinal)

    ''' <param name="open">Opens a file of the block by name (<c>&lt;block&gt;.glsl.idx</c>, a part): a readable, seekable stream, or
    ''' Nothing when the file does not exist.</param>
    Friend Sub New(name As String, open As Func(Of String, Stream))
        Me.Name = name
        _open = open
        _index = New Lazy(Of IndexData)(AddressOf ReadIndex, Threading.LazyThreadSafetyMode.ExecutionAndPublication)
    End Sub

    ''' <summary>Block <paramref name="name"/> in a folder (<c>&lt;folder&gt;\&lt;block&gt;.glsl.idx</c> and its parts).</summary>
    Friend Shared Function InFolder(folder As String, name As String) As GlslBlock
        Return New GlslBlock(name, Function(file)
                                       Dim p = Path.Combine(folder, file)
                                       Return If(IO.File.Exists(p), New FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read), Nothing)
                                   End Function)
    End Function

    ''' <summary>The index (read once).</summary>
    Friend ReadOnly Property Index As IndexData
        Get
            Return CurrentIndex()
        End Get
    End Property

    ''' <summary>The classes' keys in the index's order.</summary>
    Friend Function Keys() As String()
        Return Array.ConvertAll(CurrentIndex().Rows, Function(r) r.Key)
    End Function

    Friend Function ContainsKey(key As String) As Boolean
        Return CurrentIndex().ByKey.ContainsKey(key)
    End Function

    ''' <summary>The text of class <paramref name="key"/> (without its BEGIN / END lines; LF line ends): its group alone is read and
    ''' decompressed.</summary>
    Friend Function Text(key As String) As String
#If DEBUG Then
        If GateMutantRead() Then Return ReadClass(key)
#End If
        Return _texts.GetOrAdd(key, AddressOf ReadClass)
    End Function

    ''' <summary>The index this read uses: the cached one (Lazy, read once).</summary>
    Private Function CurrentIndex() As IndexData
#If DEBUG Then
        If GateMutantRead() Then Return ReadIndex()
#End If
        Return _index.Value
    End Function

#If DEBUG Then
    ''' <summary>GATE: a subject mutant of this reader is on (ParityGate glsl-blockstore). What is read then - the index and the texts -
    ''' bypasses both caches: a mutated read never outlives its mutant, whatever the order of the gate's passes and whatever the caches
    ''' held before (the mutant on with empty caches, then the base pass, is green: the gate's rule [isolation]).</summary>
    Private Shared Function GateMutantRead() As Boolean
        If Fo4GBufferConstants.GateMutantOn("glsl-blockstore-cache-keeps-mutant") Then Return False   ' GATE: the bypass gone ([isolation])
        Return Fo4GBufferConstants.GateMutantOn("glsl-blockstore-offset") OrElse Fo4GBufferConstants.GateMutantOn("glsl-blockstore-other-index")
    End Function
#End If

    Private Function OpenFile(file As String) As Stream
        Dim s = _open(file)
        If s Is Nothing Then Throw New FileNotFoundException($"GLSL block {Name}: {file} missing", file)
        Return s
    End Function

    Private Function ReadIndex() As IndexData
        Dim d = ParseIndex(Name & IndexExtension)
#If DEBUG Then
        ' Closed data (D-19): the index is this block's.
        If d.Block <> Name Then Throw New InvalidDataException($"{Name}{IndexExtension}: the index names block {d.Block}")
        ' GATE (ParityGate glsl-blockstore, subject mutant), AFTER the reader's own checks: the index of another embedded block takes
        ' this one's place, so only the gate's comparison of the block the index names ([index]) can see it.
        If Fo4GBufferConstants.GateMutantOn("glsl-blockstore-other-index") Then
            d = ParseIndex(GetType(GlslBlock).Assembly.GetManifestResourceNames().
                Where(Function(r) r.EndsWith(IndexExtension, StringComparison.Ordinal) AndAlso r <> "FO4_Base_Library." & Name & IndexExtension).
                OrderBy(Function(r) r, StringComparer.Ordinal).First().Substring("FO4_Base_Library.".Length))
        End If
#End If
        Return d
    End Function

    ''' <summary>An index file read into IndexData. The format checks (final line end, magic, version, count of classes and of columns)
    ''' are closed data: Debug only (D-19); ParityGate glsl-blockstore checks every embedded index ([index], [consistency]).</summary>
    Private Function ParseIndex(indexFile As String) As IndexData
        Dim lines As String()
        Using s = OpenFile(indexFile)
            Using ms As New MemoryStream()
                s.CopyTo(ms)
                lines = Encoding.ASCII.GetString(ms.GetBuffer(), 0, CInt(ms.Length)).Split(ChrW(10))
            End Using
        End Using
        Dim inv = Globalization.CultureInfo.InvariantCulture
        Dim h = lines(0).Split(" "c)
#If DEBUG Then
        If lines.Length < 2 OrElse lines(lines.Length - 1) <> "" Then Throw New InvalidDataException($"{indexFile}: not a GLSLGZ index (no final line end)")
        If h.Length < 2 OrElse h(0) <> Magic Then Throw New InvalidDataException($"{indexFile}:1: not a GLSLGZ header")
        If h(1) <> FormatVersion.ToString(inv) Then Throw New InvalidDataException($"{indexFile}: format version {h(1)}, this reader reads {FormatVersion}")
        If h.Length <> 6 Then Throw New InvalidDataException($"{indexFile}:1: {h.Length} words in the header, the format has 6")
#End If
        Dim d As New IndexData With {.Version = Integer.Parse(h(1), inv), .Block = h(2), .TextSha256 = h(5)}
        Dim n = Integer.Parse(h(3), inv), nGroups = Integer.Parse(h(4), inv)
#If DEBUG Then
        If lines.Length - 2 <> nGroups + n Then Throw New InvalidDataException($"{indexFile}: the header counts {nGroups} groups and {n} classes, the index has {lines.Length - 2} lines")
#End If
        ReDim d.Groups(nGroups - 1)
        ReDim d.Rows(n - 1)
        d.ByKey = New Dictionary(Of String, Integer)(n, StringComparer.Ordinal)
        Dim i = 0
        For g = 0 To nGroups - 1
            Dim c = lines(1 + g).Split(ChrW(9))
#If DEBUG Then
            If c.Length <> 5 Then Throw New InvalidDataException($"{indexFile}:{g + 2}: {c.Length} columns, a group has 5")
#End If
            Dim group As New IndexGroup With {.Part = c(0), .Offset = Long.Parse(c(1), inv), .CompressedLength = Integer.Parse(c(2), inv),
                .FirstClass = i, .ClassCount = Integer.Parse(c(3), inv), .TextLength = Integer.Parse(c(4), inv)}
            d.Groups(g) = group
            Dim at = 0
            For j = 1 To group.ClassCount
                Dim r = lines(1 + nGroups + i).Split(ChrW(9))
#If DEBUG Then
                If r.Length <> 3 Then Throw New InvalidDataException($"{indexFile}:{nGroups + i + 2}: {r.Length} columns, a class has 3")
#End If
                d.Rows(i) = New IndexRow With {.Key = r(0), .Group = g, .TextOffset = at, .TextLength = Integer.Parse(r(1), inv), .Sha256 = r(2)}
                d.ByKey.Add(r(0), i)
                at += d.Rows(i).TextLength
                i += 1
            Next
#If DEBUG Then
            If at <> group.TextLength Then Throw New InvalidDataException($"{indexFile}:{g + 2}: the group's classes add up to {at} bytes, the group has {group.TextLength}")
#End If
        Next
#If DEBUG Then
        If i <> n Then Throw New InvalidDataException($"{indexFile}: the groups hold {i} classes, the header counts {n}")
#End If
        Return d
    End Function

    ''' <summary>The text of group <paramref name="g"/> decompressed: Seek to its offset, a stream bounded to its compressed length inside
    ''' BrotliStream, exactly TextLength bytes read.</summary>
    Friend Function ReadGroup(g As IndexGroup) As Byte()
        Using s = OpenFile(g.Part)
            s.Seek(g.Offset, SeekOrigin.Begin)
            Using br As New BrotliStream(New BoundedReadStream(s, g.CompressedLength), CompressionMode.Decompress)
                Dim b(g.TextLength - 1) As Byte
                br.ReadExactly(b, 0, b.Length)
#If DEBUG Then
                ' Closed data (D-19): the group holds exactly TextLength bytes.
                Dim extra(0) As Byte
                If br.Read(extra, 0, 1) <> 0 Then Throw New InvalidDataException($"{Name}: the group at {g.Part} {g.Offset} holds more than {g.TextLength} bytes")
#End If
                Return b
            End Using
        End Using
    End Function

    ''' <summary>The text of group <paramref name="g"/>: the bytes it still holds, or read. Two threads that ask for one group read it
    ''' once.</summary>
    Private Function GroupBytes(g As IndexGroup) As Byte()
        SyncLock g.Gate
            Dim b As Byte() = Nothing
            If g.Bytes IsNot Nothing AndAlso g.Bytes.TryGetTarget(b) Then Return b
            b = ReadGroup(g)
            g.Bytes = New WeakReference(Of Byte())(b)
            Return b
        End SyncLock
    End Function

    Private Function ReadClass(key As String) As String
        Dim idx = CurrentIndex()
        Dim i As Integer
        If Not idx.ByKey.TryGetValue(key, i) Then Throw New KeyNotFoundException($"GLSL block {Name}: no class {key}")
        Dim row = idx.Rows(i)
        Dim b = GroupBytes(idx.Groups(row.Group))
        Dim head = "//#### BEGIN " & key & " ####" & vbLf, tail = "//#### END " & key & " ####" & vbLf
#If DEBUG Then
        ' Closed data (D-19): the text is the class the index says (its sha256 and its BEGIN / END lines).
        If Convert.ToHexString(SHA256.HashData(b.AsSpan(row.TextOffset, row.TextLength))).ToLowerInvariant() <> row.Sha256 Then
            Throw New InvalidDataException($"{Name}: class {key}: the sha256 of the text read differs from the index")
        End If
        Dim all = Encoding.ASCII.GetString(b, row.TextOffset, row.TextLength)
        If Not all.StartsWith(head, StringComparison.Ordinal) OrElse Not all.EndsWith(tail, StringComparison.Ordinal) Then
            Throw New InvalidDataException($"{Name}: class {key}: the text read is not that class (its BEGIN / END lines)")
        End If
        ' GATE (ParityGate glsl-blockstore, subject mutant), AFTER the reader's own checks: the text returned is the class after the
        ' one asked for (an offset run on to the next class), so only the gate's comparison with the whole text ([text]) can see it.
        If Fo4GBufferConstants.GateMutantOn("glsl-blockstore-offset") AndAlso i + 1 < idx.Rows.Length Then
            Dim nx = idx.Rows(i + 1)
            Dim nb = GroupBytes(idx.Groups(nx.Group))
            Dim nh = "//#### BEGIN " & nx.Key & " ####" & vbLf, nt = "//#### END " & nx.Key & " ####" & vbLf
            Return Encoding.ASCII.GetString(nb, nx.TextOffset + nh.Length, nx.TextLength - nh.Length - nt.Length)
        End If
#End If
        Return Encoding.ASCII.GetString(b, row.TextOffset + head.Length, row.TextLength - head.Length - tail.Length)
    End Function

    ''' <summary>A read-only view of the next <c>length</c> bytes of a stream (the group BrotliStream decompresses): reads stop at its
    ''' end, so the decompressor never sees the next group.</summary>
    Private NotInheritable Class BoundedReadStream
        Inherits Stream
        Private ReadOnly _inner As Stream
        Private _left As Long

        Friend Sub New(inner As Stream, length As Long)
            _inner = inner
            _left = length
        End Sub

        Public Overrides Function Read(buffer() As Byte, offset As Integer, count As Integer) As Integer
            If _left <= 0 Then Return 0
            Dim n = _inner.Read(buffer, offset, CInt(Math.Min(count, _left)))
            _left -= n
            Return n
        End Function

        Public Overrides ReadOnly Property CanRead As Boolean
            Get
                Return True
            End Get
        End Property
        Public Overrides ReadOnly Property CanSeek As Boolean
            Get
                Return False
            End Get
        End Property
        Public Overrides ReadOnly Property CanWrite As Boolean
            Get
                Return False
            End Get
        End Property
        Public Overrides ReadOnly Property Length As Long
            Get
                Throw New NotSupportedException()
            End Get
        End Property
        Public Overrides Property Position As Long
            Get
                Throw New NotSupportedException()
            End Get
            Set(value As Long)
                Throw New NotSupportedException()
            End Set
        End Property
        Public Overrides Sub Flush()
        End Sub
        Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
            Throw New NotSupportedException()
        End Function
        Public Overrides Sub SetLength(value As Long)
            Throw New NotSupportedException()
        End Sub
        Public Overrides Sub Write(buffer() As Byte, offset As Integer, count As Integer)
            Throw New NotSupportedException()
        End Sub
    End Class
End Class

''' <summary>THE STORE OF THE LIBRARY'S GENERATED BLOCKS (fase GZ): one GlslBlock per block over the embedded resources
''' <c>FO4_Base_Library.&lt;block&gt;.glsl.idx</c> / <c>.glsl.br</c> (FO4_Base_Library.vbproj embeds every *.glsl.br / *.glsl.idx under
''' that name). The one reader of the generated stage texts: each transcribed module (Fo4GBufferSource, Fo4EffectSource,
''' Fo4LightingSource, Fo4UtilitySource, Fo4DFLightSource, Fo4DFCompositeSource, Fo4ImageSpaceSource) holds its Block from here. A
''' class of Shared members, not a Module: a Module's members are visible unqualified in the whole namespace, and Text would hide
''' System.Text.</summary>
Friend NotInheritable Class GlslBlockStore

    Private Sub New()
    End Sub

    Private Shared ReadOnly _blocks As New ConcurrentDictionary(Of String, GlslBlock)(StringComparer.Ordinal)

    ''' <summary>The embedded resource <paramref name="file"/> of the library (Nothing when it is not there).</summary>
    Friend Shared Function OpenResource(file As String) As Stream
        Return GetType(GlslBlock).Assembly.GetManifestResourceStream("FO4_Base_Library." & file)
    End Function

    ''' <summary>Embedded block <paramref name="name"/> (one instance per block: its index and its texts are read once).</summary>
    Friend Shared Function Embedded(name As String) As GlslBlock
        Return _blocks.GetOrAdd(name, Function(n) New GlslBlock(n, AddressOf OpenResource))
    End Function

    ''' <summary>The text of class <paramref name="key"/> of embedded block <paramref name="block"/>.</summary>
    Friend Shared Function Text(block As String, key As String) As String
        Return Embedded(block).Text(key)
    End Function
End Class

''' <summary>A stage text of a closed list (the Fn / CpuFn / InDefines of the transcribed modules' tables): a class of a GlslBlock read
''' when it is asked for (lazy: building the tables reads no text), or a literal text (a gate's mutant of a table entry, WithFn). The
''' value of a default entry (Nothing) is Nothing, of a declared gap (key "") the empty text: the values the tuples' fields had.</summary>
Friend Structure GlslText
    Private ReadOnly _block As GlslBlock
    Private ReadOnly _key As String
    Private ReadOnly _literal As String

    Private Sub New(block As GlslBlock, key As String, literal As String)
        _block = block
        _key = key
        _literal = literal
    End Sub

    ''' <summary>Class <paramref name="key"/> of <paramref name="block"/> ("" = a declared gap: the empty text, nothing read).</summary>
    Friend Shared Function OfClass(block As GlslBlock, key As String) As GlslText
        Return New GlslText(block, key, Nothing)
    End Function

    ''' <summary>A literal text (GATE: a mutated entry).</summary>
    Friend Shared Function OfLiteral(text As String) As GlslText
        Return New GlslText(Nothing, Nothing, text)
    End Function

    ''' <summary>The class's key (Nothing for a literal or a default entry).</summary>
    Friend ReadOnly Property Key As String
        Get
            Return _key
        End Get
    End Property

    Friend ReadOnly Property Value As String
        Get
            If _literal IsNot Nothing Then Return _literal
            If _key Is Nothing Then Return Nothing
            If _key.Length = 0 Then Return ""
#If DEBUG Then
            ' GATE (ParityGate glsl-blockstore, subject mutant): an entry's text is another class's (the block's first class).
            If Fo4GBufferConstants.GateMutantOn("glsl-blockstore-fn-other") Then
                Dim k = _block.Keys()
                Return _block.Text(If(k(0) = _key, k(1), k(0)))
            End If
#End If
            Return _block.Text(_key)
        End Get
    End Property
End Structure

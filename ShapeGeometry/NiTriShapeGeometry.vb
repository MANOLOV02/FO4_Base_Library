Imports NiflySharp
Imports NiflySharp.Blocks
Imports NiflySharp.Helpers
Imports NiflySharp.Structs
Imports SysHalf = System.Half
Imports SysNumerics = System.Numerics

''' <summary>Adaptador IShapeGeometry para la familia NiTriBasedGeom (NiTriShape, BSLODTriShape, NiTriStrips).
''' Los tres resuelven la geometria por DataRef y skinnean con NiSkinInstance/BSDismemberSkinInstance +
''' NiSkinData + NiSkinPartition en vez de BSVertexData inline.
''' <para>Tangente y bitangente: aplica el MISMO swap que BSTriShape (tangente del renderer = bitangente del
''' NIF y viceversa), uniforme para toda la familia, asi el TBN queda consistente entre adaptadores.</para>
''' <para>Triangulos vs strips: NiTriShapeData guarda lista de triangulos; NiTriStripsData guarda strips.
''' GetTriangles convierte los strips para que el caller siempre vea una lista uniforme. SetTriangles escribe
''' lista para NiTriShapeData y "strips degenerados" (uno de 3 puntos por triangulo) para NiTriStripsData: es
''' la codificacion mas simple que sobrevive el round-trip byte a byte. Si el NIF original venia optimizado
''' para batching de GPU, esa informacion se pierde - aceptable para el caso de uso de editar y guardar.</para>
''' <para>Skinning: se prefiere la NiSkinPartition (layout por vertice, GPU-friendly), mapeando los indices
''' locales de cada particion a indices globales de vertice y a la paleta de huesos de la shape; si no hay
''' particion (mallas legacy o sin construir) se cae a NiSkinData.BoneList, juntando hasta 4 influencias por
''' vertice ordenadas por peso. La salida es el mismo formato plano de 4 slots que emite el adaptador de
''' BSTriShape, asi que la matematica de SkinningHelper no ramifica por adaptador.</para>
''' <para>Escritura: los setters mutan el bloque NiTriBasedGeomData. La particion de skin NO se toca aca - el
''' caller tiene que llamar a UpdateSkinPartitions tras un cambio estructural, mismo contrato que BSTriShape.
''' Los tamanos LOD0/1/2 de BSLODTriShape se preservan verbatim y no se regeneran si cambia la cantidad de
''' triangulos (redistribuir LODs necesitaria una heuristica).</para></summary>
Public Class NiTriShapeGeometry
    Implements IShapeGeometry

    Private ReadOnly _shape As INiShape
    Private ReadOnly _nif As Nifcontent_Class_Manolo

    ' Runtime synthetic skin override (see IRuntimeSkinOverride). When set, IsSkinned and
    ' GetSkinning return this data instead of reading from _shape's NIF block. Used for
    ' unskinned shapes that need to be anchored to a bone at render time without mutating
    ' the NIF on disk.
    Private _syntheticSkinning As ShapeSkinningData? = Nothing

    Public Sub New(shape As INiShape, nif As Nifcontent_Class_Manolo)
        ArgumentNullException.ThrowIfNull(shape)
        ArgumentNullException.ThrowIfNull(nif)
        If TypeOf shape IsNot NiTriShape AndAlso TypeOf shape IsNot BSLODTriShape AndAlso TypeOf shape IsNot NiTriStrips Then
            Throw New ArgumentException(
                $"NiTriShapeGeometry only wraps NiTriShape / BSLODTriShape / NiTriStrips (got {shape.GetType().Name})",
                NameOf(shape))
        End If
        _shape = shape
        _nif = nif
    End Sub

    ''' <summary>
    ''' Resolves the geometry data block via DataRef.  Returns either a NiTriShapeData (for
    ''' NiTriShape / BSLODTriShape) or a NiTriStripsData (for NiTriStrips) — both inherit
    ''' NiTriBasedGeomData so the read code paths share the base.  Returns Nothing if the
    ''' DataRef is empty/invalid.
    ''' </summary>
    Private Function GetData() As NiTriBasedGeomData
        If _shape.DataRef Is Nothing OrElse _shape.DataRef.Index = -1 Then Return Nothing
        If _shape.DataRef.Index >= _nif.Blocks.Count Then Return Nothing
        Return TryCast(_nif.Blocks(CInt(_shape.DataRef.Index)), NiTriBasedGeomData)
    End Function

    ' ─────────────── Identity ───────────────
    Public ReadOnly Property BackingShape As INiShape Implements IShapeGeometry.BackingShape
        Get
            Return _shape
        End Get
    End Property

    Public ReadOnly Property Name As String Implements IShapeGeometry.Name
        Get
            Return If(_shape?.Name?.String, "")
        End Get
    End Property

    Public ReadOnly Property Version As NiVersion Implements IShapeGeometry.Version
        Get
            Return _nif.Header.Version
        End Get
    End Property

    ' ─────────────── Counts and presence ───────────────
    Public ReadOnly Property VertexCount As Integer Implements IShapeGeometry.VertexCount
        Get
            Dim d = GetData()
            Return If(d Is Nothing, 0, CInt(d.NumVertices))
        End Get
    End Property

    Public ReadOnly Property TriangleCount As Integer Implements IShapeGeometry.TriangleCount
        Get
            Dim d = GetData()
            Return If(d Is Nothing, 0, d.NumTriangles)
        End Get
    End Property

    Public ReadOnly Property MaxTriangleCount As Integer Implements IShapeGeometry.MaxTriangleCount
        Get
            Return UShort.MaxValue
        End Get
    End Property

    Public ReadOnly Property HasNormals As Boolean Implements IShapeGeometry.HasNormals
        Get
            Dim d = GetData()
            Return d IsNot Nothing AndAlso d.HasNormals
        End Get
    End Property

    Public ReadOnly Property HasTangents As Boolean Implements IShapeGeometry.HasTangents
        Get
            Dim d = GetData()
            Return d IsNot Nothing AndAlso d.HasTangents
        End Get
    End Property

    Public ReadOnly Property HasUVs As Boolean Implements IShapeGeometry.HasUVs
        Get
            Dim d = GetData()
            Return d IsNot Nothing AndAlso d.HasUVs
        End Get
    End Property

    Public ReadOnly Property HasVertexColors As Boolean Implements IShapeGeometry.HasVertexColors
        Get
            Dim d = GetData()
            Return d IsNot Nothing AndAlso d.HasVertexColors
        End Get
    End Property

    ''' <summary>V-2b (f1\informe.md 5): Skyrim SE packs an eye float per vertex for a v83 geometry it converts (EngineConvertsToBSTriShape)
    ''' WITH a skin - the eye pointer is set only in the skinned converter SkyrimSE.exe 0x14101AB30 (0x14101ADFE..E17; the unskinned branches
    ''' pass 0: 0x14101B3B0, 0x14101B4BB, 0x14101B542) - and only when its NiTriShapeData's Additional Data is a NiAdditionalGeometryData whose
    ''' first block was read (0x140F1C2C0 returns its buffer [+0x28], null without one). The block buffer must hold the 4 * nVerts bytes the
    ''' packer reads (0x141016801..80D); a shorter one (0 corpus shapes, f1\out\v2b.txt) is read past its end by the engine: not
    ''' representable, reported as no eye data.</summary>
    Public ReadOnly Property HasEyeData As Boolean Implements IShapeGeometry.HasEyeData
        Get
            Return EngineEyeBuffer() IsNot Nothing
        End Get
    End Property

    Public ReadOnly Property IsSkinned As Boolean Implements IShapeGeometry.IsSkinned
        Get
            ' Synthetic runtime override: see BSTriShapeGeometry.IsSkinned doc.
            Return _syntheticSkinning.HasValue OrElse _shape.IsSkinned
        End Get
    End Property

    Public ReadOnly Property HasSyntheticSkinning As Boolean Implements IShapeGeometry.HasSyntheticSkinning
        Get
            Return _syntheticSkinning.HasValue
        End Get
    End Property

    Public Sub SetSyntheticSkinning(data As ShapeSkinningData) Implements IShapeGeometry.SetSyntheticSkinning
        If data.VertexCount <> VertexCount Then
            Throw New ArgumentException($"SetSyntheticSkinning vertex count mismatch: shape has {VertexCount}, data has {data.VertexCount}")
        End If
        _syntheticSkinning = data
    End Sub

    ''' <summary>No: <c>NiTriShapeData.Normals</c> son <c>Vector3</c> float. Ver la nota de la
    ''' interfaz.</summary>
    Public ReadOnly Property NormalsAreByteQuantized As Boolean Implements IShapeGeometry.NormalsAreByteQuantized
        Get
            Return False
        End Get
    End Property

    ''' <summary>No: <c>NiTriShapeData</c> guarda las UV como <c>TexCoord</c> float.</summary>
    Public ReadOnly Property UvsAreHalfPrecision As Boolean Implements IShapeGeometry.UvsAreHalfPrecision
        Get
            Return False
        End Get
    End Property

    ''' <summary>Indices de LOCKEDNORM; Nothing si la shape no trae ese extra data.</summary>
    Public Function GetLockedNormalIndices() As HashSet(Of Integer) Implements IShapeGeometry.GetLockedNormalIndices
        Dim lista = _shape?.ExtraDataList
        If lista Is Nothing OrElse lista.References Is Nothing Then Return Nothing
        Dim res As HashSet(Of Integer) = Nothing
        For Each ref In lista.References
            If ref.Index < 0 OrElse ref.Index >= _nif.Blocks.Count Then Continue For
            Dim ints = TryCast(_nif.Blocks(CInt(ref.Index)), NiIntegersExtraData)
            If ints Is Nothing OrElse ints.Data Is Nothing Then Continue For
            If Not String.Equals(ints.Name?.String, "LOCKEDNORM", StringComparison.Ordinal) Then Continue For
            If res Is Nothing Then res = New HashSet(Of Integer)()
            For Each v In ints.Data
                res.Add(CInt(v))
            Next
        Next
        Return res
    End Function

    ''' <summary>Ver <see cref="IShapeGeometry.RemapLockedNormalIndices"/> para la ley y la medición.</summary>
    Public Sub RemapLockedNormalIndices(oldToNew As Integer()) Implements IShapeGeometry.RemapLockedNormalIndices
        If oldToNew Is Nothing Then Exit Sub
        Dim lista = _shape?.ExtraDataList
        If lista Is Nothing OrElse lista.References Is Nothing Then Exit Sub
        For Each ref In lista.References
            If ref.Index < 0 OrElse ref.Index >= _nif.Blocks.Count Then Continue For
            Dim ints = TryCast(_nif.Blocks(CInt(ref.Index)), NiIntegersExtraData)
            If ints Is Nothing OrElse ints.Data Is Nothing Then Continue For
            If Not String.Equals(ints.Name?.String, "LOCKEDNORM", StringComparison.Ordinal) Then Continue For
            Dim nuevos As New List(Of UInteger)(ints.Data.Count)
            For Each v In ints.Data
                Dim viejo As Long = CLng(v)
                ' Ver el guard de rango en BSTriShapeGeometry: mismo motivo.
                If viejo < 0 OrElse viejo >= oldToNew.Length Then Continue For
                Dim nuevo As Integer = oldToNew(CInt(viejo))
                If nuevo >= 0 Then nuevos.Add(CUInt(nuevo))
            Next
            ints.Data = nuevos
        Next
    End Sub


    Public ReadOnly Property Bounds As BoundingSphere Implements IShapeGeometry.Bounds
        Get
            Dim d = GetData()
            If d Is Nothing Then Return New BoundingSphere(SysNumerics.Vector3.Zero, 0)
            Return d.Bounds
        End Get
    End Property

    ' ─────────────── Read ───────────────
    ''' <summary>How many positions the data block holds (what GetVertexPositions would copy), without the copy: EngineVertexPacker.V83BindDesc.</summary>
    Friend ReadOnly Property PositionCount As Integer
        Get
            Dim d = GetData()
            Return If(d?.Vertices Is Nothing, 0, d.Vertices.Count)
        End Get
    End Property

    Public Function GetVertexPositions() As List(Of SysNumerics.Vector3) Implements IShapeGeometry.GetVertexPositions
        Dim d = GetData()
        If d Is Nothing OrElse d.Vertices Is Nothing Then Return New List(Of SysNumerics.Vector3)()
        Return d.Vertices.ToList()
    End Function

    Public Function GetNormals() As List(Of SysNumerics.Vector3) Implements IShapeGeometry.GetNormals
        Dim d = GetData()
        If d Is Nothing OrElse Not d.HasNormals OrElse d.Normals Is Nothing Then
            Return New List(Of SysNumerics.Vector3)()
        End If
        Return d.Normals.ToList()
    End Function

    ''' <summary>
    ''' Renderer-convention tangent.  Comes from NIF Bitangents (INVERTIDAS swap) — same
    ''' convention enforced for BSTriShape.
    ''' </summary>
    Public Function GetTangents() As List(Of SysNumerics.Vector3) Implements IShapeGeometry.GetTangents
        Dim d = GetData()
        If d Is Nothing OrElse Not d.HasTangents OrElse d.Bitangents Is Nothing Then
            Return New List(Of SysNumerics.Vector3)()
        End If
        Return d.Bitangents.ToList()
    End Function

    ''' <summary>
    ''' Renderer-convention bitangent.  Comes from NIF Tangents (INVERTIDAS swap) — same
    ''' convention enforced for BSTriShape.
    ''' </summary>
    Public Function GetBitangents() As List(Of SysNumerics.Vector3) Implements IShapeGeometry.GetBitangents
        Dim d = GetData()
        If d Is Nothing OrElse Not d.HasTangents OrElse d.Tangents Is Nothing Then
            Return New List(Of SysNumerics.Vector3)()
        End If
        Return d.Tangents.ToList()
    End Function

    Public Function GetUVs() As List(Of TexCoord) Implements IShapeGeometry.GetUVs
        Dim d = GetData()
        If d Is Nothing OrElse Not d.HasUVs OrElse d.UVSets Is Nothing Then
            Return New List(Of TexCoord)()
        End If
        Return d.UVSets.ToList()
    End Function

    Public Function GetVertexColors() As List(Of Color4) Implements IShapeGeometry.GetVertexColors
        Dim d = GetData()
        If d Is Nothing OrElse Not d.HasVertexColors OrElse d.VertexColors Is Nothing Then
            Return New List(Of Color4)()
        End If
        Return d.VertexColors.ToList()
    End Function

    Public Function HasVertexAlphaAbove(limit As Single) As Boolean Implements IShapeGeometry.HasVertexAlphaAbove
        Dim d = GetData()
        If d Is Nothing OrElse Not d.HasVertexColors OrElse d.VertexColors Is Nothing Then Return False
        For i = 0 To d.VertexColors.Count - 1
            If d.VertexColors(i).A * 255.0F > limit Then Return True
        Next
        Return False
    End Function

    ''' <summary>V-2b: the eye float of vertex v = the dword at 4 v of the first block's buffer (HasEyeData).</summary>
    Public Function GetEyeData() As List(Of Single) Implements IShapeGeometry.GetEyeData
        Dim buf = EngineEyeBuffer()
        Dim r As New List(Of Single)
        If buf Is Nothing Then Return r
        For v = 0 To VertexCount - 1 : r.Add(BitConverter.ToSingle(buf, 4 * v)) : Next
        Return r
    End Function

    ''' <summary>Does Skyrim SE convert this geometry into a BSTriShape when it loads the NIF (P3, re_vertices.md 3)? The law of the converter
    ''' 0x14101B070, one owner since Ola SSE S6 3.5b: SseLoaderLaw.Converts (the loader's window 72..100, the class its slot 15 takes, a
    ''' NiTriShapeData - or, audit r2 au-13, a NiTriStripsData with skin, whose triangles are its partitions', or with no triangle). Its
    ''' readers here and the packer of v83 shapes (EngineVertexPacker, PackV83) keep this signature.</summary>
    Friend Function EngineConvertsToBSTriShape() As Boolean
        Return SseLoaderLaw.Converts(TryCast(_shape, NiObject), _nif)
    End Function

    ''' <summary>The NiAdditionalGeometryData's first block buffer in the engine's reading order (LoadBinary SkyrimSE.exe 0x140F1B910: Num
    ''' Vertices u16, Num Block Infos u32, 25 bytes per info - the channel offset read and dropped, 0x140F1BAF0..B0C -, Num Blocks u32; with
    ''' blocks, one Has Data byte (0x140F1BC0D) and ONE block through 0x140F1CBA0: Block Size, Num Sub-blocks, their offsets, then per
    ''' sub-block Num Data, Data Sizes and nVerts * sum(sizes) bytes at its offset). NiflySharp parses the block by nif.xml (one Num Data
    ''' and Num Data * Block Size bytes of data, NiAGDDataBlock), which is not the engine's order: the block is written back to its bytes
    ''' by NiflySharp's own reversible stream (the bytes it read) and read here in the engine's order. Nothing when HasEyeData's conditions
    ''' do not hold.</summary>
    Private Function EngineEyeBuffer() As Byte()
        If Not EngineConvertsToBSTriShape() OrElse Not _shape.IsSkinned Then Return Nothing
        Dim d = GetData()
        If d Is Nothing OrElse Not d.HasAdditionalData Then Return Nothing
        Dim ix = CInt(d.AdditionalDataRef.Index)
        If ix < 0 OrElse ix >= _nif.Blocks.Count Then Return Nothing
        If _nif.Header.GetBlockTypeNameById(ix) <> "NiAdditionalGeometryData" Then Return Nothing
        Dim blk = TryCast(_nif.Blocks(ix), NiflySharp.INiStreamable)
        If blk Is Nothing Then Return Nothing
        Dim raw As Byte()
        Using ms As New IO.MemoryStream()
            blk.Sync(New NiflySharp.Stream.NiStreamReversible(New NiflySharp.Stream.NiStreamWriter(ms, _nif)))
            raw = ms.ToArray()
        End Using
        Dim o = 0
        Dim nv = BitConverter.ToUInt16(raw, o) : o += 2
        Dim nInfo = BitConverter.ToUInt32(raw, o) : o += 4
        o += 25 * CInt(nInfo)
        Dim nBlocks = BitConverter.ToUInt32(raw, o) : o += 4
        If nBlocks = 0UI Then Return Nothing
        Dim has = raw(o) : o += 1
        If has = 0 Then Return Nothing
        Dim size = BitConverter.ToUInt32(raw, o), nSub = BitConverter.ToUInt32(raw, o + 4) : o += 8
        Dim subOff(CInt(nSub) - 1) As UInteger
        For i = 0 To CInt(nSub) - 1 : subOff(i) = BitConverter.ToUInt32(raw, o) : o += 4 : Next
        Dim buf(CInt(size) - 1) As Byte
        For i = 0 To CInt(nSub) - 1
            Dim nd = BitConverter.ToUInt32(raw, o) : o += 4
            Dim sum As Long = 0
            For j = 0 To CInt(nd) - 1 : sum += BitConverter.ToUInt32(raw, o) : o += 4 : Next
            Dim n = CInt(nv * sum)
            Array.Copy(raw, o, buf, CInt(subOff(i)), n) : o += n
        Next
        If buf.Length < 4 * VertexCount Then Return Nothing
        Return buf
    End Function

    ''' <summary>P3 skin (SkyrimSE.exe 0x14101AB30): the weights (float x 4 per vertex) and bone indices (byte x 4) the converter builds,
    ''' both zeroed first (0x14101AC71 / 0x14101AC7E). Per partition in order and per local vertex li of it (vg = VertexMap[li],
    ''' 0x14101ACD2): weights[vg] = the 16 bytes at li * 16 of the partition's weights (0x14101ACEB..CEF, NOT normalised); index k =
    ''' the low byte of the partition's Bones[BoneIndices[li * 4 + k]] (0x14101ACFB..D5E); a vertex in two partitions keeps the last
    ''' one's. False (not representable: the engine reads or writes outside the arrays) when a partition uses strips (the NIF does not
    ''' load: 0x140EE639E), has no vertex map, weights or bone indices, or one of those reads falls outside its array (a partition with
    ''' other than 4 weights per vertex: 0 in the corpus, s1_re.md 12.5).</summary>
    Friend Function EngineV83Skin(ByRef weights As Single(), ByRef indices As Byte()) As Boolean
        Dim part = ResolvePartition(ResolveSkinInstance())
        If part?.Partitions Is Nothing Then Return False
        Dim n = VertexCount
        weights = New Single(n * 4 - 1) {} : indices = New Byte(n * 4 - 1) {}
        For Each p In part.Partitions
            If p.NumStrips <> 0 OrElse p.VertexMap Is Nothing OrElse p.VertexWeights Is Nothing OrElse p.BoneIndices Is Nothing OrElse p.Bones Is Nothing Then Return False
            For li = 0 To p.VertexMap.Count - 1
                Dim vg = CInt(p.VertexMap(li))
                If vg >= n OrElse li * 4 + 3 >= p.VertexWeights.Count OrElse li * 4 + 3 >= p.BoneIndices.Count Then Return False
                For k = 0 To 3
                    weights(vg * 4 + k) = p.VertexWeights(li * 4 + k)
                    Dim b = CInt(p.BoneIndices(li * 4 + k))
                    If b >= p.Bones.Count Then Return False
                    indices(vg * 4 + k) = CByte(p.Bones(b) And &HFFUS)
                Next
            Next
        Next
        Return True
    End Function

    ''' <summary>D4 (ola SSE S1 F2.4): the skin the engine DRAWS a converted v83 shape with - P3's (EngineV83Skin) as its packer writes it
    ''' into the vertex buffer the VS reads: each weight through the packer's float-to-half B (EngineVertexPacker.EngineHalfB,
    ''' SkyrimSE.exe 0x14101BD20, called from 0x141015CA0 for the weights), the indices as written (the low byte of the partition's bone).
    ''' 4 slots per vertex (16 bytes of weights, 0x14101ACEB..CEF). False when the converter does not take the shape
    ''' (EngineConvertsToBSTriShape), it has no skin, or its partitions cannot be read the converter's way (EngineV83Skin).</summary>
    Friend Function EngineDrawSkinning(ByRef skin As ShapeSkinningData) As Boolean
        If Not EngineConvertsToBSTriShape() OrElse Not _shape.IsSkinned Then Return False
        Dim w As Single() = Nothing, idx As Byte() = Nothing
        If Not EngineV83Skin(w, idx) Then Return False
        Dim h(w.Length - 1) As SysHalf
        For k = 0 To w.Length - 1 : h(k) = BitConverter.UInt16BitsToHalf(EngineVertexPacker.EngineHalfB(w(k))) : Next
        skin = New ShapeSkinningData With {.BoneIndices = idx, .BoneWeights = h, .WeightsPerVertex = 4, .VertexCount = VertexCount}
        Return True
    End Function

    ''' <summary>S-83A, the engine's index list (u16) of a converted geometry: with a skin, each partition's triangle list remapped in place
    ''' through its VertexMap (0x140F075A0: tri[i] = map[tri[i]], 3 * NumTriangles entries) and one TriShape per partition, in partition order
    ''' (0x14101AFF0..03D); without one, the data triangles in their order (0x141017BB0 -&gt; 0x14100B770 with the 0x140F17860 list). Nothing
    ''' when the converter does not take the shape or a partition cannot be read (see EngineV83Skin).</summary>
    Friend Function EngineV83Indices() As UShort()
        If Not EngineConvertsToBSTriShape() Then Return Nothing
        ' audit r2 au-13 (2): a converted NiTriStripsData without skin has no triangle (SseLoaderLaw: only T = 0 is Converted) - every branch
        ' copies 3T = 0 entries, whatever its strips hold
        If Not _shape.IsSkinned AndAlso TypeOf GetData() Is NiTriStripsData Then Return Array.Empty(Of UShort)()
        If Not _shape.IsSkinned Then
            Dim r As New List(Of UShort)
            For Each t In GetTriangles() : r.Add(t.V1) : r.Add(t.V2) : r.Add(t.V3) : Next
            Return r.ToArray()
        End If
        Dim parts = EnginePartitions()
        If parts Is Nothing Then Return Nothing
        Return PartitionIndices(parts)
    End Function

    ''' <summary>The partitions of the skin as the S-83A law reads them; Nothing with strips (the NIF does not load, 0x140EE639E) or without
    ''' a vertex map or triangles.</summary>
    Private Function EnginePartitions() As List(Of (Map As IList(Of UShort), Tris As IList(Of Triangle)))
        Dim part = ResolvePartition(ResolveSkinInstance())
        If part?.Partitions Is Nothing OrElse part.Partitions.Count = 0 Then Return Nothing
        Dim parts As New List(Of (Map As IList(Of UShort), Tris As IList(Of Triangle)))
        For Each p In part.Partitions
            If p.NumStrips <> 0 OrElse p.VertexMap Is Nothing OrElse p.Triangles Is Nothing Then Return Nothing
            parts.Add((p.VertexMap, p.Triangles))
        Next
        Return parts
    End Function

    ''' <summary>S-83A, pure: the partitions' triangles through their vertex maps, in partition order (0x140F075A0 + 0x14101AFF0..03D);
    ''' Nothing when a local index falls outside its map.</summary>
    Friend Shared Function PartitionIndices(parts As IList(Of (Map As IList(Of UShort), Tris As IList(Of Triangle)))) As UShort()
        Dim r As New List(Of UShort)
        For Each p In parts
            For Each t In p.Tris
                If t.V1 >= p.Map.Count OrElse t.V2 >= p.Map.Count OrElse t.V3 >= p.Map.Count Then Return Nothing
                r.Add(p.Map(t.V1)) : r.Add(p.Map(t.V2)) : r.Add(p.Map(t.V3))
            Next
        Next
        Return r.ToArray()
    End Function

    ''' <summary>S-83A (D-L5) for the app's draw: Skyrim SE draws a converted geometry with a skin partition by partition (0x141560519 -&gt;
    ''' 0x140F08460 -&gt; 0x140F084C0 -&gt; 0x14100BCD0) with the index list EngineV83Indices gives. Expressed over the DATA triangles, so the
    ''' edit API (GetTriangles, zap and occlusion masks) keeps its order: the data triangle each engine triangle is (Order) and the
    ''' rotation that turns it into the engine's corners (<paramref name="rotation"/>: corner c of the engine triangle = data corner
    ''' (rotation + c) mod 3). Nothing (data order) when the law does not apply or the partitions are not the data's triangle set (an
    ''' edit with stale partitions; declared).</summary>
    Public Function GetEngineDrawTriangleOrder(ByRef rotation As Byte()) As Integer() Implements IShapeGeometry.GetEngineDrawTriangleOrder
        rotation = Nothing
        If Not EngineConvertsToBSTriShape() OrElse Not _shape.IsSkinned Then Return Nothing
        Dim parts = EnginePartitions()
        If parts Is Nothing Then Return Nothing
        Return EngineTriangleOrder(GetTriangles(), parts, rotation)
    End Function

    ''' <summary>S-83A, pure (gate draw-order-law): each engine triangle (PartitionIndices) as the data triangle it is - matched ORIENTED (a
    ''' cyclic rotation, the same winding; the corpus has the same oriented multiset in 265 of 265) - and the rotation that gives the
    ''' engine's first corner. Nothing when an engine triangle has no unused data triangle or the counts differ.</summary>
    Friend Shared Function EngineTriangleOrder(dataTris As IList(Of Triangle), parts As IList(Of (Map As IList(Of UShort), Tris As IList(Of Triangle))),
                                               ByRef rotation As Byte()) As Integer()
        rotation = Nothing
        Dim eng = PartitionIndices(parts)
        If eng Is Nothing Then Return Nothing
        Dim key = Function(a As Integer, b As Integer, c As Integer) As (Integer, Integer, Integer)
                      If a <= b AndAlso a <= c Then Return (a, b, c)
                      If b <= a AndAlso b <= c Then Return (b, c, a)
                      Return (c, a, b)
                  End Function
        Dim pool As New Dictionary(Of (Integer, Integer, Integer), Queue(Of Integer))
        For i = 0 To dataTris.Count - 1
            Dim t = dataTris(i)
            Dim k = key(t.V1, t.V2, t.V3)
            Dim q As Queue(Of Integer) = Nothing
            If Not pool.TryGetValue(k, q) Then q = New Queue(Of Integer) : pool(k) = q
            q.Enqueue(i)
        Next
        Dim order As New List(Of Integer)(dataTris.Count)
        Dim rot As New List(Of Byte)(dataTris.Count)
        For e = 0 To eng.Length \ 3 - 1
            Dim a = CInt(eng(3 * e)), b = CInt(eng(3 * e + 1)), c = CInt(eng(3 * e + 2))
            Dim q As Queue(Of Integer) = Nothing
            If Not pool.TryGetValue(key(a, b, c), q) OrElse q.Count = 0 Then Return Nothing
            Dim d = q.Dequeue()
            Dim dt = dataTris(d)
            Dim dv = {CInt(dt.V1), CInt(dt.V2), CInt(dt.V3)}
            Dim r As Byte = 0
            While Not (dv(r) = a AndAlso dv((r + 1) Mod 3) = b AndAlso dv((r + 2) Mod 3) = c)
                r = CByte(r + 1)
            End While
            order.Add(d) : rot.Add(r)
        Next
        If order.Count <> dataTris.Count Then Return Nothing
        rotation = rot.ToArray()
        Return order.ToArray()
    End Function

    Public Function GetTriangles() As List(Of Triangle) Implements IShapeGeometry.GetTriangles
        Dim d = GetData()
        If d Is Nothing Then Return New List(Of Triangle)()

        ' NiTriShapeData / BSLODTriShape data: triangle list lives on the data block directly.
        Dim triData = TryCast(d, NiTriShapeData)
        If triData IsNot Nothing Then
            If triData.Triangles Is Nothing Then Return New List(Of Triangle)()
            Return triData.Triangles.ToList()
        End If

        ' NiTriStripsData: strips → triangle list via NiflySharp's helper.  Strip data lives
        ' in protected fields (_points / _stripLengths) — read via reflection (same pattern
        ' as NifContent_Class.GetTriParts on NiSkinPartition).
        Dim stripData = TryCast(d, NiTriStripsData)
        If stripData IsNot Nothing Then
            Dim strips = ReadStrips(stripData)
            If strips Is Nothing OrElse strips.Count = 0 Then Return New List(Of Triangle)()
            Return IndicesHelper.GenerateTrianglesFromStrips(strips)
        End If

        Return New List(Of Triangle)()
    End Function

    Public Function GetSkinning() As ShapeSkinningData Implements IShapeGeometry.GetSkinning
        ' Synthetic runtime override: caller injected per-vertex skin data without mutating
        ' the NIF. Return that verbatim.
        If _syntheticSkinning.HasValue Then Return _syntheticSkinning.Value
        If Not _shape.IsSkinned Then Return ShapeSkinningData.Empty

        Dim skinInst = ResolveSkinInstance()
        If skinInst Is Nothing Then Return ShapeSkinningData.Empty

        Dim n As Integer = VertexCount
        If n = 0 Then Return ShapeSkinningData.Empty

        Const wpv As Integer = 4
        Dim outIdx(n * wpv - 1) As Byte
        Dim outWgt(n * wpv - 1) As SysHalf

        ' Prefer the NiSkinPartition path (GPU layout).  Falls back to NiSkinData when missing.
        Dim skinPart = ResolvePartition(skinInst)
        If skinPart IsNot Nothing AndAlso skinPart.Partitions IsNot Nothing AndAlso skinPart.Partitions.Count > 0 Then
            FillFromPartition(skinPart, outIdx, outWgt, n, wpv)
        Else
            Dim skinData = ResolveSkinData(skinInst)
            If skinData Is Nothing OrElse skinData.BoneList Is Nothing Then Return ShapeSkinningData.Empty
            FillFromSkinData(skinData, outIdx, outWgt, n, wpv)
        End If

        Return New ShapeSkinningData With {
            .BoneIndices = outIdx,
            .BoneWeights = outWgt,
            .WeightsPerVertex = wpv,
            .VertexCount = n,
            .BoneRefIndices = If(skinInst.Bones?.Indices?.Select(Function(i) CInt(i))?.ToArray(), Array.Empty(Of Integer)())
        }
    End Function

    ' ─────────────── Write ───────────────
    ''' <summary>
    ''' Establishes the vertex count on the underlying NiTriShapeData / NiTriStripsData by
    ''' writing a resized Vertices list (NiGeometryData.Vertices setter sets _numVertices
    ''' and HasVertices atomically).  Subsequent per-field setters (SetNormals, SetTangents,
    ''' SetBitangents, SetUVs, SetVertexColors) resize their arrays lazily when their
    ''' setter is called.
    '''
    ''' No-op if already at the requested size.  NiSkinData.BoneList[].VertexWeights
    ''' indexes vertices — caller MUST also call SetSkinning post-resize to remap/rebuild
    ''' skin (otherwise BoneList references stale vertex indices and UpdateSkinPartitions
    ''' produces a corrupt partition).
    ''' </summary>
    Public Sub ResizeVertices(vertexCount As Integer) Implements IShapeGeometry.ResizeVertices
        If vertexCount < 0 Then Throw New ArgumentOutOfRangeException(NameOf(vertexCount), "Negative vertex count")
        If vertexCount > UShort.MaxValue Then
            Throw New InvalidOperationException(
                $"ResizeVertices: {vertexCount} exceeds NiGeometryData _numVertices UShort limit (65535).")
        End If
        Dim d = GetData()
        If d Is Nothing Then Return
        If CInt(d.NumVertices) = vertexCount Then Return

        ' Resize Vertices via the setter (auto-updates _numVertices, HasVertices).  Other
        ' per-vertex arrays (Normals, Tangents, Bitangents, UVSets, VertexColors) will be
        ' resized on their individual setters via NiGeometryData.HasNormals=true side
        ' effects.  See NiGeometryData.cs.
        Dim fresh As New List(Of SysNumerics.Vector3)(vertexCount)
        For i = 0 To vertexCount - 1 : fresh.Add(SysNumerics.Vector3.Zero) : Next
        d.Vertices = fresh
    End Sub

    ' NOTE on null guards: NiflySharp's NiGeometryData setters do `int count = value.Count`
    ' unconditionally and throw NullReferenceException when `value` is null (observed on a
    ' LE daedric gauntlet NIF with no vertex colors).  Our adapter guards against that —
    ' treating `Nothing` as "caller has no data for this field, don't write".  This matches
    ' ApplyShapeGeometry's own `IsNot Nothing AndAlso HasX` pattern so callers that already
    ' gate properly are unaffected.

    Public Sub SetVertexPositions(positions As List(Of SysNumerics.Vector3)) Implements IShapeGeometry.SetVertexPositions
        Dim d = GetData()
        If d Is Nothing OrElse positions Is Nothing Then Return
        d.Vertices = positions
    End Sub

    Public Sub SetNormals(normals As List(Of SysNumerics.Vector3)) Implements IShapeGeometry.SetNormals
        Dim d = GetData()
        If d Is Nothing OrElse normals Is Nothing Then Return
        d.Normals = normals
    End Sub

    ''' <summary>
    ''' Writes renderer-convention tangents back to NIF Bitangents (INVERTIDAS swap).
    ''' </summary>
    Public Sub SetTangents(tangents As List(Of SysNumerics.Vector3)) Implements IShapeGeometry.SetTangents
        Dim d = GetData()
        If d Is Nothing OrElse tangents Is Nothing Then Return
        d.Bitangents = tangents
    End Sub

    ''' <summary>
    ''' Writes renderer-convention bitangents back to NIF Tangents (INVERTIDAS swap).
    ''' </summary>
    Public Sub SetBitangents(bitangents As List(Of SysNumerics.Vector3)) Implements IShapeGeometry.SetBitangents
        Dim d = GetData()
        If d Is Nothing OrElse bitangents Is Nothing Then Return
        d.Tangents = bitangents
    End Sub

    Public Sub EnsureNormalChannels(normals As Boolean, tangents As Boolean) Implements IShapeGeometry.EnsureNormalChannels
        Dim d = GetData()
        If d Is Nothing Then Throw New InvalidOperationException("NiTriShape family shape without geometry data.")
        If normals AndAlso Not d.HasNormals Then d.HasNormals = True
        ' SSE: _dataFlags es Nothing y el setter va por BSGeometryDataFlags.HasTangents. La rama NBT
        ' (NiGeometryData.SetTangentsFlag) es de versiones que WM no abre.
        If tangents AndAlso Not d.HasTangents Then d.HasTangents = True
        ' Con _dataFlags presente el setter NO prende las tangentes (deja elegir el metodo NBT): no se elige
        ' uno a ciegas, se falla ruidoso.
        If (normals AndAlso Not d.HasNormals) OrElse (tangents AndAlso Not d.HasTangents) Then
            Throw New NotSupportedException("This NiTriShape data version does not allow enabling normals/tangents.")
        End If
    End Sub

    Public Sub SetUVs(uvs As List(Of TexCoord)) Implements IShapeGeometry.SetUVs
        Dim d = GetData()
        If d Is Nothing OrElse uvs Is Nothing Then Return
        d.UVSets = uvs
    End Sub

    Public Sub SetVertexColors(colors As List(Of Color4)) Implements IShapeGeometry.SetVertexColors
        Dim d = GetData()
        If d Is Nothing OrElse colors Is Nothing Then Return
        d.VertexColors = colors
    End Sub

    ''' <summary>
    ''' No-op: the eye data of this family is the NiAdditionalGeometryData block (V-2b, HasEyeData), which the app
    ''' keeps as NiflySharp read it and never rewrites.
    ''' </summary>
    Public Sub SetEyeData(eyeData As List(Of Single)) Implements IShapeGeometry.SetEyeData
        ' intentional no-op
    End Sub

    Public Sub SetTriangles(triangles As List(Of Triangle)) Implements IShapeGeometry.SetTriangles
        SetTriangles(triangles, Nothing)
    End Sub

    Public Sub SetTriangles(triangles As List(Of Triangle), provenance As TriangleRemap) Implements IShapeGeometry.SetTriangles
        Dim d = GetData()
        If d Is Nothing Then Return
        ' NiflySharp keeps only the first 65535 triangles: throw, as ResizeVertices does.
        If triangles.Count > MaxTriangleCount Then
            Throw New InvalidOperationException($"SetTriangles: {triangles.Count} triangles exceed the {MaxTriangleCount} the block can declare in the file.")
        End If

        ' Snapshot OLD metadata BEFORE writing — needed for redistribution.
        Dim bsLod = TryCast(_shape, BSLODTriShape)
        Dim bsSeg = TryCast(_shape, BSSegmentedTriShape)
        Dim oldSegments As List(Of BSGeometrySegmentData) = Nothing
        Dim oldLOD0 As Integer = 0
        Dim oldLOD1 As Integer = 0
        If bsSeg IsNot Nothing Then oldSegments = ReadSegmentedSegments(bsSeg)
        If bsLod IsNot Nothing Then
            oldLOD0 = CInt(bsLod.LOD0Size)
            oldLOD1 = CInt(bsLod.LOD1Size)
        End If

        ' ─── BSLODTriShape: tier-preserving reorder (no longer lossy) ───
        ' Classify each new triangle by which old LOD tier its source fell in, then reorder
        ' [LOD0][LOD1][LOD2].  Same algorithm as BSMeshLODTriShape — delegates to the shared
        ' helper in BSTriShapeGeometry to avoid duplication.
        Dim writeTris As List(Of Triangle) = triangles
        Dim newLOD0Count As Integer = 0
        Dim newLOD1Count As Integer = 0
        Dim newLOD2Count As Integer = 0
        If bsLod IsNot Nothing AndAlso provenance IsNot Nothing Then
            Dim reordered = BSTriShapeGeometry.ReorderTrianglesByLODTier(triangles, provenance, oldLOD0, oldLOD1)
            writeTris = reordered.Triangles
            newLOD0Count = reordered.LOD0Count
            newLOD1Count = reordered.LOD1Count
            newLOD2Count = reordered.LOD2Count
        End If

        ' Write triangles to the underlying data block (NiTriShapeData triangle list or
        ' NiTriStripsData strip flatten).
        Dim triData = TryCast(d, NiTriShapeData)
        If triData IsNot Nothing Then
            triData.Triangles = writeTris
        Else
            Dim stripData = TryCast(d, NiTriStripsData)
            If stripData IsNot Nothing Then
                ' NiTriStripsData round-trip: emit one 3-point strip per triangle (degenerate
                ' encoding — loses GPU strip-batching but preserves geometry exactly).
                Dim strips As New List(Of List(Of UShort))(writeTris.Count)
                For Each t In writeTris
                    strips.Add(New List(Of UShort) From {t.V1, t.V2, t.V3})
                Next
                WriteStrips(stripData, strips)
            End If
        End If

        ' Redistribute count-derived metadata when provenance was provided.
        If provenance Is Nothing Then Return

        If bsLod IsNot Nothing Then
            bsLod.LOD0Size = CUInt(newLOD0Count)
            bsLod.LOD1Size = CUInt(newLOD1Count)
            bsLod.LOD2Size = CUInt(newLOD2Count)
            Return
        End If

        ' ─── BSSegmentedTriShape: full Segments + SubSegmentDatas redistribution ───
        ' FO3-era format (predecessor of BSSubIndexTriShape).  Same Segments structure
        ' (List(Of BSGeometrySegmentData)) but lives on a NiTriShape-derived class with
        ' protected _segment field (no public accessor in NiflySharp).  Write back via
        ' reflection — same pattern as the strips fields above.
        If bsSeg IsNot Nothing AndAlso oldSegments IsNot Nothing AndAlso oldSegments.Count > 0 Then
            ' DEBUGGER.BREAK: TO TEST — first time a BSSegmentedTriShape goes through this
            ' path, verify the redistributed Segments match BS-OS canonical behaviour
            ' (Geometry.cpp).  Note: BSSegmented is FO3-era and rare in FO4 vanilla;
            ' WM filter currently blocks it from split/zap until the deeper NiTri-family
            ' refactor lands (see notes in memory).
#If DEBUG Then
            Debugger.Break()
#End If
            Dim newSegs = BSTriShapeGeometry.RedistributeSegments(oldSegments, provenance, triangles.Count)
            WriteSegmentedSegments(bsSeg, newSegs)
        End If
    End Sub

    Public Sub UpdateBounds() Implements IShapeGeometry.UpdateBounds
        Dim d = GetData()
        If d Is Nothing Then Return
        d.UpdateBounds()
    End Sub

    ''' <summary>
    ''' Rebuilds NiSkinData.BoneList[].VertexWeights from the per-vertex
    ''' <paramref name="skinning"/> data.  This is the inverse of GetSkinning's
    ''' partition-or-skindata read: it pivots from "per-vertex 4-slot" back to "per-bone
    ''' (vertex,weight) list" because that's where NiTriShape skin lives on disk.
    '''
    ''' Skin partition is NOT regenerated here — caller must invoke
    ''' Nifcontent_Class_Manolo.UpdateSkinPartitions(shape) afterwards.  That call reads
    ''' from NiSkinData (for NiTriShape family) to rebuild NiSkinPartition consistently
    ''' with the new per-vertex assignments.
    '''
    ''' Bone palette: skinning.BoneIndices entries are SHAPE-level (they index into
    ''' skinInst.Bones).  Each BoneList index in NiSkinData corresponds to the same shape
    ''' bone palette position.
    ''' </summary>
    Public Sub SetSkinning(skinning As ShapeSkinningData) Implements IShapeGeometry.SetSkinning
        If Not _shape.IsSkinned Then Return
        If skinning.BoneIndices Is Nothing OrElse skinning.BoneWeights Is Nothing Then Return

        Dim skinInst = ResolveSkinInstance()
        If skinInst Is Nothing Then Return
        Dim skinData = ResolveSkinData(skinInst)
        If skinData Is Nothing OrElse skinData.BoneList Is Nothing Then Return

        ' OS-faithful (mirrors BSTriShapeGeometry.RebuildNiSkinData fix): SetShapeBoneWeights
        ' (NifFile.cpp) unconditionally sets skinData->hasVertWeights=true for !isFO edits
        ' (LE/OB/SSE — all NiTriShape skinned shapes).  Without the flag, NiSkinData.BeforeSync
        ' (NiSkinData.cs) zeroes NumVertices and discards the weight arrays we populate
        ' below → weightless on disk.  Reached only for skinned shapes (Not _shape.IsSkinned
        ' returned early above), matching OS.
        skinData.HasVertexWeights = True

        Dim n As Integer = skinning.VertexCount
        Dim wpv As Integer = If(skinning.WeightsPerVertex > 0, skinning.WeightsPerVertex, 4)
        Dim numBones As Integer = skinData.BoneList.Count
        Dim shapeVC As Integer = Me.VertexCount

        ' ─── Validation (data-corruption prevention) ───
        ' 1) VertexCount consistency: if skinning has more vertices than the shape, we'd
        '    write out-of-bounds BoneVertData.Index values that produce a structurally
        '    valid-looking but in-game-corrupt NIF.
        If n > shapeVC Then
            Throw New InvalidOperationException(
                $"SetSkinning: skinning.VertexCount ({n}) exceeds shape vertex count ({shapeVC}).  " &
                "Refusing to write to prevent NiSkinData.BoneList[].VertexWeights Index overflow.")
        End If
        ' 2) Array size consistency: flat arrays must match VertexCount × WeightsPerVertex.
        Dim expectedFlatLen As Integer = n * wpv
        If skinning.BoneIndices.Length < expectedFlatLen OrElse skinning.BoneWeights.Length < expectedFlatLen Then
            Throw New InvalidOperationException(
                $"SetSkinning: flat skinning arrays too short.  Expected ≥{expectedFlatLen} " &
                $"(VertexCount {n} × WeightsPerVertex {wpv}), got BoneIndices={skinning.BoneIndices.Length}, " &
                $"BoneWeights={skinning.BoneWeights.Length}.")
        End If
        ' 3) Palette bounds: collect out-of-range indices up front.  If ANY vertex references
        '    a bone outside the BoneList palette we'd silently drop that weight → in-game
        '    vertex renders at bind-pose offset (visible as "vertex pegged in air").  Refuse
        '    to write rather than degrade silently.
        For i = 0 To expectedFlatLen - 1
            Dim w As Single = CType(skinning.BoneWeights(i), Single)
            If w <= 0.0F Then Continue For
            Dim bIdx As Integer = CInt(skinning.BoneIndices(i))
            If bIdx < 0 OrElse bIdx >= numBones Then
                Throw New InvalidOperationException(
                    $"SetSkinning: vertex {i \ wpv} slot {i Mod wpv} references bone palette index " &
                    $"{bIdx} which is outside the shape's BoneList (size {numBones}).  This would " &
                    "silently drop the weight and render the vertex at its bind-pose offset.")
            End If
        Next

        ' ─── Rebuild ───
        ' Limpia la lista de cada hueso EN EL LUGAR. Es seguro con `BoneData` siendo un STRUCT
        ' porque el clon de un bloque de NiflySharp no copia la referencia: ALOCA UNA LISTA NUEVA
        ' (`BoneData.DeepClone()`: `copy.VertexWeights = new List<BoneVertData>(this.VertexWeights)`),
        ' asi que limpiar la de un shape clonado no toca la del original.
        ' ⛔ Este comentario decia que la garantia venia del "guard IsValueTypeSelfContained de
        ' Helpers/DeepCopyHelper.cs". Ese archivo NO EXISTE: upstream lo borro al reemplazar el
        ' deep-copy por reflexion por logica de clonado GENERADA (commit `f1f3404` del fork). La
        ' conclusion seguia siendo cierta, pero apoyada en un simbolo muerto.
        ' `BSTriShapeGeometry.RebuildNiSkinData` hace lo MISMO desde el 2026-08-22: los dos encoders
        ' hacian lo contrario y el comentario de alla pedia que coincidieran.
        For b = 0 To numBones - 1
            skinData.BoneList(b).VertexWeights.Clear()
        Next

        ' Pivot per-vertex slots → per-bone (vertex, weight) entries.  Skip slots with
        ' zero weight (no influence) so the per-bone lists stay sparse.
        ' Orphan verts (no non-zero weight in any bone) no longer need a dummy (bone 0,
        ' weight 0) entry: Fix #5 in NiflySharp NifFile.cs:UpdateSkinPartitions now uses
        ' TryGetValue and tolerates missing keys (bones/weights zeroed for those verts).
        For i = 0 To n - 1
            Dim vBase As Integer = i * wpv
            For j = 0 To wpv - 1
                Dim w As Single = CType(skinning.BoneWeights(vBase + j), Single)
                If w <= 0.0F Then Continue For
                Dim bIdx As Integer = CInt(skinning.BoneIndices(vBase + j))
                ' Validated in bounds above — unchecked access safe here.
                skinData.BoneList(bIdx).VertexWeights.Add(New BoneVertData() With {
                    .Index = CUShort(i),
                    .Weight = w
                })
            Next
        Next

        ' Update per-bone NumVertices to match the rebuilt list (NiflySharp reads this on
        ' write; if stale, the binary output will be truncated/corrupt).  Degenerate bones
        ' (NumVertices=0) are valid per nif.xml — some bones may carry no weights after a
        ' heavy zap and the engine tolerates this.
        For b = 0 To numBones - 1
            Dim bone = skinData.BoneList(b)
            bone.NumVertices = CUShort(bone.VertexWeights.Count)
            skinData.BoneList(b) = bone
        Next
    End Sub

    ' ─────────────── Skinning helpers ───────────────
    Private Function ResolveSkinInstance() As INiSkin
        If _shape.SkinInstanceRef Is Nothing OrElse _shape.SkinInstanceRef.Index = -1 Then Return Nothing
        If _shape.SkinInstanceRef.Index >= _nif.Blocks.Count Then Return Nothing
        Return TryCast(_nif.Blocks(CInt(_shape.SkinInstanceRef.Index)), INiSkin)
    End Function

    Private Function ResolvePartition(skinInst As INiSkin) As NiSkinPartition
        Dim partRef As NiBlockRef(Of NiSkinPartition) = Nothing
        Dim niSkin = TryCast(skinInst, NiSkinInstance)
        If niSkin IsNot Nothing Then partRef = niSkin.SkinPartition
        If partRef Is Nothing OrElse partRef.Index = -1 Then Return Nothing
        If partRef.Index >= _nif.Blocks.Count Then Return Nothing
        Return TryCast(_nif.Blocks(CInt(partRef.Index)), NiSkinPartition)
    End Function

    Private Function ResolveSkinData(skinInst As INiSkin) As NiSkinData
        Dim dataRef As NiBlockRef(Of NiSkinData) = Nothing
        Dim niSkin = TryCast(skinInst, NiSkinInstance)
        If niSkin IsNot Nothing Then dataRef = niSkin.Data
        If dataRef Is Nothing OrElse dataRef.Index = -1 Then Return Nothing
        If dataRef.Index >= _nif.Blocks.Count Then Return Nothing
        Return TryCast(_nif.Blocks(CInt(dataRef.Index)), NiSkinData)
    End Function

    ''' <summary>
    ''' Walks each NiSkinPartition partition and writes per-vertex bone influences into the
    ''' flat output arrays.  Partition-local bone indices are translated through
    ''' partition.Bones to shape-level bone palette indices.  Vertices not covered by any
    ''' partition keep the default (index 0, weight 0).
    '''
    ''' Bone palette overflow: shape-level indices are stored as Byte (max 255), matching
    ''' BSTriShape's on-disk encoding.  FO4/SSE skeletons fit comfortably; if a port has more
    ''' than 256 bones we THROW.  This used to be a Debug.Assert plus a `CByte(idx And &amp;HFF)`
    ''' truncation — but Debug.Assert compiles out in Release, so the documented "an assert
    ''' fires" guarantee did not exist in shipped builds: the index was silently masked and the
    ''' vertex bound to a different, wrong bone.  &gt;255 is not representable in a Byte palette,
    ''' so there is no correct fallback and refusing is the only non-degrading option.
    ''' </summary>
    Private Sub FillFromPartition(skinPart As NiSkinPartition, outIdx As Byte(), outWgt As SysHalf(), vertCount As Integer, wpv As Integer)
        For Each part In skinPart.Partitions
            If part.VertexMap Is Nothing OrElse part.VertexMap.Count = 0 Then Continue For
            Dim partWpv As Integer = If(part.NumWeightsPerVertex = 0, wpv, CInt(part.NumWeightsPerVertex))
            Dim copySlots As Integer = Math.Min(wpv, partWpv)
            Dim numPartVerts As Integer = part.VertexMap.Count
            Dim partBones = part.Bones

            For k = 0 To numPartVerts - 1
                Dim globalVert As Integer = part.VertexMap(k)
                If globalVert < 0 OrElse globalVert >= vertCount Then Continue For
                Dim outBase As Integer = globalVert * wpv
                Dim partBase As Integer = k * partWpv

                ' Renormalize the kept slots so they still sum to ~1 when we drop weight beyond
                ' copySlots (partWpv > copySlots). Mirrors FillFromSkinData's truncation handling;
                ' without this the dropped weight mass is silently lost. No-op when nothing is
                ' dropped (renorm = 1).
                Dim sumW As Single = 0.0F
                If part.VertexWeights IsNot Nothing Then
                    For j = 0 To copySlots - 1
                        If (partBase + j) < part.VertexWeights.Count Then sumW += part.VertexWeights(partBase + j)
                    Next
                End If
                Dim renorm As Single = If(sumW > 0.0F AndAlso partWpv > copySlots, 1.0F / sumW, 1.0F)

                For j = 0 To copySlots - 1
                    Dim partBoneIdx As Byte = If(part.BoneIndices IsNot Nothing AndAlso (partBase + j) < part.BoneIndices.Count,
                                                 part.BoneIndices(partBase + j), CByte(0))
                    Dim weight As Single = If(part.VertexWeights IsNot Nothing AndAlso (partBase + j) < part.VertexWeights.Count,
                                              part.VertexWeights(partBase + j), 0.0F)
                    Dim shapeBoneIdx As Integer = 0
                    If partBones IsNot Nothing AndAlso partBoneIdx < partBones.Count Then
                        shapeBoneIdx = CInt(partBones(partBoneIdx))
                    End If
                    ' La ley del empaquetado vive en BoneInfluencePacker: era la MISMA decisión escrita
                    ' acá y en Wardrobe_Manager, y allá enmascaraba con &HFF (bindeo silencioso al hueso
                    ' equivocado) justo lo que este comentario declaraba removido.
                    outIdx(outBase + j) = BoneInfluencePacker.PackPaletteIndex(shapeBoneIdx, "NiSkinPartition")
                    outWgt(outBase + j) = CType(weight * renorm, SysHalf)
                Next
            Next
        Next
    End Sub

    ''' <summary>
    ''' Builds per-vertex influences from NiSkinData.BoneList[i].VertexWeights (per-bone
    ''' {vertexIdx, weight} pairs).  Each vertex collects all incoming influences then keeps
    ''' the top 4 by descending weight (matching the GPU-friendly 4-slot layout).  The bone
    ''' palette index for slot j is the BoneList index i (already shape-level).
    '''
    ''' Used only when no NiSkinPartition is present — rare for FO4/SSE shapes built for the
    ''' game, but possible for hand-edited or unfinished meshes.
    ''' </summary>
    Private Sub FillFromSkinData(skinData As NiSkinData, outIdx As Byte(), outWgt As SysHalf(), vertCount As Integer, wpv As Integer)
        ' Per vertex: collect (boneIdx, weight) pairs, then top-N by weight.
        Dim influences = New List(Of (boneIdx As Integer, weight As Single))(vertCount)
        Dim perVertex As New Dictionary(Of Integer, List(Of (boneIdx As Integer, weight As Single)))()

        For boneIdx = 0 To skinData.BoneList.Count - 1
            Dim bone = skinData.BoneList(boneIdx)
            If bone.VertexWeights Is Nothing Then Continue For
            For Each vw In bone.VertexWeights
                Dim vIdx As Integer = vw.Index
                If vIdx < 0 OrElse vIdx >= vertCount Then Continue For
                Dim list As List(Of (Integer, Single)) = Nothing
                If Not perVertex.TryGetValue(vIdx, list) Then
                    list = New List(Of (Integer, Single))(wpv + 1)
                    perVertex(vIdx) = list
                End If
                list.Add((boneIdx, vw.Weight))
            Next
        Next

        For Each kvp In perVertex
            Dim vIdx = kvp.Key
            Dim list = kvp.Value
            ' CON DESEMPATE. `List.Sort` es INESTABLE: con dos influencias del mismo peso —un vértice a
            ' mitad de camino entre dos huesos sale 0,5/0,5 del pintado, no es raro— el orden de slot queda
            ' sin especificar y la salida deja de ser función de la entrada. El desempate vive en
            ' BoneInfluencePacker.CompararInfluencias, UNA vez para las dos apps.
            list.Sort(Function(a, b) BoneInfluencePacker.CompararInfluencias(a.weight, a.boneIdx, b.weight, b.boneIdx))
            Dim copy = Math.Min(wpv, list.Count)
            Dim outBase = vIdx * wpv
            Dim sumW As Single = 0
            For j = 0 To copy - 1 : sumW += list(j).weight : Next
            ' Renormalize so the kept weights still sum to ~1 (only matters when we truncate
            ' beyond slot 4 — which is rare).
            Dim renorm As Single = If(sumW > 0.0F AndAlso copy < list.Count, 1.0F / sumW, 1.0F)
            For j = 0 To copy - 1
                outIdx(outBase + j) = BoneInfluencePacker.PackPaletteIndex(list(j).boneIdx, "NiSkinData")
                outWgt(outBase + j) = CType(list(j).weight * renorm, SysHalf)
            Next
        Next
    End Sub

    ' ─────────────── NiTriStripsData reflection helpers ───────────────
    '
    ' NiTriStripsData's strip storage (_points, _stripLengths, _hasPoints, _numStrips) is
    ' protected in the auto-generated NiflySharp class, with no public accessors.  We use
    ' reflection to read/write those fields directly — same pattern that
    ' Nifcontent_Class_Manolo.GetTriParts uses on NiSkinPartition.triParts.
    ' This keeps NiflySharp untouched.
    '
    ' Field cache: looked up once per type (Static field caching) to avoid per-call
    ' MethodInfo overhead in the render hot path.

    ' Public visibility so ShapeTypeValidator (in Wardrobe_Manager, different assembly) can
    ' reuse these reflection helpers for round-trip comparisons without duplicating the
    ' FieldInfo lookup.  NiflySharp auto-gen names these fields protected; single source
    ' of truth across assemblies.
    Public Shared ReadOnly StripPointsField As Reflection.FieldInfo = ResolveField(GetType(NiTriStripsData), "_points")
    Public Shared ReadOnly StripLengthsField As Reflection.FieldInfo = ResolveField(GetType(NiTriStripsData), "_stripLengths")
    Public Shared ReadOnly StripHasPointsField As Reflection.FieldInfo = ResolveField(GetType(NiTriStripsData), "_hasPoints")
    Public Shared ReadOnly StripNumStripsField As Reflection.FieldInfo = ResolveField(GetType(NiTriStripsData), "_numStrips")

    ''' <summary>
    ''' Resolves a protected NiflySharp field via reflection.  Throws if the field doesn't
    ''' exist — NiflySharp version bump with renamed field would otherwise produce silent
    ''' NullReferenceException on first read/write, possibly leaving half-written NIFs.
    ''' </summary>
    Friend Shared Function ResolveField(t As Type, name As String) As Reflection.FieldInfo
        Dim f = t.GetField(name, Reflection.BindingFlags.NonPublic Or Reflection.BindingFlags.Instance)
        If f Is Nothing Then
            Throw New TypeLoadException(
                $"NiflySharp reflection: field '{name}' not found on {t.FullName}.  NiflySharp " &
                "version may have renamed the field — update the corresponding field constant.")
        End If
        Return f
    End Function

    ''' <summary>
    ''' Reads the strip layout (one inner list per strip) from a NiTriStripsData by pulling
    ''' the protected _points (flat List(Of UShort)) and _stripLengths (List(Of UShort))
    ''' fields and slicing _points by the lengths.  Returns an empty list if either field
    ''' is null.
    ''' </summary>
    Private Shared Function ReadStrips(stripData As NiTriStripsData) As List(Of List(Of UShort))
        Dim result As New List(Of List(Of UShort))()
        Dim points = TryCast(StripPointsField.GetValue(stripData), List(Of UShort))
        Dim lengths = TryCast(StripLengthsField.GetValue(stripData), List(Of UShort))
        If points Is Nothing OrElse lengths Is Nothing Then Return result

        Dim offset As Integer = 0
        For Each stripLen In lengths
            Dim count As Integer = CInt(stripLen)
            If offset + count > points.Count Then Exit For
            result.Add(points.GetRange(offset, count))
            offset += count
        Next
        Return result
    End Function

    ''' <summary>
    ''' Writes a strip layout back to NiTriStripsData by flattening into _points + setting
    ''' _stripLengths to the per-strip counts.  Updates _numStrips and _hasPoints to keep
    ''' the block internally consistent (otherwise NiflySharp's Sync writes wrong sizes).
    ''' </summary>
    Private Shared Sub WriteStrips(stripData As NiTriStripsData, strips As List(Of List(Of UShort)))
        If strips Is Nothing Then strips = New List(Of List(Of UShort))()

        ' Guard against silent UShort overflow: NiTriStripsData._numStrips is UShort16 so
        ' CUShort(strips.Count) would wrap and lose data for large meshes.  A mesh big
        ' enough to hit this is very unusual for degenerate-strips (one strip per triangle)
        ' — would require >65535 triangles — but fail loud instead of corrupt silently.
        If strips.Count > UShort.MaxValue Then
            Throw New InvalidOperationException(
                $"WriteStrips: {strips.Count} strips exceeds NiTriStripsData._numStrips UShort16 " &
                "limit (65535).  Mesh is too large for the degenerate-strips (1 tri per strip) " &
                "encoding used by this adapter.  True stripification would consolidate triangles " &
                "into fewer longer strips - not implemented.")
        End If
        ' Per-strip length is also UShort16 but degenerate strips are always length 3 — safe.
        ' For future proper stripification this would need per-strip check too.

        Dim flatPoints As New List(Of UShort)(strips.Sum(Function(s) s.Count))
        Dim lengths As New List(Of UShort)(strips.Count)
        For Each strip In strips
            If strip.Count > UShort.MaxValue Then
                Throw New InvalidOperationException(
                    $"WriteStrips: strip of length {strip.Count} exceeds UShort16 limit.")
            End If
            lengths.Add(CUShort(strip.Count))
            flatPoints.AddRange(strip)
        Next

        StripPointsField.SetValue(stripData, flatPoints)
        StripLengthsField.SetValue(stripData, lengths)
        StripNumStripsField.SetValue(stripData, CUShort(strips.Count))
        ' S6 audit r2 (coordinator 5-dec-2026): the field is NiflySharp's NiBool (_hasPoints, nif.xml "Has Points"); a Boolean? threw
        ' ArgumentException in FieldInfo.SetValue, so every SetTriangles on a NiTriStripsData failed (WM's build / merge / split and NPC
        ' Manager's scene export reach it through SkinningHelper.InjectToTrishape / ApplyShapeGeometry).
        StripHasPointsField.SetValue(stripData, New NiBool(flatPoints.Count > 0))
    End Sub

    ' ─────────────── BSSegmentedTriShape Segments reflection helpers ───────────────
    '
    ' Same pattern as the strip fields above and as NifContent_Class.GetTriParts on
    ' NiSkinPartition.triParts: NiflySharp's auto-generated BSSegmentedTriShape exposes
    ' _segment as protected only.  No public partial extension exists (intentionally —
    ' "no toques NiflySharp" per user policy).  Reflection cached at type init.

    Public Shared ReadOnly SegmentedSegmentField As Reflection.FieldInfo =
        ResolveField(GetType(BSSegmentedTriShape), "_segment")

    Private Shared Function ReadSegmentedSegments(seg As BSSegmentedTriShape) As List(Of BSGeometrySegmentData)
        Dim raw = TryCast(SegmentedSegmentField.GetValue(seg), List(Of BSGeometrySegmentData))
        If raw Is Nothing Then Return Nothing
        Return raw.ToList()
    End Function

    Private Shared Sub WriteSegmentedSegments(seg As BSSegmentedTriShape, newList As List(Of BSGeometrySegmentData))
        SegmentedSegmentField.SetValue(seg, newList)
    End Sub
End Class

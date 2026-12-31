Imports NiflySharp
Imports NiflySharp.Blocks
Imports NiflySharp.Structs
Imports SysHalf = System.Half
Imports SysNumerics = System.Numerics

''' <summary>Adaptador IShapeGeometry para la familia BSTriShape (BSTriShape, BSSubIndexTriShape,
''' BSDynamicTriShape, BSSegmentedTriShape, BSMeshLODTriShape). Los vertices y triangulos viven inline en el
''' bloque (BSVertexData en FO4, BSVertexDataSSE en SSE) y la particion de skin la regenera NiflySharp al
''' guardar: este adaptador no la toca.
''' <para>⛔ TANGENTE Y BITANGENTE VAN CRUZADAS respecto de como las nombra el formato: la tangente del
''' renderer es la "Bitangent" del NIF y viceversa. Este adaptador ENCAPSULA el swap - los getters devuelven
''' del lado renderer y los setters rutean al campo opuesto -, asi que los callers nunca lo ven. No
''' "corregirlo" desde afuera.</para>
''' <para>⚠ï¸ En FO4 half-precision la bitangente hay que leerla directo del vertex data y no por el getter de
''' NiflySharp, que ahi tiene un decode mismatch. SSE y FO4 full-precision usan el getter normal.</para></summary>
Public Class BSTriShapeGeometry
    Implements IShapeGeometry

    Private ReadOnly _tri As BSTriShape
    Private ReadOnly _nif As Nifcontent_Class_Manolo

    ' Runtime synthetic skin override (see IRuntimeSkinOverride). When set, IsSkinned and
    ' GetSkinning return this data instead of reading from _tri's NIF block. Used for
    ' unskinned shapes that need to be anchored to a bone at render time without mutating
    ' the NIF on disk (e.g. LightPlane in BSConnectPoint chunks).
    Private _syntheticSkinning As ShapeSkinningData? = Nothing

    Public Sub New(tri As BSTriShape, nif As Nifcontent_Class_Manolo)
        ArgumentNullException.ThrowIfNull(tri)
        ArgumentNullException.ThrowIfNull(nif)
        _tri = tri
        _nif = nif
    End Sub

    Public ReadOnly Property HasSyntheticSkinning As Boolean Implements IShapeGeometry.HasSyntheticSkinning
        Get
            Return _syntheticSkinning.HasValue
        End Get
    End Property

    Public Sub SetSyntheticSkinning(data As ShapeSkinningData) Implements IShapeGeometry.SetSyntheticSkinning
        If data.VertexCount <> _tri.VertexCount Then
            Throw New ArgumentException($"SetSyntheticSkinning vertex count mismatch: shape has {_tri.VertexCount}, data has {data.VertexCount}")
        End If
        _syntheticSkinning = data
    End Sub

    ' ─────────────── Identity ───────────────
    Public ReadOnly Property BackingShape As INiShape Implements IShapeGeometry.BackingShape
        Get
            Return _tri
        End Get
    End Property

    Public ReadOnly Property Name As String Implements IShapeGeometry.Name
        Get
            Return If(_tri?.Name?.String, "")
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
            Return _tri.VertexCount
        End Get
    End Property

    Public ReadOnly Property TriangleCount As Integer Implements IShapeGeometry.TriangleCount
        Get
            Return _tri.TriangleCount
        End Get
    End Property

    Public ReadOnly Property MaxTriangleCount As Integer Implements IShapeGeometry.MaxTriangleCount
        Get
            Return If(Version.IsSSE, UShort.MaxValue, Integer.MaxValue)
        End Get
    End Property

    Public ReadOnly Property HasNormals As Boolean Implements IShapeGeometry.HasNormals
        Get
            Return _tri.HasNormals
        End Get
    End Property

    Public ReadOnly Property HasTangents As Boolean Implements IShapeGeometry.HasTangents
        Get
            Return _tri.HasTangents
        End Get
    End Property

    Public ReadOnly Property HasUVs As Boolean Implements IShapeGeometry.HasUVs
        Get
            Return _tri.HasUVs
        End Get
    End Property

    Public ReadOnly Property HasVertexColors As Boolean Implements IShapeGeometry.HasVertexColors
        Get
            Return _tri.HasVertexColors
        End Get
    End Property

    Public ReadOnly Property HasEyeData As Boolean Implements IShapeGeometry.HasEyeData
        Get
            Return _tri.HasEyeData
        End Get
    End Property

    Public ReadOnly Property IsSkinned As Boolean Implements IShapeGeometry.IsSkinned
        Get
            ' Synthetic runtime override: shapes that are unskinned in the NIF but were
            ' fake-skinned at runtime via SetSyntheticSkinning report as skinned for the
            ' downstream pipeline (SkinningHelper, Render VBO upload).
            Return _syntheticSkinning.HasValue OrElse _tri.IsSkinned
        End Get
    End Property

    Public ReadOnly Property Bounds As BoundingSphere Implements IShapeGeometry.Bounds
        Get
            Return _tri.Bounds
        End Get
    End Property

    ''' <summary>Si: <c>BSVertexData.normal</c> son 3 sbyte, en los dos juegos. Ver la nota de la
    ''' interfaz — de esto depende contra que normal se ortogonaliza la base tangente.</summary>
    Public ReadOnly Property NormalsAreByteQuantized As Boolean Implements IShapeGeometry.NormalsAreByteQuantized
        Get
            Return True
        End Get
    End Property

    ''' <summary>Siempre. Ver la nota de la interfaz.</summary>
    Public ReadOnly Property UvsAreHalfPrecision As Boolean Implements IShapeGeometry.UvsAreHalfPrecision
        Get
            Return True
        End Get
    End Property

    ''' <summary>Indices de LOCKEDNORM; Nothing si la shape no trae ese extra data.</summary>
    Public Function GetLockedNormalIndices() As HashSet(Of Integer) Implements IShapeGeometry.GetLockedNormalIndices
        Dim lista = _tri?.ExtraDataList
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
        Dim lista = _tri?.ExtraDataList
        If lista Is Nothing OrElse lista.References Is Nothing Then Exit Sub
        For Each ref In lista.References
            If ref.Index < 0 OrElse ref.Index >= _nif.Blocks.Count Then Continue For
            Dim ints = TryCast(_nif.Blocks(CInt(ref.Index)), NiIntegersExtraData)
            If ints Is Nothing OrElse ints.Data Is Nothing Then Continue For
            If Not String.Equals(ints.Name?.String, "LOCKEDNORM", StringComparison.Ordinal) Then Continue For
            Dim nuevos As New List(Of UInteger)(ints.Data.Count)
            For Each v In ints.Data
                Dim viejo As Long = CLng(v)
                ' Fuera del espacio viejo = índice inválido; el canónico tampoco lo puede conservar (su
                ' rama `val > highestRemoved` presupone que todo lo borrado está por debajo). Sin este
                ' guard sería IndexOutOfRangeException, y no se puede acotar por el corpus: 117 de 118
                ' shapes declaran `numVertices = 0` en el bloque, que es lo normal en SSE con skin.
                If viejo < 0 OrElse viejo >= oldToNew.Length Then Continue For
                Dim nuevo As Integer = oldToNew(CInt(viejo))
                If nuevo >= 0 Then nuevos.Add(CUInt(nuevo))
            Next
            ' `NumIntegers` NO se toca: lo recalcula `Sync` desde `Data` (NiIntegersExtraData.g.cs:53).
            ints.Data = nuevos
        Next
    End Sub


    ' ─────────────── Read ───────────────
    Public Function GetVertexPositions() As List(Of SysNumerics.Vector3) Implements IShapeGeometry.GetVertexPositions
        Return If(_tri.VertexPositions?.ToList(), New List(Of SysNumerics.Vector3)())
    End Function

    Public Function GetNormals() As List(Of SysNumerics.Vector3) Implements IShapeGeometry.GetNormals
        If Not _tri.HasNormals Then Return New List(Of SysNumerics.Vector3)()
        Return If(_tri.Normals?.ToList(), New List(Of SysNumerics.Vector3)())
    End Function

    ''' <summary>
    ''' Renderer-convention tangent.  Sourced from NIF "Bitangent" fields (BitangentX/Y/Z)
    ''' due to the INVERTIDAS swap.  Routes by precision: SSE uses BSVertexDataSSE.BitangentX
    ''' (float) + BitangentY/Z (sbyte).  FO4 full-precision uses BSVertexData.BitangentX (float).
    ''' FO4 half-precision uses BSVertexData.BitangentXHalf (Half).  In every case
    ''' BitangentY/Z are sbyte values that decode as ((b And &HFF) / 255 * 2 - 1).
    ''' </summary>
    Public Function GetTangents() As List(Of SysNumerics.Vector3) Implements IShapeGeometry.GetTangents
        If Not _tri.HasTangents Then Return New List(Of SysNumerics.Vector3)()
        Dim n As Integer = _tri.VertexCount
        Dim result As New List(Of SysNumerics.Vector3)(n)

        If Version.IsSSE Then
            Dim vd = _tri.VertexDataSSE
            If vd Is Nothing OrElse vd.Count <> n Then
                ' Defensive: SSE shape with no vertex data — caller would have bigger problems but don't crash here.
                For i = 0 To n - 1 : result.Add(SysNumerics.Vector3.Zero) : Next
                Return result
            End If
            For i = 0 To n - 1
                result.Add(DecodeBitangent(CSng(vd(i).BitangentX), vd(i).BitangentY, vd(i).BitangentZ))
            Next
        Else
            Dim vd = _tri.VertexData
            If vd Is Nothing OrElse vd.Count <> n Then
                For i = 0 To n - 1 : result.Add(SysNumerics.Vector3.Zero) : Next
                Return result
            End If
            If _tri.IsFullPrecision Then
                For i = 0 To n - 1
                    result.Add(DecodeBitangent(vd(i).BitangentX, vd(i).BitangentY, vd(i).BitangentZ))
                Next
            Else
                For i = 0 To n - 1
                    result.Add(DecodeBitangent(CSng(vd(i).BitangentXHalf), vd(i).BitangentY, vd(i).BitangentZ))
                Next
            End If
        End If
        Return result
    End Function

    ''' <summary>
    ''' Renderer-convention bitangent.  Sourced from NIF "Tangent" field (BSVertexData.Tangent
    ''' ByteVector3) due to the INVERTIDAS swap.  For SSE and FO4 full-precision we route
    ''' through tri.Tangents (NiflySharp decodes ByteVector3 → Vector3 correctly there).  For
    ''' FO4 half-precision we read BSVertexData.Tangent directly with the byte normalization,
    ''' to bypass a known NiflySharp Vector3 getter mismatch on that path.
    ''' </summary>
    Public Function GetBitangents() As List(Of SysNumerics.Vector3) Implements IShapeGeometry.GetBitangents
        If Not _tri.HasTangents Then Return New List(Of SysNumerics.Vector3)()
        Dim n As Integer = _tri.VertexCount
        Dim result As New List(Of SysNumerics.Vector3)(n)

        If Version.IsSSE OrElse _tri.IsFullPrecision Then
            Dim src = _tri.Tangents
            If src Is Nothing OrElse src.Count <> n Then
                For i = 0 To n - 1 : result.Add(SysNumerics.Vector3.Zero) : Next
                Return result
            End If
            For i = 0 To n - 1
                Dim v = src(i)
                result.Add(NormalizeOrZero(v))
            Next
        Else
            ' FO4 half-precision: read BSVertexData.Tangent (ByteVector3 with sbyte fields) directly.
            Dim vd = _tri.VertexData
            If vd Is Nothing OrElse vd.Count <> n Then
                For i = 0 To n - 1 : result.Add(SysNumerics.Vector3.Zero) : Next
                Return result
            End If
            For i = 0 To n - 1
                Dim t = vd(i).Tangent
                result.Add(NormalizeOrZero(DecodeByteVector3(t.X, t.Y, t.Z)))
            Next
        End If
        Return result
    End Function

    Public Function GetUVs() As List(Of TexCoord) Implements IShapeGeometry.GetUVs
        If Not _tri.HasUVs Then Return New List(Of TexCoord)()
        Return If(_tri.UVs?.ToList(), New List(Of TexCoord)())
    End Function

    Public Function GetVertexColors() As List(Of Color4) Implements IShapeGeometry.GetVertexColors
        If Not _tri.HasVertexColors Then Return New List(Of Color4)()
        Return If(_tri.VertexColors?.ToList(), New List(Of Color4)())
    End Function

    Public Function HasVertexAlphaAbove(limit As Single) As Boolean Implements IShapeGeometry.HasVertexAlphaAbove
        If Not _tri.HasVertexColors Then Return False
        Dim sse = _tri.VertexDataSSE, fo4 = _tri.VertexData
        If sse IsNot Nothing Then
            For i = 0 To sse.Count - 1
                If CSng(sse(i).VertexColors.A) > limit Then Return True
            Next
        ElseIf fo4 IsNot Nothing Then
            For i = 0 To fo4.Count - 1
                If CSng(fo4(i).VertexColors.A) > limit Then Return True
            Next
        End If
        Return False
    End Function

    Public Function GetEyeData() As List(Of Single) Implements IShapeGeometry.GetEyeData
        If Not _tri.HasEyeData Then Return New List(Of Single)()
        Return If(_tri.EyeData?.ToList(), New List(Of Single)())
    End Function

    ''' <summary>The slot-0 vertex buffer as the block holds it, <paramref name="stride"/> bytes per vertex (the writer's Sync of the block's format through NiflySharp's own reversible stream):
    ''' what each engine copies raw into its VB (SkyrimSE.exe 0x14100B530: ((desc * 4) AND 0x3C) * nVerts bytes, 0x14100B58B..596; Fallout4.exe 0x141818910: the same size 0x141818937..948, read
    ''' 0x1418189B4..C1, copied 0x14184F65B..667, 0x14185209D, 0x14185214C). Nothing when a vertex does not write the desc's stride.</summary>
    Friend Function NifVertexBytes(stride As Integer) As Byte()
        If _tri.VertexDesc Is Nothing OrElse stride = 0 Then Return Nothing
        Dim sse = Version.IsSSE
        Dim n = If(sse, _tri.VertexDataSSE?.Count, _tri.VertexData?.Count)
        If Not n.HasValue Then Return Nothing
        Dim r(n.Value * stride - 1) As Byte
        Using ms As New IO.MemoryStream()
            Dim st As New NiflySharp.Stream.NiStreamReversible(New NiflySharp.Stream.NiStreamWriter(ms, _nif)) With {.Argument = _tri.VertexDesc.Value >> 44}
            For i = 0 To n.Value - 1
                ms.SetLength(0)
                If sse Then
                    Dim v = _tri.VertexDataSSE(i) : v.Sync(st)
                Else
                    Dim v = _tri.VertexData(i) : v.Sync(st)
                End If
                If ms.Length <> stride Then Return Nothing
                Array.Copy(ms.GetBuffer(), 0, r, i * stride, stride)
            Next
        End Using
        Return r
    End Function

    ''' <summary>The slot-1 stream of a BSDynamicTriShape as the block holds it (the dynamic data: x, y, z, w floats per vertex, the type-4 buffer of
    ''' SkyrimSE.exe 0x14100C090); Nothing for any other shape.</summary>
    Friend Function NifDynamicBytes() As Byte()
        Dim d = TryCast(_tri, NiflySharp.Blocks.BSDynamicTriShape)
        Dim v = d?.Vertices
        If v Is Nothing Then Return Nothing
        Dim r(v.Count * 16 - 1) As Byte
        For i = 0 To v.Count - 1
            BitConverter.GetBytes(v(i).X).CopyTo(r, 16 * i)
            BitConverter.GetBytes(v(i).Y).CopyTo(r, 16 * i + 4)
            BitConverter.GetBytes(v(i).Z).CopyTo(r, 16 * i + 8)
            BitConverter.GetBytes(v(i).W).CopyTo(r, 16 * i + 12)
        Next
        Return r
    End Function

    ''' <summary>S-83A: a BSTriShape is drawn in its data order (bsver 100 with skin: NifFile concatenates the partitions' triangles as
    ''' the game, NifFile.cs:445-468 - row S-83A, no divergence).</summary>
    Public Function GetEngineDrawTriangleOrder(ByRef rotation As Byte()) As Integer() Implements IShapeGeometry.GetEngineDrawTriangleOrder
        rotation = Nothing
        Return Nothing
    End Function

    Public Function GetTriangles() As List(Of Triangle) Implements IShapeGeometry.GetTriangles
        Return If(_tri.Triangles?.ToList(), New List(Of Triangle)())
    End Function

    ''' <summary>
    ''' Per-vertex bone indices/weights.  Always 4 slots per vertex (NiflySharp's BSVertexData
    ''' BoneWeights/BoneIndices arrays are length 4).  Unused slots have weight=0 and index=0.
    ''' Returns ShapeSkinningData.Empty when the shape is unskinned.
    ''' </summary>
    Public Function GetSkinning() As ShapeSkinningData Implements IShapeGeometry.GetSkinning
        ' Synthetic runtime override path: caller injected per-vertex skin data without
        ' mutating the NIF. Return that verbatim — the NIF vertex buffer may not have skin
        ' fields populated.
        If _syntheticSkinning.HasValue Then Return _syntheticSkinning.Value
        If Not _tri.IsSkinned Then Return ShapeSkinningData.Empty

        Dim n As Integer = _tri.VertexCount
        Const wpv As Integer = 4
        Dim outIdx(n * wpv - 1) As Byte
        Dim outWgt(n * wpv - 1) As SysHalf

        ' BSVertexData/BSVertexDataSSE hold BoneWeights/BoneIndices as [InlineArray(4)]
        ' structs. BoneInlineArrayExt copies the 4 struct slots straight into the
        ' destination slice - no intermediate buffer, one memcopy per field per vertex.
        If Version.IsSSE Then
            Dim vd = _tri.VertexDataSSE
            If vd Is Nothing OrElse vd.Count <> n Then Return ShapeSkinningData.Empty
            For i = 0 To n - 1
                Dim v = vd(i)
                v.BoneIndices.CopyTo(outIdx, i * wpv, wpv)
                v.BoneWeights.CopyTo(outWgt, i * wpv, wpv)
            Next
        Else
            Dim vd = _tri.VertexData
            If vd Is Nothing OrElse vd.Count <> n Then Return ShapeSkinningData.Empty
            For i = 0 To n - 1
                Dim v = vd(i)
                v.BoneIndices.CopyTo(outIdx, i * wpv, wpv)
                v.BoneWeights.CopyTo(outWgt, i * wpv, wpv)
            Next
        End If

        Return New ShapeSkinningData With {
            .BoneIndices = outIdx,
            .BoneWeights = outWgt,
            .WeightsPerVertex = wpv,
            .VertexCount = n,
            .BoneRefIndices = ResolveBonePalette()
        }
    End Function

    ' --------------- Write ---------------
    ''' <summary>Fija la cantidad de vertices del BSTriShape. No-op si ya es la pedida; si no, reemplaza la
    ''' lista empaquetada por una nueva inicializada en cero via SetVertexData/SetVertexDataSSE (que ajusta
    ''' _numVertices y redimensiona el buffer atomicamente). Despues de esto los setters por campo
    ''' (posiciones, normales, tangentes, UVs, colores, eye data, skinning) son validos.
    ''' <para>NiflySharp devuelve en silencio si la lista supera ushort.MaxValue, asi que se pre-chequea aca y
    ''' se tira excepcion explicita.</para></summary>
    Public Sub ResizeVertices(vertexCount As Integer) Implements IShapeGeometry.ResizeVertices
        If vertexCount < 0 Then Throw New ArgumentOutOfRangeException(NameOf(vertexCount), "Negative vertex count")
        If vertexCount > UShort.MaxValue Then
            Throw New InvalidOperationException(
                $"ResizeVertices: {vertexCount} exceeds NiflySharp BSTriShape _numVertices UShort limit " &
                "(65535).  BSTriShape cannot hold more than 65535 vertices per shape — split the shape first.")
        End If
        If _tri.VertexCount = vertexCount Then Return

        If Version.IsSSE Then
            Dim fresh As New List(Of BSVertexDataSSE)(vertexCount)
            For i = 0 To vertexCount - 1 : fresh.Add(New BSVertexDataSSE()) : Next
            _tri.SetVertexDataSSE(fresh)
        Else
            Dim fresh As New List(Of BSVertexData)(vertexCount)
            For i = 0 To vertexCount - 1 : fresh.Add(New BSVertexData()) : Next
            _tri.SetVertexData(fresh)
        End If
        SyncDynamicIfNeeded()
    End Sub

    Public Sub SetVertexPositions(positions As List(Of SysNumerics.Vector3)) Implements IShapeGeometry.SetVertexPositions
        _tri.SetVertexPositions(positions)
        SyncDynamicIfNeeded()
    End Sub

    Public Sub SetNormals(normals As List(Of SysNumerics.Vector3)) Implements IShapeGeometry.SetNormals
        _tri.SetNormals(normals)
    End Sub

    ''' <summary>
    ''' Writes renderer-convention tangents back to the NIF.  Per the INVERTIDAS swap, this
    ''' routes to NiflySharp's tri.SetBitangents (which writes BSVertexData.BitangentX/Y/Z,
    ''' selecting full-precision vs half-precision automatically).
    ''' </summary>
    Public Sub SetTangents(tangents As List(Of SysNumerics.Vector3)) Implements IShapeGeometry.SetTangents
        _tri.SetBitangents(tangents)
    End Sub

    ''' <summary>
    ''' Writes renderer-convention bitangents back to the NIF.  Per the INVERTIDAS swap, this
    ''' routes to NiflySharp's tri.SetTangents (which writes BSVertexData.Tangent ByteVector3).
    ''' </summary>
    Public Sub SetBitangents(bitangents As List(Of SysNumerics.Vector3)) Implements IShapeGeometry.SetBitangents
        _tri.SetTangents(bitangents)
    End Sub

    Public Sub EnsureNormalChannels(normals As Boolean, tangents As Boolean) Implements IShapeGeometry.EnsureNormalChannels
        ' El dato por vertice (BSVertexData.Normal/Tangent/BitangentX..Z) existe siempre en memoria; el
        ' VertexDesc decide si se serializa. CalcDataSizes (NifFile save) recalcula el stride.
        If normals AndAlso Not _tri.HasNormals Then _tri.HasNormals = True
        If tangents AndAlso Not _tri.HasTangents Then _tri.HasTangents = True
    End Sub

    Public Sub SetUVs(uvs As List(Of TexCoord)) Implements IShapeGeometry.SetUVs
        ' NiflySharp BSTriShape.SetUVs takes List<Vector3> (U, V, ignored Z).  TexCoord is a
        ' 2-component struct so we project it into a Vector3 with Z=0 — same convention used
        ' in InjectToTrishape today.
        Dim asVec3 As New List(Of SysNumerics.Vector3)(uvs.Count)
        For Each uv In uvs
            asVec3.Add(New SysNumerics.Vector3(uv.U, uv.V, 0))
        Next
        _tri.SetUVs(asVec3)
    End Sub

    Public Sub SetVertexColors(colors As List(Of Color4)) Implements IShapeGeometry.SetVertexColors
        _tri.SetVertexColors(colors)
    End Sub

    Public Sub SetEyeData(eyeData As List(Of Single)) Implements IShapeGeometry.SetEyeData
        _tri.SetEyeData(eyeData)
    End Sub

    Public Sub SetTriangles(triangles As List(Of Triangle)) Implements IShapeGeometry.SetTriangles
        ' Delegates to the provenance-aware overload which handles SyncDynamicIfNeeded
        ' internally (called right after tri.SetTriangles, before any metadata redistribution).
        SetTriangles(triangles, Nothing)
    End Sub

    Public Sub SetTriangles(triangles As List(Of Triangle), provenance As TriangleRemap) Implements IShapeGeometry.SetTriangles
        ' NiflySharp returns silently above the format's limit and keeps the old list: throw, as ResizeVertices does.
        If triangles.Count > MaxTriangleCount Then
            Throw New InvalidOperationException($"SetTriangles: {triangles.Count} triangles exceed the {MaxTriangleCount} the block can declare in the file.")
        End If
        ' Snapshot OLD metadata BEFORE writing — needed for redistribution because
        ' tri.SetTriangles updates _numTriangles and may invalidate offsets.
        Dim meshLod = TryCast(_tri, BSMeshLODTriShape)
        Dim subIndex = TryCast(_tri, BSSubIndexTriShape)
        Dim oldSegments As List(Of BSGeometrySegmentData) = Nothing
        Dim oldLOD0 As Integer = 0
        Dim oldLOD1 As Integer = 0
        If subIndex IsNot Nothing AndAlso subIndex.Segments IsNot Nothing Then
            oldSegments = subIndex.Segments.ToList()
        End If
        If meshLod IsNot Nothing Then
            oldLOD0 = CInt(meshLod.LOD0Size)
            oldLOD1 = CInt(meshLod.LOD1Size)
        End If

        ' ─── BSMeshLODTriShape: tier-preserving reorder (no longer lossy) ───
        ' Classify each new triangle by which old LOD tier its source fell in, then reorder
        ' the new triangle list so all LOD0 come first, then LOD1, then LOD2.  Write the
        ' reordered triangles to the block and set LOD sizes to the bucket counts.  Triangles
        ' with cross-shape or synthetic provenance default to LOD2 (the fallback "rendered at
        ' all distances" tier).  Preserves the LOD optimization across split/merge/zap instead
        ' of collapsing everything to LOD2 (previous canonical BS-OS behaviour).
        Dim writeTris As List(Of Triangle) = triangles
        Dim newLOD0Count As Integer = 0
        Dim newLOD1Count As Integer = 0
        Dim newLOD2Count As Integer = 0
        If meshLod IsNot Nothing AndAlso provenance IsNot Nothing Then
            Dim reordered = ReorderTrianglesByLODTier(triangles, provenance, oldLOD0, oldLOD1)
            writeTris = reordered.Triangles
            newLOD0Count = reordered.LOD0Count
            newLOD1Count = reordered.LOD1Count
            newLOD2Count = reordered.LOD2Count
        End If

        _tri.SetTriangles(Version, writeTris)
        SyncDynamicIfNeeded()

        ' Redistribute count-derived metadata when caller provided provenance.  Without
        ' provenance the metadata stays as-is (likely stale — caller's responsibility).
        If provenance Is Nothing Then Return

        If meshLod IsNot Nothing Then
            meshLod.LOD0Size = CUInt(newLOD0Count)
            meshLod.LOD1Size = CUInt(newLOD1Count)
            meshLod.LOD2Size = CUInt(newLOD2Count)
            Return
        End If

        ' ─── BSSubIndexTriShape: full Segments + SubSegmentDatas redistribution ───
        ' (BSSubIndex and BSMeshLOD are mutually exclusive — a shape is either one or the
        ' other, never both.  No LOD reorder applied to BSSubIndex triangles.)
        If subIndex IsNot Nothing AndAlso oldSegments IsNot Nothing AndAlso oldSegments.Count > 0 Then
            Dim newSegments = RedistributeSegments(oldSegments, provenance, triangles.Count)
            subIndex.Segments = newSegments
            ' Align the parallel _segmentData (SSF + PerSegmentData records) so the NIF
            ' block stays internally consistent.
            AlignSubIndexSegmentData(subIndex, newSegments)
        End If
    End Sub

    ''' <summary>
    ''' Result of <see cref="ReorderTrianglesByLODTier"/>: triangles reordered into
    ''' [LOD0 tier][LOD1 tier][LOD2 tier] order, plus the count per bucket so the caller can
    ''' set the corresponding <c>LOD0Size</c>/<c>LOD1Size</c>/<c>LOD2Size</c> fields.
    ''' </summary>
    Friend Structure LODReorderResult
        Public Triangles As List(Of Triangle)
        Public LOD0Count As Integer
        Public LOD1Count As Integer
        Public LOD2Count As Integer
    End Structure

    ''' <summary>Re-agrupa los triangulos por el nivel de LOD en que caia su indice VIEJO y los emite en orden
    ''' [LOD0][LOD1][LOD2], para que los campos LOD0Size/1/2Size referencien rangos contiguos. Lo llama
    ''' <see cref="SetTriangles"/> para BSMeshLODTriShape y lo reusa NiTriShapeGeometry para BSLODTriShape.
    ''' <para>Clasificacion: fuente no sintetica de la misma shape (OldIdx &gt;= 0) va por su rango viejo;
    ''' cross-shape (donante de un merge) y sintetico van a LOD2. LOD2 es el fallback porque se dibuja a todas
    ''' las distancias: un triangulo que no se puede ubicar queda visible siempre, preservando la correccion
    ''' geometrica a costa de algo de optimizacion.</para></summary>
    Friend Shared Function ReorderTrianglesByLODTier(
            triangles As List(Of Triangle),
            provenance As TriangleRemap,
            oldLOD0Size As Integer,
            oldLOD1Size As Integer) As LODReorderResult

        Dim oldLOD0End As Integer = oldLOD0Size
        Dim oldLOD1End As Integer = oldLOD0Size + oldLOD1Size

        Dim bucket0 As New List(Of Triangle)()
        Dim bucket1 As New List(Of Triangle)()
        Dim bucket2 As New List(Of Triangle)(triangles.Count)

        For i = 0 To triangles.Count - 1
            Dim src = provenance.Sources(i)
            Dim tier As Integer = 2  ' default: cross-shape / synthetic → LOD2
            If src.Shape Is Nothing AndAlso src.OldIdx >= 0 Then
                If src.OldIdx < oldLOD0End Then
                    tier = 0
                ElseIf src.OldIdx < oldLOD1End Then
                    tier = 1
                Else
                    tier = 2
                End If
            End If
            Select Case tier
                Case 0 : bucket0.Add(triangles(i))
                Case 1 : bucket1.Add(triangles(i))
                Case Else : bucket2.Add(triangles(i))
            End Select
        Next

        Dim reordered As New List(Of Triangle)(triangles.Count)
        reordered.AddRange(bucket0)
        reordered.AddRange(bucket1)
        reordered.AddRange(bucket2)

        Return New LODReorderResult With {
            .Triangles = reordered,
            .LOD0Count = bucket0.Count,
            .LOD1Count = bucket1.Count,
            .LOD2Count = bucket2.Count
        }
    End Function

    ''' <summary>
    ''' Semantic representation of a BSSubIndexTriShape sub-segment that survives
    ''' triangle-list mutations.  Mirrors nifly's NifSubSegmentInfo (Geometry.hpp).
    ''' </summary>
    Public Class NifSubSegmentInfo
        ''' <summary>
        ''' Unique non-negative integer identifying this sub-segment among all parents
        ''' and sub-segments of the shape.  Used as a value in triParts.  Not stored in
        ''' the file.
        ''' </summary>
        Public Property PartID As Integer = 0
        Public Property UserSlotID As UInteger = 0
        Public Property Material As UInteger = &HFFFFFFFFUI
        Public Property ExtraData As New List(Of Single)
    End Class

    ''' <summary>
    ''' Semantic representation of a BSSubIndexTriShape parent segment.  Mirrors nifly's
    ''' NifSegmentInfo (Geometry.hpp).
    ''' </summary>
    Public Class NifSegmentInfo
        Public Property PartID As Integer = 0
        Public Property Subs As New List(Of NifSubSegmentInfo)
    End Class

    ''' <summary>
    ''' Semantic representation of an entire BSSubIndexTriShape segmentation.  Mirrors
    ''' nifly's NifSegmentationInfo (Geometry.hpp).  The intent: extract segmentation
    ''' as semantic data with stable per-triangle partID assignments, mutate triangles
    ''' arbitrarily (split/merge/zap), then re-apply the segmentation by passing the new
    ''' triParts mapping.  Identical contract to nifly so cross-app behavior matches.
    ''' </summary>
    Public Class NifSegmentationInfo
        Public Property Segs As New List(Of NifSegmentInfo)
        Public Property SsfFile As String = ""
    End Class

    ''' <summary>
    ''' Result of <see cref="GetSegmentation(IShapeGeometry)"/>: semantic segmentation
    ''' info paired with the per-triangle partition map.  Returned as a record so callers
    ''' don't have to deal with VB.NET ByRef-Out parameter idioms.
    ''' </summary>
    Public Structure SegmentationSnapshot
        Public Info As NifSegmentationInfo
        Public TriParts As List(Of Integer)

        ''' <summary>True when the source shape had no segmentation data
        ''' (non-BSSubIndex, or BSSubIndex with zero parent segments).</summary>
        Public ReadOnly Property IsEmpty As Boolean
            Get
                Return Info Is Nothing OrElse Info.Segs.Count = 0
            End Get
        End Property
    End Structure

    ''' <summary>
    ''' Adapter-friendly extraction of BSSubIndexTriShape segmentation as semantic info +
    ''' per-triangle partID assignments.  Returns an empty snapshot if the shape isn't
    ''' BSSubIndex (NiTriShape, plain BSTriShape, BSMeshLOD without dismember).
    ''' </summary>
    Public Shared Function GetSegmentation(geom As IShapeGeometry) As SegmentationSnapshot
        Dim subIndex = TryCast(geom?.BackingShape, BSSubIndexTriShape)
        If subIndex Is Nothing Then
            Return New SegmentationSnapshot With {
                .Info = New NifSegmentationInfo(),
                .TriParts = New List(Of Integer)()
            }
        End If
        Return GetSegmentation(subIndex)
    End Function

    ''' <summary>
    ''' Adapter-friendly application of segmentation info + triParts to a shape.  No-op if
    ''' the shape isn't BSSubIndex.  Mutates Segments + SegmentData atomically — see the
    ''' BSSubIndexTriShape overload below for the full algorithm.
    ''' </summary>
    Public Shared Sub SetSegmentation(geom As IShapeGeometry,
                                       inf As NifSegmentationInfo,
                                       inTriParts As List(Of Integer))
        Dim subIndex = TryCast(geom?.BackingShape, BSSubIndexTriShape)
        If subIndex Is Nothing Then Return
        SetSegmentation(subIndex, inf, inTriParts, geom.Version)
    End Sub

    ''' <summary>Extrae la segmentacion de un BSSubIndexTriShape como info semantica + asignacion de partID por
    ''' triangulo. Replica linea por linea BSSubIndexTriShape::GetSegmentation de BS-OS.
    ''' <para>Camina Segments[] en orden: por cada segmento padre puebla triParts de sus triangulos con un
    ''' partID fresco y despues hace lo mismo con cada sub-segmento. arrayIndex sigue la posicion en el array
    ''' plano PerSegmentData (slot del padre + slots hijos) para poder traer userSlotID / material /
    ''' extraData.</para></summary>
    Public Shared Function GetSegmentation(subIndex As BSSubIndexTriShape) As SegmentationSnapshot
        Dim result As New SegmentationSnapshot With {
            .Info = New NifSegmentationInfo(),
            .TriParts = New List(Of Integer)()
        }

        Dim sd As BSGeometrySegmentSharedData = subIndex.SegmentData
        If sd.SSFFile IsNot Nothing Then result.Info.SsfFile = If(sd.SSFFile.Content, "")

        Dim segments = subIndex.Segments
        If segments IsNot Nothing Then
            For si = 0 To segments.Count - 1
                result.Info.Segs.Add(New NifSegmentInfo())
            Next
        End If

        Dim numTris As Integer = subIndex.TriangleCount
        result.TriParts.Capacity = numTris
        For k = 0 To numTris - 1 : result.TriParts.Add(-1) : Next

        If segments Is Nothing Then Return result

        Dim partID As Integer = 0
        Dim arrayIndex As Integer = 0

        For si = 0 To segments.Count - 1
            Dim seg = segments(si)
            Dim startIndex As Integer = CInt(seg.StartIndex \ 3UI)
            Dim endIndex As Integer = Math.Min(numTris, startIndex + CInt(seg.NumPrimitives))

            For id = startIndex To endIndex - 1
                result.TriParts(id) = partID
            Next

            result.Info.Segs(si).PartID = partID
            partID += 1

            Dim subs = seg.SubSegment
            If subs IsNot Nothing AndAlso subs.Count > 0 Then
                For j = 0 To subs.Count - 1
                    Dim sub_ = subs(j)
                    startIndex = CInt(sub_.StartIndex \ 3UI)
                    endIndex = Math.Min(numTris, startIndex + CInt(sub_.NumPrimitives))
                    For id = startIndex To endIndex - 1
                        result.TriParts(id) = partID
                    Next

                    Dim subInfo As New NifSubSegmentInfo() With {.PartID = partID}
                    partID += 1
                    arrayIndex += 1

                    ' Pull metadata from PerSegmentData at arrayIndex.  BS-OS
                    ' Geometry.cpp reads at arrayIndex (post-increment); we
                    ' replicate exactly.  If PerSegmentData is malformed (size inconsistent
                    ' with parent+child layout) the next line throws on bounds — corrupt
                    ' input must surface, not be hidden.
                    Dim rec = sd.PerSegmentData(arrayIndex)
                    ' BS-OS clamps userSlotID < 30 to 0 on read (Geometry.cpp).
                    ' Replicate the same clamp so round-trips preserve canonical values.
                    subInfo.UserSlotID = If(rec.UserIndex < 30UI, 0UI, rec.UserIndex)
                    subInfo.Material = rec.BoneID
                    If rec.CutOffsets IsNot Nothing Then
                        subInfo.ExtraData = New List(Of Single)(rec.CutOffsets)
                    End If
                    result.Info.Segs(si).Subs.Add(subInfo)
                Next
            End If
            arrayIndex += 1
        Next

        Return result
    End Function

    ''' <summary>Biped objects occupied by a BSSubIndexTriShape's segmentation. The "biped object"
    ''' (the slot index that drives head-part/headwear occlusion, like Skyrim's body part types) is
    ''' <c>ps.UserIndex</c> for each <c>PerSegmentData</c> record whose <c>BoneID != 0xFFFFFFFF</c>
    ''' (when BoneID IS 0xFFFFFFFF the UserIndex instead points at a parent segment, per nif.xml
    ''' BSGeometryPerSegmentSharedData). Returns an empty set if the shape has no segment data.
    ''' Pure read — no mutation. Shared by the render-path occlusion (MainForm.CandidateBiped30Only)
    ''' and the offline bake (FaceGenBuilder) so both compute the same biped slot footprint.</summary>
    Public Shared Function GetBipedObjects(subIndex As BSSubIndexTriShape) As HashSet(Of UInteger)
        Dim result As New HashSet(Of UInteger)()
        If subIndex Is Nothing Then Return result
        Dim sd As BSGeometrySegmentSharedData = subIndex.SegmentData
        If sd.PerSegmentData Is Nothing Then Return result
        For Each ps In sd.PerSegmentData
            If ps.BoneID <> &HFFFFFFFFUI Then result.Add(ps.UserIndex)
        Next
        Return result
    End Function

    ''' <summary>Arma los dos conjuntos de vertices de las particiones de pelo del FaceGen en UN solo recorrido:
    ''' <paramref name="v30"/> = vertices tocados por un sub-segmento biped-30 (Hair Top) y
    ''' <paramref name="v31"/> = por uno biped-31 (Hair Long). Los del anillo de borde aparecen en LOS DOS, y
    ''' los callers restan un conjunto del otro para descartarlo y no rasgar ninguna particion.
    ''' <para>Derivacion identica a <see cref="GetSegmentation(BSSubIndexTriShape)"/>: mapa partID -> UserSlotID
    ''' sobre cada sub-segmento y ruteo de los 3 vertices de cada triangulo segun ese slot. False (ambos
    ''' vacios) si la shape no tiene segmentacion o no es BSSubIndex. Lectura pura.</para></summary>
    ''' <param name="bitTop">Bit del PRIMER slot del canal de pelo de la raza (B) y
    ''' <paramref name="bitLong"/> el del segundo (B+1), en la convención bit i = biped 30+i. ⛔ Acá estaban
    ''' los slots 30 y 31 escritos a mano, que sólo son el canal de las razas con B=0: medido sobre los 115
    ''' RACE del load order de Fallout, B vale 1 en 31 razas (canal {31,32}) y −1 en 73. Los bits los
    ''' resuelve <c>RaceUtil.RaceHairFirstBit</c>/<c>RaceHairSecondBit</c>, que es la sede.</param>
    Private Shared Function BuildHairPartitionVertexSets(subIndex As BSSubIndexTriShape,
                                                         bitTop As UInteger, bitLong As UInteger,
                                                         ByRef v30 As HashSet(Of Integer),
                                                         ByRef v31 As HashSet(Of Integer)) As Boolean
        v30 = New HashSet(Of Integer)()
        v31 = New HashSet(Of Integer)()
        If subIndex Is Nothing Then Return False

        Dim snap = GetSegmentation(subIndex)
        If snap.IsEmpty Then Return False

        ' partID → UserSlotID. Only sub-segments carry a biped UserSlotID; parent segments do not
        ' (their partID maps to no biped slot). Triangles assigned to a parent partID therefore fall
        ' into neither set and are ignored, which is correct — they are not part of the 30/31 split.
        Dim partToSlot As New Dictionary(Of Integer, UInteger)()
        For Each seg In snap.Info.Segs
            For Each sub_ In seg.Subs
                partToSlot(sub_.PartID) = sub_.UserSlotID
            Next
        Next

        Dim tris = subIndex.Triangles
        If tris Is Nothing Then Return False

        Dim n As Integer = Math.Min(snap.TriParts.Count, tris.Count)
        For ti = 0 To n - 1
            Dim pid As Integer = snap.TriParts(ti)
            Dim slot As UInteger
            If pid < 0 OrElse Not partToSlot.TryGetValue(pid, slot) Then Continue For
            If slot < 30UI OrElse slot > 61UI Then Continue For
            Dim bit As UInteger = 1UI << CInt(slot - 30UI)
            If bit <> bitTop AndAlso bit <> bitLong Then Continue For
            Dim t = tris(ti)
            Dim target = If(bit = bitTop, v30, v31)
            target.Add(CInt(t.V1))
            target.Add(CInt(t.V2))
            target.Add(CInt(t.V3))
        Next
        Return True
    End Function

    ''' <summary>Vertices de la particion "top" del pelo que NO comparte con la "long", o sea
    ''' <c>v(biped30) - v(biped31)</c>. El render/export lo usa para zapear solo la corona cuando el headwear
    ''' cubre el slot 30 pero no el 31: una gorra tapa la corona y las melenas siguen a la vista. Restar el
    ''' conjunto de 31 conserva el anillo de borde compartido, asi que la malla larga no se rasga.
    ''' <para>Es propiedad estable de la segmentacion (no depende de pose ni morph): el caller DEBERIA cachearlo
    ''' por shape. Conjunto vacio si no hay segmentacion, no hay particion 30 o no es BSSubIndex.</para></summary>
    Public Shared Function GetTopOnlyVertexIndices(subIndex As BSSubIndexTriShape,
                                                  bitTop As UInteger, bitLong As UInteger) As HashSet(Of Integer)
        Dim v30 As HashSet(Of Integer) = Nothing
        Dim v31 As HashSet(Of Integer) = Nothing
        BuildHairPartitionVertexSets(subIndex, bitTop, bitLong, v30, v31)
        ' v30 − v31: drop the shared border ring so the long partition stays watertight.
        v30.ExceptWith(v31)
        Return v30
    End Function

    ''' <summary>Espejo de <see cref="GetTopOnlyVertexIndices(BSSubIndexTriShape)"/>: los vertices de la
    ''' particion "long" que no comparte con la "top", <c>v(biped31) - v(biped30)</c>. Se usa para zapear solo
    ''' las melenas del HAIRLINE (extra HNAM) cuando el headwear cubre el slot 30 y no el 31: el hairline es el
    ''' complemento inverso del principal, asi que bajo una gorra se esconde su parte larga y su borde de frente
    ''' sigue visible. Restar el conjunto de 30 mantiene el anillo compartido y la particion top estanca.
    ''' <para>Propiedad estable de la segmentacion: el caller DEBERIA cachearlo por shape. Vacio si no hay
    ''' segmentacion, no hay particion 31 o no es BSSubIndex.</para></summary>
    Public Shared Function GetLongOnlyVertexIndices(subIndex As BSSubIndexTriShape,
                                                   bitTop As UInteger, bitLong As UInteger) As HashSet(Of Integer)
        Dim v30 As HashSet(Of Integer) = Nothing
        Dim v31 As HashSet(Of Integer) = Nothing
        BuildHairPartitionVertexSets(subIndex, bitTop, bitLong, v30, v31)
        ' v31 − v30: drop the shared border ring so the top partition stays watertight.
        v31.ExceptWith(v30)
        Return v31
    End Function

    ''' <summary>Huella de biped object por triangulo: <c>result(ti)</c> es el slot biped (el UserSlotID del
    ''' sub-segmento al que pertenece el triangulo) o <b>-1</b> cuando su particion es un segmento PADRE (los
    ''' padres no llevan slot) o la shape no tiene segmentacion. El largo es TriangleCount y todo triangulo
    ''' pasado TriParts.Count queda en -1.
    ''' <para>Derivacion identica a <see cref="BuildHairPartitionVertexSets"/>: mapa partID -> UserSlotID sobre
    ''' los sub-segmentos (solo ellos lo llevan) y luego el partID de cada triangulo. Totalmente general sobre
    ''' biped objects: ningun numero de slot esta hardcodeado, salen del record. Lectura pura y estable, asi que
    ''' los callers PUEDEN cachearla por shape; alimenta el filtro de oclusion per-segmento del render.</para></summary>
    Public Shared Function GetTriangleBipedObjects(subIndex As BSSubIndexTriShape) As Integer()
        If subIndex Is Nothing Then Return Array.Empty(Of Integer)()

        Dim snap = GetSegmentation(subIndex)
        If snap.IsEmpty Then Return Array.Empty(Of Integer)()

        Dim triCount As Integer = subIndex.TriangleCount
        If triCount <= 0 Then Return Array.Empty(Of Integer)()

        ' partID → UserSlotID. Only sub-segments carry a biped UserSlotID; parent segments do not,
        ' so triangles assigned to a parent partID stay -1 (no sub-segment biped slot).
        Dim partToSlot As New Dictionary(Of Integer, UInteger)()
        For Each seg In snap.Info.Segs
            For Each sub_ In seg.Subs
                partToSlot(sub_.PartID) = sub_.UserSlotID
            Next
        Next

        Dim result(triCount - 1) As Integer
        For ti = 0 To triCount - 1
            result(ti) = -1
        Next

        Dim n As Integer = Math.Min(snap.TriParts.Count, triCount)
        For ti = 0 To n - 1
            Dim pid As Integer = snap.TriParts(ti)
            Dim slot As UInteger
            If pid >= 0 AndAlso partToSlot.TryGetValue(pid, slot) Then
                result(ti) = CInt(slot)
            End If
        Next
        Return result
    End Function

    ''' <summary>Oclusion per-segmento, fiel al resolver <c>Fallout4.exe 0x14035E3B0</c>: <c>result(ti)</c>
    ''' es True (oculto) cuando el motor resuelve como oculto el tag del sub-segmento de ese triangulo. Un
    ''' triangulo cuyo segmento no lleva slot (padre, o sin segmentacion) nunca se oculta.
    ''' <para>Convencion de <paramref name="slotsQueOcultan"/>: <b>bit (N-30) = slot biped N</b>, la MISMA que
    ''' el formato de biped objects. Los biped objects van de 30 a 61, asi
    ''' que solo esos pueden ocultar; un slot fuera de rango (incluido el -1) deja el triangulo visible.</para>
    ''' <para>Rango N+100 (130..161), la "variante ocupada": el motor cambia a la geometria con-item de un
    ''' segmento cuando el slot base esta ocupado. Ese triangulo es el INVERSO del base: se MUESTRA solo
    ''' cuando su slot base esta cubierto y se oculta si no. Es el swap del antebrazo del Pipboy, y el motor
    ''' lo aplica a UN SOLO tag — ver <paramref name="occluderSlotBit"/>.</para>
    ''' <para>Lectura pura; el resultado es funcion de (segmentacion, slotsQueOcultan, occluderSlotBit,
    ''' occluderConDispositivo), asi que se puede cachear por esa tupla.</para></summary>
    ''' <param name="occluderSlotBit">Bit (N−30) del biped slot que la RACE del actor declara como occluder
    ''' (Fallout 4: <c>RACE.DATA</c> "Pipboy Biped Object" → <c>race+0x200</c>, leido por
    ''' <c>0x1404FCEC0</c>). Gobierna las dos ramas que el motor reserva para ese slot y NADA MAS:
    ''' <list type="number">
    ''' <item>la rama occluder de <c>0x14035E4F1</c> —que corre ANTES del self-exclude de
    ''' <c>0x14035E540</c>—, que saca a ese slot de la comparacion de clave de cobertura y lo resuelve con
    ''' el estado de <paramref name="occluderConDispositivo"/>;</item>
    ''' <item>el swap del post-loop <c>0x14035E65C</c>, que busca EXACTAMENTE el tag
    ''' <c>occluder+130</c> y le da el estado complementario. El resto de la banda 130-161 el motor NO LA
    ''' TOCA: en el loop principal cae en <c>0x14035E626</c>, no matchea 100-102 y sale sin llamar a ningun
    ''' setter, o sea que se queda visible.</item>
    ''' </list>
    ''' 0 = la raza no declara occluder (valor −1 en el archivo, el caso de 97 de las 115 razas del load
    ''' order medido) ⇒ no hay rama occluder y la banda 130-161 queda intacta, igual que el motor cuando
    ''' <c>0x14035E65C</c> se saltea por <c>occluderSlotIdx == -1</c>. ⛔ NO es la constante 60: 3 razas
    ''' vanilla (FeralGhoul y variantes) declaran 0 ⇒ biped slot 30.</param>
    ''' <param name="occluderConDispositivo">Estado del slot occluder, que el motor calcula UNA vez por
    ''' actor y NO saca de ninguna máscara de cobertura:
    ''' <code>
    ''' 0x14035E418  xor bpl, bpl                 ; el estado arranca en 0
    ''' 0x14035E45E  cmp eax, r14d / je           ; D == -1  -> no hay rama occluder
    ''' 0x14035E46E  mov rcx, [rdx+rdi+0x10]      ; table[D]+0x10
    ''' 0x14035E473  cmp [rdx+rdi+0x28], rcx      ; table[D]+0x28
    ''' 0x14035E478  mov    ecx, 1
    ''' 0x14035E47D  cmovne ebp, ecx              ; distintos -> estado = 1
    ''' </code>
    ''' <c>+0x28</c> es el ARMA y <c>+0x10</c> es el ARMO, pero el writer <c>0x1403597E0</c> escribe el ARMO
    ''' en UN SOLO slot: barre ascendente (<c>0x1403599D4 xor esi,esi</c> … <c>0x140359B38 cmp esi,0x20</c>)
    ''' y el one-shot <c>0x1403599CA xor bl,bl</c> / <c>0x140359B15 mov bl,1</c> se consume en el PRIMER slot
    ''' que el ARMA ganó y el ARMO también declara. ⇒ True ⟺ el ganador del slot occluder registró SU ARMO
    ''' ahí, o sea <c>D = min(ARMO.BOD2 ∩ ARMA.BOD2 ∩ ganados)</c>. Slot vacío ⇒ los dos punteros nulos ⇒
    ''' iguales ⇒ False.
    ''' <para>⛔ NO es identidad contra los default objects del Pipboy: el resolver no consulta ningún DFOB.
    ''' La ley es estructural y resuelve sola el caso del uniforme que declara el 60 de incidente (su primer
    ''' slot compartido es el 33, así que en el 60 queda el ARMA ⇒ antebrazo visible).</para></param>
    Public Shared Function ComputeHiddenTriangles(subIndex As BSSubIndexTriShape, slotsQueOcultan As UInteger,
                                                  occluderSlotBit As UInteger,
                                                  occluderConDispositivo As Boolean) As Boolean()
        Dim tb = GetTriangleBipedObjects(subIndex)
        If tb.Length = 0 Then Return Array.Empty(Of Boolean)()

        Dim result(tb.Length - 1) As Boolean
        For ti = 0 To tb.Length - 1
            result(ti) = SegmentoOculto(tb(ti), slotsQueOcultan, occluderSlotBit, occluderConDispositivo)
        Next
        Return result
    End Function

    ''' <summary>⭐ LA decision, por UN segmento: ¿queda oculto el triangulo tagueado con el biped object
    ''' <paramref name="b"/>? Es el cuerpo del resolver <c>Fallout4.exe 0x14035E3B0</c>, extraido de
    ''' <see cref="ComputeHiddenTriangles"/> para que la LEY se pueda ejercer sobre cualquier tag sin
    ''' depender de que exista una malla con ese tag en el disco. La version de array de arriba es
    ''' plomeria: lee los tags del NIF y llama a esta.
    ''' <para>El motor arranca con el segmento en <b>HIDE</b> (<c>xor dil,dil</c> @0x14035E4EE) y lo enciende
    ''' por una de tres ramas: la occluder (<c>0x14035E4F1</c>), el self-exclude del slot al que la malla
    ''' esta adjunta (<c>0x14035E54F mov dil,1</c>) y la clave de cobertura (<c>0x14035E595 _stricmp</c> +
    ''' <c>0x14035E5A6 cmove edi,eax</c>). Las dos ultimas dan la MISMA respuesta —visible ⟺ el slot lo
    ''' ocupa un modelo con el mismo path que el mio— asi que aca son una sola.</para>
    ''' <para>⛔ NO se modelan dos terminos que en el motor solo pueden OCULTAR, nunca mostrar, y que en
    ''' una preview estatica no existen: el gate del BOD2 de la RAZA (<c>0x14035E515-0x14035E53E</c>,
    ''' detras de un bool que el writer calcula contra un singleton en <c>0x140D5CF40</c>, y que con
    ''' <c>HumanRace</c> = {33,34,35,42,43,51,59,60,61} borraria el pelo y las mascaras) y el de estado de
    ''' desmembramiento (<c>0x14035E5DE-0x14035E5F9</c> -> <c>0x140C880A0</c>).</para></summary>
    Public Shared Function SegmentoOculto(b As Integer, slotsQueOcultan As UInteger,
                                          occluderSlotBit As UInteger,
                                          occluderConDispositivo As Boolean) As Boolean
        If b >= 30 AndAlso b <= 61 Then
            Dim bit As UInteger = 1UI << (b - 30)
            If occluderSlotBit <> 0UI AndAlso bit = occluderSlotBit Then
                ' Rama occluder (0x14035E4F1, ANTES del self-exclude de 0x14035E540): NO mira la máscara de
                ' cobertura. Sale del estado descrito en occluderConDispositivo, y el visible es su
                ' complemento (0x14035E507 movzx edi,[rsp+0x20] / 0x14035E50C xor dil,1).
                Return occluderConDispositivo
            End If
            ' Self-exclude (0x14035E54F mov dil,1) y clave de cobertura (0x14035E595 _stricmp +
            ' 0x14035E5A6 cmove edi,eax) son la MISMA respuesta: visible ⟺ el slot lo ocupa un modelo con
            ' MI mismo path. El self-exclude queda subsumido por construcción —la malla adjunta en el slot S
            ' se cargó desde table[S]+0x30, así que S la tiene a ella de dueña—, y las dos causas de HIDE
            ' (slot de otro modelo, y slot VACÍO por 0x14035E563 cmp [rcx+r8+0x30],r12 + je) las resuelve el
            ' productor de la máscara, NpcMeshCollector.SlotsCubiertosPorOtroModelo.
            Return (slotsQueOcultan And bit) <> 0UI
        ElseIf occluderSlotBit <> 0UI AndAlso b >= 130 AndAlso b <= 161 AndAlso
               (1UI << (BipedSlots.FoldPartitionBodyPart(b) - 30)) = occluderSlotBit Then
            ' Swap del post-loop: 0x14035E66F add r8d,0x82 arma el tag EXACTO `occluder+130` y
            ' 0x14035E679 call 0x1416C3860 lo busca; 0x14035E6A4 cmp [rsp+0x20],r12b le da el estado
            ' EXACTAMENTE complementario al del `occluder+30` de arriba. El plegado a slot base sale de la
            ' ley unica (BipedSlots.FoldPartitionBodyPart); el guard 130..161 de la izquierda es el mismo
            ' rango que esa ley pliega, y esta para que el `-30` nunca corra sobre un valor sin plegar.
            Return Not occluderConDispositivo
        Else
            ' Todo lo demas queda visible. Incluye el RESTO de la banda 130-161 (el motor no la toca: en el
            ' loop principal cae en 0x14035E626, no matchea 100-102 y sale sin llamar a ningun setter) y los
            ' tags 100-102. Esos el motor SI los oculta en la puesta: caen en 0x14035E626..0x14035E62C y quedan
            ' crudo 0 + ocultar (0x14035E63A, 0x14035E64B; s5\fo4_suelta\fo4_suelta_re.md 10.3), y con un hijo
            ' oculto se oculta tambien su padre (0x1416C3538..0x1416C3595). La app NO los oculta aca: en NPC
            ' Manager los gobierna la casilla "Render gore" (NpcRenderHost.ApplyRenderToggleVisibility, la
            ' clasificacion por forma de ShapeMeatcapClassifier: la forma ENTERA, con 100 / 102 / 103 como
            ' Tentative). Esa diferencia con la ley de la puesta (sub-segmento contra forma entera, y el 103 que
            ' el resolver no toca) queda para el coordinador (S5 F4, informe_s5f4.md 7). En una pieza suelta el
            ' motor no oculta ningun tag (fo4_suelta_re 1.3), y ahi esta funcion ni corre (SegmentVisibilityLaw).
            Return False
        End If
    End Function

    ''' <summary>S5 F4.4 / F4.5 (plan 6 F4; s5\fo4_suelta\fo4_suelta_re.md 1.1-1.3): the triangles of <paramref name="subIndex"/> that
    ''' NO range of Fallout 4's draw covers with every entry of its segment data visible (state byte 0) - the loose piece's law, and the part
    ''' of the worn one the triangle tags do not reach. <c>result(ti)</c> = True: data triangle <c>ti</c> is outside.
    ''' <list type="number">
    ''' <item>LinkObject (slot 28, 0x1417E6350, the load's end): over EVERY flat entry (segments and sub-segments, [+0x30] = Total;
    ''' 0x1417E6375..63B7), when Start + 3 NumPrimitives exceeds 3 x the shape's triangles (0x1417E637D lea r11d,[rax+rax*2]),
    ''' NumPrimitives -= (the excess) / 3 (0x1417E639E..63AD: unsigned, mul 0xAAAAAAAB, shr 1).</item>
    ''' <item>The ranges (0x1416C3E40): for each segment k of the NumSegments ([+0x2C], 0x1416C3E70..3F09) its flat index - the shared
    ''' data's ArrayIndices[k] (nif.xml "Segment Starts"; [+0x10]+0x18, 0x1416C3EA2..3EB1) or k without shared data (0x1416C3EB6); the
    ''' compare with [+0x38] (0x1416C3E90..3E9A) maps k = 0 to 0, a no-op: the six creators write 0 there (fo4_suelta_re 5.4). An entry
    ''' with state 0 and NumPrimitives != 0 adds (Start, NumPrimitives) (0x1416C3EC2..3EDB -&gt; 0x1416C3FE0); otherwise its children
    ''' flat index + 1 .. + its fourth dword (NumSubSegments; 0x1416C3EE2..3F00) go through 0x1416C3F60, the same rule, recursive
    ''' (0x1416C3F73..3FC0). A sub-segment's fourth dword is the file's "Unused" (nif.xml): read as the engine reads it.</item>
    ''' <item>0x1416C3FE0 merges the ranges that touch (min start, max end in triangles, 0x1416C4020..4134): the covered set is their
    ''' union. The draw then gives DrawIndexed (Start, 3 NumPrimitives) per range (0x142222EFD..2F2C): data triangle t is covered by a range
    ''' when Start / 3 &lt;= t &lt; Start / 3 + NumPrimitives. A Start not a multiple of 3 (0 in the corpus, fo4_suelta_re 3) makes the engine
    ''' draw index triplets that straddle two triangles of the file, which no per-triangle mask holds: it is read as Start / 3 (declared).</item>
    ''' </list>
    ''' No segment data (no entry) or no range: every triangle is outside - the draw "sin rangos no dibuja nada" (0x142222EB9..EC1 -&gt;
    ''' 0x142222FF0). The exception of the whole-shape draw (VATS_Target) is <see cref="Fo4DrawsWholeShape"/>'s, applied by the caller.</summary>
    Public Shared Function OutsideSegmentTriangles(subIndex As BSSubIndexTriShape) As Boolean()
        Return UncoveredTriangles(subIndex, Nothing)
    End Function

    ''' <summary>S5 F7f (task 3, D-S5-9; out\s5f7d\diseno_t3.md): the walk of 0x1416C3E40 / 0x1416C3F60 (OutsideSegmentTriangles' points 1-3)
    ''' with the state byte of each flat entry: <paramref name="oculta"/>(j) True = entry j's state is not 0 (its hide counter [+0x10],
    ''' 0x1416C3538), Nothing = every entry 0 (the loose piece's). An entry with state 0 and NumPrimitives != 0 gives its range; otherwise
    ''' (hidden, or without primitives) its children through 0x1416C3F60 with the same rule (0x1416C3EC2..3F00, 0x1416C3F73..3FC0).</summary>
    Private Shared Function UncoveredTriangles(subIndex As BSSubIndexTriShape, oculta As Boolean()) As Boolean()
        If subIndex Is Nothing Then Return Array.Empty(Of Boolean)()
        Dim tris As Integer = subIndex.TriangleCount
        If tris <= 0 Then Return Array.Empty(Of Boolean)()
        ' The flat entries in file order (each segment, then its sub-segments): Start, NumPrimitives, the fourth dword (children).
        Dim st As New List(Of UInteger), np As New List(Of UInteger), nk As New List(Of UInteger), deSegmento As New List(Of Integer)
        If subIndex.Segments IsNot Nothing Then
            For k = 0 To subIndex.Segments.Count - 1
                Dim s = subIndex.Segments(k)
                deSegmento.Add(st.Count)
                st.Add(s.StartIndex) : np.Add(s.NumPrimitives) : nk.Add(s.NumSubSegments)
                If s.SubSegment IsNot Nothing Then
                    For Each ss In s.SubSegment
                        st.Add(ss.StartIndex) : np.Add(ss.NumPrimitives) : nk.Add(ss.Unused)
                    Next
                End If
            Next
        End If
        ' LinkObject's clip of every flat entry (unsigned 32-bit arithmetic, as the exe).
        Dim limite As UInteger = CUInt(3L * tris And &HFFFFFFFFL)
        For j = 0 To st.Count - 1
            Dim fin As UInteger = CUInt((CLng(np(j)) * 3L + st(j)) And &HFFFFFFFFL)
            If fin > limite Then np(j) = CUInt((CLng(np(j)) - (CLng(fin - limite) \ 3L)) And &HFFFFFFFFL)
        Next
        Dim result(tris - 1) As Boolean
        For ti = 0 To tris - 1 : result(ti) = True : Next
        Dim cubrir = Sub(j As Integer)
                         Dim t0 As Long = st(j) \ 3UI
                         Dim t1 As Long = Math.Min(CLng(tris), t0 + np(j))
                         For t = t0 To t1 - 1 : result(CInt(t)) = False : Next
                     End Sub
        Dim visitar As Action(Of Integer) = Nothing
        visitar = Sub(j As Integer)
                      If j < 0 OrElse j >= st.Count Then Return
                      Dim estadoCero = oculta Is Nothing OrElse j >= oculta.Length OrElse Not oculta(j)
                      If estadoCero AndAlso np(j) <> 0UI Then cubrir(j) : Return
                      Dim n = CLng(nk(j))
                      For c As Long = j + 1 To Math.Min(CLng(st.Count) - 1, j + n)
                          visitar(CInt(c))
                      Next
                  End Sub
        ' The shared data exists in the file only when NumSegments &lt; TotalSegments (BSSubIndexTriShape.Sync); without it the struct has
        ' no ArrayIndices (the engine's [+0x10] null).
        Dim indices = subIndex.SegmentData.SegmentStarts
        Dim conCompartidos = indices IsNot Nothing AndAlso indices.Count > 0
        For k = 0 To deSegmento.Count - 1
            ' The shared data's ArrayIndices[k]; without it, k (0x1416C3EB6). An index past the flat array is not a range (the engine
            ' would read past it; 0 in the corpus).
            Dim j As Long = If(conCompartidos AndAlso k < indices.Count, CLng(indices(k)), CLng(k))
            If j < st.Count Then visitar(CInt(j))
        Next
        Return result
    End Function

    ''' <summary>S5 F7f (task 3, user decision D-S5-9 of 22-nov-2026; out\s5f7d\diseno_t3.md 1-2, the law 0x1416C34B0 in
    ''' impl\scripts\s5f7c\t3_seg.txt): the triangles of <paramref name="subIndex"/> worn the game does not draw because a hidden
    ''' sub-segment hides its PARENT segment, which then draws only the ranges of its visible sub-segments (0x1416C3E40: a hidden entry
    ''' walks its children) - the parent's triangles no visible child covers. The state of each flat entry, as the worn resolver 0x14035E3B0
    ''' leaves it: a sub-segment hidden by its UserSlotID (SegmentoOculto, the decision ComputeHiddenTriangles reads; the resolver hides only
    ''' tagged entries, the sub-segments: GetTriangleBipedObjects); 0x1416C34B0 adds 1 to the entry's counter (0x1416C3538) and, for a
    ''' sub-segment (r8d != 0xFF, 0x1416C354C) whose parent's counter is 0 (0x1416C3579..3585), calls itself on the parent with r8d = 0xFF,
    ''' r9b = 0 (0x1416C3587..3595): the parent hidden, its sub-segments not walked. The result excludes the triangles already hidden by their
    ''' own tag (ComputeHiddenTriangles) and the ones outside every segment (OutsideSegmentTriangles, listed apart): True = a parent's triangle
    ''' no visible sub-segment covers. Gore tags 100..102 stay out (SegmentoOculto returns False for them: user decision D-S5-7, "Render gore"
    ''' governs the whole shape). Nothing in it: an empty array.</summary>
    Public Shared Function WornParentUncoveredTriangles(subIndex As BSSubIndexTriShape, slotsQueOcultan As UInteger,
                                                        occluderSlotBit As UInteger, occluderConDispositivo As Boolean) As Boolean()
        If subIndex Is Nothing OrElse subIndex.TriangleCount <= 0 OrElse subIndex.Segments Is Nothing Then Return Array.Empty(Of Boolean)()
        Dim snap = GetSegmentation(subIndex)
        If snap.IsEmpty Then Return Array.Empty(Of Boolean)()
        ' The flat entries in file order (as UncoveredTriangles builds them): each segment, then its sub-segments.
        Dim oculta As New List(Of Boolean)
        Dim alguna = False
        For k = 0 To subIndex.Segments.Count - 1
            Dim s = subIndex.Segments(k)
            Dim padre = oculta.Count
            oculta.Add(False)
            If s.SubSegment Is Nothing Then Continue For
            Dim subs = If(k < snap.Info.Segs.Count, snap.Info.Segs(k).Subs, Nothing)
            For i = 0 To s.SubSegment.Count - 1
                Dim slot = If(subs IsNot Nothing AndAlso i < subs.Count, CInt(subs(i).UserSlotID), -1)
                Dim h = slot >= 0 AndAlso SegmentoOculto(slot, slotsQueOcultan, occluderSlotBit, occluderConDispositivo)
                oculta.Add(h)
                If h Then
                    alguna = True
#If DEBUG Then
                    ' ShadowGate --fo4-outside-segments / ParityGate hidden-segments-source directed mutant: the parent not hidden (the law
                    ' before task 3).
                    If Fo4GBufferConstants.GateMutantOn("parent-segment-drawn") Then Continue For
#End If
                    oculta(padre) = True                                     ' 0x1416C3579..3595
                End If
            Next
        Next
        If Not alguna Then Return Array.Empty(Of Boolean)()
        Dim sinCubrir = UncoveredTriangles(subIndex, oculta.ToArray())
        Dim fuera = OutsideSegmentTriangles(subIndex)
        Dim porTag = ComputeHiddenTriangles(subIndex, slotsQueOcultan, occluderSlotBit, occluderConDispositivo)
        Dim r(sinCubrir.Length - 1) As Boolean
        Dim n = 0
        For ti = 0 To r.Length - 1
            r(ti) = sinCubrir(ti) AndAlso Not (ti < fuera.Length AndAlso fuera(ti)) AndAlso Not (ti < porTag.Length AndAlso porTag(ti))
            If r(ti) Then n += 1
        Next
        Return If(n = 0, Array.Empty(Of Boolean)(), r)
    End Function

    ''' <summary>S5 F4.4 / F4.5: Fallout 4 draws the WHOLE shape, ignoring its ranges (0x142222F30: 3 x [geo+0x160] indices), when the
    ''' shader property's flags qword [prop+0x30] has bit 52 = F4SPF2 bit 20 VATS_Target (0x142222E78..E8D) and the global state
    ''' [0x143E5DEE8] is outside 0x21..0x24 (0x142222E8F..E9B). That state is written only by the leaf 0x142182650 (0x142182659, full scan
    ''' of .text with and without .pdata: impl\out\s5f4\re\vats_global_scan.txt); its callers set 0x21..0x24 only around the highlight
    ''' passes (VATS / workshop: 0x14037A3FA 0x21, 0x14037A7EC 0x22, 0x14037A32A 0x23, the accumulator's 0x24 at 0x140379914; the
    ''' renderer's 0x1421D627B / 0x1421D630C / 0x1421D633B) and 0 after them (0x14037A078, 0x14037A6AA, 0x14037AEF5, 0x1421F2FAD,
    ''' 0x1421F8E1C; impl\out\s5f4\re\vats_setter.txt): the preview's frame is the normal one, outside the highlight. The other two whole
    ''' draws are not the preview's: [0x1438DF4B8] is 0 (fo4_suelta_re 1.4) and the pass group 0x15 is written by slot 44 only WITH bit 52
    ''' (0x14217BAAB / 0x14217BC13). The bit is the file's: the BGSM applier 0x14216AF90 never sets bit 52 (fo4_suelta_re 7.1).</summary>
    Public Shared Function Fo4DrawsWholeShape(shader As INiShader) As Boolean
        Return shader IsNot Nothing AndAlso
               (shader.ShaderFlags_F4SPF2 And NiflySharp.Enums.Fallout4ShaderPropertyFlags2.VATS_Target) <> 0
    End Function

    ''' <summary>S5 F4.6 (WornSegmentShown): how many segment entries (sub-segments, or a segment without them: the partition ids of
    ''' GetSegmentation) own a triangle the worn resolver hides (<paramref name="hidden"/>, ComputeHiddenTriangles' array).</summary>
    Public Shared Function HiddenSegmentEntries(subIndex As BSSubIndexTriShape, hidden As Boolean()) As Integer
        If subIndex Is Nothing OrElse hidden Is Nothing OrElse hidden.Length = 0 Then Return 0
        Dim snap = GetSegmentation(subIndex)
        If snap.IsEmpty Then Return 0
        Dim partes As New HashSet(Of Integer)
        For ti = 0 To Math.Min(hidden.Length, snap.TriParts.Count) - 1
            If hidden(ti) Then partes.Add(snap.TriParts(ti))
        Next
        Return partes.Count
    End Function

    ''' <summary>Reconstruye la segmentacion de un BSSubIndexTriShape desde la info semantica + los partID por
    ''' triangulo. Replica linea por linea BSSubIndexTriShape::SetSegmentation de BS-OS: renumera los partID de
    ''' forma monotona en el orden padre/hijo, ordena los triangulos por partID con un bucket sort ESTABLE
    ''' (el canonico usa `std::stable_sort`; ver el comentario del sitio), computa el triangulo
    ''' inicial de cada particion y arma segments + dataRecords + arrayIndices. Los triangulos se reordenan, asi
    ''' que los rangos StartIndex/NumPrimitives quedan contiguos por particion.
    ''' <para>Es el punto de entrada autoritativo: muta Segments y SegmentData atomicamente por los setters
    ''' publicos de NiflySharp, sin dejar una combinacion rancia que corromperia PerSegmentData cuando el Sync
    ''' redimensione contra un NumSegments/TotalSegments desactualizado.</para></summary>
    Public Shared Sub SetSegmentation(subIndex As BSSubIndexTriShape,
                                       inf As NifSegmentationInfo,
                                       inTriParts As List(Of Integer),
                                       nifVersion As NiVersion)
        Dim numTris As Integer = subIndex.TriangleCount
        If inTriParts.Count <> numTris Then
            Throw New ArgumentException(
                $"inTriParts size ({inTriParts.Count}) must match shape triangle count ({numTris}).")
        End If

        ' Renumber partition IDs so they're monotonically increasing in inf order
        ' (Geometry.cpp).
        Dim newPartID As Integer = 0
        Dim oldToNewPartIDs As New List(Of Integer)()
        For Each seg In inf.Segs
            EnsureCapacity(oldToNewPartIDs, seg.PartID + 1)
            oldToNewPartIDs(seg.PartID) = newPartID
            newPartID += 1
            For Each sub_ In seg.Subs
                EnsureCapacity(oldToNewPartIDs, sub_.PartID + 1)
                oldToNewPartIDs(sub_.PartID) = newPartID
                newPartID += 1
            Next
        Next

        Dim triParts As Integer() = New Integer(numTris - 1) {}
        For i = 0 To numTris - 1
            If inTriParts(i) >= 0 Then
                triParts(i) = oldToNewPartIDs(inTriParts(i))
            End If
        Next

        ' Sort triangle indices by partition ID — Geometry.cpp:1442-1449 usa `std::stable_sort`, o sea
        ' que hay que PRESERVAR el orden relativo de los triángulos DENTRO de cada partición.
        ' ⛔ ACÁ HABÍA UN `Array.Sort(triInds, Comparison)` con el comentario "(stable)": esa sobrecarga
        ' es introsort y está documentada como INESTABLE, así que el comentario decía lo contrario de
        ' lo que el código hacía.
        ' Bucket sort en vez de `OrderBy` (que sí sería estable): los partID son densos en
        ' [0, newPartID) por el renumerado de arriba, así que esto es O(n+k) y sin allocations de LINQ
        ' — `System.Linq` no está importado en este proyecto. Recorrer `i` ascendente y emitir en orden
        ' dentro de cada casillero ES la definición de estabilidad.
        Dim conteo As Integer() = New Integer(newPartID) {}
        For i = 0 To numTris - 1 : conteo(triParts(i)) += 1 : Next
        Dim inicio As Integer() = New Integer(newPartID) {}
        Dim acum As Integer = 0
        For p = 0 To newPartID - 1
            inicio(p) = acum
            acum += conteo(p)
        Next
        Dim triInds As Integer() = New Integer(numTris - 1) {}
        For i = 0 To numTris - 1
            Dim p = triParts(i)
            triInds(inicio(p)) = i
            inicio(p) += 1
        Next

        ' Reorder triangles in the shape to match the new partition order.
        Dim oldTris = subIndex.Triangles
        Dim newTris As New List(Of Triangle)(numTris)
        For i = 0 To numTris - 1
            newTris.Add(oldTris(triInds(i)))
        Next
        subIndex.SetTriangles(nifVersion, newTris)

        ' Find first triangle of each partition: partTriInds[p] = index of first triangle
        ' of partition p (Geometry.cpp).
        Dim partTriInds As Integer() = New Integer(newPartID) {}
        Dim nextPartID As Integer = 0
        For i = 0 To numTris - 1
            Do While triParts(triInds(i)) >= nextPartID
                partTriInds(nextPartID) = i
                nextPartID += 1
            Loop
        Next
        Do While nextPartID <= newPartID
            partTriInds(nextPartID) = numTris
            nextPartID += 1
        Loop

        ' Build segments + PerSegmentData + arrayIndices in canonical interleaved order
        ' (Geometry.cpp).
        Dim newSegments As New List(Of BSGeometrySegmentData)()
        Dim newPerSegmentData As New List(Of BSGeometryPerSegmentSharedData)()
        Dim arrayIndices As New List(Of UInteger)()
        Dim parentArrayIndex As UInteger = 0
        Dim segmentIndex As UInteger = 0
        Dim partID As Integer = 0

        For Each seg In inf.Segs
            Dim childCount As Integer = seg.Subs.Count
            Dim segNumPrim As Integer = partTriInds(partID + childCount + 1) - partTriInds(partID)
            Dim segStartIndex As UInteger = CUInt(partTriInds(partID)) * 3UI

            Dim newSeg As New BSGeometrySegmentData() With {
                .Flags = 0,
                .StartIndex = segStartIndex,
                .NumPrimitives = CUInt(segNumPrim),
                .ParentArrayIndex = &HFFFFFFFFUI,
                .NumSubSegments = CUInt(childCount),
                .SubSegment = New List(Of BSGeometrySubSegment)(childCount)
            }
            partID += 1

            ' Parent dataRecord — Geometry.cpp: userSlotID = segmentIndex,
            ' material = 0xFFFFFFFF (default), no extraData.
            newPerSegmentData.Add(New BSGeometryPerSegmentSharedData() With {
                .UserIndex = segmentIndex,
                .BoneID = &HFFFFFFFFUI,
                .NumCutOffsets = 0UI,
                .CutOffsets = New List(Of Single)()
            })
            arrayIndices.Add(parentArrayIndex)

            Dim subSegmentNumber As UInteger = 1UI
            For Each sub_ In seg.Subs
                Dim subNumPrim As Integer = partTriInds(partID + 1) - partTriInds(partID)
                Dim subStartIndex As UInteger = CUInt(partTriInds(partID)) * 3UI

                newSeg.SubSegment.Add(New BSGeometrySubSegment() With {
                    .StartIndex = subStartIndex,
                    .NumPrimitives = CUInt(subNumPrim),
                    .ParentArrayIndex = parentArrayIndex,
                    .Unused = 0UI
                })
                partID += 1

                ' Sub dataRecord — Geometry.cpp: userSlotID gets renumbered to
                ' subSegmentNumber if the original was < 30 (canonical body-part slot
                ' range), otherwise preserved as-is.
                Dim subUserSlot As UInteger
                If sub_.UserSlotID < 30UI Then
                    subUserSlot = subSegmentNumber
                    subSegmentNumber += 1UI
                Else
                    subUserSlot = sub_.UserSlotID
                End If

                Dim cutOffsets As New List(Of Single)(If(sub_.ExtraData, New List(Of Single)))
                newPerSegmentData.Add(New BSGeometryPerSegmentSharedData() With {
                    .UserIndex = subUserSlot,
                    .BoneID = sub_.Material,
                    .NumCutOffsets = CUInt(cutOffsets.Count),
                    .CutOffsets = cutOffsets
                })
            Next

            newSegments.Add(newSeg)
            parentArrayIndex += CUInt(childCount) + 1UI
            segmentIndex += 1UI
        Next

        ' Atomic write-back via NiflySharp's public SegmentData property
        ' (BSSubIndexTriShape.cs).  No reflection needed — the property's setter writes
        ' the struct value directly into _segmentData.
        Dim sd As BSGeometrySegmentSharedData = subIndex.SegmentData
        sd.NumSegments = CUInt(newSegments.Count)
        sd.TotalSegments = parentArrayIndex
        sd.SegmentStarts = arrayIndices
        sd.PerSegmentData = newPerSegmentData
        ' SSFFile preserved unless caller supplied one in inf.
        If Not String.IsNullOrEmpty(inf.SsfFile) Then
            If sd.SSFFile Is Nothing Then sd.SSFFile = New NiString2()
            sd.SSFFile.Content = inf.SsfFile
        End If
        subIndex.SegmentData = sd
        subIndex.Segments = newSegments
    End Sub

    ''' <summary>Actualizacion interna con politica de preservacion, usada por <see cref="SetTriangles"/> cuando
    ''' RedistributeSegments produce una lista con el mismo conteo estructural que la original (caminos de zap y
    ''' split, que preservan la cantidad de padres y sub-segmentos aunque algun NumPrimitives caiga a 0).
    ''' Actualiza solo los campos derivados del conteo y los SegmentStarts, y preserva PerSegmentData y SSFFile.
    ''' <para>Es el camino rapido donde el layout estructural es invariante; el merge usa el round-trip completo
    ''' GetSegmentation/SetSegmentation porque ahi los conteos crecen. Siempre reescribe SegmentStarts como
    ''' parentArrayIndex acumulado, segun BS-OS.</para></summary>
    Private Shared Sub AlignSubIndexSegmentData(subIndex As BSSubIndexTriShape, newSegments As List(Of BSGeometrySegmentData))
        Dim sd As BSGeometrySegmentSharedData = subIndex.SegmentData

        Dim totalSubSegments As UInteger = 0
        Dim starts As New List(Of UInteger)(newSegments.Count)
        Dim parentArrayIndex As UInteger = 0
        For Each seg In newSegments
            starts.Add(parentArrayIndex)
            Dim childCount As UInteger = CUInt(If(seg.SubSegment Is Nothing, 0, seg.SubSegment.Count))
            parentArrayIndex += childCount + 1UI
            totalSubSegments += childCount
        Next
        Dim newTotal As UInteger = CUInt(newSegments.Count) + totalSubSegments

        If sd.PerSegmentData IsNot Nothing AndAlso sd.PerSegmentData.Count <> CInt(newTotal) Then
            Throw New InvalidOperationException(
                $"AlignSubIndexSegmentData preserve-policy invariant violated: existing " &
                $"PerSegmentData count ({sd.PerSegmentData.Count}) differs from new total ({newTotal}).  " &
                "RedistributeSegments must preserve parent and sub-segment counts in this code path; " &
                "if counts change, route the update through SetSegmentation instead.")
        End If

        sd.NumSegments = CUInt(newSegments.Count)
        sd.TotalSegments = newTotal
        sd.SegmentStarts = starts

        subIndex.SegmentData = sd
    End Sub

    ''' <summary>
    ''' Grows <paramref name="list"/> with default values until its Count is at least
    ''' <paramref name="minCount"/>.  Local helper so SetSegmentation's partID renumber
    ''' loop reads cleaner than the Do/Loop While idiom that VB.NET requires for
    ''' incremental capacity expansion.
    ''' </summary>
    Private Shared Sub EnsureCapacity(list As List(Of Integer), minCount As Integer)
        Do While list.Count < minCount
            list.Add(0)
        Loop
    End Sub

    ''' <summary>
    ''' Friend visibility: NiTriShapeGeometry.BSSegmentedTriShape branch reuses this exact
    ''' redistribution logic (BSSegmented uses the same BSGeometrySegmentData struct, just
    ''' on a different host class).  Keeping a single implementation avoids drift between
    ''' the two shape families.
    ''' </summary>
    Friend Shared Function RedistributeSegments(oldSegments As List(Of BSGeometrySegmentData),
                                                  provenance As TriangleRemap,
                                                  newTriCount As Integer) As List(Of BSGeometrySegmentData)
        Dim result As New List(Of BSGeometrySegmentData)(oldSegments.Count)
        Dim cumulativeTriIdx As Integer = 0

        ' ─── Phase 1: index provenance by old triangle idx — O(N) ───
        ' Build a map oldTriIdx → count of new survivors coming from that old idx.  Also
        ' count synthetic entries (Shape=Nothing AND OldIdx<0) in one pass for the fallback
        ' segment at the end.  Previously the segment loop did O(N*M) — for each segment it
        ' rescanned all provenance entries.  Dict lookup drops it to O(N + sum of segment
        ' ranges) which is O(N + oldTotal) ≈ O(N + M) for typical NIFs.
        Dim survivorsByOld As New Dictionary(Of Integer, Integer)(provenance.Sources.Count)
        Dim syntheticUncovered As Integer = 0
        For i = 0 To provenance.Sources.Count - 1
            Dim src = provenance.Sources(i)
            If src.Shape IsNot Nothing Then Continue For  ' cross-shape: handled by MergeMetadataAfterApply
            If src.OldIdx < 0 Then
                syntheticUncovered += 1
                Continue For
            End If
            Dim existing As Integer
            If survivorsByOld.TryGetValue(src.OldIdx, existing) Then
                survivorsByOld(src.OldIdx) = existing + 1
            Else
                survivorsByOld(src.OldIdx) = 1
            End If
        Next

        ' ─── Phase 2: emit new segments by scanning each old range — O(oldTotal) ───
        For Each oldSeg In oldSegments
            Dim oldStartTri As Integer = CInt(oldSeg.StartIndex \ 3UI)
            Dim oldEndTri As Integer = oldStartTri + CInt(oldSeg.NumPrimitives)

            Dim survivors As Integer = 0
            For oldIdx = oldStartTri To oldEndTri - 1
                Dim cnt As Integer
                If survivorsByOld.TryGetValue(oldIdx, cnt) Then survivors += cnt
            Next

            Dim newSeg As New BSGeometrySegmentData() With {
                .Flags = oldSeg.Flags,
                .StartIndex = CUInt(cumulativeTriIdx) * 3UI,
                .NumPrimitives = CUInt(survivors),
                .ParentArrayIndex = oldSeg.ParentArrayIndex
            }

            ' SubSegments: same algorithm, scoped to the parent segment range, reuses the
            ' survivorsByOld dict (already built) so each sub-seg is O(subRange) — no N rescan.
            If oldSeg.SubSegment IsNot Nothing AndAlso oldSeg.SubSegment.Count > 0 Then
                newSeg.SubSegment = RedistributeSubSegments(oldSeg.SubSegment, survivorsByOld, CInt(newSeg.StartIndex \ 3UI))
                newSeg.NumSubSegments = CUInt(newSeg.SubSegment.Count)
            Else
                newSeg.SubSegment = New List(Of BSGeometrySubSegment)()
                newSeg.NumSubSegments = 0UI
            End If

            result.Add(newSeg)
            cumulativeTriIdx += survivors
        Next

        ' Runtime validation (was Debug.Assert — upgraded to hard throw so release builds
        ' also catch malformed provenance before the NIF gets written with inconsistent
        ' segment ranges that would make the game read out-of-bounds triangles).
        If cumulativeTriIdx > newTriCount Then
            Throw New InvalidOperationException(
                $"RedistributeSegments: cumulative survivors ({cumulativeTriIdx}) exceeds new triangle " &
                $"count ({newTriCount}).  Provenance map is malformed (duplicate oldIdx entries or " &
                "oldIdx values outside original triangle range).  Refusing to produce a segmented NIF " &
                "that would be read out-of-bounds by the dismember engine.")
        End If

        ' Synthetic-only fallback: new triangles with (Shape=Nothing AND OldIdx<0) are
        ' synthetic entries in same-shape provenance (e.g. a future caller that appends
        ' generated triangles to an existing shape).  Bundle those into a catch-all segment
        ' so the shape stays dismember-legal.  Cross-shape entries are NOT covered here —
        ' MergeShapesHelper.MergeMetadataAfterApply appends donor segments with proper
        ' offset; emitting a fallback + donor-append would double-count (PrimSum > TC bug
        ' caught by ShapeTypeValidator test C).
        If syntheticUncovered > 0 AndAlso cumulativeTriIdx + syntheticUncovered <= newTriCount Then
            Dim fallback As New BSGeometrySegmentData() With {
                .Flags = 0,
                .StartIndex = CUInt(cumulativeTriIdx) * 3UI,
                .NumPrimitives = CUInt(syntheticUncovered),
                .ParentArrayIndex = UInteger.MaxValue,  ' "no parent" sentinel (matches BS-OS SetDefaultSegments convention)
                .NumSubSegments = 0UI,
                .SubSegment = New List(Of BSGeometrySubSegment)()
            }
            result.Add(fallback)
        End If

        Return result
    End Function

    ''' <summary>
    ''' Sub-segment redistribution.  Signature differs from the public overload by accepting
    ''' the pre-built <paramref name="survivorsByOld"/> dictionary instead of walking
    ''' provenance again — the outer <see cref="RedistributeSegments"/> builds that dict
    ''' once and reuses it across all parent segments and their sub-segments.  Each sub-seg
    ''' is then O(subRange) instead of O(N).
    ''' </summary>
    Private Shared Function RedistributeSubSegments(oldSubSegments As List(Of BSGeometrySubSegment),
                                                     survivorsByOld As Dictionary(Of Integer, Integer),
                                                     newParentStartTri As Integer) As List(Of BSGeometrySubSegment)
        Dim result As New List(Of BSGeometrySubSegment)(oldSubSegments.Count)
        Dim cumulativeTriIdx As Integer = newParentStartTri

        For Each oldSub In oldSubSegments
            Dim oldStartTri As Integer = CInt(oldSub.StartIndex \ 3UI)
            Dim oldEndTri As Integer = oldStartTri + CInt(oldSub.NumPrimitives)

            Dim survivors As Integer = 0
            For oldIdx = oldStartTri To oldEndTri - 1
                Dim cnt As Integer
                If survivorsByOld.TryGetValue(oldIdx, cnt) Then survivors += cnt
            Next

            result.Add(New BSGeometrySubSegment() With {
                .StartIndex = CUInt(cumulativeTriIdx) * 3UI,
                .NumPrimitives = CUInt(survivors),
                .ParentArrayIndex = oldSub.ParentArrayIndex,
                .Unused = oldSub.Unused
            })
            cumulativeTriIdx += survivors
        Next

        Return result
    End Function

    Public Sub UpdateBounds() Implements IShapeGeometry.UpdateBounds
        _tri.UpdateBounds()
    End Sub

    ''' <summary>
    ''' Writes per-vertex bone influences into BSVertexData[].BoneIndices / BoneWeights
    ''' (FO4) or BSVertexDataSSE[].BoneIndices / BoneWeights (SSE).  Length of the packed
    ''' list and <paramref name="skinning"/>.VertexCount must match.  Each vertex's 4 slots
    ''' are written in order; missing slots in the input default to (idx=0, weight=0).
    ''' </summary>
    Public Sub SetSkinning(skinning As ShapeSkinningData) Implements IShapeGeometry.SetSkinning
        If skinning.BoneIndices Is Nothing OrElse skinning.BoneWeights Is Nothing Then Return
        Dim n As Integer = _tri.VertexCount
        ' Write-path failures must be detectable in RELEASE.  This used to be a Debug.Assert
        ' followed by a silent Return: in a Release build the assert is a no-op, so the caller
        ' believed the skin had been written while the NIF kept its OLD weights.  Refuse loudly
        ' instead — same policy as NiTriShapeGeometry.SetSkinning's validation block.
        If skinning.VertexCount <> n Then
            Throw New InvalidOperationException(
                $"SetSkinning: vertex count mismatch — shape has {n}, skinning has {skinning.VertexCount}.  " &
                "Refusing to write; the shape would silently retain its previous bone weights.")
        End If
        Const wpv As Integer = 4
        Dim inputWpv As Integer = If(skinning.WeightsPerVertex > 0, skinning.WeightsPerVertex, wpv)

        ' Copy directly from the input slice into each vertex's [InlineArray(4)] structs.
        ' Inputs wider than 4 are truncated; shorter inputs leave trailing slots at zero
        ' (the struct is reset to default before CopyFrom so prior contents don't bleed through).
        Dim copy As Integer = Math.Min(wpv, inputWpv)
        If Version.IsSSE Then
            Dim vd = _tri.VertexDataSSE
            ' Same reasoning as the VertexCount guard above: a silent Return here leaves the
            ' caller believing the skin was written.  Detectable in Release.
            If vd Is Nothing OrElse vd.Count <> n Then
                Throw New InvalidOperationException(
                    $"SetSkinning: BSVertexDataSSE unusable — expected {n} entries, got " &
                    $"{If(vd Is Nothing, "null", vd.Count.ToString())}.  Refusing to write.")
            End If
            For i = 0 To n - 1
                Dim v = vd(i)   ' struct copy (BSVertexDataSSE is a struct)
                ' Extract bone fields to direct locals before CopyFrom: VB.NET cannot guarantee
                ' that ByRef-Me extensions over a NESTED struct field of a local target the
                ' original field (silent temp-copy drops the write). With top-level locals the
                ' ByRef is unambiguous. The locals start zero-initialised so slots beyond `copy`
                ' (when inputWpv < 4) end up at zero without an extra padding pass.
                Dim bi As BoneIndices4
                Dim bw As BoneWeights4
                bi.CopyFrom(skinning.BoneIndices, i * inputWpv, copy)
                bw.CopyFrom(skinning.BoneWeights, i * inputWpv, copy)
                v.BoneIndices = bi
                v.BoneWeights = bw
                vd(i) = v   ' write back the modified struct
            Next
        Else
            Dim vd = _tri.VertexData
            ' See the SSE branch above — same silent-Return-on-a-write-path hazard.
            If vd Is Nothing OrElse vd.Count <> n Then
                Throw New InvalidOperationException(
                    $"SetSkinning: BSVertexData unusable — expected {n} entries, got " &
                    $"{If(vd Is Nothing, "null", vd.Count.ToString())}.  Refusing to write.")
            End If
            For i = 0 To n - 1
                Dim v = vd(i)
                ' See comment in the SSE branch above — same nested-ByRef caveat.
                Dim bi As BoneIndices4
                Dim bw As BoneWeights4
                bi.CopyFrom(skinning.BoneIndices, i * inputWpv, copy)
                bw.CopyFrom(skinning.BoneWeights, i * inputWpv, copy)
                v.BoneIndices = bi
                v.BoneWeights = bw
                vd(i) = v
            Next
        End If
        ' BSDynamicTriShape safety: CalcDynamicData() re-syncs the parallel Vector4 _vertices
        ' buffer (carries BitangentX in W).  SetSkinning only mutates BoneIndices/BoneWeights,
        ' which don't affect _vertices, but call SyncDynamicIfNeeded defensively so every
        ' write path on BSTriShapeGeometry leaves the dynamic buffer coherent.
        SyncDynamicIfNeeded()

        ' SSE-only: also rebuild NiSkinData from the SAME `skinning` so the inline skin and
        ' NiSkinData agree per-vertex (cpu_gpu_skinning_parity).  See RebuildNiSkinData.
        RebuildNiSkinData(skinning)
    End Sub

    ''' <summary>⛔ SYNC: las DOS codificaciones de skin de un BSTriShape de SSE tienen que quedar identicas. Un
    ''' BSTriShape de SSE lleva a la vez un skin INLINE y un <c>NiSkinData</c>; el render usa el inline, pero al
    ''' guardar NiflySharp reconstruye la <c>NiSkinPartition</c> desde el NiSkinData. Si solo se reescribe el
    ''' inline, el NiSkinData queda STALE (con indices de vertice previos a la compactacion), la particion lo
    ''' sigue y el NIF guardado skinnea mal in-game.
    ''' <para>El gate es por PRESENCIA DEL BLOQUE, no por version: FO4 no usa NiSkinInstance, asi que ahi esto
    ''' no corre y el camino inline-only queda igual. Los indices inline son LOCALES a skinInst.Bones y
    ''' BoneList[i] corresponde 1:1 a Bones[i], asi que el mapeo es directo.</para></summary>
    Private Sub RebuildNiSkinData(skinning As ShapeSkinningData)
        ' Gate on actual block presence (see method summary).  GetBlock(Of NiSkinInstance)
        ' returns Nothing for FO4's BSSkin_Instance → FO4 stays inline-only.
        Dim skinInst = _nif.GetBlock(Of NiSkinInstance)(_tri.SkinInstanceRef)
        If skinInst Is Nothing Then Return
        Dim skinData = _nif.GetBlock(skinInst.Data)
        If skinData Is Nothing OrElse skinData.BoneList Is Nothing Then Return

        ' OS-faithful: SetShapeBoneWeights (NifFile.cpp — sole writer of the flag)
        ' unconditionally sets skinData->hasVertWeights=true when it authors per-bone weights
        ' for an SSE edit (Anim.cpp, !isFO branch).  An SSE NiSkinData that loaded with
        ' HasVertexWeights=false (weights only in the partition) is normalized false→true by the
        ' edit-save.  Match it here: without the flag, NiSkinData.BeforeSync (NiSkinData.cs)
        ' forces NumVertices=0 and discards the weight arrays we populate below → weightless on
        ' disk.  Reached only for SSE (FO4 BSSkin_Instance returned early above).
        skinData.HasVertexWeights = True

        Dim n As Integer = skinning.VertexCount
        Dim wpv As Integer = If(skinning.WeightsPerVertex > 0, skinning.WeightsPerVertex, 4)

        ' Grow BoneList if a referenced local bone index is beyond the current palette.
        ' Mirrors MergeShapesHelper step 5b: add New BoneData() and re-init VertexWeights.
        ' (Normally numBones already matches skinInst.Bones, but a compaction step may have
        ' expanded the bone palette before the skin write reaches here.)
        Dim numBones As Integer = skinData.BoneList.Count
        Dim maxBoneIdx As Integer = -1
        Dim flatLen As Integer = n * wpv
        For i = 0 To flatLen - 1
            If i >= skinning.BoneIndices.Length OrElse i >= skinning.BoneWeights.Length Then Exit For
            Dim w As Single = CType(skinning.BoneWeights(i), Single)
            If w <= 0.0F Then Continue For
            Dim bIdx As Integer = CInt(skinning.BoneIndices(i))
            If bIdx > maxBoneIdx Then maxBoneIdx = bIdx
        Next
        Do While skinData.BoneList.Count <= maxBoneIdx
            ' CON su lista: un `New BoneData()` la trae en Nothing, y el rebuild de abajo limpia EN EL
            ' LUGAR. Sin esto, el primer hueso agregado revienta con NRE en el `.Clear()`.
            skinData.BoneList.Add(New BoneData() With {.VertexWeights = New List(Of BoneVertData)()})
        Loop
        numBones = skinData.BoneList.Count
        skinData.NumBones = CUInt(numBones)

        ' Limpia la lista de cada hueso EN EL LUGAR, igual que NiTriShapeGeometry.RebuildNiSkinData.
        ' Los dos encoders hacian lo contrario y el comentario de aca lo decia: "whichever is right,
        ' they should match". Unificados el 2026-08-22.
        '
        ' Por que `.Clear()` es seguro con `BoneData` siendo un STRUCT: el clon de un bloque de
        ' NiflySharp no copia la referencia, ALOCA UNA LISTA NUEVA
        ' (`BoneData.DeepClone()`: `copy.VertexWeights = new List<BoneVertData>(this.VertexWeights)`),
        ' asi que limpiar la de un shape clonado no toca la del original.
        ' ⛔ Los dos comentarios justificaban esto citando `DeepCopyHelper.IsValueTypeSelfContained`,
        ' que NO EXISTE: upstream borro ese archivo cuando reemplazo el deep-copy por reflexion por
        ' logica de clonado GENERADA (commit `f1f3404` del fork). La conclusion seguia siendo cierta,
        ' pero apoyada en un simbolo muerto — que es como una premisa se vuelve falsa sin que nadie
        ' se entere. La razon de arriba es la que se puede verificar hoy.
        For b = 0 To numBones - 1
            skinData.BoneList(b).VertexWeights.Clear()
        Next

        ' Pivot per-vertex 4-slot influences → per-bone (vertex, weight) entries.  Skip
        ' zero-weight slots so the per-bone lists stay sparse.  Half→Single weight conversion
        ' and CUShort vertex index match NiTriShapeGeometry's rebuild.
        For i = 0 To n - 1
            Dim vBase As Integer = i * wpv
            For j = 0 To wpv - 1
                Dim flatIdx As Integer = vBase + j
                If flatIdx >= skinning.BoneIndices.Length OrElse flatIdx >= skinning.BoneWeights.Length Then Continue For
                Dim w As Single = CType(skinning.BoneWeights(flatIdx), Single)
                If w <= 0.0F Then Continue For
                Dim bIdx As Integer = CInt(skinning.BoneIndices(flatIdx))
                ' Limite de la paleta. INALCANZABLE POR CONSTRUCCION hoy, y a proposito queda como throw y no
                ' como Continue For para que siga siendolo: bIdx < 0 es imposible porque BoneIndices es Byte(),
                ' y bIdx >= numBones tambien, porque el scan del principio del metodo recorre el MISMO espacio
                ' de indices con los MISMOS guards y hace crecer BoneList mas alla de maxBoneIdx.
                ' Con Continue For, si alguna de esas invariantes se rompiera aguas arriba, el peso se soltaria
                ' en silencio y el vertice renderizaria en su offset de bind pose. Los dos encoders comparten
                ' una politica: fallar, nunca degradar en silencio.
                If bIdx < 0 OrElse bIdx >= numBones Then
                    Throw New InvalidOperationException(
                        $"RebuildNiSkinData: vertex {i} slot {j} references bone palette index {bIdx} " &
                        $"outside the shape's BoneList (size {numBones}).  This would silently drop " &
                        "the weight and render the vertex at its bind-pose offset.")
                End If
                skinData.BoneList(bIdx).VertexWeights.Add(New BoneVertData() With {
                    .Index = CUShort(i),
                    .Weight = w
                })
            Next
        Next

        ' Update per-bone NumVertices to match the rebuilt lists (NiflySharp reads this on
        ' write; if stale, the binary output is truncated/corrupt).
        For b = 0 To numBones - 1
            Dim bd = skinData.BoneList(b)
            bd.NumVertices = CUShort(bd.VertexWeights.Count)
            skinData.BoneList(b) = bd
        Next
    End Sub

    ' ─────────────── Helpers ───────────────
    Private Shared Function DecodeBitangent(x As Single, by As SByte, bz As SByte) As SysNumerics.Vector3
        Dim yf As Single = (CInt(by) And &HFF) / 255.0F * 2.0F - 1.0F
        Dim zf As Single = (CInt(bz) And &HFF) / 255.0F * 2.0F - 1.0F
        Return NormalizeOrZero(New SysNumerics.Vector3(x, yf, zf))
    End Function

    Private Shared Function DecodeByteVector3(x As SByte, y As SByte, z As SByte) As SysNumerics.Vector3
        Dim xf As Single = (CInt(x) And &HFF) / 255.0F * 2.0F - 1.0F
        Dim yf As Single = (CInt(y) And &HFF) / 255.0F * 2.0F - 1.0F
        Dim zf As Single = (CInt(z) And &HFF) / 255.0F * 2.0F - 1.0F
        Return New SysNumerics.Vector3(xf, yf, zf)
    End Function

    Private Shared Function NormalizeOrZero(v As SysNumerics.Vector3) As SysNumerics.Vector3
        Dim len As Single = v.Length()
        If len > 0.000001F Then Return v / len
        Return SysNumerics.Vector3.Zero
    End Function

    ''' <summary>
    ''' BSDynamicTriShape carries a parallel List(Of Vector4) Vertices field (XYZ position + W
    ''' carrying BitangentX) that is read at runtime by the cloth/dynamic system.  After any
    ''' mutation of the inline BSVertexData positions, that parallel buffer must be re-synced
    ''' via CalcDynamicData() — otherwise the saved NIF carries stale dynamic data even though
    ''' the static positions are correct.  No-op for plain BSTriShape and other subclasses.
    ''' </summary>
    Private Sub SyncDynamicIfNeeded()
        Dim dyn = TryCast(_tri, BSDynamicTriShape)
        If dyn IsNot Nothing Then dyn.CalcDynamicData()
    End Sub

    ' CopyVertexInfluences helper removed: the two callers (GetSkinning) now iterate
    ' directly over BoneIndices4/BoneWeights4 InlineArray structs without going through
    ' temporary Byte()/SysHalf() arrays.
    ' Copies up to wpv bone influence slots from a single BSVertexData
    ' vertex into the flat output arrays at vertex offset vIdx.  Pads
    ' missing slots with index=0, weight=0 — same convention as ShapeSkinningData.Empty.

    ''' <summary>
    ''' Reads the bone-palette block indices from the shape's skin instance Bones reference list.
    ''' Returns an empty array when the skin instance is missing or has no bones.  Pure
    ''' diagnostics — the renderer does not consume this; ShapeBones on IRenderableShape is the
    ''' authoritative source for matrices.
    ''' </summary>
    Private Function ResolveBonePalette() As Integer()
        If _tri.SkinInstanceRef Is Nothing OrElse _tri.SkinInstanceRef.Index = -1 Then Return Array.Empty(Of Integer)()
        If _tri.SkinInstanceRef.Index >= _nif.Blocks.Count Then Return Array.Empty(Of Integer)()
        Dim skinInst = TryCast(_nif.Blocks(_tri.SkinInstanceRef.Index), INiSkin)
        If skinInst Is Nothing OrElse skinInst.Bones Is Nothing Then Return Array.Empty(Of Integer)()
        Return skinInst.Bones.Indices.Select(Function(i) CInt(i)).ToArray()
    End Function
End Class

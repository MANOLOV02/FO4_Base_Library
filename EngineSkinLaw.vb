Option Strict On
Option Explicit On

Imports NiflySharp
Imports NiflySharp.Blocks

''' <summary>THE SKIN THE ENGINE HAS ON A GEOMETRY, BOTH GAMES (pre-S7, the task "skin sin huesos", user decision of 17-dec-2026;
''' C:\RE-Tooling\docs\pre_s7_s7\re\skin_sin_huesos\re_skin_sin_huesos.md): the one owner of "this geometry has a skin" as the engine reads
''' it (HasSkin) and of what the engine does with a skin whose bones it cannot use (BonesVerdictOf). Fallout4.exe ts 0x6A727FCC, SkyrimSE.exe
''' ts 0x6A8C7046.</summary>
Public Module EngineSkinLaw

    ''' <summary>THE ONE TEST of "the engine has a skin on this geometry": the block's skin link resolves to a block of the file.
    ''' <list type="bullet">
    ''' <item>Fallout 4: BSGeometry::LinkObject 0x1416D4F10 stores the link's object with SetSkinInstance 0x1416D5A70 (0x1416D4F2D..F3E) at
    ''' [geo+0x140]; the draw takes the skinned path by that pointer (0x14221FC4E..C59 -&gt; 0x1422200F0, the palette upload 0x1422303D0), the
    ''' world bound its skin branch (0x1416D5502..555), the attach its bones (0x1403602D0 / 0x14035EDED); the material applicator writes the
    ''' technique's Skinned bit from it (0x14216B001..009 / 0x14216B05E). The vertex desc's Skinned bit only lays out the input
    ''' (BLENDWEIGHT / BLENDINDICES, 0x141823463..4F6): it is not the skin.</item>
    ''' <item>Skyrim SE: the skin at [geo+0x130] (UpdateWorldBound 0x140EFC870, the attach 0x14021CD70 / 0x14021D504).</item>
    ''' </list>
    ''' The link's object is GetObjectFromLinkID (Fallout 4 0x1416DE550, Skyrim SE 0x140EE5390): -1 gives null; an index past the file's
    ''' objects is read unchecked - taken as -1 (user decision of 5-dec-2026, audit r2 au-13 (4)). Public: Wardrobe Manager's shape reads it.
    ''' Not the app's synthetic anchor skin (IRuntimeSkinOverride.ApplySyntheticAnchorSkin) of a rigid piece mounted on a bone - the robot
    ''' chunks' and the Pipboy's rigid shapes, rigid geometries in the engine (RE_FO4_SKINNED_ATTACH 9.2: a connect-point part's geometry
    ''' without a skin stays in the clone hung from the point's node, 0x14186E240 / AttachChild 0x14186E32A); IRenderableShape.IsSkinned adds it
    ''' for the app's skinning.</summary>
    Public Function HasSkin(nif As NifFile, ns As INiShape) As Boolean
        Return nif IsNot Nothing AndAlso ns IsNot Nothing AndAlso ns.HasSkinInstance AndAlso nif.GetBlock(ns.SkinInstanceRef) IsNot Nothing
    End Function

    ''' <summary>HOW MANY BONES A SHAPE'S PALETTE MAY HAVE in the game of <paramref name="nif"/>, all of them counted, used or not. Neither engine
    ''' checks it: past this it writes, or takes, memory that is not the palette's (C:\RE-Tooling\docs\wm\tope_huesos\re.md).
    ''' <list type="bullet">
    ''' <item>Skyrim SE, 80: the palette's buffer is 0xF00 bytes, 240 rows (0x141012865), and 3 * NumBones rows are copied into it with no clamp
    ''' (0x141578D08..45).</item>
    ''' <item>Fallout 4, 179: the buffers come from a table with one per row count, 1 to 540 (built by 0x141825570: 16 to 8640 bytes,
    ''' 0x1418255DA..E6; released by the same count, 0x21C at 0x141825BB1). The palette writer 0x1422303D0 takes the one of 3n rows for cb10
    ''' (0x1422304B3..E4) and the one of 3n + 1 for the previous palette, cb9 (0x142230576..7A): 3n + 1 &lt;= 540.</item>
    ''' <item>Another game: what one byte of bone index can name (nif.xml, "Bone Indices").</item>
    ''' </list></summary>
    Public Function MaxPaletteBones(nif As NifFile) As Integer
        If nif Is Nothing Then Return Byte.MaxValue + 1
        Dim skyrim = NifSceneVisibility.TracedEngine(nif)      ' the one owner of a NIF's game: bsver 83 is Skyrim SE's too
        If Not skyrim.HasValue Then Return Byte.MaxValue + 1
#If DEBUG Then
        ' ParityGate sse-palette-writes [limit]'s directed mutant: the game by the file's own version, bsver 83 as another game's.
        If Fo4GBufferConstants.GateMutantOn("palette-limit-own-version") AndAlso nif.Header.Version.IsSK() Then Return Byte.MaxValue + 1
#End If
        Return If(skyrim.Value, 80, 179)
    End Function

    ''' <summary>A shape of <paramref name="nif"/> may have that many bones (<see cref="MaxPaletteBones"/>).</summary>
    Public Function PaletteFits(nif As NifFile, bones As Integer) As Boolean
        Return bones <= MaxPaletteBones(nif)
    End Function

    ''' <summary>The bones of <paramref name="skin"/> the app takes, in order: each link that names a NiNode of the file (a -1, an index past
    ''' the file or a block that is not a node is left out; BonesVerdictOf says what the engine does with such a skin). The one reading of
    ''' every host's IRenderableShape.ShapeBones (NifRenderableShape, Wardrobe Manager's Shape_class).</summary>
    Public Function ResolvedBones(nif As NifFile, skin As INiSkin) As List(Of NiNode)
        Dim r As New List(Of NiNode)
        If nif Is Nothing OrElse skin?.Bones Is Nothing Then Return r
        For Each i In skin.Bones.Indices
            Dim n = BoneNode(nif, i)
            If n IsNot Nothing Then r.Add(n)
        Next
        Return r
    End Function

    ''' <summary>The bind transform of each bone of <paramref name="skin"/> as the file has it, in order: BSSkin::Instance -&gt; its
    ''' BSSkin::BoneData's list; NiSkinInstance / BSDismemberSkinInstance -&gt; its NiSkinData's list (empty when the data link names no block
    ''' of its class). The one reading of every host's IRenderableShape.ShapeBoneTransforms (NifRenderableShape, Wardrobe Manager's
    ''' Shape_class).</summary>
    Public Function BoneDataTransforms(nif As NifFile, skin As INiSkin) As List(Of Transform_Class)
        Dim r As New List(Of Transform_Class)
        If nif Is Nothing OrElse skin Is Nothing Then Return r
        Dim bsSkin = TryCast(skin, BSSkin_Instance)
        If bsSkin IsNot Nothing Then
            Dim bd = TryCast(nif.GetBlock(bsSkin.Data), BSSkin_BoneData)
            If bd?.BoneList IsNot Nothing Then
                For Each bon In bd.BoneList
                    r.Add(New Transform_Class(bon))
                Next
            End If
            Return r
        End If
        Dim niSkin = TryCast(skin, NiSkinInstance)
        If niSkin IsNot Nothing Then
            Dim datos = TryCast(nif.GetBlock(niSkin.Data), NiSkinData)
            If datos?.BoneList IsNot Nothing Then
                For Each bon In datos.BoneList
                    r.Add(New Transform_Class(bon))
                Next
            End If
        End If
        Return r
    End Function

    Private Function BoneNode(nif As NifFile, i As Integer) As NiNode
        If i < 0 OrElse i >= nif.Blocks.Count Then Return Nothing
        Return TryCast(nif.Blocks(i), NiNode)
    End Function

    ''' <summary>What the engine does with a skin whose bones it cannot use.</summary>
    Public Enum SkinBonesFault
        ''' <summary>The engine uses the skin's bones (or the geometry has no skin, or the app's synthetic anchor skin).</summary>
        None
        ''' <summary>The game crashes (FrameNoticeId.SseGeometryCrashesTheGame, the model crash's id of both games).</summary>
        Crash
        ''' <summary>The game draws it from memory it never wrote (FrameNoticeId.SkinBonesUndefinedNotDrawn).</summary>
        Undefined
    End Enum

    ''' <summary>The verdict of BonesVerdictOf: the fault, the notice's reason (UI English, Nothing for None) and, with no fault, how many
    ''' bones the engine reads (EngineBones; -1 when the geometry has no engine skin or the skin is the app's synthetic anchor: every bone
    ''' of the shape).</summary>
    Public Structure SkinBonesVerdict
        Public ReadOnly Fault As SkinBonesFault
        Public ReadOnly Reason As String
        Public ReadOnly EngineBones As Integer
        Friend Sub New(fault As SkinBonesFault, reason As String, Optional engineBones As Integer = -1)
            Me.Fault = fault : Me.Reason = reason : Me.EngineBones = engineBones
        End Sub
    End Structure

    Private ReadOnly Ninguna As New SkinBonesVerdict(SkinBonesFault.None, Nothing)

    ''' <summary>THE BONES THE ENGINE READS of a skin it uses (BonesVerdictOf with no fault, EngineBones = n): the first n of the shape's bones
    ''' and of their binds - the rest of the longer list is never read (Fallout 4: the BSSkin::Instance's count, a BoneData with more entries;
    ''' Skyrim SE: the NiSkinData's count, more bone links). The one place the app's two lists are cut to the engine's count: the extraction,
    ''' the pose update and the game's palettes (SkinningHelper). n &lt; 0: nothing cut.</summary>
    Public Sub CutToEngineBones(n As Integer, ByRef bones As IReadOnlyList(Of NiNode), ByRef binds As IReadOnlyList(Of Transform_Class))
        If n < 0 Then Return
#If DEBUG Then
        ' ParityGate skin-law [skin-counts] directed mutant: the two lists as the file has them (the app before the task: "out of sync")
        If Fo4GBufferConstants.GateMutantOn("skin-count-file") Then Return
#End If
        If bones.Count > n Then bones = bones.Take(n).ToList()
        If binds.Count > n Then binds = binds.Take(n).ToList()
    End Sub

    ''' <summary>WHAT THE ENGINE DOES WITH THE SKIN OF <paramref name="shape"/> WHEN IT CANNOT USE ITS BONES - a skin with no bone, without its
    ''' bone data, with fewer entries than it reads, or with a bone link that names no node (user decision of 17-dec-2026: such a shape is NOT
    ''' DRAWN in any view, WITH A NOTICE: RenderableMesh.GeometryLoadNotDrawn). By the game of the NIF (NifSceneVisibility.TracedEngine) and the
    ''' skin's class:
    ''' <list type="bullet">
    ''' <item>Fallout 4, BSSkin::Instance (LoadBinary 0x1416D7700 sizes its two arrays with the file's count, 0x1416D7749..753 -&gt;
    ''' 0x1416D8650; LinkObject 0x1416D7830 puts the BoneData at +0x40 and each bone's world at +0x28[k], 0 for a link that resolves to null,
    ''' 0x1416D78F0..90C). The world bound BSGeometry::UpdateWorldBound 0x1416D54A0 (slot 51; the update passes 0x1416C8FAD / 0x1416D59EC)
    ''' unions the bone spheres in 0x1416D7D50:
    ''' <list type="bullet">
    ''' <item>no BSSkin::BoneData: it reads [null+0x20] (0x1416D7D8D..D91) - CRASH;</item>
    ''' <item>no bone: it takes the empty array as null and reads its first entry without testing the count (0x1416D7D80..D87, 0x1416D7D9F;
    ''' emulated, re\skin_sin_huesos\emu_skin_sin_huesos.txt) - CRASH;</item>
    ''' <item>fewer BoneData entries than bones: the palette 0x14182E190 and the union read the entry of every bone (stride 0x50,
    ''' 0x14182E3B6..3E6, 0x1416D7E41..E4A) past the list - UNDEFINED;</item>
    ''' <item>a bone link that names no node (-1 gives null): put on an actor, the biped's functor hands &amp;bone-&gt;name (0x14035F8E8..8F0)
    ''' to the name search 0x1416C6510 (0x14035F900), which reads it - CRASH; otherwise the palette skips that bone without writing its three
    ''' rows (0x14182E362..368 -&gt; 0x14182E4F6): the GPU reads what the buffer holds - UNDEFINED.</item>
    ''' </list></item>
    ''' <item>Skyrim SE, NiSkinInstance / BSDismemberSkinInstance (the engine's bone count is the NiSkinData's, +0x58: LinkObject 0x140F097BB,
    ''' the palette 0x1410158A3, the attach 0x14021D724..728):
    ''' <list type="bullet">
    ''' <item>no NiSkinData: LinkObject 0x140F096E0 reads [null+0x58] (0x140F097BB..7BF) - CRASH;</item>
    ''' <item>no bone: LinkObject asks 1 byte for the bone-world array (0x140EAC794..7AA) and does not fill it (0x140F097D5); the bound's union
    ''' 0x140F09CB0 (from 0x140EFC8C6) reads its first qword without testing the count (0x140F09CE0..CE4; emulated: a 0 returns a sphere of
    ''' radius 0, another value faults at 0x140EFCF24) - UNDEFINED;</item>
    ''' <item>fewer bone links than the NiSkinData's bones: LinkObject reads the link array past its allocation (0x140F097E0..7E8) -
    ''' UNDEFINED;</item>
    ''' <item>a bone link that names no node: put on an actor, the attach hands &amp;bone-&gt;name (0x14021D75A..762) to 0x140EF4930 - CRASH;
    ''' otherwise the palette 0x141015800 skips that bone unwritten (0x141015B10..B16) - UNDEFINED.</item>
    ''' </list></item>
    ''' <item>Fallout 4, a BoneData with MORE entries than bones, and Skyrim SE, MORE bone links than the NiSkinData's bones: no fault - the
    ''' engine reads n bones (EngineBones; CutToEngineBones). User decision of 17-dec-2026: "como el juego", no "out of sync".</item>
    ''' <item>Any other pair (no game traced, or a skin class the NIF's game is not traced with here - a piece of the other game is drawn in no
    ''' view, NifSceneVisibility.NifOfOtherGame; this verdict is the file's own, whatever game is active): a skin with no bone, a bone link that names no node or a bone data count that
    ''' is not the bones' is not traced - UNDEFINED, the reason says so (coordinator's decision of 17-dec-2026).</item>
    ''' </list>
    ''' "Put on an actor" = GameAttachLaw.IsActorPiece (the host assembled it into an actor). A skin the engine uses, a geometry without skin
    ''' (HasSkin) and the app's synthetic anchor skin (IRuntimeSkinOverride, the editor's mount of a rigid piece) give None.</summary>
    Public Function BonesVerdictOf(shape As IRenderableShape) As SkinBonesVerdict
        Dim nif = shape?.NifContent
        Dim ns = shape?.NifShape
        If nif Is Nothing OrElse ns Is Nothing OrElse Not HasSkin(nif, ns) Then Return Ninguna
        Dim sintetica = TryCast(shape, IRuntimeSkinOverride)
        If sintetica IsNot Nothing AndAlso sintetica.HasSyntheticSkin Then Return Ninguna
        Return BonesVerdictOf(nif, nif.GetBlock(ns.SkinInstanceRef), GameAttachLaw.IsActorPiece(shape))
    End Function

    ''' <summary><see cref="BonesVerdictOf(IRenderableShape)"/> on the skin block <paramref name="skin"/> of a NIF, <paramref name="worn"/> =
    ''' put on an actor.</summary>
    Friend Function BonesVerdictOf(nif As NifFile, skin As INiObject, worn As Boolean) As SkinBonesVerdict
        Dim juego = NifSceneVisibility.TracedEngine(nif)
        Dim enlaces = If(TryCast(skin, INiSkin)?.Bones?.Indices?.ToList(), New List(Of Integer))
        Dim bsSkin = TryCast(skin, BSSkin_Instance)
        Dim niSkin = TryCast(skin, NiSkinInstance)
        If juego.HasValue AndAlso Not juego.Value AndAlso bsSkin IsNot Nothing Then
            Dim bd = TryCast(nif.GetBlock(bsSkin.Data), BSSkin_BoneData)
            If bd Is Nothing Then Return New SkinBonesVerdict(SkinBonesFault.Crash, "Fallout 4 crashes updating this model: its BSSkin::Instance has no BSSkin::BoneData")
            If enlaces.Count = 0 Then Return New SkinBonesVerdict(SkinBonesFault.Crash, "Fallout 4 crashes updating this model: its BSSkin::Instance has no bone")
            Dim entradas = If(bd.BoneList Is Nothing, 0, bd.BoneList.Count)
            If entradas < enlaces.Count Then
                Return New SkinBonesVerdict(SkinBonesFault.Undefined, $"Fallout 4 reads past this skin's bone data ({enlaces.Count} bones, {entradas} entries): the result is undefined")
            End If
            ' more entries than bones: the palette and the union read the entry of each of the instance's bones and no other (their loops run
            ' on the instance's count [skin+0x38]: 0x14182E2FF..31D / 0x14182E508..50B, 0x1416D7D5A / 0x1416D7E20..E38): the rest is never read
            Return SinResolver(nif, enlaces, enlaces.Count, worn, "Fallout 4")
        End If
        If juego.HasValue AndAlso juego.Value AndAlso niSkin IsNot Nothing Then
            Dim datos = TryCast(nif.GetBlock(niSkin.Data), NiSkinData)
            If datos Is Nothing Then Return New SkinBonesVerdict(SkinBonesFault.Crash, $"Skyrim SE crashes loading this model: its {skin.GetType().Name} has no NiSkinData")
            Dim n = If(datos.BoneList Is Nothing, 0, datos.BoneList.Count)
            If n = 0 Then
                Return New SkinBonesVerdict(SkinBonesFault.Undefined, "Skyrim SE reads this skin's bone array before writing it (a NiSkinData with no bone): the result is undefined")
            End If
            If enlaces.Count < n Then
                Return New SkinBonesVerdict(SkinBonesFault.Undefined, $"Skyrim SE reads past this skin's bone links ({enlaces.Count} links, {n} bones): the result is undefined")
            End If
            ' more links than the NiSkinData's bones: LinkObject reads every link (0x140F09796..7B9) but the world array, the union, the palette
            ' and the attach run on the NiSkinData's count (0x140F097BB..805, 0x140F09D04, 0x1410158A3, 0x14021D724..728): the links past it are
            ' never used - nor their nodes (SinResolver looks at the first n)
            Return SinResolver(nif, enlaces, n, worn, "Skyrim SE")
        End If
        ' no game traced, or a skin class the NIF's game is not traced with here (coordinator's decision of 17-dec-2026): "not traced", not drawn, with the
        ' notice. S9 does not change it: whether the piece is the other game's is NifSceneVisibility.NifOfOtherGame's question
        If enlaces.Count = 0 Then
            Return New SkinBonesVerdict(SkinBonesFault.Undefined, $"A {skin.GetType().Name} with no bone, not traced for this NIF's game: the preview cannot place it")
        End If
        Dim k = enlaces.FindIndex(Function(i) BoneNode(nif, i) Is Nothing)
        If k >= 0 Then
            Return New SkinBonesVerdict(SkinBonesFault.Undefined, $"Bone {k} of this {skin.GetType().Name} names no node, not traced for this NIF's game: the preview cannot place it")
        End If
        Dim nDatos = BoneDataTransforms(nif, TryCast(skin, INiSkin)).Count
        If nDatos <> enlaces.Count Then
            Return New SkinBonesVerdict(SkinBonesFault.Undefined, $"This {skin.GetType().Name} has {enlaces.Count} bones and {nDatos} bone data entries, not traced for this NIF's game: the preview cannot place it")
        End If
        Return New SkinBonesVerdict(SkinBonesFault.None, Nothing, enlaces.Count)
    End Function

    ''' <summary>The first of the <paramref name="n"/> bones the engine reads whose link names no node: CRASH put on an actor, UNDEFINED
    ''' otherwise (BonesVerdictOf).</summary>
    Private Function SinResolver(nif As NifFile, enlaces As List(Of Integer), n As Integer, worn As Boolean, juego As String) As SkinBonesVerdict
        For k = 0 To n - 1
            If BoneNode(nif, enlaces(k)) IsNot Nothing Then Continue For
            If worn Then Return New SkinBonesVerdict(SkinBonesFault.Crash, $"{juego} crashes putting on this model: bone {k} of its skin names no node")
            Return New SkinBonesVerdict(SkinBonesFault.Undefined, $"{juego} leaves the palette of bone {k} unwritten (its link names no node): the result is undefined")
        Next
        Return New SkinBonesVerdict(SkinBonesFault.None, Nothing, n)
    End Function

End Module

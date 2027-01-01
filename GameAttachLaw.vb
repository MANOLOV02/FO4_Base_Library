Imports System.IO
Imports NiflySharp
Imports NiflySharp.Blocks

''' <summary>How the game puts the NIF a shape comes from into an actor (Fallout4.exe 1.11.240; Tools\re-docs\RE_FO4_SKINNED_ATTACH_2026-10-19\re.md sections 1 and 9).
''' The host that knows the record path sets it (IRenderableShape.GameAttach); a loose NIF stays Unknown and no attach law is applied.</summary>
Public Enum GameAttachKind
    ''' <summary>No record path known (a loose NIF, a picker without a record): no attach law.</summary>
    Unknown = 0
    ''' <summary>The model of an ARMA of a worn ARMO (skin or outfit): BipedAnim 0x140359BA0 (ARMO 0x1D / LIGH 0x22 with a model name,
    ''' 0x14035A1A4..A1D1) -&gt; 0x14035DC20 -&gt; AttachSkinnedObject 0x14035E960 when the tree has a skinned geometry (0x1403602D0).</summary>
    BipedWorn = 1
    ''' <summary>An OMOD model attached by connect point (NPC_ mods: 0x14050AF40 -&gt; 0x140247F90 -&gt; the clones 0x140434C70, the hang
    ''' 0x140434F60 -&gt; 0x1404352F0 -&gt; 0x14186EF40 (0x140435348) -&gt; 0x14186F330; ARMO mods after the biped attach, 0x14035F550 -&gt;
    ''' 0x140247F90, the same chain on the ARMA's 3D): the clone hangs whole at the connect point. 0x1404350D0 is not in this chain (its
    ''' callers are 0x14050C203, 0x14098FB7F, 0x140990E00, 0x1409917CC and 0x140992030).</summary>
    ConnectPoint = 2
    ''' <summary>A head part (the FaceGen path, not the biped).</summary>
    HeadPart = 3
    ''' <summary>A *_faceBones.nif: the game derives it from a drawn model's path (0x140653410, string 0x1424D6D58 '_faceBones.nif', callers
    ''' 0x14045F780 / 0x14061C960 / 0x1406870D0) and only reads it as face input (biped: 0x14035EA12..EB1C, released at 0x14035EB0A, never
    ''' attached; head parts: the FaceGen bake). No record of the 8 masters names a *_faceBones.nif as a model (census ola 7b).</summary>
    FaceBonesInput = 4
    ''' <summary>The model of an ARTO an ARMA names (ArtObjectLaw): a ModelReferenceEffect 0x140B8F2C0 the biped creates (0x14035FF10), loaded apart (0x140429E20 -&gt; 0x14042A180) and hung from
    ''' the actor's nodes its "AttachT" names (0x140326000), not by the biped. Skyrim SE: the one a permanent ability shows (0x1405DB287, hung by 0x1405D78F0 -&gt; 0x1401F6170).</summary>
    ArtObject = 5
End Enum

''' <summary>Ola 7b ronda 3 (r19i-01): which rest-layer law of a skinned shape mounted on the skeleton the trace covers
''' (GameAttachLaw.RestTraceOf, its one owner; NodeRestLayer.NoteMounted applies it). Traced on Fallout4.exe 1.11.240 only, for the biped and
''' the connect point (re.md 1.2, 2, 9.6); everything else - Skyrim SE, Fallout 4's head parts (the FaceGen path), *_faceBones files, loose
''' NIFs - keeps the law before 7b. rev-99: a loose NIF is told apart (Loose) from what is not traced.</summary>
Friend Enum RestLawTrace
    ''' <summary>Not traced: the chains the shape draws as the file or by the skeleton are noted as before 7b (the V1 notice).</summary>
    Untraced = 0
    ''' <summary>Fallout 4's biped (BipedWorn): only a skin bone the skeleton does not resolve, by its own controller - the bone the biped
    ''' re-parents (0x14035F9B3..F9C8; F2). A resolved bone (F1), an ancestor (F4) and the skin root reach no skin (0x14035F890 -&gt; 0x1416C6510,
    ''' 0x14035EE98).</summary>
    Biped = 1
    ''' <summary>Fallout 4's connect point (ConnectPoint): nothing (the clone hangs whole at the connect point, re.md 9.6).</summary>
    ConnectPoint = 2
    ''' <summary>An art object (ArtObject): nothing - its whole model rests by its own controllers and its own graph (re.md 1.6), its skin on its own bones.</summary>
    ArtObject = 4
    ''' <summary>rev-99 of the S5 closing (coordinator 25-nov, applying D-S5-19): a loose piece - no actor put it on, so no rest law of the
    ''' game's dressing applies by the user's decision (D-S5-19: drawn as its file), not for want of a trace. Its mounted chains are noted
    ''' apart (NodeRestLayer.NoteMounted -&gt; ChainReport.LooseExcluded) under the Info notice LooseMountedAtRest, which says nothing of the
    ''' game; Untraced keeps only what truly has no trace (an actor's piece of Skyrim SE, a head part, a *_faceBones file).</summary>
    Loose = 3
End Enum

''' <summary>THE ATTACH LAWS the preview applies to a shape, one owner (ola 7b; S5 F2 P1: both games, BipedAttachFateOf): which path the
''' game puts the shape's NIF through, what the biped's attach leaves out of the actor, where the drawn chain of its NIF starts
''' (ChainOriginOf), and the notices that say it.</summary>
Public Module GameAttachLaw

    ''' <summary>A *_faceBones.nif: the name the engine builds from a model path by appending "_faceBones.nif" (0x140653410), compared
    ''' case-insensitively as the engine's own test does (tolower per char, 0x140361879 / 0x140361884).</summary>
    Public Function IsFaceBonesFile(filePath As String) As Boolean
        If String.IsNullOrEmpty(filePath) Then Return False
        Return Path.GetFileName(filePath).EndsWith("_faceBones.nif", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>The attach path of a shape: a Fallout 4 *_faceBones.nif is face input whatever the host declared (the file is never
    ''' attached), else what the host declared. The one rule both implementers of IRenderableShape.GameAttach read. Ola 7b ronda 3
    ''' (r19i-02): only a Fallout 4 NIF (TracedGame) - the name is Fallout4.exe's (0x140653410); Skyrim SE has no such file: 0 entries named
    ''' *_facebones.nif in its 99 archives and its loose Meshes (the reviewer's count, r19i-02, and Census7b "facebones sse"; Fallout 4: 484).</summary>
    Public Function Resolve(sourcePath As String, nif As NifFile, declared As GameAttachKind) As GameAttachKind
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("ga-no-facebones-precedence") Then Return declared
        ' ronda 3 directed mutant (ParityGate fo4-attach-law [facebones-juego]): the _faceBones rule without the game's condition
        If Fo4GBufferConstants.GateMutantOn("ga-facebones-any-game") Then Return If(IsFaceBonesFile(sourcePath), GameAttachKind.FaceBonesInput, declared)
#End If
        Return If(IsFaceBonesFile(sourcePath) AndAlso TracedGame(nif), GameAttachKind.FaceBonesInput, declared)
    End Function

    ''' <summary>THE BIPED'S SKINNED ATTACH leaves <paramref name="shape"/> in the root it releases or in a subtree it removes
    ''' (BipedAttachFate.Outside, BipedAttachFateOf): Fallout 4's AttachSkinnedObject 0x14035E960 walks only the root's DIRECT children
    ''' (0x14035ED1A..EECA), RemoveChild's a child that is not a geometry with its subtree (0x14035ED52..EDBB, RemoveChild = vt+0x1E8 =
    ''' 0x1416BE860), leaves an unskinned geometry in the root ([geo+0x140] = 0: 0x14035EDED..EE00) the caller releases (0x14035A719);
    ''' Skyrim SE's 0x14021D170 the same with GetAsBSGeometry (S6b / S6c / S6d-0): the direct children that are not GetAsBSGeometry are
    ''' removed and released (0x14021D504..561, 0x14021D8E6..91C), an unskinned BSTriShape and the nested ones stay in the root the biped does
    ''' not keep (0x140219CCE: [entry+0x20] = what is mounted). The game does not draw it. Ola SSE S5 F5.3 (U10, user decision 11-nov-2026:
    ''' the composite as the game + notice, the piece view drawn + notice) is this one seat, written by S5 F2 P1 / P2 for both games
    ''' (BipedAttachFateOf; a model without skinned geometry hung whole from a bone by name or from NPC Root [Root], 0x14021F3B0,
    ''' 0x140219C7A..CA4: WholeMountOf; a BSFadeNode root child by child, 0x14021CFC8..D03B: SseFadeFate).
    ''' <para>It reads only what a load fixes (the NIF's tree and skin instances, the host's declared path): the preview evaluates it once
    ''' per mesh, when the mesh is built (RenderableMesh, through NifSceneVisibility.OutsideAttachOf), never per frame (p7b-01).</para></summary>
    Friend Function OutsideSkinnedAttach(shape As IRenderableShape) As Boolean
        Return BipedAttachFateOf(shape).Fate = BipedAttachFate.Outside
    End Function

    ''' <summary>S5 F2.2 (re\hueco_capas.md 5, user decision 19-nov-2026 (3)): the biped's skinned attach keeps <paramref name="shape"/> -
    ''' a skinned direct child of the root moved into the actor (BipedAttachFate.Kept) - so the NIF's own nodes are not its ancestors
    ''' in the game any more: the attach hangs it from the attach parent itself or from a new NiNode under it (Fallout 4 0x14035EEA3; the
    ''' new node when two or more skinned geometries are kept, 0x14035EC52..ECCA; Skyrim SE 0x14021D851) and the caller releases the NIF's
    ''' root (Fallout 4 0x14035A719; re.md 1.1). The node laws of NifSceneVisibility (C-ANC, a NiVisController of an ancestor, pto 14) then read none
    ''' of the NIF's nodes (NifChainOrigin.Remounted). It reads only what a load fixes, as OutsideSkinnedAttach: a mesh evaluates it once,
    ''' when it is built (RenderableMesh).</summary>
    Friend Function KeptBySkinnedAttach(shape As IRenderableShape) As Boolean
        Return BipedAttachFateOf(shape).Fate = BipedAttachFate.Kept
    End Function

    ''' <summary>S5 F2 P1 (out\s5f2\diseno_raiz\propuesta_raiz.md 5.1, rev-r-21): what the biped does with a worn shape - ONE seat for the two
    ''' games (BipedAttachFateOf).</summary>
    Friend Enum BipedAttachFate
        ''' <summary>No biped law: not a BipedWorn shape, or a NIF of neither traced game (NifSceneVisibility.TracedEngine Nothing: a bsver
        ''' 83 NIF, among others).</summary>
        NotApplied
        ''' <summary>The NIF is put on whole, its root's local the identity (L1): Fallout 4 with no skinned geometry in the tree
        ''' (0x1403602D0 -&gt; 0x14035A4CF..A4F1 -&gt; 0x14035D4F0); Skyrim SE with no GetAsBSGeometry geometry with a skin (S6a, 0x14021CD70),
        ''' with no skinned GetAsBSGeometry direct child (S6b: the direct GetAsBSGeometry children stay, 0x14021D504..55B), or a BSFadeNode
        ''' root whose last direct child returns 0 (S6d-0: each direct child's translation := 0, S6e 0x14021D26B..28F).</summary>
        Whole
        ''' <summary>The game does not put the model on (NotMountedCause): the root is not a node (L6: Fallout 4 F7 0x14035A3DA..3E6, Skyrim SE
        ''' S2 0x140219972..998), Skyrim SE's S6d-1 or S6d-x.</summary>
        NotMounted
        ''' <summary>A skinned direct child of the root moved into the actor: Fallout 4 0x14035EEA3; Skyrim SE a skinned GetAsBSGeometry
        ''' direct child of a root that is not a BSFadeNode (S6c, 0x14021D851).</summary>
        Kept
        ''' <summary>Left in the root the caller releases or in a removed subtree (OutsideSkinnedAttach): the game does not draw it.</summary>
        Outside
    End Enum

    ''' <summary>Why the biped does not put the model on (BipedAttachFate.NotMounted).</summary>
    Friend Enum NotMountedCause
        None
        ''' <summary>L6: the NIF's root (ModelRoot) is not a node - GetAsNiNode 0 (Fallout 4 vt+0x20, 0x14035A3DA..3E6; Skyrim SE vt+0x18,
        ''' 0x140219972..998 -&gt; 0x140219D57): nothing is put on.</summary>
        RootNotNode
        ''' <summary>S6d-1: a BSFadeNode root (RTTI 0x1433D3C88) whose LAST direct child (0x14021D02A: each call overwrites the previous) is a
        ''' node with a skinned GetAsBSGeometry child: the dispatcher returns that shape (0x14021D710..71F), the byte is 1 so 0x140219CA4
        ''' does not run, and 0x140219CCE stores it in the biped entry; nothing hangs it from the actor afterwards (rule-9 stop of the design,
        ''' propuesta_raiz.md 15, Traza 1).</summary>
        SseFadeLastChildSkinned
        ''' <summary>S6d-x (1): a direct child of the BSFadeNode root is a BSGeometry with an alpha property: 0x14021FC10 (0x14021D1FF) and
        ''' 0x14021FA20 read [+0x118] / [+0x122] / [+0x124] as a node's children without a node test; BSGeometry's ctor 0x140EFC4B0 keeps the
        ''' model sphere at +0x110..11F and the alpha / shader at +0x120 / +0x128, so the words are bits of the alpha pointer and [+0x118] is
        ''' dereferenced: the game crashes.</summary>
        SseFadeChildAlpha
        ''' <summary>S6d-x (2): a direct child of the BSFadeNode root carries the extra "DVPG" (0x14021D354..369): with parent 0,
        ''' 0x140FDDAC0(0, "Weapon") gives 0 (0x140FDDAE2) and 0x140EEAC90 -&gt; 0x140EEB530 writes on the null node (0x140EEB587): the game
        ''' crashes.</summary>
        SseFadeChildDvpg
        ''' <summary>S5 F2 P2 (L2, S7d): a Skyrim SE whole model of S6b / S6d-0 (the predicate's byte 1, 0x140219C7A) without a destination -
        ''' no "Prn" string extra on its root, or no node of that name in the actor's skeleton: 0x14021F3B0 does not hang it (0x14021F680 -&gt;
        ''' 0x14021F7C3) and its caller's AttachChild (0x140219CA4) runs only with the byte 0. Recorded by the host that mounts the actor
        ''' (MountWhole); BipedAttach.CauseShape = the Prn's text, Nothing without one.</summary>
        SseWholeWithoutTarget
        ''' <summary>S6 (parada A of group 5, coordinator 5-dec-2026 applying P-V-2): the dispatcher's loop (0x14021D000..D03B) walks the CLONE's
        ''' children array up to its count word [+0x122] and passes each entry to 0x14021D170 with no null test (0x14021D01E -&gt; 0x14021D025), whose
        ''' first call 0x14021FC10 (0x14021D1FF) compacts that entry's children (0x14021FA20 reads [child+0x110+0x14]): a null entry crashes the
        ''' game. The clone keeps a null entry when a child follows it (SseCloneChildSlots). Its notice is the geometry crash's
        ''' (FrameNoticeId.SseGeometryCrashesTheGame, RenderableMesh.GeometryCrashReason): every shape of the model, not drawn in any view.
        ''' Last of the enum so the members before it keep their values.</summary>
        SseFadeChildNull
    End Enum

    ''' <summary>S5 F2 P2 (L2): which branch of the biped put a model on whole (BipedAttach.WholePath), the input of WholeMountOf's fallback.</summary>
    Friend Enum WholePath
        ''' <summary>Not a whole model (BipedAttach.Fate is not Whole).</summary>
        None
        ''' <summary>Fallout 4: no skinned geometry in the tree (0x1403602D0 -&gt; 0x14035A4DA..4F1 -&gt; 0x14035D4F0).</summary>
        Fo4
        ''' <summary>Skyrim SE S6a: no GetAsBSGeometry geometry with a skin (0x14021CD70 = 0); the predicate's byte stays 0 (0x14021CECD).</summary>
        SseNoGeometrySkin
        ''' <summary>Skyrim SE S6b: a skinned tree with no skinned GetAsBSGeometry direct child (0x14021D083..D122); the byte is 1.</summary>
        SseNoKeptChild
        ''' <summary>Skyrim SE S6d-0: a BSFadeNode root whose last direct child returned 0 (0x14021D088 -&gt; 0x14021D0E6, 0x14021D122); the
        ''' byte is 1.</summary>
        SseFadeLastZero
    End Enum

    ''' <summary>BipedAttachFateOf's result: the fate, why a model is not put on, the S6d-x child it names, and S6e.</summary>
    Friend Structure BipedAttach
        Friend ReadOnly Fate As BipedAttachFate
        Friend ReadOnly Cause As NotMountedCause
        ''' <summary>S6d-x: the name of the direct child that crashes the game.</summary>
        Friend ReadOnly CauseShape As String
        ''' <summary>S6d-0 / S6e (0x14021D26B..28F, 0x14021D01E): each direct child of the root enters the chain with its translation 0.</summary>
        Friend ReadOnly RootChildrenTranslationZero As Boolean
        ''' <summary>The game of the law (NifSceneVisibility.TracedEngine): True Skyrim SE. Read only when Fate is not NotApplied.</summary>
        Friend ReadOnly IsSse As Boolean
        ''' <summary>S5 F2 P2: the branch that puts the model on whole (Fate Whole), WholePath.None otherwise.</summary>
        Friend ReadOnly WholeBranch As WholePath
        Friend Sub New(fate As BipedAttachFate, isSse As Boolean, Optional cause As NotMountedCause = NotMountedCause.None,
                       Optional causeShape As String = Nothing, Optional rootChildrenTranslationZero As Boolean = False,
                       Optional wholeBranch As WholePath = WholePath.None)
            Me.Fate = fate : Me.IsSse = isSse : Me.Cause = cause : Me.CauseShape = causeShape
            Me.RootChildrenTranslationZero = rootChildrenTranslationZero
            Me.WholeBranch = If(fate = BipedAttachFate.Whole, wholeBranch, WholePath.None)
        End Sub
    End Structure

    ''' <summary>The stream's top objects, in the footer's order (NiHeader.RootBlockIds; block 0 when the footer lists none, as NiflySharp writes it,
    ''' NiHeader.WriteFooter); Nothing for an index outside the blocks. The one reader of the footer.</summary>
    Friend Function StreamRoots(nif As NifFile) As List(Of NiObject)
        Dim roots As New List(Of NiObject)
        If nif?.Blocks Is Nothing OrElse nif.Blocks.Count = 0 Then Return roots
        Dim ids = nif.Header?.RootBlockIds
        If ids IsNot Nothing AndAlso ids.Count > 0 Then
            For Each i In ids
                roots.Add(If(CInt(i) >= 0 AndAlso CInt(i) < nif.Blocks.Count, TryCast(nif.Blocks(CInt(i)), NiObject), Nothing))
            Next
        Else
            roots.Add(TryCast(nif.Blocks(0), NiObject))
        End If
        Return roots
    End Function

    ''' <summary>S6 audit r2 au-18: THE ONE OWNER OF THE LOADED MODEL'S ROOT - what the model loader does with the stream's roots
    ''' (StreamRoots). ModelRoot and LoaderRootObjects read it. RE-Tooling docs\s6\impl\re\out\au01_re.txt, au01_slots.txt,
    ''' au01_fo4_fade_re.txt:
    ''' <list type="bullet">
    ''' <item>Skyrim SE (BSModelDB's reader 0x140FC86E0): with at least one root and root 0 a node (vt+0x18, 0x140FC8874..8898) root 0 alone -
    ''' the other roots are not in the model; otherwise a new NiNode (0x128 bytes, ctor 0x140EE1940) whose children are, in order, the roots
    ''' that are a node, a BSGeometry or a NiGeometry (vt+0x18 / +0x38 / +0x68, 0x140FC88B1..895F; SetAt vt+0x1E0 = 0x140EE2100) - a node with
    ''' no chain of its own: its children are what the walk visits. The root (kept or new) is the one handed to the shader manager's walk
    ''' (0x140FC89DC..89DF: rdx = rdi, vfunc +0x60 -&gt; 0x1410194E0).</item>
    ''' <item>Fallout 4 (0x1417B39B0): with EXACTLY one root and it a node (0x1417B3B75 cmp 1; vt+0x20) that root; otherwise a new node with
    ''' each root that is a node or a BSGeometry (vt+0x20 / +0x40 / +0x70; SetAt vt+0x208 = 0x1416BEC20), the nulls compacted. The BSFadeNode
    ''' Fallout 4 builds from a single node root under [args+8] bit 0x10 (0x14217C970) is outside S6 (user decision of 5-dec-2026): here
    ''' that root is the file's.</item>
    ''' </list>
    ''' Kept = the file's root the loader keeps as the model's root; Nothing when it builds the new node, whose children are Hung. FileRoot =
    ''' the first root of the stream (Nothing for an index outside the blocks). Another game (TracedEngine Nothing): FileRoot kept.</summary>
    Private Function LoaderRoot(nif As NifFile) As (FileRoot As NiObject, Kept As NiObject, Hung As List(Of NiObject))
        Dim hung As New List(Of NiObject)
        Dim roots = StreamRoots(nif)
        If roots.Count = 0 Then Return (Nothing, Nothing, hung)
        Dim fileRoot = roots(0)
        Dim juego = NifSceneVisibility.TracedEngine(nif)
        If Not juego.HasValue Then Return (fileRoot, fileRoot, hung)
        If TypeOf fileRoot Is NiNode AndAlso (juego.Value OrElse roots.Count = 1) Then Return (fileRoot, fileRoot, hung)
        For Each o In roots
            If o Is Nothing Then Continue For
            ' the wrapper's classes: Skyrim SE a node, a BSGeometry (BSTriShape and NiParticles families) or a NiGeometry; Fallout 4 a node or a
            ' BSGeometry (its vt+0x70 null in every class au01_slots.txt reads)
            Dim entra = TypeOf o Is NiNode OrElse TypeOf o Is BSTriShape OrElse
                        If(juego.Value, TypeOf o Is NiGeometry, TypeOf o Is NiParticles)
            If entra Then hung.Add(o)
        Next
        Return (fileRoot, Nothing, hung)
    End Function

    ''' <summary>THE LOADED MODEL'S ROOT as one object (LoaderRoot, its one owner): the file's root the loader keeps - in the corpus every
    ''' NIF of both games (one root and it a node: out\au01_raices_sse.txt 28.969, au01_raices_fo4.txt 225.145), so the readers that need
    ''' the root as an object (the biped's clone, the mounted root, the rest layer's root local, the scene's name) read the loader's root.
    ''' When the loader builds a new node (several roots, or root 0 not a node; LoaderRootObjects lists what it hangs) this gives the
    ''' stream's first root: the new node is not modelled by those readers (0 NIFs in either corpus; audit r2 au-18, raised to the
    ''' coordinator with the reader list) - the walks of the loaded scene read LoaderRootObjects, which has it.</summary>
    Friend Function ModelRoot(nif As NifFile) As NiObject
        Dim r = LoaderRoot(nif)
        Return If(r.Kept, r.FileRoot)
    End Function

    ''' <summary>S6 audit r3 au-25: THE LOADED MODEL'S ROOT WHEN IT IS ONE OF THE FILE'S (LoaderRoot.Kept, its one owner); Nothing when the
    ''' loader builds the new node (several roots, or root 0 not a node), a node it constructs with no extra data. The extra data on the
    ''' loaded root is read by its one owner, Nifcontent_Class_Manolo.ExtraDataDeRaizCargada.</summary>
    Friend Function LoaderKeptRoot(nif As NifFile) As NiObject
        Return LoaderRoot(nif).Kept
    End Function

    ''' <summary>S6 audit r1 au-01 (the hole of impl\AVANCE.md:158): THE OBJECTS THE MODEL LOADER HANGS FROM THE STREAM'S ROOTS, in order
    ''' (LoaderRoot, its one owner): the kept root alone, or the children of the new node - the walks of the loaded scene start here
    ''' (NifContent.ControladoresPorTarget, SseLoaderLaw.EmitterMeshes). Another game (TracedEngine Nothing): ModelRoot.</summary>
    Friend Function LoaderRootObjects(nif As NifFile) As List(Of NiObject)
        Dim r = LoaderRoot(nif)
        If r.Kept IsNot Nothing Then Return New List(Of NiObject) From {r.Kept}
        Return r.Hung
    End Function

    ''' <summary>THE BIPED'S ATTACH of <paramref name="shape"/>, both games (S5 F2 P1, propuesta_raiz.md 5.1): the one evaluation
    ''' OutsideSkinnedAttach, KeptBySkinnedAttach, AttachNoticeOf and ChainOriginOf read. It reads only what a load fixes (the NIF's tree,
    ''' its skin instances and extra data, the host's declared path): a mesh evaluates it once, when it is built. What needs the actor's
    ''' skeleton (the Prn's node, S6b / S6d-0 without it: NotMounted, S7d) is WholeMountOf's (P2, ParityGate whole-mount-law [wm-fallback]).
    ''' <para>S5 F7f (user decision D-S5-19 of 23-nov-2026, "Todo lo que asuma que es ropa, no lo hagas. Es como el archivo"): the biped puts on only
    ''' an actor's piece - IsActorPiece, the one trigger of every worn law (NPC Manager's NPC and its NpcRenderHost editors, the gates' worn
    ''' scenes); a loose piece in any host (Wardrobe Manager alone or on the preset's body, Nif Explorer, Item Sorter, SafeScrap, FabricRender,
    ''' the selectors) is NotApplied and is drawn as its file, with no notice of the biped's attach: nothing in the app knows it is worn.</para></summary>
    Friend Function BipedAttachFateOf(shape As IRenderableShape) As BipedAttach
        ' pre-S7 paso 9, rev9-01: one Link of the shape's NIF for its fate's walks (DirectChildren, TreeHasSkin, Padre)
        Using NifStaticState.Ambito(shape?.NifContent)
            Return BipedAttachFateOfEnElAmbito(shape)
        End Using
    End Function

    ''' <summary><see cref="BipedAttachFateOf"/>'s body, inside the scope its wrapper opens (NifLinkLaw).</summary>
    Private Function BipedAttachFateOfEnElAmbito(shape As IRenderableShape) As BipedAttach
        Dim actorPiece = IsActorPiece(shape)
        Dim worn = shape IsNot Nothing AndAlso shape.GameAttach = GameAttachKind.BipedWorn
#If DEBUG Then
        ' The d19-loose-worn directed mutant (ParityGate biped-fate-law [d19-loose], worn-root-law [raiz-local], fo4-attach-law, moved-bones
        ' [s6f-loose]; WmMismaEscenaGate [wm-file-world]): the law before D-S5-19 - every loose piece put on by the biped as Wardrobe Manager's
        ' was since ola 7b (declared BipedWorn: Outside cut, L1 / L5, S6f, the biped's rest layer).
        If Fo4GBufferConstants.GateMutantOn("d19-loose-worn") AndAlso shape IsNot Nothing AndAlso Not actorPiece Then
            actorPiece = True
            worn = worn OrElse shape.GameAttach = GameAttachKind.Unknown
        End If
#End If
        If Not actorPiece Then Return New BipedAttach(BipedAttachFate.NotApplied, False)
#If DEBUG Then
        ' ParityGate fo4-attach-law directed mutants (Fo4GBufferConstants.GateMutantOn, the one switch): the law applied to a connect-point part
        If Fo4GBufferConstants.GateMutantOn("ga-connectpoint-applies") Then worn = worn OrElse shape.GameAttach = GameAttachKind.ConnectPoint
#End If
        If Not worn Then Return New BipedAttach(BipedAttachFate.NotApplied, False)
        Dim nif = shape.NifContent
        Dim ns = shape.NifShape
        If nif Is Nothing OrElse ns Is Nothing Then Return New BipedAttach(BipedAttachFate.NotApplied, False)
        Dim engine = NifSceneVisibility.TracedEngine(nif)
        If Not engine.HasValue Then Return New BipedAttach(BipedAttachFate.NotApplied, False)
        Dim isSse = engine.Value
#If DEBUG Then
        ' ParityGate biped-fate-law / fo4-attach-law [ley-sse] directed mutant: the cut before P1 (the law traced on Fallout4.exe only)
        If isSse AndAlso Fo4GBufferConstants.GateMutantOn("bf-sse-cut") Then Return New BipedAttach(BipedAttachFate.NotApplied, False)
#End If
        Dim root = TryCast(ModelRoot(nif), NiNode)
#If DEBUG Then
        ' ParityGate worn-root-law [raiz-nodo]'s directed mutant (rev-L5a-2): L6 lost - a root that is not a node treated as no law
        If root Is Nothing AndAlso Fo4GBufferConstants.GateMutantOn("wr-root-not-node-applies") Then Return New BipedAttach(BipedAttachFate.NotApplied, False)
#End If
        If root Is Nothing Then Return New BipedAttach(BipedAttachFate.NotMounted, isSse, NotMountedCause.RootNotNode)
        Dim a = If(isSse, SseFate(nif, ns, root), Fo4Fate(nif, ns, root))
        ' S5 F2 P2 (L2, S7d): a whole model the host's mount found no destination for, on a branch whose byte is 1 (S6b / S6d-0): not put on.
        Dim mount = TryCast(shape, IRuntimeSkinOverride)?.WholeMountResult
        If a.Fate = BipedAttachFate.Whole AndAlso mount.HasValue AndAlso mount.Value.Destination = WholeMountDestination.NotMounted Then
            Return New BipedAttach(BipedAttachFate.NotMounted, isSse, NotMountedCause.SseWholeWithoutTarget, mount.Value.Target)
        End If
        Return a
    End Function

    ''' <summary>Fallout 4 (re.md 1.1): no skinned geometry in the tree (0x1403602D0) -&gt; Whole; else a skinned direct child of the root is
    ''' Kept (0x14035EEA3) and every other shape Outside (0x14035ED52..EE00).</summary>
    Private Function Fo4Fate(nif As Nifcontent_Class_Manolo, ns As INiShape, root As NiNode) As BipedAttach
        Dim skinnedTree = TreeHasSkin(nif, root, New HashSet(Of INiObject)(ReferenceEqualityComparer.Instance))
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("ga-no-treehasskin") Then skinnedTree = True
#End If
        If Not skinnedTree Then Return New BipedAttach(BipedAttachFate.Whole, False, wholeBranch:=WholePath.Fo4)
        ' pre-S7 paso 9 (rv-36 table A): the clone's parent [clone+0x128] is the engine's (NifLinkLaw: the LAST NiNode that links it)
        Dim keptByAttach = EngineSkinLaw.HasSkin(nif, ns) AndAlso Padre(nif, ns) Is root
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("ga-no-direct-child") Then keptByAttach = EngineSkinLaw.HasSkin(nif, ns)
        If Fo4GBufferConstants.GateMutantOn("ga-unskinned-kept") Then keptByAttach = Padre(nif, ns) Is root
#End If
        Return New BipedAttach(If(keptByAttach, BipedAttachFate.Kept, BipedAttachFate.Outside), False)
    End Function

    ''' <summary>Skyrim SE (propuesta_raiz.md 2.4 S6a..S6e): the dispatcher 0x14021CE30.
    ''' <list type="bullet">
    ''' <item>S6a: no GetAsBSGeometry geometry with a skin in the tree (0x14021CD70) -&gt; the dispatcher returns 0 and the clone goes whole
    ''' by 0x14021F3B0 (Whole).</item>
    ''' <item>S6d: a root deriving from BSFadeNode (0x14021CE73..EAB; NifSceneVisibility.SseAsFadeNode) -&gt; SseFadeFate.</item>
    ''' <item>S6b / S6c: 0x14021D170(clone, parent) RemoveChild's the direct children that are not GetAsBSGeometry, with their subtrees
    ''' (0x14021D504..55B). With a skinned GetAsBSGeometry direct child (S6c) each such child is mounted (Kept, 0x14021D851) and the rest
    ''' stays in the root, which is not hung (Outside); with none (S6b, 0x14021D083..D122: [rsp+0x48] written only at 0x14021D333 /
    ''' 0x14021D71F) the dispatcher returns 0 and the clone goes whole by 0x14021F3B0 with what is left: the direct GetAsBSGeometry
    ''' children (Whole), the removed subtrees Outside.</item>
    ''' </list></summary>
    Private Function SseFate(nif As Nifcontent_Class_Manolo, ns As INiShape, root As NiNode) As BipedAttach
        If Not SseTreeHasGeometrySkin(nif, root, New HashSet(Of INiObject)(ReferenceEqualityComparer.Instance)) Then
            Return New BipedAttach(BipedAttachFate.Whole, True, wholeBranch:=WholePath.SseNoGeometrySkin)
        End If
        If NifSceneVisibility.SseAsFadeNode(root) Then Return SseFadeFate(nif, ns, root)
        Dim direct = Padre(nif, ns) Is root                                                      ' pre-S7 paso 9 (rv-36 A): the engine's parent
        Dim geom = SseLoaderLaw.GetAsBSGeometry(TryCast(ns, NiObject), nif)
        Dim anyKept = DirectChildren(nif, root).Any(Function(c) SseLoaderLaw.GetAsBSGeometry(c, nif) AndAlso EngineSkinLaw.HasSkin(nif, DirectCast(c, INiShape)))
        If Not anyKept Then
#If DEBUG Then
            ' ParityGate biped-fate-law directed mutant: S6b as Fallout 4's (the skinned tree released: every shape outside)
            If Fo4GBufferConstants.GateMutantOn("bf-sse-nokept-release") Then Return New BipedAttach(BipedAttachFate.Outside, True)
#End If
            Return New BipedAttach(If(direct AndAlso geom, BipedAttachFate.Whole, BipedAttachFate.Outside), True, wholeBranch:=WholePath.SseNoKeptChild)
        End If
        Return New BipedAttach(If(direct AndAlso geom AndAlso EngineSkinLaw.HasSkin(nif, ns), BipedAttachFate.Kept, BipedAttachFate.Outside), True)
    End Function

    ''' <summary>S6d (propuesta_raiz.md 2.4, ronda 4): a BSFadeNode root with a skinned tree. 0x14021D170(child, parent = 0) runs for each
    ''' direct child in the order of the clone's children array (0x14021CFC8..D03B) and the dispatcher returns what the LAST one returned
    ''' (0x14021D02A). With parent 0 it creates no node (0x14021D2DE), hangs nothing (0x14021D836..83E), RemoveChild's the child's own
    ''' children that are not GetAsBSGeometry (0x14021D504..561) and sets the child's translation to 0 (S6e). Its result is the child's first
    ''' direct GetAsBSGeometry child with a skin (0x14021D710..71F), or 0.
    ''' <list type="bullet">
    ''' <item>S6d-x: some direct child crashes the game (NotMountedCause.SseFadeChildAlpha / SseFadeChildDvpg), checked child by child in the
    ''' children's order, the alpha read (0x14021D1FF) before the DVPG one (0x14021D354).</item>
    ''' <item>S6d-1: the last result is a shape: NotMounted (NotMountedCause.SseFadeLastChildSkinned).</item>
    ''' <item>S6d-0: the last result is 0: the root goes whole by 0x14021F3B0 (0x14021D088 -&gt; 0x14021D0E6, 0x14021D122) with the children
    ''' it was left: Whole with the root's direct children at translation 0; a shape in a removed subtree (under, or being, a child of a
    ''' direct child that is not GetAsBSGeometry) Outside.</item>
    ''' </list>
    ''' NOT covered, said to the coordinator: a direct child of the NiGeometry family (NiTriShape...), whose layout (properties at
    ''' +0x110 / +0x118, data at +0x120, propuesta_raiz.md 15 Traza 2) 0x14021D170 also reads as a node's; 0 in ARMA and ShapeData.</summary>
    Private Function SseFadeFate(nif As Nifcontent_Class_Manolo, ns As INiShape, root As NiNode) As BipedAttach
        Dim kids = DirectChildren(nif, root)
        Dim crash = SseFadeCrash(nif, root)
        If crash.Cause <> NotMountedCause.None Then Return New BipedAttach(BipedAttachFate.NotMounted, True, crash.Cause, crash.Shape)
        ' S6e runs in EACH 0x14021D170(child, 0) of the dispatcher (0x14021D26B..28F), whatever the last child returns: S6d-1 carries it too
        ' (rev-L1-1 of the S5 closing: BipedAttach is the one seat of S6e, which the S6f seat reads through WholeOrigin)
        Dim tZero = True
#If DEBUG Then
        ' ParityGate biped-fate-law directed mutant: S6d-0 without the translation 0 of the direct children (S6e)
        If Fo4GBufferConstants.GateMutantOn("bf-sse-fade-keep-t") Then tZero = False
#End If
        If SseFadeLastChildSkinned(nif, kids) Then
            Return New BipedAttach(BipedAttachFate.NotMounted, True, NotMountedCause.SseFadeLastChildSkinned, rootChildrenTranslationZero:=tZero)
        End If
        ' The shape's ancestors up to the root: the direct child d of the root and the child of d on the way (the shape itself if its
        ' parent is d).
        Dim chain As New List(Of NiAVObject) From {TryCast(ns, NiAVObject)}
        Dim p = Padre(nif, ns)                                                                   ' pre-S7 paso 9 (rv-36 A): the engine's chain
        While p IsNot Nothing AndAlso p IsNot root AndAlso Not chain.Contains(p)
            chain.Add(p)
            p = Padre(nif, p)
        End While
        Dim inRemoved = chain.Count >= 2 AndAlso Not SseLoaderLaw.GetAsBSGeometry(chain(chain.Count - 2), nif)
        Return New BipedAttach(If(inRemoved, BipedAttachFate.Outside, BipedAttachFate.Whole), True, rootChildrenTranslationZero:=tZero,
                               wholeBranch:=WholePath.SseFadeLastZero)
    End Function

    ''' <summary>S6d-x: the first direct child of a BSFadeNode root, in the order of the clone's children array (SseCloneChildSlots), that
    ''' crashes the game - a null entry (S6, parada A of group 5: NotMountedCause.SseFadeChildNull; Shape = its index and why), a GetAsBSGeometry
    ''' child with an alpha property (0x14021D1FF) before a child with the extra "DVPG" (0x14021D354..369); NotMountedCause.None when
    ''' none does. The one test SseFadeFate and the S6f seat (MovedBoneWorlds) read.</summary>
    Private Function SseFadeCrash(nif As Nifcontent_Class_Manolo, root As NiNode) As (Cause As NotMountedCause, Shape As String)
        Dim leeHijos = True
#If DEBUG Then
        ' ParityGate biped-fate-law [s6d-x]'s directed mutant (rev-L5a-2): neither the alpha property nor the DVPG extra read
        If Fo4GBufferConstants.GateMutantOn("bf-sse-fade-alpha-ignored") Then leeHijos = False
#End If
        Dim slots = SseCloneChildSlots(nif, root)
        For i = 0 To slots.Count - 1
            ' S6 (parada A of group 5): a null entry of the clone's array, in the loop's order (NotMountedCause.SseFadeChildNull)
            ' the loader's NiTriStrips and a -1 link of the file (LinkObject 0x140EE15FC; coordinator 5-dec-2026, second round): the same null
            If slots(i).Obj Is Nothing Then Return (NotMountedCause.SseFadeChildNull, $"{i} ({slots(i).Why})")
            Dim c = TryCast(slots(i).Obj, NiAVObject)
            If c Is Nothing OrElse Not leeHijos Then Continue For
            Dim g = TryCast(c, INiShape)
            If SseLoaderLaw.GetAsBSGeometry(c, nif) AndAlso g IsNot Nothing AndAlso g.AlphaPropertyRef IsNot Nothing AndAlso Not g.AlphaPropertyRef.IsEmpty() AndAlso
               nif.GetBlock(g.AlphaPropertyRef) IsNot Nothing Then
                Return (NotMountedCause.SseFadeChildAlpha, If(c.Name?.String, ""))
            End If
            If Nifcontent_Class_Manolo.ExtraDataDeNombre(nif, c, "DVPG") IsNot Nothing Then Return (NotMountedCause.SseFadeChildDvpg, If(c.Name?.String, ""))
        Next
        Return (NotMountedCause.None, Nothing)
    End Function

    ''' <summary>S6 (parada A of group 5; C:\RE-Tooling\docs\s6\impl\re\out\g6_clon_*.txt): THE CHILDREN ARRAY OF THE CLONE the biped walks
    ''' (0x140218E50 clones the model's root, NiObject::Clone 0x140EDC920 = CreateClone vt+0xB8 then ProcessClone vt+0xE8, 0x140219914 / 92E / 96A;
    ''' the dispatcher reads that clone, 0x140219B02). The loaded node's array: NiNode::LinkObject 0x140EE15A0 SetAt's each of the file's links at its
    ''' index (0x140EE15FC; a -1 link a null), the loader SetAt's null over the child it takes out (0x14101BB89..B94, SseLoaderLaw.RemovedByLoader),
    ''' and the array's SetAt 0x140EE3840 raises the count to index + 1 and never lowers it. The clone (BSFadeNode 0x1414E57E0 -&gt; NiNode::CopyMembers
    ''' 0x140EE14A0; NiNode 0x140EE1330) reserves the source's count (0x1402D6180 sets the capacity only) and SetAt's the clone of each non-null
    ''' child at the SAME index, skipping a null (0x140EE14FB..4FE): its count is the last non-null child's index + 1 - a null before it stays, the
    ''' trailing ones drop. Nothing between the clone and the loop compacts the root's array (g6_clon_j: no path to the compactor 0x14021FA20 or its
    ''' callers). Obj Nothing = a null entry, Why says which.</summary>
    Private Function SseCloneChildSlots(nif As NifFile, node As NiNode) As List(Of (Obj As NiObject, Why As String))
        Dim slots As New List(Of (Obj As NiObject, Why As String))
        If node?.Children Is Nothing Then Return slots
        ' pre-S7 paso 9 (rv-36 table C): the array LinkObject leaves is the engine's link (NifLinkLaw: a child a later parent took is a null
        ' slot here - SetParent's DetachChild, re_dospadres §1.1), slot by slot at the file's index
        Dim tree = NifLinkLaw.Arbol(nif)
        Dim ni As Integer
        Dim linked = If(tree.IndexOf(node, ni), tree.Slots(ni), Nothing)
        Dim refs = node.Children.Indices.ToList()
        For i = 0 To refs.Count - 1
            Dim k = If(linked Is Nothing, -1, linked(i))
            Dim o = If(k < 0, Nothing, TryCast(nif.Blocks(k), NiObject))
            If o Is Nothing Then
                Dim tomado = refs(i) >= 0 AndAlso refs(i) < nif.Blocks.Count
                slots.Add((Nothing, If(tomado, $"'{If(TryCast(nif.Blocks(refs(i)), NiAVObject)?.Name?.String, "")}', a child the file links again later - in a later node or slot, where the link leaves it", "an empty link of the file")))
            ElseIf SseLoaderLaw.RemovedByLoader(o, nif) Then
                slots.Add((Nothing, $"'{If(TryCast(o, NiAVObject)?.Name?.String, "")}', a {o.GetType().Name} its loader takes out of the node"))
            Else
                slots.Add((o, Nothing))
            End If
        Next
        While slots.Count > 0 AndAlso slots(slots.Count - 1).Obj Is Nothing
            slots.RemoveAt(slots.Count - 1)
        End While
        Return slots
    End Function

    ''' <summary>S6d-1: the dispatcher returns what the LAST direct child returned (0x14021D02A) - a shape when that child is a node with a
    ''' skinned GetAsBSGeometry child (0x14021D710..71F). The one test SseFadeFate and the S6f seat read.</summary>
    Private Function SseFadeLastChildSkinned(nif As Nifcontent_Class_Manolo, kids As List(Of NiAVObject)) As Boolean
        Dim decider = If(kids.Count = 0, Nothing, kids(kids.Count - 1))
#If DEBUG Then
        ' ParityGate biped-fate-law directed mutant: S6d decided by the FIRST direct child
        If Fo4GBufferConstants.GateMutantOn("bf-sse-fade-first") AndAlso kids.Count > 0 Then decider = kids(0)
#End If
        Dim deciderNode = TryCast(decider, NiNode)
        Return deciderNode IsNot Nothing AndAlso
               DirectChildren(nif, deciderNode).Any(Function(c) SseLoaderLaw.GetAsBSGeometry(c, nif) AndAlso EngineSkinLaw.HasSkin(nif, DirectCast(c, INiShape)))
    End Function

    ''' <summary>0x14021CD70: <paramref name="node"/>'s tree (children by GetAsNiNode vt+0x18, [+0x118] / [+0x122]) holds a GetAsBSGeometry
    ''' object with a skin ([+0x130]).</summary>
    Private Function SseTreeHasGeometrySkin(nif As NifFile, node As NiNode, seen As HashSet(Of INiObject)) As Boolean
        If node Is Nothing OrElse Not seen.Add(node) Then Return False
        For Each c In DirectChildren(nif, node)
            If SseLoaderLaw.GetAsBSGeometry(c, nif) AndAlso EngineSkinLaw.HasSkin(nif, DirectCast(c, INiShape)) Then Return True
            Dim n = TryCast(c, NiNode)
            If n IsNot Nothing AndAlso SseTreeHasGeometrySkin(nif, n, seen) Then Return True
        Next
        Return False
    End Function

    ''' <summary>The children of <paramref name="node"/> in the order of its children array (null slots skipped). pre-S7 paso 9 (rv-36 table
    ''' C, C1): the array the engine holds after the link (<see cref="NifLinkLaw.EngineChildren"/>: a child a later parent took is a null slot
    ''' here). Ola SSE S6 3.5b (P-V-1): a child Skyrim SE's model loader took out of its node is the null child it leaves (SetAt(i, null),
    ''' 0x14101BB89..B94; SseLoaderLaw.RemovedByLoader) - skipped as a null slot.</summary>
    Private Function DirectChildren(nif As NifFile, node As NiNode) As List(Of NiAVObject)
        Dim r As New List(Of NiAVObject)
        If node Is Nothing Then Return r
        For Each o In NifLinkLaw.EngineChildren(nif, NifLinkLaw.Arbol(nif), node)
            Dim c = TryCast(o, NiAVObject)
            If c IsNot Nothing AndAlso Not SseLoaderLaw.RemovedByLoader(c, nif) Then r.Add(c)
        Next
        Return r
    End Function

    ''' <summary>pre-S7 paso 9 (rv-36 table A): the NiNode the engine hangs <paramref name="o"/> from (<see cref="NifLinkLaw"/>: the LAST
    ''' NiNode that links it - the clone's [clone+0x128] FO4, [obj+0x30] SSE), from the walk's Link (<see cref="NifLinkLaw.Arbol"/>).</summary>
    Private Function Padre(nif As NifFile, o As INiObject) As NiNode
        Return NifLinkLaw.EngineParentNode(nif, NifLinkLaw.Arbol(nif), o)
    End Function

    ''' <summary>S5 F2 P1 (L1, propuesta_raiz.md 5.1): where the drawn chain of a shape's NIF starts (NodeRestLayer's origin).</summary>
    Friend Enum NifChainOrigin
        ''' <summary>The file's chain, its root with its file local.</summary>
        File
        ''' <summary>L1: the root of the clone the biped puts on has the identity local (Fallout 4 0x14035A3EC..441, the value of
        ''' 0x140184FD0; Skyrim SE 0x1402199CE..A14: rotation .rdata 0x1420CED98 / DA8 / DB8, translation .data 0x14331C458..460 = 0,
        ''' scale 1.0), with its own controllers' rest layer on top; BipedAttachFate.Whole.</summary>
        MountedRoot
        ''' <summary>MountedRoot plus S6e (Skyrim SE S6d-0, 0x14021D26B..28F): each direct child of the root with its translation 0, its
        ''' rotation and scale untouched.</summary>
        MountedFadeRoot
        ''' <summary>The kept shape hung from the mount's parent (BipedAttachFate.Kept): world = SkinningHelper.MountParentWorld x its own
        ''' drawn local, none of its NIF's nodes (Fallout 4 0x14035EEA3, Skyrim SE 0x14021D851).</summary>
        Remounted
        ''' <summary>An art object (ArtObjectLaw): each hung node of its NIF with the identity local, under the actor's node it hangs from; its other nodes with their file local.</summary>
        ArtObject
    End Enum

    ''' <summary>S5 F2 P1: where the drawn chain of <paramref name="shape"/> starts (NifChainOrigin), from BipedAttachFateOf: Whole -&gt;
    ''' MountedRoot (MountedFadeRoot with S6e), Kept -&gt; Remounted, a loose piece -&gt; File (NotApplied: user decision D-S5-19, which replaced the root mounted of S5 F7d), else File. A shape its host anchors with a synthetic skin
    ''' (IRuntimeSkinOverride.HasSyntheticSkin: NPC Manager's Pip-Boy - user decision 19-nov-2026 (4), "Dejarlo como hoy", its anchor and the
    ''' locals of its chain as today - and the Skyrim SE Prn anchor, which P2's WholeMountOf replaces) keeps File: the host placed it. It
    ''' reads only what a load fixes: a mesh fixes it once, when it is built (RenderableMesh, SkinningHelper.ExtractSkinnedGeometry).</summary>
    Friend Function ChainOriginOf(shape As IRenderableShape) As NifChainOrigin
        If IsArtObject(shape) Then Return NifChainOrigin.ArtObject
        Dim a = BipedAttachFateOf(shape)
        Select Case a.Fate
            Case BipedAttachFate.Whole
                ' The Pip-Boy (user decision 19-nov-2026 (4)): an anchor skin its host gave it by its own rule, not MountWhole's.
                Dim anchored = TryCast(shape, IRuntimeSkinOverride)
                ' pre-S7 paso 8: MountWhole's anchors are the Prn's node and [biped+8]'s bone (WholeMountResult recorded, not NotMounted)
                If anchored IsNot Nothing AndAlso anchored.HasSyntheticSkin AndAlso
                   Not (anchored.WholeMountResult.HasValue AndAlso anchored.WholeMountResult.Value.Destination <> WholeMountDestination.NotMounted) Then
                    Return NifChainOrigin.File
                End If
                Return WholeOrigin(a)
            Case BipedAttachFate.Kept
#If DEBUG Then
                ' ParityGate fo4-attach-law [raiz-soltada] directed mutant: the kept shape still under its NIF's nodes (the law before S5 F2.2).
                If Fo4GBufferConstants.GateMutantOn("ga-kept-nif-ancestors") Then Return NifChainOrigin.File
#End If
                Return NifChainOrigin.Remounted
            Case Else
#If DEBUG Then
                ' ParityGate worn-root-law [raiz-local] directed mutant: a loose piece with the biped's root (L1 + L5, the law of D-S5-17
                ' that D-S5-19 replaces).
                If Fo4GBufferConstants.GateMutantOn("wr-loose-mounted") AndAlso Not IsActorPiece(shape) AndAlso shape?.NifContent IsNot Nothing AndAlso
                   NifSceneVisibility.TracedEngine(shape.NifContent).HasValue AndAlso TypeOf ModelRoot(shape.NifContent) Is NiNode Then Return NifChainOrigin.MountedRoot
#End If
#If DEBUG Then
                ' ParityGate worn-root-law directed mutant: the identity root for a model the biped does not put on whole
                If Fo4GBufferConstants.GateMutantOn("wr-root-any-attach") AndAlso shape?.NifContent IsNot Nothing Then Return NifChainOrigin.MountedRoot
#End If
                Return NifChainOrigin.File
        End Select
    End Function

    ''' <summary>A shape of an actor's art object (ArtObjectLaw).</summary>
    Friend Function IsArtObject(shape As IRenderableShape) As Boolean
        Return shape IsNot Nothing AndAlso shape.GameAttach = GameAttachKind.ArtObject AndAlso IsActorPiece(shape)
    End Function

    ''' <summary>The origin of a whole model's chain (BipedAttachFate.Whole): MountedRoot, or MountedFadeRoot with S6e.</summary>
    Private Function WholeOrigin(a As BipedAttach) As NifChainOrigin
        Return If(a.RootChildrenTranslationZero, NifChainOrigin.MountedFadeRoot, NifChainOrigin.MountedRoot)
    End Function

    ' ==================================================================================================================================
    ' L3 / L4 - where an overlay layer is (S5 F2 tramo l34; propuesta_raiz.md 2.3 E1..E8, 2.4 S8, 3 L3 / L4, 5.1)
    ' ==================================================================================================================================

    ''' <summary>Where an overlay layer of a shape is (LayerPlacementOf, PluginLayerPlacementOf). <see cref="World"/>: the layer geometry's
    ''' world in the preview's frame; Nothing when the layer has no place of its own - the shape's NIF is of neither traced game
    ''' (NifSceneVisibility.TracedEngine: the layer is its base's, as before S5, the rule of RenderableMesh.LayerVisibility), Skyrim SE
    ''' without "NPC Root [Root]" in the actor's skeleton (no layer is installed: NifSceneVisibility.SseLayerStateOf,
    ''' NoticeLayerWithoutNpcRoot), or (LayerPlacementOf only) a loose piece, no actor's shape (no plugin hangs its layer: its base's, as
    ''' before S5). <see cref="OwnPalette"/>:
    ''' the base has no skin in its NIF, so the layer's palette is the one matrix {World} (Fallout 4 E7: F4EE's clone of an unskinned shape
    ''' is a rigid geometry at its own world; Skyrim SE S8: skee's new shape takes no skin when its base has none); a skinned base's layer
    ''' shares its skin (F4EE OverlayInterface.cpp:155, skee :186-187) and its palette is the base's. A synthetic anchor skin a host gives
    ''' a shape (IRuntimeSkinOverride) is not the NIF's: the clone the engine makes copies the NIF's block.</summary>
    Friend Structure LayerPlacement
        Friend ReadOnly World As Transform_Class
        Friend ReadOnly OwnPalette As Boolean
        Friend Sub New(world As Transform_Class, ownPalette As Boolean)
            Me.World = world : Me.OwnPalette = ownPalette
        End Sub
    End Structure

    ''' <summary>THE ONE SEAT OF WHERE AN OVERLAY LAYER IS DRAWN (L3 / L4; propuesta_raiz.md 3, 5.1): the plugin's layer
    ''' (PluginLayerPlacementOf) for a shape the host assembled into an actor (IRenderableShape.ActorAssembly not Loose: NPC Manager,
    ''' NpcRenderHost.ApplyRenderToggleVisibility); a loose piece's layer has no place of its own (World Nothing: its base's, as before S5).
    ''' The plugins hang a layer only on an actor's shapes - F4EE on every SkinTint shape of partClone's subtree of the actor's biped
    ''' object[0..30] (OverlayInterface.cpp:866-910, E2 / E3), skee under the actor skeleton's "NPC Root [Root]" from the actor's body and face
    ''' shapes (:256-259, :505-512, :562-569, S8) - so a layer a host puts on a loose piece (no actor: Wardrobe Manager, FabricRender, a gate's
    ''' scene; IRenderableShape.ActorAssembly's default) is the app's own and stays on its base. Its readers: RenderableMesh.PlacementOf
    ''' (every draw of the layer) and, through it, EngineWorldBound.LayerWorldSphere. Its state (hidden / cut) follows the same test
    ''' (IsActorPiece; NifSceneVisibility.LayerStateFor, user decision D-S5-13 of 22-nov-2026).</summary>
    Friend Function LayerPlacementOf(shape As IRenderableShape, npcRootWorld As Transform_Class) As LayerPlacement
        Dim plugin = PluginLayerPlacementOf(shape, npcRootWorld)
        Dim actorShape = IsActorPiece(shape)
#If DEBUG Then
        ' ParityGate layer-placement-law [lp-installed] directed mutant: the plugin's place for a loose piece too (the seat of tramo l34,
        ' which moved the layer of ShadowGate --ola7h-r4t's loose rigid host off its base).
        If Fo4GBufferConstants.GateMutantOn("lp-loose-placed") Then actorShape = shape IsNot Nothing
#End If
        If Not actorShape Then Return New LayerPlacement(Nothing, plugin.OwnPalette)
        Return plugin
    End Function

    ''' <summary>THE ONE TEST of whether an overlay layer of <paramref name="shape"/> is a plugin's (F4EE / skee) or the app's: the host
    ''' assembled the shape into an actor (IRenderableShape.ActorAssembly not Loose). The plugins hang a layer only on an actor's shapes
    ''' (LayerPlacementOf); a layer on a loose piece is the app's and takes from its base both its place (LayerPlacementOf) and its state,
    ''' hidden / cut (NifSceneVisibility.LayerStateFor; user decision D-S5-13 of 22-nov-2026, "misma regla").</summary>
    Friend Function IsActorPiece(shape As IRenderableShape) As Boolean
        Return shape IsNot Nothing AndAlso shape.ActorAssembly.Kind <> ActorAssemblyKind.Loose
    End Function

    ''' <summary>S5 F7g (out\s5f7g\re_skinbound\re_skinbound.md 1.4 / 1.6): what Fallout 4's connect-point mount does to a skinned geometry of
    ''' the model it hangs (0x14186EF40 -&gt; 0x14186F330, the byte Skinned of the model's BSConnectPoint::Children at [rdi+0x30]).</summary>
    Friend Enum Fo4ConnectPointSkin
        ''' <summary>Not a skinned geometry of an actor's connect-point model with Skinned = 1 (or not Fallout 4): the rule of the shape's path.</summary>
        None
        ''' <summary>A direct child of the model's root that is AsBSTriShape with a skin: 0x1418708C0 (only with Skinned = 1, 0x14186F45F..499)
        ''' gives it a new skin (0x1416D8050), sets its local to the identity (0x1416D5A70, 0x1416D5AB9..B09), re-links its bones by name
        ''' from R (0x14186FBA0), writes [skin+0x48] := R (0x141870AD6) and hangs it from R (0x141870AE4); R = 0x141871420, the first node
        ''' up from the point's parent with AsBSFadeNode (vt+0x30): the actor's root, the preview's identity (SkinningHelper.MountParentWorld).</summary>
        Remounted
        ''' <summary>Any other skinned geometry of the model (under a direct child that is not AsBSTriShape): it stays in the clone, which
        ''' hangs from the point's parent P (0x14186E32A) with its local the identity (CP3, 0x14186E442..4C6) while every direct child of the
        ''' clone takes the point's transform for its local (CP4, 0x14186E3C0..438); its skin keeps the clone's root (LinkObject 0x1416D7851,
        ''' no later writer: re_skinbound 1.3).</summary>
        UnderPoint
    End Enum

    ''' <summary>Fallout 4's AsBSTriShape (vt+0x50 not null, out\s5f7g\re_skinbound\vt50.txt): exactly these nine classes - not
    ''' BSLODTriShape, not the NiGeometry family. By the block's class name (a derived NiflySharp class such as BSLODTriShape is not one).</summary>
    Private ReadOnly Fo4AsBSTriShapeClasses As New HashSet(Of String)(StringComparer.Ordinal) From {
        "BSTriShape", "BSDynamicTriShape", "BSSubIndexTriShape", "BSMeshLODTriShape", "BSMultiIndexTriShape", "BSLODMultiIndexTriShape",
        "BSInstanceTriShape", "BSMultiStreamInstanceTriShape", "BSMergeInstancedTriShape"}

    ''' <summary>THE ONE DECISION of Fallout 4's connect-point mount over a skinned geometry (Fo4ConnectPointSkin): a Fallout 4 NIF, an
    ''' actor's piece (IsActorPiece: 0x14186F330 mounts the actor's 3D) declared ConnectPoint, a skin, and the model's
    ''' BSConnectPoint::Children Skinned = 1 ([rdi+0x30], 0x14186F45F..463: with 0 the mount writes only the clone's local, CP2
    ''' 0x14186E4CD..4FB, and re-skins nothing). Its readers: SkinningHelper.MountedSkin / MountedShapeWorld (Remounted) and
    ''' EngineWorldBound.WorldBound (UnderPoint).</summary>
    Friend Function Fo4ConnectPointSkinOf(shape As IRenderableShape) As Fo4ConnectPointSkin
        ' pre-S7 paso 9, rev9-01: one Link of the shape's NIF for the walk
        Using NifStaticState.Ambito(shape?.NifContent)
            Return Fo4ConnectPointSkinOfEnElAmbito(shape)
        End Using
    End Function

    ''' <summary><see cref="Fo4ConnectPointSkinOf"/>'s body, inside the scope its wrapper opens (NifLinkLaw).</summary>
    Private Function Fo4ConnectPointSkinOfEnElAmbito(shape As IRenderableShape) As Fo4ConnectPointSkin
        Dim nif = shape?.NifContent
        Dim ns = shape?.NifShape
        If nif Is Nothing OrElse ns Is Nothing Then Return Fo4ConnectPointSkin.None
        ' the skin the link resolves (EngineSkinLaw.HasSkin, the one test; skin sin huesos rev-skin-01): a link to nothing leaves [geo+0x140]
        ' null (LinkObject 0x1416D4F10 -> SetSkinInstance 0x1416D5A70) and 0x1418708C0 re-skins only a geometry with a skin
        Dim skinResuelto = EngineSkinLaw.HasSkin(nif, ns)
#If DEBUG Then
        ' ParityGate cp-skin-bound [cp-skin-resolved] directed mutant: the link's index read, not its block (the law before cait_crucifijo rv-69)
        If Fo4GBufferConstants.GateMutantOn("cp-skin-ref-only") Then skinResuelto = ns.HasSkinInstance
#End If
        If Not skinResuelto Then Return Fo4ConnectPointSkin.None
        Dim engine = NifSceneVisibility.TracedEngine(nif)
        If Not engine.HasValue OrElse engine.Value Then Return Fo4ConnectPointSkin.None                              ' Fallout4.exe only
        If shape.GameAttach <> GameAttachKind.ConnectPoint OrElse Not IsActorPiece(shape) Then Return Fo4ConnectPointSkin.None
        If Not BSConnectPointReader.ReadChildren(nif).Skinned Then Return Fo4ConnectPointSkin.None                  ' [rdi+0x30]
        Dim direct = Padre(nif, TryCast(ns, NiObject)) Is ModelRoot(nif)                                              ' [clone+0x128]: the engine's parent (pre-S7 paso 9, rv-36 A)
        Dim remounted = direct AndAlso Fo4AsBSTriShapeClasses.Contains(ns.GetType().Name)                             ' vt+0x50, 0x141870980..9A8
#If DEBUG Then
        ' ParityGate cp-skin-bound directed mutants: the law before S5 F7g (the shape's file chain) / a nested geometry re-skinned as a direct one
        If Fo4GBufferConstants.GateMutantOn("cp-skin-file-chain") Then Return Fo4ConnectPointSkin.None
        If Fo4GBufferConstants.GateMutantOn("cp-nest-remounted") Then Return Fo4ConnectPointSkin.Remounted
#End If
        Return If(remounted, Fo4ConnectPointSkin.Remounted, Fo4ConnectPointSkin.UnderPoint)
    End Function

    ''' <summary>THE LAW OF WHERE A PLUGIN'S OVERLAY LAYER IS (L3 / L4; propuesta_raiz.md 3, 5.1): world(layer) = the parent the plugin hangs its
    ''' layer from x the drawn local of the base shape (NodeRestLayer.DrawnLocal from the base's own chain origin, ChainOriginOf: the local
    ''' the base holds in the game when the plugin copies it - its NIF local with what its own controllers write at rest; the biped writes
    ''' only the root's, L1, and a shape is never the root of a model it puts on, L6; Skyrim SE S6e, MountedFadeRoot, zeroes the translation
    ''' of a direct child of a BSFadeNode root). None of the base's NIF ancestors is in the layer's chain.
    ''' <list type="bullet">
    ''' <item>Fallout 4 (F4EE, E1..E8; Fallout4.exe): the layer is CreateClone COPY_EXACT of the base (OverlayInterface.cpp:131-155: its own local,
    ''' 0x1416C80CB..814C; its own controllers re-targeted to it, 0x1416BCE81..EC3) under "[slot][name]" -&gt; "[Overlays]" -&gt; rootNode
    ''' (:38-49, :112-117: NiNode::Create(0), identity; rootNode = GetActorRootNode(false), :907, Utilities.cpp:258-283) - every SkinTint
    ''' shape of partClone's subtree of object[0..30] (:866-910, F21), whatever the base's attach. rootNode is the actor's frame, the
    ''' preview's identity (SkinningHelper.MountParentWorld, re.md H6): world = MountParentWorld x DrawnLocal(base).</item>
    ''' <item>Skyrim SE (skee, S8): the layer is a NEW shape (OverlayInterface.cpp:138-150) with the base's m_localTransform (:186) and skin
    ''' (:155, :187), no controller, attached under the actor skeleton's "NPC Root [Root]" (:256-259, :505-512, :562-569): world =
    ''' <paramref name="npcRootWorld"/> (that node's posed world in the preview's frame: RenderableMesh.NpcRootWorld) x DrawnLocal(base).
    ''' <paramref name="npcRootWorld"/> Nothing = the skeleton has no such node: no place (World Nothing).</item>
    ''' </list>
    ''' Its readers: LayerPlacementOf (the draws of an actor's shape's layer: the app's program, cb10, the engine's position capture, the
    ''' z-prepass, the geometry worlds, the world bound and the frustum box) and NifSceneVisibility.Fo4LayerStateOf (the layer's world
    ''' scale, C11: S5 F2.2's cull of the F4EE clone, which RenderableMesh.LayerVisibility applies to every layer of a Fallout 4 NIF, as
    ''' before tramo l34).</summary>
    Friend Function PluginLayerPlacementOf(shape As IRenderableShape, npcRootWorld As Transform_Class) As LayerPlacement
        Dim nif = shape?.NifContent
        Dim avo = TryCast(shape?.NifShape, NiAVObject)
        If nif Is Nothing OrElse avo Is Nothing Then Return Nothing
        Dim game = NifSceneVisibility.TracedEngine(nif)
        If Not game.HasValue Then Return Nothing
        Dim own = Not EngineSkinLaw.HasSkin(nif, shape.NifShape)   ' EngineSkinLaw.HasSkin, the one test of the engine's skin (skin sin huesos rev-skin-01)
#If DEBUG Then
        ' ParityGate layer-placement-law [lp-palette] directed mutant: a skinned base's layer with a palette of its own (its skin ignored).
        If Fo4GBufferConstants.GateMutantOn("lp-skinned-own-palette") Then own = True
#End If
        Dim parent As Transform_Class
        If game.Value Then
            parent = npcRootWorld
#If DEBUG Then
            ' ParityGate layer-placement-law [lp-sse] directed mutant: skee's layer hung from Fallout 4's parent (the mount's parent).
            If Fo4GBufferConstants.GateMutantOn("lp-sse-mount-parent") Then parent = SkinningHelper.MountParentWorld()
#End If
            If parent Is Nothing Then Return New LayerPlacement(Nothing, own)
        Else
            parent = SkinningHelper.MountParentWorld()
        End If
        Dim origin = ChainOriginOf(shape)
#If DEBUG Then
        ' ParityGate layer-placement-law [lp-fo4] / [lp-sse] directed mutants: the layer at its base's drawn world (the law before l34), and
        ' under the base's NIF chain from the plugin's parent.
        If Fo4GBufferConstants.GateMutantOn("lp-host-world") Then Return New LayerPlacement(NodeRestLayer.DrawnGlobal(avo, nif, origin), own)
        If Fo4GBufferConstants.GateMutantOn("lp-with-nif-chain") Then Return New LayerPlacement(Producto(parent, NodeRestLayer.DrawnGlobal(avo, nif, NifChainOrigin.File), game), own)
#End If
        Dim driven = False
        Dim hole As String = Nothing
        Dim local = NodeRestLayer.DrawnLocal(avo, nif, origin, driven, hole)
        If local Is Nothing Then Return Nothing
#If DEBUG Then
        ' ParityGate layer-placement-law directed mutants: the base's file local (its controllers' rest ignored), no local at all, and the
        ' product in the other order.
        If Fo4GBufferConstants.GateMutantOn("lp-file-local") Then local = New Transform_Class(shape.NifShape)
        If Fo4GBufferConstants.GateMutantOn("lp-no-own-local") Then Return New LayerPlacement(Producto(parent, New Transform_Class(), game), own)
        If Fo4GBufferConstants.GateMutantOn("lp-order") Then Return New LayerPlacement(Producto(local, parent, game), own)
#End If
        ' pre-S7 paso 9 (F1-2, propuesta §2.5: «GameAttachLaw ... Compose»): the parent's world x the base's drawn local by the base's
        ' UpdateWorldData (EngineCompositor.UpdateWorldOf, the operator* of the base's game), not the app's ComposeTransforms
        Return New LayerPlacement(EngineCompositor.FromEngine(EngineCompositor.UpdateWorldOf(avo, EngineCompositor.ToEngine(local), EngineCompositor.ToEngine(parent), game)), own)
    End Function

    ''' <summary>pre-S7 paso 9 (F1-2): operator* of <paramref name="sse"/>'s game on two app transforms (EngineCompositor.Compose) - the
    ''' product the layer placement's directed mutants keep, in the law's arithmetic.</summary>
    Private Function Producto(p As Transform_Class, l As Transform_Class, sse As Boolean?) As Transform_Class
        Return EngineCompositor.FromEngine(EngineCompositor.Compose(EngineCompositor.ToEngine(p), EngineCompositor.ToEngine(l), sse))
    End Function

    ' ==================================================================================================================================
    ' L2 - the whole NIF and its destination (S5 F2 P2; propuesta_raiz.md 2.2 P2..P8, 2.4 S6a / S6b / S6d-0 / S7 / S7b / S7d, 3 L2, 5.1)
    ' ==================================================================================================================================

    ''' <summary>What a whole model does when the actor's live tree has no node of the name its Prn gives (WholeMount.Fallback).</summary>
    Friend Enum WholeMountFallback
        ''' <summary>[biped+8], the actor's frame: Fallout 4 P8 -&gt; F19 (0x14035D8C8 -&gt; 0x14035DA19; 0x14035A590..5BC AttachChild(clone, 1));
        ''' Skyrim SE S6a (the predicate's byte 0: 0x140219C76..CA4, AttachChild(clone, 1) of a node without a parent).</summary>
        BipedRoot
        ''' <summary>Skyrim SE S6b / S6d-0: the byte is 1 (0x140219C7A), 0x14021F3B0 does not hang it (0x14021F680 -&gt; 0x14021F7C3) and
        ''' 0x140219CA4 does not run: not put on (NotMountedCause.SseWholeWithoutTarget).</summary>
        NotMounted
    End Enum

    ''' <summary>WholeMountOf's result: what the game reads to hang a whole model, without the actor's skeleton.</summary>
    Friend Structure WholeMount
        ''' <summary>The shape's fate is BipedAttachFate.Whole.</summary>
        Friend ReadOnly Applies As Boolean
        ''' <summary>The Prn's text, Nothing without a Prn string extra (WholeMountOf).</summary>
        Friend ReadOnly Target As String
        Friend ReadOnly Fallback As WholeMountFallback
        ''' <summary>The origin of the model's drawn chain: MountedRoot, MountedFadeRoot with S6e (WholeOrigin).</summary>
        Friend ReadOnly Origin As NifChainOrigin
        Friend ReadOnly IsSse As Boolean
        Friend Sub New(applies As Boolean, target As String, fallback As WholeMountFallback, origin As NifChainOrigin, isSse As Boolean)
            Me.Applies = applies : Me.Target = target : Me.Fallback = fallback : Me.Origin = origin : Me.IsSse = isSse
        End Sub
    End Structure

    ''' <summary>L2 (propuesta_raiz.md 5.1): what the biped reads to hang <paramref name="shape"/>'s whole model - its Prn (Target), what
    ''' happens without the node (Fallback) and where its chain starts (Origin). Not Applies when the fate is not Whole.
    ''' <list type="bullet">
    ''' <item>Fallout 4 (0x14035D4F0, P2): 0x140360210(clone) visits the clone in preorder - GetExtraData(obj, "Prn") (0x1416BD5D0; "Prn"
    ''' 0x14247B5D8) on every object, geometries included (0x14036023B), then the children of a node (GetAsNiNode vt+0x20, 0x14036025A;
    ''' children [+0x128], count [+0x132]) until one is found (0x140360277): the FIRST object of the preorder with an extra named Prn. Its
    ''' name comes only from a NiStringExtraData (the RTTI walk 0x14035D768..78C, the string [+0x18] 0x14035D79D..7A6): another class
    ''' gives no name, and the search does not go on.</item>
    ''' <item>Skyrim SE (S7, 0x14021F3B0): GetExtraData(clone, "Prn") on the root's OWN list (0x14021F44F, 0x140EEAE90), a NiStringExtraData
    ''' (RTTI 0x14021F46E..485).</item>
    ''' <item>Names fold case in both games (Fallout 4's pool 0x14167DDB8; Skyrim SE S7b, 0x140EB0F90 / 0x140EB2C20 _stricmp).</item>
    ''' </list></summary>
    Friend Function WholeMountOf(shape As IRenderableShape) As WholeMount
        Dim a = BipedAttachFateOf(shape)
        If a.Fate <> BipedAttachFate.Whole Then Return New WholeMount(False, Nothing, WholeMountFallback.BipedRoot, NifChainOrigin.File, a.IsSse)
        Dim nif = shape.NifContent
        Dim rootOnly = a.IsSse
#If DEBUG Then
        ' ParityGate whole-mount-law [wm-target] / [wm-target-sse] directed mutants: Fallout 4 reading only the root's list; Skyrim SE
        ' searching the preorder.
        If Not a.IsSse AndAlso Fo4GBufferConstants.GateMutantOn("wm-prn-root-only") Then rootOnly = True
        If a.IsSse AndAlso Fo4GBufferConstants.GateMutantOn("wm-sse-preorder") Then rootOnly = False
#End If
        Dim target = PrnTargetOf(nif, rootOnly)
        Dim fallback = If(a.WholeBranch = WholePath.SseNoKeptChild OrElse a.WholeBranch = WholePath.SseFadeLastZero,
                          WholeMountFallback.NotMounted, WholeMountFallback.BipedRoot)
#If DEBUG Then
        ' ParityGate whole-mount-law [wm-fallback] directed mutant: S6a and S6b / S6d-0 swapped
        If a.IsSse AndAlso Fo4GBufferConstants.GateMutantOn("wm-sse-fallback-swap") Then
            fallback = If(fallback = WholeMountFallback.NotMounted, WholeMountFallback.BipedRoot, WholeMountFallback.NotMounted)
        End If
#End If
        Return New WholeMount(True, target, fallback, WholeOrigin(a), a.IsSse)
    End Function

    ''' <summary>THE NAME A WHOLE MODEL'S Prn GIVES (WholeMountOf's reading, one owner; pre-S7 paso 4: also the worn ARMA model whose
    ''' connect point pieces hang on it, ConnectPointTreeLaw): Fallout 4 visits the clone in preorder, the FIRST object with an extra named Prn
    ''' (0x140360210, rootOnly False); Skyrim SE reads the root's own list (0x14021F44F, rootOnly True). The lookups by name are the one
    ''' owner's (S6 audit r3 au-25): GetExtraData on the loaded model's root, Nifcontent_Class_Manolo.ExtraDataDeRaizCargada (a new node the
    ''' loader builds carries none); Fallout 4's preorder is PrimeraExtraDataDeEscenaCargada with no test. Its name comes only from a
    ''' NiStringExtraData (0x14035D768..7A6 / 0x14021F46E..485): Nothing otherwise, or without a Prn.</summary>
    Friend Function PrnTargetOf(nif As Nifcontent_Class_Manolo, rootOnly As Boolean) As String
        If nif Is Nothing Then Return Nothing
        Dim prn = If(rootOnly, nif.ExtraDataDeRaizCargada("Prn"), nif.PrimeraExtraDataDeEscenaCargada("Prn").Dato)
        Return TryCast(prn, NiStringExtraData)?.StringData?.String
    End Function

    ''' <summary>pre-S7 paso 4 (ARMO, C:\RE-Tooling\docs\pre_s7_s7\re\paso4\re_armo_colgado.md 1.3): what Fallout 4's biped leaves as the 3D
    ''' of a worn ARMA model - the r12 of BipedAnim 0x14035A4B9..4EE whose AsNode (vt+0x20) is the search root of its ARMO's connect point
    ''' pieces (0x14035A688..6A3 -&gt; 0x14035F573).</summary>
    Friend Enum Fo4BipedResult
        ''' <summary>The model's root is not a node (L6, 0x14035A3DA..3E6): nothing is put on.</summary>
        RootNotNode
        ''' <summary>No skinned geometry in the tree (0x1403602D0 -&gt; 0x14035DCF1 -&gt; 0x14035DF53, 0): BipedAnim uses the clone
        ''' (0x14035A4EE), hung from its Prn's bone (0x14035D4F0) or from [biped+8] (0x14035A590..5BC).</summary>
        Whole
        ''' <summary>Two or more skinned geometries among the root's direct children (the count stops at 2, 0x14035EC13..EC50): a new
        ''' NiNode (0x1416BE500, 0x14035EC94..ECA8) under the attach parent (0x14035ECAF..ECC4), those geometries moved to it
        ''' (0x14035EE9C..EEA3) and the clone's BSConnectPoint::Parents copied to it (0x14035DE4C..DEC9).</summary>
        Group
        ''' <summary>Exactly one skinned direct child (or two without an attach parent): the result is that geometry (0x14035EE06..EE22),
        ''' whose AsNode is 0 (0x140239880) - 0x14035F581..584 hangs no piece.</summary>
        OneSkinned
        ''' <summary>A skinned tree with no skinned direct child: the result is 0 and 0x14035A4CF..4D4 skips the slot - no piece.</summary>
        NestedSkin
    End Enum

    ''' <summary>The biped's result for the worn ARMA model <paramref name="nif"/> (Fo4BipedResult) and, for Group, its skinned direct
    ''' children in the clone's order: the one reading of 0x14035DC20 / AttachSkinnedObject 0x14035E960 on a model's tree (the same tests
    ''' as Fo4Fate: TreeHasSkin, HasSkin on the root's direct children). <paramref name="hasAttachParent"/>: the attach parent exists
    ''' (0x14035DCF9..DD5C); without it no group node is built (0x14035EC94 is reached only with it).</summary>
    Friend Function Fo4BipedResultOf(nif As Nifcontent_Class_Manolo, hasAttachParent As Boolean) As (Kind As Fo4BipedResult, Skinned As List(Of NiAVObject))
        ' pre-S7 paso 9, rev9-01: one Link of the model's NIF for TreeHasSkin and DirectChildren
        Using NifStaticState.Ambito(nif)
            Return Fo4BipedResultOfEnElAmbito(nif, hasAttachParent)
        End Using
    End Function

    ''' <summary><see cref="Fo4BipedResultOf"/>'s body, inside the scope its wrapper opens (NifLinkLaw).</summary>
    Private Function Fo4BipedResultOfEnElAmbito(nif As Nifcontent_Class_Manolo, hasAttachParent As Boolean) As (Kind As Fo4BipedResult, Skinned As List(Of NiAVObject))
        Dim skinned As New List(Of NiAVObject)
        Dim root = TryCast(ModelRoot(nif), NiNode)
        If root Is Nothing Then Return (Fo4BipedResult.RootNotNode, skinned)
        If Not TreeHasSkin(nif, root, New HashSet(Of INiObject)(ReferenceEqualityComparer.Instance)) Then Return (Fo4BipedResult.Whole, skinned)
        For Each c In DirectChildren(nif, root)
            Dim s = TryCast(c, INiShape)
            If s IsNot Nothing AndAlso EngineSkinLaw.HasSkin(nif, s) Then skinned.Add(c)
        Next
        If skinned.Count = 0 Then Return (Fo4BipedResult.NestedSkin, skinned)
        If skinned.Count >= 2 AndAlso hasAttachParent Then Return (Fo4BipedResult.Group, skinned)
        Return (Fo4BipedResult.OneSkinned, skinned)
    End Function

    ''' <summary>pre-S7 paso 4 (user decision of 7-dec-2026, «Como el juego»: the piece the engine does not hang is not drawn and the view
    ''' says which piece and why): THE host's one record of an Object Template piece the actor's tree leaves out of the actor
    ''' (ConnectPointTreeLaw.Arbol.NoColgada: no point on its search root nor on the other clones of its list, FO4 0x14186F860 = 0 in every
    ''' try of 0x140434F60; a cycle; a worn model that hangs no piece). <paramref name="piece"/> names the OMOD, <paramref name="cause"/> the
    ''' law's reason. AttachNoticeOf reads it (ConnectPointNotHungNotDrawn / Shown); once per shape, before its mesh is built.</summary>
    Public Sub RecordConnectPointNotHung(shape As IRenderableShape, piece As String, cause As String)
        Dim host = TryCast(shape, IRuntimeSkinOverride)
        If host Is Nothing OrElse host.ConnectPointNotHung IsNot Nothing Then Return
        host.RecordConnectPointNotHung($"{piece}: {cause}")
    End Sub

    ''' <summary>THE host's one call to hang a shape of an art object (ArtObjectLaw), after its actor's tree is built: <paramref name="hang"/> = each hung node of its NIF with the actor's bone it goes
    ''' under. A shape with a skin keeps its own bones; one without is drawn from its parent node of the NIF, or from the bone itself when it is the shape that hangs, with its drawn local. Where those
    ''' nodes are is MovedBoneWorlds'. Once per shape.</summary>
    Public Sub HangArtObject(shape As IRenderableShape, hang As IReadOnlyList(Of (Node As NiAVObject, Anchor As String)))
        Dim host = TryCast(shape, IRuntimeSkinOverride)
        If host Is Nothing OrElse hang Is Nothing OrElse host.ArtObjectHang IsNot Nothing Then Return
        host.RecordArtObjectHang(hang)
        If shape.IsSkinned Then Return
        Dim o = TryCast(shape.NifShape, NiAVObject)
        Using NifStaticState.Ambito(shape.NifContent)
            Dim own = hang.FirstOrDefault(Function(h) h.Node Is o)
            Dim bone = If(own.Node Is Nothing, Padre(shape.NifContent, o), New NiNode() With {.Name = New NiStringRef(own.Anchor)})
            Dim driven = False
            Dim hole As String = Nothing
            Dim local = NodeRestLayer.DrawnLocal(o, shape.NifContent, NifChainOrigin.ArtObject, driven, hole)
            If bone IsNot Nothing AndAlso local IsNot Nothing Then host.ApplySyntheticAnchorSkin(bone, local)
        End Using
    End Sub

    ''' <summary>L2: THE host's one call to hang a whole model (NPC Manager, NpcMountingResolver.ApplyWholeMount, for the actor it builds;
    ''' Wardrobe Manager and the loose-piece hosts do not mount: propuesta_raiz.md 8 P2, "WM: nada"). <paramref name="hasNode"/> = the
    ''' actor's live tree has a node of that name - the skeleton's names, folding case like both games' pools
    ''' (SkeletonInstance.SkeletonDictionary, OrdinalIgnoreCase). With the node: the model is anchored to it with the bind of its drawn
    ''' chain from the identity root (WholeMountBind) - its world is the node's x that chain (P7, S7). Without it: the fallback - [biped+8]
    ''' (nothing to anchor: the chain from the identity root IS the actor's frame, re.md H6) or not put on (S6b / S6d-0: BipedAttachFateOf
    ''' then gives NotMounted, with its notice). No other rule: no hidden piece (the anchor's RenderHide before P2 was the app's), no guard
    ''' for a NIF with BSConnectPoint::Children (the biped reads none: 0x14035D4F0, 0x14021F3B0). The destination's chain does not hide the
    ''' piece (Fallout 4 P6, 0x14035D842..869, SetAppCulled(false) up to [biped+8]): the preview culls a shape by its own NIF's chain only.
    ''' Once per shape: a shape that already has its record keeps it. Returns the record, or Nothing when the shape is not a whole model or
    ''' its host cannot keep a mount (not an IRuntimeSkinOverride).</summary>
    Public Function MountWhole(shape As IRenderableShape, hasNode As Func(Of String, Boolean), Optional anclaDelBiped As String = Nothing) As WholeMountResult?
        ArgumentNullException.ThrowIfNull(hasNode)
        Dim host = TryCast(shape, IRuntimeSkinOverride)
        If host Is Nothing Then Return Nothing
        If host.WholeMountResult.HasValue Then Return host.WholeMountResult
        Dim m = WholeMountOf(shape)
        If Not m.Applies Then Return Nothing
#If DEBUG Then
        ' ParityGate whole-mount-law [wm-no-cp-guard] directed mutant: the anchor's guard before P2 (a NIF with BSConnectPoint::Children
        ' left unmounted)
        If Fo4GBufferConstants.GateMutantOn("wm-cp-guard") Then
            Dim pts = BSConnectPointReader.ReadChildren(shape.NifContent).PointNames
            If pts IsNot Nothing AndAlso pts.Count > 0 Then Return Nothing
        End If
#End If
        Dim r As WholeMountResult
        If m.Target IsNot Nothing AndAlso hasNode(m.Target) Then
            host.ApplySyntheticAnchorSkin(New NiNode() With {.Name = New NiStringRef(m.Target)}, WholeMountBind(shape, m))
            r = New WholeMountResult(WholeMountDestination.Node, m.Target)
        Else
            r = New WholeMountResult(If(m.Fallback = WholeMountFallback.NotMounted, WholeMountDestination.NotMounted, WholeMountDestination.BipedRoot), m.Target)
            ' pre-S7 paso 8 (prenda-huesos): under [biped+8] the model is anchored to [biped+8]'s bone (<paramref name="anclaDelBiped"/>,
            ' AnclaDelBiped) with the same bind as under a Prn node - [biped+8]-&gt;AttachChild(clone, 1) (0x14035A590..5BC): its world is
            ' [biped+8]'s x its drawn chain. Without it, the identity frame as before (AnclaDelBiped's hole).
            If r.Destination = WholeMountDestination.BipedRoot AndAlso anclaDelBiped IsNot Nothing Then
                host.ApplySyntheticAnchorSkin(New NiNode() With {.Name = New NiStringRef(anclaDelBiped)}, WholeMountBind(shape, m))
            End If
#If DEBUG Then
            ' ParityGate whole-mount-law [wm-fallback] directed mutant: the anchor's rule before P2 (a Prn whose node is missing hides the piece)
            If Fo4GBufferConstants.GateMutantOn("wm-fallback-hide") AndAlso m.Target IsNot Nothing Then shape.RenderHide = True
#End If
        End If
        host.RecordWholeMount(r)
        Return r
    End Function

    ''' <summary>The bind of a whole model hung from its Prn's node: the shape's drawn chain from the identity root (L1, with the root's own
    ''' controllers' rest layer, and S6e for MountedFadeRoot: NodeRestLayer.DrawnGlobal of WholeMount.Origin) - the root's file local is not
    ''' in it.</summary>
    Friend Function WholeMountBind(shape As IRenderableShape, m As WholeMount) As Transform_Class
        Dim origin = m.Origin
#If DEBUG Then
        ' ParityGate whole-mount-law [wm-bind] directed mutant: the bind with the root's file local
        If Fo4GBufferConstants.GateMutantOn("wm-bind-file-local") Then origin = NifChainOrigin.File
#End If
        Return NodeRestLayer.DrawnGlobal(TryCast(shape.NifShape, NiAVObject), shape.NifContent, origin)
    End Function

    ''' <summary>Where the host's mount hung a whole model (WholeMountResult.Destination).</summary>
    Public Enum WholeMountDestination
        ''' <summary>Under the actor's node its Prn names (Fallout 4 P5 / P7, 0x14035D7C1..813 / 0x14035D8C0..924; Skyrim SE S7,
        ''' 0x14021F5F7..60A -&gt; 0x14021F6AD).</summary>
        Node
        ''' <summary>Under [biped+8], the actor's frame (WholeMountFallback.BipedRoot).</summary>
        BipedRoot
        ''' <summary>Not put on (WholeMountFallback.NotMounted).</summary>
        NotMounted
    End Enum

    ''' <summary>The host's whole mount of a shape (MountWhole), kept by the shape (IRuntimeSkinOverride.WholeMountResult).</summary>
    Public Structure WholeMountResult
        Public ReadOnly Destination As WholeMountDestination
        ''' <summary>The Prn's text, Nothing without one.</summary>
        Public ReadOnly Target As String
        Public Sub New(destination As WholeMountDestination, target As String)
            Me.Destination = destination : Me.Target = target
        End Sub
    End Structure

    ''' <summary>The origin of the NIF's NODE chains a shape of origin <paramref name="origin"/> reads (its bones, its skin root, its ancestors'
    ''' bounds): a kept shape's (Remounted) NIF-own nodes read the file's chain - its skin root is the mount's parent (SkinningHelper.MountedSkin)
    ''' and its skin bones the skeleton does not resolve go by the S6f seat (MovedBoneWorlds) once the buckets are built.</summary>
    Friend Function NodeChainOrigin(origin As NifChainOrigin) As NifChainOrigin
        Return If(origin = NifChainOrigin.Remounted, NifChainOrigin.File, origin)
    End Function

    ''' <summary>The notice of a shape the biped's attach leaves out of the actor (AttachNoticeOf): the composite view's (not drawn) and
    ''' the piece view's (drawn for editing) texts with their frame notices; ByCheckbox = the checkbox "Render hidden shapes"
    ''' (Setting_ShowHelperShapes) shows it in the composite view too (user decision 19-nov-2026, P1 point 1: the Outside shapes, both
    ''' games, with the notice as today). Applies = False: the attach keeps it.</summary>
    Friend Structure AttachNotice
        Friend ReadOnly Reason As String
        Friend ReadOnly Shown As String
        Friend ReadOnly ReasonId As PreviewModel.FrameNoticeId
        Friend ReadOnly ShownId As PreviewModel.FrameNoticeId
        Friend ReadOnly ByCheckbox As Boolean
        Friend ReadOnly Property Applies As Boolean
            Get
                Return Reason IsNot Nothing
            End Get
        End Property
        Friend Sub New(reason As String, shown As String, reasonId As PreviewModel.FrameNoticeId, shownId As PreviewModel.FrameNoticeId, byCheckbox As Boolean)
            Me.Reason = reason : Me.Shown = shown : Me.ReasonId = reasonId : Me.ShownId = shownId : Me.ByCheckbox = byCheckbox
        End Sub
    End Structure

    ''' <summary>The attach notice of <paramref name="shape"/> (AttachNotice): Outside and NotMounted (by its cause); nothing otherwise.
    ''' Its one caller is NifSceneVisibility.OutsideAttachOf.</summary>
    Friend Function AttachNoticeOf(shape As IRenderableShape) As AttachNotice
        If Not IsActorPiece(shape) Then Return Nothing      ' a loose piece (D-S5-19): nobody declares it worn
        ' pre-S7 paso 4 (user decision of 7-dec-2026): an Object Template piece the actor's tree does not hang (RecordConnectPointNotHung)
        Dim noColgada = If(shape.GameAttach = GameAttachKind.ConnectPoint, TryCast(shape, IRuntimeSkinOverride)?.ConnectPointNotHung, Nothing)
        If noColgada IsNot Nothing Then
            Return New AttachNotice(ConnectPointNotHungNotice(noColgada), ConnectPointNotHungShownNotice(noColgada),
                                    PreviewModel.FrameNoticeId.ConnectPointNotHungNotDrawn, PreviewModel.FrameNoticeId.ConnectPointNotHungShown, False)
        End If
        Dim a = BipedAttachFateOf(shape)
        Dim g = If(a.IsSse, "Skyrim SE", "Fallout 4")
        Select Case a.Fate
            Case BipedAttachFate.Outside
                Return New AttachNotice(OutsideAttachNotice(a.IsSse), OutsideAttachShownNotice(a.IsSse), PreviewModel.FrameNoticeId.OutsideSkinnedAttachNotDrawn,
                                        PreviewModel.FrameNoticeId.OutsideSkinnedAttachShown, True)
            Case BipedAttachFate.NotMounted
                Select Case a.Cause
                    Case NotMountedCause.RootNotNode
                        Return New AttachNotice(NotAttachedNotice(g, RootNotNodeCause), NotAttachedShownNotice(g, RootNotNodeCause),
                                                PreviewModel.FrameNoticeId.RootNotNodeNotDrawn, PreviewModel.FrameNoticeId.RootNotNodeShown, False)
                    Case NotMountedCause.SseFadeLastChildSkinned
                        Return New AttachNotice(NotAttachedNotice(g, FadeLastChildCause), NotAttachedShownNotice(g, FadeLastChildCause),
                                                PreviewModel.FrameNoticeId.SseFadeLastChildSkinnedNotDrawn, PreviewModel.FrameNoticeId.SseFadeLastChildSkinnedShown, False)
                    Case NotMountedCause.SseFadeChildAlpha
                        Dim t = FadeChildCrashNotice(a.CauseShape, "is a geometry with an alpha property")
                        Return New AttachNotice(t, t, PreviewModel.FrameNoticeId.SseFadeAlphaChildNotDrawn, PreviewModel.FrameNoticeId.SseFadeAlphaChildShown, False)
                    Case NotMountedCause.SseFadeChildDvpg
                        Dim t = FadeChildCrashNotice(a.CauseShape, "carries a DVPG extra data")
                        Return New AttachNotice(t, t, PreviewModel.FrameNoticeId.SseFadeDvpgChildNotDrawn, PreviewModel.FrameNoticeId.SseFadeDvpgChildShown, False)
                    Case NotMountedCause.SseFadeChildNull
                        Return Nothing                  ' S6 (parada A of group 5): its notice is the geometry crash's (SseWornModelCrash)
                    Case NotMountedCause.SseWholeWithoutTarget
                        Dim c = WholeWithoutTargetCause(a.CauseShape)
                        Return New AttachNotice(NotAttachedNotice(g, c), NotAttachedShownNotice(g, c),
                                                PreviewModel.FrameNoticeId.SseWholeWithoutTargetNotDrawn, PreviewModel.FrameNoticeId.SseWholeWithoutTargetShown, False)
                End Select
        End Select
        Return Nothing
    End Function

    ''' <summary>S6 (parada A of group 5, coordinator 5-dec-2026 applying P-V-2): the null entry of the clone's children array that crashes the game
    ''' when <paramref name="shape"/>'s model is put on (NotMountedCause.SseFadeChildNull: its index and why), Nothing when none - read by
    ''' RenderableMesh.GeometryCrashReason, the one producer of the geometry crash's notice.</summary>
    Friend Function SseWornModelCrash(shape As IRenderableShape) As String
        If shape Is Nothing OrElse Not IsActorPiece(shape) OrElse shape.GameAttach <> GameAttachKind.BipedWorn Then Return Nothing
        ' p7b-01: what a load fixes, evaluated once per shape (the draw gates read it every frame)
        Return _sseWornCrash.GetValue(shape, Function(s)
                                                 Dim a = BipedAttachFateOf(s)
                                                 Return New System.Runtime.CompilerServices.StrongBox(Of String)(If(a.Fate = BipedAttachFate.NotMounted AndAlso a.Cause = NotMountedCause.SseFadeChildNull, a.CauseShape, Nothing))
                                             End Function).Value
    End Function
    Private ReadOnly _sseWornCrash As New System.Runtime.CompilerServices.ConditionalWeakTable(Of IRenderableShape, System.Runtime.CompilerServices.StrongBox(Of String))

    ''' <summary>Ola 7b ronda 3: a Fallout 4 NIF (NifFile version FO4) - the game of the two laws of this module traced on Fallout4.exe
    ''' 1.11.240 only: Resolve's *_faceBones file (0x140653410) and RestTraceOf's rest layer. The biped's attach reads both games since S5 F2 P1
    ''' (BipedAttachFateOf, NifSceneVisibility.TracedEngine).</summary>
    Private Function TracedGame(nif As NifFile) As Boolean
        Dim ver = nif?.Header?.Version
        Return ver IsNot Nothing AndAlso ver.IsFO4()
    End Function

    ''' <summary>Ola 7b ronda 3 (r19i-01): the rest-layer law the trace covers for <paramref name="shape"/> (RestLawTrace): Fallout 4's biped
    ''' (BipedWorn) and connect point (ConnectPoint); Loose for a loose piece (rev-99, D-S5-19); Untraced for anything else - Skyrim SE, a
    ''' head part, a *_faceBones file.
    ''' It reads only what a load fixes: SkinningHelper.ExtractSkinnedGeometry evaluates it once per extraction and keeps it in the geometry
    ''' (SkinnedGeometry.RestTrace).</summary>
    Friend Function RestTraceOf(shape As IRenderableShape) As RestLawTrace
        If shape Is Nothing Then Return RestLawTrace.Untraced
        ' S5 F7f (user decision D-S5-19 of 23-nov-2026): the biped's / connect point's rest law only on an actor's piece; a loose piece is Untraced.
        Dim actorPiece = IsActorPiece(shape)
        Dim kind = shape.GameAttach
#If DEBUG Then
        ' the d19-loose-worn directed mutant (BipedAttachFateOf): the loose piece declared worn, as Wardrobe Manager did in ola 7b
        If Fo4GBufferConstants.GateMutantOn("d19-loose-worn") AndAlso Not actorPiece Then
            actorPiece = True
            If kind = GameAttachKind.Unknown Then kind = GameAttachKind.BipedWorn
        End If
#End If
        If Not actorPiece Then
#If DEBUG Then
            ' ParityGate fo4-attach-law [traza] / ShadowGate --attach-law [loose rest notice]'s directed mutant (rev-99): the loose piece as
            ' untraced, the conduct before rev-99 (the Error "the game NOT TRACED" on a piece drawn as its file by the user's decision)
            If Fo4GBufferConstants.GateMutantOn("loose-trace-untraced") Then Return RestLawTrace.Untraced
#End If
            Return RestLawTrace.Loose
        End If
        Dim traced = TracedGame(shape.NifContent)
#If DEBUG Then
        ' ronda 3 directed mutants (ParityGate fo4-attach-law [traza], ShadowGate --attach-law [sse v1] / [f2 HeadPart v1]): the 7b rest law
        ' applied where it is not traced - Skyrim SE, a Fallout 4 head part
        If Fo4GBufferConstants.GateMutantOn("ga-rest-trace-sse") Then traced = shape.NifContent?.Header?.Version IsNot Nothing
        If Fo4GBufferConstants.GateMutantOn("ga-rest-trace-headpart") AndAlso kind = GameAttachKind.HeadPart Then kind = GameAttachKind.BipedWorn
#End If
        If Not traced Then Return RestLawTrace.Untraced
        Select Case kind
            Case GameAttachKind.BipedWorn : Return RestLawTrace.Biped
            Case GameAttachKind.ConnectPoint : Return RestLawTrace.ConnectPoint
            Case GameAttachKind.ArtObject : Return RestLawTrace.ArtObject
            Case Else : Return RestLawTrace.Untraced
        End Select
    End Function

    ''' <summary>0x1403602D0: some geometry of the tree under <paramref name="node"/> (children by vt+0x20, NiNode) has a skin.</summary>
    Private Function TreeHasSkin(nif As NifFile, node As NiNode, seen As HashSet(Of INiObject)) As Boolean
        If node Is Nothing OrElse Not seen.Add(node) Then Return False
        For Each c In NifLinkLaw.EngineChildren(nif, NifLinkLaw.Arbol(nif), node)                ' pre-S7 paso 9 (rv-36 C2): the engine's children
            Dim s = TryCast(c, INiShape)
            If s IsNot Nothing AndAlso EngineSkinLaw.HasSkin(nif, s) Then Return True
            Dim n = TryCast(c, NiNode)
            If n IsNot Nothing AndAlso TreeHasSkin(nif, n, seen) Then Return True
        Next
        Return False
    End Function

    ''' <summary>The notice of a composite view (the shape is not drawn): the user's words (decision 19-oct-2026) in the culling notices'
    ''' form, cause then consequence (NifSceneVisibility: "Bounding sphere of radius 0: Fallout 4 does not draw it"), so the line reads
    ''' "Outside the skinned attach: Fallout 4 does not draw it (n shapes)" - one parenthesis (p7b-06). S5 F2 P1: the game's name (Skyrim SE's
    ''' attach, S6b / S6c / S6d-0).</summary>
    Friend Function OutsideAttachNotice(isSse As Boolean) As String
        Return $"Outside the skinned attach: {If(isSse, "Skyrim SE", "Fallout 4")} does not draw it"
    End Function
    ''' <summary>The notice of a piece view (drawn for editing, RenderIntent.DrawEngineSkippedForEditing), in the culling notices' piece form
    ''' ("Fallout 4: bounding sphere of radius 0"): the line "Drawn by the preview, not by the game (n shapes): Fallout 4: outside the skinned
    ''' attach when worn" says once that the game does not draw it (p7b-06).</summary>
    Friend Function OutsideAttachShownNotice(isSse As Boolean) As String
        Return $"{If(isSse, "Skyrim SE", "Fallout 4")}: outside the skinned attach when worn"
    End Function
    ''' <summary>S5 F2 P1 (coordinator 19-nov-2026, P1 point 5): the convention of what the game does not attach, "Skyrim SE does not attach
    ''' this mesh: &lt;cause&gt;" (composite view, not drawn).</summary>
    Private Function NotAttachedNotice(game As String, cause As String) As String
        Return $"{game} does not attach this mesh: {cause}"
    End Function
    ''' <summary>The piece view's form of NotAttachedNotice (drawn for editing): "Skyrim SE: not attached when worn: &lt;cause&gt;".</summary>
    Private Function NotAttachedShownNotice(game As String, cause As String) As String
        Return $"{game}: not attached when worn: {cause}"
    End Function
    ''' <summary>pre-S7 paso 4: the composite view's notice of a piece the actor's tree does not hang (not drawn), in the form of
    ''' NotAttachedNotice: «Fallout 4 does not hang this piece by its connect point: &lt;OMOD&gt;: &lt;the law's cause&gt;».</summary>
    Private Function ConnectPointNotHungNotice(pieceAndCause As String) As String
        Return $"Fallout 4 does not hang this piece by its connect point: {pieceAndCause}"
    End Function
    ''' <summary>The piece view's form (drawn for editing): «Fallout 4: not hung by its connect point: &lt;OMOD&gt;: &lt;cause&gt;».</summary>
    Private Function ConnectPointNotHungShownNotice(pieceAndCause As String) As String
        Return $"Fallout 4: not hung by its connect point: {pieceAndCause}"
    End Function
    ''' <summary>L6 (NotMountedCause.RootNotNode).</summary>
    Private Const RootNotNodeCause As String = "its root is not a node"
    ''' <summary>S6d-1 (NotMountedCause.SseFadeLastChildSkinned).</summary>
    Private Const FadeLastChildCause As String = "the last child of its BSFadeNode root holds a skinned geometry, which the biped keeps out of the actor"
    ''' <summary>S5 F2 P2 (L2, S7d; NotMountedCause.SseWholeWithoutTarget): the Prn that names no node of the skeleton, or none.</summary>
    Private Function WholeWithoutTargetCause(target As String) As String
        If target Is Nothing Then Return "it has no Prn extra data naming a node to hang it from, and the attach keeps no skinned child of its root"
        Return $"the node '{target}' its Prn extra data names is not in the skeleton, and the attach keeps no skinned child of its root"
    End Function
    ''' <summary>S6d-x (propuesta_raiz.md 5.1, ronda 6 rev-r-33): the shape and the real cause; the same text in both views.</summary>
    Private Function FadeChildCrashNotice(shapeName As String, cause As String) As String
        Return $"Skyrim SE crashes when this mesh is equipped: '{shapeName}', a direct child of the BSFadeNode root, {cause}"
    End Function
    ''' <summary>The notice of a *_faceBones.nif opened by hand (user decision 19-oct-2026).</summary>
    Friend Const FaceBonesNotice As String = "the game uses this file only as face input; it never draws it"

    ' ==================================================================================================================================
    ' S6f - the skin bones the actor's live tree does not have (S5 F2 P2; propuesta_raiz.md 2.4 S6f, 5.1 "S6f", 6 moved-bones; user
    ' decisions 19-nov-2026 (2) and the 20-nov stop: the seat runs when the buckets are rebuilt)
    ' ==================================================================================================================================

    ''' <summary>How the actor's live tree places a skin bone of a mounted shape that the skeleton does not resolve (MovedBone).</summary>
    Friend Enum MovedBoneKind
        ''' <summary>By the law: world = the anchor's world x MovedBone.Chain.</summary>
        Law
        ''' <summary>A Skyrim SE bone named by the physics XML its NIF declares (SmpPhysicsXml.NombresDeHueso): the physics plugin moves it
        ''' in the game and is not transcribed; user decision 19-nov-2026 (2), "Como hoy, sin aviso": the preview keeps the file's world
        ''' (SkinningHelper's reader as before S6f), without a notice.</summary>
        PhysicsAsFile
    End Enum

    ''' <summary>The place of one skin bone in the actor's live tree (MovedBoneWorlds): the node the game binds it to is either a bone of
    ''' the skeleton (no MovedBone: SkinningHelper reads the skeleton) or a node of a NIF the biped already put into the tree. Its world is
    ''' the live tree's, top-down from the skeleton bone <see cref="AnchorName"/> (Nothing = [biped+8] absent or a physics bone on the way:
    ''' the identity frame of the preview): each node of <see cref="Pasos"/> - the drawn locals (NodeRestLayer.DrawnLocal, the rest of each
    ''' node's own controllers) from the node hung in the live tree down to the bound node - by its class's UpdateWorldData from its parent's
    ''' world, the anchor's first (pre-S7 paso 14, decision of the user of 17-dic: the hung node is a child of [biped+8], AttachChild
    ''' 0x1416BE690 / SSE vt+0x1A8, and the live tree's update computes each child's world from its parent's: world = parent's world x local,
    ''' UpdateWorldData FO4 0x1416C8BD6 / SSE 0x140EEBFE2 with the game's operator* FO4 0x140344820 / SSE 0x1403059A0, top-down). Bind and pose
    ''' read the same steps, each from the anchor's bind or posed world (SkinningHelper.MovedBoneWorld). <see cref="Chain"/> = the same steps
    ''' from no parent (the chain's own world: the gate recorder and the seat's checks).</summary>
    Friend NotInheritable Class MovedBone
        Friend ReadOnly Kind As MovedBoneKind
        Friend ReadOnly AnchorName As String
        Friend ReadOnly Chain As Transform_Class
        ''' <summary>The steps from the hung node down: each node and its drawn local, in the engine's order; Nothing for a placement that is
        ''' not a chain under an anchor (a directed mutant).</summary>
        Friend ReadOnly Pasos As IReadOnlyList(Of (Nodo As NiAVObject, Local As Transform_Class))
        ''' <summary>The game whose operator* composes the steps (NifSceneVisibility.TracedEngine of the piece).</summary>
        Friend ReadOnly Sse As Boolean?
        ''' <summary>What the rest layer did on the chain (the frame's notices: TransformDrivenAtRest, TransformRestNotDeterminable,
        ''' PathControllerAtRest).</summary>
        Friend ReadOnly Report As NodeRestLayer.ChainReport
        Friend Sub New(kind As MovedBoneKind, anchorName As String, chain As Transform_Class, report As NodeRestLayer.ChainReport,
                       Optional pasos As IReadOnlyList(Of (Nodo As NiAVObject, Local As Transform_Class)) = Nothing, Optional sse As Boolean? = Nothing)
            Me.Kind = kind : Me.AnchorName = anchorName : Me.Chain = chain : Me.Report = report : Me.Pasos = pasos : Me.Sse = sse
        End Sub
        ''' <summary>The same placement in bits (the seat's rerun recomputes only the meshes whose result changed).</summary>
        Friend Function SameAs(o As MovedBone) As Boolean
            If o Is Nothing OrElse o.Kind <> Kind OrElse Not String.Equals(o.AnchorName, AnchorName, StringComparison.OrdinalIgnoreCase) Then Return False
            If Kind = MovedBoneKind.PhysicsAsFile Then Return True
            If Not SameBits(o.Chain, Chain) Then Return False
            If (o.Pasos Is Nothing) <> (Pasos Is Nothing) Then Return False
            If Pasos Is Nothing Then Return True
            If o.Pasos.Count <> Pasos.Count OrElse Nullable.Equals(o.Sse, Sse) = False Then Return False
            For i = 0 To Pasos.Count - 1
                If o.Pasos(i).Nodo IsNot Pasos(i).Nodo OrElse Not SameBits(o.Pasos(i).Local, Pasos(i).Local) Then Return False
            Next
            Return True
        End Function
    End Class

    ''' <summary>The S6f result of one shape (MovedBoneWorlds): its skin bones the skeleton does not resolve, by the NIF node of its palette,
    ''' the notice of a physics XML its NIF declares and the preview could not read, and (pre-S7 paso 8, rev8-01) the notice of an actor
    ''' without [biped+8] where the game crashes.</summary>
    Friend NotInheritable Class ShapeMovedBones
        Friend ReadOnly Bones As IReadOnlyDictionary(Of NiNode, MovedBone)
        ''' <summary>"Skyrim SE physics XML &lt;path&gt; could not be read: bones placed without physics" (propuesta_raiz.md 5.1), Nothing
        ''' otherwise (FrameNoticeId.SmpPhysicsXmlNotRead).</summary>
        Friend ReadOnly PhysicsXmlNotice As String
        ''' <summary>BipedRootMissingNotice, Nothing otherwise (FrameNoticeId.BipedRootMissing).</summary>
        Friend ReadOnly BipedRootNotice As String
        ''' <summary>An art object's (ArtObjectLaw): <see cref="Bones"/> are all its bones, its own, and none is looked for in the skeleton by name (0x14035F890 does not run on it).</summary>
        Friend ReadOnly OwnBones As Boolean
        ''' <summary>An art object's geometry with a skin: the place of the geometry itself, which its world bound needs besides its bones' and its skin root's (0x1416D54A0); Nothing otherwise.</summary>
        Friend ReadOnly Geometry As MovedBone
        Friend Sub New(bones As IReadOnlyDictionary(Of NiNode, MovedBone), physicsXmlNotice As String, Optional bipedRootNotice As String = Nothing,
                       Optional ownBones As Boolean = False, Optional geometry As MovedBone = Nothing)
            Me.Bones = bones : Me.PhysicsXmlNotice = physicsXmlNotice : Me.BipedRootNotice = bipedRootNotice : Me.OwnBones = ownBones : Me.Geometry = geometry
        End Sub
        Friend Function SameAs(o As ShapeMovedBones) As Boolean
            If o Is Nothing OrElse Not String.Equals(o.PhysicsXmlNotice, PhysicsXmlNotice, StringComparison.Ordinal) OrElse o.Bones.Count <> Bones.Count Then Return False
            If Not String.Equals(o.BipedRootNotice, BipedRootNotice, StringComparison.Ordinal) Then Return False
            If o.OwnBones <> OwnBones OrElse (o.Geometry Is Nothing) <> (Geometry Is Nothing) OrElse (Geometry IsNot Nothing AndAlso Not Geometry.SameAs(o.Geometry)) Then Return False
            For Each kv In Bones
                Dim other As MovedBone = Nothing
                If Not o.Bones.TryGetValue(kv.Key, other) OrElse Not kv.Value.SameAs(other) Then Return False
            Next
            Return True
        End Function
    End Class

    ''' <summary>The notice of a physics XML the NIF declares and the preview could not read (propuesta_raiz.md 5.1, rev-r-37).</summary>
    Friend Function PhysicsXmlNotReadNotice(path As String) As String
        Return $"Skyrim SE physics XML {path} could not be read: bones placed without physics"
    End Function

    ''' <summary>Gate recorder of the seat (WmMismaEscenaGate --mode capture): Nothing outside a gate. Set, MovedBoneWorlds hands it, per
    ''' piece, the skeleton it searched, the physics XML it read and each bone it placed (NoteMovedPiece).</summary>
    Friend GateMovedBonesNote As Action(Of String) = Nothing

    ''' <summary>The recorder's lines of one piece (GateMovedBonesNote).</summary>
    Private Sub NoteMovedPiece(nota As Action(Of String), rep As IRenderableShape, nif As Nifcontent_Class_Manolo, skel As SkeletonInstance, isSse As Boolean,
                               xml As String, binders As List(Of INiShape), porForma As Dictionary(Of INiShape, Dictionary(Of NiNode, MovedBone)))
        nota($"[s6f-seat] piece of '{rep.ShapeName}' ({If(isSse, "Skyrim SE", "Fallout 4")}): skeleton {If(skel.HasSkeleton, "loaded", "NOT LOADED")} " &
             $"({skel.SkeletonDictionary.Count} name(s)), {binders.Count} binding shape(s); physics XML: {xml}")
        For Each g In binders
            Dim mapa As Dictionary(Of NiNode, MovedBone) = Nothing
            If Not porForma.TryGetValue(g, mapa) Then Continue For
            Dim todos = SkinBonesOf(nif, g)
            nota($"[s6f-seat]   shape '{TryCast(g, NiAVObject)?.Name?.String}': {todos.Count} skin bone(s), {todos.Count - mapa.Count} in the skeleton, " &
                 $"{mapa.Values.Where(Function(m) m.Kind = MovedBoneKind.Law).Count()} Law, {mapa.Values.Where(Function(m) m.Kind = MovedBoneKind.PhysicsAsFile).Count()} PhysicsAsFile")
            For Each kv In mapa
                Dim mundo = Transform_Class.GetGlobalTransform(kv.Key, nif)
                Dim sede = If(kv.Value.Kind = MovedBoneKind.Law AndAlso kv.Value.Chain IsNot Nothing, kv.Value.Chain, mundo)
                Dim antes = mundo.Translation, despues = sede.Translation
                Dim ra = mundo.Rotation, rs = sede.Rotation
                Dim dR = {ra.M11 - rs.M11, ra.M12 - rs.M12, ra.M13 - rs.M13, ra.M21 - rs.M21, ra.M22 - rs.M22, ra.M23 - rs.M23,
                          ra.M31 - rs.M31, ra.M32 - rs.M32, ra.M33 - rs.M33}.Select(Function(v) Math.Abs(v)).Max()
                nota($"[s6f-seat]     {kv.Value.Kind} '{kv.Key.Name?.String}' anchor '{If(kv.Value.AnchorName, "[biped+8]")}': file world T ({antes.X:R}, {antes.Y:R}, {antes.Z:R}) " &
                     $"-> seat T ({despues.X:R}, {despues.Y:R}, {despues.Z:R}), max |dR| {dR:R}, S {mundo.Scale:R} -> {sede.Scale:R}" &
                     $"{If(kv.Value.Kind = MovedBoneKind.Law AndAlso kv.Value.AnchorName IsNot Nothing, " x the anchor's world", "")}")
            Next
        Next
    End Sub

    ''' <summary>One NIF the biped puts into the actor (a piece of MovedBoneWorlds): its clone's nodes as the walk leaves them.</summary>
    Private NotInheritable Class LivePiece
        Friend Nif As Nifcontent_Class_Manolo
        ''' <summary>The origin of its clone's locals (NodeRestLayer.DrawnLocal): MountedRoot (L1, the root's local the identity before the
        ''' attach: Fallout 4 0x14035A3EC..441 before 0x14035A4B9; Skyrim SE 0x1402199CE..A14 before 0x140219B02), MountedFadeRoot under a
        ''' BSFadeNode root (S6e runs in each 0x14021D170(child, 0) before its bones are bound: 0x14021D26B..28F, 0x14021D750).</summary>
        Friend Origin As NifChainOrigin
        ''' <summary>Nodes no longer under their file parent: hung under [biped+8] (a moved bone) or removed from the clone (S6b / S6d-0).</summary>
        Friend ReadOnly Unlinked As New HashSet(Of NiAVObject)(ReferenceEqualityComparer.Instance)
        ''' <summary>Skyrim SE: the bone names its physics XML gives (Leido and parsed), Nothing otherwise. Read-only: the set is
        ''' SmpPhysicsXml.HuesosDeFisica's memory, shared by every rebuild that hits it (rev-L2-2).</summary>
        Friend Physics As IReadOnlySet(Of String)
#If DEBUG Then
        ''' <summary>DEBUG (ParityGate moved-bones mutants s6f-smp-all / s6f-smp-unread-file): every bone of the piece a physics bone.</summary>
        Friend PhysicsAll As Boolean
#End If
    End Class

    ''' <summary>A node hung in the live tree with its subtree (MovedBoneWorlds): a moved bone under [biped+8], or a whole model's root under
    ''' its Prn node or [biped+8]. Its place in the preorder of [biped+8] (Key, Depth, Seq): a subtree hung at a skeleton node is visited after
    ''' that node's own descendants (AttachChild(child, 1) takes the first free slot of the children array, 0x1416BE690 / Skyrim SE NiNode
    ''' vt+0x1D0: the skeleton's array has none), the deeper node first; one hung at [biped+8] after the whole skeleton; in attach order.</summary>
    Private Structure LiveRoot
        Friend Node As NiAVObject
        Friend Piece As LivePiece
        Friend AnchorName As String
        Friend Key As Integer
        Friend Depth As Integer
        Friend Seq As Integer
        ''' <summary>A whole model's root (not a moved bone).</summary>
        Friend Whole As Boolean
    End Structure

    ''' <summary>S6f, THE seat of both games (propuesta_raiz.md 2.4 S6f, 5.1): where the actor's live tree binds each skin bone of a shape the
    ''' skinned attach mounts, when the skeleton has no node of its name.
    ''' <list type="bullet">
    ''' <item>The engine: for each shape the attach mounts and each bone of its skin in the array's order, a preorder search of the live tree
    ''' of [biped+8] by name (Skyrim SE 0x14021D750..82C: 0x140EF4930 -&gt; 0x140EF5350; Fallout 4 0x14035F890: 0x14035F8E0..F9FA, 0x1416C6510;
    ''' both pools fold case: S7b, 0x14167DDB8). Found: the bone is bound to that node (Skyrim SE 0x14021D77B..79B; Fallout 4 0x14035F90D..9B1). Not found:
    ''' [biped+8]-&gt;AttachChild(the clone's own node, 1) (Skyrim SE 0x14021D81E; Fallout 4 0x14035F9B3..9C8): the node moves under the actor's root with its
    ''' local and its subtree - from then on a later bone of that subtree is found, a bone before its parent in the array moves alone. Not
    ''' read: the parent of the mount (r8) - it runs in S6c, S6d-0 and S6d-1 alike.</item>
    ''' <item>Which shapes bind (the attach's walks): Fallout 4, each skinned geometry that is a direct child of the root (0x14035ED1A..EECA,
    ''' 0x14035EE3C); Skyrim SE S6c, each skinned GetAsBSGeometry direct child of the root (0x14021D6FF..70A); S6d (BSFadeNode root),
    ''' 0x14021D170(child, 0) for each direct child in order (0x14021CFC8..D03B): the skinned GetAsBSGeometry children of each direct child
    ''' that is a node. A whole model binds none (FO4 F14, S6a, S6b).</item>
    ''' <item>The actor's order (ActorAssembly): the pieces in RegistrationOrder.AssemblyRank's order (Skyrim SE ProcessAttachments, the
    ''' biped entries 0..41: 0x140218FB1..219218; Fallout 4 the host's order, as AssemblyRank), the host's order between equals; a piece no
    ''' entry hangs (ActorAssembly.EntryNeverWalked), a head part and the skeleton's own tree are not walked (declared in the design: the
    ''' FaceGen head's nodes, hung before the biped by Skyrim SE 0x1403C4DC0, are not in this simulation).</item>
    ''' <item>The live tree also holds the WHOLE models hung before (rev-r-29): FO4 F19 / P7, Skyrim SE S6a / S6b / S6d-0 by 0x14021F3B0 - at
    ''' the skeleton node their Prn names (IRuntimeSkinOverride.WholeMountResult) or at [biped+8]; without the host's mount (Wardrobe
    ''' Manager), at [biped+8], where BipedAttachFateOf / ChainOriginOf draw it. Not in the tree: a model the biped does not put on
    ''' (NotMounted, a S6d-x crash), S6b's removed direct children (0x14021D504..55B) and S6d's removed grandchildren (0x14021D504..561), the
    ''' root a kept shape's attach releases (Fallout 4 0x14035A719), and the kept geometries, hung at the mount's parent above [biped+8]
    ''' (SkinningHelper.MountParentWorld: Fallout 4 0x14035DCF9..DD5C; no "SkinAttachment" node in the corpus' skeletons).</item>
    ''' <item>"Found in the skeleton" = its SkeletonDictionary (OrdinalIgnoreCase), first (design 5.1); the rest of the tree in preorder.</item>
    ''' <item>The walk is the actor's: [biped+8]'s live tree hangs from the skeleton the actor loads (its race's, or the one the host draws
    ''' it with); a loose piece is no actor's (S5 F7f, D-S5-19: Wardrobe Manager and every loose host draw it as its file, IsActorPiece).
    ''' A view whose skeleton has no bone (SkeletonDictionary empty: no skeleton configured, or one that did
    ''' not load) is not an actor: its pieces are not walked and their bones keep the file's world, as SkinningHelper's readers draw every
    ''' bone of a view without a skeleton (S5 F2 p2d: walking it moved every skin bone under [biped+8] with its own local - the UBE body of
    ''' WM's capture broken, WmMismaEscenaGate [s6f-seat] lines of bat\s5f2p2d1).</item>
    ''' <item>Skyrim SE physics (decision 2): a bone its NIF's physics XML names (SmpPhysicsXml.HuesosDeFisica = LeerXmlDeclarado +
    ''' NombresDeHueso, memorized per NIF and path and validated by the read's seal: rev-L2-2, Leido) keeps the file's
    ''' world without a notice, and its node still moves (the engine moves it; the plugin moves its transform later); a XML declared and
    ''' not read: every bone by the law, with PhysicsXmlNotReadNotice.</item>
    ''' </list>
    ''' Runs when the buckets are rebuilt (PreviewModel.RebuildRenderBuckets; decision of the 20-nov stop): the one moment ActorAssembly is
    ''' written. <paramref name="shapes"/> = the scene's shapes in the host's order; <paramref name="skeletonOf"/> = the shape's skeleton
    ''' (Nothing: SkeletonInstance.Default); <paramref name="dataRoot"/> = the game's Data folder (the loose XML on disk, rev-r-40).</summary>
    ''' <summary>pre-S7 paso 8 (prenda-huesos, user decision of 9-dic; re\prenda_huesos\re_prenda_huesos.md A.2, B.2): THE NAME of the actor's
    ''' [biped+8], by game. Fallout 4: the Part Node of the race's body part data part of type 0x12, the Root part (the biped's ctor
    ''' 0x1403585D0: 0x1403586F2..760 -&gt; 0x140377A10, re\paso4\re_armo_colgado.md 1.4), <paramref name="nodoDeLaParteRaiz"/> (the caller reads
    ''' the race's BPTD: ConnectPointTreeLaw.NodoDeLaParteRaiz). Skyrim SE: "NPC Root [Root]" (the biped's ctor 0x140217C10: 0x140217CF0..D03,
    ''' 0x140FDDAC0(3D, 0x1401544F0(), 1); the table 0x14219DF30's first string, 0x140224BFD..C04). The one place both readings live.</summary>
    Public Function NodoDelBipedDelActor(isSse As Boolean, nodoDeLaParteRaiz As String) As String
        Return If(isSse, NifSceneVisibility.SseNpcRootName, nodoDeLaParteRaiz)
    End Function

    ''' <summary>pre-S7 paso 8 (prenda-huesos): the skeleton bone that is the actor's [biped+8] - <see cref="SkeletonInstance.NodoDelBiped"/>
    ''' when the actor's 3D has a node of that name (both biped ctors look the node up by name in the 3D: Fallout 4 0x140377A10, Skyrim SE
    ''' 0x140FDDAC0), else Nothing. Nothing is also a view that is no actor's (no name written). The anchor of everything the biped hangs at
    ''' [biped+8]: a skin bone the actor's tree does not have (MovedBoneWorlds; Fallout 4 0x14035F9B3..9C8, Skyrim SE 0x14021D810..81E) and a
    ''' whole model without its Prn's node (MountWhole; Fallout 4 0x14035A590..5BC). Without the node (rev8-01; no race with NPC lacks it:
    ''' re_prenda_huesos.md E, censo\*_biped8.tsv - a mod's race can): Fallout 4 does not hang the bone (0x14035F9BA test rcx,rcx / je), which
    ''' keeps the world its constructor gave it (NiNotHungWorld); Skyrim SE's bone hang (0x14021D810..81E, re_prenda_huesos.md H3) and both
    ''' games' whole model at [biped+8] (Fallout 4 0x14035A5AF..5BC, Skyrim SE 0x140219C97..CA4) dereference it without a test - the game
    ''' crashes: the preview keeps its count (the identity frame) and says so (BipedRootMissingNotice, FrameNoticeId.BipedRootMissing).</summary>
    Public Function AnclaDelBiped(skel As SkeletonInstance) As String
        If skel Is Nothing OrElse String.IsNullOrEmpty(skel.NodoDelBiped) Then Return Nothing
#If DEBUG Then
        ' ParityGate moved-bones [s6f-anchor] directed mutant: [biped+8] as the identity frame (the seat before paso 8)
        If Fo4GBufferConstants.GateMutantOn("s6f-anchor-identity") Then Return Nothing
#End If
        Return If(skel.SkeletonDictionary.ContainsKey(skel.NodoDelBiped), skel.NodoDelBiped, Nothing)
    End Function

    ''' <summary>pre-S7 paso 8 (rev8-01): the world of a Fallout 4 skin bone the actor's tree does not have when the actor has no [biped+8] -
    ''' the identity. The bone is not hung (0x14035F9BA) and stays out of the actor's tree (the attach unlinks every non-geometry child of the
    ''' clone's root, 0x14035ED52..EDBB), so no world update reaches it; its world is the one its NiAVObject constructor wrote (0x1416C91F0:
    ''' 0x1416C9300 -&gt; NiTransform identity 0x1416B6A50), since the clone copies only the local (NiAVObject::CopyMembers 0x1416C80CB..14C).
    ''' re\paso8\re_altura.md 6.</summary>
    Private Function NiNotHungWorld() As MovedBone
        Return New MovedBone(MovedBoneKind.Law, Nothing, New Transform_Class(), New NodeRestLayer.ChainReport())
    End Function

    ''' <summary>pre-S7 paso 8 (rev8-01): the notice of an actor whose skeleton has no [biped+8] where the game dereferences it and crashes
    ''' (see AnclaDelBiped); the preview draws with the identity frame.</summary>
    Friend Function BipedRootMissingNotice(skel As SkeletonInstance, isSse As Boolean, queCuelga As String) As String
        Dim nodo = If(String.IsNullOrEmpty(skel?.NodoDelBiped), "the Root part's node", $"'{skel.NodoDelBiped}'")
        Return $"the actor's skeleton has no {nodo} ([biped+8]): {If(isSse, "Skyrim SE", "Fallout 4")} crashes hanging {queCuelga} there - drawn with the identity frame"
    End Function

    Friend Function MovedBoneWorlds(shapes As IReadOnlyList(Of IRenderableShape), skeletonOf As Func(Of IRenderableShape, SkeletonInstance),                                     dataRoot As String) As Dictionary(Of IRenderableShape, ShapeMovedBones)
        ' pre-S7 paso 9, rev9-01: ONE Link per NIF of the pieces for the whole seat (FindLive, FindInSubtree, PlaceOf, NoteMovedPiece)
        Using NifStaticState.AmbitoDeVariosHilos(shapes.Where(Function(x) x IsNot Nothing).Select(Function(x) CType(x.NifContent, NifFile)))
            Return MovedBoneWorldsEnElAmbito(shapes, skeletonOf, dataRoot)
        End Using
    End Function

    ''' <summary><see cref="MovedBoneWorlds"/>'s body, inside the scope its wrapper opens (NifLinkLaw).</summary>
    Private Function MovedBoneWorldsEnElAmbito(shapes As IReadOnlyList(Of IRenderableShape), skeletonOf As Func(Of IRenderableShape, SkeletonInstance),                                     dataRoot As String) As Dictionary(Of IRenderableShape, ShapeMovedBones)
        Dim result As New Dictionary(Of IRenderableShape, ShapeMovedBones)(ReferenceEqualityComparer.Instance)
        If shapes Is Nothing OrElse shapes.Count = 0 Then Return result
        ' The pieces: one per NIF, its shapes in the host's order, its representative the first biped shape.
        Dim piezas As New List(Of (Nif As Nifcontent_Class_Manolo, Rep As IRenderableShape, Fate As BipedAttach, Host As Integer, Shapes As List(Of IRenderableShape)))
        Dim porNif As New Dictionary(Of Nifcontent_Class_Manolo, Integer)(ReferenceEqualityComparer.Instance)
        For i = 0 To shapes.Count - 1
            Dim s = shapes(i)
            If s?.NifContent Is Nothing Then Continue For
            Dim k As Integer
            If porNif.TryGetValue(s.NifContent, k) Then
                piezas(k).Shapes.Add(s)
                Continue For
            End If
            Dim a = BipedAttachFateOf(s)
            If a.Fate = BipedAttachFate.NotApplied Then Continue For
            Dim asm = s.ActorAssembly
            ' S5 F7f (user decision D-S5-19 of 23-nov-2026): only an actor's worn piece is walked; a loose piece (no actor: BipedAttachFateOf NotApplied)
            ' keeps its bones the skeleton does not have at the file's world, by its own hierarchy (S3's branch of SkinningHelper).
            Dim walked = asm.Kind = ActorAssemblyKind.Worn AndAlso asm.Index < ActorAssembly.EntryNeverWalked
#If DEBUG Then
            If Fo4GBufferConstants.GateMutantOn("d19-loose-worn") AndAlso asm.Kind = ActorAssemblyKind.Loose Then walked = True
            ' ParityGate moved-bones directed mutant: the actor's order ignored - every piece walked, the skeleton's and head parts' included.
            If Fo4GBufferConstants.GateMutantOn("s6f-every-piece") Then walked = True
#End If
            If Not walked Then Continue For
            porNif(s.NifContent) = piezas.Count
            piezas.Add((s.NifContent, s, a, i, New List(Of IRenderableShape) From {s}))
        Next
        GateMovedBonesNote?.Invoke($"[s6f-seat] run: {shapes.Count} shape(s), {piezas.Count} piece(s) walked")
        Dim orden = piezas.OrderBy(Function(p) PreviewModel.RegistrationOrder.AssemblyRank(p.Rep.ActorAssembly, p.Fate.IsSse).Rank).
                           ThenBy(Function(p) PreviewModel.RegistrationOrder.AssemblyRank(p.Rep.ActorAssembly, p.Fate.IsSse).SubRank).
                           ThenBy(Function(p) p.Host).ToList()
        Dim vivos As New List(Of LiveRoot)
        Dim seq = 0
        Dim preorden As New Dictionary(Of SkeletonInstance, Dictionary(Of String, (Last As Integer, Depth As Integer)))(ReferenceEqualityComparer.Instance)
        For Each p In orden
            Dim root = TryCast(ModelRoot(p.Nif), NiNode)
            If root Is Nothing Then Continue For
            Dim skel = If(skeletonOf?.Invoke(p.Rep), SkeletonInstance.Default)
            Dim isSse = p.Fate.IsSse
            Dim sinEsqueleto = skel.SkeletonDictionary.Count = 0
#If DEBUG Then
            ' ParityGate moved-bones directed mutant: a view with no skeleton walked as an actor (every skin bone moved under [biped+8]).
            If Fo4GBufferConstants.GateMutantOn("s6f-no-skeleton-walk") Then sinEsqueleto = False
#End If
            If sinEsqueleto Then
                GateMovedBonesNote?.Invoke($"[s6f-seat] piece of '{p.Rep.ShapeName}' ({If(isSse, "Skyrim SE", "Fallout 4")}): no skeleton loaded - not walked (the file's world)")
                Continue For
            End If
#If DEBUG Then
            ' ParityGate moved-bones directed mutant: the seat for Skyrim SE only (Fallout 4 back to the file's world).
            If Not isSse AndAlso Fo4GBufferConstants.GateMutantOn("s6f-sse-only") Then Continue For
#End If
            Dim kids = DirectChildren(p.Nif, root)
            Dim pieza As New LivePiece With {.Nif = p.Nif, .Origin = NifChainOrigin.MountedRoot}
            Dim binders As New List(Of INiShape)
            Dim hangs As Boolean
            If Not isSse Then
                ' rev-L1-2 of the S5 closing, closed by rule 13 with the measurement (coordinator 25-nov): Fallout 4's attach RemoveChild's
                ' each direct child of the root that is not geometry (0x14035ED52..EDBB), and this walk does not put them in pieza.Unlinked
                ' as the Skyrim SE branches do. The walk hangs the subtree of a skin bone, so the two differ ONLY when a skin bone is the
                ' NIF's root; measured on the 1267 ARMA world models (MOD2 / MOD3) of the 7 masters and the 3427 readable ShapeData NIFs:
                ' 0 roots that are a skin bone (impl\out\s5lote\l12\censo_l12.txt, censo_l12.py). Nothing drawn changes; not traced further.
                If TreeHasSkin(p.Nif, root, New HashSet(Of INiObject)(ReferenceEqualityComparer.Instance)) Then
                    For Each c In kids
                        Dim g = TryCast(c, INiShape)
                        If g IsNot Nothing AndAlso EngineSkinLaw.HasSkin(p.Nif, g) Then binders.Add(g)
                    Next
                Else
                    hangs = True
                End If
            ElseIf Not SseTreeHasGeometrySkin(p.Nif, root, New HashSet(Of INiObject)(ReferenceEqualityComparer.Instance)) Then
                hangs = True                                                                               ' S6a
            ElseIf NifSceneVisibility.SseAsFadeNode(root) Then
                If SseFadeCrash(p.Nif, root).Cause <> NotMountedCause.None Then Continue For            ' S6d-x: the game crashes
                pieza.Origin = WholeOrigin(p.Fate)                                                          ' S6e: its one seat (rev-L1-1)
                For Each c In kids
                    Dim d = TryCast(c, NiNode)
                    If d Is Nothing Then Continue For
                    For Each gc In DirectChildren(p.Nif, d)
                        If SseLoaderLaw.GetAsBSGeometry(gc, p.Nif) Then
                            If EngineSkinLaw.HasSkin(p.Nif, DirectCast(gc, INiShape)) Then binders.Add(DirectCast(gc, INiShape))
                        Else
                            pieza.Unlinked.Add(gc)                                                         ' 0x14021D504..561
                        End If
                    Next
                Next
                hangs = Not SseFadeLastChildSkinned(p.Nif, kids)                                          ' S6d-0; S6d-1 binds, hangs nothing
            Else
                For Each c In kids
                    If Not SseLoaderLaw.GetAsBSGeometry(c, p.Nif) Then
                        pieza.Unlinked.Add(c)                                                              ' 0x14021D504..55B
                    ElseIf EngineSkinLaw.HasSkin(p.Nif, DirectCast(c, INiShape)) Then
                        binders.Add(DirectCast(c, INiShape))                                               ' S6c
                    End If
                Next
                hangs = binders.Count = 0                                                                  ' S6b
            End If
            ' Skyrim SE physics (decision 2): the bones its XML names.
            Dim avisoXml As String = Nothing
            Dim xmlNota = "not read (Fallout 4, or no binding shape)"
            If isSse AndAlso binders.Count > 0 Then
                Dim h = SmpPhysicsXml.HuesosDeFisica(p.Nif, dataRoot)
                Dim x = h.Xml
                xmlNota = $"{x.Estado}, path '{x.Ruta}'"
                Dim ignore = False
#If DEBUG Then
                ' ParityGate moved-bones directed mutants: the physics bones moved by the law like any other; the seat reading the XML as
                ' ResolverXmlDeFisica does, falling back to the Outfit Studio sidecar next to the NIF (a convention the engine does not read).
                ignore = Fo4GBufferConstants.GateMutantOn("s6f-smp-ignored")
                If x.Estado <> SmpPhysicsXml.EstadoXmlDeclarado.Leido AndAlso Fo4GBufferConstants.GateMutantOn("s6f-smp-sidecar") Then
                    Dim src = TryCast(p.Rep, NifRenderableShape)?.SourcePath
                    Dim side = If(String.IsNullOrEmpty(src), Nothing, IO.Path.ChangeExtension(src, ".xml"))
                    If side IsNot Nothing AndAlso IO.File.Exists(side) AndAlso SmpPhysicsXml.EsXmlValido(IO.File.ReadAllText(side)) Then
                        x = New SmpPhysicsXml.XmlDeclarado(SmpPhysicsXml.EstadoXmlDeclarado.Leido, side, IO.File.ReadAllText(side))
                        Dim parseoLado As Boolean
                        Dim nombresLado = SmpPhysicsXml.NombresDeHueso(x.Contenido, parseoLado)
                        h = New SmpPhysicsXml.HuesosDeclarados(x, nombresLado, parseoLado)
                    End If
                End If
#End If
                If Not ignore Then
                    Select Case x.Estado
                        Case SmpPhysicsXml.EstadoXmlDeclarado.Leido
                            If h.Parseo Then pieza.Physics = h.Nombres Else avisoXml = PhysicsXmlNotReadNotice(x.Ruta)
                            xmlNota &= If(h.Parseo, $", {h.Nombres.Count} bone name(s)", ", not parsed")
                        Case SmpPhysicsXml.EstadoXmlDeclarado.DeclaradoNoLeido
                            avisoXml = PhysicsXmlNotReadNotice(x.Ruta)
                    End Select
#If DEBUG Then
                    ' ParityGate moved-bones directed mutants: a XML not read -> every bone with the file's world (the physics rule); every bone
                    ' of a NIF with a physics XML with the file's world.
                    If avisoXml IsNot Nothing AndAlso Fo4GBufferConstants.GateMutantOn("s6f-smp-unread-file") Then pieza.PhysicsAll = True
                    If pieza.Physics IsNot Nothing AndAlso Fo4GBufferConstants.GateMutantOn("s6f-smp-all") Then pieza.PhysicsAll = True
#End If
                End If
            End If
            ' The binding walk: each shape, each bone of its skin in the array's order.
            Dim avisoBiped As String = Nothing
            Dim porForma As New Dictionary(Of INiShape, Dictionary(Of NiNode, MovedBone))(ReferenceEqualityComparer.Instance)
            For Each g In binders
                Dim mapa As New Dictionary(Of NiNode, MovedBone)(ReferenceEqualityComparer.Instance)
                porForma(g) = mapa
                For Each b In SkinBonesOf(p.Nif, g)
                    Dim nombre = If(b.Name?.String, "")
                    If skel.SkeletonDictionary.ContainsKey(nombre) Then Continue For                     ' bound to the skeleton's node
                    Dim hallado = FindLive(vivos, nombre)
                    Dim sinBusqueda = False
#If DEBUG Then
                    ' ParityGate moved-bones directed mutants: the moved subtrees not searched / the earlier pieces not searched / the whole
                    ' models not searched.
                    If hallado.HasValue AndAlso Fo4GBufferConstants.GateMutantOn("s6f-no-subtree") AndAlso hallado.Value.Root.Piece Is pieza Then sinBusqueda = True
                    If hallado.HasValue AndAlso Fo4GBufferConstants.GateMutantOn("s6f-per-piece") AndAlso hallado.Value.Root.Piece IsNot pieza Then sinBusqueda = True
                    If hallado.HasValue AndAlso Fo4GBufferConstants.GateMutantOn("s6f-no-whole") AndAlso hallado.Value.Root.Whole Then sinBusqueda = True
#End If
                    If hallado.HasValue AndAlso Not sinBusqueda Then
                        mapa(b) = If(EsFisica(pieza, nombre), FisicaComoArchivo(), PlaceOf(hallado.Value.Root, hallado.Value.Node))
                        Continue For
                    End If
                    ' Not found: the clone's own node moves under [biped+8] with its local and its subtree; its anchor is [biped+8]'s bone
                    ' (pre-S7 paso 8, AnclaDelBiped). Without [biped+8] (rev8-01): Fallout 4 does not hang it - not in the live tree, the
                    ' world its constructor gave it; Skyrim SE crashes - the identity frame, with the notice
                    Dim ancla = AnclaDelBiped(skel)
                    Dim comoAntes = False
#If DEBUG Then
                    ' ParityGate moved-bones [s6f-no-biped] directed mutant: without [biped+8], hung at the identity frame and no notice (paso 8 r1)
                    comoAntes = Fo4GBufferConstants.GateMutantOn("s6f-no-biped-as-before")
#End If
                    If ancla Is Nothing AndAlso Not isSse AndAlso Not comoAntes Then
                        mapa(b) = NiNotHungWorld()
                        Continue For
                    End If
                    If ancla Is Nothing AndAlso Not comoAntes Then avisoBiped = BipedRootMissingNotice(skel, isSse, "a skin bone")
                    pieza.Unlinked.Add(b)
                    Dim r As New LiveRoot With {.Node = b, .Piece = pieza, .AnchorName = ancla, .Key = Integer.MaxValue, .Depth = 0, .Seq = seq}
                    seq += 1
                    InsertLive(vivos, r)
                    mapa(b) = If(EsFisica(pieza, nombre), FisicaComoArchivo(), PlaceOf(r, b))
                Next
            Next
            ' The pieces' shapes: the binders' result (and the physics XML notice).
            For Each s In p.Shapes
                Dim mapa As Dictionary(Of NiNode, MovedBone) = Nothing
                If s.NifShape IsNot Nothing AndAlso porForma.TryGetValue(s.NifShape, mapa) Then result(s) = New ShapeMovedBones(mapa, avisoXml, avisoBiped)
            Next
            Dim nota = GateMovedBonesNote
            If nota IsNot Nothing Then NoteMovedPiece(nota, p.Rep, p.Nif, skel, isSse, xmlNota, binders, porForma)
            ' A whole model: its root hangs at its Prn node or at [biped+8], with what is left of its clone.
            If hangs Then
                Dim destino As String = Nothing
                Dim wm As WholeMountResult? = Nothing
                For Each s In p.Shapes
                    Dim m = TryCast(s, IRuntimeSkinOverride)?.WholeMountResult
                    If m.HasValue Then wm = m : Exit For
                Next
                If wm.HasValue AndAlso wm.Value.Destination = WholeMountDestination.NotMounted Then Continue For
                If wm.HasValue AndAlso wm.Value.Destination = WholeMountDestination.Node Then destino = wm.Value.Target
                ' rev-L1-1 of the S5 closing: the origin of a whole model's chain has ONE seat, BipedAttachFateOf (WholeOrigin: S6e only for
                ' S6d - a BSFadeNode root WITH a skinned tree; S6a, no geometry skin, is MountedRoot whatever its root's class)
                pieza.Origin = WholeOrigin(p.Fate)
#If DEBUG Then
                ' ParityGate moved-bones [s6f-whole-origin]'s directed mutant: the second decision of S6e by "the root is a fade node" (before rev-L1-1)
                If Fo4GBufferConstants.GateMutantOn("s6f-fade-origin-redecided") AndAlso pieza.Origin = NifChainOrigin.MountedRoot AndAlso isSse AndAlso
                   NifSceneVisibility.SseAsFadeNode(root) Then pieza.Origin = NifChainOrigin.MountedFadeRoot
#End If
                Dim key = Integer.MaxValue, depth = 0
                If destino IsNot Nothing Then
                    Dim pre As Dictionary(Of String, (Last As Integer, Depth As Integer)) = Nothing
                    If Not preorden.TryGetValue(skel, pre) Then pre = SkeletonPreorder(skel) : preorden(skel) = pre
                    Dim e As (Last As Integer, Depth As Integer)
                    If pre.TryGetValue(destino, e) Then key = e.Last : depth = e.Depth
                End If
                ' pre-S7 paso 8: hung at [biped+8] (no Prn node), its anchor is [biped+8]'s bone (AnclaDelBiped), still after the whole skeleton
                ' in the preorder (Key). Without [biped+8] both games crash (rev8-01): the identity frame, and the notice on the model's shapes
                Dim sinAvisoEntero = False
#If DEBUG Then
                sinAvisoEntero = Fo4GBufferConstants.GateMutantOn("s6f-no-biped-as-before")
#End If
                If destino Is Nothing AndAlso AnclaDelBiped(skel) Is Nothing AndAlso Not sinAvisoEntero Then
                    Dim avisoEntero = BipedRootMissingNotice(skel, isSse, "a whole model")
                    For Each s In p.Shapes
                        Dim previo As ShapeMovedBones = Nothing
                        result.TryGetValue(s, previo)
                        result(s) = New ShapeMovedBones(If(previo?.Bones, New Dictionary(Of NiNode, MovedBone)(ReferenceEqualityComparer.Instance)),
                                                        previo?.PhysicsXmlNotice, avisoEntero)
                    Next
                End If
                InsertLive(vivos, New LiveRoot With {.Node = root, .Piece = pieza, .AnchorName = If(destino, AnclaDelBiped(skel)), .Key = key, .Depth = depth,
                                                     .Seq = seq, .Whole = True})
                seq += 1
            End If
        Next
        PlaceArtObjects(shapes, result)
        Return result
    End Function

    ''' <summary>The shapes of an actor's art objects (ArtObjectLaw), which the biped does not walk: each bone of the shape's palette - a skin's own, or the node a shape without one is drawn from -, its
    ''' skin root and its geometry, from the nearest hung node above it in its NIF (IRuntimeSkinOverride.ArtObjectHang), under the actor's bone that node hangs from. A bone that is the actor's itself
    ''' (the shape is the hung node) has none above: the skeleton's, by its name.</summary>
    Private Sub PlaceArtObjects(shapes As IReadOnlyList(Of IRenderableShape), result As Dictionary(Of IRenderableShape, ShapeMovedBones))
        For Each s In shapes
            Dim hang = TryCast(s, IRuntimeSkinOverride)?.ArtObjectHang
            If hang Is Nothing Then Continue For
            Dim piece As New LivePiece With {.Nif = s.NifContent, .Origin = NifChainOrigin.ArtObject}
            Dim place = Function(o As NiAVObject) As MovedBone
                            Dim cur = o
                            While cur IsNot Nothing
                                For Each h In hang
                                    If h.Node Is cur Then Return PlaceOf(New LiveRoot With {.Node = cur, .Piece = piece, .AnchorName = h.Anchor}, o)
                                Next
                                cur = Padre(piece.Nif, cur)
                            End While
                            Return Nothing
                        End Function
            Dim skinned = EngineSkinLaw.HasSkin(s.NifContent, s.NifShape)
            Dim bones As New Dictionary(Of NiNode, MovedBone)(ReferenceEqualityComparer.Instance)
            For Each b In s.ShapeBones.Append(If(skinned, SkinningHelper.FileSkinRootOf(s), Nothing))
                If b Is Nothing OrElse bones.ContainsKey(b) Then Continue For
                Dim mb = place(b)
                If mb IsNot Nothing Then bones(b) = mb
            Next
            result(s) = New ShapeMovedBones(bones, Nothing, ownBones:=bones.Count > 0, geometry:=If(skinned, place(TryCast(s.NifShape, NiAVObject)), Nothing))
        Next
    End Sub

    ''' <summary>The bones of <paramref name="g"/>'s skin instance in the array's order (NiSkinInstance / BSDismemberSkinInstance /
    ''' BSSkin_Instance Bones; a reference that is not a node skipped, as NifRenderableShape's palette).</summary>
    Private Function SkinBonesOf(nif As Nifcontent_Class_Manolo, g As INiShape) As List(Of NiNode)
        Dim r As New List(Of NiNode)
        Dim skin = nif.GetBlock(g.SkinInstanceRef)
        Dim refs As IEnumerable(Of Integer) = Nothing
        Dim a = TryCast(skin, NiSkinInstance)
        If a?.Bones IsNot Nothing Then refs = a.Bones.Indices
        Dim b = TryCast(skin, BSSkin_Instance)
        If b?.Bones IsNot Nothing Then refs = b.Bones.Indices
        If refs Is Nothing Then Return r
        For Each i In refs
            If i < 0 OrElse i >= nif.Blocks.Count Then Continue For
            Dim n = TryCast(nif.Blocks(i), NiNode)
            If n IsNot Nothing Then r.Add(n)
        Next
        Return r
    End Function

    ''' <summary>The live tree's first node named <paramref name="name"/> (folding case) in the preorder of the subtrees hung so far.</summary>
    Private Function FindLive(vivos As List(Of LiveRoot), name As String) As (Root As LiveRoot, Node As NiAVObject)?
        For Each r In vivos
            Dim n = FindInSubtree(r.Piece, r.Node, name)
            If n IsNot Nothing Then Return (r, n)
        Next
        Return Nothing
    End Function

    ''' <summary>Preorder of <paramref name="o"/>'s live subtree (the children still linked to it, in their array's order).</summary>
    Private Function FindInSubtree(p As LivePiece, o As NiAVObject, name As String) As NiAVObject
        If String.Equals(o.Name?.String, name, StringComparison.OrdinalIgnoreCase) Then Return o
        Dim n = TryCast(o, NiNode)
        If n Is Nothing Then Return Nothing
        For Each c In DirectChildren(p.Nif, n)
            If p.Unlinked.Contains(c) Then Continue For
            Dim f = FindInSubtree(p, c, name)
            If f IsNot Nothing Then Return f
        Next
        Return Nothing
    End Function

    ''' <summary>Adds <paramref name="r"/> in the preorder of [biped+8] (LiveRoot): by Key, the deeper first, then attach order.</summary>
    Private Sub InsertLive(vivos As List(Of LiveRoot), r As LiveRoot)
        Dim i = vivos.Count
        While i > 0 AndAlso (vivos(i - 1).Key > r.Key OrElse (vivos(i - 1).Key = r.Key AndAlso vivos(i - 1).Depth < r.Depth))
            i -= 1
        End While
        vivos.Insert(i, r)
    End Sub

    ''' <summary>The world of <paramref name="node"/> in the live subtree of <paramref name="r"/>: the anchor x the drawn locals from the hung
    ''' node down (NodeRestLayer.DrawnLocal from the piece's origin); a physics bone on the way restarts it at its file world (decision 2).</summary>
    Private Function PlaceOf(r As LiveRoot, node As NiAVObject) As MovedBone
        Dim camino As New List(Of NiAVObject)
        Dim cur = node
        While cur IsNot Nothing
            camino.Add(cur)
            If cur Is r.Node Then Exit While
            cur = Padre(r.Piece.Nif, cur)                                                        ' pre-S7 paso 9 (rv-36 A): the engine's chain
        End While
        camino.Reverse()
        Dim rep As New NodeRestLayer.ChainReport()
        Dim anchor = r.AnchorName
        Dim glob As Transform_Class = Nothing
        Dim sse = NifSceneVisibility.TracedEngine(r.Piece.Nif)
        Dim pasos As New List(Of (Nodo As NiAVObject, Local As Transform_Class))
        For Each n In camino
            Dim nombre = If(n.Name?.String, "")
            If EsFisica(r.Piece, nombre) AndAlso TypeOf n Is NiNode Then
                glob = Transform_Class.GetGlobalTransform(DirectCast(n, NiNode), r.Piece.Nif)
                anchor = Nothing
                pasos.Clear()
                Continue For
            End If
            Dim driven = False
            Dim hole As String = Nothing
            Dim onPath As String = Nothing
            Dim origin = r.Piece.Origin
#If DEBUG Then
            ' ParityGate moved-bones directed mutant: the moved bone without its own controllers' rest (the file's local).
            If Fo4GBufferConstants.GateMutantOn("s6f-ctrl-file") Then origin = NifChainOrigin.File
#End If
            Dim cambio = False
            Dim local = NodeRestLayer.DrawnLocal(n, r.Piece.Nif, origin, driven, hole, onPath, cambio)
#If DEBUG Then
            If Fo4GBufferConstants.GateMutantOn("s6f-ctrl-file") AndAlso local IsNot Nothing Then
                local = If(TypeOf n Is INiShape, New Transform_Class(DirectCast(n, INiShape)), New Transform_Class(DirectCast(n, NiNode)))
                driven = False
                cambio = False
            End If
#End If
            If local Is Nothing Then local = New Transform_Class()
            NodeRestLayer.NoteDriven(rep, n, cambio)
            If hole IsNot Nothing Then rep.Holes.Add(hole)
            If onPath IsNot Nothing Then rep.Paths.Add(onPath)
            ' pre-S7 paso 9 (F1-2, propuesta §2.5: «GameAttachLaw ... Compose»): top-down from the hung node, each level by its class's
            ' UpdateWorldData (EngineCompositor.UpdateWorldOf, the operator* of the piece's game)
            glob = EngineCompositor.FromEngine(EngineCompositor.UpdateWorldOf(n, EngineCompositor.ToEngine(local),
                                               If(glob Is Nothing, CType(Nothing, Havok.Physics.NiTransformDelMotor?), EngineCompositor.ToEngine(glob)), sse))
            pasos.Add((n, local))
        Next
#If DEBUG Then
        ' ParityGate moved-bones directed mutant: the file's world back (the law before S6f).
        If Fo4GBufferConstants.GateMutantOn("s6f-file-world") AndAlso TypeOf node Is NiNode Then
            Return New MovedBone(MovedBoneKind.Law, Nothing, Transform_Class.GetGlobalTransform(DirectCast(node, NiNode), r.Piece.Nif), New NodeRestLayer.ChainReport())
        End If
        ' ParityGate moved-bones directed mutant: the chain cut at the first ancestor without looking at the order (the node's own local).
        If Fo4GBufferConstants.GateMutantOn("s6f-order-free") AndAlso camino.Count > 1 Then
            Dim d = False, h As String = Nothing
            Return New MovedBone(MovedBoneKind.Law, r.AnchorName, If(NodeRestLayer.DrawnLocal(node, r.Piece.Nif, r.Piece.Origin, d, h), New Transform_Class()), rep)
        End If
#End If
        Return New MovedBone(MovedBoneKind.Law, anchor, If(glob, New Transform_Class()), rep, pasos, sse)
    End Function

    ''' <summary>A Skyrim SE physics bone (decision 2): its file world, as before S6f.</summary>
    Private Function FisicaComoArchivo() As MovedBone
        Return New MovedBone(MovedBoneKind.PhysicsAsFile, Nothing, Nothing, New NodeRestLayer.ChainReport())
    End Function

    ''' <summary>A bone the piece's physics XML names (decision 2).</summary>
    Private Function EsFisica(p As LivePiece, name As String) As Boolean
#If DEBUG Then
        If p.PhysicsAll Then Return True
#End If
        Return p.Physics IsNot Nothing AndAlso p.Physics.Contains(name)
    End Function

    ''' <summary>The skeleton's preorder by name (its SkeletonStructure, children in order): for each bone, the index of its last descendant
    ''' and its depth - the place a subtree hung at that bone takes (LiveRoot).</summary>
    Private Function SkeletonPreorder(skel As SkeletonInstance) As Dictionary(Of String, (Last As Integer, Depth As Integer))
        Dim r As New Dictionary(Of String, (Last As Integer, Depth As Integer))(StringComparer.OrdinalIgnoreCase)
        Dim idx = 0
        Dim visita As Func(Of HierarchiBone_class, Integer, Integer) = Nothing
        visita = Function(b As HierarchiBone_class, depth As Integer) As Integer
                     idx += 1
                     Dim last = idx
                     For Each c In b.Childrens
                         If c IsNot Nothing Then last = visita(c, depth + 1)
                     Next
                     If b.BoneName IsNot Nothing AndAlso Not r.ContainsKey(b.BoneName) Then r(b.BoneName) = (last, depth)
                     Return last
                 End Function
        For Each root In skel.SkeletonStructure
            If root IsNot Nothing Then visita(root, 0)
        Next
        Return r
    End Function

    ''' <summary>The same transform in bits.</summary>
    Private Function SameBits(a As Transform_Class, b As Transform_Class) As Boolean
        If a Is Nothing OrElse b Is Nothing Then Return a Is b
        Dim s = Function(x As Single, y As Single) BitConverter.SingleToInt32Bits(x) = BitConverter.SingleToInt32Bits(y)
        Dim ra = a.Rotation, rb = b.Rotation
        Return s(ra.M11, rb.M11) AndAlso s(ra.M12, rb.M12) AndAlso s(ra.M13, rb.M13) AndAlso s(ra.M21, rb.M21) AndAlso s(ra.M22, rb.M22) AndAlso
               s(ra.M23, rb.M23) AndAlso s(ra.M31, rb.M31) AndAlso s(ra.M32, rb.M32) AndAlso s(ra.M33, rb.M33) AndAlso
               s(a.Translation.X, b.Translation.X) AndAlso s(a.Translation.Y, b.Translation.Y) AndAlso s(a.Translation.Z, b.Translation.Z) AndAlso
               s(a.Scale, b.Scale)
    End Function

    ''' <summary>S5 F7c: THE ONE TABLE of the load flag 0x10 for the way a host declares the game brings a shape's NIF in (IRenderableShape.GameAttach).
    ''' The shapes the app draws from a load with 0x10 are an art object's (ArtObject). The other loads with it are the actor's skeleton (TESNPC Clone3D, slot 46 = 1,
    ''' 0x1404570BE..E4: the actor's root, the preview's identity root, re.md H6, with no shape of its own) and a placed reference of any form
    ''' but ARMA / TESObject (Clone3D), which no view of the app loads. LoaderFlag10 is the engine's law of the conversion (rule 8),
    ''' reached by the explicit rootLoad of NifSceneVisibility's Friend overloads.</summary>
    Friend Function RootLoadOf(kind As GameAttachKind) As NifSceneVisibility.RootLoad
#If DEBUG Then
        ' ParityGate root-load-law directed mutants: every root converted (the law before S5 F7c); the loose / WM piece with 0x10 (D-S5-11 unapplied).
        If Fo4GBufferConstants.GateMutantOn("root-load-converted-all") Then Return NifSceneVisibility.RootLoad.LoaderFlag10
        If Fo4GBufferConstants.GateMutantOn("root-load-loose-flag10") AndAlso kind = GameAttachKind.Unknown Then Return NifSceneVisibility.RootLoad.LoaderFlag10
#End If
        Select Case kind
            Case GameAttachKind.BipedWorn
                ' The biped's worn ARMA 0x140359BA0: 0x2C, or 0x2E with [model+0x2C] bit 0 (0x14035A20B..22C); a worn ARMO's mods reuse those args
                ' (0x14035A69B -> 0x14035F569 / 0x14035F68C -> 0x140247F90). An actor's piece only: a loose one declared BipedWorn is its file's
                ' (RootLoadOf(shape), D-S5-19).
                Return NifSceneVisibility.RootLoad.AsLoaded
            Case GameAttachKind.HeadPart
                ' The FaceGen head and the head parts: 0x2A (QueuedHead 0x1406E0E50, 0x1406F37F0 0x1406F3804; head parts' args 0x142F26038).
                Return NifSceneVisibility.RootLoad.AsLoaded
            Case GameAttachKind.ConnectPoint
                ' An NPC_'s OMOD chunk: 0x14050B92D..94C (and 0xED, or 0x2D) -> 0x140247F90 -> 0x14024B200 [out+0] -> 0x140434CF5 -> 0x1417B4240;
                ' 0x1404350D0 0x140435111..123 (0x2D) -> 0x1417B43C0; 0x140C74BC0 0x140C74F5F..F83 (0x2D). Only a WEAP's mods set it
                ' (0x14035CF42 -> the weapon's args 0x14035CE00, 0x3D): the app draws no weapon.
                Return NifSceneVisibility.RootLoad.AsLoaded
            Case GameAttachKind.FaceBonesInput
                ' Read only as face input, never hung (0x14035EA12..EB1C, released at 0x14035EB0A): no root in any chain the preview draws.
                Return NifSceneVisibility.RootLoad.AsLoaded
            Case GameAttachKind.ArtObject
                ' The ARTO's Clone3D (0x140456C10): its slot 46 answers 1 (0x140262650), so 0x10 is set (0x1404570BE..E4). Skyrim SE's loader has no such conversion: nothing of its walk reads this.
                Return NifSceneVisibility.RootLoad.LoaderFlag10
            Case GameAttachKind.Unknown
                ' A loose piece in any host (Nif Explorer, Item Sorter, SafeScrap, FabricRender, Wardrobe Manager, a gate's scene): the root
                ' of its file at the top of the walk, neither converted nor nested under an actor (user decision D-S5-19 of 23-nov-2026).
                Return NifSceneVisibility.RootLoad.AsFile
        End Select
        Throw New ArgumentOutOfRangeException(NameOf(kind), kind, "GameAttachKind without its load flag (GameAttachLaw.RootLoadOf)")
    End Function

    ''' <summary>S5 F7c: <paramref name="shape"/>'s RootLoad (RootLoadOf of its declared load, IRenderableShape.GameAttach). S5 F7f
    ''' (user decision D-S5-19 of 23-nov-2026): a loose piece (not IsActorPiece) is its file's (AsFile) whatever its host declares.</summary>
    Friend Function RootLoadOf(shape As IRenderableShape) As NifSceneVisibility.RootLoad
        If shape Is Nothing Then Return NifSceneVisibility.RootLoad.AsFile
        Dim actorPiece = IsActorPiece(shape)
#If DEBUG Then
        ' ParityGate root-load-law directed mutant: a loose piece nested under an actor's root (D-S5-14, which D-S5-19 replaces).
        If Fo4GBufferConstants.GateMutantOn("root-load-loose-nested") Then Return NifSceneVisibility.RootLoad.AsLoaded
        ' ParityGate root-load-law / ordered-group-key directed mutant (RootLoadOf(kind)): every root converted, the loose one too.
        If Fo4GBufferConstants.GateMutantOn("root-load-converted-all") Then Return NifSceneVisibility.RootLoad.LoaderFlag10
#End If
        If Not actorPiece Then Return NifSceneVisibility.RootLoad.AsFile
        Return RootLoadOf(shape.GameAttach)
    End Function

    ''' <summary>Ola SSE S6 3.5b (adenda del paso V, V10; RE-Tooling docs\s6\impl\verif\veredicto_V.md «V10 (b) y (a) - cierre» 1): THE BYTE
    ''' [args+9] SKYRIM SE'S MODEL LOADER LOADS <paramref name="shape"/>'s NIF WITH - the dynamic load the converter reads: the reader
    ''' 0x140FC86E0 passes byte [r13+9] (0x140FC89D7..89DF) to BSShaderResourceManager vfunc +0x60 (0x141582290 -&gt; 0x1410194E0), the walk's
    ''' fifth argument (0x1410195D5) and the converter's dl (0x14101BA87). The one seat EngineLoadedGeometry reads it from. By the load
    ''' (out\c_args9.txt, c_args9_hp.txt, c_args9_otras.txt):
    ''' <list type="bullet">
    ''' <item>the FaceGen head and a head part (HeadPart): 1 - dword +8 = &amp;H01000100 at 0x1403C2F9A / 0x1403C2FE7 (preload QueuedHead
    ''' 0x1401981EE); a head part's static args .data 0x1420B07D0 (00000000 03000000 00 01 01 01, no writer);</item>
    ''' <item>a piece worn on the actor (BipedWorn, 0x140218E50): the host's IRenderableShape.EngineDynamicLoad (SseWornDynamicLoad);</item>
    ''' <item>an art object (ArtObject): 0 - its request is the world's, dword +8 = &amp;H01010001 (0x14025D340: 0x14025D364..36F);</item>
    ''' <item>a loose NIF: the app loads it as the world's (TESBoundObject slot 71 0x140276430, dword +8 = &amp;H01010001 at 0x140276853): 0.</item>
    ''' </list>
    ''' Nothing: a worn piece whose host did not give it, or a path Skyrim SE does not have (ConnectPoint, FaceBonesInput are Fallout 4's).</summary>
    Friend Function SseDynamicLoadOf(shape As IRenderableShape) As Boolean?
        If shape Is Nothing OrElse Not IsActorPiece(shape) Then Return False
        Select Case shape.GameAttach
            Case GameAttachKind.HeadPart : Return True
            Case GameAttachKind.BipedWorn : Return shape.EngineDynamicLoad
            Case GameAttachKind.ArtObject : Return False
            Case Else : Return Nothing
        End Select
    End Function

    ''' <summary>Ola SSE S6 3.5b (adenda V10): the byte [args+9] of a piece the biped puts on the actor - 0x140218E50 (called at 0x1403C5332,
    ''' 0x1403C552D) writes bl OR al (0x1402194C4..4FF; the _0 / _1 at 0x140219768..78E):
    ''' <list type="bullet">
    ''' <item>bl = bit 0 of byte [slot model + 0x23] (0x1402194BE; the model [biped + 0x78 i + 0x20], an ARMA's world model, TESModelTextureSwap
    ''' [arma+0x50] male / [arma+0x88] female). That byte's only writer is TESModel's subrecord reader 0x1401EADE0 on MODD / MOSD
    ''' (0x1401EAE17..E27 -&gt; 0x1401EAEC6..EADC); TESObjectARMA::Load 0x14027C210 never hands it one - MOD2..MOD5 go to 0x1401CDD10 and
    ''' vt+0x28, MO2T..MO5T to 0x1401EAF00, MO2S / MO3S / MO4S / MO5S to 0x1401ECF20, whose branch to 0x1401EADE0 those tags never reach, and
    ''' any other tag is skipped (0x14027CA18) - so the byte keeps the ctor's: TESModel 0x1401EA8E0 writes dword [+0x20] = 0 (0x1401EA971),
    ''' built for the four models by the ARMA ctor 0x14027BB90 through 0x1401ECCE0 (RE-Tooling docs\s6\impl\re\out\g5_arma_load.txt,
    ''' g5_tesmodel_ctor.txt). bl = 0 for every ARMA.</item>
    ''' <item>al = 0x14021CB60: the slot's item [+0x10] is the default object 0x161 "Verlet Cape" (GetDefaultObject 0x140154440 over the
    ''' DOBJ singleton .data 0x14219D180, FormID 0x31 - its ctor 0x14031B830 sets it through 0x1401E6BD0; out\c_defobj.txt,
    ''' re\out\g5_dobj3.txt). DOBJ's Load 0x14031B8B0 reads each DNAM entry (u32 Use, u32 FormID; size / 8 entries), finds the index whose
    ''' key [0x14207BF4C + 0x18 i] is Use (0x174 entries, 0x14031B9A9..9F2), remaps the FormID by the file's masters (0x1401E6D00) and
    ''' writes it (0x14031BA0A); Verlet Cape's key is 0x43564941 (table entry 0x14207E058). The loader applies every version of the record in
    ''' load order over the same form without clearing it (0x1401C1ECC -&gt; 0x1401B67A0 -&gt; Load at 0x1401B67C1; SseFaceTintComposer's QNAM),
    ''' so an entry keeps the last version that names it (re\out\g5_dobj2.txt).</item>
    ''' </list>
    ''' <paramref name="itemFormID"/> = the worn ARMO's load-order FormID (NPC Manager's MeshCandidate.SourceFormID).</summary>
    Public Function SseWornDynamicLoad(pm As PluginManager, itemFormID As UInteger) As Boolean
        If pm Is Nothing Then Throw New ArgumentNullException(NameOf(pm))
        Const ModelByte23Bit0 As Boolean = False                                    ' bl: the ARMA model's ctor byte (above)
        Dim verletCape = SseDefaultObjectFormID(pm, SseVerletCapeUse)
        Return ModelByte23Bit0 OrElse (verletCape.HasValue AndAlso itemFormID <> 0UI AndAlso verletCape.Value = itemFormID)
    End Function

    ''' <summary>The key of Skyrim SE's default object 0x161 "Verlet Cape" (the table 0x14207BF40, entry 0x14207E058: u32 at +0xC).</summary>
    Private Const SseVerletCapeUse As UInteger = &H43564941UI

    ''' <summary>The FormID the DOBJ singleton (FormID 0x31) holds for the key <paramref name="use"/> after the load (SseWornDynamicLoad's DOBJ
    ''' law): the last version in load order whose DNAM names it, remapped by its file's masters; Nothing when no version names it.</summary>
    Private Function SseDefaultObjectFormID(pm As PluginManager, use As UInteger) As UInteger?
        Dim r As UInteger? = Nothing
        For Each v In pm.VersionesEnOrdenDeCarga(&H31UI, Nothing)
            Dim d = v.Record.GetSubrecord("DNAM")
            If Not d.HasValue OrElse d.Value.Data Is Nothing Then Continue For
            Dim bytes = d.Value.Data
            For k = 0 To (bytes.Length \ 8) - 1
                If BitConverter.ToUInt32(bytes, 8 * k) <> use Then Continue For
                r = pm.ResolveFormID(BitConverter.ToUInt32(bytes, 8 * k + 4), v.Lector)
            Next
        Next
        Return r
    End Function

    ''' <summary>S5 F7f (user decision D-S5-19 of 23-nov-2026): the culling of Fallout 4 that walks <paramref name="shape"/> - an actor's piece the actor's
    ''' list (D-S5-16, NifSceneVisibility.Fo4CullPath.ActorList); a loose piece BSCullingProcess over its file's tree (CullingProcess), whose
    ''' cuts of radius 0 are drawn with their notice (RadiusCutsDrawnOf).</summary>
    Friend Function Fo4CullPathOf(shape As IRenderableShape) As NifSceneVisibility.Fo4CullPath
        Return Fo4CullPathOf(actorPiece:=IsActorPiece(shape))
    End Function

    ''' <summary>Rev-L4-4 of the S5 closing: THE ONE SEAT of Fallout 4's culling by the piece's kind - an actor's piece (<paramref name="actorPiece"/>)
    ''' the actor's list, a loose one BSCullingProcess (user decision D-S5-19). Fo4CullPathOf(shape) and the NIF-only
    ''' NifSceneVisibility.Evaluate(nif, shape) (a loose piece) read it.</summary>
    Friend Function Fo4CullPathOf(actorPiece As Boolean) As NifSceneVisibility.Fo4CullPath
#If DEBUG Then
        ' ParityGate fo4-attach-law [culling-independiente] directed mutant: the loose piece in the actor's list (D-S5-16 applied to it).
        If Fo4GBufferConstants.GateMutantOn("d19-loose-actor-list") Then Return NifSceneVisibility.Fo4CullPath.ActorList
#End If
        Return If(actorPiece, NifSceneVisibility.Fo4CullPath.ActorList, NifSceneVisibility.Fo4CullPath.CullingProcess)
    End Function

    ''' <summary>S5 F7f (user decision D-S5-19 of 23-nov-2026, Q5 and the loose piece's culling: "radio 0 / nodo de radio 0 = SE DIBUJA + aviso"): a loose
    ''' piece's culling (C-NAN, pto 14, both games) is evaluated for its notice only - the shape is drawn, with the piece view's text.</summary>
    Friend Function RadiusCutsDrawnOf(shape As IRenderableShape) As Boolean
        Return RadiusCutsDrawnOf(actorPiece:=IsActorPiece(shape))
    End Function

    ''' <summary>Rev-L4-4 of the S5 closing: THE ONE SEAT of D-S5-19 Q5 by the piece's kind - a loose piece (<paramref name="actorPiece"/> False)
    ''' draws its radius-0 cuts with their notice, an actor's piece does not. RadiusCutsDrawnOf(shape) and the NIF-only
    ''' NifSceneVisibility.Evaluate(nif, shape) (a loose piece) read it.</summary>
    Friend Function RadiusCutsDrawnOf(actorPiece As Boolean) As Boolean
#If DEBUG Then
        ' ParityGate fo4-attach-law [culling-independiente] / scene-visibility [loose] directed mutant: the loose piece's radius-0 cuts cut (the law before D-S5-19).
        If Fo4GBufferConstants.GateMutantOn("d19-loose-cut") Then Return False
#End If
        Return Not actorPiece
    End Function

End Module

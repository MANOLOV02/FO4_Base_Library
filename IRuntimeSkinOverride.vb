Imports NiflySharp.Blocks

''' <summary>
''' Capability interface implemented by shapes that support runtime synthetic skin injection.
'''
''' Use case: shapes that are NOT skinned in their NIF (no NiSkinInstance block, no per-vertex
''' bone data) but need to render anchored to a bone at runtime. Example: LightPlane in a
''' Protectron HeadProtectron.nif that mounts via BSConnectPoint — without synthetic skin it
''' renders at world origin instead of attached to the chunk anchor.
'''
''' Contract:
'''   - When ApplySyntheticAnchorSkin has been called, the shape behaves as skinned to the
'''     supplied anchor bone with weight 1.0 on every vertex. The bind transform is the
'''     shape's chunk-local NIFtree position (i.e. what GetGlobalTransform(backing, nif)
'''     returns for the unmodified shape).
'''   - IsSkinned, ShapeBones, ShapeBoneTransforms (on IRenderableShape) reflect the
'''     synthetic state once set.
'''   - HasSyntheticSkin is the discriminator for V2 reskin and other paths that need to
'''     treat synthetic-skinned shapes specially (typically: skip their custom processing).
'''
''' This interface is OPT-IN. Implementers that don't support runtime override don't need to
''' implement it. Callers must TryCast(shape, IRuntimeSkinOverride) before invoking.
''' </summary>
Public Interface IRuntimeSkinOverride

    ''' <summary>True once ApplySyntheticAnchorSkin has been called on this shape.</summary>
    ReadOnly Property HasSyntheticSkin As Boolean

    ''' <summary>
    ''' Inject runtime synthetic skin tying the entire shape to a single anchor bone.
    '''
    ''' anchorBone: in-memory NiNode whose .Name.String matches a bone in the actor's
    '''             SkeletonInstance.SkeletonDictionary. Does NOT need to exist in the NIF
    '''             blocks list — only the name is used for dictionary lookup at skin time.
    '''
    ''' bindTransform: shape-to-bone bind matrix. Typically the chunk-local NIFtree global
    '''                transform of the shape's backing NiNode (what
    '''                Transform_Class.GetGlobalTransform(backing, shape.NifContent) returns).
    '''                When composed with the anchor's posed world it produces:
    '''                  vertex_world = vertex_local × bindTransform × anchor.posedWorld
    ''' </summary>
    Sub ApplySyntheticAnchorSkin(anchorBone As NiNode, bindTransform As Transform_Class)

    ''' <summary>S5 F2 P2 (L2): the host's whole mount of this shape (GameAttachLaw.MountWhole - where the biped hung its whole model:
    ''' under its Prn's node, under the actor's frame, or not at all); Nothing until the host mounted it. Read by
    ''' GameAttachLaw.BipedAttachFateOf (a model not put on) and ChainOriginOf (the anchor of a mounted one).</summary>
    ReadOnly Property WholeMountResult As GameAttachLaw.WholeMountResult?

    ''' <summary>S5 F2 P2: keeps the host's whole mount (GameAttachLaw.MountWhole, its one writer).</summary>
    Sub RecordWholeMount(result As GameAttachLaw.WholeMountResult)

    ''' <summary>For a shape of an art object (ArtObjectLaw): each hung node of its NIF with the actor's bone it hangs from, as the host found them in the actor's tree
    ''' (GameAttachLaw.HangArtObject, its one writer); Nothing for any other shape. Read by the seat of the bones the skeleton does not have (GameAttachLaw.MovedBoneWorlds).</summary>
    ReadOnly Property ArtObjectHang As IReadOnlyList(Of (Node As NiAVObject, Anchor As String))

    ''' <summary>Keeps it.</summary>
    Sub RecordArtObjectHang(hang As IReadOnlyList(Of (Node As NiAVObject, Anchor As String)))

    ''' <summary>pre-S7 paso 4: the OMOD and the cause of an Object Template piece the actor's tree does not hang (the game does not draw
    ''' it); Nothing when hung or not a piece. Read by GameAttachLaw.AttachNoticeOf.</summary>
    ReadOnly Property ConnectPointNotHung As String

    ''' <summary>pre-S7 paso 4: keeps it (GameAttachLaw.RecordConnectPointNotHung, its one writer).</summary>
    Sub RecordConnectPointNotHung(pieceAndCause As String)

    ''' <summary>pre-S7 paso 11 (F1-H4 unidad 9, propuesta_pre_s7.md §2.10.5): the skin's per-bone scale array, what Fallout 4 keeps in
    ''' <c>[skin+0x50]</c> (the setter <c>0x1416D8570</c>) and its palette <c>0x14182E190</c> reads - one entry per bone of
    ''' <see cref="IRenderableShape.ShapeBones"/>, in that order (<see cref="BoneScaleArray.Construir"/>). Nothing = the skin has no array
    ''' (the palette then uses the bone's world scale only, as before). Written by NPC Manager when it builds the actor (the weight pass
    ''' <c>0x140651E20</c>, through <see cref="BipedScaleTargets"/>); Wardrobe Manager, Nif Explorer and the tools never write it.</summary>
    ReadOnly Property EscalaPorHueso As BoneScaleArray.EntradaDeEscala()

    ''' <summary>pre-S7 paso 11: keeps the array (NPC Manager's actor build, its one writer); Nothing clears it.</summary>
    Sub PonerEscalaPorHueso(arreglo As BoneScaleArray.EntradaDeEscala())

End Interface

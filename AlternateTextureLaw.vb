Option Strict On
Option Explicit On

Imports FO4_Base_Library.Canon.CanonInterpretacion
Imports NiflySharp
Imports NiflySharp.Blocks

''' <summary>Skyrim SE's ALTERNATE TEXTURES of a record's model (ARMA MO2S / MO3S, ARMO MO2S / MO4S; the first person's MO4S / MO5S of the ARMA are not read: the app draws
''' no first person): which geometry each entry names and which texture set it puts on it. Traced in SkyrimSE.exe (C:\RE-Tooling\docs\pre_s7_s7\propuesta_lista_19dic.md, 1):
''' <list type="bullet">
''' <item>the reader <c>0x1401ECDC0</c>: an entry without a name or with texture set 0 is dropped (<c>0x1401ECEB6..ED4</c>); index -1 does nothing
''' (<c>0x1401ED8E2</c>); a repeated index, the last one wins (<c>0x1401ED57A..597</c>); a texture set that does not exist, the entry is erased
''' (<c>0x1401ED1D8..20A</c>);</item>
''' <item>the walk <c>0x1401EE0E0</c>: from the model's root, depth first in the order of the children, null children skipped; EVERY geometry counts one (particles and
''' classes the app does not draw too, the root itself if it is one), the nodes do not. The tree is the engine's (NifLinkLaw), not the file's order of blocks;</item>
''' <item>an index past the last geometry does nothing (<c>0x1401EE361..36B</c>);</item>
''' <item>the texture set NullTextureSet (form 0x28) hides the geometry (<c>0x14032DC60</c>, <c>0x1401EE1D7..DC</c>);</item>
''' <item>else, on a BSLightingShaderProperty only, it replaces the WHOLE set of the material (ClearTextures, then the set's eight paths: <c>0x1401EE24E..2B4</c>): an empty
''' path of the set leaves its slot empty.</item>
''' </list>
''' The lists NAM2 / NAM3 (skin swap lists, chosen by weight, <c>0x14027CE5A..CF07</c>) are inert: the 129 installed ones have one element and the engine asks for more than one.
''' Gate: NpcModelMaterialGate <c>--alternate-textures</c>. Debug mutants: alt-tex-block-order, alt-tex-keep-empty.</summary>
Public Module AlternateTextureLaw

    ''' <summary>NullTextureSet of Skyrim.esm.</summary>
    Public Const NullTextureSet As UInteger = &H28UI

    ''' <summary>One entry the engine keeps: the geometry's index and the texture set's form.</summary>
    Public Structure Entry
        Public Index As Integer
        Public TextureSetFormID As UInteger
    End Structure

    ''' <summary>The entries the engine keeps of a record's list, in its order (the reader's rules above, but the texture sets that do not exist: the caller resolves them).</summary>
    Public Function Read(list As IEnumerable(Of Canon.IBloque_AlternateTextures)) As List(Of Entry)
        Dim r As New List(Of Entry)
        If list Is Nothing Then Return r
        For Each b In list
            If String.IsNullOrEmpty(b.AlternateTexture3DName) OrElse b.AlternateTextureNewTexture = 0UI OrElse b.AlternateTexture3DIndex < 0 Then Continue For
            Dim index = b.AlternateTexture3DIndex
            r.RemoveAll(Function(e) e.Index = index)
            r.Add(New Entry With {.Index = index, .TextureSetFormID = b.AlternateTextureNewTexture})
        Next
        Return r
    End Function

    ''' <summary>The geometries of <paramref name="nif"/> in the order the engine counts them (the walk above); the position is the index of an entry.</summary>
    Public Function GeometriesInOrder(nif As NifFile) As List(Of NiAVObject)
        Dim r As New List(Of NiAVObject)
        If nif Is Nothing OrElse nif.Blocks Is Nothing OrElse nif.Blocks.Count = 0 Then Return r
#If DEBUG Then
        ' the gate's directed mutant: the order of the blocks (NifFile.GetShapes), which the installed files do not tell apart
        If Fo4GBufferConstants.GateMutantOn("alt-tex-block-order") Then Return nif.Blocks.OfType(Of NiAVObject)().Where(Function(o) TypeOf o Is INiShape).ToList()
#End If
        Dim tree = NifLinkLaw.Arbol(nif)
        Dim pending As New Stack(Of NiObject)
        pending.Push(TryCast(nif.Blocks(0), NiObject))
        While pending.Count > 0
            Dim o = pending.Pop()
            If TypeOf o Is NiNode Then
                Dim children = NifLinkLaw.EngineChildren(nif, tree, DirectCast(o, INiObject))
                For i = children.Count - 1 To 0 Step -1 : pending.Push(children(i)) : Next
            ElseIf TypeOf o Is INiShape AndAlso Not SseLoaderLaw.RemovedByLoader(o, nif) Then                ' the engine's AsGeometry (vfunc +0x38): every geometry class; one
                r.Add(DirectCast(o, NiAVObject))                                                        ' the loader took out of its node is not in the tree
            End If
        End While
        Return r
    End Function

    ''' <summary>The content of an ARMA's two lists as one text (the editors' preview keys: a list that changes asks for the preview again); "" in Fallout 4.</summary>
    Public Function Signature(arma As Canon.IArma) As String
        Dim sse = TryCast(arma, Canon.ArmaSSE)
        If sse Is Nothing Then Return ""
        Dim texto = Function(list As IEnumerable(Of Canon.IBloque_AlternateTextures)) String.Join(",", Read(list).Select(Function(e) $"{e.Index}={e.TextureSetFormID:X8}"))
        Return texto(sse.AlternateTextures) & "/" & texto(sse.AlternateTextures2)
    End Function

    ''' <summary>The eight slots of the material's texture set as a TXST fills them (SkyrimSE.exe <c>0x14032D880</c>): 0 TX00, 1 TX01, 2 TX03, 3 TX04, 4 TX05, 5 TX02, 6 TX06,
    ''' 7 TX07; an absent path is empty.</summary>
    Public Function TextureSetPaths(txst As Canon.ITxst) As String()
        Return {0, 1, 3, 4, 5, 2, 6, 7}.Select(Function(k) If(txst?.Ranura(k), "")).ToArray()
    End Function

End Module

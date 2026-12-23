Imports NiflySharp
Imports NiflySharp.Blocks

' =====================================================================================================================================
' SkeeNodeTransformLaw - pre-S7 paso 8 (user decision of 9-dic, «Sí, como RaceMenu»; re\prenda_huesos\re_prenda_huesos.md C, G (a)): WHICH
' NODES A RACEMENU PRESET'S NODE TRANSFORM REACHES. skee64 (NiOverride), Script extenders, Racemenu y Looksmenu\SKSE64Plugins\skee64:
'  - NiTransformInterface.cpp:644-651: for each node of the preset, its base is looked up in the race's skeleton file
'    (transformCache.GetBaseTransform(skeleton, node, true)) and, if not there, in each additional skeleton (relative = false); without a
'    base the node is not touched (:653);
'  - GetBaseTransform (:845-916): the skeleton FILE ("meshes\" + the path when relative, :858-862), every named object reachable from its
'    root objects (VisitObjects, :885-899); a missing file or name gives no base;
'  - the race's file: GetRootModelPath (:919-945), race->models[isFemale] of the actor's sex (no fallback to the other sex);
'  - the additional skeletons (:589-600): an "EXTN" NiStringsExtraData with a count divisible by 3 on any object of the actor's 3D; the
'    third of each triple is the skeleton's path.
' The app's view applies a preset's node transform to any name its skeleton dictionary has (the rig's pass B adds the hkx's bones): this
' is the filter. Skyrim SE only (LooksMenu has no node transforms: f4ee's _TRANSFORMS is not compiled, re_prenda_huesos.md C).
' What the app walks less than skee (rev8-02), written with its count: skee's VisitObjects covers the whole actor's 3D, the FaceGen head and
' its head parts included (ObjetosDelActor walks the skeleton and the worn models), and GetBaseTransform every root object of the file
' (NombresDelArchivo, the first). Census (scripts\paso8\censo_skee8.py -> out\paso8\censo_skee8.txt, the installed load order, loose + BSA):
' 28.969 NIF (3.736 FaceGen heads, 67 skeletons), 0 with an "EXTN" NiStringsExtraData (control: 372 NiStringsExtraData of any name); the 55
' race skeleton files (ANAM of both sexes), 0 with more than one root object.
' =====================================================================================================================================
Public Module SkeeNodeTransformLaw

    Private ReadOnly _nombres As New System.Collections.Concurrent.ConcurrentDictionary(Of String, HashSet(Of String))(StringComparer.OrdinalIgnoreCase)

    ''' <summary>Drops the memo of skeleton files' names (a load order change can resolve the same path to other bytes; NPC Manager's
    ''' InvalidateParseCaches, with the other path-keyed caches). skee keeps its own cache for the session (NodeTransformCache.m_data).</summary>
    Public Sub OlvidarEsqueletos()
        _nombres.Clear()
    End Sub

    ''' <summary>GetBaseTransform's names of the skeleton file <paramref name="ruta"/> (as skee opens it: the caller gives the full path):
    ''' every named object reachable from the file's root (VisitObjects; an object without a name or with an empty one is skipped,
    ''' :891-895). Empty when <paramref name="cargar"/> gives no bytes (skee: «Failed to acquire skeleton», no base, :867-870).</summary>
    Public Function NombresDelArchivo(ruta As String, cargar As Func(Of String, Byte())) As HashSet(Of String)
        If String.IsNullOrEmpty(ruta) Then Return New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Return _nombres.GetOrAdd(ruta, Function(r)
                                           ' skee's names compare with _stricmp (SKEEFixedString, StringTable.h:23-33)
                                           Dim s As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                                           Dim b = cargar(r)
                                           If b Is Nothing OrElse b.Length = 0 Then Return s
                                           Dim nif As New Nifcontent_Class_Manolo()
                                           nif.Load_Manolo(b)
                                           Dim raiz = TryCast(nif.GetRootNode(), NiAVObject)
                                           If raiz IsNot Nothing Then
                                               Using NifStaticState.Ambito(nif)                                     ' pre-S7 paso 9: one Link for the walk (rv-37)
                                                   Visitar(nif, raiz, s, New HashSet(Of NiAVObject)(ReferenceEqualityComparer.Instance))
                                               End Using
                                           End If
                                           Return s
                                       End Function)
    End Function

    Private Sub Visitar(nif As Nifcontent_Class_Manolo, o As NiAVObject, s As HashSet(Of String), vistos As HashSet(Of NiAVObject))
        If o Is Nothing OrElse Not vistos.Add(o) Then Return
        Dim n = o.Name?.String
        If Not String.IsNullOrEmpty(n) Then s.Add(n)
        Dim nodo = TryCast(o, NiNode)
        If nodo Is Nothing Then Return
        ' pre-S7 paso 9 (rv-36 table C): skee walks the loaded skeleton - the children the engine holds (NifLinkLaw)
        For Each c In NifLinkLaw.EngineChildren(nif, NifLinkLaw.Arbol(nif), nodo)
            Visitar(nif, TryCast(c, NiAVObject), s, vistos)
        Next
    End Sub

    ''' <summary>The additional skeletons of the actor's 3D (:589-600): for each object, its "EXTN" NiStringsExtraData when the count is a
    ''' multiple of 3, the third string of each triple. <paramref name="objetos"/> = the objects of the actor's 3D, with their NIF.</summary>
    Public Function EsqueletosExtn(objetos As IEnumerable(Of (Nif As Nifcontent_Class_Manolo, Objeto As NiAVObject))) As List(Of String)
        Dim r As New List(Of String)
        For Each x In objetos
            If x.Objeto?.ExtraDataList Is Nothing Then Continue For
            For Each ref In x.Objeto.ExtraDataList.References
                If ref.Index < 0 OrElse ref.Index >= x.Nif.Blocks.Count Then Continue For
                Dim e = TryCast(x.Nif.Blocks(ref.Index), NiStringsExtraData)
                If e Is Nothing OrElse Not String.Equals(e.Name?.String, "EXTN", StringComparison.OrdinalIgnoreCase) Then Continue For
                Dim d = e.Data
                If d Is Nothing OrElse d.Count Mod 3 <> 0 Then Continue For
                For i = 0 To d.Count - 1 Step 3
                    r.Add(If(d(i + 2)?.Content, ""))
                Next
            Next
        Next
        Return r
    End Function

    ''' <summary>The objects of the actor's 3D that EsqueletosExtn visits (skee's VisitObjects over the actor's root, :589): every object of
    ''' the skeleton file <paramref name="esqueleto"/> and, of each worn model in <paramref name="puestos"/>, its root and the root's
    ''' geometries - the attach unlinks the root's other children (Skyrim SE 0x14021D504..55B, SseLoaderLaw.GetAsBSGeometry).</summary>
    Public Function ObjetosDelActor(esqueleto As Nifcontent_Class_Manolo, puestos As IEnumerable(Of Nifcontent_Class_Manolo)) As List(Of (Nif As Nifcontent_Class_Manolo, Objeto As NiAVObject))
        Dim r As New List(Of (Nif As Nifcontent_Class_Manolo, Objeto As NiAVObject))
        If esqueleto IsNot Nothing Then
            For Each o In esqueleto.Blocks.OfType(Of NiAVObject)()
                r.Add((esqueleto, o))
            Next
        End If
        If puestos Is Nothing Then Return r
        For Each nif In puestos.Where(Function(x) x IsNot Nothing).Distinct()
            Dim raiz = TryCast(nif.GetRootNode(), NiNode)
            If raiz Is Nothing Then Continue For
            r.Add((nif, raiz))
            ' pre-S7 paso 9 (rv-36 table C): the root's children the engine holds (NifLinkLaw)
            For Each c In NifLinkLaw.EngineChildren(nif, NifLinkLaw.Arbol(nif), raiz)
                If SseLoaderLaw.GetAsBSGeometry(c, nif) Then r.Add((nif, DirectCast(c, NiAVObject)))
            Next
        Next
        Return r
    End Function

    ''' <summary>Does skee find a base for <paramref name="nodo"/> (:644-651): in the race's skeleton file for the actor's sex
    ''' (<paramref name="rutaDeLaRaza"/>, the race's skeletal model as the record writes it; "meshes\" in front) or in an additional
    ''' skeleton (<paramref name="extn"/>, the paths as written). Debug mutant skee-sin-base: every node (the app before paso 8).</summary>
    Public Function TieneBase(nodo As String, rutaDeLaRaza As String, extn As IEnumerable(Of String), cargar As Func(Of String, Byte())) As Boolean
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("skee-sin-base") Then Return True
#End If
        If String.IsNullOrEmpty(nodo) Then Return False
        If Not String.IsNullOrEmpty(rutaDeLaRaza) AndAlso NombresDelArchivo("meshes\" & rutaDeLaRaza, cargar).Contains(nodo) Then Return True
        If extn IsNot Nothing Then
            For Each p In extn
                If NombresDelArchivo(p, cargar).Contains(nodo) Then Return True
            Next
        End If
        Return False
    End Function

End Module

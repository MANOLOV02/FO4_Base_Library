Option Strict On
Option Explicit On

Imports NiflySharp
Imports NiflySharp.Blocks
Imports FO4_Base_Library.Havok.Physics

''' <summary>pre-S7 T1 F1-H0 (propuesta_pre_s7.md §2.10.1; analisis_huesos.md §8.3): THE ACTOR'S TREE as Fallout 4 builds it when it hangs the
''' pieces of an Object Template by their connect points - ONE law for every piece hung by its point (GameAttachKind.ConnectPoint). Transcribed
''' from the analysis' console (analisis_huesos\trabajo\medir6\Robot3.cs: Instancia, PartirPunto, CalzaPunto :155-182, ArmarJuego :193-290),
''' with every step on its FO4 address and the branches the console wrote without one traced in this step (pre_s7_s7\avance.md, «Paso 4»).
''' <para>The input is the actor's 3D root (the skeleton.nif of the race's ANAM; the BPTD's SkeletonRef is not in that tree, FO4
''' 0x14186F860) and the pieces in the engine's list order (F1-H2, ObjectTemplateResolver), each with its NIF and its Attach Point Index:
''' the NPC's list hung from the actor's root (FO4 0x14050B96C) and then, in the same load (0x14050BA43 -&gt; 0x140528740 -&gt; 0x1405289A0 -&gt;
''' 0x140510180 -&gt; 0x1405101B6 -&gt; 0x140659330 -&gt; BipedAnim 0x140359BA0), one pass per worn ARMA of an ARMO with pieces, slot by slot,
''' hung from the 3D the biped left for that ARMA (pre-S7 paso 4, C:\RE-Tooling\docs\pre_s7_s7\re\paso4\re_armo_colgado.md: the same chain
''' 0x14035F550 -&gt; 0x140247F90, only its search root differs). The output, per object of the tree: its name after the instance rename, its parent, its rest local (the file's, the point's or the identity),
''' its flags (bits 16-19 = No Anim Sync), its source (0 = the skeleton, k = piece k) and, for a
''' geometry with a skin, the objects its skin uses now. <see cref="Arbol.NodoQueLiga"/> answers the object that binds a name
''' (FO4 0x1413994A0 -&gt; 0x1416C6510): the one the animation moves, the skin uses and the app's bone of that name stands for.</para>
''' <para>THE SKELETON OF AN NPC_ IS FLATTENED before anything hangs (<see cref="ArbolAplanado"/>): most of its bones are entries of the
''' BSFlattenedBoneTree's array, not nodes, and the search by name asks the tree's hash before going down its children. So a bone of the
''' skeleton always wins over the copy of that bone a hung piece brought (the synths' G2Skin_* pieces bring them). Until 18-dec-2026 the
''' law searched the plain preorder of the whole skeleton: with Head1 hung from HEAD, «Chest_skin» was Head1's copy and the actor's chest went
''' to the head (C:\RE-Tooling\docs\pre_s7_s7\re\synth_roto\re_synth_roto.md).</para>
''' <para>Pure: nothing of the NIFs is written; the objects are followed by index, never by name (a tree can hold several objects with one name:
''' three «P-ModHands» roots on Automatron's Mr. Handy). The worlds compose with <see cref="EngineCompositor"/> (F1-1). No cache: the plan of an
''' NPC builds it once, as the mount loop does.</para>
''' Gate: ParityGate <c>cp-tree-law</c> ([cpt-exe] against the exe's own code, [cpt-hueso-quieto], [cpt-ensamblados]); mutants (Debug)
''' <c>cpt-preorden-simple</c>, <c>cpt-last-wins-bind</c>.</summary>
Public NotInheritable Class ConnectPointTreeLaw

    Private Sub New()
    End Sub

    ''' <summary>One piece of the list: its NIF (the file's names; the law renames its clone, never the NIF) and its Attach Point Index (the
    ''' include's byte +8, FO4 0x140251D90).</summary>
    Public NotInheritable Class Pieza
        Public ReadOnly Nif As Nifcontent_Class_Manolo
        Public ReadOnly Indice As Byte
        Public Sub New(nif As Nifcontent_Class_Manolo, indice As Byte)
            Me.Nif = nif : Me.Indice = indice
        End Sub
    End Class

    ''' <summary>Who wrote an object's rest local: the file, the hang of a Skinned piece's root (identity, FO4 0x14186E442..4C6) or the point
    ''' (FO4 0x14186E3C0..438 on each direct child of a Skinned piece's root, 0x14186E4CD..4FB on the root of a piece without Skinned).</summary>
    Public Enum LeyDeLaLocal
        Archivo
        RaizEnIdentidad
        Punto
        ''' <summary>pre-S7 paso 4: the 3D the biped leaves for a worn ARMA - its clone with the local the identity (FO4 0x14035A3EC..441), or
        ''' the new NiNode of AttachSkinnedObject (0x1416BE500; NiAVObject's ctor 0x1416C91F0 initialises the local).</summary>
        Biped
    End Enum

    ''' <summary>One NiAVObject of the actor's tree (a clone of a block of the skeleton.nif or of a piece).</summary>
    Public NotInheritable Class Nodo
        ''' <summary>The name after the instance rename (and, for a hung piece's root, the point's name, FO4 0x14186E318).</summary>
        Public Nombre As String
        ''' <summary>The block of the NIF this object is the clone of.</summary>
        Public ReadOnly Bloque As NiAVObject
        ''' <summary>0 = the skeleton.nif; k = piece k of the list (1-based).</summary>
        Public ReadOnly Fuente As Integer
        ''' <summary>A NiNode (vfunc +0x20, AsNode, is not null): only nodes have children and can be the parent of a point.</summary>
        Public ReadOnly EsNodo As Boolean
        ''' <summary>A BSFadeNode (vfunc +0x30): FO4 0x141871420 / 0x14186E260..29D stop on the first one going up. The actor's root is one
        ''' (Armar: the skeleton loaded with the flag 0x10 is converted).</summary>
        Public EsFade As Boolean
        ''' <summary>The NiAVObject flags [+0x108]: the file's low 24 bits as the load copies them (FO4 0x1416C81E0, 0x1416C823D; bits 16-18 No
        ''' Anim Sync X/Y/Z, bit 19 No Anim Sync S), and bit 14 of the actor's root, which the build sets (<see cref="Bit14"/>).</summary>
        Public Banderas As UInteger
        ''' <summary>Index of the parent in <see cref="Arbol.Nodos"/>, −1 none.</summary>
        Public Padre As Integer = -1
        ''' <summary>The children array as the engine keeps it (FO4 NiNode +0x128, size +0x132): −1 is a null slot (NiTArray RemoveAt leaves it,
        ''' FO4 0x1416C02F0), the preorder skips it.</summary>
        Public ReadOnly Hijos As New List(Of Integer)
        Public Local As Transform_Class
        Public Ley As LeyDeLaLocal = LeyDeLaLocal.Archivo
        ''' <summary>For a geometry with a skin: the objects its skin uses (indices, −1 a null bone), after the merge rebound them
        ''' (FO4 0x14186FBA0; a flattened bone by its own object); Nothing otherwise.</summary>
        Public HuesosDeLaSkin As Integer()
        ''' <summary>The BSConnectPoint::Parents of the NIF whose root this object is (the file's names), Nothing for any other object.</summary>
        Friend Puntos As List(Of BSConnectPointReader.ConnectPointInfo)

        Friend Sub New(bloque As NiAVObject, fuente As Integer)
            Me.New(bloque, fuente, bloque.Flags_ui)
            Local = New Transform_Class With {.Rotation = bloque.Rotation, .Translation = bloque.Translation, .Scale = bloque.Scale}
        End Sub

        ''' <summary>An object the engine builds itself (no block of a NIF): <paramref name="bloque"/> gives its class,
        ''' <paramref name="banderas"/> the flags its constructor leaves; its local is the identity.</summary>
        Friend Sub New(bloque As NiAVObject, fuente As Integer, banderas As UInteger)
            Me.Bloque = bloque : Me.Fuente = fuente
            Nombre = If(bloque.Name?.String, "")
            EsNodo = TypeOf bloque Is NiNode
            EsFade = TypeOf bloque Is BSFadeNode
            Me.Banderas = banderas
            Local = New Transform_Class()
        End Sub
    End Class

    ''' <summary>One bone of the flattened tree: an entry of 0xA0 bytes of its array ([tree+0x148], count [tree+0x140]).</summary>
    Public NotInheritable Class HuesoAplanado
        ''' <summary>Its object in <see cref="Arbol.Nodos"/>: the skeleton's clone it was made from (its local is the entry's [+0x00..+0x3F]), and
        ''' its real node [+0x88] when <see cref="Real"/>.</summary>
        Public ReadOnly Nodo As Integer
        ''' <summary>[+0x90]; empty once the bone was taken out (<see cref="Arbol.QuitarCamaras"/>).</summary>
        Public Nombre As String
        ''' <summary>[+0x80]: the index of its parent in the array, −1 the tree.</summary>
        Public Padre As Integer
        ''' <summary>[+0x88] is not null: kept real by the flattening, or unflattened since.</summary>
        Public Real As Boolean
        ''' <summary>[+0x98]: its node hangs from nobody until the tree's next update (<see cref="Arbol.RecolgarSueltos"/>).</summary>
        Public Suelto As Boolean

        Friend Sub New(nodo As Integer, nombre As String, padre As Integer)
            Me.Nodo = nodo : Me.Nombre = nombre : Me.Padre = padre
        End Sub
    End Class

    ''' <summary>The NPC's BSFlattenedBoneTree (RTTI 0x1434485B0; re_flattened.md, re_synth_roto.md): FO4 0x1416C5C30 makes it of the
    ''' descendants of the BPTD's Root part when the 3D of an NPC_ is built (0x140458A70: 0x1404595FF..62B, before REFR::Load3D's BSBoneMap,
    ''' 0x14050B29B -&gt; 0x1406589D0 -&gt; ... -&gt; 0x14045962B). No NIF can carry one (it is not in the block factory 0x1416DE720).</summary>
    Public NotInheritable Class ArbolAplanado
        ''' <summary>The object of the tree itself: it takes the Root part's node's place, name and local (the same index in
        ''' <see cref="Arbol.Nodos"/>).</summary>
        Public ReadOnly Nodo As Integer
        ''' <summary>The bones, in the preorder of the skeleton under Root.</summary>
        Public ReadOnly Huesos As New List(Of HuesoAplanado)
        ''' <summary>The hash name -&gt; index ([tree+0x158..0x178]); the names are pooled BSFixedStrings, equal without case.</summary>
        Friend ReadOnly Indice As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
        ''' <summary>The bone each object of <see cref="Arbol.Nodos"/> is, for the ones in the array.</summary>
        Friend ReadOnly PorNodo As New Dictionary(Of Integer, HuesoAplanado)

        Friend Sub New(nodo As Integer)
            Me.Nodo = nodo
        End Sub
    End Class

    ''' <summary>The actor's tree: every object of the skeleton.nif and of the clone of each piece (a piece that hangs from nowhere stays as
    ''' its own root, out of the actor). <see cref="Nodo.Padre"/> and <see cref="Nodo.Hijos"/> are the REAL tree's links; the flattened bones are
    ''' in <see cref="Aplanado"/>. Whoever needs the actor whole reads <see cref="ObjetosDelActor"/> and <see cref="PadreEnElActor"/>.</summary>
    Public NotInheritable Class Arbol
        Public ReadOnly Nodos As New List(Of Nodo)
        ''' <summary>The actor's 3D root (the skeleton.nif's root).</summary>
        Public Raiz As Integer
        ''' <summary>The root of each piece's clone, by list position (0-based).</summary>
        Public ReadOnly RaizDePieza As New List(Of Integer)
        ''' <summary>Where each piece hung (the point, its host and P), for the logs and the gates; "" = not hung.</summary>
        Public ReadOnly Colgado As New List(Of String)
        ''' <summary>The node a Skinned piece's geometries went to (R, FO4 0x141871420) when the merge left the piece's root empty and took it out
        ''' (0x141871737..89); −1 otherwise.</summary>
        Public ReadOnly DestinoDeLaFusion As New List(Of Integer)
        ''' <summary>The point each piece hung by (its host's BSConnectPoint::Parents entry, the file's names), Nothing when it did not hang by
        ''' a point.</summary>
        Public ReadOnly PuntoDePieza As New List(Of BSConnectPointReader.ConnectPointInfo)
        ''' <summary>P, the node each piece's root hung from (FO4 0x14186E170), -1 when it did not hang by a point.</summary>
        Public ReadOnly PadreDePieza As New List(Of Integer)
        ''' <summary>The pieces whose P lies inside their own subtree: the engine's AttachChild has no guard (SetParent, FO4 0x1416C9080, only
        ''' detaches from the former parent), so the game would close a cycle in its tree. The law does not hang them and says so here; the
        ''' caller shows it. Empty in the installed corpus (1.043 trees of the analysis' corrida 2).</summary>
        Public ReadOnly Ciclos As New List(Of String)
        ''' <summary>The clone of each source, in the order they were cloned: block -&gt; index in <see cref="Nodos"/> (0 = the skeleton.nif;
        ''' then the NPC's pieces 1..n; then, per worn ARMA, its model and its pieces). <see cref="Nodo.Fuente"/> is this index.</summary>
        Public ReadOnly PorBloque As New List(Of Dictionary(Of NiAVObject, Integer))
        ''' <summary>The source (index of <see cref="PorBloque"/>) of each piece's clone, by list position over all the passes.</summary>
        Public ReadOnly FuenteDePieza As New List(Of Integer)
        ''' <summary>The pass each piece belongs to: 0 = the NPC's list, p = the p-th worn ARMA's (<see cref="Pasadas"/>(p - 1)).</summary>
        Public ReadOnly PasadaDePieza As New List(Of Integer)
        ''' <summary>Why a piece did not hang in its pass (the notice's words, English: the UI's), Nothing when one of its tries hung it.</summary>
        Public ReadOnly Causa As New List(Of String)
        ''' <summary>pre-S7 paso 4: each worn ARMA's pass, in the biped's slot order: its label, the search root the biped left (-1 none) and
        ''' why it hangs no piece (Nothing when it has a root).</summary>
        Public ReadOnly Pasadas As New List(Of (Etiqueta As String, Raiz As Integer, Causa As String))
        ''' <summary>[biped+8]: the actor's node named by the Root part of the race's body part data (FO4 0x1403586F2..760 -&gt;
        ''' 0x140377A10), -1 when there is none or it is not a node; read only when an ARMA's pass is built.</summary>
        Public RaizDelBiped As Integer = -1
        ''' <summary>The actor's BSBoneMap (the extra data «BOM» of its 3D root, re_bonemap.md 2): name -&gt; object, built ONCE by REFR::Load3D
        ''' (0x14050B414..433 -&gt; 0x1417EE5E0 -&gt; 0x1417EE780) over the tree as it is before the NPC's pieces (0x14050B96C) and the biped:
        ''' every object that is not a geometry (vt+0x40 = 0, 0x1417EE7AC..B2), in preorder (0x1417EE82E..879), each insert overwriting the
        ''' key (0x1416E3697 -&gt; 0x1416E3790..94): THE LAST of the preorder with a name keeps it. Not rebuilt after the hang (0x1417EE530 /
        ''' 0x1417EE750 / 0x1417EE2A0 have no caller); Actor::Load3D takes Camera, Camera Control and CamTargetParent out of it afterwards
        ''' (<see cref="QuitarCamaras"/>). The names are pooled BSFixedStrings, equal without case. The bones the flattened bone tree took out
        ''' of the real tree are not in it (<see cref="Aplanado"/>, re_flattened.md 4-5): the snapshot runs after the flattening.</summary>
        Public ReadOnly Mapa As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)

        ''' <summary>The NPC's BSFlattenedBoneTree (<see cref="ArbolAplanado"/>), Nothing when nothing was flattened.</summary>
        Public Aplanado As ArbolAplanado

        ''' <summary>How many bones the flattened tree holds without a real node of their own.</summary>
        Public ReadOnly Property HuesosAplanados As Integer
            Get
                Return If(Aplanado Is Nothing, 0, Aplanado.Huesos.Where(Function(h) Not h.Real AndAlso h.Nombre <> "").Count())
            End Get
        End Property

        ''' <summary>Object <paramref name="i"/> is a bone of the flattened tree with no real node.</summary>
        Public Function EstaAplanado(i As Integer) As Boolean
            Dim h As HuesoAplanado = Nothing
            Return Aplanado IsNot Nothing AndAlso Aplanado.PorNodo.TryGetValue(i, h) AndAlso Not h.Real
        End Function

        ''' <summary>FO4 0x1416C5C30 over <paramref name="root"/>: only when the setting bUseFlattenedBoneTree:Debug ([0x142F4C530], 1 in the
        ''' exe's .data, read only at 0x1416C5C43..4D) is set and the node is exactly a NiNode (RTTI 0x143448568, 0x1416C5C67..74); its
        ''' descendants walked in preorder by 0x1416C7EB0 (0x1416C7F02..801E): a child that is exactly a NiNode enters the bone array
        ''' (0x1416C7F1C..22) and is kept as a real node when it has a controller ([+0x18], 0x1416C7F28), a collision object ([+0x100],
        ''' 0x1416C7F2F) or extra data (the list at [+0x20] with a non-zero count, 0x1416C7F39..61); a kept child, and a child that is not
        ''' exactly a NiNode, keep their parent and all its ancestors in the array real (0x1416C8023..63: +0x11 on the parent, +0x12 up the
        ''' chain). When every bone stays real (or there is none) there is no tree (0x1416C5E76..7F). Else Root's children pass to the tree in
        ''' their order, without their null slots (0x1416C6120..47, AttachChild(child, 1)); from the last bone to the first, its name -&gt; index
        ''' goes into the hash (0x1416C6341..60; the insert overwrites, 0x14139CFD7 -&gt; 0x14139D0CE..D1: the FIRST bone with a name keeps
        ''' it) and the bone leaves its parent's array unless it stays real (0x1416C6365..84); and the tree takes Root's place under Root's
        ''' parent (0x1416C63EA DetachChild, 0x1416C63FC AttachChild(tree, 1): the first null slot), with Root's name and local
        ''' (0x1416C607F -&gt; 0x1416C80A0).</summary>
        Friend Sub Aplanar(root As Integer)
            If Not UsarArbolAplanado OrElse root < 0 OrElse root = Raiz OrElse Nodos(root).Bloque.GetType() IsNot GetType(NiNode) Then Return
            Dim t As New ArbolAplanado(root)
            Dim recorrer As Action(Of Integer, Integer) = Nothing
            recorrer = Sub(nodo As Integer, padre As Integer)
                           For Each h In Nodos(nodo).Hijos
                               If h < 0 Then Continue For
                               Dim seQueda = True
                               If Nodos(h).Bloque.GetType() Is GetType(NiNode) Then
                                   Dim e As New HuesoAplanado(h, Nodos(h).Nombre, padre) With {.Real = TieneAlgoQueConservar(Nodos(h).Bloque)}
                                   t.Huesos.Add(e)
                                   t.PorNodo(h) = e
                                   recorrer(h, t.Huesos.Count - 1)
                                   seQueda = TieneAlgoQueConservar(Nodos(h).Bloque)
                               End If
                               Dim x = If(seQueda, padre, -1)
                               While x >= 0
                                   t.Huesos(x).Real = True
                                   x = t.Huesos(x).Padre
                               End While
                           Next
                       End Sub
            recorrer(root, -1)
            If t.Huesos.All(Function(e) e.Real) Then Return                        ' 0x1416C5E7C..7F
            Aplanado = t
            Dim hijos = Nodos(root).Hijos.Where(Function(h) h >= 0).ToList()
            Nodos(root).Hijos.Clear() : Nodos(root).Hijos.AddRange(hijos)
            For i = t.Huesos.Count - 1 To 0 Step -1
                Dim e = t.Huesos(i)
#If DEBUG Then
                ' ParityGate cp-tree-law's directed mutant: the hash keeps the LAST (dies in [cpt-bonemap])
                If Fo4GBufferConstants.GateMutantOn("cpt-flat-last") AndAlso t.Indice.ContainsKey(e.Nombre) Then
                    If Not e.Real Then Soltar(e.Nodo)
                    Continue For
                End If
#End If
                If e.Nombre <> "" Then t.Indice(e.Nombre) = i
                If Not e.Real Then Soltar(e.Nodo)
            Next
            Dim p = Nodos(root).Padre
            If p >= 0 Then Soltar(root) : Colgar(root, p)
        End Sub

        ''' <summary>0x1416C7F28..61: a controller ([+0x18]), a collision object ([+0x100]) or extra data ([+0x20] with a count).</summary>
        Private Shared Function TieneAlgoQueConservar(b As NiAVObject) As Boolean
            If b.Controller IsNot Nothing AndAlso Not b.Controller.IsEmpty() Then Return True
            If b.CollisionObject IsNot Nothing AndAlso Not b.CollisionObject.IsEmpty() Then Return True
            If b.ExtraDataList IsNot Nothing AndAlso b.ExtraDataList.References.Any(Function(r) r.Index >= 0) Then Return True
            Return False
        End Function

        ''' <summary>FO4 0x1416C69F0: the index of the bone named <paramref name="nombre"/> in the flattened tree's hash, −1 if none.</summary>
        Private Function IndiceDelHueso(nombre As String) As Integer
            Dim i As Integer
            Return If(Aplanado IsNot Nothing AndAlso nombre <> "" AndAlso Aplanado.Indice.TryGetValue(nombre, i), i, -1)
        End Function

        ''' <summary>FO4 0x1416C6AB0(tree, index, &amp;byte): the real node of a bone. An index below 0 is the tree itself (0x1416C6AC4..CB); a bone
        ''' that has its node answers it (0x1416C6ADC..F1). Else its parent first (0x1416C6B13..1A), a new NiNode (0x1416C6B62) and: with the
        ''' byte set, the first new node of the chain is NOT hung - it stays LOOSE (the bone's [+0x98] and the tree's bit 0x32 set,
        ''' 0x1416C6B70..81) and the byte is cleared (0x1416C6B88) -; without it, it is hung from its parent, first free slot
        ''' (0x1416C6B8E..9A). It takes the bone's name and local (0x1416C6BE1..D25) and goes into the BSBoneMap of the tree's parent, when that
        ''' parent carries one, only if the name is missing (0x1416C6D2B..4B -&gt; 0x1417EE500). Its flags are the constructor's: no No Anim Sync
        ''' bit.</summary>
        Private Function Desaplanar(indice As Integer, ByRef suelta As Boolean) As Integer
            If indice < 0 Then Return Aplanado.Nodo
            Dim h = Aplanado.Huesos(indice)
            If h.Real Then Return h.Nodo
            Dim p = Desaplanar(h.Padre, suelta)
            Dim n = Nodos(h.Nodo)
            n.Hijos.Clear() : n.Padre = -1 : n.Banderas = BanderasDelConstructor
            If suelta Then
                h.Suelto = True : suelta = False
            Else
                Colgar(h.Nodo, p)
            End If
            h.Real = True
            If Nodos(Aplanado.Nodo).Padre = Raiz AndAlso Not Mapa.ContainsKey(n.Nombre) Then Mapa(n.Nombre) = h.Nodo
            Return h.Nodo
        End Function

        ''' <summary>FO4 0x1416C75B0: the first thing each update of the flattened tree does (its vt+0x180 / +0x188 / +0x190 / +0x1A8: 0x1416C6EC8,
        ''' 0x1416C6F21, 0x1416C6F78, 0x1416C6FC0): each loose bone, in index order, is hung from its parent's real node (the parent unflattened and
        ''' hung, byte 0), first free slot (0x1416C75F0..631), and is loose no more (0x1416C7638, 0x1416C765F..69). In the actor's load the whole
        ''' tree is updated once, when the biped ends (0x14065958C -&gt; 0x1416C8570 -&gt; vt+0x180): every piece, the NPC's and the worn ARMO's, was
        ''' hung with the bones still loose (the updates between, 0x14035D98D, are of the model just hung, not of the tree).</summary>
        Friend Sub RecolgarSueltos()
            If Aplanado Is Nothing Then Return
            For Each h In Aplanado.Huesos
                If Not h.Suelto Then Continue For
                Dim p = Desaplanar(h.Padre, False)
                Colgar(h.Nodo, p)
                h.Suelto = False
            Next
        End Sub

        ''' <summary>NiAVObject::GetObjectByName from <paramref name="desde"/> (vt+0x170): NiNode's 0x1416BEEB0 - the object itself (0x1416C8730),
        ''' then each child in slot order, the first that answers -; the flattened tree's 0x1416C6FE0: its hash first (0x1416C6FFC), the bone
        ''' unflattened with the byte set (its first new node loose, 0x1416C6FF2, 0x1416C7005..0F), and only without it NiNode's (0x1416C7022).
        ''' It does not see a loose bone's subtree (nobody's child).</summary>
        Private Function PorNombre(desde As Integer, nombre As String, Optional agregados As Dictionary(Of String, Integer) = Nothing) As Integer
            If Aplanado IsNot Nothing AndAlso desde = Aplanado.Nodo Then
                Dim k = IndiceDelHueso(nombre)
                If k >= 0 Then Return If(agregados Is Nothing, Desaplanar(k, True), HuesoSinTocar(k, agregados))
            End If
            If String.Equals(Nodos(desde).Nombre, nombre, StringComparison.OrdinalIgnoreCase) Then Return desde
            For Each h In Nodos(desde).Hijos
                If h < 0 Then Continue For
                Dim x = PorNombre(h, nombre, agregados)
                If x >= 0 Then Return x
            Next
            Return -1
        End Function

        ''' <summary>FO4 0x1417A0F50(nodo, nombre, r8b = 1, r9b = 1), the search of P (0x14186E170 calls it on the host, 0x14186E1C6, and on
        ''' the top of the host's branch, 0x14186E1E7; re_bonemap.md 1, 4): a node that carries the map (the actor's 3D root) answers from it
        ''' when the name is there (0x1417A0F8C..FB2, 0x1417EE980) and looks no further; the flattened tree itself answers from its hash
        ''' (0x1417A0FC6..E7 -&gt; 0x1416C6D70, the byte = r9b: the same unflattening) and any node by GetObjectByName (0x1417A1061,
        ''' <see cref="PorNombre"/>). The merge, the biped and the animation do not use it (0x14186FC1D, 0x14035F900, 0x1413995B4: 0x1416C6510,
        ''' <see cref="Hallar"/>).</summary>
        Public Function BuscarP(nodo As Integer, nombre As String) As Integer
            If nodo < 0 OrElse String.IsNullOrEmpty(nombre) Then Return -1
            Dim m As Integer
            If nodo = Raiz AndAlso Mapa.TryGetValue(nombre, m) Then Return m
            Return PorNombre(nodo, nombre)
        End Function

        ''' <summary>What <see cref="BuscarP"/> answers from the actor's root to each of <paramref name="nombres"/>, asked one after the other, WITHOUT changing the tree: how an art object looks for
        ''' the nodes it hangs from (0x140327F49 -&gt; 0x1417A0F50), once the actor is built. The names a search would have put in the map (<see cref="Desaplanar"/>) answer the next ones; the bone it
        ''' would have left loose is only ever reached by its name, which the flattened tree answers from its hash before its children.</summary>
        Public Function ConsultarP(nombres As IEnumerable(Of String)) As List(Of Integer)
            Dim r As New List(Of Integer), agregados As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
            For Each nombre In nombres
                Dim x As Integer
                If String.IsNullOrEmpty(nombre) Then
                    x = -1
                ElseIf Not Mapa.TryGetValue(nombre, x) AndAlso Not agregados.TryGetValue(nombre, x) Then
                    x = PorNombre(Raiz, nombre, agregados)
                End If
#If DEBUG Then
                ' ParityGate cp-tree-law [cpt-consulta]'s directed mutant: the last source with the name instead of the first
                If Fo4GBufferConstants.GateMutantOn("cpt-consulta-last") AndAlso x >= 0 Then x = Enumerable.Range(0, Nodos.Count).Last(Function(i) String.Equals(Nodos(i).Nombre, nombre, StringComparison.OrdinalIgnoreCase))
#End If
                r.Add(x)
            Next
            Return r
        End Function

        ''' <summary><see cref="Desaplanar"/> without touching the tree: the bone's object, and in <paramref name="agregados"/> the names it would have put in the map, the parents' first.</summary>
        Private Function HuesoSinTocar(indice As Integer, agregados As Dictionary(Of String, Integer)) As Integer
            If indice < 0 Then Return Aplanado.Nodo
            Dim h = Aplanado.Huesos(indice)
            If h.Real Then Return h.Nodo
            HuesoSinTocar(h.Padre, agregados)
            Dim nombre = Nodos(h.Nodo).Nombre
            If Nodos(Aplanado.Nodo).Padre = Raiz AndAlso Not Mapa.ContainsKey(nombre) Then agregados.TryAdd(nombre, h.Nodo)
            Return h.Nodo
        End Function

        ''' <summary>The map's snapshot (see <see cref="Mapa"/>): FO4 0x1417EE780 with the byte 0 over the actor's root, the real tree
        ''' ([+0x128]): a flattened bone without a node is not in it.</summary>
        Friend Sub FotoDelMapa()
            Mapa.Clear()
            For Each i In Preorden(Raiz)
                If TypeOf Nodos(i).Bloque Is INiShape Then Continue For                 ' 0x1417EE7AC..B2: a geometry is skipped
#If DEBUG Then
                ' ParityGate cp-tree-law's directed mutant: the map keeps the FIRST (dies in [cpt-bonemap])
                If Fo4GBufferConstants.GateMutantOn("cpt-bonemap-first") AndAlso Mapa.ContainsKey(Nodos(i).Nombre) Then Continue For
#End If
                Mapa(Nodos(i).Nombre) = i                                             ' 0x1416E3790..94: the last one keeps the name
            Next
        End Sub

        ''' <summary>Actor::Load3D (0x140C58A10, vtable slot 134 of Actor), after REFR::Load3D returns (0x140C58A1D) and for an actor that is
        ''' not the player: Camera, Camera Control and CamTargetParent (the globals 0x1432FFCB0 / 0x1432FFCC0 / 0x1432FFCD0, initialised at
        ''' 0x140C58C80..D20) are each found from the actor's root by 0x1417A0F50 with r8b = r9b = 1 (0x140C58A85, ..AE4, ..B2D), taken out
        ''' of the map (0x1417EE3D0, when the root has its «BOM», 0x1416BD5D0) and out of the tree (<see cref="QuitarDelArbol"/>). Without a
        ''' Camera nothing more is looked for (0x140C58AA2 jumps past the other two, to 0x140C58B56); a missing Camera Control goes on to
        ''' CamTargetParent (0x140C58AEF).</summary>
        Friend Sub QuitarCamaras()
            For Each nombre In {"Camera", "Camera Control", "CamTargetParent"}
                Dim x = BuscarP(Raiz, nombre)
                If x < 0 Then
                    If nombre = "Camera" Then Return
                    Continue For
                End If
                Mapa.Remove(nombre)
                QuitarDelArbol(x)
            Next
        End Sub

        ''' <summary>FO4 0x1416C65F0(root, object): the flattened tree looked for at the root or one level below (0x1416C7110 with depth 1); with
        ''' one, the bone of the object's name leaves it (<see cref="QuitarHueso"/>) and an object its hash does not know is left where it is
        ''' (0x1416C6628..49); without one, the object leaves its parent (0x1416C6644).</summary>
        Private Sub QuitarDelArbol(x As Integer)
            If Aplanado Is Nothing OrElse Not (Aplanado.Nodo = Raiz OrElse Nodos(Aplanado.Nodo).Padre = Raiz) Then Soltar(x) : Return
            Dim k = IndiceDelHueso(Nodos(x).Nombre)
            If k >= 0 Then QuitarHueso(k)
        End Sub

        ''' <summary>FO4 0x1416C6670: the bone and its direct children leave the flattened tree: each one's node, when it has one, leaves its parent
        ''' (0x1416C676A..7B, 0x1416C7BB9..C5), its name leaves the hash (0x1416C6780..686A, 0x1416C7BCA..CB0) and the entry is left empty, with no
        ''' name and no parent (0x1416C686F..C6, 0x1416C7CB5..D0F). Its grandchildren keep their entries (only [+0x84] children are walked,
        ''' 0x1416C68C6..D1).</summary>
        Private Sub QuitarHueso(k As Integer)
            For Each h In Aplanado.Huesos.Where(Function(e) e.Padre = k).Append(Aplanado.Huesos(k)).ToList()
                If h.Real Then Soltar(h.Nodo)
                Dim i As Integer
                If h.Nombre <> "" AndAlso Aplanado.Indice.TryGetValue(h.Nombre, i) Then Aplanado.Indice.Remove(h.Nombre)
                h.Real = False : h.Suelto = False : h.Nombre = "" : h.Padre = -1
            Next
        End Sub

        ''' <summary>Why piece <paramref name="k"/> is not in the actor, Nothing when it is (its clone's root reachable from the actor's root,
        ''' <paramref name="alcanzables"/> = <see cref="Alcanzables"/>; or, when the merge emptied that root and took it out, the node its
        ''' geometries went to): its pass's or its tries' cause, or the object out of the actor it hung from (a piece hung on the clone of a
        ''' piece that did not hang).</summary>
        Public Function NoColgada(k As Integer, alcanzables As HashSet(Of Integer)) As String
            Dim rn = If(DestinoDeLaFusion(k) >= 0, DestinoDeLaFusion(k), RaizDePieza(k))
            If rn >= 0 AndAlso alcanzables.Contains(rn) Then Return Nothing
            If Causa(k) IsNot Nothing Then Return Causa(k)
            If rn < 0 Then Return "its model has no root node"
            Dim p = Nodos(rn).Padre
            Return $"it hangs from '{If(p >= 0, Nodos(p).Nombre, "")}', which is not in the actor"
        End Function

        ''' <summary>The engine's preorder of the REAL tree from <paramref name="desde"/>: the object, then its children in the order of their
        ''' slots, null slots skipped ([node+0x128], count [node+0x132]). What 0x14186F860 walks for the host of a point (0x14186F8B0..F7: only
        ''' nodes, their [+0x128]): neither a flattened bone nor a loose one, with what hangs from it, is there.</summary>
        Public Iterator Function Preorden(desde As Integer) As IEnumerable(Of Integer)
            If desde < 0 Then Return
            Dim pila As New Stack(Of Integer)
            pila.Push(desde)
            While pila.Count > 0
                Dim i = pila.Pop()
                Yield i
                Dim h = Nodos(i).Hijos
                For k = h.Count - 1 To 0 Step -1
                    If h(k) >= 0 Then pila.Push(h(k))
                Next
            End While
        End Function

        ''' <summary>FO4 0x1416C6510 -&gt; 0x1416C7A30 from <paramref name="desde"/>: (the object, its index in the flattened tree when it is a bone
        ''' without a real node, else −1). Preorder: the object's own name (the pooled BSFixedString, [obj+0x10], 0x1416C7A5C; equal without
        ''' case; a geometry too); at the BSFlattenedBoneTree (RTTI 0x1434485B0, 0x1416C7AA2..AC) ITS HASH BEFORE ITS CHILDREN (0x1416C7ABF): a bone
        ''' of the skeleton wins over whatever hangs under it, so over the copy of that bone a hung piece brought -, its real node when it has one
        ''' (0x1416C7AE8..B05), else the tree and the index (0x1416C7B0E..17); then the children (0x1416C7B4A..68). When nothing was found and the
        ''' tree was met with loose bones (its bit 0x32, 0x1416C6583..90), each loose bone's subtree, in index order (0x1416C6592..5D3).</summary>
        Friend Function Hallar(desde As Integer, nombre As String) As (Nodo As Integer, Indice As Integer)
            If desde < 0 OrElse String.IsNullOrEmpty(nombre) Then Return (-1, -1)
#If DEBUG Then
            ' ParityGate cp-tree-law's directed mutant: the law until 18-dec-2026, the plain preorder of the whole skeleton with what hangs from it
            ' (dies in [cpt-exe] and [cpt-hueso-quieto]: the copies of the synths' G2Skin_* pieces)
            If Fo4GBufferConstants.GateMutantOn("cpt-preorden-simple") Then
                For Each i In If(desde = Raiz, ObjetosDelActor(), Preorden(desde))
                    If String.Equals(Nodos(i).Nombre, nombre, StringComparison.OrdinalIgnoreCase) Then Return (i, If(EstaAplanado(i), IndiceDelHueso(nombre), -1))
                Next
                Return (-1, -1)
            End If
#End If
            Dim visto = False
            For Each i In Preorden(desde)
                If String.Equals(Nodos(i).Nombre, nombre, StringComparison.OrdinalIgnoreCase) Then Return (i, -1)
                If Aplanado IsNot Nothing AndAlso i = Aplanado.Nodo Then
                    visto = True
                    Dim k = IndiceDelHueso(nombre)
                    If k >= 0 Then Return (Aplanado.Huesos(k).Nodo, If(Aplanado.Huesos(k).Real, -1, k))
                End If
            Next
            If visto Then
                For Each h In Aplanado.Huesos
                    If Not h.Suelto Then Continue For
                    Dim r = Hallar(h.Nodo, nombre)
                    If r.Nodo >= 0 Then Return r
                Next
            End If
            Return (-1, -1)
        End Function

        ''' <summary>The object <see cref="Hallar"/> finds (a flattened bone by its own object), −1 if none.</summary>
        Public Function Buscar(desde As Integer, nombre As String) As Integer
            Return Hallar(desde, nombre).Nodo
        End Function

        ''' <summary>The node a worn model's Prn names, as 0x14035D4F0 looks for it: 0x1416C6510 from the actor's root (0x14035D7D5) - a real node as
        ''' it is, a flattened bone unflattened with the byte 0, hung at once (0x14035D7E2..FE) - and, when that finds nothing, 0x1417A0F50
        ''' (0x14035D804..18). −1 if none.</summary>
        Friend Function NodoDelPrn(nombre As String) As Integer
            Dim f = Hallar(Raiz, nombre)
            If f.Nodo < 0 Then Return BuscarP(Raiz, nombre)
            Return If(f.Indice < 0, f.Nodo, Desaplanar(f.Indice, False))
        End Function

        ''' <summary>The actor whole: the real tree from <see cref="Raiz"/> and the flattened bones with no real node, each after its parent
        ''' (<see cref="PadreEnElActor"/>). An entry the cameras left empty is not an object, unless a bone still has it as its parent.</summary>
        Public Function ObjetosDelActor() As List(Of Integer)
            Dim r = Preorden(Raiz).ToList()
            If Aplanado IsNot Nothing AndAlso r.Contains(Aplanado.Nodo) Then
                Dim padres = Aplanado.Huesos.Where(Function(h) h.Nombre <> "" AndAlso h.Padre >= 0).Select(Function(h) h.Padre).ToHashSet()
                For k = 0 To Aplanado.Huesos.Count - 1                                                     ' the array is in preorder
                    Dim h = Aplanado.Huesos(k)
                    If Not h.Real AndAlso (h.Nombre <> "" OrElse padres.Contains(k)) Then r.Add(h.Nodo)
                Next
            End If
            Return r
        End Function

        ''' <summary>The parent of object <paramref name="i"/> in the actor: its node's parent ([+0x28]) or, for a flattened bone without a node,
        ''' its entry's parent ([+0x80]; −1 = the tree), whose world the bone's composes with (FO4 0x1416C7298..BB).</summary>
        Public Function PadreEnElActor(i As Integer) As Integer
            Dim h As HuesoAplanado = Nothing
            If Aplanado Is Nothing OrElse Not Aplanado.PorNodo.TryGetValue(i, h) OrElse h.Real Then Return Nodos(i).Padre
            Return If(h.Padre < 0, Aplanado.Nodo, Aplanado.Huesos(h.Padre).Nodo)
        End Function

        ''' <summary>The objects of the actor (<see cref="ObjetosDelActor"/>).</summary>
        Public Function Alcanzables() As HashSet(Of Integer)
            Return New HashSet(Of Integer)(ObjetosDelActor())
        End Function

        ''' <summary>The object that binds <paramref name="nombre"/> in the actor (FO4 0x1413994A0 -&gt; 0x1416C6510 from the actor's root,
        ''' <see cref="Hallar"/>), the one the pose-writer writes, the skin uses and the app's bone of that name stands for. −1 if none.</summary>
        Public Function NodoQueLiga(nombre As String) As Integer
#If DEBUG Then
            ' ParityGate cp-tree-law's directed mutant: the LAST object with the name binds it (dies in [cpt-exe]: ProjectileNode and the
            ' copies of C-ModHands).
            If Fo4GBufferConstants.GateMutantOn("cpt-last-wins-bind") Then
                Dim ultimo = -1
                For Each i In ObjetosDelActor()
                    If String.Equals(Nodos(i).Nombre, nombre, StringComparison.OrdinalIgnoreCase) Then ultimo = i
                Next
                Return ultimo
            End If
#End If
            Return Buscar(Raiz, nombre)
        End Function

        ''' <summary>The rest world of every object of the actor (Nothing for one out of it): top-down from the actor's root, each level by its
        ''' class's UpdateWorldData over the tree's local (<see cref="EngineCompositor.UpdateWorldOf"/>, Fallout 4's operator*); a flattened bone
        ''' without a node by the same operator* over its parent's (0x1416C7230, ParityGate [ec-flat]).</summary>
        Public Function MundosDeReposo() As Transform_Class()
            Dim w(Nodos.Count - 1) As Transform_Class
            Dim motor(Nodos.Count - 1) As NiTransformDelMotor
            For Each i In ObjetosDelActor()
                Dim n = Nodos(i), p = PadreEnElActor(i)
                Dim padre As NiTransformDelMotor? = If(p >= 0 AndAlso i <> Raiz, motor(p), CType(Nothing, NiTransformDelMotor?))
                motor(i) = EngineCompositor.UpdateWorldOf(n.Bloque, EngineCompositor.ToEngine(n.Local), padre, False)   ' Fallout 4 (sse False)
                w(i) = EngineCompositor.FromEngine(motor(i))
            Next
            Return w
        End Function

        ' ----------------------------------------------------------------------------------------------------------------- the engine's arrays
        ''' <summary>NiNode::AttachChild(child, bFirstAvail = 1) (FO4 vfunc +0x1D0 = 0x1416BE690; every caller of the hang passes r8b = 1:
        ''' 0x14186E320, 0x14186EF7C, 0x14186FD2E, 0x141870AC9, 0x141871694): SetParent detaches the child from its former parent (its slot is
        ''' nulled), then the first null slot below the size takes it (0x1416BE6CD..75E), or it goes after the last (0x1416BE705..733).</summary>
        Friend Sub Colgar(hijo As Integer, padre As Integer)
            Soltar(hijo)
            Dim h = Nodos(padre).Hijos
            Dim libre = h.IndexOf(-1)
            If libre >= 0 Then h(libre) = hijo Else h.Add(hijo)
            Nodos(hijo).Padre = padre
        End Sub

        ''' <summary>NiNode::DetachChild (FO4 vfunc +0x1E8 -&gt; +0x1E0 = 0x1416BE8B0): the first slot holding the child is nulled by NiTArray
        ''' RemoveAt (FO4 0x1416C02F0), the size drops by one only when it was the last slot (0x1416C037B..38A).</summary>
        Friend Sub Soltar(hijo As Integer)
            Dim p = Nodos(hijo).Padre
            If p < 0 Then Return
            Dim h = Nodos(p).Hijos
            Dim j = h.IndexOf(hijo)
            If j >= 0 Then
                h(j) = -1
                If j = h.Count - 1 Then h.RemoveAt(j)
            End If
            Nodos(hijo).Padre = -1
        End Sub

        ''' <summary>FO4 0x141871420 / 0x14186E260..29D: from <paramref name="desde"/> up, the first BSFadeNode (vfunc +0x30); without one, the top
        ''' (no parent, [+0x28]: a loose bone of the flattened tree has none).</summary>
        Friend Function RaizFade(desde As Integer) As Integer
            Dim x = desde
            While x >= 0
                If Nodos(x).EsFade OrElse Nodos(x).Padre < 0 Then Return x
                x = Nodos(x).Padre
            End While
            Return -1
        End Function
    End Class

    ' ======================================================================================================================== names
    ''' <summary>FO4 0x14186F170: a name whose LAST '|' (strrchr, 0x14186F1B2) is followed by '0' becomes «prefix|&lt;index&gt;» when the index is
    ''' neither empty nor "0".</summary>
    Friend Shared Function Instancia(nombre As String, indice As String) As String
        If String.IsNullOrEmpty(indice) OrElse indice = "0" OrElse String.IsNullOrEmpty(nombre) Then Return nombre
        Dim p = nombre.LastIndexOf("|"c)
        If p < 0 OrElse p + 1 >= nombre.Length OrElse nombre(p + 1) <> "0"c Then Return nombre
        Return String.Concat(nombre.AsSpan(0, p + 1), indice)
    End Function

    ''' <summary>FO4 0x14186F9D0 / 0x14186ECF0: a point's name split into its BASE (without the first two letters «C-» / «P-», up to ',' or '|')
    ''' and its SUFFIX (what follows the separator).</summary>
    Friend Shared Function PartirPunto(n As String) As (Base As String, Sufijo As String)
        If String.IsNullOrEmpty(n) OrElse n.Length < 2 Then Return ("", "")
        Dim x = n.Substring(2)
        Dim k = x.IndexOfAny({","c, "|"c})
        Return If(k >= 0, (x.Substring(0, k), x.Substring(k + 1)), (x, ""))
    End Function

    ''' <summary>FO4 0x14186F9D0 replaces the CHILD point's suffix by the include's index when the context carries it (a non-empty string:
    ''' 0x140247F90 builds it only when the index byte is not 0, 0x140248305..32A; 0x14186FA68..FAAC). 0x14186ECF0, for each PARENT point: if the
    ''' two suffixes are non-empty and differ (_stricmp, 0x14186ED85..DAB) it is skipped; else the bases are compared byte by byte
    ''' (0x14186EDAD..DD5).</summary>
    Friend Shared Function CalzaPunto(hijo As String, indice As String, padre As String) As Boolean
        Dim h = PartirPunto(hijo)
        Dim sufijoHijo = If(String.IsNullOrEmpty(indice), h.Sufijo, indice)
        Dim p = PartirPunto(padre)
        If p.Sufijo <> "" AndAlso sufijoHijo <> "" AndAlso Not String.Equals(p.Sufijo, sufijoHijo, StringComparison.OrdinalIgnoreCase) Then Return False
        Return String.Equals(h.Base, p.Base, StringComparison.Ordinal)
    End Function

    ''' <summary>The point's transform: FO4 0x14186E2BD..312 (the quaternion at [cp+0x18] through 0x1403C59C0, T [cp+0x28..0x30], S [cp+0x34]
    ''' as the file has it) = <see cref="ConnectPointMount.PointLocalOf"/>. NiflySharp keeps the disk's (w, x, y, z) in (X, Y, Z, W).</summary>
    Public Shared Function LocalDelPunto(cp As BSConnectPointReader.ConnectPointInfo) As Transform_Class
        Return ConnectPointMount.PointLocalOf(cp.Rotation.X, cp.Rotation.Y, cp.Rotation.Z, cp.Rotation.W, cp.Translation, cp.Scale)
    End Function

    ' ======================================================================================================================== the build
    ''' <summary>pre-S7 paso 4: one worn ARMA's pass (re_armo_colgado.md 1.1-1.5, 3): BipedAnim 0x140359BA0, for the slot the ARMO's instance
    ''' went to (the first slot the ARMA and the ARMO both cover, 0x140359A90..B15), loads the ARMA's model (0x14035A29D), clones it with the
    ''' local the identity (0x14035A3BE, 0x14035A3EC..441), puts it on (0x14035DC20) and then hangs the ARMO's list from what it left
    ''' (0x14035A6C2 -&gt; 0x14035F550 -&gt; 0x140247F90, rdx = vt+0x20 of r12).</summary>
    Public NotInheritable Class PasadaDeArmo
        ''' <summary>The biped slot (0..31) the pass runs in: the slots are walked from 0 up (0x140359E1E..E3A).</summary>
        Public ReadOnly Ranura As Integer
        ''' <summary>The ARMA's model as the biped loads it (its third-person model for the actor's sex, 0x14045F270).</summary>
        Public ReadOnly Modelo As Nifcontent_Class_Manolo
        ''' <summary>The name the biped writes on the 3D it leaves (0x14035A554..567, NombreDelBiped).</summary>
        Public ReadOnly Nombre As String
        ''' <summary>The ARMO's list (the item's ExtraData 0x35, 0x14035F64E), in its order.</summary>
        Public ReadOnly Piezas As IReadOnlyList(Of Pieza)
        ''' <summary>For the logs and the notices: which worn model this is.</summary>
        Public ReadOnly Etiqueta As String
        Public Sub New(ranura As Integer, modelo As Nifcontent_Class_Manolo, nombre As String, piezas As IReadOnlyList(Of Pieza), etiqueta As String)
            Me.Ranura = ranura : Me.Modelo = modelo : Me.Nombre = nombre : Me.Piezas = piezas : Me.Etiqueta = etiqueta
        End Sub
    End Class

    ''' <summary>The name BipedAnim writes on a worn ARMA's 3D (FO4 0x14035A37C..3A2: "%s (%08X)[%d]/%s (%08X)", 0x14247B2C0; written at
    ''' 0x14035A554..567): the ARMA's editor ID and FormID ([+0x14]), <paramref name="sexo"/>, the ARMO's editor ID and FormID. Both
    ''' editor IDs are empty: the forms' vfunc +0x1D0 is 0x140262490, which returns the empty string at 0x142924FED. Only the node's name:
    ''' no point names it (re_pa_npc.md C.2).</summary>
    ''' <param name="sexo">0x1406448B0(0x1406539D0(base)) (0x14035A339, 0x14035A369; the format 0x14035A37C..3A2): 0x1406539D0 follows [npc+0x270] to its last link - the NPC a
    ''' runtime copy was made from (0x140651470 copies rdx into rcx and keeps rdx at [rcx+0x270], 0x1406519CA; the constructor leaves 0,
    ''' 0x14064EDB1) -, and 0x1406448B0 gives that form's [+0x70] &amp; 1 (ACBS Female) when it is an NPC_ ([+0x1A] = 0x2D), else -1
    ''' (0x1406448BE): see <see cref="SexoDelNombre"/>.</param>
    Public Shared Function NombreDelBiped(armaFormID As UInteger, sexo As Integer, armoFormID As UInteger) As String
        Return String.Format(Globalization.CultureInfo.InvariantCulture, " ({0:X8})[{1}]/ ({2:X8})", armaFormID, sexo, armoFormID)
    End Function

    ''' <summary>[biped+8]'s name (re_pa_npc.md C.4): the BPTD's load (0x140617720) keeps each part at [bptd + 0x58 + type*8], the type at
    ''' [part+0x115] (&lt; 0x1A, 0x14061792A..933), and destroys and replaces an earlier part of the same type (0x140617938..957);
    ''' 0x140617B40(bptd, 0x12) returns that slot and 0x140377A10 takes its [part+0] = the BPNN (written by 0x14061508E..91). So: the Part
    ''' Node of the LAST part of the record with Part Type 0x12 (Root); Nothing without one. <paramref name="partes"/> = the record's parts
    ''' in order, (Part Type, Part Node).</summary>
    Public Shared Function NodoDeLaParteRaiz(partes As IEnumerable(Of (Tipo As Integer, Nodo As String))) As String
        Dim ultima As String = Nothing
        For Each p In partes
            If p.Tipo = &H12 Then ultima = p.Nodo
        Next
        Return ultima
    End Function

    ''' <summary>The race's body part data (RACE.GNAM -&gt; BPTD), Nothing without one. pre-S7 paso 8: moved from NPC Manager's
    ''' BodyPartSkeletonResolver (its two readers, and ParityGate moved-bones [s6f-anchor], read it here).</summary>
    Public Shared Function BptdDeLaRaza(race As Canon.IRace, pluginManager As PluginManager) As Canon.IBptd
        If race Is Nothing OrElse pluginManager Is Nothing OrElse race.BodyPartData = 0UI Then Return Nothing
        Dim bptdRec = pluginManager.GetRecord(race.BodyPartData)
        If bptdRec Is Nothing OrElse bptdRec.Header.Signature <> "BPTD" Then Return Nothing
        Return Canon.CanonRecords.Bptd(bptdRec, pluginManager)
    End Function

    ''' <summary>pre-S7 paso 4 (moved here from NPC Manager's BodyPartSkeletonResolver in paso 8): the Part Node (BPNN) of the race's body
    ''' part data's Root part - Part Type 0x12 (BPND byte 65, xEdit «Part Type»), the node the biped's constructor keeps as [biped+8] (FO4
    ''' 0x1403586F2..760 -&gt; 0x140377A10 -&gt; 0x140617B40(bptd, 0x12), [part+0]): <see cref="NodoDeLaParteRaiz"/> over the record's parts.
    ''' Nothing without one (measured: 58 of the 59 BPTD of the installed load order have exactly one, DefaultBodyPartData 000029 none, none
    ''' has two). <paramref name="race"/> = the parsed RACE (the caller's cache).</summary>
    Public Shared Function NodoDeLaParteRaizDeLaRaza(race As Canon.IRace, pluginManager As PluginManager) As String
        Dim bptd = BptdDeLaRaza(race, pluginManager)
        If bptd?.BodyParts Is Nothing Then Return Nothing
        Return NodoDeLaParteRaiz(bptd.BodyParts.Where(Function(p) p IsNot Nothing AndAlso p.NodeDataPartTypePresente).
                                 Select(Function(p) (CInt(p.NodeDataPartType), p.BodyPartPartNode)))
    End Function

    ''' <summary>FO4 0x1406448B0 over the last link of [npc+0x270] (re_pa_npc.md C.2): the female bit of an NPC_ (1 / 0), -1 for any other
    ''' form. <paramref name="mujer"/> is that NPC_'s ACBS Female; <paramref name="esNpc"/> whether the last link is an NPC_.</summary>
    Public Shared Function SexoDelNombre(esNpc As Boolean, mujer As Boolean) As Integer
        If Not esNpc Then Return -1
        Return If(mujer, 1, 0)
    End Function

    ''' <summary>The actor's tree with the NPC's list only (no worn ARMA with pieces): <see cref="Armar(Nifcontent_Class_Manolo,
    ''' IReadOnlyList(Of Pieza), IReadOnlyList(Of PasadaDeArmo), String)"/>.</summary>
    Public Shared Function Armar(raizDelActor As Nifcontent_Class_Manolo, piezas As IReadOnlyList(Of Pieza)) As Arbol
        Return Armar(raizDelActor, piezas, Array.Empty(Of PasadaDeArmo)(), Nothing)
    End Function

    ''' <summary>Builds the actor's tree as the 3D load does: the actor's root (the skeleton.nif, loaded with the flag 0x10 - 0x1404570BE..E4 -
    ''' whose NiNode root that load makes a BSFadeNode, 0x1417B3BB8..BD6, NifSceneVisibility.RootKindOf Converted); the NPC's list hung from
    ''' it (0x14050B96C: <see cref="Pasada"/>); then the biped (0x14050BA43 -&gt; ... -&gt; 0x140359BA0), slot by slot from 0 up
    ''' (0x140359E1E..E3A), one <paramref name="pasadasDeArmo"/> each. <paramref name="nodoRaizDelBiped"/> = the Part Node of the Root part
    ''' (type 0x12) of the race's body part data ([biped+8]: 0x1403586F2..760 -&gt; 0x140377A10 -&gt; 0x140617B40(bptd, 0x12), the node of that
    ''' name kept only when it is a NiNode, RTTI 0x143448568); without it BipedAnim does nothing (0x140359BD9..BEC -&gt; 0x140359EF2).
    ''' Before the pieces, REFR::Load3D builds the actor's BSBoneMap (0x14050B433, <see cref="Arbol.Mapa"/>); after the whole load, Actor::Load3D
    ''' takes the cameras out (<see cref="Arbol.QuitarCamaras"/>). The actor's root carries bit 14 (<see cref="Bit14"/>).</summary>
    Public Shared Function Armar(raizDelActor As Nifcontent_Class_Manolo, piezasDelNpc As IReadOnlyList(Of Pieza),
                                 pasadasDeArmo As IReadOnlyList(Of PasadaDeArmo), nodoRaizDelBiped As String) As Arbol
        Return Armar(raizDelActor, piezasDelNpc, pasadasDeArmo, nodoRaizDelBiped, Bit14DeLaRaizDelActor)
    End Function

    ''' <summary>Bit 14 of NiAVObject's flags [+0x108] (re_pa_npc.md C.1): its one writer in the whole .text is 0x14217ED30
    ''' (0x14217ED3E: or [node+0x108], 0x4000; its walk 0x14217F2C0 clears it on nested BSFadeNodes, 0x14217F51F, and skips the top one,
    ''' 0x14217F501..504). REFR::Load3D reads it on the actor's root twice in one load: the NPC's pieces hang only when the root is a
    ''' BSFadeNode with it (0x14050B822..843; else r15 = 0, 0x14050B876, and none hangs, 0x14050B8D2), and the biped's Group attach parent
    ''' (0x14035DD12..2F). No writer nor clearer of it on the root lies between the two by direct call.</summary>
    Public Const Bit14 As UInteger = &H4000UI

    ''' <summary>The flags a NiAVObject's constructor leaves (0x1416C91F0: [+0x108] := 0, 0x1416C9289, then bit 29, 0x1416C92B3): no No Anim Sync
    ''' bit. The biped's new NiNode and the node of an unflattened bone (0x1416C6B62) have them.</summary>
    Private Const BanderasDelConstructor As UInteger = &H20000000UI

    ''' <summary>bUseFlattenedBoneTree:Debug, a SettingT&lt;INISettingCollection&gt; named at 0x142684F80 whose byte [0x142F4C530] is 1 in the
    ''' exe's .data; its one reader is 0x1416C5C43 (re_flattened.md 4). The app takes the exe's default, as every Setting.</summary>
    Public Const UsarArbolAplanado As Boolean = True

    ''' <summary>The actor's root's bit 14 as REFR::Load3D sees it (re_pa_npc.md C.1, «Regla para el código»): the biped sees the bit the NPC's
    ''' gate sees in the same load, and the robots' NPC pieces are drawn in the game, so it is 1 (the parent of a Group is then the actor's
    ''' root). Who sets it before 0x14050B829 is not located (likely a virtual call to BSFadeNode's slots 49 / 53, 0x14217DE70 / 0x14217E0A0).</summary>
    Public Const Bit14DeLaRaizDelActor As Boolean = True

    ''' <summary><see cref="Armar(Nifcontent_Class_Manolo, IReadOnlyList(Of Pieza), IReadOnlyList(Of PasadaDeArmo), String)"/> with the root's
    ''' bit 14 given (ParityGate cp-tree-law builds both values).</summary>
    Friend Shared Function Armar(raizDelActor As Nifcontent_Class_Manolo, piezasDelNpc As IReadOnlyList(Of Pieza),
                                 pasadasDeArmo As IReadOnlyList(Of PasadaDeArmo), nodoRaizDelBiped As String, bit14DeLaRaiz As Boolean) As Arbol
        Dim ar As New Arbol()
        ar.Raiz = Clonar(ar, raizDelActor)
        If ar.Raiz >= 0 Then
            ar.Nodos(ar.Raiz).EsFade = True
            If bit14DeLaRaiz Then ar.Nodos(ar.Raiz).Banderas = ar.Nodos(ar.Raiz).Banderas Or Bit14 Else ar.Nodos(ar.Raiz).Banderas = ar.Nodos(ar.Raiz).Banderas And Not Bit14
            ' the NPC_'s bone tree, before the map (0x140458A70: the Root part's node by 0x140377AC0, 0x140459606..619; 0x14045961E..62B)
            ar.Aplanar(ar.BuscarP(ar.Raiz, nodoRaizDelBiped))
            ar.FotoDelMapa()                                                     ' 0x14050B414..433, before the pieces
        End If
        ' 0x14050B822..843: the NPC's list hangs only on a BSFadeNode root with bit 14
        Dim raizConBit = ar.Raiz >= 0 AndAlso ar.Nodos(ar.Raiz).EsFade AndAlso (ar.Nodos(ar.Raiz).Banderas And Bit14) <> 0UI
        Pasada(ar, piezasDelNpc, If(raizConBit, ar.Raiz, -1), 0, "the actor",
               If(raizConBit, Nothing, "the actor's 3D root is not a BSFadeNode with bit 14, so the game hangs none of the NPC's pieces"))
        If pasadasDeArmo.Count > 0 Then Biped(ar, pasadasDeArmo, nodoRaizDelBiped)
        ar.RecolgarSueltos()                                                     ' 0x14065958C, the update after the biped
        ar.QuitarCamaras()
        ar.RecolgarSueltos()                                                     ' a bone the cameras' search left loose: the next update
        Return ar
    End Function

    ''' <summary>BipedAnim's slots (0x140359BA0), one worn ARMA's pass each (see the four-argument Armar).</summary>
    Private Shared Sub Biped(ar As Arbol, pasadasDeArmo As IReadOnlyList(Of PasadaDeArmo), nodoRaizDelBiped As String)
        ' 0x140377A10 looks the Root part's BPNN up in the actor's 3D with 0x1417A0F50 (re_pa_npc.md C.4): through the map
        Dim rb = ar.BuscarP(ar.Raiz, nodoRaizDelBiped)
        ar.RaizDelBiped = If(rb >= 0 AndAlso ar.Nodos(rb).EsNodo, rb, -1)
        Dim p = 0
        For Each pa In pasadasDeArmo.OrderBy(Function(x) x.Ranura)                 ' a stable order: one ARMA per slot
            p += 1
            Dim r As (Raiz As Integer, Causa As String)
            If ar.RaizDelBiped < 0 Then
                r = (-1, "the actor's skeleton has no node for the Root part of its body part data, so the biped puts nothing on")
            Else
                r = ColgarElModeloDelArma(ar, pa)
            End If
            ar.Pasadas.Add((pa.Etiqueta, r.Raiz, r.Causa))
            Pasada(ar, pa.Piezas, r.Raiz, p, pa.Etiqueta, r.Causa)
        Next
    End Sub

    ''' <summary>One call of FO4 0x140247F90 over the search root <paramref name="raiz"/>: one clone per piece with a model, in the list's
    ''' order (0x140434C70); then, for each in that order, 0x140434F60 looks for its point from the search root and, failing that, on the clones
    ''' of the OTHER pieces of this list, hung or not: N-2 … 0 (0x140435010..051) and then 0 … N-1 (0x140435062..0A3), skipping itself, until
    ''' the first that succeeds; each try is 0x1404352F0 -&gt; 0x14186EF40 with the search root. A pass with no search root
    ''' (<paramref name="causaDeLaPasada"/>: 0x14035F581..584, or no biped) hangs nothing: its pieces stay out of the actor with that cause.</summary>
    Private Shared Sub Pasada(ar As Arbol, piezas As IReadOnlyList(Of Pieza), raiz As Integer, pasada As Integer, quien As String,
                              Optional causaDeLaPasada As String = Nothing)
        Dim inicio = ar.RaizDePieza.Count
        Dim n = piezas.Count
        For k = 0 To n - 1
            ar.FuenteDePieza.Add(ar.PorBloque.Count)
            ar.RaizDePieza.Add(Clonar(ar, piezas(k).Nif))
            ar.Colgado.Add("")
            ar.PuntoDePieza.Add(Nothing)
            ar.PadreDePieza.Add(-1)
            ar.DestinoDeLaFusion.Add(-1)
            ar.PasadaDePieza.Add(pasada)
            ar.Causa.Add(causaDeLaPasada)
        Next
        If raiz < 0 Then Return
        For k = 0 To n - 1
            Dim g = inicio + k
            If Intentar(ar, piezas(k), g, raiz, quien) Then Continue For
            Dim ok = False
            For j = n - 2 To 0 Step -1
                If ok Then Exit For
                If j <> k Then ok = Intentar(ar, piezas(k), g, ar.RaizDePieza(inicio + j), "clone " & (inicio + j + 1).ToString())
            Next
            For j = 0 To n - 1
                If ok Then Exit For
                If j <> k Then ok = Intentar(ar, piezas(k), g, ar.RaizDePieza(inicio + j), "clone " & (inicio + j + 1).ToString())
            Next
            If Not ok AndAlso ar.Causa(g) Is Nothing AndAlso ar.PadreDePieza(g) < 0 AndAlso TieneExtra(Of BSConnectPoint_Children)(piezas(k).Nif) Then
                ' FO4 0x14186F860 returned 0 in every try: no node of the search root nor of the other clones offers its point
                ar.Causa(g) = $"no node of {quien} or of the other pieces of its list offers its point {String.Join(", ", BSConnectPointReader.ReadChildren(piezas(k).Nif).PointNames)}"
            End If
        Next
    End Sub

    ''' <summary>pre-S7 paso 4 (re_armo_colgado.md 1.3): the 3D BipedAnim leaves for a worn ARMA, the search root of its pieces
    ''' (GameAttachLaw.Fo4BipedResultOf, the one reading of 0x14035DC20 / 0x14035E960):
    ''' <list type="bullet">
    ''' <item>Whole (no skinned geometry): the clone, its local the identity (0x14035A3EC..441), hung from the actor's node its Prn names
    ''' (0x14035D4F0: 0x140360210 -&gt; 0x1416BD5D0, GameAttachLaw.PrnTargetOf; P5 / P7 0x14035D7C1..813 / 0x14035D8C0..924) or, without one,
    ''' from [biped+8] (0x14035A590..5BC, AttachChild(clone, 1)).</item>
    ''' <item>Group (two or more skinned direct children): a new NiNode (0x1416BE500) with the clone's BSConnectPoint::Parents
    ''' (0x14035DE4C..DEC9) and those geometries (0x14035EE9C..EEA3), hung from the attach parent (0x14035ECAF..ECC4): [biped+8]'s parent P1
    ''' when P1 is a BSFadeNode with bit 14, else P1's parent (0x14035DCF9..DD5C).</item>
    ''' <item>One skinned direct child, or skin only below the root's children: no node, no piece (0x14035F581..584; 0x14035A4CF..4D4).</item>
    ''' </list>
    ''' The 3D the pass keeps takes the biped's name (0x14035A554..567).</summary>
    Private Shared Function ColgarElModeloDelArma(ar As Arbol, pa As PasadaDeArmo) As (Raiz As Integer, Causa As String)
        Dim p1 = ar.Nodos(ar.RaizDelBiped).Padre
        Dim padre = If(p1 >= 0 AndAlso ar.Nodos(p1).EsFade AndAlso (ar.Nodos(p1).Banderas And Bit14) <> 0UI, p1, If(p1 >= 0, ar.Nodos(p1).Padre, -1))
        Dim r = GameAttachLaw.Fo4BipedResultOf(pa.Modelo, padre >= 0)
        Select Case r.Kind
            Case GameAttachLaw.Fo4BipedResult.RootNotNode
                Return (-1, "the root of its worn model is not a node, so the biped puts nothing on")
            Case GameAttachLaw.Fo4BipedResult.OneSkinned
                Return (-1, "its worn model leaves the biped a skinned geometry, not a node, so no piece is hung on it")
            Case GameAttachLaw.Fo4BipedResult.NestedSkin
                Return (-1, "its worn model has skin only below its root's children, so the biped skips it")
            Case GameAttachLaw.Fo4BipedResult.Whole
                Dim c = Clonar(ar, pa.Modelo)
                If c < 0 Then Return (-1, "its worn model has no root")
                ar.Nodos(c).Local = New Transform_Class() : ar.Nodos(c).Ley = LeyDeLaLocal.Biped
                Dim prn = GameAttachLaw.PrnTargetOf(pa.Modelo, rootOnly:=False)
                Dim destino = If(prn Is Nothing, -1, ar.NodoDelPrn(prn))
                If destino < 0 OrElse Not ar.Nodos(destino).EsNodo Then destino = ar.RaizDelBiped
                ar.Colgar(c, destino)
                ar.Nodos(c).Nombre = pa.Nombre
                Return (c, Nothing)
            Case GameAttachLaw.Fo4BipedResult.Group
                Dim c = Clonar(ar, pa.Modelo)
                Dim mapa = ar.PorBloque(ar.Nodos(c).Fuente)
                Dim g = ar.Nodos.Count
                ar.Nodos.Add(New Nodo(New NiNode(), ar.Nodos(c).Fuente, BanderasDelConstructor) With {.Ley = LeyDeLaLocal.Biped, .Puntos = ar.Nodos(c).Puntos})
                For Each s In r.Skinned
                    Dim i As Integer
                    If mapa.TryGetValue(s, i) Then ar.Colgar(i, g)
                Next
                ar.Colgar(g, padre)
                ar.Nodos(g).Nombre = pa.Nombre
                Return (g, Nothing)
            Case Else
                Throw New ArgumentOutOfRangeException(NameOf(r.Kind))
        End Select
    End Function

    ''' <summary>The clone of a NIF's tree: its objects with the engine's link (<see cref="NifLinkLaw.Link"/>: each block under the LAST node
    ''' that lists it, the arrays with their null slots and sizes), from its root; the root keeps its BSConnectPoint::Parents.</summary>
    Private Shared Function Clonar(ar As Arbol, nif As Nifcontent_Class_Manolo) As Integer
        Dim mapa As New Dictionary(Of NiAVObject, Integer)(ReferenceEqualityComparer.Instance)
        Dim fuente = ar.PorBloque.Count
        ar.PorBloque.Add(mapa)   ' in source order: 0, 1, 2…
        Dim raiz = nif.GetRootNode()
        If raiz Is Nothing Then Return -1
        Dim enlace = NifLinkLaw.Link(nif)
        Dim indiceRaiz As Integer
        nif.GetBlockIndex(raiz, indiceRaiz)
        Dim agregar As Func(Of Integer, Integer, Integer) = Nothing
        agregar = Function(b As Integer, padre As Integer) As Integer
                      Dim obj = DirectCast(nif.Blocks(b), NiAVObject)
                      Dim i = ar.Nodos.Count
                      ar.Nodos.Add(New Nodo(obj, fuente) With {.Padre = padre})
                      mapa(obj) = i
                      Dim slots = enlace.Slots(b)
                      If slots IsNot Nothing Then
                          For s = 0 To enlace.Size(b) - 1
                              Dim c = slots(s)
                              Dim hijo = If(c >= 0 AndAlso TypeOf nif.Blocks(c) Is NiAVObject, agregar(c, i), -1)
                              ar.Nodos(i).Hijos.Add(hijo)
                          Next
                      End If
                      Return i
                  End Function
        Dim r = agregar(indiceRaiz, -1)
        ar.Nodos(r).Puntos = BSConnectPointReader.ReadParents(nif)
        ' the skin of each geometry: its bones as objects of this clone (the skin's bone refs, FO4 BSSkin::Instance bones)
        For Each kv In mapa
            Dim sh = TryCast(kv.Key, INiShape)
            If sh Is Nothing Then Continue For
            Dim skin = nif.GetBlock(Of INiSkin)(sh.SkinInstanceRef)
            If skin Is Nothing OrElse skin.Bones Is Nothing Then Continue For
            Dim refs = skin.Bones.Indices.ToArray()
            Dim huesos(refs.Length - 1) As Integer
            For b = 0 To refs.Length - 1
                Dim c = refs(b)
                Dim o = If(c >= 0 AndAlso c < nif.Blocks.Count, TryCast(nif.Blocks(c), NiAVObject), Nothing)
                Dim idx As Integer = -1
                If o Is Nothing OrElse Not mapa.TryGetValue(o, idx) Then idx = -1
                huesos(b) = idx
            Next
            ar.Nodos(kv.Value).HuesosDeLaSkin = huesos
        Next
        Return r
    End Function

    ''' <summary>One try of piece <paramref name="k"/> on the search root <paramref name="raiz"/> (FO4 0x14186EF40 -&gt; 0x14186F860 -&gt;
    ''' 0x14186F330 -&gt; 0x14186E240; the instance rename 0x141870570; for a Skinned piece the merge 0x1418708C0 -&gt; 0x14186FBA0 -&gt;
    ''' 0x1418714A0). <paramref name="k"/> is the piece's position over all the passes. True when it hung.</summary>
    Private Shared Function Intentar(ar As Arbol, pieza As Pieza, k As Integer, raiz As Integer, quien As String) As Boolean
        Dim rn = ar.RaizDePieza(k)
        If rn < 0 OrElse raiz < 0 Then Return False
        Dim idx = pieza.Indice.ToString(Globalization.CultureInfo.InvariantCulture)
        Dim hijos = BSConnectPointReader.ReadChildren(pieza.Nif)
        If Not TieneExtra(Of BSConnectPoint_Children)(pieza.Nif) Then
            ' FO4 0x14186EF58..86: without BSConnectPoint::Children, AttachChild(search root, piece) with its file's local, and 0
            ' (0x14186EF8D): 0x140434F60 keeps trying, the piece stays under the LAST root tried
            ar.Colgar(rn, raiz)
            ar.Colgado(k) = $"no Children: under the root of {quien} (the file's local)"
            Return False
        End If
        ' FO4 0x14186F860: the first object of the preorder with BSConnectPoint::Parents where a point of the piece fits; for each child point
        ' (the NIF's order) the parent points in their array's order (0x14186ECF0)
        Dim indice = If(pieza.Indice <> 0, idx, Nothing)   ' 0x140248305..32A: no index string when the byte is 0
        Dim host = -1
        Dim cp As BSConnectPointReader.ConnectPointInfo = Nothing
        For Each x In ar.Preorden(raiz)
            Dim puntos = ar.Nodos(x).Puntos
            If puntos Is Nothing Then Continue For
            For Each cn In hijos.PointNames
                cp = puntos.FirstOrDefault(Function(pp) CalzaPunto(cn, indice, pp.Name))
                If cp IsNot Nothing Then Exit For
            Next
            If cp IsNot Nothing Then host = x : Exit For
        Next
        If cp Is Nothing Then Return False   ' 0x14186F860 returns 0
        Dim p = PadreDelPunto(ar, cp, host, idx, conElTope:=True)
        If ar.Preorden(rn).Contains(p) Then
            ' the engine would attach the piece under itself (no guard, see Ciclos): its 0x14186F860 returned 1, so it tries no other root
            ar.Ciclos.Add($"piece {k + 1}: P '{ar.Nodos(p).Nombre}' of the point {cp.Name} is inside the piece (search root: {quien})")
            ar.Colgado(k) = "a cycle (not hung): " & ar.Ciclos(ar.Ciclos.Count - 1)
            ar.Causa(k) = $"the parent '{ar.Nodos(p).Nombre}' of its point {cp.Name} is inside the piece itself (the game would close a cycle in its tree)"
            Return True
        End If
        ar.Colgar(rn, p)                                                         ' FO4 0x14186E32A (AttachChild, r8b = 1)
        ar.PuntoDePieza(k) = cp : ar.PadreDePieza(k) = p
        ar.Nodos(rn).Nombre = cp.Name                                            ' FO4 0x14186E318
        Dim local = LocalDelPunto(cp)
        If hijos.Skinned Then
            ar.Nodos(rn).Local = New Transform_Class() : ar.Nodos(rn).Ley = LeyDeLaLocal.RaizEnIdentidad    ' FO4 0x14186E442..4C6
            For Each h In ar.Nodos(rn).Hijos                                     ' FO4 0x14186E3C0..438: every non-null slot of the root
                If h < 0 Then Continue For
                ar.Nodos(h).Local = local : ar.Nodos(h).Ley = LeyDeLaLocal.Punto
            Next
        Else
            ar.Nodos(rn).Local = local : ar.Nodos(rn).Ley = LeyDeLaLocal.Punto     ' FO4 0x14186E4CD..4FB
        End If
        ' FO4 0x141870570 -> 0x14186F170: the whole subtree, pieces already hung on it included (0x1418705E5..5F3), the root aside
        For Each x In ar.Preorden(rn).ToList()
            If x <> rn Then ar.Nodos(x).Nombre = Instancia(ar.Nodos(x).Nombre, idx)
        Next
        ar.Colgado(k) = $"point {cp.Name} of {ar.Nodos(host).Nombre} (search root: {quien}), parent {ar.Nodos(p).Nombre}"
        If hijos.Skinned Then Fundir(ar, pieza, k, ar.RaizFade(host))             ' FO4 0x14186F454..45C: R = 0x141871420([ctx]), the host
        Piston(ar, cp, host, rn, idx, indice)
        Return True
    End Function

    ''' <summary>FO4 0x14186E170(point, host, index, fade): P by the point's parent name passed through the instance rename (0x14186F170 with the
    ''' piece's index): an empty name is the host itself (0x14186E194..19B -&gt; 0x14186E218); else 0x1417A0F50 under the host (0x14186E1C6) and
    ''' then under the top of its branch (0x14186E1D3..1E7): 0x14186E240 goes up from [ctx], THE HOST the recursion of 0x14186F860 is at
    ''' (0x14186F8D1), to the first BSFadeNode or, without one, the last with no parent (0x14186E260..29D) - the actor's root, or the loose bone
    ''' the branch hangs from -, and 0x1418BE02F passes none; a hit that is not a node (AsNode, vfunc +0x20) or no hit is the host
    ''' (0x14186E1F4, 0x14186E1FC..20A).</summary>
    Private Shared Function PadreDelPunto(ar As Arbol, cp As BSConnectPointReader.ConnectPointInfo, host As Integer, idx As String, conElTope As Boolean) As Integer
        Dim pnom = Instancia(If(cp.ParentBoneName, ""), idx)
        If pnom = "" Then Return host
        Dim hallado = ar.BuscarP(host, pnom)
        If hallado < 0 AndAlso conElTope Then hallado = ar.BuscarP(ar.RaizFade(host), pnom)
        Return If(hallado >= 0 AndAlso ar.Nodos(hallado).EsNodo, hallado, host)
    End Function

    ''' <summary>The merge of a Skinned piece with the tree <paramref name="r"/> tops (FO4 0x1418708C0): each geometry with a skin that is a direct
    ''' child of the piece's root (0x141870980..9C7) has its bones rebound (0x14186FBA0) and goes to R (0x141870AD6..AE4); then the copies go
    ''' out (0x1418714A0). For each bone, 0x1416C6510 from R by its name (0x14186FC1D): none, the bone itself hangs from R (0x14186FD2B..3A);
    ''' a real node other than itself, the skin uses it (0x14186FC36..7A); a FLATTENED bone, the skin keeps no node but the bone's world in the
    ''' tree's array (0x14186FC2A..2F -&gt; 0x14186FC97..FD20): here, that bone's object. Both notes pair the copy with what it found, the last
    ''' find staying (0x141870330: 0x1418704DE..518). 0x1418714A0, per pair: when the copy found a real node (index &lt; 0, 0x1418715C5..C9) its
    ''' children that are not copies themselves pass to that node with their local (0x141871601..9D); a flattened bone takes none, they leave
    ''' with the copy; and the copy leaves its parent (0x1418716F9..708). Last, a piece's root left with no child ([+0x134] = 0) and without
    ''' BSConnectPoint::Parents leaves the tree too (0x141871737..89).</summary>
    Private Shared Sub Fundir(ar As Arbol, pieza As Pieza, k As Integer, r As Integer)
        Dim rn = ar.RaizDePieza(k)
        Dim copias As New Dictionary(Of Integer, (Nodo As Integer, Indice As Integer))
        For Each g In ar.Nodos(rn).Hijos.ToList()                                 ' the slots as they are at this moment
            If g < 0 OrElse ar.Nodos(g).HuesosDeLaSkin Is Nothing Then Continue For
            Dim huesos = ar.Nodos(g).HuesosDeLaSkin
            For i = 0 To huesos.Length - 1
                Dim bn = huesos(i)
                If bn < 0 Then Continue For
                Dim f = ar.Hallar(r, ar.Nodos(bn).Nombre)
                If f.Nodo < 0 Then ar.Colgar(bn, r) : Continue For
                If f.Nodo <> bn Then huesos(i) = f.Nodo : copias(bn) = f          ' itself: 0x14186FC84, no change of the tree
            Next
            ar.Colgar(g, r)
        Next
        For Each par In copias
            If par.Value.Indice < 0 AndAlso ar.Nodos(par.Value.Nodo).EsNodo Then
                For Each h In ar.Nodos(par.Key).Hijos.ToList()
                    If h >= 0 AndAlso Not copias.ContainsKey(h) Then ar.Colgar(h, par.Value.Nodo)
                Next
            End If
            ar.Soltar(par.Key)
        Next
        If ar.Nodos(rn).Hijos.All(Function(h) h < 0) AndAlso Not TieneExtra(Of BSConnectPoint_Parents)(pieza.Nif) Then
            ar.Soltar(rn)
            ar.DestinoDeLaFusion(k) = r
        End If
    End Sub

    ''' <summary>FO4 0x14186F4C9..6BB: a piece hung by a point named «P-Piston…» (_strnicmp, 8 letters, 0x14186F4D9..4F1) looks on the same host
    ''' for the point «P-&lt;base&gt;Target|&lt;suffix&gt;» (0x14186F582..671; the suffix is the piece's index when it has one, 0x14186F54F..82)
    ''' and 0x1418BE010 gives the piece a look-at controller to that point's P, found under the host only (its search unflattens the bone), after
    ''' taking the null slots out of the piece's root (0x1418BE05D..92). The controller is an animation of the piece, not its place in the tree.
    ''' No point of a piece of the installed Object Templates is a piston (census of 18-dec, re_synth_roto.md).</summary>
    Private Shared Sub Piston(ar As Arbol, cp As BSConnectPointReader.ConnectPointInfo, host As Integer, rn As Integer, idx As String, indice As String)
        If cp.Name Is Nothing OrElse Not cp.Name.StartsWith("P-Piston", StringComparison.OrdinalIgnoreCase) Then Return
        Dim partes = PartirPunto(cp.Name)
        Dim busca = $"P-{partes.Base}Target|{If(indice, partes.Sufijo)}"
        Dim blanco = ar.Nodos(host).Puntos.FirstOrDefault(Function(pp) CalzaPunto(busca, Nothing, pp.Name))
        If blanco Is Nothing Then Return
        PadreDelPunto(ar, blanco, host, idx, conElTope:=False)
        Dim h = ar.Nodos(rn).Hijos
        h.RemoveAll(Function(x) x < 0)
    End Sub

    ''' <summary>The extra data <typeparamref name="T"/> on the NIF's root: what 0x14186EF58..5F asks for (BSConnectPoint::Children; its names
    ''' may be empty) and 0x141871762..74 (BSConnectPoint::Parents).</summary>
    Private Shared Function TieneExtra(Of T As NiObject)(nif As Nifcontent_Class_Manolo) As Boolean
        Dim raiz = nif.GetRootNode()
        If raiz?.ExtraDataList Is Nothing Then Return False
        For Each r In raiz.ExtraDataList.References
            If r.Index >= 0 AndAlso r.Index < nif.Blocks.Count AndAlso TypeOf nif.Blocks(r.Index) Is T Then Return True
        Next
        Return False
    End Function

End Class

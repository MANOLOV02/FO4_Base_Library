''' <summary>S5 F2.1 (A3, P-2 "the normal Load3D load order: skeleton, face, pieces by slot, no notice"; rev-13): how a shape got into
''' the scene, the FACT the host writes (never the game's order, never a sentinel). <see cref="PreviewModel.RegistrationOrder"/> turns it
''' into the game's registration order, by game, in one place (RegistrationOrder.AssemblyRank).
''' <para>Skyrim SE, TESNPC::Load3D 0x1403C4DC0 (s5\diseno\out\s5d_load3d.txt; s5_re.md 1.2): the skeleton's own children first (the
''' skeleton.nif under the 3D root), then the face node hung from the 3D root with AttachChild(firstAvail = 1) at 0x1403C5201..209 with
''' its head parts in the order of the NPC's expanded head-part list (F0.1: 0x1403C513E -&gt; 0x1403E7D10 -&gt; 0x140432B90, walk
''' 0x140432BEF..C26, each part hung at 0x140432F5C..F6A), then ProcessAttachments 0x1403C5332 walking the biped entries 0..41
''' (0x140218FB1..219218; index = slot - 30 for 0..31) and hanging each entry's model the first time an entry loads it.</para></summary>
Public Enum ActorAssemblyKind
    ''' <summary>A loose piece (Wardrobe Manager, Nif Explorer, the pickers): no actor; the host's order between NIFs (D-S5-2).</summary>
    Loose = 0
    ''' <summary>A shape of the actor's skeleton tree (the skeleton.nif under the 3D root, or a Fallout 4 object-template chunk the
    ''' skeleton's connect points mount: NpcMeshCollector, MeshCandidateKind.Attachment).</summary>
    Skeleton = 1
    ''' <summary>A head part hung from the face node; <see cref="ActorAssembly.Index"/> = its position in the head-part list the host
    ''' draws (Skyrim SE: HeadPartResolver.SseEngineHeadParts, the InitItem's expanded list).</summary>
    HeadPart = 2
    ''' <summary>A worn item or the skin (both go through the biped table); <see cref="ActorAssembly.Index"/> = the biped entry whose
    ''' model load hangs it (NpcMeshCollector.EntradaQueCargaElModelo), or <see cref="ActorAssembly.EntryNeverWalked"/>.</summary>
    Worn = 3
    ''' <summary>An art object of what the actor wears (ArtObjectLaw); <see cref="ActorAssembly.Index"/> = the lowest biped entry that brings it, or <see cref="ActorAssembly.EntryNeverWalked"/>.</summary>
    ArtObject = 4
End Enum

''' <summary>S5 F2.1: the value of <see cref="IRenderableShape.ActorAssembly"/>. A kind and, for a head part or a worn piece, its index.
''' The default value of the structure is <see cref="Loose"/> (kind 0), the one every host that is not an actor writes.</summary>
Public Structure ActorAssembly
    Implements IEquatable(Of ActorAssembly)

    ''' <summary>ProcessAttachments walks the biped entries 0..41 (0x140218FB1..219218: 42 entries). A worn piece whose model no entry
    ''' loads (EntradaQueCargaElModelo = -1: evicted, overwritten, or no slot shared with its ARMO) is never hung by that walk: its index is
    ''' this one, past the walk's last entry, so the game's order has it after every hung piece (the preview does not draw it either:
    ''' NpcRenderHost.ApplyRenderToggleVisibility hides it).</summary>
    Public Const EntryNeverWalked As Integer = 42

    Public ReadOnly Kind As ActorAssemblyKind
    ''' <summary>HeadPart: the position (0..); Worn: the biped entry (0..41, or EntryNeverWalked); Loose / Skeleton: 0.</summary>
    Public ReadOnly Index As Integer

    Private Sub New(kind As ActorAssemblyKind, index As Integer)
        Me.Kind = kind : Me.Index = index
    End Sub

    Public Shared ReadOnly Property Loose As ActorAssembly
        Get
            Return New ActorAssembly(ActorAssemblyKind.Loose, 0)
        End Get
    End Property

    Public Shared ReadOnly Property Skeleton As ActorAssembly
        Get
            Return New ActorAssembly(ActorAssemblyKind.Skeleton, 0)
        End Get
    End Property

    Public Shared Function HeadPart(position As Integer) As ActorAssembly
        If position < 0 Then Throw New ArgumentOutOfRangeException(NameOf(position), position, "A head part's position in its list is 0 or more.")
        Return New ActorAssembly(ActorAssemblyKind.HeadPart, position)
    End Function

    Public Shared Function Worn(bipedEntry As Integer) As ActorAssembly
        Return OfEntry(ActorAssemblyKind.Worn, bipedEntry)
    End Function

    Public Shared Function Effect(bipedEntry As Integer) As ActorAssembly
        Return OfEntry(ActorAssemblyKind.ArtObject, bipedEntry)
    End Function

    Private Shared Function OfEntry(kind As ActorAssemblyKind, bipedEntry As Integer) As ActorAssembly
        If bipedEntry < 0 OrElse bipedEntry > EntryNeverWalked Then
            Throw New ArgumentOutOfRangeException(NameOf(bipedEntry), bipedEntry, "A biped entry is 0..41, or EntryNeverWalked.")
        End If
        Return New ActorAssembly(kind, bipedEntry)
    End Function

    Public Overloads Function Equals(other As ActorAssembly) As Boolean Implements IEquatable(Of ActorAssembly).Equals
        Return Kind = other.Kind AndAlso Index = other.Index
    End Function

    Public Overrides Function Equals(obj As Object) As Boolean
        Return TypeOf obj Is ActorAssembly AndAlso Equals(DirectCast(obj, ActorAssembly))
    End Function

    Public Overrides Function GetHashCode() As Integer
        Return HashCode.Combine(Kind, Index)
    End Function

    Public Shared Operator =(a As ActorAssembly, b As ActorAssembly) As Boolean
        Return a.Equals(b)
    End Operator

    Public Shared Operator <>(a As ActorAssembly, b As ActorAssembly) As Boolean
        Return Not a.Equals(b)
    End Operator

    Public Overrides Function ToString() As String
        Select Case Kind
            Case ActorAssemblyKind.HeadPart : Return $"HeadPart({Index})"
            Case ActorAssemblyKind.Worn : Return $"Worn({Index})"
            Case ActorAssemblyKind.ArtObject : Return $"Effect({Index})"
            Case Else : Return Kind.ToString()
        End Select
    End Function
End Structure

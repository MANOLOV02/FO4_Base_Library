Option Strict On
Option Explicit On

Imports NiflySharp
Imports NiflySharp.Blocks

''' <summary>THE ART OBJECT OF AN ARMA (ARMA\ONAM -&gt; ARTO), FALLOUT 4 (RE-Tooling docs\art_object\re.md 1): when the biped has put on the model of an ARMA that names one, the game hangs that
''' ARTO's model from the actor - the blood bug's abdomen, the radioactive rat's tail, the eye of a turret (Fallout4.exe 0x140359BA0: 0x14035A5C2..671, 0x140359D73..E13). Skyrim SE keeps the field and
''' nothing found reads it (re.md 2): no effect. Skyrim SE's are the ones a permanent ability shows (AbilityVisualsLaw; docs\efectos_habilidad_sse\re.md 3): one for each effect, hung by the same law
''' (0x1401F6170 -&gt; 0x1401F6390) with three differences - a root without children is not hung, with or without a NiControllerManager (0x1401F61DB..205); the hung root keeps its file's local (0x1401F8540
''' writes none), a child MultiTechnique hangs does not (0x1401F8198..DE); and a keyword of the actor's race can put another string in the place of one (0x1401F6535..743).
''' <list type="bullet">
''' <item>Which (<see cref="ArtObjectOf"/>, <see cref="EffectsOf"/>): the slot has the ARMA and its model loaded (0x14035A18E..1CF, 0x14035A2A2), even one without geometry; one effect per ARTO and actor
''' (0x140DBAC90), whoever names it.</item>
''' <item>Where (<see cref="HangsOf"/>): the NiStringsExtraData "AttachT" of its root (0x140326000) - NamedNode&amp;&lt;node&gt;, all of it from that node (0x1403283D0); MultiTechnique, each direct child
''' from the node its own AttachT names (0x140328240, 0x140327FB0). The node is looked for in the actor's tree with its pieces (ConnectPointTreeLaw.Arbol.ConsultarP); without one, the actor's 3D root
''' (0x140327F67).</item>
''' <item>How (<see cref="IsHungNode"/>): the hung node with its local at the identity - the clone's root (0x140459630..691), each child of MultiTechnique (0x1403280A3..F1).</item>
''' </list>
''' Its skin is its own: no bone is looked for in the actor by name (0x14035F890 does not run on it). Gates: ParityGate art-object-attach, mutants (Debug) ao-file-local, ao-bone-by-name; Skyrim SE's,
''' ability-art-attach, mutant ao-sse-root-reset.</summary>
Public Module ArtObjectLaw

    ''' <summary>The ARTO <paramref name="arma"/> names (load-order FormID); 0 without one, and in Skyrim SE.</summary>
    Public Function ArtObjectOf(arma As Canon.IArma) As UInteger
        Dim fo4 = TryCast(arma, Canon.ArmaFO4)
        Return If(fo4 Is Nothing, 0UI, fo4.ArtObject)
    End Function

    ''' <summary>The effects of what the biped put on, in the order it is given (the biped walks its slots from 0 up): one per ARTO, with all its owners.</summary>
    Public Function EffectsOf(Of T)(attached As IEnumerable(Of (Owner As T, ArtObject As UInteger))) As List(Of (ArtObject As UInteger, Owners As List(Of T)))
        Dim r As New List(Of (ArtObject As UInteger, Owners As List(Of T)))
        For Each g In attached.Where(Function(a) a.ArtObject <> 0UI).GroupBy(Function(a) a.ArtObject)
            r.Add((g.Key, g.Select(Function(a) a.Owner).ToList()))
        Next
        Return r
    End Function

    ''' <summary>Where an art object hangs from (<see cref="HangsOf"/>).</summary>
    Public NotInheritable Class Hangs
        ''' <summary>Each hung node and the name of the actor's node it goes under, in the order the game looks for them; "" = the actor's 3D root, not looked for.</summary>
        Public ReadOnly Nodes As New List(Of (Node As NiAVObject, Target As String))
        ''' <summary>The root of the file it was read from.</summary>
        Friend Root As NiObject
        ''' <summary>A technique this law does not transcribe (PArrayOnHand, HavokGeometry: no installed file names one): what it hangs is left at the actor's root. Nothing = none.</summary>
        Public Untraced As String
    End Class

    ''' <summary>THE ONE READER OF "AttachT". The strings of the root run in order, each "technique&amp;target" cut at its first '&amp;' (0x140326366..3B5; the target stays for the next string, [+0x40]); the
    ''' technique's name is a pooled string, equal without case. MultiTechnique only when the root has one string and every child has its own AttachT (0x14032829D, 0x1403282B0..E9). A root left without a
    ''' parent hangs from the actor's root when it keeps children or carries a NiControllerManager (0x140325CC7..CFF; 0x1417308B0).
    ''' Read once for an actor's effect (Nifcontent_Class_Manolo.IsActorEffect) and kept with its NIF: it is the file's, nobody edits that file, and the placing of its shapes asks for it in every
    ''' frame (IsHungNode). A NIF loaded again has another root and is read again.</summary>
    Public Function HangsOf(nif As Nifcontent_Class_Manolo) As Hangs
        Dim kept = nif.ArtObjectHangs
        If kept IsNot Nothing AndAlso kept.Root Is GameAttachLaw.ModelRoot(nif) Then Return kept
        Dim r = ReadHangs(nif)
        If nif.IsActorEffect Then nif.ArtObjectHangs = r
        Return r
    End Function

    Private Function ReadHangs(nif As Nifcontent_Class_Manolo) As Hangs
#If DEBUG Then
        Threading.Interlocked.Increment(GateReads)
#End If
        Dim r As New Hangs()
        Using NifStaticState.Ambito(nif)
            Dim root = TryCast(GameAttachLaw.ModelRoot(nif), NiNode)
            r.Root = GameAttachLaw.ModelRoot(nif)
            If root Is Nothing Then Return r
            Dim children = NifLinkLaw.EngineChildren(nif, NifLinkLaw.Arbol(nif), root).OfType(Of NiAVObject)().ToList()
            Dim moved = 0, rootTarget As String = Nothing
            Dim steps = StepsOf(nif, root)
            For Each s In steps
                If Same(s.Technique, "NamedNode") Then
                    If s.Target <> "" Then rootTarget = s.Target
                ElseIf Same(s.Technique, "MultiTechnique") Then
                    If steps.Count <> 1 OrElse children.Any(Function(c) nif.ExtraDataDeNombre(c, AttachT) Is Nothing) Then Continue For
                    For Each c In children
                        Dim target As String = Nothing
                        For Each sc In StepsOf(nif, c)
                            If Not Same(sc.Technique, "NamedNode") Then
                                r.Untraced = sc.Technique
                            ElseIf sc.Target <> "" Then
                                target = sc.Target
                            End If
                        Next
                        If target Is Nothing Then Continue For
                        r.Nodes.Add((c, target)) : moved += 1
                    Next
                Else
                    r.Untraced = s.Technique
                End If
            Next
            If rootTarget IsNot Nothing Then
                r.Nodes.Add((root, rootTarget))
            ElseIf children.Count > moved OrElse Not IsSse(nif) AndAlso nif.LoadedOwnChain(root).OfType(Of NiControllerManager)().Any() Then
                r.Nodes.Add((root, ""))
            End If
        End Using
#If DEBUG Then
        ' EstadoAbGate --render-effects [re-notices]'s subject: no installed file names a technique this law does not transcribe
        If nif.IsActorEffect AndAlso Fo4GBufferConstants.GateMutantOn("ao-untraced-technique") Then r.Untraced = "GateTechnique"
#End If
        Return r
    End Function

    Private Function IsSse(nif As Nifcontent_Class_Manolo) As Boolean
        Return NifSceneVisibility.TracedEngine(nif).GetValueOrDefault()
    End Function

    ''' <summary>The game leaves <paramref name="o"/>'s local at the identity when it hangs the art object <paramref name="nif"/>: each child MultiTechnique hangs by itself and, in Fallout 4, its root.</summary>
    Friend Function IsHungNode(nif As Nifcontent_Class_Manolo, o As NiAVObject) As Boolean
#If DEBUG Then
        ' ParityGate art-object-attach [ao-attach]'s directed mutant: the hung node keeps its file local
        If Fo4GBufferConstants.GateMutantOn("ao-file-local") Then Return False
#End If
        Dim root = GameAttachLaw.ModelRoot(nif)
        If root Is Nothing OrElse o Is Nothing Then Return False
        If o Is root Then
#If DEBUG Then
            ' ParityGate ability-art-attach [aa-hang]'s directed mutant: Skyrim SE's root as Fallout 4's
            If Fo4GBufferConstants.GateMutantOn("ao-sse-root-reset") Then Return True
#End If
            Return Not IsSse(nif)
        End If
        If NifLinkLaw.EngineParentNode(nif, NifLinkLaw.Arbol(nif), o) IsNot root Then Return False
        For Each h In HangsOf(nif).Nodes
            If h.Node Is o Then Return True
        Next
        Return False
    End Function

#If DEBUG Then
    ''' <summary>DEBUG ONLY (ParityGate art-object-attach [ao-own-bones]): how many times "AttachT" was read.</summary>
    Friend GateReads As Integer
#End If

    Private Const AttachT As String = "AttachT"

    Private Function Same(a As String, b As String) As Boolean
        Return String.Equals(a, b, StringComparison.OrdinalIgnoreCase)
    End Function

    Private Function StepsOf(nif As Nifcontent_Class_Manolo, o As NiAVObject) As List(Of (Technique As String, Target As String))
        Dim r As New List(Of (Technique As String, Target As String))
        Dim data = TryCast(nif.ExtraDataDeNombre(o, AttachT), NiStringsExtraData)?.Data
        If data Is Nothing Then Return r
        Dim target = ""
        For Each s In data
            Dim t = ByTheRace(nif, If(s?.Content, "")), k = t.IndexOf("&"c)
            If k >= 0 AndAlso k < t.Length - 1 Then target = t.Substring(k + 1) : t = t.Substring(0, k)
            r.Add((t, target))
        Next
        Return r
    End Function

    ''' <summary>Skyrim SE: the string the actor's race puts in the place of <paramref name="text"/> (0x1401F6535..743): the first of its keywords (Nifcontent_Class_Manolo.RaceAttachKeywords) that begins, case
    ''' folded, with «AtT_» and the string - its spaces, [ and ] written %SPC%, %LBR% and %RBR% -; what follows the next character is the new one. The fox and the wolves have one, for the node of the spells.</summary>
    Private Function ByTheRace(nif As Nifcontent_Class_Manolo, text As String) As String
        If nif.RaceAttachKeywords Is Nothing Then Return text
        Dim begins = "AtT_" & text.Replace(" ", "%SPC%").Replace("[", "%LBR%").Replace("]", "%RBR%")
        Dim k = nif.RaceAttachKeywords.FirstOrDefault(Function(x) x.StartsWith(begins, StringComparison.OrdinalIgnoreCase))
        Return If(k Is Nothing OrElse k.Length = begins.Length, text, k.Substring(begins.Length + 1))
    End Function

End Module

Option Strict On
Option Explicit On

Imports NiflySharp
Imports NiflySharp.Blocks

''' <summary>DOES A PARTICLE SYSTEM GIVE BIRTH TO PARTICLES AT REST, FALLOUT 4 (NiPSysEmitterCtlr::Update 0x14177BC20): what decides the notice of the particles of an art object, which the preview does
''' not draw (NifRenderableShape.UntakenShapesOf).
''' <list type="bullet">
''' <item>Two interpolators: active (+0x60, the file's Visibility Interpolator) and birth rate (+0x48). Without one of them nothing is born (0x14177BD16..28).</item>
''' <item>The ones a sequence of the model puts in their blends: of each blend, the one item of 0x141749A90 (ControllerRestLaw.HighestItem), both at the time of the rate's
''' (0x14177BE78..BEE1, 0x14177BFD5).</item>
''' <item>Particles are born for the time that passed since the last frame (0x14177C0F9, 0x14177C1FF): with the time still, none (0x14177CE2B). So only a time that goes on counts: a LOOP, or a
''' controller of its own that is active and computes its time. A sequence held at its end or at a part of its length gives none.</item>
''' <item>In that time, a stretch between two keys where active is true (its keys, a step: 0x14176C6C0) and the rate is above 0 (0x14177CDF5).</item>
''' </list>
''' One that hangs from a node hidden at rest is not seen. Gate: ParityGate particles-at-rest; mutant (Debug) pt-held-emits.</summary>
Friend Module ParticleRestLaw

    ''' <summary>What a controller gives birth with: its two interpolators and the stretch of time that goes round.</summary>
    Private Structure BirthSource
        Friend Rate As NiInterpolator
        Friend Active As NiBoolInterpolator
        Friend Lo As Single
        Friend Hi As Single
    End Structure

    ''' <summary>Fallout 4 shows particles of <paramref name="system"/> while the model rests. False for another game's NIF: the only ones asked about are an actor's art objects.</summary>
    Friend Function EmitsAtRest(nif As Nifcontent_Class_Manolo, system As NiAVObject) As Boolean
        If nif Is Nothing OrElse system Is Nothing OrElse NifSceneVisibility.TracedEngine(nif).GetValueOrDefault(True) Then Return False
        Using NifStaticState.Ambito(nif)
            If HiddenAtRest(nif, system) OrElse NifSceneVisibility.ParentChain(nif, system).Any(Function(n) HiddenAtRest(nif, n)) Then Return False
            Return nif.LoadedOwnChain(system).OfType(Of NiPSysEmitterCtlr)().Any(Function(c)
                                                                                    Dim s = SourceOf(nif, c)
                                                                                    Return s.HasValue AndAlso GivesBirth(nif, s.Value)
                                                                                End Function)
        End Using
    End Function

    Private Function HiddenAtRest(nif As Nifcontent_Class_Manolo, o As NiAVObject) As Boolean
        Dim node = TryCast(o, NiNode)
        Dim atLoad = If(node Is Nothing, (o.Flags_ui And 1UI) <> 0UI, NifSceneVisibility.NodeHiddenAtLoad(node))
        Return Not If(NifSceneVisibility.VisibleAtRest(nif, o, False), Not atLoad)
    End Function

    Private Function SourceOf(nif As Nifcontent_Class_Manolo, c As NiPSysEmitterCtlr) As BirthSource?
        Dim rate = nif.GetBlock(c.Interpolator), active = nif.GetBlock(c.VisibilityInterpolator)
        Dim r As New BirthSource
        Dim rateBlend = TryCast(rate, NiBlendInterpolator), activeBlend = TryCast(active, NiBlendInterpolator)
        Dim m = If(rateBlend Is Nothing AndAlso activeBlend Is Nothing, Nothing, SseOwnGraphLaw.RestOfModel(nif))
        If rateBlend IsNot Nothing Then
            Dim it = ItemOf(nif, m, c, rateBlend, "BirthRate")
            If it.Interpolator Is Nothing Then Return Nothing
            Dim seq = it.Sequence
            If Not GoesOn(seq.CycleType = NiflySharp.Enums.CycleType.CYCLE_LOOP AndAlso Not m.HeldByPercent.Contains(seq), seq.Frequency) Then Return Nothing
            rate = it.Interpolator : r.Lo = seq.StartTime : r.Hi = seq.StopTime
        Else
            ' bits 5 (managed), 3 (active) and 6 (computes its time), and a cycle that turns: ControllerRestLaw.ControllerTimeAtRest
            Dim fl = CInt(c.Flags.Value)
            If activeBlend IsNot Nothing OrElse (fl And &H68) <> &H48 OrElse Not GoesOn(((fl >> 1) And 3) <= 1, c.Frequency) OrElse Not TypeOf rate Is NiFloatInterpolator Then Return Nothing
            r.Lo = c.StartTime : r.Hi = c.StopTime
        End If
        If activeBlend IsNot Nothing Then active = ItemOf(nif, m, c, activeBlend, "EmitterActive").Interpolator
        r.Rate = rate : r.Active = TryCast(active, NiBoolInterpolator)
        Return If(r.Rate Is Nothing OrElse r.Active Is Nothing, CType(Nothing, BirthSource?), r)
    End Function

    ''' <summary>The time goes on for ever: it turns, at some speed.</summary>
    Private Function GoesOn(turns As Boolean, frequency As Single) As Boolean
#If DEBUG Then
        ' ParityGate particles-at-rest's directed mutant: a sequence held at its end counted as one that goes on
        If Fo4GBufferConstants.GateMutantOn("pt-held-emits") Then Return True
#End If
        Return turns AndAlso frequency <> 0.0F
    End Function

    ''' <summary>Of what the active sequences of the model put in <paramref name="blend"/>, the item the controller reads: their blocks of this controller named <paramref name="id"/> (nif.xml,
    ''' NiPSysEmitterCtlr: BirthRate its Interpolator, EmitterActive its Visibility Interpolator).</summary>
    Private Function ItemOf(nif As Nifcontent_Class_Manolo, m As SseOwnGraphLaw.ModelRest, c As NiPSysEmitterCtlr, blend As NiBlendInterpolator,
                            id As String) As (Interpolator As NiInterpolator, Sequence As NiControllerSequence)
        Dim fl = CByte(blend.Flags)
        If m Is Nothing OrElse (fl And 1) = 0 Then Return Nothing                                    ' not the manager's: no sequence fills it
        Dim s = ControllerRestLaw.ManagedBlend(CByte(fl And &HFB), blend.WeightThreshold, blend.ArraySize_by)
        Dim owner As New Dictionary(Of NiInterpolator, NiControllerSequence)(ReferenceEqualityComparer.Instance)
        For Each a In m.Active
            For Each cb In If(a.Sequence.ControlledBlocks, New List(Of NiflySharp.Structs.ControlledBlock))
                Dim i = nif.GetBlock(cb.Interpolator)
                If i Is Nothing OrElse nif.GetBlock(cb.Controller) IsNot c OrElse Not String.Equals(cb.InterpolatorID?.String, id, StringComparison.OrdinalIgnoreCase) Then Continue For
                ControllerRestLaw.AddInterpInfo(s, New SseOwnGraphLaw.ActiveItem With {.Interpolator = i, .Weight = a.Weight, .Priority = If(cb.Priority = &HFF, CByte(0), cb.Priority), .Time = a.Time})
                owner(i) = a.Sequence
            Next
        Next
        If Not ControllerRestLaw.ComputeNormalizedWeights(s) Then Return Nothing
        Dim item = ControllerRestLaw.HighestItem(s)
        Return If(item?.Interpolator Is Nothing, Nothing, (item.Interpolator, owner(item.Interpolator)))
    End Function

    Private Function GivesBirth(nif As Nifcontent_Class_Manolo, s As BirthSource) As Boolean
        If Not (s.Hi > s.Lo) Then Return False
        Dim rateKeys = nif.GetBlock(TryCast(s.Rate, NiFloatInterpolator)?.Data)?.Data.Keys, activeKeys = nif.GetBlock(s.Active.Data)?.Data.Keys
        Dim times As New SortedSet(Of Single) From {s.Lo, s.Hi}
        If rateKeys IsNot Nothing Then times.UnionWith(rateKeys.Select(Function(k) k.Time).Where(Function(t) t > s.Lo AndAlso t < s.Hi))
        If activeKeys IsNot Nothing Then times.UnionWith(activeKeys.Select(Function(k) k.Time).Where(Function(t) t > s.Lo AndAlso t < s.Hi))
        Dim ts = times.ToList()
        For i = 0 To ts.Count - 2
            If IsActive(nif, s.Active, ts(i)) AndAlso (RateAt(nif, s.Rate, ts(i)) > 0.0F OrElse RateAt(nif, s.Rate, MathF.BitDecrement(ts(i + 1))) > 0.0F) Then Return True
        Next
        Return False
    End Function

    ''' <summary>The keys as the controller reads them, a step (0x14177C2F1 -&gt; 0x14176C6C0); without data the pose, when it is one: 2 is none (0x141753130, 0x14177C055).</summary>
    Private Function IsActive(nif As Nifcontent_Class_Manolo, i As NiBoolInterpolator, t As Single) As Boolean
        Dim data = nif.GetBlock(i.Data)
        If data Is Nothing Then Return (i.Value.RawValue And &HFFUI) = 1UI
        If data.Data.Keys Is Nothing OrElse data.Data.Keys.Count = 0 Then Return False
        Dim idx = 0, hole As String = Nothing
        Return ControllerRestLaw.BoolQuery(data.Data, t, idx, hole).GetValueOrDefault() <> 0
    End Function

    Private Function RateAt(nif As Nifcontent_Class_Manolo, i As NiInterpolator, t As Single) As Single
        Dim hole As String = Nothing
        Return ControllerRestLaw.FloatValueAt(i, t, nif, hole).GetValueOrDefault()
    End Function

End Module

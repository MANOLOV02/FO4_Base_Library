Option Strict On
Option Explicit On

''' <summary>A transcribed program of Skyrim SE's frame (g6 Lighting, g7 Utility): SseEnginePrograms builds it from its spec.</summary>
Public Class Sse_Engine_Shader_Class
    Inherits Shader_Base_Class
    ''' <summary>The program already built from <paramref name="spec"/>.</summary>
    Friend Sub New(programId As Integer, spec As ProgramSpec)
        MyBase.New(programId, spec)
    End Sub
End Class

''' <summary>THE TRANSCRIBED PROGRAMS OF SKYRIM SE'S FRAME (Ola SSE S1 F3), each built on its first use by the control's builder (F9), as
''' Fo4DeferredPrograms: the utility programs (g7: the z-prepass, the shadow map, the screen-space mask; SetupTechnique 0x141566710) and
''' the lighting programs (g6: the colour pass; SetupTechnique 0x141547D20), keyed by the records' descriptors and the vertex route. A
''' technique the engine has no record for is not drawn (BeginTechnique 0x141579120 returns 0: MissingEnginePrograms, the frame's notice); a
''' build that fails is remembered with its message and reported; a record still being built, in a frame, answers Nothing and marks the
''' frame pending ("Compiling shaders n/m").</summary>
Friend NotInheritable Class SseEnginePrograms
    Private ReadOnly _builder As ProgramBuilder
    Private ReadOnly _built As New List(Of Shader_Base_Class)
    Private ReadOnly _requests As ProgramRecordRequests(Of Sse_Engine_Shader_Class)

    ''' <summary>The programs of one record list by (VS key, PS key, route), and the keys whose build failed with the message.</summary>
    Private NotInheritable Class RecordPrograms
        Friend ReadOnly Programs As New Dictionary(Of (UInteger, UInteger, Boolean), Sse_Engine_Shader_Class)
        Friend ReadOnly Errors As New Dictionary(Of (UInteger, UInteger, Boolean), String)
    End Class
    Private ReadOnly _utility As New RecordPrograms, _lighting As New RecordPrograms, _effect As New RecordPrograms, _effectSurface As New RecordPrograms
    Private ReadOnly _lightingSurface As New RecordPrograms
    ''' <summary>shadows v3 F1 (E-F0-6): the z-prepass's g7 programs, which write the facet gradient besides the engine's depth (PrepassProgram).</summary>
    Private ReadOnly _prepass As New RecordPrograms
    ''' <summary>S4 F4.2: the image-space programs (SseImageSpaceSource), keyed (VS, PS, False) for a VS / PS pair and (0, CS, False) for a CS.</summary>
    Private ReadOnly _imageSpace As New RecordPrograms

    Friend Sub New(builder As ProgramBuilder)
        _builder = builder
        _requests = New ProgramRecordRequests(Of Sse_Engine_Shader_Class)(builder, Function(id, s) New Sse_Engine_Shader_Class(id, s), _built)
    End Sub

    ' ---- THE SPECS: the one place each pairs its texts (these programs build from them and ProgramCatalog enumerates them). <paramref
    ' name="cpuRoute"/> is the EFFECTIVE route (the CPU route of a VS that has one, Sse*Source.EffectiveCpuLayout). ----

    ''' <summary>A g7 program: VS <paramref name="vs"/> on its route with PS <paramref name="ps"/>, or with the null fragment when
    ''' <paramref name="nullPs"/> (SseUtilityTechnique.PixelShaderNull: BeginTechnique binds no PS, 0x141579204).</summary>
    Friend Shared Function UtilitySpec(vs As UInteger, ps As UInteger, nullPs As Boolean, cpuRoute As Boolean) As ProgramSpec
        Return Shader_Base_Class.SpecOf(SseUtilitySource.VertexOf(vs, cpuRoute), If(nullPs, SseUtilitySource.NullFragment(), SseUtilitySource.FragmentOf(ps)))
    End Function

    ''' <summary>shadows v3 F1 (E-F0-6): the z-prepass's g7 program - UtilitySpec's VS and PS with the prepass variant of the PS's entry, or the app's prepass
    ''' fragment where the technique's PS is null (SseUtilitySource.PrepassFragmentOf / PrepassNullFragment): the engine's depth unchanged and the facet
    ''' gradient of the triangle (AppShadowGlsl.FacetGradientGlsl), which the visibility pass reads with the depth CopySceneDepth copies; its VS is UtilitySpec's
    ''' with the z-prepass's foot (SseUtilitySource.PrepassVertexOf: the smooth normal n_s of the vertex for that target, adenda 11 rev-f37).</summary>
    Friend Shared Function PrepassSpec(vs As UInteger, ps As UInteger, nullPs As Boolean, cpuRoute As Boolean) As ProgramSpec
        Return Shader_Base_Class.SpecOf(SseUtilitySource.PrepassVertexOf(vs, cpuRoute), If(nullPs, SseUtilitySource.PrepassNullFragment(), SseUtilitySource.PrepassFragmentOf(ps)))
    End Function

    ''' <summary>A g6 program: VS <paramref name="vs"/> on its route with PS <paramref name="ps"/>.</summary>
    Friend Shared Function LightingSpec(vs As UInteger, ps As UInteger, cpuRoute As Boolean) As ProgramSpec
        Return Shader_Base_Class.SpecOf(SseLightingSource.VertexOf(vs, cpuRoute), SseLightingSource.FragmentOf(ps))
    End Function

    ''' <summary>The translucent decals' base surface of a lighting decal (S7 F3): its engine VS with the surface foot and the one surface fragment of the two
    ''' types of decal, SseBaseSurfaceSource.SurfaceFragment.</summary>
    Friend Shared Function LightingSurfaceSpec(vs As UInteger, cpuRoute As Boolean) As ProgramSpec
        Return Shader_Base_Class.SpecOf(SseLightingSource.VertexOf(vs, cpuRoute, surface:=True), SseBaseSurfaceSource.SurfaceFragment)
    End Function

    ''' <summary>A g5 program (Ola SSE S2 F3.1): VS <paramref name="vs"/> on its route with PS <paramref name="ps"/>.</summary>
    Friend Shared Function EffectSpec(vs As UInteger, ps As UInteger, cpuRoute As Boolean) As ProgramSpec
        Return Shader_Base_Class.SpecOf(SseEffectSource.VertexOf(vs, cpuRoute), SseEffectSource.FragmentOf(ps))
    End Function

    ''' <summary>The translucent decals' base surface of an effect decal (Ola SSE S2 F3.8, Fallout 4's Fo4DeferredPrograms.EffectSurfaceSpec):
    ''' its engine VS with the surface foot and SseBaseSurfaceSource.SurfaceFragment.</summary>
    Friend Shared Function EffectSurfaceSpec(vs As UInteger, cpuRoute As Boolean) As ProgramSpec
        Return Shader_Base_Class.SpecOf(SseEffectSource.VertexOf(vs, cpuRoute, surface:=True), SseBaseSurfaceSource.SurfaceFragment)
    End Function

    ''' <summary>S4 F4.2: the image-space program of PS or CS record <paramref name="rec"/> (SseImageSpaceSource.Programs: the CS alone, or the
    ''' PS with the VS of its load - each PS of the tail is in one load, so its VS is one).</summary>
    Friend Shared Function ImageSpaceSpec(rec As UInteger) As ProgramSpec
        If SseImageSpaceSource.ComputeStages.ContainsKey(rec) Then Return Shader_Base_Class.ComputeSpecOf(SseImageSpaceSource.ComputeOf(rec))
        Return ImageSpacePairSpec(ImageSpaceVertexOf(rec), rec)
    End Function

    ''' <summary>An image-space (VS, PS) pair of the tail.</summary>
    Friend Shared Function ImageSpacePairSpec(vs As UInteger, ps As UInteger) As ProgramSpec
        Return Shader_Base_Class.SpecOf(SseImageSpaceSource.VertexOf(vs), ImageSpaceFragmentOf(ps))
    End Function

    ''' <summary>A Debug gate's copy of the pair of PS record <paramref name="ps"/> (SseSaoPrograms.ConMutacionDeGate): its fragment text
    ''' through <paramref name="m"/>, built under <paramref name="derivativeHint"/>.</summary>
    Friend Shared Function ImageSpaceSpec(ps As UInteger, m As Func(Of String, String), derivativeHint As OpenTK.Graphics.OpenGL4.HintMode) As ProgramSpec
        Return Shader_Base_Class.SpecOf(SseImageSpaceSource.VertexOf(ImageSpaceVertexOf(ps)), m(ImageSpaceFragmentOf(ps)), DerivativeHint:=derivativeHint)
    End Function

    ''' <summary>The fragment text of PS record <paramref name="ps"/> (SseImageSpaceSource.FragmentOf: the block's app view).</summary>
    Private Shared Function ImageSpaceFragmentOf(ps As UInteger) As String
        Dim t = SseImageSpaceSource.FragmentOf(ps)
#If DEBUG Then
        ' ShadowGate --sse-sao-scene [sse-sao-sky]: CameraZ 15997 without the app's sky line of decision C (APP sao-decision-c-sky of the
        ' sse-is block): the transcription's z of a depth of 1 (the far plane) instead of zmax.
        If ps = 15997UI AndAlso Fo4GBufferConstants.GateMutantOn("sao-decision-c-off") Then
            Const SkyLine As String = "    if (appSceneDepth == 1.0) r0.x = g_ClipInfos.w;"
            Dim at = t.IndexOf(SkyLine, StringComparison.Ordinal)
            If at < 0 OrElse t.IndexOf(SkyLine, at + 1, StringComparison.Ordinal) >= 0 Then Throw New InvalidOperationException("sao-decision-c-off: the sky line of 15997 is not in its text exactly once")
            t = Gl43.GateHarnessText("sao-decision-c-off: gate mutant of 15997", t.Remove(at, SkyLine.Length))
        End If
        ' ShadowGate --sse-composite [sse-composite]: the composite 16004 without the app's coverage test (APP comp-coverage of the sse-is
        ' block, S4 F2.3): the background and the floor pass through the engine's law.
        If ps = 16004UI AndAlso Fo4GBufferConstants.GateMutantOn("comp-coverage-ignored") Then
            Const CoverageLine As String = "if (textureLod(sismAppCoverage, r1.xy, 0.0).g == 0.0) { o0 = r2; return; }"
            Dim at = t.IndexOf(CoverageLine, StringComparison.Ordinal)
            If at < 0 OrElse t.IndexOf(CoverageLine, at + 1, StringComparison.Ordinal) >= 0 Then Throw New InvalidOperationException("comp-coverage-ignored: the coverage line of 16004 is not in its text exactly once")
            t = Gl43.GateHarnessText("comp-coverage-ignored: gate mutant of 16004", t.Remove(at, CoverageLine.Length))
        End If
#End If
        Return t
    End Function

    ''' <summary>The VS of the load whose PS is <paramref name="ps"/> (SseImageSpaceSource.Programs).</summary>
    Private Shared Function ImageSpaceVertexOf(ps As UInteger) As UInteger
        Return SseImageSpaceSource.Programs.First(Function(x) x.Ps = ps).Vs
    End Function

    ''' <summary>The key of image-space record <paramref name="rec"/> in the image-space list: (VS, PS, False), or (0, CS, False).</summary>
    Private Shared Function ImageSpaceKey(rec As UInteger) As (UInteger, UInteger, Boolean)
        If SseImageSpaceSource.ComputeStages.ContainsKey(rec) Then Return (0UI, rec, False)
        Return (ImageSpaceVertexOf(rec), rec, False)
    End Function

    ''' <summary>S4 F4.2 (F9 r2 "pedidos juntos", Fallout 4's Fo4DeferredPrograms.RequestImageSpace): a chain's closed list asked from the builder
    ''' at once, before the chain runs. A record already built, failed, pending or with a declared gap is not asked again.</summary>
    Friend Sub RequestImageSpace(records As IEnumerable(Of UInteger))
        For Each rec In records
            If SseImageSpaceSource.GapOf(rec) <> "" Then Continue For
            Dim key = ImageSpaceKey(rec)
            Dim clave = $"is|{key}"
            If _imageSpace.Programs.ContainsKey(key) OrElse _imageSpace.Errors.ContainsKey(key) OrElse _requests.Pending.ContainsKey(clave) Then Continue For
            Dim sp As ProgramSpec
            Try
                sp = ImageSpaceSpec(rec)
            Catch ex As Exception
                _imageSpace.Errors(key) = ex.Message
                Continue For
            End Try
            _requests.Pending(clave) = _builder.Request({Nothing}, {sp})
        Next
    End Sub

    ''' <summary>S4 F4.2: the image-space program of PS or CS record <paramref name="rec"/>, built on its first use, with the contract of Fallout 4's
    ''' chain (Fo4DeferredPrograms.ImageSpaceProgram): a declared gap throws InvalidOperationException (the chains use none: their records are
    ''' closed lists); a build that fails is remembered and thrown as ProgramUnavailableException (the frame aborts, the card with Retry); in a
    ''' frame, a record still being built throws ProgramPendingException (the chain's records were asked whole, RequestImageSpace); outside a
    ''' frame it is waited for.</summary>
    Friend Function ImageSpaceProgram(rec As UInteger) As Sse_Engine_Shader_Class
        Dim gap = SseImageSpaceSource.GapOf(rec)
        If gap <> "" Then Throw New InvalidOperationException($"SSE image-space record {rec}: {gap}")
        Dim errorText As String = Nothing, state As ProgramState
        Dim p = Record(_imageSpace, "is", ImageSpaceKey(rec), Function() ImageSpaceSpec(rec), errorText, state)
        Select Case state
            Case ProgramState.Built : Return p
            Case ProgramState.Failed : Throw New ProgramUnavailableException($"SSE image-space record {rec}: {errorText}", Nothing)
            Case Else : Throw New ProgramPendingException($"SSE image-space record {rec}")
        End Select
    End Function

    ''' <summary>One record through the builder, remembered in <paramref name="list"/>.</summary>
    Private Function Record(list As RecordPrograms, family As String, key As (UInteger, UInteger, Boolean), specOf As Func(Of ProgramSpec),
                            ByRef errorText As String, ByRef state As ProgramState) As Sse_Engine_Shader_Class
        state = ProgramState.Built
        Dim p As Sse_Engine_Shader_Class = Nothing
#If DEBUG Then
        ' GATE ONLY (ShadowGate --sse-refraction-normals / --sse-decal-viewport, Ola SSE S3): the probed copy of a record's program.
        If GateProgramOverride IsNot Nothing Then
            p = GateProgramOverride(family, key)
            If p IsNot Nothing Then Return p
        End If
#End If
        If list.Programs.TryGetValue(key, p) Then Return p
        If list.Errors.TryGetValue(key, errorText) Then state = ProgramState.Failed : Return Nothing
        Dim ps As Sse_Engine_Shader_Class() = Nothing
        state = _requests.Ask($"{family}|{key}", {Nothing}, Function() {specOf()}, ps, errorText)
        Select Case state
            Case ProgramState.Built
                list.Programs(key) = ps(0)
                Return ps(0)
            Case ProgramState.Failed
                list.Errors(key) = errorText
        End Select
        Return Nothing
    End Function

#If DEBUG Then
    ''' <summary>GATE ONLY: when not Nothing, a program it returns for (family "ut" / "lit" / "litsurf" / "eff" / "effsurf" / "is", (VS key, PS key, CPU route); "is" = (VS, PS, False) or (0, CS, False)) is drawn
    ''' instead of the record's (a probed copy the gate built); Nothing = the record's.</summary>
    Friend Shared GateProgramOverride As Func(Of String, (UInteger, UInteger, Boolean), Sse_Engine_Shader_Class) = Nothing

    ''' <summary>GATE ONLY (ShadowGate --sse-lit-decal-base [lit-base-depth]): <paramref name="programId"/> is a base surface program of the lighting decals.</summary>
    Friend Function GateIsLightingSurface(programId As Integer) As Boolean
        Return _lightingSurface.Programs.Values.Any(Function(p) p.ProgramId = programId)
    End Function
#End If

    ''' <summary>The g7 program of utility technique <paramref name="t"/> (SetupTechnique 0x141566710: VS key, PS key, the null PS), on the
    ''' draw's vertex route. Nothing with <paramref name="errorText"/> = the programs the engine does not have (the pass is not drawn,
    ''' 0x1415667A2) or the build's message; Nothing with errorText Nothing: still being built (<paramref name="state"/> Pending).</summary>
    Friend Function UtilityProgram(t As UInteger, cpuRoute As Boolean, ByRef errorText As String, ByRef state As ProgramState, Optional filter As Integer = SseUtilityTechnique.ShadowFilterType) As Sse_Engine_Shader_Class
        errorText = SseUtilityTechnique.MissingEnginePrograms(t, filter)
        If errorText IsNot Nothing Then state = ProgramState.Failed : Return Nothing
        Dim vs = SseUtilityTechnique.VertexShaderKey(t)
        Dim ps = SseUtilityTechnique.PixelShaderKey(t, filter)
        Dim nullPs = SseUtilityTechnique.PixelShaderNull(t)
        Dim cpu = SseUtilitySource.EffectiveCpuLayout(vs, cpuRoute) <> Fo4CpuRouteLayout.None
        Return Record(_utility, "ut", (vs, If(nullPs, 0UI, ps), cpu), Function() UtilitySpec(vs, ps, nullPs, cpu), errorText, state)
    End Function

    ''' <summary>shadows v3 F1 (E-F0-6): THE Z-PREPASS'S g7 program of utility technique <paramref name="t"/> (mode 0xC, RenderableMesh.DrawSseEnginePrepass): the
    ''' records UtilityProgram looks up (the same VS key, PS key and null PS, the same answers), built with PrepassSpec.</summary>
    Friend Function PrepassProgram(t As UInteger, cpuRoute As Boolean, ByRef errorText As String, ByRef state As ProgramState) As Sse_Engine_Shader_Class
        errorText = SseUtilityTechnique.MissingEnginePrograms(t)
        If errorText IsNot Nothing Then state = ProgramState.Failed : Return Nothing
        Dim vs = SseUtilityTechnique.VertexShaderKey(t)
        Dim ps = SseUtilityTechnique.PixelShaderKey(t)
        Dim nullPs = SseUtilityTechnique.PixelShaderNull(t)
        Dim cpu = SseUtilitySource.EffectiveCpuLayout(vs, cpuRoute) <> Fo4CpuRouteLayout.None
        Return Record(_prepass, "pre", (vs, If(nullPs, 0UI, ps), cpu), Function() PrepassSpec(vs, ps, nullPs, cpu), errorText, state)
    End Function

    ''' <summary>The g6 program of lighting technique <paramref name="t"/> (SetupTechnique 0x141547D20, keys 0x1415896A0 / 0x1415896D0), on the
    ''' draw's vertex route. The same answers as UtilityProgram (0x141547DA4: no record, the pass is not drawn).</summary>
    Friend Function LightingProgram(t As UInteger, cpuRoute As Boolean, ByRef errorText As String, ByRef state As ProgramState) As Sse_Engine_Shader_Class
        errorText = SseLightingTechnique.MissingEnginePrograms(t)
        If errorText IsNot Nothing Then state = ProgramState.Failed : Return Nothing
        Dim vs = SseLightingTechnique.VertexShaderKey(t)
        Dim ps = SseLightingTechnique.PixelShaderKey(t)
        Dim cpu = SseLightingSource.EffectiveCpuLayout(vs, cpuRoute) <> Fo4CpuRouteLayout.None
        Return Record(_lighting, "lit", (vs, ps, cpu), Function() LightingSpec(vs, ps, cpu), errorText, state)
    End Function

    ''' <summary>The decals' base surface program of lighting technique <paramref name="t"/>'s VS on the draw's route (LightingSurfaceSpec); the
    ''' same answers as LightingProgram.</summary>
    Friend Function LightingSurfaceProgram(t As UInteger, cpuRoute As Boolean, ByRef errorText As String, ByRef state As ProgramState) As Sse_Engine_Shader_Class
        errorText = SseLightingTechnique.MissingEnginePrograms(t)
        If errorText IsNot Nothing Then state = ProgramState.Failed : Return Nothing
        Dim vs = SseLightingTechnique.VertexShaderKey(t)
        Dim cpu = SseLightingSource.EffectiveCpuLayout(vs, cpuRoute) <> Fo4CpuRouteLayout.None
        Return Record(_lightingSurface, "litsurf", (vs, 0UI, cpu), Function() LightingSurfaceSpec(vs, cpu), errorText, state)
    End Function

    ''' <summary>The g5 program of effect technique <paramref name="t"/> (Ola SSE S2 F3.1; SetupTechnique 0x141556840, keys 0x14158DAB0 /
    ''' 0x14158DAC0), on the draw's vertex route. The same answers as LightingProgram (0x141556877 -&gt; 0x141556C22: no record, the pass is
    ''' not drawn).</summary>
    Friend Function EffectProgram(t As UInteger, cpuRoute As Boolean, ByRef errorText As String, ByRef state As ProgramState) As Sse_Engine_Shader_Class
        errorText = SseEffectTechnique.MissingEnginePrograms(t)
        If errorText IsNot Nothing Then state = ProgramState.Failed : Return Nothing
        Dim vs = SseEffectTechnique.VertexShaderKey(t)
        Dim ps = SseEffectTechnique.PixelShaderKey(t)
        Dim cpu = SseEffectSource.EffectiveCpuLayout(vs, cpuRoute) <> Fo4CpuRouteLayout.None
        Return Record(_effect, "eff", (vs, ps, cpu), Function() EffectSpec(vs, ps, cpu), errorText, state)
    End Function

    ''' <summary>The decals' base surface program of effect technique <paramref name="t"/>'s VS on the draw's route (EffectSurfaceSpec); the
    ''' same answers as EffectProgram.</summary>
    Friend Function EffectSurfaceProgram(t As UInteger, cpuRoute As Boolean, ByRef errorText As String, ByRef state As ProgramState) As Sse_Engine_Shader_Class
        errorText = SseEffectTechnique.MissingEnginePrograms(t)
        If errorText IsNot Nothing Then state = ProgramState.Failed : Return Nothing
        Dim vs = SseEffectTechnique.VertexShaderKey(t)
        Dim cpu = SseEffectSource.EffectiveCpuLayout(vs, cpuRoute) <> Fo4CpuRouteLayout.None
        Return Record(_effectSurface, "effsurf", (vs, 0UI, cpu), Function() EffectSurfaceSpec(vs, cpu), errorText, state)
    End Function

    ''' <summary>The remembered build failures forgotten (a gesture's retry, PreviewControl.ForgetProgramFailures).</summary>
    Friend Sub ForgetFailures()
        _utility.Errors.Clear()
        _prepass.Errors.Clear()
        _lighting.Errors.Clear()
        _lightingSurface.Errors.Clear()
        _effect.Errors.Clear()
        _effectSurface.Errors.Clear()
        _imageSpace.Errors.Clear()
    End Sub

    ''' <summary>Every program these programs hold (Fo4DeferredPrograms.All).</summary>
    Friend Function All() As IEnumerable(Of Shader_Base_Class)
        Return _built
    End Function

    ''' <summary>Every program deleted, every request still in the builder let go (the control's Clean, the context current).</summary>
    Friend Sub Dispose()
        For Each p In _built : p.Dispose() : Next
        _built.Clear()
        _utility.Programs.Clear() : _utility.Errors.Clear()
        _prepass.Programs.Clear() : _prepass.Errors.Clear()
        _lighting.Programs.Clear() : _lighting.Errors.Clear()
        _lightingSurface.Programs.Clear() : _lightingSurface.Errors.Clear()
        _effect.Programs.Clear() : _effect.Errors.Clear()
        _effectSurface.Programs.Clear() : _effectSurface.Errors.Clear()
        _imageSpace.Programs.Clear() : _imageSpace.Errors.Clear()
        _requests.AbandonAll()
    End Sub
End Class

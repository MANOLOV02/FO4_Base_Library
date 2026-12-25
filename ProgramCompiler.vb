Option Strict On
Option Explicit On
Imports System.Collections.Concurrent
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Security.Cryptography
Imports System.Text
Imports OpenTK.Graphics.OpenGL4

''' <summary>A program whose stages did not compile or whose link failed (ProgramCompiler.Build): the message names the stage type
''' and carries the driver's log.</summary>
Friend NotInheritable Class ProgramBuildException
    Inherits Exception
    Friend Sub New(message As String)
        MyBase.New(message)
    End Sub
End Class

''' <summary>WHAT A PROGRAM IS BUILT FROM (F9 r2 §1.2 / rev-06): its stages (type and text, in order), the transform-feedback varyings
''' (captured interleaved) and the fragment-shader derivative hint the context compiles it under (GL 4.6 §21.5, table 23.51: DONT_CARE is
''' the initial value). Everything in it is in the program's digest (ProgramCompiler.ProgramDigest); nothing else a link sees is set by
''' the app (the census of F9 r2 §2.1, kept closed by ParityGate program-compiler-single).
''' <para>Every stage's text is kept in its LF form (Gl43.Lf; veredicto F0 r2 adenda 26b, rev-f64 by C): a VB string literal of several lines carries its
''' file's line break (CRLF or LF - with git's core.autocrlf the working tree's class is whoever wrote the file last) into the program's text, and the
''' text is what the stage hashes, the digest, the catalog's and the cache's keys and the compile are made of; here, at the one entry of every build
''' and digest, the text stops depending on it (ParityGate program-text-eol).</para></summary>
Friend Structure ProgramSpec
    Friend ReadOnly Stages As IReadOnlyList(Of (Type As ShaderType, Source As String))
    Friend ReadOnly Varyings As String()
    Friend ReadOnly DerivativeHint As HintMode

    Friend Sub New(stages As IReadOnlyList(Of (Type As ShaderType, Source As String)), Optional varyings As String() = Nothing,
                   Optional derivativeHint As HintMode = HintMode.DontCare)
        Dim comoVienen = False
#If DEBUG Then
        ' GATE (ParityGate program-text-eol, subject mutant): the texts kept as the sources left them
        comoVienen = Fo4GBufferConstants.GateMutantOn("program-text-eol-raw")
#End If
        Me.Stages = If(comoVienen OrElse stages Is Nothing, stages,
                       stages.Select(Function(s) (Type:=s.Type, Source:=If(s.Source Is Nothing, Nothing, Gl43.Lf(s.Source)))).ToArray())
        Me.Varyings = varyings
        Me.DerivativeHint = derivativeHint
    End Sub
End Structure

''' <summary>THE ONE OWNER OF BUILDING A GL PROGRAM (S0-A, user decision P2 of 29-oct-2026). Every program of the library and of its
''' tools is built here (Shader_Base_Class, FaceTintCompositor, TextOverlayRenderer, the ShadowGate harnesses); nothing else calls
''' glCreateShader / glCompileShader / glLinkProgram / glProgramBinary (ParityGate program-compiler-single).
''' <para>A BUILD: the stages' texts, in order, with their types (each text checked in Debug, Gl43.CheckShaderText) and the
''' transform-feedback varyings. With the context's program binary cache usable (it lists binary formats), the program's entry
''' (ProgramBinaryCache) is loaded with glProgramBinary and its LINK_STATUS checked: linked = done; refused = the entry deleted and
''' the program compiled. Compiled: each stage's shader object is the context's for that text (one compile per text per context,
''' OpenGL 4.6 7.3: a shader object may be attached to any number of programs), every new stage is compiled before the link and the
''' compile and link status are asked only after the link (no stage waits on another's status: the driver may overlap them), then
''' the binary is stored (PROGRAM_BINARY_RETRIEVABLE_HINT set before the link, OpenGL 4.6 7.5).</para>
''' <para>PER CONTEXT: the cache identity, the binary formats and the stage objects live with the context that made them -
''' InitContext / ReleaseContext, called by Gl43's (every context of the app is a PreviewControl's: Gl43.InitContext in OnLoad,
''' Gl43.ReleaseContext in Clean). A build in a context Gl43 did not initialise throws.</para></summary>
Friend NotInheritable Class ProgramCompiler

    Private Sub New()
    End Sub

    ''' <summary>The name a G-buffer record's variant without early tests is requested under (F9: Fo4DeferredPrograms.GBufferProgram's
    ''' unit); in Debug, the name GateBuildingSlot takes while it is built (S0 fase 7d), so GateFailStageSlot can make that variant's
    ''' fragment fail while its record compiles - the case that orphaned the record (ShadowGate --program-abort). It is not a program
    ''' slot: "*" (the first slot that compiles a fragment) never takes it, only its own name does.</summary>
    Friend Const GateEarlyZVariantSlot As String = "FO4 G-buffer record without early tests"

    ''' <summary>A stage's shader object in its context: compiled once, its status asked once (Nothing = not asked yet).</summary>
    Friend NotInheritable Class StageObject
        Friend Id As Integer
        Friend Type As ShaderType
        Friend Compiled As Boolean?
        Friend Log As String
    End Class

    ''' <summary>What a context holds for building: its cache identity (driver and build of the app), the binary formats it lists, its
    ''' stage objects by (type, SHA-256 of the text).</summary>
    Friend NotInheritable Class ContextState
        Friend Identity As ProgramBinaryCache.CacheIdentity
        Friend ReadOnly Formats As New HashSet(Of Integer)
        Friend ReadOnly Stages As New Dictionary(Of String, StageObject)(StringComparer.Ordinal)
    End Class

    Private Shared ReadOnly _contexts As New ConcurrentDictionary(Of IntPtr, ContextState)()

#If DEBUG Then
    ''' <summary>GATE ONLY (ShadowGate --program-cache): the context lists no binary formats (GL_NUM_PROGRAM_BINARY_FORMATS = 0) - the
    ''' case of a driver without program binaries, on this one.</summary>
    Friend Shared GateNoBinaryFormats As Boolean = False
    ''' <summary>GATE ONLY: the programs Build returned in this process (cache or compile).</summary>
    Friend Shared GateBuilds As Integer
    ''' <summary>GATE ONLY (ShadowGate --program-first-frame): every program Build returned, with its build time and whether it came
    ''' from the cache.</summary>
    Friend Shared ReadOnly GateBuildLog As New List(Of (Program As Integer, Ms As Double, Hit As Boolean))
    ''' <summary>GATE ONLY (shadows v3 §13.1, the D4 instrument of ShadowGate --sse-s3-scenes): the GL name of every program Build returned
    ''' -> its digest (ProgramDigest, hex: the key the catalog's manifest lists), the last program to hold that name. A GL name changes between
    ''' runs (F0, impl\f0\out\d4: 29, 30, 35, 52 / 54); the digest is the program's identity across runs (rev-f06).</summary>
    Friend Shared ReadOnly GateProgramDigests As New ConcurrentDictionary(Of Integer, String)()
    ''' <summary>GATE ONLY (ShadowGate --program-abort): the name of the program slot (LazyProgram.Name) whose build fails, as a build
    ''' that does not compile would; Nothing = none.</summary>
    Friend Shared GateFailSlot As String = Nothing

    ''' <summary>DEBUG ONLY - A REAL COMPILE FAILURE, ONCE (S0 fase 7c rev-10): the name of the program slot (LazyProgram.Name; "*" = the
    ''' first slot that compiles a fragment) whose FRAGMENT stage is handed to glCompileShader broken (an #error line after its
    ''' #version line) the first time it is compiled; the stage object is kept under its real text's key, as a transient driver failure of
    ''' that text would leave it. Fires once per process (GateFailStageFired), then every compile is the real one. Set by ShadowGate
    ''' --program-abort, or in the apps (Debug build) from the environment variable FO4_DEBUG_FAIL_STAGE_ONCE (the slot's name or "*")
    ''' through PreviewControl.DebugFailStageOnceFromEnvironment, which only Wardrobe Manager and NPC Manager call at their start (S0
    ''' fase 7d: the library does not read the environment, so no harness - ShadowGate, the other gates, a run outside the battery - is
    ''' ever turned on by it): the program error card shows with its Retry button, and Retry compiles the stage again and draws the frame. Until it fires, the
    ''' slot it waits for is built without the program binary cache (Build), so it fires with a warm cache too.</summary>
    Friend Shared GateFailStageSlot As String = Nothing
    ''' <summary>DEBUG ONLY: the one-shot failure waits for the slot being built on this thread (not fired yet).</summary>
    Private Shared Function GateFailStagePending() As Boolean
        Return Not GateFailStageFired AndAlso GateFailStageSlot IsNot Nothing AndAlso GateBuildingSlot IsNot Nothing AndAlso
               ((GateFailStageSlot = "*" AndAlso GateBuildingSlot <> GateEarlyZVariantSlot) OrElse
                String.Equals(GateFailStageSlot, GateBuildingSlot, StringComparison.Ordinal))
    End Function
    ''' <summary>DEBUG ONLY: GateFailStageSlot already fired.</summary>
    Friend Shared GateFailStageFired As Boolean
    ''' <summary>DEBUG ONLY: the glCompileShader calls of this process (StageOf).</summary>
    Friend Shared GateShaderCompiles As Integer
    ''' <summary>DEBUG ONLY: the slot whose program is being built on this thread (LazyProgram.GetProgram sets it around its build).</summary>
    <ThreadStatic> Friend Shared GateBuildingSlot As String
#End If

    ''' <summary>The current context <paramref name="ctx"/> starts (Gl43.InitContext): its identity (the driver's four strings and the
    ''' two values of its creation a link sees, CONTEXT_FLAGS and CONTEXT_PROFILE_MASK, fixed for the context's life) and binary formats
    ''' are read.</summary>
    Friend Shared Sub InitContext(ctx As IntPtr)
        Dim st As New ContextState With {.Identity = ReadIdentity()}
        Dim n = GL.GetInteger(GetPName.NumProgramBinaryFormats)
        If n > 0 Then
            Dim formats(n - 1) As Integer
            GL.GetInteger(GetPName.ProgramBinaryFormats, formats)
            For Each f In formats : st.Formats.Add(f) : Next
        End If
        _contexts(ctx) = st
    End Sub

    ''' <summary>The identity of the current context (InitContext; F9's hidden builder context compares its own with its control's).</summary>
    Friend Shared Function ReadIdentity() As ProgramBinaryCache.CacheIdentity
        Return New ProgramBinaryCache.CacheIdentity With {
            .Vendor = GL.GetString(StringName.Vendor), .Renderer = GL.GetString(StringName.Renderer),
            .Version = GL.GetString(StringName.Version), .GlslVersion = GL.GetString(StringName.ShadingLanguageVersion),
            .ContextFlags = GL.GetInteger(GetPName.ContextFlags), .ProfileMask = GL.GetInteger(CType(&H9126, GetPName))}
    End Function

    ''' <summary>Context <paramref name="ctx"/> is released (Gl43.ReleaseContext): its state forgotten, its stage objects deleted when
    ''' <paramref name="deleteObjects"/> (the context alive and current; otherwise they go with the context).</summary>
    Friend Shared Sub ReleaseContext(ctx As IntPtr, deleteObjects As Boolean)
        Dim st As ContextState = Nothing
        If Not _contexts.TryRemove(ctx, st) Then Return
        If deleteObjects Then DeleteStages(st)
    End Sub

    ''' <summary>THE RETRY OF THE STAGES (S0 fase 7c rev-10): a stage that did not compile is remembered by its object here
    ''' (StageObject.Compiled False) - CompileAndLink throws for it before any compile -, so a gesture's retry
    ''' (PreviewControl.ForgetProgramFailures: Retry, a reload, a change of game) deletes from the current context every stage object
    ''' whose compile failed (glDeleteShader) and forgets it: the next build of its text calls glCompileShader again. The stages that
    ''' compiled are kept (one compile per text per context). Nothing when the current context was not initialised. A failure is
    ''' remembered in one place for the user: the slot (LazyProgram), which the same gesture releases.</summary>
    Friend Shared Sub ForgetFailedStages()
        Dim st As ContextState = Nothing
        If Not _contexts.TryGetValue(Gl43.CurrentContext(), st) Then Return
#If DEBUG Then
        ' GATE (ShadowGate --program-abort, subject mutant): the failed stages kept (the defect of rev-10: a transient compile failure
        ' stays until the process ends).
        If Fo4GBufferConstants.GateMutantOn("program-retry-keeps-failed-stages") Then Return
#End If
        For Each kv In st.Stages.Where(Function(x) x.Value.Compiled.HasValue AndAlso Not x.Value.Compiled.Value).ToList()
            GL.DeleteShader(kv.Value.Id)
            st.Stages.Remove(kv.Key)
        Next
    End Sub

#If DEBUG Then
    ''' <summary>GATE ONLY (ShadowGate --program-census: one block at a time, its stages released with its programs; --program-cache's
    ''' warm phase): deletes the current context's stage objects. Debug only (S0 fase 7 rev-07: no Release caller).</summary>
    Friend Shared Sub ReleaseStages()
        DeleteStages(Current())
    End Sub

    ''' <summary>GATE ONLY: the current context's stage objects (ShadowGate --program-census reads it after ReleaseStages: 0).</summary>
    Friend Shared Function StageCount() As Integer
        Return Current().Stages.Count
    End Function
#End If

    Private Shared Sub DeleteStages(st As ContextState)
        For Each s In st.Stages.Values
            GL.DeleteShader(s.Id)
        Next
        st.Stages.Clear()
    End Sub

    Private Shared Function Current() As ContextState
        Dim st As ContextState = Nothing
        If Not _contexts.TryGetValue(Gl43.CurrentContext(), st) Then
            Throw New InvalidOperationException("ProgramCompiler: the current GL context was not initialised (Gl43.InitContext)")
        End If
        Return st
    End Function

    ''' <summary>The context can keep program binaries: it lists at least one binary format (none = the cache is off and every program
    ''' is compiled, on any card).</summary>
    Private Shared Function CacheUsable(st As ContextState) As Boolean
        Dim n = st.Formats.Count
#If DEBUG Then
        If GateNoBinaryFormats Then
            n = 0
            ' GATE (ShadowGate --program-cache, subject mutant): the "no formats, no cache" rule gone.
            If Fo4GBufferConstants.GateMutantOn("program-cache-ignore-no-formats") Then n = st.Formats.Count
        End If
#End If
        Return n > 0
    End Function

    ''' <summary>A compute program (one stage).</summary>
    Friend Shared Function BuildCompute(compute As String) As Integer
        Return Build({(ShaderType.ComputeShader, compute)})
    End Function

    ''' <summary>A vertex + fragment program.</summary>
    Friend Shared Function Build(vertex As String, fragment As String) As Integer
        Return Build({(ShaderType.VertexShader, vertex), (ShaderType.FragmentShader, fragment)})
    End Function

    ''' <summary>Builds the program of <paramref name="stages"/> (in order) capturing <paramref name="varyings"/> by transform feedback,
    ''' interleaved (OpenGL 4.6 11.1.2.1: declared before the link); returns the linked program. A stage that does not compile or a
    ''' link that fails throws ProgramBuildException with the driver's log, the program deleted.</summary>
    Friend Shared Function Build(stages As IReadOnlyList(Of (Type As ShaderType, Source As String)), Optional varyings As String() = Nothing) As Integer
        Return Build(New ProgramSpec(stages, varyings))
    End Function

    ''' <summary>Builds the program of <paramref name="spec"/> in the current context (see the other overload): from the program binary cache, else
    ''' compiled and linked - PreparedBuild's steps one after the other. The context's FRAGMENT_SHADER_DERIVATIVE_HINT is the spec's: in Debug a
    ''' different one throws (F9 r8 rev-06: a caller that changes the hint with GL.Hint states it in its spec).</summary>
    Friend Shared Function Build(spec As ProgramSpec) As Integer
        Dim p = Prepare(spec)
        Dim program = p.FromCache()
        Return If(program <> 0, program, p.Compile())
    End Function

    ''' <summary>The build of <paramref name="spec"/> in the current context, nothing built yet: its texts checked and its digest taken.</summary>
    Friend Shared Function Prepare(spec As ProgramSpec) As PreparedBuild
        Return New PreparedBuild(spec, Current())
    End Function

    ''' <summary>ONE BUILD IN ITS STEPS, for who has to know whether it compiles before it does (ProgramBuilder.Worker: the "Compiling shaders"
    ''' card counts the programs that compile, and only them): Prepare, <see cref="FromCache"/> (0 = not there, refused by the driver, or no
    ''' usable cache), <see cref="Compile"/>. All on the context that prepared it.</summary>
    Friend NotInheritable Class PreparedBuild
        Private ReadOnly _spec As ProgramSpec
        Private ReadOnly _st As ContextState
        Private ReadOnly _stages As IReadOnlyList(Of (Type As ShaderType, Source As String))
        Private ReadOnly _hashes As Byte()()
        Private ReadOnly _digest As Byte()
        Private ReadOnly _useCache As Boolean
        Private ReadOnly _key As Byte()
#If DEBUG Then
        ''' <summary>The build's own time: its steps, without what its thread did between them.</summary>
        Private ReadOnly _reloj As New Stopwatch()
#End If

        ''' <summary>ProgramCompiler.ProgramDigest of the spec, hex: two builds of one digest are the same program.</summary>
        Friend ReadOnly Property Digest As String
            Get
                Return Convert.ToHexString(_digest)
            End Get
        End Property

        Friend Sub New(spec As ProgramSpec, st As ContextState)
            _spec = spec
            _st = st
            _stages = spec.Stages
#If DEBUG Then
            CheckHint()
            _reloj.Start()
            ' GATE (F9 rev-20, ShadowGate --exit-during-first-frame): the run's salt in every stage (GateSalt).
            If GateSalt IsNot Nothing Then _stages = _stages.Select(Function(x) (x.Type, Salted(x.Source))).ToList()
            ' GATE (shadows v3 adenda 11 rev-f41, the facet census): the census's writer in place of the facet gradient's (AppShadowGlsl.GateFacetCensusText).
            If AppShadowGlsl.GateFacetCensus Then _stages = _stages.Select(Function(x) (x.Type, AppShadowGlsl.GateFacetCensusText(x.Source))).ToList()
#End If
            For Each s In _stages
                Gl43.CheckShaderText(s.Source)
            Next
            _hashes = _stages.Select(Function(s) SHA256.HashData(Encoding.UTF8.GetBytes(s.Source))).ToArray()
            _digest = ProgramDigest(_stages, _hashes, spec.Varyings, spec.DerivativeHint)
#If DEBUG Then
            ' F9 r3 rev-08: the one check of the catalog's domain - a program outside the installed manifest is counted and logged, never cut.
            ProgramCatalog.NoteBuilt(_digest, _hashes, GateBuildingSlot)
#End If
            _useCache = CacheUsable(st)
#If DEBUG Then
            ' The one-shot compile failure (GateFailStageSlot) needs a compile: the slot it waits for is built without the cache until it fires
            ' (in the app the cache is warm after the first run, and a hit compiles nothing).
            If GateFailStagePending() Then _useCache = False
            ' veredicto F0 r2 adenda 26 rev-f65: a harness's program (a stage text a harness declared, the same test as ProgramCatalog.NoteBuilt) is not the
            ' app's - it is compiled, never loaded from or stored in the program binary cache (in Release no harness text exists)
            ' (ShadowGate --program-cache [harness-not-cached], subject mutant harness-in-cache: el programa del arnes entra a la cache)
            If Gl43.GateAnyHarnessText(_hashes) AndAlso Not Fo4GBufferConstants.GateMutantOn("harness-in-cache") Then _useCache = False
#End If
            If _useCache Then _key = ProgramKey(st.Identity, _digest)
#If DEBUG Then
            _reloj.Stop()
#End If
        End Sub

#If DEBUG Then
        Private Sub CheckHint()
            Dim hint = CType(GL.GetInteger(GetPName.FragmentShaderDerivativeHint), HintMode)
            If hint <> _spec.DerivativeHint Then
                Throw New InvalidOperationException($"ProgramCompiler: the context's fragment-shader derivative hint is {hint}, the spec's {_spec.DerivativeHint}")
            End If
        End Sub
#End If

        ''' <summary>The program loaded from the program binary cache, or 0: nothing valid stored for it, a binary the driver refused, or no cache for
        ''' this build. It never compiles.</summary>
        Friend Function FromCache() As Integer
            If Not _useCache Then Return 0
#If DEBUG Then
            _reloj.Start()
            Try
                Dim program = LoadStored()
                If program <> 0 Then CountBuild(program, _reloj.Elapsed.TotalMilliseconds, True, _digest)
                Return program
            Finally
                _reloj.Stop()
            End Try
#Else
            Return LoadStored()
#End If
        End Function

        Private Function LoadStored() As Integer
            Dim fmt As Integer, bin As Byte() = Nothing
            If Not ProgramBinaryCache.TryLoad(_key, _st.Identity, _st.Formats, fmt, bin) Then Return 0
            Dim loaded = GL.CreateProgram()
            Dim pin = GCHandle.Alloc(bin, GCHandleType.Pinned)
            Try
                GL.ProgramBinary(loaded, CType(fmt, BinaryFormat), pin.AddrOfPinnedObject(), bin.Length)
            Finally
                pin.Free()
            End Try
            Dim ok As Integer
            GL.GetProgram(loaded, GetProgramParameterName.LinkStatus, ok)
#If DEBUG Then
            ' GATE (ShadowGate --program-cache, subject mutant): the binary's LINK_STATUS not checked.
            If Fo4GBufferConstants.GateMutantOn("program-cache-skip-link-check") Then ok = 1
#End If
            If ok = 0 Then
                GL.DeleteProgram(loaded)
                ProgramBinaryCache.Refused(_key, _st.Identity)
                Return 0
            End If
            ProgramBinaryCache.Accepted()
            Return loaded
        End Function

        ''' <summary>The program compiled and linked from its texts, and stored in the cache. A stage that does not compile or a link that fails
        ''' throws ProgramBuildException.</summary>
        Friend Function Compile() As Integer
#If DEBUG Then
            CheckHint()
            _reloj.Start()
#End If
            Dim program = CompileAndLink(_st, _stages, _hashes, _spec.Varyings, _useCache)
            If _useCache Then
                Dim b = ProgramBinaryOf(program)
                If b.Complete Then ProgramBinaryCache.Store(_key, _st.Identity, CInt(b.Format), b.Bytes)
            End If
#If DEBUG Then
            CountBuild(program, _reloj.Elapsed.TotalMilliseconds, False, _digest)
#End If
            Return program
        End Function
    End Class

    ''' <summary>The driver's binary of a linked <paramref name="program"/> (glGetProgramBinary, OpenGL 4.6 7.5): PROGRAM_BINARY_LENGTH
    ''' bytes asked, the bytes the driver wrote returned (Nothing when the length is 0) with their format; Complete = it wrote all the
    ''' length it declared (the only binary the cache stores). The one read of a program binary (ParityGate program-compiler-single):
    ''' Build's cache and the D4 instrument (GateProgramBinary).</summary>
    Private Shared Function ProgramBinaryOf(program As Integer) As (Format As BinaryFormat, Bytes As Byte(), Complete As Boolean)
        Dim length As Integer
        GL.GetProgram(program, GetProgramParameterName.ProgramBinaryLength, length)
        If length <= 0 Then Return (CType(0, BinaryFormat), Nothing, False)
        Dim bin(length - 1) As Byte
        Dim written As Integer, fmt As BinaryFormat
        GL.GetProgramBinary(program, length, written, fmt, bin)
        If written < length Then Array.Resize(bin, Math.Max(written, 0))
        Return (fmt, bin, written = length)
    End Function

#If DEBUG Then
    ''' <summary>GATE ONLY (shadows v3 §13.1, the D4 instrument of ShadowGate --sse-s3-scenes, SseS3Scenes.InstrumentoD4): the driver's
    ''' binary of <paramref name="program"/> as ProgramBinaryOf reads it (Bytes Nothing or empty = none written).</summary>
    Friend Shared Function GateProgramBinary(program As Integer) As (Format As BinaryFormat, Bytes As Byte())
        Dim b = ProgramBinaryOf(program)
        Return (b.Format, b.Bytes)
    End Function
#End If

    ''' <summary>Compiles <paramref name="source"/> as a stage of type <paramref name="type"/> in the current context (the context's
    ''' object for that text) and returns its compile log when it does not compile, Nothing when it does (ShadowGate's per-stage
    ''' census of the transcribed records: which stage of a program fails). The text is taken in its LF form (Gl43.Lf), as ProgramSpec takes every
    ''' stage's (veredicto F0 r2 adenda 26b): the stage object is the one a build of the same text uses.</summary>
    Friend Shared Function StageError(type As ShaderType, source As String) As String
#If DEBUG Then
        Dim crudo = source
#End If
        source = Gl43.Lf(source)
#If DEBUG Then
        ' GATE (ShadowGate --program-cache [stage-error-eol], subject mutant): el texto tal como vino (sin la forma LF)
        If Fo4GBufferConstants.GateMutantOn("stage-error-raw") Then source = crudo
#End If
        Dim st = Current()
        Gl43.CheckShaderText(source)
        Dim s = StageOf(st, type, source, SHA256.HashData(Encoding.UTF8.GetBytes(source)))
        AskStatus(s)
        Return If(s.Compiled.Value, Nothing, s.Log)
    End Function

    ''' <summary>THE PROGRAM'S DIGEST (F9 r2 §3 / r3 rev-17, the first level of the key and what the manifest ProgramCatalog.keys lists):
    ''' SHA-256 of each stage's type and text hash in order, the varyings in order and their mode, the derivative hint and the
    ''' retrievable hint (1: set before every cached link, OpenGL 4.6 7.5). Independent of the context.</summary>
    Friend Shared Function ProgramDigest(stages As IReadOnlyList(Of (Type As ShaderType, Source As String)), hashes As Byte()(),
                                         varyings As String(), derivativeHint As HintMode) As Byte()
        Dim hint = CInt(derivativeHint)
#If DEBUG Then
        ' GATE (ShadowGate --program-cache, subject mutant): the derivative hint out of the digest (a program built under another hint
        ' would load this one's binary).
        If Fo4GBufferConstants.GateMutantOn("hint-not-in-key") Then hint = 0
#End If
        Using ms As New MemoryStream()
            Using w As New BinaryWriter(ms, Encoding.UTF8, leaveOpen:=True)
                w.Write(stages.Count)
                For i = 0 To stages.Count - 1
                    w.Write(CInt(stages(i).Type))
                    w.Write(hashes(i))
                Next
                If varyings Is Nothing Then
                    w.Write(-1)
                Else
                    w.Write(varyings.Length)
                    For Each v In varyings : w.Write(v) : Next
                    w.Write(CInt(TransformFeedbackMode.InterleavedAttribs))
                End If
                w.Write(hint)
                w.Write(1)
            End Using
            Return SHA256.HashData(ms.ToArray())
        End Using
    End Function

    ''' <summary>The digest of <paramref name="spec"/> (its texts hashed here).</summary>
    Friend Shared Function ProgramDigest(spec As ProgramSpec) As Byte()
        Dim hashes = spec.Stages.Select(Function(s) SHA256.HashData(Encoding.UTF8.GetBytes(s.Source))).ToArray()
        Return ProgramDigest(spec.Stages, hashes, spec.Varyings, spec.DerivativeHint)
    End Function

    ''' <summary>The cache key of a program (ProgramBinaryCache): SHA-256 of FormatVersion, the identity (the driver's four strings and the
    ''' context's flags and profile) and the program's digest.</summary>
    Friend Shared Function ProgramKey(id As ProgramBinaryCache.CacheIdentity, digest As Byte()) As Byte()
        Dim version = If(id.Version, "")
        Dim flags = id.ContextFlags, profile = id.ProfileMask
#If DEBUG Then
        ' GATE (ShadowGate --program-cache, subject mutants): a field out of the key (and of the identity check).
        If Fo4GBufferConstants.GateMutantOn("program-cache-key-no-version") Then version = ""
        If Fo4GBufferConstants.GateMutantOn("program-cache-key-no-context-flags") Then flags = 0
        If Fo4GBufferConstants.GateMutantOn("program-cache-key-no-profile") Then profile = 0
#End If
        Using ms As New MemoryStream()
            Using w As New BinaryWriter(ms, Encoding.UTF8, leaveOpen:=True)
                w.Write(ProgramBinaryCache.FormatVersion)
                w.Write(If(id.Vendor, ""))
                w.Write(If(id.Renderer, ""))
                w.Write(version)
                w.Write(If(id.GlslVersion, ""))
                w.Write(flags)
                w.Write(profile)
                w.Write(digest)
            End Using
            Return SHA256.HashData(ms.ToArray())
        End Using
    End Function

    ''' <summary>The context's shader object of a stage text: created and compiled on its first use (its status not asked).</summary>
    Private Shared Function StageOf(st As ContextState, type As ShaderType, source As String, hash As Byte()) As StageObject
        Dim k = CInt(type).ToString(Globalization.CultureInfo.InvariantCulture) & ":" & Convert.ToHexString(hash)
        Dim s As StageObject = Nothing
        If st.Stages.TryGetValue(k, s) Then Return s
        s = New StageObject With {.Id = GL.CreateShader(type), .Type = type}
        Dim text = source
#If DEBUG Then
        Threading.Interlocked.Increment(GateShaderCompiles)
        If type = ShaderType.FragmentShader AndAlso GateFailStagePending() Then
            GateFailStageFired = True
            ' after the #version line (GLSL 4.30 3.3: #version must come before anything but comments and white space)
            Dim eol = source.IndexOf(ChrW(10), Math.Max(0, source.IndexOf("#version", StringComparison.Ordinal)))
            text = Gl43.GateHarnessText("rev-10 stage made to fail once", source.Insert(eol + 1, "#error stage made to fail once (FO4_DEBUG_FAIL_STAGE_ONCE / gate --program-abort)" & ChrW(10)))
        End If
#End If
        Gl43.ShaderSource(s.Id, text)
        GL.CompileShader(s.Id)
        st.Stages(k) = s
        Return s
    End Function

    ''' <summary>The stage's compile status and, when it failed, its log (asked once).</summary>
    Private Shared Sub AskStatus(s As StageObject)
        If s.Compiled.HasValue Then Return
        Dim ok As Integer
        GL.GetShader(s.Id, ShaderParameter.CompileStatus, ok)
        s.Compiled = ok <> 0
        If ok = 0 Then s.Log = GL.GetShaderInfoLog(s.Id)
    End Sub

    ''' <summary>The program compiled from its texts: every new stage compiled, a stage already known not to compile throws before the
    ''' link; then the link; then the statuses (the first stage in order that did not compile, else the link).</summary>
    Private Shared Function CompileAndLink(st As ContextState, stages As IReadOnlyList(Of (Type As ShaderType, Source As String)),
                                           hashes As Byte()(), varyings As String(), retrievable As Boolean) As Integer
        Dim objs As New List(Of StageObject)(stages.Count)
        For i = 0 To stages.Count - 1
            objs.Add(StageOf(st, stages(i).Type, stages(i).Source, hashes(i)))
        Next
        Dim known = objs.FirstOrDefault(Function(o) o.Compiled.HasValue AndAlso Not o.Compiled.Value)
        If known IsNot Nothing Then Throw New ProgramBuildException($"Error compiling {known.Type}: {known.Log}")
        Dim program = GL.CreateProgram()
        If retrievable Then GL.ProgramParameter(program, ProgramParameterName.ProgramBinaryRetrievableHint, 1)
        For Each o In objs : GL.AttachShader(program, o.Id) : Next
        If varyings IsNot Nothing Then GL.TransformFeedbackVaryings(program, varyings.Length, varyings, TransformFeedbackMode.InterleavedAttribs)
        GL.LinkProgram(program)
        For Each o In objs : AskStatus(o) : Next
        Dim failed = objs.FirstOrDefault(Function(o) Not o.Compiled.Value)
        Dim linkOk As Integer
        If failed Is Nothing Then GL.GetProgram(program, GetProgramParameterName.LinkStatus, linkOk)
        Dim linkLog = If(failed Is Nothing AndAlso linkOk = 0, GL.GetProgramInfoLog(program), Nothing)
        For Each o In objs : GL.DetachShader(program, o.Id) : Next
        If failed IsNot Nothing Then
            GL.DeleteProgram(program)
            Throw New ProgramBuildException($"Error compiling {failed.Type}: {failed.Log}")
        End If
        If linkOk = 0 Then
            GL.DeleteProgram(program)
            Throw New ProgramBuildException($"Shader program link error: {linkLog}")
        End If
        Return program
    End Function

#If DEBUG Then
    Private Shared Sub CountBuild(program As Integer, ms As Double, hit As Boolean, digest As Byte())
        Threading.Interlocked.Increment(GateBuilds)
        SyncLock GateBuildLog
            GateBuildLog.Add((program, ms, hit))
        End SyncLock
        GateProgramDigests(program) = Convert.ToHexString(digest)
        GateBuildNote?.Invoke($"build {If(GateBuildingSlot, "(record)")}: {ms:F0} ms{If(hit, " (cache hit)", "")}")
    End Sub

    ''' <summary>GATE ONLY (F9 rev-20, ShadowGate --exit-during-first-frame): a GUID per run; Nothing = off. Every stage text Build gets
    ''' carries "// harness salt GUID" after its #version line (Salted), declared with Gl43.GateHarnessText.</summary>
    Friend Shared GateSalt As String = Nothing
    ''' <summary>GATE ONLY (F9 rev-20): told of every Build (slot name or "(record)", milliseconds, cache hit), on the thread that built it.</summary>
    Friend Shared GateBuildNote As Action(Of String) = Nothing

    Private Shared Function Salted(source As String) As String
        Dim v = source.IndexOf("#version", StringComparison.Ordinal)
        Dim eol = source.IndexOf(ChrW(10), Math.Max(0, v))
        If v < 0 OrElse eol < 0 Then Return source
        Return Gl43.GateHarnessText("F9 rev-20 harness salt", source.Insert(eol + 1, "// harness salt " & GateSalt & ChrW(10)))
    End Function
#End If

End Class

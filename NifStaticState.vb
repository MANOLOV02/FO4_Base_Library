Option Strict On
Option Explicit On

Imports System.Runtime.CompilerServices
Imports NiflySharp
Imports NiflySharp.Blocks

''' <summary>propuesta_rendimiento_nif.md / propuesta_ambito_contra_sede.md (pre-S7; revisor diseno_ambito_contra_sede_r1.md: THE SCOPE PER OPERATION): the state of a NIF
''' that depends only on the file, made ONCE per operation in which the NIF is not edited - a load, a frame, a gate's query - and read by every question of that
''' operation; dropped when the operation closes. No data outlives its scope, so nothing has to be told of an edit: an edit between two queries always falls in
''' another scope (correct by construction, for every writer present and future).
''' <list type="bullet">
''' <item>A pass takes its state when it opens (<see cref="Ambito"/> on one thread, <see cref="AmbitoDeVariosHilos"/> for a pass whose walks run in parallel:
''' its tree made on the calling thread, before the threads, rni-04) and its readers read that one (<see cref="De"/>). Outside any scope <see cref="De"/>
''' makes a state for that one call (as NifLinkLaw.Arbol made a Link before), counted in Debug with the place that asked (<see cref="GateTomarSueltos"/>):
''' an entry point without its scope is a cost, never a wrong answer.</item>
''' <item>Its parts are made the first time one is read, each once (the parts of the whole file a Lazy of its own, ExecutionAndPublication; the answers per
''' shape and per object in the scope's storage by block index, <see cref="Almacen"/>, published with Interlocked: however many threads of the pass ask): the
''' engine's tree with its index of the blocks (<see cref="Tree"/>), the controllers by the block they write (<see cref="ControllersByTarget"/>), the model's
''' own graph at rest (<see cref="ModelRest"/>), the visibility the NiVisControllers write at rest, per object asked (<see cref="VisibleAtRest"/>), whether the
''' file has something to show (<see cref="SomethingToShow"/>), whether its graph leaves a loose piece empty (<see cref="GraphLeavesLooseEmpty"/>), the
''' shapes the graph turns off (<see cref="TurnedOffByGraph"/>) and, per shape and material instance, the binding of T2 and «hidden for the engine»
''' (<see cref="Material"/>, av-03: once per shape in the scope however often the frame asks). At rest only (§3.10); the readings of the own graph are an
''' argument (SseOwnGraphLaw.GraphReading), never the thread's state.</item>
''' </list></summary>
Public NotInheritable Class NifStaticState

    ''' <summary>The NIF this state is of.</summary>
    Public ReadOnly Archivo As NifFile

    Private ReadOnly _almacen As Lazy(Of Almacen)
    Private ReadOnly _controllers As Lazy(Of Dictionary(Of NiObject, List(Of NiTimeController)))
    Private _model As Lazy(Of SseOwnGraphLaw.ModelRest)
    ''' <summary>SomethingToShow per game and reading (Ranura): 0 = not asked yet in the scope, 1 = no, 2 = yes.</summary>
    Private _algo As Integer()
    Private _leavesEmpty As Lazy(Of Boolean)
    Private _turnedOff As Lazy(Of HashSet(Of INiShape))
    Private ReadOnly _byProperty As Lazy(Of Dictionary(Of INiShader, List(Of INiShape)))

    Private Shared Function Una(Of T)(f As Func(Of T)) As Lazy(Of T)
        Return New Lazy(Of T)(f, Threading.LazyThreadSafetyMode.ExecutionAndPublication)
    End Function

    ''' <summary>A part of THIS state, made with this state pinned on the thread while it is made (EnEste): every question its builder asks of the NIF (through
    ''' the laws, De) reads this same state - so a state made outside every scope, for one call, makes each part once, never a new state per nested question.</summary>
    Private Function Parte(Of T)(f As Func(Of T)) As Lazy(Of T)
        Return Una(Function() EnEste(f))
    End Function

    Private Function EnEste(Of T)(f As Func(Of T)) As T
        Using Fijar()
            Return f()
        End Using
    End Function

    ''' <summary>Pins this state on the thread while a part or an answer of it is made (Using; Nothing when the thread already reads it): a scope of this thread
    ''' over the NIF, or the open scope over several threads that holds this state - else a scope over this state alone (a state of one call, De).</summary>
    Private Function Fijar() As IDisposable
        If _pasada IsNot Nothing AndAlso _pasada.ContainsKey(Archivo) Then Return Nothing           ' a scope of this thread already reads a state of the NIF
        Dim c As NifStaticState = Nothing
        If _compartidas.TryGetValue(Archivo, c) AndAlso c Is Me Then Return Nothing           ' De answers this one on every thread of the open scope
        Return Ambito(Archivo, Me)
    End Function

    ''' <summary>The storage of a scope's state of a NIF (revisor ambito_contra_sede r1: reuse MEMORY, never DATA), by block index of its tree: the tree, and per
    ''' block the answers the scope made of VisibleAtRest and of Material. Given back EMPTY when the last scope of the state closes (Soltar), and taken by the
    ''' next scope of the NIF, which writes its tree whole again (NifLinkLaw.Link into it): nothing of a scope reaches the next.</summary>
    Private NotInheritable Class Almacen
        Friend Arbol As LinkedTree
        ''' <summary>VisibleAtRest, four per block (game x reading, Ranura): 0 = not asked yet, 1 = Nothing, 2 = hidden, 3 = shown.</summary>
        Friend Visibles As Integer()
        ''' <summary>Material, per block: the states made for that shape, one per material instance asked (MaterialState.Siguiente).</summary>
        Friend Materiales As MaterialState()
    End Class

    ''' <summary>The host starts an operation that reads files without opening a NIF (Export Model): the behavior graphs kept look at their files again (SseOwnGraphLaw.FilesMayHaveChanged).</summary>
    Public Shared Sub FilesMayHaveChanged()
        SseOwnGraphLaw.FilesMayHaveChanged()
    End Sub

    ''' <summary>The slot of a game and a reading the scope resolved (Always or Never, Resolver) among the four of a block or of the file.</summary>
    Private Shared Function Ranura(isSse As Boolean, r As SseOwnGraphLaw.GraphReading) As Integer
        Return If(isSse, 2, 0) + If(r = SseOwnGraphLaw.GraphReading.Always, 1, 0)
    End Function

    Private Sub New(nif As NifFile)
        Archivo = nif
        Dim manolo = TryCast(nif, Nifcontent_Class_Manolo)
        _almacen = Parte(Function() TomarAlmacen(nif))
        _controllers = Parte(Function() If(manolo Is Nothing, New Dictionary(Of NiObject, List(Of NiTimeController))(ReferenceEqualityComparer.Instance), manolo.ControladoresPorTarget()))
        _byProperty = Parte(Function()
                              Dim d As New Dictionary(Of INiShader, List(Of INiShape))(ReferenceEqualityComparer.Instance)
                              If manolo Is Nothing Then Return d
                              For Each sh In manolo.GetShapes()
                                  Dim k = manolo.GetShader(sh)
                                  If k Is Nothing Then Continue For
                                  Dim l As List(Of INiShape) = Nothing
                                  If Not d.TryGetValue(k, l) Then l = New List(Of INiShape) : d(k) = l
                                  l.Add(sh)
                              Next
                              Return d
                          End Function)
        DelModelo(Parte(Function() SseOwnGraphLaw.BuildModelRestOf(manolo)))
    End Sub

    ''' <summary>The model's rest <paramref name="model"/> and the parts that read it, empty (the constructor; in Debug, a gate's graph placed in the scope).</summary>
    Private Sub DelModelo(model As Lazy(Of SseOwnGraphLaw.ModelRest))
        Dim manolo = TryCast(Archivo, Nifcontent_Class_Manolo)
        _model = model
        _algo = New Integer(3) {}
        If _almacen IsNot Nothing AndAlso _almacen.IsValueCreated Then                             ' a gate's graph placed in the scope: what read the model before is made again
            Array.Clear(_almacen.Value.Visibles)
            Array.Clear(_almacen.Value.Materiales)
        End If
        _leavesEmpty = Parte(Function() manolo IsNot Nothing AndAlso SseOwnGraphLaw.LeavesLooseEmpty(manolo, ModelRest))
        _turnedOff = Parte(Function() If(manolo Is Nothing, New HashSet(Of INiShape)(ReferenceEqualityComparer.Instance), SseOwnGraphLaw.ShapesTurnedOff(manolo, SseOwnGraphLaw.RestOfModel(manolo))))     ' as the law reads it: a loose piece its graph leaves empty turns nothing off
    End Sub

    ''' <summary>The storage a closed scope left (Almacen), empty: one per NIF, taken by the next scope's state. Only a scope's state gives its storage back -
    ''' never a state of one call (_deUnaLlamada), whose caller may still read it.</summary>
    Private Shared ReadOnly _almacenesLibres As New ConditionalWeakTable(Of NifFile, StrongBox(Of Almacen))()

    Private Shared Function TomarAlmacen(nif As NifFile) As Almacen
#If DEBUG Then
        _gateArmados.AddOrUpdate(GateIdDe(nif), 1, Function(k, v) v + 1)
#End If
        Dim a As Almacen = Nothing
        Dim caja As StrongBox(Of Almacen) = Nothing
        If _almacenesLibres.TryGetValue(nif, caja) Then a = Threading.Interlocked.Exchange(caja.Value, Nothing)
        Dim arbol = NifLinkLaw.Link(nif, a?.Arbol)
        Dim n = arbol.Parent.Length
        If a Is Nothing OrElse a.Materiales.Length <> n Then a = New Almacen With {.Visibles = New Integer(4 * n - 1) {}, .Materiales = New MaterialState(n - 1) {}}
        a.Arbol = arbol
        Return a
    End Function

    ''' <summary>The last scope holding this state closed: its storage goes back EMPTY for the next scope of the NIF (the answers cleared here; the tree is
    ''' written whole again by the next Link).</summary>
    Private Sub Soltar()
        If Threading.Interlocked.Decrement(_abiertos) > 0 OrElse _deUnaLlamada OrElse Not _almacen.IsValueCreated Then Return
        Dim a = _almacen.Value
        Array.Clear(a.Visibles)
        Array.Clear(a.Materiales)
        Dim caja = _almacenesLibres.GetValue(Archivo, Function(k) New StrongBox(Of Almacen)())
        Threading.Volatile.Write(caja.Value, a)
    End Sub

    ''' <summary>The engine's tree of the NIF (NifLinkLaw.Link) with the index of its blocks (LinkedTree.IndexOf).</summary>
    Public ReadOnly Property Tree As LinkedTree
        Get
#If DEBUG Then
            GateContar("Tree")
#End If
            Return _almacen.Value.Arbol
        End Get
    End Property

    ''' <summary>Every controller the frame runs, by the block it writes (Nifcontent_Class_Manolo.ControladoresPorTarget, its one writer). Read only.</summary>
    Friend ReadOnly Property ControllersByTarget As Dictionary(Of NiObject, List(Of NiTimeController))
        Get
#If DEBUG Then
            GateContar("ControllersByTarget")
#End If
            Return _controllers.Value
        End Get
    End Property

    ''' <summary>The model's own graph at rest (SseOwnGraphLaw.BuildModelRestOf), in both games: Nothing for a NIF of neither or hung by a connect point.</summary>
    Friend ReadOnly Property ModelRest As SseOwnGraphLaw.ModelRest
        Get
#If DEBUG Then
            GateContar("ModelRest")
#End If
            Return _model.Value
        End Get
    End Property

    ''' <summary>The reading the law reads in (AsTheLaw): with the graph, unless it leaves the loose piece empty; without a model the two are the same.</summary>
    Private Function Resolver(lectura As SseOwnGraphLaw.GraphReading) As SseOwnGraphLaw.GraphReading
        If lectura <> SseOwnGraphLaw.GraphReading.AsTheLaw Then Return lectura
        If ModelRest Is Nothing OrElse GraphLeavesLooseEmpty Then Return SseOwnGraphLaw.GraphReading.Never
        Return SseOwnGraphLaw.GraphReading.Always
    End Function

    ''' <summary>What the NiVisControllers of <paramref name="obj"/>'s own chain write at rest (NifSceneVisibility.VisibleAtRestOfFile) in <paramref name="lectura"/>:
    ''' once per object, game and reading in the scope (each object when it is asked; an object that is not a block of the NIF, for that question alone).</summary>
    Friend Function VisibleAtRest(obj As NiAVObject, isSse As Boolean, lectura As SseOwnGraphLaw.GraphReading) As Boolean?
        Dim manolo = TryCast(Archivo, Nifcontent_Class_Manolo)
        If manolo Is Nothing OrElse obj Is Nothing Then Return Nothing
#If DEBUG Then
        GateContar("VisibleAtRest")
#End If
        Dim r = Resolver(lectura)
        Dim a = _almacen.Value
        Dim i As Integer
        If Not a.Arbol.IndexOf(obj, i) Then
#If DEBUG Then
            GateContar("VisibleAtRest (not a block)")
#End If
            Using Fijar()
                Return NifSceneVisibility.VisibleAtRestOfFile(manolo, obj, isSse, r)
            End Using
        End If
        Dim k = 4 * i + Ranura(isSse, r)
        Dim c = Threading.Volatile.Read(a.Visibles(k))
        If c = 0 Then
            Dim v As Boolean?
            Using Fijar()
                v = NifSceneVisibility.VisibleAtRestOfFile(manolo, obj, isSse, r)
            End Using
            c = If(v.HasValue, If(v.Value, 3, 2), 1)
            Threading.Volatile.Write(a.Visibles(k), c)                                             ' a thread that made it too wrote the same answer
        End If
        Return If(c = 1, CType(Nothing, Boolean?), c = 3)
    End Function

    ''' <summary>The file has something to show at rest that is not an editor's marker (ShapePaintLaw.ShowsAtRest, EditorMarkerLaw.IsMarked) - the ONE function of the
    ''' marker law's «a file with only markers» and of the own graph's «leaves the piece empty» (D4): once per game and reading in the scope.</summary>
    Friend Function SomethingToShow(isSse As Boolean, lectura As SseOwnGraphLaw.GraphReading) As Boolean
        Dim manolo = TryCast(Archivo, Nifcontent_Class_Manolo)
        If manolo Is Nothing Then Return False
#If DEBUG Then
        GateContar("SomethingToShow")
#End If
        Dim r = Resolver(lectura)
        Dim algo = _algo
        Dim k = Ranura(isSse, r)
        Dim c = Threading.Volatile.Read(algo(k))
        If c = 0 Then
            Dim hay As Boolean
            Using Fijar()
                hay = manolo.GetShapes().Any(Function(s)
                                                 Dim cadena = NifSceneVisibility.ParentChain(manolo, s)
                                                 Return Not EditorMarkerLaw.IsMarked(manolo, s, cadena, isSse, r) AndAlso ShapePaintLaw.ShowsAtRest(manolo, s, cadena, isSse, r)
                                             End Function)
            End Using
            c = If(hay, 2, 1)
            Threading.Volatile.Write(algo(k), c)
        End If
        Return c = 2
    End Function

    ''' <summary>With its own graph a loose piece has nothing to show, and without it something (SseOwnGraphLaw.LeavesLooseEmpty): once in the scope.</summary>
    Friend ReadOnly Property GraphLeavesLooseEmpty As Boolean
        Get
#If DEBUG Then
            GateContar("GraphLeavesLooseEmpty")
#End If
            Return _leavesEmpty.Value
        End Get
    End Property

    ''' <summary><paramref name="shape"/> shows without its graph and not with it (SseOwnGraphLaw.ShapesTurnedOff): once in the scope, for every shape.</summary>
    Friend Function TurnedOffByGraph(shape As INiShape) As Boolean
        Return shape IsNot Nothing AndAlso _turnedOff.Value.Contains(shape)
    End Function

    ''' <summary>The shapes of the NIF that share <paramref name="sh"/>, the primary property of <paramref name="shape"/>, in block order (the LinkObject loop's,
    ''' SseRenderPassLaw.SsePrimaryBindOfFile); <paramref name="shape"/> alone when it is not among them.</summary>
    Friend Function ShapesOfProperty(shape As INiShape, sh As INiShader) As List(Of INiShape)
        Dim l As List(Of INiShape) = Nothing
        If sh IsNot Nothing AndAlso _byProperty.Value.TryGetValue(sh, l) AndAlso l.Contains(shape) Then Return l
        Return New List(Of INiShape) From {shape}
    End Function

    ''' <summary>One shape with one material (§3.6): the binding of its primary property, what the binding hides, by game, and «hidden for the engine».</summary>
    Friend NotInheritable Class MaterialState
        ''' <summary>Skyrim SE: slot 39 / 40 of the primary property (SseRenderPassLaw.SsePrimaryBindOfFile).</summary>
        Friend SseBound As SseRenderPassLaw.SsePrimaryBound
        ''' <summary>Skyrim SE: the geometry's bit 0 of the shape's own bind (SseRenderPassLaw.SseBindHidesOfFile).</summary>
        Friend SseHides As (Hides As Boolean, NoTexcoords As Boolean)
        ''' <summary>Fallout 4: the slot-42 fixer's two runs (NifSceneVisibility.Fo4BindHidesOfFile).</summary>
        Friend Fo4Hides As NifSceneVisibility.OcultaPor
        ''' <summary>The material instance asked, the key with the shape (Nothing: the loader's instance).</summary>
        Friend ReadOnly Clave As FO4UnifiedMaterial_Class
        ''' <summary>The state of the same shape with another material instance, made before in the scope (Nothing: none).</summary>
        Friend Siguiente As MaterialState
        Private ReadOnly _dueno As NifStaticState
        Private ReadOnly _shape As INiShape
        ''' <summary>The instance the laws read: Clave, or for Nothing the loader's (Nifcontent_Class_Manolo.MaterialDe).</summary>
        Private ReadOnly _material As FO4UnifiedMaterial_Class
        Private _motor As (Oculta As Boolean, Por As NifSceneVisibility.OcultaPor, TambienArchivo As Boolean)
        ''' <summary>1 once _motor is written (Volatile: a reader that sees 1 reads the answer).</summary>
        Private _motorHecho As Integer

        ''' <summary>The state of <paramref name="shape"/> with <paramref name="clave"/> in <paramref name="dueno"/>; no state (Nothing): «hidden for the engine» is no.</summary>
        Friend Sub New(dueno As NifStaticState, shape As INiShape, clave As FO4UnifiedMaterial_Class, material As FO4UnifiedMaterial_Class)
            _dueno = dueno : _shape = shape : Me.Clave = clave : _material = material
            If dueno Is Nothing Then
                _motor = (False, NifSceneVisibility.OcultaPor.Nada, False)
                _motorHecho = 1
            End If
        End Sub

        ''' <summary>The one rule «hidden for the engine» as the law reads it (NifSceneVisibility.MotorOcultaOfFile, AsTheLaw): once, the first time it is asked -
        ''' after the binding, which it reads through this same state.</summary>
        Friend Function Motor() As (Oculta As Boolean, Por As NifSceneVisibility.OcultaPor, TambienArchivo As Boolean)
            If Threading.Volatile.Read(_motorHecho) = 0 Then
                Using _dueno.Fijar()
                    _motor = NifSceneVisibility.MotorOcultaOfFile(TryCast(_dueno.Archivo, Nifcontent_Class_Manolo), _shape, _material, SseOwnGraphLaw.GraphReading.AsTheLaw)
                End Using
                Threading.Volatile.Write(_motorHecho, 1)                                           ' a thread that made it too wrote the same answer
            End If
            Return _motor
        End Function

        ''' <summary>PaintsNothing's two answers (the alpha at rest, and the 1 a view for editing draws): 0 = not asked yet, 1 = no, 2 = yes, 3 = what the first row of a palette holds (_renglon). They are the
        ''' file's: the textures are the view's, and this memory is shared by the views.</summary>
        Private _nada As Integer, _nadaConUno As Integer
        Private _renglon As PaletteAlphaLaw.FirstRowLookup, _renglonConUno As PaletteAlphaLaw.FirstRowLookup

        ''' <summary>The shape cannot paint a pixel with this material (ShapePaintLaw.PaintsNothing, as the law reads): <paramref name="alphaOne"/> True, drawn with alpha 1 by a view for
        ''' editing (MaterialData.PreviewAlpha). Once per answer in the scope. No for a NIF of neither game. Nothing: <paramref name="alphaOf"/>, who has the textures, does not know one the answer needs yet.</summary>
        Friend Function PaintsNothing(alphaOne As Boolean, alphaOf As PaletteAlphaLaw.AlphaReader) As Boolean?
            Dim hecho = If(alphaOne, Threading.Volatile.Read(_nadaConUno), Threading.Volatile.Read(_nada))
            If hecho = 0 Then
                Dim nif = TryCast(_dueno?.Archivo, Nifcontent_Class_Manolo), si = False, renglon As PaletteAlphaLaw.FirstRowLookup = Nothing
                Dim juego = If(nif Is Nothing, CType(Nothing, Boolean?), NifSceneVisibility.TracedEngine(nif))
                If juego.HasValue AndAlso nif.GetShader(_shape) IsNot Nothing Then
                    Using _dueno.Fijar()
                        si = ShapePaintLaw.PaintsNothing(nif, _shape, NifSceneVisibility.ParentChain(nif, _shape), juego.Value, SseOwnGraphLaw.GraphReading.AsTheLaw, _material,
                                                         If(alphaOne, 1.0F, CType(Nothing, Single?)), renglon)
                    End Using
                End If
                hecho = If(si, 2, If(renglon Is Nothing, 1, 3))                                         ' a thread that made it too wrote the same answer; the row before the mark that says it is there
                If alphaOne Then
                    _renglonConUno = renglon
                    Threading.Volatile.Write(_nadaConUno, hecho)
                Else
                    _renglon = renglon
                    Threading.Volatile.Write(_nada, hecho)
                End If
            End If
            If hecho <> 3 Then Return hecho = 2
            Dim pinta = If(alphaOne, _renglonConUno, _renglon).Paints(alphaOf)
            If Not pinta.HasValue Then Return Nothing
            Return Not pinta.Value
        End Function
    End Class

    ''' <summary>THE ONE answer of the material layer (§3.6, rni-02): <paramref name="shape"/> with the material instance <paramref name="m"/> - the one the caller draws (the
    ''' view's, the bake's, the gate's); Nothing is the loader's instance of the NIF (Nifcontent_Class_Manolo.MaterialDe: the one a loose piece's ShapeMaterial holds), so
    ''' a caller that passes Nothing and the view of that piece read the same answer. Once per (shape, instance) in the scope (av-03), in the shape's slot of the
    ''' scope's storage; a shape that is not a block of the NIF, for that question alone.</summary>
    Friend Function Material(shape As INiShape, m As FO4UnifiedMaterial_Class) As MaterialState
        Dim manolo = TryCast(Archivo, Nifcontent_Class_Manolo)
#If DEBUG Then
        GateContar("Material")
#End If
        If manolo Is Nothing OrElse shape Is Nothing Then Return New MaterialState(Nothing, shape, m, m)
        Dim a = _almacen.Value
        Dim i As Integer
        If Not a.Arbol.IndexOf(shape, i) Then
#If DEBUG Then
            GateContar("Material (not a block)")
#End If
            Return ArmarMaterial(manolo, shape, m)
        End If
        Dim cabeza = Threading.Volatile.Read(a.Materiales(i))
        Do
            Dim e = cabeza
            While e IsNot Nothing
                If ReferenceEquals(e.Clave, m) Then Return e
                e = e.Siguiente
            End While
            Dim nuevo = ArmarMaterial(manolo, shape, m)
            nuevo.Siguiente = cabeza
            Dim visto = Threading.Interlocked.CompareExchange(a.Materiales(i), nuevo, cabeza)
            If visto Is cabeza Then Return nuevo
            cabeza = visto                                                                          ' another thread put a state of this shape first: look again
        Loop
    End Function

    ''' <summary>Material's builder: the binding by the NIF's traced game, from the file and the instance (Nothing normalized here, to the loader's: the keys (shape,
    ''' Nothing) and (shape, the loader's instance) are two states made from the same inputs, so they answer the same).</summary>
    Private Function ArmarMaterial(manolo As Nifcontent_Class_Manolo, shape As INiShape, m As FO4UnifiedMaterial_Class) As MaterialState
#If DEBUG Then
        GateContar("Material (made)")
#End If
        Dim mm = If(m, manolo.MaterialDe(shape)?.material)
        Dim r As New MaterialState(Me, shape, m, mm)
        Using Fijar()
            Dim juego = NifSceneVisibility.TracedEngine(manolo)
            If juego = True Then
                r.SseBound = SseRenderPassLaw.SsePrimaryBindOfFile(manolo, shape, mm)
                r.SseHides = SseRenderPassLaw.SseBindHidesOfFile(manolo, shape, mm)
            ElseIf juego = False Then
                r.Fo4Hides = NifSceneVisibility.Fo4BindHidesOfFile(manolo, shape, mm)
            End If
        End Using
        Return r
    End Function

    ' ---------------------------------------------------------------------------------------------------------------------------------
    ' The scopes
    ' ---------------------------------------------------------------------------------------------------------------------------------

    <ThreadStatic> Private Shared _pasada As Dictionary(Of NifFile, NifStaticState)
    ''' <summary>This thread's last answer of De (the NIF and its state): a frame asks the same NIF thousands of times (av-01: Tree 810, ModelRest 460 per frame in
    ''' an actor), so the last one is looked up first. It is answered only while the place it came from still holds that very state (rev-206): this thread's
    ''' scope (<see cref="_ultimoDePasada"/>; the outermost close of that scope forgets it), or the table of the scopes over several threads
    ''' (<see cref="_enCompartidas"/>, False once the state leaves the table, whatever other scope still holds it). Held weakly: a closed NIF is never kept
    ''' alive by a thread of the pool that read it last (reused, no allocation per answer).</summary>
    <ThreadStatic> Private Shared _ultimoNif As WeakReference(Of NifFile)
    <ThreadStatic> Private Shared _ultimo As WeakReference(Of NifStaticState)
    <ThreadStatic> Private Shared _ultimoDePasada As Boolean
    ''' <summary>This state is the one of <see cref="_compartidas"/> for its NIF (written under _compartidasCerrojo when it enters and leaves the table).</summary>
    Private _enCompartidas As Boolean
    ''' <summary>How many open scopes hold this state (Ambito's outermost, AmbitoDeVariosHilos): 0 = closed, or a state of one call.</summary>
    Private _abiertos As Integer
    ''' <summary>A state made outside every scope, for one call (De): its tree is never given back for reuse - its caller may still read it.</summary>
    Private _deUnaLlamada As Boolean
    <ThreadStatic> Private Shared _profundidad As Dictionary(Of NifFile, Integer)
    ''' <summary>The states of the open scopes over several threads, by NIF: written only by the outermost open and close of a NIF (AmbitoDeVariosHilos, Devolver).</summary>
    Private Shared ReadOnly _compartidas As New Concurrent.ConcurrentDictionary(Of NifFile, NifStaticState)(ReferenceEqualityComparer.Instance)
    ''' <summary>How many open scopes over several threads hold this state (changed under _compartidasCerrojo): a nested one moves this count, never the table.</summary>
    Private _refsCompartidas As Integer
    Private Shared ReadOnly _compartidasCerrojo As New Object()

    ''' <summary>The state <paramref name="nif"/> is read with: the one the open scope of this thread took, else the one of an open scope over several threads,
    ''' else one made for this call alone (counted in Debug: GateTomarSueltos).</summary>
    Public Shared Function De(nif As NifFile) As NifStaticState
        If nif Is Nothing Then Return Nothing
        Dim u As NifStaticState = Nothing, un As NifFile = Nothing
        If _ultimo IsNot Nothing AndAlso _ultimoNif.TryGetTarget(un) AndAlso ReferenceEquals(nif, un) AndAlso _ultimo.TryGetTarget(u) AndAlso
           (_ultimoDePasada OrElse Threading.Volatile.Read(u._enCompartidas)) Then Return u
        Dim s As NifStaticState = Nothing
        If _pasada IsNot Nothing AndAlso _pasada.TryGetValue(nif, s) Then
            Recordar(nif, s, True)
            Return s
        End If
        If _compartidas.TryGetValue(nif, s) Then
            Recordar(nif, s, False)
            Return s
        End If
#If DEBUG Then
        GateSuelto(nif)
#End If
        Return New NifStaticState(nif) With {._deUnaLlamada = True}
    End Function

    ''' <summary>De's last answer on this thread (<see cref="_ultimo"/>): <paramref name="dePasada"/> True when it came from this thread's scope.</summary>
    Private Shared Sub Recordar(nif As NifFile, s As NifStaticState, dePasada As Boolean)
        If _ultimo Is Nothing Then
            _ultimo = New WeakReference(Of NifStaticState)(s)
            _ultimoNif = New WeakReference(Of NifFile)(nif)
        Else
            _ultimo.SetTarget(s)
            _ultimoNif.SetTarget(nif)
        End If
        _ultimoDePasada = dePasada
    End Sub

    ''' <summary>Forgets De's last answer on this thread when it is <paramref name="nif"/>'s (its scope on this thread closes).</summary>
    Private Shared Sub Olvidar(nif As NifFile)
        Dim un As NifFile = Nothing
        If _ultimo IsNot Nothing AndAlso _ultimoNif.TryGetTarget(un) AndAlso ReferenceEquals(un, nif) Then
            _ultimo.SetTarget(Nothing)
            _ultimoNif.SetTarget(Nothing)
        End If
    End Sub

    ''' <summary>The state the scope opening now takes: this thread's open one, else an open scope's over several threads, else a new one.</summary>
    Private Shared Function ParaAbrir(nif As NifFile) As NifStaticState
        Dim s As NifStaticState = Nothing
        If _pasada IsNot Nothing AndAlso _pasada.TryGetValue(nif, s) Then Return s
        If _compartidas.TryGetValue(nif, s) Then Return s
        Return New NifStaticState(nif)
    End Function

    ''' <summary>Opens the scope of one operation over <paramref name="nif"/> on this thread (Using ... End Using): every reader of the NIF on this thread reads the
    ''' state taken here (or the enclosing scope's) until it closes; the outermost close drops it.</summary>
    Public Shared Function Ambito(nif As NifFile) As IDisposable
        Return Ambito(nif, Nothing)
    End Function

    ''' <summary>Ambito with the state <paramref name="dado"/> (Nothing: the one ParaAbrir finds or makes) - EnEste pins the state a part is made of.</summary>
    Private Shared Function Ambito(nif As NifFile, dado As NifStaticState) As IDisposable
        If nif Is Nothing Then Return New CierreDeAmbito(Nothing)
        If _pasada Is Nothing Then
            _pasada = New Dictionary(Of NifFile, NifStaticState)(ReferenceEqualityComparer.Instance)
            _profundidad = New Dictionary(Of NifFile, Integer)(ReferenceEqualityComparer.Instance)
        End If
        Dim d As Integer
        If _profundidad.TryGetValue(nif, d) Then
            _profundidad(nif) = d + 1
        Else
            Dim s = If(dado, ParaAbrir(nif))
            Threading.Interlocked.Increment(s._abiertos)
            _pasada(nif) = s
            _profundidad(nif) = 1
        End If
        Return New CierreDeAmbito(nif)
    End Function

    Private NotInheritable Class CierreDeAmbito
        Implements IDisposable
        Private ReadOnly _nif As NifFile
        Private _cerrado As Boolean
        Friend Sub New(nif As NifFile)
            _nif = nif
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            If _cerrado OrElse _nif Is Nothing Then Return
            _cerrado = True
            Dim d = _profundidad(_nif)
            If d <= 1 Then
                _profundidad.Remove(_nif)
                Olvidar(_nif)
                _pasada(_nif).Soltar()
                _pasada.Remove(_nif)
            Else
                _profundidad(_nif) = d - 1
            End If
        End Sub
    End Class

    ''' <summary>Opens ONE scope over <paramref name="nifs"/> that every thread sees (an operation whose walks run in parallel): each NIF's state is taken - and its
    ''' tree made - here, on the calling thread, before the parallel loop (rni-04), and read by every thread until the scope closes. A NIF whose state cannot be
    ''' made stops the scope, and the scope holds none of the NIFs (ParityGate nif-link-law [ln-scope]).</summary>
    Public Shared Function AmbitoDeVariosHilos(nifs As IEnumerable(Of NifFile)) As IDisposable
        Dim abiertos As New List(Of NifFile)
        SyncLock _compartidasCerrojo
            Try
                For Each n In nifs.Where(Function(x) x IsNot Nothing).Distinct(ReferenceEqualityComparer.Instance).Cast(Of NifFile)()
                    Dim s As NifStaticState = Nothing
                    If _compartidas.TryGetValue(n, s) Then
                        Threading.Interlocked.Increment(s._refsCompartidas)                      ' a nested scope: the state's count, the table is not written
                    Else
                        s = ParaAbrir(n)
                        Dim t = s.Tree                                                           ' made here, before the threads (rni-04); a NIF that cannot be linked stops the scope ([ln-scope])
                        Threading.Interlocked.Increment(s._abiertos)
                        s._refsCompartidas = 1
                        _compartidas(n) = s
                        Threading.Volatile.Write(s._enCompartidas, True)
                    End If
                    abiertos.Add(n)
                Next
            Catch
                Devolver(abiertos)
                Throw
            End Try
        End SyncLock
        Return New CierreDeVariosHilos(abiertos)
    End Function

    Private Shared Sub Devolver(nifs As List(Of NifFile))
        For Each n In nifs
            Dim s = _compartidas(n)
            If Threading.Interlocked.Decrement(s._refsCompartidas) = 0 Then                     ' the outermost closes: out of the table, its storage given back
                Dim sacado As NifStaticState = Nothing
                If _compartidas.TryRemove(n, sacado) Then
                    Threading.Volatile.Write(sacado._enCompartidas, False)
                    sacado.Soltar()
                End If
            End If
        Next
    End Sub

    Private NotInheritable Class CierreDeVariosHilos
        Implements IDisposable
        Private ReadOnly _nifs As List(Of NifFile)
        Private _cerrado As Boolean
        Friend Sub New(nifs As List(Of NifFile))
            _nifs = nifs
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            If _cerrado Then Return
            _cerrado = True
            SyncLock _compartidasCerrojo
                Devolver(_nifs)
            End SyncLock
        End Sub
    End Class

    ' ---------------------------------------------------------------------------------------------------------------------------------
    ' Debug: the gates' counters and a gate's graph
    ' ---------------------------------------------------------------------------------------------------------------------------------

#If DEBUG Then
    ''' <summary>DEBUG ONLY (ParityGate own-graph-rest, nif-static-state; SseOwnGraphLaw.PlaceForGate, av-05): the model's rest <paramref name="m"/> - a gate graph is not
    ''' installed - placed in the scope the gate opened over <paramref name="nif"/> on this thread, and read by the laws in that scope only; what reads it is
    ''' made again. Outside a scope it would outlive nothing: refused.</summary>
    Friend Shared Sub PlaceModelRestForGate(nif As NifFile, m As SseOwnGraphLaw.ModelRest)
        Dim s As NifStaticState = Nothing
        If _pasada Is Nothing OrElse Not _pasada.TryGetValue(nif, s) Then Throw New InvalidOperationException("PlaceForGate outside a scope: the gate opens NifStaticState.Ambito over its NIF first")
        s.DelModelo(Una(Function() m))
    End Sub

    ''' <summary>DEBUG ONLY (ParityGate nif-link-law [ln-scope]): how many scopes over several threads hold <paramref name="nif"/> now.</summary>
    Friend Shared Function GateAmbitosAbiertos(nif As NifFile) As Integer
        Dim s As NifStaticState = Nothing
        Return If(_compartidas.TryGetValue(nif, s), Threading.Volatile.Read(s._refsCompartidas), 0)
    End Function

    ''' <summary>The trees made, counted by the NIF's identity, never holding it (pre-S7 paso 10: a strong key kept the corpus alive).</summary>
    Private Shared ReadOnly _gateArmados As New Concurrent.ConcurrentDictionary(Of Long, Integer)()
    Private Shared ReadOnly _gateIds As New ConditionalWeakTable(Of NifFile, StrongBox(Of Long))()
    Private Shared _gateUltimoId As Long
    Private Shared ReadOnly _gateSueltos As New Concurrent.ConcurrentDictionary(Of Long, Integer)()
    Private Shared ReadOnly _gateSueltosDonde As New Concurrent.ConcurrentDictionary(Of String, Integer)(StringComparer.Ordinal)

    Private Shared Function GateIdDe(nif As NifFile) As Long
        Return _gateIds.GetValue(nif, Function(k) New StrongBox(Of Long)(Threading.Interlocked.Increment(_gateUltimoId))).Value
    End Function

    ''' <summary>A state made outside every scope: counted, with the first caller outside this class and NifLinkLaw (the entry point that did not open its scope).</summary>
    Private Shared Sub GateSuelto(nif As NifFile)
        _gateSueltos.AddOrUpdate(GateIdDe(nif), 1, Function(k, v) v + 1)
        Dim donde = "?"
        For Each f In New Diagnostics.StackTrace(2, False).GetFrames()
            Dim t = f.GetMethod()?.DeclaringType
            If t Is Nothing OrElse t Is GetType(NifStaticState) OrElse t.Name = NameOf(NifLinkLaw) Then Continue For
            donde = $"{t.Name}.{f.GetMethod().Name}"
            Exit For
        Next
        _gateSueltosDonde.AddOrUpdate(donde, 1, Function(k, v) v + 1)
    End Sub

    ''' <summary>DEBUG ONLY (the gates and ShadowGate --t2-cost read it): (states made outside every scope, NIFs, where - the caller with how many) since the last
    ''' call; reset. An entry point without its scope is a cost (each call makes its state), never a wrong answer.</summary>
    Friend Shared Function GateTomarSueltos() As (Armados As Integer, Nifs As Integer, Donde As String)
        Dim r = (_gateSueltos.Values.Sum(), _gateSueltos.Count, String.Join(", ", _gateSueltosDonde.OrderByDescending(Function(kv) kv.Value).Select(Function(kv) $"{kv.Key} {kv.Value}")))
        _gateSueltos.Clear()
        _gateSueltosDonde.Clear()
        Return r
    End Function

    ''' <summary>DEBUG ONLY (propuesta_rendimiento_nif av-01; ShadowGate --t2-cost reads it by reflection): how many times each part of the state and each law the
    ''' frame asks was read since the last call (GateContar); reset.</summary>
    Private Shared ReadOnly _gateLecturas As New Concurrent.ConcurrentDictionary(Of String, Long)(StringComparer.Ordinal)
    Friend Shared Sub GateContar(que As String)
        _gateLecturas.AddOrUpdate(que, 1, Function(k, v) v + 1)
    End Sub
    Friend Shared Function GateTomarLecturas() As IDictionary(Of String, Long)
        Dim r As New Dictionary(Of String, Long)(_gateLecturas, StringComparer.Ordinal)
        _gateLecturas.Clear()
        Return r
    End Function

    ''' <summary>DEBUG ONLY (CierreEnLoteNpcGate --mode bones reads it by reflection after each frame): (NIFs whose tree was made, trees made) since the last call; reset.</summary>
    Friend Shared Function GateTomarArmados() As (Nifs As Integer, Arboles As Integer)
        Dim r = (_gateArmados.Count, _gateArmados.Values.Sum())
        _gateArmados.Clear()
        Return r
    End Function
#End If

End Class

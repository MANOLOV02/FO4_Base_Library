Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports System.Linq

' =====================================================================================================================================
' LeyDePareadosSse - Skyrim SE's animations of two actors: which part an actor plays in each synchronized generator of its graph, and whether its race can
' play it (S8 5.5, 6.2; user P-H5: «the app offers each actor only what its race can play»).
'  - Lead: an IDLE sends its event (ENAM) to the actor that plays it; the IDLE's graph (DNAM) is the root behavior of the actor's character, or none.
'  - Partner: its graph gets that event with «pa_» added or taken off (0x14054F980), if it has it (0x14054FA6B).
'  - The conditions of the IDLE, in three values (RaceBehaviorResolver.EvaluarCondiciones), on the two actors at once: offered as the lead when some target
'    race can pass them, as the partner when some race that plays the lead of that IDLE can.
'  - The partner of an IDLE of mounting is what is mounted (0x1406D3720, SseMountLaw).
'  - What an IDLE is for says the action its tree hangs from (ANAM, an AACT), and the engine knows its actions by the labels of its table of default
'    objects (0x14207BF40, 24 bytes each: name, form type, label; entries 45, 49, 53, 55 and 69 to 71).
' A generator no event reaches, or whose events nothing sends, is not offered.
' =====================================================================================================================================
Friend NotInheritable Class LeyDePareadosSse
    Private Const FuncionIsRidingMount As UShort = 327US
    ''' <summary>«Action Activate», 0x14207C468.</summary>
    Private Const EtiquetaDeActivar As String = "AAAC"
    ''' <summary>«Action LeftAttack» (0x14207C378), «RightAttack» (0x14207C3D8), «DualAttack» (0x14207C438), «Left Power Attack» (0x14207C5B8), «Right Power
    ''' Attack» (0x14207C5D0) and «Dual Power Attack» (0x14207C5E8).</summary>
    Private Shared ReadOnly EtiquetasDeAtaque As String() = {"AALA", "AARA", "AADA", "ALPA", "AAPA", "ADPA"}

    Private ReadOnly _pm As PluginManager
    Private ReadOnly _idles As Dictionary(Of UInteger, IdleDelMotor)
    Private ReadOnly _porEvento As ILookup(Of String, IdleDelMotor)
    Private ReadOnly _porEventoDeLaPareja As ILookup(Of String, IdleDelMotor)
    Private ReadOnly _accionDeActivar As UInteger
    Private ReadOnly _accionesDeAtaque As HashSet(Of UInteger)
    Private ReadOnly _actores As New Lazy(Of List(Of (Raza As UInteger, Mujer As Boolean, Proyecto As String)))(AddressOf LeerActores)
    Private ReadOnly _porProyecto As New Lazy(Of ILookup(Of String, (Raza As UInteger, Mujer As Boolean, Proyecto As String)))(Function() _actores.Value.ToLookup(Function(a) a.Proyecto, StringComparer.OrdinalIgnoreCase))
    Private ReadOnly _papeles As New Concurrent.ConcurrentDictionary(Of (Raza As UInteger, Mujer As Boolean, Raiz As String, Generador As PareadoDelGrafo), (Papel As PapelDelPareado, Ofrecidos As PapelDelPareado, DeAtaque As Boolean))

    Friend Sub New(pm As PluginManager, idles As Dictionary(Of UInteger, IdleDelMotor))
        _pm = pm
        _idles = idles
        _accionDeActivar = AjustesDelJuego.ObjetoPorEtiqueta(pm, EtiquetaDeActivar)
        _accionesDeAtaque = EtiquetasDeAtaque.Select(Function(e) AjustesDelJuego.ObjetoPorEtiqueta(pm, e)).Where(Function(a) a <> 0UI).ToHashSet()
        Dim conEvento = idles.Values.Where(Function(i) i.Enam <> "").ToList()
        _porEvento = conEvento.ToLookup(Function(i) i.Enam, StringComparer.OrdinalIgnoreCase)
        _porEventoDeLaPareja = conEvento.ToLookup(Function(i) EventoDeLaPareja(i.Enam), StringComparer.OrdinalIgnoreCase)
    End Sub

    ''' <summary>The event the partner gets (0x14054F980): without «pa_» if it has it, with it if not.</summary>
    Private Shared Function EventoDeLaPareja(evento As String) As String
        Return If(evento.Length > 3 AndAlso evento.StartsWith("pa_", StringComparison.OrdinalIgnoreCase), evento.Substring(3), "pa_" & evento)
    End Function

    ''' <summary>Every (race, sex) of the load order with a project: the actors there can be on the other side.</summary>
    Private Function LeerActores() As List(Of (Raza As UInteger, Mujer As Boolean, Proyecto As String))
        Dim r As New List(Of (Raza As UInteger, Mujer As Boolean, Proyecto As String))
        For Each raza In _pm.GetRecordsOfType("RACE").Select(Function(x) x.Header.FormID).Distinct()
            For Each mujer In {False, True}
                Dim rb = RaceBehaviorResolver.Resolver(raza, mujer, False, Nothing, _pm)
                If rb IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(rb.Project) Then r.Add((raza, mujer, rb.Project))
            Next
        Next
        Return r
    End Function

    ''' <summary>The parts an actor of <paramref name="raza"/> plays in <paramref name="generador"/>, of a graph of root <paramref name="raiz"/>
    ''' (BehaviorClipEnumerator.CanonHkx), and which of them its race can play (none: it is not offered). Once per race, sex and generator: the actors of a race
    ''' share the answer.</summary>
    Friend Function Papeles(raza As UInteger, mujer As Boolean, raiz As String, generador As PareadoDelGrafo, loader As Func(Of String, Byte())) As (Papel As PapelDelPareado, Ofrecidos As PapelDelPareado, DeAtaque As Boolean)
        Return _papeles.GetOrAdd((raza, mujer, raiz, generador), Function(k) CalcularPapeles(raza, mujer, raiz, generador.Eventos, loader))
    End Function

    Private Function CalcularPapeles(raza As UInteger, mujer As Boolean, raiz As String, eventos As IEnumerable(Of String), loader As Func(Of String, Byte())) As (Papel As PapelDelPareado, Ofrecidos As PapelDelPareado, DeAtaque As Boolean)
        Dim comoSujeto = eventos.SelectMany(Function(e) _porEvento(e)).Distinct().Where(Function(i) EsDelGrafo(i, raiz)).ToList()
        Dim comoPareja = eventos.SelectMany(Function(e) _porEventoDeLaPareja(e)).Distinct().ToList()
        Dim papel = If(comoSujeto.Count > 0, PapelDelPareado.Iniciador, PapelDelPareado.Ninguno) Or If(comoPareja.Count > 0, PapelDelPareado.Companero, PapelDelPareado.Ninguno)
        Dim ofrecidos = PapelDelPareado.Ninguno
        If comoSujeto.Any(Function(i) _actores.Value.Any(Function(blanco) Pasa(i, raza, mujer, blanco.Raza, blanco.Mujer))) Then ofrecidos = ofrecidos Or PapelDelPareado.Iniciador
        If comoPareja.Any(Function(i) HayQuienInicie(i, raza, mujer, loader) AndAlso Not (EsDeMontar(i) AndAlso SseMountLaw.De(_pm).Montable(raza) = RaceBehaviorResolver.Tri.No)) Then ofrecidos = ofrecidos Or PapelDelPareado.Companero
        Return (papel, ofrecidos, comoSujeto.Any(Function(i) EsDeAtaque(i)))
    End Function

    Private Shared Function EsDelGrafo(idle As IdleDelMotor, raiz As String) As Boolean
        Return idle.Dnam = "" OrElse String.Equals(BehaviorClipEnumerator.CanonHkx(idle.Dnam), raiz, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>Some actor that plays the lead of the IDLE can have this one as its partner. The conditions are looked at first: only the projects of the
    ''' races they let through are opened.</summary>
    Private Function HayQuienInicie(idle As IdleDelMotor, raza As UInteger, mujer As Boolean, loader As Func(Of String, Byte())) As Boolean
        Dim suyo = _porProyecto.Value.Where(Function(g) g.Any(Function(s) s.Raza = raza))
        For Each proyecto In suyo.Concat(_porProyecto.Value.Except(suyo))
            If Not proyecto.Any(Function(s) Pasa(idle, s.Raza, s.Mujer, raza, mujer)) Then Continue For
            Dim p = BehaviorClipEnumerator.PareadosDelProyecto(proyecto.Key, loader)
            If p.Eventos.Contains(idle.Enam) AndAlso EsDelGrafo(idle, p.Raiz) Then Return True
        Next
        Return False
    End Function

    ''' <summary>The conditions of the IDLE can pass with these two actors. Run On 0 looks at the subject and 1 at the target, and the flag 16 swaps them; what
    ''' the race and the sex fix gives yes or no, the rest «can pass» (CTDA; S8 5.5).</summary>
    Private Shared Function Pasa(idle As IdleDelMotor, sujeto As UInteger, sujetoMujer As Boolean, blanco As UInteger, blancoMujer As Boolean) As Boolean
        If Not idle.MiranLaRaza Then Return True
        Return RaceBehaviorResolver.EvaluarCondiciones(idle.Condiciones,
            Function(c) As Single?
                If c.RunOn > 1UI Then Return Nothing
                Dim delSujeto = (c.RunOn = 0UI) Xor ((c.Tipo And &H10) <> 0)
                Return RaceBehaviorResolver.ValorPorLaRaza(c, If(delSujeto, sujeto, blanco), If(delSujeto, sujetoMujer, blancoMujer))
            End Function) <> RaceBehaviorResolver.Tri.No
    End Function

    ''' <summary>The action (AACT) the tree of the IDLE hangs from (ANAM); 0 if it hangs from none.</summary>
    Private Function AccionDe(idle As IdleDelMotor) As UInteger
        Dim raiz = idle.CadenaHastaLaRaiz(_idles).Last()
        Return If(raiz.PadreEsAccion, raiz.Padre, 0UI)
    End Function

    ''' <summary>An IDLE of an attack.</summary>
    Friend Function EsDeAtaque(idle As IdleDelMotor) As Boolean
        Return _accionesDeAtaque.Contains(AccionDe(idle))
    End Function

    ''' <summary>An IDLE of mounting: of the action of activating, with IsRidingMount on the subject.</summary>
    Friend Function EsDeMontar(idle As IdleDelMotor) As Boolean
        Return _accionDeActivar <> 0UI AndAlso idle.Condiciones.Any(Function(c) c.Funcion = FuncionIsRidingMount AndAlso c.RunOn = 0UI) AndAlso AccionDe(idle) = _accionDeActivar
    End Function
End Class

Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports System.Linq

' =====================================================================================================================================
' CubetasDeSubgrafos - pre-S7 paso 5 (F1-H1, 5.3; adenda poses por raza §1.2): las cubetas de subgrafos del cargador de RACE de Fallout 4 y
' la elección de los subgrafos que un actor puede cargar. La única sede de esta ley; la usan RaceBehaviorResolver y el gate pose-race-law.
'
' Escritor (cargador de RACE 0x1406870D0): SAKD 0x140687C44, STKD 0x140687BD8, SGNM 0x14068877C, SAPT 0x1406892E4, SRAF 0x140687D85 (rol =
' 16 bits bajos, perspectiva = bit 16, 0x140687DA6..DB6), que cierra la entrada y la registra: 0x1402345C0 -> 0x1402365A0.
'  - Cubeta de una raza, 0x1402355B0: la del mapa; si no está, la cubeta cuyo primer dueño ([+0x1E0][0]) es la raza; si no hay, una nueva
'    con dueño [raza]; con «crear» la mapea (0x140235844..86F).
'  - SRAC (0x14068795F) y SADD (0x140687AA8) desmapean la raza (0x140234A80) y la mapean a la cubeta de la otra, buscada sin crear
'    (0x140234950, 0x1402349A5). El id de registro es la propia raza (0x14068729D); SADD lo cambia a la raza nombrada (0x140687AE7).
'  - Registro: entra sólo si el id de registro es el primer dueño de su cubeta (0x140234641..669); una entrada de rol 2 sin STKD no entra
'    (0x1402365D2..DF); una con el mismo conjunto SAKD y STKD que otra ya registrada en su (rol, perspectiva) no entra (0x140236615..656,
'    0x140237ED0); las keywords del SAKD quedan marcadas (0x1402367F0 -> 0x140313560).
' Lector (elección, 0x140E16F40 -> 0x140234C30 -> 0x140236CA0): cubeta por la raza (0x140234C7E..CB5: mascara [tabla+0x14], cubetas [tabla+0x30], cadena hasta 0x140234CB5;
'    va-census, paso 5e: la cita vieja, dos bytes mas adelante, caia dentro de esa instruccion; pre_s7\poses_raza\out\d_fo4_140234c30.txt); por (rol, perspectiva), entre las
' entradas con SAKD contenido en las keywords marcadas del actor (0x140236D4E..E03) y STKD en las del objetivo (0x1402362C0), gana la de
' más SAKD ([+0x18]), luego más STKD ([+0x30]), luego menor marca [+0x60] (2 si alguna keyword es de tipo 7, 1 si es de tipo 14;
' 0x1402381D0..209); empate: la primera. Un NPC sólo carga perspectiva 0 (0x140CB3410 -> 0x140D33170 con edx = 0; 0x140E135A4).
' «Alcanzable» = gana en el estado mínimo (las keywords fijas del actor más el SAKD de la entrada; objetivo = su STKD): sumar keywords sólo
' suma rivales. Una keyword de identidad de otra raza, o Female sin el sexo de animación, nunca está.
' Orden de carga: el del registro de cada RACE (primera aparición del FormID en el orden de los plugins, con los datos del que gana: medido
' en la adenda, las 6 RACE sobrescritas del orden instalado traen los mismos subgrafos).
' =====================================================================================================================================
Public NotInheritable Class CubetasDeSubgrafos

    Private ReadOnly _mapa As New Dictionary(Of UInteger, Integer)
    Private ReadOnly _duenos As New List(Of List(Of UInteger))
    Private ReadOnly _entradas As New List(Of List(Of EntradaDeSubgrafo))
    Private ReadOnly _marcadas As New HashSet(Of UInteger)
    Private ReadOnly _rechazos As New Dictionary(Of String, Integer)(StringComparer.Ordinal)

    Private Sub New()
    End Sub

    ''' <summary>Cuántas cubetas tienen al menos una entrada registrada.</summary>
    Public ReadOnly Property CubetasConEntradas As Integer
        Get
            Return _entradas.Where(Function(l) l.Count > 0).Count()
        End Get
    End Property

    ''' <summary>Las entradas rechazadas por cada regla del registro (diagnóstico del gate).</summary>
    Public ReadOnly Property Rechazos As IReadOnlyDictionary(Of String, Integer)
        Get
            Return _rechazos
        End Get
    End Property

    ''' <summary>Las entradas registradas en la cubeta de <paramref name="raza"/>, en orden de registro; vacía si la raza no tiene cubeta.</summary>
    Public Function EntradasDe(raza As UInteger) As IReadOnlyList(Of EntradaDeSubgrafo)
        Dim i As Integer
        If Not _mapa.TryGetValue(raza, i) Then Return New List(Of EntradaDeSubgrafo)()
        Return _entradas(i)
    End Function

    Friend Shared Function Armar(pm As PluginManager, tipoDeKeyword As Dictionary(Of UInteger, UInteger)) As CubetasDeSubgrafos
        Dim c As New CubetasDeSubgrafos()
        Dim vistos As New HashSet(Of UInteger)
        For Each lector In pm.Plugins
            For Each rec In lector.Records.Values
                If rec.Header.Signature <> "RACE" OrElse Not vistos.Add(rec.Header.FormID) Then Continue For
                Dim gana = pm.GetRecord(rec.Header.FormID)
                Dim raza = If(gana Is Nothing, Nothing, TryCast(Canon.CanonRecords.Race(gana, pm), Canon.RaceFO4))
                If raza IsNot Nothing Then c.Registrar(rec.Header.FormID, raza, tipoDeKeyword)
            Next
        Next
        Return c
    End Function

    Private Function Cubeta(raza As UInteger, crear As Boolean) As Integer
        Dim i As Integer
        If _mapa.TryGetValue(raza, i) Then Return i
        i = _duenos.FindIndex(Function(d) d.Count > 0 AndAlso d(0) = raza)
        If i < 0 Then
            _duenos.Add(New List(Of UInteger) From {raza})
            _entradas.Add(New List(Of EntradaDeSubgrafo)())
            i = _duenos.Count - 1
        End If
        If crear Then _mapa(raza) = i
        Return i
    End Function

    Private Sub Rechazar(motivo As String)
        Dim n As Integer
        _rechazos.TryGetValue(motivo, n)
        _rechazos(motivo) = n + 1
    End Sub

    Private Sub Registrar(fid As UInteger, raza As Canon.RaceFO4, tipoDeKeyword As Dictionary(Of UInteger, UInteger))
        Dim idRegistro = fid
        If raza.SubgraphTemplateRace <> 0UI Then _mapa.Remove(fid) : _mapa(fid) = Cubeta(raza.SubgraphTemplateRace, False)
        Dim sadd = raza.SubgraphAdditiveRace
#If DEBUG Then
        ' ParityGate pose-race-law [prl-cubetas] mutante dirigido: SADD como la app antes del paso 5 (la raza aditiva registra en su propia
        ' cubeta y no se mapea a la otra; HumanRace pierde los 555 subgrafos de los DLC).
        If Fo4GBufferConstants.GateMutantOn("prl-sadd-como-hoy") Then sadd = 0UI
#End If
        If sadd <> 0UI Then
            _mapa.Remove(fid) : _mapa(fid) = Cubeta(sadd, False)
            idRegistro = sadd
        End If
        Dim indice = 0
        For Each sd In raza.SubgraphData
            Dim e As New EntradaDeSubgrafo(sd, fid, indice, tipoDeKeyword)
            indice += 1
            Dim s = Cubeta(idRegistro, True)
            If _duenos(s)(0) <> idRegistro Then Rechazar("id de registro no es el dueño de la cubeta") : Continue For
            If e.Rol = 2 AndAlso e.Stkd.Count = 0 Then Rechazar("rol 2 sin STKD") : Continue For
            If _entradas(s).Any(Function(x) x.Rol = e.Rol AndAlso x.Perspectiva = e.Perspectiva AndAlso x.Sakd.SetEquals(e.Sakd) AndAlso x.Stkd.SetEquals(e.Stkd)) Then
                Rechazar("repetida (SAKD y STKD iguales)") : Continue For
            End If
            _entradas(s).Add(e)
            _marcadas.UnionWith(e.Sakd)
        Next
    End Sub

    ''' <summary>Los subgrafos de tercera persona (perspectiva 0) que gana el actor de raza <paramref name="raza"/> con las keywords fijas
    ''' <paramref name="kwActor"/> (0x140C592C0) en el estado mínimo, en el orden de su cubeta. <paramref name="identidad"/> son las keywords de
    ''' identidad de raza y <paramref name="female"/> la de FemaleKeyword_DO: las que el actor no trae nunca están.</summary>
    Public Function Alcanzables(raza As UInteger, kwActor As HashSet(Of UInteger), identidad As HashSet(Of UInteger), female As UInteger) As List(Of EntradaDeSubgrafo)
        Dim r As New List(Of EntradaDeSubgrafo)
        Dim s As Integer
        If Not _mapa.TryGetValue(raza, s) Then Return r
        Dim prohibidas As New HashSet(Of UInteger)(If(identidad, New HashSet(Of UInteger)()))
        If female <> 0UI Then prohibidas.Add(female)
        prohibidas.ExceptWith(kwActor)
        Dim fijas As New HashSet(Of UInteger)(kwActor)
        fijas.IntersectWith(_marcadas)
        Dim lista = _entradas(s)
        For j = 0 To lista.Count - 1
            Dim g = lista(j)
            If g.Perspectiva <> 0 OrElse g.Sakd.Overlaps(prohibidas) Then Continue For
            Dim a As New HashSet(Of UInteger)(fijas)
            a.UnionWith(g.Sakd)
            Dim gana = True
            For h = 0 To lista.Count - 1
                If h = j Then Continue For
                Dim o = lista(h)
                If o.Rol <> g.Rol OrElse o.Perspectiva <> g.Perspectiva Then Continue For
                Dim cmp = Comparar(o, g)
                If cmp < 0 OrElse (cmp = 0 AndAlso h > j) Then Continue For
                If o.Sakd.IsSubsetOf(a) AndAlso o.Stkd.IsSubsetOf(g.Stkd) Then gana = False : Exit For
            Next
            If gana Then r.Add(g)
        Next
        Return r
    End Function

    ''' <summary>El orden de 0x140236CA0: más SAKD, más STKD, menor marca [+0x60]. Mayor = gana.</summary>
    Private Shared Function Comparar(x As EntradaDeSubgrafo, y As EntradaDeSubgrafo) As Integer
        If x.Sakd.Count <> y.Sakd.Count Then Return x.Sakd.Count.CompareTo(y.Sakd.Count)
        If x.Stkd.Count <> y.Stkd.Count Then Return x.Stkd.Count.CompareTo(y.Stkd.Count)
        Return y.Marca.CompareTo(x.Marca)
    End Function
End Class

''' <summary>Una entrada de subgrafo de una RACE de Fallout 4 como la registra el cargador (SGNM, SAPT, SAKD, STKD, SRAF) y su marca [+0x60].</summary>
Public NotInheritable Class EntradaDeSubgrafo
    ''' <summary>La entrada tal como la declara el RACE.</summary>
    Public ReadOnly Property Dato As Canon.RaceFO4_SubgraphData
    ''' <summary>La RACE que la declara y su índice en el arreglo de subgrafos.</summary>
    Public ReadOnly Property Declarante As UInteger
    Public ReadOnly Property Indice As Integer
    Public ReadOnly Property Rol As Integer
    Public ReadOnly Property Perspectiva As Integer
    Public ReadOnly Property Sakd As HashSet(Of UInteger)
    Public ReadOnly Property Stkd As HashSet(Of UInteger)
    ''' <summary>[+0x60]: 2 si alguna keyword del SAKD es de tipo 7 (Anim Archetype), 1 si es de tipo 14 (Anim Gender) (0x1402381D0..209).</summary>
    Public ReadOnly Property Marca As Integer
    ''' <summary>SGNM: el behavior del subgrafo.</summary>
    Public ReadOnly Property Behavior As String
    ''' <summary>SAPT: las carpetas de animación, en orden.</summary>
    Public ReadOnly Property Carpetas As IReadOnlyList(Of String)

    Friend Sub New(sd As Canon.RaceFO4_SubgraphData, declarante As UInteger, indice As Integer, tipoDeKeyword As Dictionary(Of UInteger, UInteger))
        Dato = sd
        Me.Declarante = declarante
        Me.Indice = indice
        Rol = CInt(sd.FlagsRole)
        Perspectiva = CInt(sd.FlagsPerspective)
        Sakd = New HashSet(Of UInteger)(sd.ActorKeywords.Select(Function(k) k.Keyword).Where(Function(k) k <> 0UI))
        Stkd = New HashSet(Of UInteger)(sd.TargetKeywords.Select(Function(k) k.Keyword).Where(Function(k) k <> 0UI))
        Dim tipos = Sakd.Select(Function(k)
                                    Dim t As UInteger = 0
                                    tipoDeKeyword.TryGetValue(k, t)
                                    Return t
                                End Function).ToList()
        Marca = If(tipos.Contains(RaceBehaviorResolver.KwTypeAnimArchetype), 2, 0) Or If(tipos.Contains(RaceBehaviorResolver.KwTypeAnimGender), 1, 0)
        Behavior = If(sd.DataBehaviourGraph, "")
        Carpetas = sd.AnimationPaths.Select(Function(p) If(p.Path, "")).ToList()
    End Sub
End Class

Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports System.Linq

' =====================================================================================================================================
' EspejadasOfrecidas - which «(mirrored)» entries the animation bar OFFERS (user decision of 31-dec, «B + C»; the diagnosis, the census and the list per
' race: C:\RE-Tooling\docs\pre_s7_s7\espejadas\informe.md). NOT A LAW OF THE GAME and not a mirror of its own: the mirror is EsqueletoEspejado, as the
' game's. It is what the app shows in a list, decided only by what the files the list already opens declare:
'  C  the character's bonePairMap pairs no bone with another (empty, or the identity): there is no left and right to swap, so nothing mirrored is offered;
'  B  the behavior switches the entry off by the initial value of a variable: every way to the clip generator goes through a state that nothing enters and
'     that a variable keeps closed (the machine's startStateId bound to a variable that holds another state; a transition whose condition is false).
' What cannot be decided is offered: an event nobody is seen to send, a start state chosen at random or by a selector, a condition that is not a plain
' comparison, a variable whose value is no state of the machine, a variable that a behavior of the actor can write (HechosDelGrafo.Escritas).
' What the executable writes is not looked at: a variable only the game's code sets counts as its initial value. No name of a variable, a creature or an animation is in this file.
' =====================================================================================================================================

''' <summary>The switches of a character's behaviors (its root one's tree and, in Fallout 4, those of all its subgraphs) over the mirrored entries.</summary>
Friend NotInheritable Class EspejadasOfrecidas

    Private ReadOnly _tienePares As Boolean
    ''' <summary>The variables that some behavior of the character can write: name, without case, as BSFixedString.</summary>
    Private ReadOnly _escritas As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    ''' <summary>Some behavior of the tree enters, by number, a state of the machine at the top of a behavior it cites: from the cited one it is not seen, so
    ''' the states of its top machine stay open.</summary>
    Private ReadOnly _entraEnCitados As Boolean
    ''' <summary>The initial values of the root behavior's variables.</summary>
    Private ReadOnly _deLaRaiz As IReadOnlyDictionary(Of String, Double)
    ''' <summary>By behavior file: the clip generators switched off.</summary>
    Private ReadOnly _apagados As New Concurrent.ConcurrentDictionary(Of String, HashSet(Of Integer))(StringComparer.OrdinalIgnoreCase)

    ''' <summary><paramref name="espejo"/>: the character's; <paramref name="raiz"/>: its root behavior; <paramref name="arbol"/>: every behavior of the character
    ''' (asked for only when the character has pairs), all of them already open for the list. None of the graphs is kept: this outlives the enumeration.</summary>
    Friend Sub New(espejo As EspejoDelPersonaje, raiz As HkxObjectGraph_Class, arbol As Func(Of IEnumerable(Of HkxObjectGraph_Class)))
        _tienePares = espejo IsNot Nothing AndAlso espejo.TieneAlgunPar
#If DEBUG Then
        ' ParityGate animation-list-law's mutant (dies in [lista-espejadas]): rule C off
        If Fo4GBufferConstants.GateMutantOn("lista-espejo-sin-pares") Then _tienePares = True
#End If
        If Not _tienePares Then Return
        If raiz IsNot Nothing Then _deLaRaiz = HechosDelGrafo.De(raiz).Valores
        For Each g In arbol()
            Dim h = HechosDelGrafo.De(g)
            _escritas.UnionWith(h.Escritas)
            If h.EntraEnCitados Then _entraEnCitados = True
        Next
    End Sub

    ''' <summary>Whether the bar offers, mirrored, the clip generator <paramref name="clip"/> of <paramref name="grafo"/>, the behavior <paramref name="archivo"/>.</summary>
    Friend Function SeOfrece(archivo As String, grafo As HkxObjectGraph_Class, clip As HkxVirtualObjectGraph_Class) As Boolean
        Return _tienePares AndAlso Not _apagados.GetOrAdd(archivo, Function(k As String) Apagar(grafo)).Contains(clip.RelativeOffset)
    End Function

    ''' <summary>The clip generators of the graph reached from its root only through a state a variable keeps closed.</summary>
    Private Function Apagar(grafo As HkxObjectGraph_Class) As HashSet(Of Integer)
        Dim r As New HashSet(Of Integer)
#If DEBUG Then
        ' ParityGate animation-list-law's mutant (dies in [lista-espejadas]): rule B off
        If Fo4GBufferConstants.GateMutantOn("lista-espejo-sin-variable") Then Return r
#End If
        Dim h = HechosDelGrafo.De(grafo)
        If h.Raiz Is Nothing Then Return r
        ' name to initial value of the variables nothing writes, the root's when the root declares it (a behavior links its variables to the root's by name:
        ' hkbBehaviorGraph.variableIdMap)
        Dim fijas As New Dictionary(Of String, Double)(StringComparer.OrdinalIgnoreCase)
        For Each kv In h.Valores
            If _escritas.Contains(kv.Key) Then Continue For
            Dim v As Double
            fijas(kv.Key) = If(_deLaRaiz IsNot Nothing AndAlso _deLaRaiz.TryGetValue(kv.Key, v), v, kv.Value)
        Next
        Dim cerrados = h.Estados.Where(Function(e) Cerrado(e, h, fijas)).Select(Function(e) e.Info.Source.RelativeOffset).ToHashSet()
        If cerrados.Count = 0 Then Return r
        Dim abiertos = h.Alcanzados(cerrados)
        For Each o In h.Alcanzados(New HashSet(Of Integer))
            If Not abiertos.Contains(o) Then r.Add(o)
        Next
        Return r
    End Function

    ''' <summary>Whether nothing enters the state and a variable is what keeps at least one of its entrances closed.</summary>
    Private Function Cerrado(e As HechosDelGrafo.Estado, h As HechosDelGrafo, fijas As Dictionary(Of String, Double)) As Boolean
        Dim m = e.Maquina
        If m.EleccionLibre OrElse (_entraEnCitados AndAlso m.EsDeArriba) Then Return False
        Dim porVariable = False, id = e.Info.StateId
        If m.VariableDelInicio Is Nothing Then
            If m.Maquina.StartStateId = id Then Return False
        Else
            Dim v As Double
            If Not fijas.TryGetValue(m.VariableDelInicio, v) OrElse Not m.TieneElEstado(v) OrElse v = id Then Return False
            porVariable = True
        End If
        For Each c In m.Entradas(id)
            If Not CondicionDeTransicion.EsFalsa(c, fijas) Then Return False
            porVariable = True
        Next
        Return porVariable
    End Function

End Class

''' <summary>What the list needs of one behavior's state machines, read once from the graph the enumeration already has open (the memo dies with the graph).</summary>
Friend NotInheritable Class HechosDelGrafo

    Friend NotInheritable Class MaquinaDeEstados
        Public Maquina As Havok.Canon.Objects.HkObj_HkbStateMachine
        ''' <summary>The name of the variable startStateId is bound to; Nothing when it is not bound.</summary>
        Public VariableDelInicio As String
        ''' <summary>The start state, or one of its states, can come from something that is not decided here: a start mode other than the default, a
        ''' selector, an event that steps through the states, or a startStateId bound to something else than a whole variable.</summary>
        Public EleccionLibre As Boolean
        ''' <summary>The first machine under the graph's root.</summary>
        Public EsDeArriba As Boolean
        ''' <summary>Whether one of its states has that number.</summary>
        Public Function TieneElEstado(numero As Double) As Boolean
            Return Maquina.States.Any(Function(e) e IsNot Nothing AndAlso e.StateId = numero)
        End Function

        Private ReadOnly _entradas As New Dictionary(Of Integer, List(Of Havok.Canon.Objects.HkObj_HkbCondition))

        ''' <summary>The condition of every transition that enters the state <paramref name="id"/> (Nothing: one without a condition).</summary>
        Public Function Entradas(id As Integer) As IReadOnlyList(Of Havok.Canon.Objects.HkObj_HkbCondition)
            Dim l As List(Of Havok.Canon.Objects.HkObj_HkbCondition) = Nothing
            Return If(_entradas.TryGetValue(id, l), l, New List(Of Havok.Canon.Objects.HkObj_HkbCondition))
        End Function

        Friend Sub Entra(id As Integer, condicion As Havok.Canon.Objects.HkObj_HkbCondition)
            Dim l As List(Of Havok.Canon.Objects.HkObj_HkbCondition) = Nothing
            If Not _entradas.TryGetValue(id, l) Then l = New List(Of Havok.Canon.Objects.HkObj_HkbCondition) : _entradas(id) = l
            l.Add(condicion)
        End Sub
    End Class

    Friend NotInheritable Class Estado
        Public Info As Havok.Canon.Objects.HkObj_HkbStateMachineStateInfo
        Public Maquina As MaquinaDeEstados
    End Class

    ' hkbStateMachineTransitionInfo.TransitionFlags and hkbStateMachine.StartStateMode, of the two games' reflection (HavokLayout_SSE.vb / HavokLayout_FO4.vb)
    Private Const FLAG_DISABLED As Integer = &H20
    Private Const FLAG_DISABLE_CONDITION As Integer = &H100
    Private Const FLAG_TO_NESTED_STATE_ID_IS_VALID As Integer = &H2000
    Private Const START_STATE_MODE_DEFAULT As Integer = 0
    Private Const VARIABLE_TYPE_REAL As Integer = 4

    Private ReadOnly _grafo As HkxObjectGraph_Class
    Friend ReadOnly Property Raiz As HkxVirtualObjectGraph_Class
    ''' <summary>The initial value of each boolean, integer or real variable.</summary>
    Friend ReadOnly Property Valores As New Dictionary(Of String, Double)(StringComparer.OrdinalIgnoreCase)
    ''' <summary>The variables this behavior can write. The file does not say which bindings are outputs (the flag is not serialized), so every variable bound to
    ''' any member counts, but the one that chooses a machine's start state; and so does every field that holds a variable's index: an expression's assignment, the
    ''' sync variable of a machine, BSIStateManagerModifier.iStateVar and the sequenced data of a hkbSequence.</summary>
    Friend ReadOnly Property Escritas As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Friend ReadOnly Property Estados As New List(Of Estado)
    ''' <summary>A transition of this behavior enters, by number, a state of a machine that is in a behavior it cites.</summary>
    Friend Property EntraEnCitados As Boolean

    Private Shared ReadOnly _porGrafo As New System.Runtime.CompilerServices.ConditionalWeakTable(Of HkxObjectGraph_Class, HechosDelGrafo)

    Friend Shared Function De(grafo As HkxObjectGraph_Class) As HechosDelGrafo
        Return _porGrafo.GetValue(grafo, Function(g) New HechosDelGrafo(g))
    End Function

    Private Sub New(grafo As HkxObjectGraph_Class)
        _grafo = grafo
        Dim lector = Havok.Canon.Objects.HkObj_HkbBehaviorGraph.Read(grafo, grafo.GetObjectsByClassName(Havok.Canon.Objects.HkObj_HkbBehaviorGraph.NombreDeClase).FirstOrDefault())
        If lector Is Nothing OrElse lector.RootGenerator Is Nothing Then Return
        Raiz = lector.RootGenerator
        Dim nombres = If(lector.DataObj?.StringDataObj?.VariableNames, New List(Of String))
        Dim nombre = Function(i As Integer) If(i >= 0 AndAlso i < nombres.Count, nombres(i), Nothing)
        Dim valores = lector.DataObj?.VariableInitialValuesObj?.WordVariableValues, tipos = lector.DataObj?.VariableInfos
        If valores IsNot Nothing AndAlso tipos IsNot Nothing Then
            For i = 0 To Math.Min(nombres.Count, Math.Min(valores.Count, tipos.Count)) - 1
                If String.IsNullOrEmpty(nombres(i)) OrElse tipos(i) Is Nothing OrElse tipos(i).Type < 0 OrElse tipos(i).Type > VARIABLE_TYPE_REAL Then Continue For
                Me.Valores(nombres(i)) = If(tipos(i).Type = VARIABLE_TYPE_REAL, CDbl(BitConverter.Int32BitsToSingle(valores(i).Value)), CDbl(valores(i).Value))
            Next
        End If

        Dim escribe = Sub(i As Integer?)
                          Dim v = If(i.HasValue, nombre(i.Value), Nothing)
                          If Not String.IsNullOrEmpty(v) Then Escritas.Add(v)
                      End Sub
        For Each a In Havok.Canon.Objects.HkObj_HkbExpressionDataArray.Todos(grafo)
            For Each x In a.ExpressionsData
                Dim v = CondicionDeTransicion.VariableAsignada(x?.Expression)
                If v IsNot Nothing Then Escritas.Add(v)
                escribe(x?.AssignmentVariableIndex)
            Next
        Next
        For Each s In Havok.Canon.Objects.HkObj_HkbVariableBindingSet.Todos(grafo)
            For Each b In s.Bindings
                If b IsNot Nothing AndAlso b.BindingType = 0 AndAlso Not String.Equals(b.MemberPath, "startStateId", StringComparison.Ordinal) Then escribe(b.VariableIndex)
            Next
        Next
        For Each m In Havok.Canon.Objects.HkObj_BSIStateManagerModifier.Todos(grafo) : escribe(m.IStateVar) : Next
        For Each d In Havok.Canon.Objects.HkObj_HkbBoolVariableSequencedData.Todos(grafo) : escribe(d.VariableIndex) : Next
        For Each d In Havok.Canon.Objects.HkObj_HkbIntVariableSequencedData.Todos(grafo) : escribe(d.VariableIndex) : Next
        For Each d In Havok.Canon.Objects.HkObj_HkbRealVariableSequencedData.Todos(grafo) : escribe(d.VariableIndex) : Next

        Dim porObjeto As New Dictionary(Of Integer, MaquinaDeEstados)
        For Each sm In Havok.Canon.Objects.HkObj_HkbStateMachine.Todos(grafo)
            Dim q As New MaquinaDeEstados With {.Maquina = sm}
            porObjeto(sm.Source.RelativeOffset) = q
            q.EleccionLibre = sm.StartStateMode <> START_STATE_MODE_DEFAULT OrElse sm.StartStateIdSelector IsNot Nothing OrElse sm.StartStateChooser IsNot Nothing OrElse
                              sm.ReturnToPreviousStateEventId <> -1 OrElse sm.RandomTransitionEventId <> -1 OrElse
                              sm.TransitionToNextHigherStateEventId <> -1 OrElse sm.TransitionToNextLowerStateEventId <> -1
            escribe(sm.SyncVariableIndex)
            If sm.VariableBindingSetObj IsNot Nothing Then
                For Each b In sm.VariableBindingSetObj.Bindings
                    If b Is Nothing OrElse Not String.Equals(b.MemberPath, "startStateId", StringComparison.Ordinal) Then Continue For
                    q.VariableDelInicio = If(b.BindingType = 0 AndAlso b.BitIndex = -1, nombre(b.VariableIndex), Nothing)
                    If q.VariableDelInicio Is Nothing Then q.EleccionLibre = True
                Next
            End If
            For Each e In sm.States
                If e IsNot Nothing Then Estados.Add(New Estado With {.Info = e, .Maquina = q})
            Next
        Next
        For Each q In MaquinasBajo(Raiz) : porObjeto(q).EsDeArriba = True : Next
        For Each q In porObjeto.Values
            For Each lista In q.Maquina.States.Select(Function(e) e?.TransitionsObj).Append(q.Maquina.WildcardTransitionsObj)
                If lista Is Nothing Then Continue For
                For Each t In lista.Transitions
                    If t Is Nothing OrElse (t.Flags And FLAG_DISABLED) <> 0 Then Continue For
                    Dim condicion = If((t.Flags And FLAG_DISABLE_CONDITION) <> 0, Nothing, t.ConditionObj)
                    q.Entra(t.ToStateId, condicion)
                    ' a transition can enter, by number, a state of the machine under the state it goes to
                    If (t.Flags And FLAG_TO_NESTED_STATE_ID_IS_VALID) = 0 Then Continue For
                    For Each destino In q.Maquina.States.Where(Function(e) e IsNot Nothing AndAlso e.StateId = t.ToStateId AndAlso e.Generator IsNot Nothing)
                        For Each n In MaquinasBajo(destino.Generator) : porObjeto(n).Entra(t.ToNestedStateId, condicion) : Next
                    Next
                Next
            Next
        Next
    End Sub

    ''' <summary>The first machines found going down from <paramref name="desde"/> (none below another). A cited behavior on the way is noted.</summary>
    Private Function MaquinasBajo(desde As HkxVirtualObjectGraph_Class) As List(Of Integer)
        Dim r As New List(Of Integer), visto As New HashSet(Of Integer), pila As New Stack(Of HkxVirtualObjectGraph_Class)({desde})
        While pila.Count > 0
            Dim o = pila.Pop()
            If Not visto.Add(o.RelativeOffset) Then Continue While
            If o.ClassName = Havok.Canon.Objects.HkObj_HkbStateMachine.NombreDeClase Then r.Add(o.RelativeOffset) : Continue While
            If desde IsNot Raiz AndAlso o.ClassName = Havok.Canon.Objects.HkObj_HkbBehaviorReferenceGenerator.NombreDeClase Then EntraEnCitados = True
            For Each a In _grafo.Apuntados(o) : pila.Push(a.Destino) : Next
        End While
        Return r
    End Function

    ''' <summary>The clip generators reached from the graph's root by every pointer of each object but a machine's transitions, without going through a state of
    ''' <paramref name="cerrados"/>.</summary>
    Friend Function Alcanzados(cerrados As HashSet(Of Integer)) As HashSet(Of Integer)
        Dim r As New HashSet(Of Integer), visto As New HashSet(Of Integer), pila As New Stack(Of HkxVirtualObjectGraph_Class)({Raiz})
        While pila.Count > 0
            Dim o = pila.Pop()
            If cerrados.Contains(o.RelativeOffset) OrElse Not visto.Add(o.RelativeOffset) Then Continue While
            If o.ClassName = Havok.Canon.Objects.HkObj_HkbStateMachineTransitionInfoArray.NombreDeClase Then Continue While
            If o.ClassName = Havok.Canon.Objects.HkObj_HkbClipGenerator.NombreDeClase Then r.Add(o.RelativeOffset)
            For Each a In _grafo.Apuntados(o) : pila.Push(a.Destino) : Next
        End While
        Return r
    End Function

End Class

''' <summary>The condition of a transition (hkbExpressionCondition.expression / hkbStringCondition.conditionString), read only to say that it is FALSE for sure:
''' comparisons of variables and numbers with &amp;&amp;, ||, ! and parentheses, in three values (a variable that is not fixed is unknown). Anything else is not decided.</summary>
Friend NotInheritable Class CondicionDeTransicion

    Private Shared ReadOnly _piezas As New Text.RegularExpressions.Regex("\G\s*(\|\||&&|==|!=|<=|>=|<|>|\(|\)|!|-?\d+(?:\.\d*)?|[A-Za-z_]\w*)", Text.RegularExpressions.RegexOptions.Compiled)
    Private Shared ReadOnly _asignacion As New Text.RegularExpressions.Regex("^\s*(\w+)\s*=(?!=)", Text.RegularExpressions.RegexOptions.Compiled)

    ''' <summary>The variable an hkbExpressionData assigns («name = …»); Nothing when it assigns none.</summary>
    Friend Shared Function VariableAsignada(expresion As String) As String
        Dim m = _asignacion.Match(If(expresion, ""))
        Return If(m.Success, m.Groups(1).Value, Nothing)
    End Function

    Friend Shared Function EsFalsa(condicion As Havok.Canon.Objects.HkObj_HkbCondition, fijas As IReadOnlyDictionary(Of String, Double)) As Boolean
        If condicion Is Nothing Then Return False
        Dim texto = If(Havok.Canon.Objects.HkObj_HkbExpressionCondition.Leer(condicion.Graph, condicion.Source)?.Expression,
                       Havok.Canon.Objects.HkObj_HkbStringCondition.Leer(condicion.Graph, condicion.Source)?.ConditionString)
        If String.IsNullOrWhiteSpace(texto) Then Return False
        Dim piezas As New List(Of String), p = 0
        texto = texto.TrimEnd()
        While p < texto.Length
            Dim m = _piezas.Match(texto, p)
            If Not m.Success Then Return False
            piezas.Add(m.Groups(1).Value) : p = m.Index + m.Length
        End While
        Dim c As New CondicionDeTransicion(piezas, fijas)
        Dim r = c.O()
        Return Not c._mal AndAlso c._i = piezas.Count AndAlso r.HasValue AndAlso Not r.Value
    End Function

    Private ReadOnly _p As List(Of String), _fijas As IReadOnlyDictionary(Of String, Double)
    Private _i As Integer, _mal As Boolean

    Private Sub New(piezas As List(Of String), fijas As IReadOnlyDictionary(Of String, Double))
        _p = piezas : _fijas = fijas
    End Sub

    Private Function Es(t As String) As Boolean
        If _i >= _p.Count OrElse _p(_i) <> t Then Return False
        _i += 1
        Return True
    End Function

    Private Function O() As Boolean?
        Dim a = Y()
        While Es("||")
            Dim b = Y()
            a = a Or b
        End While
        Return a
    End Function

    Private Function Y() As Boolean?
        Dim a = Comparacion()
        While Es("&&")
            Dim b = Comparacion()
            a = a And b
        End While
        Return a
    End Function

    Private Function Comparacion() As Boolean?
        If Es("!") Then Return Not Comparacion()
        If Es("(") Then
            Dim r = O()
            If Not Es(")") Then _mal = True
            Return r
        End If
        Dim a = Valor()
        If _i < _p.Count Then
            Dim op = _p(_i)
            Select Case op
                Case "==", "!=", "<=", ">=", "<", ">"
                    _i += 1
                    Dim b = Valor()
                    If Not a.HasValue OrElse Not b.HasValue Then Return Nothing
                    Select Case op
                        Case "==" : Return a.Value = b.Value
                        Case "!=" : Return a.Value <> b.Value
                        Case "<=" : Return a.Value <= b.Value
                        Case ">=" : Return a.Value >= b.Value
                        Case "<" : Return a.Value < b.Value
                        Case Else : Return a.Value > b.Value
                    End Select
            End Select
        End If
        If Not a.HasValue Then Return Nothing
        Return a.Value <> 0
    End Function

    Private Function Valor() As Double?
        If _i >= _p.Count Then _mal = True : Return Nothing
        Dim t = _p(_i), v As Double
        _i += 1
        If Char.IsLetter(t(0)) OrElse t(0) = "_"c Then Return If(_fijas.TryGetValue(t, v), v, CType(Nothing, Double?))
        If Double.TryParse(t, Globalization.NumberStyles.Float, Globalization.CultureInfo.InvariantCulture, v) Then Return v
        _mal = True
        Return Nothing
    End Function

End Class

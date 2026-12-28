Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports System.Linq

' =====================================================================================================================================
' RanurasHkVis - the float slots «hkVis:<node>» of a Havok rig (hkaSkeleton.floatSlots) and the value a clip leaves in each (S8 3.4). The game hangs a
' visibility controller from each one (BShkVisibilityController: Skyrim SE 0x140BDE460, Fallout 4 0x1413A6C60): every frame, after the graph, it hides the node when
' its slot's value is exactly 0 and shows it otherwise.
'  - Before sampling, the clip fills its whole float track: Skyrim SE with 0 when the blendHint of the binding it plays with is 1, else with a mark, 0x7F7FFFEE, which is
'    not 0 (0x140AE8A5E..8AD5); Fallout 4 with the rig's referenceFloats (0x14155A067..A0F2).
'  - Then each float track goes to the slot the binding gives it, or track i to slot i when the binding has no such list (Skyrim SE 0x140B1D920; a paired clip that binds
'    by name has none, 0x140BBC840). A slot past the rig's is not written.
'  - In a blend (an additive clip always plays in one: over another, or over the rest pose the app shows it on) a source without a value does not count, nor does an
'    additive one that is 0: it adds nothing (0x140AEBC55..BD7A).
' Only spline animations have float tracks in the two games' files; another class writes none here.
' =====================================================================================================================================
Friend NotInheritable Class RanurasHkVis
    Private Const Prefijo As String = "hkVis:"
    ''' <summary>The mark of a slot nothing wrote (0x1419BA820).</summary>
    Friend Shared ReadOnly SinValor As Single = BitConverter.UInt32BitsToSingle(&H7F7FFFEEUI)

    ''' <summary>Each hkVis slot of the rig: its number and its node.</summary>
    Friend ReadOnly Nodos As (Ranura As Integer, Nodo As String)()
    Private ReadOnly _cuenta As Integer
    Private ReadOnly _referencia As Single()

    Private Sub New(nodos As (Ranura As Integer, Nodo As String)(), cuenta As Integer, referencia As Single())
        Me.Nodos = nodos : _cuenta = cuenta : _referencia = referencia
    End Sub

    ''' <summary>The hkVis slots of <paramref name="rig"/>; Nothing without any.</summary>
    Friend Shared Function DelRig(rig As Havok.Canon.Objects.HkObj_HkaSkeleton) As RanurasHkVis
        Return De(rig?.FloatSlots, rig?.ReferenceFloats)
    End Function

    ''' <summary>The same from the rig's two lists: the names of its float slots and their reference values.</summary>
    Friend Shared Function De(floatSlots As IReadOnlyList(Of String), referenceFloats As IReadOnlyList(Of Single)) As RanurasHkVis
        If floatSlots Is Nothing Then Return Nothing
        Dim nodos = floatSlots.Select(Function(n, i) (Ranura:=i, Nombre:=If(n, ""))).Where(Function(x) x.Nombre.StartsWith(Prefijo, StringComparison.OrdinalIgnoreCase)).
                                   Select(Function(x) (Ranura:=x.Ranura, Nodo:=x.Nombre.Substring(Prefijo.Length))).ToArray()
        If nodos.Length = 0 Then Return Nothing
        Return New RanurasHkVis(nodos, floatSlots.Count, If(referenceFloats, Array.Empty(Of Single)()).ToArray())
    End Function

    ''' <summary>The value each of <see cref="Nodos"/> has after the clip's generate at <paramref name="t"/>. <paramref name="ranuraDeCadaPista"/>: the binding's
    ''' floatTrackToFloatSlotIndices, empty for the local binding of a paired clip; <paramref name="blendHint"/>: the one of the binding it plays with.</summary>
    Friend Function Valores(clip As HkaSplineMuestreador, ranuraDeCadaPista As IReadOnlyList(Of Integer), blendHint As Integer, isSse As Boolean, t As Single) As Single()
        Dim salida(_cuenta - 1) As Single
        For i = 0 To _cuenta - 1
            salida(i) = If(isSse, If(blendHint = 1, 0.0F, SinValor), If(i < _referencia.Length, _referencia(i), 0.0F))
        Next
        If clip IsNot Nothing AndAlso clip.FloatTracks > 0 Then
            Dim pistas(clip.FloatTracks - 1) As Single
            If clip.FloatsAtTime(t, pistas) >= 0 Then
                Dim conLista = ranuraDeCadaPista IsNot Nothing AndAlso ranuraDeCadaPista.Count > 0
                For i = 0 To pistas.Length - 1
                    Dim r = If(conLista, If(i < ranuraDeCadaPista.Count, ranuraDeCadaPista(i), -1), i)
                    If r >= 0 AndAlso r < _cuenta Then salida(r) = pistas(i)
                Next
            End If
        End If
        Return Nodos.Select(Function(n) salida(n.Ranura)).ToArray()
    End Function

    ''' <summary>Whether a source that leaves <paramref name="valor"/> in a slot counts in a blend.</summary>
    Friend Shared Function CuentaEnMezcla(valor As Single, aditivo As Boolean) As Boolean
        Return valor <> SinValor AndAlso Not (aditivo AndAlso valor = 0.0F)
    End Function

    ''' <summary>The nodes that <paramref name="valores"/> of a clip hide, additive or not.</summary>
    Friend Function Ocultos(valores As Single(), aditivo As Boolean) As HashSet(Of String)
        Return Nodos.Where(Function(n, i) (valores(i) = 0.0F AndAlso CuentaEnMezcla(valores(i), aditivo)) OrElse SinValorOculta(valores(i))).
                     Select(Function(n) n.Nodo).ToHashSet(StringComparer.OrdinalIgnoreCase)
    End Function

    ''' <summary>False: a slot nothing wrote shows its node. DEBUG: ParityGate actor-hkvis's directed mutant takes the mark as 0.</summary>
    Private Shared Function SinValorOculta(valor As Single) As Boolean
#If DEBUG Then
        If valor = SinValor AndAlso Fo4GBufferConstants.GateMutantOn("actor-hkvis-unset-hides") Then Return True
#End If
        Return False
    End Function
End Class

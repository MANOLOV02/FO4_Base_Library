Option Strict On
Option Explicit On

Imports FO4_Base_Library.Canon.CanonInterpretacion

''' <summary>WHAT THE PIECES OF AN ACTOR PUT ON IT, FALLOUT 4 (RE-Tooling docs\art_object\re.md 4 and 6): the property 1 of an NPC_'s Object Template, piForcedInventory - the flame of Mister Handy, the lamp of the
''' pack brahmin. Its handler (0x14065FCD0; the table 0x142F09640 + 0x30) keeps a list of forms in the actor's instance ([inst+0x10]) that goes into the inventory after the outfit, what is not there already
''' (0x1405046DA..801, 0x14034DD40), and is equipped at the end of the second dressing, after the outfit and the power armor: all but the weapons (0x140CA9234..304).
''' <para>Gates: ParityGate forced-inventory-law, EstadoAbGate --pieces; oracle forced_inventory.tsv.gz (scripts\emu_forzado.py, the exe's own code).</para></summary>
Public Module ForcedInventoryLaw

    ''' <summary>piForcedInventory's index in the NPC_'s handler table.</summary>
    Public Const PropiedadForcedInventory As UShort = 1US

    ''' <summary>The operations of the actor's instance <paramref name="res"/> on the list, in the engine's order (OmodResolutionApplier.PropiedadesEnOrdenDelMotor); one with no form does nothing
    ''' (0x14065FCE2). The handler's other test (+0x170 of the form) is «yes» for an ARMO and for an LVLI (0x140262650, mov al, 1).</summary>
    Public Function OperationsOf(res As ObjectTemplateResolver.CombinationResolution) As List(Of (Operation As Byte, Item As UInteger))
        Dim r As New List(Of (Operation As Byte, Item As UInteger))
        For Each x In OmodResolutionApplier.PropiedadesEnOrdenDelMotor(res, "NPC_")
            If x.Propiedad Is Nothing OrElse x.Propiedad.[Property] <> PropiedadForcedInventory Then Continue For
            Dim item = x.Propiedad.LeerPropiedad().Value1FormID
            If item <> 0UI Then r.Add((CByte(x.Propiedad.PropertyFunctionType And CByte(3)), item))
        Next
        Return r
    End Function

    ''' <summary>The list the <paramref name="operations"/> leave (0x14065FD8A..FFB0): SET empties it and adds, ADD adds at the end, REM takes out the first entry of that form, 3 does nothing. A leveled
    ''' list (<paramref name="leveled"/> gives its result, drawn at that very moment, 0x140317630; Nothing = not a list) goes in as what it gave, so a later REM finds that and not the list.</summary>
    Public Function ItemsOf(operations As IEnumerable(Of (Operation As Byte, Item As UInteger)), leveled As Func(Of UInteger, IReadOnlyList(Of UInteger))) As List(Of UInteger)
        Dim r As New List(Of UInteger)
        For Each op In operations
            Select Case op.Operation
                Case 0, 2
                    If op.Operation = 0 Then r.Clear()
                    Dim dados = leveled(op.Item)
                    If dados Is Nothing Then r.Add(op.Item) Else r.AddRange(dados)
                Case 1
#If DEBUG Then
                    ' ParityGate forced-inventory-law's directed mutant: REM as the material swaps' handler does it (0x140421C32..CCA), every entry of the form
                    If Fo4GBufferConstants.GateMutantOn("frc-rem-all") Then r.RemoveAll(Function(x) x = op.Item)
#End If
                    r.Remove(op.Item)
            End Select
        Next
        Return r
    End Function

End Module

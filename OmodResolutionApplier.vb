Imports System.Linq
Imports FO4_Base_Library
Imports FO4_Base_Library.Canon.CanonInterpretacion

''' <summary>
''' Applies a CombinationResolution (from ObjectTemplateResolver) to a set of shapes by
''' walking visual Properties IN THE ENGINE'S ORDER (pre-S7 paso 7c, rv-81: <see cref="PropiedadesEnOrdenDelMotor"/> - priorities NAM1,
''' passes by operation type, the combination and its mothers then the included OMOD, NONE-type OMOD included) and dispatching to
''' ShapeMaterialOverrides. Before 7c it was the combination's properties then each OMOD of the target type, in record order
''' (pre_s7\out\r4_orden_motor.txt: 0 of 475.621 corpus branches change; 2 synthetic cases do).
'''
''' SET vs ADD semantics fall out naturally from this order: each ShapeMaterialOverrides.ApplyMaterialSwap
''' mutates the shape's current material in place, so a later ADD acts on whatever the previous SET left
''' there; a ColorRemappingIndex property goes into the instance's index by the engine's account (InstancePropertyLaw.OpFloat), which
''' ShapeMaterialOverrides.ApplyColorRemapIndex writes once per shape.
''' No vanilla case mixes SET+ADD inside a single combination's Properties (33 NPC_ cases
''' have multiple MSWPs of the same op kind), but the order-respecting walk handles both
''' cases uniformly.
'''
''' FormType context (passed by caller) tells the applier which PropertyIndex enum interprets
''' the property's idx — wbArmorPropertyEnum (idx 12 / 13) for ARMO, wbActorPropertyEnum
''' (idx 4 / 5) for NPC_. WEAP is parsed but ignored for shape rendering (weapon meshes are
''' a separate path).
'''
''' Properties that change no shape are silently skipped (Keywords, Weight, Value, Rating, etc.). ForcedInventory is one of
''' them here and is seen anyway: it puts garments on the actor (ForcedInventoryLaw), which come with shapes of their own.
'''
''' OMOD chunks (an OMOD with a non-empty ModelPath) are NOT applied here — they hang by their connect point, a different path
''' (the actor's tree, ConnectPointTreeLaw, pre-S7 F1-H0). They're logged with [OMOD-MESH-DEFERRED].
''' </summary>
Public Module OmodResolutionApplier

    Public Sub ApplyResolutionToShapes(res As ObjectTemplateResolver.CombinationResolution,
                                       formTypeContext As String,
                                       shapes As IEnumerable(Of IRenderableShape),
                                       pm As PluginManager,
                                       remap As ShapeMaterialOverrides.ColorRemapInputs)
        If res Is Nothing OrElse shapes Is Nothing OrElse pm Is Nothing Then Return
        If res.AppliedCombinations.Count = 0 AndAlso res.DirectProperties.Count = 0 AndAlso res.IncludedOmods.Count = 0 Then Return

        ' Materialize once up front. shapes may be a lazy LINQ sequence; every property below re-walks
        ' it (and ShapeMaterialOverrides re-walks it again per shape), so without this the source
        ' enumerable would be re-evaluated once per property. ToList makes downstream walks O(shapes).
        Dim shapeList = shapes.ToList()

        Dim logEnabled = Logger.Enabled
        If logEnabled Then
            Dim shapeCount = shapeList.Count
            Dim directCount = res.DirectProperties.Count
            Dim omodCount = res.IncludedOmods.Count
            Logger.LogLazy(Function() $"[OMOD-APPLY-ENTRY] ctx={formTypeContext} shapes={shapeCount} directProps={directCount} omods={omodCount}")
        End If

        ' pre-S7 paso 7c (rv-81, propuesta §2.10.13 «El orden de las propiedades, un dueño»): the engine's walk (PropiedadesEnOrdenDelMotor).
        For Each x In PropiedadesEnOrdenDelMotor(res, formTypeContext)
            ApplyOneProperty(x.Propiedad, formTypeContext, shapeList, pm, x.Fuente, remap, res, x.Include)
        Next
    End Sub

    ''' <summary>pre-S7 paso 7c (rv-81; pre_s7\out\r4_rv75_rv81.md §2.2; propuesta §2.10.13 «El orden de las propiedades, un dueño»): THE ONE
    ''' order in which the engine applies the properties of an Object Template instance - ARMO 0x140460510 -&gt; 0x140463930, NPC_ 0x14064E010
    ''' -&gt; 0x140662330, the same code (both called with r9b = 1):
    ''' <list type="number">
    ''' <item>the priorities: {0} and the NAM1 byte ([omod+0xC5], the OMOD loader 0x140433BA0, 0x140433C54 -&gt; 0x140433F01..F11) of every
    ''' included OMOD that is not a Mod Collection (form flag 0x80), ascending as SIGNED bytes (0x140463790 / 0x140662190: cmp cl, dil / jg,
    ''' 0x140463897..8A3; 0x140662426..431);</item>
    ''' <item>per priority p, the pass of operation type 0 (SET); then type 1 (MUL_ADD / REM) if any type-1 property was SEEN, then type 2
    ''' (ADD) if any type-2 was seen (0x14066272C..775); a property is seen while scanned, before the type and target filters, and the marks
    ''' are never reset (0x14066254B..57E);</item>
    ''' <item>in each pass: when p = 0 the combination's properties and then its mother's, its mother's mother's... (0x1406624C8..60E,
    ''' 0x1402478D0, 0x140254210; CombinationResolution.DirectProperties = ObjectTemplateResolver.PropiedadesDeLaCadena, in that order); then
    ''' every included OMOD, in the list's order, whose NAM1 is p (0x1406626E2..6F4) and whose target form type is NONE or the form's
    ''' (0x1406625AD..5BA; ARMO 0x140463EBF..ECC). The entries the list discards (phase 2) are not in the resolution; the index limit per
    ''' form (NPC_ 6, ARMO 0xE) is ApplyOneProperty's dispatch.</item>
    ''' </list>
    ''' ApplyResolutionToShapes walks it, and the AddonIndex (pre-S7 7d, ArmoAddonLaw.PedidoAddon) will fold it: one owner of the order.</summary>
    Public Function PropiedadesEnOrdenDelMotor(res As ObjectTemplateResolver.CombinationResolution, formTypeContext As String) As List(Of (Propiedad As Canon.IBloque_Properties4, Fuente As String, Include As Integer))
        Dim out As New List(Of (Propiedad As Canon.IBloque_Properties4, Fuente As String, Include As Integer))
        If res Is Nothing Then Return out
        Dim prioridad = Function(o As Canon.IOmod) CInt(CSByte(If(o.Priority > 127, CInt(o.Priority) - 256, CInt(o.Priority))))
        Dim omods = Enumerable.Range(0, res.IncludedOmods.Count).Where(Function(i) res.IncludedOmods(i) IsNot Nothing).ToList()
#If DEBUG Then
        ' mutant orden-sin-pasadas (pre-S7 paso 7c, ParityGate color-remap-law [ot-orden]): no passes by operation type (one pass per
        ' priority with every operation in record order) - the defect the first synthetic case of r4_orden_motor.txt shows
        Dim sinPasadas = Fo4GBufferConstants.GateMutantOn("orden-sin-pasadas")
#Else
        Dim sinPasadas = False
#End If
        Dim prios = New SortedSet(Of Integer) From {0}
        For Each i In omods
            If Not res.IncludedOmods(i).ModCollection Then prios.Add(prioridad(res.IncludedOmods(i)))
        Next
        Dim visto1 = False, visto2 = False
        Dim pasada = Sub(tipo As Integer, p As Integer)
                         Dim entra = Function(fn As Byte) As Boolean
                                         Dim op = fn And 3
                                         If op = 1 Then visto1 = True
                                         If op = 2 Then visto2 = True
                                         Return sinPasadas OrElse op = tipo
                                     End Function
                         If p = 0 Then
                             For Each prop In res.DirectProperties
                                 If entra(prop.PropertyFunctionType) Then out.Add((prop, "DIRECT", -1))
                             Next
                         End If
                         For Each i In omods
                             Dim o = res.IncludedOmods(i)
                             If prioridad(o) <> p Then Continue For
                             Dim tipoDeForma = ObjectTemplateResolver.OmodFormTypeSignature(o.DataFormType)
                             For Each prop In o.Properties
                                 Dim vista = DirectCast(prop, Canon.IBloque_Properties4)
                                 If Not entra(vista.PropertyFunctionType) Then Continue For
                                 If tipoDeForma <> "NONE" AndAlso tipoDeForma <> formTypeContext Then Continue For
                                 out.Add((vista, $"OMOD:{o.FormID:X8}", i))
                             Next
                         Next
                     End Sub
        For Each p In prios
            pasada(0, p)
            If sinPasadas Then Continue For
            If visto1 Then pasada(1, p)
            If visto2 Then pasada(2, p)
        Next
        Return out
    End Function

    ' ───────────────────────────── internals ─────────────────────────────

    Private Sub ApplyOneProperty(vista As Canon.IBloque_Properties4,
                                 formTypeContext As String,
                                 shapes As IEnumerable(Of IRenderableShape),
                                 pm As PluginManager,
                                 sourceTag As String,
                                 remap As ShapeMaterialOverrides.ColorRemapInputs,
                                 res As ObjectTemplateResolver.CombinationResolution,
                                 include As Integer)
        Dim prop = vista.LeerPropiedad()
        Dim logEnabled = Logger.Enabled
        ' Dispatch by (FormType context, PropertyIdx) — only visual properties produce side-effects.
        Dim dispatched As String = "SKIP"
        Select Case formTypeContext
            Case "ARMO"
                Select Case prop.PropertyIndex
                    Case 12US ' ColorRemappingIndex (Float)
                        dispatched = "CREMAP"
                    Case 13US ' MaterialSwaps (FormID,Int)
                        dispatched = "MSWP"
                End Select
            Case "NPC_"
                Select Case prop.PropertyIndex
                    Case 4US ' ColorRemappingIndex (NPC_) — 0 vanilla cases per dump v2 but supported
                        dispatched = "CREMAP"
                    Case 5US ' MaterialSwaps (FormID,Int)
                        dispatched = "MSWP"
                End Select
                ' WEAP / NONE — out of scope for shape rendering.
        End Select

        If logEnabled Then
            Dim propL = prop
            Dim srcL = sourceTag
            Dim ctxL = formTypeContext
            Dim dispL = dispatched
            Logger.LogLazy(Function() $"[OMOD-APPLY-PROP] src={srcL} ctx={ctxL} idx={propL.PropertyIndex} func={propL.FunctionType} v1=0x{propL.Value1FormID:X8}/v1f={propL.Value1:F3} v2f={propL.Value2:F3} → {dispL}")
        End If

        Select Case dispatched
            Case "CREMAP"
                ApplyColorRemapProp(vista, prop.Value1, formTypeContext, remap, InstancePropertyLaw.RangoDe(res, include))
            Case "MSWP"
                ApplyMswpProp(prop, pm, sourceTag, remap)
        End Select
    End Sub

    ''' <summary>Ola 0c pto 17 (resultado5 rev-03 cierre, rev-23): an OMOD MaterialSwaps property edits the instance's swap list (ARMO
    ''' InstanceData vt+0x50 0x140461150 -&gt; [+0x18]) with the handler 0x140421B60's law (ShapeMaterialOverrides.EditInstanceSwaps), only
    ''' when the form is an MSWP (0x140421B7B, form type 0x91); ShapeMaterialOverrides.ApplyModelMaterial applies the list after the
    ''' model's swap, in order (0x140255F8E, 0x140255FB1..020).</summary>
    Private Sub ApplyMswpProp(prop As OMOD_Property,
                              pm As PluginManager,
                              sourceTag As String,
                              remap As ShapeMaterialOverrides.ColorRemapInputs)
        Dim mswpFid = prop.Value1FormID
        If mswpFid = 0UI Then Return
        Dim rec = pm?.GetRecord(mswpFid)
        If rec Is Nothing OrElse rec.Header.Signature <> "MSWP" Then Return       ' 0x140421B7B: form type 0x91 only
        ShapeMaterialOverrides.EditInstanceSwaps(remap.InstanceSwaps, CInt(prop.FunctionType), mswpFid)
    End Sub

    ''' <summary>An OMOD ColorRemappingIndex property on the instance's index (InstancePropertyLaw.OpFloat; ARMO 0x140463370 -&gt; [inst+0x44], NPC_ 0x1406600D0 -&gt; [inst+0x30]), which
    ''' ShapeMaterialOverrides.ApplyColorRemapIndex writes once per shape. The «base» a MUL_ADD multiplies is the form's base instance's index: FLT_MAX in an ARMO (its instance is born with it and no
    ''' loader writes it), 0 in an NPC_ (it has no base instance, 0x1402623E0, 0x14066011A).</summary>
    Private Sub ApplyColorRemapProp(vista As Canon.IBloque_Properties4, valor1 As Single, formTypeContext As String,
                                    remap As ShapeMaterialOverrides.ColorRemapInputs, rango As Byte)
        Dim base = If(formTypeContext = "NPC_", 0.0F, InstancePropertyLaw.SinIndice)
#If DEBUG Then
        ' ParityGate color-remap-law [cri-forms]'s directed mutant: an ARMO's base index 0, as an NPC_'s
        If Fo4GBufferConstants.GateMutantOn("cri-base-cero") Then base = 0.0F
#End If
        remap.Instance = InstancePropertyLaw.OpFloat(valor1, vista.PropertyFunctionType, InstancePropertyLaw.Paso16(vista.PropertyStep, InstancePropertyLaw.VersionDelNodo(vista.Node)),
                                                     remap.Instance, base, rango)
    End Sub

End Module

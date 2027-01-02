' Conversion de familia de shader (BSLightingShaderProperty <-> BSEffectShaderProperty), predicado de
' re-apuntado por ref, y la ley de "que secuencia anima a esta shape" (Clone/Split agregan, Convert niega,
' Remove quita). Vive en la LIBRERIA y no en un Form por la misma razon que RemoveShaderAndOrphanClosure:
' es cirugia sobre el grafo de bloques y los gates tienen que ejercitar el CODIGO REAL.
Imports MaterialLib
Imports NiflySharp
Imports NiflySharp.Blocks
Imports NiflySharp.Helpers
Imports NiflySharp.Structs

Partial Public Class Nifcontent_Class_Manolo

#Region "Vocabulario del NIF"

    ''' <summary>Vocabulario de flags/shader que habla ESTE archivo. Es el eje de toda ley nueva de la conversion
    ''' (nunca Config_App): la misma escalera que <c>FO4UnifiedMaterial_Class.EnsureShaderGameType</c> y que
    ''' <c>BSLightingShaderProperty.BeforeSync</c> (stream 155 = FO76/SF, >= 130 = FO4, resto = Skyrim).</summary>
    Public Enum VocabularioDeShader
        Fo4
        Skyrim
        NoSoportado
    End Enum

    Public Function Vocabulario() As VocabularioDeShader
        Dim s = Header.Version.StreamVersion
        If s = 155 Then Return VocabularioDeShader.NoSoportado
        If s >= 130 Then Return VocabularioDeShader.Fo4
        Return VocabularioDeShader.Skyrim
    End Function

#End Region

#Region "Re-apuntado de shader / alpha por ref (las dos familias)"

    ''' <summary>La shape admite que se le re-apunte el shader y el NiAlphaProperty POR REF: BSTriShape family o
    ''' NiGeometry family (NiTriShape/NiTriStrips/BSLODTriShape: <c>NiGeometry.ShaderPropertyRef</c> y
    ''' <c>AlphaPropertyRef</c> son escribibles en la clase concreta; el get-only es solo la vista INiShape), y NI
    ''' el shader NI el alpha aparecen en la lista <c>Properties</c>. Si aparecen, <c>GetShader</c> /
    ''' <c>IsBlockReferenced</c> los siguen viendo desde la lista y re-apuntar el ref no alcanza.
    ''' <para>⛔ SEDE UNICA: la usan Convert renderable, Make helper y Convert shader.</para></summary>
    Public Function AdmiteReapuntarPorRef(shape As INiShape) As Boolean
        ' Familias que la app SOPORTA (sede: ShapeGeometryFactory.IsSupported — BSTriShape y subclases, NiTriShape,
        ' NiTriStrips, BSLODTriShape). NiParticleSystem/NiParticles/BSStripParticleSystem tambien son NiGeometry y quedan
        ' afuera aca, nunca en una excepcion mas abajo.
        If Not ShapeGeometryFactory.IsSupported(shape) Then Return False
        If Not (TypeOf shape Is BSTriShape OrElse TypeOf shape Is NiGeometry) Then Return False
        If shape.Properties IsNot Nothing Then
            For Each r In shape.Properties.References
                Dim b = GetBlock(Of NiObject)(r)
                If TypeOf b Is INiShader OrElse TypeOf b Is NiAlphaProperty Then Return False
            Next
        End If
        Return True
    End Function

    Private Shared Function RefDeShaderEscribible(shape As INiShape) As NiBlockRef(Of BSShaderProperty)
        Dim bs = TryCast(shape, BSTriShape)
        If bs IsNot Nothing Then Return bs.ShaderPropertyRef
        Dim geo = TryCast(shape, NiGeometry)
        If geo IsNot Nothing Then Return geo.ShaderPropertyRef
        Throw New NotSupportedException($"'{shape?.Name?.String}': shader re-pointing requires a BSTriShape or NiGeometry family shape.")
    End Function

    Private Shared Sub AsignarRefDeShader(shape As INiShape, indice As Integer)
        Dim nuevo As New NiBlockRef(Of BSShaderProperty) With {.Index = indice}
        Dim bs = TryCast(shape, BSTriShape)
        If bs IsNot Nothing Then bs.ShaderPropertyRef = nuevo : Return
        Dim geo = TryCast(shape, NiGeometry)
        If geo IsNot Nothing Then geo.ShaderPropertyRef = nuevo : Return
        Throw New NotSupportedException($"'{shape?.Name?.String}': shader re-pointing requires a BSTriShape or NiGeometry family shape.")
    End Sub

    ''' <summary>Engancha un shader RECIEN CONSTRUIDO a una shape que no tiene ninguno. Alta comun de
    ''' <see cref="CrearShaderVacio"/> y de la conversion de familia.</summary>
    Private Function AdjuntarShaderNuevo(shape As INiShape, shad As BSShaderProperty) As Integer
        Dim r = RefDeShaderEscribible(shape)
        If r IsNot Nothing AndAlso Not r.IsEmpty() Then
            Throw New InvalidOperationException($"'{shape.Name?.String}' already references a shader block (index {r.Index}).")
        End If
        Dim idx = AddBlock(shad)
        AsignarRefDeShader(shape, idx)
        FO4UnifiedMaterial_Class.EnsureShaderGameType(shad, Me)
        Return idx
    End Function

    ''' <summary>Crea el <c>BSLightingShaderProperty</c> vacio + su <c>BSShaderTextureSet</c> de 8 slots y los
    ''' engancha a la shape (boton "Make shape renderable" de WM). Name VACIO = material embebido.
    ''' <para>El assert se conserva: <c>GetShader</c> devuelve Nothing tambien cuando el ref apunta fuera de rango
    ''' o a un bloque que no es <c>INiShader</c>; sin el, ese caso pasaria de fallar ruidoso a orfanar el bloque
    ''' referenciado en silencio.</para></summary>
    Public Sub CrearShaderVacio(shape As INiShape)
        If Not AdmiteReapuntarPorRef(shape) Then
            Throw New NotSupportedException($"'{shape?.Name?.String}': the shape does not allow re-pointing its shader by reference.")
        End If
        Dim r = RefDeShaderEscribible(shape)
        If r IsNot Nothing AndAlso Not r.IsEmpty() Then
            Throw New InvalidOperationException(
                $"'{shape.Name?.String}' resolves no shader but ShaderPropertyRef={r.Index}: " &
                "the ref points to a missing block or to one that is not an INiShader.")
        End If
        Dim shad As New BSLightingShaderProperty With {.Name = New NiStringRef("")}
        AdjuntarShaderNuevo(shape, shad)
        ' Skinned sigue a la geometria, la misma ley que la conversion (nifly CreateSkinning :4695-4697): el default de
        ' nif.xml no lo trae y una shape con skin sin el bit no se deforma con el esqueleto.
        ShaderHelper.SetFlagSF1(shad, ShaderHelper.SkinnedFlagValue(shad), shape.IsSkinned)
        Dim texset As New BSShaderTextureSet With {.Textures = New List(Of NiString4)}
        shad.TextureSetRef = New NiBlockRef(Of BSShaderTextureSet) With {.Index = AddBlock(texset)}
        FO4UnifiedMaterial_Class.EnsureTextureSetSlots(texset)
    End Sub

#End Region

#Region "Cadenas de controllers y la ley de secuencias"

    ''' <summary>La cadena Controller → NextController → … colgada de <paramref name="raiz"/>, en orden.</summary>
    Public Function CadenaDeControllers(raiz As NiBlockRef(Of NiTimeController)) As List(Of NiTimeController)
        Dim cadena As New List(Of NiTimeController)
        Dim vistos As New HashSet(Of NiTimeController)(System.Collections.Generic.ReferenceEqualityComparer.Instance)
        Dim actual = GetBlock(Of NiTimeController)(raiz)
        While actual IsNot Nothing AndAlso vistos.Add(actual)
            cadena.Add(actual)
            actual = GetBlock(Of NiTimeController)(actual.NextController)
        End While
        Return cadena
    End Function

    ''' <summary>Takes <paramref name="quitar"/> out of <paramref name="dueno"/>'s controller chain; the others keep their order.</summary>
    Friend Sub SacarControladores(dueno As NiObjectNET, quitar As HashSet(Of NiTimeController))
        If dueno?.Controller Is Nothing OrElse quitar.Count = 0 Then Return
        Dim quedan As New List(Of (C As NiTimeController, Indice As Integer))
        Dim r = dueno.Controller
        For Each c In CadenaDeControllers(dueno.Controller)
            If Not quitar.Contains(c) Then quedan.Add((c, r.Index))
            r = c.NextController
        Next
        dueno.Controller = New NiBlockRef(Of NiTimeController) With {.Index = If(quedan.Count = 0, -1, quedan(0).Indice)}
        For k = 0 To quedan.Count - 1
            quedan(k).C.NextController = New NiBlockRef(Of NiTimeController) With {.Index = If(k + 1 < quedan.Count, quedan(k + 1).Indice, -1)}
        Next
    End Sub

    ''' <summary>S6 audit r1 au-01: <paramref name="o"/>'s OWN controller chain as the loaded scene has it - its file chain (CadenaDeControllers),
    ''' empty for a geometry Skyrim SE's loader built, whose new object carries no chain (SseLoaderLaw.OwnChainAndExtraAfterLoad, V10 c). The one
    ''' read of an object's own chain by the laws of the loaded scene (VisitarPorTarget, NifSceneVisibility.VisibleAtRest, NodeRestLayer).</summary>
    Public Function LoadedOwnChain(o As NiObjectNET) As List(Of NiTimeController)
        If Not HasLoadedOwnChain(o) Then Return New List(Of NiTimeController)
        Return CadenaDeControllers(o.Controller)
    End Function

    ''' <summary>S6 audit r2 au-15 (user decision of 5-dec-2026, "leer como RaceMenu"): DOES <paramref name="o"/> CARRY ITS FILE'S EXTRA DATA IN
    ''' THE LOADED SCENE - SseLoaderLaw.OwnChainAndExtraAfterLoad, the one owner (a geometry Skyrim SE's loader built, or an object it took out
    ''' of its node, has none: V10 c, P-V-1). The readers of the loaded 3D's extra data that live outside the library (NPC Manager's skee
    ''' MASKT and BODYTRI readers: skee reads them from the loaded object, TintMaskInterface.cpp:180-185, BodyMorphInterface.cpp:694-698)
    ''' ask it; False for Nothing.</summary>
    Public Function ExtraDataAfterLoad(o As NiObjectNET) As Boolean
        If o Is Nothing Then Return False
        Return SseLoaderLaw.OwnChainAndExtraAfterLoad(o, Me)
    End Function

    ''' <summary>LoadedOwnChain is not empty's cheap test (no allocation): the file's link and the loader's owner.</summary>
    Public Function HasLoadedOwnChain(o As NiObjectNET) As Boolean
        If o Is Nothing OrElse o.Controller Is Nothing OrElse o.Controller.IsEmpty() Then Return False
        Return SseLoaderLaw.OwnChainAndExtraAfterLoad(o, Me)
    End Function

    ''' <summary>Las TRES cadenas de controllers que pueden animar a una shape: la de la shape misma, la de su
    ''' shader y la de su NiAlphaProperty.</summary>
    Public Function CadenasDeShape(shape As INiShape) As (DeShape As List(Of NiTimeController), DeShader As List(Of NiTimeController), DeAlpha As List(Of NiTimeController))
        Dim deShape = CadenaDeControllers(shape.Controller)
        Dim deShader = CadenaDeShader(shape)
        Dim deAlpha = CadenaDeAlpha(shape)
        Return (deShape, deShader, deAlpha)
    End Function

    ''' <summary>The shader's controller chain of <paramref name="shape"/> - CadenasDeShape's DeShader, its one owner; empty without a
    ''' shader. Read alone by MaterialData.ShaderChain (C10), once per frame and shape.</summary>
    Public Function CadenaDeShader(shape As INiShape) As List(Of NiTimeController)
        Dim shad = TryCast(GetShader(shape), NiObjectNET)
        Return If(shad Is Nothing, New List(Of NiTimeController), CadenaDeControllers(shad.Controller))
    End Function

    ''' <summary>The NiAlphaProperty's controller chain of <paramref name="shape"/> - CadenasDeShape's DeAlpha, its one owner; empty without
    ''' the property. Read alone by MaterialData.ShaderChain (ola 0c pto 13: the BSNiAlphaPropertyTestRefController at rest), once per
    ''' frame and shape.</summary>
    Public Function CadenaDeAlpha(shape As INiShape) As List(Of NiTimeController)
        Dim alp = GetBlock(Of NiAlphaProperty)(shape.AlphaPropertyRef)
        Return If(alp Is Nothing, New List(Of NiTimeController), CadenaDeControllers(alp.Controller))
    End Function

    ''' <summary>S6 F3.1 (D5; the two games, ronda 2 rv-01): THE SEAT of the Target law - every controller the frame runs, grouped by the
    ''' block it writes, its Target ([ctl+0x38] = the file's, NiTimeController::LinkObject SSE 0x140EF7F80 at 0x140EF7FC8..FD0, FO4 0x1416CAB10
    ''' at 0x1416CAB60; no type test), each list in the frame's order: from the objects the model loader hangs (GameAttachLaw.LoaderRootObjects: the
    ''' root the loader takes, audit r1 au-01) the object's own chain (as the loaded scene has it, LoadedOwnChain), then a node's children in the order of its array (NiNode::UpdateDownwardPass SSE 0x140EE24D0:
    ''' 0x140EE24E8..2516, then 0x140EE2570..258C; FO4 0x1416BEFE0: 0x1416BEFE6..F036; lot V3), and in a geometry its own chain (NiAVObject
    ''' SSE 0x140EE0B30 / FO4 0x1416C8830) then its shader property's and then its NiAlphaProperty's (BSGeometry SSE 0x140EFC6E0 -&gt;
    ''' 0x140EFC7A0: [geo+0x128] 0x140EFC7BD..7D3, then [geo+0x120] 0x140EFC7D9..7F2; FO4 0x1416D52E0 -&gt; 0x1416D5430: [geo+0x138]
    ''' 0x1416D544F..5465, then [geo+0x130] 0x1416D546B..5484). The properties run whenever they have controllers: their bit (SSE 18 of [+0xF4],
    ''' FO4 46 of [+0x108]) is set by PostLinkObject on every geometry loaded from the file whose property has controllers (SSE BSGeometry
    ''' 0x140EFCB91 / BAE, NiGeometry 0x140F0B9E1 / 9FE; FO4 BSGeometry 0x1416D5990 / 59AA and NiGeometry 0x1416E95FB / 9615, lot V5). A
    ''' controller that runs more than once in a frame (a property two geometries share) is kept at its last run: the value the frame ends
    ''' with is the last write of each variable. Depends only on the NIF's blocks: its readers read it from the NIF's seat, made once
    ''' (NifStaticState.ControllersByTarget, propuesta_rendimiento_nif unit 2); this is its one writer (the gates call it for the law alone).</summary>
    Public Function ControladoresPorTarget() As Dictionary(Of NiObject, List(Of NiTimeController))
        Dim porTarget As New Dictionary(Of NiObject, List(Of NiTimeController))(System.Collections.Generic.ReferenceEqualityComparer.Instance)
        If Blocks Is Nothing OrElse Blocks.Count = 0 Then Return porTarget
        Dim enCamino As New HashSet(Of NiObject)(System.Collections.Generic.ReferenceEqualityComparer.Instance)
        Using NifStaticState.Ambito(Me)                                                              ' pre-S7 paso 9: one Link for the walk (rv-37)
            For Each raiz In GameAttachLaw.LoaderRootObjects(Me)
                VisitarPorTarget(raiz, porTarget, enCamino)
            Next
        End Using
        Return porTarget
    End Function

    ''' <summary>ControladoresPorTarget's walk of one object (its own chain, a geometry's properties, a node's children); <paramref name="enCamino"/>
    ''' guards a cycle of the file's links, not a second parent (the engine updates an object from each parent that has it).</summary>
    Private Sub VisitarPorTarget(o As NiObject, porTarget As Dictionary(Of NiObject, List(Of NiTimeController)), enCamino As HashSet(Of NiObject))
        Dim net = TryCast(o, NiObjectNET)
        If net Is Nothing Then Return
        ' audit r2 au-17: a child Skyrim SE's loader took out of its node (P-V-1, SetAt(i, null) 0x14101BB89..B94) is a null child - neither its
        ' own chain nor its properties' run (as the walks of NifSceneVisibility skip it, SseUpdateLaw.RemovedByLoader)
        If SseLoaderLaw.RemovedByLoader(o, Me) OrElse Not enCamino.Add(o) Then Return
        If HasLoadedOwnChain(net) Then CorrerCadenaPorTarget(net, porTarget)                  ' a geometry the SSE loader built: no own chain (au-01)
        Dim shp = TryCast(o, INiShape)
        If shp IsNot Nothing Then
            Dim sh = TryCast(GetShader(shp), NiObjectNET)
            If sh IsNot Nothing Then CorrerCadenaPorTarget(sh, porTarget)
            Dim alp = GetBlock(Of NiAlphaProperty)(shp.AlphaPropertyRef)
            If alp IsNot Nothing Then CorrerCadenaPorTarget(alp, porTarget)
        End If
        Dim nd = TryCast(o, NiNode)
        If nd IsNot Nothing Then
            ' pre-S7 paso 9 (rv-36 table C): the engine's update walks the linked scene - the children it holds (NifLinkLaw)
            For Each c In NifLinkLaw.EngineChildren(Me, NifLinkLaw.Arbol(Me), nd)
                VisitarPorTarget(c, porTarget, enCamino)
            Next
        End If
        enCamino.Remove(o)
    End Sub

    ''' <summary>One chain run: each controller to its Target's list, at the end (a controller already there moves to the end: its last run).</summary>
    Private Sub CorrerCadenaPorTarget(duenio As NiObjectNET, porTarget As Dictionary(Of NiObject, List(Of NiTimeController)))
        If duenio.Controller Is Nothing OrElse duenio.Controller.Index < 0 Then Return      ' no chain (most objects): nothing to walk
        For Each c In CadenaDeControllers(duenio.Controller)
            Dim t = GetBlock(Of NiObject)(c.Target)
            If t Is Nothing Then Continue For
            Dim l As List(Of NiTimeController) = Nothing
            If Not porTarget.TryGetValue(t, l) Then
                l = New List(Of NiTimeController)
                porTarget(t) = l
            End If
            l.RemoveAll(Function(x) x Is c)
            l.Add(c)
        Next
    End Sub

    ''' <summary>S6 F3.1: the two lists of the rest law of <paramref name="shape"/> from the seat - the controllers whose Target is its shader
    ''' property and those whose Target is its NiAlphaProperty (empty without the block or without such controllers).</summary>
    Public Function ListasDeReposo(shape As INiShape, porTarget As Dictionary(Of NiObject, List(Of NiTimeController))) As (DeShader As List(Of NiTimeController), DeAlpha As List(Of NiTimeController))
        Dim vacia = Function() New List(Of NiTimeController)
        Dim sh = TryCast(GetShader(shape), NiObject)
        Dim alp = GetBlock(Of NiAlphaProperty)(shape.AlphaPropertyRef)
        Dim ls As List(Of NiTimeController) = Nothing, la As List(Of NiTimeController) = Nothing
        If sh Is Nothing OrElse porTarget Is Nothing OrElse Not porTarget.TryGetValue(sh, ls) Then ls = vacia()
        If alp Is Nothing OrElse porTarget Is Nothing OrElse Not porTarget.TryGetValue(alp, la) Then la = vacia()
        Return (ls, la)
    End Function

    ''' <summary>C10, S6 F3.2 (the one contract of the two games, ronda 2 rv-01): THE MATERIAL AT REST - what the controllers whose Target is
    ''' the shape's shader property (<paramref name="shaderControllers"/>) and its NiAlphaProperty (<paramref name="alphaControllers"/>) write at
    ''' the clock's origin (ControllerRestLaw), in the frame's order (ControladoresPorTarget: the shader property's run first, 0x140EFC7BD /
    ''' 0x1416D544F), each component's last write winning. <paramref name="target"/>: the shader property's class and its material's
    ''' (RestTarget.ForShader); <paramref name="isSse"/>: the game of the law, the NIF's (NifSceneVisibility.TracedEngine, user decision P-r2-2).
    ''' <list type="bullet">
    ''' <item>A controller writes only when its interpolator gives a value (the Updates' `test al, al`: SSE 0x14157BF94, 0x14157C615,
    ''' 0x14157ACE0, 0x14157B95D, 0x14157CB02; FO4 0x14224BAF4, 0x14224C15D, 0x14224A884, 0x14224B4ED, 0x14224C69F).</item>
    ''' <item>BSNiAlphaPropertyTestRefController (SSE 0x14157CA50 -&gt; [Target+0x32], FO4 0x14224C5C0 -&gt; [Target+0x2A], no type test, lot
    ''' V8): on its NiAlphaProperty the threshold (TestRefAtRest); on any other class not applied, with its notice (user decision P-r2-1).</item>
    ''' <item>THE MATRIX of the law's game (ShaderControllerMatrix.SseRow / Fo4Row, generated from each exe by s6d_matrix.py): the fields of
    ''' the row, or outside a field - not applied, with its notice (user decision P-S6-1), or (Fallout 4) nothing at all - the lighting float
    ''' Update's class gate (vfunc +0x28 of the material, 0x14224A8D9..912: var 3 only with class 7, 4..7 with 0xB, 8 with 1, 16..19 with 0xA,
    ''' which no class returns; S6 F3-FO4.2, its one seat - MaterialData.RestWrites has no gate). D1: effect var 5 on an effect is SetAlpha,
    ''' maxss(v, 0) (Skyrim SE 0x14152ADF7, Fallout 4 0x142178957): -0 and negatives give +0; on lighting the raw value (SSE 0x14151D560 /
    ''' 0x14217C784). cosf only on effect vars 1 / 2 (0x14157BFEF..BFF5 / 0x14224BB4F..5F). Fallout 4's effect colour: each component +0 unless
    ''' &gt;= 0 (comiss / jae 0x14224C165..19D: a NaN too). The lighting ushort controller writes nothing (0x14157B3C0 / 0x14224AF70 = ret 0).
    ''' A Target of any other class (another property or none: RestTargetKind.Other, P-I2-1 / P-I2-2) gives no row, is not written and is told
    ''' with its class; a lighting block whose Shader Type the factory
    ''' builds no class for gives no row either: the factory gives no material (Skyrim SE SseLightingConstants.FactoryClass, 0x141524848; Fallout 4 0x1421CEE71)
    ''' and LoadBinary reads through the null (Skyrim SE 0x14151894E, Fallout 4 0x142178CD6): no Update ever runs on it (the shape is not drawn, user decision P-I3-1).</item>
    ''' </list> Friend: MaterialRest is the library's.</summary>
    Friend Function MaterialAtRest(shaderControllers As List(Of NiTimeController), alphaControllers As List(Of NiTimeController),
                                   target As RestTarget, isSse As Boolean, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As MaterialRest
        Dim sinShader = shaderControllers Is Nothing OrElse shaderControllers.Count = 0
        Dim sinAlpha = alphaControllers Is Nothing OrElse alphaControllers.Count = 0
        If sinShader AndAlso sinAlpha Then Return MaterialRest.None
        Dim r As New MaterialRest()
        If Not sinShader Then
            For Each c In shaderControllers : ReposoDeUnControlador(r, c, target, isSse, lectura) : Next
        End If
        If Not sinAlpha Then
            Dim alfa As New RestTarget(RestTargetKind.AlphaProperty, NameOf(NiAlphaProperty), -1)
            For Each c In alphaControllers : ReposoDeUnControlador(r, c, alfa, isSse, lectura) : Next
        End If
        Return r
    End Function

    ''' <summary>MaterialAtRest's law for one controller <paramref name="c"/> whose Target is <paramref name="target"/>.</summary>
    Private Sub ReposoDeUnControlador(r As MaterialRest, c As NiTimeController, target As RestTarget, isSse As Boolean, lectura As SseOwnGraphLaw.GraphReading)
        Dim tr = TryCast(c, BSNiAlphaPropertyTestRefController)
        If tr IsNot Nothing Then
            Dim tv = ControllerRestLaw.FloatAtRest(tr, GetBlock(tr.Interpolator), Me, lectura)
            If Not tv.HasValue Then Return
            If target.Kind = RestTargetKind.AlphaProperty Then
                r.SetValue(RestVariable.AlphaTestRef, ControllerRestLaw.TestRefAtRest(tv.Value))
            Else
                r.NoteOutside(New RestOutsideWrite(NameOf(BSNiAlphaPropertyTestRefController), Nothing, NombreDeTarget(target, isSse), Nothing))
            End If
            Return
        End If
        Dim sc = TryCast(c, NiSingleInterpController)
        If sc Is Nothing Then Return
        Dim ctl As ShaderControllerMatrix.MatrixController, variable As UInteger, esColor As Boolean
        Select Case True
            Case TypeOf c Is BSEffectShaderPropertyFloatController
                ctl = ShaderControllerMatrix.MatrixController.EffectFloat : variable = CUInt(DirectCast(c, BSEffectShaderPropertyFloatController).ControlledVariable)
            Case TypeOf c Is BSEffectShaderPropertyColorController
                ctl = ShaderControllerMatrix.MatrixController.EffectColor : variable = CUInt(DirectCast(c, BSEffectShaderPropertyColorController).ControlledColor) : esColor = True
            Case TypeOf c Is BSLightingShaderPropertyFloatController
                ctl = ShaderControllerMatrix.MatrixController.LightingFloat : variable = CUInt(DirectCast(c, BSLightingShaderPropertyFloatController).ControlledVariable)
            Case TypeOf c Is BSLightingShaderPropertyColorController
                ctl = ShaderControllerMatrix.MatrixController.LightingColor : variable = CUInt(DirectCast(c, BSLightingShaderPropertyColorController).ControlledColor) : esColor = True
            Case Else
                Return                                                      ' the ushort controller (ret 0) and any other: no material write
        End Select
        Dim interp = GetBlock(sc.Interpolator)
        Dim valores As Single()
        If esColor Then
            Dim p = ControllerRestLaw.Point3AtRest(sc, interp, Me, lectura)
            If Not p.HasValue Then Return
            valores = {p.Value.X, p.Value.Y, p.Value.Z}
        Else
            Dim f = ControllerRestLaw.FloatAtRest(sc, interp, Me, lectura)
            If Not f.HasValue Then Return
            valores = {f.Value}
        End If
        ' the row's target: 0 the effect property, 1..13 the lighting property by its material's class, the last one the NiAlphaProperty
        Dim fila As Integer
        Select Case target.Kind
            Case RestTargetKind.EffectProperty : fila = 0
            Case RestTargetKind.LightingProperty
                ' no material: LoadBinary reads through the null (Skyrim SE FactoryClass, 0x14151894E; Fallout 4 0x1421CEE71 -&gt; 0x142178CD6)
                If target.MaterialClass < 0 Then Return
                fila = If(isSse, 1 + target.MaterialClass, ShaderControllerMatrix.Fo4TargetOfClass(target.MaterialClass))
                If fila < 1 Then Return                                     ' a class value no material of Fallout4.exe returns (vfunc +0x28)
            Case RestTargetKind.AlphaProperty : fila = ShaderControllerMatrix.TargetCount - 1
            Case Else
                ' S6 (user decisions P-I2-1 / P-I2-2 of 5-dec-2026): a Target that is not a lighting or effect shader property - another
                ' property class (sky, water...) or no property (a node, a NiExtraData, a BSShaderTextureSet): no row; not written, told with
                ' its class
                r.NoteOutside(New RestOutsideWrite(c.GetType().Name, variable, NombreDeTarget(target, isSse), Nothing))
                Return
        End Select
        Dim row = If(isSse, ShaderControllerMatrix.SseRow(ctl, variable, fila), ShaderControllerMatrix.Fo4Row(ctl, variable, fila))
        If row.Outside IsNot Nothing AndAlso (row.Writes Is Nothing OrElse row.Writes.Length = 0) Then
#If DEBUG Then
            ' ShadowGate --outside-field-notice [outside-field]'s directed mutant (S6 G3): the row outside a field written as before S6 (the
            ' variable by the controller's class) and not told.
            If Fo4GBufferConstants.GateMutantOn("outside-field-written") Then PorClaseDelControlador(r, ctl, variable, valores, target) : Return
#End If
            r.NoteOutside(New RestOutsideWrite(c.GetType().Name, variable, NombreDeTarget(target, isSse), row.Outside))
            Return
        End If
        ' Fallout 4's class gate (S6 F3-FO4.2, 0x14224A8E2..912): the engine writes nothing, and nothing is told
        If row.Writes Is Nothing Then Return
        For Each w In row.Writes
            Dim x = ValorDeFila(row.Transform, valores(If(valores.Length = 1, 0, w.Dword)))
            ' a dword written in part (P-S6-1): the byte of the value's bits the field holds
            If w.ByteIndex >= 0 Then x = CSng((BitConverter.SingleToInt32Bits(x) >> (8 * w.ByteIndex)) And &HFF)
            r.SetComponent(w.Variable, w.Component, x)
        Next
        ' the rest of a dword written in part lies in padding: not written, told (P-S6-1)
        If row.Outside IsNot Nothing Then r.NoteOutside(New RestOutsideWrite(c.GetType().Name, variable, NombreDeTarget(target, isSse), row.Outside))
    End Sub

    ''' <summary>S6 (user decisions P-I2-1 and P-I2-2 of 5-dec-2026): the controllers of the frame (<paramref name="porTarget"/>, the seat
    ''' ControladoresPorTarget) whose Target is not a lighting or effect shader property nor a NiAlphaProperty - no shape's material law reads
    ''' them (ListasDeReposo takes the lists of a shape's two properties): another property class (a sky or water shader property, whose shape
    ''' the loader does not take) or no property at all (a node, a NiExtraData, a BSShaderTextureSet; NiTimeController::LinkObject does not test
    ''' the Target's type, SSE 0x140EF7FC8..FD0, FO4 0x1416CAB60). Each one through the same law as a shape's (ReposoDeUnControlador with
    ''' RestTargetKind.Other and the Target's class): it is told only when the engine would write - its interpolator gives a value (the Updates'
    ''' `test al, al`, MaterialAtRest) - and is never applied. Block = the controller's block; Text, Detail = RestOutsideWrite's. The frame lists
    ''' them under the NIF and the block (PreviewModel.ReportControllersOutsideShapes, FrameNoticeId.ControllerWritesOutsideMaterial).</summary>
    Friend Function ControladoresFueraDeSusProperties(porTarget As Dictionary(Of NiObject, List(Of NiTimeController)), isSse As Boolean) As List(Of (Block As Integer, Text As String, Detail As String))
        Dim r As New List(Of (Block As Integer, Text As String, Detail As String))
        If porTarget Is Nothing Then Return r
        For Each kv In porTarget
            Dim t = kv.Key
            If TypeOf t Is BSLightingShaderProperty OrElse TypeOf t Is BSEffectShaderProperty OrElse TypeOf t Is NiAlphaProperty Then Continue For
            Dim objetivo As New RestTarget(RestTargetKind.Other, t.GetType().Name, -1)
            For Each c In kv.Value
                Dim m As New MaterialRest()
                ReposoDeUnControlador(m, c, objetivo, isSse, SseOwnGraphLaw.GraphReading.AsTheLaw)
                If m.OutsideWrites.Count = 0 Then Continue For
                Dim bloque = -1
                GetBlockIndex(c, bloque)
                For Each w In m.OutsideWrites : r.Add((bloque, w.Text(), w.Detail(isSse))) : Next
            Next
        Next
        Return r
    End Function

    ''' <summary>THE value a matrix row writes for the controller's value <paramref name="x"/> (its MatrixTransform): raw; cosf (effect float
    ''' 1 / 2, ControllerRestLaw.FalloffCos); maxss(v, 0) (SetAlpha of the effect, Skyrim SE 0x14152ADF7 / Fallout 4 0x142178957: the second
    ''' operand unless v &gt; 0, so -0 and NaN give +0); NegativeToZero (Fallout 4's effect colour, comiss xmm, 0 / jae 0x14224C16B..195: kept
    ''' unless below 0 or unordered - a NaN sets CF and gives +0, -0 is kept; a Point3 pose with one NaN component reaches it, F2.1).</summary>
    Private Shared Function ValorDeFila(t As ShaderControllerMatrix.MatrixTransform, x As Single) As Single
        Select Case t
            Case ShaderControllerMatrix.MatrixTransform.Cos : Return ControllerRestLaw.FalloffCos(x)
            Case ShaderControllerMatrix.MatrixTransform.MaxZero : Return If(x > 0.0F, x, 0.0F)
            Case ShaderControllerMatrix.MatrixTransform.NegativeToZero : Return If(x >= 0.0F, x, 0.0F)
        End Select
        Return x
    End Function

#If DEBUG Then
    ''' <summary>DEBUG ONLY - the law before S6 (C10's map: the variable by the controller's class, raw), kept as the directed mutant
    ''' outside-field-written of ShadowGate --outside-field-notice (S6 G3): what the app wrote before the matrix.</summary>
    Private Shared Sub PorClaseDelControlador(r As MaterialRest, ctl As ShaderControllerMatrix.MatrixController, variable As UInteger, valores As Single(),
                                              target As RestTarget)
        Dim x0 = valores(0)
        Select Case ctl
            Case ShaderControllerMatrix.MatrixController.EffectFloat
                Select Case variable
                    Case 0UI : r.SetValue(RestVariable.EffectEmissiveMultiple, x0)
                    Case 1UI : r.SetValue(RestVariable.FalloffStartAngle, ControllerRestLaw.FalloffCos(x0))
                    Case 2UI : r.SetValue(RestVariable.FalloffStopAngle, ControllerRestLaw.FalloffCos(x0))
                    Case 3UI : r.SetValue(RestVariable.FalloffStartOpacity, x0)
                    Case 4UI : r.SetValue(RestVariable.FalloffStopOpacity, x0)
                    Case 5UI : r.SetValue(RestVariable.Alpha, x0)
                    Case 6UI : r.SetValue(RestVariable.UOffset, x0)
                    Case 7UI : r.SetValue(RestVariable.UScale, x0)
                    Case 8UI : r.SetValue(RestVariable.VOffset, x0)
                    Case 9UI : r.SetValue(RestVariable.VScale, x0)
                End Select
            Case ShaderControllerMatrix.MatrixController.LightingFloat
                Select Case variable
                    Case 0UI : r.SetValue(RestVariable.Refraction, x0)
                    Case 8UI
                        ' only on an Envmap material: the class of vfunc +0x28 (0x14224A8D9) must be 1 (0x14224A8FB..904)
                        If target.MaterialClass = 1 Then r.SetValue(RestVariable.EnvMapScale, x0)
                    Case 9UI : r.SetValue(RestVariable.Glossiness, x0)
                    Case 10UI : r.SetValue(RestVariable.SpecularStrength, x0)
                    Case 11UI : r.SetValue(RestVariable.LightingEmissiveMultiple, x0)
                    Case 12UI : r.SetValue(RestVariable.Alpha, x0)
                    Case 20UI : r.SetValue(RestVariable.UOffset, x0)
                    Case 21UI : r.SetValue(RestVariable.UScale, x0)
                    Case 22UI : r.SetValue(RestVariable.VOffset, x0)
                    Case 23UI : r.SetValue(RestVariable.VScale, x0)
                End Select
            Case ShaderControllerMatrix.MatrixController.EffectColor
                If variable = 0UI Then r.SetColour(RestVariable.EffectEmissiveColor, New OpenTK.Mathematics.Vector3(valores(0), valores(1), valores(2)))
            Case ShaderControllerMatrix.MatrixController.LightingColor
                Dim col As New OpenTK.Mathematics.Vector3(valores(0), valores(1), valores(2))
                If variable = 0UI Then r.SetColour(RestVariable.SpecularColor, col)
                If variable = 1UI Then r.SetColour(RestVariable.LightingEmissiveColor, col)
        End Select
    End Sub
#End If

    ''' <summary>The Target's name in the notice: the property's class, a lighting one with its material's class.</summary>
    Private Shared Function NombreDeTarget(target As RestTarget, isSse As Boolean) As String
        If target.Kind = RestTargetKind.LightingProperty AndAlso isSse AndAlso target.MaterialClass >= 0 Then
            Return $"{target.ClassName} ({CType(target.MaterialClass, SseLightingConstants.SseMaterialClass)} material)"
        End If
        Return target.ClassName
    End Function

    ''' <summary>A que cadena pertenece un ControlledBlock que anima a la shape.</summary>
    Public Enum CadenaAnimada
        DeShape
        DeShader
        DeAlpha
    End Enum

    Public Structure BloqueAnimador
        Public Secuencia As NiSequence
        Public Indice As Integer
        Public Cadena As CadenaAnimada
        ''' <summary>El controller que el bloque referencia, o Nothing si el ref esta vacio.</summary>
        Public Controller As NiTimeController
        ''' <summary>El controller referenciado pertenece a una de las tres cadenas de la shape.</summary>
        Public ControllerEnCadena As Boolean
    End Structure

    ''' <summary>⛔ LA LEY UNICA de "que ControlledBlock anima a esta shape". Matchea si (a) el bloque referencia por
    ''' Controller a un controller de la cadena de la shape, del shader o del alpha; o (b) NodeName = nombre de la
    ''' shape y PropertyType ∈ {"" (la shape misma), clase del shader actual, "NiAlphaProperty"} — el motor ata la
    ''' secuencia por nombre+tipo (nif.xml ControlledBlock).
    ''' <para>El nombre solo no dice a QUE objeto anima el bloque cuando otro se llama igual (un nodo u otra shape). En (b), entonces:
    ''' con un NiMultiTargetTransformController, la shape tiene que ser el objeto que ese controller busca por el nombre
    ''' (<see cref="SseOwnGraphLaw.FirstTargetNamed"/>); sin controller, el primer objeto del archivo con ese nombre en preorden, que es el que da
    ''' GetObjectByName (FO4 0x1416BEEB0: el nodo mismo, 0x1416C8730, y despues sus hijos). Censo de 80.522 NIF de los dos juegos (26-dic): los
    ''' unicos bloques que nombran a una shape con un controller de objetivos multiples son los 3 de comstation.nif, que animan al NODO «BSX» y
    ''' no a las dos shapes «BSX»; ninguno viene sin controller.</para>
    ''' <para>Usos: Clone/Split agregan los equivalentes del clon, Convert niega, Remove quita.</para></summary>
    Public Function BloquesQueAnimanA(shape As INiShape) As List(Of BloqueAnimador)
        Dim res As New List(Of BloqueAnimador)
        If shape Is Nothing OrElse Blocks Is Nothing Then Return res
        Dim cad = CadenasDeShape(shape)
        Dim deQue As New Dictionary(Of NiTimeController, CadenaAnimada)(System.Collections.Generic.ReferenceEqualityComparer.Instance)
        For Each c In cad.DeShape : deQue(c) = CadenaAnimada.DeShape : Next
        For Each c In cad.DeShader : deQue(c) = CadenaAnimada.DeShader : Next
        For Each c In cad.DeAlpha : deQue(c) = CadenaAnimada.DeAlpha : Next
        Dim nombre = shape.Name?.String
        Dim claseShader = GetShader(shape)?.GetType().Name
        ' Controllers de OTRA shape con el mismo nombre: un bloque cuyo Controller es de esa otra shape la anima a
        ' ELLA, aunque el NodeName coincida (nombres duplicados son legales en un NIF).
        Dim deOtraHomonima As New HashSet(Of NiTimeController)(System.Collections.Generic.ReferenceEqualityComparer.Instance)
        If Not String.IsNullOrEmpty(nombre) Then
            For Each otra In NifShapes
                If Object.ReferenceEquals(otra, shape) OrElse Not String.Equals(otra.Name?.String, nombre, StringComparison.Ordinal) Then Continue For
                Dim co = CadenasDeShape(otra)
                deOtraHomonima.UnionWith(co.DeShape) : deOtraHomonima.UnionWith(co.DeShader) : deOtraHomonima.UnionWith(co.DeAlpha)
            Next
        End If

        For Each seq In Blocks.OfType(Of NiSequence)()
            If seq.ControlledBlocks Is Nothing Then Continue For
            For i = 0 To seq.ControlledBlocks.Count - 1
                Dim cb = seq.ControlledBlocks(i)
                Dim ctrl = GetBlock(Of NiTimeController)(cb.Controller)
                Dim cadena As CadenaAnimada
                Dim enCadena = ctrl IsNot Nothing AndAlso deQue.TryGetValue(ctrl, cadena)
                Dim porNombre = False
                If Not enCadena AndAlso Not String.IsNullOrEmpty(nombre) AndAlso
                   Not (ctrl IsNot Nothing AndAlso deOtraHomonima.Contains(ctrl)) AndAlso
                   String.Equals(cb.NodeName?.String, nombre, StringComparison.Ordinal) Then
                    Dim pt = If(cb.PropertyType?.String, "")
                    If pt = "" Then
                        porNombre = True : cadena = CadenaAnimada.DeShape
                    ElseIf claseShader IsNot Nothing AndAlso pt = claseShader Then
                        porNombre = True : cadena = CadenaAnimada.DeShader
                    ElseIf pt = NameOf(NiAlphaProperty) Then
                        porNombre = True : cadena = CadenaAnimada.DeAlpha
                    End If
                    If porNombre AndAlso (ctrl Is Nothing OrElse TypeOf ctrl Is NiMultiTargetTransformController) Then
                        porNombre = Object.ReferenceEquals(ObjetoQueNombra(nombre, TryCast(ctrl, NiMultiTargetTransformController)), shape)
                    End If
                End If
                If enCadena OrElse porNombre Then
                    res.Add(New BloqueAnimador With {.Secuencia = seq, .Indice = i, .Cadena = cadena,
                                                     .Controller = ctrl, .ControllerEnCadena = enCadena})
                End If
            Next
        Next
        Return res
    End Function

    ''' <summary>El objeto que un bloque de secuencia nombra (regla (b) de <see cref="BloquesQueAnimanA"/>): el primer objetivo de
    ''' <paramref name="multi"/> con ese nombre, o sin controller (Nothing) el primer objeto del archivo en preorden. El nombre se compara sin
    ''' mayusculas: el motor compara punteros de una tabla de cadenas que no las distingue (<see cref="MismoNombreDeExtraData"/>).</summary>
    Private Function ObjetoQueNombra(nombre As String, multi As NiMultiTargetTransformController) As NiAVObject
        If multi IsNot Nothing Then Return SseOwnGraphLaw.FirstTargetNamed(Me, multi, nombre)
        Dim raiz = GetRootNode()
        If raiz Is Nothing Then Return Nothing
        Return ObjetosEnPreorden({raiz}, escenaCargada:=False).FirstOrDefault(Function(o) String.Equals(o.Name?.String, nombre, StringComparison.OrdinalIgnoreCase))
    End Function

    ''' <summary>Copia en las secuencias del NIF la animacion de <paramref name="orig"/> para su clon
    ''' <paramref name="clon"/> (mismo archivo): por cada ControlledBlock que la ley de <see cref="BloquesQueAnimanA"/>
    ''' matchea, uno nuevo al final de la lista con NodeName del clon, el controller EMPAREJADO del clon e
    ''' interpolador clonado en profundidad (no compartido); y en todo NiDefaultAVObjectPalette que liste al
    ''' original, una entrada nombre-del-clon → clon.
    ''' <para>EMPAREJAMIENTO por posicion en las tres cadenas (CloneBlocksRec recorre References en orden). Si una
    ''' cadena difiere en largo o en tipo en cualquier posicion, se aborta ANTES de mutar nada.</para>
    ''' <para>Un bloque que matchea por nombre pero cuyo Controller apunta FUERA de las tres cadenas no se copia: ese controller
    ''' no es de la shape y duplicarle el bloque haria que la secuencia lo maneje dos veces. Se devuelve la cuenta.</para></summary>
    ''' <returns>(bloques agregados, entradas de palette agregadas, bloques NO copiados por controller ajeno)</returns>
    Public Function CopiarAnimacionAlClon(orig As INiShape, clon As INiShape) As (Bloques As Integer, Palette As Integer, Ajenos As Integer)
        Dim co = CadenasDeShape(orig)
        Dim cc = CadenasDeShape(clon)
        Dim par As New Dictionary(Of NiTimeController, NiTimeController)(System.Collections.Generic.ReferenceEqualityComparer.Instance)
        Emparejar(co.DeShape, cc.DeShape, par, "shape")
        Emparejar(co.DeShader, cc.DeShader, par, "shader")
        Emparejar(co.DeAlpha, cc.DeAlpha, par, "alpha")

        Dim idxOrig As Integer, idxClon As Integer
        If Not GetBlockIndex(orig, idxOrig) OrElse Not GetBlockIndex(clon, idxClon) Then
            Throw New InvalidOperationException("Original or clone shape is not in this NIF.")
        End If
        Dim nombreClon = clon.Name.String

        ' Plan completo antes de mutar.
        Dim plan = BloquesQueAnimanA(orig)
        Dim ajenos = plan.Where(Function(b) b.Controller IsNot Nothing AndAlso Not b.ControllerEnCadena).Count()
        Dim aCopiar = plan.Where(Function(b) b.Controller Is Nothing OrElse b.ControllerEnCadena).ToList()
        For Each b In aCopiar
            If b.Controller IsNot Nothing AndAlso Not par.ContainsKey(b.Controller) Then
                Throw New InvalidOperationException("Controller pairing between original and clone is incomplete.")
            End If
        Next

        Dim agregados = 0
        For Each b In aCopiar
            Dim cb = b.Secuencia.ControlledBlocks(b.Indice).DeepClone()
            cb.NodeName = New NiStringRef(nombreClon) With {.Index = Header.AddOrFindStringId(nombreClon)}
            If b.Controller IsNot Nothing Then
                Dim idxCtrl As Integer
                If Not GetBlockIndex(par(b.Controller), idxCtrl) Then Throw New InvalidOperationException("Paired controller is not in this NIF.")
                cb.Controller = New NiBlockRef(Of NiTimeController) With {.Index = idxCtrl}
            End If
            Dim interp = GetBlock(Of NiObject)(cb.Interpolator)
            If interp IsNot Nothing Then
                Dim copia = DirectCast(interp.Clone(), NiObject)
                Dim idxI = AddBlock(copia)
                CloneChildren(copia)
                cb.Interpolator = New NiBlockRef(Of NiInterpolator) With {.Index = idxI}
            End If
            b.Secuencia.ControlledBlocks.Add(cb)
            b.Secuencia.NumControlledBlocks = CUInt(b.Secuencia.ControlledBlocks.Count)
            agregados += 1
        Next

        Dim enPalette = 0
        For Each pal In Blocks.OfType(Of NiDefaultAVObjectPalette)()
            If pal.Objs Is Nothing Then Continue For
            If Not pal.Objs.Any(Function(o) o.AV_Object IsNot Nothing AndAlso o.AV_Object.Index = idxOrig) Then Continue For
            pal.Objs.Add(New AVObject With {.Name = New NiString4(nombreClon), .AV_Object = New NiBlockPtr(Of NiAVObject)(idxClon)})
            pal.NumObjs = CUInt(pal.Objs.Count)
            enPalette += 1
        Next
        Return (agregados, enPalette, ajenos)
    End Function

    ''' <summary>Clona una shape DENTRO de este NIF y le copia la animacion (<see cref="CopiarAnimacionAlClon"/>).
    ''' ⛔ SEDE UNICA de "clonar shape" para Clone y Split de WM. Se llama adentro de <see cref="ConReversion"/>: si falla la
    ''' copia de los bloques o la de la animacion, el que vuelve atras es ese, y el NIF queda como estaba.
    ''' <para>El clon recibe SU material (<see cref="DuplicarMaterial"/>): una copia por shape, como en la carga.</para></summary>
    Public Function ClonarShapeConAnimacion(orig As INiShape, nombreNuevo As String) As (Clon As INiShape, Ajenos As Integer)
        Dim clon = CloneShape_Original(orig, nombreNuevo, Me)
        If clon Is Nothing Then Throw New InvalidOperationException("The NIF shape could not be cloned.")
        Dim ajenos = CopiarAnimacionAlClon(orig, clon).Ajenos
        DuplicarMaterial(orig, clon)
        Return (clon, ajenos)
    End Function

    ''' <summary>En la clausura (por refs) de <paramref name="raiz"/>, todo puntero que valga
    ''' <paramref name="idxViejo"/> pasa a <paramref name="idxNuevo"/>. Es el re-bind que CloneBlocksRec hace solo para
    ''' el hijo directo: lo usan CloneShape_Original (same-file) y el des-compartido del NiAlphaProperty.</summary>
    Private Sub ReapuntarPunterosDeClausura(raiz As NiObject, idxViejo As Integer, idxNuevo As Integer)
        Dim vistos As New HashSet(Of NiObject)(System.Collections.Generic.ReferenceEqualityComparer.Instance)
        Dim pendientes As New Stack(Of NiObject)
        For Each r In raiz.References
            Dim b = GetBlock(Of NiObject)(r)
            If b IsNot Nothing Then pendientes.Push(b)
        Next
        While pendientes.Count > 0
            Dim b = pendientes.Pop()
            If Not vistos.Add(b) Then Continue While
            For Each p In b.Pointers
                If p IsNot Nothing AndAlso p.Index = idxViejo Then p.Index = idxNuevo
            Next
            For Each r In b.References
                Dim hijo = GetBlock(Of NiObject)(r)
                If hijo IsNot Nothing Then pendientes.Push(hijo)
            Next
        End While
    End Sub

    Private Shared Sub Emparejar(a As List(Of NiTimeController), b As List(Of NiTimeController),
                                 par As Dictionary(Of NiTimeController, NiTimeController), que As String)
        If a.Count <> b.Count Then
            Throw New InvalidOperationException($"The {que} controller chains of original and clone differ in length ({a.Count} vs {b.Count}).")
        End If
        For i = 0 To a.Count - 1
            If a(i).GetType() IsNot b(i).GetType() Then
                Throw New InvalidOperationException($"The {que} controller chains of original and clone differ in type at position {i}.")
            End If
            par(a(i)) = b(i)
        Next
    End Sub

    ''' <summary>Ley inversa de <see cref="CopiarAnimacionAlClon"/>: saca de toda secuencia los ControlledBlock que
    ''' animan a la shape y de todo NiDefaultAVObjectPalette su entrada. Lo llama <see cref="RemoveShape_Manolo"/>
    ''' ANTES de borrar la shape (con la shape viva todavia se pueden resolver sus cadenas).</summary>
    Private Sub QuitarAnimacionDeShape(shape As INiShape)
        For Each grupo In BloquesQueAnimanA(shape).GroupBy(Function(b) b.Secuencia)
            For Each idx In grupo.Select(Function(b) b.Indice).OrderByDescending(Function(i) i)
                grupo.Key.ControlledBlocks.RemoveAt(idx)
            Next
            grupo.Key.NumControlledBlocks = CUInt(grupo.Key.ControlledBlocks.Count)
        Next
        Dim idxShape As Integer
        If Not GetBlockIndex(shape, idxShape) Then Return
        For Each pal In Blocks.OfType(Of NiDefaultAVObjectPalette)()
            If pal.Objs Is Nothing Then Continue For
            Dim antes = pal.Objs.Count
            pal.Objs.RemoveAll(Function(o) o.AV_Object IsNot Nothing AndAlso o.AV_Object.Index = idxShape)
            If pal.Objs.Count <> antes Then pal.NumObjs = CUInt(pal.Objs.Count)
        Next
    End Sub

    ''' <summary>Renombra la shape DENTRO de este NIF con lo que la nombra por texto: hermana de
    ''' <see cref="CopiarAnimacionAlClon"/> (que escribe el nombre del clon) y de <see cref="QuitarAnimacionDeShape"/>.
    ''' <list type="bullet">
    ''' <item>ControlledBlock: de los que la ley de <see cref="BloquesQueAnimanA"/> matchea (plan con el nombre VIEJO,
    ''' porque la regla (b) compara contra el nombre actual), los que tienen NodeName = nombre viejo pasan al nuevo.
    ''' Los de la regla (a) con NodeName ajeno no nombraban a la shape y no se tocan. Comparacion Ordinal, la de la
    ''' regla (b): censo 3-oct-2026 sin un solo NodeName/palette que coincida con una shape solo sin mayusculas
    ''' (FO4 32.267 CB y 11.798 entradas de palette; SSE 47.333 y 10.610; gate censo-nombres).</item>
    ''' <item>NiDefaultAVObjectPalette: la entrada que apunta (puntero) a la shape toma el nombre nuevo.</item>
    ''' <item>El Name del bloque. La tabla de strings se reconstruye al guardar (NiHeader.UpdateHeaderStrings), como
    ''' nifly NifFile::RenameShape (NifFile.cpp:2261-2268), que solo cambia el nombre.</item>
    ''' </list>
    ''' Outfit Studio no toca secuencias ni palette (OutfitProject.cpp:5713-5783); la app si, porque Clone y Remove ya
    ''' mantienen esas referencias.</summary>
    ''' <returns>(ControlledBlocks renombrados, entradas de palette renombradas)</returns>
    Public Function RenombrarShapeConAnimacion(shape As INiShape, nuevo As String) As (Bloques As Integer, Palette As Integer)
        If shape Is Nothing Then Throw New ArgumentNullException(NameOf(shape))
        If String.IsNullOrEmpty(nuevo) Then Throw New ArgumentException("The new name cannot be empty.", NameOf(nuevo))
        Dim idxShape As Integer
        If Not GetBlockIndex(shape, idxShape) Then Throw New InvalidOperationException("The shape is not in this NIF.")
        Dim viejo = shape.Name?.String

        ' Plan completo con el nombre viejo, antes de mutar. ControlledBlock y AVObject son STRUCTS (generados): se
        ' reescriben por indice en su lista, no sobre una copia.
        Dim bloques = BloquesQueAnimanA(shape).
            Where(Function(b) String.Equals(b.Secuencia.ControlledBlocks(b.Indice).NodeName?.String, viejo, StringComparison.Ordinal)).ToList()
        Dim entradas As New List(Of (Palette As NiDefaultAVObjectPalette, Indice As Integer))
        For Each pal In Blocks.OfType(Of NiDefaultAVObjectPalette)()
            If pal.Objs Is Nothing Then Continue For
            For k = 0 To pal.Objs.Count - 1
                If pal.Objs(k).AV_Object IsNot Nothing AndAlso pal.Objs(k).AV_Object.Index = idxShape Then entradas.Add((pal, k))
            Next
        Next

        For Each b In bloques
            Dim cb = b.Secuencia.ControlledBlocks(b.Indice)
            cb.NodeName = New NiStringRef(nuevo) With {.Index = Header.AddOrFindStringId(nuevo)}
            b.Secuencia.ControlledBlocks(b.Indice) = cb
        Next
        For Each e In entradas
            Dim o = e.Palette.Objs(e.Indice)
            o.Name = New NiString4(nuevo)
            e.Palette.Objs(e.Indice) = o
        Next
        If shape.Name Is Nothing Then
            DirectCast(shape, NiObjectNET).Name = New NiStringRef(nuevo)
        Else
            shape.Name.String = nuevo
        End If
        Return (bloques.Count, entradas.Count)
    End Function

#End Region

#Region "Conversion de familia de shader"

    ''' <summary>Bits de SF1/SF2 OBSERVADOS por clase de shader en el corpus de cada juego (union archivos +
    ''' sueltos). Tools\ShaderFamilyVertexCensus, salidas en Tools\ShaderFamilyVertexCensus\salidas (2-oct-2026):
    ''' FO4 227.270 NIF de 148 BA2 + 721 sueltos (1 falla de carga), SSE 25.537 NIF de 99 BSA + 4.870 sueltos.
    ''' Un bit que NUNCA aparece en la clase destino es un bit de material de la OTRA clase y se apaga al convertir;
    ''' el resto de la palabra vieja se conserva. Lo verifica un gate que relee el censo.</summary>
    Public Shared Function BitsObservados(vocab As VocabularioDeShader, efecto As Boolean) As (SF1 As UInteger, SF2 As UInteger)
        Select Case vocab
            Case VocabularioDeShader.Fo4
                Return If(efecto, (&HEC4181FAUI, &H400400B9UI), (&HAE7F979BUI, &H2E6482F9UI))
            Case VocabularioDeShader.Skyrim
                Return If(efecto, (&HEC40007AUI, &H40020039UI), (&HEE6F9F8BUI, &H3F2081F9UI))
        End Select
        Throw New NotSupportedException("Unsupported shader vocabulary.")
    End Function

    ''' <summary>⛔ SEDE UNICA del material convertido para una shape: <see cref="FO4UnifiedMaterial_Class.ConvertidoA"/>
    ''' hacia la otra familia (vocabulario del bloque). El alpha se conserva siempre: un bloque que haga falta crear nace como el
    ''' constructor del motor del juego del NIF (<see cref="EngineAlphaProperty.NewBlockFor"/>, S6 F4) y el escritor le pone el estado del
    ''' material (decision del usuario 12-oct-2026; antes, 3-oct, se descartaba en las celdas sin base medida).
    ''' <para>Precondicion: el material es de la familia del shader (lo garantiza el predicado antes de llamar).</para></summary>
    Public Function MaterialConvertidoPara(shape As INiShape, mat As FO4UnifiedMaterial_Class) As FO4UnifiedMaterial_Class
        Dim efectoDestino = TypeOf GetShader(shape) Is BSLightingShaderProperty
        Return mat.ConvertidoA(If(efectoDestino, GetType(BGEM), GetType(BGSM)), Vocabulario() = VocabularioDeShader.Skyrim)
    End Function

    ''' <summary>Que canales le faltan a la geometria para un shader Lighting (consulta PURA, para avisar ANTES de
    ''' mutar). Hermana de <see cref="CompletarCanalesParaLighting"/>.</summary>
    Public Shared Function CanalesQueFaltanParaLighting(geom As IShapeGeometry) As (FaltanNormales As Boolean, FaltanTangentes As Boolean, SinUVs As Boolean)
        Return (Not geom.HasNormals, Not geom.HasTangents, Not geom.HasUVs)
    End Function

    ''' <summary>El texto que describe lo que <see cref="CompletarCanalesParaLighting"/> va a hacer, o Nothing si no
    ''' falta nada. Sale de la misma consulta, asi el dialogo no puede prometer otra cosa.</summary>
    Public Shared Function AvisoCanalesParaLighting(geom As IShapeGeometry) As String
        Dim q = CanalesQueFaltanParaLighting(geom)
        If q.FaltanTangentes AndAlso q.SinUVs Then
            If q.FaltanNormales Then Return "The shape has no normals, tangents or UVs: normals will be computed and added; tangents cannot be computed without UVs."
            Return "The shape has no tangents and no UVs: tangents cannot be computed without UVs, so the Lighting shader will have none."
        End If
        If q.FaltanNormales Then Return "The shape has no normals" & If(q.FaltanTangentes, " or tangents", "") & "; a Lighting shader needs them, so they will be computed and added to the mesh."
        If q.FaltanTangentes Then Return "The shape has no tangents; a Lighting shader needs them, so they will be computed and added to the mesh."
        Return Nothing
    End Function

    ''' <summary>⛔ LEY UNICA de "la geometria de un shader Lighting": activa y calcula los canales que falten.
    ''' Normales si no hay; tangentes si no hay y hay UVs (sin UVs no hay de donde: el motor convive con Lighting sin
    ''' tangentes, censo FO4 17 shapes). Sobre la geometria BASE sin morfear (ExtractSkinnedGeometry con la pose por
    ''' defecto), con la ley del autor por la unica puerta (RecalcTBN): si la geometria no traia normales, el lock no
    ''' tiene que conservar (geometriaSinNormales); con normales previas se calculan solo tangentes. Al final
    ''' UpdateSkinPartitions (la particion SSE lleva su copia del VertexDesc).
    ''' <para>La usan la conversion Effect→Lighting y "Make shape renderable".</para></summary>
    ''' <returns>El aviso para el usuario (<see cref="AvisoCanalesParaLighting"/>), o Nothing.</returns>
    Public Function CompletarCanalesParaLighting(autor As IRenderableShape) As String
        Dim geom = autor.Geometry
        Dim aviso = AvisoCanalesParaLighting(geom)
        Dim q = CanalesQueFaltanParaLighting(geom)
        Dim activarT = q.FaltanTangentes AndAlso Not q.SinUVs
        If Not q.FaltanNormales AndAlso Not activarT Then Return aviso
        geom.EnsureNormalChannels(q.FaltanNormales, activarT)
        Dim g = SkinningHelper.ExtractSkinnedGeometry(autor, singleboneskinning:=False, RecalculateNormals:=q.FaltanNormales, aritmetica:=SkinArith.Ieee,
                                                      geometriaSinNormales:=q.FaltanNormales)
        SkinningHelper.InjectNormalsToTrishape(g)
        UpdateSkinPartitions(autor.NifShape)
        Return aviso
    End Function

    ''' <summary>Por que esta shape NO se puede convertir de familia de shader, o Nothing si se puede. Es el
    ''' predicado del boton (deshabilitado + tooltip con este texto) y la guarda de
    ''' <see cref="ConvertirFamiliaDeShader"/>, asi que no hay dos copias de las negaciones.</summary>
    Public Function MotivoParaNoConvertirShader(shape As INiShape, mat As FO4UnifiedMaterial_Class) As String
        If shape Is Nothing Then Return "No shape selected."
        If Not ShapeGeometryFactory.IsSupported(shape) Then Return "This kind of shape is not supported."
        Dim shad = GetShader(shape)
        If Not (TypeOf shad Is BSLightingShaderProperty OrElse TypeOf shad Is BSEffectShaderProperty) Then
            Return "The shape has no Lighting or Effect shader to convert."
        End If
        If Not AdmiteReapuntarPorRef(shape) Then
            Return "The shape's shader or alpha property is referenced from its property list; it cannot be re-pointed safely."
        End If
        Dim vocab = Vocabulario()
        If vocab = VocabularioDeShader.NoSoportado Then Return "This NIF version is not supported."
        Dim juego = Config_App.Current.Game
        If (vocab = VocabularioDeShader.Fo4) <> (juego = Config_App.Game_Enum.Fallout4) Then
            Return "This NIF belongs to a different game than the one configured in the app; saving would treat it with the other game's rules."
        End If
        If mat Is Nothing Then Return "The shape has no material loaded."
        If mat.ArchivoNombradoIlegible() OrElse mat.PayloadIlegibleParaElMotor() IsNot Nothing OrElse mat.ClaveQueCierraElJuego() IsNot Nothing Then
            Return "The material file this shape names could not be read (empty or text/JSON material); its values are not known."
        End If

        ' El material cargado tiene que ser de la familia del shader (BGSM ⇔ Lighting): si no, ConvertidoA tiraria y el
        ' predicado de un boton no puede tirar.
        If (TypeOf mat.Underlying_Material Is BGSM) <> (TypeOf shad Is BSLightingShaderProperty) Then
            Return "The loaded material does not belong to the shape's shader family."
        End If
        Dim conv = MaterialConvertidoPara(shape, mat)
        Dim plan = PlanDeAlpha(shape, mat, conv)
        For Each b In BloquesQueAnimanA(shape)
            If b.Cadena = CadenaAnimada.DeShader Then
                Return "An animation sequence in this NIF drives the shader's controllers; converting would leave it dangling."
            End If
            ' El alpha deja de ser de esta shape solo si se BORRA de verdad o se DES-COMPARTE. Si sobrevive, el escritor
            ' lo reescribe in situ y la secuencia sigue atada a el.
            If b.Cadena = CadenaAnimada.DeAlpha AndAlso (plan.SeBorraDeVerdad OrElse plan.SeDescomparte) Then
                Return "An animation sequence in this NIF drives the alpha property, which the conversion would " & If(plan.SeDescomparte, "unshare", "remove") & "."
            End If
        Next
        Return Nothing
    End Function

    ''' <summary>Convierte el shader de la shape de <paramref name="autor"/> a la OTRA familia (Lighting ⇄ Effect),
    ''' con el material resultante EMBEBIDO (Name = ""). Ley acordada (CHECKLIST de la ola, A1-A8): material por
    ''' <see cref="FO4UnifiedMaterial_Class.ConvertidoA"/>; alpha del motor (borrado con su clausura si ya no hace
    ''' falta, des-compartido si hace falta y esta compartido, pre-creado si hace falta y no hay); flags = palabra
    ''' vieja ∩ bits observados en la clase destino, escritor destino encima, Skinned desde la geometria; clamp;
    ''' canales de Lighting que falten (<see cref="CompletarCanalesParaLighting"/>).
    ''' <para><paramref name="autor"/> aporta la shape, su adaptador de geometria y la ley del autor
    ''' (LockNormals/SmoothSeamNormals) para el recalculo de TBN.</para></summary>
    Public Function ConvertirFamiliaDeShader(autor As IRenderableShape, mat As FO4UnifiedMaterial_Class) As INiShader
        Dim shape = autor.NifShape
        If Not Object.ReferenceEquals(autor.NifContent, Me) Then Throw New ArgumentException("The shape does not belong to this NIF.", NameOf(autor))
        Dim motivo = MotivoParaNoConvertirShader(shape, mat)
        If motivo IsNot Nothing Then Throw New InvalidOperationException(motivo)

        Dim vocab = Vocabulario()
        Dim sk = vocab = VocabularioDeShader.Skyrim
        Dim viejo = DirectCast(GetShader(shape), BSShaderProperty)
        Dim efectoDestino = TypeOf viejo Is BSLightingShaderProperty
        Dim conv = MaterialConvertidoPara(shape, mat)

        ' --- capturas del bloque viejo, antes de borrarlo ---
        FO4UnifiedMaterial_Class.EnsureShaderGameType(viejo, Me)
        Dim palabrasViejas = LeerPalabrasDeFlags(viejo, sk)
        Dim clamp As Integer
        If mat.ArchivoFo4Aplicado() Then
            ' Con archivo aplicado el sampler sale de los tile flags del material (RE_ENGINE_PROPERTY_MAP.md:96,
            ' PROBADO). Mapeo S↔TileU, T↔TileV, True = WRAP: INFERIDO de los nombres (valor exacto no localizado).
            clamp = If(mat.TileU, 2, 0) Or If(mat.TileV, 1, 0)
        ElseIf TypeOf viejo Is BSLightingShaderProperty Then
            clamp = CInt(DirectCast(viejo, BSLightingShaderProperty).TextureClampMode)
        Else
            clamp = DirectCast(viejo, BSEffectShaderProperty).TextureClampMode
        End If

        ' --- alpha (orden acordado): si ya no hace falta, se borra con su clausura (candidato: si otra shape lo
        ' comparte, queda para ella) y el escritor ve "sin bloque y no hace falta"; si hace falta y esta compartido, se
        ' des-comparte; si hace falta y no hay, se pre-crea como el constructor del motor (el escritor lo completa). ---
        Dim alp = GetBlock(Of NiAlphaProperty)(shape.AlphaPropertyRef)
        Dim plan = PlanDeAlpha(shape, mat, conv)
        If plan.SeQuita Then
            RemoveAlphaAndOrphanClosure(shape)
        ElseIf plan.SeDescomparte Then
            Dim idxViejo As Integer
            GetBlockIndex(alp, idxViejo)
            Dim copia = DirectCast(alp.Clone(), NiAlphaProperty)
            Dim idxCopia = AddBlock(copia)
            CloneChildren(copia)
            ReapuntarPunterosDeClausura(copia, idxViejo, idxCopia)
            shape.AlphaPropertyRef = New NiBlockRef(Of NiAlphaProperty) With {.Index = idxCopia}
        ElseIf plan.SePreCrea Then
            Dim nuevoAlp = EngineAlphaProperty.NewBlockFor(Me)
            shape.AlphaPropertyRef = New NiBlockRef(Of NiAlphaProperty) With {.Index = AddBlock(nuevoAlp)}
        End If

        ' --- baja del shader viejo (y su clausura huerfana) y alta del nuevo ---
        RemoveShaderAndOrphanClosure(shape)
        Dim nuevo As BSShaderProperty = If(efectoDestino, New BSEffectShaderProperty(), CType(New BSLightingShaderProperty(), BSShaderProperty))
        nuevo.Name = New NiStringRef("")
        AdjuntarShaderNuevo(shape, nuevo)
        Dim obs = BitsObservados(vocab, efectoDestino)
        EscribirPalabrasDeFlags(nuevo, sk, palabrasViejas.SF1 And obs.SF1, palabrasViejas.SF2 And obs.SF2)
        If efectoDestino Then
            DirectCast(nuevo, BSEffectShaderProperty).TextureClampMode = CByte(clamp)
        Else
            DirectCast(nuevo, BSLightingShaderProperty).TextureClampMode = CType(clamp, NiflySharp.Enums.TexClampMode)
        End If

        EscribirMaterialEnShader(shape, nuevo, conv)
        ' Skinned sigue a la geometria (nifly NifFile.cpp CreateSkinning :4695-4697 / RemoveSkinning :4230-4234):
        ' BSTriShape lee VF_SKINNED del VertexDesc, NiGeometry el SkinInstanceRef.
        ShaderHelper.SetFlagSF1(nuevo, ShaderHelper.SkinnedFlagValue(nuevo), shape.IsSkinned)

        ' --- Effect → Lighting: la geometria que un Lighting necesita (ley unica) ---
        If Not efectoDestino AndAlso Not conv.ModelSpaceNormals Then CompletarCanalesParaLighting(autor)
        Return nuevo
    End Function

    ''' <summary>Las dos palabras de flags del bloque en el vocabulario dado. Ramas por clase concreta: las
    ''' propiedades ShaderFlags_* viven en BSLightingShaderProperty / BSEffectShaderProperty, no en la base.</summary>
    Private Shared Function LeerPalabrasDeFlags(s As BSShaderProperty, sk As Boolean) As (SF1 As UInteger, SF2 As UInteger)
        Dim l = TryCast(s, BSLightingShaderProperty)
        If l IsNot Nothing Then
            If sk Then Return (CUInt(l.ShaderFlags_SSPF1), CUInt(l.ShaderFlags_SSPF2))
            Return (CUInt(l.ShaderFlags_F4SPF1), CUInt(l.ShaderFlags_F4SPF2))
        End If
        Dim e = TryCast(s, BSEffectShaderProperty)
        If e IsNot Nothing Then
            If sk Then Return (CUInt(e.ShaderFlags_SSPF1), CUInt(e.ShaderFlags_SSPF2))
            Return (CUInt(e.ShaderFlags_F4SPF1), CUInt(e.ShaderFlags_F4SPF2))
        End If
        Throw New NotSupportedException($"Unsupported shader block {s.GetType().Name}.")
    End Function

    Private Shared Sub EscribirPalabrasDeFlags(s As BSShaderProperty, sk As Boolean, sf1 As UInteger, sf2 As UInteger)
        Dim l = TryCast(s, BSLightingShaderProperty)
        If l IsNot Nothing Then
            If sk Then
                l.ShaderFlags_SSPF1 = CType(sf1, NiflySharp.Enums.SkyrimShaderPropertyFlags1)
                l.ShaderFlags_SSPF2 = CType(sf2, NiflySharp.Enums.SkyrimShaderPropertyFlags2)
            Else
                l.ShaderFlags_F4SPF1 = CType(sf1, NiflySharp.Enums.Fallout4ShaderPropertyFlags1)
                l.ShaderFlags_F4SPF2 = CType(sf2, NiflySharp.Enums.Fallout4ShaderPropertyFlags2)
            End If
            Return
        End If
        Dim e = TryCast(s, BSEffectShaderProperty)
        If e IsNot Nothing Then
            If sk Then
                e.ShaderFlags_SSPF1 = CType(sf1, NiflySharp.Enums.SkyrimShaderPropertyFlags1)
                e.ShaderFlags_SSPF2 = CType(sf2, NiflySharp.Enums.SkyrimShaderPropertyFlags2)
            Else
                e.ShaderFlags_F4SPF1 = CType(sf1, NiflySharp.Enums.Fallout4ShaderPropertyFlags1)
                e.ShaderFlags_F4SPF2 = CType(sf2, NiflySharp.Enums.Fallout4ShaderPropertyFlags2)
            End If
            Return
        End If
        Throw New NotSupportedException($"Unsupported shader block {s.GetType().Name}.")
    End Sub

    ''' <summary>Lo que la conversion PIERDE para esta shape concreta, MEDIDO: se convierte una copia del NIF
    ''' (guardado a memoria y releido) con la funcion real y se compara el material releido del bloque nuevo contra
    ''' el material vivo. Devuelve los nombres de las propiedades visibles en el grid del tipo de origen cuyo valor
    ''' no sobrevive (las solo-de-origen que no estaban en su default, y las compartidas que cambian por el
    ''' escritor/lector de la otra clase o por campos que la version del NIF no serializa), mas "Shader type" y
    ''' "Alpha (as drawn)" si cambian. Nothing en la lista = no se pudo simular (el llamador lo dice).</summary>
    Public Function PerdidasAlConvertirShader(shape As INiShape, mat As FO4UnifiedMaterial_Class) As List(Of String)
        ' ⛔ SIN normalizar: NifFile.Save por defecto borra huerfanos y ordena los bloques EN EL LUGAR (NiflySharp
        ' NifFile.cs:367-371), o sea mutaria el NIF del editor aunque el usuario cancele, y el indice de la shape en la
        ' copia dejaria de ser el del vivo.
        Dim idxShape As Integer
        If Not GetBlockIndex(shape, idxShape) Then Return Nothing
        Dim bytes = Save_To_Bytes_Manolo(normalizar:=False)
        Dim copia As New Nifcontent_Class_Manolo()
        copia.Load_Manolo(bytes)
        Dim shapeCopia = TryCast(copia.Blocks(idxShape), INiShape)
        If shapeCopia Is Nothing Then Return Nothing
        copia.ConvertirFamiliaDeShader(New NifRenderableShape(copia, shapeCopia, 0), mat)
        Dim releido = copia.GetRelatedMaterial(shapeCopia)?.material
        If releido Is Nothing Then Return Nothing

        Dim tipoOrigen = mat.Underlying_Material.GetType()
        Dim aplicaOrigen = If(tipoOrigen Is GetType(BGSM), FieldApplies.BGSM, FieldApplies.BGEM)
        Dim defaultOrigen As New FO4UnifiedMaterial_Class()
        defaultOrigen.Underlying_Material = If(tipoOrigen Is GetType(BGSM), CType(New BGSM(), BaseMaterialFile), New BGEM())
        Dim ignorar As New HashSet(Of String)(FO4UnifiedMaterial_Class.NifShaderOnlyPropertyNames, StringComparer.Ordinal)
        ignorar.UnionWith(FO4UnifiedMaterial_Class.AlphaStatePropertyNames.Values)

        Dim perdidas As New List(Of String)
        Dim contraNuevo = FO4UnifiedMaterial_Class.GetDifferences(mat, releido, ignorar).ToDictionary(Function(d) d.PropertyName)
        Dim contraDefault = FO4UnifiedMaterial_Class.GetDifferences(mat, defaultOrigen, ignorar).ToDictionary(Function(d) d.PropertyName)
        For Each p In GetType(FO4UnifiedMaterial_Class).GetProperties(Reflection.BindingFlags.Public Or Reflection.BindingFlags.Instance)
            If Not p.CanRead OrElse Not p.CanWrite OrElse p.GetIndexParameters().Length <> 0 Then Continue For
            Dim br = Reflection.CustomAttributeExtensions.GetCustomAttribute(Of ComponentModel.BrowsableAttribute)(p)
            If br IsNot Nothing AndAlso Not br.Browsable Then Continue For
            Dim ro = Reflection.CustomAttributeExtensions.GetCustomAttribute(Of ComponentModel.ReadOnlyAttribute)(p)
            If ro IsNot Nothing AndAlso ro.IsReadOnly Then Continue For
            Dim aplica = FO4UnifiedMaterial_Class.AplicaA(p)
            If aplica = FieldApplies.Both Then
                If contraNuevo.ContainsKey(p.Name) Then perdidas.Add(p.Name)
            ElseIf aplica = aplicaOrigen Then
                If contraDefault.ContainsKey(p.Name) Then perdidas.Add(p.Name)
            End If
        Next
        ' TileU/TileV: el lector (Create_From_Shader) no los deriva del clamp del bloque, pero la conversion SI los
        ' escribe ahi (clamp desde los tile flags con archivo aplicado; copia del bloque viejo si no). Si el clamp del
        ' bloque nuevo los codifica, no se pierden: se sacan de la lista.
        Dim nuevoCopia = copia.GetShader(shapeCopia)
        Dim clampNuevo = If(TypeOf nuevoCopia Is BSLightingShaderProperty, CInt(DirectCast(nuevoCopia, BSLightingShaderProperty).TextureClampMode),
                            CInt(DirectCast(nuevoCopia, BSEffectShaderProperty).TextureClampMode))
        If mat.TileU = ((clampNuevo And 2) <> 0) Then perdidas.Remove(NameOf(FO4UnifiedMaterial_Class.TileU))
        If mat.TileV = ((clampNuevo And 1) <> 0) Then perdidas.Remove(NameOf(FO4UnifiedMaterial_Class.TileV))
        If mat.NifShaderType <> releido.NifShaderType Then perdidas.Add("Shader type")
        Dim a0 = mat.ResolveEngineAlpha()
        Dim a1 = releido.ResolveEngineAlpha()
        ' El umbral solo dibuja con el test prendido; src/dst solo con blend.
        If a0.Blend <> a1.Blend OrElse a0.Test <> a1.Test OrElse (a1.Test AndAlso a0.Threshold <> a1.Threshold) OrElse
           (a0.Blend AndAlso (a0.Src <> a1.Src OrElse a0.Dst <> a1.Dst)) Then
            perdidas.Add("Alpha (as drawn)")
        End If
        Return perdidas
    End Function

    ''' <summary>Que le pasa al NiAlphaProperty de la shape al convertir. ⛔ SEDE UNICA del plan: lo usan el predicado
    ''' (negacion por alpha animado), la conversion (que lo ejecuta) y el dialogo (cuantos controllers se van).
    ''' <list type="bullet">
    ''' <item>SeQuita: hay bloque y el material convertido no lo necesita (<see cref="FO4UnifiedMaterial_Class.NecesitaBloqueAlpha"/>):
    ''' se quita de esta shape con su clausura; SeBorraDeVerdad si ademas nadie mas lo referencia.</item>
    ''' <item>SeDescomparte: hay bloque, hace falta y lo comparte otra shape.</item>
    ''' <item>SePreCrea: no hay bloque, hace falta y es FO4 con archivo aplicado (en SSE y FO4 embebido el alpha
    ''' resuelto es el estado del NIF: sin bloque no pide nada).</item>
    ''' </list></summary>
    Public Function PlanDeAlpha(shape As INiShape, mat As FO4UnifiedMaterial_Class, conv As FO4UnifiedMaterial_Class) As (SeQuita As Boolean, SeBorraDeVerdad As Boolean, SeDescomparte As Boolean, SePreCrea As Boolean)
        Dim alp = GetBlock(Of NiAlphaProperty)(shape.AlphaPropertyRef)
        Dim necesita = conv.NecesitaBloqueAlpha()
        If alp Is Nothing Then Return (False, False, False, necesita AndAlso mat.ArchivoFo4Aplicado())
        Dim compartido = AlphaCompartido(alp, shape)
        Return (Not necesita, Not necesita AndAlso Not compartido, necesita AndAlso compartido, False)
    End Function

    ''' <summary>Cuantos controllers se BORRAN al convertir (para el aviso): los de la clausura huerfana del shader
    ''' viejo y, si el plan quita el alpha, los de la suya. Sale de la MISMA decision que el borrado
    ''' (<see cref="ClausuraHuerfana"/>, con la shape como duenia del ref que se suelta), no de las cadenas: si una
    ''' hermana comparte el shader, sus controllers quedan y no se cuentan.</summary>
    Public Function ControllersQueSeBorranAlConvertir(shape As INiShape, mat As FO4UnifiedMaterial_Class) As Integer
        Dim raiz = DirectCast(shape, NiObject)
        Dim inicio As New List(Of NiObject)
        Dim shad = TryCast(GetShader(shape), NiObject)
        If shad IsNot Nothing Then inicio.Add(shad)
        Dim conv = MaterialConvertidoPara(shape, mat)
        If PlanDeAlpha(shape, mat, conv).SeQuita Then
            Dim alp = GetBlock(Of NiAlphaProperty)(shape.AlphaPropertyRef)
            If alp IsNot Nothing Then inicio.Add(alp)
        End If
        ' La raiz (la shape) cuenta como interna: es exactamente soltar sus refs al shader/alpha. Solo se cuentan los
        ' candidatos; la raiz no se borra en la conversion.
        Return ClausuraHuerfana(raiz, inicio).OfType(Of NiTimeController)().Count()
    End Function

    Private Function AlphaCompartido(alp As NiAlphaProperty, duenio As INiShape) As Boolean
        For Each s In NifShapes
            If Object.ReferenceEquals(s, duenio) Then Continue For
            If Object.ReferenceEquals(GetBlock(Of NiAlphaProperty)(s.AlphaPropertyRef), alp) Then Return True
        Next
        Return False
    End Function

    ''' <summary>E10 (23-dic): lo que el editor de Wardrobe Manager escribe en los bloques de una shape antes de guardar - el Shader Type y sus flags
    ''' (EscribirTipoEnBloque) y la transparencia (FO4UnifiedMaterial_Class.EscribirAlphaEditada) -, anotado para poder descartarlo. Los bloques se
    ''' guardan por referencia: si despues son otros (Convert shader), no se escribe en ellos.</summary>
    Public NotInheritable Class BloquesAnotados
        Friend Shape As INiShape
        Friend Shader As BSLightingShaderProperty
        Friend Tipo As NiflySharp.Enums.BSLightingShaderType
        Friend Flags As (SF1 As UInteger, SF2 As UInteger)
        Friend Alpha As NiAlphaProperty
        Friend AlphaFlags As UShort
        Friend AlphaUmbral As Byte
    End Class

    Public Function AnotarBloques(shape As INiShape) As BloquesAnotados
        If shape Is Nothing Then Return Nothing
        Dim a As New BloquesAnotados With {.Shape = shape, .Shader = TryCast(GetShader(shape), BSLightingShaderProperty), .Alpha = GetBlock(Of NiAlphaProperty)(shape.AlphaPropertyRef)}
        If a.Shader IsNot Nothing Then
            a.Tipo = a.Shader.ShaderType_SK_FO4
            a.Flags = LeerPalabrasDeFlags(a.Shader, Vocabulario() = VocabularioDeShader.Skyrim)
        End If
        If a.Alpha IsNot Nothing Then
            a.AlphaFlags = a.Alpha.Flags.Value
            a.AlphaUmbral = a.Alpha.Threshold
        End If
        Return a
    End Function

    ''' <summary>El Shader Type y los flags como estaban al anotar.</summary>
    Public Sub ReponerTipo(a As BloquesAnotados)
        If a?.Shader Is Nothing OrElse GetShader(a.Shape) IsNot a.Shader Then Return
        a.Shader.ShaderType_SK_FO4 = a.Tipo
        EscribirPalabrasDeFlags(a.Shader, Vocabulario() = VocabularioDeShader.Skyrim, a.Flags.SF1, a.Flags.SF2)
    End Sub

    ''' <summary>La transparencia como estaba al anotar; un bloque que la edicion creo se quita.</summary>
    Public Sub ReponerAlpha(a As BloquesAnotados)
        If a Is Nothing Then Return
        Dim actual = GetBlock(Of NiAlphaProperty)(a.Shape.AlphaPropertyRef)
        If actual Is Nothing Then Return
        If a.Alpha Is Nothing Then
            RemoveBlock(actual)
        ElseIf actual Is a.Alpha Then
            actual.Flags.Value = a.AlphaFlags
            actual.Threshold = a.AlphaUmbral
        End If
    End Sub

    ''' <summary>Escribe el material en el bloque de shader segun su clase. ⛔ SEDE UNICA del despacho: la usan
    ''' <see cref="SetRelatedMaterial"/> (rama Skyrim) y la conversion de familia.</summary>
    Friend Sub EscribirMaterialEnShader(shap As INiShape, shad As INiShader, mat As FO4UnifiedMaterial_Class)
        Select Case shad.GetType
            Case GetType(BSLightingShaderProperty)
                mat.Save_To_Shader(Me, shap, CType(shad, BSLightingShaderProperty), mat.EnvmapMaskTexture)
            Case GetType(BSEffectShaderProperty)
                mat.Save_To_Shader(Me, shap, CType(shad, BSEffectShaderProperty))
            Case Else
#If DEBUG Then
                Debugger.Break()
#End If
                Throw New NotSupportedException($"Unsupported shader block {shad.GetType().Name}.")
        End Select
    End Sub

#End Region

End Class

Option Strict On
Option Explicit On

Imports NiflySharp
Imports NiflySharp.Blocks
Imports NiflySharp.Enums
Imports OpenTK.Mathematics

''' <summary>A SHAPE THAT PAINTS NOTHING as the file leaves it at rest, one seat: what «nothing of this file is visible» asks of each shape (EditorMarkerLaw: a file with only markers shows them).
''' No case has a tolerance. They come from the engine's own pass, constants and shader, except the alpha test, which follows what the file DECLARES (below: the engine lets a texel of alpha 255
''' through). What cannot be told from the file (a texture's alpha, a falloff by view angle, a palette) counts as painting.
''' <list type="bullet">
''' <item>Both games. Its size in the world is 0: its own scale or a node's of its chain, when no transform controller of that object writes it, or the scale the piece's own graph leaves
''' (SseOwnGraphLaw.TransformWriteOf).</item>
''' <item>Both games. It is blended by its source alpha over ONE or 1 - alpha, and that alpha is 0: the material's at rest, or every vertex's. The two questions part here: IsTurnedOff stops at that 0,
''' PaintsNothing also asks what the pixel shader makes of it (ZeroAlphaLeavesNothing: a palette's alpha, the Pip-Boy's screen). The vertices' colour, alpha included, enters with the
''' technique's bit 0, the flag Vertex_Colors (bit 37: Fallout 4 effects 0x14217841B..42E, Skyrim SE effects 0x14152A2CF..2E2 and lighting 0x14151A956..973), whatever Vertex_Alpha says; a tree's is the
''' wind's, not its opacity.</item>
''' <item>Skyrim SE. A lighting shape's alpha test, as its NiAlphaProperty declares it (the function of bits 10-12 and the reference at rest), passes no alpha the shape can have: NEVER, or GREATER with a
''' reference not below the largest vertex alpha. The reference 255 with GREATER is how the game's files turn a shape off (the blood of a dragon that is not hurt). The engine's shaders keep the equality
''' (`lt` + `discard`), so a texel of alpha 255 still passes there: what decides here is what the file declares. Not asked in Fallout 4, where no installed file needs it.</item>
''' <item>Skyrim SE. An effect with Soft_Effect that writes its own depth before it is drawn (SseRenderPassLaw: in the z-prepass, without alpha test): its softness is the distance to the depth behind
''' it, which is its own, so it is 0 and every pixel is discarded (alpha x 0 - 0.003 below 0: rec2441 46..59, the same in the 25 pixel shaders of SOFT with the technique's bit 26).</item>
''' <item>Skyrim SE. An effect added to the frame (destination ONE) whose colour, base colour x scale at rest, is 0: the pixel shaders of the technique 0x400 multiply by it all they add, the fog
''' included (rec0695: BaseColor, PropertyColor, 1 - fog). Not with a palette colour, which is looked up by it.</item>
''' </list>
''' <para>TWO QUESTIONS, EACH WITH ITS NAME - do not make them one again (user decisions):</para>
''' <list type="bullet">
''' <item><see cref="IsTurnedOff"/>: the file or its graph leaves it off - with an alpha of 0 it is, whatever faint rest a palette's first row holds. It says what a piece shows when it is opened alone
''' (ShowsAtRest: a piece its graph leaves with nothing is shown as the file has it, with a notice, 20-dec-2026; the editor's markers of a file with nothing else, 19-dec-2026) and what Export Model leaves out.</item>
''' <item><see cref="PaintsNothing"/>: the game leaves no pixel of it, exactly - 1 of 255 is a pixel -, or its opacity is its switch and it is off, whatever faint rest a palette's first row holds (HeldOff; user decision of 31-dec-2026). It says what the view makes no room for (PreviewModel.OccupiesView: the framing, the editor's near, the box of
''' the shadow maps; 30-dec-2026). One question for both would open a magic effect almost invisible and without its notice, or cut the smoke of an explosion.</item>
''' </list>
''' NoColourPass is the other question, of the shapes the game may well show: they have no pass that writes colour.
''' Debug mutants: marker-invisible-counts, marker-refraction-counts (ParityGate editor-marker-law), palette-alpha-is-the-alpha (ParityGate paints-nothing).</summary>
Friend Module ShapePaintLaw

    ''' <summary>Something of <paramref name="shape"/> is there to be seen at rest - what EditorMarkerLaw (a file with only markers) and SseOwnGraphLaw (a piece its own graph leaves empty) ask of
    ''' each shape. It is not: a shape the app does not take (a particle system, water or sky: TakesShape), one without a shader, one hidden - the object or a node above it, by the NiVisController that
    ''' writes it at rest, else by its load bit -, one that is turned off (<see cref="IsTurnedOff"/>) and one without a colour pass: the game shows a refraction by the scene behind it, and a file
    ''' opened alone has none (<see cref="NoColourPass"/>).</summary>
    Friend Function ShowsAtRest(nif As Nifcontent_Class_Manolo, shape As INiShape, chain As List(Of NiNode), isSse As Boolean, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As Boolean
        Dim o = TryCast(shape, NiAVObject)
        If o Is Nothing OrElse Not nif.TakesShape(shape) OrElse nif.GetShader(shape) Is Nothing Then Return False
        Dim oculto = Function(x As NiAVObject, bit As Boolean) Not If(NifSceneVisibility.VisibleAtRest(nif, x, isSse, lectura), Not bit)
        ' pre-S7 T2 §3.7: the shape by the one rule «hidden for the engine» (its controller, else its file bit or its binding); its nodes by their own
        If NifSceneVisibility.MotorOculta(nif, shape, MaterialOf(nif, shape), lectura).Oculta OrElse chain.Any(Function(n) oculto(n, NifSceneVisibility.NodeHiddenAtLoad(n))) Then Return False
        Return Not IsTurnedOff(nif, shape, chain, isSse, lectura) AndAlso Not NoColourPass(nif, shape, isSse, lectura)
    End Function

    ''' <summary>The file, or its own graph, leaves the shape off: with its alpha at 0, or without size (the module's list and its two questions).</summary>
    Friend Function IsTurnedOff(nif As Nifcontent_Class_Manolo, shape As INiShape, chain As List(Of NiNode), isSse As Boolean, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As Boolean
        Return Judged(nif, shape, chain, isSse, lectura, Nothing, Nothing, byThePixel:=False, Nothing)
    End Function

    ''' <summary>The shape cannot paint a pixel (the module's list). In the order of its cost: the blend and its alpha, the size of its chain and, last, the vertices, which stop at the first one
    ''' that paints: the near and the shadow map's box ask it in a frame, only of a shape whose answer changes them, and the framing when it is made (PreviewModel.OccupiesView).</summary>
    ''' <param name="chain">The shape's parents that stay with it (NifSceneVisibility.ParentChain).</param>
    ''' <param name="material">The material the shape is drawn with (a record's swap); Nothing: the one the NIF's loader gave it.</param>
    ''' <param name="viewAlpha">The alpha the view draws it with; Nothing: the material's at rest.</param>
    ''' <param name="lookup">With an answer of False: Nothing when that is the answer; else the first row of a palette it depends on - it paints nothing when that lookup does not paint. Its textures are who asks's.</param>
    Friend Function PaintsNothing(nif As Nifcontent_Class_Manolo, shape As INiShape, chain As List(Of NiNode), isSse As Boolean, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw,
                                  Optional material As FO4UnifiedMaterial_Class = Nothing, Optional viewAlpha As Single? = Nothing,
                                  Optional ByRef lookup As PaletteAlphaLaw.FirstRowLookup = Nothing) As Boolean
        lookup = Nothing
        Dim nada = Judged(nif, shape, chain, isSse, lectura, material, viewAlpha, byThePixel:=True, lookup)
        If nada Then lookup = Nothing                                              ' another rule says so, whatever the palette holds
        Return nada
    End Function

    ''' <param name="byThePixel">An effect's alpha of 0 is asked down to the pixel (ZeroAlphaLeavesNothing); else it is enough.</param>
    ''' <param name="lookup">Set when an alpha of 0 leaves what a palette's first row holds (PaintsNothing): the other rules are still asked. The effect's alpha and its vertices' look up in the same row.</param>
    Private Function Judged(nif As Nifcontent_Class_Manolo, shape As INiShape, chain As List(Of NiNode), isSse As Boolean, lectura As SseOwnGraphLaw.GraphReading, material As FO4UnifiedMaterial_Class,
                            viewAlpha As Single?, byThePixel As Boolean, ByRef lookup As PaletteAlphaLaw.FirstRowLookup) As Boolean
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("marker-invisible-counts") Then Return False
#End If
        Dim porTarget = NifStaticState.De(nif).ControllersByTarget                 ' propuesta_rendimiento_nif unit 2: the NIF's map, made once
        Dim controlada = Function(o As NiAVObject) As Boolean
                             Dim l As List(Of NiTimeController) = Nothing
                             Return porTarget.TryGetValue(o, l) AndAlso l.Any(Function(c) TypeOf c Is NiTransformController)
                         End Function
        Dim sinTamano = Function() chain.Cast(Of NiAVObject)().Append(DirectCast(shape, NiAVObject)).Any(Function(o) If(SseOwnGraphLaw.TransformWriteOf(nif, o, lectura)?.Rest?.Scale, o.Scale) = 0.0F AndAlso Not controlada(o))
        Dim m = If(material, MaterialOf(nif, shape))
        If m Is Nothing Then Return sinTamano()
        Dim ea = m.ResolveEngineAlpha()
        Dim porSuAlfa = ea.Blend AndAlso ea.Src = AlphaFunction.SRC_ALPHA AndAlso (ea.Dst = AlphaFunction.ONE OrElse ea.Dst = AlphaFunction.INV_SRC_ALPHA)
        ' nothing below asks about a shape that its alpha neither blends nor, in Skyrim SE, tests: most of them, without evaluating their controllers
        If Not porSuAlfa AndAlso (Not isSse OrElse (Not m.IsBGEM() AndAlso Not ea.Test)) Then Return sinTamano()
        Dim shader = nif.GetShader(shape), rest = RestOf(nif, shape, shader, porTarget, isSse, lectura), alpha = If(viewAlpha, rest.Value(RestVariable.Alpha, m.Alpha))
        If ea.Present AndAlso m.NifAlphaPropertyPresent Then ea.Threshold = CByte(rest.Value(RestVariable.AlphaTestRef, ea.Threshold))
        If porSuAlfa AndAlso alpha = 0.0F Then
            If Not byThePixel OrElse ZeroAlphaLeavesNothing(nif, shape, m, shader, ea, alpha, isSse, fromVertices:=False, lookup) Then Return True
            ' what is left is a palette's first row: of a shape that is switched off, no room for it
            If lookup IsNot Nothing AndAlso HeldOff(nif, shape, porTarget, lectura) Then Return True
        End If
        If sinTamano() Then Return True
        If porSuAlfa AndAlso Not VertexAlphaAbove(nif, shape, shader, m, 0.0F) AndAlso
           (Not byThePixel OrElse ZeroAlphaLeavesNothing(nif, shape, m, shader, ea, alpha, isSse, fromVertices:=True, lookup)) Then Return True
        If Not isSse Then Return False
        If m.IsBGEM() Then
            If m.SoftEnabled AndAlso Not ea.Test Then
                If SseRenderPassLaw.Classify(SseEffectInputs(nif, shape, m, shader, ea, alpha)).InPrepass Then Return True
            End If
            Dim paleta = m.GrayscaleToPaletteColor AndAlso Not String.IsNullOrEmpty(m.GreyscaleTexture)
            If Not ea.Blend OrElse ea.Dst <> AlphaFunction.ONE OrElse (ea.Src <> AlphaFunction.SRC_ALPHA AndAlso ea.Src <> AlphaFunction.ONE) OrElse paleta Then Return False
            Dim bloque = TryCast(shader, BSEffectShaderProperty)
            If bloque Is Nothing Then Return False
            Dim c = rest.ColourAt(RestVariable.EffectEmissiveColor, m.BaseColorOfTheBlock(bloque))
            Dim k = SseEffectConstants.BaseColor(0UI, c, alpha, rest.Value(RestVariable.EffectEmissiveMultiple, m.BaseColorScale))
            Return k.X = 0.0F AndAlso k.Y = 0.0F AndAlso k.Z = 0.0F
        End If
        Dim prop = If(shape.AlphaPropertyRef Is Nothing, Nothing, nif.GetBlock(shape.AlphaPropertyRef))
        If Not ea.Test OrElse prop Is Nothing Then Return False
        Dim funcion = (prop.Flags.Value >> 10) And 7US                                                   ' 4 GREATER, 7 NEVER (NiAlphaProperty)
        Return funcion = 7US OrElse (funcion = 4US AndAlso Not VertexAlphaAbove(nif, shape, shader, m, ea.Threshold))
    End Function

    ''' <summary>What the Skyrim SE laws of this module read of an effect (SseRenderPassLaw), with its alpha and its NiAlphaProperty at rest.</summary>
    Private Function SseEffectInputs(nif As Nifcontent_Class_Manolo, shape As INiShape, m As FO4UnifiedMaterial_Class, shader As INiShader, ea As FO4UnifiedMaterial_Class.EngineAlphaState,
                                     alpha As Single) As SseRenderPassLaw.SseShapeInputs
        Dim g = ShapeGeometryFactory.For(shape, nif)
        Return New SseRenderPassLaw.SseShapeInputs With {.IsEffect = True, .Alpha = alpha, .SoftEffect = m.SoftEnabled, .HasNormals = g IsNot Nothing AndAlso g.HasNormals,
            .AlphaPropertyPresent = m.NifAlphaPropertyPresent OrElse ea.Blend, .Blend = ea.Blend, .Test = ea.Test, .TestRef = ea.Threshold, .ZTest = m.ZBufferTest, .ZWrite = m.ZBufferWrite, .Decal = m.RendersAsDecal(),
            .HairSoftLighting = (CUInt(shader.ShaderFlags_SSPF1) And (1UI << 18)) <> 0UI, .NoTransparencyMultisampling = (CUInt(shader.ShaderFlags_SSPF2) And (1UI << 22)) <> 0UI}
    End Function

    ''' <summary>The effect's opacity is its switch, and it is off: the sequences its own graph runs at rest hold it at 0 from end to end, and another one raises it, which the graph runs when an event comes (the water
    ''' splash under what floats, Fallout 4: hoverpickfx.nif, `waterOn`, 0x140C71F80). An opacity that starts at 0 and rises by itself (an explosion's smoke) is not off, nor one that nothing says is ever raised.</summary>
    Private Function HeldOff(nif As Nifcontent_Class_Manolo, shape As INiShape, porTarget As Dictionary(Of NiObject, List(Of NiTimeController)), lectura As SseOwnGraphLaw.GraphReading) As Boolean
#If DEBUG Then
        ' ParityGate paints-nothing [pn-held-off]'s directed mutant: what the palette leaves of it counts (before)
        If Fo4GBufferConstants.GateMutantOn("held-off-counts") Then Return False
#End If
        Dim m = SseOwnGraphLaw.RestOfModel(nif, lectura)
        If m Is Nothing OrElse m.CanRun.Count = 0 Then Return False
        Dim suya = nif.ListasDeReposo(shape, porTarget).DeShader.OfType(Of BSEffectShaderPropertyFloatController)().Where(Function(c) c.ControlledVariable = EffectShaderControlledVariable.AlphaTransparency).ToList()
        If suya.Count = 0 Then Return False
        For Each c In suya
            Dim bl = If(c.Interpolator Is Nothing, Nothing, TryCast(nif.GetBlock(c.Interpolator), NiBlendInterpolator)), corren As List(Of SseOwnGraphLaw.ActiveItem) = Nothing
            If bl Is Nothing OrElse Not m.Items.TryGetValue(bl, corren) Then Return False
            Dim pesan = corren.Where(Function(i) i.Weight <> 0.0F).Select(Function(i) ValoresDe(nif, i.Interpolator)).ToList()
            If pesan.Count = 0 OrElse Not pesan.All(Function(v) v.Todos AndAlso v.Mayor <= 0.0F) Then Return False
        Next
        Return m.CanRun.Any(Function(s) s.ControlledBlocks IsNot Nothing AndAlso s.ControlledBlocks.Any(
            Function(b) b.Controller IsNot Nothing AndAlso b.Interpolator IsNot Nothing AndAlso suya.Contains(TryCast(nif.GetBlock(b.Controller), BSEffectShaderPropertyFloatController)) AndAlso
                        ValoresDe(nif, nif.GetBlock(b.Interpolator)).Mayor > 0.0F))
    End Function

    ''' <summary>The largest value <paramref name="i"/> holds, of its keys or, without them, its pose, and whether no value of its curve is above it. That is known of straight and held keys, and of tangents all at 0; not
    ''' of others, nor of the keys whose tangents come from the ones beside them (TBC). One that writes nothing - a pose of -FLT_MAX, Fallout 4 0x14174C400, Skyrim SE 0x140F6ECB0 - holds no value.</summary>
    Private Function ValoresDe(nif As Nifcontent_Class_Manolo, i As NiInterpolator) As (Mayor As Single, Todos As Boolean)
        Dim f = TryCast(i, NiFloatInterpolator)
        If f Is Nothing Then Return (Single.MinValue, False)
        Dim datos = If(f.Data Is Nothing, Nothing, nif.GetBlock(f.Data))
        If datos Is Nothing OrElse datos.Data.Keys Is Nothing OrElse datos.Data.Keys.Count = 0 Then Return (f.Value, f.Value <> Single.MinValue)
        Dim llaves = datos.Data.Keys, tipo = datos.Data.Interpolation
        Return (llaves.Max(Function(k) k.Value), tipo = KeyType.LINEAR_KEY OrElse tipo = KeyType.CONST_KEY OrElse (tipo = KeyType.QUADRATIC_KEY AndAlso llaves.All(Function(k) k.Forward = 0.0F AndAlso k.Backward = 0.0F)))
    End Function

    ''' <summary>With an alpha of 0 - its own at rest or, <paramref name="fromVertices"/>, its vertices' - the pixel shader leaves no pixel. True for a lighting shape. Of the effect pixel shaders of the two
    ''' games a mesh of a file can select, each run with that alpha at 0 (RE-Tooling docs\art_object\paleta\emu_ps_efecto.txt), three kinds give one that is not 0: the ones that look the alpha up in a palette,
    ''' by what its first row holds and the alpha test that follows (<paramref name="lookup"/>: who has the textures says it); Fallout 4's of the Pip-Boy's screen, which read neither alpha; and, for the vertices' only, Skyrim SE's of a weapon's blood
    ''' (flag 49) and of a projected texture (flag 23).</summary>
    Private Function ZeroAlphaLeavesNothing(nif As Nifcontent_Class_Manolo, shape As INiShape, m As FO4UnifiedMaterial_Class, shader As INiShader, ea As FO4UnifiedMaterial_Class.EngineAlphaState,
                                            alpha As Single, isSse As Boolean, fromVertices As Boolean, ByRef lookup As PaletteAlphaLaw.FirstRowLookup) As Boolean
        If Not m.IsBGEM() OrElse Not TypeOf shader Is BSEffectShaderProperty Then Return True
#If DEBUG Then
        ' ParityGate paints-nothing [pn-corpus]'s directed mutant: the alpha taken as the pixel's, whatever the shader does with it (before 30-dec-2026)
        If Fo4GBufferConstants.GateMutantOn("palette-alpha-is-the-alpha") Then Return True
#End If
        Dim reference As Single
        If isSse Then
            If fromVertices AndAlso ((CUInt(shader.ShaderFlags_SSPF2) And (1UI << 17)) <> 0UI OrElse (CUInt(shader.ShaderFlags_SSPF1) And (1UI << 23)) <> 0UI) Then Return False
            If Not m.GrayscaleToPaletteAlpha OrElse String.IsNullOrEmpty(m.GreyscaleTexture) Then Return True          ' the technique needs both (0x14152A3FE..41C)
            Dim s = SseEffectInputs(nif, shape, m, shader, ea, alpha)
            reference = If(SseRenderPassLaw.EffectTechniqueBit26(s), 0.0F, SseRenderPassLaw.SubgroupThreshold(s))        ' with bit 26 its shader has no alpha test
        Else
            Dim raw = CULng(CUInt(shader.ShaderFlags_F4SPF1)) Or (CULng(CUInt(shader.ShaderFlags_F4SPF2)) << 32)
            Dim influencia = FO4UnifiedMaterial_Class.EngineEffectConstants(Vector3.Zero, 1.0F, False, m.LightingInfluence, False).InfluenceByte
            Dim flags = Fo4EffectTechnique.EngineFlags(raw, m, EngineSkinLaw.HasSkin(nif, shape), PreviewModel.RenderableMesh.MaterialData.VertexDescValue(shape), False, influencia)
            Dim t = Fo4EffectTechnique.Technique(New Fo4EffectTechnique.EffectInputs With {.Flags = flags, .BasePath = Not String.IsNullOrEmpty(m.Diffuse_or_Base_Texture),
                .PalettePath = Not String.IsNullOrEmpty(m.GreyscaleTexture), .AlphaFlags = If(ea.Present, ea.NiFlags(), CType(Nothing, Integer?))})
            If (t And Fo4EffectTechnique.TechPipboy) <> 0UI Then Return False
            If (t And Fo4EffectTechnique.TechGrayscaleToAlpha) = 0UI Then Return True
            reference = Fo4RenderPassLaw.EffectAlphaThreshold(ea.Test, ea.Threshold)
        End If
        lookup = New PaletteAlphaLaw.FirstRowLookup(m.GreyscaleTexture, m.Diffuse_or_Base_Texture, isSse, reference)
        Return False
    End Function

    ''' <summary>The game builds no pass that writes the colour of <paramref name="shape"/>, by the pass law of its game (SseRenderPassLaw.Classify; Fo4RenderPassLaw.Classify and
    ''' Fo4GBufferTechnique.Technique): a refraction alone, which bends what is behind it (Skyrim SE 0x14151A6BB..77E; Fallout 4 0x14217A566..668, an effect 0x142177950), a lighting material of alpha 0 at
    ''' rest (0x14151A554; 0x14217A147), an effect with Temp_Refraction (Skyrim SE with a dynamic decal 0x141529DD7..DE5; Fallout 4 without Pipboy_Screen 0x142177919..2E), a Fallout 4 lighting shape
    ''' blended without being a decal (0x14217A16A..184). The preview follows those laws, so it shows none of them by itself.</summary>
    Friend Function NoColourPass(nif As Nifcontent_Class_Manolo, shape As INiShape, isSse As Boolean, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As Boolean
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("marker-refraction-counts") Then Return False
#End If
        Dim m = MaterialOf(nif, shape), shader = nif.GetShader(shape)
        If m Is Nothing OrElse shader Is Nothing Then Return False
        Dim alpha = RestOf(nif, shape, shader, NifStaticState.De(nif).ControllersByTarget, isSse, lectura).Value(RestVariable.Alpha, m.Alpha)
        If isSse Then
            Dim s1 = CUInt(shader.ShaderFlags_SSPF1)
            Return Not SseRenderPassLaw.Classify(New SseRenderPassLaw.SseShapeInputs With {.IsEffect = m.IsBGEM(), .Alpha = alpha, .Refraction = m.Refraction,
                .TempRefraction = (s1 And (1UI << 2)) <> 0UI, .DynamicDecal = (s1 And (1UI << 27)) <> 0UI}).Drawn
        End If
        Dim raw = CULng(CUInt(shader.ShaderFlags_F4SPF1)) Or (CULng(CUInt(shader.ShaderFlags_F4SPF2)) << 32)
        Dim lighting = TryCast(shader, BSLightingShaderProperty)
        If m.IsBGEM() OrElse lighting Is Nothing Then
            ' the two bits no applicator writes (Fo4EffectTechnique.EffectMaterialBits): the block's
            Return Not Fo4RenderPassLaw.Classify(New Fo4RenderPassLaw.Fo4ShapeInputs With {.IsEffect = True, .Alpha = alpha, .Refraction = m.Refraction,
                .TempRefraction = Fo4GBufferTechnique.Bit(raw, 2), .PipboyScreen = Fo4GBufferTechnique.Bit(raw, 60)}).Drawn
        End If
        Dim desc = PreviewModel.RenderableMesh.MaterialData.VertexDescValue(shape), piel = EngineSkinLaw.HasSkin(nif, shape), ea = m.ResolveEngineAlpha(), grupo = 0
        Dim f = Fo4GBufferTechnique.EngineState(raw, m, piel, desc, lighting).Flags
        Return Not Fo4GBufferTechnique.Technique(f, Fo4GBufferTechnique.Bit(f, 1), desc, If(ea.Present, ea.NiFlags(), CType(Nothing, Integer?)), alpha, bted:=False, group:=grupo).HasValue
    End Function

    ''' <summary>The material the NIF's loader gave the shape; Nothing without one.</summary>
    Private Function MaterialOf(nif As Nifcontent_Class_Manolo, shape As INiShape) As FO4UnifiedMaterial_Class
        Return nif.MaterialDe(shape)?.material
    End Function

    ''' <summary>What the controllers of the shape's properties write at rest.</summary>
    Private Function RestOf(nif As Nifcontent_Class_Manolo, shape As INiShape, shader As INiShader, porTarget As Dictionary(Of NiObject, List(Of NiTimeController)), isSse As Boolean, lectura As SseOwnGraphLaw.GraphReading) As MaterialRest
        Dim lists = nif.ListasDeReposo(shape, porTarget)
        Return nif.MaterialAtRest(lists.DeShader, lists.DeAlpha, RestTarget.ForShader(TryCast(shader, BSShaderProperty), isSse, -1), isSse, lectura)
    End Function

    ''' <summary>Some vertex gives the shape's pixels an alpha above <paramref name="limit"/>, on the scale 0..255 of an alpha test's reference. Every vertex counts as 255 when
    ''' the technique does not read the vertices' colour - bits 37 and 61 as the binding leaves them (pre-S7 T2 §3.7, N9): Skyrim SE slot 39 (SseRenderPassLaw.SsePrimaryBind),
    ''' Fallout 4 the applicator and the slot-42 fixer (Fo4GBufferTechnique.EngineState); a property no binding reaches keeps the material's and the file's.</summary>
    Private Function VertexAlphaAbove(nif As Nifcontent_Class_Manolo, shape As INiShape, shader As INiShader, m As FO4UnifiedMaterial_Class, limit As Single) As Boolean
        Dim colores = shader.HasVertexColors, arbol = m.Tree
        If NifSceneVisibility.TracedEngine(nif) = True Then
            Dim b = SseRenderPassLaw.SsePrimaryBind(nif, shape, m)
            If b.Bound Then colores = ((b.Flags >> 37) And 1UL) <> 0UL : arbol = ((b.Flags >> 61) And 1UL) <> 0UL
        ElseIf NifSceneVisibility.TracedEngine(nif) = False AndAlso TypeOf shader Is BSLightingShaderProperty AndAlso Not m.IsBGEM() Then
            Dim l = DirectCast(shader, BSLightingShaderProperty)
            Dim raw = CULng(CUInt(l.ShaderFlags_F4SPF1)) Or (CULng(CUInt(l.ShaderFlags_F4SPF2)) << 32)
            Dim f = Fo4GBufferTechnique.EngineState(raw, m, EngineSkinLaw.HasSkin(nif, shape), PreviewModel.RenderableMesh.MaterialData.VertexDescValue(shape), l).Flags
            colores = Fo4GBufferTechnique.Bit(f, 37) : arbol = Fo4GBufferTechnique.Bit(f, 61)
        End If
        If arbol OrElse Not colores Then Return 255.0F > limit
        Dim g = ShapeGeometryFactory.For(shape, nif)
        If g Is Nothing OrElse Not g.HasVertexColors OrElse g.VertexCount = 0 Then Return 255.0F > limit
#If DEBUG Then
        Threading.Interlocked.Increment(GateVertexWalks)
#End If
        Return g.HasVertexAlphaAbove(limit)
    End Function

#If DEBUG Then
    ''' <summary>DEBUG ONLY (ParityGate paints-nothing [pn-walks]): how many times the vertices of a shape were walked.</summary>
    Friend GateVertexWalks As Integer
#End If

End Module

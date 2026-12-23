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
''' <item>Both games. Its size in the world is 0: its own scale or a node's of its chain, when no transform controller of that object writes it; in Skyrim SE the scale the piece's own graph leaves
''' (SseOwnGraphLaw.TransformWriteOf).</item>
''' <item>Both games. It is blended by its source alpha over ONE or 1 - alpha, and that alpha is 0: the material's at rest, or every vertex's. The vertices' colour, alpha included, enters with the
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
''' NoColourPass is the other question, of the shapes the game may well show: they have no pass that writes colour.
''' Debug mutants: marker-invisible-counts, marker-refraction-counts (ParityGate editor-marker-law).</summary>
Friend Module ShapePaintLaw

    ''' <summary>Something of <paramref name="shape"/> is there to be seen at rest - what EditorMarkerLaw (a file with only markers) and SseOwnGraphLaw (a piece its own graph leaves empty) ask of
    ''' each shape. It is not: a shape the app does not take (a particle system, water or sky: TakesShape), one without a shader, one hidden - the object or a node above it, by the NiVisController that
    ''' writes it at rest, else by its load bit -, one that cannot paint (<see cref="PaintsNothing"/>) and one without a colour pass: the game shows a refraction by the scene behind it, and a file
    ''' opened alone has none (<see cref="NoColourPass"/>).</summary>
    Friend Function ShowsAtRest(nif As Nifcontent_Class_Manolo, shape As INiShape, chain As List(Of NiNode), isSse As Boolean, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As Boolean
        Dim o = TryCast(shape, NiAVObject)
        If o Is Nothing OrElse Not nif.TakesShape(shape) OrElse nif.GetShader(shape) Is Nothing Then Return False
        Dim oculto = Function(x As NiAVObject, bit As Boolean) Not If(NifSceneVisibility.VisibleAtRest(nif, x, isSse, lectura), Not bit)
        ' pre-S7 T2 §3.7: the shape by the one rule «hidden for the engine» (its controller, else its file bit or its binding); its nodes by their own
        If NifSceneVisibility.MotorOculta(nif, shape, MaterialOf(nif, shape), lectura).Oculta OrElse chain.Any(Function(n) oculto(n, NifSceneVisibility.NodeHiddenAtLoad(n))) Then Return False
        Return Not PaintsNothing(nif, shape, chain, isSse, lectura) AndAlso Not NoColourPass(nif, shape, isSse, lectura)
    End Function

    ''' <param name="chain">The shape's parents that stay with it (NifSceneVisibility.ParentChain).</param>
    Friend Function PaintsNothing(nif As Nifcontent_Class_Manolo, shape As INiShape, chain As List(Of NiNode), isSse As Boolean, Optional lectura As SseOwnGraphLaw.GraphReading = SseOwnGraphLaw.GraphReading.AsTheLaw) As Boolean
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("marker-invisible-counts") Then Return False
#End If
        Dim porTarget = NifStaticState.De(nif).ControllersByTarget                 ' propuesta_rendimiento_nif unit 2: the NIF's map, made once
        Dim controlada = Function(o As NiAVObject) As Boolean
                             Dim l As List(Of NiTimeController) = Nothing
                             Return porTarget.TryGetValue(o, l) AndAlso l.Any(Function(c) TypeOf c Is NiTransformController)
                         End Function
        If chain.Cast(Of NiAVObject)().Append(DirectCast(shape, NiAVObject)).Any(Function(o) If(SseOwnGraphLaw.TransformWriteOf(nif, o, lectura)?.Rest?.Scale, o.Scale) = 0.0F AndAlso Not controlada(o)) Then Return True
        Dim m = MaterialOf(nif, shape)
        If m Is Nothing Then Return False
        Dim shader = nif.GetShader(shape), rest = RestOf(nif, shape, shader, porTarget, isSse, lectura), alpha = rest.Value(RestVariable.Alpha, m.Alpha)
        Dim ea = m.ResolveEngineAlpha()
        If ea.Blend AndAlso ea.Src = AlphaFunction.SRC_ALPHA AndAlso (ea.Dst = AlphaFunction.ONE OrElse ea.Dst = AlphaFunction.INV_SRC_ALPHA) AndAlso
           (alpha = 0.0F OrElse MaxVertexAlpha(nif, shape, shader, m) = 0.0F) Then Return True
        If Not isSse Then Return False
        If ea.Present AndAlso m.NifAlphaPropertyPresent Then ea.Threshold = CByte(rest.Value(RestVariable.AlphaTestRef, ea.Threshold))
        If m.IsBGEM() Then
            If m.SoftEnabled AndAlso Not ea.Test Then
                Dim g = ShapeGeometryFactory.For(shape, nif)
                Dim s As New SseRenderPassLaw.SseShapeInputs With {.IsEffect = True, .Alpha = alpha, .SoftEffect = True, .HasNormals = g IsNot Nothing AndAlso g.HasNormals,
                    .AlphaPropertyPresent = m.NifAlphaPropertyPresent OrElse ea.Blend, .Blend = ea.Blend, .ZTest = m.ZBufferTest, .ZWrite = m.ZBufferWrite, .Decal = m.RendersAsDecal(),
                    .HairSoftLighting = (CUInt(shader.ShaderFlags_SSPF1) And (1UI << 18)) <> 0UI}
                If SseRenderPassLaw.Classify(s).InPrepass Then Return True
            End If
            Dim paleta = m.GrayscaleToPaletteColor AndAlso Not String.IsNullOrEmpty(m.GreyscaleTexture)
            If Not ea.Blend OrElse ea.Dst <> AlphaFunction.ONE OrElse (ea.Src <> AlphaFunction.SRC_ALPHA AndAlso ea.Src <> AlphaFunction.ONE) OrElse paleta Then Return False
            Dim c = rest.ColourAt(RestVariable.EffectEmissiveColor, New Vector3(m.BaseColor.R / 255.0F, m.BaseColor.G / 255.0F, m.BaseColor.B / 255.0F))
            Dim k = SseEffectConstants.BaseColor(0UI, c, alpha, rest.Value(RestVariable.EffectEmissiveMultiple, m.BaseColorScale))
            Return k.X = 0.0F AndAlso k.Y = 0.0F AndAlso k.Z = 0.0F
        End If
        Dim prop = If(shape.AlphaPropertyRef Is Nothing, Nothing, nif.GetBlock(shape.AlphaPropertyRef))
        If Not ea.Test OrElse prop Is Nothing Then Return False
        Dim funcion = (prop.Flags.Value >> 10) And 7US                                                   ' 4 GREATER, 7 NEVER (NiAlphaProperty)
        Return funcion = 7US OrElse (funcion = 4US AndAlso MaxVertexAlpha(nif, shape, shader, m) * 255.0F <= ea.Threshold)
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
        Dim rel As Nifcontent_Class_Manolo.RelatedMaterial_Class = Nothing
        If shape.Name Is Nothing OrElse Not nif.BaseMaterials.TryGetValue(shape.Name.String, rel) Then Return Nothing
        Return rel?.material
    End Function

    ''' <summary>What the controllers of the shape's properties write at rest.</summary>
    Private Function RestOf(nif As Nifcontent_Class_Manolo, shape As INiShape, shader As INiShader, porTarget As Dictionary(Of NiObject, List(Of NiTimeController)), isSse As Boolean, lectura As SseOwnGraphLaw.GraphReading) As MaterialRest
        Dim lists = nif.ListasDeReposo(shape, porTarget)
        Return nif.MaterialAtRest(lists.DeShader, lists.DeAlpha, RestTarget.ForShader(TryCast(shader, BSShaderProperty), isSse, -1), isSse, lectura)
    End Function

    ''' <summary>The largest alpha a vertex gives the shape's pixels: 1 when the technique does not read the vertices' colour - bits 37 and 61 as the
    ''' binding leaves them (pre-S7 T2 §3.7, N9): Skyrim SE slot 39 (SseRenderPassLaw.SsePrimaryBind), Fallout 4 the applicator and the slot-42 fixer
    ''' (Fo4GBufferTechnique.EngineState); a property no binding reaches keeps the material's and the file's.</summary>
    Private Function MaxVertexAlpha(nif As Nifcontent_Class_Manolo, shape As INiShape, shader As INiShader, m As FO4UnifiedMaterial_Class) As Single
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
        If arbol OrElse Not colores Then Return 1.0F
        Dim g = ShapeGeometryFactory.For(shape, nif)
        If g Is Nothing OrElse Not g.HasVertexColors Then Return 1.0F
        Return g.GetVertexColors().Select(Function(q) q.A).DefaultIfEmpty(1.0F).Max()
    End Function

End Module

Option Strict On
Option Explicit On

Imports OpenTK.Mathematics

#If DEBUG Then
''' <summary>DEBUG ONLY (Ola SSE S1 F5, ShadowGate --sse-rig-passes / --sse-character-light / --sse-shadow-law / --sse-eye-fallback): one pass of a
''' Skyrim SE colour draw (PreviewModel.RenderableMesh.DrawSseEngineLit) as the GL holds it right before its draw call - read back from the GL, not
''' from the code that set it: the program and its technique, the rig light of the pass (P1), the colour masks of attachments 0..4, the blend of
''' attachment 0, the depth state, the texture at unit 14 (t14) and the mask's four channel views of that frame, and the values of the named
''' uniforms the program received (Nothing = not an active uniform of the program).</summary>
Friend NotInheritable Class GateSseLitPass
    Friend Shape As String
    Friend Blended As Boolean
    ''' <summary>The key's depth write of this half (DrawSseEngineLit: the fills test EQUAL after a key that wrote its depth).</summary>
    Friend KeyWritesDepth As Boolean
    Friend Pass As Integer
    Friend Technique As UInteger
    Friend Program As Integer
    Friend ReadOnly ColorMask As Boolean()() = {New Boolean(3) {}, New Boolean(3) {}, New Boolean(3) {}, New Boolean(3) {}, New Boolean(3) {}}
    Friend BlendOn As Boolean
    Friend SrcRgb, DstRgb, SrcAlpha, DstAlpha As Integer
    Friend DepthTest As Boolean
    Friend DepthFunc As Integer
    Friend DepthMask As Boolean
    Friend Unit14 As Integer
    Friend ReadOnly MaskViews As Integer() = New Integer(3) {}
    Friend ReadOnly Uniforms As New Dictionary(Of String, Single())(StringComparer.Ordinal)
    ''' <summary>The bool uniform uAppEyeWithoutData of the eye's VS foot (Q-ojo (b)); Nothing = not in the program.</summary>
    Friend AppEyeWithoutData As Integer?
    ''' <summary>The names read back per pass (vec4 each; DirectionalAmbient by row).</summary>
    Friend Shared ReadOnly Names As String() = {"CharacterLightParams", "DirectionalAmbient[0]", "DirectionalAmbient[1]", "DirectionalAmbient[2]", "EmitColor",
                                                 "IBLParams", "DirLightColor", "DirLightDirection", "scb12_42", "ColourOutputClamp", "FogColor", "scb12_eye", "SSRParams",
                                                 "NumLightNumShadowLight", "ShadowLightMaskSelect"}
End Class

''' <summary>ShadowGate --ray-law: a Fallout 4 light's diffuse, per pixel, with its shadow (sun and focus) and without any.</summary>
Friend NotInheritable Class GateLightFactor
    Friend WithShadow As Single()
    Friend Without As Single()
End Class

''' <summary>DEBUG ONLY (ShadowGate --sun-box-law [receiver], --shadow-bias [sb consumers]): one Fallout 4 pass that receives a light's shadow - a sun
''' pass that casts (Fo4DeferredTargets.RunLights; Fo4DeferredTargets.GateFo4SunLights) or a focus pass (DrawFocusPass; GateFo4FocusLights) - as the
''' GL holds it right before its draw, read back from the GL: the technique and program it drew with, ShadowMapProj[0..5], ShadowWorldScale[0..1],
''' FadeDistances, LightVector and AppShadowBiasGrowth of that program, and the layers of the texture view bound at unit 5
''' (GL_TEXTURE_VIEW_NUM_LAYERS).</summary>
Friend NotInheritable Class GateFo4SunLight
    Friend LightIndex As Integer
    ''' <summary>The technique of the pass (Fo4DeferredLightLaw.SunTechnique / FocusTechnique) and the GL program it drew with.</summary>
    Friend Technique As UInteger
    Friend Program As Integer
    ''' <summary>The program's AppShadowBiasGrowth (the rig's Shadow Bias deviation on the receiver); Nothing = not an active uniform.</summary>
    Friend BiasGrowth As Single?
    ''' <summary>The program's AppShadowLift (1 - the rig's Darkness, Fo4DeferredLightLaw.RigShadowLift; probador S3 r2 H1); Nothing = not an active uniform.</summary>
    Friend Lift As Single?
    Friend ShadowLayer As Integer
    Friend ReadOnly Proj As Single()() = New Single(5)() {}
    Friend ReadOnly WorldScale As Single()() = New Single(1)() {}
    Friend Fade As Single()
    Friend LightVector As Single()
    Friend ViewLayers As Integer

    Friend Shared Function Capture(technique As UInteger, program As Integer, lightIndex As Integer, layer As Integer, view As Integer) As GateFo4SunLight
        Dim r As New GateFo4SunLight With {.Technique = technique, .Program = program, .LightIndex = lightIndex, .ShadowLayer = layer}
        Dim leer = Function(name As String) As Single()
                       Dim loc = OpenTK.Graphics.OpenGL4.GL.GetUniformLocation(program, name)
                       If loc < 0 Then Return Nothing
                       Dim v(3) As Single
                       OpenTK.Graphics.OpenGL4.GL.GetUniform(program, loc, v)
                       Return v
                   End Function
        For i = 0 To 5 : r.Proj(i) = leer($"ShadowMapProj[{i}]") : Next
        For i = 0 To 1 : r.WorldScale(i) = leer($"ShadowWorldScale[{i}]") : Next
        r.Fade = leer("FadeDistances")
        r.LightVector = leer("LightVector")
        Dim sesgo = leer("AppShadowBiasGrowth")
        r.BiasGrowth = If(sesgo Is Nothing, CType(Nothing, Single?), sesgo(0))
        Dim lift = leer("AppShadowLift")
        r.Lift = If(lift Is Nothing, CType(Nothing, Single?), lift(0))
        ' GL 4.3 core (Gl43): the view bound to its target, glGetTexParameteriv(GL_TEXTURE_2D_ARRAY, GL_TEXTURE_VIEW_NUM_LAYERS).
        Dim n, prev As Integer
        OpenTK.Graphics.OpenGL4.GL.GetInteger(OpenTK.Graphics.OpenGL4.GetPName.TextureBinding2DArray, prev)
        OpenTK.Graphics.OpenGL4.GL.BindTexture(OpenTK.Graphics.OpenGL4.TextureTarget.Texture2DArray, view)
        OpenTK.Graphics.OpenGL4.GL.GetTexParameter(OpenTK.Graphics.OpenGL4.TextureTarget.Texture2DArray, CType(&H82DE, OpenTK.Graphics.OpenGL4.GetTextureParameter), n)
        OpenTK.Graphics.OpenGL4.GL.BindTexture(OpenTK.Graphics.OpenGL4.TextureTarget.Texture2DArray, prev)
        r.ViewLayers = n
        Return r
    End Function
End Class

''' <summary>DEBUG ONLY (Ola SSE S1 F5, ShadowGate --sse-shadow-law): one caster draw of Skyrim SE's emitter (PreviewModel.RenderDepthIntoSse) - the
''' box the casters' frustum test used, and what RenderableMesh.RenderShadowMapSse drew it with (the technique, the program's scb12_eye and World read back
''' after its constants were set; Nothing = the shape drew nothing).</summary>
Friend NotInheritable Class GateSseCasterDraw
    Friend Mesh As Object
    Friend Shape As String
    Friend BoxMin, BoxMax As Vector3
    Friend Technique As UInteger?
    Friend Eye As Single()
    ''' <summary>The program's World[0..3] (a rigid caster's VS: the eye enters as World's translation minus it, SseUtilityConstants.UtlWorld);
    ''' Nothing = not an active uniform.</summary>
    Friend World As Single()()
    ''' <summary>Ola SSE S3 (X11): the caster was drawn as list 4 (RenderDepthIntoSse, SseRenderPassLaw.ShadowMapList) and with depth writes.</summary>
    Friend List4 As Boolean
    Friend DepthWrite As Boolean = True
End Class

''' <summary>DEBUG ONLY: which draw of a Skyrim SE decal a GateDecalRaster was read at.</summary>
Friend Enum GateDecalDraw
    ''' <summary>The base depth draw of a translucent decal (RenderableMesh.ApplyDecalBaseState).</summary>
    BaseDepth
    ''' <summary>The base surface draw of a translucent decal (DrawDecalBaseSurface / DrawSseEffectBaseSurface).</summary>
    BaseSurface
    ''' <summary>A colour draw (DrawSseEngineLit, DrawSseEngineEffect, ApplyMaterial): the decal lists' raster state.</summary>
    Colour
End Enum

''' <summary>DEBUG ONLY (Ola SSE S3 F6, ShadowGate [sse-decal-base-raster] and [sse-decal-colour-raster]): the raster state one draw of a
''' Skyrim SE frame ran with, read back from GL at the draw (PreviewModel.GateDecalRasterLog): the base pass's depth and surface draws of a
''' translucent decal - both into DecalBaseTarget's one D24S8 depth, so their polygon offset's GL values compare directly - and every colour
''' draw with its list (SseRenderPassLaw.SseList) and the depth format of the framebuffer it draws into (Gl43.DepthBias converts the D3D bias
''' with that format's unit).</summary>
Friend NotInheritable Class GateDecalRaster
    Friend Mesh As Object
    Friend Shape As String
    Friend Draw As GateDecalDraw
    ''' <summary>The colour draw's list (SsePass().List); SseList.None for the base draws.</summary>
    Friend List As SseRenderPassLaw.SseList
    ''' <summary>The draw takes its list's bias (RenderableMesh.ResolveDepthBias: a material and not in wireframe; the index comes from the list
    ''' alone, reviewer rev-13 - a decal predicate is not copied here).</summary>
    Friend TakesListBias As Boolean
    ''' <summary>Gl43.GateDrawDepthFormatKey at the draw; Nothing = no depth buffer.</summary>
    Friend DepthFormatKey As String
    Friend OffsetFill As Boolean
    Friend Factor As Single
    Friend Units As Single
    Friend DepthNear As Double
    Friend DepthFar As Double

    ''' <summary>The current GL state (POLYGON_OFFSET_FILL, POLYGON_OFFSET_FACTOR / UNITS, DEPTH_RANGE; GL 4.6 Tables 23.7 / 23.10) and
    ''' the draw framebuffer's depth format.</summary>
    Friend Shared Function Read(mesh As Object, shape As String, draw As GateDecalDraw, list As SseRenderPassLaw.SseList, takesListBias As Boolean) As GateDecalRaster
        Dim r As New GateDecalRaster With {.Mesh = mesh, .Shape = shape, .Draw = draw, .List = list, .TakesListBias = takesListBias,
                                           .DepthFormatKey = Gl43.GateDrawDepthFormatKey()}
        r.OffsetFill = OpenTK.Graphics.OpenGL4.GL.IsEnabled(OpenTK.Graphics.OpenGL4.EnableCap.PolygonOffsetFill)
        OpenTK.Graphics.OpenGL4.GL.GetFloat(OpenTK.Graphics.OpenGL4.GetPName.PolygonOffsetFactor, r.Factor)
        OpenTK.Graphics.OpenGL4.GL.GetFloat(OpenTK.Graphics.OpenGL4.GetPName.PolygonOffsetUnits, r.Units)
        Dim range(1) As Double
        OpenTK.Graphics.OpenGL4.GL.GetDouble(OpenTK.Graphics.OpenGL4.GetPName.DepthRange, range)
        r.DepthNear = range(0) : r.DepthFar = range(1)
        Return r
    End Function

    ''' <summary>This record's state as one comparable line (StateTextOf).</summary>
    Friend Function StateText() As String
        Return StateTextOf(OffsetFill, Factor, Units, DepthNear, DepthFar)
    End Function

    ''' <summary>A raster state as one comparable line, the floats by their bits (the rasterizer reads these values, not a rounding of
    ''' them). With the offset off its factor and units are not read by the rasterizer (GL 4.6 14.6.5) and are not part of the state.</summary>
    Friend Shared Function StateTextOf(offsetFill As Boolean, factor As Single, units As Single, near As Double, far As Double) As String
        Dim off = If(offsetFill, $"on factor 0x{BitConverter.SingleToInt32Bits(factor):X8} units 0x{BitConverter.SingleToInt32Bits(units):X8}", "off")
        Return $"offset {off} range [{near.ToString("R", Globalization.CultureInfo.InvariantCulture)}, {far.ToString("R", Globalization.CultureInfo.InvariantCulture)}]"
    End Function
End Class

''' <summary>DEBUG ONLY (S5 F2 tramo p3; propuesta_raiz.md 6, ShadowGate --layer-placement / --layer-placement-sse / --worn-root): the PLACEMENT HALF
''' of PreviewModel.GateDrawLog - one entry each time a draw of a mesh (a shape, Layer Nothing, or one of its overlay layers) hands the geometry's
''' world to a site's constant writers, appended right after the site binds it (PreviewModel.GateDrawPlacementLog; RenderableMesh.GateNotePlacement).
''' <see cref="DrawIndex"/>: the GateDrawLog entry of the draw (its Count - 1 then; -1 with GateDrawLog off). <see cref="Rows"/>: the vec4 rows of
''' the site's placement uniform READ BACK from the GL program (glGetUniformfv) - Fallout 4's World (G-buffer, position capture), cb2 (z-prepass)
''' and WorldViewProj (effect), Skyrim SE's World (z-prepass); Nothing when the site writes no such uniform or the program has none.
''' <see cref="World"/>: the row-vector world matrix the site's writers took (Fallout 4's effect: EffectGeometryWorld); <see cref="Ni"/>: Skyrim SE's
''' geometry NiTransform the site's writers took (Lighting, effect, utility); <see cref="Space"/>: the lighting PS's model space of the app's
''' program (uSseLitSpace). The count of a site's entries for one (mesh, layer) is the count of that draw's passes through the site.</summary>
Friend NotInheritable Class GateDrawPlacement
    Friend Mesh As PreviewModel.RenderableMesh
    Friend Layer As OverlayMaterialLayer
    Friend Site As String
    Friend DrawIndex As Integer
    Friend Rows As Vector4()
    Friend World As Matrix4?
    Friend Ni As SseLightingConstants.SseNiTransform?
    Friend Space As Matrix3?
    ''' <summary>The technique the site drew with (Skyrim SE's z-prepass: the slot 0x2B technique; Nothing elsewhere).</summary>
    Friend Technique As UInteger?
    ''' <summary>The closed list of sites (every writer of GateNotePlacement): Fallout 4's G-buffer record (ApplyFo4GBufferDraw), effect
    ''' (ApplyFo4EffectDraw), z-prepass (DrawFo4EnginePrepass) and an overlay layer's position capture (EnginePositions); Skyrim SE's Lighting pass
    ''' (BindSseLitPass), effect (BindSseEffectStage), utility stage (BindSseUtilityStage), z-prepass (DrawSseEnginePrepass) and the app program's
    ''' lighting space (ApplyMaterial, uSseLitSpace).</summary>
    Friend Const SiteGBuffer As String = "gbuffer", SiteEffect As String = "effect", SitePrepass As String = "prepass", SiteCapture As String = "capture",
                 SiteSseLit As String = "sse-lit", SiteSseEffect As String = "sse-effect", SiteSseUtility As String = "sse-utility",
                 SiteSsePrepass As String = "sse-prepass", SiteSseLitSpace As String = "sse-litspace"
    ''' <summary>The vec4 rows of the uniform array <paramref name="name"/> of <paramref name="program"/> as the GL holds them (name[0], name[1], ...
    ''' while the element is active; a plain vec4 by its name); Nothing when the program has none.</summary>
    Friend Shared Function ReadRows(program As Integer, name As String) As Vector4()
        Dim r As New List(Of Vector4)
        For i = 0 To 15
            Dim loc = OpenTK.Graphics.OpenGL4.GL.GetUniformLocation(program, $"{name}[{i}]")
            If loc < 0 AndAlso i = 0 Then loc = OpenTK.Graphics.OpenGL4.GL.GetUniformLocation(program, name)
            If loc < 0 Then Exit For
            Dim v(3) As Single
            OpenTK.Graphics.OpenGL4.GL.GetUniform(program, loc, v)
            r.Add(New Vector4(v(0), v(1), v(2), v(3)))
        Next
        Return If(r.Count = 0, Nothing, r.ToArray())
    End Function
End Class
#End If

''' <summary>THE GATES' EXACT ARITHMETIC (ParityGate sse-editor-box in Debug and Release, ShadowGate --sse-bone-bounds; no caller in the app): a finite Double as an exact integer, x * 2^1100
''' (every finite Double is m * 2^e with e &gt;= -1074), so sums and products of Doubles compare without rounding.</summary>
Friend Module GateExact
    Friend Function ExactDyadic(x As Double) As Numerics.BigInteger
        Dim b = BitConverter.DoubleToInt64Bits(x)
        Dim ex = CInt((b >> 52) And &H7FFL), m = b And &HFFFFFFFFFFFFFL
        If ex = 0 Then ex = 1 Else m = m Or &H10000000000000L
        Dim r = Numerics.BigInteger.Multiply(New Numerics.BigInteger(m), Numerics.BigInteger.Pow(2, ex - 1075 + 1100))
        Return If(b < 0, -r, r)
    End Function
End Module

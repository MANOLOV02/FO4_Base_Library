Option Strict On
Option Explicit On

Imports System.Numerics
Imports NiflySharp.Blocks
Imports NiflySharp.Structs

''' <summary>Export Model (user order 23-dec-2026: the exported file keeps the state the view shows): a material variable at the value the view draws it at, read
''' from a drawn material (<see cref="ValorEnReposo"/>, through the draw's own readers) and written into the NIF's block (<see cref="EscribirEnReposo"/>, the inverse of
''' MaterialRest.MaterialValue). Used by RenderableMesh.EscribirElReposo alone.</summary>
Friend Module ReposoEscrito

    ''' <summary>The value <paramref name="v"/> is drawn at: a float in X, a colour in XYZ.</summary>
    Friend Function ValorEnReposo(m As PreviewModel.RenderableMesh.MaterialData, v As RestVariable) As Vector3
        If Not MaterialRest.IsColour(v) Then
            If v = RestVariable.AlphaTestRef Then Return New Vector3(m.EngineAlphaAtRest().Threshold, 0, 0)
            Return New Vector3(m.RestValue(v), 0, 0)
        End If
        Dim mb = m.MaterialBase
        Dim cual As FO4UnifiedMaterial_Class.ColorDelArchivo
        Select Case v
            Case RestVariable.SpecularColor : cual = FO4UnifiedMaterial_Class.ColorDelArchivo.Specular
            Case RestVariable.LightingEmissiveColor : cual = FO4UnifiedMaterial_Class.ColorDelArchivo.Emittance
            Case RestVariable.EffectEmissiveColor : cual = FO4UnifiedMaterial_Class.ColorDelArchivo.Base
            Case Else : cual = If(mb.SkinTint, FO4UnifiedMaterial_Class.ColorDelArchivo.SkinTint, FO4UnifiedMaterial_Class.ColorDelArchivo.HairTint)
        End Select
        Dim c = m.RestColourAt(v, mb.ColorDelMotor(cual))
        Return New Vector3(c.X, c.Y, c.Z)
    End Function

    ''' <summary>The same value of <paramref name="v"/>: a float, exactly; a colour, at the 8 bits per channel the material reads a file's at
    ''' (FO4UnifiedMaterial_Class.ColorDelMotor), whatever float the block holds.</summary>
    Friend Function MismoEnReposo(v As RestVariable, a As Vector3, b As Vector3) As Boolean
        If Not MaterialRest.IsColour(v) Then Return a.X = b.X
        Dim canal = Function(x As Single) CInt(Math.Round(Math.Clamp(x, 0.0F, 1.0F) * 255))
        Return canal(a.X) = canal(b.X) AndAlso canal(a.Y) = canal(b.Y) AndAlso canal(a.Z) = canal(b.Z)
    End Function

    ''' <summary>Writes the value <paramref name="m"/> draws <paramref name="v"/> at into the block's field (<paramref name="shader"/>, or
    ''' <paramref name="alfa"/> for the threshold). A variable no field of the block holds is left: the caller tells it.</summary>
    Friend Sub EscribirEnReposo(shader As NiObjectNET, alfa As NiAlphaProperty, v As RestVariable, m As PreviewModel.RenderableMesh.MaterialData)
        Dim x = ValorEnReposo(m, v)
        If v = RestVariable.AlphaTestRef Then
            If alfa IsNot Nothing Then alfa.Threshold = CByte(x.X)
            Return
        End If
        Dim e = TryCast(shader, BSEffectShaderProperty)
        If e IsNot Nothing Then
            Select Case v
                Case RestVariable.UOffset : e.UVOffset = New TexCoord(x.X, e.UVOffset.V)
                Case RestVariable.VOffset : e.UVOffset = New TexCoord(e.UVOffset.U, x.X)
                Case RestVariable.UScale : e.UVScale = New TexCoord(x.X, e.UVScale.V)
                Case RestVariable.VScale : e.UVScale = New TexCoord(e.UVScale.U, x.X)
                Case RestVariable.EffectEmissiveMultiple : e.BaseColorScale = x.X
                Case RestVariable.EffectEmissiveColor : e.BaseColor = New Color4(x.X, x.Y, x.Z, e.BaseColor.A)
                Case RestVariable.Alpha : e.BaseColor = New Color4(e.BaseColor.R, e.BaseColor.G, e.BaseColor.B, x.X)
                Case RestVariable.FalloffStartAngle : e.FalloffStartAngle = x.X
                Case RestVariable.FalloffStopAngle : e.FalloffStopAngle = x.X
                Case RestVariable.FalloffStartOpacity : e.FalloffStartOpacity = x.X
                Case RestVariable.FalloffStopOpacity : e.FalloffStopOpacity = x.X
                Case RestVariable.EffectSoftDepth : e.SoftFalloffDepth = x.X
            End Select
            Return
        End If
        Dim l = TryCast(shader, BSLightingShaderProperty)
        If l Is Nothing Then Return
        Dim sse = m.RestGame().GetValueOrDefault()
        Select Case v
            Case RestVariable.UOffset : l.UVOffset = New TexCoord(x.X, l.UVOffset.V)
            Case RestVariable.VOffset : l.UVOffset = New TexCoord(l.UVOffset.U, x.X)
            Case RestVariable.UScale : l.UVScale = New TexCoord(x.X, l.UVScale.V)
            Case RestVariable.VScale : l.UVScale = New TexCoord(l.UVScale.U, x.X)
            Case RestVariable.LightingEmissiveMultiple : l.EmissiveMultiple = x.X
            Case RestVariable.LightingEmissiveColor : l.EmissiveColor = New Color4(x.X, x.Y, x.Z, l.EmissiveColor.A)
            Case RestVariable.SpecularColor : l.SpecularColor = New Color3(x.X, x.Y, x.Z)
            Case RestVariable.SpecularStrength : l.SpecularStrength = x.X
            Case RestVariable.Refraction : l.RefractionStrength = x.X
            Case RestVariable.EnvMapScale : l.EnvironmentMapScale = x.X
            Case RestVariable.Glossiness : If sse Then l.Glossiness = x.X Else l.Smoothness = x.X
            Case RestVariable.Alpha : l.Alpha = x.X
            Case RestVariable.LightingEffect1 : If sse Then l.Softlight = x.X Else l.SubsurfaceRolloff = x.X
            Case RestVariable.LightingEffect2 : l.RimlightPower = x.X
            Case RestVariable.InnerLayerThickness : l.ParallaxInnerLayerThickness = x.X
            Case RestVariable.RefractionScale : l.ParallaxRefractionScale = x.X
            Case RestVariable.TintColor
                If l.ShaderType_SK_FO4 = NiflySharp.Enums.BSLightingShaderType.SkinTint Then l.SkinTintColor = New Color3(x.X, x.Y, x.Z) Else l.HairTintColor = New Color3(x.X, x.Y, x.Z)
        End Select
    End Sub

End Module

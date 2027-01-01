Option Strict On
Option Explicit On

Imports NiflySharp.Blocks
Imports OpenTK.Mathematics
Imports OpenTK.Graphics.OpenGL4

''' <summary>THE SHADER AN EFFECT PUTS ON AN ACTOR'S BODY (EFSH), SKYRIM SE (RE-Tooling docs\efectos_habilidad_sse\re.md 2): the BSEffectShaderData 0x14026C0F0 makes of the record and hangs on the property of
''' every shape of the actor it touches ([property+0x68]), and the pass BSLightingShaderProperty::GetRenderPasses adds for it (0x14151AFB2..B0C2): BSEffectShader's MEMBRANE.
''' <list type="bullet">
''' <item>Its values (<see cref="DataAt"/>): 0x14026C270 at creation and 0x14026C830 each frame, whole. The preview shows it after its ramps: the fill and the edge at their persistent alpha (0x14026CED7), the
''' colour past its last key.</item>
''' <item>The shapes (<see cref="Touches"/>, <see cref="PrunedByNode"/>): 0x14026C600, 0x14151CA80, 0x14151AFBF.</item>
''' <item>The pass (<see cref="Technique"/>, <see cref="OrderKey"/>): 0x14151AFCA..B06F.</item>
''' </list>
''' The game goes on moving the texture and the two alphas; the preview shows the effect still, and its notice says so (<see cref="Moving"/>; user decision of 1-jan-2027).
''' Gate: ParityGate ability-visuals (oracle ability_visuals.tsv.gz, scripts\emu_efsh.py: the exe's own code); mutants (Debug) efsh-colour-last-key, efsh-no-bit23, efsh-edge-never-moves.</summary>
Public NotInheritable Class ActorEffectShader
    Public ReadOnly FormID As UInteger
    ''' <summary>Bit 0 «No Membrane Shader» off. With it on the game makes no data and walks no shape (0x1405E0D55..5C): only its particles.</summary>
    Public ReadOnly OnTheBody As Boolean
    ''' <summary>It keeps particles alive for as long as it lasts, which the preview does not draw: bit 3 «No Particle Shader» off, a particle texture and a persistent count.</summary>
    Public ReadOnly KeepsParticles As Boolean
    ''' <summary>What the game keeps changing once the effect stays, by name, as the frame's notice says it: the place of the fill (its speed, 0x14026CC7C..C9B; without a fill the texture is one colour and there
    ''' is nothing to move) and each alpha whose pulse changes it within 0..1 (0x14026CB7E..BC4, 0x14026CC28..C77). Nothing: it stands still in the game too.</summary>
    Friend ReadOnly Moving As String
    ''' <summary>ICON and NAM8, as the texture dictionaries name them; "" = none.</summary>
    Friend ReadOnly FillTexture As String
    Friend ReadOnly PaletteTexture As String

    Private ReadOnly _flags As UInteger
    Private ReadOnly _keyColour(2) As Vector3, _keyScale(2) As Single, _keyTime(2) As Single
    Private ReadOnly _fill As (Persistent As Single, Amplitude As Single, Frequency As Single), _edge As (Persistent As Single, Amplitude As Single, Frequency As Single)
    Private ReadOnly _edgeColour As Vector3, _scale As Vector2, _fallOff As Single, _source As Integer, _destination As Integer
    ''' <summary>The texture's speed (0x14026CC7C..C9B), in textures a second.</summary>
    Friend ReadOnly Speed As Vector2

    ''' <summary>The EFSH <paramref name="formID"/>; Nothing when the load order has none.</summary>
    Public Shared Function FromRecord(formID As UInteger, pm As PluginManager) As ActorEffectShader
        Dim rec = If(formID = 0UI, Nothing, pm.GetRecord(formID))
        If rec Is Nothing OrElse rec.Header.Signature <> "EFSH" Then Return Nothing
        Dim v = TryCast(Canon.CanonRecords.Efsh(rec, pm), Canon.EfshSSE)
        Return If(v Is Nothing, Nothing, New ActorEffectShader(formID, v))
    End Function

    Friend Sub New(formID As UInteger, v As Canon.EfshSSE)
        Me.FormID = formID
        _flags = v.Flags
        OnTheBody = Not Bit(0)
#If DEBUG Then
        ' EstadoAbGate --ability-visuals [av-bit0]'s directed mutant
        If Fo4GBufferConstants.GateMutantOn("efsh-bit0-ignored") Then OnTheBody = True
#End If
        KeepsParticles = Not Bit(3) AndAlso Not String.IsNullOrEmpty(v.ParticleShaderTexture) AndAlso v.ParticleShaderPersistantParticleCount > 0.0F
        FillTexture = PathOf(v.FillTexture) : PaletteTexture = PathOf(v.MembranePaletteTexture)
        _keyColour(0) = Colour(v.FillTextureEffectColorKey1Red, v.FillTextureEffectColorKey1Green, v.FillTextureEffectColorKey1Blue)
        _keyColour(1) = Colour(v.FillTextureEffectColorKey2Red, v.FillTextureEffectColorKey2Green, v.FillTextureEffectColorKey2Blue)
        _keyColour(2) = Colour(v.FillTextureEffectColorKey3Red, v.FillTextureEffectColorKey3Green, v.FillTextureEffectColorKey3Blue)
        _keyScale(0) = v.FillTextureEffectColorKeyScaleTimeColorKey1Scale : _keyTime(0) = v.FillTextureEffectColorKeyScaleTimeColorKey1Time
        _keyScale(1) = v.FillTextureEffectColorKeyScaleTimeColorKey2Scale : _keyTime(1) = v.FillTextureEffectColorKeyScaleTimeColorKey2Time
        _keyScale(2) = v.FillTextureEffectColorKeyScaleTimeColorKey3Scale : _keyTime(2) = v.FillTextureEffectColorKeyScaleTimeColorKey3Time
        _fill = (v.FillTextureEffectPersistentAlphaRatio, v.FillTextureEffectAlphaPulseAmplitude, v.FillTextureEffectAlphaPulseFrequency)
        _edge = (v.EdgeEffectPersistentAlphaRatio, v.EdgeEffectAlphaPulseAmplitude, v.EdgeEffectAlphaPulseFrequency)
        ' «Edge Effect Inverse», bit 4: (c - 255) x 1/255, a light that takes away (0x14026C563..5E3)
        Dim base = If(Bit(4), 255, 0)
        _edgeColour = New Vector3(CSng(CInt(v.EdgeEffectColorRed) - base) * AlphaRefLaw.Inv255, CSng(CInt(v.EdgeEffectColorGreen) - base) * AlphaRefLaw.Inv255,
                                  CSng(CInt(v.EdgeEffectColorBlue) - base) * AlphaRefLaw.Inv255)
        Speed = New Vector2(v.FillTextureEffectTextureAnimationSpeedU, v.FillTextureEffectTextureAnimationSpeedV)
        _scale = New Vector2(v.FillTextureEffectTextureScaleU, v.FillTextureEffectTextureScaleV)
        _fallOff = v.EdgeEffectFallOff
        _source = BlendOf(v.MembraneShaderSourceBlendMode) : _destination = BlendOf(v.MembraneShaderDestBlendMode)
        Dim edgeMoves = Beats(_edge)
#If DEBUG Then
        ' ParityGate ability-visuals [av-moves]'s directed mutant
        If Fo4GBufferConstants.GateMutantOn("efsh-edge-never-moves") Then edgeMoves = False
#End If
        Dim names = {(FillTexture <> "" AndAlso Speed.X <> 0.0F, MaterialRest.DisplayName(RestVariable.UOffset, True)), (FillTexture <> "" AndAlso Speed.Y <> 0.0F, MaterialRest.DisplayName(RestVariable.VOffset, True)),
                     (Beats(_fill), "fill alpha"), (edgeMoves, "edge alpha")}.Where(Function(x) x.Item1).Select(Function(x) x.Item2).ToList()
        If names.Count > 0 Then Moving = $"{String.Join(", ", names)} of the ability effect {If(String.IsNullOrEmpty(v.EditorID), formID.ToString("X8"), v.EditorID)}"
    End Sub

    ''' <summary>The pulse takes that alpha to more than one value within 0..1: a strong one that never leaves 1 does not beat.</summary>
    Private Shared Function Beats(p As (Persistent As Single, Amplitude As Single, Frequency As Single)) As Boolean
        If p.Frequency = 0.0F Then Return False
        Dim a = MathF.Abs(p.Amplitude)
        Return Math.Clamp((1.0F - a) * p.Persistent, 0.0F, 1.0F) <> Math.Clamp((1.0F + a) * p.Persistent, 0.0F, 1.0F)
    End Function

    ''' <summary>Bit <paramref name="n"/> of the flags ([EFSH+0x1B0]).</summary>
    Friend Function Bit(n As Integer) As Boolean
        Return (_flags >> n And 1UI) <> 0UI
    End Function

    Private Shared Function PathOf(p As String) As String
        Return If(String.IsNullOrEmpty(p), "", FO4UnifiedMaterial_Class.CorrectTexturePath(p))
    End Function

    ''' <summary>c x 1/255 ([0x141B5BDC8], 0x14026C374..44E).</summary>
    Private Shared Function Colour(r As Byte, g As Byte, b As Byte) As Vector3
        Return New Vector3(CSng(r) * AlphaRefLaw.Inv255, CSng(g) * AlphaRefLaw.Inv255, CSng(b) * AlphaRefLaw.Inv255)
    End Function

    ''' <summary>The record's blend mode (D3DBLEND) as the NIF's alpha function: the table 0x14207AC08, read at 0x14026C4BC..4E4.</summary>
    Private Shared ReadOnly BlendTable As Integer() = {1, 1, 0, 2, 3, 6, 7, 8, 9, 4, 5, 10}
    Private Shared Function BlendOf(mode As UInteger) As Integer
        Return If(mode < CUInt(BlendTable.Length), BlendTable(CInt(mode)), 0)
    End Function

    ''' <summary>A clock past every key and ramp: the effect as it stays.</summary>
    Friend Const Settled As Single = Single.PositiveInfinity

    ''' <summary>The data's values, 0x14026C830: the colour and its scale at <paramref name="colourClock"/> among the three keys, the two alphas with their pulse at <paramref name="pulseClock"/>, and the
    ''' texture moved by <paramref name="scroll"/>. At rest: (<see cref="Settled"/>, 0, (0, 0)). The actor's own alpha (0x1405DEB24..DEBA4) is 1: only a script changes it.</summary>
    Friend Function DataAt(colourClock As Single, pulseClock As Single, scroll As Vector2) As SseEffectConstants.SseEffectShaderData
        ' the first key at or after the clock, and the one before it (0x14026C9BE..9E3). Two keys at the same time: the one before stays (0x14026C9F3..9FB), so the third is not reached when the second shares its time
        Dim x = If(colourClock > _keyTime(2), _keyTime(2), Math.Max(_keyTime(0), colourClock)), i = 0
        While i < 2 AndAlso x > _keyTime(i) : i += 1 : End While        ' past the third the game reads beyond its keys (only with the first after the third)
        Dim j = Math.Max(i - 1, 0)
#If DEBUG Then
        ' ParityGate ability-visuals [av-values]'s directed mutant: always the last key
        If Fo4GBufferConstants.GateMutantOn("efsh-colour-last-key") Then i = 2 : j = 2
#End If
        Dim c = _keyColour(j), s = _keyScale(j)
        If _keyTime(i) <> _keyTime(j) Then
            Dim w As Single = (x - _keyTime(j)) / (_keyTime(i) - _keyTime(j))
            c = New Vector3(c.X + (_keyColour(i).X - c.X) * w, c.Y + (_keyColour(i).Y - c.Y) * w, c.Z + (_keyColour(i).Z - c.Z) * w)
            s = w * (_keyScale(i) - s) + s
        End If
        Return New SseEffectConstants.SseEffectShaderData With {
            .FillColor = New Vector4(c.X, c.Y, c.Z, Pulse(_fill, pulseClock)), .RimColor = New Vector4(_edgeColour.X, _edgeColour.Y, _edgeColour.Z, Pulse(_edge, pulseClock)), .FillAlphaScale = s,
            .Texcoord = New Vector4(scroll.X, scroll.Y, _scale.X, _scale.Y), .Var68 = _fallOff, .SrcBlend = _source, .DstBlend = _destination}
    End Function

    ''' <summary>(sin(2 pi t f) a + 1) x the persistent alpha, in 0..1 (0x14026CB7E..BC4, 0x14026CC28..C77; [0x1417ED6A0] = 6.2831855; sinf of the CRT).</summary>
    Private Shared Function Pulse(p As (Persistent As Single, Amplitude As Single, Frequency As Single), clock As Single) As Single
        Dim angle As Single = clock * 6.2831855F * p.Frequency
        Dim v As Single = (MathF.Sin(angle) * p.Amplitude + 1.0F) * p.Persistent
        Return Math.Min(Math.Max(v, 0.0F), 1.0F)
    End Function

    ''' <summary>The game puts the pass on a shape: a BSLightingShaderProperty without the refraction bits 15 and 2 (0x14151CA80), no decal (bit 26, 0x14026C6A0..A9), with «Affect Skin Only» only the ones with
    ''' bit 10 or 21 (0x14026C661..681), and no eye (bit 17, 0x14151AFBF).</summary>
    Friend Function Touches(s As SseRenderPassLaw.SseShapeInputs) As Boolean
        If s.IsEffect OrElse s.Refraction OrElse s.TempRefraction OrElse s.Decal OrElse s.Eye Then Return False
        Return Not Bit(5) OrElse s.FaceGenDetail OrElse s.FaceGenRgbTint
    End Function

    ''' <summary>The nodes whose branch the walk leaves out (0x1405E1850; with «No Weapons», bit 10, 0x1405E18B0 -&gt; 0x1402889A0 too), as the exe's own table of names has them (0x140224BE0).</summary>
    Private Shared ReadOnly MagicNodes As New HashSet(Of String)({"NPC Head MagicNode [Hmag]", "NPC L MagicNode [LMag]", "NPC R MagicNode [RMag]"}, StringComparer.OrdinalIgnoreCase)
    Private Shared ReadOnly WeaponNodes As New HashSet(Of String)({"Weapon", "WeaponSword", "WeaponDagger", "WeaponAxe", "WeaponMace", "Shield", "WeaponBack", "WeaponBow", "Quiver"}, StringComparer.OrdinalIgnoreCase)

    ''' <summary>The shape hangs under one of those nodes: the actor's node its whole model is put on, or a node of its own NIF. A shape with a skin hangs from the actor's root or its face, and keeps none.</summary>
    Friend Function PrunedByNode(shape As IRenderableShape) As Boolean
        Dim puesto = TryCast(shape, IRuntimeSkinOverride)?.WholeMountResult
        If Not puesto.HasValue Then Return False
        Dim fuera = Function(name As String) name IsNot Nothing AndAlso (MagicNodes.Contains(name) OrElse Bit(10) AndAlso WeaponNodes.Contains(name))
        If puesto.Value.Destination = GameAttachLaw.WholeMountDestination.Node AndAlso fuera(puesto.Value.Target) Then Return True
        Dim nif = shape.NifContent, o = TryCast(shape.NifShape, NiAVObject)
        If nif Is Nothing OrElse o Is Nothing Then Return False
        Using NifStaticState.Ambito(nif)
            Dim seen As New HashSet(Of NiAVObject)(ReferenceEqualityComparer.Instance), n As NiAVObject = NifLinkLaw.EngineParentNode(nif, NifLinkLaw.Arbol(nif), o)
            While n IsNot Nothing AndAlso seen.Add(n)
                If fuera(n.Name?.String) Then Return True
                n = NifLinkLaw.EngineParentNode(nif, NifLinkLaw.Arbol(nif), n)
            End While
        End Using
        Return False
    End Function

    ''' <summary>The technique of the pass on a shape (0x14151AFCA..B067): BSEffectShader with MEMBRANE (bit 15).</summary>
    Friend Function Technique(s As SseRenderPassLaw.SseShapeInputs) As UInteger
        Dim t As UInteger = &H8042UI
        If s.VertexColorsFlag Then t = t Or 1UI
        If s.LitSkinned Then t = t Or 8UI
        If Not s.ModelSpaceNormals Then t = t Or &H30UI
        If Bit(1) Then t = t Or &H80000UI                                  ' «Membrane Grayscale Color» (0x14151AFF4)
        If Bit(2) Then t = t Or &H100000UI                                 ' «Membrane Grayscale Alpha» (0x14151B001)
        If Bit(6) Then t = t Or &H200000UI                                 ' «Ignore Alpha» (0x14151B00E)
        If Bit(7) Then t = t Or &H20000UI                                  ' «Project UVs» (0x14151B01C)
        ' the shape's alpha test, unless «Ignore Base Geometry Alpha» (0x14151B02F..B049): the holes of hair and mesh cloth
        Dim cut = Not Bit(8) AndAlso s.AlphaPropertyPresent AndAlso s.Test
#If DEBUG Then
        ' ParityGate ability-visuals [av-technique]'s directed mutant
        If Fo4GBufferConstants.GateMutantOn("efsh-no-bit23") Then cut = False
#End If
        If cut Then t = t Or &H800000UI
        If Bit(9) Then t = t Or &H10000UI                                  ' «Lighting» (0x14151B04F)
        If _destination = 0 Then t = t Or &H400UI                          ' the destination ONE (0x14151B05F..067)
        Return t
    End Function

    ''' <summary>The pass's place in list 4: its pass ID (technique + 0x4000002C, 0x14151B06A), before the lighting decals' (0x4800002D + descriptor); the sub-list of its shape (0x141560D39..D86); the last
    ''' registered first.</summary>
    Friend Function OrderKey(s As SseRenderPassLaw.SseShapeInputs) As PreviewModel.OpaqueOrder
        Return New PreviewModel.OpaqueOrder With {.Slot = 0, .Pass = PassId(Technique(s)), .SubList = SseRenderPassLaw.SubList(s), .NewestFirst = True}
    End Function

    Friend Shared Function PassId(technique As UInteger) As UInteger
        Return technique + &H4000002CUI
    End Function

    ''' <summary>The blend of SseEffectConstants.Membrane's mode (0x14155843C..4D9); Nothing for 0: the state the pass finds, off (0x14151FD11, 0x141558131).</summary>
    Friend Shared Function BlendFactors(mode As Integer) As (Source As BlendingFactor, Destination As BlendingFactor)?
        Select Case mode
            Case 1 : Return (BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha)
            Case 2 : Return (BlendingFactor.SrcAlpha, BlendingFactor.One)
            Case 3 : Return (BlendingFactor.DstColor, BlendingFactor.OneMinusSrcAlpha)
            Case 4 : Return (BlendingFactor.Zero, BlendingFactor.SrcColor)
            Case Else : Return Nothing
        End Select
    End Function
End Class

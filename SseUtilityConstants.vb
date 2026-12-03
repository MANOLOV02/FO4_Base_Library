Imports OpenTK.Mathematics

''' <summary>THE CONSTANTS OF THE SKYRIM SE UTILITY PROGRAMS (g7), BY NAME: what BSUtilityShader's SetupTechnique 0x141566710 (cb0),
''' SetupMaterial 0x141567010 (cb1) and SetupGeometry 0x1415673F0 (cb2) write for each name the transcribed GLSL declares
''' (Tools\ShaderTranscription\sse-utility), for the passes the app draws with them: the depth / shadow-map passes. The screen-space shadow mask of the
''' sun (the mask techniques, t AND &amp;H1E00000) is not drawn since shadows v3 (the app's visibility pass replaces it, v3 §3.2): its names' laws left with
''' shadows v3 F5 (<see cref="SeatKindNoFrameReader"/>); of the mask stays only <see cref="MaskAlphaTestRef"/>, the game's sun margin that beta_max is
''' derived from (AppShadowLaw.BiasSeparationMax). SkyrimSE.exe 1.7.104.0; the same rules as SseLightingConstants (Single arithmetic in the exe's order, one owner per value, explicit inputs; a
''' name the technique does not reach is Nothing; every name has its seat in <see cref="Seats"/>). The names both classes declare
''' (VPOSOffset, cb11, the cb12 rows, TexcoordOffset) have their one owner in SseLightingConstants.</summary>
Friend Module SseUtilityConstants

    ''' <summary>The mask's receiver bias scales (SG 0x141568300): 0.00025 [0x141B4ACA8] (.y, 0x14156890E) and 8.333e-5 [0x141B4ACA4]
    ''' (.z, 0x141568928).</summary>
    Friend ReadOnly ShadowBiasYScale As Single = BitConverter.UInt32BitsToSingle(&H3983126FUI)
    Friend ReadOnly ShadowBiasZScale As Single = BitConverter.UInt32BitsToSingle(&H38AEC33FUI)
    ''' <summary>fShadowDirectionalBiasScale:Display (Setting 0x1420D9510, .data 0.3), read at 0x1415688F4 for a directional light.</summary>
    Friend Const ShadowDirectionalBiasScale As Single = 0.3F
    ''' <summary>fShadowBiasScale:Display (Setting 0x1420D9078, .data 1.0): what the base constructor BSShadowLight 0x14155C4B0 leaves in light+0x540
    ''' (0x14155C56A / 0x14155C572). It is NOT the sun's: see <see cref="ShadowLightCtorBias"/>.</summary>
    Friend Const ShadowBiasScaleSetting As Single = 1.0F
    ''' <summary>light+0x540 of BSShadowDirectionalLight: its constructor 0x14157E490 calls the base at 0x14157E4BA and then overwrites the field with
    ''' 60.0 at 0x14157E8A3 (mov dword ptr [rbx+0x540], 0x42700000).</summary>
    Friend Const ShadowDirectionalLightBias As Single = 60.0F

    ''' <summary>The classes of shadow light of the exe (RTTI: BSShadowLight's three concrete classes; vtables 0x141B4E5F8, 0x141B4EFE0, 0x141B4F0F0). The virtuals +0x28 (Frustum
    ''' answers true, 0x141587F80) and +0x38 (Parabolic answers true, 0x141588E30) are what the mask's SetupGeometry tests for "directional" (0x1415683E4..3FD); the base's
    ''' 0x14155DBB0 / 0x14155DBC0 answer false.</summary>
    Friend Enum SseShadowLightClass
        ''' <summary>BSShadowDirectionalLight, ctor 0x14157E490: the sun, created only at 0x14150BDB4 and kept at ShadowSceneNode+0x210 (0x14150BDC1).</summary>
        Directional
        ''' <summary>BSShadowFrustumLight, ctor 0x1415872E0 (factory 0x14150C8D5..906).</summary>
        Frustum
        ''' <summary>BSShadowParabolicLight, ctor 0x141587F90 (factory 0x14150C915..963).</summary>
        Parabolic
    End Enum

    ''' <summary>THE CLASS OF A LIGHT OF THE PREVIEW'S RIG IN THE MASK PASS (the one pass that reads light+0x540: 0x141568906, 0x141568920). Every rig light that casts is a direction fitted with
    ''' an orthographic map (D-9; P1 draws the fills as added passes of the same lighting program, which does not read the field), so all of them are the class of a direction: the
    ''' sun's.</summary>
    Friend Const RigShadowLightClass As SseShadowLightClass = SseShadowLightClass.Directional

    ''' <summary>light+0x540 as the constructor chain of <paramref name="lightClass"/> leaves it: Directional 60.0 (0x14157E8A3, after the base's); Frustum and Parabolic keep the base's
    ''' fShadowBiasScale (their ctors 0x1415872E0 / 0x141587F90 call the base at 0x141587317 / 0x141587FBE and do not write it). Those two are then overwritten by their creators with
    ''' a value that is not the class's: LIGHT_CREATE_PARAMS +0x14 (0x14150C96B / 0x14150C970) or the LIGH form's (0x1403002CD); no such light exists in the preview, the caller of the
    ''' mask's law gives it. No creator writes the sun's.</summary>
    Friend Function ShadowLightCtorBias(lightClass As SseShadowLightClass) As Single
#If DEBUG Then
        ' ParityGate sse-constants-law [bias]: the base ctor's value instead of the class's.
        If Fo4GBufferConstants.GateMutantOn("sse-bias-ctor-base") Then Return ShadowBiasScaleSetting
#End If
        Return If(lightClass = SseShadowLightClass.Directional, ShadowDirectionalLightBias, ShadowBiasScaleSetting)
    End Function
    ''' <summary>[0x1434869B0] = 1.0 (0x1414EAEA7) and [0x1420D8FFC] = 1.0 (0x1414EAEB1), the loader's immediates.</summary>
    Friend Const ShadowBiasGlobal As Single = 1.0F
    Friend Const ShadowBiasZGlobal As Single = 1.0F

    ''' <summary>AlphaTestRef of the mask pass (cb2, SG 0x1415688B0..954; s1_re 4.2): s = directional ? fShadowDirectionalBiasScale :
    ''' 1.0 [0x141B5BE28] (0x1415688AD..906; the light is directional when its virtual +0x28 and +0x38 both answer false,
    ''' 0x1415683E4..3FD: <see cref="SseShadowLightClass"/>); .y = ((light+0x540 * 0.00025) * s) * [0x1434869B0] (0x141568906..946), .z = ((light+0x540 * 8.333e-5) *
    ''' [0x1420D8FFC]) * [0x1434869B0] (0x141568920..954): the sun's 0.0045 and 0.005, in the map's normalized depth (the PS subtracts them from M2 . P). <paramref name="shadowBiasMultiplier"/> multiplies
    ''' both (1 = the game's own bias: the value F0 took beta_max from, shadows v3 §6.6; the app's shadow reads no mask since shadows v3, its Bias is
    ''' AppShadowLaw.BiasSeparation). .x / .w are not written
    ''' by the mask pass (the record 11381 reads .y / .z; its alpha test is cb11).</summary>
    Friend Function MaskAlphaTestRef(lightClass As SseShadowLightClass, light540 As Single, shadowBiasMultiplier As Single) As Vector4
        Dim s As Single = If(lightClass = SseShadowLightClass.Directional, ShadowDirectionalBiasScale, 1.0F)
        Dim y As Single = (light540 * ShadowBiasYScale) * s
        Dim z As Single = (light540 * ShadowBiasZScale) * ShadowBiasZGlobal
        y = y * ShadowBiasGlobal
        z = z * ShadowBiasGlobal
        Dim b = shadowBiasMultiplier
#If DEBUG Then
        ' ParityGate sse-constants-law [bias]: the knob left out.
        If Fo4GBufferConstants.GateMutantOn("sse-bias-no-knob") Then b = 1.0F
#End If
        Return New Vector4(0.0F, y * b, z * b, 0.0F)
    End Function

    ' =============================================================================================================================
    ' The rest of BSUtilityShader's names. t = the technique [shader +0x90] (0x141566865), the pass's property rbp = [pass+8] and
    ' geometry rbx = [pass+0x10] (0x1415674C2..CC); the PS group-2 holder r15 = [0x1420CFF50] (0x141567427; null = no PS bound).
    ' =============================================================================================================================

    ''' <summary>(t AND 0x20004000) = &H4000: the branch 0x1415678BA..8C6 / 0x141566DA4..DB0 that skips the geometry names below and
    ''' writes ParabolaParam.</summary>
    Friend Function UtlParaboloidBranch(t As UInteger) As Boolean
        Return (t And &H20004000UI) = &H4000UI
    End Function

    ''' <summary>The mask techniques: t AND &H1E00000 (bits 21..24; 0x1415668EA, 0x141567685).</summary>
    Friend Function UtlMaskTechnique(t As UInteger) As Boolean
        Return (t And &H1E00000UI) <> 0UI
    End Function

    ''' <summary>World[4] (VS cb2): without technique bit 2 (0x1415674E1): the geometry's world transform - a particle system's (geometry
    ''' vfunc +0x80 non-null, 0x1415674EA..4F9) with its translation moved to the world point of geometry +0x110..+0x118 c:
    ''' (((m[0][1] c.y + m[0][0] c.x) + m[0][2] c.z) s + t.x, ((m[1][1] c.y + m[1][0] c.x) + m[1][2] c.z) s + t.y, ((m[2][0] c.x +
    ''' m[2][1] c.y) + m[2][2] c.z) s + t.z) (0x1415674FF..60B) - through <see cref="SseWorldMatrix.WorldRelativeMatrix"/>
    ''' (0x141567617 / 0x14156763C) and D3DXMatrixTranspose (0x14156765D). Then, outside the mask techniques and the paraboloid
    ''' branch, (t AND &H1E00100) = 0x100 rewrites it with the plain world transform (0x1415679D4..A05). Nothing = not written.</summary>
    Friend Function UtlWorld(t As UInteger, world As SseLightingConstants.SseNiTransform, particleCenter As Vector3?, eye As Vector3,
                             route As SseD3dx9.SseD3dxRoute) As Vector4()
        Dim m As Matrix4?
        If (t And 4UI) = 0UI Then
            Dim w = world
#If DEBUG Then
            ' ParityGate sse-constants-law [geometry]: the particle system's centre ignored.
            If Fo4GBufferConstants.GateMutantOn("sse-utlworld-noparticle") Then particleCenter = Nothing
#End If
            If particleCenter.HasValue Then
                Dim c = particleCenter.Value, r = world.Rotation, s = world.Scale, tr = world.Translation
                w.Translation = New Vector3(((r.M12 * c.Y + r.M11 * c.X) + r.M13 * c.Z) * s + tr.X,
                                            ((r.M22 * c.Y + r.M21 * c.X) + r.M23 * c.Z) * s + tr.Y,
                                            ((r.M31 * c.X + r.M32 * c.Y) + r.M33 * c.Z) * s + tr.Z)
            End If
            m = SseD3dx9.MatrixTranspose(route, SseWorldMatrix.WorldRelativeMatrix(w, eye))
        End If
        If Not UtlMaskTechnique(t) AndAlso Not UtlParaboloidBranch(t) AndAlso (t And &H1E00100UI) = &H100UI Then
            m = SseD3dx9.MatrixTranspose(route, SseWorldMatrix.WorldRelativeMatrix(world, eye))
        End If
        If Not m.HasValue Then Return Nothing
        Return {m.Value.Row0, m.Value.Row1, m.Value.Row2, m.Value.Row3}
    End Function

    ''' <summary>The geometry names the SG writes outside the mask techniques and the paraboloid branch (0x1415678BA..8C6).</summary>
    Private Function UtlGeometryBranch(t As UInteger) As Boolean
        Return Not UtlMaskTechnique(t) AndAlso Not UtlParaboloidBranch(t)
    End Function

    ''' <summary>[0x1420D69F4] (.data 0; written by the water code 0x1405299B0: 0x140529BE0, 0x140529C29, 0x140529C62).</summary>
    Friend Structure SseWaterState
        Public Depth As Single
    End Structure

    ''' <summary>WaterParams (VS cb2): with (t AND &H1200) = &H1200 (0x141567A1E..A2B) .x = [0x1420D69F4] (0x141567A9C..AAF).</summary>
    Friend Function WaterParams(t As UInteger, water As SseWaterState) As Vector4?
        If Not UtlGeometryBranch(t) OrElse (t And &H1200UI) <> &H1200UI Then Return Nothing
        Return New Vector4(water.Depth, 0.0F, 0.0F, 0.0F)
    End Function

    ''' <summary>EyePos (VS cb2): outside (t AND &H1200) = &H1200, with technique bit 9 (0x141567AC5): bit 10 also gives .xyz =
    ''' D3DXVec3TransformCoord(the accumulator eye [[0x1433D3DA8]+0x16C], the inverse world 0x140FDEEC0 of geom +0x7C)
    ''' (0x141567AD8..B07); .w = property +0x104 (0x141567B0C..B12). XyzWritten false = bit 10 clear.</summary>
    Friend Function UtlEyePos(t As UInteger, world As SseLightingConstants.SseNiTransform, accumulatorEye As Vector3, prop104 As Single,
                              route As SseD3dx9.SseD3dxRoute) As (Value As Vector4, XyzWritten As Boolean)?
        If Not UtlGeometryBranch(t) OrElse (t And &H1200UI) = &H1200UI OrElse (t And &H200UI) = 0UI Then Return Nothing
        If (t And &H400UI) = 0UI Then Return (New Vector4(0.0F, 0.0F, 0.0F, prop104), False)
        Dim p = SseD3dx9.Vec3TransformCoord(route, accumulatorEye, SseWorldMatrix.InverseWorldMatrix(world))
        Return (New Vector4(p, prop104), True)
    End Function

    ''' <summary>[0x141820E34] = 128, [0x141820E20] = 1/127 (0x3C010204), [0x141820E1C] = 1/128, [0x141B5BF6C] = 255: the debug ramp.</summary>
    Friend ReadOnly DebugRampMid As Single = BitConverter.UInt32BitsToSingle(&H43000000UI)
    Friend ReadOnly DebugRampInv127 As Single = BitConverter.UInt32BitsToSingle(&H3C010204UI)
    Friend ReadOnly DebugRampInv128 As Single = BitConverter.UInt32BitsToSingle(&H3C000000UI)
    Friend ReadOnly DebugRamp255 As Single = BitConverter.UInt32BitsToSingle(&H437F0000UI)

    ''' <summary>What DebugColor reads: the debug mode [0x1420D6974] (.data 0; the console 0x140382940 writes it), the pass byte +0x1D,
    ''' the accumulator's map [acc+0xD0] lookup of the property's [+0x60] (found: the node's u32 +0x10) and its count [acc+0xF0], and the
    ''' accumulator's colour [acc+0x118..0x120] (acc = [0x1433D3DA8], 0x1414ECB90).</summary>
    Friend Structure SseDebugColorInputs
        Public DebugMode As Integer
        Public PassByte1D As Byte
        Public LookupFound As Boolean
        Public LookupValue As UInteger
        Public AccumulatorCount As UInteger
        Public AccumulatorColour As Vector3
    End Structure

    ''' <summary>DebugColor (PS cb2), with a PS (r15, 0x141567B1B): technique bit 17 (0x141567B2A): v = float(pass +0x1D)
    ''' (0x141567B3B..B44); with mode 0xA (0x141567B6F) v = float(found ? node +0x10 : 0) 255 / float(acc +0xF0) (0x141567B7C..C07);
    ''' then (min(max((v - 128) / 127 ... as mulss of 1/127, 0x141567C20..C3D)), min(max((128 - v) (1/128))), min(max((128 - |v - 128|)
    ''' (1/128))), 1.0) with minss 1.0 / maxss 0 (0x141567C2B..C7C); else technique bit 19 (0x141567C8C) = (acc +0x118, +0x11C, +0x120,
    ''' 1.0) (0x141567C9C..CC6).</summary>
    Friend Function DebugColor(t As UInteger, psBound As Boolean, d As SseDebugColorInputs) As Vector4?
        If Not UtlGeometryBranch(t) OrElse (t And &H1200UI) = &H1200UI OrElse Not psBound Then Return Nothing
        If (t And &H20000UI) <> 0UI Then
            Dim v As Single = CSng(CInt(d.PassByte1D))
            If d.DebugMode = &HA Then
                v = CSng(CLng(If(d.LookupFound, d.LookupValue, 0UI)))
                v = (v * DebugRamp255) / CSng(CLng(d.AccumulatorCount))
            End If
            Dim a As Single = v - DebugRampMid
            Dim b As Single = (DebugRampMid - v) * DebugRampInv128
            Dim x As Single = a * DebugRampInv127
            Dim c As Single = (DebugRampMid - Math.Abs(a)) * DebugRampInv128
            x = SseD3dx9.MaxPs(SseD3dx9.MinPs(x, 1.0F), 0.0F)
            b = SseD3dx9.MaxPs(SseD3dx9.MinPs(b, 1.0F), 0.0F)
            c = SseD3dx9.MaxPs(SseD3dx9.MinPs(c, 1.0F), 0.0F)
            Return New Vector4(x, b, c, 1.0F)
        End If
        If (t And &H80000UI) <> 0UI Then Return New Vector4(d.AccumulatorColour, 1.0F)
        Return Nothing
    End Function

    ''' <summary>What the z-prepass's AlphaTestRef .x / .w and PropertyColor read: the pass's NiAlphaProperty (0x141555400 of the pass:
    ''' flags +0x30 bit 0 = blend, ref +0x32), the effect data [property +0x68] (EffectData = its byte +0x7C, Nothing when the pointer
    ''' is null), the property's colour pointer +0x88 (x, y, z), alpha +0x30, flags +0x38, +0x108, the fade node [property +0x60]
    ''' +0x130 / +0x14C and the pass byte +0x1E bit 7.</summary>
    Friend Structure SseUtlAlphaInputs
        Public AlphaPropertyPresent As Boolean
        Public AlphaBlend As Boolean
        Public AlphaRef As Byte
        Public EffectData As Byte?
        Public PropertyColourPresent As Boolean
        Public PropertyColour As Vector3
        Public Alpha As Single
        Public Flags As ULong
        Public Prop108 As Single
        Public FadeNode130 As Single
        Public FadeNode14C As Single
        Public PassFadeBit As Boolean
    End Structure

    ''' <summary>The z-prepass block (0x141567E13..F8D) runs with a PS and (alpha property with blend, or technique bit 7 (js), or
    ''' (t AND &H14000) = &H10000) (0x141567E36..E5E).</summary>
    Private Function UtlAlphaBlockRuns(t As UInteger, psBound As Boolean, a As SseUtlAlphaInputs) As Boolean
        If Not psBound Then Return False
        Return (a.AlphaPropertyPresent AndAlso a.AlphaBlend) OrElse (t And &H80UI) <> 0UI OrElse (t And &H14000UI) = &H10000UI
    End Function

    ''' <summary>PropertyColor (PS cb2): in that block with technique bit 29 (0x141567E64..EBE) = (p.x, p.y, p.z) of the property's
    ''' colour pointer +0x88, or (1.0, 1.0) and the 1.0 left in xmm6 (0x14156767A) without it; .w = property +0x30.</summary>
    Friend Function PropertyColor(t As UInteger, psBound As Boolean, a As SseUtlAlphaInputs) As Vector4?
        If Not UtlAlphaBlockRuns(t, psBound, a) OrElse (t And &H20000000UI) = 0UI Then Return Nothing
        If a.PropertyColourPresent Then Return New Vector4(a.PropertyColour, a.Alpha)
        Return New Vector4(1.0F, 1.0F, 1.0F, a.Alpha)
    End Function

    ''' <summary>The z-prepass AlphaTestRef .x / .w (PS cb2, in that block): [rsp+0x30] = [property +0x68] only in the geometry
    ''' branch with technique bit 20 (0x1415678D3..8E1; 0 from 0x1415674D0 otherwise); .x = that pointer ? float(its +0x7C) (1/255)
    ''' (0x141567EC3..EE0, AlphaRefLaw.Scaled) : alpha property ? SseRenderPassLaw.PrepassThrG(blend, ref) (0x141567EE2..F27) : not written; with
    ''' (t AND &H14000) = &H10000 (0x141567F2C..F3C) .w = (flags AND &H4000 or 0x400000000000 ? property +0x108 : fade +0x130 alpha)
    ''' (0x141567F3E..F74), times fade +0x14C with the pass byte +0x1E bit 7 (0x141567F7A..F8D).</summary>
    Friend Function PrepassAlphaTestRef(t As UInteger, psBound As Boolean, a As SseUtlAlphaInputs) As (X As Single?, W As Single?)
        If Not UtlAlphaBlockRuns(t, psBound, a) Then Return (Nothing, Nothing)
        Dim x As Single? = Nothing
        If a.EffectData.HasValue AndAlso UtlGeometryBranch(t) AndAlso (t And &H100000UI) <> 0UI Then
            x = AlphaRefLaw.Scaled(CSng(CInt(a.EffectData.Value)))
        ElseIf a.AlphaPropertyPresent Then
            x = SseRenderPassLaw.PrepassThrG(a.AlphaBlend, a.AlphaRef)
        End If
        Dim w As Single? = Nothing
        If (t And &H14000UI) = &H10000UI Then
            Dim v As Single = If((a.Flags And &H4000UL) <> 0UL OrElse (a.Flags And &H400000000000UL) <> 0UL, a.Prop108, a.FadeNode130 * a.Alpha)
            If a.PassFadeBit Then v = v * a.FadeNode14C
            w = v
        End If
        Return (x, w)
    End Function

    ''' <summary>BaseColor (PS cb1, SM 0x141567010): technique bit 1 and t AND &H2040280 (0x1415670C0..0D4) and t AND &H2040080
    ''' (0x14156711E) and bit 29 (0x141567169) = (material +0x48 m, +0x4C m, +0x50 m, +0x54) with m = material +0x6C
    ''' (0x14156717A..1B6).</summary>
    Friend Function BaseColor(t As UInteger, colour As Vector4, scale As Single) As Vector4?
        If (t And 2UI) = 0UI OrElse (t And &H2040280UI) = 0UI OrElse (t And &H2040080UI) = 0UI OrElse (t And &H20000000UI) = 0UI Then Return Nothing
        Return New Vector4(colour.X * scale, colour.Y * scale, colour.Z * scale, colour.W)
    End Function

    ''' <summary>RefractionPower (PS cb1, SM): technique bit 1 and t AND &H2040280 and bit 9 (0x141567296) .x = material +0x84
    ''' (0x141567301..311).</summary>
    Friend Function RefractionPower(t As UInteger, power As Single) As Vector4?
        If (t And 2UI) = 0UI OrElse (t And &H2040280UI) = 0UI OrElse (t And &H200UI) = 0UI Then Return Nothing
        Return New Vector4(power, 0.0F, 0.0F, 0.0F)
    End Function

    ''' <summary>[0x1420D9658] / [0x1420D965C] (.data -1.0 / 1.0): written by the paraboloid light 0x141588C80 (0x141588CDD..D19).</summary>
    Friend Structure SseParaboloidState
        Public D9658 As Single
        Public D965C As Single
    End Structure

    ''' <summary>ParabolaParam (VS cb0, ST): the paraboloid branch with technique bit 16 (0x141566DA4..DD3) = (1.0 / [0x1420D9658],
    ''' [0x1420D965C]) (0x141566DD5..DFC). .zw not written.</summary>
    Friend Function ParabolaParam(t As UInteger, p As SseParaboloidState) As Vector4?
        If Not UtlParaboloidBranch(t) OrElse (t And &H10000UI) = 0UI Then Return Nothing
        Return New Vector4(1.0F / p.D9658, p.D965C, 0.0F, 0.0F)
    End Function

    ''' <summary>[0x14331C458..60]: .bss, no RIP writer (ripx --writes): (0, 0, 0). The ShadowSceneNode's +0x2E8 point (read with
    ''' [0x1433D3DB0] = 0x16 or 0x11, 0x14154BC83..CEB) is the other source of the offset. Read by SseLightingConstants.PointLights (the point-light
    ''' law's o).</summary>
    Friend ReadOnly ShadowRebaseOrigin As Vector3 = Vector3.Zero

    ''' <summary>TreeParams (VS cb2, technique bit 26, 0x141567CDC..E0D) = (a ? a +0x164 6 : 0, TreeParamsY, TreeFade, a ? a +0x160 :
    ''' 1.0) - the helpers are SseLightingConstants' (one owner).</summary>
    Friend Function UtlTreeParams(t As UInteger, a As SseLightingConstants.SseTreeAnim, band As SseLightingConstants.SseTreeFadeBand) As Vector4?
        If (t And &H4000000UI) = 0UI Then Return Nothing
        Return New Vector4(If(a.Present, a.F164 * SseLightingConstants.WindTimerScale, 0.0F), SseLightingConstants.TreeParamsY(),
                           SseLightingConstants.TreeFade(a, band), If(a.Present, a.F160, 1.0F))
    End Function

    ''' <summary>HighDetailRange (VS cb0, ST): (t AND &H1E00100) = 0x100 gives SseLightingConstants.HighDetailRangeLod (0x141566874..8DB). The exe's other
    ''' writer, technique bit 21 (a mask technique, 0x141566BE3..C0A), left with the mask's laws (shadows v3 F5, <see cref="SeatKindNoFrameReader"/>): a mask
    ''' technique is not drawn, so it is outside this law's domain and gets Nothing.</summary>
    Friend Function UtlHighDetailRange(t As UInteger, lodBounds As Vector4, eye As Vector3) As Vector4?
        If (t And &H1E00100UI) = &H100UI Then Return SseLightingConstants.HighDetailRangeLod(lodBounds, eye)
        Return Nothing
    End Function

    ''' <summary>THE SEAT OF A NAME WHOSE LAW LEFT WITH THE MASK (shadows v3 F5): the screen-space shadow mask of the sun is not drawn since shadows v3 F1 (the
    ''' app's visibility pass replaces it, v3 §3.2, §10.1), so the names only the mask techniques write (and EndSplitDistances' other writer, technique bit 18,
    ''' which no frame drew either) have no reader in the frame; their laws left the library with shadows v3 F5 - the order of the reviewer, veredicto F0 r2
    ''' adenda 11 (veredicto_sombras_f0_r2.md line 1692: «salen en F5 con su re-derivación; no tienen lector en el cuadro») and v3 §11.10 («Salen: ... filas de
    ''' máscara de SseConstantsLawGate, SseRecordLawGates, SseTechniqueLawGate»). ParityGate sse-constants-law [census] accepts the kind only on a utility
    ''' seat that cites <see cref="NoFrameReaderCitation"/>.</summary>
    Friend Const SeatKindNoFrameReader As String = "no-frame-reader"
    ''' <summary>The citation every <see cref="SeatKindNoFrameReader"/> seat carries.</summary>
    Friend Const NoFrameReaderCitation As String = "shadows v3 F5: the mask's law left (veredicto F0 r2 adenda 11, line 1692; v3 §11.10)"

    ''' <summary>The names of the utility blocks and where they live (see SseLightingConstants.Seats).</summary>
    Friend ReadOnly Seats As (Stage As String, Name As String, Kind As String, Seat As String)() = {
        ("utl-ps", "AlphaTestRef", "law", "MaskAlphaTestRef (.y / .z of the mask: the input of beta_max) and PrepassAlphaTestRef (.x / .w)"),
        ("utl-ps", "BaseColor", "law", "BaseColor"),
        ("utl-ps", "DebugColor", "law", "DebugColor"),
        ("utl-ps", "EndSplitDistances", SeatKindNoFrameReader, "the split ends of the mask (bit 21) and of technique bit 18 - " & NoFrameReaderCitation),
        ("utl-ps", "FocusShadowFadeParam", SeatKindNoFrameReader, "the focus shadows of the mask - " & NoFrameReaderCitation),
        ("utl-ps", "FocusShadowMapProj", SeatKindNoFrameReader, "the focus shadows of the mask - " & NoFrameReaderCitation),
        ("utl-ps", "PropertyColor", "law", "PropertyColor"),
        ("utl-ps", "RefractionPower", "law", "RefractionPower"),
        ("utl-ps", "ShadowLightParam", SeatKindNoFrameReader, "the mask techniques - " & NoFrameReaderCitation),
        ("utl-ps", "ShadowMapProj", SeatKindNoFrameReader, "the split matrices of the mask - " & NoFrameReaderCitation),
        ("utl-ps", "ShadowSampleParam", SeatKindNoFrameReader, "the mask filter (bit 21 and the mask without it) - " & NoFrameReaderCitation),
        ("utl-ps", "StartSplitDistances", SeatKindNoFrameReader, "the split starts of the mask - " & NoFrameReaderCitation),
        ("utl-ps", "VPOSOffset", "law", "SseLightingConstants.VposOffset"),
        ("utl-ps", "cb11_AlphaTestRef", "law", "SseLightingConstants.Cb11AlphaTestRef"),
        ("utl-ps", "scb12_44", "law", "SseLightingConstants.Cb12Row44"),
        ("utl-ps", "scb12_invviewproj", "law", "SseLightingConstants.Cb12InvViewProj"),
        ("utl-vs", "EyePos", "law", "UtlEyePos"),
        ("utl-vs", "HighDetailRange", "law", "UtlHighDetailRange"),
        ("utl-vs", "ParabolaParam", "law", "ParabolaParam"),
        ("utl-vs", "ShadowFadeParam", SeatKindNoFrameReader, "the mask techniques - " & NoFrameReaderCitation),
        ("utl-vs", "TexcoordOffset", "law", "SseLightingConstants.TexcoordOffset"),
        ("utl-vs", "TreeParams", "law", "UtlTreeParams"),
        ("utl-vs", "WaterParams", "law", "WaterParams"),
        ("utl-vs", "World", "law", "UtlWorld"),
        ("utl-vs", "scb12_eye", "law", "SseLightingConstants.Cb12Eye"),
        ("utl-vs", "scb12_view", "law", "SseLightingConstants.Cb12View"),
        ("utl-vs", "scb12_viewproj", "law", "SseLightingConstants.Cb12ViewProj")}
End Module

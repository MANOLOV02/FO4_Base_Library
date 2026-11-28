Imports OpenTK.Graphics.OpenGL4
Imports OpenTK.Mathematics

''' <summary>THE CPU SIDE OF SKYRIM SE'S IMAGE-SPACE CHAIN (S4, s4_propuesta.md F3; SkyrimSE.exe 1.7.104): the constants of the tail's
''' passes, one seat per law, each with its citation (as SseSaoConstants is for the SAO). SseImageSpace stays the data of the weather's
''' IMGS; this module turns the engine's Settings and those data into what each pass uploads. Every Setting here is the exe's .data
''' default (the app reads no game INI); the dump of the tables and Settings read: s456\impl\re\f3\f3_tables.txt.</summary>
Friend NotInheritable Class SseImageSpaceLaw

    Private Sub New()
    End Sub

    ' ==== F0.8: the map menu's byte ====

    ''' <summary>[0x14343635E]: its only writers are MapMenu's message handler (slot 4 0x14099C180: 0x14099C451 = 1 when the map opens,
    ''' 0x14099C473 = 0 when it closes); readers 0x1415312F3, 0x14153D631 (the bloom's threshold), 0x14153D8D1 (the tonemap's
    ''' cinematic). The preview has no map menu: 0.</summary>
    Friend Const MapMenuOpenInPreview As Boolean = False

    ' ==== F3.2: the chain's render targets (0x14153B680, s4\out\rt_props.txt) ====

    ''' <summary>bUse64bitsHDRRenderTarget:Display [0x1420D7380] = .data 0.</summary>
    Friend Const Use64BitHdrExeDefault As Boolean = False

    ''' <summary>iShadowMaskQuarter:Display [0x1420D7308] = .data 4: RT 0x12's scale (0x14153BBD4) and the colour pass's t14 filter
    ''' (SamplerLaw.MaskSlot, 0x141548727).</summary>
    Friend Const ShadowMaskQuarterExeDefault As Integer = 4

    ''' <summary>The HDR format (0x14153B6E2..6FF): R16G16B16A16_FLOAT (0xA) with bUse64bitsHDRRenderTarget, else R11G11B10_FLOAT
    ''' (0x1A): RT 1, 2, 0x16, 0x18 and the luminance pyramid.</summary>
    Friend Shared Function HdrFormat(use64Bit As Boolean) As SizedInternalFormat
        Return If(use64Bit, SizedInternalFormat.Rgba16f, SizedInternalFormat.R11fG11fB10f)
    End Function

    ''' <summary>The size and format of render target <paramref name="rt"/> of a W x H frame ([0x1433363C4] / [0x1433363C8]):
    ''' RT 1 kMAIN 0x14153BA73 and RT 2 0x14153BAB2 (W x H, HDR); RT 0xD 0x14153BB82 (W x H R8G8B8A8_UNORM, the refraction normals);
    ''' RT 0x12 0x14153BBD4 ((iShadowMaskQuarter W) &gt;&gt; 2 x (iShadowMaskQuarter H) &gt;&gt; 2, R8G8B8A8_UNORM); RT 0x16 0x14153BB95 and
    ''' RT 0x18 0x14153BBBE ((W &gt;&gt; 2) x (H &gt;&gt; 2), HDR); RT 0x70 0x14153BA89 (W x H R8G8_UNORM, snowAlphaSpec); RT 0x71 0x14153BA9F
    ''' (W x H R11G11B10_FLOAT, ISSnowSSS's copy). The unsigned shifts of the exe (shr).</summary>
    Friend Shared Function TargetSize(rt As Integer, w As Integer, h As Integer) As (W As Integer, H As Integer, Format As SizedInternalFormat)
        Dim hdr = HdrFormat(Use64BitHdrExeDefault)
        Select Case rt
            Case &H1, &H2 : Return (w, h, hdr)
            Case &HD : Return (w, h, SizedInternalFormat.Rgba8)
            Case &H12 : Return (CInt(CUInt(ShadowMaskQuarterExeDefault * w) >> 2), CInt(CUInt(ShadowMaskQuarterExeDefault * h) >> 2), SizedInternalFormat.Rgba8)
            Case &H16, &H18 : Return (CInt(CUInt(w) >> 2), CInt(CUInt(h) >> 2), hdr)
            Case &H70 : Return (w, h, SizedInternalFormat.Rg8)
            Case &H71 : Return (w, h, SizedInternalFormat.R11fG11fB10f)
            Case Else : Throw New ArgumentOutOfRangeException(NameOf(rt), $"render target 0x{rt:X} is not one of the chain's")
        End Select
    End Function

    ' ==== F3.3: HDRDownSample4 and the luminance pyramid (0x14153D217..4FB) ====

    ''' <summary>The four taps of HDRDownSample4 and RGB2Lum: .data 0x1420D7410 (4 vec4, static; its referencers 0x14153CB93 /
    ''' 0x14153CCA0 in the HDR's Setup), the exact bits.</summary>
    Friend Shared ReadOnly BlurOffsets4Bits As UInteger(,) = {
        {&HBF800000UI, &HBF800000UI, &H3E800000UI, 0UI}, {&H3F800000UI, &HBF800000UI, &H3E800000UI, 0UI},
        {&H3F800000UI, &H3F800000UI, &H3E800000UI, 0UI}, {&HBF800000UI, &H3F800000UI, &H3E800000UI, 0UI}}

    ''' <summary>The sixteen taps of 16Lum and 16LightAdapt: .data 0x1420D7450 (16 vec4, static; referencers 0x14153CDAC / 0x14153CEB2):
    ''' x in {-1.5, -0.5, 0.5, 1.5} fastest, then y, weight 0.0625, the exact bits.</summary>
    Friend Shared ReadOnly BlurOffsets16Bits As UInteger(,) = {
        {&HBFC00000UI, &HBFC00000UI, &H3D800000UI, 0UI}, {&HBF000000UI, &HBFC00000UI, &H3D800000UI, 0UI},
        {&H3F000000UI, &HBFC00000UI, &H3D800000UI, 0UI}, {&H3FC00000UI, &HBFC00000UI, &H3D800000UI, 0UI},
        {&HBFC00000UI, &HBF000000UI, &H3D800000UI, 0UI}, {&HBF000000UI, &HBF000000UI, &H3D800000UI, 0UI},
        {&H3F000000UI, &HBF000000UI, &H3D800000UI, 0UI}, {&H3FC00000UI, &HBF000000UI, &H3D800000UI, 0UI},
        {&HBFC00000UI, &H3F000000UI, &H3D800000UI, 0UI}, {&HBF000000UI, &H3F000000UI, &H3D800000UI, 0UI},
        {&H3F000000UI, &H3F000000UI, &H3D800000UI, 0UI}, {&H3FC00000UI, &H3F000000UI, &H3D800000UI, 0UI},
        {&HBFC00000UI, &H3FC00000UI, &H3D800000UI, 0UI}, {&HBF000000UI, &H3FC00000UI, &H3D800000UI, 0UI},
        {&H3F000000UI, &H3FC00000UI, &H3D800000UI, 0UI}, {&H3FC00000UI, &H3FC00000UI, &H3D800000UI, 0UI}}

    ''' <summary>A table of vec4 bits as the vectors the pass uploads.</summary>
    Friend Shared Function Vectors(bits As UInteger(,)) As Vector4()
        Dim n = bits.GetLength(0)
        Dim r(n - 1) As Vector4
        For i = 0 To n - 1
            r(i) = New Vector4(BitConverter.UInt32BitsToSingle(bits(i, 0)), BitConverter.UInt32BitsToSingle(bits(i, 1)),
                               BitConverter.UInt32BitsToSingle(bits(i, 2)), BitConverter.UInt32BitsToSingle(bits(i, 3)))
        Next
        Return r
    End Function

    ''' <summary>HDRDownSample4's constants (0x14153D26C..2EB): Flags (cb2[0]) = (1.0 [0x141B5BE28], 0, 0, 0); BlurScale (cb2[6]) =
    ''' (1 / W, 1 / H, 0, 0) of its input (the effect's source, 0x141555030 before the call); BlurOffsets = BlurOffsets4Bits.</summary>
    Friend Shared Function DownSample4Constants(srcW As Integer, srcH As Integer) As (Flags As Vector4, BlurScale As Vector4, Offsets As Vector4())
        Return (New Vector4(1.0F, 0.0F, 0.0F, 0.0F), New Vector4(1.0F / CSng(srcW), 1.0F / CSng(srcH), 0.0F, 0.0F), Vectors(BlurOffsets4Bits))
    End Function

    ''' <summary>One level of the luminance pyramid (0x14153D3F6..4C4): Flags (cb2[0]) = 0; BlurScale (cb2[6]) = (1 / W, 1 / H, 0, 0) of
    ''' its input's ACTUAL size (0x141555030 on the input handle, 0x14153D455); BlurOffsets: the first level (RGB2Lum, input FILT 1)
    ''' BlurOffsets4Bits, the next (16Lum, input FILT 0) BlurOffsets16Bits (the Setup's tables).</summary>
    Friend Shared Function PyramidLevelConstants(first As Boolean, inW As Integer, inH As Integer) As (Flags As Vector4, BlurScale As Vector4, Offsets As Vector4())
        Return (Vector4.Zero, New Vector4(1.0F / CSng(inW), 1.0F / CSng(inH), 0.0F, 0.0F), Vectors(If(first, BlurOffsets4Bits, BlurOffsets16Bits)))
    End Function

    ''' <summary>bUseMultipleLuminanceReferences:Display [0x1420D7DB0] = .data 1.</summary>
    Friend Const MultipleLuminanceReferencesExeDefault As Boolean = True

    ''' <summary>[0x14343635D]: no writer in the exe (s4 veredicto_verif point 1): 0.</summary>
    Friend Const LuminanceReferenceByte As Byte = 0

    ''' <summary>The pyramid's smallest side ebx (0x14153D321..33D): bUseMultipleLuminanceReferences AND [0x14343635D] = 0 gives 2,
    ''' otherwise 1. The app calls it with <paramref name="multipleReferences"/> = False: user decision D-S4-1 "Una medida"
    ''' (s4_decisiones_usuario.md), the engine's own path with the Setting at 0 - one 1 x 1 mean.</summary>
    Friend Shared Function PyramidMinimum(multipleReferences As Boolean) As Integer
#If DEBUG Then
        ' ParityGate sse-post-law [pyramid]: the Setting's .data path (2) whatever the caller asks.
        If Fo4GBufferConstants.GateMutantOn("sse-pyramid-ebx2") Then multipleReferences = MultipleLuminanceReferencesExeDefault
#End If
        Return If(multipleReferences AndAlso LuminanceReferenceByte = 0, 2, 1)
    End Function

    ''' <summary>Ceil(n / 4) as the exe takes it: the creation loop's unsigned shr 2 + 1 when n AND 3 (0x14153C1DC..207) and the render
    ''' loop's signed cdq / and 3 / sar 2 / inc (0x14153D35D..36F): the same for the positive sides of a frame.</summary>
    Private Shared Function CeilQuarter(n As Integer) As Integer
        Return (n >> 2) + If((n And 3) <> 0, 1, 0)
    End Function

    ''' <summary>The pyramid's targets as the chain's Setup creates them (loop 0x14153C1B3..2AB, then 0x14153C2B0..318): from W x H,
    ''' each next level max(ceil(side / 4), 2), RT 0x1A first, while either side &gt; 2; the level of 2 x 2 has its twin id + 2; after
    ''' the loop the 1 x 1 target and its twin id + 2. Returns (id, W, H) in creation order, the twins included.</summary>
    Friend Shared Function PyramidTargets(w As Integer, h As Integer) As List(Of (Id As Integer, W As Integer, H As Integer))
        Dim r As New List(Of (Id As Integer, W As Integer, H As Integer))
        Dim lw = w, lh = h, id = &H1A
        While lw > 2 OrElse lh > 2
            lw = Math.Max(CeilQuarter(lw), 2) : lh = Math.Max(CeilQuarter(lh), 2)
            r.Add((id, lw, lh))
            If lw = 2 AndAlso lh = 2 Then r.Add((id + 2, 2, 2))
            id += 1
        End While
        r.Add((id, 1, 1)) : r.Add((id + 2, 1, 1))
        Return r
    End Function

    ''' <summary>The pyramid's passes (0x14153D33D..4FB): from RT 0x1A's actual size, while W &gt; ebx or H &gt; ebx, W, H = max(ceil(side
    ''' / 4), ebx); the destination is RT 0x1B + k, and on the last level (W = H = ebx) the parity [0x143436360] flips and the
    ''' destination is that id + 2 x parity (0x14153D3B1..3C2). Returns, per pass, its destination id, the computed size, whether it is
    ''' the first (RGB2Lum) and whether it is the last. <paramref name="parity"/> = the value of [0x143436360] after the flip.</summary>
    Friend Shared Function PyramidLevels(rt1AW As Integer, rt1AH As Integer, minimum As Integer, parity As Integer) As List(Of (Id As Integer, W As Integer, H As Integer, First As Boolean, Last As Boolean))
        Dim r As New List(Of (Id As Integer, W As Integer, H As Integer, First As Boolean, Last As Boolean))
        Dim lw = rt1AW, lh = rt1AH, id = &H1B, first = True
        While lw > minimum OrElse lh > minimum
            lw = Math.Max(CeilQuarter(lw), minimum) : lh = Math.Max(CeilQuarter(lh), minimum)
            Dim last = lw = minimum AndAlso lh = minimum
            r.Add((If(last, id + 2 * parity, id), lw, lh, first, last))
            id += 1 : first = False
        End While
        Return r
    End Function

    ' ==== F3.4: the bloom (0x14153D602..6FF; the Blur effect's Setup 0x141583400 and UpdateParams 0x1415836D0) ====

    ''' <summary>fGlobalBloomThresholdBoost:Display [0x1420D7D08] = .data 0.0; fGlobalMapBloomThresholdBoost:Display [0x1420D7D20] = 0.25.</summary>
    Friend Const GlobalBloomThresholdBoost As Single = 0.0F
    Friend Const GlobalMapBloomThresholdBoost As Single = 0.25F

    ''' <summary>[0x1420D694C] = 0x3F555555 (.data; writers only the console 0x14037AC8F and the photo mode 0x14116ACFB / 0x14116AFB6,
    ''' which restores it): the g of the bloom's BlurScale (0x141583CBD) and of the composite's FogNear / FogFar .w (0x14154300A..06C). Its
    ''' one seat is PreviewModel.RenderableMesh.SseInvFrameBufferRangeWorld (Render.vb).</summary>
    Friend Shared ReadOnly Property InvFrameBufferRange As Single
        Get
            Return PreviewModel.RenderableMesh.SseInvFrameBufferRangeWorld
        End Get
    End Property

    ''' <summary>The bloom's radius index r = clamp(cvttss2si(BloomBlurRadius ISM+0xCC) - 1, 0, 6) (0x14153D617..62D: dec, cmovg 6,
    ''' cmovs 0); the effect drawn is ISM id 0x17 + r (0x14153D682) whose radius [eff+0x90] = r + 1.</summary>
    Friend Shared Function BloomRadiusIndex(bloomBlurRadius As Single) As Integer
        Dim v As Integer
        If Single.IsNaN(bloomBlurRadius) OrElse bloomBlurRadius >= 2147483648.0F OrElse bloomBlurRadius < -2147483648.0F Then
            v = Integer.MinValue                                ' cvttss2si's integer indefinite (0x80000000)
        Else
            v = CInt(Math.Truncate(bloomBlurRadius))
        End If
        v = If(v = Integer.MinValue, Integer.MaxValue, v - 1)   ' dec wraps 0x80000000 to 0x7FFFFFFF
#If DEBUG Then
        ' ParityGate sse-post-law [bloom-radius]: the radius taken without the - 1.
        If Fo4GBufferConstants.GateMutantOn("sse-bloom-radius-no-minus1") Then v += 1
#End If
        If v > 6 Then v = 6
        If v < 0 Then v = 0
        Return v
    End Function

    ''' <summary>The ISM shader ids of the bloom's two passes (Setup 0x141583400, 0x141583452..482): pass 0 = ([eff+0x90] - 1) + 0x4F
    ''' (BrightPassBlur, the effect is a bright pass) = r + 0x4F; pass 1 = r + 0x41 (Blur, HDR). The records come from the ISM ids
    ''' (SseImageSpaceSource.Programs).</summary>
    Friend Shared Function BloomShaders(r As Integer) As (BrightPass As Integer, Blur As Integer)
        Dim bright = r + &H4F, blur = r + &H41
#If DEBUG Then
        ' ParityGate sse-post-law [bloom-shaders]: one id off.
        If Fo4GBufferConstants.GateMutantOn("sse-bloom-shader-off-by-one") Then bright += 1 : blur += 1
#End If
        Return (bright, blur)
    End Function

    ''' <summary>The bloom's weight table: .data 0x1420D7558 + k 0xF0, rows k = 1..7 of 15 taps (the tap t weight at +16 t; static, its
    ''' only referencer 0x141583784), the exact bits (s4\diseno\out\s4d_bloom_rows.txt; s4 veredicto_verif point 2). Row 7 is FO4's but
    ''' for taps 3 / 11 (SSE 0x3D7AE64A, FO4 0x3D7AE64B): each game its own table.</summary>
    Friend Shared ReadOnly SseBloomWeightBits As UInteger(,) = {
        {0UI, 0UI, 0UI, 0UI, 0UI, 0UI, &H3DDA2032UI, &H3F4977E6UI, &H3DDA2032UI, 0UI, 0UI, 0UI, 0UI, 0UI, 0UI},
        {0UI, 0UI, 0UI, 0UI, 0UI, &H3D5F2F68UI, &H3E7A0FF4UI, &H3ECE2433UI, &H3E7A0FF4UI, &H3D5F2F68UI, 0UI, 0UI, 0UI, 0UI, 0UI},
        {0UI, 0UI, 0UI, 0UI, &H3D160C3EUI, &H3DE3E720UI, &H3E5DF275UI, &H3E8A96DAUI, &H3E5DF275UI, &H3DE3E720UI, &H3D160C3EUI, 0UI, 0UI, 0UI, 0UI},
        {0UI, 0UI, 0UI, &H3CE25956UI, &H3D87BEEEUI, &H3DFD9B6BUI, &H3E387F7DUI, &H3E511048UI, &H3E387F7DUI, &H3DFD9B6BUI, &H3D87BEEEUI, &H3CE25956UI, 0UI, 0UI, 0UI},
        {0UI, 0UI, &H3CB5C8DBUI, &H3D3ABB7CUI, &H3DA37425UI, &H3DF3D829UI, &H3E1AFE51UI, &H3E27E706UI, &H3E1AFE51UI, &H3DF3D829UI, &H3DA37425UI, &H3D3ABB7CUI, &H3CB5C8DBUI, 0UI, 0UI},
        {0UI, &H3C97E98CUI, &H3D0BF29AUI, &H3D66BC17UI, &H3DAA34D5UI, &H3DE0B47AUI, &H3E04BA92UI, &H3E0C4FB5UI, &H3E04BA92UI, &H3DE0B47AUI, &H3DAA34D5UI, &H3D66BC17UI, &H3D0BF29AUI, &H3C97E98CUI, 0UI},
        {&H3C827C32UI, &H3CDDD244UI, &H3D2DC3F7UI, &H3D7AE64AUI, &H3DA6F002UI, &H3DCCBB66UI, &H3DE7668BUI, &H3DF10A7FUI, &H3DE7668BUI, &H3DCCBB66UI, &H3DA6F002UI, &H3D7AE64AUI, &H3D2DC3F7UI, &H3CDDD244UI, &H3C827C32UI}}

    ''' <summary>Row k (1..7) of the weight table, tap t.</summary>
    Private Shared Function BloomRowWeight(k As Integer, t As Integer) As Single
#If DEBUG Then
        ' ParityGate sse-post-law [bloom-weights]: FO4's row 7 (taps 3 / 11 = 0x3D7AE64B, Fo4ImageSpaceChain.BloomWeightBits).
        If k = 7 AndAlso (t = 3 OrElse t = 11) AndAlso Fo4GBufferConstants.GateMutantOn("sse-bloom-row7-fo4") Then Return BitConverter.UInt32BitsToSingle(&H3D7AE64BUI)
#End If
        Return BitConverter.UInt32BitsToSingle(SseBloomWeightBits(k - 1, t))
    End Function

    ''' <summary>The 15 weights the bloom's UpdateParams builds (0x141583717..784, loop 0x141583A10..C60) for the effect of radius
    ''' <paramref name="radius"/> = [eff+0x90] = r + 1: rr = min(radius, 7), lo = max(radius - 1, 1), f = 1.0 - (float(radius) -
    ''' [0x143698F10]) (1.0 when that gives 0, 0x14158377C..781), and w_t = (row(rr)_t - row(lo)_t) f + row(lo)_t in Single (subss,
    ''' mulss, addss 0x141583A59..A7D). <paramref name="currentRadius"/> = [0x143698F10] = float(r + 1) written by the HDR's Render
    ''' before the effect draws (0x14153D670..67A): f = 1 in the frame, and still the engine's float result (not row(rr) by fiat).</summary>
    Friend Shared Function BloomWeights(radius As Integer, currentRadius As Single) As Single()
        Dim rr = Math.Min(radius, 7)
        Dim lo = Math.Max(radius - 1, 1)
        Dim f As Single = 1.0F - (CSng(radius) - currentRadius)
        If f = 0.0F OrElse Single.IsNaN(f) Then f = 1.0F       ' ucomiss / jne: equal or unordered
        Dim w(14) As Single
        For t = 0 To 14
            Dim a As Single = BloomRowWeight(lo, t)
            Dim d As Single = BloomRowWeight(rr, t) - a
            Dim m As Single = d * f
            w(t) = m + a
        Next
        Return w
    End Function

    ''' <summary>The bloom's offset tables (0x141583A10..C60) over the size of the effect's slot 2 (RT 0x16, 0x141555030): tap t of 0..14
    ''' horizontal (0x143698F20) = ((float(t) - 7.0) (1 / W), 0, w_t, 0), vertical (0x143699010) = (0, (float(t) - 7.0) (1 / H), w_t, 0)
    ''' (the .w never written: .bss 0). A pass uploads 2 rr + 1 taps from tap 7 - rr (0x141583D32..D57, 0x141583DA2..DB9; rr = min(radius,
    ''' 7)): the vertical table to pass 0 (BrightPassBlur, BlurOffsets cb index 2), the horizontal to pass 1 (Blur, index 1).</summary>
    Friend Shared Function BloomTaps(radius As Integer, weights As Single(), w As Integer, h As Integer, vertical As Boolean) As Vector4()
        Dim invW As Single = 1.0F / CSng(w), invH As Single = 1.0F / CSng(h)
        Dim rr = Math.Min(radius, 7)
        Dim r(2 * rr) As Vector4
        For i = 0 To 2 * rr
            Dim t = 7 - rr + i
            Dim d As Single = CSng(t) - 7.0F
            r(i) = If(vertical, New Vector4(0.0F, d * invH, weights(t), 0.0F), New Vector4(d * invW, 0.0F, weights(t), 0.0F))
        Next
        Return r
    End Function

    ''' <summary>BlurBrightPass (pass 0, cb index 0; 0x141583C86..CA7) = ([0x1420D9544], [0x1420D9548], 0, 0): the HDR's Render writes
    ''' [0x1420D9544] = BloomThreshold ISM+0xD0 + (map byte ? fGlobalMapBloomThresholdBoost : fGlobalBloomThresholdBoost)
    ''' (0x14153D631..658) and [0x1420D9548] = BloomScale ISM+0xD4 (0x14153D660..668).</summary>
    Friend Shared Function BlurBrightPass(bloomThreshold As Single, bloomScale As Single, mapMenuOpen As Boolean) As Vector4
        Dim boost = If(mapMenuOpen, GlobalMapBloomThresholdBoost, GlobalBloomThresholdBoost)
        Dim threshold As Single = bloomThreshold + boost
        Return New Vector4(threshold, bloomScale, 0.0F, 0.0F)
    End Function

    ''' <summary>BlurScale of both bloom passes (pass 0 cb index 1, pass 1 index 0; 0x141583CAC..CE3, 0x141583D6C..D9D) = ([eff+0x88] ? 0
    ''' : 1, 0, g, 1.0 / g), g = [0x1420D694C]. The HDR's Render sets [eff+0x88] = 0 while the effect draws (0x14153D6E9) and restores it
    ''' after (0x14153D6FF): x = 1 in the frame.</summary>
    Friend Shared Function BlurScale(eff88 As Boolean, g As Single) As Vector4
        Return New Vector4(If(eff88, 0.0F, 1.0F), 0.0F, g, 1.0F / g)
    End Function

    ' ==== F3.5: the tonemap (UpdateParams 0x14153D860; records 15846 / 15848) ====

    ''' <summary>bUseFilmicCurve:Display [0x1420D7DC8] = .data 0.</summary>
    Friend Const UseFilmicExeDefault As Boolean = False
    ''' <summary>fFilmicWhiteScale:Display [0x1420D7DF8] = 1.4; fReinhardWhiteScale:Display [0x1420D7DE0] = 1.1.</summary>
    Friend Const FilmicWhiteScale As Single = 1.4F
    Friend Const ReinhardWhiteScale As Single = 1.1F
    ''' <summary>fGlobalSaturationBoost:Display [0x1420D7CF0] = 0.0; fGlobalContrastBoost:Display [0x1420D7CD8] = 0.0;
    ''' fGlobalBrightnessBoost:Display [0x1420D7630] = 0.0; fGlobalMapContrastBoost:Display [0x1420D7D38] = -0.3 (0xBE99999A);
    ''' fGlobalMapBrightnessBoost:Display [0x1420D7D50] = 0.25.</summary>
    Friend Const GlobalSaturationBoost As Single = 0.0F
    Friend Const GlobalContrastBoost As Single = 0.0F
    Friend Const GlobalBrightnessBoost As Single = 0.0F
    Friend Const GlobalMapContrastBoost As Single = -0.3F
    Friend Const GlobalMapBrightnessBoost As Single = 0.25F

    ''' <summary>The filmic Y (0x14153DA10..A57): v = max(fFilmicWhiteScale White - 0.004 [0x141B5BDCC], 0); powf(v (6.2 v + 0.5) /
    ''' (v (6.2 v + 1.7) + 0.06), -2.2) (6.2 [0x141B44420], 1.7 [0x141814564], 0.5 [0x141B5BE14], 0.06 [0x141B44418], -2.2 [0x141B44424];
    ''' the CRT powf 0x1415A98CA, emulated as the float of the double pow, as SseSaoConstants.RawAOConstants).</summary>
    Friend Shared Function FilmicY(white As Single) As Single
        Dim v As Single = FilmicWhiteScale * white - 0.004F
        v = If(v > 0.0F, v, 0.0F)                             ' maxss xmm6, xmm9: the first unless it is not greater
        Dim a As Single = v * 6.2F
        Dim b As Single = a + 1.7F
        a = a + 0.5F
        b = b * v
        a = a * v
        b = b + 0.06F
        Dim q As Single = a / b
        Return CSng(Math.Pow(q, BitConverter.UInt32BitsToSingle(&HC00CCCCDUI)))   ' the exponent [0x141B44424] (0x14153DA4F)
    End Function

    ''' <summary>The Reinhard Y (0x14153DA61..69): 1.0 / (fReinhardWhiteScale White)^2.</summary>
    Friend Shared Function ReinhardY(white As Single) As Single
        Dim w As Single = ReinhardWhiteScale * white
        w = w * w
        Return 1.0F / w
    End Function

    ''' <summary>Param (cb2[2], SetVector index 1, 0x14153DA6D..A99) = (ReceiveBloomThreshold ISM+0xD8, filmic ? FilmicY : ReinhardY,
    ''' float(bUseFilmicCurve), 0).</summary>
    Friend Shared Function TonemapParam(receiveBloomThreshold As Single, white As Single, filmic As Boolean) As Vector4
        Dim y = If(filmic, FilmicY(white), ReinhardY(white))
#If DEBUG Then
        ' ParityGate sse-post-law [tone-filmic]: the filmic branch with the .data byte at 0.
        If Fo4GBufferConstants.GateMutantOn("sse-tone-filmic-on") Then y = FilmicY(white)
#End If
        Return New Vector4(receiveBloomThreshold, y, If(filmic, 1.0F, 0.0F), 0.0F)
    End Function

    ''' <summary>Cinematic (cb2[3], index 2, 0x14153D8D1..935 / 0x14153DABB) = (fGlobalSaturationBoost + Saturation ISM+0xEC, 0, Contrast
    ''' ISM+0xF4 + (map byte ? fGlobalMapContrastBoost : fGlobalContrastBoost), Brightness ISM+0xF0 + (map byte ? fGlobalMapBrightnessBoost
    ''' : fGlobalBrightnessBoost)).</summary>
    Friend Shared Function Cinematic(saturation As Single, contrast As Single, brightness As Single, mapMenuOpen As Boolean) As Vector4
        Dim s As Single = GlobalSaturationBoost + saturation
        Dim c As Single = contrast + If(mapMenuOpen, GlobalMapContrastBoost, GlobalContrastBoost)
        Dim b As Single = brightness + If(mapMenuOpen, GlobalMapBrightnessBoost, GlobalBrightnessBoost)
        Return New Vector4(s, 0.0F, c, b)
    End Function

    ''' <summary>Tint (cb2[4], index 3, 0x14153DAC0..AE6) = (ISM+0xFC, +0x100, +0x104, +0xF8): the ISM's copy of the IMGS premultiplies
    ''' the rgb by the amount (0x141536FA6..FDC; the raw amount kept at +0x160).</summary>
    Friend Shared Function Tint(rgb As Vector3, amount As Single) As Vector4
        Return New Vector4(rgb.X * amount, rgb.Y * amount, rgb.Z * amount, amount)
    End Function

    ''' <summary>Fade (cb2[5], index 4, only 15848; 0x14153D9A5..9D5) = (ISM+0x11C, +0x120, +0x124, +0x118); <paramref name="fade"/> =
    ''' (ISM+0x118, +0x11C, +0x120, +0x124) as SseImageSpace.Fade keeps them.</summary>
    Friend Shared Function FadeConstant(fade As Vector4) As Vector4
        Return New Vector4(fade.Y, fade.Z, fade.W, fade.X)
    End Function

    ''' <summary>The tonemap's record (0x14153D705..7BD): ISM+0x118 (Fade.w) &gt; 0 picks slot 3 (CinematicFade, PS 15848), otherwise
    ''' slot 2 (PS 15846). <paramref name="fadeW"/> = ISM+0x118. The records by name (SseImageSpaceChain's constants: S4 F4.2, ParityGate
    ''' program-catalog-domain reads the post's requests by the names they take).</summary>
    Friend Shared Function TonemapRecord(fadeW As Single) As UInteger
        Return If(fadeW > 0.0F, SseImageSpaceChain.RecTonemapFade, SseImageSpaceChain.RecTonemap)
    End Function

    ' ==== F3.6: 16LightAdapt (0x14153DAEB..DBE3) - a law with no caller in the preview (steady state, D-10 of FO4) ====

    ''' <summary>fGlobalEyeAdaptSpeedScale:Display [0x1420D7D80] = 2.0; fGlobalEyeAdaptStrengthScale:Display [0x1420D7D98] = 0.4;
    ''' fConstHDRAdaptTimerForMenu:Display [0x1420D7D68] = 0.3.</summary>
    Friend Const GlobalEyeAdaptSpeedScale As Single = 2.0F
    Friend Shared ReadOnly GlobalEyeAdaptStrengthScale As Single = BitConverter.UInt32BitsToSingle(&H3ECCCCCDUI)
    Friend Shared ReadOnly ConstHdrAdaptTimerForMenu As Single = BitConverter.UInt32BitsToSingle(&H3E99999AUI)

    ''' <summary>16LightAdapt's Param (cb2[2], index 2): t = 30 [0x141B5BE98] x (menu timer: [[0x14219E5C0]+0x160] &gt; 0 ?
    ''' fConstHDRAdaptTimerForMenu : [0x1420D68D4] the frame time); z = 1 - powf(max(1 - (2.0 Speed) 0.01 [0x141B5BDD0], 0), t);
    ''' w = 1 - powf(max(1 - (0.01 / (0.4 Strength)) (2.0 Speed), 0), t) (0x14153DB2D..BC3, in that operation order; powf as FilmicY).</summary>
    Friend Shared Function LightAdaptParam(speed As Single, strength As Single, frameTime As Single, menuTimer As Boolean) As Vector4
        Dim t As Single = If(menuTimer, ConstHdrAdaptTimerForMenu, frameTime)
        t = t * 30.0F
        Dim strengthScaled As Single = GlobalEyeAdaptStrengthScale * strength
        Dim speedScaled As Single = GlobalEyeAdaptSpeedScale * speed
        Dim k As Single = 0.01F / strengthScaled
        k = k * speedScaled
        Dim bw As Single = 1.0F - k
        bw = If(bw > 0.0F, bw, 0.0F)                          ' maxss xmm6, xmm9
        Dim w As Single = 1.0F - CSng(Math.Pow(bw, t))
        Dim kz As Single = speedScaled * 0.01F
        Dim bz As Single = 1.0F - kz
        bz = If(bz > 0.0F, bz, 0.0F)                          ' maxss xmm0, xmm9
        Dim z As Single = 1.0F - CSng(Math.Pow(bz, t))
        Return New Vector4(0.0F, 0.0F, z, w)
    End Function

    ' ==== F3.7: ISSnowSSS (F0.1: object ISM+0x1E8, ctor 0x141544A80, render 0x141544AB0) ====

    ''' <summary>iSnowSSSCurrentColor:Display [0x1420D8BF8] = .data 2.</summary>
    Friend Const SnowSssCurrentColorExeDefault As Integer = 2
    ''' <summary>fSnowSSSColorR/G/B:Display [0x1420D8B68] / [0x1420D8B80] / [0x1420D8B98] = 0, 0, 0.08 (0x3DA3D70A).</summary>
    Friend Shared ReadOnly SnowSssSettingColor As New Vector3(0.0F, 0.0F, BitConverter.UInt32BitsToSingle(&H3DA3D70AUI))
    ''' <summary>The two colours the ctor leaves in the object (+0xC..+0x14 and +0x18..+0x20 = 0, 0x141544A80); no other writer.</summary>
    Friend Shared ReadOnly SnowSssCtorColor As Vector3 = Vector3.Zero
    ''' <summary>fSnowSSSDarkColorIntensity [0x1420D8BE0] = 0.1 (0x3DCCCCCD); fSnowSSSStrength:Display [0x1420D8BB0] = 50;
    ''' fSnowSSSDepthDiff:Display [0x1420D8BC8] = 0.5.</summary>
    Friend Shared ReadOnly SnowSssDarkColorIntensity As Single = BitConverter.UInt32BitsToSingle(&H3DCCCCCDUI)
    Friend Const SnowSssStrength As Single = 50.0F
    Friend Const SnowSssDepthDiff As Single = 0.5F

    ''' <summary>g_SSSDarkColor (cb2[0], 0x141544BD6..C8E) = (colour, fSnowSSSDarkColorIntensity): iSnowSSSCurrentColor 0 = the object's
    ''' +0xC..+0x14, 1 = +0x18..+0x20, 2 = the sun NiLight's diffuse [[[0x1420D68B0]+0x200]+0x48]+0x11C..+0x124 (F0.6: the BSLight at +0x200
    ''' of the world's ShadowSceneNode; the preview's sun = the rig's main light, D-S4-4), 3 = fSnowSSSColorR/G/B; any other value 0
    ''' (the xorps of 0x141544BDC..BE2 and jne 0x141544C70).</summary>
    Friend Shared Function SnowSssDarkColor(colorType As Integer, sun As Vector3, ctor0 As Vector3, ctor1 As Vector3, setting As Vector3) As Vector4
#If DEBUG Then
        ' ParityGate sse-post-law [snow-sss]: the colour type 0 instead of the .data one.
        If Fo4GBufferConstants.GateMutantOn("sse-sss-color-0") Then colorType = 0
#End If
        Dim c As Vector3
        Select Case colorType
            Case 0 : c = ctor0
            Case 1 : c = ctor1
            Case 2 : c = sun
            Case 3 : c = setting
            Case Else : c = Vector3.Zero
        End Select
        Return New Vector4(c, SnowSssDarkColorIntensity)
    End Function

    ''' <summary>g_SSSParameters (cb2[1], 0x141544C70..CC6) = (fSnowSSSStrength, fSnowSSSDepthDiff, 0, 0): lanes 2 and 3 from the qword
    ''' [rsp+0x38] = 0 (0x141544CA2).</summary>
    Friend Shared Function SnowSssParameters() As Vector4
        Return New Vector4(SnowSssStrength, SnowSssDepthDiff, 0.0F, 0.0F)
    End Function

    ''' <summary>The ISSnowSSS object's +8 (ISM+0x1E8): 1 from its ctor (0x141544A80, the byte at 0x141544A9B); the render returns its
    ''' source unchanged when it is 0 (0x141544ABF..ADF).</summary>
    Friend Const SnowSssObjectActive As Boolean = True

    ''' <summary>What the world render (0x141539F10) draws into RT 0x71 between the SAO block and the composite (0x14153A107..19B):
    ''' with bEnableImprovedSnow [0x1420D6CE8] (0x14153A110, SseRenderPassLaw.ImprovedSnowExeDefault) and the object's +8
    ''' (0x14153A119..124) set, ISSnowSSS 0x141544AB0(obj, src = 1, dst = 0x71) (0x14153A126..12D); otherwise the ISCopySubRegionCS
    ''' object [ISM+0x198] copies RT 1 to RT 0x71 (0x141540EF0 / 0x141540F70 / 0x141540DB0, 0x14153A14E..196).</summary>
    Friend Shared Function SnowSssDraws(improvedSnow As Boolean, active As Boolean) As Boolean
        Return improvedSnow AndAlso active
    End Function

    ''' <summary>The engine's (ADDR, FILT) of ISSnowSSS's three inputs (F0.1 / F0.5): t0 the depth (slot 0 = [0x143333310], the SRV of
    ''' RT 0x32, the mip 0 of CameraZ) keeps the state the SAO block left after its RawAO draw, ADDR 0 FILT 3 (0x141542738..759; the
    ''' render does not touch slot 0); t1 the source and t2 RT 0x70 ADDR 0 FILT 1 (0x141544B68..BD0).</summary>
    Friend Shared ReadOnly SnowSssInputPairs As (Addr As Integer, Filt As Integer)() = {(0, 3), (0, 1), (0, 1)}

    ''' <summary>The engine's (ADDR, FILT) of the composite's seven inputs t0..t6: the block's second call (0x14153A1CA, [0x14343639C] = 1,
    ''' set at 0x14153A19B) takes the branch that puts slot 0 at ADDR 0 FILT 0 (0x141542B20, 0x141542B37); slots 0..5 ADDR 0 FILT 0, slot 6
    ''' FILT 1 (0x141542C43..C59).</summary>
    Friend Shared ReadOnly CompositeInputPairs As (Addr As Integer, Filt As Integer)() = {(0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 1)}

    ' ==== F3.8: the composite (0x141542C5F..30D0; s4_re 5) ====

    ''' <summary>bSAOEnable:Display [0x1420D87A8] = .data 1 (copied to SAO+0x50 by 0x141541E20); bSAOApplyFog:Display [0x1420D8868] = 1.</summary>
    Friend Const SaoEnableExeDefault As Boolean = True
    Friend Const SaoApplyFogExeDefault As Boolean = True

    ''' <summary>The composite's program (0x141542C5F..D04, 0x1415430DE..211): dl = a fog object (0x1414EC040([0x1420D6970])) AND
    ''' bSAOApplyFog. bSAOEnable and dl: 16004 (ISSAOCompositeSAOFog); bSAOEnable alone: 16000 (CompositeSAO); dl alone: 16002
    ''' (CompositeFog); neither: ISCopy (ISM id 0x22, 0x1414EE060(ISM, 0x22, 0x71, 1)) - Record 0 then.</summary>
    Friend Shared Function CompositeVariant(saoEnable As Boolean, fog As Boolean) As (Record As UInteger, IsmCopyId As Integer)
        If saoEnable AndAlso fog Then Return (16004UI, 0)
        If saoEnable Then Return (16000UI, 0)
        If fog Then Return (16002UI, 0)
        Return (0UI, &H22)
    End Function

    ''' <summary>cb2[0] FogParam (0x141543070..0CC): fog far +0x54 = near +0x50 (ucomiss / jne: equal or unordered) loads the constant
    ''' [0x141B44EA0] = (5e6, 0.1, 1.0, 0.0) (SseFogLaw.FogParamOff); else r = 1.0 / (far - near) and (r near, r, +0x84, +0x88).</summary>
    Friend Shared Function CompositeFogParam(fog As SseFogLaw.SseFogProperty) As Vector4
        If fog.Far = fog.Near OrElse Single.IsNaN(fog.Far) OrElse Single.IsNaN(fog.Near) Then Return SseFogLaw.FogParamOff
        Dim r As Single = 1.0F / (fog.Far - fog.Near)
        Return New Vector4(r * fog.Near, r, fog.F84, fog.F88)
    End Function

    ''' <summary>cb2[1] FogNearColor (0x14154300A..03D) = (+0x38, +0x3C, +0x40, g); g = [0x1420D694C].</summary>
    Friend Shared Function CompositeFogNear(fog As SseFogLaw.SseFogProperty, g As Single) As Vector4
#If DEBUG Then
        ' ParityGate sse-post-law [composite]: FogNear / FogFar .w = 1 instead of g.
        If Fo4GBufferConstants.GateMutantOn("sse-comp-fog-near-far") Then g = 1.0F
#End If
        Return New Vector4(fog.NearColour, g)
    End Function

    ''' <summary>cb2[2] FogFarColor (0x141543041..06C) = (+0x44, +0x48, +0x4C, g).</summary>
    Friend Shared Function CompositeFogFar(fog As SseFogLaw.SseFogProperty, g As Single) As Vector4
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("sse-comp-fog-near-far") Then g = 1.0F
#End If
        Return New Vector4(fog.FarColour, g)
    End Function

    ''' <summary>cb2[3] CameraNearFar (0x141542986..995, 0x141542D0E..D2E) = (camera +0x160 near, +0x164 far, 0, 0), camera
    ''' [0x1433D3D28].</summary>
    Friend Shared Function CameraNearFar(near As Single, far As Single) As Vector4
        Return New Vector4(near, far, 0.0F, 0.0F)
    End Function

    ''' <summary>cb2[4] LightDirection (0x141542D33..DD6): the sun's world direction [[[0x1420D68B0]+0x210]+0x48] +0x7C / +0x88 / +0x94
    ''' (the BSShadowDirectionalLight's NiLight, F0.6) times 1.0 / sqrt((y y + x x) + z z) when that length &gt; 1e-6 [0x141B5BDB0], else 0;
    ''' 0 with no light. Its .w is not written by the build; PS 16004 reads no lane of cb2[4] (asm of the record): 0.</summary>
    Friend Shared Function LightDirection(sunDirection As Vector3?) As Vector4
        If Not sunDirection.HasValue Then Return Vector4.Zero
        Dim d = sunDirection.Value
        Dim s As Single = d.Y * d.Y
        s = s + d.X * d.X
        s = s + d.Z * d.Z
        Dim len As Single = CSng(Math.Sqrt(s))
        If Not (len > BitConverter.UInt32BitsToSingle(&H358637BDUI)) Then Return Vector4.Zero
        Dim inv As Single = 1.0F / len
        Return New Vector4(inv * d.X, inv * d.Y, inv * d.Z, 0.0F)
    End Function

    ''' <summary>cb2[5] EyePosition (0x141542DD9..E1C) = (camera +0xA0, +0xA4, +0xA8, bEnableImprovedSnow ? 1 : 0)
    ''' (SseRenderPassLaw.ImprovedSnowExeDefault, [0x1420D6CE8] .data 1).</summary>
    Friend Shared Function EyePosition(eye As Vector3) As Vector4
        Return New Vector4(eye, If(SseRenderPassLaw.ImprovedSnowExeDefault, 1.0F, 0.0F))
    End Function

    ''' <summary>The sparkles' Settings (.data): fSparklesIntensity:Display [0x1420D88B0] 1.0, fSpecularSparklesIntensity [0x1420D8928]
    ''' 1.0, fSparklesSpecularPower [0x1420D88E0] 2.0, fSparklesDensity [0x1420D88C8] 0.85, bUsePrecomputedNoise [0x1420D8970] 0,
    ''' fSparklesSize [0x1420D88F8] 6.0, fNonSpecularSparklesIntensity [0x1420D8910] 0.4, bToggleSparkles [0x1420D8880] 1, bSparklesOnly
    ''' [0x1420D8898] 0, fSparklesMaxDistance [0x1420D8958] 1000, fShadowSparkleIntensity [0x1420D8988] 0.25, iSnowSparklesColor
    ''' [0x1420D89A0] 2, fSnowSparklesColorR/G/B [0x1420D89B8] / [0x1420D89D0] / [0x1420D89E8] 1, 1, 1. bDeactivateAOOnSnow is
    ''' SseRenderPassLaw.DeactivateAoOnSnowExeDefault (its one seat).</summary>
    Friend Const SparklesIntensity As Single = 1.0F
    Friend Const SpecularSparklesIntensity As Single = 1.0F
    Friend Const SparklesSpecularPower As Single = 2.0F
    Friend Shared ReadOnly SparklesDensity As Single = BitConverter.UInt32BitsToSingle(&H3F59999AUI)
    Friend Const UsePrecomputedNoise As Boolean = False
    Friend Const SparklesSize As Single = 6.0F
    Friend Shared ReadOnly NonSpecularSparklesIntensity As Single = BitConverter.UInt32BitsToSingle(&H3ECCCCCDUI)
    Friend Const ToggleSparkles As Boolean = True
    Friend Const SparklesOnly As Boolean = False
    Friend Const SparklesMaxDistance As Single = 1000.0F
    Friend Const ShadowSparkleIntensity As Single = 0.25F
    Friend Const SnowSparklesColorExeDefault As Integer = 2
    Friend Shared ReadOnly SnowSparklesSettingColor As New Vector3(1.0F, 1.0F, 1.0F)

    ''' <summary>cb2[6] SparklesParameters1 (0x141542EB9..F07) = (fSparklesIntensity, fSpecularSparklesIntensity, fSparklesSpecularPower,
    ''' fSparklesDensity + (bUsePrecomputedNoise ? -0.5 [0x141B5C098] : 0)).</summary>
    Friend Shared Function SparklesParameters1() As Vector4
        Dim density As Single = SparklesDensity
        If UsePrecomputedNoise Then density = density + -0.5F
        Return New Vector4(SparklesIntensity, SpecularSparklesIntensity, SparklesSpecularPower, density)
    End Function

    ''' <summary>cb2[7] SparklesParameters2 (0x141542F0C..F54) = (fSparklesSize + (bUsePrecomputedNoise ? 1.0 : 0),
    ''' fNonSpecularSparklesIntensity, bToggleSparkles ? 1 : 0, bSparklesOnly ? 1 : 0).</summary>
    Friend Shared Function SparklesParameters2() As Vector4
        Dim size As Single = SparklesSize
        If UsePrecomputedNoise Then size = size + 1.0F
        Dim toggle = If(ToggleSparkles, 1.0F, 0.0F)
#If DEBUG Then
        ' ShadowGate --sse-composite [sse-composite-sparkles]: the sparkles switched off.
        If Fo4GBufferConstants.GateMutantOn("comp-sparkles-off") Then toggle = 0.0F
#End If
        Return New Vector4(size, NonSpecularSparklesIntensity, toggle, If(SparklesOnly, 1.0F, 0.0F))
    End Function

    ''' <summary>cb2[8] SparklesParameters3 (0x141542F59..F9F) = (bDeactivateAOOnSnow ? 1 : 0, fSparklesMaxDistance,
    ''' float(bUsePrecomputedNoise), 0 ([rsp+0x3C] = ebx = 0)).</summary>
    Friend Shared Function SparklesParameters3() As Vector4
        Return New Vector4(SseRenderPassLaw.DeactivateAoOnSnowExeDefault, SparklesMaxDistance, If(UsePrecomputedNoise, 1.0F, 0.0F), 0.0F)
    End Function

    ''' <summary>cb2[9] SparklesParameters4 (0x141542E33..EB3, 0x141542FA5..FC9) = (fShadowSparkleIntensity, colour): iSnowSparklesColor 0 =
    ''' SAO+0x58..+0x60, 1 = SAO+0x64..+0x6C, 2 = the sun NiLight's diffuse [[[0x1420D68B0]+0x200]+0x48]+0x11C..+0x124 (D-S4-4: the rig's
    ''' main light), 3 = fSnowSparklesColorR/G/B; any other value 0 (the xorps of 0x141542E33..E3F). <paramref name="sao58"/> /
    ''' <paramref name="sao64"/> = the SAO object's two colours.</summary>
    Friend Shared Function SparklesParameters4(colorType As Integer, sun As Vector3, sao58 As Vector3, sao64 As Vector3) As Vector4
        Dim c As Vector3
        Select Case colorType
            Case 0 : c = sao58
            Case 1 : c = sao64
            Case 2 : c = sun
            Case 3 : c = SnowSparklesSettingColor
            Case Else : c = Vector3.Zero
        End Select
        Return New Vector4(ShadowSparkleIntensity, c.X, c.Y, c.Z)
    End Function

    ''' <summary>The SAO object's two colours SAO+0x58..+0x60 and +0x64..+0x6C (iSnowSparklesColor 0 / 1): its init 0x141541E20 zeroes
    ''' +0x58..+0x6F (0x141541E28..E30). The type in use is 2 (SnowSparklesColorExeDefault), so they are not read in the frame.</summary>
    Friend Shared ReadOnly SaoSparkleColour58 As Vector3 = Vector3.Zero
    Friend Shared ReadOnly SaoSparkleColour64 As Vector3 = Vector3.Zero

    ''' <summary>fReflectionsIntensityScale:Display [0x1420D86C8] = 0.8 and the constant 0.8 [0x141B5BE20] (both 0x3F4CCCCD);
    ''' fClampScale:Display [0x1420D8770] = 0.4 (0x3ECCCCCD).</summary>
    Friend Shared ReadOnly ReflectionsIntensityScale As Single = BitConverter.UInt32BitsToSingle(&H3F4CCCCDUI)
    Friend Shared ReadOnly ReflectionsIntensityFactor As Single = BitConverter.UInt32BitsToSingle(&H3F4CCCCDUI)
    Friend Shared ReadOnly ClampScale As Single = BitConverter.UInt32BitsToSingle(&H3ECCCCCDUI)

    ''' <summary>cb2[10] SSRParams (0x141542FCE..FFF) = (fReflectionsIntensityScale x 0.8, fClampScale, [0x14343639D] ? 1 : 0, w): the
    ''' SSR flag is 0 in the preview - SSR is not implemented (the P-IS decision of 6-oct, which names it); the build writes x, y, z, and
    ''' PS 16004 reads cb2[10].x / .y / .z only (asm of the record): w = 0.</summary>
    Friend Shared Function SsrParams(ssrOn As Boolean) As Vector4
        Dim x As Single = ReflectionsIntensityScale * ReflectionsIntensityFactor
        Return New Vector4(x, ClampScale, If(ssrOn, 1.0F, 0.0F), 0.0F)
    End Function

    ''' <summary>The composite's eleven registers (cb2[0..10], the copy of 11 vec4 from rbp - 0x80, 0x141542D06..30D0).</summary>
    Friend Structure CompositeConstants
        Public FogParam As Vector4, FogNearColor As Vector4, FogFarColor As Vector4, CameraNearFar As Vector4, LightDirection As Vector4
        Public EyePosition As Vector4, Sparkles1 As Vector4, Sparkles2 As Vector4, Sparkles3 As Vector4, Sparkles4 As Vector4
        Public SsrParams As Vector4
    End Structure

    ''' <summary>The eleven registers of the composite from their laws above: <paramref name="fog"/> = the fog property (SseFogLaw); near /
    ''' far = the camera's +0x160 / +0x164; <paramref name="sunDirection"/> = the world direction the sun's NiLight travels (its rotation's
    ''' first column +0x7C / +0x88 / +0x94, F0.6; D-S4-4: the rig's main light), Nothing without a sun; <paramref name="eye"/> = the camera's
    ''' world translate +0xA0; <paramref name="sunColour"/> = the sun NiLight's diffuse +0x11C..+0x124 (D-S4-4); SSR off (P-IS).</summary>
    Friend Shared Function CompositeConstantsOf(fog As SseFogLaw.SseFogProperty, near As Single, far As Single, sunDirection As Vector3?,
                                                eye As Vector3, sunColour As Vector3) As CompositeConstants
        Dim g = InvFrameBufferRange
        Return New CompositeConstants With {
            .FogParam = CompositeFogParam(fog), .FogNearColor = CompositeFogNear(fog, g), .FogFarColor = CompositeFogFar(fog, g),
            .CameraNearFar = CameraNearFar(near, far), .LightDirection = LightDirection(sunDirection), .EyePosition = EyePosition(eye),
            .Sparkles1 = SparklesParameters1(), .Sparkles2 = SparklesParameters2(), .Sparkles3 = SparklesParameters3(),
            .Sparkles4 = SparklesParameters4(SnowSparklesColorExeDefault, sunColour, SaoSparkleColour58, SaoSparkleColour64),
            .SsrParams = SsrParams(SsrDrawnInPreview)}
    End Function

    ''' <summary>[0x14343639D] = [[ISM+0x1C0]+0x10] (0x14153A1A2..1B4): the SSR effect active - the preview does not draw SSR (the P-IS
    ''' decision of 6-oct, which names it).</summary>
    Friend Const SsrDrawnInPreview As Boolean = False

    ' ==== F3.9 X9: the display gamma ====

    ''' <summary>fGamma:Display, the exe's default: the Setting registered at 0x1400E9F70 with its value in .data 0x1420D0340 (+8) = 1.0.
    ''' The app reads no game INI (the user's rule), so the value is the exe's.</summary>
    Friend Const FGamma As Single = 1.0F

    ''' <summary>scb12_42.x = 1 / fGamma (the row-42 writer 0x14100B314..358: 0x14100B317 divides 1 by fGamma): the display exponent of
    ''' the post (PS record 15846) and of every SSE program that reads cb12[42].x. Shader_Base_Class.DisplayExponent(True) and
    ''' SseLightingConstants.Cb12Row42 read it.</summary>
    Friend Shared ReadOnly Property Cb12Row42X As Single
        Get
#If DEBUG Then
            ' ParityGate sse-post-law [gamma]: a literal display exponent instead of 1 / fGamma.
            If Fo4GBufferConstants.GateMutantOn("sse-gamma-literal") Then Return 0.5F
#End If
            Return 1.0F / FGamma
        End Get
    End Property

End Class

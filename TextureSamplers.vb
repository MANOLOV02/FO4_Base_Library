Imports OpenTK.Graphics.OpenGL4

''' <summary>THE GL SAMPLER OBJECTS OF THE ENGINES' SAMPLER TABLES (SSE 0x14102B910, FO4 0x141856390), created on demand per
''' (ADDR, FILT, LOD, mipmapped) - and per comparison function for the comparison filter - and bound per draw to the app's texture
''' units. THE ONE SEAT of every GL sampler of the library (S4, plan_impl_s456 11e..11j: GL.GenSampler lives only here). One instance
''' per PreviewControl for its whole life (rev-74): it is created with the control and handed to every class that binds samplers.
''' <para>D3D samples a texture with one level the same way whatever the mip filter; GL calls a texture whose level range is
''' incomplete for a mipmap filter "incomplete" and returns black. A texture with a single level gets the same sampler with
''' the non-mip form of its filter: the D3D result.</para>
''' <para>Life (11g..11j): the GL objects are born in the first Get_ / GetComparison, with the drawing control's context current.
''' Release (the control's Clean) closes the seat first, then - only when it holds objects - asks for the control's own context and
''' deletes them there; a closed seat creates nothing (Debug throws, Release binds 0 and logs once) and a second Release makes no GL
''' call.</para></summary>
Friend NotInheritable Class TextureSamplers
    Implements IDisposable

    Private ReadOnly _cache As New Dictionary(Of (Integer, Integer, Single, Boolean), Integer)
    ''' <summary>The comparison samplers (FILT 4 with a ComparisonFunc), their own cache (rev-72): key (addr, filt, lod, mipmapped, func).</summary>
    Private ReadOnly _cacheCmp As New Dictionary(Of (Integer, Integer, Boolean, DepthFunction), Integer)
    Private _maxAniso As Single = -1
    Private _cerrada As Boolean
    ''' <summary>Release builds: the log line of a request to a closed seat is written once (11h rev-80 (3)); it decides nothing else.</summary>
    Private _avisoCerradaDado As Boolean

    ''' <summary>True after the first Release: the seat creates nothing more (11g.3).</summary>
    Friend ReadOnly Property Cerrada As Boolean
        Get
            Return _cerrada
        End Get
    End Property

    ''' <summary>How many GL samplers the two caches hold now.</summary>
    Friend ReadOnly Property Objetos As Integer
        Get
            Return _cache.Count + _cacheCmp.Count + If(_appShadowGather <> 0, 1, 0)
        End Get
    End Property

#If DEBUG Then
    ''' <summary>DEBUG ONLY (ShadowGate --close-during-batch [close-samplers], ViewportAjenoGate): every id this seat created in its life.</summary>
    Friend ReadOnly GateCreados As New List(Of Integer)
    ''' <summary>DEBUG ONLY (the trace of a seat that holds objects where no frame should have made them): for each id of GateCreados, the
    ''' call path that created it - the library's and the harness's methods, innermost first, no System frames.</summary>
    Friend ReadOnly GateCreadoEn As New List(Of String)
    ''' <summary>DEBUG ONLY: the GL calls of the last Release (deletes; 0 with a closed or empty seat). An integer: reading it makes no GL call.</summary>
    Friend GateGlCalls As Integer
    ''' <summary>DEBUG ONLY: whether the last Release called its ensureCurrent (rev-84).</summary>
    Friend GatePidioContexto As Boolean
    ''' <summary>DEBUG ONLY (11g.8): the one observer of the binds of the unified samplers: (site, unit, sampler id), called right after
    ''' the bind. The gates read the bound object's state back (GetSamplerParameter) and compare it with their own fixed table.</summary>
    Friend Shared GateBound As Action(Of String, Integer, Integer)
#End If

    ''' <summary>A request to a closed seat (11g.3): Debug throws; Release binds 0 (the default state) and logs once.</summary>
    Private Function PedidoCerrada(que As String) As Integer
#If DEBUG Then
        Throw New InvalidOperationException($"TextureSamplers.{que}: the seat is closed (its control was cleaned); nothing is created after Clean")
#Else
        If Not _avisoCerradaDado Then
            _avisoCerradaDado = True
            Logger.LogLazy(Function() $"[SAMPLERS] {que} on a closed seat (its control was cleaned): bound 0")
        End If
        Return 0
#End If
    End Function

    ''' <summary>The sampler of (<paramref name="addr"/>, <paramref name="filt"/>) for a texture with or without mips.</summary>
    Public Function Get_(addr As Integer, filt As Integer, lod As Single, mipmapped As Boolean) As Integer
        If _cerrada Then Return PedidoCerrada("Get_")
        Dim key = (addr, filt, lod, mipmapped)
        Dim s As Integer
        If _cache.TryGetValue(key, s) Then Return s
        s = Crear()
        Direccion(s, addr)
        Dim minF As TextureMinFilter, magF As TextureMagFilter
        Select Case filt
            Case 0
                magF = TextureMagFilter.Nearest
                minF = If(mipmapped, TextureMinFilter.NearestMipmapNearest, TextureMinFilter.Nearest)
            Case 1
                magF = TextureMagFilter.Linear
                minF = If(mipmapped, TextureMinFilter.LinearMipmapNearest, TextureMinFilter.Linear)
            Case Else
                magF = TextureMagFilter.Linear
                minF = If(mipmapped, TextureMinFilter.LinearMipmapLinear, TextureMinFilter.Linear)
        End Select
        GL.SamplerParameter(s, SamplerParameterName.TextureMinFilter, CInt(minF))
        GL.SamplerParameter(s, SamplerParameterName.TextureMagFilter, CInt(magF))
        If filt = 0 OrElse filt = 1 Then
            ' One mip: MinLOD = MaxLOD (SSE 0; FO4 the texture's LOD byte, 0; the FO4 effect env cube EnvMapMinLOD).
            GL.SamplerParameter(s, SamplerParameterName.TextureMinLod, lod)
            GL.SamplerParameter(s, SamplerParameterName.TextureMaxLod, lod)
        End If
        If filt = 3 Then
            If _maxAniso < 0 Then
                _maxAniso = 0
                Try
                    _maxAniso = Gl43.MaxAnisotropy()
                Catch
                End Try
                While GL.GetError() <> ErrorCode.NoError : End While
            End If
            ' 16: SSE hard-coded, FO4 iMaxAnisotropy:Display default.
            If _maxAniso >= 1 Then Gl43.SamplerAnisotropy(s, Math.Min(16.0F, _maxAniso))
        End If
        _cache(key) = s
        Return s
    End Function

    ''' <summary>The comparison sampler of (<paramref name="addr"/>, FILT <paramref name="filt"/> = 4, <paramref name="func"/>): row 4 of
    ''' the engines' filter tables (FO4 0x141856390, 0x1418564A6..4B7; SSE 0x14102B910, 0x14102BA5D..A72) = Filter 0x94
    ''' COMPARISON_MIN_MAG_LINEAR_MIP_POINT, MaxLOD FLT_MAX: LINEAR magnification, LINEAR_MIPMAP_NEAREST minification on a texture with
    ''' mips (LINEAR on one level), compare ref to texture with the D3D ComparisonFunc (FO4 deferred sun s5 and SSE's shadow mask: 2 =
    ''' LESS; GL 4.3 8.22.1: r = 1 when ref &lt; D_t). The MaxAnisotropy of the descriptor does not apply to a non-anisotropic filter.
    ''' rev-L3-2 of the S5 closing: no LOD argument - it entered the key and no line applied it; the row's MinLOD (Fallout 4 the texture's
    ''' LOD byte +0x3C, 0 for the shadow maps the engine creates; Skyrim SE -FLT_MAX) and MaxLOD FLT_MAX are the GL initial clamps in
    ''' effect (RE_TEXTURE_ADDRESS_MODES 1.2 / 1.4), as for the rows 2 / 3 of Get_.</summary>
    Public Function GetComparison(addr As Integer, filt As Integer, func As DepthFunction, mipmapped As Boolean) As Integer
        If _cerrada Then Return PedidoCerrada("GetComparison")
        If filt <> 4 Then Throw New ArgumentOutOfRangeException(NameOf(filt), $"FILT {filt} is not the comparison row (4) of the engines' filter tables")
        Dim key = (addr, filt, mipmapped, func)
        Dim s As Integer
        If _cacheCmp.TryGetValue(key, s) Then Return s
        s = Crear()
        Direccion(s, addr)
        GL.SamplerParameter(s, SamplerParameterName.TextureMinFilter, CInt(If(mipmapped, TextureMinFilter.LinearMipmapNearest, TextureMinFilter.Linear)))
        GL.SamplerParameter(s, SamplerParameterName.TextureMagFilter, CInt(TextureMagFilter.Linear))
        GL.SamplerParameter(s, SamplerParameterName.TextureCompareMode, CInt(TextureCompareMode.CompareRefToTexture))
        GL.SamplerParameter(s, SamplerParameterName.TextureCompareFunc, CInt(func))
        _cacheCmp(key) = s
        Return s
    End Function

    ''' <summary>APP, THE VISIBILITY PASS'S READ OF THE SHADOW MAPS (shadows v3 §3.3, row "app-shadow-gather"): CLAMP_TO_BORDER with border 1.0 on S and T (a
    ''' column outside the map reads the clear value: nothing occludes there), NEAREST (textureGather returns the four texels of the footprint unfiltered, GL 4.6
    ''' 8.14.1 / 8.14.2), no comparison (the pass compares each texel against its own reference, v3 §5.2). No engine row: the app's own read. Cached like the rows.</summary>
    Public Function GetAppShadowGather() As Integer
        If _cerrada Then Return PedidoCerrada("GetAppShadowGather")
        If _appShadowGather <> 0 Then Return _appShadowGather
        Dim s = Crear()
        GL.SamplerParameter(s, SamplerParameterName.TextureWrapS, CInt(TextureWrapMode.ClampToBorder))
        GL.SamplerParameter(s, SamplerParameterName.TextureWrapT, CInt(TextureWrapMode.ClampToBorder))
        GL.SamplerParameter(s, SamplerParameterName.TextureWrapR, CInt(TextureWrapMode.ClampToEdge))
        GL.SamplerParameter(s, SamplerParameterName.TextureBorderColor, New Single() {1.0F, 1.0F, 1.0F, 1.0F})
        GL.SamplerParameter(s, SamplerParameterName.TextureMinFilter, CInt(TextureMinFilter.Nearest))
        GL.SamplerParameter(s, SamplerParameterName.TextureMagFilter, CInt(TextureMagFilter.Nearest))
        GL.SamplerParameter(s, SamplerParameterName.TextureCompareMode, CInt(TextureCompareMode.None))
        _appShadowGather = s
        Return s
    End Function
    Private _appShadowGather As Integer

    ''' <summary>Binds <see cref="GetAppShadowGather"/> to <paramref name="unit"/> (the same rule as BindTo).</summary>
    Friend Sub BindAppShadowGatherTo(site As String, unit As Integer)
        Dim s = GetAppShadowGather()
        GL.BindSampler(unit, s)
#If DEBUG Then
        GateBound?.Invoke(site, unit, s)
#End If
    End Sub

    Private Function Crear() As Integer
        Dim s = GL.GenSampler()
#If DEBUG Then
        GateCreados.Add(s)
        GateCreadoEn.Add(String.Join(" < ", New Diagnostics.StackTrace(1, False).GetFrames().
                                     Select(Function(f) f.GetMethod()).
                                     Where(Function(m) m IsNot Nothing AndAlso m.DeclaringType IsNot Nothing AndAlso
                                                       Not (m.DeclaringType.Namespace IsNot Nothing AndAlso m.DeclaringType.Namespace.StartsWith("System", StringComparison.Ordinal))).
                                     Take(10).Select(Function(m) m.DeclaringType.Name & "." & m.Name)))
#End If
        Return s
    End Function

    ''' <summary>ADDR: U = S wraps for 2 / 3, V = T wraps for 1 / 3, W = R wraps only for 3; clamp = CLAMP_TO_EDGE (D3D11_TEXTURE_ADDRESS_CLAMP).
    ''' SSE 0x14102B910 (jump table 0x14102BB14: 0 = 0x14102B988..99D CLAMP / CLAMP / CLAMP, 1 = 0x14102B9A2 CLAMP / WRAP / CLAMP,
    ''' 2 = 0x14102B9B9 WRAP / CLAMP / CLAMP, 3 = 0x14102B9D0 WRAP / WRAP / WRAP); FO4 0x141856390 (0x141856420..0x14185646C): the same rows
    ''' (Tools/re-docs/RE_TEXTURE_ADDRESS_MODES_2026-10-03.md 1.1 / 1.4).</summary>
    Private Shared Sub Direccion(s As Integer, addr As Integer)
        GL.SamplerParameter(s, SamplerParameterName.TextureWrapS, CInt(If((addr And 2) <> 0, TextureWrapMode.Repeat, TextureWrapMode.ClampToEdge)))
        GL.SamplerParameter(s, SamplerParameterName.TextureWrapT, CInt(If((addr And 1) <> 0, TextureWrapMode.Repeat, TextureWrapMode.ClampToEdge)))
        GL.SamplerParameter(s, SamplerParameterName.TextureWrapR, CInt(If((addr And 3) = 3, TextureWrapMode.Repeat, TextureWrapMode.ClampToEdge)))
    End Sub

    ''' <summary>Binds the sampler of (<paramref name="addr"/>, <paramref name="filt"/>, <paramref name="lod"/>, <paramref name="mipmapped"/>) to
    ''' <paramref name="unit"/>: THE bind of the unified samplers (11h rev-79). The arguments are computed by the caller at each bind (rev-73),
    ''' so a state mutant changes the argument and gets its own cached object. <paramref name="site"/> names the bind for the observer.</summary>
    Friend Sub BindTo(site As String, unit As Integer, addr As Integer, filt As Integer, lod As Single, mipmapped As Boolean)
        Dim s = Get_(addr, filt, lod, mipmapped)
        GL.BindSampler(unit, s)
#If DEBUG Then
        GateBound?.Invoke(site, unit, s)
#End If
    End Sub

    ''' <summary>Binds the comparison sampler of (<paramref name="addr"/>, <paramref name="filt"/>, <paramref name="func"/>) to
    ''' <paramref name="unit"/> (the same rule as BindTo).</summary>
    Friend Sub BindComparisonTo(site As String, unit As Integer, addr As Integer, filt As Integer, func As DepthFunction, mipmapped As Boolean)
        Dim s = GetComparison(addr, filt, func, mipmapped)
        GL.BindSampler(unit, s)
#If DEBUG Then
        GateBound?.Invoke(site, unit, s)
#End If
    End Sub

    ''' <summary>The constructor check of every class that receives the control's seat (11g.1): Nothing throws ArgumentNullException, so a
    ''' reordering of PreviewControl's construction fails at the first construction of the control, not at a bind.</summary>
    Friend Shared Function Requerida(samplers As TextureSamplers, quien As String) As TextureSamplers
#If DEBUG Then
        ' ParityGate texture-samplers-lifecycle: the check left out.
        If Fo4GBufferConstants.GateMutantOn("samplers-null-accepted") Then Return samplers
#End If
        If samplers Is Nothing Then Throw New ArgumentNullException(NameOf(samplers), $"{quien} needs its control's TextureSamplers")
        Return samplers
    End Function

    ''' <summary>The texture <paramref name="textureId"/> of <paramref name="target"/> (TEXTURE_2D or TEXTURE_CUBE_MAP) has more than one
    ''' level (a GL-complete mip chain).</summary>
    Public Shared Function HasMips(textureId As Integer, target As TextureTarget) As Boolean
        If textureId = 0 Then Return False
        Dim inmutable As Integer, niveles As Integer
        Gl43.GetTexParameter(textureId, target, GetTextureParameter.TextureImmutableFormat, inmutable)
        If inmutable <> 0 Then
            Gl43.GetTexParameter(textureId, target, CType(&H82DF, GetTextureParameter), niveles)   ' GL_TEXTURE_IMMUTABLE_LEVELS
            Return niveles > 1
        End If
        Dim maxLevel As Integer, w1 As Integer
        Gl43.GetTexParameter(textureId, target, GetTextureParameter.TextureMaxLevel, maxLevel)
        Gl43.GetTexLevelParameter(textureId, target, 1, GetTextureParameter.TextureWidth, w1)
        Return maxLevel > 0 AndAlso w1 > 0
    End Function

    ''' <summary>The end of the seat's GL life (11g.3, 11j rev-84), the control's Clean: (1) already closed: back, no GL call, no context
    ''' asked; (2) closes; (3) both caches empty: back without calling <paramref name="ensureCurrent"/> (a control that never bound a
    ''' sampler stays exactly as before S4); (4) otherwise asks <paramref name="ensureCurrent"/> - the control's own context - and, when it
    ''' gives True, deletes the ids with that context current; with False the names died with the context and no GL call is made. The
    ''' caches are emptied in every case, so no old id is ever reused.</summary>
    Friend Sub Release(ensureCurrent As Func(Of Boolean))
#If DEBUG Then
        GateGlCalls = 0 : GatePidioContexto = False
#End If
        If _cerrada Then Return
        Dim cerrar = True
#If DEBUG Then
        ' ShadowGate --close-during-batch modal [close-samplers]: the seat is not closed (dies by the "closed" field of the first record).
        If Fo4GBufferConstants.GateMutantOn("samplers-release-no-close") Then cerrar = False
#End If
        If cerrar Then _cerrada = True
        If _cache.Count = 0 AndAlso _cacheCmp.Count = 0 AndAlso _appShadowGather = 0 Then
#If DEBUG Then
            ' ParityGate texture-samplers-lifecycle: an empty seat that asks for a context.
            If Fo4GBufferConstants.GateMutantOn("samplers-release-empty-asks-context") Then GatePidioContexto = True : ensureCurrent()
#End If
            Return
        End If
#If DEBUG Then
        GatePidioContexto = True
#End If
        Dim borrar = ensureCurrent()
#If DEBUG Then
        ' ShadowGate --close-during-batch scene [close-samplers]: Release does not delete (dies by IsSampler of the first record).
        If Fo4GBufferConstants.GateMutantOn("samplers-release-no-delete") Then borrar = False
#End If
        If borrar Then
            For Each s In _cache.Values.Concat(_cacheCmp.Values).Concat(If(_appShadowGather <> 0, {_appShadowGather}, Array.Empty(Of Integer)()))
                GL.DeleteSampler(s)
#If DEBUG Then
                GateGlCalls += 1
#End If
            Next
        End If
        _cache.Clear()
        _cacheCmp.Clear()
        _appShadowGather = 0
    End Sub

    ''' <summary>Dispose = Release with the context the caller has current.</summary>
    Public Sub Dispose() Implements IDisposable.Dispose
        Release(Function() True)
    End Sub
End Class

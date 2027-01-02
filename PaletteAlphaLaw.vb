Option Strict On
Option Explicit On

''' <summary>AN EFFECT WHOSE ALPHA COMES FROM A GRADIENT TEXTURE (Grayscale_To_PaletteAlpha with a palette path), both games: its own alpha does not multiply the pixel's, it is the row the pixel shader looks
''' its alpha up in. o0.w = palette(U, V).w, U = the base texture's alpha and V = base alpha x vertex alpha x falloff x alpha at rest (Fallout 4 rec0905, rec0906: each to the power 1 / 2.2; Skyrim SE rec00951,
''' rec00952), sampled at its level 0, bilinear and clamped (SamplerLaw: t4, address 0); then the same shader's alpha test discards what does not reach the reference (`add / mad ..., -AlphaTestRef.x`, `lt`,
''' `discard_nz`). With an alpha of 0 that is the palette's first row: a row that is not all 0 is drawn - faint in the game's files, 1 to 29 of 255 -, and what the game draws is seen. No tolerance.
''' Every effect pixel shader of the two games was run with that alpha at 0: RE-Tooling docs\art_object\paleta\emu_ps_efecto.txt.
''' <para>The module is the count. Who has the textures answers for them (AlphaReader): a view, with the ones it draws (PreviewModel.AlphaOfTexture); no file is read for it.</para></summary>
Friend Module PaletteAlphaLaw

    ''' <summary>The alpha of the texture <paramref name="key"/> (a CorrectTexturePath'd path of the load order). False: not known yet. True with Nothing: a texture that cannot be read.</summary>
    Friend Delegate Function AlphaReader(key As String, ByRef alpha As TextureAlpha) As Boolean

    ''' <summary>The first row an effect of alpha 0 looks its alpha up in: what the file says of it, whoever has the textures.</summary>
    Friend NotInheritable Class FirstRowLookup
        Private ReadOnly _palette As String, _baseTexture As String, _isSse As Boolean, _reference As Single

        ''' <param name="reference">The alpha test's of the pass that draws it.</param>
        Friend Sub New(palette As String, baseTexture As String, isSse As Boolean, reference As Single)
            _palette = palette : _baseTexture = baseTexture : _isSse = isSse : _reference = reference
        End Sub

        ''' <summary>With V at 0, some alpha of the base texture looks up in the palette's first row an alpha above 0 that the shader's test does not discard. A texture that cannot be read, and the game can, counts
        ''' as one that does. Nothing: <paramref name="alphaOf"/> does not know a texture the answer needs yet.</summary>
        Friend Function Paints(alphaOf As AlphaReader) As Boolean?
            Dim row As TextureAlpha = Nothing, u As TextureAlpha = Nothing
            If Not AlphaBound(_palette, EngineDefaultTextureLaw.MaterialSlot.Greyscale, _isSse, alphaOf, row) Then Return Nothing
            If row Is Nothing Then Return True
            Dim pinta = Function(a As Single) a > 0.0F AndAlso Not a - _reference < 0.0F
            ' a row all of one side answers for any U: the base texture is asked only for one that has both
            If Not pinta(row.FirstRow.Max()) Then Return False
            If pinta(row.FirstRow.Min()) Then Return True
            If Not AlphaBound(_baseTexture, EngineDefaultTextureLaw.MaterialSlot.Diffuse, _isSse, alphaOf, u) Then Return Nothing
            Return pinta(LargestBetween(row.FirstRow, If(u?.Smallest, 0.0F), If(u?.Largest, 1.0F)))
        End Function
    End Class

    ''' <summary>The largest value a bilinear, clamped lookup gives in <paramref name="row"/> for a U between the two: at its two ends, or at a texel's centre between them.</summary>
    Private Function LargestBetween(row As Single(), uDesde As Single, uHasta As Single) As Single
        Dim w = row.Length
        Dim donde = Function(u As Single) Math.Min(Math.Max(u * w - 0.5R, 0.0R), w - 1.0R)
        Dim valor = Function(p As Double) As Double
                        Dim i = CInt(Math.Floor(p)), t = p - i
                        Return If(t = 0.0R, row(i), row(i) * (1.0R - t) + row(i + 1) * t)
                    End Function
        Dim a = donde(uDesde), b = donde(uHasta), r = Math.Max(valor(a), valor(b))
        For i = CInt(Math.Ceiling(a)) To CInt(Math.Floor(b))
            r = Math.Max(r, row(i))
        Next
        Return CSng(r)
    End Function

    ''' <summary>The alpha of what the game binds in <paramref name="slot"/> of an effect that recolors for <paramref name="texture"/>: the file's, or that of the built-in texture it puts in its place
    ''' (EngineDefaultTextureLaw). Nothing when it is not known: a base texture the material does not name, or a file that cannot be read. False: <paramref name="alphaOf"/> does not know it yet.</summary>
    Private Function AlphaBound(texture As String, slot As EngineDefaultTextureLaw.MaterialSlot, isSse As Boolean, alphaOf As AlphaReader, ByRef alpha As TextureAlpha) As Boolean
        Dim key = If(String.IsNullOrEmpty(texture), "", FO4UnifiedMaterial_Class.CorrectTexturePath(texture))
        Dim enDatos = key <> "" AndAlso FilesDictionary_class.TryGetEntry(key) IsNot Nothing, suya As TextureAlpha = Nothing
        If enDatos AndAlso Not alphaOf(key, suya) Then Return False
        Dim rechazada = False
        If enDatos AndAlso Not isSse Then
            Dim d = EngineTextureCreationLaw.DescriptorOf(key)
            rechazada = d.HasValue AndAlso EngineTextureCreationLaw.Verdict(d.Value, EngineDefaultTextureLaw.Fo4SlotLoadsSrgb(slot)).Outcome = EngineTextureCreationLaw.CreationOutcome.Rejected
        End If
        Dim estado = EngineDefaultTextureLaw.StateOf(key, suya IsNot Nothing, enDatos, rechazada), contexto As New EngineDefaultTextureLaw.EffectContext With {.Recolor = True}
        Dim atada = If(isSse, EngineDefaultTextureLaw.SseEffect(slot, estado, contexto), EngineDefaultTextureLaw.Fo4Effect(slot, estado, contexto))
        If atada = EngineDefaultTextureLaw.EngineTexture.Own Then
            alpha = suya
        Else
            Dim fija = EngineDefaultTextureLaw.Rgba(atada)
            If fija IsNot Nothing Then alpha = New TextureAlpha With {.FirstRow = {fija(3) / 255.0F}, .Smallest = fija(3) / 255.0F, .Largest = fija(3) / 255.0F}
        End If
        Return True
    End Function

End Module

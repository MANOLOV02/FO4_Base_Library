Imports FO4_Base_Library.Config_App

''' <summary>
''' Editor del rig de luces del previewer. Opera SIEMPRE sobre el rig del JUEGO ACTIVO
''' (<see cref="Config_App.ActiveLights"/> / <see cref="Config_App.SetActiveLights"/>): FO4 y SSE
''' tienen sets separados, igual que las opciones de CharGen. Ver PreviewLightRig.vb.
''' </summary>
Partial Public Class LightRigForm
    ' Tiene que decir lo MISMO que el .Designer.vb: VB exige que todas las partes de una clase
    ' parcial declaren la misma clase base (BC30928). Ver el remarks de IconFormBase.vb.
    Inherits IconFormBase

    ''' <summary>
    ''' Raised whenever the user edits any control (slider / NUD / preset / Reset). The new values have
    ''' already been written to the active game's rig in <see cref="Config_App.Current"/>. Hosts (WM,
    ''' NPC_Manager) subscribe to refresh their own preview surface — the form itself owns no
    ''' preview reference.
    ''' </summary>
    Public Event LightsChanged()

    ''' <summary>Se dispara cuando cambia algo de la pestana Rendering (normales, welding, skinning,
    ''' camara, grilla). Los hosts que necesitan RECARGAR geometria (no solo repintar) se enganchan aca:
    ''' recalcular normales o cambiar el welding invalida la geometria ya subida a la GPU.</summary>
    Public Event RenderSettingsChanged()
    ''' <summary>«Glow cut-off» changed (user decision of 31-dec-2026): the view behind is framed again at once (PreviewControl.FrameForGlowCutoff). Not RenderSettingsChanged, which reloads the geometry.</summary>
    Public Event GlowCutoffChanged()

    ' S5 F4.6 (D-S5-3, 15-nov-2026; P-S5-f): la casilla "Render hidden segments" esta HABILITADA en las tres apps y es la misma ley en
    ' todas (prendida: todo, con el aviso de lo que el juego oculta; apagada: como el juego). Lo unico por app es su default
    ' (Config_App.DefaultDrawHiddenSegments), que el host declara antes de LoadConfig; ya no hay AllowHiddenSegments.
    ' rev-98 del cierre S5 (P-1: los selectores dibujan todo con aviso): la casilla guarda un valor por clase de vista; el dialogo lee y
    ' escribe el de la clase de su anfitrion, que llega OBLIGATORIA por el constructor (sin centinela): NPC Manager Composite, Wardrobe
    ' Manager y Nif Explorer Loose, cada gate la de su escena.
    Private ReadOnly _vistaSegmentos As HiddenSegmentsView

    Private ReadOnly _presets As LightRigPreset() = PreviewLightRig.Presets()

    ''' <summary>Demora para los cuatro NumericUpDown de TBN, cuyo cambio cuesta una recarga COMPLETA de
    ''' geometría del proyecto en pantalla. Ver dónde se enganchan, en <c>AddHandlers</c>.
    ''' <para><c>System.Windows.Forms.Timer</c> a propósito: su Tick corre en el hilo de UI, que es el único
    ''' desde el que se puede tocar <c>Config_App</c> y disparar el re-render. Con un
    ''' <c>Threading.Timer</c> habría que hacer Invoke y se abre una carrera con el cierre del diálogo.</para>
    ''' <para>400 ms: más corto y una pulsación normal ya dispara; más largo y se siente colgado.</para></summary>
    Private ReadOnly _demoraTbn As New System.Windows.Forms.Timer With {.Interval = 400}

    ''' <summary>El diálogo ya entró en FormClosing. Corta los ValueChanged tardíos —los que dispara un
    ''' NumericUpDown al perder el foco DURANTE el cierre— para que no vuelvan a arrancar la demora sobre
    ''' un formulario que se está destruyendo.</summary>
    Private _cerrando As Boolean = False

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        FitIn(Screen.FromControl(Me).WorkingArea)
    End Sub

    ''' <summary>A screen lower than the window: it takes the height of <paramref name="area"/> (the screen without its bars), with room for the scroll bar its tabs then show. One that holds it
    ''' changes nothing.</summary>
    Friend Sub FitIn(area As Rectangle)
        If Height <= area.Height Then Return
        Size = New Size(Math.Min(Width + SystemInformation.VerticalScrollBarWidth, area.Width), area.Height)
        Location = New Point(Math.Clamp(Left, area.Left, area.Right - Width), area.Top)
    End Sub

    ''' <summary><paramref name="vistaSegmentos"/> = la clase de vista del anfitrion para la casilla "Render hidden segments" (rev-98).</summary>
    Public Sub New(vistaSegmentos As HiddenSegmentsView)
        _vistaSegmentos = vistaSegmentos

        InitializeComponent()

        ' Y si el diálogo se cierra con un cambio todavía en la demora, hay que APLICARLO: si no, el
        ' usuario escribe un epsilon, cierra, y su valor se pierde sin que nada lo diga.
        AddHandler _demoraTbn.Tick, Sub(s2, e2)
                                        _demoraTbn.Stop()
                                        ' Si el diálogo ya se cerró, este Tick leería DIEZ CONTROLES YA
                                        ' DISPUESTOS y escribiría Config_App desde un formulario muerto.
                                        If _cerrando OrElse IsDisposed Then Return
                                        VolcarRenderEnModelo()
                                    End Sub
        AddHandler Me.FormClosing, Sub(s2, e2)
                                       ' HACEN FALTA LOS DOS MECANISMOS, uno por familia de control.
                                       ' `ValidateChildren()` SI SIRVE — para los TinySliderTextBox del
                                       ' diálogo (los 8 azimut/elevación, las 4 intensidades, ambiente,
                                       ' ground level, los 2 de sombras, el fade del fondo y el de efectos de
                                       ' Rendering): ésos commitean en
                                       ' `_textBox.Validating`, que es exactamente lo que ValidateChildren
                                       ' dispara. Lo saqué generalizando una medición que valía sólo para
                                       ' NumericUpDown, y con eso rompí el commit de TODA la pestaña Lights:
                                       ' tipear un azimut y cerrar con la X perdía el valor.
                                       Me.ValidateChildren()
                                       ' Y ADEMAS leer los `.Value`, porque para los NumericUpDown
                                       ' ValidateChildren NO alcanza: `NumericUpDown` no sobrescribe
                                       ' `OnValidating`, que es lo único que ValidateChildren dispara.
                                       ' MEDIDO con un NUD real:
                                       '     tras tipear      : currentValue=60 UserEdit=True ValueChanged=0
                                       '     ValidateChildren : currentValue=60 UserEdit=True ValueChanged=0
                                       '     leer .Value      : 13   currentValue=13  ValueChanged=1
                                       ' El commit vive en OnLostFocus y en el GETTER de `.Value`. Leerlos
                                       ' es lo que convierte el texto, dispara ValueChanged y deja el valor
                                       ' donde `VolcarRenderEnModelo` lo va a encontrar.
                                       ' ⛔ Y el `_cerrando` de abajo lo vuelve OBLIGATORIO: con el flag
                                       ' puesto, el ValueChanged tardío se DESCARTA, así que sin esta
                                       ' lectura el valor se pierde siempre, no "a veces".
                                       ' LOS SEIS, no los cuatro de TBN: `nudFloorSize` y `nudFloorStep`
                                       ' sólo commitean por `ValueChanged`, que al cerrar con una edición
                                       ' pendiente NO se dispara nunca — ni antes de FormClosed ni después
                                       ' de Dispose.
                                       Dim forzarCommit = nudSeamAngle.Value + nudWeldPos.Value +
                                                          nudWeldUv.Value + nudEpsPos.Value +
                                                          nudFloorSize.Value + nudFloorStep.Value
                                       If forzarCommit < Decimal.MinValue Then Return   ' nunca; el compilador no elide la lectura
                                       If _demoraTbn.Enabled Then
                                           _demoraTbn.Stop()
                                           VolcarRenderEnModelo()
                                       End If
                                       ' SI EL CIERRE SE CANCELA, NO SE DESARMA NADA. Poner `_cerrando`
                                       ' y disponer el Timer sin mirar `e2.Cancel` deja el diálogo vivo con
                                       ' los cuatro NumericUpDown de TBN MUDOS para el resto de la sesión:
                                       ' el handler de la demora arranca con `If _preventchanges OrElse
                                       ' _cerrando Then Return`, así que nada de lo que la persona escriba
                                       ' se aplica nunca, en silencio. Hoy no hay ningún cancelador (ni el
                                       ' form ni los dos hosts tocan e.Cancel), pero el commit de arriba ya
                                       ' corrió y es idempotente: cancelar tiene que dejar el diálogo
                                       ' exactamente como estaba.
                                       If e2.Cancel Then Return
                                       ' A partir de acá ningún ValueChanged tardío puede volver a
                                       ' arrancarlo, y el Timer se libera: NO está en `components`, así que
                                       ' el Dispose generado no lo alcanza.
                                       _cerrando = True
                                       _demoraTbn.Stop()
                                       _demoraTbn.Dispose()
                                   End Sub
        'ThemeManager.SetTheme(Config_App.Current.theme, Me)

        ' El rig es por juego: decirlo en el título, que si no dos sets distintos parecen el mismo diálogo.
        Text = If(Config_App.Current.Game = Config_App.Game_Enum.Skyrim, "Light Rig - Skyrim SE", "Light Rig - Fallout 4")

        CargarPresets()
        CargarValoresIniciales()
        AddHandlers()
    End Sub

    ' ====== Presets ======
    ' El combo tiene los presets + una entrada "Custom" AL FINAL: es la que queda seleccionada cuando el
    ' rig no coincide con ninguno (o sea, apenas el usuario toca un control). No es un set aplicable —
    ' seleccionarla deshabilita Apply — pero deja el combo siempre diciendo qué se está viendo.
    Private Const CustomLabel As String = "Custom"

    Private ReadOnly Property CustomIndex As Integer
        Get
            Return _presets.Length
        End Get
    End Property

    Private Sub CargarPresets()
        cmbPreset.Items.Clear()
        For Each p In _presets
            cmbPreset.Items.Add(p)          ' LightRigPreset.ToString = Name
        Next
        cmbPreset.Items.Add(CustomLabel)
    End Sub

    ''' <summary>Selecciona en el combo el preset que coincide con el rig actual, o "Custom" si el
    ''' usuario editó a mano. El combo nunca queda vacío ni miente sobre lo que se está viendo.</summary>
    Private Sub SincronizarComboConRig()
        Dim idx = Array.FindIndex(_presets, Function(p) p.MatchesConfig(Config_App.Current))
        If idx < 0 Then idx = CustomIndex
        If cmbPreset.SelectedIndex <> idx Then cmbPreset.SelectedIndex = idx
        ActualizarTooltipPreset()
    End Sub

    Private Sub ActualizarTooltipPreset()
        Dim esPreset = cmbPreset.SelectedIndex >= 0 AndAlso cmbPreset.SelectedIndex < _presets.Length
        Dim descr = If(esPreset,
                       _presets(cmbPreset.SelectedIndex).Description & $" Also sets {_presets(cmbPreset.SelectedIndex).Moment} on the clear weather.",
                       "The current rig does not match any preset (you edited it by hand). Nothing to apply.")
        ToolTip1.SetToolTip(cmbPreset, descr)
        lblPresetInfo.Text = descr
        btnApplyPreset.Enabled = esPreset
    End Sub

    ' ====== Modelo -> UI ======
    Private Sub CargarValoresIniciales()
        Dim rig = Config_App.Current.ActiveLights()

        ' Strengths + swatch de color de cada luz
        tbKey.Value = rig.KeyLight.Strength
        tbFillL.Value = rig.FillLeft.Strength
        tbFillR.Value = rig.FillRight.Strength
        tbBack.Value = rig.BackLight.Strength
        btnKeyColor.BackColor = rig.KeyLight.Color.ToColor()
        btnFillLColor.BackColor = rig.FillLeft.Color.ToColor()
        btnFillRColor.BackColor = rig.FillRight.Color.ToColor()
        btnBackColor.BackColor = rig.BackLight.Color.ToColor()

        ' Dirección de MUNDO de cada luz: azimut + elevación (antes eran 6 multiplicadores relativos
        ' a la cámara; ver PreviewLight). Los NUD ya vienen acotados por el Designer.
        CargarAngulo(tK_Az, rig.KeyLight.AzimuthDeg) : CargarAngulo(tK_El, rig.KeyLight.ElevationDeg)
        CargarAngulo(tL_Az, rig.FillLeft.AzimuthDeg) : CargarAngulo(tL_El, rig.FillLeft.ElevationDeg)
        CargarAngulo(tR_Az, rig.FillRight.AzimuthDeg) : CargarAngulo(tR_El, rig.FillRight.ElevationDeg)
        CargarAngulo(tB_Az, rig.BackLight.AzimuthDeg) : CargarAngulo(tB_El, rig.BackLight.ElevationDeg)

        ' Quien castea es parte del RIG (viaja con el preset), no de Setting_PreviewShadows_*: por eso se
        ' carga acá con las otras propiedades de luz y se vuelca por VolcarUIenModelo, que es lo que hace
        ' que tocarlo marque el combo de presets como "Custom" — que en este caso SI es lo que significa.
        chkCastKey.Checked = rig.KeyLight.CastsShadow
        chkCastFillL.Checked = rig.FillLeft.CastsShadow
        chkCastFillR.Checked = rig.FillRight.CastsShadow
        chkCastBack.Checked = rig.BackLight.CastsShadow

        ' Ambient = 3 perillas independientes: intensidad, hemisferio (ground level) y tintes.
        tambient.Value = rig.AmbientIntensity
        tGroundLevel.Value = rig.AmbientGroundLevel
        btnAmbSky.BackColor = rig.AmbientSkyColor.ToColor()
        btnAmbGround.BackColor = rig.AmbientGroundColor.ToColor()

        ' Sombras. NO son parte del rig (viven en Setting_PreviewShadows_*), asi que se cargan y se
        ' vuelcan por separado: mezclarlas en VolcarUIenModelo haria que tocar una sombra marque el combo
        ' de presets como "Custom", que es exactamente lo que no significa.
        Dim sh = Config_App.Current.ActiveShadows().Sanitized()
        chkShadows.Checked = sh.Enabled
        ' The render draws the maps in the stored format (PreviewShadowSettings.Depth16: D16 / D32F, shadows v3 §4.5, adenda 11 rev-f39); the box is live (v3 §10.5 #4).
        chkDepth16.Checked = sh.Depth16
        PonerAyudasDeSombra(sh.MapSize)
        AlinearFilaDeSombras()
        ' ESTOS TRES SALEN DEL RIG, no de ActiveShadows(): blandura, oscuridad y receptor de suelo son
        ' parte del LOOK del set de luces y viajan con el preset. Ver el bloque de PreviewLightRig.
        chkGroundShadow.Checked = rig.ShadowOnGround
        ' Anclaje del rig. Vive en Config_App como el resto de las preferencias del visor y NO en
        ' PreviewLightRig: no es parte del set calibrado —no cambia una sola intensidad ni un angulo— sino
        ' de COMO se interpreta. Metiendolo en el rig habria que versionar el schema y ademas tocarlo
        ' marcaria el combo de presets como "Custom", que no es lo que significa.
        chkLightsFollowCamera.Checked = Config_App.Current.Setting_LightsFollowCamera
        CargarCalidadSombra(sh.MapSize)
        tShadowSoft.Value = rig.ShadowSoftnessTexels
        tShadowStrength.Value = rig.ShadowDarkness
        tShadowBias.Value = rig.ShadowBiasSeparation
        _avisoSoftness = ""
        ActualizarHabilitadoSombras()
        ActualizarAvisoDeSuelo()

        ' Background color picker (handler is wired later in AddHandlers, so this init does not fire it)
        cmbBackground.Rellena()
        cmbBackground.SelectedColor = Config_App.Current.Setting_BackColor
        tBackFade.Value = Config_App.Current.Setting_BackFade
        chkBackDirectional.Checked = Config_App.Current.Setting_BackFadeDirectional

        CargarPestanaRender()

        SincronizarComboConRig()
    End Sub

    ''' <summary>Modelo -> UI de la pestana Rendering. Todo sale de Config_App (la libreria), que es
    ''' justamente lo que permite que WM y NPC Manager compartan este dialogo.</summary>
    Private Sub CargarPestanaRender()
        Dim tbn = Config_App.Current.Setting_TBN
        chkRecalcNormals.Checked = Config_App.Current.Setting_RecalculateNormals
        chkRepairNaN.Checked = tbn.RepairNaNs
        chkNormalize.Checked = tbn.NormalizeOutputs
        chkDeterministic.Checked = tbn.DeterministicOnCollapse
        chkSmoothSeams.Checked = tbn.SmoothSeamNormals
        chkIgnoreAuthored.Checked = tbn.IgnoreAuthoredRestrictions
        nudSeamAngle.Value = ClampDec(nudSeamAngle, CDec(tbn.SmoothSeamNormalsAngle))

        chkWelding.Checked = tbn.EnableWelding
        rbWeldPosOnly.Checked = tbn.WeldByPositionOnly
        rbWeldBoth.Checked = Not tbn.WeldByPositionOnly
        nudWeldPos.Value = ClampDec(nudWeldPos, CDec(tbn.WeldPosEpsilon))
        nudWeldUv.Value = ClampDec(nudWeldUv, CDec(tbn.WeldUVEpsilon))
        nudEpsPos.Value = ClampDec(nudEpsPos, CDec(tbn.EpsilonPos))
        ActualizarHabilitadoWelding()

        chkGpuSkinning.Checked = Config_App.Current.Setting_GPUSkinning
        chkSingleBone.Enabled = Config_App.SingleBoneViewAvailable
        ToolTip1.SetToolTip(chkSingleBone, Config_App.SingleBoneTip())
        chkSingleBone.Checked = Config_App.SingleBoneSkinningEfectivo()
        ' S5 F4.6: habilitada en las tres apps (Config_App.HiddenSegmentsCheckboxEnabled, la sede que comparte con el menu), y el valor por
        ' el resolvedor: lo elegido, o el default de la app.
        chkHiddenSegments.Enabled = Config_App.HiddenSegmentsCheckboxEnabled()
        ToolTip1.SetToolTip(chkHiddenSegments, Config_App.DrawHiddenSegmentsTip)
        chkHiddenSegments.Checked = Config_App.DrawHiddenSegmentsEfectivo(_vistaSegmentos = HiddenSegmentsView.Loose)
        ' La casilla de HELPER SHAPES si va en las DOS apps (decision del usuario): es un toggle de
        ' inspeccion util en las dos, y NO comparte semantica con la oclusion por segmento.
        ' GetValueOrDefault, NUNCA el ternario If(): con un Nullable devuelve HasValue=True.
        chkShowHelperShapes.Checked = Config_App.ShowHelperShapesEfectivo()
        chkRenderEffects.Enabled = Config_App.ActorEffectsAvailable
        ToolTip1.SetToolTip(chkRenderEffects, Config_App.RenderEffectsTip())
        chkRenderEffects.Checked = Config_App.RenderEffectsEfectivo()
        ' A disabled control receives no mouse and shows no tooltip: the mouse over it goes to its enabled parent, which says why.
        ToolTip1.SetToolTip(grpSkin, String.Join(vbCrLf, {If(Config_App.SingleBoneViewAvailable, Nothing, Config_App.SingleBoneTip()),
                                                          If(Config_App.ActorEffectsAvailable, Nothing, Config_App.RenderEffectsTip())}.Where(Function(x) x IsNot Nothing)))
        chkShowErrors.Checked = Config_App.Current.Setting_ShowErrors
        chkShowWarnings.Checked = Config_App.Current.Setting_ShowWarnings
        chkShowInfo.Checked = Config_App.Current.Setting_ShowInfo

        chkResetAngles.Checked = Config_App.Current.Settings_Camara.ResetAngles
        chkResetZoom.Checked = Config_App.Current.Settings_Camara.ResetZoom
        chkFreezeCamera.Checked = Config_App.Current.Settings_Camara.FreezeCamera
        tGlowCutoff.Maximum = Config_App.MaxGlowCutoff
        tGlowCutoff.Value = Config_App.Current.Setting_GlowCutoff
        ActualizarHabilitadoCamara()

        chkFloorEnabled.Checked = Config_App.Current.Settings_RenderGrid.Enabled
        nudFloorSize.Value = ClampDec(nudFloorSize, CDec(Config_App.Current.Settings_RenderGrid.Size))
        nudFloorStep.Value = ClampDec(nudFloorStep, CDec(Config_App.Current.Settings_RenderGrid.StepSize))
        cmbTileColor.Rellena()
        cmbTileColor.SelectedColor = Config_App.Current.RenderFloorColor()
        cmbFloorColor.Rellena()
        cmbFloorColor.SelectedColor = Config_App.Current.RenderGridColor()
        ActualizarHabilitadoPiso()

        CargarImagen()
        CargarVistaDebug()
    End Sub

    ''' <summary>Las vistas de depuracion que ofrece el combo. <c>Vista</c> es el valor que viaja al
    ''' uniform <c>DebugMode</c>; <c>Etiqueta</c> es lo que se lee en el combo y <c>Detalle</c> lo que se
    ''' explica debajo.
    ''' <para>LA TABLA ES LA LISTA CERRADA: se recorre para llenar el combo y para volver del indice al
    ''' valor, asi que agregar una vista es agregar UNA fila aca (mas sus dos ramas de GLSL). No hay
    ''' ningun otro lugar donde este escrito el orden.</para>
    ''' <para>⛔ NO SE INDEXA POR POSICION. <c>SelectedIndex</c> se traduce por esta tabla y nunca se
    ''' castea directo a <see cref="ShaderDebugView"/>: hoy los valores 0..5 coinciden con las posiciones
    ''' 0..5, y ese castigo silencioso —el cast que anda de casualidad— es justo lo que se rompe la primera
    ''' vez que alguien reordene la tabla o saque una fila.</para></summary>
    Private Shared ReadOnly VistasDebug As (Vista As ShaderDebugView, Etiqueta As String, Detalle As String)() = {
        (ShaderDebugView.None, "None -- normal render",
         "The regular lit render. The shader's debug block does not run at all."),
        (ShaderDebugView.Normals, "Normals -- geometric normal as RGB",
         "The geometric normal in view space, mapped from -1..1 to RGB -- the same one the lit render shades with. Tangent-space shapes show the interpolated vertex normal, without the normal map. Model-space (_msn) shapes show the map decoded through the object-to-view matrix, because there the map IS the geometry normal."),
        (ShaderDebugView.Tangents, "Tangents -- texture U direction as RGB",
         "The tangent (texture U direction) in view space, as RGB. Colours that jump or band across a seam mean the tangent basis is inconsistent there, which is what makes lighting break along it. Model-space shapes read FLAT GREY: they have no tangent basis."),
        (ShaderDebugView.Bitangents, "Bitangents -- texture V direction as RGB",
         "The bitangent (texture V direction) in view space, as RGB. Read it next to the tangents: one that does not turn with its tangent is a mirrored or broken UV island. Model-space shapes read FLAT GREY -- no tangent basis."),
        (ShaderDebugView.TbnError, "TBN error -- green OK, red broken, grey N/A",
         "Compares the TBN the NIF ships against one re-orthogonalized with Gram-Schmidt. Green = they agree, red = they diverge (in the normal or in the light it produces); blue carries the handedness, so mirrored pieces read differently. Model-space shapes read FLAT GREY: there is no TBN to check."),
        (ShaderDebugView.NormalMap, "Normal map -- raw texture, not decoded",
         "The normal map exactly as sampled -- not decoded, no rebuilt Z, never run through the TBN. Fallout 4 reads OLIVE: its blue channel carries no Z and the lit render rebuilds it from red and green. Skyrim stores and uses blue, so it reads blue. Model-space maps are multicoloured; flat LILAC = the shape has no normal map."),
        (ShaderDebugView.ShadowKey, "Shadow -- key light visibility",
         "What the material receives from the key light: white = all its light, black = none, with the rig's Darkness applied. A light that casts no shadow reads white. With shadows off the view is white. Same in both games."),
        (ShaderDebugView.ShadowFillLeft, "Shadow -- fill left visibility",
         "What the material receives from the left fill light: white = all its light, black = none, with the rig's Darkness applied. A light that casts no shadow reads white. With shadows off the view is white. Same in both games."),
        (ShaderDebugView.ShadowFillRight, "Shadow -- fill right visibility",
         "What the material receives from the right fill light: white = all its light, black = none, with the rig's Darkness applied. A light that casts no shadow reads white. With shadows off the view is white. Same in both games."),
        (ShaderDebugView.ShadowBack, "Shadow -- back light visibility",
         "What the material receives from the back light: white = all its light, black = none, with the rig's Darkness applied. A light that casts no shadow reads white. With shadows off the view is white. Same in both games."),
        (ShaderDebugView.ShadowAll, "Shadow -- all four lights",
         "Red = key, green = fill left, blue = fill right (each: full = all its light, dark = in its shadow); the back light is a grey diagonal hatch drawn where it is in shadow, stronger the deeper the shadow. White = every light reaches the surface. With shadows off the view is white. Same in both games.")}

    ''' <summary>Modelo -&gt; UI del combo de depuracion. El valor NO sale de <c>Config_App</c> —no se
    ''' persiste— sino de <see cref="Shader_Base_Class.DebugView"/>, que vive lo que vive el proceso: por
    ''' eso el combo tiene que MOSTRAR lo que ya esta puesto y no reponer None cada vez que se abre el
    ''' dialogo. Reponer None aca dejaria el combo diciendo una cosa y el render dibujando otra.</summary>
    Private Sub CargarVistaDebug()
        If cmbDebugView.Items.Count = 0 Then
            For Each v In VistasDebug
                cmbDebugView.Items.Add(v.Etiqueta)
            Next
        End If
        Dim actual = Shader_Base_Class.DebugView
        Dim idx = Array.FindIndex(VistasDebug, Function(v) v.Vista = actual)
        ' Un valor que no este en la tabla no puede pasar (el unico que escribe la propiedad es este
        ' combo), pero si pasara, mostrar None es mentir sobre lo que el render esta haciendo. Se REPONE
        ' None de verdad, y asi el combo y el shader vuelven a decir lo mismo.
        If idx < 0 Then
            Shader_Base_Class.DebugView = ShaderDebugView.None
            idx = 0
        End If
        cmbDebugView.SelectedIndex = idx
        ActualizarDetalleVistaDebug()
    End Sub

    ''' <summary>Modelo -&gt; UI del grupo "Image space &amp; effects": del juego activo, de Config_App y de la tabla.</summary>
    Private Sub CargarImagen()
        Dim prev = _preventchanges
        _preventchanges = True
        Dim isSse = Config_App.Current.Game = Config_App.Game_Enum.Skyrim
        Dim s = Config_App.Current.PreviewImaging(isSse)
        Dim row = PreviewImagingTable.Resolve(isSse, s)
        _climas = PreviewImagingTable.Rows(isSse).GroupBy(Function(r) r.Key.AtMoment("")).Select(Function(g) g.First()).ToArray()
        cmbWeather.Items.Clear()
        For Each r In _climas
            cmbWeather.Items.Add($"{r.WeatherEdid}  [{r.Key.Plugin} {r.Key.ObjectId:X6}]")
        Next
        cmbWeather.SelectedIndex = Array.FindIndex(_climas, Function(r) r.Key.AtMoment("").Equals(row.Key.AtMoment("")))
        CargarMomentos(isSse, row.Key)
        chkApplyPost.Checked = s.ApplyPostProcess
        tEffectVsKey.Value = s.EffectLightVsKey
        ' A weather whose sun is black has no proportion to keep: the control does not apply, and the reason is said
        ' where it can be read (a disabled control shows no tooltip): in the weather's tooltip below.
        tEffectVsKey.Enabled = row.EffectFollowsKey
        lblEffectVsKey.Enabled = row.EffectFollowsKey
        Dim sinSol = If(row.EffectFollowsKey, "", vbCrLf & "This time of day has no sun: effects take the weather's own light and 'Effects vs key' does not apply.")
        Dim src = If(row.FromLoadOrder, $"Values: load order (WTHR from {row.WeatherSource}, IMGS from {row.ImageSpaceSource})",
                     "Values: game table (vanilla + DLC)")
        Dim lutInfo = ""
        If Not row.IsSse Then
            Dim lut = row.Fo4ImageSpace.LutPath
            If String.IsNullOrEmpty(lut) Then
                lutInfo = "LUT: none in the record"
            Else
                ' THE post's own answer (SceneTargets.LutVolume, the one EnsureLut uses).
                Select Case SceneTargets.LutVolume(lut).State
                    Case SceneTargets.LutLoad.Loaded : lutInfo = $"LUT: {lut}"
                    Case SceneTargets.LutLoad.NoFile : lutInfo = $"LUT: {lut} not in the data: the game uses its identity LUT"
                    Case SceneTargets.LutLoad.Rejected : lutInfo = $"LUT: {lut} rejected by the game's loader (it reads only uncompressed 24-bit RGB, 256 x 16): the game uses its identity LUT"
                    Case Else : lutInfo = $"LUT: {lut} shorter than what the game's loader reads: undefined in the game, drawn with the identity LUT"
                End Select
            End If
        End If
        ToolTip1.SetToolTip(cmbWeather, "Vanilla weathers of the game (DLC included). The effect shaders' light and the post-process come from the chosen weather and time of day." &
                            vbCrLf & vbCrLf & $"Image space: {row.ImageSpaceEdid} [{row.ImageSpacePlugin} {row.ImageSpaceObjectId:X6}]" &
                            vbCrLf & src & If(lutInfo = "", "", vbCrLf & lutInfo) & sinSol)
        grpImaging.Enabled = Shader_Base_Class.DebugView = ShaderDebugView.None
        _preventchanges = prev
    End Sub

    Private _climas As PreviewImagingRow() = Array.Empty(Of PreviewImagingRow)()
    Private _momentos As String() = Array.Empty(Of String)()

    Private Sub CargarMomentos(isSse As Boolean, key As PreviewImagingKey)
        _momentos = PreviewImagingTable.MomentOrder.Where(Function(m) PreviewImagingTable.Find(isSse, key.AtMoment(m)) IsNot Nothing).ToArray()
        cmbMoment.Items.Clear()
        For Each m In _momentos : cmbMoment.Items.Add(m) : Next
        cmbMoment.SelectedIndex = Array.IndexOf(_momentos, key.Moment)
    End Sub

    ''' <summary>UI -&gt; modelo del grupo: escribe la elección del juego activo y repinta (es un uniform y la
    ''' pasada de post; no toca geometría).</summary>
    Private Sub VolcarImagen(key As PreviewImagingKey)
        Dim isSse = Config_App.Current.Game = Config_App.Game_Enum.Skyrim
        Dim s = Config_App.Current.PreviewImaging(isSse).WithWeather(key)
        s.ApplyPostProcess = chkApplyPost.Checked
        s.EffectLightVsKey = CSng(tEffectVsKey.Value)
        Config_App.Current.SetPreviewImaging(isSse, s)
        CargarImagen()
        SincronizarComboConRig()
        RaiseEvent LightsChanged()
    End Sub

    ''' <summary>El texto de abajo del combo: dice QUE SE VE en la vista elegida. Es la explicacion que
    ''' pidio el usuario, y va al lado del control en vez de escondida en un tooltip porque estas vistas
    ''' se leen mirando el render y el cartel a la vez.</summary>
    Private Sub ActualizarDetalleVistaDebug()
        Dim i = cmbDebugView.SelectedIndex
        lblDebugViewHelp.Text = If(i >= 0 AndAlso i < VistasDebug.Length, VistasDebug(i).Detalle, String.Empty)
    End Sub

    ''' <summary>Un valor fuera del rango del control tira ArgumentOutOfRangeException y DEJA A MEDIAS
    ''' la carga: los controles que vienen despues se quedan con el valor del Designer y el guardado los
    ''' escribe encima de la config del usuario. Es el mismo modo de falla que ya documenta
    ''' Config_Form.Setea_Render_Options con su bandera _cargaCompleta. Acotar es mas barato que un
    ''' Try/Catch mudo, que es lo que escondia el problema alla.</summary>
    Private Shared Function ClampDec(nud As NumericUpDown, v As Decimal) As Decimal
        Return Math.Clamp(v, nud.Minimum, nud.Maximum)
    End Function

    ''' <summary>Repone TODA la pestana Rendering a sus defaults. Es el reemplazo del boton que Wardrobe
    ''' Manager tenia en su pantalla de Settings y que se perdio al migrar la pestana; btnReset, el de la
    ''' otra pestana, no toca nada de esto.
    ''' <para>S5 F4.6: la casilla de segmentos ocultos vuelve a "el usuario no eligio" (Nothing) y manda el default de la app
    ''' (Config_App.DefaultDrawHiddenSegments), igual que la de helper shapes: un literal le impondria a una app el default de otra. rev-98:
    ''' la de la clase de vista del dialogo (la otra clase no se toca).</para>
    ''' </summary>
    Private Sub BtnResetRender_Click(sender As Object, e As EventArgs) Handles btnResetRender.Click
        If MessageBox.Show("Reset every setting on the Rendering tab to its default?",
                           "Rendering", MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return

        Config_App.Current.Setting_RecalculateNormals = True
        Config_App.Current.Setting_TBN = RecalcTBN.DefaultTBNOptions
        Config_App.Current.Setting_GPUSkinning = True
        Config_App.Current.Setting_SingleBoneSkinning = False
        Config_App.SetDrawHiddenSegments(_vistaSegmentos = HiddenSegmentsView.Loose, Nothing)
        ' Vuelve a "el usuario no eligio" ⇒ manda el default de la app. Reponer un literal le
        ' prenderia los helpers a NPC Manager, que es un visor.
        Config_App.Current.Setting_ShowHelperShapes = Nothing
        Config_App.SetRenderEffects(True)
        Config_App.Current.Setting_ShowErrors = True
        Config_App.Current.Setting_ShowWarnings = True
        Config_App.Current.Setting_ShowInfo = True
        Config_App.Current.Settings_Camara = Config_App.Default_CameraSettings
        Dim corte = Config_App.Current.Setting_GlowCutoff
        Config_App.Current.Setting_GlowCutoff = Config_App.Default_GlowCutoff
        Config_App.Current.Settings_RenderGrid = Config_App.Default_RenderGrid_Settings
        Config_App.Current.Setting_RenderFloorColor = Config_App.Default_RenderFloorColor().Name
        Config_App.Current.Setting_RenderGridColor = Config_App.Default_RenderGridColor().Name   ' the one default (Config_Class, Q17)
        Dim isSse = Config_App.Current.Game = Config_App.Game_Enum.Skyrim
        Config_App.Current.SetPreviewImaging(isSse, PreviewImagingSettings.Defaults(isSse))
        ' The moment is part of what a preset is (LightRigPreset.MatchesConfig): the preset combo follows it.
        SincronizarComboConRig()
        ' La vista de depuracion tambien vuelve a su default, que es None. No se toca Config_App porque
        ' esta no se persiste: el default se repone sobre la propiedad misma (ver Shader_Base_Class).
        ' Se escribe ACA y no adentro de `CargarPestanaRender`: ese metodo es modelo -> UI y lo llaman
        ' tambien las aperturas normales del dialogo, donde reponer None borraria la eleccion del usuario
        ' con solo abrir el dialogo por otra cosa.
        Shader_Base_Class.DebugView = ShaderDebugView.None

        _preventchanges = True
        CargarPestanaRender()
        _preventchanges = False
        VolcarRenderEnModelo()
        If corte <> Config_App.Default_GlowCutoff Then RaiseEvent GlowCutoffChanged()
        ' `VolcarRenderEnModelo` levanta RenderSettingsChanged (recarga de geometria) y eso ya repinta,
        ' asi que la vista de depuracion vuelta a None se ve sin un evento extra.
    End Sub

    ''' <summary>Los controles de la grilla no hacen nada con la grilla apagada. Wardrobe Manager tenia
    ''' esto (<c>Update_RenderGrid_Controls</c>) y la migracion se lo comio: quedaban tres controles vivos
    ''' que no cambiaban un pixel. Mismo patron de "control mudo" del chkHiddenSegments.</summary>
    Private Sub ActualizarHabilitadoPiso()
        Dim on_ = chkFloorEnabled.Checked
        lblFloorSize.Enabled = on_ : nudFloorSize.Enabled = on_
        lblFloorStep.Enabled = on_ : nudFloorStep.Enabled = on_
        lblTileColor.Enabled = on_ : cmbTileColor.Enabled = on_
        lblFloorColor.Enabled = on_ : cmbFloorColor.Enabled = on_
    End Sub

    ''' <summary>Con la camara congelada los dos "reset on load" no pueden hacer nada: el freeze los anula.
    ''' Tambien venia de Wardrobe Manager (<c>CheckBoxFreeze_CheckedChanged</c>).</summary>
    Private Sub ActualizarHabilitadoCamara()
        Dim libre = Not chkFreezeCamera.Checked
        chkResetAngles.Enabled = libre
        chkResetZoom.Enabled = libre
    End Sub

    ''' <summary>El receptor de suelo NO PUEDE dibujarse con todas las luces que castean en el horizonte o por debajo (shadows v3 §4.6, el corte es el
    ''' horizonte: AppShadowLaw.GroundLit, el mismo predicado que el render). El preset Dungeon tenia la key a -22,29, o sea que la casilla estaba tildada y
    ''' no pasaba nada, sin una palabra. Se dice en el tooltip de la casilla, que es donde el usuario esta mirando.</summary>
    Private Sub ActualizarAvisoDeSuelo()
        ' EL CORTE SE LEE DEL RENDER, no se transcribe: AppShadowLaw.GroundLit sobre la direccion de la luz (PreviewLight.Direction), la misma ley que decide
        ' el pase de sombra con la direccion del cuadro.

        ' CON LAS LUCES SIGUIENDO A LA CAMARA, ESTE AVISO NO PUEDE PREDECIR NADA — Y NO DEBE GRISAR.
        ' El render no decide con la elevacion del RIG: decide con `_frameLights.KeyDir.Z`, que cuando
        ' `Setting_LightsFollowCamera` esta prendido (el default) es la direccion de la key YA ROTADA POR
        ' LA CAMARA. Son dos cantidades distintas y solo coinciden con la opcion apagada.
        ' Los dos sintomas que provocaba comparar la equivocada:
        '   · preset con la key a 30 grados: casilla habilitada y tildada, el usuario baja la camara, el
        '     KeyDir efectivo cae bajo el corte y el receptor deja de dibujarse sin una palabra.
        '   · preset Dungeon (key a -22 grados): casilla PERMANENTEMENTE gris, aunque orbitando hacia
        '     arriba la key efectiva quede muy por encima del corte y el motor la dibujaria perfecto.
        ' Este dialogo no conoce la camara y no tiene por que conocerla: lo honesto es NO decidir por el
        ' usuario cuando el resultado depende de algo que va a cambiar en cuanto mueva la vista.
        Dim sigueALaCamara = Config_App.Current.Setting_LightsFollowCamera
        ' LA CONDICION ES SOBRE EL CONJUNTO DE CASTERS, no sobre la key. Desde que cualquier luz puede
        ' castear, el receptor se dibuja si AL MENOS UNA de las que castean esta por encima del corte: con
        ' la key rasante y un fill alto hay sombra de piso perfectamente valida, y el cartel decia que no.
        Dim rigActual = Config_App.Current.ActiveLights()
        Dim puede As Boolean = sigueALaCamara
        If Not puede Then
            For i = 0 To PreviewShadowSettings.MaxShadowLights - 1
                Dim l = ShadowMapMath.LuzDelRig(rigActual, i)
                If l.CasteaDeVerdad() AndAlso AppShadowLaw.GroundLit(l.Direction()) Then
                    puede = True
                    Exit For
                End If
            Next
        End If
        ' NINGUNA DE LAS DOS CASILLAS ANUNCIA "(follows the camera)" EN SU TEXTO — decision del usuario: en
        ' el rotulo se lee como una propiedad del receptor de suelo cuando en realidad describe al rig
        ' entero, y encima ensancha el control mas ancho del grupo. Va en el TOOLTIP.
        ' Lo que el tooltip TIENE que explicar: con `Setting_LightsFollowCamera` prendido la casilla del
        ' suelo queda habilitada aunque la elevacion AUTORADA del rig sea baja, porque la direccion efectiva
        ' la decide el arrastre y el corte no se puede evaluar de antemano.
        ' EL ROTULO ES FIJO, "Ground shadow" (decision del usuario 26-oct-2026: la casilla sube a la primera fila del grupo, al lado de
        ' "Cast shadows" y "Lights follow the camera"): su unico dueño es el designer. Lo que antes decia el rotulo largo -por que
        ' esta deshabilitada- lo dice el TOOLTIP, que conserva la explicacion entera.
        If sigueALaCamara Then
            ToolTip1.SetToolTip(chkGroundShadow,
                "The rig follows the camera, so each light's effective elevation depends on where you drag: " &
                "the ground shadow stays available and simply does not draw for a light that ends up at or below the horizon.")
        Else
            ToolTip1.SetToolTip(chkGroundShadow,
                "Draws the shadow of what is shown on the floor plane, inside the floor's square (the Render tab's floor size). " &
                "Needs at least one casting light above the horizon: a light at or below it casts nothing on the floor.")
        End If
        chkGroundShadow.Enabled = puede AndAlso chkShadows.Checked
        ' Y EL CARTEL DE VRAM SE REFRESCA ACA, que es el unico lugar donde se decide `chkGroundShadow.Enabled`
        ' — el factor que DUPLICA la cuenta. Sin esto, mover el slider de elevacion de la ultima luz que
        ' calificaba dejaba el cartel mostrando el doble, sin que nada lo volviera a llamar.
        ActualizarCartelDeVram()
    End Sub

    Private Sub ActualizarHabilitadoWelding()
        Dim on_ = chkWelding.Checked
        rbWeldPosOnly.Enabled = on_
        rbWeldBoth.Enabled = on_
        lblWeldPos.Enabled = on_
        nudWeldPos.Enabled = on_
        lblWeldUv.Enabled = on_
        nudWeldUv.Enabled = on_
    End Sub

    Private Sub AddHandlers()
        AddHandler tbKey.ValueChanged, AddressOf SliderChanged
        AddHandler tbFillL.ValueChanged, AddressOf SliderChanged
        AddHandler tbFillR.ValueChanged, AddressOf SliderChanged
        AddHandler tbBack.ValueChanged, AddressOf SliderChanged
        AddHandler tambient.ValueChanged, AddressOf SliderChanged
        AddHandler tGroundLevel.ValueChanged, AddressOf SliderChanged

        Dim nudChanged As EventHandler = Sub(sender, e) VolcarUIenModelo()

        For Each nud In New TinySliderTextBox() {
            tK_Az, tK_El, tL_Az, tL_El,
            tR_Az, tR_El, tB_Az, tB_El}
            AddHandler nud.ValueChanged, nudChanged
        Next

        AddHandler chkShadows.CheckedChanged, Sub(sender, e)
                                                  ActualizarHabilitadoSombras()
                                                  VolcarSombrasEnModelo()
                                              End Sub
        ' VAN A VolcarUIenModelo (el rig) Y NO A VolcarSombrasEnModelo: el flag vive en el rig. Cruzarlos
        ' escribiria el rig en Setting_PreviewShadows_* y viceversa, y el sintoma seria que la casilla se
        ' olvida al cerrar el dialogo.
        ' EL ORDEN IMPORTA Y ESTABA AL REVES. El cartel de VRAM lee el RIG (con el mismo predicado que el
        ' render) y el habilitado del receptor de suelo, y las dos cosas las actualiza VolcarUIenModelo: si
        ' el cartel corre ANTES, muestra el estado anterior al click. Se veia al apagar la ultima luz que
        ' calificaba para el receptor: el cartel seguia contando dos juegos de mapas y nada lo volvia a
        ' llamar. VolcarUIenModelo primero, cartel despues.
        For Each c In New CheckBox() {chkCastKey, chkCastFillL, chkCastFillR, chkCastBack}
            AddHandler c.CheckedChanged, Sub(sender, e)
                                             VolcarUIenModelo()
                                             ActualizarCartelDeVram()
                                         End Sub
        Next
        ' VAN A VolcarUIenModelo (el RIG), no a VolcarSombrasEnModelo: blandura, oscuridad y receptor de
        ' suelo se mudaron al rig. Cruzarlos escribiria en la estructura equivocada y el sintoma seria que
        ' la perilla se olvida al cerrar el dialogo.
        ' Y por eso mismo tocarlas marca el combo como "Custom" y Apply/Reset las restauran: son parte del
        ' preset. Sacarlas de ahi hace que Reset devuelva las luces y deje la sombra como estaba.
        AddHandler chkGroundShadow.CheckedChanged, Sub(sender, e)
                                                       VolcarUIenModelo()
                                                       ActualizarCartelDeVram()
                                                   End Sub
        AddHandler chkLightsFollowCamera.CheckedChanged, Sub(sender, e)
                                                             If _preventchanges Then Return
                                                             Config_App.Current.Setting_LightsFollowCamera = chkLightsFollowCamera.Checked
                                                             ' Esta casilla cambia CON QUE cantidad decide
                                                             ' el render si dibuja el receptor de suelo, asi
                                                             ' que el aviso de al lado queda obsoleto en el
                                                             ' acto. Sin esto, apagarla dejaba el texto
                                                             ' "follows the camera" y la casilla habilitada
                                                             ' con la key por debajo del corte.
                                                             ActualizarAvisoDeSuelo()
                                                             ' Redibuja: cambia la direccion de las 4 luces
                                                             ' y, con ella, el encuadre del shadow map.
                                                             RaiseEvent LightsChanged()
                                                         End Sub
        AddHandler cmbShadowQuality.SelectedIndexChanged, Sub(sender, e)
                                                              ' Elegir a mano en el combo ES renunciar al
                                                              ' tamano custom: recien ahi se descarta.
                                                              ' Con `_preventchanges` esto viene de la carga,
                                                              ' que no es una eleccion del usuario.
                                                              If Not _preventchanges Then _mapSizeFueraDeLista = 0
                                                              VolcarSombrasEnModelo()
                                                              AcoplarSoftnessConCalidad()
                                                              ActualizarCartelDeVram()
                                                          End Sub
        ' The 16-bit box is live (shadows v3 §10.5 #4): the render reads it (D16 / D32F) and the notice counts its bytes.
        AddHandler chkDepth16.CheckedChanged, Sub(sender, e)
                                                  VolcarSombrasEnModelo()
                                                  ActualizarCartelDeVram()
                                              End Sub
        AddHandler tShadowSoft.ValueChanged, Sub(sender, e) VolcarUIenModelo()
        ' Darkness 0 / above 0 takes every map out / in (AppShadowLaw.ShadowMapsNeeded, ShadowReservedBytes): the memory notice follows it.
        AddHandler tShadowStrength.ValueChanged, Sub(sender, e)
                                                     VolcarUIenModelo()
                                                     ActualizarCartelDeVram()
                                                 End Sub
        AddHandler tShadowBias.ValueChanged, Sub(sender, e) VolcarUIenModelo()

        ' "Show errors" / "Show warnings" / "Show info" (grupo Notices): sólo cambian el aviso del cuadro, así que REPINTAN
        ' (LightsChanged). No van por VolcarRenderEnModelo: ese levanta RenderSettingsChanged, que en los hosts rearma la geometría.
        AddHandler chkShowErrors.CheckedChanged, Sub(sender, e)
                                                     If _preventchanges Then Return
                                                     Config_App.Current.Setting_ShowErrors = chkShowErrors.Checked
                                                     RaiseEvent LightsChanged()
                                                 End Sub
        AddHandler chkShowWarnings.CheckedChanged, Sub(sender, e)
                                                       If _preventchanges Then Return
                                                       Config_App.Current.Setting_ShowWarnings = chkShowWarnings.Checked
                                                       RaiseEvent LightsChanged()
                                                   End Sub
        AddHandler chkShowInfo.CheckedChanged, Sub(sender, e)
                                                   If _preventchanges Then Return
                                                   Config_App.Current.Setting_ShowInfo = chkShowInfo.Checked
                                                   RaiseEvent LightsChanged()
                                               End Sub

        ' «Render effects / art objects»: every open view draws again by itself (Config_App.RenderEffectsChanged); the geometry is the same.
        AddHandler chkRenderEffects.CheckedChanged, Sub(sender, e)
                                                        If Not _preventchanges AndAlso Config_App.ActorEffectsAvailable Then Config_App.SetRenderEffects(chkRenderEffects.Checked)
                                                    End Sub

        ' Pestana Rendering: todo escribe en Config_App al vuelo, igual que las luces.
        For Each c In New CheckBox() {chkRecalcNormals, chkRepairNaN, chkNormalize, chkDeterministic,
                                      chkSmoothSeams, chkIgnoreAuthored, chkGpuSkinning, chkSingleBone, chkHiddenSegments, chkShowHelperShapes,
                                      chkResetAngles, chkResetZoom}
            AddHandler c.CheckedChanged, Sub(sender, e) VolcarRenderEnModelo()
        Next
        AddHandler chkFloorEnabled.CheckedChanged, Sub(sender, e)
                                                       ActualizarHabilitadoPiso()
                                                       VolcarRenderEnModelo()
                                                   End Sub
        AddHandler chkFreezeCamera.CheckedChanged, Sub(sender, e)
                                                       ActualizarHabilitadoCamara()
                                                       VolcarRenderEnModelo()
                                                   End Sub
        ' El deslizante escribe enteros: mientras se arrastra pasa por valores partidos, y sólo un entero nuevo encuadra. Con la cámara congelada sigue habilitado: guarda el valor y la vista no se mueve.
        AddHandler tGlowCutoff.ValueChanged, Sub(sender, e)
                                                 Dim corte = CInt(Math.Round(tGlowCutoff.Value))
                                                 If _preventchanges OrElse corte = Config_App.Current.Setting_GlowCutoff Then Return
                                                 Config_App.Current.Setting_GlowCutoff = corte
                                                 RaiseEvent GlowCutoffChanged()
                                             End Sub
        AddHandler tGlowCutoff.DragEnded, Sub(sender, e) tGlowCutoff.Value = Config_App.Current.Setting_GlowCutoff
        AddHandler chkWelding.CheckedChanged, Sub(sender, e)
                                                  ActualizarHabilitadoWelding()
                                                  VolcarRenderEnModelo()
                                              End Sub
        ' Un click en un par de radios levanta CheckedChanged en LOS DOS (el que se prende y el que se
        ' apaga). Sin este filtro cada cambio de modo de welding costaba dos recargas de geometria.
        For Each r In New RadioButton() {rbWeldPosOnly, rbWeldBoth}
            AddHandler r.CheckedChanged, Sub(sender, e)
                                             If DirectCast(sender, RadioButton).Checked Then VolcarRenderEnModelo()
                                         End Sub
        Next
        ' LOS CUATRO DE TBN VAN CON DEMORA; LOS DOS DEL PISO, AL TOQUE. No es lo mismo:
        ' `AjustesDeGeometria` INCLUYE `.Tbn`, asi que cualquier cambio en seam angle o en los epsilons
        ' marca `RenderDirtyFlags.Force` = Clean + esqueleto + LoadShapesParallel + TBN + welding + morphs
        ' + subida a GPU. Y los tres epsilons tienen `DecimalPlaces = 12`: escribir "0,000000000005" a mano
        ' son ~14 `ValueChanged`, o sea ~14 RECARGAS COMPLETAS del proyecto en pantalla encoladas mientras
        ' el usuario todavia esta tipeando. Cada flechita del seam angle, una mas.
        ' Es el mismo caso por el que camara y grilla salieron de `AjustesDeGeometria`: tipear "500" en el
        ' tamano del piso costaba TRES recargas completas de un NPC con outfit. ⚠️ Estos campos no tienen
        ' boton explicito de aplicar —WM tenia uno ("Apply to rendered project") y se perdio al mudar la
        ' pestana a este dialogo compartido—, asi que la demora es lo unico que los contiene.
        For Each nud In New NumericUpDown() {nudSeamAngle, nudWeldPos, nudWeldUv, nudEpsPos}
            AddHandler nud.ValueChanged, Sub(sender, e)
                                             If _preventchanges OrElse _cerrando Then Return
                                             ' Reiniciar la cuenta en cada tecla: se aplica cuando el
                                             ' usuario PARA, no mientras escribe.
                                             _demoraTbn.Stop()
                                             _demoraTbn.Start()
                                         End Sub
        Next
        For Each nud In New NumericUpDown() {nudFloorSize, nudFloorStep}
            AddHandler nud.ValueChanged, Sub(sender, e) VolcarRenderEnModelo()
        Next
        AddHandler cmbTileColor.SelectedIndexChanged, Sub(sender, e) VolcarRenderEnModelo()
        AddHandler cmbFloorColor.SelectedIndexChanged, Sub(sender, e) VolcarRenderEnModelo()

        ' ⛔ NO VA POR `VolcarRenderEnModelo`, Y NO ES UN DESCUIDO. Ese metodo termina levantando
        ' `RenderSettingsChanged`, que en los tres hosts significa RECARGAR la geometria
        ' (`ApplyRenderSettingsFromConfig`, y en Nif Explorer ademas `RenderShapes`). La vista de
        ' depuracion es UN UNIFORM: no toca normales, ni welding, ni skinning, ni un solo vertice. Pasarla
        ' por ahi costaba una recarga completa del proyecto en pantalla por cada cambio del combo, para
        ' que despues el frame subiera un float distinto. Levanta `LightsChanged`, que es exactamente
        ' "repinta", que es todo lo que hace falta.
        ' Y por lo mismo NO se escribe en Config_App: no se persiste (ver Shader_Base_Class.DebugView).
        AddHandler cmbDebugView.SelectedIndexChanged, Sub(sender, e)
                                                         ActualizarDetalleVistaDebug()
                                                         If _preventchanges Then Return
                                                         Dim i = cmbDebugView.SelectedIndex
                                                         If i < 0 OrElse i >= VistasDebug.Length Then Return
                                                         Shader_Base_Class.DebugView = VistasDebug(i).Vista
                                                         grpImaging.Enabled = Shader_Base_Class.DebugView = ShaderDebugView.None
                                                         RaiseEvent LightsChanged()
                                                     End Sub

        AddHandler cmbWeather.SelectedIndexChanged, Sub(sender, e)
                                                       If _preventchanges OrElse cmbWeather.SelectedIndex < 0 Then Return
                                                       Dim w = _climas(cmbWeather.SelectedIndex).Key
                                                       Dim isSse = Config_App.Current.Game = Config_App.Game_Enum.Skyrim
                                                       ' Same moment if the new weather has it, else its first.
                                                       Dim cur = Config_App.Current.PreviewImaging(isSse).Moment
                                                       Dim m = If(PreviewImagingTable.Find(isSse, w.AtMoment(cur)) IsNot Nothing, cur,
                                                                  PreviewImagingTable.MomentOrder.First(Function(x) PreviewImagingTable.Find(isSse, w.AtMoment(x)) IsNot Nothing))
                                                       VolcarImagen(w.AtMoment(m))
                                                   End Sub
        AddHandler cmbMoment.SelectedIndexChanged, Sub(sender, e)
                                                      If _preventchanges OrElse cmbMoment.SelectedIndex < 0 OrElse cmbWeather.SelectedIndex < 0 Then Return
                                                      VolcarImagen(_climas(cmbWeather.SelectedIndex).Key.AtMoment(_momentos(cmbMoment.SelectedIndex)))
                                                  End Sub
        AddHandler chkApplyPost.CheckedChanged, Sub(sender, e)
                                                    If _preventchanges OrElse cmbWeather.SelectedIndex < 0 OrElse cmbMoment.SelectedIndex < 0 Then Return
                                                    VolcarImagen(_climas(cmbWeather.SelectedIndex).Key.AtMoment(_momentos(cmbMoment.SelectedIndex)))
                                                End Sub
        ' The share only writes its field and repaints: dragging fires ValueChanged on every mouse move, and
        ' VolcarImagen rebuilds both combos and reads the LUT.
        AddHandler tEffectVsKey.ValueChanged, Sub(sender, e)
                                                  If _preventchanges Then Return
                                                  Dim isSse = Config_App.Current.Game = Config_App.Game_Enum.Skyrim
                                                  Dim s = Config_App.Current.PreviewImaging(isSse)
                                                  s.EffectLightVsKey = CSng(tEffectVsKey.Value)
                                                  Config_App.Current.SetPreviewImaging(isSse, s)
                                                  RaiseEvent LightsChanged()
                                              End Sub

        AddHandler cmbBackground.SelectedIndexChanged, AddressOf BackgroundChanged
        AddHandler tBackFade.ValueChanged, AddressOf BackgroundFadeChanged
        AddHandler chkBackDirectional.CheckedChanged, AddressOf BackgroundFadeChanged
        AddHandler cmbPreset.SelectedIndexChanged, Sub(sender, e) ActualizarTooltipPreset()

        For Each b In New Button() {btnAmbSky, btnAmbGround, btnKeyColor, btnFillLColor, btnFillRColor, btnBackColor}
            AddHandler b.Click, AddressOf PickColor
        Next
    End Sub

    Private Sub PickColor(sender As Object, e As EventArgs)
        Dim b = CType(sender, Button)
        Using dlg As New ColorDialog() With {.Color = b.BackColor, .FullOpen = True, .AnyColor = True}
            If dlg.ShowDialog(Me) = DialogResult.OK Then
                b.BackColor = dlg.Color
                VolcarUIenModelo()
            End If
        End Using
    End Sub

    Private Sub BackgroundChanged(sender As Object, e As EventArgs)
        If _preventchanges = False Then
            Config_App.Current.Setting_BackColorName = cmbBackground.SelectedColor.Name
            RaiseEvent LightsChanged()
        End If
    End Sub

    ''' <summary>El fade radial del fondo. Mismo camino que el color contra el que opera: escribe el
    ''' config y levanta <c>LightsChanged</c> para que el preview repinte en vivo mientras se arrastra.
    ''' No pasa por <c>VolcarUIenModelo</c> a proposito — no es parte del rig de luces y volcarlo ahi
    ''' marcaria el combo de presets como "Custom" sin que se haya tocado una luz.</summary>
    Private Sub BackgroundFadeChanged(sender As Object, e As EventArgs)
        If _preventchanges = False Then
            Config_App.Current.Setting_BackFade = CInt(Math.Round(tBackFade.Value))
            Config_App.Current.Setting_BackFadeDirectional = chkBackDirectional.Checked
            RaiseEvent LightsChanged()
        End If
    End Sub

    Private Sub SliderChanged(sender As Object, e As EventArgs)
        VolcarUIenModelo()
    End Sub

    Private _preventchanges As Boolean = False

    ' ====== Transferencia UI -> Modelo ======
    Private Sub VolcarUIenModelo()
        If _preventchanges Then Return

        ' El rig vivo entra como referencia para que los angulos sobrevivan al redondeo del NUD.
        Dim ant = Config_App.Current.ActiveLights()
        Dim rig As New PreviewLightRig With {
            .KeyLight = LeerLuz(tbKey, btnKeyColor, tK_Az, tK_El, chkCastKey, ant.KeyLight),
            .FillLeft = LeerLuz(tbFillL, btnFillLColor, tL_Az, tL_El, chkCastFillL, ant.FillLeft),
            .FillRight = LeerLuz(tbFillR, btnFillRColor, tR_Az, tR_El, chkCastFillR, ant.FillRight),
            .BackLight = LeerLuz(tbBack, btnBackColor, tB_Az, tB_El, chkCastBack, ant.BackLight),
            .AmbientIntensity = CSng(tambient.Value),
            .AmbientGroundLevel = CSng(tGroundLevel.Value),
            .AmbientSkyColor = RigColor.FromColor(btnAmbSky.BackColor),
            .AmbientGroundColor = RigColor.FromColor(btnAmbGround.BackColor),
            .ShadowSoftnessTexels = CSng(tShadowSoft.Value),
            .ShadowDarkness = CSng(tShadowStrength.Value),
            .ShadowBiasSeparation = CSng(tShadowBias.Value),
            .ShadowOnGround = chkGroundShadow.Checked}

        Config_App.Current.SetActiveLights(rig)
        ' Mover la elevacion de la key puede habilitar o deshabilitar el receptor de suelo.
        ActualizarAvisoDeSuelo()
        SincronizarComboConRig()
        RaiseEvent LightsChanged()
    End Sub

    ' ====== Sombras (UI <-> Config_App.Setting_PreviewShadows_*) ======

    ''' <summary>Los tres tamanos de mapa que ofrece la UI. El valor es el LADO en texeles; el texto dice
    ''' cuanto cuesta, que es lo que el usuario necesita para elegir.</summary>
    Private Shared ReadOnly ShadowQualities As (Label As String, Size As Integer)() = {
        ("Low (1024)", 1024), ("Medium (2048)", 2048), ("High (4096)", 4096)}

    Private Sub CargarCalidadSombra(mapSize As Integer)
        If cmbShadowQuality.Items.Count = 0 Then
            For Each q In ShadowQualities
                cmbShadowQuality.Items.Add(q.Label)
            Next
        End If
        Dim idx = Array.FindIndex(ShadowQualities, Function(q) q.Size = mapSize)
        ' ⛔ UN TAMANO FUERA DE LA LISTA NO SE PISA EN SILENCIO. `VolcarSombrasEnModelo` es el handler de
        ' TODAS las perillas de sombra (la casilla, el suelo, suavidad, intensidad), asi que escribir
        ' `sh.MapSize` desde el combo en cada pasada le borra la calidad a un usuario con un MapSize fuera de la lista (256 o 512:
        ' Sanitized() los permite y hay un gate que lo prueba; 8192 ya no, PreviewShadowSettings.MaxMapSize) apenas mueve el slider de Darkness,
        ' sin haber tocado la calidad.
        ' Se recuerda el valor original y se sigue escribiendo ESE hasta que el usuario cambie el combo a
        ' proposito. El combo, mientras tanto, muestra el mas cercano para no mentir.
        _mapSizeFueraDeLista = 0
        If idx < 0 Then
            _mapSizeFueraDeLista = mapSize
            idx = 0
            Dim best = Integer.MaxValue
            For i = 0 To ShadowQualities.Length - 1
                Dim d = Math.Abs(ShadowQualities(i).Size - mapSize)
                If d < best Then best = d : idx = i
            Next
        End If
        cmbShadowQuality.SelectedIndex = idx
    End Sub

    ''' <summary>The dialog is for the active game (its title says which).</summary>
    Private Shared Function EsSkyrim() As Boolean
        Return Config_App.Current.Game = Config_App.Game_Enum.Skyrim
    End Function

    ''' <summary>THE RANGES AND THE HELPS OF THE SHADOW CONTROLS (shadows v3 §10.5; the same in both games: one visibility pass, AppShadowGlsl): Softness from the
    ''' floor of the map side <paramref name="mapSize"/> (PreviewLightRig.ShadowSoftnessFloor, §5.3) to PreviewShadowSettings.MaxPcfRadius; Bias 0 ..
    ''' PreviewLightRig.MaxShadowBias (§6.6); the texts in English (§5.3, §6.5, §6.6, §4.5).</summary>
    Private Sub PonerAyudasDeSombra(mapSize As Integer)
        tShadowSoft.Minimum = PreviewLightRig.ShadowSoftnessFloor(mapSize)
        tShadowSoft.Maximum = PreviewShadowSettings.MaxPcfRadius
        tShadowBias.Minimum = 0.0
        tShadowBias.Maximum = PreviewLightRig.MaxShadowBias
        ToolTip1.SetToolTip(tShadowSoft, "Width of the shadow's soft edge in game units, the same on any subject. 2.00 (default) is the edge Fallout 4 draws on a character today; " &
                            "4.00 doubles it. The minimum is the finest edge the shadow quality can draw; low values draw a stepped edge.")
        ToolTip1.SetToolTip(tShadowStrength, "How much of the light the shadow takes away: 1.00 = all of it; 0 = none, and no shadow map is drawn.")
        ToolTip1.SetToolTip(tShadowBias, "0 keeps the shadow attached to what casts it; 1.00 detaches it as far as Skyrim's own sun shadow does " &
                            $"({AppShadowLaw.BiasSeparationMax.ToString("0.##", Globalization.CultureInfo.InvariantCulture)} units along the light); no value adds self-shadowing specks.")
        ToolTip1.SetToolTip(cmbShadowQuality, "The side of each light's shadow map, framed on what casts or receives shadow. A larger map draws a finer edge; at a low Softness every " &
                            "quality draws a stepped edge.")
        ToolTip1.SetToolTip(chkDepth16, "16-bit depth (on) or 32-bit float depth (off) for the shadow maps. 32-bit float holds the depth far more finely and takes twice the video memory.")
    End Sub

    ''' <summary>THE COUPLING OF SOFTNESS WITH THE QUALITY (shadows v3 §5.3 "Acople con la calidad", rev-t32): the knob's minimum follows the floor of the side the
    ''' combo now holds; a value below it is raised to it (the knob's own clamp, which writes the rig) and the dialog says so - the finest edge the quality can
    ''' draw (every size: user decision 30-nov on rev-f51, veredicto F0 r2 adenda 15 (A)). Raising the quality leaves the value as
    ''' it is. The group has no free line (its height is the user's decision of 26-oct-2026, LightRigForm.Designer): the notice shows as a balloon under the
    ''' Softness knob and stays at the head of its tooltip (<see cref="SoftnessRaiseNotice"/>) until the next change of quality.</summary>
    Private Sub AcoplarSoftnessConCalidad()
        If _preventchanges Then Return
        Dim lado = Config_App.Current.ActiveShadows().Sanitized().MapSize
        Dim antes = tShadowSoft.Value
        PonerAyudasDeSombra(lado)
        _avisoSoftness = ""
        If tShadowSoft.Value > antes Then
            Dim v = tShadowSoft.Value.ToString("0.00", Globalization.CultureInfo.InvariantCulture)
            _avisoSoftness = $"Softness raised to {v}: the finest edge this quality can draw."
            ToolTip1.SetToolTip(tShadowSoft, _avisoSoftness & " " & ToolTip1.GetToolTip(tShadowSoft))
            If tShadowSoft.Visible Then ToolTip1.Show(_avisoSoftness, tShadowSoft, 0, tShadowSoft.Height, 6000)
        End If
    End Sub

#If DEBUG Then
    ''' <summary>GATE ONLY (ShadowGate --rig-window [sizes]): the memory notice recomputed on the settings as they are now (ActualizarCartelDeVram).</summary>
    Friend Sub GateRecargarCartel()
        ActualizarCartelDeVram()
    End Sub
#End If

    ''' <summary>The notice of the last coupling that raised Softness ("" = none since the load or the last change of quality): the gate --rig-window reads it.</summary>
    Friend ReadOnly Property SoftnessRaiseNotice As String
        Get
            Return _avisoSoftness
        End Get
    End Property
    Private _avisoSoftness As String = ""

    ''' <summary>THE FIRST ROW OF THE SHADOWS GROUP (user decision 26-oct-2026): its three boxes justified on the dialog's grid, from
    ''' chkShadows' left (x = 11) to the sliders' right edge (tShadowSoft.Right, x = 407) - the first at the left, the last ending at
    ''' the right, the middle one centred in the space between them (equal gaps; an odd remainder puts its one pixel on the right).
    ''' From each box's preferred (AutoSize) width, so the row holds at any DPI and font.</summary>
    Private Sub AlinearFilaDeSombras()
        Dim w1 = chkShadows.PreferredSize.Width, w2 = chkLightsFollowCamera.PreferredSize.Width, w3 = chkGroundShadow.PreferredSize.Width
        Dim izq = chkShadows.Left, der = tShadowSoft.Right
        chkGroundShadow.Left = der - w3
        chkLightsFollowCamera.Left = izq + w1 + (der - w3 - (izq + w1) - w2) \ 2
    End Sub

    ''' <summary>Con las sombras apagadas, sus perillas no hacen nada: deshabilitarlas evita que alguien
    ''' mueva Softness diez minutos preguntandose por que no pasa nada.</summary>
    Private Sub ActualizarHabilitadoSombras()
        Dim on_ = chkShadows.Checked
        chkCastKey.Enabled = on_
        chkCastFillL.Enabled = on_
        chkCastFillR.Enabled = on_
        chkCastBack.Enabled = on_
        ActualizarCartelDeVram()
        lblShadowQuality.Enabled = on_
        cmbShadowQuality.Enabled = on_
        chkDepth16.Enabled = on_
        lblShadowSoft.Enabled = on_
        tShadowSoft.Enabled = on_
        lblShadowStrength.Enabled = on_
        tShadowStrength.Enabled = on_
        lblShadowBias.Enabled = on_
        tShadowBias.Enabled = on_
        ' El receptor de suelo tiene ADEMAS su propia condicion (elevacion de la key). Una sola fuente.
        ActualizarAvisoDeSuelo()
    End Sub

    ''' <summary>Dice cuantos mapas y cuanta VRAM cuesta la configuracion actual. NO es un tope: no hay
    ''' tope, las cuatro luces pueden castear. Es la alternativa honesta a un cap mudo — quien decide los
    ''' bytes es el usuario, y para decidir necesita el numero.
    ''' <para>La cuenta es la de la reserva del render (AppShadowLaw.ShadowReservedBytes): lado^2 x los bytes del formato (2 en D16; 4 en D32F, adenda 11
    ''' rev-f39) x una capa por luz que castea, y otra tanta si el receptor de suelo esta activo. ⛔ El receptor de suelo
    ''' TIENE que entrar en la cuenta: decir la mitad de un costo es peor que no decirlo.</para></summary>
    Private Sub ActualizarCartelDeVram()
        ' CUENTA CON EL MISMO PREDICADO QUE EL RENDER, no las casillas tildadas. `SlotsDeSombra` reparte
        ' capas con `CasteaDeVerdad()`, que descarta la luz que no APORTA luz (Strength 0 o color negro):
        ' una luz tildada y apagada no reserva un byte. Contando `Checked` el cartel cobra VRAM que la GPU no
        ' reserva — un error "del lado seguro", pero este cartel afirma ser LA cuenta, y una cuenta que sobra
        ' no es la cuenta.
        Dim rigActual = Config_App.Current.ActiveLights()
        Dim n = AppShadowLaw.CastingLights(rigActual)
        ' EL NUMERO VA EN EL TITULO DEL GROUPBOX, no en una etiqueta adentro. Estuvo como `lblShadowVram`
        ' a la derecha de la fila de calidad y se PISABA con la casilla de 16 bits: la etiqueta es AutoSize
        ' y crece hacia la derecha ("128 MB" son ~50 px desde x=317) justo encima del control que arranca en
        ' x=350. El titulo no compite con nada, se lee sin buscarlo, y de paso el costo queda al lado del
        ' nombre de la feature que lo causa.
        If Not chkShadows.Checked OrElse n = 0 Then
            grpShadows.Text = "Shadows"
            Exit Sub
        End If
        Dim sh = Config_App.Current.ActiveShadows().Sanitized()
        ' THE SAME COUNT AS THE RENDER'S RESERVATION, from its one owner (AppShadowLaw.ShadowReservedBytes, shadows v3 §10.5 #8): one layer of M x M per casting
        ' light in the selector's format, and one more per light for the ground catcher when it is on; nothing with Darkness 0.
        Dim conSuelo As Boolean = chkGroundShadow.Checked AndAlso chkGroundShadow.Enabled
        Dim bytes = AppShadowLaw.ShadowReservedBytes(sh, rigActual, conSuelo)
        If bytes = 0L Then
            grpShadows.Text = "Shadows"
            Exit Sub
        End If
        Dim mb As Double = bytes / (1024.0 * 1024.0)
        ' The map's format (AppShadowLaw.FloatDepth, ShadowMapTarget.MapFormat): D16 or D32F (adenda 11 rev-f39; adenda 13 rev-f45 names it).
        Dim formato = If(sh.Depth16, "16-bit", "32-bit float")
        grpShadows.Text = $"Shadows ({mb:0} MB)"
        ' shadows v3 §10.5 #8: apart from the maps, the screen-sized targets of the shadow at the active view's size, when the host told it (ActiveViewSize):
        ' the visibility target (ShadowVisibilityTarget.BytesPerPixel) and, on Skyrim SE, the AO blur's intermediate (AppAoBlurLaw.IntermediateBytesPerPixel)
        Dim pantalla = ""
        If Not ActiveViewSize.IsEmpty Then
            Dim px = CLng(ActiveViewSize.Width) * CLng(ActiveViewSize.Height)
            Dim vis = px * ShadowVisibilityTarget.BytesPerPixel / (1024.0 * 1024.0)
            pantalla = $" At the view's {ActiveViewSize.Width}x{ActiveViewSize.Height}, apart: the shadow visibility target, {vis:0.0} MB (16-bit RGBA)" &
                       If(EsSkyrim(), $", and the AO blur's intermediate, {px * AppAoBlurLaw.IntermediateBytesPerPixel / (1024.0 * 1024.0):0.0} MB (16-bit).", ".")
        End If
        ToolTip1.SetToolTip(grpShadows,
            $"{n} shadow map layer(s) of {sh.MapSize}x{sh.MapSize} at {formato} depth, one for each casting light" &
            If(conSuelo, $"; plus {n} more for the ground catcher.", ".") & pantalla)
    End Sub

    ''' <summary>The size of the host's active view (shadows v3 §10.5 #8): set by the host before ShowDialog; Size.Empty = unknown, and the memory notice's line of
    ''' the screen-sized targets is not written.</summary>
    Public Property ActiveViewSize As Drawing.Size
        Get
            Return _activeViewSize
        End Get
        Set(value As Drawing.Size)
            _activeViewSize = value
            ActualizarCartelDeVram()
        End Set
    End Property
    Private _activeViewSize As Drawing.Size = Drawing.Size.Empty

    ''' <summary>MapSize del config cuando NO esta entre las opciones del combo (0 = esta en la lista).
    ''' Ver el comentario de la carga: sin esto, mover cualquier otra perilla de sombra lo pisaba.</summary>
    Private _mapSizeFueraDeLista As Integer = 0

    Private Sub VolcarSombrasEnModelo()
        If _preventchanges Then Return
        Dim sh = Config_App.Current.ActiveShadows().Sanitized()
        sh.Enabled = chkShadows.Checked
        ' The 16-bit box is live (shadows v3 §10.5 #4): D16 checked, D32F unchecked (AppShadowLaw.FloatDepth).
        sh.Depth16 = chkDepth16.Checked
        If _mapSizeFueraDeLista > 0 Then
            ' El usuario tiene un tamano propio y todavia no eligio uno de la lista: se conserva.
            sh.MapSize = _mapSizeFueraDeLista
        ElseIf cmbShadowQuality.SelectedIndex >= 0 Then
            sh.MapSize = ShadowQualities(cmbShadowQuality.SelectedIndex).Size
        End If
        Config_App.Current.SetActiveShadows(sh)
        RaiseEvent LightsChanged()
    End Sub

    ''' <summary>UI -> modelo de la pestana Rendering. Escribe en Config_App (la libreria) y avisa con
    ''' <see cref="RenderSettingsChanged"/>, que es un evento DISTINTO de LightsChanged: cambiar el
    ''' welding o el recalculo de normales invalida la geometria subida a la GPU, no alcanza con
    ''' repintar.</summary>
    Private Sub VolcarRenderEnModelo()
        If _preventchanges Then Return

        Dim tbn = Config_App.Current.Setting_TBN
        tbn.RepairNaNs = chkRepairNaN.Checked
        tbn.NormalizeOutputs = chkNormalize.Checked
        tbn.DeterministicOnCollapse = chkDeterministic.Checked
        tbn.SmoothSeamNormals = chkSmoothSeams.Checked
        tbn.IgnoreAuthoredRestrictions = chkIgnoreAuthored.Checked
        tbn.SmoothSeamNormalsAngle = CDbl(nudSeamAngle.Value)
        tbn.EnableWelding = chkWelding.Checked
        tbn.WeldByPositionOnly = rbWeldPosOnly.Checked
        tbn.WeldPosEpsilon = CDbl(nudWeldPos.Value)
        tbn.WeldUVEpsilon = CDbl(nudWeldUv.Value)
        tbn.EpsilonPos = CDbl(nudEpsPos.Value)
        Config_App.Current.Setting_TBN = tbn

        Config_App.Current.Setting_RecalculateNormals = chkRecalcNormals.Checked
        Config_App.Current.Setting_GPUSkinning = chkGpuSkinning.Checked
        If Config_App.SingleBoneViewAvailable Then Config_App.Current.Setting_SingleBoneSkinning = chkSingleBone.Checked
        ' S5 F4.6 (P-S5-9: se recuerda lo que el usuario ELIGE): solo si cambio, como la de helper shapes - escribirla siempre convertiria
        ' "no eligio" en "eligio" con abrir el dialogo por otra opcion, y el default de la app ya no le llegaria.
        If chkHiddenSegments.Checked <> Config_App.DrawHiddenSegmentsEfectivo(_vistaSegmentos = HiddenSegmentsView.Loose) Then
            Config_App.SetDrawHiddenSegments(_vistaSegmentos = HiddenSegmentsView.Loose, chkHiddenSegments.Checked)
        End If
        ' Solo si CAMBIO: escribirla incondicionalmente convertiria "no eligio" en "eligio" con
        ' solo abrir el dialogo por otra opcion y dar OK, y a partir de ahi un cambio del default por
        ' app ya no le llegaria nunca.
        If chkShowHelperShapes.Checked <> Config_App.ShowHelperShapesEfectivo() Then
            Config_App.Current.Setting_ShowHelperShapes = chkShowHelperShapes.Checked
        End If

        Config_App.Current.Settings_Camara = New Config_App.CameraSettings With {
            .ResetAngles = chkResetAngles.Checked,
            .ResetZoom = chkResetZoom.Checked,
            .FreezeCamera = chkFreezeCamera.Checked}

        Config_App.Current.Settings_RenderGrid = New Config_App.RenderGridSettings With {
            .Enabled = chkFloorEnabled.Checked,
            .Size = CSng(nudFloorSize.Value),
            .StepSize = CSng(nudFloorStep.Value)}
        Config_App.Current.Setting_RenderFloorColor = cmbTileColor.SelectedColor.Name
        Config_App.Current.Setting_RenderGridColor = cmbFloorColor.SelectedColor.Name

        RaiseEvent RenderSettingsChanged()
    End Sub

    ''' <summary>Carga un angulo en su NUD y DEJA ANOTADO lo que quedo mostrando, en el Tag. Ver
    ''' <see cref="AnguloDesdeNud"/>: esa anotacion es la que distingue "el control redondeo" de "el
    ''' usuario escribio".
    ''' <para>Migrado de <c>NumericUpDown</c> a <see cref="TinySliderTextBox"/>: el control nuevo expone
    ''' <c>Value</c> como Double, no como Decimal, asi que la anotacion del Tag pasa a ser Double. La
    ''' comparacion sigue siendo por IGUALDAD EXACTA y eso sigue siendo correcto — se compara contra el
    ''' valor que este mismo metodo escribio, no contra una cuenta.</para></summary>
    Private Shared Sub CargarAngulo(nud As TinySliderTextBox, grados As Single)
        nud.Value = Math.Clamp(CDbl(grados), nud.Minimum, nud.Maximum)
        nud.Tag = nud.Value
    End Sub

    ''' <summary>Devuelve el angulo que muestra el control, PERO conserva el del modelo si el control
    ''' no puede distinguirlos.
    ''' <para>Los NUD muestran 1 decimal y los presets llevan 5, porque a 2 decimales el error de
    ''' direccion ya voltea ~340 px de 648.000 (medido; ver PreviewLightRig). <c>ValidateEditText</c>
    ''' re-parsea el texto MOSTRADO al perder el foco, asi que con solo TABULAR por el campo el rig se
    ''' reescribia cuantizado a 0,1 grados y el preset dejaba de coincidir consigo mismo: el combo se
    ''' iba a "Custom" y el render cambiaba, sin que el usuario tocara nada.</para>
    ''' <para>La alternativa —mostrar 5 decimales— hace una UI ilegible para ganar una precision que
    ''' nadie va a tipear. Si lo que el control muestra sigue siendo el redondeo del valor vivo,
    ''' entonces el usuario NO lo cambio y el modelo manda.</para></summary>
    Private Shared Function AnguloDesdeNud(nud As TinySliderTextBox, actual As Single) As Single
        ' LA COMPARACION ES CONTRA LO QUE SE CARGO, NO CONTRA UNA TOLERANCIA. La primera version
        ' conservaba el valor del modelo cuando distaba menos de medio paso de pantalla (0,05 grados) del
        ' mostrado — y eso descarta en silencio una edicion TIPEADA adentro de esa banda: el usuario
        ' escribe 41,45 sobre un modelo de 41,42367, el NUD queda mostrando 41,5 y el modelo no se entera.
        ' Con el valor cargado anotado en el Tag la pregunta se contesta exacta: si el control muestra
        ' todavia lo que se le puso, nadie lo toco.
        If TypeOf nud.Tag Is Double AndAlso DirectCast(nud.Tag, Double) = nud.Value Then Return actual
        ' LA ANOTACION SE ANULA APENAS EL CONTROL SE MOVIO UNA VEZ. Sin esto la condicion de arriba deja
        ' de significar "nadie lo toco" y pasa a significar "justo ahora muestra lo que se cargo", que no es
        ' lo mismo: con Increment = 5, subir una flecha y bajarla vuelve EXACTAMENTE al valor cargado (es
        ' aritmetica Decimal, no hay error), el Tag matchea de nuevo y el modelo se queda con el angulo
        ' nudgeado mientras el NUD muestra el original. Tres estados en desacuerdo —control, modelo y combo
        ' de presets— y ninguna forma de volver. (Con TinySliderTextBox el paso es
        ' `SmallChange`/`LargeChange`; el razonamiento no depende de cual sea.)
        nud.Tag = Nothing
        Return CSng(nud.Value)
    End Function

    Private Shared Function LeerLuz(strength As TinySliderTextBox, swatch As Button,
                                    azimuth As TinySliderTextBox, elevation As TinySliderTextBox,
                                    castea As CheckBox, actual As PreviewLight) As PreviewLight
        ' Todos los campos por el ctor: sin `With { }` que complete a medias. Ver su doc — asi se olvido
        ' un CastsShadow en el arnes y todos sus A/B de sombra pasaron a medir cero.
        Return New PreviewLight(CSng(strength.Value),
                                azimuthDeg:=AnguloDesdeNud(azimuth, actual.AzimuthDeg),
                                elevationDeg:=AnguloDesdeNud(elevation, actual.ElevationDeg),
                                color:=RigColor.FromColor(swatch.BackColor),
                                castsShadow:=castea.Checked)
    End Function

    ''' <summary>Carga un rig completo en la UI sin disparar un evento por control (un solo
    ''' <see cref="LightsChanged"/> al final).</summary>
    Private Sub AplicarRig(rig As PreviewLightRig)
        _preventchanges = True
        Config_App.Current.SetActiveLights(rig)
        CargarValoresIniciales()
        _preventchanges = False
        VolcarUIenModelo()
    End Sub

    Private Sub BtnApplyPreset_Click(sender As Object, e As EventArgs) Handles btnApplyPreset.Click
        If cmbPreset.SelectedIndex < 0 OrElse cmbPreset.SelectedIndex >= _presets.Length Then Return   ' "Custom"
        _presets(cmbPreset.SelectedIndex).ApplyTo(Config_App.Current)
        AplicarRig(Config_App.Current.ActiveLights())
        CargarImagen()
    End Sub

    Private Sub BtnReset_Click(sender As Object, e As EventArgs) Handles btnReset.Click
        ' Reset = PreviewLightRig.Defaults() (hoy el preset "Portrait" — se busca por nombre alla, no se
        ' nombra aca) + background al default del config (DarkGray). CargarValoresIniciales recarga el combo
        ' de background desde Setting_BackColor; el VolcarUIenModelo final refresca el preview.
        Config_App.Current.Setting_BackColorName = Color.DarkGray.Name
        ' El fondo vuelve con el color: dejarlo afuera haria que Reset devolviera el color pero no el
        ' degradado, que es lo que el usuario ve.
        ' ⛔ DE LOS DEFAULTS DECLARADOS EN Config_App, NO DE LITERALES — misma ley que el anclaje de abajo.
        ' Escribir 0 y False aca haria que Reset contradiga al default; ya paso: el fade nacio en 0 y hoy
        ' su default es 50, y un literal habria dejado a Reset devolviendo el fondo plano para siempre.
        Dim defaults As New Config_App()
        Config_App.Current.Setting_BackFade = defaults.Setting_BackFade
        Config_App.Current.Setting_BackFadeDirectional = defaults.Setting_BackFadeDirectional
        ' Los controles NO se tocan aca: `AplicarRig` de abajo llama a `CargarValoresIniciales` con
        ' `_preventchanges` puesto, y esa recarga los pinta desde el config sin disparar el handler ni un
        ' repintado de mas. Es el mismo camino que ya usa el combo de background.
        ' Reset devuelve TODO el estado de iluminacion del preview, sombras incluidas: dejarlas afuera
        ' hacia que "Reset" no reseteara la mitad del dialogo.
        Config_App.Current.SetActiveShadows(PreviewShadowSettings.Defaults())
        ' El anclaje del rig tambien: vive en este mismo grupo, al lado del boton, asi que dejarlo afuera
        ' seria la misma inconsistencia.
        ' Vuelve al DEFAULT DECLARADO en Config_App, no a un literal. Escribir False aca haria que Reset
        ' contradiga al default el dia que alguien lo cambie — y ya se cambio una vez.
        Dim anclajeDefault = New Config_App().Setting_LightsFollowCamera
        Config_App.Current.Setting_LightsFollowCamera = anclajeDefault
        chkLightsFollowCamera.Checked = anclajeDefault
        PreviewLightRig.DefaultPreset().ApplyTo(Config_App.Current)
        AplicarRig(Config_App.Current.ActiveLights())
        CargarImagen()
    End Sub


End Class

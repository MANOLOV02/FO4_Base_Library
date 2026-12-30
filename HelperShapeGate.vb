''' <summary>
''' Gate ÚNICO de dibujo del pipeline de render para las "helper shapes"
''' (ver <see cref="IRenderableShape.IsHelperShape"/> para la ley y las fuentes canónicas).
'''
''' <para>Copia la mecánica del canónico: BodySlide expone la casilla "Show Helper Shapes" y apaga la
''' visibilidad en vivo, sin recargar la escena
''' (<c>PreviewPanel.cpp</c>, <c>OnShowHelperShapes</c> →
''' <c>if (m-&gt;bHelperShape &amp;&amp; !showHelperShapes) SetMeshVisibility(false)</c>). Su default es DESTILDADO. OutfitStudio —el editor— no lo consulta y
''' muestra todo: la misma asimetría que acá hay entre NPC Manager (visor) y Wardrobe Manager (editor).</para>
'''
''' <para><b>Esto decide qué se DIBUJA, nunca qué se CONSERVA.</b> Ningún camino de escritura
''' (guardar, construir, clonar, copiar, mergear, shapedata) puede perder una helper. Export Model de NPC Manager
''' no conserva: escribe lo que muestra la vista, y además tiene su propia opción para dejar afuera las helper
''' (<see cref="IsHelperOrMarker"/>).</para>
'''
''' <para>La herramienta de capas de WM (Layering_Form) NO pasa por la casilla: usa <see cref="IsOccluderCandidate"/>. Un proxy
''' de colisión no es un occluder legítimo lo estés mirando o no, y su máscara alimenta el zap, que al
''' construir puede llegar a borrar la shape. Una preferencia de VISIBILIDAD no puede decidir qué
''' geometría sobrevive. Por la misma razón el oclusor excluye lo que el MOTOR no dibuja nunca (ancestro
''' oculto, bound de radio 0: <see cref="NifSceneVisibility"/>), con la casilla prendida o no.</para>
'''
''' <para>NO se gatea <c>RebuildRenderBuckets</c>: su detector de staleness es
''' <c>(Opaque+Cutout+Decal+Blended).Count &lt;&gt; meshes.Count</c>, así que filtrar ahí lo dejaría
''' permanentemente falso y el rebuild correría en TODOS los frames.</para>
''' </summary>
Public Module HelperShapeGate

    ''' <summary>Gate de dibujo: pase iluminado, overlays, pase de profundidad de sombras, lista de
    ''' casters y encuadre de cámara. Se evalúa POR FRAME —no en la recolección de meshes— para que la
    ''' casilla repinte sin recargar la escena, igual que <c>OnShowHelperShapes</c> del canónico.
    ''' <para>Además de la casilla, la ley de carga del MOTOR (<see cref="NifSceneVisibility"/>, chunk C3): una forma bajo un
    ''' nodo que queda oculto (C-ANC) se muestra con la MISMA casilla que las helper; una forma cuyo bound de mundo tiene radio 0
    ''' (C-NAN) no se dibuja en una vista compuesta y sí en una de pieza (RenderIntent.DrawEngineSkippedForEditing, regla de
    ''' editor del usuario, C2 L5), con la casilla prendida o no; el aviso del frame la lista en las dos (RenderableMesh.ReportUndrawn).
    ''' Sin control (un censo, una herramienta): la regla compuesta, el default de RenderIntent (C2 v7 D-G1).</para></summary>
    Public Function IsShapeDrawable(shape As IRenderableShape) As Boolean
        If shape Is Nothing OrElse shape.RenderHide Then Return False
        Return IsShapeDrawable(shape, NifSceneVisibility.Evaluate(shape), drawEngineSkippedForEditing:=False)
    End Function

    ''' <summary>Lo mismo con el estado ya evaluado y la vista: el render lo pasa memoizado por frame (RenderableMesh.IsDrawable).
    ''' Friend: el estado sólo lo arma la lib.</summary>
    Friend Function IsShapeDrawable(shape As IRenderableShape, vis As NifSceneVisibility.LoadState, drawEngineSkippedForEditing As Boolean) As Boolean
        Return IsShapeDrawable(shape, vis, drawEngineSkippedForEditing, Config_App.ShowHelperShapesEfectivo())
    End Function

    ''' <summary>The same with the checkbox "Render hidden shapes" given (<paramref name="showHelpers"/>; the gates set it). It shows in a composite view too, both games,
    ''' with their notice (LoadState.ShownByCheckbox), the Outside shapes (S5 F2 P1, user decision 19-nov-2026, P1 point 1) and the ones a visibility at rest hides (S8, user
    ''' decision of 7-dec-2026); a model the game does not put on (NotMounted) and a shape another law of its culling cuts stay as the game.</summary>
    Friend Function IsShapeDrawable(shape As IRenderableShape, vis As NifSceneVisibility.LoadState, drawEngineSkippedForEditing As Boolean,
                                    showHelpers As Boolean) As Boolean
        Dim skips = vis.GameSkips
#If DEBUG Then
        ' ParityGate fo4-attach-law / ShadowGate --attach-law directed mutant: the composite view reads only the culling (the law before 7b)
        If Fo4GBufferConstants.GateMutantOn("ga-composite-draws-nested") Then skips = vis.BoundCullReason IsNot Nothing
#End If
        If vis.ShownByCheckbox(showHelpers) Then skips = False
        Return IsShapeShown(shape, vis, showHelpers) AndAlso DrawnBy(skips, drawEngineSkippedForEditing)
    End Function

    ''' <summary>The shape is one the scene's export leaves out without its own "include helper shapes": a helper in the file (IsHiddenInFile: its own hidden bit, or no
    ''' shader - a shape the binding hides is written as it is and the game hides it again on load, pre-S7 T2 §3.7 N14), an editor's marker, or
    ''' one the piece's own behavior graph turns off at rest (both games, SseOwnGraphLaw.TurnsOff). The NIF it comes from is
    ''' never changed.</summary>
    Public Function IsHelperOrMarker(shape As IRenderableShape) As Boolean
        Return shape IsNot Nothing AndAlso (shape.IsHiddenInFile OrElse EditorMarkerLaw.Hides(shape.NifContent, shape.NifShape) OrElse SseOwnGraphLaw.TurnsOff(shape.NifContent, shape.NifShape))
    End Function

    ''' <summary>La parte de la CASILLA: RenderHide, helper shape y ancestro oculto (C-ANC). Sin C-NAN ni el enganche.</summary>
    Friend Function IsShapeShown(shape As IRenderableShape, vis As NifSceneVisibility.LoadState) As Boolean
        Return IsShapeShown(shape, vis, Config_App.ShowHelperShapesEfectivo())
    End Function

    ''' <summary>The same with the checkbox given (<see cref="IsShapeDrawable"/>).</summary>
    Friend Function IsShapeShown(shape As IRenderableShape, vis As NifSceneVisibility.LoadState, showHelpers As Boolean) As Boolean
        If shape Is Nothing OrElse shape.RenderHide Then Return False
        Return ShownBy(shape.IsHelperShape, vis.HiddenByAncestor, showHelpers)
    End Function

    ''' <summary>The shape's own lines are looked for: <see cref="IsShapeShown"/> without the binding's half of the helper rule. What the file hides
    ''' (no shader, its hidden bit, its own controller, a hidden node, an editor's marker) has no line, as the file says it; a shape the binding
    ''' hides (no texture coordinates, no tangents) is the game's doing, and when something else keeps it from every view (its model crashes the
    ''' game, its bound has no radius...) that is its line (user decision of 24-dec-2026). A shape only the checkbox keeps out has no line
    ''' (<see cref="BoxSilences"/>, user decision of 27-dec-2026).</summary>
    Friend Function IsUndrawnShapeListed(shape As IRenderableShape, vis As NifSceneVisibility.LoadState) As Boolean
        If shape Is Nothing OrElse shape.RenderHide Then Return False
#If DEBUG Then
        ' GATE (ShadowGate --sse-undrawn-notice, subject mutant): listed as a shape some view draws (before 24-dec-2026)
        If Fo4GBufferConstants.GateMutantOn("undrawn-listed-as-shown") Then Return IsShapeShown(shape, vis)
#End If
        Return ShownBy(NifSceneVisibility.HelperSinLaLigadura(shape), vis.HiddenByAncestor, Config_App.ShowHelperShapesEfectivo())
    End Function

    ''' <summary>S9: the line of a piece of the other game (NifSceneVisibility.NifOfOtherGame) with the active game - its one line in the frame's notice, the reason Export
    ''' Model names it with and the one Wardrobe Manager's window of layers shows -; Nothing for a piece of this game.</summary>
    Public Function OtherGameReason(shape As IRenderableShape) As String
        If shape Is Nothing Then Return Nothing
        Dim sse = Config_App.Current.Game = Config_App.Game_Enum.Skyrim
        If Not NifSceneVisibility.NifOfOtherGame(shape.NifContent, shape.NifShape, sse) Then Return Nothing
        Return $"NIF of another game's format or version: the app is set to {If(sse, "Skyrim SE", "Fallout 4")}"
    End Function

    ''' <summary>S5 F2.2: the draw gate of an overlay layer of <paramref name="shape"/> - a geometry of its own whose cull is
    ''' <paramref name="lv"/> (NifSceneVisibility.LayerState: Fallout 4's F4EE clone, Skyrim SE's skee shape) - with the same rules as a
    ''' shape's: the checkbox part (IsLayerShown) and the view's (DrawnBy over the layer's GameSkips).</summary>
    Friend Function IsLayerDrawable(shape As IRenderableShape, lv As NifSceneVisibility.LayerState, drawEngineSkippedForEditing As Boolean, showHelpers As Boolean) As Boolean
        Return IsLayerShown(shape, lv, showHelpers) AndAlso DrawnBy(lv.Vis.GameSkips AndAlso Not (lv.Vis.VisCullAlone AndAlso showHelpers), drawEngineSkippedForEditing)
    End Function

    ''' <summary>S5 F2.2: the checkbox part of a layer: its shape's RenderHide (the host's toggles and occlusions, which hide its layers),
    ''' then the layer's own hidden bit (LayerState.HiddenOwn, a helper's part) and its hidden ancestors, through the same ShownBy.</summary>
    Friend Function IsLayerShown(shape As IRenderableShape, lv As NifSceneVisibility.LayerState, showHelpers As Boolean) As Boolean
        If shape Is Nothing OrElse shape.RenderHide Then Return False
        Return ShownBy(lv.HiddenOwn, lv.Vis.HiddenByAncestor, showHelpers)
    End Function

    ''' <summary>THE LAW OF THE CHECKBOXES OVER THE FRAME'S NOTICE (user decision of 27-dec-2026: what «Render hidden shapes» or «Render hidden
    ''' segments» leaves out of the view gives no line; the user turned it off): a shape or a layer the frame does not paint
    ''' (<paramref name="paintedNow"/>) and would paint with both checkboxes on (<paramref name="paintedWithBoxes"/>) emits none of its notices.
    ''' One that no checkbox brings back keeps them. RenderableMesh.BoxSilences asks it for every line of a shape.</summary>
    Friend Function BoxSilences(paintedNow As Boolean, paintedWithBoxes As Boolean) As Boolean
        Return Not paintedNow AndAlso paintedWithBoxes
    End Function

    ''' <summary>La composición de la casilla, pura (gate scene-visibility): visible si no es helper ni cuelga de un nodo oculto; si
    ''' no, lo que diga la casilla.</summary>
    Friend Function ShownBy(isHelper As Boolean, hiddenByAncestor As Boolean, showHelpers As Boolean) As Boolean
        If Not isHelper AndAlso Not hiddenByAncestor Then Return True
        Return showHelpers
    End Function

    ''' <summary>La composición de C-NAN con la vista, pura (gate scene-visibility): el juego no la dibuja; la vista de pieza sí.</summary>
    Friend Function DrawnBy(boundCulled As Boolean, drawEngineSkippedForEditing As Boolean) As Boolean
        Return Not boundCulled OrElse drawEngineSkippedForEditing
    End Function

    ''' <summary>¿Puede esta shape OCLUIR a otra? El único predicado de la herramienta de capas de WM (LayeringSession). Independiente de la casilla y de la
    ''' vista: excluye RenderHide, las helper shapes, lo que el MOTOR no dibuja nunca (NifSceneVisibility: C-ANC, C-NAN) y la pieza del otro juego (S9). Se evalúa
    ''' fresco: lo llama un botón, no un frame.</summary>
    Public Function IsOccluderCandidate(shape As IRenderableShape) As Boolean
        If shape Is Nothing OrElse shape.RenderHide OrElse OtherGameReason(shape) IsNot Nothing Then Return False
        Return OccluderBy(shape.IsHelperShape, NifSceneVisibility.Evaluate(shape))
    End Function

    ''' <summary>La composición del oclusor, pura (gate scene-visibility).</summary>
    Friend Function OccluderBy(isHelper As Boolean, vis As NifSceneVisibility.LoadState) As Boolean
        Dim skips = vis.GameSkips
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("ga-occluder-ignores-attach") Then skips = vis.BoundCullReason IsNot Nothing
#End If
        Return Not isHelper AndAlso Not vis.HiddenByAncestor AndAlso Not skips
    End Function

End Module

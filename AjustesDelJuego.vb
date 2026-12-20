' =====================================================================================
' AjustesDelJuego - pre-S7 paso 6: the engine's Settings (GMST) and default objects (DFOB) that the leveled-list and Object Template laws
' read, from the LOAD ORDER (decision of the coordinator, 9-dic: the winning plugin's record, never the game's INI; a Setting that no plugin
' declares takes the exe's .data value, which the caller passes with its citation).
'   - a Setting: the winning GMST whose EDID is its name (the engine's Settings go by name; a plugin's GMST overwrites the .data value at
'     load). Its DATA is an int32 for an «i» Setting and a float for an «f» one.
'   - a default object: the form the DFOB record names in its DATA (FallBackLeveledActorBase_DO, DFOB Fallout4.esm:0EEF4C -> the
'     engine's [0x1430EB480], read at 0x140309F2E).
' One scan per PluginManager (the records the laws read do not change inside a session: the app's own plugin carries no GMST nor DFOB).
' =====================================================================================
Imports System.Runtime.CompilerServices

Public Module AjustesDelJuego
    Private ReadOnly _settings As New ConditionalWeakTable(Of PluginManager, Dictionary(Of String, Byte()))()

    Private Function Settings(pm As PluginManager) As Dictionary(Of String, Byte())
        Return _settings.GetValue(pm, Function(p As PluginManager)
                                          Dim d As New Dictionary(Of String, Byte())(StringComparer.OrdinalIgnoreCase)
                                          For Each r In p.GetRecordsOfType("GMST")
                                              ' the winning version of that FormID (the type list can hold the overridden ones)
                                              Dim gana = p.GetRecord(r.Header.FormID)
                                              If gana Is Nothing OrElse gana.Header.Signature <> "GMST" Then Continue For
                                              Dim dat = gana.GetSubrecord("DATA")
                                              Dim ed = gana.EditorID
                                              If dat.HasValue AndAlso dat.Value.Data IsNot Nothing AndAlso dat.Value.Data.Length >= 4 AndAlso ed <> "" Then
                                                  d(ed) = dat.Value.Data
                                              End If
                                          Next
                                          Return d
                                      End Function)
    End Function

    ''' <summary>An «i» Setting: the winning GMST's int32, else <paramref name="valorDelExe"/> (the .data value the caller cites).</summary>
    Public Function SettingEntero(pm As PluginManager, nombre As String, valorDelExe As Integer) As Integer
        Dim b As Byte() = Nothing
        If pm IsNot Nothing AndAlso Settings(pm).TryGetValue(nombre, b) Then Return BitConverter.ToInt32(b, 0)
        Return valorDelExe
    End Function

    ''' <summary>An «f» Setting: the winning GMST's float, else <paramref name="valorDelExe"/>.</summary>
    Public Function SettingFlotante(pm As PluginManager, nombre As String, valorDelExe As Single) As Single
        Dim b As Byte() = Nothing
        If pm IsNot Nothing AndAlso Settings(pm).TryGetValue(nombre, b) Then Return BitConverter.ToSingle(b, 0)
        Return valorDelExe
    End Function

    ''' <summary>A global variable's value at the start of a game: the winning GLOB's FLTV float (FO4 [glob+0x30], read at 0x140309C41;
    ''' SSE [glob+0x34], read at 0x1401E8880; rv31_plantillas_fo4.py / rv31_plantillas.py, 0.0 without FLTV). Nothing if <paramref name="fid"/>
    ''' is not a GLOB of the load order (the list map keeps only GLOB that exist, 0x140317210).</summary>
    Public Function ValorDeGlobal(pm As PluginManager, fid As UInteger) As Single?
        If pm Is Nothing OrElse fid = 0UI Then Return Nothing
        Dim r = pm.GetRecord(fid)
        If r Is Nothing OrElse r.Header.Signature <> "GLOB" Then Return Nothing
        Dim v = r.GetSubrecord("FLTV")
        If Not v.HasValue OrElse v.Value.Data Is Nothing OrElse v.Value.Data.Length < 4 Then Return 0.0F
        Return BitConverter.ToSingle(v.Value.Data, 0)
    End Function

    ''' <summary>The form a default object (DFOB, by its plugin and object id) names, as a global FormID; 0 if the load order has none.</summary>
    Public Function ObjetoPorDefecto(pm As PluginManager, plugin As String, objectId As UInteger) As UInteger
        If pm Is Nothing Then Return 0UI
        Dim fid = pm.GlobalFormIDFromObjectID(plugin, objectId)
        If fid = 0UI Then Return 0UI
        Dim r = pm.GetRecord(fid)
        If r Is Nothing OrElse r.Header.Signature <> "DFOB" Then Return 0UI
        Dim dat = r.GetSubrecord("DATA")
        If Not dat.HasValue OrElse dat.Value.Data Is Nothing OrElse dat.Value.Data.Length < 4 Then Return 0UI
        Return pm.ResolveReferencedFormID(r.SourcePluginName, BitConverter.ToUInt32(dat.Value.Data, 0))
    End Function
End Module

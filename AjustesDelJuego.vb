' =====================================================================================
' AjustesDelJuego - pre-S7 paso 6: the engine's Settings (GMST) and default objects (DFOB) that the leveled-list and Object Template laws
' read, from the LOAD ORDER (decision of the coordinator, 9-dic: the winning plugin's record, never the game's INI; a Setting that no plugin
' declares takes the exe's .data value, which the caller passes with its citation).
'   - a Setting: the winning GMST whose EDID is its name (the engine's Settings go by name; a plugin's GMST overwrites the .data value at
'     load). Its DATA is an int32 for an «i» Setting and a float for an «f» one.
'   - a default object (Fallout 4): THE ONE READER, by the object's name (propuesta_servoarmadura.md §10.3 / §11.8; re\servoarmadura\
'     re_segunda_vestida.md §6): the engine registers each object with its name and form type (0x14041D860(objeto, nombre, tipo, ...)), a
'     DFOB record fills the object whose name is its EDID (0x1402EAB58..9F, 0x140311D60, type 0x6F), so the LAST DFOB of the load order with
'     that EDID wins, and at the end of the load its DATA must be a form of the registered type or the object stays empty
'     (0x14041DCB0..DD16, 0x14041DD05..0E).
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

    Private ReadOnly _objetos As New ConditionalWeakTable(Of PluginManager, Concurrent.ConcurrentDictionary(Of String, UInteger))()

    ''' <summary>THE ONE READER of a Fallout 4 default object: the form named by the DATA of the LAST DFOB of the load order whose EDID is
    ''' <paramref name="nombre"/> (the name the exe registers it with), as a global FormID; 0 if none, or if that form is not a
    ''' <paramref name="firmaEsperada"/> (the type the exe registers it with; the caller cites the registration). The DFOB versions are read in
    ''' load order (an override of the same DFOB, or another DFOB with the same EDID, loads over the earlier one).</summary>
    Public Function ObjetoPorDefecto(pm As PluginManager, nombre As String, firmaEsperada As String) As UInteger
        If pm Is Nothing OrElse String.IsNullOrEmpty(nombre) Then Return 0UI
        Dim cache = _objetos.GetValue(pm, Function(p As PluginManager) New Concurrent.ConcurrentDictionary(Of String, UInteger)(StringComparer.Ordinal))
        Return cache.GetOrAdd(nombre & "|" & firmaEsperada, Function(k As String) LeerObjetoPorDefecto(pm, nombre, firmaEsperada))
    End Function

    ''' <summary>A Skyrim SE default object: the form its label (<paramref name="etiqueta"/>, four letters) names in the DNAM of the DOBJ, as a global FormID; 0 if
    ''' none. Every version of the DOBJ is read in load order, each entry over the earlier one: a later plugin's DOBJ carries only the entries it changes
    ''' (re\out\censo\hrsk_keyword.txt).</summary>
    Public Function ObjetoPorEtiqueta(pm As PluginManager, etiqueta As String) As UInteger
        Dim fid As UInteger = 0UI
        If pm Is Nothing Then Return fid
        For Each r In pm.GetRecordsOfType("DOBJ").ToList()
            For Each v In pm.VersionesEnOrdenDeCarga(r.Header.FormID, Nothing)
                For Each sr In v.Record.GetSubrecords("DNAM")
                    For i = 0 To sr.Data.Length - 8 Step 8
                        If Text.Encoding.Latin1.GetString(sr.Data, i, 4) = etiqueta Then fid = pm.ResolveReferencedFormID(v.Record.SourcePluginName, BitConverter.ToUInt32(sr.Data, i + 4))
                    Next
                Next
            Next
        Next
        Return fid
    End Function

    Private Function LeerObjetoPorDefecto(pm As PluginManager, nombre As String, firmaEsperada As String) As UInteger
        Dim orden As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
        For i = 0 To pm.Plugins.Count - 1
            If Not orden.ContainsKey(pm.Plugins(i).FileName) Then orden(pm.Plugins(i).FileName) = i
        Next
        Dim gana As PluginRecord = Nothing, ganaPos = -1
        For Each r In pm.GetRecordsOfType("DFOB")
            ' the type list can hold every version of a DFOB: each one loads over the earlier ones by EDID (0x1402EAB58..9F)
            If r Is Nothing OrElse Not String.Equals(r.EditorID, nombre, StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim pos As Integer = -1
            If Not orden.TryGetValue(r.SourcePluginName, pos) Then Continue For
            If pos >= ganaPos Then gana = r : ganaPos = pos
        Next
        If gana Is Nothing Then Return 0UI
        Dim dat = gana.GetSubrecord("DATA")
        If Not dat.HasValue OrElse dat.Value.Data Is Nothing OrElse dat.Value.Data.Length < 4 Then Return 0UI
        Dim fid = pm.ResolveReferencedFormID(gana.SourcePluginName, BitConverter.ToUInt32(dat.Value.Data, 0))
        If fid = 0UI Then Return 0UI
        Dim objeto = pm.GetRecord(fid)
        ' the end of the load: a DATA that is not a form of the registered type leaves the object empty (0x14041DCB0..DD16)
        If objeto Is Nothing OrElse objeto.Header.Signature <> firmaEsperada Then Return 0UI
        Return fid
    End Function
End Module

Imports System.IO
Imports System.Text.RegularExpressions
Imports NiflySharp.Blocks

''' <summary>
''' Tacos altos: cuánto levanta al actor una malla puesta, tal como lo resuelve el extender de cada juego.
''' SÓLO LECTURA. Es la sede única de la ley para las dos apps: Wardrobe Manager la usa para su proyecto (y le
''' suma su sidecar <c>.hht</c> autorado, que es cosa del proyecto y vive en WM) y NPC Manager para bajar el piso
''' del preview según lo que el NPC tiene puesto.
'''  • FO4 (HHS.dll, leído del binario: RE-Tooling docs\wm\avisos_pieza_suelta\hhs\re.md; consulta 0x180011500, con sus opciones de fábrica):
'''    1) los json de <c>F4SE\Plugins\HHS</c>, por la ruta de la malla (<see cref="HhsRegistry"/>); una malla que está ahí con altura 0 mide 0 y no se
'''    sigue buscando; 2) la extra data «HHS» del NIF (<see cref="HhsExtraOf"/>); 3) <c>&lt;malla&gt;.txt</c>, al lado; 4)
'''    <c>F4SE\Plugins\HHS\&lt;nombre&gt;.txt</c>. De 2 a 4 un 0 pasa a la fuente siguiente.
'''  • SSE (skee/RaceMenu): el <c>NiFloatExtraData "HH_OFFSET"</c> del NIF, el PRIMERO del recorrido
'''    (SkeletonExtender.cpp: FindExtraData corta en el primer hit y lo escribe como pos Z del nodo "NPC").
''' </summary>
Public NotInheritable Class HighHeels
    Private Sub New()
    End Sub

    ''' <summary>Carpeta del plugin HHS (sólo FO4), relativa a Data (0x180091138).</summary>
    Public Const HhsCarpeta As String = "F4SE\Plugins\HHS"

    ''' <summary>Los bytes de un archivo de Data como los da el sistema de recursos del juego, que es por donde lee HHS (File::Reader 0x18001E690,
    ''' BSResourceNiBinaryStream): el suelto y, si no hay, el del archivo comprimido que manda. El suelto se mira en el disco y no en el diccionario:
    ''' un .txt puesto después del último escaneo también cuenta. A lo sumo 131.072 bytes (iReadBufferLen, 0x1800B2AF4): lo que sigue el plugin no lo ve.
    ''' Nothing si no está.</summary>
    Private Shared Function LeerDeData(rel As String) As Byte()
        Dim b As Byte() = Nothing
        Try
            Dim suelto = Path.Combine(Config_App.Current.FO4EDataPath, rel)
            If File.Exists(suelto) Then b = File.ReadAllBytes(suelto) Else b = FilesDictionary_class.GetBytes(rel)
        Catch ex As Exception
            Dim quien = rel, motivo = ex.Message
            Logger.LogLazy(Function() $"[HIGH-HEELS] could not read {quien}: {motivo}")
        End Try
        If b Is Nothing OrElse b.Length = 0 Then Return Nothing
        If b.Length > TopeDeLectura Then Array.Resize(b, TopeDeLectura)
        Return b
    End Function
    Private Const TopeDeLectura As Integer = 131072

    ''' <summary>La altura del .txt de HHS: la primera coincidencia de su expresión (0x18003CA50, texto en 0x180096F60), sin distinguir mayúsculas;
    ''' 0 si no hay.</summary>
    Public Shared Function HhsTextHeight(texto As Byte()) As Double
        If texto Is Nothing Then Return 0
        Dim m = AlturaDelTexto.Match(System.Text.Encoding.Latin1.GetString(texto))
        If Not m.Success Then Return 0
        Return Double.Parse(m.Groups(1).Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture)
    End Function
    ' height\s*=\s*(-?(?:\d*\.\d+|\d+)), con \s y \d de la expresión del plugin (std::regex, tabla de la configuración «C»: sólo ASCII)
    Private Shared ReadOnly AlturaDelTexto As New Regex("height[ \t\n\v\f\r]*=[ \t\n\v\f\r]*(-?(?:[0-9]*\.[0-9]+|[0-9]+))",
                                                        RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant)

    ''' <summary>La ruta de una malla como la compara HHS (0x18001EAE0): <c>.</c> y <c>..</c> resueltos, en minúsculas, relativa a Data: una que empieza con
    ''' <c>meshes\</c> queda, a una que empieza con <c>data\</c> se le quita eso, y a cualquier otra se le antepone <c>meshes\</c>.</summary>
    Public Shared Function HhsMeshKey(ruta As String) As String
        If String.IsNullOrEmpty(ruta) Then Return ""
        Dim pila As New List(Of String)
        For Each parte In ruta.Replace("/"c, "\"c).Split("\"c)
            If parte = "" OrElse parte = "." Then Continue For
            If parte = ".." AndAlso pila.Count > 0 AndAlso pila(pila.Count - 1) <> ".." Then
                pila.RemoveAt(pila.Count - 1)
            Else
                pila.Add(parte)
            End If
        Next
        Dim n = String.Join("\", pila).ToLowerInvariant()
        If n.StartsWith("meshes\", StringComparison.Ordinal) Then Return n
        If n.StartsWith("data\", StringComparison.Ordinal) Then Return n.Substring("data\".Length)
        Return "meshes\" & n
    End Function

    ''' <summary>La altura de la extra data «HHS» del NIF (0x18003A750): el primer objeto superior que es un nodo, sus HIJOS en preorden (la raíz misma no
    ''' se mira, 0x18003AA30) y, en cada uno, la primera extra data que es NiFloatExtraData y se llama <c>HHS</c> con esas mayúsculas (el cast va antes
    ''' que el nombre, 0x18003A450). 0 si no hay.</summary>
    Public Shared Function HhsExtraOf(nif As Nifcontent_Class_Manolo) As Double
        If nif?.Blocks Is Nothing Then Return 0
        For Each o In nif.DescendientesDelPrimerNodo()
            If o.ExtraDataList?.References Is Nothing Then Continue For
            For Each r In o.ExtraDataList.References
                If r Is Nothing OrElse r.Index < 0 OrElse r.Index >= nif.Blocks.Count Then Continue For
                Dim ed = TryCast(nif.Blocks(r.Index), NiFloatExtraData)
                If ed IsNot Nothing AndAlso String.Equals(ed.Name?.String, "HHS", StringComparison.Ordinal) Then Return DelFloat(ed.FloatData)
            Next
        Next
        Return 0
    End Function

    ''' <summary>Un float del juego como el Double que muestra y escribe la app: el decimal más corto que vuelve a dar ese mismo float (3,7 y no
    ''' 3,700000047683716).</summary>
    Private Shared Function DelFloat(v As Single) As Double
        If Not Single.IsFinite(v) Then Return 0
        Return Double.Parse(v.ToString("R", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Lee "clave=valor" de un texto de altura de la app (el .hht de un proyecto de WM; el .txt de HHS se lee como lo lee el plugin,
    ''' <see cref="HhsTextHeight"/>). Tolera líneas vacías y líneas sin "=". Devuelve False si no hay valor legible, que NO es lo mismo que
    ''' "vale 0".</summary>
    Public Shared Function TryParseHeightText(lines As IEnumerable(Of String), ByRef value As Double) As Boolean
        value = 0
        If lines Is Nothing Then Return False
        For Each raw In lines
            If raw Is Nothing Then Continue For
            Dim lin As String = raw.Trim()
            If lin.Length = 0 Then Continue For
            Dim idx As Integer = lin.IndexOf("="c)
            If idx < 0 Then Continue For
            Dim parsed As Double
            If Double.TryParse(lin.Substring(idx + 1).Trim(),
                               System.Globalization.NumberStyles.Float,
                               System.Globalization.CultureInfo.InvariantCulture, parsed) Then
                value = parsed
                Return True
            End If
        Next
        Return False
    End Function

    ''' <summary><see cref="TryParseHeightText"/> sobre un archivo de disco. Un archivo inexistente, vacío o
    ''' ilegible da False (antes un .hht de 0 bytes tiraba NullReference en la carga del proyecto).</summary>
    Public Shared Function TryReadHeightFile(archivoName As String, ByRef value As Double) As Boolean
        value = 0
        If String.IsNullOrWhiteSpace(archivoName) Then Return False
        Try
            If File.Exists(archivoName) = False Then Return False
            Return TryParseHeightText(File.ReadLines(archivoName), value)
        Catch
        End Try
        Return False
    End Function

    ''' <summary>HH_OFFSET tal como lo resuelve skee al enganchar la pieza: SkeletonExtender.cpp:162, FindExtraData(objectRoot, "HH_OFFSET")
    ''' (NifUtils.cpp:939-955: el PRIMER objeto del recorrido en preorden de la escena cargada que trae una extra data con ese nombre, de
    ''' cualquier clase) y después ni_cast a NiFloatExtraData - si esa primera no es float, no hay offset. NO el máximo. 0 si el NIF no lo trae.
    ''' El recorrido es el único dueño, Nifcontent_Class_Manolo.PrimeraExtraDataDeEscenaCargada (auditoría r3 de S6; au-16, decisión del
    ''' usuario del 5-dic-2026 «como el juego»): saltea lo que el cargador de Skyrim SE deja sin extra data (ExtraDataAfterLoad).</summary>
    Public Shared Function HhOffsetOf(nif As Nifcontent_Class_Manolo) As Double
        If IsNothing(nif) Then Return 0
        Try
            Dim ed = TryCast(nif.PrimeraExtraDataDeEscenaCargada("HH_OFFSET").Dato, NiFloatExtraData)
            If Not IsNothing(ed) Then Return CDbl(ed.FloatData)
        Catch
        End Try
        Return 0
    End Function

    ''' <summary>Los json del plugin HHS: malla → altura (carga 0x180027500, un archivo 0x180026DB0). Sólo FO4; en SSE el offset vive dentro del NIF y
    ''' esta carpeta no se consulta nunca.</summary>
    Public NotInheritable Class HhsRegistry
        Private _keys As New Dictionary(Of String, Double)
        Private _loaded As Boolean
        Private _plugins As PluginManager

        ''' <summary>Las mallas cargadas, por su clave (<see cref="HhsMeshKey"/>); sólo lectura.</summary>
        Public ReadOnly Property Keys As IReadOnlyDictionary(Of String, Double)
            Get
                Return _keys
            End Get
        End Property

        ''' <summary>Los plugins del anfitrión, para los json que nombran un registro (<c>formid</c> / <c>gender</c>) en vez de una malla. Nothing en Wardrobe
        ''' Manager, que no lee plugins: ahí esas entradas no se resuelven (queda en el log).</summary>
        Public Property Plugins As PluginManager
            Get
                Return _plugins
            End Get
            Set(value As PluginManager)
                If value Is _plugins Then Return
                _plugins = value
                _loaded = False
            End Set
        End Property

        ''' <summary>Relee los json. Se reemplaza el diccionario entero (no se muta el que se está leyendo).</summary>
        Public Sub Reload()
            Dim nuevo As New Dictionary(Of String, Double)
            If Config_App.Current IsNot Nothing AndAlso Config_App.Current.Game = Config_App.Game_Enum.Fallout4 Then
                For Each rel In ArchivosJson()
                    LeerJson(rel, nuevo)
                Next
            End If
            _keys = nuevo
            _loaded = True
        End Sub

        Public Sub EnsureLoaded()
            If Not _loaded Then Reload()
        End Sub

        ''' <summary>¿La malla está en los json? Con su altura, que puede ser 0.</summary>
        Public Function TryGet(meshPath As String, ByRef altura As Double) As Boolean
#If DEBUG Then
            If Fo4GBufferConstants.GateMutantOn("hhs-suffix-match") Then
                Dim cola = Path.GetFileName(HhsMeshKey(meshPath))
                Dim hallada = _keys.FirstOrDefault(Function(k) cola.EndsWith(Path.GetFileName(k.Key), StringComparison.Ordinal))
                altura = hallada.Value
                Return hallada.Key IsNot Nothing
            End If
#End If
            Return _keys.TryGetValue(HhsMeshKey(meshPath), altura)
        End Function

        ''' <summary>Los json de la carpeta, sueltos y de los BA2: un conjunto por ruta sin distinguir mayúsculas (0x180022D80, 0x180020B30), así que uno suelto
        ''' y uno de un BA2 con el mismo nombre son UNO, y se lee el que gana. Se recorren en el orden de ese conjunto (_stricmp: las letras en minúscula).</summary>
        Private Shared Function ArchivosJson() As List(Of String)
            Dim todos As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            ' una pasada por las claves y no el índice por carpeta: en NPC Manager nadie lo pide al dibujar, y armarlo cuesta mucho más que esto
            For Each entrada In FilesDictionary_class.Dictionary
                Dim k = entrada.Key
                If k.StartsWith(HhsCarpeta & "\", StringComparison.OrdinalIgnoreCase) AndAlso k.EndsWith(".json", StringComparison.OrdinalIgnoreCase) AndAlso
                   k.IndexOf("\"c, HhsCarpeta.Length + 1) < 0 Then todos.Add(k)
            Next
            Dim carpeta = Path.Combine(Config_App.Current.FO4EDataPath, HhsCarpeta)
            If Directory.Exists(carpeta) Then
                For Each archivo In Directory.EnumerateFiles(carpeta, "*.json")
                    todos.Add(Path.Combine(HhsCarpeta, Path.GetFileName(archivo)))
                Next
            End If
            Return todos.OrderBy(Function(k) k.ToLowerInvariant(), StringComparer.Ordinal).ToList()
        End Function

        ''' <summary>Un json: <c>{ "&lt;plugin&gt;": [ { "key", "value" } | { "formid", "gender", "value" }, … ] }</c>, con el Json::Reader del plugin (0x180047040: sólo
        ''' comentarios, el mismo de f4ee: <see cref="Jsoncpp"/>). Los plugins van en el orden de sus nombres (los miembros de un objeto). De una malla
        ''' que aparece dos veces vale la primera (Add, 0x180011360). Un archivo que no se puede leer se anota y se sigue con el próximo.</summary>
        Private Sub LeerJson(rel As String, destino As Dictionary(Of String, Double))
            Dim motivo As String = Nothing, ok = True
            Dim raiz = Jsoncpp.LeerF4ee(LeerDeData(rel), motivo)
            If raiz Is Nothing Then
                Anotar(rel, If(motivo, "empty or unreadable"))
                Return
            End If
            For Each plugin In Jsoncpp.Miembros(raiz, ok)
                If plugin.Valor.Tipo <> Jsoncpp.JsonTipo.Lista Then Continue For                          ' 0x180026FEA
                For Each item In Jsoncpp.Valores(plugin.Valor)
                    ok = LeerItem(rel, plugin.Clave, item, destino)
                    If Not ok Then Exit For
                Next
                If Not ok Then Exit For
            Next
            If Not ok Then Anotar(rel, "a value of the wrong type; the rest of the file is not read")
        End Sub

        ''' <summary>Un elemento. False = una conversión que JsonCpp no hace (tira una excepción: el archivo termina ahí).</summary>
        Private Function LeerItem(rel As String, plugin As String, item As Jsoncpp.JsonValor, destino As Dictionary(Of String, Double)) As Boolean
            Dim ok = True
            Dim key = Jsoncpp.Miembro(item, "key", ok)
            If Not ok Then Return False
            Dim value = Jsoncpp.Miembro(item, "value", ok)
            Dim conRuta = key IsNot Nothing AndAlso key.Tipo = Jsoncpp.JsonTipo.Texto AndAlso Jsoncpp.AsString(key, ok) <> ""        ' 0x18002706A..8B
            If conRuta Then
                Dim altura = Jsoncpp.AsFloat(value, Jsoncpp.Dialecto.F4eeSkee64, ok)
                If ok Then Agregar(Jsoncpp.AsString(key, ok), altura, destino)
                Return ok
            End If
            Dim formid = Jsoncpp.AsString(Jsoncpp.Miembro(item, "formid", ok), ok)
            If Not ok Then Return False
            Dim gender = Jsoncpp.AsInt(Jsoncpp.Miembro(item, "gender", ok), ok)
            If Not ok Then Return False
            Dim alturaDelRegistro = Jsoncpp.AsFloat(value, Jsoncpp.Dialecto.F4eeSkee64, ok)
            If Not ok Then Return False
            For Each modelo In ModelosDelRegistro(rel, plugin, formid, gender)
                Agregar(modelo, alturaDelRegistro, destino)
            Next
            Return True
        End Function

        Private Shared Sub Agregar(ruta As String, altura As Single, destino As Dictionary(Of String, Double))
            If String.IsNullOrEmpty(ruta) Then Return                                                       ' 0x180011391
#If DEBUG Then
            If Fo4GBufferConstants.GateMutantOn("hhs-last-wins") Then destino.Remove(HhsMeshKey(ruta))
#End If
            destino.TryAdd(HhsMeshKey(ruta), DelFloat(altura))
        End Sub

        ''' <summary>Las mallas del registro que nombra un elemento (0x180027110..73 y 0x1800277F0): <paramref name="formid"/> en hexadecimal, unido (Or) al índice del
        ''' plugin en la carga - el completo en su byte alto, el ligero en sus bits 12..23 sin el 0xFE, que tiene que venir escrito -, o tal cual si el
        ''' plugin no está cargado; <paramref name="gender"/> 0 hombre, 1 mujer, 2 los dos (ARMA), 3 el modelo de un OMOD.</summary>
        Private Function ModelosDelRegistro(rel As String, plugin As String, formid As String, gender As Integer) As IEnumerable(Of String)
            If gender < 0 OrElse gender > 3 Then
                Anotar(rel, $"invalid gender {gender} ({plugin}|{formid})")
                Return {}
            End If
            If _plugins Is Nothing Then
                Anotar(rel, $"{plugin}|{formid} names a record, and this app loads no plugins: its height is not read")
                Return {}
            End If
            Dim id As UInteger = 0UI
            Dim hex = Regex.Match(formid, "^[ \t\n\v\f\r]*(?:0[xX])?([0-9A-Fa-f]+)")
            If hex.Success AndAlso Not UInteger.TryParse(hex.Groups(1).Value, System.Globalization.NumberStyles.AllowHexSpecifier,
                                                         System.Globalization.CultureInfo.InvariantCulture, id) Then Return {}
            Dim base = _plugins.GlobalFormIDFromObjectID(plugin, 0UI)
            If (base >> 24) = &HFEUI Then base = base And &HFFF000UI                                         ' 0x1800272A4..B6
            Dim rec = _plugins.GetRecord(id Or base)
            Select Case rec?.Header.Signature
                Case "ARMA"
                    If gender = 3 Then Return {}
                    Dim arma = Canon.CanonRecords.Arma(rec, _plugins)
                    If gender = 0 Then Return {arma.MaleModelFilename}
                    If gender = 1 Then Return {arma.FemaleModelFilename}
                    Return {arma.MaleModelFilename, arma.FemaleModelFilename}
                Case "OMOD"
                    If gender = 3 Then Return {Canon.CanonRecords.Omod(rec, _plugins).ModelFileName}
            End Select
            Return {}
        End Function

        Private Shared Sub Anotar(rel As String, motivo As String)
            Logger.LogLazy(Function() $"[HIGH-HEELS] {rel}: {motivo}")
        End Sub
    End Class

    ''' <summary>El registro HHS del proceso (uno por app).</summary>
    Public Shared ReadOnly Property Registry As New HhsRegistry()

    ''' <summary>Altura de tacos de una malla INSTALADA (la que el juego carga), según el juego y en el orden de su plugin (arriba). Sólo lectura.
    ''' <paramref name="meshKey"/> es su ruta en Data (<c>meshes\...\x.nif</c>), que resuelve sueltos y BA2 con la prioridad del juego;
    ''' <paramref name="nif"/> es ese NIF ya cargado (en Wardrobe Manager, el del proyecto que se construye en esa ruta).</summary>
    Public Shared Function ForInstalledMesh(meshKey As String, nif As Nifcontent_Class_Manolo) As Double
        Select Case Config_App.Current.Game
            Case Config_App.Game_Enum.Fallout4
                If String.IsNullOrEmpty(meshKey) Then Return 0
                Registry.EnsureLoaded()
                Dim v As Double
                Dim enElJson = Registry.TryGet(meshKey, v)
#If DEBUG Then
                If Fo4GBufferConstants.GateMutantOn("hhs-zero-goes-on") AndAlso v = 0 Then enElJson = False
#End If
                If enElJson Then Return v
                v = HhsExtraOf(nif)
                If v <> 0 Then Return v
                Dim clave = HhsMeshKey(meshKey)
                v = HhsTextHeight(LeerDeData(Path.ChangeExtension(clave, ".txt")))
                If v <> 0 Then Return v
                Return HhsTextHeight(LeerDeData(Path.Combine(HhsCarpeta, Path.ChangeExtension(Path.GetFileName(clave), ".txt"))))
            Case Config_App.Game_Enum.Skyrim
                Return HhOffsetOf(nif)
        End Select
        Return 0
    End Function
End Class

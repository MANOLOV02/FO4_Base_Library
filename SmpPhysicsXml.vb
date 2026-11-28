Option Strict On
Option Explicit On

Imports System.Xml.Linq

''' <summary>El XML de HDT-SMP de Skyrim, leído por la MISMA ley en toda la app.
'''
''' <para>El vínculo lo declara el NIF: un <c>NiStringExtraData</c> en el ROOT llamado
''' <c>"HDT Skinned Mesh Physics Object"</c> cuyo <c>StringData</c> es la ruta del XML con prefijo
''' <c>"Data\"</c>. Eso es lo ÚNICO que el motor lee — el sidecar same-basename es sólo una convención
''' de Outfit Studio.</para>
'''
''' <para>⛔ Y el XML liga la física <b>POR NOMBRE DE SHAPE</b>: <c>&lt;per-vertex-shape name="X"&gt;</c> y
''' <c>&lt;per-triangle-shape name="X"&gt;</c> (los dos únicos tags que nombran shapes; verificado en el
''' fuente de referencia, <c>3rd party references\BodySlide-and-Outfit-Studio\src\physics\SystemBuilder.cpp:434</c> y
''' <c>:441</c>). Si alguien RENOMBRA la shape y no el tag, el motor carga el XML, no encuentra la shape,
''' y la física queda muerta <b>sin un solo error</b>. Para eso está
''' <see cref="NombresDeShape"/>.</para></summary>
Public NotInheritable Class SmpPhysicsXml
    Private Sub New()
    End Sub

    ''' <summary>Quita el prefijo <c>"Data\"</c> (case-insensitive) y normaliza separadores.</summary>
    Public Shared Function SinPrefijoData(ruta As String) As String
        If String.IsNullOrWhiteSpace(ruta) Then Return ""
        Dim s = ruta.Trim().Replace("/"c, "\"c)
        If s.StartsWith("Data\", StringComparison.OrdinalIgnoreCase) Then s = s.Substring("Data\".Length)
        Return s
    End Function

    ''' <summary>Lee el XML por su ruta Data-relative: primero <c>FilesDictionary</c> (loose + BA2, que es
    ''' lo que ve el motor), y sólo si ahí no está, el disco. Devuelve Nothing si no se pudo.</summary>
    Public Shared Function LeerPorRutaRelativa(rel As String, Optional raizDeDatos As String = Nothing) As String
        Dim fallo As Boolean
        Return LeerPorRutaRelativa(rel, raizDeDatos, fallo)
    End Function

    ''' <summary>La lectura de <see cref="LeerPorRutaRelativa(String, String)"/>, con <paramref name="fallo"/> True si alguna de sus dos
    ''' puntas lanzo (la lectura no se puede atribuir a lo que hay: <see cref="HuesosDeFisica"/> no la memoriza).</summary>
    Private Shared Function LeerPorRutaRelativa(rel As String, raizDeDatos As String, ByRef fallo As Boolean) As String
        fallo = False
        If String.IsNullOrWhiteSpace(rel) Then Return Nothing
        Try
            Dim bytes = FilesDictionary_class.GetBytes(rel)
            If bytes IsNot Nothing AndAlso bytes.Length > 0 Then
                Using ms As New IO.MemoryStream(bytes)
                    Using sr As New IO.StreamReader(ms, Text.Encoding.UTF8, detectEncodingFromByteOrderMarks:=True)
                        Return sr.ReadToEnd()
                    End Using
                End Using
            End If
        Catch
            fallo = True
        End Try
        Try
            If Not String.IsNullOrEmpty(raizDeDatos) Then
                Dim abs = IO.Path.Combine(raizDeDatos, rel)
                If IO.File.Exists(abs) Then Return IO.File.ReadAllText(abs, Text.Encoding.UTF8)
            End If
        Catch
            fallo = True
        End Try
        Return Nothing
    End Function

    ''' <summary>True si el string es XML bien formado cuya raiz es una raiz conocida de HDT-SMP:
    ''' <c>&lt;system&gt;</c> (SMP clasico) o <c>&lt;hdt-smp&gt;</c> (SMP 3.x).</summary>
    Public Shared Function EsXmlValido(contenido As String) As Boolean
        If String.IsNullOrWhiteSpace(contenido) Then Return False
        Try
            Dim doc As New Xml.XmlDocument()
            doc.LoadXml(contenido)
            Dim root = doc.DocumentElement
            If root Is Nothing Then Return False
            Return root.LocalName.Equals("system", StringComparison.OrdinalIgnoreCase) OrElse
                   root.LocalName.Equals("hdt-smp", StringComparison.OrdinalIgnoreCase)
        Catch ex As Xml.XmlException
            Return False
        End Try
    End Function

    ''' <summary>Resuelve el contenido del XML de fisica HDT-SMP (SSE) de forma AUTORITATIVA: primero el
    ''' path declarado por el NiStringExtraData "HDT Skinned Mesh Physics Object" del NIF (resuelto via
    ''' FilesDictionary y luego disco, o sea loose+BA2 en cualquier carpeta de Data), y como fallback la
    ''' convencion sidecar same-basename en disco. El link in-NIF es la fuente de verdad del motor (igual
    ''' que HH_OFFSET para tacones); el sidecar es solo una convencion que no todos los mods siguen (KS
    ''' Hairdos apunta a HDT\XML\). Nothing si no hay fisica SMP o el juego no es Skyrim.
    ''' <para>Vive aca y no en Wardrobe Manager porque el consumidor son los DOS proyectos: WM la usa al
    ''' cargar un sliderSet y NPC Manager al construir FaceGen. Tenerla duplicada era la misma ley en dos
    ''' lados.</para></summary>
    Public Shared Function ResolverXmlDeFisica(nif As Nifcontent_Class_Manolo,
                                               sidecarEnDisco As String,
                                               Optional raizDeDatos As String = Nothing) As String
        If Config_App.Current Is Nothing OrElse Config_App.Current.Game <> Config_App.Game_Enum.Skyrim Then Return Nothing

        ' La primera mitad, el vinculo que declara el NIF, es la de LeerXmlDeclarado (una sola lectura en la clase); esta funcion
        ' conserva solo la segunda, el sidecar, para la fisica del proyecto en WM.
        Dim declarado = LeerXmlDeclarado(nif, raizDeDatos)
        If declarado.Estado = EstadoXmlDeclarado.Leido Then Return declarado.Contenido

        If Not String.IsNullOrEmpty(sidecarEnDisco) AndAlso IO.File.Exists(sidecarEnDisco) Then
            Dim raw = IO.File.ReadAllText(sidecarEnDisco, Text.Encoding.UTF8)
            If EsXmlValido(raw) Then Return raw
        End If

        Return Nothing
    End Function

    ''' <summary>Que dio la lectura del XML que declara el NIF (LeerXmlDeclarado).</summary>
    Public Enum EstadoXmlDeclarado
        ''' <summary>El NIF no trae el NiStringExtraData "HDT Skinned Mesh Physics Object" en su raiz (o la ruta esta vacia).</summary>
        NoDeclara
        ''' <summary>Lo declara y no se pudo leer: no esta, o no es un XML de HDT-SMP valido (EsXmlValido).</summary>
        DeclaradoNoLeido
        ''' <summary>Lo declara y se leyo un XML valido.</summary>
        Leido
    End Enum

    ''' <summary>El resultado de LeerXmlDeclarado: el estado, la ruta tal como la declara el NIF y el contenido (Leido).</summary>
    Public Structure XmlDeclarado
        Public ReadOnly Estado As EstadoXmlDeclarado
        Public ReadOnly Ruta As String
        Public ReadOnly Contenido As String
        Public Sub New(estado As EstadoXmlDeclarado, ruta As String, contenido As String)
            Me.Estado = estado : Me.Ruta = ruta : Me.Contenido = contenido
        End Sub
    End Structure

    ''' <summary>S5 F2 P2 (propuesta_raiz.md 5.1, rev-r-37 / rev-r-40): el XML que declara el NIF y SOLO ese - el vinculo que el motor lee
    ''' (TryGetSmpPhysicsXmlPath), nunca el sidecar de Outfit Studio - con tres resultados distintos: NoDeclara, DeclaradoNoLeido, Leido.
    ''' La ruta se lee como la lee el juego: FilesDictionary (suelto y archivos) y, si no esta ahi, el disco bajo
    ''' <paramref name="raizDeDatos"/> (lo suelto que el juego tambien ve: un archivo que un gestor de mods deja con la app abierta; rev-r-40).
    ''' Sus lectores: ResolverXmlDeFisica (WM) y la sede de los huesos movidos (GameAttachLaw.MovedBoneWorlds).</summary>
    Public Shared Function LeerXmlDeclarado(nif As Nifcontent_Class_Manolo, Optional raizDeDatos As String = Nothing) As XmlDeclarado
        Dim fallo As Boolean
        Return LeerRutaDeclarada(nif?.TryGetSmpPhysicsXmlPath(), raizDeDatos, fallo)
    End Function

    ''' <summary>El cuerpo de <see cref="LeerXmlDeclarado"/> sobre la ruta que declara el NIF (una sola ley para los dos lectores: ella y
    ''' <see cref="HuesosDeFisica"/>); <paramref name="fallo"/> como en LeerPorRutaRelativa.</summary>
    Private Shared Function LeerRutaDeclarada(ruta As String, raizDeDatos As String, ByRef fallo As Boolean) As XmlDeclarado
        fallo = False
        If String.IsNullOrWhiteSpace(ruta) Then Return New XmlDeclarado(EstadoXmlDeclarado.NoDeclara, Nothing, Nothing)
        Dim raw = LeerPorRutaRelativa(SinPrefijoData(ruta), raizDeDatos, fallo)
        If raw IsNot Nothing AndAlso EsXmlValido(raw) Then Return New XmlDeclarado(EstadoXmlDeclarado.Leido, ruta, raw)
        Return New XmlDeclarado(EstadoXmlDeclarado.DeclaradoNoLeido, ruta, Nothing)
    End Function

    ''' <summary>El resultado de <see cref="HuesosDeFisica"/>: la lectura del XML que declara el NIF y, si es Leido, los huesos que nombra
    ''' (<see cref="NombresDeHueso"/>; <see cref="Parseo"/> False = Leido y no se pudo parsear). <see cref="Nombres"/> es de solo lectura:
    ''' el mismo conjunto lo reparten todas las llamadas que aciertan la memoria.</summary>
    Friend Structure HuesosDeclarados
        Public ReadOnly Xml As XmlDeclarado
        Public ReadOnly Nombres As IReadOnlySet(Of String)
        Public ReadOnly Parseo As Boolean
        Public Sub New(xml As XmlDeclarado, nombres As IReadOnlySet(Of String), parseo As Boolean)
            Me.Xml = xml : Me.Nombres = nombres : Me.Parseo = parseo
        End Sub
    End Structure

    ''' <summary>Lo que se leyo la ultima vez para un NIF (por referencia: ConditionalWeakTable, sin retener el NIF): la ruta que declaraba, la
    ''' raiz de datos, el sello de la lectura y el resultado. Inmutable: se reemplaza entero.</summary>
    Private NotInheritable Class HuesosMemorizados
        Public ReadOnly Ruta As String
        Public ReadOnly Raiz As String
        Public ReadOnly Sello As SelloDeLectura
        Public ReadOnly Valor As HuesosDeclarados
        Public Sub New(ruta As String, raiz As String, sello As SelloDeLectura, valor As HuesosDeclarados)
            Me.Ruta = ruta : Me.Raiz = raiz : Me.Sello = sello : Me.Valor = valor
        End Sub
    End Class

    ''' <summary>El sello de lo que <see cref="LeerPorRutaRelativa(String, String)"/> leeria: sus DOS fuentes, con la ley de vigencia de
    ''' FilesDictionary (IdentidadDeLectura para el diccionario; SelloSuelto, fecha UTC y largo, para el archivo bajo la raiz de datos, o su
    ''' ausencia). Las dos siempre, aunque la segunda se lea solo si la primera da vacio: el sello no adivina cual de las dos va a mandar.</summary>
    Private Structure SelloDeLectura
        Public Diccionario As FilesDictionary_class.IdentidadDeLectura
        Public RutaDisco As String
        Public Disco As FilesDictionary_class.SelloSuelto?
        Public Shared Function Iguales(a As SelloDeLectura, b As SelloDeLectura) As Boolean
            If Not FilesDictionary_class.IdentidadDeLectura.Iguales(a.Diccionario, b.Diccionario) Then Return False
            If Not String.Equals(a.RutaDisco, b.RutaDisco, StringComparison.OrdinalIgnoreCase) Then Return False
            If Not a.Disco.HasValue AndAlso Not b.Disco.HasValue Then Return True
            Return FilesDictionary_class.SelloSuelto.Iguales(a.Disco, b.Disco)
        End Function
        ''' <summary>False si no se pudo sellar (una ruta que el sistema de archivos rechaza): esa lectura no se memoriza.</summary>
        Public Shared Function Leer(rel As String, raizDeDatos As String, ByRef sello As SelloDeLectura) As Boolean
            sello = New SelloDeLectura()
            Try
                sello.Diccionario = FilesDictionary_class.IdentidadDeLecturaDe(rel)
                If Not String.IsNullOrEmpty(raizDeDatos) Then
                    sello.RutaDisco = IO.Path.Combine(raizDeDatos, rel)
                    sello.Disco = FilesDictionary_class.SelloSuelto.Leer(sello.RutaDisco)
                End If
                Return True
            Catch
                Return False
            End Try
        End Function
    End Structure

    Private Shared ReadOnly _huesos As New Runtime.CompilerServices.ConditionalWeakTable(Of Nifcontent_Class_Manolo, HuesosMemorizados)()
    Private Shared _lecturasDeHuesos As Long

    ''' <summary>Cuantas veces <see cref="HuesosDeFisica"/> leyo el XML (no acerto la memoria) en este proceso. Lo lee ParityGate moved-bones
    ''' [s6f-smp-cache] como control de sujeto (que la llamada juzgada acerto o leyo); no decide nada.</summary>
    Friend Shared ReadOnly Property LecturasDeHuesos As Long
        Get
            Return Threading.Interlocked.Read(_lecturasDeHuesos)
        End Get
    End Property

    ''' <summary>rev-L2-2 del cierre S5 (medido: impl\out\s5lote\l22\l22_medida.txt, el XML ~1/3 de cada reconstruccion de buckets): la
    ''' lectura de <see cref="LeerXmlDeclarado"/> y sus <see cref="NombresDeHueso"/>, MEMORIZADA por (NIF por referencia, ruta que declara,
    ''' raiz de datos) y validada en cada llamada por el sello de lo que se leeria (<see cref="SelloDeLectura"/>: la ley de vigencia de
    ''' FilesDictionary, fecha UTC y largo del suelto, generacion del archive): un XML que un gestor de mods reescribe con la app abierta se
    ''' vuelve a leer en la reconstruccion siguiente (rev-r-40). Solo se memoriza una lectura atribuible: sin excepcion y con el sello igual
    ''' antes y despues (el bracket de File_Location.GetBytes). Su lector: GameAttachLaw.MovedBoneWorlds (AssignMovedBones).</summary>
    Friend Shared Function HuesosDeFisica(nif As Nifcontent_Class_Manolo, Optional raizDeDatos As String = Nothing) As HuesosDeclarados
        Dim ruta = nif?.TryGetSmpPhysicsXmlPath()
        If String.IsNullOrWhiteSpace(ruta) Then Return New HuesosDeclarados(New XmlDeclarado(EstadoXmlDeclarado.NoDeclara, Nothing, Nothing), Nothing, False)
        Dim rel = SinPrefijoData(ruta)
        Dim sello0 As SelloDeLectura
        Dim sellado = SelloDeLectura.Leer(rel, raizDeDatos, sello0)
        Dim previa As HuesosMemorizados = Nothing
        If sellado AndAlso _huesos.TryGetValue(nif, previa) AndAlso String.Equals(previa.Ruta, ruta, StringComparison.Ordinal) AndAlso
           String.Equals(previa.Raiz, raizDeDatos, StringComparison.OrdinalIgnoreCase) Then
            Dim vigente = SelloDeLectura.Iguales(previa.Sello, sello0)
#If DEBUG Then
            ' ParityGate moved-bones [s6f-smp-cache] directed mutant: the memory without its validation (a XML rewritten between two rebuilds
            ' keeps the bones of the first read).
            If Fo4GBufferConstants.GateMutantOn("smp-cache-undated") Then vigente = True
#End If
            If vigente Then Return previa.Valor
        End If
        Threading.Interlocked.Increment(_lecturasDeHuesos)
        Dim fallo As Boolean
        Dim x = LeerRutaDeclarada(ruta, raizDeDatos, fallo)
        Dim parseo As Boolean
        Dim nombres As HashSet(Of String) = If(x.Estado = EstadoXmlDeclarado.Leido, NombresDeHueso(x.Contenido, parseo), Nothing)
        Dim valor As New HuesosDeclarados(x, nombres, parseo)
        Dim sello1 As SelloDeLectura
        If sellado AndAlso Not fallo AndAlso SelloDeLectura.Leer(rel, raizDeDatos, sello1) AndAlso SelloDeLectura.Iguales(sello0, sello1) Then
            _huesos.AddOrUpdate(nif, New HuesosMemorizados(ruta, raizDeDatos, sello0, valor))
        End If
        Return valor
    End Function

    ''' <summary>S5 F2 P2: los huesos que el XML de fisica nombra, <c>&lt;bone name="X"&gt;</c>, leidos con XDocument como
    ''' <see cref="NombresDeShape"/> y con su mismo contrato (Trim + OrdinalIgnoreCase, como el pool de nombres de Skyrim SE): un conjunto
    ''' VACIO con <paramref name="parseo"/> False es "no pude parsearlo", no "no nombra ninguno".</summary>
    Public Shared Function NombresDeHueso(xml As String, ByRef parseo As Boolean) As HashSet(Of String)
        Dim salida As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        parseo = False
        If String.IsNullOrWhiteSpace(xml) Then Return salida
        Dim doc As XDocument
        Try
            doc = XDocument.Parse(xml)
        Catch
            Return salida
        End Try
        parseo = True
        For Each el In doc.Descendants()
            If Not el.Name.LocalName.Equals("bone", StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim a = el.Attribute("name")
            If a IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(a.Value) Then salida.Add(a.Value.Trim())
        Next
        Return salida
    End Function

    ''' <summary>Los nombres de shape que el XML referencia. Conjunto VACÍO si el XML no se pudo parsear o
    ''' no nombra ninguna — y esa distinción importa: "no pude leerlo" no es "no referencia nada", por eso
    ''' el llamador tiene que mirar <paramref name="parseo"/> antes de concluir.</summary>
    Public Shared Function NombresDeShape(xml As String, ByRef parseo As Boolean) As HashSet(Of String)
        Dim salida As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        parseo = False
        If String.IsNullOrWhiteSpace(xml) Then Return salida
        Dim doc As XDocument
        Try
            doc = XDocument.Parse(xml)
        Catch
            Return salida
        End Try
        parseo = True
        For Each el In doc.Descendants()
            Dim ln = el.Name.LocalName
            If Not (ln.Equals("per-vertex-shape", StringComparison.OrdinalIgnoreCase) OrElse
                    ln.Equals("per-triangle-shape", StringComparison.OrdinalIgnoreCase)) Then Continue For
            Dim a = el.Attribute("name")
            If a IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(a.Value) Then salida.Add(a.Value.Trim())
        Next
        Return salida
    End Function

    ''' <summary>Renombra en el XML la shape <paramref name="viejo"/> a <paramref name="nuevo"/> en los MISMOS dos tags y
    ''' con la MISMA comparacion que <see cref="NombresDeShape"/> (Trim + OrdinalIgnoreCase: los nombres del motor son
    ''' BSFixedString, sin mayusculas — SystemBuilder.cpp:347-348; el Trim es la regla existente de NombresDeShape).
    ''' <para>⛔ CONTRATO: el string de salida es el de entrada salvo los spans CRUDOS de los valores renombrados. No se
    ''' re-serializa el documento (XmlDocument cambiaria comillas, entidades, elementos vacios y la declaracion). La
    ''' codificacion y el BOM del archivo los decide quien lo escribe (Save del proyecto), no esta funcion.</para>
    ''' <para>Ubicacion: <c>IXmlLineInfo</c> da linea/columna del NOMBRE del atributo, contando como un salto
    ''' <c>\r\n</c>, <c>\r</c> o <c>\n</c> (normalizacion de fin de linea, XML 1.0 §2.11) y columnas en chars del
    ''' texto; desde ahi se escanea <c>name</c>, espacios, <c>=</c>, espacios y la comilla hasta el valor crudo. La
    ''' decision usa el valor DECODIFICADO; se reemplaza el span crudo (entidades incluidas), conservando los espacios
    ''' literales alrededor del nucleo.</para></summary>
    ''' <returns>(xml resultante, valores renombrados, si el XML se pudo parsear). Si no parsea, se devuelve el
    ''' original intacto con Parseo = False.</returns>
    Public Shared Function RenombrarShape(xml As String, viejo As String, nuevo As String) As (Xml As String, Cambios As Integer, Parseo As Boolean)
        If String.IsNullOrEmpty(xml) Then Return (xml, 0, True)
        If String.IsNullOrWhiteSpace(viejo) Then Throw New ArgumentException("The old name cannot be empty.", NameOf(viejo))
        If String.IsNullOrEmpty(nuevo) Then Throw New ArgumentException("The new name cannot be empty.", NameOf(nuevo))
        Dim objetivo = viejo.Trim()

        Dim inicios As New List(Of Integer) From {0}
        Dim i = 0
        While i < xml.Length
            Dim c = xml(i)
            If c = ControlChars.Cr Then
                If i + 1 < xml.Length AndAlso xml(i + 1) = ControlChars.Lf Then i += 1
                inicios.Add(i + 1)
            ElseIf c = ControlChars.Lf Then
                inicios.Add(i + 1)
            End If
            i += 1
        End While

        Dim spans As New List(Of (Inicio As Integer, Largo As Integer, Comilla As Char))
        Try
            ' DTD prohibido: la MISMA definicion de "parseable" que NombresDeShape (XDocument.Parse lo prohibe).
            Dim opciones As New System.Xml.XmlReaderSettings With {.DtdProcessing = System.Xml.DtdProcessing.Prohibit}
            Using sr As New IO.StringReader(xml)
                Using rd = System.Xml.XmlReader.Create(sr, opciones)
                    Dim info = DirectCast(rd, System.Xml.IXmlLineInfo)
                    While rd.Read()
                        If rd.NodeType <> System.Xml.XmlNodeType.Element Then Continue While
                        Dim ln = rd.LocalName
                        If Not (ln.Equals("per-vertex-shape", StringComparison.OrdinalIgnoreCase) OrElse
                                ln.Equals("per-triangle-shape", StringComparison.OrdinalIgnoreCase)) Then Continue While
                        If Not rd.MoveToAttribute("name") Then Continue While
                        If String.Equals(rd.Value.Trim(), objetivo, StringComparison.OrdinalIgnoreCase) Then
                            spans.Add(ValorCrudoDelAtributo(xml, inicios(info.LineNumber - 1) + info.LinePosition - 1, "name"))
                        End If
                        rd.MoveToElement()
                    End While
                End Using
            End Using
        Catch ex As System.Xml.XmlException
            Return (xml, 0, False)
        Catch ex As InvalidOperationException
            ' La posicion que da el lector no cae en el atributo (p.ej. un U+FEFF inicial que el lector salta): no se
            ' puede ubicar el span crudo sin adivinar. Es "no se pudo", nunca una excepcion para el llamador (Merge
            ' llama a mitad de camino y su contrato es no lanzar).
            Return (xml, 0, False)
        End Try

        Dim sb As New Text.StringBuilder(xml)
        For Each s In spans.OrderByDescending(Function(x) x.Inicio)
            Dim crudo = xml.Substring(s.Inicio, s.Largo)
            Dim delante = crudo.Length - crudo.TrimStart(EspaciosXml).Length
            Dim detras = crudo.Length - crudo.TrimEnd(EspaciosXml).Length
            Dim largoNucleo = Math.Max(0, s.Largo - delante - detras)
            sb.Remove(s.Inicio + delante, largoNucleo)
            sb.Insert(s.Inicio + delante, EscaparValorDeAtributo(nuevo, s.Comilla))
        Next
        Return (sb.ToString(), spans.Count, True)
    End Function

    Private Shared ReadOnly EspaciosXml As Char() = {" "c, ControlChars.Tab, ControlChars.Cr, ControlChars.Lf}

    ''' <summary>Desde <paramref name="offsetNombre"/> (primer char del nombre del atributo) escanea
    ''' <c>nombre S? = S? comilla valor comilla</c> (XML 1.0 [41] Attribute, [25] Eq) y devuelve el span del valor crudo.</summary>
    Private Shared Function ValorCrudoDelAtributo(xml As String, offsetNombre As Integer, nombre As String) As (Inicio As Integer, Largo As Integer, Comilla As Char)
        If String.CompareOrdinal(xml, offsetNombre, nombre, 0, nombre.Length) <> 0 Then
            Throw New InvalidOperationException($"The XML reader position does not point to the '{nombre}' attribute.")
        End If
        Dim j = offsetNombre + nombre.Length
        While j < xml.Length AndAlso EspaciosXml.Contains(xml(j)) : j += 1 : End While
        If j >= xml.Length OrElse xml(j) <> "="c Then Throw New InvalidOperationException($"Malformed '{nombre}' attribute.")
        j += 1
        While j < xml.Length AndAlso EspaciosXml.Contains(xml(j)) : j += 1 : End While
        If j >= xml.Length OrElse (xml(j) <> """"c AndAlso xml(j) <> "'"c) Then Throw New InvalidOperationException($"Malformed '{nombre}' attribute.")
        Dim comilla = xml(j)
        Dim inicio = j + 1
        Dim fin = xml.IndexOf(comilla, inicio)
        If fin < 0 Then Throw New InvalidOperationException($"Malformed '{nombre}' attribute.")
        Return (inicio, fin - inicio, comilla)
    End Function

    ''' <summary>Valor de atributo escapado para ir entre <paramref name="comilla"/> (XML 1.0 [10] AttValue: ni
    ''' <c>&lt;</c>, ni <c>&amp;</c> suelto, ni la comilla que lo delimita).</summary>
    Private Shared Function EscaparValorDeAtributo(valor As String, comilla As Char) As String
        Dim s = valor.Replace("&", "&amp;").Replace("<", "&lt;")
        Return If(comilla = """"c, s.Replace("""", "&quot;"), s.Replace("'", "&apos;"))
    End Function
End Class

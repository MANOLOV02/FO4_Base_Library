Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports System.Linq

' =============================================================================
' Enumera las animaciones (clips) reproducibles de un NPC/raza: carga los behavior
' .hkx resueltos (RaceBehaviorResolver) y junta todos los hkbClipGenerator con su
' contexto (Role del subgraph + behavior de origen), deduplicados por archivo de clip.
'
' El caller inyecta el loader (Func path→bytes) que sabe de FilesDictionary (BA2+loose).
' Las referencias internas usan .hkt; los archivos reales son .hkx → se normaliza y se
' prueban candidatos (con/sin "Meshes\", .hkx/.hkt). El clip resultante (.hkx) se reproduce
' con HkxPoseImport sobre el skeleton de la raza.
' =============================================================================

Public NotInheritable Class BehaviorClipEnumerator
    Private Sub New()
    End Sub

    ''' <summary>Enumera los clips que el actor de <paramref name="rb"/> puede reproducir. loadBehaviorHkx recibe un path lógico
    ''' ("Actors\…\X.hkx") y devuelve los bytes (o Nothing) — el caller resuelve vía FilesDictionary. Devuelve los clips deduplicados por
    ''' variante (archivo, crop, velocidad, modo, generador sincronizado), con Roles/behaviors de origen.
    ''' <para>pre-S7 paso 5 (5.3), Fallout 4 (re\paso5\afd\re_afd.md; adenda poses por raza §1):</para>
    ''' <list type="bullet">
    ''' <item>Behavior raíz del proyecto: cada hkbClipGenerator liga por <see cref="ArchivoDeLaRaiz"/> (0x14139E930).</item>
    ''' <item>Subgrafos alcanzables (rb.Subgraphs, ya elegidos por la ley de cubetas): cada clip de sus behaviors liga por su lista de
    ''' AnimationFileData (<see cref="ListaDelSubgrafo"/>), o sin lista por sus carpetas SAPT (0x1413A25E0).</item>
    ''' <item>IDLE de la ley (P-PR1 «A + B de sus grafos»): DNAM entre los behaviors del actor, evento declarado por el grafo, GNAM expandido.</item>
    ''' </list>
    ''' Un clip que no encuentra archivo recibe en el juego la pose de referencia del esqueleto (0x1414B2BE0): no se ofrece.
    ''' Skyrim SE: el archivo de cada clip lo da el personaje del proyecto (adenda § rv-22); un clip de un BSSynchronizedClipGenerator se
    ''' ofrece con su prefijo y su papel, si la raza lo puede reproducir (S8 6.2; <see cref="LeyDePareadosSse"/>).</summary>
    Public Shared Function EnumerateClips(rb As ResolvedRaceBehavior,
                                          loadBehaviorHkx As Func(Of String, Byte())) As List(Of ResolvedAnimationClip)
        Dim result As New List(Of ResolvedAnimationClip)
        If IsNothing(rb) OrElse loadBehaviorHkx Is Nothing Then Return result
        ' a race without a project for the sex (Fallout 4's workshop armor racks): the engine builds no graph (0x140E146B1..C8), so nothing plays - neither the
        ' subgraphs the race lists, which hang from the project's graph
        If String.IsNullOrWhiteSpace(rb.Project) Then Return result
        Dim actorRoot = DirName(rb.Project)
        Dim existe = Function(ruta As String) LoadFirstHkxCandidate(loadBehaviorHkx, ruta) IsNot Nothing
        ' the project's character, read once: its root behavior, Skyrim SE's clip files, Fallout 4's bundles and the mirror of both games
        Dim personaje = LeerPersonaje(rb.Project, loadBehaviorHkx, actorRoot)
        Dim rootBeh = RaizDelPersonaje(personaje, actorRoot)
        ' The mirror (approved 16-dec, re\espejo\re_espejo.md): every clip generator of the actor's graph plays under the actor's character
        ' setup, so a FLAG_MIRROR generator mirrors with THIS character's mirroredSkeletonInfo (Skyrim SE [[setup+0x40]+0xA0], 0x140AFFED6;
        ' Fallout 4 [[setup+0x40]+0xB8], 0x141489E70), whichever behavior (root, subgraph, reference) holds it.
        Dim rec As New Recorrido With {.Rb = rb, .Loader = loadBehaviorHkx, .Espejo = If(personaje Is Nothing, Nothing, personaje.Espejo), .Result = result}
        Dim carpetaDelProyecto = DirName(CanonHkx(rb.Project))

        If Config_App.Current.Game <> Config_App.Game_Enum.Fallout4 Then
            ' Skyrim SE (unit 16, rv-22): sin personaje legible no hay grafo ni archivo: el actor no reproduce nada (adenda § rv-22, punto 1).
            Dim archivosSse = If(ArchivosDelPersonajeSse(personaje, rb.Project), New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase))
            ' the file the character gives must be in the load order: a clip whose file is not there has nothing to sample, so it is not
            ' offered - as in Fallout 4 (the bound file is checked the same way). Measured (8-dec, paso 5d): the humanoid characters of
            ' DefaultMale/DefaultFemale name 7 such files (DLC01TrailerWalkForward, IdleValericaWalkForward and 5 Human&Werewolf paired
            ' killmoves) that no archive or loose folder of the installed load order holds.
            Dim animSetSse = BuildAnimExistenceSet()
            Dim porPersonaje = Function(animationName As String) As String
                                   Dim f As String = Nothing
                                   Return If(archivosSse.TryGetValue(ClaveDelClipSse(animationName), f) AndAlso animSetSse.Contains(f), f, "")
                               End Function
            If rootBeh <> "" Then
                rec.Raiz = PareadosDelProyecto(rb.Project, loadBehaviorHkx, rec.GraphCache).Raiz
                rec.ArchivoPorIndice = Function(i As Integer) As String
                                           Dim f = ArchivoDeLaAnimacion(personaje, rb.Project, i)
                                           Return If(animSetSse.Contains(f), f, "")
                                       End Function
                EnumBehaviorClips(rootBeh, carpetaDelProyecto, porPersonaje, "Core", "Normal", False, rec.BajoPareado(rootBeh, carpetaDelProyecto), rec,
                                  New HashSet(Of String)(StringComparer.OrdinalIgnoreCase), 0)
            End If
            UnificarPorArchivo(result)
            Return result
        End If

        rec.EventosDePareados = EventosDeSyncAnimData(loadBehaviorHkx)

        ' (1) Behavior raíz del proyecto (0x14131E6D0 -> 0x1413985E0 -> 0x14139E930).
        If rootBeh <> "" Then
            Dim ligadas As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Dim raiz = Function(animationName As String) ArchivoDeLaRaiz(animationName, personaje, DirName(NormHkx(rb.Project)), ligadas, existe)
            EnumBehaviorClips(rootBeh, carpetaDelProyecto, raiz, "Core", "Normal", False, rec.BajoPareado(rootBeh, carpetaDelProyecto), rec,
                              New HashSet(Of String)(StringComparer.OrdinalIgnoreCase), 0)
        End If

        ' (2) Subgrafos alcanzables de tercera persona.
        Dim listas = ListasDeAnimationFileData(loadBehaviorHkx)
        For Each sg In rb.Subgraphs
            Dim actorKw = sg.Sakd.ToList()
            Dim axis = StateAxisLabel(actorKw)
            Dim reqFemale = actorKw.Any(Function(k) RaceBehaviorResolver.KeywordType(k) = RaceBehaviorResolver.KwTypeAnimGender)
            Dim lista = ListaDelSubgrafo(sg, listas)
            Dim porLista As Func(Of String, String)
            If lista IsNot Nothing Then
                porLista = Function(animationName As String) As String
                               Dim f As String = Nothing
                               Return If(lista.TryGetValue(NombreSinCarpetaNiExtension(animationName), f), f, "")
                           End Function
            Else
                Dim carpetas = sg.Carpetas
                porLista = Function(animationName As String) ArchivoPorCarpetas(animationName, carpetas, existe)
            End If
            EnumBehaviorClips(NormHkx(sg.Behavior), Nothing, porLista, RoleName(sg.Rol), axis, reqFemale, rec.BajoPareado(NormHkx(sg.Behavior), Nothing), rec,
                              New HashSet(Of String)(StringComparer.OrdinalIgnoreCase), 0)
        Next

        ' (3) IDLE de la ley (adenda §1.3). El DNAM se compara con la ruta completa contra las claves del actor: el behavior raíz del proyecto
        ' del sexo crudo (0x14064BA90 -> 0x1406530E0) y los behaviors de sus subgrafos cargados (0x14064BBC0). El evento (ENAM) lo tiene que
        ' declarar algún behavior que el actor carga desde esas claves (hkbBehaviorGraphStringData.eventNames).
        Dim claves As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim raizIdles = RaizDeLosIdles(rb, loadBehaviorHkx)
        Dim conOrigen As New List(Of (Ruta As String, CarpetaDelProyecto As String))
        If raizIdles <> "" Then claves.Add(CanonHkx(raizIdles)) : conOrigen.Add((CanonHkx(raizIdles), DirName(CanonHkx(rb.ProyectoDeLosIdles))))
        For Each sg In rb.Subgraphs : claves.Add(CanonHkx(NormHkx(sg.Behavior))) : conOrigen.Add((CanonHkx(NormHkx(sg.Behavior)), Nothing)) : Next
        Dim eventos = EventosDeLosBehaviors(conOrigen, loadBehaviorHkx, rec.GraphCache)
        Dim carpetas3 = rb.Subgraphs.SelectMany(Function(s) s.Carpetas).Where(Function(p) Not String.IsNullOrWhiteSpace(p)).
                        Select(Function(p) CanonHkx(p.Replace("/"c, "\"c).TrimEnd("\"c))).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        Dim animSet = BuildAnimExistenceSet()
        ' El comodín de un GNAM se busca dentro de su carpeta: un índice por carpeta, armado una vez por enumeración.
        Dim porCarpeta As New Dictionary(Of String, List(Of String))(StringComparer.OrdinalIgnoreCase)
        For Each f In animSet
            Dim fd = f.LastIndexOf("\"c)
            Dim k = If(fd >= 0, f.Substring(0, fd), "")
            Dim l As List(Of String) = Nothing
            If Not porCarpeta.TryGetValue(k, l) Then l = New List(Of String) : porCarpeta(k) = l
            l.Add(f)
        Next
        Dim archivosVistos As New HashSet(Of String)(result.Select(Function(c) c.AnimationFile), StringComparer.OrdinalIgnoreCase)
        For Each ia In rb.IdleAnimations
            If Not claves.Contains(CanonHkx(NormHkx(ia.Dnam))) Then Continue For
            If Not eventos.Contains(ia.Category) Then Continue For
            For Each f In ExpandirGnam(ia.GnamPattern, carpetas3, rb.ActorKeywords, animSet, porCarpeta)
                If Not archivosVistos.Contains(f) Then AddIdleClip(f, ia.Category, ia.Camino, archivosVistos, result)
            Next
        Next
        UnificarPorArchivo(result)
        Return result
    End Function

    ''' <summary>El archivo de un clip del behavior raíz de Fallout 4 (0x14139E930; re_afd.md §2.3):
    ''' <list type="bullet">
    ''' <item>mapa A de los bundles del personaje (animationBundleNameData +0x30 / animationBundleFilenameData +0x40): clave =
    ''' 0x1414B6ED0(asset) = desde la última '\' en minúsculas, o el nombre entero; valor = filenameData[i][j] si no es vacío, si no el asset;
    ''' clave repetida: gana el último (0x14139D110);</item>
    ''' <item>clave del clip = strrchr(animationName, '\') en minúsculas ASCII, o el nombre entero con su caja (0x14139ECFE..ED39); si la clave
    ''' ya se ligó en este grafo, reusa el archivo del primero (0x14139ED4B..ED91);</item>
    ''' <item>archivo = A[clave], o el animationName del clip (0x14139EDAA..EE47); ruta = carpeta del proyecto + animationPath + archivo,
    ''' normalizada (0x14167F0B0: '..\' sube); carga por nombre (0x14139B720), .hkt y si no .hkx.</item>
    ''' </list>
    ''' Archivo ausente: la pose de referencia (0x1414AEE70..94 -> 0x1414B2BE0), "" (no se ofrece).</summary>
    Private Shared Function ArchivoDeLaRaiz(animationName As String, personaje As PersonajeDelProyecto, carpetaDelProyecto As String,
                                            ligadas As Dictionary(Of String, String), existe As Func(Of String, Boolean)) As String
        If String.IsNullOrEmpty(animationName) Then Return ""
        Dim k = animationName.LastIndexOf("\"c)
        Dim clave = If(k >= 0, animationName.Substring(k).ToLowerInvariant(), animationName)
        Dim ya As String = Nothing
        If ligadas.TryGetValue(clave, ya) Then Return ya
        Dim archivo = animationName
        If personaje IsNot Nothing AndAlso personaje.Bundles IsNot Nothing Then
            Dim b As String = Nothing
            If personaje.Bundles.TryGetValue(clave, b) AndAlso Not String.IsNullOrEmpty(b) Then archivo = b
        End If
        Dim carpeta = carpetaDelProyecto
        If personaje IsNot Nothing AndAlso Not String.IsNullOrEmpty(personaje.AnimationPath) Then carpeta = carpeta & "\" & personaje.AnimationPath
        Dim ruta = CanonHkx(ResolveActorRelative(carpeta, archivo.Replace("/"c, "\"c)))
        Dim r = If(ruta <> "" AndAlso existe(ruta), ruta, "")
        ligadas(clave) = r
        Return r
    End Function

    ''' <summary>Subgrafo sin lista (re_afd.md §2.2.4): por cada carpeta SAPT, en orden, junta(carpeta, nombre de archivo con extensión)
    ''' (0x1413A2602..61B -> 0x14167EC80) y corta en la primera que responde (0x1413A25E0).</summary>
    Private Shared Function ArchivoPorCarpetas(animationName As String, carpetas As IReadOnlyList(Of String), existe As Func(Of String, Boolean)) As String
        If String.IsNullOrEmpty(animationName) Then Return ""
        Dim n = animationName.Replace("/"c, "\"c)
        Dim nombre = n.Substring(n.LastIndexOf("\"c) + 1)
        For Each c In carpetas
            If String.IsNullOrWhiteSpace(c) Then Continue For
            Dim ruta = CanonHkx(c.Replace("/"c, "\"c).TrimEnd("\"c) & "\" & nombre)
            If existe(ruta) Then Return ruta
        Next
        Return ""
    End Function

    ''' <summary>La clave del mapa de animaciones de un subgrafo y de la búsqueda de un clip (0x1413A3270, 0x14138E5FA..63A): lo que sigue a
    ''' la última '\' o '/' (0x14167EDC0 -> 0x14167F850) sin lo que sigue al último '.' (0x14167EF20); sin caja (BSFixedString).</summary>
    Friend Shared Function NombreSinCarpetaNiExtension(ruta As String) As String
        If String.IsNullOrEmpty(ruta) Then Return ""
        Dim i = Math.Max(ruta.LastIndexOf("\"c), ruta.LastIndexOf("/"c))
        Dim n = ruta.Substring(i + 1)
        Dim p = n.LastIndexOf("."c)
        Return If(p >= 0, n.Substring(0, p), n)
    End Function

    ''' <summary>BSCRC32 (0x141659070): polinomio 0xEDB88320, valor inicial 0, sin XOR final.</summary>
    Friend Shared Function BsCrc32(texto As String) As UInteger
        Return BsCrc32(Text.Encoding.Latin1.GetBytes(texto))
    End Function

    ''' <summary>BSCRC32 sobre bytes, la UNICA sede del CRC32 del motor: el de un texto (0x141659070) y el de una clave de 4 bytes en little
    ''' endian (0x141659290: la tabla de 0x14267B390, la reflejada de 0xEDB88320; valor inicial r8 = 0; sin XOR final; la clave de la tabla
    ''' dispersa de los morfos de cara del NPC, pre-S7 FMRS, FaceMorphBoneLaw.OrdenDeLaCarga). Polinomio 0xEDB88320, valor inicial 0, sin XOR
    ''' final: bit a bit da lo mismo que la tabla.</summary>
    Friend Shared Function BsCrc32(bytes As Byte()) As UInteger
        Dim c As UInteger = 0UI
        For Each b In bytes
            c = c Xor b
            For i = 0 To 7
                c = If((c And 1UI) <> 0UI, (c >> 1) Xor &HEDB88320UI, c >> 1)
            Next
        Next
        Return c
    End Function

    ''' <summary>La clave de AnimationFileData de un subgrafo (0x14125C9E0): BSCRC32(SGNM en minúsculas) en los 32 bits bajos y
    ''' BSCRC32(SAPT unidos con '|', 0x14125C610) en los altos, con la caja del BSFixedString del juego (el primero que se interna): se buscan
    ''' las dos formas y cada subgrafo encuentra una sola (adenda §1.5, rv-23).</summary>
    Friend Shared Function ClavesDelSubgrafo(sg As EntradaDeSubgrafo) As ULong()
        Dim bajo = CULng(BsCrc32(sg.Behavior.ToLowerInvariant()))
        Dim tal = String.Join("|", sg.Carpetas)
        Return {(CULng(BsCrc32(tal)) << 32) Or bajo, (CULng(BsCrc32(tal.ToLowerInvariant())) << 32) Or bajo}
    End Function

    ''' <summary>El mapa de animaciones de un subgrafo con lista (re_afd.md §2.2.2): clave = <see cref="NombreSinCarpetaNiExtension"/> de cada
    ''' entrada; si la clave ya está, queda la que estaba (0x1413A21B3). Sólo entran las que son animación por su contenido (0x14139AEB0); el
    ''' enumerador no abre cada archivo: las entradas de la lista que son behaviors son las que su recorrido carga como grafo (el gate
    ''' pose-race-law [prl-afd] mide que ningún clip liga a otra cosa). Nothing si el subgrafo no tiene lista (o N = 0, 0x1413876C3).</summary>
    Private Shared Function ListaDelSubgrafo(sg As EntradaDeSubgrafo, listas As Dictionary(Of ULong, List(Of String))) As Dictionary(Of String, String)
        Dim entradas As List(Of String) = Nothing
        For Each k In ClavesDelSubgrafo(sg)
            If listas.TryGetValue(k, entradas) Then Exit For
        Next
        If entradas Is Nothing Then Return Nothing
        Dim mapa As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each e In entradas
            Dim c = NombreSinCarpetaNiExtension(e)
            If Not mapa.ContainsKey(c) Then mapa(c) = CanonHkx(e)
        Next
        Return mapa
    End Function

    ''' <summary>Las listas de subgrafo de Meshes\AnimTextData\AnimationFileData\*.txt (recorrido 0x141386C90, parser 0x141387470; re_afd.md
    ''' §1.2): versión (atoi), bandera de subgrafo (atoi &gt; 0, versión ≥ 2), nombre (versión ≥ 3), la cuenta N y N rutas recortadas a la
    ''' derecha (0x14165BD80). Las de subgrafo se registran por _strtoui64 del nombre (0x14138781E -> 0x141386FA0); con N = 0 no se registran
    ''' (0x1413876C3); DirList.txt se saltea (0x1413874B1). Una vez por orden de carga.</summary>
    Friend Shared Function ListasDeAnimationFileData(loader As Func(Of String, Byte())) As Dictionary(Of ULong, List(Of String))
        Dim cache = Threading.Volatile.Read(_listasAfd)
        If cache IsNot Nothing Then Return cache
        Dim r As New Dictionary(Of ULong, List(Of String))
        Const Carpeta As String = "\animtextdata\animationfiledata\"
        For Each key In FilesDictionary_class.Dictionary.Keys.ToList()
            Dim i = key.IndexOf(Carpeta, StringComparison.OrdinalIgnoreCase)
            If i < 0 OrElse Not key.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) Then Continue For
            If String.Equals(key.Substring(i + Carpeta.Length), "dirlist.txt", StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim bytes = loader(key)
            If bytes Is Nothing Then Continue For
            Dim leer = LectorDeRenglones(bytes)
            Dim version = Atoi(leer())
            Dim esSubgrafo = version >= 2 AndAlso Atoi(leer()) > 0
            Dim nombre = If(version >= 3, leer(), "")
            Dim n = Atoi(leer())
            If Not esSubgrafo OrElse n <= 0 Then Continue For
            Dim entradas As New List(Of String)
            For k = 1 To n : entradas.Add(leer()) : Next
            Dim clave As ULong
            If ULong.TryParse(nombre.Trim(), clave) AndAlso Not r.ContainsKey(clave) Then r(clave) = entradas
        Next
        Threading.Volatile.Write(_listasAfd, r)
        Return r
    End Function

    Private Shared _listasAfd As Dictionary(Of ULong, List(Of String))
    Private Shared _eventosDeSync As HashSet(Of String)

    ''' <summary>The lines of a text file of AnimTextData, one per call, without the blanks at the end (0x14165BD80); "" past the last one.</summary>
    Private Shared Function LectorDeRenglones(bytes As Byte()) As Func(Of String)
        Dim lineas = Text.Encoding.Latin1.GetString(bytes).Split({vbLf}, StringSplitOptions.None)
        Dim p = 0
        Return Function() As String
                   Dim s = If(p < lineas.Length, lineas(p).TrimEnd(), "")
                   p += 1
                   Return s
               End Function
    End Function

    ''' <summary>Fallout 4's events of animations of two actors: the ones BGSSynchronizedAnimationManager loads from every file of
    ''' Meshes\AnimTextData\SyncAnimData\ but DirList.txt (0x140813770 -&gt; 0x1408156C0; S8 4): the version (atoi from the second character of the first
    ''' line, 0x1408157E6), over 1 the number of blocks (0x140815823), and for each block (0x140813AE0) its events - name, number, translation and rotation, and
    ''' three more lines up to version 3 (0x140813F4A) - and, from version 3, its numbers (0x1408141C3). Once per load order.</summary>
    Friend Shared Function EventosDeSyncAnimData(loader As Func(Of String, Byte())) As HashSet(Of String)
        Dim r = Threading.Volatile.Read(_eventosDeSync)
        If r Is Nothing Then r = LeerSyncAnimData(loader) : Threading.Volatile.Write(_eventosDeSync, r)
        Return r
    End Function

    Private Shared Function LeerSyncAnimData(loader As Func(Of String, Byte())) As HashSet(Of String)
        Dim r As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Const Carpeta As String = "\animtextdata\syncanimdata\"
        For Each key In FilesDictionary_class.Dictionary.Keys.ToList()
            Dim i = key.IndexOf(Carpeta, StringComparison.OrdinalIgnoreCase)
            If i < 0 OrElse String.Equals(key.Substring(i + Carpeta.Length), "dirlist.txt", StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim bytes = loader(key)
            If bytes Is Nothing Then Continue For
            Dim leer = LectorDeRenglones(bytes)
            Dim primero = leer()
            Dim version = Atoi(If(primero.Length > 1, primero.Substring(1), ""))
            For b = 1 To If(version > 1, Atoi(leer()), 0)
                For ev = 1 To Atoi(leer())
                    r.Add(leer())
                    For k = 1 To If(version <= 3, 6, 3) : leer() : Next
                Next
                If version >= 3 Then
                    For n = 1 To Atoi(leer()) : leer() : Next
                End If
            Next
        Next
        r.Remove("")
        Return r
    End Function

    ''' <summary>atoi: los dígitos del principio (con signo), 0 si no hay.</summary>
    Private Shared Function Atoi(s As String) As Integer
        Dim t = If(s, "").TrimStart()
        Dim j = 0
        If j < t.Length AndAlso (t(j) = "-"c OrElse t(j) = "+"c) Then j += 1
        While j < t.Length AndAlso Char.IsDigit(t(j)) : j += 1 : End While
        Dim v As Integer
        Return If(Integer.TryParse(t.Substring(0, j), v), v, 0)
    End Function

    ''' <summary>Los eventos que declaran los behaviors que el actor carga desde <paramref name="claves"/> y sus referencias
    ''' (hkbBehaviorGraphStringData.eventNames): una transición sólo dispara con un evento de esa lista (adenda §1.3). Cada clave lleva su origen
    ''' (<see cref="RutaDeLaCita"/>): un behavior alcanzado por los dos se recorre una vez por cada uno.</summary>
    Private Shared Function EventosDeLosBehaviors(claves As IEnumerable(Of (Ruta As String, CarpetaDelProyecto As String)), loader As Func(Of String, Byte()),
                                                  graphCache As Dictionary(Of String, HkxObjectGraph_Class)) As HashSet(Of String)
        Dim r As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim visto As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim pila As New Stack(Of (Ruta As String, CarpetaDelProyecto As String))(claves)
        While pila.Count > 0
            Dim b = pila.Pop()
            If String.IsNullOrWhiteSpace(b.Ruta) OrElse Not visto.Add(b.Ruta & "|" & b.CarpetaDelProyecto) Then Continue While
            Dim g = GrafoDe(b.Ruta, loader, graphCache)
            If g Is Nothing Then Continue While
            For Each o In g.GetObjectsByClassName(Havok.Canon.Objects.HkObj_HkbBehaviorGraphStringData.NombreDeClase)
                Dim sd = Havok.Canon.Objects.HkObj_HkbBehaviorGraphStringData.Read(g, o)
                If sd IsNot Nothing AndAlso sd.EventNames IsNot Nothing Then r.UnionWith(sd.EventNames.Where(Function(e) e IsNot Nothing))
            Next
            For Each c In CitasDe(g, b.Ruta, b.CarpetaDelProyecto) : pila.Push((c.Ruta, b.CarpetaDelProyecto)) : Next
        End While
        Return r
    End Function

    ''' <summary>THE ONE LAW of the path of a behavior another one names (hkbBehaviorReferenceGenerator.behaviorName). It hangs from how the graph was loaded, not
    ''' from the name of a folder:
    ''' <list type="bullet">
    ''' <item>from the root of a project, both games: the folder of the project's .hkx + the name, with «..\» and «.\» resolved, the same folder at any depth
    ''' (Skyrim SE 0x140BE5C12..5C1B, Fallout 4 0x14139E510); <paramref name="carpetaDelProyecto"/>;</item>
    ''' <item>from a race's subgraph, Fallout 4 (<paramref name="carpetaDelProyecto"/> Nothing): the folder of the behavior that names it + the name's file
    ''' (0x1413A280A..2872).</item>
    ''' </list></summary>
    Friend Shared Function RutaDeLaCita(nombre As String, citante As String, carpetaDelProyecto As String) As String
        If String.IsNullOrWhiteSpace(nombre) Then Return ""
        Dim n = nombre.Replace("/"c, "\"c)
#If DEBUG Then
        ' ParityGate behavior-refs' mutant: from the folder of the behavior that names it (dies in [br-wolf])
        If carpetaDelProyecto IsNot Nothing AndAlso Fo4GBufferConstants.GateMutantOn("behavior-ref-from-citer") Then carpetaDelProyecto = DirName(citante)
#End If
        If carpetaDelProyecto Is Nothing Then Return CanonHkx(DirName(citante) & "\" & n.Substring(n.LastIndexOf("\"c) + 1))
        Return CanonHkx(JuntarRuta(carpetaDelProyecto, n))
    End Function

    ''' <summary>The behaviors a graph names, with the object that names each one. One that is not in the load order adds nothing, and is logged where it is
    ''' loaded (<see cref="GrafoDe"/>).</summary>
    Private Shared Iterator Function CitasDe(graph As HkxObjectGraph_Class, citante As String, carpetaDelProyecto As String) As IEnumerable(Of (Ruta As String, Objeto As HkxVirtualObjectGraph_Class))
        For Each o In graph.GetObjectsByClassName(Havok.Canon.Objects.HkObj_HkbBehaviorReferenceGenerator.NombreDeClase)
            Dim ruta = RutaDeLaCita(Havok.Canon.Objects.HkObj_HkbBehaviorReferenceGenerator.Read(graph, o)?.BehaviorName, citante, carpetaDelProyecto)
            If ruta <> "" Then Yield (ruta, o)
        Next
    End Function

    ' what the walk of the events takes from a behavior file, once per load order: each enumeration opens the graphs again
    Private Shared ReadOnly _pareadosPorBehavior As New Concurrent.ConcurrentDictionary(Of String, List(Of PareadoDelGrafo))(StringComparer.OrdinalIgnoreCase)
    Private Shared ReadOnly _clipsPareadosPorBehavior As New Concurrent.ConcurrentDictionary(Of String, HashSet(Of Integer))(StringComparer.OrdinalIgnoreCase)
    Private Shared ReadOnly _bajoPareadoPorRaiz As New Concurrent.ConcurrentDictionary(Of String, HashSet(Of String))(StringComparer.OrdinalIgnoreCase)
    Private Shared ReadOnly _pareadosPorProyecto As New Concurrent.ConcurrentDictionary(Of String, PareadosDeUnProyecto)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>Skyrim SE: the root behavior of a project's character (<see cref="CanonHkx"/>) and every event that reaches a synchronized generator of its graphs.
    ''' Once per load order.</summary>
    Friend Shared Function PareadosDelProyecto(proyecto As String, loader As Func(Of String, Byte()), Optional graphCache As Dictionary(Of String, HkxObjectGraph_Class) = Nothing) As PareadosDeUnProyecto
        Dim clave = CanonHkx(proyecto), ya As PareadosDeUnProyecto = Nothing
        If _pareadosPorProyecto.TryGetValue(clave, ya) Then Return ya
        Dim carpeta = DirName(clave)
        Dim r As New PareadosDeUnProyecto With {.Raiz = CanonHkx(RaizDelPersonaje(LeerPersonaje(proyecto, loader, DirName(proyecto)), carpeta))}
        Dim visto As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase), pila As New Stack(Of String)({r.Raiz})
        Dim grafos = If(graphCache, New Dictionary(Of String, HkxObjectGraph_Class)(StringComparer.OrdinalIgnoreCase))
        While pila.Count > 0
            Dim b = pila.Pop()
            If b = "" OrElse Not visto.Add(b) Then Continue While
            Dim g = GrafoDe(b, loader, grafos)
            If g Is Nothing Then Continue While
            For Each p In PareadosDelBehavior(b, g) : r.Eventos.UnionWith(p.Eventos) : Next
            For Each c In CitasDe(g, b, carpeta) : pila.Push(c.Ruta) : Next
        End While
        _pareadosPorProyecto(clave) = r
        Return r
    End Function

    Friend Shared Function PareadosDelBehavior(behFile As String, graph As HkxObjectGraph_Class) As List(Of PareadoDelGrafo)
        Return _pareadosPorBehavior.GetOrAdd(behFile, Function(k As String) PareadoDelGrafo.DelGrafo(graph))
    End Function

    ''' <summary>What <see cref="PareadosDelProyecto"/> gives.</summary>
    Friend NotInheritable Class PareadosDeUnProyecto
        Public Raiz As String = ""
        Public ReadOnly Eventos As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    End Class

    ''' <summary>The names (<see cref="NombreSinCarpetaNiExtension"/>) of the clips of two actors of every behavior graph of the load order, for a tool that opens
    ''' a file and has no graph (Wardrobe Manager): a paired file is one with the name of a paired clip's animationName (S8 6.8) - in Fallout 4, a clip an event of
    ''' SyncAnimData plays; in Skyrim SE, the one of a synchronized generator. The graphs are looked for outside the \animations\ folders, where the games' are. Once
    ''' per content of the dictionary (ScanGeneration).</summary>
    Public Shared Function NombresDePareados(loader As Func(Of String, Byte())) As HashSet(Of String)
        Dim generacion = FilesDictionary_class.ScanGeneration
        Dim ya = Threading.Volatile.Read(_nombresDePareados)
        If ya IsNot Nothing AndAlso ya.Item1 = generacion Then Return ya.Item2
        Dim eventos = If(Config_App.Current.Game = Config_App.Game_Enum.Fallout4, LeerSyncAnimData(loader), Nothing)
        Dim marca = Text.Encoding.ASCII.GetBytes(Havok.Canon.Objects.HkObj_HkbBehaviorGraph.NombreDeClase)
        Dim claves = FilesDictionary_class.Dictionary.Keys.Where(Function(k) k.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase) AndAlso k.IndexOf("\animations\", StringComparison.OrdinalIgnoreCase) < 0).ToArray()
        Dim r = claves.AsParallel().SelectMany(Function(k) NombresDeUnGrafo(k, marca, eventos, loader)).ToHashSet(StringComparer.OrdinalIgnoreCase)
        Threading.Volatile.Write(_nombresDePareados, Tuple.Create(generacion, r))
        Return r
    End Function

    Private Shared _nombresDePareados As Tuple(Of Integer, HashSet(Of String))

    ''' <summary>Is this file one of <see cref="NombresDePareados"/>?</summary>
    Public Shared Function EsDePareado(archivo As String, pareados As HashSet(Of String)) As Boolean
        Return pareados.Contains(NombreSinCarpetaNiExtension(archivo))
    End Function

    Private Shared Function NombresDeUnGrafo(clave As String, marca As Byte(), eventos As HashSet(Of String), loader As Func(Of String, Byte())) As IEnumerable(Of String)
        Dim r As New List(Of String)
        Dim bytes = loader(clave)
        If bytes Is Nothing OrElse bytes.AsSpan().IndexOf(marca) < 0 Then Return r
        Dim grafos As New Dictionary(Of String, HkxObjectGraph_Class)(StringComparer.OrdinalIgnoreCase)
        Dim visto As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim pila As New Stack(Of (Ruta As String, Entero As Boolean))({(CanonHkx(clave), False)})
        While pila.Count > 0
            Dim b = pila.Pop()
            If Not visto.Add(b.Ruta) Then Continue While
            Dim g = GrafoDe(b.Ruta, loader, grafos)
            If g Is Nothing Then Continue While
            Dim suyos = If(b.Entero, Nothing, If(eventos Is Nothing, PareadoDelGrafo.ClipsSincronizados(g), PareadoDelGrafo.ClipsQueAlcanzan(g, eventos)))
            For Each o In g.GetObjectsByClassName(Havok.Canon.Objects.HkObj_HkbClipGenerator.NombreDeClase)
                If b.Entero OrElse suyos.Contains(o.RelativeOffset) Then r.Add(NombreSinCarpetaNiExtension(Havok.Canon.Objects.HkObj_HkbClipGenerator.Read(g, o)?.AnimationName))
            Next
            For Each c In CitasDe(g, b.Ruta, Nothing)
                If b.Entero OrElse suyos.Contains(c.Objeto.RelativeOffset) Then pila.Push((c.Ruta, True))
            Next
        End While
        Return r
    End Function

    ''' <summary>Expande el GNAM de un IDLE (0x140E177C0): $(Subgraph) = cada carpeta SAPT de los subgrafos cargados de tercera persona
    ''' (0x140D332F0); $(Archetype) / $(Flavor) = <see cref="RaceBehaviorResolver.NombreDeFicha"/> de las keywords del actor (sin valor, no se
    ''' expande); el comodín '*' (0x140239E70) dentro de su carpeta; sin comodín, el archivo si existe.</summary>
    Private Shared Function ExpandirGnam(gnam As String, carpetas As List(Of String), kwActor As IReadOnlyList(Of UInteger), animSet As HashSet(Of String),
                                         porCarpeta As Dictionary(Of String, List(Of String))) As List(Of String)
        Dim cands As New List(Of String) From {CanonHkx(gnam.Replace("/"c, "\"c))}
        For Each ficha In {("$(Subgraph)", 0UI), ("$(Archetype)", RaceBehaviorResolver.KwTypeAnimArchetype), ("$(Flavor)", RaceBehaviorResolver.KwTypeAnimFlavor)}
            Dim nuevos As New List(Of String)
            For Each c In cands
                Dim i = c.IndexOf(ficha.Item1, StringComparison.OrdinalIgnoreCase)
                If i < 0 Then nuevos.Add(c) : Continue For
                Dim resto = c.Substring(i + ficha.Item1.Length)
                Dim valores = If(ficha.Item2 = 0UI, carpetas,
                                 New List(Of String) From {RaceBehaviorResolver.NombreDeFicha(ficha.Item2, kwActor, resto.StartsWith("\"))})
                For Each v In valores
                    nuevos.Add(c.Substring(0, i) & v.Trim("\"c) & resto)
                Next
            Next
            cands = nuevos
        Next
        Dim r As New List(Of String)
        For Each c0 In cands.Distinct(StringComparer.OrdinalIgnoreCase)
            Dim c = c0.Replace("\\", "\")
            If c.IndexOf("$(", StringComparison.Ordinal) >= 0 Then Continue For
            If c.IndexOf("*"c) < 0 Then
                If animSet.Contains(c) Then r.Add(c)
                Continue For
            End If
            Dim d = c.LastIndexOf("\"c)
            Dim dir = If(d >= 0, c.Substring(0, d), "")
            Dim rx As New Text.RegularExpressions.Regex("^" & Text.RegularExpressions.Regex.Escape(c).Replace("\*", ".*") & "$",
                                                        Text.RegularExpressions.RegexOptions.IgnoreCase Or Text.RegularExpressions.RegexOptions.CultureInvariant)
            Dim enLaCarpeta As List(Of String) = Nothing
            Dim pool As IEnumerable(Of String) = If(dir.IndexOf("*"c) >= 0, animSet,
                                                     If(porCarpeta.TryGetValue(dir, enLaCarpeta), enLaCarpeta, Enumerable.Empty(Of String)()))
            For Each f In pool
                If rx.IsMatch(f) Then r.Add(f)
            Next
        Next
        Return r
    End Function

    ''' <summary>The label of an entry played mirrored (UI in English; user decision of 16-dec).</summary>
    Public Const RotuloEspejado As String = "(mirrored)"

    ''' <summary>The label of an entry played with <paramref name="espejos"/> mirrors (GeneradorSincronizado.CuantosEspejos): none, «(mirrored)»
    ''' for one, «(mirrored xN)» for N - each mirror is one more application of the engine's (re\espejo\re_espejo.md 6.1), so two do not
    ''' give the plain pose back bit for bit and the entry says how many it plays.</summary>
    Public Shared Function RotuloDeEspejos(espejos As Integer) As String
        If espejos <= 0 Then Return ""
        If espejos = 1 Then Return RotuloEspejado
        Return $"(mirrored x{espejos})"
    End Function

    ''' <summary>The part of an entry of an animation of two actors (user, P-S8-7 (b)): the one that starts it and its partner, attacker and victim when the event
    ''' comes from an attack.</summary>
    Public Shared Function RotuloDelPapel(papel As PapelDelPareado, deAtaque As Boolean) As String
        If papel = PapelDelPareado.Ninguno Then Return ""
        If (papel And PapelDelPareado.Iniciador) <> 0 Then Return If(deAtaque, "(attacker)", "(lead)")
        Return If(deAtaque, "(victim)", "(partner)")
    End Function

''' <summary>Dos cosas que son propiedad de la LISTA, no de un clip suelto, y por eso van aca y no en
''' la etiqueta.
''' <para>(1) Propaga a todas las variantes del mismo archivo la metadata que el walk acumula POR OBJETO.
''' `Roles`/`StateAxes`/`SourceBehaviorFiles`/`RequiresFemale` se acumulan sobre la
''' entrada que devuelve el TryGetValue, asi que desde que el dedup separa variantes cada una solo
''' recibiria los subgraphs que la alcanzan. Un archivo alcanzado por un subgraph female-gated con crop A
''' y por uno neutro con crop B dejaria la variante A con RequiresFemale = True, y el filtro por defecto
''' del picker (AnimationPicker_Form.vb:158) la ESCONDERIA para un NPC varon. El cambio que existe para
''' EXPONER variantes no puede esconder una. Estos cuatro campos describen como el GRAFO alcanza el
''' ARCHIVO, no como se reproduce, asi que el archivo es su granularidad correcta.</para>
''' <para>(2) El sufijo desambiguante. NO se calcula en la etiqueta: AnimClipLabel/LeafLabel son Shared de
''' UN clip y las dos ven listas DISTINTAS (el combo ve todos, el picker ve el filtrado por genero +
''' texto), asi que el mismo clip saldria con dos nombres, y el sufijo PARPADEARIA al tipear
''' en el filtro (Rebuild corre en cada TextChanged).</para></summary>
    Private Shared Sub UnificarPorArchivo(clips As List(Of ResolvedAnimationClip))
        If clips Is Nothing Then Return
        Dim ci = Globalization.CultureInfo.InvariantCulture
        For Each grupo In clips.Where(Function(c) c IsNot Nothing).GroupBy(Function(c) c.AnimationFile, StringComparer.OrdinalIgnoreCase)
            Dim lista = grupo.ToList()
            ' the mirror (approved 16-dec, user decision: the mirrored entry offered labelled «(mirrored)»): every entry its clip generator plays
            ' mirrored says so, alone in its file too (15 files are played only mirrored: re\paso13\re_paso13.md 5)
            If lista.Count <= 1 Then
                Dim r0 = RotuloDeEspejos(lista(0).Generador.CuantosEspejos)
                lista(0).VarianteSufijo = If(r0 = "", "", " · " & r0)
                Continue For
            End If

            ' (1) union de la metadata del ARCHIVO
            Dim roles = lista.SelectMany(Function(c) c.Roles).Distinct().ToList()
            Dim ejes = lista.SelectMany(Function(c) c.StateAxes).Distinct().ToList()
            Dim behs = lista.SelectMany(Function(c) c.SourceBehaviorFiles).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            ' ⛔ All, no Any: el clip requiere genero solo si NINGUNA ruta del grafo lo alcanza sin
            ' esa restriccion. Con Any, una variante restringida contagiaria a las libres y las escondia del picker.
            Dim reqF = lista.All(Function(c) c.RequiresFemale)
            For Each c In lista
                c.Roles.Clear() : c.Roles.AddRange(roles)
                c.StateAxes.Clear() : c.StateAxes.AddRange(ejes)
                c.SourceBehaviorFiles.Clear() : c.SourceBehaviorFiles.AddRange(behs)
                c.RequiresFemale = reqF
            Next

            ' the part, only in a file whose two parts this actor plays: one with a single part has nothing to tell apart
            Dim inician = lista.Where(Function(c) (c.Generador.Papel And PapelDelPareado.Iniciador) <> 0).ToList()
            Dim losDosPapeles = inician.Count > 0 AndAlso lista.Any(Function(c) c.Generador.Papel = PapelDelPareado.Companero)
            Dim deAtaque = inician.Any(Function(c) c.Generador.DeAtaque)

            ' (2) sufijo desambiguante
            Dim vistos As New Dictionary(Of String, Integer)(StringComparer.Ordinal)
            For Each c In lista
                Dim partes As New List(Of String)
                Dim cs = If(Single.IsFinite(c.CropStartLocalTime), c.CropStartLocalTime, 0.0F)
                Dim ce = If(Single.IsFinite(c.CropEndLocalTime), c.CropEndLocalTime, 0.0F)
                ' ⛔ <> 0, no > 0: un crop NEGATIVO tambien distingue, y con `> 0` quedaba fuera del sufijo pero
                ' DENTRO de la clave, o sea dos entradas visualmente identicas. Medido 0 en vanilla; pasa con mods.
                If cs <> 0.0F OrElse ce <> 0.0F Then partes.Add($"crop {cs.ToString("0.###", ci)}–{ce.ToString("0.###", ci)} s")
                Dim vel = c.VelocidadReproduccion
                ' ⛔ El signo se muestra como flecha, no como "x-1": el guion no se lee como "al reves", y en los
                ' 51 archivos donde el signo es lo UNICO que separa dos variantes la etiqueta TIENE que decirlo.
                If vel < 0.0F Then
                    partes.Add(If(Math.Abs(Math.Abs(vel) - 1.0F) > 0.0005F, $"◀ ×{Math.Abs(vel).ToString("0.###", ci)}", "◀ reversa"))
                ElseIf Math.Abs(vel - 1.0F) > 0.0005F Then
                    partes.Add($"×{vel.ToString("0.###", ci)}")
                End If
                If c.IsPingPong Then partes.Add("↔ rebota")
                Dim rotulo = String.Join(" ", {If(losDosPapeles, RotuloDelPapel(c.Generador.Papel, deAtaque), ""), RotuloDeEspejos(c.Generador.CuantosEspejos)}.Where(Function(x) x <> ""))
                If rotulo <> "" Then partes.Add(rotulo)
                Dim su = If(partes.Count = 0, "", " · " & String.Join(" ", partes))
                Dim n = 0
                If vistos.TryGetValue(su, n) Then
                    vistos(su) = n + 1
                    ' Empate del sufijo FORMATEADO (x1,0001 vs x1,0002, que el "0.###" iguala). NO se desempata con
                    ' un ordinal: "GetUp" y "GetUp #2" no le dicen NADA al usuario, que es lo que este sufijo vino
                    ' a evitar. Se emite el valor crudo.
                    su = $" · crop {cs.ToString("R", ci)}–{ce.ToString("R", ci)} s ×{vel.ToString("R", ci)}" & If(rotulo = "", "", " " & rotulo)
                Else
                    vistos(su) = 1
                End If
                c.VarianteSufijo = su
            Next
        Next
    End Sub

    ''' <summary>Datos del clip que SOLO salen de abrir el .hkx: si es aditivo y si su crop se puede
    ''' honrar. Pasada LAZY — el llamador la corre en segundo plano y la UI lee los flags cuando estan.
    ''' <para>⛔ Lo que se cachea es del ARCHIVO (blendHint, frames, duracion); lo que se DERIVA es del
    ''' CLIP. Desde el dedup por variante, N clips comparten un .hkx pero cada uno tiene su crop, asi que
    ''' `CropIgnorado` NO se puede memoizar por archivo — se recalcula por clip con los datos cacheados.
    ''' Memoizarlo por archivo le daria a todas las variantes el veredicto de la primera.</para>
    ''' <para>El memo evita N descompresiones BA2 + N BuildGraph del MISMO archivo: el guard
    ''' <see cref="ResolvedAnimationClip.HkxFlagsKnown"/> es por OBJETO y no alcanza.</para>
    ''' <para>Idempotente. Cara igual (1 archivo por archivo distinto) ⇒ el caller la corre en background,
    ''' UNA vez por lista cacheada. loadHkx = el mismo Func(path→bytes) del caller (BA2 + loose).</para></summary>
    Public Shared Sub DetectHkxFlags(clips As IEnumerable(Of ResolvedAnimationClip), loadHkx As Func(Of String, Byte()))
        If clips Is Nothing OrElse loadHkx Is Nothing Then Return
        For Each c In clips
            If c Is Nothing OrElse c.HkxFlagsKnown Then Continue For
            ' ⛔ EL MEMO ES COMPARTIDO ENTRE RAZAS, no local a esta llamada.
            '
            ' `DatosDeArchivo` es funcion PURA del archivo de animacion: mismo archivo, mismos frames,
            ' misma duracion, mismo blendHint. Pero el memo era `Dim memo As New Dictionary` DENTRO de
            ' esta funcion, o sea uno por raza — y el preload de fondo enumera TODAS las razas del load
            ' order. Medido en el log del usuario (Skyrim): 114 razas, 86.331 clips, y las razas que
            ' comparten behavior declaran la MISMA lista de 1.904 clips. Cada raza volvia a abrir y a
            ' parsear los mismos archivos: ~217.000 lecturas de unos 6.100 archivos distintos.
            '
            ' Con el memo compartido, la primera raza paga y las otras 113 salen del diccionario.
            ' Acotado: ~6.100 entradas de 5 campos, y muere con el load order (`LimpiarMemoDeArchivos`,
            ' que llama `InvalidateParseCaches` junto con las demas caches con clave de FormID/ruta).
            Dim d As DatosDeArchivo = Nothing
            If Not _memoArchivos.TryGetValue(c.AnimationFile, d) Then
                d = LeerDatosDeArchivo(loadHkx, c.AnimationFile)
                _memoArchivos(c.AnimationFile) = d
            End If
            c.IsAdditive = c.Generador.EsAditivo(d.BlendHint)
            ' ⛔ Se pregunta por el crop de ESTE clip, no del archivo. Y con la MISMA funcion que el player
            ' usa despues para aplicarlo: si el picker avisara con una ley propia, las dos divergirian.
            If d.Leido AndAlso (c.CropStartLocalTime <> 0.0F OrElse c.CropEndLocalTime <> 0.0F) Then
                c.CropIgnorado = Not HkxAnimationPlayer.RangoDeCrop(d.Frames, d.DuracionDeFrame, d.Duracion,
                                                                    c.CropStartLocalTime, c.CropEndLocalTime).honrable
            End If
            c.HkxFlagsKnown = True
        Next
    End Sub

    ''' <summary>Memo COMPARTIDO de <see cref="DatosDeArchivo"/> por archivo de animacion. Ver el
    ''' porque en <see cref="DetectHkxFlags"/>. Concurrente porque el preload de razas corre en el
    ''' pool y varias razas pueden pedir el mismo archivo a la vez; el peor caso es leerlo dos veces,
    ''' nunca devolver algo distinto (el valor es funcion pura del archivo).</summary>
    Private Shared ReadOnly _memoArchivos As _
        New System.Collections.Concurrent.ConcurrentDictionary(Of String, DatosDeArchivo)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>Suelta el memo de archivos. Va con el resto de las caches con clave de ruta/FormID:
    ''' un cambio de load order puede hacer que la misma ruta resuelva a OTROS bytes.</summary>
    Public Shared Sub LimpiarMemoDeArchivos()
        _memoArchivos.Clear()
        _pareadosPorProyecto.Clear()
        _pareadosPorBehavior.Clear()
        _clipsPareadosPorBehavior.Clear()
        _bajoPareadoPorRaiz.Clear()
        Threading.Volatile.Write(_listasAfd, Nothing)
        Threading.Volatile.Write(_eventosDeSync, Nothing)
    End Sub

    ''' <summary>Lo que se lee UNA vez por archivo. <c>Leido = False</c> si no se pudo abrir o parsear:
    ''' ahi no se afirma nada del crop, en vez de asumir que esta bien.</summary>
    Private Structure DatosDeArchivo
        Public Leido As Boolean
        Public BlendHint As Integer
        Public Frames As Integer
        Public DuracionDeFrame As Double
        Public Duracion As Double
    End Structure

    Private Shared Function LeerDatosDeArchivo(loadHkx As Func(Of String, Byte()), animFile As String) As DatosDeArchivo
        Dim d As New DatosDeArchivo()
        Dim bytes = LoadFirstHkxCandidate(loadHkx, animFile)
        If bytes Is Nothing OrElse bytes.Length = 0 Then Return d
        Try
            Dim g = HkxObjectGraphParser_Class.BuildGraph(HkxPackfileParser_Class.Parse(bytes))
            ' ⛔ El binding sale de `hkaAnimationContainer.bindings`, no del primer bloque serializado.
            Dim ab = g.BindingPrincipal()
            If ab IsNot Nothing Then d.BlendHint = ab.BlendHint
            ' ⛔⛔ TRES ESCALARES SE LEEN COMO TRES ESCALARES. NO se llama a `ParseAnimations`.
            '
            ' Aca decia "el grafo YA esta construido: leer frames y duracion no cuesta ni un archivo ni
            ' un parseo mas". ERA FALSO Y ESTA MEDIDO: `ParseAnimations` no lee campos, DESCOMPRIME EL
            ' SPLINE — materializa un transform por (frame x track), 6.262 objetos de promedio por
            ' animacion en Skyrim y 7.313 en Fallout, a 4.039 / 5.491 us por archivo
            ' (`HkxLoadOrderAudit --hkxperf`). Y esto corre UNA VEZ POR ARCHIVO DE ANIMACION DISTINTO
            ' de cada raza, desde el preload de fondo que enumera TODAS las razas del load order.
            '
            ' Lo que costaba, del log del usuario (Skyrim, una sola seleccion de NPC): ManakinRace sola
            ' declara 1.904 clips; el preload de razas corria durante los 14,9 s que la UI tardo en
            ' subir la geometria a GL, y la seleccion entera tardo 28,8 s. En Fallout no se notaba
            ' porque tiene muchas menos razas con behavior graph y muchos menos clips por raza.
            '
            ' Los tres campos son escalares del encabezado del objeto y el lector generado los da
            ' directo, game-aware, sin tocar el blob: `duration` sale de `hkaAnimation` (+0x14),
            ' `numFrames` (+0x38) y `frameDuration` (+0x50) de `hkaSplineCompressedAnimation`. Las
            ' propiedades de array del objeto (`Data`, `BlockOffsets`) son PEREZOSAS: no se tocan aca,
            ' asi que el blob no se materializa.
            '
            ' ⚠ Se mira SOLO `hkaSplineCompressedAnimation`, igual que antes: `ParseAnimations`
            ' tampoco miraba `hkaLosslessCompressedAnimation`, y para esos archivos `Leido` quedaba en
            ' False. Se conserva tal cual para no cambiar en silencio que clips reportan crop ignorado.
            ' ⛔ La animacion sale de `hkaAnimationContainer.animations`, no del primer bloque serializado.
            ' ⛔ LA CLASE LA RESUELVE `Leer(Of T)`, que deriva el nombre del tipo generado. Aca estaba
            ' escrito a mano: el literal en el filtro mas el `.Read` al lado.
            Dim an = g.AnimacionesDeclaradas({Havok.Canon.Objects.HkObj_HkaSplineCompressedAnimation.NombreDeClase}).
                         Select(Function(x) Havok.Canon.Objects.HkObj_HkaSplineCompressedAnimation.Leer(g, x)).
                         FirstOrDefault(Function(x) x IsNot Nothing)
            If an IsNot Nothing Then
                d.Frames = an.NumFrames
                d.DuracionDeFrame = CDbl(an.FrameDuration)
                d.Duracion = CDbl(an.Duration)
                d.Leido = True
            End If
        Catch
        End Try
        Return d
    End Function

    ''' <summary>El grafo de un behavior, cargado una vez por enumeración.</summary>
    Private Shared Function GrafoDe(behFile As String, loader As Func(Of String, Byte()), graphCache As Dictionary(Of String, HkxObjectGraph_Class)) As HkxObjectGraph_Class
        Dim graph As HkxObjectGraph_Class = Nothing
        If graphCache.TryGetValue(behFile, graph) Then Return graph
        Dim bytes = LoadFirstHkxCandidate(loader, behFile)
        If bytes Is Nothing Then Logger.LogLazy(Function() $"[ANIM-ENUM] behavior '{behFile}' is not in the load order: it adds nothing.")
        If bytes IsNot Nothing AndAlso bytes.Length > 0 Then
            Try
                graph = HkxObjectGraphParser_Class.BuildGraph(HkxPackfileParser_Class.Parse(bytes))
            Catch
            End Try
        End If
        graphCache(behFile) = graph
        Return graph
    End Function

    ''' <summary>What one enumeration carries through every behavior of the actor.</summary>
    Private NotInheritable Class Recorrido
        Public Rb As ResolvedRaceBehavior
        Public Loader As Func(Of String, Byte())
        ''' <summary>The character's mirroredSkeletonInfo.</summary>
        Public Espejo As EspejoDelPersonaje
        Public ReadOnly ByClip As New Dictionary(Of String, ResolvedAnimationClip)(StringComparer.OrdinalIgnoreCase)
        Public Result As List(Of ResolvedAnimationClip)
        Public ReadOnly GraphCache As New Dictionary(Of String, HkxObjectGraph_Class)(StringComparer.OrdinalIgnoreCase)
        ''' <summary>Skyrim SE: the root behavior of the character, and the file of its animationNames[i] ("" if it is not there).</summary>
        Public Raiz As String
        Public ArchivoPorIndice As Func(Of Integer, String)
        ''' <summary>Fallout 4: the events of SyncAnimData.</summary>
        Public EventosDePareados As HashSet(Of String)

        ''' <summary>Fallout 4: the hkbClipGenerators and hkbBehaviorReferenceGenerators of the graph that an event of SyncAnimData reaches; Skyrim SE: none.</summary>
        Public Function AlcanzadosPorPareado(behFile As String, graph As HkxObjectGraph_Class) As HashSet(Of Integer)
            If EventosDePareados Is Nothing Then Return New HashSet(Of Integer)
            Return _clipsPareadosPorBehavior.GetOrAdd(CanonHkx(behFile), Function(k As String) PareadoDelGrafo.ClipsQueAlcanzan(graph, EventosDePareados))
        End Function

        ''' <summary>Fallout 4: of the behaviors that <paramref name="raiz"/> loads, the ones named from where an event of SyncAnimData reaches, and the ones those
        ''' name. Once per load order, so that the clips are enumerated in one walk.</summary>
        Public Function BajoPareado(raiz As String, carpetaDelProyecto As String) As HashSet(Of String)
            If EventosDePareados Is Nothing Then Return New HashSet(Of String)
            Return _bajoPareadoPorRaiz.GetOrAdd(CanonHkx(raiz) & "|" & carpetaDelProyecto,
                Function(k As String)
                    Dim bajo As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase), visto As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
                    Dim pila As New Stack(Of String)({raiz})
                    While pila.Count > 0
                        Dim b = pila.Pop()
                        ' one already walked is walked again when it is found to be under a paired one
                        If Not visto.Add(If(bajo.Contains(b), "|", "") & b) Then Continue While
                        Dim g = GrafoDe(b, Loader, GraphCache)
                        If g Is Nothing Then Continue While
                        Dim alcanzados = AlcanzadosPorPareado(b, g)
                        For Each c In CitasDe(g, b, carpetaDelProyecto)
                            If bajo.Contains(b) OrElse alcanzados.Contains(c.Objeto.RelativeOffset) Then bajo.Add(c.Ruta)
                            pila.Push(c.Ruta)
                        Next
                    End While
                    Return bajo
                End Function)
        End Function
    End Class

    ''' <summary>Enumera los clips de un behavior y de los behaviors que referencia (hkbBehaviorReferenceGenerator, precargados igual:
    ''' 0x1413A26EC..289B), con el MISMO ligado <paramref name="archivoDelClip"/> (animationName -> archivo, "" si el clip no encuentra
    ''' archivo) y el mismo Role/eje. <paramref name="carpetaDelProyecto"/>: <see cref="RutaDeLaCita"/>. visited (por subgrafo) evita ciclos.
    ''' <para>Skyrim SE: un hkbClipGenerator que un BSSynchronizedClipGenerator reproduce (su pClipGenerator) se ofrece una vez por cada generador que la raza
    ''' puede reproducir, con su prefijo, su índice y su papel (<see cref="LeyDePareadosSse"/>). Fallout 4: el que alcanza un evento de SyncAnimData, o está en un
    ''' behavior citado desde ahí (<paramref name="bajoPareado"/>), es pareado.</para></summary>
    Private Shared Sub EnumBehaviorClips(behFile As String, carpetaDelProyecto As String, archivoDelClip As Func(Of String, String), role As String, stateAxis As String, reqFemale As Boolean,
                                         bajoPareado As HashSet(Of String), rec As Recorrido, visited As HashSet(Of String), depth As Integer)
        If depth > 12 OrElse String.IsNullOrWhiteSpace(behFile) OrElse Not visited.Add(behFile) Then Return
        Dim graph = GrafoDe(behFile, rec.Loader, rec.GraphCache)
        If graph Is Nothing Then Return
        Dim espejo = rec.Espejo
        Dim sincronizados = PareadosDelBehavior(CanonHkx(behFile), graph).ToLookup(Function(p) p.Clip)
        Dim alcanzados = rec.AlcanzadosPorPareado(behFile, graph), bajo = bajoPareado.Contains(behFile)

        ' Fallout 4, the graph's mirrors (approved 17-dec): the chains of hkbMirrorModifiers around each clip generator (CadenasDeEspejo); they
        ' act only with the character's mirroredSkeletonInfo (0x1419D264C) and Skyrim SE's are outside the approved scope (0 behaviors)
        Dim cadenas = If(espejo IsNot Nothing AndAlso Config_App.Current.Game = Config_App.Game_Enum.Fallout4, CadenasDeEspejo(graph), Nothing)
        ' NOTA aditivos: la aditividad es CANÓNICA del archivo de animación — hkaAnimationBinding.blendHint; la lee DetectHkxFlags.
        For Each obj In graph.GetObjectsByClassName(Havok.Canon.Objects.HkObj_HkbClipGenerator.NombreDeClase)
            Dim cg = Havok.Canon.Objects.HkObj_HkbClipGenerator.Read(graph, obj)
            If IsNothing(cg) OrElse String.IsNullOrWhiteSpace(cg.AnimationName) Then Continue For
            Dim animFile = archivoDelClip(cg.AnimationName)
            If String.IsNullOrEmpty(animFile) AndAlso Not sincronizados.Contains(obj.RelativeOffset) Then Continue For
            Dim generadores As New List(Of (Archivo As String, Generador As GeneradorSincronizado))
            ' the mirror: the clip generator's FLAG_MIRROR (ClipFlags of the reflection, 4; flags Skyrim SE [gen+0x73], Fallout 4 [gen+0xBF];
            ' tested at Skyrim SE 0x140AEB1BA / Fallout 4 0x1414AFACB) with the actor's character's mirroredSkeletonInfo; a synchronized one mirrors too (its own
            ' clip generator samples, Skyrim SE 0x140AEAB00)
            Dim espejoDelGenerador = If((cg.Flags And 4) <> 0, espejo, Nothing)
            Dim pareado = bajo OrElse alcanzados.Contains(obj.RelativeOffset)
            Dim sinCadena = If(espejoDelGenerador Is Nothing AndAlso Not pareado, GeneradorSincronizado.SinGenerador, New GeneradorSincronizado(Nothing, espejoDelGenerador, pareado:=pareado))
            Dim cadenasDelClip As List(Of Integer()) = Nothing
            If sincronizados.Contains(obj.RelativeOffset) Then
                For Each p In sincronizados(obj.RelativeOffset)
                    ' another index than -1: the character's animationNames[index], with that file's binding (GeneradorSincronizado)
                    Dim archivo = If(p.Indice = -1, animFile, rec.ArchivoPorIndice(p.Indice))
                    If archivo = "" Then Continue For
                    Dim papeles = rec.Rb.Pareados.Papeles(rec.Rb.RaceFormID, rec.Rb.SexoCrudo, rec.Raiz, p, rec.Loader)
                    If papeles.Ofrecidos = PapelDelPareado.Ninguno Then Continue For
                    generadores.Add((archivo, New GeneradorSincronizado(p.Prefijo, espejoDelGenerador, indice:=p.Indice, movimientoDeLaRaiz:=p.MovimientoDeLaRaiz, papel:=papeles.Ofrecidos,
                                                                       deAtaque:=papeles.DeAtaque AndAlso (papeles.Ofrecidos And PapelDelPareado.Iniciador) <> 0)))
                Next
            ElseIf cadenas IsNot Nothing AndAlso cadenas.TryGetValue(obj.RelativeOffset, cadenasDelClip) Then
                ' one entry per distinct chain the graph plays the generator under (none: the plain one); FLAG_FORCE_DENSE_POSE = 8 (ClipFlags)
                For Each cadena In cadenasDelClip
                    If cadena.Length = 0 Then
                        generadores.Add((animFile, sinCadena))
                    Else
                        Dim aditivos = cadena.Select(Function(m) Havok.Canon.Objects.HkObj_HkbMirrorModifier.ReadAt(graph, m).IsAdditive).ToArray()
                        generadores.Add((animFile, New GeneradorSincronizado(Nothing, espejoDelGenerador, New EspejosDelGrafo(espejo, aditivos, (cg.Flags And 8) <> 0), pareado:=pareado)))
                    End If
                Next
            Else
                generadores.Add((animFile, sinCadena))
            End If
            Dim velEfectiva = VelocidadEfectiva(cg.PlaybackSpeed)
            Dim esPP = EsPingPong(cg.Mode)
            For Each entrada In generadores
                Dim gen = entrada.Generador
                If String.IsNullOrEmpty(entrada.Archivo) Then Continue For
                Dim claveClip = ClaveDedup(entrada.Archivo, cg.CropStartAmountLocalTime, cg.CropEndAmountLocalTime, velEfectiva, esPP, gen)
                Dim clip As ResolvedAnimationClip = Nothing
                If Not rec.ByClip.TryGetValue(claveClip, clip) Then
                    clip = New ResolvedAnimationClip With {
                        .AnimationFile = entrada.Archivo,
                        .ClipName = If(cg.Name, ""),
                        .PlaybackSpeed = cg.PlaybackSpeed,
                        .CropStartLocalTime = cg.CropStartAmountLocalTime,
                        .CropEndLocalTime = cg.CropEndAmountLocalTime,
                        .PlaybackMode = cg.Mode,
                        .IsPingPong = esPP,
                        .VelocidadReproduccion = velEfectiva,
                        .Generador = gen
                    }
                    rec.ByClip(claveClip) = clip
                    rec.Result.Add(clip)
                Else
                    clip.Generador = clip.Generador.UnidoA(gen)
                End If
                If Not clip.SourceBehaviorFiles.Contains(behFile, StringComparer.OrdinalIgnoreCase) Then clip.SourceBehaviorFiles.Add(behFile)
                If Not clip.Roles.Contains(role) Then clip.Roles.Add(role)
                If Not clip.StateAxes.Contains(stateAxis) Then clip.StateAxes.Add(stateAxis)
                If Not reqFemale Then clip.RequiresFemale = False   ' alcanzable por un subgraph NEUTRO → disponible para varón
            Next
        Next

        ' Referencias a otros behaviors, MISMO ligado/Role/eje y MISMO origen.
        For Each c In CitasDe(graph, behFile, carpetaDelProyecto)
            EnumBehaviorClips(c.Ruta, carpetaDelProyecto, archivoDelClip, role, stateAxis, reqFemale, bajoPareado, rec, visited, depth + 1)
        Next
    End Sub

    ''' <summary>Fallout 4, the graph's mirrors (approved 17-dec; re\espejo\re_espejo.md 6.1, 6.5, 6.6; its census
    ''' censo_cadenas_espejo_fo4.py, which ParityGate pose-writer-law [pw-espejo-mod] compares): for each hkbClipGenerator of the behavior (key:
    ''' its RelativeOffset) the distinct chains of hkbMirrorModifiers that wrap it on the paths from the graph's root
    ''' (hkbBehaviorGraph.rootGenerator), each as the modifiers' RelativeOffsets in the order they apply, innermost first (empty: a path with
    ''' none). A generator no path reaches is left out (its entry is the plain one).
    ''' <list type="bullet">
    ''' <item>The walk follows every pointer of each object (<see cref="HkxObjectGraph_Class.Apuntados"/>); under a mirror the census reaches
    ''' only generators and their data, never another behavior (re_espejo.md 6.6).</item>
    ''' <item>An hkbModifierGenerator applies its modifier to its generator's output (0x1419D2D20): the generator (and nothing reached through
    ''' the modifier itself) carries the modifier's mirrors outside the ones above it; an hkbModifierList applies its modifiers in array order
    ''' (0x1419D3710), so a later one is outer.</item>
    ''' <item>A modifier acts only when enabled (the wrapper 0x14153F0F0: enable +0x50 after the bound variables are copied, 0x14153F204..2A1)
    ''' and without bit 1 of its userData (0x14153F1A2) (<see cref="Encendido"/>).</item>
    ''' </list></summary>
    Friend Shared Function CadenasDeEspejo(graph As HkxObjectGraph_Class) As Dictionary(Of Integer, List(Of Integer()))
        If graph Is Nothing Then Return New Dictionary(Of Integer, List(Of Integer()))
        ' once per graph: an enumeration visits one behavior once per subgraph that loads it (the cache dies with the graph)
        Return _cadenasPorGrafo.GetValue(graph, AddressOf CalcularCadenas)
    End Function

    Private Shared ReadOnly _cadenasPorGrafo As New System.Runtime.CompilerServices.ConditionalWeakTable(Of HkxObjectGraph_Class, Dictionary(Of Integer, List(Of Integer())))

    Private Shared Function CalcularCadenas(graph As HkxObjectGraph_Class) As Dictionary(Of Integer, List(Of Integer()))
        Dim r As New Dictionary(Of Integer, List(Of Integer()))
        ' a behavior with no hkbMirrorModifier has no chain: every clip generator is the plain one (no class derives from hkbMirrorModifier
        ' in either reflection table, HavokLayout_FO4.vb / HavokLayout_SSE.vb, so the class index answers exactly)
        If Not graph.GetObjectsByClassName(Havok.Canon.Objects.HkObj_HkbMirrorModifier.NombreDeClase).Any() Then Return r
        Dim bg = graph.GetObjectsByClassName(Havok.Canon.Objects.HkObj_HkbBehaviorGraph.NombreDeClase).FirstOrDefault()
        Dim lector = Havok.Canon.Objects.HkObj_HkbBehaviorGraph.Read(graph, bg)
        If lector Is Nothing OrElse lector.RootGenerator Is Nothing Then Return r
        Dim iniciales = lector.DataObj?.VariableInitialValuesObj?.WordVariableValues
        Dim vistos As New HashSet(Of String)(StringComparer.Ordinal)
        Dim enPila As New HashSet(Of Integer)
        RecorrerCadenas(graph, lector.RootGenerator, Array.Empty(Of Integer)(), iniciales, vistos, enPila, r)
        Return r
    End Function

    ''' <summary>The walk of <see cref="CadenasDeEspejo"/>: <paramref name="afuera"/> holds the mirrors above <paramref name="o"/>, outermost first.
    ''' A pointer back to an object on the walk's own path is not followed (the census found none).</summary>
    Private Shared Sub RecorrerCadenas(graph As HkxObjectGraph_Class, o As HkxVirtualObjectGraph_Class, afuera As Integer(),
                                       iniciales As List(Of Havok.Canon.Objects.HkObj_HkbVariableValue), vistos As HashSet(Of String),
                                       enPila As HashSet(Of Integer), r As Dictionary(Of Integer, List(Of Integer())))
        If Not vistos.Add(o.RelativeOffset.ToString(Globalization.CultureInfo.InvariantCulture) & "|" & String.Join(",", afuera)) Then Return
        If String.Equals(o.ClassName, Havok.Canon.Objects.HkObj_HkbClipGenerator.NombreDeClase, StringComparison.Ordinal) Then
            Dim l As List(Of Integer()) = Nothing
            If Not r.TryGetValue(o.RelativeOffset, l) Then l = New List(Of Integer()) : r(o.RelativeOffset) = l
            Dim aplicacion = afuera.Reverse().ToArray()
            If Not l.Any(Function(c) c.SequenceEqual(aplicacion)) Then l.Add(aplicacion)
        End If
        If afuera.Length > 0 AndAlso String.Equals(o.ClassName, Havok.Canon.Objects.HkObj_HkbBehaviorReferenceGenerator.NombreDeClase, StringComparison.Ordinal) Then
            ' a behavior played under a mirror: its clips would carry these mirrors too; the census found none (re_espejo.md 6.6) and the
            ' referenced behavior's clips are offered with its own chains only
            Dim nm = graph.ReadNodeName(o)
            Logger.LogLazy(Function() $"[ANIM-ENUM] mirror chain: the behavior reference '{nm}' is under {afuera.Length} mirror modifier(s); its clips are offered without them.")
        End If
        enPila.Add(o.RelativeOffset)
        Dim mg = Havok.Canon.Objects.HkObj_HkbModifierGenerator.Leer(graph, o)
        For Each a In graph.Apuntados(o)
            If enPila.Contains(a.Destino.RelativeOffset) Then Continue For
            If mg IsNot Nothing AndAlso mg.Modifier IsNot Nothing AndAlso a.Destino.RelativeOffset = mg.Modifier.RelativeOffset Then Continue For
            Dim siguiente = afuera
            If mg IsNot Nothing AndAlso mg.Generator IsNot Nothing AndAlso a.Destino.RelativeOffset = mg.Generator.RelativeOffset Then
                ' the modifier applies after the child: its mirrors are inner to the ones above, the list's last outermost
                Dim propios = EspejosDelModificador(graph, mg.Modifier, iniciales, New HashSet(Of Integer))
                propios.Reverse()
                siguiente = afuera.Concat(propios).ToArray()
            End If
            RecorrerCadenas(graph, a.Destino, siguiente, iniciales, vistos, enPila, r)
        Next
        enPila.Remove(o.RelativeOffset)
    End Sub

    ''' <summary>The hkbMirrorModifiers a modifier applies, in application order: itself if it is one, an hkbModifierList's (0x1419D3710: its
    ''' elements in order, each through the wrapper), nothing for any other modifier or one switched off (<see cref="Encendido"/>).</summary>
    Private Shared Function EspejosDelModificador(graph As HkxObjectGraph_Class, m As HkxVirtualObjectGraph_Class,
                                                  iniciales As List(Of Havok.Canon.Objects.HkObj_HkbVariableValue), vistos As HashSet(Of Integer)) As List(Of Integer)
        Return ModificadoresEncendidos(graph, m, iniciales, vistos).
                   Where(Function(x) Havok.Canon.Objects.HkObj_HkbMirrorModifier.Leer(graph, x) IsNot Nothing).Select(Function(x) x.RelativeOffset).ToList()
    End Function

    ''' <summary>The modifiers a modifier applies, in application order: itself, or an hkbModifierList's elements in order, each through the wrapper (0x1419D3710);
    ''' none when it is switched off (<see cref="Encendido"/>). The one reading of EspejosDelModificador and of a piece's own graph (SseOwnGraphLaw).</summary>
    Friend Shared Function ModificadoresEncendidos(graph As HkxObjectGraph_Class, m As HkxVirtualObjectGraph_Class,
                                                   iniciales As List(Of Havok.Canon.Objects.HkObj_HkbVariableValue), vistos As HashSet(Of Integer)) As List(Of HkxVirtualObjectGraph_Class)
        Dim r As New List(Of HkxVirtualObjectGraph_Class)
        If m Is Nothing OrElse Not vistos.Add(m.RelativeOffset) Then Return r
        Dim base = Havok.Canon.Objects.HkObj_HkbModifier.Leer(graph, m)
        If base Is Nothing OrElse Not Encendido(base, iniciales) Then Return r
        Dim lista = Havok.Canon.Objects.HkObj_HkbModifierList.Leer(graph, m)
        If lista Is Nothing Then r.Add(m) : Return r
        For Each x In lista.Modifiers
            If x IsNot Nothing Then r.AddRange(ModificadoresEncendidos(graph, x.Source, iniciales, vistos))
        Next
        Return r
    End Function

    ''' <summary>The behavior a project file gives (project -&gt; character -&gt; behaviorFilename: LeerPersonaje), the file of each of its clips
    ''' (<see cref="ArchivosDelPersonajeSse"/>, or <paramref name="esFallout4"/>, <see cref="ArchivoDeLaRaiz"/>; "" = the character does not have it) and its rig - for
    ''' the graph of a piece (SseOwnGraphLaw). Behavior Nothing = one of them is not there.</summary>
    Friend Shared Function GrafoDelProyecto(proyecto As String, loader As Func(Of String, Byte()), Optional esFallout4 As Boolean = False) As (Behavior As HkxObjectGraph_Class, ArchivoDelClip As Func(Of String, String), Rig As String)
        If String.IsNullOrWhiteSpace(proyecto) Then Return Nothing
        Dim carpeta = DirName(NormHkx(proyecto))
        Dim personaje = LeerPersonaje(proyecto, loader, carpeta)
        Dim raiz = RaizDelPersonaje(personaje, carpeta)
        If raiz = "" Then Return Nothing
        Dim deUnClip As Func(Of String, String)
        If esFallout4 Then
            Dim ligadas As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            deUnClip = Function(nombre As String) ArchivoDeLaRaiz(nombre, personaje, carpeta, ligadas, Function(ruta As String) LoadFirstHkxCandidate(loader, ruta) IsNot Nothing)
        Else
            Dim archivos = If(ArchivosDelPersonajeSse(personaje, proyecto), New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase))
            deUnClip = Function(nombre As String) As String
                           Dim f As String = Nothing
                           Return If(archivos.TryGetValue(ClaveDelClipSse(nombre), f), f, "")
                       End Function
        End If
        Return (GrafoDe(raiz, loader, New Dictionary(Of String, HkxObjectGraph_Class)(StringComparer.OrdinalIgnoreCase)), deUnClip, ResolveActorRelative(carpeta, personaje.RigName))
    End Function

    ''' <summary>The animation of a file, of any of Havok's animation classes, with its graph and its length (hkaAnimation.duration, the header's scalar); nothing of
    ''' it = no file, or no animation in it.</summary>
    Friend Shared Function AnimacionDelArchivo(archivo As String, loader As Func(Of String, Byte())) As (Grafo As HkxObjectGraph_Class, Objeto As HkxVirtualObjectGraph_Class, Duracion As Single?)
        If String.IsNullOrEmpty(archivo) Then Return Nothing
        Dim bytes = LoadFirstHkxCandidate(loader, archivo)
        If bytes Is Nothing Then Return Nothing
        Dim g = HkxObjectGraphParser_Class.BuildGraph(HkxPackfileParser_Class.Parse(bytes))
        For Each o In g.AnimacionesDeclaradas(ClasesDeAnimacion)
            Dim a = Havok.Canon.Objects.HkObj_HkaAnimation.Leer(g, o)
            If a IsNot Nothing Then Return (g, o, a.Duration)
        Next
        Return Nothing
    End Function

    ''' <summary>Las clases concretas de hkaAnimation de la tabla de reflexion (un archivo sin hkaAnimationContainer se barre por clase).</summary>
    Private Shared ReadOnly ClasesDeAnimacion As String() = {
        Havok.Canon.Objects.HkObj_HkaSplineCompressedAnimation.NombreDeClase, Havok.Canon.Objects.HkObj_HkaInterleavedUncompressedAnimation.NombreDeClase,
        Havok.Canon.Objects.HkObj_HkaLosslessCompressedAnimation.NombreDeClase, Havok.Canon.Objects.HkObj_HkaPredictiveCompressedAnimation.NombreDeClase,
        Havok.Canon.Objects.HkObj_HkaQuantizedAnimation.NombreDeClase, Havok.Canon.Objects.HkObj_HkaReferencePoseAnimation.NombreDeClase}

    ''' <summary>Whether the wrapper 0x14153F0F0 modifies with this modifier: not with bit 1 of userData (+0x30, 0x14153F1A2..1AA); otherwise
    ''' its enable (+0x50, 0x14153F271) after the bound variables are copied to it (0x14153F204..230). An enable bound to a graph variable
    ''' (hkbVariableBindingSet, memberPath "enable", BINDING_TYPE_VARIABLE, the whole value: bitIndex -1) takes the variable's value; the app
    ''' takes its initial value (hkbBehaviorGraphData.variableInitialValues) - the one binding of the corpus, MirrorModifier02 of
    ''' weaponbehavior.hkx to _TestBool, starts at 1 and nothing writes it (re_espejo.md 6.5). Any other binding of enable (a character
    ''' property, a bit of a variable) has none in the corpus and is not traced: the file's value, with a log line.</summary>
    Private Shared Function Encendido(m As Havok.Canon.Objects.HkObj_HkbModifier, iniciales As List(Of Havok.Canon.Objects.HkObj_HkbVariableValue)) As Boolean
        If (m.UserData And 2L) <> 0 Then Return False
        Dim e = m.Enable
        Dim bs = m.VariableBindingSetObj
        If bs IsNot Nothing Then
            For Each b In bs.Bindings
                If b Is Nothing OrElse Not String.Equals(b.MemberPath, "enable", StringComparison.Ordinal) Then Continue For
                If b.BindingType = 0 AndAlso b.BitIndex = -1 AndAlso iniciales IsNot Nothing AndAlso b.VariableIndex >= 0 AndAlso b.VariableIndex < iniciales.Count Then
                    e = iniciales(b.VariableIndex).Value <> 0
                Else
                    Dim nm = m.Name, bt = b.BindingType, bi = b.BitIndex
                    Logger.LogLazy(Function() $"[ANIM-ENUM] mirror chain: '{nm}' binds enable (type {bt}, bit {bi}) in a way not traced; the file's enable is used.")
                End If
            Next
        End If
        Return e
    End Function

    ''' <summary>Etiqueta de eje de ESTADO de un subgraph = los nombres de tipo (KYWD.TNAM) de sus keywords de
    ''' estado (tipo ≠ None), EXCLUYENDO 'Anim Gender' (eso va al checkbox de género). "Normal" si no hay ninguna.</summary>
    Private Shared Function StateAxisLabel(sakd As List(Of UInteger)) As String
        If sakd Is Nothing OrElse sakd.Count = 0 Then Return "Normal"
        Dim names = sakd.Where(Function(k) RaceBehaviorResolver.KeywordType(k) <> RaceBehaviorResolver.KwTypeNone AndAlso
                                            RaceBehaviorResolver.KeywordType(k) <> RaceBehaviorResolver.KwTypeAnimGender).
                         Select(Function(k) RaceBehaviorResolver.KeywordTypeName(k)).Distinct().OrderBy(Function(s) s).ToList()
        Return If(names.Count = 0, "Normal", String.Join("+", names))
    End Function

    ''' <summary>pre-S7 paso 5 (rv-22, «sin duplicar»): LA lectura proyecto → personaje, una sola vez: el proyecto
    ''' (hkbProjectStringData: characterFilenames, animationPath) y el primer personaje que se lee (hkbCharacterStringData:
    ''' behaviorFilename, rigName, animationNames, animationFilenames). La usan <see cref="ResolveRootBehaviorFile"/>,
    ''' <see cref="ResolveHavokSkeleton"/> y el archivo del clip de Skyrim (<see cref="ArchivosDelPersonajeSse"/>).</summary>
    Private NotInheritable Class PersonajeDelProyecto
        Public BehaviorFilename As String = ""
        Public RigName As String = ""
        Public AnimationNames As List(Of String)
        Public AnimationFilenames As List(Of String)
        Public AnimationPath As String = ""
        ''' <summary>FO4: el mapa A de los bundles del personaje (animationBundleNameData +0x30 / animationBundleFilenameData +0x40;
        ''' 0x14139EA72..B00): clave = desde la última '' en minúsculas, o el asset entero (0x1414B6ED0); valor = filenameData[i][j] si no es
        ''' vacío, si no el asset; clave repetida: gana el último (0x14139D110).</summary>
        Public Bundles As Dictionary(Of String, String)
        ''' <summary>The character's mirroredSkeletonInfo (its hkbCharacterData, the one whose stringData is this character's; Skyrim SE
        ''' [+0xA0], Fallout 4 [+0xB8]); Nothing without one (EspejoDelPersonaje).</summary>
        Public Espejo As EspejoDelPersonaje
    End Class

    Private Shared Function LeerPersonaje(proj As String, loadBehaviorHkx As Func(Of String, Byte()), actorRoot As String) As PersonajeDelProyecto
        Dim pb = LoadFirstHkxCandidate(loadBehaviorHkx, NormHkx(proj))
        If pb Is Nothing Then Return Nothing
        Try
            Dim g = HkxObjectGraphParser_Class.BuildGraph(HkxPackfileParser_Class.Parse(pb))
            For Each o In g.GetObjectsByClassName(Havok.Canon.Objects.HkObj_HkbProjectStringData.NombreDeClase)
                Dim psd = Havok.Canon.Objects.HkObj_HkbProjectStringData.Read(g, o)
                If psd Is Nothing Then Continue For
                For Each cf In psd.CharacterFilenames
                    If String.IsNullOrWhiteSpace(cf) Then Continue For
                    Dim cb = LoadFirstHkxCandidate(loadBehaviorHkx, ResolveActorRelative(actorRoot, cf))      ' "..\Bow\Characters\BowCharacter.hkx": the game walks it up (0x140EC1280)
                    If cb Is Nothing Then cb = LoadFirstHkxCandidate(loadBehaviorHkx, cf)
                    If cb Is Nothing Then Continue For
                    Dim gc = HkxObjectGraphParser_Class.BuildGraph(HkxPackfileParser_Class.Parse(cb))
                    For Each co In gc.GetObjectsByClassName(Havok.Canon.Objects.HkObj_HkbCharacterStringData.NombreDeClase)
                        Dim csd = Havok.Canon.Objects.HkObj_HkbCharacterStringData.Read(gc, co)
                        If csd Is Nothing Then Continue For
                        Dim espejo As EspejoDelPersonaje = Nothing
                        For Each dObj In gc.GetObjectsByClassName(Havok.Canon.Objects.HkObj_HkbCharacterData.NombreDeClase)
                            Dim cd = Havok.Canon.Objects.HkObj_HkbCharacterData.Read(gc, dObj)
                            If cd Is Nothing OrElse cd.StringData Is Nothing OrElse cd.StringData.RelativeOffset <> co.RelativeOffset Then Continue For
                            espejo = EspejoDelPersonaje.Leer(cd.MirroredSkeletonInfoObj)
                            Exit For
                        Next
                        Return New PersonajeDelProyecto With {
                            .BehaviorFilename = If(csd.BehaviorFilename, ""), .RigName = If(csd.RigName, ""),
                            .AnimationNames = csd.AnimationNames, .AnimationFilenames = csd.AnimationFilenames,
                            .AnimationPath = If(psd.AnimationPath, ""),
                            .Bundles = MapaDeBundles(csd), .Espejo = espejo}
                    Next
                Next
            Next
        Catch
        End Try
        Return Nothing
    End Function

    ''' <summary>FO4, el mapa A de la raíz (0x14139EA72..B00): por cada asset j del bundle i, clave = 0x1414B6ED0(asset) (strrchr '' y en
    ''' minúsculas desde esa barra, o el nombre entero si no hay barra; 0x1414B6EE2..F26), valor = animationBundleFilenameData[i][j] si existe
    ''' y no es vacío, si no el asset; clave repetida: gana el último (0x14139D293 -> 0x14167C380).</summary>
    Private Shared Function MapaDeBundles(csd As Havok.Canon.Objects.HkObj_HkbCharacterStringData) As Dictionary(Of String, String)
        Dim r As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Dim nombres = csd.AnimationBundleNameData, archivos = csd.AnimationBundleFilenameData
        If nombres Is Nothing Then Return r
        For i = 0 To nombres.Count - 1
            Dim assets = If(nombres(i)?.AssetNames, New List(Of String))
            Dim arch = If(archivos IsNot Nothing AndAlso i < archivos.Count, archivos(i)?.AssetNames, Nothing)
            For j = 0 To assets.Count - 1
                Dim a = assets(j)
                If a Is Nothing Then Continue For
                Dim k = a.LastIndexOf("\"c)
                Dim clave = If(k >= 0, a.Substring(k).ToLowerInvariant(), a)
                Dim f = If(arch IsNot Nothing AndAlso j < arch.Count AndAlso Not String.IsNullOrEmpty(arch(j)), arch(j), a)
                r(clave) = f
            Next
        Next
        Return r
    End Function

    ''' <summary>El behavior raiz del actor del proyecto de <paramref name="rb"/> (proyecto → personaje → behaviorFilename): el dueño
    ''' único de esa lectura (pre-S7 paso 5, rev-13: la tercera copia, de FaceTint CLI, se borró y usa ésta).</summary>
    Public Shared Function ResolveRootBehaviorFile(rb As ResolvedRaceBehavior, loadBehaviorHkx As Func(Of String, Byte())) As String
        If rb Is Nothing OrElse String.IsNullOrWhiteSpace(rb.Project) Then Return ""
        Return ResolveRootBehaviorFile(rb.Project, loadBehaviorHkx, DirName(rb.Project))
    End Function

    ''' <summary>pre-S7 paso 5 (5.3): the root-behavior key of the actor's IDLE (adenda §1.3): the root behavior of the project of the RAW sex
    ''' (0x14064BA90 -> 0x1406530E0, <see cref="ResolvedRaceBehavior.ProyectoDeLosIdles"/>); "" if it does not resolve. The single owner of
    ''' that key: <see cref="EnumerateClips"/> matches each IDLE's DNAM against it, and EstadoAbGate [rrl-liberty] reads it.</summary>
    Friend Shared Function RaizDeLosIdles(rb As ResolvedRaceBehavior, loadBehaviorHkx As Func(Of String, Byte())) As String
        If rb Is Nothing OrElse String.IsNullOrWhiteSpace(rb.ProyectoDeLosIdles) Then Return ""
        Return ResolveRootBehaviorFile(rb.ProyectoDeLosIdles, loadBehaviorHkx, DirName(rb.ProyectoDeLosIdles))
    End Function

    ' project → CharacterFilenames → character → behaviorFilename (root behavior del actor). "" si no resuelve.
    Private Shared Function ResolveRootBehaviorFile(proj As String, loadBehaviorHkx As Func(Of String, Byte()), actorRoot As String) As String
        Return RaizDelPersonaje(LeerPersonaje(proj, loadBehaviorHkx, actorRoot), actorRoot)
    End Function

    ''' <summary>The root behavior of an already read character (its behaviorFilename under the actor's folder); "" without one.</summary>
    Private Shared Function RaizDelPersonaje(p As PersonajeDelProyecto, actorRoot As String) As String
        If p Is Nothing OrElse String.IsNullOrWhiteSpace(p.BehaviorFilename) Then Return ""
        Return NormHkx(ResolveActorRelative(actorRoot, p.BehaviorFilename))
    End Function

    ''' <summary>pre-S7 paso 5 (unit 16, rv-22; adenda § rv-22 «La ley»): en Skyrim SE el archivo de un clip lo da el PERSONAJE del
    ''' proyecto, no el nombre del clip. Al armar el grafo (0x140BCD240 -> 0x140BDEC20 -> 0x140BE5DB0):
    ''' <list type="bullet">
    ''' <item>por cada animationNames[i] (+0x30), clave = la cola desde la ultima '\' (strrchr sólo de '\', 0x140AA5C00), sin caja
    ''' (BSFixedString, 0x140EB0FD0..FE2); si no hay '\', el nombre entero. Mapa A clave -> i: si la clave se repite gana la ULTIMA
    ''' (0x140BE28BE). Mapa B: las claves con archivo (animationFilenames[i] si i esta en su cuenta y no es vacio, si no animationNames[i];
    ''' 0x140BE6027..60A1, 0x140BE2900);</item>
    ''' <item>un hkbClipGenerator con la clave de su animationName (0x140BE6188..61C6) en B recibe el indice A[clave] (0x140BE6343..6397);
    ''' fuera de B el actor no reproduce nada (el NullAssetLoader del actor, 0x140BE7110): ese clip no se ofrece;</item>
    ''' <item>indice -> archivo (0x140BDF110): nombre = animationNames[i] (si es nulo, animationFilenames[i], 0x140BDF1FA..244); carpeta = la
    ''' del proyecto + '\' + animationPath (0x140BDF18A..19A); ruta = carpeta + '\' + nombre, normalizada ('.\' se saltea, '..\' sube, '/'
    ''' -> '\', 0x140EC1280), con la ultima letra cambiada por 'x' (0x140BDF2C7).</item>
    ''' </list>
    ''' Devuelve clave -> archivo (relativo a Data, sin 'meshes\'); Nothing si el personaje no se lee.</summary>
    Private Shared Function ArchivosDelPersonajeSse(p As PersonajeDelProyecto, proj As String) As Dictionary(Of String, String)
        If p Is Nothing OrElse p.AnimationNames Is Nothing Then Return Nothing
        Dim nombres = p.AnimationNames, archivos = If(p.AnimationFilenames, New List(Of String))
        Dim clave = Function(s As String) As String
                        Dim k = s.LastIndexOf("\"c)
                        Return If(k >= 0, s.Substring(k), s)
                    End Function
        Dim indice As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)       ' mapa A (gana la ultima)
        Dim conArchivo As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)              ' las claves del mapa B
        For i = 0 To nombres.Count - 1
            If nombres(i) Is Nothing Then Continue For
            indice(clave(nombres(i))) = i
            Dim archivo = If(i < archivos.Count AndAlso Not String.IsNullOrEmpty(archivos(i)), archivos(i), nombres(i))
            If Not String.IsNullOrEmpty(archivo) Then conArchivo.Add(clave(nombres(i)))
        Next
        Dim r As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each kv In indice
            If Not conArchivo.Contains(kv.Key) Then Continue For
            Dim ruta = ArchivoDeLaAnimacion(p, proj, kv.Value)
            If ruta <> "" Then r(kv.Key) = ruta
        Next
        Return r
    End Function

    ''' <summary>Skyrim SE: the file of the character's animation <paramref name="i"/> (0x140BDF110; <see cref="ArchivosDelPersonajeSse"/>); "" if it has no such
    ''' one.</summary>
    Private Shared Function ArchivoDeLaAnimacion(p As PersonajeDelProyecto, proj As String, i As Integer) As String
        If p Is Nothing OrElse p.AnimationNames Is Nothing OrElse i < 0 OrElse i >= p.AnimationNames.Count Then Return ""
        Dim archivos = If(p.AnimationFilenames, New List(Of String))
        Dim nombre = If(p.AnimationNames(i), If(i < archivos.Count, archivos(i), ""))
        Dim ruta = ResolveActorRelative(DirName(NormHkx(proj)) & "\" & p.AnimationPath, nombre.Replace("/"c, "\"c))
        Return If(String.IsNullOrEmpty(ruta), "", CanonHkx(ruta.Substring(0, ruta.Length - 1) & "x"))
    End Function

    ''' <summary>La clave de un animationName de un hkbClipGenerator (0x140BE6188..61C6): la cola desde la ultima '\', o el nombre entero.</summary>
    Private Shared Function ClaveDelClipSse(animationName As String) As String
        Dim k = animationName.LastIndexOf("\"c)
        Return If(k >= 0, animationName.Substring(k), animationName)
    End Function

    ' Índice de existencia: todos los .hkx/.hkt del load order, canon (sin Meshes\, .hkt→.hkx) OrdinalIgnoreCase.
    Private Shared Function BuildAnimExistenceSet() As HashSet(Of String)
        Dim s As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each key In FilesDictionary_class.Dictionary.Keys
            If key.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase) OrElse key.EndsWith(".hkt", StringComparison.OrdinalIgnoreCase) Then s.Add(CanonHkx(key))
        Next
        Return s
    End Function

    ' Canon de un path .hkx/.hkt: quita "Meshes\", normaliza .hkt→.hkx. NO lowercasea (el match es OrdinalIgnoreCase;
    ' preservar case para que el path resuelto cargue tal cual vía FilesDictionary, que es OrdinalIgnoreCase igual).
    Friend Shared Function CanonHkx(p As String) As String
        If String.IsNullOrEmpty(p) Then Return ""
        p = p.Replace("/"c, "\"c)
        If p.StartsWith("Meshes\", StringComparison.OrdinalIgnoreCase) Then p = p.Substring(7)
        Return NormHkx(p)
    End Function

    ''' <summary>Skeleton de Havok SÓLIDO para NPC Manager: NO el "hermano" del skeleton.nif (heurístico
    ''' de WM), sino el <c>rigName</c> que declara el behavior character. Cadena: project .hkx →
    ''' hkbProjectStringData.CharacterFilenames → character .hkx → hkbCharacterStringData.RigName
    ''' (ej. "CharacterAssets\skeleton.HKT", relativo a la carpeta del actor = dirname del project).
    ''' Devuelve el path .hkx normalizado (o "" si no se pudo resolver).</summary>
    Public Shared Function ResolveHavokSkeleton(rb As ResolvedRaceBehavior, loadBehaviorHkx As Func(Of String, Byte())) As String
        If IsNothing(rb) OrElse loadBehaviorHkx Is Nothing OrElse String.IsNullOrWhiteSpace(rb.Project) Then Return ""
        Dim actorRoot = DirName(rb.Project)   ' p.ej. "actors\Character"

        Dim p = LeerPersonaje(rb.Project, loadBehaviorHkx, actorRoot)
        If p Is Nothing OrElse String.IsNullOrWhiteSpace(p.RigName) Then Return ""
        Return NormHkx(CombineActor(actorRoot, p.RigName))
    End Function


    ''' <summary>True si el clip rebota en vez de loopear. ⛔ Se normaliza porque la clave del dedup tiene que
    ''' separar por lo que el consumidor REALMENTE hace: en la app los modos 0, 1 y 2 se reproducen los tres en
    ''' loop (decisión del usuario: que un SINGLE_PLAY loopee es deliberado), así que meterlos crudos en la
    ''' clave partía variantes que suenan igual — medido, 203 entradas idénticas de más en SSE. El 3 sí se
    ''' reproduce distinto (onda triangular, ver HkxAnimationPlayer.FrameForNow) y por eso sí separa.</summary>
    Private Shared Function EsPingPong(mode As Integer) As Boolean
        Return mode = 3
    End Function

    ''' <summary>Normaliza la velocidad autorada a la que de verdad se reproduce. Ver
    ''' <see cref="ResolvedAnimationClip.VelocidadReproduccion"/>, que es donde queda guardada.</summary>
    Private Shared Function VelocidadEfectiva(speed As Single) As Single
        If Not Single.IsFinite(speed) OrElse speed = 0.0F Then Return 1.0F
        Return speed
    End Function

    ''' <summary>Clave de deduplicación de clips. ⛔ NO es sólo el archivo: dos hkbClipGenerator pueden apuntar
    ''' al MISMO .hkx y reproducirlo distinto. Medido: 161 archivos de FO4 y 796 de SSE tienen clips con
    ''' crop/speed distintos entre sí; con la clave vieja sobrevivía UNO ARBITRARIO (el primero del walk) y su
    ''' crop decída por todos — es lo que hacía que RudderLeft/RudderStraight/RudderRight (mismo
    ''' RudderAndFlaps.hkx, crops 0,0333/0,0333/0) colapsaran en una sola entrada y el timón volara.
    ''' <para>⛔ Sólo la usa el WALK. El pase IDLE NO deduplica por esta clave sino por ARCHIVO: es un pase de
    ''' COBERTURA y el record IDLE declara el archivo (GNAM) y el evento (ENAM), NO parámetros de
    ''' reproducción. Deduplicar el pase IDLE por variante fabricaba una entrada "×1, sin crop" que ningún dato
    ''' respalda — justo la over-inclusion que prohíbe la ley 100 % DATA-DRIVEN de más arriba.</para>
    ''' <para>`InvariantCulture` a propósito: `"R"` usa CurrentCulture y acá daría "0,0333" con coma —
    ''' consistente dentro del proceso, pero rompe cualquier golden comparado entre máquinas. `+ 0.0F`
    ''' normaliza el −0 (`(-0.0F):R` = "-0" ≠ "0" pero −0,0F = 0,0F ⇒ no deduplicarían). El crop no finito se
    ''' mapea a 0 porque es lo que el player va a hacer con él; medido 0 casos en vanilla (28.954 valores), es
    ''' seguro para mods.</para></summary>
    Private Shared Function ClaveDedup(animFile As String, crop0 As Single, crop1 As Single,
                                       velocidadEfectiva As Single, esPingPong As Boolean, generador As GeneradorSincronizado) As String
        Dim ci = Globalization.CultureInfo.InvariantCulture
        Dim c0 = If(Single.IsFinite(crop0), crop0, 0.0F) + 0.0F
        Dim c1 = If(Single.IsFinite(crop1), crop1, 0.0F) + 0.0F
        Return String.Concat(animFile, "|", c0.ToString("R", ci),
                             "|", c1.ToString("R", ci),
                             "|", (velocidadEfectiva + 0.0F).ToString("R", ci),
                             "|", If(esPingPong, "pp", "lp"),
                             "|", If(generador.Prefijo Is Nothing, "-", "s:" & generador.Prefijo & "#" & generador.AnimationBindingIndex.ToString(ci)),
                             If(generador.Espejo Is Nothing, "", "|m"),
                             If(generador.EspejosDelGrafo Is Nothing, "", "|g" & String.Concat(generador.EspejosDelGrafo.Aditivos.Select(Function(a) If(a, "1", "0")))))
    End Function

    ' dirname con separador backslash (los paths de FO4 usan "\").
    Private Shared Function DirName(p As String) As String
        Dim i = p.LastIndexOf("\"c)
        Return If(i > 0, p.Substring(0, i), "")
    End Function

    ' Combina actorRoot + path actor-relativo; si el path ya es absoluto (empieza con actors\/meshes\), lo deja.
    Private Shared Function CombineActor(actorRoot As String, rel As String) As String
        If String.IsNullOrWhiteSpace(rel) Then Return rel
        Dim lc = rel.TrimStart("\"c)
        If lc.StartsWith("actors\", StringComparison.OrdinalIgnoreCase) OrElse lc.StartsWith("meshes\", StringComparison.OrdinalIgnoreCase) Then Return lc
        If actorRoot = "" Then Return lc
        Return actorRoot.TrimEnd("\"c) & "\" & lc
    End Function

    ' Combina con actorRoot y RESUELVE segmentos "..\" / ".\" → path Data-relativo limpio (ej.
    ' "Actors\Molerat" + "..\Bloatfly\Animations\X.hkx" = "Actors\Bloatfly\Animations\X.hkx").
    Private Shared Function ResolveActorRelative(actorRoot As String, rel As String) As String
        If String.IsNullOrWhiteSpace(rel) Then Return ""
        Return SinPuntos(CombineActor(actorRoot, rel))
    End Function

    ''' <summary>The engine's join of a folder and a path: always one after the other, with «.\» skipped and «..\» going up (0x140EC1280, 0x14167F0B0).</summary>
    Private Shared Function JuntarRuta(carpeta As String, rel As String) As String
        Return SinPuntos(carpeta & "\" & rel)
    End Function

    Private Shared Function SinPuntos(ruta As String) As String
        Dim stack As New List(Of String)
        For Each seg In ruta.Split("\"c)
            If seg = "" OrElse seg = "." Then Continue For
            If seg = ".." Then
                If stack.Count > 0 Then stack.RemoveAt(stack.Count - 1)
            Else
                stack.Add(seg)
            End If
        Next
        Return String.Join("\", stack)
    End Function

    ' Carga probando candidatos de path (con/sin "Meshes\", .hkx/.hkt).
    Public Shared Function LoadFirstHkxCandidate(loader As Func(Of String, Byte()), path As String) As Byte()
        For Each cand In Candidates(path)
            Dim b = loader(cand)
            If b IsNot Nothing AndAlso b.Length > 0 Then Return b
        Next
        Return Nothing
    End Function

    Private Shared Iterator Function Candidates(path As String) As IEnumerable(Of String)
        If String.IsNullOrWhiteSpace(path) Then Return
        Dim variants As New List(Of String) From {path}
        If path.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase) Then variants.Add(path.Substring(0, path.Length - 4) & ".hkt")
        If path.EndsWith(".hkt", StringComparison.OrdinalIgnoreCase) Then variants.Add(path.Substring(0, path.Length - 4) & ".hkx")
        For Each v In variants
            Yield v
            If Not v.StartsWith("Meshes\", StringComparison.OrdinalIgnoreCase) Then Yield "Meshes\" & v
        Next
    End Function

    Private Shared Function NormHkx(p As String) As String
        If String.IsNullOrWhiteSpace(p) Then Return ""
        If p.EndsWith(".hkt", StringComparison.OrdinalIgnoreCase) Then Return p.Substring(0, p.Length - 4) & ".hkx"
        Return p
    End Function

    ''' <summary>Agrega una entrada de COBERTURA para un archivo que el walk no alcanzó.
    ''' <para>⛔ Recibe `archivosVistos` (por ARCHIVO) y no `byClip` (por VARIANTE): después de este pase nadie
    ''' vuelve a leer byClip — su único lector es el walk, que ya corrió entero — así que escribirlo acá era
    ''' estado muerto. Y esta entrada NO declara parámetros de reproducción porque el record IDLE no los
    ''' tiene: los de abajo son defaults, no datos.</para>
    ''' <para>pre-S7 paso 5 (5.3): the clip carries the path of the IDLE that offers it (<paramref name="camino"/>, set by
    ''' RaceBehaviorResolver.IdlesDeLaRaza: A = chain up to an action, B = played directly; adenda §1.3). The pass is by FILE: a file that
    ''' an A and a B IDLE both name keeps the path of the first IDLE in rb.IdleAnimations order.</para>
    ''' <para>The mirror (user decision of 17-dec: «sin espejo, como hoy»): the entry is offered UNMIRRORED (GeneradorSincronizado.SinGenerador).
    ''' In Fallout 4 the IDLE's file reaches, with its event, a DynamicAnimationTaggingGenerator that plays it through its pDefaultGenerator
    ''' (its only child, 0x1419F7270 / 0x1419F7290), and 50 of the corpus's 256 default generators have FLAG_MIRROR
    ''' (re\espejo\censo_espejo_idle_fo4.txt); WHICH one gets an IDLE depends on the graph's state machine at that moment, which the app does
    ''' not model, and this entry names a file, not a generator (re\espejo\re_espejo.md 3.5).</para></summary>
    Private Shared Sub AddIdleClip(animFile As String, category As String, camino As CaminoIdle, archivosVistos As HashSet(Of String), result As List(Of ResolvedAnimationClip))
        Dim clip As New ResolvedAnimationClip With {
            .AnimationFile = animFile,
            .ClipName = "",
            .PlaybackSpeed = 1.0F,
            .Camino = If(camino = CaminoIdle.A, CaminoDelClip.IdleA, CaminoDelClip.IdleB),
            .RequiresFemale = False,
            .Category = category
        }
        archivosVistos.Add(animFile)
        result.Add(clip)
    End Sub

    Private Shared Function RoleName(role As Integer) As String
        Select Case role
            Case 0 : Return "MT"
            Case 1 : Return "Weapon"
            Case 2 : Return "Furniture"
            Case 3 : Return "Idle"
            Case 4 : Return "Pipboy"
            Case Else : Return "Other"
        End Select
    End Function
End Class

''' <summary>pre-S7 paso 5 (5.3): how an actor reaches a clip (adenda §1.3): its graph, or an IDLE of path A or B.</summary>
Public Enum CaminoDelClip
    Grafo = 0
    IdleA = 1
    IdleB = 2
End Enum

''' <summary>Una animación reproducible del NPC/raza: el archivo de clip .hkx, el nombre del clip
''' (hkbClipGenerator), velocidad, y el contexto (Roles + behaviors de origen). Se reproduce con
''' HkxPoseImport sobre el skeleton de la raza.</summary>
Public Class ResolvedAnimationClip
    Public AnimationFile As String = ""        ' path Data-relativo YA RESUELTO por existencia (.hkt→.hkx)
    Public ClipName As String = ""             ' nombre del hkbClipGenerator
    Public PlaybackSpeed As Single = 1.0F
    ''' <summary>Segundos recortados del ARRANQUE por el hkbClipGenerator (cropStartAmountLocalTime).
    ''' El motor NO reproduce ese tramo. Medido: 212 de 4.504 clips de FO4 y 95 de 9.973 de SSE tienen
    ''' crop; peor cropStart 6,667 s (FO4) / 9,644 s (SSE).</summary>
    Public CropStartLocalTime As Single = 0.0F
    ''' <summary>Segundos recortados del FINAL (cropEndAmountLocalTime).</summary>
    Public CropEndLocalTime As Single = 0.0F
    ''' <summary>hkbClipGenerator::m_mode. Censado sobre 14.477 generators de los dos juegos:
    ''' 0=SINGLE_PLAY (7.298), 1=LOOPING (6.459), 2=USER_CONTROLLED (719), 3=PING_PONG (<b>1</b>:
    ''' tailbehavior.hkx :: 1HM_WalkForward, sólo SSE). ⛔ Los NOMBRES del enum salen del SDK de Havok,
    ''' NO están medidos por RE en este repo: lo medido es que sólo aparecen los valores 0..3.
    ''' <para>Decisión del usuario: 0/1/2 se reproducen TODOS en loop en la app (que un SINGLE_PLAY
    ''' loopee es deliberado, no un bug). El 3 sí cambia la reproducción — ver <see cref="EsPingPong"/>.</para></summary>
    Public PlaybackMode As Integer = 0
    ''' <summary>Sufijo que DISTINGUE esta variante de las otras del MISMO archivo (" · crop 0,033–0 s",
    ''' " · ×−1"). Vacío si el archivo tiene una sola variante ⇒ el 100 % de lo que había antes se ve igual.
    ''' Lo estampa <see cref="EnumerateClips"/> AL FINAL (no al final del walk: el pase IDLE agrega
    ''' después). Medido: 40 etiquetas ambiguas en 17 archivos de FO4 y 58 en 20 de SSE sin esto.
    ''' <para>The mirror (approved 16-dec): an entry its clip generator plays mirrored carries «(mirrored)» here, alone in its file too.</para></summary>
    Public VarianteSufijo As String = ""
    ''' <summary>El clip rebota (ida y vuelta) en vez de loopear: <see cref="PlaybackMode"/> = 3.
    ''' <para>⛔ Se guarda DERIVADO en vez de exponer un helper Public: `MainForm` vive en otro ensamblado y
    ''' `Friend` no cruza (los 8 InternalsVisibleTo de esta lib son todos probes, ninguno es la app), pero el
    ''' .vbproj declara ocho veces que la superficie de API que se DISTRIBUYE no cambia. Un campo de datos no
    ''' es superficie nueva; una función Public sí.</para></summary>
    Public IsPingPong As Boolean = False
    ''' <summary>Velocidad con la que el clip REALMENTE se reproduce, SIGNO INCLUIDO: 0, NaN y ±Inf valen ×1.
    ''' <para>⛔ UNA ley, UN lugar. `MainForm.vb` repetía esta normalización a mano y quedaba acoplada a la
    ''' clave del dedup por convención: el día que una cambiara, el dedup separaba variantes que se reproducen
    ''' igual (o al revés) y ningún gate lo veía. Ahora las dos leen ESTE campo.</para>
    ''' <para>El signo NO se puede tirar: Bethesda autora la animación hacia atrás reproduciendo la de adelante
    ''' en reversa — `RifleIdleReadyCoverRightKneelShuffleBackward` apunta a `...ShuffleForward.hkt` con
    ''' speed −1. Medido: 108 clips negativos (17 FO4 + 91 SSE) y 51 archivos donde el signo es lo ÚNICO que
    ''' separa dos variantes.</para>
    ''' <para>El 0 aparece ENTERO cuando el PackfileFormat no es Fallout64 ni Skyrim64: HkbLayout cae al
    ''' `Case Else` con ClipPlaybackSpeed = -1 y ReadSingleAt devuelve 0.0F para TODOS los generators de ese
    ''' archivo (HkxBehaviorGraphParser.vb:272-273, :297). Medido: 34 clips con speed 0 en vanilla.</para></summary>
    Public VelocidadReproduccion As Single = 1.0F
    ''' <summary>pre-S7 paso 5 (5.1, unit 6), S8: the synchronized generator the clip plays under and the actor's part in it, a paired clip of Fallout 4, or <see cref="GeneradorSincronizado.SinGenerador"/>. The session binds by it (HkxPoseImportSession.Create).</summary>
    Public Generador As GeneradorSincronizado = GeneradorSincronizado.SinGenerador
    ''' <summary>Aditivo (overlay, no pose standalone): lo que contesta el dueño único, <see cref="GeneradorSincronizado.EsAditivo"/>, con el blendHint del
    ''' archivo. Lo puebla DetectHkxFlags (lazy, carga el archivo). El selector lo muestra con insignia ⊕.</summary>
    Public IsAdditive As Boolean = False
    ''' <summary>El crop que declara el hkbClipGenerator NO se puede honrar y el clip se va a reproducir
    ''' ENTERO. Lo decide <c>HkxAnimationPlayer.RangoDeCrop</c>, la MISMA funcion que despues aplica el
    ''' rango: si se calculara aparte, el picker podria decir una cosa y el player hacer otra.
    ''' <para>Solo tiene sentido con <see cref="HkxFlagsKnown"/> = True: hasta que la pasada lazy lea el
    ''' archivo no se sabe (hace falta la Duration del .hkx, que no esta en el behavior graph).
    ''' Medido: 38 clips de FO4 con crop que deja el rango vacio.</para></summary>
    Public CropIgnorado As Boolean = False
    ''' <summary>True cuando la pasada lazy ya leyo el .hkx y lleno lo que SOLO sale del archivo:
    ''' <see cref="IsAdditive"/> y <see cref="CropIgnorado"/>. Guard de <c>DetectHkxFlags</c> para no
    ''' recargar. (Se llamaba AdditiveKnown, cuando el additive era lo unico que la pasada leia.)</summary>
    Public HkxFlagsKnown As Boolean = False
    ''' <summary>pre-S7 paso 5 (5.3): how the actor reaches the clip (adenda §1.3), set by <see cref="BehaviorClipEnumerator.EnumerateClips"/>,
    ''' the only one that knows it: <see cref="CaminoDelClip.Grafo"/> = a hkbClipGenerator of the actor's graph (root behavior or a
    ''' reachable subgraph); <see cref="CaminoDelClip.IdleA"/> / <see cref="CaminoDelClip.IdleB"/> = an IDLE record of path A (chosen by
    ''' action) or B (played directly).</summary>
    Public Camino As CaminoDelClip = CaminoDelClip.Grafo
    ''' <summary>True = the clip came from the walk of the behavior graph; False = from an IDLE record (no behavior metadata). Derived
    ''' from <see cref="Camino"/>, its single source.</summary>
    Public ReadOnly Property FromBehaviorGraph As Boolean
        Get
            Return Camino = CaminoDelClip.Grafo
        End Get
    End Property
    ''' <summary>Categoría semántica del clip cuando vino de un patrón IDLE (Talk_M/IdleDialogue/Listen/…); "" si no.</summary>
    Public Category As String = ""
    Public ReadOnly Property Roles As New List(Of String)               ' MT/Weapon/Furniture/Idle/Pipboy/Core
    Public ReadOnly Property SourceBehaviorFiles As New List(Of String) ' behavior .hkx que lo contienen
    ''' <summary>Ejes de ESTADO (nombre del tipo KYWD.TNAM de los SAKD del subgraph: "Anim Injured"/"Anim Archetype"/
    ''' "Anim Flavor"/"Attach Point"…), o "Normal" si el subgraph no tiene keyword de estado. Para el árbol del selector.</summary>
    Public ReadOnly Property StateAxes As New List(Of String)
    ''' <summary>True si el clip SOLO es alcanzable vía subgraphs que requieren la keyword 'Anim Gender' (Female).
    ''' Se pone False en cuanto un subgraph NEUTRO (sin gender) lo alcanza (queda disponible para varón).
    ''' El selector lo usa para el checkbox "filter by gender".</summary>
    Public RequiresFemale As Boolean = True
End Class

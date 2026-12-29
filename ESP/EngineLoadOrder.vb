Imports System.IO
Imports System.Text
Imports System.Threading.Tasks

''' <summary>THE GAME'S PLUGIN ORDER, read from SkyrimSE.exe and Fallout4.exe (re_orden_sse.md, re_orden.md). The only place that knows it: the
''' load of the records, the FormID slots, the archive priority, the first window and the headless bake read the list from here.
''' <para>The law, both games:
''' <list type="number">
''' <item>The files: every .esm / .esp / .esl of Data with one of the attributes 0xA0 / 0x2A0 and a size above 0 (Skyrim 0x1401BE23B, 0x1401BE2ED;
''' Fallout 4 0x1402E75DD). Fallout 4 asks neither of its official files (0x1402E71C6..726F).</item>
''' <item>Plugins.txt: every line but the ones that start with '#'; a leading '*' makes it active. No trimming, ';' is no comment, ANSI
''' (Skyrim 0x1401C09C0, Fallout 4 0x14024D760). A line counts when its file and all its direct masters are in Data (Skyrim 0x1401BFC27,
''' Fallout 4 0x1402E91A3).</item>
''' <item>The order (Skyrim 0x1401BFA80, Fallout 4 0x1402E9020): the official files of the table, the .ccc, the masters of Plugins.txt, the masters
''' nobody named, the others of Plugins.txt, the rest. The official and .ccc files present are always active.</item>
''' <item>The correction (Skyrim 0x1401BE500, Fallout 4 0x1402E78A0): a file of the master group gets its masters before it, plain .esp files too.
''' A plain .esp listed before its master stays there.</item>
''' <item>The load (Skyrim 0x1401BEC90, Fallout 4 0x1402E8020): a master of Data that is not active is made active; a file whose header version is above the
''' limit is made inactive; a master that is missing or above the limit stops the load of every plugin.</item>
''' </list></para>
''' <para>No session state: the game, the Data folder and the bytes of both lists come in as arguments. VR: there is no executable to read, so
''' its extra master, its light rules and the missing .ccc are what the app did before, not a law read from it; the attribute, the size and the
''' version limit are not applied there.</para></summary>
Public NotInheritable Class EngineLoadOrder

    Private Sub New()
    End Sub

#Region "The rules of each game"

    ''' <summary>What differs between the games.</summary>
    Public NotInheritable Class GameRules
        ''' <summary>The game's own master. Always loaded by the app (Skyrim SE activates it at 0x14065588C..A9; Fallout 4 when Plugins.txt
        ''' activates nothing, 0x140C32694..CC, else as the master of the others).</summary>
        Public ReadOnly BaseFile As String
        ''' <summary>The official files in the order of the executable's table, then the VR master.</summary>
        Public ReadOnly Officials As IReadOnlyList(Of String)
        ''' <summary>The Creation Club list's file name, "" when the build has none (VR).</summary>
        Public ReadOnly CccName As String
        Friend ReadOnly AttributeMask As FileAttributes
        ''' <summary>The highest header version the game loads, compared as Single; +infinity where it is not known (VR).</summary>
        Public ReadOnly HeaderLimit As Single
        Friend ReadOnly Skyrim As Boolean
        Friend ReadOnly Vr As Boolean

        Friend Sub New(game As Config_App.Game_Enum, vr As Boolean)
            Me.Vr = vr
            Skyrim = (game = Config_App.Game_Enum.Skyrim)
            Dim oficiales As List(Of String)
            If Skyrim Then
                BaseFile = "Skyrim.esm"
                ' the table 0x1420D9760 (read by 0x14159A1D0, count 0x1401BFDCA)
                oficiales = New List(Of String) From {
                    "Dawnguard.esm",       ' 0x141B519D8
                    "HearthFires.esm",     ' 0x141B519E8
                    "Dragonborn.esm",      ' 0x141B519F8
                    "Update.esm"}          ' 0x141B51A08
                If vr Then oficiales.Add("SkyrimVR.esm")
            Else
                BaseFile = "Fallout4.esm"
                ' the table 0x142F999F0 (read by 0x1422B4CC0, 0x1402E928F..933C)
                oficiales = New List(Of String) From {
                    "DLCRobot.esm", "DLCworkshop01.esm", "DLCCoast.esm", "DLCworkshop02.esm", "DLCworkshop03.esm", "DLCNukaWorld.esm",
                    "DLCUltraHighResolution.esm"}
                If vr Then oficiales.Add("Fallout4_VR.esm") Else oficiales.Add("DLCDummy10thAnniversary.esm")
            End If
            Officials = oficiales
            CccName = If(vr, "", If(Skyrim, "Skyrim.ccc", "Fallout4.ccc"))                          ' 0x1420D9758 / 0x142F99A80
            AttributeMask = If(vr, CType(-1, FileAttributes), CType(If(Skyrim, &HA0, &H2A0), FileAttributes))
            HeaderLimit = If(vr, Single.PositiveInfinity, If(Skyrim, 1.7101F, 1.0F))                ' 0x1417F7594 / 0x142929458
        End Sub

        ''' <summary>The game's own master and the official files, in that order.</summary>
        Public Function BaseAndOfficials() As IEnumerable(Of String)
            Return Officials.Prepend(BaseFile)
        End Function
    End Class

    Private Shared ReadOnly _rules As GameRules() = {
        New GameRules(Config_App.Game_Enum.Fallout4, False), New GameRules(Config_App.Game_Enum.Fallout4, True),
        New GameRules(Config_App.Game_Enum.Skyrim, False), New GameRules(Config_App.Game_Enum.Skyrim, True)}

    Public Shared Function RulesOf(game As Config_App.Game_Enum, vr As Boolean) As GameRules
        Return _rules(If(game = Config_App.Game_Enum.Skyrim, 2, 0) + If(vr, 1, 0))
    End Function

    ''' <summary>The rules of the configured game (Config_App: the game and its executable).</summary>
    Public Shared Function CurrentRules() As GameRules
        Return RulesOf(Config_App.Current.Game, PluginManager.IsVrBuild())
    End Function

#End Region

#Region "The two lists: bytes to names"

    Private Shared ReadOnly _ansi As New Lazy(Of Encoding)(
        Function()
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)
            Return Encoding.GetEncoding(0, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback)
        End Function)

    ''' <summary>The system's ANSI page, the encoding of both lists: the game uses the A functions and compares bytes with _stricmp, and neither
    ''' executable declares another page. Reading never throws (a line it cannot decode matches no file, as in the game); writing a name it
    ''' cannot represent throws <see cref="EncoderFallbackException"/>.</summary>
    Public Shared ReadOnly Property Ansi As Encoding
        Get
            Return _ansi.Value
        End Get
    End Property

    Friend Shared ReadOnly Utf8Mark As Byte() = {&HEF, &HBB, &HBF}

    Friend Shared Function HasUtf8Mark(bytes As Byte()) As Boolean
        Return bytes IsNot Nothing AndAlso bytes.Length >= 3 AndAlso bytes(0) = Utf8Mark(0) AndAlso bytes(1) = Utf8Mark(1) AndAlso bytes(2) = Utf8Mark(2)
    End Function

    ''' <summary>One line of Plugins.txt as the game reads it. <see cref="Name"/> is "" when the line is not a name.</summary>
    Public Structure ListLine
        ''' <summary>The bytes of the line, without its end.</summary>
        Public Raw As Byte()
        Public Name As String
        Public Active As Boolean
    End Structure

    ''' <summary>A physical line of a list file: its bytes without the end, and the end it has in the file (CR LF, LF, or none in the last one).</summary>
    Friend Structure PhysicalLine
        Public Raw As Byte()
        Public Ending As Byte()
    End Structure

    ''' <summary>The physical lines of a list file (the text mode of the C runtime: CR LF and LF end a line).</summary>
    Friend Shared Function SplitLines(bytes As Byte()) As List(Of PhysicalLine)
        Dim r As New List(Of PhysicalLine)
        If bytes Is Nothing Then Return r
        Dim start = 0
        While start < bytes.Length
            Dim lf = Array.IndexOf(bytes, CByte(10), start)
            Dim nextLine = If(lf < 0, bytes.Length, lf + 1)
            Dim last = If(lf < 0, bytes.Length, lf)
            If lf > start AndAlso bytes(lf - 1) = 13 Then last -= 1
            r.Add(New PhysicalLine With {.Raw = bytes.AsSpan(start, last - start).ToArray(), .Ending = bytes.AsSpan(last, nextLine - last).ToArray()})
            start = nextLine
        End While
        Return r
    End Function

    ''' <summary>THE LAW OF ONE LINE of Plugins.txt: '#' in the first column makes it a comment (0x1401C0AC0), an empty one is skipped
    ''' (0x1401C0AC9), a leading '*' is the active mark and is taken off (0x1401C0AEB). Nothing else is trimmed or skipped.</summary>
    Friend Shared Function ParseLine(raw As Byte()) As ListLine
        Dim r As New ListLine With {.Raw = raw, .Name = ""}
        If raw Is Nothing OrElse raw.Length = 0 OrElse raw(0) = AscW("#"c) Then Return r
        r.Active = raw(0) = AscW("*"c)
        r.Name = Ansi.GetString(raw, If(r.Active, 1, 0), raw.Length - If(r.Active, 1, 0))
        Return r
    End Function

    ''' <summary>Plugins.txt as the game reads it, with fgets over a buffer of 0x200 (0x1401C0A3C): a longer line goes in pieces.</summary>
    Public Shared Function ReadLines(bytes As Byte()) As List(Of ListLine)
        Const Pieza As Integer = &H200 - 1
        Dim r As New List(Of ListLine)
        For Each linea In SplitLines(bytes).Select(Function(l) l.Raw)
            If linea.Length <= Pieza Then
                r.Add(ParseLine(linea))
            Else
                For desde = 0 To linea.Length - 1 Step Pieza
                    r.Add(ParseLine(linea.Skip(desde).Take(Pieza).ToArray()))
                Next
            End If
        Next
        Return r
    End Function

    ''' <summary>The Creation Club list: cut at CR and LF (strtok_s, 0x1401F53B0), no comments and no trimming; repeated names once
    ''' (0x1422B4410).</summary>
    Public Shared Function ReadCcc(bytes As Byte()) As List(Of String)
        If bytes Is Nothing Then Return New List(Of String)
        Return Ansi.GetString(bytes).Split({vbCr(0), vbLf(0)}, StringSplitOptions.RemoveEmptyEntries).
            Distinct(StringComparer.OrdinalIgnoreCase).ToList()
    End Function

    ''' <summary>The .ccc file the game reads, "" when there is none: Data's, and only without it the one beside the executable; they are never
    ''' mixed (0x140ECEAC0: the prefix `data` before the bare name / 0x1416A88D0). A .ccc inside a BSA / BA2, which the game reads first, is not
    ''' looked for: the archives are mounted from this same order.</summary>
    Public Shared Function LocateCcc(rules As GameRules, dataPath As String, exePath As String) As String
        If rules.CccName = "" Then Return ""
        If Not String.IsNullOrEmpty(dataPath) Then
            Dim enData = Path.Combine(dataPath, rules.CccName)
            If File.Exists(enData) Then Return enData
        End If
        If Not String.IsNullOrEmpty(exePath) AndAlso File.Exists(exePath) Then
            Dim junto = Path.Combine(Path.GetDirectoryName(exePath), rules.CccName)
            If File.Exists(junto) Then Return junto
        End If
        Return ""
    End Function

    ''' <summary>The bytes of a list file, Nothing when there is none. A mod manager may be writing it: it is opened for shared reading.</summary>
    Public Shared Function ReadListFile(path As String) As Byte()
        If String.IsNullOrEmpty(path) OrElse Not File.Exists(path) Then Return Nothing
        Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
            Dim b(CInt(fs.Length) - 1) As Byte
            fs.ReadExactly(b)
            Return b
        End Using
    End Function

#End Region

#Region "The plugins of Data"

    ''' <summary>One .esm / .esp / .esl of Data.</summary>
    Public NotInheritable Class PluginFile
        Public ReadOnly Name As String
        ''' <summary>In the master group: the extension .esm, the extension .esl where light plugins exist, or the ESM flag of the header
        ''' (0x1401CAF90 / 0x1402F5EB0). The light flag alone does not put a .esp in it.</summary>
        Public ReadOnly IsMaster As Boolean
        Public ReadOnly IsLight As Boolean
        ''' <summary>The masters its header names, in order; Nothing when the header could not be read.</summary>
        Public ReadOnly Masters As IReadOnlyList(Of String)
        Public ReadOnly HeaderVersion As Single
        Friend ReadOnly WriteTime As Date
        Friend ReadOnly IsEmpty As Boolean
        Friend ReadOnly NoAttribute As Boolean

        Friend Sub New(fi As FileInfo, h As Header, isMaster As Boolean, rules As GameRules)
            Name = fi.Name
            Me.IsMaster = isMaster
            WriteTime = fi.LastWriteTimeUtc
            If h IsNot Nothing Then IsLight = h.IsLight : Masters = h.Masters : HeaderVersion = h.Version
            ' Fallout 4 adds its official files without looking at either (0x1402E71C6..726F)
            Dim exento = rules.Vr OrElse (Not rules.Skyrim AndAlso rules.Officials.Contains(Name, StringComparer.OrdinalIgnoreCase))
            IsEmpty = Not exento AndAlso fi.Length = 0
            NoAttribute = Not exento AndAlso (fi.Attributes And rules.AttributeMask) = 0
        End Sub

        Friend ReadOnly Property MasterNames As IReadOnlyList(Of String)
            Get
                Return If(Masters, Array.Empty(Of String)())
            End Get
        End Property
    End Class

    ''' <summary>What this order needs of a header, read once per version of the file.</summary>
    Friend NotInheritable Class Header
        Public IsEsm As Boolean, IsLight As Boolean, Version As Single, Masters As String()
    End Class

    ''' <summary>The headers read, for the life of the process, by the identity of the file (path, date, size) and the light rules it was read
    ''' with: the app rewrites plugins, and a flag changes without the name changing.</summary>
    Private Shared ReadOnly _headers As New Dictionary(Of String, Header)(StringComparer.OrdinalIgnoreCase)

#If DEBUG Then
    ''' <summary>DEBUG (LoadOrderActivatorProbe case 19): how many headers were read from the disk.</summary>
    Public Shared GateHeaderReads As Integer
#End If

    ''' <summary>The header of <paramref name="fi"/>; Nothing when it cannot be read, which is not kept: the file may be in use now and readable
    ''' later.</summary>
    Friend Shared Function HeaderOf(fi As FileInfo, dataPath As String) As Header
        Dim key = fi.FullName & "|" & fi.LastWriteTimeUtc.Ticks & "|" & fi.Length & "|" & PluginManager.GroupMemoVariant(dataPath)
        Dim h As Header = Nothing
        SyncLock _headers
            If _headers.TryGetValue(key, h) Then Return h
        End SyncLock
#If DEBUG Then
        Threading.Interlocked.Increment(GateHeaderReads)
#End If
        Try
            Dim rdr As New PluginReader()
            rdr.LoadHeaderOnly(fi.FullName)
            h = New Header With {.IsEsm = rdr.IsESM, .IsLight = rdr.IsESL, .Version = rdr.HeaderVersion, .Masters = rdr.Masters.ToArray()}
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is InvalidDataException OrElse TypeOf ex Is UnauthorizedAccessException
            Dim nm = fi.Name
            Logger.LogLazy(Function() $"[LOADORDER] the header of {nm} could not be read: {ex.Message}")
            Return Nothing
        End Try
        SyncLock _headers
            _headers(key) = h
        End SyncLock
        Return h
    End Function

    ''' <summary>The plugins of a Data folder, in the order the game's scan leaves them: the masters by date of writing, then the others
    ''' (0x1401BE1B0, CompareFileTime 0x1401BE3DC).</summary>
    Public NotInheritable Class DataPlugins
        Public ReadOnly Rules As GameRules
        ''' <summary>Every plugin file, the ones the game skips included.</summary>
        Public ReadOnly Files As IReadOnlyList(Of PluginFile)
        Private ReadOnly _byName As New Dictionary(Of String, PluginFile)(StringComparer.OrdinalIgnoreCase)

        Friend Sub New(rules As GameRules, files As List(Of PluginFile))
            Me.Rules = rules
            Me.Files = files.Where(Function(f) f.IsMaster).OrderBy(Function(f) f.WriteTime).
                Concat(files.Where(Function(f) Not f.IsMaster).OrderBy(Function(f) f.WriteTime)).ToList()
            For Each f In files : _byName(f.Name) = f : Next
        End Sub

        ''' <summary>The file of Data with that name, Nothing when there is none.</summary>
        Public Function Find(name As String) As PluginFile
            Dim f As PluginFile = Nothing
            Return If(name IsNot Nothing AndAlso _byName.TryGetValue(name, f), f, Nothing)
        End Function

        ''' <summary>The file the game's list has with that name: Nothing also for a file its scan skips.</summary>
        Friend Function Listed(name As String) As PluginFile
            Dim f = Find(name)
            Return If(f Is Nothing OrElse f.IsEmpty OrElse f.NoAttribute, Nothing, f)
        End Function
    End Class

    Friend Shared Function HasPluginExtension(name As String) As Boolean
        Return {".esp", ".esm", ".esl"}.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase)
    End Function

    ''' <summary>The plugins of <paramref name="dataPath"/>. The headers not read yet are read in parallel.</summary>
    Public Shared Function ReadData(rules As GameRules, dataPath As String) As DataPlugins
        Dim files As New List(Of PluginFile)
        If Not String.IsNullOrEmpty(dataPath) AndAlso Directory.Exists(dataPath) Then
            Dim infos = New DirectoryInfo(dataPath).EnumerateFiles().Where(Function(fi) HasPluginExtension(fi.Name)).ToArray()
            Dim leidos(infos.Length - 1) As PluginFile
            Parallel.For(0, infos.Length,
                Sub(i)
                    Dim h = HeaderOf(infos(i), dataPath)
                    leidos(i) = New PluginFile(infos(i), h, PluginManager.InMasterGroup(infos(i).Name, h IsNot Nothing AndAlso h.IsEsm, dataPath), rules)
                End Sub)
            files.AddRange(leidos)
        End If
        Return New DataPlugins(rules, files)
    End Function

#End Region

#Region "The order"

    ''' <summary>A plugin that needs <see cref="Master"/>, which is missing from Data or above the version limit.</summary>
    Public NotInheritable Class MasterProblem
        Public Plugin As String, Master As String
        Public AboveLimit As Boolean
    End Class

    ''' <summary>Masters of each other (<see cref="First"/> and <see cref="Second"/>), or a file that lists itself (the two are the same).</summary>
    Public NotInheritable Class MasterCycle
        Public First As String, Second As String
        ''' <summary>Every file of the circle, in order.</summary>
        Public Names As IReadOnlyList(Of String)
    End Class

    ''' <summary>A plain .esp the list has before its master.</summary>
    Public NotInheritable Class BeforeMaster
        Public Plugin As String, Master As String
    End Class

    ''' <summary>The game's list for one installation.</summary>
    Public NotInheritable Class Resolution
        Public Data As DataPlugins
        Public Ccc As IReadOnlyList(Of String)
        ''' <summary>Every file of the game's list, in its order, active or not.</summary>
        Public Ordered As IReadOnlyList(Of PluginFile)
        ''' <summary>The plugins to load, in order. The same as the game's, except when the game loads none
        ''' (<see cref="Stopped"/>): then only the plugin at fault and the ones that need it are left out.</summary>
        Public Active As IReadOnlyList(Of String)
        ''' <summary>Active only because another plugin needs it: its name, and that plugin's.</summary>
        Public ActivatedBy As IReadOnlyDictionary(Of String, String)
        ''' <summary>What the lists ask for and is not loaded, with the reason in words.</summary>
        Public NotLoaded As IReadOnlyDictionary(Of String, String)
        Public ListedBeforeMaster As IReadOnlyList(Of BeforeMaster)
        ''' <summary>The game abandons the load of every plugin, without a word, because of this one; Nothing when it does not.</summary>
        Public Stopped As MasterProblem
        ''' <summary>The game never ends its correction of the masters; Nothing when it does. The list is then the one before it.</summary>
        Public Cycle As MasterCycle

        ''' <summary>The words for <paramref name="name"/>'s row, "" when there is nothing to say.</summary>
        Public Function NoteOf(name As String) As String
            Dim t As String = Nothing
            If NotLoaded.TryGetValue(name, t) Then Return t
            If ActivatedBy.TryGetValue(name, t) Then Return $"Loaded because {t} needs it (not enabled in Plugins.txt)"
            Dim b = ListedBeforeMaster.FirstOrDefault(Function(x) String.Equals(x.Plugin, name, StringComparison.OrdinalIgnoreCase))
            If b IsNot Nothing Then
                Return $"{b.Plugin} is listed before its master {b.Master}. The game keeps this order, so {b.Master} wins where both change the same record"
            End If
            Return ""
        End Function

        ''' <summary>What keeps the game from loading at all: the abandoned load and the circle of masters.</summary>
        Public Function StopNotes() As List(Of String)
            Dim r As New List(Of String)
            If Stopped IsNot Nothing Then
                r.Add($"The game stops loading all plugins: {Stopped.Plugin} needs {Stopped.Master} " &
                      If(Stopped.AboveLimit, "(header version above the limit)", "(missing)"))
            End If
            If Cycle IsNot Nothing Then
                r.Add(If(Cycle.First = Cycle.Second, $"The game never finishes loading: {Cycle.First} lists itself as a master",
                         $"The game never finishes loading: {Cycle.First} and {Cycle.Second} are masters of each other"))
            End If
            Return r
        End Function

        ''' <summary>The stop notes and one line per plugin that is asked for and not loaded.</summary>
        Public Function ProblemNotes() As List(Of String)
            Dim r = StopNotes()
            r.AddRange(NotLoaded.Select(Function(kv) kv.Key & ": " & kv.Value))
            Return r
        End Function

        ''' <summary>Why the game would not load the file even if it were enabled, "" when it would.</summary>
        Public Function ReasonOfTheFile(name As String) As String
            Return TextOfTheFile(Data.Find(name), Data.Rules)
        End Function
    End Class

    Private Shared Function TextOfTheFile(f As PluginFile, rules As GameRules) As String
        If f Is Nothing Then Return ""
        If f.IsEmpty Then Return "Not loaded by the game: the file is empty"
        If f.NoAttribute Then Return "Not loaded by the game: the file has no Archive or Normal attribute"
        If f.HeaderVersion > rules.HeaderLimit Then
            Return "Not loaded by the game: header version " & f.HeaderVersion.ToString(Globalization.CultureInfo.InvariantCulture) &
                   " is above the limit (" & rules.HeaderLimit.ToString(Globalization.CultureInfo.InvariantCulture) & ")"
        End If
        Return ""
    End Function

    ''' <summary>THE GAME'S LIST (the law in the class's summary). <paramref name="pluginsTxt"/> and <paramref name="ccc"/>: the bytes of the two
    ''' files, Nothing when there is none.</summary>
    Public Shared Function Resolve(data As DataPlugins, pluginsTxt As Byte(), ccc As Byte()) As Resolution
        Dim rules = data.Rules
        Dim lineas = ReadLines(pluginsTxt)
        Dim nombres = lineas.Where(Function(l) l.Name <> "").ToList()
        Dim todas = nombres.Select(Function(l) l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        Dim activas As New HashSet(Of String)(nombres.Where(Function(l) l.Active).Select(Function(l) l.Name), StringComparer.OrdinalIgnoreCase)
        Dim cccNames = ReadCcc(ccc)
        Dim forzados = rules.Officials.Concat(cccNames).ToList()

        Dim lista = data.Files.Where(Function(f) data.Listed(f.Name) IsNot Nothing).ToList()
        Dim r As New Resolution With {.Data = data, .Ccc = cccNames, .Cycle = FindCycle(lista, Function(f) f.Name, Function(f) f.IsMaster, Function(f) f.MasterNames, rules)}
        Dim corregir = Function(l As List(Of PluginFile)) If(r.Cycle IsNot Nothing, l, CorrectMasters(l, Function(f) f.Name, Function(f) f.IsMaster, Function(f) f.MasterNames, rules))

        ' The start of Skyrim corrects the scan's list and puts Update.esm behind Skyrim.esm (0x1401BDD00: 0x1401BE500, 0x1401BE770)
        If rules.Skyrim Then
            lista = corregir(lista)
            Dim update = data.Listed("Update.esm"), base = data.Listed(rules.BaseFile)
            If update IsNot Nothing AndAlso base IsNot Nothing Then
                lista.Remove(update)
                lista.Insert(lista.IndexOf(base) + 1, update)
            End If
        End If
        ' C: the named files that are in Data with all their direct masters (0x1401CC4E0 / 0x1402F72F0)
        Dim nombrados = todas.Select(Function(n) data.Listed(n)).
            Where(Function(f) f IsNot Nothing AndAlso f.MasterNames.All(Function(m) data.Listed(m) IsNot Nothing)).ToList()
        ' The game orders twice: at the start, without activating, and before the load
        For pasada = 1 To 2
            lista = corregir(Arrange(lista, nombrados, forzados.Select(Function(n) data.Listed(n))))
        Next
        r.Ordered = lista

        ' ---- what is active ----
        Dim activos As New HashSet(Of PluginFile)
        Dim base0 = data.Listed(rules.BaseFile)
        If base0 IsNot Nothing Then activos.Add(base0)
        For Each f In forzados.Select(Function(n) data.Listed(n)).Concat(nombrados.Where(Function(x) activas.Contains(x.Name)))
            If f IsNot Nothing Then activos.Add(f)
        Next

        ' ---- the load (0x1401CC550 / 0x1402F7360) ----
        Dim noCarga As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Dim porOtro As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Dim fallas As New Dictionary(Of PluginFile, MasterProblem)
        Dim pedidos = lista.Where(Function(f) activos.Contains(f)).ToList()
        For Each f In pedidos
            Dim propio = TextOfTheFile(f, rules)
            If propio <> "" Then activos.Remove(f) : noCarga(f.Name) = propio
        Next
        For Each f In pedidos
            If Not activos.Contains(f) Then Continue For
            Dim falla = NeedOf(f, data, fallas, New HashSet(Of PluginFile))
            If falla IsNot Nothing Then
                If r.Stopped Is Nothing Then r.Stopped = falla
                activos.Remove(f)
                noCarga(f.Name) = If(falla.AboveLimit, $"Not loaded by the game: its master {falla.Master} has a header version above the limit",
                                     "Not loaded by the game: missing master " & falla.Master)
                Continue For
            End If
            ActivateMasters(f, data, activos, porOtro)
        Next
        ' Each name as the first list that has it writes it (the table, the .ccc, Plugins.txt), as before S8: it goes on to the file names and the
        ' headers this app writes, and Data may spell it otherwise.
        Dim escrito As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each n In rules.BaseAndOfficials().Concat(cccNames).Concat(todas) : escrito.TryAdd(n, n) : Next
        r.Active = lista.Where(Function(f) activos.Contains(f)).Select(Function(f) escrito.GetValueOrDefault(f.Name, f.Name)).ToList()

        ' ---- asked for by a list and never in the game's ----
        For Each n In activas.Concat(forzados)
            Dim f = data.Find(n)
            If f Is Nothing OrElse activos.Contains(f) OrElse noCarga.ContainsKey(f.Name) Then Continue For
            Dim propio = TextOfTheFile(f, rules)
            Dim falta = f.MasterNames.FirstOrDefault(Function(m) data.Listed(m) Is Nothing)
            If propio <> "" Then
                noCarga(f.Name) = propio
            ElseIf falta IsNot Nothing Then
                noCarga(f.Name) = "Not loaded by the game: missing master " & falta
            End If
        Next
        For Each l In lineas
            Dim motivo = "", f = FileOfABadLine(l, data, motivo)
            If f IsNot Nothing AndAlso Not activos.Contains(f) AndAlso Not noCarga.ContainsKey(f.Name) Then noCarga(f.Name) = "Not loaded by the game: its Plugins.txt line " & motivo
        Next
        r.NotLoaded = noCarga
        r.ActivatedBy = porOtro
        r.ListedBeforeMaster = BeforeTheirMasters(lista.Where(Function(f) activos.Contains(f)).ToList())
        Return r
    End Function

    ''' <summary>The six steps of the order (0x1401BFDCA..C01A0 / 0x1402E928F..970F), each file once: the official and .ccc files, the masters the
    ''' list names, the masters nobody named, the other files the list names, the rest.</summary>
    Private Shared Function Arrange(lista As List(Of PluginFile), nombrados As IEnumerable(Of PluginFile), forzados As IEnumerable(Of PluginFile)) As List(Of PluginFile)
        Return forzados.Where(Function(f) f IsNot Nothing).
            Concat(nombrados.Where(Function(f) f.IsMaster)).
            Concat(lista.Where(Function(f) f.IsMaster)).
            Concat(nombrados.Where(Function(f) Not f.IsMaster)).
            Concat(lista).Distinct().ToList()
    End Function

    ''' <summary>THE CORRECTION (0x1401BE500 / 0x1402E78A0): along the list, each file of the master group takes its masters that are further on,
    ''' one by one in the header's order, to its own place, and the same place is looked at again - two masters behind end in reverse order. A file
    ''' outside the group is not looked at. Never call it with a circle of masters (<see cref="FindCycle"/>): the game does not end there.
    ''' <para>Used for the whole Data (<see cref="Resolve"/>), a selection (<see cref="Order"/>) and the parsed plugins of a load
    ''' (PluginManager.OrderByMasters).</para></summary>
    Friend Shared Function CorrectMasters(Of T As Class)(lista As IReadOnlyList(Of T), nombreDe As Func(Of T, String), inGroup As Func(Of T, Boolean),
                                                         mastersOf As Func(Of T, IEnumerable(Of String)), rules As GameRules) As List(Of T)
        Dim l As New List(Of T)(lista)
        Dim presentes As New HashSet(Of String)(l.Select(nombreDe), StringComparer.OrdinalIgnoreCase)
        Dim i = 0
        While i < l.Count
            Dim f = l(i), movio = False
            If inGroup(f) Then
                For Each m In mastersOf(f)
                    If Not presentes.Contains(m) OrElse String.Equals(m, nombreDe(f), StringComparison.OrdinalIgnoreCase) Then Continue For
                    Dim k = l.FindIndex(i, Function(x) String.Equals(nombreDe(x), m, StringComparison.OrdinalIgnoreCase))
                    If k < 0 Then Continue For
                    Dim suyo = l(k)
                    l.RemoveAt(k)
                    l.Insert(i, suyo)
                    movio = True
                Next
            End If
            If Not movio Then i += 1
        End While
        Return l
    End Function

    ''' <summary>A circle in the masters of the master group, where the game's correction does not end; Nothing when there is none. A file that
    ''' lists itself is one in Fallout 4 (0x1402E7950), and is skipped by Skyrim (0x1401BE5AA).</summary>
    Friend Shared Function FindCycle(Of T As Class)(lista As IReadOnlyList(Of T), nombreDe As Func(Of T, String), inGroup As Func(Of T, Boolean),
                                                    mastersOf As Func(Of T, IEnumerable(Of String)), rules As GameRules) As MasterCycle
        Dim porNombre As New Dictionary(Of String, T)(StringComparer.OrdinalIgnoreCase)
        For Each f In lista : porNombre(nombreDe(f)) = f : Next
        Dim hechos As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each inicio In lista
            If hechos.Contains(nombreDe(inicio)) OrElse Not inGroup(inicio) Then Continue For
            ' depth first, with its own stack: a chain of masters can be as long as the load order
            Dim camino As New List(Of String)
            Dim enCamino As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
            Dim pila As New Stack(Of IEnumerator(Of String))
            Dim entrar = Sub(f As T)
                             enCamino(nombreDe(f)) = camino.Count
                             camino.Add(nombreDe(f))
                             pila.Push(mastersOf(f).GetEnumerator())
                         End Sub
            entrar(inicio)
            While pila.Count > 0
                If Not pila.Peek().MoveNext() Then
                    pila.Pop()
                    Dim ult = camino(camino.Count - 1)
                    camino.RemoveAt(camino.Count - 1)
                    enCamino.Remove(ult)
                    hechos.Add(ult)
                    Continue While
                End If
                Dim f As T = Nothing, desde As Integer
                If Not porNombre.TryGetValue(pila.Peek().Current, f) OrElse Not inGroup(f) OrElse hechos.Contains(nombreDe(f)) Then Continue While
                If Not enCamino.TryGetValue(nombreDe(f), desde) Then entrar(f) : Continue While
                If desde = camino.Count - 1 AndAlso rules.Skyrim Then Continue While
                Return New MasterCycle With {.First = camino(desde), .Second = camino(camino.Count - 1), .Names = camino.Skip(desde).ToList()}
            End While
        Next
        Return Nothing
    End Function

    ''' <summary>The first master, direct or not, that keeps <paramref name="f"/> from loading; Nothing when all are there. Masters of each other
    ''' outside the master group load (0x1401CC5F6..60C marks a master active before it looks at it).</summary>
    Private Shared Function NeedOf(f As PluginFile, data As DataPlugins, fallas As Dictionary(Of PluginFile, MasterProblem), vistos As HashSet(Of PluginFile)) As MasterProblem
        Dim ya As MasterProblem = Nothing
        If fallas.TryGetValue(f, ya) Then Return ya
        If Not vistos.Add(f) Then Return Nothing
        For Each m In f.MasterNames
            Dim x = data.Listed(m)
            Dim falla As MasterProblem
            If x Is Nothing Then
                falla = New MasterProblem With {.Plugin = f.Name, .Master = m}
            ElseIf x.HeaderVersion > data.Rules.HeaderLimit Then
                falla = New MasterProblem With {.Plugin = f.Name, .Master = x.Name, .AboveLimit = True}
            Else
                falla = NeedOf(x, data, fallas, vistos)
            End If
            If falla IsNot Nothing Then fallas(f) = falla : Return falla
        Next
        Return Nothing
    End Function

    Private Shared Sub ActivateMasters(f As PluginFile, data As DataPlugins, activos As HashSet(Of PluginFile), porOtro As Dictionary(Of String, String))
        For Each m In f.MasterNames
            Dim x = data.Listed(m)
            If Not activos.Add(x) Then Continue For
            porOtro(x.Name) = f.Name
            ActivateMasters(x, data, activos, porOtro)
        Next
    End Sub

    Private Shared Function BeforeTheirMasters(orden As List(Of PluginFile)) As List(Of BeforeMaster)
        Dim lugar As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
        For i = 0 To orden.Count - 1 : lugar(orden(i).Name) = i : Next
        Dim r As New List(Of BeforeMaster)
        For i = 0 To orden.Count - 1
            If orden(i).IsMaster Then Continue For
            Dim i0 = i, k As Integer
            Dim m = orden(i).MasterNames.FirstOrDefault(Function(x) lugar.TryGetValue(x, k) AndAlso k > i0)
            If m IsNot Nothing Then r.Add(New BeforeMaster With {.Plugin = orden(i).Name, .Master = m})
        Next
        Return r
    End Function

    ''' <summary>The file of Data an active line means and does not name, with what is wrong with the line; Nothing when the line is right, or when
    ''' it names no file even without its mark and its spaces, in ANSI or in UTF-8 (a mod that is gone).</summary>
    Private Shared Function FileOfABadLine(l As ListLine, data As DataPlugins, ByRef motivo As String) As PluginFile
        Dim marca = HasUtf8Mark(l.Raw)
        Dim raw = If(marca, l.Raw.Skip(3).ToArray(), l.Raw)
        For Each enc In New Encoding() {Ansi, New UTF8Encoding(False)}
            Dim texto = enc.GetString(raw)
            Dim limpio = texto.Trim()
            If Not limpio.StartsWith("*"c) Then Continue For
            Dim f = data.Find(limpio.Substring(1).Trim())
            If f Is Nothing Then Continue For
            If l.Active AndAlso data.Find(l.Name) Is f Then Return Nothing
            motivo = If(marca, "starts with a UTF-8 mark", If(Not texto.EndsWith(limpio, StringComparison.Ordinal), "has a trailing space",
                        If(texto.Length <> limpio.Length OrElse limpio.Substring(1).Trim().Length <> limpio.Length - 1, "has a leading space", "has a non-ANSI name")))
            Return f
        Next
        Return Nothing
    End Function

#End Region

#Region "The user's selection"

    ''' <summary>The rows of the first window: every plugin of Data, and which ones are ticked.</summary>
    Public NotInheritable Class SelectionRows
        Public Rows As List(Of String)
        Public Checked As HashSet(Of String)
        ''' <summary>False: nothing stored, or nothing of it is in Data any more; the ticked ones are the game's.</summary>
        Public FromSaved As Boolean

        ''' <summary>The ticked rows, in the order of the rows.</summary>
        Public Function Selection() As List(Of String)
            Return Rows.Where(Function(n) Checked.Contains(n)).ToList()
        End Function
    End Class

    ''' <summary>WHAT THE USER STORED OVER WHAT IS IN DATA - the one place that joins them, for the first window and the headless bake. The stored
    ''' names still in Data, ticked and in their stored order, go first; then the rest: the game's active plugins in its order and the inactive
    ''' ones by name. Nothing stored: the game's active plugins, ticked.</summary>
    Public Shared Function ApplySaved(game As Resolution, saved As IEnumerable(Of String)) As SelectionRows
        Dim resto = game.Active.Concat(game.Data.Files.Select(Function(f) f.Name).Except(game.Active, StringComparer.OrdinalIgnoreCase).
                                       OrderBy(Function(n) n, StringComparer.OrdinalIgnoreCase))
        Dim guardados = If(saved, Array.Empty(Of String)()).Where(Function(n) game.Data.Find(n) IsNot Nothing).
            Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        Return New SelectionRows With {
            .Rows = guardados.Concat(resto).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            .Checked = New HashSet(Of String)(If(guardados.Count > 0, guardados, game.Active), StringComparer.OrdinalIgnoreCase),
            .FromSaved = guardados.Count > 0}
    End Function

    ''' <summary>The order a selection loads in.</summary>
    Public NotInheritable Class SelectionOrder
        Public ReadOnly Loaded As IReadOnlyList(Of String)
        Public ReadOnly LoadedBeforeMaster As IReadOnlyList(Of BeforeMaster)
        Public ReadOnly Cycle As MasterCycle
        Private ReadOnly _game As Resolution
        Private ReadOnly _loaded As HashSet(Of String)
        Private ReadOnly _before As Dictionary(Of String, String)
        Private ReadOnly _beforeInGame As HashSet(Of String)

        Friend Sub New(game As Resolution, orden As List(Of PluginFile), names As Dictionary(Of PluginFile, String), cycle As MasterCycle)
            _game = game
            Me.Cycle = cycle
            Loaded = orden.Select(Function(f) names(f)).ToList()
            LoadedBeforeMaster = BeforeTheirMasters(orden)
            _loaded = New HashSet(Of String)(Loaded, StringComparer.OrdinalIgnoreCase)
            _before = LoadedBeforeMaster.ToDictionary(Function(x) x.Plugin, Function(x) x.Master, StringComparer.OrdinalIgnoreCase)
            _beforeInGame = New HashSet(Of String)(game.ListedBeforeMaster.Select(Function(x) x.Plugin), StringComparer.OrdinalIgnoreCase)
        End Sub

        ''' <summary>The words for a row: the game's when the plugin is loaded as the game does, the selection's own when it is not. A ticked plugin the
        ''' game does not load says why; it is loaded here all the same.</summary>
        Public Function NoteOf(name As String, ticked As Boolean) As String
            Dim delJuego = _game.NoteOf(name)
            If Not ticked Then Return If(_game.NotLoaded.ContainsKey(name), delJuego, "")
            Dim falta = _game.Data.Find(name)?.MasterNames.FirstOrDefault(Function(m) Not _loaded.Contains(m))
            If falta IsNot Nothing Then Return If(_game.NotLoaded.ContainsKey(name), delJuego, "Not loaded: missing master " & falta)
            Dim master As String = Nothing
            If _before.TryGetValue(name, master) Then
                Return If(_beforeInGame.Contains(name), delJuego, $"Loaded before its master {master}, so {master} wins where both change the same record")
            End If
            If _beforeInGame.Contains(name) Then Return ""
            Return If(delJuego <> "", delJuego, _game.ReasonOfTheFile(name))
        End Function
    End Class

    ''' <summary>THE SAME LAW WITH THE SELECTION IN THE PLACE OF PLUGINS.TXT: what the user did not tick is not added, and what he ticked is
    ''' loaded, whatever the game does with it. The game's own list is already in its order and comes back as it is.</summary>
    Public Shared Function Order(game As Resolution, selection As IEnumerable(Of String)) As SelectionOrder
        Dim data = game.Data
        Dim nombres As New Dictionary(Of PluginFile, String)                 ' as the caller writes them
        For Each n In selection
            Dim f = data.Find(n)
            If f IsNot Nothing Then nombres.TryAdd(f, n)
        Next
        Dim elegidos = nombres.Keys.ToList()
        Dim ciclo As MasterCycle
        If elegidos.Select(Function(f) f.Name).SequenceEqual(game.Active, StringComparer.OrdinalIgnoreCase) Then
            ' a circle of masters in the game's list may be of plugins it does not load: only the ones loaded here count
            ciclo = FindCycle(elegidos, Function(f) f.Name, Function(f) f.IsMaster, Function(f) f.MasterNames, data.Rules)
        Else
            Dim enSeleccion As New HashSet(Of PluginFile)(elegidos)
            Dim forzados = data.Rules.Officials.Concat(game.Ccc).Select(Function(n) data.Find(n)).Where(Function(f) f IsNot Nothing AndAlso enSeleccion.Contains(f))
            elegidos = Arrange(elegidos, elegidos, forzados)
            ciclo = FindCycle(elegidos, Function(f) f.Name, Function(f) f.IsMaster, Function(f) f.MasterNames, data.Rules)
            If ciclo Is Nothing Then elegidos = CorrectMasters(elegidos, Function(f) f.Name, Function(f) f.IsMaster, Function(f) f.MasterNames, data.Rules)
        End If
        Return New SelectionOrder(game, elegidos, nombres, ciclo)
    End Function

    ''' <summary>The plugins whose archives the game mounts, in the order they count: <paramref name="loaded"/> and, each behind the line before
    ''' it, the active lines of Plugins.txt whose plugin is not in Data. The game mounts at start the archives of every active line without
    ''' looking for its plugin (Fallout 4 0x140C3FC82..FCBC -> 0x1402EED40; Skyrim SE 0x14065DFB0..DFDF -> 0x1401C4CB0), while a name of the .ccc
    ''' needs its plugin (0x140C3FC04; 0x14065DF3B). C:\RE-Tooling\docs\s8\re\orden_sse\re_montaje_archivos.md.</summary>
    Friend Shared Function WithArchives(loaded As IReadOnlyList(Of String), lines As IEnumerable(Of ListLine), data As DataPlugins) As List(Of String)
        Dim r As New List(Of String)(loaded)
        Dim at = -1    ' where the last line found in the list is
        Dim pending As New List(Of String)
        For Each l In lines.Where(Function(x) x.Active)
            Dim i = r.FindIndex(Function(n) n.Equals(l.Name, StringComparison.OrdinalIgnoreCase))
            If i >= 0 Then
                If at < 0 Then r.InsertRange(i, pending) : i += pending.Count : pending.Clear()
                at = i
            ElseIf data.Find(l.Name) Is Nothing AndAlso HasPluginExtension(l.Name) Then
                If at < 0 Then
                    pending.Add(l.Name)
                Else
                    at += 1
                    r.Insert(at, l.Name)
                End If
            End If
        Next
        r.AddRange(pending)
        Return r
    End Function

    ''' <summary>A plugin the caller asks for by name (a command line, a test) added behind <paramref name="loadList"/> with its direct masters
    ''' before it, when the list does not have it: it loads last, so its records win. False when it is not in Data.</summary>
    Public Shared Function EnsureInLoadList(loadList As List(Of String), pluginName As String, dataPath As String, log As Action(Of String)) As Boolean
        If loadList.Contains(pluginName, StringComparer.OrdinalIgnoreCase) Then Return True
        Dim full = Path.Combine(dataPath, pluginName)
        If Not File.Exists(full) Then log($"[warn] plugin '{pluginName}' does not exist in {dataPath}; skipped.") : Return False
        Dim lector As New PluginReader()
        lector.LoadHeaderOnly(full)
        For Each m In lector.Masters
            If Not loadList.Contains(m, StringComparer.OrdinalIgnoreCase) Then loadList.Add(m)
        Next
        loadList.Add(pluginName)
        log($"[load] + inactive plugin '{pluginName}' (masters: {String.Join(", ", lector.Masters)})")
        Return True
    End Function

#End Region

End Class

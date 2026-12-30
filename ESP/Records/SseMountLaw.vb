Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Linq
Imports System.Runtime.CompilerServices

' =====================================================================================================================================
' SseMountLaw - which races of Skyrim SE can be mounted, by race and in three values (S8 5.7): the partner of the IDLE of mounting is what is mounted, and
' the engine asks it to be mountable (0x1406D3720):
'  - 0x1406AB8E0: it has the keyword of the default object 155, «Keyword - Horse» (label HRSK, table 0x14207BF40);
'  - else, the perk entry point 91, «Allow Mount Actor» (0x1406D37E4..380D), whose conditions of tab 1 look at what is mounted.
' «It has the keyword» of an actor (slot 72 of Actor, 0x140671BF0) reads its race, its NPC and the aliases its reference fills (0x1402E6620,
' 0x140172C50). There is no reference here, so each source says for which races it can be: a race's KWDA, always; the KWDA of an NPC, can be (it
' depends on which NPC); an alias, the races of what can fill it - a forced reference (ALFR), a unique actor (ALUA), a created one (ALCO), a reference
' type (ALRT: the ACHR with it in XLRT) or, without any, what the scripts of the quest give it (ForceRefTo of a property bound to that alias in the
' VMAD), followed through the compiled scripts to the target of a magic effect and the conditions of the spells that use it. What is not resolved
' that way can be, for every race.
' =====================================================================================================================================
Public NotInheritable Class SseMountLaw

    Private Shared ReadOnly _porOrdenDeCarga As New ConditionalWeakTable(Of PluginManager, SseMountLaw)()

    ''' <summary>The law of the load order of <paramref name="pm"/>, one per load order.</summary>
    Friend Shared Function De(pm As PluginManager) As SseMountLaw
        Return _porOrdenDeCarga.GetValue(pm, Function(p As PluginManager) New SseMountLaw(p))
    End Function

    ''' <summary>Takes from the quests what the law reads of them, before the app lets them go (NpcSessionCatalogs).</summary>
    Public Shared Sub LeerLosQuests(pm As PluginManager)
        If pm IsNot Nothing Then De(pm)
    End Sub

    ''' <summary>An alias of a quest with keywords, and what fills it (0 = not that way).</summary>
    Private NotInheritable Class AliasConPalabras
        Public Quest As UInteger
        Public Id As UInteger
        Public Nombre As String = ""
        Public ReadOnly Palabras As New HashSet(Of UInteger)
        Public Forzada As UInteger
        Public Unico As UInteger
        Public Creado As UInteger
        Public TipoDeReferencia As UInteger
        ''' <summary>The scripts of the quest with a property bound to this alias.</summary>
        Public ReadOnly Guiones As New List(Of (Guion As String, Propiedad As String))
    End Class

    ''' <summary>What the law reads of an NPC_: race, template, template flags (ACBS) and keywords.</summary>
    Private NotInheritable Class DatosDelNpc
        Public Raza As UInteger
        Public Plantilla As UInteger
        Public Banderas As UShort
        Public ReadOnly Palabras As New HashSet(Of UInteger)
    End Class

    Private Const UsaLosRasgos As UShort = &H1US
    Private Const UsaLasPalabras As UShort = &H1000US      ' bit 12, 0x1403C22F7 -> 0x1401DCAF0; the template's replace its own, 0x1401D86B0
    Private Const FuncionHasKeyword As UShort = 560US

    Private ReadOnly _pm As PluginManager
    Private ReadOnly _alias As New List(Of AliasConPalabras)
    Private ReadOnly _candado As New Object()
    Private ReadOnly _fuentes As New Dictionary(Of UInteger, (Razas As Dictionary(Of UInteger, RaceBehaviorResolver.Tri), Cualquiera As Boolean))
    Private _razas As Dictionary(Of UInteger, HashSet(Of UInteger))
    Private _npcs As Dictionary(Of UInteger, DatosDelNpc)
    Private _listas As Dictionary(Of UInteger, List(Of UInteger))
    Private _cache As Dictionary(Of UInteger, RaceBehaviorResolver.Tri)

    Private Sub New(pm As PluginManager)
        _pm = pm
        For Each rec In Ganadores("QUST")
            LeerAliasDelQuest(rec)
        Next
    End Sub

    ''' <summary>The winning record of each form of a type.</summary>
    Private Function Ganadores(firma As String) As List(Of PluginRecord)
        Return _pm.GetRecordsOfType(firma).Select(Function(r) r.Header.FormID).Distinct().Select(Function(f) _pm.GetRecord(f)).Where(Function(r) r IsNot Nothing).ToList()
    End Function

    Private Function EnElOrdenDeCarga(rec As PluginRecord, local As UInteger) As UInteger
        Return _pm.ResolveReferencedFormID(rec.SourcePluginName, local)
    End Function

    ''' <summary>The FormIDs of a subrecord (an array of them), as global ones.</summary>
    Private Iterator Function Formularios(rec As PluginRecord, sr As SubrecordData) As IEnumerable(Of UInteger)
        If sr.Data Is Nothing Then Return
        For i = 0 To sr.Data.Length - 4 Step 4
            Yield EnElOrdenDeCarga(rec, BitConverter.ToUInt32(sr.Data, i))
        Next
    End Function

    Private Function Formulario(rec As PluginRecord, firma As String) As UInteger
        Dim sr = rec.GetSubrecord(firma)
        Return If(sr.HasValue, Formularios(rec, sr.Value).FirstOrDefault(), 0UI)
    End Function

    Private Sub LeerAliasDelQuest(rec As PluginRecord)
        Dim al As AliasConPalabras = Nothing, suyos As New List(Of AliasConPalabras)
        For Each sr In rec.Subrecords
            Select Case sr.Signature
                Case "ALST", "ALLS" : al = New AliasConPalabras With {.Quest = rec.Header.FormID, .Id = sr.AsUInt32}
                Case "ALED"
                    If al IsNot Nothing AndAlso al.Palabras.Count > 0 Then suyos.Add(al)
                    al = Nothing
                Case "KWDA" : If al IsNot Nothing Then al.Palabras.UnionWith(Formularios(rec, sr))
                Case "ALID" : If al IsNot Nothing Then al.Nombre = sr.AsString
                Case "ALFR" : If al IsNot Nothing Then al.Forzada = Formularios(rec, sr).FirstOrDefault()
                Case "ALUA" : If al IsNot Nothing Then al.Unico = Formularios(rec, sr).FirstOrDefault()
                Case "ALCO" : If al IsNot Nothing Then al.Creado = Formularios(rec, sr).FirstOrDefault()
                Case "ALRT" : If al IsNot Nothing Then al.TipoDeReferencia = Formularios(rec, sr).FirstOrDefault()
            End Select
        Next
        If suyos.Count = 0 Then Return
        For Each g In VmadPropertyReader.ReadScripts(rec, _pm, Config_App.Game_Enum.Skyrim)
            For Each p In g.Properties
                If p.Value.Kind <> VmadPropertyReader.PropKind.Obj OrElse p.Value.Alias < 0 Then Continue For
                If p.Value.FormID <> 0UI AndAlso p.Value.FormID <> rec.Header.FormID Then Continue For
                For Each a In suyos
                    If a.Id = p.Value.Alias Then a.Guiones.Add((g.Name, p.Key))
                Next
            Next
        Next
        _alias.AddRange(suyos)
    End Sub

    ''' <summary>Can the race be mounted? Every race of the load order is worked out the first time.</summary>
    Friend Function Montable(raza As UInteger) As RaceBehaviorResolver.Tri
        SyncLock _candado
            If _cache Is Nothing Then _cache = CalcularTodas()
        End SyncLock
        Dim t As RaceBehaviorResolver.Tri
        Return If(_cache.TryGetValue(raza, t), t, RaceBehaviorResolver.Tri.No)
    End Function

    Private Function CalcularTodas() As Dictionary(Of UInteger, RaceBehaviorResolver.Tri)
        Dim sw = Stopwatch.StartNew()
        _razas = Ganadores("RACE").ToDictionary(Function(r) r.Header.FormID, Function(r) New HashSet(Of UInteger)(r.GetSubrecords("KWDA").SelectMany(Function(sr) Formularios(r, sr))))
        _npcs = Ganadores("NPC_").ToDictionary(Function(r) r.Header.FormID, AddressOf LeerNpc)
        _listas = Ganadores("LVLN").ToDictionary(Function(r) r.Header.FormID,
                      Function(r) r.GetSubrecords("LVLO").Where(Function(sr) sr.Data IsNot Nothing AndAlso sr.Data.Length >= 8).Select(Function(sr) EnElOrdenDeCarga(r, BitConverter.ToUInt32(sr.Data, 4))).ToList())
        Dim caballo = AjustesDelJuego.ObjetoPorEtiqueta(_pm, "HRSK")
        Dim perks = Ganadores("PERK").SelectMany(AddressOf CondicionesDeMontar).ToList()
        Dim todas As New Dictionary(Of UInteger, RaceBehaviorResolver.Tri)
        For Each raza In _razas.Keys
            Dim objetivo = raza
            Dim respuestas = perks.Select(Function(cs) RaceBehaviorResolver.EvaluarCondiciones(cs, Function(c) If(c.Solapa = 1 AndAlso c.RunOn = 0UI, ValorPorRaza(c, objetivo), Nothing))).ToList()
            respuestas.Add(If(caballo = 0UI, RaceBehaviorResolver.Tri.No, TieneLaPalabra(caballo, raza)))
            todas(raza) = If(respuestas.Contains(RaceBehaviorResolver.Tri.Si), RaceBehaviorResolver.Tri.Si,
                             If(respuestas.All(Function(t) t = RaceBehaviorResolver.Tri.No), RaceBehaviorResolver.Tri.No, RaceBehaviorResolver.Tri.PuedePasar))
        Next
        _npcs = Nothing : _listas = Nothing
        Dim si = todas.Values.Where(Function(t) t <> RaceBehaviorResolver.Tri.No).Count(), ms = sw.ElapsedMilliseconds
        Logger.LogLazy(Function() $"[SSE-MOUNT] {todas.Count} races, {si} can be mounted, {_alias.Count} aliases with keywords, {ms} ms")
        Return todas
    End Function

    Private Function LeerNpc(rec As PluginRecord) As DatosDelNpc
        Dim d As New DatosDelNpc With {.Raza = Formulario(rec, "RNAM"), .Plantilla = Formulario(rec, "TPLT")}
        Dim acbs = rec.GetSubrecord("ACBS")
        If acbs.HasValue AndAlso acbs.Value.Data IsNot Nothing AndAlso acbs.Value.Data.Length >= 20 Then d.Banderas = BitConverter.ToUInt16(acbs.Value.Data, 18)
        For Each sr In rec.GetSubrecords("KWDA") : d.Palabras.UnionWith(Formularios(rec, sr)) : Next
        Return d
    End Function

    ''' <summary>The conditions of each entry of the perk with the point 91 (PRKE type 2, DATA: point, function, tabs), each with its tab (PRKC).</summary>
    Private Iterator Function CondicionesDeMontar(rec As PluginRecord) As IEnumerable(Of List(Of CondicionDelIdle))
        Dim suyas As List(Of CondicionDelIdle) = Nothing, solapa As Byte = 0, deEntrada = False
        For Each sr In rec.Subrecords
            Select Case sr.Signature
                Case "PRKE" : deEntrada = sr.Data IsNot Nothing AndAlso sr.Data.Length > 0 AndAlso sr.Data(0) = 2 : solapa = 0
                Case "DATA" : If deEntrada AndAlso sr.Data IsNot Nothing AndAlso sr.Data.Length = 3 AndAlso sr.Data(0) = 91 Then suyas = New List(Of CondicionDelIdle)
                Case "PRKC" : If sr.Data IsNot Nothing AndAlso sr.Data.Length > 0 Then solapa = sr.Data(0)
                Case "CTDA"
                    If suyas IsNot Nothing Then
                        Dim c = CondicionDelIdle.Leer(sr.Data, rec, _pm, AddressOf RazaUnica)
                        If c IsNot Nothing Then c.Solapa = solapa : suyas.Add(c)
                    End If
                Case "PRKF"
                    If suyas IsNot Nothing Then Yield suyas
                    suyas = Nothing : deEntrada = False
            End Select
        Next
    End Function

    ''' <summary>What fixes the race of the actor asked about: GetIsRace, GetIsID of an NPC of another race, and HasKeyword by its sources.</summary>
    Private Function ValorPorRaza(c As CondicionDelIdle, raza As UInteger) As Single?
        If c.Funcion <> FuncionHasKeyword Then Return RaceBehaviorResolver.ValorPorLaRaza(c, raza)
        Select Case TieneLaPalabra(c.Keyword, raza)
            Case RaceBehaviorResolver.Tri.Si : Return 1.0F
            Case RaceBehaviorResolver.Tri.No : Return 0.0F
            Case Else : Return Nothing
        End Select
    End Function

    Private Function TieneLaPalabra(palabra As UInteger, raza As UInteger) As RaceBehaviorResolver.Tri
        Dim f = FuentesDe(palabra)
        Dim t As RaceBehaviorResolver.Tri
        If f.Razas.TryGetValue(raza, t) Then Return t
        Return If(f.Cualquiera, RaceBehaviorResolver.Tri.PuedePasar, RaceBehaviorResolver.Tri.No)
    End Function

    ''' <summary>The races that carry the keyword (Si: the race itself; PuedePasar: some NPC or alias) and whether some source is not resolved (then, any race).
    ''' A keyword asked about while it is being worked out adds nothing.</summary>
    Private Function FuentesDe(palabra As UInteger) As (Razas As Dictionary(Of UInteger, RaceBehaviorResolver.Tri), Cualquiera As Boolean)
        Dim ya As (Razas As Dictionary(Of UInteger, RaceBehaviorResolver.Tri), Cualquiera As Boolean) = Nothing
        If _fuentes.TryGetValue(palabra, ya) Then Return ya
        Dim r As New Dictionary(Of UInteger, RaceBehaviorResolver.Tri), cualquiera = False
        _fuentes(palabra) = (New Dictionary(Of UInteger, RaceBehaviorResolver.Tri), False)
        For Each kv In _razas
            If kv.Value.Contains(palabra) Then r(kv.Key) = RaceBehaviorResolver.Tri.Si
        Next
        For Each npc In _npcs.Keys
            For Each par In ParesDelNpc(npc, New HashSet(Of UInteger))
                If Not par.Palabras.Contains(palabra) Then Continue For
                If par.Raza = 0UI Then cualquiera = True Else r.TryAdd(par.Raza, RaceBehaviorResolver.Tri.PuedePasar)
            Next
        Next
        For Each al In _alias.Where(Function(a) a.Palabras.Contains(palabra))
            Dim suyas = RazasDelAlias(al)
            For Each x In suyas.Razas : r.TryAdd(x, RaceBehaviorResolver.Tri.PuedePasar) : Next
            cualquiera = cualquiera OrElse suyas.Cualquiera
        Next
        _fuentes(palabra) = (r, cualquiera)
        Return (r, cualquiera)
    End Function

    ''' <summary>The (race, keywords) an NPC_ can have: the engine copies from ONE NPC_ (0x1403C1EC3..1ED0), the entry chosen when the actor is made, so race
    ''' («Use Traits») and keywords («Use Keywords») come from the same entry of a leveled template. Race 0 = not resolved.</summary>
    Private Function ParesDelNpc(npc As UInteger, vistos As HashSet(Of UInteger)) As List(Of (Raza As UInteger, Palabras As HashSet(Of UInteger)))
        Dim r As New List(Of (Raza As UInteger, Palabras As HashSet(Of UInteger)))
        If vistos.Contains(npc) Then Return r
        Dim camino As New HashSet(Of UInteger)(vistos) From {npc}
        Dim entradas As List(Of UInteger) = Nothing, d As DatosDelNpc = Nothing
        If _listas.TryGetValue(npc, entradas) Then
            For Each x In entradas : r.AddRange(ParesDelNpc(x, camino)) : Next
        ElseIf Not _npcs.TryGetValue(npc, d) Then
            r.Add((0UI, New HashSet(Of UInteger)))
        ElseIf d.Plantilla = 0UI OrElse (d.Banderas And (UsaLosRasgos Or UsaLasPalabras)) = 0US Then
            r.Add((d.Raza, d.Palabras))
        Else
            For Each p In ParesDelNpc(d.Plantilla, camino)
                r.Add((If((d.Banderas And UsaLosRasgos) <> 0US, p.Raza, d.Raza), If((d.Banderas And UsaLasPalabras) <> 0US, p.Palabras, d.Palabras)))
            Next
        End If
        Return r
    End Function

    ''' <summary>The one race an NPC_ can have; 0 = more than one, or not resolved.</summary>
    Private Function RazaUnica(npc As UInteger) As UInteger
        Dim razas = ParesDelNpc(npc, New HashSet(Of UInteger)).Select(Function(p) p.Raza).Distinct().ToList()
        Return If(razas.Count = 1, razas(0), 0UI)
    End Function

    Private Function RazasDelAlias(al As AliasConPalabras) As (Razas As HashSet(Of UInteger), Cualquiera As Boolean)
        Dim r As New HashSet(Of UInteger), cualquiera = False
        Dim poner = Sub(npc As UInteger)
                        Dim raza = If(npc = 0UI, 0UI, RazaUnica(npc))
                        If raza = 0UI Then cualquiera = True Else r.Add(raza)
                    End Sub
        If al.Forzada <> 0UI Then
            Dim ref = _pm.GetRecord(al.Forzada)
            poner(If(ref Is Nothing, 0UI, Formulario(ref, "NAME")))
        ElseIf al.Unico <> 0UI Then
            poner(al.Unico)
        ElseIf al.Creado <> 0UI Then
            poner(al.Creado)
        ElseIf al.TipoDeReferencia <> 0UI Then
            For Each ref In Ganadores("ACHR")
                Dim esta = ref
                If ref.GetSubrecords("XLRT").Any(Function(sr) Formularios(esta, sr).Contains(al.TipoDeReferencia)) Then poner(Formulario(ref, "NAME"))
            Next
        Else
            ' no way of filling it in the record: the ForceRefTo of the scripts bound to it
            Dim hallado = False
            For Each g In al.Guiones
                Dim objetos = PapyrusPexParser.ReadScript(FilesDictionary_class.GetBytes($"scripts\{g.Guion}.pex")).Objects
                If objetos Is Nothing Then cualquiera = True : Continue For
                For Each o In objetos
                    Dim variable = o.Properties.FirstOrDefault(Function(p) String.Equals(p.Name, g.Propiedad, StringComparison.OrdinalIgnoreCase)).AutoVar
                    If variable Is Nothing Then Continue For
                    For Each f In o.Functions
                        For k = 0 To f.Code.Count - 1
                            Dim ins = f.Code(k)
                            If ins.Op <> PapyrusPexParser.OP_CALLMETHOD OrElse Not Es(ins.Ops(0), "ForceRefTo") OrElse Not Es(ins.Ops(1), variable) Then Continue For
                            hallado = True
                            Dim param = ParametroDe(f, k, ins.Args(0))
                            If param < 0 Then cualquiera = True : Continue For
                            Dim suyas = RazasDeLosQueLlaman(g.Guion, f.Name, param)
                            r.UnionWith(suyas.Razas)
                            cualquiera = cualquiera OrElse suyas.Cualquiera
                        Next
                    Next
                Next
            Next
            If Not hallado Then cualquiera = True
        End If
        Dim nr = r.Count, nq = cualquiera
        Logger.LogLazy(Function() $"[SSE-MOUNT] alias '{al.Nombre}' of quest {al.Quest:X8}: {nr} races{If(nq, ", or any (not resolved)", "")}")
        Return (r, cualquiera)
    End Function

    Private Shared Function Es(o As PapyrusPexParser.Operand, nombre As String) As Boolean
        Return o.IsString AndAlso String.Equals(o.Str, nombre, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>The parameter of <paramref name="f"/> a value comes from, back from instruction <paramref name="k"/> through its cast and assign; -1 = none.</summary>
    Private Shared Function ParametroDe(f As PapyrusPexParser.PexFunction, k As Integer, valor As PapyrusPexParser.Operand) As Integer
        Dim v = valor
        For i = k - 1 To -1 Step -1
            If Not v.IsIdentifier Then Return -1
            Dim nombre = v.Str
            Dim p = f.Params.FindIndex(Function(x) String.Equals(x.Name, nombre, StringComparison.OrdinalIgnoreCase))
            If p >= 0 OrElse i < 0 Then Return p
            Dim ins = f.Code(i)
            If (ins.Op = PapyrusPexParser.OP_ASSIGN OrElse ins.Op = PapyrusPexParser.OP_CAST) AndAlso Es(ins.Ops(0), nombre) Then v = ins.Ops(1)
        Next
        Return -1
    End Function

    ''' <summary>What every script of the load order passes to <paramref name="guion"/>.<paramref name="metodo"/> in that parameter: the races of the targets
    ''' when it is the target of OnEffectStart of a magic effect.</summary>
    Private Function RazasDeLosQueLlaman(guion As String, metodo As String, param As Integer) As (Razas As HashSet(Of UInteger), Cualquiera As Boolean)
        Dim r As New HashSet(Of UInteger), cualquiera = False
        ' the string table is plain text: a script that does not name the method does not call it, and is not walked
        Dim candidatos = FilesDictionary_class.Dictionary.Keys.Where(Function(k) k.EndsWith(".pex", StringComparison.OrdinalIgnoreCase)).ToArray().AsParallel().
            Select(Function(k)
                       Dim b = FilesDictionary_class.GetBytes(k)
                       If b Is Nothing OrElse Text.Encoding.Latin1.GetString(b).IndexOf(metodo, StringComparison.OrdinalIgnoreCase) < 0 Then Return Nothing
                       Return PapyrusPexParser.ReadScript(b).Objects
                   End Function).Where(Function(x) x IsNot Nothing).ToList()
        For Each o In candidatos.SelectMany(Function(x) x)
            Dim suyas = o.Properties.Where(Function(p) p.AutoVar IsNot Nothing).Select(Function(p) (Name:=p.AutoVar, Type:=p.Type)).ToList()
            For Each f In o.Functions
                Dim deEsteGuion = suyas.Concat(f.Params).Concat(f.Locals).Where(Function(x) String.Equals(x.Type, guion, StringComparison.OrdinalIgnoreCase)).
                                        Select(Function(x) x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase)
                If String.Equals(o.Name, guion, StringComparison.OrdinalIgnoreCase) Then deEsteGuion.Add("self")
                For k = 0 To f.Code.Count - 1
                    Dim ins = f.Code(k)
                    If ins.Op <> PapyrusPexParser.OP_CALLMETHOD OrElse Not Es(ins.Ops(0), metodo) OrElse Not ins.Ops(1).IsString OrElse Not deEsteGuion.Contains(ins.Ops(1).Str) Then Continue For
                    Dim esElBlanco = param < ins.Args.Count AndAlso ParametroDe(f, k, ins.Args(param)) = 0 AndAlso String.Equals(f.Name, "OnEffectStart", StringComparison.OrdinalIgnoreCase) AndAlso
                                     String.Equals(o.Parent, "ActiveMagicEffect", StringComparison.OrdinalIgnoreCase)
                    If esElBlanco Then r.UnionWith(BlancosDelEfecto(o.Name)) Else cualquiera = True
                Next
            Next
        Next
        Return (r, cualquiera)
    End Function

    ''' <summary>The races that can be the target of the magic effects with that script: the conditions of the effect and of each entry of a spell that uses it
    ''' (EFID and the CTDA after it), on the target.</summary>
    Private Function BlancosDelEfecto(guion As String) As HashSet(Of UInteger)
        Dim r As New HashSet(Of UInteger)
        For Each ef In Ganadores("MGEF")
            If Not VmadPropertyReader.ReadScripts(ef, _pm, Config_App.Game_Enum.Skyrim).Any(Function(g) String.Equals(g.Name, guion, StringComparison.OrdinalIgnoreCase)) Then Continue For
            Dim delEfecto = Condiciones(ef, ef.GetSubrecords("CTDA"))
            For Each hechizo In {"SPEL", "SCRL", "ENCH", "ALCH", "INGR"}.SelectMany(AddressOf Ganadores)
                Dim suyas As List(Of CondicionDelIdle) = Nothing, usos As New List(Of List(Of CondicionDelIdle))
                For Each sr In hechizo.Subrecords
                    If sr.Signature = "EFID" Then
                        suyas = If(Formularios(hechizo, sr).FirstOrDefault() = ef.Header.FormID, New List(Of CondicionDelIdle), Nothing)
                        If suyas IsNot Nothing Then usos.Add(suyas)
                    ElseIf suyas IsNot Nothing AndAlso sr.Signature = "CTDA" Then
                        suyas.AddRange(Condiciones(hechizo, {sr}))
                    End If
                Next
                For Each uso In usos
                    Dim cs = uso.Concat(delEfecto).ToList()
                    For Each raza In _razas.Keys
                        Dim blanco = raza
                        If RaceBehaviorResolver.EvaluarCondiciones(cs, Function(c) If(c.RunOn = 0UI, ValorPorRaza(c, blanco), Nothing)) <> RaceBehaviorResolver.Tri.No Then r.Add(raza)
                    Next
                Next
            Next
        Next
        Return r
    End Function

    Private Function Condiciones(rec As PluginRecord, subs As IEnumerable(Of SubrecordData)) As List(Of CondicionDelIdle)
        Return subs.Select(Function(sr) CondicionDelIdle.Leer(sr.Data, rec, _pm, AddressOf RazaUnica)).Where(Function(c) c IsNot Nothing).ToList()
    End Function
End Class

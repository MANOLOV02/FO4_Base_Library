Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports System.Linq
Imports FO4_Base_Library.Canon.CanonInterpretacion

' =============================================================================
' Resuelve el behavior de una raza para un actor: el proyecto (por el sexo de animación), el esqueleto 3D (por el sexo crudo), los
' subgrafos que el motor le deja cargar y los IDLE que puede reproducir. La lista de clips la arma BehaviorClipEnumerator.
'
' pre-S7 paso 5 (5.3, adenda poses por raza §1; plan_implementacion §5.3), Fallout 4:
'  - Cubetas compartidas y registro (cargador de RACE 0x1406870D0): CubetasDeSubgrafos.
'  - Elección de subgrafos (0x140E16F40 -> 0x140234C30 -> 0x140236CA0), sólo tercera persona (0x140D33170 con perspectiva 0):
'    CubetasDeSubgrafos.Alcanzables, con las keywords del actor de 0x140C592C0 (raza, Female por el sexo de animación, NPC).
'  - IDLE (escritor 0x1406498D0; caminos A 0x14064BFF0 y B 0x140CFB0D0; condiciones 0x140768E20): IdlesDeLaRaza.
' Skyrim SE no declara subgrafos en RACE y sus IDLE no traen archivo (adenda §1.6): la lista es el grafo del proyecto.
' =============================================================================

Public NotInheritable Class RaceBehaviorResolver
    Private Sub New()
    End Sub

    ' Bit 0 de los flags de template = "Use Traits" (incluye Race). Ver MainForm TraitsState.
    Private Const TemplateFlagUseTraits As UShort = &H1US

    ' ── KYWD.TNAM Type — discriminador AUTORITATIVO de las keywords.
    '    'None'(0) = keyword de IDENTIDAD (ej 'Anims<X>Race', 'ActorType<X>'); 'Anim Injured'(17)/'Anim Archetype'(7)/
    '    'Anim Flavor'(13)/'Anim Gender'(14)/'Anim Face'(15) = EJES DE ESTADO runtime. NO se filtra por string.
    Public Const KwTypeNone As UInteger = 0UI
    Public Const KwTypeAnimArchetype As UInteger = 7UI
    Public Const KwTypeAnimFlavor As UInteger = 13UI
    Public Const KwTypeAnimGender As UInteger = 14UI
    Private Shared ReadOnly KeywordTypeNames As String() = {
        "None", "Component Tech Level", "Attach Point", "Component Property", "Instantiation Filter",
        "Mod Association", "Sound", "Anim Archetype", "Function Call", "Recipe Filter", "Attraction Type",
        "Dialogue Subtype", "Quest Target", "Anim Flavor", "Anim Gender", "Anim Face", "Quest Group",
        "Anim Injured", "Dispel Effect"}

    ' ESTOS CAMPOS SE ESCRIBEN DESDE DOS HILOS. `MainForm` precalienta la lista de todos los NPC en un `Task.Run` y resuelve LA MISMA
    ' ley en el hilo de UI cuando el usuario selecciona uno. Un `Dictionary` de .NET escrito concurrentemente deja la cadena de buckets
    ' rota (`TryGetValue` se cuelga o pierde entradas): se arman bajo `_mapsLock` y se publican con `_kwMapsPm` ÚLTIMO y volátil.
    Private Shared _kwType As Dictionary(Of UInteger, UInteger)        ' KYWD FormID → TNAM Type
    Private Shared _kwEdid As Dictionary(Of UInteger, String)          ' KYWD FormID → EDID (fichas $(Archetype) / $(Flavor) del GNAM)
    Private Shared _tablaPorTipo As Dictionary(Of UInteger, List(Of UInteger))   ' la tabla global de keywords por tipo (0x1431F0C50 + tipo·0x18)
    Private Shared _raceIdentityKw As HashSet(Of UInteger)             ' keywords None-typed declaradas en ALGUNA KWDA de RACE
    Private Shared _femaleKw As UInteger                               ' FemaleKeyword_DO (FO4); 0 si el orden de carga no lo declara
    Private Shared _cubetas As CubetasDeSubgrafos                       ' FO4; Nothing en Skyrim SE
    ' ⛔ Guarda las VISTAS, no una copia de sus campos: cada vista sostiene el árbol del record del que salió.
    Private Shared _idles As Dictionary(Of UInteger, IdleDelMotor)     ' TODOS los IDLE de FO4 con GNAM o hijos, leídos UNA vez
    Private Shared _rbCache As Concurrent.ConcurrentDictionary(Of UInteger, ResolvedRaceBehavior)      ' datos de la raza, sin sexo
    Private Shared _leyCache As Concurrent.ConcurrentDictionary(Of String, LeyDeLaRaza)               ' por (raza, sexos, keywords)
    Private Shared _kwMapsPm As PluginManager                          ' pm con el que se construyeron (rebuild si cambia)
    Private Shared ReadOnly _mapsLock As New Object()

    ''' <summary>Construye (una vez por pm) los mapas de keywords, las cubetas de subgrafos del motor y la tabla de IDLE. Idempotente;
    ''' rebuild si cambia el pm.</summary>
    Public Shared Sub EnsureKeywordMaps(pm As PluginManager)
        If pm Is Nothing Then Return
        If Threading.Volatile.Read(_kwMapsPm) Is pm AndAlso _kwType IsNot Nothing Then Return
        SyncLock _mapsLock
            If Threading.Volatile.Read(_kwMapsPm) Is pm AndAlso _kwType IsNot Nothing Then Return
            Dim kt As New Dictionary(Of UInteger, UInteger)
            Dim ke As New Dictionary(Of UInteger, String)
            For Each rec In pm.GetRecordsOfType("KYWD")
                Dim t As UInteger = 0
                For Each sr In rec.Subrecords
                    If sr.Signature = "TNAM" AndAlso sr.Data IsNot Nothing AndAlso sr.Data.Length >= 4 Then t = BitConverter.ToUInt32(sr.Data, 0) : Exit For
                Next
                kt(rec.Header.FormID) = t
                ke(rec.Header.FormID) = If(rec.EditorID, "")
            Next
            ' La tabla global por tipo (0x1431F0C50 + tipo·0x18): la carga del KYWD agrega al final la keyword de TNAM 1..18 si no estaba
            ' (0x14061E770..843), en el orden de carga de los registros (archivo por archivo, registro por registro; re\paso5\afd\re_afd_actor.md).
            Dim tabla As New Dictionary(Of UInteger, List(Of UInteger))
            Dim vistosKw As New HashSet(Of UInteger)
            For Each lector In pm.Plugins
                For Each rec In lector.Records.Values
                    If rec.Header.Signature <> "KYWD" OrElse Not vistosKw.Add(rec.Header.FormID) Then Continue For
                    Dim tk As UInteger
                    If Not kt.TryGetValue(rec.Header.FormID, tk) OrElse tk < 1UI OrElse tk > 18UI Then Continue For
                    Dim l As List(Of UInteger) = Nothing
                    If Not tabla.TryGetValue(tk, l) Then l = New List(Of UInteger) : tabla(tk) = l
                    l.Add(rec.Header.FormID)
                Next
            Next
            Dim ident As New HashSet(Of UInteger)
            For Each rec In pm.GetRecordsOfType("RACE")
                Dim race As Canon.IRace = Nothing
                Try : race = Canon.CanonRecords.Race(rec, pm) : Catch : Continue For : End Try
                If race Is Nothing Then Continue For
                For Each k In race.Keywords
                    Dim tt As UInteger = 0
                    If kt.TryGetValue(k.Keyword, tt) AndAlso tt = KwTypeNone Then ident.Add(k.Keyword)   ' None-typed ∧ declarada por una raza = identidad
                Next
            Next
            Dim fem As UInteger = 0UI
            Dim cub As CubetasDeSubgrafos = Nothing
            Dim idles As New Dictionary(Of UInteger, IdleDelMotor)
            If Config_App.Current.Game = Config_App.Game_Enum.Fallout4 Then
                fem = ObjetoPorDefecto(pm, "FemaleKeyword_DO")
                cub = CubetasDeSubgrafos.Armar(pm, kt)
                For Each rec In pm.GetRecordsOfType("IDLE")
                    Dim idle As Canon.IdleFO4 = Nothing
                    Try : idle = TryCast(Canon.CanonRecords.Idle(rec, pm), Canon.IdleFO4) : Catch : Continue For : End Try
                    If idle IsNot Nothing Then idles(rec.Header.FormID) = New IdleDelMotor(idle, pm)
                Next
            End If
            Threading.Volatile.Write(_kwType, kt)
            Threading.Volatile.Write(_kwEdid, ke)
            Threading.Volatile.Write(_tablaPorTipo, tabla)
            Threading.Volatile.Write(_raceIdentityKw, ident)
            _femaleKw = fem
            Threading.Volatile.Write(_cubetas, cub)
            Threading.Volatile.Write(_idles, idles)
            Threading.Volatile.Write(_rbCache, New Concurrent.ConcurrentDictionary(Of UInteger, ResolvedRaceBehavior)())
            Threading.Volatile.Write(_leyCache, New Concurrent.ConcurrentDictionary(Of String, LeyDeLaRaza)(StringComparer.Ordinal))
            ' ÚLTIMO Y CON BARRERA: es lo que hace visibles a los de arriba.
            Threading.Volatile.Write(_kwMapsPm, pm)
        End SyncLock
    End Sub

    ''' <summary>Un objeto por defecto de Fallout 4 (DFOB): el registro con ese EDID que gana en el orden de carga y su DATA\Object. Lo lee
    ''' el motor por su BGSDefaultObject (FemaleKeyword_DO: objeto 0x1431F11E8, lector 0x14064E460; adenda §1.2).</summary>
    Private Shared Function ObjetoPorDefecto(pm As PluginManager, edid As String) As UInteger
        For Each rec In pm.GetRecordsOfType("DFOB")
            If Not String.Equals(rec.EditorID, edid, StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim d = Canon.CanonRecords.Dfob(rec, pm)
            If d IsNot Nothing Then Return d.[Object]
        Next
        Return 0UI
    End Function

    ''' <summary>Tipo (TNAM) de una keyword; 0 ('None') si no se conoce. Requiere EnsureKeywordMaps previo.</summary>
    Public Shared Function KeywordType(fid As UInteger) As UInteger
        Dim t As UInteger = 0
        Dim mapa = Threading.Volatile.Read(_kwType)
        If mapa IsNot Nothing Then mapa.TryGetValue(fid, t)
        Return t
    End Function

    ''' <summary>Nombre del tipo TNAM (ej "Anim Injured"); "None" si desconocido.</summary>
    Public Shared Function KeywordTypeName(fid As UInteger) As String
        Dim t = KeywordType(fid)
        Return If(t < CUInt(KeywordTypeNames.Length), KeywordTypeNames(CInt(t)), $"Type{t}")
    End Function

    ''' <summary>¿Es keyword de IDENTIDAD de raza? = None-typed ∧ declarada en la KWDA de alguna RACE.</summary>
    Public Shared Function IsRaceIdentityKeyword(fid As UInteger) As Boolean
        Dim ident = Threading.Volatile.Read(_raceIdentityKw)
        Return ident IsNot Nothing AndAlso ident.Contains(fid)
    End Function

    ''' <summary>Las cubetas del orden de carga de <paramref name="pm"/> (Fallout 4); Nothing en Skyrim SE. Las lee el gate pose-race-law.</summary>
    Public Shared Function Cubetas(pm As PluginManager) As CubetasDeSubgrafos
        EnsureKeywordMaps(pm)
        Return Threading.Volatile.Read(_cubetas)
    End Function

    ''' <summary>pre-S7 paso 5 (5.4, rev-20): LA ÚNICA ENTRADA de la ley del sexo, del proyecto, del rig y de la lista. Arma el behavior de la
    ''' raza <paramref name="raceFormID"/> para un actor de sexo crudo <paramref name="mujer"/> (ACBS bit 0) con el bit 19 <paramref name="bit19"/>
    ''' y las keywords de su NPC <paramref name="palabrasDelNpc"/>:
    ''' <list type="bullet">
    ''' <item><see cref="ResolvedRaceBehavior.SexoDeAnimacion"/>: Fallout 4 <c>0x140C5D950</c> = varón si la raza es «Ungendered» (DATA Flags 2
    ''' bit 9, <c>[raza+0x1D8]</c>, <c>0x140C5D96D..978</c>; la vista <c>DataFlags2Ungendered</c>), si no bit 0 Xor bit 19 (<c>0x140C59394..A5</c>);
    ''' Skyrim SE <c>0x1406B6600</c> = bit 0 Xor bit 19. Lo leen, en Fallout 4, el proyecto (<c>0x140E14680</c>), la keyword Female de la elección de
    ''' subgrafos (<c>0x140C592C0</c>), HasKeyword Female (<c>0x140652F40</c>) y el rig.</item>
    ''' <item><see cref="ResolvedRaceBehavior.SexoCrudo"/>: <c>0x1406448B0</c> = <c>[npc+0x70] And 1</c>. Lo leen el esqueleto 3D (el ANAM,
    ''' <c>0x140510340</c>), la clave de los IDLE (<c>0x1406530E0</c>) y GetIsSex (<c>0x14059DE20</c>; SSE <c>0x140333890</c>).</item>
    ''' <item>Las keywords del actor para la elección y las condiciones (Fallout 4 <c>0x140C592C0</c>): las de la raza, Female si el sexo de animación es
    ''' mujer y la raza no es «Ungendered», y las de su NPC (<c>0x1404FDDE0</c>).</item>
    ''' </list>
    ''' Desde los rasgos de una NPC la llama sólo NpcStateFactory.ParaLosRasgos; los consumidores por (raza, sexo) sin NPC la llaman con
    ''' <paramref name="bit19"/> = False y sin keywords de NPC.</summary>
    Public Shared Function Resolver(raceFormID As UInteger, mujer As Boolean, bit19 As Boolean, palabrasDelNpc As IEnumerable(Of UInteger),
                                    pm As PluginManager) As ResolvedRaceBehavior
        Dim datos = DatosDeLaRaza(raceFormID, pm)
        If datos Is Nothing Then Return Nothing
        Dim animacionMujer = mujer Xor bit19
        If Config_App.Current.Game = Config_App.Game_Enum.Fallout4 AndAlso datos.Ungendered Then animacionMujer = False
#If DEBUG Then
        ' ParityGate race-rig-law [rrl-tabla] mutante dirigido: el proyecto por el sexo crudo, sin «Ungendered» ni bit 19 (la app antes del paso 5).
        If Fo4GBufferConstants.GateMutantOn("rig-sexo-crudo") Then animacionMujer = mujer
#End If
        ' Las keywords de la NPC en el orden de su KWDA: el de la colección del actor, que lee la ficha del GNAM (0x140BB1B90).
        Dim kwNpc = If(palabrasDelNpc, Enumerable.Empty(Of UInteger)()).Where(Function(k) k <> 0UI).Distinct().ToList()
        Dim ley = LeyDe(datos, animacionMujer, mujer, kwNpc)
        Return datos.ConSexos(animacionMujer, mujer, kwNpc, ley)
    End Function

    ''' <summary>El bit 19 de ACBS\Configuration\Flags de <paramref name="npc"/>, con el nombre de cada esquema: Fallout 4 «Swap Gender
    ''' Anims» (<c>NpcFO4.ConfigurationFlagsSwapGenderAnims</c>), Skyrim SE «Opposite Gender Anims»
    ''' (<c>NpcSSE.ConfigurationFlagsOppositeGenderAnims</c>).</summary>
    Public Shared Function AnimacionesDelOtroSexo(npc As Canon.INpc) As Boolean
        Dim fo4 = TryCast(npc, Canon.NpcFO4)
        If fo4 IsNot Nothing Then Return fo4.ConfigurationFlagsSwapGenderAnims
        Dim sse = TryCast(npc, Canon.NpcSSE)
        If sse IsNot Nothing Then Return sse.ConfigurationFlagsOppositeGenderAnims
        Return False
    End Function

    ''' <summary>La NPC de rasgos de <paramref name="npc"/> en el orden de carga (Use Traits + TPLT, recursivo; si no, ella misma). Para el
    ''' precalentado de la barra de animaciones (MainForm.PreloadAnimRacesInBackground) y para la raza de la NPC que nombra un GetIsID.</summary>
    Public Shared Function NpcDeRasgos(npc As Canon.INpc, pm As PluginManager) As Canon.INpc
        Return NpcDeRasgos(npc, pm, New HashSet(Of UInteger)())
    End Function

    Private Shared Function NpcDeRasgos(npc As Canon.INpc, pm As PluginManager, visited As HashSet(Of UInteger)) As Canon.INpc
        If IsNothing(npc) Then Return Nothing
        Dim plantilla = npc.Plantilla()
        If (npc.ConfigurationTemplateFlags And TemplateFlagUseTraits) <> 0US AndAlso plantilla <> 0UI AndAlso visited.Add(plantilla) Then
            Dim tmplRec = pm.GetRecord(plantilla)
            If tmplRec IsNot Nothing AndAlso tmplRec.Header.Signature = "NPC_" Then
                Dim tmpl = Canon.CanonRecords.Npc(tmplRec, pm)
                If tmpl IsNot Nothing Then Return NpcDeRasgos(tmpl, pm, visited)
            End If
        End If
        Return npc
    End Function

    ''' <summary>RACE → los datos de behavior de la raza que no dependen del sexo ni de la NPC: proyectos y esqueletos por sexo, keywords,
    ''' «Ungendered». Cacheados por raza; <see cref="Resolver"/> les pone los dos sexos y la ley de la lista.</summary>
    Private Shared Function DatosDeLaRaza(raceFormID As UInteger, pm As PluginManager) As ResolvedRaceBehavior
        If raceFormID = 0UI OrElse IsNothing(pm) Then Return Nothing
        EnsureKeywordMaps(pm)
        Dim cachedRb As ResolvedRaceBehavior = Nothing
        ' SE CAPTURA LA REFERENCIA UNA VEZ: `EnsureKeywordMaps` reasigna `_rbCache` al cambiar de pm.
        Dim cacheRb = Threading.Volatile.Read(_rbCache)
        If cacheRb IsNot Nothing AndAlso cacheRb.TryGetValue(raceFormID, cachedRb) Then Return cachedRb
        Dim rec = pm.GetRecord(raceFormID)
        If IsNothing(rec) OrElse rec.Header.Signature <> "RACE" Then Return Nothing
        Dim race = Canon.CanonRecords.Race(rec, pm)
        If IsNothing(race) Then Return Nothing
        Dim raceFo4 = TryCast(race, Canon.RaceFO4)
        Dim result As New ResolvedRaceBehavior With {
            .RaceFormID = raceFormID,
            .RaceEditorID = race.EditorID,
            .MaleProject = race.MaleBehaviorGraphModelFileName,
            .FemaleProject = race.FemaleBehaviorGraphModelFileName,
            .MaleSkeleton = race.MaleSkeletalModel,
            .FemaleSkeleton = race.FemaleSkeletalModel,
            .Ungendered = raceFo4 IsNot Nothing AndAlso raceFo4.DataFlags2Ungendered,
            .PalabrasDeLaRaza = race.Keywords.Select(Function(k) k.Keyword).Where(Function(k) k <> 0UI).ToList()
        }
        If cacheRb IsNot Nothing Then cacheRb(raceFormID) = result
        Return result
    End Function

    ''' <summary>La ley de la lista de una raza para un actor (FO4): los subgrafos alcanzables y los IDLE que pasan las condiciones. Cacheada por
    ''' todo lo que lee (rev-05): raza, sexo de animación, sexo crudo y keywords de la NPC.</summary>
    Private Shared Function LeyDe(datos As ResolvedRaceBehavior, animacionMujer As Boolean, crudoMujer As Boolean,
                                  kwNpc As List(Of UInteger)) As LeyDeLaRaza
        Dim cub = Threading.Volatile.Read(_cubetas)
        If cub Is Nothing Then Return LeyDeLaRaza.Vacia
        Dim clave = $"{datos.RaceFormID:X8}|{If(animacionMujer, "F", "M")}|{If(crudoMujer, "F", "M")}|{String.Join(",", kwNpc.Select(Function(k) k.ToString("X8")))}"   ' el orden de la KWDA es parte de lo que lee la ley (las fichas del GNAM)
        Dim cache = Threading.Volatile.Read(_leyCache)
        Dim ley As LeyDeLaRaza = Nothing
        If cache IsNot Nothing AndAlso cache.TryGetValue(clave, ley) Then Return ley
        ' Keywords del actor (0x140C592C0): las de su raza, FemaleKeyword_DO si el sexo de animación es mujer y la raza no es «Ungendered»
        ' (0x140C5936F..7A, 0x140C59394..A5), y las de su NPC.
        Dim orden As New List(Of UInteger)(datos.PalabrasDeLaRaza)
        If animacionMujer AndAlso Not datos.Ungendered AndAlso _femaleKw <> 0UI Then orden.Add(_femaleKw)
        orden.AddRange(kwNpc)
        Dim kwr As New HashSet(Of UInteger)(orden)
        Dim ident = Threading.Volatile.Read(_raceIdentityKw)
        ley = New LeyDeLaRaza(cub.Alcanzables(datos.RaceFormID, kwr, ident, _femaleKw),
                              IdlesDeLaRaza(datos.RaceFormID, crudoMujer, kwr, ident),
                              orden.Distinct().ToList())
        If cache IsNot Nothing Then cache(clave) = ley
        Return ley
    End Function

    ''' <summary>Los IDLE de Fallout 4 que una raza puede reproducir por sus condiciones, con su camino (adenda §1.3):
    ''' <list type="bullet">
    ''' <item>Camino A: el IDLE cuelga, por la cadena de ANAM, de una acción (AACT; registro por (DNAM, acción) 0x14064AF60 → 0x14064B7D0). El
    ''' motor baja desde la raíz de la acción (0x14064A280) evaluando las condiciones de cada nodo: todas las de la cadena tienen que poder
    ''' pasar. El DNAM del grupo es el de la raíz de la cadena, comparado con la ruta completa.</item>
    ''' <item>Camino B (0x140CFB0D0): sin acción arriba; sólo las condiciones del propio IDLE (0x140CFB2AD → 0x140768E20) y su DNAM.</item>
    ''' </list>
    ''' Las condiciones se evalúan con tres valores (<see cref="EvaluarCondiciones"/>); un IDLE sale sólo si alguna da 0.</summary>
    Private Shared Function IdlesDeLaRaza(raza As UInteger, crudoMujer As Boolean, kwr As HashSet(Of UInteger),
                                          ident As HashSet(Of UInteger)) As List(Of RaceIdleAnimation)
        Dim r As New List(Of RaceIdleAnimation)
        Dim idles = Threading.Volatile.Read(_idles)
        If idles Is Nothing Then Return r
        For Each it In idles.Values
            If String.IsNullOrWhiteSpace(it.Gnam) Then Continue For
            Dim cadena As New List(Of IdleDelMotor)
            Dim accion = False
            Dim cur = it
            Dim vistos As New HashSet(Of UInteger)
            While cur IsNot Nothing AndAlso vistos.Add(cur.FormID)
                cadena.Add(cur)
                If cur.PadreEsAccion Then accion = True : Exit While
                Dim sig As IdleDelMotor = Nothing
                If cur.Padre = 0UI OrElse Not idles.TryGetValue(cur.Padre, sig) Then Exit While
                cur = sig
            End While
            If accion Then
                If cadena.Any(Function(x) EvaluarCondiciones(x, raza, crudoMujer, kwr, ident) = Tri.No) Then Continue For
                r.Add(New RaceIdleAnimation With {.GnamPattern = it.Gnam, .Category = it.Enam, .Dnam = cadena(cadena.Count - 1).Dnam, .Camino = CaminoIdle.A})
            Else
                If EvaluarCondiciones(it, raza, crudoMujer, kwr, ident) = Tri.No Then Continue For
                r.Add(New RaceIdleAnimation With {.GnamPattern = it.Gnam, .Category = it.Enam, .Dnam = it.Dnam, .Camino = CaminoIdle.B})
            End If
        Next
        Return r
    End Function

    Friend Enum Tri
        No = 0
        Si = 1
        PuedePasar = 2
    End Enum

    ''' <summary>Las condiciones de un IDLE para una lista por raza (0x140768E20): se evalúan en orden; el bit 0 del tipo es «O con la
    ''' siguiente»; los grupos O se unen con Y. Tres valores: lo que fija el actor da sí o no y lo demás «puede pasar» (adenda §1.3):
    ''' GetIsRace (69); GetIsID (72) con una NPC de otra raza; HasKeyword (560) de una keyword que el actor trae (sí) o de identidad / Female
    ''' que no trae (no); GetIsSex (70) por el sexo crudo (0x14059DE20 → 0x1406448B0). Sólo sobre el sujeto (Run On = 0) y sin global.</summary>
    Friend Shared Function EvaluarCondiciones(idle As IdleDelMotor, raza As UInteger, crudoMujer As Boolean, kwr As HashSet(Of UInteger),
                                              ident As HashSet(Of UInteger)) As Tri
        Dim total = Tri.Si
        Dim grupo As New List(Of Tri)
        For Each c In idle.Condiciones
            Dim v As Single? = ValorDeLaFuncion(c, raza, crudoMujer, kwr, ident)
            Dim t As Tri
            If Not v.HasValue OrElse (c.Tipo And &H4) <> 0 Then
                t = Tri.PuedePasar
            Else
                t = If(Comparar(c.Tipo >> 5, v.Value, c.Valor), Tri.Si, Tri.No)
            End If
            grupo.Add(t)
            If (c.Tipo And &H1) = 0 Then
                total = Unir(total, grupo) : grupo.Clear()
                If total = Tri.No Then Return Tri.No
            End If
        Next
        If grupo.Count > 0 Then total = Unir(total, grupo)
        Return total
    End Function

    Private Shared Function Unir(total As Tri, grupo As List(Of Tri)) As Tri
        Dim g = If(grupo.Contains(Tri.Si), Tri.Si, If(grupo.All(Function(x) x = Tri.No), Tri.No, Tri.PuedePasar))
        If g = Tri.No OrElse total = Tri.No Then Return Tri.No
        If g = Tri.PuedePasar OrElse total = Tri.PuedePasar Then Return Tri.PuedePasar
        Return Tri.Si
    End Function

    Private Shared Function Comparar(op As Integer, a As Single, b As Single) As Boolean
        Select Case op
            Case 1 : Return a <> b
            Case 2 : Return a > b
            Case 3 : Return a >= b
            Case 4 : Return a < b
            Case 5 : Return a <= b
            Case Else : Return a = b
        End Select
    End Function

    Private Const FuncionGetIsRace As UShort = 69US
    Private Const FuncionGetIsSex As UShort = 70US
    Private Const FuncionGetIsID As UShort = 72US
    Private Const FuncionHasKeyword As UShort = 560US

    Private Shared Function ValorDeLaFuncion(c As CondicionDelIdle, raza As UInteger, crudoMujer As Boolean, kwr As HashSet(Of UInteger),
                                             ident As HashSet(Of UInteger)) As Single?
        If c.RunOn <> 0UI Then Return Nothing
        Select Case c.Funcion
            Case FuncionGetIsRace : Return If(c.Raza = raza, 1.0F, 0.0F)
            Case FuncionGetIsSex : Return If(c.Sexo = If(crudoMujer, 1UI, 0UI), 1.0F, 0.0F)
            Case FuncionGetIsID
                If c.RazaDelObjeto <> 0UI AndAlso c.RazaDelObjeto <> raza Then Return 0.0F
                Return Nothing
            Case FuncionHasKeyword
                If c.Keyword = 0UI Then Return Nothing
                If kwr.Contains(c.Keyword) Then Return 1.0F
                If (ident IsNot Nothing AndAlso ident.Contains(c.Keyword)) OrElse (c.Keyword = _femaleKw AndAlso _femaleKw <> 0UI) Then Return 0.0F
                Return Nothing
        End Select
        Return Nothing
    End Function

    ''' <summary>El valor que el GNAM pone en una ficha (0x140E177C0; re\paso5\afd\re_afd_actor.md): 0x140BB1B90(actor, tipo) recorre la tabla
    ''' global del tipo y devuelve la PRIMERA keyword con EDID que el actor tiene (HasKeyword: NPC, raza y Female por el sexo de animación,
    ''' 0x1404FDD50 -> 0x140CA8AE0, 0x140652F40). Sin ninguna: $(Archetype) = «Neutral» (0x140239EC0); $(Flavor) = 0x140239F10: «Normal» si
    ''' después de la ficha viene '' (<paramref name="sigueBarra"/>), «.» si no. Después se quita el prefijo «AnimArchetype» / «AnimFlavor»
    ''' sin caja (0x140239ED0, 0x140239EF0, 0x140E18700).</summary>
    Public Shared Function NombreDeFicha(tipo As UInteger, kwActor As IReadOnlyCollection(Of UInteger), sigueBarra As Boolean) As String
        Dim tabla = Threading.Volatile.Read(_tablaPorTipo), ke = Threading.Volatile.Read(_kwEdid)
        Dim prefijo = If(tipo = KwTypeAnimArchetype, "AnimArchetype", "AnimFlavor")
        Dim valor As String = Nothing
        Dim l As List(Of UInteger) = Nothing
        If tabla IsNot Nothing AndAlso ke IsNot Nothing AndAlso tabla.TryGetValue(tipo, l) Then
            Dim tiene As New HashSet(Of UInteger)(kwActor)
            For Each k In l
                Dim e As String = Nothing
                If tiene.Contains(k) AndAlso ke.TryGetValue(k, e) AndAlso e <> "" Then valor = e : Exit For
            Next
        End If
        If valor Is Nothing Then valor = If(tipo = KwTypeAnimArchetype, "Neutral", If(sigueBarra, "Normal", "."))
        Dim i = valor.IndexOf(prefijo, StringComparison.OrdinalIgnoreCase)
        Return If(i >= 0, valor.Remove(i, prefijo.Length), valor)
    End Function
End Class

''' <summary>Un IDLE de Fallout 4 como lo guarda su escritor (0x1406498D0): CTDA → +0x20, DNAM → +0x48, ENAM → +0x50, GNAM → +0x58, ANAM →
''' +0x38 (padre). Si el padre es una acción (AACT), el IDLE es raíz.</summary>
Friend NotInheritable Class IdleDelMotor
    Public ReadOnly FormID As UInteger
    Public ReadOnly Padre As UInteger
    Public ReadOnly PadreEsAccion As Boolean
    Public ReadOnly Dnam As String
    Public ReadOnly Enam As String
    Public ReadOnly Gnam As String
    Public ReadOnly Condiciones As New List(Of CondicionDelIdle)

    Public Sub New(idle As Canon.IdleFO4, pm As PluginManager)
        FormID = idle.FormID
        Padre = idle.AnimationsParent
        Dim pr = If(Padre <> 0UI, pm.GetRecord(Padre), Nothing)
        PadreEsAccion = pr IsNot Nothing AndAlso pr.Header.Signature = "AACT"
        Dnam = If(idle.BehaviorGraph, "")
        Enam = If(idle.AnimationEvent, "")
        Gnam = If(idle.AnimationFile, "")
        For Each ci In idle.Conditions
            Dim c = TryCast(ci, Canon.IdleFO4_Conditions)
            If c Is Nothing Then Continue For
            Dim razaDelObjeto As UInteger = 0UI
            If c.ConditionFunction = 72US AndAlso c.Parameter1BaseObject <> 0UI Then
                Dim nr = pm.GetRecord(c.Parameter1BaseObject)
                If nr IsNot Nothing AndAlso nr.Header.Signature = "NPC_" Then
                    Dim npc = RaceBehaviorResolver.NpcDeRasgos(Canon.CanonRecords.Npc(nr, pm), pm)
                    If npc IsNot Nothing Then razaDelObjeto = npc.Race
                End If
            End If
            Condiciones.Add(New CondicionDelIdle With {
                .Tipo = c.ConditionType, .Valor = c.ConditionComparisonValueFloat, .Funcion = c.ConditionFunction, .RunOn = c.ConditionRunOn,
                .Raza = If(c.ConditionFunction = 69US, c.Parameter1Race, 0UI),
                .Sexo = If(c.ConditionFunction = 70US, c.Parameter1Sex, 0UI),
                .Keyword = If(c.ConditionFunction = 560US, c.Parameter1Keyword, 0UI),
                .RazaDelObjeto = razaDelObjeto})
        Next
    End Sub
End Class

Friend NotInheritable Class CondicionDelIdle
    Public Tipo As Byte
    Public Valor As Single
    Public Funcion As UShort
    Public RunOn As UInteger
    Public Raza As UInteger
    Public Sexo As UInteger
    Public Keyword As UInteger
    Public RazaDelObjeto As UInteger
End Class

''' <summary>Lo que la ley de la lista da para un actor (FO4): subgrafos alcanzables, IDLE por condiciones y las keywords del actor.</summary>
Friend NotInheritable Class LeyDeLaRaza
    Public Shared ReadOnly Vacia As New LeyDeLaRaza(New List(Of EntradaDeSubgrafo)(), New List(Of RaceIdleAnimation)(), New List(Of UInteger)())
    Public ReadOnly Subgrafos As List(Of EntradaDeSubgrafo)
    Public ReadOnly Idles As List(Of RaceIdleAnimation)
    Public ReadOnly PalabrasDelActor As List(Of UInteger)
    Public Sub New(s As List(Of EntradaDeSubgrafo), i As List(Of RaceIdleAnimation), k As List(Of UInteger))
        Subgrafos = s : Idles = i : PalabrasDelActor = k
    End Sub
End Class

''' <summary>Behavior resuelto de una raza para un actor: proyecto + esqueleto (por sexo), subgrafos alcanzables y los IDLE de la ley.</summary>
Public Class ResolvedRaceBehavior
    Public RaceFormID As UInteger
    Public RaceEditorID As String = ""
    ''' <summary>pre-S7 paso 5 (rev-04): el sexo de ANIMACIÓN (True = mujer), de sólo lectura. Lo escribe sólo
    ''' <see cref="RaceBehaviorResolver.Resolver"/> (FO4 0x140C5D950, SSE 0x1406B6600). Lo leen <see cref="Project"/> y el rig.</summary>
    Public ReadOnly Property SexoDeAnimacion As Boolean
    ''' <summary>pre-S7 paso 5 (rev-04): el sexo CRUDO, ACBS bit 0 (True = mujer; 0x1406448B0), de sólo lectura. Lo leen
    ''' <see cref="Skeleton"/> (el ANAM, 0x140510340) y la clave de los IDLE (<see cref="ProyectoDeLosIdles"/>).</summary>
    Public ReadOnly Property SexoCrudo As Boolean
    ''' <summary>DATA Flags 2 bit 9 «Ungendered» de la raza (Fallout 4; [raza+0x1D8], 0x140C5D96D..978).</summary>
    Friend Ungendered As Boolean
    Friend PalabrasDeLaRaza As New List(Of UInteger)
    Public MaleProject As String = ""
    Public FemaleProject As String = ""
    Public MaleSkeleton As String = ""
    Public FemaleSkeleton As String = ""
    ''' <summary>pre-S7 paso 5 (5.3): los subgrafos de tercera persona que el motor deja cargar a este actor (FO4,
    ''' <see cref="CubetasDeSubgrafos.Alcanzables"/>), en el orden de su cubeta. Vacía en Skyrim SE.</summary>
    Public ReadOnly Property Subgraphs As IReadOnlyList(Of EntradaDeSubgrafo)
    ''' <summary>Las keywords del actor que lee la elección (0x140C592C0): raza, Female por el sexo de animación y NPC.</summary>
    Public ReadOnly Property ActorKeywords As IReadOnlyList(Of UInteger)
    ''' <summary>Las keywords de la NPC en el orden de su KWDA: parte de la clave de la lista (rev-05; el orden lo lee 0x140BB1B90).</summary>
    Public ReadOnly Property PalabrasDelNpc As IReadOnlyList(Of UInteger)
    ''' <summary>Los IDLE (FO4) que pasan las condiciones de la ley; el enumerador los filtra por DNAM y evento del grafo y los expande.</summary>
    Public ReadOnly Property IdleAnimations As IReadOnlyList(Of RaceIdleAnimation)

    ''' <summary>El proyecto del grafo del actor: el modelo del SEXO DE ANIMACIÓN, sin «el del otro sexo» (FO4 0x140E14680: raza por
    ''' vfunc +0x488, sexo 0x140C5D950, modelo [raza+0x2E8+sexo·0x30] por vfunc +0x38, 0x140E146A1..C8; SSE por 0x1406B6600; S8 6.9).</summary>
    Public ReadOnly Property Project As String
        Get
            Return If(SexoDeAnimacion, FemaleProject, MaleProject)
        End Get
    End Property

    ''' <summary>pre-S7 paso 5 (5.3): el proyecto que da la clave de los IDLE del camino A: el del SEXO CRUDO (0x1406530E0: raza [npc+0x1B8],
    ''' [raza+0x348+sexo·8] por 0x1406448B0, calculado desde el proyecto de ese sexo con 0x140806550 si está vacío; adenda §1.1).</summary>
    Public ReadOnly Property ProyectoDeLosIdles As String
        Get
            Return If(SexoCrudo, FemaleProject, MaleProject)
        End Get
    End Property

    ''' <summary>El esqueleto 3D: el ANAM del SEXO CRUDO, la elección única por sexo (RaceSkeleton.Key, shadows v3 D8; 0x140510340, con «si
    ''' está vacío, el del varón» 0x1405103E8).</summary>
    Public ReadOnly Property Skeleton As String
        Get
            Return RaceSkeleton.Key(MaleSkeleton, FemaleSkeleton, SexoCrudo)
        End Get
    End Property

    ''' <summary>pre-S7 paso 5 (rev-05): la clave de la caché de la lista de clips = todo lo que lee la ley de la lista: la raza (sus cubetas,
    ''' keywords e IDLE), el proyecto (por el sexo de animación), los dos sexos y las keywords de la NPC.</summary>
    Public Function ClaveDeLaLista() As String
        Return $"{RaceFormID:X8}|{Project}|anim {If(SexoDeAnimacion, "F", "M")}|crudo {If(SexoCrudo, "F", "M")}|kw {String.Join(",", PalabrasDelNpc.Select(Function(k) k.ToString("X8")))}"
    End Function

    ''' <summary>Los behavior .hkx DISTINTOS del actor: el proyecto y los SGNM de sus subgrafos alcanzables, con .hkt→.hkx normalizado.</summary>
    Public Function DistinctBehaviorFiles() As List(Of String)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim result As New List(Of String)
        For Each p In {Project}.Concat(Subgraphs.Select(Function(s) s.Behavior))
            If String.IsNullOrWhiteSpace(p) Then Continue For
            Dim f = If(p.EndsWith(".hkt", StringComparison.OrdinalIgnoreCase), p.Substring(0, p.Length - 4) & ".hkx", p)
            If seen.Add(f) Then result.Add(f)
        Next
        Return result
    End Function

    ''' <summary>Los datos de la raza con los dos sexos y la ley de la lista puestos.</summary>
    Friend Function ConSexos(animacionMujer As Boolean, crudoMujer As Boolean, kwNpc As List(Of UInteger), ley As LeyDeLaRaza) As ResolvedRaceBehavior
        Dim r = DirectCast(MemberwiseClone(), ResolvedRaceBehavior)
        r._SexoDeAnimacion = animacionMujer
        r._SexoCrudo = crudoMujer
        r._PalabrasDelNpc = kwNpc
        r._Subgraphs = ley.Subgrafos
        r._IdleAnimations = ley.Idles
        r._ActorKeywords = If(ley Is LeyDeLaRaza.Vacia, PalabrasDeLaRaza.Concat(kwNpc).Distinct().ToList(), ley.PalabrasDelActor)
        Return r
    End Function
End Class

''' <summary>Camino de un IDLE (adenda §1.3): A, elegido por acción; B, reproducido directo (P-PR1 = «A + B de sus grafos»).</summary>
Public Enum CaminoIdle
    A = 0
    B = 1
End Enum

''' <summary>Un IDLE de la ley: su GNAM (con fichas), su evento ENAM y el DNAM que lo agrupa (camino A: el de la raíz de la cadena; B: el
''' propio). El enumerador lo acepta si el DNAM es un behavior del actor (ruta completa) y el grafo declara el evento.</summary>
Public Class RaceIdleAnimation
    Public Property GnamPattern As String = ""
    Public Property Category As String = ""      ' = IDLE.ENAM (Animation Event), campo autoritativo del record
    Public Property Dnam As String = ""          ' = IDLE.DNAM (Behavior Graph), ruta completa
    Public Property Camino As CaminoIdle
End Class

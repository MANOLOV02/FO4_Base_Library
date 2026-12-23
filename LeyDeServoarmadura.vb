' =====================================================================================
' LeyDeServoarmadura - Fallout 4: what a NPC whose base (with its templates applied) has PFRN wears, as the game dresses it
' (RE-Tooling docs\pre_s7_s7\propuesta_servoarmadura.md §10.1, §11; re\servoarmadura\re.md and re_segunda_vestida.md; Fallout4.exe 1.11.240).
' The game dresses the actor twice and the second dressing is the one that counts (0x140658C50: 0x140658D5D -> 0x140505D90 -> vt+0x620 =
' 0x140CA8BE0): it takes everything off (0x140CA8C53 -> vt+0x3A8 = 0x140C78D30), puts the outfit on piece by piece (0x140CA8D43 ->
' 0x140CAE960 -> 0x140CBDF90 -> 0x140CE5E20), and inside the power armor (0x1409893F0) redoes it (0x140CA8D4B -> 0x1409883D0): the frame of
' the inventory is removed and another one elected (0x1409884C4 -> 0x140987EF0) and put on (0x14098859A), then every ARMO ArmorTypePower of
' the inventory in its order (0x1409885E1 -> 0x140990060). A piece put on takes off the whole of each worn piece that shares a biped slot
' with it (0x140CAECC4..EF5D), one after the other (Puestas). The collector then draws them through its one EquipResolver.Resolve with the app's
' own «extended underarmor» rule OFF inside (§10.1, re_segunda_vestida.md §8: on, 1.177 of 2.880 draws come out wrong) - ONE place, OpcionesDeEquipo.
' The law is written over abstract pieces (Pieza) so the gate (ParityGate power-armor-law) feeds it the emulated exe's cases
' (oraculos\exportar_ley_pa.py); the app builds the pieces from the records (PiezaDeArmo).
' =====================================================================================
Imports System.Runtime.CompilerServices
Imports FO4_Base_Library.Canon.CanonInterpretacion

Public Module LeyDeServoarmadura

    ''' <summary>The four default objects the law reads (re_segunda_vestida.md §6), each registered with its type: PowerArmorArmorKeyword_DO
    ''' (KYWD, 0x14006FC9B..CAC), PowerArmorFrameKeyword_DO (KYWD, 0x1400700AB..BC), PowerArmorDefaultFrameArmor_DO (ARMO, 0x14007001B..2C) and
    ''' PowerArmorRace_DO (RACE, 0x1400702EB..FC); read by 0x140374870, 0x140374890, 0x140374AB0 and 0x140374A70.</summary>
    Public NotInheritable Class ObjetosDeLaServoarmadura
        Public ReadOnly KeywordDeArmadura As UInteger
        Public ReadOnly KeywordDeMarco As UInteger
        Public ReadOnly MarcoPorDefecto As UInteger
        Public ReadOnly Raza As UInteger
        Friend Sub New(kwA As UInteger, kwM As UInteger, marco As UInteger, raza As UInteger)
            ' Me.: VB does not tell the parameter «raza» from the field «Raza» (it assigned the parameter to itself)
            Me.KeywordDeArmadura = kwA : Me.KeywordDeMarco = kwM : Me.MarcoPorDefecto = marco : Me.Raza = raza
        End Sub
    End Class

    Public Function Objetos(pm As PluginManager) As ObjetosDeLaServoarmadura
        Return New ObjetosDeLaServoarmadura(AjustesDelJuego.ObjetoPorDefecto(pm, "PowerArmorArmorKeyword_DO", "KYWD"),
                                            AjustesDelJuego.ObjetoPorDefecto(pm, "PowerArmorFrameKeyword_DO", "KYWD"),
                                            AjustesDelJuego.ObjetoPorDefecto(pm, "PowerArmorDefaultFrameArmor_DO", "ARMO"),
                                            AjustesDelJuego.ObjetoPorDefecto(pm, "PowerArmorRace_DO", "RACE"))
    End Function

    ''' <summary>A piece the law handles: its biped mask (BOD2, bit 0 = slot 30), its keywords and whether it has an armature for the base race
    ''' (a piece with none is not in the biped: it neither takes off nor is taken off by the biped, 0x140CAECC4..EF5D; it stays worn and is not
    ''' drawn - Armor_BoS_Ingram, re_segunda_vestida.md §1).</summary>
    Public NotInheritable Class Pieza
        Public ReadOnly Nombre As String
        Public ReadOnly FormID As UInteger
        Public ReadOnly Mascara As UInteger
        Public ReadOnly Keywords As IReadOnlyCollection(Of UInteger)
        Public ReadOnly TieneArma As Boolean
        Public Sub New(nombre As String, formID As UInteger, mascara As UInteger, keywords As IEnumerable(Of UInteger), tieneArma As Boolean)
            Me.Nombre = nombre : Me.FormID = formID : Me.Mascara = mascara
            Me.Keywords = New HashSet(Of UInteger)(If(keywords, Enumerable.Empty(Of UInteger)()))
            Me.TieneArma = tieneArma
        End Sub
        ''' <summary>The same piece for the law: the FormID when it has one, else the name (the gate's made-up pieces).</summary>
        Friend Function Clave() As String
            Return If(FormID <> 0UI, FormID.ToString("X8"), Nombre)
        End Function
    End Class

    ''' <summary>RULE 4 of §10.1, the frame (0x140987EF0 with dl = 1, from 0x1409884C4): the first of the game's frames (<paramref name="marcos"/>, in
    ''' the order of <see cref="MarcosDelJuego"/>) that shares a keyword OTHER than isPowerArmorFrame (<paramref name="kwMarco"/>,
    ''' 0x1409880E0..116) with what is worn at that moment - only the outfit (step 10: the plates are not worn yet); else, the same with the ARMO the
    ''' DOFT names directly (0x14098EFD0; a leveled list is not opened, 0x14098F096); else the DFOB's (0x140987F0D). ArmorTypePower is not
    ''' excluded from the comparison (only an outfit piece that carries it reaches it: 0B1C08).</summary>
    Public Function ElegirMarco(marcos As IList(Of Pieza), defecto As Pieza, puesto As IEnumerable(Of Pieza), directos As IEnumerable(Of Pieza),
                                kwMarco As UInteger) As Pieza
        Dim bases As IEnumerable(Of IEnumerable(Of Pieza)) = {puesto, directos}
#If DEBUG Then
        ' mutant pa-marco-por-doft (ParityGate power-armor-law): the frame by the DOFT's direct ARMO only (the rule of 18-dec, before the second
        ' dressing was read)
        If Fo4GBufferConstants.GateMutantOn("pa-marco-por-doft") Then bases = {directos}
#End If
        For Each b In bases
            Dim k As New HashSet(Of UInteger)
            For Each p In If(b, Enumerable.Empty(Of Pieza)())
                k.UnionWith(p.Keywords)
            Next
            For Each m In marcos
                If m.Keywords.Any(Function(x) x <> kwMarco AndAlso k.Contains(x)) Then Return m
            Next
        Next
        Return defecto
    End Function

    ''' <summary>svi-01: what the actor wears when its inventory is built and the entry runs (reader 1, 0x140504D80) - nothing: the outfit is put
    ''' on after, by the dressing (0x140CA8D43); the emulated exe enters with a frame in the outfit (oraculos\tsv\ley_pa.jsonl.gz, the «entrada»
    ''' cases). The view starts from the base record, with no reference.</summary>
    Public ReadOnly PuestoAlArmarElInventario As IReadOnlyList(Of Pieza) = Array.Empty(Of Pieza)()

    ''' <summary>The provisional frame the entry adds to the inventory (re_segunda_vestida.md §1 step 2): 0x140989D90 calls 0x140987EF0 with dl = 0
    ''' (0x140989EF1..EF6); the actor is not inside yet, so it takes the election branch (0x140987F18 / 0x140987F28 -&gt; 0x140987FC5), the same as
    ''' <see cref="ElegirMarco"/>, over what is worn then (<see cref="PuestoAlArmarElInventario"/>). Measured: with the outfit's frame already in
    ''' the inventory (the base's CNTO with a leveled list) the entry still adds the elected one, not the outfit's (svi-01 probe over the emulated
    ''' exe, re\servoarmadura\re_svi01_paso9.md).</summary>
    Public Function MarcoDeLaEntrada(marcos As IList(Of Pieza), defecto As Pieza, directos As IEnumerable(Of Pieza), kwMarco As UInteger) As Pieza
        Return ElegirMarco(marcos, defecto, PuestoAlArmarElInventario, directos, kwMarco)
    End Function

    ''' <summary>The inventory of the second dressing, in its order (re_segunda_vestida.md §1 steps 1, 2, 6, 9 and 11; re_svi01_paso9.md), built with
    ''' the inventory list's own two operations over its entries (BGSInventoryList: [+0x58] the entries, 16 bytes each, [+0x68] how many):
    ''' <list type="bullet">
    ''' <item>adding a piece (0x14034F290): an entry of the same form takes it (0x14034F2E0..2FB compares [entry] with the form, in index order); only
    ''' when none does is a new entry pushed at the end (0x14034F758 -&gt; 0x141659940 at 0x14034F798, filled at 0x14034F7DD);</item>
    ''' <item>removing one (vt+0x368 = 0x140C9ACD0 -&gt; 0x14034E020, count 1): the entry of that form gives one up (0x14034E09D); when it is left
    ''' with none (0x14034E0CF..0DE) the entry goes (0x14034E0F6 -&gt; 0x14034F170): the LAST entry is copied into its place (0x14034F1F0..22C,
    ''' 0x1416598A0 -&gt; memcpy) and the count drops by one (0x14034F231).</item>
    ''' </list>
    ''' In order: when the outfit went in BEFORE the entry (<paramref name="atuendoAntes"/>: the base's own CNTO has a leveled list, 0x140504DF1..E54)
    ''' the outfit, the plates and the entry's frame (<paramref name="marcoDeLaEntrada"/>); else the plates, the entry's frame and then the outfit
    ''' (step 6, 0x140CA8D20..38). Step 9: the FIRST entry, in index order, of an ARMO with isPowerArmorFrame (<paramref name="kwMarco"/>: 0x140987F6C
    ''' -&gt; 0x1405078F0 -&gt; 0x14051F380 walks the entries 0x14051F3BC..46A, worn or not, r9b = 0 at 0x140987F7C; the first one is taken,
    ''' 0x140987F8C..A5) gives one up (0x1409884B9). Step 11: the elected frame (<paramref name="marco"/>) is added (0x140988504 -&gt; 0x140502C70 -&gt;
    ''' 0x14034F290).</summary>
    Public Function InventarioDeLaSegunda(atuendo As IList(Of Pieza), placas As IList(Of Pieza), marcoDeLaEntrada As Pieza, marco As Pieza,
                                          atuendoAntes As Boolean, kwMarco As UInteger) As List(Of Pieza)
        Dim inv As New List(Of Pieza), cuenta As New List(Of Integer)
        Dim agregar = Sub(p As Pieza)
                          Dim i = inv.FindIndex(Function(x) x.Clave() = p.Clave())
                          If i >= 0 Then
                              cuenta(i) += 1
                          Else
                              inv.Add(p) : cuenta.Add(1)
                          End If
                      End Sub
        If atuendoAntes Then
            For Each p In atuendo : agregar(p) : Next
        End If
        For Each p In placas : agregar(p) : Next
        If marcoDeLaEntrada IsNot Nothing Then agregar(marcoDeLaEntrada)
        If Not atuendoAntes Then
            For Each p In atuendo : agregar(p) : Next
        End If
        Dim k = inv.FindIndex(Function(x) x.Keywords.Contains(kwMarco))
        If k >= 0 Then
            cuenta(k) -= 1
            If cuenta(k) = 0 Then
                Dim ultimo = inv.Count - 1
                inv(k) = inv(ultimo) : cuenta(k) = cuenta(ultimo)
                inv.RemoveAt(ultimo) : cuenta.RemoveAt(ultimo)
            End If
        End If
        agregar(marco)
        Return inv
    End Function

    ''' <summary>RULE 2 of §10.1, the order the pieces are put on: the outfit (0x140CA8D43), the frame (0x14098859A) and every ARMO ArmorTypePower of
    ''' the inventory in its order (0x1409885E1 -> 0x140990060). A piece put on again while still worn changes nothing (0x140CAD357..35F), and one
    ''' taken off in between is put back: each piece keeps its LAST place (Puestas reads the sequence in this order).</summary>
    Public Function Secuencia(atuendo As IList(Of Pieza), placas As IList(Of Pieza), marcoDeLaEntrada As Pieza, marco As Pieza, atuendoAntes As Boolean,
                              kwArmadura As UInteger, kwMarco As UInteger) As List(Of Pieza)
        Dim inv = InventarioDeLaSegunda(atuendo, placas, marcoDeLaEntrada, marco, atuendoAntes, kwMarco)
        Dim todo = SinRepetir(atuendo).Concat({marco}).Concat(inv.Where(Function(p) p.Keywords.Contains(kwArmadura))).ToList()
        Dim ultima As New Dictionary(Of String, Integer)
        For i = 0 To todo.Count - 1
            ultima(todo(i).Clave()) = i
        Next
        Return todo.Where(Function(p, i) ultima(p.Clave()) = i).ToList()
    End Function

    ''' <summary>svi-01: the entry's condition on what is WORN (re.md §1, reader 1 0x140505006..084): with PFRN on the base (the caller's
    ''' question, MuebleDelNpc), the actor enters only if it wears no ARMO with isPowerArmorFrame - PowerArmorFrameKeyword_DO (0x14050502D -&gt;
    ''' 0x140374890) asked of the worn items (0x140505052 -&gt; 0x14051F380, the count tested at 0x140505057..05B). What is worn is the actor's
    ''' state when the reader runs, while the inventory is built: the outfit is not on yet - the emulated exe enters with the frame in the outfit
    ''' (oraculos\tsv\ley_pa.jsonl.gz, the 8 «entrada» cases). The third condition, the reference's LinkPowerArmor link (0x140505064..07A),
    ''' does not apply: the app shows base records, with no reference.</summary>
    Public Function EntraAlArmarElInventario(puestoAlLeer As IEnumerable(Of Pieza), kwMarco As UInteger) As Boolean
        Dim lleva = puestoAlLeer.Any(Function(p) p.Keywords.Contains(kwMarco))
#If DEBUG Then
        ' mutant pa-entra-con-marco-puesto (ParityGate power-armor-law [pal-entrada]): the worn frame is not asked
        If Fo4GBufferConstants.GateMutantOn("pa-entra-con-marco-puesto") Then lleva = False
#End If
        Return Not lleva
    End Function

    ''' <summary>THE ONE PLACE the app's «extended underarmor» rule is turned off: inside the power armor (sv-12; re_segunda_vestida.md §8). Outside it
    ''' stays as it is.</summary>
    Public Function OpcionesDeEquipo(adentro As Boolean) As EquipResolver.EquipOptions
        ' (since Puestas the collector gets pieces with no biped slot in common, and the rule acts only on pieces that overlap: ParityGate
        ' power-armor-law measures how many drawn pieces it would change: 0 in every case inside; it stays off here so a geometry wider than a
        ' BOD2 cannot take a piece away)
        Return New EquipResolver.EquipOptions With {.ExtendedUnderarmorException = Not adentro}
    End Function

    ''' <summary>RULE 3 of §10.1, what stays worn: the pieces put on in the order of the sequence, each one taking off the WHOLE of every worn piece that
    ''' shares a biped slot with it (0x140CAECC4..EF5D: for each slot of its BOD2, the piece the biped holds there is taken off); a piece already worn
    ''' changes nothing (0x140CAD357..35F); a piece with no armature for the race is not in the biped, so it neither takes off nor is taken off and stays
    ''' worn. Written as the exe does it, one piece after the other: EquipResolver.Resolve («the last one wins», descending) is not the same when a piece
    ''' taken off had taken off an earlier one (ParityGate power-armor-law over the emulated exe, azar006: «otro cuerpo» takes off «cuero torso» and the
    ''' frame takes off «otro cuerpo»; Resolve leaves «cuero torso»).</summary>
    Public Function Puestas(secuencia As IList(Of Pieza)) As List(Of Pieza)
        Dim puesto As New List(Of Pieza)
        For Each p In secuencia
            If puesto.Any(Function(x) x.Clave() = p.Clave()) Then Continue For
            If p.TieneArma Then puesto.RemoveAll(Function(x) x.TieneArma AndAlso (x.Mascara And p.Mascara) <> 0UI)
            puesto.Add(p)
        Next
        Return puesto
    End Function

    ''' <summary>What the collector draws of <paramref name="puestas"/>: its one EquipResolver.Resolve, with the options of <see cref="OpcionesDeEquipo"/> (the
    ''' biped slots of each piece, and its armatures' geometry, <paramref name="geometria"/>, which the app's own «extended underarmor» rule reads); the
    ''' pieces with no armature are not drawn.</summary>
    Public Function Dibujadas(puestas As IList(Of Pieza), geometria As Func(Of Pieza, UInteger), adentro As Boolean) As List(Of Pieza)
        Dim items = puestas.Where(Function(p) p.TieneArma).Select(Function(p, i) New EquipResolver.EquipItem With {.ArmoFormID = p.FormID, .EquipMask = p.Mascara,
                                                                                                                    .GeometryMask = geometria(p), .Order = i, .Tag = p}).ToList()
        Dim res = EquipResolver.Resolve(items, OpcionesDeEquipo(adentro))
        Return res.Winners.OrderBy(Function(x) x.Order).Select(Function(x) DirectCast(x.Tag, Pieza)).ToList()
    End Function

    Private Function SinRepetir(l As IList(Of Pieza)) As List(Of Pieza)
        Dim visto As New HashSet(Of String)
        Return If(l, New List(Of Pieza)).Where(Function(p) visto.Add(p.Clave())).ToList()
    End Function

    ' ---- from the records ----

    Private ReadOnly _marcos As New ConditionalWeakTable(Of PluginManager, List(Of UInteger))()

    ''' <summary>The game's ARMO with isPowerArmorFrame (<paramref name="kwMarco"/>, on the winning record) in the order of their FIRST definition,
    ''' plugin by plugin of the load order: the engine's list of ARMO adds a form only when it is new (0x1402EB64D..658 -> 0x1402DF4E0,
    ''' 0x1402DF826..86C). Installed: BOS, Raider, Wastelander, AtomCat, Ingram, Vault.</summary>
    Public Function MarcosDelJuego(pm As PluginManager, kwMarco As UInteger) As List(Of UInteger)
        Return _marcos.GetValue(pm, Function(p As PluginManager)
                                        Dim orden As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
                                        For i = 0 To p.Plugins.Count - 1
                                            If Not orden.ContainsKey(p.Plugins(i).FileName) Then orden(p.Plugins(i).FileName) = i
                                        Next
                                        ' the first version of each FormID: the plugin that defines it (its master index: the top byte)
                                        Dim primera As New Dictionary(Of UInteger, (Pos As Integer, Ix As Integer))
                                        Dim ix = 0
                                        For Each r In p.GetRecordsOfType("ARMO")
                                            ix += 1
                                            Dim pos As Integer = Integer.MaxValue
                                            If r Is Nothing OrElse Not orden.TryGetValue(r.SourcePluginName, pos) Then Continue For
                                            Dim ya As (Pos As Integer, Ix As Integer) = Nothing
                                            If Not primera.TryGetValue(r.Header.FormID, ya) OrElse pos < ya.Pos Then primera(r.Header.FormID) = (pos, ix)
                                        Next
                                        Dim r2 As New List(Of UInteger)
                                        For Each kv In primera.OrderBy(Function(x) x.Value.Pos).ThenBy(Function(x) x.Value.Ix)
                                            Dim a = ArmoDe(p, kv.Key)
                                            If KeywordsDe(a).Contains(kwMarco) Then r2.Add(kv.Key)
                                        Next
                                        Return r2
                                    End Function)
    End Function

    Private Function ArmoDe(pm As PluginManager, fid As UInteger) As Canon.IArmo
        Dim rec = pm.GetRecord(fid)
        If rec Is Nothing OrElse rec.Header.Signature <> "ARMO" Then Return Nothing
        Return Canon.CanonHerencia.ArmoEfectivo(fid, Function(f As UInteger) As Canon.IArmo
                                                         Dim r = pm.GetRecord(f)
                                                         If r Is Nothing OrElse r.Header.Signature <> "ARMO" Then Return Nothing
                                                         Return Canon.CanonRecords.Armo(r, pm)
                                                     End Function)
    End Function

    ''' <summary>A piece from an ARMO record: its BOD2 mask, its keywords (the effective record's KWDA) and whether one of its armatures is for the
    ''' base race <paramref name="raza"/> with its Armor Race chain <paramref name="razasDeLaArmadura"/> (which ARMA counts is the base race's, re.md
    ''' §4, 0x1405237FD -> 0x140523809), by the one rule of EquipResolver (ArmaMatchesRace).</summary>
    Public Function PiezaDeArmo(pm As PluginManager, fid As UInteger, raza As UInteger, razasDeLaArmadura As ICollection(Of UInteger)) As Pieza
        Dim a = ArmoDe(pm, fid)
        If a Is Nothing Then Return Nothing
        Dim tiene = False
        For Each armaFid In a.ComplementosDe()
            Dim recA = pm.GetRecord(armaFid)
            If recA Is Nothing OrElse recA.Header.Signature <> "ARMA" Then Continue For
            Dim arma = Canon.CanonRecords.Arma(recA, pm)
            If arma IsNot Nothing AndAlso EquipResolver.ArmaMatchesRace(arma, raza, razasDeLaArmadura) Then tiene = True : Exit For
        Next
        Dim rec = pm.GetRecord(fid)
        Return New Pieza(If(rec?.EditorID, fid.ToString("X8")), fid, a.SlotMaskDe(), KeywordsDe(a), tiene)
    End Function

    ''' <summary>The keywords of an ARMO view (its KWDA).</summary>
    Public Function KeywordsDe(a As Canon.IArmo) As List(Of UInteger)
        If a Is Nothing OrElse a.Keywords Is Nothing Then Return New List(Of UInteger)
        Return a.Keywords.Select(Function(k) k.Keyword).ToList()
    End Function

    ''' <summary>Whether an ARMO is a power armor piece: its keywords carry PowerArmorArmorKeyword_DO's (0x140374870).</summary>
    Public Function EsDeServoarmadura(armo As Canon.IArmo, kwArmadura As UInteger) As Boolean
        Return kwArmadura <> 0UI AndAlso KeywordsDe(armo).Contains(kwArmadura)
    End Function

    ''' <summary>The items of a FURN's CNTO, in order (the entry equips them in the order of the stand's CNTO, 0x14098A339..38B -> 0x14098FC20).</summary>
    Public Function ElementosDelMueble(pm As PluginManager, furn As UInteger) As List(Of UInteger)
        Dim r As New List(Of UInteger)
        Dim rec = pm.GetRecord(furn)
        If rec Is Nothing OrElse rec.Header.Signature <> "FURN" Then Return r
        For Each s In rec.GetSubrecords("CNTO")
            If s.Data Is Nothing OrElse s.Data.Length < 4 Then Continue For
            Dim f = pm.ResolveReferencedFormID(rec.SourcePluginName, BitConverter.ToUInt32(s.Data, 0))
            If f <> 0UI Then r.Add(f)
        Next
        Return r
    End Function

    Private ReadOnly _muebles As New ConditionalWeakTable(Of PluginManager, List(Of UInteger))()

    ''' <summary>The stands the user can choose (decision of 18-dec, §8.2): every FURN with an ARMO ArmorTypePower in its CNTO, directly or in a
    ''' leveled list it names (sv-04: «muebles con algún ARMO ArmorTypePower en su contenido», not the stand's own keyword). By FormID.</summary>
    Public Function MueblesConPlacas(pm As PluginManager, kwArmadura As UInteger) As List(Of UInteger)
        Return _muebles.GetValue(pm, Function(p As PluginManager)
                                         Dim r As New List(Of UInteger)
                                         For Each rec In p.GetRecordsOfType("FURN")
                                             Dim f = rec.Header.FormID
                                             If r.Contains(f) OrElse p.GetRecord(f) IsNot rec Then Continue For
                                             If ElementosDelMueble(p, f).Any(Function(x) TieneArmaduraAdentro(p, x, kwArmadura, New HashSet(Of UInteger))) Then r.Add(f)
                                         Next
                                         r.Sort()
                                         Return r
                                     End Function)
    End Function

    Private Function TieneArmaduraAdentro(pm As PluginManager, fid As UInteger, kw As UInteger, vistos As HashSet(Of UInteger)) As Boolean
        If Not vistos.Add(fid) Then Return False
        Dim rec = pm.GetRecord(fid)
        If rec Is Nothing Then Return False
        If rec.Header.Signature = "ARMO" Then Return EsDeServoarmadura(ArmoDe(pm, fid), kw)
        If rec.Header.Signature <> "LVLI" Then Return False
        For Each s In rec.GetSubrecords("LVLO")
            If s.Data Is Nothing OrElse s.Data.Length < 8 Then Continue For
            Dim f = pm.ResolveReferencedFormID(rec.SourcePluginName, BitConverter.ToUInt32(s.Data, 4))
            If f <> 0UI AndAlso TieneArmaduraAdentro(pm, f, kw, vistos) Then Return True
        Next
        Return False
    End Function

End Module

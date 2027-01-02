Option Strict On
Option Explicit On

''' <summary>pre-S7 paso 7d (rv-75; propuesta §2.10.13 «El AddonIndex de la ropa puesta»; pre_s7\out\r4_rv75_rv81.md §1.4-§1.5, §1.10;
''' C:\RE-Tooling\docs\pre_s7_s7\re\paso7d): THE RANK OF AN INCLUDED OMOD - the byte +5 of its entry in the instance's list of mods
''' (extra 0x35), written by 0x1402506E0 (0x140250E70..8C) with 0x140434870 for EVERY entry of the list, in the list's order, after the
''' «Don't Use All» draws of phase 1 (0x140250884) and the phase-2 filter. The rank is the r9b the applier hands the property handlers of
''' that OMOD (0x140463CDE, 0x140463D04..08; the combination's own properties and its mothers' take 1, 0x140463981): the AddonIndex reads
''' it (InstancePropertyLaw.OpEntera), and the color remapping index (OpFloat).
''' <para>The five iLootJoy* Settings: the winning GMST of the load order, else the exe's .data value (AjustesDelJuego, the one seat).</para>
''' <para>The context the law reads is the instance's (<see cref="ContextoDelExtra"/>): the selector's one with the combination chain's
''' fallbacks of 0x1402474C0.</para></summary>
Public Module OmodRankLaw

    ''' <summary>The five Settings 0x140434870 reads (0x1404348C6..8F9, 0x1404349A6..9BA): the winning GMST, else the exe's value.</summary>
    Public NotInheritable Class Ajustes
        ''' <summary>iLootJoyLvlsPerTierScaledOffset (0x142EE05A8, exe 0).</summary>
        Public ReadOnly DesplazamientoPorGrado As Integer
        ''' <summary>iLootJoyMaxRankDefault (0x142EE05F0, exe 4; Fallout4.esm GMST 14AAC1 = 1).</summary>
        Public ReadOnly MaxRangoPorDefecto As Integer
        ''' <summary>iLootJoyLevelsPerTier (0x142EE0590, exe 5; Fallout4.esm GMST 129FD2 = 4).</summary>
        Public ReadOnly NivelesPorGrado As Integer
        ''' <summary>iLootJoyStandardTiersAllowedBelow (0x142EE05C0, exe 10).</summary>
        Public ReadOnly GradosAbajoComun As Integer
        ''' <summary>iLootJoyEpicTiersAllowedBelow (0x142EE05D8, exe 0; Fallout4.esm GMST 0CF7A0 = 2).</summary>
        Public ReadOnly GradosAbajoEpico As Integer
        Public Sub New(desplazamiento As Integer, maxDefecto As Integer, nivelesPorGrado As Integer, abajoComun As Integer, abajoEpico As Integer)
            DesplazamientoPorGrado = desplazamiento : MaxRangoPorDefecto = maxDefecto : Me.NivelesPorGrado = nivelesPorGrado
            GradosAbajoComun = abajoComun : GradosAbajoEpico = abajoEpico
        End Sub
    End Class

    ''' <summary>The Settings of the load order of <paramref name="pm"/>.</summary>
    Public Function AjustesDe(pm As PluginManager) As Ajustes
        Return New Ajustes(AjustesDelJuego.SettingEntero(pm, "iLootJoyLvlsPerTierScaledOffset", 0),
                           AjustesDelJuego.SettingEntero(pm, "iLootJoyMaxRankDefault", 4),
                           AjustesDelJuego.SettingEntero(pm, "iLootJoyLevelsPerTier", 5),
                           AjustesDelJuego.SettingEntero(pm, "iLootJoyStandardTiersAllowedBelow", 10),
                           AjustesDelJuego.SettingEntero(pm, "iLootJoyEpicTiersAllowedBelow", 0))
    End Function

    ''' <summary>The context of the instance's extra 0x35 as 0x140434870 reads it ([r8]): the level (dword +0), the «Min Level For Ranks»
    ''' (byte +4), the «Alt Levels Per Tier» (byte +5) and the epic flag (r9b).</summary>
    Public Structure ContextoDelRango
        Public Nivel As UInteger
        Public MinNivelParaRangos As Byte
        Public NivelesPorGradoAlternativo As Byte
        Public Epica As Boolean
    End Structure

    ''' <summary>0x1402474C0: the context the instance of combination <paramref name="indice"/> carries.
    ''' <list type="bullet">
    ''' <item>It starts as the selector's (0x140247543..54F, 0x140316BF0 copies level, +4, +5, +6 and the keywords): the level of a context
    ''' of the leveled-list law; +4 and +5 are 0 on every path the app models - the calculation creates its context zeroed
    ''' (0x140317685..68F: [rbp-0x29] dword 0, word [rbp-0x25] 0) and only copies it down and back (0x140319B00, 0x14031963B..646).</item>
    ''' <item>Then the chain, the combination first and its mother, grandmother... (0x1402475D4..664, 0x140254210): while the level is 0 and
    ''' a link has Level Min or Level Max ([comb+0x32] / [comb+0x33], OBTS bytes +8 / +10, 0x1402544B3..BC), the level becomes
    ''' ((max + min) &gt;&gt; 1) + min (0x1402475DA..5F5); while +4 is 0 it takes the link's [comb+0x35], while +5 is 0 its [comb+0x36]
    ''' (0x1402475F8..60F) - the OBTS «Min Level For Ranks» / «Alt Levels Per Tier», loaded only from form version 0x5B (0x140253E03..E22
    ''' -&gt; 0x1402544C7..D2), else 0.</item>
    ''' <item>The epic flag: the context's chance of EpicLootEpicKeyword ([0x1430EBF70], DFOB Fallout4.esm:05F42E) is not 0
    ''' (0x140250DB8..DCF, 0x140316DA0); a null keyword gives false.</item>
    ''' </list></summary>
    Public Function ContextoDelExtra(combos As IReadOnlyList(Of Canon.IBloque_Combinations), indice As Integer, versionDelForm As UShort,
                                     contexto As ObjectTemplateSelectorLaw.Contexto, pm As PluginManager) As ContextoDelRango
        Dim r As New ContextoDelRango With {.Nivel = If(contexto Is Nothing, 0UI, contexto.Nivel)}
        For Each ci In ObjectTemplateResolver.CadenaDeCombinaciones(combos, indice)
            Dim cb = combos(ci)
            If cb Is Nothing Then Continue For
            If r.Nivel = 0UI Then
                Dim mn = CUInt(cb.ObjectModTemplateItemLevelMin), mx = CUInt(cb.ObjectModTemplateItemLevelMax)
                If mn <> 0UI OrElse mx <> 0UI Then r.Nivel = ((mx + mn) >> 1) + mn
            End If
            If r.MinNivelParaRangos = 0 AndAlso versionDelForm >= &H5BUS Then r.MinNivelParaRangos = cb.ObjectModTemplateItemMinLevelForRanks
            If r.NivelesPorGradoAlternativo = 0 AndAlso versionDelForm >= &H5BUS Then r.NivelesPorGradoAlternativo = cb.ObjectModTemplateItemAltLevelsPerTier
        Next
        Dim kwEpica = AjustesDelJuego.ObjetoPorDefecto(pm, "EpicLootEpicKeyword", "KYWD")   ' registered as a KYWD at 0x14006A64B..65C
        r.Epica = kwEpica <> 0UI AndAlso contexto IsNot Nothing AndAlso contexto.ChanceDe(kwEpica, pm) <> 0
        Return r
    End Function

    ''' <summary>0x140434870, entire: the rank of the included OMOD <paramref name="omod"/> of a form that has the OBJT component
    ''' (<paramref name="tieneObjt"/>; ARMO and NPC_ always: their component getters give [form+0x30], 0x140460973..97F and
    ''' 0x14066018A..195 -&gt; 0x140262540; the getters are registered per form type by 0x140310980, 0x14007EF30 / 0x14008BAE0).
    ''' <list type="number">
    ''' <item>A Mod Collection (form flag 0x80, [omod+0x10] bit 7): 1 (0x14043487F..891).</item>
    ''' <item>r10 = the context's level; with OBJT and +4 &lt;&gt; 0: level &lt; +4 gives 1, else r10 -= +4 (0x140434897..8C3).</item>
    ''' <item>The offset = [omod+0xC4] «Level Tier Scaled Offset» (DATA, form version &gt;= 0x6B, 0x140433E13..E23 -&gt; 0x140433132..13B),
    ''' 0 -&gt; iLootJoyLvlsPerTierScaledOffset; levels per tier = +5, 0 -&gt; iLootJoyLevelsPerTier; max = [omod+0xC3] «Max Rank» (DATA, form
    ''' version &gt;= 0x5A, 0x140433E00..E10 -&gt; 0x140433128..12C), 0 -&gt; iLootJoyMaxRankDefault (0x1404348C6..8F9; bytes but the levels per
    ''' tier, a dword).</item>
    ''' <item>The largest r &lt;= max whose required level does not exceed r10 (0x140434906..995): required(r) = (r &gt; 1 ? (r - 1) * levels
    ''' per tier : 0) + sum over c = r down to 3 of (c - 2) * offset, in 32-bit words.</item>
    ''' <item>cl = max(r, 1); below = the epic or the standard tiers allowed below (bytes); r8 = min(below, cl) (0x140434997..9BF).</item>
    ''' <item>r8 = 0 or cl = 0: 1; else rank = max(1, (0x14165B460(cl - r8, cl) + 1) &amp; 0xFF) (0x1404349C3..9E2): <paramref name="sorteo"/>
    ''' is the game's RangoConSigno (GeneradorDelJuego.RangoConSigno).</item>
    ''' </list></summary>
    Public Function Rango(omod As Canon.IOmod, versionDeLaOmod As UShort, ctx As ContextoDelRango, tieneObjt As Boolean, aj As Ajustes,
                          sorteo As Func(Of Integer, Integer, Integer)) As Byte
        If omod Is Nothing Then Return 1
        Return RangoDeLosDatos(omod.ModCollection, If(versionDeLaOmod >= &H5AUS, omod.DataMaxRank, CByte(0)),
                               If(versionDeLaOmod >= &H6BUS, omod.DataLevelTierScaledOffset, CByte(0)), ctx, tieneObjt, aj, sorteo)
    End Function

    ''' <summary>The same law on the raw inputs (ParityGate object-template-law [addon-ley] runs the oracle's cases through it).</summary>
    Public Function RangoDeLosDatos(coleccion As Boolean, maxRango As Byte, desplazamiento As Byte, ctx As ContextoDelRango, tieneObjt As Boolean,
                                    aj As Ajustes, sorteo As Func(Of Integer, Integer, Integer)) As Byte
        If coleccion Then Return 1
        Dim r10 = ctx.Nivel
        If tieneObjt Then
            Dim cl0 = CUInt(ctx.MinNivelParaRangos)
            If cl0 <> 0UI Then
                If r10 < cl0 Then Return 1
                r10 = r10 - cl0
            End If
        End If
        Dim r11 = If(desplazamiento <> 0, CUInt(desplazamiento), CUInt(aj.DesplazamientoPorGrado And &HFF))
        Dim ebx = If(ctx.NivelesPorGradoAlternativo <> 0, CUInt(ctx.NivelesPorGradoAlternativo), CUInt(CLng(aj.NivelesPorGrado) And &HFFFFFFFFL))
        Dim r8 = If(maxRango <> 0, CUInt(maxRango), CUInt(aj.MaxRangoPorDefecto And &HFF))
        Dim requerido = Function(r As UInteger) As UInteger
                            Dim e As ULong = If(r > 1UI, (CULng(r - 1UI) * ebx) And &HFFFFFFFFUL, 0UL)
                            If r > 2UI Then
                                Dim c = r
                                Do
                                    e = (e + CULng(c - 2UI) * r11) And &HFFFFFFFFUL
                                    c = (c - 1UI) And &HFFUI
                                Loop While c > 2UI
                            End If
                            Return CUInt(e)
                        End Function
        If r8 <> 0UI AndAlso requerido(r8) > r10 Then
            Do
                If r8 = 0UI Then Exit Do
                r8 = (r8 - 1UI) And &HFFUI
                If Not requerido(r8) > r10 Then Exit Do
            Loop
        End If
        Dim cl = If(r8 > 1UI, r8, 1UI)
        Dim abajo = CUInt(If(ctx.Epica, aj.GradosAbajoEpico, aj.GradosAbajoComun) And &HFF)
        r8 = If(abajo < cl, abajo, cl)
        If r8 = 0UI OrElse cl = 0UI Then Return 1
        Dim v = CInt((CLng(sorteo(CInt(cl - r8), CInt(cl))) + 1L) And &HFFL)
        Return CByte(If(v > 1, v, 1))
    End Function

End Module

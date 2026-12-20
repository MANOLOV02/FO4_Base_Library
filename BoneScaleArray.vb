Option Strict On
Option Explicit On

Imports System.Numerics
Imports FO4_Base_Library.Canon.CanonInterpretacion

''' <summary>pre-S7 paso 11 (F1-H4, unidad 1; propuesta_pre_s7.md §2.10.5; decisiones del usuario del 3-dic: A2 de peso «como el juego», B3 + B'1,
''' A'1, A''): EL ARREGLO POR HUESO DE UNA SKIN de Fallout 4, el constructor <c>0x140652550(skin, mapaPeso, mapaSculpt, nnam)</c> transcripto,
''' una sola sede. Es lo que el setter <c>0x1416D8570</c> deja en <c>[skin+0x50]</c> y lee la paleta <c>0x14182E190</c>
''' (<c>EngineCompositor.PaletteFo4</c>, su entrada de escala).
''' <list type="bullet">
''' <item>Sin huesos, o con el puntero del mapa de peso nulo: la skin queda SIN arreglo (<c>0x140652572..57D</c> -&gt; <c>0x140652850..863</c>, el
''' setter con (NULL, 0): <c>0x1416D85F3..62C</c>), aunque haya NNAM o sculpt. Un mapa de peso presente sin tabla no aporta, pero no corta.</item>
''' <item>Por hueso (s0, s1, s2) = (0, 1, 1) (<c>0x1406525FB..607</c>); un nombre vacio lo deja asi (<c>0x1406526B5..6C1</c>).</item>
''' <item>El mapa de peso trae el hueso: (X, Y, Z) del mapa (<c>0x14065272B..736</c>).</item>
''' <item>El hueso es <c>Neck</c> (<c>[0x1431F1410]</c>) y la NNAM no es nula: s1 = s1 + nnam.Y, s2 = s2 + nnam.Z, s0 = 1 (<c>0x140652740..757</c>;
''' nnam.X no se lee; una NNAM (0, 0, 0) igual pone s0 = 1).</item>
''' <item>El mapa de sculpt trae el hueso: s1 = s1 + dY, s2 = s2 + dZ, s0 = 1 (<c>0x1406527B2..7BC</c>; la X del sculpt nunca se lee).</item>
''' <item>Las sumas son <c>addss</c> float32, en ese orden. El cuarto float por hueso no lo escribe nadie (12 bytes por hueso) y la paleta no lo
''' usa: no se guarda.</item>
''' <item>Los nombres se comparan por identidad del BSFixedString, internado sin distinguir mayusculas en el modo normal del pool (hash con
''' <c>tolower</c> <c>0x14167DD20</c>, busqueda con <c>_stricmp</c> <c>0x14167DAE0</c>): <c>StringComparer.OrdinalIgnoreCase</c>, el
''' <c>_stricmp</c> del locale «C» del juego (todos los nombres de hueso del corpus son ASCII; propuesta §2.10.5).</item>
''' </list>
''' Gate: ParityGate <c>bone-scale-array</c> [bsa-ctor], contra los bits del exe que exporta <c>oraculos\exportar_bsa.py</c> (el oraculo rv-35,
''' <c>pre_s7\scripts\emu_bsa.py</c>: 20.000 skins, 402.174 huesos).</summary>
Public Module BoneScaleArray

    ''' <summary>La entrada de un hueso en el arreglo: (s0, s1, s2). La paleta usa bs · (s0, s1, s2) sólo con 0,5 &lt; s0 (<see cref="LaPaletaAplicaLaEscala"/>).</summary>
    Public Structure EntradaDeEscala
        Public S0 As Single, S1 As Single, S2 As Single
    End Structure

    ''' <summary>La compuerta de la paleta de skin de Fallout 4 sobre la entrada de un hueso: la escala del arreglo se aplica sólo si
    ''' 0,5 &lt; s0 (juego <c>0x14182E3CD..422</c>: <c>cmpltps</c> contra 0,5 de <c>.rdata 0x142486120</c> y la mezcla por máscara; la paleta del
    ''' bake del CK <c>0x142B76F40</c> es la misma, emu_pal 20.000 / 20.000). Con s0 NaN la comparación da falso. Sede única: la usan la paleta
    ''' (<c>EngineCompositor.PaletteFo4</c>) y el horneado del peso (<c>FaceGenBuildPipeline</c>, hasta F1-5).</summary>
    Public Function LaPaletaAplicaLaEscala(s0 As Single) As Boolean
        Return 0.5F < s0
    End Function

    ' ---------------------------------------------------------------------------------------------------------------------------------------
    ' El mapa de peso del actor (revisor del paso 11, rev11-01; re\paso11\mwgt_cero.md §1.2, §4, §5 y §6)
    ' ---------------------------------------------------------------------------------------------------------------------------------------

    ' Las constantes del pase, leidas de la imagen (Fallout4.exe ts 0x6A727FCC): K del triangulo (0x140651B7F..BFF) y la media (0x140664BD3..CB8).
    Private ReadOnly RaizDeTresMedios As Single = BitConverter.Int32BitsToSingle(&H3F5DB3D7)     ' .rdata 0x1424D7284
    Private ReadOnly UnoSobreRaizDeTres As Single = BitConverter.Int32BitsToSingle(&H3F13CD3A)   ' .rdata 0x1424D7280
    Private ReadOnly DosSobreRaizDeTres As Single = BitConverter.Int32BitsToSingle(&H3F93CD3A)   ' .rdata 0x1424D728C
    Private ReadOnly UnTercio As Single = BitConverter.Int32BitsToSingle(&H3EAAAAAB)            ' .rdata 0x1424D727C (la media por multiplicacion)
    Private Const Medio As Single = 0.5F                                                         ' .rdata 0x142929448
    Private Const Uno As Single = 1.0F                                                           ' .data 0x142F4C470 / 474 / 478

    ''' <summary>La tabla hueso -&gt; region del MRSV que arma <c>0x14065E070</c> en el mapa global <c>0x142F09618</c> (48 altas, en el orden del
    ''' codigo; extraida de la imagen por <c>re\paso11\rev11\tabla_regiones_mrsv.py</c>: 0 = Head, 1 = Upper Torso, 2 = Arms, 3 = Lower Torso,
    ''' 4 = Legs). La clave es el BSFixedString (identidad del pool, sin caja).</summary>
    Private ReadOnly RegionDelMrsv As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase) From {
        {"Head_skin", 0}, {"Face_skin", 0}, {"Neck1_skin", 0},
        {"Neck_skin", 1}, {"chest_skin", 1}, {"LBreast_skin", 1}, {"RBreast_skin", 1},
        {"Chest_Rear_Skin", 1}, {"Chest_Upper_Skin", 1}, {"Neck_Low_skin", 1},
        {"Spine2_skin", 1}, {"UpperBelly_skin", 1}, {"Spine2_Rear_skin", 1},
        {"Spine1_skin", 3}, {"Belly_skin", 3}, {"Spine1_Rear_skin", 3},
        {"LArm_ForeArm3_skin", 2}, {"LArm_ForeArm2_skin", 2}, {"LArm_ForeArm1_skin", 2},
        {"LArm_UpperTwist2_skin", 2}, {"LArm_UpperFat_skin", 2}, {"LArm_UpperTwist1_skin", 2},
        {"LArm_UpperArm_skin", 2}, {"LArm_CollarBone_skin", 2}, {"LArm_ShoulderFat_skin", 2},
        {"RArm_ForeArm3_skin", 2}, {"RArm_ForeArm2_skin", 2}, {"RArm_ForeArm1_skin", 2},
        {"RArm_UpperTwist2_skin", 2}, {"RArm_UpperFat_skin", 2}, {"RArm_UpperTwist1_skin", 2},
        {"RArm_UpperArm_skin", 2}, {"RArm_CollarBone_skin", 2}, {"RArm_ShoulderFat_skin", 2},
        {"LLeg_Calf_skin", 4}, {"LLeg_Calf_Low_skin", 4}, {"LLeg_Thigh_skin", 4},
        {"LLeg_Thigh_Low_skin", 4}, {"LLeg_Thigh_Fat_skin", 4},
        {"RLeg_Calf_skin", 4}, {"RLeg_Calf_Low_skin", 4}, {"RLeg_Thigh_skin", 4},
        {"RLeg_Thigh_Low_skin", 4}, {"RLeg_Thigh_Fat_skin", 4},
        {"Pelvis_skin", 4}, {"RButtFat_skin", 4}, {"LButtFat_skin", 4}, {"Pelvis_Rear_skin", 4}
    }

    ''' <summary>pre-S7 paso 11 (F1-H4 unidad 3; decision del usuario del 3-dic «A2 de peso» como el juego; revisor ronda 11, rev11-01): EL MAPA
    ''' DE PESO de un actor de Fallout 4, por nombre de hueso: lo que el pase arma en <c>0x140651AC0</c> y le pasa al constructor del arreglo de
    ''' cada skin (<see cref="Construir"/>, <c>0x14065272B..736</c>). Sede unica: la vista (<c>NpcMorphPoseResolver.MapaDePesoDelActor</c>), el
    ''' horneado y el gate.
    ''' <list type="number">
    ''' <item>La Bone Data de PESO del sexo (<c>0x140651C09..17</c> -&gt; <c>0x14068B240</c>): las filas BSMS de los bloques con BSMP = el sexo, en el
    ''' orden del record, insertadas por nombre (<c>0x140691410</c>: un nombre repetido pisa el valor, <c>0x140691487</c> -&gt; <c>0x140691580</c>).
    ''' La mujer sin filas de peso propias toma las del hombre (<c>0x14068B245..260</c>: la estructura del sexo 1 nula o con la tabla vacia); sin
    ''' ninguna, no hay mapa (<c>0x140651C2E</c> -&gt; <c>0x140651DF2</c>: aca, el mapa vacio, A'').</item>
    ''' <item>Las filas de RANGO (MRSV), las de los bloques con BMMP = el sexo crudo, SIN caer a las del hombre (<c>0x14068F100</c>; insercion
    ''' <c>0x140691250</c>: el nombre repetido pisa, <c>0x1406912C7</c> -&gt; <c>0x1406913C0</c>).</item>
    ''' <item>Entran los huesos con fila de peso cuyo nombre termina en «_skin» (largo &gt; 5, <c>_stricmp</c> ASCII: <c>0x140651C90..CC0</c> /
    ''' <c>0x140664E3C..E6C</c>); un hueso con fila de rango y sin la de peso no entra (<c>0x140665CD0</c> / <c>0x140664E97..EF7</c>). El exe
    ''' recorre los nodos del 3D del actor (el arbol aplanado <c>[+0x140]</c>, o el grafo por <c>0x140663D80</c>) y busca la fila por el nombre
    ''' del nodo: el mapa por nombre de la fila da la misma entrada para todo hueso de skin que es nodo del 3D (lo unico que el constructor
    ''' pregunta); en el corpus, las 234 filas de peso de todas las razas son nodos del esqueleto de su raza
    ''' (<c>out\paso11\rev11\censo_mapa_peso_rev11.txt</c>, A).</item>
    ''' <item>K = (√3/2 − ‖(wm·0,5 + wf − 0,5, (wf + wt)·√3/2 − 1/√3)‖)·2/√3 con las constantes de la imagen (<c>0x140651B7F..BFF</c>).</item>
    ''' <item>Por eje a (<c>0x140664B80..CB8</c>): s_a = ((musc_a·wm + thin_a·wt) + fat_a·wf) − (((thin_a + musc_a) + fat_a)·⅓ − 1)·K, float32,
    ''' la media por multiplicacion (<c>3EAAAAAB</c>).</item>
    ''' <item>Con fila de rango (<c>0x140664CBD..DED</c>): v = el MRSV de la region del hueso POR SU NOMBRE (la tabla <see cref="RegionDelMrsv"/>
    ''' de <c>0x14065E070</c>; sin region, region 5 o sin MRSV, v = 0) como lo deja la carga (<see cref="MrsvDeLaCarga"/>); Y += |v|·(v ≥ 0 ?
    ''' maxY : minY), Z += |v|·(v ≥ 0 ? maxZ : minZ). Sin clamp ni guarda de cero.</item>
    ''' <item>Un hueso que da exactamente (1, 1, 1) NO entra (<c>0x140651D20..D48</c> / <c>0x140664F0D..F37</c>: <c>ucomiss</c> / <c>jne</c>, un
    ''' NaN cuenta como 1).</item>
    ''' </list>
    ''' Con MWGT (0, 0, 0) el mapa sale con X = 0 en cada hueso (todas las filas de peso del corpus tienen X = 1 en los tres arquetipos) y la
    ''' paleta no aplica ninguno (<see cref="LaPaletaAplicaLaEscala"/>): asi es el motor (mwgt_cero.md §0). Gate: ParityGate
    ''' <c>bone-scale-array</c> [bsa-peso], contra <c>0x140651AC0</c> bajo unicorn (<c>oraculos\exportar_mapa_peso.py</c>).</summary>
    ''' <param name="raza">La raza del actor (Nothing: el mapa vacio).</param>
    ''' <param name="esMujer">El sexo crudo (<c>0x1406448B0</c>; en la app <c>state.IsFemale</c>).</param>
    ''' <param name="wt">El peso Thin que el pase lee (NPC+0x278).</param>
    ''' <param name="wm">El peso Muscular (NPC+0x27C).</param>
    ''' <param name="wf">El peso Fat (NPC+0x280).</param>
    ''' <param name="mrsv">Los valores de region del cuerpo del record (MRSV, crudos; Nothing o vacio sin el subregistro).</param>
    Public Function MapaDePeso(raza As Canon.RaceFO4, esMujer As Boolean, wt As Single, wm As Single, wf As Single,
                               mrsv As IReadOnlyList(Of Single)) As Dictionary(Of String, Vector3)
        Dim mapa As New Dictionary(Of String, Vector3)(StringComparer.OrdinalIgnoreCase)
        If raza Is Nothing Then Return mapa
        Dim sexo As UInteger = If(esMujer, 1UI, 0UI)
        Dim peso = FilasDePeso(raza, sexo)
        If peso.Count = 0 AndAlso esMujer Then peso = FilasDePeso(raza, 0UI)
        If peso.Count = 0 Then Return mapa
        Dim rango = FilasDeRango(raza, sexo)

        Dim tx As Single = (wm * Medio + wf) - Medio
        Dim ty As Single = (wf + wt) * RaizDeTresMedios - UnoSobreRaizDeTres
        Dim k As Single = (RaizDeTresMedios - MathF.Sqrt(ty * ty + tx * tx)) * DosSobreRaizDeTres

        For Each kv In peso
            If Not TerminaEnSkin(kv.Key) Then Continue For
            Dim e = kv.Value
            Dim x = EjeDelPeso(e.ThinX, e.MuscularX, e.FatX, wt, wm, wf, k)
            Dim y = EjeDelPeso(e.ThinY, e.MuscularY, e.FatY, wt, wm, wf, k)
            Dim z = EjeDelPeso(e.ThinZ, e.MuscularZ, e.FatZ, wt, wm, wf, k)
            Dim r As Canon.RaceFO4_BoneRangeModifiers = Nothing
            If rango.TryGetValue(kv.Key, r) Then
                Dim v As Single = 0.0F
                Dim region As Integer
                ' 0x140664D10..D99: la region por el nombre en la tabla global; region 5, sin region o sin el arreglo [npc+0x2D8]: v = 0.
                If RegionDelMrsv.TryGetValue(kv.Key, region) AndAlso region <> 5 AndAlso mrsv IsNot Nothing AndAlso region < mrsv.Count Then
                    v = MrsvDeLaCarga(mrsv(region))
                End If
                Dim av = MathF.Abs(v)                                   ' andps 0x142466610 (0x140664DAC)
                If v >= 0.0F Then                                       ' comiss v, 0 / jae (0x140664D9E..DB3)
                    y = r.RangeMaxY * av + y : z = r.RangeMaxZ * av + z ' +8 / +0xC (0x140664DBB, 0x140664DCD)
                Else
                    y = r.RangeMinY * av + y : z = r.RangeMinZ * av + z ' +0 / +4 (0x140664DB5, 0x140664DC6)
                End If
            End If
            If EsUnoParaElPase(x) AndAlso EsUnoParaElPase(y) AndAlso EsUnoParaElPase(z) Then Continue For
            mapa(kv.Key) = New Vector3(x, y, z)
        Next
        Return mapa
    End Function

    ''' <summary>Un eje de la formula <c>0x140664B70</c>: ((musc·wm + thin·wt) + fat·wf) − (((thin + musc) + fat)·⅓ − 1)·K, en el orden de los
    ''' <c>addss</c> / <c>mulss</c> del exe (<c>0x140664B97..C3B</c> para X; Y y Z igual).</summary>
    Private Function EjeDelPeso(thin As Single, musc As Single, fat As Single, wt As Single, wm As Single, wf As Single, k As Single) As Single
        Dim media As Single = ((thin + musc) + fat) * UnTercio - Uno
        Return ((musc * wm + thin * wt) + fat * wf) - media * k
    End Function

    ''' <summary><c>ucomiss</c> contra 1,0 / <c>jne</c> (<c>0x140651D25..48</c>): igual a 1 o sin orden (NaN).</summary>
    Private Function EsUnoParaElPase(a As Single) As Boolean
        Return a = Uno OrElse Single.IsNaN(a)
    End Function

    ''' <summary>El sufijo «_skin» del pase: largo &gt; 5 (<c>0x140651CA0..CA4</c>) y <c>_stricmp</c> de los ultimos 5 contra «_skin»
    ''' (<c>0x140651CAE..CC0</c>, el locale «C»: solo las letras ASCII cambian de caja).</summary>
    Private Function TerminaEnSkin(n As String) As Boolean
        If n Is Nothing OrElse n.Length <= 5 Then Return False
        Const Sufijo As String = "_skin"
        For i = 0 To 4
            Dim c = n(n.Length - 5 + i)
            If c >= "A"c AndAlso c <= "Z"c Then c = ChrW(AscW(c) + 32)
            If c <> Sufijo(i) Then Return False
        Next
        Return True
    End Function

    ''' <summary>El valor de region del cuerpo como lo deja la carga del NPC_ (<c>0x140650BB0..BD7</c> -&gt; el setter <c>0x14065EC00</c>):
    ''' <c>comiss v, -1</c> / <c>jb</c>: menor que -1 o NaN (sin orden) -&gt; -1 (<c>0x14065EC17..24</c>); si no, <c>minss v, 1</c>
    ''' (<c>0x14065EC26..29</c>); ±0 se guarda como 0 (<c>0x14065EC3B..43</c>, <c>0x14065ECB6</c>).</summary>
    Private Function MrsvDeLaCarga(v As Single) As Single
        If Not (v >= -1.0F) Then Return -1.0F
        Dim c = If(v < Uno, v, Uno)
        Return If(c = 0.0F, 0.0F, c)
    End Function

    ''' <summary>Las filas de peso de la raza para un sexo (los bloques con BSMP = sexo, en el orden del record; el nombre repetido pisa).</summary>
    Private Function FilasDePeso(raza As Canon.RaceFO4, sexo As UInteger) As Dictionary(Of String, Canon.RaceFO4_BoneWeightScales)
        Dim d As New Dictionary(Of String, Canon.RaceFO4_BoneWeightScales)(StringComparer.OrdinalIgnoreCase)
        For Each bd In raza.BoneScaleData
            If Not bd.BoneWeightScaleDataWeightScaleTargetGenderPresente OrElse bd.BoneWeightScaleDataWeightScaleTargetGender <> sexo Then Continue For
            For Each w In bd.BoneWeightScales
                d(If(w.BoneWeightScaleSetName, "")) = w
            Next
        Next
        Return d
    End Function

    ''' <summary>Las filas de rango de la raza para un sexo (los bloques con BMMP = sexo, en el orden del record; el nombre repetido pisa).</summary>
    Private Function FilasDeRango(raza As Canon.RaceFO4, sexo As UInteger) As Dictionary(Of String, Canon.RaceFO4_BoneRangeModifiers)
        Dim d As New Dictionary(Of String, Canon.RaceFO4_BoneRangeModifiers)(StringComparer.OrdinalIgnoreCase)
        For Each bd In raza.BoneScaleData
            If Not bd.BoneRangeModifierDataRangeModifierTargetGenderPresente OrElse bd.BoneRangeModifierDataRangeModifierTargetGender <> sexo Then Continue For
            For Each r In bd.BoneRangeModifiers
                d(If(r.BoneRangeModifierName, "")) = r
            Next
        Next
        Return d
    End Function

    ''' <summary>El arreglo de una skin, o Nothing si el motor la deja sin arreglo.</summary>
    ''' <param name="nombres">El nombre de cada hueso de la skin, en el orden de su lista (Nothing o "" = nombre vacio).</param>
    ''' <param name="mapaPeso">El mapa de peso del actor por nombre de hueso; Nothing = el puntero nulo (sin arreglo); vacio = el mapa sin tabla.
    ''' Su comparador tiene que ser <c>StringComparer.OrdinalIgnoreCase</c> (la identidad del pool).</param>
    ''' <param name="nnam">La NNAM de la raza para la forma (X, Y, Z); Nothing = el puntero nulo.</param>
    ''' <param name="mapaSculpt">El mapa de sculpt del ARMA; Nothing o vacio = sin sculpt. El mismo comparador.</param>
    Public Function Construir(nombres As IReadOnlyList(Of String), mapaPeso As Dictionary(Of String, Vector3), nnam As Vector3?,
                              mapaSculpt As Dictionary(Of String, Vector3)) As EntradaDeEscala()
        ComparadorDelPool(mapaPeso) : ComparadorDelPool(mapaSculpt)
        If nombres Is Nothing OrElse nombres.Count = 0 OrElse mapaPeso Is Nothing Then Return Nothing
        Dim r(nombres.Count - 1) As EntradaDeEscala
        For i = 0 To nombres.Count - 1
            Dim e As New EntradaDeEscala With {.S0 = 0.0F, .S1 = 1.0F, .S2 = 1.0F}
            Dim n = nombres(i)
            If Not String.IsNullOrEmpty(n) Then
                Dim w As Vector3
                If mapaPeso.TryGetValue(n, w) Then e.S0 = w.X : e.S1 = w.Y : e.S2 = w.Z
                If nnam.HasValue AndAlso String.Equals(n, "Neck", StringComparison.OrdinalIgnoreCase) Then
                    e.S1 = e.S1 + nnam.Value.Y
                    e.S2 = e.S2 + nnam.Value.Z
                    e.S0 = 1.0F
                End If
                Dim d As Vector3
                If mapaSculpt IsNot Nothing AndAlso mapaSculpt.TryGetValue(n, d) Then
                    e.S1 = e.S1 + d.Y
                    e.S2 = e.S2 + d.Z
                    e.S0 = 1.0F
                End If
            End If
            r(i) = e
        Next
        Return r
    End Function

    ''' <summary>pre-S7 paso 11 (F1-H4, unidad 5; decisiones del usuario del 3-dic B3 + B'1; RE <c>re\paso11\nnam_ley.md</c>): LA NNAM QUE EL
    ''' PASE DE PESO LE DA A UNA SKIN de un actor de Fallout 4 (<c>0x140651E20</c>, <c>0x140652000..25E</c>), o Nothing cuando el pase la deja
    ''' apagada (el puntero nulo del constructor, <see cref="Construir"/>). Sede unica de la ley; la regla de que geometria la recibe es
    ''' <see cref="BipedScaleTargets.Resolver"/>.
    ''' <list type="number">
    ''' <item>v = la NNAM de la raza para el sexo crudo: los 12 bytes del subregistro (Unknown, X, Y; <c>WbSchemaGen_FO4.vb:2015/:2027</c>) que
    ''' la carga de la raza copia a <c>[raza + sexo*8 + 0x698] + 0x50</c> (<c>0x140688685..708</c>); sin el subregistro, el vector cero que
    ''' pone el ctor de esa estructura (<c>0x1406916C2..E4</c>, <c>[0x143448450]</c>).</item>
    ''' <item>La bandera: alguna componente de v distinta de 0 por <c>ucomiss</c> / <c>jne</c> (ordenada y distinta: un NaN o un -0 cuentan como
    ''' 0); si no, Nothing (<c>0x14065207A..099</c>). Una NNAM (0, 0, 0) no pasa.</item>
    ''' <item>Sin region de cuello del sexo (<c>[estructura + 0x48]</c> nulo: sin tabla de regiones o sin ninguna region con la clave
    ''' IsNeckRegion, <see cref="FacialBoneRegionsFile.NeckRegionId"/>): v tal cual, sin escalar (<c>0x1406520C9..0D0</c> -&gt;
    ''' <c>0x14065225E</c>).</item>
    ''' <item>Con region de cuello: los valores de esa region en el NPC (la FMRI con ese ID; repetida, la ultima: la tabla dispersa
    ''' <c>[npc+0x2E0]</c> guarda los ultimos, <c>0x14065212D..174</c>); si el NPC no la tiene, los Defaults de la region (<c>0x14068D6D0</c>,
    ''' <c>0x14065218E..1B2</c>). posZ = el tercero.</item>
    ''' <item><c>comiss posZ, 0</c> / <c>jbe</c>: posZ &lt;= 0 o NaN apaga la bandera -&gt; Nothing (<c>0x14065220D..218</c>).</item>
    ''' <item>f = FMIN * posZ (<c>0x14065221D..222</c>: FMIN tal cual, 1,0 sin el subregistro, <c>0x140654E20</c>; NO hay regla «&lt;= 0 -&gt; 1»)
    ''' y v = (v0*f, v1*f, v2*f) (<c>0x140652227..251</c>), float32.</item>
    ''' </list>
    ''' El constructor suma v1 y v2 a s1 y s2 del hueso Neck y pone s0 = 1; v0 no lo lee.</summary>
    ''' <param name="npc">El NPC de rasgos, con el preset de LooksMenu ya plegado (sus FMRI / FMRS y su FMIN).</param>
    ''' <param name="raza">La raza del actor.</param>
    ''' <param name="esMujer">El sexo crudo (<c>0x1406448B0</c>; en la app <c>state.IsFemale</c>).</param>
    ''' <param name="regionesDelSexo">La tabla de regiones de la raza para ESE sexo (no la mezclada de los dos), Nothing si la raza no tiene.</param>
    Public Function NnamDelActor(npc As Canon.NpcFO4, raza As Canon.RaceFO4, esMujer As Boolean,
                                 regionesDelSexo As FacialBoneRegionsFile) As Vector3?
        If raza Is Nothing Then Return Nothing
        Dim v As Vector3 = Vector3.Zero
        If esMujer Then
            If raza.FemaleNeckFatAdjustmentsScaleUnknownPresente OrElse raza.FemaleNeckFatAdjustmentsScaleXPresente Then
                v = New Vector3(ComoFloat(raza.FemaleNeckFatAdjustmentsScaleUnknown), raza.FemaleNeckFatAdjustmentsScaleX, raza.FemaleNeckFatAdjustmentsScaleY)
            End If
        ElseIf raza.MaleNeckFatAdjustmentsScaleUnknownPresente OrElse raza.MaleNeckFatAdjustmentsScaleXPresente Then
            v = New Vector3(ComoFloat(raza.MaleNeckFatAdjustmentsScaleUnknown), raza.MaleNeckFatAdjustmentsScaleX, raza.MaleNeckFatAdjustmentsScaleY)
        End If
        If Not (DistintaDeCero(v.X) OrElse DistintaDeCero(v.Y) OrElse DistintaDeCero(v.Z)) Then Return Nothing

        Dim region As FacialBoneRegion = Nothing
        If regionesDelSexo Is Nothing OrElse Not regionesDelSexo.NeckRegionId.HasValue OrElse
           Not regionesDelSexo.Regions.TryGetValue(regionesDelSexo.NeckRegionId.Value, region) OrElse region Is Nothing Then
            Return v
        End If

        Dim posZ As Single = region.DefaultPosition.Z
        If npc IsNot Nothing Then
            For Each fm In npc.FaceMorphs
                If fm.FaceMorphIndex = region.ID Then posZ = fm.ValuesPositionZ
            Next
        End If
        If Not (posZ > 0.0F) Then Return Nothing

        Dim fmin As Single = If(npc Is Nothing, 1.0F, npc.IntensidadDeMorfoFacial())
        Dim f As Single = fmin * posZ
        Return New Vector3(v.X * f, v.Y * f, v.Z * f)
    End Function

    ''' <summary>ucomiss / jne contra 0: ordenada y distinta.</summary>
    Private Function DistintaDeCero(x As Single) As Boolean
        Return Not Single.IsNaN(x) AndAlso x <> 0.0F
    End Function

    ''' <summary>Los 4 bytes del campo Unknown de la NNAM como el float que la carga copia a +0x50.</summary>
    Private Function ComoFloat(b As Byte()) As Single
        If b Is Nothing OrElse b.Length < 4 Then Return 0.0F
        Return BitConverter.ToSingle(b, 0)
    End Function

    Private Sub ComparadorDelPool(m As Dictionary(Of String, Vector3))
        If m IsNot Nothing AndAlso Not ReferenceEquals(m.Comparer, StringComparer.OrdinalIgnoreCase) Then
            Throw New ArgumentException("BoneScaleArray: the map must compare names with StringComparer.OrdinalIgnoreCase (the engine's string pool).")
        End If
    End Sub

End Module

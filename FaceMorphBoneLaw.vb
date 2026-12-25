Option Strict On
Option Explicit On

Imports System.Runtime.Intrinsics
Imports NiflySharp.Structs

''' <summary>pre-S7 FMRS «como el juego» (decision del usuario del 13-dic, pre_s7\decisiones_usuario.md: la escala por filas diag(1+s) y la
''' Euler E = Ry·Rx·Rz del exe, al armar la pose de cara; re\paso10\re_paso10.md §2-§3 y re\paso11 / avance §PAUSA 13-dic): LA LEY DEL HUESO DE
''' CARA DE FALLOUT 4, una sola sede para la vista, el horneado (el CK da los mismos bits: oraculos\exportar_fmrs.py, juego = CK en el lerp, el
''' bloque y la tabla) y la CLI. Lo que el motor hace con los FMRI / FMRS / FMIN de un NPC, en float32 y en su orden:
''' <list type="number">
''' <item>la tabla dispersa de las regiones del NPC (<c>[npc+0x2E0]</c>; la carga de cada FMRI <c>FO4 0x14064FB88..FC8D</c> la inserta con
''' <c>FO4 0x1406676E0</c>), recorrida por ranura (<c>FO4 0x140654BB0</c>): <see cref="OrdenDeLaCarga"/>;</item>
''' <item>por region que trae el hueso, el lerp <c>FO4 0x1403FDC40</c> (<see cref="LerpDeRegion"/>) y la suma <c>FO4 0x1403FD640</c> (<see cref="Sumar"/>);</item>
''' <item>el bloque de <c>FO4 0x14065F600</c>: con las 9 sumas en 0 no toca el hueso (<see cref="ElBloqueLoToca"/>); si no, M_F = la escala por
''' filas <c>0x1417A2740</c> de la Euler <c>FO4 0x1416B90C0</c> (<see cref="MatrizDelHueso"/>) y la traslacion p, que escribe sobre la local del
''' hueso como filas M_F · R_L y T_L + p · R_L (<c>FO4 0x14065F8E7..FAD5</c>): M_F y p son la capa Morph del hueso (la composicion con las capas es
''' la aritmetica de la app, papel (e) de la propuesta §2.4).</item>
''' </list>
''' FMIN (la intensidad) entra tal cual: la carga <c>FO4 0x1406503CE</c> -&gt; <c>FO4 0x140654DC0</c> guarda el valor (1,0 = sin entrada) y la lectura
''' <c>FO4 0x140654E20</c> da 1,0 sin entrada; no hay regla «&lt;= 0 -&gt; 1».
''' Gate: ParityGate <c>fmrs-law</c> contra los bits del exe exportados por <c>C:\RE-Tooling\docs\pre_s7_s7\oraculos\exportar_fmrs.py</c>.
''' Mutante (Debug): <c>fmrs-columnas</c>, la escala por columnas R · diag(1+s) de antes, en <see cref="MatrizDelHueso"/>.</summary>
Public Module FaceMorphBoneLaw

    ''' <summary>Los 9 floats de un hueso como el motor los suma (<c>[rbp-0x49..-0x29]</c> de <c>0x14065F600</c>): la posicion, el giro en
    ''' RADIANES (el lerp convierte por region) y la escala sin el 1.</summary>
    Public Structure NueveFloats
        Public PX As Single, PY As Single, PZ As Single
        Public RX As Single, RY As Single, RZ As Single
        Public SX As Single, SY As Single, SZ As Single
    End Structure

    ''' <summary>El grado a radian del lerp, <c>[0x142466608]</c> = <c>0x3C8EFA35</c> (CK <c>[0x142F9C23C]</c>, el mismo).</summary>
    Private ReadOnly GradoARadian As Single = BitConverter.UInt32BitsToSingle(&H3C8EFA35UI)

    ' =================================================================================================================================
    ' 1. El orden: la tabla dispersa de las regiones del NPC
    ' =================================================================================================================================

    Private Const Libre As Integer = Integer.MinValue   ' [ranura+0x28] = 0: la ranura libre
    Private Const FinDeCadena As Integer = -1           ' [ranura+0x28] = el centinela de la tabla ([tabla+0x18])

    ''' <summary>Las claves (los FMRI) en el orden en que el motor recorre la tabla que arma la CARGA del NPC: una tabla nueva (capacidad 0,
    ''' <c>0x14064FC4C..FC79</c>), una insercion por FMRI en el orden de <paramref name="claves"/> (<c>0x1406676E0</c>; una clave repetida
    ''' conserva su lugar y <c>0x1403FD590</c> copia los valores nuevos: el que llama toma los ultimos), recorrida por ranura de la 0 a la ultima
    ''' (<c>0x140654BB0</c>: las que tienen <c>[+0x28]</c> no nulo).
    ''' <para>⛔ La vista, el horneado y la CLI arman la tabla con ESTA ley sobre el registro sombra, tambien con un preset de LooksMenu (decision
    ''' (A) del coordinador del 13-dic sobre P-GUARDADO, 5-dic: el ESP se guarda con lo que se ve; RENDER == BAKE == lo que el juego carga del ESP
    ''' guardado). Con el preset EN VIVO, F4EE hace <c>Clear()</c> de la tabla que ya tiene el NPC (conserva su capacidad) e inserta en el orden
    ''' strcmp de las claves (<c>CharGenInterface.cpp:399-423</c>, f4se <c>GameTypes.h:1206-1219</c>): con otra capacidad el lugar de cada clave
    ''' cambia, y con el el orden de la suma, que en un hueso con 3 o mas regiones puede cambiar el ultimo bit.</para></summary>
    Public Function OrdenDeLaCarga(claves As IEnumerable(Of UInteger)) As List(Of UInteger)
        Dim t As New TablaDispersa()
        For Each k In claves
            t.Insertar(k)
        Next
        Return t.Recorrido()
    End Function

    ''' <summary>BSTScatterTable de clave de 4 bytes y entrada de 0x30, como la tabla de morfos del NPC: el tamano <c>[+0xC]</c>, las libres
    ''' <c>[+0x10]</c>, el indice de busqueda de libres <c>[+0x14]</c>, las entradas <c>[+0x28]</c> (vistas desde <c>tabla+8</c>, que es lo que
    ''' reciben <c>0x1406676E0</c> y <c>0x140666650</c>).</summary>
    Private NotInheritable Class TablaDispersa
        Private _tam As Integer, _libres As Integer, _libre As Integer
        Private _clave As UInteger() = Nothing
        Private _sig As Integer() = Nothing

        Private Function Hogar(k As UInteger) As Integer
            ' 0x141659290: el CRC32 de la clave (4 bytes en little endian, valor inicial 0) por la mascara tamano - 1 (0x140667720..738).
            Return CInt(BehaviorClipEnumerator.BsCrc32(BitConverter.GetBytes(k)) And CUInt(_tam - 1))
        End Function

        ''' <summary>La proxima ranura libre (0x140667762..79B): con libres en 0, Nothing; si no, el indice baja de a uno con la mascara hasta
        ''' una ranura libre, y las libres bajan una.</summary>
        Private Function ProximaLibre() As Integer?
            If _libres = 0 Then Return Nothing
            Do
                _libre = (_libre - 1) And (_tam - 1)
            Loop Until _sig(_libre) = Libre
            _libres -= 1
            Return _libre
        End Function

        ''' <summary>0x1406676E0: sin entradas, crece y reintenta (0x14066771A -&gt; 0x1406677A3); la ranura hogar libre la toma con el
        ''' centinela (0x1406678C1..909); una clave que ya esta en la cadena del hogar no cambia de lugar (0x140667750 -&gt; 0x1406678B3); sin
        ''' libres, crece y reintenta; si no, <see cref="Colocar"/>.</summary>
        Friend Sub Insertar(k As UInteger)
            Do
                If _clave Is Nothing Then Crecer() : Continue Do
                Dim h = Hogar(k)
                If _sig(h) = Libre Then
                    _clave(h) = k : _sig(h) = FinDeCadena : _libres -= 1
                    Return
                End If
                Dim i = h
                Do
                    If _clave(i) = k Then Return
                    i = _sig(i)
                Loop While i <> FinDeCadena
                Dim f = ProximaLibre()
                If Not f.HasValue Then Crecer() : Continue Do
                Colocar(k, h, f.Value)
                Return
            Loop
        End Sub

        ''' <summary>El hogar ocupado (0x1406677B0..8B1 = la reinsercion del crecimiento 0x1406667CE..8AD): si quien lo ocupa es de ese hogar
        ''' (su CRC cae ahi), la clave nueva va a la libre, enganchada detras del hogar; si no, quien lo ocupa se muda entero (clave, valores y
        ''' siguiente) a la libre, su anterior en la cadena de SU hogar pasa a apuntarla, y la clave nueva queda en el hogar con el centinela.</summary>
        Private Sub Colocar(k As UInteger, h As Integer, f As Integer)
            Dim suHogar = Hogar(_clave(h))
            If suHogar = h Then
                _clave(f) = k : _sig(f) = _sig(h) : _sig(h) = f
            Else
                Dim p = suHogar
                While _sig(p) <> h
                    p = _sig(p)
                End While
                _clave(f) = _clave(h) : _sig(f) = _sig(h) : _sig(p) = f
                _clave(h) = k : _sig(h) = FinDeCadena
            End If
        End Sub

        ''' <summary>0x140666650: el tamano se duplica (8 desde 0), tamano = libres = indice de libres = el nuevo, todas las ranuras libres
        ''' (0x1406666B0..DE), y las entradas viejas se reinsertan en el orden de sus ranuras (0x140666710..8B8): hogar libre, la toma; si no,
        ''' la proxima libre y <see cref="Colocar"/>.</summary>
        Private Sub Crecer()
            Dim viejas = _clave, sigViejas = _sig, tamViejo = _tam
            _tam = If(tamViejo = 0, 8, tamViejo * 2)
            _libres = _tam : _libre = _tam
            _clave = New UInteger(_tam - 1) {}
            _sig = Enumerable.Repeat(Libre, _tam).ToArray()
            If viejas Is Nothing Then Return
            For i = 0 To tamViejo - 1
                If sigViejas(i) = Libre Then Continue For
                Dim k = viejas(i)
                Dim h = Hogar(k)
                If _sig(h) = Libre Then
                    _clave(h) = k : _sig(h) = FinDeCadena : _libres -= 1
                Else
                    Colocar(k, h, ProximaLibre().Value)
                End If
            Next
        End Sub

        Friend Function Recorrido() As List(Of UInteger)
            Dim r As New List(Of UInteger)
            If _clave Is Nothing Then Return r
            For i = 0 To _tam - 1
                If _sig(i) <> Libre Then r.Add(_clave(i))
            Next
            Return r
        End Function
    End Class

    ''' <summary>Las 9 sumas de cada hueso de un NPC, la cadena entera del motor (<c>0x140654BB0</c>, llamada por <c>0x14065F600</c> por hueso):
    ''' las regiones (FMRI y sus 7 valores, en el orden de la lista del record) en el orden de <see cref="OrdenDeLaCarga"/> (una clave repetida:
    ''' sus ultimos valores, <c>0x1403FD590</c>); por region que <paramref name="tabla"/> declara (sin umbral: el motor no salta ninguna) y por
    ''' hueso de ella (<c>"skin_" &amp; Bone</c>, una vez: un hueso repetido en la region toma los extremos del ultimo), <see cref="LerpDeRegion"/> con <paramref name="fmin"/> tal cual y <see cref="Sumar"/>. Un hueso
    ''' que ninguna region trae no aparece; uno con las 9 sumas en 0 aparece y <see cref="ElBloqueLoToca"/> dice que el bloque no lo toca.</summary>
    Public Function HuesosDelNpc(regiones As IEnumerable(Of (Clave As UInteger, Valores As Single())), tabla As FacialBoneRegionsFile,
                                 fmin As Single) As Dictionary(Of String, NueveFloats)
        Dim valores As New Dictionary(Of UInteger, Single())
        Dim claves As New List(Of UInteger)
        For Each r In regiones
            valores(r.Clave) = r.Valores
            claves.Add(r.Clave)
        Next
        Dim orden = OrdenDeLaCarga(claves)
#If DEBUG Then
        ' ParityGate fmrs-law [fmrs-orden] mutante dirigido: la suma en el orden de la lista (sin la tabla del motor).
        If Fo4GBufferConstants.GateMutantOn("fmrs-orden-lista") Then orden = claves.Distinct().ToList()
#End If
        Dim acc As New Dictionary(Of String, NueveFloats)(StringComparer.OrdinalIgnoreCase)
        For Each k In orden
            Dim region As FacialBoneRegion = Nothing
            If Not tabla.Regions.TryGetValue(k, region) Then Continue For
            Dim v = valores(k)
            ' Una entrada por hueso en la region (la carga de la tabla de regiones 0x14068E6D0, BonesA 0x14068E990..A2C: 0x1403FDDD0 no crea
            ' una segunda entrada para un nombre que ya esta - BSFixedString, sin caja - y los minimos y maximos del repetido se escriben
            ' sobre la misma, 0x14068EA30..: gana el ultimo). El orden de los huesos no cambia nada: cada uno suma aparte.
            Dim porHueso As New Dictionary(Of String, FacialBoneEntry)(StringComparer.OrdinalIgnoreCase)
            For Each be In region.Bones
                porHueso("skin_" & be.Bone) = be
            Next
            For Each kv In porHueso
                Dim be = kv.Value
                Dim d = LerpDeRegion(v, Extremo(be.MinimaPosition, be.MinimaRotation, be.MinimaScale),
                                     Extremo(be.MaximaPosition, be.MaximaRotation, be.MaximaScale), fmin)
                Dim previo As NueveFloats
                acc(kv.Key) = Sumar(If(acc.TryGetValue(kv.Key, previo), previo, New NueveFloats()), d)
            Next
        Next
        Return acc
    End Function

    ''' <summary>Los 9 floats del minimo o del maximo de la entrada de un hueso como el motor los guarda (<c>[rcx]</c> / <c>[rcx+0x24]</c> de
    ''' 0x1403FDC40: la posicion, el giro en grados, la escala).</summary>
    Private Function Extremo(posicion As System.Numerics.Vector3, giro As System.Numerics.Vector3, escala As System.Numerics.Vector3) As NueveFloats
        Return New NueveFloats With {.PX = posicion.X, .PY = posicion.Y, .PZ = posicion.Z, .RX = giro.X, .RY = giro.Y, .RZ = giro.Z,
                                     .SX = escala.X, .SY = escala.Y, .SZ = escala.Z}
    End Function

    ' =================================================================================================================================
    ' 2. El lerp por region y la suma
    ' =================================================================================================================================

    ''' <summary>0x1403FDC40 (= CK 0x14041B210): por componente, <c>v &gt; 0</c> (comiss / jbe: un NaN va por el minimo) ? v · max : el signo
    ''' cambiado de v · min; por FMIN. La posicion (v0..v2 con min/max de la posicion), el giro (v3..v5 con los del giro, despues por
    ''' <c>0x3C8EFA35</c>: a radianes) y la escala (v6 con el min/max de cada eje). <paramref name="valores"/> = los 7 del FMRS.</summary>
    Public Function LerpDeRegion(valores As Single(), minimo As NueveFloats, maximo As NueveFloats, fmin As Single) As NueveFloats
        Dim r As NueveFloats
        r.PX = Uno(valores(0), minimo.PX, maximo.PX) * fmin
        r.PY = Uno(valores(1), minimo.PY, maximo.PY) * fmin
        r.PZ = Uno(valores(2), minimo.PZ, maximo.PZ) * fmin
        r.RX = (Uno(valores(3), minimo.RX, maximo.RX) * fmin) * GradoARadian
        r.RY = (Uno(valores(4), minimo.RY, maximo.RY) * fmin) * GradoARadian
        r.RZ = (Uno(valores(5), minimo.RZ, maximo.RZ) * fmin) * GradoARadian
        r.SX = Uno(valores(6), minimo.SX, maximo.SX) * fmin
        r.SY = Uno(valores(6), minimo.SY, maximo.SY) * fmin
        r.SZ = Uno(valores(6), minimo.SZ, maximo.SZ) * fmin
        Return r
    End Function

    Private Function Uno(v As Single, mn As Single, mx As Single) As Single
        If v > 0.0F Then Return v * mx
        Return EngineCompositor.Neg(v * mn)
    End Function

    ''' <summary>0x1403FD640: cada componente, la suma en float32 (acc + d).</summary>
    Public Function Sumar(acc As NueveFloats, d As NueveFloats) As NueveFloats
        Dim r As NueveFloats
        r.PX = d.PX + acc.PX : r.PY = d.PY + acc.PY : r.PZ = d.PZ + acc.PZ
        r.RX = d.RX + acc.RX : r.RY = d.RY + acc.RY : r.RZ = d.RZ + acc.RZ
        r.SX = acc.SX + d.SX : r.SY = d.SY + acc.SY : r.SZ = d.SZ + acc.SZ
        Return r
    End Function

    ''' <summary>0x14065F753..7CE: <c>ucomiss</c> de cada una de las 9 sumas contra 0 y <c>jne</c>; con todas «iguales» (0, -0 o NaN: un
    ''' unordered deja ZF = 1) salta a 0x14065FADB y el hueso queda como estaba.</summary>
    Public Function ElBloqueLoToca(s As NueveFloats) As Boolean
        For Each x In {s.PX, s.PY, s.PZ, s.RX, s.RY, s.RZ, s.SX, s.SY, s.SZ}
            If Not (x = 0.0F OrElse Single.IsNaN(x)) Then Return True
        Next
        Return False
    End Function

    ' =================================================================================================================================
    ' 3. La matriz del hueso: la Euler y la escala por filas
    ' =================================================================================================================================

    ''' <summary>M_F del hueso en las filas del motor (la convencion M de la app: <c>Matrix33.M11..M13</c> = la fila 0): la Euler de los giros
    ''' (<see cref="EulerFo4"/>, llamada en 0x14065F961 con xmm1 = giro Z, xmm2 = giro X, xmm3 = giro Y) y la escala por filas con 1 + s
    ''' (<c>addss</c> con 1,0 de <c>[0x142F4C470..78]</c>, 0x14065F979..99B; <see cref="EscalaPorFilasFo4"/>, 0x14065F9A0).</summary>
    Public Function MatrizDelHueso(s As NueveFloats) As Matrix33
        Dim e = EulerFo4(s.RZ, s.RX, s.RY)
        Dim m = EscalaPorFilasFo4(e, s.SX + 1.0F, s.SY + 1.0F, s.SZ + 1.0F)
#If DEBUG Then
        ' ParityGate fmrs-law [fmrs-bloque] mutante dirigido: la escala por COLUMNAS de antes (Transform_Class R · diag(1+s)), sobre la misma
        ' Euler.
        If Fo4GBufferConstants.GateMutantOn("fmrs-columnas") Then
            Dim sv = {s.SX + 1.0F, s.SY + 1.0F, s.SZ + 1.0F}
            Return New Matrix33 With {
                .M11 = e(0).GetElement(0) * sv(0), .M12 = e(0).GetElement(1) * sv(1), .M13 = e(0).GetElement(2) * sv(2),
                .M21 = e(1).GetElement(0) * sv(0), .M22 = e(1).GetElement(1) * sv(1), .M23 = e(1).GetElement(2) * sv(2),
                .M31 = e(2).GetElement(0) * sv(0), .M32 = e(2).GetElement(1) * sv(1), .M33 = e(2).GetElement(2) * sv(2)}
        End If
#End If
        Return New Matrix33 With {
            .M11 = m(0).GetElement(0), .M12 = m(0).GetElement(1), .M13 = m(0).GetElement(2),
            .M21 = m(1).GetElement(0), .M22 = m(1).GetElement(1), .M23 = m(1).GetElement(2),
            .M31 = m(2).GetElement(0), .M32 = m(2).GetElement(1), .M33 = m(2).GetElement(2)}
    End Function

    ''' <summary>0x1416B90C0 (= CK 0x142497450) con xmm1 = <paramref name="rz"/>, xmm2 = <paramref name="rx"/>, xmm3 = <paramref name="ry"/>:
    ''' las tres filas que escribe en <c>[rcx]</c> (FO4 0x1416B927B..286), con su lane w.
    ''' <list type="bullet">
    ''' <item>sincos <c>FO4 0x1404E8390</c> (<c>QuaternionLaw.Fo4RollSinCos</c>) de cada angulo NEGADO (<c>xorps</c> con el signo de
    ''' <c>[FO4 0x142929E90]</c>: FO4 0x1416B90EB, FO4 0x1416B914D, FO4 0x1416B919E), en ese orden: X, Y, Z.</item>
    ''' <item>X (FO4 0x1416B9145..169): filas (1,0,0,0) <c>[0x1429248D0]</c>; (0, C1, S1, 0) (<c>shufps 0xC3</c>); (0, S1, C1, 0)
    ''' (<c>shufps 0xD8</c>) · (1,-1,1,1) <c>[FO4 0x142924970]</c>; (0,0,0,1) <c>[FO4 0x142924CE0]</c>.</item>
    ''' <item>Y (FO4 0x1416B9176..1AF, FO4 0x1416B91EB): (C2, 0, S2, 0) (<c>shufps 0xCC</c> y <c>0xC6</c>) · (1,1,-1,1) <c>[FO4 0x142924E10]</c>; (0,1,0,0)
    ''' <c>[FO4 0x142924750]</c>; (S2, 0, C2, 0); (0,0,0,1).</item>
    ''' <item>Z (FO4 0x1416B91BC..1FB): (C3, S3, 0, 0) (<c>unpcklps</c>); (S3, C3, 0, 0) (<c>shufps 0xE1</c>) · (-1,1,1,1) <c>[FO4 0x142924A10]</c>;
    ''' (0,0,1,0) <c>[0x142924A50]</c>; (0,0,0,1).</item>
    ''' <item>E = (Y · X) · Z, cada fila por <c>FO4 0x140336430</c> (<c>EngineCompositor.ProdRow</c>; FO4 0x1416B921A, FO4 0x1416B923A).</item>
    ''' </list></summary>
    Friend Function EulerFo4(rz As Single, rx As Single, ry As Single) As Vector128(Of Single)()
        Dim x = QuaternionLaw.Fo4RollSinCos(EngineCompositor.Neg(rx))
        Dim y = QuaternionLaw.Fo4RollSinCos(EngineCompositor.Neg(ry))
        Dim z = QuaternionLaw.Fo4RollSinCos(EngineCompositor.Neg(rz))
        Dim w = Vector128.Create(0.0F, 0.0F, 0.0F, 1.0F)
        Dim mx = {Vector128.Create(1.0F, 0.0F, 0.0F, 0.0F),
                  Vector128.Create(0.0F, x.C, x.S, 0.0F),
                  Vector128.Multiply(Vector128.Create(0.0F, x.S, x.C, 0.0F), Vector128.Create(1.0F, -1.0F, 1.0F, 1.0F)),
                  w}
        Dim my = {Vector128.Multiply(Vector128.Create(y.C, 0.0F, y.S, 0.0F), Vector128.Create(1.0F, 1.0F, -1.0F, 1.0F)),
                  Vector128.Create(0.0F, 1.0F, 0.0F, 0.0F),
                  Vector128.Create(y.S, 0.0F, y.C, 0.0F),
                  w}
        Dim mz = {Vector128.Create(z.C, z.S, 0.0F, 0.0F),
                  Vector128.Multiply(Vector128.Create(z.S, z.C, 0.0F, 0.0F), Vector128.Create(-1.0F, 1.0F, 1.0F, 1.0F)),
                  Vector128.Create(0.0F, 0.0F, 1.0F, 0.0F),
                  w}
        Dim p(3) As Vector128(Of Single)
        For i = 0 To 3
            p(i) = EngineCompositor.ProdRow(my(i), mx)
        Next
        Return {EngineCompositor.ProdRow(p(0), mz), EngineCompositor.ProdRow(p(1), mz), EngineCompositor.ProdRow(p(2), mz)}
    End Function

    ''' <summary>0x1417A2740 (= CK 0x1425CF680)(filas, s0, s1, s2): por fila v (con su lane w), el largo de las lanes 0-2 ((x² + y²) + z²,
    ''' <c>addss</c> en ese orden, 0x1417A2769..7A7) por <c>sqrtps</c>; v / largo (<c>divps</c>) con la mascara largo != 0 y largo != +inf
    ''' (<c>cmpneqps</c>: un NaN pasa; fuera de la mascara, +0); por la escala de su fila (<c>mulps</c> por el escalar repetido, FO4 0x1417A2834..87B);
    ''' el lane w en 0 (<c>andps</c> con <c>[FO4 0x142924BE0]</c> = FFFFFFFF x 3, 0).</summary>
    Friend Function EscalaPorFilasFo4(filas As Vector128(Of Single)(), s0 As Single, s1 As Single, s2 As Single) As Vector128(Of Single)()
        Dim esc = {s0, s1, s2}
        Dim inf = Vector128.Create(Single.PositiveInfinity)
        Dim sinW = Vector128.Create(UInteger.MaxValue, UInteger.MaxValue, UInteger.MaxValue, 0UI).AsSingle()
        Dim r(2) As Vector128(Of Single)
        For i = 0 To 2
            Dim v = filas(i)
            Dim q = Vector128.Multiply(v, v)
            Dim suma As Single = (q.GetElement(0) + q.GetElement(1)) + q.GetElement(2)
            Dim largo = Vector128.Sqrt(Vector128.Create(suma))
            Dim d = Vector128.Divide(v, largo)
            Dim distintoDeCero = Vector128.OnesComplement(Vector128.Equals(Vector128(Of Single).Zero, largo))
            Dim distintoDeInf = Vector128.OnesComplement(Vector128.Equals(largo, inf))
            Dim n = Vector128.BitwiseAnd(Vector128.BitwiseAnd(distintoDeCero, d), distintoDeInf)
            r(i) = Vector128.BitwiseAnd(Vector128.Multiply(n, Vector128.Create(esc(i))), sinW)
        Next
        Return r
    End Function

End Module

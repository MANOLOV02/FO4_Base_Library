Option Strict On
Option Explicit On

Imports System.Runtime.CompilerServices
Imports System.Runtime.Intrinsics

''' <summary>LAS CONVERSIONES DE PUNTO FLOTANTE A ENTERO DEL x86, UNA SOLA SEDE (gd-12 §9; decisión del usuario del 4-dic-2026:
''' unificar TODAS las copias, también las de Havok).
''' <para>Cada función es UNA ley del procesador (Intel SDM vol. 2A): truncado hacia cero, y si el valor es NaN o no entra en el
''' entero de destino, el «entero indefinido» (0x80000000 / 0x8000000000000000), que es lo que el motor guarda y sigue. La cita de
''' cada SITIO (la dirección del exe) vive en su llamador; acá vive la instrucción.</para>
''' <para>⛔ Por qué existe y no se escribe en línea: <c>CInt</c>/<c>CLng</c> sobre un Double fuera de rango compila a
''' <c>conv.ovf.i4</c>/<c>conv.ovf.i8</c> y TIRA <c>OverflowException</c> justo donde el motor escribe el indefinido (el aviso venía
''' de <c>Havok.Motor.Simd.ATruncado</c>, que se fusionó acá). Hubo dieciséis copias de estas tres leyes, una de ellas
''' (<c>FO4UnifiedMaterial_Class.LightingInfluenceByte</c>) sin guarda: tiraba con NaN donde Fallout4.exe guarda el byte 0
''' (0x142171825 cvttss2si → 0x142171839 mov byte). Ver gd12\propuesta_final.md §9.</para>
''' <para>Es <c>Public</c> porque NPC Manager la usa (<c>NpcMorphPoseResolver</c>) y no está en <c>InternalsVisibleTo</c>.</para>
''' <para>Usos de <c>ConvertToInt32</c> que NO son esta ley: <c>FastPow</c> (el 2^n propio de la app; sus carriles fuera de rango
''' se descartan con <c>ConditionalSelect</c> antes de salir, FastPow.vb:446-449 y :486-489, y su contrato prohíbe x86).</para>
''' <para>Los oráculos de los gates de estas leyes viven aparte, en <c>Tools\ParityGate\OraculoX86.vb</c>, y NO llaman a este
''' módulo: un oráculo que usara la sede no vería un defecto de la sede.</para></summary>
Public Module EngineX86

    ''' <summary><c>cvttss2si r32</c>: float32 → int32, truncado hacia cero. NaN o fuera de [−2^31, 2^31) da el entero indefinido
    ''' 0x80000000 (<c>Integer.MinValue</c>).</summary>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Public Function Cvttss2si(x As Single) As Integer
        ' NO ES UN UMBRAL: es el rango del destino de la instrucción.
        If Single.IsNaN(x) OrElse x >= 2147483648.0F OrElse x < -2147483648.0F Then Return Integer.MinValue
        Return CInt(MathF.Truncate(x))
    End Function

    ''' <summary><c>cvttss2si r64</c>: float32 → int64, truncado hacia cero. NaN o fuera de [−2^63, 2^63) da el entero indefinido
    ''' 0x8000000000000000 (<c>Long.MinValue</c>). 9.223372E+18F ES 2^63 (el espaciado de floats ahí es 2^40).</summary>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Public Function Cvttss2si64(x As Single) As Long
        If Single.IsNaN(x) OrElse x >= 9.223372E+18F OrElse x < -9.223372E+18F Then Return Long.MinValue
        Return CLng(Math.Truncate(CDbl(x)))
    End Function

    ''' <summary><c>cvttsd2si r32</c> / <c>cvttpd2dq</c> por elemento: float64 → int32, truncado hacia cero. NaN o fuera de
    ''' [−2^31, 2^31) da 0x80000000.</summary>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Public Function Cvttsd2si(x As Double) As Integer
        If Double.IsNaN(x) OrElse x >= 2147483648.0R OrElse x < -2147483648.0R Then Return Integer.MinValue
        Return CInt(Math.Truncate(x))
    End Function

    ''' <summary><c>cvttps2dq</c>: la ley de <see cref="Cvttss2si"/> por carril, sobre un Vector128 de 4 floats.
    ''' <para>⛔ El carril malo NO pasa por la intrínseca (gd12-25). <c>Vector128.ConvertToInt32</c> da el indefinido en .NET 8, pero
    ''' desde .NET 9/10 SATURA (medido: NaN → 0, +∞ → 0x7FFFFFFF; gd12\re\medir_convert\salida.txt). Por eso: (1) los carriles NaN o
    ''' fuera de rango se marcan, (2) se ponen en 0, (3) recién ahí se convierte, y (4) se escribe el indefinido en los marcados. El
    ''' resultado no depende del runtime, y en .NET 8 es el mismo, bit a bit, que la intrínseca sola.</para>
    ''' <para>Sin <c>Sse.*</c>/<c>Avx.*</c>: decisión del usuario del 06-sep (Havok\Motor\Simd.vb:23-25, FastPow.vb:17).</para></summary>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Public Function Cvttps2dq(v As Vector128(Of Single)) As Vector128(Of Integer)
        Dim noEsNumero = Vector128.OnesComplement(Vector128.Equals(v, v))
        Dim arriba = Vector128.GreaterThanOrEqual(v, Vector128.Create(2147483648.0F))
        Dim abajo = Vector128.LessThan(v, Vector128.Create(-2147483648.0F))
        Dim malo = Vector128.BitwiseOr(noEsNumero, Vector128.BitwiseOr(arriba, abajo)).AsInt32()
        Dim enRango = Vector128.ConditionalSelect(malo.AsSingle(), Vector128(Of Single).Zero, v)
        Dim r = Vector128.ConvertToInt32(enRango)
#If DEBUG Then
        ' ParityGate [x86-carril], mutante propio: sin el paso (4) los carriles malos dan 0 y no el indefinido.
        If Fo4GBufferConstants.GateMutantOn("x86-carril-sin-indefinido") Then Return r
#End If
        Return Vector128.ConditionalSelect(malo, Vector128.Create(Integer.MinValue), r)
    End Function

    ''' <summary><c>add</c> / <c>sub</c> / <c>imul</c> sobre registros de 32 bits: los 32 bits bajos del resultado exacto, como int32 (el
    ''' acarreo y los bits altos se descartan, Intel SDM vol. 2A). <paramref name="exacto"/> es el resultado en 64 bits del llamador.
    ''' <para>⛔ Por qué existe: la biblioteca compila con la prueba de desborde de VB (<c>RemoveIntegerChecks</c> no está), así que
    ''' <c>a + b</c> / <c>a * b</c> sobre Integer TIRA donde el motor da la vuelta. S6 F2.2: los índices de NiBSplineBasis::Compute y
    ''' de NiBSplineData::GetValue (SSE 0x140F778D6 / 0x140F778F7 / 0x140F77170, FO4 los mismos bytes, impl\re\out\g1_re_b.txt).</para>
    ''' <para>Su fila en el gate: ParityGate x86-carril [x86-entero], contra OraculoX86.Int32Bajo (auditoría r1 au-10).</para></summary>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Public Function Int32Of(exacto As Long) As Integer
        Return CInt(If((exacto And &H80000000L) <> 0L, (exacto And &HFFFFFFFFL) - &H100000000L, exacto And &HFFFFFFFFL))
    End Function

End Module

' =====================================================================================
' GeneradorDelJuego - pre-S7 paso 6 (6.0.1, plan_implementacion.md «6.0»; C:\RE-Tooling\docs\pre_s7_s7\re\paso6\): THE GAME'S RANDOM
' GENERATOR, transcribed whole. One seat: the leveled lists (LeveledListLaw), the Object Template selector and «Don't Use All»
' (ObjectTemplateSelectorLaw) draw from it, in the engine's call order.
'   - the source: std::mt19937 (Fallout4.exe 0x14165B6A0: MSVC's mersenne_twister_engine, 624/397, 0x9908B0DF, temper 0x9D2C5680 /
'     0xEFC60000; state 0x142F4A690) with generate_canonical<float,24>: u0 = f32(x) / 2^32 (0x14165B899..8C3);
'   - the entries: Flt() = f32(u0 * f32(0.99999)) (0x14165B540); Ent(n): n <= 1 -> 0 WITHOUT drawing (0x14165B2B8..2C4), else
'     cvttss2si(f32(Flt * f32(n))) (0x14165B2C5..303); Rango(lo, hi): hi = 0 -> 0 without drawing (0x14165B38E..39E), else
'     lo + cvttss2si(f32(Flt * f32(u32(hi - lo)))) (0x14165B39F..3EB); RangoConSigno(lo, hi) = lo + cvttss2si(f32(Flt * f32(i32(hi - lo))))
'     (0x14165B460, the one «Don't Use All» uses, 0x140252491); U32() = the raw 32-bit output (SSE's leveled lists apply their own modulo,
'     0x140CE44E0 with modulo -1, 0x140CE4624..636).
'   - validated against the exe (re\paso6\scripts\gen_validar.py, unicorn on the real code: 9.006 calls, 0 different; and the C++ standard:
'     the default-seeded mt19937 gives 4123659995 on call 10000).
' Seed(s) is the standard's seed(s) (init_genrand). Without a seed the generator is seeded once from a non-deterministic source (the app as
' before with New Random()); SSE's generator is another one (0x140CE44E0), but its sequence changes neither the set nor the distribution of
' what comes out (the game's seed is a run-time one shared with the whole engine), so SSE uses this source with the raw entry (rule 13).
' Thread-safe: every call is under the instance's lock; a whole resolution that must see one sequence takes Bloque().
' =====================================================================================
Imports System.Security.Cryptography

Public NotInheritable Class GeneradorDelJuego
    Private Const N As Integer = 624
    Private Const M As Integer = 397
    Private ReadOnly _mt(N - 1) As UInteger
    Private _idx As Integer
    Private ReadOnly _lock As New Object()
    Private Shared ReadOnly F099999 As Single = 0.99999F

    ''' <summary>Seeded with the standard's seed(s) (std::mt19937::seed, init_genrand).</summary>
    Public Sub New(semilla As UInteger)
        Sembrar(semilla)
    End Sub

    ''' <summary>Seeded from a non-deterministic source (one seed per process, as the app's New Random() before).</summary>
    Public Sub New()
        Sembrar(BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(4), 0))
    End Sub

    ''' <summary>The standard's seed(s) again on THIS instance, under its lock (pre-S7 paso 6 §3q, rev6-19: the session's generator is one
    ''' instance, so its lock - <see cref="Bloque"/> - is the one lock of every draw of the session, and a harness's seed does not replace
    ''' it).</summary>
    Public Sub Resembrar(semilla As UInteger)
        SyncLock _lock
            Sembrar(semilla)
        End SyncLock
    End Sub

    Private Sub Sembrar(s As UInteger)
        _mt(0) = s
        For i = 1 To N - 1
            Dim p = _mt(i - 1)
            _mt(i) = CUInt((1812433253UL * CULng(p Xor (p >> 30)) + CULng(i)) And &HFFFFFFFFUL)
        Next
        _idx = N
    End Sub

    ''' <summary>The next 32-bit output of the mersenne twister (0x14165B6A0's engine), tempered.</summary>
    Private Function Siguiente() As UInteger
        If _idx >= N Then
            For k = 0 To N - 1
                Dim y = (_mt(k) And &H80000000UI) Or (_mt((k + 1) Mod N) And &H7FFFFFFFUI)
                _mt(k) = _mt((k + M) Mod N) Xor (y >> 1) Xor (If((y And 1UI) <> 0UI, &H9908B0DFUI, 0UI))
            Next
            _idx = 0
        End If
        Dim r = _mt(_idx)
        _idx += 1
        r = r Xor (r >> 11)
        r = r Xor ((r << 7) And &H9D2C5680UI)
        r = r Xor ((r << 15) And &HEFC60000UI)
        r = r Xor (r >> 18)
        Return r
    End Function

    ''' <summary>cvttss2si: truncation toward zero of a float.</summary>
    Private Shared Function Trunc(v As Single) As Integer
        Return CInt(Math.Truncate(CDbl(v)))
    End Function

    ''' <summary>0x14165B540: f32(u0 * f32(0.99999)) with u0 = f32(x) / 2^32 (generate_canonical&lt;float,24&gt;, 0x14165B899..8C3).</summary>
    Private Function FltSinLock() As Single
        Return FltDe(Siguiente())
    End Function

    ''' <summary>The Flt of one raw 32-bit output <paramref name="x"/> (the same arithmetic, the one seat): rev6-39, LeveledListLaw's
    ''' recognizer reaches every epic level through the raw outputs that give it (monotone in x).</summary>
    Friend Shared Function FltDe(x As UInteger) As Single
        Dim u0 As Single = CSng(x) / 4294967296.0F
        Return u0 * F099999
    End Function

    Public Function Flt() As Single
        SyncLock _lock
            Return FltSinLock()
        End SyncLock
    End Function

    ''' <summary>0x14165B2B0: n &lt;= 1 gives 0 without drawing (0x14165B2B8..2C4); else cvttss2si(f32(Flt * f32(n))).</summary>
    Public Function Ent(n As Integer) As Integer
        If n <= 1 Then Return 0
        SyncLock _lock
            Return Trunc(FltSinLock() * CSng(n))
        End SyncLock
    End Function

    ''' <summary>0x14165B380: hi = 0 gives 0 without drawing (0x14165B38E..39E); else lo + cvttss2si(f32(Flt * f32(u32(hi - lo)))).</summary>
    Public Function Rango(lo As UInteger, hi As UInteger) As UInteger
        If hi = 0UI Then Return 0UI
        SyncLock _lock
            Dim d = CUInt((CLng(hi) - CLng(lo)) And &HFFFFFFFFL)
            Return CUInt((CLng(lo) + Trunc(FltSinLock() * CSng(d))) And &HFFFFFFFFL)
        End SyncLock
    End Function

    ''' <summary>0x14165B460 (cvtdq2ps: signed): lo + cvttss2si(f32(Flt * f32(i32(hi - lo)))); it always draws.</summary>
    Public Function RangoConSigno(lo As Integer, hi As Integer) As Integer
        SyncLock _lock
            Return lo + Trunc(FltSinLock() * CSng(hi - lo))
        End SyncLock
    End Function

    ''' <summary>The raw 32-bit output (SSE's leveled lists: 0x140CE44E0 with modulo -1; the caller applies its modulo).</summary>
    Public Function U32() As UInteger
        SyncLock _lock
            Return Siguiente()
        End SyncLock
    End Function

    ''' <summary>The instance's lock, for a caller whose several draws must be one uninterrupted sequence (a whole resolution).</summary>
    Public ReadOnly Property Bloque As Object
        Get
            Return _lock
        End Get
    End Property
End Class

Option Strict On
Option Explicit On

Imports System.Collections.Generic
Imports System.Runtime.Intrinsics

' =====================================================================================================================================
' EsqueletoEspejado - the mirror of the clip generators (approved 16-dec, 9 u; user decision «como el juego» in both games; RE:
' C:\RE-Tooling\docs\pre_s7_s7\re\espejo\re_espejo.md 3). THE one owner, for both games, of:
'  - the character's mirrored skeleton: built once per character setup from hkbCharacterData.mirroredSkeletonInfo (Skyrim SE [+0xA0],
'    Fallout 4 [+0xB8]) over the character's rig (Skyrim SE 0x140AFFEB0 -> 0x140BFBDD0 / 0x140BFC6E0 / 0x140BFC170 -> 0x140BFC410;
'    Fallout 4 0x141489E40 -> 0x141540F40 / 0x141541A70 / 0x141541AF0 / 0x141541370 -> 0x141541710);
'  - the bone pair (Skyrim SE 0x140BFC700, Fallout 4 0x141541B10) and the mirrored transform of a track (0x140BFBF80, 0x141541190) that
'    the binder applies when the clip generator has FLAG_MIRROR (Skyrim SE 0x140B1D7F9..82A; Fallout 4 0x1415598CF..902);
'  - Fallout 4's hkbMirrorModifier on a whole pose (0x1419D2620 -> 0x141A5BC60, EspejarPose; approved 17-dec, re_espejo.md 6), with the
'    same object and the same two functions.
' The two games build and apply it with the same arithmetic lane by lane (re_espejo.md 3.1, 3.2); the only differences are the zero guard
' of the normalization (Skyrim SE cmpeqss/andnps, Fallout 4 none) and the additive byte's law (the binding's blendHint). Both are here.
' The rsqrt is the library's one model for the engine's SIMD estimates (Havok\Motor\Simd.vb: the estimate evaluated exact, the engine's
' Newton step literal on top: Simd.RsqrtNewton), the semantics of the emulator the oracle runs under.
' =====================================================================================================================================

''' <summary>The character's hkbMirroredSkeletonInfo, as the character file declares it (reflection: mirrorAxis vector4 +0x10, bonePairMap
''' int16 +0x20, Fallout 4 partitionPairMap int16 +0x30). Nothing for a character without one: then the engine's mirrored skeleton is null
''' (Skyrim SE 0x140AFFED0 / 0x140AFFEE0, Fallout 4 0x141489E65 / 0x141489E7A) and a FLAG_MIRROR clip binds unmirrored.</summary>
Public NotInheritable Class EspejoDelPersonaje
    ''' <summary>mirrorAxis, the four floats (the engine passes the whole vector4: 0x140AFFF42, 0x141489F1C).</summary>
    Public ReadOnly Property Eje As Single()
    Public ReadOnly Property MapaDePares As IReadOnlyList(Of Integer)
    ''' <summary>Fallout 4 only (empty in Skyrim SE, whose class has no such field).</summary>
    Public ReadOnly Property MapaDeParticiones As IReadOnlyList(Of Integer)

    Public Sub New(eje As Single(), mapaDePares As IReadOnlyList(Of Integer), mapaDeParticiones As IReadOnlyList(Of Integer))
        If eje Is Nothing OrElse eje.Length < 4 Then Throw New ArgumentException("mirrorAxis is a vector4.", NameOf(eje))
        Me.Eje = CType(eje.Clone(), Single())
        Me.MapaDePares = If(mapaDePares, New List(Of Integer))
        Me.MapaDeParticiones = If(mapaDeParticiones, New List(Of Integer))
    End Sub

    ''' <summary>Whether the map pairs some bone with another one (False: empty or the identity, over which a mirror swaps no sides). Only the list of the
    ''' animation bar asks it (EspejadasOfrecidas); the mirror itself runs with any map, as the game's.</summary>
    Public ReadOnly Property TieneAlgunPar As Boolean
        Get
            For i = 0 To MapaDePares.Count - 1
                If MapaDePares(i) <> i Then Return True
            Next
            Return False
        End Get
    End Property

    ''' <summary>The character's info from its file (the generated reader picks the game's offsets); Nothing when there is none.</summary>
    Public Shared Function Leer(info As Havok.Canon.Objects.HkObj_HkbMirroredSkeletonInfo) As EspejoDelPersonaje
        If info Is Nothing Then Return Nothing
        Dim eje = info.MirrorAxis
        If eje Is Nothing OrElse eje.Length < 4 Then Return Nothing
        Dim particiones As List(Of Integer) = Nothing
        If Config_App.Current.Game = Config_App.Game_Enum.Fallout4 Then particiones = info.PartitionPairMap
        Return New EspejoDelPersonaje(eje, info.BonePairMap, particiones)
    End Function
End Class

''' <summary>The mirrored skeleton of a character on its rig (see the file's header). Immutable once built.</summary>
Public NotInheritable Class EsqueletoEspejado

    ''' <summary>The bone pair map, numBones int16 (identity, then the file's map over it).</summary>
    Private ReadOnly _par As Short()
    ''' <summary>The rig's parent indices (int16).</summary>
    Private ReadOnly _padre As Short()
    ''' <summary>numBones + 1 invariants: [0] the axis (the parent -1), [i + 1] bone i's.</summary>
    Private ReadOnly _inv As Q4()

    Public ReadOnly Property NumeroDeHuesos As Integer
        Get
            Return _par.Length
        End Get
    End Property

    ''' <summary>The four lanes of an xmm register.</summary>
    Friend Structure Q4
        Friend X As Single, Y As Single, Z As Single, W As Single
        Friend Sub New(x As Single, y As Single, z As Single, w As Single)
            Me.X = x : Me.Y = y : Me.Z = z : Me.W = w
        End Sub
    End Structure

    ''' <summary>The tolerance the setup passes (Skyrim SE .rdata 0x141B5BDE4, Fallout 4 .rdata 0x142929414: both 0x3DCCCCCD). Read from its
    ''' bits and kept out of a constant so that 1 - tol is the engine's single-precision subtraction (Skyrim SE 0x140BFCF26 subss, Fallout 4 0x141542564 subps).</summary>
    Private Shared ReadOnly _tolerancia As Single = BitConverter.Int32BitsToSingle(&H3DCCCCCD)

    ''' <summary>The 24 quaternions an invariant snaps to, in the engine's order (Skyrim SE: the static table 0x143270780..0x143270900 filled
    ''' at 0x140BFCFAC..0x140BFD0FC; Fallout 4: the stack table filled at 0x14154174F..0x141541865; equal bit for bit,
    ''' re\espejo\tabla_24_cuaterniones.txt): the four axes, the twelve with two 0.70710677 lanes (0x3F3504F3), the eight with +-0.5 lanes.</summary>
    Private Shared ReadOnly _tabla As Q4() = ArmarTabla()

    Private Shared Function ArmarTabla() As Q4()
        Dim h = BitConverter.Int32BitsToSingle(&H3F3504F3)
        Dim filas As Single()() = {
            New Single() {1, 0, 0, 0}, New Single() {0, 1, 0, 0}, New Single() {0, 0, 1, 0}, New Single() {0, 0, 0, 1},
            New Single() {h, h, 0, 0}, New Single() {h, -h, 0, 0}, New Single() {0, h, h, 0}, New Single() {0, h, -h, 0},
            New Single() {0, 0, h, h}, New Single() {0, 0, h, -h}, New Single() {h, 0, h, 0}, New Single() {h, 0, -h, 0},
            New Single() {0, h, 0, h}, New Single() {0, h, 0, -h}, New Single() {h, 0, 0, h}, New Single() {h, 0, 0, -h},
            New Single() {0.5F, 0.5F, 0.5F, 0.5F}, New Single() {0.5F, 0.5F, 0.5F, -0.5F}, New Single() {0.5F, 0.5F, -0.5F, 0.5F},
            New Single() {0.5F, 0.5F, -0.5F, -0.5F}, New Single() {0.5F, -0.5F, 0.5F, 0.5F}, New Single() {0.5F, -0.5F, 0.5F, -0.5F},
            New Single() {0.5F, -0.5F, -0.5F, 0.5F}, New Single() {0.5F, -0.5F, -0.5F, -0.5F}}
        Dim t(filas.Length - 1) As Q4
        For k = 0 To filas.Length - 1 : t(k) = New Q4(filas(k)(0), filas(k)(1), filas(k)(2), filas(k)(3)) : Next
        Return t
    End Function

    Private Sub New(par As Short(), padre As Short(), inv As Q4())
        _par = par : _padre = padre : _inv = inv
    End Sub

    ''' <summary>Builds the character's mirrored skeleton on its rig, or says which memory the game would read undefined (the rule of the
    ''' user's decision of 16-dec for the binder, the same here: such a clip is not played, with the notice). The conditions
    ''' (re_espejo.md 3.4): (a) bonePairMap no longer than the rig (the copy is a memcpy of 2n bytes over numBones int16: Skyrim SE
    ''' 0x140BFC6E0, Fallout 4 0x141541AF0); (b) every pair in [0, numBones) (the invariant reads the pair's model rotation: Skyrim SE 0x140BFC51A..543,
    ''' Fallout 4 0x1415418FF..920); (c) every parent -1 or before its bone (the model space is built in index order from the parent's, Skyrim SE 0x140A9F510..695,
    ''' Fallout 4 0x1414BA930..A90: any other value reads a model transform not yet written); (d) Fallout 4: partitionPairMap no longer than the rig's
    ''' partitions (0x141541A70 over [skel+0x80] int16).</summary>
    Public Shared Function Armar(rig As Havok.Canon.Objects.HkObj_HkaSkeleton, espejo As EspejoDelPersonaje) As (Esqueleto As EsqueletoEspejado, Motivo As MotivoNoReproducible, Detalle As Integer)
        If rig Is Nothing OrElse espejo Is Nothing Then Throw New ArgumentNullException(If(rig Is Nothing, NameOf(rig), NameOf(espejo)))
        Dim particiones = If(Config_App.Current.Game = Config_App.Game_Enum.Fallout4, rig.Partitions.Count, 0)
        Return Armar(rig.Bones.Count, rig.ParentIndices, rig.ReferencePose, particiones, espejo)
    End Function

    ''' <summary>The same, from the rig's data: <paramref name="n"/> bones, their int16 parents, their reference hkQsTransforms (12 floats, the
    ''' rotation at 4..7) and, Fallout 4, its partition count (ParityGate pose-writer-law [pw-espejo] calls it with the oracle's rigs).</summary>
    Public Shared Function Armar(n As Integer, padres As IReadOnlyList(Of Integer), referencia As IReadOnlyList(Of Single()), particiones As Integer,
                                 espejo As EspejoDelPersonaje) As (Esqueleto As EsqueletoEspejado, Motivo As MotivoNoReproducible, Detalle As Integer)
        If espejo Is Nothing Then Throw New ArgumentNullException(NameOf(espejo))
        Dim fo4 = Config_App.Current.Game = Config_App.Game_Enum.Fallout4
        ' (a) / the copy over the identity (0x140BFBE70..90 / 0x141541041..06A, then 0x140BFC6E0 / 0x141541AF0)
        If espejo.MapaDePares.Count > n Then Return (Nothing, MotivoNoReproducible.MapaDeParesLargo, espejo.MapaDePares.Count)
        Dim par(n - 1) As Short
        For i = 0 To n - 1 : par(i) = CShort(i) : Next
        For i = 0 To espejo.MapaDePares.Count - 1 : par(i) = CShort(espejo.MapaDePares(i)) : Next
        ' (d)
        If fo4 AndAlso espejo.MapaDeParticiones.Count > particiones Then Return (Nothing, MotivoNoReproducible.MapaDeParticionesLargo, espejo.MapaDeParticiones.Count)
        ' (b)
        For i = 0 To n - 1
            If par(i) < 0 OrElse par(i) >= n Then Return (Nothing, MotivoNoReproducible.ParFueraDelRig, i)
        Next
        ' (c)
        Dim padre(n - 1) As Short
        For i = 0 To n - 1
            padre(i) = CShort(If(padres IsNot Nothing AndAlso i < padres.Count, padres(i), -1))
            If padre(i) <> -1 AndAlso (padre(i) < 0 OrElse padre(i) >= i) Then Return (Nothing, MotivoNoReproducible.PadreFueraDeOrden, i)
        Next
#If DEBUG Then
        ' ParityGate pose-writer-law's mutant (dies in [pw-espejo]): the invariant without the snap to the table
        Dim sinAjuste = Fo4GBufferConstants.GateMutantOn("espejo-sin-ajuste")
#Else
        Const sinAjuste As Boolean = False
#End If

        ' the model rotations of the reference pose (0x140AA0150 / 0x1414BB3D0 -> 0x140A9F4E0 / 0x1414BA900)
        Dim modelo(n - 1) As Q4
        For i = 0 To n - 1
            Dim r = referencia(i)
            Dim local = New Q4(r(4), r(5), r(6), r(7))
            modelo(i) = If(padre(i) = -1, local, Mul(modelo(padre(i)), local))
        Next

        ' the invariants (0x140BFC410 / 0x141541710)
        Dim eje = New Q4(espejo.Eje(0), espejo.Eje(1), espejo.Eje(2), espejo.Eje(3))
        Dim inv(n) As Q4
        inv(0) = eje                                                                    ' 0x140BFC440 / 0x14154174A: index -1
        Dim umbral As Single = 1.0F - _tolerancia                                       ' Skyrim SE 0x140BFCF26 / Fallout 4 0x141542564
        For i = 0 To n - 1
            Dim t = ConjIzq(eje, modelo(i))                                             ' Skyrim SE 0x140BFC490..516 / Fallout 4 0x141541890..8FB
            Dim u = Mul(t, modelo(par(i)))                                              ' Skyrim SE 0x140BFC51F..59C / Fallout 4 0x141541904..977
            u = Normalizar(u, Not fo4)                                                  ' Skyrim SE 0x140BFC5A0..5F9 / Fallout 4 0x14154197B..9CA
            If Not sinAjuste Then u = Ajustar(u, umbral)                                ' Skyrim SE 0x140BFCEE0 / Fallout 4 0x141542540
            inv(i + 1) = u                                                              ' Skyrim SE 0x140BFC690 / Fallout 4 0x141541A50
        Next
        Return (New EsqueletoEspejado(par, padre, inv), MotivoNoReproducible.Ninguno, -1)
    End Function

    ''' <summary>The bone's pair (Skyrim SE 0x140BFC700, Fallout 4 0x141541B10): a negative bone gives -1; else the map's int16 (read zero
    ''' extended and taken signed by the binder: Skyrim SE 0x140B1D804 / Fallout 4 0x1415598DF movsx). The caller keeps <paramref name="hueso"/> below the map's
    ''' length (the engine reads past it: <see cref="MotivoNoReproducible.PistaFueraDelMapaDePares"/>).</summary>
    Public Function Par(hueso As Integer) As Integer
        If hueso < 0 Then Return -1
        Return _par(hueso)
    End Function

    ''' <summary>The mirrored track (Skyrim SE 0x140BFBF80, Fallout 4 0x141541190): the hkQsTransform <paramref name="qs"/> (12 floats:
    ''' translation 0..3, rotation 4..7, scale 8..11, the sampler's neutral already in what the track does not declare) for its DESTINATION
    ''' bone <paramref name="hueso"/> (already the pair). With p = the bone's parent and I(k) = the invariant of k (I(-1) the axis):
    ''' R' = I(p) * R * conj(I(aditivo ? p : hueso)); T' = -rotate(I(p), T), the four lanes negated; the scale untouched (re_espejo.md 3.2).
    ''' <paramref name="aditivo"/> is the binder's byte: the clip's binding blendHint (<see cref="ByteAditivo"/>).</summary>
    Public Function Espejar(qs As Single(), hueso As Integer, aditivo As Boolean) As Single()
        Dim p As Integer = _padre(hueso)                                                ' 0x140BFCEC0 / 0x141542520
        Dim a = _inv(If(aditivo, p, hueso) + 1)                                         ' 0x140BFBFBB..C1 / 0x1415411D0..DA
        Dim c = _inv(p + 1)
        Dim r = New Q4(qs(4), qs(5), qs(6), qs(7))
        Dim x = ConjDer(r, a)                                                           ' 0x140BFBFC6..C3B / 0x1415411DF..239
        Dim r2 = Mul(c, x)                                                              ' 0x140BFC044..0C1 / 0x141541242..2B0
        Dim t = Rotar(c, New Q4(qs(0), qs(1), qs(2), qs(3)))                            ' 0x140BFC0C6..14C / 0x1415412B9..34D
        Dim o = CType(qs.Clone(), Single())
        o(0) = Negar(t.X) : o(1) = Negar(t.Y) : o(2) = Negar(t.Z) : o(3) = Negar(t.W) ' 0x140BFC150 / 0x141541350 xorps 0x80000000
        o(4) = r2.X : o(5) = r2.Y : o(6) = r2.Z : o(7) = r2.W
        Return o
    End Function

    ''' <summary>Fallout 4's hkbMirrorModifier::modify on the pose of a generator's output (0x1419D2620 -> 0x141A5BC60; re\espejo\re_espejo.md
    ''' 6.2), in place: <paramref name="pose"/> the n hkQsTransforms (12 floats each), <paramref name="pesos"/> their n + 1 weights (the
    ''' last, the final weight), <paramref name="referencia"/> the rig's referencePose ([rig+0x38]) and <paramref name="aditivo"/> the
    ''' modifier's isAdditive (+0x58). In the engine's order:
    ''' (1) the fill <see cref="HkxPoseImportSession.RellenarPose"/> with the reference (0x141A5BD10..D1E): never with the identity, additive
    ''' or not; (2) the pose and the weights copied aside and the n + 1 weights zeroed (0x141A5BDEB..E18); (3) for each bone i in order, the
    ''' copy of i mirrored with i as the DESTINATION bone (<see cref="Espejar"/>, 0x141A5C0A1..B3: the source bone, where the binder passes
    ''' the pair) is written on its pair p = <see cref="Par"/>(i) with i's weight, unless p &lt; 0 or p &gt;= n (0x141A5C0B8..121); a bone no
    ''' one pairs keeps the fill's value with weight 0; (4) the final weight is the copy's when the copies are n, 0 otherwise
    ''' (0x141A5C147..162). The partition path (numMaxPartitions &gt; 0) and the worldFromModel (0x141A5C1E7..481) are outside the app's
    ''' domain (re_espejo.md 6.2). <paramref name="dePista"/> (optional, the app's bookkeeping for its exports: whether a bone's value came
    ''' from a track) follows the values.</summary>
    Public Sub EspejarPose(pose As Single()(), pesos As Single(), referencia As IReadOnlyList(Of Single()), aditivo As Boolean,
                           Optional dePista As Boolean() = Nothing)
        Dim n = pose.Length
        If n > NumeroDeHuesos Then Throw New ArgumentException($"The pose has {n} bones and the mirrored skeleton {NumeroDeHuesos}: the engine would read past the pair map.", NameOf(pose))
        If pesos.Length <> n + 1 Then Throw New ArgumentException("A pose of n bones has n + 1 weights.", NameOf(pesos))
        HkxPoseImportSession.RellenarPose(pose, pesos, referencia, dePista)
        Dim temp = New Single(n - 1)() {}
        For i = 0 To n - 1 : temp(i) = CType(pose(i).Clone(), Single()) : Next
        Dim pesoTemp = CType(pesos.Clone(), Single())
        Dim deTemp = If(dePista Is Nothing, Nothing, CType(dePista.Clone(), Boolean()))
        Array.Clear(pesos, 0, pesos.Length)
#If DEBUG Then
        ' ParityGate pose-writer-law's mutant (dies in [pw-espejo-mod]): the transform taken for the pair, as the binder does
        Dim conElPar = Fo4GBufferConstants.GateMutantOn("espejo-mod-hueso-del-par")
#Else
        Const conElPar As Boolean = False
#End If
        Dim copias = 0
        For i = 0 To n - 1
            Dim p = Par(i)
            Dim t = Espejar(temp(i), If(conElPar AndAlso p >= 0 AndAlso p < n, p, i), aditivo)
            If p < 0 OrElse p >= n Then Continue For
            pose(p) = t
            pesos(p) = pesoTemp(i)
            If dePista IsNot Nothing Then dePista(p) = deTemp(i)
            copias += 1
        Next
        pesos(n) = If(copias = n, pesoTemp(n), 0.0F)
    End Sub

    ''' <summary>The binder's byte for the mirrored transform: the clip is additive by its binding. Skyrim SE: blendHint == 1 (the binding's
    ''' int8 [+0x40], 0x140AEB2E7..2F6; the enum is NORMAL 0 / ADDITIVE 1); Fallout 4: (blendHint - 1) &lt;= 1 unsigned ([binding+0x50], the
    ''' sampler's 10th argument 0x1414AFB13, 0x14155A919..936). Not the additivity the behavior graph declares apart (that one never
    ''' reaches the binder). The int8 is sign extended (movsx, 0x1414AFB13), so the unsigned test holds for 1 and 2 only.</summary>
    Public Shared Function ByteAditivo(blendHint As Integer) As Boolean
        If Config_App.Current.Game = Config_App.Game_Enum.Fallout4 Then Return blendHint = 1 OrElse blendHint = 2
        Return blendHint = 1
    End Function

    ' ------------------------------------------------------------------------------------------------- the engine's arithmetic, lane by lane
    ' Every lane is the engine's own mulps / subps / addps in its order; the two games' code differs in register order but gives the same
    ' value per lane (products and two-term sums commute exactly; re_espejo.md 3.1).

    ''' <summary>p * r: v = ((p x r) + p.w r) + r.w p, w = p.w r.w - ((m1 + m0) + m2), m = p r per lane (model space 0x140A9F5D0..643 /
    ''' 0x1414BA9E7..A49 as P * L; the invariant's second product 0x140BFC51F..59C / 0x141541904..977; the mirror's second 0x140BFC044..0C1 /
    ''' 0x141541242..2B0).</summary>
    Friend Shared Function Mul(p As Q4, r As Q4) As Q4
        Dim m0 = p.X * r.X, m1 = p.Y * r.Y, m2 = p.Z * r.Z
        Dim w = p.W * r.W - ((m1 + m0) + m2)
        Return New Q4(((p.Y * r.Z - p.Z * r.Y) + p.W * r.X) + r.W * p.X,
                      ((p.Z * r.X - p.X * r.Z) + p.W * r.Y) + r.W * p.Y,
                      ((p.X * r.Y - p.Y * r.X) + p.W * r.Z) + r.W * p.Z, w)
    End Function

    ''' <summary>conj(q) * a: v = ((a x q) + q.w a) - a.w q, w = Hsum4(a q) (the invariant's first product, 0x140BFC490..516 /
    ''' 0x141541890..8FB).</summary>
    Friend Shared Function ConjIzq(a As Q4, q As Q4) As Q4
        Return New Q4(((a.Y * q.Z - a.Z * q.Y) + a.X * q.W) - q.X * a.W,
                      ((a.Z * q.X - a.X * q.Z) + a.Y * q.W) - q.Y * a.W,
                      ((a.X * q.Y - a.Y * q.X) + a.Z * q.W) - q.Z * a.W,
                      Hsum4(a.X * q.X, a.Y * q.Y, a.Z * q.Z, a.W * q.W))
    End Function

    ''' <summary>r * conj(a): v = ((a x r) - r.w a) + a.w r, w = Hsum4(a r) (the mirror's first product, 0x140BFBFC6..C3B /
    ''' 0x1415411DF..239).</summary>
    Friend Shared Function ConjDer(r As Q4, a As Q4) As Q4
        Return New Q4(((a.Y * r.Z - a.Z * r.Y) - r.W * a.X) + a.W * r.X,
                      ((a.Z * r.X - a.X * r.Z) - r.W * a.Y) + a.W * r.Y,
                      ((a.X * r.Y - a.Y * r.X) - r.W * a.Z) + a.W * r.Z,
                      Hsum4(a.X * r.X, a.Y * r.Y, a.Z * r.Z, a.W * r.W))
    End Function

    ''' <summary>The four-lane sum (s0 + s2) + (s1 + s3): shufps 0x4e, addps, shufps 0xb1, addps (Havok\Motor\Simd.Hsum4's network).</summary>
    Private Shared Function Hsum4(s0 As Single, s1 As Single, s2 As Single, s3 As Single) As Single
        Return (s0 + s2) + (s1 + s3)
    End Function

    ''' <summary>rotate(c, t) before the negation: 2 (((c.w c.w - 0.5) t + d c) + c.w (c x t)), d = (m1 + m0) + m2 with m = t c (Skyrim SE
    ''' adds the -0.5 of 0x1419BA520, Fallout 4 subtracts the 0.5 of 0x142F3C650: the same value). The fourth lane too (the engine stores it).</summary>
    Private Shared Function Rotar(c As Q4, t As Q4) As Q4
        Dim d = (t.Y * c.Y + t.X * c.X) + t.Z * c.Z
        Dim k = c.W * c.W + (-0.5F)
        Dim l0 = ((k * t.X + d * c.X) + (c.Y * t.Z - c.Z * t.Y) * c.W)
        Dim l1 = ((k * t.Y + d * c.Y) + (c.Z * t.X - c.X * t.Z) * c.W)
        Dim l2 = ((k * t.Z + d * c.Z) + (c.X * t.Y - c.Y * t.X) * c.W)
        Dim l3 = ((k * t.W + d * c.W) + (c.W * t.W - c.W * t.W) * c.W)
        Return New Q4(l0 + l0, l1 + l1, l2 + l2, l3 + l3)
    End Function

    Private Shared Function Negar(v As Single) As Single
        Return BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(v) Xor Integer.MinValue)
    End Function

    ''' <summary>u times (3 - (x r) r)(r 0.5), x = Hsum4(u u), r = rsqrt(x) (Havok\Motor\Simd.RsqrtNewton: the engine's estimate and its one
    ''' Newton step, constants 3.0 / 0.5 at Skyrim SE 0x141B5BE60 / 0x141B5BE14 and Fallout 4 0x142629510 / 0x142629520). Skyrim SE guards
    ''' x == 0 to a zero factor (cmpeqss / andnps, 0x140BFC5D5 / 0x140BFC5F2); Fallout 4 has no guard (0x14154199C..9CA).</summary>
    Private Shared Function Normalizar(u As Q4, guardaCero As Boolean) As Q4
        Dim x = Hsum4(u.X * u.X, u.Y * u.Y, u.Z * u.Z, u.W * u.W)
        Dim s = Havok.Motor.Simd.RsqrtNewton(Vector128.Create(x)).GetElement(0)
        If guardaCero AndAlso x = 0.0F Then s = 0.0F
        Return New Q4(u.X * s, u.Y * s, u.Z * s, u.W * s)
    End Function

    ''' <summary>The snap (Skyrim SE 0x140BFCEE0, Fallout 4 0x141542540): the first table quaternion k, in order, with |Hsum4(table_k u)| &gt;=
    ''' 1 - tol (comiss / ucomiss + jae: a NaN does not pass) replaces u; none, u stays.</summary>
    Private Shared Function Ajustar(u As Q4, umbral As Single) As Q4
        For Each q In _tabla
            Dim d = Hsum4(q.X * u.X, q.Y * u.Y, q.Z * u.Z, q.W * u.W)
            If MathF.Abs(d) >= umbral Then Return q
        Next
        Return u
    End Function

    ''' <summary>The invariant of bone <paramref name="hueso"/> (-1: the axis), its four floats: for the oracle's comparison.</summary>
    Public Function Invariante(hueso As Integer) As Single()
        Dim q = _inv(hueso + 1)
        Return {q.X, q.Y, q.Z, q.W}
    End Function

End Class

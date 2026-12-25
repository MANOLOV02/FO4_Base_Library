Option Strict On
Option Explicit On

Imports System.Runtime.Intrinsics
Imports System.Runtime.Intrinsics.X86

''' <summary>pre-S7 paso 12e (F1-5, the bones of cloth in the scene of model A of the FaceGen bake of the Fallout 4 Creation Kit,
''' CreationKit.exe ts 0x6A727ED8; RE C:\RE-Tooling\docs\pre_s7_s7\re\paso12d\cloth\re_cloth_modelo_a.md and re\paso12e\cloth\re_cloth_12e.md):
''' THE LOCAL THE CK WRITES IN A NODE OF CLOTH when it instances the cloth of the hair (CK <c>BSClothUtils::BSTransformSet</c>
''' <c>0x1420E9EA0</c>). Every lane operation is one instruction of the CK, written with the SSE intrinsic that IS that instruction (the
''' destination operand first, as the CK's <c>mulss dst, src</c>); the address is at the end of each line.
''' <list type="bullet">
''' <item><see cref="LocalDeLaTela"/>: the branch with a parent (CK <c>0x1420EAB6C..BE3</c> the quaternion normalised, CK <c>0x140311390</c>
''' NiQuaternion to NiMatrix3, CK <c>0x1420EAC96..CAC</c> / <c>0x1420EAD01..1A</c> the translation) and the branch without a parent (CK
''' <c>0x1420EB01D..098</c> / <c>0x1420EB0A5</c> / <c>0x1420EB0AA..1C5</c>, the same conversion over the bone's MODEL transform).</item>
''' <item>the model pose the branch without a parent reads (CK <c>0x1420EA52A..5AD</c>): CK <c>0x141E6FEF0</c> -&gt; CK <c>0x141E70430</c>, the
''' one seat <see cref="HkaSkeletonUtils.PoseDeModelo"/> (pre-S7 paso 12g, rev12-08).</item>
''' </list>
''' Gate: ParityGate engine-compositor [ec-tela-local] and [ec-tela-modelo] against the CK's bits under unicorn (oraculos\exportar_tela_ck.py,
''' ck_tela_local.tsv.gz / ck_tela_modelo.tsv.gz); directed mutants (Debug) ec-tela-suma-xyzw in <see cref="LocalDeLaTela"/> and
''' (ec-tela-modelo-orden-t, of the model pose, lives in HkaSkeletonUtils). Only the bake uses it (FaceGenBuildPipeline); the render and the physics keep their own
''' cloth bones (SkeletonClothOverlayHelper).</summary>
Public Module CkTelaDelModeloA

    ''' <summary>The 1,0 the normalisation divides (the xmm8 of CK <c>0x1420EABB3</c>) and the one of CK <c>0x140311390</c> (CK <c>.rdata 0x142F9BFD4</c>).</summary>
    Private Const UnoDelCk As Single = 1.0F
    ''' <summary>The local the CK writes in the node of a bone of cloth from an hkQsTransform (12 floats: T xyzw, R xyzw, S xyzw; the
    ''' referencePose of the bone in the branch with a parent, its model transform in the branch without one): R = the NiMatrix3 of the
    ''' normalised quaternion, T = the translation; the scale is NOT written by the CK (the caller keeps the node's: 1,0 of a new node, CK
    ''' <c>0x142498B30</c> -&gt; CK <c>0x1424BE8BA</c>). Returns the rows of R as the CK stores them (+0x30 / +0x40 / +0x50) and T.</summary>
    Public Function LocalDeLaTela(qs As Single()) As (Filas As Single(), T As System.Numerics.Vector3)
        ' normalisation, CK 0x1420EAB6C..BE3 (xmm4 = x, xmm5 = y, xmm6 = z, xmm3 = w of the hkQuaternion at +0x10)
        Dim x4 = Vector128.CreateScalar(qs(4)), x5 = Vector128.CreateScalar(qs(5)), x6 = Vector128.CreateScalar(qs(6)), x3 = Vector128.CreateScalar(qs(7)) ' CK 1420EAB6C..7E movss
        Dim x2 = Sse.MultiplyScalar(x3, x3)                       ' CK 1420EAB84..87 movaps xmm2, xmm3; mulss xmm2, xmm3
        Dim x0 = Sse.MultiplyScalar(x4, x4)                       ' CK 1420EAB8B..8E mulss xmm0, xmm4
        x2 = Sse.AddScalar(x2, x0)                                ' CK 1420EAB92 addss xmm2, xmm0
        Dim x1 = Sse.MultiplyScalar(x5, x5)                       ' CK 1420EAB96..99 mulss xmm1, xmm5
        x2 = Sse.AddScalar(x2, x1)                                ' CK 1420EAB9D addss xmm2, xmm1
        x0 = Sse.MultiplyScalar(x6, x6)                           ' CK 1420EABA1..A4 mulss xmm0, xmm6
        x2 = Sse.AddScalar(x2, x0)                                ' CK 1420EABA8 addss xmm2, xmm0
#If DEBUG Then
        ' ParityGate engine-compositor's directed mutant of [ec-tela-local]: the squares summed in the order x, y, z, w instead of the CK's
        ' w, x, y, z (dies where the float32 rounding of the two orders differs).
        If Fo4GBufferConstants.GateMutantOn("ec-tela-suma-xyzw") Then
            x2 = Sse.AddScalar(Sse.AddScalar(Sse.AddScalar(Sse.MultiplyScalar(x4, x4), Sse.MultiplyScalar(x5, x5)), Sse.MultiplyScalar(x6, x6)), Sse.MultiplyScalar(x3, x3))
        End If
#End If
        x0 = Sse.SqrtScalar(Vector128(Of Single).Zero, x2)        ' CK 1420EABAC..AF xorps xmm0, xmm0; sqrtss xmm0, xmm2
        x2 = Sse.DivideScalar(Vector128.CreateScalar(UnoDelCk), x0) ' CK 1420EABB3..B7 movaps xmm2, xmm8 (1,0); divss xmm2, xmm0
        Dim qw = Sse.MultiplyScalar(x2, x3)                       ' CK 1420EABBB..C2 mulss xmm1, xmm3 -> [rbp-0x30]
        Dim qx = Sse.MultiplyScalar(x2, x4)                       ' CK 1420EABC7..CE mulss xmm0, xmm4 -> [rbp-0x2C]
        Dim qy = Sse.MultiplyScalar(x2, x5)                       ' CK 1420EABD3..DA mulss xmm1, xmm5 -> [rbp-0x28]
        Dim qz = Sse.MultiplyScalar(x2, x6)                       ' CK 1420EABDF..E3 mulss xmm2, xmm6 -> [rbp-0x24]
        Dim filas = NiQuaternionANiMatrix3(qw, qx, qy, qz)
        ' T, CK 0x1420EAC96..CAC ((T AND FFF0) OR (S.x AND 000F)) and CK 0x1420EAD01..1A (only x, y, z are written, to +0x60..+0x68)
        Return (filas, New System.Numerics.Vector3(qs(0), qs(1), qs(2)))
    End Function

    ''' <summary>CK <c>0x140311390</c>: NiQuaternion (w, x, y, z) to the nine floats of a NiMatrix3 in memory order (rows +0x00 / +0x10 /
    ''' +0x20 of its output; the w lane of the first row is zeroed, CK <c>0x140311402</c>).</summary>
    Private Function NiQuaternionANiMatrix3(w As Vector128(Of Single), x As Vector128(Of Single), y As Vector128(Of Single), z As Vector128(Of Single)) As Single()
        Dim x4 = w, x6 = z                                        ' CK 14031139F / 1403113AF movss
        Dim x2 = Sse.AddScalar(x6, x6)                            ' CK 1403113B8..BB movaps xmm2, xmm6; addss xmm2, xmm6 (z2)
        Dim x7 = x4, x9 = x4                                      ' CK 1403113C9 / 1403113D1 movaps (w)
        Dim x10 = y                                               ' CK 1403113D5 movss xmm10, [rcx+8]
        Dim x1 = Sse.AddScalar(x10, x10)                          ' CK 1403113DB..EA movaps xmm1, xmm10; addss xmm1, xmm10 (y2)
        Dim x11 = x                                               ' CK 1403113E4 movss xmm11, [rcx+4]
        x6 = Sse.MultiplyScalar(x6, x2)                           ' CK 1403113EF mulss xmm6, xmm2 (zz2)
        Dim x0 = Sse.AddScalar(x11, x11)                          ' CK 1403113F3..F9 movaps xmm0, xmm11; addss xmm0, xmm11 (x2)
        x4 = Sse.MultiplyScalar(x4, x2)                           ' CK 1403113FE mulss xmm4, xmm2 (wz2)
        x7 = Sse.MultiplyScalar(x7, x1)                           ' CK 140311405 mulss xmm7, xmm1 (wy2)
        Dim x3 = Sse.MultiplyScalar(x11, x1)                      ' CK 140311409..0D movaps xmm3, xmm11; mulss xmm3, xmm1 (xy2)
        Dim x5 = x10                                              ' CK 140311411 movaps xmm5, xmm10
        x9 = Sse.MultiplyScalar(x9, x0)                           ' CK 140311415 mulss xmm9, xmm0 (wx2)
        Dim x8 = Sse.MultiplyScalar(x11, x0)                      ' CK 14031141A..1E movaps xmm8, xmm11; mulss xmm8, xmm0 (xx2)
        x5 = Sse.MultiplyScalar(x5, x1)                           ' CK 140311423 mulss xmm5, xmm1 (yy2)
        x1 = x6                                                   ' CK 140311427 movaps xmm1, xmm6
        x11 = Sse.MultiplyScalar(x11, x2)                         ' CK 14031142A mulss xmm11, xmm2 (xz2)
        x6 = Sse.AddScalar(x6, x8)                                ' CK 14031142F addss xmm6, xmm8 (zz2 + xx2)
        x1 = Sse.AddScalar(x1, x5)                                ' CK 140311434 addss xmm1, xmm5 (zz2 + yy2)
        x10 = Sse.MultiplyScalar(x10, x2)                         ' CK 140311438 mulss xmm10, xmm2 (yz2)
        x2 = Vector128.CreateScalar(UnoDelCk)                     ' CK 14031143D movss xmm2, [.rdata 0x142F9BFD4]
        x5 = Sse.AddScalar(x5, x8)                                ' CK 140311445 addss xmm5, xmm8 (yy2 + xx2)
        Dim m(8) As Single
        x0 = Sse.SubtractScalar(x2, x1)                           ' CK 14031144A..4D movaps xmm0, xmm2; subss xmm0, xmm1
        m(0) = x0.ToScalar()                                      ' CK 14031145C movss [rdx], xmm0
        x1 = Sse.AddScalar(x3, x4)                                ' CK 140311451..54 movaps xmm1, xmm3; addss xmm1, xmm4
        x3 = Sse.SubtractScalar(x3, x4)                           ' CK 140311458 subss xmm3, xmm4
        m(1) = x1.ToScalar()                                      ' CK 140311464 movss [rdx+4], xmm1
        x0 = Sse.SubtractScalar(x11, x7)                          ' CK 140311460..69 movaps xmm0, xmm11; subss xmm0, xmm7
        x1 = Sse.AddScalar(x10, x9)                               ' CK 14031146D..76 movaps xmm1, xmm10; addss xmm1, xmm9
        x11 = Sse.AddScalar(x11, x7)                              ' CK 140311471 addss xmm11, xmm7
        x10 = Sse.SubtractScalar(x10, x9)                         ' CK 14031147B subss xmm10, xmm9
        m(2) = x0.ToScalar()                                      ' CK 140311480 movss [rdx+8], xmm0
        m(3) = x3.ToScalar()                                      ' CK 140311488 movss [rdi], xmm3
        x0 = Sse.SubtractScalar(x2, x6)                           ' CK 140311485 / 14031148C movaps xmm0, xmm2; subss xmm0, xmm6
        m(5) = x1.ToScalar()                                      ' CK 140311490 movss [rdi+8], xmm1
        x2 = Sse.SubtractScalar(x2, x5)                           ' CK 140311495 subss xmm2, xmm5
        m(4) = x0.ToScalar()                                      ' CK 14031149C movss [rdi+4], xmm0
        m(6) = x11.ToScalar()                                     ' CK 1403114A1 movss [rbx], xmm11
        m(7) = x10.ToScalar()                                     ' CK 1403114A6 movss [rbx+4], xmm10
        m(8) = x2.ToScalar()                                      ' CK 1403114AC movss [rbx+8], xmm2
        ' CK 0x1403114B4..F3: with the byte of .data 0x143C6A970 set, each row is checked (CK 0x1402C7F50) and a failure only logged
        ' («Bad NiMatrix», CK .rdata 0x142F9C3E0); nothing is written.
        Return m
    End Function


    ' ================================================================================================================================
    ' pre-S7 paso 12g (ronda 12-2 del revisor, rev12-09): THE INSTANCING of the cloth of model A as ONE law that can be run k times
    ' ================================================================================================================================

    ''' <summary>CK <c>0x1420E9EA0</c> (<c>BSClothUtils::BSTransformSet</c>), every transform set of <paramref name="tela"/> in order, over the
    ''' face skeleton of model A given as names (<paramref name="padreDe"/>: each node's name -&gt; its parent's name, Nothing for the root
    ''' <paramref name="raiz"/>): the list of operations the bake executes on its skeleton (the scene of the FIRST choice of candidates), and
    ''' what the CK does NOT define, computed from the file:
    ''' <list type="bullet">
    ''' <item>a set two or more hkaSkeletons match (<see cref="ConjuntoDeTela.Candidatos"/>): the CK builds the one the order of its table keyed
    ''' by each skeleton's ADDRESS gives (CK <c>0x1420E9806..8C4</c>, <c>0x142003570</c>): the instancing is run once per ORDER of that one
    ''' table that gives a different choice (<see cref="MundosDeLaTabla"/>, rev12-12), and a NAME whose node the bake would read (the first the CK's lookup finds, with its chain of locals to the root) is not the
    ''' same in all of them is undefined;</item>
    ''' <item>a USED bone that takes the branch without a parent with a model pose that reads the unwritten output of CK <c>0x141E70430</c>
    ''' (<see cref="HkaSkeletonUtils.PoseDeModelo"/> Nothing): its local is undefined, and so is every name whose chain passes through it, unless a later set
    ''' writes it again (the last one wins);</item>
    ''' <item>a USED bone whose parent index is outside [-1, n): loop 2 reads the node array past its n entries (CK <c>0x1420EAA86</c>) and,
    ''' if that is not 0, calls a virtual of it (CK <c>0x1420EAAD6..ADD</c>) and attaches to it (CK <c>0x1420EAB46</c>): nothing of the scene
    ''' of model A is defined after that (<see cref="InstanciaDeLaTela.EscenaNoDefinida"/>).</item>
    ''' </list>
    ''' A later set depends on an earlier one only through the names its loop 1 looks up (CK <c>0x1420EA660..8EA</c>, by name without case
    ''' from the root of the 3D, CK <c>0x1425CDD70</c>) and the nodes it writes: that is what the runs compare.</summary>
    Public Function InstanciarLaTela(tela As TelaDelModeloA, padreDe As IReadOnlyDictionary(Of String, String), raiz As String) As InstanciaDeLaTela
        Dim r As New InstanciaDeLaTela()
        If tela Is Nothing OrElse padreDe Is Nothing OrElse String.IsNullOrEmpty(raiz) Then Return r
        ' pre-S7 paso 12h (rev12-12): the worlds are the ORDERS of the one table [ced+0x38] (every set picks its first candidate in it)
        Dim corridas As New List(Of SimulacionDeTela)
        For Each eleccion In MundosDeLaTabla(tela)
            corridas.Add(Simular(tela, padreDe, raiz, eleccion))
        Next
        r.Operaciones.AddRange(corridas(0).Operaciones)
        r.EscenaNoDefinida = corridas.Select(Function(c) c.Puntero).FirstOrDefault(Function(x) x IsNot Nothing)
        Dim nombres As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each c In corridas
            nombres.UnionWith(c.Observable.Keys)
        Next
        Dim candidatos = String.Join(", ", tela.Conjuntos.Where(Function(cj) cj.Candidatos IsNot Nothing).
                                                     Select(Function(cj) $"'{cj.NombreDeLaTela}' ({cj.Candidatos.Count} hkaSkeletons)"))
        For Each nm In nombres
            Dim primero As String = Nothing, distinto = False, indefinido As String = Nothing
            For Each c In corridas
                Dim v As String = Nothing
                If Not c.Observable.TryGetValue(nm, v) Then v = "-"
                If primero Is Nothing Then
                    primero = v
                ElseIf v <> primero Then
                    distinto = True
                End If
                Dim m As String = Nothing
                If indefinido Is Nothing AndAlso c.Indefinido.TryGetValue(nm, m) Then indefinido = m
            Next
            If indefinido IsNot Nothing Then
                r.NombresNoDefinidos(nm) = indefinido
            ElseIf distinto Then
                r.NombresNoDefinidos(nm) = $"the CK picks the hkaSkeleton of cloth {candidatos} by memory address (CK 0x1420E9806..8C4) and node '{nm}' is not the same with each of them"
            End If
        Next
        Return r
    End Function

    ''' <summary>pre-S7 paso 12i (ronda 12-4 del revisor, rev12-13): the table <c>[ced+0x38]</c> of the CED's hkaSkeletons as the CK's load fills
    ''' it: every first-level variant of class «hkaSkeleton», in order (CK <c>0x1420E2F43..3019</c>), inserted by CK <c>0x1420E6400</c>
    ''' (<c>0x1420E2FAF</c>) keyed by the POINTER of the object; a key already in the table is found walking its chain and nothing is added
    ''' (CK <c>0x1420E645A..AC</c>; re_cloth_12e.md §4). <paramref name="variantes"/>: per variant, the identity of the object it points to
    ''' (two variants to the same object have the same one) and the skeleton; the result keeps the FIRST variant of each object.</summary>
    Public Function TablaDeEsqueletos(Of T)(variantes As IEnumerable(Of (Objeto As Integer, Esqueleto As T))) As List(Of (Objeto As Integer, Esqueleto As T))
        Dim r As New List(Of (Objeto As Integer, Esqueleto As T))
        If variantes Is Nothing Then Return r
        Dim enLaTabla As New HashSet(Of Integer)
        For Each v In variantes
            If enLaTabla.Add(v.Objeto) Then r.Add(v)
        Next
        Return r
    End Function

    ''' <summary>pre-S7 paso 12i (rev12-13): the <see cref="ConjuntoDeTela"/> of the transform set definition <paramref name="definicion"/> of
    ''' the hclClothData <paramref name="nombreDeLaTela"/> over <paramref name="tabla"/> (<see cref="TablaDeEsqueletos"/>): its hkaSkeleton is the
    ''' first one of the table whose name is a PREFIX of the definition's (CK <c>0x1420E9806..8C4</c>, strncmp(definition, skeleton,
    ''' strlen(skeleton)) CK <c>0x1420E9875..891</c>). None: Nothing (no bone is created, CK <c>0x1420E99BF</c>). One: <paramref name="armar"/> of it
    ''' (Nothing when it cannot be built, as before). Two or more: the set with every one as a candidate, in the order of the table, each with
    ''' the identity of its object (<see cref="ConjuntoDeTela.Esqueleto"/>; one that cannot be built stays as a candidate that creates nothing,
    ''' since the CK may pick it first): which one the CK takes is the order of the table, <see cref="InstanciarLaTela"/>.
    ''' <paramref name="armar"/>: the set of a skeleton, Nothing when it has no bones, parents or reference pose for all of them.</summary>
    Public Function ConjuntoDeLaDefinicion(Of T)(nombreDeLaTela As String, definicion As String, tabla As IEnumerable(Of (Objeto As Integer, Esqueleto As T)),
                                                nombreDe As Func(Of T, String), armar As Func(Of T, ConjuntoDeTela)) As ConjuntoDeTela
        If definicion Is Nothing OrElse tabla Is Nothing Then Return Nothing     ' a definition without a name is skipped, CK 0x1420E97F8..800
        Dim candidatos = tabla.Where(Function(e)
                                         Dim nm = nombreDe(e.Esqueleto)
                                         Return nm IsNot Nothing AndAlso definicion.StartsWith(nm, StringComparison.Ordinal)
                                     End Function).ToList()
        If candidatos.Count = 0 Then Return Nothing
        If candidatos.Count = 1 Then Return armar(candidatos(0).Esqueleto)
        Return New ConjuntoDeTela With {.NombreDeLaTela = nombreDeLaTela, .Candidatos = candidatos.Select(
            Function(e)
                Dim cj = If(armar(e.Esqueleto), New ConjuntoDeTela With {.NombreDeLaTela = nombreDeLaTela, .Nombres = Array.Empty(Of String)(),
                    .Padres = Array.Empty(Of Integer)(), .Referencia = New List(Of Single())(), .Usados = Array.Empty(Of Boolean)()})
                cj.Esqueleto = e.Objeto
                Return cj
            End Function).ToList()}
    End Function

    ''' <summary>pre-S7 paso 12h (ronda 12-3 del revisor, rev12-12): the choices the CK can make for the sets with candidates. Every transform
    ''' set of the CED picks over ONE table, <c>[ced+0x38]</c> (keyed by each hkaSkeleton's address, filled by CK <c>0x1420E2F43..3019</c> and
    ''' copied in the same index order by the clone, CK <c>0x1420E3467..3500</c>), walked in index order, and takes the FIRST skeleton whose name
    ''' is a prefix of its definition's (CK <c>0x1420E9824..84D</c>, <c>0x1420E98B0..BD</c>): what the file does not define is the order of that
    ''' table (the CRC-32 of the addresses, re_cloth_12e.md §4), not one choice per set. A world is an order; its choice vector, for each set with
    ''' candidates, the position in its <see cref="ConjuntoDeTela.Candidatos"/> of the first of them in that order (by
    ''' <see cref="ConjuntoDeTela.Esqueleto"/>, the skeleton's identity). The distinct vectors are built element by element of the order: the
    ''' next skeleton that matters is a candidate of a set not yet decided (a skeleton no undecided set has changes no choice, wherever it is);
    ''' placing it decides every undecided set that has it. The future of a partial order depends only on which sets are decided and how (the
    ''' undecided ones have none of the placed skeletons), so each partial vector is expanded once: the count is the number of choice vectors
    ''' the orders realise, at most the product of (candidates + 1) per set, and no limit is set on it.</summary>
    Private Function MundosDeLaTabla(tela As TelaDelModeloA) As List(Of Integer())
        Dim juegos = tela.Conjuntos.Where(Function(cj) cj.Candidatos IsNot Nothing).
                                   Select(Function(cj) cj.Candidatos.Select(Function(c) c.Esqueleto).ToList()).ToList()
        Dim r As New List(Of Integer())
        If juegos.Count = 0 Then r.Add(Array.Empty(Of Integer)()) : Return r
        If juegos.Any(Function(l) l.Any(Function(e) e < 0) OrElse l.Distinct().Count() <> l.Count) Then
            Throw New ArgumentException("every candidate needs the identity of its hkaSkeleton (ConjuntoDeTela.Esqueleto), distinct within its set", NameOf(tela))
        End If
        Dim vistos As New HashSet(Of String)(StringComparer.Ordinal)
        Dim recorrer As Action(Of Integer()) = Nothing
        recorrer = Sub(decidido As Integer())
                       If Not vistos.Add(String.Join(",", decidido)) Then Return
                       Dim pendientes = Enumerable.Range(0, juegos.Count).Where(Function(j) decidido(j) < 0).ToList()
                       If pendientes.Count = 0 Then r.Add(decidido) : Return
                       For Each e In pendientes.SelectMany(Function(j) juegos(j)).Distinct().ToList()
                           Dim d = CType(decidido.Clone(), Integer())
                           For Each j In pendientes
                               Dim k = juegos(j).IndexOf(e)
                               If k >= 0 Then d(j) = k
                           Next
                           recorrer(d)
                       Next
                   End Sub
        recorrer(juegos.Select(Function(l) If(l.Count = 0, 0, -1)).ToArray())     ' a set without candidates takes none (Simular skips it)
        Return r
    End Function

    ''' <summary>A node of a run of <see cref="Simular"/>: its name, its parent (a key) and its local as a token: «archivo» (the skeleton's,
    ''' untouched), «identidad» (a node the cloth creates, CK <c>0x142498B30</c>), the bits the CK writes, or «indefinido» with the reason.</summary>
    Private NotInheritable Class NodoSimulado
        Public Nombre As String
        Public Padre As String
        Public Local As String
        Public Indefinido As String
    End Class

    ''' <summary>One run of the instancing for one choice of candidates.</summary>
    Private NotInheritable Class SimulacionDeTela
        Public ReadOnly Operaciones As New List(Of OperacionDeTela)
        ''' <summary>Per name the bake can read (the node the CK's lookup finds): its chain of names and locals up to the root.</summary>
        Public ReadOnly Observable As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        ''' <summary>Per name whose chain passes through a local the CK does not define: the reason.</summary>
        Public ReadOnly Indefinido As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Public Puntero As String
    End Class

    Private Function Firma(filas As Single(), t As System.Numerics.Vector3) As String
        Return String.Join(",", filas.Concat({t.X, t.Y, t.Z}).Select(Function(x) BitConverter.SingleToUInt32Bits(x).ToString("X8")))
    End Function

    ''' <summary>One run of CK <c>0x1420E9EA0</c> over every set, with the candidate <paramref name="eleccion"/>(j) for the j-th set with
    ''' candidates (<see cref="InstanciarLaTela"/>).</summary>
    Private Function Simular(tela As TelaDelModeloA, padreDe As IReadOnlyDictionary(Of String, String), raiz As String, eleccion As Integer()) As SimulacionDeTela
        Dim s As New SimulacionDeTela()
        Dim nodos As New Dictionary(Of String, NodoSimulado)(StringComparer.Ordinal)
        For Each kv In padreDe
            nodos("s:" & kv.Key.ToLowerInvariant()) = New NodoSimulado With {.Nombre = kv.Key, .Local = "archivo",
                .Padre = If(String.IsNullOrEmpty(kv.Value), Nothing, "s:" & kv.Value.ToLowerInvariant())}
        Next
        Dim raizClave = "s:" & raiz.ToLowerInvariant()
        Dim creados As New List(Of String)
        Dim alcanzable = Function(k As String) As Boolean
                             Dim vistos As New HashSet(Of String)(StringComparer.Ordinal)
                             Dim c = k
                             While c IsNot Nothing
                                 If c = raizClave Then Return True
                                 Dim nd As NodoSimulado = Nothing
                                 If Not vistos.Add(c) OrElse Not nodos.TryGetValue(c, nd) Then Return False
                                 c = nd.Padre
                             End While
                             Return False
                         End Function
        ' the CK's lookup from the root of the 3D (CK 0x1425CDD70 -> vt[0x180]): the skeleton's node, then the created ones in order; only
        ' what hangs from the root is found
        Dim buscar = Function(nombre As String) As String
                         Dim k = "s:" & nombre.ToLowerInvariant()
                         If nodos.ContainsKey(k) AndAlso alcanzable(k) Then Return k
                         For Each c In creados
                             If String.Equals(nodos(c).Nombre, nombre, StringComparison.OrdinalIgnoreCase) AndAlso alcanzable(c) Then Return c
                         Next
                         Return Nothing
                     End Function
        Dim contador = 0, j = 0
        For Each cj0 In tela.Conjuntos
            Dim cj = cj0
            If cj0.Candidatos IsNot Nothing Then
                Dim e = eleccion(j)
                j += 1
                If e >= cj0.Candidatos.Count Then Continue For
                cj = cj0.Candidatos(e)
            End If
            Dim n = cj.Nombres.Length
            Dim claves(n - 1) As String
            Dim hallado(n - 1) As Boolean
            For i = 0 To n - 1                                                     ' loop 1, CK 0x1420EA660..8EA
                If String.IsNullOrEmpty(cj.Nombres(i)) Then Continue For
                Dim k = buscar(cj.Nombres(i))
                If k IsNot Nothing Then
                    claves(i) = k : hallado(i) = True
                ElseIf cj.Usados(i) Then                                           ' CK 0x1420EA7D0..8D3
                    contador += 1
                    k = "c:" & contador.ToString(Globalization.CultureInfo.InvariantCulture)
                    nodos(k) = New NodoSimulado With {.Nombre = cj.Nombres(i), .Local = "identidad"}
                    creados.Add(k)
                    claves(i) = k
                    s.Operaciones.Add(New OperacionDeTela With {.Tipo = TipoDeOperacionDeTela.Crear, .Clave = k, .Nombre = cj.Nombres(i)})
                End If
            Next
            Dim ancla = If(n > 0 AndAlso hallado(0), claves(0), raizClave)         ' CK 0x1420EA751..76F
            Dim raizNueva As String = Nothing
            Dim pose As List(Of Single()) = Nothing
            For i = 0 To n - 1                                                     ' loop 2, CK 0x1420EA950..B24E
                If Not cj.Usados(i) OrElse claves(i) Is Nothing Then Continue For
                Dim p = cj.Padres(i)
                If p <> -1 AndAlso (p < 0 OrElse p >= n) Then                      ' CK 0x1420EAA86, 0x1420EAAD6..ADD, 0x1420EAB46
                    s.Puntero = $"cloth '{cj.NombreDeLaTela}': the parent index {p} of bone '{cj.Nombres(i)}' is outside its {n} bones: the CK reads its node array past the end, calls a virtual of what it finds and attaches to it (CK 0x1420EAA86..B46); nothing of the scene of model A is defined"
                    Return s
                End If
                Dim padre = If(p >= 0, claves(p), Nothing)
                Dim filas As Single() = Nothing
                Dim t As System.Numerics.Vector3
                Dim motivo As String = Nothing
                If padre IsNot Nothing Then
                    Dim l = LocalDeLaTela(cj.Referencia(i))
                    filas = l.Filas : t = l.T
                Else                                                               ' the branch without a parent, CK 0x1420EAE74..B22F
                    If pose Is Nothing Then pose = HkaSkeletonUtils.PoseDeModelo(cj.Padres, cj.Referencia)
                    If raizNueva Is Nothing Then                                   ' CK 0x1420EAE74..F17, once per set
                        contador += 1
                        raizNueva = "c:" & contador.ToString(Globalization.CultureInfo.InvariantCulture)
                        nodos(raizNueva) = New NodoSimulado With {.Nombre = cj.NombreDeLaTela, .Local = "identidad", .Padre = ancla}
                        creados.Add(raizNueva)
                        s.Operaciones.Add(New OperacionDeTela With {.Tipo = TipoDeOperacionDeTela.Crear, .Clave = raizNueva, .Nombre = cj.NombreDeLaTela})
                        s.Operaciones.Add(New OperacionDeTela With {.Tipo = TipoDeOperacionDeTela.Colgar, .Clave = raizNueva, .ClavePadre = ancla})   ' CK 0x1420EAF29..3C
                    End If
                    padre = raizNueva
                    If pose(i) Is Nothing Then
                        motivo = $"cloth '{cj.NombreDeLaTela}': bone '{cj.Nombres(i)}' has no parent in the scene and its model pose reads a parent index that is not before its bone (CK 0x141E70430 reads an output it has not written)"
                    Else
                        Dim l = LocalDeLaTela(pose(i))
                        filas = l.Filas : t = l.T
                    End If
                End If
                nodos(claves(i)).Padre = padre                                     ' AttachChild CK 0x1420EAB46 / 0x1420EAFA6..B000
                s.Operaciones.Add(New OperacionDeTela With {.Tipo = TipoDeOperacionDeTela.Colgar, .Clave = claves(i), .ClavePadre = padre})
                If motivo Is Nothing Then
                    nodos(claves(i)).Local = Firma(filas, t)
                    nodos(claves(i)).Indefinido = Nothing
                    s.Operaciones.Add(New OperacionDeTela With {.Tipo = TipoDeOperacionDeTela.Local, .Clave = claves(i), .Filas = filas, .T = t})
                Else
                    nodos(claves(i)).Local = "indefinido"
                    nodos(claves(i)).Indefinido = motivo
                End If
            Next
        Next
        ' what the bake can read by name: the node the lookup finds, with its chain of locals to the root
        For Each kv In nodos
            If buscar(kv.Value.Nombre) <> kv.Key Then Continue For
            Dim partes As New List(Of String)
            Dim indef As String = Nothing
            Dim c = kv.Key
            Dim vistos As New HashSet(Of String)(StringComparer.Ordinal)
            While c IsNot Nothing AndAlso vistos.Add(c)
                Dim nd = nodos(c)
                partes.Add(nd.Nombre.ToLowerInvariant() & "=" & nd.Local)
                If indef Is Nothing AndAlso nd.Indefinido IsNot Nothing Then indef = If(c = kv.Key, nd.Indefinido, $"{nd.Indefinido}; '{kv.Value.Nombre}' hangs from '{nd.Nombre}'")
                c = nd.Padre
            End While
            s.Observable(kv.Value.Nombre) = String.Join("<", partes)
            If indef IsNot Nothing Then s.Indefinido(kv.Value.Nombre) = indef
        Next
        Return s
    End Function

End Module

''' <summary>pre-S7 paso 12e / 12g: the cloth of the hair of model A as CK <c>0x1420E39C0</c> / <c>0x1420E9790</c> read it: one
''' <see cref="ConjuntoDeTela"/> per hclClothData of the CED and per transform set definition of it, in that order (CK <c>0x1420E3A52..A9D</c>,
''' <c>0x1420E97D3..B82</c>). Read by FaceGenBuildPipeline (LeerTelaDelModeloA); instanced by <see cref="CkTelaDelModeloA.InstanciarLaTela"/>.</summary>
Public NotInheritable Class TelaDelModeloA
    Public ReadOnly Property Conjuntos As New List(Of ConjuntoDeTela)
End Class

''' <summary>One <c>BSClothUtils::BSTransformSet</c> of the CK (CK <c>0x1420E9A3E</c>): the hkaSkeleton of the transform set definition
''' (its bone names, parents and referencePose) and the transforms USED by the hclClothData's <c>hclSimpleMeshBoneDeformOperator</c>s.</summary>
Public NotInheritable Class ConjuntoDeTela
    ''' <summary>The hclClothData's name (<c>[cd+0x10]</c>, CK <c>0x1420E9A0B..2A</c>): the name of the root node of the branch without a parent.</summary>
    Public Property NombreDeLaTela As String
    Public Property Nombres As String()
    Public Property Padres As Integer()
    ''' <summary>The referencePose, 12 floats per bone (T xyzw, R xyzw, S xyzw).</summary>
    Public Property Referencia As List(Of Single())
    Public Property Usados As Boolean()
    ''' <summary>Not Nothing when two or more hkaSkeletons match the transform set definition: the sets the CK could build, one per candidate;
    ''' which one it builds is memory the file does not define (the order of the table keyed by the CRC-32 of each skeleton's ADDRESS, CK
    ''' <c>0x1420E9806..8C4</c> / <c>0x142003570</c>, re_cloth_12e.md §4). The other properties are then empty.</summary>
    Public Property Candidatos As List(Of ConjuntoDeTela)
    ''' <summary>pre-S7 paso 12h (rev12-12) / 12i (rev12-13): the identity of the hkaSkeleton OBJECT of a candidate (the key of the table
    ''' <c>[ced+0x38]</c> is the object's pointer, CK <c>0x1420E2FAF</c> -&gt; <c>0x1420E6400</c>; two variants to the same object are one entry,
    ''' <see cref="CkTelaDelModeloA.TablaDeEsqueletos"/>), so two sets that share a candidate pick it together in an order of the table
    ''' (<see cref="CkTelaDelModeloA.InstanciarLaTela"/>).</summary>
    Public Property Esqueleto As Integer = -1
End Class

''' <summary>pre-S7 paso 12g: an operation of the instancing of the cloth on the scene, in the CK's order: create a NiNode with the name (local
''' the identity, scale 1,0, CK <c>0x142498B30</c>), hang a node from another (AttachChild), or write a node's R and T (the scale is not
''' written). The key: «s:» + the name of a node of the skeleton in lower case, or «c:» + the number of a created node.</summary>
Public Enum TipoDeOperacionDeTela
    Crear
    Colgar
    Local
End Enum

Public Structure OperacionDeTela
    Public Tipo As TipoDeOperacionDeTela
    Public Clave As String
    Public Nombre As String
    Public ClavePadre As String
    Public Filas As Single()
    Public T As System.Numerics.Vector3
End Structure

''' <summary>pre-S7 paso 12g: what <see cref="CkTelaDelModeloA.InstanciarLaTela"/> gives the bake.</summary>
Public NotInheritable Class InstanciaDeLaTela
    ''' <summary>The operations of the first choice of candidates (the defined nodes are the same in every choice).</summary>
    Public ReadOnly Property Operaciones As New List(Of OperacionDeTela)
    ''' <summary>The names whose node the CK does not define, with the reason.</summary>
    Public ReadOnly Property NombresNoDefinidos As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
    ''' <summary>Not Nothing: nothing of the scene of model A is defined (a parent index outside [-1, n)), with the reason.</summary>
    Public Property EscenaNoDefinida As String
End Class

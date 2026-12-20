Option Strict On
Option Explicit On

Imports System.Runtime.Intrinsics
Imports NiflySharp
Imports NiflySharp.Blocks
Imports FO4_Base_Library.Havok.Physics

''' <summary>pre-S7 T1 F1-1 (propuesta_pre_s7.md §2.1.1-§2.1.7, §2.5 F1-1): THE ENGINE'S WORLD COMPOSITOR, ONE SEAT for both games and both
''' Creation Kits. Every product of a parent world by a local that the engine makes goes through <see cref="Compose"/>; the world of a
''' NiAVObject of a NIF through <see cref="World"/>; the skin palettes through <see cref="PaletteFo4"/>, <see cref="PaletteSse"/> and
''' <see cref="BakePaletteFo4"/>; NiBillboardNode's turn to the camera through <see cref="BillboardWorld"/>. The NiTransform is the one of
''' <c>ConjuntoDeTransforms.vb</c> (<see cref="NiTransformDelMotor"/>: three 16-byte rows of the NiMatrix3 in the app's convention M, the
''' translation, the scale), reused, not duplicated.
''' <list type="bullet">
''' <item><b>operator*</b>: FO4 <c>0x140344820</c> = <c>ConjuntoDeTransforms.ComponerNiTransform</c>; SSE <c>0x1403059A0</c>, the same R and T in bits
''' with S = <c>B.s · A.s</c> (<c>0x1403059B8..9CD</c>) where FO4 adds +0,0 (re_dospadres §2.2: the sign of a zero). The two Creation Kits'
''' (FO4 CK <c>0x140338B40</c>, CK SSE <c>0x141AC9D30</c>) give the games' bits (§2.1.2, emu_ck: 0 of 20.000); BSFlattenedBoneTree composes with the
''' same law (§2.1.3, emu_fbt: 20.000 / 20.000).</item>
''' <item><b>UpdateWorldData</b> (FO4 <c>0x1416C8AC0</c>, SSE <c>0x140EEBF40</c> / <c>0x140EEC1A0</c>): no parent, the local; FO4 bit 45 of
''' <c>[+0x108]</c> / SSE bit 9 of <c>[+0xF4]</c>, the parent's world; else operator*(parent world, local). The census of the 61 / 65 classes
''' (re_dospadres <c>census_uwd_*.txt</c>, read again in paso 1) leaves two classes with a world of their own: <b>BSValueNode</b> (FO4
''' <c>0x1417C5D50</c>, SSE <c>0x140FD36E0</c>: with bit 0 of its Value Node Flags, BillboardWorldZ, the world rotation becomes
''' NiMatrix3::IDENTITY) and <b>NiParticleSystem</b> with BSStripParticleSystem and NiMeshParticleSystem: their UpdateWorldData slot is a
''' <c>ret</c> (FO4 <c>0x141776AF0</c>, SSE <c>0x140F99E20</c>), but their own downward pass (FO4 slot 48 <c>0x1417768F0</c>, SSE slot 44
''' <c>0x140F99A30</c>) writes the world itself (FO4 <c>0x141776E50</c>, SSE <c>0x140F99F40</c>): with the file's World Space, R = identity,
''' T = 0 and S = the parent's world scale times the local one; without it, NiAVObject's three branches (see
''' <see cref="UpdateWorldOf"/>). NiBillboardNode's own
''' (FO4 <c>0x1416DBAE0</c>, SSE <c>0x140F02F60</c>) writes T and S and turns to the camera only with one: without a camera the app takes the
''' file's rotation through operator* (decision P5-b of 2-dec), with one <see cref="BillboardWorld"/>. The rest (cameras, lights, NiBSPNode,
''' NiParticleMeshes, BSGeometry, DebrisInstanceNode) call the NiAVObject one and write other fields (read in paso 1: no store to the world).
''' The collision branch of SSE (<c>[+0x40]</c>) composes, at rest, as a NiNode (decision P3, §2.1.8).</item>
''' <item><b>The previous world</b> (re_dospadres §2.6; read only by the motion vectors, ENGINE_MOTION_VECTORS - the app has neither TAA nor
''' motion blur and never calls it; transcribed whole so the gate holds the law, as <c>EngineCameraMotionEntry</c>):
''' <see cref="UpdateWorldWithPreviousSse"/>, <see cref="UpdateWorldWithPreviousFo4"/>.</item>
''' </list>
''' Gates: ParityGate <c>engine-compositor</c> ([ec-compose], [ec-uwd], [ec-palette-fo4], [ec-palette-bake], [ec-palette-sse], [ec-flat],
''' [ec-billboard], [ec-world]) against the exes' bits exported by <c>C:\RE-Tooling\docs\pre_s7_s7\oraculos\exportar_ec.py</c>. Mutant
''' (Debug): <c>ec-sse-plus-zero</c> (SSE with FO4's +0,0) in <see cref="Compose"/>.</summary>
Friend Module EngineCompositor

    ' =================================================================================================================================
    ' 1. operator*
    ' =================================================================================================================================

    ''' <summary><c>NiTransform::operator*(p, l)</c> of the game whose laws apply (<paramref name="sse"/> = <c>NifSceneVisibility.TracedEngine</c>
    ''' of the NIF: True Skyrim SE, False Fallout 4, Nothing a version of no traced game - composed with Fallout 4's, rv-26). FO4
    ''' <c>0x140344820</c> = <c>ConjuntoDeTransforms.ComponerNiTransform</c> (its S is <c>(L.s · P.s) + 0,0</c>, <c>0x140344966</c> /
    ''' <c>0x140344955</c> / <c>0x140344972</c>); SSE <c>0x1403059A0</c>: R and T the same bits (re_dospadres §2.2, emu_world 20.000 / 20.000)
    ''' and S = <c>B.s · A.s</c> (<c>0x1403059B8..9CD</c>), without the +0,0.</summary>
    Friend Function Compose(p As NiTransformDelMotor, l As NiTransformDelMotor, sse As Boolean?) As NiTransformDelMotor
        Dim r = ConjuntoDeTransforms.ComponerNiTransform(p, l)
        If sse.GetValueOrDefault() Then
#If DEBUG Then
            ' ParityGate engine-compositor's directed mutant: Skyrim SE with Fallout 4's +0,0 (dies in [ec-compose], the 1 in 7 pairs whose
            ' scale product is a negative zero).
            If Fo4GBufferConstants.GateMutantOn("ec-sse-plus-zero") Then Return r
#End If
            r.S = l.S * p.S
        End If
        Return r
    End Function

    ' =================================================================================================================================
    ' 2. UpdateWorldData: the three branches
    ' =================================================================================================================================

    ''' <summary>NiAVObject::UpdateWorldData without update data (FO4 <c>0x1416C8AC0</c> with <c>rdx</c> 0, SSE <c>0x140EEC1A0</c> / the body of
    ''' <c>0x140EEBF40</c>): no parent (FO4 <c>[+0x28]</c> null, <c>0x1416C8BD6</c> -&gt; <c>0x1416C8D66</c>; SSE <c>[+0x30]</c>,
    ''' <c>0x140EEBFE2</c> -&gt; <c>0x140EEC087</c>) the local; <paramref name="copyParent"/> (FO4 bit 45 of <c>[+0x108]</c>, <c>0x1416C8BE7</c>: a
    ''' file cannot set it, LoadBinary masks the file's flags to 24 bits, <c>0x1416C823D..8254</c>; SSE bit 9 of <c>[+0xF4]</c>,
    ''' <c>0x140EEBFE8..BFF7</c>, the file's, kept by LoadBinary <c>0x140EE05DA..05EC</c> / <c>0x140EE064F..665</c>) the parent's world; else
    ''' <see cref="Compose"/>(parent world, local) (FO4 <c>0x1416C8CAD</c>, SSE <c>0x140EEC042</c>).
    ''' <para>⛔ <c>ConjuntoDeTransforms.ActualizarMundoDelNodo</c> (physics, a paused chapter) holds the same three branches for Fallout 4; it is
    ''' not touched here (declared to the coordinator: it can call this seat when the chapter reopens).</para></summary>
    Friend Function UpdateWorld(parentWorld As NiTransformDelMotor?, local As NiTransformDelMotor, copyParent As Boolean,
                                sse As Boolean?) As NiTransformDelMotor
        If Not parentWorld.HasValue Then Return local
        If copyParent Then Return parentWorld.Value
        Return Compose(parentWorld.Value, local, sse)
    End Function

    ''' <summary>The NiTransform the NiAVObject constructor writes to the world (and the local and the previous world): FO4 <c>0x1416C91F0</c>
    ''' -&gt; <c>0x1416B6A50</c> (rows <c>0x1429248D0</c> / <c>0x142924750</c> / <c>0x142924A50</c> = (1,0,0,0) (0,1,0,0) (0,0,1,0), T
    ''' NiPoint3::ZERO <c>0x143448450</c>, S 1,0); SSE <c>0x140EE10B0</c> -&gt; <c>0x140EF5B60</c> (the identity).</summary>
    Friend ReadOnly Property ConstructorWorld As NiTransformDelMotor
        Get
            Dim r As NiTransformDelMotor
            r.F0 = Vector128.Create(1.0F, 0.0F, 0.0F, 0.0F)
            r.F1 = Vector128.Create(0.0F, 1.0F, 0.0F, 0.0F)
            r.F2 = Vector128.Create(0.0F, 0.0F, 1.0F, 0.0F)
            r.T = Vector128(Of Single).Zero
            r.S = 1.0F
            Return r
        End Get
    End Property

    ''' <summary>The local of a NiAVObject as the loader stores it (FO4 NiAVObject::LoadBinary <c>0x1416C81E0</c> -&gt; <c>0x1416B92A0</c>: the
    ''' file's 9 floats as rows of 16 bytes with w = 0, NiflySharp's Matrix33 M11..M33 being those rows; T; S), exactly.</summary>
    Friend Function LocalOf(o As NiAVObject) As NiTransformDelMotor
        Dim r As NiTransformDelMotor
        Dim m = o.Rotation
        r.F0 = Vector128.Create(m.M11, m.M12, m.M13, 0.0F)
        r.F1 = Vector128.Create(m.M21, m.M22, m.M23, 0.0F)
        r.F2 = Vector128.Create(m.M31, m.M32, m.M33, 0.0F)
        r.T = Vector128.Create(o.Translation.X, o.Translation.Y, o.Translation.Z, 0.0F)
        r.S = o.Scale
        Return r
    End Function

    ''' <summary>The world of one NiAVObject from its parent's world (Nothing: none), by the class's UpdateWorldData (see the module):
    ''' NiParticleSystem and its subclasses by their downward pass (FO4 <c>0x1417768F0</c> -&gt; <c>0x141776E50</c>, SSE <c>0x140F99A30</c> -&gt;
    ''' <c>0x140F99F40</c>), whose World Space byte (FO4 <c>[+0x19E]</c>, SSE <c>[+0x192]</c>) LoadBinary sets from the file's World Space
    ''' (FO4 <c>0x141775D79..D83</c>, SSE <c>0x140F98FA4</c>: setne on the byte after the base's fields): with it, R := NiMatrix3::IDENTITY (FO4 rows
    ''' <c>0x142F4C490</c>, SSE <c>0x1420CED98</c>), T := NiPoint3::ZERO (FO4 <c>0x143448450</c>, SSE <c>0x14331C458</c>) and S := (the parent's
    ''' world scale, or 1,0 without a parent) · the local scale (FO4 <c>0x141776EBD..ECA</c> / <c>0x141776ED3..EE0</c>, SSE <c>0x140F99FAB..FB8</c> /
    ''' <c>0x140F99FC1..FCE</c>); without it the NiAVObject one (FO4 <c>jmp 0x1416D5A00</c>, SSE <c>jmp 0x140EEBF40</c>). The pass skips the world
    ''' when its update data carry bit 1 (FO4 <c>[data+0x10]</c>, SSE <c>[data+4]</c>): a world at rest is the one of an update without it.
    ''' Every other class: the three branches (SSE: bit 9 of the file's flags; FO4: never); BSValueNode then, with BillboardWorldZ, the identity
    ''' rotation (FO4 <c>0x1417C5D5E..D87</c>, SSE <c>0x140FD36EE..716</c>).</summary>
    Friend Function UpdateWorldOf(o As NiAVObject, parentWorld As NiTransformDelMotor?, sse As Boolean?) As NiTransformDelMotor
        Return UpdateWorldOf(o, LocalOf(o), parentWorld, sse)
    End Function

    ''' <summary><see cref="UpdateWorldOf"/> with the object's local as the engine holds it now (<paramref name="local"/>), not the file's: a
    ''' writer after the load replaced it (the connect point's hang, FO4 0x14186E3C0..4FB; ConnectPointTreeLaw). The particle system's world
    ''' scale takes that local's scale (the same field, FO4 0x141776ED3..EE0).</summary>
    Friend Function UpdateWorldOf(o As NiAVObject, local As NiTransformDelMotor, parentWorld As NiTransformDelMotor?, sse As Boolean?) As NiTransformDelMotor
        Dim ps = TryCast(o, NiParticleSystem)
        Dim espacioDeMundo = ps IsNot Nothing AndAlso ps.WorldSpace.RawValue <> 0UI
#If DEBUG Then
        ' ParityGate ordered-group-key [og-sphere] directed mutant (pre-S7 paso 9: moved here from NifSceneVisibility.Fo4ParticleBound, the
        ' seat of that world): World Space ignored, the system placed as any NiAVObject.
        If Fo4GBufferConstants.GateMutantOn("og-fo4-particle-placed") Then espacioDeMundo = False
#End If
        If espacioDeMundo Then
            Dim id = ConstructorWorld
            id.S = If(parentWorld.HasValue, parentWorld.Value.S, 1.0F) * local.S
            Return id
        End If
        Dim copyParent = sse.GetValueOrDefault() AndAlso (o.Flags_ui And &H200UI) <> 0UI
        Dim w = UpdateWorld(parentWorld, local, copyParent, sse)
        Dim v = TryCast(o, BSValueNode)
        If v IsNot Nothing AndAlso (CByte(v.ValueNodeFlags) And 1) <> 0 Then
            ' FO4 [+0x140] / SSE [+0x128] = the file's Value Node Flags (LoadBinary FO4 0x1417C58C0 / SSE 0x140FD32A0: after Value, 1 byte); bit 0:
            ' FO4 movups rows 0x142F4C490 / 4A0 / 4B0 to +0x70 / +0x80 / +0x90, SSE the 9 floats of NiMatrix3::IDENTITY 0x1420CED98 to +0x7C.
            Dim id = ConstructorWorld
            w.F0 = id.F0 : w.F1 = id.F1 : w.F2 = id.F2
        End If
        Return w
    End Function

    ' =================================================================================================================================
    ' 3. World of an object of a NIF
    ' =================================================================================================================================

    ''' <summary>The world of <paramref name="obj"/> as the engine's update leaves it at rest: top-down along the engine's chain of parents
    ''' (<see cref="NifLinkLaw.Link"/>: the LAST NiNode that links each block), one Link per call and no cache (WM edits the NIF), each level
    ''' by its class's UpdateWorldData (<see cref="UpdateWorldOf"/>), the game from <c>NifSceneVisibility.TracedEngine</c>. Without a camera:
    ''' a NiBillboardNode composes as a NiNode (P5-b). An object that is not a block of <paramref name="nif"/> has no parent. A chain that
    ''' comes back to a block already in it (a broken file: the engine's downward pass would not end) stops there, the block taken as
    ''' having no parent (re_dospadres §1.6: the walk keeps a visited set only as the guard of a broken file's cycles).</summary>
    Friend Function World(nif As NifFile, obj As NiAVObject) As NiTransformDelMotor
        Return World(nif, NifLinkLaw.Arbol(nif), obj, NifSceneVisibility.TracedEngine(nif))
    End Function

    ''' <summary><see cref="World"/> over a Link the caller already made (one Link per walk: rv-37, never one per step).</summary>
    Friend Function World(nif As NifFile, tree As LinkedTree, obj As NiAVObject, sse As Boolean?) As NiTransformDelMotor
        Return WorldBelow(nif, tree, obj, sse, Nothing)
    End Function

    ''' <summary>pre-S7 paso 14c (F1-6, propuesta §2.5 «MainForm 7710 (cadena manual)» and its copy NpcMountingResolver.ApplyPipboySyntheticSkin,
    ''' rv-36 table A rows 41, 42, 46, 47): <see cref="World"/> with the chain cut BELOW <paramref name="root"/> - the walk stops at the block
    ''' whose engine parent is <paramref name="root"/>, and that block composes as one without a parent (UpdateWorldData's no-parent branch:
    ''' its local, FO4 <c>0x1416C8BD6</c>, SSE <c>0x140EEBFE2</c>). The world of <paramref name="obj"/> in the frame of <paramref name="root"/>
    ''' (the root's local not composed): the bind of a rigid shape the app hangs from an anchor bone in place of its NIF's root. Nothing for
    ''' <paramref name="root"/>: <see cref="World"/>.</summary>
    Friend Function WorldBelow(nif As NifFile, tree As LinkedTree, obj As NiAVObject, sse As Boolean?, root As NiAVObject) As NiTransformDelMotor
        Dim chain As New List(Of NiAVObject)
        Dim seen As New HashSet(Of Integer)
        Dim cur = obj
        Dim idx As Integer
        While cur IsNot Nothing
            chain.Add(cur)
            If Not nif.GetBlockIndex(cur, idx) OrElse Not seen.Add(idx) Then Exit While
            Dim p = tree.Parent(idx)
            If p < 0 OrElse seen.Contains(p) Then Exit While
            If root IsNot Nothing AndAlso ReferenceEquals(nif.Blocks(p), root) Then Exit While
            cur = TryCast(nif.Blocks(p), NiAVObject)
        End While
        Dim w As NiTransformDelMotor? = Nothing
        For i = chain.Count - 1 To 0 Step -1
            w = UpdateWorldOf(chain(i), w, sse)
        Next
        Return w.Value
    End Function

    ' =================================================================================================================================
    ' 4. Transform_Class <-> NiTransformDelMotor
    ' =================================================================================================================================

    ''' <summary>Transform_Class -&gt; the engine's NiTransform, exactly (§2.5 F1-1). A uniform effective scale (<c>Scale · ScaleVector</c>,
    ''' <c>Transform_Class.EsUniformeExacta</c>) goes to the scale field with the rotation untouched; a per-axis one (FO4's FMRS of the face
    ''' bones, RaceMenu's node transforms) is folded into the 3x3 by column, the app's one convention (<c>Transform_Class</c>: L = R · diag(sv),
    ''' L[i,j] = R[i,j] · sv[j]), and the uniform <c>Scale</c> stays in the field (§2.5 F1-1: the engine keeps a per-axis scale inside the rows
    ''' of its NiMatrix3 with the scale apart, FMRS <c>0x14065F9F1..AD5</c>, and operator* composes 3x3 that need not be orthonormal). This is the
    ''' app's glue, not an engine law: that the fold by column of the app's convention gives the FMRS rows the engine writes is for the steps
    ''' that bring those scales in (F1-3, F1-H4) to prove; this step proves only the uniform branch (exact both ways, ParityGate [ec-world]).</summary>
    Friend Function ToEngine(t As Transform_Class) As NiTransformDelMotor
        Dim r As NiTransformDelMotor
        Dim m = t.Rotation
        Dim e = t.EffectiveScale
        If Transform_Class.EsUniformeExacta(e) Then
            r.F0 = Vector128.Create(m.M11, m.M12, m.M13, 0.0F)
            r.F1 = Vector128.Create(m.M21, m.M22, m.M23, 0.0F)
            r.F2 = Vector128.Create(m.M31, m.M32, m.M33, 0.0F)
            r.S = e.X
        Else
            Dim sv = t.ScaleVector
            r.F0 = Vector128.Create(m.M11 * sv.X, m.M12 * sv.Y, m.M13 * sv.Z, 0.0F)
            r.F1 = Vector128.Create(m.M21 * sv.X, m.M22 * sv.Y, m.M23 * sv.Z, 0.0F)
            r.F2 = Vector128.Create(m.M31 * sv.X, m.M32 * sv.Y, m.M33 * sv.Z, 0.0F)
            r.S = t.Scale
        End If
        r.T = Vector128.Create(t.Translation.X, t.Translation.Y, t.Translation.Z, 0.0F)
        Return r
    End Function

    ''' <summary>The engine's NiTransform -&gt; Transform_Class, exactly: the 3x3 as it is (it may carry a folded per-axis scale), the scale in
    ''' <c>Scale</c>, <c>ScaleVector</c> (1, 1, 1) (<c>NiTransformDelMotor.ATransform</c>, reused).</summary>
    Friend Function FromEngine(n As NiTransformDelMotor) As Transform_Class
        Return n.ATransform()
    End Function

    ' =================================================================================================================================
    ' 5. The skin palettes
    ' =================================================================================================================================

    ''' <summary>Fallout 4's skin palette of one bone, <c>BSSkin::Instance::UpdateBoneMatrices</c> (game <c>0x14182E190</c> = CK <c>0x142B76F40</c>;
    ''' §2.1.4, emu_pal: game = CK = law, 20.000 / 20.000). A = the bone's world, B = its <c>BSSkin::BoneData</c> NiTransform (LoadBinary
    ''' FO4 <c>0x1416D7250</c> -&gt; <c>0x1416B6CE0</c>: rows with w = 0), <paramref name="scaleEntry"/> = its record of <c>[skin+0x50]</c> (s0, s1, s2)
    ''' or Nothing without the array (FO4 <c>0x14182E36E..3B1</c>). Lanes as the exe:
    ''' <para>bs := A.s (FO4 <c>0x14182E3C5</c>); sc := (0,5 &lt; s0) ? bs · s : (bs, bs, bs), sc.w := 1,0 (<c>0x14182E3CA..440</c>: cmpltps
    ''' FO4 <c>0x142486120</c>, mask <c>0x1426A5590</c>, 1,0 <c>0x1426A5360</c>); the columns of A (the 4x4 of its rows: R rows, then (T, s)) 0..2
    ''' times sc by lanes (FO4 <c>0x14182E3D4..4AC</c>); the columns of B (<c>0x14182E3E6..4A0</c>); row i (i = 0..2) = ((Aᵢ.z · B2 + Aᵢ.x · B0) +
    ''' (Aᵢ.w · B3 + Aᵢ.y · B1)) (FO4 <c>0x140336430</c> = CK <c>0x1409154A0</c>, the same bytes). The row lanes w of A and B are the structs' own
    ''' (the exe reads its memory: 0 after a load).</para></summary>
    Friend Function PaletteFo4(world As NiTransformDelMotor, boneData As NiTransformDelMotor,
                               scaleEntry As (S0 As Single, S1 As Single, S2 As Single)?) As (R0 As Vector128(Of Single), R1 As Vector128(Of Single), R2 As Vector128(Of Single))
        Dim a = Columns(world)
        Dim bs = world.S
        Dim s = If(scaleEntry.HasValue, Vector128.Create(scaleEntry.Value.S0, scaleEntry.Value.S1, scaleEntry.Value.S2, 0.0F), Vector128(Of Single).Zero)
        Dim m = Vector128.Multiply(Vector128.Create(bs), s)
        Dim sel = If(BoneScaleArray.LaPaletaAplicaLaEscala(s.GetElement(0)), m, Vector128.Create(bs))
        Dim sc = sel.WithElement(3, 1.0F)
        Dim b = Columns(boneData)
        Return (ProdRow(Vector128.Multiply(a(0), sc), b), ProdRow(Vector128.Multiply(a(1), sc), b), ProdRow(Vector128.Multiply(a(2), sc), b))
    End Function

    ''' <summary>The columns of the 4x4 of a NiTransform's memory rows (R rows with their w lane, then (T, s)): column c = (F0[c], F1[c],
    ''' F2[c], (T, s)[c]).</summary>
    Private Function Columns(n As NiTransformDelMotor) As Vector128(Of Single)()
        Dim t3 = n.T.WithElement(3, n.S)
        Dim r(3) As Vector128(Of Single)
        For c = 0 To 3
            r(c) = Vector128.Create(n.F0.GetElement(c), n.F1.GetElement(c), n.F2.GetElement(c), t3.GetElement(c))
        Next
        Return r
    End Function

    ''' <summary><c>0x140336430</c> (= CK <c>0x1409154A0</c>) for one row a = (x, y, z, w): ((z · B2 + x · B0) + (w · B3 + y · B1)), by lanes. The
    ''' one seat of that product (pre-S7 FMRS: FaceMorphBoneLaw.EulerFo4 composes the three Euler factors with it, FO4 0x1416B921A / FO4 0x1416B923A).</summary>
    Friend Function ProdRow(a As Vector128(Of Single), b As Vector128(Of Single)()) As Vector128(Of Single)
        Dim x = Vector128.Create(a.GetElement(0)), y = Vector128.Create(a.GetElement(1))
        Dim z = Vector128.Create(a.GetElement(2)), w = Vector128.Create(a.GetElement(3))
        Dim t1 = Vector128.Add(Vector128.Multiply(w, b(3)), Vector128.Multiply(y, b(1)))
        Dim t0 = Vector128.Add(Vector128.Multiply(z, b(2)), Vector128.Multiply(x, b(0)))
        Return Vector128.Add(t0, t1)
    End Function

    ''' <summary>The FO4 Creation Kit's bake palette of one bone, <c>0x142B81F90</c> (thunk <c>0x140016194</c>; §2.1.4 C2, emu_bakepal 20.000 /
    ''' 20.000): the 3 rows UpdateBoneMatrices <c>0x142B76F40</c> left (<see cref="PaletteFo4"/>) with the row (0,0,0,1) (<c>[0x1430FEBF0]</c>)
    ''' as a 4x4 P, transposed (<c>0x142B82198..1F3</c>), times Tr = rows (1,0,0,0) (0,1,0,0) (0,0,1,0) (0 − T, 1) with T = the geometry's world
    ''' translation <c>[geo+0xA0]</c> masked to xyz (<c>[0x142F9DCE0]</c>; <c>0 − T</c> by subps, <c>0x142B821CA..D8</c>; w := 1,
    ''' <c>0x142B821FF..20E</c>) by <c>0x1409154A0</c>, transposed back (<c>0x142B8222D..275</c>): the render palette with the shape's world
    ''' translation taken out, 4 rows.</summary>
    Friend Function BakePaletteFo4(rows As (R0 As Vector128(Of Single), R1 As Vector128(Of Single), R2 As Vector128(Of Single)),
                                   geometryWorldT As Vector128(Of Single)) As Vector128(Of Single)()
        Dim k = Vector128.Create(0.0F, 0.0F, 0.0F, 1.0F)
        Dim p = {rows.R0, rows.R1, rows.R2, k}
        Dim a = Transpose(p)
        Dim t = geometryWorldT.WithElement(3, 0.0F)
        Dim neg = Vector128.Subtract(Vector128(Of Single).Zero, t).WithElement(3, 1.0F)
        Dim tr = {Vector128.Create(1.0F, 0.0F, 0.0F, 0.0F), Vector128.Create(0.0F, 1.0F, 0.0F, 0.0F), Vector128.Create(0.0F, 0.0F, 1.0F, 0.0F), neg}
        Dim o = {ProdRow(a(0), tr), ProdRow(a(1), tr), ProdRow(a(2), tr), ProdRow(a(3), tr)}
        Return Transpose(o)
    End Function

    Private Function Transpose(r As Vector128(Of Single)()) As Vector128(Of Single)()
        Dim o(3) As Vector128(Of Single)
        For c = 0 To 3
            o(c) = Vector128.Create(r(0).GetElement(c), r(1).GetElement(c), r(2).GetElement(c), r(3).GetElement(c))
        Next
        Return o
    End Function

    ''' <summary>Skyrim SE's skin palette of one bone, <c>UpdateBoneMatrices</c> <c>0x141015800</c> (§2.1.5): per bone W =
    ''' <c>0x1403059A0</c>(the bone's world <c>[r14]</c>, the NiSkinData bone transform <c>r12</c>) (<c>0x141015B24</c>) and the rows
    ''' (<c>0x141015B33..BFD</c>) row r = (R(0, r) · s, R(1, r) · s, R(2, r) · s, t.r) in the app's convention M (the SSE NiTransform packs M
    ''' transposed), s = W's scale (<c>mulss</c> p, s). SSE has no per-bone scale in the skin. The two operator* before the loop write a
    ''' temporary the loop overwrites before reading it.</summary>
    Friend Function PaletteSse(world As NiTransformDelMotor, skinBone As NiTransformDelMotor) As (R0 As Vector128(Of Single), R1 As Vector128(Of Single), R2 As Vector128(Of Single))
        Dim w = Compose(world, skinBone, True)
        Dim s = w.S
        Dim fila = Function(r As Integer) Vector128.Create(w.F0.GetElement(r) * s, w.F1.GetElement(r) * s, w.F2.GetElement(r) * s, w.T.GetElement(r))
        Return (fila(0), fila(1), fila(2))
    End Function

    ' =================================================================================================================================
    ' 6. NiBillboardNode: the turn to the camera
    ' =================================================================================================================================

    ''' <summary>NiBillboardNode's world with the turn to the camera (P5, §2.1.6): SSE <c>RotateToCamera</c> <c>0x140F030A0</c> (from OnVisible
    ''' <c>0x140F041D0</c>, slot 52 of vt <c>0x14186A6B0</c>), FO4 <c>0x1416DBC80</c> (from UpdateWorldData <c>0x1416DBAE0</c> with update data
    ''' carrying a camera). The head is operator* (parent ∘ local; no parent: the identity, SSE <c>0x140EF5B60</c>; FO4's with its +0,0); the mode is
    ''' <paramref name="mode"/> &amp; 7 (SSE <c>[+0x128]</c>, FO4 <c>[+0x140]</c>: the file's Billboard Mode). The transcription, operation by
    ''' operation (sums and products in the exe's order, negations, thresholds, NaN by <c>comiss</c>), is <c>law</c> / <c>helper</c> / <c>sincos</c>
    ''' of <c>C:\RE-Tooling\docs\pre_s7\scripts\emu_billboard_sse.py</c> and <c>law_fo4</c> / <c>fo4_helper</c> / <c>make_rot</c> /
    ''' <c>sincos_fo4</c> of <c>emu_billboard_fo4.py</c> (unicorn against the exes: 2.500 per mode x 8 modes and 20.000 sincos, 0 differences in
    ''' each game), written here in the SSE packed layout of that law (packed[3i+j] = M(j,i)) and returned in the app's M. Sincos: SSE
    ''' <c>0x1415A8050</c> = <c>Havok.Motor.SenoDelMotor.SinCos</c>, FO4 <c>0x1404E8390</c> = <c>QuaternionLaw.Fo4RollSinCos</c> (one seat each,
    ''' rv-74); acosf: the import <c>api-ms-win-crt-math-l1-1-0.dll!acosf</c> (SSE IAT <c>0x1417C8DE8</c>, FO4 thunk <c>0x1422C4882</c>) =
    ''' <c>MathF.Acos</c> (rv-99, the one seat of the CRT). The camera is the view's (a design input of the app, rig aware).</summary>
    Friend Function BillboardWorld(parentWorld As NiTransformDelMotor?, local As NiTransformDelMotor, mode As UShort,
                                   camera As NiTransformDelMotor, sse As Boolean) As NiTransformDelMotor
        Dim w = Compose(If(parentWorld, ConstructorWorld), local, sse)
        Dim wr = Packed(w)
        Dim wt = {w.T.GetElement(0), w.T.GetElement(1), w.T.GetElement(2)}
        Dim c = Packed(camera)
        Dim ct = {camera.T.GetElement(0), camera.T.GetElement(1), camera.T.GetElement(2)}
        Dim m = {1.0F, 0.0F, 0.0F, 0.0F, 1.0F, 0.0F, 0.0F, 0.0F, 1.0F}
        Dim md = mode And 7US
        Dim a As Single() = Nothing, bv As Single() = Nothing, cv As Single() = Nothing
        Select Case md
            Case 0US, 3US
                If md = 3US Then
                    If Not Helper(wt, c, ct, sse, a, bv, cv) Then Return FromPacked(M3(wr, m), wt, w.S)
                Else
                    a = {Neg(c(0)), Neg(c(3)), Neg(c(6))} : bv = {c(1), c(4), c(7)} : cv = {c(2), c(5), c(8)}
                End If
                Dim u0 = (wr(3) * a(1) + wr(0) * a(0)) + wr(6) * a(2)
                Dim u1 = (wr(4) * a(1) + wr(1) * a(0)) + wr(7) * a(2)
                Dim u2 = (wr(5) * a(1) + wr(2) * a(0)) + wr(8) * a(2)
                Dim v0 = (wr(0) * bv(0) + wr(3) * bv(1)) + wr(6) * bv(2)
                Dim v1 = (wr(1) * bv(0) + wr(4) * bv(1)) + wr(7) * bv(2)
                Dim v2 = (wr(2) * bv(0) + wr(5) * bv(1)) + wr(8) * bv(2)
                Dim t0 = (wr(0) * cv(0) + wr(3) * cv(1)) + wr(6) * cv(2)
                Dim t1 = (wr(1) * cv(0) + wr(4) * cv(1)) + wr(7) * cv(2)
                Dim t2 = (wr(2) * cv(0) + wr(5) * cv(1)) + wr(8) * cv(2)
                Dim l = MathF.Sqrt(t1 * t1 + v1 * v1)
                If l > Eps6 Then
                    Dim r = 1.0F / l
                    Dim s = v1 * r
                    Dim n = Neg(t1 * r)
                    m(0) = t0 * s + n * v0 : m(3) = t1 * s + v1 * n : m(4) = v1 * s - t1 * n
                    m(6) = t2 * s + v2 * n : m(1) = s * v0 - t0 * n : m(7) = v2 * s - t2 * n
                Else
                    m(0) = Neg(t0) : m(3) = Neg(t1) : m(6) = Neg(t2) : m(1) = Neg(v0) : m(4) = Neg(v1) : m(7) = Neg(v2)
                End If
                m(2) = u0 : m(5) = u1 : m(8) = u2
            Case 1US, 5US
                If md = 5US Then wr = {1.0F, 0.0F, 0.0F, 0.0F, 1.0F, 0.0F, 0.0F, 0.0F, 1.0F}
                Dim d = {ct(0) - wt(0), ct(1) - wt(1), ct(2) - wt(2)}
                Dim inv = 1.0F / w.S
                Dim av As Single, bb As Single
                If md = 1US Then
                    av = ((d(1) * wr(3) + d(0) * wr(0)) + d(2) * wr(6)) * inv
                    bb = ((d(1) * wr(5) + d(0) * wr(2)) + d(2) * wr(8)) * inv
                Else
                    av = ((d(1) * wr(3) + d(0) * wr(0)) + d(2) * wr(6)) * inv
                    bb = ((d(1) * wr(4) + d(0) * wr(1)) + d(2) * wr(7)) * inv
                End If
                Dim l = MathF.Sqrt(bb * bb + av * av)
                If Not Lt(l, Eps12) Then
                    Dim k = 1.0F / l
                    If md = 1US Then
                        m = {k * bb, 0.0F, k * av, 0.0F, 1.0F, 0.0F, Neg(k * av), 0.0F, k * bb}
                    Else
                        m = {Neg(bb * k), av * k, 0.0F, av * k, bb * k, 0.0F, 0.0F, 0.0F, 1.0F}
                    End If
                End If
            Case 2US, 4US
                If md = 4US Then
                    If Not Helper(wt, c, ct, sse, a, bv, cv) Then Return FromPacked(M3(wr, m), wt, w.S)
                Else
                    a = {Neg(c(0)), Neg(c(3)), Neg(c(6))} : bv = {c(1), c(4), c(7)} : cv = {c(2), c(5), c(8)}
                End If
                m(0) = (cv(1) * wr(3) + cv(0) * wr(0)) + cv(2) * wr(6)
                m(3) = (wr(4) * cv(1) + wr(1) * cv(0)) + wr(7) * cv(2)
                m(6) = (wr(5) * cv(1) + wr(2) * cv(0)) + wr(8) * cv(2)
                m(1) = (bv(1) * wr(3) + bv(0) * wr(0)) + bv(2) * wr(6)
                m(4) = (wr(4) * bv(1) + wr(1) * bv(0)) + wr(7) * bv(2)
                m(7) = (wr(5) * bv(1) + wr(2) * bv(0)) + wr(8) * bv(2)
                m(2) = (a(1) * wr(3) + a(0) * wr(0)) + a(2) * wr(6)
                m(5) = (a(1) * wr(4) + a(0) * wr(1)) + a(2) * wr(7)
                m(8) = (a(1) * wr(5) + a(0) * wr(2)) + a(2) * wr(8)
        End Select
        Return FromPacked(M3(wr, m), wt, w.S)
    End Function

    ' The thresholds of the law (emu_billboard_sse.py / _fo4.py: the exes' constants): 1e-6 (SSE 0x141B5BDB0), 1e-12 (SSE 0x141A4AEF8),
    ' 1e-3 (the helper's squared distance), 0x3F7FFFEF (the helper's dot), pi.
    Private ReadOnly Eps6 As Single = BitConverter.UInt32BitsToSingle(&H358637BDUI)
    Private ReadOnly Eps12 As Single = BitConverter.UInt32BitsToSingle(&H2B8CBCCCUI)
    Private ReadOnly E3 As Single = BitConverter.UInt32BitsToSingle(&H3A83126FUI)
    Private ReadOnly DotMax As Single = BitConverter.UInt32BitsToSingle(&H3F7FFFEFUI)
    Private ReadOnly PiF As Single = BitConverter.UInt32BitsToSingle(&H40490FDBUI)

    ''' <summary>comiss + jb / jbe: true also when unordered (CF = 1).</summary>
    Private Function Lt(a As Single, b As Single) As Boolean
        Return Not (a >= b)
    End Function

    Private Function Le(a As Single, b As Single) As Boolean
        Return Not (a > b)
    End Function

    ''' <summary>The sign bit flipped (xorps with the sign mask), also on a NaN. One seat (pre-S7 FMRS: FaceMorphBoneLaw.EulerFo4's negated
    ''' angles, 0x1416B90EB / 0x1416B914D / 0x1416B919E).</summary>
    Friend Function Neg(a As Single) As Single
        Return BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(a) Xor Integer.MinValue)
    End Function

    ''' <summary>A NiTransform's 3x3 in the SSE packed layout: packed[3i+j] = M(j,i) = row j lane i.</summary>
    Private Function Packed(n As NiTransformDelMotor) As Single()
        Return {n.F0.GetElement(0), n.F1.GetElement(0), n.F2.GetElement(0),
                n.F0.GetElement(1), n.F1.GetElement(1), n.F2.GetElement(1),
                n.F0.GetElement(2), n.F1.GetElement(2), n.F2.GetElement(2)}
    End Function

    Private Function FromPacked(p As Single(), t As Single(), s As Single) As NiTransformDelMotor
        Dim r As NiTransformDelMotor
        r.F0 = Vector128.Create(p(0), p(3), p(6), 0.0F)
        r.F1 = Vector128.Create(p(1), p(4), p(7), 0.0F)
        r.F2 = Vector128.Create(p(2), p(5), p(8), 0.0F)
        r.T = Vector128.Create(t(0), t(1), t(2), 0.0F)
        r.S = s
        Return r
    End Function

    ''' <summary>SSE <c>0x1401D6580</c> on packed 3x3: out[i][j] = (a[i][0] b[0][j] + a[i][1] b[1][j]) + a[i][2] b[2][j].</summary>
    Private Function M3(a As Single(), b As Single()) As Single()
        Dim o(8) As Single
        For i = 0 To 2
            For j = 0 To 2
                o(3 * i + j) = (a(3 * i) * b(j) + a(3 * i + 1) * b(3 + j)) + a(3 * i + 2) * b(6 + j)
            Next
        Next
        Return o
    End Function

    ''' <summary>The helper of modes 3 and 4: SSE <c>0x140F03CF0</c> (<c>helper</c>), FO4 <c>0x1416DC920</c> with the rotation builder
    ''' <c>0x1416DCF40</c> (<c>fo4_helper</c> / <c>make_rot</c>). False: the camera is too near (the squared distance below 1e-3), the node keeps
    ''' its composed rotation.</summary>
    Private Function Helper(wt As Single(), c As Single(), ct As Single(), sse As Boolean, ByRef a As Single(), ByRef bv As Single(), ByRef cv As Single()) As Boolean
        Dim d = {ct(0) - wt(0), ct(1) - wt(1), ct(2) - wt(2)}
        Dim q = (d(1) * d(1) + d(0) * d(0)) + d(2) * d(2)
        If Not (q >= E3) Then Return False
        Dim l = MathF.Sqrt(q)
        Dim fv As Single()
        If l > Eps6 Then
            Dim r = 1.0F / l
            fv = {r * d(0), r * d(1), r * d(2)}
        Else
            fv = {0.0F, 0.0F, 0.0F}
        End If
        Dim ca = {Neg(c(0)), Neg(c(3)), Neg(c(6))}
        Dim cb = {c(1), c(4), c(7)}
        Dim cc = {c(2), c(5), c(8)}
        Dim dot = (ca(0) * fv(0) + ca(1) * fv(1)) + ca(2) * fv(2)
        If dot >= DotMax Then a = ca : bv = cb : cv = cc : Return True
        Dim ang As Single
        If Le(dot, -1.0F) Then
            ang = PiF
        ElseIf dot >= 1.0F Then
            ang = 0.0F
        Else
            ang = MathF.Acos(dot)
        End If
        Dim ax0 = ca(2) * fv(1) - ca(1) * fv(2)
        Dim ax1 = ca(0) * fv(2) - ca(2) * fv(0)
        Dim ax2 = ca(1) * fv(0) - ca(0) * fv(1)
        Dim ln = MathF.Sqrt((ax1 * ax1 + ax0 * ax0) + ax2 * ax2)
        If sse Then
            Dim n0, n1, n2 As Single
            If ln > Eps6 Then
                Dim k = 1.0F / ln
                n0 = k * ax0 : n1 = k * ax1 : n2 = k * ax2
            End If
            Dim sn, co As Single
            Havok.Motor.SenoDelMotor.SinCos(ang, sn, co)
            Dim t = 1.0F - co
            Dim e00 = n0 * n0 * t + co, e11 = n1 * n1 * t + co, e22 = n2 * n2 * t + co
            Dim n10t = n1 * n0 * t, n20t = n2 * n0 * t, n21t = n2 * n1 * t
            Dim e10 = n2 * sn + n10t, e01 = n10t - n2 * sn
            Dim e02 = n1 * sn + n20t, e20 = n20t - n1 * sn
            Dim e21 = n0 * sn + n21t, e12 = n21t - n0 * sn
            Dim rot = Function(v As Single()) New Single() {
                (v(1) * e10 + v(0) * e00) + v(2) * e20,
                (v(0) * e01 + v(1) * e11) + v(2) * e21,
                (v(1) * e12 + v(0) * e02) + v(2) * e22}
            a = fv : bv = rot(cb) : cv = rot(cc)
        Else
            Dim n As Single() = {0.0F, 0.0F, 0.0F, 0.0F}
            If ln > Eps6 Then
                Dim k = 1.0F / ln
                n = {k * ax0, k * ax1, k * ax2, 0.0F}
            End If
            Dim rows = MakeRotFo4(n, Neg(ang))
            Dim rot = Function(v As Single()) New Single() {
                (v(0) * rows(0)(0) + v(1) * rows(1)(0)) + v(2) * rows(2)(0),
                (v(0) * rows(0)(1) + v(1) * rows(1)(1)) + v(2) * rows(2)(1),
                (v(0) * rows(0)(2) + v(1) * rows(1)(2)) + v(2) * rows(2)(2)}
            a = fv : bv = rot(cb) : cv = rot(cc)
        End If
        Return True
    End Function

    ''' <summary>shufps a, b, imm: (a[imm &amp; 3], a[(imm &gt;&gt; 2) &amp; 3], b[(imm &gt;&gt; 4) &amp; 3], b[(imm &gt;&gt; 6) &amp; 3]).</summary>
    Private Function Shuf(a As Single(), b As Single(), imm As Integer) As Single()
        Return {a(imm And 3), a((imm >> 2) And 3), b((imm >> 4) And 3), b((imm >> 6) And 3)}
    End Function

    Private Function VMul(a As Single(), b As Single()) As Single()
        Return {a(0) * b(0), a(1) * b(1), a(2) * b(2), a(3) * b(3)}
    End Function

    Private Function VAdd(a As Single(), b As Single()) As Single()
        Return {a(0) + b(0), a(1) + b(1), a(2) + b(2), a(3) + b(3)}
    End Function

    Private Function VSub(a As Single(), b As Single()) As Single()
        Return {a(0) - b(0), a(1) - b(1), a(2) - b(2), a(3) - b(3)}
    End Function

    Private Function Bc(x As Single) As Single()
        Return {x, x, x, x}
    End Function

    ''' <summary>FO4's rotation builder <c>0x1416DCF40</c>(axis (n0, n1, n2, 0), angle): the axis normalised by <c>sqrtps</c> / <c>divps</c> with the
    ''' masks (a sum of +inf: NaN lanes; a length of 0: 0 lanes), the scalar sincos <c>0x1404E8390</c>, then the shuffles of the three rows, in
    ''' the order of <c>make_rot</c> (emu_billboard_fo4.py).</summary>
    Private Function MakeRotFo4(n As Single(), ang As Single) As Single()()
        Dim sq = VMul(n, n)
        Dim x3 = Shuf(sq, sq, &H99)
        Dim s4 = sq(0) + x3(0)
        Dim x2 = Shuf(x3, x3, &H55)
        s4 = s4 + x2(0)
        Dim ln = MathF.Sqrt(s4)
        Dim v = {n(0) / ln, n(1) / ln, n(2) / ln, n(3) / ln}
        Dim infMask = BitConverter.SingleToUInt32Bits(s4) <> &H7F800000UI   ' cmpneqps(inf, sum): true unless the sum is +inf (NaN: true)
        Dim zMask = Not (ln = 0.0F)                                          ' cmpneqps(len, 0)
        If Not (zMask AndAlso infMask) Then v = {0.0F, 0.0F, 0.0F, 0.0F}
        If Not infMask Then
            Dim qn = BitConverter.UInt32BitsToSingle(&H7FC00000UI)
            v = {qn, qn, qn, qn}
        End If
        Dim sc = QuaternionLaw.Fo4RollSinCos(ang)
        Dim sn = sc.S, cs = sc.C
        Dim t = 1.0F - cs
        Dim a2 = Shuf(v, v, &HC9), a0 = Shuf(v, v, &HD2)
        x2 = VMul(a2, Bc(t)) : x3 = VMul(Bc(t), v) : x2 = VMul(x2, a0)
        Dim x0 = VMul(Bc(sn), v) : x3 = VMul(x3, v)
        Dim x5 = VAdd(x0, x2) : x2 = VSub(x2, x0)
        x3 = VAdd(x3, Bc(cs)) : x3(3) = 0.0F                                ' andps (FFFFFFFF x3, 0): lane 3 := +0
        x0 = Shuf(x5, x2, &H98) : x0 = Shuf(x0, x0, &H39)
        x5 = Shuf(x5, x2, 5)
        Dim x4 = Shuf(x3, x0, &H4C), x1 = Shuf(x3, x0, &HED)
        x5 = Shuf(x5, x5, &H88) : x5 = Shuf(x5, x3, &HE4)
        x4 = Shuf(x4, x4, &H78) : x1 = Shuf(x1, x1, &H72)
        Return {x4, x1, x5}
    End Function

    ' =================================================================================================================================
    ' 7. ENGINE_MOTION_VECTORS: the previous world (the app does not read it; the gate holds the law)
    ' =================================================================================================================================

    ''' <summary>What Skyrim SE's NiAVObject::UpdateWorldData <c>0x140EEBF40</c> keeps besides the world: the previous world (<c>+0xB0..+0xE0</c>,
    ''' read only by the motion vectors), the frame stamp <c>[+0x104]</c> and the byte <c>[+0x109]</c>.</summary>
    Friend Structure WorldWithPreviousSse
        Friend World As NiTransformDelMotor
        Friend Previous As NiTransformDelMotor
        Friend Stamp As UInteger
        Friend Flags109 As Byte
    End Structure

    ''' <summary>Skyrim SE's UpdateWorldData <c>0x140EEBF40</c> with its previous world (re_dospadres §2.1 / §2.6, read whole in paso 1):
    ''' <list type="number">
    ''' <item>at entry, if the stamp <c>[+0x104]</c> &lt; the frame <c>[0x1433363F4]</c> (<c>jb</c>), or the frame is 0, or bit 1 of
    ''' <c>[data+4]</c>: stamp := frame and previous := world (<c>0x140EEBF49..BFB9</c>);</item>
    ''' <item>with a collision object (<c>[+0x40]</c>) its <c>vt+0x130</c> and then step 4 (<c>0x140EEBFBF..BFD1</c>): the world it leaves is
    ''' Havok's law (decision P3), the caller's <paramref name="collisionWorld"/>; else the three branches (<see cref="UpdateWorld"/>) and
    ''' step 3;</item>
    ''' <item>if the previous world is the identity of <c>0x140EF5C60</c>: previous := world (<c>0x140EEC0C3..11A</c>);</item>
    ''' <item>if bit 0x40 of <c>[+0x109]</c>: it is cleared and previous := world (<c>0x140EEC122..184</c>).</item>
    ''' </list></summary>
    Friend Function UpdateWorldWithPreviousSse(state As WorldWithPreviousSse, parentWorld As NiTransformDelMotor?, local As NiTransformDelMotor,
                                               copyParent As Boolean, frame As UInteger, dataBit1 As Boolean,
                                               collisionWorld As NiTransformDelMotor?) As WorldWithPreviousSse
        Dim s = state
        If s.Stamp < frame OrElse frame = 0UI OrElse dataBit1 Then
            s.Stamp = frame
            s.Previous = s.World
        End If
        If collisionWorld.HasValue Then
            s.World = collisionWorld.Value
        Else
            s.World = UpdateWorld(parentWorld, local, copyParent, True)
            If IsIdentitySse(s.Previous) Then s.Previous = s.World
        End If
        If (s.Flags109 And &H40) <> 0 Then
            s.Flags109 = CByte(s.Flags109 And &HBF)
            s.Previous = s.World
        End If
        Return s
    End Function

    ''' <summary>Skyrim SE <c>0x140EF5C60</c>: each entry of the rotation <c>ucomiss</c> NiMatrix3::IDENTITY (<c>0x1420CED98</c>) and of the
    ''' translation NiPoint3::ZERO (<c>0x14331C458</c>), leaving on <c>jne</c> (ZF = 0: an unordered compare sets ZF, so a NaN passes and −0 is
    ''' 0); then |s − 1| (<c>subss</c> <c>0x141B5BE28</c>, <c>andps</c> <c>0x1417ED6C0</c>) widened to double, <c>comisd</c> against 1e-4
    ''' (<c>0x141829418</c>), leaving on <c>ja</c> (an unordered compare does not leave).</summary>
    Friend Function IsIdentitySse(t As NiTransformDelMotor) As Boolean
        Dim want = {1.0F, 0.0F, 0.0F, 0.0F, 1.0F, 0.0F, 0.0F, 0.0F, 1.0F}
        Dim p = Packed(t)
        For i = 0 To 8
            If Not Single.IsNaN(p(i)) AndAlso p(i) <> want(i) Then Return False
        Next
        For i = 0 To 2
            Dim x = t.T.GetElement(i)
            If Not Single.IsNaN(x) AndAlso x <> 0.0F Then Return False
        Next
        Dim d As Double = CDbl(MathF.Abs(t.S - 1.0F))
        If d > 0.0001R Then Return False
        Return True
    End Function

    ''' <summary>Fallout 4's UpdateWorldData <c>0x1416C8AC0</c> with its previous world (<c>+0xC0..+0xFC</c>): with update data and a collision
    ''' object (<c>[+0x100]</c>) it leaves without either (bit 11 of <c>[data+0x10]</c>: nothing; else the collision's <c>vt+0x148</c>, Havok's,
    ''' decision P3: the caller's <paramref name="world"/> and <paramref name="previous"/> stay) (<c>0x1416C8AC9..AF0</c>); else previous :=
    ''' world at entry (<c>0x1416C8AF7..BC9</c>) and the three branches.</summary>
    Friend Function UpdateWorldWithPreviousFo4(world As NiTransformDelMotor, previous As NiTransformDelMotor, parentWorld As NiTransformDelMotor?,
                                               local As NiTransformDelMotor, copyParent As Boolean, withUpdateData As Boolean,
                                               withCollision As Boolean) As (World As NiTransformDelMotor, Previous As NiTransformDelMotor)
        If withUpdateData AndAlso withCollision Then Return (world, previous)
        Return (UpdateWorld(parentWorld, local, copyParent, False), world)
    End Function

End Module

Imports OpenTK.Mathematics

''' <summary>S5 F7d (user decision D-S5-15 of 22-nov-2026): FALLOUT 4'S FADE MACHINE OF A LIST ROOT, written whole WITHOUT CONSUMER, as
''' D-S5-1 decided for Skyrim SE's LOD fade (SseLightingConstants.LodFades): the preview does not apply it (in its steady frame, with the
''' camera inside the fade distance, +0x1A0 = +0x118 = 1 - Fallout4.exe D450 0x14217D5FB..62F, the ctor 0x1416C929E - and the root's draw test
''' 0x1417E16F0..173E passes: NifSceneVisibility.Fo4ActorRootCut reads only its radius). Source: impl\out\s5f7c\re6\re_t6.md 5.1-5.3 (the
''' exe's order of operations, float32; dumps t6_dis2.txt, t6_dis4.txt, d34_fadefns.txt, d29_leafs.txt, d30_leafS.txt): D450 (the update of
''' the batch flush 0x1417E15D0 with [group+0x169] and of 0x1417E36A0 with a3 = 0), D760 (without +0x169), D7C0, EC00 (a leaf) and DA80
''' (the mesh LOD, bit 12), with the .data defaults of the Settings that 0x1402CC880 / 0x14217E780 store (never the INI: memory
''' "No leer INI del juego"). Proven alone by ParityGate fo4-fade-machine. Bits of [+0x108] by number (bit 12 = 0x1000 ...).</summary>
Friend Module Fo4FadeNodeLaw

    ''' <summary>The fade fields of a BSFadeNode the machine reads and writes (re_t6 5.2).</summary>
    Friend Structure Fo4FadeNode
        ''' <summary>[+0x108]: bits 12 (mesh LOD), 15 (fixed fade), 31 (mesh LOD changed), 32 (DA80's bound factor), 33 and 51 (the lights'
        ''' call), 37 (fade done), 38 (forced fade-out) are the machine's.</summary>
        Public Flags As ULong
        ''' <summary>+0x118, the target of D7C0 (the ctor's 1.0, 0x1416C929E; Actor slot 252 0x140CDE010 writes it on a reference).</summary>
        Public Target118 As Single
        ''' <summary>+0x11C, the index of the multipliers' table (Fo4FadeMultiplier).</summary>
        Public FadeType As Byte
        ''' <summary>+0x11D / +0x11E / +0x11F: the mesh LOD's state, level and previous level (DA80 only).</summary>
        Public LodState As Byte
        Public LodLevel As Byte
        Public LodPrevious As Byte
        ''' <summary>+0x13C: the mesh LOD's progress (DA80).</summary>
        Public LodProgress As Single
        ''' <summary>+0x198 / +0x19C: the near / far fade distances: FLT_MAX from the ctor (Construct, 0x14217CEE0), the game's writer the
        ''' setter 0x14217E230 (SetFadeDistances) from 0x140366860 (FadeDistancesFor) when a reference's 3D is loaded / hung on its cell,
        ''' copied by CreateClone 0x14217C819 / 825 and CopyMembers 0x14217C88C / 898 (impl\out\s5f7d\re7\re_t7.md 4.1-4.4).</summary>
        Public Near198 As Single
        Public Far19C As Single
        ''' <summary>+0x1AC: 0 from the ctor (0x14217CF6C, the qword with +0x1A8); written by slot 49 0x14217DE99 (re_t6 5.2).</summary>
        Public Field1AC As Single
        ''' <summary>+0xA0..+0xA8: the node's world translation (InitialFade measures from it, not from the bound's centre).</summary>
        Public WorldTranslation As Vector3
        ''' <summary>+0x1A0 (fade), +0x1A4 (decal fade), +0x1B4 (alpha).</summary>
        Public Fade1A0 As Single
        Public DecalFade1A4 As Single
        Public Alpha1B4 As Single
        ''' <summary>+0x1A8: the world radius when the 3D was set (0x14217E381..38C).</summary>
        Public PlacedRadius1A8 As Single
        ''' <summary>+0x1B0: the frame counter [0x142F97358] of its last update.</summary>
        Public Frame1B0 As Integer
        ''' <summary>+0x1B8 / +0x1BC: the scaled distance of this update and of the previous one (EC00; 0 from the ctor).</summary>
        Public Scaled1B8 As Single
        Public Scaled1BC As Single
        ''' <summary>+0xB0..+0xB8 / +0xBC: the world bound's centre and radius.</summary>
        Public BoundCentre As Vector3
        Public BoundRadius As Single
        ''' <summary>vt+0x10() is BSTreeNode's NiRTTI 0x143E5DE10 (DA80's tree tables with FadeType 4).</summary>
        Public IsTreeNode As Boolean
    End Structure

    ''' <summary>The machine's globals (re_t6 5.1): the bytes [0x142F97304] / [0x142F97305] / [0x142F97306] (1 in .data; LocalMap, the
    ''' workshop, the load and the ScopeMenu write them), the frame counter [0x142F97358] (.data 21, inc in the main loop 0x140C34162), the
    ''' frame time [0x143E5DF8C] (k = 1 of the loop 0x140C34179..41A6), fActorAlphaFadeSeconds [0x143E5DD0C], the override [0x143E5DD4C]
    ''' (-1.0 when the options are applied, 0x14217E88C..8A0), the interior byte [0x143E5DFB4] (0x142182350), and whether the scene node
    ''' the lights read has [ssn+0x228] (0x1421B883E) - all inputs of a frame.</summary>
    Friend Structure Fo4FadeGlobals
        Public Byte304 As Byte
        Public Byte305 As Byte
        Public Byte306 As Byte
        Public Frame As Integer
        Public FrameTime As Single
        Public ActorAlphaFadeSeconds As Single
        Public Override4C As Single
        Public Interior As Boolean
        Public SceneNode228 As Boolean
        ''' <summary>The .data and Settings defaults: the three bytes 1, the frame counter 21, fActorAlphaFadeSeconds 1.0 (GameSetting
        ''' 0x142F0CC88, no GMST of the load order overrides it), the override -1.0, exterior; the frame time is the caller's.</summary>
        Friend Shared Function Defaults(frameTime As Single) As Fo4FadeGlobals
            Return New Fo4FadeGlobals With {.Byte304 = 1, .Byte305 = 1, .Byte306 = 1, .Frame = 21, .FrameTime = frameTime,
                                            .ActorAlphaFadeSeconds = 1.0F, .Override4C = -1.0F, .Interior = False, .SceneNode228 = False}
        End Function
    End Structure

    ' ---------------------------------------------------------------------------------------------------------------- the constants (re_t6 5.1)
    ''' <summary>[0x142F97334] fFadeInTime:LOD (Setting 0x142EDADA0, .data 1.2; 0x1402CCB4E).</summary>
    Friend Const FadeInTime As Single = 1.2F
    ''' <summary>[0x142F97338] fFadeOutTime:LOD (0x142EDADB8, 2.0; 0x1402CCB5E).</summary>
    Friend Const FadeOutTime As Single = 2.0F
    ''' <summary>[0x142F9733C] fFadeInThreshold:LOD (0x142EDAD88, 0.7; 0x1402CCB3E).</summary>
    Friend Const FadeInThreshold As Single = 0.7F
    ''' <summary>[0x142F97340] fFadeOutThreshold:LOD (0x142EDAD70, 0.3; 0x1402CCB2E).</summary>
    Friend Const FadeOutThreshold As Single = 0.3F
    ''' <summary>[0x142F97344]: fMeshLODFadeTime:Display (0x142F97468, 1.0) when &gt; 0, else 0.001 ([0x1429293F8]; 0x14217E8C6 / 8E0).</summary>
    Friend Const MeshLodFadeTime As Single = 1.0F
    ''' <summary>[0x142F97348] fMeshLODFadeBoundDefault:Display (0x142F97438, 256; 0x14217E8F8 / 911).</summary>
    Friend Const MeshLodFadeBoundDefault As Single = 256.0F
    ''' <summary>[0x142F9734C] fMeshLODFadePercentDefault:Display (0x142F97450, 1.2; 0x14217E8F0 / 919).</summary>
    Friend Const MeshLodFadePercentDefault As Single = 1.2F
    ''' <summary>[0x142F97350] fDistanceMultiplier:LOD (0x142EDAD58, 1.0; 0x1402CCB66).</summary>
    Friend Const DistanceMultiplier As Single = 1.0F
    ''' <summary>[0x142F97354] 0.1, no writer: the cap of a step.</summary>
    Friend ReadOnly StepCap As Single = BitConverter.Int32BitsToSingle(&H3DCCCCCD)
    ''' <summary>[0x142F9735C] log2(e) 1.4426950 (0x3FB8AA3B), no writer.</summary>
    Friend ReadOnly Log2E As Single = BitConverter.Int32BitsToSingle(&H3FB8AA3B)
    ''' <summary>.rdata 600.0 [0x142483E54], 150.0 [0x1429295A8], 1.5 [0x142929468], 2.0 [0x142929498], 0.2 [0x142929420].</summary>
    Private Const Rdata600 As Single = 600.0F
    Private Const Rdata150 As Single = 150.0F
    Private Const Rdata1p5 As Single = 1.5F
    Private Const Rdata2 As Single = 2.0F
    Private ReadOnly Rdata0p2 As Single = BitConverter.Int32BitsToSingle(&H3E4CCCCD)

    ''' <summary>The mesh LOD distance tables 0x14217E780 builds from the Settings x fMeshLODFadeScalar:Display (1.0), the entries DA80
    ''' reads (d30_leafS.txt 0x14217E780..8BE): exterior [0x143E5DD24] fMeshLODLevel1FadeDist 3500 / [0x143E5DD54] fMeshLODLevel2FadeDist
    ''' 2000; trees [0x143E5DD30] fMeshLODLevel1FadeTreeDistance 2844 / [0x143E5DD60] fMeshLODLevel2FadeTreeDistance 2048; interior
    ''' [0x143E5DD84] fInteriorMeshLODLevel1FadeDist 2600 / [0x143E5DDB4] fInteriorMeshLODLevel2FadeDist 1950, interior trees [0x143E5DD90]
    ''' 2600 / [0x143E5DDC0] 1950 (the same splats, 0x14217E86C / the loop 0x14217E880..88A).</summary>
    Friend Function MeshLodDistances(tree As Boolean, interior As Boolean) As (Level1 As Single, Level2 As Single)
        Const scalar As Single = 1.0F
        If interior Then Return (2600.0F * scalar, 1950.0F * scalar)
        If tree Then Return (2844.0F * scalar, 2048.0F * scalar)
        Return (3500.0F * scalar, 2000.0F * scalar)
    End Function

    ''' <summary>THE FADE MULTIPLIERS' TABLE [0x142F97308 + 4 t] (11 entries, t = [+0x11C]), as the TES ctor 0x1402CC880 fills it from the
    ''' Settings' .data: t 0, 1, 4, 5, 8 fLODFadeOutMultObjects:LOD (0x142EDB0B8) 4.5; t 2 fLODFadeOutMultItems (0x142EDB0A0) 2.5; t 3
    ''' fLODFadeOutMultActors (0x142EDB088) 6.0 - times the player's [[0x1432DD370]+0xCC8]+0x78 when not 0 (0x1402CCA85..AAA), which the
    ''' preview has not (no player); t 6 0 (0x1402CCB6E); t 7 -1 (0x1402CCB1E); t 9 1e-6 (no writer, 0x358637BD); t 10
    ''' fLODFadeOutMultSkyCell (0x142EDB0D0) 1.0. The one table of Fallout 4's fade types: RefractionLaw.LodFadeMultiplier reads it.</summary>
    Friend Function Fo4FadeMultiplier(fadeType As Integer) As Single
#If DEBUG Then
        ' ParityGate fo4-fade-machine [fm-table] directed mutant (rev-L3-8 of the S5 closing): type 2 read as the table's 4.5
        If Fo4GBufferConstants.GateMutantOn("fm-table-type2") AndAlso fadeType = 2 Then Return 4.5F
#End If
        Select Case fadeType
            Case 0, 1, 4, 5, 8 : Return 4.5F
            Case 2 : Return 2.5F
            Case 3 : Return 6.0F
            Case 6 : Return 0.0F
            Case 7 : Return -1.0F
            Case 9 : Return BitConverter.Int32BitsToSingle(&H358637BD)
            Case 10 : Return 1.0F
            Case Else : Throw New ArgumentOutOfRangeException(NameOf(fadeType), fadeType, "Fallout 4's fade types are 0..10 (the 11 entries of 0x142F97308)")
        End Select
    End Function

    Private Function Bit(f As ULong, n As Integer) As Boolean
        Return (f And (1UL << n)) <> 0UL
    End Function

    ''' <summary>ucomiss equality as the machine's jne reads it: true for equal and for unordered (NaN).</summary>
    Private Function EqU(a As Single, b As Single) As Boolean
        Return a = b OrElse Single.IsNaN(a) OrElse Single.IsNaN(b)
    End Function

    ''' <summary>The capped step of one frame, minss(minss(dt / time, [0x142F97354]) ...): minss(dt / time, 0.1).</summary>
    Private Function StepOf(g As Fo4FadeGlobals, time As Single) As Single
#If DEBUG Then
        ' ParityGate fo4-fade-machine [fm-up] directed mutant: the step without its cap 0.1.
        If Fo4GBufferConstants.GateMutantOn("fm-step-uncapped") Then Return g.FrameTime / time
#End If
        Return SseD3dx9.MinPs(g.FrameTime / time, StepCap)
    End Function

    ''' <summary>What D450 leaves for the lights' call (LUCES, 0x14217D6xx): 0x1421BB030(N, ssn, 0, 0, a5, a6) runs when Calls; it writes
    ''' no fade field (the lights' distribution, another law).</summary>
    Friend Structure Fo4FadeLights
        Public Calls As Boolean
        Public A5 As Boolean
        Public A6 As Boolean
    End Structure

    ''' <summary>0x14217D450(N, camera, a3): the update of a list root's fade (re_t6 5.3). <paramref name="camera"/> = (C.+0xA0, C.+0xA4,
    ''' C.+0xA8, C.+0x194): the camera's world translation and its +0x194 (1.0 from the ctor 0x1416D0AE6).</summary>
    Friend Function Update450(ByRef n As Fo4FadeNode, g As Fo4FadeGlobals, camera As Vector4, a3 As Boolean) As Fo4FadeLights
        Dim activo = g.Byte305 <> 0
#If DEBUG Then
        ' ParityGate fo4-fade-machine [fm-450] directed mutant (rev-L3-8): [0x142F97305] not read
        If Fo4GBufferConstants.GateMutantOn("fm-450-no-byte305") Then activo = True
#End If
        If activo Then
            Dim f = n.Flags
            If Not (Bit(f, 15) AndAlso EqU(n.Target118, 1.0F) AndAlso EqU(n.Fade1A0, 1.0F) AndAlso EqU(n.DecalFade1A4, 1.0F)) Then
                If Bit(f, 37) AndAlso Not (n.DecalFade1A4 >= 1.0F) Then
                    If Bit(f, 15) Then
                        n.DecalFade1A4 = 1.0F
                    Else
                        n.DecalFade1A4 = SseD3dx9.MinPs(StepOf(g, FadeInTime) + n.DecalFade1A4, 1.0F)
                    End If
                End If
                If n.FadeType = 6 AndAlso EqU(g.Override4C, -1.0F) Then
                    Dim dist As Single
                    Distance(n, g, camera, dist)                              ' EC00's result discarded
                    If EqU(n.Fade1A0, 0.0F) Then n.DecalFade1A4 = 0.0F
                    If Bit(n.Flags, 12) Then MeshLod(n, g, dist)
                    If g.Byte304 = 0 Then
                        n.Alpha1B4 = 1.0F : n.DecalFade1A4 = 1.0F : n.Fade1A0 = 1.0F : n.Flags = n.Flags Or (1UL << 37)
                    End If
                    If Not Bit(n.Flags, 37) Then
                        Dim x = SseD3dx9.MinPs(StepOf(g, FadeInTime) + n.Fade1A0, 1.0F)
                        n.Fade1A0 = x
                        If Not (x < 1.0F) Then n.Flags = n.Flags Or (1UL << 37)
                    End If
                Else
                    Update7C0(n, g, n.Target118, camera)
                    If EqU(n.Fade1A0, 0.0F) Then n.DecalFade1A4 = 0.0F
                End If
                n.Frame1B0 = g.Frame
            End If
        End If
        ' LUCES
        Dim r As New Fo4FadeLights
        If Not Bit(n.Flags, 51) AndAlso (Bit(n.Flags, 33) OrElse g.SceneNode228 OrElse (n.Fade1A0 < 1.0F AndAlso n.Fade1A0 > 0.0F)) Then
            r.Calls = True : r.A5 = Rdata150 > n.BoundRadius : r.A6 = a3
        End If
        Return r
    End Function

    ''' <summary>0x14217D760(N): the flush's update without [group+0x169] - back after more than 20 frames without one, the fade is set.</summary>
    Friend Sub Update760(ByRef n As Fo4FadeNode, g As Fo4FadeGlobals)
        If Not Bit(n.Flags, 37) AndAlso n.Frame1B0 < g.Frame - 20 Then
            n.Alpha1B4 = 1.0F : n.DecalFade1A4 = 1.0F : n.Fade1A0 = 1.0F : n.Flags = n.Flags Or (1UL << 37)
        End If
    End Sub

    ''' <summary>0x14217EC00(N, v, *dist) -&gt; m: the fade by distance (a leaf). s = v.w / k with k = Fo4FadeMultiplier(+0x11C) &gt; 0 (comiss),
    ''' else 0.2 (and, unless type 6, the fade set); dist = |bound centre - v.xyz| in the exe's order; m = 1 - (D - near) / (far - near)
    ''' past the near distance with [0x142F97304]; +0x1B8 = D x 1/7200 (RefractionLaw.FadeNodeLodMetric), or the override when it is not -1.</summary>
    Friend Function Distance(ByRef n As Fo4FadeNode, g As Fo4FadeGlobals, v As Vector4, ByRef dist As Single) As Single
        Dim k = Fo4FadeMultiplier(n.FadeType)
        Dim s As Single
#If DEBUG Then
        ' ParityGate fo4-fade-machine [fm-distance] directed mutant: the table not read (s = v.w).
        If Fo4GBufferConstants.GateMutantOn("fm-no-type-table") Then k = 1.0F
#End If
        If k > 0.0F Then
            s = v.W / k
        Else
            s = Rdata0p2
            If n.FadeType <> 6 Then n.Alpha1B4 = 1.0F : n.DecalFade1A4 = 1.0F : n.Fade1A0 = 1.0F : n.Flags = n.Flags Or (1UL << 37)
        End If
        Dim dy As Single = n.BoundCentre.Y - v.Y
        Dim dx As Single = n.BoundCentre.X - v.X
        Dim dz As Single = n.BoundCentre.Z - v.Z
        dist = MathF.Sqrt((dy * dy + dx * dx) + dz * dz)
        Dim d As Single = dist * s
        Dim cerca As Single = DistanceMultiplier * n.Near198
        Dim m As Single = 1.0F
        If d > cerca AndAlso g.Byte304 <> 0 Then
            Dim lejos As Single = DistanceMultiplier * n.Far19C
            m = 1.0F - (d - cerca) / (lejos - cerca)
        End If
        n.Scaled1BC = n.Scaled1B8
        n.Scaled1B8 = RefractionLaw.FadeNodeLodMetric(dist, s)
        If Not EqU(g.Override4C, -1.0F) Then n.Scaled1B8 = g.Override4C
        Return m
    End Function

    ''' <summary>0x14217D7C0(N, T, v) -&gt; al: the fade's move toward the target T (re_t6 5.3, the NORMAL and ALFA branches).</summary>
    Friend Function Update7C0(ByRef n As Fo4FadeNode, g As Fo4FadeGlobals, t As Single, v As Vector4) As Boolean
        Dim dist As Single
        Dim m = Distance(n, g, v, dist)
        If Bit(n.Flags, 12) Then MeshLod(n, g, dist)
        Dim vuelta = n.Frame1B0 < g.Frame - 20
#If DEBUG Then
        ' ParityGate fo4-fade-machine [fm-return] directed mutant: the return after 20 frames not read.
        If Fo4GBufferConstants.GateMutantOn("fm-no-return") Then vuelta = False
#End If
        If n.FadeType <> 8 AndAlso vuelta AndAlso Rdata600 > n.PlacedRadius1A8 Then
            If m > FadeInThreshold OrElse (Bit(n.Flags, 37) AndAlso m > FadeOutThreshold) Then
                n.Alpha1B4 = 1.0F : n.DecalFade1A4 = 1.0F : n.Fade1A0 = 1.0F : n.Flags = n.Flags Or (1UL << 37)
            Else
                n.Alpha1B4 = 1.0F : n.Fade1A0 = 0.0F : n.DecalFade1A4 = 0.0F : n.Flags = n.Flags And Not (1UL << 37)
            End If
        End If
        Dim alfa = (Not Bit(n.Flags, 38) AndAlso Bit(n.Flags, 37) AndAlso Not EqU(t, 1.0F)) OrElse Not EqU(1.0F, n.Alpha1B4)
        If Not alfa Then
            Dim alto = FadeInThreshold, bajo = FadeOutThreshold
            If Not Bit(n.Flags, 38) Then
                If (Not Bit(n.Flags, 37) AndAlso m > alto) OrElse (0.0F < n.Fade1A0 AndAlso n.Fade1A0 < 1.0F AndAlso m > bajo) Then
                    Dim x = SseD3dx9.MinPs(StepOf(g, FadeInTime) + n.Fade1A0, 1.0F)
                    n.Fade1A0 = x
                    If Not (x < 1.0F) Then n.Flags = n.Flags Or (1UL << 37)
                    Return False
                End If
            End If
            Dim bajar = Bit(n.Flags, 37) AndAlso (Bit(n.Flags, 38) OrElse m < bajo)
            If Not bajar Then
                If Not (0.0F < n.Fade1A0 AndAlso n.Fade1A0 < 1.0F) Then Return False
                If Not Bit(n.Flags, 38) AndAlso m >= alto Then Return False
            End If
            Dim paso = StepOf(g, FadeOutTime)
#If DEBUG Then
            ' ParityGate fo4-fade-machine [fm-down] directed mutant (rev-L3-8): the step down without minss(..., 0.1)
            If Fo4GBufferConstants.GateMutantOn("fm-down-uncapped") Then paso = g.FrameTime / FadeOutTime
#End If
            Dim y = SseD3dx9.MaxPs(n.Fade1A0 - paso, 0.0F)
            n.Fade1A0 = y
            If Not (y > 0.0F) Then n.Flags = n.Flags And Not (1UL << 37)
            Return False
        End If
        ' ALFA
        If Not (n.FadeType = 3 AndAlso t <= 1.0F) Then
            Dim p = StepOf(g, g.ActorAlphaFadeSeconds)
            Dim menosDos = t > Rdata1p5
#If DEBUG Then
            ' ParityGate fo4-fade-machine [fm-alpha] directed mutant (rev-L3-8): T above 1.5 not brought back by 2
            If Fo4GBufferConstants.GateMutantOn("fm-alpha-no-minus2") Then menosDos = False
#End If
            If menosDos Then
                t = t - Rdata2
            ElseIf t >= n.Alpha1B4 Then
                t = SseD3dx9.MinPs(n.Alpha1B4 + p, t)
            Else
                t = SseD3dx9.MaxPs(n.Alpha1B4 - p, t)
            End If
        End If
        n.Fade1A0 = t : n.Alpha1B4 = t
        Return True
    End Function

    ''' <summary>0x14217DA80(N, dist): the mesh LOD (bit 12): its level by distance (the tables MeshLodDistances, times
    ''' powf(1.2, logf(radius / 256) x log2(e)) with bit 32 - the UCRT's logf 0x1422C48BE / powf 0x1422C47F8, .NET MathF calls the same CRT on
    ''' Windows) and its timed cross-fade (+0x11D state, +0x13C progress, bit 31 changed).</summary>
    Friend Sub MeshLod(ByRef n As Fo4FadeNode, g As Fo4FadeGlobals, dist As Single)
        Dim fijo = Not (n.Frame1B0 < g.Frame - 20) AndAlso g.Byte304 <> 0 AndAlso g.Byte306 <> 0
        n.LodPrevious = n.LodLevel
        n.Flags = n.Flags And Not (1UL << 31)
        Dim nivel As Byte = n.LodLevel
        Dim calcular As Boolean
        If g.Byte306 = 0 Then
            nivel = 3
            calcular = False
        ElseIf n.LodState = 2 AndAlso (EqU(n.Fade1A0, 1.0F) OrElse Not fijo) Then
            calcular = True
        Else
            calcular = g.Byte304 = 0
        End If
        If calcular Then
            Dim e As Single = 1.0F
            If Bit(n.Flags, 32) Then e = MathF.Pow(MeshLodFadePercentDefault, MathF.Log(n.BoundRadius / MeshLodFadeBoundDefault) * Log2E)
            Dim arbol = n.FadeType = 4 AndAlso n.IsTreeNode
#If DEBUG Then
            ' ParityGate fo4-fade-machine [fm-lod] directed mutant: the tree tables not read.
            If Fo4GBufferConstants.GateMutantOn("fm-lod-no-tree") Then arbol = False
#End If
            Dim t = MeshLodDistances(arbol, g.Interior)
            If dist > t.Level1 * e Then
                nivel = 1
            Else
                nivel = CByte(2 + If(dist <= t.Level2 * e, 1, 0))
            End If
        End If
        ' COLA
        If Not fijo Then
            n.LodLevel = nivel : n.LodState = 2
            Return
        End If
        Dim s = n.LodState
        If s > 2 Then
            n.LodState = 3
            Dim x = SseD3dx9.MinPs(g.FrameTime / MeshLodFadeTime + n.LodProgress, 1.0F)
            n.LodProgress = x
            If EqU(x, 1.0F) Then
                n.Flags = n.Flags Or (1UL << 31) : n.LodLevel = CByte((n.LodLevel + 1) And &HFF) : n.LodState = 2
            End If
        ElseIf s < 2 Then
            n.LodState = 1
            Dim x = SseD3dx9.MaxPs(n.LodProgress - g.FrameTime / MeshLodFadeTime, 0.0F)
            n.LodProgress = x
            If EqU(x, 0.0F) Then
                n.Flags = n.Flags Or (1UL << 31) : n.LodState = 2
            End If
        ElseIf n.LodPrevious < nivel Then
            n.Flags = n.Flags Or (1UL << 31) : n.LodState = 4 : n.LodProgress = 0.0F
        ElseIf n.LodPrevious > nivel Then
            n.Flags = n.Flags Or (1UL << 31) : n.LodState = 0 : n.LodProgress = 1.0F : n.LodLevel = nivel
        End If
    End Sub

    ''' <summary>The fade half of the list root's draw test in the batch flush 0x1417E15D0 (0x1417E16F0..1718, 0x1417E172E..173E): (bit 15 ||
    ''' ![0x142F97304] || !(0 &gt;= +0x1A0)) &amp;&amp; !(0 &gt;= +0x118) - NaN in +0x1A0 draws (comiss). The radius / bit 11 / bit 0 half
    ''' is NifSceneVisibility.Fo4ActorRootCut.</summary>
    Friend Function FadePasses(n As Fo4FadeNode, g As Fo4FadeGlobals) As Boolean
        Return (Bit(n.Flags, 15) OrElse g.Byte304 = 0 OrElse Not (0.0F >= n.Fade1A0)) AndAlso Not (0.0F >= n.Target118)
    End Function

    ' ------------------------------------------------- S5 F7e (P-7d-4, D-S5-15): the machine's initial state (impl\out\s5f7d\re7\re_t7.md)

    ''' <summary>FLT_MAX, 0x7F7FFFFF (the ctor's immediate 0x14217CEE0..EF7; .rdata [0x142466444] in 0x140E26265).</summary>
    Friend Const FltMax As Single = Single.MaxValue
    ''' <summary>[0x142F97380] iFadeNodeMinNearDistance:LOD (Setting 0x142F97378, .data 500, int; no writer by code, re_t7 e72).</summary>
    Friend Const FadeNodeMinNearDistance As Integer = 500
    ''' <summary>[0x142F974A0] bMeshLODRenderAllLevels:LOD (Setting 0x142F97498, .data 0; read only at 0x14217CF24).</summary>
    Friend Const MeshLodRenderAllLevels As Boolean = False
    ''' <summary>[0x142F97488] fSkyCellRefFadeDistance (Setting 0x142F97480, .data 150000.0).</summary>
    Friend Const SkyCellRefFadeDistance As Single = 150000.0F
    ''' <summary>[0x142EDA8F8] fLODBoundRadiusMult:LOD (Setting 0x142EDA8F0, .data 10.0).</summary>
    Friend Const LodBoundRadiusMult As Single = 10.0F
    ''' <summary>[0x142EDA910] fLODFadeOutPercent:LOD (Setting 0x142EDA908, .data 0.6).</summary>
    Friend Const LodFadeOutPercent As Single = 0.6F
    ''' <summary>[0x142EDD680] uGridsToLoad:General (Setting 0x142EDD678, .data 5; 0x1402CEC76 / 0x1403681D0 keep it odd and at least 5).</summary>
    Friend Const GridsToLoad As Integer = 5
    ''' <summary>[0x142EE4260] fSkyCellRefProcessDistanceMult (Setting 0x142EE4258, .data 10.0).</summary>
    Friend Const SkyCellRefProcessDistanceMult As Single = 10.0F
    ''' <summary>The flags the NiAVObject ctor leaves in +0x108 (Fallout4.exe 0x1416C9289: 0; 0x1416C931D..9325: and ~0x10, or 0xE; the
    ''' NiNode ctor 0x1416BE500 and BSFadeNode's 0x14217C8D0 do not write it: impl\scripts\s5f7e\ctor_flags.txt).</summary>
    Friend Const NiAVObjectCtorFlags As ULong = &HEUL

    ''' <summary>A new BSFadeNode (both ctors 0x14217C8D0 / 0x14217C970 call the leaf 0x14217CEE0 at 0x14217C94C / 0x14217CDDA): the
    ''' NiAVObject ctor (+0x108 = <paramref name="ctorFlags"/>, +0x118 = 1.0, +0x11C..+0x11F = 0: 0x1416C929E) and then CEE0 in its order -
    ''' +0x198 = +0x19C = FLT_MAX, +0x11C = 0; with [0x142F97304] +0x1A0 = +0x1A4 = 0, bit 37 cleared, +0x11E = 3 / 1 by
    ''' bMeshLODRenderAllLevels, else +0x1A4 = +0x1A0 = 1, bit 37 set, +0x11E = 3; bits 15 and 49 cleared; +0x1A8 = +0x1AC = +0x1B8 = +0x1BC = 0,
    ''' +0x13C = 1.0, +0x11F = 0x0F, +0x11D = 2, +0x1B0 = 0, +0x1B4 = 1.0; bits 14 and 32 set (0x14217CF7A / FB4; re_t7 4.1, which corrects
    ''' re_t6 5.2 / 5.4).</summary>
    Friend Function Construct(g As Fo4FadeGlobals, Optional ctorFlags As ULong = NiAVObjectCtorFlags) As Fo4FadeNode
        Dim n As New Fo4FadeNode With {.Flags = ctorFlags, .Target118 = 1.0F, .FadeType = 0, .LodState = 0, .LodLevel = 0, .LodPrevious = 0}
        n.Near198 = FltMax : n.Far19C = FltMax : n.FadeType = 0
        Dim nivel As Byte
        If g.Byte304 <> 0 Then
            n.Fade1A0 = 0.0F : n.DecalFade1A4 = 0.0F : n.Flags = n.Flags And Not (1UL << 37)
            nivel = If(MeshLodRenderAllLevels, CByte(3), CByte(1))
        Else
            n.DecalFade1A4 = 1.0F : n.Fade1A0 = 1.0F : n.Flags = n.Flags Or (1UL << 37)
            nivel = 3
        End If
        n.LodLevel = nivel
        n.Flags = n.Flags And &HFFFDFFFFFFFF7FFFUL
        n.PlacedRadius1A8 = 0.0F : n.Field1AC = 0.0F : n.Scaled1B8 = 0.0F : n.Scaled1BC = 0.0F : n.LodProgress = 1.0F
        n.LodPrevious = &HF : n.LodState = 2 : n.Frame1B0 = 0 : n.Alpha1B4 = 1.0F
        n.Flags = n.Flags Or &H100004000UL
#If DEBUG Then
        ' ParityGate fo4-fade-machine [fm-ctor] directed mutant: the ctor without its bit 14 (re_t6 5.2's reading, before re_t7 4.1).
        If Fo4GBufferConstants.GateMutantOn("fm-ctor-no-bit14") Then n.Flags = n.Flags And Not (1UL << 14)
#End If
        Return n
    End Function

    ''' <summary>A BSFadeNode read from a NIF: slot 27 of NiAVObject 0x1416C81E0 replaces only the bits 0..23 of +0x108 with the file's
    ''' (0x1416C823D..8254: and 0xFFFFFFFFFF000000, or the file's and 0xFFFFFF) - bit 14 becomes the file's, the ctor's bit 32 stays.</summary>
    Friend Function LoadedFlags(ctorFlags As ULong, fileFlags As UInteger) As ULong
        Return (ctorFlags And &HFFFFFFFFFF000000UL) Or (CULng(fileFlags) And &HFFFFFFUL)
    End Function

    ''' <summary>0x14217E290(N, C) -&gt; al: the fade's initial state when a reference's 3D is set (re_t7 1.3; callers 0x1404DB180 and
    ''' 0x14050B856, CellAttachFade / Load3DFade). <paramref name="camera"/> = (C.+0xA0, C.+0xA4, C.+0xA8, C.+0x194) of the "World" scene's
    ''' camera [[0x1432DD338]+0x140]. When 0 =u +0x1A8 the exe first runs the world update 0x1416C8570 (the law the app has: EngineWorldBound);
    ''' <paramref name="n"/>'s WorldTranslation / BoundRadius are its result. Differences from EC00 that are the exe's: the node's
    ''' translation (+0xA0..A8, not the bound's centre), the table read only for t = 1..10 (t - 1 &lt;= 9 unsigned; t = 0 and t &gt; 10: k = 1.0),
    ''' maxss(dist, 0), the scale C.194 / k, and the threshold fFadeOutThreshold.</summary>
    Friend Function InitialFade(ByRef n As Fo4FadeNode, g As Fo4FadeGlobals, camera As Vector4) As Boolean
        If g.Byte304 = 0 OrElse Bit(n.Flags, 15) Then GoTo Lleno
        Dim t As Integer = n.FadeType
        Dim x0 As Single = n.WorldTranslation.X, x2 As Single = n.WorldTranslation.Y, x4 As Single = n.WorldTranslation.Z
        Dim x5 As Single = camera.W
        Dim k As Single = 1.0F
        x0 = x0 - camera.X : x2 = x2 - camera.Y : x4 = x4 - camera.Z
        If CByte((t - 1) And &HFF) <= 9 Then k = Fo4FadeMultiplier(t)
#If DEBUG Then
        ' ParityGate fo4-fade-machine [fm-initial] directed mutant: the table indexed directly (EC00's reading, t = 0 included).
        If Fo4GBufferConstants.GateMutantOn("fm-initial-table-direct") AndAlso t <= 10 Then k = Fo4FadeMultiplier(t)
#End If
        If t = 6 Then
            n.Fade1A0 = 0.0F : n.DecalFade1A4 = 0.0F : n.Alpha1B4 = 1.0F : n.Flags = n.Flags And Not (1UL << 37)
        End If
        n.PlacedRadius1A8 = n.BoundRadius
        If t = 1 OrElse (t >= 4 AndAlso t <= 6) Then
            n.Frame1B0 = g.Frame
            Return False
        End If
        If Not (k > 0.0F) Then GoTo Lleno
        x0 = x0 * x0 : x2 = x2 * x2 : x5 = x5 / k
        Dim x1 As Single = DistanceMultiplier
        x0 = x0 + x2 : x4 = x4 * x4 : x2 = x1
        Dim lejos As Single = x1 * n.Far19C
        Dim cerca As Single = x2 * n.Near198
        x0 = x0 + x4 : x0 = MathF.Sqrt(x0) : x0 = SseD3dx9.MaxPs(x0, 0.0F)
        Dim d As Single = x0 * x5
        If d > lejos Then Return False
        If Not (d > cerca) Then GoTo Lleno
        Dim m As Single = 1.0F - ((d - cerca) / (lejos - cerca))
        If Single.IsNaN(m) OrElse m < FadeOutThreshold Then Return False   ' comiss / jb: NaN returns 0
Lleno:
        n.Alpha1B4 = 1.0F : n.DecalFade1A4 = 1.0F : n.Fade1A0 = 1.0F : n.Flags = n.Flags Or (1UL << 37)
        Return True
    End Function

    ''' <summary>The inputs of the cell's attach of a reference's 3D (0x1404DAFB0, re_t7 1.5), each from its own writer.</summary>
    Friend Structure Fo4CellAttachInputs
        ''' <summary>r14b = (interior cell ? [TES+0x58] != cell : [TES+0x58] != 0) (0x1404C7AAB..7AC5).</summary>
        Public CellNotCurrent As Boolean
        ''' <summary>[0x1430E8946] (the load's flag: 1 at 0x1402D42FD, 0 at 0x1402D4765).</summary>
        Public LoadingFlag As Boolean
        ''' <summary>bit 1 of [[0x1432A85A8]+0x360] (0x1404DB12C).</summary>
        Public Bit1Of360 As Boolean
        ''' <summary>The cell is the player's (0x1402CD750(TES)).</summary>
        Public PlayersCell As Boolean
        ''' <summary>The reference's base form is a LIGH (+0x1A = 0x22).</summary>
        Public BaseIsLight As Boolean
        ''' <summary>0x1404FBAC0(ref): the record flag 0x8000 of the reference, or bit 15 of its base's +0x10.</summary>
        Public Flag8000 As Boolean
    End Structure

    ''' <summary>0x1404DAFB0's writes on a reference's 3D that is a BSFadeNode with bit 14 (0x1404DB0EC..1ED, re_t7 1.5), when the cell
    ''' is hung (0x1404C7940, state 7).</summary>
    Friend Sub CellAttachFade(ByRef n As Fo4FadeNode, g As Fo4FadeGlobals, camera As Vector4, inp As Fo4CellAttachInputs)
        If inp.CellNotCurrent Then GoTo Fin
        If inp.LoadingFlag OrElse inp.Bit1Of360 Then
            If Not inp.PlayersCell OrElse Not Bit(n.Flags, 0) Then GoTo LlenoF
        End If
        If inp.BaseIsLight Then GoTo Fin
        InitialFade(n, g, camera)
        Dim sin8000 = Not inp.Flag8000
#If DEBUG Then
        ' ParityGate fo4-fade-machine [fm-cell] directed mutant (rev-L3-8): the clear of a reference without 0x8000 skipped
        If Fo4GBufferConstants.GateMutantOn("fm-cell-no-clear") Then sin8000 = False
#End If
        If sin8000 Then
            n.Fade1A0 = 0.0F : n.DecalFade1A4 = 0.0F : n.Alpha1B4 = 1.0F : n.Flags = n.Flags And Not (1UL << 37)
        End If
        GoTo Fin
LlenoF:
        n.Alpha1B4 = 1.0F : n.DecalFade1A4 = 1.0F : n.Fade1A0 = 1.0F : n.Flags = n.Flags Or (1UL << 37)
Fin:
        If g.Byte304 = 0 Then n.Fade1A0 = 1.0F
    End Sub

    ''' <summary>0x14050AF40's (Load3D, slot 134 of TESObjectREFR; Actor's 0x140C58A10 calls it first) writes on a 3D that is a BSFadeNode
    ''' with bit 14 (0x14050B822..868, 0x14050BA4A..BB0F, re_t7 1.6): InitialFade (then +0x110 = the reference and 0x1404FC860, not fade);
    ''' an ACHR whose process has [[proc+0x10]+0x220] == 3 (0x140D0AD80) then clears bit 37 and +0x1B4. Not on the biped's attach.</summary>
    Friend Sub Load3DFade(ByRef n As Fo4FadeNode, g As Fo4FadeGlobals, camera As Vector4, actorProcessState3 As Boolean)
        InitialFade(n, g, camera)
        If actorProcessState3 Then
            n.Flags = n.Flags And Not (1UL << 37)
            n.Alpha1B4 = 0.0F
        End If
    End Sub

    ''' <summary>The default fade node 0x14217E4C0 builds once at the game's start (0x142239460 from 0x140C30E77; [0x143E5DDF8]): every shader
    ''' property's fade node until one is assigned (BSShaderProperty ctor 0x1421688B0, +0x48). Its NiAlphaProperty [0x143E5DDF0] (flags 0xEC | 1 =
    ''' 0xED, threshold 0) and the name [0x143E5DD10] "FadeNode Anim" (0x142903DD8) the conversion ctor gives a root (0x14217CC96..CA0).</summary>
    Friend Structure Fo4DefaultFadeNode
        Public Node As Fo4FadeNode
        Public AlphaFlags As UShort
        Public AlphaThreshold As Byte
        Public AnimName As String
    End Structure

    ''' <summary>0x14217E4C0 in its order (re_t7 2.2): Construct, then bit 15 set and +0x1A0 = +0x1A4 = 1.0 (0x14217E67D..6B4).</summary>
    Friend Function DefaultFadeNode(g As Fo4FadeGlobals) As Fo4DefaultFadeNode
        Dim n = Construct(g)
        n.Flags = n.Flags Or (1UL << 15)
        n.Fade1A0 = 1.0F : n.DecalFade1A4 = 1.0F
        Return New Fo4DefaultFadeNode With {.Node = n, .AlphaFlags = &HED, .AlphaThreshold = 0, .AnimName = "FadeNode Anim"}
    End Function

    ''' <summary>The setter 0x14217E230(N, near, far) (re_t7 4.2): near &gt;= (float)iFadeNodeMinNearDistance (comiss / jae) keeps both;
    ''' else near = 500 and far = maxss(500 + 500, far) (NaN in near takes this branch; NaN in far gives far).</summary>
    Friend Sub SetFadeDistances(ByRef n As Fo4FadeNode, near As Single, far As Single)
        Dim mn As Single = CSng(FadeNodeMinNearDistance)
#If DEBUG Then
        ' ParityGate fo4-fade-machine [fm-setter] directed mutant: the setter without iFadeNodeMinNearDistance.
        If Fo4GBufferConstants.GateMutantOn("fm-setter-no-min") Then n.Near198 = near : n.Far19C = far : Return
#End If
        If near >= mn Then
            n.Near198 = near : n.Far19C = far
        Else
            n.Near198 = mn : n.Far19C = SseD3dx9.MaxPs(mn + mn, far)
        End If
    End Sub

    ''' <summary>0x140366860(N, cells, r8b) (re_t7 4.3): the near / far distances of a reference's fade node, then SetFadeDistances (jmp
    ''' 0x14217E230). Type 10: far = fSkyCellRefFadeDistance; else r = the world radius, or when !(r &gt;= 0.001) half the [+8] of
    ''' 0x1405109D0(&amp;tmp, N) (<paramref name="fallbackBoundSize"/>: that function's result, the caller's input); far = ((4096 cells) 0.5) -
    ''' ((4096 0.5) + r); with r8b 0 and r not =u 0, far = min(far, fLODBoundRadiusMult r) by comiss / jae; near = fLODFadeOutPercent far.
    ''' <paramref name="cells"/> = (float)uGridsToLoad, or fSkyCellRefProcessDistanceMult for a cell with bit 13 of +0x10 (0x1404EA712).</summary>
    Friend Sub FadeDistancesFor(ByRef n As Fo4FadeNode, cells As Single, r8b As Boolean, fallbackBoundSize As Single)
        Dim lejos As Single
        If n.FadeType = 10 Then
            lejos = SkyCellRefFadeDistance
        Else
            Dim r As Single = n.BoundRadius
            If Not (r >= BitConverter.Int32BitsToSingle(&H3A83126F)) Then r = fallbackBoundSize * 0.5F     ' [0x1429293F8] 0.001
#If DEBUG Then
            ' ParityGate fo4-fade-machine [fm-distances] directed mutant (rev-L3-8): the fallback bound size not halved
            If Fo4GBufferConstants.GateMutantOn("fm-distances-full-size") AndAlso Not (n.BoundRadius >= BitConverter.Int32BitsToSingle(&H3A83126F)) Then r = fallbackBoundSize
#End If
            lejos = ((4096.0F * cells) * 0.5F) - ((4096.0F * 0.5F) + r)
            If Not r8b Then
                Dim t As Single = LodBoundRadiusMult * r
                If Not EqU(r, 0.0F) AndAlso Not (t >= lejos) Then lejos = t
            End If
        End If
        Dim cerca As Single = LodFadeOutPercent * lejos
        SetFadeDistances(n, cerca, lejos)
    End Sub

    ''' <summary>Where BSFadeNode's OnVisible 0x14217CFD0 (slot 57, a culling process walking with OnVisible) goes after its fade half.</summary>
    Friend Enum Fo4OnVisiblePath
        ''' <summary>jmp NiNode::OnVisible 0x1416BF8C0 (0x14217CFE9 / 0x14217D019 -&gt; 0x14217D42F..43D): the children by 0x1416C90E0.</summary>
        NiNodeWalk
        ''' <summary>Type 6 with the override -1: the fade updated, then 0x1416BF8C0 and +0x1B0 = the frame (0x14217D082..1DE), no list.</summary>
        Type6Walk
        ''' <summary>PRUEBA 0x14217D242: the list's test with T and the accumulator flag (NifSceneVisibility's half).</summary>
        ListTest
    End Enum

    ''' <summary>The fade half of 0x14217CFD0's result: the path, T = +0x118 read before any update (0x14217D027..041), and r12b (the
    ''' group's close at ACUM 0x14217D3D3).</summary>
    Friend Structure Fo4OnVisibleFade
        Public Path As Fo4OnVisiblePath
        Public T As Single
        Public Accumulate As Boolean
    End Structure

    ''' <summary>0x14217CFD0's fade half in the exe's order (re_t7 3.3): <paramref name="processUpdatesFade"/> = byte [proc+0x11C] (1 for the
    ''' main frame's processes 0x1421F0552 / 0x1421F0560, 0 for the parabolic shadow's 0x14227120C); <paramref name="camera"/> = the process's
    ''' camera [proc+0x18] (+0xA0..A8, +0x194). Not on the actor's 3D in the main frame (group A, re_t6 3.2): only a walk with OnVisible.</summary>
    Friend Function OnVisibleFade(ByRef n As Fo4FadeNode, g As Fo4FadeGlobals, processUpdatesFade As Boolean, camera As Vector4) As Fo4OnVisibleFade
        If g.Byte305 = 0 Then Return New Fo4OnVisibleFade With {.Path = Fo4OnVisiblePath.NiNodeWalk, .T = n.Target118}
        Dim f = n.Flags
        ' ucomiss / jne then je: bit 15 and 118 =u 1 and 1A0 =u 1 (NOT +0x1A4, unlike D450)
        Dim pasa = Bit(f, 15) AndAlso EqU(1.0F, n.Target118) AndAlso EqU(1.0F, n.Fade1A0)
#If DEBUG Then
        ' ParityGate fo4-fade-machine [fm-onvisible] directed mutant: D450's test (+0x1A4 too).
        If Fo4GBufferConstants.GateMutantOn("fm-onvisible-1a4") Then pasa = pasa AndAlso EqU(1.0F, n.DecalFade1A4)
#End If
        If pasa Then Return New Fo4OnVisibleFade With {.Path = Fo4OnVisiblePath.NiNodeWalk, .T = n.Target118}
        Dim t As Single = n.Target118
        Dim r As New Fo4OnVisibleFade With {.Path = Fo4OnVisiblePath.ListTest, .T = t}
        If Not processUpdatesFade Then
            ' comiss / jbe (NaN not) then ucomiss / je
            r.Accumulate = Bit(f, 37) AndAlso t > 0.0F AndAlso Not EqU(t, 1.0F)
            Return r
        End If
        If n.FadeType = 6 AndAlso EqU(g.Override4C, -1.0F) Then
            Dim dist As Single
            Distance(n, g, camera, dist)                                  ' EC00's result discarded
            If Bit(n.Flags, 12) Then MeshLod(n, g, dist)
            If g.Byte304 = 0 Then n.Alpha1B4 = 1.0F : n.DecalFade1A4 = 1.0F : n.Fade1A0 = 1.0F : n.Flags = n.Flags Or (1UL << 37)
            If Not Bit(n.Flags, 37) Then
                Dim x = SseD3dx9.MinPs(StepOf(g, FadeInTime) + n.Fade1A0, 1.0F)
                n.Fade1A0 = x
                If Not (x < 1.0F) Then n.Flags = n.Flags Or (1UL << 37)
            End If
            n.Frame1B0 = g.Frame                                          ' after 0x1416BF8C0 (0x14217D1B4)
            r.Path = Fo4OnVisiblePath.Type6Walk
            Return r
        End If
        r.Accumulate = Update7C0(n, g, t, camera)
        n.Frame1B0 = g.Frame
        Return r
    End Function

    ''' <summary>S5 F7f (P-7d-4, user decisions D-S5-15 and D-S5-19): 0x14217CFD0 (or BSLeafAnimNode's / BSTreeNode's slot 57, the prelude
    ''' 0x14217FA00 first: <paramref name="leafAnim"/>) on a BSFadeNode-family node of a NIF as its file, walked by BSCullingProcess (whose
    ''' main-frame processes have byte [proc+0x11C] = 1, re_t7 3.6), in the preview's steady frame: the node a new one (Construct; FadeType 0 -
    ''' no form writes +0x11C on a loose piece, CEE0's 0), its bits 0..23 the file's <paramref name="fileFlags"/> (LoadedFlags: bit 15 the
    ''' file's), and its fade done (+0x1A0 = +0x1A4 = +0x1B4 = +0x118 = 1, bit 37, +0x1B0 = the frame: the state D450 / D7C0 leave once the fade
    ''' is in, D-S5-15's steady frame); the camera at the node (+0x194 = 1.0, the NiCamera ctor 0x1416D0AE6): inside its fade distances
    ''' (FLT_MAX from CEE0). The frame time is not read on this state (Update7C0 returns before StepOf; ParityGate fo4-fade-machine
    ''' [fm-file-root] runs it with two). Returns the path and the +0x1A0 PRUEBA reads after the update (Fade).</summary>
    Friend Function FileNodeOnVisible(fileFlags As UInteger, leafAnim As Boolean, frameTime As Single) As (Visit As Fo4OnVisibleFade, Fade As Single)
        Dim g = Fo4FadeGlobals.Defaults(frameTime)
        Dim n = Construct(g)
        n.Flags = LoadedFlags(n.Flags, fileFlags)
#If DEBUG Then
        ' ParityGate fo4-fade-machine [fm-file-root] directed mutant: the file's flags not loaded (the ctor's bit 15, cleared).
        If Fo4GBufferConstants.GateMutantOn("fm-file-root-ctor-flags") Then n.Flags = Construct(g).Flags
#End If
        n.Target118 = 1.0F : n.Fade1A0 = 1.0F : n.DecalFade1A4 = 1.0F : n.Alpha1B4 = 1.0F : n.Flags = n.Flags Or (1UL << 37) : n.Frame1B0 = g.Frame
        Dim camara As New Vector4(n.BoundCentre.X, n.BoundCentre.Y, n.BoundCentre.Z, 1.0F)
        Dim v = If(leafAnim, LeafAnimOnVisibleFade(n, g, True, camara), OnVisibleFade(n, g, True, camara))
        Return (v, n.Fade1A0)
    End Function

    ''' <summary>PRUEBA's first two exits of 0x14217CFD0 (0x14217D242..254): the list is walked unless 0 &gt;= +0x1A0 (comiss: NaN walks) or
    ''' T =u 0 (+0, -0 or NaN; a negative T walks).</summary>
    Friend Function ListTestWalks(v As Fo4OnVisibleFade, fade As Single) As Boolean
        Return Not (0.0F >= fade) AndAlso Not EqU(v.T, 0.0F)
    End Function

    ''' <summary>The prelude 0x14217FA00 of BSLeafAnimNode's slot 57 (BSTreeNode's 0x1421803D0 jumps to it; re_t7 3.5): with [0x142F97304]
    ''' and [proc+0x11C], EC00 and DA80 WITHOUT the bit-12 test and +0x1B0 = the frame; then 0x14217CFD0 (OnVisibleFade).</summary>
    Friend Function LeafAnimOnVisibleFade(ByRef n As Fo4FadeNode, g As Fo4FadeGlobals, processUpdatesFade As Boolean, camera As Vector4) As Fo4OnVisibleFade
        If g.Byte304 <> 0 AndAlso processUpdatesFade Then
            Dim dist As Single = 0.0F
            Distance(n, g, camera, dist)
            MeshLod(n, g, dist)
            n.Frame1B0 = g.Frame
        End If
        Return OnVisibleFade(n, g, processUpdatesFade, camera)
    End Function

    ''' <summary>The fade type a base form gives its 3D's root (0x1402D7E60, read at the root's conversion 0x140458F83 and set by the leaf
    ''' 0x14217E280; re_t7 4.5, e60_fadetype.txt): NPC_ (0x2D) 3; SCRL, ARMO, BOOK, INGR, MISC, WEAP, AMMO, KEYM, ALCH, HAZD, SLGM 2; LIGH (0x22)
    ''' 1 + ((+0x154 &gt;&gt; 1) And 1); every other type 1 (the jump table 0x1A..0x36 and its default).</summary>
    Friend Function FadeTypeOfForm(formType As Byte, lightFlags154 As UInteger) As Byte
#If DEBUG Then
        ' ParityGate fo4-fade-machine [fm-formtype] directed mutant (rev-L3-8): form 0x22 read as type 1 whatever bit 1 of +0x154
        If Fo4GBufferConstants.GateMutantOn("fm-formtype-22-type1") AndAlso formType = &H22 Then Return 1
#End If
        Select Case formType
            Case &H2D : Return 3
            Case &H1A, &H1D, &H1E, &H21, &H23, &H2B, &H2C, &H2F, &H30, &H34, &H36 : Return 2
            Case &H22 : Return CByte(1 + ((lightFlags154 >> 1) And 1UI))
            Case Else : Return 1
        End Select
    End Function
End Module

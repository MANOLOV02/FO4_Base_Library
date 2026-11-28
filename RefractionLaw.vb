''' <summary>WHICH SHAPES REFRACT AND HOW (both games): the refraction-normals pass a shape gets instead of its colour pass, its
''' technique bits, strength, fade and depth. One pure law (gate ParityGate `refraction-law`), read by the refraction pass
''' (Render.vb). Tools/re-docs/RE_REFRACTION_BOTH_2026-10-03.md.</summary>
Friend Module RefractionLaw

    Friend Structure RefractionInputs
        Public IsSse As Boolean
        Public IsEffect As Boolean
        Public Refraction As Boolean        ' SLSF1 / F4SF1 15 (FO4: bgsm/bgem bRefraction)
        Public TempRefraction As Boolean    ' SLSF1 / F4SF1 2
        ''' <summary>SLSF1 / F4SF1 16 (Fire_Refraction = clib kRefractionFalloff; FO4: bRefractionFalloff).</summary>
        Public RefractionFalloff As Boolean
        ''' <summary>SLSF1 / F4SF1 13 (Non_Projective_Shadows = the clamp variant; set by the invisibility setter).</summary>
        Public ClampVariant As Boolean
        Public ModelSpaceNormals As Boolean ' SLSF1 / F4SF1 12
        Public Skinned As Boolean           ' SLSF1 / F4SF1 1
        Public VertexColors As Boolean      ' SLSF2 / F4SF2 5 (bit 37)
        Public PipboyScreen As Boolean      ' F4SF2 28
        Public RefractionWritesDepth As Boolean ' F4SF2 31
        ''' <summary>SLSF2 / F4SF2 3 (bit 35, kNoFade): the LOD fade is not computed (SSE 0x14151A41E..42B, FO4 0x14217A3EF..405).</summary>
        Public NoFade As Boolean
        ''' <summary>Lighting: material refractionPower (SSE raw; FO4 .bgsm clamp(0, 1), NIF raw). Effect: fRefractionPower.</summary>
        Public Strength As Single
    End Structure

    Friend Structure RefractionPass
        ''' <summary>The shape gets the refraction-normals pass (and no colour pass).</summary>
        Public Applies As Boolean
        ''' <summary>Its technique has a VS / PS in the game's cache (else SetupTechnique fails and the pass is skipped).</summary>
        Public Drawn As Boolean
        Public Technique As Integer
        Public ClampVariant As Boolean
        Public Falloff As Boolean
        Public VertexAlpha As Boolean
        Public ModelSpace As Boolean
        Public Skinned As Boolean
        ''' <summary>FO4 with F4SF2 31: depth 3 (write); else depth 1.</summary>
        Public DepthWrite As Boolean
        ''' <summary>Lighting carries the LOD fade (cb2[5].w / cb2[4].w); a FO4 effect writes 1.0.</summary>
        Public UsesLodFade As Boolean
        Public Strength As Single
    End Structure

    ''' <summary>A FO4 BSEffect builds no pass at all with Temp_Refraction (flag 2) and without flag 60 Pipboy_Screen
    ''' (BSEffectShaderProperty::GetRenderPasses 0x1421777A0, row 2: 0x142177919..0x14217792E), before the Refraction test (row 4).
    ''' One owner: Fo4RenderPassLaw and this law read it.</summary>
    Friend Function Fo4EffectNoPasses(tempRefraction As Boolean, pipboyScreen As Boolean) As Boolean
        Return tempRefraction AndAlso Not pipboyScreen
    End Function

    Friend Function Classify(s As RefractionInputs) As RefractionPass
        Dim r As New RefractionPass With {.Strength = s.Strength}
        If s.IsSse Then
            ' Only BSLighting refracts (flags & 0x8004, 0x14151A6BB); BSEffect has no refraction path (3.1).
            If s.IsEffect OrElse Not (s.Refraction OrElse s.TempRefraction) Then Return r
            r.Applies = True
            r.ModelSpace = s.ModelSpaceNormals : r.VertexAlpha = s.VertexColors : r.Skinned = s.Skinned
            r.Falloff = s.RefractionFalloff : r.ClampVariant = s.ClampVariant
            r.Technique = If(s.ModelSpaceNormals, 2, &H1A) Or If(s.VertexColors, 1, 0) Or If(s.Skinned, 4, 0) Or
                          If(s.RefractionFalloff, &H400, 0) Or &H200 Or If(s.ClampVariant, &H800, 0)
            ' The technique's VS and PS must be in the cache: BeginTechnique 0x141579120 returns 0 without them and SetupTechnique jumps
            ' out (0x1415667A2), the pass is not drawn (0x1415603CD..3CF). The one owner, SseUtilityTechnique.MissingEnginePrograms (the
            ' keys 0x14158E990 / 0x14158EA10 over the g7 records, the seat UtilityProgram reads too): 24 of the 32 techniques draw, the 8
            ' with 0x400 and 0x800 have no VS (s3_re.md 1.2).
            r.Drawn = SseUtilityTechnique.MissingEnginePrograms(CUInt(r.Technique)) Is Nothing
#If DEBUG Then
            ' ParityGate sse-refraction-technique's directed mutant: every refraction technique drawn (the 8 without a VS included).
            If Fo4GBufferConstants.GateMutantOn("sse-refr-drawn-always") Then r.Drawn = True
#End If
            ' kNoFade skips the fade and keeps the pass, with the property's stored fade: 1.0 from its constructor (SSE 0x141518E71,
            ' FO4 0x1421791C8) when the bit comes from the file.
            r.UsesLodFade = Not s.NoFade
            Return r
        End If
        If s.IsEffect Then
            ' BSEffect: Temp_Refraction without Pipboy_Screen -> no passes; Refraction -> the utility pass (4.1).
            If Fo4EffectNoPasses(s.TempRefraction, s.PipboyScreen) Then Return r
            If Not s.Refraction Then Return r
            r.Applies = True
            r.Skinned = s.Skinned : r.Falloff = s.RefractionFalloff : r.ClampVariant = s.ClampVariant
            r.Technique = If(s.Skinned, &H21E, &H21A) Or If(s.RefractionFalloff, &H400, 0) Or If(s.ClampVariant, &H800, 0)
            r.UsesLodFade = False
        Else
            If Not (s.Refraction OrElse s.TempRefraction) Then Return r
            r.Applies = True
            r.ModelSpace = s.ModelSpaceNormals : r.VertexAlpha = s.VertexColors : r.Skinned = s.Skinned
            r.Falloff = s.RefractionFalloff : r.ClampVariant = s.ClampVariant
            r.Technique = If(s.ModelSpaceNormals, 2, &H1A) Or If(s.VertexColors, 1, 0) Or If(s.Skinned, 4, 0) Or
                          If(s.RefractionFalloff, &H400, 0) Or &H200 Or If(s.ClampVariant, &H800, 0)
            ' kNoFade skips the fade and keeps the pass, with the property's stored fade: 1.0 from its constructor (SSE 0x141518E71,
            ' FO4 0x1421791C8) when the bit comes from the file.
            r.UsesLodFade = Not s.NoFade
        End If
        ' The technique's VS and PS must be in the cache (BeginTechnique 0x142231AE0; 4.3): the source's closed list of b07 (ola 4: the
        ' VS T AND 0xF7A5FFDF and the PS of every refraction technique, Fo4UtilitySource.MissingEnginePrograms).
        r.Drawn = Fo4UtilitySource.MissingEnginePrograms(CUInt(r.Technique)) Is Nothing
        r.DepthWrite = s.RefractionWritesDepth
        Return r
    End Function

    ''' <summary>THE FIRST-PERSON REFRACTION MASK'S TECHNIQUE (Skyrim SE, BSLightingShaderProperty::GetRenderPasses 0x14151A783..7F3):
    ''' with [acc+0xB9] set - the first-person accumulator - every lighting shape gets the utility technique 2 | VC (flag 37) | 4 with
    ''' SKINNED (flag 1) | 0x18 without kModelSpaceNormals (flag 12) | bit 12 (&H1000, RENDER_NORMAL_CLEAR in the define builder 0x14158E440;
    ''' bts ecx, 0xc at 0x14151A7BA), in group 5 = list 6 (mov byte [rdi+0x1c], 5 at 0x14151A7F3), which 0x141520A10 draws only when the refraction target was already bound in the frame ([0x143698B30],
    ''' 0x141520A82..B0C). The world accumulator has +0xB9 = 0 (the preview's frame is not first person): the law has no caller in the
    ''' app (precedent U2); its 8 techniques select VS 11007..11014 and PS 11298 / 11299 (s3_re.md 1.2), gated by ParityGate
    ''' sse-refraction-technique.</summary>
    Friend Function SseFirstPersonMaskTechnique(s As RefractionInputs) As Integer
        Dim t = 2 Or If(s.VertexColors, 1, 0) Or If(s.Skinned, 4, 0) Or If(s.ModelSpaceNormals, 0, &H18) Or &H1000
#If DEBUG Then
        ' ParityGate sse-refraction-technique's directed mutant: the 0x18 of a shape without model-space normals dropped.
        If Fo4GBufferConstants.GateMutantOn("sse-refr-mask-no-18") Then t = t And Not &H18
#End If
        Return t
    End Function

    ''' <summary>The pass group of the first-person mask (0x14151A7F3: mov byte [rdi+0x1c], 5): 5, list 6.</summary>
    Friend Const SseFirstPersonMaskGroup As Integer = 5

    ''' <summary>The refraction LOD fade (SSE 0x1414E8480, FO4 0x142169A30, the same law: <see cref="LodFadeStep"/> over
    ''' <see cref="FadeNodeLodMetric"/>): x = distance * s / 7200; x &gt; fRefractionLODFadeEnd (0.03) -&gt; no pass at all (returns -1,
    ''' 0x142169A33..4A); x &lt;= fRefractionLODFadeStart (0.025) or NaN -&gt; 1 (0x142169A87..92); between, clamp((x - end) / (start -
    ''' end), 0, 1) (0x142169A4B..94). The previous frame's x only decides [prop+0x2C], the pass alpha's "changed" mark: it forces
    ''' GetRenderPasses to rebuild the passes (0x14217A48D..4CA) and changes nothing visible in a still scene, so the step gets x as its
    ''' own previous value (a still scene); the override [0x143E5DD4C] stays -1.0 (init 0x14217E8A0, its setter 0x14217EAB0 has no
    ''' callers): inactive (resultado5 item 7).</summary>
    Friend Function LodFade(distance As Single, s As Single) As Single
        Dim f As Single, changed As Boolean
        Dim x = FadeNodeLodMetric(distance, s)
        If Not LodFadeStep(x, x, RefractionLodFadeStart, RefractionLodFadeEnd, f, changed) Then Return -1.0F
        Return f
    End Function

    ''' <summary>fRefractionLODFadeStart:LightingShader / fRefractionLODFadeEnd:LightingShader, the .data values the refraction step reads
    ''' directly (SSE 0x1420D6C70 / 0x1420D6C88, loaded at 0x14151A44A / 0x14151A442): 0.025 (0x3CCCCCCD) / 0.03 (0x3CF5C28F).</summary>
    Friend ReadOnly RefractionLodFadeStart As Single = BitConverter.Int32BitsToSingle(&H3CCCCCCD)
    Friend ReadOnly RefractionLodFadeEnd As Single = BitConverter.Int32BitsToSingle(&H3CF5C28F)

    ''' <summary>THE FADE NODE'S LOD METRIC x of both games (SSE BSFadeNode::OnVisible's 0x1414E7120): d = |the node's world bound centre
    ''' (+0xE4..+0xEC) - the camera| (0x1414E7174..71B9), x = (d * s) * 1/7200 (mulss 0x1414E71CA, then 0x1414E7208 with [0x141B2F1C0] =
    ''' 0x3911A2B4; FO4 the same constant at 0x142903DE8), stored at [fade+0x144], the previous x at [fade+0x148] (SSE 0x1414E7202..7216).
    ''' The override [0x1433D3C54] (SSE: init -1, 0x1414E6EF8..F00) replaces it when not -1 (SSE 0x1414E721E..722F); its setter (SSE
    ''' 0x1414E70F0) has no caller the preview runs: inactive.</summary>
    Friend Function FadeNodeLodMetric(distance As Single, s As Single) As Single
        Return distance * s * BitConverter.Int32BitsToSingle(&H3911A2B4)
    End Function

    ''' <summary>THE LOD FADE STEP of both games, F(x, x', start, end, *out, *mark) = FO4 0x142169A30 and SSE 0x1414E8480 (the same code;
    ''' the SSE addresses): x &gt; end (comiss / jbe 0x1414E8483..86) -&gt; *out is not written, false; the mark 0x7FFFFFFF when x' &lt;= end or unordered
    ''' (0x1414E8488..92). x &lt;= start or unordered (0x1414E849B..9E) -&gt; *out = 1.0, true, no mark (0x1414E84D7..E2). Between: *out =
    ''' minss(maxss((x - end) / (start - end), 0), 1) (0x1414E84AA..C5), true, the mark when x' &gt; end (comiss 0x1414E84A0, jbe
    ''' 0x1414E84C9; 0x1414E84CB..D0). <paramref name="marked"/> = the step wrote the mark (the "changed" word: SSE [prop+0x34], FO4
    ''' [prop+0x2C]) - it only forces the next build of passes and changes nothing drawn in a still scene.</summary>
    Friend Function LodFadeStep(x As Single, xPrevious As Single, start As Single, [end] As Single, ByRef value As Single,
                                ByRef marked As Boolean) As Boolean
        marked = False
        If x > [end] Then
            marked = Not (xPrevious > [end])
            Return False
        End If
        If Not (x > start) Then
            value = 1.0F
            Return True
        End If
        value = SseD3dx9.MinPs(SseD3dx9.MaxPs((x - [end]) / (start - [end]), 0.0F), 1.0F)
        marked = xPrevious > [end]
        Return True
    End Function

    ''' <summary>s of the refraction LOD fade (Tools/re-docs/RE_REFRACTION_BOTH_2026-10-03.md 7, 9; ola 0c pto 25): lodAdjust over the fade
    ''' node's multiplier. lodAdjust = worldFOV / fDefaultFOV (80 in both exes; FO4 [cam+0x194] 0x1421C8CDA -&gt; 0x1421C8EAA..EB2,
    ''' fDefaultFOV [0x142F979C8]; SSE [cam+0x184], 0x141516FD7), raw degree numbers, and the world camera is the PREVIEW's (user
    ''' decision): the engine's FOV number is the horizontal FOV of a 16:9 frame - NiCamera::SetPerspective (SSE 0x140EF17A0, FO4
    ''' 0x1421C8CC0) gives half-height tan(fov/2) * 0.5625 for the World scene graph - so the preview's vertical FOV v is the engine
    ''' number 2 atan(tan(v/2) / 0.5625). Skyrim SE: SseFadeScale of the fade node's type (SseFadeType); Fallout 4: lodAdjust /
    ''' LodFadeMultiplier.</summary>
    Friend Function LodScale(isSse As Boolean, isActor As Boolean) As Single
        Dim mitadV = PreviewControl.PreviewFovYDegrees * Math.PI / 360.0
        Dim fovMotor = CSng(2.0 * Math.Atan(Math.Tan(mitadV) / 0.5625) * 180.0 / Math.PI)
        Dim lodAdjust = fovMotor / 80.0F
        If isSse Then Return SseFadeScale(SseFadeType(isActor), lodAdjust)
        Return lodAdjust / LodFadeMultiplier(isSse, isActor)
    End Function

    ''' <summary>The fade node's entry of the multipliers' table. Fallout 4 (0x142F97308, filled by 0x1402CC880 from the settings' .data
    ''' defaults - user decision 3-oct-2026: the exe's defaults, never the installed INI): byte [node+0x11C] 0 or 1 (a NIF root, a
    ''' reference's root; measured live) -&gt; fLODFadeOutMultObjects 4.5 (0x142EDB0C0); 3 (an actor's skeleton.nif root) -&gt;
    ''' fLODFadeOutMultActors 6.0 (0x142EDB090; the player's factor [[0x1432DD370]+0xCC8]+0x78 is not applied: the preview has no
    ''' player). Skyrim SE: the entry of the fade node's type (SseFadeType) in its table (SseFadeMultiplier): an actor 6.0, an object 5.0.
    ''' S5 F7d: Fallout 4's entry read from its one table (Fo4FadeNodeLaw.Fo4FadeMultiplier, D-S5-15), type 3 or 0.</summary>
    Friend Function LodFadeMultiplier(isSse As Boolean, isActor As Boolean) As Single
        If isSse Then Return SseFadeMultiplier(SseFadeType(isActor))
        Return Fo4FadeNodeLaw.Fo4FadeMultiplier(If(isActor, 3, 0))
    End Function

    ''' <summary>The type nibble [fade+0x153] AND 0xF of the fade node the preview's scene gives a Skyrim SE shape (s3_re.md 2.3, 2.4): an
    ''' actor's 3D root 3 (QueuedCharacter with an NPC_ base: 0x1401AA120 -&gt; 3, SetFadeType 0x1414E6A10 from the TESProcessor 0x1401D19CC);
    ''' a loose NIF's root 0 (BSFadeNode::Create 0x1414E5990 -&gt; init 0x1414E5EB0).</summary>
    Friend Function SseFadeType(isActor As Boolean) As Integer
#If DEBUG Then
        ' ParityGate refraction-law / ShadowGate --sse-refraction-normals directed mutants: an actor's fade node read with the objects' entry.
        If isActor AndAlso (Fo4GBufferConstants.GateMutantOn("sse-fade-actor5") OrElse Fo4GBufferConstants.GateMutantOn("sse-refr-fade-objects")) Then Return 0
#End If
        Return If(isActor, 3, 0)
    End Function

    ''' <summary>SKYRIM SE'S LOD-FADE MULTIPLIERS, the table [0x1420D6640 + 4 type] (11 entries; its image values are the defaults below
    ''' until the writers run) as its two writers leave it - the Settings init 0x14019EF60 (0x14019F264..2E5) and 0x1401AA300
    ''' (0x1401AA317..35F; called by 0x14065CC47 and 0x1409AB5C5 / 5FD / 635 / 6A1), which copy the same Settings from their .data
    ''' defaults (user decision 3-oct-2026: the exe's values, never the INI): [0] [1] [4] [5] [8] fLODFadeOutMultObjects:LOD [0x142077C30]
    ''' 5.0; [2] fLODFadeOutMultItems:LOD [0x142077C18] 3.0; [3] fLODFadeOutMultActors:LOD [0x142077C00] 6.0; [6] 0.0 (xorps 0x14019F2D0, store 0x14019F2D3); [7]
    ''' -1.0 ([0x1417E2820] loaded at 0x14019F2DB, stored at 0x14019F2E3); [9] the image's 0x358637BD (1e-6, no writer); [10] fLODFadeOutMultSkyCell:LOD [0x142077C48] 1.0. The reader
    ''' indexes it with the nibble AND 0xF (0x1414E7135); a type above 10 reads the next .data words, which no nibble writer produces
    ''' (s3_re.md 2.3, 13 writers): an exception here, not a value.</summary>
    Friend Function SseFadeMultiplier(fadeType As Integer) As Single
        Select Case fadeType
            Case 0, 1, 4, 5, 8 : Return BitConverter.Int32BitsToSingle(&H40A00000)
            Case 2 : Return BitConverter.Int32BitsToSingle(&H40400000)
            Case 3 : Return BitConverter.Int32BitsToSingle(&H40C00000)
            Case 6 : Return 0.0F
            Case 7 : Return BitConverter.Int32BitsToSingle(&HBF800000)
            Case 9 : Return BitConverter.Int32BitsToSingle(&H358637BD)
            Case 10 : Return BitConverter.Int32BitsToSingle(&H3F800000)
            Case Else : Throw New ArgumentOutOfRangeException(NameOf(fadeType), fadeType, "Skyrim SE's fade types are 0..10 (the 11 entries of 0x1420D6640)")
        End Select
    End Function

    ''' <summary>s of BSFadeNode::OnVisible's 0x1414E7120 (0x1414E7120..716A): m = SseFadeMultiplier(type); m &gt; 0 (comiss / jbe: not 0,
    ''' not negative, not NaN) -&gt; lodAdjust / m (divss 0x1414E7148), else 0.2 ([0x141B5BDF8] = 0x3E4CCCCD, 0x1414E714E) - that branch also
    ''' sets [+0xF4] |= 0x4000 and [+0x130] = 1.0 (0x1414E7160 / 0x1414E716A), except type 6, which skips both (0x1414E715A cmp 6 / je
    ''' 0x1414E7174): the node's current fade stays 1.0, the FadeNode130 the app already reads.</summary>
    Friend Function SseFadeScale(fadeType As Integer, lodAdjust As Single) As Single
        Dim m = SseFadeMultiplier(fadeType)
#If DEBUG Then
        ' ParityGate refraction-law's directed mutant: the m &lt;= 0 branch dropped (lodAdjust / m whatever m).
        If Fo4GBufferConstants.GateMutantOn("sse-fade-m0-noclamp") Then Return lodAdjust / m
#End If
        If m > 0.0F Then Return lodAdjust / m
        Return BitConverter.Int32BitsToSingle(&H3E4CCCCD)
    End Function

    ''' <summary>Ola 0c pto 25, the preview's scene as the game's graph (user decision rev-04): a shape mounted on a character's skeleton
    ''' (<paramref name="mountedOnSkeleton"/> = skinned, or a rigid piece anchored to a bone) hangs from that actor's skeleton root - its
    ''' fade node, the Actors entry (byte [node+0x11C] = 3, measured live) - and the group is the <paramref name="skeleton"/> the scene's
    ''' resolver gives it (one actor per SkeletonInstance); without a skeleton, or not mounted, the model is an object: the root of its
    ''' <paramref name="nif"/> (idx 0, the Objects entry).
    ''' <para>S5 F7f (user decision D-S5-19 of 23-nov-2026, Q3: "el nodo de fade es el de la PROPIA PRENDA (su raiz), tambien sobre el cuerpo"): only an
    ''' actor's piece (<paramref name="actorPiece"/>, GameAttachLaw.IsActorPiece: NPC Manager and its NpcRenderHost editors) is in its
    ''' actor's group; a loose piece (Wardrobe Manager alone or on the preset's body, every loose host) is an object of its own NIF's root,
    ''' skinned or not, in both games. It replaces D-S5-18 (S5 F7d: Skyrim SE's loose rigid piece under the view's actor's root) and, for
    ''' the loose piece, rev-04.</para></summary>
    Friend Function FadeGroupOf(actorPiece As Boolean, mountedOnSkeleton As Boolean, skeleton As Object, nif As Object) As (Key As Object, IsActor As Boolean)
#If DEBUG Then
        ' ParityGate refraction-law / ShadowGate --sse-fade-node [sse-fade-groups] directed mutant: a loose piece mounted on the view's
        ' skeleton in its actor's group (rev-04's law for the loose piece, before D-S5-19).
        If Fo4GBufferConstants.GateMutantOn("fade-loose-actor") Then actorPiece = True
        ' ShadowGate --sse-fade-node [sse-fade-groups]'s directed mutant (rev-L7-2): a loose RIGID piece too in an actor's group (the torch
        ' D-S5-19 Q3 names: not mounted on the skeleton, so fade-loose-actor alone leaves it an object)
        If Fo4GBufferConstants.GateMutantOn("fade-loose-rigid-actor") AndAlso Not actorPiece AndAlso skeleton IsNot Nothing Then actorPiece = True : mountedOnSkeleton = True
#End If
        If actorPiece AndAlso mountedOnSkeleton AndAlso skeleton IsNot Nothing Then Return (skeleton, True)
        Return (nif, False)
    End Function

    ''' <summary>THE CONSTANT OF ISREFRACTION, cb2[0] Tint of both games' record (the offset and the alpha the pass keeps are the records'
    ''' own text: PS 15822 / i3658, S4 F5): SSE Tint = ISM+0x98..+0xA4 (UpdateParams 0x141565A20), which the ISM init writes (0, 0, 0, 0.3)
    ''' (0x1414ED859..867: +0x98 = +0x9C = +0xA0 = 0, +0xA4 = 0x3E99999A; S4 F3.10, s4_re 7); FO4 (0, 0, 0, 0.3).</summary>
    Friend Function ImageSpaceConstants(isSse As Boolean) As OpenTK.Mathematics.Vector4
#If DEBUG Then
        ' ParityGate sse-post-law [refraction]: the tint of the ISRefraction ctor (0x1414ED413 / 41A) without the ISM init.
        If isSse AndAlso Fo4GBufferConstants.GateMutantOn("sse-refr-tint-zero") Then Return New OpenTK.Mathematics.Vector4(0, 0, 0, 0)
#End If
        Return New OpenTK.Mathematics.Vector4(0, 0, 0, 0.3F)
    End Function
End Module

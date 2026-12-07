''' <summary>S6 F4 (X18 / P7, user decision P-S6-2 of 14-nov-2026): THE one seat of a NEW NiAlphaProperty block of the two games - the engine's
''' constructor, flags 0x00EC (blend off, SRC_ALPHA / INV_SRC_ALPHA, test off, test function ALWAYS, bits 13-15 clear) and threshold 0:
''' Skyrim SE 0x140EF2A20 -&gt; 0x140EDCBC0 -&gt; 0x140EEB940, +0x30 = 0x00EC (0x140EF2AB1..AB6), +0x32 = 0 (0x140EF2ABA), the 18 creators
''' verified (s6_re 5); Fallout 4 0x142176880, +0x28 = 0x00EC (0x142176898..89D), +0x2A = 0 (0x1421768A4).
''' <list type="bullet">
''' <item>Skyrim SE, only when the block is created: <c>And &amp;HF3FF Or &amp;H1000</c> - the test function GREATER (4) whatever the test bit,
''' as the decal creator (0x1404B23F6, 0x1404B2402, 0x1404B240A), the exe's other creators and the CK (SetTestMode(4)). The writer
''' (FO4UnifiedMaterial_Class.WriteAlphaPropertyToShape) then touches only the test bit (SetTest), so an existing block keeps its bits 10-12
''' (the 24 GEQUAL blocks of stormbearcloak* stay GEQUAL). The draw does not read bits 10-12; corpus: 0 ALWAYS. The saved file is the one of
''' before S6 (NiflySharp's default &amp;H12EC: the same bits 10-15 once the writer has written bits 0-9 and the threshold).</item>
''' <item>Fallout 4 (W4, ApplyMaterialData 0x1421715E0): the test function stays the constructor's, ALWAYS - the app as the engine.</item>
''' </list></summary>
Friend Module EngineAlphaProperty

    ''' <summary>A new block of <paramref name="isSse"/>'s game (the NIF's: NewBlockFor).</summary>
    Friend Function NewBlock(isSse As Boolean) As NiflySharp.Blocks.NiAlphaProperty
        Dim alp As New NiflySharp.Blocks.NiAlphaProperty()
        alp.Flags.Value = &HECUS
        alp.Threshold = 0
        If Not isSse Then Return alp
#If DEBUG Then
        ' MaterialSaveGate M11 (a)'s directed mutant (S6 F5, G5): Skyrim SE's block left at the constructor (bits 10-12 = 0).
        If Fo4GBufferConstants.GateMutantOn("alpha-ctor-only") Then Return alp
#End If
        alp.Flags.Value = CUShort((alp.Flags.Value And &HF3FFUS) Or &H1000US)
        Return alp
    End Function

    ''' <summary>A new block for <paramref name="nif"/>: the game of the NIF (NifSceneVisibility.TracedEngine, user decision P-r2-2: bsver 100 and
    ''' 83 Skyrim SE, 130 Fallout 4). A NIF of no traced game: no law is applied - NiflySharp's block, as before S6.</summary>
    Friend Function NewBlockFor(nif As Nifcontent_Class_Manolo) As NiflySharp.Blocks.NiAlphaProperty
        Dim juego = NifSceneVisibility.TracedEngine(nif)
        Return If(juego.HasValue, NewBlock(juego.Value), New NiflySharp.Blocks.NiAlphaProperty())
    End Function

End Module

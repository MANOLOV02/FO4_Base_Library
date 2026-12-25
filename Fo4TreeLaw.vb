Option Strict On
Option Explicit On

Imports OpenTK.Mathematics

''' <summary>THE CONSTANTS OF A FALLOUT 4 TREE (a lighting shape with TREE_ANIM, flag 61: bit 10 of the G-buffer technique, bit 26 of the utility one): the three the vertex stage sways it with, as
''' BSLightingShader::SetupGeometry (<c>0x142206CD7..F42</c>) and BSUtilityShader::SetupGeometry (<c>0x142241C11..E8B</c>) write them. «Node» is the shape's fade node (<c>[property+0x48]</c>: the root
''' of its 3D); «leaf», that node when it is a BSLeafAnimNode or a BSTreeNode (its virtual functions +0x220 / +0x228).
''' <para>The stage divides by TreeParams.x, so without it every vertex is a NaN and the tree is not drawn. The preview has no weather: the wind is the one of speed 0, whose minimum and maximum are 0 and
''' leave each vertex where the file has it.</para>
''' Gate: ShadowGate <c>--fo4-vertex-constants</c>. Debug mutants: fo4-tree-no-constants, fo4-tree-radius.</summary>
Friend Module Fo4TreeLaw

    ''' <summary>TREE_ANIM in the G-buffer technique (<c>0x142206CD7</c>: bt 0xa).</summary>
    Friend Const GBufferTreeBit As UInteger = 1UI << 10
    ''' <summary>TREE_ANIM in the utility technique (<c>0x142241C11</c>: bt 0x1a).</summary>
    Friend Const UtilityTreeBit As UInteger = 1UI << 26

    ''' <summary>[0x142466444]: the size of a tree without a node, or whose node has no radius.</summary>
    Friend ReadOnly NoNodeSize As Single = BitConverter.UInt32BitsToSingle(&H7F7FFFFFUI)

    ''' <summary>The scale of the wind's strengths: 300, the immediate xmm7 of <c>0x142206F21</c> and [0x1429295FC] of <c>0x142241E5F</c>.</summary>
    Friend Const WindStrengthScale As Single = 300.0F

    ''' <summary>What a BSLeafAnimNode holds of its sway: the squared distance to the camera (+0x1C0), the amplitude (+0x1C4), the frequency (+0x1C8) and the clock of its last draw (+0x1D0).</summary>
    Friend Structure Leaf
        Public DistanceSquared As Single
        Public Amplitude As Single
        Public Frequency As Single
        Public Clock As Single
    End Structure

    ''' <summary>The leaf as its constructor leaves it (<c>0x14217F900</c>: 0, [0x142F974C0] = 10, [0x142F974D8] = 4, 0): the game moves the first and the last with its camera and its clock, which the
    ''' preview does not have.</summary>
    Friend ReadOnly LeafAtRest As New Leaf With {.DistanceSquared = 0.0F, .Amplitude = 10.0F, .Frequency = 4.0F, .Clock = 0.0F}

    ''' <summary>TreeParams. x = twice the radius of the node's world bound (+0xBC, <c>0x142206E43..5A</c>; the bound: EngineWorldBound.FadeNodeBound), or NoNodeSize when there is no node or its radius is
    ''' not above 0 (<c>0x142206E5C</c>). y = 0 (<c>0x142206E88</c>). z = the leaf's amplitude faded by its distance (<c>0x142206DF2..E3F</c>, the arithmetic of SseLightingConstants.TreeFade; its band, the
    ''' same 3600 and 4600, written by <c>0x142181ADF..AF7</c>), 0 without a leaf (<c>0x142206E90</c>). w = the leaf's frequency, 1 without one (<c>0x142206E99..EAD</c>). The amplitude's factor
    ''' [0x142F974B0] (<c>0x14217FAB0</c>) is 1.</summary>
    Friend Function TreeParams(nodeRadius As Single?, hoja As Leaf?) As Vector4
        Dim r = nodeRadius.GetValueOrDefault(0.0F)
        Dim x As Single = If(r > 0.0F, r + r, NoNodeSize)
#If DEBUG Then
        If Fo4GBufferConstants.GateMutantOn("fo4-tree-radius") AndAlso r > 0.0F Then x = r
#End If
        If Not hoja.HasValue Then Return New Vector4(x, 0.0F, 0.0F, 1.0F)
        Dim a As New SseLightingConstants.SseTreeAnim With {.Present = True, .F158 = hoja.Value.DistanceSquared, .F15C = hoja.Value.Amplitude}
        Return New Vector4(x, 0.0F, SseLightingConstants.TreeFade(a, SseLightingConstants.LeafAnimDampenBand), hoja.Value.Frequency)
    End Function

    ''' <summary>WindVector at rest (<c>0x142206CFC..D6E</c>, <c>0x142241DF5..E37</c>): the wind's angle [0x143E5DE3C] (0 until a weather writes it), 0, the leaf's clock of the previous draw and the game's
    ''' clock, both 0. y is the grass's ([property+0xF4]: in the G-buffer only with bit 23, <c>0x142206EB7..EF6</c>); of the utility stages only those of bit 30 - TREE_ANIM with flag 60, which no
    ''' installed file has - read it.</summary>
    Friend Function WindVector(hoja As Leaf?) As Vector4
        Return New Vector4(0.0F, 0.0F, If(hoja.HasValue, hoja.Value.Clock, 0.0F), 0.0F)
    End Function

    ''' <summary>WindVectorEx of a weather of wind <paramref name="speed"/> and <paramref name="turbulence"/>, 0 to 1 (<c>0x1406BE2C0..334</c>: the minimum ((1 - t) + 0 t) s, the maximum ((1 - t) + 1.5 t) s,
    ''' the frequency 0.5 (1 - t) + 4 t; <c>0x142206EF9..F42</c>: the first two x 300). w has no writer (Fo4EngineNoWriter).</summary>
    Friend Function WindVectorEx(speed As Single, turbulence As Single) As Vector4
        Dim calma As Single = 1.0F - turbulence
        Return New Vector4((turbulence * 0.0F + calma) * speed * WindStrengthScale, (turbulence * 1.5F + calma) * speed * WindStrengthScale, calma * 0.5F + turbulence * 4.0F, 0.0F)
    End Function

End Module

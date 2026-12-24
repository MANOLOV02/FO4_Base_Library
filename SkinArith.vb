Imports System.Runtime.InteropServices

''' <summary>THE ARITHMETIC OF THE CPU'S SKIN (pre-S7 T3, D8). Every caller of the skin's loops says which one it wants: there is no default.
''' <para>IEEE and FTZ + DAZ differ only on subnormal numbers (below 1.18e-38 in Single).</para></summary>
Public Enum SkinArith
    ''' <summary>IEEE 754 with subnormals, the thread's own state: the bake, the exporters, the gates of the law.</summary>
    Ieee = 0
    ''' <summary>A subnormal input or result is a zero of its sign (MXCSR FTZ + DAZ): the view, whose GPU twin is AppSkinLaw.AppIeeeGlsl.</summary>
    VistaFtzDaz = 1
End Enum

''' <summary>THE SCOPE OF SkinArith.VistaFtzDaz ON A THREAD: FTZ + DAZ of the MXCSR (UCRT _controlfp_s, _DN_FLUSH over _MCW_DN) from its creation to its Dispose,
''' which puts back the thread's state. With Ieee it does nothing.
''' <para>THE STATE IS THE THREAD'S: the scope goes INSIDE the body of each range of a parallel loop (SkinningHelper.PorRangos), never around the loop: the pool's
''' threads would go on in IEEE (measured: C:\RE-Tooling\docs\pre_s7\banco_r3\out\rv40.txt, 100 % of the special elements).</para>
''' <para>ONLY AROUND THE SKIN'S ARITHMETIC: never around a GL call (the driver's code would run with it) nor the palette (BuildPosePalette, the input the
''' GPU shares). One pair costs 39.5 ns (same bench).</para></summary>
Friend Structure SkinArithScope
    Implements IDisposable

    ''' <summary>float.h: the mask of the denormal control and its flush value.</summary>
    Friend Const McwDn As UInteger = &H3000000UI
    Friend Const DnFlush As UInteger = &H1000000UI

    <DllImport("ucrtbase.dll", CallingConvention:=CallingConvention.Cdecl, ExactSpelling:=True)>
    Private Shared Function _controlfp_s(ByRef current As UInteger, newValue As UInteger, mask As UInteger) As Integer
    End Function

    Private ReadOnly _abierto As Boolean
    Private ReadOnly _antes As UInteger

    Friend Sub New(aritmetica As SkinArith)
#If DEBUG Then
        ' ShadowGate --edit-skin-twin-ftz mutant "twin-ftz-caller": the scope is the caller's (RenderableMesh.UpdateSkinBuffers_GL), not each range's.
        If Fo4GBufferConstants.GateMutantOn("twin-ftz-caller") Then aritmetica = SkinArith.Ieee
#End If
        If aritmetica <> SkinArith.VistaFtzDaz Then Return
        _antes = Estado()
        _abierto = True
        Poner(DnFlush)
    End Sub

    Friend Sub Dispose() Implements IDisposable.Dispose
        If _abierto Then Poner(_antes)
    End Sub

    ''' <summary>The denormal control of this thread (_MCW_DN bits; 0 = IEEE, what .NET leaves).</summary>
    Friend Shared Function Estado() As UInteger
        Dim actual As UInteger = 0UI
        _controlfp_s(actual, 0UI, 0UI)
        Return actual And McwDn
    End Function

    Friend Shared Sub Poner(dn As UInteger)
        Dim actual As UInteger = 0UI
        _controlfp_s(actual, dn, McwDn)
    End Sub
End Structure

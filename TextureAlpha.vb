Option Strict On
Option Explicit On

Imports OpenTK.Graphics.OpenGL4

''' <summary>The alpha of a texture's level 0 as a shader samples it, 0 to 1: its first row, and the smallest and the largest of the whole.</summary>
Friend NotInheritable Class TextureAlpha
    Friend FirstRow As Single()
    Friend Smallest As Single, Largest As Single
End Class

''' <summary>THE ALPHA OF A TEXTURE THE CARD HOLDS, asked of the card (user decision of 30-dec-2026: a texture's file is read once): a compute pass over its level 0 that keeps its first row, the smallest and the
''' largest, so nothing else comes back. texelFetch gives what every shader gets: the swizzle the loader put (DirectXDDSLoader), 1 for a format without alpha, and the card's own decoding of a compressed block.
''' Reading the pixels back (GetTexImage) would make the driver decode the blocks on the processor, as slow as decoding the file. A slot of the control (PreviewControl.TextureAlphaProgram).</summary>
Friend Class TextureAlpha_Shader_Class
    Inherits Shader_Base_Class

    ''' <summary>The bits of a float that is not negative keep its order, so the smallest and the largest are integer atomics: a group's, then the image's.</summary>
    Friend Const Source As String = "#version 430 core
layout(local_size_x = 16, local_size_y = 16) in;
layout(binding = 0) uniform sampler2D uTexture;
layout(std430, binding = 0) buffer Alpha { uint smallest; uint largest; uint firstRow[]; };
shared uint groupSmallest;
shared uint groupLargest;
void main() {
    if (gl_LocalInvocationIndex == 0u) { groupSmallest = 0xFFFFFFFFu; groupLargest = 0u; }
    barrier();
    ivec2 p = ivec2(gl_GlobalInvocationID.xy);
    if (all(lessThan(p, textureSize(uTexture, 0)))) {
        uint a = floatBitsToUint(max(texelFetch(uTexture, p, 0).a, 0.0));
        atomicMin(groupSmallest, a);
        atomicMax(groupLargest, a);
        if (p.y == 0) firstRow[p.x] = a;
    }
    barrier();
    if (gl_LocalInvocationIndex == 0u) { atomicMin(smallest, groupSmallest); atomicMax(largest, groupLargest); }
}
"

    ''' <summary>F9: the program's spec (ProgramCatalog and the slot read it).</summary>
    Friend Shared ReadOnly Spec As ProgramSpec = ComputeSpecOf(Source)

    ''' <summary>F9: the program already built from Spec.</summary>
    Friend Sub New(programId As Integer)
        MyBase.New(programId, Spec)
    End Sub

#If DEBUG Then
    ''' <summary>GATE ONLY (WmMismaEscenaGate --mode edits [palette-read]): how many textures were asked, and a failure in the middle of one.</summary>
    Friend Shared GateReads As Integer
    Friend Shared GateFailInside As Boolean
#End If

    ''' <summary>The alpha of the 2D texture <paramref name="texture"/> of the current context; Nothing when it cannot be told: a texture of integers, which a sampler2D does not read, or a read that fails (a line
    ''' in the log, with <paramref name="path"/>). Never throws. What it binds - the program, the active unit, unit 0's texture and sampler, the storage buffer and its binding 0 - is left as it was.</summary>
    Friend Function AlphaOf(texture As Integer, path As String) As TextureAlpha
#If DEBUG Then
        GateReads += 1
#End If
        Dim programa = GL.GetInteger(GetPName.CurrentProgram), unidad = GL.GetInteger(GetPName.ActiveTexture), general = GL.GetInteger(BufferEnlazado)
        Dim enCero, desde, bytes, nuestro As Integer
        GL.GetInteger(CType(All.ShaderStorageBufferBinding, GetIndexedPName), 0, enCero)
        GL.GetInteger(CType(All.ShaderStorageBufferStart, GetIndexedPName), 0, desde)
        GL.GetInteger(CType(All.ShaderStorageBufferSize, GetIndexedPName), 0, bytes)
        GL.ActiveTexture(TextureUnit.Texture0)
        Dim textura = GL.GetInteger(GetPName.TextureBinding2D), muestreador = GL.GetInteger(GetPName.SamplerBinding)
        Try
            DirectXDDSLoader.DrainGlErrors()
            GL.BindTexture(TextureTarget.Texture2D, texture)
            GL.BindSampler(0, 0)
            Dim ancho, alto, tipo As Integer
            GL.GetTexLevelParameter(TextureTarget.Texture2D, 0, GetTextureParameter.TextureWidth, ancho)
            GL.GetTexLevelParameter(TextureTarget.Texture2D, 0, GetTextureParameter.TextureHeight, alto)
            GL.GetTexLevelParameter(TextureTarget.Texture2D, 0, GetTextureParameter.TextureRedType, tipo)
            If ancho <= 0 OrElse alto <= 0 OrElse tipo = All.Int OrElse tipo = All.UnsignedInt Then Return Nothing
            Dim r(ancho + 1) As UInteger                                                      ' smallest, largest, the first row
            r(0) = UInteger.MaxValue
            nuestro = GL.GenBuffer()
            GL.BindBuffer(BufferTarget.ShaderStorageBuffer, nuestro)
            GL.BufferData(BufferTarget.ShaderStorageBuffer, r.Length * 4, r, BufferUsageHint.StreamRead)
            GL.BindBufferBase(BufferRangeTarget.ShaderStorageBuffer, 0, nuestro)
            Use()
#If DEBUG Then
            If GateFailInside Then Throw New InvalidOperationException("the gate's failure in the middle of a read")
#End If
            GL.DispatchCompute((ancho + 15) \ 16, (alto + 15) \ 16, 1)
            GL.MemoryBarrier(MemoryBarrierFlags.BufferUpdateBarrierBit)
            Gl43.GetBufferSubData(nuestro, IntPtr.Zero, r.Length * 4, r)
            Dim falla = GL.GetError()
            If falla <> ErrorCode.NoError Then Throw New InvalidOperationException($"GL error {falla}")
            Dim valores = Array.ConvertAll(r, Function(b) BitConverter.UInt32BitsToSingle(b))
            Return New TextureAlpha With {.Smallest = valores(0), .Largest = valores(1), .FirstRow = valores.Skip(2).ToArray()}
        Catch ex As Exception
            Dim msg = ex.Message
            Logger.LogLazy(Function() $"[TEXTURE-ALPHA] {path}: not read from the card ({msg}); an effect that looks its alpha up in it counts as painting")
            Return Nothing
        Finally
#If DEBUG Then
            ' WmMismaEscenaGate --mode edits [palette-read]'s directed mutant: what was bound is not put back
            If Not Fo4GBufferConstants.GateMutantOn("texture-alpha-state-left") Then
#End If
            GL.BindTexture(TextureTarget.Texture2D, textura)
            GL.BindSampler(0, muestreador)
            GL.ActiveTexture(CType(unidad, TextureUnit))
            Gl43.UseProgram(programa)
            If enCero <> 0 AndAlso bytes > 0 Then
                GL.BindBufferRange(BufferRangeTarget.ShaderStorageBuffer, 0, enCero, New IntPtr(desde), bytes)
            Else
                GL.BindBufferBase(BufferRangeTarget.ShaderStorageBuffer, 0, enCero)
            End If
            GL.BindBuffer(BufferTarget.ShaderStorageBuffer, general)
#If DEBUG Then
            End If
#End If
            If nuestro <> 0 Then GL.DeleteBuffer(nuestro)
        End Try
    End Function

    Private Const BufferEnlazado As GetPName = CType(All.ShaderStorageBufferBinding, GetPName)
End Class

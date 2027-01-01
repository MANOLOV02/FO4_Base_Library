Option Strict On
Option Explicit On

Imports OpenTK.Graphics.OpenGL4
Imports OpenTK.Mathematics

''' <summary>HOW FAR THE EFFECTS THAT FADE OUT ARE SEEN (user decision of 31-dec-2026: when a model opens, a glow or a smoke is fitted only up to where it can be told from what is behind it, and the limit is a slider). A
''' compute pass over the same frame presented with their colour and without it, and over the nearest and the farthest surface they have in each pixel: of every pixel that changes more than the limit in some channel
''' of the image, where those two surfaces are, along the axes of the view. Nothing else comes back from the card. A slot of the control (PreviewControl.VisibleReachProgram).</summary>
Friend Class VisibleReach_Shader_Class
    Inherits Shader_Base_Class

    ''' <summary>The two images in GL rows, the three depths in the engine frame's D3D rows (PreviewControl.BeginD3dRowsStage). A surface behind the scene's depth is not seen: a pixel whose nearest one is behind it changed
    ''' by the glow of the post over something solid, and the farthest one counts up to the scene. What is seen gives its box and, for each side of the frame, how far back the eye has to go for
    ''' that side to hold every point: the largest of depth towards the eye and distance to the side over its tangent, whatever the focus is (Seen.Asks). The bits of a float, with the sign turned, keep its order: the extremes are integer atomics, a group's and then the image's.</summary>
    Friend Const Source As String = "#version 430 core
layout(local_size_x = 16, local_size_y = 16) in;
layout(binding = 0) uniform sampler2D uWith;
layout(binding = 1) uniform sampler2D uWithout;
layout(binding = 2) uniform sampler2D uNearest;
layout(binding = 3) uniform sampler2D uFarthest;
layout(binding = 4) uniform sampler2D uScene;
uniform vec2 uTan;
uniform vec2 uDepthLin;
uniform vec2 uFrameTan;
uniform int uLimit;
layout(std430, binding = 0) buffer Reach { uint smallest[3]; uint largest[3]; uint reach[4]; uint pixels; };
shared uint groupSmallest[3];
shared uint groupLargest[3];
shared uint groupReach[4];
shared uint groupPixels;
uint ordered(float f) { uint u = floatBitsToUint(f); return (u & 0x80000000u) != 0u ? ~u : (u | 0x80000000u); }
void grow(vec2 ndc, float d) {
    float z = uDepthLin.x / (uDepthLin.y + (1.0 - d));
    vec3 p = vec3(ndc * uTan * z, z);
    for (int i = 0; i < 3; i++) { uint o = ordered(p[i]); atomicMin(groupSmallest[i], o); atomicMax(groupLargest[i], o); }
    vec2 side = p.xy / uFrameTan;
    atomicMax(groupReach[0], ordered(side.x - z));
    atomicMax(groupReach[1], ordered(-side.x - z));
    atomicMax(groupReach[2], ordered(side.y - z));
    atomicMax(groupReach[3], ordered(-side.y - z));
}
void main() {
    if (gl_LocalInvocationIndex == 0u) {
        for (int i = 0; i < 3; i++) { groupSmallest[i] = 0xFFFFFFFFu; groupLargest[i] = 0u; }
        for (int i = 0; i < 4; i++) groupReach[i] = 0u;
        groupPixels = 0u;
    }
    barrier();
    ivec2 p = ivec2(gl_GlobalInvocationID.xy);
    ivec2 size = textureSize(uWith, 0);
    if (all(lessThan(p, size))) {
        ivec3 a = ivec3(round(texelFetch(uWith, p, 0).rgb * 255.0));
        ivec3 b = ivec3(round(texelFetch(uWithout, p, 0).rgb * 255.0));
        ivec3 change = abs(a - b);
        if (max(change.r, max(change.g, change.b)) > uLimit) {
            ivec2 row = ivec2(p.x, size.y - 1 - p.y);
            float nearest = texelFetch(uNearest, row, 0).r;
            float scene = texelFetch(uScene, row, 0).r;
            if (nearest < 1.0 && nearest <= scene) {
                vec2 ndc = (vec2(p) + 0.5) * 2.0 / vec2(size) - 1.0;
                grow(ndc, nearest);
                grow(ndc, min(texelFetch(uFarthest, row, 0).r, scene));
                atomicAdd(groupPixels, 1u);
            }
        }
    }
    barrier();
    if (gl_LocalInvocationIndex == 0u && groupPixels > 0u) {
        for (int i = 0; i < 3; i++) { atomicMin(smallest[i], groupSmallest[i]); atomicMax(largest[i], groupLargest[i]); }
        for (int i = 0; i < 4; i++) atomicMax(reach[i], groupReach[i]);
        atomicAdd(pixels, groupPixels);
    }
}
"

    ''' <summary>F9: the program's spec (ProgramCatalog and the slot read it).</summary>
    Friend Shared ReadOnly Spec As ProgramSpec = ComputeSpecOf(Source)

    ''' <summary>F9: the program already built from Spec.</summary>
    Friend Sub New(programId As Integer)
        MyBase.New(programId, Spec)
    End Sub
End Class

''' <summary>The images and the depths VisibleReach_Shader_Class compares, of one control and its GL context: allocated by a measure and let go when it ends.</summary>
Friend NotInheritable Class VisibleReach
    Private _w As Integer, _h As Integer, _fbo As Integer
    Private _with As Integer, _without As Integer, _nearest As Integer, _farthest As Integer
    Private ReadOnly _scene As New SceneDepthCopy()

    ''' <summary>The targets at the size of the frame.</summary>
    Friend Sub Ensure(w As Integer, h As Integer)
        If _with <> 0 AndAlso w = _w AndAlso h = _h Then Return
        Free()
        Dim nueva = Function(formato As SizedInternalFormat) As Integer
                        Dim t = Gl43.CreateTexture(TextureTarget.Texture2D)
                        Gl43.TexStorage2D(t, TextureTarget2d.Texture2D, 1, formato, w, h)
                        Gl43.TexParameter(t, TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, CInt(TextureMinFilter.Nearest))
                        Gl43.TexParameter(t, TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, CInt(TextureMagFilter.Nearest))
                        If formato = SizedInternalFormat.Depth24Stencil8 Then Gl43.TexParameter(t, TextureTarget.Texture2D, TextureParameterName.DepthStencilTextureMode, CInt(All.DepthComponent))
                        Return t
                    End Function
        _with = nueva(SizedInternalFormat.Rgba8) : _without = nueva(SizedInternalFormat.Rgba8)
        ' the frame's own depth format (SceneTargets): a surface that wrote the scene's depth has the same bits here
        _nearest = nueva(SizedInternalFormat.Depth24Stencil8) : _farthest = nueva(SizedInternalFormat.Depth24Stencil8)
        _fbo = GL.GenFramebuffer()
        _w = w : _h = h
    End Sub

    ''' <summary>The image presented (<paramref name="display"/>, the display target's renderbuffer) kept: the one with the effects' colour, or the one without it.</summary>
    Friend Sub Keep(display As Integer, withThem As Boolean)
        GL.CopyImageSubData(display, ImageTarget.Renderbuffer, 0, 0, 0, 0, If(withThem, _with, _without), ImageTarget.Texture2D, 0, 0, 0, 0, _w, _h, 1)
    End Sub

    ''' <summary>The nearest and the farthest surface of what <paramref name="draw"/> draws, with no colour, in the middle of a frame drawn in <paramref name="frameFbo"/>, whose depth is kept first. What was bound is bound again.</summary>
    Friend Sub Depths(frameFbo As Integer, draw As Action(Of DepthFunction))
        _scene.CopyFrom(frameFbo, _w, _h)
        Try
            For Each cual In {(Tex:=_nearest, Vacia:=1.0F, Func:=DepthFunction.Less), (Tex:=_farthest, Vacia:=0.0F, Func:=DepthFunction.Greater)}
                GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo)
                Gl43.FramebufferTexture(_fbo, FramebufferAttachment.DepthStencilAttachment, cual.Tex, 0)
                GL.DrawBuffer(DrawBufferMode.None)
                GL.DepthMask(True)
                GL.ClearBuffer(ClearBufferCombined.DepthStencil, 0, cual.Vacia, 0)
                draw(cual.Func)
            Next
        Finally
            Gl43.FramebufferTexture(_fbo, FramebufferAttachment.DepthStencilAttachment, 0, 0)
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, frameFbo)
        End Try
    End Sub

    ''' <summary>What changes more than <paramref name="limit"/> levels of 255, in the view of <paramref name="projection"/>: X to the right of the image, Y up, Z away from the eye. <paramref name="frameTan"/>: the tangents of
    ''' the half angles of the frame it has to fit. Nothing: no pixel does. Throws when the card cannot answer.</summary>
    Friend Function Measure(p As VisibleReach_Shader_Class, projection As Matrix4, frameTan As Vector2, limit As Integer) As InImage?
        Dim r = {UInteger.MaxValue, UInteger.MaxValue, UInteger.MaxValue, 0UI, 0UI, 0UI, 0UI, 0UI, 0UI, 0UI, 0UI}
        DirectXDDSLoader.DrainGlErrors()
        Dim buf = GL.GenBuffer(), texturas = {_with, _without, _nearest, _farthest, _scene.Texture}
        Try
            GL.BindBuffer(BufferTarget.ShaderStorageBuffer, buf)
            GL.BufferData(BufferTarget.ShaderStorageBuffer, r.Length * 4, r, BufferUsageHint.StreamRead)
            GL.BindBufferBase(BufferRangeTarget.ShaderStorageBuffer, 0, buf)
            For i = 0 To texturas.Length - 1
                Gl43.BindTextureUnit(i, TextureTarget.Texture2D, texturas(i))
                GL.BindSampler(i, 0)
            Next
            p.Use()
            p.SetVector2("uTan", New Vector2(CSng(1.0 / CDbl(projection.M11)), CSng(1.0 / CDbl(projection.M22))))
            p.SetVector2("uDepthLin", New Vector2(CSng(-CDbl(projection.M43)), CSng(-CDbl(projection.M33) - 1.0)))    ' as the visibility pass (PreviewModel.DrawShadowVisibility)
            p.SetVector2("uFrameTan", frameTan)
            p.SetInt("uLimit", limit)
            GL.DispatchCompute((_w + 15) \ 16, (_h + 15) \ 16, 1)
            GL.MemoryBarrier(MemoryBarrierFlags.BufferUpdateBarrierBit)
            Gl43.GetBufferSubData(buf, IntPtr.Zero, r.Length * 4, r)
            Dim falla = GL.GetError()
            If falla <> ErrorCode.NoError Then Throw New InvalidOperationException($"GL error {falla}")
        Finally
            For i = 0 To texturas.Length - 1 : Gl43.BindTextureUnit(i, TextureTarget.Texture2D, 0) : Next
            GL.BindBufferBase(BufferRangeTarget.ShaderStorageBuffer, 0, 0)
            GL.BindBuffer(BufferTarget.ShaderStorageBuffer, 0)
            GL.DeleteBuffer(buf)
        End Try
        If r(10) = 0UI Then Return Nothing
        Dim v = Function(u As UInteger) CDbl(BitConverter.UInt32BitsToSingle(If((u And &H80000000UI) <> 0UI, u And &H7FFFFFFFUI, Not u)))
        Return New InImage With {.Mn = New Vector3d(v(r(0)), v(r(1)), v(r(2))), .Mx = New Vector3d(v(r(3)), v(r(4)), v(r(5))), .Right = v(r(6)), .Left = v(r(7)), .Up = v(r(8)), .Down = v(r(9))}
    End Function

    ''' <summary>What a measure sees, in its image: the box, and for each side the largest of (distance to that side over the frame's tangent) less the depth.</summary>
    Friend Structure InImage
        Friend Mn As Vector3d, Mx As Vector3d, Right As Double, Left As Double, Up As Double, Down As Double
    End Structure

    ''' <summary>What is seen of the effects that fade out, along the axes of a view (OrbitCamera.right, Forward, upPlane).</summary>
    Friend Structure Seen
        Friend Mn As Vector3d, Mx As Vector3d
        ''' <summary>The largest, over its points, of their place along Forward plus / less their place along right over the frame's horizontal tangent, and plus / less the one along upPlane over the vertical one.</summary>
        Friend RightMost As Double, LeftMost As Double, TopMost As Double, BottomMost As Double
        Friend Tan As Vector2d

        ''' <summary>A measure made from <paramref name="vista"/>.</summary>
        Friend Shared Function Of_(vista As OrbitCamera, i As InImage, frameTan As Vector2) As Seen
            Dim ojo As New Vector3d(vista.GetEyePosition()), derecha As New Vector3d(vista.right), t As New Vector2d(frameTan.X, frameTan.Y)
            Dim r = Vector3d.Dot(ojo, derecha), f = Vector3d.Dot(ojo, New Vector3d(vista.Forward)), u = Vector3d.Dot(ojo, New Vector3d(vista.upPlane))
            Dim igual = Vector3d.Dot(New Vector3d(vista.GetViewMatrix().Column0.Xyz), derecha) >= 0.0          ' OrbitCamera.right is the image's left
            Dim x0 = If(igual, r + i.Mn.X, r - i.Mx.X), x1 = If(igual, r + i.Mx.X, r - i.Mn.X)
            Return New Seen With {.Mn = New Vector3d(x0, f - i.Mx.Z, u + i.Mn.Y), .Mx = New Vector3d(x1, f - i.Mn.Z, u + i.Mx.Y), .Tan = t,
                                  .RightMost = f + r / t.X + If(igual, i.Right, i.Left), .LeftMost = f - r / t.X + If(igual, i.Left, i.Right), .TopMost = f + u / t.Y + i.Up, .BottomMost = f - u / t.Y + i.Down}
        End Function

        ''' <summary>How far from <paramref name="foco"/> (along the same axes) the eye has to be for the frame to hold every point.</summary>
        Friend Function Asks(foco As Vector3d) As Double
            Return Math.Max(Math.Max(RightMost - foco.X / Tan.X, LeftMost + foco.X / Tan.X), Math.Max(TopMost - foco.Z / Tan.Y, BottomMost + foco.Z / Tan.Y)) - foco.Y
        End Function
    End Structure

#If DEBUG Then
    ''' <summary>GATE ONLY (PreviewControl.GateReachDisagrees): Measure's box made on the processor.</summary>
    Friend Function GateBox(projection As Matrix4, frameTan As Vector2, limit As Integer) As InImage?
        Dim a = GateColor(_with), b = GateColor(_without), cerca = GateDepth(_nearest), lejos = GateDepth(_farthest), escena = GateDepth(_scene.Texture), hay = False
        Dim lo As New Vector3d(Double.MaxValue), hi As New Vector3d(Double.MinValue), lados = {Double.MinValue, Double.MinValue, Double.MinValue, Double.MinValue}, tanH = 1.0 / projection.M11, tanV = 1.0 / projection.M22
        For y = 0 To _h - 1
            For x = 0 To _w - 1
                Dim i = (y * _w + x) * 4
                If Math.Max(Math.Abs(CInt(a(i)) - b(i)), Math.Max(Math.Abs(CInt(a(i + 1)) - b(i + 1)), Math.Abs(CInt(a(i + 2)) - b(i + 2)))) <= limit Then Continue For
                Dim k = (_h - 1 - y) * _w + x
                If cerca(k) >= 1.0F OrElse cerca(k) > escena(k) Then Continue For
                hay = True
                For Each d In {cerca(k), Math.Min(lejos(k), escena(k))}
                    Dim z = -CDbl(projection.M43) / (-CDbl(projection.M33) - 1.0 + (1.0 - d)), p As New Vector3d(((x + 0.5) * 2.0 / _w - 1.0) * tanH * z, ((y + 0.5) * 2.0 / _h - 1.0) * tanV * z, z)
                    lo = Vector3d.ComponentMin(lo, p) : hi = Vector3d.ComponentMax(hi, p)
                    lados(0) = Math.Max(lados(0), p.X / frameTan.X - z) : lados(1) = Math.Max(lados(1), -p.X / frameTan.X - z)
                    lados(2) = Math.Max(lados(2), p.Y / frameTan.Y - z) : lados(3) = Math.Max(lados(3), -p.Y / frameTan.Y - z)
                Next
            Next
        Next
        If Not hay Then Return Nothing
        Return New InImage With {.Mn = lo, .Mx = hi, .Right = lados(0), .Left = lados(1), .Up = lados(2), .Down = lados(3)}
    End Function

    Private Function GateColor(t As Integer) As Byte()
        Dim px(_w * _h * 4 - 1) As Byte
        Gl43.GetTexImage(t, TextureTarget.Texture2D, 0, PixelFormat.Rgba, PixelType.UnsignedByte, px.Length, px)
        Return px
    End Function

    Private Function GateDepth(t As Integer) As Single()
        Dim d(_w * _h - 1) As Single
        Gl43.GetTexImage(t, TextureTarget.Texture2D, 0, PixelFormat.DepthComponent, PixelType.Float, d.Length * 4, d)
        Return d
    End Function

    ''' <summary>GATE ONLY (PreviewControl.GateReachOutside): the same comparison on the processor, out of the middle <paramref name="w"/> x <paramref name="h"/> pixels.</summary>
    Friend Function GateOutside(limit As Integer, w As Integer, h As Integer) As (Pixels As Integer, Largest As Integer, Inside As Integer)
        Dim a = GateColor(_with), b = GateColor(_without), cerca = GateDepth(_nearest), escena = GateDepth(_scene.Texture), x0 = (_w - w) \ 2, y0 = (_h - h) \ 2, r = (Pixels:=0, Largest:=0, Inside:=0)
        For y = 0 To _h - 1
            For x = 0 To _w - 1
                Dim i = (y * _w + x) * 4, c = Math.Max(Math.Abs(CInt(a(i)) - b(i)), Math.Max(Math.Abs(CInt(a(i + 1)) - b(i + 1)), Math.Abs(CInt(a(i + 2)) - b(i + 2))))
                If c <= limit Then Continue For
                Dim k = (_h - 1 - y) * _w + x
                If cerca(k) >= 1.0F OrElse cerca(k) > escena(k) Then Continue For
                If x >= x0 AndAlso x < x0 + w AndAlso y >= y0 AndAlso y < y0 + h Then
                    r.Inside += 1
                Else
                    r.Pixels += 1
                    r.Largest = Math.Max(r.Largest, c)
                End If
            Next
        Next
        Return r
    End Function
#End If

    Friend Sub Free()
        For Each t In {_with, _without, _nearest, _farthest}
            If t <> 0 Then GL.DeleteTexture(t)
        Next
        If _fbo <> 0 Then GL.DeleteFramebuffer(_fbo)
        _with = 0 : _without = 0 : _nearest = 0 : _farthest = 0 : _fbo = 0 : _w = 0 : _h = 0
        _scene.Free()
    End Sub
End Class

using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace PixelDrivers.Graphics;

/// <summary>
/// Owns one dynamic vertex buffer and draws ShapeBatches with it.
/// </summary>
public sealed class Renderer : IDisposable
{
    private readonly Shader _shader;
    private readonly int _vao;
    private readonly int _vbo;

    public Renderer(Shader shader)
    {
        _shader = shader;

        _vao = GL.GenVertexArray();
        GL.BindVertexArray(_vao);

        _vbo = GL.GenBuffer();
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vbo);

        int stride = ShapeBatch.Stride * sizeof(float);

        GL.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, stride, 0);
        GL.EnableVertexAttribArray(0);

        GL.VertexAttribPointer(1, 4, VertexAttribPointerType.Float, false, stride, 2 * sizeof(float));
        GL.EnableVertexAttribArray(1);

        GL.BindVertexArray(0);
    }

    public Shader Shader => _shader;

    public void Draw(ShapeBatch batch, Matrix4 model, Matrix4 view, Matrix4 projection)
    {
        int vertexCount = batch.VertexCount;
        if (vertexCount == 0)
        {
            return;
        }

        float[] data = batch.ToArray();

        _shader.Use();
        _shader.SetMatrix4("uModel", model);
        _shader.SetMatrix4("uView", view);
        _shader.SetMatrix4("uProjection", projection);

        GL.BindVertexArray(_vao);
        GL.BindBuffer(BufferTarget.ArrayBuffer, _vbo);
        GL.BufferData(BufferTarget.ArrayBuffer, data.Length * sizeof(float), data, BufferUsageHint.StreamDraw);
        GL.DrawArrays(PrimitiveType.Triangles, 0, vertexCount);
        GL.BindVertexArray(0);
    }

    public void Dispose()
    {
        GL.DeleteBuffer(_vbo);
        GL.DeleteVertexArray(_vao);
    }
}

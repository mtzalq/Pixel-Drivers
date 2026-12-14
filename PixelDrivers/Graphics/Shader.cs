using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace PixelDrivers.Graphics;

/// <summary>
/// Wraps one compiled vertex+fragment program, and the uniform lookups we use.
/// </summary>
public sealed class Shader : IDisposable
{
    private readonly int _handle;

    public Shader(string vertexPath, string fragmentPath)
    {
        string vertexSource = File.ReadAllText(vertexPath);
        string fragmentSource = File.ReadAllText(fragmentPath);

        int vertex = Compile(ShaderType.VertexShader, vertexSource, vertexPath);
        int fragment = Compile(ShaderType.FragmentShader, fragmentSource, fragmentPath);

        _handle = GL.CreateProgram();
        GL.AttachShader(_handle, vertex);
        GL.AttachShader(_handle, fragment);
        GL.LinkProgram(_handle);
        GL.GetProgram(_handle, GetProgramParameterName.LinkStatus, out int linked);
        if (linked == 0)
        {
            throw new Exception($"Shader link failed:\n{GL.GetProgramInfoLog(_handle)}");
        }

        GL.DetachShader(_handle, vertex);
        GL.DetachShader(_handle, fragment);
        GL.DeleteShader(vertex);
        GL.DeleteShader(fragment);
    }

    private static int Compile(ShaderType type, string source, string label)
    {
        int shader = GL.CreateShader(type);
        GL.ShaderSource(shader, source);
        GL.CompileShader(shader);
        GL.GetShader(shader, ShaderParameter.CompileStatus, out int ok);
        if (ok == 0)
        {
            throw new Exception($"Shader compile failed ({label}):\n{GL.GetShaderInfoLog(shader)}");
        }
        return shader;
    }

    public void Use() => GL.UseProgram(_handle);

    public void SetMatrix4(string name, Matrix4 value)
    {
        int location = GL.GetUniformLocation(_handle, name);
        if (location >= 0)
        {
            GL.UniformMatrix4(location, false, ref value);
        }
    }

    public void SetFloat(string name, float value)
    {
        int location = GL.GetUniformLocation(_handle, name);
        if (location >= 0)
        {
            GL.Uniform1(location, value);
        }
    }

    public void SetVector4(string name, Vector4 value)
    {
        int location = GL.GetUniformLocation(_handle, name);
        if (location >= 0)
        {
            GL.Uniform4(location, value);
        }
    }

    public void Dispose() => GL.DeleteProgram(_handle);
}

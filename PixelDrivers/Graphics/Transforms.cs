using OpenTK.Mathematics;

namespace PixelDrivers.Graphics;

/// <summary>
/// Named geometric transformations used as model matrices. OpenTK uses
/// row vectors (v' = v * M), so composition reads left-to-right in
/// application order: Scale * Shear * Rotate * Translate. The vertex
/// shader receives the composed matrix and applies it to every vertex.
/// </summary>
public static class Transforms
{
    public static Matrix4 Translate(float x, float y)
        => Matrix4.CreateTranslation(x, y, 0f);

    public static Matrix4 Rotate(float angleRadians)
        => Matrix4.CreateRotationZ(angleRadians);

    public static Matrix4 Scale(float x, float y)
        => Matrix4.CreateScale(x, y, 1f);

    /// <summary>x' = x + k*y, y' = y. Used for sun-cast shadows.</summary>
    public static Matrix4 ShearX(float k)
    {
        Matrix4 m = Matrix4.Identity;
        m.M21 = k; // row-vector convention: y contributes to x through M21
        return m;
    }

    /// <summary>y' = y + k*x, x' = x.</summary>
    public static Matrix4 ShearY(float k)
    {
        Matrix4 m = Matrix4.Identity;
        m.M12 = k;
        return m;
    }

    /// <summary>Reflection across the Y axis: x' = -x, determinant -1.</summary>
    public static Matrix4 ReflectAcrossYAxis() => Scale(-1f, 1f);

    /// <summary>Reflection across the X axis: y' = -y, determinant -1.</summary>
    public static Matrix4 ReflectAcrossXAxis() => Scale(1f, -1f);

    /// <summary>CPU mirror of the shader transform, for headless tests.</summary>
    public static Vector2 Apply(Matrix4 m, Vector2 p) => new(
        p.X * m.M11 + p.Y * m.M21 + m.M41,
        p.X * m.M12 + p.Y * m.M22 + m.M42);

    public static float Determinant2x2(Matrix4 m) => m.M11 * m.M22 - m.M12 * m.M21;
}

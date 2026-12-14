using OpenTK.Mathematics;

namespace PixelDrivers.Graphics;

/// <summary>
/// Collects triangles in world space. Every vertex carries its own colour,
/// so a whole layer of the city can be drawn in one call.
///
/// This is the "DrawLine / DrawCircle / DrawEllipse" layer from the course:
/// the helpers below are written by hand, not taken from a library.
/// </summary>
public sealed class ShapeBatch
{
    private readonly List<float> _data = new();

    /// <summary>Floats per vertex: x, y, r, g, b, a.</summary>
    public const int Stride = 6;

    public int VertexCount => _data.Count / Stride;

    public void Clear() => _data.Clear();

    public float[] ToArray() => _data.ToArray();

    public void AddVertex(float x, float y, Color4 c)
    {
        _data.Add(x);
        _data.Add(y);
        _data.Add(c.R);
        _data.Add(c.G);
        _data.Add(c.B);
        _data.Add(c.A);
    }

    public void AddTriangle(Vector2 a, Vector2 b, Vector2 c, Color4 color)
    {
        AddVertex(a.X, a.Y, color);
        AddVertex(b.X, b.Y, color);
        AddVertex(c.X, c.Y, color);
    }

    /// <summary>Axis-aligned rectangle from two corners.</summary>
    public void AddRect(float x0, float y0, float x1, float y1, Color4 color)
    {
        AddTriangle(new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), color);
        AddTriangle(new Vector2(x0, y0), new Vector2(x1, y1), new Vector2(x0, y1), color);
    }

    public void AddRect(Vector2 min, Vector2 max, Color4 color)
        => AddRect(min.X, min.Y, max.X, max.Y, color);

    /// <summary>DrawLine: a segment turned into a thin quad.</summary>
    public void AddLine(Vector2 a, Vector2 b, float width, Color4 color)
    {
        Vector2 dir = b - a;
        if (dir.LengthSquared < 0.0001f)
        {
            return;
        }
        dir.Normalize();
        Vector2 normal = new Vector2(-dir.Y, dir.X) * (width * 0.5f);

        AddTriangle(a - normal, a + normal, b + normal, color);
        AddTriangle(a - normal, b + normal, b - normal, color);
    }

    /// <summary>DrawCircle: a fan of triangles around the centre.</summary>
    public void AddCircle(Vector2 centre, float radius, int segments, Color4 color)
        => AddEllipse(centre, radius, radius, segments, color);

    /// <summary>DrawEllipse: same fan, two different radii.</summary>
    public void AddEllipse(Vector2 centre, float radiusX, float radiusY, int segments, Color4 color)
    {
        if (segments < 3)
        {
            segments = 3;
        }

        float step = MathF.PI * 2f / segments;
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * step;
            float a1 = (i + 1) * step;
            AddTriangle(
                centre,
                new Vector2(centre.X + MathF.Cos(a0) * radiusX, centre.Y + MathF.Sin(a0) * radiusY),
                new Vector2(centre.X + MathF.Cos(a1) * radiusX, centre.Y + MathF.Sin(a1) * radiusY),
                color);
        }
    }

    /// <summary>A rectangle with rounded corners, built from a cross of rects and four circles.</summary>
    public void AddRoundedRect(float x0, float y0, float x1, float y1, float radius, Color4 color)
    {
        radius = MathF.Min(radius, MathF.Min(x1 - x0, y1 - y0) * 0.5f);
        AddRect(x0 + radius, y0, x1 - radius, y1, color);
        AddRect(x0, y0 + radius, x0 + radius, y1 - radius, color);
        AddRect(x1 - radius, y0 + radius, x1, y1 - radius, color);
        AddCircle(new Vector2(x0 + radius, y0 + radius), radius, 10, color);
        AddCircle(new Vector2(x1 - radius, y0 + radius), radius, 10, color);
        AddCircle(new Vector2(x0 + radius, y1 - radius), radius, 10, color);
        AddCircle(new Vector2(x1 - radius, y1 - radius), radius, 10, color);
    }
}

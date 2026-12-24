using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace PixelDrivers.Graphics;

/// <summary>
/// One vertex batch for exactly one OpenGL primitive type. Every vertex
/// carries its own colour. Layer 08 uses all five primitive types in the
/// real scene: Triangles (city/cars), TriangleFan (signal lamps and car
/// shadows), Lines (curb arcs and sidewalk joints), LineLoop (signal
/// backplate outlines), and Points (dotted guidance through intersections).
///
/// Lecture drawing functions are adapters over RasterAlgorithms:
/// DrawLineBresenham, DrawLineDdaPoints, DrawCircleMidpoint, and
/// DrawEllipseMidpointFan. Thick strokes are stamped as small quads because
/// core-profile GL line width is effectively one device pixel, while the
/// scene needs world-space thickness inside one batch.
/// </summary>
public sealed class ShapeBatch
{
    private readonly List<float> _data = new();
    private bool _singleShapeAdded;

    public ShapeBatch(PrimitiveType primitive = PrimitiveType.Triangles)
    {
        Primitive = primitive;
    }

    public PrimitiveType Primitive { get; }
    public const int Stride = 6;
    public int VertexCount => _data.Count / Stride;

    public void Clear()
    {
        _data.Clear();
        _singleShapeAdded = false;
    }

    public float[] ToArray() => _data.ToArray();

    public void AddVertex(float x, float y, Color4 c)
    {
        _data.Add(x); _data.Add(y);
        _data.Add(c.R); _data.Add(c.G); _data.Add(c.B); _data.Add(c.A);
    }

    private void Require(PrimitiveType primitive, string operation)
    {
        if (Primitive != primitive)
            throw new InvalidOperationException(
                $"{operation} requires a {primitive} batch, not {Primitive}.");
    }

    private void RequireSingleShape(string operation)
    {
        if (_singleShapeAdded)
            throw new InvalidOperationException(
                $"{operation}: a TriangleFan/LineLoop batch holds exactly one shape.");
        _singleShapeAdded = true;
    }

    public void AddTriangle(Vector2 a, Vector2 b, Vector2 c, Color4 color)
    {
        Require(PrimitiveType.Triangles, nameof(AddTriangle));
        AddVertex(a.X, a.Y, color);
        AddVertex(b.X, b.Y, color);
        AddVertex(c.X, c.Y, color);
    }

    public void AddRect(float x0, float y0, float x1, float y1, Color4 color)
    {
        AddTriangle(new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), color);
        AddTriangle(new Vector2(x0, y0), new Vector2(x1, y1), new Vector2(x0, y1), color);
    }

    public void AddRect(Vector2 min, Vector2 max, Color4 color)
        => AddRect(min.X, min.Y, max.X, max.Y, color);

    /// <summary>One true GL line segment (Lines batch, one device pixel).</summary>
    public void AddSegment(Vector2 a, Vector2 b, Color4 color)
    {
        Require(PrimitiveType.Lines, nameof(AddSegment));
        AddVertex(a.X, a.Y, color);
        AddVertex(b.X, b.Y, color);
    }

    /// <summary>One GL point; size/roundness are set by Renderer/shaders.</summary>
    public void AddPoint(Vector2 point, Color4 color)
    {
        Require(PrimitiveType.Points, nameof(AddPoint));
        AddVertex(point.X, point.Y, color);
    }

    /// <summary>Closed outline as one LineLoop; do not repeat first point.</summary>
    public void AddLoop(IReadOnlyList<Vector2> points, Color4 color)
    {
        Require(PrimitiveType.LineLoop, nameof(AddLoop));
        RequireSingleShape(nameof(AddLoop));
        foreach (Vector2 point in points) AddVertex(point.X, point.Y, color);
    }

    private static int ToPixel(float value, float pixelsPerUnit)
        => (int)Math.Round(value * pixelsPerUnit, MidpointRounding.AwayFromZero);

    /// <summary>Lecture DrawLine (Bresenham), stamped with run merging.</summary>
    public void DrawLineBresenham(
        Vector2 a, Vector2 b, float thicknessPixels, Color4 color,
        float pixelsPerUnit = 1f)
    {
        Require(PrimitiveType.Triangles, nameof(DrawLineBresenham));
        if (thicknessPixels <= 0f) return;
        var points = RasterAlgorithms.BresenhamLine(
            ToPixel(a.X, pixelsPerUnit), ToPixel(a.Y, pixelsPerUnit),
            ToPixel(b.X, pixelsPerUnit), ToPixel(b.Y, pixelsPerUnit));
        StampRuns(points, thicknessPixels, color, pixelsPerUnit);
    }

    /// <summary>Lecture DrawLine (DDA) sampled into GL Points.</summary>
    public void DrawLineDdaPoints(
        Vector2 a, Vector2 b, int sampleEveryPixels, Color4 color)
    {
        Require(PrimitiveType.Points, nameof(DrawLineDdaPoints));
        var points = RasterAlgorithms.DdaLine(
            ToPixel(a.X, 1f), ToPixel(a.Y, 1f),
            ToPixel(b.X, 1f), ToPixel(b.Y, 1f));
        int step = Math.Max(1, sampleEveryPixels);
        int start = (points.Count - 1) % step / 2;
        for (int i = start; i < points.Count; i += step)
            AddPoint(new Vector2(points[i].X, points[i].Y), color);
    }

    private void StampRuns(
        List<(int X, int Y)> points, float thicknessPixels,
        Color4 color, float pixelsPerUnit)
    {
        float half = thicknessPixels * 0.5f / pixelsPerUnit;
        int i = 0;
        while (i < points.Count)
        {
            int j = i;
            bool sameRow = i + 1 < points.Count && points[i + 1].Y == points[i].Y;
            bool sameColumn = i + 1 < points.Count && points[i + 1].X == points[i].X;
            if (sameRow)
                while (j + 1 < points.Count && points[j + 1].Y == points[i].Y) j++;
            else if (sameColumn)
                while (j + 1 < points.Count && points[j + 1].X == points[i].X) j++;

            float x0 = Math.Min(points[i].X, points[j].X) / pixelsPerUnit;
            float x1 = Math.Max(points[i].X, points[j].X) / pixelsPerUnit;
            float y0 = Math.Min(points[i].Y, points[j].Y) / pixelsPerUnit;
            float y1 = Math.Max(points[i].Y, points[j].Y) / pixelsPerUnit;
            if (sameRow || (!sameColumn && points.Count == 1))
                AddRect(x0, y0 - half, x1, y1 + half, color);
            else if (sameColumn)
                AddRect(x0 - half, y0, x1 + half, y1, color);
            else
                AddRect(x0 - half, y0 - half, x1 + half, y1 + half, color);
            i = j + 1;
        }
    }

    /// <summary>Lecture DrawCircle (midpoint), scanline filled.</summary>
    public void DrawCircleMidpoint(
        Vector2 centre, float radius, Color4 fill,
        Color4? outline = null, float outlineThicknessPixels = 1f,
        float pixelsPerUnit = 1f)
    {
        Require(PrimitiveType.Triangles, nameof(DrawCircleMidpoint));
        int cx = ToPixel(centre.X, pixelsPerUnit);
        int cy = ToPixel(centre.Y, pixelsPerUnit);
        int r = Math.Max(0, ToPixel(radius, pixelsPerUnit));
        var outlinePoints = RasterAlgorithms.MidpointCircle(cx, cy, r);
        foreach (var span in RasterAlgorithms.FilledSpans(outlinePoints))
        {
            AddRect(
                (span.X0 - 0.5f) / pixelsPerUnit, (span.Y - 0.5f) / pixelsPerUnit,
                (span.X1 + 0.5f) / pixelsPerUnit, (span.Y + 0.5f) / pixelsPerUnit,
                fill);
        }
        if (outline.HasValue)
            StampRuns(outlinePoints, outlineThicknessPixels, outline.Value, pixelsPerUnit);
    }

    /// <summary>Midpoint-circle outline as TriangleFan (signal lamps).</summary>
    public void DrawCircleMidpointFan(Vector2 centre, float radius, Color4 color)
    {
        Require(PrimitiveType.TriangleFan, nameof(DrawCircleMidpointFan));
        RequireSingleShape(nameof(DrawCircleMidpointFan));
        int cx = ToPixel(centre.X, 1f), cy = ToPixel(centre.Y, 1f);
        int r = Math.Max(0, ToPixel(radius, 1f));
        var points = RasterAlgorithms.MidpointCircle(cx, cy, r)
            .OrderBy(p => Math.Atan2(p.Y - cy, p.X - cx)).ToList();
        AddVertex(centre.X, centre.Y, color);
        foreach (var p in points) AddVertex(p.X, p.Y, color);
        if (points.Count > 0) AddVertex(points[0].X, points[0].Y, color);
    }

    /// <summary>Lecture DrawEllipse (midpoint) as TriangleFan (car shadows).</summary>
    public void DrawEllipseMidpointFan(
        Vector2 centre, float radiusX, float radiusY, Color4 color,
        float pixelsPerUnit = 1f)
    {
        Require(PrimitiveType.TriangleFan, nameof(DrawEllipseMidpointFan));
        RequireSingleShape(nameof(DrawEllipseMidpointFan));
        int cx = ToPixel(centre.X, pixelsPerUnit);
        int cy = ToPixel(centre.Y, pixelsPerUnit);
        int rx = Math.Max(0, ToPixel(radiusX, pixelsPerUnit));
        int ry = Math.Max(0, ToPixel(radiusY, pixelsPerUnit));
        var points = RasterAlgorithms.MidpointEllipse(cx, cy, rx, ry)
            .OrderBy(p => Math.Atan2((p.Y - cy) / (double)Math.Max(1, ry),
                                      (p.X - cx) / (double)Math.Max(1, rx)))
            .ToList();
        AddVertex(centre.X, centre.Y, color);
        foreach (var p in points)
            AddVertex(p.X / pixelsPerUnit, p.Y / pixelsPerUnit, color);
        if (points.Count > 0)
            AddVertex(points[0].X / pixelsPerUnit, points[0].Y / pixelsPerUnit, color);
    }

    /// <summary>Rounded rectangle; corners are midpoint circles.</summary>
    public void AddRoundedRect(
        float x0, float y0, float x1, float y1, float radius, Color4 color,
        float pixelsPerUnit = 1f)
    {
        radius = MathF.Min(radius, MathF.Min(x1 - x0, y1 - y0) * 0.5f);
        AddRect(x0 + radius, y0, x1 - radius, y1, color);
        AddRect(x0, y0 + radius, x0 + radius, y1 - radius, color);
        AddRect(x1 - radius, y0 + radius, x1, y1 - radius, color);
        DrawCircleMidpoint(new Vector2(x0 + radius, y0 + radius), radius, color,
            pixelsPerUnit: pixelsPerUnit);
        DrawCircleMidpoint(new Vector2(x1 - radius, y0 + radius), radius, color,
            pixelsPerUnit: pixelsPerUnit);
        DrawCircleMidpoint(new Vector2(x0 + radius, y1 - radius), radius, color,
            pixelsPerUnit: pixelsPerUnit);
        DrawCircleMidpoint(new Vector2(x1 - radius, y1 - radius), radius, color,
            pixelsPerUnit: pixelsPerUnit);
    }
}

namespace PixelDrivers.Graphics;

/// <summary>
/// Hand-written lecture raster algorithms on an integer design-pixel grid.
/// These functions only generate points; ShapeBatch decides whether those
/// points become stamped triangles, GL Lines, GL Points, or a TriangleFan.
/// Keeping generation pure makes every algorithm testable without OpenGL.
/// </summary>
public static class RasterAlgorithms
{
    /// <summary>Bresenham line, all octants, integer decision parameter.</summary>
    public static List<(int X, int Y)> BresenhamLine(int x0, int y0, int x1, int y1)
    {
        var points = new List<(int X, int Y)>();
        int dx = Math.Abs(x1 - x0);
        int sx = x0 < x1 ? 1 : -1;
        int dy = -Math.Abs(y1 - y0);
        int sy = y0 < y1 ? 1 : -1;
        int error = dx + dy;
        int x = x0, y = y0;

        while (true)
        {
            points.Add((x, y));
            if (x == x1 && y == y1) break;
            int e2 = 2 * error;
            if (e2 >= dy) { error += dy; x += sx; }
            if (e2 <= dx) { error += dx; y += sy; }
        }
        return points;
    }

    /// <summary>DDA line: parametric float increments, rounded each step.</summary>
    public static List<(int X, int Y)> DdaLine(int x0, int y0, int x1, int y1)
    {
        int steps = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));
        if (steps == 0) return new List<(int X, int Y)> { (x0, y0) };

        float xIncrement = (x1 - x0) / (float)steps;
        float yIncrement = (y1 - y0) / (float)steps;
        var points = new List<(int X, int Y)>(steps + 1);
        for (int i = 0; i <= steps; i++)
        {
            int x = (int)Math.Round(x0 + i * xIncrement, MidpointRounding.AwayFromZero);
            int y = (int)Math.Round(y0 + i * yIncrement, MidpointRounding.AwayFromZero);
            points.Add((x, y));
        }
        points[0] = (x0, y0);
        points[^1] = (x1, y1);
        return points;
    }

    /// <summary>Midpoint circle: one octant plus eight-way symmetry.</summary>
    public static List<(int X, int Y)> MidpointCircle(int centreX, int centreY, int radius)
    {
        if (radius < 0) throw new ArgumentOutOfRangeException(nameof(radius));
        var points = new HashSet<(int X, int Y)>();
        int x = 0, y = radius, decision = 1 - radius;
        PlotCircle(points, centreX, centreY, x, y);
        while (x < y)
        {
            x++;
            if (decision < 0) decision += 2 * x + 1;
            else { y--; decision += 2 * (x - y) + 1; }
            PlotCircle(points, centreX, centreY, x, y);
        }
        return points.ToList();
    }

    private static void PlotCircle(HashSet<(int X, int Y)> points, int cx, int cy, int x, int y)
    {
        points.Add((cx + x, cy + y)); points.Add((cx - x, cy + y));
        points.Add((cx + x, cy - y)); points.Add((cx - x, cy - y));
        points.Add((cx + y, cy + x)); points.Add((cx - y, cy + x));
        points.Add((cx + y, cy - x)); points.Add((cx - y, cy - x));
    }

    /// <summary>
    /// Midpoint ellipse: one quadrant plus four-way symmetry. The two
    /// regions split where the slope magnitude passes 1. Decision values
    /// are scaled by four and kept in long, so the algorithm stays integer.
    /// </summary>
    public static List<(int X, int Y)> MidpointEllipse(
        int centreX, int centreY, int radiusX, int radiusY)
    {
        if (radiusX < 0) throw new ArgumentOutOfRangeException(nameof(radiusX));
        if (radiusY < 0) throw new ArgumentOutOfRangeException(nameof(radiusY));
        if (radiusX == 0 || radiusY == 0)
        {
            return BresenhamLine(
                centreX - radiusX, centreY - radiusY,
                centreX + radiusX, centreY + radiusY);
        }

        var points = new HashSet<(int X, int Y)>();
        long rx2 = (long)radiusX * radiusX;
        long ry2 = (long)radiusY * radiusY;
        int x = 0, y = radiusY;
        long dx = 2 * ry2 * x;
        long dy = 2 * rx2 * y;

        long decision1 = 4 * ry2 - 4 * rx2 * radiusY + rx2;
        while (dx < dy)
        {
            PlotEllipse(points, centreX, centreY, x, y);
            if (decision1 < 0)
            {
                x++; dx += 2 * ry2;
                decision1 += 4 * (dx + ry2);
            }
            else
            {
                x++; y--; dx += 2 * ry2; dy -= 2 * rx2;
                decision1 += 4 * (dx - dy + ry2);
            }
        }

        long decision2 = ry2 * (2L * x + 1) * (2L * x + 1)
            + 4 * rx2 * (y - 1L) * (y - 1L) - 4 * rx2 * ry2;
        while (y >= 0)
        {
            PlotEllipse(points, centreX, centreY, x, y);
            if (decision2 > 0)
            {
                y--; dy -= 2 * rx2;
                decision2 += 4 * (rx2 - dy);
            }
            else
            {
                y--; x++; dx += 2 * ry2; dy -= 2 * rx2;
                decision2 += 4 * (dx - dy + rx2);
            }
        }
        return points.ToList();
    }

    private static void PlotEllipse(HashSet<(int X, int Y)> points, int cx, int cy, int x, int y)
    {
        points.Add((cx + x, cy + y)); points.Add((cx - x, cy + y));
        points.Add((cx + x, cy - y)); points.Add((cx - x, cy - y));
    }

    /// <summary>Scanline spans between outline extremes on each row.</summary>
    public static List<(int Y, int X0, int X1)> FilledSpans(
        IReadOnlyCollection<(int X, int Y)> outline)
    {
        return outline.GroupBy(p => p.Y)
            .Select(g => (Y: g.Key, X0: g.Min(p => p.X), X1: g.Max(p => p.X)))
            .OrderBy(span => span.Y)
            .ToList();
    }
}

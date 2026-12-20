using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>
/// Builds the static city from configurable road lists.
/// Every horizontal/vertical road pair creates one intersection.
/// </summary>
public sealed class City
{
    public const float Width = 1600f;
    public const float Height = 1000f;
    public const float RoadWidth = 140f;
    public const float SidewalkWidth = 26f;

    private readonly List<(float X0, float X1)> _verticalRoads;
    private readonly List<(float Y0, float Y1)> _horizontalRoads;

    public IReadOnlyList<(float X0, float X1)> VerticalRoads => _verticalRoads;
    public IReadOnlyList<(float Y0, float Y1)> HorizontalRoads => _horizontalRoads;
    public List<Intersection> Intersections { get; } = new();
    public ShapeBatch Static { get; } = new();

    /// <summary>Default city: one vertical road, one horizontal road, one intersection.</summary>
    public City()
        : this(
            new[] { (730f, 870f) },
            new[] { (430f, 570f) })
    {
    }

    /// <summary>
    /// Supply road segments to configure the map. Each vertical/horizontal
    /// pair produces its own intersection and independent traffic signal.
    /// </summary>
    public City(
        IEnumerable<(float X0, float X1)> verticalRoads,
        IEnumerable<(float Y0, float Y1)> horizontalRoads)
    {
        _verticalRoads = verticalRoads.OrderBy(road => road.X0).ToList();
        _horizontalRoads = horizontalRoads.OrderBy(road => road.Y0).ToList();

        int number = 1;
        foreach (var vertical in _verticalRoads)
        foreach (var horizontal in _horizontalRoads)
        {
            // Independent clocks; later intersections are staggered so
            // adding roads does not make every signal change together.
            Intersections.Add(new Intersection(
                vertical, horizontal,
                $"intersection-{number}",
                initialSignalPhaseSeconds: (number - 1) * 5f));
            number++;
        }

        Build();
    }

    private void Build()
    {
        Static.AddRect(0, 0, Width, Height, Palette.Ground);

        List<(float Start, float End)> xBlocks = BuildBlocks(Width,
            _verticalRoads.Select(road => (road.X0, road.X1)));
        List<(float Start, float End)> yBlocks = BuildBlocks(Height,
            _horizontalRoads.Select(road => (road.Y0, road.Y1)));

        foreach (var (x0, x1) in xBlocks)
        foreach (var (y0, y1) in yBlocks)
        {
            if (x1 - x0 < 40f || y1 - y0 < 40f) continue;
            Static.AddRect(x0, y0, x1, y1, Palette.Block);
            AddBuildings(x0, y0, x1, y1);
        }

        // Sidewalks
        foreach (var (y0, y1) in _horizontalRoads)
        {
            Static.AddRect(0, y0 - SidewalkWidth, Width, y0, Palette.Sidewalk);
            Static.AddRect(0, y1, Width, y1 + SidewalkWidth, Palette.Sidewalk);
        }
        foreach (var (x0, x1) in _verticalRoads)
        {
            Static.AddRect(x0 - SidewalkWidth, 0, x0, Height, Palette.Sidewalk);
            Static.AddRect(x1, 0, x1 + SidewalkWidth, Height, Palette.Sidewalk);
        }

        // Roads and curbs
        foreach (var (y0, y1) in _horizontalRoads)
        {
            Static.AddRect(0, y0, Width, y1, Palette.Road);
            Static.AddRect(0, y0 - 3f, Width, y0, Palette.Curb);
            Static.AddRect(0, y1, Width, y1 + 3f, Palette.Curb);
        }
        foreach (var (x0, x1) in _verticalRoads)
        {
            Static.AddRect(x0, 0, x1, Height, Palette.Road);
            Static.AddRect(x0 - 3f, 0, x0, Height, Palette.Curb);
            Static.AddRect(x1, 0, x1 + 3f, Height, Palette.Curb);
        }

        // Lane markings
        foreach (var (y0, y1) in _horizontalRoads)
        {
            float centre = (y0 + y1) * 0.5f;
            for (float x = 0; x < Width; x += 78f)
            {
                if (InsideAnyVerticalRoad(x, x + 46f)) continue;
                Static.AddRect(x, centre - 3f, x + 46f, centre + 3f, Palette.Line);
            }
            Static.AddRect(0, y0 + 8f, Width, y0 + 13f, Palette.Line);
            Static.AddRect(0, y1 - 13f, Width, y1 - 8f, Palette.Line);
        }

        foreach (var (x0, x1) in _verticalRoads)
        {
            float centre = (x0 + x1) * 0.5f;
            for (float y = 0; y < Height; y += 78f)
            {
                if (InsideAnyHorizontalRoad(y, y + 46f)) continue;
                Static.AddRect(centre - 3f, y, centre + 3f, y + 46f, Palette.Line);
            }
            Static.AddRect(x0 + 8f, 0, x0 + 13f, Height, Palette.Line);
            Static.AddRect(x1 - 13f, 0, x1 - 8f, Height, Palette.Line);
        }

        foreach (Intersection intersection in Intersections)
        {
            AddStopLines(intersection);
            AddCrossings(
                intersection.VerticalRoad.X0,
                intersection.VerticalRoad.X1,
                intersection.HorizontalRoad.Y0,
                intersection.HorizontalRoad.Y1);
        }
    }

    private static List<(float Start, float End)> BuildBlocks(
        float mapLength,
        IEnumerable<(float Start, float End)> roadSegments)
    {
        var blocks = new List<(float Start, float End)>();
        float cursor = 0f;

        foreach (var (start, end) in roadSegments)
        {
            float blockEnd = Math.Clamp(start - SidewalkWidth, 0f, mapLength);
            if (blockEnd > cursor)
                blocks.Add((cursor, blockEnd));

            cursor = Math.Clamp(end + SidewalkWidth, 0f, mapLength);
        }

        if (cursor < mapLength)
            blocks.Add((cursor, mapLength));

        return blocks;
    }

    private void AddBuildings(float x0, float y0, float x1, float y1)
    {
        var random = new Random((int)(x0 * 31 + y0 * 17 + 7));

        for (float by = y0 + 28f; by + 76f < y1 - 20f; by += 118f)
        {
            for (float bx = x0 + 28f; bx + 86f < x1 - 20f; bx += 138f)
            {
                float w = MathF.Min(random.Next(92, 126), x1 - 24f - bx);
                float h = MathF.Min(random.Next(78, 102), y1 - 24f - by);
                if (w < 54f || h < 48f) continue;

                Color4 colour = Palette.Buildings[random.Next(Palette.Buildings.Length)];
                Static.AddRect(bx, by, bx + w, by + h, colour);
                Static.AddLine(new Vector2(bx, by), new Vector2(bx + w, by), 3f, Palette.Curb);
                Static.AddLine(new Vector2(bx + w, by), new Vector2(bx + w, by + h), 3f, Palette.Curb);
                Static.AddLine(new Vector2(bx + w, by + h), new Vector2(bx, by + h), 3f, Palette.Curb);
                Static.AddLine(new Vector2(bx, by + h), new Vector2(bx, by), 3f, Palette.Curb);
                Static.AddRect(bx + w * 0.22f, by + h * 0.26f,
                    bx + w * 0.44f, by + h * 0.50f, Palette.Curb);
            }
        }
    }

    private void AddStopLines(Intersection intersection)
    {
        float xa = intersection.VerticalRoad.X0;
        float xb = intersection.VerticalRoad.X1;
        float ya = intersection.HorizontalRoad.Y0;
        float yb = intersection.HorizontalRoad.Y1;
        float cx = intersection.CenterX;
        float cy = intersection.CenterY;

        Static.AddRect(xa - 82f, cy + 4f, xa - 74f, yb - 4f, Palette.Line); // eastbound
        Static.AddRect(xb + 74f, ya + 4f, xb + 82f, cy - 4f, Palette.Line); // westbound
        Static.AddRect(xa + 4f, ya - 82f, cx - 4f, ya - 74f, Palette.Line); // southbound
        Static.AddRect(cx + 4f, yb + 74f, xb - 4f, yb + 82f, Palette.Line); // northbound
    }

    private void AddCrossings(float xa, float xb, float ya, float yb)
    {
        float cx = (xa + xb) * 0.5f;
        float cy = (ya + yb) * 0.5f;

        for (int i = -2; i <= 2; i++)
        {
            float ox = cx + i * 26f;
            float oy = cy + i * 26f;

            Static.AddRect(ox - 6.5f, ya - 68f, ox + 6.5f, ya - 22f, Palette.Line);
            Static.AddRect(ox - 6.5f, yb + 22f, ox + 6.5f, yb + 68f, Palette.Line);
            Static.AddRect(xa - 68f, oy - 6.5f, xa - 22f, oy + 6.5f, Palette.Line);
            Static.AddRect(xb + 22f, oy - 6.5f, xb + 68f, oy + 6.5f, Palette.Line);
        }
    }

    private bool InsideAnyVerticalRoad(float a, float b)
    {
        foreach (var (x0, x1) in _verticalRoads)
            if (a < x1 - 13f && b > x0 + 13f) return true;
        return false;
    }

    private bool InsideAnyHorizontalRoad(float a, float b)
    {
        foreach (var (y0, y1) in _horizontalRoads)
            if (a < y1 - 13f && b > y0 + 13f) return true;
        return false;
    }
}

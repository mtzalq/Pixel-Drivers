using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>
/// The static map: roads, sidewalks, lane markings, crossings and buildings.
/// Built once at startup into a single batch.
/// </summary>
public sealed class City
{
    public const float Width = 1600f;
    public const float Height = 1000f;

    public const float RoadWidth = 140f;
    public const float SidewalkWidth = 26f;

    /// <summary>Vertical roads as (x0, x1).</summary>
    public static readonly (float X0, float X1)[] VerticalRoads =
    {
        (420f, 560f),
        (1040f, 1180f)
    };

    /// <summary>Horizontal roads as (y0, y1).</summary>
    public static readonly (float Y0, float Y1)[] HorizontalRoads =
    {
        (280f, 420f),
        (660f, 800f)
    };

    public readonly ShapeBatch Static = new();

    public City()
    {
        Build();
    }

    private void Build()
    {
        // Ground
        Static.AddRect(0, 0, Width, Height, Palette.Ground);

        // City blocks (the space between the roads)
        float[] xEdges = { 0f, 394f, 586f, 1014f, 1206f, Width };
        float[] yEdges = { 0f, 254f, 446f, 634f, 826f, Height };

        for (int xi = 0; xi < 5; xi++)
        {
            for (int yi = 0; yi < 5; yi++)
            {
                if (xi % 2 == 1 || yi % 2 == 1) continue; // road strips
                float x0 = xEdges[xi], x1 = xEdges[xi + 1];
                float y0 = yEdges[yi], y1 = yEdges[yi + 1];
                if (x1 - x0 < 40 || y1 - y0 < 40) continue;
                Static.AddRect(x0, y0, x1, y1, Palette.Block);
                AddBuildings(x0, y0, x1, y1);
            }
        }

        // Sidewalks
        foreach (var (y0, y1) in HorizontalRoads)
        {
            Static.AddRect(0, y0 - SidewalkWidth, Width, y0, Palette.Sidewalk);
            Static.AddRect(0, y1, Width, y1 + SidewalkWidth, Palette.Sidewalk);
        }
        foreach (var (x0, x1) in VerticalRoads)
        {
            Static.AddRect(x0 - SidewalkWidth, 0, x0, Height, Palette.Sidewalk);
            Static.AddRect(x1, 0, x1 + SidewalkWidth, Height, Palette.Sidewalk);
        }

        // Roads
        foreach (var (y0, y1) in HorizontalRoads)
        {
            Static.AddRect(0, y0, Width, y1, Palette.Road);
        }
        foreach (var (x0, x1) in VerticalRoads)
        {
            Static.AddRect(x0, 0, x1, Height, Palette.Road);
        }

        // Curb lines
        foreach (var (y0, y1) in HorizontalRoads)
        {
            Static.AddRect(0, y0 - 3, Width, y0, Palette.Curb);
            Static.AddRect(0, y1, Width, y1 + 3, Palette.Curb);
        }
        foreach (var (x0, x1) in VerticalRoads)
        {
            Static.AddRect(x0 - 3, 0, x0, Height, Palette.Curb);
            Static.AddRect(x1, 0, x1 + 3, Height, Palette.Curb);
        }

        // Lane dashes, skipping the intersections
        foreach (var (y0, y1) in HorizontalRoads)
        {
            float centre = (y0 + y1) * 0.5f;
            for (float x = 0; x < Width; x += 78f)
            {
                if (InsideAnyVerticalRoad(x, x + 46f)) continue;
                Static.AddRect(x, centre - 3, x + 46, centre + 3, Palette.Line);
            }
        }
        foreach (var (x0, x1) in VerticalRoads)
        {
            float centre = (x0 + x1) * 0.5f;
            for (float y = 0; y < Height; y += 78f)
            {
                if (InsideAnyHorizontalRoad(y, y + 46f)) continue;
                Static.AddRect(centre - 3, y, centre + 3, y + 46, Palette.Line);
            }
        }

        // Edge lines
        foreach (var (y0, y1) in HorizontalRoads)
        {
            Static.AddRect(0, y0 + 8, Width, y0 + 13, Palette.Line);
            Static.AddRect(0, y1 - 13, Width, y1 - 8, Palette.Line);
        }
        foreach (var (x0, x1) in VerticalRoads)
        {
            Static.AddRect(x0 + 8, 0, x0 + 13, Height, Palette.Line);
            Static.AddRect(x1 - 13, 0, x1 - 8, Height, Palette.Line);
        }

        // Crossings on all four arms of every intersection
        foreach (var (xa, xb) in VerticalRoads)
        {
            foreach (var (ya, yb) in HorizontalRoads)
            {
                AddCrossings(xa, xb, ya, yb);
            }
        }
    }

    private void AddBuildings(float x0, float y0, float x1, float y1)
    {
        var random = new Random((int)(x0 * 31 + y0 * 17 + 7));
        float x = x0 + 24f;

        float maxHeight = y1 - 12f - (y0 + 26f);
        if (maxHeight < 60f) return;

        while (true)
        {
            float w = random.Next(96, 151);
            float h = MathF.Min(random.Next(92, 153), maxHeight);
            if (x + w > x1 - 24f) break;

            float by = y0 + 26f + random.Next(0, 9);
            Color4 colour = Palette.Buildings[random.Next(Palette.Buildings.Length)];

            Static.AddRect(x, by, x + w, by + h, colour);
            Static.AddLine(new Vector2(x, by), new Vector2(x + w, by), 3f, Palette.Curb);
            Static.AddLine(new Vector2(x + w, by), new Vector2(x + w, by + h), 3f, Palette.Curb);
            Static.AddLine(new Vector2(x + w, by + h), new Vector2(x, by + h), 3f, Palette.Curb);
            Static.AddLine(new Vector2(x, by + h), new Vector2(x, by), 3f, Palette.Curb);

            // Roof units
            Static.AddRect(x + w * 0.22f, by + h * 0.26f, x + w * 0.44f, by + h * 0.50f, Palette.Curb);

            x += w + random.Next(18, 35);
        }
    }

    private void AddCrossings(float xa, float xb, float ya, float yb)
    {
        float cx = (xa + xb) * 0.5f;
        float cy = (ya + yb) * 0.5f;

        for (int i = -2; i <= 2; i++)
        {
            float ox = cx + i * 26f;
            float oy = cy + i * 26f;

            // North and south arms
            Static.AddRect(ox - 6.5f, ya - 68, ox + 6.5f, ya - 22, Palette.Line);
            Static.AddRect(ox - 6.5f, yb + 22, ox + 6.5f, yb + 68, Palette.Line);

            // West and east arms
            Static.AddRect(xa - 68, oy - 6.5f, xa - 22, oy + 6.5f, Palette.Line);
            Static.AddRect(xb + 22, oy - 6.5f, xb + 68, oy + 6.5f, Palette.Line);
        }
    }

    private static bool InsideAnyVerticalRoad(float a, float b)
    {
        foreach (var (x0, x1) in VerticalRoads)
        {
            if (a < x1 - 13 && b > x0 + 13) return true;
        }
        return false;
    }

    private static bool InsideAnyHorizontalRoad(float a, float b)
    {
        foreach (var (y0, y1) in HorizontalRoads)
        {
            if (a < y1 - 13 && b > y0 + 13) return true;
        }
        return false;
    }
}

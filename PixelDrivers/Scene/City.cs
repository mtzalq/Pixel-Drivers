using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>
/// Builds the static city from configurable road lists.
/// Every horizontal/vertical road pair creates one intersection.
///
/// Layer 07: the 1600x1000 core is a safe area, not the edge of the
/// world. Ground, blocks, sidewalks, curbs, roads, centre/edge lines,
/// and buildings continue <see cref="Extension"/> px beyond the core
/// on every side so the responsive fill-window view (VisibleWorldRect)
/// always shows city, never bars or empty frame. The extension adds
/// no intersections and no signals: approach furniture is generated
/// only for configured road pairs.
///
/// Approach geometry is compressed and shared (ApproachGeometry):
/// crosswalk 8-44 px before the intersecting road edge, stop line
/// 52-58 (6 px thick, inside the edge line), signal face centre 74.
/// Curbs are segmented so they never cross an intersecting road,
/// centre-line stubs under 40 px are suppressed, the dotted centre
/// extension is centred symmetrically in the box, and crosswalks are
/// plain continental bars with no transverse frame. Markings follow
/// MUTCD Part 3 conventions adapted to top-down scale; deliberately
/// no painted intersection box. Sources:
/// https://mutcd.fhwa.dot.gov/HTM/2009/part3/part3b.htm and
/// https://buildspec.codes/codes/mutcd/3b.11
/// </summary>
public enum ApproachDirection
{
    Eastbound,
    Westbound,
    Southbound,
    Northbound
}

/// <summary>
/// Generated furniture for one approach of one intersection. City builds
/// exactly one of these per approach (4 per intersection) from the road
/// lists alone, so every added road/intersection automatically gets its
/// arrow, stop line, and crosswalk; the self-test counts them and
/// checks their order. The drawn stop line and crosswalk come from
/// these records. Rects are (X0, Y0, X1, Y1) in world coordinates.
/// </summary>
public sealed record ApproachMarking(
    string IntersectionId,
    ApproachDirection Direction,
    Vector2 LaneCentre,
    Vector2 ArrowCentre,
    float ArrowLength,
    float ArrowWidth,
    bool CompactChevron,
    (float X0, float Y0, float X1, float Y1) StopLine,
    (float X0, float Y0, float X1, float Y1) Crosswalk);

/// <summary>One building instance for shadow/roof model matrices.</summary>
public sealed record BuildingInstance(
    float X0, float Y0, float X1, float Y1,
    bool HasRoofDetail, bool ReflectRoof,
    int HeightLevel = 1, int Kind = 0)
{
    public Vector2 Centre => new((X0 + X1) * 0.5f, (Y0 + Y1) * 0.5f);
    public float Width => X1 - X0;
    public float Height => Y1 - Y0;
}

public sealed class City
{
    public const float Width = 1600f;
    public const float Height = 1000f;
    public const float RoadWidth = 140f;
    public const float SidewalkWidth = 26f;

    /// <summary>How far the drawn city continues beyond the core on
    /// every side. Covers fill-window aspects from about 0.35 (very
    /// tall) to 5.2 (very wide) with city to the frame edge.</summary>
    public const float Extension = 1700f;
    public const float BoundsX0 = -Extension;
    public const float BoundsX1 = Width + Extension;
    public const float BoundsY0 = -Extension;
    public const float BoundsY1 = Height + Extension;

    private readonly List<(float X0, float X1)> _verticalRoads;
    private readonly List<(float Y0, float Y1)> _horizontalRoads;

    public IReadOnlyList<(float X0, float X1)> VerticalRoads => _verticalRoads;
    public IReadOnlyList<(float Y0, float Y1)> HorizontalRoads => _horizontalRoads;
    public List<Intersection> Intersections { get; } = new();
    public ShapeBatch Static { get; } = new();
    /// <summary>Building fills/outlines, drawn after cast shadows.</summary>
    public ShapeBatch Buildings { get; } = new();
    /// <summary>GL Lines: rounded-curb arcs and sidewalk joints.</summary>
    public ShapeBatch StaticLines { get; } = new(PrimitiveType.Lines);
    /// <summary>GL Points: DDA-sampled dotted guidance in intersections.</summary>
    public ShapeBatch StaticPoints { get; } = new(PrimitiveType.Points);
    public List<BuildingInstance> BuildingInstances { get; } = new();

    /// <summary>Layer 13: window rects that light up at night,
    /// collected where the day windows are drawn (same generated
    /// geometry, every layout and the resize extension included).</summary>
    public List<(float X0, float Y0, float X1, float Y1)> LitWindows { get; } = new();

    /// <summary>Layer 13: street lamp positions for night halos.</summary>
    public List<Vector2> LampPositions { get; } = new();
    public int SidewalkJointCount { get; private set; }

    /// <summary>One generated marking set per approach; count is always 4 x intersections.</summary>
    public List<ApproachMarking> ApproachMarkings { get; } = new();

    /// <summary>Building footprints, exposed so tests can prove none overlaps a road.</summary>
    public List<(float X0, float Y0, float X1, float Y1)> BuildingRects { get; } = new();

    public int RoundedCornerCount { get; private set; }
    public int CentreLineSegmentCount { get; private set; }
    public int EdgeLineSegmentCount { get; private set; }
    public int CurbSegmentCount { get; private set; }
    public int ParkingLotCount { get; private set; }
    public int CourtyardCount { get; private set; }
    public int StreetFurnitureCount { get; private set; }
    public int TreeCount { get; private set; }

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
        Static.AddRect(BoundsX0, BoundsY0, BoundsX1, BoundsY1, Palette.Ground);

        List<(float Start, float End)> xBlocks = BuildBlocks(BoundsX0, BoundsX1,
            _verticalRoads.Select(road => (road.X0, road.X1)));
        List<(float Start, float End)> yBlocks = BuildBlocks(BoundsY0, BoundsY1,
            _horizontalRoads.Select(road => (road.Y0, road.Y1)));

        var blocks = new List<(float X0, float Y0, float X1, float Y1)>();
        foreach (var (x0, x1) in xBlocks)
        foreach (var (y0, y1) in yBlocks)
        {
            if (x1 - x0 < 40f || y1 - y0 < 40f) continue;
            blocks.Add((x0, y0, x1, y1));
            Static.AddRect(x0, y0, x1, y1, Palette.Block);
        }
        AddBlockGreenery(blocks);
        AddBuildings(blocks);
        AddParcelFeatures(blocks);
        AddTrees(blocks);

        // Sidewalks continue through the extension; perpendicular roads
        // are drawn over them below, so no sidewalk crosses asphalt.
        foreach (var (y0, y1) in _horizontalRoads)
        {
            Static.AddRect(BoundsX0, y0 - SidewalkWidth, BoundsX1, y0, Palette.Sidewalk);
            Static.AddRect(BoundsX0, y1, BoundsX1, y1 + SidewalkWidth, Palette.Sidewalk);
        }
        foreach (var (x0, x1) in _verticalRoads)
        {
            Static.AddRect(x0 - SidewalkWidth, BoundsY0, x0, BoundsY1, Palette.Sidewalk);
            Static.AddRect(x1, BoundsY0, x1 + SidewalkWidth, BoundsY1, Palette.Sidewalk);
        }

        // Roads continue through the extension to the frame edge.
        foreach (var (y0, y1) in _horizontalRoads)
            Static.AddRect(BoundsX0, y0, BoundsX1, y1, Palette.Road);
        foreach (var (x0, x1) in _verticalRoads)
            Static.AddRect(x0, BoundsY0, x1, BoundsY1, Palette.Road);

        AddCurbs();
        AddSidewalkJoints();
        AddStreetFurniture();
        AddRoadSurfaceDetail();

        // Rounded curb corners: asphalt extends into the corner along a
        // quarter arc, as at a real intersection, instead of meeting the
        // sidewalk at a sharp square corner.
        foreach (Intersection intersection in Intersections)
            AddRoundedCorners(intersection);

        BuildApproachMarkings();
        AddRoadMarkings();

        // Drawn stop lines and crosswalks come from the generated
        // records, so what is tested is what is drawn.
        foreach (ApproachMarking marking in ApproachMarkings)
        {
            AddStopLine(marking);
            AddCrosswalk(marking);
        }

        // Arrows last among static markings so a compact chevron on a
        // very short block stays readable.
        foreach (ApproachMarking marking in ApproachMarkings)
            AddArrow(marking);
    }

    /// <summary>
    /// Curb lines along both edges of every road, segmented to exclude
    /// crossing roads: a curb never paints across an intersecting
    /// carriageway. The rounded corner arcs close the ends.
    /// </summary>
    private void AddCurbs()
    {
        foreach (var (y0, y1) in _horizontalRoads)
        {
            var exclusions = _verticalRoads.Select(road => (road.X0, road.X1)).ToList();
            foreach (var (a, b) in SubtractIntervals(BoundsX0, BoundsX1, exclusions, 4f))
            {
                CurbSegmentCount++;
                Static.AddRect(a, y0 - 4f, b, y0, Palette.Curb);
                Static.AddRect(a, y1, b, y1 + 4f, Palette.Curb);
            }
        }
        foreach (var (x0, x1) in _verticalRoads)
        {
            var exclusions = _horizontalRoads.Select(road => (road.Y0, road.Y1)).ToList();
            foreach (var (a, b) in SubtractIntervals(BoundsY0, BoundsY1, exclusions, 4f))
            {
                CurbSegmentCount++;
                Static.AddRect(x0 - 4f, a, x0, b, Palette.Curb);
                Static.AddRect(x1, a, x1 + 4f, b, Palette.Curb);
            }
        }
    }

    /// <summary>
    /// Sidewalk expansion joints as GL Lines on an absolute 90 px grid.
    /// Segments are clipped by the same interval subtraction as curbs,
    /// so a joint never paints across a crossing road.
    /// </summary>
    private void AddSidewalkJoints()
    {
        foreach (var (y0, y1) in _horizontalRoads)
        {
            var exclusions = _verticalRoads.Select(r => (r.X0, r.X1)).ToList();
            for (float x = MathF.Ceiling(BoundsX0 / 90f) * 90f; x < BoundsX1; x += 90f)
            {
                if (exclusions.Any(e => x >= e.Item1 && x <= e.Item2)) continue;
                SidewalkJointCount += 2;
                StaticLines.AddSegment(new Vector2(x, y0 - SidewalkWidth),
                    new Vector2(x, y0), Palette.SidewalkJoint);
                StaticLines.AddSegment(new Vector2(x, y1),
                    new Vector2(x, y1 + SidewalkWidth), Palette.SidewalkJoint);
            }
        }
        foreach (var (x0, x1) in _verticalRoads)
        {
            var exclusions = _horizontalRoads.Select(r => (r.Y0, r.Y1)).ToList();
            for (float y = MathF.Ceiling(BoundsY0 / 90f) * 90f; y < BoundsY1; y += 90f)
            {
                if (exclusions.Any(e => y >= e.Item1 && y <= e.Item2)) continue;
                SidewalkJointCount += 2;
                StaticLines.AddSegment(new Vector2(x0 - SidewalkWidth, y),
                    new Vector2(x0, y), Palette.SidewalkJoint);
                StaticLines.AddSegment(new Vector2(x1, y),
                    new Vector2(x1 + SidewalkWidth, y), Palette.SidewalkJoint);
            }
        }
    }

    private static List<(float Start, float End)> BuildBlocks(
        float boundsStart, float boundsEnd,
        IEnumerable<(float Start, float End)> roadSegments)
    {
        var blocks = new List<(float Start, float End)>();
        float cursor = boundsStart;

        foreach (var (start, end) in roadSegments)
        {
            float blockEnd = Math.Clamp(start - SidewalkWidth, boundsStart, boundsEnd);
            if (blockEnd > cursor)
                blocks.Add((cursor, blockEnd));

            cursor = Math.Clamp(end + SidewalkWidth, boundsStart, boundsEnd);
        }

        if (cursor < boundsEnd)
            blocks.Add((cursor, boundsEnd));

        return blocks;
    }

    // Buildings sit on an absolute world grid (cell centres at fixed
    // coordinates, seeded by cell index), so the extension beyond the
    // core lines up with the core instead of restarting a pattern at
    // the old map edge, and resizing never moves a building.
    private const float BuildingCellWidth = 160f;
    private const float BuildingCellHeight = 140f;

    private void AddBuildings(List<(float X0, float Y0, float X1, float Y1)> blocks)
    {
        foreach (var block in blocks)
        {
            // Grid centres inside the block; a narrow block (under
            // 1.5 cells) instead gets a single centred column/row with
            // a scaled building, so it is never empty and buildings
            // never shift into each other.
            List<float> xs = GridCentres(block.X0, block.X1, BuildingCellWidth);
            List<float> ys = GridCentres(block.Y0, block.Y1, BuildingCellHeight);
            if (block.X1 - block.X0 < BuildingCellWidth * 1.5f || xs.Count == 0)
                xs = new List<float> { (block.X0 + block.X1) * 0.5f };
            if (block.Y1 - block.Y0 < BuildingCellHeight * 1.5f || ys.Count == 0)
                ys = new List<float> { (block.Y0 + block.Y1) * 0.5f };

            foreach (float centreY in ys)
            foreach (float centreX in xs)
            {
                int col = (int)MathF.Floor(centreX / BuildingCellWidth);
                int row = (int)MathF.Floor(centreY / BuildingCellHeight);
                // Deterministic per-cell seed: same building every run,
                // wherever the window happens to reveal it.
                var random = new Random(col * 73856093 ^ row * 19349663 ^ 0x5f3759df);
                float intendedW = random.Next(102, 141);
                float intendedH = random.Next(86, 119);

                // Scale to fit the block inset around the centre; never
                // shift, so neighbouring grid buildings cannot overlap.
                // A cell that would squash below 72% is left as setback
                // instead of a flattened building.
                float w = MathF.Min(intendedW, 2f * MathF.Min(
                    centreX - block.X0 - 18f, block.X1 - 18f - centreX));
                float h = MathF.Min(intendedH, 2f * MathF.Min(
                    centreY - block.Y0 - 18f, block.Y1 - 18f - centreY));
                if (w < 48f || h < 42f ||
                    w < intendedW * 0.72f || h < intendedH * 0.72f) continue;

                AddBuilding(block, centreX - w * 0.5f, centreY - h * 0.5f, w, h, random, (col + row) % 2 == 0);
            }
        }
    }

    private static List<float> GridCentres(float start, float end, float cell)
    {
        var centres = new List<float>();
        int first = (int)MathF.Ceiling(start / cell - 0.5f);
        for (int i = first; (i + 0.5f) * cell < end; i++)
            centres.Add((i + 0.5f) * cell);
        return centres;
    }

    private void AddBuilding(
        (float X0, float Y0, float X1, float Y1) block,
        float x, float y, float w, float h, Random random, bool reflectRoof)
    {
        int paletteIndex = random.Next(Palette.Buildings.Length);
        Color4 colour = Palette.Buildings[paletteIndex];
        Color4 roof = Palette.BuildingRoofs[paletteIndex];
        BuildingRects.Add((x, y, x + w, y + h));

        // Layer 09 building read, borrowed from top-down city games:
        // parapet rim, inset roof slab, restrained skylights, and an
        // entrance canopy facing the nearest block edge (the street).
        // Two values of one muted hue replace the old flat beige stamp.
        Buildings.AddRect(x, y, x + w, y + h, colour);
        float inset = MathF.Min(9f, MathF.Min(w, h) * 0.12f);
        Buildings.AddRect(x + inset, y + inset, x + w - inset, y + h - inset, roof);
        // Roof seams: quiet panel rhythm, not texture noise.
        for (float sx = x + inset + 26f; sx < x + w - inset - 6f; sx += 26f)
            Buildings.DrawLineBresenham(new Vector2(sx, y + inset + 3f),
                new Vector2(sx, y + h - inset - 3f), 1.4f, Palette.RoofDetail);
        // Skylight/window grid on some roofs, seeded per building.
        if (random.NextDouble() < 0.42)
        {
            int cols = Math.Max(1, (int)((w - inset * 2f) / 34f));
            int rows = Math.Max(1, (int)((h - inset * 2f) / 30f));
            for (int cx = 0; cx < cols; cx++)
            for (int cy = 0; cy < rows; cy++)
            {
                if (random.NextDouble() < 0.62) continue;
                float wx = x + inset + 8f + cx * 34f;
                float wy = y + inset + 7f + cy * 30f;
                Buildings.AddRect(wx, wy, wx + 12f, wy + 8f, Palette.Window);
                LitWindows.Add((wx, wy, wx + 12f, wy + 8f));
            }
        }
        AddBuildingCharacter(x, y, w, h, inset, random);
        // Building outlines are lecture Bresenham lines (thick-stamped).
        Buildings.DrawLineBresenham(new Vector2(x, y), new Vector2(x + w, y), 3f, Palette.RoofEdge);
        Buildings.DrawLineBresenham(new Vector2(x + w, y), new Vector2(x + w, y + h), 3f, Palette.RoofEdge);
        Buildings.DrawLineBresenham(new Vector2(x + w, y + h), new Vector2(x, y + h), 3f, Palette.RoofEdge);
        Buildings.DrawLineBresenham(new Vector2(x, y + h), new Vector2(x, y), 3f, Palette.RoofEdge);
        AddEntrance(block, x, y, w, h);

        // Roof plant is a shared asymmetric mesh instanced per building;
        // alternate buildings reflect it (see MainWindow/Transforms).
        bool hasRoof = random.NextDouble() < 0.62;
        int heightLevel = 1 + random.Next(0, 3);
        if (random.NextDouble() < 0.38) return;
        int kind = random.Next(0, 4);
        _ = random.NextDouble(); _ = random.NextDouble();
        BuildingInstances.Add(new BuildingInstance(
            x, y, x + w, y + h, hasRoof, reflectRoof, heightLevel, kind));
    }

    /// <summary>
    /// Layer 10 building families. Variation is deterministic and
    /// silhouette/value led: shops get awnings/sign bands, offices
    /// window bands, warehouses loading doors, homes garden/solar
    /// roofs. Detail stays low contrast so traffic reads first.
    /// </summary>
    private void AddBuildingCharacter(
        float x, float y, float w, float h, float inset, Random random)
    {
        if (random.NextDouble() < 0.38) return;
        int kind = random.Next(0, 4);
        // South/east facade strips imply height in top-down view.
        Buildings.AddRect(x + 3, y + h - 7, x + w - 3, y + h - 2,
            Palette.RoofEdge);
        Buildings.AddRect(x + w - 7, y + 3, x + w - 2, y + h - 3,
            Palette.RoofDetail);

        switch (kind)
        {
            case 0: // Shop: striped awning + sign band on south edge.
                for (float ax = x + 10; ax < x + w - 18; ax += 16)
                    Buildings.AddRect(ax, y + h - 16, ax + 8, y + h - 7,
                        ((int)(ax / 16) % 2 == 0) ? Palette.AwningA : Palette.AwningB);
                Buildings.AddRect(x + 14, y + inset + 4, x + w - 14,
                    y + inset + 11, Palette.SignA);
                break;
            case 1: // Office: calm window bands.
                for (float wy = y + inset + 10; wy < y + h - inset - 12; wy += 22)
                {
                    Buildings.AddRect(x + inset + 8, wy, x + w - inset - 8,
                        wy + 7, Palette.Window);
                    LitWindows.Add((x + inset + 8, wy, x + w - inset - 8, wy + 7));
                }
                break;
            case 2: // Warehouse: loading doors + roof vents.
                for (float dx = x + 14; dx < x + w - 24; dx += 30)
                    Buildings.AddRect(dx, y + h - 18, dx + 18, y + h - 5,
                        Palette.Door);
                Buildings.DrawCircleMidpoint(new Vector2(x + w * 0.72f, y + h * 0.34f),
                    7, Palette.RoofDetail);
                Buildings.DrawCircleMidpoint(new Vector2(x + w * 0.30f, y + h * 0.62f),
                    5, Palette.RoofDetail);
                break;
            default: // Homes: garden roof or solar panels.
                if (random.NextDouble() < 0.5)
                {
                    Buildings.AddRoundedRect(x + inset + 8, y + inset + 8,
                        x + w * 0.58f, y + h - inset - 8, 8, Palette.GrassDark);
                    Buildings.DrawCircleMidpoint(
                        new Vector2(x + w * 0.34f, y + h * 0.5f), 9, Palette.Tree);
                }
                else
                {
                    for (float px = x + inset + 8; px < x + w - inset - 22; px += 28)
                    for (float py = y + inset + 8; py < y + h - inset - 16; py += 22)
                        Buildings.AddRect(px, py, px + 20, py + 14,
                            Palette.GlassDark);
                }
                break;
        }
    }

    /// <summary>
    /// Parking lots and courtyards on the same absolute parcel grid as
    /// buildings. A parcel is used only where it does not overlap a
    /// building, so blocks stop reading as empty waffle cells while
    /// resize extension remains the same city.
    /// </summary>
    private void AddParcelFeatures(List<(float X0, float Y0, float X1, float Y1)> blocks)
    {
        foreach (var block in blocks)
        {
            for (float gy = MathF.Ceiling(block.Y0 / 140f) * 140f; gy < block.Y1 - 70; gy += 140)
            for (float gx = MathF.Ceiling(block.X0 / 160f) * 160f; gx < block.X1 - 90; gx += 160)
            {
                int col = (int)MathF.Floor(gx / 160f);
                int row = (int)MathF.Floor(gy / 140f);
                var random = new Random(col * 1103515245 ^ row * 12345 ^ 0x51ab);
                double roll = random.NextDouble();
                if (roll > 0.52) continue;
                float w = 88 + random.Next(0, 24);
                float h = 62 + random.Next(0, 20);
                float x = Math.Clamp(gx + 88, block.X0 + 10, block.X1 - w - 10);
                float y = Math.Clamp(gy + 72, block.Y0 + 10, block.Y1 - h - 10);
                if (x + w > block.X1 - 8 || y + h > block.Y1 - 8) continue;
                bool hitsBuilding = BuildingRects.Any(b =>
                    x < b.X1 + 8 && x + w > b.X0 - 8 &&
                    y < b.Y1 + 8 && y + h > b.Y0 - 8);
                if (hitsBuilding) continue;

                if (roll < 0.30) AddParkingLot(x, y, w, h, random);
                else AddCourtyard(x, y, w, h, random);
            }
        }
    }

    private void AddParkingLot(float x, float y, float w, float h, Random random)
    {
        ParkingLotCount++;
        Static.AddRoundedRect(x, y, x + w, y + h, 8, Palette.ParkedAsphalt);
        int stalls = Math.Max(3, (int)(w / 28));
        float stallW = w / stalls;
        for (int i = 0; i <= stalls; i++)
            Static.AddRect(x + i * stallW - 1, y + 8, x + i * stallW + 1,
                y + h - 8, Palette.ParkingLine);
        Static.AddRect(x + 8, y + h * 0.5f - 1, x + w - 8, y + h * 0.5f + 1,
            Palette.ParkingLine);
        // A few parked silhouettes, smaller than traffic and clearly
        // inside stalls; they are city dressing, not simulation cars.
        for (int i = 0; i < stalls; i++)
        {
            if (random.NextDouble() > 0.75) continue;
            float cx = x + stallW * (i + 0.5f);
            float cy = y + (random.NextDouble() < 0.5 ? h * 0.27f : h * 0.73f);
            Color4 colour = Palette.Cars[random.Next(Palette.Cars.Length)];
            Static.AddRoundedRect(cx - 9, cy - 17, cx + 9, cy + 17, 5,
                Palette.CarOutline);
            Static.AddRoundedRect(cx - 7, cy - 15, cx + 7, cy + 15, 4, colour);
            Static.AddRoundedRect(cx - 5, cy - 7, cx + 5, cy + 6, 3,
                Palette.GlassDark);
            Static.AddRect(cx - 5, cy - 15, cx + 5, cy - 11, Palette.Glass);
        }
    }

    private void AddCourtyard(float x, float y, float w, float h, Random random)
    {
        CourtyardCount++;
        Static.AddRoundedRect(x, y, x + w, y + h, 14, Palette.Grass);
        Static.AddRoundedRect(x + 10, y + 10, x + w - 10, y + h - 10, 10,
            Palette.Plaza);
        Static.AddRect(x + w * 0.5f - 5, y + 8, x + w * 0.5f + 5, y + h - 8,
            Palette.Path);
        Static.AddRect(x + 8, y + h * 0.5f - 5, x + w - 8, y + h * 0.5f + 5,
            Palette.Path);
        Static.DrawCircleMidpoint(new Vector2(x + w * 0.5f, y + h * 0.5f),
            13, Palette.GrassDark);
        Static.DrawCircleMidpoint(new Vector2(x + w * 0.5f, y + h * 0.5f),
            8, Palette.TreeLight);
        foreach (float bx in new[] { x + 22, x + w - 34 })
        foreach (float by in new[] { y + 20, y + h - 28 })
            Static.AddRoundedRect(bx, by, bx + 14, by + 6, 3, Palette.Bench);
        if (random.NextDouble() < 0.7)
        {
            Static.DrawCircleMidpoint(new Vector2(x + 24, y + h - 24), 11,
                Palette.Tree);
            Static.DrawCircleMidpoint(new Vector2(x + w - 24, y + 24), 9,
                Palette.TreeLight);
        }
    }

    /// <summary>
    /// Sidewalk lamps, benches and planters on an absolute rhythm,
    /// segmented away from crossing roads and approach furniture.
    /// </summary>
    private void AddStreetFurniture()
    {
        foreach (var (y0, y1) in _horizontalRoads)
        {
            var exclusions = _verticalRoads
                .Select(r => (r.X0 - 95, r.X1 + 95)).ToList();
            for (float x = MathF.Ceiling(BoundsX0 / 180f) * 180f; x < BoundsX1; x += 180)
            {
                if (exclusions.Any(e => x >= e.Item1 && x <= e.Item2)) continue;
                AddLamp(x, y0 - 13);
                AddPlanter(x + 72, y1 + 13);
                if (((int)(x / 180) & 1) == 0) AddBench(x + 118, y0 - 13, true);
            }
        }
        foreach (var (x0, x1) in _verticalRoads)
        {
            var exclusions = _horizontalRoads
                .Select(r => (r.Y0 - 95, r.Y1 + 95)).ToList();
            for (float y = MathF.Ceiling(BoundsY0 / 180f) * 180f; y < BoundsY1; y += 180)
            {
                if (exclusions.Any(e => y >= e.Item1 && y <= e.Item2)) continue;
                AddLamp(x1 + 13, y);
                AddPlanter(x0 - 13, y + 72);
                if (((int)(y / 180) & 1) == 0) AddBench(x1 + 13, y + 118, false);
            }
        }
    }

    private void AddLamp(float x, float y)
    {
        StreetFurnitureCount++;
        LampPositions.Add(new Vector2(x, y));
        Static.DrawCircleMidpoint(new Vector2(x + 2, y + 3), 7, Palette.CastShadow);
        Static.DrawCircleMidpoint(new Vector2(x, y), 6.5f, Palette.LampPost);
        Static.DrawCircleMidpoint(new Vector2(x, y), 4, Palette.LampGlow);
    }

    private void AddPlanter(float x, float y)
    {
        StreetFurnitureCount++;
        Static.AddRoundedRect(x - 13, y - 8, x + 13, y + 8, 5, Palette.Curb);
        Static.AddRoundedRect(x - 10, y - 5, x + 10, y + 5, 4, Palette.GrassDark);
        Static.DrawCircleMidpoint(new Vector2(x - 5, y), 5, Palette.Tree);
        Static.DrawCircleMidpoint(new Vector2(x + 5, y), 4, Palette.TreeLight);
    }

    private void AddBench(float x, float y, bool horizontal)
    {
        StreetFurnitureCount++;
        if (horizontal)
            Static.AddRoundedRect(x - 17, y - 5, x + 17, y + 5, 3, Palette.Bench);
        else
            Static.AddRoundedRect(x - 5, y - 17, x + 5, y + 17, 3, Palette.Bench);
    }

    /// <summary>Door + canopy on the side facing the nearest street edge.</summary>
    private void AddEntrance(
        (float X0, float Y0, float X1, float Y1) block,
        float x, float y, float w, float h)
    {
        float cx = x + w * 0.5f, cy = y + h * 0.5f;
        float dLeft = cx - block.X0, dRight = block.X1 - cx;
        float dTop = cy - block.Y0, dBottom = block.Y1 - cy;
        float nearest = MathF.Min(MathF.Min(dLeft, dRight), MathF.Min(dTop, dBottom));
        if (nearest == dBottom)
        {
            Buildings.AddRect(cx - 17f, y + h - 5f, cx + 17f, y + h + 5f, Palette.Canopy);
            Buildings.AddRect(cx - 8f, y + h - 12f, cx + 8f, y + h - 4f, Palette.Door);
        }
        else if (nearest == dTop)
        {
            Buildings.AddRect(cx - 17f, y - 5f, cx + 17f, y + 5f, Palette.Canopy);
            Buildings.AddRect(cx - 8f, y + 4f, cx + 8f, y + 12f, Palette.Door);
        }
        else if (nearest == dLeft)
        {
            Buildings.AddRect(x - 5f, cy - 17f, x + 5f, cy + 17f, Palette.Canopy);
            Buildings.AddRect(x + 4f, cy - 8f, x + 12f, cy + 8f, Palette.Door);
        }
        else
        {
            Buildings.AddRect(x + w - 5f, cy - 17f, x + w + 5f, cy + 17f, Palette.Canopy);
            Buildings.AddRect(x + w - 12f, cy - 8f, x + w - 4f, cy + 8f, Palette.Door);
        }
    }

    /// <summary>
    /// Quiet green parcels inside some blocks (Pocket City scale cue):
    /// rounded grass patches on an absolute seeded grid, drawn under
    /// buildings so resize extension matches the core.
    /// </summary>
    private void AddBlockGreenery(List<(float X0, float Y0, float X1, float Y1)> blocks)
    {
        foreach (var block in blocks)
        {
            for (float gy = MathF.Ceiling(block.Y0 / 140f) * 140f; gy < block.Y1 - 50f; gy += 140f)
            for (float gx = MathF.Ceiling(block.X0 / 160f) * 160f; gx < block.X1 - 60f; gx += 160f)
            {
                int col = (int)MathF.Floor(gx / 160f);
                int row = (int)MathF.Floor(gy / 140f);
                var random = new Random(col * 2246822519u.GetHashCode() ^ row * 3266489917u.GetHashCode());
                if (random.NextDouble() > 0.18) continue;
                float w = 74f + random.Next(0, 44);
                float h = 52f + random.Next(0, 34);
                float x = Math.Clamp(gx + 18f, block.X0 + 8f, block.X1 - w - 8f);
                float y = Math.Clamp(gy + 16f, block.Y0 + 8f, block.Y1 - h - 8f);
                if (x + w > block.X1 - 6f || y + h > block.Y1 - 6f) continue;
                Static.AddRoundedRect(x, y, x + w, y + h, 16f,
                    random.NextDouble() < 0.5 ? Palette.Grass : Palette.GrassDark);
            }
        }
    }

    /// <summary>
    /// Street/block trees: two-tone midpoint-circle canopies with a
    /// trunk dot, seeded on the absolute grid, kept clear of building
    /// footprints and therefore of roads/signals/crosswalks.
    /// </summary>
    private void AddTrees(List<(float X0, float Y0, float X1, float Y1)> blocks)
    {
        foreach (var block in blocks)
        {
            for (float gy = MathF.Ceiling(block.Y0 / 92f) * 92f; gy < block.Y1 - 24f; gy += 92f)
            for (float gx = MathF.Ceiling(block.X0 / 104f) * 104f; gx < block.X1 - 24f; gx += 104f)
            {
                int col = (int)MathF.Floor(gx / 104f);
                int row = (int)MathF.Floor(gy / 92f);
                var random = new Random(col * 668265263 ^ row * 374761393 ^ 0x27d4eb2d);
                if (random.NextDouble() > 0.46) continue;
                float x = gx + 30f + random.Next(0, 36);
                float y = gy + 28f + random.Next(0, 30);
                float r = 12f + random.Next(0, 6);
                if (x - r < block.X0 + 4f || x + r > block.X1 - 4f ||
                    y - r < block.Y0 + 4f || y + r > block.Y1 - 4f) continue;
                bool hitsBuilding = BuildingRects.Any(b =>
                    x + r > b.X0 - 6f && x - r < b.X1 + 6f &&
                    y + r > b.Y0 - 6f && y - r < b.Y1 + 6f);
                if (hitsBuilding) continue;
                Static.DrawCircleMidpoint(new Vector2(x + 3f, y + 4f), r,
                    Palette.CastShadow);
                Static.DrawCircleMidpoint(new Vector2(x, y), r, Palette.Tree);
                Static.DrawCircleMidpoint(new Vector2(x - r * 0.28f, y - r * 0.28f),
                    r * 0.62f, Palette.TreeLight);
                Static.DrawCircleMidpoint(new Vector2(x, y), 2.6f, Palette.TreeTrunk);
                TreeCount++;
                if (random.NextDouble() < 0.38)
                {
                    float cx = x + r + 9, cy = y + r * 0.55f;
                    if (cx + r * 0.7f < block.X1 - 4 && cy + r * 0.7f < block.Y1 - 4 &&
                        !BuildingRects.Any(b => cx + r > b.X0 - 4 && cx - r < b.X1 + 4 &&
                                                cy + r > b.Y0 - 4 && cy - r < b.Y1 + 4))
                    {
                        Static.DrawCircleMidpoint(new Vector2(cx, cy), r * 0.72f,
                            Palette.TreeLight);
                        Static.DrawCircleMidpoint(new Vector2(cx, cy), 2.2f,
                            Palette.TreeTrunk);
                        TreeCount++;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Low-contrast asphalt life: tyre tracks along each lane and a
    /// few seeded repair patches, segmented around intersections so
    /// the box stays clean. Drawn under markings/signals/cars.
    /// </summary>
    private void AddRoadSurfaceDetail()
    {
        foreach (var (y0, y1) in _horizontalRoads)
        {
            float centre = (y0 + y1) * 0.5f;
            var exclusions = _verticalRoads.Select(r => (r.X0, r.X1)).ToList();
            foreach (var (a, b) in SubtractIntervals(BoundsX0, BoundsX1, exclusions, 30f))
            foreach (float lane in new[] { centre - 35f, centre + 35f })
            foreach (float wheel in new[] { lane - 19f, lane + 19f })
                Static.AddRect(a, wheel - 3.5f, b, wheel + 3.5f, Palette.TyreTrack);
            AddAsphaltPatches(horizontal: true, y0, y1);
            AddManholes(horizontal: true, y0, y1);
        }
        foreach (var (x0, x1) in _verticalRoads)
        {
            float centre = (x0 + x1) * 0.5f;
            var exclusions = _horizontalRoads.Select(r => (r.Y0, r.Y1)).ToList();
            foreach (var (a, b) in SubtractIntervals(BoundsY0, BoundsY1, exclusions, 30f))
            foreach (float lane in new[] { centre - 35f, centre + 35f })
            foreach (float wheel in new[] { lane - 19f, lane + 19f })
                Static.AddRect(wheel - 3.5f, a, wheel + 3.5f, b, Palette.TyreTrack);
            AddAsphaltPatches(horizontal: false, x0, x1);
            AddManholes(horizontal: false, x0, x1);
        }
    }


    private void AddManholes(bool horizontal, float roadStart, float roadEnd)
    {
        float centre = (roadStart + roadEnd) * 0.5f;
        for (float at = -1440f; at < 3300f; at += 360f)
        {
            int seed = (int)(at / 360f) * 131 + (int)centre + (horizontal ? 7 : 19);
            var random = new Random(seed);
            if (random.NextDouble() > 0.5) continue;
            float along = at + random.Next(0, 160);
            float across = centre + (random.NextDouble() < 0.5 ? -35 : 35);
            bool inBox = horizontal
                ? _verticalRoads.Any(r => along > r.X0 - 80 && along < r.X1 + 80)
                : _horizontalRoads.Any(r => along > r.Y0 - 80 && along < r.Y1 + 80);
            if (inBox) continue;
            Vector2 c = horizontal ? new(along, across) : new(across, along);
            Static.DrawCircleMidpoint(c, 8, Palette.Manhole);
            Static.DrawCircleMidpoint(c, 5, Palette.RoadPatch);
        }
    }

    private void AddAsphaltPatches(bool horizontal, float roadStart, float roadEnd)
    {
        float centre = (roadStart + roadEnd) * 0.5f;
        for (float at = -1500f; at < 3300f; at += 420f)
        {
            int seed = (int)(at / 420f) * 97 + (int)centre + (horizontal ? 13 : 29);
            var random = new Random(seed);
            if (random.NextDouble() > 0.55) continue;
            float along = at + random.Next(0, 180);
            float across = centre + random.Next(-42, 43);
            float len = 54f + random.Next(0, 70);
            float wid = 22f + random.Next(0, 22);
            // Keep patches out of intersection boxes/crosswalks.
            bool inBox = horizontal
                ? _verticalRoads.Any(r => along + len > r.X0 - 70f && along < r.X1 + 70f)
                : _horizontalRoads.Any(r => along + len > r.Y0 - 70f && along < r.Y1 + 70f);
            if (inBox) continue;
            if (horizontal)
                Static.AddRoundedRect(along, across - wid * 0.5f,
                    along + len, across + wid * 0.5f, 8f, Palette.RoadPatch);
            else
                Static.AddRoundedRect(across - wid * 0.5f, along,
                    across + wid * 0.5f, along + len, 8f, Palette.RoadPatch);
        }
    }

    /// <summary>
    /// MUTCD-style markings continuing through the extension: double
    /// solid yellow centre lines (stubs under 40 px suppressed) with a
    /// dotted extension centred symmetrically in each box, and solid
    /// white edge lines discontinued across intersecting approaches
    /// and crosswalks.
    /// </summary>
    private void AddRoadMarkings()
    {
        foreach (var (y0, y1) in _horizontalRoads)
        {
            float centre = (y0 + y1) * 0.5f;

            var centreExclusions = _verticalRoads
                .Select(road => (road.X0 - ApproachGeometry.CentreLineExclusion,
                                 road.X1 + ApproachGeometry.CentreLineExclusion)).ToList();
            foreach (var (a, b) in SubtractIntervals(
                         BoundsX0, BoundsX1, centreExclusions,
                         ApproachGeometry.MinimumCentreStub))
            {
                CentreLineSegmentCount++;
                Static.AddRect(a, centre - 7f, b, centre - 3f, Palette.CenterLine);
                Static.AddRect(a, centre + 3f, b, centre + 7f, Palette.CenterLine);
            }

            foreach (var (x0, x1) in _verticalRoads)
                AddDottedLine(x0 + 14f, centre, x1 - 14f, centre, Palette.CenterLine);

            var edgeExclusions = _verticalRoads
                .Select(road => (road.X0 - ApproachGeometry.EdgeLineExclusion,
                                 road.X1 + ApproachGeometry.EdgeLineExclusion)).ToList();
            foreach (var (a, b) in SubtractIntervals(BoundsX0, BoundsX1, edgeExclusions, 12f))
            {
                EdgeLineSegmentCount++;
                Static.AddRect(a, y0 + 8f, b, y0 + 13f, Palette.Line);
                Static.AddRect(a, y1 - 13f, b, y1 - 8f, Palette.Line);
            }
        }

        foreach (var (x0, x1) in _verticalRoads)
        {
            float centre = (x0 + x1) * 0.5f;

            var centreExclusions = _horizontalRoads
                .Select(road => (road.Y0 - ApproachGeometry.CentreLineExclusion,
                                 road.Y1 + ApproachGeometry.CentreLineExclusion)).ToList();
            foreach (var (a, b) in SubtractIntervals(
                         BoundsY0, BoundsY1, centreExclusions,
                         ApproachGeometry.MinimumCentreStub))
            {
                CentreLineSegmentCount++;
                Static.AddRect(centre - 7f, a, centre - 3f, b, Palette.CenterLine);
                Static.AddRect(centre + 3f, a, centre + 7f, b, Palette.CenterLine);
            }

            foreach (var (y0, y1) in _horizontalRoads)
                AddDottedLine(centre, y0 + 14f, centre, y1 - 14f, Palette.CenterLine);

            var edgeExclusions = _horizontalRoads
                .Select(road => (road.Y0 - ApproachGeometry.EdgeLineExclusion,
                                 road.Y1 + ApproachGeometry.EdgeLineExclusion)).ToList();
            foreach (var (a, b) in SubtractIntervals(BoundsY0, BoundsY1, edgeExclusions, 12f))
            {
                EdgeLineSegmentCount++;
                Static.AddRect(x0 + 8f, a, x0 + 13f, b, Palette.Line);
                Static.AddRect(x1 - 13f, a, x1 - 8f, b, Palette.Line);
            }
        }
    }

    /// <summary>
    /// Dotted guidance line with the dot pattern centred on the segment,
    /// so the gaps at both ends are equal (symmetric in the box).
    /// </summary>
    private void AddDottedLine(float x0, float y0, float x1, float y1, Color4 colour)
    {
        var from = new Vector2(x0, y0);
        var to = new Vector2(x1, y1);
        float length = Vector2.Distance(from, to);
        if (length <= 0f) return;
        Vector2 direction = (to - from) / length;

        // DDA samples the guidance segment; every 22 px sample becomes
        // one round GL Point (diameter set from framebuffer scale).
        StaticPoints.DrawLineDdaPoints(from, to, 22, colour);
    }

    /// <summary>Intervals of [start, end] left after removing exclusions,
    /// dropping leftovers shorter than <paramref name="minimumLength"/>.</summary>
    private static List<(float Start, float End)> SubtractIntervals(
        float start, float end, List<(float Start, float End)> exclusions,
        float minimumLength)
    {
        var result = new List<(float, float)> { (start, end) };
        foreach (var (exStart, exEnd) in exclusions)
        {
            var next = new List<(float, float)>();
            foreach (var (a, b) in result)
            {
                if (exEnd <= a || exStart >= b)
                {
                    next.Add((a, b));
                    continue;
                }
                if (exStart > a) next.Add((a, exStart));
                if (exEnd < b) next.Add((exEnd, b));
            }
            result = next;
        }
        return result
            .Where(interval => interval.Item2 - interval.Item1 >= minimumLength)
            .ToList();
    }

    /// <summary>
    /// Generates one marking set for EVERY approach of EVERY
    /// intersection, purely from the configured road lists (D-35).
    /// Stop lines and crosswalks use the compressed ApproachGeometry
    /// distances; arrows are capped at 44x22 and anchored by distance
    /// to their signal, clamped into the free block.
    /// </summary>
    private void BuildApproachMarkings()
    {
        foreach (Intersection intersection in Intersections)
        {
            float xa = intersection.VerticalRoad.X0;
            float xb = intersection.VerticalRoad.X1;
            float ya = intersection.HorizontalRoad.Y0;
            float yb = intersection.HorizontalRoad.Y1;
            float cx = intersection.CenterX;
            float cy = intersection.CenterY;
            float lane = ApproachGeometry.LaneOffset;
            float stopNear = ApproachGeometry.StopLineNear;
            float stopFar = ApproachGeometry.StopLineFar;
            float crossNear = ApproachGeometry.CrosswalkNear;
            float crossFar = ApproachGeometry.CrosswalkFar;

            // Previous intersection far edge along each travel direction
            // (or the core edge when this is the first intersection; the
            // extension beyond it is free road, so map-edge approaches
            // still get a full anchored arrow).
            float westPrev = _verticalRoads
                .Where(road => road.X1 < xa).Select(road => road.X1)
                .DefaultIfEmpty(0f).Max();
            float eastPrev = _verticalRoads
                .Where(road => road.X0 > xb).Select(road => road.X0)
                .DefaultIfEmpty(Width).Min();
            float northPrev = _horizontalRoads
                .Where(road => road.Y1 < ya).Select(road => road.Y1)
                .DefaultIfEmpty(0f).Max();
            float southPrev = _horizontalRoads
                .Where(road => road.Y0 > yb).Select(road => road.Y0)
                .DefaultIfEmpty(Height).Min();
            bool westIsMapEdge = _verticalRoads.All(road => road.X1 >= xa);
            bool eastIsMapEdge = _verticalRoads.All(road => road.X0 <= xb);
            bool northIsMapEdge = _horizontalRoads.All(road => road.Y1 >= ya);
            bool southIsMapEdge = _horizontalRoads.All(road => road.Y0 <= yb);

            // Stop line spans the approach lane only, inside the edge
            // line and clear of the centre line.
            ApproachMarkings.Add(MakeMarking(
                intersection.Id, ApproachDirection.Eastbound,
                laneCentre: new Vector2(0f, cy + lane),
                edgeAlongTravel: xa, prevEdgeAlongTravel: westPrev,
                prevIsMapEdge: westIsMapEdge,
                stopLine: (xa - stopFar, cy + 8f, xa - stopNear, yb - 16f),
                crosswalk: (xa - crossFar, ya + 6f, xa - crossNear, yb - 6f)));
            ApproachMarkings.Add(MakeMarking(
                intersection.Id, ApproachDirection.Westbound,
                laneCentre: new Vector2(0f, cy - lane),
                edgeAlongTravel: -xb, prevEdgeAlongTravel: -eastPrev,
                prevIsMapEdge: eastIsMapEdge,
                stopLine: (xb + stopNear, ya + 16f, xb + stopFar, cy - 8f),
                crosswalk: (xb + crossNear, ya + 6f, xb + crossFar, yb - 6f)));
            ApproachMarkings.Add(MakeMarking(
                intersection.Id, ApproachDirection.Southbound,
                laneCentre: new Vector2(cx - lane, 0f),
                edgeAlongTravel: ya, prevEdgeAlongTravel: northPrev,
                prevIsMapEdge: northIsMapEdge,
                stopLine: (xa + 16f, ya - stopFar, cx - 8f, ya - stopNear),
                crosswalk: (xa + 6f, ya - crossFar, xb - 6f, ya - crossNear)));
            ApproachMarkings.Add(MakeMarking(
                intersection.Id, ApproachDirection.Northbound,
                laneCentre: new Vector2(cx + lane, 0f),
                edgeAlongTravel: -yb, prevEdgeAlongTravel: -southPrev,
                prevIsMapEdge: southIsMapEdge,
                stopLine: (cx + 8f, yb + stopNear, xb - 16f, yb + stopFar),
                crosswalk: (xa + 6f, yb + crossNear, xb - 6f, yb + crossFar)));
        }
    }

    /// <summary>
    /// Places one approach arrow in travel coordinates: s increases in
    /// the direction of travel, the intersection edge is at
    /// <paramref name="edgeAlongTravel"/>. The arrow is capped at
    /// 44x22 and anchored 117 px before the edge (just upstream of its
    /// signal face), clamped into the free interval between the
    /// previous crosswalk and its own face. Only a truly short block
    /// (free interval under 24 px, e.g. the 110 px gap in 3x3) gets a
    /// compact chevron, placed to avoid both crosswalks if possible.
    /// </summary>
    private static ApproachMarking MakeMarking(
        string intersectionId,
        ApproachDirection direction,
        Vector2 laneCentre,
        float edgeAlongTravel,
        float prevEdgeAlongTravel,
        bool prevIsMapEdge,
        (float X0, float Y0, float X1, float Y1) stopLine,
        (float X0, float Y0, float X1, float Y1) crosswalk)
    {
        // Free interval: after the previous crosswalk (or unbounded
        // extension road at the map edge) and before the signal face.
        float freeStart = prevIsMapEdge
            ? edgeAlongTravel - 400f
            : prevEdgeAlongTravel + ApproachGeometry.CrosswalkFar + 2f;
        float freeEnd = edgeAlongTravel
            - ApproachGeometry.FaceCentreBeforeEdge
            - ApproachGeometry.FaceThickness * 0.5f - 5f;
        float freeLength = freeEnd - freeStart;

        float arrowCentreAlong;
        float arrowLength;
        bool compact;
        if (freeLength >= 24f)
        {
            arrowLength = MathF.Min(ApproachGeometry.ArrowMaxLength, freeLength - 4f);
            float anchored = edgeAlongTravel - ApproachGeometry.ArrowCentreBeforeEdge;
            arrowCentreAlong = Math.Clamp(
                anchored,
                freeStart + arrowLength * 0.5f + 2f,
                freeEnd - arrowLength * 0.5f);
            compact = false;
        }
        else
        {
            arrowLength = 18f;
            compact = true;
            arrowCentreAlong = BestChevronCentre(edgeAlongTravel, prevEdgeAlongTravel);
        }

        float arrowWidth = compact
            ? 20f
            : Math.Clamp(arrowLength * 0.5f, 14f, ApproachGeometry.ArrowMaxWidth);
        Vector2 centre = direction switch
        {
            ApproachDirection.Eastbound => new Vector2(arrowCentreAlong, laneCentre.Y),
            ApproachDirection.Westbound => new Vector2(-arrowCentreAlong, laneCentre.Y),
            ApproachDirection.Southbound => new Vector2(laneCentre.X, arrowCentreAlong),
            _ => new Vector2(laneCentre.X, -arrowCentreAlong)
        };

        return new ApproachMarking(
            intersectionId, direction, laneCentre with
            {
                X = direction is ApproachDirection.Eastbound or ApproachDirection.Westbound
                    ? centre.X : laneCentre.X,
                Y = direction is ApproachDirection.Southbound or ApproachDirection.Northbound
                    ? centre.Y : laneCentre.Y
            },
            centre, arrowLength, arrowWidth, compact, stopLine, crosswalk);
    }

    private static float BestChevronCentre(float edge, float prevEdge)
    {
        // Obstacles in travel coordinates, weighted: crosswalks matter
        // most (never paint the chevron on one if a gap exists), then
        // the signal faces and stop lines at both ends of the segment.
        (float A, float B, float Weight)[] obstacles =
        {
            (prevEdge + ApproachGeometry.CrosswalkNear,
             prevEdge + ApproachGeometry.CrosswalkFar, 10f),
            (edge - ApproachGeometry.CrosswalkFar,
             edge - ApproachGeometry.CrosswalkNear, 10f),
            (prevEdge + ApproachGeometry.FaceCentreBeforeEdge - ApproachGeometry.FaceThickness * 0.5f,
             prevEdge + ApproachGeometry.FaceCentreBeforeEdge + ApproachGeometry.FaceThickness * 0.5f, 1f),
            (edge - ApproachGeometry.FaceCentreBeforeEdge - ApproachGeometry.FaceThickness * 0.5f,
             edge - ApproachGeometry.FaceCentreBeforeEdge + ApproachGeometry.FaceThickness * 0.5f, 1f),
            (edge - ApproachGeometry.StopLineFar, edge - ApproachGeometry.StopLineNear, 2f),
            (edge, edge + RoadWidth, 10f)
        };

        float best = (prevEdge + edge) * 0.5f;
        float bestScore = float.MaxValue;
        for (float c = prevEdge + 12f; c <= edge - 12f; c += 2f)
        {
            float score = 0f;
            foreach (var (a, b, weight) in obstacles)
            {
                float overlap = MathF.Min(c + 9f, b) - MathF.Max(c - 9f, a);
                if (overlap > 0f) score += overlap * weight;
            }
            score += MathF.Abs(c - (prevEdge + edge) * 0.5f) * 0.01f;
            if (score < bestScore)
            {
                bestScore = score;
                best = c;
            }
        }
        return best;
    }

    private void AddArrow(ApproachMarking marking)
    {
        Vector2 direction = marking.Direction switch
        {
            ApproachDirection.Eastbound => Vector2.UnitX,
            ApproachDirection.Westbound => -Vector2.UnitX,
            ApproachDirection.Southbound => Vector2.UnitY,
            _ => -Vector2.UnitY
        };
        Vector2 side = new(-direction.Y, direction.X);
        Vector2 centre = marking.ArrowCentre;
        float halfLength = marking.ArrowLength * 0.5f;
        float halfWidth = marking.ArrowWidth * 0.5f;
        float shaftHalf = halfWidth * 0.36f;
        float headBase = halfLength * 0.25f;

        Vector2 Point(float along, float across) =>
            centre + direction * along + side * across;

        // Dark outline first (slightly larger), then the softened white
        // arrow, so even a compact chevron stays readable.
        foreach ((float grow, Color4 colour) in new[]
                 { (2f, Palette.Road), (0f, Palette.Line) })
        {
            float hl = halfLength + grow;
            float hw = halfWidth + grow;
            float sh = shaftHalf + grow;
            float hb = headBase;
            Static.AddTriangle(Point(-hl, -sh), Point(hb, -sh), Point(hb, sh), colour);
            Static.AddTriangle(Point(-hl, -sh), Point(hb, sh), Point(-hl, sh), colour);
            Static.AddTriangle(Point(hb, -hw), Point(hl, 0f), Point(hb, hw), colour);
        }
    }

    private void AddRoundedCorners(Intersection intersection)
    {
        float xa = intersection.VerticalRoad.X0;
        float xb = intersection.VerticalRoad.X1;
        float ya = intersection.HorizontalRoad.Y0;
        float yb = intersection.HorizontalRoad.Y1;

        AddRoundedCorner(new Vector2(xa, ya), -1f, -1f);
        AddRoundedCorner(new Vector2(xb, ya), 1f, -1f);
        AddRoundedCorner(new Vector2(xa, yb), -1f, 1f);
        AddRoundedCorner(new Vector2(xb, yb), 1f, 1f);
    }

    private void AddRoundedCorner(Vector2 corner, float signX, float signY)
    {
        RoundedCornerCount++;
        const float radius = 26f;
        const int segments = 8;
        Vector2 ArcPoint(int i)
        {
            float t = i / (float)segments * MathF.PI * 0.5f;
            return corner + new Vector2(
                signX * radius * (1f - MathF.Cos(t)),
                signY * radius * (1f - MathF.Sin(t)));
        }

        for (int i = 0; i < segments; i++)
        {
            Static.AddTriangle(corner, ArcPoint(i), ArcPoint(i + 1), Palette.Road);
            // Curb arc stroke: Bresenham points joined as true GL Lines.
            var arcPoints = RasterAlgorithms.BresenhamLine(
                (int)Math.Round(ArcPoint(i).X), (int)Math.Round(ArcPoint(i).Y),
                (int)Math.Round(ArcPoint(i + 1).X), (int)Math.Round(ArcPoint(i + 1).Y));
            for (int j = 0; j + 1 < arcPoints.Count; j++)
                StaticLines.AddSegment(
                    new Vector2(arcPoints[j].X, arcPoints[j].Y),
                    new Vector2(arcPoints[j + 1].X, arcPoints[j + 1].Y),
                    Palette.Curb);
        }
    }

    private void AddStopLine(ApproachMarking marking)
    {
        var (x0, y0, x1, y1) = marking.StopLine;
        Static.AddRect(x0, y0, x1, y1, Palette.Line);
    }

    /// <summary>
    /// Continental crosswalk bars drawn from the marking record: bars
    /// run parallel to travel across the record rect, with no
    /// transverse frame lines (removed in Layer 07; the frame fought
    /// the stop line and edge lines at this scale).
    /// </summary>
    private void AddCrosswalk(ApproachMarking marking)
    {
        var (x0, y0, x1, y1) = marking.Crosswalk;
        bool horizontalTravel = marking.Direction
            is ApproachDirection.Eastbound or ApproachDirection.Westbound;

        for (int i = -2; i <= 2; i++)
        {
            float offset = i * 26f;
            if (horizontalTravel)
            {
                float cy = (y0 + y1) * 0.5f + offset;
                Static.AddRect(x0, cy - 6f, x1, cy + 6f, Palette.Line);
            }
            else
            {
                float cx = (x0 + x1) * 0.5f + offset;
                Static.AddRect(cx - 6f, y0, cx + 6f, y1, Palette.Line);
            }
        }
    }
}

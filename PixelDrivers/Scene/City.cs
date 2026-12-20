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
    bool HasRoofDetail, bool ReflectRoof)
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
    public int SidewalkJointCount { get; private set; }

    /// <summary>One generated marking set per approach; count is always 4 x intersections.</summary>
    public List<ApproachMarking> ApproachMarkings { get; } = new();

    /// <summary>Building footprints, exposed so tests can prove none overlaps a road.</summary>
    public List<(float X0, float Y0, float X1, float Y1)> BuildingRects { get; } = new();

    public int RoundedCornerCount { get; private set; }
    public int CentreLineSegmentCount { get; private set; }
    public int EdgeLineSegmentCount { get; private set; }
    public int CurbSegmentCount { get; private set; }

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
        AddBuildings(blocks);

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
                float intendedW = random.Next(96, 126);
                float intendedH = random.Next(80, 106);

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

                AddBuilding(centreX - w * 0.5f, centreY - h * 0.5f, w, h, random, (col + row) % 2 == 0);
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

    private void AddBuilding(float x, float y, float w, float h, Random random, bool reflectRoof)
    {
        Color4 colour = Palette.Buildings[random.Next(Palette.Buildings.Length)];
        BuildingRects.Add((x, y, x + w, y + h));
        Buildings.AddRect(x, y, x + w, y + h, colour);
        // Building outlines are lecture Bresenham lines (thick-stamped).
        Buildings.DrawLineBresenham(new Vector2(x, y), new Vector2(x + w, y), 3f, Palette.Curb);
        Buildings.DrawLineBresenham(new Vector2(x + w, y), new Vector2(x + w, y + h), 3f, Palette.Curb);
        Buildings.DrawLineBresenham(new Vector2(x + w, y + h), new Vector2(x, y + h), 3f, Palette.Curb);
        Buildings.DrawLineBresenham(new Vector2(x, y + h), new Vector2(x, y), 3f, Palette.Curb);

        // Roof plant is a shared asymmetric mesh instanced per building;
        // alternate buildings reflect it (see MainWindow/Transforms).
        bool hasRoof = random.NextDouble() < 0.62;
        // Consume the same random values the old CPU-placed roof used,
        // so seeded colours/sizes elsewhere do not shift.
        _ = random.NextDouble(); _ = random.NextDouble();
        _ = random.NextDouble(); _ = random.NextDouble();
        BuildingInstances.Add(new BuildingInstance(
            x, y, x + w, y + h, hasRoof, reflectRoof));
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

using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>
/// Builds the static city from configurable road lists.
/// Every horizontal/vertical road pair creates one intersection.
///
/// Road markings follow MUTCD Part 3 conventions adapted to the
/// top-down scale: a double solid yellow centre line separates opposing
/// traffic (with a dotted yellow extension through the intersection
/// box), solid white edge lines stop across intersecting approaches and
/// crosswalks, stop lines sit before the crosswalk, crosswalks are
/// high-visibility continental bars with transverse boundaries, and a
/// white straight-ahead arrow marks EVERY approach lane: full-size
/// where the block allows, scaled down, and finally a compact chevron
/// on very short blocks, so adding roads can never silently drop an
/// arrow (Wenza consistency rule, D-35). There is deliberately no
/// painted intersection box or crosshatching: MUTCD guidance uses
/// dotted extensions for guidance, and a full box would imply a
/// keep-clear zone the simulation does not model. Sources:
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
/// arrow, stop line, and crosswalk; the self-test counts them.
/// Rects are (X0, Y0, X1, Y1) in world coordinates.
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

    /// <summary>One generated marking set per approach; count is always 4 x intersections.</summary>
    public List<ApproachMarking> ApproachMarkings { get; } = new();

    /// <summary>Building footprints, exposed so tests can prove none overlaps a road.</summary>
    public List<(float X0, float Y0, float X1, float Y1)> BuildingRects { get; } = new();

    public int RoundedCornerCount { get; private set; }
    public int CentreLineSegmentCount { get; private set; }
    public int EdgeLineSegmentCount { get; private set; }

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

        // Rounded curb corners: asphalt extends into the corner along a
        // quarter arc, as at a real intersection, instead of meeting the
        // sidewalk at a sharp square corner.
        foreach (Intersection intersection in Intersections)
            AddRoundedCorners(intersection);

        BuildApproachMarkings();
        AddRoadMarkings();

        foreach (Intersection intersection in Intersections)
        {
            AddStopLines(intersection);
            AddCrossings(
                intersection.VerticalRoad.X0,
                intersection.VerticalRoad.X1,
                intersection.HorizontalRoad.Y0,
                intersection.HorizontalRoad.Y1);
        }

        // Arrows last among static markings so a compact chevron on a
        // very short block stays readable over crosswalk bars.
        foreach (ApproachMarking marking in ApproachMarkings)
            AddArrow(marking);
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
                BuildingRects.Add((bx, by, bx + w, by + h));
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

    /// <summary>
    /// MUTCD-style markings: double solid yellow centre lines with dotted
    /// extensions through each box, white edge lines discontinued across
    /// intersecting approaches/crosswalks, and approach direction arrows
    /// where block length allows.
    /// </summary>
    private void AddRoadMarkings()
    {
        foreach (var (y0, y1) in _horizontalRoads)
        {
            float centre = (y0 + y1) * 0.5f;

            // Double solid yellow centre line, ending at each stop line.
            var centreExclusions = _verticalRoads
                .Select(road => (road.X0 - 82f, road.X1 + 82f)).ToList();
            foreach (var (a, b) in SubtractIntervals(0f, Width, centreExclusions))
            {
                CentreLineSegmentCount++;
                Static.AddRect(a, centre - 7f, b, centre - 3f, Palette.CenterLine);
                Static.AddRect(a, centre + 3f, b, centre + 7f, Palette.CenterLine);
            }

            // Dotted yellow centre-line extension through each box only
            // (never through the crosswalks).
            foreach (var (x0, x1) in _verticalRoads)
                AddDottedLine(x0 + 8f, centre, x1 - 8f, centre, Palette.CenterLine);

            // Solid white edge lines, discontinued across the crossing
            // road and its crosswalks.
            var edgeExclusions = _verticalRoads
                .Select(road => (road.X0 - 68f, road.X1 + 68f)).ToList();
            foreach (var (a, b) in SubtractIntervals(0f, Width, edgeExclusions))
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
                .Select(road => (road.Y0 - 82f, road.Y1 + 82f)).ToList();
            foreach (var (a, b) in SubtractIntervals(0f, Height, centreExclusions))
            {
                CentreLineSegmentCount++;
                Static.AddRect(centre - 7f, a, centre - 3f, b, Palette.CenterLine);
                Static.AddRect(centre + 3f, a, centre + 7f, b, Palette.CenterLine);
            }

            foreach (var (y0, y1) in _horizontalRoads)
                AddDottedLine(centre, y0 + 8f, centre, y1 - 8f, Palette.CenterLine);

            var edgeExclusions = _horizontalRoads
                .Select(road => (road.Y0 - 68f, road.Y1 + 68f)).ToList();
            foreach (var (a, b) in SubtractIntervals(0f, Height, edgeExclusions))
            {
                EdgeLineSegmentCount++;
                Static.AddRect(x0 + 8f, a, x0 + 13f, b, Palette.Line);
                Static.AddRect(x1 - 13f, a, x1 - 8f, b, Palette.Line);
            }
        }

    }

    private void AddDottedLine(float x0, float y0, float x1, float y1, Color4 colour)
    {
        var from = new Vector2(x0, y0);
        var to = new Vector2(x1, y1);
        float length = Vector2.Distance(from, to);
        if (length <= 0f) return;
        Vector2 direction = (to - from) / length;
        for (float d = 0f; d < length; d += 26f)
        {
            float end = MathF.Min(d + 14f, length);
            Static.AddLine(from + direction * d, from + direction * end, 4f, colour);
        }
    }

    /// <summary>Intervals of [start, end] left after removing exclusions.</summary>
    private static List<(float Start, float End)> SubtractIntervals(
        float start, float end, List<(float Start, float End)> exclusions)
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
        return result.Where(interval => interval.Item2 - interval.Item1 > 4f).ToList();
    }

    /// <summary>
    /// Generates one marking set for EVERY approach of EVERY
    /// intersection, purely from the configured road lists. This is the
    /// consistency rule (D-35): adding a road adds intersections, and
    /// each new approach automatically gets an arrow, stop line, and
    /// crosswalk. Nothing is layout-specific and nothing is silently
    /// omitted; the self-test asserts 4 sets per intersection.
    ///
    /// Arrow sizing adapts to the free block length upstream of the
    /// signal gantry: full 56 px arrow, scaled down to 28 px, and on
    /// very short blocks (under ~190 px between intersection edges,
    /// e.g. the 110 px vertical gap in 3x3) a compact 20 px chevron
    /// placed at the least-cluttered spot in its own lane. Minimum
    /// tested spacing is that 110 px gap; closer roads need a new
    /// readability test, not silent omission.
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

            // Previous intersection far edge along each travel direction
            // (or the map edge when this is the first intersection).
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

            ApproachMarkings.Add(MakeMarking(
                intersection.Id, ApproachDirection.Eastbound,
                laneCentre: new Vector2(0f, cy + 35f),
                edgeAlongTravel: xa, prevEdgeAlongTravel: westPrev,
                stopLine: (xa - 82f, cy + 4f, xa - 74f, yb - 4f),
                crosswalk: (xa - 68f, ya + 6f, xa - 22f, yb - 6f)));
            ApproachMarkings.Add(MakeMarking(
                intersection.Id, ApproachDirection.Westbound,
                laneCentre: new Vector2(0f, cy - 35f),
                edgeAlongTravel: -xb, prevEdgeAlongTravel: -eastPrev,
                stopLine: (xb + 74f, ya + 4f, xb + 82f, cy - 4f),
                crosswalk: (xb + 22f, ya + 6f, xb + 68f, yb - 6f)));
            ApproachMarkings.Add(MakeMarking(
                intersection.Id, ApproachDirection.Southbound,
                laneCentre: new Vector2(cx - 35f, 0f),
                edgeAlongTravel: ya, prevEdgeAlongTravel: northPrev,
                stopLine: (xa + 4f, ya - 82f, cx - 4f, ya - 74f),
                crosswalk: (xa + 6f, ya - 68f, xb - 6f, ya - 22f)));
            ApproachMarkings.Add(MakeMarking(
                intersection.Id, ApproachDirection.Northbound,
                laneCentre: new Vector2(cx + 35f, 0f),
                edgeAlongTravel: -yb, prevEdgeAlongTravel: -southPrev,
                stopLine: (cx + 4f, yb + 74f, xb - 4f, yb + 82f),
                crosswalk: (xa + 6f, yb + 22f, xb - 6f, yb + 68f)));
        }
    }

    /// <summary>
    /// Places one approach arrow in travel coordinates: s increases in
    /// the direction of travel, the intersection edge is at
    /// <paramref name="edgeAlongTravel"/>, the previous intersection's
    /// far edge (or map edge) at <paramref name="prevEdgeAlongTravel"/>.
    /// Preferred free interval is after the previous crosswalk
    /// (prev + 76) and before this approach's signal gantry
    /// (edge - 116). If that interval is too short, a compact chevron
    /// is placed at the candidate position with the least overlap
    /// against crosswalks, the gantry, and the intersection box.
    /// </summary>
    private static ApproachMarking MakeMarking(
        string intersectionId,
        ApproachDirection direction,
        Vector2 laneCentre,
        float edgeAlongTravel,
        float prevEdgeAlongTravel,
        (float X0, float Y0, float X1, float Y1) stopLine,
        (float X0, float Y0, float X1, float Y1) crosswalk)
    {
        float freeStart = prevEdgeAlongTravel + 76f;
        float freeEnd = edgeAlongTravel - 116f;
        float freeLength = freeEnd - freeStart;

        float arrowCentreAlong;
        float arrowLength;
        bool compact;
        if (freeLength >= 32f)
        {
            arrowLength = MathF.Min(56f, freeLength - 8f);
            arrowCentreAlong = (freeStart + freeEnd) * 0.5f;
            compact = false;
        }
        else
        {
            arrowLength = 20f;
            compact = true;
            arrowCentreAlong = BestChevronCentre(edgeAlongTravel, prevEdgeAlongTravel);
        }

        float arrowWidth = compact ? 24f : MathF.Max(22f, arrowLength * 0.5f);
        Vector2 centre = direction switch
        {
            ApproachDirection.Eastbound => new Vector2(arrowCentreAlong, laneCentre.Y),
            ApproachDirection.Westbound => new Vector2(-arrowCentreAlong, laneCentre.Y),
            ApproachDirection.Southbound => new Vector2(laneCentre.X, arrowCentreAlong),
            _ => new Vector2(laneCentre.X, -arrowCentreAlong)
        };
        Vector2 lane = direction switch
        {
            ApproachDirection.Eastbound => new Vector2(centre.X, laneCentre.Y),
            ApproachDirection.Westbound => new Vector2(centre.X, laneCentre.Y),
            ApproachDirection.Southbound => new Vector2(laneCentre.X, centre.Y),
            _ => new Vector2(laneCentre.X, centre.Y)
        };

        return new ApproachMarking(
            intersectionId, direction, lane, centre,
            arrowLength, arrowWidth, compact, stopLine, crosswalk);
    }

    private static float BestChevronCentre(float edge, float prevEdge)
    {
        // Obstacle intervals in travel coordinates: previous crosswalk,
        // own gantry (94 +/- 17 before the edge), own stop line and
        // crosswalk, and the intersection box itself.
        (float A, float B)[] obstacles =
        {
            (prevEdge + 22f, prevEdge + 68f),
            (edge - 111f, edge - 77f),
            (edge - 82f, edge - 22f),
            (edge, edge + 140f)
        };

        float best = (prevEdge + edge) * 0.5f;
        float bestScore = float.MaxValue;
        for (float c = prevEdge + 14f; c <= edge - 14f; c += 4f)
        {
            float score = 0f;
            foreach (var (a, b) in obstacles)
            {
                float overlap = MathF.Min(c + 10f, b) - MathF.Max(c - 10f, a);
                if (overlap > 0f) score += overlap;
            }
            // Prefer positions a driver reads before the gantry.
            score += MathF.Abs(c - (edge - 140f)) * 0.02f;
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

        // Dark outline first (slightly larger), then the white arrow,
        // so even a compact chevron over crosswalk bars stays readable.
        foreach ((float grow, Color4 colour) in new[]
                 { (2.5f, Palette.Road), (0f, Palette.Line) })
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
            Static.AddLine(ArcPoint(i), ArcPoint(i + 1), 3f, Palette.Curb);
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

        // Transverse boundary lines closing each continental crosswalk
        // (ladder style), so the crossing area reads as one marked zone.
        Static.AddRect(xa + 6f, ya - 68f, xb - 6f, ya - 64f, Palette.Line);
        Static.AddRect(xa + 6f, ya - 26f, xb - 6f, ya - 22f, Palette.Line);
        Static.AddRect(xa + 6f, yb + 22f, xb - 6f, yb + 26f, Palette.Line);
        Static.AddRect(xa + 6f, yb + 64f, xb - 6f, yb + 68f, Palette.Line);
        Static.AddRect(xa - 68f, ya + 6f, xa - 64f, yb - 6f, Palette.Line);
        Static.AddRect(xa - 26f, ya + 6f, xa - 22f, yb - 6f, Palette.Line);
        Static.AddRect(xb + 22f, ya + 6f, xb + 26f, yb - 6f, Palette.Line);
        Static.AddRect(xb + 64f, ya + 6f, xb + 68f, yb - 6f, Palette.Line);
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

using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>
/// Layer 12 pedestrians, enhanced after Wenza's review: the city is
/// populated by people running errands, not by one figure per crosswalk
/// waiting to cross and stop. A deterministic sidewalk graph is built
/// from the configured road lists alone:
///
///   * corner nodes on the sidewalk square at every intersection,
///   * crosswalk endpoint nodes from the generated ApproachMarkings
///     (the same records that are drawn), joined by crossing edges,
///   * errand nodes (shop/home/park entrances) along every sidewalk
///     segment between intersections and the core edges.
///
/// Each pedestrian spawns at an errand node, routes (Dijkstra) along
/// sidewalks to another errand node — possibly in another block —
/// pauses there briefly as if doing the errand, then picks a new
/// destination, so city life is continuous. Roads are crossed only on
/// crossing edges, i.e. only at generated crosswalks, and only under
/// the original safe-start rule: the remaining parallel green must
/// cover the full 164 px crossing plus a 1 s margin, so the 6 s green
/// is unchanged (slowest 48 px/s crossing takes 3.42 s; T forced
/// mid-crossing still clears through yellow 2 s + all-red 3 s). A
/// crossing also waits for a clear car corridor and a clear exit, and
/// at most two pedestrians cross per intersection at once.
///
/// Separation is a hard rule, not just steering: pedestrians move one
/// at a time in a fixed priority order (crossers first) and a step is
/// accepted only if it keeps at least <see cref="MinSeparation"/> px
/// from every other pedestrian, stays in the walkable corridor of the
/// current sidewalk/crossing segment, and never enters a building or
/// a road outside its crosswalk band. Steering (repulsion plus a
/// right-hand bias when meeting head-on, right-hand walking lanes on
/// every segment) finds a way around; if no candidate step is safe
/// the pedestrian simply waits, so nobody ever bumps into anybody.
/// Waiting for a crossing happens at a lane-offset gate point, and
/// followers queue behind it at the same safe distance instead of
/// stacking on one spot. Everything is deterministic: fixed seeds,
/// fixed order, reset rebuilds the identical population.
/// </summary>
public sealed class Pedestrian
{
    /// <summary>Hard minimum centre-to-centre distance between people.</summary>
    public const float MinSeparation = 18f;

    /// <summary>One second of parallel green must remain after crossing.</summary>
    public const float SafetyMarginSeconds = 1f;

    /// <summary>Sidewalk-to-sidewalk crossing distance (140 px road
    /// plus 12 px of sidewalk at each end), as in the first Layer 12.</summary>
    public const float CrossingDistancePx = 164f;

    internal enum State
    {
        Walking,
        WaitingToCross,
        Crossing,
        ErrandPause
    }

    private readonly int _colourIndex;
    private readonly float _figureScale;
    private float _stepPhase;
    private Vector2 _facing = new(1f, 0f);

    internal Pedestrian(
        Vector2 position, float speed, int colourIndex, float figureScale)
    {
        Position = position;
        Speed = speed;
        _colourIndex = colourIndex;
        _figureScale = figureScale;
    }

    public float Speed { get; }
    public Vector2 Position { get; private set; }
    public Vector2 Facing => _facing;
    public int ArrivedCount { get; internal set; }
    public float DistanceTravelled { get; internal set; }

    internal State CurrentState { get; set; } = State.Walking;
    internal bool IsCrossing => CurrentState == State.Crossing;
    internal bool IsWaitingToCross => CurrentState == State.WaitingToCross;
    internal bool IsPausedAtErrand => CurrentState == State.ErrandPause;

    /// <summary>Crossing edge being used or waited for, if any.</summary>
    internal PedestrianSystem.Edge? ActiveCrossing { get; set; }

    /// <summary>Intersection of the active crossing, else empty. The
    /// self-test groups by this to cap simultaneous crossings.</summary>
    public string IntersectionId =>
        IsCrossing ? ActiveCrossing?.Intersection?.Id ?? "" : "";

    public float CrossingDistance => CrossingDistancePx;

    /// <summary>True while the body is over the carriageway itself.</summary>
    public bool IsInRoad
    {
        get
        {
            if (!IsCrossing || ActiveCrossing?.Intersection is not { } crossing)
                return false;
            return ActiveCrossing.WalksEastWest
                ? Position.X > crossing.VerticalRoad.X0 &&
                  Position.X < crossing.VerticalRoad.X1
                : Position.Y > crossing.HorizontalRoad.Y0 &&
                  Position.Y < crossing.HorizontalRoad.Y1;
        }
    }

    /// <summary>True while cars crossing this pedestrian's path have green.</summary>
    public bool ConflictingGreen
    {
        get
        {
            if (ActiveCrossing?.Intersection is not { } crossing)
                return false;
            return ActiveCrossing.WalksEastWest
                ? crossing.Signals.NorthSouthGreen
                : crossing.Signals.EastWestGreen;
        }
    }

    /// <summary>
    /// Pure start rule, exercised directly by the self-test: start only
    /// if the remaining parallel green covers the full crossing plus
    /// the safety margin.
    /// </summary>
    public static bool CanStartCrossing(
        float parallelGreenRemaining, float speed, float crossingDistance) =>
        speed > 0f &&
        parallelGreenRemaining >= crossingDistance / speed + SafetyMarginSeconds;

    internal void MoveTo(Vector2 position, Vector2 facing)
    {
        float moved = Vector2.Distance(Position, position);
        if (moved > 0.001f)
        {
            DistanceTravelled += moved;
            _stepPhase += moved / 15f;
            if (facing.LengthSquared > 0.001f)
                _facing = Vector2.Normalize(facing);
        }
        Position = position;
    }

    internal void Face(Vector2 facing)
    {
        if (facing.LengthSquared > 0.001f)
            _facing = Vector2.Normalize(facing);
    }

    /// <summary>
    /// Primitive top-down figure: offset shadow, alternating legs and
    /// swinging arms (Bresenham strokes), rounded body, midpoint-circle
    /// head with hair, plus a deterministic hat or shopping bag on some
    /// figures so the crowd does not read as clones. No textures.
    /// Rebuilt each frame, so leg swing follows the simulation step
    /// phase and freezes under Pause. Slightly smaller than the first
    /// Layer 12 figure so two people can pass on a 26 px sidewalk
    /// while keeping the 20 px safe distance.
    /// </summary>
    internal void AddToBatch(ShapeBatch batch)
    {
        float s = _figureScale;
        Vector2 forward = Facing;
        Vector2 side = new(-forward.Y, forward.X);
        Vector2 centre = Position;
        Color4 clothing = Palette.PedestrianClothing[
            _colourIndex % Palette.PedestrianClothing.Length];
        Color4 skin = Palette.PedestrianSkin[
            _colourIndex % Palette.PedestrianSkin.Length];
        Color4 hair = Palette.PedestrianHair[
            _colourIndex % Palette.PedestrianHair.Length];

        Vector2 Point(float along, float across) =>
            centre + forward * (along * s) + side * (across * s);

        // Soft offset shadow, same fixed sun direction as the cars.
        batch.DrawCircleMidpoint(centre + new Vector2(4f, 5f) * s, 11f * s,
            Palette.CastShadow);

        bool moving = CurrentState is State.Walking or State.Crossing;
        float swing = moving ? MathF.Sin(_stepPhase * MathF.PI) * 7f : 0f;

        // Legs: hip to alternating feet.
        batch.DrawLineBresenham(Point(-2f, -5f), Point(-11f + swing, -5.5f),
            5f * s, Palette.PedestrianTrousers);
        batch.DrawLineBresenham(Point(-2f, 5f), Point(-11f - swing, 5.5f),
            5f * s, Palette.PedestrianTrousers);
        batch.DrawCircleMidpoint(Point(-11f + swing, -5.5f), 3.2f * s, Palette.Wheel);
        batch.DrawCircleMidpoint(Point(-11f - swing, 5.5f), 3.2f * s, Palette.Wheel);

        // Arms swing opposite to the same-side leg.
        batch.DrawLineBresenham(Point(3f, -9.5f), Point(1f - swing * 0.8f, -13f),
            4.6f * s, clothing);
        batch.DrawLineBresenham(Point(3f, 9.5f), Point(1f + swing * 0.8f, 13f),
            4.6f * s, clothing);
        batch.DrawCircleMidpoint(Point(1f - swing * 0.8f, -13f), 2.7f * s, skin);
        batch.DrawCircleMidpoint(Point(1f + swing * 0.8f, 13f), 2.7f * s, skin);

        // Shopping bag on every third figure, held on the right side.
        if (_colourIndex % 3 == 1)
        {
            Vector2 bag = Point(-1f + swing * 0.8f, 15.5f);
            batch.AddRoundedRect(bag.X - 4f * s, bag.Y - 4f * s,
                bag.X + 4f * s, bag.Y + 4f * s, 1.5f * s, Palette.Line);
        }

        // Body: dark outline, then clothing. Axis-aligned because
        // walking is axis-aligned; shoulders across the facing axis.
        float bodyAlong = 8.5f * s;
        float bodyAcross = 11f * s;
        Vector2 min = new(
            centre.X - (Math.Abs(forward.X) > 0.5f ? bodyAlong : bodyAcross),
            centre.Y - (Math.Abs(forward.X) > 0.5f ? bodyAcross : bodyAlong));
        Vector2 max = new(
            centre.X + (Math.Abs(forward.X) > 0.5f ? bodyAlong : bodyAcross),
            centre.Y + (Math.Abs(forward.X) > 0.5f ? bodyAcross : bodyAlong));
        batch.AddRoundedRect(min.X - 1.3f, min.Y - 1.3f,
            max.X + 1.3f, max.Y + 1.3f, 5f * s, Palette.CarOutline);
        batch.AddRoundedRect(min.X, min.Y, max.X, max.Y, 4f * s, clothing);

        // Head ahead of the shoulders, hair on the back half; a cap
        // brim on every fourth figure.
        batch.DrawCircleMidpoint(Point(3.5f, 0f), 6.8f * s, skin,
            Palette.CarOutline, 1.3f);
        batch.DrawCircleMidpoint(Point(1.2f, 0f), 4.8f * s, hair);
        if (_colourIndex % 4 == 2)
            batch.DrawCircleMidpoint(Point(5.5f, 0f), 4.2f * s, clothing);
    }
}

/// <summary>
/// Owns the pedestrian population for the configured city: builds the
/// sidewalk/errand graph from the road lists, routes people between
/// errands, enforces crossing safety and personal separation, and is
/// updated with the same scaled deltaTime as cars and signals, so
/// Pause freezes pedestrians and +/- speeds them exactly like traffic.
/// </summary>
public sealed class PedestrianSystem
{
    /// <summary>Hard cap on simultaneous crossings per intersection.</summary>
    /// <summary>Upper bound anywhere; dense layouts use one at a
    /// time per intersection (see constructor).</summary>
    public const int MaxCrossingPerIntersection = 2;
    private readonly int _maxCrossingHere;

    private const float SidewalkLaneOffset = 7f;
    private const float CrossingLaneOffset = 10.5f;
    private const float CorridorHalfWidth = 11f;
    private const float CornerApronRadius = 36f;

    private static readonly float[] Speeds = { 48f, 56f, 64f };
    private static readonly float[] FigureScales = { 0.68f, 0.74f, 0.80f };

    internal sealed class Node
    {
        public required Vector2 Pos;
        public bool IsErrand;
        public Vector2 ErrandFacing;
        public List<Edge> Edges { get; } = new();
    }

    internal sealed class Edge
    {
        public required Node From;
        public required Node To;
        public bool IsCrossing;
        public Intersection? Intersection;
        public ApproachMarking? Marking;
        public bool WalksEastWest;
        public float Length => Vector2.Distance(From.Pos, To.Pos);
    }

    private sealed class Agent
    {
        public required Pedestrian Ped;
        public required Random Rng;
        public Node CurrentNode = null!;
        public Node Destination = null!;
        public List<Edge> Route = new();
        public int RouteIndex;
        public float PauseRemaining;
        public Vector2 DesiredVelocity;
        public int LastStep;
        public List<Agent> Neighbours { get; } = new();
        public float StuckTime;
        public Vector2 StuckCheckPos;
        public bool NeedsClear;
        public bool ExitingCrossing;
    }

    private readonly City _city;
    private readonly List<Node> _nodes = new();
    private readonly List<Node> _errands = new();
    private readonly List<Agent> _agents = new();
    private readonly List<Pedestrian> _pedestrians = new();
    private int _stepCount;

    public PedestrianSystem(City city)
    {
        _city = city;
        // One crosser at a time per intersection in multi-intersection
        // layouts: with several corners feeding each other, two
        // simultaneous crossers can seal each other's exits. The
        // single-intersection city has room for two.
        _maxCrossingHere = city.Intersections.Count <= 1 ? 2 : 1;
        CrosswalkCount = city.ApproachMarkings.Count;
        BuildGraph();
        BuildPopulation();
    }

    public IReadOnlyList<Pedestrian> Pedestrians => _pedestrians;

    /// <summary>Crosswalks generated from the road lists (4 per intersection).</summary>
    public int CrosswalkCount { get; }

    /// <summary>Errand entrances on the sidewalk graph.</summary>
    public int ErrandCount => _errands.Count;

    public int StartedCrossings { get; private set; }
    public int CompletedCrossings { get; private set; }

    /// <summary>Errands completed (destination reached) since reset.</summary>
    public int Arrivals { get; private set; }

    /// <summary>
    /// Population rule: more people than the first Layer 12 (which had
    /// 4 per intersection), scaled by intersection count and capped so
    /// the densest tested layout stays readable and uncrowded.
    /// 1x1:16, 2x2:28, 3x2:36, 4x2:40, 3x3:40.
    /// </summary>
    public static int CountForIntersections(int intersections) =>
        Math.Clamp(12 + 4 * intersections, 16, 40);

    // ------------------------------------------------------------------
    // Graph construction
    // ------------------------------------------------------------------

    private Node AddNode(Vector2 pos, bool isErrand = false,
        Vector2 errandFacing = default)
    {
        foreach (Node existing in _nodes)
        {
            if (Vector2.Distance(existing.Pos, pos) < 1f)
            {
                if (isErrand && !existing.IsErrand)
                {
                    existing.IsErrand = true;
                    existing.ErrandFacing = errandFacing;
                    _errands.Add(existing);
                }
                return existing;
            }
        }
        var node = new Node
        {
            Pos = pos,
            IsErrand = isErrand,
            ErrandFacing = errandFacing
        };
        _nodes.Add(node);
        if (isErrand)
            _errands.Add(node);
        return node;
    }

    private static void Connect(Node a, Node b, bool isCrossing = false,
        Intersection? intersection = null, ApproachMarking? marking = null,
        bool walksEastWest = false)
    {
        if (a == b)
            return;
        if (a.Edges.Any(edge => edge.To == b && edge.IsCrossing == isCrossing))
            return;
        a.Edges.Add(new Edge
        {
            From = a, To = b, IsCrossing = isCrossing,
            Intersection = intersection, Marking = marking,
            WalksEastWest = walksEastWest
        });
        b.Edges.Add(new Edge
        {
            From = b, To = a, IsCrossing = isCrossing,
            Intersection = intersection, Marking = marking,
            WalksEastWest = walksEastWest
        });
    }

    private void BuildGraph()
    {
        float halfSidewalk = City.SidewalkWidth * 0.5f; // 13

        // Corner nodes and crosswalk endpoints per intersection.
        var corners = new Dictionary<(Intersection, int, int), Node>();
        foreach (Intersection intersection in _city.Intersections)
        {
            foreach (int sx in new[] { -1, 1 })
            foreach (int sy in new[] { -1, 1 })
            {
                float x = sx < 0
                    ? intersection.VerticalRoad.X0 - halfSidewalk
                    : intersection.VerticalRoad.X1 + halfSidewalk;
                float y = sy < 0
                    ? intersection.HorizontalRoad.Y0 - halfSidewalk
                    : intersection.HorizontalRoad.Y1 + halfSidewalk;
                corners[(intersection, sx, sy)] = AddNode(new Vector2(x, y));
            }
        }

        foreach (ApproachMarking marking in _city.ApproachMarkings)
        {
            Intersection intersection = _city.Intersections.Single(
                candidate => candidate.Id == marking.IntersectionId);
            var (x0, y0, x1, y1) = marking.Crosswalk;
            bool walksEastWest = marking.Direction
                is ApproachDirection.Southbound or ApproachDirection.Northbound;
            Node endA, endB;
            Node cornerA, cornerB;
            if (walksEastWest)
            {
                float bandY = (y0 + y1) * 0.5f;
                endA = AddNode(new Vector2(x0 - 18f, bandY));
                endB = AddNode(new Vector2(x1 + 18f, bandY));
                int sy = marking.Direction == ApproachDirection.Southbound ? -1 : 1;
                cornerA = corners[(intersection, -1, sy)];
                cornerB = corners[(intersection, 1, sy)];
            }
            else
            {
                float bandX = (x0 + x1) * 0.5f;
                endA = AddNode(new Vector2(bandX, y0 - 18f));
                endB = AddNode(new Vector2(bandX, y1 + 18f));
                int sx = marking.Direction == ApproachDirection.Eastbound ? -1 : 1;
                cornerA = corners[(intersection, sx, -1)];
                cornerB = corners[(intersection, sx, 1)];
            }
            Connect(endA, cornerA);
            Connect(endB, cornerB);
            Connect(endA, endB, isCrossing: true, intersection, marking,
                walksEastWest);
        }

        // Sidewalk lines: errand entrances along each segment, chained
        // through the corner nodes. A chain link is added only when the
        // segment does not cross a perpendicular road, so the only way
        // across a road in the graph is a crossing edge at a crosswalk.
        foreach (var road in _city.VerticalRoads)
        {
            AddSidewalkLine(
                vertical: true, lineCoord: road.X0 - halfSidewalk,
                facing: new Vector2(-1f, 0f), corners);
            AddSidewalkLine(
                vertical: true, lineCoord: road.X1 + halfSidewalk,
                facing: new Vector2(1f, 0f), corners);
        }
        foreach (var road in _city.HorizontalRoads)
        {
            AddSidewalkLine(
                vertical: false, lineCoord: road.Y0 - halfSidewalk,
                facing: new Vector2(0f, -1f), corners);
            AddSidewalkLine(
                vertical: false, lineCoord: road.Y1 + halfSidewalk,
                facing: new Vector2(0f, 1f), corners);
        }
    }

    private void AddSidewalkLine(
        bool vertical, float lineCoord, Vector2 facing,
        Dictionary<(Intersection, int, int), Node> corners)
    {
        float coreStart = 46f;
        float coreEnd = (vertical ? City.Height : City.Width) - 46f;
        var perpendicularRoads = vertical
            ? _city.HorizontalRoads.Select(road => (road.Y0, road.Y1)).ToList()
            : _city.VerticalRoads.Select(road => (road.X0, road.X1)).ToList();

        // Stops on this line: corner nodes that sit on it, plus errand
        // entrances inside each road-free interval.
        var stops = new List<(float Along, Node Node)>();
        foreach (Node corner in corners.Values)
        {
            float coord = vertical ? corner.Pos.X : corner.Pos.Y;
            if (Math.Abs(coord - lineCoord) < 0.5f)
                stops.Add((vertical ? corner.Pos.Y : corner.Pos.X, corner));
        }

        var intervals = new List<(float Start, float End)>
            { (coreStart, coreEnd) };
        foreach (var (roadStart, roadEnd) in perpendicularRoads)
        {
            var next = new List<(float, float)>();
            foreach (var (start, end) in intervals)
            {
                if (roadStart - 40f > start)
                    next.Add((start, Math.Min(end, roadStart - 40f)));
                if (roadEnd + 40f < end)
                    next.Add((Math.Max(start, roadEnd + 40f), end));
            }
            intervals = next;
        }

        foreach (var (start, end) in intervals)
        {
            // Entrances roughly every 105 px, kept clear of corners so
            // a pausing person never blocks the corner itself.
            for (float along = start + 60f; along < end - 40f; along += 105f)
            {
                if (stops.Any(stop => Math.Abs(stop.Along - along) < 62f))
                    continue;
                Vector2 pos = vertical
                    ? new Vector2(lineCoord, along)
                    : new Vector2(along, lineCoord);
                stops.Add((along, AddNode(pos, isErrand: true, facing)));
            }
            // A short interval with no entrance still gets one in the
            // middle (dense layouts keep their errands on every
            // segment, even the 110 px gaps between intersections).
            if (end - start > 20f &&
                !stops.Any(stop => stop.Along > start && stop.Along < end &&
                                   stop.Node.IsErrand))
            {
                float along = (start + end) * 0.5f;
                if (!stops.Any(stop => Math.Abs(stop.Along - along) < 30f))
                {
                    Vector2 pos = vertical
                        ? new Vector2(lineCoord, along)
                        : new Vector2(along, lineCoord);
                    stops.Add((along, AddNode(pos, isErrand: true, facing)));
                }
            }
        }

        stops.Sort((a, b) => a.Along.CompareTo(b.Along));
        for (int i = 0; i + 1 < stops.Count; i++)
        {
            float a = stops[i].Along;
            float b = stops[i + 1].Along;
            bool crossesRoad = perpendicularRoads.Any(road =>
                a < road.Item2 - 1f && b > road.Item1 + 1f);
            if (!crossesRoad)
                Connect(stops[i].Node, stops[i + 1].Node);
        }
    }

    // ------------------------------------------------------------------
    // Population and errands
    // ------------------------------------------------------------------

    private void BuildPopulation()
    {
        _agents.Clear();
        _pedestrians.Clear();
        int count = CountForIntersections(_city.Intersections.Count);

        // Spread starting errands evenly over the graph (stride pick),
        // so nobody starts within the safe distance of a neighbour.
        var starts = new List<Node>();
        int stride = Math.Max(1, _errands.Count / Math.Max(1, count));
        for (int i = 0; starts.Count < count && i < _errands.Count * 2; i++)
        {
            Node candidate = _errands[(i * stride + i / Math.Max(1, _errands.Count)) % _errands.Count];
            if (starts.Contains(candidate))
                continue;
            if (starts.Any(other =>
                    Vector2.Distance(other.Pos, candidate.Pos) <
                    Pedestrian.MinSeparation + 10f))
                continue;
            starts.Add(candidate);
        }
        // Dense layouts: fill any remainder with the farthest errands.
        while (starts.Count < count)
        {
            Node best = _errands
                .Where(node => !starts.Contains(node))
                .OrderByDescending(node => starts.Count == 0
                    ? 0f
                    : starts.Min(other => Vector2.Distance(other.Pos, node.Pos)))
                .First();
            starts.Add(best);
        }

        for (int i = 0; i < count; i++)
        {
            var rng = new Random(12345 + i * 7919);
            Node start = starts[i];
            var ped = new Pedestrian(
                PausePosition(start),
                Speeds[(i * 2 + i / 3) % Speeds.Length],
                colourIndex: i,
                FigureScales[i % FigureScales.Length]);
            var agent = new Agent
            {
                Ped = ped,
                Rng = rng,
                CurrentNode = start,
                Destination = start
            };
            _agents.Add(agent);
            _pedestrians.Add(ped);
            ChooseDestination(agent);
        }
    }

    private static Vector2 PausePosition(Node errand) =>
        errand.Pos + errand.ErrandFacing * 7f;

    private void ChooseDestination(Agent agent, bool avoidCrossings = false)
    {
        Node best = agent.CurrentNode;
        float bestScore = float.MinValue;
        for (int attempt = 0; attempt < 24; attempt++)
        {
            Node candidate = _errands[agent.Rng.Next(_errands.Count)];
            if (candidate == agent.CurrentNode)
                continue;
            float distance = Vector2.Distance(
                agent.CurrentNode.Pos, candidate.Pos);
            if (distance < 260f)
                continue;
            // Prefer destinations nobody else is heading to or using,
            // so arrivals never stack on one entrance, and errands
            // reachable with fewer road crossings: most trips stay on
            // one side of the city, some cross it, and the corners do
            // not jam with everybody crossing at once.
            bool targeted = _agents.Any(other =>
                other != agent && other.Destination == candidate);
            bool occupied = _agents.Any(other =>
                other != agent &&
                Vector2.Distance(other.Ped.Position, PausePosition(candidate)) <
                Pedestrian.MinSeparation + 6f);
            int crossings = Route(agent.CurrentNode, candidate)
                .Count(edge => edge.IsCrossing);
            float score = -crossings * (avoidCrossings ? 6000f : 240f) -
                          Math.Abs(distance - 560f) * 0.55f -
                          (targeted ? 5000f : 0f) -
                          (occupied ? 5000f : 0f) +
                          (float)agent.Rng.NextDouble() * 160f;
            if (score > bestScore)
            {
                bestScore = score;
                best = candidate;
            }
            if (!targeted && !occupied && attempt >= 5)
                break;
        }
        agent.Destination = best;
        agent.Route = Route(agent.CurrentNode, best);
        agent.RouteIndex = 0;
        agent.Ped.CurrentState = Pedestrian.State.Walking;
        agent.Ped.ActiveCrossing = null;
        agent.StuckTime = 0f;
        agent.StuckCheckPos = agent.Ped.Position;
        agent.NeedsClear = false;
        agent.ExitingCrossing = false;
    }

    /// <summary>Dijkstra over the sidewalk graph; crossing edges cost
    /// extra so routes prefer fewer road crossings when distances tie.</summary>
    private List<Edge> Route(Node from, Node to)
    {
        var distance = new Dictionary<Node, float> { [from] = 0f };
        var previous = new Dictionary<Node, Edge>();
        var visited = new HashSet<Node>();
        while (true)
        {
            Node? current = null;
            float best = float.MaxValue;
            foreach (var pair in distance)
            {
                if (!visited.Contains(pair.Key) && pair.Value < best)
                {
                    best = pair.Value;
                    current = pair.Key;
                }
            }
            if (current is null || current == to)
                break;
            visited.Add(current);
            foreach (Edge edge in current.Edges)
            {
                float cost = best + edge.Length + (edge.IsCrossing ? 60f : 0f);
                if (!distance.TryGetValue(edge.To, out float known) ||
                    cost < known)
                {
                    distance[edge.To] = cost;
                    previous[edge.To] = edge;
                }
            }
        }

        var route = new List<Edge>();
        Node cursor = to;
        while (cursor != from && previous.TryGetValue(cursor, out Edge? edge))
        {
            route.Add(edge);
            cursor = edge.From;
        }
        route.Reverse();
        return route;
    }

    // ------------------------------------------------------------------
    // Simulation step
    // ------------------------------------------------------------------

    public void Update(float deltaTime, IReadOnlyList<Car> cars)
    {
        if (deltaTime <= 0f)
            return;

        // Fixed priority: people already crossing move first (they must
        // clear the road), then walkers, then people waiting at a gate.
        // Paused errands do not move. Order inside a group is the fixed
        // population order, so the step is deterministic. The step
        // stamp stops an agent whose state changes mid-step (walker to
        // waiting, waiting to crossing) from stepping twice.
        _stepCount++;
        foreach (Pedestrian.State state in new[]
                 {
                     Pedestrian.State.Crossing, Pedestrian.State.Walking,
                     Pedestrian.State.WaitingToCross
                 })
        {
            foreach (Agent agent in _agents)
            {
                if (agent.LastStep == _stepCount ||
                    agent.Ped.CurrentState != state)
                    continue;
                agent.LastStep = _stepCount;
                StepAgent(agent, deltaTime, cars);
            }
        }
        foreach (Agent agent in _agents)
        {
            if (agent.LastStep == _stepCount ||
                !agent.Ped.IsPausedAtErrand)
                continue;
            agent.LastStep = _stepCount;
            agent.DesiredVelocity = Vector2.Zero;
            agent.PauseRemaining -= deltaTime;
            if (agent.PauseRemaining <= 0f)
                ChooseDestination(agent);
        }

        // Anti-deadlock: a walker who has barely moved for 7 s (or a
        // crossing waiter stuck far beyond one signal cycle) gives up
        // this errand and reroutes from the nearest graph node,
        // preferring a destination with no road crossing. A crosser
        // stuck in the road instead flags NeedsClear, and everybody
        // nearby steps aside for them (see MoveTowards).
        foreach (Agent agent in _agents)
        {
            if (agent.Ped.IsPausedAtErrand)
                continue;
            agent.StuckTime += deltaTime;
            float limit = agent.Ped.IsWaitingToCross ? 45f
                : agent.Ped.IsCrossing ? 3.5f : 7f;
            if (agent.StuckTime < limit)
                continue;
            float moved = Vector2.Distance(
                agent.Ped.Position, agent.StuckCheckPos);
            agent.StuckTime = 0f;
            agent.StuckCheckPos = agent.Ped.Position;
            if (moved >= 14f)
            {
                agent.NeedsClear = false;
                continue;
            }
            if (agent.Ped.IsCrossing)
            {
                agent.NeedsClear = true;
                continue;
            }
            agent.CurrentNode = _nodes
                .OrderBy(node => Vector2.Distance(node.Pos, agent.Ped.Position))
                .First();
            ChooseDestination(agent, avoidCrossings: true);
        }
    }

    private void StepAgent(Agent agent, float deltaTime, IReadOnlyList<Car> cars)
    {
        Pedestrian ped = agent.Ped;

        if (agent.RouteIndex >= agent.Route.Count)
        {
            Arrive(agent);
            return;
        }

        Edge edge = agent.Route[agent.RouteIndex];
        if (agent.ExitingCrossing && !IsOnRoad(ped.Position))
        {
            agent.ExitingCrossing = false;
            CompletedCrossings++;
            ped.CurrentState = Pedestrian.State.Walking;
            ped.ActiveCrossing = null;
        }
        Vector2 direction = Vector2.Normalize(edge.To.Pos - edge.From.Pos);
        Vector2 right = new(-direction.Y, direction.X);
        float laneOffset = edge.IsCrossing
            ? CrossingLaneOffset
            : SidewalkLaneOffset;
        Vector2 target = edge.To.Pos + right * laneOffset;
        bool finalLeg = agent.RouteIndex == agent.Route.Count - 1;
        if (finalLeg && !edge.IsCrossing)
            target = PausePosition(agent.Destination);

        if (edge.IsCrossing && ped.CurrentState == Pedestrian.State.Walking)
        {
            // Walk to the gate point first, then wait there for the
            // safe-start rule. The gate is the lane-offset endpoint,
            // clear of the through sidewalk lane.
            // Waiting bay set back from the endpoint and in the
            // crossing lane, so a queue here never blocks the exit
            // lane of people crossing the other way (21 px clear).
            Vector2 gate = edge.From.Pos - direction * 18f +
                           right * CrossingLaneOffset;
            // Join the waiting queue at the gate: close enough counts,
            // because the person ahead may be standing on the exact
            // gate point and the safe distance keeps followers back.
            // Starting from a few px behind the gate is inside the
            // 1 s safety margin of the start rule.
            if (Vector2.Distance(ped.Position, gate) > 16f)
            {
                MoveTowards(agent, gate, edge, deltaTime, cars);
                return;
            }
            ped.CurrentState = Pedestrian.State.WaitingToCross;
            ped.ActiveCrossing = edge;
            ped.Face(direction);
            agent.DesiredVelocity = Vector2.Zero;
            return;
        }

        if (ped.IsWaitingToCross)
        {
            // Step aside for somebody crossing toward this corner:
            // a waiting queue must never seal the exit.
            foreach (Agent other in _agents)
            {
                if (other == agent || !other.Ped.IsCrossing)
                    continue;
                Vector2 away = ped.Position - other.Ped.Position;
                float gap = away.Length;
                float clearRadius = other.NeedsClear ? 54f : 40f;
                if (gap < clearRadius && gap > 0.01f)
                {
                    MoveTowards(agent,
                        ped.Position + away / gap * 34f, edge, deltaTime,
                        cars);
                    return;
                }
            }
            ped.Face(direction);
            agent.DesiredVelocity = Vector2.Zero;
            if (CanStart(agent, edge, cars))
            {
                ped.CurrentState = Pedestrian.State.Crossing;
                StartedCrossings++;
            }
            return;
        }

        // Reached the end of this leg? A generous radius plus a
        // passed-the-waypoint check stops people orbiting a corner
        // node they cannot exactly reach because of the crowd.
        float reachRadius = finalLeg ? 12f : 13f;
        bool passedWaypoint =
            Vector2.Dot(ped.Position - target, direction) > 0f &&
            Vector2.Distance(ped.Position, target) < 26f;
        if (Vector2.Distance(ped.Position, target) <= reachRadius ||
            passedWaypoint)
        {
            agent.CurrentNode = edge.To;
            agent.RouteIndex++;
            if (edge.IsCrossing)
            {
                // Still on the carriageway edge: stay in Crossing
                // state (with its priority and corridor reservation)
                // until actually back on the sidewalk.
                if (IsOnRoad(ped.Position))
                {
                    agent.ExitingCrossing = true;
                }
                else
                {
                    CompletedCrossings++;
                    ped.CurrentState = Pedestrian.State.Walking;
                    ped.ActiveCrossing = null;
                }
            }
            if (agent.RouteIndex >= agent.Route.Count)
                Arrive(agent);
            return;
        }

        MoveTowards(agent, target, edge, deltaTime, cars);
    }

    private void Arrive(Agent agent)
    {
        agent.Ped.ArrivedCount++;
        Arrivals++;
        agent.CurrentNode = agent.Destination;
        agent.Ped.CurrentState = Pedestrian.State.ErrandPause;
        agent.Ped.ActiveCrossing = null;
        agent.Ped.Face(agent.Destination.ErrandFacing);
        agent.DesiredVelocity = Vector2.Zero;
        // Doing the errand: a few seconds at the entrance, varied
        // deterministically per person and visit.
        agent.PauseRemaining = 2.5f + (float)agent.Rng.NextDouble() * 3f;
    }

    private bool CanStart(Agent agent, Edge edge, IReadOnlyList<Car> cars)
    {
        Intersection intersection = edge.Intersection!;
        SignalClock clock = intersection.Signals;
        float parallelGreenRemaining = edge.WalksEastWest
            ? clock.EastWestGreen ? clock.GreenDuration - clock.Phase : 0f
            : clock.NorthSouthGreen
                ? clock.AxisDuration + clock.GreenDuration - clock.Phase
                : 0f;
        // From the set-back waiting bay the walk to the far sidewalk
        // is the crossing plus the setback.
        // Dense layouts get an extra 0.6 s of margin: their short
        // blocks make the far corner slower to clear.
        float requiredDistance = Pedestrian.CrossingDistancePx + 18f +
            (_maxCrossingHere == 1 ? agent.Ped.Speed * 0.6f : 0f);
        if (!Pedestrian.CanStartCrossing(
                parallelGreenRemaining, agent.Ped.Speed,
                requiredDistance))
            return false;

        int crossingHere = _agents.Count(other =>
            other.Ped.IsCrossing &&
            other.Ped.ActiveCrossing?.Intersection == intersection);
        if (crossingHere >= _maxCrossingHere)
            return false;

        // Exit must be clear before stepping off the kerb, so the
        // crossing is never sealed by the far corner crowd.
        foreach (Agent other in _agents)
        {
            if (other != agent && !other.Ped.IsCrossing &&
                !other.Ped.IsWaitingToCross &&
                Vector2.Distance(other.Ped.Position, edge.To.Pos) < 20f)
                return false;
        }
        return !PathBlockedByCars(agent, edge, cars);
    }

    /// <summary>
    /// Is a car body on, or about to enter, this crossing corridor?
    /// The stopped conflicting queue waits with its bumper clear of the
    /// crosswalk, so only a car actually over the corridor blocks a
    /// start; the pedestrian then waits for the next parallel green
    /// instead of walking through a stopped car in a dense layout.
    /// </summary>
    private static bool PathBlockedByCars(
        Agent agent, Edge edge, IReadOnlyList<Car> cars)
    {
        Vector2 from = agent.Ped.Position;
        Vector2 direction = Vector2.Normalize(edge.To.Pos - edge.From.Pos);
        Vector2 right = new(-direction.Y, direction.X);
        Vector2 to = edge.To.Pos + right * CrossingLaneOffset;
        foreach (Car car in cars)
        {
            float halfX = car.Route.IsEastWest
                ? Car.Length * 0.5f : Car.Width * 0.5f;
            float halfY = car.Route.IsEastWest
                ? Car.Width * 0.5f : Car.Length * 0.5f;
            // Sample the corridor against the car body (expanded a
            // little): axis-aligned, so a few samples are exact enough
            // at the 20 px scale that matters here.
            for (float t = 0f; t <= 1.001f; t += 0.08f)
            {
                Vector2 point = Vector2.Lerp(from, to, t);
                if (Math.Abs(point.X - car.Position.X) < halfX + 10f &&
                    Math.Abs(point.Y - car.Position.Y) < halfY + 10f)
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// One movement step with separation steering and the hard safe
    /// distance: candidate steps are tried in order of progress toward
    /// the target and the first one that keeps MinSeparation from
    /// everybody and stays walkable is taken; if none is safe, the
    /// pedestrian waits this step.
    /// </summary>
    private void MoveTowards(
        Agent agent, Vector2 target, Edge edge, float deltaTime,
        IReadOnlyList<Car>? cars = null)
    {
        Pedestrian ped = agent.Ped;
        Vector2 toTarget = target - ped.Position;
        float distance = toTarget.Length;
        if (distance < 0.01f)
        {
            agent.DesiredVelocity = Vector2.Zero;
            return;
        }
        Vector2 desired = toTarget / distance;

        // Neighbours inside 70 px drive both steering and the hard
        // separation check; everybody farther away cannot be reached
        // by a sub-pixel step this frame.
        agent.Neighbours.Clear();
        foreach (Agent other in _agents)
        {
            if (other != agent &&
                Vector2.DistanceSquared(ped.Position, other.Ped.Position) <
                70f * 70f)
                agent.Neighbours.Add(other);
        }

        // Separation steering: repulsion from neighbours inside 46 px,
        // plus a right-hand bias when meeting somebody head-on, which
        // matches the right-hand walking lanes.
        Vector2 steer = desired;
        foreach (Agent other in agent.Neighbours)
        {
            Vector2 away = ped.Position - other.Ped.Position;
            float gap = away.Length;
            if (gap > 46f || gap < 0.01f)
                continue;
            steer += away / gap * ((46f - gap) / 46f) * 1.15f;
            if (other.DesiredVelocity.LengthSquared > 1f &&
                Vector2.Dot(desired,
                    Vector2.Normalize(other.DesiredVelocity)) < -0.5f &&
                Vector2.Dot(desired, -away / gap) > 0.4f)
            {
                steer += new Vector2(-desired.Y, desired.X) * 0.55f;
            }
        }
        if (steer.LengthSquared < 0.01f)
            steer = desired;
        steer = Vector2.Normalize(steer);
        agent.DesiredVelocity = steer * ped.Speed;

        // Hurry across the carriageway itself; stroll on sidewalks.
        float effectiveSpeed = ped.IsCrossing && ped.IsInRoad
            ? ped.Speed * 1.3f
            : ped.Speed;
        float stepLength = Math.Min(effectiveSpeed * deltaTime, distance);

        // Step aside for somebody crossing, especially a stuck
        // crosser who must clear the road: move away from them first,
        // errand second. This also skips queue/node discipline below.
        bool clearing = false;
        if (!ped.IsCrossing)
        {
            foreach (Agent other in agent.Neighbours)
            {
                if (!other.Ped.IsCrossing)
                    continue;
                Vector2 away = ped.Position - other.Ped.Position;
                float gap = away.Length;
                float clearRadius = other.NeedsClear ? 52f : 36f;
                if (gap < clearRadius && gap > 0.01f)
                {
                    desired = Vector2.Normalize(
                        away / gap * 1.5f + desired * 0.25f);
                    clearing = true;
                    break;
                }
            }
        }

        // Node reservation: if somebody else is already in the disc
        // around the node this leg ends at, queue before entering it
        // instead of piling into the corner. Crossers are exempt —
        // they must clear the road — and so is the final errand leg.
        if (!clearing && !ped.IsCrossing && agent.RouteIndex < agent.Route.Count - 1)
        {
            float myNodeDistance = Vector2.Distance(ped.Position, edge.To.Pos);
            if (myNodeDistance < 52f && myNodeDistance > 30f)
            {
                foreach (Agent other in agent.Neighbours)
                {
                    if (Vector2.Distance(other.Ped.Position, edge.To.Pos) <
                        myNodeDistance - 6f &&
                        Vector2.Distance(other.Ped.Position, edge.To.Pos) < 30f)
                    {
                        agent.DesiredVelocity = Vector2.Zero;
                        ped.Face(desired);
                        return;
                    }
                }
            }
        }

        // Queue discipline: do not push into somebody ahead who is
        // waiting, crossing, paused, or simply slower. Hold back at a
        // comfortable gap instead of compressing the corner crowd;
        // people already crossing never yield this way.
        if (!clearing && !ped.IsCrossing)
        {
            foreach (Agent other in agent.Neighbours)
            {
                Vector2 toOther = other.Ped.Position - ped.Position;
                float gap = toOther.Length;
                if (gap > 36f || gap < 0.01f)
                    continue;
                if (Vector2.Dot(desired, toOther / gap) < 0.72f)
                    continue;
                bool otherBlocks = other.Ped.IsWaitingToCross ||
                                   other.Ped.IsPausedAtErrand;
                if (otherBlocks && gap < 25f)
                {
                    agent.DesiredVelocity = Vector2.Zero;
                    ped.Face(desired);
                    return;
                }
            }
        }

        float[] angles =
            { 0f, 0.42f, -0.42f, 0.85f, -0.85f, 1.3f, -1.3f, 1.65f, -1.65f };
        float[] scales = { 1f, 0.62f, 0.34f };

        // Candidates in steering order; the first safe one with good
        // progress wins, otherwise the best safe progress found. This
        // keeps the common case to a single safety check per step.
        Vector2 bestCandidate = ped.Position;
        // A pure sidestep is allowed when boxed in: it opens a gap
        // for the person ahead instead of freezing the whole corner.
        float bestProgress = -stepLength * 0.25f;
        bool found = false;
        foreach (float scale in scales)
        {
            foreach (float angle in angles)
            {
                Vector2 dir = Rotate(steer, angle);
                Vector2 candidate = ped.Position + dir * stepLength * scale;
                float progress = Vector2.Dot(candidate - ped.Position, desired);
                if (progress <= bestProgress)
                    continue;
                if (!IsStepSafe(agent, edge, candidate, cars))
                    continue;
                bestCandidate = candidate;
                bestProgress = progress;
                found = true;
                if (progress >= stepLength * 0.55f)
                    break;
            }
            if (found && bestProgress >= stepLength * 0.55f)
                break;
        }

        if (found)
            ped.MoveTo(bestCandidate, desired);
        else
            ped.Face(desired);
    }

    private bool IsStepSafe(
        Agent agent, Edge edge, Vector2 candidate,
        IReadOnlyList<Car>? cars = null)
    {
        // Hard personal distance from every nearby pedestrian
        // (farther neighbours cannot be reached by this step).
        foreach (Agent other in agent.Neighbours)
        {
            if (Vector2.Distance(candidate, other.Ped.Position) <
                Pedestrian.MinSeparation - 0.01f)
                return false;
        }

        // Never step into a car body while crossing: a dense-layout
        // queue can creep over the crosswalk after the start check
        // (Rush Hour spillback in 4x2 did exactly this). The margin
        // is small so the crosser can squeeze past a stopped car
        // instead of waiting in the road for the conflicting green.
        if (agent.Ped.IsCrossing && cars is not null)
        {
            foreach (Car car in cars)
            {
                float halfX = car.Route.IsEastWest
                    ? Car.Length * 0.5f : Car.Width * 0.5f;
                float halfY = car.Route.IsEastWest
                    ? Car.Width * 0.5f : Car.Length * 0.5f;
                if (Math.Abs(candidate.X - car.Position.X) < halfX + 4f &&
                    Math.Abs(candidate.Y - car.Position.Y) < halfY + 4f)
                    return false;
            }
        }

        // Stay inside the core city (the resize extension is drawn
        // city; the population lives in the always-visible core).
        if (candidate.X < 24f || candidate.X > City.Width - 24f ||
            candidate.Y < 24f || candidate.Y > City.Height - 24f)
            return false;

        // Never through a building. City places every building at
        // least 44 px from the nearest road edge on both axes (26 px
        // sidewalk + 18 px setback), so a point that is within 35 px
        // of a road on either axis cannot be inside a building; a
        // point deep inside a block on both axes is rejected. The
        // self-test independently checks the real building rects.
        float nearestVerticalRoad = float.MaxValue;
        foreach (var road in _city.VerticalRoads)
            nearestVerticalRoad = Math.Min(nearestVerticalRoad,
                candidate.X < road.X0 ? road.X0 - candidate.X
                : candidate.X > road.X1 ? candidate.X - road.X1 : 0f);
        float nearestHorizontalRoad = float.MaxValue;
        foreach (var road in _city.HorizontalRoads)
            nearestHorizontalRoad = Math.Min(nearestHorizontalRoad,
                candidate.Y < road.Y0 ? road.Y0 - candidate.Y
                : candidate.Y > road.Y1 ? candidate.Y - road.Y1 : 0f);
        if (nearestVerticalRoad > 35f && nearestHorizontalRoad > 35f)
            return false;

        bool inRoad = _city.VerticalRoads.Any(road =>
                          candidate.X > road.X0 && candidate.X < road.X1) ||
                      _city.HorizontalRoads.Any(road =>
                          candidate.Y > road.Y0 && candidate.Y < road.Y1);
        if (inRoad)
        {
            // On a road only while crossing, and only inside the
            // crosswalk band of that crossing (with an exit apron
            // along the walking axis so the last steps off the
            // carriageway are not rejected). A non-crosser who has
            // been pushed onto the road edge may always step back
            // toward the sidewalk: intrusion must shrink.
            if (!agent.Ped.IsCrossing || edge.Marking is null)
            {
                float currentDepth = RoadIntrusionDepth(agent.Ped.Position);
                if (currentDepth <= 0f ||
                    RoadIntrusionDepth(candidate) >= currentDepth)
                    return false;
                // Escape step: fall through to the corridor check so
                // stepping back to the sidewalk cannot become walking
                // along the carriageway edge.
            }
            if (agent.Ped.IsCrossing && edge.Marking is not null)
            {
                var band = edge.Marking.Crosswalk;
                float alongPad = 34f;
                // Across pad is wide enough to detour around a queued
                // car standing on the crosswalk (its body is longer
                // than the 36 px band) and still clear the road
                // before the conflicting green; the car-body check
                // above keeps the detour out of moving traffic.
                float acrossPad = 38f;
                float padX = edge.WalksEastWest ? alongPad : acrossPad;
                float padY = edge.WalksEastWest ? acrossPad : alongPad;
                if (candidate.X < band.X0 - padX ||
                    candidate.X > band.X1 + padX ||
                    candidate.Y < band.Y0 - padY ||
                    candidate.Y > band.Y1 + padY)
                    return false;
            }
        }

        // Crossing corridor reservation: while somebody is crossing,
        // nobody else steps into that crosswalk band (people already
        // inside may step out). This keeps the crosser's path clear
        // so they are never slowed in the road by the corner crowd.
        if (!agent.Ped.IsCrossing)
        {
            foreach (Agent other in _agents)
            {
                if (!other.Ped.IsCrossing ||
                    other.Ped.ActiveCrossing?.Marking is not { } activeBand)
                    continue;
                var band = activeBand.Crosswalk;
                bool candidateInBand =
                    candidate.X > band.X0 - 8f && candidate.X < band.X1 + 8f &&
                    candidate.Y > band.Y0 - 8f && candidate.Y < band.Y1 + 8f;
                if (!candidateInBand)
                    continue;
                Vector2 pos = agent.Ped.Position;
                bool alreadyInBand =
                    pos.X > band.X0 - 8f && pos.X < band.X1 + 8f &&
                    pos.Y > band.Y0 - 8f && pos.Y < band.Y1 + 8f;
                if (!alreadyInBand)
                    return false;
                // Exit disc: keep the far endpoint/corner clear too,
                // so the crosser can actually leave the carriageway.
                Vector2 exitPoint = other.Ped.ActiveCrossing.To.Pos;
                if (Vector2.Distance(candidate, exitPoint) < 30f &&
                    Vector2.Distance(candidate, exitPoint) <
                    Vector2.Distance(agent.Ped.Position, exitPoint))
                    return false;
            }
        }

        // Stay in the corridor of the current segment (sidewalk or
        // crosswalk), with a corner apron allowance at the nodes so
        // turning and passing a waiting person at a corner works.
        float corridor = DistanceToSegment(candidate, edge.From.Pos, edge.To.Pos);
        if (corridor > CorridorHalfWidth &&
            Vector2.Distance(candidate, edge.From.Pos) > CornerApronRadius &&
            Vector2.Distance(candidate, edge.To.Pos) > CornerApronRadius)
            return false;

        // While crossing, never step backwards along the crossing:
        // progress to the far sidewalk is monotonic.
        if (agent.Ped.IsCrossing)
        {
            Vector2 direction = Vector2.Normalize(edge.To.Pos - edge.From.Pos);
            if (Vector2.Dot(candidate - agent.Ped.Position, direction) < -0.01f)
                return false;
        }

        return true;
    }

    private bool IsOnRoad(Vector2 point) =>
        _city.VerticalRoads.Any(road =>
            point.X > road.X0 && point.X < road.X1) ||
        _city.HorizontalRoads.Any(road =>
            point.Y > road.Y0 && point.Y < road.Y1);

    /// <summary>How deep inside a road rectangle a point is (0 when
    /// outside every road), for the step-back-to-sidewalk escape.</summary>
    private float RoadIntrusionDepth(Vector2 point)
    {
        float depth = 0f;
        foreach (var road in _city.VerticalRoads)
        {
            if (point.X > road.X0 && point.X < road.X1)
                depth = Math.Max(depth,
                    Math.Min(point.X - road.X0, road.X1 - point.X));
        }
        foreach (var road in _city.HorizontalRoads)
        {
            if (point.Y > road.Y0 && point.Y < road.Y1)
                depth = Math.Max(depth,
                    Math.Min(point.Y - road.Y0, road.Y1 - point.Y));
        }
        return depth;
    }

    private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lengthSquared = ab.LengthSquared;
        if (lengthSquared < 0.01f)
            return Vector2.Distance(point, a);
        float t = Math.Clamp(
            Vector2.Dot(point - a, ab) / lengthSquared, 0f, 1f);
        return Vector2.Distance(point, a + ab * t);
    }

    private static Vector2 Rotate(Vector2 vector, float angle)
    {
        float cos = MathF.Cos(angle);
        float sin = MathF.Sin(angle);
        return new Vector2(
            vector.X * cos - vector.Y * sin,
            vector.X * sin + vector.Y * cos);
    }

    public void Reset()
    {
        BuildPopulation();
        StartedCrossings = 0;
        CompletedCrossings = 0;
        Arrivals = 0;
    }

    /// <summary>Rebuild the primitive batch for this frame.</summary>
    public void BuildBatch(ShapeBatch batch)
    {
        batch.Clear();
        foreach (Pedestrian pedestrian in _pedestrians)
            pedestrian.AddToBatch(batch);
    }
}

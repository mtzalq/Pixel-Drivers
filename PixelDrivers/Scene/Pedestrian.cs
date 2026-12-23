using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>
/// Layer 12 pedestrians. Exactly one pedestrian is generated for every
/// crosswalk record in <see cref="City.ApproachMarkings"/> (four per
/// intersection), so adding a road automatically adds the pedestrians
/// for its new crosswalks with no extra configuration, and the records
/// that are drawn are the same records people walk on.
///
/// A pedestrian crosses parallel to the green axis: the north/south
/// crosswalks (walking east-west across the vertical road) move during
/// east-west green, and the east/west crosswalks move during
/// north-south green. Cars still travel straight only, so there is no
/// turning conflict in this layer. A crossing may start only when the
/// remaining parallel green covers the whole crossing plus a one
/// second safety margin, which keeps the 6 second green unchanged:
/// the 164 px sidewalk-to-sidewalk crossing takes 3.42/2.93/2.56 s at
/// the three walking speeds (48/56/64 px/s). If T forces the signal
/// mid-crossing, yellow (2 s) plus all-red (3 s) still give the
/// slowest pedestrian time to reach the far sidewalk before the
/// conflicting axis receives green.
///
/// At most two pedestrians per intersection cross at once. That is
/// already implied by the parallel-green rule (only one pair of
/// crosswalks is eligible per phase), and the cap is also enforced
/// explicitly when a crossing starts.
/// </summary>
public sealed class Pedestrian
{
    /// <summary>Waiting point inset from each road edge, on the sidewalk.</summary>
    public const float SidewalkInset = 12f;

    /// <summary>One second of parallel green must remain after crossing.</summary>
    public const float SafetyMarginSeconds = 1f;

    /// <summary>Path offset from the crosswalk band centre, away from the
    /// intersection, so waiting pedestrians at a corner do not overlap.</summary>
    private const float PathOffsetFromBandCentre = 6f;

    private readonly Intersection _intersection;
    private readonly Vector2 _endA;
    private readonly Vector2 _endB;
    private readonly bool _walksEastWest;
    private readonly int _colourIndex;
    private bool _headingToB;
    private float _progress;
    private float _stepPhase;

    internal Pedestrian(
        ApproachMarking marking,
        Intersection intersection,
        float speed,
        int colourIndex,
        bool startAtB)
    {
        Marking = marking;
        _intersection = intersection;
        Speed = speed;
        _colourIndex = colourIndex;

        var (x0, y0, x1, y1) = marking.Crosswalk;
        // Southbound/Northbound approaches sit on the horizontal road's
        // north/south sides; their crosswalks span the vertical road, so
        // the pedestrian walks east-west, parallel to east-west green.
        _walksEastWest = marking.Direction
            is ApproachDirection.Southbound or ApproachDirection.Northbound;
        if (_walksEastWest)
        {
            float pathY = (y0 + y1) * 0.5f +
                (marking.Direction == ApproachDirection.Southbound
                    ? -PathOffsetFromBandCentre
                    : PathOffsetFromBandCentre);
            // Crosswalk x-span is the road inset by 6 px on each side;
            // extend 18 px past it to wait 12 px onto each sidewalk.
            _endA = new Vector2(x0 - 18f, pathY);
            _endB = new Vector2(x1 + 18f, pathY);
        }
        else
        {
            float pathX = (x0 + x1) * 0.5f +
                (marking.Direction == ApproachDirection.Eastbound
                    ? -PathOffsetFromBandCentre
                    : PathOffsetFromBandCentre);
            _endA = new Vector2(pathX, y0 - 18f);
            _endB = new Vector2(pathX, y1 + 18f);
        }

        _headingToB = !startAtB;
        Position = startAtB ? _endB : _endA;
        _initialHeadingToB = _headingToB;
        _initialPosition = Position;
    }

    private readonly bool _initialHeadingToB;
    private readonly Vector2 _initialPosition;

    public ApproachMarking Marking { get; }
    public string IntersectionId => Marking.IntersectionId;
    public float Speed { get; }
    public Vector2 Position { get; private set; }
    public bool IsCrossing { get; private set; }

    /// <summary>Sidewalk-to-sidewalk distance: 140 px road + 12 px each side.</summary>
    public float CrossingDistance => Vector2.Distance(_endA, _endB);

    public float CrossingSeconds => CrossingDistance / Speed;

    /// <summary>True while the body is over the carriageway itself,
    /// between the two sidewalk waiting points.</summary>
    public bool IsInRoad =>
        IsCrossing &&
        _progress > SidewalkInset &&
        _progress < CrossingDistance - SidewalkInset;

    /// <summary>Direction of the current/next crossing, for drawing.</summary>
    public Vector2 Facing
    {
        get
        {
            Vector2 delta = _headingToB ? _endB - _endA : _endA - _endB;
            return Vector2.Normalize(delta);
        }
    }

    /// <summary>Green remaining on the axis this pedestrian walks parallel to.</summary>
    public float ParallelGreenRemaining
    {
        get
        {
            SignalClock clock = _intersection.Signals;
            if (_walksEastWest)
                return clock.EastWestGreen
                    ? SignalClock.GreenTime - clock.Phase
                    : 0f;
            return clock.NorthSouthGreen
                ? SignalClock.AxisTime + SignalClock.GreenTime - clock.Phase
                : 0f;
        }
    }

    /// <summary>True while cars crossing this pedestrian's path have green.</summary>
    public bool ConflictingGreen => _walksEastWest
        ? _intersection.Signals.NorthSouthGreen
        : _intersection.Signals.EastWestGreen;

    /// <summary>
    /// Pure start rule, exercised directly by the self-test: start only
    /// if the remaining parallel green covers the full crossing plus
    /// the safety margin.
    /// </summary>
    public static bool CanStartCrossing(
        float parallelGreenRemaining, float speed, float crossingDistance) =>
        speed > 0f &&
        parallelGreenRemaining >= crossingDistance / speed + SafetyMarginSeconds;

    internal bool WantsToStart =>
        !IsCrossing &&
        CanStartCrossing(ParallelGreenRemaining, Speed, CrossingDistance);

    /// <summary>
    /// Advance one simulation step. Returns true on the step a crossing
    /// completes. Starting is decided by the owning system (cap and
    /// clear-path checks); this method only walks.
    /// </summary>
    internal bool Update(float deltaTime)
    {
        if (!IsCrossing || deltaTime <= 0f)
            return false;

        _progress += Speed * deltaTime;
        _stepPhase += deltaTime * Speed / 15f;
        if (_progress >= CrossingDistance)
        {
            Position = _headingToB ? _endB : _endA;
            _headingToB = !_headingToB;
            _progress = 0f;
            IsCrossing = false;
            return true;
        }

        Vector2 from = _headingToB ? _endA : _endB;
        Position = from + Facing * _progress;
        return false;
    }

    internal void StartCrossing()
    {
        IsCrossing = true;
        _progress = 0f;
    }

    internal void Reset()
    {
        IsCrossing = false;
        _progress = 0f;
        _stepPhase = 0f;
        _headingToB = _initialHeadingToB;
        Position = _initialPosition;
    }

    /// <summary>
    /// Is a car body on, or about to enter, this crossing corridor?
    /// The stopped conflicting queue waits with its bumper clear of the
    /// crosswalk, so only a car actually over the corridor or an
    /// exiting car still clearing through it blocks a start; the
    /// pedestrian then simply waits for the next parallel green
    /// instead of walking through a stopped car in a dense layout.
    /// </summary>
    internal bool PathBlockedBy(IReadOnlyList<Car> cars)
    {
        foreach (Car car in cars)
        {
            float carHalfX = car.Route.IsEastWest
                ? Car.Length * 0.5f
                : Car.Width * 0.5f;
            float carHalfY = car.Route.IsEastWest
                ? Car.Width * 0.5f
                : Car.Length * 0.5f;
            Vector2 p = car.Position;

            if (_walksEastWest)
            {
                // Corridor: the walking line, across the vertical road.
                bool overCorridor =
                    Math.Abs(p.Y - Position.Y) < carHalfY + 26f &&
                    p.X + carHalfX > Math.Min(_endA.X, _endB.X) &&
                    p.X - carHalfX < Math.Max(_endA.X, _endB.X);
                if (overCorridor)
                    return true;
            }
            else
            {
                bool overCorridor =
                    Math.Abs(p.X - Position.X) < carHalfX + 26f &&
                    p.Y + carHalfY > Math.Min(_endA.Y, _endB.Y) &&
                    p.Y - carHalfY < Math.Max(_endA.Y, _endB.Y);
                if (overCorridor)
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Primitive top-down figure: offset shadow, alternating legs and
    /// swinging arms (Bresenham strokes), rounded body, midpoint-circle
    /// head with hair. No textures. Rebuilt each frame like the signal
    /// heads, so leg swing follows the simulation step phase and
    /// freezes under Pause.
    /// </summary>
    internal void AddToBatch(ShapeBatch batch)
    {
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
            centre + forward * along + side * across;

        // Soft offset shadow, same fixed sun direction as the cars.
        batch.DrawCircleMidpoint(centre + new Vector2(5f, 6f), 13f,
            Palette.CastShadow);

        float swing = IsCrossing ? MathF.Sin(_stepPhase * MathF.PI) * 8f : 0f;

        // Legs: hip to alternating feet.
        batch.DrawLineBresenham(Point(-2f, -6f), Point(-12f + swing, -6.5f),
            6f, Palette.PedestrianTrousers);
        batch.DrawLineBresenham(Point(-2f, 6f), Point(-12f - swing, 6.5f),
            6f, Palette.PedestrianTrousers);
        // Shoes, trailing behind the body so the stride reads top-down.
        batch.DrawCircleMidpoint(Point(-12f + swing, -6.5f), 3.8f, Palette.Wheel);
        batch.DrawCircleMidpoint(Point(-12f - swing, 6.5f), 3.8f, Palette.Wheel);

        // Arms swing opposite to the same-side leg.
        batch.DrawLineBresenham(Point(3f, -11f), Point(1f - swing * 0.8f, -15f),
            5.5f, clothing);
        batch.DrawLineBresenham(Point(3f, 11f), Point(1f + swing * 0.8f, 15f),
            5.5f, clothing);
        batch.DrawCircleMidpoint(Point(1f - swing * 0.8f, -15f), 3.2f, skin);
        batch.DrawCircleMidpoint(Point(1f + swing * 0.8f, 15f), 3.2f, skin);

        // Body: dark outline, then clothing. Axis-aligned because
        // walking is axis-aligned; shoulders across the facing axis.
        float bodyAlong = 10f;
        float bodyAcross = 13f;
        Vector2 min = new(
            centre.X - (Math.Abs(forward.X) > 0.5f ? bodyAlong : bodyAcross),
            centre.Y - (Math.Abs(forward.X) > 0.5f ? bodyAcross : bodyAlong));
        Vector2 max = new(
            centre.X + (Math.Abs(forward.X) > 0.5f ? bodyAlong : bodyAcross),
            centre.Y + (Math.Abs(forward.X) > 0.5f ? bodyAcross : bodyAlong));
        batch.AddRoundedRect(min.X - 1.5f, min.Y - 1.5f,
            max.X + 1.5f, max.Y + 1.5f, 6f, Palette.CarOutline);
        batch.AddRoundedRect(min.X, min.Y, max.X, max.Y, 5f, clothing);

        // Head ahead of the shoulders, hair on the back half.
        batch.DrawCircleMidpoint(Point(4f, 0f), 8f, skin,
            Palette.CarOutline, 1.5f);
        batch.DrawCircleMidpoint(Point(1.5f, 0f), 5.6f, hair);
    }
}

/// <summary>
/// Owns every pedestrian for the configured city, generated from the
/// crosswalk records. Updated with the same scaled deltaTime as the
/// cars and signals, so Pause freezes pedestrians and +/- speeds them
/// exactly like traffic.
/// </summary>
public sealed class PedestrianSystem
{
    /// <summary>Hard cap on simultaneous crossings per intersection.</summary>
    public const int MaxCrossingPerIntersection = 2;

    private static readonly float[] Speeds = { 48f, 56f, 64f };
    private readonly List<Pedestrian> _pedestrians = new();

    public PedestrianSystem(City city)
    {
        CrosswalkCount = city.ApproachMarkings.Count;
        for (int i = 0; i < city.ApproachMarkings.Count; i++)
        {
            ApproachMarking marking = city.ApproachMarkings[i];
            Intersection intersection = city.Intersections.Single(
                candidate => candidate.Id == marking.IntersectionId);
            _pedestrians.Add(new Pedestrian(
                marking,
                intersection,
                Speeds[i % Speeds.Length],
                colourIndex: i,
                // Alternate the waiting side so neighbours at a corner
                // do not all start from the same pavement point.
                startAtB: i % 2 == 1));
        }
    }

    public IReadOnlyList<Pedestrian> Pedestrians => _pedestrians;

    /// <summary>Crosswalks generated from the road lists (4 per intersection).</summary>
    public int CrosswalkCount { get; }

    public int StartedCrossings { get; private set; }
    public int CompletedCrossings { get; private set; }

    public void Update(float deltaTime, IReadOnlyList<Car> cars)
    {
        if (deltaTime <= 0f)
            return;

        // Start decisions first, against the signal phase and car
        // positions at the start of the step, honouring the
        // per-intersection cap and a clear corridor.
        foreach (Pedestrian pedestrian in _pedestrians)
        {
            if (!pedestrian.WantsToStart)
                continue;
            int crossingHere = _pedestrians.Count(other =>
                other.IntersectionId == pedestrian.IntersectionId &&
                other.IsCrossing);
            if (crossingHere >= MaxCrossingPerIntersection)
                continue;
            if (pedestrian.PathBlockedBy(cars))
                continue;
            pedestrian.StartCrossing();
            StartedCrossings++;
        }

        foreach (Pedestrian pedestrian in _pedestrians)
        {
            if (pedestrian.Update(deltaTime))
                CompletedCrossings++;
        }
    }

    public void Reset()
    {
        foreach (Pedestrian pedestrian in _pedestrians)
            pedestrian.Reset();
        StartedCrossings = 0;
        CompletedCrossings = 0;
    }

    /// <summary>Rebuild the primitive batch for this frame.</summary>
    public void BuildBatch(ShapeBatch batch)
    {
        batch.Clear();
        foreach (Pedestrian pedestrian in _pedestrians)
            pedestrian.AddToBatch(batch);
    }
}

using PixelDrivers.Graphics;
using PixelDrivers.Scene;

namespace PixelDrivers.Simulation;

/// <summary>
/// Owns the cars for the configured city and advances them along straight
/// right-hand routes.
///
/// This includes real acceleration and braking, stopping for signals,
/// same-lane queueing behind a leader, don't-block-the-box exit checks for
/// multi-intersection layouts, and safe entry spawning. Layer 07:
/// routes run into the drawn extension beyond the core and cars spawn
/// and despawn just outside the current visible world rect (never
/// popping in at the frame edge at wide/tall/small window sizes); the
/// extension is prepopulated at startup and whenever a resize reveals
/// new city. Layer 12 adds pedestrians on every generated crosswalk
/// and the drifting cloud shadow, updated with the same scaled
/// deltaTime so Pause/+/- affect them exactly like traffic. Layer 13
/// adds measured statistics (passed cars, average stopped wait, queue)
/// and Rush Hour: higher demand plus a 9 s green (never shorter, so
/// pedestrian safety holds), toggled with P. Turning is a later step.
/// </summary>
public sealed class TrafficSimulation
{
    // Traffic demand scales with the number of entry routes, capped so a
    // dense layout remains a readable simulation rather than a gridlock demo.
    private readonly int _normalTargetCarCount;
    private readonly float _normalSpawnInterval;
    // Layer 13 Rush Hour demand: half again the normal target (still
    // under the hard fleet cap) and half the spawn interval. Entry is
    // still the same safe off-screen check, so denser never overlaps.
    private int TargetCarCount => RushHour
        ? Math.Min(MaximumCars, (int)Math.Ceiling(_normalTargetCarCount * 1.5f))
        : _normalTargetCarCount;
    private float SpawnInterval =>
        RushHour ? _normalSpawnInterval * 0.5f : _normalSpawnInterval;
    private const float Acceleration = 55f;          // px/s^2
    private const float MaximumBraking = 140f;       // px/s^2
    private const float ComfortableBraking = 90f;    // px/s^2, braking-curve shape
    private const float StoppedBumperGap = 16f;      // visible gap in a queue
    private const float MinimumCentreGap = Car.Length + 14f;
    private const float SpawnClearDistance = Car.Length + 47f;
    // Centre distance from a stop point until the rear bumper has cleared
    // the far side of the intersecting road: stop centre to the road,
    // 140 px across it, plus half the car length.
    private const float IntersectionClearanceDistance =
        ApproachGeometry.StopCentreBeforeRoad + City.RoadWidth + Car.Length * 0.5f;

    // Spawn/despawn this far beyond the visible rect edge, so a car
    // body (72 px) is fully off-screen when it appears/disappears.
    private const float OffScreenMargin = 90f;
    private const int MaximumCars = 44;
    private const float MaxSubstep = 1f / 120f;

    // Yellow dilemma-zone rule: a driver needs reaction distance plus
    // comfortable braking distance to stop before the line. Inside that
    // distance, stopping would require harsh braking, so the car is
    // committed to proceed provided it can still cross the stop line
    // before yellow ends. Outside it, the car brakes comfortably and
    // stops for the red. See docs/DECISIONS.md D-31.
    private const float YellowReactionTime = 0.9f;        // seconds
    private const float YellowComfortableBraking = 45f;   // px/s^2, gentle stop
    private const float YellowSafetyMargin = 8f;          // px
    private const float YellowCrossingTimeMargin = 0.12f; // seconds

    private readonly TrafficNetwork _network;
    private readonly PedestrianSystem _pedestrians;
    private readonly CloudShadow _cloudShadow = new();
    private readonly List<Car> _cars = new();
    private int _nextRouteIndex;
    private int _nextColourIndex;
    private int _nextVehicleIndex;
    private int _nextSpeedIndex;
    private float _spawnTimer;
    private readonly Dictionary<Car, float> _yellowCommitments = new();
    // Layer 13 pedestrian clearance: seconds each clock has been held
    // at the end of all-red for a crosser still in the road.
    private readonly Dictionary<Intersection, float> _clearanceHold = new();
    private const float MaxClearanceHoldSeconds = 15f;

    private VisibleWorldRect _visibleRect;

    public TrafficSimulation(City city, VisibleWorldRect? visibleRect = null)
    {
        _network = new TrafficNetwork(city);
        _pedestrians = new PedestrianSystem(city);
        _visibleRect = visibleRect ?? VisibleWorldRect.Core(City.Width, City.Height);
        _normalTargetCarCount = Math.Clamp(_network.StraightRoutes.Count * 3, 14, 36);
        _normalSpawnInterval = _network.StraightRoutes.Count > 4 ? 0.6f : 1.0f;
        BuildInitialCars();
        // Populate the extension the initial window already reveals, so
        // a wide/tall first frame is not empty outside the core.
        Prepopulate(_visibleRect, VisibleWorldRect.Core(City.Width, City.Height));
    }

    public VisibleWorldRect VisibleRect => _visibleRect;

    /// <summary>
    /// Called by the window whenever the framebuffer size changes. If
    /// the resize reveals new city, prepopulate the newly visible
    /// extension (clear of existing cars) instead of leaving it empty
    /// until traffic happens to drive in. Shrinking needs no work:
    /// cars beyond the new exit edge despawn off-screen, cars on the
    /// entry side simply drive in.
    /// </summary>
    public void SetVisibleRect(VisibleWorldRect rect)
    {
        bool expands = rect.X0 < _visibleRect.X0 - 1f || rect.X1 > _visibleRect.X1 + 1f ||
                       rect.Y0 < _visibleRect.Y0 - 1f || rect.Y1 > _visibleRect.Y1 + 1f;
        VisibleWorldRect previous = _visibleRect;
        _visibleRect = rect;
        if (expands)
            Prepopulate(rect, previous);
    }

    public IReadOnlyList<Car> Cars => _cars;
    /// <summary>Layer 12: one pedestrian per generated crosswalk.</summary>
    public PedestrianSystem Pedestrians => _pedestrians;
    /// <summary>Layer 12: slowest scene motion, wraps at the visible edge.</summary>
    public CloudShadow CloudShadow => _cloudShadow;
    public IReadOnlyList<Route> Routes => _network.StraightRoutes;
    public IReadOnlyList<Intersection> Intersections => _network.Intersections;
    public int TotalSpawned { get; private set; }
    public int TotalDespawned { get; private set; }

    /// <summary>Layer 13: Rush Hour demand + 9 s green while true.</summary>
    public bool RushHour { get; private set; }

    /// <summary>
    /// Layer 13 statistic: cars that have completed their route and
    /// left the city (the same count as TotalDespawned).
    /// </summary>
    public int PassedCars => TotalDespawned;

    private float _passedWaitSeconds;

    /// <summary>
    /// Layer 13 statistic: mean stopped wait of the cars that have
    /// left, in simulation seconds. A car's wait accumulates only
    /// while its speed is under 5 px/s (queued/stopped, not merely
    /// slowing); 0 until the first car leaves. Pause freezes it with
    /// the simulation and +/- scales it, because it is measured in
    /// scaled simulation time.
    /// </summary>
    public float AverageWaitSeconds =>
        PassedCars > 0 ? _passedWaitSeconds / PassedCars : 0f;

    /// <summary>Cars currently stopped/queued (speed under 5 px/s).</summary>
    public int QueueCount => _cars.Count(car => car.Speed < 5f);

    /// <summary>Current demand target, for HUD/tests.</summary>
    public int DemandTarget => TargetCarCount;
    public int TotalYellowCommitments { get; private set; }
    /// <summary>Scaled simulation seconds since construction/reset.</summary>
    public float SimulationTime { get; private set; }
    public int MaximumCarCount => MaximumCars;

    public void Update(float deltaTime)
    {
        if (deltaTime <= 0f)
            return;

        // Clamp a long frame hitch, then substep so braking and queue gaps
        // stay stable even if the display frame rate drops.
        float remaining = Math.Min(deltaTime, 0.1f);
        while (remaining > 0f)
        {
            float step = Math.Min(remaining, MaxSubstep);
            UpdateStep(step);
            remaining -= step;
        }
    }

    /// <summary>
    /// Layer 11 add-car command. Reuses the exact safe-entry spawn used
    /// by automatic demand: the car appears off-screen only when the
    /// entry is clear, and the hard fleet cap is never exceeded.
    /// With a preferred route (mouse click on a road) only that
    /// route's entry is tried, so the car really joins the clicked
    /// road or the command is refused; without one, entries are tried
    /// in round-robin order.
    /// </summary>
    /// <returns>True when a car was actually added.</returns>
    public bool TryAddCar(Route? preferredRoute = null)
    {
        if (_cars.Count >= MaximumCars)
            return false;
        return TrySpawnCar(preferredRoute);
    }

    /// <summary>
    /// Layer 11 force-signal command. With no argument every
    /// intersection ends its current green early (preserving phase
    /// stagger); with an argument only that intersection does. Yellow
    /// and all-red always run in full — see SignalClock.RequestAdvance.
    /// </summary>
    /// <returns>How many greens were shortened (0 while clearing).</returns>
    public int ForceSignal(Intersection? only = null)
    {
        int advanced = 0;
        foreach (Intersection intersection in _network.Intersections)
        {
            if (only is not null && intersection != only)
                continue;
            if (intersection.Signals.RequestAdvance())
                advanced++;
        }
        return advanced;
    }

    /// <summary>
    /// Layer 13 Rush Hour toggle (P key). Demand changes at once;
    /// each signal clock lengthens its green to 9 s at its next cycle
    /// boundary (6 s again when switched off), so a green already
    /// running — and any pedestrian crossing against it — is never
    /// truncated. Yellow and all-red never change.
    /// </summary>
    /// <returns>The new Rush Hour state.</returns>
    public bool ToggleRushHour()
    {
        RushHour = !RushHour;
        float green = RushHour
            ? SignalClock.RushGreenTime
            : SignalClock.NormalGreenTime;
        foreach (Intersection intersection in _network.Intersections)
            intersection.Signals.RequestGreenDuration(green);
        // Denser demand should not wait out a normal-mode timer.
        _spawnTimer = Math.Min(_spawnTimer, SpawnInterval);
        return RushHour;
    }

    /// <summary>
    /// Deterministic reset: same initial cars, signal phases, counters
    /// and extension prepopulation as a fresh simulation with the
    /// current visible rect.
    /// </summary>
    public void Reset()
    {
        _cars.Clear();
        _yellowCommitments.Clear();
        _clearanceHold.Clear();
        _nextRouteIndex = 0;
        _nextColourIndex = 0;
        _nextVehicleIndex = 0;
        _nextSpeedIndex = 0;
        _spawnTimer = 0f;
        TotalSpawned = 0;
        TotalDespawned = 0;
        TotalYellowCommitments = 0;
        SimulationTime = 0f;
        RushHour = false;
        _passedWaitSeconds = 0f;
        _pedestrians.Reset();
        _cloudShadow.Reset();
        foreach (Intersection intersection in _network.Intersections)
            intersection.Signals.Reset();
        BuildInitialCars();
        Prepopulate(_visibleRect, VisibleWorldRect.Core(City.Width, City.Height));
    }

    /// <summary>Intersection whose box (with a click margin) contains
    /// the world point, or null. Used by mouse picking.</summary>
    public Intersection? IntersectionAt(float worldX, float worldY, float margin = 90f) =>
        _network.Intersections.FirstOrDefault(intersection =>
            worldX >= intersection.VerticalRoad.X0 - margin &&
            worldX <= intersection.VerticalRoad.X1 + margin &&
            worldY >= intersection.HorizontalRoad.Y0 - margin &&
            worldY <= intersection.HorizontalRoad.Y1 + margin);

    /// <summary>Nearest route lane within click distance of the world
    /// point, or null when the click was not on a road.</summary>
    public Route? RouteAt(float worldX, float worldY, float maxDistance = 55f)
    {
        Route? best = null;
        float bestDistance = maxDistance;
        foreach (Route route in _network.StraightRoutes)
        {
            float distance = route.IsEastWest
                ? Math.Abs(worldY - route.Start.Y)
                : Math.Abs(worldX - route.Start.X);
            bool alongRoad = route.IsEastWest
                ? worldX >= Math.Min(route.Start.X, route.End.X) &&
                  worldX <= Math.Max(route.Start.X, route.End.X)
                : worldY >= Math.Min(route.Start.Y, route.End.Y) &&
                  worldY <= Math.Max(route.Start.Y, route.End.Y);
            if (alongRoad && distance < bestDistance)
            {
                best = route;
                bestDistance = distance;
            }
        }
        return best;
    }

    private void UpdateStep(float deltaTime)
    {
        SimulationTime += deltaTime;
        foreach (Intersection intersection in _network.Intersections)
        {
            // Pedestrian clearance interval (Layer 13, matters in
            // Rush Hour spillback): if a crosser is still in the road
            // when all-red would end, hold the clock at the boundary
            // instead of giving the conflicting axis green over them.
            // The hold is capped so a crosser blocked by the very
            // queue waiting for that green cannot deadlock the city:
            // after the cap the green releases, the queue moves, and
            // the crosser detours/clears behind it.
            SignalClock clock = intersection.Signals;
            bool atBoundary =
                clock.Phase >= clock.AxisDuration - 0.05f &&
                clock.Phase < clock.AxisDuration ||
                clock.Phase >= clock.CycleDuration - 0.05f;
            // Any active crosser, not only one already over the
            // carriageway: a crosser delayed on the setback by the
            // corner crowd must not step into the road just as the
            // conflicting green starts.
            bool crosserInRoad = _pedestrians.Pedestrians.Any(ped =>
                ped.IsCrossing &&
                ped.ActiveCrossing?.Intersection == intersection);
            float held = _clearanceHold.GetValueOrDefault(intersection);
            if (atBoundary && crosserInRoad &&
                held < MaxClearanceHoldSeconds)
            {
                _clearanceHold[intersection] = held + deltaTime;
                continue;
            }
            if (!crosserInRoad)
                _clearanceHold[intersection] = 0f;
            clock.Update(deltaTime);
        }

        // Layer 12: pedestrians start against the new signal phase and
        // the car positions at the start of the step; the cloud drifts
        // and wraps against the current visible rect. Both use this
        // same scaled deltaTime, so Pause freezes them with traffic.
        _pedestrians.Update(deltaTime, _cars);
        _cloudShadow.Update(deltaTime, _visibleRect);

        // Snapshot leaders and yellow-commitment before anything moves.
        var leaders = new Dictionary<Car, Car?>();
        foreach (var group in _cars.GroupBy(car => car.Route))
        {
            Car? leader = null;
            foreach (Car car in group.OrderByDescending(car => car.Distance))
            {
                leaders[car] = leader;
                leader = car;
            }
        }

        var previousDistance = _cars.ToDictionary(car => car, car => car.Distance);

        // Decide yellow commitment front-to-back: a follower may only
        // commit behind a leader that is itself committed or already
        // clear, never behind a leader that is stopping at the line.
        var committedOnYellow = new Dictionary<Car, bool>();
        foreach (var group in _cars.GroupBy(car => car.Route))
        {
            Car? leader = null;
            bool leaderCommitted = false;
            foreach (Car car in group.OrderByDescending(car => car.Distance))
            {
                bool committed = IsCommittedOnYellow(car, leader, leaderCommitted);
                committedOnYellow[car] = committed;
                leader = car;
                leaderCommitted = committed;
            }
        }
        var proposedDistance = new Dictionary<Car, float>();

        foreach (Car car in _cars)
        {
            float targetSpeed = TargetSpeed(car, leaders[car], committedOnYellow[car]);
            car.Speed = MoveTowards(car.Speed, targetSpeed, deltaTime);
            proposedDistance[car] = car.Distance + car.Speed * deltaTime;
        }

        // Apply hard safety limits front-to-back on every route. The braking
        // curve should normally stop the car smoothly before these limits;
        // they exist so a follower can never pass through its leader and a
        // car can never cross a red stop line.
        foreach (var group in _cars.GroupBy(car => car.Route))
        {
            Car? leader = null;
            foreach (Car car in group.OrderByDescending(car => previousDistance[car]))
            {
                float next = proposedDistance[car];
                next = ApplySignalLimit(car, leader, previousDistance[car], next, committedOnYellow[car]);

                if (leader is not null)
                {
                    float limit = leader.Distance - MinimumCentreGap;
                    if (next > limit)
                    {
                        next = limit;
                        car.Speed = Math.Min(car.Speed, leader.Speed);
                    }
                }

                car.Distance = Math.Max(previousDistance[car], next);
                leader = car;
            }
        }

        // Layer 13 wait statistic: stopped time only (see
        // AverageWaitSeconds), accumulated in scaled sim seconds.
        foreach (Car car in _cars)
            if (car.Speed < 5f)
                car.WaitSeconds += deltaTime;

        var leaving = _cars.Where(car =>
            car.Distance >= Math.Min(car.Route.Length, ExitDistance(car.Route)))
            .ToList();
        foreach (Car car in leaving)
        {
            _cars.Remove(car);
            _passedWaitSeconds += car.WaitSeconds;
        }
        TotalDespawned += leaving.Count;
        foreach (Car gone in _yellowCommitments.Keys.Where(car => !_cars.Contains(car)).ToList())
            _yellowCommitments.Remove(gone);

        _spawnTimer -= deltaTime;
        if (_cars.Count < TargetCarCount && _spawnTimer <= 0f)
        {
            TrySpawnCar();
            _spawnTimer = SpawnInterval;
        }
    }

    private float TargetSpeed(Car car, Car? leader, bool committedOnYellow)
    {
        float target = car.CruiseSpeed;

        SignalStop? stop = NextStop(car);
        if (stop is not null &&
            ((!IsGreen(car, stop.Value) && !committedOnYellow) ||
             IsExitBlocked(car, leader, stop.Value) ||
             IsIntersectionOccupied(car, stop.Value)))
        {
            float remaining = Math.Max(stop.Value.Distance - car.Distance, 0f);
            float signalLimit = remaining < 2f
                ? 0f
                : MathF.Sqrt(2f * ComfortableBraking * Math.Max(remaining - 1f, 0f));
            target = Math.Min(target, signalLimit);
        }

        if (leader is not null)
        {
            float bumperGap = leader.Distance - car.Distance - Car.Length;
            float leaderLimit = leader.Speed +
                MathF.Sqrt(2f * ComfortableBraking * Math.Max(bumperGap - StoppedBumperGap, 0f));
            if (bumperGap <= StoppedBumperGap)
                leaderLimit = Math.Min(leaderLimit, leader.Speed);
            target = Math.Min(target, leaderLimit);
        }

        return Math.Max(target, 0f);
    }

    private static float MoveTowards(float speed, float target, float deltaTime)
    {
        if (target > speed)
            return Math.Min(speed + Acceleration * deltaTime, target);
        return Math.Max(speed - MaximumBraking * deltaTime, target);
    }

    private static bool IsGreen(Car car, SignalStop stop) =>
        car.Route.IsEastWest
            ? stop.Intersection.Signals.EastWestGreen
            : stop.Intersection.Signals.NorthSouthGreen;

    private static bool IsYellow(Car car, SignalStop stop) =>
        car.Route.IsEastWest
            ? stop.Intersection.Signals.EastWestYellow
            : stop.Intersection.Signals.NorthSouthYellow;

    private static SignalStop? NextStop(Car car)
    {
        foreach (SignalStop stop in car.Route.SignalStops)
        {
            if (car.Distance < stop.Distance)
                return stop;
        }
        return null;
    }

    /// <summary>
    /// Yellow dilemma-zone decision.
    ///
    /// A car proceeds on yellow only when all of these hold:
    /// 1. It is inside the distance it would need to stop comfortably:
    ///    reaction distance (speed x 0.9 s) + gentle braking
    ///    distance (speed^2 / (2 x 45 px/s^2)) + an 8 px margin.
    ///    Farther away than that, it can stop comfortably, so it does.
    /// 2. At its current speed it can still cross the stop line before
    ///    yellow ends, with a small time margin, so commitment never
    ///    causes a red entry. The following all-red interval then lets
    ///    it clear the box before cross traffic gets green.
    /// 3. The exit is not blocked, no perpendicular car is still in the
    ///    box, and any leader ahead is itself committed or already
    ///    clear enough that this car will not be trapped behind a
    ///    stopping leader inside the intersection.
    ///
    /// The decision is latched per car/stop so a committed car does not
    /// change its mind halfway and brake in the box. Cars already past
    /// the stop line have no next stop at that intersection and simply
    /// continue clearing, subject to the leader ahead.
    /// </summary>
    private bool IsCommittedOnYellow(Car car, Car? leader, bool leaderCommitted)
    {
        SignalStop? stop = NextStop(car);
        if (stop is null)
        {
            _yellowCommitments.Remove(car);
            return false;
        }

        if (!IsYellow(car, stop.Value))
        {
            // Commitment only ever applies during yellow. If red arrives
            // before the line is crossed, the normal signal limit stops
            // the car instead of letting it enter on red.
            _yellowCommitments.Remove(car);
            return false;
        }

        if (IsExitBlocked(car, leader, stop.Value) ||
            IsIntersectionOccupied(car, stop.Value))
        {
            _yellowCommitments.Remove(car);
            return false;
        }

        if (_yellowCommitments.TryGetValue(car, out float committedStop) &&
            Math.Abs(committedStop - stop.Value.Distance) < 0.01f)
        {
            return true;
        }

        // A queued or crawling car does not start through on yellow.
        if (car.Speed < 20f)
            return false;

        float remaining = stop.Value.Distance - car.Distance;
        float phase = stop.Value.Intersection.Signals.Phase;
        SignalClock clock = stop.Value.Intersection.Signals;
        float yellowRemaining = car.Route.IsEastWest
            ? clock.GreenDuration + SignalClock.YellowTime - phase
            : clock.AxisDuration + clock.GreenDuration + SignalClock.YellowTime - phase;
        if (!IsInYellowDilemmaZone(car.Speed, remaining, yellowRemaining))
            return false;
        float timeToStopLine = remaining / Math.Max(car.Speed, 1f);

        if (leader is not null && leader.Distance <= stop.Value.Distance && !leaderCommitted)
            return false;

        if (leader is not null)
        {
            // The leader must still be far enough ahead when this car
            // reaches the line; otherwise committing would trap it
            // behind the leader inside the box.
            float leaderDistanceAtCrossing =
                leader.Distance + leader.Speed * timeToStopLine;
            if (leaderDistanceAtCrossing < stop.Value.Distance + MinimumCentreGap)
                return false;
        }

        _yellowCommitments[car] = stop.Value.Distance;
        TotalYellowCommitments++;
        return true;
    }

    /// <summary>
    /// Pure dilemma-zone predicate, exercised directly by the self-test:
    /// proceed only when the car is too close to stop gently yet can
    /// still cross the stop line before yellow ends.
    /// </summary>
    public static bool IsInYellowDilemmaZone(
        float speed, float remainingToStopLine, float yellowRemaining)
    {
        if (speed < 20f || remainingToStopLine <= 0f)
            return false;
        float comfortableStoppingDistance =
            speed * YellowReactionTime +
            speed * speed / (2f * YellowComfortableBraking) +
            YellowSafetyMargin;
        if (remainingToStopLine > comfortableStoppingDistance)
            return false;
        float timeToStopLine = remainingToStopLine / speed;
        return timeToStopLine <= yellowRemaining - YellowCrossingTimeMargin;
    }

    /// <summary>
    /// Don't block the box: do not enter an intersection unless the leader
    /// has left enough room beyond it for this car to clear completely.
    /// This matters when queues spill back between nearby intersections.
    /// </summary>
    private static bool IsExitBlocked(Car car, Car? leader, SignalStop stop)
    {
        // At the last intersection on a route there is no downstream
        // signal queue to spill back into the box.
        bool hasDownstreamStop = car.Route.SignalStops.Any(
            other => other.Distance > stop.Distance);
        if (!hasDownstreamStop || leader is null || leader.Distance <= stop.Distance)
            return false;

        float requiredLeaderDistance =
            stop.Distance + IntersectionClearanceDistance + MinimumCentreGap;
        // Do not rely on the leader's current speed: it may brake for the
        // next intersection and stop with this car still in the box.
        // (A relaxed predictive version was tested on this branch and
        // produced cars stopped inside the box in 2x2/3x2, so the
        // conservative rule stays.)
        return leader.Distance < requiredLeaderDistance;
    }

    /// <summary>
    /// Intersection reservation: even on green, do not enter while a
    /// perpendicular car body is still clearing the box. This protects
    /// short blocks in dense layouts, where a car stopping for the next
    /// signal can otherwise remain across the previous intersection.
    /// </summary>
    private bool IsIntersectionOccupied(Car car, SignalStop stop)
    {
        Intersection intersection = stop.Intersection;
        float x0 = intersection.VerticalRoad.X0 - Car.Width * 0.5f;
        float x1 = intersection.VerticalRoad.X1 + Car.Width * 0.5f;
        float y0 = intersection.HorizontalRoad.Y0 - Car.Width * 0.5f;
        float y1 = intersection.HorizontalRoad.Y1 + Car.Width * 0.5f;

        return _cars.Any(other =>
            other != car &&
            other.Route.IsEastWest != car.Route.IsEastWest &&
            other.Position.X > x0 && other.Position.X < x1 &&
            other.Position.Y > y0 && other.Position.Y < y1);
    }

    private float ApplySignalLimit(
        Car car, Car? leader, float previous, float next, bool committedOnYellow)
    {
        foreach (SignalStop stop in car.Route.SignalStops)
        {
            bool committedHere = committedOnYellow && IsYellow(car, stop);
            if (previous < stop.Distance && next > stop.Distance && !committedHere &&
                (!IsGreen(car, stop) || IsExitBlocked(car, leader, stop) ||
                 IsIntersectionOccupied(car, stop)))
            {
                car.Speed = 0f;
                return stop.Distance;
            }
        }

        return next;
    }

    private void BuildInitialCars()
    {
        // Deterministic placements spread over every configured route, not
        // just the first intersection. Each route starts with a car before
        // its first stop (plus a queued follower where space allows) and a
        // car already clear beyond its last intersection.
        for (int routeIndex = 0; routeIndex < _network.StraightRoutes.Count; routeIndex++)
        {
            Route route = _network.StraightRoutes[routeIndex];
            float firstStop = route.SignalStops[0].Distance;
            float lastStop = route.SignalStops[^1].Distance;
            float beforeStop = Math.Max(70f, firstStop - 190f);
            var candidates = new List<float> { beforeStop };

            float queuedFollower = beforeStop - 170f;
            if (queuedFollower >= 70f)
                candidates.Add(queuedFollower);

            float beyondLastIntersection = Math.Min(
                route.Length - 140f,
                lastStop + IntersectionClearanceDistance + 60f);
            if (candidates.All(distance => Math.Abs(distance - beyondLastIntersection) > 90f))
                candidates.Add(beyondLastIntersection);

            foreach (float distance in candidates.OrderBy(distance => distance))
            {
                float cruiseSpeed = 82f + ((routeIndex + _cars.Count) % 5) * 4f;
                _cars.Add(CreateCar(route, distance, cruiseSpeed));
            }
        }

        _nextRouteIndex = _cars.Count % _network.StraightRoutes.Count;
    }

    /// <summary>Route distance where the route enters the visible rect.</summary>
    private float EntryDistance(Route route) => route.Heading switch
    {
        Heading.East => _visibleRect.X0 - route.Start.X,
        Heading.West => route.Start.X - _visibleRect.X1,
        Heading.South => _visibleRect.Y0 - route.Start.Y,
        _ => route.Start.Y - _visibleRect.Y1
    };

    /// <summary>Route distance where the route leaves the visible rect,
    /// plus the off-screen margin: despawn happens past this point.</summary>
    private float ExitDistance(Route route)
    {
        float exit = route.Heading switch
        {
            Heading.East => _visibleRect.X1 - route.Start.X,
            Heading.West => route.Start.X - _visibleRect.X0,
            Heading.South => _visibleRect.Y1 - route.Start.Y,
            _ => route.Start.Y - _visibleRect.Y0
        };
        return exit + OffScreenMargin;
    }

    private bool TrySpawnCar(Route? preferredRoute = null)
    {
        // Try each entry once, preferred route first. Spawn just
        // outside the visible rect so the car drives in from off-screen
        // at any window aspect. If every entry is blocked, wait instead
        // of forcing a car on top of another one.
        var order = new List<Route>();
        if (preferredRoute is not null)
            order.Add(preferredRoute);
        for (int attempt = 0;
             preferredRoute is null && attempt < _network.StraightRoutes.Count;
             attempt++)
        {
            Route candidate = _network.StraightRoutes[
                (_nextRouteIndex + attempt) % _network.StraightRoutes.Count];
            if (!order.Contains(candidate))
                order.Add(candidate);
        }

        foreach (Route route in order)
        {
            _nextRouteIndex =
                (_network.StraightRoutes.ToList().IndexOf(route) + 1) %
                _network.StraightRoutes.Count;

            float spawnDistance = Math.Max(0f, EntryDistance(route) - OffScreenMargin);
            bool entryClear = _cars
                .Where(car => car.Route == route)
                .All(car => car.Distance > spawnDistance + SpawnClearDistance ||
                            car.Distance < spawnDistance - MinimumCentreGap);

            if (!entryClear)
                continue;

            float cruiseSpeed = 82f + (_nextSpeedIndex++ % 5) * 4f;
            _cars.Add(CreateCar(route, spawnDistance, cruiseSpeed, cruiseSpeed * 0.65f));
            TotalSpawned++;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Place cars along the parts of each route that lie inside
    /// <paramref name="rect"/> but outside <paramref name="alreadyPopulated"/>
    /// (the core at startup, the previous rect after a resize). Cars
    /// are spaced out, kept clear of existing same-route cars, of
    /// intersection boxes, and of stop-line queue areas.
    /// </summary>
    private void Prepopulate(VisibleWorldRect rect, VisibleWorldRect alreadyPopulated)
    {
        for (int routeIndex = 0; routeIndex < _network.StraightRoutes.Count; routeIndex++)
        {
            Route route = _network.StraightRoutes[routeIndex];
            float entry = EntryDistanceFor(route, rect);
            float exit = ExitDistanceFor(route, rect);
            float offset = 140f + (routeIndex % 3) * 90f;

            for (float distance = entry + offset; distance < exit - 80f; distance += 340f)
            {
                if (_cars.Count >= MaximumCars)
                    return;
                if (distance < 40f || distance > route.Length - 40f)
                    continue;

                var position = route.PointAt(distance);
                if (alreadyPopulated.Contains(position.X, position.Y))
                    continue;
                if (_cars.Any(car => car.Route == route &&
                        Math.Abs(car.Distance - distance) < 180f))
                    continue;
                bool inBox = _network.Intersections.Any(intersection =>
                    position.X > intersection.VerticalRoad.X0 - 40f &&
                    position.X < intersection.VerticalRoad.X1 + 40f &&
                    position.Y > intersection.HorizontalRoad.Y0 - 40f &&
                    position.Y < intersection.HorizontalRoad.Y1 + 40f);
                if (inBox)
                    continue;
                bool nearStop = route.SignalStops.Any(stop =>
                    distance > stop.Distance - 120f && distance < stop.Distance + 70f);
                if (nearStop)
                    continue;

                float cruiseSpeed = 82f + ((routeIndex + _cars.Count) % 5) * 4f;
                _cars.Add(CreateCar(route, distance, cruiseSpeed));
            }
        }
    }

    private static float EntryDistanceFor(Route route, VisibleWorldRect rect) =>
        route.Heading switch
        {
            Heading.East => rect.X0 - route.Start.X,
            Heading.West => route.Start.X - rect.X1,
            Heading.South => rect.Y0 - route.Start.Y,
            _ => route.Start.Y - rect.Y1
        };

    private static float ExitDistanceFor(Route route, VisibleWorldRect rect) =>
        route.Heading switch
        {
            Heading.East => rect.X1 - route.Start.X,
            Heading.West => route.Start.X - rect.X0,
            Heading.South => rect.Y1 - route.Start.Y,
            _ => route.Start.Y - rect.Y0
        };

    private Car CreateCar(Route route, float distance, float cruiseSpeed,
        float? initialSpeed = null)
    {
        // Period-24 deterministic fleet: mostly ordinary cars, with
        // taxi/police rare enough not to become a costume parade.
        VehicleType[] pattern =
        {
            VehicleType.Sedan, VehicleType.Hatchback, VehicleType.Sedan,
            VehicleType.Suv, VehicleType.Sedan, VehicleType.Van,
            VehicleType.Hatchback, VehicleType.Sedan, VehicleType.Suv,
            VehicleType.Sedan, VehicleType.Taxi, VehicleType.Hatchback,
            VehicleType.Sedan, VehicleType.Suv, VehicleType.Sedan,
            VehicleType.Van, VehicleType.Hatchback, VehicleType.Sedan,
            VehicleType.Suv, VehicleType.Sedan, VehicleType.Police,
            VehicleType.Hatchback, VehicleType.Sedan, VehicleType.Suv
        };
        VehicleType type = pattern[_nextVehicleIndex++ % pattern.Length];
        OpenTK.Mathematics.Color4 colour = type switch
        {
            VehicleType.Taxi => Palette.TaxiYellow,
            VehicleType.Police => Palette.PoliceWhite,
            VehicleType.Van => Palette.VanSilver,
            _ => NextColour()
        };
        float speedFactor = type switch
        {
            VehicleType.Van => 0.92f,
            VehicleType.Suv => 0.97f,
            VehicleType.Hatchback => 1.03f,
            _ => 1f
        };
        return new Car(route, distance, cruiseSpeed * speedFactor, colour,
            initialSpeed, type);
    }

    private OpenTK.Mathematics.Color4 NextColour()
    {
        var colour = Palette.Cars[_nextColourIndex % Palette.Cars.Length];
        _nextColourIndex++;
        return colour;
    }
}

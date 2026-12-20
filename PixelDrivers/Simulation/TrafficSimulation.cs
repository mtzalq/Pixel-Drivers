using PixelDrivers.Scene;

namespace PixelDrivers.Simulation;

/// <summary>
/// Owns the cars for the configured city and advances them along straight
/// right-hand routes.
///
/// This includes real acceleration and braking, stopping for signals,
/// same-lane queueing behind a leader, don't-block-the-box exit checks for
/// multi-intersection layouts, and safe entry spawning. Turning,
/// pedestrians, and the HUD are later steps.
/// </summary>
public sealed class TrafficSimulation
{
    // Traffic demand scales with the number of entry routes, capped so a
    // dense layout remains a readable simulation rather than a gridlock demo.
    private readonly int _targetCarCount;
    private readonly float _spawnInterval;
    private const float Acceleration = 55f;          // px/s^2
    private const float MaximumBraking = 140f;       // px/s^2
    private const float ComfortableBraking = 90f;    // px/s^2, braking-curve shape
    private const float StoppedBumperGap = 16f;      // visible gap in a queue
    private const float MinimumCentreGap = Car.Length + 14f;
    private const float SpawnClearDistance = Car.Length + 47f;
    // Centre distance from a stop point until the rear bumper has cleared
    // the far side of the intersecting road: 107 px to the road, 140 px
    // across it, plus half the car length.
    private const float IntersectionClearanceDistance = 107f + City.RoadWidth + Car.Length * 0.5f;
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
    private readonly List<Car> _cars = new();
    private int _nextRouteIndex;
    private int _nextColourIndex;
    private int _nextSpeedIndex;
    private float _spawnTimer;
    private readonly Dictionary<Car, float> _yellowCommitments = new();

    public TrafficSimulation(City city)
    {
        _network = new TrafficNetwork(city);
        _targetCarCount = Math.Clamp(_network.StraightRoutes.Count * 3, 14, 36);
        _spawnInterval = _network.StraightRoutes.Count > 4 ? 0.6f : 1.0f;
        BuildInitialCars();
    }

    public IReadOnlyList<Car> Cars => _cars;
    public IReadOnlyList<Route> Routes => _network.StraightRoutes;
    public IReadOnlyList<Intersection> Intersections => _network.Intersections;
    public int TotalSpawned { get; private set; }
    public int TotalDespawned { get; private set; }
    public int TotalYellowCommitments { get; private set; }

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

    private void UpdateStep(float deltaTime)
    {
        foreach (Intersection intersection in _network.Intersections)
            intersection.Signals.Update(deltaTime);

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

        int before = _cars.Count;
        _cars.RemoveAll(car => car.Distance >= car.Route.Length);
        TotalDespawned += before - _cars.Count;
        foreach (Car gone in _yellowCommitments.Keys.Where(car => !_cars.Contains(car)).ToList())
            _yellowCommitments.Remove(gone);

        _spawnTimer -= deltaTime;
        if (_cars.Count < _targetCarCount && _spawnTimer <= 0f)
        {
            TrySpawnCar();
            _spawnTimer = _spawnInterval;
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
        float yellowRemaining = car.Route.IsEastWest
            ? SignalClock.GreenTime + SignalClock.YellowTime - phase
            : SignalClock.AxisTime + SignalClock.GreenTime + SignalClock.YellowTime - phase;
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
                _cars.Add(new Car(route, distance, cruiseSpeed, NextColour()));
            }
        }

        _nextRouteIndex = _cars.Count % _network.StraightRoutes.Count;
    }

    private void TrySpawnCar()
    {
        // Try each entry once. If every entry is blocked, wait instead of
        // forcing a car on top of another one.
        for (int attempt = 0; attempt < _network.StraightRoutes.Count; attempt++)
        {
            Route route = _network.StraightRoutes[_nextRouteIndex];
            _nextRouteIndex = (_nextRouteIndex + 1) % _network.StraightRoutes.Count;

            bool entryClear = _cars
                .Where(car => car.Route == route)
                .All(car => car.Distance > SpawnClearDistance);

            if (!entryClear)
                continue;

            float cruiseSpeed = 82f + (_nextSpeedIndex++ % 5) * 4f;
            _cars.Add(new Car(route, 0f, cruiseSpeed, NextColour(), cruiseSpeed * 0.65f));
            TotalSpawned++;
            return;
        }
    }

    private OpenTK.Mathematics.Color4 NextColour()
    {
        var colour = Palette.Cars[_nextColourIndex % Palette.Cars.Length];
        _nextColourIndex++;
        return colour;
    }
}

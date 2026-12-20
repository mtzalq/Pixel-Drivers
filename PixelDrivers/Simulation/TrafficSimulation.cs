using PixelDrivers.Scene;

namespace PixelDrivers.Simulation;

/// <summary>
/// Owns the cars for the single-intersection scene and advances them along
/// four straight right-hand routes.
///
/// This step includes real acceleration and braking, stopping for signals,
/// same-lane queueing behind a leader, and safe entry spawning. Turning,
/// pedestrians, and the HUD are later steps.
/// </summary>
public sealed class TrafficSimulation
{
    private const int TargetCarCount = 14;
    private const float SpawnInterval = 1.0f;
    private const float Acceleration = 55f;          // px/s^2
    private const float MaximumBraking = 140f;       // px/s^2
    private const float ComfortableBraking = 90f;    // px/s^2, braking-curve shape
    private const float StoppedBumperGap = 16f;      // visible gap in a queue
    private const float MinimumCentreGap = Car.Length + 14f;
    private const float SpawnClearDistance = Car.Length + 47f;
    private const float MaxSubstep = 1f / 120f;

    private readonly TrafficNetwork _network;
    private readonly List<Car> _cars = new();
    private int _nextRouteIndex;
    private int _nextColourIndex;
    private int _nextSpeedIndex;
    private float _spawnTimer;

    public TrafficSimulation(City city)
    {
        _network = new TrafficNetwork(city);
        BuildInitialCars();
    }

    public IReadOnlyList<Car> Cars => _cars;
    public IReadOnlyList<Route> Routes => _network.StraightRoutes;
    public IReadOnlyList<Intersection> Intersections => _network.Intersections;
    public int TotalSpawned { get; private set; }
    public int TotalDespawned { get; private set; }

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
        var committedOnYellow = _cars.ToDictionary(car => car, IsCommittedOnYellow);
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
                next = ApplySignalLimit(car, previousDistance[car], next, committedOnYellow[car]);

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
        if (stop is not null && !IsGreen(car, stop.Value) && !committedOnYellow)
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
    /// A car on yellow proceeds only when it is too close to stop
    /// comfortably before the line. The following all-red interval gives it
    /// time to clear before cross traffic gets green.
    /// </summary>
    private bool IsCommittedOnYellow(Car car)
    {
        SignalStop? stop = NextStop(car);
        if (stop is null)
            return false;
        if (!IsYellow(car, stop.Value))
            return false;

        float remaining = stop.Value.Distance - car.Distance;
        float maximumBrakingStoppingDistance =
            car.Speed * car.Speed / (2f * MaximumBraking) + 4f;

        // Proceed only if stopping is no longer physically comfortable
        // with maximum braking and the stop line itself will be crossed
        // before yellow ends. Otherwise brake for the red.
        float phase = stop.Value.Intersection.Signals.Phase;
        float yellowRemaining = car.Route.IsEastWest
            ? SignalClock.GreenTime + SignalClock.YellowTime - phase
            : SignalClock.AxisTime + SignalClock.GreenTime + SignalClock.YellowTime - phase;
        return remaining <= maximumBrakingStoppingDistance &&
               remaining <= Math.Max(car.Speed, 1f) * Math.Max(yellowRemaining, 0f);
    }

    private float ApplySignalLimit(Car car, float previous, float next, bool committedOnYellow)
    {
        if (committedOnYellow)
            return next;

        foreach (SignalStop stop in car.Route.SignalStops)
        {
            if (previous < stop.Distance && next > stop.Distance && !IsGreen(car, stop))
            {
                car.Speed = 0f;
                return stop.Distance;
            }
        }

        return next;
    }

    private void BuildInitialCars()
    {
        // Deterministic placements: east-west starts on green while the
        // north-south approaches brake into visible queues, then discharge.
        // Route order is east, west, south, north.
        (int Route, float Distance, float CruiseSpeed)[] placements =
        {
            (0, 120f, 92f), (0, 430f, 84f), (0, 760f, 96f), (0, 1120f, 88f),
            (1, 180f, 90f), (1, 470f, 82f), (1, 1010f, 94f), (1, 1300f, 86f),
            (2, 70f, 88f), (2, 210f, 84f), (2, 720f, 92f),
            (3, 80f, 86f), (3, 220f, 90f), (3, 730f, 84f)
        };

        foreach (var (routeIndex, distance, cruiseSpeed) in placements)
        {
            Route route = _network.StraightRoutes[routeIndex];
            _cars.Add(new Car(route, distance, cruiseSpeed, NextColour()));
        }

        _nextRouteIndex = placements.Length % _network.StraightRoutes.Count;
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

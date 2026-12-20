using PixelDrivers.Scene;

namespace PixelDrivers.Simulation;

/// <summary>
/// Headless logic soak test: dotnet run --project PixelDrivers -- --self-test
/// Runs ten simulated minutes and checks queue gaps, red-light behaviour,
/// cross-traffic conflict points, queue formation/discharge, and spawning.
/// </summary>
public static class SelfTest
{
    public static int Run()
    {
        var simulation = new TrafficSimulation(new City());
        const float deltaTime = 1f / 60f;
        const int frames = 10 * 60 * 60;

        int overlapViolations = 0;
        int redCrossings = 0;
        int yellowCrossings = 0;
        int conflictViolations = 0;
        int queueObservations = 0;
        int dischargedCars = 0;
        int maxCars = 0;
        float minimumBumperGap = float.MaxValue;

        var wasStoppedInQueue = new HashSet<Car>();
        var countedDischarge = new HashSet<Car>();

        // Actual lane-crossing points, as route distances for each heading.
        // East y=535 crosses south x=765 then north x=835.
        // West y=465 crosses north x=835 then south x=765.
        // South x=765 crosses west y=465 then east y=535.
        // North x=835 crosses east y=535 then west y=465.
        var conflictPoints = new[]
        {
            (Heading.East, 825f, Heading.South, 525f),
            (Heading.East, 895f, Heading.North, 525f),
            (Heading.West, 825f, Heading.North, 595f),
            (Heading.West, 895f, Heading.South, 595f)
        };
        const float conflictHalfExtent = Car.Length * 0.5f + Car.Width * 0.5f;

        for (int frame = 0; frame < frames; frame++)
        {
            var before = simulation.Cars.ToDictionary(car => car, car => car.Distance);
            SignalClock signals = simulation.Intersections[0].Signals;
            bool eastWestGreen = signals.EastWestGreen;
            bool eastWestYellow = signals.EastWestYellow;
            bool northSouthGreen = signals.NorthSouthGreen;
            bool northSouthYellow = signals.NorthSouthYellow;

            simulation.Update(deltaTime);
            maxCars = Math.Max(maxCars, simulation.Cars.Count);

            foreach (Car car in simulation.Cars)
            {
                if (!before.TryGetValue(car, out float previous))
                    continue;

                foreach (SignalStop stop in car.Route.SignalStops)
                {
                    if (previous < stop.Distance && car.Distance >= stop.Distance)
                    {
                        bool green = car.Route.IsEastWest ? eastWestGreen : northSouthGreen;
                        bool yellow = car.Route.IsEastWest ? eastWestYellow : northSouthYellow;
                        if (yellow) yellowCrossings++;
                        else if (!green) redCrossings++;
                    }
                }
            }

            foreach (var group in simulation.Cars.GroupBy(car => car.Route))
            {
                Car? leader = null;
                foreach (Car car in group.OrderByDescending(car => car.Distance))
                {
                    if (leader is not null)
                    {
                        float bumperGap = leader.Distance - car.Distance - Car.Length;
                        minimumBumperGap = Math.Min(minimumBumperGap, bumperGap);
                        if (bumperGap < 13.9f)
                            overlapViolations++;

                        bool stoppedInQueue = car.Speed < 1f && bumperGap < 30f;
                        if (stoppedInQueue)
                        {
                            queueObservations++;
                            wasStoppedInQueue.Add(car);
                        }
                        else if (wasStoppedInQueue.Contains(car) && car.Speed > 20f &&
                                 countedDischarge.Add(car))
                        {
                            dischargedCars++;
                        }
                    }
                    leader = car;
                }
            }

            foreach (var (headingA, distanceA, headingB, distanceB) in conflictPoints)
            {
                bool aOccupies = simulation.Cars.Any(car =>
                    car.Route.Heading == headingA &&
                    Math.Abs(car.Distance - distanceA) < conflictHalfExtent);
                bool bOccupies = simulation.Cars.Any(car =>
                    car.Route.Heading == headingB &&
                    Math.Abs(car.Distance - distanceB) < conflictHalfExtent);
                if (aOccupies && bOccupies)
                    conflictViolations++;
            }
        }

        bool routesOk = simulation.Routes.Count == 4 && simulation.Intersections.Count == 1;
        bool passed = routesOk &&
                      overlapViolations == 0 &&
                      redCrossings == 0 &&
                      conflictViolations == 0 &&
                      queueObservations > 0 &&
                      dischargedCars > 0 &&
                      simulation.TotalSpawned > 0 &&
                      simulation.TotalDespawned > 0;

        Console.WriteLine($"SELF-TEST {(passed ? "PASS" : "FAIL")}");
        Console.WriteLine($"simulated=600s routes={simulation.Routes.Count} intersections={simulation.Intersections.Count} maxCars={maxCars}");
        Console.WriteLine($"minimumBumperGap={minimumBumperGap:0.0}px overlapViolations={overlapViolations}");
        Console.WriteLine($"redCrossings={redCrossings} yellowCommittedCrossings={yellowCrossings} conflictViolations={conflictViolations}");
        Console.WriteLine($"queueObservations={queueObservations} dischargedCars={dischargedCars}");
        Console.WriteLine($"spawned={simulation.TotalSpawned} despawned={simulation.TotalDespawned}");
        return passed ? 0 : 1;
    }
}

using PixelDrivers.Graphics;
using PixelDrivers.Scene;

namespace PixelDrivers.Simulation;

/// <summary>
/// Headless logic soak tests: dotnet run --project PixelDrivers -- --self-test
///
/// Runs the default one-intersection layout, Wenza's 2x2 layout, denser
/// 3x2 and 3x3 layouts, and Wenza's 4x2 (8 intersections). Each layout
/// first checks marking/signal consistency (exactly one arrow, signal
/// face, stop line, and crosswalk per approach, generated from the road
/// lists), then queue gaps, red-light behaviour,
/// yellow dilemma-zone entries, cars stopped inside an intersection box,
/// geometric car overlap/conflicts, queue formation/discharge, and
/// spawn/despawn. This verifies scaling for the tested layouts; it does not
/// claim that arbitrarily dense road spacing will remain readable or free
/// of queue spillback.
/// </summary>
public static class SelfTest
{
    private sealed record Layout(string Name, City City, int SimulatedSeconds);

    private sealed record Result(
        Layout Layout,
        int Routes,
        int Intersections,
        int MaxCars,
        float MinimumBumperGap,
        int OverlapViolations,
        int RedCrossings,
        int YellowCrossings,
        int YellowCommitments,
        int StoppedInIntersectionObservations,
        int ConflictViolations,
        int QueueObservations,
        int DischargedCars,
        int Spawned,
        int Despawned)
    {
        public bool Passed =>
            OverlapViolations == 0 &&
            RedCrossings == 0 &&
            YellowCrossings > 0 &&
            StoppedInIntersectionObservations == 0 &&
            ConflictViolations == 0 &&
            QueueObservations > 0 &&
            DischargedCars > 0 &&
            Spawned > 0 &&
            Despawned > 0;
    }

    public static int Run()
    {
        var layouts = new[]
        {
            new Layout("default-1x1", new City(), 600),
            new Layout(
                "wenza-2x2",
                new City(
                    new[] { (420f, 560f), (1040f, 1180f) },
                    new[] { (280f, 420f), (660f, 800f) }),
                600),
            new Layout(
                "dense-3x2",
                new City(
                    new[] { (300f, 440f), (730f, 870f), (1160f, 1300f) },
                    new[] { (280f, 420f), (660f, 800f) }),
                300),
            new Layout(
                "wenza-4x2",
                new City(
                    new[] { (210f, 350f), (530f, 670f), (850f, 990f), (1170f, 1310f) },
                    new[] { (280f, 420f), (660f, 800f) }),
                300),
            new Layout(
                "dense-3x3",
                new City(
                    new[] { (300f, 440f), (730f, 870f), (1160f, 1300f) },
                    new[] { (180f, 320f), (430f, 570f), (680f, 820f) }),
                300)
        };

        // Direct dilemma-zone cases: a fast car close to the line
        // proceeds; a far car, a slow car, and a car that cannot cross
        // before red all stop.
        bool dilemmaPassed =
            TrafficSimulation.IsInYellowDilemmaZone(90f, 80f, 1.5f) &&
            !TrafficSimulation.IsInYellowDilemmaZone(90f, 220f, 2.0f) &&
            !TrafficSimulation.IsInYellowDilemmaZone(30f, 80f, 2.0f) &&
            !TrafficSimulation.IsInYellowDilemmaZone(90f, 80f, 0.5f);
        Console.WriteLine(
            $"SELF-TEST yellow-dilemma-cases {(dilemmaPassed ? "PASS" : "FAIL")} " +
            "closeFast=proceed far=stop slow=stop cannotCrossBeforeRed=stop");

        // Letterbox viewport math: wide, tall, exact, and odd sizes
        // must keep the 1600x1000 aspect ratio, centred, never stretched.
        bool viewportPassed =
            LetterboxViewport.Calculate(1920, 800, City.Width, City.Height) ==
                new LetterboxViewport(320, 0, 1280, 800) &&
            LetterboxViewport.Calculate(800, 1200, City.Width, City.Height) ==
                new LetterboxViewport(0, 350, 800, 500) &&
            LetterboxViewport.Calculate(640, 400, City.Width, City.Height) ==
                new LetterboxViewport(0, 0, 640, 400) &&
            LetterboxViewport.Calculate(1000, 700, City.Width, City.Height) ==
                new LetterboxViewport(0, 37, 1000, 625) &&
            LetterboxViewport.Calculate(0, 0, City.Width, City.Height) ==
                new LetterboxViewport(0, 0, 0, 0);
        Console.WriteLine(
            $"SELF-TEST letterbox-viewport {(viewportPassed ? "PASS" : "FAIL")} " +
            "wide=pillarbox tall=letterbox exact=full odd=centred");

        bool allPassed = dilemmaPassed && viewportPassed;
        foreach (Layout layout in layouts)
        {
            bool consistent = CheckConsistency(layout, out string consistencyDetail);
            allPassed &= consistent;
            Console.WriteLine(
                $"SELF-TEST {layout.Name} consistency {(consistent ? "PASS" : "FAIL")} " +
                consistencyDetail);

            Result result = RunLayout(layout);
            allPassed &= result.Passed;
            Console.WriteLine(
                $"SELF-TEST {layout.Name} {(result.Passed ? "PASS" : "FAIL")} " +
                $"simulated={layout.SimulatedSeconds}s routes={result.Routes} " +
                $"intersections={result.Intersections} maxCars={result.MaxCars}");
            Console.WriteLine(
                $"  minimumBumperGap={result.MinimumBumperGap:0.0}px " +
                $"overlapViolations={result.OverlapViolations} " +
                $"redCrossings={result.RedCrossings} " +
                $"yellowCommittedCrossings={result.YellowCrossings} " +
                $"yellowCommitments={result.YellowCommitments} " +
                $"stoppedInIntersection={result.StoppedInIntersectionObservations} " +
                $"conflictViolations={result.ConflictViolations}");
            Console.WriteLine(
                $"  queueObservations={result.QueueObservations} " +
                $"dischargedCars={result.DischargedCars} " +
                $"spawned={result.Spawned} despawned={result.Despawned}");
        }

        Console.WriteLine($"SELF-TEST {(allPassed ? "PASS" : "FAIL")}");
        return allPassed ? 0 : 1;
    }

    /// <summary>
    /// Consistency rule (D-35): every approach of every intersection
    /// must have exactly one generated arrow, signal face, stop line,
    /// and crosswalk, whatever roads were configured. Also checks the
    /// arrow/face sit in the correct right-hand lane, the face spans
    /// only that lane, arrows stay inside the map, rounded corners are
    /// 4 per intersection, and no building overlaps a road.
    /// </summary>
    private static bool CheckConsistency(Layout layout, out string detail)
    {
        City city = layout.City;
        int intersections = city.Intersections.Count;
        int expected = 4 * intersections;
        var faces = SignalHeadRenderer.GetFaces(city.Intersections);

        bool countsOk =
            city.ApproachMarkings.Count == expected &&
            faces.Count == expected &&
            city.RoundedCornerCount == expected &&
            city.CentreLineSegmentCount > 0 &&
            city.EdgeLineSegmentCount > 0;

        bool uniqueOk =
            city.ApproachMarkings
                .Select(m => (m.IntersectionId, m.Direction)).Distinct().Count() == expected &&
            faces.Select(f => (f.IntersectionId, f.Direction)).Distinct().Count() == expected;

        bool geometryOk = true;
        foreach (ApproachMarking marking in city.ApproachMarkings)
        {
            var face = faces.Single(f =>
                f.IntersectionId == marking.IntersectionId &&
                f.Direction == marking.Direction);
            Intersection intersection = city.Intersections.Single(
                i => i.Id == marking.IntersectionId);

            // Arrow and face centred in the same right-hand lane.
            bool laneOk = marking.Direction switch
            {
                ApproachDirection.Eastbound =>
                    Math.Abs(marking.ArrowCentre.Y - (intersection.CenterY + 35f)) < 0.01f &&
                    Math.Abs(face.Centre.Y - marking.ArrowCentre.Y) < 0.01f,
                ApproachDirection.Westbound =>
                    Math.Abs(marking.ArrowCentre.Y - (intersection.CenterY - 35f)) < 0.01f &&
                    Math.Abs(face.Centre.Y - marking.ArrowCentre.Y) < 0.01f,
                ApproachDirection.Southbound =>
                    Math.Abs(marking.ArrowCentre.X - (intersection.CenterX - 35f)) < 0.01f &&
                    Math.Abs(face.Centre.X - marking.ArrowCentre.X) < 0.01f,
                _ =>
                    Math.Abs(marking.ArrowCentre.X - (intersection.CenterX + 35f)) < 0.01f &&
                    Math.Abs(face.Centre.X - marking.ArrowCentre.X) < 0.01f
            };

            bool insideMap =
                marking.ArrowCentre.X >= 0f && marking.ArrowCentre.X <= City.Width &&
                marking.ArrowCentre.Y >= 0f && marking.ArrowCentre.Y <= City.Height &&
                marking.ArrowLength >= 20f && marking.ArrowWidth >= 22f;

            // Face spans its 70 px lane only, never the opposing lane.
            bool spanOk = face.Span <= 70f;

            geometryOk &= laneOk && insideMap && spanOk;
        }

        bool buildingsOk = city.BuildingRects.All(building =>
            city.VerticalRoads.All(road =>
                building.X1 <= road.X0 || building.X0 >= road.X1) &&
            city.HorizontalRoads.All(road =>
                building.Y1 <= road.Y0 || building.Y0 >= road.Y1));

        int compact = city.ApproachMarkings.Count(m => m.CompactChevron);
        detail =
            $"intersections={intersections} approaches={expected} " +
            $"arrows={city.ApproachMarkings.Count} signals={faces.Count} " +
            $"stopLines={city.ApproachMarkings.Count} crosswalks={city.ApproachMarkings.Count} " +
            $"roundedCorners={city.RoundedCornerCount} compactChevrons={compact} " +
            $"centreLineSegments={city.CentreLineSegmentCount} " +
            $"edgeLineSegments={city.EdgeLineSegmentCount} " +
            $"buildings={city.BuildingRects.Count} buildingsClearOfRoads={buildingsOk}";
        return countsOk && uniqueOk && geometryOk && buildingsOk;
    }

    private static Result RunLayout(Layout layout)
    {
        var simulation = new TrafficSimulation(layout.City);
        const float deltaTime = 1f / 60f;
        int frames = layout.SimulatedSeconds * 60;

        int overlapViolations = 0;
        int redCrossings = 0;
        int yellowCrossings = 0;
        int stoppedInIntersectionObservations = 0;
        int conflictViolations = 0;
        int queueObservations = 0;
        int dischargedCars = 0;
        int maxCars = 0;
        float minimumBumperGap = float.MaxValue;

        var wasStoppedInQueue = new HashSet<Car>();
        var countedDischarge = new HashSet<Car>();

        for (int frame = 0; frame < frames; frame++)
        {
            var before = simulation.Cars.ToDictionary(car => car, car => car.Distance);
            var signalStates = simulation.Intersections.ToDictionary(
                intersection => intersection,
                intersection => (
                    intersection.Signals.EastWestGreen,
                    intersection.Signals.EastWestYellow,
                    intersection.Signals.NorthSouthGreen,
                    intersection.Signals.NorthSouthYellow));

            simulation.Update(deltaTime);
            maxCars = Math.Max(maxCars, simulation.Cars.Count);

            foreach (Car car in simulation.Cars)
            {
                if (!before.TryGetValue(car, out float previous))
                    continue;

                foreach (SignalStop stop in car.Route.SignalStops)
                {
                    if (previous >= stop.Distance || car.Distance < stop.Distance)
                        continue;

                    var state = signalStates[stop.Intersection];
                    bool green = car.Route.IsEastWest ? state.EastWestGreen : state.NorthSouthGreen;
                    bool yellow = car.Route.IsEastWest ? state.EastWestYellow : state.NorthSouthYellow;
                    if (yellow) yellowCrossings++;
                    else if (!green) redCrossings++;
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

            // No car may come to a stop with its centre inside an
            // intersection box: yellow commitment, don't-block-the-box,
            // and reservation exist precisely to prevent that.
            foreach (Car car in simulation.Cars)
            {
                if (car.Speed >= 1f)
                    continue;
                var position = car.Position;
                bool insideBox = simulation.Intersections.Any(intersection =>
                    position.X > intersection.VerticalRoad.X0 &&
                    position.X < intersection.VerticalRoad.X1 &&
                    position.Y > intersection.HorizontalRoad.Y0 &&
                    position.Y < intersection.HorizontalRoad.Y1);
                if (insideBox)
                    stoppedInIntersectionObservations++;
            }

            conflictViolations += CountGeometricConflicts(simulation.Cars);
        }

        return new Result(
            layout,
            simulation.Routes.Count,
            simulation.Intersections.Count,
            maxCars,
            minimumBumperGap,
            overlapViolations,
            redCrossings,
            yellowCrossings,
            simulation.TotalYellowCommitments,
            stoppedInIntersectionObservations,
            conflictViolations,
            queueObservations,
            dischargedCars,
            simulation.TotalSpawned,
            simulation.TotalDespawned);
    }

    /// <summary>
    /// Axis-aligned car-body overlap check. Cars only travel horizontally
    /// or vertically in this layer, so their oriented bodies are exact
    /// axis-aligned rectangles in world space.
    /// </summary>
    private static int CountGeometricConflicts(IReadOnlyList<Car> cars)
    {
        int conflicts = 0;
        for (int i = 0; i < cars.Count; i++)
        {
            var a = cars[i];
            var aPosition = a.Position;
            float aHalfX = a.Route.IsEastWest ? Car.Length * 0.5f : Car.Width * 0.5f;
            float aHalfY = a.Route.IsEastWest ? Car.Width * 0.5f : Car.Length * 0.5f;

            for (int j = i + 1; j < cars.Count; j++)
            {
                var b = cars[j];
                if (a.Route == b.Route)
                    continue; // same-lane gap is checked separately

                var bPosition = b.Position;
                float bHalfX = b.Route.IsEastWest ? Car.Length * 0.5f : Car.Width * 0.5f;
                float bHalfY = b.Route.IsEastWest ? Car.Width * 0.5f : Car.Length * 0.5f;

                bool overlaps =
                    Math.Abs(aPosition.X - bPosition.X) < aHalfX + bHalfX - 0.5f &&
                    Math.Abs(aPosition.Y - bPosition.Y) < aHalfY + bHalfY - 0.5f;
                if (overlaps)
                    conflicts++;
            }
        }
        return conflicts;
    }
}

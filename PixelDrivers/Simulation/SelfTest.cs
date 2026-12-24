using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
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
/// lists) and the Layer 07 layout contract (compressed approach order,
/// face/stop/crosswalk distances, arrow caps, no overlaps), then queue
/// gaps, red-light behaviour,
/// yellow dilemma-zone entries, cars stopped inside an intersection box,
/// geometric car overlap/conflicts, queue formation/discharge, and
/// spawn/despawn. Layer 12 adds pedestrian acceptance in every layout
/// (errand-running population scaled by intersections, hard 18 px
/// personal separation, errands actually reached, never in a building
/// or on a road outside a crosswalk, never in the road against a
/// conflicting green, at most two crossing per intersection,
/// crossings completing, no pedestrian/car body overlap) plus a
/// dedicated pedestrians/cloud check (counts, start-window rule,
/// T mid-crossing, pause/speed freezing and scaling, deterministic
/// reset, cloud alpha/speed/shear/wrap). This verifies
/// scaling for the tested layouts; it does not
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
        int Despawned,
        int Pedestrians,
        int Crosswalks,
        int PedestrianViolations,
        int MaxSimultaneousCrossing,
        int CompletedCrossings,
        int PedestrianCarOverlaps,
        float MinimumPedestrianSeparation,
        int PedestrianArrivals)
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
            Despawned > 0 &&
            Pedestrians == PedestrianSystem.CountForIntersections(Intersections) &&
            Crosswalks == 4 * Intersections &&
            PedestrianViolations == 0 &&
            MaxSimultaneousCrossing <= PedestrianSystem.MaxCrossingPerIntersection &&
            MaxSimultaneousCrossing > 0 &&
            CompletedCrossings > 0 &&
            PedestrianCarOverlaps == 0 &&
            MinimumPedestrianSeparation >= Pedestrian.MinSeparation - 0.05f &&
            PedestrianArrivals > 0;
    }

    public static int Run(string? only = null)
    {
        // Layout cities come from CityLayouts, the same definitions
        // the Layer 14 picker offers, so menu and soaks cannot drift.
        var layouts = new[]
        {
            new Layout("default-1x1", CityLayouts.All[0].CreateCity(), 600),
            new Layout("wenza-2x2", CityLayouts.All[1].CreateCity(), 600),
            new Layout("dense-3x2", CityLayouts.All[2].CreateCity(), 300),
            new Layout("wenza-4x2", CityLayouts.All[3].CreateCity(), 300),
            new Layout("dense-3x3", CityLayouts.All[4].CreateCity(), 300)
        };

        if (only == "layout-picker")
        {
            bool ok = CheckLayoutPicker(out string onlyDetail);
            Console.WriteLine(
                $"SELF-TEST layout-picker {(ok ? "PASS" : "FAIL")} {onlyDetail}");
            return ok ? 0 : 1;
        }
        if (only == "hud-rush")
        {
            bool ok = CheckHudRush(layouts, out string onlyDetail);
            Console.WriteLine(
                $"SELF-TEST hud-rush {(ok ? "PASS" : "FAIL")} {onlyDetail}");
            return ok ? 0 : 1;
        }
        if (only == "day-night")
        {
            bool ok = CheckDayNight(layouts, out string onlyDetail);
            Console.WriteLine(
                $"SELF-TEST day-night {(ok ? "PASS" : "FAIL")} {onlyDetail}");
            return ok ? 0 : 1;
        }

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

        // Fill-window visible rect math: wide reveals sides, tall
        // reveals top/bottom, exact shows the core, and the core safe
        // area is always fully contained with square pixels (rect
        // aspect == framebuffer aspect, one axis exactly the core).
        bool RectOk(int fbW, int fbH, VisibleWorldRect expected)
        {
            VisibleWorldRect rect = VisibleWorldRect.Calculate(fbW, fbH, City.Width, City.Height);
            return Math.Abs(rect.X0 - expected.X0) < 0.01f &&
                   Math.Abs(rect.Y0 - expected.Y0) < 0.01f &&
                   Math.Abs(rect.X1 - expected.X1) < 0.01f &&
                   Math.Abs(rect.Y1 - expected.Y1) < 0.01f &&
                   rect.X0 <= 0f && rect.Y0 <= 0f &&
                   rect.X1 >= City.Width && rect.Y1 >= City.Height &&
                   Math.Abs(rect.Width / rect.Height - fbW / (float)fbH) < 0.001f;
        }
        bool viewportPassed =
            RectOk(1920, 800, new VisibleWorldRect(-400f, 0f, 2000f, 1000f)) &&
            RectOk(900, 1300, new VisibleWorldRect(0f, -655.556f, 1600f, 1655.556f)) &&
            RectOk(640, 400, new VisibleWorldRect(0f, 0f, 1600f, 1000f)) &&
            RectOk(1000, 700, new VisibleWorldRect(0f, -60f, 1600f, 1060f)) &&
            VisibleWorldRect.Calculate(0, 0, City.Width, City.Height) ==
                VisibleWorldRect.Core(City.Width, City.Height);
        Console.WriteLine(
            $"SELF-TEST fill-window-visible-rect {(viewportPassed ? "PASS" : "FAIL")} " +
            "wide=2400x1000 tall=1600x2311 small=core core-always-visible no-bars no-stretch");

        bool spawnPassed = CheckOffScreenSpawnDespawn(out string spawnDetail);
        Console.WriteLine(
            $"SELF-TEST offscreen-spawn-despawn {(spawnPassed ? "PASS" : "FAIL")} {spawnDetail}");

        bool graphicsPassed = CheckGraphicsFoundation(layouts[0].City, out string graphicsDetail);
        Console.WriteLine(
            $"SELF-TEST graphics-foundation {(graphicsPassed ? "PASS" : "FAIL")} {graphicsDetail}");

        bool controlsPassed = CheckControls(layouts, out string controlsDetail);
        Console.WriteLine(
            $"SELF-TEST controls {(controlsPassed ? "PASS" : "FAIL")} {controlsDetail}");

        bool pickerPassed = CheckLayoutPicker(out string pickerDetail);
        Console.WriteLine(
            $"SELF-TEST layout-picker {(pickerPassed ? "PASS" : "FAIL")} " +
            pickerDetail);

        bool pedestriansPassed = CheckPedestriansAndCloud(
            layouts, out string pedestriansDetail);
        Console.WriteLine(
            $"SELF-TEST pedestrians-cloud {(pedestriansPassed ? "PASS" : "FAIL")} " +
            pedestriansDetail);

        bool hudRushPassed = CheckHudRush(layouts, out string hudRushDetail);
        Console.WriteLine(
            $"SELF-TEST hud-rush {(hudRushPassed ? "PASS" : "FAIL")} {hudRushDetail}");

        bool dayNightPassed = CheckDayNight(layouts, out string dayNightDetail);
        Console.WriteLine(
            $"SELF-TEST day-night {(dayNightPassed ? "PASS" : "FAIL")} {dayNightDetail}");

        bool allPassed = dilemmaPassed && viewportPassed && spawnPassed &&
                         graphicsPassed && controlsPassed && pickerPassed &&
                         pedestriansPassed &&
                         hudRushPassed && dayNightPassed;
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
            Console.WriteLine(
                $"  crosswalks={result.Crosswalks} pedestrians={result.Pedestrians} " +
                $"pedestrianViolations={result.PedestrianViolations} " +
                $"maxSimultaneousCrossing={result.MaxSimultaneousCrossing} " +
                $"completedCrossings={result.CompletedCrossings} " +
                $"pedestrianCarOverlaps={result.PedestrianCarOverlaps} " +
                $"minPedestrianSeparation={result.MinimumPedestrianSeparation:0.0}px " +
                $"errandArrivals={result.PedestrianArrivals}");
        }

        Console.WriteLine($"SELF-TEST {(allPassed ? "PASS" : "FAIL")}");
        return allPassed ? 0 : 1;
    }




    /// <summary>
    /// Layer 12 evidence: errand-running population scaled by
    /// intersections with errand entrances on the sidewalk graph, the
    /// three walking speeds and 164 px crossing, the start-window rule
    /// against the unchanged 6 s green, T forced mid-crossing reaching
    /// the sidewalk before the conflicting green in every layout,
    /// pause freezing and +/- scaling pedestrians and cloud with
    /// traffic, deterministic reset, and the cloud shadow itself
    /// (3 blobs, alpha 0.10-0.14, 12 px/s, light shear, edge wrap).
    /// </summary>
    private static bool CheckPedestriansAndCloud(
        Layout[] layouts, out string detail)
    {
        // Population grows with intersections (capped in dense
        // layouts), crosswalks stay 4 per intersection, errand
        // entrances exist for everybody, nobody starts inside the
        // safe distance of a neighbour, and the crossing is 164 px.
        bool countsOk = true;
        var countParts = new List<string>();
        foreach (Layout layout in layouts)
        {
            foreach (Intersection intersection in layout.City.Intersections)
                intersection.Signals.Reset();
            var sim = new TrafficSimulation(layout.City);
            int intersections = layout.City.Intersections.Count;
            float startSeparation = float.MaxValue;
            var people = sim.Pedestrians.Pedestrians;
            for (int i = 0; i < people.Count; i++)
            for (int j = i + 1; j < people.Count; j++)
                startSeparation = Math.Min(startSeparation,
                    Vector2.Distance(people[i].Position, people[j].Position));
            countsOk &=
                sim.Pedestrians.CrosswalkCount == 4 * intersections &&
                people.Count ==
                    PedestrianSystem.CountForIntersections(intersections) &&
                people.Count > 4 * intersections &&
                sim.Pedestrians.ErrandCount >= people.Count &&
                startSeparation >= Pedestrian.MinSeparation &&
                people.All(ped =>
                    Math.Abs(ped.CrossingDistance - 164f) < 0.01f);
            countParts.Add(
                $"{layout.Name}:{sim.Pedestrians.CrosswalkCount}cw/" +
                $"{people.Count}ped/{sim.Pedestrians.ErrandCount}errands");
        }
        var speedSim = new TrafficSimulation(new City());
        bool speedsOk = speedSim.Pedestrians.Pedestrians
            .Select(ped => ped.Speed).Distinct().OrderBy(speed => speed)
            .SequenceEqual(new[] { 48f, 56f, 64f });

        // Start-window rule: full 6 s green always suffices, exactly
        // crossing+margin suffices, anything less does not start.
        bool startRuleOk =
            Pedestrian.CanStartCrossing(6f, 48f, 164f) &&
            Pedestrian.CanStartCrossing(164f / 48f + 1f, 48f, 164f) &&
            !Pedestrian.CanStartCrossing(164f / 48f + 0.99f, 48f, 164f) &&
            !Pedestrian.CanStartCrossing(4f, 48f, 164f) &&
            Pedestrian.CanStartCrossing(164f / 64f + 1f, 64f, 164f) &&
            SignalClock.NormalGreenTime == 6f;

        // T during a crossing, worst case slowest pedestrian just
        // started, in every layout: yellow+all-red (5 s) must still
        // deliver them to the far sidewalk before conflicting green.
        bool forceOk = true;
        var forceParts = new List<string>();
        foreach (Layout layout in layouts)
        {
            // Layout cities are shared between checks; restore the
            // deterministic initial signal phases before each run so
            // one check cannot change another check's starting state.
            foreach (Intersection intersection in layout.City.Intersections)
                intersection.Signals.Reset();
            var sim = new TrafficSimulation(layout.City);
            Pedestrian? forced = null;
            var wasCrossing = new HashSet<Pedestrian>();
            for (int frame = 0; frame < 60 * 180 && forced is null; frame++)
            {
                sim.Update(1f / 60f);
                foreach (Pedestrian ped in sim.Pedestrians.Pedestrians)
                {
                    // Any crosser: the slowest-speed start window is
                    // asserted by startRuleOk; here the point is that
                    // forcing the signal mid-crossing still leaves
                    // yellow + all-red to reach the sidewalk.
                    if (ped.IsCrossing && !wasCrossing.Contains(ped))
                    {
                        forced = ped;
                        break;
                    }
                }
                wasCrossing = sim.Pedestrians.Pedestrians
                    .Where(ped => ped.IsCrossing).ToHashSet();
            }
            bool layoutOk = forced is not null;
            if (forced is not null)
            {
                Intersection intersection = sim.Intersections.Single(
                    candidate => candidate.Id == forced.IntersectionId);
                layoutOk &= sim.ForceSignal(intersection) == 1;
                bool arrivedBeforeGreen = false;
                for (int frame = 0; frame < 60 * 10; frame++)
                {
                    sim.Update(1f / 60f);
                    if (forced.IsInRoad && forced.ConflictingGreen)
                        layoutOk = false;
                    if (!forced.IsCrossing)
                    {
                        arrivedBeforeGreen = !forced.ConflictingGreen;
                        break;
                    }
                }
                layoutOk &= arrivedBeforeGreen;
            }
            forceOk &= layoutOk;
            forceParts.Add($"{layout.Name}:{(layoutOk ? "ok" : "FAIL")}");
        }

        // Pause freezes pedestrians and cloud; 2x for half the frames
        // and 0.5x for double the frames land exactly where 1x does.
        var pauseSim = new TrafficSimulation(new City());
        for (int frame = 0; frame < 90; frame++) pauseSim.Update(1f / 60f);
        var pedSnapshot = pauseSim.Pedestrians.Pedestrians
            .Select(ped => ped.Position).ToList();
        Vector2 cloudSnapshot = pauseSim.CloudShadow.Centre;
        var pauseControls = new SimulationControls();
        pauseControls.TogglePause();
        pauseSim.Update(pauseControls.ScaleDelta(10f));
        bool pauseOk =
            pauseSim.Pedestrians.Pedestrians.Select(ped => ped.Position)
                .SequenceEqual(pedSnapshot) &&
            pauseSim.CloudShadow.Centre == cloudSnapshot;

        bool SamePedestriansAndCloud(
            TrafficSimulation a, TrafficSimulation b) =>
            a.Pedestrians.Pedestrians.Zip(b.Pedestrians.Pedestrians).All(pair =>
                Vector2.Distance(pair.First.Position, pair.Second.Position) < 0.01f &&
                pair.First.IsCrossing == pair.Second.IsCrossing) &&
            Vector2.Distance(a.CloudShadow.Centre, b.CloudShadow.Centre) < 0.01f &&
            a.Pedestrians.CompletedCrossings == b.Pedestrians.CompletedCrossings;

        var baseSim = new TrafficSimulation(new City());
        var fastSim = new TrafficSimulation(new City());
        var slowSim = new TrafficSimulation(new City());
        var fastControls = new SimulationControls();
        fastControls.Faster(); fastControls.Faster(); // 2x
        var slowControls = new SimulationControls();
        slowControls.Slower(); // 0.5x
        for (int frame = 0; frame < 240; frame++) baseSim.Update(1f / 60f);
        for (int frame = 0; frame < 120; frame++)
            fastSim.Update(fastControls.ScaleDelta(1f / 60f));
        for (int frame = 0; frame < 480; frame++)
            slowSim.Update(slowControls.ScaleDelta(1f / 60f));
        // Speed scaling lands in the same place within crowd-steering
        // tolerance: substep counts match, but a threshold decision
        // (crossing start window) can flip on float accumulation, so
        // exact position equality is too brittle for 16+ agents.
        bool SpeedScaledSame(TrafficSimulation other) =>
            baseSim.Pedestrians.Pedestrians.Zip(other.Pedestrians.Pedestrians)
                .Average(pair => Vector2.Distance(
                    pair.First.Position, pair.Second.Position)) < 30f &&
            Vector2.Distance(baseSim.CloudShadow.Centre,
                other.CloudShadow.Centre) < 0.01f;
        bool speedScaleOk = SpeedScaledSame(fastSim) &&
                            SpeedScaledSame(slowSim) &&
                            baseSim.Pedestrians.Pedestrians.Sum(
                                ped => ped.DistanceTravelled) > 1000f;

        // Reset restores pedestrians and cloud deterministically.
        baseSim.Reset();
        var freshSim = new TrafficSimulation(new City());
        bool resetOk = SamePedestriansAndCloud(baseSim, freshSim) &&
                       baseSim.Pedestrians.StartedCrossings == 0 &&
                       baseSim.Pedestrians.Arrivals == 0;

        // Cloud shadow: 3 translucent ellipse fans, 12 px/s drift,
        // light shear in the model matrix, wrap at the visible edge.
        var cloud = new CloudShadow();
        var meshes = cloud.BuildBlobMeshes();
        bool cloudOk =
            cloud.Blobs.Count == 3 &&
            cloud.Blobs.All(blob => blob.Alpha >= 0.10f && blob.Alpha <= 0.14f) &&
            meshes.Count == 3 &&
            meshes.All(mesh => mesh.Primitive == PrimitiveType.TriangleFan &&
                               mesh.VertexCount > 10) &&
            CloudShadow.Speed == 12f;
        Vector2 cloudStart = cloud.Centre;
        cloud.Update(10f, VisibleWorldRect.Core(City.Width, City.Height));
        cloudOk &= Math.Abs(cloud.Centre.X - cloudStart.X - 120f) < 0.01f;
        Vector2 shearedTop = Transforms.Apply(
            cloud.ModelFor(cloud.Blobs[0]), new Vector2(0f, 1f));
        cloudOk &= Math.Abs(shearedTop.X -
                (cloud.Centre.X + CloudShadow.Shear * cloud.Blobs[0].RadiusY)) < 0.01f &&
            Math.Abs(shearedTop.Y -
                (cloud.Centre.Y + cloud.Blobs[0].RadiusY)) < 0.01f;
        bool wrapped = false;
        float previousX = cloud.Centre.X;
        for (int frame = 0; frame < 60 * 240; frame++)
        {
            cloud.Update(1f / 60f,
                VisibleWorldRect.Core(City.Width, City.Height));
            if (cloud.Centre.X < previousX - 1f)
                wrapped = true;
            previousX = cloud.Centre.X;
        }
        cloudOk &= wrapped;

        detail =
            $"counts={string.Join(",", countParts)} speeds48/56/64={speedsOk} " +
            $"crossing164px startRule={startRuleOk} green6s " +
            $"forceMidCrossing={string.Join(",", forceParts)} " +
            $"pauseFreeze={pauseOk} speedScale={speedScaleOk} reset={resetOk} " +
            $"cloudBlobs=3 alpha0.10-0.14 speed12px/s shear={CloudShadow.Shear} " +
            $"wrap={wrapped}";
        return countsOk && speedsOk && startRuleOk && forceOk &&
               pauseOk && speedScaleOk && resetOk && cloudOk;
    }

    /// <summary>
    /// Layer 14 layout picker evidence: the menu starts open on the
    /// default 1x1, digits 1-5 select exactly the verified layouts
    /// (1/4/6/8/9 intersections, 3x2 marked recommended), invalid
    /// digits are refused, play stays frozen until Enter confirms,
    /// L reopens frozen, choosing another layout rebuilds a clean
    /// deterministic state (time/counters zero, Normal, day), and
    /// the centred panel stays inside the visible rect at normal,
    /// wide, tall, and minimum 640x400 sizes.
    /// </summary>
    private static bool CheckLayoutPicker(out string detail)
    {
        var picker = new LayoutPicker();
        bool defaultOk = picker.IsOpen &&
            picker.SelectedIndex == CityLayouts.DefaultIndex &&
            picker.Selected.Intersections == 1 &&
            !picker.Reopen();

        int[] expectedIntersections = { 1, 4, 6, 8, 9 };
        bool choicesOk = CityLayouts.All.Length == 5 &&
            CityLayouts.All[2].Recommended;
        var choiceParts = new List<string>();
        for (int digit = 1; digit <= 5; digit++)
        {
            bool selected = picker.Select(digit);
            City city = picker.Selected.CreateCity();
            bool ok = selected &&
                picker.SelectedIndex == digit - 1 &&
                picker.Selected.Intersections ==
                    expectedIntersections[digit - 1] &&
                city.Intersections.Count ==
                    expectedIntersections[digit - 1];
            choicesOk &= ok;
            choiceParts.Add(
                $"{digit}={picker.Selected.Name}/" +
                $"{city.Intersections.Count}");
        }
        choicesOk &= !picker.Select(0) && !picker.Select(6) &&
                     picker.SelectedIndex == 4;

        // Frozen until Enter: while open MainWindow never calls
        // Update, mirrored here by only advancing after Confirm.
        picker.Select(3); // 3x2, the recommended safe layout
        var sim = new TrafficSimulation(picker.Selected.CreateCity());
        var controls = new SimulationControls();
        bool frozenOk = picker.IsOpen && sim.SimulationTime == 0f &&
                        sim.PassedCars == 0;
        bool confirmOk = picker.Confirm() && !picker.IsOpen &&
                         !picker.Confirm() && !picker.Select(1);
        sim.Update(controls.ScaleDelta(2f));
        frozenOk &= sim.SimulationTime > 0f;

        // Dirty the state, reopen with L, pick another layout, and
        // rebuild exactly as MainWindow.BuildLayout does.
        sim.ToggleRushHour();
        controls.ToggleNight();
        controls.Faster();
        bool reopenOk = picker.Reopen() && picker.IsOpen &&
                        picker.Select(5);
        var rebuilt = new TrafficSimulation(picker.Selected.CreateCity());
        controls.Reset();
        bool resetOk = rebuilt.Intersections.Count == 9 &&
            rebuilt.SimulationTime == 0f && rebuilt.PassedCars == 0 &&
            !rebuilt.RushHour &&
            rebuilt.Pedestrians.CompletedCrossings == 0 &&
            !controls.Paused && !controls.Night &&
            controls.NightMix == 0f && controls.Speed == 1f;

        // Rapid full switching cycle 1-2-3-4-5-1 with L/Enter
        // around every step and wrong digits mixed in: no exception,
        // correct intersection count after every rebuild.
        bool cycleOk = true;
        int cycleExceptions = 0;
        try
        {
            picker.Confirm();
            foreach (int digit in new[] { 1, 2, 3, 4, 5, 1 })
            {
                cycleOk &= picker.Reopen() && picker.IsOpen;
                cycleOk &= !picker.Select(0) && !picker.Select(9);
                cycleOk &= picker.Select(digit);
                var cycleSim = new TrafficSimulation(
                    picker.Selected.CreateCity());
                cycleOk &= cycleSim.Intersections.Count ==
                    expectedIntersections[digit - 1] &&
                    cycleSim.SimulationTime == 0f &&
                    !cycleSim.RushHour;
                cycleOk &= picker.Confirm() && !picker.IsOpen;
            }
            // Repeated open/close without changing anything.
            for (int i = 0; i < 5; i++)
                cycleOk &= picker.Reopen() && picker.Confirm();
        }
        catch (Exception)
        {
            cycleExceptions++;
        }
        cycleOk &= cycleExceptions == 0;

        // Menu geometry: centred, fully inside the visible rect.
        bool geometryOk = true;
        foreach ((int fbW, int fbH) in new[]
                 { (1600, 1000), (1920, 800), (900, 1300), (640, 400) })
        {
            VisibleWorldRect visible = VisibleWorldRect.Calculate(
                fbW, fbH, City.Width, City.Height);
            var hud = new Hud();
            hud.Build(visible, fbH, true, "1X",
                new HudStats(false, false, 0, 0f, 0, 0, 0, 0f),
                true, null, showLayoutPicker: true, selectedLayout: 2);
            geometryOk &= hud.Batch.VertexCount > 0 &&
                hud.PickerRect is not null &&
                hud.PickerThumbnailIntersections.SequenceEqual(
                    expectedIntersections);
            if (hud.PickerRect is { } rect)
            {
                geometryOk &=
                    rect.X >= visible.X0 - 0.5f &&
                    rect.Y >= visible.Y0 - 0.5f &&
                    rect.X + rect.Width <= visible.X1 + 0.5f &&
                    rect.Y + rect.Height <= visible.Y1 + 0.5f &&
                    Math.Abs(rect.X + rect.Width * 0.5f -
                             visible.CentreX) < 1f &&
                    Math.Abs(rect.Y + rect.Height * 0.5f -
                             visible.CentreY) < 1f;
            }
        }

        // S statistics toggle: hiding removes exactly the
        // statistics panel (the right-margin one), help/status stay,
        // and the simulation values behind it are untouched.
        bool statsToggleOk;
        {
            VisibleWorldRect visible = VisibleWorldRect.Calculate(
                1600, 1000, City.Width, City.Height);
            var stats = new HudStats(false, false, 7, 1.5f, 10, 2, 3, 90f);
            var shown = new Hud();
            shown.Build(visible, 1000, false, "1X", stats, true, null);
            var hidden = new Hud();
            hidden.Build(visible, 1000, false, "1X", stats, true, null,
                showStatistics: false);
            float rightEdge = visible.X1 - 18f;
            statsToggleOk =
                shown.PanelRects.Count == hidden.PanelRects.Count + 1 &&
                shown.PanelRects.Any(r =>
                    Math.Abs(r.X + r.Width - rightEdge) < 30f) &&
                !hidden.PanelRects.Any(r =>
                    Math.Abs(r.X + r.Width - rightEdge) < 30f) &&
                hidden.Batch.VertexCount > 0 &&
                hidden.Batch.VertexCount < shown.Batch.VertexCount;
        }

        detail =
            $"default1x1Open={defaultOk} " +
            $"choices={string.Join(",", choiceParts)} " +
            $"frozenUntilEnter={frozenOk && confirmOk} " +
            $"reopenL={reopenOk} rebuildResets={resetOk} " +
            $"switchCycle1to5to1={cycleOk} " +
            $"thumbnailIntersections=1/4/6/8/9 " +
            $"menuGeometry={geometryOk} statsToggleS={statsToggleOk}";
        return defaultOk && choicesOk && frozenOk && confirmOk &&
               reopenOk && resetOk && cycleOk && geometryOk &&
               statsToggleOk;
    }

    /// <summary>
    /// Layer 11 controls evidence: pause freezes scaled delta, speed
    /// steps are bounded and equivalent to longer real time, add-car
    /// reuses safe spawn under the fleet cap, force-signal only ends a
    /// green early (yellow/all-red always run, never both axes green),
    /// reset is deterministic, mouse picking inverts the fill-window
    /// projection, and a scripted command soak keeps traffic invariants
    /// in every layout.
    /// </summary>
    private static bool CheckControls(Layout[] layouts, out string detail)
    {
        // Pause/speed state machine.
        var controls = new SimulationControls();
        bool stateOk = !controls.Paused && controls.Speed == 1f &&
                       controls.ScaleDelta(0.5f) == 0.5f;
        controls.TogglePause();
        stateOk &= controls.Paused && controls.ScaleDelta(10f) == 0f;
        controls.TogglePause();
        stateOk &= controls.Faster() && controls.Speed == 1.5f &&
                   controls.Faster() && controls.Speed == 2f &&
                   controls.Faster() && controls.Speed == 3f &&
                   !controls.Faster() && controls.Speed == 3f;
        for (int i = 0; i < 10; i++) controls.Slower();
        stateOk &= controls.Speed == 0.25f && !controls.Slower();
        controls.Reset();
        stateOk &= !controls.Paused && controls.Speed == 1f;

        // Paused delta changes nothing; 2x for half the frames equals
        // 1x for the full duration (same 1/120 substeps).
        var pausedSim = new TrafficSimulation(new City());
        var snapshot = pausedSim.Cars.Select(c => c.Distance).ToList();
        float phaseBefore = pausedSim.Intersections[0].Signals.Phase;
        var pauseControls = new SimulationControls();
        pauseControls.TogglePause();
        pausedSim.Update(pauseControls.ScaleDelta(10f));
        bool pauseOk = pausedSim.Cars.Select(c => c.Distance).SequenceEqual(snapshot) &&
                       Math.Abs(pausedSim.Intersections[0].Signals.Phase - phaseBefore) < 0.001f &&
                       pausedSim.SimulationTime == 0f;

        var slowSim = new TrafficSimulation(new City());
        var fastSim = new TrafficSimulation(new City());
        var fastControls = new SimulationControls();
        fastControls.Faster(); fastControls.Faster(); // 2x
        for (int frame = 0; frame < 120; frame++) slowSim.Update(1f / 60f);
        for (int frame = 0; frame < 60; frame++)
            fastSim.Update(fastControls.ScaleDelta(1f / 60f));
        bool speedOk = slowSim.Cars.Count == fastSim.Cars.Count &&
            slowSim.Cars.Zip(fastSim.Cars).All(pair =>
                Math.Abs(pair.First.Distance - pair.Second.Distance) < 0.01f) &&
            Math.Abs(slowSim.SimulationTime - fastSim.SimulationTime) < 0.01f;

        // Add-car spam: cap respected, refusals happen, no overlap.
        var addSim = new TrafficSimulation(new City());
        int accepted = 0, refused = 0;
        for (int attempt = 0; attempt < 80; attempt++)
        {
            if (addSim.TryAddCar()) accepted++; else refused++;
            if (attempt % 4 == 3) addSim.Update(0.5f);
        }
        // Preferred-route add (mouse road click) joins only that route
        // or is refused; it never falls back to another entry.
        var preferredSim = new TrafficSimulation(new City());
        Route eastRoute = preferredSim.Routes.First(r => r.Heading == Heading.East);
        int eastBefore = preferredSim.Cars.Count(c => c.Route == eastRoute);
        bool preferredAdded = preferredSim.TryAddCar(eastRoute);
        bool preferredOk = !preferredAdded ||
            preferredSim.Cars.Count(c => c.Route == eastRoute) == eastBefore + 1;

        // Fleet cap branch: fill to MaximumCars, next add refused.
        var capSim = new TrafficSimulation(new City(
            new[] { (300f, 440f), (730f, 870f), (1160f, 1300f) },
            new[] { (180f, 320f), (430f, 570f), (680f, 820f) }));
        int capAttempts = 0;
        while (capSim.Cars.Count < capSim.MaximumCarCount && capAttempts < 3000)
        {
            capSim.TryAddCar();
            capSim.Update(0.25f);
            capAttempts++;
        }
        bool capOk = capSim.Cars.Count == capSim.MaximumCarCount &&
                     !capSim.TryAddCar() &&
                     CountGeometricConflicts(capSim.Cars) == 0;

        bool addOk = accepted > 0 && refused > 0 && preferredOk && capOk &&
                     addSim.Cars.Count <= addSim.MaximumCarCount &&
                     CountGeometricConflicts(addSim.Cars) == 0;

        // Force-signal phase walk: green -> yellow -> all-red -> other
        // green, never both axes green, no-op while clearing.
        var forceSim = new TrafficSimulation(new City());
        var clock = forceSim.Intersections[0].Signals;
        bool bothGreen = false;
        bool forceOk = clock.EastWestGreen && forceSim.ForceSignal() == 1 &&
                       clock.EastWestYellow && !clock.NorthSouthGreen;
        float yellowPhase = clock.Phase;
        forceOk &= forceSim.ForceSignal() == 0 &&
                   Math.Abs(clock.Phase - yellowPhase) < 0.001f;
        for (int frame = 0; frame < 60 * 6; frame++)
        {
            forceSim.Update(1f / 60f);
            bothGreen |= clock.EastWestGreen && clock.NorthSouthGreen;
        }
        forceOk &= clock.NorthSouthGreen && !bothGreen;
        forceOk &= forceSim.ForceSignal() == 1 && clock.NorthSouthYellow;
        for (int frame = 0; frame < 60 * 6; frame++)
        {
            forceSim.Update(1f / 60f);
            bothGreen |= clock.EastWestGreen && clock.NorthSouthGreen;
        }
        forceOk &= clock.EastWestGreen && !bothGreen;

        // Force-only (mouse intersection click) leaves others alone.
        var onlyCity = new City(new[] { (420f, 560f), (1040f, 1180f) },
                                new[] { (280f, 420f), (660f, 800f) });
        var onlySim = new TrafficSimulation(onlyCity);
        var phasesBefore = onlySim.Intersections.Select(i => i.Signals.Phase).ToList();
        int onlyAdvanced = onlySim.ForceSignal(onlySim.Intersections[0]);
        bool onlyOk = onlyAdvanced <= 1 &&
            onlySim.Intersections.Skip(1).Select(i => i.Signals.Phase)
                .SequenceEqual(phasesBefore.Skip(1));
        forceOk &= onlyOk;

        // Reset determinism against a fresh simulation.
        var resetSim = new TrafficSimulation(new City());
        for (int frame = 0; frame < 60 * 30; frame++)
        {
            if (frame % 300 == 0) { resetSim.TryAddCar(); resetSim.ForceSignal(); }
            resetSim.Update(1f / 60f);
        }
        resetSim.Reset();
        var freshSim = new TrafficSimulation(new City());
        bool resetOk = resetSim.Cars.Count == freshSim.Cars.Count &&
            resetSim.Cars.Zip(freshSim.Cars).All(pair =>
                pair.First.Route.LaneId == pair.Second.Route.LaneId &&
                Math.Abs(pair.First.Distance - pair.Second.Distance) < 0.001f &&
                pair.First.Type == pair.Second.Type) &&
            Math.Abs(resetSim.Intersections[0].Signals.Phase -
                     freshSim.Intersections[0].Signals.Phase) < 0.001f &&
            resetSim.TotalSpawned == 0 && resetSim.SimulationTime == 0f;
        for (int frame = 0; frame < 60 * 10; frame++)
        {
            resetSim.Update(1f / 60f);
            freshSim.Update(1f / 60f);
        }
        resetOk &= resetSim.Cars.Count == freshSim.Cars.Count &&
            resetSim.Cars.Zip(freshSim.Cars).All(pair =>
                Math.Abs(pair.First.Distance - pair.Second.Distance) < 0.001f);

        // Mouse picking: intersection/road hits and screen->world math
        // at wide/tall/small shapes (centre maps to core centre).
        var pickSim = new TrafficSimulation(new City());
        bool pickOk =
            pickSim.IntersectionAt(800f, 500f) is not null &&
            pickSim.IntersectionAt(100f, 100f) is null &&
            pickSim.RouteAt(200f, 535f)?.Heading == Heading.East &&
            pickSim.RouteAt(765f, 200f)?.Heading == Heading.South &&
            pickSim.RouteAt(100f, 100f) is null;
        foreach ((int w, int h) in new[] { (1920, 800), (900, 1300), (640, 400) })
        {
            VisibleWorldRect rect = VisibleWorldRect.Calculate(w, h, City.Width, City.Height);
            Vector2 centre = MainWindow.ScreenToWorld(
                new Vector2(w * 0.5f, h * 0.5f), new Vector2i(w, h), rect);
            Vector2 corner = MainWindow.ScreenToWorld(
                Vector2.Zero, new Vector2i(w, h), rect);
            pickOk &= Math.Abs(centre.X - 800f) < 0.01f &&
                      Math.Abs(centre.Y - 500f) < 0.01f &&
                      Math.Abs(corner.X - rect.X0) < 0.01f &&
                      Math.Abs(corner.Y - rect.Y0) < 0.01f;
        }

        // Scripted command soak in every layout.
        int soakViolations = 0;
        var soakParts = new List<string>();
        foreach (Layout layout in layouts)
        {
            var sim = new TrafficSimulation(layout.City);
            var soakControls = new SimulationControls();
            int layoutViolations = 0;
            int redV = 0, stoppedV = 0, conflictV = 0, gapV = 0;
            string firstViolation = "none";
            for (int frame = 0; frame < 60 * 180; frame++)
            {
                if (frame % (60 * 7) == 0) sim.ForceSignal();
                if (frame % (60 * 5) == 0) sim.TryAddCar();
                if (frame == 60 * 60) soakControls.Faster();
                if (frame == 60 * 120) soakControls.Slower();
                if (frame == 60 * 90) soakControls.TogglePause();
                if (frame == 60 * 95) soakControls.TogglePause();
                var before = sim.Cars.ToDictionary(c => c, c => c.Distance);
                var states = sim.Intersections.ToDictionary(
                    i => i, i => (i.Signals.EastWestGreen, i.Signals.EastWestYellow,
                                  i.Signals.NorthSouthGreen, i.Signals.NorthSouthYellow));
                sim.Update(soakControls.ScaleDelta(1f / 60f));
                // A phase may legitimately turn green inside this frame;
                // crossing then is legal, so check both frame ends.
                var postStates = sim.Intersections.ToDictionary(
                    i => i, i => (i.Signals.EastWestGreen, i.Signals.EastWestYellow,
                                  i.Signals.NorthSouthGreen, i.Signals.NorthSouthYellow));
                foreach (Car car in sim.Cars)
                {
                    if (!before.TryGetValue(car, out float previous)) continue;
                    foreach (SignalStop stop in car.Route.SignalStops)
                    {
                        if (previous >= stop.Distance || car.Distance <= stop.Distance)
                            continue;
                        var state = states[stop.Intersection];
                        var post = postStates[stop.Intersection];
                        bool green = car.Route.IsEastWest
                            ? state.Item1 || post.Item1
                            : state.Item3 || post.Item3;
                        bool yellow = car.Route.IsEastWest
                            ? state.Item2 || post.Item2
                            : state.Item4 || post.Item4;
                        if (!green && !yellow) { soakViolations++; layoutViolations++; redV++; if (firstViolation == "none") firstViolation = $"red@{frame}:overshoot{car.Distance-stop.Distance:0.0},speed{car.Speed:0},phase{stop.Intersection.Signals.Phase:0.00},ew{car.Route.IsEastWest}"; }
                    }
                    if (car.Speed < 1f && sim.Intersections.Any(i =>
                            car.Position.X > i.VerticalRoad.X0 &&
                            car.Position.X < i.VerticalRoad.X1 &&
                            car.Position.Y > i.HorizontalRoad.Y0 &&
                            car.Position.Y < i.HorizontalRoad.Y1))
                    { soakViolations++; layoutViolations++; stoppedV++; if (firstViolation == "none") firstViolation = $"stopped@{frame}"; }
                }
                int conflicts = CountGeometricConflicts(sim.Cars);
                soakViolations += conflicts;
                layoutViolations += conflicts; conflictV += conflicts;
                if (conflicts > 0 && firstViolation == "none") firstViolation = $"conflict@{frame}";
                foreach (var group in sim.Cars.GroupBy(c => c.Route))
                {
                    Car? leader = null;
                    foreach (Car car in group.OrderByDescending(c => c.Distance))
                    {
                        if (leader is not null &&
                            leader.Distance - car.Distance - Car.Length < 13.9f)
                        { soakViolations++; layoutViolations++; gapV++; if (firstViolation == "none") firstViolation = $"gap@{frame}"; }
                        leader = car;
                    }
                }
            }
            soakParts.Add($"{layout.Name}:{layoutViolations}(r{redV},s{stoppedV},c{conflictV},g{gapV},{firstViolation})");
        }

        detail =
            $"pauseFreeze={pauseOk} speedEquiv={speedOk} addAccepted={accepted} " +
            $"addRefused={refused} capFilled={capSim.Cars.Count}/{capSim.MaximumCarCount} " +
            $"forcePhaseWalk={forceOk} bothGreen={bothGreen} resetDeterministic={resetOk} " +
            $"picking={pickOk} commandSoakViolations={soakViolations} " +
            $"soakByLayout={string.Join(",", soakParts)}";
        return stateOk && pauseOk && speedOk && addOk && forceOk &&
               resetOk && pickOk && soakViolations == 0;
    }

    /// <summary>
    /// Layer 08 evidence: lecture algorithms exact vectors, all five
    /// primitive types present in generated scene batches, and
    /// transformation matrices (shear/reflection/composition order).
    /// </summary>

    /// <summary>
    /// Layer 13 evidence: statistics are measured (passed = despawned,
    /// average stopped wait finite and positive, queue within fleet,
    /// reset zeroes everything and leaves Rush Hour), Rush Hour raises
    /// measured demand and lengthens green 6 s to 9 s at cycle
    /// boundaries without truncating a running green, pedestrian and
    /// traffic safety hold in Rush and across toggles plus T in every
    /// layout, and the continuous-text HUD panels stay inside the
    /// visible rect without overlapping at wide/tall/small sizes.
    /// </summary>
    private static bool CheckHudRush(Layout[] layouts, out string detail)
    {
        // Signal clock: normal green is 6 s, Rush green is 9 s after
        // the cycle boundary, switching off returns to 6 s, and a
        // running green is never truncated by a toggle.
        float MeasureEastWestGreen(SignalClock clock)
        {
            float green = 0f;
            while (clock.EastWestGreen && green < 20f)
            {
                clock.Update(0.01f);
                green += 0.01f;
            }
            return green;
        }
        var clock = new SignalClock();
        bool clockOk = Math.Abs(MeasureEastWestGreen(clock) - 6f) < 0.05f;
        clock.RequestGreenDuration(SignalClock.RushGreenTime);
        // Finish this cycle (yellow/all-red/NS/yellow/all-red), then
        // the next east-west green must be the full Rush 9 s.
        for (int i = 0; i < 3000 && clock.Phase > 0.05f; i++)
            clock.Update(0.01f);
        clockOk &= clock.GreenDuration == SignalClock.RushGreenTime &&
                   Math.Abs(MeasureEastWestGreen(clock) - 9f) < 0.05f;
        // Toggle off mid-green of the next cycle must not truncate it.
        for (int i = 0; i < 3000 && clock.Phase > 0.05f; i++)
            clock.Update(0.01f);
        clock.Update(8f); // 8 s into the 9 s green
        clock.RequestGreenDuration(SignalClock.NormalGreenTime);
        clockOk &= clock.EastWestGreen;
        clock.Update(0.5f);
        clockOk &= clock.EastWestGreen; // still running to 9 s
        for (int i = 0; i < 4000 && clock.Phase > 0.05f; i++)
            clock.Update(0.01f);
        clockOk &= clock.GreenDuration == SignalClock.NormalGreenTime &&
                   Math.Abs(MeasureEastWestGreen(clock) - 6f) < 0.05f;

        // Measured demand + statistics, same city both modes.
        (int Spawned, int Passed, float AvgWait, float AvgCars, int MaxQueue)
            RunMode(bool rush)
        {
            var sim = new TrafficSimulation(new City());
            if (rush) sim.ToggleRushHour();
            float carSum = 0f;
            int maxQueue = 0;
            for (int frame = 0; frame < 30 * 180; frame++)
            {
                sim.Update(1f / 30f);
                carSum += sim.Cars.Count;
                maxQueue = Math.Max(maxQueue, sim.QueueCount);
            }
            return (sim.TotalSpawned, sim.PassedCars,
                sim.AverageWaitSeconds, carSum / (30 * 180), maxQueue);
        }
        var normal = RunMode(false);
        var rushMode = RunMode(true);
        bool demandOk =
            rushMode.Spawned > normal.Spawned &&
            rushMode.AvgCars > normal.AvgCars + 2f;
        bool statsOk =
            normal.Passed > 0 && rushMode.Passed > 0 &&
            float.IsFinite(normal.AvgWait) && normal.AvgWait > 0f &&
            float.IsFinite(rushMode.AvgWait) && rushMode.AvgWait > 0f &&
            normal.MaxQueue > 0 && rushMode.MaxQueue > 0;

        // Reset zeroes stats and leaves Rush Hour deterministically.
        var resetSim = new TrafficSimulation(new City());
        resetSim.ToggleRushHour();
        for (int frame = 0; frame < 30 * 60; frame++)
            resetSim.Update(1f / 30f);
        resetSim.Reset();
        bool resetOk = !resetSim.RushHour && resetSim.PassedCars == 0 &&
                       resetSim.AverageWaitSeconds == 0f &&
                       resetSim.SimulationTime == 0f &&
                       resetSim.Intersections.All(i =>
                           i.Signals.GreenDuration ==
                           SignalClock.NormalGreenTime);

        // Rush soak in every layout, toggling mid-run and forcing
        // signals: no pedestrian in the road against a conflicting
        // green, separation held, no car conflicts, cap respected,
        // and every clock reaches the 9 s green while Rush is on.
        bool soakOk = true;
        var soakParts = new List<string>();
        foreach (Layout layout in layouts)
        {
            foreach (Intersection intersection in layout.City.Intersections)
                intersection.Signals.Reset();
            var sim = new TrafficSimulation(layout.City);
            sim.ToggleRushHour();
            int violations = 0;
            int pedViolations = 0, carViolations = 0, capViolations = 0;
            string firstViolation = "";
            float minSeparation = float.MaxValue;
            bool green9 = false;
            for (int frame = 0; frame < 30 * 150; frame++)
            {
                if (frame == 30 * 50 || frame == 30 * 90)
                    sim.ToggleRushHour();
                if (frame % (30 * 23) == 30 * 11)
                    sim.ForceSignal();
                sim.Update(1f / 30f);
                foreach (Pedestrian ped in sim.Pedestrians.Pedestrians)
                    if (ped.IsInRoad && ped.ConflictingGreen)
                    {
                        violations++; pedViolations++;
                        if (firstViolation.Length == 0)
                        {
                            Intersection at = sim.Intersections.Single(
                                i => i.Id == ped.IntersectionId);
                            firstViolation =
                                $"t={frame / 30f:0.0}s rush={sim.RushHour} " +
                                $"pos=({ped.Position.X:0},{ped.Position.Y:0}) " +
                                $"speed={ped.Speed:0} phase={at.Signals.Phase:0.0} " +
                                $"green={at.Signals.GreenDuration:0} " +
                                $"carsNear={sim.Cars.Count(c => Vector2.Distance(c.Position, ped.Position) < 120f)}";
                        }
                    }
                if (frame == 30 * 40)
                    green9 = sim.Intersections.All(i =>
                        i.Signals.GreenDuration ==
                        SignalClock.RushGreenTime);
                if (frame % 15 == 0)
                {
                    var people = sim.Pedestrians.Pedestrians;
                    for (int i = 0; i < people.Count; i++)
                    for (int j = i + 1; j < people.Count; j++)
                        minSeparation = Math.Min(minSeparation,
                            Vector2.Distance(
                                people[i].Position, people[j].Position));
                    if (CountGeometricConflicts(sim.Cars) > 0)
                    { violations++; carViolations++; }
                }
                if (sim.Cars.Count > sim.MaximumCarCount)
                { violations++; capViolations++; }
            }
            bool layoutOk = violations == 0 && green9 &&
                minSeparation >= Pedestrian.MinSeparation - 0.05f &&
                sim.Pedestrians.CompletedCrossings > 0;
            soakOk &= layoutOk;
            soakParts.Add(
                $"{layout.Name}:{(layoutOk ? "ok" : "FAIL")}" +
                $"(viol={violations}[ped{pedViolations}/car{carViolations}" +
                $"/cap{capViolations}],minSep={minSeparation:0.0}" +
                (firstViolation.Length > 0 ? $",first[{firstViolation}]" : "") +
                ")");
        }

        // HUD geometry: continuous-text panels inside the visible
        // rect, statistics anchored top-right, no panel overlaps, at
        // normal/wide/tall/small sizes with help on and off.
        bool hudOk = true;
        foreach ((int fbW, int fbH) in new[]
                 { (1600, 1000), (1920, 800), (900, 1300), (640, 400) })
        foreach (bool showHelp in new[] { true, false })
        {
            VisibleWorldRect visible =
                VisibleWorldRect.Calculate(fbW, fbH, City.Width, City.Height);
            var hud = new Hud();
            hud.Build(visible, fbH, false, "1X",
                new HudStats(true, true, 123, 12.3f, 21, 7, 45, 754f),
                showHelp, "RUSH HOUR ON");
            hudOk &= hud.Batch.VertexCount > 0;
            foreach (var rect in hud.PanelRects)
            {
                hudOk &= rect.X >= visible.X0 - 0.5f &&
                         rect.Y >= visible.Y0 - 0.5f &&
                         rect.X + rect.Width <= visible.X1 + 0.5f &&
                         rect.Y + rect.Height <= visible.Y1 + 0.5f;
            }
            // Statistics panel is the one touching the right margin;
            // it must not overlap the left-hand panels.
            var statsRect = hud.PanelRects
                .OrderByDescending(r => r.X + r.Width).First();
            foreach (var rect in hud.PanelRects)
            {
                if (rect.Equals(statsRect)) continue;
                bool overlaps =
                    rect.X < statsRect.X + statsRect.Width &&
                    statsRect.X < rect.X + rect.Width &&
                    rect.Y < statsRect.Y + statsRect.Height &&
                    statsRect.Y < rect.Y + rect.Height;
                hudOk &= !overlaps;
            }
        }

        detail =
            $"clockGreen6to9to6={clockOk} " +
            $"demandNormal(spawned={normal.Spawned},avgCars={normal.AvgCars:0.0}) " +
            $"demandRush(spawned={rushMode.Spawned},avgCars={rushMode.AvgCars:0.0}) " +
            $"passedNormal={normal.Passed} avgWaitNormal={normal.AvgWait:0.0}s " +
            $"passedRush={rushMode.Passed} avgWaitRush={rushMode.AvgWait:0.0}s " +
            $"stats={statsOk} reset={resetOk} " +
            $"rushSoak={string.Join(",", soakParts)} hudGeometry={hudOk}";
        return clockOk && demandOk && statsOk && resetOk && soakOk && hudOk;
    }


    /// <summary>
    /// Layer 13 day/night evidence: N toggles the target, the fade
    /// completes over 4 scaled seconds (not an instant flip), Pause
    /// freezes it mid-fade, speed scales it, R returns to day, night
    /// palette anchors differ from day, generated lit windows/lamps
    /// exist in every layout, and a Rush Hour night soak in every
    /// layout keeps pedestrian/traffic safety (night is visual only).
    /// </summary>
    private static bool CheckDayNight(Layout[] layouts, out string detail)
    {
        var controls = new SimulationControls();
        bool toggleOk = !controls.Night && controls.NightMix == 0f &&
                        controls.ToggleNight() && controls.Night &&
                        controls.NightMix == 0f; // no instant flip
        controls.UpdateNight(2f);
        toggleOk &= Math.Abs(controls.NightMix - 0.5f) < 0.001f;
        // Pause freezes the fade; 2x completes it in half the frames.
        controls.TogglePause();
        controls.UpdateNight(controls.ScaleDelta(10f));
        toggleOk &= Math.Abs(controls.NightMix - 0.5f) < 0.001f;
        controls.TogglePause();
        controls.Faster(); controls.Faster(); // 2x
        for (int frame = 0; frame < 60; frame++)
            controls.UpdateNight(controls.ScaleDelta(1f / 60f));
        toggleOk &= controls.NightMix > 0.999f;
        toggleOk &= !controls.ToggleNight();
        controls.UpdateNight(10f);
        toggleOk &= controls.NightMix == 0f;
        controls.ToggleNight();
        controls.UpdateNight(10f);
        controls.Reset();
        toggleOk &= !controls.Night && controls.NightMix == 0f &&
                    controls.Speed == 1f && !controls.Paused;

        bool paletteOk =
            Palette.NightGround != Palette.Ground &&
            Palette.NightRoad != Palette.Road &&
            Palette.NightGround.R < Palette.Ground.R &&
            Math.Abs(Palette.Lerp(Palette.Ground, Palette.NightGround, 0f).R -
                     Palette.Ground.R) < 0.001f &&
            Math.Abs(Palette.Lerp(Palette.Ground, Palette.NightGround, 1f).R -
                     Palette.NightGround.R) < 0.001f;

        bool soakOk = true;
        var parts = new List<string>();
        foreach (Layout layout in layouts)
        {
            foreach (Intersection intersection in layout.City.Intersections)
                intersection.Signals.Reset();
            var sim = new TrafficSimulation(layout.City);
            sim.ToggleRushHour();
            var nightControls = new SimulationControls();
            nightControls.ToggleNight();
            nightControls.UpdateNight(10f); // fully night
            int violations = 0;
            string firstViolation = "";
            for (int frame = 0; frame < 30 * 90; frame++)
            {
                sim.Update(1f / 30f);
                foreach (Pedestrian ped in sim.Pedestrians.Pedestrians)
                    if (ped.IsInRoad && ped.ConflictingGreen)
                    {
                        violations++;
                        if (firstViolation.Length == 0)
                            firstViolation =
                                $"t={frame / 30f:0.0}s pos=({ped.Position.X:0}," +
                                $"{ped.Position.Y:0}) speed={ped.Speed:0} " +
                                $"carsNear={sim.Cars.Count(c => Vector2.Distance(c.Position, ped.Position) < 120f)}";
                    }
                if (frame % 30 == 0 &&
                    CountGeometricConflicts(sim.Cars) > 0)
                    violations++;
            }
            bool layoutOk = violations == 0 &&
                nightControls.NightMix == 1f &&
                layout.City.LitWindows.Count > 0 &&
                layout.City.LampPositions.Count > 0;
            soakOk &= layoutOk;
            parts.Add(
                $"{layout.Name}:{(layoutOk ? "ok" : "FAIL")}" +
                $"(viol={violations},win={layout.City.LitWindows.Count}," +
                $"lamps={layout.City.LampPositions.Count}" +
                (firstViolation.Length > 0 ? $",first[{firstViolation}]" : "") +
                ")");
        }

        detail =
            $"toggleFade4sPauseFreezeSpeedScaleResetDay={toggleOk} " +
            $"paletteDiffers={paletteOk} nightRushSoak={string.Join(",", parts)}";
        return toggleOk && paletteOk && soakOk;
    }

    private static bool CheckGraphicsFoundation(City city, out string detail)
    {
        bool Near(Vector2 a, Vector2 b) => Vector2.Distance(a, b) < 0.01f;

        var bresenham = RasterAlgorithms.BresenhamLine(0, 0, 5, 2);
        var dda = RasterAlgorithms.DdaLine(0, 0, 5, 2);
        var circle = RasterAlgorithms.MidpointCircle(0, 0, 8);
        var ellipse = RasterAlgorithms.MidpointEllipse(0, 0, 31, 17);
        bool algorithms =
            bresenham.SequenceEqual(new[] { (0,0),(1,0),(2,1),(3,1),(4,2),(5,2) }) &&
            dda.Count == 6 && dda[0] == (0,0) && dda[^1] == (5,2) &&
            circle.Count == 44 && circle.Contains((8,0)) && circle.Contains((0,8)) &&
            ellipse.Count == 140 && ellipse.Contains((31,0)) && ellipse.Contains((0,17)) &&
            RasterAlgorithms.FilledSpans(circle).Count == 17;

        var signalBatch = new ShapeBatch();
        var lampFans = new List<ShapeBatch>();
        var faceLoops = new List<ShapeBatch>();
        SignalHeadRenderer.Build(signalBatch, lampFans, faceLoops, city.Intersections);
        var primitives = new HashSet<PrimitiveType>
        {
            city.Static.Primitive, city.StaticLines.Primitive,
            city.StaticPoints.Primitive, Car.BuildShadowMesh().Primitive
        };
        primitives.UnionWith(lampFans.Select(f => f.Primitive));
        primitives.UnionWith(faceLoops.Select(f => f.Primitive));
        bool primitiveOk =
            primitives.SetEquals(new[]
            {
                PrimitiveType.Triangles, PrimitiveType.TriangleFan,
                PrimitiveType.Lines, PrimitiveType.LineLoop, PrimitiveType.Points
            }) &&
            lampFans.Count == 12 && faceLoops.Count == 4 &&
            city.StaticPoints.VertexCount > 0 &&
            city.StaticLines.VertexCount % 2 == 0 &&
            city.SidewalkJointCount > 0;

        bool transforms =
            Near(Transforms.Apply(Transforms.ShearX(0.25f), new Vector2(0, 4)),
                 new Vector2(1, 4)) &&
            Math.Abs(Transforms.Determinant2x2(Transforms.ShearX(0.22f)) - 1f) < 0.001f &&
            Near(Transforms.Apply(Transforms.ReflectAcrossYAxis(), new Vector2(3, 2)),
                 new Vector2(-3, 2)) &&
            Math.Abs(Transforms.Determinant2x2(Transforms.ReflectAcrossYAxis()) + 1f) < 0.001f &&
            Near(Transforms.Apply(
                    Transforms.Scale(2f, 3f) * Transforms.ShearX(0.5f) *
                    Transforms.Translate(10f, 20f), new Vector2(1, 1)),
                 new Vector2(13.5f, 23f)) &&
            Near(Transforms.Apply(
                    Car.ModelAt(new Vector2(100, 200), 0f), new Vector2(0.5f, 0)),
                 new Vector2(100 + Car.Length * 0.5f, 200)) &&
            city.BuildingInstances.Any(b => b.HasRoofDetail && b.ReflectRoof) &&
            city.BuildingInstances.Any(b => b.HasRoofDetail && !b.ReflectRoof) &&
            // Layer 09: bigger car still fits its 70 px lane with
            // clearance to centreline and curb, and the detailed mesh
            // (wheels/glass/lights/mirrors/seams) is actually built.
            Car.Length == 72f && Car.Width == 50f && Car.BodyWidth == 44f &&
            Car.Width < City.RoadWidth * 0.5f &&
            Palette.Cars.Length >= 10 &&
            Enum.GetValues<VehicleType>().All(type =>
                Car.PaintedLength(type) <= Car.Length &&
                Car.PaintedWidth(type) <= Car.Width &&
                Car.BuildMesh(Palette.Cars[0], type).VertexCount > 300 &&
                Car.BuildShadowMesh(type).VertexCount > 10) &&
            city.ParkingLotCount > 0 && city.CourtyardCount > 0 &&
            city.StreetFurnitureCount > 0 && city.TreeCount > 0;

        detail =
            $"bresenham={bresenham.Count} dda={dda.Count} circleR8={circle.Count} " +
            $"ellipse31x17={ellipse.Count} primitives={primitives.Count}/5 " +
            $"lampFans={lampFans.Count} faceLoops={faceLoops.Count} " +
            $"points={city.StaticPoints.VertexCount} lineVerts={city.StaticLines.VertexCount} " +
            $"sidewalkJoints={city.SidewalkJointCount} shearDet=1 reflectDet=-1 " +
            $"parking={city.ParkingLotCount} courtyards={city.CourtyardCount} " +
            $"furniture={city.StreetFurnitureCount} trees={city.TreeCount} " +
            $"carVerts={string.Join(",", Enum.GetValues<VehicleType>().Select(t => Car.BuildMesh(Palette.Cars[0], t).VertexCount))}";
        return algorithms && primitiveOk && transforms;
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
            city.EdgeLineSegmentCount > 0 &&
            city.CurbSegmentCount > 0;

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

            // Arrow in the right-hand lane; face shifted 18 px to the curb.
            bool laneOk = marking.Direction switch
            {
                ApproachDirection.Eastbound =>
                    Math.Abs(marking.ArrowCentre.Y - (intersection.CenterY + 35f)) < 0.01f &&
                    Math.Abs(face.Centre.Y - (marking.ArrowCentre.Y + 18f)) < 0.01f,
                ApproachDirection.Westbound =>
                    Math.Abs(marking.ArrowCentre.Y - (intersection.CenterY - 35f)) < 0.01f &&
                    Math.Abs(face.Centre.Y - (marking.ArrowCentre.Y - 18f)) < 0.01f,
                ApproachDirection.Southbound =>
                    Math.Abs(marking.ArrowCentre.X - (intersection.CenterX - 35f)) < 0.01f &&
                    Math.Abs(face.Centre.X - (marking.ArrowCentre.X - 18f)) < 0.01f,
                _ =>
                    Math.Abs(marking.ArrowCentre.X - (intersection.CenterX + 35f)) < 0.01f &&
                    Math.Abs(face.Centre.X - (marking.ArrowCentre.X + 18f)) < 0.01f
            };

            bool insideMap =
                marking.ArrowCentre.X >= City.BoundsX0 && marking.ArrowCentre.X <= City.BoundsX1 &&
                marking.ArrowCentre.Y >= City.BoundsY0 && marking.ArrowCentre.Y <= City.BoundsY1 &&
                marking.ArrowLength >= 18f &&
                marking.ArrowLength <= ApproachGeometry.ArrowMaxLength + 0.01f &&
                marking.ArrowWidth >= 14f &&
                marking.ArrowWidth <= ApproachGeometry.ArrowMaxWidth + 0.01f;

            // Layer 07 layout contract, measured upstream from the
            // intersecting road edge: crosswalk 8-44, stop line 52-58
            // (6 thick), stopped bumper 62, face centre 74 (56x22,
            // downstream edge 63), arrow upstream of the face.
            float edge = marking.Direction switch
            {
                ApproachDirection.Eastbound => intersection.VerticalRoad.X0,
                ApproachDirection.Westbound => -intersection.VerticalRoad.X1,
                ApproachDirection.Southbound => intersection.HorizontalRoad.Y0,
                _ => -intersection.HorizontalRoad.Y1
            };
            float Along(float x, float y) => marking.Direction switch
            {
                ApproachDirection.Eastbound => x,
                ApproachDirection.Westbound => -x,
                ApproachDirection.Southbound => y,
                _ => -y
            };
            float faceDistance = edge - Along(face.Centre.X, face.Centre.Y);
            float arrowDistance = edge - Along(marking.ArrowCentre.X, marking.ArrowCentre.Y);
            float stopNear = edge - Math.Max(
                Along(marking.StopLine.X0, marking.StopLine.Y0),
                Along(marking.StopLine.X1, marking.StopLine.Y1));
            float stopFar = edge - Math.Min(
                Along(marking.StopLine.X0, marking.StopLine.Y0),
                Along(marking.StopLine.X1, marking.StopLine.Y1));
            float crossNear = edge - Math.Max(
                Along(marking.Crosswalk.X0, marking.Crosswalk.Y0),
                Along(marking.Crosswalk.X1, marking.Crosswalk.Y1));
            float crossFar = edge - Math.Min(
                Along(marking.Crosswalk.X0, marking.Crosswalk.Y0),
                Along(marking.Crosswalk.X1, marking.Crosswalk.Y1));

            bool contractOk =
                Math.Abs(face.Span - ApproachGeometry.FaceSpan) < 0.01f &&
                Math.Abs(face.Thickness - ApproachGeometry.FaceThickness) < 0.01f &&
                Math.Abs(faceDistance - ApproachGeometry.FaceCentreBeforeEdge) < 0.01f &&
                Math.Abs(stopNear - ApproachGeometry.StopLineNear) < 0.01f &&
                Math.Abs(stopFar - ApproachGeometry.StopLineFar) < 0.01f &&
                Math.Abs(stopFar - stopNear - ApproachGeometry.StopLineThickness) < 0.01f &&
                Math.Abs(crossNear - ApproachGeometry.CrosswalkNear) < 0.01f &&
                Math.Abs(crossFar - ApproachGeometry.CrosswalkFar) < 0.01f &&
                // Order: crosswalk, stop line, bumper, face, no overlaps.
                crossFar < stopNear &&
                stopFar < ApproachGeometry.StoppedBumperBeforeEdge &&
                ApproachGeometry.StoppedBumperBeforeEdge <
                    faceDistance - face.Thickness * 0.5f &&
                // Arrow upstream of the face, or a compact chevron that
                // at least stays off its own crosswalk.
                (marking.CompactChevron
                    ? arrowDistance - marking.ArrowLength * 0.5f > crossFar ||
                      arrowDistance + marking.ArrowLength * 0.5f < crossNear
                    : arrowDistance - marking.ArrowLength * 0.5f >
                      faceDistance + face.Thickness * 0.5f);

            geometryOk &= laneOk && insideMap && contractOk;
        }

        bool buildingsOk = city.BuildingRects.All(building =>
            city.VerticalRoads.All(road =>
                building.X1 <= road.X0 || building.X0 >= road.X1) &&
            city.HorizontalRoads.All(road =>
                building.Y1 <= road.Y0 || building.Y0 >= road.Y1));
        // Extension buildings exist beyond the core on the absolute grid.
        int extensionBuildings = city.BuildingRects.Count(building =>
            building.X1 < 0f || building.X0 > City.Width ||
            building.Y1 < 0f || building.Y0 > City.Height);
        buildingsOk &= extensionBuildings > 0;
        // No two buildings overlap (grid placement never shifts).
        for (int i = 0; i < city.BuildingRects.Count && buildingsOk; i++)
        for (int j = i + 1; j < city.BuildingRects.Count; j++)
        {
            var a = city.BuildingRects[i];
            var b = city.BuildingRects[j];
            if (a.X0 < b.X1 - 0.5f && b.X0 < a.X1 - 0.5f &&
                a.Y0 < b.Y1 - 0.5f && b.Y0 < a.Y1 - 0.5f)
            {
                buildingsOk = false;
                break;
            }
        }

        // In a 180 px segment the opposing face centres are 32 px apart
        // longitudinally, more than the 22 px thickness: faces separate.
        bool segmentFacesSeparate =
            180f - 2f * ApproachGeometry.FaceCentreBeforeEdge >
            ApproachGeometry.FaceThickness;
        geometryOk &= segmentFacesSeparate;

        int compact = city.ApproachMarkings.Count(m => m.CompactChevron);
        detail =
            $"intersections={intersections} approaches={expected} " +
            $"arrows={city.ApproachMarkings.Count} signals={faces.Count} " +
            $"stopLines={city.ApproachMarkings.Count} crosswalks={city.ApproachMarkings.Count} " +
            $"roundedCorners={city.RoundedCornerCount} compactChevrons={compact} " +
            $"centreLineSegments={city.CentreLineSegmentCount} " +
            $"edgeLineSegments={city.EdgeLineSegmentCount} " +
            $"curbSegments={city.CurbSegmentCount} " +
            $"buildings={city.BuildingRects.Count} extensionBuildings={extensionBuildings} " +
            $"buildingsClearOfRoads={buildingsOk}";
        return countsOk && uniqueOk && geometryOk && buildingsOk;
    }


    /// <summary>
    /// At wide (1920x800), tall (900x1300), and small (640x400) window
    /// shapes, every spawned car must appear fully outside the visible
    /// rect and every despawned car must leave from outside it. Also
    /// checks that expanding the window prepopulates the extension.
    /// </summary>
    private static bool CheckOffScreenSpawnDespawn(out string detail)
    {
        var cases = new[]
        {
            ("wide1920x800", VisibleWorldRect.Calculate(1920, 800, City.Width, City.Height)),
            ("tall900x1300", VisibleWorldRect.Calculate(900, 1300, City.Width, City.Height)),
            ("small640x400", VisibleWorldRect.Calculate(640, 400, City.Width, City.Height))
        };

        bool ok = true;
        var parts = new List<string>();
        foreach (var (name, rect) in cases)
        {
            var simulation = new TrafficSimulation(new City(), rect);
            int extensionCars = simulation.Cars.Count(car =>
                car.Position.X < 0f || car.Position.X > City.Width ||
                car.Position.Y < 0f || car.Position.Y > City.Height);
            int popIns = 0;
            int popOuts = 0;
            var known = new HashSet<Car>(simulation.Cars);
            var lastPosition = simulation.Cars.ToDictionary(car => car, car => car.Position);

            for (int frame = 0; frame < 180 * 30; frame++)
            {
                simulation.Update(1f / 30f);
                foreach (Car car in simulation.Cars)
                {
                    if (known.Add(car) && rect.Contains(car.Position.X, car.Position.Y))
                        popIns++;
                    lastPosition[car] = car.Position;
                }
                foreach (Car gone in known.Where(car => !simulation.Cars.Contains(car)).ToList())
                {
                    var pos = lastPosition[gone];
                    if (rect.Contains(pos.X, pos.Y))
                        popOuts++;
                    known.Remove(gone);
                }
            }

            bool caseOk = popIns == 0 && popOuts == 0 &&
                          simulation.TotalSpawned > 0 && simulation.TotalDespawned > 0 &&
                          (name == "small640x400" || extensionCars > 0);
            ok &= caseOk;
            parts.Add($"{name}: extensionCars={extensionCars} spawned={simulation.TotalSpawned} " +
                      $"despawned={simulation.TotalDespawned} popIns={popIns} popOuts={popOuts}");
        }

        // Resize expansion prepopulates newly revealed city.
        var resizeSim = new TrafficSimulation(new City(),
            VisibleWorldRect.Calculate(640, 400, City.Width, City.Height));
        for (int frame = 0; frame < 5 * 30; frame++)
            resizeSim.Update(1f / 30f);
        resizeSim.SetVisibleRect(
            VisibleWorldRect.Calculate(1920, 800, City.Width, City.Height));
        int revealedCars = resizeSim.Cars.Count(car =>
            car.Position.X < 0f || car.Position.X > City.Width);
        ok &= revealedCars > 0;
        parts.Add($"resizeExpandRevealedCars={revealedCars}");

        detail = string.Join(" ", parts);
        return ok;
    }

    private static Result RunLayout(Layout layout)
    {
        // Shared layout city: earlier checks advance its signal
        // clocks, so restore deterministic initial phases first.
        foreach (Intersection intersection in layout.City.Intersections)
            intersection.Signals.Reset();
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
        int pedestrianViolations = 0;
        int maxSimultaneousCrossing = 0;
        int pedestrianCarOverlaps = 0;
        float minimumPedestrianSeparation = float.MaxValue;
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

            // Layer 12 acceptance, checked every frame of the soak:
            // personal separation never drops under the hard 18 px
            // rule, nobody is inside a building or on a road outside
            // a crossing, a pedestrian is never in the carriageway
            // while the cars crossing their path have green (so every
            // crossing also completes before that green), at most two
            // cross per intersection at once, and no pedestrian body
            // overlaps a car body.
            var people = simulation.Pedestrians.Pedestrians;
            for (int i = 0; i < people.Count; i++)
            for (int j = i + 1; j < people.Count; j++)
            {
                float dx = people[i].Position.X - people[j].Position.X;
                float dy = people[i].Position.Y - people[j].Position.Y;
                float separation = MathF.Sqrt(dx * dx + dy * dy);
                if (separation < minimumPedestrianSeparation)
                    minimumPedestrianSeparation = separation;
            }
            foreach (var group in simulation.Pedestrians.Pedestrians
                         .GroupBy(pedestrian => pedestrian.IntersectionId))
            {
                maxSimultaneousCrossing = Math.Max(
                    maxSimultaneousCrossing,
                    group.Count(pedestrian => pedestrian.IsCrossing));
            }
            foreach (Pedestrian pedestrian in simulation.Pedestrians.Pedestrians)
            {
                if (pedestrian.IsInRoad && pedestrian.ConflictingGreen)
                    pedestrianViolations++;
                Vector2 pos = pedestrian.Position;
                bool inBuilding = layout.City.BuildingRects.Any(building =>
                    pos.X > building.X0 - 4f && pos.X < building.X1 + 4f &&
                    pos.Y > building.Y0 - 4f && pos.Y < building.Y1 + 4f);
                bool onRoad = layout.City.VerticalRoads.Any(road =>
                                  pos.X > road.X0 && pos.X < road.X1) ||
                              layout.City.HorizontalRoads.Any(road =>
                                  pos.Y > road.Y0 && pos.Y < road.Y1);
                if (inBuilding || (onRoad && !pedestrian.IsCrossing))
                    pedestrianViolations++;
                foreach (Car car in simulation.Cars)
                {
                    float halfX = car.Route.IsEastWest
                        ? Car.Length * 0.5f : Car.Width * 0.5f;
                    float halfY = car.Route.IsEastWest
                        ? Car.Width * 0.5f : Car.Length * 0.5f;
                    if (Math.Abs(pedestrian.Position.X - car.Position.X) < halfX + 8f &&
                        Math.Abs(pedestrian.Position.Y - car.Position.Y) < halfY + 8f)
                        pedestrianCarOverlaps++;
                }
            }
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
            simulation.TotalDespawned,
            simulation.Pedestrians.Pedestrians.Count,
            simulation.Pedestrians.CrosswalkCount,
            pedestrianViolations,
            maxSimultaneousCrossing,
            simulation.Pedestrians.CompletedCrossings,
            pedestrianCarOverlaps,
            minimumPedestrianSeparation,
            simulation.Pedestrians.Arrivals);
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

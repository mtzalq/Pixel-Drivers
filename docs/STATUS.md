# Project Status

Last updated: 2026-12-20

## Working now

- OpenTK window and OpenGL 3.3 core rendering.
- Vertex and fragment shaders with model/view/projection matrices.
- Configurable city road lists preserved from
  `feature/configurable-intersections`; the default map has one horizontal
  road, one vertical road, and one intersection.
- `Scene/Intersection.cs` models each crossing explicitly. City generates
  intersections from configured road pairs, and every intersection owns an
  independent signal clock (later intersections are phase-staggered).
- City blocks, roads, sidewalks, lane lines, crossings, stop lines, and
  buildings are generated from the configured road layout.
- Four straight right-hand routes for the default intersection. Cars are
  centred in their lanes, not on centre or edge lines. Routes carry one
  stop point per configured intersection they pass, so adding roads later
  is network configuration rather than a rewrite of car logic.
- Real acceleration and braking. Cars brake to a stop before the crossing
  on red, resume on green, and queue behind the car ahead with a visible
  gap instead of overlapping or passing through it.
- Signal cycle per intersection: green, yellow, all-red for each axis. A
  car proceeds on yellow only when too close to stop and able to cross the
  stop line before yellow ends; all-red lets it clear.
- Safe spawning through a clear entry only; cars despawn at exits instead
  of wrapping to the opposite edge. Initial cars are deterministic, so
  north-south queues form and discharge soon after launch.
- `Esc` closes the window.
- Headless logic self-test: `dotnet run --project PixelDrivers -- --self-test`
  simulates 1x1 and 2x2 layouts for ten minutes each and 3x2/3x3 layouts
  for five minutes each, checking queue gaps, red crossings, geometric
  conflicts, queue formation/discharge, and spawn/despawn.
- Verified 2026-12-20: build succeeded with 0 warnings/0 errors; self-test
  PASS over 600 simulated seconds (minimum bumper gap 16.0 px, 0 overlap
  violations, 0 red crossings, 0 conflict violations, queues discharged,
  366 spawned and 366 despawned). Xvfb screenshots at about 3s and 12s
  showed one intersection, centred right-hand lanes, four signal heads,
  and visible queues without overlap. Wenza then visually tested and
  accepted this layer; it is merged into `main`, while
  `feature/single-intersection-traffic` remains preserved as its snapshot.

## Signal-clarity/scaling branch awaiting Wenza retest

- `feature/signal-clarity-scaling` is implemented from `main` and is not
  merged. Wenza tested the first side-mounted version and found it not
  clear enough; the revised design below awaits his retest before any
  adoption. If he rejects it, return to
  `feature/single-intersection-traffic` (the last step), not `main`.
- Signal faces are now far-side overhead mast-arm heads centred over
  the lane they control, directly in front of approaching cars, with
  the face perpendicular to travel and red-left/yellow-centre/
  green-right from the driver's view. Each approach's stop line also
  carries a bar in the active signal colour. This follows MUTCD 4D.05
  guidance that far-side overhead faces centred over through lanes
  operate more safely than roadside post-mounted faces:
  https://buildspec.codes/codes/mutcd/4d.05
  Heads shrink slightly in multi-intersection layouts and are drawn
  after cars so a car passing underneath never hides a face.
- Initial cars and traffic demand now spread/scale across all configured
  routes. Don't-block-the-box exit checks and intersection-occupancy
  reservation prevent queue spillback from causing cross-traffic overlap
  in the tested multi-intersection layouts.
- Verified 2026-12-20: build succeeded with 0 warnings/0 errors.
  Self-test PASS for default 1x1 (600s), Wenza 2x2 (600s), dense 3x2
  (300s), and dense 3x3 (300s), with 0 overlap, 0 red crossings, and
  0 geometric conflicts in every layout. After the far-side revision,
  build/self-test were rerun and Xvfb screenshots for 1x1 and 2x2 were
  visually checked for lane association and head/arm overlap.
- Scaling limit: 3x3 is safe in the test but congested/slow because
  250 px horizontal-road spacing lets queues spill between intersections
  and reservation waits increase. This does not prove unlimited scaling;
  closer/denser layouts need new tests. Recommended readable layouts are
  the default 1x1, Wenza's 2x2, or 3x2 with the tested spacing.

## Rejected attempt

- A later local lane-network attempt kept the original
  two-horizontal/two-vertical city; Wenza tested and rejected it because
  cars appeared to run on lane lines, did not stop properly, and
  overlapped. It was not merged and must not be pushed as this step.
- This branch instead builds on `feature/configurable-intersections`
  (4176ae7), preserving that branch as a snapshot.

## Missing or incomplete

- Cars do not turn yet; routes are straight only in this step.
- Rendering uses only `PrimitiveType.Triangles`; at least four primitive types are required.
- Reflection or shearing is not yet clearly demonstrated.
- Pedestrians, cloud shadows, HUD/statistics, Rush Hour, and controls
  beyond `Esc` are not implemented.
- Deferred proposals in `docs/ADDITIONAL-FEATURES.md` remain proposals.
- Final report, screenshots, and submission package are pending.

## Approved direction

- Seven simple scene elements: roads, signals, cars, pedestrians, buildings, cloud shadows, HUD.
- Architecture folders: `Graphics`, `Simulation`, `Scene`, and `Shaders`.
- Innovations: hand-drawn statistics HUD and Rush Hour.
- Main bonus: cars stop behind the vehicle ahead.
- No pathfinding, textures/images, sound, 3D, complex particles, or day/night mode in the first complete version.
- Default layout is one intersection; future layouts are formed by
  adding/removing road segments in the city configuration.
- Every intersection has its own independent signal clock.
- Implement one visible, testable feature layer at a time on its own
  branch; Wenza tests each layer before it merges into runnable `main`.
  Keep accepted layer branches as snapshots. Dependent layers branch from
  prior layers; selected layers are combined only on an integration branch
  with compatibility tests. See `docs/WORKFLOW.md`.

## Next step

Wenza retests the revised `feature/signal-clarity-scaling` in Visual
Studio (Pull if already on the branch), first with the default
one-intersection layout and then optionally with the temporary 2x2
layout documented in `README.md`. Merge only after his approval; if
rejected, check out `feature/single-intersection-traffic`.
Turning routes remain a proposal and must not start before that approval.

## Handoff checklist

After each step, record: files changed, behavior added, how it was tested, screenshot if visual, remaining gaps, and the next single step.

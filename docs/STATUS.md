# Project Status

Last updated: 2026-12-25

## Working now

- OpenTK window and OpenGL 3.3 core rendering.
- Vertex and fragment shaders with model/view/projection matrices.
- Configurable city road lists preserved from
  `feature/01-configurable-intersections`; the default map has one horizontal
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
- Signal cycle per intersection: green, yellow, all-red for each axis.
  Yellow uses a latched dilemma-zone rule (D-31): a fast car too close
  to stop gently proceeds and crosses before red, then all-red lets it
  clear; a farther, slower, queued, or blocked car brakes and stops.
- Safe spawning through a clear entry only; cars despawn at exits instead
  of wrapping to the opposite edge. Initial cars are deterministic, so
  north-south queues form and discharge soon after launch.
- `Esc` closes the window.
- Headless logic self-test: `dotnet run --project PixelDrivers -- --self-test`
  simulates 1x1 and 2x2 layouts for ten minutes each and 3x2/4x2/3x3
  layouts for five minutes each, checking queue gaps, red crossings,
  geometric conflicts, queue formation/discharge, spawn/despawn, and
  (Layer 12) pedestrian safety/counts and the cloud shadow.
- Verified 2026-12-20: build succeeded with 0 warnings/0 errors; self-test
  PASS over 600 simulated seconds (minimum bumper gap 16.0 px, 0 overlap
  violations, 0 red crossings, 0 conflict violations, queues discharged,
  366 spawned and 366 despawned). Xvfb screenshots at about 3s and 12s
  showed one intersection, centred right-hand lanes, four signal heads,
  and visible queues without overlap. Wenza then visually tested and
  accepted this layer; it is merged into `main`, while
  `feature/02-single-intersection-traffic` remains preserved as its snapshot.

## Layer 14 layout picker + statistics toggle awaiting Wenza test

- `feature/14-layout-picker` from layer 13 (`dc9b480`), local only,
  not pushed, not merged; `main` unchanged.
- The game opens on a centred layout menu with the simulation
  frozen as a live preview. Digits 1-5 select only the five
  self-test-verified layouts (1x1 default, 2x2, 3x2 SAFE/
  recommended with 6 intersections, 4x2, 3x3 MAX with 9), Enter
  starts play, L reopens the menu frozen during play, Esc still
  exits, and other commands are ignored behind the menu.
  Layouts are defined once in `Scene/CityLayouts.cs`; the
  self-test soaks build from the same definitions.
- Each menu row shows a true miniature drawn from that layout's
  own road lists scaled from the 1600x1000 core in city colours
  (roads, centre lines, intersection boxes, crosswalk strips,
  signal dot per intersection; drawn counts 1/4/6/8/9).
- Selecting a layout rebuilds city/simulation/cloud from scratch
  with a clean deterministic start (counters zero, Normal, day).
  The replacement is built before swapping, so a failed rebuild
  keeps the running layout, reverts the highlight, and shows a
  message instead of crashing; wrong keys are ignored and rapid
  repeated switching/open-close stays stable.
- S toggles the statistics panel (default shown, visual only,
  measuring continues, preference survives R and layout switches
  like the help preference). Help panel lists L, 1-5, Enter, S.
- Verification: build 0 warnings/0 errors; self-test
  `layout-picker` line PASS (default open 1x1, choices
  1/4/6/8/9, frozen until Enter, L reopen, rebuild resets,
  rapid 1-2-3-4-5-1 cycle with wrong digits and zero
  exceptions, thumbnail intersection counts, menu geometry at
  1600x1000/1920x800/900x1300/640x400, S toggle removes exactly
  the statistics panel), plus the full self-test over all five
  layouts. Screenshots in `screenshots-layout-picker` outside
  the repo: menu with true previews, 3x2 started with six
  intersections running, menu at 640x400, statistics hidden.
- If Wenza rejects this layer, return to
  `feature/13-hud-rush-hour`. Next after approval: final
  integration, report and packaging for 2026-12-27.

## Layer 13 HUD statistics + Rush Hour + day/night awaiting Wenza test

- `feature/13-hud-rush-hour` from layer 12 (`5132ba4`), local only,
  not pushed, not merged; `main` unchanged.
- Continuous text: HUD lettering is now continuous-stroke vector
  glyphs (polylines on a 3x5 design grid, thick Bresenham strokes
  with midpoint-circle joints) everywhere text appears — status
  chip, CONTROLS help, H HELP hint, toasts, statistics panel, Rush
  Hour indicator. Wenza rejected the segmented 3x5 pixel stamps;
  letters now read as one piece. No font files/textures.
- Statistics panel top-right (anchored to the visible rect, scaled
  by framebuffer height, compact below 600 px height): MODE
  NORMAL/RUSH HOUR, PASSED (cars that completed their route and
  left), AVG WAIT (mean stopped time under 5 px/s of cars that have
  left, in simulation seconds, 0 until the first car leaves), CARS
  + QUEUE (stopped now, same threshold), SPEED, CROSSINGS
  (completed pedestrian crossings), TIME. All measured, never
  decorative; Pause freezes them, +/- scales them, R zeroes them
  and returns to Normal/day.
- Rush Hour (P): demand target x1.5 under the 44-car cap with
  halved spawn interval through the same safe off-screen entry, and
  green lengthened 6 s to 9 s at each clock's next cycle boundary
  (never shortened, so Layer 12 pedestrian safety holds; yellow
  2 s/all-red 3 s unchanged; T still ends green early only).
  Pedestrian clearance: all-red extends, capped at 15 s, while a
  crosser is still active, and crossers detour around a queued car
  standing on the crosswalk — Rush spillback in 2x2/4x2 produced
  conflicting-green violations before this, 0 after.
- Day/night (N, Wenza request): 4 s gradual fade on scaled sim
  time (Pause freezes mid-fade, +/- scales it, R returns to day).
  Fragment-shader blue-grey tint with per-draw exemption (city
  full, cars 0.45, pedestrians 0.35, signals/HUD/glow exempt), lit
  windows and lamp halos from generated city geometry (every
  layout + resize extension), headlight beams and taillight glow
  per car, cloud shadow at half strength at night. Visual only;
  traffic timing/behaviour unchanged.
- Verification (2026-12-23): build 0 warnings/0 errors; full
  `--self-test` PASS including new `hud-rush` line (clock green
  6->9->6 with no truncation, measured demand over 180 s in 1x1:
  normal spawned=105 avgCars=13.6 passed=104 avgWait=5.3s, Rush
  spawned=163 avgCars=20.8 passed=154 avgWait=5.1s, reset zeroes
  stats/mode, Rush soak with toggles + T in every layout:
  violations 0, min pedestrian separation 18.0 px, HUD panel
  geometry inside the visible rect with no overlaps at
  1600x1000/1920x800/900x1300/640x400, help on and off) and
  `day-night` line (toggle/fade/pause-freeze/speed-scale/reset-day,
  palette differs, Rush+night soak violations 0 in every layout),
  plus all prior layout lines PASS (overlap/red/stopped-in-box/
  conflicts/pedestrian violations 0). Actual app screenshots under
  Xvfb inspected in `screenshots-layer13` outside the repo:
  stats-normal-1x1, rush-1x1 (21 cars, RUSH HOUR indicator),
  help-continuous-text (P/N lines), stats-2x2,
  resize-wide/tall/small, night-1x1 and night-rush-1x1 (lit
  windows, lamp halos, headlight beams, signals/crosswalks/HUD
  readable).
- Honest limits: AVG WAIT reads 0.0 s until the first queued car
  leaves (initial cars placed beyond the intersection pass with no
  wait); the statistics panel covers part of the top-right block in
  dense layouts and at 640x400 (compact mode, signals/crosswalks
  still visible); night tint is a shader grade, not per-material
  night art; pedestrian-clearance hold can delay a green by up to
  15 s in pathological spillback.
- If Wenza rejects this layer, return to
  `feature/12-pedestrians-cloud`. Next after approval: final
  integration (layers 03-13 into `main`), report and packaging for
  2026-12-27 delivery; turning only if time allows.

## Layer 12 pedestrians + cloud shadow awaiting Wenza test

- `feature/12-pedestrians-cloud` from layer 11 (`716669f`), not
  merged. The first version (one pedestrian per crosswalk) was
  pushed to GitHub as remote `dadb3fa` with Wenza approval on
  2026-12-23; the errand-population enhancement below is a local
  commit only until Wenza approves the upload. Green stays 6 s.
- Pedestrians (`Scene/Pedestrian.cs`): a deterministic errand
  population scaled by intersection count (16/28/36/40/40 in
  1x1/2x2/3x2/4x2/3x3). A sidewalk graph is built from the road
  lists (corner nodes, crosswalk endpoint nodes from the generated
  `City.ApproachMarkings`, and errand entrances along the sidewalks:
  36/48/50/44/72 per layout), so new roads get corners, crosswalks
  and errands automatically. Each person spawns at an errand
  entrance, walks the sidewalks (right-hand lanes, never through
  buildings or along road lanes) to another entrance, pauses there
  doing the errand, then picks a new destination, so city life is
  continuous. Roads are crossed only on generated crosswalks,
  parallel to the green axis, starting only when the remaining
  parallel green covers the full 164 px crossing plus setback and
  a 1 s margin (dense layouts add 0.6 s), the exit corner is clear,
  and no car body blocks the corridor; at most two cross per
  intersection in 1x1 and one in multi-intersection layouts;
  speeds 48/56/64 px/s with a 1.3x hurry while actually on the
  carriageway. Separation is a hard rule: no step is taken that
  brings anybody within 18 px of another pedestrian, with
  repulsion steering, right-hand bias, spread waiting bays,
  waiters stepping aside for a crosser, a reserved crossing
  corridor/exit, corner queueing, and stuck detection that
  reroutes a blocked walker. Primitive figures only:
  midpoint-circle head/hair, rounded body, Bresenham legs/arms
  with alternating swing, deterministic hat/bag variety and three
  figure scales; no textures.
- Cloud shadow (`Scene/CloudShadow.cs`): 3 translucent
  midpoint-ellipse TriangleFan blobs (alpha 0.10/0.12/0.14),
  non-uniform scale + ShearX(0.25), drifting 12 px/s and wrapping
  edge-to-edge with margin against the visible world rect, drawn
  above city/cars/pedestrians/signals and below the HUD.
- Both update inside `TrafficSimulation` substeps with the same
  scaled deltaTime as traffic: Pause freezes them, +/- scales them,
  T mid-crossing still clears through yellow + all-red, and R resets
  them deterministically. Signal timing and traffic behaviour are
  unchanged.
- Verification (2026-12-23, enhancement): build 0 warnings/0 errors;
  full `--self-test` PASS including the `pedestrians-cloud` line
  (counts 16/28/36/40/40 pedestrians, 4/16/24/32/36 crosswalks,
  36/48/50/44/72 errands, start rule, T mid-crossing ok in every
  layout, pause freeze, speed scaling, reset, cloud
  alpha/speed/shear/wrap) and per-layout pedestrian acceptance in
  the soaks (pedestrianViolations=0, pedestrianCarOverlaps=0,
  minPedestrianSeparation=18.0px in every layout,
  maxSimultaneousCrossing 2/1/1/1/1, completedCrossings
  45/92/87/110/129, errandArrivals 80/60/39/35/45), with all prior
  overlap/red/stopped-in-box/conflict counts still 0. Actual app
  screenshots under Xvfb inspected in `screenshots-layer12-people`
  outside the repo: people-1x1 and people-zoom-1x1 (sidewalk
  walking, separation, one person mid-crossing on the east
  crosswalk), people-2x2 (people at every corner/sidewalk),
  resize-wide-1920x800, resize-tall-900x1300 and
  resize-small-640x400 (fill-window, no bars, nobody stacked or
  inside a building).
- Honest limits: the population lives in the always-visible core
  city, so the resize extension has buildings/roads but no extra
  people; corner crowds can still make an individual wait through
  a green window, and a long-blocked walker reroutes to a nearer
  errand instead of forcing through.
- If Wenza rejects this layer, return to `feature/11-controls`;
  `main` unchanged. Next after approval: Layer 13 HUD statistics +
  Rush Hour (including the continuous one-piece HUD text fix).

## Layer 11 controls awaiting Wenza test

- `feature/11-controls` from layer 10 (remote `8a935a7`, local parent `4debad8`), not merged.
  Commands (edge-triggered `OnKeyDown`, +/- may repeat): Space
  pause/resume, +/- speed 0.25x/0.5x/1x/1.5x/2x/3x, C add car,
  T force signal, R reset, H help, Esc exit; mouse wheel speed,
  click intersection forces only that signal, click road adds a car
  on that route. A/F are undocumented aliases for C/T.
- Safety semantics: pause scales deltaTime to exactly zero in
  `Simulation/SimulationControls.cs`, freezing cars, signals,
  spawning and yellow commitments together with no resume jump;
  speed scales deltaTime (substepping unchanged). Add-car reuses the
  safe off-screen entry spawn under the 44-car cap and refuses
  visibly (`NO SAFE ENTRY`) instead of forcing overlap/pop-in.
  Force-signal (`SignalClock.RequestAdvance`) only ends the current
  green early; yellow and all-red always run in full and forcing
  while clearing is a no-op, so both axes are never green and a
  committed car still clears. Keyboard T forces every intersection
  independently (clearing ones no-op, so stagger may converge);
  mouse click forces one. Reset restores the
  deterministic fresh-simulation state (cars, phases, counters,
  indices, extension prepopulation) at the current visible rect and
  resets pause/speed.
- Feedback: `Scene/Hud.cs` status chip (RUN/PAUSED, speed, car
  count), help panel visible at startup, and command toasts, all
  primitive-drawn with a hand-defined 3x5 pixel glyph table,
  anchored to the visible rect and scaled by framebuffer height so
  resize never stretches it. No textures/fonts.
- Verification (2026-12-20): build 0 warnings/0 errors; full
  `--self-test` PASS including
  `controls PASS pauseFreeze=True speedEquiv=True addAccepted=6
  addRefused=74 capFilled=44/44 forcePhaseWalk=True bothGreen=False
  resetDeterministic=True picking=True commandSoakViolations=0`
  across 1x1/2x2/3x2/4x2/3x3, plus all prior layout/resize/graphics
  lines PASS (overlap/red/stopped-in-box/conflicts 0). Actual app
  screenshots under Xvfb with injected Space/+ keys:
  controls-help, controls-paused, controls-speed,
  resize-wide-1920x800, resize-tall-900x1300,
  resize-small-640x400 (screenshots-layer11).
- If Wenza rejects this layer, return to
  `feature/10-vehicle-city-visuals-v2`; `main` unchanged. Next after
  approval: Layer 12 pedestrians + cloud shadow.

## Layer 10 vehicle/city visuals v2 awaiting Wenza test

- `feature/10-vehicle-city-visuals-v2` from layer 09 (`4c915c4`), not
  merged. Wenza asked for more car/city development before Controls.
  Design review used parallel car/city/QA agents and the adapted local
  visual-design skill principles (flat top-down track, silhouette/value
  first, calm background, screenshot critique gate); no external code,
  scripts, textures or copied assets.
- Six vehicle silhouettes in one unchanged 72x50 collision envelope:
  sedan/taxi/police 70x40 body (48 footprint), hatchback 62x40 (48,
  front-bumper aligned), SUV/van 70x44 (50). Taxi checker/roof sign,
  generic police navy bands/light bar, SUV roof rails, van blank cargo
  roof/panel seams/sliding-door rail/rear doors. Larger headlights vs
  thin tail bar, lighter windscreen than rear glass, per-type sheared
  midpoint-ellipse shadows capped away from the centreline. Traffic
  geometry, stop lines, queues and spawn clearance are unchanged.
- City: larger varied footprints, height-implying facade strips and
  height-scaled cast shadows; shop awnings/signs, office window bands,
  warehouse loading doors/vents, garden/solar roofs; deterministic
  parking lots with stalls/parked silhouettes and courtyards with
  paths/benches/trees on the absolute parcel grid; sidewalk lamps,
  benches and planters segmented away from approaches; clustered
  trees; manholes. Resize extension remains seamless, no bars/stretch.
- Plan shift: controls 11, pedestrians/cloud 12, HUD/Rush Hour 13,
  turning 14 if time, final integration 15.
- Verified 2026-12-20: build 0 warnings/0 errors; self-test PASS
  1x1/2x2/3x2/4x2/3x3, minimum bumper gap 14.0-16.0 px, 0 overlap,
  0 red crossings, 0 stopped-in-box, 0 conflicts; graphics line
  primitives=5/5 with parking/courtyard/furniture/tree counts > 0.
  Xvfb screenshots 1x1/2x2/3x2/4x2, segment zoom and resize
  1920x800/900x1300/640x400 inspected.
- If Wenza rejects this layer, return to
  `feature/09-vehicle-city-visuals`; `main` unchanged.

## Layer 09 vehicle/city visuals awaiting Wenza test

- `feature/09-vehicle-city-visuals` from layer 08, not merged. Wenza
  asked for bigger, better cars and initial inspiration from famous
  2D games for cars/roads/buildings, to develop later. References
  studied for principles only (no copied assets/textures): Mini
  Motorways (saturated flat colour, rounded forms, negative space),
  Mini Metro (shape reads in a still frame), Pocket City (district
  colour, parks, building identity), GTA 1/2 (cars large in lane,
  dark glass, clear front, parapet roofs), Hotline Miami (dark
  outline/glass contrast; neon avoided), Cities: Skylines (road
  hierarchy, trees/sidewalks as scale cues; realism detail avoided).
  Sources: https://dinopoloclub.com/press/mini-motorways/ ,
  https://vectree.io/c/minimetro ,
  https://kotaku.com/pocket-city-is-a-damn-fine-city-building-game-1828075635 ,
  https://www.shamusyoung.com/twentysidedtale/?p=43083 ,
  https://en.wikipedia.org/wiki/Hotline_Miami ,
  https://www.paradoxinteractive.com:443/games/cities-skylines-ii/features/traffic-ai
- Cars: 58x32 nominal (about 46 across protruding wheels) ->
  72 long x 38 body / 50 footprint including wheels/mirrors, inside
  the unchanged 70 px lane. Tapered nose, dark outline, dark
  glasshouse with body-colour roof, windscreen/rear/side glass,
  bonnet/boot panels, tucked midpoint-circle wheels with hubs,
  mirrors, headlights/tail lights/bumpers, Bresenham door seams and
  handles, 10 paint colours, sheared midpoint-ellipse shadow kept.
  Simulation spacing/spawn/stop/clearance derive from Car.Length/
  Width, so queues and intersection occupancy use the bigger car.
- City: blue-grey asphalt with low-contrast tyre tracks and repair
  patches segmented around intersections, softened markings;
  buildings get parapet rim + inset roof slab in muted varied hues
  (terracotta/sage/slate/sand/brick/concrete), roof seams, sparse
  skylights, entrance door+canopy facing the nearest street edge,
  reflected roof plant kept; seeded grass parcels and two-tone
  grass parcels under buildings plus midpoint-circle trees on the absolute grid, clear of buildings,
  so resize extension matches the core. Signal association,
  per-approach consistency, and Layer 08 primitives/algorithms/
  transforms are preserved.
- Plan shift: 09 is visuals; controls move to 10, pedestrians/cloud
  11, HUD/Rush Hour 12, turning 13 if time, final integration 14.
- Verified 2026-12-20: build 0 warnings/0 errors; self-test PASS
  1x1/2x2/3x2/4x2/3x3, minimum bumper gap 14.0-16.0 px, 0 overlap,
  0 red crossings, 0 stopped-in-box, 0 conflicts; graphics line
  primitives=5/5. Xvfb screenshots 1x1/2x2/3x2/4x2, segment zoom,
  resize 1920x800/900x1300 inspected: cars larger and directional,
  queues fit lanes/segments, city fills frame undistorted.
- If Wenza rejects this layer, return to
  `feature/08-graphics-foundation`; `main` unchanged.

## Layer 08 Graphics Foundation awaiting Wenza test

- `feature/08-graphics-foundation` from layer 07 (`006ab43`), not merged.
  Requirement mapping: (1) five primitive types in scene - Triangles
  city/cars, TriangleFan signal lamps + car shadows, Lines curb arcs +
  sidewalk joints, LineLoop backplate outlines, Points DDA dotted
  guidance; (2) hand-written Bresenham/DDA/midpoint circle/midpoint
  ellipse in `Graphics/RasterAlgorithms.cs` with named adapters, used
  for mast arms/building outlines, dotted guidance, lamps/wheels/post,
  and car shadows; (3) vertex colours + vertex/fragment shaders;
  (4) translation/rotation/scaling/shearing/reflection via
  `Graphics/Transforms.cs` (car placement, sheared cast shadows,
  non-uniform building scale, reflected alternate roof plant);
  (5) matrices applied in `Shaders/basic.vert`.
- Verified 2026-12-20: build 0 warnings/0 errors; self-test PASS all
  layouts plus graphics-foundation line (bresenham=6 dda=6 circleR8=44
  ellipse31x17=140 primitives=5/5 lampFans=12 faceLoops=4 points=12
  sidewalkJoints=200 shearDet=1 reflectDet=-1); traffic soaks PASS
  0 overlap/red/conflicts. Xvfb screenshots 1x1, intersection zoom,
  resize 1920x800/900x1300/640x400 inspected: shadows/reflected roofs
  visible, lamps round, fill-window undistorted, no clutter added.
- If Wenza rejects this layer, return to
  `feature/07-intersection-visual-polish`; `main` unchanged.

## Layer 07 intersection visual polish awaiting Wenza test

- `feature/07-intersection-visual-polish` is implemented from
  `feature/06-consistent-road-markings` (`7f85198`) and is not merged.
  Final state: awaiting Wenza's visual test/approval. Next after
  approval: the Graphics lecture algorithms layer (not turning yet).
- Responsive fill-window replaces letterboxing (D-37 supersedes
  D-34): `Graphics/VisibleWorldRect.cs` keeps the 1600x1000 core safe
  area always fully visible and undistorted and grows the visible
  world rect along the spare axis; the GL viewport always covers the
  whole framebuffer, so there are no bars, frames, or empty margins
  at any size. Ground, blocks, sidewalks, segmented curbs, roads,
  centre/edge lines, and buildings continue 1700 px beyond the core;
  the extension adds no intersections and no signals. Buildings sit
  on an absolute seeded grid (same building wherever the window
  reveals it), narrow blocks get one centred scaled building, roof
  squares vary or drop, and the lightest building colour is darkened.
  Routes run into the extension; cars spawn/despawn 90 px outside the
  visible rect and the extension is prepopulated at startup and when
  a resize reveals new city, so nothing pops in at the frame edge.
  Trade-off: beyond aspects of roughly 0.35-5.2 the drawn extension
  ends and only the ground colour fills; prepopulated cars appear in
  newly revealed city on resize expansion instead of fading in.
- Signal faces are compact 56x22 strips centred 74 px before the road
  edge, lamps r8 at 18 px offsets, over their own lane only. Halo,
  white chevron tabs, and visor lip are removed; the mast arm is
  aligned with the face centre from a post on the driver's right
  sidewalk; shadow is a subtle dark offset. One fixed size at every
  density. Reviewer finding fixed: the old density scaling never
  applied because `Build` called `GetFaces` once per intersection
  (count always 1); faces are now generated once for the full list.
- Shared `Scene/ApproachGeometry.cs` compresses every approach:
  crosswalk 8-44 px before the edge (continental bars, transverse
  frame removed), stop line 52-58 (6 px, inside the edge line),
  stopped bumper 62 (clear of the crosswalk), face spanning 63-85
  (occludes neither leader nor stop line), arrow capped 44x22
  anchored 117 px before the edge and clamped into the free block
  (full arrows at map edges; compact chevron only on truly short
  blocks, off crosswalks where possible). In a 180 px segment the
  opposing face centres are 32 px apart longitudinally, so the 22 px
  faces stay separate. Curbs are segmented excluding crossing roads,
  centre-line stubs under 40 px are suppressed, the dotted box
  extension is centred symmetrically, white is softened, and
  curb/sidewalk definition is strengthened. Drawn stop lines and
  crosswalks come from the generated `ApproachMarking` records.
- Reviewer findings during development, all fixed and re-tested:
  (1) signal density scaling dead code (above); (2) first building
  pass shifted buildings to fit narrow blocks and neighbours
  overlapped/touched - placement now never shifts, narrow blocks get
  a centred scaled building, squashed cells become setback, and the
  self-test asserts no building overlaps another or a road;
  (3) spawn/despawn at the old fixed route ends would pop cars in at
  wide/tall frame edges - spawn/despawn now follow the visible rect
  with prepopulation, asserted pop-in/pop-out free.
- Verified 2026-12-20 on this branch: build 0 warnings/0 errors;
  self-test PASS in 1x1/2x2/3x2/4x2/3x3 (consistency counts
  4/16/24/32/36 approaches, compact chevrons only in 3x3 = 12, layout
  contract order/distances/caps, visible-rect math, off-screen
  spawn/despawn at 1920x800, 900x1300, 640x400 with 0 pop-ins and
  0 pop-outs, resize-expansion prepopulation; logic soaks 0 overlap,
  0 red crossings, 0 stopped-in-box, 0 conflicts). Xvfb screenshots
  inspected: 1x1, 2x2, 3x2, 4x2, 4x2 segment zoom, and resize
  1920x800 / 900x1300 / 640x400 - full-fill, undistorted, extension
  city and cars to every frame edge, faces separate in the segment.
- If Wenza rejects this layer, return to
  `feature/06-consistent-road-markings`; `main` is unchanged.

## Consistent-road-markings branch awaiting Wenza test

- `feature/06-consistent-road-markings` is implemented from
  `feature/05-signal-association` and is not merged. Wenza's criticism:
  direction arrows were missing on some approaches (and would not
  appear for added roads), work felt inconsistent, and the whole-road
  near-side faces still formed a back-to-back pair in the segment
  between two intersections that he could not interpret per direction.
- Audit before the fix (arrows present / expected): 1x1 4/4,
  2x2 12/16 (all missing were north/south approaches in the segment
  between the horizontal roads), 3x2 18/24, 3x3 18/36, 4x2 12/32.
  Root cause: `City.AddApproachArrows` used a fixed 155 px offset and
  silently omitted arrows on short blocks.
- Consistency rule (D-35): `City.ApproachMarkings` and
  `SignalHeadRenderer.GetFaces` generate exactly one arrow, signal
  face, stop line, and crosswalk per approach (4 per intersection)
  from the road lists alone. Arrows scale 56->28 px with free block
  length and become compact 20 px chevrons under ~190 px between
  intersection edges (minimum tested gap 110 px, 3x3); never omitted.
  Self-test asserts counts, uniqueness, correct right-hand lane for
  arrow+face, lane-only signal span, rounded corners = 4 per
  intersection, and buildings clear of roads, in every layout.
- Signal faces now span only the controlled lane (64 of 70 px), mast
  arm from the driver's right sidewalk. Five segment-zoom variants
  compared (whole-road near pair, lane-half offset, shared
  mid-segment gantry, far-side lane-half, dual): lane-half offset
  clearest. In a vertical segment, the southbound face+down-arrow sit
  in the west lane beside the lower intersection's stop line, and the
  northbound face+up-arrow sit in the east lane beside the upper
  intersection's stop line; visor lip faces each approach, chevrons
  point downstream. Each driver sees exactly one face aligned with
  their lane/arrow/stop line; the opposing face is in the other half
  of the road, offset to the other end of the segment.
- Verified 2026-12-20 on this branch: build 0 warnings/0 errors;
  self-test PASS including new 4x2 layout. Consistency counts:
  1x1 arrows/signals/stop/crosswalk 4/4/4/4 (0 compact),
  2x2 16 each (2 compact), 3x2 24 each (3 compact),
  4x2 32 each (18 compact), 3x3 36 each (18 compact);
  buildings clear of roads in all layouts. Logic soaks PASS with
  0 overlap, 0 red crossings, 0 stopped-in-box, 0 conflicts
  (yellow committed crossings 46/1/14/12/10). Xvfb screenshots
  1x1/2x2/3x2/4x2 plus a 2x2 segment zoom visually checked: every
  approach has an arrow (some momentarily under cars), opposing
  faces laterally separated, no clutter beyond compact chevrons on
  the shortest blocks.
- If Wenza rejects this layer, return to
  `feature/02-single-intersection-traffic`, not `main`.

## Signal-association branch awaiting Wenza test

- `feature/05-signal-association` is implemented from
  `feature/04-signal-wide-yellow` and is not merged. Wenza tested the
  wide far-side gantries in a 2x2 layout and found the signals in the
  road segment between two intersections ambiguous: he could not tell
  which signal belonged to which intersection/approach.
- Analysis: in reality a segment between two signalized intersections
  contains far-side heads whose faces point back toward the previous
  intersection (drivers who just crossed see only their backs) plus
  the next intersection's approach heads facing the opposite way.
  Facing, visors, and backplates distinguish them for a driver, who
  sees only indications aimed at them (MUTCD 4D.05 far-side primaries
  https://buildspec.codes/codes/mutcd/4d.05 ; 4D.06 visors directing
  indications specifically to approaching traffic and visibility
  limiting for other approaches
  https://buildspec.codes/codes/mutcd/4d.06). Top-down view removes
  that cue: every lamp is visible from above, so a far-side gantry
  sitting in the block, near the next approach's stop line, reads as
  belonging to the next intersection. Image/diagram references
  checked: diverging-diamond aerial/project with two signalized
  crossovers and mast arms
  https://www.timmons.com/project/two-kings-casino-traffic-divergent-diamond/ ;
  ASAM OpenDRIVE junction guideline diagrams noting duplicated
  traffic lights on poles/above roadway on both sides of pedestrian
  crossings
  https://publications.pages.asam.net/standards/ASAM_OpenDRIVE/ASAM_OpenDRIVE_Junction_guideline/1.0.0/junction-guidelines/06_common_junctions/06_common_junctions.html ;
  NACTO red-indications diagrams/photos of faces aimed per direction,
  louvered to limit visible distance, with supplemental faces where
  visibility requires
  https://nacto.org/publication/urban-bikeway-design-guide/designing-safe-intersections/unsignalized-intersections/red-indications/
- Four variants were rendered in Wenza's 2x2 layout and compared
  (contact sheet saved outside the repo as
  `pixel-drivers-signal-association-variants.png`): A current far-side
  wide gantry — ambiguous in the block; B near-side wide gantry at the
  stop line — each gantry hugs its own stop line/crosswalk and the
  block middle stays empty; C far-side plus visor/chevron cues —
  facing clearer but still detached from its stop line and close to
  the next one; D dual near-side primary plus smaller far-side
  repeater — most clutter, opposing repeaters crowd short vertical
  blocks. Variant B was implemented (D-33), keeping Wenza's wide
  full-road span, large lamps, no coloured stop-line strip, yellow
  dilemma behaviour, and MUTCD markings. A pale visor lip marks the
  approach-facing edge and white chevron tabs on the downstream edge
  point in the direction of travel. Known trade-off: the gantry
  briefly covers the front of a car queued at its stop line and cars
  exiting underneath it; screenshots showed this acceptable and the
  association unambiguous in 1x1, 2x2, and 3x2.
- Window resizing (D-34): the 1600x1000 world is never stretched.
  `Graphics/LetterboxViewport.cs` computes the largest centred
  viewport of world aspect inside the framebuffer (framebuffer
  pixels, so DPI scaling is correct); leftover space is dark
  letterbox/pillarbox bars cleared each frame. Minimum client size
  640x400 is set via OpenTK `MinimumClientSize` and enforced again by
  a custom guarded clamp in `MainWindow.OnResize` (guard flag
  prevents resize loops) for platforms ignoring the hint.
  `OnFramebufferResize` and per-frame recomputation keep the viewport
  correct across resizes/DPI changes. Self-test checks viewport math
  for wide/tall/exact/odd sizes; Xvfb screenshots at 1920x800
  (pillarbox), 900x1300 (letterbox), and 640x400 (exact minimum)
  visually checked: roads/cars/signals undistorted.
- Verified 2026-12-20 on this branch: build succeeded with 0
  warnings/0 errors; self-test PASS in 1x1/2x2/3x2/3x3 with 0
  overlap, 0 red crossings, 0 stopped-in-box, 0 conflicts (yellow
  committed crossings 46/1/14/10). Xvfb screenshots for 1x1, 2x2,
  and 3x2 visually checked.
- `feature/04-signal-wide-yellow` was implemented from
  `feature/03-signal-clarity-scaling` and is not merged. A new branch was
  used because Wenza made a local commit with his layout experiment on
  `feature/03-signal-clarity-scaling`; that commit stays untouched on the
  older branch in his clone. If he rejects this layer, return to
  `feature/02-single-intersection-traffic` (the last accepted step), not
  `main`.
- Wenza retested the far-side capsule design and rejected the coloured
  stop-line strip/bar and the small head. Signals are now wide far-side
  overhead gantries spanning nearly the full 140 px road width in front
  of approaching cars, with three large lamps (red left, yellow centre,
  green right from the driver's view), posts on both sidewalks, an
  offset shadow, and no stop-line strip (D-30, MUTCD 4D.05:
  https://buildspec.codes/codes/mutcd/4d.05). Depth/lamp size shrink
  slightly in dense layouts; the road-width span does not.
- Yellow dilemma-zone behaviour (D-31): proceed only inside reaction
  distance (0.9 s) + gentle braking distance (45 px/s^2) + 8 px, able
  to cross the stop line before yellow ends, exit unblocked, box
  unoccupied, leader committed or clear. Decision latched per car/stop;
  queued/slow cars stop; all-red clears committed cars. A relaxed
  predictive don't-block-the-box variant was tested and rejected during
  development because it produced cars stopped inside the box in
  2x2/3x2, so the conservative exit rule stays: in dense layouts a car
  may still stop on yellow when the exit is genuinely blocked.
- Road markings researched against MUTCD Part 3 and rebuilt in
  `Scene/City.cs` (D-32): double solid yellow centre line (the old
  white dashed centre line wrongly implied same-direction lanes) with
  a dotted yellow extension through the intersection box only; solid
  white edge lines discontinued across intersecting approaches and
  crosswalks; white stop lines before continental crosswalks, now with
  transverse boundary lines; white straight-ahead arrows in approach
  lanes only where block length allows (omitted on short dense
  blocks); rounded curb corners. Intentionally not changed: no
  painted intersection box or crosshatching, no same-direction lane
  lines (one lane per direction), no turn arrows (turning not yet
  implemented), simulation geometry/stop points unchanged. Sources:
  https://mutcd.fhwa.dot.gov/HTM/2009/part3/part3b.htm and
  https://buildspec.codes/codes/mutcd/3b.11
- Scaling behaviour from layer 3 is preserved: traffic demand spreads
  across routes; don't-block-the-box and intersection reservation
  prevent queue spillback overlap in tested layouts. Scaling limit
  unchanged: 3x3 is safe but congested/slow; denser/closer layouts
  need new tests (D-28).
- Window resizing (D-34): the 1600x1000 world is never stretched.
  `Graphics/LetterboxViewport.cs` computes the largest centred
  viewport of world aspect inside the framebuffer (framebuffer
  pixels, so DPI scaling is correct); leftover space is dark
  letterbox/pillarbox bars cleared each frame. Minimum client size
  640x400 is set via OpenTK `MinimumClientSize` and enforced again by
  a custom guarded clamp in `MainWindow.OnResize` (guard flag
  prevents resize loops) for platforms ignoring the hint.
  `OnFramebufferResize` and per-frame recomputation keep the viewport
  correct across resizes/DPI changes. Self-test checks viewport math
  for wide/tall/exact/odd sizes; Xvfb screenshots at 1920x800
  (pillarbox), 900x1300 (letterbox), and 640x400 (exact minimum)
  visually checked: roads/cars/signals undistorted.
- Verified 2026-12-20 on this branch: build succeeded with 0
  warnings/0 errors. Self-test PASS: direct yellow dilemma cases
  (close/fast proceeds; far, slow, and cannot-cross-before-red stop),
  default 1x1 (600s, 46 yellow crossings), Wenza 2x2 (600s, 1 yellow
  crossing — exits are usually blocked by downstream queues there),
  dense 3x2 (300s, 14 yellow crossings), dense 3x3 (300s, 10 yellow
  crossings); 0 overlap, 0 red crossings, 0 stopped-inside-box
  observations, and 0 geometric conflicts in every layout. Xvfb
  screenshots for 1x1, 2x2, and 3x2 were visually checked: gantries
  span the road, markings/arrows read clearly, and dense layouts stay
  unambiguous though paired gantries between close intersections are
  visually heavy.

## Rejected attempt

- A later local lane-network attempt kept the original
  two-horizontal/two-vertical city; Wenza tested and rejected it because
  cars appeared to run on lane lines, did not stop properly, and
  overlapped. It was not merged and must not be pushed as this step.
- This branch instead builds on `feature/01-configurable-intersections`
  (4176ae7), preserving that branch as a snapshot.

## Missing or incomplete

- Cars do not turn yet; routes are straight only in this step.
- (Layer 08, awaiting test) five primitive types, lecture algorithms, shear/reflection.
- HUD statistics and Rush Hour are not implemented. Controls are
  implemented in Layer 11; pedestrians and the cloud shadow in
  Layer 12.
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

Wenza tests `feature/12-pedestrians-cloud` in Visual Studio once he
approves pushing it: Git > Fetch, Git > Manage Branches, check out
`origin/feature/12-pedestrians-cloud`, press F5, then watch
pedestrians wait/cross parallel to green at every crosswalk, press
T while one is mid-crossing, Space pause (pedestrians and cloud
freeze), +/- speed, R reset, resize wide/tall/small, Esc. Merge
only after his approval; if rejected, check out
`feature/11-controls`. Next layer after approval: 13 HUD statistics
+ Rush Hour.

## Handoff checklist

After each step, record: files changed, behavior added, how it was tested, screenshot if visual, remaining gaps, and the next single step.

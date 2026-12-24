# Architecture

```text
Pixel-Drivers/
├─ AGENTS.md
├─ README.md
├─ PixelDrivers.sln
├─ docs/
└─ PixelDrivers/
   ├─ PixelDrivers.csproj
   ├─ Program.cs
   ├─ MainWindow.cs
   ├─ Graphics/
   │  ├─ Renderer.cs
   │  ├─ Shader.cs
   │  └─ ShapeBatch.cs
   ├─ Simulation/
   │  ├─ Route.cs
   │  ├─ TrafficNetwork.cs
   │  ├─ TrafficSimulation.cs
   │  ├─ SimulationControls.cs
   │  ├─ LayoutPicker.cs
   │  └─ SelfTest.cs
   ├─ Scene/
   │  ├─ City.cs
   │  ├─ Intersection.cs
│  ├─ SignalHeadRenderer.cs
   │  ├─ Car.cs
   │  ├─ SignalClock.cs
   │  ├─ Palette.cs
   │  ├─ Pedestrian.cs
   │  ├─ CloudShadow.cs
   │  ├─ CityLayouts.cs
   │  └─ Hud.cs
   └─ Shaders/
      ├─ basic.vert
      └─ basic.frag
```

## Responsibilities

- `Program.cs`: application entry point only.
- `MainWindow.cs`: window, input, and coordination of update/render. Every frame the GL viewport covers the whole framebuffer and the orthographic projection is the `VisibleWorldRect` for the framebuffer aspect (DPI-correct), so the 1600x1000 core is always fully visible, extra space reveals extension city, and nothing stretches or letterboxes; a guarded custom clamp enforces the 640x400 minimum client size even where the OpenTK hint is ignored. The visible rect is passed to the simulation for off-screen spawn/despawn.
- `Graphics/VisibleWorldRect.cs`: pure fill-window view math (core safe area plus extension along the spare axis), unit-checked in the self-test for wide/tall/exact/odd framebuffer sizes.
- `Graphics/Renderer.cs`: VAO/VBO, draws batch.Primitive, sets point-size/round-point uniforms every draw.
- `Graphics/Shader.cs`: shader loading/compilation and uniforms.
- `Graphics/RasterAlgorithms.cs`: pure integer lecture algorithms (Bresenham, DDA, midpoint circle/ellipse, scanline spans), headless-tested.
- `Graphics/Transforms.cs`: named model matrices (translate/rotate/scale/shear/reflect), row-vector application order.
- `Graphics/ShapeBatch.cs`: one batch per primitive type (Triangles/TriangleFan/Lines/LineLoop/Points) plus lecture adapters DrawLineBresenham/DrawLineDdaPoints/DrawCircleMidpoint/DrawEllipseMidpointFan; fan/loop batches hold exactly one shape.
- `Scene/City.cs`: configurable road lists; generates blocks/buildings on an absolute seeded grid (narrow blocks get one centred scaled building), one `Intersection` per horizontal/vertical road pair, rounded curb corners, segmented curbs excluding crossing roads, and MUTCD-style markings (double yellow centre line with stubs under 40 px suppressed and a symmetrically centred dotted box extension, discontinued white edge lines, stop lines and continental crosswalks drawn from the generated records, no crosswalk frame). Ground/blocks/sidewalks/roads/lines/buildings continue 1700 px beyond the core for the fill-window view, with no new intersections/signals. Consistency rule D-35: `ApproachMarkings` holds exactly one generated arrow/stop-line/crosswalk set per approach (4 per intersection) derived only from the road lists; arrows are capped 44x22, anchored by distance to their signal and clamped into the free block, compact chevrons only on truly short blocks. Building footprints and marking/curb segment counts are exposed for self-test assertions.
- `Scene/Intersection.cs`: one crossing and its independent `SignalClock`.
- `Scene/ApproachGeometry.cs`: single source of truth for approach distances (crosswalk 8-44, stop line 52-58, bumper 62, face centre 74 at 56x22, arrow cap/anchor) shared by City, SignalHeadRenderer, TrafficNetwork, and the self-test.
- `Scene/SignalHeadRenderer.cs`: draws one compact 56x22 near-side overhead signal strip per approach centred 74 px before the road edge, over its controlled lane only, with lamps r8 at 18 px offsets (red left, yellow centre, green right from the driver's view), a mast arm aligned with the face centre from a post on the driver's right sidewalk, and a subtle dark offset shadow; no halo, chevron tabs, visor lip, or coloured stop-line strip. `GetFaces` exposes the generated placements (4 per intersection) for consistency tests and `Build` generates them once for the full list at one fixed size. `MainWindow` draws signals after cars so passing underneath never hides a face.
- `Simulation/TrafficNetwork.cs`: builds right-hand straight routes from the configured city, running into the drawn extension beyond the core; each route carries one stop point per intersection passed, from the shared `ApproachGeometry` stop distance.
- `Simulation/TrafficSimulation.cs`: acceleration/braking, signal stopping with a latched yellow dilemma-zone decision, same-lane queueing, don't-block-the-box exit checks, intersection-occupancy reservation, signal-clock updates, and spawn/despawn just outside the current visible world rect with extension prepopulation at startup and on resize expansion. Traffic demand and initial cars scale across configured routes. Layer 12: it also owns the `PedestrianSystem` and `CloudShadow`, updating both inside each simulation substep with the same scaled deltaTime (pedestrians start against the new signal phase and start-of-step car positions; the cloud wraps against the current visible rect), and `Reset` restores both deterministically.
- `Scene/Pedestrian.cs`: `Pedestrian` (errand-running figure; waiting/crossing/pause states, parallel-green start rule with full-crossing + 1 s margin, primitive figure drawing with hat/bag variety) and `PedestrianSystem` (sidewalk graph from the road lists: corners, generated crosswalk endpoints, errand entrances; deterministic population scaled by intersections; Dijkstra errand routes; hard 18 px separation with repulsion/right-hand lanes/waiting bays/corner queueing/stuck reroute; crossing cap two in 1x1, one per intersection in multi-intersection layouts; arrival/crossing counters, batch rebuild).
- `Scene/CloudShadow.cs`: three translucent midpoint-ellipse blobs (alpha 0.10-0.14), non-uniform scale + ShearX(0.25) model matrices, 12 px/s drift wrapping at the visible-rect edge with margin.
- `Simulation/SelfTest.cs`: headless tests for 1x1, 2x2, 3x2, 4x2, and 3x3 layouts: per-layout consistency counts (arrows/signals/stop lines/crosswalks = 4 per intersection, correct lane), the Layer 07 layout contract (approach order, crosswalk/stop/face distances, arrow caps, no overlaps, buildings clear of roads and each other), direct yellow dilemma-zone cases, fill-window visible-rect math, off-screen spawn/despawn at wide/tall/small sizes, Layer 11 controls checks, Layer 12 pedestrians/cloud checks (counts, start rule, T mid-crossing, pause/speed, cloud wrap), and logic soaks with yellow/red crossing counts, stopped-inside-box checks, geometric conflict checks, and per-frame pedestrian acceptance. Layout signal phases are reset before each soak so checks cannot leak state into each other.
- `Scene/Car.cs`: route distance/speed state and model matrix; mesh drawing only.
- `Shaders/basic.vert`: `Projection × View × Model` transformation.
- `Shaders/basic.frag`: fragment color from vertex color.

## Frame flow

Input → simulation update with `deltaTime` → build shape batches → send matrices → draw each batch with its primitive type.

`City`/`Intersection` define the scalable layout, `Simulation` owns traffic behavior, `Graphics` knows how to draw, and `MainWindow` coordinates them. Adding a road is configuration plus network construction, not a rewrite of car logic. Do not add an engine or ECS layer.

## Layer 09 vehicle/city visuals

`Scene/Car.cs` owns the 72x38 body / 48 px footprint and the detailed
top-down mesh (outline, tapered body, glasshouse, lights, mirrors,
midpoint-circle wheels, Bresenham door seams); simulation spacing
derives from `Car.Length`/`Car.Width`. `Scene/City.cs` adds segmented
tyre tracks/asphalt patches, parapet/inset roofs with seams/skylights/
entrances, and absolute-grid seeded grass/trees clear of buildings,
so the resize extension stays consistent. `Scene/Palette.cs` holds
the muted building hues and 10 car paints. No new files, textures,
or simulation rules.


## Layer 10 vehicle/city visuals v2

`Scene/Car.cs` owns `VehicleType` and per-type pixel specs. All types
share the 72x50 collision envelope; painted bodies are front-bumper
aligned inside it, so `TrafficSimulation` geometry is unchanged and
only its deterministic vehicle factory chooses type/colour/speed
factor. `MainWindow` caches meshes by (type, colour) and shadows by
type. `Scene/City.cs` generates building character, parking lots,
courtyards and street furniture deterministically from absolute grids,
segmented away from roads/approaches, so resize extension matches the
core. Counts are exposed for the self-test.

## Layer 11 controls

Input flow: `MainWindow` edge-triggered keyboard/mouse events ->
`Simulation/SimulationControls.cs` (pure pause/speed state; scaled
deltaTime is exactly zero while paused) and command methods on
`TrafficSimulation` (`TryAddCar` safe-entry spawn under the fleet
cap, `ForceSignal` ending green early via
`SignalClock.RequestAdvance` with yellow/all-red never skipped,
deterministic `Reset`, `IntersectionAt`/`RouteAt` mouse picking).
`MainWindow.ScreenToWorld` inverts the fill-window projection for
clicks and is self-tested at wide/tall/small aspects. `Scene/Hud.cs`
draws the status chip, help panel and command toasts from primitives
with continuous-stroke vector lettering (polylines on a 3x5 design
grid, thick Bresenham strokes with midpoint-circle joints; Layer 13
replaced the segmented pixel glyphs at Wenza's direction), anchored
to the visible rect and scaled by framebuffer height; no textures or
font files.

## Layer 12 pedestrians + cloud shadow

`Scene/Pedestrian.cs` builds a sidewalk graph from the road lists
(corner nodes, crosswalk endpoint nodes from `City.ApproachMarkings`,
errand entrances along the sidewalks), so the consistency rule
(D-35) covers pedestrians too: a new road brings its corners,
crosswalks and errands with no extra configuration. A deterministic
population scaled by intersection count (16-40) runs errands on the
graph: walk the sidewalks to an entrance, pause, pick a new one.
Roads are crossed only on generated crosswalks, parallel to the
green axis, starting only when the remaining parallel green covers
the 164 px crossing plus setback and a 1 s margin inside the
unchanged 6 s green (dense layouts add 0.6 s), with the exit corner
clear and the corridor car-free. Every step keeps a hard 18 px
personal separation. `Scene/CloudShadow.cs` draws three translucent
midpoint-ellipse fans with a light shear above the scene and below
the HUD, wrapping against the visible world rect.
`TrafficSimulation` updates both with the same scaled deltaTime as
cars and signals, so Layer 11 pause/speed/reset semantics apply
unchanged. `MainWindow` draws pedestrians after cars, signals after
pedestrians, then the cloud, then the HUD overlay.


## Layer 13 HUD statistics, Rush Hour, day/night

`TrafficSimulation` measures the statistics the top-right HUD panel
shows: passed cars (= despawned), average stopped wait (per-car
accumulation while speed < 5 px/s, averaged over cars that have
left), current queue count, plus mode/crossings/time. Rush Hour
(`ToggleRushHour`, P key) raises the demand target x1.5 under the
44-car cap with a halved spawn interval and asks every
`SignalClock` for a 9 s green, applied only at cycle boundaries so a
running green is never truncated; yellow/all-red never change, and
all-red extends (capped at 15 s) while a crosser is still active, so
Rush spillback never gives a conflicting green over a pedestrian.
Day/night state lives in `SimulationControls` (N key): a 0-1 mix
fading over 4 scaled seconds (Pause freezes it, +/- scales it, R
returns to day). `MainWindow` passes the mix to the fragment shader
(`uNightMix`/`uNightExempt` per draw: city full tint, cars and
pedestrians partial, signals/HUD/glow exempt) and builds a glow
batch from generated city geometry (`City.LitWindows`,
`City.LampPositions`) plus per-car headlight beams/taillight glow.
Night is visual only; traffic timing and behaviour never read it.

## Layer 14 layout picker, statistics toggle

`Scene/CityLayouts.cs` is the single definition of the five
verified layouts (1x1/2x2/3x2/4x2/3x3); the picker menu and the
self-test soaks both build from it. `Simulation/LayoutPicker.cs`
is the pure menu state (open at launch, digit select, Enter
confirm, L reopen); `MainWindow` freezes update/render state
behind the menu, rebuilds city/simulation/cloud from scratch on
selection (replacement built before swapping, so a failure keeps
the running layout with a message), and ignores other commands
while the menu is open. `Scene/Hud.cs` draws the centred menu
with a true miniature per row, scaled from each layout's road
lists in city colours. S toggles the statistics panel visually
only; measuring continues and the preference survives R and
layout switches.

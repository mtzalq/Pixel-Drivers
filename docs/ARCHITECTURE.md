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
   │  └─ SelfTest.cs
   ├─ Scene/
   │  ├─ City.cs
   │  ├─ Intersection.cs
│  ├─ SignalHeadRenderer.cs
   │  ├─ Car.cs
   │  ├─ SignalClock.cs
   │  ├─ Palette.cs
   │  ├─ Pedestrian.cs        [planned]
   │  ├─ CloudShadow.cs       [planned]
   │  └─ Hud.cs               [planned]
   └─ Shaders/
      ├─ basic.vert
      └─ basic.frag
```

## Responsibilities

- `Program.cs`: application entry point only.
- `MainWindow.cs`: window, input, and coordination of update/render. Resize/FramebufferResize handlers recompute a centred letterbox/pillarbox viewport from framebuffer pixels (DPI-correct) so the 1600x1000 world never stretches; a guarded custom clamp enforces the 640x400 minimum client size even where the OpenTK hint is ignored.
- `Graphics/LetterboxViewport.cs`: pure aspect-ratio viewport math, unit-checked in the self-test for wide/tall/exact/odd framebuffer sizes.
- `Graphics/Renderer.cs`: VAO/VBO and OpenGL draw calls.
- `Graphics/Shader.cs`: shader loading/compilation and uniforms.
- `Graphics/ShapeBatch.cs`: hand-written shape vertex generation.
- `Scene/City.cs`: configurable road lists; generates blocks/buildings, one `Intersection` per horizontal/vertical road pair, rounded curb corners, and MUTCD-style markings (double yellow centre line with dotted box extension, discontinued white edge lines, stop lines, continental crosswalks with boundaries). Consistency rule D-35: `ApproachMarkings` holds exactly one generated arrow/stop-line/crosswalk set per approach (4 per intersection) derived only from the road lists; arrows scale with free block length and become compact chevrons on very short blocks, never omitted. Building footprints and marking segment counts are exposed for self-test assertions.
- `Scene/Intersection.cs`: one crossing and its independent `SignalClock`.
- `Scene/SignalHeadRenderer.cs`: draws one wide near-side overhead signal face per approach immediately before its stop line, spanning only the controlled lane (64 of 70 px), with three large lamps (red left, yellow centre, green right from the driver's view), a pale visor lip on the approach-facing edge, white chevron tabs pointing in the direction of travel, a mast arm from the driver's right sidewalk across that lane only, and an offset shadow. `GetFaces` exposes the generated placements (4 per intersection) for consistency tests. Lane-half span is the D-35 fix: whole-road faces covered the opposing lane and opposing faces in a segment read as a back-to-back pair. No coloured stop-line strip. `MainWindow` draws signals after cars so passing underneath never hides a face.
- `Simulation/TrafficNetwork.cs`: builds right-hand straight routes from the configured city; each route carries one stop point per intersection passed.
- `Simulation/TrafficSimulation.cs`: acceleration/braking, signal stopping with a latched yellow dilemma-zone decision, same-lane queueing, don't-block-the-box exit checks, intersection-occupancy reservation, safe spawning/despawning, and signal-clock updates. Traffic demand and initial cars scale across configured routes.
- `Simulation/SelfTest.cs`: headless tests for 1x1, 2x2, 3x2, 4x2, and 3x3 layouts: per-layout consistency counts (arrows/signals/stop lines/crosswalks = 4 per intersection, correct lane, lane-only signal span, buildings clear of roads), direct yellow dilemma-zone cases, letterbox math, and logic soaks with yellow/red crossing counts, stopped-inside-box checks, and geometric conflict checks.
- `Scene/Car.cs`: route distance/speed state and model matrix; mesh drawing only.
- `Shaders/basic.vert`: `Projection × View × Model` transformation.
- `Shaders/basic.frag`: fragment color from vertex color.

## Frame flow

Input → simulation update with `deltaTime` → build shape batches → send matrices → draw each batch with its primitive type.

`City`/`Intersection` define the scalable layout, `Simulation` owns traffic behavior, `Graphics` knows how to draw, and `MainWindow` coordinates them. Adding a road is configuration plus network construction, not a rewrite of car logic. Do not add an engine or ECS layer.

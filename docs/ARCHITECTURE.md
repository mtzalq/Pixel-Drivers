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
- `Scene/City.cs`: configurable road lists; generates blocks/buildings, one `Intersection` per horizontal/vertical road pair, rounded curb corners, and MUTCD-style markings (double yellow centre line with dotted box extension, discontinued white edge lines, stop lines, continental crosswalks with boundaries, approach arrows where block length allows).
- `Scene/Intersection.cs`: one crossing and its independent `SignalClock`.
- `Scene/SignalHeadRenderer.cs`: draws one wide near-side overhead gantry signal per approach immediately before its stop line, spanning nearly the full road width with three large lamps (red left, yellow centre, green right from the driver's view), a pale visor lip on the approach-facing edge, white chevron tabs pointing in the direction of travel, posts on both sidewalks, and an offset shadow. Near-side placement is a top-down readability adaptation: far-side heads land in the block between adjacent intersections and read as belonging to the next intersection when all faces/backs are visible at once. No coloured stop-line strip. `MainWindow` draws signals after cars so passing underneath never hides a face.
- `Simulation/TrafficNetwork.cs`: builds right-hand straight routes from the configured city; each route carries one stop point per intersection passed.
- `Simulation/TrafficSimulation.cs`: acceleration/braking, signal stopping with a latched yellow dilemma-zone decision, same-lane queueing, don't-block-the-box exit checks, intersection-occupancy reservation, safe spawning/despawning, and signal-clock updates. Traffic demand and initial cars scale across configured routes.
- `Simulation/SelfTest.cs`: headless logic soak tests for 1x1, 2x2, 3x2, and 3x3 layouts, including direct yellow dilemma-zone cases, yellow/red crossing counts, stopped-inside-box checks, and geometric conflict checks.
- `Scene/Car.cs`: route distance/speed state and model matrix; mesh drawing only.
- `Shaders/basic.vert`: `Projection × View × Model` transformation.
- `Shaders/basic.frag`: fragment color from vertex color.

## Frame flow

Input → simulation update with `deltaTime` → build shape batches → send matrices → draw each batch with its primitive type.

`City`/`Intersection` define the scalable layout, `Simulation` owns traffic behavior, `Graphics` knows how to draw, and `MainWindow` coordinates them. Adding a road is configuration plus network construction, not a rewrite of car logic. Do not add an engine or ECS layer.

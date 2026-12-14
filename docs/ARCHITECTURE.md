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
   │  └─ Simulation.cs        [approved, not implemented yet]
   ├─ Scene/
   │  ├─ City.cs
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
- `MainWindow.cs`: window, input, and coordination of update/render.
- `Graphics/Renderer.cs`: VAO/VBO and OpenGL draw calls.
- `Graphics/Shader.cs`: shader loading/compilation and uniforms.
- `Graphics/ShapeBatch.cs`: hand-written shape vertex generation.
- `Simulation/Simulation.cs`: pause, speed, rush hour, spawning, statistics, and simulation state.
- `Scene/*`: city elements and their behavior.
- `Shaders/basic.vert`: `Projection × View × Model` transformation.
- `Shaders/basic.frag`: fragment color from vertex color.

## Frame flow

Input → simulation update with `deltaTime` → build shape batches → send matrices → draw each batch with its primitive type.

`Scene` knows traffic behavior, `Graphics` knows how to draw, and `MainWindow` coordinates them. Do not add an engine or ECS layer.

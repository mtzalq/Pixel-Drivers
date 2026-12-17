# Project Status

Last updated: 2026-12-17

## Working now

- OpenTK window and OpenGL 3.3 core rendering.
- Vertex and fragment shaders with model/view/projection matrices.
- Configurable city road lists; the default map has one horizontal road, one vertical road, and one intersection.
- City blocks, roads, sidewalks, lane lines, crossings, and buildings are generated from the configured road layout.
- Each intersection owns an independent 20-second traffic signal clock.
- Cars are generated on configured roads, stop before the nearest red/yellow intersection ahead, and keep spacing from the vehicle ahead.
- `Esc` closes the window.

## Missing or incomplete

- The current implementation has not yet been built or visually tested after the configurable-intersection refactor.
- Rendering uses only `PrimitiveType.Triangles`; at least four primitive types are required.
- Reflection or shearing is not yet clearly demonstrated.
- Pedestrians, cloud shadows, HUD/statistics, Rush Hour, and controls beyond `Esc` are not implemented.
- Final report, screenshots, and submission package are pending.

## Approved direction

- Seven simple scene elements: roads, signals, cars, pedestrians, buildings, cloud shadows, HUD.
- Architecture folders: `Graphics`, `Simulation`, `Scene`, and `Shaders`.
- Innovations: hand-drawn statistics HUD and Rush Hour.
- Main bonus: cars stop behind the vehicle ahead.
- No pathfinding, textures/images, sound, 3D, complex particles, or day/night mode in the first complete version.
- Default layout is one intersection; future layouts are formed by adding/removing road segments in the city configuration.
- Every intersection has its own independent signal clock.

## Next step

Build and run this branch in Visual Studio. Verify the one-intersection default visually, then temporarily add a second road segment to each road list and verify that four intersections render and control traffic independently.

## Handoff checklist

After each step, record: files changed, behavior added, how it was tested, screenshot if visual, remaining gaps, and the next single step.

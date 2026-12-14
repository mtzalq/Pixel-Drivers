# Project Status

Last updated: 2026-12-14

## Working now

- OpenTK window and OpenGL 3.3 core rendering.
- Vertex and fragment shaders with model/view/projection matrices.
- City blocks, roads, sidewalks, lane lines, crossings, and buildings.
- 15 cars at different speeds, rotating with road direction.
- 20-second signal cycle; cars stop when their signal is not green.
- Cars keep spacing from the vehicle ahead.
- `Esc` closes the window.

## Missing or incomplete

- Rendering uses only `PrimitiveType.Triangles`; at least four primitive types are required.
- Reflection or shearing is not yet clearly demonstrated.
- Pedestrians are not implemented.
- Cloud shadows are not implemented.
- HUD/statistics and number rendering are not implemented.
- Rush Hour innovation is not implemented.
- Controls beyond `Esc` are not implemented.
- Team GitHub contributions, final report, screenshots, and submission package are pending.

## Approved direction

- Seven simple scene elements: roads, signals, cars, pedestrians, buildings, cloud shadows, HUD.
- Architecture folders: `Graphics`, `Simulation`, `Scene`, and `Shaders`.
- Innovations: hand-drawn statistics HUD and Rush Hour.
- Main bonus: cars stop behind the vehicle ahead.
- No pathfinding, textures/images, sound, 3D, complex particles, or day/night mode in the first complete version.

## Next step

Graphics Foundation: support real primitive types (`Points`, `Lines`, `LineLoop`, `Triangles`, `TriangleFan`), lecture-based line/circle/ellipse helpers, and a visible shearing application. Do not implement or push it until the exact change is explicitly agreed.

## Handoff checklist

After each step, record: files changed, behavior added, how it was tested, screenshot if visual, remaining gaps, and the next single step.

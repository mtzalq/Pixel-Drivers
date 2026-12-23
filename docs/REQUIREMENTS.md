# Requirements

## Course requirements (mandatory)

1. At least four different OpenGL primitive types.
2. Hand-written line, circle, and ellipse drawing functions.
3. Colors, vertex colors, a vertex shader, and a fragment shader.
4. At least four geometric transformations, including translation, rotation, scaling, and reflection or shearing.
5. Transformation matrices applied inside the vertex shader.
6. Smooth time-based animation using `deltaTime`.
7. Keyboard or mouse interaction with at least three commands. — Implemented in Layer 11 (`feature/11-controls`): Space pause/resume, +/- and mouse-wheel simulation speed, C add car (safe entry only), T force signal (ends green early; yellow/all-red always run), R deterministic reset, H help overlay, mouse click on an intersection (force that signal) or road (add car on that route), Esc exit.
8. At least six scene elements, including at least three moving at different speeds.
9. Organized classes/functions with clear comments; not one large file.
10. At least two original team innovations.
11. GitHub repository with real contributions from every member.

## Project scope

- A calm, readable 2D top-down smart-city traffic simulation.
- Cars follow fixed lanes, stop at red signals, resume on green, and keep spacing.
- Pedestrians wait at crossings and cross when allowed. — Implemented in Layer 12 (`feature/12-pedestrians-cloud`): one pedestrian per generated crosswalk, parallel-green crossing starting only with the full crossing plus a 1 s margin inside the unchanged 6 s green, at most two crossing per intersection, speeds 48/56/64 px/s.
- A moving cloud shadow provides the slowest scene motion. — Implemented in Layer 12: three translucent midpoint-ellipse blobs (alpha 0.10-0.14) with light shear drifting at 12 px/s and wrapping at the visible edge, above the city/cars and below the HUD.
- A hand-drawn HUD shows simple traffic statistics.
- Rush Hour changes vehicle demand and signal timing together.

## Out of scope for the first complete version

3D, game engines, pathfinding AI, loaded textures/images, sound, complex particle systems, and day/night mode.

## Submission

Complete source ZIP, 2–3 page report PDF, GitHub link, shaders, required assets, README with run instructions and controls, final screenshots, implemented-requirements list, bonus explanation, and each student's contribution. Remove `bin/` and `obj/` before packaging and test from a clean copy.

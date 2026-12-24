# Requirements

## Course requirements (mandatory)

1. At least four different OpenGL primitive types.
2. Hand-written line, circle, and ellipse drawing functions.
3. Colors, vertex colors, a vertex shader, and a fragment shader.
4. At least four geometric transformations, including translation, rotation, scaling, and reflection or shearing.
5. Transformation matrices applied inside the vertex shader.
6. Smooth time-based animation using `deltaTime`.
7. Keyboard or mouse interaction with at least three commands. — Implemented in Layer 11 (`feature/11-controls`): Space pause/resume, +/- and mouse-wheel simulation speed, C add car (safe entry only), T force signal (ends green early; yellow/all-red always run), R deterministic reset, H help overlay, mouse click on an intersection (force that signal) or road (add car on that route), Esc exit. Layer 13 adds P Rush Hour and N day/night; Layer 14 adds the layout picker (L opens, 1-5 choose among the five verified layouts with true miniature previews, Enter starts) and S statistics-panel toggle.
8. At least six scene elements, including at least three moving at different speeds.
9. Organized classes/functions with clear comments; not one large file.
10. At least two original team innovations. — Hand-drawn statistics HUD and Rush Hour (Layer 13), plus errand-running pedestrians with hard personal separation and day/night mode.
11. GitHub repository with real contributions from every member.

## Project scope

- A calm, readable 2D top-down smart-city traffic simulation.
- Cars follow fixed lanes, stop at red signals, resume on green, and keep spacing.
- Pedestrians wait at crossings and cross when allowed. — Implemented in Layer 12 (`feature/12-pedestrians-cloud`): one pedestrian per generated crosswalk, parallel-green crossing starting only with the full crossing plus a 1 s margin inside the unchanged 6 s green, at most two crossing per intersection, speeds 48/56/64 px/s.
- A moving cloud shadow provides the slowest scene motion. — Implemented in Layer 12: three translucent midpoint-ellipse blobs (alpha 0.10-0.14) with light shear drifting at 12 px/s and wrapping at the visible edge, above the city/cars and below the HUD.
- A hand-drawn HUD shows simple traffic statistics. — Implemented in Layer 13 (`feature/13-hud-rush-hour`): top-right statistics panel (mode, passed cars, average stopped wait, cars/queue, sim speed, pedestrian crossings, elapsed time), all measured by the simulation, with continuous-stroke vector lettering replacing the segmented pixel glyphs.
- Rush Hour changes vehicle demand and signal timing together. — Implemented in Layer 13: P toggles demand target x1.5 (cap 44) with halved spawn interval and green lengthened 6 s to 9 s at cycle boundaries (never shortened, preserving Layer 12 pedestrian safety; yellow/all-red unchanged, plus a capped pedestrian-clearance extension of all-red).
- Day/night mode (added at Wenza's request in Layer 13, originally out of scope): N toggles a gradual 4 s fade to a dark blue-grey city with lit windows, lamp halos and headlight/taillight glow; simulation behaviour unchanged.
- Layout choice before play (added at Wenza's request in Layer 14): the game opens on a menu of the five verified layouts (1x1 to 3x3) with true miniature previews drawn from each layout's road data; digits choose with a frozen live preview, Enter starts, L reopens during play. S hides/shows the statistics panel (visual only).

## Out of scope for the first complete version

3D, game engines, pathfinding AI, loaded textures/images, sound, and complex particle systems. (Day/night was originally out of scope; Wenza added it in Layer 13.)

## Submission

Complete source ZIP, 2–3 page report PDF, GitHub link, shaders, required assets, README with run instructions and controls, final screenshots, implemented-requirements list, bonus explanation, and each student's contribution. Remove `bin/` and `obj/` before packaging and test from a clean copy.

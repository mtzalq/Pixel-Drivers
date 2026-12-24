# PIXEL DRIVERS — Agent Guide

This file is the entry point for any human or AI agent continuing the project.

## Read first

1. `README.md` — what the project is and how to run it.
2. `docs/STATUS.md` — what works, what is missing, and the next agreed step.
3. `docs/REQUIREMENTS.md` — course requirements and project scope.
4. `docs/DECISIONS.md` — confirmed decisions; anything absent is only a proposal.
5. `docs/ARCHITECTURE.md` — folders, files, responsibilities, and data flow.
6. `docs/PLAN.md` — phases, dates, owners, and acceptance criteria.
7. `docs/WORKFLOW.md` — branches, commits, pull requests, and file ownership.
8. `docs/LECTURE-MAP.md` — how lecture topics map to implementation.

## Non-negotiable constraints

- C# + OpenTK, direct OpenGL, 2D only. No Unity, Unreal, or other game engine.
- Keep the scope small enough for every team member to understand and explain.
- Work one agreed step at a time. Do not treat a proposal as a decision.
- Do not push to GitHub until the exact step and content are explicitly agreed.
- Each team member commits and pushes the part they personally implemented and understood.
- Never commit passwords, access keys, registration codes, `bin/`, `obj/`, or `.vs/`.
- Update `docs/STATUS.md` after every completed step and `docs/DECISIONS.md` after every new agreement.

## Current state

The city, roads, buildings, six vehicle types, signal cycle, stopping at red, queueing, five primitive types, lecture raster algorithms, and shear/reflection transforms already exist (layers 01-10, unmerged snapshots awaiting Wenza test/approval). Layer 11 (`feature/11-controls`) adds pause/speed/add-car/force-signal/reset/help/mouse controls with a primitive-drawn overlay. Layer 12 (`feature/12-pedestrians-cloud`) adds an errand-running pedestrian population (16-40 scaled by intersections) on a sidewalk graph built from the road lists (corners, generated crosswalk endpoints, errand entrances), with hard 18 px personal separation, crossing only at generated crosswalks parallel to green and starting only with full crossing + 1 s margin inside the unchanged 6 s green (max two crossing per intersection in 1x1, one in multi-intersection layouts, 48/56/64 px/s) and a 3-blob translucent midpoint-ellipse cloud shadow (alpha 0.10-0.14, light shear, 12 px/s, wraps at the visible edge), both on the same scaled deltaTime as traffic. Layer 13 (`feature/13-hud-rush-hour`) adds the measured statistics
HUD (passed cars, average stopped wait, queue), continuous-stroke
HUD text, Rush Hour on P (demand x1.5, green lengthened 6 s to 9 s
at cycle boundaries, pedestrian-clearance all-red extension), and
day/night on N (4 s fade, lit windows/lamp halos/headlights, visual
only). Layer 14 (`feature/14-layout-picker`) opens on a layout
choice menu (digits 1-5 for the five verified layouts 1x1-3x3
with true miniature previews drawn from each layout's road data,
Enter starts, L reopens frozen during play) and adds S to
hide/show the statistics panel (visual only).

## Build and run

- Open `PixelDrivers.sln` in Visual Studio and press F5, or run the project with the .NET SDK.
- The project targets the framework declared in `PixelDrivers/PixelDrivers.csproj` and restores OpenTK from NuGet.
- Controls: Space pause, +/- speed, C add car, T force signal, P rush hour, N day/night, R reset, H help, S statistics on/off, L layout menu (1-5 pick, Enter start), click intersection/road, mouse wheel speed, Esc closes. Pause/speed also freeze/scale pedestrians and the cloud shadow.

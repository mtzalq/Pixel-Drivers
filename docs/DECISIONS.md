# Confirmed Decisions

Anything not listed here is a proposal, not a decision.

| ID | Decision |
|---|---|
| D-01 | Project: Smart City Traffic Simulation |
| D-02 | Team name: PIXEL DRIVERS |
| D-03 | C# + OpenGL through OpenTK, 2D |
| D-04 | Direct OpenGL rendering; no game engines |
| D-05 | Three.js is out of scope |
| D-06 | Transformations use matrices inside the vertex shader |
| D-07 | Animation uses `deltaTime`, not frame count |
| D-08 | Agree scope and requirements before coding a step |
| D-09 | Keep planning documents short and readable |
| D-10 | Requirements should be single testable statements |
| D-11 | Deadline: 27 December 2026 |
| D-12 | Sun/clouds are represented by a moving cloud shadow in the top-down view |
| D-13 | Scope is locked to seven scene elements; no new feature after day 6 |
| D-14 | Record every new agreement in project documentation |
| D-15 | Use a thin `Simulation` layer beside `Graphics`, `Scene`, and `Shaders` |
| D-16 | Each member pushes their own understood contribution; no GitHub push without explicit agreement on exact content |
| D-17 | The default city layout contains one horizontal road, one vertical road, and one intersection |
| D-18 | Intersections are generated from configured road segments; each intersection owns an independent traffic signal clock |
| D-19 | The later local lane-network attempt that kept the 2x2 city was rejected after Wenza's test and must not be merged or pushed as the approved step |
| D-20 | Traffic movement work builds on `feature/configurable-intersections`, preserving its configurable City/Intersection model and independent signal clocks |
| D-21 | Each traffic step must be visibly testable together: right-hand lane centring, braking/stopping, queueing, safe spawning, and no overlap |
| D-22 | Revised traffic work is pushed as a separate branch/snapshot for Wenza to fetch and test in Visual Studio; `main`, the original baseline, and `feature/configurable-intersections` remain preserved, with no merge to `main` before Wenza tests and approves |
| D-23 | Record every new decision in the appropriate existing project file; create and index a new Markdown file only when no existing file fits |
| D-24 | Signal timing includes an all-red clearance interval after yellow for each axis |
| D-25 | Wenza visually tested and accepted `feature/single-intersection-traffic`; it is adopted into `main` while its layer branch remains preserved |
| D-26 | Use a layered, composable branch workflow: preserve `baseline/original`; develop and test each feature layer on its own branch; merge accepted layers into the complete runnable `main`; branch dependent layers from prior layers; keep layer branches as snapshots; combine selected layers only on an integration branch with compatibility tests |
| D-27 | Superseded by D-29: Wenza tested the right-hand curb, parallel-housing signal convention and found it not clear enough, so it must not be adopted as the final signal presentation |
| D-28 | Scaling is verified for the tested 1x1, 2x2, 3x2, and 3x3 layouts only; denser or closer layouts require new compatibility/queue-spillback tests and are not claimed to scale without limit |
| D-29 | Superseded by D-30: far-side overhead mast-arm faces with an active-colour stop-line bar; Wenza retested and rejected the strip/bar system and the small head |
| D-30 | Superseded by D-33: wide far-side overhead gantry spanning nearly the full road width in front of approaching cars, three large lamps red-left/yellow-centre/green-right from the driver's view, gantry posts on both sidewalks, and no coloured stop-line strip (MUTCD 4D.05: https://buildspec.codes/codes/mutcd/4d.05); implemented on `feature/signal-wide-yellow` from `feature/signal-clarity-scaling` so Wenza's local layout commit on the older branch is untouched; adoption requires Wenza's test, rejection returns to `feature/single-intersection-traffic` |
| D-31 | Yellow uses a dilemma-zone rule: proceed only when inside reaction distance (0.9 s) + gentle braking distance (45 px/s^2) + 8 px margin, able to cross the stop line before yellow ends, with exit unblocked, box unoccupied, and any leader committed or clear; the decision is latched per car/stop, queued/slow cars stop, and all-red clears committed cars; no red entry is permitted |
| D-32 | Road markings follow MUTCD Part 3 adapted to top-down scale: double solid yellow centre line with dotted yellow extension through the box only, white edge lines discontinued across intersecting approaches/crosswalks, white stop lines before continental crosswalks with transverse boundaries, rounded curb corners, and deliberately no painted intersection box/crosshatching (sources: https://mutcd.fhwa.dot.gov/HTM/2009/part3/part3b.htm , https://buildspec.codes/codes/mutcd/3b.11). Its 'arrows only where block length allows' clause is superseded by D-35 |
| D-33 | Superseded in span by D-35: signal association in top-down view uses one wide near-side overhead gantry immediately before each approach stop line, with a pale visor lip on the approach-facing edge and white chevron tabs pointing in the direction of travel; far-side, far-side-with-cues, and dual near+far variants were rendered in 2x2 and rejected for block-between-intersections ambiguity or clutter. Real-world far-side primaries (MUTCD 4D.05 https://buildspec.codes/codes/mutcd/4d.05 ; visors directing indications to approaching traffic, 4D.06 https://buildspec.codes/codes/mutcd/4d.06) rely on drivers seeing only faces aimed at them, which top-down view removes. Image/diagram references: https://www.timmons.com/project/two-kings-casino-traffic-divergent-diamond/ , https://publications.pages.asam.net/standards/ASAM_OpenDRIVE/ASAM_OpenDRIVE_Junction_guideline/1.0.0/junction-guidelines/06_common_junctions/06_common_junctions.html , https://nacto.org/publication/urban-bikeway-design-guide/designing-safe-intersections/unsignalized-intersections/red-indications/ . Implemented on `feature/signal-association` from `feature/signal-wide-yellow`; adoption requires Wenza test, rejection returns to `feature/single-intersection-traffic` |
| D-34 | Window resizing preserves the 1600x1000 world aspect ratio via a centred letterbox/pillarbox GL viewport computed from framebuffer pixels (DPI-correct), with dark bars; minimum client size 640x400 is set via OpenTK MinimumClientSize and enforced again by a custom guarded clamp in MainWindow.OnResize for platforms ignoring the hint; implemented on `feature/signal-association` awaiting Wenza test |
| D-35 | Consistency rule: every approach of every intersection gets exactly one generated direction arrow, signal face, stop line, and crosswalk, derived only from the configured road lists, so adding roads can never silently drop approach furniture; the self-test counts them (4 per intersection) in 1x1/2x2/3x2/4x2/3x3. Arrows scale with free block length (56 px down to 28 px) and become a compact 20 px chevron on very short blocks (under ~190 px between intersection edges; minimum tested gap 110 px in 3x3), never omitted. Signal faces span only the controlled lane (64 of 70 px), not the whole two-way road: whole-road faces made opposing faces in the segment between adjacent intersections read as a back-to-back pair Wenza could not interpret. Five segment-zoom variants were compared (whole-road near pair, lane-half offset pair, shared mid-segment gantry, far-side lane-half, dual); lane-half offset won, each face aligned with its lane arrow/stop line, visor lip facing its approach, chevrons pointing downstream. Implemented on `feature/consistent-road-markings` from `feature/signal-association`; adoption requires Wenza test, rejection returns to `feature/single-intersection-traffic` |

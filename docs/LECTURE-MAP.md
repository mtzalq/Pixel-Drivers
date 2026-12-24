# Lecture Map

| Lecture | Topic | Project use |
|---|---|---|
| 1 | Computer graphics introduction | Report background |
| 2 | Primitives, DDA, Bresenham line | All five primitives in scene; `DrawLineBresenham` mast arms/building outlines/roof seams/car door seams/curb arcs, `DrawLineDdaPoints` dotted guidance as round `Points`, sidewalk joints as `Lines` |
| 3 | Midpoint/Bresenham circle | `DrawCircleMidpointFan` signal lamps (TriangleFan), `DrawCircleMidpoint` wheels/tree canopies/post/rounded corners, backplate `LineLoop` outline from midpoint arcs |
| 4 | Midpoint ellipse | `DrawEllipseMidpointFan` car cast shadows and the Layer 12 cloud shadow blobs (TriangleFan) |
| 5 | Polygon fill | Roads, buildings, cars, filled shapes |
| 6 | Transformations and matrices | `Graphics/Transforms.cs`: car scale/rotate/translate, shadow ShearX(0.22), cloud-shadow non-uniform scale + ShearX(0.25), building non-uniform scale, reflected roof plant (det -1); matrices applied in vertex shader, row-vector order Scale*Shear/Reflect*Rotate*Translate |
| 7 | Window, viewport, clipping | Projection and resize handling; Layer 11 input: keyboard commands (Space/+/-/C/T/R/H/Esc), mouse-wheel speed, and mouse picking as the inverse viewport transform (`MainWindow.ScreenToWorld`, self-tested at wide/tall/small aspects); Layer 14 layout menu is a viewport-anchored centred panel whose per-layout miniatures are the city geometry scaled into a thumbnail rect (window-to-viewport mapping again), S toggles the statistics panel |
| 8–9 | Revision | Viva preparation |

Lectures define the concepts and algorithms. Folder structure, class names, and OpenTK implementation choices are project design decisions documented in `ARCHITECTURE.md` and `DECISIONS.md`.

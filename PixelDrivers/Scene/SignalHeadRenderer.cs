using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>
/// Draws one near-side overhead traffic-signal face for every approach,
/// over the lane it controls only (D-35 lane-half association: each
/// face aligned with its lane arrow and stop line, opposing faces in
/// opposite lane halves beside their own stop lines).
///
/// Layer 07 strip-down: the face is a compact 56x22 strip (span x
/// thickness) centred 74 px before the intersecting road edge, with
/// three lamps of radius 8 at 18 px offsets (red left, yellow centre,
/// green right from the driver's view). The active-lamp halo, white
/// chevron tabs, and pale visor lip are removed: at this size they
/// read as clutter and the lane alignment already carries the
/// association. The mast arm is aligned with the face centre and runs
/// from a post on the driver's right sidewalk across that lane only.
/// A subtle dark offset shadow keeps the overhead read. The face
/// downstream edge (63 px before the road) clears the stopped leader's
/// bumper (62) and the stop line (52-58). Layer 10 shifts the face
/// 18 px toward the driver's-right curb so a queued leader's roof and
/// direction stay readable under the overhead face.
/// Drawn after the cars. No coloured stop-line strip.
/// </summary>
public static class SignalHeadRenderer
{
    /// <summary>One generated signal face; count is always 4 x intersections.</summary>
    public sealed record SignalFace(
        string IntersectionId,
        ApproachDirection Direction,
        Vector2 Centre,
        float Span,
        float Thickness);

    /// <summary>
    /// Face placements generated from the intersection list alone, so
    /// every added intersection automatically gets four faces and the
    /// self-test can count them. Each centre is over its approach lane
    /// (35 px right of the road centreline), 74 px before the
    /// intersection edge. One fixed size at every layout density: the
    /// old per-count scaling is gone.
    /// </summary>
    public static List<SignalFace> GetFaces(IReadOnlyList<Intersection> intersections)
    {
        var faces = new List<SignalFace>();
        foreach (Intersection intersection in intersections)
        {
            float xa = intersection.VerticalRoad.X0;
            float xb = intersection.VerticalRoad.X1;
            float ya = intersection.HorizontalRoad.Y0;
            float yb = intersection.HorizontalRoad.Y1;
            float cx = intersection.CenterX;
            float cy = intersection.CenterY;
            float lane = ApproachGeometry.LaneOffset;
            float before = ApproachGeometry.FaceCentreBeforeEdge;

            faces.Add(new SignalFace(intersection.Id, ApproachDirection.Eastbound,
                new Vector2(xa - before, cy + lane + 18f),
                ApproachGeometry.FaceSpan, ApproachGeometry.FaceThickness));
            faces.Add(new SignalFace(intersection.Id, ApproachDirection.Westbound,
                new Vector2(xb + before, cy - lane - 18f),
                ApproachGeometry.FaceSpan, ApproachGeometry.FaceThickness));
            faces.Add(new SignalFace(intersection.Id, ApproachDirection.Southbound,
                new Vector2(cx - lane - 18f, ya - before),
                ApproachGeometry.FaceSpan, ApproachGeometry.FaceThickness));
            faces.Add(new SignalFace(intersection.Id, ApproachDirection.Northbound,
                new Vector2(cx + lane + 18f, yb + before),
                ApproachGeometry.FaceSpan, ApproachGeometry.FaceThickness));
        }
        return faces;
    }

    public static void Build(
        ShapeBatch batch, List<ShapeBatch> lampFans, List<ShapeBatch> faceLoops,
        IReadOnlyList<Intersection> intersections)
    {
        batch.Clear();
        lampFans.Clear();
        faceLoops.Clear();

        // Faces are generated once for the full intersection list.
        // (The old Build called GetFaces per intersection, so its
        // density scaling always saw a count of one and never applied;
        // Layer 07 uses one fixed face size instead.)
        var states = intersections.ToDictionary(
            intersection => intersection.Id,
            intersection => (
                EastWest: State(intersection.Signals.EastWestGreen,
                    intersection.Signals.EastWestYellow),
                NorthSouth: State(intersection.Signals.NorthSouthGreen,
                    intersection.Signals.NorthSouthYellow)));

        foreach (SignalFace face in GetFaces(intersections))
        {
            var state = states[face.IntersectionId];
            int lamp = face.Direction is ApproachDirection.Eastbound
                or ApproachDirection.Westbound ? state.EastWest : state.NorthSouth;
            AddApproach(batch, lampFans, faceLoops, face, lamp);
        }
    }

    private static int State(bool green, bool yellow) => green ? 2 : (yellow ? 1 : 0);

    private static void AddApproach(
        ShapeBatch batch, List<ShapeBatch> lampFans, List<ShapeBatch> faceLoops,
        SignalFace face, int state)
    {
        Vector2 headCentre = face.Centre;
        Vector2 direction = face.Direction switch
        {
            ApproachDirection.Eastbound => Vector2.UnitX,
            ApproachDirection.Westbound => -Vector2.UnitX,
            ApproachDirection.Southbound => Vector2.UnitY,
            _ => -Vector2.UnitY
        };

        // Screen Y grows downward. This is the driver's left-hand side:
        // eastbound -> north, westbound -> south, southbound -> east,
        // northbound -> west.
        Vector2 driverLeft = new(direction.Y, -direction.X);
        bool horizontalTravel = face.Direction
            is ApproachDirection.Eastbound or ApproachDirection.Westbound;

        float halfSpan = face.Span * 0.5f;
        float halfThickness = face.Thickness * 0.5f;
        Vector2 leftEnd = headCentre + driverLeft * halfSpan;
        Vector2 rightEnd = headCentre - driverLeft * halfSpan;

        // Mast arm aligned with the face centre, from a post on the
        // driver's right sidewalk (52 px right of the lane centre puts
        // the post mid-sidewalk) across the controlled lane only. It
        // must not reach into the opposing lane.
        Vector2 post = headCentre - driverLeft * 34f;
        batch.DrawLineBresenham(post, leftEnd, 6f, Palette.Housing);
        batch.DrawCircleMidpoint(post, 7f, Palette.Housing);
        batch.DrawCircleMidpoint(post, 3f, Palette.Curb);

        // Subtle dark offset shadow, then the backplate itself.
        AddBackplate(batch, headCentre + new Vector2(3f, 4f),
            horizontalTravel, halfSpan, halfThickness, Palette.Shadow);
        AddBackplate(batch, headCentre,
            horizontalTravel, halfSpan, halfThickness, Palette.Housing);

        Color4 red = state == 0 ? Palette.Red : Palette.LightOff;
        Color4 yellow = state == 1 ? Palette.Yellow : Palette.LightOff;
        Color4 green = state == 2 ? Palette.Green : Palette.LightOff;

        // Backplate outline as one LineLoop (inset rounded perimeter).
        faceLoops.Add(BuildBackplateLoop(
            headCentre, horizontalTravel, halfSpan, halfThickness));

        // Driver's view: red left, yellow centre, green right. Each lamp
        // is a midpoint-circle outline filled as a TriangleFan.
        foreach ((Vector2 centre, Color4 colour) in new[]
        {
            (headCentre + driverLeft * ApproachGeometry.LampOffset, red),
            (headCentre, yellow),
            (headCentre - driverLeft * ApproachGeometry.LampOffset, green)
        })
        {
            var fan = new ShapeBatch(PrimitiveType.TriangleFan);
            fan.DrawCircleMidpointFan(centre, ApproachGeometry.LampRadius, colour);
            lampFans.Add(fan);
        }
    }

    private static void AddBackplate(
        ShapeBatch batch,
        Vector2 centre,
        bool horizontalTravel,
        float halfSpan,
        float halfThickness,
        Color4 colour)
    {
        // Long axis across the road, perpendicular to travel: vertical for
        // east/west approaches, horizontal for north/south approaches.
        if (horizontalTravel)
        {
            batch.AddRoundedRect(
                centre.X - halfThickness, centre.Y - halfSpan,
                centre.X + halfThickness, centre.Y + halfSpan,
                8f, colour);
        }
        else
        {
            batch.AddRoundedRect(
                centre.X - halfSpan, centre.Y - halfThickness,
                centre.X + halfSpan, centre.Y + halfThickness,
                8f, colour);
        }
    }

    private static ShapeBatch BuildBackplateLoop(
        Vector2 centre, bool horizontalTravel, float halfSpan, float halfThickness)
    {
        float inset = 1.5f;
        float a = halfThickness - inset; // across travel
        float b = halfSpan - inset;      // along face span
        var points = new List<Vector2>();
        // Rounded-rectangle perimeter sampled from midpoint-circle arcs.
        foreach ((float sx, float sy) in new[] { (1f, 1f), (-1f, 1f), (-1f, -1f), (1f, -1f) })
        {
            var arc = RasterAlgorithms.MidpointCircle(0, 0, 7)
                .Where(p => Math.Sign(p.X) == sx || p.X == 0)
                .Where(p => Math.Sign(p.Y) == sy || p.Y == 0)
                .OrderBy(p => Math.Atan2(p.Y, p.X));
            foreach (var p in arc)
            {
                float across = sx * (a - 7f) + p.X;
                float along = sy * (b - 7f) + p.Y;
                points.Add(horizontalTravel
                    ? centre + new Vector2(across, along)
                    : centre + new Vector2(along, across));
            }
        }
        points = points
            .OrderBy(p => Math.Atan2(p.Y - centre.Y, p.X - centre.X))
            .Distinct().ToList();
        var loop = new ShapeBatch(PrimitiveType.LineLoop);
        loop.AddLoop(points, Palette.LightOff);
        return loop;
    }
}

using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>
/// Draws one wide near-side overhead traffic-signal face for every
/// approach, immediately before that approach's stop line, spanning
/// only the lane it controls (half the two-way road).
///
/// Why lane-half, not whole-road (D-35): the previous whole-road
/// gantry also covered the opposing lane, so in the segment between
/// two intersections the two opposing faces formed a back-to-back
/// pair spanning the full road and Wenza could not tell which face
/// belonged to which direction. Five variants were compared in a
/// segment zoom (whole-road near pair, lane-half offset pair, single
/// shared gantry with opposite half faces, far-side lane-half, dual
/// near+far). Lane-half offset won: each face sits over its own
/// approach lane, aligned with that lane's arrow and stop line, the
/// opposing face is laterally separated into the other half of the
/// road and longitudinally offset beside its own stop line, a pale
/// visor lip marks the approach-facing edge, and white chevrons on
/// the downstream edge point in the direction of travel. A shared
/// mid-segment gantry was clear but detached from both stop lines;
/// far-side faces land in the next segment; dual faces clutter.
///
/// "Wide" is preserved across the controlled lane: the face spans
/// 64 of the 70 px lane with three large lamps (red left, yellow
/// centre, green right from the driver's view). A mast arm reaches
/// from a post on the driver's right sidewalk across that lane only.
/// No coloured stop-line strip. Drawn after the cars with an offset
/// shadow so it reads as overhead infrastructure.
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
    /// self-test can count them. Each centre is over its approach
    /// lane (35 px right of the road centreline), 94 px before the
    /// intersection edge, just upstream of its stop line.
    /// </summary>
    public static List<SignalFace> GetFaces(IReadOnlyList<Intersection> intersections)
    {
        float scale = ScaleFor(intersections.Count);
        var faces = new List<SignalFace>();
        foreach (Intersection intersection in intersections)
        {
            float xa = intersection.VerticalRoad.X0;
            float xb = intersection.VerticalRoad.X1;
            float ya = intersection.HorizontalRoad.Y0;
            float yb = intersection.HorizontalRoad.Y1;
            float cx = intersection.CenterX;
            float cy = intersection.CenterY;

            faces.Add(new SignalFace(intersection.Id, ApproachDirection.Eastbound,
                new Vector2(xa - 94f, cy + 35f), Span, Thickness * scale));
            faces.Add(new SignalFace(intersection.Id, ApproachDirection.Westbound,
                new Vector2(xb + 94f, cy - 35f), Span, Thickness * scale));
            faces.Add(new SignalFace(intersection.Id, ApproachDirection.Southbound,
                new Vector2(cx - 35f, ya - 94f), Span, Thickness * scale));
            faces.Add(new SignalFace(intersection.Id, ApproachDirection.Northbound,
                new Vector2(cx + 35f, yb + 94f), Span, Thickness * scale));
        }
        return faces;
    }

    // Face spans its 70 px approach lane, never the opposing lane.
    private const float Span = 64f;
    private const float Thickness = 30f;

    private static float ScaleFor(int intersectionCount) => intersectionCount switch
    {
        <= 1 => 1.00f,
        <= 4 => 0.94f,
        _ => 0.88f
    };

    public static void Build(ShapeBatch batch, IReadOnlyList<Intersection> intersections)
    {
        batch.Clear();
        float scale = ScaleFor(intersections.Count);

        foreach (Intersection intersection in intersections)
        {
            int eastWest = State(
                intersection.Signals.EastWestGreen, intersection.Signals.EastWestYellow);
            int northSouth = State(
                intersection.Signals.NorthSouthGreen, intersection.Signals.NorthSouthYellow);

            foreach (SignalFace face in GetFaces(new[] { intersection }))
            {
                int state = face.Direction is ApproachDirection.Eastbound
                    or ApproachDirection.Westbound ? eastWest : northSouth;
                AddApproach(batch, face, state, scale);
            }
        }
    }

    private static int State(bool green, bool yellow) => green ? 2 : (yellow ? 1 : 0);

    private static void AddApproach(
        ShapeBatch batch,
        SignalFace face,
        int state,
        float scale)
    {
        ApproachDirection approach = face.Direction;
        Vector2 headCentre = face.Centre;
        Vector2 direction = approach switch
        {
            ApproachDirection.Eastbound => Vector2.UnitX,
            ApproachDirection.Westbound => -Vector2.UnitX,
            ApproachDirection.Southbound => Vector2.UnitY,
            _ => -Vector2.UnitY
        };

        // Screen Y grows downward. This is the driver's left-hand side:
        // eastbound -> north, westbound -> south, southbound -> east,
        // northbound -> west. The gantry's long axis runs from the
        // driver's right to left, across the whole road.
        Vector2 driverLeft = new(direction.Y, -direction.X);
        bool horizontalTravel = approach is ApproachDirection.Eastbound or ApproachDirection.Westbound;

        float span = face.Span;                    // controlled lane only
        float thickness = face.Thickness;          // depth along travel
        float halfSpan = span * 0.5f;
        float halfThickness = thickness * 0.5f;

        Vector2 leftEnd = headCentre + driverLeft * halfSpan;
        Vector2 rightEnd = headCentre - driverLeft * halfSpan;

        // Mast arm behind the backplate, from a post on the driver's
        // right sidewalk across the controlled lane only. It must not
        // reach into the opposing lane: that whole-road span is what
        // made opposing faces read as one back-to-back pair.
        Vector2 beamOffset = direction * (halfThickness + 5f * scale);
        Vector2 post = rightEnd - driverLeft * 30f + beamOffset;
        batch.AddLine(post, leftEnd + beamOffset, 8f * scale, Palette.Housing);
        batch.AddCircle(post, 9f * scale, 16, Palette.Housing);
        batch.AddCircle(post, 4f * scale, 12, Palette.Curb);

        // Offset shadow, then the wide dark backplate itself.
        Vector2 shadowCentre = headCentre + new Vector2(5f, 7f);
        AddBackplate(batch, shadowCentre, horizontalTravel, halfSpan, halfThickness, scale, Palette.Curb);
        AddBackplate(batch, headCentre, horizontalTravel, halfSpan, halfThickness, scale, Palette.Housing);

        // Directional cues for the top-down viewer, who sees backs and
        // faces simultaneously: a pale visor lip on the approach-facing
        // (upstream) edge, and white chevron tabs on the downstream
        // edge pointing in the direction of travel, toward the
        // intersection this signal controls.
        Vector2 visorCentre = headCentre - direction * (halfThickness + 2.5f * scale);
        batch.AddLine(
            visorCentre + driverLeft * halfSpan,
            visorCentre - driverLeft * halfSpan,
            5f * scale, Palette.Line);
        foreach (float across in new[] { -20f, 20f })
        {
            Vector2 tabBase = headCentre + direction * halfThickness + driverLeft * across;
            batch.AddTriangle(
                tabBase + direction * 13f * scale,
                tabBase + driverLeft * 8f * scale,
                tabBase - driverLeft * 8f * scale,
                Palette.Line);
        }

        Color4 red = state == 0 ? Palette.Red : Palette.LightOff;
        Color4 yellow = state == 1 ? Palette.Yellow : Palette.LightOff;
        Color4 green = state == 2 ? Palette.Green : Palette.LightOff;
        float lampRadius = 10f * scale;
        float lampOffset = 21f;

        // Pale halo behind the active lamp so the state reads at a glance
        // even in the dense layouts.
        Vector2 activeCentre = state switch
        {
            0 => headCentre + driverLeft * lampOffset,
            1 => headCentre,
            _ => headCentre - driverLeft * lampOffset
        };
        batch.AddCircle(activeCentre, lampRadius + 4.5f * scale, 20, Palette.Line);

        // Driver's view: red left, yellow centre, green right.
        batch.AddCircle(headCentre + driverLeft * lampOffset, lampRadius, 20, red);
        batch.AddCircle(headCentre, lampRadius, 20, yellow);
        batch.AddCircle(headCentre - driverLeft * lampOffset, lampRadius, 20, green);
    }

    private static void AddBackplate(
        ShapeBatch batch,
        Vector2 centre,
        bool horizontalTravel,
        float halfSpan,
        float halfThickness,
        float scale,
        Color4 colour)
    {
        // Long axis across the road, perpendicular to travel: vertical for
        // east/west approaches, horizontal for north/south approaches.
        if (horizontalTravel)
        {
            batch.AddRoundedRect(
                centre.X - halfThickness, centre.Y - halfSpan,
                centre.X + halfThickness, centre.Y + halfSpan,
                10f * scale, colour);
        }
        else
        {
            batch.AddRoundedRect(
                centre.X - halfSpan, centre.Y - halfThickness,
                centre.X + halfSpan, centre.Y + halfThickness,
                10f * scale, colour);
        }
    }
}

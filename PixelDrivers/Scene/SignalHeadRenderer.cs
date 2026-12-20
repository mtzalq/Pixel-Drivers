using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>
/// Draws one wide far-side overhead traffic-signal gantry for every
/// approach.
///
/// Wenza rejected both the small side-mounted heads and the later small
/// far-side capsule plus coloured stop-line strip: in the top-down view
/// the strip read as a separate bar and the head itself was too small.
/// This version removes the strip entirely. Each dark backplate spans
/// almost the full width of the road it controls, on the far side of the
/// intersection and directly in front of approaching cars, supported by
/// a gantry beam with a post on each sidewalk. Three large lamps sit
/// across that width; from the driver's point of view the order is red
/// (left), yellow (centre), green (right), matching a horizontal signal
/// face. MUTCD 4D.05 likewise favours far-side overhead faces centred
/// over the controlled lanes over roadside post-mounted faces.
///
/// The gantry is drawn after the cars with a small offset shadow, so it
/// reads as overhead infrastructure rather than a wall painted on the
/// asphalt, while a car passing underneath is hidden only briefly.
/// </summary>
public static class SignalHeadRenderer
{
    private enum Approach
    {
        Eastbound,
        Westbound,
        Southbound,
        Northbound
    }

    public static void Build(ShapeBatch batch, IReadOnlyList<Intersection> intersections)
    {
        batch.Clear();

        // Keep the full road-width span in every layout; only the depth
        // and lamp size shrink slightly when intersections are dense.
        float scale = intersections.Count switch
        {
            <= 1 => 1.00f,
            <= 4 => 0.94f,
            _ => 0.88f
        };

        foreach (Intersection intersection in intersections)
        {
            float xa = intersection.VerticalRoad.X0;
            float xb = intersection.VerticalRoad.X1;
            float ya = intersection.HorizontalRoad.Y0;
            float yb = intersection.HorizontalRoad.Y1;
            float cx = intersection.CenterX;
            float cy = intersection.CenterY;
            SignalClock signals = intersection.Signals;

            int eastWest = State(signals.EastWestGreen, signals.EastWestYellow);
            int northSouth = State(signals.NorthSouthGreen, signals.NorthSouthYellow);

            // Each gantry sits beyond the far crossing (which ends 68 px
            // from the intersection edge) and is centred on the road it
            // controls, spanning nearly its whole 140 px width.
            AddApproach(
                batch, Approach.Eastbound, eastWest, scale,
                headCentre: new Vector2(xb + 90f, cy));
            AddApproach(
                batch, Approach.Westbound, eastWest, scale,
                headCentre: new Vector2(xa - 90f, cy));
            AddApproach(
                batch, Approach.Southbound, northSouth, scale,
                headCentre: new Vector2(cx, yb + 90f));
            AddApproach(
                batch, Approach.Northbound, northSouth, scale,
                headCentre: new Vector2(cx, ya - 90f));
        }
    }

    private static int State(bool green, bool yellow) => green ? 2 : (yellow ? 1 : 0);

    private static void AddApproach(
        ShapeBatch batch,
        Approach approach,
        int state,
        float scale,
        Vector2 headCentre)
    {
        Vector2 direction = approach switch
        {
            Approach.Eastbound => Vector2.UnitX,
            Approach.Westbound => -Vector2.UnitX,
            Approach.Southbound => Vector2.UnitY,
            Approach.Northbound => -Vector2.UnitY,
            _ => Vector2.UnitX
        };

        // Screen Y grows downward. This is the driver's left-hand side:
        // eastbound -> north, westbound -> south, southbound -> east,
        // northbound -> west. The gantry's long axis runs from the
        // driver's right to left, across the whole road.
        Vector2 driverLeft = new(direction.Y, -direction.X);
        bool horizontalTravel = approach is Approach.Eastbound or Approach.Westbound;

        float span = City.RoadWidth - 8f;          // nearly the full road width
        float thickness = 34f * scale;             // depth along travel
        float halfSpan = span * 0.5f;
        float halfThickness = thickness * 0.5f;

        Vector2 leftEnd = headCentre + driverLeft * halfSpan;
        Vector2 rightEnd = headCentre - driverLeft * halfSpan;

        // Gantry beam behind the backplate, reaching past both road edges
        // to a post base on each sidewalk.
        Vector2 beamOffset = direction * (halfThickness + 5f * scale);
        Vector2 leftPost = leftEnd + driverLeft * 16f + beamOffset;
        Vector2 rightPost = rightEnd - driverLeft * 16f + beamOffset;
        batch.AddLine(leftPost, rightPost, 8f * scale, Palette.Housing);
        batch.AddCircle(leftPost, 9f * scale, 16, Palette.Housing);
        batch.AddCircle(rightPost, 9f * scale, 16, Palette.Housing);
        batch.AddCircle(leftPost, 4f * scale, 12, Palette.Curb);
        batch.AddCircle(rightPost, 4f * scale, 12, Palette.Curb);

        // Offset shadow, then the wide dark backplate itself.
        Vector2 shadowCentre = headCentre + new Vector2(5f, 7f);
        AddBackplate(batch, shadowCentre, horizontalTravel, halfSpan, halfThickness, scale, Palette.Curb);
        AddBackplate(batch, headCentre, horizontalTravel, halfSpan, halfThickness, scale, Palette.Housing);

        Color4 red = state == 0 ? Palette.Red : Palette.LightOff;
        Color4 yellow = state == 1 ? Palette.Yellow : Palette.LightOff;
        Color4 green = state == 2 ? Palette.Green : Palette.LightOff;
        float lampRadius = 12.5f * scale;
        float lampOffset = 42f;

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

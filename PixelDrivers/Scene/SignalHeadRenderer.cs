using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>
/// Draws one wide near-side overhead traffic-signal gantry for every
/// approach, immediately before that approach's stop line.
///
/// Real-world primary faces are normally far-side overhead (MUTCD
/// 4D.05), where a driver sees only the face aimed at them. A top-down
/// viewer instead sees every face and back at once: with adjacent
/// intersections, far-side gantries sit in the block between two
/// intersections, close to the next approach's stop line, and Wenza
/// could not tell which intersection each belonged to. Four variants
/// were rendered and compared in a 2x2 layout (far-side, near-side,
/// far-side with directional cues, and dual near+far). Near-side won
/// for this view: each gantry hugs its own stop line/crosswalk, the
/// middle of each block stays empty, and no second repeater adds
/// clutter. Direction is still explicit: a pale visor lip marks the
/// approach-facing edge and white chevron tabs on the downstream edge
/// point in the direction of travel, toward the controlled
/// intersection (compare MUTCD 4D.06 on visors directing indications
/// specifically to approaching traffic).
///
/// Wenza's earlier preferences are preserved: the dark backplate spans
/// almost the full road width, three large lamps sit across it (red
/// left, yellow centre, green right from the driver's view), and there
/// is no coloured stop-line strip. The gantry is drawn after the cars
/// with a small offset shadow, so it reads as overhead infrastructure
/// rather than a wall painted on the asphalt.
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

            // Stop lines sit 74-82 px before each intersection edge and
            // crosswalks span 22-68 px before it. Each gantry centre is
            // 94 px before the edge: just upstream of its own stop line,
            // so in a block between two intersections the two opposing
            // gantries stay beside their own crosswalks instead of
            // meeting in the middle of the block.
            AddApproach(
                batch, Approach.Eastbound, eastWest, scale,
                headCentre: new Vector2(xa - 94f, cy));
            AddApproach(
                batch, Approach.Westbound, eastWest, scale,
                headCentre: new Vector2(xb + 94f, cy));
            AddApproach(
                batch, Approach.Southbound, northSouth, scale,
                headCentre: new Vector2(cx, ya - 94f));
            AddApproach(
                batch, Approach.Northbound, northSouth, scale,
                headCentre: new Vector2(cx, yb + 94f));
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
        foreach (float across in new[] { -52f, 52f })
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

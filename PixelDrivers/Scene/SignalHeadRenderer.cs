using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>
/// Draws one far-side overhead traffic-signal face for every approach.
///
/// Research-backed convention: MUTCD 4D.05 notes that primary signal
/// faces located overhead on the far side of an intersection, centred
/// over the through lane they control, operate more safely than
/// roadside post-mounted faces. This renderer adapts that layout to the
/// top-down view: a mast arm reaches from the far-side sidewalk corner
/// over the approach lane, and the signal capsule is centred over that
/// lane, directly in front of approaching cars. Its face plane is
/// perpendicular to travel, so the lamps are arranged across the lane.
/// From the driver's point of view the order is red (left), yellow
/// (centre), green (right), matching a horizontal signal face.
///
/// A short bar in the active colour overlays each approach's stop line.
/// That top-down cue ties the far-side head back to the exact lane that
/// must stop, without drawing a wall across the road.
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

        // Slightly smaller heads in dense layouts, while keeping the lamps
        // readable in the fixed 1600x1000 world.
        float scale = intersections.Count switch
        {
            <= 1 => 1.00f,
            <= 4 => 0.92f,
            _ => 0.84f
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

            // Lane centres are 35 px from the road centre in right-hand
            // traffic. Each head is beyond the far crossing (which ends
            // 68 px from the intersection edge), centred over its lane.
            // The mast-arm pole stands on the far-side right-hand corner
            // from the approaching driver's point of view.
            AddApproach(
                batch, Approach.Eastbound, eastWest, scale,
                headCentre: new Vector2(xb + 88f, cy + 35f),
                poleBase: new Vector2(xb + 88f, yb + 20f),
                stopBarMin: new Vector2(xa - 85f, cy + 7f),
                stopBarMax: new Vector2(xa - 71f, yb - 7f));
            AddApproach(
                batch, Approach.Westbound, eastWest, scale,
                headCentre: new Vector2(xa - 88f, cy - 35f),
                poleBase: new Vector2(xa - 88f, ya - 20f),
                stopBarMin: new Vector2(xb + 71f, ya + 7f),
                stopBarMax: new Vector2(xb + 85f, cy - 7f));
            AddApproach(
                batch, Approach.Southbound, northSouth, scale,
                headCentre: new Vector2(cx - 35f, yb + 88f),
                poleBase: new Vector2(xa - 20f, yb + 88f),
                stopBarMin: new Vector2(xa + 7f, ya - 85f),
                stopBarMax: new Vector2(cx - 7f, ya - 71f));
            AddApproach(
                batch, Approach.Northbound, northSouth, scale,
                headCentre: new Vector2(cx + 35f, ya - 88f),
                poleBase: new Vector2(xb + 20f, ya - 88f),
                stopBarMin: new Vector2(cx + 7f, yb + 71f),
                stopBarMax: new Vector2(xb - 7f, yb + 85f));
        }
    }

    private static int State(bool green, bool yellow) => green ? 2 : (yellow ? 1 : 0);

    private static Color4 ActiveColour(int state) => state switch
    {
        0 => Palette.Red,
        1 => Palette.Yellow,
        _ => Palette.Green
    };

    private static void AddApproach(
        ShapeBatch batch,
        Approach approach,
        int state,
        float scale,
        Vector2 headCentre,
        Vector2 poleBase,
        Vector2 stopBarMin,
        Vector2 stopBarMax)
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
        // northbound -> west.
        Vector2 driverLeft = new(direction.Y, -direction.X);
        bool horizontalTravel = approach is Approach.Eastbound or Approach.Westbound;

        // Coloured stop-line bar for this approach only.
        batch.AddRect(stopBarMin, stopBarMax, ActiveColour(state));

        // Mast arm from the far-side corner pole to above the lane, with
        // a visible pole base on the sidewalk.
        batch.AddLine(poleBase, headCentre, 7f * scale, Palette.Housing);
        batch.AddCircle(poleBase, 8f * scale, 16, Palette.Housing);
        batch.AddCircle(poleBase, 3.5f * scale, 12, Palette.Curb);

        // Dark backplate/capsule. Its long axis is across the lane,
        // perpendicular to travel: vertical for east/west approaches and
        // horizontal for north/south approaches.
        float length = 62f * scale;
        float thickness = 27f * scale;
        float halfLength = length * 0.5f;
        float halfThickness = thickness * 0.5f;

        if (horizontalTravel)
        {
            batch.AddRoundedRect(
                headCentre.X - halfThickness, headCentre.Y - halfLength,
                headCentre.X + halfThickness, headCentre.Y + halfLength,
                9f * scale, Palette.Housing);
        }
        else
        {
            batch.AddRoundedRect(
                headCentre.X - halfLength, headCentre.Y - halfThickness,
                headCentre.X + halfLength, headCentre.Y + halfThickness,
                9f * scale, Palette.Housing);
        }

        Color4 red = state == 0 ? Palette.Red : Palette.LightOff;
        Color4 yellow = state == 1 ? Palette.Yellow : Palette.LightOff;
        Color4 green = state == 2 ? Palette.Green : Palette.LightOff;
        float lampRadius = 8f * scale;
        float lampOffset = 20f * scale;

        // Driver's view: red left, yellow centre, green right.
        batch.AddCircle(headCentre + driverLeft * lampOffset, lampRadius, 18, red);
        batch.AddCircle(headCentre, lampRadius, 18, yellow);
        batch.AddCircle(headCentre - driverLeft * lampOffset, lampRadius, 18, green);
    }
}

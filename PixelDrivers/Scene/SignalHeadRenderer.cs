using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>
/// Draws one traffic-signal head for every approach to every intersection.
///
/// Top-down convention: the head sits on the right-hand curb just before
/// its stop line and crossing. Its long axis is parallel to the approach,
/// the green lamp is nearest the intersection, and a short connector arm
/// points from the head to the corner of its stop line. This makes the
/// lane/direction served by each head readable without floating signals
/// in the surrounding blocks.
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
            SignalClock signals = intersection.Signals;

            int eastWest = State(signals.EastWestGreen, signals.EastWestYellow);
            int northSouth = State(signals.NorthSouthGreen, signals.NorthSouthYellow);

            // Right-hand curb, before the stop line/crossing for each lane:
            // eastbound lane is the south lane, westbound the north lane,
            // southbound the west lane, and northbound the east lane.
            AddHead(batch, new Vector2(xa - 94f, yb + 20f), Approach.Eastbound, eastWest, scale,
                new Vector2(xa - 78f, yb + 2f));
            AddHead(batch, new Vector2(xb + 94f, ya - 20f), Approach.Westbound, eastWest, scale,
                new Vector2(xb + 78f, ya - 2f));
            AddHead(batch, new Vector2(xa - 20f, ya - 94f), Approach.Southbound, northSouth, scale,
                new Vector2(xa + 2f, ya - 78f));
            AddHead(batch, new Vector2(xb + 20f, yb + 94f), Approach.Northbound, northSouth, scale,
                new Vector2(xb - 2f, yb + 78f));
        }
    }

    private static int State(bool green, bool yellow) => green ? 2 : (yellow ? 1 : 0);

    private static void AddHead(
        ShapeBatch batch,
        Vector2 centre,
        Approach approach,
        int state,
        float scale,
        Vector2 stopLineCorner)
    {
        Vector2 direction = approach switch
        {
            Approach.Eastbound => Vector2.UnitX,
            Approach.Westbound => -Vector2.UnitX,
            Approach.Southbound => Vector2.UnitY,
            Approach.Northbound => -Vector2.UnitY,
            _ => Vector2.UnitX
        };
        bool horizontal = approach is Approach.Eastbound or Approach.Westbound;

        float length = 58f * scale;
        float thickness = 24f * scale;
        float halfLength = length * 0.5f;
        float halfThickness = thickness * 0.5f;

        // Connector arm from the curb-side head to its own stop line.
        batch.AddLine(centre, stopLineCorner, 5f * scale, Palette.Housing);
        batch.AddCircle(stopLineCorner, 4.5f * scale, 12, Palette.Housing);

        if (horizontal)
        {
            batch.AddRoundedRect(
                centre.X - halfLength, centre.Y - halfThickness,
                centre.X + halfLength, centre.Y + halfThickness,
                8f * scale, Palette.Housing);
        }
        else
        {
            batch.AddRoundedRect(
                centre.X - halfThickness, centre.Y - halfLength,
                centre.X + halfThickness, centre.Y + halfLength,
                8f * scale, Palette.Housing);
        }

        Color4 red = state == 0 ? Palette.Red : Palette.LightOff;
        Color4 yellow = state == 1 ? Palette.Yellow : Palette.LightOff;
        Color4 green = state == 2 ? Palette.Green : Palette.LightOff;
        float lampRadius = 7.5f * scale;
        float lampOffset = 19f * scale;

        // Green is always the lamp nearest the intersection; red is the
        // farthest lamp from it. The housing axis follows travel direction.
        batch.AddCircle(centre - direction * lampOffset, lampRadius, 16, red);
        batch.AddCircle(centre, lampRadius, 16, yellow);
        batch.AddCircle(centre + direction * lampOffset, lampRadius, 16, green);
    }
}

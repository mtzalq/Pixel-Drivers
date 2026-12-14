using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>
/// One car. Its position, heading and size become a single model matrix,
/// and the vertex shader does the transforming.
/// </summary>
public sealed class Car
{
    public float X;
    public float Y;
    public float Speed;
    public bool Horizontal;
    public int Direction; // +1 or -1 along its road
    public float Length = 58f;
    public Color4 Colour = Palette.Cars[0];

    public float Angle => Horizontal
        ? (Direction > 0 ? 0f : MathF.PI)
        : (Direction > 0 ? MathF.PI / 2f : -MathF.PI / 2f);

    public Matrix4 Model =>
        Matrix4.CreateScale(Length) *
        Matrix4.CreateRotationZ(Angle) *
        Matrix4.CreateTranslation(X, Y, 0f);

    public void Update(float deltaTime, SignalClock signals)
    {
        float stopLine = FindStopLine(signals);

        if (Horizontal)
        {
            float next = X + Direction * Speed * deltaTime;
            if (!float.IsNaN(stopLine))
            {
                next = Direction > 0 ? MathF.Min(next, stopLine) : MathF.Max(next, stopLine);
            }

            if (next > City.Width + 60f) next = -60f;
            if (next < -60f) next = City.Width + 60f;
            X = next;
        }
        else
        {
            float next = Y + Direction * Speed * deltaTime;
            if (!float.IsNaN(stopLine))
            {
                next = Direction > 0 ? MathF.Min(next, stopLine) : MathF.Max(next, stopLine);
            }

            if (next > City.Height + 60f) next = -60f;
            if (next < -60f) next = City.Height + 60f;
            Y = next;
        }
    }

    /// <summary>
    /// The position this car must stop at before the next red light, or NaN if the way is clear.
    /// </summary>
    private float FindStopLine(SignalClock signals)
    {
        bool go = Horizontal ? signals.EastWestGo : signals.NorthSouthGo;
        if (go)
        {
            return float.NaN;
        }

        const float lookAhead = 260f;
        const float gap = 101f;
        float best = float.NaN;

        if (Horizontal)
        {
            foreach (var (x0, x1) in City.VerticalRoads)
            {
                float line = Direction > 0 ? x0 - gap : x1 + gap;
                bool ahead = Direction > 0
                    ? line > X && line - X < lookAhead
                    : line < X && X - line < lookAhead;

                if (!ahead) continue;
                if (float.IsNaN(best) || (Direction > 0 ? line < best : line > best)) best = line;
            }
        }
        else
        {
            foreach (var (y0, y1) in City.HorizontalRoads)
            {
                float line = Direction > 0 ? y0 - gap : y1 + gap;
                bool ahead = Direction > 0
                    ? line > Y && line - Y < lookAhead
                    : line < Y && Y - line < lookAhead;

                if (!ahead) continue;
                if (float.IsNaN(best) || (Direction > 0 ? line < best : line > best)) best = line;
            }
        }

        return best;
    }

    /// <summary>The car shape in local space: one unit long, pointing along +X.</summary>
    public static ShapeBatch BuildMesh(Color4 colour)
    {
        var mesh = new ShapeBatch();

        // Wheels sit outside the body, so they read as wheels from above.
        mesh.AddCircle(new Vector2(0.30f, -0.30f), 0.10f, 12, Palette.Wheel);
        mesh.AddCircle(new Vector2(0.30f, 0.30f), 0.10f, 12, Palette.Wheel);
        mesh.AddCircle(new Vector2(-0.30f, -0.30f), 0.10f, 12, Palette.Wheel);
        mesh.AddCircle(new Vector2(-0.30f, 0.30f), 0.10f, 12, Palette.Wheel);

        mesh.AddRoundedRect(-0.50f, -0.275f, 0.50f, 0.275f, 0.12f, colour);

        // Windscreen and rear window
        mesh.AddRect(0.08f, -0.20f, 0.24f, 0.20f, Palette.Glass);
        mesh.AddRect(-0.34f, -0.16f, -0.20f, 0.16f, Palette.GlassBack);

        return mesh;
    }
}

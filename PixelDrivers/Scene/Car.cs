using OpenTK.Mathematics;
using PixelDrivers.Graphics;
using PixelDrivers.Simulation;

namespace PixelDrivers.Scene;

/// <summary>
/// One car following a fixed route. Its route position and tangent become
/// a single model matrix, and the vertex shader does the transforming.
/// </summary>
public sealed class Car
{
    public const float Length = 58f;
    public const float Width = 32f;

    public Car(Route route, float distance, float cruiseSpeed, Color4 colour, float? initialSpeed = null)
    {
        Route = route;
        Distance = distance;
        CruiseSpeed = cruiseSpeed;
        Speed = initialSpeed ?? cruiseSpeed * 0.75f;
        Colour = colour;
    }

    public Route Route { get; }

    /// <summary>Distance travelled along the route, measured at the car centre.</summary>
    public float Distance { get; set; }

    /// <summary>Preferred free-flow speed for this car, in pixels per second.</summary>
    public float CruiseSpeed { get; }

    /// <summary>Current speed, changed by acceleration and braking.</summary>
    public float Speed { get; set; }

    public Color4 Colour { get; }

    public Vector2 Position => Route.PointAt(Distance);
    public float Angle => Route.TangentAngleAt(Distance);

    public Matrix4 Model =>
        Matrix4.CreateScale(Length) *
        Matrix4.CreateRotationZ(Angle) *
        Matrix4.CreateTranslation(Position.X, Position.Y, 0f);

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

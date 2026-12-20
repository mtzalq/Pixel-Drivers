using OpenTK.Graphics.OpenGL4;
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

    // Row-vector composition reads in application order:
    // scale unit mesh -> rotate to heading -> translate to route point.
    public Matrix4 Model => ModelAt(Position, Angle);

    public static Matrix4 ModelAt(Vector2 position, float angle) =>
        Transforms.Scale(Length, Length) *
        Transforms.Rotate(angle) *
        Transforms.Translate(position.X, position.Y);

    /// <summary>
    /// Sun-cast shadow: same placement, recentred, sheared in world
    /// space (fixed sun), then offset. Shear is the visible Layer 08
    /// transformation; traffic logic never reads the shadow.
    /// </summary>
    public Matrix4 ShadowModel => ShadowModelAt(Position, Angle);

    public static Matrix4 ShadowModelAt(Vector2 position, float angle) =>
        ModelAt(position, angle) *
        Transforms.Translate(-position.X, -position.Y) *
        Transforms.ShearX(0.22f) *
        Transforms.Translate(position.X + 7f, position.Y + 9f);

    /// <summary>Midpoint-ellipse shadow mesh in unit local space.</summary>
    public static ShapeBatch BuildShadowMesh()
    {
        var mesh = new ShapeBatch(PrimitiveType.TriangleFan);
        mesh.DrawEllipseMidpointFan(
            Vector2.Zero, 0.54f, 0.36f, Palette.CastShadow,
            pixelsPerUnit: Length);
        return mesh;
    }

    /// <summary>The car shape in local space: one unit long, pointing along +X.</summary>
    public static ShapeBatch BuildMesh(Color4 colour)
    {
        var mesh = new ShapeBatch();

        // Wheels sit outside the body, so they read as wheels from above.
        // Wheels are midpoint circles on the design-pixel grid
        // (pixelsPerUnit = car length converts unit local space).
        mesh.DrawCircleMidpoint(new Vector2(0.30f, -0.30f), 0.10f, Palette.Wheel,
            pixelsPerUnit: Length);
        mesh.DrawCircleMidpoint(new Vector2(0.30f, 0.30f), 0.10f, Palette.Wheel,
            pixelsPerUnit: Length);
        mesh.DrawCircleMidpoint(new Vector2(-0.30f, -0.30f), 0.10f, Palette.Wheel,
            pixelsPerUnit: Length);
        mesh.DrawCircleMidpoint(new Vector2(-0.30f, 0.30f), 0.10f, Palette.Wheel,
            pixelsPerUnit: Length);

        mesh.AddRoundedRect(-0.50f, -0.275f, 0.50f, 0.275f, 0.12f, colour,
            pixelsPerUnit: Length);

        // Windscreen and rear window
        mesh.AddRect(0.08f, -0.20f, 0.24f, 0.20f, Palette.Glass);
        mesh.AddRect(-0.34f, -0.16f, -0.20f, 0.16f, Palette.GlassBack);

        return mesh;
    }
}

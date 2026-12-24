using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using PixelDrivers.Graphics;
using PixelDrivers.Simulation;

namespace PixelDrivers.Scene;

/// <summary>Silhouette families shown in traffic (Layer 10).</summary>
public enum VehicleType
{
    Sedan,
    Hatchback,
    Suv,
    Van,
    Taxi,
    Police
}

/// <summary>
/// One car following a fixed route. Layer 10 adds six readable vehicle
/// silhouettes while deliberately keeping one 72x50 collision envelope
/// for every type. Shorter painted bodies are front-bumper aligned, so
/// stop lines, queue gaps, spawn clearance and intersection occupancy
/// do not change when a hatchback replaces a sedan. This is a visual
/// variety layer, not a second traffic-geometry refactor.
///
/// Meshes are authored in pixels and divided by 72 on both axes. The
/// uniform model scale keeps midpoint wheels circular and makes every
/// dimension below mean exactly what it says, including the outline.
/// </summary>
public sealed class Car
{
    public const float Length = 72f;
    public const float Width = 50f;
    public const float BodyWidth = 44f;

    private sealed record Spec(
        float PaintedLength, float BodyHalfWidth, float FootprintHalfWidth,
        float NoseHalfWidth, float RearHalfWidth,
        float CabinRear, float CabinFront, float RoofRear, float RoofFront,
        float WheelFront, float WheelRear, float WheelRadius);

    private static Spec GetSpec(VehicleType type) => type switch
    {
        VehicleType.Hatchback => new(62, 20, 24, 15, 19.5f, -27, 15, -21, 5, 19, -19, 6),
        VehicleType.Suv => new(70, 22, 25, 17, 20, -27, 19, -23, 10, 23, -23, 7),
        VehicleType.Van => new(70, 22, 25, 17, 21, 13, 27, -33, 12, 24, -23, 6.5f),
        _ => new(70, 20, 24, 15, 18, -21, 17, -14, 7, 22, -22, 6)
    };

    public static float PaintedLength(VehicleType type) => GetSpec(type).PaintedLength;
    public static float PaintedWidth(VehicleType type) => GetSpec(type).FootprintHalfWidth * 2f;

    public Car(Route route, float distance, float cruiseSpeed, Color4 colour,
        float? initialSpeed = null, VehicleType type = VehicleType.Sedan)
    {
        Route = route;
        Distance = distance;
        CruiseSpeed = cruiseSpeed;
        Speed = initialSpeed ?? cruiseSpeed * 0.75f;
        Colour = colour;
        Type = type;
    }

    public Route Route { get; }
    public float Distance { get; set; }
    public float CruiseSpeed { get; }
    public float Speed { get; set; }
    /// <summary>Layer 13: stopped wait accumulated so far (sim s).</summary>
    public float WaitSeconds { get; set; }
    public Color4 Colour { get; }
    public VehicleType Type { get; }
    public Vector2 Position => Route.PointAt(Distance);
    public float Angle => Route.TangentAngleAt(Distance);
    public Matrix4 Model => ModelAt(Position, Angle);

    public static Matrix4 ModelAt(Vector2 position, float angle) =>
        Transforms.Scale(Length, Length) *
        Transforms.Rotate(angle) *
        Transforms.Translate(position.X, position.Y);

    public Matrix4 ShadowModel => ShadowModelAt(Position, Angle, Type);

    public static Matrix4 ShadowModelAt(Vector2 position, float angle,
        VehicleType type = VehicleType.Sedan)
    {
        bool tall = type is VehicleType.Suv or VehicleType.Van;
        float offsetX = tall ? 8f : 6f;
        float offsetY = tall ? 10f : 8f;
        return ModelAt(position, angle) *
               Transforms.Translate(-position.X, -position.Y) *
               Transforms.ShearX(0.18f) *
               Transforms.Translate(position.X + offsetX, position.Y + offsetY);
    }

    public static ShapeBatch BuildShadowMesh(VehicleType type = VehicleType.Sedan)
    {
        Spec s = GetSpec(type);
        var mesh = new ShapeBatch(PrimitiveType.TriangleFan);
        float ry = MathF.Min(s.BodyHalfWidth + 3f, 24f);
        mesh.DrawEllipseMidpointFan(
            new Vector2(FrontOffset(s) / Length, 0),
            (s.PaintedLength * 0.5f + 2f) / Length, ry / Length,
            Palette.CastShadow, pixelsPerUnit: Length);
        return mesh;
    }

    private static float FrontOffset(Spec s) => (Length - s.PaintedLength) * 0.5f;
    private static Vector2 P(float x, float y) => new(x / Length, y / Length);

    private static void Rect(ShapeBatch m, float x0, float y0, float x1, float y1, Color4 c) =>
        m.AddRect(x0 / Length, y0 / Length, x1 / Length, y1 / Length, c);

    private static void Rounded(ShapeBatch m, float x0, float y0, float x1, float y1,
        float radius, Color4 c) =>
        m.AddRoundedRect(x0 / Length, y0 / Length, x1 / Length, y1 / Length,
            radius / Length, c, pixelsPerUnit: Length);

    private static void Circle(ShapeBatch m, float x, float y, float radius, Color4 c) =>
        m.DrawCircleMidpoint(P(x, y), radius / Length, c, pixelsPerUnit: Length);

    private static void Line(ShapeBatch m, float x0, float y0, float x1, float y1,
        float thickness, Color4 c) =>
        m.DrawLineBresenham(P(x0, y0), P(x1, y1), thickness, c, pixelsPerUnit: Length);

    private static void Quad(ShapeBatch m, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color4 colour)
    {
        m.AddTriangle(P(a.X, a.Y), P(b.X, b.Y), P(c.X, c.Y), colour);
        m.AddTriangle(P(a.X, a.Y), P(c.X, c.Y), P(d.X, d.Y), colour);
    }

    public static ShapeBatch BuildMesh(Color4 colour, VehicleType type = VehicleType.Sedan)
    {
        Spec s = GetSpec(type);
        float o = FrontOffset(s);
        float front = 35f;
        float rear = front - s.PaintedLength;
        float half = s.BodyHalfWidth;
        var mesh = new ShapeBatch();
        Color4 dark = Shade(colour, 0.72f);
        Color4 darker = Shade(colour, 0.52f);
        Color4 light = Shade(colour, 1.14f);
        if (colour.R > 0.9f && colour.G > 0.9f && colour.B > 0.9f)
            light = Shade(colour, 0.94f);

        foreach (float wx in new[] { o + s.WheelFront, o + s.WheelRear })
        foreach (float side in new[] { -1f, 1f })
        {
            float wy = side * (half - 2f);
            Rounded(mesh, wx - s.WheelRadius - 2, wy - 5, wx + s.WheelRadius + 2,
                wy + 5, 4, Palette.CarOutline);
            Circle(mesh, wx, wy, s.WheelRadius, Palette.Wheel);
            Circle(mesh, wx, wy, s.WheelRadius * 0.42f, Palette.WheelHub);
            Circle(mesh, wx, wy, 1.6f, Palette.CarOutline);
        }

        AddBodyPolygon(mesh, s, o, grow: 1.2f, Palette.CarOutline);
        AddBodyPolygon(mesh, s, o, grow: 0f, colour);

        Rect(mesh, rear + 3, -half, o + 25, -half + 4, dark);
        Rect(mesh, rear + 3, half - 4, o + 25, half, dark);
        Quad(mesh, new(o + 17, -half + 5), new(front - 2, -s.NoseHalfWidth + 2),
            new(front - 2, s.NoseHalfWidth - 2), new(o + 17, half - 5), light);
        if (type != VehicleType.Van)
            Quad(mesh, new(rear + 2, -s.RearHalfWidth + 3),
                new(o + s.CabinRear + 2, -half + 4),
                new(o + s.CabinRear + 2, half - 4),
                new(rear + 2, s.RearHalfWidth - 3), dark);

        if (type == VehicleType.Van)
        {
            Rounded(mesh, o + s.RoofRear, -half + 3, o + s.RoofFront, half - 3,
                5, light);
            Line(mesh, o - 18, -half + 5, o - 18, half - 5, 1.6f, darker);
            Line(mesh, o - 2, -half + 5, o - 2, half - 5, 1.6f, darker);
            foreach (float side in new[] { -1f, 1f })
                Line(mesh, o - 28, side * (half - 3), o + 10, side * (half - 3),
                    2f, darker);
            Line(mesh, rear + 2, 0, rear + 9, 0, 2f, darker);
            Rect(mesh, rear + 2, -13, rear + 7, -4, Palette.GlassBack);
            Rect(mesh, rear + 2, 4, rear + 7, 13, Palette.GlassBack);
        }

        Rounded(mesh, o + s.CabinRear, -half + 4, o + s.CabinFront, half - 4,
            6, Palette.GlassDark);
        Quad(mesh, new(o + s.CabinFront - 11, -half + 6),
            new(o + s.CabinFront - 1, -half + 8),
            new(o + s.CabinFront - 1, half - 8),
            new(o + s.CabinFront - 11, half - 6), Palette.Glass);
        if (type != VehicleType.Van)
            Quad(mesh, new(o + s.CabinRear + 1, -half + 7),
                new(o + s.CabinRear + 8, -half + 5),
                new(o + s.CabinRear + 8, half - 5),
                new(o + s.CabinRear + 1, half - 7), Palette.GlassBack);
        Rounded(mesh, o + s.RoofRear, -half + 6, o + s.RoofFront, half - 6,
            5, type == VehicleType.Police ? Palette.PoliceNavy : colour);
        Rect(mesh, o + s.RoofRear + 6, -2.5f, o + s.RoofFront - 5, 2.5f, light);
        foreach (float side in new[] { -1f, 1f })
            Rect(mesh, o + s.RoofRear + 2, side < 0 ? -half + 4 : half - 7,
                o + s.RoofFront - 2, side < 0 ? -half + 7 : half - 4,
                Palette.GlassBack);

        foreach (float side in new[] { -1f, 1f })
        {
            float y0 = side < 0 ? -s.FootprintHalfWidth : half - 1;
            float y1 = side < 0 ? -half + 1 : s.FootprintHalfWidth;
            Rounded(mesh, o + s.CabinFront - 4, y0, o + s.CabinFront + 4, y1,
                2.5f, darker);
        }

        Rect(mesh, front - 3, -s.NoseHalfWidth, front, s.NoseHalfWidth, darker);
        foreach (float side in new[] { -1f, 1f })
        {
            float y0 = side < 0 ? -half + 3 : half - 10;
            float y1 = side < 0 ? -half + 10 : half - 3;
            Rounded(mesh, front - 8, y0, front - 1, y1, 3, Palette.Headlight);
            Rect(mesh, front - 9, y0 + 1, front - 7, y1 - 1, Palette.CarOutline);
        }
        Rect(mesh, rear, -s.RearHalfWidth + 2, rear + 3, s.RearHalfWidth - 2,
            Palette.TailLight);
        Rect(mesh, rear + 3, -s.RearHalfWidth + 5, rear + 5,
            s.RearHalfWidth - 5, darker);

        if (type != VehicleType.Van)
        foreach (float side in new[] { -1f, 1f })
        {
            Line(mesh, o + 2, side * (half - 3), o + 2, side * (half - 8),
                1.8f, darker);
            Line(mesh, o - 15, side * (half - 3), o - 15, side * (half - 8),
                1.8f, darker);
        }

        AddTypeOverlay(mesh, type, s, o, colour, dark, darker, light);
        return mesh;
    }

    private static void AddTypeOverlay(ShapeBatch mesh, VehicleType type, Spec s,
        float o, Color4 colour, Color4 dark, Color4 darker, Color4 light)
    {
        float half = s.BodyHalfWidth;
        switch (type)
        {
            case VehicleType.Suv:
                foreach (float side in new[] { -1f, 1f })
                    Line(mesh, o - 20, side * 15, o + 8, side * 15, 2.4f, darker);
                Rect(mesh, o - 29, -half + 3, o - 25, half - 3, dark);
                break;
            case VehicleType.Hatchback:
                Rect(mesh, o - 29, -half + 5, o - 23, half - 5, Palette.GlassBack);
                Line(mesh, o - 22, -half + 4, o - 22, half - 4, 2f, darker);
                break;
            case VehicleType.Taxi:
                foreach (float side in new[] { -1f, 1f })
                {
                    float y0 = side < 0 ? -half + 1 : half - 5;
                    for (int i = 0; i < 11; i++)
                        Rect(mesh, o - 24 + i * 4, y0, o - 20 + i * 4, y0 + 4,
                            i % 2 == 0 ? Palette.CarOutline : Palette.TaxiCream);
                }
                Rounded(mesh, o - 7, -8, o + 7, 8, 3, Palette.CarOutline);
                Rounded(mesh, o - 5, -6, o + 5, 6, 2, Palette.TaxiCream);
                break;
            case VehicleType.Police:
                foreach (float side in new[] { -1f, 1f })
                {
                    float y0 = side < 0 ? -half + 1 : half - 8;
                    Rect(mesh, o - 18, y0, o + 10, y0 + 7, Palette.PoliceNavy);
                }
                Rounded(mesh, o - 6, -15, o + 6, 15, 3, Palette.CarOutline);
                Rect(mesh, o - 4, -13, o + 4, -1, Palette.TailLight);
                Rect(mesh, o - 4, 1, o + 4, 13, Palette.PoliceBlue);
                break;
            case VehicleType.Van:
                foreach (float side in new[] { -1f, 1f })
                {
                    float y0 = side < 0 ? -half + 1 : half - 5;
                    Rect(mesh, o - 30, y0, o + 10, y0 + 4, Palette.VanAccent);
                }
                break;
        }
    }

    private static void AddBodyPolygon(ShapeBatch mesh, Spec s, float o,
        float grow, Color4 colour)
    {
        float front = 35f - grow;
        float rear = front - s.PaintedLength + grow * 2f;
        float mid = s.BodyHalfWidth - grow;
        float nose = s.NoseHalfWidth - grow;
        float rearHalf = s.RearHalfWidth - grow;
        var points = new[]
        {
            new Vector2(rear, -rearHalf),
            new Vector2(o - s.PaintedLength * 0.28f, -mid),
            new Vector2(o + s.PaintedLength * 0.28f, -mid),
            new Vector2(front - 7, -mid + 2),
            new Vector2(front, -nose),
            new Vector2(front, nose),
            new Vector2(front - 7, mid - 2),
            new Vector2(o + s.PaintedLength * 0.28f, mid),
            new Vector2(o - s.PaintedLength * 0.28f, mid),
            new Vector2(rear, rearHalf)
        };
        Vector2 centre = new(o, 0);
        for (int i = 0; i < points.Length; i++)
            mesh.AddTriangle(P(centre.X, centre.Y),
                P(points[i].X, points[i].Y),
                P(points[(i + 1) % points.Length].X,
                  points[(i + 1) % points.Length].Y), colour);
    }

    private static Color4 Shade(Color4 colour, float factor) => new(
        Math.Clamp(colour.R * factor, 0f, 1f),
        Math.Clamp(colour.G * factor, 0f, 1f),
        Math.Clamp(colour.B * factor, 0f, 1f),
        colour.A);
}

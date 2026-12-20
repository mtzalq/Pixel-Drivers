using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using PixelDrivers.Graphics;
using PixelDrivers.Simulation;

namespace PixelDrivers.Scene;

/// <summary>
/// One car following a fixed route. Its route position and tangent become
/// a single model matrix, and the vertex shader does the transforming.
///
/// Layer 09 vehicle redesign, inspired by the readability principles of
/// top-down city/traffic games (Mini Motorways, Pocket City, GTA 1/2):
/// a larger silhouette that fills more of its lane, a tapered nose so
/// heading reads instantly, a dark glass cabin with a body-colour roof,
/// visible wheels/mirrors/lights, and restrained panel detail. All
/// geometry is primitives and lecture raster algorithms; no textures or
/// copied assets. Length/Width are the collision footprint (Width
/// includes wheels and mirrors), so simulation spacing, spawn checks,
/// and intersection occupancy automatically use the bigger car.
/// </summary>
public sealed class Car
{
    /// <summary>Collision length, bumper to bumper (was 58 in layer 08).</summary>
    public const float Length = 72f;
    /// <summary>Collision width including wheels/mirrors (was 32 nominal,
    /// about 46 across the old protruding wheels).</summary>
    public const float Width = 50f;
    /// <summary>Painted body width; the 70 px lane keeps 10 px clear
    /// on each side of the full 50 px footprint.</summary>
    public const float BodyWidth = 38f;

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
        Transforms.Scale(Length, 66f) *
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
            Vector2.Zero, 0.56f, 0.39f, Palette.CastShadow,
            pixelsPerUnit: Length);
        return mesh;
    }

    /// <summary>
    /// The car shape in local space: one unit long, pointing along +X.
    /// Local Y is scaled by 66, so the painted body spans
    /// y -0.294..0.294 (about 39 px) and wheels/mirrors
    /// reach y +/-0.368 (50 px footprint).
    /// </summary>
    public static ShapeBatch BuildMesh(Color4 colour)
    {
        var mesh = new ShapeBatch();
        Color4 dark = Shade(colour, 0.72f);
        Color4 darker = Shade(colour, 0.52f);
        Color4 light = Shade(colour, 1.14f);

        // Wheels first: dark midpoint circles tucked under the body
        // edges, with a small hub dot, so they read as tyres from above
        // without the old toy-like protruding discs.
        foreach (float wx in new[] { 0.315f, -0.315f })
        foreach (float wy in new[] { -0.295f, 0.295f })
        {
            mesh.DrawCircleMidpoint(new Vector2(wx, wy), 0.082f, Palette.Wheel,
                pixelsPerUnit: Length);
            mesh.DrawCircleMidpoint(new Vector2(wx, wy), 0.034f, Palette.WheelHub,
                pixelsPerUnit: Length);
        }

        // Dark outline silhouette, slightly larger than the body, gives
        // the crisp separation from asphalt that top-down games use.
        AddBodyPolygon(mesh, grow: 0.016f, Palette.CarOutline);
        // Main painted body: tapered nose, fuller rear haunches.
        AddBodyPolygon(mesh, grow: 0f, colour);
        // Lower side shading along both flanks.
        mesh.AddRect(-0.46f, -0.294f, 0.36f, -0.238f, dark);
        mesh.AddRect(-0.46f, 0.238f, 0.36f, 0.294f, dark);
        // Bonnet panel, lighter, narrowing toward the nose.
        AddQuad(mesh,
            new Vector2(0.24f, -0.205f), new Vector2(0.465f, -0.145f),
            new Vector2(0.465f, 0.145f), new Vector2(0.24f, 0.205f), light);
        // Boot/trunk panel behind the cabin.
        AddQuad(mesh,
            new Vector2(-0.485f, -0.205f), new Vector2(-0.335f, -0.225f),
            new Vector2(-0.335f, 0.225f), new Vector2(-0.485f, 0.205f), dark);

        // Glasshouse: one dark cabin volume, then body-colour roof.
        mesh.AddRoundedRect(-0.315f, -0.235f, 0.245f, 0.235f, 0.075f,
            Palette.GlassDark, pixelsPerUnit: Length);
        // Windscreen highlight band at the front of the glass.
        AddQuad(mesh,
            new Vector2(0.115f, -0.205f), new Vector2(0.225f, -0.175f),
            new Vector2(0.225f, 0.175f), new Vector2(0.115f, 0.205f),
            Palette.Glass);
        // Rear window band.
        AddQuad(mesh,
            new Vector2(-0.295f, -0.185f), new Vector2(-0.215f, -0.205f),
            new Vector2(-0.215f, 0.205f), new Vector2(-0.295f, 0.185f),
            Palette.GlassBack);
        // Roof panel with a soft centre highlight.
        mesh.AddRoundedRect(-0.205f, -0.195f, 0.105f, 0.195f, 0.055f,
            colour, pixelsPerUnit: Length);
        mesh.AddRect(-0.165f, -0.045f, 0.065f, 0.045f, light);
        // Side-window strips between roof edge and body flank.
        mesh.AddRect(-0.19f, -0.232f, 0.09f, -0.198f, Palette.Glass);
        mesh.AddRect(-0.19f, 0.198f, 0.09f, 0.232f, Palette.Glass);

        // Mirrors at the base of the windscreen.
        mesh.AddRoundedRect(0.145f, -0.368f, 0.225f, -0.292f, 0.028f,
            darker, pixelsPerUnit: Length);
        mesh.AddRoundedRect(0.145f, 0.292f, 0.225f, 0.368f, 0.028f,
            darker, pixelsPerUnit: Length);

        // Front bumper/grille and headlights: heading cue number one.
        mesh.AddRect(0.462f, -0.155f, 0.498f, 0.155f, darker);
        mesh.AddRoundedRect(0.435f, -0.265f, 0.495f, -0.165f, 0.030f,
            Palette.Headlight, pixelsPerUnit: Length);
        mesh.AddRoundedRect(0.435f, 0.165f, 0.495f, 0.265f, 0.030f,
            Palette.Headlight, pixelsPerUnit: Length);
        // Rear bumper and tail lights.
        mesh.AddRect(-0.498f, -0.205f, -0.468f, 0.205f, darker);
        mesh.AddRoundedRect(-0.495f, -0.275f, -0.445f, -0.175f, 0.026f,
            Palette.TailLight, pixelsPerUnit: Length);
        mesh.AddRoundedRect(-0.495f, 0.175f, -0.445f, 0.275f, 0.026f,
            Palette.TailLight, pixelsPerUnit: Length);

        // Door seams and handles as lecture Bresenham lines.
        foreach (float side in new[] { -1f, 1f })
        {
            float y = side * 0.262f;
            mesh.DrawLineBresenham(new Vector2(0.10f, y), new Vector2(0.10f, side * 0.205f),
                1.6f, darker, pixelsPerUnit: Length);
            mesh.DrawLineBresenham(new Vector2(-0.16f, y), new Vector2(-0.16f, side * 0.205f),
                1.6f, darker, pixelsPerUnit: Length);
            mesh.DrawLineBresenham(new Vector2(0.015f, y), new Vector2(0.075f, y),
                2.2f, darker, pixelsPerUnit: Length);
            mesh.DrawLineBresenham(new Vector2(-0.245f, y), new Vector2(-0.185f, y),
                2.2f, darker, pixelsPerUnit: Length);
        }

        return mesh;
    }

    /// <summary>Tapered top-down body silhouette, optionally grown for outline.</summary>
    private static void AddBodyPolygon(ShapeBatch mesh, float grow, Color4 colour)
    {
        float rear = -0.50f - grow;
        float nose = 0.50f + grow;
        float rearHalf = 0.252f + grow;
        float midHalf = 0.294f + grow;
        float noseHalf = 0.185f + grow;
        var points = new[]
        {
            new Vector2(rear, -rearHalf),
            new Vector2(-0.34f, -midHalf),
            new Vector2(0.30f, -midHalf),
            new Vector2(nose, -noseHalf),
            new Vector2(nose, noseHalf),
            new Vector2(0.30f, midHalf),
            new Vector2(-0.34f, midHalf),
            new Vector2(rear, rearHalf)
        };
        // Triangle fan around the centroid, emitted as plain Triangles.
        for (int i = 0; i < points.Length; i++)
            mesh.AddTriangle(Vector2.Zero, points[i], points[(i + 1) % points.Length], colour);
    }

    private static void AddQuad(
        ShapeBatch mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color4 colour)
    {
        mesh.AddTriangle(a, b, c, colour);
        mesh.AddTriangle(a, c, d, colour);
    }

    private static Color4 Shade(Color4 colour, float factor) => new(
        Math.Clamp(colour.R * factor, 0f, 1f),
        Math.Clamp(colour.G * factor, 0f, 1f),
        Math.Clamp(colour.B * factor, 0f, 1f),
        colour.A);
}

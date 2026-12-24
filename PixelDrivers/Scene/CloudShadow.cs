using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>
/// Layer 12 cloud shadow: the sun/cloud scene element in top-down
/// view (D-12) and the slowest motion in the scene. Three large
/// translucent ellipse blobs (alpha 0.10-0.14, blending already
/// enabled in MainWindow) are drawn with the lecture midpoint-ellipse
/// TriangleFan from Layer 08, scaled non-uniformly and given a light
/// ShearX so the cloud reads as a slanted shadow rather than three
/// perfect ellipses. It drifts at 12 px/s with the same scaled
/// deltaTime as traffic, so Pause freezes it and +/- speeds it, and
/// wraps from the right edge of the visible world rect back to the
/// left with a margin, so it never pops in or out at any window
/// aspect. Drawn above the city, cars, pedestrians and signals, and
/// below the HUD overlay.
/// </summary>
public sealed class CloudShadow
{
    public const float Speed = 12f;          // px/s, slowest in scene
    public const float Shear = 0.25f;        // light slant
    private const float WrapMargin = 60f;    // beyond the blob extent

    /// <summary>One shadow blob: offset from the cloud centre, radii, alpha.</summary>
    public sealed record Blob(Vector2 Offset, float RadiusX, float RadiusY, float Alpha);

    private static readonly Blob[] BlobShapes =
    {
        new(new Vector2(0f, 0f), 340f, 150f, 0.12f),
        new(new Vector2(-260f, 55f), 240f, 110f, 0.10f),
        new(new Vector2(270f, -45f), 260f, 120f, 0.14f)
    };

    private static readonly Vector2 InitialCentre = new(500f, 330f);

    public CloudShadow() => Centre = InitialCentre;

    public Vector2 Centre { get; private set; }
    public IReadOnlyList<Blob> Blobs => BlobShapes;

    /// <summary>Half-width of the whole cloud, for wrap margins.</summary>
    public float ExtentX => BlobShapes.Max(
        blob => Math.Abs(blob.Offset.X) + blob.RadiusX);

    public void Update(float deltaTime, VisibleWorldRect visible)
    {
        if (deltaTime <= 0f)
            return;
        float x = Centre.X + Speed * deltaTime;
        // Fully past the right edge (plus margin): re-enter from the
        // left edge, equally far outside, so no pop is ever visible.
        if (x - ExtentX > visible.X1 + WrapMargin)
            x = visible.X0 - ExtentX - WrapMargin;
        Centre = new Vector2(x, Centre.Y);
    }

    public void Reset() => Centre = InitialCentre;

    /// <summary>
    /// Model matrix for one blob: non-uniform scale of the unit
    /// ellipse, light shear, then translate to the blob centre.
    /// Row-vector order, applied in the vertex shader like every
    /// other transform in the scene.
    /// </summary>
    public Matrix4 ModelFor(Blob blob) =>
        Transforms.Scale(blob.RadiusX, blob.RadiusY) *
        Transforms.ShearX(Shear) *
        Transforms.Translate(
            Centre.X + blob.Offset.X, Centre.Y + blob.Offset.Y);

    /// <summary>
    /// One midpoint-ellipse TriangleFan mesh per blob, built once and
    /// reused every frame with <see cref="ModelFor"/>. The unit
    /// ellipse is sampled at 64 px per unit so the scaled rim stays
    /// smooth at cloud size.
    /// </summary>
    public List<ShapeBatch> BuildBlobMeshes(float alphaScale = 1f)
    {
        var meshes = new List<ShapeBatch>();
        foreach (Blob blob in BlobShapes)
        {
            var mesh = new ShapeBatch(PrimitiveType.TriangleFan);
            mesh.DrawEllipseMidpointFan(
                Vector2.Zero, 1f, 1f,
                Palette.CloudShadow(blob.Alpha * alphaScale),
                pixelsPerUnit: 64f);
            meshes.Add(mesh);
        }
        return meshes;
    }
}

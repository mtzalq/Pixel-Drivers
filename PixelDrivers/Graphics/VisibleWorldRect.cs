namespace PixelDrivers.Graphics;

/// <summary>
/// Responsive fill-window view (Layer 07, replaces letterboxing).
///
/// The 1600x1000 core safe area is always fully visible and never
/// distorted. Instead of dark bars, the visible world rectangle grows
/// along whichever axis the window aspect ratio leaves spare: a wider
/// window reveals more city left/right, a taller window more city
/// above/below. The GL viewport always covers the whole framebuffer
/// and the orthographic projection is exactly this rectangle, so one
/// world pixel is square at every window size and there is no empty
/// frame. City geometry (ground, blocks, sidewalks, roads, markings,
/// buildings) is generated far beyond the core so the extension reads
/// as the same city continuing, with no new intersections or signals.
/// </summary>
public readonly record struct VisibleWorldRect(float X0, float Y0, float X1, float Y1)
{
    public float Width => X1 - X0;
    public float Height => Y1 - Y0;
    public float CentreX => (X0 + X1) * 0.5f;
    public float CentreY => (Y0 + Y1) * 0.5f;

    public bool Contains(float x, float y) =>
        x >= X0 && x <= X1 && y >= Y0 && y <= Y1;

    /// <summary>The core safe area itself (exact 1600x1000 aspect).</summary>
    public static VisibleWorldRect Core(float coreWidth, float coreHeight) =>
        new(0f, 0f, coreWidth, coreHeight);

    public static VisibleWorldRect Calculate(
        int framebufferWidth, int framebufferHeight,
        float coreWidth, float coreHeight)
    {
        if (framebufferWidth <= 0 || framebufferHeight <= 0 ||
            coreWidth <= 0f || coreHeight <= 0f)
        {
            return Core(coreWidth, coreHeight);
        }

        float aspect = framebufferWidth / (float)framebufferHeight;
        float coreAspect = coreWidth / coreHeight;

        float visibleWidth = coreWidth;
        float visibleHeight = coreHeight;
        if (aspect > coreAspect)
            visibleWidth = coreHeight * aspect;   // wider: reveal sides
        else
            visibleHeight = coreWidth / aspect;   // taller: reveal top/bottom

        float centreX = coreWidth * 0.5f;
        float centreY = coreHeight * 0.5f;
        return new VisibleWorldRect(
            centreX - visibleWidth * 0.5f,
            centreY - visibleHeight * 0.5f,
            centreX + visibleWidth * 0.5f,
            centreY + visibleHeight * 0.5f);
    }
}

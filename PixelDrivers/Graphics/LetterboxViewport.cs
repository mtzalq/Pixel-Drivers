namespace PixelDrivers.Graphics;

/// <summary>
/// Largest centred viewport with the world's aspect ratio that fits a
/// framebuffer. Resizing the window therefore adds letterbox bars
/// (window taller than the world) or pillarbox bars (window wider)
/// instead of stretching roads, cars, and signals. Sizes are
/// framebuffer pixels, so high-DPI displays where the framebuffer is
/// larger than the client area are handled correctly.
/// </summary>
public readonly record struct LetterboxViewport(int X, int Y, int Width, int Height)
{
    public static LetterboxViewport Calculate(
        int framebufferWidth, int framebufferHeight,
        float worldWidth, float worldHeight)
    {
        if (framebufferWidth <= 0 || framebufferHeight <= 0 ||
            worldWidth <= 0f || worldHeight <= 0f)
        {
            return new LetterboxViewport(0, 0, 0, 0);
        }

        float scale = MathF.Min(
            framebufferWidth / worldWidth,
            framebufferHeight / worldHeight);
        int width = Math.Max(1, (int)MathF.Floor(worldWidth * scale));
        int height = Math.Max(1, (int)MathF.Floor(worldHeight * scale));

        return new LetterboxViewport(
            (framebufferWidth - width) / 2,
            (framebufferHeight - height) / 2,
            width,
            height);
    }
}

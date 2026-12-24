namespace PixelDrivers.Scene;

/// <summary>
/// One selectable city layout: the road lists that generate it.
/// Intersections are always vertical roads x horizontal roads.
/// </summary>
public sealed record CityLayout(
    string Name,
    (float X0, float X1)[] VerticalRoads,
    (float Y0, float Y1)[] HorizontalRoads,
    bool Recommended = false)
{
    public int Intersections => VerticalRoads.Length * HorizontalRoads.Length;

    public City CreateCity() => new(VerticalRoads, HorizontalRoads);
}

/// <summary>
/// The single definition of every layout the game offers (Layer 14
/// layout picker). Only layouts verified by the self-test soaks are
/// listed, with the exact road coordinates those soaks run; the
/// self-test builds its layout cities from here too, so the menu can
/// never offer a layout the tests did not verify, and the two can
/// never drift apart. Denser layouts are deliberately absent: 3x3 is
/// the tested maximum (see docs/DECISIONS.md D-28).
/// </summary>
public static class CityLayouts
{
    public static readonly CityLayout[] All =
    {
        new("1X1",
            new[] { (730f, 870f) },
            new[] { (430f, 570f) }),
        new("2X2",
            new[] { (420f, 560f), (1040f, 1180f) },
            new[] { (280f, 420f), (660f, 800f) }),
        // Safe/recommended: six intersections with comfortable block
        // lengths, verified with zero violations in every soak.
        new("3X2",
            new[] { (300f, 440f), (730f, 870f), (1160f, 1300f) },
            new[] { (280f, 420f), (660f, 800f) },
            Recommended: true),
        new("4X2",
            new[] { (210f, 350f), (530f, 670f), (850f, 990f), (1170f, 1310f) },
            new[] { (280f, 420f), (660f, 800f) }),
        // Tested maximum: nine intersections, dense and slow.
        new("3X3",
            new[] { (300f, 440f), (730f, 870f), (1160f, 1300f) },
            new[] { (180f, 320f), (430f, 570f), (680f, 820f) }),
    };

    /// <summary>Index of the layout the game starts previewing (1x1).</summary>
    public const int DefaultIndex = 0;
}

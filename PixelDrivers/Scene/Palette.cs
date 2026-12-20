using OpenTK.Mathematics;

namespace PixelDrivers.Scene;

/// <summary>Every colour in the scene lives here, so the whole city can be re-tinted from one file.</summary>
public static class Palette
{
    public static readonly Color4 Ground     = Rgb(228, 224, 214);
    public static readonly Color4 Block      = Rgb(218, 213, 201);
    public static readonly Color4 Sidewalk   = Rgb(196, 188, 172);
    public static readonly Color4 Curb       = Rgb(156, 148, 132);
    public static readonly Color4 Road       = Rgb(60, 64, 72);
    public static readonly Color4 Line       = Rgb(238, 238, 231);
    public static readonly Color4 CenterLine = Rgb(232, 179, 61);
    public static readonly Color4 Red        = Rgb(214, 72, 60);
    public static readonly Color4 Yellow     = Rgb(240, 182, 68);
    public static readonly Color4 Green      = Rgb(64, 166, 106);
    public static readonly Color4 LightOff   = Rgb(84, 88, 96);
    public static readonly Color4 Housing    = Rgb(44, 47, 53);
    public static readonly Color4 Shadow     = Rgb(34, 36, 41);
    public static readonly Color4 CastShadow = new(34 / 255f, 36 / 255f, 41 / 255f, 0.20f);
    public static readonly Color4 SidewalkJoint = Rgb(178, 169, 152);
    public static readonly Color4 Wheel      = Rgb(36, 38, 43);
    public static readonly Color4 Glass      = Rgb(214, 228, 236);
    public static readonly Color4 GlassBack  = Rgb(178, 198, 210);

    public static readonly Color4[] Buildings =
    {
        Rgb(214, 195, 168), Rgb(198, 177, 150), Rgb(207, 189, 163), Rgb(186, 168, 144)
    };

    public static readonly Color4[] Cars =
    {
        Rgb(200, 74, 62), Rgb(52, 106, 170), Rgb(234, 178, 64), Rgb(92, 160, 110),
        Rgb(152, 94, 172), Rgb(228, 124, 80), Rgb(64, 142, 152)
    };

    private static Color4 Rgb(int r, int g, int b)
        => new Color4(r / 255f, g / 255f, b / 255f, 1f);
}

using OpenTK.Mathematics;

namespace PixelDrivers.Scene;

/// <summary>
/// Every colour in the scene lives here, so the whole city can be
/// re-tinted from one file.
///
/// Layer 09 palette, following top-down city-game readability: calm
/// warm ground, slightly blue-grey asphalt so saturated cars pop,
/// softened markings, and varied but muted building roofs. Contrast
/// is spent on vehicles and signals, not on background detail.
/// </summary>
public static class Palette
{
    public static readonly Color4 Ground     = Rgb(231, 225, 211);
    public static readonly Color4 Block      = Rgb(221, 214, 198);
    public static readonly Color4 Grass      = Rgb(178, 196, 158);
    public static readonly Color4 GrassDark  = Rgb(154, 178, 138);
    public static readonly Color4 Tree       = Rgb(96, 142, 96);
    public static readonly Color4 TreeLight  = Rgb(124, 168, 112);
    public static readonly Color4 TreeTrunk  = Rgb(112, 88, 66);
    public static readonly Color4 Sidewalk   = Rgb(204, 196, 180);
    public static readonly Color4 Curb       = Rgb(158, 149, 132);
    public static readonly Color4 Road       = Rgb(52, 58, 68);
    public static readonly Color4 RoadPatch  = new(38 / 255f, 43 / 255f, 52 / 255f, 0.16f);
    public static readonly Color4 TyreTrack  = new(30 / 255f, 34 / 255f, 42 / 255f, 0.13f);
    public static readonly Color4 Line       = Rgb(232, 232, 222);
    public static readonly Color4 CenterLine = Rgb(236, 184, 64);
    public static readonly Color4 Red        = Rgb(214, 72, 60);
    public static readonly Color4 Yellow     = Rgb(240, 182, 68);
    public static readonly Color4 Green      = Rgb(64, 166, 106);
    public static readonly Color4 LightOff   = Rgb(84, 88, 96);
    public static readonly Color4 Housing    = Rgb(40, 44, 52);
    public static readonly Color4 Shadow     = Rgb(34, 36, 41);
    public static readonly Color4 CastShadow = new(34 / 255f, 36 / 255f, 41 / 255f, 0.20f);
    public static readonly Color4 SidewalkJoint = Rgb(184, 175, 158);
    public static readonly Color4 Wheel      = Rgb(30, 32, 38);
    public static readonly Color4 WheelHub   = Rgb(150, 156, 164);
    public static readonly Color4 CarOutline = Rgb(28, 30, 36);
    public static readonly Color4 Glass      = Rgb(176, 208, 224);
    public static readonly Color4 GlassBack  = Rgb(132, 168, 188);
    public static readonly Color4 GlassDark  = Rgb(44, 62, 78);
    public static readonly Color4 Headlight  = Rgb(255, 238, 178);
    public static readonly Color4 TailLight  = Rgb(196, 44, 44);
    public static readonly Color4 RoofEdge   = Rgb(146, 136, 120);
    public static readonly Color4 RoofDetail = Rgb(168, 158, 142);
    public static readonly Color4 Window     = Rgb(150, 178, 192);
    public static readonly Color4 Door       = Rgb(84, 72, 60);
    public static readonly Color4 Canopy     = Rgb(120, 104, 88);

    /// <summary>Muted roof colours: terracotta, sage, slate, cream, rose, sand.</summary>
    public static readonly Color4[] Buildings =
    {
        Rgb(192, 133, 82), Rgb(147, 164, 135), Rgb(122, 134, 148),
        Rgb(214, 190, 150), Rgb(176, 113, 92), Rgb(207, 200, 184),
        Rgb(164, 176, 152), Rgb(190, 160, 140)
    };

    /// <summary>Inner roof slab tints paired loosely with Buildings.</summary>
    public static readonly Color4[] BuildingRoofs =
    {
        Rgb(206, 150, 102), Rgb(164, 182, 152), Rgb(142, 154, 168),
        Rgb(226, 206, 170), Rgb(192, 132, 112), Rgb(220, 212, 196),
        Rgb(182, 194, 170), Rgb(206, 180, 160)
    };

    /// <summary>
    /// Vehicle paint: saturated enough to read at a glance on asphalt,
    /// including light neutrals that still separate via the dark outline.
    /// </summary>
    public static readonly Color4[] Cars =
    {
        Rgb(204, 64, 54), Rgb(44, 102, 178), Rgb(150, 54, 72),
        Rgb(70, 158, 96), Rgb(140, 84, 178), Rgb(238, 122, 66),
        Rgb(36, 150, 160), Rgb(238, 238, 240), Rgb(96, 108, 124),
        Rgb(196, 84, 122)
    };

    public static readonly Color4 TaxiYellow = Rgb(242, 184, 52);
    public static readonly Color4 TaxiCream = Rgb(250, 244, 214);
    public static readonly Color4 PoliceNavy = Rgb(34, 52, 96);
    public static readonly Color4 PoliceBlue = Rgb(54, 110, 220);
    public static readonly Color4 PoliceWhite = Rgb(244, 246, 248);
    public static readonly Color4 VanSilver = Rgb(214, 218, 222);
    public static readonly Color4 VanAccent = Rgb(64, 140, 150);
    public static readonly Color4 ParkedAsphalt = Rgb(74, 80, 90);
    public static readonly Color4 ParkingLine = Rgb(226, 224, 210);
    public static readonly Color4 Plaza = Rgb(216, 205, 184);
    public static readonly Color4 Path = Rgb(196, 182, 154);
    public static readonly Color4 Bench = Rgb(128, 92, 62);
    public static readonly Color4 LampPost = Rgb(62, 68, 76);
    public static readonly Color4 LampGlow = Rgb(255, 226, 150);
    public static readonly Color4 AwningA = Rgb(176, 84, 72);
    public static readonly Color4 AwningB = Rgb(72, 128, 128);
    public static readonly Color4 SignA = Rgb(220, 164, 72);
    public static readonly Color4 SignB = Rgb(92, 148, 176);
    public static readonly Color4 Manhole = Rgb(42, 47, 56);
    // Layer 12 pedestrians: saturated clothing so a 20 px figure reads
    // on asphalt and on the pale crosswalk bars, with varied skin/hair.
    public static readonly Color4[] PedestrianClothing =
    {
        Rgb(214, 72, 60), Rgb(44, 102, 178), Rgb(240, 182, 68),
        Rgb(70, 158, 96), Rgb(150, 84, 178), Rgb(238, 122, 66),
        Rgb(36, 150, 160), Rgb(196, 84, 122)
    };
    public static readonly Color4[] PedestrianSkin =
    {
        Rgb(242, 201, 160), Rgb(222, 172, 128),
        Rgb(188, 132, 92), Rgb(140, 96, 64)
    };
    public static readonly Color4[] PedestrianHair =
    {
        Rgb(52, 40, 32), Rgb(96, 68, 44), Rgb(30, 28, 30),
        Rgb(150, 116, 72), Rgb(110, 110, 116)
    };
    public static readonly Color4 PedestrianTrousers = Rgb(52, 58, 74);

    /// <summary>Layer 12 cloud shadow tint at a blob's alpha (0.10-0.14).</summary>
    public static Color4 CloudShadow(float alpha) =>
        new(28 / 255f, 36 / 255f, 54 / 255f, alpha);

    // Layer 11 controls overlay: dark panel, pale text, warm accent.
    public static readonly Color4 HudPanel = new(30 / 255f, 34 / 255f, 42 / 255f, 0.90f);
    public static readonly Color4 HudText = Rgb(240, 238, 228);
    public static readonly Color4 HudAccent = Rgb(250, 196, 82);
    public static readonly Color4 HudMuted = Rgb(178, 184, 194);

    // Layer 13 day/night: night palette anchors. The fragment shader
    // lerps every scene colour toward a dark blue-grey version of
    // itself by the transition mix; these anchors name the result for
    // the clear colour and the self-test, and the glow colours are
    // drawn above the tint at night (lit windows, lamp halos,
    // headlight beams, taillight glow).
    public static readonly Color4 NightGround = Rgb(38, 46, 66);
    public static readonly Color4 NightRoad = Rgb(24, 30, 44);
    public static readonly Color4 NightBuilding = Rgb(52, 58, 78);
    public static Color4 LitWindow(float alpha) =>
        new(1f, 0.82f, 0.45f, alpha);
    public static Color4 LampHalo(float alpha) =>
        new(1f, 0.85f, 0.52f, alpha);
    public static Color4 HeadlightBeam(float alpha) =>
        new(1f, 0.93f, 0.70f, alpha);
    public static Color4 TailGlow(float alpha) =>
        new(1f, 0.25f, 0.20f, alpha);

    /// <summary>Linear colour interpolation for the day/night fade.</summary>
    public static Color4 Lerp(Color4 a, Color4 b, float t) => new(
        a.R + (b.R - a.R) * t,
        a.G + (b.G - a.G) * t,
        a.B + (b.B - a.B) * t,
        a.A + (b.A - a.A) * t);

    private static Color4 Rgb(int r, int g, int b)
        => new Color4(r / 255f, g / 255f, b / 255f, 1f);
}

using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>Layer 13 measured values shown by the statistics panel.</summary>
public readonly record struct HudStats(
    bool RushHour,
    bool Night,
    int PassedCars,
    float AverageWaitSeconds,
    int CarCount,
    int QueueCount,
    int Crossings,
    float SimulationTime);

/// <summary>
/// Controls overlay + Layer 13 statistics panel, drawn entirely with
/// OpenGL primitives. Text is continuous-stroke vector lettering: each
/// glyph is one or more polylines on a 3x5 design grid, drawn as thick
/// Bresenham strokes with midpoint-circle joints, so every letter reads
/// as one connected piece (Wenza rejected the old segmented 3x5 pixel
/// stamps). No textures, no font files — the same ShapeBatch pipeline
/// as the city, explainable in the viva. Panels are anchored to the
/// visible world rect and scaled from the framebuffer height, so they
/// keep a constant screen size and never stretch on resize (D-37):
/// status/help top-left, statistics top-right, toasts bottom-centre.
/// </summary>
public sealed class Hud
{
    public ShapeBatch Batch { get; } = new();

    /// <summary>Panel rectangles from the last Build, for self-tests.</summary>
    public List<(float X, float Y, float Width, float Height)> PanelRects { get; } = new();

    /// <summary>Rebuild the overlay for this frame.</summary>
    public void Build(
        VisibleWorldRect visible,
        int framebufferHeight,
        bool paused,
        string speedLabel,
        HudStats stats,
        bool showHelp,
        string? message)
    {
        Batch.Clear();
        PanelRects.Clear();

        // Design units: 1 unit = 1 world px at 1600x1000. On smaller
        // windows the overlay grows in world units so it stays legible
        // on screen; on taller/wider windows it tracks screen size.
        float screenFactor = Math.Clamp(framebufferHeight / 1000f, 0.72f, 1.15f);
        // Compact at small heights so the two panels together do not
        // cover the intersection they describe (640x400 minimum).
        if (framebufferHeight < 600)
            screenFactor *= 0.82f;
        float unit = visible.Height / Math.Max(1, framebufferHeight) * screenFactor;
        float margin = 18f * unit;
        float x = visible.X0 + margin;
        float y = visible.Y0 + margin;

        // Status chip: always visible so pause/speed/mode state is
        // never ambiguous, even with the help panel hidden.
        string status = $"{(paused ? "PAUSED" : "RUN")}  {speedLabel}" +
                        (stats.RushHour ? "  RUSH" : "") +
                        (stats.Night ? "  NIGHT" : "");
        float chipPixel = 3.4f * unit;
        float chipWidth = TextWidth(status, chipPixel) + 28f * unit;
        float chipHeight = 44f * unit;
        Panel(x, y, chipWidth, chipHeight, unit);
        DrawText(status, x + 14f * unit, y + 13f * unit, chipPixel,
            paused || stats.RushHour ? Palette.HudAccent : Palette.HudText);
        y += chipHeight + 10f * unit;

        if (showHelp)
        {
            (string Key, string Action)[] lines =
            {
                ("SPACE", "PAUSE / RESUME"),
                ("+ / -", "SIM SPEED"),
                ("C", "ADD CAR"),
                ("T", "FORCE SIGNAL"),
                ("P", "RUSH HOUR ON/OFF"),
                ("N", "DAY / NIGHT"),
                ("R", "RESET"),
                ("H", "HELP ON/OFF"),
                ("CLICK", "SIGNAL OR ROAD"),
                ("WHEEL", "SIM SPEED"),
                ("ESC", "EXIT"),
            };
            float pixel = 3.1f * unit;
            float lineHeight = 30f * unit;
            float keyWidth = 118f * unit;
            float panelWidth = keyWidth +
                lines.Max(line => TextWidth(line.Action, pixel)) + 36f * unit;
            float panelHeight = 52f * unit + lines.Length * lineHeight + 12f * unit;
            Panel(x, y, panelWidth, panelHeight, unit);
            DrawText("CONTROLS", x + 16f * unit, y + 14f * unit,
                3.8f * unit, Palette.HudAccent);
            float lineY = y + 56f * unit;
            foreach ((string key, string action) in lines)
            {
                DrawText(key, x + 16f * unit, lineY, pixel, Palette.HudAccent);
                DrawText(action, x + 16f * unit + keyWidth, lineY, pixel,
                    Palette.HudText);
                lineY += lineHeight;
            }
        }
        else
        {
            string hint = "H HELP";
            float pixel = 3f * unit;
            float width = TextWidth(hint, pixel) + 24f * unit;
            Panel(x, y, width, 38f * unit, unit);
            DrawText(hint, x + 12f * unit, y + 11f * unit, pixel, Palette.HudMuted);
        }

        BuildStatistics(visible, margin, unit, speedLabel, stats);

        if (!string.IsNullOrEmpty(message))
        {
            float pixel = 3.6f * unit;
            float width = TextWidth(message, pixel) + 36f * unit;
            float height = 48f * unit;
            float toastX = visible.CentreX - width * 0.5f;
            float toastY = visible.Y1 - margin - height;
            Panel(toastX, toastY, width, height, unit);
            DrawText(message, toastX + 18f * unit, toastY + 15f * unit,
                pixel, Palette.HudAccent);
        }
    }

    /// <summary>
    /// Layer 13 statistics, top-right: mode, passed cars, average
    /// stopped wait, cars/queue now, sim speed, pedestrian crossings
    /// and elapsed simulation time. Every value is measured by the
    /// simulation (see TrafficSimulation), never decorative.
    /// </summary>
    private void BuildStatistics(
        VisibleWorldRect visible, float margin, float unit,
        string speedLabel, HudStats stats)
    {
        int minutes = (int)(stats.SimulationTime / 60f);
        int seconds = (int)stats.SimulationTime % 60;
        (string Label, string Value, bool Accent)[] lines =
        {
            ("MODE", stats.RushHour ? "RUSH HOUR" : "NORMAL", stats.RushHour),
            ("PASSED", stats.PassedCars.ToString(), false),
            ("AVG WAIT", $"{stats.AverageWaitSeconds:0.0}S", false),
            ("CARS", $"{stats.CarCount}  QUEUE {stats.QueueCount}", false),
            ("SPEED", speedLabel, false),
            ("CROSSINGS", stats.Crossings.ToString(), false),
            ("TIME", $"{minutes}:{seconds:00}", false),
        };
        float pixel = 3.1f * unit;
        float lineHeight = 30f * unit;
        float labelWidth = 150f * unit;
        float panelWidth = labelWidth +
            lines.Max(line => TextWidth(line.Value, pixel)) + 36f * unit;
        float panelHeight = 52f * unit + lines.Length * lineHeight + 12f * unit;
        float x = visible.X1 - margin - panelWidth;
        float y = visible.Y0 + margin;
        Panel(x, y, panelWidth, panelHeight, unit);
        DrawText("STATISTICS", x + 16f * unit, y + 14f * unit,
            3.8f * unit, Palette.HudAccent);
        float lineY = y + 56f * unit;
        foreach ((string label, string value, bool accent) in lines)
        {
            DrawText(label, x + 16f * unit, lineY, pixel, Palette.HudMuted);
            DrawText(value, x + 16f * unit + labelWidth, lineY, pixel,
                accent ? Palette.HudAccent : Palette.HudText);
            lineY += lineHeight;
        }
    }

    private void Panel(float x, float y, float width, float height, float unit)
    {
        PanelRects.Add((x, y, width, height));
        // Rounded panel: midpoint-circle corners via AddRoundedRect,
        // plus a Bresenham outline so the lecture algorithms are part
        // of the overlay too, not only the city.
        Batch.AddRoundedRect(x, y, x + width, y + height, 12f * unit,
            Palette.HudPanel);
        var tl = new Vector2(x + 10f * unit, y);
        var tr = new Vector2(x + width - 10f * unit, y);
        var br = new Vector2(x + width - 10f * unit, y + height);
        var bl = new Vector2(x + 10f * unit, y + height);
        float thickness = Math.Max(1.5f, 2f * unit);
        Batch.DrawLineBresenham(tl, tr, thickness, Palette.HudMuted);
        Batch.DrawLineBresenham(
            new Vector2(x + width, y + 10f * unit),
            new Vector2(x + width, y + height - 10f * unit),
            thickness, Palette.HudMuted);
        Batch.DrawLineBresenham(br, bl, thickness, Palette.HudMuted);
        Batch.DrawLineBresenham(
            new Vector2(x, y + height - 10f * unit),
            new Vector2(x, y + 10f * unit),
            thickness, Palette.HudMuted);
    }

    // Glyph design grid is 3 wide x 5 tall; one "pixel" parameter is
    // one grid step, so cap height is 5*pixel as before, but strokes
    // are continuous lines instead of separated stamps.
    private const float Advance = 4.1f;

    private static float TextWidth(string text, float pixel) =>
        text.Length == 0 ? 0f : (text.Length * Advance - 1.1f) * pixel;

    private void DrawText(string text, float x, float y, float pixel, Color4 colour)
    {
        float thickness = Math.Max(1.6f, pixel * 0.62f);
        float cursor = x;
        foreach (char raw in text.ToUpperInvariant())
        {
            if (Strokes.TryGetValue(raw, out Vector2[][]? polylines))
            {
                foreach (Vector2[] line in polylines)
                {
                    for (int i = 0; i + 1 < line.Length; i++)
                    {
                        var a = new Vector2(
                            cursor + line[i].X * pixel, y + line[i].Y * pixel);
                        var b = new Vector2(
                            cursor + line[i + 1].X * pixel,
                            y + line[i + 1].Y * pixel);
                        Batch.DrawLineBresenham(a, b, thickness, colour);
                    }
                    // Round joints/caps: a filled midpoint circle at
                    // every vertex welds segments into one continuous
                    // letter with no gaps at corners.
                    foreach (Vector2 point in line)
                    {
                        Batch.DrawCircleMidpoint(
                            new Vector2(cursor + point.X * pixel,
                                y + point.Y * pixel),
                            thickness * 0.5f, colour);
                    }
                }
            }
            cursor += Advance * pixel;
        }
    }

    /// <summary>Parse "x,y x,y; x,y ..." stroke definitions once.</summary>
    private static Vector2[][] Parse(string definition) =>
        definition.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(polyline => polyline
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(point =>
                {
                    string[] parts = point.Split(',');
                    return new Vector2(
                        float.Parse(parts[0],
                            System.Globalization.CultureInfo.InvariantCulture),
                        float.Parse(parts[1],
                            System.Globalization.CultureInfo.InvariantCulture));
                }).ToArray())
            .ToArray();

    // Continuous-stroke glyphs on a 3x5 grid (y down). Curves are
    // short segment chains; most letters are a single stroke.
    private static readonly Dictionary<char, Vector2[][]> Strokes = new()
    {
        ['A'] = Parse("0,5 1.5,0 3,5;0.65,3.3 2.35,3.3"),
        ['B'] = Parse("0,5 0,0 1.9,0 2.7,0.8 2.7,1.7 1.9,2.5 0,2.5 2,2.5 2.9,3.3 2.9,4.2 2,5 0,5"),
        ['C'] = Parse("2.8,1 2,0.2 1,0.2 0.2,1.2 0.2,3.8 1,4.8 2,4.8 2.8,4"),
        ['D'] = Parse("0,5 0,0 1.6,0 2.8,1.2 2.8,3.8 1.6,5 0,5"),
        ['E'] = Parse("2.8,0 0,0 0,5 2.8,5;0,2.5 2.2,2.5"),
        ['F'] = Parse("2.8,0 0,0 0,5;0,2.5 2.2,2.5"),
        ['G'] = Parse("2.8,1 2,0.2 1,0.2 0.2,1.2 0.2,3.8 1,4.8 2.2,4.8 2.9,4 2.9,2.8 1.7,2.8"),
        ['H'] = Parse("0,0 0,5;3,0 3,5;0,2.5 3,2.5"),
        ['I'] = Parse("0.6,0 2.4,0;1.5,0 1.5,5;0.6,5 2.4,5"),
        ['J'] = Parse("2.8,0 2.8,4 2,5 0.8,5 0.2,4.2"),
        ['K'] = Parse("0,0 0,5;2.8,0 0.4,2.6 2.9,5"),
        ['L'] = Parse("0,0 0,5 2.8,5"),
        ['M'] = Parse("0,5 0,0 1.5,2.2 3,0 3,5"),
        ['N'] = Parse("0,5 0,0 3,5 3,0"),
        ['O'] = Parse("1,0.1 2,0.1 2.8,1 2.8,4 2,4.9 1,4.9 0.2,4 0.2,1 1,0.1"),
        ['P'] = Parse("0,5 0,0 2,0 2.9,0.8 2.9,1.8 2,2.6 0,2.6"),
        ['Q'] = Parse("1,0.1 2,0.1 2.8,1 2.8,4 2,4.9 1,4.9 0.2,4 0.2,1 1,0.1;1.8,3.6 3,5.2"),
        ['R'] = Parse("0,5 0,0 2,0 2.9,0.8 2.9,1.8 2,2.6 0,2.6;1.6,2.6 3,5"),
        ['S'] = Parse("2.8,0.9 2,0.1 0.9,0.2 0.2,1 0.5,2 2.5,3 2.9,4 2.1,4.9 0.9,4.9 0.2,4.1"),
        ['T'] = Parse("0,0 3,0;1.5,0 1.5,5"),
        ['U'] = Parse("0,0 0,3.8 0.8,4.9 2.2,4.9 3,3.8 3,0"),
        ['V'] = Parse("0,0 1.5,5 3,0"),
        ['W'] = Parse("0,0 0.7,5 1.5,1.8 2.3,5 3,0"),
        ['X'] = Parse("0,0 3,5;3,0 0,5"),
        ['Y'] = Parse("0,0 1.5,2.4 3,0;1.5,2.4 1.5,5"),
        ['Z'] = Parse("0,0 3,0 0,5 3,5"),
        ['0'] = Parse("1,0.1 2,0.1 2.8,1 2.8,4 2,4.9 1,4.9 0.2,4 0.2,1 1,0.1;0.5,4.4 2.5,0.6"),
        ['1'] = Parse("0.8,1.1 1.9,0 1.9,5;0.8,5 2.8,5"),
        ['2'] = Parse("0.3,1 1,0.1 2.2,0.2 2.8,1.1 2.4,2.4 0.2,5 2.9,5"),
        ['3'] = Parse("0.3,0.8 1.2,0.1 2.3,0.4 2.6,1.4 1.8,2.4 0.9,2.4 1.8,2.4 2.7,3.2 2.6,4.4 1.7,5 0.3,4.6"),
        ['4'] = Parse("2.2,5 2.2,0 0.2,3.6 3,3.6"),
        ['5'] = Parse("2.8,0 0.4,0 0.3,2.2 1.8,2.1 2.8,2.9 2.7,4.2 1.8,5 0.3,4.7"),
        ['6'] = Parse("2.6,0.8 1.6,0.1 0.6,0.8 0.2,2.6 0.4,4.2 1.2,5 2.3,4.8 2.9,3.9 2.5,2.9 1.4,2.6 0.3,3.2"),
        ['7'] = Parse("0.2,0 2.9,0 1.4,5"),
        ['8'] = Parse("1.5,2.5 0.6,1.8 0.5,0.8 1.2,0.1 2.1,0.2 2.6,1 2.3,2 1.5,2.5 2.4,3.1 2.7,4.1 2,4.9 1,4.9 0.3,4.1 0.6,3.1 1.5,2.5"),
        ['9'] = Parse("0.4,4.2 1.4,4.9 2.4,4.2 2.8,2.4 2.6,0.8 1.8,0 0.7,0.2 0.1,1.1 0.5,2.1 1.6,2.4 2.7,1.8"),
        ['+'] = Parse("1.5,1 1.5,4;0.2,2.5 2.8,2.5"),
        ['-'] = Parse("0.2,2.5 2.8,2.5"),
        ['/'] = Parse("2.6,0 0.4,5"),
        ['.'] = Parse("1.4,4.8 1.6,4.8"),
        [':'] = Parse("1.4,1.3 1.6,1.3;1.4,3.8 1.6,3.8"),
        ['%'] = Parse("0.3,5 2.7,0;0.2,0.7 0.9,0.2 1.3,0.8 0.8,1.4 0.2,0.7;1.7,4.3 2.4,3.7 2.9,4.3 2.3,4.9 1.7,4.3"),
        [' '] = Parse(""),
    };
}

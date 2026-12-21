using OpenTK.Mathematics;
using PixelDrivers.Graphics;

namespace PixelDrivers.Scene;

/// <summary>
/// Layer 11 controls overlay (HUD-lite): status chip, help panel and
/// transient command feedback, drawn entirely with OpenGL primitives.
/// Text uses a hand-defined 3x5 pixel glyph table stamped as small
/// rectangles — no textures, no font files — so it reuses the same
/// ShapeBatch pipeline as the city and stays explainable in the viva.
/// The panel is anchored to the visible world rect and scaled from the
/// framebuffer height, so it keeps a constant screen size and never
/// stretches when the window is resized (fill-window view, D-37).
/// </summary>
public sealed class Hud
{
    public ShapeBatch Batch { get; } = new();

    /// <summary>Rebuild the overlay for this frame.</summary>
    public void Build(
        VisibleWorldRect visible,
        int framebufferHeight,
        bool paused,
        string speedLabel,
        int carCount,
        bool showHelp,
        string? message)
    {
        Batch.Clear();

        // Design units: 1 unit = 1 world px at 1600x1000. On smaller
        // windows the overlay grows in world units so it stays legible
        // on screen; on taller/wider windows it tracks screen size.
        float screenFactor = Math.Clamp(framebufferHeight / 1000f, 0.72f, 1.15f);
        float unit = visible.Height / Math.Max(1, framebufferHeight) * screenFactor;
        float margin = 18f * unit;
        float x = visible.X0 + margin;
        float y = visible.Y0 + margin;

        // Status chip: always visible so pause/speed state is never
        // ambiguous, even with the help panel hidden.
        string status = $"{(paused ? "PAUSED" : "RUN")}  {speedLabel}  CARS {carCount}";
        float chipPixel = 3.4f * unit;
        float chipWidth = TextWidth(status, chipPixel) + 28f * unit;
        float chipHeight = 44f * unit;
        Panel(x, y, chipWidth, chipHeight, unit);
        DrawText(status, x + 14f * unit, y + 13f * unit, chipPixel,
            paused ? Palette.HudAccent : Palette.HudText);
        y += chipHeight + 10f * unit;

        if (showHelp)
        {
            (string Key, string Action)[] lines =
            {
                ("SPACE", "PAUSE / RESUME"),
                ("+ / -", "SIM SPEED"),
                ("C", "ADD CAR"),
                ("T", "FORCE SIGNAL"),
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

    private void Panel(float x, float y, float width, float height, float unit)
    {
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

    private static float TextWidth(string text, float pixel) =>
        text.Length == 0 ? 0f : text.Length * 4f * pixel - pixel;

    private void DrawText(string text, float x, float y, float pixel, Color4 colour)
    {
        float cursor = x;
        foreach (char raw in text.ToUpperInvariant())
        {
            if (Glyphs.TryGetValue(raw, out string[]? rows))
            {
                for (int row = 0; row < rows.Length; row++)
                for (int col = 0; col < rows[row].Length; col++)
                {
                    if (rows[row][col] != '#')
                        continue;
                    float px = cursor + col * pixel;
                    float py = y + row * pixel;
                    // Slight inset keeps glyph pixels separated/readable.
                    Batch.AddRect(px, py, px + pixel * 0.88f, py + pixel * 0.88f, colour);
                }
            }
            cursor += 4f * pixel;
        }
    }

    // 3x5 pixel glyphs for the overlay vocabulary only.
    private static readonly Dictionary<char, string[]> Glyphs = new()
    {
        ['A'] = new[] { ".#.", "#.#", "###", "#.#", "#.#" },
        ['B'] = new[] { "##.", "#.#", "##.", "#.#", "##." },
        ['C'] = new[] { ".##", "#..", "#..", "#..", ".##" },
        ['D'] = new[] { "##.", "#.#", "#.#", "#.#", "##." },
        ['E'] = new[] { "###", "#..", "##.", "#..", "###" },
        ['F'] = new[] { "###", "#..", "##.", "#..", "#.." },
        ['G'] = new[] { ".##", "#..", "#.#", "#.#", ".#." },
        ['H'] = new[] { "#.#", "#.#", "###", "#.#", "#.#" },
        ['I'] = new[] { "###", ".#.", ".#.", ".#.", "###" },
        ['K'] = new[] { "#.#", "#.#", "##.", "#.#", "#.#" },
        ['L'] = new[] { "#..", "#..", "#..", "#..", "###" },
        ['M'] = new[] { "#.#", "###", "#.#", "#.#", "#.#" },
        ['N'] = new[] { "#.#", "###", "###", "#.#", "#.#" },
        ['O'] = new[] { ".#.", "#.#", "#.#", "#.#", ".#." },
        ['P'] = new[] { "##.", "#.#", "##.", "#..", "#.." },
        ['R'] = new[] { "##.", "#.#", "##.", "#.#", "#.#" },
        ['S'] = new[] { ".##", "#..", ".#.", "..#", "##." },
        ['T'] = new[] { "###", ".#.", ".#.", ".#.", ".#." },
        ['U'] = new[] { "#.#", "#.#", "#.#", "#.#", ".#." },
        ['V'] = new[] { "#.#", "#.#", "#.#", "#.#", ".#." },
        ['W'] = new[] { "#.#", "#.#", "###", "###", "#.#" },
        ['X'] = new[] { "#.#", "#.#", ".#.", "#.#", "#.#" },
        ['Y'] = new[] { "#.#", "#.#", ".#.", ".#.", ".#." },
        ['0'] = new[] { "###", "#.#", "#.#", "#.#", "###" },
        ['1'] = new[] { ".#.", "##.", ".#.", ".#.", "###" },
        ['2'] = new[] { "##.", "..#", ".#.", "#..", "###" },
        ['3'] = new[] { "##.", "..#", ".#.", "..#", "##." },
        ['4'] = new[] { "#.#", "#.#", "###", "..#", "..#" },
        ['5'] = new[] { "###", "#..", "##.", "..#", "##." },
        ['6'] = new[] { ".##", "#..", "##.", "#.#", ".#." },
        ['7'] = new[] { "###", "..#", ".#.", ".#.", ".#." },
        ['8'] = new[] { ".#.", "#.#", ".#.", "#.#", ".#." },
        ['9'] = new[] { ".#.", "#.#", ".##", "..#", "##." },
        ['+'] = new[] { "...", ".#.", "###", ".#.", "..." },
        ['-'] = new[] { "...", "...", "###", "...", "..." },
        ['/'] = new[] { "..#", "..#", ".#.", "#..", "#.." },
        ['.'] = new[] { "...", "...", "...", "...", ".#." },
        [':'] = new[] { "...", ".#.", "...", ".#.", "..." },
        [' '] = new[] { "...", "...", "...", "...", "..." },
    };
}

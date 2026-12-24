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

    /// <summary>Picker panel rectangle from the last Build, if open.</summary>
    public (float X, float Y, float Width, float Height)? PickerRect
    { get; private set; }

    /// <summary>Intersections drawn in each picker thumbnail, in
    /// menu order, from the last Build; self-test evidence that the
    /// previews show the real layout counts (1/4/6/8/9).</summary>
    public int[] PickerThumbnailIntersections { get; private set; } =
        Array.Empty<int>();

    /// <summary>Rebuild the overlay for this frame.</summary>
    public void Build(
        VisibleWorldRect visible,
        int framebufferHeight,
        bool paused,
        string speedLabel,
        HudStats stats,
        bool showHelp,
        string? message,
        bool showLayoutPicker = false,
        int selectedLayout = 0,
        bool showStatistics = true)
    {
        Batch.Clear();
        PanelRects.Clear();
        PickerRect = null;
        PickerThumbnailIntersections = Array.Empty<int>();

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

        // Layer 14: while the layout menu is open it replaces the
        // help/statistics panels, so the frozen preview city stays
        // visible around one centred panel at every window size.
        if (showLayoutPicker)
        {
            BuildLayoutPicker(visible, unit, selectedLayout);
            return;
        }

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
                ("S", "STATISTICS ON/OFF"),
                ("L", "CHOOSE LAYOUT"),
                ("1-5", "PICK IN MENU"),
                ("ENTER", "START IN MENU"),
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

        // S toggles this panel only; statistics keep measuring in
        // the simulation either way, so re-showing is always current.
        if (showStatistics)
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
    /// Layer 14 layout menu, centred on the visible rect: one row per
    /// verified layout from <see cref="CityLayouts"/>, digit to pick,
    /// Enter to start, with a true miniature of that layout beside
    /// each row (see DrawLayoutThumbnail). Same primitive panel and
    /// continuous-stroke text as the rest of the HUD; sized from the
    /// same unit, so it tracks screen size on resize with no bars or
    /// stretch and stays fully inside the visible rect to 640x400.
    /// </summary>
    private void BuildLayoutPicker(
        VisibleWorldRect visible, float unit, int selectedLayout)
    {
        float pixel = 3.4f * unit;
        float rowHeight = 80f * unit;
        float panelWidth = Math.Min(660f * unit,
            visible.Width - 36f * unit);
        float panelHeight = 64f * unit +
            CityLayouts.All.Length * rowHeight + 52f * unit;
        float x = visible.CentreX - panelWidth * 0.5f;
        float y = visible.CentreY - panelHeight * 0.5f;
        // Extra-dark backing so menu text stays readable over the
        // frozen preview city behind it.
        Batch.AddRoundedRect(x, y, x + panelWidth, y + panelHeight,
            12f * unit, new Color4(0.08f, 0.09f, 0.12f, 0.94f));
        Panel(x, y, panelWidth, panelHeight, unit);
        PickerRect = (x, y, panelWidth, panelHeight);
        PickerThumbnailIntersections =
            new int[CityLayouts.All.Length];

        string title = "CHOOSE LAYOUT";
        DrawText(title,
            visible.CentreX - TextWidth(title, 4.2f * unit) * 0.5f,
            y + 18f * unit, 4.2f * unit, Palette.HudAccent);

        // Thumbnail keeps the city core aspect (1600x1000), so the
        // miniature is the real geometry scaled, never stretched.
        float thumbWidth = 112f * unit;
        float thumbHeight = thumbWidth * City.Height / City.Width;
        float rowY = y + 64f * unit;
        for (int i = 0; i < CityLayouts.All.Length; i++)
        {
            CityLayout layout = CityLayouts.All[i];
            bool selected = i == selectedLayout;
            if (selected)
            {
                // Highlight bar behind the chosen row.
                var highlight = new Color4(
                    Palette.HudAccent.R, Palette.HudAccent.G,
                    Palette.HudAccent.B, 0.28f);
                Batch.AddRoundedRect(
                    x + 12f * unit, rowY - 6f * unit,
                    x + panelWidth - 12f * unit,
                    rowY + rowHeight - 8f * unit,
                    8f * unit, highlight);
            }
            string note = layout.Recommended
                ? "SAFE"
                : i == CityLayouts.All.Length - 1 ? "MAX" : "";
            string line =
                $"{i + 1}   {layout.Name}   " +
                $"{layout.Intersections} " +
                (layout.Intersections == 1 ? "INTERSECTION" : "INTERSECTIONS") +
                (note.Length > 0 ? $"   {note}" : "");
            DrawText(line, x + 32f * unit,
                rowY + (rowHeight - 5f * pixel) * 0.5f - 6f * unit,
                pixel,
                selected ? Palette.HudAccent : Palette.HudText);
            PickerThumbnailIntersections[i] = DrawLayoutThumbnail(
                layout,
                x + panelWidth - 32f * unit - thumbWidth,
                rowY + (rowHeight - thumbHeight) * 0.5f - 6f * unit,
                thumbWidth, thumbHeight, unit);
            rowY += rowHeight;
        }

        string footer = "1-5 SELECT    ENTER START";
        DrawText(footer,
            visible.CentreX - TextWidth(footer, pixel) * 0.5f,
            y + panelHeight - 38f * unit, pixel, Palette.HudMuted);
    }

    /// <summary>
    /// True miniature of a layout, drawn by one rule from the
    /// layout's own road lists scaled from the 1600x1000 core into
    /// the thumbnail rect, in the city's own colours: ground, dark
    /// roads with yellow centre lines, intersection boxes, white
    /// crosswalk strips on every approach, and a signal dot at
    /// every intersection. Returns how many intersections were
    /// drawn, which is exactly the layout's intersection count.
    /// </summary>
    private int DrawLayoutThumbnail(
        CityLayout layout, float tx, float ty,
        float thumbWidth, float thumbHeight, float unit)
    {
        float sx = thumbWidth / City.Width;
        float sy = thumbHeight / City.Height;
        Batch.AddRect(tx, ty, tx + thumbWidth, ty + thumbHeight,
            Palette.Ground);

        // Roads across the whole core, centre line down each.
        foreach (var road in layout.VerticalRoads)
        {
            Batch.AddRect(tx + road.X0 * sx, ty,
                tx + road.X1 * sx, ty + thumbHeight, Palette.Road);
            float centre = tx + (road.X0 + road.X1) * 0.5f * sx;
            Batch.AddRect(centre - 2f * sx * 10f, ty,
                centre + 2f * sx * 10f, ty + thumbHeight,
                Palette.CenterLine);
        }
        foreach (var road in layout.HorizontalRoads)
        {
            Batch.AddRect(tx, ty + road.Y0 * sy,
                tx + thumbWidth, ty + road.Y1 * sy, Palette.Road);
            float centre = ty + (road.Y0 + road.Y1) * 0.5f * sy;
            Batch.AddRect(tx, centre - 2f * sy * 10f,
                tx + thumbWidth, centre + 2f * sy * 10f,
                Palette.CenterLine);
        }

        // Every road pair: intersection box, four crosswalk strips,
        // one signal dot. Same generation rule as the real city.
        int drawn = 0;
        for (int v = 0; v < layout.VerticalRoads.Length; v++)
        for (int h = 0; h < layout.HorizontalRoads.Length; h++)
        {
            var vertical = layout.VerticalRoads[v];
            var horizontal = layout.HorizontalRoads[h];
            float ix0 = tx + vertical.X0 * sx;
            float ix1 = tx + vertical.X1 * sx;
            float iy0 = ty + horizontal.Y0 * sy;
            float iy1 = ty + horizontal.Y1 * sy;
            Batch.AddRect(ix0, iy0, ix1, iy1, Palette.Road);
            float strip = 16f * sy;
            float inset = 10f * sx;
            // Crosswalks north/south across the vertical road and
            // west/east across the horizontal road.
            Batch.AddRect(ix0 + inset, iy0 - strip - 4f * sy,
                ix1 - inset, iy0 - 4f * sy, Palette.Line);
            Batch.AddRect(ix0 + inset, iy1 + 4f * sy,
                ix1 - inset, iy1 + strip + 4f * sy, Palette.Line);
            Batch.AddRect(ix0 - strip - 4f * sx, iy0 + inset,
                ix0 - 4f * sx, iy1 - inset, Palette.Line);
            Batch.AddRect(ix1 + 4f * sx, iy0 + inset,
                ix1 + strip + 4f * sx, iy1 - inset, Palette.Line);
            Batch.DrawCircleMidpoint(
                new Vector2(ix1 + 5f * unit, iy0 - 5f * unit),
                3f * unit,
                (v + h) % 2 == 0 ? Palette.Green : Palette.Red);
            drawn++;
        }

        // Frame so the miniature reads as one picture of the city.
        float thickness = Math.Max(1.2f, 1.6f * unit);
        Batch.DrawLineBresenham(new Vector2(tx, ty),
            new Vector2(tx + thumbWidth, ty), thickness, Palette.HudMuted);
        Batch.DrawLineBresenham(new Vector2(tx + thumbWidth, ty),
            new Vector2(tx + thumbWidth, ty + thumbHeight),
            thickness, Palette.HudMuted);
        Batch.DrawLineBresenham(new Vector2(tx + thumbWidth, ty + thumbHeight),
            new Vector2(tx, ty + thumbHeight), thickness, Palette.HudMuted);
        Batch.DrawLineBresenham(new Vector2(tx, ty + thumbHeight),
            new Vector2(tx, ty), thickness, Palette.HudMuted);
        return drawn;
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

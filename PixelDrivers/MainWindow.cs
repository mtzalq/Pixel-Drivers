using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Windowing.GraphicsLibraryFramework;
using PixelDrivers.Graphics;
using PixelDrivers.Scene;
using PixelDrivers.Simulation;

namespace PixelDrivers;

public sealed class MainWindow : GameWindow
{
    private Shader _shader = null!;
    private Renderer _renderer = null!;
    private City _city = null!;
    private TrafficSimulation _simulation = null!;
    private readonly Dictionary<(VehicleType, Color4), ShapeBatch> _carMeshes = new();
    private readonly Dictionary<VehicleType, ShapeBatch> _carShadowMeshes = new();
    private ShapeBatch _buildingShadowMesh = null!;
    private ShapeBatch _roofMesh = null!;
    private ShapeBatch _signalBatch = null!;
    private readonly ShapeBatch _pedestrianBatch = new();
    private readonly ShapeBatch _nightGlowBatch = new();
    private float _cloudAlphaScale = 1f;
    private List<ShapeBatch> _cloudBlobMeshes = new();
    private readonly List<ShapeBatch> _lampFans = new();
    private readonly List<ShapeBatch> _faceLoops = new();

    private bool _clampingWindowSize;
    private readonly SimulationControls _controls = new();
    // Layer 14: opens on the layout menu, simulation frozen behind it.
    private readonly LayoutPicker _picker = new();
    private int _activeLayoutIndex = CityLayouts.DefaultIndex;
    private readonly Hud _hud = new();
    private bool _showHelp = true;
    // Statistics panel preference (S): visual only, survives R and
    // layout switches like the help preference does.
    private bool _showStatistics = true;
    private string? _message;
    private float _messageSeconds;
    private readonly Matrix4 _view = Matrix4.Identity;

    public MainWindow(GameWindowSettings gameSettings, NativeWindowSettings nativeSettings)
        : base(gameSettings, nativeSettings)
    {
    }

    protected override void OnLoad()
    {
        base.OnLoad();

        // Fill-window view: no bars, so the clear colour is the ground
        // colour and the city paints over the whole framebuffer.
        GL.ClearColor(Palette.Ground);
        // Translucent cast shadows (Layer 08 shear evidence).
        GL.Enable(EnableCap.Blend);
        // Required for gl_PointSize in the vertex shader to take effect;
        // without it GL Points render at fixed size 1 (or vanish).
        GL.Enable(EnableCap.ProgramPointSize);
        GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);

        string shaderFolder = Path.Combine(AppContext.BaseDirectory, "Shaders");
        _shader = new Shader(
            Path.Combine(shaderFolder, "basic.vert"),
            Path.Combine(shaderFolder, "basic.frag"));
        _renderer = new Renderer(_shader);

        _signalBatch = new ShapeBatch();
        // Layer 14: start on the layout menu previewing the default
        // 1x1 layout; digit keys rebuild the preview, Enter starts.
        BuildLayout(CityLayouts.DefaultIndex);
        foreach (VehicleType type in Enum.GetValues<VehicleType>())
            _carShadowMeshes[type] = Car.BuildShadowMesh(type);
        _buildingShadowMesh = BuildUnitSquare(Palette.CastShadow);
        _roofMesh = BuildRoofMesh();

        BuildCars();
    }

    /// <summary>
    /// Layer 14: rebuild everything that depends on the city for the
    /// chosen layout, from scratch, so no cars, pedestrians,
    /// counters, Rush Hour, night, or cloud state leaks across
    /// layouts. Controls return to a clean start (unpaused, 1x, day)
    /// exactly like a fresh launch; car/building meshes are
    /// layout-independent and kept.
    /// </summary>
    private void BuildLayout(int layoutIndex)
    {
        // Build the replacement fully before swapping anything in:
        // if construction ever fails, the layout already running
        // stays untouched, the menu highlight reverts to it, and
        // the player sees a message instead of a crash. Rapid
        // repeated switching is just this same clean rebuild.
        try
        {
            City city = CityLayouts.All[layoutIndex].CreateCity();
            var simulation =
                new TrafficSimulation(city, CurrentVisibleRect());
            List<ShapeBatch> cloudMeshes =
                simulation.CloudShadow.BuildBlobMeshes();
            _city = city;
            _simulation = simulation;
            _cloudAlphaScale = 1f;
            _cloudBlobMeshes = cloudMeshes;
            _activeLayoutIndex = layoutIndex;
            _controls.Reset();
            _message = null;
            _messageSeconds = 0f;
        }
        catch (Exception) when (_city is not null)
        {
            _picker.RestoreSelection(_activeLayoutIndex);
            ShowMessage("LAYOUT FAILED - KEPT CURRENT");
        }
    }

    private void BuildCars()
    {
        // One mesh per type/colour pair actually used by the fleet.
        foreach (VehicleType type in Enum.GetValues<VehicleType>())
        foreach (Color4 colour in Palette.Cars.Append(Palette.TaxiYellow)
                     .Append(Palette.PoliceWhite).Append(Palette.VanSilver))
            _carMeshes[(type, colour)] = Car.BuildMesh(colour, type);
    }

    protected override void OnUpdateFrame(FrameEventArgs args)
    {
        base.OnUpdateFrame(args);

        // Toast feedback runs on real time so it expires while paused.
        if (_messageSeconds > 0f)
        {
            _messageSeconds -= (float)args.Time;
            if (_messageSeconds <= 0f)
                _message = null;
        }

        // Layer 14: menu open means frozen preview. Nothing advances
        // (traffic, pedestrians, cloud, night fade) until Enter, and
        // resize does not prepopulate behind the menu either.
        if (_picker.IsOpen)
            return;

        // Keep spawn/despawn off-screen for the current window shape,
        // even while paused, so commands never use a stale rect.
        // Resizing while paused only prepopulates the newly revealed
        // extension (layout, not time); existing cars stay frozen.
        _simulation.SetVisibleRect(CurrentVisibleRect());
        // Day/night fade runs on scaled sim time: Pause freezes it
        // mid-transition, +/- scales it with the simulation.
        _controls.UpdateNight(_controls.ScaleDelta((float)args.Time));
        if (_controls.Paused)
            return; // frozen: cars, signals, spawning, commitments
        _simulation.Update(_controls.ScaleDelta((float)args.Time));
    }

    private void ShowMessage(string message)
    {
        _message = message;
        _messageSeconds = 2.2f;
    }

    /// <summary>
    /// Layer 11 keyboard commands (edge-triggered via OnKeyDown, so
    /// holding a key never machine-guns toggles; +/- may repeat).
    /// Space pause, +/- speed, C add car, T force signal, P rush
    /// hour, N day/night, R reset, H help, Esc exit. A/F are
    /// undocumented aliases for C/T.
    /// </summary>
    protected override void OnKeyDown(KeyboardKeyEventArgs e)
    {
        base.OnKeyDown(e);

        // Layer 14 menu keys: digits pick a layout and rebuild the
        // frozen preview immediately, Enter starts play, Esc still
        // exits. Every other command is ignored behind the menu so
        // nothing changes state the player cannot see.
        if (_picker.IsOpen)
        {
            if (e.Key == Keys.Escape)
            {
                Close();
                return;
            }
            if (e.IsRepeat)
                return;
            int digit = e.Key switch
            {
                Keys.D1 or Keys.KeyPad1 => 1,
                Keys.D2 or Keys.KeyPad2 => 2,
                Keys.D3 or Keys.KeyPad3 => 3,
                Keys.D4 or Keys.KeyPad4 => 4,
                Keys.D5 or Keys.KeyPad5 => 5,
                _ => 0
            };
            if (_picker.Select(digit))
            {
                BuildLayout(_picker.SelectedIndex);
                return;
            }
            if (e.Key is Keys.Enter or Keys.KeyPadEnter &&
                _picker.Confirm())
            {
                // Pick up the current window shape before the first
                // simulated frame, then play the chosen layout.
                _simulation.SetVisibleRect(CurrentVisibleRect());
                ShowMessage(
                    $"LAYOUT {_picker.Selected.Name} " +
                    $"{_picker.Selected.Intersections} " +
                    (_picker.Selected.Intersections == 1
                        ? "INTERSECTION"
                        : "INTERSECTIONS"));
            }
            return;
        }

        switch (e.Key)
        {
            case Keys.Escape:
                Close();
                break;
            case Keys.Space when !e.IsRepeat:
                _controls.TogglePause();
                ShowMessage(_controls.Paused ? "PAUSED" : "RESUMED");
                break;
            case Keys.Equal:
            case Keys.KeyPadAdd:
                ShowMessage(_controls.Faster()
                    ? $"SPEED {_controls.SpeedLabel}"
                    : $"MAX SPEED {_controls.SpeedLabel}");
                break;
            case Keys.Minus:
            case Keys.KeyPadSubtract:
                ShowMessage(_controls.Slower()
                    ? $"SPEED {_controls.SpeedLabel}"
                    : $"MIN SPEED {_controls.SpeedLabel}");
                break;
            case Keys.C:
            case Keys.A:
                if (!e.IsRepeat)
                    ShowMessage(_simulation.TryAddCar()
                        ? "CAR ADDED"
                        : "NO SAFE ENTRY");
                break;
            case Keys.T:
            case Keys.F:
                if (!e.IsRepeat)
                    ShowMessage(_simulation.ForceSignal() > 0
                        ? "SIGNAL ADVANCED"
                        : "SIGNAL CLEARING");
                break;
            case Keys.P when !e.IsRepeat:
                ShowMessage(_simulation.ToggleRushHour()
                    ? "RUSH HOUR ON"
                    : "RUSH HOUR OFF");
                break;
            case Keys.N when !e.IsRepeat:
                ShowMessage(_controls.ToggleNight() ? "NIGHT" : "DAY");
                break;
            case Keys.R when !e.IsRepeat:
                _simulation.Reset();
                _controls.Reset();
                ShowMessage("RESET");
                break;
            case Keys.H when !e.IsRepeat:
                _showHelp = !_showHelp;
                break;
            case Keys.S when !e.IsRepeat:
                _showStatistics = !_showStatistics;
                break;
            case Keys.L when !e.IsRepeat:
                // Reopen the layout menu frozen; Enter resumes, a
                // digit rebuilds clean on the newly chosen layout.
                _picker.Reopen();
                break;
        }
    }

    /// <summary>
    /// Mouse: click an intersection to force only that signal, click
    /// a road to add a car on that route (safe entry still applies).
    /// </summary>
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (_picker.IsOpen || e.Button != MouseButton.Left)
            return;
        Vector2 world = ScreenToWorld(
            MousePosition, ClientSize, CurrentVisibleRect());
        Intersection? intersection =
            _simulation.IntersectionAt(world.X, world.Y);
        if (intersection is not null)
        {
            ShowMessage(_simulation.ForceSignal(intersection) > 0
                ? "SIGNAL ADVANCED"
                : "SIGNAL CLEARING");
            return;
        }
        Route? route = _simulation.RouteAt(world.X, world.Y);
        if (route is not null)
            ShowMessage(_simulation.TryAddCar(route)
                ? "CAR ADDED"
                : "NO SAFE ENTRY");
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_picker.IsOpen)
            return;
        if (e.OffsetY > 0f)
            ShowMessage(_controls.Faster()
                ? $"SPEED {_controls.SpeedLabel}"
                : $"MAX SPEED {_controls.SpeedLabel}");
        else if (e.OffsetY < 0f)
            ShowMessage(_controls.Slower()
                ? $"SPEED {_controls.SpeedLabel}"
                : $"MIN SPEED {_controls.SpeedLabel}");
    }

    /// <summary>
    /// Inverse of the fill-window projection: client pixel to world
    /// point. Ratio-based, so DPI (framebuffer != client) is handled.
    /// Pure and self-tested.
    /// </summary>
    public static Vector2 ScreenToWorld(
        Vector2 clientPoint, Vector2i clientSize, VisibleWorldRect visible) =>
        new(
            visible.X0 + clientPoint.X / Math.Max(1, clientSize.X) * visible.Width,
            visible.Y0 + clientPoint.Y / Math.Max(1, clientSize.Y) * visible.Height);

    protected override void OnRenderFrame(FrameEventArgs args)
    {
        base.OnRenderFrame(args);

        // Responsive fill-window: the GL viewport always covers the
        // whole framebuffer and the orthographic projection is the
        // visible world rect for this aspect ratio. The 1600x1000 core
        // is always fully visible, extra window space reveals more
        // city (never bars, never stretch). Recomputed every frame so
        // resizes and DPI changes (framebuffer != client size) stay
        // correct.
        GL.Viewport(0, 0, FramebufferSize.X, FramebufferSize.Y);
        // Clear colour follows the fade so extension ground beyond
        // the drawn city matches the night palette too.
        GL.ClearColor(Palette.Lerp(
            Palette.Ground, Palette.NightGround, _controls.NightMix));
        GL.Clear(ClearBufferMask.ColorBufferBit);
        VisibleWorldRect visible = CurrentVisibleRect();
        Matrix4 projection = Matrix4.CreateOrthographicOffCenter(
            visible.X0, visible.X1, visible.Y1, visible.Y0, -1f, 1f);

        float scale = FramebufferSize.Y / Math.Max(1f, visible.Height);
        float pointSize = Math.Clamp(6f * scale, 2f, 16f);

        // Static city Triangles, then GL Lines (curb arcs/joints) and
        // GL Points (DDA dotted guidance), all under traffic.
        float night = _controls.NightMix;
        _renderer.Draw(_city.Static, Matrix4.Identity, _view, projection,
            nightMix: night);
        _renderer.Draw(_city.StaticLines, Matrix4.Identity, _view, projection,
            nightMix: night);
        _renderer.Draw(_city.StaticPoints, Matrix4.Identity, _view, projection,
            pointSize, night);

        // Building cast shadows: unit square scaled non-uniformly,
        // sheared by the fixed sun, translated to each footprint.
        // Culled to the visible rect so the extension stays cheap.
        foreach (BuildingInstance building in _city.BuildingInstances)
        {
            if (!Visible(building, visible)) continue;
            Matrix4 shadow =
                Transforms.Scale(building.Width, building.Height) *
                Transforms.ShearX(0.22f) *
                Transforms.Translate(
                    building.Centre.X + 7f + building.HeightLevel * 5f,
                    building.Centre.Y + 8f + building.HeightLevel * 6f);
            _renderer.Draw(_buildingShadowMesh, shadow, _view, projection,
                nightMix: night);
        }
        _renderer.Draw(_city.Buildings, Matrix4.Identity, _view, projection,
            nightMix: night);

        // Roof plant: one asymmetric mesh, reflected on alternate
        // buildings (determinant -1), scaled uniformly, translated.
        foreach (BuildingInstance building in _city.BuildingInstances)
        {
            if (!building.HasRoofDetail || !Visible(building, visible)) continue;
            float size = Math.Min(building.Width, building.Height);
            Matrix4 roof =
                Transforms.Scale(size, size) *
                (building.ReflectRoof
                    ? Transforms.ReflectAcrossYAxis()
                    : Matrix4.Identity) *
                Transforms.Translate(building.Centre.X, building.Centre.Y);
            _renderer.Draw(_roofMesh, roof, _view, projection, nightMix: night);
        }

        // Car shadows (midpoint-ellipse TriangleFan, sheared), then cars.
        foreach (var car in _simulation.Cars)
            _renderer.Draw(_carShadowMeshes[car.Type], car.ShadowModel, _view,
                projection, nightMix: night);
        foreach (var car in _simulation.Cars)
        {
            ShapeBatch mesh = _carMeshes[(car.Type, car.Colour)];
            _renderer.Draw(mesh, car.Model, _view, projection,
                nightMix: night, nightExempt: 0.45f);
        }

        // Layer 12 pedestrians above the cars they cross in front of
        // (never in front of a conflicting green; see Pedestrian).
        _simulation.Pedestrians.BuildBatch(_pedestrianBatch);
        _renderer.Draw(_pedestrianBatch, Matrix4.Identity, _view, projection,
            nightMix: night, nightExempt: 0.35f);

        // Signals: housing Triangles, lamp TriangleFans, and
        // backplate LineLoops, rebuilt each frame for lamp colours.
        SignalHeadRenderer.Build(
            _signalBatch, _lampFans, _faceLoops, _simulation.Intersections);
        _renderer.Draw(_signalBatch, Matrix4.Identity, _view, projection,
            nightMix: night, nightExempt: 0.85f);
        foreach (ShapeBatch fan in _lampFans)
            _renderer.Draw(fan, Matrix4.Identity, _view, projection,
                nightMix: night, nightExempt: 0.9f);
        foreach (ShapeBatch loop in _faceLoops)
            _renderer.Draw(loop, Matrix4.Identity, _view, projection,
                nightMix: night, nightExempt: 0.85f);

        // Layer 12 cloud shadow above city/cars/pedestrians/signals,
        // below the HUD: three translucent midpoint-ellipse fans,
        // scaled and lightly sheared (see CloudShadow).
        // Cloud shadow fades to half strength at night: moonlight
        // does not cast a hard daytime shadow.
        float cloudAlphaScale = 1f - 0.5f * night;
        if (Math.Abs(cloudAlphaScale - _cloudAlphaScale) > 0.02f)
        {
            _cloudAlphaScale = cloudAlphaScale;
            _cloudBlobMeshes =
                _simulation.CloudShadow.BuildBlobMeshes(cloudAlphaScale);
        }
        for (int i = 0; i < _cloudBlobMeshes.Count; i++)
        {
            _renderer.Draw(_cloudBlobMeshes[i],
                _simulation.CloudShadow.ModelFor(
                    _simulation.CloudShadow.Blobs[i]),
                _view, projection, nightMix: night);
        }

        // Night glow above the tint, below the HUD: lit windows,
        // lamp halos, headlight beams and taillight glow. Alpha is
        // scaled by the fade, so dusk brightens gradually.
        if (night > 0.01f)
        {
            BuildNightGlow(visible, night);
            _renderer.Draw(_nightGlowBatch, Matrix4.Identity, _view,
                projection, nightMix: night, nightExempt: 1f);
        }

        // Controls overlay last, anchored to the visible rect.
        _hud.Build(visible, FramebufferSize.Y,
            _controls.Paused || _picker.IsOpen,
            _controls.SpeedLabel,
            new HudStats(
                _simulation.RushHour,
                _controls.Night,
                _simulation.PassedCars,
                _simulation.AverageWaitSeconds,
                _simulation.Cars.Count,
                _simulation.QueueCount,
                _simulation.Pedestrians.CompletedCrossings,
                _simulation.SimulationTime),
            _showHelp, _message,
            _picker.IsOpen, _picker.SelectedIndex, _showStatistics);
        _renderer.Draw(_hud.Batch, Matrix4.Identity, _view, projection,
            nightMix: night, nightExempt: 1f);

        SwapBuffers();
    }

    /// <summary>
    /// Layer 13 night glow from generated city geometry: every lit
    /// window rect and street lamp the city builder placed (all
    /// layouts and the resize extension), plus a headlight beam and
    /// taillight glow per car. Culled to the visible rect.
    /// </summary>
    private void BuildNightGlow(VisibleWorldRect visible, float night)
    {
        _nightGlowBatch.Clear();
        foreach (var window in _city.LitWindows)
        {
            if (window.X1 < visible.X0 || window.X0 > visible.X1 ||
                window.Y1 < visible.Y0 || window.Y0 > visible.Y1)
                continue;
            _nightGlowBatch.AddRect(window.X0, window.Y0,
                window.X1, window.Y1, Palette.LitWindow(0.85f * night));
        }
        foreach (Vector2 lamp in _city.LampPositions)
        {
            if (lamp.X < visible.X0 - 40f || lamp.X > visible.X1 + 40f ||
                lamp.Y < visible.Y0 - 40f || lamp.Y > visible.Y1 + 40f)
                continue;
            _nightGlowBatch.DrawCircleMidpoint(lamp, 30f,
                Palette.LampHalo(0.16f * night));
            _nightGlowBatch.DrawCircleMidpoint(lamp, 7f,
                Palette.LampHalo(0.55f * night));
        }
        foreach (var car in _simulation.Cars)
        {
            var forward = new Vector2(
                MathF.Cos(car.Angle), MathF.Sin(car.Angle));
            var side = new Vector2(-forward.Y, forward.X);
            Vector2 nose = car.Position + forward * 34f;
            Vector2 beamEnd = car.Position + forward * 118f;
            _nightGlowBatch.AddTriangle(nose,
                beamEnd + side * 30f, beamEnd - side * 30f,
                Palette.HeadlightBeam(0.22f * night));
            _nightGlowBatch.DrawCircleMidpoint(nose, 6f,
                Palette.HeadlightBeam(0.75f * night));
            _nightGlowBatch.DrawCircleMidpoint(
                car.Position - forward * 34f, 6f,
                Palette.TailGlow(0.65f * night));
        }
    }

    private static bool Visible(BuildingInstance b, VisibleWorldRect visible)
        => b.X1 > visible.X0 - 64f && b.X0 < visible.X1 + 64f
        && b.Y1 > visible.Y0 - 64f && b.Y0 < visible.Y1 + 64f;

    private static ShapeBatch BuildUnitSquare(Color4 colour)
    {
        var mesh = new ShapeBatch();
        mesh.AddRect(-0.5f, -0.5f, 0.5f, 0.5f, colour);
        return mesh;
    }

    /// <summary>Asymmetric roof plant so reflection is visible.</summary>
    private static ShapeBatch BuildRoofMesh()
    {
        var mesh = new ShapeBatch();
        mesh.AddRect(0.10f, -0.28f, 0.34f, -0.08f, Palette.RoofDetail); // HVAC unit
        mesh.DrawLineBresenham(new Vector2(-0.38f, 0.28f),
            new Vector2(0.20f, 0.28f), 2.4f, Palette.RoofDetail, pixelsPerUnit: 100f);
        mesh.DrawCircleMidpoint(new Vector2(-0.28f, 0.12f), 0.09f,
            Palette.RoofDetail, pixelsPerUnit: 100f); // vent
        return mesh;
    }


    protected override void OnResize(ResizeEventArgs e)
    {
        base.OnResize(e);

        // Custom minimum-size enforcement on top of OpenTK's
        // MinimumClientSize: some platforms/window managers ignore
        // the hint, so clamp here as well. The guard flag prevents
        // the corrective resize from recursing into this handler.
        if (!_clampingWindowSize &&
            (e.Width < Program.MinimumClientWidth ||
             e.Height < Program.MinimumClientHeight))
        {
            _clampingWindowSize = true;
            try
            {
                ClientSize = new Vector2i(
                    Math.Max(e.Width, Program.MinimumClientWidth),
                    Math.Max(e.Height, Program.MinimumClientHeight));
            }
            finally
            {
                _clampingWindowSize = false;
            }
        }

    }

    /// <summary>Visible world rect for the current framebuffer shape.</summary>
    private VisibleWorldRect CurrentVisibleRect() =>
        VisibleWorldRect.Calculate(
            FramebufferSize.X, FramebufferSize.Y, City.Width, City.Height);

    protected override void OnUnload()
    {
        _renderer.Dispose();
        _shader.Dispose();
        base.OnUnload();
    }
}

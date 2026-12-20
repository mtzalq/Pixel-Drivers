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
    private readonly List<ShapeBatch> _lampFans = new();
    private readonly List<ShapeBatch> _faceLoops = new();

    private bool _clampingWindowSize;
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

        // Change these road lists to add/remove roads and their intersections.
        // This is the configurable layout preserved from
        // feature/configurable-intersections; default is one intersection.
        _city = new City(
            new[] { (730f, 870f) }, // vertical roads
            new[] { (430f, 570f) }  // horizontal roads
        );
        _simulation = new TrafficSimulation(_city, CurrentVisibleRect());
        _signalBatch = new ShapeBatch();
        foreach (VehicleType type in Enum.GetValues<VehicleType>())
            _carShadowMeshes[type] = Car.BuildShadowMesh(type);
        _buildingShadowMesh = BuildUnitSquare(Palette.CastShadow);
        _roofMesh = BuildRoofMesh();

        BuildCars();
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

        if (KeyboardState.IsKeyDown(Keys.Escape))
        {
            Close();
        }

        // Keep spawn/despawn off-screen for the current window shape.
        _simulation.SetVisibleRect(CurrentVisibleRect());
        _simulation.Update((float)args.Time);
    }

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
        GL.Clear(ClearBufferMask.ColorBufferBit);
        VisibleWorldRect visible = CurrentVisibleRect();
        Matrix4 projection = Matrix4.CreateOrthographicOffCenter(
            visible.X0, visible.X1, visible.Y1, visible.Y0, -1f, 1f);

        float scale = FramebufferSize.Y / Math.Max(1f, visible.Height);
        float pointSize = Math.Clamp(6f * scale, 2f, 16f);

        // Static city Triangles, then GL Lines (curb arcs/joints) and
        // GL Points (DDA dotted guidance), all under traffic.
        _renderer.Draw(_city.Static, Matrix4.Identity, _view, projection);
        _renderer.Draw(_city.StaticLines, Matrix4.Identity, _view, projection);
        _renderer.Draw(_city.StaticPoints, Matrix4.Identity, _view, projection, pointSize);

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
            _renderer.Draw(_buildingShadowMesh, shadow, _view, projection);
        }
        _renderer.Draw(_city.Buildings, Matrix4.Identity, _view, projection);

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
            _renderer.Draw(_roofMesh, roof, _view, projection);
        }

        // Car shadows (midpoint-ellipse TriangleFan, sheared), then cars.
        foreach (var car in _simulation.Cars)
            _renderer.Draw(_carShadowMeshes[car.Type], car.ShadowModel, _view, projection);
        foreach (var car in _simulation.Cars)
        {
            ShapeBatch mesh = _carMeshes[(car.Type, car.Colour)];
            _renderer.Draw(mesh, car.Model, _view, projection);
        }

        // Signals last: housing Triangles, lamp TriangleFans, and
        // backplate LineLoops, rebuilt each frame for lamp colours.
        SignalHeadRenderer.Build(
            _signalBatch, _lampFans, _faceLoops, _simulation.Intersections);
        _renderer.Draw(_signalBatch, Matrix4.Identity, _view, projection);
        foreach (ShapeBatch fan in _lampFans)
            _renderer.Draw(fan, Matrix4.Identity, _view, projection);
        foreach (ShapeBatch loop in _faceLoops)
            _renderer.Draw(loop, Matrix4.Identity, _view, projection);

        SwapBuffers();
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

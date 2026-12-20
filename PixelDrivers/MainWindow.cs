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
    private readonly List<ShapeBatch> _carMeshes = new();
    private ShapeBatch _signalBatch = null!;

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

        BuildCars();
    }

    private void BuildCars()
    {
        // One mesh per colour, reused by every car of that colour.
        // Car placement and movement now belong to TrafficSimulation.
        foreach (var colour in Palette.Cars)
        {
            _carMeshes.Add(Car.BuildMesh(colour));
        }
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

        // The static city (core plus extension), one draw call.
        _renderer.Draw(_city.Static, Matrix4.Identity, _view, projection);

        // Cars: one shared mesh, one model matrix each.
        foreach (var car in _simulation.Cars)
        {
            ShapeBatch mesh = _carMeshes[ColourIndex(car.Colour)];
            _renderer.Draw(mesh, car.Model, _view, projection);
        }

        // Near-side overhead traffic lights, rebuilt each frame because
        // their colours change. Drawn last so a car passing underneath
        // a mast arm never hides the signal face.
        SignalHeadRenderer.Build(_signalBatch, _simulation.Intersections);
        _renderer.Draw(_signalBatch, Matrix4.Identity, _view, projection);

        SwapBuffers();
    }

    private int ColourIndex(Color4 colour)
    {
        for (int i = 0; i < Palette.Cars.Length; i++)
        {
            if (Palette.Cars[i] == colour) return i;
        }
        return 0;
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

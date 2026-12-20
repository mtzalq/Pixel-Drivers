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

    private Matrix4 _projection = Matrix4.Identity;
    private readonly Matrix4 _view = Matrix4.Identity;

    public MainWindow(GameWindowSettings gameSettings, NativeWindowSettings nativeSettings)
        : base(gameSettings, nativeSettings)
    {
    }

    protected override void OnLoad()
    {
        base.OnLoad();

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
        _simulation = new TrafficSimulation(_city);
        _signalBatch = new ShapeBatch();

        // The world is drawn in its own pixel coordinates, so the projection is
        // fixed to the city size and the window simply stretches it.
        _projection = Matrix4.CreateOrthographicOffCenter(0f, City.Width, City.Height, 0f, -1f, 1f);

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

        _simulation.Update((float)args.Time);
    }

    protected override void OnRenderFrame(FrameEventArgs args)
    {
        base.OnRenderFrame(args);

        GL.Clear(ClearBufferMask.ColorBufferBit);

        // The static city, one draw call.
        _renderer.Draw(_city.Static, Matrix4.Identity, _view, _projection);

        // Cars: one shared mesh, one model matrix each.
        foreach (var car in _simulation.Cars)
        {
            ShapeBatch mesh = _carMeshes[ColourIndex(car.Colour)];
            _renderer.Draw(mesh, car.Model, _view, _projection);
        }

        // Near-side overhead traffic lights, rebuilt each frame because
        // their colours change. Drawn last so a car passing underneath
        // a mast arm never hides the signal face.
        SignalHeadRenderer.Build(_signalBatch, _simulation.Intersections);
        _renderer.Draw(_signalBatch, Matrix4.Identity, _view, _projection);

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
        GL.Viewport(0, 0, e.Width, e.Height);
    }

    protected override void OnUnload()
    {
        _renderer.Dispose();
        _shader.Dispose();
        base.OnUnload();
    }
}

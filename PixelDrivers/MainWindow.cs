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

        // Traffic lights, rebuilt each frame because their colours change.
        BuildSignalHeads();
        _renderer.Draw(_signalBatch, Matrix4.Identity, _view, _projection);

        // Cars: one shared mesh, one model matrix each.
        foreach (var car in _simulation.Cars)
        {
            ShapeBatch mesh = _carMeshes[ColourIndex(car.Colour)];
            _renderer.Draw(mesh, car.Model, _view, _projection);
        }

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

    private void BuildSignalHeads()
    {
        _signalBatch.Clear();

        foreach (Intersection intersection in _simulation.Intersections)
        {
            var (xa, xb) = intersection.VerticalRoad;
            var (ya, yb) = intersection.HorizontalRoad;
            SignalClock signals = intersection.Signals;

            int eastWest = signals.EastWestGreen ? 2 : (signals.EastWestYellow ? 1 : 0);
            int northSouth = signals.NorthSouthGreen ? 2 : (signals.NorthSouthYellow ? 1 : 0);

            // One clear head beside each approach lane.
            AddSignalHead(xa - 80f, yb + 34f, eastWest);   // eastbound approach
            AddSignalHead(xb + 80f, ya - 34f, eastWest);   // westbound approach
            AddSignalHead(xa - 34f, ya - 80f, northSouth); // southbound approach
            AddSignalHead(xb + 34f, yb + 80f, northSouth); // northbound approach
        }
    }

    private void AddSignalHead(float cx, float cy, int state)
    {
        _signalBatch.AddRoundedRect(cx - 13f, cy - 34f, cx + 13f, cy + 34f, 7f, Palette.Housing);

        Color4 red = state == 0 ? Palette.Red : Palette.LightOff;
        Color4 yellow = state == 1 ? Palette.Yellow : Palette.LightOff;
        Color4 green = state == 2 ? Palette.Green : Palette.LightOff;

        _signalBatch.AddCircle(new Vector2(cx, cy - 21f), 8f, 14, red);
        _signalBatch.AddCircle(new Vector2(cx, cy), 8f, 14, yellow);
        _signalBatch.AddCircle(new Vector2(cx, cy + 21f), 8f, 14, green);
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

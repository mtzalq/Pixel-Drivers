using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Windowing.GraphicsLibraryFramework;
using PixelDrivers.Graphics;
using PixelDrivers.Scene;

namespace PixelDrivers;

public sealed class MainWindow : GameWindow
{
    private Shader _shader = null!;
    private Renderer _renderer = null!;
    private City _city = null!;
    private readonly SignalClock _signals = new();
    private readonly List<Car> _cars = new();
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

        _city = new City();
        _signalBatch = new ShapeBatch();

        // The world is drawn in its own pixel coordinates, so the projection is
        // fixed to the city size and the window simply stretches it.
        _projection = Matrix4.CreateOrthographicOffCenter(0f, City.Width, City.Height, 0f, -1f, 1f);

        BuildCars();
    }

    private void BuildCars()
    {
        // One mesh per colour, reused by every car of that colour.
        foreach (var colour in Palette.Cars)
        {
            _carMeshes.Add(Car.BuildMesh(colour));
        }

        // East-bound lane of the top road, then west-bound, and so on.
        AddHorizontal(190f, 315f, +1, 95f, 0);
        AddHorizontal(320f, 315f, +1, 70f, 1);
        AddHorizontal(700f, 385f, -1, 110f, 2);
        AddHorizontal(880f, 385f, -1, 85f, 3);
        AddHorizontal(1310f, 315f, +1, 100f, 4);
        AddHorizontal(236f, 765f, +1, 90f, 5);
        AddHorizontal(760f, 695f, -1, 105f, 0);
        AddHorizontal(930f, 695f, -1, 75f, 6);
        AddHorizontal(1400f, 765f, +1, 120f, 1);

        AddVertical(455f, 150f, +1, 90f, 3);
        AddVertical(525f, 610f, -1, 105f, 4);
        AddVertical(525f, 890f, -1, 80f, 2);
        AddVertical(1075f, 120f, +1, 115f, 5);
        AddVertical(1145f, 500f, -1, 95f, 1);
        AddVertical(1075f, 900f, +1, 70f, 6);
    }

    private void AddHorizontal(float x, float y, int direction, float speed, int colourIndex)
    {
        _cars.Add(new Car
        {
            X = x,
            Y = y,
            Direction = direction,
            Horizontal = true,
            Speed = speed,
            Colour = Palette.Cars[colourIndex]
        });
    }

    private void AddVertical(float x, float y, int direction, float speed, int colourIndex)
    {
        _cars.Add(new Car
        {
            X = x,
            Y = y,
            Direction = direction,
            Horizontal = false,
            Speed = speed,
            Colour = Palette.Cars[colourIndex]
        });
    }

    protected override void OnUpdateFrame(FrameEventArgs args)
    {
        base.OnUpdateFrame(args);

        if (KeyboardState.IsKeyDown(Keys.Escape))
        {
            Close();
        }

        float deltaTime = (float)args.Time;
        _signals.Update(deltaTime);

        foreach (var car in _cars)
        {
            car.Update(deltaTime, _signals);
        }

        KeepCarsApart();
    }

    /// <summary>
    /// Stops a faster car from driving through a slower one in the same lane.
    /// Cars are grouped by lane and direction, then pushed back from the car in front.
    /// </summary>
    private void KeepCarsApart()
    {
        const float minimumGap = 64f;

        var lanes = new Dictionary<(bool Horizontal, float Lane, int Direction), List<Car>>();

        foreach (var car in _cars)
        {
            var key = (car.Horizontal, car.Horizontal ? car.Y : car.X, car.Direction);
            if (!lanes.TryGetValue(key, out var list))
            {
                list = new List<Car>();
                lanes[key] = list;
            }
            list.Add(car);
        }

        foreach (var (key, list) in lanes)
        {
            if (list.Count < 2) continue;

            list.Sort((a, b) => key.Direction > 0
                ? Position(a).CompareTo(Position(b))
                : Position(b).CompareTo(Position(a)));

            for (int i = 1; i < list.Count; i++)
            {
                Car leader = list[i - 1];
                Car follower = list[i];
                float limit = Position(leader) - minimumGap;

                if (Position(follower) > limit)
                {
                    if (key.Horizontal) follower.X = limit;
                    else follower.Y = limit;
                }
            }
        }

        float Position(Car car) => car.Horizontal ? car.X : car.Y;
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
        foreach (var car in _cars)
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

        foreach (var (xa, xb) in City.VerticalRoads)
        {
            foreach (var (ya, yb) in City.HorizontalRoads)
            {
                float cx = (xa + xb) * 0.5f;
                float cy = (ya + yb) * 0.5f;

                int eastWest = _signals.EastWestGreen ? 2 : (_signals.EastWestYellow ? 1 : 0);
                int northSouth = _signals.NorthSouthGreen ? 2 : (_signals.NorthSouthYellow ? 1 : 0);

                AddSignalHead(xa - 42f, cy, eastWest);
                AddSignalHead(cx, ya - 42f, northSouth);
            }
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

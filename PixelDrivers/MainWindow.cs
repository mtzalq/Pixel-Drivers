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

        // Change these road lists to add/remove roads and their intersections.
        _city = new City(
            new[] { (730f, 870f) }, // vertical roads
            new[] { (430f, 570f) }  // horizontal roads
        );

        _signalBatch = new ShapeBatch();
        _projection = Matrix4.CreateOrthographicOffCenter(
            0f, City.Width, City.Height, 0f, -1f, 1f);

        BuildCars();
    }

    private void BuildCars()
    {
        foreach (var colour in Palette.Cars)
            _carMeshes.Add(Car.BuildMesh(colour));

        // Four cars in each direction on every horizontal road.
        foreach (var road in _city.HorizontalRoads)
        {
            float centre = (road.Y0 + road.Y1) * 0.5f;
            AddHorizontal(150f, centre - 35f, +1, 95f, 0);
            AddHorizontal(390f, centre - 35f, +1, 70f, 1);
            AddHorizontal(1050f, centre - 35f, +1, 100f, 4);
            AddHorizontal(1370f, centre - 35f, +1, 85f, 5);
            AddHorizontal(1450f, centre + 35f, -1, 110f, 2);
            AddHorizontal(1190f, centre + 35f, -1, 85f, 3);
            AddHorizontal(650f, centre + 35f, -1, 90f, 6);
            AddHorizontal(300f, centre + 35f, -1, 75f, 0);
        }

        // Cars on every vertical road (four in one direction, three in the other).
        foreach (var road in _city.VerticalRoads)
        {
            float centre = (road.X0 + road.X1) * 0.5f;
            AddVertical(centre - 35f, 120f, +1, 90f, 3);
            AddVertical(centre - 35f, 350f, +1, 105f, 4);
            AddVertical(centre - 35f, 650f, +1, 80f, 2);
            AddVertical(centre - 35f, 880f, +1, 115f, 5);
            AddVertical(centre + 35f, 900f, -1, 95f, 1);
            AddVertical(centre + 35f, 600f, -1, 70f, 6);
            AddVertical(centre + 35f, 300f, -1, 100f, 0);
        }
    }

    private void AddHorizontal(float x, float y, int direction, float speed, int colourIndex)
    {
        _cars.Add(new Car
        {
            X = x, Y = y, Direction = direction, Horizontal = true,
            Speed = speed, Colour = Palette.Cars[colourIndex]
        });
    }

    private void AddVertical(float x, float y, int direction, float speed, int colourIndex)
    {
        _cars.Add(new Car
        {
            X = x, Y = y, Direction = direction, Horizontal = false,
            Speed = speed, Colour = Palette.Cars[colourIndex]
        });
    }

    protected override void OnUpdateFrame(FrameEventArgs args)
    {
        base.OnUpdateFrame(args);

        if (KeyboardState.IsKeyDown(Keys.Escape))
            Close();

        float deltaTime = (float)args.Time;

        foreach (Intersection intersection in _city.Intersections)
            intersection.Signals.Update(deltaTime);

        foreach (var car in _cars)
            car.Update(deltaTime, _city.Intersections);

        KeepCarsApart();
    }

    /// <summary>Prevents a faster car from driving through a slower car in the same lane.</summary>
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

        _renderer.Draw(_city.Static, Matrix4.Identity, _view, _projection);

        BuildSignalHeads();
        _renderer.Draw(_signalBatch, Matrix4.Identity, _view, _projection);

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
            if (Palette.Cars[i] == colour) return i;
        return 0;
    }

    private void BuildSignalHeads()
    {
        _signalBatch.Clear();

        foreach (Intersection intersection in _city.Intersections)
        {
            var signals = intersection.Signals;
            float xa = intersection.VerticalRoad.X0;
            float ya = intersection.HorizontalRoad.Y0;
            float cx = intersection.CenterX;
            float cy = intersection.CenterY;

            int eastWest = signals.EastWestGreen ? 2 : (signals.EastWestYellow ? 1 : 0);
            int northSouth = signals.NorthSouthGreen ? 2 : (signals.NorthSouthYellow ? 1 : 0);

            AddSignalHead(xa - 42f, cy, eastWest);
            AddSignalHead(cx, ya - 42f, northSouth);
        }
    }

    private void AddSignalHead(float cx, float cy, int state)
    {
        _signalBatch.AddRoundedRect(
            cx - 13f, cy - 34f, cx + 13f, cy + 34f, 7f, Palette.Housing);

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

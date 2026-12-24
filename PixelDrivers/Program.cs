using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Mathematics;

namespace PixelDrivers;

public static class Program
{
    /// <summary>Smallest readable client size; enforced by OpenTK's
    /// MinimumClientSize and again by MainWindow's resize handler.</summary>
    public const int MinimumClientWidth = 640;
    public const int MinimumClientHeight = 400;

    public static void Main(string[] args)
    {
        string? selfTest = args.FirstOrDefault(
            arg => arg == "--self-test" || arg.StartsWith("--self-test="));
        if (selfTest is not null)
        {
            string? only = selfTest.Contains('=')
                ? selfTest.Split('=', 2)[1]
                : null;
            Environment.Exit(Simulation.SelfTest.Run(only));
        }

        var gws = GameWindowSettings.Default;
        var nws = new NativeWindowSettings
        {
            ClientSize = new Vector2i(1600, 1000),
            // OpenTK/GLFW minimum client size: below 640x400 the scene
            // stops being readable. At every size above this minimum
            // the fill-window view reveals more city instead of bars
            // or stretch (VisibleWorldRect).
            MinimumClientSize = new Vector2i(MinimumClientWidth, MinimumClientHeight),
            Title = "Pixel Drivers",
            APIVersion = new Version(3, 3),
            Profile = ContextProfile.Core,
            Vsync = VSyncMode.On
        };

        using var window = new MainWindow(gws, nws);
        window.Run();
    }
}

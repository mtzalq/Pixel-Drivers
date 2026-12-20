using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using OpenTK.Mathematics;

namespace PixelDrivers;

public static class Program
{
    public static void Main(string[] args)
    {
        if (args.Contains("--self-test"))
        {
            Environment.Exit(Simulation.SelfTest.Run());
        }

        var gws = GameWindowSettings.Default;
        var nws = new NativeWindowSettings
        {
            ClientSize = new Vector2i(1600, 1000),
            Title = "Pixel Drivers",
            APIVersion = new Version(3, 3),
            Profile = ContextProfile.Core,
            Vsync = VSyncMode.On
        };

        using var window = new MainWindow(gws, nws);
        window.Run();
    }
}

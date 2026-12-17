namespace PixelDrivers.Scene;

/// <summary>
/// One crossing between a vertical and a horizontal road.
/// Each intersection owns an independent traffic-light clock.
/// </summary>
public sealed class Intersection
{
    public (float X0, float X1) VerticalRoad { get; }
    public (float Y0, float Y1) HorizontalRoad { get; }
    public SignalClock Signals { get; } = new();

    public float CenterX => (VerticalRoad.X0 + VerticalRoad.X1) * 0.5f;
    public float CenterY => (HorizontalRoad.Y0 + HorizontalRoad.Y1) * 0.5f;

    public Intersection(
        (float X0, float X1) verticalRoad,
        (float Y0, float Y1) horizontalRoad)
    {
        VerticalRoad = verticalRoad;
        HorizontalRoad = horizontalRoad;
    }
}

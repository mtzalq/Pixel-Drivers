namespace PixelDrivers.Scene;

/// <summary>
/// One shared clock drives every intersection, so the city moves in a green wave.
/// East-west gets the green first, then north-south.
/// </summary>
public sealed class SignalClock
{
    public const float GreenTime = 8f;
    public const float YellowTime = 2f;
    public const float CycleLength = (GreenTime + YellowTime) * 2f;

    public float Clock { get; private set; }

    public void Update(float deltaTime) => Clock += deltaTime;

    public float Phase => Clock % CycleLength;

    public bool EastWestGreen => Phase < GreenTime;
    public bool EastWestYellow => Phase >= GreenTime && Phase < GreenTime + YellowTime;

    public bool NorthSouthGreen => Phase >= GreenTime + YellowTime && Phase < (GreenTime + YellowTime) * 2f - YellowTime;
    public bool NorthSouthYellow => Phase >= (GreenTime + YellowTime) * 2f - YellowTime;

    /// <summary>Cars on the horizontal roads may cross while this is true.</summary>
    public bool EastWestGo => EastWestGreen;

    /// <summary>Cars on the vertical roads may cross while this is true.</summary>
    public bool NorthSouthGo => NorthSouthGreen;
}

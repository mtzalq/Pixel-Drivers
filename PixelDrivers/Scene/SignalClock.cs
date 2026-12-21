namespace PixelDrivers.Scene;

/// <summary>
/// Signal timing owned by one Intersection:
/// east-west green, yellow, all-red, north-south green, yellow, all-red.
/// The all-red interval lets a car properly committed on yellow clear
/// before the other axis receives green. Each intersection has its own
/// clock and may start at a different phase.
/// </summary>
public sealed class SignalClock
{
    public const float GreenTime = 6f;
    public const float YellowTime = 2f;
    public const float AllRedTime = 3f;
    public const float AxisTime = GreenTime + YellowTime + AllRedTime;
    public const float CycleLength = AxisTime * 2f;

    private readonly float _initialPhaseSeconds;

    public SignalClock(float initialPhaseSeconds = 0f)
    {
        _initialPhaseSeconds = initialPhaseSeconds;
        Clock = initialPhaseSeconds;
    }

    public float Clock { get; private set; }

    public void Update(float deltaTime) => Clock += deltaTime;

    /// <summary>Restore the deterministic phase this clock started with.</summary>
    public void Reset() => Clock = _initialPhaseSeconds;

    /// <summary>
    /// Layer 11 force command: end the current green early by jumping
    /// only to the start of that axis's yellow. Yellow and all-red are
    /// never skipped, so a committed car still clears before cross
    /// traffic receives green. During yellow/all-red this is a no-op.
    /// </summary>
    /// <returns>True when a green was shortened.</returns>
    public bool RequestAdvance()
    {
        float phase = Phase;
        if (EastWestGreen)
        {
            Clock += GreenTime - phase;
            return true;
        }
        if (NorthSouthGreen)
        {
            Clock += AxisTime + GreenTime - phase;
            return true;
        }
        return false;
    }

    public float Phase
    {
        get
        {
            float phase = Clock % CycleLength;
            return phase < 0f ? phase + CycleLength : phase;
        }
    }

    public bool EastWestGreen => Phase < GreenTime;
    public bool EastWestYellow => Phase >= GreenTime && Phase < GreenTime + YellowTime;

    public bool NorthSouthGreen => Phase >= AxisTime && Phase < AxisTime + GreenTime;
    public bool NorthSouthYellow => Phase >= AxisTime + GreenTime && Phase < AxisTime + GreenTime + YellowTime;

    /// <summary>Cars on the horizontal road may cross while this is true.</summary>
    public bool EastWestGo => EastWestGreen;

    /// <summary>Cars on the vertical road may cross while this is true.</summary>
    public bool NorthSouthGo => NorthSouthGreen;
}

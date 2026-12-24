namespace PixelDrivers.Scene;

/// <summary>
/// Signal timing owned by one Intersection:
/// east-west green, yellow, all-red, north-south green, yellow, all-red.
/// The all-red interval lets a car properly committed on yellow clear
/// before the other axis receives green. Each intersection has its own
/// clock and may start at a different phase.
///
/// Layer 13 Rush Hour lengthens green from 6 s to 9 s (never shortens
/// it: Layer 12 pedestrian crossing safety is built on the 6 s green).
/// A requested green change is applied only when the cycle wraps, so
/// toggling Rush Hour mid-cycle never makes a phase jump or truncates
/// a green a pedestrian is already crossing against. Yellow (2 s) and
/// all-red (3 s) never change.
/// </summary>
public sealed class SignalClock
{
    public const float NormalGreenTime = 6f;
    public const float RushGreenTime = 9f;
    public const float YellowTime = 2f;
    public const float AllRedTime = 3f;

    private readonly float _initialPhaseSeconds;
    private float _phase;
    private float? _pendingGreenTime;

    public SignalClock(float initialPhaseSeconds = 0f)
    {
        // Dense layouts stagger clocks by more than one normal cycle;
        // fold the offset into the first cycle exactly as the old
        // modulo Phase did.
        float normalCycle = (NormalGreenTime + YellowTime + AllRedTime) * 2f;
        _initialPhaseSeconds = initialPhaseSeconds % normalCycle;
        if (_initialPhaseSeconds < 0f)
            _initialPhaseSeconds += normalCycle;
        _phase = _initialPhaseSeconds;
    }

    /// <summary>Green duration of the cycle currently running.</summary>
    public float GreenDuration { get; private set; } = NormalGreenTime;

    /// <summary>One axis: green + yellow + all-red.</summary>
    public float AxisDuration => GreenDuration + YellowTime + AllRedTime;

    /// <summary>Full cycle: both axes.</summary>
    public float CycleDuration => AxisDuration * 2f;

    /// <summary>Seconds into the current cycle.</summary>
    public float Phase => _phase;

    public void Update(float deltaTime)
    {
        if (deltaTime <= 0f)
            return;
        _phase += deltaTime;
        // A step is at most 1/120 s in the simulation, but stay correct
        // for larger direct calls: wrap as many times as needed,
        // applying any pending green change at each cycle boundary.
        while (_phase >= CycleDuration)
        {
            _phase -= CycleDuration;
            if (_pendingGreenTime.HasValue)
            {
                GreenDuration = _pendingGreenTime.Value;
                _pendingGreenTime = null;
            }
        }
    }

    /// <summary>
    /// Layer 13: ask for a new green duration (Rush Hour on/off). It
    /// takes effect at the next cycle boundary of this clock; the
    /// cycle already running finishes with its original timing, so no
    /// pedestrian or committed car ever sees a shortened green.
    /// </summary>
    public void RequestGreenDuration(float greenSeconds)
    {
        float clamped = Math.Clamp(greenSeconds, NormalGreenTime, RushGreenTime);
        _pendingGreenTime =
            Math.Abs(clamped - GreenDuration) < 0.001f ? null : clamped;
    }

    /// <summary>Restore the deterministic phase and normal timing.</summary>
    public void Reset()
    {
        _phase = _initialPhaseSeconds;
        GreenDuration = NormalGreenTime;
        _pendingGreenTime = null;
    }

    /// <summary>
    /// Layer 11 force command: end the current green early by jumping
    /// only to the start of that axis's yellow. Yellow and all-red are
    /// never skipped, so a committed car still clears before cross
    /// traffic receives green. During yellow/all-red this is a no-op.
    /// Works the same in Rush Hour (the longer green is what ends).
    /// </summary>
    /// <returns>True when a green was shortened.</returns>
    public bool RequestAdvance()
    {
        if (EastWestGreen)
        {
            _phase = GreenDuration;
            return true;
        }
        if (NorthSouthGreen)
        {
            _phase = AxisDuration + GreenDuration;
            return true;
        }
        return false;
    }

    public bool EastWestGreen => _phase < GreenDuration;
    public bool EastWestYellow =>
        _phase >= GreenDuration && _phase < GreenDuration + YellowTime;

    public bool NorthSouthGreen =>
        _phase >= AxisDuration && _phase < AxisDuration + GreenDuration;
    public bool NorthSouthYellow =>
        _phase >= AxisDuration + GreenDuration &&
        _phase < AxisDuration + GreenDuration + YellowTime;

    /// <summary>Cars on the horizontal road may cross while this is true.</summary>
    public bool EastWestGo => EastWestGreen;

    /// <summary>Cars on the vertical road may cross while this is true.</summary>
    public bool NorthSouthGo => NorthSouthGreen;
}

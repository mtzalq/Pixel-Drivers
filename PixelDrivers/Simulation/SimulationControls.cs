namespace PixelDrivers.Simulation;

/// <summary>
/// Pure pause/speed state for Layer 11 controls. MainWindow translates
/// keyboard/mouse events into these commands; the simulation itself only
/// ever receives an already-scaled deltaTime, so pausing truly freezes
/// cars, signals, spawning and yellow-commitment decisions together.
/// </summary>
public sealed class SimulationControls
{
    private static readonly float[] SpeedSteps = { 0.25f, 0.5f, 1f, 1.5f, 2f, 3f };
    private int _speedIndex = 2; // 1x

    public bool Paused { get; private set; }

    /// <summary>Layer 13: night target state (N key).</summary>
    public bool Night { get; private set; }

    /// <summary>
    /// Day/night transition mix: 0 = day, 1 = night. Moves toward
    /// the target over <see cref="NightTransitionSeconds"/> of scaled
    /// simulation time, so Pause freezes the fade mid-way and +/-
    /// speeds/slows it with the simulation. Visual only: traffic
    /// timing and behaviour never read this.
    /// </summary>
    public float NightMix { get; private set; }
    public const float NightTransitionSeconds = 4f;

    public bool ToggleNight()
    {
        Night = !Night;
        return Night;
    }

    /// <summary>Advance the fade by already-scaled delta time.</summary>
    public void UpdateNight(float scaledDeltaTime)
    {
        if (scaledDeltaTime <= 0f)
            return;
        float step = scaledDeltaTime / NightTransitionSeconds;
        NightMix = Night
            ? Math.Min(1f, NightMix + step)
            : Math.Max(0f, NightMix - step);
    }
    public float Speed => SpeedSteps[_speedIndex];
    public string SpeedLabel => Speed switch
    {
        0.25f => "0.25X",
        0.5f => "0.5X",
        1f => "1X",
        1.5f => "1.5X",
        2f => "2X",
        _ => "3X"
    };

    public void TogglePause() => Paused = !Paused;

    /// <returns>True when the speed actually changed.</returns>
    public bool Faster()
    {
        if (_speedIndex >= SpeedSteps.Length - 1)
            return false;
        _speedIndex++;
        return true;
    }

    /// <returns>True when the speed actually changed.</returns>
    public bool Slower()
    {
        if (_speedIndex <= 0)
            return false;
        _speedIndex--;
        return true;
    }

    /// <summary>Scaled simulation delta; exactly zero while paused.</summary>
    public float ScaleDelta(float realDeltaTime) =>
        Paused || realDeltaTime <= 0f ? 0f : realDeltaTime * Speed;

    public void Reset()
    {
        Paused = false;
        _speedIndex = 2;
        // R returns to day deterministically, fade included.
        Night = false;
        NightMix = 0f;
    }
}

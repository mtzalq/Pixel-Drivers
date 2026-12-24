using PixelDrivers.Scene;

namespace PixelDrivers.Simulation;

/// <summary>
/// Pure state for the Layer 14 layout picker. The game opens with the
/// menu up and the simulation frozen behind it; digit keys choose a
/// layout (MainWindow rebuilds the city as a live preview), Enter
/// starts play, and L during play reopens the menu frozen. Esc stays
/// exit and is handled by MainWindow, never here. Keeping this free
/// of window/GL types lets the self-test drive the exact state
/// machine the player uses.
/// </summary>
public sealed class LayoutPicker
{
    /// <summary>True while the menu is up; simulation must not advance.</summary>
    public bool IsOpen { get; private set; } = true;

    /// <summary>Currently chosen index into <see cref="CityLayouts.All"/>.</summary>
    public int SelectedIndex { get; private set; } = CityLayouts.DefaultIndex;

    public CityLayout Selected => CityLayouts.All[SelectedIndex];

    /// <summary>
    /// Choose by menu digit (1-5). Returns true when the digit is a
    /// valid choice while the menu is open, so the caller rebuilds
    /// the preview city deterministically from scratch.
    /// </summary>
    public bool Select(int digit)
    {
        if (!IsOpen || digit < 1 || digit > CityLayouts.All.Length)
            return false;
        SelectedIndex = digit - 1;
        return true;
    }

    /// <summary>
    /// Restore a previous selection after a failed rebuild, so the
    /// menu highlight always matches the layout actually running.
    /// </summary>
    public void RestoreSelection(int index)
    {
        if (index >= 0 && index < CityLayouts.All.Length)
            SelectedIndex = index;
    }

    /// <summary>Enter: close the menu and start/resume play.</summary>
    public bool Confirm()
    {
        if (!IsOpen)
            return false;
        IsOpen = false;
        return true;
    }

    /// <summary>L during play: reopen the menu, freezing the sim.</summary>
    public bool Reopen()
    {
        if (IsOpen)
            return false;
        IsOpen = true;
        return true;
    }
}

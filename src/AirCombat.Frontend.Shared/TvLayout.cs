namespace AirCombat.Frontend.Shared;

/// <summary>
/// A platform-neutral screen rectangle (W5 - the second screen): virtual-desktop pixels, the
/// coordinate space both frontends' window placement speaks (Windows: <c>Screen.Bounds</c> /
/// <c>Window.Position</c>; an iOS bridge would carry its own - the mechanism diverges per
/// "Divergences", the layout decisions stay shared). Plain numbers only: no MonoGame/UIKit types.
/// </summary>
/// <param name="X">The rectangle's left edge, in desktop pixels.</param>
/// <param name="Y">The rectangle's top edge, in desktop pixels.</param>
/// <param name="Width">The rectangle's width, in pixels.</param>
/// <param name="Height">The rectangle's height, in pixels.</param>
public sealed record LayoutRect(int X, int Y, int Width, int Height)
{
    /// <summary>The rectangle's right edge (exclusive).</summary>
    public int Right => X + Width;

    /// <summary>The rectangle's bottom edge (exclusive).</summary>
    public int Bottom => Y + Height;

    /// <summary>
    /// The bounding rectangle of this rectangle and <paramref name="other"/> - the smallest
    /// rectangle covering both (the spanning window's bounds when the two regions sit on
    /// different monitors). Monitors do not have to be edge-adjacent: a TV placed above or
    /// left of the desktop (negative coordinates) unions correctly.
    /// </summary>
    public LayoutRect Union(LayoutRect other)
    {
        ArgumentNullException.ThrowIfNull(other);

        var x = Math.Min(X, other.X);
        var y = Math.Min(Y, other.Y);
        return new LayoutRect(x, y, Math.Max(Right, other.Right) - x, Math.Max(Bottom, other.Bottom) - y);
    }
}

/// <summary>
/// One display the platform reports (W5): the shared library's platform-agnostic view of a
/// monitor - an id the OS names it by (a Windows <c>Screen.DeviceName</c>), its rectangle in
/// desktop pixels, and whether it is the primary display (the desktop monitor the user
/// interacts with; the TV is the secondary - decision #5).
/// </summary>
/// <param name="Id">The display's stable platform id (unique per display).</param>
/// <param name="Bounds">The display's rectangle in desktop pixels.</param>
/// <param name="IsPrimary">Whether this is the primary display.</param>
public sealed record DisplayInfo(string Id, LayoutRect Bounds, bool IsPrimary);

/// <summary>
/// The planned second-screen split (W5, decision #5 - "one borderless window spans desktop+TV
/// with two viewports"): where the HUD region and the 3D-view region go, in desktop pixels.
/// The platform turns the regions into viewports of the spanning back buffer (each region's
/// rectangle relative to <see cref="WindowBounds"/>'s origin).
/// </summary>
/// <param name="HudRegion">The desktop monitor's full rectangle - the HUD lives here.</param>
/// <param name="ViewRegion">The TV's full rectangle - the 3D chase view lives here.</param>
public sealed record CockpitLayout(LayoutRect HudRegion, LayoutRect ViewRegion)
{
    /// <summary>
    /// The window rectangle covering both regions - the spanning borderless window's bounds
    /// (the back buffer's pixel size and the window's desktop origin).
    /// </summary>
    public LayoutRect WindowBounds => HudRegion.Union(ViewRegion);
}

/// <summary>
/// The split-screen planning rule (W5): which display takes the HUD, which takes the 3D view.
/// Pure geometry over the reported topology - CI-covered, platform-free; the platform only
/// enumerates displays (<c>MonitorSource</c>) and applies the plan to its window.
/// </summary>
public static class TvLayout
{
    /// <summary>
    /// Plans the split for the current topology: the HUD takes the <b>primary</b> display's
    /// full rectangle (the monitor the user interacts with), the 3D view the <b>largest
    /// non-primary</b> display (the TV is typically the biggest secondary screen; ties fall to
    /// the first in list order). Defensive: a topology with no primary marks falls back to the
    /// first display for the HUD.
    /// <para>Returns null when the topology cannot host the split - fewer than two displays:
    /// the single-monitor fallback keeps the one-window layout (W5 spec; the W1-W4 V-toggle
    /// view stays the single-screen behavior).</para>
    /// </summary>
    public static CockpitLayout? Plan(IReadOnlyList<DisplayInfo> displays)
    {
        ArgumentNullException.ThrowIfNull(displays);

        if (displays.Count < 2)
        {
            return null; // the split needs a second display (the TV / a Miracast panel)
        }

        var hud = displays[0]; // defensive: no primary -> the first display
        foreach (var display in displays)
        {
            if (display.IsPrimary)
            {
                hud = display;
                break;
            }
        }

        DisplayInfo? view = null;
        var viewArea = long.MinValue;
        foreach (var display in displays)
        {
            if (display.Id == hud.Id)
            {
                continue;
            }

            var area = (long)display.Bounds.Width * display.Bounds.Height;
            if (area > viewArea) // strict: ties keep the first in list order
            {
                view = display;
                viewArea = area;
            }
        }

        return new CockpitLayout(hud.Bounds, view!.Bounds); // count >= 2 guarantees a second display
    }
}

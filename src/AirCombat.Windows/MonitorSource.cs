using AirCombat.Frontend.Shared;

namespace AirCombat.Windows;

/// <summary>
/// The platform's display surface (W5 - the second screen): the thin WinForms glue that turns
/// the OS's monitor enumeration into the shared library's platform-agnostic <see cref="DisplayInfo"/>
/// vocabulary. The rectangles are virtual-desktop pixels - the same coordinate space
/// <c>Window.Position</c> speaks, so the shared <see cref="TvLayout"/>'s plan applies to the
/// window directly. The layout + mode decisions live in <c>AirCombat.Frontend.Shared</c>
/// (CI-tested, two-consumer); this class only talks to the OS.
///
/// <para>A wireless TV (Win+K Miracast) shows up as a normal display here - the same code path
/// covers it (decision #5); so does an HDMI/DP panel. The enumeration is cheap enough to poll a
/// few times a second (the topology watch).</para>
/// </summary>
internal static class MonitorSource
{
    /// <summary>
    /// The active displays in the OS's enumeration order (the primary is not necessarily first -
    /// <see cref="DisplayInfo.IsPrimary"/> carries that). An empty list should not happen on a
    /// Windows desktop; <see cref="TvLayout.Plan"/> treats it as "no split" either way.
    /// </summary>
    public static IReadOnlyList<DisplayInfo> EnumerateDisplays()
    {
        try
        {
            var screens = System.Windows.Forms.Screen.AllScreens;
            var primaryName = System.Windows.Forms.Screen.PrimaryScreen?.DeviceName;

            var displays = new List<DisplayInfo>(screens.Length);
            foreach (var screen in screens)
            {
                var bounds = screen.Bounds;
                displays.Add(new DisplayInfo(
                    screen.DeviceName,
                    new LayoutRect(bounds.X, bounds.Y, bounds.Width, bounds.Height),
                    string.Equals(screen.DeviceName, primaryName, StringComparison.Ordinal)));
            }

            return displays;
        }
        catch (Exception ex)
        {
            // Temporary guard (2026-12-16, the M-press crash): an enumeration the OS refuses
            // reads as "no displays" - the shared machine's single-monitor fallback keeps the
            // window as-is (the M press then surfaces the needs-a-second-display notice). The
            // fault still rides to cockpit-crash.txt.
            CrashCapture.Write(ex);
            return [];
        }
    }
}

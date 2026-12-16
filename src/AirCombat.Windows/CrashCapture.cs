namespace AirCombat.Windows;

/// <summary>
/// Temporary crash capture (2026-12-16): the "crashes when I press M" report. The M press is
/// the TV-mode toggle - the app's most invasive operation (borderless window placement across
/// both monitors, swap-chain resize, audio re-resolution) - and until now an exception anywhere
/// on that path killed the process with no trace. This writes <c>cockpit-crash.txt</c> beside
/// the exe (the exception, its full stack + inner chain, plus the one-line state snapshot the
/// game refreshes every frame), so the next M press either survives - the guards in
/// <see cref="CockpitGame"/> downgrade the failures to HUD notices - or leaves the full fault
/// on disk. Removed once the crash is diagnosed.
/// </summary>
internal static class CrashCapture
{
    /// <summary>The game's latest state line (refreshed every render frame): the context the
    /// exception alone cannot tell - whether the split was running, where the window sat, what
    /// the back buffer asked for at the fault's moment.</summary>
    public static string? StateLine { get; set; }

    /// <summary>Writes the capture file (the exception object, or a note when the escape
    /// carried none). Never throws: a crash capture that crashes is worse than none.</summary>
    public static void Write(Exception? ex)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "cockpit-crash.txt");
            var text = "AIRCOMBAT COCKPIT CRASH CAPTURE (temporary diagnostic, 2026-12-16)" + Environment.NewLine +
                       $"time: {DateTime.Now:O}" + Environment.NewLine +
                       $"state: {StateLine ?? "(unavailable)"}" + Environment.NewLine +
                       Environment.NewLine +
                       (ex?.ToString() ?? "(the escape carried no exception object)");
            File.WriteAllText(path, text);
        }
        catch
        {
            // the capture itself must never be the cause of a crash
        }
    }
}

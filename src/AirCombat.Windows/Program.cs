using AirCombat.Windows;

internal static class Program
{
    /// <summary>
    /// The Windows cockpit's entry point: one MonoGame <see cref="Microsoft.Xna.Framework.Game"/>
    /// window (the W1 skeleton - HUD first, 3D later; the second-screen split is W5).
    /// </summary>
    [STAThread]
    private static void Main()
    {
        // Temporary crash capture (2026-12-16): the "crashes when I press M" report. The M press
        // runs the TV-mode toggle - the app's most invasive operation - and an exception anywhere
        // on that path (or on a background thread) killed the process with no trace. Both escape
        // routes now land in cockpit-crash.txt beside the exe; the rethrow keeps the existing
        // exit behaviour. Removed once the crash is diagnosed.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            CrashCapture.Write(e.ExceptionObject as Exception);

        try
        {
            using var game = new CockpitGame();
            game.Run();
        }
        catch (Exception ex)
        {
            CrashCapture.Write(ex);
            throw;
        }
    }
}

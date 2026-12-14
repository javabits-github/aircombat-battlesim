using AirCombat.Windows;

internal static class Program
{
    /// <summary>
    /// The Windows cockpit's entry point: one MonoGame <see cref="Microsoft.Xna.Framework.Game"/>
    /// window (the W1 skeleton — HUD first, 3D later; the second-screen split is W5).
    /// </summary>
    [STAThread]
    private static void Main()
    {
        using var game = new CockpitGame();
        game.Run();
    }
}

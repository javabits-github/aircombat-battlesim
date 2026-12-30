using UIKit;

namespace AirCombat.iOS;

/// <summary>
/// The iOS cockpit's entry point (M2 - <c>docs/ios-cockpit-takeover.md</c>): the classic
/// <see cref="UIApplication.Main(string[], Type?, Type)"/> with the delegate type passed
/// directly - no Info.plist plumbing beyond the SDK's generated default, no storyboard, no
/// scene manifest: one window, one view controller, one view (the legacy single-window
/// pattern the AppDelegate's CA1422 suppression marks).
/// </summary>
public static class Program
{
    public static void Main(string[] args)
    {
        UIApplication.Main(args, null, typeof(AppDelegate));
    }
}
using Foundation;
using ObjCRuntime;
using UIKit;

namespace AirCombat.iOS;

/// <summary>
/// The app delegate (M2): one window over one root view controller, landscape-only (the
/// orientation lock lives on the view controller - <see cref="RootViewController"/>).
///
/// <para>The legacy single-window pattern (no scene manifest): the documented simple path
/// for a one-screen app, and what the SDK's generated Info.plist defaults to. The
/// <see cref="UIWindow(CGRect)"/> constructor is marked obsoleted on iOS 26 (the
/// UIWindowScene overload is the modern route) - suppressed here with the reason in place;
/// M5/M6 (AirPlay, multi-window) revisit it if scenes become necessary.</para>
/// </summary>
[Register("AppDelegate")]
public sealed class AppDelegate : UIApplicationDelegate
{
    private UIWindow? _window;

    public override bool FinishedLaunching(UIApplication app, NSDictionary? options)
    {
#pragma warning disable CA1422 // The legacy single-window pattern: the simple documented path for a one-screen app with no scene manifest (the SDK's default). The UIWindowScene overload needs a scene delegate + manifest the M2 skeleton deliberately doesn't carry; M5/M6 revisit if AirPlay/multi-window needs scenes.
        _window = new UIWindow(UIScreen.MainScreen.Bounds);
#pragma warning restore CA1422

        _window.RootViewController = new RootViewController();
        _window.MakeKeyAndVisible();
        return true;
    }
}
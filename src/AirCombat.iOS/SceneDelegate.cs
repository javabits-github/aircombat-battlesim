using Foundation;
using UIKit;

namespace AirCombat.iOS;

/// <summary>
/// The scene delegate (iOS M2 - TN3187): the scene-based life cycle's window owner.
/// Apps built against the iOS 27 SDK must adopt it (the workload's build check,
/// MT7199, and the runtime's no-scene-adoption trap on iOS 27 both demand it) -
/// the app delegate only bootstraps the process; each scene owns its window. The
/// manifest (SceneManifest.plist, merged into the generated Info.plist via the
/// csproj's PartialAppManifest item) points UISceneDelegateClassName here; the
/// [Register] name must match it.
///
/// <para>One window over one root view controller (UIApplicationSupportsMultipleScenes
/// = false in the manifest); M6's AirPlay split may revisit multi-scene. The window
/// is created on the scene's first callback (<see cref="WillConnect"/>); the
/// landscape lock lives on the root view controller as before.</para>
/// </summary>
[Register("SceneDelegate")]
public sealed class SceneDelegate : UISceneDelegate
{
    private UIWindow? _window;

    /// <summary>
    /// The scene's first callback: create the window over the root view controller.
    /// (The legacy pattern - a window built in the app delegate's FinishedLaunching -
    /// is exactly what the iOS 27 SDK rejects; the scene owns the window now.)
    /// </summary>
    public override void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        // No base call: the generated UISceneDelegate binding's base is a stub that throws
        // You_Should_Not_Call_base_In_This_Method (the ObjC-level default is a no-op -
        // WillConnect is an optional protocol method, so there is nothing to inherit).

        if (scene is not UIWindowScene windowScene)
        {
            return; // a non-window scene (external display etc.) - M6's territory; nothing to host
        }

        _window = new UIWindow(windowScene);
        _window.RootViewController = new RootViewController();
        _window.MakeKeyAndVisible();
    }
}

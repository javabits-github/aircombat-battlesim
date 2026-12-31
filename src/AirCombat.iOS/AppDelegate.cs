using Foundation;
using UIKit;

namespace AirCombat.iOS;

/// <summary>
/// The app delegate (iOS M2): the process bootstrap only - no window, no view
/// controller. With the UIKit scene life cycle adopted (TN3187 - required when
/// building against the iOS 27 SDK: the workload's MT7199 check and the runtime's
/// no-scene-adoption trap on iOS 27), the app delegate hands the process to UIKit
/// and each scene owns its own window; <see cref="SceneDelegate"/> creates the
/// cockpit's window on the scene's first callback. The manifest that wires the
/// scene up (SceneManifest.plist) merges into the SDK-generated Info.plist.
///
/// <para>The legacy single-window pattern (a window built here in
/// FinishedLaunching, the pre-scene SDK's default) is exactly what the iOS 27 SDK
/// rejects - the CA1422-suppressed UIWindow(CGRect) it needed is gone with it.
/// App-level lifecycle (background/foreground, M4's audio session, M6's route
/// changes) will land here when those milestones need it.</para>
/// </summary>
[Register("AppDelegate")]
public sealed class AppDelegate : UIApplicationDelegate
{
    /// <summary>
    /// The process bootstrap returns to UIKit; nothing else happens here - the scene
    /// (<see cref="SceneDelegate"/>) owns the UI from its first callback on. The
    /// override is explicit because the delegate's bool-returning defaults are not
    /// something to inherit by accident (a false here would end the launch).
    /// </summary>
    public override bool FinishedLaunching(UIApplication app, NSDictionary? options) => true;
}

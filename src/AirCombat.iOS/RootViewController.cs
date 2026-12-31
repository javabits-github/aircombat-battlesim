using CoreGraphics;
using UIKit;

namespace AirCombat.iOS;

/// <summary>
/// The single view controller (M2): hosts the cockpit view and locks the app to landscape -
/// the plan's iOS-specific requirement (the cockpit is a landscape instrument; the 1600x900
/// design space letterboxes into whatever landscape rectangle the device offers).
/// </summary>
public sealed class RootViewController : UIViewController
{
    /// <summary>The landscape lock: the app offers landscape-left + landscape-right only
    /// (the mask ANDs with the Info.plist's supported orientations - the SDK's generated
    /// default carries all four, so the lock takes effect from the view controller alone).</summary>
    public override UIInterfaceOrientationMask GetSupportedInterfaceOrientations() =>
        UIInterfaceOrientationMask.LandscapeLeft | UIInterfaceOrientationMask.LandscapeRight;

    public override void LoadView()
    {
        base.LoadView();

        // The cockpit view fills the screen and tracks resizes (the letterbox inside the
        // view re-centers on every draw - no layout code needed here). The initial frame is
        // empty: UIScreen.MainScreen is obsoleted on the iOS 26 SDK, and UIKit sizes the
        // root view to the window's bounds when the root view controller attaches anyway.
        View = new CockpitView(CGRect.Empty)
        {
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
        };
    }
}
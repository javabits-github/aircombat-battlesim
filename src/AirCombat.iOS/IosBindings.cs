using AirCombat.Frontend.Shared;

namespace AirCombat.iOS;

/// <summary>
/// The iOS touch binding (M3): the profile the shared mapper runs on - four bindings, the rest
/// of the action list deliberately unbound. The split is the Windows pump's, ride for ride:
///
/// <para><b>Bound here (the mapper shapes them):</b> the two flight axes (the tilt / on-screen
/// stick slots - shaped for a noisy sensor source: the plan's "dead zones + low-pass
/// smoothing", the shared <see cref="AxisFilter"/>'s fields) and the two holds (the
/// afterburner toggle + the gun trigger - the touch layer's state slots; a hold reads its slot
/// as a bool, the shaping fields ignored).</para>
///
/// <para><b>Unbound on purpose:</b> the roll axis (M3 flies coordinated turns only - the plan's
/// scope), the throttle (the jet flies full power; <see cref="AirCombat.Core.AI.ManualInput"/>'s
/// default, no trim yet), the Fox / cycle / countermeasure presses (the touch layer queues them
/// straight onto the pilot's seam at touch time - the keyboard path's parity, and
/// <c>Pilot.QueueCommand</c> is a no-op on an AI-driven jet), and the app actions (pause /
/// take / release stay the direct touch actions M2 shipped). A mapper finding no binding
/// contributes nothing - the unbound actions are silent, never dropped.</para>
/// </summary>
internal static class IosBindings
{
    /// <summary>
    /// Builds the iOS touch profile (a fresh instance - the mapper's profile is editable, and
    /// a shared preset must never be mutated by one front-end).
    /// </summary>
    public static BindingProfile Create()
    {
        var profile = new BindingProfile { Name = "iOS touch (default)" };

        // The flight axes: full deflection rides the sim's own full-authority constants (the
        // mapper scales to BfmController.MaxTurn / MaxClimb - one source of truth, no forked
        // numbers; the plan's "+/-120 m/s" predates the constants - MaxClimb is 150 - and the
        // gain below is the calibration knob if full tilt feels too hot on device). The dead
        // zone covers the sensor's rest noise; the low-pass (100 ms) takes the edge off the
        // 60 Hz attitude without a felt lag. Both are M3 first guesses - device tuning is the
        // remaining work (docs/ios-cockpit-takeover.md M3).
        const double deadZone = 0.05;
        const double smoothTau = 0.10;

        profile.Set(new InputBinding
        {
            Action = ManualAction.Turn,
            Slot = ControlSlot.LeftStickX,
            DeadZone = deadZone,
            SmoothTau = smoothTau,
        });

        profile.Set(new InputBinding
        {
            Action = ManualAction.Climb,
            Slot = ControlSlot.LeftStickY,
            DeadZone = deadZone,
            SmoothTau = smoothTau,
        });

        // The holds: ButtonA is the afterburner toggle's state, ButtonB the gun trigger's
        // (the touch layer writes both every frame; the mapper reads them as holds).
        profile.Set(new InputBinding { Action = ManualAction.Afterburner, Slot = ControlSlot.ButtonA });
        profile.Set(new InputBinding { Action = ManualAction.FireGun, Slot = ControlSlot.ButtonB });

        return profile;
    }
}

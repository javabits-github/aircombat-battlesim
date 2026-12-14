namespace AirCombat.Frontend.Shared;

/// <summary>
/// The actions a bound control can drive (W2). The shared mapper resolves each
/// <see cref="ControlSlot"/> through a <see cref="BindingProfile"/> to these actions and turns
/// them into the M1 seam's outputs: the flight axes and throttle/afterburner land on a
/// <see cref="AirCombat.Core.AI.ManualInput"/>, the discrete commands on
/// <see cref="AirCombat.Core.AI.ManualCommandKind"/> (queued via <c>Pilot.QueueCommand</c>), and
/// the app actions (pause / take / release) as per-frame edges the front-end applies.
///
/// <para>The action's <i>kind</i> fixes how the mapper reads its slot - an <b>axis</b> action is
/// shaped continuously (center / gain / dead zone / smoothing) and scaled to sim units; a
/// <b>hold</b> action is a bool while its slot is held; a <b>press</b> action fires once on the
/// slot's press edge; a <b>rate</b> action integrates over time. The binding carries the slot +
/// shaping, not the kind.</para>
/// </summary>
public enum ManualAction
{
    // --- Flight axes (analog; shaped + scaled to sim units) -------------------------------------

    /// <summary>Desired yaw rate (rad/s, + = right) - full deflection = <c>BfmController.MaxTurn</c>.</summary>
    Turn,

    /// <summary>Desired climb rate (m/s, + = up) - full deflection = <c>BfmController.MaxClimb</c>.</summary>
    Climb,

    /// <summary>Desired roll rate (rad/s, + = right wing down) - full deflection = <c>BfmController.MaxRoll</c>.</summary>
    Roll,

    /// <summary>
    /// Absolute throttle (0..1) from an analog source (a trigger) - the value IS the power
    /// setting. Mutually exclusive with the <see cref="ThrottleUp"/>/<see cref="ThrottleDown"/>
    /// rate pair in a profile.
    /// </summary>
    ThrottleAxis,

    /// <summary>Throttle trim up - a rate action: holds integrate the throttle up over time.</summary>
    ThrottleUp,

    /// <summary>Throttle trim down - a rate action: holds integrate the throttle down over time.</summary>
    ThrottleDown,

    /// <summary>Afterburner - a hold action: on while its slot is held (rides <see cref="AirCombat.Core.AI.ManualInput.Afterburner"/>).</summary>
    Afterburner,

    // --- Discrete sim commands (press edges, unless noted) --------------------------------------

    /// <summary>
    /// Gun - a <b>hold</b> action, not an edge: while its slot is held the front-end queues one
    /// <see cref="AirCombat.Core.AI.ManualCommandKind.FireGun"/> per tick (the M1 trigger
    /// discipline - a burst is a burst of ticks, metered by the gun's rate accumulator).
    /// </summary>
    FireGun,

    /// <summary>Launch a Fox 1 (IR) - press edge.</summary>
    LaunchIr,

    /// <summary>Launch a Fox 2 (SARH) - press edge.</summary>
    LaunchSarh,

    /// <summary>Launch a Fox 3 (ARH) - press edge.</summary>
    LaunchArh,

    /// <summary>Cycle the target selection - press edge.</summary>
    CycleTarget,

    /// <summary>Deploy countermeasures - press edge.</summary>
    DeployCountermeasures,

    // --- App actions (press edges; the front-end applies them) ----------------------------------

    /// <summary>Pause / resume the battle - press edge.</summary>
    Pause,

    /// <summary>Take the controls (attach this front-end's <see cref="AirCombat.Core.AI.ManualInput"/> to the jet) - press edge.</summary>
    TakeControls,

    /// <summary>Release the controls (hand the jet back to the AI) - press edge.</summary>
    ReleaseControls,
}

/// <summary>Helpers classifying a <see cref="ManualAction"/> by how the mapper reads it.</summary>
public static class ManualActions
{
    /// <summary>Whether the action is a continuously shaped analog axis (turn / climb / roll / throttle axis).</summary>
    public static bool IsAxis(this ManualAction action) =>
        action is ManualAction.Turn or ManualAction.Climb or ManualAction.Roll or ManualAction.ThrottleAxis;

    /// <summary>Whether the action is a hold (gun / afterburner) - a bool while its slot is held.</summary>
    public static bool IsHold(this ManualAction action) =>
        action is ManualAction.FireGun or ManualAction.Afterburner;

    /// <summary>Whether the action is a press edge that queues a discrete sim command.</summary>
    public static bool IsSimCommand(this ManualAction action) =>
        action is ManualAction.LaunchIr or ManualAction.LaunchSarh or ManualAction.LaunchArh
            or ManualAction.CycleTarget or ManualAction.DeployCountermeasures;

    /// <summary>Whether the action is an app-level press edge (pause / take / release).</summary>
    public static bool IsAppAction(this ManualAction action) =>
        action is ManualAction.Pause or ManualAction.TakeControls or ManualAction.ReleaseControls;

    /// <summary>Whether the action is a throttle rate trim (up / down).</summary>
    public static bool IsThrottleRate(this ManualAction action) =>
        action is ManualAction.ThrottleUp or ManualAction.ThrottleDown;
}
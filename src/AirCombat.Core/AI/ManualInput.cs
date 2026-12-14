namespace AirCombat.Core.AI;

/// <summary>
/// The player's flight commands for one manual jet (M1 - the manual-flight seam,
/// <c>frontend-shared-core</c> section M1). The front-end owns a <see cref="ManualInput"/> per
/// player jet and writes it from its controls (stick, throttle, ...) every frame; the sim
/// reads it at the tick boundary and feeds the flight model through the same channels the
/// AI's commands take (<see cref="Pilot.TurnCommand"/> / <see cref="Pilot.ClimbCommand"/> /
/// <see cref="Pilot.RollCommand"/> / throttle / afterburner), so the manual jet flies the
/// identical physics path (weather, terrain, stall, fuel) as an AI jet.
///
/// <para>The values are raw commands in the sim's conventions: <see cref="Turn"/> is the
/// desired yaw rate (rad/s, + = right - the flight model eases the bank and limits the turn
/// itself), <see cref="Climb"/> the desired climb rate (m/s, + = up), <see cref="Roll"/> the
/// desired roll rate (rad/s, + = right wing down, the roll-based maneuver axis), and
/// <see cref="Throttle"/> the power setting 0..1 (clamped on read). Setting the jet's
/// <see cref="Pilot.Manual"/> to an instance takes the controls; setting it back to null
/// releases the jet to the AI. Every value lands in the battle's input log per tick, so a
/// session with a player jet replays from the log (the missing piece the C6 replay format
/// bumped to version 2 for).</para>
/// </summary>
public sealed class ManualInput
{
    /// <summary>Desired yaw rate (rad/s, + = right) - the same channel the AI's turn command rides.</summary>
    public double Turn { get; set; }

    /// <summary>Desired climb rate (m/s, + = up) - the same channel the AI's climb command rides.</summary>
    public double Climb { get; set; }

    /// <summary>Desired roll rate (rad/s, + = right wing down) - the roll axis (barrel rolls, splits).</summary>
    public double Roll { get; set; }

    /// <summary>Power setting 0..1 (clamped on read; defaults to full power, dry).</summary>
    public double Throttle { get; set; } = 1.0;

    /// <summary>Afterburner on/off (the fuel burn rides the flight model, exactly as for an AI jet).</summary>
    public bool Afterburner { get; set; }
}

/// <summary>
/// The player's weapon / countermeasure / selection commands for a manual jet (M1 - the
/// weapon/command seam, <c>frontend-shared-core</c> section M1). <see cref="ManualInput"/> covers
/// flight only; these are the discrete intents the player issues between ticks
/// (<see cref="Pilot.QueueCommand"/>), the sim logs per tick, and the manual pilot path
/// executes at a fixed point of the tick - through the same honest weapon gates the AI's
/// shots use (<see cref="Weapons.WeaponsSystem.TryLaunchMissile"/> /
/// <see cref="Weapons.WeaponsSystem.FireGuns"/> take the sensor contact estimate), so a
/// command outside the envelope simply does not fire. The AI's weapon employment stays
/// silent on a manual jet: no auto-launches, no SEAD / bomb / anti-ship side actions.
/// </summary>
public enum ManualCommandKind
{
    /// <summary>
    /// Fire the gun at the selected contact. Held triggers map to one command per tick the
    /// trigger is held - the gun's rate accumulator meters the rounds (the same path the AI's
    /// gun attack rides), so a burst is a burst of ticks, not of clicks.
    /// </summary>
    FireGun,

    /// <summary>
    /// Launch a Fox 1 - the IR missile - at the selected contact: the first air-to-air IR
    /// type the loadout carries with rounds left (the sim's Fox convention, declared per
    /// missile in its data file: 1 = IR, 2 = SARH, 3 = ARH).
    /// </summary>
    LaunchIr,

    /// <summary>Launch a Fox 2 - the SARH missile - at the selected contact (the first carried one).</summary>
    LaunchSarh,

    /// <summary>Launch a Fox 3 - the ARH missile - at the selected contact (the first carried one).</summary>
    LaunchArh,

    /// <summary>
    /// Cycle the target selection through the jet's contact picture (ascending target id -
    /// the deterministic order the input log replays). With nothing selected, the first
    /// contact is selected; a selection whose track is gone restarts at the first.
    /// </summary>
    CycleTarget,

    /// <summary>
    /// Deploy countermeasures: one burst against the nearest inbound missile on this jet
    /// (the MAW's honest estimate, the type the threat calls for - IR -> flares, radar ->
    /// chaff), the same decoy model as the automatic burst. With no missile inbound (or no
    /// countermeasures left) the command is a no-op.
    /// </summary>
    DeployCountermeasures,
}
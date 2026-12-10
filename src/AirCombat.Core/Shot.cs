using AirCombat.Core.Air;

namespace AirCombat.Core;

/// <summary>
/// The terminal outcome of a weapon shot: how a missile (or gun round) ended.
/// </summary>
public enum ShotOutcome
{
    /// <summary>The proximity fuse / hit gate fired and the damage wounded the target (it survived).</summary>
    Hit,

    /// <summary>The proximity fuse / hit gate fired and the damage destroyed the target.</summary>
    Kill,

    /// <summary>The weapon passed inside the fuse gate but the terminal Pk roll failed.</summary>
    Miss,

    /// <summary>The weapon's range budget / lifetime expired (it never reached the target).</summary>
    Expired,

    /// <summary>The energy model's propellant ran out and the speed fell below the floor.</summary>
    OutOfEnergy,

    /// <summary>The weapon struck the ground.</summary>
    TerrainImpact,

    /// <summary>The weapon left the battle area.</summary>
    LeftArea,
}

/// <summary>
/// A diagnostic record of one weapon shot's terminal resolution — a missile or a gun
/// round, and how it ended. Captures the shot's participants (launcher, target, both
/// factions) and its outcome (the <see cref="ShotOutcome"/> plus the closest approach,
/// for miss-distance analysis) so a battle's weapons performance can be measured:
/// kills per faction (the exchange ratio), Pk per weapon, time-to-kill, and the
/// gate/flyout agreement (the <see cref="GatePredictedHit"/> flag: shots the no-escape
/// fire gate predicted would hit, tallied against how many actually reached the target).
///
/// <para>Diagnostic only: it is recorded by the weapons system at each resolution but
/// never consumed by the simulation logic (and never touches the RNG), so it cannot
/// affect the deterministic battle outcome — the same contract as <see cref="LockLoss"/>.
/// It is the data source of the T3.5 validation harness (<c>Validation/EngagementOutcome</c>),
/// which would otherwise have to parse the display-only event messages.</para>
/// </summary>
public sealed record Shot(
    // Battle time (s) at which the shot resolved.
    double Time,
    // The weapon: the missile type's name (e.g. "AIM-120D") or "gun" for a cannon round.
    string WeaponName,
    // The shooter (aircraft id; a ground unit id for a SAM).
    int LauncherId,
    // The shooter's faction.
    Faction LauncherFaction,
    // The intended target (aircraft or ground unit id), or null if the shot had none.
    int? TargetId,
    // The target's faction, or null if the shot had no target.
    Faction? TargetFaction,
    // How the shot ended.
    ShotOutcome Outcome,
    // Whether a countermeasure decoyed the shot (a decoyed missile coasts off and ends
    // expired / terrain / left-area; the flag keeps the decoy visible in the aggregate).
    bool Decoyed,
    // Whether the shot was launched through the no-escape fire gate (T4.1c): the gate's
    // two-body intercept predicted it would reach the target, so the shot is a data point
    // for the gate/flyout agreement diagnostic. False for force-launched (canary) shots,
    // SAMs (their gate is the simple range/altitude envelope, not the no-escape model),
    // ARMs (no gate), and gun rounds.
    bool GatePredictedHit,
    // Closest approach to the target (m) at resolution, or null if there was no live target.
    double? ClosestApproach,
    // The target the missile was *designated* against at launch (C5) — the designation an
    // anti-radiation seeker may have re-selected mid-flight (TargetId above is the target
    // at resolution, so a mismatch between the two is a re-selection). Null for gun rounds
    // and anything launched without a designation. This is the evidence the dead-weapon
    // guard's overkill exemption reads: a shot whose designated target was destroyed by a
    // sibling weapon before this one resolved was overkill, not a dead flyout (C5:
    // AGM-88E — every shot's battery died to an AGM-88C first, so the E's zero damage is
    // salvo economics, not an unreachable flyout).
    int? LaunchTargetId = null);

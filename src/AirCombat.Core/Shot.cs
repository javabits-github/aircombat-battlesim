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
/// A diagnostic record of one weapon shot's terminal resolution - a missile or a gun
/// round, and how it ended. Captures the shot's participants (launcher, target, both
/// factions) and its outcome (the <see cref="ShotOutcome"/> plus the closest approach,
/// for miss-distance analysis) so a battle's weapons performance can be measured:
/// kills per faction (the exchange ratio), Pk per weapon, time-to-kill, and the
/// gate/flyout agreement (the <see cref="GatePredictedHit"/> flag: shots the no-escape
/// fire gate predicted would hit, tallied against how many actually reached the target).
///
/// <para>Diagnostic only: it is recorded by the weapons system at each resolution but
/// never consumed by the simulation logic (and never touches the RNG), so it cannot
/// affect the deterministic battle outcome - the same contract as <see cref="LockLoss"/>.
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
    // Closest distance the missile got to the target over its whole flight (m): the
    // minimum of the terminal fuze/delivery distance and the per-tick whole-flight
    // tracker. This is not necessarily the fuze distance itself; the exact fuze value is
    // Endgame.MissDistanceAtFuze. Dimensional aircraft use oriented-surface geometry
    // (certified synchronized geometry while rotating); zero-dimension synthetic models retain
    // point-to-point geometry. Null when no target distance was ever measured.
    // See ShotRecorder.RecordShot.
    double? ClosestApproach,
    // The target the missile was *designated* against at launch (C5) - the designation an
    // anti-radiation seeker may have re-selected mid-flight (TargetId above is the target
    // at resolution, so a mismatch between the two is a re-selection). Null for gun rounds
    // and anything launched without a designation. This is the evidence the dead-weapon
    // guard's overkill exemption reads: a shot whose designated target was destroyed by a
    // sibling weapon before this one resolved was overkill, not a dead flyout (C5:
    // AGM-88E - every shot's battery died to an AGM-88C first, so the E's zero damage is
    // salvo economics, not an unreachable flyout).
    int? LaunchTargetId = null,
    // F0 (Track F): the endgame instrumentation - the quantities that explain *why* the
    // shot ended the way it did (see <see cref="Endgame"/>). Null for gun rounds and
    // bombs, which carry no seeker / endgame model.
    Endgame? Endgame = null,
    // The launcher-to-target distance (m) at launch - the engagement range the shot was
    // fired from - or null when it was not recorded (a gun round, or a missile built
    // outside a launch path). Diagnostic only, like the rest of the record.
    double? LaunchRange = null,
    // The structural damage (the target's Integrity delta, 0..1) this hit removed -
    // measured at resolution around the lethality call, so it is what the target
    // actually absorbed: a wound's 0.5-0.9 integrity, or a kill's full remaining
    // integrity (a mission kill - the pilot / flight-controls subsystem loss - destroys
    // the jet through the structural channel too, and records as a Hit carrying the
    // full delta). Never the applied amount's overkill (a finished-off wounded jet
    // carries only its remaining integrity). Null for the outcomes that damaged nothing
    // (a miss, a flyout failure), for gun rounds, and for a bomb whose blast hurt
    // nobody; a bomb that hurt somebody carries the max single-unit damage (the
    // record's "best consequence across the blast" semantics). Diagnostic only, like
    // the rest of the record.
    double? Damage = null);

/// <summary>
/// F0 (Track F): the endgame instrumentation of one guided-missile shot - the quantities
/// captured at resolution that explain *why* the shot ended the way it did. The review's
/// claim about the missile-Pk residual is that it is <b>kinematics, not guidance</b>; this
/// record is the measurement that proves or disproves it, per shot:
///
/// <list type="bullet">
/// <item><see cref="MinDistance"/> - the per-tick closest approach to the target over the
/// whole flight. Dimensional aircraft use oriented-surface geometry (certified synchronized
/// geometry while rotating); zero-dimension synthetic models retain point-to-point
/// geometry. <see cref="Shot.ClosestApproach"/> is the whole-flight minimum including the
/// terminal fuze/delivery value, while <see cref="MissDistanceAtFuze"/> is the synchronized
/// distance the Pk roll was tested against. For outcomes that never fuze, MinDistance is
/// how close the missile ever got (expired, energy-out, left-area, terrain).</item>
/// <item><see cref="TargetPeakG"/> - the target's peak load factor since launch: the
/// defensive effort the terminal Pk scales by (T2.2(c)).</item>
/// <item><see cref="Aspect"/> / <see cref="ClosingSpeed"/> / <see cref="LosRate"/> - the
/// endgame geometry at resolution: the angle between the target's nose and the direction
/// to the missile (0 = the missile is in the target's nose, head-on; π = tail-chase), the
/// closing speed (positive = closing), and the line-of-sight rotation rate. Taken from the
/// <b>true</b> state at resolution - the seeker flies on its own noisy estimate (honest
/// sensing), so the estimate can differ; the true geometry is what the endgame presented.</item>
/// <item><see cref="PkAtFuze"/> - the terminal Pk the roll was tested against (the exact
/// value the fuze block rolled). Fuze outcomes only (<see cref="ShotOutcome.Hit"/>,
/// <see cref="ShotOutcome.Kill"/>, <see cref="ShotOutcome.Miss"/>); null when the missile
/// never closed to the gate.</item>
/// <item><see cref="WentPitbull"/> - whether the missile's guidance had gone inertial (the
/// midcourse datalink picture lost) at resolution: a pitbull missile that expires is a
/// guidance loss, not an energy loss.</item>
/// </list>
///
/// <para>Diagnostic only: captured at resolution by the shot recorder, never consumed by
/// the simulation logic, and never touches the RNG, so it cannot affect the deterministic
/// outcome (the <see cref="Shot"/> contract). A null field is "not measurable" for that
/// shot (e.g. the geometry when no target survived to resolution, <see cref="PkAtFuze"/>
/// when the fuze never fired); the endgame report (<c>Validation/EndgameReport</c>)
/// counts the nulls rather than guessing. Bombs and gun rounds carry no <see cref="Endgame"/>
/// at all (their <see cref="Shot"/> records have none): a bomb is a gravity-delivered area
/// weapon (no seeker, no endgame model) and a gun round's hit model is its own.</para>
/// </summary>
public sealed record Endgame(
    // The closest approach to the target over the flight (m): oriented-surface geometry for
    // dimensional aircraft, legacy point-to-point geometry for synthetic models; null when
    // the target was never alive to approach.
    double? MinDistance,
    // The target's peak load factor since launch (g) - the terminal Pk's defensive term.
    double TargetPeakG,
    // The aspect at resolution (rad): 0 = the missile is in the target's nose (head-on),
    // π = tail-chase. Null when no target resolved at resolution.
    double? Aspect,
    // The closing speed at resolution (m/s), positive when closing; null when no target.
    double? ClosingSpeed,
    // The line-of-sight rotation rate at resolution (rad/s); null when no target.
    double? LosRate,
    // The terminal Pk the fuze roll was tested against; fuze outcomes only.
    double? PkAtFuze,
    // Whether the missile's guidance had gone inertial (pitbull) at resolution.
    bool WentPitbull,
    // The synchronized swept miss distance the terminal Pk roll consumed (m); fuze outcomes
    // only. Kept separate from MinDistance/Shot.ClosestApproach, which are whole-flight
    // minima and can be smaller because of an earlier pass.
    double? MissDistanceAtFuze = null);

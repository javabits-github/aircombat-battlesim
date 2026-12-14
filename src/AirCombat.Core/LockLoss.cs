namespace AirCombat.Core;

/// <summary>
/// A diagnostic record of a midcourse datalink lock loss: the moment a radar-guided
/// missile's launcher picture lost its target and the missile went pitbull. Captures the
/// cause factors (range, stealth, jamming, who else was holding the target, and how stale
/// the last guidance estimate was) so a battle's lock-loss behavior can be analyzed.
///
/// Diagnostic only: it is recorded by the weapons system but never consumed by the
/// simulation logic (and never touches the RNG), so it cannot affect the deterministic
/// battle outcome.
/// </summary>
public sealed record LockLoss(
    // Battle time (s) at which the lock was lost.
    double Time,
    // The missile that went pitbull.
    int MissileId,
    // The missile's name (e.g. "PL-15-0090").
    string MissileName,
    // The missile's launcher (aircraft id or ground unit id).
    int LauncherId,
    // The launcher's display name (callsign or ground unit name).
    string LauncherName,
    // The missile's target.
    int TargetId,
    // The target's callsign.
    string TargetName,
    // True distance from the launcher to the target (m).
    double DistToLauncher,
    // The launcher's weather-adjusted radar range (m).
    double LauncherRadarRange,
    // The target's radar cross-section (m^2).
    double TargetRcs,
    // The launcher's effective radar range after stealth + jamming (m).
    double EffectiveRadarRange,
    // Whether the target was jamming (and in jammer range).
    bool Jammed,
    // Whether the launcher was still alive (false = the launcher was destroyed).
    bool LauncherAlive,
    // Whether the launcher has a tactical data link.
    bool HasDataLink,
    // How many allied air sensors still held a contact on the target.
    int AlliedHolding,
    // Distance from the nearest allied airframe to the target (m).
    double NearestAllyDist,
    // How stale the last guidance estimate was (s): the missile age minus the age at which
    // the estimate was last updated. (At the moment of lock loss this is ~one tick, because
    // the datalink was live until the last tick; the *content* staleness is EstimateError.)
    double EstimateAge,
    // The distance (m) between the last guidance estimate and the target's *true* position.
    // This is the real staleness: the last estimate is a coasted prediction (predicted
    // forward on the last velocity for up to the coast window), so if the target maneuvered
    // the estimate points the wrong way. The pitbull turns toward this (stale) direction, so
    // a larger error means a more wrong intercept - the direct driver of the regression.
    double EstimateError,
    // True distance from the missile to the target (m).
    double MissileDistToTarget,
    // The missile's age (s).
    double MissileAge,
    // The missile's guidance state (Coast or Seek).
    string MissileState);

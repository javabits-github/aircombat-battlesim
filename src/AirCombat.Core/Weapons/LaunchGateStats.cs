namespace AirCombat.Core.Weapons;

/// <summary>
/// Why a missile launch attempt was refused: the first gate in the chain that rejected
/// it. Each gate chain (the pilot's envelope predicate and the weapons-layer fire gate)
/// short-circuits at its first refusal, so a recorded reason <b>is</b> the binding
/// constraint for that attempt's geometry - which is what the tally exists to answer
/// ("why does the battle shoot at 6 km when the catalog says 90?").
///
/// <para>The two layers record disjoint populations per attempt: a geometry-refused
/// attempt is recorded by the pilot's <c>ChooseWeapon</c> and never reaches the weapons
/// layer; an attempt that passes the pilot's envelope is recorded by the weapons layer
/// only if a gate there refuses it (the decision/gate disagreement cases - the
/// weapons-only gates: the 100 m launch floor, the arming-distance floor, ROE/faction,
/// a dead target or launcher). The pilot's launch cooldown is its own record.</para>
/// </summary>
public enum LaunchGateRejection
{
    // --- Target / launcher state (weapons layer) ---
    /// <summary>No target entity behind the contact, or the target is dead.</summary>
    TargetUnavailable,
    /// <summary>The launcher itself is dead.</summary>
    LauncherDead,
    /// <summary>IFF model on: the squadron's rules of engagement do not permit the shot.</summary>
    RoeRefused,
    /// <summary>IFF model off: the target carries the launcher's own faction.</summary>
    FriendlyForce,

    // --- Launcher state / loadout (both layers) ---
    /// <summary>The launcher carries no missile of the type.</summary>
    NotCarried,
    /// <summary>Integrity below the launch-systems threshold: the stores-release systems are dead.</summary>
    SystemsDead,
    /// <summary>The radar subsystem is lost: no radar-guided type (the IR seeker and gun fight on).</summary>
    RadarDead,

    // --- Geometry (both layers; the pilot layer runs first) ---
    /// <summary>Inside the 100 m launch floor: the shot would be a guaranteed dud.</summary>
    TooClose,
    /// <summary>Beyond the type's design launch range (the cheap hard-cap pre-check).</summary>
    LaunchRangeCap,
    /// <summary>Outside the type's launch-aspect limit.</summary>
    Aspect,
    /// <summary>Beyond the aspect-scaled IR seeker lock range (T4.3(b)).</summary>
    IrLockRange,
    /// <summary>Inside the warhead-arming / seeker-acquisition distance (T4.3(b)).</summary>
    MinLaunchRange,
    /// <summary>Coasted or low-quality track below the skill-scaled bar (T3.1c/W2.1b).</summary>
    TrackQuality,
    /// <summary>Outside the two-body no-escape envelope (T2.1(b)/T4.1(b)): the missile would expire short.</summary>
    NoEscape,

    // --- Pilot-layer employment policy ---
    /// <summary>Beyond the pilot's own (weather- and damage-adjusted) radar range hold-fire band.</summary>
    SensorRange,
    /// <summary>Data-link fire-control deconfliction: an ally already has a live long-range missile on the target.</summary>
    AlreadyEngaged,
    /// <summary>The skill-scaled launch cooldown (T2.1c) has not expired.</summary>
    Cooldown,
}

/// <summary>
/// F1 (2026-12-15 TacView diagnosis): observer-only launch-gate telemetry. The tally of
/// every refused launch attempt by the gate that refused it, owned by the
/// <see cref="BattleSimulation"/> and recorded by both gate layers (the pilot's envelope
/// predicate at the firing decision, the weapons-layer fire gate at the release).
///
/// <para><b>Pure side-channel.</b> It reads the gate decisions and nothing else: no sim
/// state, no event-log line, no RNG draw, no ACMI record - the battle fingerprint, the
/// replay, and the golden canaries are untouched by it (and a battle whose every attempt
/// launches records nothing at all). The counts are a deterministic function of the
/// battle (same seed, same tally), and the tally is never an input to any decision.</para>
///
/// <para>Single-threaded like the rest of the sim; no locking. The surface for the
/// terminal summary sorts by count, so dictionary enumeration order never leaks into
/// output (L7).</para>
/// </summary>
public sealed class LaunchGateStats
{
    private readonly Dictionary<LaunchGateRejection, long> _counts = new();

    /// <summary>Record one refused attempt against the gate that refused it.</summary>
    public void Record(LaunchGateRejection reason) =>
        _counts[reason] = _counts.GetValueOrDefault(reason) + 1;

    /// <summary>The tally so far, by reason (read-only; empty until something is recorded).</summary>
    public IReadOnlyDictionary<LaunchGateRejection, long> Counts => _counts;

    /// <summary>Total refused attempts recorded.</summary>
    public long Total => _counts.Values.Sum();
}
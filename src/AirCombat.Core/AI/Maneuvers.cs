using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.AI;

/// <summary>
/// The combat flight maneuvers (CFMs) a pilot can perform. These are the classic
/// air-combat tactics: offensive (attack) maneuvers, defensive (evasion) maneuvers,
/// energy-management maneuvers, and repositioning maneuvers. Each is a *timed profile*
/// of control commands (see <see cref="Maneuvers"/>) rather than a per-type class, so the
/// set is data-driven and easy to extend.
/// </summary>
public enum ManeuverKind
{
    /// <summary>No maneuver (wings level, part throttle).</summary>
    None,

    // --- Offensive (attack) ---
    /// <summary>After a missile launch, spread away to dodge the counter-attack.</summary>
    CombatSpread,
    /// <summary>A rolling guns/missile attack that changes aspect.</summary>
    BarrelRollAttack,
    /// <summary>A guns pass on the high side of the target.</summary>
    HighSideGunsPass,
    /// <summary>Two attackers converge from opposite sides (squadron-level).</summary>
    Sandwich,
    /// <summary>The element splits; each aircraft attacks from a different direction.</summary>
    OffensiveSplit,
    /// <summary>Two attackers converge on the target from opposite flanks.</summary>
    Pincer,

    // --- Defensive (evasion) ---
    /// <summary>Split away from the attacker to break the guns envelope.</summary>
    DefensiveSplit,
    /// <summary>A head-on defense: one breaks, the other flies on, then attacks from behind.</summary>
    ThachWeave,
    /// <summary>A hard break away from the threat.</summary>
    Break,
    /// <summary>A hard pull-up to bleed speed.</summary>
    Pitchback,
    /// <summary>Break away from a guns attacker.</summary>
    GunsDefense,
    /// <summary>A sustained spiral to bleed energy.</summary>
    DefensiveSpiral,
    /// <summary>Repeated hard turns to bleed speed.</summary>
    Scissors,
    /// <summary>Wings-level turns to bleed speed.</summary>
    FlatScissors,
    /// <summary>Turns with a roll to bleed speed.</summary>
    RollingScissors,
    /// <summary>A roll to make an inbound missile overshoot.</summary>
    LagDisplacementRoll,

    // --- Energy management ---
    /// <summary>Dive to convert altitude into speed.</summary>
    LowYoYo,
    /// <summary>Climb to convert speed into altitude.</summary>
    HighYoYo,
    /// <summary>A high yo-yo used to shed speed against a threat.</summary>
    HighYoYoDefense,
    /// <summary>A wings-level dive to extend (gain speed).</summary>
    UnloadedExtension,

    // --- Repositioning ---
    /// <summary>A half loop + half roll: 180° turn while gaining altitude.</summary>
    Immelmann,
    /// <summary>A half loop down + half roll: 180° turn while diving.</summary>
    SplitS,
    /// <summary>A full loop + roll: 180° turn while holding altitude.</summary>
    Wingover,
    /// <summary>A high-G 360° roll.</summary>
    HighGBarrelRoll,
}

/// <summary>
/// How many aircraft a tactic involves. <see cref="Solo"/> tactics are flown by one
/// aircraft with no coordination; <see cref="Element"/> tactics are flown by two or more
/// aircraft of the element, each taking a role (a <c>side</c>), so the element acts as one.
/// The selection logic only offers an <see cref="Element"/> tactic when a live mate is in
/// the right context to fly it.
/// </summary>
public enum ManeuverScope
{
    /// <summary>A single aircraft; no coordination required.</summary>
    Solo,
    /// <summary>Two or more aircraft of the element; coordinated, each takes a role.</summary>
    Element,
}

/// <summary>
/// What a tactic is for. <see cref="Offensive"/> tactics attack; <see cref="Defensive"/>
/// tactics evade; <see cref="Energy"/> tactics manage energy; <see cref="Repositioning"/>
/// tactics reposition a single aircraft; <see cref="Formation"/> tactics shape the element
/// (dig/pinch, cross turn, pump, hook turn).
/// </summary>
public enum ManeuverPurpose
{
    /// <summary>An attack (offense).</summary>
    Offensive,
    /// <summary>An evasion (defense).</summary>
    Defensive,
    /// <summary>Energy management (yo-yos, extension).</summary>
    Energy,
    /// <summary>Repositioning a single aircraft (180° turns, rolls).</summary>
    Repositioning,
    /// <summary>Shaping the element (formation maneuvers).</summary>
    Formation,
}

/// <summary>
/// The control commands a maneuver emits for one tick: the desired yaw rate, climb rate,
/// roll rate, throttle and afterburner state. The pilot writes these to its command
/// outputs and the flight model resolves them against the physical limits.
/// </summary>
public readonly struct ControlCommands
{
    /// <summary>Desired yaw rate (rad/s, + = right).</summary>
    public double Turn { get; init; }
    /// <summary>Desired climb rate (m/s, + = up).</summary>
    public double Climb { get; init; }
    /// <summary>Desired roll rate (rad/s, + = right wing down).</summary>
    public double Roll { get; init; }
    /// <summary>Desired throttle setting (0..1).</summary>
    public double Throttle { get; init; }
    /// <summary>Whether the afterburner should be lit.</summary>
    public bool Afterburner { get; init; }

    /// <summary>No maneuver: wings level, no climb/roll, part throttle.</summary>
    public static ControlCommands None => new() { Throttle = 0.6 };
}

/// <summary>
/// The data-driven combat-maneuver library. Each <see cref="ManeuverKind"/> is a timed
/// profile of control commands: given the current aircraft state, the phase (0..1) through
/// the maneuver's duration, and (for aimed maneuvers) the reference position, it returns
/// the <see cref="ControlCommands"/> to apply this tick.
///
/// The profiles are shaped to produce the classic CFM flight paths within the simplified
/// energy model: loops are climb sine-waves + a heading change, yo-yos are dive/climb
/// energy conversions, rolls use the roll channel, and turns are constant-rate toward or
/// away from the reference. They are honest (they act on the sensor picture the pilot
/// passes in) and deterministic (pure functions of their inputs).
/// </summary>
public static class Maneuvers
{
    /// <summary>Maximum commanded yaw rate (rad/s), matching the pilot's limit.</summary>
    private const double MaxTurn = 2.2;

    /// <summary>How long (s) each maneuver takes.</summary>
    public static double Duration(ManeuverKind kind) => kind switch
    {
        ManeuverKind.CombatSpread => 5.0,
        ManeuverKind.BarrelRollAttack => 4.0,
        ManeuverKind.HighSideGunsPass => 4.0,
        ManeuverKind.Sandwich => 6.0,
        ManeuverKind.OffensiveSplit => 6.0,
        ManeuverKind.Pincer => 6.0,
        ManeuverKind.DefensiveSplit => 4.0,
        ManeuverKind.ThachWeave => 6.0,
        ManeuverKind.Break => 3.0,
        ManeuverKind.Pitchback => 3.0,
        ManeuverKind.GunsDefense => 3.0,
        ManeuverKind.DefensiveSpiral => 8.0,
        ManeuverKind.Scissors => 8.0,
        ManeuverKind.FlatScissors => 5.0,
        ManeuverKind.RollingScissors => 6.0,
        ManeuverKind.LagDisplacementRoll => 3.0,
        ManeuverKind.LowYoYo => 6.0,
        ManeuverKind.HighYoYo => 6.0,
        ManeuverKind.HighYoYoDefense => 6.0,
        ManeuverKind.UnloadedExtension => 5.0,
        ManeuverKind.Immelmann => 6.0,
        ManeuverKind.SplitS => 5.0,
        ManeuverKind.Wingover => 8.0,
        ManeuverKind.HighGBarrelRoll => 3.0,
        _ => 0.0,
    };

    /// <summary>
    /// How many aircraft <paramref name="kind"/> involves. The <see cref="ManeuverScope.Element"/>
    /// tactics (combat spread, sandwich, offensive split, pincer, defensive split, Thach weave)
    /// are flown by two or more aircraft of the element, each taking a role (a <c>side</c>); the
    /// selection logic only offers them when a live mate is in the right context to fly one.
    /// </summary>
    public static ManeuverScope Scope(ManeuverKind kind) => kind switch
    {
        ManeuverKind.CombatSpread => ManeuverScope.Element,
        ManeuverKind.Sandwich => ManeuverScope.Element,
        ManeuverKind.OffensiveSplit => ManeuverScope.Element,
        ManeuverKind.Pincer => ManeuverScope.Element,
        ManeuverKind.DefensiveSplit => ManeuverScope.Element,
        ManeuverKind.ThachWeave => ManeuverScope.Element,
        _ => ManeuverScope.Solo,
    };

    /// <summary>
    /// What <paramref name="kind"/> is for: <see cref="ManeuverPurpose.Offensive"/> (attack),
    /// <see cref="ManeuverPurpose.Defensive"/> (evasion), <see cref="ManeuverPurpose.Energy"/>
    /// (yo-yos/extension), or <see cref="ManeuverPurpose.Repositioning"/> (180° turns/rolls).
    /// </summary>
    public static ManeuverPurpose Purpose(ManeuverKind kind) => kind switch
    {
        ManeuverKind.CombatSpread => ManeuverPurpose.Offensive,
        ManeuverKind.BarrelRollAttack => ManeuverPurpose.Offensive,
        ManeuverKind.HighSideGunsPass => ManeuverPurpose.Offensive,
        ManeuverKind.Sandwich => ManeuverPurpose.Offensive,
        ManeuverKind.OffensiveSplit => ManeuverPurpose.Offensive,
        ManeuverKind.Pincer => ManeuverPurpose.Offensive,
        ManeuverKind.DefensiveSplit => ManeuverPurpose.Defensive,
        ManeuverKind.ThachWeave => ManeuverPurpose.Defensive,
        ManeuverKind.Break => ManeuverPurpose.Defensive,
        ManeuverKind.Pitchback => ManeuverPurpose.Defensive,
        ManeuverKind.GunsDefense => ManeuverPurpose.Defensive,
        ManeuverKind.DefensiveSpiral => ManeuverPurpose.Defensive,
        ManeuverKind.Scissors => ManeuverPurpose.Defensive,
        ManeuverKind.FlatScissors => ManeuverPurpose.Defensive,
        ManeuverKind.RollingScissors => ManeuverPurpose.Defensive,
        ManeuverKind.LagDisplacementRoll => ManeuverPurpose.Defensive,
        ManeuverKind.LowYoYo => ManeuverPurpose.Energy,
        ManeuverKind.HighYoYo => ManeuverPurpose.Energy,
        ManeuverKind.HighYoYoDefense => ManeuverPurpose.Energy,
        ManeuverKind.UnloadedExtension => ManeuverPurpose.Energy,
        ManeuverKind.Immelmann => ManeuverPurpose.Repositioning,
        ManeuverKind.SplitS => ManeuverPurpose.Repositioning,
        ManeuverKind.Wingover => ManeuverPurpose.Repositioning,
        ManeuverKind.HighGBarrelRoll => ManeuverPurpose.Repositioning,
        _ => ManeuverPurpose.Repositioning,
    };

    /// <summary>
    /// Compute the control commands for <paramref name="kind"/> at the given
    /// <paramref name="phase"/> (0..1) through its duration.
    /// <paramref name="reference"/> is the target (offensive) or threat (defensive)
    /// position, used to aim the turn; pass null for self-contained maneuvers.
    /// <paramref name="side"/> selects the role in an element tactic: sandwich +1 high /
    /// -1 low; combat spread / defensive split +1 / -1 break direction; Thach weave +1
    /// breaker / -1 straight; pincer +1 right flank / -1 left flank; offensive split +1
    /// front / -1 flank. 0 means no role (the maneuver flies its solo shape).
    /// </summary>
    public static ControlCommands Commands(ManeuverKind kind, Aircraft a, double phase, Vec3? reference, int side = 0)
        => kind switch
        {
            ManeuverKind.CombatSpread => CombatSpread(a, phase, reference, side),
            ManeuverKind.BarrelRollAttack => BarrelRollAttack(a, phase, reference),
            ManeuverKind.HighSideGunsPass => HighSideGunsPass(a, phase, reference),
            ManeuverKind.Sandwich => Sandwich(a, phase, reference, side),
            ManeuverKind.OffensiveSplit => OffensiveSplit(a, phase, reference, side),
            ManeuverKind.Pincer => Pincer(a, phase, reference, side),
            ManeuverKind.DefensiveSplit => DefensiveSplit(a, phase, reference, side),
            ManeuverKind.ThachWeave => ThachWeave(a, phase, reference, side),
            ManeuverKind.Break => Break(a, phase, reference),
            ManeuverKind.Pitchback => Pitchback(a, phase),
            ManeuverKind.GunsDefense => GunsDefense(a, phase, reference),
            ManeuverKind.DefensiveSpiral => DefensiveSpiral(a, phase, reference),
            ManeuverKind.Scissors => Scissors(a, phase, reference),
            ManeuverKind.FlatScissors => FlatScissors(a, phase, reference),
            ManeuverKind.RollingScissors => RollingScissors(a, phase, reference),
            ManeuverKind.LagDisplacementRoll => LagDisplacementRoll(a, phase, reference),
            ManeuverKind.LowYoYo => LowYoYo(a, phase),
            ManeuverKind.HighYoYo => HighYoYo(a, phase),
            ManeuverKind.HighYoYoDefense => HighYoYo(a, phase),
            ManeuverKind.UnloadedExtension => UnloadedExtension(a, phase),
            ManeuverKind.Immelmann => Immelmann(a, phase, reference),
            ManeuverKind.SplitS => SplitS(a, phase, reference),
            ManeuverKind.Wingover => Wingover(a, phase, reference),
            ManeuverKind.HighGBarrelRoll => HighGBarrelRoll(a, phase, reference),
            _ => ControlCommands.None,
        };

    // --- Offensive ---------------------------------------------------------------

    /// <summary>
    /// After a launch, spread away from the target to dodge its counter-attack. With a
    /// <paramref name="side"/> the element breaks in opposite directions (leader +1 right,
    /// wingman -1 left) so the mates separate instead of presenting one combined track;
    /// with no side a lone aircraft breaks away from the target as before.
    /// </summary>
    private static ControlCommands CombatSpread(Aircraft a, double phase, Vec3? reference, int side)
    {
        var t = Duration(ManeuverKind.CombatSpread);
        var dir = side == 0 ? TurnDir(a, reference, toward: false) : (double)side;
        var turn = dir * TurnRateFor(Math.PI * 0.5, t);
        return new() { Turn = turn, Climb = 50, Throttle = 1.0, Afterburner = true };
    }

    /// <summary>A rolling attack: a 360° roll while driving at the target changes aspect.</summary>
    private static ControlCommands BarrelRollAttack(Aircraft a, double phase, Vec3? reference)
    {
        var t = Duration(ManeuverKind.BarrelRollAttack);
        var turn = TurnDir(a, reference, toward: true) * TurnRateFor(Math.PI * 0.25, t);
        var roll = TurnDir(a, reference, toward: true) * (2 * Math.PI / t);
        return new() { Turn = turn, Roll = roll, Throttle = 1.0, Afterburner = true };
    }

    /// <summary>A guns pass on the high side of the target: drive at it while climbing.</summary>
    private static ControlCommands HighSideGunsPass(Aircraft a, double phase, Vec3? reference)
    {
        var t = Duration(ManeuverKind.HighSideGunsPass);
        var turn = TurnDir(a, reference, toward: true) * TurnRateFor(Math.PI * 0.5, t);
        return new() { Turn = turn, Climb = 80, Throttle = 1.0, Afterburner = true };
    }

    /// <summary>
    /// A sandwich: two attackers converge on the target from opposite sides (one high, one
    /// low) so the defender cannot cover both. <paramref name="side"/> selects this
    /// aircraft's side (+1 high / -1 low); the squadron assigns opposite sides.
    /// </summary>
    private static ControlCommands Sandwich(Aircraft a, double phase, Vec3? reference, int side)
    {
        var t = Duration(ManeuverKind.Sandwich);
        var turn = TurnDir(a, reference, toward: true) * TurnRateFor(Math.PI * 0.5, t);
        var climb = (side >= 0 ? 1 : -1) * 100;
        return new() { Turn = turn, Climb = climb, Throttle = 1.0, Afterburner = true };
    }

    /// <summary>
    /// An offensive split: the element splits and each aircraft attacks from a different
    /// direction. Phase 1: the front (side +1) drives at the target while the flank
    /// (side -1) swings wide; phase 2: both converge on the target from their different
    /// approaches, so the defender cannot cover both.
    /// </summary>
    private static ControlCommands OffensiveSplit(Aircraft a, double phase, Vec3? reference, int side)
    {
        var t = Duration(ManeuverKind.OffensiveSplit);
        // The flank swings wide only in the first half; then both drive at the target.
        var toward = !(phase < 0.5 && side < 0);
        var turn = TurnDir(a, reference, toward) * TurnRateFor(Math.PI * 0.5, t);
        return new() { Turn = turn, Climb = 50, Throttle = 1.0, Afterburner = true };
    }

    /// <summary>
    /// A pincer: two attackers converge on the target from opposite flanks. Phase 1: each
    /// swings out to its own flank (side +1 right, side -1 left); phase 2: both converge
    /// on the target, trapping it between them.
    /// </summary>
    private static ControlCommands Pincer(Aircraft a, double phase, Vec3? reference, int side)
    {
        var t = Duration(ManeuverKind.Pincer);
        // Phase 1: swing out to this aircraft's flank (right for +1, left for -1);
        // phase 2: converge on the target from the flanks.
        var turn = phase < 0.5
            ? (side >= 0 ? 1.0 : -1.0) * MaxTurn
            : TurnDir(a, reference, toward: true) * TurnRateFor(Math.PI * 0.5, t);
        return new() { Turn = turn, Climb = 0, Throttle = 1.0, Afterburner = true };
    }

    // --- Defensive ---------------------------------------------------------------

    /// <summary>
    /// Split away from the attacker to break its guns envelope. With a
    /// <paramref name="side"/> the element splits in opposite directions (one +1, one -1)
    /// so the two aircraft separate and the attacker cannot cover both; with no side a lone
    /// aircraft splits away from the attacker as before.
    /// </summary>
    private static ControlCommands DefensiveSplit(Aircraft a, double phase, Vec3? reference, int side)
    {
        var t = Duration(ManeuverKind.DefensiveSplit);
        var dir = side == 0 ? TurnDir(a, reference, toward: false) : (double)side;
        var turn = dir * TurnRateFor(Math.PI * 0.7, t);
        return new() { Turn = turn, Climb = -100, Throttle = 1.0, Afterburner = true };
    }

    /// <summary>
    /// A Thach weave: a head-on defense flown by two aircraft. Phase 1: the breaker
    /// (side +1) breaks hard away from the attacker and climbs while the straight
    /// (side -1) flies on to draw the attacker's pursuit. Phase 2: the straight turns and
    /// attacks the attacker from behind while the breaker levels out to rejoin.
    /// </summary>
    private static ControlCommands ThachWeave(Aircraft a, double phase, Vec3? reference, int side)
    {
        var isBreaker = side > 0;
        var phase1 = phase < 0.5;
        // Phase 1: the breaker (side +1) breaks hard away and climbs; the straight
        // (side -1) flies on at full power to draw the attacker. Phase 2: the straight
        // turns and attacks from behind; the breaker levels out (part power) to rejoin.
        var breaking = phase1 && isBreaker;
        var attacking = !phase1 && !isBreaker;
        var levelingOut = !phase1 && isBreaker;
        var turn = breaking ? TurnDir(a, reference, toward: false) * MaxTurn
                   : attacking ? TurnDir(a, reference, toward: true) * MaxTurn
                   : 0;
        var climb = breaking ? 100 : 0;
        var afterburner = !levelingOut;
        return new() { Turn = turn, Climb = climb, Throttle = afterburner ? 1.0 : 0.6, Afterburner = afterburner };
    }

    /// <summary>A hard break away from the threat.</summary>
    private static ControlCommands Break(Aircraft a, double phase, Vec3? reference)
    {
        var t = Duration(ManeuverKind.Break);
        var turn = TurnDir(a, reference, toward: false) * MaxTurn;
        var climb = a.Altitude > 3_000 ? -80 : 80;
        return new() { Turn = turn, Climb = climb, Throttle = 1.0, Afterburner = true };
    }

    /// <summary>A hard pull-up to bleed speed (self-contained: no reference needed).</summary>
    private static ControlCommands Pitchback(Aircraft a, double phase)
    {
        // A sharp pull-up, then level out: the climb peaks mid-maneuver.
        var climb = 150 * Math.Sin(Math.PI * phase);
        return new() { Turn = 0, Climb = climb, Throttle = 0.4, Afterburner = false };
    }

    /// <summary>Break away from a guns attacker and climb out of its envelope.</summary>
    private static ControlCommands GunsDefense(Aircraft a, double phase, Vec3? reference)
    {
        var t = Duration(ManeuverKind.GunsDefense);
        var turn = TurnDir(a, reference, toward: false) * MaxTurn;
        return new() { Turn = turn, Climb = 100, Throttle = 1.0, Afterburner = true };
    }

    /// <summary>A sustained spiral to bleed energy and shed a pursuing threat.</summary>
    private static ControlCommands DefensiveSpiral(Aircraft a, double phase, Vec3? reference)
    {
        var turn = TurnDir(a, reference, toward: false) * MaxTurn;
        return new() { Turn = turn, Climb = -60, Throttle = 0.5, Afterburner = false };
    }

    /// <summary>Repeated hard turns to bleed speed and dump a threat.</summary>
    private static ControlCommands Scissors(Aircraft a, double phase, Vec3? reference)
    {
        // Alternate the turn direction each half to trace a series of S-turns.
        var dir = phase < 0.5 ? 1 : -1;
        var turn = TurnDir(a, reference, toward: false) * dir * MaxTurn;
        return new() { Turn = turn, Climb = -50, Throttle = 0.5, Afterburner = false };
    }

    /// <summary>Wings-level turns to bleed speed without losing altitude.</summary>
    private static ControlCommands FlatScissors(Aircraft a, double phase, Vec3? reference)
    {
        var dir = phase < 0.5 ? 1 : -1;
        var turn = TurnDir(a, reference, toward: false) * dir * MaxTurn;
        return new() { Turn = turn, Climb = 0, Throttle = 0.5, Afterburner = false };
    }

    /// <summary>Turns combined with a roll to bleed speed and change aspect.</summary>
    private static ControlCommands RollingScissors(Aircraft a, double phase, Vec3? reference)
    {
        var t = Duration(ManeuverKind.RollingScissors);
        var dir = phase < 0.5 ? 1 : -1;
        var turn = TurnDir(a, reference, toward: false) * dir * MaxTurn;
        var roll = dir * (2 * Math.PI / t);
        return new() { Turn = turn, Climb = -50, Roll = roll, Throttle = 0.5, Afterburner = false };
    }

    /// <summary>
    /// A roll to displace the inbound missile's lag geometry so it overshoots. The roll
    /// (not a turn) is the key: it changes the aircraft's orientation relative to the
    /// missile's flight path without a large heading change.
    /// </summary>
    private static ControlCommands LagDisplacementRoll(Aircraft a, double phase, Vec3? reference)
    {
        var t = Duration(ManeuverKind.LagDisplacementRoll);
        var roll = TurnDir(a, reference, toward: false) * (2 * Math.PI / t);
        return new() { Turn = 0, Climb = 0, Roll = roll, Throttle = 1.0, Afterburner = true };
    }

    // --- Energy management -------------------------------------------------------

    /// <summary>Dive to convert altitude into speed, then pull out.</summary>
    private static ControlCommands LowYoYo(Aircraft a, double phase)
    {
        // Dive hard for the first half (gain speed), pull up for the second (use it).
        var climb = phase < 0.5 ? -150 : 150;
        return new() { Turn = 0, Climb = climb, Throttle = 1.0, Afterburner = phase < 0.5 };
    }

    /// <summary>Climb to convert speed into altitude, then dive back down.</summary>
    private static ControlCommands HighYoYo(Aircraft a, double phase)
    {
        var climb = phase < 0.5 ? 150 : -150;
        return new() { Turn = 0, Climb = climb, Throttle = phase < 0.5 ? 0.5 : 1.0, Afterburner = false };
    }

    /// <summary>A wings-level dive to extend: gain speed without turning.</summary>
    private static ControlCommands UnloadedExtension(Aircraft a, double phase)
    {
        return new() { Turn = 0, Climb = -150, Throttle = 1.0, Afterburner = true };
    }

    // --- Repositioning -----------------------------------------------------------

    /// <summary>A half loop + half roll: a 180° turn while gaining altitude.</summary>
    private static ControlCommands Immelmann(Aircraft a, double phase, Vec3? reference)
    {
        var t = Duration(ManeuverKind.Immelmann);
        var dir = TurnDir(a, reference, toward: true);
        var climb = 150 * Math.Sin(Math.PI * phase);          // up and over (half loop)
        var turn = dir * TurnRateFor(Math.PI, t);             // 180° heading change
        var roll = dir * (Math.PI / t);                       // half roll to upright
        return new() { Turn = turn, Climb = climb, Roll = roll, Throttle = 1.0, Afterburner = true };
    }

    /// <summary>A half loop down + half roll: a 180° turn while diving (a fast break).</summary>
    private static ControlCommands SplitS(Aircraft a, double phase, Vec3? reference)
    {
        var t = Duration(ManeuverKind.SplitS);
        var dir = TurnDir(a, reference, toward: false);
        var climb = -150 * Math.Sin(Math.PI * phase);         // dive (half loop down)
        var turn = dir * TurnRateFor(Math.PI, t);             // 180° heading change
        var roll = dir * (Math.PI / t);                       // half roll
        return new() { Turn = turn, Climb = climb, Roll = roll, Throttle = 1.0, Afterburner = true };
    }

    /// <summary>A full loop + roll: a 180° turn while holding altitude.</summary>
    private static ControlCommands Wingover(Aircraft a, double phase, Vec3? reference)
    {
        var t = Duration(ManeuverKind.Wingover);
        var dir = TurnDir(a, reference, toward: true);
        var climb = 150 * Math.Sin(2 * Math.PI * phase);      // up and over (full loop)
        var turn = dir * TurnRateFor(2 * Math.PI, t);         // 360° → net 180° after the roll
        var roll = dir * (2 * Math.PI / t);                   // full roll to upright
        return new() { Turn = turn, Climb = climb, Roll = roll, Throttle = 1.0, Afterburner = true };
    }

    /// <summary>A high-G 360° roll: a fast rolling reposition.</summary>
    private static ControlCommands HighGBarrelRoll(Aircraft a, double phase, Vec3? reference)
    {
        var t = Duration(ManeuverKind.HighGBarrelRoll);
        var dir = TurnDir(a, reference, toward: true);
        var roll = dir * (2 * Math.PI / t);
        return new() { Turn = dir * TurnRateFor(Math.PI * 0.25, t), Roll = roll, Throttle = 1.0, Afterburner = true };
    }

    // --- Helpers -----------------------------------------------------------------

    /// <summary>
    /// The signed direction (+1 / -1) to turn so as to face <paramref name="toward"/> the
    /// reference: +1 turns right, -1 left. With no reference, defaults to right.
    /// </summary>
    private static double TurnDir(Aircraft a, Vec3? reference, bool toward)
    {
        if (reference == null) return 1.0;
        var toRef = Vec3.HeadingOf(reference.Value - a.Pos);
        var aspect = MathUtil.WrapAngle(toRef - a.Heading);
        var dir = aspect >= 0 ? 1.0 : -1.0;
        return toward ? dir : -dir;
    }

    /// <summary>
    /// A constant commanded yaw rate that achieves a total heading change of
    /// <paramref name="totalTurn"/> (rad) over <paramref name="duration"/> (s), clamped to
    /// the G-limited maximum.
    /// </summary>
    private static double TurnRateFor(double totalTurn, double duration) =>
        MathUtil.Clamp(totalTurn / Math.Max(0.1, duration), -MaxTurn, MaxTurn);
}

namespace AirCombat.Core.AI;

/// <summary>
/// The combat flight maneuvers (CFMs) a pilot can perform: the classic air-combat tactics
/// - offensive (attack), defensive (evasion), energy-management, and repositioning. Each
/// is a named CFM - the label for events and TacView - plus metadata in
/// <see cref="Maneuvers"/>; the closed-loop BFM (<see cref="BfmController"/>) computes its
/// commands from the live engagement geometry/energy. They are data (an enum value), not
/// per-type classes, so the set is easy to extend.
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
    /// <summary>Fly perpendicular to an inbound radar missile's line of sight (T4.3(d)).</summary>
    Notch,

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
/// roll rate, throttle and afterburner state. The <see cref="BfmController"/> computes
/// these from the live engagement and the pilot writes them to its command outputs, which
/// the flight model resolves against the physical limits.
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
/// The combat-maneuver metadata. Each <see cref="ManeuverKind"/> is a named CFM - the
/// label for events and TacView - with a <see cref="Scope"/> (solo vs element tactic), a
/// <see cref="Purpose"/> (offensive / defensive / energy / repositioning), and a
/// <see cref="Duration"/>. The closed-loop BFM (<see cref="BfmController"/>) computes each
/// maneuver's actual commands from the live engagement geometry/energy and ends it on its
/// exit condition, so the old fixed-duration profiles are retired: the duration survives
/// as the historical profile time — the launch-filter gate's phase timing via
/// <see cref="DefenderProfile.BreakDuration"/> / <see cref="DefenderProfile.NotchDuration"/>
/// — while the live pilot's upper bound is <see cref="BfmController.CommitBackstop"/>.
/// There is no per-maneuver class; a new maneuver is a new <see cref="ManeuverKind"/> plus
/// a guidance law in the controller.
/// </summary>
public static class Maneuvers
{
    /// <summary>
    /// The historical profile time (s) for a maneuver: kept pinned because
    /// <see cref="DefenderProfile"/> uses the break/notch values as the launch-filter
    /// gate's phase timings. The live pilot/gallery uses
    /// <see cref="BfmController.CommitBackstop"/> as its upper bound so the closed-loop
    /// exit condition — not a short clock — terminates the maneuver.
    /// </summary>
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
        // The notch is a *hold* (the beam is flown until the missile's seeker goes cold),
        // not a discrete evasive action like the break: the classic anti-radar-missile
        // maneuver runs for as long as the threat lives, so its safety cap is longer than
        // the break's - but bounded (the MAW band and the missile's own energy end it).
        // A representative value between the break (3 s) and the defensive spiral (8 s);
        // the live loop re-selects it after the cap while the missile lives, so the total
        // hold can exceed it.
        ManeuverKind.Notch => 6.0,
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
        ManeuverKind.Notch => ManeuverPurpose.Defensive,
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
    /// Whether <paramref name="kind"/> is a <i>sustained-G turn commit</i> - a maneuver
    /// whose guidance law holds a saturated (<see cref="BfmController.MaxTurn"/>) turn for
    /// seconds at a time: the scissors family (scissors / rolling / flat / the defensive
    /// spiral) and the 180-degree reposition family (Immelmann / Split-S / Wingover - a
    /// hard turn plus climb/dive plus roll, full power). At combat energy these ride the
    /// airframe's instantaneous-turn ceiling (the G-LOC probe: the over-threshold load),
    /// i.e. the sustained load can black the pilot out - which is exactly what the P6
    /// maneuver gate refuses to start while exposure is elevated.
    ///
    /// <para>The set is the sustained commits, not every hard maneuver: the short pulls
    /// (the break, the guns defense, the lag-displacement roll, the high-G barrel roll -
    /// the missile/guns defense reflexes, 3 s caps) are not in it (a single short pull
    /// cannot accumulate the 5 s blackout exposure on its own, and they are the deliberate
    /// aggressive responses the plan leaves alone - principle 4); the disengagement
    /// spreads (combat spread, defensive split) are BreakAway roles that end on their
    /// exits; the Thach weave is a role hybrid (the breaker's leg is a break, the
    /// straighter's leg a proportional aim); the energy trades (the yo-yos, the pitchback,
    /// the unloaded extension) are wings-level (Turn = 0); and the notch holds wings
    /// straight through the beam. The gate reads this set at the start decision only -
    /// the BFM layer's minimums and exit rules are untouched.</para>
    /// </summary>
    public static bool SustainedTurn(ManeuverKind kind) => kind switch
    {
        ManeuverKind.Scissors or ManeuverKind.RollingScissors or ManeuverKind.FlatScissors
            or ManeuverKind.DefensiveSpiral
            or ManeuverKind.Immelmann or ManeuverKind.SplitS or ManeuverKind.Wingover => true,
        _ => false,
    };
}

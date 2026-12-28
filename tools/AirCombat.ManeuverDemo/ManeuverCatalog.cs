using AirCombat.Core.AI;

namespace AirCombat.ManeuverDemo;

/// <summary>
/// Where the reference bandit sits at a maneuver's entry, relative to own nose:
/// <see cref="Ahead"/> (forward of the beam - the offensive aim and the split-S
/// geometry), <see cref="Astern"/> (in our rear hemisphere - the defensive trigger band,
/// the tail-chase picture, and the toward-reposition geometry), and <see cref="AsternFar"/>
/// (the energy family's context reference, far enough that the high yo-yo's closing-range
/// trigger clause stays out of the way). Every placement carries an off-axis offset
/// (<see cref="EntrySpec.OffsetDeg"/>): a reference exactly on the nose/tail axis sits on
/// the aspect's sign branch, where the direction-picking laws chatter (see the parameter
/// doc).
/// </summary>
internal enum ReferencePlacement
{
    /// <summary>Forward of the beam, <see cref="EntrySpec.Range"/> meters out,
    /// <see cref="EntrySpec.OffsetDeg"/> degrees off the nose (+ = right).</summary>
    Ahead,
    /// <summary>Aft of the beam, <see cref="EntrySpec.Range"/> meters out,
    /// <see cref="EntrySpec.OffsetDeg"/> degrees off dead astern (+ = clockwise from the
    /// tail; negative = the threat sits on the right-rear quarter, which is where the
    /// away-turning laws keep their cut geometry).</summary>
    Astern,
    /// <summary>Astern, far out (the energy family's 4 km context reference),
    /// <see cref="EntrySpec.OffsetDeg"/> degrees off dead astern.</summary>
    AsternFar,
}

/// <summary>
/// One maneuver's designed entry state: the entry airspeed and the reference bandit's
/// placement/velocity, plus the element <c>side</c> and the defensive-trigger flag the
/// flight loop feeds to the laws. The whole point of the gallery is that every law flies
/// its intended shape, so every kind gets an entry chosen for the geometry its law reads
/// (the aim laws need a target inside the solution ahead; the defensive laws need a
/// threat inside the rear-hemisphere trigger band; the energy laws need the right side of
/// their trigger lines; the reposition laws need the reference paired with their
/// toward/away flag, off the aspect's sign branches).
/// </summary>
/// <param name="Speed">Entry airspeed (m/s), wings level.</param>
/// <param name="Ref">Where the reference sits at entry.</param>
/// <param name="Range">Reference range at entry (m).</param>
/// <param name="OffsetDeg">Off-nose angle for <see cref="ReferencePlacement.Ahead"/>, and
/// off-dead-aft angle for the astern placements (deg, + = clockwise). Every reference sits
/// this much off its axis - never exactly on it: the laws pick turn direction from
/// <c>sign(Aspect)</c>, and a reference exactly dead ahead/astern leaves that sign
/// ambiguous, so it chatters every tick and the maneuver's bank oscillates instead of
/// turning. A real target is never exactly on the axis.</param>
/// <param name="RefSpeedDelta">The reference's speed minus own's (m/s; negative = slower - the closing target).</param>
/// <param name="Side">The element role side fed to <see cref="BfmController.Commands"/> (solo tactics: 0).</param>
/// <param name="Defense">Marks a maneuver started by the defensive trigger (the scissors family reads it in <see cref="BfmController.ShouldExit"/>).</param>
internal readonly record struct EntrySpec(
    double Speed,
    ReferencePlacement Ref,
    double Range,
    double OffsetDeg,
    double RefSpeedDelta,
    int Side,
    bool Defense);

/// <summary>
/// The wingman's formation placement and role for an element tactic: where the wing joins
/// relative to the leader at the segment's entry, and the role the wing's complementary
/// side gives it in the tactic's story (the report's label). <see cref="ManeuverCatalog.Wingman"/>
/// returns null for the solo tactics.
/// </summary>
/// <param name="Back">Meters astern of the leader (along the leader's carried heading).</param>
/// <param name="Lateral">Meters to the right of the leader's track (+ = right, - = left;
/// zero = the wing joins directly astern, in trail).</param>
/// <param name="Role">The wing's role label for the report ("left break", "straighter",
/// "low", "second attacker") - the half of the element tactic the wing flies.</param>
internal readonly record struct WingmanSpec(double Back, double Lateral, string Role);

/// <summary>
/// The maneuver catalog: every <see cref="ManeuverKind"/> except <see cref="ManeuverKind.None"/>,
/// in enum order (the catalog's own purpose grouping: offensive, defensive, energy,
/// repositioning), each with its designed entry. The element-scoped tactics are flown as
/// two ships: the leader in its designed role (<see cref="EntrySpec.Side"/>) and a wingman
/// in the complementary side (<see cref="Wingman"/>), each jet flying the law its side
/// selects against the same reference bandit.
/// </summary>
internal static class ManeuverCatalog
{
    /// <summary>
    /// Every maneuver kind in gallery order (the enum's declaration order, minus
    /// <see cref="ManeuverKind.None"/>). A kind added to the enum without an entry here
    /// fails the run loudly (<see cref="Entry"/> throws) - the gallery never silently
    /// skips a maneuver.
    /// </summary>
    public static IReadOnlyList<ManeuverKind> Order { get; } =
        [.. Enum.GetValues<ManeuverKind>().Where(k => k != ManeuverKind.None)];

    /// <summary>The designed entry for <paramref name="kind"/> (throws for an uncataloged kind).</summary>
    public static EntrySpec Entry(ManeuverKind kind) => kind switch
    {
        // --- Offensive: the aim laws drive at a target inside the solution ahead ---
        // A 10°-off-nose target 800 m out, 150 m/s slower (a ~148 m/s close): the aim
        // error (~20° + ~10° lead) stays inside the 0.5-rad solution tolerance, so the
        // pass is flown through (the range exit) instead of the solution clause firing.
        // 300 m/s (subsonic at 8 km) keeps the climb biases (the sandwich's high/low
        // separation, the high side's +80) inside the excess-power authority.
        ManeuverKind.HighSideGunsPass or ManeuverKind.BarrelRollAttack
            or ManeuverKind.Sandwich or ManeuverKind.OffensiveSplit or ManeuverKind.Pincer =>
            new(300, ReferencePlacement.Ahead, 800, 10, -150,
                (kind == ManeuverKind.HighSideGunsPass || kind == ManeuverKind.BarrelRollAttack) ? 0 : 1, false),

        // --- Element tactics flown solo (leader role, side +1): the break laws ---
        // Combat spread and the defensive split turn on the assigned side (their turn
        // direction is the side, not the geometry - no aspect chatter is possible): the
        // threat sits 2 km astern, co-moving, the frozen tail-chase they break away from.
        ManeuverKind.CombatSpread or ManeuverKind.DefensiveSplit =>
            new(420, ReferencePlacement.Astern, 2_000, 3, 0, 1, false),

        // The Thach weave's +1 selects the breaker's leg; the leg's turn direction is the
        // geometry's (away from the threat), so the threat sits in the quarter whose cut
        // the 6 s cap's turn cannot reach: 115° off the nose (astern-right, 65° off the
        // tail) - the ±180° aspect cut sits 65° of turn out, beyond the ~48° the cap
        // allows (why not dead astern: breaking from an astern threat sweeps the aspect
        // across the cut within a few degrees - the direction chatters and the jet
        // oscillates against its own tail; the cut geometry is the defensive turns').
        ManeuverKind.ThachWeave =>
            new(420, ReferencePlacement.Astern, 2_000, -65, 0, 1, false),

        // --- Defensive turns: the threat in the quarter, co-moving ---
        // The break and the guns defense fly the same BreakAway law at full power (the
        // emergency channel: it never idles); the scissors family (part power, the bleed
        // is the point) and the defensive spiral trade energy for angle inside the
        // trigger band.
        //
        // The threat's bearing is the cut geometry (why it is not dead astern): these laws
        // pick their turn direction from sign(Aspect), and breaking away from an astern
        // threat sweeps the aspect across the ±180° cut within a few degrees of turn -
        // the direction chatters, the bank oscillates, and the maneuver stalls. The entry
        // puts the threat in the quarter whose cut sits beyond what the cap's turn reaches:
        // the break/guns defense (3 s, ~25° of turn) fly a 130°-off-nose threat (the cut
        // 50° out); the scissors family (5-8 s) fly a 105° threat (the cut 75° out - and
        // 105° keeps the AngleOff above the DefenseTrigger's 99° line, so the trigger-loss
        // exit never ends a scissors at the 1 s minimum).
        //
        // The scissors entry is energy-rich (560 m/s, the high yo-yo family's line) for a
        // measured reason: the part-power scissors bleeds ~9-17 m/s per second in the
        // saturated turn, and the flight model's instantaneous-turn unlock (v >
        // 0.6*MaxSpeed = 408 m/s) is what holds the 85.6° bank limit against the ~8°
        // sustained limit. From 420 m/s the bleed crosses that line in ~1.4 s and the
        // turn collapses to a glide (measured); from 560 the trade stays alive for the
        // whole cap, and the pair-separating exit (the range opening past 3 km - the
        // resolution ShouldExit's own doc names for a solo scissors) ends it with the
        // turn still flying, well before the cut geometry could matter.
        ManeuverKind.Break or ManeuverKind.GunsDefense =>
            new(420, ReferencePlacement.Astern, 2_000, -50, 0, 0, false),
        ManeuverKind.Scissors or ManeuverKind.FlatScissors or ManeuverKind.RollingScissors
            or ManeuverKind.DefensiveSpiral =>
            new(560, ReferencePlacement.Astern, 2_500, -75, 0, 0, true),

        // The lag-displacement roll: the pursuer's reference astern, the law rolls its
        // 360° in ~3.1 s - the 3 s cap bounds it just short, which is the designed exit
        // (the roll is the move; the clock ends it).
        ManeuverKind.LagDisplacementRoll =>
            new(400, ReferencePlacement.Astern, 2_500, 3, 0, 0, false),

        // The notch: an *inbound* reference - the radar missile ahead of the beam. An
        // astern reference would already be past the beam, so the law would hold wings
        // straight from tick one and the gallery would show nothing; flown against a
        // 20°-off-nose inbound, the notch turns to the perpendicular, holds it, and lets
        // the reference fall astern (the aspect swing is the payoff the exit reads).
        ManeuverKind.Notch =>
            new(400, ReferencePlacement.Ahead, 3_000, 20, 0, 0, false),

        // The pitchback: the shed family's fast entry (above the 0.7*MaxSpeed exit line
        // at 476 m/s), 3 s cap - the bleed it shows is the law's scaled climb against the
        // flight model's excess-power gate (at merge speed on part power there is no
        // excess, and the climb command resolves to ~0 - the report shows commanded vs
        // flown, which is the lesson).
        ManeuverKind.Pitchback =>
            new(560, ReferencePlacement.AsternFar, 4_000, 3, 0, 0, false),

        // --- Energy management: the trigger lines decide the entries ---
        // The gain family enters below the 1.5*StallSpeed gain line (210 m/s) and below
        // corner (~248 m/s at 8 km): the dive deepens with the deficit and the exit is
        // the speed goal met. The shed family enters above the lines it must cross: the
        // high yo-yo above the 0.8*MaxSpeed merge line (544 m/s) with the reference 4 km
        // astern (the closing-range trigger clause stays out of the way), the defense
        // variant at 520 m/s so the 0.7*MaxSpeed (476 m/s) exit is reachable inside the
        // doubled 12 s cap.
        ManeuverKind.LowYoYo or ManeuverKind.UnloadedExtension =>
            new(190, ReferencePlacement.AsternFar, 4_000, 3, 0, 0, false),
        ManeuverKind.HighYoYo =>
            new(560, ReferencePlacement.AsternFar, 4_000, 3, 0, 0, false),
        ManeuverKind.HighYoYoDefense =>
            new(520, ReferencePlacement.AsternFar, 4_000, 3, 0, 0, false),

        // --- Repositioning: the reference pairs with the toward/away flag so the aspect
        // never crosses a sign branch mid-maneuver ---
        // `dir = sign(Aspect) * (toward ? 1 : -1)`: aspect 0 and ±180 are both branch
        // points, and a reference sitting on either leaves the turn direction chattering
        // every tick (measured: the bank oscillates, the net heading change ~0). The
        // entries pair them: the toward kinds (immelmann, wingover, high-G barrel roll)
        // reverse toward an *astern* reference - the aspect starts ~177° off the nose and
        // the 135° exit's sweep ends near 42°, never reaching the 0 branch. The split S
        // (away) turns away from an *ahead* reference - the aspect starts ~3° and sweeps
        // toward 180, reaching neither branch within the turn budget. The crossed pairs
        // would chatter: toward-ahead crosses 0 within a few degrees (the branch at the
        // nose), away-aft crosses ±180 just off the tail.
        //
        // 300-400 m/s: the turn rate (G*tan(bank)/v) bounds how fast the 135° exit is
        // made - the report says what the caps bound (the cap is the model's answer). The
        // wingover's arc shows the climb-apex-descend as the margin runs out, and the
        // high-G barrel roll's roll completes ~343° inside its 3 s cap (the roll is the
        // move).
        ManeuverKind.Immelmann or ManeuverKind.SplitS =>
            new(300, kind == ManeuverKind.Immelmann ? ReferencePlacement.Astern : ReferencePlacement.Ahead,
                1_500, kind == ManeuverKind.Immelmann ? -3 : 3, 0, 0, false),
        ManeuverKind.Wingover or ManeuverKind.HighGBarrelRoll =>
            new(kind == ManeuverKind.Wingover ? 350 : 400, ReferencePlacement.Astern, 1_500, -3, 0, 0, false),

        _ => throw new ArgumentException($"No entry designed for {kind} - add it to ManeuverCatalog.", nameof(kind)),
    };

    /// <summary>
    /// The element tactics' wingman placement (null for the solo tactics): the wing joins
    /// at the segment's entry at this formation offset from the leader's carried
    /// position/heading, flying the leader's <i>complementary</i> side (the element's
    /// <c>RoleSide</c> pairing - the leader's side and the wing's -side) against the same
    /// reference bandit. Each side selects its own half of the law: the break pair turns
    /// apart on its sides, the Thach weave splits the breaker's leg from the straighter's,
    /// the sandwich separates the high ship from the low one. The split/pincer pair flies
    /// side-independent aim laws, so their placement carries the tactic: the echelon offset
    /// gives the two attackers their different approach bearings converging on the target.
    /// </summary>
    public static WingmanSpec? Wingman(ManeuverKind kind) => kind switch
    {
        // The break pair: the wing joins in trail and breaks the opposite way (its side
        // is the turn direction, so the two ships fan out from a common line).
        ManeuverKind.CombatSpread or ManeuverKind.DefensiveSplit =>
            new(200, 0, "left break"),

        // The weave: the wing is the straighter's leg - it flies on while the breaker
        // (the leader's side) turns away, then closes on the threat.
        ManeuverKind.ThachWeave =>
            new(200, 0, "straighter"),

        // The sandwich: the wing is the low ship - the leader's side climbs the +100
        // bias, the wing's -100 dives (followElevation off: the separation holds).
        ManeuverKind.Sandwich =>
            new(200, 0, "low"),

        // The split/pincer: the aim laws are side-independent, so the echelon offset is
        // the tactic - the wing approaches the reference from a different bearing.
        ManeuverKind.OffensiveSplit or ManeuverKind.Pincer =>
            new(200, 200, "second attacker"),

        _ => null,
    };

    /// <summary>The reference's range descriptor for the report ("800 m ahead, 10° right"
    /// / "2.0 km astern, 50° right" - the astern offsets name the quarter: negative = the
    /// threat sits right of the tail, positive = left).</summary>
    public static string DescribeReference(EntrySpec e) => e.Ref switch
    {
        ReferencePlacement.Ahead => $"{e.Range:F0} m ahead, {e.OffsetDeg:F0}° right",
        ReferencePlacement.Astern =>
            $"{e.Range / 1000.0:F1} km astern, {Math.Abs(e.OffsetDeg):F0}° {(e.OffsetDeg <= 0 ? "right" : "left")}",
        ReferencePlacement.AsternFar =>
            $"{e.Range / 1000.0:F0} km astern, {Math.Abs(e.OffsetDeg):F0}° {(e.OffsetDeg <= 0 ? "right" : "left")}",
        _ => "?",
    };

    /// <summary>
    /// The display name (title case, the enum's doc-comment vocabulary): "Split S",
    /// "High-G Barrel Roll", ...
    /// </summary>
    public static string Name(ManeuverKind kind) => kind switch
    {
        ManeuverKind.CombatSpread => "Combat Spread",
        ManeuverKind.BarrelRollAttack => "Barrel Roll Attack",
        ManeuverKind.HighSideGunsPass => "High Side Guns Pass",
        ManeuverKind.Sandwich => "Sandwich",
        ManeuverKind.OffensiveSplit => "Offensive Split",
        ManeuverKind.Pincer => "Pincer",
        ManeuverKind.DefensiveSplit => "Defensive Split",
        ManeuverKind.ThachWeave => "Thach Weave",
        ManeuverKind.Break => "Break",
        ManeuverKind.Pitchback => "Pitchback",
        ManeuverKind.GunsDefense => "Guns Defense",
        ManeuverKind.DefensiveSpiral => "Defensive Spiral",
        ManeuverKind.Scissors => "Scissors",
        ManeuverKind.FlatScissors => "Flat Scissors",
        ManeuverKind.RollingScissors => "Rolling Scissors",
        ManeuverKind.LagDisplacementRoll => "Lag Displacement Roll",
        ManeuverKind.Notch => "Notch",
        ManeuverKind.LowYoYo => "Low Yo-Yo",
        ManeuverKind.HighYoYo => "High Yo-Yo",
        ManeuverKind.HighYoYoDefense => "High Yo-Yo Defense",
        ManeuverKind.UnloadedExtension => "Unloaded Extension",
        ManeuverKind.Immelmann => "Immelmann",
        ManeuverKind.SplitS => "Split S",
        ManeuverKind.Wingover => "Wingover",
        ManeuverKind.HighGBarrelRoll => "High-G Barrel Roll",
        _ => kind.ToString(),
    };
}
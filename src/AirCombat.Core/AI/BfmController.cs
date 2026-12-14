using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.AI;

/// <summary>
/// The closed-loop BFM (basic fighter maneuver) controller (T2.5b). Instead of the
/// open-loop fixed-duration profiles in <see cref="Maneuvers"/> - where "high yo-yo"
/// flies its scripted shape regardless of the fight - this computes the control commands
/// from the live <see cref="BfmState"/>: the geometry (aspect, angle-off, range,
/// elevation, closing/cross-track rates) and the energy (Ps, corner speed, margin).
///
/// <para><b>The laws.</b> A small set of guidance laws, each a pure function of the state:
/// <see cref="Aim"/> (pursuit/lead/lag - a proportional turn toward the aim point, which
/// is the reference led or lagged by the intercept angle), <see cref="BreakAway"/> (a
/// hard turn away from the threat), <see cref="Notch"/> (fly perpendicular to an inbound
/// radar missile's line of sight and hold it - T4.3(d)), <see cref="ScissorsTurn"/> (a
/// hard sustained turn that trades energy for angle), <see cref="YoYo"/> (a wings-level
/// climb/dive energy
/// conversion), <see cref="Roll"/> (a 360° roll that displaces the reference's lag
/// geometry), and <see cref="Reposition"/> (a 180° turn with a loop and a roll to
/// upright). <see cref="Commands"/> maps each <see cref="ManeuverKind"/> onto a law -
/// the kind stays the label for events and TacView; the commands come from the loop.</para>
///
/// <para><b>Energy management.</b> The turn command is proportional to the aim error and
/// saturates at the pilot's maximum; the flight model then resolves it against the G
/// limit, so a large error turns as hard as the airframe can and a small error turns
/// gently (bleeding less energy than a constant-max turn). The afterburner is lit only
/// when the jet is at or below its corner state (<see cref="BfmState.PsMargin"/> &lt; 0):
/// that both regains energy and - through the flight model's excess-energy check -
/// unlocks the instantaneous (harder) turn, while an energy-rich jet turns at the
/// sustained rate and bleeds. That is the closed loop the open-loop profiles lacked.</para>
///
/// <para><b>The closed loop (T2.5c).</b> The pilot runs a maneuver while the condition
/// that triggered it holds and ends it when its <see cref="ShouldExit"/> condition no
/// longer does (the geometry/energy has resolved): a minimum committed duration keeps a
/// just-started maneuver from flapping, and the old fixed profile duration is a safety
/// cap. Each family's trigger and exit are complements, so a finished maneuver is never
/// re-started on the next tick.</para>
///
/// <para><b>Honest sensing + determinism.</b> The state carries the caller's *estimates*
/// of the reference (a sensor contact's or a MAW's position/velocity), never truth; the
/// controller is a pure function of its inputs (no RNG, no sim access).</para>
/// </summary>
public static class BfmController
{
    /// <summary>
    /// Maximum commanded yaw rate (rad/s) - the pilot's limit, matching
    /// <see cref="Maneuvers"/>. The flight model resolves it against the G limit, so a
    /// saturated command means "turn as hard as the airframe can".
    /// </summary>
    public const double MaxTurn = 2.2;

    /// <summary>
    /// Turn P-gain (rad/s of commanded yaw per rad of aim error). A 15° error asks for
    /// ~0.5 rad/s - about the sustained-turn limit at 300 m/s - so only a large error
    /// saturates at <see cref="MaxTurn"/>; a small error turns gently and bleeds less.
    /// </summary>
    public const double TurnGain = 2.0;

    /// <summary>
    /// Maximum commanded climb/dive rate (m/s) - the maneuver profiles' +/-150. The defender
    /// policy card owns the number (<see cref="DefenderProfile.MaxClimb"/>, B1): the F-pole
    /// extension's dive and this clamp are the same authority.
    /// </summary>
    public const double MaxClimb = DefenderProfile.MaxClimb;

    /// <summary>Roll rate for roll-based maneuvers (rad/s) - about the profiles' 360°-in-4-s.</summary>
    public const double MaxRoll = 2.0;

    /// <summary>
    /// The guns envelope the attack maneuvers fly through (m): within this of the target
    /// the pass is flown through and the attack maneuver ends (the state machine takes
    /// over - disengage or re-attack).
    /// </summary>
    public const double GunsEnvelopeRange = 500.0;

    /// <summary>
    /// The aim error (rad, ~28°) at which the target has left the guns/missile solution:
    /// the attack maneuver ends and plain pursuit re-converges on it.
    /// </summary>
    public const double OffSolutionTolerance = 0.5;

    /// <summary>
    /// Map a <see cref="ManeuverKind"/> (the label for events/TacView) onto its guidance
    /// law, computing the <see cref="ControlCommands"/> from the live <paramref name="s"/>.
    /// This is the closed loop: the commands follow the fight (geometry + energy) instead
    /// of a clock, so a "high yo-yo" climbs only while the jet is actually too fast.
    /// </summary>
    public static ControlCommands Commands(Aircraft a, BfmState s, ManeuverKind mode, int side = 0) => mode switch
    {
        // --- Offensive: drive at the target on the guns/missile solution (lead it). ---
        ManeuverKind.HighSideGunsPass => Aim(a, s, leadFactor: +1, climbBias: +80),
        ManeuverKind.BarrelRollAttack => BarrelRollAttack(a, s),
        // The high/low separation is the point: a pure +/-100 m/s bias, no elevation
        // following (the target's altitude must not pull both attackers to the same side).
        ManeuverKind.Sandwich => Aim(a, s, leadFactor: +1, climbBias: side >= 0 ? +100 : -100,
            followElevation: false),
        ManeuverKind.OffensiveSplit => Aim(a, s, leadFactor: +1, climbBias: +50),
        ManeuverKind.Pincer => Aim(a, s, leadFactor: +1),

        // --- Defensive: break away from the threat / bleed energy. ---
        ManeuverKind.CombatSpread => BreakAway(a, s, side, +50),
        ManeuverKind.DefensiveSplit => BreakAway(a, s, side, -100),
        // The breaker (+1) breaks away from the attacker and climbs; the straight (-1)
        // flies on to draw the attacker (the side selects the role, not a direction).
        ManeuverKind.ThachWeave => side > 0 ? BreakAway(a, s, 0, +100) : Aim(a, s, leadFactor: +1),
        ManeuverKind.Break => BreakAway(a, s, 0,
            a.Altitude > DefenderProfile.BreakClimbAltitude
                ? -DefenderProfile.BreakClimb : DefenderProfile.BreakClimb),
        ManeuverKind.GunsDefense => BreakAway(a, s, 0, +100),
        // T4.3(d): the notch - fly perpendicular to an inbound radar missile's line of
        // sight and hold it (the radial velocity the PN law needs collapses toward zero).
        ManeuverKind.Notch => Notch(a, s),
        ManeuverKind.Pitchback => YoYo(a, s, up: true),
        ManeuverKind.DefensiveSpiral => ScissorsTurn(a, s, 0, -60),
        ManeuverKind.Scissors => ScissorsTurn(a, s, 0, -50),
        ManeuverKind.FlatScissors => ScissorsTurn(a, s, 0),
        ManeuverKind.RollingScissors => RollingScissors(a, s),
        ManeuverKind.LagDisplacementRoll => Roll(a, s, 0),

        // --- Energy management. ---
        ManeuverKind.LowYoYo => YoYo(a, s, up: false),
        ManeuverKind.HighYoYo => YoYo(a, s, up: true),
        ManeuverKind.HighYoYoDefense => YoYo(a, s, up: true),
        ManeuverKind.UnloadedExtension => YoYo(a, s, up: false),

        // --- Repositioning (180° turns / rolls). ---
        ManeuverKind.Immelmann => Reposition(a, s, toward: true, +MaxClimb),
        ManeuverKind.SplitS => Reposition(a, s, toward: false, -MaxClimb),
        ManeuverKind.Wingover => Reposition(a, s, toward: true),
        ManeuverKind.HighGBarrelRoll => Reposition(a, s, toward: true),

        ManeuverKind.None or _ => ControlCommands.None,
    };

    // --- The laws -------------------------------------------------------------------

    /// <summary>
    /// The intercept lead angle (rad, + = aim to the right of the line of sight): the
    /// angle ahead of the reference's current position that a constant-velocity intercept
    /// requires, <c>Atan2(cross-track, closing)</c>. A crossing reference (~ 0 closing)
    /// gets the full +/-90° (aim at its future position); a fleeing reference gets no lead
    /// (pure pursuit - there is no intercept to aim at).
    /// </summary>
    public static double LeadAngle(BfmState s)
    {
        if (s.ClosingRate < -1.0) return 0.0; // fleeing: no intercept exists
        return MathUtil.Clamp(
            Math.Atan2(s.CrossTrackRate, Math.Max(1.0, s.ClosingRate)),
            -Math.PI / 2, Math.PI / 2);
    }

    /// <summary>
    /// Pursuit/lead/lag: turn toward the aim point - the reference's current position,
    /// led (or lagged) by <paramref name="leadFactor"/> x the intercept angle
    /// (0 = pure pursuit, +1 = full lead, -1 = full lag). The turn rate is proportional
    /// to the signed angle from the nose to the aim point, saturating at
    /// <see cref="MaxTurn"/>; the climb points the velocity vector at the reference's
    /// altitude (plus <paramref name="climbBias"/> for high/low side) - unless
    /// <paramref name="followElevation"/> is false, in which case the climb is the pure
    /// bias (the sandwich's high/low separation must hold regardless of the target's
    /// altitude). The afterburner is lit only when the jet is at or below its corner state.
    /// </summary>
    public static ControlCommands Aim(Aircraft a, BfmState s, double leadFactor,
        double climbBias = 0, bool followElevation = true)
    {
        var error = MathUtil.WrapAngle(s.Aspect + leadFactor * LeadAngle(s));
        var turn = MathUtil.Clamp(TurnGain * error, -MaxTurn, MaxTurn);
        var climb = followElevation ? a.Airspeed * Math.Sin(s.Elevation) + climbBias : climbBias;
        return new()
        {
            Turn = turn,
            Climb = MathUtil.Clamp(climb, -MaxClimb, MaxClimb),
            Throttle = 1.0,
            Afterburner = s.PsMargin < 0, // energy-poor: burn fuel to keep up
        };
    }

    /// <summary>
    /// A hard break away from the threat: full-rate turn opposite the reference's bearing
    /// (or the element's assigned <paramref name="side"/>), with <paramref name="climb"/>
    /// to shed or gain altitude, full power - a break spends energy to buy separation.
    /// </summary>
    public static ControlCommands BreakAway(Aircraft a, BfmState s, int side = 0, double climb = 0)
    {
        var dir = side != 0 ? (double)side : (s.Aspect >= 0 ? -1.0 : 1.0);
        return new()
        {
            Turn = dir * MaxTurn,
            Climb = MathUtil.Clamp(climb, -MaxClimb, MaxClimb),
            Throttle = 1.0,
            Afterburner = true,
        };
    }

    /// <summary>
    /// The notch (T4.3(d)): fly perpendicular to the line of sight of an inbound
    /// <b>radar-guided</b> missile and hold it - the classic counter to a Doppler/PN
    /// seeker. The law turns toward the beam point on the side the break would turn
    /// (the away side), proportional to how far the aspect still is from the beam and
    /// saturating at <see cref="MaxTurn"/> (a head-on start turns as hard as a break);
    /// once at the beam it holds - wings straight through the notch (the radial velocity
    /// the missile's seeker sees collapses toward zero, and the PN command - proportional
    /// to the closing speed, clamped at zero - vanishes with it), never turning back
    /// toward the missile if the aspect overshoots. Level flight, full power: the notch
    /// is an aspect maneuver, flown hot to hold it against the missile's lead. The exit
    /// (<see cref="ShouldExit"/>) is the defensive family's: the reference has swung
    /// >= 90° around the nose - the missile is behind, the notch has paid off.
    /// </summary>
    public static ControlCommands Notch(Aircraft a, BfmState s)
    {
        // The away turn direction (the Break convention: turn away from the threat).
        var dir = s.Aspect >= 0 ? -1.0 : 1.0;
        // How far the aspect still is from the away-side beam (π/2): positive = short of
        // it (turn), zero or negative = at/past it (hold - no turn back toward the missile).
        var toBeam = Math.PI / 2 - Math.Abs(s.Aspect);
        var turn = toBeam > 0 ? dir * MathUtil.Clamp(TurnGain * toBeam, 0, MaxTurn) : 0.0;
        return new()
        {
            Turn = turn,
            Climb = 0,
            Throttle = 1.0,
            Afterburner = true,
        };
    }

    /// <summary>
    /// The scissors: a hard turn that keeps turning away from the reference, trading
    /// energy for angle until it is behind (the trigger logic ends the maneuver when the
    /// trade pays off). Part power, no afterburner - the bleed is the point.
    /// <paramref name="direction"/> overrides the away direction; 0 turns away from the
    /// reference. <paramref name="climb"/> shapes it (0 = flat, negative = dipping).
    /// </summary>
    public static ControlCommands ScissorsTurn(Aircraft a, BfmState s, int direction = 0, double climb = 0)
    {
        var dir = direction != 0 ? (double)direction : (s.Aspect >= 0 ? -1.0 : 1.0);
        return new()
        {
            Turn = dir * MaxTurn,
            Climb = MathUtil.Clamp(climb, -MaxClimb, MaxClimb),
            Throttle = 0.5,
            Afterburner = false,
        };
    }

    /// <summary>
    /// A yo-yo: a wings-level climb (<paramref name="up"/>) or dive that converts between
    /// speed and altitude - the pure energy trade. Up sheds speed at part power; down
    /// gains it with the afterburner.
    /// </summary>
    public static ControlCommands YoYo(Aircraft a, BfmState s, bool up)
    {
        return new()
        {
            Turn = 0,
            Climb = (up ? 1.0 : -1.0) * MaxClimb,
            Throttle = up ? 0.5 : 1.0,
            Afterburner = !up,
        };
    }

    /// <summary>
    /// A 360° roll in the away direction (or the assigned <paramref name="direction"/>):
    /// it displaces the reference's lag geometry - an inbound missile overshoots -
    /// without a large heading change. Full power through it.
    /// </summary>
    public static ControlCommands Roll(Aircraft a, BfmState s, int direction = 0)
    {
        var dir = direction != 0 ? (double)direction : (s.Aspect >= 0 ? -1.0 : 1.0);
        return new()
        {
            Turn = 0,
            Climb = 0,
            Roll = dir * MaxRoll,
            Throttle = 1.0,
            Afterburner = true,
        };
    }

    /// <summary>
    /// A rolling guns attack: <see cref="Aim"/> (lead the target) plus a 360° roll in
    /// the direction of the turn - the roll changes aspect while driving in. With a zero
    /// turn (the target dead ahead) the roll defaults to the aspect side.
    /// </summary>
    public static ControlCommands BarrelRollAttack(Aircraft a, BfmState s)
    {
        var aim = Aim(a, s, leadFactor: +1);
        // The roll follows the turn; with a zero turn (target dead ahead) it defaults to
        // the aspect side, matching the profile's convention (a zero aspect rolls right).
        var rollDir = aim.Turn != 0 ? Math.Sign(aim.Turn) : (s.Aspect >= 0 ? 1.0 : -1.0);
        return new()
        {
            Turn = aim.Turn,
            Climb = aim.Climb,
            Roll = rollDir * MaxRoll,
            Throttle = aim.Throttle,
            Afterburner = aim.Afterburner,
        };
    }

    /// <summary>
    /// Rolling scissors: <see cref="ScissorsTurn"/> plus a 360° roll in the direction of
    /// the turn - the bleed with an aspect change.
    /// </summary>
    public static ControlCommands RollingScissors(Aircraft a, BfmState s)
    {
        var turn = ScissorsTurn(a, s, 0, -50);
        return new()
        {
            Turn = turn.Turn,
            Climb = turn.Climb,
            Roll = Math.Sign(turn.Turn) * MaxRoll,
            Throttle = turn.Throttle,
            Afterburner = turn.Afterburner,
        };
    }

    /// <summary>
    /// A 180° reposition (imelmann / split S / wingover): a hard turn toward
    /// (<paramref name="toward"/>) or away from the reference while climbing (up and
    /// over) or diving (down and under), with a roll to end upright. Full power. The
    /// trigger logic (T2.5c) ends it when the heading has reversed.
    /// </summary>
    public static ControlCommands Reposition(Aircraft a, BfmState s, bool toward, double climb = 0)
    {
        var dir = (s.Aspect >= 0 ? 1.0 : -1.0) * (toward ? 1.0 : -1.0);
        return new()
        {
            Turn = dir * MaxTurn,
            Climb = MathUtil.Clamp(climb, -MaxClimb, MaxClimb),
            Roll = dir * MaxRoll,
            Throttle = 1.0,
            Afterburner = true,
        };
    }

    // --- Triggers and exits (T2.5c) --------------------------------------------------

    /// <summary>
    /// Whether the merge is still a problem for a fast jet - the high yo-yo's trigger
    /// (T2.5c): the jet is fast (above the 0.8*MaxSpeed line), has the energy to shed it
    /// (at or above its corner state - an energy-poor jet must extend, not climb out), and
    /// the merge is aggressive (closing >= 250 m/s or still far - a slow close at guns
    /// range is not an overshoot risk). This is the exact complement of the high yo-yo's
    /// <see cref="ShouldExit"/>, so a finished maneuver is never re-started on the next
    /// tick and no maneuver fires when its condition is false.
    /// </summary>
    public static bool HighYoYoTrigger(Aircraft a, BfmState s) =>
        a.Airspeed > a.Model.MaxSpeed * 0.8 &&
        s.PsMargin >= 0 &&
        !(s.ClosingRate < 250 && s.Range < 3_000);

    /// <summary>
    /// The defensive trigger (T2.5d): the reference is in our <b>rear hemisphere</b>
    /// (angle-off past ~100° - behind the beam, i.e. we are being chased) and close enough
    /// to be a guns/missile threat (within ~3 km). When it holds we are the <i>defender</i>,
    /// not the attacker: a plain pursuit of a reference behind us orbits (both pilots chase
    /// each other and neither breaks the gun solution), so the pilot runs a defensive
    /// maneuver (<see cref="DefensiveManeuver"/>) instead. The complement of the offensive
    /// aim (reference ahead) - together they partition the geometry so a pilot is always
    /// either driving at the reference or breaking from it, never orbiting it. A scissors
    /// started on this trigger ends when it no longer holds (<see cref="ShouldExit"/>):
    /// the reference swings out of the rear hemisphere or the range opens, so a finished
    /// defense is never re-started on the next tick.
    /// </summary>
    public static bool DefenseTrigger(Aircraft a, BfmState s) =>
        s.AngleOff > Math.PI * 0.55 && s.Range < 3_000;

    /// <summary>
    /// Pick the defensive maneuver for a threat from behind (T2.5d): the energy-aware guns
    /// defense. An energy-poor jet (at/below its corner state) cannot turn hard without
    /// stalling, so it extends (dives to gain the speed to defend) - or runs a flat
    /// scissors if it is too low to dive. An energy-rich jet can afford a hard turn: a
    /// <b>break</b> against a close threat (spend energy to open separation and break the
    /// gun solution) or <b>scissors</b> against a far one (the classic guns defense - trade
    /// energy for angle until the attacker overshoots). The selection is a pure function of
    /// the <see cref="BfmState"/> (honest sensing, deterministic).
    /// </summary>
    public static ManeuverKind DefensiveManeuver(Aircraft a, BfmState s)
    {
        if (s.PsMargin < 0)
            return a.Altitude < 3_000 ? ManeuverKind.FlatScissors : ManeuverKind.UnloadedExtension;
        return s.Range < 1_500 ? ManeuverKind.Break : ManeuverKind.Scissors;
    }

    /// <summary>
    /// How long a maneuver runs before the pilot must re-think: the minimum time a
    /// maneuver is committed to once started (s), and the safety cap on its duration (s).
    /// The minimum prevents a maneuver whose exit condition is already true at start from
    /// flapping (start -> end -> re-start every tick); the pilot does not re-think a
    /// maneuver it is already committed to. The cap is the old fixed-duration profile's
    /// time (the profile it supersedes), doubled for the energy family - a speed shed/gain
    /// can legitimately take longer than the old profile, and the exit condition (not the
    /// clock) is the primary terminator.
    /// </summary>
    public static (double MinDuration, double MaxDuration) Durations(ManeuverKind kind)
    {
        var cap = Maneuvers.Duration(kind);
        if (Maneuvers.Purpose(kind) == ManeuverPurpose.Energy) cap *= 2;
        return (1.0, Math.Max(1.0, cap));
    }

    /// <summary>
    /// Whether a running maneuver should end (T2.5c): the closed-loop replacement for the
    /// fixed-duration clock. A maneuver runs while the geometry/energy condition that
    /// triggered it holds, and ends when it no longer does:
    /// <list type="bullet">
    /// <item><b>Energy</b> (yo-yos, pitchback, extension): the speed goal is met - the
    /// jet is no longer too fast (a shed) or no longer too slow (a gain), matching the
    /// trigger that started it (the complement, so a finished maneuver is not re-started
    /// on the next tick).</item>
    /// <item><b>Defensive turns</b> (break, guns defense, scissors, splits): the reference
    /// has swung around - the aspect has rotated >= 90° from the start, so the reference is
    /// on the beam/behind and the turn has paid off (a break also ends once the range has
    /// opened up). A scissors started by the <see cref="DefenseTrigger"/> additionally ends
    /// when that trigger no longer holds: in a mutual scissors both aircraft turn, so the
    /// reference barely swings around own nose (the 90° rotation is unreachable within the
    /// safety cap) while the pair separates - the range opening, or the reference swinging
    /// out of the rear hemisphere, is the honest resolution.</item>
    /// <item><b>Offensive aim</b> (guns passes, sandwich, pincer, barrel roll): the pass
    /// is flown through (inside the guns envelope) or the target has left the guns/missile
    /// solution (the aim error exceeds ~28°), where plain pursuit re-converges on it.</item>
    /// <item><b>Repositioning</b> (imelmann, split S, wingover): the heading has turned >=
    /// 135° from the start - the 180° turn is essentially made.</item>
    /// </list>
    /// <paramref name="start"/> is the <see cref="BfmState"/> at the maneuver's first
    /// tick (the geometry it was started against). <paramref name="defense"/> marks a
    /// maneuver started by the <see cref="DefenseTrigger"/> (an aircraft in our rear
    /// hemisphere, not an inbound missile); the scissors family reads it (see below).
    /// Pure function of its inputs.
    /// </summary>
    public static bool ShouldExit(Aircraft a, BfmState s, ManeuverKind kind, int side,
        BfmState start, bool defense = false)
        => kind switch
    {
        // --- Energy: the speed goal is met (the trigger no longer holds). The speed
        // threshold matches the trigger that started the maneuver (the DoEngage merge
        // yo-yo fires at > 0.8*MaxSpeed; the DoEvade shed at > 0.7*MaxSpeed), so a
        // finished maneuver is not re-started on the next tick. The PsMargin disjunct is
        // a backstop for airframes whose corner speed lies outside the speed band. ---
        ManeuverKind.HighYoYo => !HighYoYoTrigger(a, s), // the merge is no longer a problem
        ManeuverKind.HighYoYoDefense or ManeuverKind.Pitchback =>
            a.Airspeed < a.Model.MaxSpeed * 0.7 || s.PsMargin < 0,
        ManeuverKind.LowYoYo or ManeuverKind.UnloadedExtension =>
            a.Airspeed > a.Model.StallSpeed * 1.5 || s.PsMargin > 0,

        // --- Defensive turns: the reference has swung around (or the range opened). ---
        ManeuverKind.Break or ManeuverKind.GunsDefense =>
            AwayFromStart(s, start) || s.Range - start.Range > 1_500,
        // The notch (T4.3(d)) ends on the swing-around alone: its job is to *hold* the
        // beam while the missile lives (the safety cap bounds a single hold; the pilot
        // re-selects it while the threat persists), so a range that opens transiently
        // while the missile is still inbound must not end it - the missile behind
        // (the swing-around) is the honest resolution.
        ManeuverKind.Notch => AwayFromStart(s, start),
        // The solo scissors family also ends when the defensive trigger no longer holds
        // (the reference has swung out of the rear hemisphere, or the range has opened):
        // in a mutual scissors both aircraft turn, so the reference stays behind and the
        // 90° rotation above is unreachable within the safety cap - the pair separating
        // is the resolution. `defense` limits this to maneuvers started by the defensive
        // trigger (an aircraft threat): a missile on the side (the evasion path) keeps the
        // pure swing-around exit, so a just-behind-the-beam missile cannot end the turn
        // after the minimum duration and make it flap.
        ManeuverKind.Scissors or ManeuverKind.FlatScissors or ManeuverKind.RollingScissors
            or ManeuverKind.DefensiveSpiral =>
            AwayFromStart(s, start) || (defense && !DefenseTrigger(a, s)),
        ManeuverKind.DefensiveSplit or ManeuverKind.CombatSpread or ManeuverKind.OffensiveSplit =>
            AwayFromStart(s, start),

        // --- Offensive aim: the pass is flown through, or the target has left the ---
        // guns/missile solution (plain pursuit re-converges on it).
        ManeuverKind.HighSideGunsPass or ManeuverKind.BarrelRollAttack
            or ManeuverKind.Sandwich or ManeuverKind.Pincer =>
            s.Range < GunsEnvelopeRange ||
            Math.Abs(MathUtil.WrapAngle(s.Aspect + LeadAngle(s))) > OffSolutionTolerance,

        // --- Repositioning: the 180° turn is essentially made. ---
        ManeuverKind.Immelmann or ManeuverKind.SplitS or ManeuverKind.Wingover
            or ManeuverKind.HighGBarrelRoll =>
            Math.Abs(MathUtil.WrapAngle(a.Heading - start.Heading)) >= 3 * Math.PI / 4,

        // --- Thach weave: the break is made / the attacker has passed. ---
        ManeuverKind.ThachWeave => AwayFromStart(s, start),

        // Lag-displacement roll: no geometry exit - the duration cap ends it (a full 360°
        // roll is what the profile's time provides).
        _ => false,
    };

    /// <summary>
    /// Whether the reference has swung >= 90° around own nose since <paramref name="start"/>
    /// (the turn has paid off: the reference is on the beam or behind).
    /// </summary>
    private static bool AwayFromStart(BfmState s, BfmState start) =>
        Math.Abs(MathUtil.WrapAngle(s.Aspect - start.Aspect)) >= Math.PI / 2;
}

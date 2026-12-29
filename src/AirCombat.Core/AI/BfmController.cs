using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.AI;

/// <summary>
/// The vertical intent of a repositioning 180° turn (U12): the shape the turn flies
/// vertically. <see cref="Up"/> climbs up and over (the immelmann — a net altitude gain),
/// <see cref="Down"/> dives down and under (the split S — a net altitude loss),
/// <see cref="Arc"/> flies the climb-apex-descend wingover (energy-gated: it pulls the full
/// climb — zoom-funded — while the margin holds and dives once the energy is spent — the
/// net-altitude-neutral reposition), and <see cref="Flat"/> is the flat rolling turn (the high-G barrel roll —
/// the roll <i>is</i> the maneuver, climb zero). The turn direction
/// (<see cref="BfmController.Reposition"/>'s <c>toward</c>) is separate: toward or away
/// from the reference.
/// </summary>
public enum RepositionVertical
{
    /// <summary>Climb up and over (the immelmann): the scaled climb throughout.</summary>
    Up,
    /// <summary>Dive down and under (the split S): the scaled dive throughout.</summary>
    Down,
    /// <summary>The wingover's arc: full (zoom-funded) climb while the energy margin holds, dive once spent.</summary>
    Arc,
    /// <summary>Flat (the high-G barrel roll): climb zero, the continuous roll is the maneuver.</summary>
    Flat,
}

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
/// <para><b>U12 — state-scaled templates.</b> The closed loop (T2.5b) already scaled the
/// <i>aim</i> laws (the turn follows the fight). U12 scales the open-loop <i>templates</i>
/// too — the yo-yos' climb/dive, the scissors/break throttle-afterburner, the reposition
/// climb — from the live energy state, so two jets at different energies flying the same
/// kind fly different command signatures (the fight varies the maneuver, not a seed's;
/// principle 2 holds: all pure functions of the state, no RNG). U12 also fixes two reposition
/// shape defects (the 2026-12-26 TacView observation): the wingover was a flat rolling turn
/// byte-identical to the high-G barrel roll, and the continuous roll tumbled
/// <c>RollAttitude</c> past 90° where the flight model's <c>cos(RollAttitude)</c> factor
/// inverted the climb command mid-maneuver. The scaling knobs live in
/// <see cref="Tuning.Bfm"/>. <see cref="Roll"/> is deliberately <i>not</i> scaled (the
/// plan's lowest-priority item): the flight model already speed-scales the roll channel's
/// authority, so the law's fixed rate couples to the state through the airframe.</para>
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
    /// <paramref name="start"/>, when supplied by a committed pilot, pins the *direction*
    /// of direction-from-aspect laws (break, notch, scissors, repositioning, roll) to the
    /// entry side so a reference crossing the nose mid-maneuver cannot flip the command
    /// and cancel the turn; omitted (unit tests / direct callers) it falls back to the
    /// live aspect.
    /// </summary>
    public static ControlCommands Commands(Aircraft a, BfmState s, ManeuverKind mode, int side = 0,
        BfmState? start = null)
    {
        var entry = start ?? s;
        return mode switch
        {
            // --- Offensive: drive at the target on the guns/missile solution (lead it). ---
            ManeuverKind.HighSideGunsPass => Aim(a, s, leadFactor: +1, climbBias: +80),
            ManeuverKind.BarrelRollAttack => BarrelRollAttack(a, s, entry),
            // The high/low separation is the point: a pure +/-100 m/s bias, no elevation
            // following (the target's altitude must not pull both attackers to the same side).
            ManeuverKind.Sandwich => Aim(a, s, leadFactor: +1, climbBias: side >= 0 ? +100 : -100,
                followElevation: false),
            ManeuverKind.OffensiveSplit => Aim(a, s, leadFactor: +1, climbBias: +50),
            ManeuverKind.Pincer => Aim(a, s, leadFactor: +1),

            // --- Defensive: break away from the threat / bleed energy. ---
            ManeuverKind.CombatSpread => BreakAway(a, s, side, +50, entry),
            ManeuverKind.DefensiveSplit => BreakAway(a, s, side, -100, entry),
            // The breaker (+1) breaks away from the attacker and climbs; the straight (-1)
            // flies on to draw the attacker (the side selects the role, not a direction).
            ManeuverKind.ThachWeave => side > 0 ? BreakAway(a, s, 0, +100, entry) : Aim(a, s, leadFactor: +1),
            ManeuverKind.Break => BreakAway(a, s, 0,
                a.Altitude > DefenderProfile.BreakClimbAltitude
                    ? -DefenderProfile.BreakClimb : DefenderProfile.BreakClimb, entry),
            ManeuverKind.GunsDefense => BreakAway(a, s, 0, +100, entry),
            // T4.3(d): the notch - fly perpendicular to an inbound radar missile's line of
            // sight and hold it (the radial velocity the PN law needs collapses toward zero).
            ManeuverKind.Notch => Notch(a, s, start),
            ManeuverKind.Pitchback => YoYo(a, s, up: true),
            ManeuverKind.DefensiveSpiral => ScissorsTurn(a, s, 0, -60, entry),
            ManeuverKind.Scissors => ScissorsTurn(a, s, 0, -50, entry),
            ManeuverKind.FlatScissors => ScissorsTurn(a, s, 0, 0, entry),
            ManeuverKind.RollingScissors => RollingScissors(a, s, entry),
            ManeuverKind.LagDisplacementRoll => Roll(a, s, 0, entry),

            // --- Energy management. ---
            ManeuverKind.LowYoYo => YoYo(a, s, up: false),
            ManeuverKind.HighYoYo => YoYo(a, s, up: true),
            ManeuverKind.HighYoYoDefense => YoYo(a, s, up: true),
            ManeuverKind.UnloadedExtension => YoYo(a, s, up: false),

            // --- Repositioning (180° turns / rolls). U12: the climb scales with the energy
            // state and the roll is decoupled from the climb-carrying kinds' authority (the
            // high-G barrel roll keeps its continuous roll - climb zero, the roll is the move). ---
            ManeuverKind.Immelmann => Reposition(a, s, toward: true, RepositionVertical.Up, entry),
            ManeuverKind.SplitS => Reposition(a, s, toward: false, RepositionVertical.Down, entry),
            ManeuverKind.Wingover => Reposition(a, s, toward: true, RepositionVertical.Arc, entry),
            ManeuverKind.HighGBarrelRoll => Reposition(a, s, toward: true, RepositionVertical.Flat, entry),

            ManeuverKind.None or _ => ControlCommands.None,
        };
    }

    private static double AwayDir(BfmState entry) => entry.Aspect >= 0 ? -1.0 : 1.0;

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
    /// to shed or gain altitude, full throttle - a break spends energy to buy separation.
    ///
    /// <para>U12 couples the afterburner to the energy state: a break spends energy, but an
    /// energy-rich jet's margin pays for the bleed, so its break flies on military power; a
    /// jet at/below its corner lights the AB (the break is the emergency channel - it never
    /// idles, but it only burns the AB when the margin cannot pay). The energy-rich break
    /// still turns hard: the flight model's excess-energy check unlocks the instantaneous
    /// turn on speed alone (v &gt; 0.6*MaxSpeed), AB or not.</para>
    /// </summary>
    public static ControlCommands BreakAway(Aircraft a, BfmState s, int side = 0, double climb = 0,
        BfmState? entry = null)
    {
        var dir = side != 0 ? (double)side : AwayDir(entry ?? s);
        return new()
        {
            Turn = dir * MaxTurn,
            Climb = MathUtil.Clamp(climb, -MaxClimb, MaxClimb),
            Throttle = 1.0,
            Afterburner = s.PsMargin < 0, // U12: AB only when the margin cannot pay the bleed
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
    public static ControlCommands Notch(Aircraft a, BfmState s, BfmState? entry = null)
    {
        // With no entry state (unit tests / direct callers) the beam is absolute; with an
        // entry state the beam is measured from the committed entry aspect, so a reference
        // crossing the nose mid-maneuver cannot flip the notch back toward the missile.
        var from = entry ?? s;
        var hasEntry = entry.HasValue;
        var dir = hasEntry ? AwayDir(from) : (s.Aspect >= 0 ? -1.0 : 1.0);
        var toBeam = hasEntry
            ? Math.PI / 2 - Math.Abs(MathUtil.WrapAngle(s.Aspect - from.Aspect))
            : Math.PI / 2 - Math.Abs(s.Aspect);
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
    ///
    /// <para>U12 couples the throttle to the energy state: a jet at/below its corner in a
    /// saturated scissors stalls itself, so it runs full power + the AB there (the survival
    /// response - the scissors' exit ends it); an energy-rich jet part powers (the bleed is
    /// the point, and the margin pays for it). The defensive selection already routes an
    /// energy-poor jet to the flat scissors or the extension, so the coupling binds mostly
    /// in the transient (a rich jet that bleeds past its corner mid-scissors).</para>
    /// </summary>
    public static ControlCommands ScissorsTurn(Aircraft a, BfmState s, int direction = 0, double climb = 0,
        BfmState? entry = null)
    {
        var dir = direction != 0 ? (double)direction : AwayDir(entry ?? s);
        var poor = s.PsMargin < 0; // U12: at/below corner - the saturated scissors would stall itself
        return new()
        {
            Turn = dir * MaxTurn,
            Climb = MathUtil.Clamp(climb, -MaxClimb, MaxClimb),
            Throttle = poor ? 1.0 : Tuning.Bfm.PartPowerThrottle,
            Afterburner = poor,
        };
    }

    /// <summary>
    /// A yo-yo: a wings-level climb (<paramref name="up"/>) or dive that converts between
    /// speed and altitude - the pure energy trade.
    ///
    /// <para>U12 scales both legs from the live energy state, so the maneuver's intensity
    /// follows the fight instead of replaying a fixed shape:</para>
    /// <list type="bullet">
    /// <item><b>Up</b> (the shed): the climb scales with the energy above corner (a fast
    /// jet pulls a hard climb; one shedding toward its corner climbs softer - the shed is
    /// what the energy can actually support, not a fixed 150 m/s the flight model has to
    /// claw back). The throttle sheds only what the margin can afford: part power at/above
    /// corner, full when the jet is already in trouble (PsMargin &lt; 0 - the family's exit
    /// backstop ends it soon after). No afterburner: the climb <i>is</i> the shed.</item>
    /// <item><b>Down</b> (the gain): the dive deepens with the speed deficit (a jet near
    /// stall dives hardest; one back at the gain line eases to the floor - the dive
    /// flattens as the speed is regained). Full throttle; the afterburner only below corner
    /// (the recovery leg earns its burn - an extending jet that has regained its energy
    /// flies the dive out on military power).</item>
    /// </list>
    /// The F3 <c>CanClimbShed</c> entry guard still gates the up-leg's <i>selection</i> (an
    /// airframe that cannot hold a meaningful climb at up-leg power never picks a yo-yo up);
    /// this law shapes the intensity once it is flying.
    /// </summary>
    public static ControlCommands YoYo(Aircraft a, BfmState s, bool up)
    {
        return new()
        {
            Turn = 0,
            Climb = (up ? 1.0 : -1.0) * MaxClimb * (up ? EnergyIntensity(a, s) : DeficitIntensity(a)),
            Throttle = up
                ? (s.PsMargin >= 0 ? Tuning.Bfm.PartPowerThrottle : 1.0) // shed only what the margin affords
                : 1.0,
            Afterburner = !up && s.PsMargin < 0, // the gain leg burns the AB only below corner
        };
    }

    /// <summary>
    /// A 360° roll in the away direction (or the assigned <paramref name="direction"/>):
    /// it displaces the reference's lag geometry - an inbound missile overshoots -
    /// without a large heading change. Full power through it.
    /// </summary>
    public static ControlCommands Roll(Aircraft a, BfmState s, int direction = 0, BfmState? entry = null)
    {
        var dir = direction != 0 ? (double)direction : AwayDir(entry ?? s);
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
    public static ControlCommands BarrelRollAttack(Aircraft a, BfmState s, BfmState? entry = null)
    {
        var aim = Aim(a, s, leadFactor: +1);
        var from = entry ?? s;
        var rollDir = aim.Turn != 0 ? Math.Sign(aim.Turn) : (from.Aspect >= 0 ? 1.0 : -1.0);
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
    public static ControlCommands RollingScissors(Aircraft a, BfmState s, BfmState? entry = null)
    {
        var turn = ScissorsTurn(a, s, 0, -50, entry);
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
    /// A 180° reposition (imelmann / split S / wingover / high-G barrel roll): a hard turn
    /// toward (<paramref name="toward"/>) or away from the reference, flown with the
    /// vertical shape of <paramref name="vertical"/>. The turn stays saturated (the 180° is
    /// the point - the G cap and the flight model resolve it against tolerance); full
    /// throttle. The trigger logic (T2.5c) ends it when the heading has reversed.
    ///
    /// <para>U12 scales the climb from the live energy state and fixes two shape defects
    /// (the 2026-12-26 TacView observation; the Arc item amended 2026-12-27 - the user's
    /// wingover diagram showed the flown "arc" was a flat banked turn: the saturated turn
    /// drives the bank to the G limit, where the induced drag eats the whole thrust
    /// surplus and the sustained-only climb channel collapsed to ~0):</para>
    /// <list type="bullet">
    /// <item><b>The climb scales with excess power</b> (a slow jet's immelmann is a soft
    /// arc, a fast jet's a tight loop - the vertical extent varies with entry energy):
    /// <see cref="RepositionVertical.Up"/> and <see cref="RepositionVertical.Down"/> fly the
    /// scaled climb/dive throughout; <see cref="RepositionVertical.Arc"/> (the wingover)
    /// pulls the full climb while the margin holds and dives once the energy is spent - the
    /// climb-apex-descend arc, the apex being where the margin runs out. The full backstick
    /// is funded by the flight model's zoom-climb bound (KE -> PE), not by the sustained
    /// surplus, which the G-limited turn has already spent.</item>
    /// <item><b>The roll is decoupled from the climb-carrying kinds.</b> The old law rolled
    /// continuously (MaxRoll ~ 115°/s), tumbling <c>RollAttitude</c> past 90°, where the
    /// flight model's <c>cos(RollAttitude)</c> climb factor collapses to zero and then
    /// <i>inverts</i> - so even the immelmann's +MaxClimb fought the roll tumble mid-maneuver
    /// (a "+climb" command became a dive command while inverted). The roll channel here only
    /// gates climb authority (it does not steer - the bank/turn channel does), so the
    /// climb-carrying kinds fly wings level (roll 0, full authority, the stability
    /// augmentation holding them upright) and the "roll to upright" of their names is
    /// automatic. The <see cref="RepositionVertical.Flat"/> high-G barrel roll keeps its
    /// continuous roll - the roll <i>is</i> that maneuver (aspect displacement while driving
    /// in) - and its climb is zero, so there is no authority to fight.</item>
    /// </list>
    /// The afterburner couples to the energy state (lit only when the margin cannot pay for
    /// the maneuver's bleed), like the rest of the family.
    /// </summary>
    public static ControlCommands Reposition(Aircraft a, BfmState s, bool toward, RepositionVertical vertical,
        BfmState? entry = null)
    {
        var dir = ((entry ?? s).Aspect >= 0 ? 1.0 : -1.0) * (toward ? 1.0 : -1.0);
        return new()
        {
            Turn = dir * MaxTurn,
            Climb = RepositionClimb(a, s, vertical),
            Roll = vertical == RepositionVertical.Flat ? dir * MaxRoll : 0.0,
            Throttle = 1.0,
            Afterburner = s.PsMargin < 0, // U12: AB only when the margin needs it
        };
    }

    /// <summary>
    /// The reposition family's climb command (U12; the Arc amended 2026-12-27): the
    /// scaled climb/dive by vertical intent. <see cref="RepositionVertical.Up"/>
    /// (immelmann) and <see cref="RepositionVertical.Down"/> (split S) scale the full
    /// climb/dive by the energy margin; <see cref="RepositionVertical.Arc"/> (wingover)
    /// pulls the <b>full</b> climb while the margin holds and dives (on the speed
    /// deficit, the energy recovery) once it is spent - the intensity scaling was a
    /// sustained-surplus-era compromise, and the arc's climb is kinetic-energy funded
    /// (the flight model's zoom-climb bound), so the full backstick is the honest
    /// command; <see cref="RepositionVertical.Flat"/> (high-G barrel roll) is zero
    /// (the rolling turn holds altitude). Pure function of the state.
    /// </summary>
    private static double RepositionClimb(Aircraft a, BfmState s, RepositionVertical vertical) => vertical switch
    {
        RepositionVertical.Up => MaxClimb * EnergyIntensity(a, s),
        RepositionVertical.Down => -MaxClimb * EnergyIntensity(a, s),
        RepositionVertical.Arc => s.PsMargin >= 0
            ? MaxClimb // full backstick: the flight model's zoom-climb funding pays the excess
            : -MaxClimb * DeficitIntensity(a),
        _ => 0.0, // Flat: the rolling turn, climb zero
    };

    /// <summary>
    /// The climb-intensity scale (U12): the fraction of the max climb the energy above
    /// corner can support. 1.0 at/above the merge line (the energy margin at 0.8*MaxSpeed
    /// is the reference - a jet at the merge line pulls the full climb), decaying toward the
    /// floor as it sheds toward its corner. Pure function of the state (the corner speed is
    /// the airframe's at the snapshot's altitude). A degenerate airframe whose corner sits
    /// above its own merge line (refMargin &lt;= 0) is energetic in every state (intensity
    /// 1).
    /// </summary>
    private static double EnergyIntensity(Aircraft a, BfmState s)
    {
        var merge = Tuning.Bfm.MergeSpeedFraction * a.Model.MaxSpeed;
        var refMargin = 0.5 * (merge * merge - s.CornerSpeed * s.CornerSpeed);
        if (refMargin <= 0) return 1.0;
        return MathUtil.Clamp(s.PsMargin / refMargin, Tuning.Bfm.EnergyIntensityFloor, 1.0);
    }

    /// <summary>
    /// The dive-intensity scale (U12): the fraction of the max dive the speed deficit
    /// justifies. 1.0 at stall (the deficit band runs from 1.5*StallSpeed - the gain exit
    /// line - down to stall), decaying toward the floor as the jet regains speed toward the
    /// gain line (the dive flattens as the speed is regained). Pure function.
    /// </summary>
    private static double DeficitIntensity(Aircraft a)
    {
        var stall = a.Model.StallSpeed;
        var deficit = Math.Max(0.0, Tuning.Bfm.GainSpeedFraction * stall - a.Airspeed);
        var refDeficit = (Tuning.Bfm.GainSpeedFraction - 1.0) * stall;
        return MathUtil.Clamp(deficit / refDeficit, Tuning.Bfm.EnergyIntensityFloor, 1.0);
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
        a.Airspeed > Tuning.Bfm.MergeSpeedFraction * a.Model.MaxSpeed &&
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
    /// The live commitment backstop (s): the upper bound a flying pilot/gallery segment
    /// uses once its exit conditions have been given room to fire. <see cref="Durations"/>
    /// stays on the historical profile time because <see cref="DefenderProfile.BreakDuration"/>
    /// and <see cref="DefenderProfile.NotchDuration"/> are the launch-filter gate's phase
    /// timings (a deliberately conservative coarse model, T4.3(a) boundary); raising the
    /// gate's timing would re-derive every no-escape-range pin. The live flight model,
    /// however, turns ~10°/s at combat speed, so several exits (a 135° repositioning turn,
    /// a 90° break, the energy shed) need more than the 3-8 s profile time; with a cap that
    /// short the pilot was cut off mid-maneuver and re-committed, never reaching its exit.
    /// These backstops are measured just above the exits' natural completion times so the
    /// exit condition - not the clock - terminates the maneuver, and the clock remains only
    /// a guard against a genuinely unreachable exit.
    /// </summary>
    public static double CommitBackstop(ManeuverKind kind) => kind switch
    {
        ManeuverKind.DefensiveSplit => 12.0,
        ManeuverKind.ThachWeave => 10.0,
        ManeuverKind.Break => 9.0,
        ManeuverKind.Pitchback => 15.0,
        ManeuverKind.GunsDefense => 6.0,
        ManeuverKind.LagDisplacementRoll => 4.0,
        ManeuverKind.Immelmann => 11.0,
        ManeuverKind.SplitS => 24.0,
        ManeuverKind.Wingover => 10.0,
        ManeuverKind.HighGBarrelRoll => 4.0,
        _ => Durations(kind).MaxDuration,
    };

    /// <summary>
    /// Whether a running maneuver should end (T2.5c): the closed-loop replacement for the
    /// fixed-duration clock. A maneuver runs while the geometry/energy condition that
    /// triggered it holds, and ends when it no longer does:
    /// <list type="bullet">
    /// <item><b>Energy</b> (yo-yos, pitchback, extension): the speed goal is met - the
    /// jet is no longer too fast (a shed) or no longer too slow (a gain), matching the
    /// trigger that started it (the complement, so a finished maneuver is not re-started
    /// on the next tick).</item>
    /// <item><b>Defensive turns</b> (break, guns defense, scissors, splits, notch, weave):
    /// the reference has swung around - the aspect has rotated >= 90° from the start, so the
    /// reference is on the beam/behind and the turn has paid off - or the jet has turned
    /// >= 75°/90° away from its committed entry heading (a co-moving reference can hold the
    /// line-of-sight swing below 90° while the jet turns as hard as the airframe allows);
    /// a break also ends once the range has opened up. A scissors started by the
    /// <see cref="DefenseTrigger"/> additionally ends when that trigger no longer holds: in
    /// a mutual scissors both aircraft turn, so the reference barely swings around own nose
    /// while the pair separates - the range opening, or the reference swinging out of the
    /// rear hemisphere, is the honest resolution.</item>
    /// <item><b>Offensive aim</b> (guns passes, sandwich, pincer, barrel roll): the pass
    /// is flown through (inside the guns envelope) or the target has left the guns/missile
    /// solution (the aim error exceeds ~28°), where plain pursuit re-converges on it.</item>
    /// <item><b>Repositioning</b> (immelmann, split S, wingover): the heading has turned >=
    /// 135° from the start - the 180° turn is essentially made.</item>
    /// <item><b>Roll-based</b> (lag displacement roll, high-G barrel roll): a full ~360° of
    /// unwrapped roll (<see cref="Aircraft.RollAccum"/>) has been flown.</item>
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
            a.Airspeed > a.Model.StallSpeed * Tuning.Bfm.GainSpeedFraction || s.PsMargin > 0,

        // --- Defensive turns: the reference has swung around, the jet has turned away
        // from its committed entry heading, or (for a break) the range has opened. A
        // co-moving reference can hold the line-of-sight swing below 90° for many seconds
        // even while the pilot is turning as hard as the airframe allows, so the
        // heading-turn disjunct is the honest completion of a committed turn. The angle
        // is sized to what the airframe can actually turn inside the safety cap: a combat
        // spread (5 s) buys ~75°, the longer element turns a right angle. Where even that
        // lies past the cap (a 3 s break at altitude), the cap remains the backstop. ---
        ManeuverKind.Break or ManeuverKind.GunsDefense =>
            AwayFromStart(s, start) || HeadingFromStart(a, start) >= Math.PI / 2 ||
            s.Range - start.Range > 1_500,
        ManeuverKind.Notch =>
            AwayFromStart(s, start) || HeadingFromStart(a, start) >= Math.PI / 2,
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
        ManeuverKind.CombatSpread =>
            AwayFromStart(s, start) || HeadingFromStart(a, start) >= 5 * Math.PI / 12,
        ManeuverKind.DefensiveSplit or ManeuverKind.OffensiveSplit =>
            AwayFromStart(s, start) || HeadingFromStart(a, start) >= Math.PI / 2,

        // --- Offensive aim: the pass is flown through, or the target has left the ---
        // guns/missile solution (plain pursuit re-converges on it).
        ManeuverKind.HighSideGunsPass or ManeuverKind.BarrelRollAttack
            or ManeuverKind.Sandwich or ManeuverKind.Pincer =>
            s.Range < GunsEnvelopeRange ||
            Math.Abs(MathUtil.WrapAngle(s.Aspect + LeadAngle(s))) > OffSolutionTolerance,

        // --- Repositioning: the 180° turn is essentially made. ---
        ManeuverKind.Immelmann or ManeuverKind.SplitS or ManeuverKind.Wingover =>
            HeadingFromStart(a, start) >= 3 * Math.PI / 4,
        // A full roll is the high-G barrel roll's maneuver (the flight model self-rights
        // the last ~20°), so a completed roll is an exit alongside the 135° heading turn.
        ManeuverKind.HighGBarrelRoll =>
            HeadingFromStart(a, start) >= 3 * Math.PI / 4 || RollFromStart(s, start) >= RollCompletion,

        // --- Thach weave: the break is made / the attacker has passed. ---
        ManeuverKind.ThachWeave =>
            AwayFromStart(s, start) || HeadingFromStart(a, start) >= Math.PI / 2,

        // --- Roll-based: a full 360° roll is the maneuver (the cap is only a backstop). ---
        ManeuverKind.LagDisplacementRoll => RollFromStart(s, start) >= RollCompletion,

        _ => false,
    };

    /// <summary>How much unwrapped roll has been flown since the maneuver's entry (rad).</summary>
    private static double RollFromStart(BfmState s, BfmState start) =>
        Math.Abs(s.RollAccum - start.RollAccum);

    /// <summary>A completed 360° roll: the flight model self-rights the final ~20°.</summary>
    private const double RollCompletion = 2 * Math.PI - 0.35;

    /// <summary>
    /// Whether the reference has swung >= 90° around own nose since <paramref name="start"/>
    /// (the turn has paid off: the reference is on the beam or behind).
    /// </summary>
    private static bool AwayFromStart(BfmState s, BfmState start) =>
        Math.Abs(MathUtil.WrapAngle(s.Aspect - start.Aspect)) >= Math.PI / 2;

    /// <summary>How far own heading has turned from the maneuver's committed entry (rad).</summary>
    private static double HeadingFromStart(Aircraft a, BfmState start) =>
        Math.Abs(MathUtil.WrapAngle(a.Heading - start.Heading));
}

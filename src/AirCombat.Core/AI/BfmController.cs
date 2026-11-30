using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.AI;

/// <summary>
/// The closed-loop BFM (basic fighter maneuver) controller (T2.5b). Instead of the
/// open-loop fixed-duration profiles in <see cref="Maneuvers"/> — where "high yo-yo"
/// flies its scripted shape regardless of the fight — this computes the control commands
/// from the live <see cref="BfmState"/>: the geometry (aspect, angle-off, range,
/// elevation, closing/cross-track rates) and the energy (Ps, corner speed, margin).
///
/// <para><b>The laws.</b> A small set of guidance laws, each a pure function of the state:
/// <see cref="Aim"/> (pursuit/lead/lag — a proportional turn toward the aim point, which
/// is the reference led or lagged by the intercept angle), <see cref="BreakAway"/> (a
/// hard turn away from the threat), <see cref="ScissorsTurn"/> (a hard sustained turn
/// that trades energy for angle), <see cref="YoYo"/> (a wings-level climb/dive energy
/// conversion), <see cref="Roll"/> (a 360° roll that displaces the reference's lag
/// geometry), and <see cref="Reposition"/> (a 180° turn with a loop and a roll to
/// upright). <see cref="Commands"/> maps each <see cref="ManeuverKind"/> onto a law —
/// the kind stays the label for events and TacView; the commands come from the loop.</para>
///
/// <para><b>Energy management.</b> The turn command is proportional to the aim error and
/// saturates at the pilot's maximum; the flight model then resolves it against the G
/// limit, so a large error turns as hard as the airframe can and a small error turns
/// gently (bleeding less energy than a constant-max turn). The afterburner is lit only
/// when the jet is at or below its corner state (<see cref="BfmState.PsMargin"/> &lt; 0):
/// that both regains energy and — through the flight model's excess-energy check —
/// unlocks the instantaneous (harder) turn, while an energy-rich jet turns at the
/// sustained rate and bleeds. That is the closed loop the open-loop profiles lacked.</para>
///
/// <para><b>Honest sensing + determinism.</b> The state carries the caller's *estimates*
/// of the reference (a sensor contact's or a MAW's position/velocity), never truth; the
/// controller is a pure function of its inputs (no RNG, no sim access).</para>
/// </summary>
public static class BfmController
{
    /// <summary>
    /// Maximum commanded yaw rate (rad/s) — the pilot's limit, matching
    /// <see cref="Maneuvers"/>. The flight model resolves it against the G limit, so a
    /// saturated command means "turn as hard as the airframe can".
    /// </summary>
    public const double MaxTurn = 2.2;

    /// <summary>
    /// Turn P-gain (rad/s of commanded yaw per rad of aim error). A 15° error asks for
    /// ~0.5 rad/s — about the sustained-turn limit at 300 m/s — so only a large error
    /// saturates at <see cref="MaxTurn"/>; a small error turns gently and bleeds less.
    /// </summary>
    public const double TurnGain = 2.0;

    /// <summary>Maximum commanded climb/dive rate (m/s) — the maneuver profiles' ±150.</summary>
    public const double MaxClimb = 150.0;

    /// <summary>Roll rate for roll-based maneuvers (rad/s) — about the profiles' 360°-in-4-s.</summary>
    public const double MaxRoll = 2.0;

    /// <summary>
    /// Map a <see cref="ManeuverKind"/> (the label for events/TacView) onto its guidance
    /// law, computing the commands from the live <paramref name="s"/>. This is the
    /// closed-loop replacement for <see cref="Maneuvers.Commands"/> (whose fixed-duration
    /// profiles it supersedes): same <see cref="ControlCommands"/> shape, but the
    /// commands follow the fight instead of a clock.
    /// </summary>
    public static ControlCommands Commands(Aircraft a, BfmState s, ManeuverKind mode, int side = 0) => mode switch
    {
        // --- Offensive: drive at the target on the guns/missile solution (lead it). ---
        ManeuverKind.HighSideGunsPass => Aim(a, s, leadFactor: +1, climbBias: +80),
        ManeuverKind.BarrelRollAttack => BarrelRollAttack(a, s),
        ManeuverKind.Sandwich => Aim(a, s, leadFactor: +1, climbBias: side >= 0 ? +100 : -100),
        ManeuverKind.OffensiveSplit => Aim(a, s, leadFactor: +1, climbBias: +50),
        ManeuverKind.Pincer => Aim(a, s, leadFactor: +1),

        // --- Defensive: break away from the threat / bleed energy. ---
        ManeuverKind.CombatSpread => BreakAway(a, s, side, +50),
        ManeuverKind.DefensiveSplit => BreakAway(a, s, side, -100),
        // The breaker (+1) breaks away from the attacker and climbs; the straight (-1)
        // flies on to draw the attacker (the side selects the role, not a direction).
        ManeuverKind.ThachWeave => side > 0 ? BreakAway(a, s, 0, +100) : Aim(a, s, leadFactor: +1),
        ManeuverKind.Break => BreakAway(a, s, 0, a.Altitude > 3_000 ? -80 : +80),
        ManeuverKind.GunsDefense => BreakAway(a, s, 0, +100),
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
    /// requires, <c>Atan2(cross-track, closing)</c>. A crossing reference (≈ 0 closing)
    /// gets the full ±90° (aim at its future position); a fleeing reference gets no lead
    /// (pure pursuit — there is no intercept to aim at).
    /// </summary>
    public static double LeadAngle(BfmState s)
    {
        if (s.ClosingRate < -1.0) return 0.0; // fleeing: no intercept exists
        return MathUtil.Clamp(
            Math.Atan2(s.CrossTrackRate, Math.Max(1.0, s.ClosingRate)),
            -Math.PI / 2, Math.PI / 2);
    }

    /// <summary>
    /// Pursuit/lead/lag: turn toward the aim point — the reference's current position,
    /// led (or lagged) by <paramref name="leadFactor"/> × the intercept angle
    /// (0 = pure pursuit, +1 = full lead, -1 = full lag). The turn rate is proportional
    /// to the signed angle from the nose to the aim point, saturating at
    /// <see cref="MaxTurn"/>; the climb points the velocity vector at the reference's
    /// altitude (plus <paramref name="climbBias"/> for high/low side). The afterburner
    /// is lit only when the jet is at or below its corner state.
    /// </summary>
    public static ControlCommands Aim(Aircraft a, BfmState s, double leadFactor, double climbBias = 0)
    {
        var error = MathUtil.WrapAngle(s.Aspect + leadFactor * LeadAngle(s));
        var turn = MathUtil.Clamp(TurnGain * error, -MaxTurn, MaxTurn);
        var climb = MathUtil.Clamp(a.Airspeed * Math.Sin(s.Elevation) + climbBias, -MaxClimb, MaxClimb);
        return new()
        {
            Turn = turn,
            Climb = climb,
            Throttle = 1.0,
            Afterburner = s.PsMargin < 0, // energy-poor: burn fuel to keep up
        };
    }

    /// <summary>
    /// A hard break away from the threat: full-rate turn opposite the reference's bearing
    /// (or the element's assigned <paramref name="side"/>), with <paramref name="climb"/>
    /// to shed or gain altitude, full power — a break spends energy to buy separation.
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
    /// The scissors: a hard turn that keeps turning away from the reference, trading
    /// energy for angle until it is behind (the trigger logic ends the maneuver when the
    /// trade pays off). Part power, no afterburner — the bleed is the point.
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
    /// speed and altitude — the pure energy trade. Up sheds speed at part power; down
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
    /// it displaces the reference's lag geometry — an inbound missile overshoots —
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
    /// the direction of the turn — the roll changes aspect while driving in.
    /// </summary>
    public static ControlCommands BarrelRollAttack(Aircraft a, BfmState s)
    {
        var aim = Aim(a, s, leadFactor: +1);
        return new()
        {
            Turn = aim.Turn,
            Climb = aim.Climb,
            Roll = Math.Sign(aim.Turn) * MaxRoll,
            Throttle = aim.Throttle,
            Afterburner = aim.Afterburner,
        };
    }

    /// <summary>
    /// Rolling scissors: <see cref="ScissorsTurn"/> plus a 360° roll in the direction of
    /// the turn — the bleed with an aspect change.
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
}

using AirCombat.Core;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.AI;

/// <summary>
/// The pilot's control-shaping layer (pilot smoothing P2: split out of <see cref="Pilot"/>,
/// the <see cref="PilotRadio"/> pattern). <i>How</i> the pilot's steering and power
/// commands are shaped before they reach the flight model: the navigation path and the
/// evasion hard break ride one set of laws - a heading-error deadband, a retuned
/// proportional gain with derivative damping, and a command slew cap - and the throttle /
/// afterburner range comparisons become latch bands. The pre-P2 laws were a bare P loop
/// (gain 1.6 navigation, 3.0 evade) with per-tick range comparisons: the saturated,
/// twitchy command channel the twitch meter measures (CRR 58 reversals/aircraft-min at
/// the P0 baseline, 22% of airborne ticks pinned at the turn rails, throttle/AB popping
/// at every range boundary).
///
/// <para>The pilot owns one of these. The shaped paths call it for their turn command
/// (<see cref="ShapeNavTurn"/> / <see cref="ShapeEvadeTurn"/> - each channel keeps its own
/// previous error for the derivative term, so a state transition cannot feed one channel's
/// error into the other's damping) and for their power state (<see cref="ShapePower"/> -
/// the throttle/AB latch). Every shaped turn output also rides the G cap (<see
/// cref="CapForG"/>, pilot smoothing P6): while the pilot's G-awareness line is crossed
/// the commanded turn is bounded so the bank the flight model resolves it to stays within
/// the pilot's G tolerance - the jet stops riding above its own limit. The G cap now also
/// reaches the BFM maneuver execution path (<see cref="CapManeuverTurn"/>, the residual
/// G-LOC fix, 2026-12-16): a maneuver's turn command is bounded by the same tolerance, so
/// a maneuver eases off as the exposure clock fills instead of riding the 13 g ceiling to
/// a blackout. The maneuver still does <i>not</i> ride the deadband/gain/slew shaping
/// (principle 4: deliberate aggression is not smoothed) - only the physiological G limit
/// bounds its output. The two saturated override writers (the SAM break, the map boundary)
/// ride the physiological cap too (<see cref="CapOverrideTurn"/>, the FL400 G-LOC fix,
/// 2026-12-18 - the maneuver cap's precedent: the limit, not smoothing of deliberate
/// aggression); the remaining unshaped paths stay as they are - the stall/terrain safety
/// pull-ups, the landing flare, the loiter circle, the unconscious level flight, and the
/// manual seam: they are rare or feedforward, and the plan shapes the loop the meter shows
/// twitching, not every writer of a command.</para>
///
/// <para>No RNG is used here (the laws are a pure function of the error history), so this
/// layer never shifts the sim's RNG sequence (the battle dynamics stay deterministic).
/// The per-pilot state - the two previous errors and the power latches - is owned here
/// (D2a), clean and unit-testable in isolation.</para>
/// </summary>
internal sealed class PilotControlShaper
{
    private readonly Pilot _pilot;

    public PilotControlShaper(Pilot pilot) => _pilot = pilot;

    // The derivative term's state, one slot per channel (the navigation path and the
    // evasion hard break never share a previous error: a state transition - evade to
    // engage - must not feed the other channel's error jump into this one's damping).
    private double _navPrevError = double.NaN;
    private double _evadePrevError = double.NaN;

    // The power latch state (ShapePower): the latched throttle and afterburner, plus the
    // "seeded" flags. The first call seeds the latches from the pre-P2 boundary rules
    // (Tuning.Pilot.FullPowerRange / AbAfterburnerRange - the same first-fix precedent as
    // the track filter), so the battle's first tick sees the pre-P2 power state and the
    // latch only diverges from it inside the bands, from the second call on.
    private double _latchedThrottle = 0.6;
    private bool _latchedAfterburner;
    private bool _powerSeeded;

    /// <summary>
    /// Shapes the navigation path's turn command (the P2 nav channel): deadband, the
    /// retuned proportional gain with derivative damping, and the slew cap against the
    /// previous command. <paramref name="err"/> is the wrapped heading error (rad) - the
    /// caller wraps (the convention every steering site uses); <paramref name="dt"/> is
    /// the tick length (the derivative term and the slew step are per-second laws).
    /// </summary>
    internal double ShapeNavTurn(double err, double dt) =>
        Shape(err, dt, Tuning.Pilot.NavTurnGain, ref _navPrevError);

    /// <summary>
    /// Shapes the evasion path's turn command (the P2 evade channel - the hard-break
    /// fallback): the same laws at the evade gain (<see cref="Tuning.Pilot.EvadeTurnGain"/>).
    /// The emergency channel stays harder than navigation, but it keeps the same shaping -
    /// the last-degree chatter was the same disease there.
    /// </summary>
    internal double ShapeEvadeTurn(double err, double dt) =>
        Shape(err, dt, Tuning.Pilot.EvadeTurnGain, ref _evadePrevError);

    /// <summary>
    /// The shared steering law (both channels): the deadband holds heading (no command),
    /// the proportional + derivative terms shape the command, and the slew cap bounds the
    /// step from the previous command - the live <see cref="Pilot.TurnCommand"/>, whatever
    /// wrote it last (a shaped output, a maneuver, an override all slew the same way, so
    /// no path can whip the command between the rails in one tick). The result is clamped
    /// to the airframe's turn authority, as always.
    /// </summary>
    private double Shape(double err, double dt, double gain, ref double prevError)
    {
        // Deadband: inside it the error is track/sensor residual, not a bearing to
        // correct - hold heading. The law is continuous at the band's edge: the
        // proportional and derivative terms act on the error *beyond* the edge
        // (sign(err) * max(0, |err| - deadband)), so the command starts at zero and
        // grows smoothly from there. The pre-fix law fed the raw error into P, jumping
        // the command from 0 to gain*deadband the tick the error crossed the edge
        // (0.042 rad/s -> a ~55 degree bank step at cruise): a bang-bang limit cycle
        // wherever a setpoint bearing naturally sits at the boundary - the wingman's
        // station-bearing wag before the merge (the formation slot's lateral offset
        // subtends ~2 degrees at long range, right on the edge). The previous
        // effective error still updates (to zero inside the band), so re-entering or
        // leaving the band does not fire a stale derivative kick.
        var band = Tuning.Pilot.TurnDeadband;
        var beyond = Math.Abs(err) - band;
        if (beyond <= 0.0)
        {
            prevError = 0.0;
            return CapForG(Slew(0.0, dt));
        }

        var effective = Math.Sign(err) * beyond;
        var command = gain * effective;

        // Derivative damping: the error rate (rad/s) times the gain (s) is the command's
        // damping term (rad/s). A converging error (rate negative) pulls the command down
        // - the anticipation that stops the overshoot; the limit cycle's killer. The first
        // call has no previous error: pure P, no kick.
        if (!double.IsNaN(prevError))
            command += Tuning.Pilot.TurnDerivative * (effective - prevError) / dt;
        prevError = effective;

        return CapForG(Slew(command, dt));
    }

    /// <summary>
    /// The G cap (pilot smoothing P6): bound the commanded turn so the bank the flight
    /// model resolves it to stays within the pilot's current G tolerance - the jet stops
    /// riding above its own limit. The flight model resolves a turn command to a bank via
    /// <c>atan2(cmd * v, G)</c>; the cap mirrors that arithmetic in command space -
    /// <c>|cmd| &lt;= G * sqrt(tol^2 - 1) / v</c>, the command whose resolved bank's load
    /// factor is the tolerance at the current speed (the same v the flight model uses,
    /// floored at 1 m/s). It is a hard constraint re-asserted on the shaped output (the
    /// P3 closing-floor precedent), so no shaped path rides above the tolerance - the
    /// slew's step cap cannot whip a command back over it. Below the pilot's G-awareness
    /// line (<see cref="Pilot.GLocModerationActive"/>) the cap lifts and the rails bind -
    /// the T3.1a single-hard-maneuver model stays intact. The cap's entry points: the
    /// shaped outputs ride it directly; the BFM maneuver execution rides
    /// <see cref="CapManeuverTurn"/> (2026-12-16) and the two saturated override writers
    /// (the SAM break, the map boundary) ride <see cref="CapOverrideTurn"/> (2026-12-18) -
    /// all three keep their shaping off (principle 4), only the physiological limit
    /// bounds them - and a fourth, the output chokepoint <see cref="CapOutputTurn"/>
    /// (2026-12-18), re-asserts the cap on the live command once per tick after every
    /// writer has run: the safety net for the no-write state transitions (and any stale
    /// command) that would otherwise freeze a hard pull while the tolerance decays. The
    /// remaining unshaped paths (the stall/terrain safety, the landing flare, the loiter
    /// circle, the unconscious level flight, the manual seam) stay untouched at the writer;
    /// the chokepoint reaches them only while the G-awareness line is crossed, which those
    /// low-G paths do not do in normal flight. The maneuver *starts* the elevated exposure
    /// gates (<see cref="Maneuvers.SustainedTurn"/>), not this cap.
    /// </summary>
    private double CapForG(double command)
    {
        if (!_pilot.GLocModerationActive) return command;
        var v = Math.Max(1.0, _pilot.Aircraft.Airspeed);
        var tol = _pilot.GLocTolerance;
        var cmdMax = Math.Sqrt(Math.Max(0.0, tol * tol - 1.0)) * FlightModel.G / v;
        return Math.Clamp(command, -cmdMax, cmdMax);
    }

    /// <summary>
    /// The G cap applied to a BFM maneuver's turn command (the residual G-LOC fix,
    /// 2026-12-16). The maneuver-execution path (<see cref="Pilot.StepManeuver"/>) writes
    /// its command straight from <see cref="BfmController"/> and - until now - was the one
    /// writer the G cap did not reach (pilot-smoothing principle 4: the cap shaped the
    /// navigation/evasion paths, the maneuver gate shaped only a maneuver's *entry*). The
    /// G-LOC epidemic that survived P6 is exactly that gap: the post-P6 blackouts are
    /// maneuver-dominated (the trace: CombatSpread 55%, Wingover 30% of all blackouts),
    /// each riding the saturated turn up against the 13 g instantaneous ceiling - ~2x the
    /// pilot's 7-9 g threshold - for its whole committed window, with nothing easing the
    /// pull as the exposure clock filled. Five seconds of that is a blackout on its own.
    ///
    /// <para>This bounds the maneuver's <i>output command</i> by the same tolerance the
    /// shaped paths ride - the BFM law that computes the command is untouched (principle
    /// 4's "the laws are not altered" still holds; only the Pilot's application of it is
    /// bounded), and the deadband/gain/slew shaping stays off the maneuver (this is the
    /// physiological limit, not smoothing of deliberate aggression). A maneuver therefore
    /// flies hard while the exposure clock is low and eases toward the tolerance floor as
    /// it fills - graceful degradation instead of riding to blackout, the same "the pilot
    /// manages G the way a real pilot does" intent P6 established for the steering paths.
    /// The moderation line (<see cref="Pilot.GLocModerationActive"/>) gates it exactly as
    /// it does there: below it the maneuver is unbounded (a single hard pull still flies
    /// free); at or above it the command cannot resolve past the pilot's tolerance.</para>
    /// </summary>
    internal double CapManeuverTurn(double turn) => CapForG(turn);

    /// <summary>
    /// The G cap applied to the two saturated override writers - the SAM break and the map
    /// boundary (the FL400 G-LOC fix, 2026-12-18). Both write <c>err * 2.5</c> straight to
    /// the rails (uncapped by the P2 design: "the deliberately aggressive overrides stay as
    /// they are"), and both were the last 13 g pullers the blackout probe found: a jet that
    /// drifts out of the battle area (or breaks from a ground radar's envelope) at low
    /// altitude resolves its saturated command against the instantaneous ceiling - and at
    /// ~5 km the wing's lift limit (~13 g) sits far above the pilot's 7-9 g threshold, so
    /// the override rides the hard ceiling until the exposure clock fills and the pilot
    /// blacks out. The maneuver cap's precedent applies unchanged (principle 4: this is the
    /// physiological limit, not smoothing of deliberate aggression) - the override still
    /// flies its saturated command while the G-awareness line is below it, and eases toward
    /// the tolerance once it is crossed. The cap is <b>not</b> a no-op at the validation
    /// matrix's deployment altitudes (8-10 km): the ~6 g lift-limit figure is the
    /// corner-speed one - at engagement speed the dynamic pressure rises (the lift limit
    /// scales with v^2) and the hard ceiling binds above a low-skill pilot's 7-9 g
    /// tolerance there too. Measured 2026-12-18: F16vMig29 and SpitfirevBf109's 20-seed
    /// pins left band with the cap on and stayed out with it off (the chokepoint-off
    /// attribution) - the cap binds across the deployment envelope, FL400 (where it stops
    /// the blackouts) and 8-10 km (where it reshapes the engagements) alike, and both
    /// legs' subset pins were re-derived for it.
    /// </summary>
    internal double CapOverrideTurn(double turn) => CapForG(turn);

    /// <summary>
    /// The output chokepoint (the residual stale-command G-LOC fix, 2026-12-18): re-assert
    /// the G cap on the live turn command once per tick, after every writer in the state
    /// machine has run. The three capped entry points bound the command <i>as they write
    /// it</i> - but a few state transitions write <i>no</i> command at all (a Reform wingman
    /// that reaches its slot, the Loiter/Escort resumes, the <c>JoinMateElementTactic</c>
    /// hand-off), and on those ticks <see cref="Pilot.TurnCommand"/> keeps whatever the last
    /// active writer left there. When that writer's cap was computed against a <i>higher</i>
    /// tolerance - the exposure clock was lower when it last ran - the frozen command rides
    /// the old, harder ceiling while the tolerance decays toward the floor, and the jet pulls
    /// into a blackout with nothing easing it: <see cref="CapForG"/> never re-executes,
    /// because no writer runs. Measured 2026-12-18: the last of the 13 FL400 blackouts
    /// (seed 1000, an F-16 sitting in Reform) is exactly this - the turn frozen at 0.171
    /// (capped at tol 8.10) while tol decayed to the 3.50 floor, g pinned at 8.11 for ~4 s
    /// into a 5 s episode. Re-asserting the cap here makes the frozen command decay with the
    /// tolerance instead, so the invariant holds on every path, capped or stale: <b>no output
    /// command exceeds the current tolerance while moderation is active</b>. It is idempotent
    /// on the capped paths - the tolerance is fixed at the top of the tick's decision logic
    /// (<c>UpdateBody</c> runs UpdateGLoc before any writer), so re-capping at the same
    /// tick's tolerance is a true no-op - and it binds only while the pilot's G-awareness
    /// line is crossed, which the low-G paths it could reach (the landing flare, the loiter
    /// circle, the refuel track) do not do in normal flight: the commands it changes are the
    /// stale ones. But the stale-command case is not confined to blackouts - at the matrix's
    /// deployment altitudes a frozen hard turn distorts the trajectory instead of filling
    /// the exposure clock. Measured 2026-12-18 (the 20-seed attribution, chokepoint
    /// disabled): F22vSu35 and Fa18FvSurfaceGroup's pins recover in band while F16vMig29
    /// and SpitfirevBf109 stay out (CapOverrideTurn's bound) - the stale-command correction
    /// reshapes the 8v8 engagements' element-coordination moments, and all four legs' subset
    /// pins were re-derived for the shift. The manual seam returns before this point
    /// (<see cref="Pilot.Update"/>), so the player's stick is untouched.
    /// </summary>
    internal void CapOutputTurn() => _pilot.TurnCommand = CapForG(_pilot.TurnCommand);

    /// <summary>
    /// The slew cap: bound the step from the previous command (the live
    /// <see cref="Pilot.TurnCommand"/>) to <see cref="Tuning.Pilot.TurnSlewRate"/> * dt,
    /// then clamp to the rails. Every shaped output rides this - the deadband's zero
    /// included - so ramping down from a hard command is itself gradual.
    /// </summary>
    private double Slew(double command, double dt)
    {
        var maxStep = Tuning.Pilot.TurnSlewRate * dt;
        var prev = _pilot.TurnCommand;
        command = MathUtil.Clamp(command, prev - maxStep, prev + maxStep);
        return MathUtil.Clamp(command, -Pilot.MaxTurn, Pilot.MaxTurn);
    }

    /// <summary>
    /// Shapes the navigation path's power state: the full-power and afterburner boundary
    /// comparisons become latch bands - above the upper edge the state sets, below the
    /// lower edge it clears, inside the band the previous state holds (the pre-P2 law
    /// popped the throttle every tick a jittery range crossed the boundary; the meter's
    /// toggle count measures it). <paramref name="fuelReserveOk"/> is the caller's
    /// afterburner fuel gate - a hard constraint, not latched: a jet under reserve never
    /// cranks, whatever the latch holds.
    /// </summary>
    internal void ShapePower(double dist, bool fuelReserveOk)
    {
        var a = _pilot.Aircraft;

        // First call: seed the latches from the pre-P2 boundary rules, so the first tick
        // reproduces the pre-P2 power state exactly (the first-fix precedent).
        if (!_powerSeeded)
        {
            _latchedThrottle = dist > Tuning.Pilot.FullPowerRange ? 1.0 : 0.6;
            _latchedAfterburner = dist > Tuning.Pilot.AbAfterburnerRange;
            _powerSeeded = true;
        }

        // Full-power latch band: set above, clear below, hold inside.
        if (dist > Tuning.Pilot.FullPowerAbove) _latchedThrottle = 1.0;
        else if (dist < Tuning.Pilot.FullPowerBelow) _latchedThrottle = 0.6;
        a.Throttle = _latchedThrottle;

        // Afterburner latch band (the fuel gate is not latched - it always wins).
        if (dist > Tuning.Pilot.AbAfterburnerAbove) _latchedAfterburner = true;
        else if (dist < Tuning.Pilot.AbAfterburnerBelow) _latchedAfterburner = false;
        a.Afterburner = _latchedAfterburner && fuelReserveOk;
    }
}

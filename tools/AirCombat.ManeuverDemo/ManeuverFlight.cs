using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.ManeuverDemo;

/// <summary>
/// One tick of the flown trajectory: the pre-step BFM state and the commands the law
/// emitted for it, plus the post-step aircraft readings the report/ACMI render.
/// </summary>
/// <param name="Time">Seconds into the maneuver (the pilot's convention: time advances first).</param>
/// <param name="State">The BFM state the commands were computed from (pre-step).</param>
/// <param name="Commands">The law's commands for this tick.</param>
/// <param name="Pos">Position after the step.</param>
/// <param name="Heading">Heading after the step (rad).</param>
/// <param name="Altitude">Altitude after the step (m).</param>
/// <param name="Speed">Airspeed after the step (m/s).</param>
/// <param name="Bank">Bank after the step (rad).</param>
/// <param name="RollAttitude">Roll attitude after the step (rad, wrapped).</param>
/// <param name="LoadFactor">Bank-derived load factor after the step.</param>
/// <param name="AngleOfAttack">Angle of attack after the step (rad).</param>
/// <param name="ClimbRate">Climb rate after the step (m/s) - the ACMI pitch rides it.</param>
/// <param name="Fuel">Fuel after the step (kg).</param>
internal readonly record struct FlightSample(
    double Time,
    BfmState State,
    ControlCommands Commands,
    Vec3 Pos,
    double Heading,
    double Altitude,
    double Speed,
    double Bank,
    double RollAttitude,
    double LoadFactor,
    double AngleOfAttack,
    double ClimbRate,
    double Fuel);

/// <summary>
/// The result of flying one maneuver: the per-tick samples, the entry/exit readings, the
/// deltas the gallery report renders, and why the maneuver ended (the classified exit -
/// the geometry/energy condition that fired, or the safety cap).
/// </summary>
internal sealed record ManeuverResult(
    ManeuverKind Kind,
    EntrySpec Entry,
    IReadOnlyList<FlightSample> Samples,
    double Duration,
    string ExitReason,
    bool ExitedByCondition,
    // Entry readings.
    double EntrySpeed,
    double EntryAltitude,
    double EntryHeading,
    // Exit readings (the last sample's post-step state).
    double ExitSpeed,
    double ExitAltitude,
    double ExitHeading,
    // Deltas.
    double DeltaHeadingDeg,
    double DeltaAltitude,
    double DeltaSpeed,
    double PeakBankDeg,
    double PeakG,
    double PathLength,
    double RollExtentDeg,
    double AbSeconds,
    double MeanTurn,
    double MeanClimb,
    double FlownClimb,
    double MeanThrottle,
    BfmState StartState,
    BfmState EndState);

/// <summary>
/// The pure BFM harness: one standalone <see cref="Aircraft"/>, the law's
/// <see cref="BfmController.Commands"/> driving <see cref="FlightModel.Step"/> directly,
/// the genuine <see cref="BfmController.Durations"/> minimum/safety-cap and
/// <see cref="BfmController.ShouldExit"/> exit logic - no AI state machine, no sensors,
/// no weapons, and no <c>Pilot</c> G-cap shaper (the laws command raw; the flight model
/// resolves them against the airframe's limits). The loop mirrors the pilot's
/// <c>StepManeuver</c> ordering exactly: time advances, the state is computed, the
/// commands are emitted and applied (throttle/afterburner to the airframe, the channels
/// to the step), the exit is checked against the *pre-step* state with the committed
/// minimum duration, and the step integrates.
///
/// <para>The reference bandit is a fixed-velocity proxy (no law flies it): it translates
/// at its entry velocity forever, so the geometry evolves only through own motion and the
/// reference's constant velocity. That is the harness's contract - the laws read geometry
/// and energy, and a co-moving reference is the cleanest stage for each family's designed
/// picture (the frozen tail chase, the closing guns target).</para>
/// </summary>
internal static class ManeuverFlight
{
    /// <summary>The fixed timestep (s) - the simulation's tick.</summary>
    public const double Dt = 0.1;

    /// <summary>Runaway guard (s): no cataloged maneuver can approach this; it exists so
    /// a broken exit rule ends the run instead of hanging the gallery.</summary>
    private const double RunawayGuard = 120.0;

    /// <summary>
    /// Reset <paramref name="a"/> for <paramref name="kind"/>'s designed entry: wings
    /// level, the entry airspeed, a full tank (the mass is fuel-derived - a full tank
    /// keeps every maneuver's mass comparable), pristine integrity, engine on. Position
    /// and heading carry over (the gallery is one continuous flight); the reference is
    /// placed relative to the carried nose.
    /// </summary>
    public static (Vec3 RefPos, Vec3 RefVel) ResetForEntry(
        Aircraft a, ManeuverKind kind, EntrySpec spec, AircraftModel model)
    {
        a.Bank = 0;
        a.RollAttitude = 0;
        a.ClimbRate = 0;
        a.Speed = spec.Speed;
        a.Fuel = model.FuelCapacity;
        a.Integrity = 1.0;
        a.EngineOn = true;
        a.Alive = true;
        a.Landed = false;
        a.Throttle = 0.8;
        a.Afterburner = false;

        var refSpeed = Math.Max(0.0, spec.Speed + spec.RefSpeedDelta);
        var refVel = Vec3.FromHeading(a.Heading) * refSpeed;

        // The reference sits OffsetDeg off the degenerate axis (dead ahead / dead astern):
        // the laws pick their turn direction from sign(Aspect), and a reference exactly on
        // the axis leaves that sign ambiguous - it chatters every tick and the bank
        // oscillates instead of turning (the measured failure this offset fixes). A real
        // target is never exactly on the axis; the offset reproduces that.
        var refBearing = a.Heading + spec.OffsetDeg * Math.PI / 180.0
            + (spec.Ref == ReferencePlacement.Ahead ? 0.0 : Math.PI);
        var refPos = a.Pos + Vec3.FromHeading(refBearing) * spec.Range;
        return (refPos, refVel);
    }

    /// <summary>
    /// Fly <paramref name="kind"/> from its designed entry until its exit condition fires
    /// (after the committed minimum) or the safety cap bounds it. The caller resets the
    /// airframe and places the reference first (<see cref="ResetForEntry"/>), so the
    /// reference's entry state rides along for the ACMI export. Returns the full flight
    /// record: samples, deltas, and the classified exit.
    /// </summary>
    public static ManeuverResult Run(
        Aircraft a, ManeuverKind kind, EntrySpec spec, AircraftModel model,
        Weather weather, Vec3 refPos, Vec3 refVel, int sideOverride = 0)
    {
        var side = sideOverride != 0 ? sideOverride : spec.Side;
        var (minDuration, maxDuration) = BfmController.Durations(kind);
        var entryAltitude = a.Altitude;
        var entryHeading = a.Heading;

        var samples = new List<FlightSample>(512);
        var t = 0.0;
        var start = BfmState.Of(a, refPos, refVel);
        var pathLength = 0.0;
        var rollExtent = 0.0;
        var lastRawRoll = Deg(a.RollAttitude);
        var lastUnwrappedRoll = lastRawRoll;
        var peakBank = 0.0;
        var peakG = 0.0;
        var abSeconds = 0.0;
        var sumTurn = 0.0;
        var sumClimb = 0.0;
        var sumClimbFlown = 0.0;
        var sumThrottle = 0.0;
        var n = 0;
        var last = a.Pos;

        string exitReason = "runaway guard";
        var exitedByCondition = false;

        while (true)
        {
            // --- The pilot's StepManeuver ordering, mirrored exactly ---
            t += Dt;
            var s = BfmState.Of(a, refPos, refVel);
            var cmds = BfmController.Commands(a, s, kind, side);
            a.Throttle = cmds.Throttle;
            a.Afterburner = cmds.Afterburner;

            // The exit is checked against the pre-step state (the state the commands were
            // computed from), with the committed minimum keeping a just-started maneuver
            // from flapping - the same rule the pilot applies.
            var shouldExit = t >= maxDuration - 1e-9 ||
                (t >= minDuration - 1e-9 &&
                 BfmController.ShouldExit(a, s, kind, side, start, spec.Defense));

            // Step the flight model on the committed commands (the exiting tick still
            // flies - the command channels were written before the check, as in the pilot).
            FlightModel.Step(a, cmds.Turn, cmds.Climb, cmds.Roll, Dt, weather, groundHeight: 0);
            refPos = refPos + refVel * Dt;

            // --- Recordings ---
            pathLength += (a.Pos - last).Length;
            last = a.Pos;
            var rawRoll = Deg(a.RollAttitude);
            var delta = rawRoll - lastRawRoll;
            if (delta > 180.0) delta -= 360.0;
            else if (delta < -180.0) delta += 360.0;
            lastUnwrappedRoll += delta;
            lastRawRoll = rawRoll;
            rollExtent = Math.Max(rollExtent, Math.Abs(lastUnwrappedRoll));
            peakBank = Math.Max(peakBank, Math.Abs(Deg(a.Bank)));
            peakG = Math.Max(peakG, a.LoadFactor);
            if (a.Afterburner) abSeconds += Dt;
            sumTurn += Math.Abs(cmds.Turn);
            sumClimb += Math.Abs(cmds.Climb);
            sumClimbFlown += a.ClimbRate;
            sumThrottle += cmds.Throttle;
            n++;

            samples.Add(new FlightSample(
                t, s, cmds, a.Pos, a.Heading, a.Altitude, a.Airspeed,
                a.Bank, a.RollAttitude, a.LoadFactor, a.AngleOfAttack, a.ClimbRate, a.Fuel));

            if (shouldExit)
            {
                exitedByCondition = t < maxDuration - 1e-9;
                exitReason = exitedByCondition
                    ? ClassifyExit(a, s, kind, side, start, spec.Defense)
                    : CapReason(a, s, kind, side, start, maxDuration);
                break;
            }
            if (t >= RunawayGuard) break;
            if (!a.Alive || a.Landed)
            {
                exitReason = "aircraft lost (crash/landed) - harness safety stop";
                break;
            }
        }

        var end = samples[^1];
        return new ManeuverResult(
            kind, spec, samples, t, exitReason, exitedByCondition,
            spec.Speed, entryAltitude, entryHeading,
            end.Speed, end.Altitude, end.Heading,
            Deg(MathUtil.WrapAngle(end.Heading - entryHeading)),
            end.Altitude - entryAltitude,
            end.Speed - spec.Speed,
            peakBank, peakG, pathLength, rollExtent, abSeconds,
            sumTurn / n, sumClimb / n, sumClimbFlown / n, sumThrottle / n,
            start, end.State);
    }

    /// <summary>
    /// The gallery's inter-maneuver spacing: fly <paramref name="seconds"/> of straight-and-
    /// level flight from the aircraft's current (post-exit) state, so the Tacview ground track
    /// shows a clean gap between segments instead of back-to-back maneuvers. This is the
    /// pilot's neutral resolved physically, not a snapshot: wings level (no turn/roll command,
    /// the bank eases to zero and the jet rolls out), climb zeroed (the climb rate converges
    /// to zero - level off, holding the altitude it reaches), and the throttle that balances
    /// thrust = drag at the live speed, so the speed is <i>held</i> rather than bleeding toward
    /// the setting's glide equilibrium (a fixed part-throttle would let a 540 m/s exit coast
    /// down for the whole gap).
    ///
    /// <para>The speed-hold throttle solves exactly, no search: <see cref="FlightModel.ClimbAuthority"/>
    /// is linear in throttle (thrust = FullPowerThrust * throttle, drag independent of it), so the
    /// level-flight setting - the zero crossing of (T - D)/(m*g) - is <c>ca0 / (ca0 - ca1)</c> from
    /// two evaluations (at throttle 0 and 1), which reduces to drag / FullPowerThrust. Re-solved
    /// every tick so a small drift self-corrects. Returns the per-tick samples (the same
    /// <see cref="FlightSample"/> shape a maneuver produces); <c>State</c> is left default - the
    /// gap flies no law against no reference, so the ACMI writer renders the jet alone.</para>
    /// </summary>
    public static IReadOnlyList<FlightSample> Cruise(
        Aircraft a, Weather weather, double seconds)
    {
        var ticks = Math.Max(1, (int)Math.Round(seconds / Dt));
        var samples = new List<FlightSample>(ticks + 1);
        var t = 0.0;
        for (var i = 0; i < ticks; i++)
        {
            t += Dt;
            // Straight and level: the throttle that holds the current speed (thrust = drag),
            // climb zeroed (level off), wings level (no turn/roll). ClimbAuthority is linear in
            // throttle, so the level-flight setting is the two-point zero crossing:
            // throttle = ca0 / (ca0 - ca1) = drag / FullPowerThrust. The denominator is
            // -FullPowerThrust/(m*g) < 0 with the engine on (a dead engine -> 0, coast).
            var ca0 = FlightModel.ClimbAuthority(a, 0.0, weather);
            var ca1 = FlightModel.ClimbAuthority(a, 1.0, weather);
            var denom = ca0 - ca1;
            var throttle = Math.Abs(denom) < 1e-9 ? 0.0 : Math.Clamp(ca0 / denom, 0.0, 1.0);
            var cmds = new ControlCommands
            {
                Turn = 0.0,
                Climb = 0.0,
                Roll = 0.0,
                Throttle = throttle,
                Afterburner = false,
            };
            a.Throttle = cmds.Throttle;
            a.Afterburner = cmds.Afterburner;
            FlightModel.Step(a, cmds.Turn, cmds.Climb, cmds.Roll, Dt, weather, groundHeight: 0);
            samples.Add(new FlightSample(
                t, default, cmds, a.Pos, a.Heading, a.Altitude, a.Airspeed,
                a.Bank, a.RollAttitude, a.LoadFactor, a.AngleOfAttack, a.ClimbRate, a.Fuel));
        }
        return samples;
    }

    private static double Deg(double rad) => rad * 180.0 / Math.PI;

    // --- Exit classification -----------------------------------------------------------

    /// <summary>
    /// Which condition of <see cref="BfmController.ShouldExit"/> fired, in the family's
    /// own terms (the gallery report's exit line). Mirrors the exit switch's structure -
    /// the first disjunct that holds is the reason.
    /// </summary>
    private static string ClassifyExit(
        Aircraft a, BfmState s, ManeuverKind kind, int side, BfmState start, bool defense)
    {
        switch (kind)
        {
            case ManeuverKind.HighYoYo:
                return a.Airspeed <= Tuning.Bfm.MergeSpeedFraction * a.Model.MaxSpeed
                    ? $"merge resolved: {a.Airspeed:F0} m/s at/below the {Tuning.Bfm.MergeSpeedFraction * a.Model.MaxSpeed:F0} m/s merge line"
                    : s.PsMargin < 0
                        ? "energy spent: below corner (PsMargin < 0)"
                        : "merge no longer a problem (trigger complement)";

            case ManeuverKind.HighYoYoDefense or ManeuverKind.Pitchback:
                return a.Airspeed < a.Model.MaxSpeed * 0.7
                    ? $"speed goal met: {a.Airspeed:F0} m/s below 0.7*MaxSpeed ({a.Model.MaxSpeed * 0.7:F0} m/s)"
                    : "energy spent: below corner (PsMargin < 0)";

            case ManeuverKind.LowYoYo or ManeuverKind.UnloadedExtension:
                return a.Airspeed > a.Model.StallSpeed * Tuning.Bfm.GainSpeedFraction
                    ? $"speed goal met: {a.Airspeed:F0} m/s above the 1.5*StallSpeed gain line ({a.Model.StallSpeed * Tuning.Bfm.GainSpeedFraction:F0} m/s)"
                    : "energy restored: above corner (PsMargin > 0)";

            case ManeuverKind.Break or ManeuverKind.GunsDefense:
                var swing = Math.Abs(MathUtil.WrapAngle(s.Aspect - start.Aspect));
                return swing >= Math.PI / 2
                    ? $"reference swung {Deg(swing):F0}° (>= 90° - the break paid off)"
                    : $"range opened {s.Range - start.Range:F0} m (> 1.5 km)";

            case ManeuverKind.Notch:
                return $"reference swung {Deg(Math.Abs(MathUtil.WrapAngle(s.Aspect - start.Aspect))):F0}° (the missile is behind - the notch paid off)";

            case ManeuverKind.Scissors or ManeuverKind.FlatScissors
                or ManeuverKind.RollingScissors or ManeuverKind.DefensiveSpiral:
                var swing2 = Math.Abs(MathUtil.WrapAngle(s.Aspect - start.Aspect));
                if (swing2 >= Math.PI / 2)
                    return $"reference swung {Deg(swing2):F0}° (>= 90° - the trade paid off)";
                return defense && !BfmController.DefenseTrigger(a, s)
                    ? "defensive trigger no longer holds (the threat swung out of the rear hemisphere or the range opened)"
                    : "exit condition met";

            case ManeuverKind.DefensiveSplit or ManeuverKind.CombatSpread or ManeuverKind.OffensiveSplit:
                return $"reference swung {Deg(Math.Abs(MathUtil.WrapAngle(s.Aspect - start.Aspect))):F0}° (>= 90°)";

            case ManeuverKind.HighSideGunsPass or ManeuverKind.BarrelRollAttack
                or ManeuverKind.Sandwich or ManeuverKind.Pincer:
                return s.Range < BfmController.GunsEnvelopeRange
                    ? $"flown through the guns envelope: range {s.Range:F0} m < {BfmController.GunsEnvelopeRange:F0} m"
                    : $"target left the solution: aim error {Deg(Math.Abs(MathUtil.WrapAngle(s.Aspect + BfmController.LeadAngle(s)))):F0}° > {Deg(BfmController.OffSolutionTolerance):F0}°";

            case ManeuverKind.Immelmann or ManeuverKind.SplitS
                or ManeuverKind.Wingover or ManeuverKind.HighGBarrelRoll:
                return $"180° made: heading turned {Deg(Math.Abs(MathUtil.WrapAngle(a.Heading - start.Heading))):F0}° (>= 135°)";

            case ManeuverKind.ThachWeave:
                return $"reference swung {Deg(Math.Abs(MathUtil.WrapAngle(s.Aspect - start.Aspect))):F0}° (the breaker's leg paid off)";

            default:
                return "exit condition met";
        }
    }

    /// <summary>
    /// The safety-cap exit: what the maneuver had achieved when the clock bounded it
    /// (the cap is the model's answer for an exit that never fires - the report names the
    /// achieved geometry so a cap exit reads as a measurement, not a failure).
    /// </summary>
    private static string CapReason(
        Aircraft a, BfmState s, ManeuverKind kind, int side, BfmState start, double maxDuration)
    {
        var achieved = kind switch
        {
            ManeuverKind.Immelmann or ManeuverKind.SplitS
                or ManeuverKind.Wingover or ManeuverKind.HighGBarrelRoll =>
                $"heading turned {Deg(Math.Abs(MathUtil.WrapAngle(a.Heading - start.Heading))):F0}° of the 135° exit threshold",
            ManeuverKind.Break or ManeuverKind.GunsDefense
                or ManeuverKind.Scissors or ManeuverKind.FlatScissors
                or ManeuverKind.RollingScissors or ManeuverKind.DefensiveSpiral =>
                $"reference swung {Deg(Math.Abs(MathUtil.WrapAngle(s.Aspect - start.Aspect))):F0}° of the 90° exit threshold",
            ManeuverKind.Notch =>
                $"reference swung {Deg(Math.Abs(MathUtil.WrapAngle(s.Aspect - start.Aspect))):F0}° of the 90° exit threshold (the beam hold is clock-bounded)",
            ManeuverKind.LagDisplacementRoll =>
                "the roll ran its course (a pure roll cannot swing the aspect - the clock ends it)",
            _ => $"speed {a.Airspeed:F0} m/s, altitude {a.Altitude:F0} m",
        };
        return $"safety cap ({maxDuration:F1} s): {achieved}";
    }
}
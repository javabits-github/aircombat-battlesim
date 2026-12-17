using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Pins the pilot-smoothing P2 control-shaping laws (the <see cref="PilotControlShaper"/>
/// collaborator) arithmetically, in isolation: the heading-error deadband, the retuned
/// proportional gains with derivative damping, the command slew cap, and the throttle /
/// afterburner latch bands - the plan's verification list ("the shaper's laws unit
/// tested in isolation: deadband, damping, slew, latch"). The constants are the
/// <see cref="Tuning.Pilot"/> model values (pinned by <see cref="TuningRegistryTests"/>);
/// the behavioral consequence rides the twitch meter's ceilings and the golden; these are
/// the direct law pins. The callers write the shaped command back to
/// <see cref="Pilot.TurnCommand"/> (the way NavigateTo does) - the slew window rides the
/// live command - and the tick is the sim's 0.1 s cadence.
/// </summary>
public class PilotControlShaperTests
{
    private const double Dt = 0.1; // the sim's tick (s)

    private static (Pilot pilot, Aircraft aircraft, PilotControlShaper shaper) NewShapedPilot()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        return (pilot, a, new PilotControlShaper(pilot));
    }

    // --- The deadband ----------------------------------------------------------------

    [Fact]
    public void The_Deadband_Holds_Heading_Inside_The_Band()
    {
        var (_, _, shaper) = NewShapedPilot();

        // 1.7 / 1.9 degrees inside the 2 degree band: hold heading - the error is
        // track/sensor residual, not a bearing to correct.
        Assert.Equal(0.0, shaper.ShapeNavTurn(1.7 * Math.PI / 180.0, Dt), 9);
        Assert.Equal(0.0, shaper.ShapeNavTurn(-1.9 * Math.PI / 180.0, Dt), 9);

        // Just outside (2.1 degrees), on a fresh channel (the calls above left a
        // derivative history): the continuous deadband acts on the error *beyond* the
        // edge - 0.1 degrees = 0.001745 rad - so the command starts at zero and grows
        // smoothly (1.2 * 0.001745 = 0.002094 rad/s), not at the old edge jump
        // (1.2 * 2.1 degrees = 0.044 rad/s). The slew cap does not bind.
        var (_, _, shaper2) = NewShapedPilot();
        var band = Tuning.Pilot.TurnDeadband;
        var justOutside = 2.1 * Math.PI / 180.0;
        Assert.Equal(Tuning.Pilot.NavTurnGain * (justOutside - band), shaper2.ShapeNavTurn(justOutside, Dt), 9);

        // Continuity at the edge: exactly on the band the command is zero (the old law
        // also returned zero inside; the fix is that crossing the edge no longer jumps).
        var (_, _, shaper3) = NewShapedPilot();
        Assert.Equal(0.0, shaper3.ShapeNavTurn(band, Dt), 9);
        Assert.True(Math.Abs(shaper3.ShapeNavTurn(band + 1e-9, Dt)) < 1e-8);

        // Symmetric on the negative edge.
        var (_, _, shaper4) = NewShapedPilot();
        Assert.Equal(-Tuning.Pilot.NavTurnGain * (justOutside - band),
            shaper4.ShapeNavTurn(-justOutside, Dt), 9);
    }

    [Fact]
    public void The_Deadband_Ramps_Down_Through_The_Slew_Cap()
    {
        var (pilot, _, shaper) = NewShapedPilot();

        // A hard command (say a maneuver just ended) ramps down to the deadband's zero
        // through the slew cap - no snap: 0.6 rad/s per tick at the 0.1 s cadence.
        pilot.TurnCommand = 2.0;
        var cmd = shaper.ShapeNavTurn(0.5 * Math.PI / 180.0, Dt); // inside the band -> 0
        Assert.Equal(2.0 - Tuning.Pilot.TurnSlewRate * Dt, cmd, 9); // 1.4, not 0
        pilot.TurnCommand = cmd;
        cmd = shaper.ShapeNavTurn(0.5 * Math.PI / 180.0, Dt);
        Assert.Equal(2.0 - 2 * Tuning.Pilot.TurnSlewRate * Dt, cmd, 9); // 0.8
    }

    // --- The proportional gains + derivative damping -----------------------------------

    [Fact]
    public void The_P_Gains_Converge_To_The_Pinned_Values()
    {
        var (pilot, _, shaper) = NewShapedPilot();

        // A constant error: the derivative term is zero (the error is not moving), so
        // the command converges to gain * (error - deadband). The nav gain 1.2 at
        // 0.5 rad -> 1.2 * (0.5 - 2 deg) = 0.558 rad/s.
        var err = 0.5;
        var effective = err - Tuning.Pilot.TurnDeadband;
        var cmd = 0.0;
        for (var i = 0; i < 20; i++)
            pilot.TurnCommand = cmd = shaper.ShapeNavTurn(err, Dt); // the write-back NavigateTo does
        Assert.Equal(Tuning.Pilot.NavTurnGain * effective, cmd, 9);

        // The evade channel on a fresh pilot: same law, its own gain (2.0 at 0.5 rad
        // -> 2.0 * 0.465 = 0.930 rad/s).
        var (pilot2, _, shaper2) = NewShapedPilot();
        cmd = 0.0;
        for (var i = 0; i < 20; i++)
            pilot2.TurnCommand = cmd = shaper2.ShapeEvadeTurn(err, Dt);
        Assert.Equal(Tuning.Pilot.EvadeTurnGain * effective, cmd, 9);
    }

    [Fact]
    public void The_Derivative_Damps_A_Converging_Error_And_Opposes_A_Diverging_One()
    {
        var (pilot, _, shaper) = NewShapedPilot();

        // Converge to a steady command (err 0.6 -> 1.2 * (0.6 - 2 deg) = 0.678 rad/s),
        // writing the command back so the slew window tracks the live command.
        var band = Tuning.Pilot.TurnDeadband;
        var cmd = 0.0;
        for (var i = 0; i < 20; i++)
            pilot.TurnCommand = cmd = shaper.ShapeNavTurn(0.6, Dt);
        Assert.Equal(Tuning.Pilot.NavTurnGain * (0.6 - band), cmd, 9);

        // The error starts closing (0.6 -> 0.58): the effective error is beyond the
        // deadband, so its rate is the raw rate (-0.02 / dt): the derivative term pulls
        // the command down - the anticipation that stops the overshoot.
        var closing = Tuning.Pilot.NavTurnGain * (0.58 - band)
                    + Tuning.Pilot.TurnDerivative * (-0.02 / Dt);
        cmd = shaper.ShapeNavTurn(0.58, Dt);
        Assert.Equal(closing, cmd, 9);

        // The error reverses and opens (0.58 -> 0.60): the derivative term pushes the
        // command up - above the pure P for 0.60.
        var opening = Tuning.Pilot.NavTurnGain * (0.60 - band)
                    + Tuning.Pilot.TurnDerivative * (0.02 / Dt);
        cmd = shaper.ShapeNavTurn(0.60, Dt);
        Assert.Equal(opening, cmd, 9);
        Assert.True(opening > Tuning.Pilot.NavTurnGain * (0.60 - band));
    }

    [Fact]
    public void The_First_Call_Runs_Pure_P_No_Derivative_Kick()
    {
        var (_, _, shaper) = NewShapedPilot();

        // The first call has no previous error: pure P on the error beyond the deadband,
        // slew-limited from rest - a spurious derivative kick on tick one would be a whip
        // of its own.
        var cmd = shaper.ShapeNavTurn(0.5, Dt);
        var pureP = Tuning.Pilot.NavTurnGain * (0.5 - Tuning.Pilot.TurnDeadband);
        Assert.Equal(Math.Min(pureP, Tuning.Pilot.TurnSlewRate * Dt), cmd, 9);
    }

    [Fact]
    public void The_Two_Channels_Keep_Separate_Derivative_State()
    {
        var (pilot, _, shaper) = NewShapedPilot();

        // The nav channel settles on err 0.6 (its derivative state: effective 0.6 - band).
        for (var i = 0; i < 20; i++)
            pilot.TurnCommand = shaper.ShapeNavTurn(0.6, Dt);

        // The evade channel's first call at err 0.5, slew window wide open: pure P at the
        // evade gain on the error beyond the deadband (2.0 * (0.5 - 2 deg) = 0.930 rad/s)
        // - not damped by the nav channel's error history. If the two shared a previous
        // error, the derivative term would read (effective difference)/0.1 and pull it down.
        pilot.TurnCommand = 0.5;
        var cmd = shaper.ShapeEvadeTurn(0.5, Dt);
        Assert.Equal(Tuning.Pilot.EvadeTurnGain * (0.5 - Tuning.Pilot.TurnDeadband), cmd, 9);
    }

    // --- The slew cap -------------------------------------------------------------------

    [Fact]
    public void The_Slew_Cap_Bounds_The_Command_Step_Every_Tick()
    {
        var (pilot, _, shaper) = NewShapedPilot();

        // A rail-level error (raw P far past the rails): the command climbs at exactly
        // the slew rate, one bounded step per tick - it cannot reach the rails in one
        // tick, however bad the setpoint.
        var maxStep = Tuning.Pilot.TurnSlewRate * Dt; // 0.6 rad/s
        var cmd = shaper.ShapeNavTurn(2.2, Dt); // raw 1.2 * 2.2 = 2.64, past the rails
        Assert.Equal(maxStep, cmd, 9);
        pilot.TurnCommand = cmd;
        cmd = shaper.ShapeNavTurn(2.2, Dt);
        Assert.Equal(2 * maxStep, cmd, 9);
        pilot.TurnCommand = cmd;
        cmd = shaper.ShapeNavTurn(2.2, Dt);
        Assert.Equal(3 * maxStep, cmd, 9);
        pilot.TurnCommand = cmd;
        cmd = shaper.ShapeNavTurn(2.2, Dt);
        Assert.Equal(Pilot.MaxTurn, cmd, 9); // 2.4 would overshoot - clamped to the 2.2 rail
    }

    // --- The throttle / afterburner latch bands -----------------------------------------

    [Fact]
    public void The_FullPower_Latch_Holds_Inside_The_Band()
    {
        var (_, a, shaper) = NewShapedPilot();

        // First call: seeded by the pre-P2 boundary (2 100 m > 2 000 -> full power),
        // even though 2 100 m sits inside the latch band.
        shaper.ShapePower(2_100, fuelReserveOk: true);
        Assert.Equal(1.0, a.Throttle, 9);

        // Inside the band: the previous state holds (the pre-P2 law popped here every
        // tick a jittery range crossed 2 000 m).
        shaper.ShapePower(2_000, fuelReserveOk: true);
        Assert.Equal(1.0, a.Throttle, 9);

        // Below the band: military power. Inside again: hold. Above: full.
        shaper.ShapePower(1_500, fuelReserveOk: true);
        Assert.Equal(0.6, a.Throttle, 9);
        shaper.ShapePower(2_000, fuelReserveOk: true);
        Assert.Equal(0.6, a.Throttle, 9);
        shaper.ShapePower(2_500, fuelReserveOk: true);
        Assert.Equal(1.0, a.Throttle, 9);
    }

    [Fact]
    public void The_Afterburner_Latch_Holds_Inside_Its_Band()
    {
        var (_, a, shaper) = NewShapedPilot();

        // First call: seeded by the pre-P2 boundary (12 000 m > 10 000 -> crank).
        shaper.ShapePower(12_000, fuelReserveOk: true);
        Assert.True(a.Afterburner);

        // Inside the ±500 m band: hold (on). Below: clear. Inside: hold (off). Above: set.
        shaper.ShapePower(10_000, fuelReserveOk: true);
        Assert.True(a.Afterburner);
        shaper.ShapePower(9_000, fuelReserveOk: true);
        Assert.False(a.Afterburner);
        shaper.ShapePower(10_000, fuelReserveOk: true);
        Assert.False(a.Afterburner);
        shaper.ShapePower(11_000, fuelReserveOk: true);
        Assert.True(a.Afterburner);
    }

    [Fact]
    public void The_Fuel_Gate_Is_Not_Latched_It_Always_Wins()
    {
        var (_, a, shaper) = NewShapedPilot();

        // Latch on (above the band), then the fuel reserve drops under the crank gate:
        // the afterburner clears immediately - the gate is a hard constraint, not a
        // latched state.
        shaper.ShapePower(12_000, fuelReserveOk: true);
        Assert.True(a.Afterburner);
        shaper.ShapePower(12_000, fuelReserveOk: false);
        Assert.False(a.Afterburner);

        // Fuel back: the latch still holds - the crank returns without a new boundary
        // crossing.
        shaper.ShapePower(12_000, fuelReserveOk: true);
        Assert.True(a.Afterburner);
    }
}

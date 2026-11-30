using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Vectors;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the closed-loop BFM controller (<see cref="BfmController"/>, T2.5b). The
/// controller computes its commands from the live <see cref="BfmState"/> — the geometry
/// and energy of the engagement — instead of a fixed-duration profile, so these tests
/// pin the guidance laws: pursuit/lead/lag aim (the proportional turn and the intercept
/// lead angle), the climb law, the energy-managed afterburner policy, and the per-maneuver
/// mapping. The controller is a pure function of its inputs (no RNG, no sim access), so
/// every expected value below is computed by hand from the geometry.
/// </summary>
public class BfmControllerTests
{
    /// <summary>
    /// A conventional jet at <paramref name="pos"/>. <see cref="BfmState.Of"/> and the
    /// controller read only the aircraft's own state, so no sim is needed.
    /// </summary>
    private static Aircraft NewAircraft(Vec3 pos, double heading = 0,
        double speed = 300, double climbRate = 0) => new(1)
    {
        Callsign = "Test",
        Faction = Faction.Blue,
        Model = ConvModel(),
        Loadout = new Loadout(),
        Pos = pos,
        Heading = heading,
        Speed = speed,
        ClimbRate = climbRate,
        Fuel = 3_000,
        Integrity = 1.0,
        EngineOn = true,
    };

    // --- Pursuit / lead / lag (the Aim law) ----------------------------------------

    [Fact]
    public void Pursuit_Turns_Toward_The_Reference_And_Saturates_On_The_Beam()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000)); // facing north, 300 m/s

        // On the right beam: a 90° error saturates the proportional turn at the max.
        var right = BfmState.Of(a, new Vec3(5_000, 0, 8_000), new Vec3(0, -300, 0));
        Assert.Equal(BfmController.MaxTurn, BfmController.Aim(a, right, leadFactor: 0).Turn, 6);

        // On the left beam: the mirror image.
        var left = BfmState.Of(a, new Vec3(-5_000, 0, 8_000), new Vec3(0, -300, 0));
        Assert.Equal(-BfmController.MaxTurn, BfmController.Aim(a, left, leadFactor: 0).Turn, 6);

        // Due ahead: no error, no turn.
        var ahead = BfmState.Of(a, new Vec3(0, 5_000, 8_000), new Vec3(0, -300, 0));
        Assert.Equal(0.0, BfmController.Aim(a, ahead, leadFactor: 0).Turn, 6);
    }

    [Fact]
    public void A_Small_Angle_Off_Turns_Proportionally_Not_At_Max()
    {
        // The reference 10° off the nose, moving with own (no closing, no cross-track):
        // the turn is TurnGain × the error — well below the max, so a small error turns
        // gently instead of at full G (the closed loop the open-loop profiles lacked).
        var a = NewAircraft(new Vec3(0, 0, 8_000));
        var pos = new Vec3(Math.Sin(10 * Math.PI / 180), Math.Cos(10 * Math.PI / 180), 0) * 5_000;
        var s = BfmState.Of(a, a.Pos + pos, a.Velocity);

        var expected = BfmController.TurnGain * 10 * Math.PI / 180; // ≈ 0.349 rad/s
        var cmds = BfmController.Aim(a, s, leadFactor: 0);
        Assert.Equal(expected, cmds.Turn, 3);
        Assert.True(Math.Abs(cmds.Turn) < BfmController.MaxTurn);
    }

    [Fact]
    public void Lead_Aims_Ahead_Of_A_Crossing_Reference()
    {
        // The reference 45° off the nose, crossing the line of sight (zero closing) at
        // 300 m/s: the intercept lead is Atan2(424, 1) ≈ 90° — aim at its future
        // position. The three guidance laws must differ: pursuit aims at the current
        // position (45° error → 1.57 rad/s), lead aims 90° further (saturates at the
        // max), and lag aims behind (−45° error → −1.57 rad/s).
        var a = NewAircraft(new Vec3(0, 0, 8_000)); // facing north
        var s = BfmState.Of(a, new Vec3(3_535.5, 3_535.5, 8_000), new Vec3(300, 0, 0));

        Assert.Equal(Math.PI / 4, s.Aspect, 6);          // 45° off the nose
        Assert.Equal(0.0, s.ClosingRate, 6);            // crossing, not closing
        Assert.Equal(424.26, s.CrossTrackRate, 1);      // sweeping to the right

        var lead = BfmController.LeadAngle(s);
        Assert.Equal(Math.PI / 2 - Math.Atan(1.0 / 424.26), lead, 6); // ≈ 89.9°

        var pursuit = BfmController.Aim(a, s, leadFactor: 0);
        var leadCmds = BfmController.Aim(a, s, leadFactor: +1);
        var lag = BfmController.Aim(a, s, leadFactor: -1);

        Assert.Equal(2.0 * Math.PI / 4, pursuit.Turn, 3);   // 1.57 rad/s
        Assert.Equal(BfmController.MaxTurn, leadCmds.Turn, 6); // saturated
        Assert.Equal(2.0 * (Math.PI / 4 - lead), lag.Turn, 3); // ≈ −1.57 rad/s
    }

    [Fact]
    public void A_Fleeing_Reference_Gets_Pure_Pursuit_No_Lead()
    {
        // The reference 45° off the nose, fleeing (negative closing): no intercept
        // exists, so the lead angle is zero and "lead" degrades to pure pursuit —
        // aiming behind a fleeing target would be wrong.
        var a = NewAircraft(new Vec3(0, 0, 8_000));
        var s = BfmState.Of(a, new Vec3(3_535.5, 3_535.5, 8_000), new Vec3(0, 500, 0)); // fleeing north

        Assert.True(s.ClosingRate < -1.0);
        Assert.Equal(0.0, BfmController.LeadAngle(s), 9);

        var pursuit = BfmController.Aim(a, s, leadFactor: 0);
        var lead = BfmController.Aim(a, s, leadFactor: +1);
        Assert.Equal(pursuit.Turn, lead.Turn, 9); // identical: the lead is zero
    }

    // --- Climb (the vertical law) ----------------------------------------------------

    [Fact]
    public void Climb_Points_The_Velocity_Vector_At_The_Reference_S_Altitude()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000)); // 300 m/s level

        // 45° above: the climb component of a velocity aimed at it is 300·sin(45°) ≈
        // 212 m/s — clamped to the max.
        var above = BfmState.Of(a, new Vec3(0, 5_000, 13_000), a.Velocity);
        Assert.Equal(BfmController.MaxClimb, BfmController.Aim(a, above, 0).Climb, 3);

        // 45° below: the mirror image (a dive).
        var below = BfmState.Of(a, new Vec3(0, 5_000, 3_000), a.Velocity);
        Assert.Equal(-BfmController.MaxClimb, BfmController.Aim(a, below, 0).Climb, 3);

        // Level: no vertical error, no climb.
        var level = BfmState.Of(a, new Vec3(0, 5_000, 8_000), a.Velocity);
        Assert.Equal(0.0, BfmController.Aim(a, level, 0).Climb, 6);
    }

    [Fact]
    public void A_Climb_Bias_Shapes_The_Pass_High_Side()
    {
        // A level reference with a +80 m/s bias (the high-side guns pass): the climb is
        // the bias even with no vertical geometry.
        var a = NewAircraft(new Vec3(0, 0, 8_000));
        var s = BfmState.Of(a, new Vec3(0, 5_000, 8_000), a.Velocity);
        Assert.Equal(80.0, BfmController.Aim(a, s, 0, climbBias: +80).Climb, 6);
    }

    // --- Energy management (the afterburner policy) ----------------------------------

    [Fact]
    public void An_Energy_Poor_Jet_Lights_The_Afterburner_An_Energy_Rich_One_Does_Not()
    {
        // At 8 km the conventional test airframe's corner speed is ≈ 188 m/s: at 150 m/s
        // the jet is below it (PsMargin < 0) and at 300 m/s above it (PsMargin > 0).
        var poor = NewAircraft(new Vec3(0, 0, 8_000), speed: 150);
        var rich = NewAircraft(new Vec3(0, 0, 8_000), speed: 300);
        var sPoor = BfmState.Of(poor, new Vec3(0, 5_000, 8_000), poor.Velocity);
        var sRich = BfmState.Of(rich, new Vec3(0, 5_000, 8_000), rich.Velocity);

        Assert.True(sPoor.PsMargin < 0);
        Assert.True(sRich.PsMargin > 0);

        // The afterburner is lit only when the jet must regain energy. (Through the
        // flight model's excess-energy check this is also what unlocks the
        // instantaneous turn: the energy-poor jet buys a hard turn with the AB.)
        Assert.True(BfmController.Aim(poor, sPoor, 0).Afterburner);
        Assert.False(BfmController.Aim(rich, sRich, 0).Afterburner);
    }

    // --- The maneuver mapping (Commands) ---------------------------------------------

    [Fact]
    public void YoYos_Convert_Energy_Wings_Level()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000));
        var s = BfmState.Of(a, new Vec3(5_000, 5_000, 8_000), a.Velocity);

        var high = BfmController.Commands(a, s, ManeuverKind.HighYoYo);
        Assert.Equal(BfmController.MaxClimb, high.Climb, 6);
        Assert.Equal(0.5, high.Throttle, 6);
        Assert.False(high.Afterburner);

        var low = BfmController.Commands(a, s, ManeuverKind.LowYoYo);
        Assert.Equal(-BfmController.MaxClimb, low.Climb, 6);
        Assert.Equal(1.0, low.Throttle, 6);
        Assert.True(low.Afterburner);
    }

    [Fact]
    public void A_Break_Turns_Away_From_The_Threat()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000)); // 8 km: the break dives out

        // The threat on the right beam: break to the left, full power.
        var s = BfmState.Of(a, new Vec3(5_000, 0, 8_000), new Vec3(0, -300, 0));
        var cmds = BfmController.Commands(a, s, ManeuverKind.Break);
        Assert.Equal(-BfmController.MaxTurn, cmds.Turn, 6);
        Assert.True(cmds.Afterburner);

        // An element-assigned side overrides the geometry: +1 breaks right even with the
        // threat on the right.
        Assert.Equal(BfmController.MaxTurn, BfmController.BreakAway(a, s, side: +1).Turn, 6);
    }

    [Fact]
    public void Scissors_Turn_Hard_Away_At_Part_Power()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000));
        var s = BfmState.Of(a, new Vec3(5_000, 0, 8_000), new Vec3(0, -300, 0)); // threat on the right

        var cmds = BfmController.Commands(a, s, ManeuverKind.Scissors);
        Assert.Equal(-BfmController.MaxTurn, cmds.Turn, 6); // away (left)
        Assert.Equal(0.5, cmds.Throttle, 6);                // part power: the bleed is the point
        Assert.False(cmds.Afterburner);

        // Flat scissors: the same turn, wings level.
        Assert.Equal(0.0, BfmController.Commands(a, s, ManeuverKind.FlatScissors).Climb, 6);
    }

    [Fact]
    public void The_Dispatcher_Maps_The_Attack_And_Formation_Kinds()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000));
        var s = BfmState.Of(a, new Vec3(0, 5_000, 8_000), a.Velocity); // level reference ahead

        // High-side guns pass: no turn (on the nose) but the +80 m/s high-side bias.
        var pass = BfmController.Commands(a, s, ManeuverKind.HighSideGunsPass);
        Assert.Equal(0.0, pass.Turn, 6);
        Assert.Equal(80.0, pass.Climb, 6);

        // Thach weave: the breaker (+1) breaks away; the straight (-1) flies on to draw
        // the attacker.
        Assert.Equal(-BfmController.MaxTurn, BfmController.Commands(a, s, ManeuverKind.ThachWeave, side: +1).Turn, 6);
        Assert.Equal(0.0, BfmController.Commands(a, s, ManeuverKind.ThachWeave, side: -1).Turn, 6);

        // None: the idle cruise.
        var none = BfmController.Commands(a, s, ManeuverKind.None);
        Assert.Equal(ControlCommands.None, none);
    }

    // --- Contract ----------------------------------------------------------------------

    [Fact]
    public void The_Controller_Is_Deterministic()
    {
        var a = NewAircraft(new Vec3(1_000, 2_000, 8_000), heading: 1.2, speed: 350, climbRate: 40);
        var s = BfmState.Of(a, new Vec3(6_000, 9_000, 10_500), new Vec3(-120, 80, -5));

        var c1 = BfmController.Commands(a, s, ManeuverKind.Scissors);
        var c2 = BfmController.Commands(a, s, ManeuverKind.Scissors);

        Assert.Equal(c1.Turn, c2.Turn);
        Assert.Equal(c1.Climb, c2.Climb);
        Assert.Equal(c1.Roll, c2.Roll);
        Assert.Equal(c1.Throttle, c2.Throttle);
        Assert.Equal(c1.Afterburner, c2.Afterburner);
    }
}

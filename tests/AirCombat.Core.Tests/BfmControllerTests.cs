using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Vectors;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the closed-loop BFM controller (<see cref="BfmController"/>, T2.5b). The
/// controller computes its commands from the live <see cref="BfmState"/> - the geometry
/// and energy of the engagement - instead of a fixed-duration profile, so these tests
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
        // the turn is TurnGain x the error - well below the max, so a small error turns
        // gently instead of at full G (the closed loop the open-loop profiles lacked).
        var a = NewAircraft(new Vec3(0, 0, 8_000));
        var pos = new Vec3(Math.Sin(10 * Math.PI / 180), Math.Cos(10 * Math.PI / 180), 0) * 5_000;
        var s = BfmState.Of(a, a.Pos + pos, a.Velocity);

        var expected = BfmController.TurnGain * 10 * Math.PI / 180; // ~ 0.349 rad/s
        var cmds = BfmController.Aim(a, s, leadFactor: 0);
        Assert.Equal(expected, cmds.Turn, 3);
        Assert.True(Math.Abs(cmds.Turn) < BfmController.MaxTurn);
    }

    [Fact]
    public void Lead_Aims_Ahead_Of_A_Crossing_Reference()
    {
        // The reference 45° off the nose, crossing the line of sight (zero closing) at
        // 300 m/s: the intercept lead is Atan2(424, 1) ~ 90° - aim at its future
        // position. The three guidance laws must differ: pursuit aims at the current
        // position (45° error -> 1.57 rad/s), lead aims 90° further (saturates at the
        // max), and lag aims behind (-45° error -> -1.57 rad/s).
        var a = NewAircraft(new Vec3(0, 0, 8_000)); // facing north
        var s = BfmState.Of(a, new Vec3(3_535.5, 3_535.5, 8_000), new Vec3(300, 0, 0));

        Assert.Equal(Math.PI / 4, s.Aspect, 6);          // 45° off the nose
        Assert.Equal(0.0, s.ClosingRate, 6);            // crossing, not closing
        Assert.Equal(424.26, s.CrossTrackRate, 1);      // sweeping to the right

        var lead = BfmController.LeadAngle(s);
        Assert.Equal(Math.PI / 2 - Math.Atan(1.0 / 424.26), lead, 6); // ~ 89.9°

        var pursuit = BfmController.Aim(a, s, leadFactor: 0);
        var leadCmds = BfmController.Aim(a, s, leadFactor: +1);
        var lag = BfmController.Aim(a, s, leadFactor: -1);

        Assert.Equal(2.0 * Math.PI / 4, pursuit.Turn, 3);   // 1.57 rad/s
        Assert.Equal(BfmController.MaxTurn, leadCmds.Turn, 6); // saturated
        Assert.Equal(2.0 * (Math.PI / 4 - lead), lag.Turn, 3); // ~ -1.57 rad/s
    }

    [Fact]
    public void A_Fleeing_Reference_Gets_Pure_Pursuit_No_Lead()
    {
        // The reference 45° off the nose, fleeing (negative closing): no intercept
        // exists, so the lead angle is zero and "lead" degrades to pure pursuit -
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

        // 45° above: the climb component of a velocity aimed at it is 300*sin(45°) ~
        // 212 m/s - clamped to the max.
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
        // At 8 km the conventional test airframe's corner speed is ~ 188 m/s: at 150 m/s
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

        // Wings level: neither leg commands a turn (the pure energy trade).
        var high = BfmController.Commands(a, s, ManeuverKind.HighYoYo);
        Assert.Equal(0.0, high.Turn, 6);

        // U12: the up-leg's climb scales with the energy above corner - at 300 m/s the jet
        // is above corner but below the merge line, so it climbs at a fraction of the max
        // (not the fixed 150 the old law commanded). Part power (the margin affords the
        // shed), no afterburner (the climb is the shed).
        Assert.True(high.Climb > 0.0 && high.Climb < BfmController.MaxClimb,
            $"a sub-merge jet must climb at a fraction of the max, got {high.Climb}");
        Assert.Equal(Tuning.Bfm.PartPowerThrottle, high.Throttle, 6);
        Assert.False(high.Afterburner);

        var low = BfmController.Commands(a, s, ManeuverKind.LowYoYo);
        Assert.Equal(0.0, low.Turn, 6);

        // U12: the down-leg's dive scales with the speed deficit - at 300 m/s (above the
        // 1.5*stall gain line) the deficit is zero, so the dive eases to the floor. Full
        // throttle; the afterburner stays dark (the jet is energy-rich - it does not earn
        // the burn; the AB only lights below corner).
        Assert.True(low.Climb < 0.0);
        Assert.Equal(1.0, low.Throttle, 6);
        Assert.False(low.Afterburner);
    }

    [Fact]
    public void The_Yo_Yos_Scale_With_The_Energy_State()
    {
        // U12: the same kind at two energy states flies two command signatures - the
        // fight varies the maneuver, not a seed's (principle 2: the laws are pure
        // functions of the state, so these are deterministic pins). The reference is a
        // level jet 5 km ahead (the laws are wings-level; the geometry only makes the
        // state well-defined). ConvModel: MaxSpeed 590 (merge line 472), stall 130
        // (gain line 195).
        var rich = NewAircraft(new Vec3(0, 0, 8_000), speed: 500); // above the merge line
        var poor = NewAircraft(new Vec3(0, 0, 8_000), speed: 150); // below the ~186 m/s corner
        var richS = BfmState.Of(rich, new Vec3(5_000, 5_000, 8_000), rich.Velocity);
        var poorS = BfmState.Of(poor, new Vec3(5_000, 5_000, 8_000), poor.Velocity);
        var stall = poor.Model.StallSpeed;
        var gainLine = Tuning.Bfm.GainSpeedFraction * stall;
        var refDeficit = (Tuning.Bfm.GainSpeedFraction - 1.0) * stall;

        // Up-leg, above the merge line: the energy margin at the merge line is the
        // intensity reference, so the climb is the full max (the ratio saturates at 1).
        // Part power - the margin affords the shed - and no afterburner (the climb is
        // the shed).
        var richUp = BfmController.YoYo(rich, richS, up: true);
        Assert.Equal(BfmController.MaxClimb, richUp.Climb, 6);
        Assert.Equal(Tuning.Bfm.PartPowerThrottle, richUp.Throttle, 6);
        Assert.False(richUp.Afterburner);

        // Up-leg, below corner: the climb is the floor's share (the energy cannot
        // support more), and the throttle goes to full - the jet is already in trouble
        // (the family's exit backstop ends it soon after). Still no AB: the climb is
        // the shed, never the burn.
        var poorUp = BfmController.YoYo(poor, poorS, up: true);
        Assert.Equal(Tuning.Bfm.EnergyIntensityFloor * BfmController.MaxClimb, poorUp.Climb, 6);
        Assert.Equal(1.0, poorUp.Throttle, 6);
        Assert.False(poorUp.Afterburner);

        // Down-leg, above the gain line: the deficit is zero, so the dive eases to the
        // floor's share; full throttle, AB dark (an extending jet that has regained its
        // energy flies the dive out on military power).
        var richDown = BfmController.YoYo(rich, richS, up: false);
        Assert.Equal(-Tuning.Bfm.EnergyIntensityFloor * BfmController.MaxClimb, richDown.Climb, 6);
        Assert.Equal(1.0, richDown.Throttle, 6);
        Assert.False(richDown.Afterburner);

        // Down-leg, below corner (and below the gain line): the deficit is the speed
        // below the gain line, the dive deepens with it, and the AB lights - the
        // recovery leg earns its burn below corner.
        var poorDown = BfmController.YoYo(poor, poorS, up: false);
        var deficit = Math.Max(0.0, gainLine - poor.Airspeed);
        var expectedIntensity = Math.Clamp(deficit / refDeficit, Tuning.Bfm.EnergyIntensityFloor, 1.0);
        Assert.Equal(-BfmController.MaxClimb * expectedIntensity, poorDown.Climb, 6);
        Assert.Equal(1.0, poorDown.Throttle, 6);
        Assert.True(poorDown.Afterburner);

        // The scaling is real, not a re-pin of the old fixed shape: the two states'
        // commands differ on both legs.
        Assert.True(richUp.Climb > poorUp.Climb);
        Assert.True(poorDown.Climb < richDown.Climb);
    }

    [Fact]
    public void Repositions_Scale_The_Climb_And_Decouple_The_Roll()
    {
        // U12 shape fixes + scaling. The climb-carrying repositions fly wings level
        // (roll 0 - the old continuous roll tumbled RollAttitude past 90°, where the
        // flight model's cos(RollAttitude) factor collapsed and then inverted the climb
        // command mid-maneuver), the climb scales with the energy margin, and the
        // wingover is an arc (climb while the margin holds, dive once spent) - no longer
        // a flat rolling turn byte-identical to the high-G barrel roll.
        var rich = NewAircraft(new Vec3(0, 0, 8_000), speed: 500); // above the merge line
        var poor = NewAircraft(new Vec3(0, 0, 8_000), speed: 150); // below corner
        var refPos = new Vec3(5_000, 0, 8_000);                    // threat on the right beam
        var richS = BfmState.Of(rich, refPos, rich.Velocity);
        var poorS = BfmState.Of(poor, refPos, poor.Velocity);

        // The immelmann (climb-carrying): wings level, the climb scales with the margin -
        // the full max above the merge line, the floor's share below corner. Full
        // throttle; the afterburner couples to the margin (the rich jet's pays for the
        // maneuver, the poor one's does not).
        var richImm = BfmController.Commands(rich, richS, ManeuverKind.Immelmann);
        Assert.Equal(BfmController.MaxClimb, richImm.Climb, 6);
        Assert.Equal(0.0, richImm.Roll, 6); // decoupled: no tumble, full climb authority
        Assert.Equal(1.0, richImm.Throttle, 6);
        Assert.False(richImm.Afterburner);

        var poorImm = BfmController.Commands(poor, poorS, ManeuverKind.Immelmann);
        Assert.Equal(Tuning.Bfm.EnergyIntensityFloor * BfmController.MaxClimb, poorImm.Climb, 6);
        Assert.Equal(0.0, poorImm.Roll, 6);
        Assert.True(poorImm.Afterburner);

        // The split S: the same scaling, mirrored (a dive), wings level.
        var richSplit = BfmController.Commands(rich, richS, ManeuverKind.SplitS);
        Assert.Equal(-BfmController.MaxClimb, richSplit.Climb, 6);
        Assert.Equal(0.0, richSplit.Roll, 6);

        // The wingover's arc: climb while the margin holds (the rich jet climbs over),
        // dive once spent (the poor jet - below corner - dives on the speed deficit).
        // Same kind, two energy states, opposite signs: the scaling is the shape.
        var richWing = BfmController.Commands(rich, richS, ManeuverKind.Wingover);
        var poorWing = BfmController.Commands(poor, poorS, ManeuverKind.Wingover);
        Assert.Equal(BfmController.MaxClimb, richWing.Climb, 6);
        Assert.True(poorWing.Climb < 0, $"the spent-margin wingover must dive, got {poorWing.Climb}");
        Assert.Equal(0.0, richWing.Roll, 6);
        Assert.Equal(0.0, poorWing.Roll, 6);

        // The high-G barrel roll keeps its continuous roll - the roll IS the maneuver -
        // and its climb is zero (no authority to fight). Distinct from the wingover in
        // both channels (the 2026-12-26 defect: the two were byte-identical).
        var roll = BfmController.Commands(rich, richS, ManeuverKind.HighGBarrelRoll);
        Assert.Equal(0.0, roll.Climb, 6);
        Assert.NotEqual(0.0, roll.Roll, 6);
        Assert.NotEqual(richWing.Climb, roll.Climb);
    }

    [Fact]
    public void A_Break_Turns_Away_From_The_Threat()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000)); // 8 km: the break dives out

        // The threat on the right beam: break to the left.
        var s = BfmState.Of(a, new Vec3(5_000, 0, 8_000), new Vec3(0, -300, 0));
        var cmds = BfmController.Commands(a, s, ManeuverKind.Break);
        Assert.Equal(-BfmController.MaxTurn, cmds.Turn, 6);

        // U12: the afterburner couples to the energy state. At 300 m/s - above the
        // airframe's corner at 8 km - the margin pays for the bleed, so the break flies
        // on military power (the turn still saturates: the flight model's excess-energy
        // check unlocks the instantaneous turn on speed alone, AB or not).
        Assert.False(cmds.Afterburner);

        // A jet below its corner is the exception: the break is the emergency channel -
        // it never idles, and here it lights the AB (the margin cannot pay).
        var poor = NewAircraft(new Vec3(0, 0, 8_000), speed: 150);
        var poorS = BfmState.Of(poor, new Vec3(5_000, 0, 8_000), new Vec3(0, -300, 0));
        Assert.True(BfmController.BreakAway(poor, poorS).Afterburner);

        // An element-assigned side overrides the geometry: +1 breaks right even with the
        // threat on the right.
        Assert.Equal(BfmController.MaxTurn, BfmController.BreakAway(a, s, side: +1).Turn, 6);
    }

    [Fact]
    public void The_Notch_Flies_Perpendicular_And_Holds_The_Beam()
    {
        // T4.3(d): the notch law - turn toward the away-side beam proportional to how
        // far the aspect still is from it, then hold it (the radial velocity the radar
        // seeker sees collapses toward zero; the PN command dies with the closing speed).
        var a = NewAircraft(new Vec3(0, 0, 8_000)); // facing north

        // Head-on: π/2 short of the beam - the notch starts as hard as a break (the away
        // side), level, full power (the hold is flown hot, like the break).
        var headOn = BfmState.Of(a, new Vec3(0, 5_000, 8_000), new Vec3(0, -300, 0));
        var c = BfmController.Commands(a, headOn, ManeuverKind.Notch);
        Assert.Equal(-BfmController.MaxTurn, c.Turn, 6);
        Assert.Equal(0.0, c.Climb, 6);   // level: an aspect maneuver, not an energy trade
        Assert.Equal(1.0, c.Throttle, 6);
        Assert.True(c.Afterburner);

        // Quartering (45° off the nose): proportional - TurnGain*(π/4), not saturated.
        var quarter = BfmState.Of(a, new Vec3(3_535.5, 3_535.5, 8_000), new Vec3(0, -300, 0));
        var cq = BfmController.Commands(a, quarter, ManeuverKind.Notch);
        Assert.Equal(-BfmController.TurnGain * (Math.PI / 4), cq.Turn, 6);
        Assert.True(Math.Abs(cq.Turn) < BfmController.MaxTurn, "a quartering aspect must not saturate");

        // On the beam: hold - wings straight through the notch.
        var beam = BfmState.Of(a, new Vec3(5_000, 0, 8_000), new Vec3(0, -300, 0));
        Assert.Equal(0.0, BfmController.Commands(a, beam, ManeuverKind.Notch).Turn, 6);

        // Past the beam (the missile swinging behind): still hold - never turn back
        // toward the missile.
        var past = BfmState.Of(a, new Vec3(4_045, -2_939, 8_000), new Vec3(0, -300, 0)); // aspect ~126°
        Assert.Equal(0.0, BfmController.Commands(a, past, ManeuverKind.Notch).Turn, 6);

        // The mirror side: a missile on the left beam turns the notch the other way.
        var left = BfmState.Of(a, new Vec3(-3_535.5, 3_535.5, 8_000), new Vec3(0, -300, 0));
        Assert.Equal(BfmController.TurnGain * (Math.PI / 4), BfmController.Commands(a, left, ManeuverKind.Notch).Turn, 6);
    }

    [Fact]
    public void Scissors_Turn_Hard_Away_At_Part_Power()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000));
        var s = BfmState.Of(a, new Vec3(5_000, 0, 8_000), new Vec3(0, -300, 0)); // threat on the right

        var cmds = BfmController.Commands(a, s, ManeuverKind.Scissors);
        Assert.Equal(-BfmController.MaxTurn, cmds.Turn, 6); // away (left)
        Assert.Equal(Tuning.Bfm.PartPowerThrottle, cmds.Throttle, 6); // part power: the bleed is the point
        Assert.False(cmds.Afterburner);

        // U12: a jet at/below its corner in a saturated scissors stalls itself, so it
        // runs full power + the AB there (the survival response - the scissors' exit
        // ends it; the defensive selection already routes an energy-poor jet to the flat
        // scissors or the extension, so this binds mostly in the transient).
        var poor = NewAircraft(new Vec3(0, 0, 8_000), speed: 150);
        var poorS = BfmState.Of(poor, new Vec3(5_000, 0, 8_000), new Vec3(0, -300, 0));
        var poorCmds = BfmController.Commands(poor, poorS, ManeuverKind.Scissors);
        Assert.Equal(1.0, poorCmds.Throttle, 6);
        Assert.True(poorCmds.Afterburner);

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

    // --- Exit conditions (T2.5c: the closed loop ends a maneuver on geometry, not a clock) ---

    /// <summary>A BfmState with the given fields (the rest at neutral defaults).</summary>
    private static BfmState State(double range, double aspect, double closing = 0,
        double crossTrack = 0, double psMargin = 0, double heading = 0) => new()
    {
        Range = range,
        Aspect = aspect,
        ClosingRate = closing,
        CrossTrackRate = crossTrack,
        PsMargin = psMargin,
        Heading = heading,
    };

    [Fact]
    public void Energy_Maneuvers_Exit_When_The_Speed_Goal_Is_Met()
    {
        // ConvModel: MaxSpeed 590, stall 130. The DoEngage merge yo-yo fires at
        // > 0.8*MaxSpeed (= 472); the DoEvade shed at > 0.7*MaxSpeed (= 413); the gain
        // (low yo-yo / extension) at < 1.5*stall (= 195). Each exit is the complement of
        // its trigger, so a finished maneuver is not re-started on the next tick.
        var fast = NewAircraft(new Vec3(0, 0, 8_000), speed: 500);
        var moderate = NewAircraft(new Vec3(0, 0, 8_000), speed: 470);
        var shed = NewAircraft(new Vec3(0, 0, 8_000), speed: 400);
        var slow = NewAircraft(new Vec3(0, 0, 8_000), speed: 150);
        var recovered = NewAircraft(new Vec3(0, 0, 8_000), speed: 200);
        var s = State(3_000, 0.5);

        // Still too fast (both triggers hold): keep shedding.
        Assert.False(BfmController.ShouldExit(fast, s, ManeuverKind.HighYoYo, 0, s));
        Assert.False(BfmController.ShouldExit(fast, s, ManeuverKind.HighYoYoDefense, 0, s));
        // Shed below the merge line: done.
        Assert.True(BfmController.ShouldExit(moderate, s, ManeuverKind.HighYoYo, 0, s));
        // 470 is still above the DoEvade shed line (413): that maneuver keeps running,
        // while the merge yo-yo (line 472) is done.
        Assert.False(BfmController.ShouldExit(moderate, s, ManeuverKind.HighYoYoDefense, 0, s));
        Assert.True(BfmController.ShouldExit(shed, s, ManeuverKind.HighYoYoDefense, 0, s));
        // Still too slow (the gain trigger holds): keep gaining.
        Assert.False(BfmController.ShouldExit(slow, s, ManeuverKind.LowYoYo, 0, s));
        // Back above the gain line: done.
        Assert.True(BfmController.ShouldExit(recovered, s, ManeuverKind.LowYoYo, 0, s));
        Assert.True(BfmController.ShouldExit(recovered, s, ManeuverKind.UnloadedExtension, 0, s));
    }

    [Fact]
    public void Defensive_Turns_Exit_When_The_Reference_Swings_Around()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000)); // facing north
        // The threat started on the right beam (+90°). After a 90° left turn it is due
        // behind (+180°): the aspect has rotated 90° - the turn has paid off.
        var start = State(2_000, Math.PI / 2);
        var onBeam = State(2_500, Math.PI / 2 + 0.3);  // 17° of rotation: not yet
        var behind = State(3_000, Math.PI);            // 90° of rotation: exit

        foreach (var kind in new[] { ManeuverKind.Scissors, ManeuverKind.FlatScissors,
            ManeuverKind.RollingScissors, ManeuverKind.DefensiveSpiral,
            ManeuverKind.DefensiveSplit, ManeuverKind.CombatSpread,
            ManeuverKind.OffensiveSplit, ManeuverKind.ThachWeave, ManeuverKind.Notch })
        {
            Assert.False(BfmController.ShouldExit(a, onBeam, kind, 0, start), $"{kind}: 17° is not 90°");
            Assert.True(BfmController.ShouldExit(a, behind, kind, 0, start), $"{kind}: 90° should exit");
        }
    }

    [Fact]
    public void A_Break_Also_Exits_When_The_Range_Opens_Up()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000));
        var start = State(1_000, Math.PI / 2);
        var opened = State(2_600, Math.PI / 2); // +1.6 km of separation, same aspect
        var notYet = State(2_000, Math.PI / 2); // +1.0 km: not enough
        Assert.True(BfmController.ShouldExit(a, opened, ManeuverKind.Break, 0, start));
        Assert.True(BfmController.ShouldExit(a, opened, ManeuverKind.GunsDefense, 0, start));
        Assert.False(BfmController.ShouldExit(a, notYet, ManeuverKind.Break, 0, start));

        // The notch (T4.3(d)) does *not* exit on a range opening: its job is to hold the
        // beam while the missile lives (the safety cap bounds a single hold, and the pilot
        // re-selects it while the threat persists), so a transient range opening while the
        // missile is still inbound must not end it - the missile behind (the swing-around,
        // pinned above) is the honest resolution.
        Assert.False(BfmController.ShouldExit(a, opened, ManeuverKind.Notch, 0, start));
    }

    [Fact]
    public void Attack_Maneuvers_Exit_When_The_Pass_Is_Flown_Through_Or_The_Target_Leaves()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000));
        // On solution (aim error 0: the reference ahead, no cross-track) at 800 m - the
        // pass is developing: no exit.
        var onSolution = State(800, 0.0, closing: 300);
        foreach (var kind in new[] { ManeuverKind.HighSideGunsPass, ManeuverKind.BarrelRollAttack,
            ManeuverKind.Sandwich, ManeuverKind.Pincer })
            Assert.False(BfmController.ShouldExit(a, onSolution, kind, 0, onSolution), $"{kind}: still developing");

        // Flown through (inside the guns envelope): exit.
        var through = State(400, 0.0, closing: 300);
        Assert.True(BfmController.ShouldExit(a, through, ManeuverKind.HighSideGunsPass, 0, onSolution));

        // The target has left the solution (aim error > 28°): exit - pursuit re-converges.
        var left = State(800, 0.6, closing: 300);
        Assert.True(BfmController.ShouldExit(a, left, ManeuverKind.BarrelRollAttack, 0, onSolution));
    }

    [Fact]
    public void Repositioning_Exits_When_The_Heading_Has_Turned_Around()
    {
        var turned90 = NewAircraft(new Vec3(0, 0, 8_000), heading: Math.PI / 2);
        var turned135 = NewAircraft(new Vec3(0, 0, 8_000), heading: 3 * Math.PI / 4);
        var start = State(5_000, 0.5, heading: 0);

        foreach (var kind in new[] { ManeuverKind.Immelmann, ManeuverKind.SplitS,
            ManeuverKind.Wingover, ManeuverKind.HighGBarrelRoll })
        {
            Assert.False(BfmController.ShouldExit(turned90, start, kind, 0, start), $"{kind}: 90° is not 135°");
            Assert.True(BfmController.ShouldExit(turned135, start, kind, 0, start), $"{kind}: 135° should exit");
        }
    }

    [Fact]
    public void The_Durations_Extend_The_Energy_Family_And_Keep_A_Minimum()
    {
        // The old profile's time is the safety cap, doubled for the energy family (a speed
        // shed/gain can legitimately take longer); every maneuver is committed to at
        // least 1 s so an already-true exit cannot make it flap.
        Assert.Equal((1.0, 12.0), BfmController.Durations(ManeuverKind.HighYoYo));
        Assert.Equal((1.0, 12.0), BfmController.Durations(ManeuverKind.LowYoYo));
        Assert.Equal((1.0, 3.0), BfmController.Durations(ManeuverKind.Break));
        Assert.Equal((1.0, 6.0), BfmController.Durations(ManeuverKind.Notch));
        Assert.Equal((1.0, 8.0), BfmController.Durations(ManeuverKind.Scissors));
    }

    // --- Committed exits (the backstop bounds an unreachable exit, it does not act as one) ---

    [Fact]
    public void The_Commit_Backstop_Extends_The_Live_Pilot_Beyond_The_Gate_Phase_Times()
    {
        // Durations stays on the historical profile time (the launch-filter gate's notch /
        // break phase timings); the live pilot/gallery uses CommitBackstop, sized above the
        // natural exits so a geometric/energy condition - not the clock - ends the maneuver.
        Assert.Equal(9.0, BfmController.CommitBackstop(ManeuverKind.Break));
        Assert.Equal(24.0, BfmController.CommitBackstop(ManeuverKind.SplitS));
        Assert.Equal(4.0, BfmController.CommitBackstop(ManeuverKind.LagDisplacementRoll));
        // CombatSpread stays at its 5 s cap; its 75° heading exit fires inside it.
        Assert.Equal(5.0, BfmController.CommitBackstop(ManeuverKind.CombatSpread));
        foreach (ManeuverKind kind in Enum.GetValues<ManeuverKind>())
            Assert.True(BfmController.CommitBackstop(kind) >= BfmController.Durations(kind).MaxDuration,
                $"{kind}: the live backstop must never be shorter than the historical cap");
    }

    [Fact]
    public void Roll_Maneuvers_Exit_On_A_Completed_Roll_Not_The_Clock()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000));
        var start = State(2_500, 0.0);
        var partial = start with { RollAccum = 4.5 };       // ~258°
        var completed = start with { RollAccum = 2 * Math.PI - 0.3 }; // ~343°
        foreach (var kind in new[] { ManeuverKind.LagDisplacementRoll, ManeuverKind.HighGBarrelRoll })
        {
            Assert.False(BfmController.ShouldExit(a, partial, kind, 0, start),
                $"{kind}: a partial roll is not the exit");
            Assert.True(BfmController.ShouldExit(a, completed, kind, 0, start),
                $"{kind}: a full roll is a real exit");
        }
        // BfmState.Of carries the flight model's unwrapped roll accumulator.
        a.RollAccum = 2 * Math.PI + 0.2;
        Assert.Equal(a.RollAccum, BfmState.Of(a, new Vec3(0, 5_000, 8_000), Vec3.Zero).RollAccum, 6);
    }

    [Fact]
    public void Defensive_Turns_Exit_On_The_Committed_Heading_Turn()
    {
        var start = State(2_000, 0.5, heading: 0);
        // The reference has not swung (same aspect), but the jet has flown a right angle
        // away from its committed entry heading - the turn has paid off.
        var turned90 = NewAircraft(new Vec3(0, 0, 8_000), heading: Math.PI / 2);
        foreach (var kind in new[] { ManeuverKind.Break, ManeuverKind.GunsDefense,
            ManeuverKind.Notch, ManeuverKind.DefensiveSplit, ManeuverKind.OffensiveSplit,
            ManeuverKind.ThachWeave })
            Assert.True(BfmController.ShouldExit(turned90, start, kind, 0, start),
                $"{kind}: a 90° heading turn completes the maneuver");

        // CombatSpread's 75° threshold fits inside its 5 s cap; Break still asks for 90°.
        var turned80 = NewAircraft(new Vec3(0, 0, 8_000), heading: 80 * Math.PI / 180);
        Assert.True(BfmController.ShouldExit(turned80, start, ManeuverKind.CombatSpread, 0, start));
        Assert.False(BfmController.ShouldExit(turned80, start, ManeuverKind.Break, 0, start));
    }

    [Fact]
    public void Committed_Laws_Hold_Their_Entry_Direction_When_The_Reference_Crosses_The_Nose()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000)); // facing north
        var entry = BfmState.Of(a, new Vec3(1_000, 5_000, 8_000), Vec3.Zero);  // right side
        var crossed = BfmState.Of(a, new Vec3(-1_000, 5_000, 8_000), Vec3.Zero); // left side

        // A break committed against a right-side threat keeps turning left after crossing.
        Assert.Equal(-BfmController.MaxTurn,
            BfmController.Commands(a, entry, ManeuverKind.Break, 0, entry).Turn, 6);
        Assert.Equal(-BfmController.MaxTurn,
            BfmController.Commands(a, crossed, ManeuverKind.Break, 0, entry).Turn, 6);
        // The notch holds the entry-side beam, never flipping back toward the missile.
        Assert.True(BfmController.Commands(a, crossed, ManeuverKind.Notch, 0, entry).Turn <= 0);
        // Without an entry state, the live aspect still decides (unchanged direct-call contract).
        Assert.Equal(BfmController.MaxTurn,
            BfmController.Commands(a, crossed, ManeuverKind.Break).Turn, 6);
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

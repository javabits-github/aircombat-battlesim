using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Pins the G-aware flight behavior (pilot smoothing P6) arithmetically, by hand - the
/// behavior layer on top of the T3.1a physiology (<see cref="PilotPhysiologyTests"/> pins
/// the clocks themselves; these pin what acts on them). The five behaviors, in the plan's
/// order: the moderation ramp (the tolerance eases with the exposure clock, from the
/// skill-scaled onset - the anticipation - down to the floor), the headroom hold (the
/// command cannot deepen a pull already within the margin of the threshold), the
/// deliberate recovery (the tolerance floors when the exposure is elevated and the threat
/// picture allows; a threat ends it; the resume fraction gives the hysteresis), the
/// post-blackout cautious window (a reduced tolerance and no sustained-G commits after
/// regaining consciousness - no instant re-entry into the commit that caused the
/// blackout), and the maneuver gate (the sustained-G turn commits do not start while the
/// exposure is elevated; the short reflexes - the break, the combat spread - stay free).
///
/// <para>The G cap's arithmetic rides the shaper (<see cref="PilotControlShaper"/>): the
/// command is bounded so the bank the flight model resolves it to (atan2(cmd*v, G)) stays
/// within the tolerance - cmd_max = G*sqrt(tol^2 - 1)/v, the same resolution mirrored in
/// command space. The harness drives the aircraft's bank directly (the load factor is
/// 1/cos(bank)) and steps the pilot without physics, the same isolation the physiology
/// tests use; the cap pins call the shaper directly.</para>
/// </summary>
public class PilotGlocAwareTests
{
    private const double Dt = 0.1; // the sim's tick (s)

    /// <summary>A single-aircraft test battle with a pilot on an Engage order (the
    /// physiology-test fixture, copied: the tolerance law reads the pilot's own state).</summary>
    private static (BattleSimulation sim, Aircraft a, Pilot pilot) NewFixture(double skill = 0.5)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), skill: skill);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        return (sim, a, pilot);
    }

    /// <summary>Run <paramref name="ticks"/> pilot steps, forcing the aircraft to a
    /// coordinated-turn bank producing <paramref name="loadG"/> g before each step (the
    /// harness holds the load; the pilot's commands do not change it while physics is not
    /// running) - the physiology tests' harness, unchanged.</summary>
    private static void HoldLoad(BattleSimulation sim, Aircraft a, Pilot pilot, int ticks, double loadG)
    {
        for (var i = 0; i < ticks; i++)
        {
            a.Bank = loadG > 1.0 ? Math.Acos(1.0 / loadG) : 0.0;
            pilot.Update(sim, Dt);
        }
    }

    // --- The moderation ramp (the anticipation) ----------------------------------------

    [Fact]
    public void A_Fresh_Pilot_Is_Not_Moderating_The_Rails_Bind()
    {
        var (sim, a, pilot) = NewFixture(skill: 0.5); // threshold 8.0 g, onset 0.7 - 0.3*0.5 = 0.55
        // Wings level (1 g), no exposure: the G-awareness line is not crossed - the cap
        // lifts, the rails bind, and the T3.1a single-hard-maneuver model stays intact.
        Assert.False(pilot.GLocModerationActive);
        Assert.Equal(8.0, pilot.GLocTolerance, 9);
        // One tick of level flight changes nothing.
        HoldLoad(sim, a, pilot, 1, 1.0);
        Assert.False(pilot.GLocModerationActive);
        Assert.Equal(8.0, pilot.GLocTolerance, 9);
    }

    [Fact]
    public void The_Ramp_Moderates_From_The_SkillScaled_Onset()
    {
        // Top skill: threshold 9.0 g, onset 0.7 - 0.3*1.0 = 0.40. 25 ticks of 9.5 g (over
        // the threshold) accumulate 2.5 s of exposure - f = 0.5, past the onset: the ramp
        // runs at mod = (0.5 - 0.4) / (1 - 0.4) = 1/6, so the tolerance is
        // 9 - (9 - 3.5) * 1/6 = 8.0833... (the headroom hold - 9.5 > 9 - 1 - does not
        // bind: the ramp is already below the carried load).
        var (sim, a, pilot) = NewFixture(skill: 1.0);
        HoldLoad(sim, a, pilot, 25, 9.5);
        Assert.Equal(9.0 - 5.5 * (1.0 / 6.0), pilot.GLocTolerance, 9);
        Assert.True(pilot.GLocModerationActive);

        // Poor skill, the same exposure fraction: threshold 7.0 g, onset 0.70 - f = 0.5 is
        // still short of it, so the tolerance is the full threshold (no moderation yet).
        // The anticipation, pinned: better pilots modulate earlier - at the same 50% of
        // the clock the top-skill pilot is already at 8.08 g and the poor one at 7.0.
        var (sim0, a0, pilot0) = NewFixture(skill: 0.0);
        HoldLoad(sim0, a0, pilot0, 25, 7.5); // over the 7.0 g threshold
        Assert.Equal(7.0, pilot0.GLocTolerance, 9);
    }

    [Fact]
    public void The_Ramp_Bottoms_Out_At_The_Floor_At_Full_Exposure()
    {
        // Just short of the blackout (49 ticks of 9.5 g at top skill: 4.9 s of exposure,
        // f = 0.98): mod = (0.98 - 0.4) / 0.6 = 0.9667, tolerance = 9 - 5.5 * 0.9667 =
        // 3.6833... - near the 3.5 g floor, and below every threshold, so the moderated
        // pull always lets the exposure decay instead of accumulating it.
        // (The recovery flag has engaged by now: at f = 0.98, past the 0.75 recovery
        // trigger, the deliberate recovery floors the tolerance at 3.5 g - the ramp's
        // 3.68 read would be clamped lower if the ramp had reached the floor on its own.)
        var (sim, a, pilot) = NewFixture(skill: 1.0);
        HoldLoad(sim, a, pilot, 49, 9.5);
        Assert.Equal(3.5, pilot.GLocTolerance, 9); // the recovery floors it
        Assert.False(pilot.IsUnconscious, "4.9 s is short of the 5 s blackout");
    }

    // --- The headroom hold ---------------------------------------------------------------

    [Fact]
    public void The_Headroom_Hold_Caps_The_Tolerance_At_The_Load_Already_Carried()
    {
        // 7.5 g at skill 0.5 (threshold 8.0): below the threshold, so no exposure
        // accumulates - but within the 1.0 g headroom margin (7.5 > 8 - 1), so the cap
        // activates anyway and the tolerance is the carried load: the command cannot
        // deepen the pull (it holds), until the ramp takes over as the exposure builds.
        var (sim, a, pilot) = NewFixture(skill: 0.5);
        HoldLoad(sim, a, pilot, 5, 7.5);
        Assert.True(pilot.GLocModerationActive, "the headroom margin activates the cap");
        Assert.Equal(7.5, pilot.GLocTolerance, 9);
    }

    // --- The deliberate recovery ----------------------------------------------------------

    [Fact]
    public void The_Deliberate_Recovery_Floors_The_Tolerance_When_The_Threat_Allows()
    {
        // 40 ticks of 9 g at skill 0.5 (threshold 8.0): 4.0 s of exposure, f = 0.8 - past
        // the 0.75 recovery trigger, and no missile inbound (the threat picture allows):
        // the recovery engages and the tolerance floors at 3.5 g (the ramp alone would
        // read 8 - 4.5 * (0.8 - 0.55) / 0.45 = 5.5): the pilot eases off deliberately and
        // lets the tau = 2 s decay do the rest, instead of riding the turn to blackout.
        var (sim, a, pilot) = NewFixture(skill: 0.5);
        HoldLoad(sim, a, pilot, 40, 9.0);
        Assert.Equal(3.5, pilot.GLocTolerance, 9);
        Assert.False(pilot.IsUnconscious, "4.0 s is short of the 5 s blackout - the recovery is the alternative");
    }

    [Fact]
    public void A_Threat_Ends_The_Deliberate_Recovery()
    {
        // The same 4.0 s of 9 g, but a live missile inbound from 1 km: the threat picture
        // does not allow - the recovery never engages and the tolerance is the ramp's 5.5 g
        // (not the 3.5 g floor): a pilot with a missile inbound keeps pulling what it must
        // (the ramp + the cap still moderate).
        var (sim, a, pilot) = NewFixture(skill: 0.5);
        sim.Missiles.Add(new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(21_000, 20_000, 8_000), // 1 km to the east - inside the MAW band
            Vel = new Vec3(-100, 0, 0),
            State = MissileState.Seek, // N5: the MAW cues a seeker-active missile only
        });
        HoldLoad(sim, a, pilot, 40, 9.0);
        Assert.Equal(8.0 - 4.5 * ((0.8 - 0.55) / 0.45), pilot.GLocTolerance, 9); // 5.5, not 3.5
    }

    [Fact]
    public void The_Deliberate_Recovery_Holds_Until_The_Exposure_Decays_Past_The_Resume()
    {
        // Engage the recovery (4.0 s of 9 g, f = 0.8), then release to wings level: the
        // exposure decays (tau = 2 s) and the recovery holds until f <= 0.30 (the resume
        // - the hysteresis band [0.30, 0.75], so the pilot does not chatter at the edge).
        // 4.0 * exp(-2.0/2) = 1.47 s -> f = 0.294 at exactly 20 ticks: released, and the
        // tolerance returns to the ramp - at f = 0.294 (short of the 0.55 onset) the full
        // threshold, 8.0 g.
        var (sim, a, pilot) = NewFixture(skill: 0.5);
        HoldLoad(sim, a, pilot, 40, 9.0);
        Assert.Equal(3.5, pilot.GLocTolerance, 9); // recovering: floored
        HoldLoad(sim, a, pilot, 20, 1.0);
        Assert.Equal(8.0, pilot.GLocTolerance, 9); // released: the ramp is back at full
    }

    // --- The post-blackout cautious window -------------------------------------------------

    [Fact]
    public void The_Cautious_Window_Holds_A_Reduced_Tolerance_After_A_Blackout()
    {
        // Black out (55 ticks of 9 g: the 5 s exposure takes the pilot at skill 0.5), then
        // release: the 3.0 s recovery (4 - 2*skill) wakes the pilot, and the cautious
        // window stamps - the tolerance is threshold - 1.5 = 6.5 g for the 3.0 s window
        // (no instant re-entry into the commit that caused the blackout), then the ramp is
        // back at full (f = 0 after the wake resets the exposure).
        var (sim, a, pilot) = NewFixture(skill: 0.5);
        HoldLoad(sim, a, pilot, 55, 9.0);
        Assert.True(pilot.IsUnconscious);
        HoldLoad(sim, a, pilot, 30, 1.0); // 3.0 s of comfortable load: the wake
        Assert.False(pilot.IsUnconscious, "The pilot should have regained consciousness");
        Assert.Equal(6.5, pilot.GLocTolerance, 9); // the cautious window holds 8.0 - 1.5
        Assert.True(pilot.GLocModerationActive);

        // 35 more ticks of level flight (3.5 s > the 3.0 s window): it expires.
        HoldLoad(sim, a, pilot, 35, 1.0);
        Assert.Equal(8.0, pilot.GLocTolerance, 9);
    }

    [Fact]
    public void The_Cautious_Window_Gates_The_Sustained_Commits()
    {
        // Wake from a blackout (the fixture above's timeline): during the cautious window
        // a sustained-G turn commit does not start - the commit that caused the blackout
        // is not instantly re-entered - while the short reflexes stay free.
        var (sim, a, pilot) = NewFixture(skill: 0.5);
        HoldLoad(sim, a, pilot, 55, 9.0); // blackout
        HoldLoad(sim, a, pilot, 30, 1.0); // wake + the cautious window runs
        Assert.False(pilot.IsUnconscious);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver);

        pilot.StartManeuver(ManeuverKind.Scissors, null);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver); // the window gates the sustained commit
        pilot.StartManeuver(ManeuverKind.Break, null);
        Assert.Equal(ManeuverKind.Break, pilot.ActiveManeuver); // the reflexes stay free
    }

    // --- The maneuver gate (the exposure clock) ---------------------------------------------

    [Fact]
    public void Elevated_Exposure_Gates_The_Sustained_Commits_But_Not_The_Reflexes()
    {
        // 30 ticks of 9 g at skill 0.5: 3.0 s of exposure, f = 0.6 - at or past the 0.5
        // maneuver gate (and short of both the 0.75 recovery trigger and the blackout):
        // the sustained-G turn commits do not start; the short hard pulls (the missile/
        // guns defense reflexes - a single one cannot accumulate the 5 s exposure alone)
        // and the disengagement spreads stay free.
        var (sim, a, pilot) = NewFixture(skill: 0.5);
        HoldLoad(sim, a, pilot, 30, 9.0);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver); // nothing self-started

        pilot.StartManeuver(ManeuverKind.Scissors, null);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver);
        pilot.StartManeuver(ManeuverKind.DefensiveSpiral, null);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver);
        pilot.StartManeuver(ManeuverKind.Wingover, null);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver);
        pilot.StartManeuver(ManeuverKind.Immelmann, null);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver);

        pilot.StartManeuver(ManeuverKind.Break, null);
        Assert.Equal(ManeuverKind.Break, pilot.ActiveManeuver); // the break is a reflex, not a commit
        pilot.StartManeuver(ManeuverKind.CombatSpread, null);
        Assert.Equal(ManeuverKind.CombatSpread, pilot.ActiveManeuver); // the spread is a disengagement
        pilot.StartManeuver(ManeuverKind.ThachWeave, null);
        Assert.Equal(ManeuverKind.ThachWeave, pilot.ActiveManeuver); // the weave is a role hybrid
    }

    [Fact]
    public void Below_The_Gate_The_Sustained_Commits_Start_Free()
    {
        // The same sustained commits at a fresh pilot (f = 0, short of the 0.5 gate): they
        // start - the gate is on the elevated exposure only (the T3.1a single-hard-maneuver
        // model: a trained pilot can ride out one scissors).
        var (sim, _, pilot) = NewFixture(skill: 0.5);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver);
        pilot.StartManeuver(ManeuverKind.Scissors, null);
        Assert.Equal(ManeuverKind.Scissors, pilot.ActiveManeuver);
        pilot.StartManeuver(ManeuverKind.DefensiveSpiral, null);
        Assert.Equal(ManeuverKind.DefensiveSpiral, pilot.ActiveManeuver);
    }

    // --- The G cap's arithmetic (the shaper's output bound) -----------------------------------

    private static (Pilot pilot, Aircraft aircraft, PilotControlShaper shaper) NewShapedPilot()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), skill: 0.5);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        return (pilot, a, new PilotControlShaper(pilot));
    }

    [Fact]
    public void The_G_Cap_Bounds_The_Command_To_The_Tolerance_Bank()
    {
        // Fresh (1 g, no exposure): the cap lifts - the raw P law converges to its pinned
        // value (1.2 * (1.0 - 2 deg) = 1.158 rad/s), far past the bound the active cap
        // would put on it.
        var (pilot, _, shaper) = NewShapedPilot();
        var cmd = 0.0;
        for (var i = 0; i < 20; i++)
            pilot.TurnCommand = cmd = shaper.ShapeNavTurn(1.0, Dt);
        Assert.Equal(Tuning.Pilot.NavTurnGain * (1.0 - Tuning.Pilot.TurnDeadband), cmd, 9);

        // Headroom-active (the bank held at 7.5 g - within the 1.0 g margin of the 8.0 g
        // threshold): the tolerance is the carried load, and the command converges to the
        // bound whose resolved bank's load factor is the tolerance at 300 m/s:
        // cmd_max = G * sqrt(7.5^2 - 1) / 300 = 0.2431 rad/s - the same atan2(cmd*v, G)
        // resolution the flight model uses, mirrored in command space.
        var (pilot2, a2, shaper2) = NewShapedPilot();
        a2.Bank = Math.Acos(1.0 / 7.5);
        cmd = 0.0;
        for (var i = 0; i < 20; i++)
            pilot2.TurnCommand = cmd = shaper2.ShapeNavTurn(1.0, Dt);
        Assert.Equal(Math.Sqrt(7.5 * 7.5 - 1.0) * FlightModel.G / 300.0, cmd, 9);
    }

    [Fact]
    public void The_G_Cap_Scales_With_The_Airspeed()
    {
        // The same 7.5 g tolerance at half the speed: the command that resolves to the
        // same bank doubles (cmd_max = G * sqrt(tol^2 - 1) / v) - the bound is on the
        // resolved bank, and the command space scales with the speed 1:1.
        var (pilot, a, shaper) = NewShapedPilot();
        a.Bank = Math.Acos(1.0 / 7.5);
        a.Speed = 150.0;
        var cmd = 0.0;
        for (var i = 0; i < 20; i++)
            pilot.TurnCommand = cmd = shaper.ShapeNavTurn(1.0, Dt);
        Assert.Equal(2 * (Math.Sqrt(7.5 * 7.5 - 1.0) * FlightModel.G / 300.0), cmd, 9);
    }

    [Fact]
    public void The_G_Cap_Rides_Both_Channels_And_Is_A_Hard_Constraint()
    {
        // The evade channel (the hard-break fallback) rides the same cap - and the cap is
        // re-asserted after the slew, so a live command already past the bound steps down
        // to it rather than riding over (the P3 closing-floor precedent: a hard constraint,
        // not a latched state).
        var (pilot, a, shaper) = NewShapedPilot();
        a.Bank = Math.Acos(1.0 / 7.5); // headroom-active: the bound is 0.2431 rad/s
        var bound = Math.Sqrt(7.5 * 7.5 - 1.0) * FlightModel.G / 300.0;

        // A live command past the bound (a maneuver just ended): the shaped output steps
        // down to the bound, not over it.
        pilot.TurnCommand = 1.0;
        var cmd = shaper.ShapeEvadeTurn(1.0, Dt);
        Assert.Equal(bound, cmd, 9);

        // The nav channel, same bound (its own convergence from the capped command).
        pilot.TurnCommand = cmd;
        cmd = shaper.ShapeNavTurn(1.0, Dt);
        Assert.Equal(bound, cmd, 9);
    }
}
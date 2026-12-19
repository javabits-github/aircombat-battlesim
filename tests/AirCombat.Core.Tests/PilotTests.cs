using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.EW;
using AirCombat.Core.Geo;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the AI pilot's tactics (the <see cref="Pilot"/> state machine itself):
/// orders map to the right states, a wingman follows while the leader hunts, low fuel
/// forces a return, the combat maneuvers are selected and executed (guns attack, the
/// element's attack selections, the reform repositioning, the WVR energy fights, the
/// post-launch spread), the SAM-site side action, the terrain safety check, and the
/// RTB landing. The pilot's collaborators have their own test files (B2 split):
/// <see cref="PilotPhysiologyTests"/>, <see cref="PilotWeaponEmploymentTests"/>,
/// <see cref="PilotEvasionTests"/>, and <see cref="PilotRadioTests"/>.
/// </summary>
public class PilotTests
{
    // --- Order -> state mapping ---------------------------------------------------

    [Fact]
    public void Move_Order_Sends_The_Pilot_Inbound_To_The_Point()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        var dest = new Vec3(30_000, 30_000, 8_000);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Move, Point = dest });

        Assert.Equal(PilotState.Inbound, pilot.State);
        Assert.Equal(dest.X, pilot.TaskPoint.X, 3);
        Assert.Equal(dest.Y, pilot.TaskPoint.Y, 3);
    }

    [Fact]
    public void Engage_Order_Sends_The_Leader_To_Engage()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        Assert.Equal(PilotState.Engage, pilot.State);
    }

    [Fact]
    public void Engage_Order_Sends_A_Wingman_To_Loiter()
    {
        var sim = NewSim();
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var wingman = NewAircraft(sim, Faction.Blue, new Vec3(20_300, 20_000, 7_900));
        sim.Aircraft.Add(leader); sim.Aircraft.Add(wingman);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader); sq.Members.Add(wingman);
        var wpilot = new Pilot { Aircraft = wingman, Squadron = sq };
        sim.AddPilot(wpilot);

        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // The wingman has no target in envelope, so it loiters (follows the leader)
        // rather than hunting on its own.
        Assert.Equal(PilotState.Loiter, wpilot.State);
    }

    [Fact]
    public void Rtb_Order_Sends_The_Pilot_To_Its_Base()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Rtb });

        Assert.Equal(PilotState.Rtb, pilot.State);
        var basePos = sim.Area.BasePosition(Faction.Blue);
        Assert.Equal(basePos.X, pilot.TaskPoint.X, 3);
        Assert.Equal(basePos.Y, pilot.TaskPoint.Y, 3);
    }

    // --- Fuel emergency ----------------------------------------------------------

    [Fact]
    public void Low_Fuel_Forces_A_Return_To_Base()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), fuel: 100); // < 400 reserve
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        Assert.Equal(PilotState.Engage, pilot.State);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Rtb, pilot.State);
    }

    // --- Combat-maneuver execution ---------------------------------------------------

    [Fact]
    public void At_Guns_Range_The_Pilot_Runs_A_Guns_Attack_Maneuver()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout(gunAmmo: 300));
        sim.Aircraft.Add(a);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, 8_000)); // 1 km ahead
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Attack, pilot.State);
        // Same altitude as the target -> a barrel-roll attack: a roll while driving in.
        Assert.True(Math.Abs(pilot.RollCommand) > 1.0,
            $"Expected a barrel-roll attack, got RollCommand {pilot.RollCommand:F2}");
        // Energy-managed afterburner (T2.5): the jet is at 300 m/s at 8 km - well above
        // its ~180 m/s corner speed - so it punches through at full military power without
        // cranking (the afterburner is saved for the break; the closed-loop controller
        // lights it only at or below the corner state).
        Assert.False(a.Afterburner, "An energy-rich jet does not crank during the guns attack");
    }

    [Fact]
    public void Beginning_A_Maneuver_Raises_A_Maneuver_Event_Once_Not_Every_Tick()
    {
        var sim = NewSim();
        // Skill 1.0: the test pins the maneuver-start event edge - the N5 break scatter
        // would delay the start at lower skill (a top-skill pilot draws no scatter).
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), skill: 1.0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // A live enemy missile inbound from behind -> the pilot evades with a
        // lag-displacement roll (3 s = 30 ticks, so it does not complete in the window below).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(20_000, 19_000, 8_000), // 1 km behind
            Vel = new Vec3(0, 100, 0),
            State = MissileState.Seek, // N5: the MAW cues a seeker-active missile only
        };
        sim.Missiles.Add(m);

        // Drive the pilot directly (no physics step, so the missile stays inbound and the
        // pilot keeps evading): the maneuver runs every tick, but the Maneuver event must be
        // raised only on the start (the rising edge), not once per tick.
        for (var i = 0; i < 10; i++)
            pilot.Update(sim, 0.1);

        var maneuverEvents = sim.Events.Where(e => e.Type == SimEventType.Maneuver).ToList();
        Assert.True(maneuverEvents.Count == 1,
            $"Expected exactly one Maneuver event (one per maneuver start), but found {maneuverEvents.Count}");
        Assert.Contains("LagDisplacementRoll", maneuverEvents[0].Message);
    }

    /// <summary>
    /// Set up a pilot attacking a target 1 km ahead (guns range) at the given altitude
    /// and speed, with the given loadout, and return the pilot after one update tick.
    /// </summary>
    private Pilot AttackSetup(double speed, double alt, double targetAlt, Loadout? loadout = null)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, alt), loadout);
        a.Speed = speed;
        sim.Aircraft.Add(a);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, targetAlt));
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);
        return pilot;
    }

    [Theory]
    [InlineData(ManeuverKind.HighSideGunsPass, 300, 8_000, 8_500)]   // target above
    [InlineData(ManeuverKind.BarrelRollAttack, 300, 8_000, 8_000)]   // level, slow
    [InlineData(ManeuverKind.HighGBarrelRoll, 500, 8_000, 7_500)]    // below, fast
    public void Attack_Selection_Matches_The_Tactical_Situation(
        ManeuverKind expected, double speed, double alt, double targetAlt)
    {
        var pilot = AttackSetup(speed, alt, targetAlt, new Loadout(gunAmmo: 300));
        Assert.Equal(PilotState.Attack, pilot.State);
        Assert.Equal(expected, pilot.ActiveManeuver);
    }

    [Fact]
    public void Two_Mates_On_The_Same_Target_Run_A_Sandwich()
    {
        var sim = NewSim();
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout(gunAmmo: 300));
        var wingman = NewAircraft(sim, Faction.Blue, new Vec3(20_300, 20_000, 7_900), new Loadout(gunAmmo: 300));
        sim.Aircraft.Add(leader); sim.Aircraft.Add(wingman);
        // The target is above both mates (not level), so the pair runs a sandwich
        // (converging from opposite sides, leader high, wingman low) rather than a pincer.
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, 8_600)); // ~1 km ahead, above
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader); sq.Members.Add(wingman);
        var lpilot = new Pilot { Aircraft = leader, Squadron = sq };
        var wpilot = new Pilot { Aircraft = wingman, Squadron = sq };
        sim.AddPilot(lpilot); sim.AddPilot(wpilot);

        leader.Contacts.Add(ContactOn(b, leader.Pos));
        wingman.Contacts.Add(ContactOn(b, wingman.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        lpilot.Update(sim, 0.1); // leader acquires the target -> sandwich, high side
        wpilot.Update(sim, 0.1); // wingman is on the same target -> sandwich, low side

        Assert.Equal(ManeuverKind.Sandwich, lpilot.ActiveManeuver);
        Assert.Equal(ManeuverKind.Sandwich, wpilot.ActiveManeuver);
        Assert.True(lpilot.ClimbCommand > 0, "the leader should take the high side");
        Assert.True(wpilot.ClimbCommand < 0, "the wingman should take the low side");
    }

    [Fact]
    public void Two_Mates_On_A_Level_Target_Run_A_Pincer()
    {
        var sim = NewSim();
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout(gunAmmo: 300));
        var wingman = NewAircraft(sim, Faction.Blue, new Vec3(20_300, 20_000, 7_900), new Loadout(gunAmmo: 300));
        sim.Aircraft.Add(leader); sim.Aircraft.Add(wingman);
        // The target is level with the leader (same altitude), so the pair runs a pincer
        // (converging from opposite flanks) rather than a sandwich.
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, 8_000)); // 1 km ahead, level
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader); sq.Members.Add(wingman);
        var lpilot = new Pilot { Aircraft = leader, Squadron = sq };
        var wpilot = new Pilot { Aircraft = wingman, Squadron = sq };
        sim.AddPilot(lpilot); sim.AddPilot(wpilot);

        leader.Contacts.Add(ContactOn(b, leader.Pos));
        wingman.Contacts.Add(ContactOn(b, wingman.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        lpilot.Update(sim, 0.1); // leader acquires the target -> pincer
        wpilot.Update(sim, 0.1); // wingman is on the same target -> pincer

        Assert.Equal(ManeuverKind.Pincer, lpilot.ActiveManeuver);
        Assert.Equal(ManeuverKind.Pincer, wpilot.ActiveManeuver);
    }

    [Fact]
    public void A_Free_Mate_Nearby_Triggers_An_OffensiveSplit()
    {
        var sim = NewSim();
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout(gunAmmo: 300));
        var wingman = NewAircraft(sim, Faction.Blue, new Vec3(20_300, 20_000, 7_900), new Loadout(gunAmmo: 300));
        sim.Aircraft.Add(leader); sim.Aircraft.Add(wingman);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, 8_600)); // above, not level
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader); sq.Members.Add(wingman);
        var lpilot = new Pilot { Aircraft = leader, Squadron = sq };
        var wpilot = new Pilot { Aircraft = wingman, Squadron = sq };
        sim.AddPilot(lpilot); sim.AddPilot(wpilot);

        // The leader sees the target (in envelope) -> attacks. The wingman sees nothing
        // (no contact) -> loiters (free) and is nearby, so the leader runs an offensive split.
        leader.Contacts.Add(ContactOn(b, leader.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        lpilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Attack, lpilot.State);
        Assert.Equal(ManeuverKind.OffensiveSplit, lpilot.ActiveManeuver);
    }

    [Theory]
    [InlineData(ManeuverKind.SplitS, 10_000)]     // high: dive back
    [InlineData(ManeuverKind.Immelmann, 1_000)]   // low: climb back
    [InlineData(ManeuverKind.Wingover, 5_000)]    // mid: hold altitude
    public void Reforming_With_The_Slot_Behind_Runs_A_Repositioning_Maneuver(ManeuverKind expected, double alt)
    {
        var sim = NewSim();
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var wingman = NewAircraft(sim, Faction.Blue, new Vec3(20_220, 20_500, alt),
            new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        sim.Aircraft.Add(leader); sim.Aircraft.Add(wingman);
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_220, 23_000, alt)); // 2.5 km ahead, in the IR envelope (T4.3(b): the aspect-scaled seeker lock)
        sim.Aircraft.Add(target);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader); sq.Members.Add(wingman);
        var wpilot = new Pilot { Aircraft = wingman, Squadron = sq };
        var lpilot = new Pilot { Aircraft = leader, Squadron = sq };
        sim.AddPilot(wpilot); sim.AddPilot(lpilot);

        // The wingman sees the target (in the IR envelope) -> enters Attack.
        wingman.Contacts.Add(ContactOn(target, wingman.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        wpilot.Update(sim, 0.1);
        Assert.Equal(PilotState.Attack, wpilot.State);

        // The wingman loses the track -> Reform. Its slot (abreast-and-behind the leader)
        // is behind it, so a 180° repositioning maneuver should start.
        wingman.Contacts.Clear();
        wpilot.Update(sim, 0.1);
        Assert.Equal(PilotState.Reform, wpilot.State);

        wpilot.Update(sim, 0.1);
        Assert.Equal(expected, wpilot.ActiveManeuver);
    }

    /// <summary>
    /// F3's positive path: the merge yo-yo is gated on climb authority at the up-leg power
    /// setting (CanClimbShed), and no airframe in the shipped catalog holds a real climb in
    /// the merge-speed band on half throttle (measured: the authority is negative for every
    /// jet at 0.8+ MaxSpeed) - so the gate's positive path needs a thrust-rich fixture. The
    /// trigger itself (T2.5c) is unaffected: PsMargin is purely aerodynamic (the corner-state
    /// margin), so the same geometry that fired the trigger before still fires it.
    /// </summary>
    [Fact]
    public void Closing_With_Excess_Energy_At_Wvr_Runs_A_High_YoYo()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Ir, 4),
            model: ConvModel(militaryThrust: 400_000, maxThrust: 600_000));
        a.Speed = 500; // > 0.8 * MaxSpeed (472)
        sim.Aircraft.Add(a);
        // 4 km to the side: within visual range (WVR) but at a bad aspect (> the IR's 69°
        // max), so it is outside the weapon envelope (Engage, not Attack). BFM (the high
        // yo-yo) only starts at WVR / after the merge, so this is the case where it runs.
        var b = NewAircraft(sim, Faction.Red, new Vec3(24_000, 20_000, 8_000));
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Engage, pilot.State);
        Assert.Equal(ManeuverKind.HighYoYo, pilot.ActiveManeuver);
    }

    /// <summary>
    /// F3's binding path: the shipped Conv fixture holds no real climb at the merge-speed
    /// band on the up-leg's half throttle (measured: every catalog jet's authority is
    /// negative at 0.7+ MaxSpeed), so the gate refuses the merge yo-yo exactly where the
    /// stub pathology lives - a flat glide that bleeds the energy the yo-yo exists to shed.
    /// The pilot keeps converging on the reference instead (the plain intercept).
    /// </summary>
    [Fact]
    public void The_Merge_YoYo_Is_Refused_Without_Climb_Authority()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        a.Speed = 500; // > 0.8 * MaxSpeed (472) - the trigger's speed condition holds
        sim.Aircraft.Add(a);
        // The same WVR geometry as the yo-yo test, on the Conv fixture: the trigger fires
        // (fast, energy-rich, still far), but the climb-authority gate refuses - no climb
        // to shed the speed with.
        var b = NewAircraft(sim, Faction.Red, new Vec3(24_000, 20_000, 8_000));
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Engage, pilot.State);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver);
    }

    [Fact]
    public void A_Fast_Closing_Pilot_At_Bvr_Flies_A_Plain_Intercept_Not_A_YoYo()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        a.Speed = 500; // > 0.8 * MaxSpeed (472)
        sim.Aircraft.Add(a);
        // 10 km ahead: outside visual range (BVR) and outside the weapon envelope. BFM
        // does not start until WVR / after the merge, so a fast-closing pilot at BVR flies
        // a plain intercept - no high yo-yo.
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000));
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Engage, pilot.State);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver);
    }

    [Fact]
    public void A_Fast_Jet_Merging_Gently_Does_Not_YoYo()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout(gunAmmo: 300));
        a.Speed = 500; // > 0.8 * MaxSpeed (472)
        sim.Aircraft.Add(a);
        // 2 km out, 70° off the nose: inside visual range, but closing only ~171 m/s
        // (500*cos 70°) - a gentle merge at guns range, not an overshoot risk. The
        // high yo-yo's trigger (T2.5c) is the complement of its exit, so a merge that
        // is no longer a problem does not fire it - no 1 s yo-yo bursts.
        var b = NewAircraft(sim, Faction.Red, new Vec3(21_879, 20_684, 8_000));
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Engage, pilot.State);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver);
    }

    [Fact]
    public void A_Maneuver_Whose_Exit_Is_Already_True_Runs_Its_Minimum_Duration_Then_Ends_On_Geometry()
    {
        var sim = NewSim();
        // A slow jet (180 m/s) at 5 km: below the 195 m/s "too slow" line, but above
        // its ~158 m/s corner speed - so the low yo-yo's exit condition (PsMargin > 0)
        // is already true on the very tick it starts. The 1 s minimum duration (T2.5c)
        // keeps it committed instead of flapping (start -> exit -> re-start every tick),
        // and the closed-loop exit then ends it as soon as the minimum elapses - on
        // geometry, long before the 12 s safety cap. Skill 1.0: the test pins the
        // maneuver's minimum-duration/exit mechanics - the N5 break scatter would delay
        // the start at lower skill (a top-skill pilot draws no scatter).
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 5_000), skill: 1.0);
        a.Speed = 180;
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // A live enemy missile on the right beam, 3 km out: not behind (no lag roll),
        // not very close (no break) - the "slow" branch selects a low yo-yo. Seeker
        // active (N5: the MAW cues a seeker-active missile only).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(23_000, 20_000, 5_000),
            Vel = new Vec3(-100, 0, 0),
            State = MissileState.Seek,
        };
        sim.Missiles.Add(m);

        pilot.Update(sim, 0.1);
        Assert.Equal(PilotState.Evade, pilot.State);
        Assert.Equal(ManeuverKind.LowYoYo, pilot.ActiveManeuver);

        // 0.5 s in: the exit condition has been true since the first tick, but the
        // minimum duration keeps the maneuver committed (no flapping).
        for (var i = 0; i < 4; i++)
            pilot.Update(sim, 0.1);
        Assert.Equal(ManeuverKind.LowYoYo, pilot.ActiveManeuver);

        // Over the next few seconds the exit must fire once the minimum has elapsed,
        // ending the maneuver well before the 12 s safety cap would have.
        var sawEnd = false;
        for (var i = 0; i < 40; i++)
        {
            pilot.Update(sim, 0.1);
            if (pilot.ActiveManeuver != ManeuverKind.LowYoYo)
                sawEnd = true;
        }
        Assert.True(sawEnd, "The low yo-yo should end on its exit condition, not run to the safety cap");
    }

    // --- Post-launch spread (BFM only at WVR) ------------------------------------

    [Fact]
    public void A_Launch_At_Wvr_Spreads_With_A_CombatSpread()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        sim.Aircraft.Add(a);
        // 2.5 km ahead: inside the IR's aspect-scaled seeker lock (T4.3(b)) and inside
        // visual range (6 km) - WVR.
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 22_500, 8_000));
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // in envelope -> Attack -> launch (Fox 1)

        Assert.Equal(PilotState.Attack, pilot.State);
        // BFM (the combat spread) only starts at WVR / after the merge: a WVR launch
        // spreads with a combat spread.
        Assert.Equal(ManeuverKind.CombatSpread, pilot.ActiveManeuver);
    }

    [Fact]
    public void A_Launch_At_Bvr_Breaks_Away_Instead_Of_Spreading()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Arh, 4));
        sim.Aircraft.Add(a);
        // 10 km ahead: inside the ARH envelope (18 km) but outside visual range (6 km) - BVR.
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000));
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // in envelope -> Attack -> launch (Fox 3)

        Assert.Equal(PilotState.Attack, pilot.State);
        // At BVR (before the merge) the element does not run a combat spread - a lone
        // aircraft breaks away from the contact instead.
        Assert.Equal(ManeuverKind.Break, pilot.ActiveManeuver);
    }

    [Fact]
    public void A_Launch_At_Bvr_With_A_Mate_Runs_An_OffensiveSplit()
    {
        var sim = NewSim();
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Arh, 4));
        var wingman = NewAircraft(sim, Faction.Blue, new Vec3(20_300, 20_000, 7_900));
        sim.Aircraft.Add(leader); sim.Aircraft.Add(wingman);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000)); // 10 km ahead - BVR
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader); sq.Members.Add(wingman);
        var lpilot = new Pilot { Aircraft = leader, Squadron = sq };
        var wpilot = new Pilot { Aircraft = wingman, Squadron = sq };
        sim.AddPilot(lpilot); sim.AddPilot(wpilot);

        leader.Contacts.Add(ContactOn(b, leader.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        lpilot.Update(sim, 0.1); // in envelope -> Attack -> launch (Fox 3)

        Assert.Equal(PilotState.Attack, lpilot.State);
        // At BVR with a live mate the element splits (role-based) rather than spreading.
        Assert.Equal(ManeuverKind.OffensiveSplit, lpilot.ActiveManeuver);
    }

    // --- Pre-engagement combat spread ----------------------------------------------

    [Fact]
    public void An_Element_Entering_Visual_Range_Runs_A_PreEngagement_CombatSpread()
    {
        var sim = NewSim();
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout(gunAmmo: 300));
        var wingman = NewAircraft(sim, Faction.Blue, new Vec3(20_300, 20_000, 7_900), new Loadout(gunAmmo: 300));
        sim.Aircraft.Add(leader); sim.Aircraft.Add(wingman);
        // 4 km ahead: inside visual range (6 km) but outside the guns envelope (1.5 km),
        // so the leader is closing (Engage) - the merge is beginning.
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 24_000, 8_000));
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader); sq.Members.Add(wingman);
        var lpilot = new Pilot { Aircraft = leader, Squadron = sq };
        var wpilot = new Pilot { Aircraft = wingman, Squadron = sq };
        sim.AddPilot(lpilot); sim.AddPilot(wpilot);

        leader.Contacts.Add(ContactOn(b, leader.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        lpilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Engage, lpilot.State);
        // On the rising edge into WVR, with a live mate and not yet at guns range, the
        // element runs a combat spread (the classic pre-engagement formation).
        Assert.Equal(ManeuverKind.CombatSpread, lpilot.ActiveManeuver);
    }

    // --- SAM-site avoidance ------------------------------------------------------

    [Fact]
    public void Sam_Avoidance_Breaks_Away_From_A_Threatening_Site()
    {
        var sim = NewSim();
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 4)
        {
            Name = "SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
        };
        sim.AddGroundUnit(site);

        // The aircraft is 5 km east of the site (inside the 25 km launch envelope),
        // flying north (heading 0) - so "away from the site" is a right/east turn.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(5_000, 0, 8_000), heading: 0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        var ew = new ElectronicWarfareSuite { Aircraft = a };
        sim.AddEwSuite(ew);

        // The site's fire-control radar holds a track on the aircraft -> the RWR alerts.
        site.Contacts.Add(ContactOn(a, site.Position));
        ew.Update(sim);
        Assert.True(ew.GroundRwrAlert, "Precondition: the RWR should alert on the tracking SAM site");

        pilot.Update(sim, 0.1);

        Assert.True(pilot.TurnCommand > 0, $"Expected a turn away from the site, got {pilot.TurnCommand:F2}");
        Assert.True(a.Afterburner, "Expected afterburners while breaking from the SAM envelope");
    }

    // --- Terrain avoidance -------------------------------------------------------
    // The final safety check: an aircraft that is low (below the minimum safe altitude
    // above the terrain) and descending pulls up hard, regardless of its tactical state,
    // so a pursuit dive / maneuver / navigation leg never carries it into the ground.

    [Fact]
    public void A_Low_Descending_Aircraft_Pulls_Up_To_Avoid_Terrain()
    {
        var sim = NewSim();
        // 300 m (below the 500 m minimum safe altitude) and descending. The state logic
        // (a search loiter toward the 0 m task point) would command a descent, but the
        // terrain-avoidance check must override it with a hard pull-up. The gun keeps the
        // jet out of C1's weapons-dry RTB, so the descent under test is the loiter's -
        // not a return-home climb.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 300), new Loadout(gunAmmo: 300));
        a.ClimbRate = -50; // descending
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);

        Assert.True(pilot.ClimbCommand > 0,
            $"Expected a hard pull-up (climb), got ClimbCommand {pilot.ClimbCommand:F1}");
        Assert.Equal(0.0, pilot.RollCommand, 9); // wings level to maximise climb authority
    }

    [Fact]
    public void A_Low_Level_Aircraft_Does_Not_Pull_Up()
    {
        var sim = NewSim();
        // 300 m (below the threshold) but *level* (not descending): the aircraft is not in
        // immediate danger, so the pull-up must not fire (it would waste energy climbing).
        // The gun keeps the jet out of C1's weapons-dry RTB, so the command under test is
        // the loiter's descent - not a return-home climb.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 300), new Loadout(gunAmmo: 300));
        a.ClimbRate = 0; // level flight
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);

        // The search loiter toward the 0 m task point commands a gentle descent; the
        // terrain-avoidance check must leave it alone (the aircraft is not descending).
        Assert.True(pilot.ClimbCommand < 0,
            $"Expected the loiter descent to stand (no pull-up), got ClimbCommand {pilot.ClimbCommand:F1}");
    }

    [Fact]
    public void A_Low_Descending_Aircraft_Does_Not_Crash_Into_Terrain()
    {
        var sim = NewSim();
        // 300 m and diving at -100 m/s: without the pull-up this would reach the ground in
        // ~3 s and crash. The terrain-avoidance check must pull it out in time.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 300));
        a.ClimbRate = -100; // a fast dive
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        for (var i = 0; i < 100; i++) // 10 s of flight
            sim.Tick(0.1);

        Assert.True(a.Alive, "The aircraft should have pulled up and survived, not crashed into terrain");
    }

    // --- Rtb -> landing (the dominant cause of death in large battles) ------------

    [Fact]
    public void Rtb_Jet_Lands_At_The_Base_Instead_Of_Crashing()
    {
        var sim = NewSim();
        // A jet close to its base (500 m above, well within the 1500 m flare-down trigger)
        // and low (below the 800 m AGL threshold), on a return leg with low fuel.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(4_000, 4_000, 500), fuel: 500);
        sim.Aircraft.Add(a);
        // Record the starting strength so the one-sided battle (no red aircraft) does not
        // end on tick one (a faction that started with zero can never be "wiped out").
        sim.RecordStartingAircraft();
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        // Put the pilot in the Rtb state (returning to base).
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Rtb });

        // Step the sim until the jet lands (or a max number of ticks).
        for (var i = 0; i < 5_000 && !a.Landed && a.Alive; i++)
            sim.Tick(0.1);

        Assert.True(a.Landed, $"Expected the jet to land at the base (state={pilot.State} pos=({a.Pos.X:F0},{a.Pos.Y:F0},{a.Pos.Z:F0}) agl={a.Altitude:F0} alive={a.Alive})");
        Assert.True(a.Alive, "A landed jet is still Alive (it made it home, not a loss)");
    }

}
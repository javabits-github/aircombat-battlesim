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
/// Tests for the AI pilot state machine. These pin the tactical behaviour: orders map to
/// the right states, a wingman follows while the leader hunts, low fuel forces a return,
/// an inbound missile triggers a hard break, a tracking SAM site is broken away from, and
/// — the honest-sensing headline — the pilot only ever acquires targets that appear in its
/// own sensor picture (no god view).
/// </summary>
public class PilotTests
{
    // --- Order → state mapping ---------------------------------------------------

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

    // --- Missile inbound ---------------------------------------------------------

    [Fact]
    public void An_Inbound_Missile_Triggers_Evade()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // A live enemy missile inbound, within the 7 km missile-approach band.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(21_000, 20_000, 8_000), // 1 km ahead
            Vel = new Vec3(-100, 0, 0),
        };
        sim.Missiles.Add(m);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Evade, pilot.State);
        Assert.True(a.Afterburner, "Expected the pilot to light afterburners while evading");
    }

    // --- Combat-maneuver execution ---------------------------------------------------

    [Fact]
    public void Evading_A_Missile_Behind_Runs_A_Lag_Displacement_Roll()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // A live enemy missile inbound from behind (due south) → aspect ≈ π.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(20_000, 19_000, 8_000), // 1 km behind
            Vel = new Vec3(0, 100, 0),
        };
        sim.Missiles.Add(m);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Evade, pilot.State);
        // The missile is behind → a lag-displacement roll: a hard roll, no turn, afterburners.
        Assert.True(Math.Abs(pilot.RollCommand) > 1.0,
            $"Expected a lag-displacement roll, got RollCommand {pilot.RollCommand:F2}");
        Assert.Equal(0.0, pilot.TurnCommand, 9);
        Assert.True(a.Afterburner, "Expected afterburners while rolling");
    }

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
        // Same altitude as the target → a barrel-roll attack: a roll while driving in.
        Assert.True(Math.Abs(pilot.RollCommand) > 1.0,
            $"Expected a barrel-roll attack, got RollCommand {pilot.RollCommand:F2}");
        // Energy-managed afterburner (T2.5): the jet is at 300 m/s at 8 km — well above
        // its ~180 m/s corner speed — so it punches through at full military power without
        // cranking (the afterburner is saved for the break; the closed-loop controller
        // lights it only at or below the corner state).
        Assert.False(a.Afterburner, "An energy-rich jet does not crank during the guns attack");
    }

    [Fact]
    public void Beginning_A_Maneuver_Raises_A_Maneuver_Event_Once_Not_Every_Tick()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // A live enemy missile inbound from behind → the pilot evades with a
        // lag-displacement roll (3 s = 30 ticks, so it does not complete in the window below).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(20_000, 19_000, 8_000), // 1 km behind
            Vel = new Vec3(0, 100, 0),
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

    // --- Combat-maneuver selection (every maneuver reachable) ---------------------

    /// <summary>
    /// Set up a pilot evading a missile at the given bearing (from the aircraft) and
    /// range, with the given speed and altitude, and return the pilot after one update
    /// tick. Only the pilot is updated (not the flight model), so the geometry is stable.
    /// The missile's seeker type defaults to the built-in IR; <paramref name="type"/>
    /// swaps it (T4.3(d): the radar-guided types take the notch).
    /// </summary>
    private Pilot EvadeSetup(double speed, double alt, double bearing, double range,
        MissileType? type = null)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, alt));
        a.Speed = speed;
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        var m = new Missile(sim.NextId())
        {
            Type = type ?? MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = a.Pos + Vec3.FromHeading(bearing) * range,
            Vel = Vec3.FromHeading(bearing + Math.PI) * 300, // closing in
        };
        sim.Missiles.Add(m);

        pilot.Update(sim, 0.1);
        return pilot;
    }

    [Theory]
    [InlineData(ManeuverKind.LagDisplacementRoll, 300, 5_000, Math.PI, 3_000)]    // behind
    [InlineData(ManeuverKind.Break, 300, 5_000, 0, 1_000)]                        // very close, high
    [InlineData(ManeuverKind.GunsDefense, 300, 1_000, 0, 1_000)]                   // very close, low
    [InlineData(ManeuverKind.HighYoYoDefense, 500, 10_000, 0, 3_000)]              // fast, high
    [InlineData(ManeuverKind.FlatScissors, 500, 1_000, Math.PI / 2, 3_000)]        // fast, low
    [InlineData(ManeuverKind.RollingScissors, 500, 5_000, Math.PI / 2, 3_000)]     // fast, mid, on side
    [InlineData(ManeuverKind.Pitchback, 500, 5_000, 0, 3_000)]                     // fast, mid, ahead
    [InlineData(ManeuverKind.LowYoYo, 150, 5_000, 0, 3_000)]                       // slow, close
    [InlineData(ManeuverKind.UnloadedExtension, 150, 5_000, 0, 6_000)]             // slow, far
    [InlineData(ManeuverKind.Scissors, 300, 5_000, Math.PI / 2, 3_000)]            // moderate, mid, on side
    [InlineData(ManeuverKind.DefensiveSplit, 300, 5_000, 0, 3_000)]                // moderate, mid, ahead
    [InlineData(ManeuverKind.DefensiveSpiral, 300, 5_000, 0, 6_000)]               // moderate, far
    public void Evade_Selection_Matches_The_Tactical_Situation(
        ManeuverKind expected, double speed, double alt, double bearing, double range)
    {
        var pilot = EvadeSetup(speed, alt, bearing, range);
        Assert.Equal(PilotState.Evade, pilot.State);
        Assert.Equal(expected, pilot.ActiveManeuver);
    }

    /// <summary>
    /// The same selection table for a <b>radar-guided</b> missile (T4.3(d)): the notch is
    /// the radar-seeker countermeasure — fly the missile's line of sight perpendicular and
    /// hold it (the PN command dies with the closing speed). It wins over the energy bands
    /// (a radar missile in the terminal band is notched whatever the speed/altitude), but
    /// the committed-missile branches still come first: one behind has already been notched
    /// or passed (the lag-displacement roll), one within 2 km is committed (the break).
    /// </summary>
    [Theory]
    [InlineData(ManeuverKind.Notch, 300, 5_000, 0, 3_000)]                   // moderate, mid, ahead
    [InlineData(ManeuverKind.Notch, 300, 5_000, Math.PI / 2, 3_000)]         // moderate, mid, on side
    [InlineData(ManeuverKind.Notch, 500, 10_000, 0, 3_000)]                  // fast, high: notch beats the shed
    [InlineData(ManeuverKind.Notch, 150, 5_000, 0, 3_000)]                   // slow, close: notch beats the gain
    [InlineData(ManeuverKind.LagDisplacementRoll, 300, 5_000, Math.PI, 3_000)] // behind: roll beats the notch
    [InlineData(ManeuverKind.Break, 300, 5_000, 0, 1_000)]                   // very close, high: break beats the notch
    [InlineData(ManeuverKind.GunsDefense, 300, 1_000, 0, 1_000)]             // very close, low: break beats the notch
    public void Evade_Selection_Radar_Guided_Missiles_Get_The_Notch(
        ManeuverKind expected, double speed, double alt, double bearing, double range)
    {
        var pilot = EvadeSetup(speed, alt, bearing, range, MissileTypes.Arh);
        Assert.Equal(PilotState.Evade, pilot.State);
        Assert.Equal(expected, pilot.ActiveManeuver);
    }

    [Fact]
    public void The_Same_Geometry_Notches_A_Radar_Missile_But_Not_An_IR_One()
    {
        // The seeker type is the whole difference (T4.3(d)): a heat seeker is not a Doppler
        // seeker — flying its line of sight perpendicular does not blind it, so the IR
        // missile keeps the energy/geometry picks (the table above), while the radar one is
        // notched. The honest basis is the RWR threat library's seeker-type read — the same
        // one the pitbull state and the radio call use (no god view).
        var radar = EvadeSetup(300, 5_000, 0, 3_000, MissileTypes.Arh);
        var ir = EvadeSetup(300, 5_000, 0, 3_000);
        Assert.Equal(PilotState.Evade, radar.State);
        Assert.Equal(ManeuverKind.Notch, radar.ActiveManeuver);
        Assert.Equal(PilotState.Evade, ir.State);
        Assert.Equal(ManeuverKind.DefensiveSplit, ir.ActiveManeuver);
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

        lpilot.Update(sim, 0.1); // leader acquires the target → sandwich, high side
        wpilot.Update(sim, 0.1); // wingman is on the same target → sandwich, low side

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

        lpilot.Update(sim, 0.1); // leader acquires the target → pincer
        wpilot.Update(sim, 0.1); // wingman is on the same target → pincer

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

        // The leader sees the target (in envelope) → attacks. The wingman sees nothing
        // (no contact) → loiters (free) and is nearby, so the leader runs an offensive split.
        leader.Contacts.Add(ContactOn(b, leader.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        lpilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Attack, lpilot.State);
        Assert.Equal(ManeuverKind.OffensiveSplit, lpilot.ActiveManeuver);
    }

    [Fact]
    public void A_HeadOn_Aircraft_With_A_Mate_Triggers_A_ThachWeave()
    {
        var sim = NewSim();
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout(gunAmmo: 300), heading: 0);
        leader.Speed = 300;
        var wingman = NewAircraft(sim, Faction.Blue, new Vec3(20_300, 20_000, 7_900), new Loadout(gunAmmo: 300), heading: 0);
        wingman.Speed = 300;
        sim.Aircraft.Add(leader); sim.Aircraft.Add(wingman);
        // The leader's current target (off to the side, in the guns envelope).
        var c = NewAircraft(sim, Faction.Red, new Vec3(20_300, 20_500, 8_000));
        sim.Aircraft.Add(c);
        // A head-on enemy (directly ahead, closing fast) that is NOT the leader's target.
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, 8_000), heading: Math.PI);
        b.Speed = 300;
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader); sq.Members.Add(wingman);
        var lpilot = new Pilot { Aircraft = leader, Squadron = sq };
        var wpilot = new Pilot { Aircraft = wingman, Squadron = sq };
        sim.AddPilot(lpilot); sim.AddPilot(wpilot);

        // The leader sees both; c has the higher quality so it is the target, and b is the
        // head-on threat. The weave supersedes the guns attack on c.
        leader.Contacts.Add(new Contact { TargetId = c.Id, EstimatedPosition = c.Pos, EstimatedVelocity = Vec3.Zero, Range = (c.Pos - leader.Pos).Length, Quality = 1.0, Source = SensorType.Radar });
        leader.Contacts.Add(new Contact { TargetId = b.Id, EstimatedPosition = b.Pos, EstimatedVelocity = b.Velocity, Range = (b.Pos - leader.Pos).Length, Quality = 0.5, Source = SensorType.Radar });
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        lpilot.Update(sim, 0.1);

        Assert.Equal(ManeuverKind.ThachWeave, lpilot.ActiveManeuver);
    }

    [Fact]
    public void A_Mate_Also_Evading_Triggers_A_Coordinated_DefensiveSplit()
    {
        var sim = NewSim();
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 5_000));
        leader.Speed = 300;
        var wingman = NewAircraft(sim, Faction.Blue, new Vec3(20_300, 20_000, 5_000));
        wingman.Speed = 300;
        sim.Aircraft.Add(leader); sim.Aircraft.Add(wingman);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader); sq.Members.Add(wingman);
        var lpilot = new Pilot { Aircraft = leader, Squadron = sq };
        var wpilot = new Pilot { Aircraft = wingman, Squadron = sq };
        sim.AddPilot(lpilot); sim.AddPilot(wpilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // Both have an inbound missile ahead at moderate range → both evade. The wingman
        // (updated second) sees the leader in Evade and runs a coordinated defensive split.
        foreach (var a in new[] { leader, wingman })
        {
            var m = new Missile(sim.NextId())
            {
                Type = MissileTypes.Ir,
                LauncherId = 999,
                Faction = Faction.Red,
                TargetId = a.Id,
                Pos = a.Pos + Vec3.FromHeading(0) * 3_000,
                Vel = Vec3.FromHeading(Math.PI) * 300, // closing in
            };
            sim.Missiles.Add(m);
        }

        lpilot.Update(sim, 0.1);
        wpilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Evade, wpilot.State);
        Assert.Equal(ManeuverKind.DefensiveSplit, wpilot.ActiveManeuver);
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

        // The wingman sees the target (in the IR envelope) → enters Attack.
        wingman.Contacts.Add(ContactOn(target, wingman.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        wpilot.Update(sim, 0.1);
        Assert.Equal(PilotState.Attack, wpilot.State);

        // The wingman loses the track → Reform. Its slot (abreast-and-behind the leader)
        // is behind it, so a 180° repositioning maneuver should start.
        wingman.Contacts.Clear();
        wpilot.Update(sim, 0.1);
        Assert.Equal(PilotState.Reform, wpilot.State);

        wpilot.Update(sim, 0.1);
        Assert.Equal(expected, wpilot.ActiveManeuver);
    }

    [Fact]
    public void Closing_With_Excess_Energy_At_Wvr_Runs_A_High_YoYo()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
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

    [Fact]
    public void A_Fast_Closing_Pilot_At_Bvr_Flies_A_Plain_Intercept_Not_A_YoYo()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        a.Speed = 500; // > 0.8 * MaxSpeed (472)
        sim.Aircraft.Add(a);
        // 10 km ahead: outside visual range (BVR) and outside the weapon envelope. BFM
        // does not start until WVR / after the merge, so a fast-closing pilot at BVR flies
        // a plain intercept — no high yo-yo.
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
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        a.Speed = 500; // > 0.8 * MaxSpeed (472)
        sim.Aircraft.Add(a);
        // 2 km out, 70° off the nose: inside visual range, but closing only ~171 m/s
        // (500·cos 70°) — a gentle merge at guns range, not an overshoot risk. The
        // high yo-yo's trigger (T2.5c) is the complement of its exit, so a merge that
        // is no longer a problem does not fire it — no 1 s yo-yo bursts.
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
        // its ~158 m/s corner speed — so the low yo-yo's exit condition (PsMargin > 0)
        // is already true on the very tick it starts. The 1 s minimum duration (T2.5c)
        // keeps it committed instead of flapping (start → exit → re-start every tick),
        // and the closed-loop exit then ends it as soon as the minimum elapses — on
        // geometry, long before the 12 s safety cap.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 5_000));
        a.Speed = 180;
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // A live enemy missile on the right beam, 3 km out: not behind (no lag roll),
        // not very close (no break) — the "slow" branch selects a low yo-yo.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(23_000, 20_000, 5_000),
            Vel = new Vec3(-100, 0, 0),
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
        // visual range (6 km) — WVR.
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 22_500, 8_000));
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // in envelope → Attack → launch (Fox 1)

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
        // 10 km ahead: inside the ARH envelope (18 km) but outside visual range (6 km) — BVR.
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000));
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // in envelope → Attack → launch (Fox 3)

        Assert.Equal(PilotState.Attack, pilot.State);
        // At BVR (before the merge) the element does not run a combat spread — a lone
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
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000)); // 10 km ahead — BVR
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader); sq.Members.Add(wingman);
        var lpilot = new Pilot { Aircraft = leader, Squadron = sq };
        var wpilot = new Pilot { Aircraft = wingman, Squadron = sq };
        sim.AddPilot(lpilot); sim.AddPilot(wpilot);

        leader.Contacts.Add(ContactOn(b, leader.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        lpilot.Update(sim, 0.1); // in envelope → Attack → launch (Fox 3)

        Assert.Equal(PilotState.Attack, lpilot.State);
        // At BVR with a live mate the element splits (role-based) rather than spreading.
        Assert.Equal(ManeuverKind.OffensiveSplit, lpilot.ActiveManeuver);
    }

    [Fact]
    public void A_Pilot_Cranks_After_A_Launch_To_Outrun_A_Counterattack()
    {
        var sim = NewSim();
        // A single IR missile: the pilot fires it once and cannot re-launch (no gate stops
        // a re-shot at the same WVR target), so the post-launch spread runs to completion.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 1));
        sim.Aircraft.Add(a);
        // 2.5 km ahead: inside the IR's aspect-scaled seeker lock (T4.3(b)) and inside
        // visual range (6 km) — WVR.
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 22_500, 8_000));
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // in envelope → Attack → launch (Fox 1) → combat spread
        Assert.Equal(PilotState.Attack, pilot.State);
        Assert.Equal(ManeuverKind.CombatSpread, pilot.ActiveManeuver);

        // Run the 5 s combat spread to completion, then a few more ticks: the maneuver is
        // over, so the pilot navigates to the intercept point (2.5 km away — close enough
        // that NavigateTo drops the afterburner).
        for (var i = 0; i < 55; i++)
            pilot.Update(sim, 0.1);

        // The post-launch crank (T2.1c) keeps the afterburner on for a short window after
        // the launch, closing the NavigateTo gap (it only cranks for a > 10 km target).
        // The maneuver is over, so this is the crank, not the spread.
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver);
        Assert.True(a.Afterburner, "The post-launch crank should keep the afterburner on");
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
        // so the leader is closing (Engage) — the merge is beginning.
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
        // flying north (heading 0) — so "away from the site" is a right/east turn.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(5_000, 0, 8_000), heading: 0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        var ew = new ElectronicWarfareSuite { Aircraft = a };
        sim.AddEwSuite(ew);

        // The site's fire-control radar holds a track on the aircraft → the RWR alerts.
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
        // terrain-avoidance check must override it with a hard pull-up.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 300));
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
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 300));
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

    // --- Honest target acquisition (no god view) ---------------------------------

    [Fact]
    public void The_Pilot_Only_Acquires_Targets_In_Its_Sensor_Picture()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 22_500, 8_000)); // 2.5 km ahead, in envelope (T4.3(b): the aspect-scaled seeker lock)
        var c = NewAircraft(sim, Faction.Red, new Vec3(30_000, 30_000, 8_000)); // NOT in A's picture
        sim.Aircraft.Add(a); sim.Aircraft.Add(b); sim.Aircraft.Add(c);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        // A's sensor picture contains only B; C is present in the world but undetected.
        a.Contacts.Add(ContactOn(b, a.Pos));

        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        Assert.Equal(PilotState.Engage, pilot.State);

        pilot.Update(sim, 0.1);

        // The pilot must engage B (the contact it actually sees), never C (which it cannot see).
        Assert.Equal(PilotState.Attack, pilot.State);
        Assert.NotNull(pilot.TargetId);
        Assert.Equal(b.Id, pilot.TargetId!.Value);
    }

    // --- Honest aim (no god-view) ------------------------------------------------
    // The pilot must steer using the sensor *estimate*, not the target's true position.
    // The contact below carries an estimate in a different direction than the true
    // target; this test pins that the pilot's reaction follows the estimate.

    [Fact]
    public void The_Pilot_Aims_At_The_Contact_Estimate_Not_The_True_Position()
    {
        var sim = NewSim();
        // At the map center (away from the edge, so the boundary override does not fire),
        // facing north.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        sim.Aircraft.Add(a);
        // The *true* target is due west (90° off the nose, to the left).
        var b = NewAircraft(sim, Faction.Red, new Vec3(15_000, 20_000, 8_000));
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        // The sensor *estimate* is due north (straight ahead) — 2.5 km, in the IR envelope
        // (T4.3(b): the aspect-scaled seeker lock).
        a.Contacts.Add(new Contact
        {
            TargetId = b.Id,
            EstimatedPosition = new Vec3(20_000, 22_500, 8_000), // due north
            EstimatedVelocity = Vec3.Zero,
            Range = 2_500,
            Quality = 1.0,
            Source = SensorType.Radar,
        });

        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        pilot.Update(sim, 0.1);

        // The contact is in the IR envelope, so the pilot fires and then starts a combat
        // spread: it turns *away* from the contact estimate (left, negative). If it
        // (wrongly) used the *true* position (due west) the spread would turn right.
        Assert.True(pilot.TurnCommand < -0.1,
            $"Expected the pilot to spread away from the contact estimate (left), got TurnCommand {pilot.TurnCommand:F2}");
    }

    // --- Radio / communications --------------------------------------------------
    // The pilot talks over the tactical net. Honest sensing: every call describes only
    // what the pilot's own sensors + data link show (its contact picture) and its own
    // state. These pin that the right call is raised for the right situation, that the
    // bearing report follows the sensor *estimate* (not truth), and that a steady state
    // is silent.

    /// <summary>The radio calls (message text) in the battle log, in order.</summary>
    private static List<string> RadioCalls(BattleSimulation sim) =>
        sim.Events.Where(e => e.Type == SimEventType.Radio).Select(e => e.Message).ToList();

    [Fact]
    public void A_New_Contact_Triggers_A_Bandit_Call()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000)); // 10 km ahead, out of envelope
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);

        var calls = RadioCalls(sim);
        Assert.Single(calls);
        Assert.Contains("Bandit", calls[0]);
    }

    [Fact]
    public void A_Second_New_Contact_Triggers_A_Contact_Call_With_Clock()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000)); // 10 km ahead
        var c = NewAircraft(sim, Faction.Red, new Vec3(30_000, 20_000, 8_000)); // 10 km to the right (3 o'clock)
        sim.Aircraft.Add(a); sim.Aircraft.Add(b); sim.Aircraft.Add(c);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos)); // only b initially
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // b is the first contact → "Bandit bandit"
        Assert.Contains("Bandit", RadioCalls(sim)[^1]);

        // A second, distinct contact appears to the pilot's right.
        a.Contacts.Add(ContactOn(c, a.Pos));
        pilot.Update(sim, 0.1); // c is a later new contact → "Contact at 3 o'clock"

        Assert.Contains(RadioCalls(sim), m => m.Contains("Contact at 3 o'clock"));
    }

    [Fact]
    public void Only_One_Pilot_In_The_Squadron_Calls_Out_A_Shared_Contact()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Blue, new Vec3(20_200, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0); // wingman
        var c = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000)); // 10 km ahead, out of envelope
        sim.Aircraft.Add(a); sim.Aircraft.Add(b); sim.Aircraft.Add(c);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a); sq.Members.Add(b);
        var pilotA = new Pilot { Aircraft = a, Squadron = sq };
        var pilotB = new Pilot { Aircraft = b, Squadron = sq };
        sim.AddPilot(pilotA); sim.AddPilot(pilotB);

        // Both pilots see the same contact c (as if shared via the data link).
        a.Contacts.Add(ContactOn(c, a.Pos));
        b.Contacts.Add(ContactOn(c, b.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilotA.Update(sim, 0.1);
        pilotB.Update(sim, 0.1);

        // Only one pilot calls out the contact (squadron dedup), not both.
        var calls = RadioCalls(sim);
        Assert.Single(calls);
        Assert.Contains("Bandit", calls[0]);

        // The contact is not repeated on the next tick (it is already in the squadron's set).
        pilotA.Update(sim, 0.1);
        pilotB.Update(sim, 0.1);
        Assert.Single(RadioCalls(sim));
    }

    [Fact]
    public void An_Inbound_Missile_Triggers_A_MissileInbound_Call()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // A live enemy missile inbound, within the 7 km missile-approach band.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(21_000, 20_000, 8_000), // 1 km ahead
            Vel = new Vec3(-100, 0, 0),
        };
        sim.Missiles.Add(m);

        pilot.Update(sim, 0.1);

        Assert.Contains(RadioCalls(sim), m => m.Contains("inbound"));
    }

    [Fact]
    public void Entering_Attack_Triggers_A_WeaponsFree_Call()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000)); // 10 km ahead, out of envelope
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        var contact = ContactOn(b, a.Pos); // 10 km ahead
        a.Contacts.Add(contact);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // b is new → "Bandit bandit"; out of envelope → stays Engage
        Assert.Contains("Bandit", RadioCalls(sim)[^1]);

        // The contact closes into the IR envelope → the pilot transitions to Attack.
        contact.EstimatedPosition = new Vec3(20_000, 22_500, 8_000); // 2.5 km ahead, in envelope (T4.3(b))
        pilot.Update(sim, 0.1);

        Assert.Contains(RadioCalls(sim), m => m.Contains("Weapons free"));
    }

    public static TheoryData<MissileType, int> FoxCalls => new()
    {
        { MissileTypes.Ir, 1 },
        { MissileTypes.Sarh, 2 },
        { MissileTypes.Arh, 3 },
    };

    [Theory]
    [MemberData(nameof(FoxCalls))]
    public void Launching_A_Missile_Triggers_The_Matching_Fox_Call(MissileType type, int fox)
    {
        var sim = NewSim();
        var loadout = new Loadout().WithMissile(type, 4);
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), loadout, heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 22_500, 8_000)); // 2.5 km ahead, in every AAM envelope (T4.3(b): the IR's aspect-scaled lock is 2.8 km)
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // in envelope → Attack; the reaction starts at 0 → launch

        Assert.Contains(RadioCalls(sim), m => m.Contains($"Fox {fox}"));
    }

    // --- Sensor-range launch gate -------------------------------------------------

    /// <summary>
    /// A leader with one missile type, an enemy contact <paramref name="targetDist"/> m
    /// dead ahead, and an Engage order — the shape of the Fox-call tests, with a
    /// configurable radar range and sensor-range gate.
    /// </summary>
    private static (BattleSimulation sim, Pilot pilot, Aircraft a, Aircraft b) GateSetup(
        double radarRange, double sensorPct, MissileType missile, double targetDist)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(missile, 4), heading: 0, model: ConvModel(radarRange));
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_000 + targetDist, 8_000));
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, SensorRangePct = sensorPct };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        return (sim, pilot, a, b);
    }

    [Fact]
    public void A_RadarGuided_Missile_Waits_Until_The_Contact_Is_Inside_The_Sensor_Gate()
    {
        // Radar range 15 km, gate 0.9 → 13.5 km. The ARH's own launch range is 18 km, so
        // the contact at 15 km is in the missile's envelope but outside the gate: the
        // pilot must wait, not fire.
        var (sim, pilot, a, b) = GateSetup(15_000, 0.9, MissileTypes.Arh, 15_000);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Engage, pilot.State); // still waiting, not Attack
        Assert.Empty(sim.Missiles);
        Assert.DoesNotContain(RadioCalls(sim), m => m.Contains("Fox 3"));
    }

    [Fact]
    public void A_RadarGuided_Missile_Launches_Once_The_Contact_Is_Inside_The_Sensor_Gate()
    {
        // Same setup, but the contact at 13 km is inside the 13.5 km gate → launch.
        var (sim, pilot, a, b) = GateSetup(15_000, 0.9, MissileTypes.Arh, 13_000);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Attack, pilot.State);
        Assert.Single(sim.Missiles);
        Assert.Contains(RadioCalls(sim), m => m.Contains("Fox 3"));
    }

    [Fact]
    public void The_Sensor_Gate_Is_A_NoOp_At_The_Default()
    {
        // At the default 1.0 the gate never binds: the contact at 15 km is inside the
        // ARH's 18 km launch range and the missile launches.
        var (sim, pilot, a, b) = GateSetup(15_000, 1.0, MissileTypes.Arh, 15_000);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Attack, pilot.State);
        Assert.Single(sim.Missiles);
    }

    [Fact]
    public void The_Sensor_Gate_Does_Not_Affect_Ir_Missiles()
    {
        // Radar range 2.5 km, gate 0.9 → 2.25 km. The contact at 2.5 km is outside the gate
        // but inside the IR's aspect-scaled seeker lock (T4.3(b): 2.8 km at the
        // unknown-aspect anchor): the IR is not radar-guided, so it launches regardless of
        // the gate.
        var (sim, pilot, a, b) = GateSetup(2_500, 0.9, MissileTypes.Ir, 2_500);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Attack, pilot.State);
        Assert.Single(sim.Missiles);
        Assert.Contains(RadioCalls(sim), m => m.Contains("Fox 1"));
    }

    [Fact]
    public void An_Ir_Shot_Beyond_The_AspectScaled_Lock_Is_Not_Taken()
    {
        // T4.3(b): the pilot's envelope decision agrees with the fire gate (the codebase's
        // explicit agreement rule). A head-on contact at 5 km is beyond the IR's
        // front-aspect seeker lock (0.4× the 4 km lock = 1.6 km): the pilot does not plan
        // the shot — it stays Engage with no missile and no Fox 1 — because the gate would
        // refuse it anyway. (The tail-chase side of the pair is the gate test
        // Ir_Rear_Aspect_Inside_The_Full_Lock_Is_Taken; the canary pins the fly-out.)
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 25_000, 8_000), heading: Math.PI);
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactFlying(b, a.Pos, Math.PI));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Engage, pilot.State);
        Assert.Empty(sim.Missiles);
        Assert.DoesNotContain(RadioCalls(sim), m => m.Contains("Fox 1"));
    }

    // --- Emission control (T2.4b): silent stealth attack entry ----------------------

    /// <summary>
    /// A leader with one ARH, an enemy <paramref name="targetDist"/> m dead ahead with a
    /// fabricated <paramref name="source"/> contact, and an Engage order — the shape of
    /// the gate tests, with a stealth-flagged airframe and a configurable contact.
    /// </summary>
    private static (BattleSimulation sim, Pilot pilot, Aircraft a, Aircraft b) StealthSetup(
        bool stealth, SensorType source, double targetDist, bool coasted = false)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Arh, 4), heading: 0,
            model: ConvModel(radarRange: 100_000, irstRange: 18_000, stealth: stealth));
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_000 + targetDist, 8_000), heading: Math.PI / 2);
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(new Contact
        {
            TargetId = b.Id,
            EstimatedPosition = b.Pos,
            Range = targetDist,
            Quality = 0.7,
            Source = source,
            IsCoasted = coasted,
        });
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        return (sim, pilot, a, b);
    }

    [Fact]
    public void A_Stealth_Pilot_Enters_Attack_On_A_Fresh_Passive_Irst_Contact()
    {
        // The deadlock breaker: a stealth jet flying silent (radar off) may hold only a
        // passive (IRST) picture, which is never launch-worthy — yet it must still be able
        // to enter Attack on a fresh in-envelope contact. The launch itself stays strict:
        // the passive picture is not fire-control, so no missile fires on it.
        var (sim, pilot, a, b) = StealthSetup(stealth: true, SensorType.InfraredSearch, 15_000);
        a.RadarOn = false; // silent running

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Attack, pilot.State);
        Assert.True(a.RadarOn, "entering Attack turns the radar on");
        Assert.Empty(sim.Missiles); // the passive picture is not launch-worthy — no missile fires on it
    }

    [Fact]
    public void A_Non_Stealth_Pilot_Does_Not_Attack_On_A_Passive_Irst_Contact()
    {
        // The relaxation is stealth-only: a non-stealth airframe with the same passive
        // picture keeps the pre-T2.4b behaviour (the quality gate blocks the attack).
        var (sim, pilot, a, b) = StealthSetup(stealth: false, SensorType.InfraredSearch, 15_000);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Engage, pilot.State);
        Assert.Empty(sim.Missiles);
    }

    [Fact]
    public void A_Stealth_Pilot_Does_Not_Attack_On_A_Coasted_Contact()
    {
        // Even for a stealth airframe, a coasted (purely predicted) contact never counts
        // as in-envelope — the relaxation is for fresh passive fixes only.
        var (sim, pilot, a, b) = StealthSetup(stealth: true, SensorType.InfraredSearch, 15_000, coasted: true);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Engage, pilot.State);
        Assert.Empty(sim.Missiles);
    }

    [Fact]
    public void A_Silent_Stealth_Intercept_Turns_The_Radar_On_And_Fires_On_The_Live_Fix()
    {
        // The roadmap's end-to-end acceptance: a stealth jet flying silent is absent from
        // the enemy's RWR (its IRST picture emits nothing) but still detects the target;
        // it enters Attack on the passive picture, turns its radar on, and fires on the
        // live radar fix that appears the next tick — silent until launch.
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Arh, 4), heading: 0,
            model: ConvModel(radarRange: 100_000, irstRange: 18_000, stealth: true));
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000), heading: Math.PI / 2);
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        var ew = new ElectronicWarfareSuite { Aircraft = b };
        sim.AddEwSuite(ew);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // The jet is already flying silent (the pilot's discipline keeps it so: stealth +
        // Engage). The target sits 10 km dead ahead — inside the 18 km IRST (side aspect,
        // high altitude) but outside the visual/IR-lock ranges.
        a.RadarOn = false;

        sim.Tick(0.1); // the IRST sees the target; the radar is off

        Assert.Equal(PilotState.Attack, pilot.State); // entered Attack on the passive picture
        Assert.True(a.RadarOn);                      // …and turned the radar on to get a fix
        Assert.Empty(sim.Missiles);                  // …but did not fire on the passive picture
        Assert.False(ew.RwrAlert, "while silent, the stealth jet must be absent from the target's RWR");

        sim.Tick(0.1); // the live radar fix appears → launch

        var m = Assert.Single(sim.Missiles);
        Assert.Equal(a.Id, m.LauncherId);
        Assert.Equal(b.Id, m.TargetId);
        Assert.True(ew.RwrAlert, "the target's RWR alerts once the stealth jet's radar is on");
        Assert.Equal(a.Id, ew.RwrTrackerId);
    }

    [Fact]
    public void A_Silent_Stealth_Intercept_Still_Receives_Datalink_Tracks()
    {
        // The roadmap's third criterion: a silent stealth jet (radar off) still receives
        // its allies' tracks over the data link — the datalink is independent of its own
        // radar, so networked fire control works even while flying silent. And it stays
        // absent from the target's RWR: the alert comes from the mate's radar, not from
        // the silent jet.
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Arh, 4), heading: 0,
            model: ConvModel(radarRange: 100_000, irstRange: 18_000, stealth: true));
        var mate = NewAircraft(sim, Faction.Blue, new Vec3(20_300, 20_000, 8_000), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 45_000, 8_000), heading: Math.PI / 2);
        sim.Aircraft.Add(a); sim.Aircraft.Add(mate); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a); sq.Members.Add(mate);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        var ew = new ElectronicWarfareSuite { Aircraft = b };
        sim.AddEwSuite(ew);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // The silent jet's own sensors do not reach the target at 25 km (beyond the
        // 18 km IRST at this aspect); the mate's 45 km radar does. The target is beyond
        // the ARH's 18 km launch range, so the jet keeps closing silently instead of
        // attacking.
        a.RadarOn = false;

        for (var i = 0; i < 5; i++) sim.Tick(0.1);

        var contact = Assert.Single(a.Contacts, c => c.TargetId == b.Id);
        Assert.Equal(SensorType.Radar, contact.Source); // the mate's fix, shared over the datalink
        Assert.False(a.RadarOn, "the silent jet must keep its radar off");
        Assert.True(pilot.State == PilotState.Engage,
            $"out of the missile envelope: the jet keeps closing (state {pilot.State})");
        Assert.True(ew.RwrAlert);
        Assert.True(ew.RwrTrackerId == mate.Id,
            $"the target's RWR must see the mate's radar, not the silent jet's (tracker {ew.RwrTrackerId})");
    }

    // --- Data-link fire-control coordination -------------------------------------

    /// <summary>
    /// A live long-range (radar-guided, air-launched) ARH from <paramref name="launcher"/>
    /// at <paramref name="target"/>, added to the world so the data link can see it and
    /// rebuild the engagement picture.
    /// </summary>
    private static void AddLiveArh(BattleSimulation sim, Aircraft launcher, Aircraft target)
    {
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Arh,
            LauncherId = launcher.Id,
            Faction = launcher.Faction,
            TargetId = target.Id,
            OriginalTargetId = target.Id,
            Pos = (launcher.Pos + target.Pos) / 2,
            Vel = (target.Pos - launcher.Pos).Normalized * MissileTypes.Arh.Speed,
        };
        sim.Missiles.Add(m);
    }

    [Fact]
    public void Data_Link_Shares_The_Engagement_Picture()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var b = NewAircraft(sim, Faction.Blue, new Vec3(20_500, 20_000, 8_000)); // data-link mate
        var c = new Aircraft(sim.NextId()) // no data link: only knows its own shots
        {
            Callsign = "Blue", Faction = Faction.Blue, Model = ConvModel(dataLink: false),
            Loadout = new Loadout(),
            Pos = new Vec3(21_000, 20_000, 8_000), Heading = 0, Speed = 300, Fuel = 2_000,
        };
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 35_000, 8_000));
        sim.Aircraft.Add(a); sim.Aircraft.Add(b); sim.Aircraft.Add(c); sim.Aircraft.Add(target);

        AddLiveArh(sim, a, target); // a has a live ARH on the target
        sim.DataLink.Update();

        // a's own shot is in its engaged set…
        Assert.Contains(target.Id, a.EngagedTargets);
        // …and the data link shares it with the data-link mate…
        Assert.Contains(target.Id, b.AlliedEngagedTargets);
        // …but the non-data-link airframe only knows its own (empty) set, so it is never
        // blocked by a mate's shot.
        Assert.DoesNotContain(target.Id, c.AlliedEngagedTargets);
        Assert.Empty(c.EngagedTargets);
    }

    [Fact]
    public void A_Target_Already_Engaged_By_A_Live_Missile_Blocks_Further_LongRange_Shots()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Arh, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Blue, new Vec3(20_500, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Arh, 4), heading: 0);
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 35_000, 8_000)); // 15 km ahead
        sim.Aircraft.Add(a); sim.Aircraft.Add(b); sim.Aircraft.Add(target);

        var sa = new Squadron { Name = "A", Faction = Faction.Blue };
        sa.Members.Add(a);
        var sb = new Squadron { Name = "B", Faction = Faction.Blue };
        sb.Members.Add(b);
        var pilotA = new Pilot { Aircraft = a, Squadron = sa };
        var pilotB = new Pilot { Aircraft = b, Squadron = sb };
        sim.AddPilot(pilotA); sim.AddPilot(pilotB);

        // a detects the target; b gets it via the data link. a already has a live ARH on it.
        a.OwnContacts.Add(ContactOn(target, a.Pos));
        AddLiveArh(sim, a, target);
        sim.DataLink.Update();

        // Both are in the ARH envelope (15 km < 18 km launch range, dead ahead); each
        // acquires the target from its own sensor picture (a directly, b via the data link).
        sa.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        sb.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilotA.Update(sim, 0.1);
        pilotB.Update(sim, 0.1);

        // The target already has a live long-range missile on it, so neither airframe
        // launches another: a holds fire (no double-tap) and b holds fire (a mate has it).
        Assert.Equal(4, a.Loadout.Count(MissileTypes.Arh));
        Assert.Equal(4, b.Loadout.Count(MissileTypes.Arh));
    }

    [Fact]
    public void A_Failed_Shot_Frees_The_Target_For_ReEngagement()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Arh, 4), heading: 0);
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 35_000, 8_000)); // 15 km ahead
        sim.Aircraft.Add(a); sim.Aircraft.Add(target);
        var sq = new Squadron { Name = "A", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.OwnContacts.Add(ContactOn(target, a.Pos));

        // First: a live ARH is on the target → the gate holds fire (no double-tap).
        AddLiveArh(sim, a, target);
        sim.DataLink.Update();
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        pilot.Update(sim, 0.1);
        Assert.Equal(4, a.Loadout.Count(MissileTypes.Arh)); // held fire

        // The missile resolves (expires) → the target leaves the engaged set → a may fire.
        sim.Missiles.Single().State = MissileState.Dead;
        sim.Missiles.Clear();
        sim.DataLink.Update();
        pilot.Update(sim, 0.1);
        Assert.Equal(3, a.Loadout.Count(MissileTypes.Arh)); // re-engaged
    }

    [Fact]
    public void A_Fox_Call_Is_Made_In_Addition_To_The_Tactical_Call()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000)); // 10 km ahead, out of envelope
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        var contact = ContactOn(b, a.Pos); // 10 km ahead
        a.Contacts.Add(contact);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // b is new → "Bandit bandit"; out of envelope → stays Engage

        // The contact closes into the IR envelope → the pilot transitions to Attack and
        // launches on the same tick.
        contact.EstimatedPosition = new Vec3(20_000, 22_500, 8_000); // 2.5 km ahead, in envelope (T4.3(b))
        pilot.Update(sim, 0.1);

        // Both the "Weapons free" transition call and the "Fox 1" launch call are made —
        // the launch must not preempt the tactical call.
        var calls = RadioCalls(sim);
        Assert.Contains(calls, m => m.Contains("Weapons free"));
        Assert.Contains(calls, m => m.Contains("Fox 1"));
    }

    [Fact]
    public void A_Guns_Call_Is_Made_Once_Per_Gun_Attack_Not_Every_Tick()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout(gunAmmo: 600), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, 8_000)); // 1 km ahead, in gun range
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos)); // 1 km dead ahead, in the gun envelope
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // Drive the pilot directly (no physics step, so the geometry is fixed): the cannon
        // fires every tick, but "Guns guns guns" must be called only on the first.
        for (var i = 0; i < 10; i++)
            pilot.Update(sim, 0.1);

        var gunsCalls = RadioCalls(sim).Where(m => m.Contains("Guns")).ToList();
        Assert.True(gunsCalls.Count == 1,
            $"Expected exactly one 'Guns guns guns' call (one per gun-attack episode), but found {gunsCalls.Count}");
    }

    [Fact]
    public void Leaving_Attack_Triggers_A_WeaponsHeld_Call()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_000, 8_000)); // 1 km ahead, in envelope
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // contact in envelope → Attack; b is new → "Bandit bandit"
        Assert.Equal(PilotState.Attack, pilot.State);

        // The pilot loses the track → Reform → "Weapons held".
        a.Contacts.Clear();
        pilot.Update(sim, 0.1);
        Assert.Equal(PilotState.Reform, pilot.State);

        Assert.Contains(RadioCalls(sim), m => m.Contains("Weapons held"));
    }

    [Fact]
    public void Low_Fuel_Triggers_A_Rtb_Call()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), fuel: 100); // < 400 reserve
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // low fuel → Rtb

        Assert.Equal(PilotState.Rtb, pilot.State);
        Assert.Contains(RadioCalls(sim), m => m.Contains("RTB"));
    }

    [Fact]
    public void A_Bingo_Call_Is_Made_Once_When_Fuel_Drops_Below_The_Bingo_Level()
    {
        var sim = NewSim();
        // At the map center, ~24 km from the blue base: the distance-aware bingo is
        // ~468 kg (24000 m / 300 m/s * 0.85 kg/s + 400 reserve). Start above it.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), fuel: 500);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Hold });

        pilot.Update(sim, 0.1); // fuel 500 > bingo → no call
        Assert.DoesNotContain(RadioCalls(sim), m => m.Contains("Bingo"));

        a.Fuel = 300; // drop below the bingo level

        pilot.Update(sim, 0.1); // fuel 300 < bingo → "Bingo fuel"
        pilot.Update(sim, 0.1); // still below → latched, no repeat

        var bingoCalls = RadioCalls(sim).Where(m => m.Contains("Bingo")).ToList();
        Assert.True(bingoCalls.Count == 1,
            $"Expected exactly one 'Bingo fuel' call, but found {bingoCalls.Count}");
    }

    [Fact]
    public void A_Winchester_Call_Is_Made_Once_When_The_Last_Weapon_Is_Spent()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout().WithMissile(MissileTypes.Ir, 1), heading: 0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Hold }); // loiter, no target

        pilot.Update(sim, 0.1); // has 1 missile → _hadWeaponsLastTick = true (no call: was null)
        Assert.DoesNotContain(RadioCalls(sim), m => m.Contains("Winchester"));

        a.Loadout.Consume(MissileTypes.Ir); // spend the last missile → unarmed

        pilot.Update(sim, 0.1); // unarmed now, had weapons last tick → "Winchester"
        pilot.Update(sim, 0.1); // unarmed, was unarmed → no repeat

        var winchesterCalls = RadioCalls(sim).Where(m => m.Contains("Winchester")).ToList();
        Assert.True(winchesterCalls.Count == 1,
            $"Expected exactly one 'Winchester' call, but found {winchesterCalls.Count}");
    }

    [Fact]
    public void The_Radio_Call_Uses_The_Contact_Estimate_Not_The_True_Position()
    {
        var sim = NewSim();
        // Facing north (heading 0), at the map center.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        sim.Aircraft.Add(a);
        // First contact: due north (12 o'clock) — just to mark that the pilot has seen a bandit.
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 25_000, 8_000)); // 5 km ahead
        sim.Aircraft.Add(b);
        // Second contact: its *true* position is due west (9 o'clock), but the sensor
        // *estimate* is due east (3 o'clock) — the opposite of truth.
        var c = NewAircraft(sim, Faction.Red, new Vec3(15_000, 20_000, 8_000));
        sim.Aircraft.Add(c);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos)); // first contact, due north
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // b is the first contact → "Bandit bandit"

        a.Contacts.Add(new Contact
        {
            TargetId = c.Id,
            EstimatedPosition = new Vec3(25_000, 20_000, 8_000), // due east (3 o'clock)
            EstimatedVelocity = Vec3.Zero,
            Range = 5_000,
            Quality = 1.0,
            Source = SensorType.Radar,
        });
        pilot.Update(sim, 0.1); // c is a later new contact → "Contact at 3 o'clock" (the estimate)

        // The bearing report must follow the *estimate* (3 o'clock), not the true position (9 o'clock).
        var calls = RadioCalls(sim);
        Assert.Contains(calls, m => m.Contains("3 o'clock"));
        Assert.DoesNotContain(calls, m => m.Contains("9 o'clock"));
    }

    [Fact]
    public void No_Radio_Call_When_Nothing_Changes()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4), heading: 0);
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 30_000, 8_000)); // 10 km ahead, out of envelope
        sim.Aircraft.Add(a); sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        a.Contacts.Add(ContactOn(b, a.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1); // b is new → "Bandit bandit"
        Assert.Single(RadioCalls(sim));

        // The contact is already reported and the state is unchanged → no new call.
        pilot.Update(sim, 0.1);
        Assert.Single(RadioCalls(sim));
    }

    // --- Rtb → landing (the dominant cause of death in large battles) ------------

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

    // --- Reaction delay (human reaction time) ------------------------------------
    // Discrete, edge-triggered decisions (evade, SAM break, RTB, attack entry, …) are
    // held for the pilot's reaction time before they apply. The delay is scaled per
    // decision kind: a missile-approach warning to break is a trained reflex (25% of
    // ReactionTime) and a SAM break-away is 35%; deliberate tactical decisions (attack
    // entry, disengage, RTB, a new maneuver) use the full value. While the gate is armed
    // the pilot keeps flying its current plan; on expiry the pending decision is
    // re-validated and applied only if it is still warranted. These pin that behaviour.
    // (A directly-constructed pilot defaults to ReactionTime = 0 — no delay — so the
    // tests above are unaffected; these set it explicitly.)

    [Fact]
    public void An_Inbound_Missile_Is_Evaded_After_The_Short_Reflex_Delay_Not_The_Full_Reaction_Time()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        // 2 s of tactical reaction time → a 0.5 s evade reflex (25%).
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = 2.0 };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // A live enemy missile inbound, within the 7 km missile-approach band.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(21_000, 20_000, 8_000), // 1 km ahead
            Vel = new Vec3(-100, 0, 0),
        };
        sim.Missiles.Add(m);

        // 2 ticks (0.2 s): the 0.5 s reflex has not elapsed, so the pilot is not in Evade.
        for (var i = 0; i < 2; i++)
            pilot.Update(sim, 0.1);
        Assert.True(pilot.State != PilotState.Evade,
            "The pilot should not have evaded yet (reflex delay not elapsed)");

        // 8 more ticks (1.0 s total): the 0.5 s reflex has elapsed, so the pilot is
        // evading — well before the full 2 s tactical reaction time. This pins the
        // per-kind scaling: a 1–3 s delay on an inbound missile would be hundreds of
        // metres of fly-out.
        for (var i = 0; i < 8; i++)
            pilot.Update(sim, 0.1);
        Assert.True(pilot.State == PilotState.Evade,
            "The pilot should have evaded after the short reflex delay");
    }

    [Fact]
    public void A_Missile_Destroyed_During_The_Reaction_Window_Is_Not_Evaded()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = 2.0 };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(21_000, 20_000, 8_000),
            Vel = new Vec3(-100, 0, 0),
        };
        sim.Missiles.Add(m);

        // 2 ticks (0.2 s): the 0.5 s evade reflex is still counting down.
        for (var i = 0; i < 2; i++)
            pilot.Update(sim, 0.1);

        // The missile is destroyed (e.g. by a countermeasure or a friendly shoot-down)
        // during the reaction window.
        m.State = MissileState.Dead;

        // 20 more ticks: the gate expires and the pending evade is re-validated. Since the
        // missile is dead, the evade is NOT applied (the pilot does not evade a ghost).
        for (var i = 0; i < 20; i++)
            pilot.Update(sim, 0.1);
        Assert.True(pilot.State != PilotState.Evade,
            "The pilot should not evade a missile that was destroyed during the reaction window");
    }

    [Fact]
    public void A_Pitbull_Missile_Is_Evaded_With_A_Hard_Break()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        // ReactionTime = 0 (the default): the evade reflex applies immediately.
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // A live enemy missile inbound, in pitbull mode (datalink lost — committed to a
        // fixed intercept point, cannot re-aim), within the 7 km missile-approach band.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(21_000, 20_000, 8_000), // 1 km ahead
            Vel = new Vec3(-100, 0, 0),
            PitbullActive = true,
        };
        sim.Missiles.Add(m);

        pilot.Update(sim, 0.1); // MAW → evade (immediate) → DoEvade

        Assert.Equal(PilotState.Evade, pilot.State);
        // A pitbull missile is committed to a fixed point and cannot re-aim, so the pilot
        // turns away with a hard break (the missile cannot follow) rather than the usual
        // situation-dependent defensive maneuver.
        Assert.Equal(ManeuverKind.Break, pilot.ActiveManeuver);
    }

    [Fact]
    public void A_Pilot_That_Cannot_Outturn_The_Missile_Escapes_With_Energy_The_Fpole()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), heading: 0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        // ReactionTime = 0 (the default): the missile-approach reflex applies immediately.
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        var ew = new ElectronicWarfareSuite { Aircraft = a };
        sim.AddEwSuite(ew);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // A live enemy missile inbound from 6 km ahead (inside the 7 km MAW band): a very
        // agile type (high ClMax·S/m) whose available aero g exceeds the pilot's turn
        // authority even in the thin air at 8000 m.
        var m = new Missile(sim.NextId())
        {
            Type = new MissileType
            {
                Name = "Agile IR", FoxNumber = 1, IsRadarGuided = false,
                Speed = 850, MaxRange = 28_000, LaunchRange = 8_000, LockRange = 4_000,
                MaxAspect = 1.2, MaxTurnG = 45, Pk = 0.75, Proximity = 18,
                SeekerRange = 4_000, SeekerError = 15,
                LaunchMass = 80, PropellantMass = 50, BoostThrust = 50_000, BoostTime = 2.0,
                SustainThrust = 12_000, SustainTime = 4.0,
                ReferenceArea = 0.05, Cd0 = 0.15, ClMax = 6.0,
            },
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(20_000, 26_000, 8_000), // 6 km ahead (north)
            Vel = new Vec3(0, -850, 0),            // closing at 850 m/s
        };
        sim.Missiles.Add(m);

        // Drive the MAW's estimated missile velocity directly (a testability seam that
        // sidesteps the noisy MAW track, which would otherwise need many ticks to converge).
        // At 850 m/s in the thin air at 8000 m this missile's available aero g is ~63 g,
        // above its 45 g design cap: it turns at ~0.52 rad/s, faster than the pilot
        // (300 m/s, 8 g airframe: ~0.42 rad/s). The F-pole says a turning maneuver is
        // futile; the pilot must escape with energy instead.
        ew.InboundMissileVelocity = new Vec3(0, -850, 0);

        pilot.Update(sim, 0.1); // MAW → evade (immediate) → DoEvade → F-pole

        Assert.Equal(PilotState.Evade, pilot.State);
        // The F-pole: the pilot cannot out-turn the missile, so it escapes with energy — a
        // dive to gain the speed to out-run it. At 8000 m it has the altitude for a low
        // yo-yo (a dive, then a pull-up); below 3000 m it would be an unloaded extension.
        Assert.Equal(ManeuverKind.LowYoYo, pilot.ActiveManeuver);
    }

    [Fact]
    public void A_Pilot_That_Can_Outturn_The_Missile_Uses_The_Usual_Defensive_Maneuver()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), heading: 0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        var ew = new ElectronicWarfareSuite { Aircraft = a };
        sim.AddEwSuite(ew);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // A fast enemy IR missile inbound from 6 km ahead.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(20_000, 26_000, 8_000), // 6 km ahead (north)
            Vel = new Vec3(0, -850, 0),            // closing at its design speed
        };
        sim.Missiles.Add(m);

        // A fast missile (850 m/s) in the thin air at 8000 m is aero-limited: it can only
        // pull ~11 g, a turn rate (~0.13 rad/s) the pilot (300 m/s, 8 g airframe: ~0.42
        // rad/s) easily out-turns. The F-pole does NOT fire (the pilot is not below the
        // missile's turn capability): a turning maneuver is effective, so the pilot uses
        // the usual situation-dependent defensive maneuver (a defensive spiral at this
        // range), not the energy escape.
        ew.InboundMissileVelocity = new Vec3(0, -850, 0);

        pilot.Update(sim, 0.1);

        Assert.Equal(PilotState.Evade, pilot.State);
        Assert.Equal(ManeuverKind.DefensiveSpiral, pilot.ActiveManeuver);
    }

    [Fact]
    public void No_Sam_Break_When_The_Site_Stops_Tracking_During_The_Reaction_Window()
    {
        var sim = NewSim();
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 4)
        {
            Name = "SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
        };
        sim.AddGroundUnit(site);

        // The aircraft is 5 km east and 5 km north of the site (inside the 25 km launch
        // envelope), well clear of the map edge (so the map-boundary override does not
        // interfere with the afterburner assertion).
        var a = NewAircraft(sim, Faction.Blue, new Vec3(5_000, 5_000, 8_000), heading: 0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = 2.0 };
        sim.AddPilot(pilot);
        var ew = new ElectronicWarfareSuite { Aircraft = a };
        sim.AddEwSuite(ew);

        // The site's fire-control radar holds a track on the aircraft → the RWR alerts.
        site.Contacts.Add(ContactOn(a, site.Position));
        ew.Update(sim);
        Assert.True(ew.GroundRwrAlert, "Precondition: the RWR should alert on the tracking SAM site");

        // 2 ticks (0.2 s): the 0.7 s SAM-break reflex (35% of 2 s) is still counting down,
        // so the pilot is not breaking away. (Driving pilot.Update directly skips the sim's
        // sensor + EW steps, so we run them manually each tick to keep the RWR picture
        // current.)
        for (var i = 0; i < 2; i++)
        {
            sim.BumpSensorGeneration();
            ew.Update(sim);
            pilot.Update(sim, 0.1);
        }
        Assert.False(a.Afterburner, "The pilot should not have broken away yet (reflex delay not elapsed)");

        // The site stops tracking (the RWR goes quiet).
        site.Contacts.Clear();
        sim.BumpSensorGeneration();
        ew.Update(sim);
        Assert.False(ew.GroundRwrAlert, "Precondition: the RWR should be quiet now");

        // 20 more ticks: the gate expires and the pending SAM break is re-validated. Since
        // the site stopped tracking, the break is NOT applied.
        for (var i = 0; i < 20; i++)
        {
            sim.BumpSensorGeneration();
            ew.Update(sim);
            pilot.Update(sim, 0.1);
        }
        Assert.False(a.Afterburner, "The pilot should not break away from a site that stopped tracking");
    }

    [Fact]
    public void A_Tracking_Sam_Is_Broken_Away_From_After_The_Short_Reflex_Delay()
    {
        var sim = NewSim();
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 4)
        {
            Name = "SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
        };
        sim.AddGroundUnit(site);

        var a = NewAircraft(sim, Faction.Blue, new Vec3(5_000, 5_000, 8_000), heading: 0);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = 2.0 };
        sim.AddPilot(pilot);
        var ew = new ElectronicWarfareSuite { Aircraft = a };
        sim.AddEwSuite(ew);

        site.Contacts.Add(ContactOn(a, site.Position));

        // 2 ticks (0.2 s): the 0.7 s SAM reflex has not elapsed → no break-away yet.
        for (var i = 0; i < 2; i++)
        {
            sim.BumpSensorGeneration();
            ew.Update(sim);
            pilot.Update(sim, 0.1);
        }
        Assert.False(a.Afterburner, "The pilot should not have broken away yet (reflex delay not elapsed)");

        // 10 more ticks (1.2 s total): the 0.7 s reflex has elapsed → break-away (afterburner).
        for (var i = 0; i < 10; i++)
        {
            sim.BumpSensorGeneration();
            ew.Update(sim);
            pilot.Update(sim, 0.1);
        }
        Assert.True(a.Afterburner, "The pilot should break away once the SAM reflex delay elapsed");
    }

    [Fact]
    public void The_Inbound_Radio_Call_Fires_On_The_Applied_Evade_Not_The_Detection()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = 2.0 };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(21_000, 20_000, 8_000),
            Vel = new Vec3(-100, 0, 0),
        };
        sim.Missiles.Add(m);

        // 2 ticks (0.2 s): the reflex delay has not elapsed. The pilot has not reacted, so
        // it is not in Evade and has not made the "inbound" call.
        for (var i = 0; i < 2; i++)
            pilot.Update(sim, 0.1);
        Assert.DoesNotContain(RadioCalls(sim), msg => msg.Contains("inbound"));

        // 20 more ticks: the gate expires and the evade is applied. The pilot enters Evade
        // and makes the "inbound" call.
        for (var i = 0; i < 20; i++)
            pilot.Update(sim, 0.1);
        Assert.Contains(RadioCalls(sim), msg => msg.Contains("inbound"));
    }

    [Fact]
    public void Continuous_Terrain_Safety_Is_Not_Gated_By_The_Reaction_Time()
    {
        var sim = NewSim();
        // Low (300 m AGL over flat terrain) and sinking: the terrain-avoidance pull-up must
        // fire on the first tick, even with the longest reaction time — safety is not a
        // decision and must never wait for the gate.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 300));
        a.ClimbRate = -30;
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = 3.0 };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);

        Assert.True(pilot.ClimbCommand >= 200,
            $"Expected an immediate terrain pull-up, got ClimbCommand {pilot.ClimbCommand:F0}");
        Assert.True(a.Afterburner, "Expected afterburners during the terrain pull-up");
    }

    [Fact]
    public void A_Pending_Evade_Preempts_A_Pending_Tactical_Decision()
    {
        var sim = NewSim();
        // Fuel 100 kg is far below bingo (~464 kg at this distance), so the pilot arms an
        // RTB decision (priority 2) on the first tick.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), fuel: 100);
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = 2.0 };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        pilot.Update(sim, 0.1);
        Assert.True(pilot.State != PilotState.Rtb,
            "The RTB decision should be held by the reaction gate, not applied instantly");

        // A missile appears while the RTB is still pending: the evade is more urgent and
        // must replace it (an inbound missile outranks a fuel decision).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(21_000, 20_000, 8_000),
            Vel = new Vec3(-100, 0, 0),
        };
        sim.Missiles.Add(m);

        // 10 ticks (1.0 s): the 0.5 s evade reflex has elapsed and the evade applied — the
        // pilot is evading, not returning to base (the RTB would have applied at 2.0 s).
        for (var i = 0; i < 10; i++)
            pilot.Update(sim, 0.1);
        Assert.True(pilot.State == PilotState.Evade,
            $"Expected the pending evade to preempt the pending RTB, got state {pilot.State}");
    }

    [Fact]
    public void A_Gated_Maneuver_Starts_After_The_Reaction_Delay()
    {
        var sim = NewSim();
        var leader = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var wingman = NewAircraft(sim, Faction.Blue, new Vec3(19_500, 20_000, 8_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 23_000, 8_000)); // 3 km ahead
        sim.Aircraft.Add(leader);
        sim.Aircraft.Add(wingman);
        sim.Aircraft.Add(target);

        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(leader);
        sq.Members.Add(wingman); // a live mate: the pre-engagement combat spread applies
        var pilot = new Pilot { Aircraft = leader, Squadron = sq, ReactionTime = 2.0 };
        sim.AddPilot(pilot);

        leader.Contacts.Add(ContactOn(target, leader.Pos));
        wingman.Contacts.Add(ContactOn(target, wingman.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });

        // First tick: the merge begins (WVR rising edge) with a live mate, so a combat
        // spread is decided — but it is a discrete decision, held for the full reaction
        // time (2 s), not started instantly.
        pilot.Update(sim, 0.1);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver);

        // 15 more ticks (1.6 s): still inside the reaction window → still no maneuver.
        for (var i = 0; i < 15; i++)
            pilot.Update(sim, 0.1);
        Assert.Equal(ManeuverKind.None, pilot.ActiveManeuver);

        // 10 more ticks (2.6 s total): the gate has expired and the maneuver started.
        for (var i = 0; i < 10; i++)
            pilot.Update(sim, 0.1);
        Assert.Equal(ManeuverKind.CombatSpread, pilot.ActiveManeuver);
    }

    // --- G-LOC (T3.1a): the pilot's physiological g-limit ---------------------------
    //
    // A pilot held above their (skill-scaled) G-LOC threshold blacks out: sustained
    // over-threshold load for 5 s takes them out, and while unconscious they fly level
    // flight only (no tactics, no reaction gate, no safety overrides) until the load has
    // been comfortably low for the recovery time. The tests drive the aircraft's bank
    // directly (the load factor is 1/cos(bank)) and step the pilot without physics, so
    // they pin the pilot's physiology in isolation.

    /// <summary>A standard single-aircraft test battle with a pilot on an Engage order.</summary>
    private static (BattleSimulation sim, Aircraft a, Pilot pilot) NewGlocBattle(double skill = 0.5)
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

    /// <summary>
    /// Run <paramref name="ticks"/> pilot steps, forcing the aircraft to a coordinated-turn
    /// bank producing <paramref name="loadG"/> g before each step (the harness holds the
    /// load; the pilot's own commands do not change it while physics is not running).
    /// </summary>
    private static void HoldLoad(BattleSimulation sim, Aircraft a, Pilot pilot, int ticks, double loadG)
    {
        for (var i = 0; i < ticks; i++)
        {
            a.Bank = loadG > 1.0 ? Math.Acos(1.0 / loadG) : 0.0;
            pilot.Update(sim, 0.1);
        }
    }

    [Fact]
    public void A_Pilot_Held_At_9G_Blacks_Out()
    {
        var (sim, a, pilot) = NewGlocBattle(skill: 0.5); // threshold 8.0 g, recovery 3.0 s
        Assert.Equal(8.0, pilot.GLocThreshold, 3);

        // 40 ticks (4 s) at 9 g: the 5 s blackout exposure has not accumulated.
        HoldLoad(sim, a, pilot, 40, 9.0);
        Assert.False(pilot.IsUnconscious, "4 s of 9 g is short of the 5 s blackout exposure");

        // 15 more ticks (5.5 s total): the pilot has blacked out and is out of control —
        // level flight only (hands off the controls).
        HoldLoad(sim, a, pilot, 15, 9.0);
        Assert.True(pilot.IsUnconscious, "5.5 s of sustained 9 g must black the pilot out");
        Assert.Equal(0.0, pilot.TurnCommand);
        Assert.Equal(0.0, pilot.ClimbCommand);
        Assert.Equal(0.0, pilot.RollCommand);

        // Still pulling (9 g is above the 4 g recovery load): the pilot stays out.
        HoldLoad(sim, a, pilot, 20, 9.0);
        Assert.True(pilot.IsUnconscious, "A pilot still pulling above the recovery load cannot wake");

        // Released to wings level: 2 s of comfortable load is short of the 3 s recovery.
        HoldLoad(sim, a, pilot, 20, 1.0);
        Assert.True(pilot.IsUnconscious, "Recovery needs the full recovery time at comfortable load");

        // 1.5 s more (3.5 s total): the pilot regains consciousness.
        HoldLoad(sim, a, pilot, 15, 1.0);
        Assert.False(pilot.IsUnconscious, "The pilot should have regained consciousness");

        // The blackout and the recovery are logged.
        Assert.Contains(sim.Events, e => e.Type == SimEventType.Info && e.Message.Contains("blacks out"));
        Assert.Contains(sim.Events, e => e.Type == SimEventType.Info && e.Message.Contains("regains consciousness"));
    }

    [Fact]
    public void Below_The_Gloc_Threshold_The_Pilot_Stays_Awake()
    {
        var (sim, a, pilot) = NewGlocBattle(skill: 0.5); // threshold 8.0 g
        // 20 s of 6 g (a hard but tolerable turn): below the threshold, so no exposure
        // accumulates and the pilot never blacks out.
        HoldLoad(sim, a, pilot, 200, 6.0);
        Assert.False(pilot.IsUnconscious, "6 g is below the 8 g threshold; the pilot must stay conscious");
    }

    [Fact]
    public void The_Gloc_Threshold_Spans_The_Untrained_Range_7_To_9()
    {
        var (sim1, a1, pilot1) = NewGlocBattle(skill: 1.0);
        var (sim0, a0, pilot0) = NewGlocBattle(skill: 0.0);
        var (simHalf, aHalf, pilotHalf) = NewGlocBattle(skill: 0.5);
        // A top-skill pilot tolerates 9 g; a poor one blacks out at 7 g; the default 0.5
        // sits in between at 8 g.
        Assert.Equal(9.0, pilot1.GLocThreshold, 3);
        Assert.Equal(7.0, pilot0.GLocThreshold, 3);
        Assert.Equal(8.0, pilotHalf.GLocThreshold, 3);

        // 5.5 s of 7.5 g: over the poor pilot's 7 g threshold (blackout), under the
        // top-skill pilot's 9 g threshold (awake).
        HoldLoad(sim1, a1, pilot1, 55, 7.5);
        Assert.False(pilot1.IsUnconscious, "7.5 g is below the top-skill pilot's 9 g threshold");
        HoldLoad(sim0, a0, pilot0, 55, 7.5);
        Assert.True(pilot0.IsUnconscious, "7.5 g is above the poor pilot's 7 g threshold");
    }

    [Fact]
    public void Gloc_Exposure_Decays_When_The_Load_Drops()
    {
        var (sim, a, pilot) = NewGlocBattle(skill: 0.5); // threshold 8.0 g
        // 3 s of 9 g (exposure 3 s — short of the 5 s blackout), then 10 s of wings level
        // (the exposure decays to ~0), then another 3 s of 9 g: the decayed exposure plus
        // the new 3 s is still short of 5 s, so the pilot stays awake. Without the decay
        // the accumulated 6 s would have blacked them out.
        HoldLoad(sim, a, pilot, 30, 9.0);
        HoldLoad(sim, a, pilot, 100, 1.0);
        HoldLoad(sim, a, pilot, 30, 9.0);
        Assert.False(pilot.IsUnconscious, "Decayed exposure must not re-trigger the blackout");
    }

    [Fact]
    public void Recovery_Restarts_If_The_Pilot_Pulls_Up_Again()
    {
        var (sim, a, pilot) = NewGlocBattle(skill: 0.5); // recovery 3.0 s at < 4 g
        HoldLoad(sim, a, pilot, 55, 9.0); // blacked out (5.5 s of 9 g)
        Assert.True(pilot.IsUnconscious);

        // 2 s of comfortable load (recovery 2.0 < 3.0), then a pull to 5 g (above the
        // 4 g recovery load): the recovery restarts from zero.
        HoldLoad(sim, a, pilot, 20, 1.0);
        Assert.True(pilot.IsUnconscious, "2 s of comfortable load is short of the 3 s recovery");
        HoldLoad(sim, a, pilot, 10, 5.0); // pulling up again
        HoldLoad(sim, a, pilot, 20, 1.0); // 2 s more — without the reset this would have recovered
        Assert.True(pilot.IsUnconscious, "Pulling up again must restart the recovery");
    }

    [Fact]
    public void An_Unconscious_Pilot_Flies_Level_And_Does_Not_React()
    {
        var (sim, a, pilot) = NewGlocBattle(skill: 0.5);
        // A live enemy missile inbound from 1 km ahead (inside the MAW band).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(21_000, 20_000, 8_000), // 1 km to the east
            Vel = new Vec3(-100, 0, 0),
        };
        sim.Missiles.Add(m);

        // 5 ticks (0.5 s): the default pilot (ReactionTime 0) reacts immediately and is
        // evading — and the pull blacks them out.
        HoldLoad(sim, a, pilot, 5, 9.0);
        Assert.Equal(PilotState.Evade, pilot.State);
        HoldLoad(sim, a, pilot, 50, 9.0); // 5.5 s total at 9 g
        Assert.True(pilot.IsUnconscious);

        // Out of control: even though the missile is still inbound and the pilot is in
        // Evade, the commands are level flight (an unconscious pilot does not evade).
        for (var i = 0; i < 20; i++)
        {
            HoldLoad(sim, a, pilot, 1, 9.0);
            Assert.Equal(0.0, pilot.TurnCommand);
            Assert.Equal(0.0, pilot.ClimbCommand);
        }

        // Released to wings level: the pilot wakes after the 3 s recovery, is still in
        // Evade (the state was intact through the blackout), and resumes the evasion
        // (a non-level command) — the pending plan is not lost.
        HoldLoad(sim, a, pilot, 35, 1.0);
        Assert.False(pilot.IsUnconscious, "The pilot should have regained consciousness");
        Assert.Equal(PilotState.Evade, pilot.State);
        Assert.True(pilot.TurnCommand != 0.0 || pilot.ClimbCommand != 0.0,
            "The recovered pilot must resume the evasion, not keep flying level");
    }

    [Fact]
    public void The_Gloc_Is_Deterministic()
    {
        // Two identical battles (same seed): the blackout/recovery timeline must be
        // identical — the G-LOC model is a pure function of state (no RNG).
        var (simA, aA, pilotA) = NewGlocBattle(skill: 0.5);
        var (simB, aB, pilotB) = NewGlocBattle(skill: 0.5);
        // 6 s of 9 g (blackout at 5 s), 10 s of wings level (recovery at 3 s), 6 s of
        // 9 g again (re-blackout at 5 s) — a timeline with all three transitions.
        var loads = new[] {
            Enumerable.Repeat(9.0, 60).ToArray(),
            Enumerable.Repeat(1.0, 100).ToArray(),
            Enumerable.Repeat(9.0, 60).ToArray(),
        }.SelectMany(l => l).ToArray();
        var timelineA = new List<bool>();
        var timelineB = new List<bool>();
        for (var i = 0; i < loads.Length; i++)
        {
            var g = loads[i];
            aA.Bank = g > 1.0 ? Math.Acos(1.0 / g) : 0.0;
            aB.Bank = g > 1.0 ? Math.Acos(1.0 / g) : 0.0;
            pilotA.Update(simA, 0.1);
            pilotB.Update(simB, 0.1);
            timelineA.Add(pilotA.IsUnconscious);
            timelineB.Add(pilotB.IsUnconscious);
        }
        Assert.Contains(true, timelineA); // sanity: the pattern does black the pilot out
        Assert.Contains(false, timelineA.Skip(60)); // …and the pilot recovers (and re-blacks-out)
        Assert.Equal(timelineA, timelineB);
    }

    // --- SA (T3.1b): situational awareness under workload -----------------------------
    //
    // A pilot who has been evading inbound missiles loses the picture: their situational
    // awareness (SA) decays, and they react more slowly. High workload (an inbound
    // missile being evaded) decays SA fully over 45 s; when the threat is gone it
    // recovers over 15 s. (The sustained-G cost of hard turns is the G-LOC model's; SA
    // is the cognitive cost of threat overload.) The effect on the reaction gate (T1.4)
    // is per-kind: trained reflexes degrade mildly (×1.5 at zero SA), deliberate
    // decisions more strongly (×2). At full SA the delays are exactly the T1.4 values.
    // The SA dynamics tests drive the workload through real states (an inbound missile);
    // the delay-formula tests set SA directly.

    /// <summary>A standard single-aircraft test battle with a pilot on an Engage order.</summary>
    private static (BattleSimulation sim, Aircraft a, Pilot pilot) NewSaBattle(double reactionTime = 0.0)
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        sim.Aircraft.Add(a);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq, ReactionTime = reactionTime };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        return (sim, a, pilot);
    }

    /// <summary>A live enemy missile inbound from 1 km ahead (inside the MAW band).</summary>
    private static Missile NewInboundMissile(BattleSimulation sim, Aircraft a) => new(sim.NextId())
    {
        Type = MissileTypes.Ir,
        LauncherId = 999,
        Faction = Faction.Red,
        TargetId = a.Id,
        Pos = new Vec3(21_000, 20_000, 8_000), // 1 km to the east
        Vel = new Vec3(-100, 0, 0),
    };

    [Fact]
    public void Situational_Awareness_Decays_Under_High_Workload_And_Recovers_At_Low()
    {
        var (sim, a, pilot) = NewSaBattle();
        // 10 s of low workload (engaging, no threat, no maneuver): SA stays full.
        for (var i = 0; i < 100; i++)
            pilot.Update(sim, 0.1);
        Assert.Equal(1.0, pilot.SituationalAwareness, 3);

        // A live inbound missile: the pilot evades (high workload) for 46 s — SA fully
        // decays. (46 s, not 45: the workload is sampled at the top of the tick, so the
        // first tick of the evade still counts the previous state's low workload.)
        var m = NewInboundMissile(sim, a);
        sim.Missiles.Add(m);
        for (var i = 0; i < 460; i++)
            pilot.Update(sim, 0.1);
        Assert.Equal(0.0, pilot.SituationalAwareness, 3);

        // The missile is destroyed: the pilot reforms (low workload) and recovers in 15 s.
        // (16 s, not 15: the first tick of the reform still counts the evade's high
        // workload, so a full 15 s of recovery needs one extra tick.)
        m.State = MissileState.Dead;
        for (var i = 0; i < 160; i++)
            pilot.Update(sim, 0.1);
        Assert.Equal(1.0, pilot.SituationalAwareness, 3);
    }

    [Fact]
    public void A_Fresh_Pilot_Keeps_The_T14_Reaction_Delays()
    {
        var (_, _, pilot) = NewSaBattle(reactionTime: 2.0);
        pilot.SituationalAwareness = 1.0; // full SA: the T1.4 behaviour, unchanged
        Assert.Equal(0.5, pilot.ReactionDelay(PendingKind.Evade), 3);     // 25% reflex
        Assert.Equal(0.7, pilot.ReactionDelay(PendingKind.SamBreak), 3);  // 35% reflex
        Assert.Equal(2.0, pilot.ReactionDelay(PendingKind.Rtb), 3);       // full (deliberate)
        Assert.Equal(2.0, pilot.ReactionDelay(PendingKind.EnterAttack), 3);
        Assert.Equal(2.0, pilot.ReactionDelay(PendingKind.Maneuver), 3);
    }

    [Fact]
    public void A_Fatigued_Pilot_Reacts_More_Slowly_And_Reflexes_Degrade_Less_Than_Deliberate_Decisions()
    {
        var (_, _, pilot) = NewSaBattle(reactionTime: 2.0);
        pilot.SituationalAwareness = 0.0; // fully degraded (45 s of sustained high workload)
        // Trained reflexes degrade mildly (×1.5): the missile-break reflex goes 0.5 s → 0.75 s,
        // the SAM break 0.7 s → 1.05 s.
        Assert.Equal(0.75, pilot.ReactionDelay(PendingKind.Evade), 3);
        Assert.Equal(1.05, pilot.ReactionDelay(PendingKind.SamBreak), 3);
        // Deliberate decisions degrade more strongly (×2): a 2 s decision takes 4 s.
        Assert.Equal(4.0, pilot.ReactionDelay(PendingKind.Rtb), 3);
        Assert.Equal(4.0, pilot.ReactionDelay(PendingKind.Maneuver), 3);
        // The reflex stays far faster than the deliberate decision, even at zero SA — the
        // per-kind extension (not a single scaled number).
        Assert.True(pilot.ReactionDelay(PendingKind.Evade) < pilot.ReactionDelay(PendingKind.Rtb) / 4,
            "A fatigued pilot's reflex must stay much faster than their deliberate decisions");
    }

    [Fact]
    public void A_Fatigued_Pilot_Takes_Longer_To_Make_A_Deliberate_Decision_End_To_End()
    {
        // End to end, through the reaction gate: the same RTB trigger takes nearly twice
        // as long for a fatigued pilot (degraded SA) as for a fresh one.
        var (sim, a, pilot) = NewSaBattle(reactionTime: 2.0);
        // Fatigue: 30 s of high workload (evading an inbound missile) degrades SA to ~0.35.
        var m = NewInboundMissile(sim, a);
        sim.Missiles.Add(m);
        for (var i = 0; i < 300; i++)
            pilot.Update(sim, 0.1);
        Assert.True(pilot.SituationalAwareness < 0.5, "SA must still be degraded");

        // The missile dies and the fuel is far below bingo: the pilot exits the evade and
        // the RTB decision arms with the fatigued delay (2 s × ~1.66 ≈ 3.3 s, ±15% skill
        // variance → 2.8–3.8 s — a fresh pilot's 2 s base, ±15% → 1.7–2.3 s; the bands do
        // not overlap), so the RTB has not applied at 2.5 s (the fatigued delay alone is
        // ≥ 2.8 s) ...
        m.State = MissileState.Dead;
        a.Fuel = 100;
        for (var i = 0; i < 25; i++)
            pilot.Update(sim, 0.1);
        Assert.True(pilot.State != PilotState.Rtb,
            "A fatigued pilot must not RTB on the fresh 2 s delay");
        // ... but has by 5.0 s (the fatigued delay, at most ~3.8 s, has elapsed).
        for (var i = 0; i < 25; i++)
            pilot.Update(sim, 0.1);
        Assert.True(pilot.State == PilotState.Rtb,
            "The RTB should have applied once the fatigued delay elapsed");
    }

    [Fact]
    public void An_Unconscious_Pilot_Sa_Recovers_While_Out()
    {
        // A pilot who blacks out (G-LOC) is out of control — not working — so their SA
        // recovers while they are out, instead of staying degraded.
        var (sim, a, pilot) = NewSaBattle();
        var m = NewInboundMissile(sim, a);
        sim.Missiles.Add(m);
        // 5.5 s of 9 g while evading (high workload): SA decays 1 → ~0.88 over the 5.4 s
        // of conscious work, and the pilot blacks out at 5 s (sustained over-threshold
        // load) and stays out (still pulling). (Short enough that the SA has not yet had
        // time to recover while the pilot is out — recovery takes 15 s.)
        HoldLoad(sim, a, pilot, 55, 9.0);
        Assert.True(pilot.IsUnconscious);
        var saWhileOut = pilot.SituationalAwareness;
        Assert.True(saWhileOut < 1.0, "SA must have degraded under the sustained workload");

        // The missile dies and the load drops to 1 g: the pilot wakes after the 3 s
        // recovery (at skill 0.5) — and their SA has risen while they were out.
        m.State = MissileState.Dead;
        HoldLoad(sim, a, pilot, 40, 1.0);
        Assert.False(pilot.IsUnconscious, "The pilot should have regained consciousness");
        var saAtWake = pilot.SituationalAwareness;
        Assert.True(saAtWake > saWhileOut,
            "SA must recover while the pilot is unconscious (an out-of-control pilot is not working)");

        // ... and finishes recovering at low workload.
        HoldLoad(sim, a, pilot, 120, 1.0);
        Assert.Equal(1.0, pilot.SituationalAwareness, 3);
    }

    [Fact]
    public void The_Sa_Is_Deterministic()
    {
        // Two identical battles (same seed, same missile timeline): the SA trajectory and
        // the state timeline must be identical — the SA model is a pure function of the
        // workload history (no RNG).
        var (simA, aA, pilotA) = NewSaBattle();
        var (simB, aB, pilotB) = NewSaBattle();
        var mA = NewInboundMissile(simA, aA);
        simA.Missiles.Add(mA);
        var mB = NewInboundMissile(simB, aB);
        simB.Missiles.Add(mB);

        var saA = new List<double>();
        var saB = new List<double>();
        var statesA = new List<PilotState>();
        var statesB = new List<PilotState>();
        for (var i = 0; i < 400; i++)
        {
            if (i == 300)
            {
                mA.State = MissileState.Dead;
                mB.State = MissileState.Dead;
            }
            pilotA.Update(simA, 0.1);
            pilotB.Update(simB, 0.1);
            saA.Add(pilotA.SituationalAwareness);
            saB.Add(pilotB.SituationalAwareness);
            statesA.Add(pilotA.State);
            statesB.Add(pilotB.State);
        }
        Assert.True(saA.Min() < 0.5, "The sustained workload must really degrade SA");
        Assert.Equal(saA, saB);
        Assert.Equal(statesA, statesB);
    }

    // --- Reaction variance (T3.1c): a poor pilot is slow *and* inconsistent ---------
    //
    // A poor pilot's reaction time varies from decision to decision: up to ±30% on a
    // deliberate decision, ±15% on a trained reflex (at skill 0); the spread shrinks
    // linearly to zero at skill 1 (a top-skill pilot is exactly on time). The draw comes
    // from the battle RNG, so the battle stays deterministic (same seed ⇒ same draws).

    [Fact]
    public void A_Poor_Pilots_Reaction_Time_Varies_But_A_Top_Skill_Pilots_Does_Not()
    {
        var (sim, a, pilot) = NewSaBattle(reactionTime: 2.0);

        // A skill-0 pilot (full variance): 200 draws on a deliberate decision stay within
        // the ±30% band and really spread; a trained reflex stays within the ±15% band
        // and spreads less.
        a.Skill = 0.0;
        var dMin = double.MaxValue;
        var dMax = 0.0;
        var rMin = double.MaxValue;
        var rMax = 0.0;
        for (var i = 0; i < 200; i++)
        {
            var d = pilot.ReactionVariance(sim, PendingKind.Rtb);
            var r = pilot.ReactionVariance(sim, PendingKind.Evade);
            dMin = Math.Min(dMin, d);
            dMax = Math.Max(dMax, d);
            rMin = Math.Min(rMin, r);
            rMax = Math.Max(rMax, r);
        }
        Assert.InRange(dMin, 0.7 - 1e-9, 1.3 + 1e-9);
        Assert.InRange(dMax, 0.7 - 1e-9, 1.3 + 1e-9);
        Assert.True(dMax - dMin > 0.4,
            $"a poor pilot's deliberate reaction time must vary (observed {dMin:F3}..{dMax:F3})");
        Assert.InRange(rMin, 0.85 - 1e-9, 1.15 + 1e-9);
        Assert.InRange(rMax, 0.85 - 1e-9, 1.15 + 1e-9);
        Assert.True(rMax - rMin > 0.1,
            $"a poor pilot's reflex must vary too (observed {rMin:F3}..{rMax:F3})");
        Assert.True(rMax - rMin < dMax - dMin, "trained reflexes vary less than deliberate decisions");

        // A top-skill pilot: exactly on time, every time (no variance, no draw).
        a.Skill = 1.0;
        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(1.0, pilot.ReactionVariance(sim, PendingKind.Rtb), 9);
            Assert.Equal(1.0, pilot.ReactionVariance(sim, PendingKind.Evade), 9);
        }
    }

    [Fact]
    public void The_Reaction_Variance_Is_Deterministic()
    {
        // Two identical battles (same seed, same missile timeline, a non-zero reaction
        // time so the gate really draws): the variance draws come from the battle RNG,
        // so the state trajectory must be identical across runs.
        var (simA, aA, pilotA) = NewSaBattle(reactionTime: 2.0);
        var (simB, aB, pilotB) = NewSaBattle(reactionTime: 2.0);
        var mA = NewInboundMissile(simA, aA);
        simA.Missiles.Add(mA);
        var mB = NewInboundMissile(simB, aB);
        simB.Missiles.Add(mB);

        var statesA = new List<PilotState>();
        var statesB = new List<PilotState>();
        for (var i = 0; i < 400; i++)
        {
            if (i == 300)
            {
                mA.State = MissileState.Dead;
                mB.State = MissileState.Dead;
            }
            pilotA.Update(simA, 0.1);
            pilotB.Update(simB, 0.1);
            statesA.Add(pilotA.State);
            statesB.Add(pilotB.State);
        }
        Assert.Contains(PilotState.Evade, statesA); // sanity: the gate must have been exercised
        Assert.Equal(statesA, statesB);
    }
}

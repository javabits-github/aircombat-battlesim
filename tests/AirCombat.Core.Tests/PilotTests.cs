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
    private static AircraftModel ConvModel() => new()
    {
        Name = "Conv", Mass = 9500, WingArea = 42, Cd0 = 0.020, KInduced = 0.10,
        MaxThrust = 115_000, MilitaryThrust = 70_000, MaxG = 8, MaxSpeed = 590,
        StallSpeed = 130, FuelCapacity = 3200, FuelBurn = 0.85, FuelReserve = 400,
        MaxAltitude = 16_000, RadarRange = 45_000, VisualRange = 6_000,
        Rcs = 1.0, JammerRange = 0, HasDataLink = true,
    };

    private static BattleSimulation NewSim() => new(1234)
    {
        Area = new BattleArea
        {
            Name = "Test", Era = Era.Modern, Width = 40_000, Depth = 40_000,
            BlueBase = new Vec3(4_000, 4_000, 0), RedBase = new Vec3(36_000, 36_000, 0),
            Terrain = FlatTerrain.Instance,
            Geo = new GeoTransform(12.0, 115.0),
        },
        Weather = Weather.Clear(),
    };

    private static Aircraft NewAircraft(BattleSimulation sim, Faction faction, Vec3 pos,
        Loadout? loadout = null, double fuel = 2_000, double skill = 0.5, double heading = 0) => new(sim.NextId())
    {
        Callsign = faction.ToString(),
        Faction = faction,
        Model = ConvModel(),
        Loadout = loadout ?? new Loadout(),
        Pos = pos,
        Heading = heading,
        Speed = 300,
        Fuel = fuel,
        Skill = skill,
    };

    /// <summary>A sensor contact on <paramref name="target"/> as seen from <paramref name="from"/>.</summary>
    private static Contact ContactOn(Aircraft target, Vec3 from, SensorType source = SensorType.Radar) => new()
    {
        TargetId = target.Id,
        EstimatedPosition = target.Pos,
        Range = (target.Pos - from).Length,
        Quality = 1.0,
        Source = source,
    };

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
        // Same altitude as the target → a barrel-roll attack: a roll + afterburners.
        Assert.True(Math.Abs(pilot.RollCommand) > 1.0,
            $"Expected a barrel-roll attack, got RollCommand {pilot.RollCommand:F2}");
        Assert.True(a.Afterburner, "Expected afterburners during the guns attack");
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

    // --- Honest target acquisition (no god view) ---------------------------------

    [Fact]
    public void The_Pilot_Only_Acquires_Targets_In_Its_Sensor_Picture()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout(irMissiles: 4));
        var b = NewAircraft(sim, Faction.Red, new Vec3(20_000, 25_000, 8_000)); // 5 km ahead, in envelope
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
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), new Loadout(irMissiles: 4), heading: 0);
        sim.Aircraft.Add(a);
        // The *true* target is due west (90° off the nose, to the left).
        var b = NewAircraft(sim, Faction.Red, new Vec3(15_000, 20_000, 8_000));
        sim.Aircraft.Add(b);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);

        // The sensor *estimate* is due north (straight ahead) — 5 km, in the IR envelope.
        a.Contacts.Add(new Contact
        {
            TargetId = b.Id,
            EstimatedPosition = new Vec3(20_000, 25_000, 8_000), // due north
            EstimatedVelocity = Vec3.Zero,
            Range = 5_000,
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
}

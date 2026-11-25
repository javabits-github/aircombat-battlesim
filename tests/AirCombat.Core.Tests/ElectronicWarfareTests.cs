using AirCombat.Core.Air;
using AirCombat.Core.EW;
using AirCombat.Core.Geo;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the per-aircraft electronic-warfare / self-protection suite: the RWR
/// (passive warning when an enemy radar has a track on us) and the countermeasures
/// (flares vs IR, chaff vs radar) that are deployed automatically when a missile is close.
/// </summary>
public class ElectronicWarfareTests
{
    private static AircraftModel ConvModel(double radarRange = 45_000, double jammerRange = 0) => new()
    {
        Name = "Conv", Mass = 9500, WingArea = 42, Cd0 = 0.020, KInduced = 0.10,
        MaxThrust = 115_000, MilitaryThrust = 70_000, MaxG = 8, MaxSpeed = 590,
        StallSpeed = 130, FuelCapacity = 3200, FuelBurn = 0.85, FuelReserve = 400,
        MaxAltitude = 16_000, RadarRange = radarRange, VisualRange = 6_000,
        Rcs = 1.0, JammerRange = jammerRange, HasDataLink = true,
    };

    private static Aircraft NewAircraft(BattleSimulation sim, Faction faction, Vec3 pos, AircraftModel model,
        Loadout? loadout = null) => new(sim.NextId())
    {
        Callsign = faction.ToString(),
        Faction = faction,
        Model = model,
        Loadout = loadout ?? new Loadout(),
        Pos = pos,
        Heading = 0,
        Speed = 300,
        Fuel = 2_000,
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

    [Fact]
    public void Rwr_Alerts_When_Tracked_By_Enemy_Radar()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = target });

        // The observer's radar puts a track on the target…
        sim.Sensors.UpdateContacts();
        // …so the target's RWR (which hears the enemy's emissions, not its data link) alerts.
        var ew = sim.GetEwSuite(target.Id)!;
        ew.Update(sim);

        Assert.True(ew.RwrAlert, "Expected the RWR to alert when tracked by an enemy radar");
        Assert.Equal(observer.Id, ew.RwrTrackerId);
    }

    [Fact]
    public void Rwr_Stays_Quiet_When_Not_Tracked()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel(radarRange: 5_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(30_000, 0, 8_000), ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = target });

        // The observer's radar (5 km) does not reach the target (30 km), so no track, no alert.
        sim.Sensors.UpdateContacts();
        var ew = sim.GetEwSuite(target.Id)!;
        ew.Update(sim);

        Assert.False(ew.RwrAlert, "Expected no RWR alert when the enemy radar does not reach us");
    }

    [Fact]
    public void Flares_Are_Deployed_When_An_Ir_Missile_Is_Close()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel(), new Loadout(flares: 100, chaff: 100));
        a.Skill = 1.0;
        sim.Aircraft.Add(a);
        sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });

        // An IR missile inbound, within the 1000 m countermeasure band.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(500, 0, 8_000),
            Vel = new Vec3(-100, 0, 0),
        };
        sim.Missiles.Add(m);

        var flaresBefore = a.Loadout.Flares;
        sim.GetEwSuite(a.Id)!.Update(sim);

        // The flare is always consumed when an IR missile is close (the decoy roll is
        // probabilistic, but the deployment is not) — so the inventory must drop.
        Assert.True(a.Loadout.Flares < flaresBefore,
            $"Expected flares to be deployed against the inbound IR missile ({flaresBefore} -> {a.Loadout.Flares})");
    }

    [Fact]
    public void No_Countermeasures_When_No_Missile_Is_Close()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel(), new Loadout(flares: 100, chaff: 100));
        sim.Aircraft.Add(a);
        sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });

        // A missile far away (beyond the 1000 m band) does not trigger countermeasures.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(5_000, 0, 8_000),
            Vel = new Vec3(-100, 0, 0),
        };
        sim.Missiles.Add(m);

        var flaresBefore = a.Loadout.Flares;
        sim.GetEwSuite(a.Id)!.Update(sim);

        Assert.Equal(flaresBefore, a.Loadout.Flares); // no flares spent on a distant missile
    }

    // --- Decoy → re-acquire loop (R7) ----------------------------------------------

    [Fact]
    public void A_Missile_Is_Bursted_At_Most_Once()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000), ConvModel(), new Loadout(flares: 100));
        a.PrevPos = a.Pos;
        sim.Aircraft.Add(a);
        var ew = sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });

        // An IR missile within the 1 km countermeasure band, inbound on the aircraft.
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Blue,
            TargetId = a.Id,
            OriginalTargetId = a.Id,
            Pos = new Vec3(500, 0, 8_000),
            Vel = Vec3.Zero,
            State = MissileState.Seek,
        };
        sim.Missiles.Add(m);

        // Run the EW suite several ticks. The _bursted set ensures the missile is bursted
        // at most once, so the flares drop by exactly BurstSize (3) regardless of whether
        // the decoy roll succeeds — the probabilistic outcome must not affect the inventory.
        for (var i = 0; i < 5; i++)
            ew.Update(sim);

        Assert.Equal(100 - 3, a.Loadout.Flares); // exactly one burst of 3 flares
    }

    // --- X10: the MAW / RWR position estimates (R8) --------------------------------
    // The MAW and RWR are passive sensors: they measure a bearing + rough range, not the
    // exact position. The pilot's evade (MAW) and SAM-site avoidance (RWR) steer on these
    // estimates, not on the true positions — so the evasion is honest and carries the
    // sensor's bearing/range error. These tests pin that the estimates are populated and
    // close to the true positions (R8: they were never directly asserted, only their
    // downstream effect on the pilot's maneuvers).

    [Fact]
    public void The_Maw_Estimate_Is_Close_To_The_Missiles_True_Position()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel());
        sim.Aircraft.Add(a);
        var ew = sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });

        // An IR missile inbound, 500 m east (same altitude, within the 7 km MAW range).
        var m = new Missile(sim.NextId())
        {
            Type = MissileTypes.Ir,
            LauncherId = 999,
            Faction = Faction.Red,
            TargetId = a.Id,
            Pos = new Vec3(500, 0, 8_000),
            Vel = new Vec3(-100, 0, 0),
        };
        sim.Missiles.Add(m);

        ew.Update(sim);

        var est = Assert.NotNull(ew.InboundMissileEstimate);
        var dist = (est - m.Pos).Length;
        Assert.True(dist < 500,
            $"The MAW estimate should be close to the missile's true position (got {dist:F0} m off)");
    }

    [Fact]
    public void The_GroundRwr_Estimate_Is_Close_To_The_Sites_True_Position()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 1_000), ConvModel());
        sim.Aircraft.Add(a);
        var ew = sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = a });

        // A ground radar (blue) that has a track on the aircraft.
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW Radar",
            Faction = Faction.Blue,
            Position = new Vec3(0, 0, 0),
            Range = 80_000,
            Height = 100,
        };
        sim.AddGroundUnit(radar);
        radar.Contacts.Add(new Contact
        {
            TargetId = a.Id,
            EstimatedPosition = a.Pos,
            Range = (a.Pos - radar.Position).Length,
            Quality = 1.0,
            Source = SensorType.Radar,
        });

        sim.BuildRwrPictures();
        ew.Update(sim);

        var est = Assert.NotNull(ew.GroundRwrEstimate);
        var dist = (est - radar.Position).Length;
        Assert.True(dist < 1_000,
            $"The RWR estimate should be close to the site's true position (got {dist:F0} m off)");
    }
}

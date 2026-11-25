using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Geo;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the ground layer: the radar horizon (the key low-altitude-penetration
/// constraint — a ground radar cannot see a low target beyond ~4.124·(√h₁+√h₂) km),
/// honest ground detection (range, faction, horizon), and the SAM site's fire-control
/// loop (select a target from the shared picture, launch in envelope, respect ammo and
/// reload over time).
/// </summary>
public class GroundTests
{
    private static AircraftModel ConvModel() => new()
    {
        Name = "Conv", Mass = 9500, WingArea = 42, Cd0 = 0.020, KInduced = 0.10,
        MaxThrust = 115_000, MilitaryThrust = 70_000, MaxG = 8, MaxSpeed = 590,
        StallSpeed = 130, FuelCapacity = 3200, FuelBurn = 0.85, FuelReserve = 400,
        MaxAltitude = 16_000, RadarRange = 45_000, VisualRange = 6_000,
        Rcs = 1.0, JammerRange = 0, HasDataLink = true,
    };

    private static BattleSimulation NewSim(double width = 40_000) => new(1234)
    {
        Area = new BattleArea
        {
            Name = "Test", Era = Era.Modern, Width = width, Depth = width,
            BlueBase = new Vec3(width * 0.10, width * 0.10, 0),
            RedBase = new Vec3(width * 0.90, width * 0.90, 0),
            Terrain = FlatTerrain.Instance,
            Geo = new GeoTransform(12.0, 115.0),
        },
        Weather = Weather.Clear(),
    };

    private static Aircraft NewAircraft(BattleSimulation sim, Faction faction, Vec3 pos) => new(sim.NextId())
    {
        Callsign = faction.ToString(),
        Faction = faction,
        Model = ConvModel(),
        Loadout = new Loadout(),
        Pos = pos,
        Heading = 0,
        Speed = 300,
        Fuel = 2_000,
    };

    private static Contact ContactOn(Aircraft target, Vec3 from) => new()
    {
        TargetId = target.Id,
        EstimatedPosition = target.Pos,
        Range = (target.Pos - from).Length,
        Quality = 1.0,
        Source = SensorType.Radar,
    };

    // --- Radar horizon -----------------------------------------------------------

    [Fact]
    public void Radar_Horizon_Grows_With_Sensor_And_Target_Height()
    {
        var low = GroundSensorSystem.RadarHorizon(100, 100);
        var highRadar = GroundSensorSystem.RadarHorizon(1000, 100);
        var highTarget = GroundSensorSystem.RadarHorizon(100, 1000);

        Assert.True(highRadar > low, "A higher radar sees a longer horizon");
        Assert.True(highTarget > low, "A higher-flying target is visible over a longer horizon");
    }

    [Fact]
    public void A_Target_Beyond_The_Radar_Horizon_Is_Not_Detected()
    {
        // A wide map so a target can sit beyond the horizon yet inside the nominal range.
        var sim = NewSim(width: 200_000);
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW Radar",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            Range = 200_000,
            Height = 100,
        };
        sim.AddGroundUnit(radar);

        // Horizon for a 100 m radar and a 100 m target ≈ 4124·(10+10) ≈ 82 km.
        var near = NewAircraft(sim, Faction.Blue, new Vec3(50_000, 0, 100));  // 50 km, within horizon
        var far = NewAircraft(sim, Faction.Blue, new Vec3(100_000, 0, 100)); // 100 km, beyond horizon
        sim.Aircraft.Add(near); sim.Aircraft.Add(far);

        sim.GroundSensors.Update();

        Assert.Contains(radar.Contacts, c => c.TargetId == near.Id);
        Assert.DoesNotContain(radar.Contacts, c => c.TargetId == far.Id);
    }

    // --- Ground detection --------------------------------------------------------

    [Fact]
    public void A_Ground_Radar_Detects_An_Enemy_Aircraft_In_Range()
    {
        var sim = NewSim();
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW Radar",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            Range = 80_000,
            Height = 100,
        };
        sim.AddGroundUnit(radar);

        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 0, 8_000)); // 20 km east
        sim.Aircraft.Add(a);

        sim.GroundSensors.Update();

        Assert.Contains(radar.Contacts, c => c.TargetId == a.Id);
    }

    [Fact]
    public void A_Ground_Radar_Ignores_Friendlies()
    {
        var sim = NewSim();
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW Radar",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            Range = 80_000,
            Height = 100,
        };
        sim.AddGroundUnit(radar);

        var a = NewAircraft(sim, Faction.Red, new Vec3(20_000, 0, 8_000)); // same faction
        sim.Aircraft.Add(a);

        sim.GroundSensors.Update();

        Assert.DoesNotContain(radar.Contacts, c => c.TargetId == a.Id);
    }

    [Fact]
    public void A_Ground_Radar_Reports_Only_The_Radial_Velocity_Component()
    {
        var sim = NewSim();
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW Radar",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            Range = 80_000,
            Height = 100,
        };
        sim.AddGroundUnit(radar);

        // An aircraft 20 km east and 8 km up, flying due north (Heading 0). Its true
        // velocity is 300 m/s, but the line of sight from the radar (20000, 0, 8000) has
        // no north component, so the motion is purely *tangential* — the radial (closing)
        // component is zero. A Doppler radar measures only the radial component, so the
        // reported velocity must be ~0, not the full 300 m/s (R5: the last true-state read
        // in the contact pipeline).
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 0, 8_000));
        a.Heading = 0;   // due north
        a.Speed = 300;
        a.ClimbRate = 0;
        sim.Aircraft.Add(a);

        sim.GroundSensors.Update();

        var contact = radar.Contacts.Single(c => c.TargetId == a.Id);
        Assert.True(contact.EstimatedVelocity.Length < 1,
            $"Expected the reported (radial) velocity to be ~0 for tangential motion, got {contact.EstimatedVelocity.Length:F1} m/s (true speed {a.Speed} m/s)");
    }

    // --- SAM fire control --------------------------------------------------------

    [Fact]
    public void A_Sam_Site_Selects_And_Launches_On_A_Target_In_Envelope()
    {
        var sim = NewSim();
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 4)
        {
            Name = "SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
        };
        sim.AddGroundUnit(site);

        var a = NewAircraft(sim, Faction.Blue, new Vec3(10_000, 0, 8_000)); // ~13 km, in the 25 km envelope
        sim.Aircraft.Add(a);
        site.Contacts.Add(ContactOn(a, site.Position));

        var missilesBefore = sim.Missiles.Count;
        site.Update(sim, 0.1);

        Assert.Equal(a.Id, site.TargetId);
        Assert.Equal(missilesBefore + 1, sim.Missiles.Count);
        Assert.Equal(3, site.Missiles); // one fired
    }

    [Fact]
    public void A_Sam_Site_Does_Not_Launch_At_A_Friendly()
    {
        var sim = NewSim();
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 4)
        {
            Name = "SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
        };
        sim.AddGroundUnit(site);

        var a = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000)); // same faction
        sim.Aircraft.Add(a);
        site.Contacts.Add(ContactOn(a, site.Position));

        site.Update(sim, 0.1);

        Assert.Null(site.TargetId);
        Assert.Empty(sim.Missiles);
    }

    [Fact]
    public void A_Sam_Site_Does_Not_Launch_Outside_Its_Envelope()
    {
        var sim = NewSim();
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 4)
        {
            Name = "SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
        };
        sim.AddGroundUnit(site);

        var a = NewAircraft(sim, Faction.Blue, new Vec3(30_000, 0, 8_000)); // ~31 km > 25 km launch range
        sim.Aircraft.Add(a);
        site.Contacts.Add(ContactOn(a, site.Position));

        site.Update(sim, 0.1);

        Assert.Null(site.TargetId);
        Assert.Empty(sim.Missiles);
    }

    // --- Honest fire gate (no god-view) ------------------------------------------
    // The SAM fire gate must act on the fire-control radar's *estimated* position, not the
    // target's true state. ContactOn sets EstimatedPosition = the true position, so it
    // cannot distinguish the two; this test uses an *offset* estimate to pin the honest path.

    [Fact]
    public void Sam_Launch_Gates_On_The_Contact_Estimate_Not_The_True_Position()
    {
        var sim = NewSim();
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 4)
        {
            Name = "SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
        };
        sim.AddGroundUnit(site);

        // The *true* target is ~31 km away — outside the 25 km SAM launch range.
        var a = NewAircraft(sim, Faction.Blue, new Vec3(30_000, 0, 8_000));
        sim.Aircraft.Add(a);

        // But the fire-control radar *estimate* is ~13 km away — inside the envelope. An
        // honest fire gate acts on the estimate (so it launches); a god-view gate would
        // read the true 31 km and refuse.
        var contact = new Contact
        {
            TargetId = a.Id,
            EstimatedPosition = new Vec3(10_000, 0, 8_000), // in envelope
            Range = 10_000,
            Quality = 1.0,
            Source = SensorType.Radar,
        };

        var launched = sim.Weapons.TryLaunchSam(site, contact);

        Assert.True(launched, "The SAM fire gate must use the contact estimate, not the target's true position");
    }

    [Fact]
    public void A_Sam_Site_Reloads_Missiles_Over_Time()
    {
        var sim = NewSim();
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 2)
        {
            Name = "SAM",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            ReloadTime = 10, // reload one missile every 10 s
        };
        sim.AddGroundUnit(site);

        var a = NewAircraft(sim, Faction.Blue, new Vec3(10_000, 0, 8_000));
        sim.Aircraft.Add(a);
        site.Contacts.Add(ContactOn(a, site.Position));

        // Fire the full battery until it is empty.
        for (var i = 0; i < 200 && site.Missiles > 0; i++)
            site.Update(sim, 0.1);
        Assert.Equal(0, site.Missiles);

        // The target is now gone, so the site has nothing to fire at — it just reloads.
        a.Alive = false;
        for (var i = 0; i < 150; i++) // 15 s
            site.Update(sim, 0.1);

        Assert.True(site.Missiles > 0, $"Expected the site to have reloaded, got {site.Missiles}");
    }
}

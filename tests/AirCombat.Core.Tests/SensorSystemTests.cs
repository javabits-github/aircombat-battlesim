using AirCombat.Core.Air;
using AirCombat.Core.EW;
using AirCombat.Core.Geo;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the air sensor system, the tactical data link, and the honest-sensing
/// headline: a pilot only ever sees what its sensors report. These pin the detection
/// rules (range, stealth, jamming, weather, terrain line-of-sight), the no-god-view
/// guarantee (contacts are noisy estimates, not truth), and the data-link sharing.
/// </summary>
public class SensorSystemTests
{
    /// <summary>A conventional (non-stealth) airframe so radar range is the full model value.</summary>
    private static AircraftModel ConvModel(double radarRange = 45_000, double rcs = 1.0,
        double jammerRange = 0, bool dataLink = true) => new()
    {
        Name = "Conv", Mass = 9500, WingArea = 42, Cd0 = 0.020, KInduced = 0.10,
        MaxThrust = 115_000, MilitaryThrust = 70_000, MaxG = 8, MaxSpeed = 590,
        StallSpeed = 130, FuelCapacity = 3200, FuelBurn = 0.85, FuelReserve = 400,
        MaxAltitude = 16_000, RadarRange = radarRange, VisualRange = 6_000,
        Rcs = rcs, JammerRange = jammerRange, HasDataLink = dataLink,
    };

    private static Aircraft NewAircraft(BattleSimulation sim, Faction faction, Vec3 pos, AircraftModel model) => new(sim.NextId())
    {
        Callsign = faction.ToString(),
        Faction = faction,
        Model = model,
        Loadout = new Loadout(),
        Pos = pos,
        Heading = 0,
        Speed = 300,
        Fuel = 2_000,
    };

    private static BattleSimulation NewSim(Weather? weather = null, ITerrain? terrain = null) => new(1234)
    {
        Area = new BattleArea
        {
            Name = "Test", Era = Era.Modern, Width = 40_000, Depth = 40_000,
            BlueBase = new Vec3(4_000, 4_000, 0), RedBase = new Vec3(36_000, 36_000, 0),
            Terrain = terrain ?? FlatTerrain.Instance,
            Geo = new GeoTransform(12.0, 115.0),
        },
        Weather = weather ?? Weather.Clear(),
    };

    // --- Range gating ------------------------------------------------------------

    [Fact]
    public void Target_In_Range_Is_Detected()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel(radarRange: 20_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        Assert.Contains(observer.OwnContacts, c => c.TargetId == target.Id);
    }

    [Fact]
    public void Target_Out_Of_Range_Is_Not_Detected()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel(radarRange: 20_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(30_000, 0, 8_000), ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        Assert.DoesNotContain(observer.OwnContacts, c => c.TargetId == target.Id);
    }

    // --- Stealth -----------------------------------------------------------------

    [Fact]
    public void Stealth_Target_Is_Detected_At_Shorter_Range()
    {
        // A conventional target at 25 km is inside the 45 km radar range; a stealth
        // target (RCS 0.05) at the same range is outside the shrunken range
        // (45 km × 0.05^0.25 ≈ 21 km) and is not detected.
        var (simC, obsC, tgtC) = PairAt(25_000, targetRcs: 1.0);
        simC.Sensors.UpdateContacts();
        Assert.Contains(obsC.OwnContacts, c => c.TargetId == tgtC.Id);

        var (simS, obsS, tgtS) = PairAt(25_000, targetRcs: 0.05);
        simS.Sensors.UpdateContacts();
        Assert.DoesNotContain(obsS.OwnContacts, c => c.TargetId == tgtS.Id);
    }

    private static (BattleSimulation sim, Aircraft observer, Aircraft target) PairAt(double dist, double targetRcs)
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(dist, 0, 8_000), ConvModel(rcs: targetRcs));
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        return (sim, observer, target);
    }

    // --- No god-view -------------------------------------------------------------

    [Fact]
    public void Contact_Position_Is_A_Noisy_Estimate_Not_The_Truth()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        var contact = Assert.Single(observer.OwnContacts, c => c.TargetId == target.Id);

        var err = (contact.EstimatedPosition - target.Pos).Length;
        Assert.True(err > 0, "The estimate must not be the exact true position (no god-view)");
        Assert.True(err < 500, $"The estimate should be a bounded estimate of the truth, got {err:F0} m off");
    }

    // --- Weather -----------------------------------------------------------------

    [Fact]
    public void Bad_Weather_Degrades_Detection_Range()
    {
        var (simClear, obsClear, tgtClear) = PairAt(10_000, weather: Weather.Clear());
        simClear.Sensors.UpdateContacts();
        Assert.Contains(obsClear.OwnContacts, c => c.TargetId == tgtClear.Id);

        var (simStorm, obsStorm, tgtStorm) = PairAt(10_000, weather: Weather.Storm());
        simStorm.Sensors.UpdateContacts();
        Assert.DoesNotContain(obsStorm.OwnContacts, c => c.TargetId == tgtStorm.Id);
    }

    private static (BattleSimulation sim, Aircraft observer, Aircraft target) PairAt(double dist, Weather weather)
    {
        var sim = NewSim(weather: weather);
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(dist, 0, 8_000), ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);
        return (sim, observer, target);
    }

    // --- Terrain line-of-sight ---------------------------------------------------

    /// <summary>A flat map with a tall central plateau (a "mountain"). Symmetric, so the
    /// heightmap x/y convention does not matter.</summary>
    private static ITerrain MountainTerrain()
    {
        const int n = 20;
        var heights = new double[n, n];
        for (var x = 0; x < n; x++)
            for (var y = 0; y < n; y++)
                heights[x, y] = (x >= 8 && x <= 11 && y >= 8 && y <= 11) ? 5_000 : 0;
        return new HeightmapTerrain(heights, 0, 0, 2_000); // 40 km map
    }

    [Fact]
    public void Terrain_Masks_Line_Of_Sight()
    {
        var sim = NewSim(terrain: MountainTerrain());
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(5_000, 20_000, 2_000), ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(35_000, 20_000, 2_000), ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        // The 5000 m central mountain is taller than the 2000 m line of sight, so it blocks.
        Assert.DoesNotContain(observer.OwnContacts, c => c.TargetId == target.Id);
    }

    [Fact]
    public void Clear_Terrain_Allows_Detection()
    {
        var sim = NewSim(); // flat terrain
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(5_000, 20_000, 2_000), ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(35_000, 20_000, 2_000), ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        Assert.Contains(observer.OwnContacts, c => c.TargetId == target.Id);
    }

    // --- Data link ---------------------------------------------------------------

    [Fact]
    public void Data_Link_Shares_Allied_Contacts()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel(radarRange: 10_000));
        var ally = NewAircraft(sim, Faction.Blue, new Vec3(12_000, 0, 8_000), ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(15_000, 0, 8_000), ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(ally); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        sim.DataLink.Update();

        // The observer's own sensors do not reach the target (15 km > 10 km range)…
        Assert.DoesNotContain(observer.OwnContacts, c => c.TargetId == target.Id);
        // …but the data link shares the ally's contact, so the observer's full picture has it.
        Assert.Contains(observer.Contacts, c => c.TargetId == target.Id);
    }

    [Fact]
    public void Data_Link_Deduplicates_Contacts()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel(radarRange: 45_000));
        var ally1 = NewAircraft(sim, Faction.Blue, new Vec3(5_000, 0, 8_000), ConvModel(radarRange: 45_000));
        var ally2 = NewAircraft(sim, Faction.Blue, new Vec3(8_000, 0, 8_000), ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(ally1); sim.Aircraft.Add(ally2); sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        sim.DataLink.Update();

        // Two allies both detect the target; the merged picture carries exactly one contact.
        Assert.Single(observer.Contacts, c => c.TargetId == target.Id);
    }

    // --- Jamming -----------------------------------------------------------------

    [Fact]
    public void Jamming_Degrades_Radar_Range()
    {
        // Control: a non-jamming target at 30 km is detected (30 < 45 km).
        var sim1 = NewSim();
        var obs1 = NewAircraft(sim1, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel(radarRange: 45_000));
        var tgt1 = NewAircraft(sim1, Faction.Red, new Vec3(30_000, 0, 8_000), ConvModel(jammerRange: 0));
        sim1.Aircraft.Add(obs1); sim1.Aircraft.Add(tgt1);
        sim1.Sensors.UpdateContacts();
        Assert.Contains(obs1.OwnContacts, c => c.TargetId == tgt1.Id);

        // A jamming target at 30 km: once its jammer is on, the effective range halves
        // (45 → 22.5 km), so the target at 30 km drops out of the picture.
        var sim2 = NewSim();
        var obs2 = NewAircraft(sim2, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel(radarRange: 45_000));
        var tgt2 = NewAircraft(sim2, Faction.Red, new Vec3(30_000, 0, 8_000), ConvModel(jammerRange: 40_000));
        sim2.Aircraft.Add(obs2); sim2.Aircraft.Add(tgt2);
        sim2.AddEwSuite(new ElectronicWarfareSuite { Aircraft = tgt2 });

        sim2.Sensors.UpdateContacts();              // observer detects the (not-yet-jamming) target
        sim2.GetEwSuite(tgt2.Id)!.Update(sim2);    // target's RWR alerts → jammer transmits
        sim2.Sensors.UpdateContacts();             // now jammed → range halved → target lost
        Assert.DoesNotContain(obs2.OwnContacts, c => c.TargetId == tgt2.Id);
    }

    // --- Track persistence / coasting (X11) --------------------------------------

    [Fact]
    public void Masked_Target_Coasts_Then_Drops()
    {
        var sim = NewSim();
        // Both fly north at the same speed, so their east-west separation (and hence the
        // range) is stable: the target sits 10 km east, inside the 20 km radar range.
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel(radarRange: 20_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        // Detect the target for a few ticks so its track has a velocity to coast on.
        for (var i = 0; i < 5; i++) sim.Tick(0.1);
        Assert.Contains(observer.OwnContacts, c => c.TargetId == target.Id);

        // Mask the target: teleport it to 30 km east, outside the 20 km radar range.
        target.Pos = new Vec3(30_000, target.Pos.Y, 8_000);

        // Within the coast window the masked target still appears (coasted on its last
        // velocity) instead of flickering out of the picture.
        for (var i = 0; i < 5; i++) sim.Tick(0.1);
        Assert.True(observer.OwnContacts.Any(c => c.TargetId == target.Id),
            "A temporarily-masked target should coast in the contact list");

        // Past the coast window the stale track is dropped.
        for (var i = 0; i < 40; i++) sim.Tick(0.1);
        Assert.False(observer.OwnContacts.Any(c => c.TargetId == target.Id),
            "A target masked past the coast window should be dropped");
    }

    [Fact]
    public void Destroyed_Target_Drops_Immediately_No_Ghost()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), ConvModel(radarRange: 20_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), ConvModel());
        sim.Aircraft.Add(observer); sim.Aircraft.Add(target);

        // Build a track on the (live) target.
        for (var i = 0; i < 5; i++) sim.Tick(0.1);
        Assert.Contains(observer.OwnContacts, c => c.TargetId == target.Id);

        // Kill the target. Its track must be dropped immediately — coasting a destroyed
        // target would leave a ghost contact the pilot could waste a missile on.
        target.Alive = false;
        sim.Tick(0.1);
        Assert.False(observer.OwnContacts.Any(c => c.TargetId == target.Id),
            "A destroyed target's track should not coast as a ghost");
    }
}

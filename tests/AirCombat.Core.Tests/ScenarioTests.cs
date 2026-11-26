using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the per-airframe weapons model: an <see cref="AircraftModel"/> carries a
/// default loadout, and <see cref="Scenario.Build"/> derives each aircraft's
/// <see cref="Loadout"/> from its airframe unless the squadron overrides it. This is what
/// lets each of the modern airframes fight with its own realistic weapons instead
/// of every aircraft sharing one loadout.
/// </summary>
public class ScenarioTests
{
    /// <summary>A minimal, fully-specified airframe with a distinctive weapons profile.</summary>
    private static AircraftModel ModelWithWeapons(int gunAmmo, int ir, int sarh, int arh) => new()
    {
        Name = "Test", Mass = 10_000, WingArea = 40, Cd0 = 0.02, KInduced = 0.1,
        MaxThrust = 100_000, MilitaryThrust = 60_000, MaxG = 8, MaxSpeed = 500,
        StallSpeed = 120, FuelCapacity = 3_000, FuelBurn = 1.0, FuelReserve = 400,
        MaxAltitude = 15_000, RadarRange = 40_000, VisualRange = 5_000,
        GunAmmo = gunAmmo,
        Missiles = new List<MissileLoadSpec>
        {
            new() { Name = "IR", Count = ir },
            new() { Name = "SARH", Count = sarh },
            new() { Name = "ARH", Count = arh },
        },
    };

    [Fact]
    public void CreateLoadout_Builds_A_Loadout_From_The_Models_Weapons()
    {
        var model = ModelWithWeapons(gunAmmo: 500, ir: 3, sarh: 1, arh: 2);

        var loadout = model.CreateLoadout(MissileCatalog.Default);

        Assert.Equal(500, loadout.GunAmmo);
        Assert.Equal(3, loadout.Count(MissileTypes.Ir));
        Assert.Equal(1, loadout.Count(MissileTypes.Sarh));
        Assert.Equal(2, loadout.Count(MissileTypes.Arh));
        Assert.Equal(200, loadout.Flares); // countermeasures default to 200 each
        Assert.Equal(200, loadout.Chaff);
    }

    [Fact]
    public void Build_Derives_The_Loadout_From_The_Airframe_When_None_Is_Specified()
    {
        var model = ModelWithWeapons(gunAmmo: 500, ir: 3, sarh: 1, arh: 2);
        var scenario = new Scenario
        {
            Name = "Test",
            Squadrons = new List<SquadronSpec>
            {
                new()
                {
                    Name = "Viper", Faction = Faction.Blue, Model = model,
                    // No Loadout — the aircraft must carry the airframe's default weapons.
                    Start = new Vec3(5_000, 5_000, 8_000),
                    Count = 1,
                },
            },
        };

        var a = scenario.Build().Aircraft[0];

        Assert.Equal(500, a.Loadout.GunAmmo);
        Assert.Equal(3, a.Loadout.Count(MissileTypes.Ir));
        Assert.Equal(1, a.Loadout.Count(MissileTypes.Sarh));
        Assert.Equal(2, a.Loadout.Count(MissileTypes.Arh));
    }

    [Fact]
    public void Build_Uses_The_Explicit_Loadout_When_Provided()
    {
        // The airframe's default is 500/3/1/2, but the squadron overrides it with a
        // special loadout — the override must win, not the airframe default.
        var model = ModelWithWeapons(gunAmmo: 500, ir: 3, sarh: 1, arh: 2);
        var scenario = new Scenario
        {
            Name = "Test",
            Squadrons = new List<SquadronSpec>
            {
                new()
                {
                    Name = "Viper", Faction = Faction.Blue, Model = model,
                    Loadout = new Loadout(gunAmmo: 100).WithMissile(MissileTypes.Ir, 1),
                    Start = new Vec3(5_000, 5_000, 8_000),
                    Count = 1,
                },
            },
        };

        var a = scenario.Build().Aircraft[0];

        Assert.Equal(100, a.Loadout.GunAmmo); // the override, not the model's 500
        Assert.Equal(1, a.Loadout.Count(MissileTypes.Ir));
        Assert.Equal(0, a.Loadout.Count(MissileTypes.Sarh));
        Assert.Equal(0, a.Loadout.Count(MissileTypes.Arh));
    }

    [Fact]
    public void ModernBattle_Aircraft_Carry_Their_Own_Airframes_Loadouts()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();
        var sim = Scenarios.ModernBattle(roster).WithMissileCatalog(catalog).Build();

        // Two airframes with distinct default weapons: their aircraft must carry their own
        // airframe's load (derived from the model), not one shared loadout. The F-35
        // carries AIM-9X + AIM-120D; the Su-35S carries R-73 + R-77.
        var f35 = sim.Aircraft.First(a => a.Model.Name == "F-35C Lightning II").Loadout;
        var su35 = sim.Aircraft.First(a => a.Model.Name == "Su-35S Flanker-E").Loadout;

        Assert.Equal(6, f35.Count(catalog.Find("AIM-9X")!));
        Assert.Equal(4, f35.Count(catalog.Find("AIM-120D")!));
        Assert.Equal(0, f35.Count(catalog.Find("R-73")!));
        Assert.Equal(0, f35.Count(catalog.Find("R-77")!));

        Assert.Equal(6, su35.Count(catalog.Find("R-73")!));
        Assert.Equal(4, su35.Count(catalog.Find("R-77")!));
        Assert.Equal(0, su35.Count(catalog.Find("AIM-9X")!));
        Assert.Equal(0, su35.Count(catalog.Find("AIM-120D")!));
    }

    // --- WithArea placement scaling --------------------------------------------

    /// <summary>A 400×400 km (10× the modern era default) flat map with corner bases.</summary>
    private static BattleArea BigMap() => new()
    {
        Name = "Big",
        Era = Era.Modern,
        Width = 400_000,
        Depth = 400_000,
        BlueBase = new Vec3(40_000, 40_000, 0),
        RedBase = new Vec3(360_000, 360_000, 0),
    };

    [Fact]
    public void WithArea_Scales_Placements_To_A_Larger_Map()
    {
        var model = ModelWithWeapons(500, 3, 1, 2);
        var scenario = new Scenario
        {
            Name = "Test",
            Era = Era.Modern,
            Squadrons = new List<SquadronSpec>
            {
                new()
                {
                    Name = "Viper", Faction = Faction.Blue, Model = model,
                    Start = new Vec3(5_000, 5_000, 8_000),
                    Count = 1,
                },
            },
        };

        var a = scenario.WithArea(BigMap()).Build().Aircraft[0];

        // The 40×40-designed placement scales 10× to the 400×400 map (X and Y), but the
        // altitude (Z) is left unchanged.
        Assert.Equal(50_000, a.Pos.X, 3);
        Assert.Equal(50_000, a.Pos.Y, 3);
        Assert.Equal(8_000, a.Pos.Z, 3);
    }

    [Fact]
    public void WithArea_Is_A_No_Op_When_The_Map_Matches_The_Era_Default()
    {
        var model = ModelWithWeapons(500, 3, 1, 2);
        var scenario = new Scenario
        {
            Name = "Test",
            Era = Era.Modern,
            Squadrons = new List<SquadronSpec>
            {
                new()
                {
                    Name = "Viper", Faction = Faction.Blue, Model = model,
                    Start = new Vec3(5_000, 5_000, 8_000),
                    Count = 1,
                },
            },
        };

        // A 40×40 map matches the modern era default, so the placements are unchanged.
        var a = scenario.WithArea(new BattleArea
        {
            Name = "Small", Era = Era.Modern, Width = 40_000, Depth = 40_000,
            BlueBase = new Vec3(4_000, 4_000, 0), RedBase = new Vec3(36_000, 36_000, 0),
        }).Build().Aircraft[0];

        Assert.Equal(5_000, a.Pos.X, 3);
        Assert.Equal(5_000, a.Pos.Y, 3);
        Assert.Equal(8_000, a.Pos.Z, 3);
    }

    [Fact]
    public void WithArea_Does_Not_Double_Scale_An_Already_Scaled_Scenario()
    {
        // ModernBattle(scale: 10) already places its squadrons for a 400×400 box and sets
        // its area to match, so applying a 400×400 map must not scale them a second time.
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var sim = Scenarios.ModernBattle(roster, scale: 10).WithArea(BigMap()).Build();

        // Blue stays in the SW half and Red in the NE half — not double-scaled out of
        // bounds, and not left clustered in one corner (the original bug).
        const double center = 200_000;
        Assert.All(sim.Aircraft.Where(a => a.Faction == Faction.Blue),
            a => { Assert.True(a.Pos.X < center); Assert.True(a.Pos.Y < center); });
        Assert.All(sim.Aircraft.Where(a => a.Faction == Faction.Red),
            a => { Assert.True(a.Pos.X > center); Assert.True(a.Pos.Y > center); });
    }
}

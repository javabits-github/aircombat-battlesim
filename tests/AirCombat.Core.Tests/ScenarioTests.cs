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
        StallSpeed = 120, FuelCapacity = 3_000, Tsfc = 0.5886, FuelReserve = 400,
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
                    // No Loadout - the aircraft must carry the airframe's default weapons.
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
        // special loadout - the override must win, not the airframe default.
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
    public void Build_Derives_A_Skill_Scaled_Reaction_Time()
    {
        var model = ModelWithWeapons(500, 3, 1, 2);
        var scenario = new Scenario
        {
            Name = "Test",
            Squadrons = new List<SquadronSpec>
            {
                new()
                {
                    Name = "Top", Faction = Faction.Blue, Model = model,
                    Start = new Vec3(5_000, 5_000, 8_000),
                    Count = 1,
                    Skill = 1.0, // top skill -> reacts in ~1 s
                },
                new()
                {
                    Name = "Poor", Faction = Faction.Red, Model = model,
                    Start = new Vec3(30_000, 30_000, 8_000),
                    Count = 1,
                    Skill = 0.0, // poor skill -> reacts in ~3 s
                },
            },
        };

        var sim = scenario.Build();
        var top = sim.Aircraft.First(a => a.Faction == Faction.Blue);
        var poor = sim.Aircraft.First(a => a.Faction == Faction.Red);

        // ReactionTime = clamp(3.0 - skill * 2.0, 1.0, 3.0): a top-skill pilot (1.0)
        // reacts in 1.0 s, a poor one (0.0) in 3.0 s - the top pilot reacts 3x faster.
        Assert.Equal(1.0, sim.GetPilot(top.Id)!.ReactionTime, 3);
        Assert.Equal(3.0, sim.GetPilot(poor.Id)!.ReactionTime, 3);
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

    [Fact]
    public void WWII_Fields_Eight_Props_With_Guns_Only()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var sim = Scenarios.WWII(roster).Build();

        // Eight types, two aircraft each = 16 total, split 8/8 across the factions.
        Assert.Equal(16, sim.Aircraft.Count);
        Assert.Equal(8, sim.Aircraft.Count(a => a.Faction == Faction.Blue));
        Assert.Equal(8, sim.Aircraft.Count(a => a.Faction == Faction.Red));

        // Every one of the eight WWII types is in the fight, and each is a guns-only prop:
        // no radar, no data link, no countermeasures, no missiles.
        var fielded = sim.Aircraft.Select(a => a.Model.Name).Distinct().OrderBy(n => n).ToList();
        Assert.Equal(8, fielded.Count);
        foreach (var a in sim.Aircraft)
        {
            Assert.True(a.Model.RadarRange == 0, $"{a.Model.Name}: WWII props have no radar");
            Assert.False(a.Model.HasDataLink, $"{a.Model.Name}: WWII props have no data link");
            Assert.True(a.Loadout.Missiles.Count == 0, $"{a.Model.Name}: WWII props carry no missiles");
            Assert.True(a.Loadout.GunAmmo > 0, $"{a.Model.Name}: WWII props must carry guns");
            Assert.True(a.Loadout.Flares == 0, $"{a.Model.Name}: WWII props carry no flares");
            Assert.True(a.Loadout.Chaff == 0, $"{a.Model.Name}: WWII props carry no chaff");
        }

        // Pure air battle: no ground defenses or ships.
        Assert.Empty(sim.GroundUnits);
        Assert.Empty(sim.Ships);

        // The WWII era area (20x20 km) and its North Atlantic geo frame.
        Assert.Equal(Era.WorldWarTwo, sim.Area.Era);
        Assert.Equal(20_000, sim.Area.Width, 3);
        Assert.Equal(20_000, sim.Area.Depth, 3);
    }

    [Fact]
    public void ColdWar_Fields_Eight_Jets_With_Early_Missiles()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();
        var sim = Scenarios.ColdWar(roster).WithMissileCatalog(catalog).Build();

        // Eight types, two aircraft each = 16 total, split 8/8 across the factions.
        Assert.Equal(16, sim.Aircraft.Count);
        Assert.Equal(8, sim.Aircraft.Count(a => a.Faction == Faction.Blue));
        Assert.Equal(8, sim.Aircraft.Count(a => a.Faction == Faction.Red));

        var fielded = sim.Aircraft.Select(a => a.Model.Name).Distinct().OrderBy(n => n).ToList();
        Assert.Equal(8, fielded.Count);

        // Each jet has radar but no data link, and carries the era's early missiles
        // (resolved against the data catalog, not the built-ins).
        foreach (var a in sim.Aircraft)
        {
            Assert.True(a.Model.RadarRange > 0, $"{a.Model.Name}: cold-war jets have radar");
            Assert.False(a.Model.HasDataLink, $"{a.Model.Name}: cold-war jets have no data link");
            Assert.True(a.Loadout.Missiles.Count > 0, $"{a.Model.Name}: cold-war jets carry missiles");
        }

        // The F-4C is the gunless exception (missiles only); the rest carry guns too.
        var f4c = sim.Aircraft.First(a => a.Model.Name == "F-4C Phantom II");
        Assert.Equal(0, f4c.Loadout.GunAmmo);
        Assert.True(f4c.Loadout.Count(catalog.Find("AIM-7B")!) > 0);

        // The standard ground/ship deployment comes along too.
        Assert.Equal(6, sim.GroundUnits.Count);
        Assert.Equal(2, sim.Ships.Count);

        // The cold-war era area (60x60 km) and its North Sea geo frame.
        Assert.Equal(Era.ColdWar, sim.Area.Era);
        Assert.Equal(60_000, sim.Area.Width, 3);
        Assert.Equal(60_000, sim.Area.Depth, 3);
    }

    // --- WithArea placement scaling --------------------------------------------

    /// <summary>A 400x400 km (10x the modern era default) flat map with corner bases.</summary>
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

        // An 800x800 map is 2x the modern era default (400x400), so the placement scales 2x.
        var a = scenario.WithArea(new BattleArea
        {
            Name = "Bigger", Era = Era.Modern, Width = 800_000, Depth = 800_000,
            BlueBase = new Vec3(80_000, 80_000, 0), RedBase = new Vec3(720_000, 720_000, 0),
        }).Build().Aircraft[0];

        // The placement scales 2x to the 800x800 map (X and Y), but the altitude (Z) is
        // left unchanged.
        Assert.Equal(10_000, a.Pos.X, 3);
        Assert.Equal(10_000, a.Pos.Y, 3);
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

        // A 400x400 map matches the modern era default, so the placements are unchanged.
        var a = scenario.WithArea(new BattleArea
        {
            Name = "Default", Era = Era.Modern, Width = 400_000, Depth = 400_000,
            BlueBase = new Vec3(40_000, 40_000, 0), RedBase = new Vec3(360_000, 360_000, 0),
        }).Build().Aircraft[0];

        Assert.Equal(5_000, a.Pos.X, 3);
        Assert.Equal(5_000, a.Pos.Y, 3);
        Assert.Equal(8_000, a.Pos.Z, 3);
    }

    [Fact]
    public void WithArea_Does_Not_Double_Scale_An_Already_Scaled_Scenario()
    {
        // ModernBattle(scale: 10) places its squadrons for a 4000x4000 box (10x the 400 km
        // era default) and sets its area to match, so applying a 400x400 map scales them
        // down proportionally once - not double-scaled out of bounds, and not left
        // clustered in one corner (the original bug).
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var sim = Scenarios.ModernBattle(roster, scale: 10).WithArea(BigMap()).Build();

        // Blue stays in the SW half and Red in the NE half - not double-scaled out of
        // bounds, and not left clustered in one corner (the original bug).
        const double center = 200_000;
        Assert.All(sim.Aircraft.Where(a => a.Faction == Faction.Blue),
            a => { Assert.True(a.Pos.X < center); Assert.True(a.Pos.Y < center); });
        Assert.All(sim.Aircraft.Where(a => a.Faction == Faction.Red),
            a => { Assert.True(a.Pos.X > center); Assert.True(a.Pos.Y > center); });
    }
}

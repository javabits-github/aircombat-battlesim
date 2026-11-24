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
/// lets each of the twelve modern airframes fight with its own realistic weapons instead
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
        // carries AIM-9X + AIM-120D; the Typhoon carries ASRAAM + Meteor.
        var f35 = sim.Aircraft.First(a => a.Model.Name == "F-35C Lightning II").Loadout;
        var typhoon = sim.Aircraft.First(a => a.Model.Name == "Eurofighter Typhoon").Loadout;

        Assert.Equal(6, f35.Count(catalog.Find("AIM-9X")!));
        Assert.Equal(4, f35.Count(catalog.Find("AIM-120D")!));
        Assert.Equal(0, f35.Count(catalog.Find("ASRAAM")!));
        Assert.Equal(0, f35.Count(catalog.Find("Meteor")!));

        Assert.Equal(4, typhoon.Count(catalog.Find("ASRAAM")!));
        Assert.Equal(4, typhoon.Count(catalog.Find("Meteor")!));
        Assert.Equal(0, typhoon.Count(catalog.Find("AIM-9X")!));
        Assert.Equal(0, typhoon.Count(catalog.Find("AIM-120D")!));
    }
}

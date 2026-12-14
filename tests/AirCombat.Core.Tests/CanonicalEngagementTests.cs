using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Ground;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Validation;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.5(a): the canonical engagement definitions. Pins the deployment geometry (the
/// F-16vMiG-29 must stay bit-identical to the T3.4(d2) canary's inline builder), the
/// fielding (the three pure-air legs 8v8 with the right airframes and loads, no
/// ground/ship; the C4 combined-arms legs one-sided - the SEAD leg a strike package
/// against a ground deployment, the I2 naval leg against a surface group), and the
/// build contract (roster resolution, determinism at t=0).
/// </summary>
public class CanonicalEngagementTests
{
    private static readonly IReadOnlyDictionary<string, AircraftModel> Roster =
        AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

    private static readonly Weapons.MissileCatalog Catalog = TestData.MissileCatalog();

    // --- geometry ---------------------------------------------------------------

    [Fact]
    public void F16vMig29_Keeps_The_D2_Canary_Geometry()
    {
        // The T3.4(d2) canary's inline builder, reproduced: 8v8 on the modern 400x400 box
        // (the 40x40 placement geometry scaled x10), both elements engaging the center at
        // 9 km, slot altitudes 8/10 km. Generalizing the builder must not move a single
        // aircraft - the merged 100-seed baseline depends on it.
        var scenario = CanonicalEngagements.F16vMig29.CreateScenario(Roster, Catalog, seed: 42);

        Assert.Equal("F16vMig29", scenario.Name);
        Assert.Equal(Era.Modern, scenario.Era);
        Assert.Empty(scenario.GroundUnits);
        Assert.Empty(scenario.Ships);

        var expected = new[]
        {
            ("Blue 1", Faction.Blue, new Vec3(50_000, 50_000, 8_000)),
            ("Red 1", Faction.Red, new Vec3(350_000, 350_000, 8_000)),
            ("Blue 2", Faction.Blue, new Vec3(65_000, 65_000, 10_000)),
            ("Red 2", Faction.Red, new Vec3(335_000, 335_000, 10_000)),
        };
        var center = new Vec3(200_000, 200_000, 9_000);

        Assert.Equal(expected.Length, scenario.Squadrons.Count);
        for (var i = 0; i < expected.Length; i++)
        {
            var (name, faction, start) = expected[i];
            var s = scenario.Squadrons[i];
            Assert.Equal(name, s.Name);
            Assert.Equal(faction, s.Faction);
            Assert.Equal(start, s.Start);
            Assert.Equal(0.55, s.Skill, 9);
            Assert.Equal(4, s.Count);
            Assert.Equal(OrderKind.Engage, s.Order.Kind);
            Assert.Equal(center, s.Order.Point);
        }
    }

    [Fact]
    public void SpitfirevBf109_Uses_The_WWII_Box_And_Prop_Altitudes()
    {
        // The WWII era box is 20x20 km -> the 40x40 geometry scales x0.5; props start at
        // 3/5 km (the era scenario's convention) and converge at 4 km.
        var scenario = CanonicalEngagements.SpitfirevBf109.CreateScenario(Roster, Catalog, seed: 42);

        Assert.Equal(Era.WorldWarTwo, scenario.Era);
        var expected = new[]
        {
            ("Blue 1", Faction.Blue, new Vec3(2_500, 2_500, 3_000)),
            ("Red 1", Faction.Red, new Vec3(17_500, 17_500, 3_000)),
            ("Blue 2", Faction.Blue, new Vec3(3_250, 3_250, 5_000)),
            ("Red 2", Faction.Red, new Vec3(16_750, 16_750, 5_000)),
        };
        var center = new Vec3(10_000, 10_000, 4_000);

        for (var i = 0; i < expected.Length; i++)
        {
            var (name, faction, start) = expected[i];
            var s = scenario.Squadrons[i];
            Assert.Equal(name, s.Name);
            Assert.Equal(faction, s.Faction);
            Assert.Equal(start, s.Start);
            Assert.Equal(center, s.Order.Point);
        }
    }

    [Fact]
    public void F22vSu35_Share_The_Modern_Geometry()
    {
        var scenario = CanonicalEngagements.F22vSu35.CreateScenario(Roster, Catalog, seed: 42);
        var f16 = CanonicalEngagements.F16vMig29.CreateScenario(Roster, Catalog, seed: 42);

        Assert.Equal(Era.Modern, scenario.Era);
        for (var i = 0; i < f16.Squadrons.Count; i++)
        {
            Assert.Equal(f16.Squadrons[i].Start, scenario.Squadrons[i].Start);
            Assert.Equal(f16.Squadrons[i].Order.Point, scenario.Squadrons[i].Order.Point);
        }
    }

    [Fact]
    public void F15ExvSamNetwork_Is_One_Sided_Ground_Defense()
    {
        // C4's combined-arms leg: the F-15EX strike package (Blue) against the standard
        // Red ground footprint scaled x10 - the defending side fields ground units only,
        // no aircraft. The package's engage point is the ground deployment's centroid (the
        // defended area it must fly into), not the box center.
        var engagement = CanonicalEngagements.F15ExvSamNetwork;
        var scenario = engagement.CreateScenario(Roster, Catalog, seed: 42);
        var sim = scenario.Build();

        // One-sided fielding: 8 Blue F-15EX, no Red aircraft.
        Assert.Equal(8, sim.Aircraft.Count);
        Assert.Equal(8, sim.Aircraft.Count(a => a.Faction == Faction.Blue));
        Assert.Equal(0, sim.Aircraft.Count(a => a.Faction == Faction.Red));
        Assert.All(sim.Aircraft, a => Assert.Equal("F-15EX Eagle II", a.Model.Name));
        Assert.Empty(sim.Ships);

        // The defended area: the standard Red ground footprint (an EW radar + a fixed SAM
        // battery + a mobile SAM truck), all Red.
        Assert.Equal(3, sim.GroundUnits.Count);
        Assert.All(sim.GroundUnits, g => Assert.Equal(Faction.Red, g.Faction));
        Assert.Single(sim.GroundUnits.OfType<GroundRadar>());
        Assert.Equal(2, sim.GroundUnits.OfType<SamSite>().Count());

        // The engage point is the deployment's centroid (the defended area), not the box
        // center: ((360+310+280)/3, (330+310+360)/3, CenterAltitude) km.
        var centroid = new Vec3(950_000 / 3.0, 1_000_000 / 3.0, 9_000);
        Assert.All(scenario.Squadrons, s =>
        {
            Assert.Equal(OrderKind.Engage, s.Order.Kind);
            Assert.Equal(centroid, s.Order.Point);
        });

        // Each jet carries the C5 SEAD loadout: 4xARM (the named HARM family - AGM-88Cx2
        // + AGM-88Ex2; the generic arm.json stand-in is gone) and 4 bombs (CBU-87x2 +
        // Mk-82x2 - the DEAD area weapons).
        Assert.All(sim.Aircraft, a =>
        {
            Assert.Equal(4, a.Loadout.Missiles.Where(ml => ml.Type.IsAntiRadiation).Sum(ml => ml.Count));
            Assert.Equal(4, a.Loadout.Missiles.Where(ml => ml.Type.IsBomb).Sum(ml => ml.Count));
        });

        // The cap is raised above the modern default: the ~390 km transit + the fuel-bingo
        // RTB home leg needs the extra time (the 25k default left the package loitering).
        Assert.Equal(45_000, engagement.MaxTicks);
    }

    [Fact]
    public void Fa18FvSurfaceGroup_Is_A_One_Sided_Naval_Strike()
    {
        // I2's naval-strike leg (the C4 combined-arms half on water): the F/A-18F strike
        // package (Blue) against three armed Red ships on the english-channel maritime
        // map - the defending side fields ships only, no aircraft, no ground units. The
        // package's engage point is the surface group's centroid (the defended sea area).
        var engagement = CanonicalEngagements.Fa18FvSurfaceGroup;
        var scenario = engagement.CreateScenario(Roster, Catalog, seed: 42, TestData.MapLoader());
        var sim = scenario.Build();

        // One-sided fielding: 8 Blue F/A-18F (the canonical 2x4 deployment), no Red aircraft.
        Assert.Equal(8, sim.Aircraft.Count);
        Assert.Equal(8, sim.Aircraft.Count(a => a.Faction == Faction.Blue));
        Assert.Equal(0, sim.Aircraft.Count(a => a.Faction == Faction.Red));
        Assert.All(sim.Aircraft, a => Assert.Equal("F/A-18F Super Hornet", a.Model.Name));
        Assert.Empty(sim.GroundUnits);

        // The surface group: three armed Red ships - each carries the generic "SAM" area
        // defence with its full magazine and runs its fire-control radar (the scenario's
        // armed-ship wiring). The magazines are 8/4/8 (frigate/corvette/destroyer).
        Assert.Equal(3, sim.Ships.Count);
        Assert.All(sim.Ships, s =>
        {
            Assert.Equal(Faction.Red, s.Faction);
            Assert.True(s.Alive);
            Assert.NotNull(s.Sam); // armed - the generic SAM type
            Assert.Equal(RadarState.Search, s.RadarState); // radar on - the picture exists
            Assert.Equal(s.MaxMissiles, s.Missiles); // the magazine starts full
        });
        Assert.Equal(new[] { 8, 4, 8 }, sim.Ships.Select(s => s.MaxMissiles).ToArray());
        Assert.Equal(new[] { "Red Frigate", "Red Corvette", "Red Destroyer" },
            sim.Ships.Select(s => s.Name).ToArray());

        // The explicit AShM strike load (I2): 2x AGM-84D per jet - the airframe's default
        // AAM load is replaced (the package is a strike platform). The gun stays loaded,
        // so HasAirToAirWeapons holds and the C1 dry-wing RTB does not fire.
        Assert.All(sim.Aircraft, a =>
        {
            Assert.Equal(new[] { "AGM-84D" }, MissileNames(a));
            Assert.Equal(2, a.Loadout.Missiles.Single(ml => ml.Type.IsAntiShip).Count);
            Assert.True(a.Loadout.GunAmmo > 0);
            Assert.True(a.Loadout.HasAirToAirWeapons);
        });

        // The engage point is the surface group's centroid (the defended sea area), not
        // the box center: ((212.5+217.5+222.5)/3, (212.5+202.5+222.5)/3, CenterAltitude) km.
        var centroid = new Vec3(652_500 / 3.0, 637_500 / 3.0, 9_000);
        Assert.All(scenario.Squadrons, s =>
        {
            Assert.Equal(OrderKind.Engage, s.Order.Kind);
            Assert.Equal(centroid, s.Order.Point);
        });

        // The cap matches the SEAD leg (45k): the ~233 km transit + the AShM fly-out +
        // the fuel-bingo RTB home leg need the time.
        Assert.Equal(45_000, engagement.MaxTicks);
        Assert.Equal("english-channel", engagement.Map);
    }

    [Fact]
    public void A_Mapped_Engagement_Without_A_Loader_Fails_Descriptively()
    {
        // Core is location-agnostic: the naval leg names its map, so building it with no
        // mapLoader must fail with an error that names the map and the fix.
        var ex = Assert.Throws<InvalidOperationException>(
            () => CanonicalEngagements.Fa18FvSurfaceGroup.CreateScenario(Roster, Catalog, seed: 1));
        Assert.Contains("english-channel", ex.Message);
        Assert.Contains("map", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    // --- fielding ---------------------------------------------------------------

    [Theory]
    [InlineData("F16vMig29")]
    [InlineData("SpitfirevBf109")]
    [InlineData("F22vSu35")]
    public void Each_Engagement_Fields_8v8_With_The_Right_Airframes(string name)
    {
        var engagement = CanonicalEngagements.All.Single(e => e.Name == name);
        var sim = engagement.CreateScenario(Roster, Catalog, seed: 7).Build();

        Assert.Equal(16, sim.Aircraft.Count);
        Assert.Equal(8, sim.Aircraft.Count(a => a.Faction == Faction.Blue));
        Assert.Equal(8, sim.Aircraft.Count(a => a.Faction == Faction.Red));
        Assert.Equal(4, sim.Squadrons.Count);
        Assert.Empty(sim.GroundUnits); // pure air combat
        Assert.Empty(sim.Ships);

        var blue = sim.Aircraft.Where(a => a.Faction == Faction.Blue).ToList();
        var red = sim.Aircraft.Where(a => a.Faction == Faction.Red).ToList();
        Assert.All(blue, a => Assert.Equal(engagement.BlueModel, a.Model.Name));
        Assert.All(red, a => Assert.Equal(engagement.RedModel, a.Model.Name));
        Assert.All(blue, a => Assert.Equal(0.55, a.Skill, 9));
    }

    [Fact]
    public void Each_Aircraft_Carries_Its_Airframes_Default_Weapons()
    {
        // The named missiles resolve against the catalog (the real data-driven load):
        // F-16: 4xAIM-9X + 4xAIM-120D; MiG-29: 6xR-73 + 4xR-27; F-22: 6xAIM-9X + 4xAIM-120D;
        // Su-35S: 6xR-73 + 4xR-77; F-15EX (C4 SEAD): 4xAIM-9X + 8xAIM-120D + 2xARM. The
        // WWII props carry guns only (no radar, no missiles).
        var f16 = FirstAircraft(CanonicalEngagements.F16vMig29, Faction.Blue);
        var mig = FirstAircraft(CanonicalEngagements.F16vMig29, Faction.Red);
        Assert.Equal(new[] { "AIM-9X", "AIM-120D" }, MissileNames(f16));
        Assert.Equal(480, f16.Loadout.GunAmmo); // M61 20 mm
        Assert.Equal(new[] { "R-73", "R-27" }, MissileNames(mig));

        var spit = FirstAircraft(CanonicalEngagements.SpitfirevBf109, Faction.Blue);
        var bf = FirstAircraft(CanonicalEngagements.SpitfirevBf109, Faction.Red);
        Assert.Empty(MissileNames(spit));
        Assert.Equal(1640, spit.Loadout.GunAmmo); // C wing: 2x120 Hispano + 4x350 .303 (T4.2d)
        Assert.Empty(MissileNames(bf));
        Assert.Equal(750, bf.Loadout.GunAmmo); // 2x300 MG 131 + 1x150 MG 151/20 (T4.2d)

        var raptor = FirstAircraft(CanonicalEngagements.F22vSu35, Faction.Blue);
        var flanker = FirstAircraft(CanonicalEngagements.F22vSu35, Faction.Red);
        Assert.Equal(new[] { "AIM-9X", "AIM-120D" }, MissileNames(raptor));
        Assert.Equal(new[] { "R-73", "R-77" }, MissileNames(flanker));

        var eagle = FirstAircraft(CanonicalEngagements.F15ExvSamNetwork, Faction.Blue);
        Assert.Equal(new[] { "AIM-9X", "AIM-120D", "AGM-88C", "AGM-88E", "CBU-87", "Mk-82" }, MissileNames(eagle));
    }

    [Fact]
    public void A_Missing_Roster_Entry_Fails_With_A_Descriptive_Error()
    {
        // A roster with only the Blue airframe: the Red (MiG-29) must fail to resolve.
        var roster = new Dictionary<string, AircraftModel>
        {
            ["F-16 Fighting Falcon"] = Roster["F-16 Fighting Falcon"],
        };
        var ex = Assert.Throws<ArgumentException>(
            () => CanonicalEngagements.F16vMig29.CreateScenario(roster, Catalog, seed: 1));
        Assert.Contains("MiG-29 Fulcrum", ex.Message);
    }

    // --- build contract ---------------------------------------------------------

    [Fact]
    public void The_Same_Seed_Builds_The_Same_Battle()
    {
        var a = CanonicalEngagements.F16vMig29.CreateScenario(Roster, Catalog, seed: 99).Build();
        var b = CanonicalEngagements.F16vMig29.CreateScenario(Roster, Catalog, seed: 99).Build();

        for (var i = 0; i < 10 && !a.BattleOver; i++)
        {
            a.Tick(0.1);
            b.Tick(0.1);
        }

        Assert.Equal(b.Aircraft.Count, a.Aircraft.Count);
        for (var i = 0; i < a.Aircraft.Count; i++)
        {
            Assert.Equal(a.Aircraft[i].Pos, b.Aircraft[i].Pos);
            Assert.Equal(a.Aircraft[i].Speed, b.Aircraft[i].Speed, 9);
        }
    }

    private static Aircraft FirstAircraft(CanonicalEngagement engagement, Faction faction)
    {
        var sim = engagement.CreateScenario(Roster, Catalog, seed: 1).Build();
        return sim.Aircraft.First(a => a.Faction == faction);
    }

    private static string[] MissileNames(Aircraft a) =>
        a.Loadout.Missiles.Select(ml => ml.Type.Name).ToArray();
}

using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// K2 - the scenario JSON format: the declarative <see cref="Scenario"/> as data (the
/// scenario editor's export/import format). The acceptance claim is the round-trip: an
/// exported scenario JSON, re-parsed and re-resolved, rebuilds the <i>same</i> battle -
/// the same fingerprint, not merely the same shape. The canonical scenarios (Skirmish,
/// ModernBattle) and a hand-built full-surface scenario (loadout override + waypoint +
/// ground + ship + civilian + IFF) each make that trip below, and the parse/resolve
/// validation pins the descriptive errors a hand-written file gets when a name or a
/// number is wrong.
///
/// <para>The golden is untouched by construction: these tests add a loader, they change
/// no simulation behavior and no data file, and the canonical scenarios still build
/// through <see cref="Scenarios"/> exactly as before.</para>
/// </summary>
public class ScenarioLoaderTests
{
    private const double Tick = 0.1;

    private static IReadOnlyDictionary<string, AircraftModel>? _roster;

    /// <summary>The full data-driven roster (loaded once, cached) - the resolve target.</summary>
    private static IReadOnlyDictionary<string, AircraftModel> Roster() =>
        _roster ??= AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

    private static MissileCatalog Missiles() => TestData.MissileCatalog();

    // --- Parse: the documented format + defaults --------------------------------------

    [Fact]
    public void LoadJson_Parses_The_Format_And_Applies_Defaults()
    {
        const string json = """
        {
          "name": "Coastal Patrol",
          "era": "ColdWar",
          "map": "Hills",
          "seed": 424242,
          "iff": true,
          "launchRangePct": 0.9,
          "sensorRangePct": 0.9,
          "squadrons": [
            {
              "name": "Blue Flight", "faction": "Blue", "model": "F-16 Fighting Falcon",
              "count": 2, "skill": 0.7, "start": [8000, 8000, 6000],
              "combatAltitude": 7000, "roe": "WeaponsFree",
              "order": { "kind": "Engage" },
              "loadout": {
                "gunAmmo": 500, "flares": 60, "chaff": 60,
                "missiles": [ { "type": "AIM-120D", "count": 4 }, { "type": "AIM-9X", "count": 2 } ]
              }
            },
            { "name": "Red Flight", "faction": "Red", "model": "MiG-29 Fulcrum", "start": [32000, 32000] }
          ],
          "groundUnits": [
            { "name": "Blue SAM", "faction": "Blue", "kind": "Radar", "position": [6000, 7000], "radarRange": 80000 }
          ],
          "ships": [
            { "name": "USS Test", "faction": "Blue", "position": [20000, 5000], "missiles": 8 }
          ],
          "civilians": [
            { "name": "TWA", "faction": "Blue", "model": "KC-135R Stratotanker", "start": [1000, 20000, 9000], "speed": 230 }
          ]
        }
        """;

        var file = ScenarioLoader.LoadJson(json);

        Assert.Equal("Coastal Patrol", file.Name);
        Assert.Equal(Era.ColdWar, file.Era);
        Assert.Equal("Hills", file.Map);
        Assert.Equal(424242, file.Seed);
        Assert.True(file.Iff);
        Assert.Equal(0.9, file.LaunchRangePct);
        Assert.Equal(0.9, file.SensorRangePct);

        var blue = file.Squadrons[0];
        Assert.Equal("Blue Flight", blue.Name);
        Assert.Equal(Faction.Blue, blue.Faction);
        Assert.Equal("F-16 Fighting Falcon", blue.Model);
        Assert.Equal(2, blue.Count);
        Assert.Equal(0.7, blue.Skill);
        Assert.Equal(7000, blue.CombatAltitude);
        Assert.Equal(Roe.WeaponsFree, blue.Roe);
        Assert.Equal(OrderKind.Engage, blue.Order!.Kind);
        Assert.Null(blue.Order.Point);
        Assert.NotNull(blue.Loadout);
        Assert.Equal(500, blue.Loadout!.GunAmmo);
        Assert.Equal(2, blue.Loadout.Missiles.Count);
        Assert.Equal("AIM-120D", blue.Loadout.Missiles[0].Type);
        Assert.Equal(4, blue.Loadout.Missiles[0].Count);

        // The second squadron omits every optional field: the defaults apply.
        var red = file.Squadrons[1];
        Assert.Equal(4, red.Count);            // default count
        Assert.Equal(0.55, red.Skill);         // default skill
        Assert.Equal(Roe.HostilesOnly, red.Roe);
        Assert.Null(red.Order);                // absent order = Hold at resolve time
        Assert.Null(red.Loadout);              // absent loadout = airframe default
        Assert.Equal(2, red.Start.Length);     // z defaults to 0 at resolve time

        Assert.Equal(GroundUnitKind.Radar, file.GroundUnits[0].Kind);
        Assert.Equal(80_000, file.GroundUnits[0].RadarRange);
        Assert.Equal(8, file.Ships[0].Missiles);
        Assert.Equal(230, file.Civilians[0].Speed);
    }

    // --- Resolve: name binding + the runnable battle ----------------------------------

    [Fact]
    public void Resolve_Binds_Rosters_And_Builds_A_Runnable_Battle()
    {
        var file = ScenarioLoader.LoadJson(RichScenarioJson);
        var hills = TestData.Map("hills");
        var maps = new Dictionary<string, BattleArea> { [hills.Name] = hills };

        var scenario = ScenarioLoader.Resolve(file, Roster(), Missiles(), maps);
        var sim = scenario.Build();

        // The map binds: the battle runs over the named map, not the era default.
        Assert.Same(hills, sim.Area);

        // Squadrons field their counts, with the loadout override applied to one and the
        // airframe default to the other.
        Assert.Equal(2, sim.Squadrons.Count);
        Assert.Equal(2, sim.Squadrons[0].Members.Count);
        Assert.Equal(4, sim.Squadrons[1].Members.Count);

        var aim120 = Missiles().Find("AIM-120D")!;
        var r73 = Missiles().Find("R-73")!;
        var blueJet = sim.Squadrons[0].Members[0];
        Assert.Equal(4, blueJet.Loadout.Count(aim120));   // the override, not the F-16 default
        Assert.Equal(60, blueJet.Loadout.Flares);
        var redJet = sim.Squadrons[1].Members[0];
        Assert.Equal(6, redJet.Loadout.Count(r73));       // the MiG-29's own default load

        // The initial order applied (Build sets it via SetOrder).
        Assert.Equal(OrderKind.Engage, sim.Squadrons[0].Order.Kind);
        Assert.Equal(OrderKind.Hold, sim.Squadrons[1].Order.Kind);

        // Ground, ships and the civilian traffic all spawned.
        Assert.Contains(sim.AllEntities, e => e.Kind == EntityKind.GroundStation && e.Name == "Blue SAM");
        Assert.Contains(sim.AllEntities, e => e.Kind == EntityKind.Ship && e.Name == "USS Test");
        var civilian = Assert.Single(sim.AllEntities.OfType<Aircraft>(), a => a.Classification == Classification.Civilian);
        Assert.Equal("TWA 1", civilian.Callsign);
        Assert.Equal(230, civilian.Speed);

        // Total air strength: 2 + 4 combatants + 1 civilian.
        Assert.Equal(7, sim.AllEntities.Count(e => e.Kind == EntityKind.Aircraft && e.Alive));
    }

    private const string RichScenarioJson = """
        {
          "name": "Coastal Patrol",
          "era": "Modern",
          "map": "Hills",
          "seed": 424242,
          "iff": true,
          "squadrons": [
            {
              "name": "Blue Flight", "faction": "Blue", "model": "F-16 Fighting Falcon",
              "count": 2, "skill": 0.7, "start": [8000, 8000, 6000],
              "order": { "kind": "Engage" },
              "loadout": { "gunAmmo": 500, "flares": 60, "chaff": 60,
                "missiles": [ { "type": "AIM-120D", "count": 4 } ] }
            },
            { "name": "Red Flight", "faction": "Red", "model": "MiG-29 Fulcrum", "count": 4,
              "start": [32000, 32000, 6000] }
          ],
          "groundUnits": [
            { "name": "Blue SAM", "faction": "Blue", "kind": "Radar", "position": [6000, 7000], "radarRange": 80000 }
          ],
          "ships": [
            { "name": "USS Test", "faction": "Blue", "position": [20000, 5000], "missiles": 8 }
          ],
          "civilians": [
            { "name": "TWA", "faction": "Blue", "model": "KC-135R Stratotanker", "start": [1000, 20000, 9000], "speed": 230 }
          ]
        }
        """;

    // --- Validation: descriptive errors, the loaders' exception type ------------------

    [Theory]
    [InlineData("{}", "at least one squadron")]
    [InlineData("""{ "squadrons": [ { "name": "X", "faction": "Blue", "model": "", "start": [0, 0] } ] }""", "model must be non-empty")]
    [InlineData("""{ "squadrons": [ { "name": "", "faction": "Blue", "model": "F-16 Fighting Falcon", "start": [0, 0] } ] }""", "name must be non-empty")]
    [InlineData("""{ "squadrons": [ { "name": "X", "faction": "Blue", "model": "F-16 Fighting Falcon", "start": [1] } ] }""", "start must have at least 2 elements")]
    [InlineData("""{ "squadrons": [ { "name": "X", "faction": "Blue", "model": "F-16 Fighting Falcon", "start": [0, 0], "count": 0 } ] }""", "count must be at least 1")]
    [InlineData("""{ "squadrons": [ { "name": "X", "faction": "Blue", "model": "F-16 Fighting Falcon", "start": [0, 0], "skill": 1.5 } ] }""", "skill must be in [0, 1]")]
    [InlineData("""{ "squadrons": [ { "name": "X", "faction": "Blue", "model": "F-16 Fighting Falcon", "start": [0, 0], "order": { "kind": "Move", "point": [5] } } ] }""", "order point must have at least 2 elements")]
    [InlineData("""{ "squadrons": [ { "name": "X", "faction": "Blue", "model": "F-16 Fighting Falcon", "start": [0, 0], "loadout": { "missiles": [ { "type": "AIM-9X", "count": -1 } ] } } ] }""", "count must be non-negative")]
    [InlineData("""{ "squadrons": [ { "name": "X", "faction": "Blue", "model": "F-16 Fighting Falcon", "start": [0, 0] } ], "groundUnits": [ { "name": "G", "faction": "Blue", "position": [1] } ] }""", "position must have at least 2 elements")]
    [InlineData("""{ "squadrons": [ { "name": "X", "faction": "Blue", "model": "F-16 Fighting Falcon", "start": [0, 0] } ], "ships": [ { "name": "S", "faction": "Blue" } ] }""", "position must have at least 2 elements")]
    [InlineData("""{ "squadrons": [ { "name": "X", "faction": "Blue", "model": "F-16 Fighting Falcon", "start": [0, 0] } ], "civilians": [ { "name": "C", "faction": "Blue", "model": "KC-135R Stratotanker", "start": [0, 0], "count": 0 } ] }""", "count must be at least 1")]
    [InlineData("{oops", "malformed")]
    public void LoadJson_Rejects_Malformed_Files_With_Descriptive_Errors(string json, string fragment)
    {
        var e = Assert.Throws<InvalidDataException>(() => ScenarioLoader.LoadJson(json));
        Assert.Contains(fragment, e.Message);
    }

    [Fact]
    public void Resolve_Rejects_Unknown_Names()
    {
        var aircraft = Roster();
        var missiles = Missiles();

        // Unknown airframe (squadron and civilian share the lookup).
        var noModel = ScenarioLoader.LoadJson("""{ "squadrons": [ { "name": "X", "faction": "Blue", "model": "Su-57 Felon", "start": [0, 0] } ] }""");
        var e1 = Assert.Throws<InvalidDataException>(() => ScenarioLoader.Resolve(noModel, aircraft, missiles));
        Assert.Contains("unknown airframe 'Su-57 Felon'", e1.Message);

        // Unknown missile type in a loadout override.
        var badMissile = ScenarioLoader.LoadJson("""{ "squadrons": [ { "name": "X", "faction": "Blue", "model": "F-16 Fighting Falcon", "start": [0, 0], "loadout": { "missiles": [ { "type": "R-37M", "count": 2 } ] } } ] }""");
        var e2 = Assert.Throws<InvalidDataException>(() => ScenarioLoader.Resolve(badMissile, aircraft, missiles));
        Assert.Contains("unknown missile type 'R-37M'", e2.Message);

        // Unknown map name.
        var badMap = ScenarioLoader.LoadJson("""{ "name": "M", "squadrons": [ { "name": "X", "faction": "Blue", "model": "F-16 Fighting Falcon", "start": [0, 0] } ], "map": "Nowhere" }""");
        var e3 = Assert.Throws<InvalidDataException>(() => ScenarioLoader.Resolve(badMap, aircraft, missiles, new Dictionary<string, BattleArea>()));
        Assert.Contains("unknown map 'Nowhere'", e3.Message);
    }

    // --- The round-trips: export -> parse -> resolve -> the SAME battle ------------------

    [Fact]
    public void Skirmish_RoundTrips_Through_Json_To_The_Same_Battle()
    {
        var original = Scenarios.Skirmish(TestData.Fencer());

        var json = ScenarioLoader.ToJson(original);
        Assert.Contains("\"era\": \"Modern\"", json);
        Assert.Contains("\"squadrons\"", json);

        // Skirmish carries an explicit 40x40 area (not the era default), so the export
        // names it and the resolver's map roster must carry it under that name.
        var file = ScenarioLoader.LoadJson(json);
        Assert.Equal(original.Area!.Name, file.Map);
        var maps = new Dictionary<string, BattleArea> { [original.Area.Name] = original.Area };
        var resolved = ScenarioLoader.Resolve(file, Roster(), Missiles(), maps);

        Assert.Equal(original.Name, resolved.Name);
        Assert.Equal(original.Seed, resolved.Seed);
        Assert.Equal(original.Squadrons.Count, resolved.Squadrons.Count);
        Assert.NotNull(resolved.Area);
        Assert.Equal(original.Area.Width, resolved.Area.Width);

        // The acceptance: both battles run to the same fingerprint (the same battle).
        var catalog = Missiles();
        var a = original.WithMissileCatalog(catalog).Build();
        var b = resolved.Build();
        RunUntilOver(a);
        RunUntilOver(b);
        Assert.Equal(BattleFingerprint.Of(a), BattleFingerprint.Of(b));
        Assert.Equal(a.Result, b.Result);
    }

    [Fact]
    public void ModernBattle_RoundTrips_Through_Json_To_The_Same_Battle()
    {
        var original = Scenarios.ModernBattle(Roster());
        Assert.Null(original.Area); // era default - the export carries no map field

        var json = ScenarioLoader.ToJson(original);
        var file = ScenarioLoader.LoadJson(json);
        Assert.Null(file.Map);

        var resolved = ScenarioLoader.Resolve(file, Roster(), Missiles());
        var catalog = Missiles();
        var a = original.WithMissileCatalog(catalog).Build();
        var b = resolved.Build();

        // The spawn state is identical before a single tick (same units, same places).
        Assert.Equal(BattleFingerprint.Of(a), BattleFingerprint.Of(b));

        // Every aircraft fields the same weapons (the airframe defaults survive the trip).
        Assert.Equal(a.Aircraft.Count, b.Aircraft.Count);
        for (var i = 0; i < a.Aircraft.Count; i++)
        {
            var (ja, jb) = (a.Aircraft[i], b.Aircraft[i]);
            Assert.Equal(ja.Callsign, jb.Callsign);
            Assert.Equal(ja.Loadout.GunAmmo, jb.Loadout.GunAmmo);
            Assert.Equal(
                ja.Loadout.Missiles.Select(m => (m.Type.Name, m.Count)).OrderBy(t => t.Name),
                jb.Loadout.Missiles.Select(m => (m.Type.Name, m.Count)).OrderBy(t => t.Name));
        }

        // And the battles stay identical as they run (the same seed, the same inputs).
        for (var i = 0; i < 300; i++) { a.Tick(Tick); b.Tick(Tick); }
        Assert.Equal(BattleFingerprint.Of(a), BattleFingerprint.Of(b));
    }

    [Fact]
    public void HandBuilt_FullSurface_Scenario_RoundTrips_To_The_Same_Battle()
    {
        // The plan's SEAD example, plus the whole unit surface: a loadout override, a
        // Move waypoint, ground defenses, an armed ship, civilian traffic under IFF.
        var catalog = Missiles();
        var su30 = Roster()["Su-30SM Flanker-H"];
        var harm = catalog.Find("AGM-88E")!;
        var original = new Scenario
        {
            Name = "SEAD Sweep",
            Era = Era.Modern,
            Seed = 987_654,
            Iff = true,
            LaunchRangePct = 0.95,
            SensorRangePct = 0.9,
            Squadrons = new List<SquadronSpec>
            {
                new()
                {
                    Name = "Strike", Faction = Faction.Blue, Model = su30, Count = 2, Skill = 0.8,
                    Start = new Vec3(40_000, 40_000, 8_000),
                    Order = new SquadronOrder { Kind = OrderKind.Move, Point = new Vec3(200_000, 200_000, 8_000) },
                    Loadout = new Loadout(500, 60, 60).WithMissile(harm, 4),
                    CombatAltitude = 7_500,
                    Roe = Roe.WeaponsFree,
                },
                new()
                {
                    Name = "CAP", Faction = Faction.Red, Model = Roster()["MiG-35 Fulcrum-E"], Count = 4,
                    Start = new Vec3(360_000, 360_000, 9_000),
                    Order = new SquadronOrder { Kind = OrderKind.Engage },
                },
            },
            GroundUnits = new List<GroundUnitSpec>
            {
                new() { Name = "Blue EW", Faction = Faction.Blue, Kind = GroundUnitKind.Radar,
                    Position = new Vec3(50_000, 60_000, 0), RadarRange = 90_000, Height = 120 },
                new() { Name = "Red SAM", Faction = Faction.Red, Kind = GroundUnitKind.SamSite,
                    Position = new Vec3(350_000, 350_000, 0) },
            },
            Ships = new List<ShipSpec>
            {
                new() { Name = "Blue AAW", Faction = Faction.Blue, Position = new Vec3(100_000, 30_000, 0),
                    Missiles = 8, RadarRange = 80_000 },
            },
            Civilians = new List<CivilianSpec>
            {
                new() { Name = "Dial", Faction = Faction.Blue, Model = Roster()["KC-135R Stratotanker"],
                    Start = new Vec3(20_000, 200_000, 9_000), Heading = 1.2, Speed = 240 },
            },
        };

        var json = ScenarioLoader.ToJson(original);
        Assert.Contains("\"iff\": true", json);
        Assert.Contains("\"type\": \"AGM-88E\"", json);
        Assert.Contains("\"kind\": \"Move\"", json);

        var resolved = ScenarioLoader.Resolve(ScenarioLoader.LoadJson(json), Roster(), catalog);
        // Both sides must field the same missile catalog: `original` was written with the
        // default catalog, so resolve it onto the full one before building (the export
        // carries the scenario's *content*, not its catalog - the resolver supplies that).
        var a = original.WithMissileCatalog(catalog).Build();
        var b = resolved.Build();

        Assert.Equal(BattleFingerprint.Of(a), BattleFingerprint.Of(b)); // identical spawn state
        for (var i = 0; i < 500; i++) { a.Tick(Tick); b.Tick(Tick); }
        Assert.Equal(BattleFingerprint.Of(a), BattleFingerprint.Of(b)); // and as they run
    }

    [Fact]
    public void ToJson_Emits_The_Documented_Shape()
    {
        // The hand-authored format's pins: camelCase keys, string enums, array positions,
        // and the omitted-by-default fields (Hold order, default loadout, no map).
        var scenario = new Scenario
        {
            Name = "Shape",
            Squadrons = new List<SquadronSpec>
            {
                new()
                {
                    Name = "X", Faction = Faction.Blue, Model = TestData.Fencer(), Count = 2,
                    Start = new Vec3(1_000, 2_000, 3_000),
                },
            },
        };

        var json = ScenarioLoader.ToJson(scenario);
        Assert.Contains("\"name\": \"Shape\"", json);
        Assert.Contains("\"era\": \"Modern\"", json);       // string enum, not a number
        Assert.Contains("\"faction\": \"Blue\"", json);     // string enum, not a number
        Assert.Contains("\"start\": [", json);              // position as an array
        Assert.Contains("1000", json);
        Assert.DoesNotContain("\"order\"", json);           // Hold = the default, omitted
        Assert.DoesNotContain("\"loadout\"", json);         // airframe default, omitted
        Assert.DoesNotContain("\"map\"", json);             // era default area, omitted
        Assert.DoesNotContain("\"combatAltitude\"", json);  // unset, omitted
        // The empty unit lists are explicit (honest, and they parse back as empty).
        Assert.Contains("\"groundUnits\": []", json);
        Assert.Contains("\"ships\": []", json);
        Assert.Contains("\"civilians\": []", json);

        // And it parses straight back.
        var file = ScenarioLoader.LoadJson(json);
        Assert.Equal("Shape", file.Name);
        Assert.Single(file.Squadrons);
    }

    /// <summary>Run a battle to its end (capped - a stalemate must not hang the suite).</summary>
    private static void RunUntilOver(BattleSimulation sim, int maxTicks = 20_000)
    {
        for (var i = 0; i < maxTicks && !sim.BattleOver; i++)
            sim.Tick(Tick);
    }
}

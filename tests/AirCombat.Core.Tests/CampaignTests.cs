using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for K3 - campaign/attrition persistence. The model is <b>hard attrition</b>:
/// squadron state (composition, fuel, stores, wounds, skill), losses (destroyed airframes
/// are lost for good), and fuel burn all carry from mission to mission; squadrons with no
/// state field fresh (reinforcements); ground units / ships / civilians are base
/// deployments and field fresh every mission. These tests pin the mechanism (the
/// <see cref="Scenario.Build"/> overlay, the capture round-trip), the campaign file format
/// (the K2 loader family's shape: parse / resolve / write), and the runner's deterministic
/// replay - the campaign's replay record and decision 8's shareable artifact.
/// </summary>
public class CampaignTests
{
    private static Scenario Skirmish(int seed = 20_261_116) => Scenarios.Skirmish(TestData.Fencer(), seed);

    private static IReadOnlyDictionary<string, AircraftModel> Roster() =>
        AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

    private static Squadron SquadronOf(BattleSimulation sim, string name) =>
        sim.Squadrons.First(s => s.Name == name);

    // --- The Build overlay: persisted survivors replace the fresh formation ------------

    [Fact]
    public void Persisted_Survivors_Replace_The_Fresh_Formation()
    {
        var scenario = Skirmish();
        var fresh = scenario.Build();
        var viper = SquadronOf(fresh, "Viper");
        Assert.Equal(4, viper.Members.Count); // the spec's Count (default 4)

        // Two survivors with an explicitly damaged, part-loaded, tired state.
        var m0 = viper.Members[0];
        m0.Fuel = 1234.0;
        m0.Integrity = 0.6;
        m0.Subsystems.Engine = 0.5;
        m0.Subsystems.Radar = 0.7;
        m0.Subsystems.FlightControls = 0.8;
        m0.Subsystems.Pilot = 0.9;
        m0.Skill = 0.75;
        m0.Loadout.GunAmmo = 100;
        m0.Loadout.Flares = 50;
        m0.Loadout.Chaff = 60;
        m0.Loadout.Missiles[0].Count = 2;
        var missileType = m0.Loadout.Missiles[0].Type;

        var m1 = viper.Members[1];
        m1.Fuel = 2500.0;
        m1.Integrity = 0.9;
        m1.Skill = 0.4;

        var campaign = new Campaign { Name = "Overlay test" };
        var record = new CampaignSquadron { Name = "Viper", Faction = Faction.Blue };
        record.Aircraft.Add(CampaignAircraft.FromAircraft(m0));
        record.Aircraft.Add(CampaignAircraft.FromAircraft(m1));
        campaign.Squadrons.Add(record);

        var sim = scenario.Build(campaign);
        var persisted = SquadronOf(sim, "Viper");

        // Exactly the survivors - the spec's Count yields to the record.
        Assert.Equal(2, persisted.Members.Count);
        Assert.Equal(new[] { "Viper 1", "Viper 2" }, persisted.Members.Select(m => m.Callsign));

        // The state carries as-is (hard attrition).
        var p0 = persisted.Members[0];
        Assert.Equal(1234.0, p0.Fuel, 6);
        Assert.Equal(0.6, p0.Integrity, 6);
        Assert.Equal(0.5, p0.Subsystems.Engine, 6);
        Assert.Equal(0.7, p0.Subsystems.Radar, 6);
        Assert.Equal(0.8, p0.Subsystems.FlightControls, 6);
        Assert.Equal(0.9, p0.Subsystems.Pilot, 6);
        Assert.Equal(0.75, p0.Skill, 6);
        Assert.Equal(100, p0.Loadout.GunAmmo);
        Assert.Equal(50, p0.Loadout.Flares);
        Assert.Equal(60, p0.Loadout.Chaff);
        Assert.Equal(2, p0.Loadout.Count(missileType));
        Assert.Equal(2500.0, persisted.Members[1].Fuel, 6);
        Assert.Equal(0.4, persisted.Members[1].Skill, 6);

        // The spawn convention is the scenario's: start + formation offset, cruise speed.
        var spec = scenario.Squadrons.First(s => s.Name == "Viper");
        Assert.Equal(spec.Start.X, p0.Pos.X, 6);
        Assert.Equal(spec.Start.Y, p0.Pos.Y, 6);
        Assert.Equal(spec.Start.Z, p0.Pos.Z, 6);
        Assert.Equal(300.0, p0.Speed, 6);
        Assert.Equal(spec.Start.X + 150.0, persisted.Members[1].Pos.X, 6);

        // Squadrons without a record field fresh (the reinforcement path).
        var hawkeye = SquadronOf(sim, "Hawkeye");
        Assert.Equal(4, hawkeye.Members.Count);
        Assert.All(hawkeye.Members, m => Assert.Equal(m.Model.FuelCapacity, m.Fuel, 6));
    }

    [Fact]
    public void Destroyed_Airframes_Are_Lost_For_Good()
    {
        var scenario = Skirmish();
        var sim = scenario.Build();
        var viper = SquadronOf(sim, "Viper");
        FlightModel.Destroy(viper.Members[2], "test");

        var campaign = new Campaign { Name = "Loss test" };
        campaign.Capture(sim);
        var record = campaign.GetSquadron(Faction.Blue, "Viper")!;
        Assert.Equal(1, record.Lost);
        Assert.Equal(3, record.Aircraft.Count);
        Assert.DoesNotContain(record.Aircraft, a => a.Callsign == "Viper 3");

        // The next mission fields the three survivors - the destroyed jet never returns.
        var sim2 = scenario.Build(campaign);
        var viper2 = SquadronOf(sim2, "Viper");
        Assert.Equal(3, viper2.Members.Count);
        Assert.Equal(new[] { "Viper 1", "Viper 2", "Viper 4" }, viper2.Members.Select(m => m.Callsign));

        // Re-capturing the same battle adds no new losses (the counter is cumulative,
        // but a battle that destroys nothing adds nothing).
        campaign.Capture(sim2);
        Assert.Equal(1, record.Lost);
    }

    [Fact]
    public void A_Wiped_Squadron_Stays_Wiped()
    {
        // A record with no survivors = the squadron was wiped; the presence of the record
        // (not its contents) is the switch, so it stays wiped instead of respawning.
        var campaign = new Campaign { Name = "Wipe test" };
        campaign.Squadrons.Add(new CampaignSquadron { Name = "Viper", Faction = Faction.Blue });

        var sim = Skirmish().Build(campaign);
        var viper = SquadronOf(sim, "Viper");
        Assert.Empty(viper.Members);
        Assert.True(viper.IsWipedOut);

        // The other squadrons still field fresh.
        Assert.Equal(4, SquadronOf(sim, "Hawkeye").Members.Count);
    }

    [Fact]
    public void A_Squadron_Without_A_Record_Fields_Fresh()
    {
        var campaign = new Campaign { Name = "Reinforcement test" };
        var record = new CampaignSquadron { Name = "Raptor", Faction = Faction.Red };
        record.Aircraft.Add(new CampaignAircraft { Callsign = "Raptor 1", Model = TestData.Fencer(), Fuel = 900 });
        campaign.Squadrons.Add(record);

        var sim = Skirmish().Build(campaign);
        var raptor = SquadronOf(sim, "Raptor");
        Assert.Single(raptor.Members);
        Assert.Equal("Raptor 1", raptor.Members[0].Callsign);
        Assert.Equal(900.0, raptor.Members[0].Fuel, 6);

        Assert.Equal(4, SquadronOf(sim, "Viper").Members.Count);
        Assert.Equal(4, SquadronOf(sim, "Hawkeye").Members.Count);
        Assert.Equal(4, SquadronOf(sim, "Ghostrider").Members.Count);
    }

    // --- Capture: the sim's outcome becomes the campaign's state -----------------------

    [Fact]
    public void Capture_Records_Fuel_And_Stores_As_They_Stood()
    {
        var sim = Skirmish().Build();
        for (var i = 0; i < 200; i++) // 20 s - the flights converge, everyone burns fuel
            sim.Tick(0.1);

        var campaign = new Campaign { Name = "Capture test" };
        campaign.Capture(sim);

        // Every squadron in the battle has a record; the air conservation holds
        // (survivors + losses = the fielded complement).
        Assert.Equal(4, campaign.Squadrons.Count);
        var fielded = sim.Squadrons.Sum(s => s.Members.Count);
        var accounted = campaign.Squadrons.Sum(s => s.Aircraft.Count + s.Lost);
        Assert.Equal(fielded, accounted);

        // The burn persisted: every survivor carries less fuel than a fresh airframe.
        foreach (var s in campaign.Squadrons)
            foreach (var a in s.Aircraft)
                Assert.True(a.Fuel < a.Model.FuelCapacity, $"{a.Callsign}: fuel {a.Fuel} >= capacity");
    }

    // --- The campaign file: parse / resolve / write (the K2 loader family) --------------

    [Fact]
    public void Campaign_File_Round_Trips_Exactly()
    {
        var roster = Roster();
        var catalog = TestData.MissileCatalog();
        var maps = new Dictionary<string, BattleArea>
        {
            ["hills"] = MapLoader.Load(Path.Combine(TestData.MapsDataDir(), "hills.json")),
        };

        // A campaign with missions and carried state.
        var campaign = new Campaign { Name = "Round trip" };
        campaign.Missions.Add(new CampaignMission { Scenario = "skirmish", Seed = 11, Resolved = Skirmish(11) });
        campaign.Missions.Add(new CampaignMission { Scenario = "skirmish", Seed = 22, Map = "hills", Resolved = Skirmish(22).WithArea(maps["hills"]) });

        var fresh = Skirmish(11).Build();
        var viper = SquadronOf(fresh, "Viper");
        viper.Members[0].Fuel = 1500;
        viper.Members[0].Integrity = 0.7;
        viper.Members[0].Subsystems.Engine = 0.4;
        viper.Members[0].Skill = 0.8;
        viper.Members[0].Loadout.GunAmmo = 80;
        FlightModel.Destroy(viper.Members[3], "test");
        campaign.Capture(fresh);

        // Write -> parse -> resolve.
        var json = CampaignLoader.ToJson(campaign);
        var file = CampaignLoader.LoadJson(json);
        var reloaded = CampaignLoader.Resolve(file, roster, catalog, maps);

        Assert.Equal("Round trip", reloaded.Name);
        Assert.Equal(2, reloaded.Missions.Count);
        Assert.Equal("skirmish", reloaded.Missions[0].Scenario);
        Assert.Equal(11, reloaded.Missions[0].Seed);
        Assert.Null(reloaded.Missions[0].Map);
        Assert.Equal("hills", reloaded.Missions[1].Map);

        Assert.Equal(campaign.Squadrons.Count, reloaded.Squadrons.Count);
        foreach (var s in campaign.Squadrons)
        {
            var r = reloaded.GetSquadron(s.Faction, s.Name)!;
            Assert.Equal(s.Name, r.Name);
            Assert.Equal(s.Faction, r.Faction);
            Assert.Equal(s.Lost, r.Lost);
            Assert.Equal(s.Aircraft.Count, r.Aircraft.Count);
            foreach (var (a, b) in s.Aircraft.Zip(r.Aircraft))
            {
                Assert.Equal(a.Callsign, b.Callsign);
                Assert.Equal(a.Model.Name, b.Model.Name);
                Assert.Equal(a.Fuel, b.Fuel, 6);
                Assert.Equal(a.GunAmmo, b.GunAmmo);
                Assert.Equal(a.Flares, b.Flares);
                Assert.Equal(a.Chaff, b.Chaff);
                Assert.Equal(a.Integrity, b.Integrity, 6);
                Assert.Equal(a.Engine, b.Engine, 6);
                Assert.Equal(a.Radar, b.Radar, 6);
                Assert.Equal(a.FlightControls, b.FlightControls, 6);
                Assert.Equal(a.Pilot, b.Pilot, 6);
                Assert.Equal(a.Skill, b.Skill, 6);
                Assert.Equal(a.Missiles.Count, b.Missiles.Count);
                foreach (var (ml, rl) in a.Missiles.Zip(b.Missiles))
                {
                    Assert.Equal(ml.Type.Name, rl.Type.Name);
                    Assert.Equal(ml.Count, rl.Count);
                }
            }
        }

        // The write is stable: re-resolving and writing again yields the same bytes.
        Assert.Equal(json, CampaignLoader.ToJson(reloaded));
    }

    [Fact]
    public void A_Null_Loadout_Materializes_The_Airframe_Default()
    {
        var file = new CampaignFile
        {
            Name = "Default loadout",
            Missions = { new CampaignMissionFile { Scenario = "skirmish", Seed = 5 } },
            Squadrons =
            {
                new CampaignSquadronFile
                {
                    Name = "Viper",
                    Faction = Faction.Blue,
                    Aircraft = { new CampaignAircraftFile { Callsign = "Viper 1", Model = "Fencer", Fuel = 1000 } },
                },
            },
        };

        var campaign = CampaignLoader.Resolve(file, Roster(), TestData.MissileCatalog());
        var rec = campaign.GetSquadron(Faction.Blue, "Viper")!.Aircraft[0];

        // The airframe default, materialized at resolve time (the K2 semantics).
        var def = TestData.Fencer().CreateLoadout(TestData.MissileCatalog());
        Assert.Equal(def.GunAmmo, rec.GunAmmo);
        Assert.Equal(def.Flares, rec.Flares);
        Assert.Equal(def.Chaff, rec.Chaff);
        Assert.Equal(def.Missiles.Count, rec.Missiles.Count);
        foreach (var ml in def.Missiles)
            Assert.Equal(ml.Count, rec.Missiles.First(m => m.Type == ml.Type).Count);
    }

    [Fact]
    public void The_Loader_Rejects_Malformed_Files()
    {
        // Malformed JSON.
        Assert.Throws<InvalidDataException>(() => CampaignLoader.LoadJson("{ not json"));

        // Structural violations (LoadJson).
        Assert.Throws<InvalidDataException>(() =>
            CampaignLoader.LoadJson("""{"name":"X","missions":[]}"""));
        Assert.Throws<InvalidDataException>(() =>
            CampaignLoader.LoadJson("""{"name":"X","missions":[{"scenario":""}]}"""));
        Assert.Throws<InvalidDataException>(() =>
            CampaignLoader.LoadJson("""{"name":"X","missions":[{"scenario":"skirmish"}],"squadrons":[{"name":"","faction":"Blue"}]}"""));
        Assert.Throws<InvalidDataException>(() =>
            CampaignLoader.LoadJson("""{"name":"X","missions":[{"scenario":"skirmish"}],"squadrons":[{"name":"V","faction":"Blue","lost":-1}]}"""));
        Assert.Throws<InvalidDataException>(() =>
            CampaignLoader.LoadJson("""{"name":"X","missions":[{"scenario":"skirmish"}],"squadrons":[{"name":"V","faction":"Blue","aircraft":[{"callsign":"","model":"Fencer"}]}]}"""));
        Assert.Throws<InvalidDataException>(() =>
            CampaignLoader.LoadJson("""{"name":"X","missions":[{"scenario":"skirmish"}],"squadrons":[{"name":"V","faction":"Blue","aircraft":[{"callsign":"V 1","model":""}]}]}"""));
        Assert.Throws<InvalidDataException>(() =>
            CampaignLoader.LoadJson("""{"name":"X","missions":[{"scenario":"skirmish"}],"squadrons":[{"name":"V","faction":"Blue","aircraft":[{"callsign":"V 1","model":"Fencer","fuel":-5}]}]}"""));
        Assert.Throws<InvalidDataException>(() =>
            CampaignLoader.LoadJson("""{"name":"X","missions":[{"scenario":"skirmish"}],"squadrons":[{"name":"V","faction":"Blue","aircraft":[{"callsign":"V 1","model":"Fencer","integrity":1.5}]}]}"""));
        Assert.Throws<InvalidDataException>(() =>
            CampaignLoader.LoadJson("""{"name":"X","missions":[{"scenario":"skirmish"}],"squadrons":[{"name":"V","faction":"Blue","aircraft":[{"callsign":"V 1","model":"Fencer","engine":1.2}]}]}"""));
        Assert.Throws<InvalidDataException>(() =>
            CampaignLoader.LoadJson("""{"name":"X","missions":[{"scenario":"skirmish"}],"squadrons":[{"name":"V","faction":"Blue","aircraft":[{"callsign":"V 1","model":"Fencer","skill":-0.1}]}]}"""));

        // Name binding (Resolve) - needs the rosters.
        var roster = Roster();
        var catalog = TestData.MissileCatalog();
        Assert.Throws<InvalidDataException>(() =>
            CampaignLoader.Resolve(CampaignLoader.LoadJson("""{"name":"X","missions":[{"scenario":"gulfwar"}]}"""), roster, catalog));
        Assert.Throws<InvalidDataException>(() =>
            CampaignLoader.Resolve(CampaignLoader.LoadJson("""{"name":"X","missions":[{"scenario":"skirmish","map":"nowhere"}]}"""), roster, catalog));
        Assert.Throws<InvalidDataException>(() =>
            CampaignLoader.Resolve(CampaignLoader.LoadJson("""{"name":"X","missions":[{"scenario":"skirmish"}],"squadrons":[{"name":"V","faction":"Blue","aircraft":[{"callsign":"V 1","model":"Su-99"}]}]}"""), roster, catalog));
        Assert.Throws<InvalidDataException>(() =>
            CampaignLoader.Resolve(CampaignLoader.LoadJson("""{"name":"X","missions":[{"scenario":"skirmish"}],"squadrons":[{"name":"V","faction":"Blue","aircraft":[{"callsign":"V 1","model":"Fencer","loadout":{"missiles":[{"type":"AIM-9X-ULTRA","count":2}]}}]}]}"""), roster, catalog));
    }

    // --- The runner: deterministic replay, mission by mission ---------------------------

    [Fact]
    public void Runner_Replays_Deterministically()
    {
        var roster = Roster();
        var catalog = TestData.MissileCatalog();
        const string json = """
        {
          "name": "Replay test",
          "missions": [
            { "scenario": "skirmish", "seed": 101 },
            { "scenario": "skirmish", "seed": 202 },
            { "scenario": "skirmish", "seed": 303 }
          ]
        }
        """;

        // Resolve the same file twice and run both - the campaign's replay record.
        var run1 = CampaignRunner.Run(CampaignLoader.Resolve(CampaignLoader.LoadJson(json), roster, catalog), maxTicksPerMission: 1500);
        var run2 = CampaignRunner.Run(CampaignLoader.Resolve(CampaignLoader.LoadJson(json), roster, catalog), maxTicksPerMission: 1500);

        Assert.Equal(run1.Missions.Count, run2.Missions.Count);
        for (var i = 0; i < run1.Missions.Count; i++)
        {
            Assert.Equal(run1.Missions[i].Scenario, run2.Missions[i].Scenario);
            Assert.Equal(run1.Missions[i].Seed, run2.Missions[i].Seed);
            Assert.Equal(run1.Missions[i].TicksRun, run2.Missions[i].TicksRun);
            Assert.Equal(run1.Missions[i].BattleEnded, run2.Missions[i].BattleEnded);
            Assert.Equal(run1.Missions[i].Survivors, run2.Missions[i].Survivors);
        }

        // The final state is identical too - the file + rosters rebuild the whole campaign.
        Assert.Equal(CampaignLoader.ToJson(run1.Campaign), CampaignLoader.ToJson(run2.Campaign));
    }

    [Fact]
    public void Runner_Captures_Attribution_And_Conserves_Aircraft()
    {
        var roster = Roster();
        var catalog = TestData.MissileCatalog();
        var campaign = CampaignLoader.Resolve(
            CampaignLoader.LoadJson("""{"name":"Attrition test","missions":[{"scenario":"skirmish","seed":7},{"scenario":"skirmish","seed":8}]}"""),
            roster, catalog);

        var run = CampaignRunner.Run(campaign, maxTicksPerMission: 3000);

        Assert.Equal(2, run.Missions.Count);
        // Every mission leaves a record per squadron, and the air conservation holds:
        // survivors + losses = the fielded complement (16 = 4 squadrons x Count 4).
        foreach (var m in run.Missions)
            Assert.Equal(4, m.Survivors.Count); // one tally row per captured squadron

        var fielded = 16;
        var accounted = campaign.Squadrons.Sum(s => s.Aircraft.Count + s.Lost);
        Assert.Equal(fielded, accounted);

        // The carried state is real: the survivors of the last mission carry burned fuel.
        Assert.NotEmpty(campaign.Squadrons);
        foreach (var s in campaign.Squadrons)
            foreach (var a in s.Aircraft)
                Assert.True(a.Fuel < a.Model.FuelCapacity, $"{a.Callsign}: fuel {a.Fuel}");

        // The run mutates the campaign in place: the save round-trips exactly, and the
        // save/load loop continues from it (the campaign's persistence contract).
        var saved = CampaignLoader.ToJson(run.Campaign);
        var resumedCampaign = CampaignLoader.Resolve(CampaignLoader.LoadJson(saved), roster, catalog);
        Assert.Equal(saved, CampaignLoader.ToJson(resumedCampaign));
        var resumed = CampaignRunner.Run(resumedCampaign, maxTicksPerMission: 1);
        Assert.Equal(2, resumed.Missions.Count);
    }
}
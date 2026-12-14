using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using AirCombat.Core.Air;
using AirCombat.Core.Weapons;

namespace AirCombat.Core;

/// <summary>
/// A campaign mission as written in the file: the scenario factory + seed + optional map.
/// The resolved <see cref="Scenario"/> is bound at resolve time (the K2 parse/resolve
/// split — the parse is name-free).
/// </summary>
public sealed class CampaignMissionFile
{
    /// <summary>The scenario factory: <c>skirmish</c> / <c>modern</c> / <c>wwii</c> / <c>coldwar</c>.</summary>
    public string Scenario { get; set; } = "";

    /// <summary>The mission's RNG seed (defaults to the repo default; the campaign's replay record).</summary>
    public int Seed { get; set; } = 20_261_116;

    /// <summary>Optional map name (resolved against the caller's map roster; omit for the era default).</summary>
    public string? Map { get; set; }
}

/// <summary>
/// One persistent aircraft as written in the file: the airframe by name, the state it
/// carries (fuel, loadout, wounds, skill). The loadout is the K2 <see cref="LoadoutFile"/>
/// (gun/flares/chaff + missile name references); null means the airframe default,
/// materialized at resolve time.
/// </summary>
public sealed class CampaignAircraftFile
{
    /// <summary>The radio callsign (identity survives the campaign).</summary>
    public string Callsign { get; set; } = "";

    /// <summary>The airframe name (resolved against the caller's roster).</summary>
    public string Model { get; set; } = "";

    /// <summary>Fuel remaining (kg).</summary>
    public double Fuel { get; set; }

    /// <summary>The carried loadout (null = the airframe default).</summary>
    public LoadoutFile? Loadout { get; set; }

    /// <summary>Structural integrity (0..1).</summary>
    public double Integrity { get; set; } = 1.0;

    /// <summary>Engine health (0..1).</summary>
    public double Engine { get; set; } = 1.0;

    /// <summary>Radar health (0..1).</summary>
    public double Radar { get; set; } = 1.0;

    /// <summary>Flight-controls health (0..1).</summary>
    public double FlightControls { get; set; } = 1.0;

    /// <summary>Pilot health (0..1).</summary>
    public double Pilot { get; set; } = 1.0;

    /// <summary>The pilot's skill (0..1).</summary>
    public double Skill { get; set; } = 0.5;
}

/// <summary>A squadron's persistent state as written in the file: the key (name + faction), the cumulative attrition record, and the survivors.</summary>
public sealed class CampaignSquadronFile
{
    /// <summary>The squadron name (the key, with the faction, that scenario specs match on).</summary>
    public string Name { get; set; } = "";

    /// <summary>Which side the squadron fights for.</summary>
    public Faction Faction { get; set; }

    /// <summary>Airframes destroyed across all missions so far.</summary>
    public int Lost { get; set; }

    /// <summary>The surviving aircraft (the state carried into the next mission; empty = wiped, stays wiped).</summary>
    public List<CampaignAircraftFile> Aircraft { get; set; } = new();
}

/// <summary>
/// The campaign JSON file format (K3): the mission list (the campaign's plan — factories,
/// seeds, maps) and the accumulated squadron state (the campaign's save). Plain data, the
/// K2 loader family's shape: the parse (<see cref="CampaignLoader.LoadJson"/>) is
/// name-free and structurally validating; the binding (<see cref="CampaignLoader.Resolve"/>)
/// reads the names against the caller's roster/catalog/maps; the write
/// (<see cref="CampaignLoader.ToJson"/>) omits nulls and spells enums as strings. The file
/// is the full shareable record — decision 8's "a campaign is the thing worth sharing".
/// </summary>
public sealed class CampaignFile
{
    /// <summary>Display name of the campaign.</summary>
    public string Name { get; set; } = "";

    /// <summary>The missions, in order (at least one).</summary>
    public List<CampaignMissionFile> Missions { get; set; } = new();

    /// <summary>The persistent squadron state (empty for a fresh campaign — the state accumulates as it is played).</summary>
    public List<CampaignSquadronFile> Squadrons { get; set; } = new();
}

/// <summary>
/// Load / parse / resolve / write the campaign JSON format (K3), in the
/// <see cref="ScenarioLoader"/> family's style: <see cref="LoadJson"/> parses and
/// structurally validates (name-free — a malformed file fails with a descriptive
/// <see cref="InvalidDataException"/>), <see cref="Resolve"/> binds the mission factories
/// and the airframe/missile/map names against the caller's rosters, and <see cref="ToJson"/>
/// writes a campaign (or a mid-campaign state) back to the same shape, so a campaign file
/// round-trips exactly: re-resolving it and replaying the missions rebuilds the same
/// trajectory, mission for mission.
/// </summary>
public static class CampaignLoader
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        // The format spells the enums as strings ("Blue"); without the converter
        // System.Text.Json only accepts the numeric enum values (as in ScenarioLoader).
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // Omit the null-valued fields (an unset map): the parse side applies the documented
        // default for each, so a written file stays clean and still round-trips exactly.
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Load a campaign file from disk (parse + structural validation).</summary>
    public static CampaignFile Load(string path) => LoadJson(File.ReadAllText(path));

    /// <summary>
    /// Parse a campaign JSON string and structurally validate it (the file shape, the
    /// required names, the numeric ranges). Name binding (scenario factories, airframes,
    /// missile types, maps) happens in <see cref="Resolve"/> — this step never touches the
    /// rosters. Fails with a descriptive <see cref="InvalidDataException"/> (the loaders'
    /// exception type).
    /// </summary>
    public static CampaignFile LoadJson(string json)
    {
        CampaignFile file;
        try
        {
            file = JsonSerializer.Deserialize<CampaignFile>(json, ReadOptions)
                   ?? throw new InvalidDataException("Campaign JSON is empty.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"Campaign JSON is malformed: {e.Message}", e);
        }

        // A campaign with no missions is a mistake, not a mode (fail here with a
        // descriptive error, not deep in the runner).
        if (file.Missions.Count == 0)
            throw new InvalidDataException($"Campaign '{file.Name}': missions must list at least one mission.");

        for (var i = 0; i < file.Missions.Count; i++)
        {
            var m = file.Missions[i];
            var where = $"Mission {i} ('{(m.Scenario.Length > 0 ? m.Scenario : "?")}')";
            if (m.Scenario.Length == 0)
                throw new InvalidDataException($"{where}: scenario must be non-empty.");
        }

        for (var i = 0; i < file.Squadrons.Count; i++)
        {
            var s = file.Squadrons[i];
            var where = $"Squadron {i} ('{(s.Name.Length > 0 ? s.Name : "?")}')";
            if (s.Name.Length == 0)
                throw new InvalidDataException($"{where}: name must be non-empty.");
            if (s.Lost < 0)
                throw new InvalidDataException($"{where}: lost must be non-negative (got {s.Lost}).");

            for (var j = 0; j < s.Aircraft.Count; j++)
            {
                var a = s.Aircraft[j];
                var aw = $"{where} aircraft {j} ('{(a.Callsign.Length > 0 ? a.Callsign : "?")}')";
                if (a.Callsign.Length == 0)
                    throw new InvalidDataException($"{aw}: callsign must be non-empty.");
                if (a.Model.Length == 0)
                    throw new InvalidDataException($"{aw}: model must be non-empty.");
                if (a.Fuel < 0)
                    throw new InvalidDataException($"{aw}: fuel must be non-negative (got {a.Fuel}).");
                if (a.Integrity is < 0 or > 1)
                    throw new InvalidDataException($"{aw}: integrity must be in [0, 1] (got {a.Integrity}).");
                if (a.Engine is < 0 or > 1 || a.Radar is < 0 or > 1 ||
                    a.FlightControls is < 0 or > 1 || a.Pilot is < 0 or > 1)
                    throw new InvalidDataException($"{aw}: subsystem health must be in [0, 1].");
                if (a.Skill is < 0 or > 1)
                    throw new InvalidDataException($"{aw}: skill must be in [0, 1] (got {a.Skill}).");
                ScenarioLoader.ValidateLoadout(a.Loadout, $"{aw} loadout");
            }
        }

        return file;
    }

    /// <summary>
    /// Bind a parsed campaign file against the caller's rosters and maps, and return the
    /// runnable <see cref="Campaign"/>: each mission's scenario factory resolves against
    /// <paramref name="aircraft"/> (the skirmish factory needs the Fencer; the era
    /// factories take the whole roster) and, when the mission names one, the map against
    /// <paramref name="maps"/> (placements rescale as in <see cref="Scenario.WithArea"/>);
    /// each persistent aircraft's model resolves against <paramref name="aircraft"/> and
    /// its loadout's missile types against <paramref name="missiles"/> — each failure a
    /// descriptive <see cref="InvalidDataException"/>. A null loadout materializes as the
    /// airframe default (the K2 semantics).
    /// </summary>
    public static Campaign Resolve(CampaignFile file,
        IReadOnlyDictionary<string, AircraftModel> aircraft,
        MissileCatalog missiles,
        IReadOnlyDictionary<string, BattleArea>? maps = null)
    {
        var campaign = new Campaign { Name = file.Name };

        foreach (var (m, i) in file.Missions.Select((m, i) => (m, i)))
            campaign.Missions.Add(ResolveMission(m, i, file.Name, aircraft, maps));

        foreach (var s in file.Squadrons)
        {
            var record = new CampaignSquadron { Name = s.Name, Faction = s.Faction, Lost = s.Lost };
            foreach (var a in s.Aircraft)
                record.Aircraft.Add(ResolveAircraft(a, aircraft, missiles, $"Campaign '{file.Name}' squadron '{s.Name}'"));
            campaign.Squadrons.Add(record);
        }

        return campaign;
    }

    private static CampaignMission ResolveMission(CampaignMissionFile m, int index, string campaignName,
        IReadOnlyDictionary<string, AircraftModel> aircraft,
        IReadOnlyDictionary<string, BattleArea>? maps)
    {
        var where = $"Campaign '{campaignName}' mission {index}";

        // The factory switch (the same names the terminal's --scenario takes). The
        // skirmish factory is Fencer-specific; the era factories field their balanced
        // splits from the roster. No scale knob: the viewer's area-scale is not campaign
        // semantics (a mission flies the factory's own geometry).
        Scenario scenario = m.Scenario switch
        {
            "skirmish" => Scenarios.Skirmish(ScenarioLoader.FindAircraft(aircraft, "Fencer", where), m.Seed),
            "modern" => Scenarios.ModernBattle(aircraft, m.Seed),
            "wwii" => Scenarios.WWII(aircraft, m.Seed),
            "coldwar" => Scenarios.ColdWar(aircraft, m.Seed),
            _ => throw new InvalidDataException(
                $"{where}: unknown scenario '{m.Scenario}' (expected skirmish / modern / wwii / coldwar)."),
        };

        if (m.Map is { } mapName)
        {
            if (maps is null || !maps.TryGetValue(mapName, out var area))
                throw new InvalidDataException(
                    $"{where}: unknown map '{mapName}' (the caller's map roster does not carry it).");
            scenario = scenario.WithArea(area);
        }

        return new CampaignMission { Scenario = m.Scenario, Seed = m.Seed, Map = m.Map, Resolved = scenario };
    }

    private static CampaignAircraft ResolveAircraft(CampaignAircraftFile f,
        IReadOnlyDictionary<string, AircraftModel> aircraft,
        MissileCatalog missiles,
        string where)
    {
        var model = ScenarioLoader.FindAircraft(aircraft, f.Model, where);

        // A null loadout = the airframe default, materialized at resolve time (so the
        // record always carries an explicit state, and re-export writes it out).
        var lo = ScenarioLoader.ResolveLoadout(f.Loadout, missiles, where) ?? model.CreateLoadout(missiles);

        var rec = new CampaignAircraft
        {
            Callsign = f.Callsign,
            Model = model,
            Fuel = f.Fuel,
            GunAmmo = lo.GunAmmo,
            Flares = lo.Flares,
            Chaff = lo.Chaff,
            Integrity = f.Integrity,
            Engine = f.Engine,
            Radar = f.Radar,
            FlightControls = f.FlightControls,
            Pilot = f.Pilot,
            Skill = f.Skill,
        };
        foreach (var ml in lo.Missiles)
            rec.Missiles.Add(new MissileLoad { Type = ml.Type, Count = ml.Count });
        return rec;
    }

    /// <summary>
    /// Serialize a <see cref="Campaign"/> to the campaign JSON format: the same shape
    /// <see cref="LoadJson"/> parses, so a campaign file round-trips — re-resolving it and
    /// replaying the missions rebuilds the same trajectory. The missions export by their
    /// factory identity (name + seed + map), the airframes by name, the loadouts by the
    /// K2 loadout shape (missile name references), and the state explicitly (a campaign
    /// file is a state record, not a diff: every carried value is written).
    /// </summary>
    public static string ToJson(Campaign campaign)
    {
        var file = new CampaignFile { Name = campaign.Name };

        foreach (var m in campaign.Missions)
            file.Missions.Add(new CampaignMissionFile { Scenario = m.Scenario, Seed = m.Seed, Map = m.Map });

        foreach (var s in campaign.Squadrons)
        {
            var sf = new CampaignSquadronFile { Name = s.Name, Faction = s.Faction, Lost = s.Lost };
            foreach (var p in s.Aircraft)
            {
                var af = new CampaignAircraftFile
                {
                    Callsign = p.Callsign,
                    Model = p.Model.Name,
                    Fuel = p.Fuel,
                    Loadout = new LoadoutFile { GunAmmo = p.GunAmmo, Flares = p.Flares, Chaff = p.Chaff },
                    Integrity = p.Integrity,
                    Engine = p.Engine,
                    Radar = p.Radar,
                    FlightControls = p.FlightControls,
                    Pilot = p.Pilot,
                    Skill = p.Skill,
                };
                foreach (var ml in p.Missiles)
                    af.Loadout.Missiles.Add(new MissileLoadFile { Type = ml.Type.Name, Count = ml.Count });
                sf.Aircraft.Add(af);
            }
            file.Squadrons.Add(sf);
        }

        return JsonSerializer.Serialize(file, WriteOptions);
    }
}

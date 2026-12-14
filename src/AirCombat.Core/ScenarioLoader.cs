using System.Text.Json;
using System.Text.Json.Serialization;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core;

/// <summary>
/// JSON-serializable scenario definition (K2): the declarative <see cref="Scenario"/> as
/// data, in the same family as the aircraft / missile / map files (camelCase, string enums,
/// positions as <c>[x, y, z]</c> arrays). A scenario file names its airframes and missile
/// types - it does not carry them - so <see cref="ScenarioLoader.Resolve"/> binds those
/// names against the caller's roster and catalog (the core library stays location-
/// independent, exactly like the other loaders). Example:
/// <code>
/// {
///   "name": "Coastal Patrol", "era": "Modern", "seed": 20261116,
///   "squadrons": [
///     { "name": "Blue Flight", "faction": "Blue", "model": "F-16", "count": 4,
///       "skill": 0.55, "start": [8000, 8000, 6000],
///       "order": { "kind": "Engage" },
///       "loadout": { "gunAmmo": 500, "flares": 60, "chaff": 60,
///         "missiles": [ { "type": "AIM-120", "count": 6 } ] } },
///     { "name": "Red Flight", "faction": "Red", "model": "MiG-29", "count": 4,
///       "start": [32000, 32000, 6000] }
///   ],
///   "groundUnits": [
///     { "name": "Blue SAM", "faction": "Blue", "kind": "SamSite", "position": [6000, 6000] }
///   ]
/// }
/// </code>
/// <para>
/// Coverage and limits: the format carries the full unit surface (squadrons with loadout
/// overrides, orders and waypoints; ground units; ships; civilian traffic) and the battle
/// options (era, seed, map, IFF, launch/sensor gates). Two things are deliberately not
/// representable: <b>weather</b> (scenarios load and export as clear - every canonical
/// scenario is clear, and the weather presets have no stable identity to name them by) and
/// <b>order target/escort ids</b> (those reference runtime entity ids, not scenario data -
/// an order carries its kind and waypoint only).
/// </para>
/// </summary>
public sealed class ScenarioFile
{
    /// <summary>Display name of the scenario.</summary>
    public string Name { get; set; } = "Scenario";
    /// <summary>Combat era (sets the default map size when no map is named).</summary>
    public Era Era { get; set; } = Era.Modern;
    /// <summary>
    /// Optional map name (resolved by <see cref="ScenarioLoader.Resolve"/> against the
    /// caller's maps). Absent = the era-default flat map.
    /// </summary>
    public string? Map { get; set; }
    /// <summary>The RNG seed (determinism - the same seed reproduces the same battle).</summary>
    public int Seed { get; set; } = 20_261_116;
    /// <summary>Whether the battle runs the IFF / identification model (I3).</summary>
    public bool Iff { get; set; }
    /// <summary>Base launch aggressiveness (0..1; see <see cref="Scenario.LaunchRangePct"/>).</summary>
    public double LaunchRangePct { get; set; } = 1.0;
    /// <summary>Base sensor-range gate (0..1; see <see cref="Scenario.SensorRangePct"/>).</summary>
    public double SensorRangePct { get; set; } = 0.95;
    /// <summary>The squadrons to deploy (at least one).</summary>
    public List<SquadronSpecFile> Squadrons { get; set; } = new();
    /// <summary>The ground units to deploy.</summary>
    public List<GroundUnitSpecFile> GroundUnits { get; set; } = new();
    /// <summary>The ships to deploy.</summary>
    public List<ShipSpecFile> Ships { get; set; } = new();
    /// <summary>The civilian (non-combatant) traffic to deploy (I3).</summary>
    public List<CivilianSpecFile> Civilians { get; set; } = new();
}

/// <summary>JSON-serializable squadron definition (see <see cref="SquadronSpec"/>).</summary>
public sealed class SquadronSpecFile
{
    /// <summary>Squadron name (used to derive the aircraft callsigns).</summary>
    public string Name { get; set; } = "";
    /// <summary>Which side the squadron fights for.</summary>
    public Faction Faction { get; set; }
    /// <summary>The airframe type's name (resolved against the caller's roster).</summary>
    public string Model { get; set; } = "";
    /// <summary>How many aircraft to field.</summary>
    public int Count { get; set; } = 4;
    /// <summary>Pilot skill 0..1 for the squadron's aircraft.</summary>
    public double Skill { get; set; } = 0.55;
    /// <summary>Where the squadron starts, <c>[x, y, z?]</c> (meters).</summary>
    public double[] Start { get; set; } = Array.Empty<double>();
    /// <summary>The preferred combat altitude (meters); absent = the built-in default.</summary>
    public double? CombatAltitude { get; set; }
    /// <summary>The squadron's rules of engagement (I3; defaults to HostilesOnly).</summary>
    public Roe Roe { get; set; } = Roe.HostilesOnly;
    /// <summary>The initial order; absent = Hold.</summary>
    public OrderFile? Order { get; set; }
    /// <summary>The weapons loadout override; absent = the airframe's default weapons.</summary>
    public LoadoutFile? Loadout { get; set; }
}

/// <summary>JSON-serializable initial order (see <see cref="SquadronOrder"/>).</summary>
public sealed class OrderFile
{
    /// <summary>What the order is (defaults to Hold).</summary>
    public OrderKind Kind { get; set; } = OrderKind.Hold;
    /// <summary>The destination point, <c>[x, y, z?]</c> (for Move); absent = none.</summary>
    public double[]? Point { get; set; }
}

/// <summary>JSON-serializable weapons loadout (see <see cref="Loadout"/>).</summary>
public sealed class LoadoutFile
{
    /// <summary>Gun rounds remaining.</summary>
    public int GunAmmo { get; set; }
    /// <summary>Flares remaining (counter IR missiles).</summary>
    public int Flares { get; set; }
    /// <summary>Chaff remaining (counter radar missiles).</summary>
    public int Chaff { get; set; }
    /// <summary>The missiles carried (one entry per type, with its count).</summary>
    public List<MissileLoadFile> Missiles { get; set; } = new();
}

/// <summary>JSON-serializable missile entry in a loadout (type name + count).</summary>
public sealed class MissileLoadFile
{
    /// <summary>The missile type's name (resolved against the catalog).</summary>
    public string Type { get; set; } = "";
    /// <summary>How many are carried.</summary>
    public int Count { get; set; }
}

/// <summary>JSON-serializable ground-unit definition (see <see cref="GroundUnitSpec"/>).</summary>
public sealed class GroundUnitSpecFile
{
    /// <summary>Unit name.</summary>
    public string Name { get; set; } = "";
    /// <summary>Which side the unit belongs to.</summary>
    public Faction Faction { get; set; }
    /// <summary>Where to place the unit, <c>[x, y]</c> (meters).</summary>
    public double[] Position { get; set; } = Array.Empty<double>();
    /// <summary>Whether to deploy a radar or a SAM site (defaults to SamSite).</summary>
    public GroundUnitKind Kind { get; set; } = GroundUnitKind.SamSite;
    /// <summary>Radar range in m.</summary>
    public double RadarRange { get; set; } = 60_000;
    /// <summary>Antenna elevation above ground in m.</summary>
    public double Height { get; set; } = 50;
    /// <summary>Missiles loaded at deployment.</summary>
    public int Missiles { get; set; } = 8;
    /// <summary>Reload time in seconds.</summary>
    public double ReloadTime { get; set; } = 90;
    /// <summary>Maximum speed in m/s (vehicles).</summary>
    public double MaxSpeed { get; set; }
}

/// <summary>JSON-serializable ship definition (see <see cref="ShipSpec"/>).</summary>
public sealed class ShipSpecFile
{
    /// <summary>Ship name.</summary>
    public string Name { get; set; } = "";
    /// <summary>Which side the ship belongs to.</summary>
    public Faction Faction { get; set; }
    /// <summary>Where to place the ship, <c>[x, y]</c> (meters).</summary>
    public double[] Position { get; set; } = Array.Empty<double>();
    /// <summary>Heading (rad, 0 = north, clockwise).</summary>
    public double Heading { get; set; }
    /// <summary>Maximum speed in m/s.</summary>
    public double MaxSpeed { get; set; } = 15.0;
    /// <summary>Fuel capacity in kg.</summary>
    public double FuelCapacity { get; set; } = 100_000;
    /// <summary>Area-defence SAMs loaded at deployment (I2); 0 = unarmed.</summary>
    public int Missiles { get; set; }
    /// <summary>Fire-control radar range in m (the area-defence picture, I2).</summary>
    public double RadarRange { get; set; } = 70_000;
}

/// <summary>
/// JSON-serializable civilian (non-combatant) traffic definition (I3; see
/// <see cref="CivilianSpec"/>).
/// </summary>
public sealed class CivilianSpecFile
{
    /// <summary>Callsign prefix (the aircraft are "<c>Name 1</c>", "<c>Name 2</c>", ...).</summary>
    public string Name { get; set; } = "";
    /// <summary>Which side the traffic belongs to (attribution only).</summary>
    public Faction Faction { get; set; } = Faction.Blue;
    /// <summary>The airframe type's name (any model - a transport, a patrol, a private jet).</summary>
    public string Model { get; set; } = "";
    /// <summary>Where the traffic starts, <c>[x, y, z?]</c> (meters; Z = transit altitude).</summary>
    public double[] Start { get; set; } = Array.Empty<double>();
    /// <summary>The transit heading (rad; 0 = north).</summary>
    public double Heading { get; set; }
    /// <summary>The transit speed (m/s).</summary>
    public double Speed { get; set; } = 200;
    /// <summary>How many aircraft to field.</summary>
    public int Count { get; set; } = 1;
}

/// <summary>
/// Loads and saves <see cref="Scenario"/> definitions (K2 - the scenario editor's format).
/// The split mirrors the other loaders: <see cref="LoadJson"/>/<see cref="Load"/> parse and
/// structurally validate the file shape (names are still unbound), and
/// <see cref="Resolve"/> binds the airframe / missile / map names against the caller's
/// roster, catalog and maps and returns a runnable <see cref="Scenario"/>.
/// <see cref="ToJson"/> is the export side: it serializes a <see cref="Scenario"/> back to
/// the same format (the editor's "export" is a true round-trip - the same scenario JSON
/// rebuilds the same battle, fingerprint and all).
/// </summary>
public static class ScenarioLoader
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        // The format spells the enums as strings ("Modern", "Blue", "Engage"); without
        // this converter System.Text.Json only accepts the numeric enum values.
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // Omit the null-valued fields (absent map, Hold-with-no-point order, default
        // loadout, unset combat altitude): the parse side applies the documented default
        // for each, so an exported file stays clean and still round-trips exactly.
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Load a scenario file from disk (parse + structural validation).</summary>
    public static ScenarioFile Load(string path) => LoadJson(File.ReadAllText(path));

    /// <summary>
    /// Parse a scenario JSON string and structurally validate it (the file shape, the
    /// required names, the numeric ranges). Name binding (airframes, missile types, maps)
    /// happens in <see cref="Resolve"/> - this step never touches the roster. Fails with
    /// a descriptive <see cref="InvalidDataException"/> (the loaders' exception type).
    /// </summary>
    public static ScenarioFile LoadJson(string json)
    {
        ScenarioFile file;
        try
        {
            file = JsonSerializer.Deserialize<ScenarioFile>(json, ReadOptions)
                   ?? throw new InvalidDataException("Scenario JSON is empty.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"Scenario JSON is malformed: {e.Message}", e);
        }

        // A battle needs at least one squadron - a ground-only "scenario" is a mistake,
        // not a mode (X9: fail here with a descriptive error, not deep in Build).
        if (file.Squadrons.Count == 0)
            throw new InvalidDataException($"Scenario '{file.Name}': squadrons must list at least one squadron.");

        for (var i = 0; i < file.Squadrons.Count; i++)
        {
            var s = file.Squadrons[i];
            var where = $"Squadron {i} ('{(s.Name.Length > 0 ? s.Name : "?")}')";
            if (s.Name.Length == 0)
                throw new InvalidDataException($"{where}: name must be non-empty.");
            if (s.Model.Length == 0)
                throw new InvalidDataException($"{where}: model must be non-empty.");
            if (s.Start.Length < 2)
                throw new InvalidDataException($"{where}: start must have at least 2 elements (x, y).");
            if (s.Count < 1)
                throw new InvalidDataException($"{where}: count must be at least 1 (got {s.Count}).");
            if (s.Skill is < 0 or > 1)
                throw new InvalidDataException($"{where}: skill must be in [0, 1] (got {s.Skill}).");
            if (s.Order is { Point.Length: > 0 } o && o.Point.Length < 2)
                throw new InvalidDataException($"{where}: order point must have at least 2 elements (x, y).");
            ValidateLoadout(s.Loadout, $"{where} loadout");
        }

        for (var i = 0; i < file.GroundUnits.Count; i++)
        {
            var g = file.GroundUnits[i];
            var where = $"Ground unit {i} ('{(g.Name.Length > 0 ? g.Name : "?")}')";
            if (g.Name.Length == 0) throw new InvalidDataException($"{where}: name must be non-empty.");
            if (g.Position.Length < 2)
                throw new InvalidDataException($"{where}: position must have at least 2 elements (x, y).");
        }

        for (var i = 0; i < file.Ships.Count; i++)
        {
            var sh = file.Ships[i];
            var where = $"Ship {i} ('{(sh.Name.Length > 0 ? sh.Name : "?")}')";
            if (sh.Name.Length == 0) throw new InvalidDataException($"{where}: name must be non-empty.");
            if (sh.Position.Length < 2)
                throw new InvalidDataException($"{where}: position must have at least 2 elements (x, y).");
        }

        for (var i = 0; i < file.Civilians.Count; i++)
        {
            var c = file.Civilians[i];
            var where = $"Civilian {i} ('{(c.Name.Length > 0 ? c.Name : "?")}')";
            if (c.Name.Length == 0) throw new InvalidDataException($"{where}: name must be non-empty.");
            if (c.Model.Length == 0) throw new InvalidDataException($"{where}: model must be non-empty.");
            if (c.Start.Length < 2)
                throw new InvalidDataException($"{where}: start must have at least 2 elements (x, y).");
            if (c.Count < 1)
                throw new InvalidDataException($"{where}: count must be at least 1 (got {c.Count}).");
        }

        return file;
    }

    /// <summary>Structural checks on a loadout file (shared with <see cref="CampaignLoader"/>).</summary>
    internal static void ValidateLoadout(LoadoutFile? loadout, string where)
    {
        if (loadout is null) return;
        if (loadout.GunAmmo < 0 || loadout.Flares < 0 || loadout.Chaff < 0)
            throw new InvalidDataException($"{where}: gunAmmo / flares / chaff must be non-negative.");
        for (var i = 0; i < loadout.Missiles.Count; i++)
        {
            var m = loadout.Missiles[i];
            if (m.Type.Length == 0)
                throw new InvalidDataException($"{where}: missile {i} type must be non-empty.");
            if (m.Count < 0)
                throw new InvalidDataException($"{where}: missile '{m.Type}' count must be non-negative (got {m.Count}).");
        }
    }

    /// <summary>
    /// Bind a parsed scenario file against the caller's rosters and maps, and return the
    /// runnable <see cref="Scenario"/>. The airframe names resolve against <paramref name="aircraft"/>,
    /// the loadout missile types against <paramref name="missiles"/>, and the map name
    /// (when the file names one) against <paramref name="maps"/> - each failure is a
    /// descriptive <see cref="InvalidDataException"/>. The resolved scenario carries the
    /// file's era, seed, IFF flag and launch/sensor gates; its weather is clear (the
    /// format does not carry weather - see <see cref="ScenarioFile"/>).
    /// </summary>
    public static Scenario Resolve(ScenarioFile file,
        IReadOnlyDictionary<string, AircraftModel> aircraft,
        MissileCatalog missiles,
        IReadOnlyDictionary<string, BattleArea>? maps = null)
    {
        var squadrons = new List<SquadronSpec>(file.Squadrons.Count);
        foreach (var s in file.Squadrons)
        {
            var model = FindAircraft(aircraft, s.Model, $"Squadron '{s.Name}'");
            squadrons.Add(new SquadronSpec
            {
                Name = s.Name,
                Faction = s.Faction,
                Model = model,
                Loadout = ResolveLoadout(s.Loadout, missiles, $"Squadron '{s.Name}'"),
                Start = ToVec3(s.Start),
                Order = new SquadronOrder
                {
                    Kind = s.Order?.Kind ?? OrderKind.Hold,
                    Point = s.Order?.Point is { } p ? ToVec3(p) : null,
                },
                Skill = s.Skill,
                Count = s.Count,
                CombatAltitude = s.CombatAltitude,
                Roe = s.Roe,
            });
        }

        var ground = new List<GroundUnitSpec>(file.GroundUnits.Count);
        foreach (var g in file.GroundUnits)
            ground.Add(new GroundUnitSpec
            {
                Name = g.Name,
                Faction = g.Faction,
                Position = ToVec3(g.Position),
                Kind = g.Kind,
                RadarRange = g.RadarRange,
                Height = g.Height,
                Missiles = g.Missiles,
                ReloadTime = g.ReloadTime,
                MaxSpeed = g.MaxSpeed,
            });

        var ships = new List<ShipSpec>(file.Ships.Count);
        foreach (var sh in file.Ships)
            ships.Add(new ShipSpec
            {
                Name = sh.Name,
                Faction = sh.Faction,
                Position = ToVec3(sh.Position),
                Heading = sh.Heading,
                MaxSpeed = sh.MaxSpeed,
                FuelCapacity = sh.FuelCapacity,
                Missiles = sh.Missiles,
                RadarRange = sh.RadarRange,
            });

        var civilians = new List<CivilianSpec>(file.Civilians.Count);
        foreach (var c in file.Civilians)
            civilians.Add(new CivilianSpec
            {
                Name = c.Name,
                Faction = c.Faction,
                Model = FindAircraft(aircraft, c.Model, $"Civilian '{c.Name}'"),
                Start = ToVec3(c.Start),
                Heading = c.Heading,
                Speed = c.Speed,
                Count = c.Count,
            });

        BattleArea? area = null;
        if (file.Map is { } mapName)
        {
            if (maps is null || !maps.TryGetValue(mapName, out area))
                throw new InvalidDataException(
                    $"Scenario '{file.Name}': unknown map '{mapName}' (the caller's map roster does not carry it).");
        }

        return new Scenario
        {
            Name = file.Name,
            Era = file.Era,
            Area = area,
            Squadrons = squadrons,
            GroundUnits = ground,
            Ships = ships,
            Civilians = civilians,
            Seed = file.Seed,
            MissileCatalog = missiles,
            LaunchRangePct = file.LaunchRangePct,
            SensorRangePct = file.SensorRangePct,
            Iff = file.Iff,
        };
    }

    /// <summary>
    /// Serialize a <see cref="Scenario"/> to the scenario JSON format (the editor's export):
    /// the same shape <see cref="LoadJson"/> parses, so an exported file round-trips -
    /// re-resolving it rebuilds the same battle. The airframes export by name
    /// (<see cref="AircraftModel.Name"/>), the map (when the scenario carries an explicit
    /// area) by its name, and the orders by kind + waypoint. Weather is not representable
    /// (the format loads and exports clear - see <see cref="ScenarioFile"/>); neither are
    /// the order target/escort ids (runtime entity ids, not scenario data).
    /// </summary>
    public static string ToJson(Scenario scenario)
    {
        var file = new ScenarioFile
        {
            Name = scenario.Name,
            Era = scenario.Era,
            Map = scenario.Area?.Name,
            Seed = scenario.Seed,
            Iff = scenario.Iff,
            LaunchRangePct = scenario.LaunchRangePct,
            SensorRangePct = scenario.SensorRangePct,
        };

        foreach (var s in scenario.Squadrons)
        {
            var f = new SquadronSpecFile
            {
                Name = s.Name,
                Faction = s.Faction,
                Model = s.Model.Name,
                Count = s.Count,
                Skill = s.Skill,
                Start = FromVec3(s.Start),
                CombatAltitude = s.CombatAltitude,
                Roe = s.Roe,
            };

            var order = s.Order;
            if (order.Kind != OrderKind.Hold || order.Point is not null)
                f.Order = new OrderFile
                {
                    Kind = order.Kind,
                    Point = order.Point is { } p ? FromVec3(p) : null,
                };

            if (s.Loadout is { } lo)
            {
                f.Loadout = new LoadoutFile { GunAmmo = lo.GunAmmo, Flares = lo.Flares, Chaff = lo.Chaff };
                foreach (var ml in lo.Missiles)
                    f.Loadout.Missiles.Add(new MissileLoadFile { Type = ml.Type.Name, Count = ml.Count });
            }

            file.Squadrons.Add(f);
        }

        foreach (var g in scenario.GroundUnits)
            file.GroundUnits.Add(new GroundUnitSpecFile
            {
                Name = g.Name,
                Faction = g.Faction,
                Position = FromVec3(g.Position),
                Kind = g.Kind,
                RadarRange = g.RadarRange,
                Height = g.Height,
                Missiles = g.Missiles,
                ReloadTime = g.ReloadTime,
                MaxSpeed = g.MaxSpeed,
            });

        foreach (var sh in scenario.Ships)
            file.Ships.Add(new ShipSpecFile
            {
                Name = sh.Name,
                Faction = sh.Faction,
                Position = FromVec3(sh.Position),
                Heading = sh.Heading,
                MaxSpeed = sh.MaxSpeed,
                FuelCapacity = sh.FuelCapacity,
                Missiles = sh.Missiles,
                RadarRange = sh.RadarRange,
            });

        foreach (var c in scenario.Civilians)
            file.Civilians.Add(new CivilianSpecFile
            {
                Name = c.Name,
                Faction = c.Faction,
                Model = c.Model.Name,
                Start = FromVec3(c.Start),
                Heading = c.Heading,
                Speed = c.Speed,
                Count = c.Count,
            });

        return JsonSerializer.Serialize(file, WriteOptions);
    }

    /// <summary>
    /// Resolve an airframe name against the roster (exact key first, then a
    /// case-insensitive fallback - hand-written files are forgiving about case). A miss is
    /// a descriptive error naming the squadron/civilian and the unknown airframe.
    /// Shared with <see cref="CampaignLoader"/> (internal - same assembly, same format).
    /// </summary>
    internal static AircraftModel FindAircraft(IReadOnlyDictionary<string, AircraftModel> roster, string name, string where)
    {
        if (roster.TryGetValue(name, out var model)) return model;
        foreach (var kv in roster)
            if (string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase))
                return kv.Value;
        throw new InvalidDataException($"{where}: unknown airframe '{name}'.");
    }

    /// <summary>Bind a loadout file against the missile catalog (shared with <see cref="CampaignLoader"/>).</summary>
    internal static Loadout? ResolveLoadout(LoadoutFile? f, MissileCatalog missiles, string where)
    {
        if (f is null) return null;
        var lo = new Loadout(f.GunAmmo, f.Flares, f.Chaff);
        foreach (var m in f.Missiles)
        {
            var type = missiles.Find(m.Type)
                       ?? throw new InvalidDataException($"{where}: unknown missile type '{m.Type}'.");
            lo.WithMissile(type, m.Count);
        }
        return lo;
    }

    private static Vec3 ToVec3(double[] a) =>
        new(a[0], a[1], a.Length > 2 ? a[2] : 0);

    private static double[] FromVec3(Vec3 v) => new[] { v.X, v.Y, v.Z };
}

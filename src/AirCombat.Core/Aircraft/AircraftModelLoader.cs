using System.Text.Json;

namespace AirCombat.Core.Air;

/// <summary>
/// JSON-serializable aircraft definition. Lets new plane types be added as data files
/// without recompiling — the same data-driven approach as maps. Example:
/// <code>
/// {
///   "name": "Fencer", "mass": 9500, "wingArea": 42, "cd0": 0.02, "kInduced": 0.10,
///   "clAlpha": 6.0, "stallAoA": 0.35,
///   "maxThrust": 115000, "militaryThrust": 70000, "maxG": 8, "maxSpeed": 590,
///   "stallSpeed": 130, "fuelCapacity": 3200, "fuelBurn": 0.85, "fuelReserve": 400,
///   "maxAltitude": 16000, "radarRange": 45000, "visualRange": 6000,
///   "rcs": 0.05, "jammerRange": 35000, "hasDataLink": true
/// }
/// </code>
/// </summary>
public sealed class AircraftModelFile
{
    public string Name { get; set; } = "Aircraft";
    public double Mass { get; set; }
    public double WingArea { get; set; }
    public double Cd0 { get; set; }
    public double KInduced { get; set; }
    public double ClAlpha { get; set; } = 6.0;
    public double StallAoA { get; set; } = 0.35;
    public double MaxThrust { get; set; }
    public double MilitaryThrust { get; set; }
    public double MaxG { get; set; }
    public double MaxSpeed { get; set; }
    public double StallSpeed { get; set; }
    public double FuelCapacity { get; set; }
    public double FuelBurn { get; set; }
    public double FuelReserve { get; set; }
    public double MaxAltitude { get; set; }
    public double RadarRange { get; set; }
    public double VisualRange { get; set; }
    public double Rcs { get; set; } = 1.0;
    public double JammerRange { get; set; }
    public bool HasDataLink { get; set; }

    public AircraftModel ToModel() => new()
    {
        Name = Name,
        Mass = Mass,
        WingArea = WingArea,
        Cd0 = Cd0,
        KInduced = KInduced,
        ClAlpha = ClAlpha,
        StallAoA = StallAoA,
        MaxThrust = MaxThrust,
        MilitaryThrust = MilitaryThrust,
        MaxG = MaxG,
        MaxSpeed = MaxSpeed,
        StallSpeed = StallSpeed,
        FuelCapacity = FuelCapacity,
        FuelBurn = FuelBurn,
        FuelReserve = FuelReserve,
        MaxAltitude = MaxAltitude,
        RadarRange = RadarRange,
        VisualRange = VisualRange,
        Rcs = Rcs,
        JammerRange = JammerRange,
        HasDataLink = HasDataLink,
    };
}

/// <summary>Loads <see cref="AircraftModel"/> definitions from JSON files.</summary>
public static class AircraftModelLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>Load a single aircraft model from a JSON file.</summary>
    public static AircraftModel Load(string path) => LoadJson(File.ReadAllText(path));

    /// <summary>Load a single aircraft model from a JSON string.</summary>
    public static AircraftModel LoadJson(string json) =>
        JsonSerializer.Deserialize<AircraftModelFile>(json, Options)?.ToModel()
        ?? throw new InvalidDataException("Aircraft model JSON is empty.");

    /// <summary>
    /// Load a roster (JSON array) of aircraft models, keyed by name.
    /// </summary>
    public static IReadOnlyDictionary<string, AircraftModel> LoadRoster(string path)
    {
        var files = JsonSerializer.Deserialize<List<AircraftModelFile>>(File.ReadAllText(path), Options)
                    ?? new List<AircraftModelFile>();
        var dict = new Dictionary<string, AircraftModel>();
        foreach (var f in files) dict[f.Name] = f.ToModel();
        return dict;
    }

    /// <summary>
    /// Load every <c>*.json</c> aircraft file in a directory, keyed by the model's name.
    /// The eight shipped aircraft are single-object files (not one array), so this is the
    /// way to build a roster from the <c>data/aircraft</c> directory (see
    /// <see cref="Scenarios.ModernBattle"/>).
    /// </summary>
    public static IReadOnlyDictionary<string, AircraftModel> LoadDirectory(string directory)
    {
        var roster = new Dictionary<string, AircraftModel>();
        foreach (var path in Directory.GetFiles(directory, "*.json"))
        {
            var model = Load(path);
            roster[model.Name] = model;
        }
        return roster;
    }
}

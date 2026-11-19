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
///   "rcs": 0.05, "jammerRange": 35000, "hasDataLink": true,
///   "gunAmmo": 600, "irMissiles": 4, "sarhMissiles": 2, "arhMissiles": 2
/// }
/// </code>
/// </summary>
public sealed class AircraftModelFile
{
    /// <summary>Display name of the airframe.</summary>
    public string Name { get; set; } = "Aircraft";
    /// <summary>Mass in kg (airframe + crew + average fuel).</summary>
    public double Mass { get; set; }
    /// <summary>Wing reference area in m².</summary>
    public double WingArea { get; set; }
    /// <summary>Parasitic drag coefficient (Cd0).</summary>
    public double Cd0 { get; set; }
    /// <summary>Induced drag factor (k). Drag = q·S·(Cd0 + k·n²).</summary>
    public double KInduced { get; set; }
    /// <summary>Lift-curve slope per radian in the linear region.</summary>
    public double ClAlpha { get; set; } = 6.0;
    /// <summary>Stall angle of attack (rad).</summary>
    public double StallAoA { get; set; } = 0.35;
    /// <summary>Max thrust in N (afterburner, sea level).</summary>
    public double MaxThrust { get; set; }
    /// <summary>Military (dry) thrust in N, sea level.</summary>
    public double MilitaryThrust { get; set; }
    /// <summary>Sustained max load factor (g).</summary>
    public double MaxG { get; set; }
    /// <summary>Max airspeed in m/s (drag-divergence cap).</summary>
    public double MaxSpeed { get; set; }
    /// <summary>Stall speed in m/s.</summary>
    public double StallSpeed { get; set; }
    /// <summary>Fuel capacity in kg.</summary>
    public double FuelCapacity { get; set; }
    /// <summary>Fuel burn in kg/s at full throttle, sea level.</summary>
    public double FuelBurn { get; set; }
    /// <summary>Below this fuel (kg) the pilot declares emergency and heads home.</summary>
    public double FuelReserve { get; set; }
    /// <summary>Max service ceiling in m.</summary>
    public double MaxAltitude { get; set; }
    /// <summary>Radar detection range in m (for a conventional, non-stealth target).</summary>
    public double RadarRange { get; set; }
    /// <summary>Visual detection range in m.</summary>
    public double VisualRange { get; set; }
    /// <summary>Relative radar cross-section (1.0 = conventional).</summary>
    public double Rcs { get; set; } = 1.0;
    /// <summary>Effective range of the ECM jammer in m (0 = no jammer).</summary>
    public double JammerRange { get; set; }
    /// <summary>Whether this airframe has a tactical data link.</summary>
    public bool HasDataLink { get; set; }
    /// <summary>Default gun rounds carried.</summary>
    public int GunAmmo { get; set; }
    /// <summary>Default IR (Fox 1) air-to-air missiles carried.</summary>
    public int IrMissiles { get; set; }
    /// <summary>Default SARH (Fox 2) air-to-air missiles carried.</summary>
    public int SarhMissiles { get; set; }
    /// <summary>Default ARH (Fox 3) air-to-air missiles carried.</summary>
    public int ArhMissiles { get; set; }
    /// <summary>Default flares carried (counter IR missiles).</summary>
    public int Flares { get; set; } = 200;
    /// <summary>Default chaff carried (counter radar missiles).</summary>
    public int Chaff { get; set; } = 200;

    /// <summary>Convert this JSON file into a runtime <see cref="AircraftModel"/>.</summary>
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
        GunAmmo = GunAmmo,
        IrMissiles = IrMissiles,
        SarhMissiles = SarhMissiles,
        ArhMissiles = ArhMissiles,
        Flares = Flares,
        Chaff = Chaff,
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
    /// The shipped aircraft are single-object files (not one array), so this is the way to
    /// build a roster from the <c>data/aircraft</c> directory (see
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

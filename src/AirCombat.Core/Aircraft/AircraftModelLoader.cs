using System.Text.Json;
using AirCombat.Core.EW;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Air;

/// <summary>
/// JSON-serializable aircraft definition. Lets new plane types be added as data files
/// without recompiling - the same data-driven approach as maps. Example:
/// <code>
/// {
///   "name": "Fencer", "mass": 9500, "wingArea": 42, "length": 15, "wingspan": 11, "height": 4,
///   "cd0": 0.02, "kInduced": 0.10, "role": "fighter",
///   "clAlpha": 6.0, "stallAoA": 0.35,
///   "maxThrust": 115000, "militaryThrust": 70000, "maxG": 8, "maxSpeed": 590,
///   "stallSpeed": 130, "fuelCapacity": 3200, "tsfc": 0.43, "fuelReserve": 400,
///   "maxAltitude": 16000, "radarRange": 45000, "visualRange": 6000, "irstRange": 0,
///   "rcs": 0.05, "rcsFront": 0.01, "rcsSide": 0.05, "rcsRear": 0.04,
///   "jammerRange": 35000, "jammerPower": 3000, "hasDataLink": true, "stealth": false,
///   "gunAmmo": 600,
///   "gunCaliber": 20, "roundsPerMinute": 6000, "muzzleVelocity": 1020, "burstMass": 0.13, "gunMounting": "nose",
///   "missiles": [ { "name": "IR", "count": 4 }, { "name": "SARH", "count": 2 }, { "name": "ARH", "count": 2 } ]
/// }
/// </code>
/// </summary>
public sealed class AircraftModelFile
{
    /// <summary>Display name of the airframe.</summary>
    public string Name { get; set; } = "Aircraft";
    /// <summary>Mass in kg (airframe + crew + average fuel).</summary>
    public double Mass { get; set; }
    /// <summary>Wing reference area in m^2.</summary>
    public double WingArea { get; set; }
    /// <summary>Overall nose-to-tail length in m; all three envelope dimensions are declared together.</summary>
    public double Length { get; set; }
    /// <summary>Tip-to-tip wingspan in m; all three envelope dimensions are declared together.</summary>
    public double Wingspan { get; set; }
    /// <summary>Overall vertical height in m; all three envelope dimensions are declared together.</summary>
    public double Height { get; set; }
    /// <summary>Parasitic drag coefficient (Cd0).</summary>
    public double Cd0 { get; set; }
    /// <summary>Induced drag factor (k). Drag = q*S*(Cd0 + k*n^2).</summary>
    public double KInduced { get; set; }
    /// <summary>Lift-curve slope per radian in the linear region.</summary>
    public double ClAlpha { get; set; } = 6.0;
    /// <summary>Stall angle of attack (rad).</summary>
    public double StallAoA { get; set; } = 0.35;
    /// <summary>Max thrust in N (afterburner, sea level).</summary>
    public double MaxThrust { get; set; }
    /// <summary>Military (dry) thrust in N, sea level.</summary>
    public double MilitaryThrust { get; set; }
    /// <summary>Whether this airframe is propeller-driven (true) or a jet (false, the default).</summary>
    public bool Propeller { get; set; }
    /// <summary>Rated shaft power in kW (propeller aircraft only; 0 for jets).</summary>
    public double PropPower { get; set; }
    /// <summary>Critical Mach number (the start of the wave-drag rise; 0.8 = generic jet).</summary>
    public double CriticalMach { get; set; } = 0.8;
    /// <summary>Sustained max load factor (g).</summary>
    public double MaxG { get; set; }
    /// <summary>Max airspeed in m/s (drag-divergence cap).</summary>
    public double MaxSpeed { get; set; }
    /// <summary>Stall speed in m/s.</summary>
    public double StallSpeed { get; set; }
    /// <summary>Fuel capacity in kg.</summary>
    public double FuelCapacity { get; set; }
    /// <summary>Thrust-specific fuel consumption (G3): kg per kgf*h for a jet, kg per kW*h for a propeller. Must be positive.</summary>
    public double Tsfc { get; set; }
    /// <summary>Below this fuel (kg) the pilot declares emergency and heads home.</summary>
    public double FuelReserve { get; set; }
    /// <summary>Max service ceiling in m.</summary>
    public double MaxAltitude { get; set; }
    /// <summary>Radar detection range in m (for a conventional, non-stealth target).</summary>
    public double RadarRange { get; set; }
    /// <summary>Visual detection range in m.</summary>
    public double VisualRange { get; set; }
    /// <summary>Infrared search (IRST) range in m (0 = no IRST fitted).</summary>
    public double IrstRange { get; set; }
    /// <summary>Relative radar cross-section (1.0 = conventional). The fallback for any aspect value that is not set.</summary>
    public double Rcs { get; set; } = 1.0;
    /// <summary>Relative RCS from the front (0 = not set; falls back to <see cref="Rcs"/>).</summary>
    public double RcsFront { get; set; }
    /// <summary>Relative RCS from the side (0 = not set; falls back to <see cref="Rcs"/>).</summary>
    public double RcsSide { get; set; }
    /// <summary>Relative RCS from the rear (0 = not set; falls back to <see cref="Rcs"/>).</summary>
    public double RcsRear { get; set; }
    /// <summary>Effective range of the ECM jammer in m (0 = no jammer).</summary>
    public double JammerRange { get; set; }
    /// <summary>
    /// Radiated power of the ECM jammer in watts (T3.2(a)). Unset (0) with a jammer
    /// declared falls back to the standard airborne noise jammer; without a jammer it
    /// stays 0 whatever the field says.
    /// </summary>
    public double JammerPower { get; set; }
    /// <summary>Whether this airframe has a tactical data link.</summary>
    public bool HasDataLink { get; set; }
    /// <summary>Whether this airframe is a true-stealth design (emission control: radar off except in attack).</summary>
    public bool Stealth { get; set; }
    /// <summary>Default gun rounds carried.</summary>
    public int GunAmmo { get; set; }
    /// <summary>
    /// Gun caliber in mm - the largest caliber in the installation (0 = no gun spec; the
    /// four gun fields are all-or-nothing, see <see cref="ToModel"/>).
    /// </summary>
    public double GunCaliber { get; set; }
    /// <summary>The gun's cyclic rate in rounds per minute, all barrels combined (0 = no gun spec).</summary>
    public double RoundsPerMinute { get; set; }
    /// <summary>Muzzle velocity in m/s of the representative (average) round (0 = no gun spec).</summary>
    public double MuzzleVelocity { get; set; }
    /// <summary>Mass in kg of the representative (average) round (0 = no gun spec).</summary>
    public double BurstMass { get; set; }
    /// <summary>Where the gun is mounted: "nose" (the default) or "wing".</summary>
    public string? GunMounting { get; set; }
    /// <summary>The missiles carried by default (name references, resolved against the battle's catalog).</summary>
    public List<MissileLoadSpec> Missiles { get; set; } = new();
    /// <summary>Default flares carried (counter IR missiles).</summary>
    public int Flares { get; set; } = 200;
    /// <summary>Default chaff carried (counter radar missiles).</summary>
    public int Chaff { get; set; } = 200;
    /// <summary>The operational role (K1): "fighter" (the default), "aew", or "tanker".</summary>
    public string? Role { get; set; }

    /// <summary>
    /// Convert this JSON file into a runtime <see cref="AircraftModel"/>, validating the
    /// values first. Non-positive mass / wing area / thrust / speed are rejected (they would
    /// produce a non-physical airframe that the flight model would drive to a stall or a
    /// divide-by-zero); a stall speed at or above the max speed, or a zero ceiling, is
    /// suspicious but loadable, so it is reported as a warning instead.
    ///
    /// <para>T3.4(e): every remaining magnitude is checked too - a zero keeps its
    /// documented meaning (no radar / no jammer / no IRST / no gun / no countermeasures),
    /// but a *negative* value is rejected: the flight model would otherwise happily
    /// integrate it (negative drag accelerates the jet, negative fuel burns backward, a
    /// negative ceiling traps it at the ground). The gate is at the loader, so the sim
    /// never sees unphysical data.</para>
    ///
    /// <para>T4.2b: the gun spec (<c>gunCaliber</c>, <c>roundsPerMinute</c>,
    /// <c>muzzleVelocity</c>, <c>burstMass</c>) is all-or-nothing - a zero keeps its
    /// documented meaning (no spec: the airframe fights with the generic gun), but a
    /// *partial* spec (some of the four set) is rejected: it would silently mix one
    /// gun's rate with another gun's round. A complete spec is range-checked against the
    /// plausibility band of a real aircraft cannon (5-40 mm, 100-10 000 rpm,
    /// 400-1500 m/s, 5 g-0.5 kg); <c>gunMounting</c> must be "nose" or "wing".</para>
    /// </summary>
    public AircraftModel ToModel()
    {
        // Hard rejects: these would make the airframe non-functional (a zero mass divides
        // the flight model; a zero thrust/speed can never fly). Fail loudly, like the
        // missile loader's missing-guidance-limit check.
        if (Mass <= 0)
            throw new InvalidDataException($"Aircraft '{Name}': mass must be positive (got {Mass}).");
        if (WingArea <= 0)
            throw new InvalidDataException($"Aircraft '{Name}': wingArea must be positive (got {WingArea}).");
        // The terminal geometry has a deliberate legacy mode: all three dimensions are
        // zero means a center-point target. A physical envelope must declare the complete
        // triple; a partial or negative triple would silently change the hit geometry.
        if (Length < 0 || Wingspan < 0 || Height < 0)
            throw new InvalidDataException($"Aircraft '{Name}': length/wingspan/height must be non-negative.");
        var dimensionCount = (Length != 0 ? 1 : 0) + (Wingspan != 0 ? 1 : 0) + (Height != 0 ? 1 : 0);
        if (dimensionCount is > 0 and < 3)
            throw new InvalidDataException($"Aircraft '{Name}': declare length, wingspan, and height together (or all three zero for the legacy point target).");
        if (MaxThrust <= 0)
            throw new InvalidDataException($"Aircraft '{Name}': maxThrust must be positive (got {MaxThrust}).");
        if (MaxSpeed <= 0)
            throw new InvalidDataException($"Aircraft '{Name}': maxSpeed must be positive (got {MaxSpeed}).");
        // T4.2a: the propeller branch is constant-power (T = P*η/v); without a power figure
        // it would be a zero-thrust airframe that can never fly, so reject.
        if (Propeller && PropPower <= 0)
            throw new InvalidDataException($"Aircraft '{Name}': a propeller aircraft must declare propPower in kW (got {PropPower}).");
        if (CriticalMach is < 0.3 or > 1.2)
            throw new InvalidDataException($"Aircraft '{Name}': criticalMach must be in [0.3, 1.2] (got {CriticalMach}).");

        // T3.4(e): the remaining non-physical values (0 = "none" is allowed, negative is not).
        if (Cd0 < 0)
            throw new InvalidDataException($"Aircraft '{Name}': cd0 must be non-negative (got {Cd0}).");
        if (KInduced < 0)
            throw new InvalidDataException($"Aircraft '{Name}': kInduced must be non-negative (got {KInduced}).");
        if (ClAlpha < 0)
            throw new InvalidDataException($"Aircraft '{Name}': clAlpha must be non-negative (got {ClAlpha}).");
        if (StallAoA < 0)
            throw new InvalidDataException($"Aircraft '{Name}': stallAoA must be non-negative (got {StallAoA}).");
        if (MilitaryThrust < 0)
            throw new InvalidDataException($"Aircraft '{Name}': militaryThrust must be non-negative (got {MilitaryThrust}).");
        if (MaxG < 0)
            throw new InvalidDataException($"Aircraft '{Name}': maxG must be non-negative (got {MaxG}).");
        if (StallSpeed < 0)
            throw new InvalidDataException($"Aircraft '{Name}': stallSpeed must be non-negative (got {StallSpeed}).");
        if (FuelCapacity < 0)
            throw new InvalidDataException($"Aircraft '{Name}': fuelCapacity must be non-negative (got {FuelCapacity}).");
        // G3: tsfc replaces the flat fuelBurn rate - the fuel flow follows the thrust the
        // engine produces. Zero would field an airframe that burns no fuel at all (a schema
        // drift dropping the field, or a copy-paste of the old flat rate's zero edge), so
        // it is a hard reject like the functional fields above, not a silent 0.
        if (Tsfc <= 0)
            throw new InvalidDataException($"Aircraft '{Name}': tsfc must be positive (got {Tsfc}).");
        if (FuelReserve < 0)
            throw new InvalidDataException($"Aircraft '{Name}': fuelReserve must be non-negative (got {FuelReserve}).");
        if (MaxAltitude < 0)
            throw new InvalidDataException($"Aircraft '{Name}': maxAltitude must be non-negative (got {MaxAltitude}).");
        if (RadarRange < 0)
            throw new InvalidDataException($"Aircraft '{Name}': radarRange must be non-negative (got {RadarRange}).");
        if (VisualRange < 0)
            throw new InvalidDataException($"Aircraft '{Name}': visualRange must be non-negative (got {VisualRange}).");
        if (IrstRange < 0)
            throw new InvalidDataException($"Aircraft '{Name}': irstRange must be non-negative (got {IrstRange}).");
        if (Rcs < 0)
            throw new InvalidDataException($"Aircraft '{Name}': rcs must be non-negative (got {Rcs}).");
        if (RcsFront < 0)
            throw new InvalidDataException($"Aircraft '{Name}': rcsFront must be non-negative (got {RcsFront}).");
        if (RcsSide < 0)
            throw new InvalidDataException($"Aircraft '{Name}': rcsSide must be non-negative (got {RcsSide}).");
        if (RcsRear < 0)
            throw new InvalidDataException($"Aircraft '{Name}': rcsRear must be non-negative (got {RcsRear}).");
        if (JammerRange < 0)
            throw new InvalidDataException($"Aircraft '{Name}': jammerRange must be non-negative (got {JammerRange}).");
        if (JammerPower < 0)
            throw new InvalidDataException($"Aircraft '{Name}': jammerPower must be non-negative (got {JammerPower}).");
        if (GunAmmo < 0)
            throw new InvalidDataException($"Aircraft '{Name}': gunAmmo must be non-negative (got {GunAmmo}).");
        // T4.2b: the gun spec is all-or-nothing. A zero keeps its documented meaning
        // (no spec: the generic gun), but a *partial* spec is a data error - it would
        // silently mix one gun's rate with another gun's round. "Set" means non-zero, so
        // a negative value counts as set and is caught by the range checks below.
        var setCount = (GunCaliber != 0 ? 1 : 0) + (RoundsPerMinute != 0 ? 1 : 0)
                     + (MuzzleVelocity != 0 ? 1 : 0) + (BurstMass != 0 ? 1 : 0);
        if (setCount is > 0 and < 4)
            throw new InvalidDataException($"Aircraft '{Name}': the gun spec must be complete — set all of gunCaliber/roundsPerMinute/muzzleVelocity/burstMass (got {setCount} of 4).");
        if (GunCaliber < 0)
            throw new InvalidDataException($"Aircraft '{Name}': gunCaliber must be non-negative (got {GunCaliber}).");
        if (RoundsPerMinute < 0)
            throw new InvalidDataException($"Aircraft '{Name}': roundsPerMinute must be non-negative (got {RoundsPerMinute}).");
        if (MuzzleVelocity < 0)
            throw new InvalidDataException($"Aircraft '{Name}': muzzleVelocity must be non-negative (got {MuzzleVelocity}).");
        if (BurstMass < 0)
            throw new InvalidDataException($"Aircraft '{Name}': burstMass must be non-negative (got {BurstMass}).");
        if (RoundsPerMinute > 0)
        {
            // Plausibility band of a real aircraft cannon (the fleet spans 7.7-37 mm,
            // 600-7200 rpm, 715-1100 m/s, 13.5 g-250 g): a value outside it is a data
            // error, not a real gun.
            if (GunCaliber is < 5 or > 40)
                throw new InvalidDataException($"Aircraft '{Name}': gunCaliber must be in [5, 40] mm (got {GunCaliber}).");
            if (RoundsPerMinute is < 100 or > 10_000)
                throw new InvalidDataException($"Aircraft '{Name}': roundsPerMinute must be in [100, 10000] (got {RoundsPerMinute}).");
            if (MuzzleVelocity is < 400 or > 1500)
                throw new InvalidDataException($"Aircraft '{Name}': muzzleVelocity must be in [400, 1500] m/s (got {MuzzleVelocity}).");
            if (BurstMass is < 0.005 or > 0.5)
                throw new InvalidDataException($"Aircraft '{Name}': burstMass must be in [0.005, 0.5] kg (got {BurstMass}).");
        }
        var mounting = ParseGunMounting(Name, GunMounting);
        if (Flares < 0)
            throw new InvalidDataException($"Aircraft '{Name}': flares must be non-negative (got {Flares}).");
        if (Chaff < 0)
            throw new InvalidDataException($"Aircraft '{Name}': chaff must be non-negative (got {Chaff}).");
        foreach (var m in Missiles)
        {
            if (string.IsNullOrEmpty(m.Name))
                throw new InvalidDataException($"Aircraft '{Name}': a missile entry has no name.");
            if (m.Count < 0)
                throw new InvalidDataException($"Aircraft '{Name}': missile '{m.Name}' count must be non-negative (got {m.Count}).");
        }

        // Soft warnings: loadable, but a data error is likely.
        if (StallSpeed >= MaxSpeed)
            AircraftModelLoader.Warning($"Aircraft '{Name}': stall speed ({StallSpeed} m/s) is not below max speed ({MaxSpeed} m/s).");
        if (MaxAltitude == 0)
            AircraftModelLoader.Warning($"Aircraft '{Name}': max altitude is zero.");
        if (MilitaryThrust > MaxThrust)
            AircraftModelLoader.Warning($"Aircraft '{Name}': military thrust ({MilitaryThrust} N) exceeds max thrust ({MaxThrust} N).");
        if (!Propeller && PropPower > 0)
            AircraftModelLoader.Warning($"Aircraft '{Name}': propPower is set on a jet ({PropPower} kW); the jet branch ignores it.");
        // T4.2a: for a propeller, maxThrust should be the peak of the constant-power curve
        // (P*η/design speed). A big mismatch means the cap and the power figure disagree,
        // which silently reshapes the whole speed envelope.
        if (Propeller && MaxSpeed > 0)
        {
            var expected = PropPower * 1000.0 * FlightModel.PropellerEfficiency / MaxSpeed;
            var rel = Math.Abs(MaxThrust - expected) / expected;
            if (rel > 0.25)
                AircraftModelLoader.Warning($"Aircraft '{Name}': maxThrust ({MaxThrust:0} N) differs by {rel * 100:0}% from the constant-power peak P·η/v = {expected:0} N (propPower = {PropPower} kW, maxSpeed = {MaxSpeed} m/s).");
        }

        return new()
        {
            Name = Name,
            Mass = Mass,
            WingArea = WingArea,
            Length = Length,
            Wingspan = Wingspan,
            Height = Height,
            Cd0 = Cd0,
            KInduced = KInduced,
            ClAlpha = ClAlpha,
            StallAoA = StallAoA,
            MaxThrust = MaxThrust,
            MilitaryThrust = MilitaryThrust,
            Propeller = Propeller,
            PropPower = PropPower,
            CriticalMach = CriticalMach,
            MaxG = MaxG,
            MaxSpeed = MaxSpeed,
            StallSpeed = StallSpeed,
            FuelCapacity = FuelCapacity,
            Tsfc = Tsfc,
            FuelReserve = FuelReserve,
            MaxAltitude = MaxAltitude,
            RadarRange = RadarRange,
            VisualRange = VisualRange,
            // 0 is a meaningful value (no IRST fitted), so no fallback is needed.
            IrstRange = IrstRange,
            Rcs = Rcs,
            // Unset aspect values fall back to the nominal scalar, so a file that only
            // declares "rcs" (every pre-T2.3 file) keeps exactly its old behavior: the
            // same RCS from every aspect.
            RcsFront = RcsFront > 0 ? RcsFront : Rcs,
            RcsSide = RcsSide > 0 ? RcsSide : Rcs,
            RcsRear = RcsRear > 0 ? RcsRear : Rcs,
            JammerRange = JammerRange,
            // An airframe with no jammer range has no jammer power either (whatever the
            // field says); with a jammer declared, an unset power falls back to the
            // standard airborne noise jammer, so pre-T3.2 files keep jamming.
            JammerPower = JammerRange > 0 ? (JammerPower > 0 ? JammerPower : JammingPhysics.StandardPower) : 0.0,
            HasDataLink = HasDataLink,
            Stealth = Stealth,
            GunAmmo = GunAmmo,
            GunCaliber = GunCaliber,
            RoundsPerMinute = RoundsPerMinute,
            MuzzleVelocity = MuzzleVelocity,
            BurstMass = BurstMass,
            GunMounting = mounting,
            Missiles = new List<MissileLoadSpec>(Missiles),
            Flares = Flares,
            Chaff = Chaff,
            Role = ParseRole(Name, Role),
        };
    }

    /// <summary>
    /// Parse the "nose"/"wing" mounting field (null or empty = nose, the default). A
    /// static helper so the enum type resolves without colliding with the string property.
    /// </summary>
    private static GunMounting ParseGunMounting(string name, string? raw) =>
        raw?.Trim().ToLowerInvariant() switch
        {
            null or "" or "nose" => Weapons.GunMounting.Nose,
            "wing" => Weapons.GunMounting.Wing,
            _ => throw new InvalidDataException($"Aircraft '{name}': gunMounting must be 'nose' or 'wing' (got '{raw}')."),
        };

    /// <summary>
    /// Parse the "role" field (K1; null or empty = fighter, the default - every airframe
    /// that existed before K1 is unchanged). A static helper so the enum type resolves
    /// without colliding with the string property.
    /// </summary>
    private static AirframeRole ParseRole(string name, string? raw) =>
        raw?.Trim().ToLowerInvariant() switch
        {
            null or "" or "fighter" => AirframeRole.Fighter,
            "aew" => AirframeRole.Aew,
            "tanker" => AirframeRole.Tanker,
            _ => throw new InvalidDataException($"Aircraft '{name}': role must be 'fighter', 'aew', or 'tanker' (got '{raw}')."),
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

    /// <summary>
    /// Where the loader reports suspicious (but loadable) values, e.g. a stall speed at or
    /// above the max speed. Defaults to <see cref="Console.Error"/>; a test or host can
    /// redirect it to observe or suppress the warnings.
    /// </summary>
    public static Action<string> Warning { get; set; } = Console.Error.WriteLine;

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

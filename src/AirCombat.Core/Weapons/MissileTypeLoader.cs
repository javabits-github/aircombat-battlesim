using System.Text.Json;

namespace AirCombat.Core.Weapons;

/// <summary>
/// JSON-serializable missile definition. Lets new missile types be added as data files
/// without recompiling — the same data-driven approach as aircraft and maps. Example:
/// <code>
/// {
///   "name": "IR", "foxNumber": 1, "isRadarGuided": false, "isAntiRadiation": false,
///   "speed": 850, "maxRange": 28000, "launchRange": 8000, "lockRange": 4000,
///   "maxAspect": 1.2, "maxTurnG": 45, "pk": 0.95, "proximity": 18, "lethalRadius": 4.5,
///   "seekerRange": 4000, "seekerError": 15,
///   "launchMass": 88, "propellantMass": 60, "boostThrust": 50000, "boostTime": 2.0,
///   "sustainThrust": 12000, "sustainTime": 4.0, "referenceArea": 0.02, "cd0": 0.15,
///   "clMax": 3.0, "loftAngle": 0.0
/// }
/// </code>
/// The energy fields (launchMass … loftAngle) are optional; a file without them uses the
/// legacy constant-speed model.
/// </summary>
public sealed class MissileTypeFile
{
    /// <summary>Display name of the missile.</summary>
    public string Name { get; set; } = "Missile";
    /// <summary>The Fox call number (0 = no Fox call, e.g. a SAM).</summary>
    public int FoxNumber { get; set; }
    /// <summary>Whether the missile is radar-guided (false = IR/heat-seeking).</summary>
    public bool IsRadarGuided { get; set; }
    /// <summary>
    /// Whether the seeker is anti-radiation (T3.2(c)): it can home on a radiating emitter.
    /// A ground-launched one homes on its target's jammer (home-on-jam); an air-launched
    /// one (an ARM) selects and homes on the best radiating emitter (SEAD). Optional —
    /// defaults to false (a normal radar-guided seeker tracks the RCS return).
    /// </summary>
    public bool IsAntiRadiation { get; set; }
    /// <summary>Flight speed (m/s).</summary>
    public double Speed { get; set; }
    /// <summary>Maximum range (m, energy-limited).</summary>
    public double MaxRange { get; set; }
    /// <summary>Maximum launch range (m).</summary>
    public double LaunchRange { get; set; }
    /// <summary>Maximum lock range (m).</summary>
    public double LockRange { get; set; }
    /// <summary>Maximum aspect for lock (rad).</summary>
    public double MaxAspect { get; set; }
    /// <summary>Maximum guidance load factor (g).</summary>
    public double MaxTurnG { get; set; }
    /// <summary>
    /// Legacy guidance-authority field (pre-T1.2). It was documented as rad/s but its
    /// values (8–28) were load factors in g; it is now read as <see cref="MaxTurnG"/> so
    /// old data files keep working. Prefer <c>maxTurnG</c> in new files.
    /// </summary>
    public double? TurnRate { get; set; }
    /// <summary>Base hit probability (0..1): the maximum Pk (at a 0 m miss).</summary>
    public double Pk { get; set; }
    /// <summary>Proximity fuse radius (m).</summary>
    public double Proximity { get; set; }
    /// <summary>
    /// The warhead's lethal radius (m): the miss distance at which the Pk is halved. Optional —
    /// if 0, a default is derived from the proximity fuse radius (T2.2).
    /// </summary>
    public double LethalRadius { get; set; }
    /// <summary>Seeker acquisition range (m).</summary>
    public double SeekerRange { get; set; }
    /// <summary>Base seeker position error (m).</summary>
    public double SeekerError { get; set; }
    /// <summary>
    /// Seconds after a decoy before the seeker re-acquires the true target; 0 = cannot
    /// re-acquire (a decoy is permanent). Optional — defaults to 0.
    /// </summary>
    public double ReacquireDelay { get; set; }

    // --- Energy model (T2.1) -------------------------------------------------------
    // All optional; 0 = absent (the legacy constant-speed model). A file that declares
    // launchMass, propellantMass, referenceArea and cd0 (all > 0) gets the physical
    // boost/sustain/coast energy model (see MissileKinematics).

    /// <summary>Total mass at launch, propellant included (kg).</summary>
    public double LaunchMass { get; set; }
    /// <summary>Propellant mass (kg); burns over boostTime + sustainTime.</summary>
    public double PropellantMass { get; set; }
    /// <summary>Thrust during the boost phase (N).</summary>
    public double BoostThrust { get; set; }
    /// <summary>Boost-phase duration (s).</summary>
    public double BoostTime { get; set; }
    /// <summary>Thrust during the sustain phase (N).</summary>
    public double SustainThrust { get; set; }
    /// <summary>Sustain-phase duration (s).</summary>
    public double SustainTime { get; set; }
    /// <summary>Reference area for the drag calculation (m²).</summary>
    public double ReferenceArea { get; set; }
    /// <summary>Zero-lift drag coefficient (dimensionless).</summary>
    public double Cd0 { get; set; }
    /// <summary>Maximum lift coefficient (dimensionless); bounds the available aero g.</summary>
    public double ClMax { get; set; }
    /// <summary>Loft climb angle (rad) for long shots; 0 = fly level.</summary>
    public double LoftAngle { get; set; }

    /// <summary>Convert this JSON file into a runtime <see cref="MissileType"/>.</summary>
    public MissileType ToType()
    {
        // maxTurnG wins; the legacy turnRate is read as g (the unit its values were in).
        var maxTurnG = MaxTurnG > 0 ? MaxTurnG : TurnRate ?? 0;
        if (maxTurnG <= 0)
            throw new InvalidDataException(
                $"Missile '{Name}' has no guidance limit: set maxTurnG (g).");
        return new()
        {
            Name = Name,
            FoxNumber = FoxNumber,
            IsRadarGuided = IsRadarGuided,
            IsAntiRadiation = IsAntiRadiation,
            Speed = Speed,
            MaxRange = MaxRange,
            LaunchRange = LaunchRange,
            LockRange = LockRange,
            MaxAspect = MaxAspect,
            MaxTurnG = maxTurnG,
            Pk = Pk,
            Proximity = Proximity,
            LethalRadius = LethalRadius,
            SeekerRange = SeekerRange,
            SeekerError = SeekerError,
            ReacquireDelay = ReacquireDelay,
            LaunchMass = LaunchMass,
            PropellantMass = PropellantMass,
            BoostThrust = BoostThrust,
            BoostTime = BoostTime,
            SustainThrust = SustainThrust,
            SustainTime = SustainTime,
            ReferenceArea = ReferenceArea,
            Cd0 = Cd0,
            ClMax = ClMax,
            LoftAngle = LoftAngle,
        };
    }
}

/// <summary>Loads <see cref="MissileType"/> definitions from JSON files into a <see cref="MissileCatalog"/>.</summary>
public static class MissileTypeLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>Load a single missile type from a JSON file.</summary>
    public static MissileType Load(string path) => LoadJson(File.ReadAllText(path));

    /// <summary>Load a single missile type from a JSON string.</summary>
    public static MissileType LoadJson(string json) =>
        JsonSerializer.Deserialize<MissileTypeFile>(json, Options)?.ToType()
        ?? throw new InvalidDataException("Missile type JSON is empty.");

    /// <summary>
    /// Load every <c>*.json</c> missile file in a directory into a <see cref="MissileCatalog"/>.
    /// The shipped missiles are single-object files (not one array), so this is the way to
    /// build a catalog from the <c>data/missiles</c> directory.
    /// </summary>
    public static MissileCatalog LoadDirectory(string directory)
    {
        var missiles = new List<MissileType>();
        foreach (var path in Directory.GetFiles(directory, "*.json"))
            missiles.Add(Load(path));
        return new MissileCatalog(missiles);
    }
}

using System.Text.Json;

namespace AirCombat.Core.Weapons;

/// <summary>
/// JSON-serializable missile definition. Lets new missile types be added as data files
/// without recompiling - the same data-driven approach as aircraft and maps. Example:
/// <code>
/// {
///   "name": "IR", "foxNumber": 1, "isRadarGuided": false, "isAntiRadiation": false,
///   "speed": 850, "maxRange": 28000, "launchRange": 8000, "lockRange": 4000,
///   "maxAspect": 1.2, "maxTurnG": 45, "pk": 0.95, "proximity": 18, "lethalRadius": 4.5,
///   "seekerRange": 4000, "seekerError": 15, "gimbalLimit": 1.4,
///   "launchMass": 88, "propellantMass": 60, "boostThrust": 50000, "boostTime": 2.0,
///   "sustainThrust": 12000, "sustainTime": 4.0, "referenceArea": 0.02, "cd0": 0.15,
///   "clMax": 3.0, "loftAngle": 0.0
/// }
/// </code>
/// The energy fields (launchMass ... loftAngle) are optional; a file without them uses the
/// legacy constant-speed model.
///
/// <para>C5: an unguided <b>bomb</b> is the minimal file - <c>name</c>, <c>isBomb: true</c>,
/// <c>pk</c> (the area lethality), and <c>lethalRadius</c> (the blast radius); the
/// missile-only fields are exempt (see <see cref="MissileType.IsBomb"/> and
/// <see cref="ToType"/>). Example: <c>{ "name": "Mk-82", "isBomb": true, "pk": 0.85,
/// "lethalRadius": 15 }</c>.</para>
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
    /// one (an ARM) selects and homes on the best radiating emitter (SEAD). Optional -
    /// defaults to false (a normal radar-guided seeker tracks the RCS return).
    /// </summary>
    public bool IsAntiRadiation { get; set; }
    /// <summary>
    /// Whether this type is an unguided bomb (C5): a gravity-delivered munition with no
    /// motor, guidance, or seeker, detonating on impact over an area. Optional - defaults
    /// to false (a guided missile). A bomb file declares <c>pk</c> (the area lethality)
    /// and <c>lethalRadius</c> (the blast radius); the missile-only fields (speed, ranges,
    /// proximity fuse, guidance limit, seeker) are exempt - the loader requires the blast
    /// radius instead (see <see cref="ToType"/>).
    /// </summary>
    public bool IsBomb { get; set; }
    /// <summary>
    /// Whether this type is an <b>anti-ship</b> weapon (I2): its designated targets are
    /// surface ships. Optional - defaults to false (an air-to-air / ground-attack weapon).
    /// An AShM is an ordinary radar-guided file with this flag set; the flag drives the
    /// employment side (the pilot's anti-ship side action), not the missile's physics.
    /// (Anti-ship bombs are not modelled - the bomb path resolves against ground units.)
    /// </summary>
    public bool IsAntiShip { get; set; }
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
    /// values (8-28) were load factors in g; it is now read as <see cref="MaxTurnG"/> so
    /// old data files keep working. Prefer <c>maxTurnG</c> in new files.
    /// </summary>
    public double? TurnRate { get; set; }
    /// <summary>Base hit probability (0..1): the maximum Pk (at a 0 m miss).</summary>
    public double Pk { get; set; }
    /// <summary>Proximity fuse radius (m).</summary>
    public double Proximity { get; set; }
    /// <summary>
    /// The warhead's lethal radius (m): the miss distance at which the Pk is halved. Optional -
    /// if 0, a default is derived from the proximity fuse radius (T2.2).
    /// </summary>
    public double LethalRadius { get; set; }
    /// <summary>Seeker acquisition range (m).</summary>
    public double SeekerRange { get; set; }
    /// <summary>Base seeker position error (m).</summary>
    public double SeekerError { get; set; }
    /// <summary>
    /// The seeker's gimbal limit / look angle (rad, half-angle): the cone around the
    /// missile's axis the seeker can track within (F1). Optional - defaults to 0, the
    /// documented unlimited sentinel (like the zero ranges); the shipped files declare it.
    /// </summary>
    public double GimbalLimit { get; set; }
    /// <summary>
    /// Seconds after a decoy before the seeker re-acquires the true target; 0 = cannot
    /// re-acquire (a decoy is permanent). Optional - defaults to 0.
    /// </summary>
    public double ReacquireDelay { get; set; }
    /// <summary>
    /// Minimum launch range (m) (T4.3(b)): closer than this, no launch - the warhead has
    /// not armed and the seeker has not acquired. Optional - defaults to 0 (the universal
    /// 100 m physical floor applies). The IR missiles declare a representative arming +
    /// acquisition distance.
    /// </summary>
    public double MinLaunchRange { get; set; }

    /// <summary>
    /// The warhead class (F3): "fragmentation" | "blast" | "continuousRod" (case-insensitive;
    /// "rod" is accepted as an alias). Optional - it defaults to <c>fragmentation</c> (the
    /// most common class); every shipped file declares it explicitly. The class shapes the
    /// miss-distance falloff of the terminal Pk (see <see cref="WarheadClass"/>).
    /// </summary>
    public string? WarheadClass { get; set; }

    /// <summary>
    /// Proximity-fuze arming time (s) (F3): the fuze is inert for this long after launch.
    /// Optional - defaults to 0 (armed at launch, the legacy behaviour).
    /// </summary>
    public double FuzeArmTime { get; set; }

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
    /// <summary>Reference area for the drag calculation (m^2).</summary>
    public double ReferenceArea { get; set; }
    /// <summary>Zero-lift drag coefficient (dimensionless).</summary>
    public double Cd0 { get; set; }
    /// <summary>Maximum lift coefficient (dimensionless); bounds the available aero g.</summary>
    public double ClMax { get; set; }
    /// <summary>Loft climb angle (rad) for long shots; 0 = fly level.</summary>
    public double LoftAngle { get; set; }

    /// <summary>
    /// Whether this missile steers its thrust vector as well as its aerodynamic surfaces.
    /// Optional - defaults to false. During boost, TVC course adjustments exclude
    /// zero-lift drag from the sustained-turn budget; speed integration is unchanged.
    /// </summary>
    public bool ThrustVectoring { get; set; }

    /// <summary>
    /// Convert this JSON file into a runtime <see cref="MissileType"/>. The guidance limit
    /// (maxTurnG, or the legacy turnRate read as g) must be set - a missile that cannot
    /// turn cannot intercept, so a missing limit is rejected. T3.4(e): the remaining
    /// magnitudes are checked too - a zero keeps its documented meaning where it has one
    /// (a zero range = no limit, a zero reacquire delay = a decoy is permanent), but
    /// negative values and a zero speed / range / fuse are rejected: they would make the
    /// missile non-functional (a zero-speed missile never flies, a zero range cap ends it
    /// at launch, a zero proximity fuse never detonates).
    ///
    /// <para>C5: a <b>bomb</b> (<see cref="IsBomb"/>) is exempt from the missile-only
    /// requirements - it has no guidance limit (it does not steer), no motor speed (it
    /// inherits the release aircraft's velocity), no range envelope (its reach is the
    /// ballistic throw the release solution computes), and no proximity fuse (it
    /// detonates on impact). What a bomb must declare instead is its <b>blast radius</b>
    /// (<see cref="LethalRadius"/> &gt; 0): an area weapon without an area is inert.</para>
    /// </summary>
    public MissileType ToType()
    {
        // maxTurnG wins; the legacy turnRate is read as g (the unit its values were in).
        // A bomb is exempt: it has no guidance surfaces to limit (C5).
        var maxTurnG = MaxTurnG > 0 ? MaxTurnG : TurnRate ?? 0;
        if (maxTurnG <= 0 && !IsBomb)
            throw new InvalidDataException(
                $"Missile '{Name}' has no guidance limit: set maxTurnG (g).");

        // T3.4(e): non-physical / non-functional values. The missile-only requirements
        // (speed, the range envelope) are exempt for a bomb (C5); the proximity fuse is
        // exempt below (a bomb's zero is its documented impact-fuze sentinel).
        if (!IsBomb)
        {
            if (Speed <= 0)
                throw new InvalidDataException($"Missile '{Name}': speed must be positive (got {Speed}).");
            if (MaxRange <= 0)
                throw new InvalidDataException($"Missile '{Name}': maxRange must be positive (got {MaxRange}).");
            if (LaunchRange <= 0)
                throw new InvalidDataException($"Missile '{Name}': launchRange must be positive (got {LaunchRange}).");
        }
        if (IsBomb && LethalRadius <= 0)
            throw new InvalidDataException(
                $"Bomb '{Name}': blast radius (lethalRadius) must be positive (got {LethalRadius}).");
        if (Pk < 0 || Pk > 1)
            throw new InvalidDataException($"Missile '{Name}': pk must be in [0, 1] (got {Pk}).");
        if (LockRange < 0)
            throw new InvalidDataException($"Missile '{Name}': lockRange must be non-negative (got {LockRange}).");
        if (MaxAspect < 0)
            throw new InvalidDataException($"Missile '{Name}': maxAspect must be non-negative (got {MaxAspect}).");
        // A bomb's zero proximity is its documented impact-fuze sentinel (C5): it has no
        // proximity fuse - the terrain impact is the fuze. A missile's must be positive.
        if (!IsBomb && Proximity <= 0)
            throw new InvalidDataException($"Missile '{Name}': proximity must be positive (got {Proximity}).");
        if (LethalRadius < 0)
            throw new InvalidDataException($"Missile '{Name}': lethalRadius must be non-negative (got {LethalRadius}).");
        if (SeekerRange < 0)
            throw new InvalidDataException($"Missile '{Name}': seekerRange must be non-negative (got {SeekerRange}).");
        if (SeekerError < 0)
            throw new InvalidDataException($"Missile '{Name}': seekerError must be non-negative (got {SeekerError}).");
        if (GimbalLimit < 0)
            throw new InvalidDataException($"Missile '{Name}': gimbalLimit must be non-negative (got {GimbalLimit}).");
        if (ReacquireDelay < 0)
            throw new InvalidDataException($"Missile '{Name}': reacquireDelay must be non-negative (got {ReacquireDelay}).");
        if (MinLaunchRange < 0)
            throw new InvalidDataException($"Missile '{Name}': minLaunchRange must be non-negative (got {MinLaunchRange}).");
        if (FuzeArmTime < 0)
            throw new InvalidDataException($"Missile '{Name}': fuzeArmTime must be non-negative (got {FuzeArmTime}).");
        var warheadClass = MissileTypeLoader.ParseWarheadClass(Name, WarheadClass);
        if (LoftAngle < 0)
            throw new InvalidDataException($"Missile '{Name}': loftAngle must be non-negative (got {LoftAngle}).");
        // The energy fields: 0 = absent (the documented legacy-model sentinel); negative is garbage.
        if (LaunchMass < 0 || PropellantMass < 0 || BoostThrust < 0 || BoostTime < 0 ||
            SustainThrust < 0 || SustainTime < 0 || ReferenceArea < 0 || Cd0 < 0 || ClMax < 0)
            throw new InvalidDataException(
                $"Missile '{Name}': energy-model fields must be non-negative " +
                $"(launchMass {LaunchMass}, propellantMass {PropellantMass}, boostThrust {BoostThrust}, " +
                $"boostTime {BoostTime}, sustainThrust {SustainThrust}, sustainTime {SustainTime}, " +
                $"referenceArea {ReferenceArea}, cd0 {Cd0}, clMax {ClMax}).");
        return new()
        {
            Name = Name,
            FoxNumber = FoxNumber,
            IsRadarGuided = IsRadarGuided,
            IsAntiRadiation = IsAntiRadiation,
            IsBomb = IsBomb,
            IsAntiShip = IsAntiShip,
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
            GimbalLimit = GimbalLimit,
            ReacquireDelay = ReacquireDelay,
            MinLaunchRange = MinLaunchRange,
            WarheadClass = warheadClass,
            FuzeArmTime = FuzeArmTime,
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
            ThrustVectoring = ThrustVectoring,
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
        // Sorted, not filesystem order (C5): the catalog's enumeration order is
        // content-deterministic - `FindIr` (the sensors' IR lock range) reads the first
        // non-radar-guided entry, and a plain Directory.GetFiles order varies by machine
        // and shifts when files are added (the C5 bomb files jumped the queue to the top
        // of the raw order). Ordinal comparison is culture-invariant, so the same files
        // give the same catalog - and the same battle - on every platform.
        foreach (var path in Directory.GetFiles(directory, "*.json").OrderBy(p => p, StringComparer.Ordinal))
            missiles.Add(Load(path));
        return new MissileCatalog(missiles);
    }

    /// <summary>
    /// Parse the warhead-class string (F3): case-insensitive, underscores/spaces tolerated,
    /// with <c>rod</c> accepted as an alias for <c>continuousRod</c>. Absent (null/empty)
    /// defaults to <see cref="WarheadClass.Fragmentation"/> (the documented default - the
    /// most common class). An unrecognised value is rejected with the loader's own error
    /// style (a silent default would hide a data typo). It lives on the loader, not on
    /// <see cref="MissileTypeFile"/>: the DTO's own <c>WarheadClass</c> string property
    /// would otherwise shadow the <see cref="WarheadClass"/> enum name inside it.
    /// </summary>
    internal static WarheadClass ParseWarheadClass(string missileName, string? declared)
    {
        if (string.IsNullOrWhiteSpace(declared))
            return WarheadClass.Fragmentation;
        var key = declared.Trim().Replace("_", "").Replace(" ", "").Replace("-", "").ToLowerInvariant();
        return key switch
        {
            "fragmentation" or "frag" => WarheadClass.Fragmentation,
            "blast" => WarheadClass.Blast,
            "continuousrod" or "rod" => WarheadClass.ContinuousRod,
            _ => throw new InvalidDataException(
                $"Missile '{missileName}': unknown warheadClass '{declared}' " +
                $"(expected fragmentation | blast | continuousRod)."),
        };
    }
}

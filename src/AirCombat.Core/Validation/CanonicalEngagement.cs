using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Validation;

/// <summary>
/// A canonical engagement: a defined, repeatable matchup between two airframes - the
/// building block of the T3.5 validation harness. An engagement is a *pure definition*
/// (no battle state): the era, the two airframes (named, resolved against a roster at
/// build time), the deployment geometry, and the battle cap. <see cref="CreateScenario"/>
/// turns it into a runnable battle for a given seed.
///
/// <para><b>Deployment.</b> Symmetric: two squadrons per side (a pair of elements),
/// spread along the faction's corner diagonal, all engaging the area center - the same
/// 40x40 km placement geometry the era scenarios use, scaled to the era box. The
/// F-16vMiG-29 engagement reproduces the T3.4(d2) canary's inline builder exactly
/// (positions, orders, skill, altitudes, name), so the merged 100-seed baseline is
/// unchanged: generalizing the builder must not change the battle.</para>
///
/// <para><b>Pure air combat - and the combined-arms extension (C4).</b> The three
/// original matchups field no ground units or ships - the matchup isolates the two
/// airframes (and their weapons), which is what the outcome bands validate. C4
/// (combined-arms validation) extends the record for the one-sided ground-defense
/// engagements: <see cref="RedModel"/> is optional (null = the defending side fields
/// ground units only, no aircraft), and <see cref="GroundUnits"/> deploys the
/// defended area. A strike package's engage point is then the ground deployment's
/// centroid (the defended area) instead of the box center - the package must fly
/// <i>into</i> the defense's envelope for the engagement to happen. The three
/// pure-air legs keep the empty-ground center geometry byte-identical.</para>
///
/// <para><b>The naval-strike half of C4 (I2).</b> <see cref="Ships"/> deploys the
/// surface group the strike package attacks (the same one-sided shape: the defending
/// side fields ships only, no aircraft), <see cref="Loadout"/> declares the strike
/// package's explicit weapons (resolved against the battle's missile catalog at build
/// time - null keeps the airframes' default loads), and <see cref="Map"/> names the
/// maritime map the engagement runs on (the caller's <c>mapLoader</c> resolves it -
/// Core stays location-agnostic). The engage point follows the same precedence:
/// ground centroid -> ship centroid -> box center. The four legs that predate the field
/// keep their empty-ship geometry byte-identical.</para>
/// </summary>
public sealed record CanonicalEngagement
{
    /// <summary>Stable identifier (e.g. "F16vMig29") - the scenario name and the bands key.</summary>
    public required string Name { get; init; }

    /// <summary>Human-readable description (e.g. "F-16 vs MiG-29 (BVR)").</summary>
    public required string DisplayName { get; init; }

    /// <summary>The combat era - sets the battle area (the era's default box).</summary>
    public required Era Era { get; init; }

    /// <summary>The Blue airframe's roster name (a <c>data/aircraft</c> JSON file name).</summary>
    public required string BlueModel { get; init; }

    /// <summary>
    /// The Red airframe's roster name (a <c>data/aircraft</c> JSON file name), or null
    /// for a one-sided engagement (C4): the defending side fields ground units only
    /// (<see cref="GroundUnits"/>) and no aircraft - a strike package against a
    /// defended area.
    /// </summary>
    public string? RedModel { get; init; }

    /// <summary>
    /// The ground deployment (C4 combined-arms engagements): the defended area's
    /// units. Empty for the pure-air matchups. The strike package's engage point is
    /// the deployment's centroid when non-empty (the defended area), else the box
    /// center.
    /// </summary>
    public IReadOnlyList<GroundUnitSpec> GroundUnits { get; init; } = [];

    /// <summary>
    /// The surface deployment (I2 naval strike): the Red surface group the strike
    /// package attacks. Empty for every other leg. The strike package's engage point
    /// is the deployment's centroid when non-empty (the defended sea area) and no
    /// <see cref="GroundUnits"/> deployment is present.
    /// </summary>
    public IReadOnlyList<ShipSpec> Ships { get; init; } = [];

    /// <summary>
    /// The strike package's explicit weapons (I2): missile name -> count, resolved
    /// against the battle's <see cref="MissileCatalog"/> at build time (a name that
    /// is not in the catalog is a descriptive error, like a missing roster entry).
    /// Null = the airframes carry their default loads (the pure-air and SEAD legs -
    /// byte-identical); the naval leg composes its AShM strike load here so the
    /// airframe data files (and the ModernBattle golden) stay untouched.
    /// </summary>
    public IReadOnlyList<MissileLoadSpec>? Loadout { get; init; }

    /// <summary>
    /// The map the engagement runs on (I2): a bare map name (e.g. "english-channel")
    /// the caller's <c>mapLoader</c> resolves - Core is location-agnostic and never
    /// resolves <c>data/</c> paths itself, so a mapped engagement with no loader fails
    /// with a descriptive error. Null = the era's default box.
    /// </summary>
    public string? Map { get; init; }

    /// <summary>Squadrons per side (2 = a pair of elements, the d2 canary geometry).</summary>
    public int SquadronsPerSide { get; init; } = 2;

    /// <summary>Aircraft per squadron (4 -> 8v8 at the default two squadrons).</summary>
    public int CountPerSquadron { get; init; } = 4;

    /// <summary>Pilot skill for both sides.</summary>
    public double Skill { get; init; } = 0.55;

    /// <summary>The squadrons' starting altitude (meters).</summary>
    public double BaseAltitude { get; init; } = 8_000;

    /// <summary>The per-slot altitude step (meters): slot 0 at base, slot 1 at base + step, ...</summary>
    public double AltitudeStep { get; init; } = 2_000;

    /// <summary>The engage point's altitude (meters) - where the two sides converge.</summary>
    public double CenterAltitude { get; init; } = 9_000;

    /// <summary>The battle cap in ticks (10k = 1000 s at the 0.1 s tick; the two modern
    /// BVR engagements raise it to 25k - C1: the 400 km box needs the extra time for the
    /// RTB home leg, the WWII dogfight resolves inside the default).</summary>
    public int MaxTicks { get; init; } = 10_000;

    /// <summary>Total aircraft per side (squadrons x count). For a one-sided
    /// combined-arms engagement (C4) this is the strike package's size - the defending
    /// side fields no aircraft.</summary>
    public int AircraftPerSide => SquadronsPerSide * CountPerSquadron;

    /// <summary>
    /// Build the engagement as a battle <see cref="Scenario"/> for the given seed: the
    /// airframes (resolved against <paramref name="roster"/>; the Red side is fielded
    /// only when <see cref="RedModel"/> is set), the symmetric deployment, both sides
    /// engaging the center - or, for a combined-arms engagement with a
    /// <see cref="GroundUnits"/> deployment, the ground deployment's centroid (the
    /// defended area the strike package must reach), or, for a naval-strike engagement
    /// with a <see cref="Ships"/> deployment and no ground deployment, the surface
    /// group's centroid - clear weather, and the given missile catalog (so the airframes
    /// fight with their real named weapons). <paramref name="mapLoader"/> resolves
    /// <see cref="Map"/> when the engagement names one (null for the era-default legs);
    /// a mapped engagement with no loader fails with a descriptive error.
    /// </summary>
    public Scenario CreateScenario(
        IReadOnlyDictionary<string, AircraftModel> roster,
        MissileCatalog catalog,
        int seed,
        Func<string, BattleArea>? mapLoader = null)
    {
        var blue = Resolve(roster, Faction.Blue, BlueModel);
        var red = RedModel is { } redModel ? Resolve(roster, Faction.Red, redModel) : null;

        // The 40x40 placement geometry scaled to the era box (the same mapping the era
        // scenarios use): a 20x20 WWII box scales x0.5, the 400x400 modern box x10.
        var (size, _) = BattleArea.SizeForEra(Era);
        var scale = size / 40_000.0;
        // The engage point: a combined-arms engagement's strike package flies into the
        // defended area (the ground deployment's centroid, else the surface group's -
        // I2's naval leg); a pure-air matchup converges on the box center (unchanged -
        // the empty-ground/ship geometry is byte-identical).
        var center = GroundUnits.Count > 0
            ? new Vec3(GroundUnits.Sum(g => g.Position.X) / GroundUnits.Count,
                       GroundUnits.Sum(g => g.Position.Y) / GroundUnits.Count,
                       CenterAltitude)
            : Ships.Count > 0
                ? new Vec3(Ships.Sum(s => s.Position.X) / Ships.Count,
                           Ships.Sum(s => s.Position.Y) / Ships.Count,
                           CenterAltitude)
                : new Vec3(size / 2, size / 2, CenterAltitude);

        // The strike package's explicit weapons (I2), resolved against the catalog -
        // or null: the airframes carry their default loads (the pure-air and SEAD
        // legs, byte-identical). Gun/countermeasures come from the airframe.
        Loadout? blueLoadout = null;
        if (Loadout is { Count: > 0 })
        {
            blueLoadout = new Loadout(blue.GunAmmo, blue.Flares, blue.Chaff);
            foreach (var spec in Loadout)
            {
                var type = catalog.Find(spec.Name);
                if (type is null)
                    throw new ArgumentException(
                        $"engagement '{Name}': the weapon '{spec.Name}' is not in the missile catalog " +
                        $"(known: {string.Join(", ", catalog.Missiles.Select(m => m.Name))})", nameof(catalog));
                blueLoadout.WithMissile(type, spec.Count);
            }
        }

        var squadrons = new List<SquadronSpec>();
        for (var s = 0; s < SquadronsPerSide; s++)
        {
            var bx = (5_000 + s * 1_500) * scale;
            var by = (5_000 + s * 1_500) * scale;
            var alt = BaseAltitude + (s % 2) * AltitudeStep;
            squadrons.Add(new SquadronSpec
            {
                Name = $"Blue {s + 1}", Faction = Faction.Blue, Model = blue,
                Start = new Vec3(bx, by, alt),
                Order = new SquadronOrder { Kind = OrderKind.Engage, Point = center },
                Skill = Skill, Count = CountPerSquadron,
                Loadout = blueLoadout,
            });
            if (red is not null)
            {
                var rx = (35_000 - s * 1_500) * scale;
                var ry = (35_000 - s * 1_500) * scale;
                squadrons.Add(new SquadronSpec
                {
                    Name = $"Red {s + 1}", Faction = Faction.Red, Model = red,
                    Start = new Vec3(rx, ry, alt),
                    Order = new SquadronOrder { Kind = OrderKind.Engage, Point = center },
                    Skill = Skill, Count = CountPerSquadron,
                });
            }
        }

        var scenario = new Scenario
        {
            Name = Name,
            Era = Era,
            Weather = Weather.Clear(),
            Seed = seed,
            Squadrons = squadrons,
            GroundUnits = GroundUnits.ToList(),
            Ships = Ships.ToList(),
        }.WithMissileCatalog(catalog);

        // The map (I2): the caller's loader resolves the bare name (Core never
        // resolves data/ paths itself). A 400 km maritime map matches the modern era
        // box, so WithArea's proportional scaling is the identity - the placements
        // (ship cells, squadron corners) are absolute map coordinates.
        if (Map is { } mapName)
        {
            if (mapLoader is null)
                throw new InvalidOperationException(
                    $"engagement '{Name}' runs on the '{mapName}' map — the caller must supply a map " +
                    "loader (Core is location-agnostic and never resolves data/ paths itself)");
            scenario = scenario.WithArea(mapLoader(mapName));
        }

        return scenario;
    }

    private AircraftModel Resolve(IReadOnlyDictionary<string, AircraftModel> roster, Faction faction, string modelName)
    {
        if (!roster.TryGetValue(modelName, out var model))
            throw new ArgumentException(
                $"engagement '{Name}': the {faction} airframe '{modelName}' is not in the roster " +
                $"(known: {string.Join(", ", roster.Keys)})", nameof(roster));
        return model;
    }
}

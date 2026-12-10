using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Validation;

/// <summary>
/// A canonical engagement: a defined, repeatable matchup between two airframes — the
/// building block of the T3.5 validation harness. An engagement is a *pure definition*
/// (no battle state): the era, the two airframes (named, resolved against a roster at
/// build time), the deployment geometry, and the battle cap. <see cref="CreateScenario"/>
/// turns it into a runnable battle for a given seed.
///
/// <para><b>Deployment.</b> Symmetric: two squadrons per side (a pair of elements),
/// spread along the faction's corner diagonal, all engaging the area center — the same
/// 40×40 km placement geometry the era scenarios use, scaled to the era box. The
/// F-16vMiG-29 engagement reproduces the T3.4(d2) canary's inline builder exactly
/// (positions, orders, skill, altitudes, name), so the merged 100-seed baseline is
/// unchanged: generalizing the builder must not change the battle.</para>
///
/// <para><b>Pure air combat — and the combined-arms extension (C4).</b> The three
/// original matchups field no ground units or ships — the matchup isolates the two
/// airframes (and their weapons), which is what the outcome bands validate. C4
/// (combined-arms validation) extends the record for the one-sided ground-defense
/// engagements: <see cref="RedModel"/> is optional (null = the defending side fields
/// ground units only, no aircraft), and <see cref="GroundUnits"/> deploys the
/// defended area. A strike package's engage point is then the ground deployment's
/// centroid (the defended area) instead of the box center — the package must fly
/// <i>into</i> the defense's envelope for the engagement to happen. The three
/// pure-air legs keep the empty-ground center geometry byte-identical.</para>
/// </summary>
public sealed record CanonicalEngagement
{
    /// <summary>Stable identifier (e.g. "F16vMig29") — the scenario name and the bands key.</summary>
    public required string Name { get; init; }

    /// <summary>Human-readable description (e.g. "F-16 vs MiG-29 (BVR)").</summary>
    public required string DisplayName { get; init; }

    /// <summary>The combat era — sets the battle area (the era's default box).</summary>
    public required Era Era { get; init; }

    /// <summary>The Blue airframe's roster name (a <c>data/aircraft</c> JSON file name).</summary>
    public required string BlueModel { get; init; }

    /// <summary>
    /// The Red airframe's roster name (a <c>data/aircraft</c> JSON file name), or null
    /// for a one-sided engagement (C4): the defending side fields ground units only
    /// (<see cref="GroundUnits"/>) and no aircraft — a strike package against a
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

    /// <summary>Squadrons per side (2 = a pair of elements, the d2 canary geometry).</summary>
    public int SquadronsPerSide { get; init; } = 2;

    /// <summary>Aircraft per squadron (4 → 8v8 at the default two squadrons).</summary>
    public int CountPerSquadron { get; init; } = 4;

    /// <summary>Pilot skill for both sides.</summary>
    public double Skill { get; init; } = 0.55;

    /// <summary>The squadrons' starting altitude (meters).</summary>
    public double BaseAltitude { get; init; } = 8_000;

    /// <summary>The per-slot altitude step (meters): slot 0 at base, slot 1 at base + step, …</summary>
    public double AltitudeStep { get; init; } = 2_000;

    /// <summary>The engage point's altitude (meters) — where the two sides converge.</summary>
    public double CenterAltitude { get; init; } = 9_000;

    /// <summary>The battle cap in ticks (10k = 1000 s at the 0.1 s tick; the two modern
    /// BVR engagements raise it to 25k — C1: the 400 km box needs the extra time for the
    /// RTB home leg, the WWII dogfight resolves inside the default).</summary>
    public int MaxTicks { get; init; } = 10_000;

    /// <summary>Total aircraft per side (squadrons × count). For a one-sided
    /// combined-arms engagement (C4) this is the strike package's size — the defending
    /// side fields no aircraft.</summary>
    public int AircraftPerSide => SquadronsPerSide * CountPerSquadron;

    /// <summary>
    /// Build the engagement as a battle <see cref="Scenario"/> for the given seed: the
    /// airframes (resolved against <paramref name="roster"/>; the Red side is fielded
    /// only when <see cref="RedModel"/> is set), the symmetric deployment, both sides
    /// engaging the center — or, for a combined-arms engagement with a
    /// <see cref="GroundUnits"/> deployment, the ground deployment's centroid (the
    /// defended area the strike package must reach) — clear weather, and the given
    /// missile catalog (so the airframes fight with their real named weapons).
    /// </summary>
    public Scenario CreateScenario(IReadOnlyDictionary<string, AircraftModel> roster, MissileCatalog catalog, int seed)
    {
        var blue = Resolve(roster, Faction.Blue, BlueModel);
        var red = RedModel is { } redModel ? Resolve(roster, Faction.Red, redModel) : null;

        // The 40×40 placement geometry scaled to the era box (the same mapping the era
        // scenarios use): a 20×20 WWII box scales ×0.5, the 400×400 modern box ×10.
        var (size, _) = BattleArea.SizeForEra(Era);
        var scale = size / 40_000.0;
        // The engage point: a combined-arms engagement's strike package flies into the
        // defended area (the ground deployment's centroid); a pure-air matchup converges
        // on the box center (unchanged — the empty-ground geometry is byte-identical).
        var center = GroundUnits.Count > 0
            ? new Vec3(GroundUnits.Sum(g => g.Position.X) / GroundUnits.Count,
                       GroundUnits.Sum(g => g.Position.Y) / GroundUnits.Count,
                       CenterAltitude)
            : new Vec3(size / 2, size / 2, CenterAltitude);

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

        return new Scenario
        {
            Name = Name,
            Era = Era,
            Weather = Weather.Clear(),
            Seed = seed,
            Squadrons = squadrons,
            GroundUnits = GroundUnits.ToList(),
        }.WithMissileCatalog(catalog);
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

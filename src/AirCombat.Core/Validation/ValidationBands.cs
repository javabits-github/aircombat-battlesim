using System.Globalization;

namespace AirCombat.Core.Validation;

/// <summary>A closed numeric interval [Min, Max] (both ends inclusive).</summary>
public sealed record Band
{
    /// <summary>The lower bound (inclusive).</summary>
    public required double Min { get; init; }

    /// <summary>The upper bound (inclusive).</summary>
    public required double Max { get; init; }

    /// <summary>Whether <paramref name="v"/> is inside the interval.</summary>
    public bool Contains(double v) => v >= Min && v <= Max;

    /// <summary>Invariant-culture description (e.g. "[0.04, 0.3]"; five decimals so the gun Pk bands don't round to zero).</summary>
    public string Describe() => $"[{Min.ToString("0.#####", CultureInfo.InvariantCulture)}, {Max.ToString("0.#####", CultureInfo.InvariantCulture)}]";
}

/// <summary>
/// The regression-guard bands of one canonical engagement (T3.5, relabelled and
/// narrowed T4.1e): the ranges the measured aggregate (100 seeds) must stay inside.
/// These are the *secondary* reference of the validation harness — regression headroom
/// around the measured baseline, not a statement about reality. The *primary* reference
/// is the external anchor catalog (<see cref="ExternalAnchorCatalog"/>): published/
/// historical ranges (combat Pk, exchange ratios, time-to-first-kill) that define where
/// realism says the numbers should be; a measured value outside an anchor is a model gap
/// to close (the Tier 4 exit criterion), while a value outside *these* guard bands is a
/// regression against the current baseline. The per-seed outcome is deterministic, so
/// the aggregate is a *fixed* number: the guard bands are not statistical tolerances but
/// regression headroom. T4.1e narrowed the headroom to ~20% each way (a 1.2× ceiling,
/// and a 0.8× floor where the band already had one; 0-floor bands keep their floor —
/// the zero-damage side of a missile is the dead-weapon guard's duty, and a more
/// lopsided win for the banded side is not a regression; a 0-baseline Pk keeps its fixed
/// ceiling): wide enough to absorb small model evolution, tight enough that a 50%
/// missile-motor cut (the T4.1f sensitivity reference) fails at least one check in each
/// BVR engagement. The single source of truth shared by the Slow tests and the terminal's
/// <c>--validate</c> mode (which prints both groups, anchors first). T4.2(a) and T4.2(b)
/// re-derived the bands on their new baselines (the same ±20% rule, character-preserving).
/// </summary>
public sealed record EngagementBands
{
    /// <summary>The engagement name (matches <see cref="CanonicalEngagement.Name"/>).</summary>
    public required string Engagement { get; init; }

    /// <summary>Blue kills per battle.</summary>
    public required Band BlueKillRate { get; init; }

    /// <summary>Red kills per battle.</summary>
    public required Band RedKillRate { get; init; }

    /// <summary>
    /// The minimum aggregate kill ratio (Blue kills / Red kills) — the "decisive"
    /// threshold. No upper bound: a more lopsided win for the banded side is not a
    /// regression. 1.0 (the default) means "no decisiveness requirement".
    /// </summary>
    public double MinKillRatio { get; init; } = 1.0;

    /// <summary>Whether Blue must destroy at least as many as Red (a directional pin).</summary>
    public bool BlueMustNotLose { get; init; }

    /// <summary>
    /// The median time-to-first-kill band (seconds, over the battles that had kills),
    /// or null if this engagement is not banded on it.
    /// </summary>
    public Band? TimeToFirstKill { get; init; }

    /// <summary>Per-weapon Pk bands (by weapon name), or empty if none are banded.</summary>
    public IReadOnlyDictionary<string, Band> WeaponPk { get; init; } = new Dictionary<string, Band>();
}

/// <summary>
/// The bands of the three canonical engagements (T3.5). The baselines they are built
/// around are measured over 100 seeds (the setup, the numbers, and the historical
/// expectations are in <c>docs/validation.md</c>).
///
/// <para>T4.1(d) banding convention: every weapon that fires in the baseline gets a Pk
/// band — the old "skip weapons with fewer than 3 kills" rule is retired, so a low-kill
/// weapon (the F-16's AIM-9X: 2 kills in 464 shots) is pinned as well. The zero-kill
/// side of a 0-floor band is covered by the dead-weapon guard in
/// <see cref="ValidationMatrix.Check"/> (a banded-or-not missile that fired but never
/// *damaged* a target — no <c>Kill</c> or <c>Hit</c> — fails the check); the band itself
/// pins the Pk's upper side.</para>
///
/// <para>T4.2(b) re-derivation: the per-aircraft gun spec moved every baseline (the gun
/// Pk rose ~7–9× in the BVR engagements, the edges shrank, the first kills came faster),
/// so the bands were re-derived on the new 100-seed baseline with the same ±20% rule.
/// One character change: the T4.2(a) baseline's R-27 (0 kills but damaging hits) is a
/// *dead weapon* on the T4.2(b) baseline (828 shots, zero damaging hits — the gun kills
/// first), so the dead-weapon guard fires on the unmutated model; the canary pins it as
/// the one expected guard failure (a known gap, the T4.3 work).</para>
/// </summary>
public static class ValidationBands
{
    /// <summary>
    /// F-16 vs MiG-29 (BVR) — the T4.2(b) baseline: the F-16 destroys 467, the MiG-29
    /// 209 (kill ratio 2.23, 100 seeds). The per-aircraft gun spec collapsed the T4.2(a)
    /// 12.4 edge to a still-decisive 2.23: the MiG-29's GSh-30-1 (30 mm, ~23× the old
    /// generic round's energy) is now a real gun threat (Red kills 5 → 209), and the gun
    /// does 638 of the 676 kills (94%) — the F-16's M61A1 (20 mm, ~17×) most of them.
    /// The F-16 edge must persist (the documented ≥2× threshold, the direction pin) but
    /// no longer at an order of magnitude. The first kill comes faster (median 419.8 s,
    /// was 607.7 — the gun-lethal opening exchanges), and 11 battles end decisively for
    /// the first time (a wing wiped out by guns). The R-27 is the known dead weapon of
    /// the new baseline: its 828 shots never damage a target (the gun kills first — the
    /// T4.3 work), so the dead-weapon guard fires on the unmutated model; the canary
    /// pins it as the one expected guard failure. T4.1e ±20% headroom, re-derived on
    /// the T4.2(b) baseline; the zero-kill R-27 keeps its 0 floor and fixed ceiling
    /// (the guard pins the zero-damage side).
    /// </summary>
    public static readonly EngagementBands F16vMig29 = new()
    {
        Engagement = "F16vMig29",
        BlueKillRate = new Band { Min = 3.736, Max = 5.604 },  // baseline 4.67 (±20%)
        RedKillRate = new Band { Min = 0, Max = 2.508 },       // baseline 2.09 (0 floor: a more lopsided F-16 win is not a regression; 1.2× ceiling)
        MinKillRatio = 2.0,                                     // baseline 2.23 (the documented ≥2× expectation; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 335.84, Max = 503.76 }, // baseline 419.8 s (±20%; the gun-lethal opening exchanges kill faster than the T4.2(a) 607.7)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.01559, Max = 0.02339 },  // baseline 0.01949 (23/1180; ±20%)
            ["R-27"] = new Band { Min = 0, Max = 0.02 },               // baseline 0 kills (0/828), zero damaging hits — the known dead weapon; 0 baseline, so the ceiling stays fixed
            ["R-73"] = new Band { Min = 0.00547, Max = 0.00821 },      // baseline 0.00684 (8/1170; ±20%)
            ["AIM-9X"] = new Band { Min = 0.00576, Max = 0.00864 },    // baseline 0.0072 (7/972; ±20%)
            ["gun"] = new Band { Min = 0.00507, Max = 0.0076 },        // baseline 0.00633 (638/100716; ±20%)
        },
    };

    /// <summary>
    /// Spitfire vs Bf 109 (WWII dogfight) — the T4.2(b) baseline (100 seeds): the
    /// Spitfire destroys 356, the Bf 109 388 (kill ratio 0.92) — the edge flipped from
    /// the T4.2(a) 1.71 (Spitfire-favoring) to a slight Bf 109 edge, and the result sits
    /// inside the historical near-parity band (postwar analysis: ~1:1–1.2:1). The
    /// per-aircraft gun spec is the driver: the Bf 109's representative 20 mm round does
    /// ~4× the Spitfire's .50 Brownings' damage per hit, so its per-pass energy (2.4×)
    /// outweighs the Spitfire's 5.9× ammo count — the T4.2(b) acceptance: the ratio is
    /// near-even for the right reasons (firepower/energy), not ammo. The first kill
    /// comes faster (median 51.8 s, was 72.4 — the gun-lethal opening exchanges), and
    /// every battle still ends decisively (fuel exhaustion lands jets). The direction
    /// pin is retired with the flip (the near-parity engagement has no banded side):
    /// the kill-rate bands (±20% each) and the gun Pk band carry the regression
    /// detection. T4.1e headroom, re-derived on the T4.2(b) baseline.
    /// </summary>
    public static readonly EngagementBands SpitfirevBf109 = new()
    {
        Engagement = "SpitfirevBf109",
        BlueKillRate = new Band { Min = 2.848, Max = 4.272 },  // baseline 3.56 (±20%)
        RedKillRate = new Band { Min = 3.104, Max = 4.656 },   // baseline 3.88 (±20%)
        MinKillRatio = 1.0,                                     // baseline 0.92 (near-parity: no decisiveness requirement; the kill-rate bands bound the ratio)
        BlueMustNotLose = false,                                // the edge flipped to the Bf 109 (30 of 100 battles Spitfire-won); the ratio is near-parity, not one-sided
        TimeToFirstKill = new Band { Min = 41.44, Max = 62.16 }, // baseline 51.8 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["gun"] = new Band { Min = 0.0012, Max = 0.0018 },  // baseline 0.0015 (744/496953; ±20%)
        },
    };

    /// <summary>
    /// F-22 vs Su-35S (stealth BVR) — the T4.2(b) baseline: the F-22 destroys 440, the
    /// Su-35 141 (kill ratio 3.12, 100 seeds). The per-aircraft gun spec collapsed the
    /// T4.2(a) 17.86 edge to 3.12: the Su-35's GSh-30-1 (30 mm, ~23× the old generic
    /// round's energy) made the Su-35 a real gun threat (Red kills 7 → 141), while the
    /// gun does 518 of the 581 kills (89%) — the F-22's M61A1 (20 mm, ~17×) most of
    /// them. The F-22 still wins decisively (90 of 100 battles, never loses the
    /// aggregate), and the "decisive" threshold stays at 1.5 to hold a clear F-22
    /// advantage with headroom. The first kill comes faster (median 459.1 s, was
    /// 560.3), and 5 battles end decisively for the first time (a wing wiped out by
    /// guns). T4.1e ±20% headroom, re-derived on the T4.2(b) baseline; every weapon
    /// kills in the baseline, so all five get ±20% bands.
    /// </summary>
    public static readonly EngagementBands F22vSu35 = new()
    {
        Engagement = "F22vSu35",
        BlueKillRate = new Band { Min = 3.52, Max = 5.28 },     // baseline 4.4 (±20%)
        RedKillRate = new Band { Min = 0, Max = 1.692 },        // baseline 1.41 (0 floor: a more lopsided F-22 win is not a regression; 1.2× ceiling)
        MinKillRatio = 1.5,                                     // baseline 3.12 (a clear F-22 edge; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 367.28, Max = 550.92 }, // baseline 459.1 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.01854, Max = 0.02781 },  // baseline 0.02318 (27/1165; ±20%)
            ["R-77"] = new Band { Min = 0.00822, Max = 0.01233 },       // baseline 0.01027 (14/1363; ±20%)
            ["R-73"] = new Band { Min = 0.0057, Max = 0.00854 },         // baseline 0.00712 (11/1545; ±20%)
            ["AIM-9X"] = new Band { Min = 0.007, Max = 0.0105 },         // baseline 0.00875 (11/1257; ±20%)
            ["gun"] = new Band { Min = 0.0039, Max = 0.00585 },          // baseline 0.00488 (518/106248; ±20%)
        },
    };

    /// <summary>All bands, in the order of <see cref="CanonicalEngagements.All"/>.</summary>
    public static IReadOnlyList<EngagementBands> All { get; } = new[]
    {
        F16vMig29,
        SpitfirevBf109,
        F22vSu35,
    };

    /// <summary>The bands for the named engagement (throws if unknown).</summary>
    public static EngagementBands For(string engagement) =>
        All.Single(b => b.Engagement == engagement);
}

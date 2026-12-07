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
/// <c>--validate</c> mode (which prints both groups, anchors first).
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
/// </summary>
public static class ValidationBands
{
    /// <summary>
    /// F-16 vs MiG-29 (BVR) — the T4.2(a) baseline: the F-16 destroys 62, the MiG-29 5
    /// (kill ratio 12.4, 100 seeds). A decisive F-16 lethality edge: it stays lethal, the
    /// MiG-29 is the weaker shooter, and the edge never erodes below the 2.0 "decisive"
    /// threshold or flips. The T4.2(a) physical top speeds moved the baseline well above
    /// the T4.1(b) 13/1: the MiG-29 now flies its thrust = drag equilibrium (wave drag
    /// past its 0.8 critical Mach, no clamp), which is slower than the old clamped
    /// plateau — a slower defender is easier to intercept and easier to gun, so the
    /// F-16's kills rose 13→62 (the gun did 3→61 of them) while the ratio held at ~12–13.
    /// The first kill still comes at median 607.7 s (was 606 s pre-T4.2a): the gate's
    /// NEZ-bound opening is unchanged, so the convergence time barely moved. T4.1(d):
    /// every weapon that fires is banded; the zero-kill missiles (AIM-9X, R-27, R-73)
    /// keep their 0 floor and the previous fixed ceiling (the dead-weapon guard pins the
    /// zero-damage side — all three wounded targets in the baseline). T4.1e narrowed the
    /// headroom to ±20%, re-derived here on the T4.2(a) baseline.
    /// </summary>
    public static readonly EngagementBands F16vMig29 = new()
    {
        Engagement = "F16vMig29",
        BlueKillRate = new Band { Min = 0.496, Max = 0.744 },  // baseline 0.62 (±20%)
        RedKillRate = new Band { Min = 0, Max = 0.06 },        // baseline 0.05 (0 floor: a more lopsided F-16 win is not a regression; 1.2× ceiling)
        MinKillRatio = 2.0,                                     // baseline 12.4 (the documented ≥2× expectation; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 486, Max = 729 },   // baseline 607.7 s (±20%; NEZ-bound: the gate requires closing to a realistic NEZ)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.00553, Max = 0.00829 },  // baseline 0.00691 (6/868; ±20%)
            ["R-27"] = new Band { Min = 0, Max = 0.02 },               // baseline 0 kills (0/719) but damaging hits — the guard pins the zero-damage side; 0 baseline, so the ceiling stays fixed
            ["R-73"] = new Band { Min = 0, Max = 0.0018 },             // baseline 0 kills (0/1206) but damaging hits; 0 baseline, so the ceiling stays fixed
            ["AIM-9X"] = new Band { Min = 0, Max = 0.0028 },           // baseline 0 kills (0/800) but damaging hits; 0 baseline, so the ceiling stays fixed
            ["gun"] = new Band { Min = 0.00054, Max = 0.00082 },       // baseline 0.00068 (61/89902; ±20%)
        },
    };

    /// <summary>
    /// Spitfire vs Bf 109 (WWII dogfight) — the T4.2(a) baseline (100 seeds): the
    /// Spitfire destroys 181, the Bf 109 106 (kill ratio 1.71), and every battle ends
    /// decisively. The ratio moved from the T4.1 1.85 toward the historical near-parity
    /// expectation (Battle of Britain claimed ~1.8:1; postwar analysis ~1:1–1.2:1): the
    /// constant-power branch and the deleted clamp changed both props' speed and energy
    /// behaviour (the Bf 109's higher power loading now shows in its turn and climb),
    /// narrowing the Spitfire edge. The gun Pk rose 0.00094→0.00122 (slower targets are
    /// more forgiving to the gun) and the first kill came faster (median 72.4 s, was
    /// 117.8 s — the props now close at their physical speeds). The bands pin the
    /// measured baseline: the Spitfire edge must persist (a flip to Bf 109 dominance
    /// fails), and a *more* lopsided ratio is caught by the kill-rate bands, not by a
    /// ratio upper bound. T4.1e narrowed the headroom to ±20%, re-derived here on the
    /// T4.2(a) baseline; the gun-only engagement is byte-identical under the motor
    /// mutation (no missiles in the era), so the narrowing only tightens its drift
    /// sensitivity.
    /// </summary>
    public static readonly EngagementBands SpitfirevBf109 = new()
    {
        Engagement = "SpitfirevBf109",
        BlueKillRate = new Band { Min = 1.448, Max = 2.172 },  // baseline 1.81 (±20%)
        RedKillRate = new Band { Min = 0.848, Max = 1.272 },   // baseline 1.06 (±20%)
        MinKillRatio = 1.2,                                     // baseline 1.71 (the Spitfire edge must persist; no upper bound)
        BlueMustNotLose = false,                                // the Spitfire wins 61 of 100 battles — the ratio band pins the direction
        TimeToFirstKill = new Band { Min = 58, Max = 87 },     // baseline 72.4 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["gun"] = new Band { Min = 0.00098, Max = 0.00146 }, // baseline 0.00122 (287/235804; ±20%)
        },
    };

    /// <summary>
    /// F-22 vs Su-35S (stealth BVR) — the T4.2(a) baseline: the F-22 destroys 125, the
    /// Su-35 7 (kill ratio 17.86, 100 seeds). The T4.2(a) physical top speeds widened the
    /// edge from the T4.1(b) 5.17: the Su-35 now flies its thrust = drag equilibrium
    /// (wave drag past its 0.8 critical Mach, no clamp) — slower than the old clamped
    /// plateau — and a slower defender is easier for the stealthy F-22 to intercept and
    /// gun (the F-22's kills rose 31→125, the gun doing 3→70 of them). The F-22 still
    /// wins decisively (74 of 100 battles, never loses the aggregate); the "decisive"
    /// threshold stays at 1.5 to hold a clear F-22 advantage with headroom. The first
    /// kill comes at median 560.3 s (was 477 s) — the slower Su-35 takes longer to close
    /// into a killable state. T4.1(d): every weapon that fires is banded; the R-73's 0
    /// baseline keeps its 0 floor and the previous fixed ceiling (the dead-weapon guard
    /// pins the zero-damage side — it wounded targets in the baseline). T4.1e narrowed
    /// the headroom to ±20%, re-derived here on the T4.2(a) baseline.
    /// </summary>
    public static readonly EngagementBands F22vSu35 = new()
    {
        Engagement = "F22vSu35",
        BlueKillRate = new Band { Min = 1.0, Max = 1.5 },      // baseline 1.25 (±20%)
        RedKillRate = new Band { Min = 0, Max = 0.084 },       // baseline 0.07 (0 floor: a more lopsided F-22 win is not a regression; 1.2× ceiling)
        MinKillRatio = 1.5,                                     // baseline 17.86 (a clear F-22 edge; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 448, Max = 672 },   // baseline 560.3 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.0265, Max = 0.0397 },   // baseline 0.03311 (35/1057; ±20%)
            ["R-77"] = new Band { Min = 0, Max = 0.00629 },            // baseline 0.00524 (6/1146; 0 floor, 1.2× ceiling)
            ["R-73"] = new Band { Min = 0, Max = 0.0016 },             // baseline 0 kills (0/1321) but damaging hits; 0 baseline, so the ceiling stays fixed
            ["AIM-9X"] = new Band { Min = 0, Max = 0.0195 },           // baseline 0.01625 (21/1292; 0 floor, 1.2× ceiling)
            ["gun"] = new Band { Min = 0.00055, Max = 0.00083 },       // baseline 0.00069 (70/101960; ±20%)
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

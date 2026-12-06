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
    /// F-16 vs MiG-29 (BVR) — the T4.1(b) baseline: the F-16 destroys 13, the MiG-29 1
    /// (kill ratio 13, 100 seeds). A decisive F-16 lethality edge: it stays lethal, the
    /// MiG-29 is the weaker shooter, and the edge never erodes below the 2.0 "decisive"
    /// threshold or flips. The F-16's 13 kills split 9×AIM-120D + 1×AIM-9X + 3×gun (the
    /// gun is a shared tally); the MiG-29's single kill is an R-73. The R-27 fired 578
    /// shots and wounded targets but finished none — the damaging-hit guard, not the kill
    /// count, is what says it is live. The T4.1(b) two-body gate + SARH illumination model
    /// (a live radar return, inside the ±60° gimbal) made the defender honest and retired
    /// the long shots, so the edge widened from the pre-b 2.5 to 13: the AIM-120D's
    /// fire-and-forget advantage, and the R-27's dependence on a live radar return (blinded
    /// by the F-16's jamming and the gimbal when the MiG-29 turns cold), are now modeled —
    /// not a `pk` knob. The first kill comes at median 606 s (was 469 s pre-b) because the
    /// gate enforces a realistic NEZ instead of blessing 76–86 km shots against a
    /// non-defending target — the sides must close before either can shoot. The per-weapon
    /// Pk bands pin the guidance balance (a ratio-preserving swap of the two missiles' Pk
    /// would still fail these). T4.1(d): every weapon that fires is banded — the AIM-9X
    /// gets its 0-floor band, with the dead-weapon guard pinning the zero-damage side.
    /// T4.1e narrowed the headroom to ±20%: the 50% motor cut (measured: kills 13→20,
    /// the Pk shifts 1.25–2.8×) now fails four checks — the Blue kill rate (0.2 &gt;
    /// 0.156), the AIM-120D (0.014 &gt; 0.0133), the AIM-9X (0.00296 &gt; 0.0028), and
    /// the gun Pk (0.00019 &gt; 0.000084) — while the unmutated baseline stays in band.
    /// </summary>
    public static readonly EngagementBands F16vMig29 = new()
    {
        Engagement = "F16vMig29",
        BlueKillRate = new Band { Min = 0.104, Max = 0.156 },  // baseline 0.13 (±20%)
        RedKillRate = new Band { Min = 0, Max = 0.012 },       // baseline 0.01 (0 floor: a more lopsided F-16 win is not a regression; 1.2× ceiling)
        MinKillRatio = 2.0,                                     // baseline 13 (the documented ≥2× expectation; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 485, Max = 727 },   // baseline 606.1 s (±20%; NEZ-bound: the gate requires closing to a realistic NEZ, not the old 76–86 km bug)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.0088, Max = 0.0133 },  // baseline 0.01108 (9/812; ±20%)
            ["R-27"] = new Band { Min = 0, Max = 0.02 },             // baseline 0 kills (0/578) but damaging hits — the guard pins the zero-damage side; 0 baseline, so the ceiling stays fixed
            ["R-73"] = new Band { Min = 0, Max = 0.0018 },           // baseline 0.00151 (1/661; 0 floor, 1.2× ceiling)
            ["AIM-9X"] = new Band { Min = 0, Max = 0.0028 },         // baseline 0.00236 (1/423; 0 floor, 1.2× ceiling)
            ["gun"] = new Band { Min = 0.000056, Max = 0.000084 },   // baseline 0.000069 (3/43367; ±20%)
        },
    };

    /// <summary>
    /// Spitfire vs Bf 109 (WWII dogfight) — the measured baseline (100 seeds): the
    /// Spitfire destroys 170, the Bf 109 92 (kill ratio 1.85), but the Spitfire loses
    /// more airframes overall (170 killed + 164 crashed vs 92 + 6) — it trades at a net
    /// loss. The measured ratio is more lopsided than the historical near-parity
    /// expectation; the drivers (the Spitfire's 6× gun-ammo load, 2400 vs 410 rounds,
    /// and its longer fuel endurance, 850 s vs 740 s usable) are analyzed in
    /// <c>docs/validation.md</c>. The bands pin the measured baseline: the Spitfire
    /// edge must persist (a flip to Bf 109 dominance fails), and a *more* lopsided
    /// ratio is caught by the kill-rate bands, not by a ratio upper bound. T4.1e
    /// narrowed the headroom to ±20%; the gun-only engagement is byte-identical under
    /// the motor mutation (no missiles in the era), so the narrowing only tightens its
    /// drift sensitivity.
    /// </summary>
    public static readonly EngagementBands SpitfirevBf109 = new()
    {
        Engagement = "SpitfirevBf109",
        BlueKillRate = new Band { Min = 1.36, Max = 2.04 },    // baseline 1.70 (±20%)
        RedKillRate = new Band { Min = 0.73, Max = 1.10 },     // baseline 0.92 (±20%)
        MinKillRatio = 1.2,                                     // baseline 1.85 (the Spitfire edge must persist; no upper bound)
        BlueMustNotLose = false,                                // the Spitfire wins 51 of 100 battles — the ratio band pins the direction
        TimeToFirstKill = new Band { Min = 94, Max = 141 },    // baseline 117.8 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["gun"] = new Band { Min = 0.00075, Max = 0.00113 }, // baseline 0.00094 (262/278170; ±20%)
        },
    };

    /// <summary>
    /// F-22 vs Su-35S (stealth BVR) — the T4.1(b) baseline: the F-22 destroys 31, the
    /// Su-35 6 (kill ratio 5.17, 100 seeds). The T4.1(b) two-body gate *widened* the edge
    /// from the pre-b 2.17 to 5.17: the honest NEZ retires the Su-35's long shots more than
    /// the stealthy F-22's, because the F-22 sees and shoots first and the Su-35 has to
    /// close into a defended envelope; the SARH R-77 (the Su-35's BVR) is further weakened
    /// by its dependence on a live radar return (blinded by the F-22's jamming and the
    /// gimbal when the Su-35 turns cold). The F-22 still wins decisively (29 of 100
    /// battles, never loses the aggregate). The F-22's kills split 21×AIM-120D + 8×AIM-9X
    /// + 3×gun; the Su-35's 6 split 4×R-77 + 1×R-73 + 1×gun. The gun Pk fell (0.00023→
    /// 0.00006) because the changed missile flow leaves fewer targets in a gunnable state —
    /// the band is re-anchored to the new measured baseline. The "decisive" threshold is
    /// set at 1.5 (not the F-16's 2.0) to hold a clear F-22 advantage with headroom.
    /// T4.1e narrowed the headroom to ±20%: the 50% motor cut (measured: kills 31→35,
    /// the Pk shifts 0.33–3.15×) now fails three checks — the AIM-120D (0.0314 &gt;
    /// 0.0279), the R-73 (0.00413 &gt; 0.0016), and the gun Pk (0.00009 &gt;
    /// 0.000072) — while the unmutated baseline stays in band.
    /// </summary>
    public static readonly EngagementBands F22vSu35 = new()
    {
        Engagement = "F22vSu35",
        BlueKillRate = new Band { Min = 0.248, Max = 0.372 },  // baseline 0.31 (±20%)
        RedKillRate = new Band { Min = 0, Max = 0.072 },       // baseline 0.06 (0 floor: a more lopsided F-22 win is not a regression; 1.2× ceiling)
        MinKillRatio = 1.5,                                     // baseline 5.17 (a clear F-22 edge; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 382, Max = 573 },   // baseline 477.3 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.0186, Max = 0.0279 }, // baseline 0.02328 (21/902; ±20%)
            ["R-77"] = new Band { Min = 0, Max = 0.0059 },          // baseline 0.00488 (4/819; 0 floor, 1.2× ceiling)
            ["R-73"] = new Band { Min = 0, Max = 0.0016 },          // baseline 0.00131 (1/764; 0 floor, 1.2× ceiling)
            ["AIM-9X"] = new Band { Min = 0, Max = 0.012 },         // baseline 0.00996 (8/803; 0 floor, 1.2× ceiling)
            ["gun"] = new Band { Min = 0.000048, Max = 0.000072 },  // baseline 0.00006 (3/49770; ±20%)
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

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
/// <c>--validate</c> mode (which prints both groups, anchors first). T4.2(a), T4.2(b),
/// T4.2(c), and T4.2(d) each re-derived the bands on their new baselines (the same ±20%
/// rule, character-preserving). T4.2(c) (the turn model) moved the BVR baselines most
/// where the new altitude-dependent sustained turn and the AoA-limited instantaneous turn
/// bite: the F-16's BVR edge shrank to just under the old 2× threshold (2.23 → 1.91) as
/// the gun's turn-dependent opening narrowed, and the F-22 edge held (3.12 → 3.18).
/// T4.2(d) (the WWII re-calibration) moved only the SpitfirevBf109 baseline — the
/// re-derivation touches only the eight prop files, so the two jet engagements stand:
/// the dogfight's edge settled at a slight Spitfire edge (1.16 → 1.22 — inside the
/// historical near-parity band) with both sides killing more (334/288 → 430/353) and
/// the gun Pk rising 0.00113 → 0.00218 (the rate-weighted representative round is more
/// lethal per round; it now sits above the best published WWII rounds-per-kill figure —
/// a documented model gap, not an anchor edit).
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
/// <para>T4.2(c) re-derivation: the turn model (the altitude-dependent sustained turn,
/// the AoA-limited instantaneous turn) moved the baselines most where the new limits
/// bite: the WWII dogfight's ratio flipped back to a slight Spitfire edge (0.92 → 1.16 —
/// the better-turning Spitfire in denser air outweighs the Bf 109's speed/altitude
/// advantage, which the thin-air turn penalty erodes), the F-16's BVR edge shrank to just
/// under the old 2× threshold (2.23 → 1.91) as the gun's turn-dependent opening
/// narrowed, and the F-22's edge held (3.12 → 3.18). One guard-state change: the R-27,
/// a dead weapon on the T4.2(b) baseline (828 shots, zero damaging hits), is live again
/// on the T4.2(c) baseline — 0 kills, but its gate-reach shots wound at least one target
/// (the MiG-29's turn authority is weaker at altitude, so the R-27 actually catches up) —
/// so the dead-weapon guard no longer fires on the unmutated model and the canary's
/// expected-guard-failure set is empty again.</para>
/// </summary>
public static class ValidationBands
{
    /// <summary>
    /// F-16 vs MiG-29 (BVR) — the T4.2(c) baseline: the F-16 destroys 314, the MiG-29
    /// 164 (kill ratio 1.91, 100 seeds). The turn model shrank the T4.2(b) 2.23 edge to
    /// just under the documented 2× threshold: the gun's turn-dependent opening narrowed
    /// (gun kills 638 → 439) as the MiG-29's turn authority weakened at altitude, and
    /// the MiG-29's gun threat shrank with it (Red kills 209 → 164) — still a decisive
    /// F-16 edge, and the direction pin holds (72 of 100 battles won, 13 lost). The
    /// documented ≥2× expectation is now a known anchor gap (1.91 sits just under the
    /// anchor floor of 2); the guard keeps a decisive-edge floor of 1.5. The first kill
    /// comes slightly later (median 437.2 s, was 419.8), and no battle ends decisively
    /// (was 11: the wings no longer get wiped out — the gun's opening narrowed). The
    /// R-27 is no longer a dead weapon on this baseline: 0 kills, but its gate-reach
    /// shots wound at least one target (the MiG-29's turn is weaker at altitude, so the
    /// R-27 actually catches up), so the dead-weapon guard no longer fires on the
    /// unmutated model. T4.1e ±20% headroom, re-derived on the T4.2(c) baseline; the
    /// zero-kill R-27 keeps its 0 floor and fixed ceiling.
    /// </summary>
    public static readonly EngagementBands F16vMig29 = new()
    {
        Engagement = "F16vMig29",
        BlueKillRate = new Band { Min = 2.512, Max = 3.768 },  // baseline 3.14 (±20%)
        RedKillRate = new Band { Min = 0, Max = 1.968 },       // baseline 1.64 (0 floor: a more lopsided F-16 win is not a regression; 1.2× ceiling)
        MinKillRatio = 1.5,                                     // baseline 1.91 (a decisive F-16 edge; the documented ≥2× is now a known anchor gap; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 349.76, Max = 524.64 }, // baseline 437.2 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.01822, Max = 0.02732 },  // baseline 0.02277 (24/1054; ±20%)
            ["R-27"] = new Band { Min = 0, Max = 0.02 },               // baseline 0 kills (0/780) — no longer a dead weapon (its gate-reach shots wound a target); 0 baseline, so the ceiling stays fixed
            ["R-73"] = new Band { Min = 0.00565, Max = 0.00847 },      // baseline 0.00706 (8/1133; ±20%)
            ["AIM-9X"] = new Band { Min = 0.00676, Max = 0.01014 },    // baseline 0.00845 (7/828; ±20%)
            ["gun"] = new Band { Min = 0.00457, Max = 0.00686 },       // baseline 0.00572 (439/76802; ±20%)
        },
    };

    /// <summary>
    /// Spitfire vs Bf 109 (WWII dogfight) — the T4.2(d) baseline (100 seeds): the
    /// Spitfire destroys 430, the Bf 109 353 (kill ratio 1.22) — the re-calibration
    /// (the sea-level-equilibrium speed convention, the rate-weighted representative
    /// round over each airframe's real guns) left a slight Spitfire edge, inside the
    /// historical near-parity band (postwar analysis: ~1:1–1.2:1; the anchor is
    /// [0.8, 2]). Both sides kill more than on the T4.2(c) baseline (334/288): the
    /// Spitfire's rep. round is now its 20 mm Hispano (more lethal than the unit-(b)
    /// .50 draft), the Bf 109's its real G-6 fit (2× 13 mm MG 131 + MG 151/20 — the
    /// 13 mm barrels pull the rate-weighted energy down), and the gun Pk rose
    /// 0.00113 → 0.00218 (783 kills in 359 890 shots — the battles are shorter, so
    /// fewer rounds fly). The first kill is about the same (median 56.1 s, was 51.1 —
    /// still below the 1-minute TTFK anchor floor), and every battle still ends
    /// decisively. The gun Pk is *above* the best published WWII rounds-per-kill
    /// figure (~460 vs 608 rounds/kill) — a documented model gap (the dispersion
    /// model is the crude part; T4.3 territory), not an anchor edit. The direction
    /// pin stays retired (the near-parity engagement has no banded side — the edge
    /// has flipped on both sides across the baselines: 1.71 → 0.92 → 1.16 → 1.22);
    /// the kill-rate bands (±20% each) and the gun Pk band carry the regression
    /// detection. T4.1e headroom, re-derived on the T4.2(d) baseline.
    /// </summary>
    public static readonly EngagementBands SpitfirevBf109 = new()
    {
        Engagement = "SpitfirevBf109",
        BlueKillRate = new Band { Min = 3.44, Max = 5.16 },     // baseline 4.30 (±20%)
        RedKillRate = new Band { Min = 2.824, Max = 4.236 },    // baseline 3.53 (±20%)
        MinKillRatio = 1.0,                                     // baseline 1.22 (a slight Spitfire edge inside the near-parity band: no decisiveness requirement; the kill-rate bands bound the ratio)
        BlueMustNotLose = false,                                // the edge is a slight Spitfire parity (430 vs 353 kills; 50 of 100 battles Spitfire-won, 30 Bf 109-won), but the pin stays retired: the near-parity engagement has no banded side, and the edge has flipped on both sides across the baselines
        TimeToFirstKill = new Band { Min = 44.88, Max = 67.32 }, // baseline 56.1 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["gun"] = new Band { Min = 0.00174, Max = 0.00262 }, // baseline 0.00218 (783/359890; ±20%)
        },
    };

    /// <summary>
    /// F-22 vs Su-35S (stealth BVR) — the T4.2(c) baseline: the F-22 destroys 350, the
    /// Su-35 110 (kill ratio 3.18, 100 seeds) — the T4.2(b) 3.12 edge held: the F-22's
    /// afterburning thrust sustains its turn even at altitude, and the Su-35's is weaker
    /// still, so the turn model's net effect on the edge is small. The missile Pk rose
    /// on three of the four weapons (AIM-120D 0.0232 → 0.0296, R-73 0.0071 → 0.0121,
    /// AIM-9X 0.0088 → 0.0135 — the turn model weakens the defender's evasive authority
    /// at altitude, so the missiles' terminal closes better) and fell on the R-77
    /// (0.0103 → 0.0078); the gun Pk fell (0.00488 → 0.00422: the WVR passes are later
    /// and shorter), and the gate agreement improved on three of the four missiles (the
    /// Su-35 evades less effectively). The F-22 still wins decisively (87 of 100
    /// battles, never loses the aggregate), and the "decisive" threshold stays at 1.5
    /// to hold a clear F-22 advantage with headroom. The first kill comes slightly
    /// later (median 481.2 s, was 459.1), and 2 battles end decisively (was 5). T4.1e
    /// ±20% headroom, re-derived on the T4.2(c) baseline; every weapon kills in the
    /// baseline, so all five get ±20% bands.
    /// </summary>
    public static readonly EngagementBands F22vSu35 = new()
    {
        Engagement = "F22vSu35",
        BlueKillRate = new Band { Min = 2.8, Max = 4.2 },       // baseline 3.5 (±20%)
        RedKillRate = new Band { Min = 0, Max = 1.32 },         // baseline 1.1 (0 floor: a more lopsided F-22 win is not a regression; 1.2× ceiling)
        MinKillRatio = 1.5,                                     // baseline 3.18 (a clear F-22 edge; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 384.96, Max = 577.44 }, // baseline 481.2 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.02364, Max = 0.03546 },  // baseline 0.02955 (32/1083; ±20%)
            ["R-77"] = new Band { Min = 0.00625, Max = 0.00937 },       // baseline 0.00781 (10/1281; ±20%)
            ["R-73"] = new Band { Min = 0.00965, Max = 0.01447 },       // baseline 0.01206 (17/1410; ±20%)
            ["AIM-9X"] = new Band { Min = 0.01078, Max = 0.01617 },     // baseline 0.01348 (15/1113; ±20%)
            ["gun"] = new Band { Min = 0.00338, Max = 0.00507 },        // baseline 0.00422 (386/91421; ±20%)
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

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
/// T4.3(a) (proportional navigation in the live <c>Steer</c>) is the fifth re-derivation:
/// PN re-aims every missile fly-out, so the two jet engagements' baselines moved (the
/// WWII dogfight is guns-only and stands byte-identical). The F-16's edge held (ratio
/// 1.91, but the kills rose 314→400 / 164→209 and the battles now end decisively 1 of
/// 100), the F-22's edge *grew* (3.18→3.81: its fire-and-forget active closes on a
/// maneuvering target better under PN), and the missile Pk fell on the AIM-120D
/// (0.02277→0.01424) while the gun Pk rose (0.00572→0.00606) — the eight modern-missile
/// Pk anchors still fail in kind (the gap T4.3(b)–(d) closes). The same ±20% rule,
/// character-preserving, on the new baseline.
/// T4.3(b) (the IR launch doctrine: the aspect-scaled seeker lock gate + the minimum
/// launch range) is the sixth: IR employment re-shaped — the refused shots are the
/// long-range head-on ones the seeker could not have locked and the point-blank ones
/// before arming — so IR launches fell and the *remaining* IR shots are the better
/// aspects (the IR Pk rose on both sides of both engagements), while the radar-missile
/// Pk moved with the re-shaped battle dynamics. The F-16's edge held (ratio 1.91→1.86)
/// and the F-22's shrank (3.81→3.28: the Su-35's own IR shots got better while its
/// radar Pk fell with the dynamics); the WWII dogfight stands byte-identical (guns-only).
/// The eight modern-missile Pk anchors still fail in kind (the gap T4.3(c)–(d) closes).
/// The same ±20% rule, character-preserving, on the new baseline.
/// T4.3(c) (damage and attrition — sensors and weapons degrade with integrity, wounded
/// missiles go inoperable, badly damaged pilots abort for home) is the seventh: the
/// attrition pulled wounded jets out of the fight, so every baseline moved and the two
/// BVR engagements' *decisive* ends fell to zero (the wounded bleed speed and altitude
/// and the battle times out instead of resolving — the Tier-4 decisive-end gap,
/// documented, not tuned away). Total kills fell on both sides of both jets (F-16
/// 359→327 / MiG-29 193→167; F-22 390→342 / Su-35 119→71 — the Su-35's killed nearly
/// in half), the F-16's edge grew (1.86→1.96) and the F-22's grew more (3.28→4.82),
/// the radar-missile Pk rose on both sides (the wounded defenders are harder to shake
/// and the merge dynamics shifted — F-16 AIM-120D 0.00999→0.01864, F-22
/// 0.02146→0.04307), the IR Pk fell on both (the wounded launchers lose lock aspect
/// and the serviceability gate grounds the worst-wounded — F-16 AIM-9X
/// 0.00784→0.00376, F-22 0.02092→0.00706), and the close-range weapons fire less (the
/// aborts pull jets out of the merge: F-16 gun shots 93 718→80 872). The WWII
/// dogfight's baseline moved for the first time since T4.2(d): the gun rate now degrades
/// with integrity, so even the guns-only era is no longer frozen across combat-model
/// units (it stays byte-identical under the missile-motor mutation — no missiles fly
/// there) — 430/353 → 420/314 (ratio 1.22→1.34, still inside the near-parity anchor)
/// and the gun Pk 0.00218→0.00214. The eight modern-missile Pk anchors still fail in kind (the gap
/// T4.3(d) closes). The same ±20% rule, character-preserving, on the new baseline.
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
    /// F-16 vs MiG-29 (BVR) — the T4.3(c) baseline: the F-16 destroys 327, the MiG-29
    /// 167 (kill ratio 1.96, 100 seeds). Damage and attrition re-shaped the battle:
    /// wounded jets see less, shoot less (the serviceability gate and the degraded gun
    /// rate), and abort below 0.35 integrity — so the close-range weapons fire less
    /// (the AIM-9X 893→797, the R-73 1 169→1 049, the gun 93 718→80 872 shots) and
    /// the total kills fell on both sides (359/193 → 327/167). The edge grew
    /// (1.86→1.96 — the documented ≥2× expectation stays a known anchor gap; the
    /// guard keeps its decisive-edge floor of 1.5), but *no* battle ends decisively
    /// inside the cap any more (was 1; the wounded bleed out and the battle times out:
    /// 70W / 14L / 16T by kills). The first kill comes at about the same time (median
    /// 403.6 s, was 407.3). The radar-missile Pk rose (the AIM-120D 0.00999→0.01864,
    /// 10/1 001→17/912 — the wounded defenders are harder to shake and the merge
    /// dynamics shifted, a chaotic downstream effect), the IR Pk fell (the AIM-9X
    /// 0.00784→0.00376, 7/893→3/797; the R-73 0.00684→0.00667, 8/1 169→7/1 049 — the
    /// wounded launchers lose lock aspect and the serviceability gate grounds the
    /// worst-wounded), and the gun Pk rose slightly (0.00562→0.00577: 527→467 kills in
    /// fewer shots). The R-27 is still not a dead weapon (0 kills in 707 shots, but
    /// its gate-reach shots wound a target). T4.1e ±20% headroom, re-derived on the
    /// T4.3(c) baseline; the zero-kill R-27 keeps its 0 floor and fixed ceiling.
    /// </summary>
    public static readonly EngagementBands F16vMig29 = new()
    {
        Engagement = "F16vMig29",
        BlueKillRate = new Band { Min = 2.616, Max = 3.924 },    // baseline 3.27 (±20%)
        RedKillRate = new Band { Min = 0, Max = 2.004 },         // baseline 1.67 (0 floor: a more lopsided F-16 win is not a regression; 1.2× ceiling)
        MinKillRatio = 1.5,                                     // baseline 1.96 (a decisive F-16 edge; the documented ≥2× is a known anchor gap; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 322.88, Max = 484.32 }, // baseline 403.6 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.01491, Max = 0.02237 },  // baseline 0.01864 (17/912; ±20%)
            ["R-27"] = new Band { Min = 0, Max = 0.02 },               // baseline 0 kills (0/707) — not a dead weapon (its gate-reach shots wound a target); 0 baseline, so the ceiling stays fixed
            ["R-73"] = new Band { Min = 0.00534, Max = 0.00801 },      // baseline 0.00667 (7/1049; ±20%)
            ["AIM-9X"] = new Band { Min = 0.00301, Max = 0.00452 },    // baseline 0.00376 (3/797; ±20%)
            ["gun"] = new Band { Min = 0.00462, Max = 0.00693 },       // baseline 0.00577 (467/80872; ±20%)
        },
    };

    /// <summary>
    /// Spitfire vs Bf 109 (WWII dogfight) — the T4.3(c) baseline (100 seeds): the
    /// Spitfire destroys 420, the Bf 109 314 (kill ratio 1.34) — the dogfight moved
    /// for the first time since T4.2(d): the gun rate now degrades with integrity
    /// (T4.3(c)), so the battles are no longer mutation-invariant. The edge settled at
    /// a slight Spitfire edge (1.22→1.34 — still inside the historical near-parity
    /// band; the anchor is [0.8, 2]), both sides kill slightly less (430/353 →
    /// 420/314 — the damaged guns fire slower and the wounded abort), the gun Pk
    /// dipped 0.00218→0.00214 (734 kills in 342 830 shots — fewer rounds fly per
    /// kill), and the first kill is about the same (median 56.2 s, was 56.1 — still
    /// below the 1-minute TTFK anchor floor). Every battle still ends decisively, and
    /// the attrition shows: 171 Blue / 318 Red jets land (the damage aborts fly them
    /// home) and 150 Blue / 11 Red crash. The gun Pk is *above* the best published
    /// WWII rounds-per-kill figure (~467 vs 608 rounds/kill) — a documented model gap
    /// (the dispersion model is the crude part; T4.3 territory), not an anchor edit.
    /// The direction pin stays retired (the near-parity engagement has no banded side
    /// — the edge has flipped on both sides across the baselines: 1.71 → 0.92 → 1.16
    /// → 1.22 → 1.34); the kill-rate bands (±20% each) and the gun Pk band carry the
    /// regression detection. T4.1e headroom, re-derived on the T4.3(c) baseline.
    /// </summary>
    public static readonly EngagementBands SpitfirevBf109 = new()
    {
        Engagement = "SpitfirevBf109",
        BlueKillRate = new Band { Min = 3.36, Max = 5.04 },     // baseline 4.20 (±20%)
        RedKillRate = new Band { Min = 2.512, Max = 3.768 },    // baseline 3.14 (±20%)
        MinKillRatio = 1.0,                                     // baseline 1.34 (a slight Spitfire edge inside the near-parity band: no decisiveness requirement; the kill-rate bands bound the ratio)
        BlueMustNotLose = false,                                // the edge is a slight Spitfire parity (420 vs 314 kills; 59 of 100 battles Spitfire-won, 25 Bf 109-won), but the pin stays retired: the near-parity engagement has no banded side, and the edge has flipped on both sides across the baselines
        TimeToFirstKill = new Band { Min = 44.96, Max = 67.44 }, // baseline 56.2 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["gun"] = new Band { Min = 0.00171, Max = 0.00257 }, // baseline 0.00214 (734/342830; ±20%)
        },
    };

    /// <summary>
    /// F-22 vs Su-35S (stealth BVR) — the T4.3(c) baseline: the F-22 destroys 342, the
    /// Su-35 71 (kill ratio 4.82, 100 seeds) — the F-22's edge *grew* (3.28→4.82):
    /// the attrition hurt the Su-35 far more (119→71 kills — its wounded jets see less
    /// and abort) than the F-22 (390→342), while the F-22's first-look advantage lets
    /// it keep shooting into a degrading fight. The radar Pk rose on both sides (the
    /// AIM-120D 0.02146→0.04307, 23/1 072→41/952; the R-77 0.01055→0.01098,
    /// 13/1 232→12/1 093 — the wounded defenders are harder to shake), the IR Pk fell
    /// on the F-22 side (the AIM-9X 0.02092→0.00706, 25/1 195→7/992 — the wounded
    /// launchers lose lock aspect) and rose on the Su-35's (the R-73
    /// 0.00873→0.01086, 12/1 375→11/1 013), and the gun Pk dipped (0.00444→0.00401:
    /// 342 kills in 85 302 shots — the degraded gun rate and fewer merges). The first
    /// kill comes slightly sooner (median 464.4 s, was 482.9), and *no* battle ends
    /// decisively inside the cap any more (was 1; 90W / 2L / 8T by kills). The F-22
    /// still wins decisively (never loses the aggregate), and the "decisive" threshold
    /// stays at 1.5. T4.1e ±20% headroom, re-derived on the T4.3(c) baseline; every
    /// weapon kills in the baseline, so all five get ±20% bands.
    /// </summary>
    public static readonly EngagementBands F22vSu35 = new()
    {
        Engagement = "F22vSu35",
        BlueKillRate = new Band { Min = 2.736, Max = 4.104 },    // baseline 3.42 (±20%)
        RedKillRate = new Band { Min = 0, Max = 0.852 },         // baseline 0.71 (0 floor: a more lopsided F-22 win is not a regression; 1.2× ceiling)
        MinKillRatio = 1.5,                                     // baseline 4.82 (a clear F-22 edge; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 371.52, Max = 557.28 }, // baseline 464.4 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.03445, Max = 0.05168 },  // baseline 0.04307 (41/952; ±20%)
            ["R-77"] = new Band { Min = 0.00878, Max = 0.01317 },      // baseline 0.01098 (12/1093; ±20%)
            ["R-73"] = new Band { Min = 0.00869, Max = 0.01303 },      // baseline 0.01086 (11/1013; ±20%)
            ["AIM-9X"] = new Band { Min = 0.00565, Max = 0.00847 },    // baseline 0.00706 (7/992; ±20%)
            ["gun"] = new Band { Min = 0.00321, Max = 0.00481 },      // baseline 0.00401 (342/85302; ±20%)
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

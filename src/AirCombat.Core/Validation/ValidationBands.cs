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
/// Pk anchors still fail in kind (the Tier-4 exit work owns the gap). The same ±20% rule,
/// character-preserving, on the new baseline.
/// T4.3(b) (the IR launch doctrine: the aspect-scaled seeker lock gate + the minimum
/// launch range) is the sixth: IR employment re-shaped — the refused shots are the
/// long-range head-on ones the seeker could not have locked and the point-blank ones
/// before arming — so IR launches fell and the *remaining* IR shots are the better
/// aspects (the IR Pk rose on both sides of both engagements), while the radar-missile
/// Pk moved with the re-shaped battle dynamics. The F-16's edge held (ratio 1.91→1.86)
/// and the F-22's shrank (3.81→3.28: the Su-35's own IR shots got better while its
/// radar Pk fell with the dynamics); the WWII dogfight stands byte-identical (guns-only).
/// The eight modern-missile Pk anchors still fail in kind (the Tier-4 exit work owns the
/// gap).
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
/// and the gun Pk 0.00218→0.00214. The eight modern-missile Pk anchors still fail in kind
/// (T4.3(d) narrowed the radar Pks but did not close them — the terminal Pk roll is the
/// limiter; the Tier-4 exit work owns the gap). The same ±20% rule, character-preserving, on the new baseline.
/// T4.3(d) (beam/notch evasion — a pilot evading a radar-guided missile flies its line of
/// sight perpendicular and holds it) is the eighth: the notch is the classic counter to a
/// Doppler/PN seeker — at the beam the radial velocity the seeker needs collapses toward
/// zero and the PN command dies with it — so the radar-missile Pk fell on both sides of
/// both jets and the battles lean on the guns (F-16 327/167 → 256/125, ratio 1.96→2.05 —
/// the F-16's edge crosses the documented ≥2× anchor floor for the first time since
/// T4.2(c) opened the gap; F-22 342/71 → 286/52, ratio 4.82→5.5 — the F-22's edge grew
/// too: the Su-35's radar missiles are notched just as hard). The IR Pk is untouched by
/// the mechanism (a defender does not notch a heat seeker) and moves only with the
/// re-shaped dynamics — in opposite directions on the two jets (the F-16's AIM-9X rose
/// 0.00376→0.00598; the F-22's AIM-9X fell 0.00706→0.00343 and its R-73
/// 0.01086→0.00558). The WWII dogfight stands byte-identical (guns-only; no missiles).
/// The eight modern-missile Pk anchors still fail in kind (0–0.026 against the 0.1 floor —
/// the terminal Pk roll, not the guidance law, is the limiter; the Tier-4 exit work owns
/// it), but
/// the F-16's kill-ratio anchor — the last non-Pk anchor gap of the BVR legs — now passes
/// (2.05 ≥ 2.0). The same ±20% rule, character-preserving, on the new baseline.
/// C1 (the weapons-expended RTB + the extended modern cap) is the tenth re-derivation
/// (the ninth was the Tier-4 exit, W2.0–W6 — its chronicle is in validation-history.md) —
/// and the first that changes *how the battle ends*, not just how it is fought. The
/// decisive-end counts had been carried forward as "0" through T4.3(d) and the Tier-4
/// exit without re-measurement; the C1 investigation re-measured the Tier-4 exit baseline
/// and found the truth: 4 of 100 F16vMig29 and 2 of 100 F22vSu35 battles end decisively
/// (true wipeouts — e.g. F16 seed 1003, a Red wipeout at 661.8 s), not 0. The gap was real
/// but small, and its binding constraint was timing: the 400 km box puts the home leg at
/// ~226 km, which the 1000 s cap never allows, and a jet that has expended its last
/// air-to-air weapon keeps ghosting (no weapons-expended exit). C1 gives the battle a
/// reason to end — a dry jet (no missiles and no gun rounds; anti-radiation rounds are SEAD
/// ground weapons and do not count) RTBs and flies home, deferring while its last shot is
/// still in the air — and the two modern caps rise to 25 000 ticks (2500 s) so the home leg
/// completes. The decisive ends jump to 88/100 (F16vMig29) and 46/100 (F22vSu35); the WWII
/// dogfight stays at 100/100 (its props already land on fuel exhaustion; gun-dry RTB
/// reinforces it). The extended cap also lengthens the unresolved fights, so the kills rise
/// on both modern legs (F-16 368/159 → 383/156, ratio 2.31 → 2.46; F-22 401/87 → 499/125,
/// ratio 4.61 → 3.99 — the Su-35's kills rise 44% as its battles run longer) and the WWII
/// kills move (420/314 → 436/295 — gun-dry RTB pulls the spent wing home). The median
/// time-to-first-kill is unchanged on all three legs (the opening exchanges are identical —
/// the RTB policy only bites after the weapons are spent, which is after the first kill).
/// The same ±20% rule, character-preserving, on the new baseline.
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
    /// F-16 vs MiG-29 (BVR) — the C1 baseline: the F-16 destroys 383, the MiG-29
    /// 156 (kill ratio 2.46, 100 seeds). C1 (the weapons-expended RTB + the extended
    /// 25 000-tick cap) changed how the battle ends, not just how it is fought: the decisive
    /// ends jump from the re-measured Tier-4 exit truth of 4/100 to 88/100 (a dry jet flies
    /// home and lands; the longer cap lets the ~226 km home leg complete). The extended cap
    /// also lengthens the unresolved fights, lifting the kills modestly (368/159 → 383/156)
    /// and the F-16's edge (2.31 → 2.46 — the documented ≥2× anchor still passes). The median
    /// time-to-first-kill is unchanged (408.6 s — the opening exchanges are identical; the
    /// RTB policy only bites after the weapons are spent). The missile Pks move with the
    /// re-shaped dynamics: the AIM-120D 0.05718 → 0.05666, the AIM-9X 0.06355 → 0.06226, the
    /// R-73 0.02063 → 0.02052, the gun 0.00528 → 0.00518 (the R-27 stays at 0 kills, 0/618 —
    /// still not a dead weapon, its gate-reach shots wound a target). The five modern Pk
    /// anchors still fail in kind (the terminal Pk roll against a defending target is the
    /// limiter — the residual Tier-4 gap, decision point 4). 79W / 7L / 14T by kills. The
    /// same ±20% rule, character-preserving, on the new baseline; the zero-kill R-27 keeps
    /// its 0 floor and fixed ceiling.
    /// </summary>
    public static readonly EngagementBands F16vMig29 = new()
    {
        Engagement = "F16vMig29",
        BlueKillRate = new Band { Min = 3.064, Max = 4.596 },    // baseline 3.83 (±20%)
        RedKillRate = new Band { Min = 0, Max = 1.872 },          // baseline 1.56 (0 floor: a more lopsided F-16 win is not a regression; 1.2× ceiling)
        MinKillRatio = 1.5,                                      // baseline 2.46 (a decisive F-16 edge; the documented ≥2× anchor passes; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 326.88, Max = 490.32 }, // baseline 408.6 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.04533, Max = 0.06799 },  // baseline 0.05666 (54/953; ±20%)
            ["R-27"] = new Band { Min = 0, Max = 0.02 },               // baseline 0 kills (0/618) — not a dead weapon (its gate-reach shots wound a target); 0 baseline, so the ceiling stays fixed
            ["R-73"] = new Band { Min = 0.01642, Max = 0.02462 },      // baseline 0.02052 (19/926; ±20%)
            ["AIM-9X"] = new Band { Min = 0.04981, Max = 0.07471 },    // baseline 0.06226 (49/787; ±20%)
            ["gun"] = new Band { Min = 0.00414, Max = 0.00622 },       // baseline 0.00518 (417/80426; ±20%)
        },
    };

    /// <summary>
    /// Spitfire vs Bf 109 (WWII dogfight) — the C1 baseline (100 seeds), the gun-only
    /// engagement: the Spitfire destroys 436, the Bf 109 295 (kill ratio 1.48). C1 moves this
    /// leg for the first time since T4.3(c): the gun-dry RTB pulls a props wing that has spent
    /// its gun ammo home (it lands instead of ghosting), so the kills move (420/314 → 436/295 —
    /// the Spitfire's edge grows slightly, 1.34 → 1.48, still inside the near-parity anchor)
    /// and every battle ends decisively (100/100 — the props already land on fuel exhaustion;
    /// the gun-dry RTB reinforces it). The gun Pk is essentially unchanged (0.00200 → 0.00201 —
    /// the C1 policy does not touch per-round lethality), still *above* the best published
    /// WWII rounds-per-kill figure (498 vs 608 rounds/kill) — a documented model gap (the
    /// marginal-hit damage semantics: every path within the 20 m sweep deals full round damage,
    /// and the hit miss-distance p50 is 14.6 m), not an anchor edit; C2 owns closing it. The
    /// TTFK is unchanged at 56.2 s (still below the 1-minute anchor floor — the gun-lethal
    /// opening exchanges). The direction pin stays retired (the near-parity engagement has no
    /// banded side — the edge has flipped on both sides across the baselines: 1.71 → 0.92
    /// → 1.16 → 1.22 → 1.34 → 1.48); the kill-rate bands (±20% each) and the gun Pk band carry
    /// the regression detection. The same ±20% rule, character-preserving, on the new baseline.
    /// </summary>
    public static readonly EngagementBands SpitfirevBf109 = new()
    {
        Engagement = "SpitfirevBf109",
        BlueKillRate = new Band { Min = 3.488, Max = 5.232 },     // baseline 4.36 (±20%)
        RedKillRate = new Band { Min = 2.36, Max = 3.54 },        // baseline 2.95 (±20%)
        MinKillRatio = 1.0,                                     // baseline 1.48 (a slight Spitfire edge inside the near-parity band: no decisiveness requirement; the kill-rate bands bound the ratio)
        BlueMustNotLose = false,                                // the edge is a slight Spitfire parity (436 vs 295 kills; 63 of 100 battles Spitfire-won, 19 Bf 109-won), but the pin stays retired: the near-parity engagement has no banded side, and the edge has flipped on both sides across the baselines
        TimeToFirstKill = new Band { Min = 44.96, Max = 67.44 }, // baseline 56.2 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["gun"] = new Band { Min = 0.00161, Max = 0.00241 }, // baseline 0.00201 (731/362881; ±20%)
        },
    };

    /// <summary>
    /// F-22 vs Su-35S (stealth BVR) — the C1 baseline: the F-22 destroys 499, the
    /// Su-35 125 (kill ratio 3.99, 100 seeds). C1's decisive-end fix lands hardest here: the
    /// re-measured Tier-4 exit truth was 2/100, and C1 (the weapons-expended RTB + the
    /// extended 25 000-tick cap) lifts it to 46/100. The extended cap also lengthens the
    /// stealth BVR fight — the Su-35's own shots get more time to land, so its kills rise
    /// sharply (87 → 125, +44%) against the F-22's (401 → 499, +24%), and the F-22's edge
    /// settles from 4.61 to 3.99 (still decisive — the ≥1.5 anchor passes; the F-22 never
    /// loses the aggregate). The median time-to-first-kill is unchanged (483.6 s). The missile
    /// Pks move with the re-shaped dynamics: the AIM-120D 0.10491 → 0.10009 (the ≥0.1 anchor
    /// still passes), the AIM-9X 0.061 → 0.06715, the R-73 0.00951 → 0.01124, the R-77
    /// 0.0264 → 0.02655, the gun 0.00382 → 0.00409 (the ≤1/200 anchor still passes). The
    /// three missile Pk anchors still fail in kind (AIM-9X, R-73, R-77 below the 0.1 floor —
    /// the terminal Pk roll against a defending target is the limiter; decision point 4).
    /// 96W / 1L / 3T by kills. The same ±20% rule, character-preserving, on the new baseline;
    /// every weapon kills in the baseline, so all five get ±20% bands.
    /// </summary>
    public static readonly EngagementBands F22vSu35 = new()
    {
        Engagement = "F22vSu35",
        BlueKillRate = new Band { Min = 3.992, Max = 5.988 },    // baseline 4.99 (±20%)
        RedKillRate = new Band { Min = 0, Max = 1.5 },            // baseline 1.25 (0 floor: a more lopsided F-22 win is not a regression; 1.2× ceiling)
        MinKillRatio = 1.5,                                      // baseline 3.99 (a clear F-22 edge; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 386.88, Max = 580.32 }, // baseline 483.6 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.08007, Max = 0.12011 },  // baseline 0.10009 (108/1079; ±20%)
            ["R-77"] = new Band { Min = 0.02124, Max = 0.03186 },      // baseline 0.02655 (33/1243; ±20%)
            ["R-73"] = new Band { Min = 0.00899, Max = 0.01349 },      // baseline 0.01124 (15/1334; ±20%)
            ["AIM-9X"] = new Band { Min = 0.05372, Max = 0.08058 },    // baseline 0.06715 (74/1102; ±20%)
            ["gun"] = new Band { Min = 0.00327, Max = 0.00491 },       // baseline 0.00409 (394/96218; ±20%)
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

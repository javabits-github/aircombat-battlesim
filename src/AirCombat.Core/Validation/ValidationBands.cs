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
/// C2 (the marginal-hit gun damage — a round's damage scales with how close its path
/// actually came: full inside the 8 m lethal radius, tapering linearly to zero at the
/// 20 m sweep edge; the gun-side analogue of the missile's T2.2 miss-distance lethality)
/// is the eleventh re-derivation. Every gun burst now deals less damage on average (the
/// old model dealt full round damage for every path inside the 20 m sweep; the measured
/// hit miss-distance p50 is 11–15 m), so gun Pk fell 38–44% on all three legs — and the
/// two gun anchors close: the WWII dogfight's 0.00201 → 0.00125 (inside the 1/600
/// ceiling) and the F-16's 0.00518 → 0.00317 (inside the 1/200 ceiling); the F-22's
/// 0.00409 → 0.0023 stays inside. The re-shaped dynamics move everything else: the WWII
/// kills fall (436/295 → 349/207 — the ratio 1.48 → 1.69 stays inside the near-parity
/// anchor; the decisive ends stay 100/100) and its TTFK moves 56.2 → 57.7 s — still under
/// the 60 s floor, a documented residual (the design-space sweep — 5 m lethal radius,
/// quadratic taper, hard cutoff — moves the median ~2 s at most before the exchange
/// balance breaks: the first kill is pass-geometry limited, not damage limited); the
/// F-16's edge grows (2.46 → 3.12) and its R-27 is a dead weapon again (641 shots, 0
/// damaging hits — the C1 "live" state was dynamics-dependent); the F-22's decisive ends
/// fall 46 → 27 (fewer gun kills, fewer wipeouts) and its AIM-120D slips 0.10009 →
/// 0.09109 — the ≥0.1 anchor re-opens 9% below the floor (dynamics coupling, documented).
/// The same ±20% rule, character-preserving, on the new baseline.
/// C4 (the combined-arms validation — the F-15EX strike package vs SAM network) is the
/// twelfth re-derivation and the first *combined-arms* leg: the one-sided engagement
/// (Red fields ground units only) brings two new banded quantities — the ground-kill
/// rate (the SEAD mission metric, sites destroyed per battle) and the one-sided kill
/// tallies. Its baseline is structurally lopsided on the air side (Blue kills 0 aircraft
/// — there are no Red aircraft to kill — so the Blue kill-rate band is the structural
/// [0, 0] pin of the one-sidedness), and the measured exchange is thin on both sides:
/// the package destroys exactly one site per battle (the fixed SAM battery — the only
/// emitter reliably inside the placeholder ARM's 40 km seeker acquisition along the
/// route; the EW radar and the roaming mobile SAM stay out of reach) at a cost of
/// 0.14 aircraft per battle. The ARM Pk (0.0625) is reachability-limited, not Pk-
/// limited (87% of ARM shots terrain-impact: the 150 km launch envelope vs the 40 km
/// seeker acquisition, no midcourse update for ground emitters) — the C5 gap, banded
/// here as measured and anchored against the published Desert Storm HARM record.
/// The same ±20% rule, character-preserving, on the new baseline.
/// C5 (the named HARM content — AGM-88C/E + Kh-31P replacing the placeholder ARM, plus
/// the CBU-87/Mk-82 bombs) is the thirteenth re-derivation and the first that rewrites
/// an engagement's *character*: the C4 reachability fix (seeker range = launch range)
/// at Mach 2.5 turns the F15ExvSamNetwork leg into stand-off suppression — the salvo
/// goes out at 110–148 km, the first AGM-88C kills the fixed battery while the package
/// is still ~40 km away, and the battery never fires (0 of 8 missiles). The Red kill
/// rate goes 0.14 → 0 (the [0, 0] pin — the 0-baseline precedent: it pins, it does not
/// widen), the SAM band drops (the SAM never fires), and the TTFK band drops (no
/// aircraft kill in any battle). The AGM-88C Pk (0.0625 — 100/1600) lands exactly in
/// the C4 ARM band: the same effectiveness under its real name, so the band survives
/// the re-key. The AGM-88E fires 1600× with 0 damaging hits — salvo overkill (the
/// battery died to the C's first, so every E re-targets a distant emitter and attrites)
/// — exempted by the dead-weapon guard's new <c>TargetLost</c> evidence (a shot whose
/// launch designation was destroyed by a sibling kill is overkill, not a dead flyout;
/// any shot that faced a surviving target still trips the guard, so the zeroed-motor
/// mutation canary stays detectable — non-ARM missiles never diverge from their launch
/// designation). The ground-kill rate is unchanged (1.0 sites/battle — the EW radar and
/// the mobile SAM survive). All 100 battles are identical: 100/100 decisive ("Blue
/// stands down", the C1 dry-wing exit), 8/8 jets land, 0/0/100 W/L/T. The three
/// pure-air legs are untouched: no leg fields an F-15EX/Su-30SM, and the sorted catalog
/// order (the FindIr determinism fix) picks the same IR lock range it always did (R-3 →
/// AIM-9B, both 3000 — the sensors read only the lock range). The same ±20% rule,
/// character-preserving, on the new baseline — except the two 0-baseline pins.
/// C7 (the radar track quality — the scan ripple and the track confirmation riding the
/// reported fire-control quality) is the fourteenth re-derivation and the first
/// behavior-changing sensor unit since C5. The confirmation boost (+30% on a held track,
/// 6 s time constant) and the scan ripple (×0.75–1.0 over the 4 s rotation) move the
/// moments the launch gate fires, so the two BVR legs reshape: the F-16's edge grows
/// (318/102 → 338/80, ratio 3.12 → 4.23) and the F-22's too (379/94 → 394/84, ratio
/// 4.03 → 4.69) — both legs' Red kill counts fall as the better-confirmed pictures land
/// their missiles — while the WWII dogfight stands byte-identical (the props carry no
/// radar) and so does the SEAD leg (the ground-radar quality fold moves values but not
/// decisions: the salvo economics and the battery's silence are membership-driven). The
/// guard set moved once: the F-16's R-27 lands its one damaging hit of 584 shots — the
/// dead-weapon guard stops firing (the C1/C2 dynamics-dependence again: the confirmation
/// boost is what moved it). The anchor sets are unchanged (the four modern Pk anchors on
/// each BVR leg still fail in kind — the terminal Pk roll, decision point 4). The same
/// ±20% rule, character-preserving, on the new baseline.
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

    /// <summary>
    /// The ground-kill rate band (C4 combined-arms: Red ground units destroyed by Blue
    /// weapons per battle — the SEAD mission metric), or null if this engagement is not
    /// banded on it (the pure-air matchups field no ground units).
    /// </summary>
    public Band? GroundKillRate { get; init; }

    /// <summary>Per-weapon Pk bands (by weapon name), or empty if none are banded.</summary>
    public IReadOnlyDictionary<string, Band> WeaponPk { get; init; } = new Dictionary<string, Band>();
}

/// <summary>
/// The bands of the canonical engagements (T3.5; the three pure-air matchups, plus the
/// C4 combined-arms SEAD leg). The baselines they are built around are measured over
/// 100 seeds (the setup, the numbers, and the historical expectations are in
/// <c>docs/validation.md</c>).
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
    /// F-16 vs MiG-29 (BVR) — the C7 baseline: the F-16 destroys 338, the MiG-29
    /// 80 (kill ratio 4.23, 100 seeds). C7 (the radar track quality — the scan ripple +
    /// the track confirmation) rides the reported fire-control quality, so the launch gate
    /// fires on a different mix of moments and the leg reshapes: the F-16's edge grows
    /// (318/102 → 338/80, ratio 3.12 → 4.23 — the better-confirmed pictures land their
    /// missiles, and the MiG-29's own kill count and missile shots fall with it), the
    /// decisive ends rise 85 → 92, and the median time-to-first-kill holds (428.0 →
    /// 428.4 s — the first kill is still closure-limited, not sensor-limited). The
    /// missile Pks move with the dynamics: the AIM-120D 0.06485 → 0.0879 (77 kills on
    /// 876 shots — the better-confirmed shots land), the AIM-9X 0.06133 → 0.05584, the
    /// R-73 0.02505 → 0.01341; the R-27 stays at 0 kills but lands its one damaging hit
    /// of 584 shots — the dead-weapon guard stops firing (the C1/C2 dynamics-dependence
    /// again: the confirmation boost is what moved it; the zero-kill side keeps its 0
    /// floor and fixed ceiling). The gun Pk holds (0.00317 → 0.00313, inside the 1/200
    /// anchor ceiling). The four modern Pk anchors still fail in kind (the terminal Pk
    /// roll against a defending target is the limiter — the residual Tier-4 gap, decision
    /// point 4). 88W / 2L / 10T by kills. The same ±20% rule, character-preserving, on
    /// the new baseline.
    /// </summary>
    public static readonly EngagementBands F16vMig29 = new()
    {
        Engagement = "F16vMig29",
        BlueKillRate = new Band { Min = 2.704, Max = 4.056 },    // baseline 3.38 (±20%)
        RedKillRate = new Band { Min = 0, Max = 0.96 },           // baseline 0.8 (0 floor: a more lopsided F-16 win is not a regression; 1.2× ceiling)
        MinKillRatio = 1.5,                                      // baseline 4.23 (a decisive F-16 edge; the documented ≥2× anchor passes; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 342.72, Max = 514.08 }, // baseline 428.4 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.07032, Max = 0.10548 }, // baseline 0.0879 (77/876; ±20%)
            ["R-27"] = new Band { Min = 0, Max = 0.02 },               // baseline 0 kills (0/584, 1 damaging hit) — the dead-weapon guard no longer fires under C7, but the Pk is still 0: 0 baseline, so the ceiling stays fixed
            ["R-73"] = new Band { Min = 0.010728, Max = 0.016092 },   // baseline 0.01341 (12/895; ±20%)
            ["AIM-9X"] = new Band { Min = 0.044672, Max = 0.067008 }, // baseline 0.05584 (43/770; ±20%)
            ["gun"] = new Band { Min = 0.002504, Max = 0.003756 },    // baseline 0.00313 (286/91424; ±20%)
        },
    };

    /// <summary>
    /// Spitfire vs Bf 109 (WWII dogfight) — the C2 baseline (100 seeds), the gun-only
    /// engagement: the Spitfire destroys 349, the Bf 109 207 (kill ratio 1.69 — still
    /// inside the near-parity anchor). C2 (the marginal-hit gun damage) is the lever the
    /// docs always named for this leg: a round's damage now scales with how close its path
    /// came (full inside the 8 m lethal radius, tapering to zero at the 20 m sweep edge),
    /// so the gun Pk falls 0.00201 → 0.00125 — inside the 1/600 ceiling, the anchor closes
    /// (~800 rounds/kill, inside the published band: 7.7 mm ~608 best case, 30 cal ~4500).
    /// The kills fall with it (436/295 → 349/207 — the ratio 1.48 → 1.69, the Spitfire's
    /// edge grows slightly; every battle still ends decisively, 100/100). The TTFK moves
    /// 56.2 → 57.7 s — still under the 60 s anchor floor: the design-space sweep (5 m
    /// lethal radius / quadratic taper / hard cutoff) shows the first kill is pass-geometry
    /// limited, not damage limited — a documented residual, the leg's last failing anchor.
    /// The direction pin stays retired (the near-parity engagement has no banded side — the
    /// edge has flipped on both sides across the baselines: 1.71 → 0.92 → 1.16 → 1.22 →
    /// 1.34 → 1.48 → 1.69); the kill-rate bands (±20% each) and the gun Pk band carry the
    /// regression detection. The same ±20% rule, character-preserving, on the new baseline.
    /// </summary>
    public static readonly EngagementBands SpitfirevBf109 = new()
    {
        Engagement = "SpitfirevBf109",
        BlueKillRate = new Band { Min = 2.792, Max = 4.188 },     // baseline 3.49 (±20%)
        RedKillRate = new Band { Min = 1.656, Max = 2.484 },      // baseline 2.07 (±20%)
        MinKillRatio = 1.0,                                     // baseline 1.69 (a slight Spitfire edge inside the near-parity band: no decisiveness requirement; the kill-rate bands bound the ratio)
        BlueMustNotLose = false,                                // the edge is a slight Spitfire parity (349 vs 207 kills; 67 of 100 battles Spitfire-won, 18 Bf 109-won), but the pin stays retired: the near-parity engagement has no banded side, and the edge has flipped on both sides across the baselines
        TimeToFirstKill = new Band { Min = 46.16, Max = 69.24 }, // baseline 57.7 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["gun"] = new Band { Min = 0.000997, Max = 0.001495 }, // baseline 0.00125 (556/446147; ±20% — six decimals so the band does not round away)
        },
    };

    /// <summary>
    /// F-22 vs Su-35S (stealth BVR) — the C7 baseline: the F-22 destroys 394, the
    /// Su-35 84 (kill ratio 4.69, 100 seeds). C7 (the radar track quality) reshapes the
    /// leg the same way the F-16's does: the F-22's edge grows (379/94 → 394/84, ratio
    /// 4.03 → 4.69), the decisive ends rise 27 → 29, and the median time-to-first-kill
    /// rises 511.4 → 523.1 s. The missile Pks move with the dynamics: the AIM-120D
    /// 0.09109 → 0.09381 (the same 94 kills on 30 fewer shots — the ≥0.1 anchor still
    /// fails 6% below the floor, dynamics coupling, a documented gap not an anchor edit),
    /// the AIM-9X 0.05779 → 0.07156, the R-73 0.0064 → 0.01364 (double the kills on
    /// fewer shots — the re-shaped merge gives the Su-35's IR shots better aspects), the
    /// R-77 0.03585 → 0.03237; the gun Pk holds (0.0023 → 0.00224, inside the ≤1/200
    /// anchor). The four missile Pk anchors fail in kind (the terminal Pk roll against a
    /// defending target is the limiter; decision point 4). 93W / 0L / 7T by kills. The
    /// same ±20% rule, character-preserving, on the new baseline; every weapon kills in
    /// the baseline, so all five get ±20% bands.
    /// </summary>
    public static readonly EngagementBands F22vSu35 = new()
    {
        Engagement = "F22vSu35",
        BlueKillRate = new Band { Min = 3.152, Max = 4.728 },    // baseline 3.94 (±20%)
        RedKillRate = new Band { Min = 0, Max = 1.008 },          // baseline 0.84 (0 floor: a more lopsided F-22 win is not a regression; 1.2× ceiling)
        MinKillRatio = 1.5,                                      // baseline 4.69 (a clear F-22 edge; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 418.48, Max = 627.72 }, // baseline 523.1 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.075048, Max = 0.112572 }, // baseline 0.09381 (94/1002; ±20%)
            ["R-77"] = new Band { Min = 0.025896, Max = 0.038844 },     // baseline 0.03237 (38/1174; ±20%)
            ["R-73"] = new Band { Min = 0.010912, Max = 0.016368 },     // baseline 0.01364 (18/1320; ±20%)
            ["AIM-9X"] = new Band { Min = 0.057248, Max = 0.085872 },   // baseline 0.07156 (79/1104; ±20%)
            ["gun"] = new Band { Min = 0.001792, Max = 0.002688 },      // baseline 0.00224 (249/111001; ±20%)
        },
    };

    /// <summary>
    /// F-15EX strike package vs SAM network (SEAD, C5) — the C4 engagement with the named
    /// HARM content (AGM-88C/E, Kh-31P) instead of the placeholder ARM. The character is
    /// <b>stand-off suppression</b>: the salvo (8 jets × 4 ARMs, the 20 s per-emitter
    /// cooldown) goes out at 110–148 km — the AGM-88's seeker range equals its launch range
    /// (the C4 reachability fix) at Mach 2.5 — and the first AGM-88C kills the fixed battery
    /// at t≈514 s while the package is still ~40 km away. The battery never fires (0 of 8
    /// missiles: a 28 s contact window, the package outside its launch envelope at contact),
    /// so the Red kill rate is 0 across all 100 seeds — the [0, 0] pin of the one-sidedness
    /// (the structural Blue [0, 0] analogue: a 0 baseline pins, it does not widen). No
    /// aircraft kill in any battle → no time-to-first-kill to band (dropped, not zeroed).
    /// The AGM-88C Pk (0.0625 — 100 kills / 1600 shots) lands exactly in the C4 ARM band:
    /// the same effectiveness under its real name, so the band survives the re-key. The
    /// AGM-88E fires 1600× with 0 damaging hits — <b>salvo overkill</b>: the battery died to
    /// the C's first, so every E re-targets a distant emitter and attrites (the dead-weapon
    /// guard's <c>TargetLost</c> exemption, C5); unbanded, since the E's 0 Pk is an
    /// artifact of the salvo economics, not a character to pin. The Kh-31P never appears
    /// (Red fields no aircraft). The SAM band is dropped: the SAM never fires (the Vietnam
    /// anchor becomes unmeasurable — a documented gap, not an anchor edit). The ground-kill
    /// rate is unchanged from C4 (1.0 sites/battle — the EW radar and the roaming mobile SAM
    /// survive; the fixed battery is the one emitter the route kills). All 100 battles are
    /// identical: 100/100 decisive ("Blue stands down" at ~4174 s, the C1 dry-wing exit),
    /// 8/8 jets land, 0 losses, 0/0/100 W/L/T. The same ±20% rule on the new baseline; the
    /// [0, 0] Red kill-rate band is the character pin (suppression must work, losses must
    /// stay zero). Bombs: 0 released — the battle-level geometry is the binding constraint
    /// (the 9 km-altitude ballistic solution drifts ~13 km downrange; the route passes
    /// 4.5–46.6 km from the targets), the accepted caveat — the mechanism is pinned by the
    /// unit canaries (BombTests).
    /// </summary>
    public static readonly EngagementBands F15ExvSamNetwork = new()
    {
        Engagement = "F15ExvSamNetwork",
        BlueKillRate = new Band { Min = 0, Max = 0 },              // baseline 0.0 — structural: Red fields no aircraft, so Blue can never kill one (the one-sidedness pin)
        RedKillRate = new Band { Min = 0, Max = 0 },               // baseline 0.0 (0 SAM kills / 100 battles) — stand-off suppression: the battery dies before the package enters its envelope (the C5 character pin)
        MinKillRatio = 1.0,                                        // no decisiveness requirement — the one-sided engagement has no kill-ratio to band (Blue 0 / Red 0)
        BlueMustNotLose = false,                                   // the strike mission is not a dominance pin — the loss-exchange anchor (aircraft lost per site destroyed) carries the realism check
        TimeToFirstKill = null,                                    // no aircraft kill in any battle (stand-off suppression) — unmeasurable, dropped (C5)
        GroundKillRate = new Band { Min = 0.8, Max = 1.2 },        // baseline 1.0 sites/battle (the SEAD mission metric; unchanged from C4 — the EW radar + mobile SAM survive)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AGM-88C"] = new Band { Min = 0.05, Max = 0.075 },    // baseline 0.0625 (100/1600; ±20%) — the C4 ARM band survives the re-key (the same effectiveness under its real name)
        },
    };

    /// <summary>All bands, in the order of <see cref="CanonicalEngagements.All"/>.</summary>
    public static IReadOnlyList<EngagementBands> All { get; } = new[]
    {
        F16vMig29,
        SpitfirevBf109,
        F22vSu35,
        F15ExvSamNetwork,
    };

    /// <summary>The bands for the named engagement (throws if unknown).</summary>
    public static EngagementBands For(string engagement) =>
        All.Single(b => b.Engagement == engagement);
}

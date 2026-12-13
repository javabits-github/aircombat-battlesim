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
/// The Phase 4 epoch (G1 aspect RCS + G3 mass as state + H1 the air-to-air radar
/// horizon — the epoch's three behavior-changing units) is the fifteenth
/// re-derivation, and the first an *epoch boundary*: the cadence decision groups the
/// behavior-changing units into epochs and re-derives the bands once per epoch, so this
/// one carries three units' worth of model change at once. G1 (the aspect-aware RCS)
/// re-shaped the detection picture — the aspect-aware radar ranges moved the launch
/// geometry (and closed the AIM-120D ≥ 0.1 anchor on both BVR legs at 20 seeds); G3
/// (mass as state) re-shaped the flight model — derived mass, TSFC burn, store weight
/// and drag — and moved every baseline (the deterministic-battle chaos any physics
/// re-model moves); H1 (the horizon) is latent fidelity — pinned by unit test, measured
/// to move nothing (the AI's 500 m floor keeps the mutual horizon above every current
/// radar range). The measured moves (100 seeds): the F-16's edge shrinks (338/80 →
/// 311/95, ratio 4.23 → 3.27) and its decisive ends fall (92 → 54); the F-22's edge
/// *grows* (394/84 → 408/68, ratio 4.69 → 6.0 — the Su-35's kills fall 84 → 68 as the
/// lighter, re-fuelled F-22 fights longer) but its decisive ends fall too (29 → 19);
/// the WWII dogfight moves for the first time since C2 (349/207 → 363/208, ratio 1.69
/// → 1.75 — inside the near-parity anchor) with its attrition split re-shaped by G3's
/// prop burn (164/17 crashes → 346/130, 213/395 landings → 98/233 — fuel exhaustion
/// now crashes more, lands fewer); and the SEAD leg keeps its character (0/0 kills,
/// 1.0 site/battle, loss-free, the battery never fires) but its *ending* moves — the
/// decisive ends fall 100 → 0 (every battle runs to the cap with jets still flying)
/// and the landings fall 800 → 287 (G3's burn/bingo re-shape pulls the dry-wing RTB
/// off the ~4174 s stand-down), and the AGM-88E's salvo overkill shifts one shot (0 →
/// 1 kill of 1600). The anchor sets are unchanged on all four legs (the eight modern
/// Pk anchors still fail in kind — the terminal Pk roll; G1's AIM-120D closure did not
/// survive G3's re-shuffle; the WWII TTFK still sits under the 1-minute floor; the
/// SEAD gaps stand). The guard state moves twice, both absorbed by the re-derivation
/// (the ±20% rule's job — absorb small model evolution): the F-16's AIM-9X falls 1%
/// under its stale C7 floor (0.04421 in [0.044672, 0.067008]) and the F-22's R-73
/// falls 12% under its (0.00962 in [0.010912, 0.016368]); the dead-weapon guard stays
/// silent everywhere (the R-27's two damaging hits persist at 100 seeds — 0 kills / 695
/// shots, though it is dead again at the 20-seed subset — the dynamics-dependence as
/// C1/C2/C7 documented; the AGM-88E's one kill is a kill). The same ±20% rule,
/// character-preserving, on the new baseline.
/// The Phase 5 epoch (the review's Track F — F1 the seeker gimbal field-of-regard limit,
/// F2 the endgame guidance completion (the lead-biased augmented PN + the energy-aware turn
/// budget), F3 the warhead-class lethal radius, F4 the per-seeker countermeasure
/// discrimination) is the sixteenth re-derivation and the second <i>epoch boundary</i>: it
/// carries the whole F-track's model change at once. F1 is a fidelity layer — the gimbal
/// re-organizes the loss classes (the expired-short medians move on every weapon the cone
/// binds) but leaves expired-short dominant. F2 completes the beam geometry (the lead bias
/// converts the hard beam the PN law could not; the energy-aware turn budget keeps the
/// commit from bleeding speed). F3 refines the fuze (the fragmentation cubic packs denser
/// inside one lethal radius; the rod/blast geometry stays bit-identical). F4 replaces the
/// flat burst roll with per-seeker physics — flare seduction (aspect × altitude × thrust ×
/// burst count) for the IR types, the chaff-cloud centroid competition (with the ARH ECCM)
/// for the radar types. The measured moves (100 seeds): the F-16's edge grows (311/95 →
/// 363/100, ratio 3.27 → 3.63 — both sides kill more as the re-shaped fight runs longer)
/// and its decisive ends rise (54 → 56); the F-22's edge shrinks (408/68 → 440/104, ratio
/// 6.0 → 4.23 — the Su-35's kills rise 68 → 104) while its decisive ends rise (19 → 27);
/// the WWII dogfight stands byte-identical (363/208, ratio 1.75 — guns-only, no missile
/// model for the F-track to move); and the SEAD leg keeps its stand-off-suppression
/// character (0/0 kills, 1.0 site/battle, loss-free, the battery never fires) with one
/// landing shifting (287 → 286 — an F1/F2 flyout-timing cascade; the lethality is
/// identical). The anchor set shrinks 11 → 9: <b>both AIM-120D ≥0.1 anchors close</b>
/// (F-16 0.0897 → 0.12897, F-22 0.09652 → 0.15633 — F3's F-16 carry-over, 0.10089 →
/// 0.09645, is resolved by the F1/F2/F4 cumulative endgame work), and the nine remaining
/// gaps are the low-Pk missiles (AIM-9X / R-27 / R-73 / R-77) + the WWII TTFK + the SEAD
/// ARM/SAM — limited by the expired-short energy budget (the finite motor running out
/// chasing a defending target, median closest approach 430–970 m) and the terminal Pk roll,
/// the kinematic limiter F0 named that Track F did not own (a motor/energy unit would).
/// <b>Decision point 2 (F5): all nine stay as documented known-gap canaries</b> — no anchor
/// range moves; re-anchoring the low-Pk missiles / the AGM-88C to a lower sourced range
/// would bless the honest energy/semantics gap, which the DoD forbids ("no anchor edit that
/// merely blesses a failure"). The guard state is fully absorbed by the re-derivation (the
/// F-16's AIM-120D/R-73 and the F-22's Red kill rate / AIM-120D / R-77 / R-73 sit over
/// their stale ceilings — all <i>improvements</i> — and the ±20% rule re-centers every band
/// on the new baseline: green at both cadences, the dead-weapon guard silent everywhere).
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
    /// F-16 vs MiG-29 (BVR) — the Phase 5 epoch baseline: the F-16 destroys 363, the
    /// MiG-29 100 (kill ratio 3.63, 100 seeds). The F-track's four units re-shape the leg:
    /// F1's gimbal re-organizes the loss classes, F2's lead-biased PN completes the beam
    /// geometry, F3's warhead-class fuze sharpens the fragmentation cone, and F4's
    /// per-seeker countermeasures move every decoy outcome. The F-16's edge grows (311/95 →
    /// 363/100, ratio 3.27 → 3.63 — both sides kill more as the re-shaped fight runs
    /// longer) and its decisive ends rise (54 → 56), while the median time-to-first-kill
    /// holds (423.1 → 408.4 s — still closure-limited). <b>The AIM-120D ≥0.1 anchor
    /// closes</b>: 0.0897 → 0.12897 (126 kills on 977 shots — F3's carry-over 0.10089 →
    /// 0.09645 is resolved by the F1/F2/F4 cumulative endgame work; the band floor now sits
    /// above the anchor floor). The AIM-9X 0.04421 → 0.05114 (38/743) and the R-73 0.01274
    /// → 0.01665 (16/961) stay under the 0.1 floor (known gaps: the expired-short energy
    /// budget dominates — median closest approach 525 m / 970 m). The R-27 stays at 0 kills
    /// but keeps its one damaging hit (0 kills / 711 shots — the dead-weapon guard stays
    /// silent at 100 seeds, though it is dead again at the 20-seed subset — the
    /// C1/C2/C7 dynamics-dependence; the zero-kill side keeps its 0 floor and fixed
    /// ceiling). The gun Pk holds (0.00307 → 0.00302, 283/93 712, inside the 1/200 anchor
    /// ceiling). Three modern Pk anchors still fail in kind (the terminal Pk roll + the
    /// expired-short energy budget are the limiters — decision point 2 keeps them as
    /// known-gap canaries). 89W / 1L / 10T by kills. The same ±20% rule, character-preserving, on the new baseline.
    /// </summary>
    public static readonly EngagementBands F16vMig29 = new()
    {
        Engagement = "F16vMig29",
        BlueKillRate = new Band { Min = 2.904, Max = 4.356 },    // baseline 3.63 (±20%)
        RedKillRate = new Band { Min = 0, Max = 1.2 },            // baseline 1.00 (0 floor: a more lopsided F-16 win is not a regression; 1.2× ceiling)
        MinKillRatio = 1.5,                                      // baseline 3.63 (a decisive F-16 edge; the documented ≥2× anchor passes; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 326.72, Max = 490.08 }, // baseline 408.4 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.103176, Max = 0.154764 }, // baseline 0.12897 (126/977; ±20%) — the F1–F4 endgame work lifts it over the ≥0.1 anchor (closed); the band floor now sits above the anchor floor
            ["R-27"] = new Band { Min = 0, Max = 0.02 },               // baseline 0 kills (0/711, its one damaging hit persists at 100 seeds) — 0 baseline, so the ceiling stays fixed
            ["R-73"] = new Band { Min = 0.01332, Max = 0.01998 },     // baseline 0.01665 (16/961; ±20%)
            ["AIM-9X"] = new Band { Min = 0.040912, Max = 0.061368 }, // baseline 0.05114 (38/743; ±20%)
            ["gun"] = new Band { Min = 0.002416, Max = 0.003624 },    // baseline 0.00302 (283/93712; ±20%)
        },
    };

    /// <summary>
    /// Spitfire vs Bf 109 (WWII dogfight) — the gun-only engagement, baseline <b>unchanged
    /// since the Phase 4 epoch</b> (100 seeds): the Spitfire destroys 363, the Bf 109 208
    /// (kill ratio 1.75 — still inside the near-parity anchor). The Phase 5 epoch (F1–F4)
    /// moved nothing here — the props carry no missiles, so there is no missile model for the
    /// F-track to move; the leg stands byte-identical (363/208, ratio 1.75, decisive 100/100,
    /// gun 0.00117, TTFK 58.5 s). The leg's baseline last moved at Phase 4 (G3) — the first
    /// time since C2's marginal-hit gun damage (a round's damage scales with how close its
    /// path came, so the gun Pk fell 0.00201 → 0.00125 and the 1/600 anchor closed). G3's
    /// props' new burn (shaft power × throttle, no altitude
    /// factor — a supercharged engine holds rated power) re-shapes the fuel story, and the
    /// attrition split re-shapes with it — 164/17 crashes → 346/130 and 213/395 landings
    /// → 98/233 (fuel exhaustion now crashes more, lands fewer: the old blanket 0.55+0.45ρ
    /// factor kept the props wetter at altitude than the rated-power burn does) — while the
    /// kills rise slightly (349/207 → 363/208, ratio 1.69 → 1.75) and every battle still
    /// ends decisively (100/100). The gun Pk moves with the re-shaped dynamics (0.00125 →
    /// 0.00117 — 571 kills on 489 496 rounds, ~857 rounds/kill, inside the 1/600 ceiling
    /// and the published spread: 7.7 mm ~608 best case, 30 cal ~4500). The TTFK holds near
    /// the floor (57.7 → 58.5 s — still under the 60 s anchor floor: the pass-geometry
    /// limit the C2 design-space sweep measured, the leg's last failing anchor and its only
    /// known-gap canary under decision point 2). The
    /// direction pin stays retired (the near-parity engagement has no banded side — the
    /// edge has flipped on both sides across the baselines: 1.71 → 0.92 → 1.16 → 1.22 →
    /// 1.34 → 1.48 → 1.69 → 1.75); the kill-rate bands (±20% each) and the gun Pk band
    /// carry the regression detection. The same ±20% rule, character-preserving, on the
    /// new baseline.
    /// </summary>
    public static readonly EngagementBands SpitfirevBf109 = new()
    {
        Engagement = "SpitfirevBf109",
        BlueKillRate = new Band { Min = 2.904, Max = 4.356 },     // baseline 3.63 (±20%)
        RedKillRate = new Band { Min = 1.664, Max = 2.496 },      // baseline 2.08 (±20%)
        MinKillRatio = 1.0,                                     // baseline 1.75 (a slight Spitfire edge inside the near-parity band: no decisiveness requirement; the kill-rate bands bound the ratio)
        BlueMustNotLose = false,                                // the edge is a slight Spitfire parity (363 vs 208 kills; 73 of 100 battles Spitfire-won, 13 Bf 109-won), but the pin stays retired: the near-parity engagement has no banded side, and the edge has flipped on both sides across the baselines
        TimeToFirstKill = new Band { Min = 46.8, Max = 70.2 },   // baseline 58.5 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["gun"] = new Band { Min = 0.000936, Max = 0.001404 }, // baseline 0.00117 (571/489496; ±20% — six decimals so the band does not round away)
        },
    };

    /// <summary>
    /// F-22 vs Su-35S (stealth BVR) — the Phase 5 epoch baseline: the F-22 destroys 440,
    /// the Su-35 104 (kill ratio 4.23, 100 seeds). The F-track's four units re-shape the leg:
    /// F1's gimbal re-organizes the loss classes, F2's lead-biased PN completes the beam
    /// geometry, F3's warhead-class fuze sharpens the fragmentation cone, and F4's
    /// per-seeker countermeasures move every decoy outcome. The F-22's edge *shrinks*
    /// (408/68 → 440/104, ratio 6.0 → 4.23 — the Su-35's kills rise 68 → 104 as the
    /// re-shaped fight runs longer and its own missiles land more often), but its decisive
    /// ends rise (19 → 27) and the median time-to-first-kill falls (489.7 → 438 s — still
    /// closure-limited, inside the [400, 1200] anchor). <b>The AIM-120D ≥0.1 anchor
    /// closes</b>: 0.09652 → 0.15633 (174 kills on 1113 shots — the F1/F2/F4 cumulative
    /// endgame work lifts it over the floor; the band floor now sits above the anchor floor).
    /// The other missiles rise with the re-shaped dynamics but stay under the 0.1 floor: the
    /// AIM-9X 0.05913 → 0.05802 (64/1103), the R-73 0.00962 → 0.01586 (19/1198), the R-77
    /// 0.02664 → 0.03815 (51/1337) — known gaps (decision point 2): the expired-short energy
    /// budget (median closest approach 430–959 m) and the terminal Pk roll are the limiters.
    /// The gun Pk holds (0.00223, 236/105 991 — fewer rounds, the re-shaped merge fires the
    /// gun less), inside the ≤1/200 anchor. Three missile Pk anchors still fail in kind
    /// (decision point 2 keeps them as known-gap canaries). 92W / 2L / 6T by kills. The same
    /// ±20% rule, character-preserving, on the new baseline; every weapon kills in the
    /// baseline, so all five get ±20% bands.
    /// </summary>
    public static readonly EngagementBands F22vSu35 = new()
    {
        Engagement = "F22vSu35",
        BlueKillRate = new Band { Min = 3.52, Max = 5.28 },       // baseline 4.40 (±20%)
        RedKillRate = new Band { Min = 0, Max = 1.248 },           // baseline 1.04 (0 floor: a more lopsided F-22 win is not a regression; 1.2× ceiling)
        MinKillRatio = 1.5,                                      // baseline 4.23 (a clear F-22 edge; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 350.4, Max = 525.6 },  // baseline 438 s (±20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.125064, Max = 0.187596 }, // baseline 0.15633 (174/1113; ±20%) — the F1–F4 endgame work lifts it over the ≥0.1 anchor (closed); the band floor now sits above the anchor floor
            ["R-77"] = new Band { Min = 0.03052, Max = 0.04578 },       // baseline 0.03815 (51/1337; ±20%)
            ["R-73"] = new Band { Min = 0.012688, Max = 0.019032 },     // baseline 0.01586 (19/1198; ±20%)
            ["AIM-9X"] = new Band { Min = 0.046416, Max = 0.069624 },   // baseline 0.05802 (64/1103; ±20%)
            ["gun"] = new Band { Min = 0.001784, Max = 0.002676 },      // baseline 0.00223 (236/105991; ±20%) — same Pk baseline as Phase 4, fewer rounds (the re-shaped merge fires the gun less)
        },
    };

    /// <summary>
    /// F-15EX strike package vs SAM network (SEAD, C5) — the C4 engagement with the named
    /// HARM content (AGM-88C/E, Kh-31P) instead of the placeholder ARM, re-measured at the
    /// Phase 5 epoch boundary (the character is unchanged from Phase 4 — the F-track does not
    /// move it: the ARMs target ground emitters, no aircraft-decoy path). The character is
    /// still <b>stand-off suppression</b>: the
    /// salvo (8 jets × 4 ARMs, the 20 s per-emitter cooldown) goes out at stand-off range
    /// — the AGM-88's seeker range equals its launch range (the C4 reachability fix) at
    /// Mach 2.5 — the first AGM-88C kills the fixed battery while the package is still
    /// outside its envelope, and the battery never fires (0 of 8 missiles across the 100
    /// seeds), so the Red kill rate is 0 — the [0, 0] pin of the one-sidedness (the
    /// structural Blue [0, 0] analogue: a 0 baseline pins, it does not widen). No aircraft
    /// kill in any battle → no time-to-first-kill to band (dropped, not zeroed). The
    /// ground-kill rate is unchanged (1.0 sites/battle — the EW radar and the roaming
    /// mobile SAM survive; the fixed battery is the one emitter the route kills) and the
    /// loss exchange stays loss-free (the loss-exchange anchor passes). But the *ending*
    /// moved: G3's burn/bingo re-shape (TSFC-driven burn, the derived mass, the bingo-fuel
    /// reading the new military fuel flow) pulls the dry-wing RTB off the C5 ~4174 s
    /// stand-down — the decisive ends fall 100 → 0 (every battle now runs to the 45 000
    /// tick cap with jets still flying) and the landings fall 800 → 287 (~2.9 per battle;
    /// ~5.1 jets still flying at the cap). Phase 5 shifts the landings by one jet (287 → 286
    /// — an F1/F2 flyout-timing cascade, not a lethality change: the AGM-88C 99/1600 and the
    /// AGM-88E 1/1600 tallies are identical), and landings are not banded, so it touches no
    /// check. The kills are still a 0-0 tie (0W/0L/100T) and
    /// the suppression still works — what G3 moved is the *endgame timing*, the one C5
    /// quantity that was never banded (the decisive-end counts are documented, not banded —
    /// this is the measurement, recorded not chased; a candidate follow-up observation).
    /// The AGM-88C Pk (0.06188 — 99 kills / 1600 shots) holds the C4 band's effectiveness
    /// (the C5 0.0625 under the re-shaped dynamics; one battery's worth of salvo shifted
    /// — see the E below). The AGM-88E fires 1600× with <b>1 kill</b> (1/1600 = 0.000625;
    /// C5: 0 kills) — the salvo overkill shifted one shot: in one battle the battery did
    /// not die to a C's first, and a re-targeted E found the still-live emitter and killed
    /// it (that battle's C shots killed nothing — the 99 + 1 = 100 ground kills, one site
    /// per battle either way). Still unbanded: the one kill is the same salvo-economics
    /// knife-edge C5 declined to pin (a 1-kill band would trip on any dynamics move), and
    /// the dead-weapon guard is silent via the kill itself now (not the TargetLost
    /// exemption — which still covers the other 1599 shots' overkill). The Kh-31P never
    /// appears (Red fields no aircraft). The SAM band is dropped: the SAM never fires (the
    /// Vietnam anchor becomes unmeasurable — a documented gap, not an anchor edit). All
    /// 100 battles are 0-0 ties; the losses stay zero. The same ±20% rule on the new
    /// baseline; the [0, 0] Red kill-rate band is the character pin (suppression must
    /// work, losses must stay zero). Bombs: 0 released — the battle-level geometry is the
    /// binding constraint (the 9 km-altitude ballistic solution drifts ~13 km downrange;
    /// the route passes 4.5–46.6 km from the targets), the accepted caveat — the mechanism
    /// is pinned by the unit canaries (BombTests).
    /// </summary>
    public static readonly EngagementBands F15ExvSamNetwork = new()
    {
        Engagement = "F15ExvSamNetwork",
        BlueKillRate = new Band { Min = 0, Max = 0 },              // baseline 0.0 — structural: Red fields no aircraft, so Blue can never kill one (the one-sidedness pin)
        RedKillRate = new Band { Min = 0, Max = 0 },               // baseline 0.0 (0 SAM kills / 100 battles) — stand-off suppression: the battery dies before the package enters its envelope (the C5 character pin; holds at the epoch boundary)
        MinKillRatio = 1.0,                                        // no decisiveness requirement — the one-sided engagement has no kill-ratio to band (Blue 0 / Red 0)
        BlueMustNotLose = false,                                   // the strike mission is not a dominance pin — the loss-exchange anchor (aircraft lost per site destroyed) carries the realism check
        TimeToFirstKill = null,                                    // no aircraft kill in any battle (stand-off suppression) — unmeasurable, dropped (C5)
        GroundKillRate = new Band { Min = 0.8, Max = 1.2 },        // baseline 1.0 sites/battle (the SEAD mission metric; unchanged from C4 — the EW radar + mobile SAM survive)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AGM-88C"] = new Band { Min = 0.0495, Max = 0.07425 }, // baseline 0.061875 (99/1600; ±20%) — the C4 ARM band survives the re-key and the epoch (the same effectiveness under its real name)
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

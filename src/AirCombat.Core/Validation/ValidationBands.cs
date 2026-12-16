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
/// These are the *secondary* reference of the validation harness - regression headroom
/// around the measured baseline, not a statement about reality. The *primary* reference
/// is the external anchor catalog (<see cref="ExternalAnchorCatalog"/>): published/
/// historical ranges (combat Pk, exchange ratios, time-to-first-kill) that define where
/// realism says the numbers should be; a measured value outside an anchor is a model gap
/// to close (the Tier 4 exit criterion), while a value outside *these* guard bands is a
/// regression against the current baseline. The per-seed outcome is deterministic, so
/// the aggregate is a *fixed* number: the guard bands are not statistical tolerances but
/// regression headroom. T4.1e narrowed the headroom to ~20% each way (a 1.2x ceiling,
/// and a 0.8x floor where the band already had one; 0-floor bands keep their floor -
/// the zero-damage side of a missile is the dead-weapon guard's duty, and a more
/// lopsided win for the banded side is not a regression; a 0-baseline Pk keeps its fixed
/// ceiling): wide enough to absorb small model evolution, tight enough that a 50%
/// missile-motor cut (the T4.1f sensitivity reference) fails at least one check in each
/// BVR engagement. The single source of truth shared by the Slow tests and the terminal's
/// <c>--validate</c> mode (which prints both groups, anchors first). T4.2(a), T4.2(b),
/// T4.2(c), and T4.2(d) each re-derived the bands on their new baselines (the same +/-20%
/// rule, character-preserving). T4.2(c) (the turn model) moved the BVR baselines most
/// where the new altitude-dependent sustained turn and the AoA-limited instantaneous turn
/// bite: the F-16's BVR edge shrank to just under the old 2x threshold (2.23 -> 1.91) as
/// the gun's turn-dependent opening narrowed, and the F-22 edge held (3.12 -> 3.18).
/// T4.2(d) (the WWII re-calibration) moved only the SpitfirevBf109 baseline - the
/// re-derivation touches only the eight prop files, so the two jet engagements stand:
/// the dogfight's edge settled at a slight Spitfire edge (1.16 -> 1.22 - inside the
/// historical near-parity band) with both sides killing more (334/288 -> 430/353) and
/// the gun Pk rising 0.00113 -> 0.00218 (the rate-weighted representative round is more
/// lethal per round; it now sits above the best published WWII rounds-per-kill figure -
/// a documented model gap, not an anchor edit).
/// T4.3(a) (proportional navigation in the live <c>Steer</c>) is the fifth re-derivation:
/// PN re-aims every missile fly-out, so the two jet engagements' baselines moved (the
/// WWII dogfight is guns-only and stands byte-identical). The F-16's edge held (ratio
/// 1.91, but the kills rose 314->400 / 164->209 and the battles now end decisively 1 of
/// 100), the F-22's edge *grew* (3.18->3.81: its fire-and-forget active closes on a
/// maneuvering target better under PN), and the missile Pk fell on the AIM-120D
/// (0.02277->0.01424) while the gun Pk rose (0.00572->0.00606) - the eight modern-missile
/// Pk anchors still fail in kind (the Tier-4 exit work owns the gap). The same +/-20% rule,
/// character-preserving, on the new baseline.
/// T4.3(b) (the IR launch doctrine: the aspect-scaled seeker lock gate + the minimum
/// launch range) is the sixth: IR employment re-shaped - the refused shots are the
/// long-range head-on ones the seeker could not have locked and the point-blank ones
/// before arming - so IR launches fell and the *remaining* IR shots are the better
/// aspects (the IR Pk rose on both sides of both engagements), while the radar-missile
/// Pk moved with the re-shaped battle dynamics. The F-16's edge held (ratio 1.91->1.86)
/// and the F-22's shrank (3.81->3.28: the Su-35's own IR shots got better while its
/// radar Pk fell with the dynamics); the WWII dogfight stands byte-identical (guns-only).
/// The eight modern-missile Pk anchors still fail in kind (the Tier-4 exit work owns the
/// gap).
/// The same +/-20% rule, character-preserving, on the new baseline.
/// T4.3(c) (damage and attrition - sensors and weapons degrade with integrity, wounded
/// missiles go inoperable, badly damaged pilots abort for home) is the seventh: the
/// attrition pulled wounded jets out of the fight, so every baseline moved and the two
/// BVR engagements' *decisive* ends fell to zero (the wounded bleed speed and altitude
/// and the battle times out instead of resolving - the Tier-4 decisive-end gap,
/// documented, not tuned away). Total kills fell on both sides of both jets (F-16
/// 359->327 / MiG-29 193->167; F-22 390->342 / Su-35 119->71 - the Su-35's killed nearly
/// in half), the F-16's edge grew (1.86->1.96) and the F-22's grew more (3.28->4.82),
/// the radar-missile Pk rose on both sides (the wounded defenders are harder to shake
/// and the merge dynamics shifted - F-16 AIM-120D 0.00999->0.01864, F-22
/// 0.02146->0.04307), the IR Pk fell on both (the wounded launchers lose lock aspect
/// and the serviceability gate grounds the worst-wounded - F-16 AIM-9X
/// 0.00784->0.00376, F-22 0.02092->0.00706), and the close-range weapons fire less (the
/// aborts pull jets out of the merge: F-16 gun shots 93 718->80 872). The WWII
/// dogfight's baseline moved for the first time since T4.2(d): the gun rate now degrades
/// with integrity, so even the guns-only era is no longer frozen across combat-model
/// units (it stays byte-identical under the missile-motor mutation - no missiles fly
/// there) - 430/353 -> 420/314 (ratio 1.22->1.34, still inside the near-parity anchor)
/// and the gun Pk 0.00218->0.00214. The eight modern-missile Pk anchors still fail in kind
/// (T4.3(d) narrowed the radar Pks but did not close them - the terminal Pk roll is the
/// limiter; the Tier-4 exit work owns the gap). The same +/-20% rule, character-preserving, on the new baseline.
/// T4.3(d) (beam/notch evasion - a pilot evading a radar-guided missile flies its line of
/// sight perpendicular and holds it) is the eighth: the notch is the classic counter to a
/// Doppler/PN seeker - at the beam the radial velocity the seeker needs collapses toward
/// zero and the PN command dies with it - so the radar-missile Pk fell on both sides of
/// both jets and the battles lean on the guns (F-16 327/167 -> 256/125, ratio 1.96->2.05 -
/// the F-16's edge crosses the documented >=2x anchor floor for the first time since
/// T4.2(c) opened the gap; F-22 342/71 -> 286/52, ratio 4.82->5.5 - the F-22's edge grew
/// too: the Su-35's radar missiles are notched just as hard). The IR Pk is untouched by
/// the mechanism (a defender does not notch a heat seeker) and moves only with the
/// re-shaped dynamics - in opposite directions on the two jets (the F-16's AIM-9X rose
/// 0.00376->0.00598; the F-22's AIM-9X fell 0.00706->0.00343 and its R-73
/// 0.01086->0.00558). The WWII dogfight stands byte-identical (guns-only; no missiles).
/// The eight modern-missile Pk anchors still fail in kind (0-0.026 against the 0.1 floor -
/// the terminal Pk roll, not the guidance law, is the limiter; the Tier-4 exit work owns
/// it), but
/// the F-16's kill-ratio anchor - the last non-Pk anchor gap of the BVR legs - now passes
/// (2.05 >= 2.0). The same +/-20% rule, character-preserving, on the new baseline.
/// C1 (the weapons-expended RTB + the extended modern cap) is the tenth re-derivation
/// (the ninth was the Tier-4 exit, W2.0-W6 - its chronicle is in validation-history.md) -
/// and the first that changes *how the battle ends*, not just how it is fought. The
/// decisive-end counts had been carried forward as "0" through T4.3(d) and the Tier-4
/// exit without re-measurement; the C1 investigation re-measured the Tier-4 exit baseline
/// and found the truth: 4 of 100 F16vMig29 and 2 of 100 F22vSu35 battles end decisively
/// (true wipeouts - e.g. F16 seed 1003, a Red wipeout at 661.8 s), not 0. The gap was real
/// but small, and its binding constraint was timing: the 400 km box puts the home leg at
/// ~226 km, which the 1000 s cap never allows, and a jet that has expended its last
/// air-to-air weapon keeps ghosting (no weapons-expended exit). C1 gives the battle a
/// reason to end - a dry jet (no missiles and no gun rounds; anti-radiation rounds are SEAD
/// ground weapons and do not count) RTBs and flies home, deferring while its last shot is
/// still in the air - and the two modern caps rise to 25 000 ticks (2500 s) so the home leg
/// completes. The decisive ends jump to 88/100 (F16vMig29) and 46/100 (F22vSu35); the WWII
/// dogfight stays at 100/100 (its props already land on fuel exhaustion; gun-dry RTB
/// reinforces it). The extended cap also lengthens the unresolved fights, so the kills rise
/// on both modern legs (F-16 368/159 -> 383/156, ratio 2.31 -> 2.46; F-22 401/87 -> 499/125,
/// ratio 4.61 -> 3.99 - the Su-35's kills rise 44% as its battles run longer) and the WWII
/// kills move (420/314 -> 436/295 - gun-dry RTB pulls the spent wing home). The median
/// time-to-first-kill is unchanged on all three legs (the opening exchanges are identical -
/// the RTB policy only bites after the weapons are spent, which is after the first kill).
/// The same +/-20% rule, character-preserving, on the new baseline.
/// C2 (the marginal-hit gun damage - a round's damage scales with how close its path
/// actually came: full inside the 8 m lethal radius, tapering linearly to zero at the
/// 20 m sweep edge; the gun-side analogue of the missile's T2.2 miss-distance lethality)
/// is the eleventh re-derivation. Every gun burst now deals less damage on average (the
/// old model dealt full round damage for every path inside the 20 m sweep; the measured
/// hit miss-distance p50 is 11-15 m), so gun Pk fell 38-44% on all three legs - and the
/// two gun anchors close: the WWII dogfight's 0.00201 -> 0.00125 (inside the 1/600
/// ceiling) and the F-16's 0.00518 -> 0.00317 (inside the 1/200 ceiling); the F-22's
/// 0.00409 -> 0.0023 stays inside. The re-shaped dynamics move everything else: the WWII
/// kills fall (436/295 -> 349/207 - the ratio 1.48 -> 1.69 stays inside the near-parity
/// anchor; the decisive ends stay 100/100) and its TTFK moves 56.2 -> 57.7 s - still under
/// the 60 s floor, a documented residual (the design-space sweep - 5 m lethal radius,
/// quadratic taper, hard cutoff - moves the median ~2 s at most before the exchange
/// balance breaks: the first kill is pass-geometry limited, not damage limited); the
/// F-16's edge grows (2.46 -> 3.12) and its R-27 is a dead weapon again (641 shots, 0
/// damaging hits - the C1 "live" state was dynamics-dependent); the F-22's decisive ends
/// fall 46 -> 27 (fewer gun kills, fewer wipeouts) and its AIM-120D slips 0.10009 ->
/// 0.09109 - the >=0.1 anchor re-opens 9% below the floor (dynamics coupling, documented).
/// The same +/-20% rule, character-preserving, on the new baseline.
/// C4 (the combined-arms validation - the F-15EX strike package vs SAM network) is the
/// twelfth re-derivation and the first *combined-arms* leg: the one-sided engagement
/// (Red fields ground units only) brings two new banded quantities - the ground-kill
/// rate (the SEAD mission metric, sites destroyed per battle) and the one-sided kill
/// tallies. Its baseline is structurally lopsided on the air side (Blue kills 0 aircraft
/// - there are no Red aircraft to kill - so the Blue kill-rate band is the structural
/// [0, 0] pin of the one-sidedness), and the measured exchange is thin on both sides:
/// the package destroys exactly one site per battle (the fixed SAM battery - the only
/// emitter reliably inside the placeholder ARM's 40 km seeker acquisition along the
/// route; the EW radar and the roaming mobile SAM stay out of reach) at a cost of
/// 0.14 aircraft per battle. The ARM Pk (0.0625) is reachability-limited, not Pk-
/// limited (87% of ARM shots terrain-impact: the 150 km launch envelope vs the 40 km
/// seeker acquisition, no midcourse update for ground emitters) - the C5 gap, banded
/// here as measured and anchored against the published Desert Storm HARM record.
/// The same +/-20% rule, character-preserving, on the new baseline.
/// C5 (the named HARM content - AGM-88C/E + Kh-31P replacing the placeholder ARM, plus
/// the CBU-87/Mk-82 bombs) is the thirteenth re-derivation and the first that rewrites
/// an engagement's *character*: the C4 reachability fix (seeker range = launch range)
/// at Mach 2.5 turns the F15ExvSamNetwork leg into stand-off suppression - the salvo
/// goes out at 110-148 km, the first AGM-88C kills the fixed battery while the package
/// is still ~40 km away, and the battery never fires (0 of 8 missiles). The Red kill
/// rate goes 0.14 -> 0 (the [0, 0] pin - the 0-baseline precedent: it pins, it does not
/// widen), the SAM band drops (the SAM never fires), and the TTFK band drops (no
/// aircraft kill in any battle). The AGM-88C Pk (0.0625 - 100/1600) lands exactly in
/// the C4 ARM band: the same effectiveness under its real name, so the band survives
/// the re-key. The AGM-88E fires 1600x with 0 damaging hits - salvo overkill (the
/// battery died to the C's first, so every E re-targets a distant emitter and attrites)
/// - exempted by the dead-weapon guard's new <c>TargetLost</c> evidence (a shot whose
/// launch designation was destroyed by a sibling kill is overkill, not a dead flyout;
/// any shot that faced a surviving target still trips the guard, so the zeroed-motor
/// mutation canary stays detectable - non-ARM missiles never diverge from their launch
/// designation). The ground-kill rate is unchanged (1.0 sites/battle - the EW radar and
/// the mobile SAM survive). All 100 battles are identical: 100/100 decisive ("Blue
/// stands down", the C1 dry-wing exit), 8/8 jets land, 0/0/100 W/L/T. The three
/// pure-air legs are untouched: no leg fields an F-15EX/Su-30SM, and the sorted catalog
/// order (the FindIr determinism fix) picks the same IR lock range it always did (R-3 ->
/// AIM-9B, both 3000 - the sensors read only the lock range). The same +/-20% rule,
/// character-preserving, on the new baseline - except the two 0-baseline pins.
/// C7 (the radar track quality - the scan ripple and the track confirmation riding the
/// reported fire-control quality) is the fourteenth re-derivation and the first
/// behavior-changing sensor unit since C5. The confirmation boost (+30% on a held track,
/// 6 s time constant) and the scan ripple (x0.75-1.0 over the 4 s rotation) move the
/// moments the launch gate fires, so the two BVR legs reshape: the F-16's edge grows
/// (318/102 -> 338/80, ratio 3.12 -> 4.23) and the F-22's too (379/94 -> 394/84, ratio
/// 4.03 -> 4.69) - both legs' Red kill counts fall as the better-confirmed pictures land
/// their missiles - while the WWII dogfight stands byte-identical (the props carry no
/// radar) and so does the SEAD leg (the ground-radar quality fold moves values but not
/// decisions: the salvo economics and the battery's silence are membership-driven). The
/// guard set moved once: the F-16's R-27 lands its one damaging hit of 584 shots - the
/// dead-weapon guard stops firing (the C1/C2 dynamics-dependence again: the confirmation
/// boost is what moved it). The anchor sets are unchanged (the four modern Pk anchors on
/// each BVR leg still fail in kind - the terminal Pk roll, decision point 4). The same
/// +/-20% rule, character-preserving, on the new baseline.
/// The Phase 4 epoch (G1 aspect RCS + G3 mass as state + H1 the air-to-air radar
/// horizon - the epoch's three behavior-changing units) is the fifteenth
/// re-derivation, and the first an *epoch boundary*: the cadence decision groups the
/// behavior-changing units into epochs and re-derives the bands once per epoch, so this
/// one carries three units' worth of model change at once. G1 (the aspect-aware RCS)
/// re-shaped the detection picture - the aspect-aware radar ranges moved the launch
/// geometry (and closed the AIM-120D >= 0.1 anchor on both BVR legs at 20 seeds); G3
/// (mass as state) re-shaped the flight model - derived mass, TSFC burn, store weight
/// and drag - and moved every baseline (the deterministic-battle chaos any physics
/// re-model moves); H1 (the horizon) is latent fidelity - pinned by unit test, measured
/// to move nothing (the AI's 500 m floor keeps the mutual horizon above every current
/// radar range). The measured moves (100 seeds): the F-16's edge shrinks (338/80 ->
/// 311/95, ratio 4.23 -> 3.27) and its decisive ends fall (92 -> 54); the F-22's edge
/// *grows* (394/84 -> 408/68, ratio 4.69 -> 6.0 - the Su-35's kills fall 84 -> 68 as the
/// lighter, re-fuelled F-22 fights longer) but its decisive ends fall too (29 -> 19);
/// the WWII dogfight moves for the first time since C2 (349/207 -> 363/208, ratio 1.69
/// -> 1.75 - inside the near-parity anchor) with its attrition split re-shaped by G3's
/// prop burn (164/17 crashes -> 346/130, 213/395 landings -> 98/233 - fuel exhaustion
/// now crashes more, lands fewer); and the SEAD leg keeps its character (0/0 kills,
/// 1.0 site/battle, loss-free, the battery never fires) but its *ending* moves - the
/// decisive ends fall 100 -> 0 (every battle runs to the cap with jets still flying)
/// and the landings fall 800 -> 287 (G3's burn/bingo re-shape pulls the dry-wing RTB
/// off the ~4174 s stand-down), and the AGM-88E's salvo overkill shifts one shot (0 ->
/// 1 kill of 1600). The anchor sets are unchanged on all four legs (the eight modern
/// Pk anchors still fail in kind - the terminal Pk roll; G1's AIM-120D closure did not
/// survive G3's re-shuffle; the WWII TTFK still sits under the 1-minute floor; the
/// SEAD gaps stand). The guard state moves twice, both absorbed by the re-derivation
/// (the +/-20% rule's job - absorb small model evolution): the F-16's AIM-9X falls 1%
/// under its stale C7 floor (0.04421 in [0.044672, 0.067008]) and the F-22's R-73
/// falls 12% under its (0.00962 in [0.010912, 0.016368]); the dead-weapon guard stays
/// silent everywhere (the R-27's two damaging hits persist at 100 seeds - 0 kills / 695
/// shots, though it is dead again at the 20-seed subset - the dynamics-dependence as
/// C1/C2/C7 documented; the AGM-88E's one kill is a kill). The same +/-20% rule,
/// character-preserving, on the new baseline.
/// The Phase 5 epoch (the review's Track F - F1 the seeker gimbal field-of-regard limit,
/// F2 the endgame guidance completion (the lead-biased augmented PN + the energy-aware turn
/// budget), F3 the warhead-class lethal radius, F4 the per-seeker countermeasure
/// discrimination) is the sixteenth re-derivation and the second <i>epoch boundary</i>: it
/// carries the whole F-track's model change at once. F1 is a fidelity layer - the gimbal
/// re-organizes the loss classes (the expired-short medians move on every weapon the cone
/// binds) but leaves expired-short dominant. F2 completes the beam geometry (the lead bias
/// converts the hard beam the PN law could not; the energy-aware turn budget keeps the
/// commit from bleeding speed). F3 refines the fuze (the fragmentation cubic packs denser
/// inside one lethal radius; the rod/blast geometry stays bit-identical). F4 replaces the
/// flat burst roll with per-seeker physics - flare seduction (aspect x altitude x thrust x
/// burst count) for the IR types, the chaff-cloud centroid competition (with the ARH ECCM)
/// for the radar types. The measured moves (100 seeds): the F-16's edge grows (311/95 ->
/// 363/100, ratio 3.27 -> 3.63 - both sides kill more as the re-shaped fight runs longer)
/// and its decisive ends rise (54 -> 56); the F-22's edge shrinks (408/68 -> 440/104, ratio
/// 6.0 -> 4.23 - the Su-35's kills rise 68 -> 104) while its decisive ends rise (19 -> 27);
/// the WWII dogfight stands byte-identical (363/208, ratio 1.75 - guns-only, no missile
/// model for the F-track to move); and the SEAD leg keeps its stand-off-suppression
/// character (0/0 kills, 1.0 site/battle, loss-free, the battery never fires) with one
/// landing shifting (287 -> 286 - an F1/F2 flyout-timing cascade; the lethality is
/// identical). The anchor set shrinks 11 -> 9: <b>both AIM-120D >=0.1 anchors close</b>
/// (F-16 0.0897 -> 0.12897, F-22 0.09652 -> 0.15633 - F3's F-16 carry-over, 0.10089 ->
/// 0.09645, is resolved by the F1/F2/F4 cumulative endgame work), and the nine remaining
/// gaps are the low-Pk missiles (AIM-9X / R-27 / R-73 / R-77) + the WWII TTFK + the SEAD
/// ARM/SAM - limited by the expired-short energy budget (the finite motor running out
/// chasing a defending target, median closest approach 430-970 m) and the terminal Pk roll,
/// the kinematic limiter F0 named that Track F did not own (a motor/energy unit would).
/// <b>Decision point 2 (F5): all nine stay as documented known-gap canaries</b> - no anchor
/// range moves; re-anchoring the low-Pk missiles / the AGM-88C to a lower sourced range
/// would bless the honest energy/semantics gap, which the DoD forbids ("no anchor edit that
/// merely blesses a failure"). The guard state is fully absorbed by the re-derivation (the
/// F-16's AIM-120D/R-73 and the F-22's Red kill rate / AIM-120D / R-77 / R-73 sit over
/// their stale ceilings - all <i>improvements</i> - and the +/-20% rule re-centers every band
/// on the new baseline: green at both cadences, the dead-weapon guard silent everywhere).
/// The same +/-20% rule, character-preserving, on the new baseline.
/// The Track I epoch (the review's damage and combined-arms track - <b>I1 the subsystem
/// damage</b>, its first unit) is the seventeenth re-derivation and the third <i>epoch
/// boundary</i>. I1 puts a <b>location model</b> on every damaging aircraft hit: the struck
/// subsystem (engine 0.30 / radar 0.20 / controls 0.25 / pilot 0.25 - the
/// <see cref="Tuning.Subsystems"/> weights) takes the damage on top of the structural channel,
/// and a subsystem that crosses zero fires its mission effect - the engine loss (thrust out,
/// glide-home vs eject), the radar loss (dark, no radar-guided shots, a SARH missile in
/// flight loses its illumination), the controls/pilot loss (the crash), the pilot injury (the
/// G/SA penalty). The location roll is an RNG draw per damaging hit inside the weapons step,
/// so it reshapes the whole battle's damage outcomes. The measured moves (100 seeds): the
/// F-16's edge grows (363/100 -> 364/86, ratio 3.63 -> 4.23 - the MiG-29's kills fall as its
/// wounded jets lose thrust/radar) and its mission kills appear (crashes 0/2 -> 6/8); the
/// F-22's edge holds (440/104 -> 464/115, ratio 4.23 -> 4.03 - both sides kill more, the
/// decisive ends ease 27 -> 19); the WWII dogfight's kills move by one (363/208 ->
/// 362/208 - the props carry no missiles, so the only I1 coupling is the gun, and a round
/// now rolls a subsystem location too) but its <b>attrition split shifts systematically</b>
/// (crashes 346/130 -> 320/115, landings 98/233 -> 117/268 - the fuel burn rides the live
/// thrust, so a gun-wounded engine sips less and more aircraft reach base to land); the
/// SEAD leg stands byte-identical (the ARMs target ground emitters - I1 damages aircraft, the naval/ground damage model is I2's). The anchor
/// set is <b>unchanged</b> (the nine known-gap canaries stand - decision point 2; the AIM-120D
/// >=0.1 anchors both still close, the F-16's now marginally at 0.10359). The guard state
/// moves twice: the F-16's AIM-9X (over its stale ceiling) and R-73 (under its stale floor)
/// are the I1 reshuffle's legitimate moves - the +/-20% rule re-centers them - and <b>the
/// R-27 is a dead weapon at 100 seeds again</b> (0 kills / 785 shots - its one F5 damaging
/// hit of 711 did not survive the I1 RNG reshuffle; the C1/C2/C7 dynamics-dependence now
/// trips the dead-weapon guard at this cadence, pinned as a known failure). The same +/-20%
/// rule, character-preserving, on the new baseline.
/// The pilot-smoothing epoch (the twitch fix - <b>P0</b> the twitch meter, <b>P1</b> the
/// dt-aware track filter (position τ 0.4 s / velocity τ 1.5 s), <b>P2</b> the control
/// shaping (deadband + derivative damping + slew cap + throttle/AB latch bands),
/// <b>P3</b> the setpoint stabilization (the intercept solution's first-order low-pass,
/// τ 0.75 s), <b>P6</b> the G-aware flight (moderation ramp + G cap + sustained-commit
/// gate + deliberate recovery + post-blackout cautious window); <b>P4</b> measured,
/// untriggered) is the eighteenth re-derivation and the fourth <i>epoch boundary</i>.
/// The epoch changes how the AI pilots fly - the track cleans the estimate, the shaper
/// cleans the command, the filter cleans the solution, and the G-awareness eases the
/// pull - so every engagement's dynamics reshape (the deliberate-aggression overrides,
/// the BFM maneuvers, the safety pull-ups, the landing flare, the loiter, the refuel
/// track, and the manual seam stay unshaped - principle 4). D3's budget: smoother
/// pilots may fly slightly less effective intercepts, and they do. The measured moves
/// (100 seeds): the F-16's edge shrinks (364/86 -> 333/90, ratio 4.23 -> 3.7; decisive
/// ends 56 -> 58) and <b>the R-27 comes back to life at 100 seeds</b> (1 kill / 735
/// shots - its first kill; the I1 epoch pinned it dead at 0/785, the C1/C2/C7
/// dynamics-dependence yet again - and dead again at the 20-seed subset); the WWII
/// dogfight's edge narrows (362/208 -> 322/232, ratio 1.74 -> 1.39 - still inside the
/// near-parity anchor; the attrition reshapes: crashes 320/115 -> 321/163, landings
/// 117/268 -> 64/278); the F-22's edge shrinks too (464/115 -> 441/123, ratio 4.03 ->
/// 3.59; decisive ends 19 -> 22) and <b>the AIM-9X >=0.1 anchor closes</b> (0.05798 ->
/// 0.1188, 91/766 - the first known-gap closure since decision 2; the smoother F-22
/// launches in better IR aspects and the G-moderated Su-35 defends differently); the
/// SEAD leg keeps its stand-off-suppression character (0/0, 1 site/battle, loss-free,
/// the battery never fires) but its <i>endgame timing</i> moves (landings 286 -> 600 -
/// the dry-wing RTB now completes for most jets; the unbanded quantity the C5 "recorded,
/// not chased"); and the naval leg holds its character (exactly one hull per battle,
/// AGM-84D identical 100/1600, the ship SAM 334/6125 -> 322/6264). The anchor set
/// shrinks 9 -> 8 (the F-22's AIM-9X closes; the eight remaining known-gap canaries
/// stand - decision 2). The guard state is fully absorbed by the re-derivation (the
/// F-16's R-73 over its stale ceiling, the WWII gun Pk a hair over its ceiling, the
/// F-22's R-73 under its floor and its AIM-9X far over - all legitimate epoch moves,
/// the +/-20% rule re-centers them). The bands were re-derived an eighteenth time; the
/// pins at both cadences re-measured at the boundary. The same +/-20% rule,
/// character-preserving, on the new baseline.
/// The flight-behavior arc (the TacView replay's four symptoms - <b>F1</b> the launch-gate
/// telemetry (the observer that answered the "few BVR shots" question with data: physics +
/// doctrine, not a mis-wired gate), <b>F2</b> the evasion hysteresis (the F-pole selector
/// reads the stub's own exit threshold - a fast jet that cannot out-turn the missile flies
/// Break, the geometric exit - plus the pilot-level flap guard: a maneuver ending within
/// 1.5x its minimum hold is a stub, the same kind refused for 3.0 s), <b>F3</b> the yo-yo
/// power realism (the climb-shed selections gated on climb authority at the up-leg's half
/// throttle - FlightModel.ClimbAuthority, floor 0.10 ~ 6 deg sustained climb; measured over
/// the whole 36-airframe catalog no airframe holds a meaningful climb in the merge-speed
/// band on half throttle, so the gate binds exactly where the stub pathology lives)) is the
/// nineteenth re-derivation and the fifth <i>epoch boundary</i>. The epoch changes how the
/// AI pilots defend and merge - the waggle dies at its source (the measured modern battle:
/// LowYoYo starts 161 -> 11, HighYoYo 8 -> 0, Break 36 -> 129; the consecutive same-kind
/// LowYoYo runs 28 -> 1, max run 14 -> 2) - so every engagement's dynamics reshape. The
/// measured moves (100 seeds): the F-16's edge grows (333/90 -> 318/70, ratio 3.7 -> 4.54
/// - the un-yoyo'd merges converge faster, decisive ends 58 -> 54) and the R-27's second
/// kill lands (2/752 - its baseline re-centers on a non-zero Pk for the second time); the
/// WWII dogfight's merges reshape under F3's gate (322/232 -> 331/239, ratio 1.39 -> 1.38
/// - still near-parity; the attrition split reshapes again: crashes 321/163 -> 316/154,
/// landings 64/278 -> 67/250); the F-22's edge shrinks (441/123 -> 441/146, ratio 3.59 ->
/// 3.02 - the Su-35's kills rise as the F-22's reshaped evasion pays on the cost side;
/// decisive ends 22 -> 16; its Red kill rate lands at 1.46, 1% under the old ceiling - a
/// near-miss the re-centering widens) and <b>the AIM-9X >=0.1 anchor re-opens</b> (0.1188
/// -> 0.07007, 59/842 - the P5 closure was real at its baseline; the un-yoyo'd merges +
/// the reshaped evasion cost the F-22's IR fight, and the 20-seed slice's 0.07059 was the
/// leading edge of the authority's move, not scatter); the SEAD leg stands byte-identical
/// (stand-off suppression never reaches the evasion layer - the battery dies before the
/// package enters its envelope) and the naval leg keeps its character (exactly one hull
/// per battle, 100/100; the AGM-84D byte-identical 100/1600 - the salvo's geometry is
/// fixed) while its cost side reshapes with the package's new evasion (the ship SAM
/// 322/6264 -> 306/6498, crashes 18 -> 22, landings 95 -> 76). The anchor set grows 8 ->
/// 9 (the F-22's AIM-9X re-opens - decision 2's known-gap canaries: no anchor edit). The
/// guard state moves twice - the F-16's R-27 over its stale ceiling (0.00266 in [0,
/// 0.00163]) and the F-22's AIM-9X under its stale floor (0.07007 in [0.09504, 0.14256]) -
/// both legitimate epoch moves the +/-20% rule re-centers. The bands were re-derived a
/// nineteenth time; the pins at both cadences re-measured at the boundary. The same
/// +/-20% rule, character-preserving, on the new baseline.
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
    /// The minimum aggregate kill ratio (Blue kills / Red kills) - the "decisive"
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
    /// weapons per battle - the SEAD mission metric), or null if this engagement is not
    /// banded on it (the pure-air matchups field no ground units).
    /// </summary>
    public Band? GroundKillRate { get; init; }

    /// <summary>
    /// The ship-kill rate band (I2 naval strike: Red ships sunk by Blue weapons per
    /// battle - the naval mission metric), or null if this engagement is not banded on it
    /// (every other leg fields no ships).
    /// </summary>
    public Band? ShipKillRate { get; init; }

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
/// band - the old "skip weapons with fewer than 3 kills" rule is retired, so a low-kill
/// weapon (the F-16's AIM-9X: 2 kills in 464 shots) is pinned as well. The zero-kill
/// side of a 0-floor band is covered by the dead-weapon guard in
/// <see cref="ValidationMatrix.Check"/> (a banded-or-not missile that fired but never
/// *damaged* a target - no <c>Kill</c> or <c>Hit</c> - fails the check); the band itself
/// pins the Pk's upper side.</para>
///
/// <para>T4.2(c) re-derivation: the turn model (the altitude-dependent sustained turn,
/// the AoA-limited instantaneous turn) moved the baselines most where the new limits
/// bite: the WWII dogfight's ratio flipped back to a slight Spitfire edge (0.92 -> 1.16 -
/// the better-turning Spitfire in denser air outweighs the Bf 109's speed/altitude
/// advantage, which the thin-air turn penalty erodes), the F-16's BVR edge shrank to just
/// under the old 2x threshold (2.23 -> 1.91) as the gun's turn-dependent opening
/// narrowed, and the F-22's edge held (3.12 -> 3.18). One guard-state change: the R-27,
/// a dead weapon on the T4.2(b) baseline (828 shots, zero damaging hits), is live again
/// on the T4.2(c) baseline - 0 kills, but its gate-reach shots wound at least one target
/// (the MiG-29's turn authority is weaker at altitude, so the R-27 actually catches up) -
/// so the dead-weapon guard no longer fires on the unmutated model and the canary's
/// expected-guard-failure set is empty again.</para>
/// </summary>
public static class ValidationBands
{
    /// <summary>
    /// F-16 vs MiG-29 (BVR) - the flight-behavior arc baseline (F1-F3): the F-16 destroys
    /// 318, the MiG-29 70 (kill ratio 4.54, 100 seeds). The epoch changes how the AI
    /// pilots defend and merge - the F-pole's fast-jet escape becomes the geometric Break
    /// (F2), the flap guard kills the 1.1 s stub cycle (F2), and the merge yo-yo is gated
    /// on climb authority at the up-leg's half throttle (F3) - so the fight converges
    /// faster and the edge grows (333/90 -> 318/70, ratio 3.7 -> 4.54; decisive ends 58
    /// -> 54). The attrition reshapes with the faster convergence (crashes 1/11 -> 5/2,
    /// landings 489/378 -> 509/399). <b>The R-27's second kill lands</b> (2 kills / 752
    /// shots - its baseline re-centers on a non-zero Pk for the second time, 0.001361 ->
    /// 0.002660; dead again at the 20-seed subset, 0 damaging hits, tripping the
    /// dead-weapon guard there). The AIM-120D holds over the >=0.1 anchor (0.11371 ->
    /// 0.10629, 98/922 - the margin thins but the anchor stays closed; the band floor
    /// sits below the anchor floor, the I1-era documented choice). The AIM-9X 0.05488 ->
    /// 0.05469 (35/640) and the R-73 0.01604 -> 0.01905 (9/561 -> 10/525) move with the
    /// re-shaped dynamics but stay under the 0.1 floor (known gaps: the expired-short
    /// energy budget dominates - median closest approach 346 m / 942 m). The gun Pk
    /// (0.00328 -> 0.00306, 243/79 426) stays inside the 1/200 anchor ceiling. Three
    /// modern Pk anchors still fail in kind (the terminal Pk roll + the expired-short
    /// energy budget - decision point 2 keeps them as known-gap canaries). 86W / 3L / 11T
    /// by kills. The same +/-20% rule, character-preserving, on the new baseline.
    /// </summary>
    public static readonly EngagementBands F16vMig29 = new()
    {
        Engagement = "F16vMig29",
        BlueKillRate = new Band { Min = 2.544, Max = 3.816 },    // baseline 3.18 (+/-20%)
        RedKillRate = new Band { Min = 0, Max = 0.84 },           // baseline 0.7 (0 floor: a more lopsided F-16 win is not a regression; 1.2x ceiling)
        MinKillRatio = 1.5,                                      // baseline 4.54 (a decisive F-16 edge; the documented >=2x anchor passes; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 329.36, Max = 494.04 }, // baseline 411.7 s (+/-20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.085033, Max = 0.127549 }, // baseline 0.106291 (98/922; +/-20%) - holds over the >=0.1 anchor (0.10629 >= 0.1, margin thin); the band floor sits below the anchor floor
            ["R-27"] = new Band { Min = 0, Max = 0.003191 },          // baseline 0.002660 (2/752 - its second kill; the 0 floor stays - the dead-weapon guard's duty - and the ceiling re-centers +/-20% on the new baseline; dead again at the 20-seed subset, where the guard fires)
            ["R-73"] = new Band { Min = 0.015238, Max = 0.022857 },  // baseline 0.019048 (10/525; +/-20%)
            ["AIM-9X"] = new Band { Min = 0.04375, Max = 0.065625 }, // baseline 0.054688 (35/640; +/-20%)
            ["gun"] = new Band { Min = 0.002448, Max = 0.003671 },   // baseline 0.003059 (243/79426; +/-20%)
        },
    };

    /// <summary>
    /// Spitfire vs Bf 109 (WWII dogfight) - the gun-only engagement, the flight-behavior
    /// arc baseline (100 seeds): the Spitfire destroys 331, the Bf 109 239 (kill ratio
    /// 1.38 - still inside the near-parity anchor). The epoch is era-agnostic - F3's
    /// climb-authority gate rides the merge yo-yo of every airframe, props included - so
    /// the dogfight's merges reshape (322/232 -> 331/239: both sides kill more as the
    /// un-yoyo'd converges faster) while the character holds - near-parity, guns-only,
    /// decisive 100/100 (54W / 19L / 27T by kills). The <b>attrition split reshapes</b>
    /// again (crashes 321/163 -> 316/154, landings 64/278 -> 67/250) - the same
    /// fuel-burn-rides-the-flying story the model's own design produces with no new
    /// tuning. The gun Pk rises again (0.00141 -> 0.00143 - 570 kills on 398 934 rounds,
    /// ~700 rounds/kill: the stable gun platform lands more of its bursts on target) -
    /// still inside the 1/600 ceiling and the published spread (7.7 mm ~608 best case,
    /// 30 cal ~4500). The TTFK eases further under the floor (54.6 -> 56.1 s - still the
    /// leg's last failing anchor and its only known-gap canary under decision point 2:
    /// the pass-geometry limit the C2 design-space sweep measured). The direction pin
    /// stays retired (the near-parity engagement has no banded side - the edge has
    /// flipped on both sides across the baselines: 1.71 -> 0.92 -> 1.16 -> 1.22 -> 1.34
    /// -> 1.48 -> 1.69 -> 1.75 -> 1.74 -> 1.39 -> 1.38); the kill-rate bands (+/-20%
    /// each) and the gun Pk band carry the regression detection. The same +/-20% rule,
    /// character-preserving, on the new baseline.
    /// </summary>
    public static readonly EngagementBands SpitfirevBf109 = new()
    {
        Engagement = "SpitfirevBf109",
        BlueKillRate = new Band { Min = 2.648, Max = 3.972 },     // baseline 3.31 (+/-20%)
        RedKillRate = new Band { Min = 1.912, Max = 2.868 },      // baseline 2.39 (+/-20%)
        MinKillRatio = 1.0,                                     // baseline 1.38 (a slight Spitfire edge inside the near-parity band: no decisiveness requirement; the kill-rate bands bound the ratio)
        BlueMustNotLose = false,                                // the edge is a slight Spitfire parity (331 vs 239 kills; 54 of 100 battles Spitfire-won, 19 Bf 109-won), but the pin stays retired: the near-parity engagement has no banded side, and the edge has flipped on both sides across the baselines
        TimeToFirstKill = new Band { Min = 44.88, Max = 67.32 },  // baseline 56.1 s (+/-20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["gun"] = new Band { Min = 0.001143, Max = 0.001715 }, // baseline 0.001429 (570/398934; +/-20% - six decimals so the band does not round away)
        },
    };

    /// <summary>
    /// F-22 vs Su-35S (stealth BVR) - the flight-behavior arc baseline: the F-22 destroys
    /// 441, the Su-35 146 (kill ratio 3.02, 100 seeds). The epoch reshapes this leg's
    /// defense - the F-22's fast-jet escape becomes the geometric Break (F2) and its
    /// climb-shed evasion falls through to the scissors family (F3) - and the cost side
    /// moves with it (441/123 -> 441/146: the Su-35's kills rise as the reshaped evasion
    /// pays; the edge shrinks 3.59 -> 3.02, decisive ends 22 -> 16; crashes 13/7 -> 14/6,
    /// landings 415/180 -> 377/191). <b>The AIM-9X >=0.1 anchor re-opens</b>: 0.1188 ->
    /// 0.07007 (59/842) - the P5 closure was real at its baseline, but the un-yoyo'd
    /// merges + the reshaped evasion cost the IR fight (the shots reach - the expired-
    /// short median drops to 293 m - and the terminal roll does not convert; the 20-seed
    /// slice's 0.07059 foreshadowed the authority's move, not scatter around it). The
    /// AIM-120D holds well over the >=0.1 anchor (0.14880 -> 0.13660, 159/1164). The
    /// other missiles stay under the 0.1 floor: the R-73 0.01274 -> 0.01290 (15/1163)
    /// and the R-77 0.04127 -> 0.04524 (66/1459) - known gaps (decision point 2): the
    /// expired-short energy budget (median closest approach 798-977 m) and the terminal
    /// Pk roll are the limiters. The gun Pk holds (0.00244 -> 0.00284, 288/101 456 -
    /// inside the &lt;=1/200 anchor). Three missile Pk anchors fail in kind (decision
    /// point 2 keeps them as known-gap canaries - the set grows 8 -> 9). 91W / 3L / 6T
    /// by kills. The same +/-20% rule, character-preserving, on the new baseline; every
    /// weapon kills in the baseline, so all five get +/-20% bands.
    /// </summary>
    public static readonly EngagementBands F22vSu35 = new()
    {
        Engagement = "F22vSu35",
        BlueKillRate = new Band { Min = 3.528, Max = 5.292 },      // baseline 4.41 (+/-20%) - unchanged: the F-22's 441 kills hold exactly
        RedKillRate = new Band { Min = 0, Max = 1.752 },            // baseline 1.46 (0 floor: a more lopsided F-22 win is not a regression; 1.2x ceiling)
        MinKillRatio = 1.5,                                      // baseline 3.02 (a clear F-22 edge; no upper bound)
        BlueMustNotLose = true,
        TimeToFirstKill = new Band { Min = 327.36, Max = 491.04 }, // baseline 409.2 s (+/-20%)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AIM-120D"] = new Band { Min = 0.109278, Max = 0.163918 }, // baseline 0.136598 (159/1164; +/-20%) - holds well over the >=0.1 anchor (closed)
            ["R-77"] = new Band { Min = 0.036189, Max = 0.054284 },       // baseline 0.045236 (66/1459; +/-20%)
            ["R-73"] = new Band { Min = 0.010318, Max = 0.015477 },      // baseline 0.012898 (15/1163; +/-20%)
            ["AIM-9X"] = new Band { Min = 0.056057, Max = 0.084086 },   // baseline 0.070071 (59/842; +/-20%) - the P5 closure re-opens (0.1188 -> 0.07007): the reshaped WVR geometry costs the IR fight; the anchor fails in kind again (known-gap canary, decision 2)
            ["gun"] = new Band { Min = 0.002271, Max = 0.003406 },      // baseline 0.002839 (288/101456; +/-20%) - inside the <=1/200 anchor
        },
    };

    /// <summary>
    /// F-15EX strike package vs SAM network (SEAD, C5) - the C4 engagement with the named
    /// HARM content (AGM-88C/E, Kh-31P) instead of the placeholder ARM; the character is
    /// unchanged across the pilot-smoothing epoch and the flight-behavior arc alike (the
    /// ARMs target ground emitters - no aircraft-decoy path; stand-off suppression never
    /// lets the package's jets evade, so the F2/F3 evasion reshuffle never reaches this
    /// leg - the baseline stands byte-identical: 0/0 kills, 1.0 site/battle, the AGM-88C
    /// 97/1600, the AGM-88E 3/1600, landings 600/0). The character is still <b>stand-off
    /// suppression</b>: the
    /// salvo (8 jets x 4 ARMs, the 20 s per-emitter cooldown) goes out at stand-off range
    /// - the AGM-88's seeker range equals its launch range (the C4 reachability fix) at
    /// Mach 2.5 - the first AGM-88C kills the fixed battery while the package is still
    /// outside its envelope, and the battery never fires (0 of 8 missiles across the 100
    /// seeds), so the Red kill rate is 0 - the [0, 0] pin of the one-sidedness (the
    /// structural Blue [0, 0] analogue: a 0 baseline pins, it does not widen). No aircraft
    /// kill in any battle -> no time-to-first-kill to band (dropped, not zeroed). The
    /// ground-kill rate is unchanged (1.0 sites/battle - the EW radar and the roaming
    /// mobile SAM survive; the fixed battery is the one emitter the route kills) and the
    /// loss exchange stays loss-free (the loss-exchange anchor passes). What the epoch
    /// moves is the <i>endgame timing</i> - the one C5 quantity that was never banded:
    /// the landings rise 286 -> 600 (~6 per battle, zero losses - the smoother,
    /// G-moderated flight burns less and the dry-wing RTB now completes for most jets,
    /// where Phase 4/5's burn/bingo re-shape had pulled it off the ~4174 s stand-down);
    /// the decisive ends stay 0 (every battle still runs to the 45 000 tick cap,
    /// 0W/0L/100T). This is the measurement, recorded not chased (the C5 precedent for
    /// the unbanded ending quantities). The AGM-88C Pk (0.06063 - 97 kills / 1600 shots)
    /// holds the C4 band's effectiveness (0.061875 -> 0.060625 - two battery's worth of
    /// salvo shifted to the E). The AGM-88E fires 1600x with <b>3 kills</b> (3/1600 =
    /// 0.001875; the epoch's 1 kill) - the salvo overkill shifted again: in three battles
    /// the battery did not die to a C's first, and a re-targeted E found the still-live
    /// emitter and killed it (those battles' C shots killed nothing - the 97 + 3 = 100
    /// ground kills, one site per battle either way). The dead-weapon guard is silent via
    /// the kills themselves (the TargetLost exemption still covers the remaining shots'
    /// overkill). The Kh-31P never appears (Red fields no aircraft). The SAM band is
    /// dropped: the SAM never fires (the Vietnam anchor becomes unmeasurable - a
    /// documented gap, not an anchor edit). All 100 battles are 0-0 ties; the losses stay
    /// zero (crashes 0/0, landings 600/0). The same +/-20% rule on the new baseline; the
    /// [0, 0] Red kill-rate band is the character pin (suppression must work, losses must
    /// stay zero). Bombs: 0 released - the battle-level geometry is the binding constraint
    /// (the 9 km-altitude ballistic solution drifts ~13 km downrange; the route passes
    /// 4.5-46.6 km from the targets), the accepted caveat - the mechanism is pinned by the
    /// unit canaries (BombTests).
    /// </summary>
    public static readonly EngagementBands F15ExvSamNetwork = new()
    {
        Engagement = "F15ExvSamNetwork",
        BlueKillRate = new Band { Min = 0, Max = 0 },              // baseline 0.0 - structural: Red fields no aircraft, so Blue can never kill one (the one-sidedness pin)
        RedKillRate = new Band { Min = 0, Max = 0 },               // baseline 0.0 (0 SAM kills / 100 battles) - stand-off suppression: the battery dies before the package enters its envelope (the C5 character pin; holds at the epoch boundary)
        MinKillRatio = 1.0,                                        // no decisiveness requirement - the one-sided engagement has no kill-ratio to band (Blue 0 / Red 0)
        BlueMustNotLose = false,                                   // the strike mission is not a dominance pin - the loss-exchange anchor (aircraft lost per site destroyed) carries the realism check
        TimeToFirstKill = null,                                    // no aircraft kill in any battle (stand-off suppression) - unmeasurable, dropped (C5)
        GroundKillRate = new Band { Min = 0.8, Max = 1.2 },        // baseline 1.0 sites/battle (the SEAD mission metric; unchanged from C4 - the EW radar + mobile SAM survive)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AGM-88C"] = new Band { Min = 0.0485, Max = 0.07275 }, // baseline 0.060625 (97/1600; +/-20%) - the C4 ARM band survives the re-key, the F-track, and the epoch (the same effectiveness under its real name)
        },
    };

    /// <summary>
    /// F/A-18F strike package vs surface group (naval strike, I2) - the naval-strike half
    /// of C4, measured at the flight-behavior arc baseline (F1-F3). The character:
    /// <b>a stand-off salvo that buys one hull - at the price of the package's edge</b>.
    /// The package launches its AShMs from stand-off (the 120 km envelope) and the whole
    /// 16-round salvo commits on the <i>nearest</i> hull (the side action's best-contact
    /// scan does not re-target while a ship lives): the corvette sinks - <b>exactly one
    /// ship per battle at both cadences</b> (100/100, 20/20) - while the rest of the
    /// defended group survives (the overkill tail dies on the corpse: 1 456 of the 1 600
    /// shots the gate predicted to hit expire short of the fuze gate; the 144 that close
    /// on it yield 100 damaging hits - all inside the lethal radius, which equals the 30 m
    /// proximity fuze, so every fuze success is a sink or a Pk failure, no AShM wound class
    /// exists, Damaging = Kills = 100; the AGM-84D tally is <b>byte-identical to the I1
    /// and pilot-smoothing baselines</b> - 100/1600 - the salvo geometry is fixed and the
    /// epoch does not move it). The cost side is the defended sea area's teeth: the ships'
    /// area-defence SAMs (the generic "SAM", 20 rounds - 8/4/8 - + the 60 s reload) shoot
    /// <b>3.06 jets per battle</b> (the pilot-smoothing 3.22 - the package's new evasion
    /// (F2's Break substitution + F3's scissors-family fall-through) reshapes the
    /// attrition the SAMs land; the leg's RedKillRate is attrition, not an air fight).
    /// The Blue kill rate is the structural [0, 0] pin of the one-sidedness (Red fields
    /// no aircraft); the ship-kill rate is the mission metric. The ship SAM's Pk (0.04709,
    /// 306/6498 - the pilot-smoothing 0.0514, 322/6264) lands <b>inside</b> the published
    /// Vietnam SA-2/SA-3 spread [0.009, 0.057] - the anchor closes at the nightly cadence,
    /// and the epoch's reshuffle pulls the 20-seed slice inside too. The AGM-84D is banded,
    /// not anchored: the Falklands 1982 air-launched Exocet record (5 fired / 3 hit / 2
    /// sunk) is a hit record at n=5 whose quantity mapping is ambiguous - cited
    /// qualitatively (docs/validation.md), the dropped-SAM-band precedent governs. 0W /
    /// 98L / 2T by kills (the Red "wins" are the attrition side's), 2 decisive ends, 22
    /// crashes / 76 landings (the pilot-smoothing 18 / 95 - the epoch's reshaped evasion
    /// shapes the package's attrition split the way it shapes every leg's). The same
    /// +/-20% rule, character-preserving, on the measured baseline.
    /// </summary>
    public static readonly EngagementBands Fa18FvSurfaceGroup = new()
    {
        Engagement = "Fa18FvSurfaceGroup",
        BlueKillRate = new Band { Min = 0, Max = 0 },              // baseline 0.0 - structural: Red fields no aircraft (the one-sidedness pin; holds at both cadences)
        RedKillRate = new Band { Min = 2.448, Max = 3.672 },       // baseline 3.06 (+/-20%) - the ship-SAM attrition on the package (306/100 battles; the leg's cost side - the epoch's reshaped evasion reshapes it: 322 -> 306)
        MinKillRatio = 1.0,                                        // no decisiveness requirement - the one-sided engagement has no kill-ratio to band (Blue 0; the mission metric carries the check)
        BlueMustNotLose = false,                                   // the strike mission is not a dominance pin - the ship-kill rate carries the mission check
        TimeToFirstKill = new Band { Min = 321.44, Max = 482.16 }, // baseline 401.8 s (+/-20%) - the first kill is an aircraft kill: the ship SAMs' attrition (the salvo's sinks are not aircraft kills)
        GroundKillRate = null,                                     // no ground units (the naval leg)
        ShipKillRate = new Band { Min = 0.8, Max = 1.2 },          // baseline 1.0 ships/battle (+/-20%) - the mission metric: the salvo buys exactly one hull per battle (deterministic at both cadences: 100/100, 20/20)
        WeaponPk = new Dictionary<string, Band>
        {
            ["AGM-84D"] = new Band { Min = 0.05, Max = 0.075 },     // baseline 0.0625 (100/1600; +/-20%) - every damaging hit sinks (Damaging = Kills = 100: lethal radius = the 30 m proximity fuze, no wound class); the dilution is the short-expiry tail (1 456/1 600). Byte-identical at both cadences and across the epoch (the salvo's geometry is fixed)
            ["SAM"] = new Band { Min = 0.037673, Max = 0.05651 }, // baseline 0.047091 (306/6498; +/-20%) - the ship SAM's area-defence Pk; inside the Vietnam anchor at both cadences
        },
    };

    /// <summary>All bands, in the order of <see cref="CanonicalEngagements.All"/>.</summary>
    public static IReadOnlyList<EngagementBands> All { get; } = new[]
    {
        F16vMig29,
        SpitfirevBf109,
        F22vSu35,
        F15ExvSamNetwork,
        Fa18FvSurfaceGroup,
    };

    /// <summary>The bands for the named engagement (throws if unknown).</summary>
    public static EngagementBands For(string engagement) =>
        All.Single(b => b.Engagement == engagement);
}

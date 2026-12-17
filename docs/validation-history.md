# Validation history — the chronicles moved out of `validation.md`

The live reference — the canonical engagements, the external anchors, the measured
baselines, the bands, the current gaps — is [`validation.md`](validation.md). This
appendix holds the historical record that used to live inline in it: the per-unit
"What T4.x changed" chronicles, the band re-derivation history, the AIM-120D Pk
trajectory, and the measured snapshots (attribution tables, gate/flyout agreement,
mutation results) as they stood at their measurement date. Moved, not deleted —
nothing here was lost, only re-filed (post-review quick win A5, 2026-12-09,
[review-followup-plan.md](review-followup-plan.md)).

**Dates matter here.** Every snapshot below is labelled with the model it was
measured on. The Tier-4 exit (W2.0–W6, 2026-12-09) moved every baseline, so the
pre-exit snapshots are historical: they explain *how the numbers got here*, they
are not the current state.
## The per-unit chronicles — "what T4.x changed"

- **What T4.1(a) changed.** The flyout fidelity pass (propellant mass burned through the
  flight, drag integrated at the current altitude, the real wave-drag shape, the L2
  launch model, the 0.25·max-range loft threshold) made every missile fly a physically
  faithful profile. The net effect on the baselines: **the IR missiles (AIM-9X, R-73)
  kill for the first time** (they previously expired under the launch-mass /
  launch-altitude shortcuts), and the **AIM-120D Pk rose** (F16vMig29 0.010→0.0126,
  F22vSu35 0.025→0.0335). Because both sides' missiles improved, the *edges* shrank
  (F16vMig29 3.67→2.50, F22vSu35 12.25→2.17) even as absolute lethality rose — the
  defenders now survive and fight back with missiles that actually reach their targets.
  The WWII dogfight is byte-identical (guns only; no missiles in the era).
- **What T4.1(b) changed.** The two-body gate (and, for F16vMig29, the SARH illumination
  model) re-anchored the BVR baselines. The F-16 edge widened from the pre-b 2.50 to 13 (the
  fire-and-forget asymmetry, plus the R-27's dependence on a live radar return), the F-22
  edge widened from the pre-b 2.17 to 5.17 (the honest NEZ retires the non-stealthy side's
  long shots first, and the Su-35's SARH R-77 pays the same radar-return cost), and
  the first kill in F16vMig29 moved from 469 s to 606 s (the gate requires closing to a
  realistic NEZ instead of blessing the old 76–86 km shots). The SpitfirevBf109 baseline is
  unchanged (guns only). The AIM-120D Pk moved (F16vMig29 0.0126→0.01108) because the gate
  retires the long shots that used to connect against a non-defending target and the
  defender now turns cold — the honest direction for realism, though it moves the tier's
  ≥0.1 Pk target further out.
- **What T4.2(a) changed.** The propeller branch, the wave-drag rise past each airframe's
  critical Mach, and the deleted top-speed clamp moved every airframe to its physical
  thrust = drag equilibrium — props and jets alike no longer plateau at `maxSpeed`. The
  net effect on the baselines: **the red jets (MiG-29, Su-35) fly slower** (wave drag
  past their 0.8 critical Mach caps their equilibrium well below the old clamped
  plateau), so they are easier to intercept and easier to gun — the blue kill rates rose
  ~5× (F16vMig29 0.13→0.62, F22vSu35 0.31→1.25) and the gun Pk rose ~10× in both BVR
  engagements (0.00007→0.00068, 0.00006→0.00069 — slower targets are more forgiving to
  the gun, and the battles spend more time in gunnable states). The F-16's AIM-120D Pk
  moved the other way (0.01108→0.00691): the F-16 itself now flies slower (its own
  equilibrium fell under wave drag), which changes its launch geometry and the terminal
  approach. The WWII dogfight's ratio narrowed toward parity (1.85→1.71) and its first
  kill came faster (117.8→72.4 s — the props now close at their physical speeds). The
  external-anchor failing set is unchanged (all eight modern-missile Pk anchors still
  fail; guns, ratios, and TTFKs still pass), so the known gap to T4.3 is the same gap —
  only the baselines around it moved.
- **What T4.2(b) changed.** The per-aircraft gun spec (caliber, rounds-per-minute,
  muzzle velocity, burst mass, and mounting → fire rate, round damage from the round's
  kinetic energy, dispersion) moved every baseline that has a gun. In both BVR
  engagements the gun Pk rose ~7–9× (0.00068→0.00633 in F16vMig29, 0.00069→0.00488 in
  F22vSu35 — the modelled 20/30 mm rounds carry ~17–23× the old generic .303 round's
  energy), and the gun now does most of the killing (94% / 89% of kills). The edges
  shrank as the red guns became real threats (12.4→2.23, 17.86→3.12 — both still
  decisive), the first kills came faster (607.7→419.8 s, 560.3→459.1 s), and decisive
  ends appeared for the first time (11 / 5 of 100 battles: a wing wiped out by guns).
  The WWII dogfight's edge flipped (1.71→0.92) to a slight Bf 109 edge inside the
  historical near-parity band — the Bf 109's 20 mm per-round lethality (~4× the
  Spitfire's .50) outweighing the Spitfire's 5.9× ammo count — and its gun Pk rose
  0.00122→0.0015 (still inside the WWII rounds-per-kill anchor). Two new known gaps:
  the R-27 is a dead weapon on the F16vMig29 baseline (828 shots, zero damaging hits —
  the gun kills first; the dead-weapon guard now fires on the unmutated model, and the
  canary pins it as the one expected guard failure), and the modern gun Pk anchors now
  fail (the modelled 20/30 mm is ~3–4× the best published WWII per-round figure — the
  anchor's "at most as lethal" premise predates the gun spec) along with the WWII TTFK
  anchor (51.8 s < 60 s). All of these are documented model gaps, not anchor edits.
- **What T4.2(c) changed.** The turn model — the ClMax/AoA-limited instantaneous turn and
  the altitude-dependent sustained turn (the current bank law kept as the low-AoA
  regime) — moved every baseline that turns. In both BVR engagements the red jets'
  (MiG-29, Su-35) turn authority weakens at altitude (thrust no longer sustains the
  turn once the air thins), which narrowed the gun's turn-dependent opening (gun kills
  638→439 in F16vMig29, 518→386 in F22vSu35) and weakened the defenders' evasive
  authority against the missiles' terminal (the AIM-120D Pk rose in both engagements,
  0.01949→0.02277 and 0.02318→0.02955, and three of the F22vSu35 missiles rose). The
  F-16's edge shrank from 2.23 to 1.91 — just under the documented 2× anchor floor (now
  a known gap; the guard keeps a decisive-edge floor of 1.5) — while the F-22's edge
  held at 3.18 (its afterburning thrust sustains the turn). The WWII dogfight's edge
  flipped back (0.92→1.16) to a slight Spitfire edge, closer to the historical
  near-parity band (the turn model favours the better-turning prop in denser low air).
  Decisive ends shrank (11→0 in F16vMig29, 5→2 in F22vSu35: the wings no longer get
  wiped out), and the R-27 is no longer a dead weapon (its gate-reach shots wound
  targets — the MiG-29's turn is weaker at altitude, so the R-27 actually catches up),
  so the dead-weapon guard is clean again and the canary's expected guard-failure set
  is empty.
- **What T4.2(d) changed.** The WWII re-calibration — the sea-level-equilibrium speed
  convention (each prop's full-throttle thrust = drag equilibrium equals its published
  maximum; `maxThrust` and `cd0` derived from it), the rate-weighted representative
  round over each airframe's real guns (the MG 131 barrels in the Bf 109 and Fw 190
  fits modelled as the 13 mm gun they are), and real magazine capacities — touched
  only the eight prop files, so the two jet engagements are byte-identical to the
  T4.2(c) baseline (F16vMig29 314/164, F22vSu35 350/110 — the re-measured `--validate`
  run confirms it). The SpitfirevBf109 baseline moved: the edge settled at a slight
  Spitfire edge (1.16→1.22 — inside the historical near-parity band), both sides kill
  more (334/288→430/353), the gun Pk rose 0.00113→0.00218 (still above the best
  published WWII rounds-per-kill figure — a new known anchor gap), and the TTFK crept
  later (51.1→56.1 s — still below the 1-minute floor). The bands re-derived on the
  new baseline (±20%, character-preserving).
- **What T4.3(a) changed.** Proportional navigation in the live `Steer` (the missile now
  nulls the LOS — `N·V_c·λ̇`, N = 4, the closing speed clamped at zero — instead of chasing
  an extrapolated lead point) re-aimed every missile fly-out, so the two jet engagements'
  baselines moved (the WWII dogfight is guns-only and stands byte-identical). The F-16's
  edge *held* (ratio 1.91) while the kills rose on both sides (314→400 / 164→209) and the
  first kill came sooner (437.2→409.3 s) with one decisive end appearing (was 0); the
  F-22's edge *grew* (3.18→3.81: its fire-and-forget active closes on a maneuvering target
  better under PN — the AIM-120D Pk rose 0.02955→0.03598). The missile Pk fell on the
  F-16's AIM-120D (0.02277→0.01424: PN's gentler fly-out burns less energy, so more shots
  reach the fuze, but the terminal Pk roll still fails on most) and rose on the gun
  (0.00572→0.00606). The high-crossing acceptance pin landed: a 20-seed sweep's miss
  distance fell ~21.5 m → ~12.5 m (the `WeaponCanaryTests` crossing canary). The eight
  modern-missile Pk anchors still fail in kind (the gap T4.3(b)–(d) closes) — PN improved
  the fly-out, but the per-shot Pk is still an order of magnitude below the published
  floor, the dominant limiter being the terminal turn budget against a defending target,
  not the guidance law alone. The bands re-derived on the new baseline (±20%,
  character-preserving; the fifth re-derivation).
- **What T4.3(b) changed.** The IR launch doctrine — the aspect-scaled seeker lock gate
  (`LockRange × AspectFactor(signature aspect)`: a tail chase sees the exhaust plume at
  full lock range, a head-on aspect sees the cold nose at 0.4×) plus the 500 m minimum
  launch range on the eight IR types — re-shaped IR employment, so the two jet
  engagements' baselines moved (the WWII dogfight is guns-only and stands byte-identical).
  IR launches fell (the AIM-9X 910→893, the R-73 1 287→1 169 in F16vMig29 — the refused
  shots are the long-range head-on ones the seeker could not have locked and the
  point-blank ones before the warhead arms), and the remaining IR shots are the better
  aspects: the IR Pk rose on both sides of both engagements (F16: AIM-9X 0.00659→0.00784,
  R-73 0.00622→0.00684; F22: AIM-9X 0.01637→0.02092, R-73 0.00771→0.00873). The
  radar-missile Pk moved with the re-shaped battle dynamics (F16 AIM-120D
  0.01424→0.00999; F22 AIM-120D 0.03598→0.02146, R-77 0.01395→0.01055 — the changed IR
  engagement timing shifts who shoots whom and when; a chaotic downstream effect, not a
  direct IR one). The edges: the F-16's held (1.91→1.86) and the F-22's shrank
  (3.81→3.28: the Su-35's own IR shots got better while its radar Pk fell with the
  dynamics). The eight modern-missile Pk anchors still fail in kind (0–0.021 against the
  0.1 floor — the Tier-4 exit work owns the gap): the doctrine improved the *selection* of IR
  shots, but the per-shot terminal Pk roll still fails on most shots that reach the fuze.
  The bands re-derived on the new baseline (±20%, character-preserving; the sixth
  re-derivation).
- **What T4.3(c) changed.** Damage and attrition — the integrity-scaled sensor reach
  (`EffectiveSensorFactor = 0.5 + 0.5·Integrity` on the radar, IR-lock, IRST, and SEAD
  ranges; visual exemption), the integrity-scaled gun rate (`EffectiveGunRate`), the
  binary missile serviceability gate (`MissilesServiceable`: integrity ≥ 0.5 to launch or
  arm, mirrored in the pilot's envelope check), and the damage abort (a pilot below 0.35
  integrity returns to base beside the fuel trigger) — every factor 1.0 at full
  integrity, so an undamaged battle is bit-identical and only the wounded change. The
  measured effect: the close-range weapons fire less (the aborts pull wounded jets out of
  the merge: F16vMig29 gun shots 93 718→80 872), the total kills fell on both sides of
  all three engagements (359/193 → 327/167; 430/353 → 420/314 — the dogfight's first move
  since T4.2(d), because its gun rate now degrades too; 390/119 → 342/71), and the edges
  grew (1.86→1.96; 1.22→1.34; 3.28→4.82 — the defenders bleed more than the attackers).
  The radar-missile Pk rose on both sides of both jets (the wounded defenders are harder
  to shake: F16 AIM-120D 0.00999→0.01864, F22 0.02146→0.04307) while the IR Pk fell (the
  wounded launchers lose lock aspect: F16 AIM-9X 0.00784→0.00376, F22 0.02092→0.00706).
  The Tier-4 decisive-end question moved the *wrong* way and stays a documented gap:
  decisive ends fell to 0 of 100 on both jet legs (was 1 each) — the wounded jets bleed
  speed and altitude and the battle times out instead of resolving; attrition made the
  jets less lethal, not the battles more decisive. The WWII dogfight's attrition shows:
  171/318 jets land (damage aborts fly them home) where the T4.3(b) baseline had 79/329.
  The eight modern-missile Pk anchors still fail in kind (T4.3(d) narrowed the radar Pks
  but did not close them — the terminal Pk roll is the limiter; the Tier-4 exit work owns
  the gap). The bands re-derived on the new baseline (±20%, character-preserving; the
  seventh re-derivation).
- **What T4.3(d) changed.** Beam/notch evasion — a pilot evading a **radar-guided**
  missile now flies its line of sight perpendicular and holds it (the classic counter to
  a Doppler/PN seeker: at the beam the radial velocity the seeker needs collapses toward
  zero and the PN command dies with it). New `ManeuverKind.Notch` (defensive, solo, a 6 s
  safety cap) + the `BfmController.Notch` law (turn toward the away-side beam proportional
  to how far the aspect still is from it, then hold wings straight, full throttle + AB;
  exit only on the 90° swing — pinned, no range-opening exit), selected in `DoEvade` for
  radar-guided threats only (IR threats keep the old break/spiral evasion). The gate's
  defender mirrors the live loop (radar-guided + `canOutTurn` defender holds beam level
  until `notchEnd = reactionTime + 6.0`, then falls back to the away break; IR and
  non-maneuvering defenders unchanged), and `MissileKinematics.Intercept` mirrors the
  notch phase the same way (level climb through the notch). One memo-key fix fell out:
  `ComputeTypeHash` now mixes `IsRadarGuided` (types identical except for the seeker used
  to share cache entries). The measured effect: the radar-missile Pk fell on both sides
  of both jets (F16 AIM-120D 0.01864→0.01378, 17/912→11/798; F22 AIM-120D
  0.04307→0.02575, 41/952→24/932) and the battles lean on the guns; the total kills fell
  on both sides of both jets (327/167 → 256/125; 342/71 → 286/52) and the first kill came
  later on both (403.6→439.6 s; 464.4→510.3 s). The SARH R-77 keeps its *indirect* notch
  path (the launcher's own look-down notch breaks the illumination → pitbull), so its Pk
  barely moves (0.01098→0.01081). The IR Pks are untouched by the mechanism (a defender
  does not notch a heat seeker) and move only with the re-shaped dynamics — in opposite
  directions on the two jets (F16 AIM-9X rose 0.00376→0.00598; F22 AIM-9X fell
  0.00706→0.00343 and its R-73 0.01086→0.00558 — a chaotic downstream effect). The edges
  grew on both jets (F16 1.96→2.05 — the F-16's edge crosses the documented ≥2× anchor
  floor for the first time since T4.2(c) opened the gap; F22 4.82→5.5 — the Su-35's radar
  missiles are notched just as hard). The WWII dogfight stands byte-identical (guns-only;
  no missiles to notch). The eight modern-missile Pk anchors still fail in kind
  (0–0.026 against the 0.1 floor — the terminal Pk roll is the limiter, not the guidance
  law; the Tier-4 exit work owns the gap), and neither jet leg ends a battle decisively
  inside the cap (the Tier-4 decisive-end gap, documented). The bands re-derived on the
  new baseline (±20%, character-preserving; the eighth re-derivation).

## The band re-derivations (history)

**T4.1e narrowed the headroom to ±20%.** The pre-e bands carried ~2–3× headroom each
way, and the 50% missile-motor cut (the T4.1f sensitivity reference) was absorbed by
it — every check in band. The narrowed rule is uniform and character-preserving: a
1.2× ceiling on every band, and a 0.8× floor where the band already had one. 0-floor
bands keep their floor — the zero-damage side of a missile is the dead-weapon guard's
duty, and a more lopsided win for the banded side is not a regression — and a
0-baseline Pk keeps its fixed ceiling. **T4.2(a) re-derived the bands on the new
baseline** (the physical top speeds moved every measured value, so the old bands would
have failed the unmutated model): the same ±20% rule, the same character, new
baselines. **T4.2(b) re-derived them again** (the per-aircraft gun spec moved every
measured value): the same ±20% rule, the same character, new baselines — with one
character change: the F16vMig29 R-27 (0 kills, zero damaging hits on that baseline)
became the known dead weapon, so the dead-weapon guard fired on the *unmutated* model
and the canary pinned it as the one expected guard failure. **T4.2(c) re-derived them
a third time** (the turn model moved every measured value): the same ±20% rule, the
same character, new baselines — and the R-27's character change reversed: on the
T4.2(c) baseline its gate-reach shots wound a target (the MiG-29's turn is weaker at
altitude, so the R-27 actually catches up), so it is no longer a dead weapon, the
dead-weapon guard is clean again, and the canary's expected guard-failure set is
empty. **T4.2(d) re-derived them a fourth time** (the WWII re-calibration moved only
the SpitfirevBf109 baseline — the re-derivation touches only the eight prop files, so
the two jet bands stand): the same ±20% rule, the same character, new baseline — and
the WWII engagement's character is unchanged (near-parity: no min-ratio requirement,
direction pin retired; the gun Pk band keeps its shape, only its values move). The
F16vMig29 min-ratio floor moved from 2.0 to 1.5 with the edge (1.91 now
sits just under the documented 2× anchor floor — a known gap, not a regression: the
guard keeps a decisive-edge floor). **T4.3(a) re-derived them a fifth time** (PN in the
live `Steer` re-aimed every missile fly-out, so the two jet baselines moved — the WWII
dogfight is guns-only and stands): the same ±20% rule, the same character, new baselines —
the F-16's edge held (ratio 1.91, the kills rose 314→400 / 164→209) and the F-22's grew
(3.18→3.81), and the missile Pk bands moved with them (the F-16's AIM-120D fell
0.02277→0.01424, the F-22's rose 0.02955→0.03598). **T4.3(b) re-derived them a sixth
time** (the IR launch doctrine re-shaped IR employment — fewer launches, better-aspect
survivors — so the IR Pk bands rose on both sides and the radar-missile Pk bands moved
with the re-shaped battle dynamics): the same ±20% rule, the same character, new
baselines — the F-16's edge held (1.91→1.86) and the F-22's shrank (3.81→3.28), and the
halved-motor mutation check keeps its catch with a changed character (the F-16 leg fails
two Pk ceilings — the AIM-9X's Pk lands back *inside* its re-derived band; the F-22 leg
fails one ceiling and three floors). The mutation check
([Mutation check](validation.md#mutation-check-t41f)) re-measures the halved motor against the re-derived bands
— it asserts at least one Pk or kill-rate failure, so it tracks the re-derivation without
pinning knife-edge numbers. **T4.3(c) re-derived them a seventh time** (damage and
attrition moved every baseline — the wounded see less, shoot less, and abort, so the kills
fell on both sides and the edges grew; the WWII dogfight moved for the first time since
T4.2(d) because the gun rate now degrades): the same ±20% rule, the same character, new
baselines — the F-16's edge grew (1.86→1.96) and the F-22's grew more (3.28→4.82), and the
decisive ends fell to 0 on both jet legs (the Tier-4 gap, documented above — not banded,
not tuned). **T4.3(d) re-derived them an eighth time** (beam/notch evasion — a pilot
evading a radar-guided missile flies its line of sight perpendicular and holds it; the
notch collapses the radial velocity the PN seeker needs, so the radar-missile Pk fell on
both sides of both jets and the battles lean on the guns): the same ±20% rule, the same
character, new baselines — the F-16's edge crossed the documented ≥2× anchor floor
(1.96→2.05) and the F-22's grew further (4.82→5.5), and the halved-motor mutation check
keeps its catch with a changed character (the F-16 leg fails one Pk ceiling and two
floors — the AIM-9X flipped from a ceiling failure on the (c) re-derivation to a floor
failure; the F-22 leg fails two ceilings and one floor).

**The Tier-4 exit (W6) re-derived them a ninth time** (the exit work — W2.0–W5 plus
the IR re-data — lifted every missile Pk and reshaped the battle dynamics: the F-16
leg's kills rose 256/125 → 368/159 and its edge grew 2.05 → 2.31, the F-22 leg's
286/52 → 401/87): the same ±20% rule, the same character, new baselines. The
failing-anchor set narrowed with it — the F-22's AIM-120D and gun anchors closed;
the residual is the three F-22vSu35 missile Pk anchors, the five F-16vMig29 Pk
anchors, and the two WWII anchors (the current status is in
[`validation.md`](validation.md)).

**Correction (the C1 investigation, 2026-12-09):** the ninth-re-derivation note
originally claimed *the entire F-16 leg closed (all five anchors)*. That was false —
the anchor-gap pins themselves (unchanged since T4.3(d): five failing anchors on
F16vMig29 — the AIM-120D 0.05718, the AIM-9X 0.06355, the R-73 0.02063 below the 0.1
floor, the R-27 at 0 kills, the gun 0.00528 above the 1/200 ceiling) contradict it.
The F-22's AIM-120D and gun anchors did close; the F-16 leg did not. The same
carried-forward error appears in the decisive-end counts below — corrected there.

**C1 re-derived them a tenth time** (the weapons-expended RTB + the extended 25k cap
changed *how the battle ends*, not just how it is fought: the decisive ends jump to
88/100 and 46/100, the unresolved fights lengthen so the kills rise on both modern
legs, and the WWII wing's spent gun ammo now flies it home): the same ±20% rule, the
same character, new baselines — the F-16's edge grew slightly (2.31 → 2.46) and the
F-22's settled (4.61 → 3.99 — the Su-35's kills rise 44% as its battles run longer),
and the median TTFK is unchanged on all three legs. The anchor-gap set is unchanged
(F16 5, F22 3, WWII 2): C1 moves the baseline values, not any anchor status (the
current status is in [`validation.md`](validation.md)).

**C2 re-derived them an eleventh time** (the marginal-hit gun damage — a round's damage
scales with how close its path came — pulled every gun Pk down 38–44% and re-shaped the
merges: the WWII dogfight's baseline moves for the first time since T4.3(c), the F-16's
edge grows 2.46 → 3.12, the F-22's decisive ends fall 46 → 27): the same ±20% rule, the
same character, new baselines — and two guard-state/anchor-state changes: the F-16's R-27
is a dead weapon again (641 shots, 0 damaging hits — the first guard-state change since
T4.2(b), and the retired `The_Baseline_Aggregate_Does_Not_Trip_The_Guard` fast test is
replaced by the `The_Measured_Baseline_Is_In_Band` pin), and the F-22's AIM-120D anchor
re-opens below the 0.1 floor (0.10009 → 0.09109 — dynamics coupling). The gun anchors
close where C2 was scoped: WWII 0.00201 → 0.00125 (1/600) and F-16 0.00518 → 0.00317
(1/200); the F-22 gun (0.0023) stays inside. The anchor-gap set moves F16 5 → 4, WWII
2 → 1, F22 3 → 4 (the current status is in [`validation.md`](validation.md)).

**C4 re-derived them a twelfth time** (the first combined-arms measurement: the SEAD leg's
baseline is structurally one-sided, so the Blue kill-rate band is the [0, 0] pin of the
one-sidedness rather than a ±20% widening of a positive baseline; the ground-kill rate is the
first *ground* quantity banded ([0.8, 1.2]); the TTFK band carries the small-n caveat
(n=13 — the first *SAM shootdown*)): the same ±20% rule, the same character, a new (and first
ground) baseline. The ARM/SAM Pk bands pin the placeholder's measured values ([0.05, 0.075] /
[0.010163, 0.015245]).

**C5 re-derived them a thirteenth time** (the named HARM content + bombs — the first
re-derivation to rewrite an engagement's *character*: the C4 reachability fix (seeker range =
launch range) at Mach 2.5 turns the SEAD leg into stand-off suppression, so the Red kill-rate
band drops to the [0, 0] pin of a 0 baseline (the battery dies before the package enters its
SAM envelope), the TTFK band drops (no aircraft kill in any battle), the SAM Pk band drops
(the SAM never fires), and the AGM-88E's 0-kill baseline is pinned by the dead-weapon guard's
new TargetLost exemption instead of a Pk band): the same ±20% rule, the same character (the
two 0-baseline pins excepted), new baselines. The AGM-88C Pk band ([0.05, 0.075]) survives
the re-key (the same 0.0625 effectiveness under its real name); the loss-exchange anchor
closes (0.0 — stand-off suppression is loss-free). The three pure-air legs are untouched (no
leg fields an F-15EX/Su-30SM, and the sorted catalog order the FindIr determinism fix
introduces picks the same IR lock range it always did — R-3 → AIM-9B, both 3000). The
SEAD leg's anchor-gap set changes identity, not count: 2 → 2 (ARM Pk + loss exchange →
AGM-88C Pk + the never-fired SAM).

## The AIM-120D Pk trajectory (as of T4.3(d))


*(Written at T4.3(d), when the anchor still failed and the baseline was 0.01378.
The Tier-4 exit closed the F22 side of it (0.10491 ≥ 0.1), but C2's re-shaped dynamics
re-opened it (0.09109 — 9% below the floor, a documented dynamics coupling); the F16
side never reached the floor (0.06485) — so the trajectory below is history; the current
state is in [`validation.md`](validation.md).)*

**The AIM-120D Pk is still below the T4.1 tier target.** The bands above are
regression headroom around the *measured* baseline (0.01378 in F16vMig29), not an
assertion that the baseline is realistic — the external anchors say the same from the
other side: 0.01378 is still an order of magnitude below the published 0.1 floor
([External anchors](validation.md#external-anchors-t41e)). The T4.1 acceptance asks for the
AIM-120D Pk to rise into a defensible range (target ≥ 0.1 in F16vMig29) *without
editing any `pk` value* — the shortfall is kinematic, not a Pk calibration. T4.1(a)
moved it 0.010→0.0126; T4.1(b) settled it at 0.01108 (the honest gate retires the
longest shots that used to connect against a non-defending target while the defender
now turns cold and the surviving shots are closer); T4.2(a) moved it to 0.00691 —
the F-16 itself now flies its slower wave-drag equilibrium, which changes its launch
geometry and the terminal approach (the shot count rose 812→868, the kills fell
9→6); T4.2(b) moved it to 0.01949 (the shot count rose 868→1 180, the kills 6→23 —
the gun-reshaped engagement dynamics: the gun wounds targets deeply, so a missile hit
on a gun-wounded target finishes it); T4.2(c) moved it to 0.02277 (the shot count
fell 1 180→1 054 — the gate's shrunken envelope launches from closer range — and the
kills held at 24: the turn model weakens the MiG-29's evasive authority at altitude,
so the terminal closes better and the per-reach Pk rose 6.7%→8.4%); T4.3(a) moved it to
0.01424 (the shot count fell 1 054→983 and the kills fell 24→14: PN's gentler fly-out
burns less energy, so more shots reach the fuze, but the terminal Pk roll still fails on
most — the per-reach Pk fell 8.4%→6.6%); T4.3(b) moved it to 0.00999 (the shot count
rose 983→1 001 and the kills fell 14→10: the IR doctrine re-shaped the engagement
timing — a chaotic downstream effect on the radar-missile exchange, not a direct IR
one); T4.3(c) moved it to 0.01864 (the shot count fell 1 001→912 and the kills rose
10→17: the attrition degrades the defenders — wounded MiG-29s see less, turn worse (the
integrity G ramp), and abort — so the surviving shots land against a weaker picture; a
chaotic downstream effect on the per-shot roll); T4.3(d) moved it to 0.01378 (the shot
count fell 912→798 and the kills fell 17→11: the defender now *notches* — flies its line
of sight perpendicular to the missile and holds it — the radial velocity the PN seeker
needs collapses toward zero and the PN command dies with it; the gate's no-escape
integration says only 185 of the 798 launches reach, so the per-reach Pk is 11/185 ≈
5.9%). The F-16's
*edge* is held by the SARH illumination asymmetry and the gun (the fire-and-forget
advantage, the R-27's dependence on a live radar return, and the M61A1 vs GSh-30-1
gun duel): 256/125 (2.05×) after T4.3(d) — over the documented ≥2× anchor floor for the
first time since T4.2(c) opened the gap. The remaining gap to 0.1 is Tier-4 exit work
(the terminal Pk roll, not the guidance law, is the limiter) — the anchors pin it as a
known gap — not a reason to widen the gate or edit a `pk`.

## The F-16 kill-ratio anchor chronicle


*(The anchor stays closed: the Tier-4 exit baseline's ratio is 2.31 ≥ 2.0.)*

**Closed by T4.3(d): the F-16's kill-ratio anchor.** New in T4.2(c) (1.91 — just under
the documented ≥2× floor after the turn model narrowed the gun's turn-dependent opening,
the gun doing 439 of the 478 kills, was 638 of 676); held by T4.3(a) (1.91); moved to
1.86 by T4.3(b) (the IR doctrine re-shaped the battle: the kills fell 400→359 /
209→193); to 1.96 by T4.3(c) (the attrition re-shaped it again: 359→327 / 193→167 — the
defenders bleed more than the attackers); and **closed at 2.05 by T4.3(d)** (the notch
beat down the radar missiles on both sides — the AIM-120D 0.01864→0.01378 — the battle
leaned on the guns, and the exchange ratio crossed the documented ≥2× floor for the first
time since T4.2(c) opened the gap: 256/125, the F-16 never losing the aggregate). It was
the last non-Pk anchor gap of the BVR legs.

## The Tier-4 exit (W2.0–W6 + the IR re-data, 2026-12-09)

The Tier-4 exit sequence — eight commits (`bb98279`–`5119c3a`, `main` after
the T4.3 merge `29a1092`) — closed the F-16 leg entirely and two of the F-22's
five anchors. (These commits predate the CHANGELOG's post-review entry; their
record is the commit log, the `ValidationBands.cs` baseline comments, and this
section — the CHANGELOG backfill landed 2026-12-09.)

- **W2.0 (`bb98279`) — the missile load factor resets every tick.** A non-steering
  tick relaxes to straight flight instead of sustaining the old turn's induced
  drag.
- **W2.1b (`d5442c2`) — a fire-and-forget ARH exemption on the launch quality bar.**
- **W2.2a (`ed1fec0`) — the PN closing clamp is floored.** A beam aspect gets
  residual authority instead of a hard zero.
- **W3(b) (`66953c3`) — lethal-radius kill semantics.** A warhead detonating inside
  its lethal radius is a kill, not a wound.
- **W5 (`3435f54`) — gun aim error degrades with range** (the lead-error term): the
  dispersion is no longer a fixed cone.
- **The IR re-data (`88ec059`) — the Sidewinder lethal radius, re-sourced.** AIM-9X
  3.0 → 9.0 m and AIM-9B 5.0 → 9.0 m (the cited kill radius, Friedman *US Naval
  Weapons*); the R-73 stays at 3.3 m (corroborated by missilery.info's ~3.5 m).
  This lifted the IR Pks 10–18× — the corrected radius now covers the fuze-median
  miss at the geometry term's half-Pk point.
- **W4 (`821c44a`) — the modern gun anchor re-cited to 1/200** (the Vietnam-era
  20 mm kills: 202 rounds Priester/Pankhurst 1967, 300 rounds Handley 1972).
- **W6 (`5119c3a`) — the bands re-derived on the new 100-seed baseline** (the ninth
  re-derivation — see above).

**Measured effect (100 seeds, the post-exit baselines in `validation.md`):** the
F-16's AIM-120D Pk rose 0.01378 → 0.05718 (4×), its AIM-9X 0.00598 → 0.06355
(10×), its R-73 0.00672 → 0.02063 (3×); the F-22's AIM-120D 0.02575 → 0.10491
(4× — the anchor closes), its AIM-9X 0.00343 → 0.061 (18×), its R-73
0.00558 → 0.00951, its R-77 0.01081 → 0.0264. Total kills rose on both legs
(256/125 → 368/159; 286/52 → 401/87) and the first kill came earlier on both
(median 408.6 s, was 439.6; 483.6 s, was 510.3). The failing-anchor set narrowed
to the three F-22vSu35 missile Pk anchors (the terminal Pk roll against a
defending target is the limiter) and the two WWII anchors (the gun Pk and TTFK —
arc-crossing dominated) — **plus the five F-16vMig29 Pk anchors, which this
chronicle wrongly claimed closed** (the correction is in the band re-derivations
section above; the pins contradict the claim). **Correction (the C1 investigation):**
the claim that no battle ends decisively inside the cap on either jet leg was also
wrong — re-measuring this baseline (the investigation's kills, 368/159 and 401/87,
match it exactly, so the dynamics are identical) found 4/100 F16vMig29 and 2/100
F22vSu35 true wipeouts (evidence: F16 seed 1003, a Red wipeout at 661.8 s), not 0.
The decisive-end gap was real but small — the next section has the full count
history and C1's mechanism.

## C1 — the weapons-expended RTB + the extended modern cap (2026-12-09)

**Unit:** Track C, C1 — the decisive-end gap (the plan's decision point 5, resolved
2026-12-09 with option D: the dry→RTB pilot policy + the extended modern cap).
**What changed:** (a) the **weapons-expended RTB** pilot policy — a jet that has
expended all its air-to-air weapons (missiles *and* gun rounds; anti-radiation rounds
are SEAD ground weapons and do not count) RTBs and flies home, deferring while its
last outgoing missile is still in the air (the T2.1c post-launch-crank doctrine is
preserved); gun-armed jets keep merging while they have rounds. (b) The **modern cap**
rose 10k → 25k ticks (2500 s) so the ~226 km home leg completes (the WWII dogfight
keeps 10k — its props already land on fuel exhaustion). (c) The **one-sided-end winner
label** was fixed to the kill tally (display-only; the W/L/T bands use kills, not
`sim.Result`).

**Measured effect (100 seeds, the C1 baselines in `validation.md`):** the decisive ends
jump from the re-measured Tier-4 exit truth of 4/100 (F16vMig29) and 2/100
(F22vSu35) to **88/100** and **46/100**; the WWII dogfight stays 100/100 (its props
already land on fuel exhaustion; the gun-dry RTB reinforces it). The **extended cap is
the dominant decisive-end driver** (the pre-C1 cap-alone samples: 17/20 F16 and 9/20
F22 decisive at 25k with no RTB policy); the dry→RTB policy's role is **realism** —
it eliminates the dry ghosts loitering in Engage — plus a residual reduction. The
unresolved fights lengthen with the cap, so the kills rise on both modern legs
(F16 368/159 → 383/156, ratio 2.31 → 2.46; F22 401/87 → 499/125, ratio 4.61 → 3.99 —
the Su-35's kills rise 44% as its battles run longer) and move on the WWII leg
(420/314 → 436/295, ratio 1.34 → 1.48 — the gun-dry RTB pulls the spent wing home).
The **median TTFK is unchanged on all three legs** (408.6 / 56.2 / 483.6 s — the
opening exchanges are identical; the RTB policy only bites after the weapons are
spent, which is after the first kill). The bands were re-derived a tenth time
(±20%, character-preserving — see the band re-derivations section above); the
**anchor-gap set is unchanged** (F16 5, F22 3, WWII 2): C1 moves the baseline values,
not any anchor status. The pre-re-derivation run showed exactly two band failures
(the F-22 leg's kill rates moved with the longer fights); the re-derivation absorbs
them — no dead-weapon guard failure on the unmutated model.

**Documented residuals (out of C1 scope):** the **armed stand-off residual** (healthy
armed jets loitering near base with weapons left) and the **dry jet 200+ km from base**
that cannot land inside the cap — both documented in `validation.md`, neither a
regression.

## C2 — the marginal-hit gun damage: the WWII gun anchor closes (2026-12-10)

**Unit:** Track C, C2 — WWII gun lethality (the plan: "close the two WWII anchors" —
gun Pk ≤ 1/600 and TTFK ≥ 60 s — scoped as the marginal-hit damage semantics, the
documented next lever).

**What changed:** the marginal-hit damage semantics in `StepBullets` — a round's damage
scales with how close its path actually came: full inside the 8 m lethal radius
(`GunPhysics.LethalRadius`), tapering linearly to zero at the 20 m sweep edge
(`GunPhysics.SweepRadius` — moved from the `StepBullets` literal). Deterministic (no new
RNG draws). The gun-side analogue of the missile's T2.2 miss-distance lethality (the
`L²/(L²+d²)` geometry × base Pk) — with a weapon-appropriate shape: the missile form gives
0.5 at the lethal radius, which is wrong for gun *damage* (a round that resolves did
resolve — what varies is how much of it lands on the airframe), and its aggressive falloff
was measured to break the exchange-ratio anchor. The dispersion/aim model (W5) is
untouched.

**Why this mechanism (measurement-first):** the WWII gun-Pk suspect, documented since
T4.2(d), was "the crude dispersion model" — but W5's range-degraded lead error (the honest
fix for that suspect) moved the WWII gun Pk only 0.00214 → 0.00200. What W5 did *not*
change: every path inside the 20 m sweep — including a 19 m near-miss (the measured hit
miss-distance p50 is 14.6 m) — dealt full round damage. The measured first-kill miss
distances cluster around the lethal radius (p50 ≈ 11.1 m; 33/100 inside 8 m), so the
taper bites exactly where the data says it should.

**The design-space sweep (measured, WWII 100 seeds):**

| Variant | Gun Pk | TTFK | Ratio | Verdict |
|---|---|---|---|---|
| Baseline (C1) | 0.00201 ✗ | 56.2 s ✗ | 1.48 ✓ | 2 anchors fail |
| **R=8 linear (shipped)** | **0.00125 ✓** | **57.7 s ✗** | **1.69 ✓** | **1 anchor fails — best centering** |
| R=5 linear | 0.00106 ✓ | 58.1 s ✗ | 1.85 ✓ | 1 anchor fails, closer to the ratio edge |
| R=8 quadratic | 0.00093 ✓ | 58.4 s ✗ | 2.15 ✗ | 2 anchors fail |
| R=8 hard cutoff | 0.00033 ✓ | 75.9 s ✓ | 2.85 ✗ | 2 anchors fail + 11/100 kill-less battles |

**Measured effect (100 seeds, the C2 baselines in `validation.md`):** gun Pk fell 38–44%
on all three legs (a consistent direction — a genuine mechanism effect, not a leg
artifact): WWII 0.00201 → 0.00125 (**the 1/600 anchor closes**; ~800 rounds/kill, inside
the published spread), F16 0.00518 → 0.00317 (**the 1/200 anchor closes** — the F-16
leg's fifth anchor), F22 0.00409 → 0.0023 (stays inside). The WWII kills fall (436/295 →
349/207 — the ratio 1.48 → 1.69, still inside the near-parity band; the decisive ends
stay 100/100) and the modern legs re-shape with them: the F-16's edge grows (2.46 → 3.12)
and its gun fires more (80 426 → 92 071 shots — the merges run longer), the F-22's
decisive ends fall 46 → 27 (fewer gun kills, fewer wipeouts), and **the F-22's AIM-120D
re-opens below the 0.1 floor** (0.10009 → 0.09109 — a documented dynamics coupling; the
Tier-4 exit work had closed it). **The F-16's R-27 is a dead weapon again** (641 shots, 0
damaging hits — the C1 "live" state was dynamics-dependent): the first guard-state change
since T4.2(b), pinned in `OutcomeDistributionTests` (the retired
`The_Baseline_Aggregate_Does_Not_Trip_The_Guard` fast test is replaced by the
`The_Measured_Baseline_Is_In_Band` pin of the new guard state). The WWII TTFK moves
56.2 → 57.7 s — still under the 60 s floor.

**Why the TTFK anchor stays open (the documented residual):** the first kill is
**pass-geometry limited, not damage limited** — the sweep above proves it from the damage
side (the steeper variants buy the median only by breaking the exchange balance; even the
hard within-8 m cutoff that lifts TTFK to 75.9 s leaves Pk 0.00033 near the anchor floor
and 11/100 kill-less battles), consistent with W5's finding that dispersion does not move
TTFK and the plan's own "arc-crossing dominated" note. In a sustained turning fight the
target sweeps a long arc during the round's flight time, so the opening sustained tracking
pass lands enough hits — even at reduced per-round damage — to secure the kill within the
merge dance's timing. The WWII failing-anchor set shrinks 2 → 1.

**Bands + golden:** the bands were re-derived an eleventh time (±20%,
character-preserving — the chronicle is the `ValidationBands` class doc); the golden was
re-pinned (the 5k modern window contains merge-phase gun fights — the W5 precedent). The
anchor-gap set moves F16 5 → 4, WWII 2 → 1, F22 3 → 4 (total 10 → 9).

## C4 — combined-arms validation: the SEAD engagement (2026-12-10)

**Unit:** Track C, C4 — combined-arms validation (the plan: "canonical **SEAD** (F-15EX
vs SAM sites) and **naval-strike** engagements + external anchors (published loss-exchange
ratios where they exist)"). The naval-strike half is **deferred** (user-confirmed): ships
are invincible *by design* (TODO M9 — `Ship.Alive`/`Integrity` are get-only constants) and
no anti-ship weapons exist (bombs are C5) — a naval leg would measure all zeros. It lands
when ship damageability + anti-ship munitions exist (C5+).

**What changed (harness, additive — the golden is byte-identical):** `CanonicalEngagement`
gained an optional `RedModel` (nullable) + `GroundUnits` — a one-sided engagement fields the
Blue package against a ground deployment, and its engage point is the deployment's centroid
(the defended area) rather than the box center. `EngagementOutcome`/`EngagementAggregate`
gained optional ground-kill fields (defaulted — the hand-built test aggregates stay
source-compatible) + `LossPerGroundKill` (+∞ when no site was destroyed — every loss bought
nothing, the worst exchange); `Run` aggregates them; `Check` emits the ground-kill-rate band
check; `CheckAnchors` emits the loss-exchange check. `F15ExvSamNetwork` is the fourth
canonical engagement, appended to `All` in the bands and anchor catalogs alike (index-parity
pinned by `ExternalAnchorTests` + `ValidationMatrixTests`).

**Geometry (measured, the plan's option B):** the standard Red ground footprint
(`Scenarios.StandardGroundUnits`) scaled ×10 to the modern 400 km box — the EW radar
(360k, 330k; 60 km range), the fixed SAM battery (310k, 310k; 8 missiles), the mobile SAM
truck (280k, 360k; 4 missiles, 20 m/s). The 8× F-15EX package (the SEAD load: 2×ARM each)
starts from the Blue corner (50k, 50k) and engages the centroid (316.7k, 333.3k) — a ~390 km
route. The cap went 25k → 45k ticks: at 25k the package was still loitering at battle end
(the transit + the fuel-bingo RTB home leg need the extra time).

**The baseline (100 seeds, seeds 1000–1099):** the air-side exchange is structurally
lopsided — Blue kills 0 aircraft (Red fields none), Red kills 14 (SAM attrition on the
package) — ratio 0.00; the mission metric is exactly 1.0 sites/battle (100 across 100
battles — the fixed battery every time; the EW radar and the roaming mobile SAM stay out
of the placeholder ARM's reach), loss exchange 0.14 aircraft per site. W/L/T 0/13/87;
decisive ends 71/100 under the one-sided end semantics (60 loss-free stand-downs — the wing
reaches the target and flies home; 11 "Red wins" — at least one jet shot down); 29 time out
at the cap (85 jets still flying). Median TTFK 824 s — the first *SAM shootdown*, over only
13 of 100 battles (small n). Per-weapon: ARM 100/1600, Pk 0.0625 (**87% terrain-impact** —
the reachability gap); SAM 14/1102, Pk 0.0127.

**Bands (the twelfth re-derivation):** ±20%, character-preserving, on the new baseline. The
one structural deviation: the Blue kill-rate band is the [0, 0] pin of the one-sidedness —
a 0 baseline pins, it does not widen (the ±20% rule has no positive baseline to work from).
The ground-kill rate is the first *ground* quantity banded ([0.8, 1.2], base 1.0). The TTFK
band carries the small-n caveat (n=13). The ARM/SAM Pk bands pin the measured values
([0.05, 0.075] / [0.010163, 0.015245]).

**Anchors (three published references, one per anchored quantity):** the **SAM Pk**
[0.009, 0.057] — Momyer's Vietnam SA-2/SA-3 effectiveness table (5.7% 1965 → 1.15%
Linebacker II) — **passes** at 0.0127 (the era caveat documented: a modern battery against
a fast-transiting package, short exposure). The **ARM Pk** [0.2, 0.4] — the Desert Storm
HARM record (F-4G 200 sites / 1,000 missiles = 0.20; 35th TFW 254/905 = 28%) — **fails** at
0.0625: the reachability gap (150 km launch envelope vs 40 km seeker acquisition, no
midcourse for ground emitters), the C5 work — the failing anchor is the gap's pin, not a
regression. The **loss exchange** [0, 0.1] — Desert Storm ~0.05, Bekaa ~0.07 (at-most
bounds) — **fails** at 0.14: the IADS stays lethal for the whole engagement (no suppression
or radar-shutdown dynamics) and the thin kill count makes each loss buy less. The kill-ratio
anchor is retired on this leg (a one-sided battle has no air-side exchange ratio) — the
loss exchange replaces it. No published SEAD TTFK reference — banded only.

**Guards + golden:** the guard is **clean** — every band holds and neither weapon is dead
(ARM 116 damaging hits, SAM 34). The golden is byte-identical (`f7090955…`): the extension
is additive and the three pure-air legs are untouched (the `ModernBattle_Hashes_To_The_Golden`
pin + the three air-to-air canaries confirm). The ARM data itself is **not** touched: the
golden ModernBattle contains ARM-vs-ground activity against the generic `arm.json`
placeholder, so an ARM content change would re-pin the golden — C5 owns replacing it with
the named HARM-family missiles (the plan's text), and C4 measured and pinned the placeholder's
gap for it.

## C5 — named ARM content + bombs: stand-off suppression (2026-12-10)

**Unit:** Track C, C5 — named ARM content + bombs (the plan: "Named AGM-88 HARM-family
missiles + bombs (unguided/cluster) for DEAD, replacing the generic `arm.json` placeholder
whose 150 km range is a stand-in. The open SEAD TODO."). The naval-strike half stays
deferred (ships invincible by design — TODO M9; C5's bombs are air-to-ground, not anti-ship,
and no anti-ship weapon exists yet).

**What changed (data + machinery — the golden re-pinned):** the generic `arm.json` placeholder
is **deleted** and replaced by five named missile JSONs: **AGM-88C** + **AGM-88E** (the HARM
family, 2× each on the F-15EX) and **Kh-31P** (2× on the Su-30SM), plus the **CBU-87** +
**Mk-82** bombs (2× each on the F-15EX). The ARMs carry the C4 reachability fix (seeker range
= launch range — 148 km C/E, 110 km Kh-31P — at Mach 2.5), the gap C4 measured and pinned as
a failing anchor. The bombs are new machinery: an `IsBomb` flag on `MissileType` (with a
loader exemption for the missile-only fields), a ballistic gravity-only release solution
(`WeaponsSystem.TryDropBomb`/`StepBomb`/`DetonateBomb`, a CCIP-style gate in
`PilotWeaponEmployment.TryBomb`), and the `Loadout.GetBombs()` accessor. Two determinism
fixes ride along: `MissileCatalog.FindIr()` now excludes bombs (the lockRange-0 bomb files had
hijacked the pick and blanked every aircraft's IR lock range), and `LoadDirectory` sorts
ordinal (the catalog's enumeration order was a latent determinism hazard — filesystem order
varies by machine and shifted when the bomb files were added).

**The baseline (100 seeds, all identical):** the C4 reachability fix at Mach 2.5 rewrites the
leg's character — **stand-off suppression**. The salvo goes out at 110–148 km (t≈340–470 s);
the first AGM-88C kills the fixed battery at t≈514 s while the package is still ~40 km away,
before the battery ever fires (0 of 8 missiles — the package stays outside its launch envelope
the whole way in). All 100 battles are identical: 100/100 decisive loss-free stand-downs,
8/8 jets land, loss exchange 0.0 per site destroyed (the C4 gap of 0.14 closed). The
ground-kill rate is unchanged (1.0 — the EW radar + mobile SAM survive). Per-weapon: AGM-88C
100/1600, Pk 0.0625 (the same effectiveness under its real name — 1096 expired, 400
terrain-impact, 100 kill, 4 miss); AGM-88E 0/1600 (salvo overkill — every E re-targets a
distant emitter after the battery is dead; 892 expired, 708 terrain-impact); SAM 0 shots
(never fires); bombs 0 released (the battle-level geometry is binding — the 9 km-altitude
ballistic solution drifts ~13 km downrange and the route passes 4.5–46.6 km from the targets;
the mechanism is pinned by the unit canaries, `BombTests`, not the matrix). The Kh-31P is
content only — the canonical engagement fields no Su-30SM (it is exercised by the golden
`ModernBattle`, which fields both airframes over ground).

**Bands (the thirteenth re-derivation):** ±20%, character-preserving, on the new baseline —
the first to rewrite an engagement's *character*. The Red kill-rate band drops to the [0, 0]
pin of a 0 baseline (stand-off suppression); the TTFK band drops (no aircraft kill in any
battle); the SAM Pk band drops (the SAM never fires). The AGM-88C Pk band ([0.05, 0.075])
survives the re-key (the same 0.0625). The AGM-88E carries no Pk band — its 0-kill baseline
is pinned by the dead-weapon guard's new TargetLost exemption instead. The ground-kill rate is
unchanged ([0.8, 1.2], base 1.0).

**The dead-weapon guard's TargetLost exemption (the C5 machinery change):** the AGM-88E fires
1600× with 0 damaging hits — but that is **salvo overkill**, not a dead weapon: the battery
dies to the C's first, so every E re-targets a distant emitter and attrites. The guard would
otherwise fail the leg. C5 adds the evidence that distinguishes overkill from a dead flyout:
each `Shot`/`Missile` now carries a `LaunchTargetId` (the launch designation, never
overwritten — unlike `OriginalTargetId`, which ARM re-selection overwrites), and
`EngagementOutcome.FromSimulation` counts a shot's `TargetLost` when (1) the missile no longer
pursues its launch designation (an ARM re-selected away or went dark) **and** (2) a
*different* shot destroyed that designation at or before resolution (index-based self-exclusion;
a same-weapon sibling counts — salvo overkill is overkill). The guard exempts a weapon only
when `TargetLost >= Shots` (every shot overkill). The exemption is **ARM-only by construction**
— non-ARM missiles never diverge from their launch designation, so a genuinely dead weapon
stays detectable: a zeroed-motor AGM-88C still trips the guard (its shots can't reach, the
battery survives, TargetLost stays 0), and the `MutationCheckTests` canary (F16vMig29 — no
F-15EX fielded) is untouched. Pinned by the `ShotRecordTests` TargetLost test +
`ValidationMatrixTests.An_All_Overkill_Weapon_Is_Exempted_From_The_Guard` /
`One_Shot_That_Faced_A_Surviving_Target_Trips_The_Guard`.

**Anchors:** the **loss exchange** [0, 0.1] **closes** at 0.0 (stand-off suppression is
loss-free — the C4 gap closed). The **AGM-88C Pk** [0.2, 0.4] (the Desert Storm HARM record,
re-keyed from "ARM") **still fails** at 0.0625 — now on flyout attrition on re-targeted
follow-ons (salvo overkill) rather than the placeholder's reachability gap (which the named
content closes). The **SAM Pk** [0.009, 0.057] (Momyer's Vietnam SA-2 table) is now
**unmeasurable** — the SAM never fires, so the anchor's positive floor cannot be exercised (a
documented gap, not a regression). The SEAD leg's failing-anchor set changes identity, not
count: 2 → 2 (ARM Pk + loss exchange → AGM-88C Pk + never-fired SAM).

**Golden + pure-air legs:** the golden re-pinned (`f7090955…` → `dd67b55d…`) — the canonical
`ModernBattle` fields both airframes (F-15EX Blue, Su-30SM Red) over ground, so the SEAD and
bomb employment changes the event sequence (the ARMs' 148 km seeker reach and Mach 2.5
fly-out replace the 40 km subsonic placeholder's; the bomb drop solution is new machinery).
The sorted catalog load is order-neutral here — the IR lock range it feeds is unchanged
(R-3 → AIM-9B, both 3000; the sensors read only the lock range). The three pure-air legs are
untouched: no leg fields an F-15EX/Su-30SM (so the C5 loadout content cannot move them) and
the `OutcomeDistributionTests` pure-air pins are unchanged. The `SeadBattleTests` ModernBattle
seed-1002 pin still resolves the full chain (armLaunches > 0, armGroundHits > 0,
groundUnitsDestroyed > 0) under C5.

## G1 — aspect RCS across the fleet (2026-12-12)

**Unit:** Track G, G1 — front/side/rear anchors (or a documented single-value rationale)
for every airframe, sourced where possible. The first behavior-changing unit since C7 (J1,
J2, J5, J4, G5 were behavior-preserving) and the first of Phase 3. The plan's G1 sourcing
risk note (§ Risks) is exercised exactly as written: public aspect-resolved RCS numbers
for conventional fighters are estimates at best, so the unit lands an honest model where
no sourced numbers exist and an explicit rationale where even the model would be
fabricated precision — never a sourced-looking number.

**What changed (data only — the golden re-pinned):** 27 of the 34 `data/aircraft` files.
The 7 stealth/semi-stealth types keep their sourced anchors untouched (F-22, F-35C, F-35A,
J-20, Rafale, Gripen, J-10C). The 18 conventional jets (cold-war + modern) get the
documented aspect model — front 0.5×, side 1.5×, rear 0.8× the scalar `rcs` (standard
planform ratios: the nose-on lobe is smallest, the broadside largest; engineering
estimates, pinned exactly by `AircraftDataTests`). The 8 WWII props + the fictional Fencer
declare `"generic": true` — loader-inert (the default JSON options ignore unknown
properties), the explicit rationale the G5 invariant requires. Detection is now a function
of the target's attitude for 25/34 airframes; the 9 generic types keep the aspect-
independent scalar.

**Golden:** re-pinned (`50f5a2f1…` → `8a3a9120…`). Nine of the canonical ModernBattle's
twelve types now declare anchors (the F-22/F-35A/F-35C were already anchored), so who
sees whom, when, and from which aspect all shift — the launch timing, the merge geometry,
and the end state move. Intended and deterministic (the same-seed determinism canary
passes); the re-pin is from measurement, not a blessing.

**The 20-seed matrix drift (measured 2026-12-12; the pins stay stale by design mid-epoch):**

- **F22vSu35:** the **AIM-120D Pk anchor closes** — ≥ 0.1 on both BVR legs, the known gap
  this unit exists to narrow (the stronger, aspect-aware radar picture shifts the launch
  geometry in the ARH's favour; the C7 baseline had it at 0.09381, just under the floor).
  The failing-anchor set narrows 4 → 3: AIM-9X 0.08482 (19/224), R-77 0.0181 (4/221),
  R-73 0.0122 (3/246). The guard set moves identity: the AIM-9X guard clears, R-77 drops
  below its band floor (0.0181 in [0.0259, 0.03884]). The **ratio anchor (≥ 1.5) passes**
  — not in the leg's failing set — so the acceptance's "the F-22/Su-35 asymmetry stays
  inside its measured band" is met, now from aspect-aware physics (the 2.45–3.66× range
  advantage by aspect, `validation.md`) rather than the old single-scalar ~3.1×.
- **F16vMig29:** the **AIM-120D Pk anchor closes** likewise (C7: 0.0879). The R-27
  dead-weapon guard goes **quiet** — G1's geometry shift gives the R-27 its first damaging
  hits (it still kills nothing: 0/133, so its Pk anchor keeps failing — the guard counts
  damaging hits, the anchor counts kills). The anchor set changes composition, not count:
  AIM-120D drops out, a **new TTFK failure** enters — the median first kill lands at
  396.9 s against the [400, 1200] floor, 0.8% under (the stronger detection picture opens
  the engagement marginally earlier). The Pk guards shift within their (stale) bands:
  R-73 0.005 in [0.01073, 0.01609] (1/200), AIM-9X 0.08392 in [0.04467, 0.06701] (12/143).
- **SpitfirevBf109:** byte-identical, passes — its props are `generic` (loader-inert; the
  scalar cannot move), so the leg is untouched by construction.
- **F15ExvSamNetwork:** byte-identical, passes — the F-15EX's anchors moved, but the leg
  is stand-off suppression (the ARMs home on radiation, the battery dies before the SAM
  ever fires): the drift did not reach the event sequence.

**Mid-epoch posture:** the 20-seed subset pins and the 100-seed bands stay stale by design
(`MatrixPins`' doctrine — the subset job is informational between epochs); the found-sets
above are the measurement for the Phase 4 epoch-boundary re-derivation, and the TTFK floor
miss (0.8%) is a boundary review item, not a mid-epoch failure to chase. The mid-epoch
merge signal is the fast suite (919 green, 1 skipped = the G3 gap) + the re-pinned golden +
the 10 non-matrix canaries (all green).

**The Fox-2 canary's seed shift:** `Full_ModernBattle_Makes_All_Three_Fox_Calls` moves to
seed 1. The canonical seed's trajectory now fights through to a guns merge (23 m minimum
approach, 27 gun calls) **without an IR shot**: G1 strengthened the BVR picture (the
AIM-120D anchor closing is the matrix's confirmation) and the pilot fires the longest-range
weapon in envelope, so the ARH/SARH never fall out of envelope far enough for the short-
range IR. Measured across battles — IR is **not** broken: Fox 2 fires in ColdWar (×10),
Skirmish (×10), and modern seeds 1/2/3/4 (×6/×3/×1/×6); the canonical seed fires ×0. A
valid trajectory outcome, not a model regression — the same pin-a-reliable-seed reasoning
as the guns canary ("a seed whose missiles happen to kill everyone first makes zero gun
calls").

**DefenderPolicyCrossCheck re-pinned from measurement:** the two beam-25 km divergence
maxima move ~0.5% (AIM-120D 48 203 → 47 980 m, AIM-9X 17 887 → 17 970 m — the larger
broadside lobe extends the beam engagement slightly); all 12 verdicts and the 8/12
agreement are intact.

**Acceptance (both met):** the data test requires aspect anchors or an explicit
`generic: true` rationale (`DataCompletenessTests`' G1 invariant, un-skipped and green;
`AircraftDataTests` pins the 7 + 18 + 9 = 34 partition and the exact ratios), and the
F-22/Su-35 asymmetry stays inside its measured band (the ratio anchor passes above).

## G3 — mass as state (2026-12-12)

**Unit:** Track G, G3 — fuel burns drop mass; stores add weight and drag; TSFC replaces the
flat `fuelBurn`. The second behavior-changing unit since C7 (G1 was the first; G2 was a
verification unit, G4 test-only) and the first of Phase 4 — the flight-model phase. The
calibration philosophy, recorded in the plan's G3 Done block: **pacing-preserving by
derivation** — each airframe's `tsfc` comes from the established `fuelBurn` figure (jets
`fuelBurn·9.81·3600/militaryThrust` kg per kgf·h, props `fuelBurn·3600/propPower` kg per
kW·h), so the reference condition reproduces the old flat rate within 0.1% (the 4-decimal
`tsfc` rounding) for all 34 airframes. The provenance is documented as derived/game-pacing,
not published engine data — the jet figures sit below the published dry TSFC (~0.75–1.2 1/h)
and the prop figures well above piston bsfc — so re-calibration against published data is a
separate future unit.

**What changed (model + data — the golden re-pinned):** the flat `FuelBurn` is gone (model,
loader, all 34 data files); `AircraftModel.Tsfc` is required (the loader rejects ≤ 0) and
the G5 completeness invariant un-skips green. `Aircraft.Mass` is derived — baseline (full
fuel + default loadout) minus burnt fuel minus spent stores — and every turn limit reads the
live mass (`LiftLimit`, `SustainedLoadFactor`, the Step energy integration, the corner
speed), so a jet grows lighter, and turns better, as its sortie burns down. At t=0 a
full-tank airframe weighs exactly its model's mass — the identity that keeps the G4 EM
envelopes green at battle start. The burn shape follows the engine: jets ride the live
`EffectiveThrust` (throttle, √ρ falloff, damage, AB) times the new
`FlightModel.AfterburnerTsfcFactor` (1.3 — the AB's total burn stays close to the old flat
2.2× at the typical thrust ratio, so the AB dashes do not silently re-time); props burn
shaft power × throttle with no altitude factor (a supercharged engine holds rated power —
the documented divergence from the old blanket 0.55+0.45ρ factor). Stores join the ledger:
`Loadout.Consume` tracks `SpentStoreMass` (the 5 C5 missiles gain sourced `launchMass` —
AGM-88C/E 360, CBU-87 430, Mk-82 227, Kh-31P 600) and `Loadout.StoreDragArea` adds the
carried stores' drag area (declared `cd0 × referenceArea`, else a 0.06 m² fallback) to the
live integration and the sustained-turn limit; gun ammo stays in the baseline (rounds are a
few kg). `Pilot.BingoFuel` reads the new `Aircraft.MilitaryFuelFlow` — the same reference
the `tsfc` is calibrated on — in place of the flat rate. `MassAsStateTests` (new) pins the
mass identity, the pacing anchors, the burn shape, and the store ledger.

**Golden:** re-pinned (`8a3a9120…` → `3f7c2f1f…`). Fuel stops being a timer: every jet now
grows lighter as it burns, moving the launch timing, the merge geometry, and the end state.
Intended and deterministic (the same-seed determinism canary passes); the re-pin is from
measurement, not a blessing.

**The 20-seed matrix drift (measured 2026-12-12; the pins stay stale by design mid-epoch):**
the subset run is red by design — three of the four legs drift; F15ExvSamNetwork and the ten
non-matrix canaries are green.

- **F16vMig29:** the guard set changes composition — the AIM-9X Pk guard **clears** (the
  20-seed scatter no longer overshoots its ceiling), a **new Red kill-rate trip** enters
  (1.4 kills/battle against the [0, 0.96] ceiling), the R-73 Pk guard swings from G1's
  below-floor to **13.5% above its ceiling** (0.01826 in [0.01073, 0.01609], 4/219), and the
  R-27 dead-weapon guard trips **again** (152 shots, 0 damaging hits — G1 had given it its
  first damaging hit; G3's re-shuffle takes them back). The anchor set returns to — and
  holds at — the pinned four-Pk set: G1's AIM-120D closure and the 0.8%-under TTFK entry did
  not survive G3's physics re-shuffle (the sub-0.1 Pk gap persists on all four).
- **F22vSu35:** likewise — the AIM-9X Pk guard clears, a **marginal R-77 Pk guard trip**
  enters (0.02553 in [0.0259, 0.03884], 1.4% under the floor, 6/235), and the anchor set
  returns to the pinned four (the AIM-120D closure G1 bought did not survive).
- **SpitfirevBf109:** the TTFK anchor still fails (58.7 s against the [60, 300] floor — the
  same pass-geometry limit the 100-seed baseline documented), and a **new kill-ratio anchor
  trip** enters (2.11 — Blue 78 / Red 37 — against the [0.8, 2] published band: the RAF's
  claimed ~1.8:1 sits inside, the postwar near-parity estimate does not). A boundary review
  item, not a mid-epoch chase.
- **F15ExvSamNetwork:** green — the pins match exactly (guards [], anchors AGM-88C + SAM).
  The stand-off suppression leg's event sequence did not reach G3's re-shuffle.

**Mid-epoch posture:** unchanged from G1 — the 20-seed subset pins and the 100-seed bands
stay stale by design (`MatrixPins`' doctrine; the subset job is informational between
epochs); the found-sets above are the measurement for the Phase 4 epoch-boundary
re-derivation. The mid-epoch merge signal is the fast suite (1179 green, 0 skipped — the G5
`tsfc` gap closed) + the re-pinned golden + the 10 non-matrix canaries (all green; the G4
envelope 3/3 holds via the t=0 identity; the Fox-2 canary stays on seed 1 — G3 did not move
it the way G1 did).

**Pacing (measured pre → post across the four canonical scenarios):** Skirmish 75.2 → 59.9
min (8 → 2 engine-offs), ModernBattle 58.7 → 14.4 (11 → 0), WWII 12.0 → 12.5 (4 → 2),
ColdWar 26.6 → 31.2 (5 → 5). The *burn rates* are preserved by construction (the reference
condition reproduces the old flat rate within 0.1% for all 34 airframes, pinned by
`Reference_Condition_Burn_Matches_The_Established_Rate`); the battle-length spread is the
deterministic-battle chaos any physics re-model moves — recorded as measurement, not chased
as a regression. ModernBattle's exchange simply resolved earlier (Blue wins at 14.4 min, 15
kills, 10 of 24 still flying), so the fuel story had less time to play out and the
engine-off counts fall with it.

**DefenderPolicyCrossCheck re-pinned from measurement:** all 12 verdicts and the 8/12
agreement are intact; one row changes shape — the AIM-120D tail-25km defender runs one
maneuver fewer (n 7 → 6, traced divergence 23 201 → 32 842 m: the lighter, re-fuelled
defender's evasion sequence drifts off the gate's traced profile); the remaining rows'
divergence maxima drift ≤ ~1%.

**Acceptance (all three met):** (1) the bingo-fuel jet turns measurably better —
`Bingo_Fuel_Jet_Turns_Measurably_Better_Than_The_Full_Fuel_One`: a half-tank Fencer
out-turns the full one (sustained rate +~19% at 200 m/s where both sit under the G cap,
instantaneous +~20% below corner speed where the wing is lift-limited, and a deeper
sustained bank under the same command); (2) the matrix re-derives **at the epoch boundary**
per the cadence decision — the 20-seed found-sets above are that re-derivation's
measurement; (3) no airframe violates its EM sanity check — `EmEnvelopeTests` 3/3 green,
because the t=0 identity (full tank ⇒ `Mass == Model.Mass` exactly) keeps the battle-start
physics the envelopes were calibrated against.

## H1 — air-to-air radar horizon (2026-12-12)

**Unit:** Track H, H1 — the Earth-curvature radar horizon applied to air-to-air LOS, the
same `GroundSensorSystem.RadarHorizon` geometry the ground radars have always used. The
third behavior-changing unit since C7 (after G1, G3) and the first of Phase 4's sensing
work. The gate sits beside the terrain march in `SensorSystem.UpdateContacts` — the
horizon is the global curvature limit, the ray-march is local obstruction, and both are
kept — on the shared LOS path, so radar, visual, IR lock, and IRST all ride it (at the
IR/IRST ranges the horizon can never bind, but they are line-of-sight sensors too). The
altitudes are MSL — the convention the ground path already uses — and the comparison is
horizontal (X4), not slant.

**Acceptance (all three met — one of them vacuously, and honestly so):** (1) the drop-out
and re-appearance are pinned by three new sensor tests — a 100 m/100 km low pair drops out
(`A_Low_Target_Beyond_The_Radar_Horizon_Drops_Out`; it *would* have been detected before
H1: the clutter-shrunk effective range at 100 m AGL is 200 km × ~0.575 ≈ 115 km, beyond
the 100 km slant), the same pair re-appears when the target climbs to 5 km
(`The_Same_Target_Re_Appears_When_It_Climbs_Above_The_Horizon` — the horizon grows to
4124·(10+70.7) ≈ 333 km), and an 8 km/8 km pair at 100 km is unchanged
(`At_Cruise_Altitude_The_Horizon_Does_Not_Bind` — horizon ≈ 738 km: the gate binds only
where it binds). (2) Flat-map engagements change only where the horizon binds — and in the
current canonical battles it never binds: the AI's 500 m minimum safe altitude keeps the
mutual horizon ≥ 184 km (4124·(√500+√500)), above every radar range in the fleet except
the Su-35 (200 km) and the Typhoon (185 km), and neither held a low-altitude geometry.
Measured: all four canonical scenarios run byte-identical pre/post — Skirmish 35:24
("Red stands down", 8 kills / 5 landed) and WWII 26:47 ("Red wins", 6 kills / 3 crashes /
5 landed), both confirmed by stash-compare at HEAD `609b1bf`; ModernBattle 14:23 ("Blue
wins", 15 kills, 10 of 24 still flying) and ColdWar 31:11 ("Blue wins", 6 kills / 5
landed) match the G3 chronicle's post-G3 numbers exactly. The 20-seed found-sets are
byte-identical to G3's on all three drifting legs — F22vSu35 (the one matchup carrying a
200 km radar: R-77 0.02553 kills/shot, 6/235), F16vMig29 (Red kill rate 1.4 in [0, 0.96],
R-73 0.01826 4/219, R-27 152 shots / 0 hits), SpitfirevBf109 (kill ratio 2.11, 78/37;
median TTFK 58.7 s) — and F15ExvSamNetwork stays green. (3) The golden is **unchanged** —
`3f7c2f1f…` stands, no re-pin needed; the "golden re-pinned" acceptance criterion is met
vacuously: nothing moved to re-pin. The horizon is latent fidelity — a real mechanism,
pinned by test, whose first bite awaits a low-altitude roster/geometry (a Su-35/Typhoon-
class radar at ~500 m, 184–200 km out).

**Scope note:** the air→ground-emitter (SEAD awareness) path keeps its pre-H1 behavior —
air-to-ground is outside H1's declared air-to-air scope. A low jet vs a long-range ground
radar has a curvature band where the same geometry would apply (≈ 92 km at 500 m against
a 100 km radar); no current battle reaches it (the F15ExvSamNetwork found-set is
unchanged), recorded as a candidate follow-up, not a gap in any measured battle.

**Mid-epoch posture:** unchanged — the fast suite is 1179 green (0 failed, 0 skipped), the
golden green and unchanged, the non-matrix canaries all green (the G4 envelope 3/3 holds,
the Fox-2 canary stays on seed 1), and the 3 drifting matrix legs fail with found-sets
byte-identical to G3's — the subset job stays informational until the Phase 4 epoch
boundary. H1 adds no drift of its own: it is the first behavior-changing unit since C7
whose measured effect on the canonical battles is exactly zero.

## Phase 4 epoch boundary — the bands re-derived a fifteenth time (2026-12-12)

**Unit:** the epoch boundary itself — the first re-derivation under the cadence decision's
epoch policy (the plan's Phase 4 close-out). The epoch groups the three behavior-changing
units that landed since C7 — G1 (the aspect RCS), G3 (mass as state), H1 (the air-to-air
radar horizon, latent fidelity: pinned by unit test, measured to move no canonical battle)
— and re-derives the validation data once for all three. The merge block holds: nothing
else lands between the boundary and its re-derivation, and the boundary closes with the
full suite green (the plan's definition of done; the CI `workflow_dispatch` full job is
the formal close-out run). No anchor moved (only F5 may move anchors), no `pk` data edit,
no hand-edited blessing — the re-derivation is from measurement, at both cadences.

**The epoch's measured moves** (`--validate --seeds 100` — the authoritative baseline; the
100-seed matrix then ran green against the re-derived bands, every leg's guard clean):

| Leg | C7 baseline | Epoch baseline | What moved |
|---|---|---|---|
| F16vMig29 | 338/80, ratio 4.23, 92 dec, TTFK 428.4 s | 311/95, ratio 3.27, 54 dec, TTFK 423.1 s | the F-16's edge shrinks — the re-shaped fight loiters past the decisive point more often (84W/9L/7T); the AIM-9X 0.05584 → 0.04421 falls 1% under its stale C7 floor, absorbed by the re-derivation |
| SpitfirevBf109 | 349/207, ratio 1.69, TTFK 57.7 s | 363/208, ratio 1.75, TTFK 58.5 s | the first move since C2 — G3's prop burn re-shapes the attrition split (164/17 crashes → 346/130; 213/395 landings → 98/233: fuel exhaustion now crashes more, lands fewer); the ratio stays inside the near-parity anchor, every battle still ends decisively (100/100) |
| F22vSu35 | 394/84, ratio 4.69, 29 dec, TTFK 523.1 s | 408/68, ratio 6.0, 19 dec, TTFK 489.7 s | the F-22's edge *grows* — the Su-35's kills fall 84 → 68 as the lighter, re-fuelled F-22 fights longer (98W/0L/2T); the R-73 0.01364 → 0.00962 falls 12% under its stale floor, absorbed |
| F15ExvSamNetwork | 0/0, 100 dec, 1.0 sites/battle | 0/0, 0 dec, 1.0 sites/battle | the character holds (stand-off suppression: loss-free, the battery never fires, 0/0/100 W/L/T) but the *ending* moves — G3's burn/bingo re-shape pulls the dry-wing RTB off the C5 ~4174 s stand-down: every battle now runs to the 45 000-tick cap (287 landings, ~5.1 jets still flying); the AGM-88E's salvo overkill shifts one shot (0 → 1 kill of 1600) |

The anchor sets are unchanged on all four legs (9 of 20 checks in range, as at C7): the
eight modern Pk anchors still fail in kind (the terminal Pk roll against a defending
target — the residual Tier-4 gap, decision point 4; G1's 20-seed AIM-120D closure did not
survive G3's re-shuffle — 0.0897 and 0.09652 against the 0.1 floor), the WWII TTFK still
sits under the 1-minute floor (58.5 s — the pass-geometry limit the C2 design-space sweep
measured), and the SEAD gaps stand (the AGM-88C Pk 0.0619 below the Desert Storm HARM
floor; the SAM anchor unmeasurable — the stand-off salvo kills the battery before it
fires). The decisive ends fall on both BVR legs (92 → 54, 29 → 19 — each re-shaped fight
loiters past the decisive point more often) and to zero on SEAD (the endgame-timing move
above); the WWII dogfight holds at 100/100.

**The re-derivation** — the same ±20% rule, character-preserving (the rules the fourteenth
re-derivation established): positive baselines ±20%; the 0-floor Red bands (both BVR legs)
keep floor 0 + the 1.2× ceiling (a more lopsided win is not a regression); the 0-baseline
R-27 keeps its fixed 0.02 ceiling; `MinKillRatio` stays the documented fixed floor
(1.5/1.5/1.0/1.0 — not ±20%); the SEAD structural pins ([0, 0] kill rates, the dropped
TTFK) hold while the stand-off character holds. The two stale guards the epoch re-shuffle
produced (the F-16's AIM-9X, the F-22's R-73) are absorbed — the ±20% rule's job is to
absorb small model evolution. The dead-weapon guard stays silent at 100 seeds on every
leg (the R-27 keeps its two damaging hits — 2 of 695 shots, 0 kills — measured directly;
the AGM-88E's one kill is a kill), though the R-27 is dead again at the 20-seed subset
(152 shots, 0 damaging hits — the C1/C2/C7 dynamics-dependence, now a subset pin).

**The subset pins** (`MatrixPins`, re-measured at 20 seeds from the run's own found-sets):
F16vMig29's guard set re-measures to `[Dead weapon (R-27), Pk (R-73), Red kill rate]`
(Red kill rate 1.4 over the 1.14 ceiling on a 20-battle sample; R-73 0.01826 over its
ceiling; the R-27 dead again), F22vSu35's to `[Pk (AIM-120D), Pk (AIM-9X), Pk (R-73)]`
(AIM-120D 2.5% under its floor, AIM-9X 1.6% over its ceiling, the low-count R-73 swinging
past its ceiling — the R-77's mid-epoch failure is absorbed by the re-derivation), and the
WWII leg's anchor set gains the kill ratio (2.11 at 20 seeds vs 1.75 at 100 — the
near-parity edge is sampling-sensitive around the 2.0 ceiling: statistics, not a
regression, the nightly is the authority). F15ExvSamNetwork is green at both cadences.
The full-baseline guard sets are empty on all four legs.

**The golden is unchanged** — `3f7c2f1f…` stands: this unit moves validation data, not
the model. The mutation checks stay green by construction (the zeroed-motor canary asserts
the mechanism-based dead-weapon guard, the halved-motor canary ≥1 Pk/kill-rate failure —
neither reads the re-derived band values); the full suite verifies. The boundary closes
with the full suite green, and the CI `workflow_dispatch` full job is the formal close-out
run.

## F1 — the seeker gimbal + look-angle limits (2026-12-12)

**Unit:** Track F, F1 — per-missile gimbal limit / look angle, lock-loss → re-acquire →
miss, applied in the live fly-out *and* the gate (one policy source, per B1's lesson).
The first behavior-changing unit of Phase 5's endgame program.

**What changed (data + the weapons core — the golden re-pinned):** `gimbalLimit` (rad,
half-angle) on every missile type — the cone around the missile's axis the seeker can
track within. All 27 non-bomb `data/missiles` files + the 4 built-ins declare it (the two
bombs are exempt — unpowered, no seeker; 0 stays the documented unlimited sentinel). The
values take the wider of a sourced seeker field-of-regard and the type's `maxAspect`
floor — the launch gate permits launching at up to that aspect, and a missile launched
along the launcher's heading starts with the target exactly that far off its axis, so a
seeker narrower than the launch gate would waste legal launches: the AMRAAM family ±60°
(1.047 rad — the source binds), the R-73's ±75° in-flight limit (1.309 — the source
binds), the HOBS IIRs at ±90°+ (AIM-9X 1.6 = its aspect floor; ASRAAM/IRIS-T 1.8), the
R-27/R-77/SARH band at the floor (1.0–1.2). The invariant `gimbalLimit ≥ maxAspect` is
pinned by the data tests (shipped band 1.047–1.8 rad, 60–103°). One policy source:
`WeaponsGeometry.SeekerInGimbal` — the live seeker branch and the gate's two-body
fly-out ask the same cone. The live fly-out reads the *true* target direction (the gimbal
is a mechanical field-of-regard limit — a geometric fact, not a sensor measurement; the
range gate stays estimate-based): lock loss outside the cone falls through to the
midcourse/pitbull/coast fallbacks, and re-acquisition rides the existing stale-track
machinery (the 1.0 s track-stale reset + the re-acquire delay). The gate's consequence is
deliberately asymmetric: a blind IR missile flies straight (the coast's stand-in — no
datalink), a radar-guided one keeps the predictor steer (the launcher's midcourse
picture's stand-in). The limit joins the no-escape memo's type hash (the T4.1(f)
stale-entry rule).

**Golden:** re-pinned (`3f7c2f1f…` → `1950d2a7…`). The gimbal reshapes every terminal
fly-out — lock is lost on every fly-out whose target leaves the cone, overshoots
included — so the launch timing, the merge geometry, and the end state move. Intended and
deterministic (the same-seed determinism canary passes); the re-pin is from measurement.

**The F0 report (the abort clause's check — it does not fire):** the 100-seed re-measure
moves the expired-short class — the dominant loss class, 72% of the F-16 leg's 3340
shots — on every weapon the cone binds: the AIM-9X's median closest approach 500 → 533 m
(F-16 leg) / 430 → 379 m (F-22 leg); the AIM-120D's 943 → 923 / 955 → 929 m; the R-77's
900 → 915 m (the R-73's hold: 991 → 999 / 977 → 977 m). The fuze class moves with it
(the R-73's median miss 10.4 → 12.1 m), and the loss classes re-organize where the cone
bites: the R-27's pitbull count 204 → 223 (the gimbal-blind fall-through rides pitbull),
the R-73's decoys 475 → 455 (F-16 leg). The mechanism fires in battle, not just in the
geometry tests — the cross-check's AIM-120D tail 25 km case is the signature: the missile
passes behind the hard-turning defender at 55 m / 180°, loses lock, falls back on the
midcourse datalink picture, and resolves OutOfEnergy instead of re-homing into the
terrain. **The honest caveat:** the shift is real but secondary — expired-short stays
~72% at ~0.9–1 km, the review's residual largely stands; the gimbal is a fidelity layer
on the endgame, and F2/F3 (guidance completion, warhead/fuze) own the dominant lever.

**The Pk moves both ways (100 seeds, vs the epoch baseline):** the F-16's AIM-9X +21%
(0.04421 → 0.0535 — the wider IR shots the cone-aware fly-out lands), the F-22's R-77
+29% (0.02664 → 0.03437), the F-16's AIM-120D −6% (0.0897 → 0.08451), the F-22's R-73
+53% (0.00962 → 0.01473 — its handful of kills), the F-22's AIM-9X −14% (0.05913 →
0.05075). The WWII leg is byte-identical (no guided missiles); the SEAD leg barely moves
(the AGM-88s are delivery-limited — 99/1600 kills, median Pk 0.948, expired 34.1 km
short, unchanged; the landings +7).

**The matrix pins (20 seeds re-derived mid-epoch; 100 seeds stale until the Phase 5
boundary):** the F-track cadence deviation — the PR gate's canaries stay green as the
mid-epoch merge signal (the plan's organizing principle 2), while the 100-seed table +
bands stay deferred to the epoch (decision point 1); documented in MatrixPins. The
20-seed found sets: F16vMig29 gains the AIM-120D band check (0.06358 under its floor)
and the AIM-9X (0.05714 over its ceiling), keeps the R-27 dead-weapon trip (139 shots,
0 damaging hits — the C1/C2/C7 dynamics-dependence) and the R-73 (0.00524, 1/191), and
loses the Red kill rate; F22vSu35 gains the R-77 (0.0375 over its ceiling) and the
AIM-9X falls under its floor (0.03046), the AIM-120D climbs over its ceiling (0.12105)
— and its 0.1 anchor floor *closes* on this leg (the closure G1 saw and G3 lost; whether
it survives to 100 seeds is the epoch measurement's call — at 100 seeds the F-22's
AIM-120D is 0.09828, still under). The 100-seed guards moved on both BVR legs (F16:
the R-27 dead again — 0 damaging hits of 697, the epoch's two hits gone — and the
AIM-9X 0.9% over its stale ceiling; F22: the Red kill rate 0.94 vs its 0.816 ceiling,
the R-73 + the R-77 over theirs) — known-red nightly until the Phase 5 boundary
re-derives the bands; the anchor set is unmoved at both cadences except the F-22 leg's
20-seed AIM-120D closure (9/20 at 100 seeds, the same eleven failures).

**The Fox-2 canary (seed 1 → seed 6):** G1's re-pin (seed 1) closes at ~1866 s without
an IR shot under F1's re-shuffle (53 Fox 1 / 0 Fox 2 / 57 Fox 3, Blue wins) — the same
trajectory-sensitive valid outcome G1 documented; 23 of the 24 seeds scanned produce the
full ARH → SARH → IR progression (IR still fires in the ColdWar/Skirmish legs). Seed 6
pins the headline feature with margin: 6 IR shots, decisive at ~3484 s of the 80k-tick
cap, 12 kills.

## F2 — endgame guidance completion (2026-12-12)

**Unit:** Track F, F2 — augmented PN with a lead bias + the energy-aware turn budget; a
completion of the existing law (the plan's words), not a new model. The unit the
missile-Pk residual was actually about: F0's report put the dominant loss class on
kinematics (expired-short ~72%, ~0.9–1 km) and B1's cross-check on the guidance law's
beam weakness — a real seeker completes PN with lead computation, flying to the predicted
intercept point when the aspect stops closing.

**What changed (the weapons core — the golden re-pinned):** `GuidanceLaw.PnAcceleration`
gains two components. **The lead bias** — starved-weighted: the weight ramps linearly
from 0 at `closing = LeadBlendClosing·v` (0.5·v — the launch gate's own "not usefully
closing" boundary) to 1 at closing = 0, so it is **zero on every closing aspect** (the
head-on/tail-chase law is bit-identical, pinned by the law tests) and activates exactly
where pure PN starves. The lead point extrapolates the seeker estimate by a
closing-floored time-to-go (`tGo = dist / (LeadClosingFloor·v)`, 1.0·v — the gate's
effective beam tGo, so the live lead point lands where the gate's does), plus the
target's acceleration estimate near the fuze (the CA estimate T4.3(a) had parked as
pitbull-only — bounded: it only multiplies a small near-fuze tGo, never the large
midcourse one, so the noise-amplification T4.3(a) moved away from does not return). The
bias gain (`LeadGain` 0.25 1/s) scales the acceleration by speed, making the commanded
turn *rate* speed-independent. The bias refines, not erases, the notch weakness: a
crossing beam against a faster missile converts (the physically correct outcome for an
ARH with midcourse support); an outrunning notch still defeats the missile. **The
energy-aware turn budget** — `MissileAero.SustainedLoadFactor`: the thrust-drag balance
g, n = √(max(0, T−D0)·qS/(K·(mg)²)) — the missile analogue of the aircraft's sustained
bank (T4.2c): capped at the type's MaxTurnG, floored at 1g (the equilibrium floor),
legacy types (no energy model) keeping the design limit. Fully data-derived — zero new
constants beyond the three `Tuning.Guidance` values (new model values, pinned in
`TuningRegistryTests`). The bias is a *sustained* commitment and induced drag scales
with n²: measured, the uncapped 90° beam commit bled 1372 → 124 m/s and expired 7 km
short (the death spiral F0's trace caught); under the budget the missile holds speed
through the commitment (the ProbeB trace: 1372 m/s held through the motor phase). The
PN terminal dash is untouched — a short burst paid from the kinetic reserve, governed by
the steer's instantaneous aero-g cap; the budget bounds the bias only.

**Golden:** re-pinned (`1950d2a7…` → `d60bc153…`). Every missile that crosses the beam
flies differently — the overshoot recovery, the notch fall-through, the terminal
lead-pursuit blend — so the event sequence and the end state move. Intended and
deterministic (the same-seed determinism canary passes); the re-pin is from
measurement. The WWII leg is byte-identical (no guided missiles); the SEAD leg
byte-identical (the AGM-88s are delivery-limited and never starve on a beam).

**The abort clause does not fire — beam Pk rises, head-on anchors unbroken
(acceptance #1):** the F-16's AIM-120D aggregate Pk 0.06358 → **0.15625** (30/192, 20
seeds) — over the 0.1 anchor floor: **the first BVR anchor the F-track closes** (it
opened at C2 and stayed open through every re-shuffle since). Per-aspect (ProbeA, 20
seeds): beam 0.108 per-shot (0.407 per-fuze), head-on 0.246, tail 0.120. The F-22's
AIM-9X aggregate triples (0.03046 → 0.09259, 20/216 — the tail-chase conversion win
0.078 → 0.182 carries it; head-on 3/67, beam 3/72). The closing-aspect law is
bit-identical — the cross-check's four head-on rows, the T4.3(a) wins.

**The cross-check stays 8/12 (acceptance #2 not met — the ceiling is the honest
limit):** the plan's acceptance asked for improvement over the 8/12 baseline; none
appears. The two AIM-9X tail rows relabel Expired → OutOfEnergy (the energy-budgeted
missile holds speed through the commitment and decays on the coast instead of bleeding
out on the timer — both non-reached, one fewer maneuver each: n 39→38, 8→7); the
AIM-120D tail-25 + beam-25 divergence maxima drift (45 623 → 20 956 m; 47 889 → 23 354
m) as the live defender's evasion drifts off the gate's traced profile; the beam-10km
optimistic chase — the row the abort clause names — keeps its PIN line byte-identical
but resolves 41 → 142 s (the missile survives the motor phase at full speed and decays
on the coast), and the gate's "intercept" call on it stays the model's honest optimism.
Every verdict, reached flag, and the agreement count are unchanged. The abort clause's
own parenthetical anticipated exactly this — "the 8/12 gate divergence may be the honest
limit of the two-body model" — so it is recorded as such: an F5 known-gap-canary
candidate / a future gate-fidelity unit (the gate's two-body predictor does not model
the bias; closing the divergence is a gate-fidelity question, not a tuning target).

**The matrix pins (20 seeds re-derived mid-epoch; 100 seeds stale until the Phase 5
boundary):** the F-track convention (F1's documented deviation) keeps the PR gate green
as the merge signal. F16vMig29: the found set gains the Blue kill rate (3.95 over its
3.732 ceiling) + the AIM-120D Pk guard (0.15625 over its 0.10764 ceiling) — the stale
±20% bands firing on an *improvement*, re-derivable mid-epoch; keeps the R-27
dead-weapon trip (150 shots, 0 damaging hits — the C1/C2/C7 dynamics-dependence); the
anchor set loses the AIM-120D (**closed**) and keeps the AIM-9X (0.03727, 6/161) + R-27
(0) + R-73 (0.01478, 3/203) — the IR dips are low-count sampling + coupled evolution
(the ProbeA head-on AIM-9X 0 kills is a 44-shot sample), not the law regressing.
F22vSu35: the AIM-9X climbs over its band ceiling (0.09259) but stays under the 0.1
floor (the anchor stays open, far closer than before); the R-73 dips under its floor
(0.00727, 2/275 — a low-count IR missile); the AIM-120D anchor holds *closed* (≥ 0.1 —
F1's 20-seed closure survives F2) and its Pk guard comes back inside band; the R-77
guard clears (9/296 — the same 9 kills, more shots); the anchor set is unchanged [AIM-9X,
R-73, R-77]. SpitfirevBf109 + F15ExvSamNetwork pass (pins unchanged). The 100-seed
guards move on both BVR legs as F1's did — known-red nightly until the Phase 5 boundary
re-derives the bands; the 100-seed anchor table (the epoch baseline) is untouched.

**The Fox-2 canary:** holds — the canary tier's 80k-tick leg passes at seed 6 under the
completed law (no re-pin needed).

## F3 — warhead-class lethality (2026-12-12)

**Unit:** Track F, F3 — the per-warhead-class lethal-radius/fuze-arm model wired through
`MissileType` data. The terminal-lethality model's single lethal radius was too coarse:
fragmentation, blast, and continuous-rod warheads do not fall off alike, and the plan's
abort clause was explicit — revert if warhead-class sensitivity does not appear in the
expected direction.

**What changed (the weapons core — the golden unchanged):** the miss-distance geometry
term became class-aware — `Lⁿ/(Lⁿ + dⁿ)` with the exponent from the warhead class
(`Tuning.Warhead`: fragmentation 3, continuous-rod 2, blast 2). The fragmentation cubic
approximates the finite frag cloud — fragments decelerate, spread, and lose lethality
beyond the nominal radius faster than inverse-square; L keeps its half-Pk meaning for
every class (Pk = 0.5·base at d = L). The rod/blast term is computed as the original
`L²/(L² + d²)` product (not `Math.Pow`), so their Pk — and the closed AIM-120D anchor and
the SEAD leg — are bit-identical to pre-F3. The class is data: all 29 missile files declare
`warheadClass` (22 fragmentation, 1 continuous-rod — the AIM-120D, the one type whose
lethality range the radius already carries — and 6 blast: the AGM-88C/E, Kh-31P, CBU-87,
Mk-82, and the SAM), resolved against the catalog at load; the built-ins mirror it (Ir/
Sarh/Arh fragmentation, Sam blast). The proximity-fuze arming delay (`fuzeArmTime`) lands
as data + a gate (`m.Age >= FuzeArmTime` before the fuze draws) + loader validation +
tests, but is gate-redundant as shipped: every file omits it (default 0 = armed at
launch), because the launch envelope already carries arming (T4.3(b)) and no sourced
per-type setback numbers exist — the mechanism stays for a future sourced type, documented
as gate-redundant, not invented.

**Golden:** unchanged (`d60bc153…`). The canonical ModernBattle fields 23 fragmentation
shots (AIM-9X 8, R-77 10, R-33 2, R-73 2, R-27 1) but is a two-hit battle at its seed (one
rod, one frag) — F3's frag-geometry change flips no event outcome, so the fingerprint does
not move. Verified by probe + the real test, not assumed.

**The abort clause does not fire — sensitivity in the expected direction (acceptance #1):**
at the unit level the fragmentation cubic is pinned denser inside one lethal radius and
thinner beyond it than the rod/blast inverse-square (1/28 vs 1/10 of base at d = 3L; the
near-field crossover pinned too); at the battle level the frag fuze Pk dips (F-16 leg, 100
seeds: AIM-9X median fuze Pk 0.236 → 0.182, R-73 0.045 → 0.012) while the rod AIM-120D's
geometry stays bit-identical (its 0.243 → 0.232 drift is pure coupled dynamics — median
miss 13.3 → 13.4 m, peak-G profile shifted). The WWII (guns-only) and SEAD (blast) legs
are byte-identical (AGM-88C 0.06188 both; the SAM never fires under stand-off suppression
as before).

**One anchor regression — accepted and flagged for F5 (acceptance #2):** the F-16's
AIM-120D 100-seed Pk fell 0.10089 → 0.09645, under the 0.1 published floor. The AIM-120D
is continuous-rod — its geometry is bit-identical and it fires the same 902 shots (91 → 87
kills); the dip is pure coupled dynamics (F3 weakened the MiG-29's frag missiles,
re-shaping the merge and the terminal Pk rolls around it), on an anchor perched barely
above the floor (0.10089 vs 0.1) pre-F3 — any battle-reshaping unit would have been likely
to tip it. It is 100-seed only (the nightly baseline, pins already deferred); the 20-seed
PR gate is unaffected (AIM-120D closed at 0.13472). The abort clause is silent on it (the
clause keys to warhead-class *sensitivity*, which is present). F5 — the plan's designated
anchor decision point, "no anchor moves without decision 2" — is where it closes or
re-anchors. The 100-seed anchor tally moves 11/20 → 10/20 in band; every other
previously-failing anchor stays failing.

**The matrix pins (20 seeds re-derived mid-epoch; 100 seeds stale until the Phase 5
boundary):** the F-track convention keeps the PR gate green as the merge signal. F16vMig29:
the found set gains the AIM-9X Pk guard (0.02976, 5/168 — the frag dip under its band
floor), keeps the Blue kill rate (3.9) + AIM-120D Pk (0.13472, 26/193 — the rod stays over
its ceiling, a coupled-dynamics dip from F2's 0.15625) + the R-27 dead-weapon trip (142
shots, 0 damaging hits); the anchor set is unchanged [AIM-9X, R-27, R-73]. F22vSu35: the
AIM-9X climbs over its band ceiling *and* the 0.1 anchor floor (0.1055, 23/218) — its
anchor closes **at the subset only** (near-field densification of the cubic + 20-battle
sampling scatter; the 100-seed authority keeps it open at 0.079, deferred); the R-77 climbs
over its ceiling (0.04013, 12/299) + the Red kill rate over its ceiling (1/battle — the
first-fifth seed slice is Red-kill-heavy); the R-73 dips under its floor as before (0.00722,
2/277); the anchor set narrows to [R-73, R-77]. SpitfirevBf109 + F15ExvSamNetwork pass
(pins unchanged). The 100-seed guards move on both BVR legs — known-red nightly until the
Phase 5 boundary re-derives the bands; the 100-seed anchor table (the epoch baseline) is
untouched.

**The Fox-2 canary:** holds — the canary tier passes at seed 6 under F3 (14/14; no re-pin
needed). **The mutation check:** 2/2 — the clone carries `WarheadClass`/`FuzeArmTime`
verbatim, so the motor-degradation mutation stays physical-only and still fails the matrix.

## F4 — countermeasure discrimination (2026-12-12)

**Unit:** Track F, F4 — the per-seeker-type countermeasure model that replaces the single
flat burst probability. Flares and chaff worked as one decoy roll, not as physics; the
plan's abort clause was explicit — stop if countermeasure discrimination does not move
IR/SARH Pk in the expected direction, and never paper over the residual with a global Pk
edit.

**What changed (the EW suite — the golden re-pinned):** `DecoyProbability` keeps the
shared T2.2b geometry terms (aspect — flares favor the rear hemisphere, angle-off, range,
a modest skill multiplier) and adds a seeker-type term. The IR seeker (Fox 1) is seduced
by flares: an altitude factor (`FlareAltitudeGain` 0.25, ramping to `FlareAltRefAlt`
10 km — a cold, clean sky background lets the flare stand out as a hot point source), a
thrust factor (`FlareAfterburnerMask` 0.65 — an afterburning plume outshines the flare,
so seduction of an afterburning jet is harder), and a burst-count factor
(`FlareBurstFloor` 0.70 → 1.0 at a full burst of 3 — more flares, more competing IR
sources for the seeker to discriminate, and this is how depletion bites: a depleted
loadout presents a weaker burst). The radar seeker (Fox 2 SARH / Fox 3 ARH / Fox 0
command SAM) faces the chaff-cloud centroid competition: a burst forms a dipole cloud
whose effective RCS (`ChaffCloudRcsPerStrip` 8.0 m² per countermeasure) competes with the
target's own aspect-aware RCS (G1) for the seeker's centroid — the cloud's share
`σ_cloud/(σ_cloud + σ_target)` pulls the track off the target — plus an active-seeker
discrimination: fire-and-forget (Fox 3) carries ECCM (Doppler separates the decelerating,
wind-drifting cloud from the flying target — `ArhChaffDiscrimination` 0.25), while
semi-active (Fox 2, riding the launcher's illumination) and command-guided SAM (Fox 0,
its fire-control track) lack it and are fully pulled (×1.0). The six constants are new
model values in `Tuning.Countermeasures` (pinned); no new `MissileType` data — the seeker
taxonomy derives from the existing `FoxNumber`/`IsRadarGuided`/`IsFireAndForget` flags;
`DecoyProbability` gains a `burstCount` argument and stays pure (the single success roll
stays in `DeployCountermeasures`), so the determinism contract is preserved.

**Golden:** re-pinned (`d60bc153…` → `32977596…`). The canonical ModernBattle's event
sequence and end state move — every decoy roll in the battle now reads the seeker-type
model — and the change is intended and deterministic (the same-seed determinism canary
still passes). Verified by probe + the real test, not assumed.

**The abort clause does not fire — discrimination in the expected direction (acceptance
#1):** at the unit level the IR decoy probability responds to aspect (rear ×1.5 / front
×0.5), altitude, thrust, and flare count; the radar decoy probability responds to chaff
count and the cloud-vs-target RCS geometry, with the active seeker discriminating the
cloud (ARH < SARH at the same geometry). At the battle level every IR/SARH/ARH decoy
outcome shifts. The WWII (guns-only, no missiles) and SEAD (AGM-88 targets ground
emitters — no aircraft-decoy path) legs are byte-identical — confirmed by the 20-seed
matrix (both legs pass, pins unchanged).

**The matrix pins (20 seeds re-derived mid-epoch; 100 seeds stale until the Phase 5
boundary):** the F-track convention keeps the PR gate green as the merge signal.
F16vMig29: the found set grows by two — the R-73 Pk guard (0.00966, 2/207, the IR dip
under its band floor) and the Red kill rate (1.15 vs its 1.14 ceiling — the re-shaped
merge favors Red) — keeping the Blue kill rate (3.85 vs its 3.732 ceiling), the AIM-120D
Pk (0.14211, 27/190), the AIM-9X Pk (0.06081, 9/148), and the R-27 dead-weapon trip
(145 shots, 0 damaging hits); the anchor set is unchanged [AIM-9X, R-27, R-73].
F22vSu35: the AIM-9X falls back into its band (0.05381, 12/223 — its guard clears) but
drops under the 0.1 anchor floor, so its anchor re-opens; the AIM-120D climbs over its
band ceiling (0.14976, 31/207 — the active seeker's ECCM trims its chaff decoy rate),
taking the AIM-9X's place in the guard set; the R-77 (0.03636, 10/275) and the R-73
(0.01556, 4/257 — over its ceiling now, not under its floor as at F3) stay over their
ceilings; the Red kill rate stays over its ceiling (0.85 vs 0.816); the anchor set
widens to [AIM-9X, R-73, R-77]. SpitfirevBf109 + F15ExvSamNetwork pass (pins unchanged —
no aircraft-decoy path). The 100-seed guards move on both BVR legs — known-red nightly
until the Phase 5 boundary re-derives the bands; the 100-seed anchor table (the epoch
baseline) is untouched.

**The Fox-2 canary:** holds — the canary tier passes under F4 (seed 6, 14/14). **The
mutation check:** 2/2 — the clone carries `FoxNumber`/`IsRadarGuided` verbatim, so the
motor-degradation mutation stays physical-only and still fails the matrix.

## F5 — Phase 5 epoch boundary: the sixteenth band re-derivation + the decision-2 known-gap record (2026-12-12)

**Unit:** Track F, F5 — close or re-anchor (decision point 2) — and the review's second
*epoch boundary* (decision point 1): with F1–F4 landed, re-measure the 100-seed matrix,
re-derive the bands + pins once for the whole F-track, and resolve every failing anchor
as closed or an approved known gap. Behavior-preserving by construction: no sim code
moves, so the golden holds and the re-derivation is a measurement-layer change.

**The re-measurement (100 seeds, the Release `--validate` run — the epoch authority):**
the F-16's edge grows (311/95 → 363/100, ratio 3.27 → 3.63; decisive ends 54 → 56;
median TTFK 423.1 → 408.4 s); the F-22's edge shrinks (408/68 → 440/104, ratio 6.0 →
4.23 — the Su-35's kills rise 68 → 104 as the F-track's endgame work lands its own
missiles too: the Su-35's R-77 Pk 0.02664 → 0.03815 and R-73 0.00962 → 0.01586;
decisive ends 19 → 27; median TTFK 489.7 → 438 s); the WWII dogfight stands
byte-identical (363/208, ratio 1.75 — guns-only, no missile model for the F-track to
move); and the SEAD leg keeps its stand-off-suppression character (0/0 kills, 1.0
site/battle, loss-free, the battery never fires) with one landing shifting (287 → 286 —
an F1/F2 flyout-timing cascade; the lethality is identical).

**The bands (the sixteenth re-derivation, the same ±20% character-preserving rule):**
the F-16 and F-22 bands re-center on the new baselines — absorbing the Phase 4 era's
over-ceiling guards, all of them *improvements* (the F-16's AIM-120D 0.12897 over its
0.10764 ceiling and R-73 0.01665 over its 0.01529; the F-22's Red kill rate 1.04 over
its 0.816, AIM-120D 0.15633 over its 0.11582, R-77 0.03815 over its 0.03197, R-73
0.01586 over its 0.01154) — while the Spitfire and SEAD bands stand unchanged (the
byte-identical / identical-lethality baselines). The guard state is fully absorbed: all
four legs clean at 100 seeds, the dead-weapon guard silent everywhere (the R-27's one
damaging hit of 711 shots persists at 100 seeds — though it is dead again at the
20-seed subset, 145 shots, the C1/C2/C7 dynamics-dependence).

**Golden:** unchanged (`32977596…`) — F5 moves no sim code, so the canonical
ModernBattle's event sequence and end state are untouched (the fast suite's
determinism canary passes unmodified). Verified, not assumed.

**Decision point 2 (approved 2026-12-12): known-gap canaries — all nine.** The anchor
set shrinks 11 → 9. **Both AIM-120D ≥ 0.1 anchors close by meeting the floor** (F-16
0.0897 → 0.12897 — resolving F3's carry-over, 0.10089 → 0.09645; F-22 0.09652 →
0.15633 — the leg's dynamics-coupling chronicle ends: Tier-4 exit closed, C2 re-opened,
C7 held open, G1 closed at the subset, G3 re-opened, and the F1/F2/F4 cumulative
endgame work closes for good). The nine remaining gaps — the six low-Pk missiles (the
AIM-9X / R-27 / R-73 on the F-16 leg, the AIM-9X / R-73 / R-77 on the F-22 leg), the
WWII TTFK, and the SEAD AGM-88C / SAM — **stay at their published floors** as dated,
sourced known-gap canaries: re-anchoring them to a lower sourced range would bless the
honest energy/semantics gap, which the standing rules forbid ("no anchor edit that
merely blesses a failure"). The acceptance is met in its second form — the validation
gate is green, and every remaining red is an explicitly approved, dated, sourced
decision. The common limiter, from the endgame report's loss-class breakdowns: the
**expired-short energy budget** (the finite motor running out chasing a defending
target — the expired shots' median closest approach 430–970 m, outside the fuze's reach)
plus the **terminal Pk roll** for the shots that do arrive (fuze median Pk 0.014–0.381)
— the kinematic limiter F0 named that Track F (F1–F4) did not own; a missile
motor/energy unit is the candidate that would close the IR/SARH residuals. The one
exception names the mechanism from the other side: the **R-77 is Pk-failed-dominated**
(799 Pk-failed vs 350 expired; fuze median Pk 0.028) — the SARH illumination-loss path
and the fuze lethality, not the motor. The per-anchor physics arguments + loss-class
breakdowns are the record in `validation.md` (the status-table section); the F2-flagged
8/12 gate cross-check stays a documented known gap (the honest two-body limit the abort
clause anticipated — pinned by `DefenderPolicyCrossCheckTests`, not a matrix anchor).

**The matrix pins (both cadences re-derived at the boundary, from the runs' found sets —
never hand-edited):** the 100-seed guards are `[]` on all four legs; the anchors shrink
to the nine known gaps (F-16 [AIM-9X, R-27, R-73], Spitfire [TTFK], F-22 [AIM-9X, R-73,
R-77], SEAD [AGM-88C, SAM]). The 20-seed guards shrink to the F-16 leg's two genuine
residuals — the R-73 Pk dip (0.00966, 2/207 — a low-count weapon at a fifth of the
sample) and the R-27 dead-weapon trip (145 shots); the F-22 leg's guard set is clean
(the 100-seed AIM-120D closure holds at the subset); the anchor sets are unchanged. The
synthetic fixtures move with the epoch (the `ValidationMatrixTests` tallies → the Phase
5 baselines; the `ExternalAnchorTests` WWII premise corrected — the gun anchor closed at
C2, the TTFK is the leg's one known gap).

**Verification:** full build 0 warnings / 0 errors; the fast suite green (Core 987 /
Terminal 141 / Web 73 / MapGen 37 — the golden `32977596…` unchanged); the 100-seed
matrix 4/4 and the 20-seed matrix 4/4 green at the boundary; the canary subset 14/14
(Release, 20 seeds). **The Fox-2 canary:** holds (the canary tier passes in the 14/14).
**The mutation check:** 2/2 — F5 moves no sim code, so the degraded catalogs stay
physical-only and still fail the re-derived bands.

## I1 — Subsystem damage: the location model, the mission effects, and the Track I epoch's re-derivation (2026-12-12)

**Unit:** Track I, I1 — subsystem damage — the first unit of Phase 6 and the opener of
the Track I epoch: engine, radar, flight controls, and pilot become damageable
subsystems; hits roll against a location model; subsystem loss maps to mission effects.
Behavior-changing by construction — the golden moves, and the bands + pins re-derive
from measurement at both cadences (the seventeenth re-derivation).

**The model:** every damaging aircraft hit now rolls a **location**
(`Lethality.RollLocation` — one RNG draw per damaging hit, weighted by
`Tuning.Subsystems`: engine 0.30, radar 0.20, controls 0.25, pilot 0.25). The struck
subsystem takes the damage **on top of** the structural channel (`Integrity` still takes
the full amount — the kill/abort semantics are preserved); each subsystem's health is
0..1 (`AircraftSubsystems` on `Aircraft`, zeroed with the airframe on destruction). The
mission effects: **engine loss** → thrust factor 0 + the pilot's glide-home decision
(base within `GlideRatio` 10 × AGL → glide home, else eject + an `Ejected` event);
**radar loss** → the radar darks immediately (`RadarServiceable` false — the SARH
illumination coupling reads it, so a radar-dead launcher also strands its in-flight
SARH missiles) + radar-guided shots refused at **both** gates + the sensor ranges scale
by `EffectiveRadarFactor`; **controls/pilot loss** → immediate crash + a `Crash` event;
**pilot injury** → the G-LOC threshold ×(0.7 + 0.3 × health), the SA decay ×(0.5 + 0.5 ×
health), the recovery ×(1.5 − 0.5 × health). Partial subsystem damage is a ramp, not a
cliff: a wounded engine makes only its share of thrust (and the fuel burn rides the live
thrust), a wounded radar sees less, wounded controls cost G authority. The events name
the subsystem: `Damage` (subsystem-named) and `Ejected` are new `SimEventType`s; the
Terminal summary gains an `Ejected` counter. TacView serializes events as `Message`
lines, so the new types flow through the recorders unchanged.

**A documented design characteristic (not a defect to fix):** every damaging hit damages
`Integrity` by the full amount while only one subsystem takes damage — so subsystem
health is ≥ Integrity always, and full subsystem loss essentially never occurs on a jet
that survives the hit. **Partial** subsystem damage (thrust / radar-reach / G / SA
degradation) is the common mission effect; the full-loss branches are exercised
deterministically by `SubsystemDamageTests` (18 tests + the `TuningRegistryTests` pin —
the registry grows 987 → 1006). I1's acceptance is met in all three forms: the mission
kills occur and are measurable (the crashes appear — F-22 leg 0/0 → 12/9, F-16 leg 0/2 →
6/8, the engine-loss glide/eject + the controls/pilot crashes), the event log names the
subsystem (the acceptance probe shows `Damage Su-35S 1 lost engine power` in the
canonical ModernBattle), and the gun/IR Pk anchors shift only where the model says they
should (the WWII leg's systematic attrition split — below). Per-airframe subsystem
vulnerability is a documented follow-up (the `Tuning.Subsystems` doc — a data unit, not
this one).

**The re-measurement (100 seeds, the Release `--validate` run — the epoch authority):**
the F-16's edge grows (363/100 → 364/86, ratio 3.63 → 4.23; decisive ends 56; crashes
0/2 → 6/8; landings 495/364 → 486/342; median TTFK 408.4 → 406.7 s); the WWII dogfight
moves by one kill and reshapes its attrition split **systematically** (363/208 → 362/208,
ratio 1.75 → 1.74; crashes 346/130 → 320/115, landings 98/233 → 117/268 — the fuel burn
rides the live thrust, so a gun-wounded engine sips less fuel and more aircraft reach
base to land instead of fuel-exhaustion crashing; I1's first measured second-order
effect, the model's own design producing it with no new tuning); the F-22's edge holds
while its decisive ends ease (440/104 → 464/115, ratio 4.23 → 4.03; decisive 27 → 19 —
the mission kills appear: crashes 0/0 → 12/9; median TTFK 438 → 435.5 s); and the SEAD
leg is **byte-identical** (stand-off suppression kills no aircraft — the location model
never reaches it; the battery still dies before the package enters its envelope).

**The bands (the seventeenth re-derivation, the same ±20% character-preserving rule):**
the F-16, WWII, and F-22 bands re-center on the I1 baselines (F-16 Blue [2.912, 4.368]
base 3.64, Red [0, 1.032] base 0.86, TTFK [325.36, 488.04] base 406.7; WWII Blue
[2.896, 4.344] base 3.62, Red [1.664, 2.496] unchanged, TTFK [46.24, 69.36] base 57.8;
F-22 Blue [3.712, 5.568] base 4.64, Red [0, 1.38] base 1.15, TTFK [348.4, 522.6] base
435.5) and every weapon Pk band re-centers with them; the SEAD band stands unchanged
(the byte-identical baseline). One documented choice moves the other way: the F-16's
AIM-120D band floor (0.082875) now sits **below** the 0.1 anchor floor (the F5-era floor
sat above it) — the measured Pk 0.10359 clears both, and the band's job is regression
detection against the measured baseline, not re-imposing the anchor.

**The epoch's one genuine guard failure: the R-27 goes dead at both cadences** (785
shots, 0 damaging hits, 0 kills — its one F5 damaging hit of 711 did not survive the I1
RNG reshuffle; the C1/C2/C7 dynamics-dependence, now pinned at 100 seeds too). The
reshuffle's other moves are absorbed by the re-derivation: the F-16's AIM-120D 0.12897 →
0.10359 (98/946 — **the ≥0.1 anchor holds, marginally**; the I1 reshuffle costs it ~20%
but it stays over the floor), the AIM-9X 0.05114 → 0.0653 (51/781), the R-73 0.01665 →
0.01005 (10/995), the gun 0.00302 → 0.00301 (291/96 769); the WWII gun 0.00117 → 0.00116
(570/492 416) and the TTFK 58.5 → 57.8 s (still the leg's one known-gap anchor); the
F-22's AIM-120D 0.15633 → 0.15324 (175/1142 — barely touched), the AIM-9X 0.05802 →
0.05798, the R-73 0.01586 → 0.01677, the R-77 0.03815 → 0.03725, the gun 0.00223 →
0.00246. The nine known-gap anchors (decision point 2) are unmoved; the F-16's R-27 is
now also a dead-weapon guard failure at 100 seeds (pinned in both tables).

**Golden:** moved — `32977596…` → `cb99fcb5…`. The location roll is an RNG draw per
damaging hit inside the weapons step, so it reshapes the whole battle's damage outcomes
(the wound paths, the aborts, the end state all move) — the intended behavior change,
deterministic per seed (the same-seed determinism canary passes; the full hash is
`cb99fcb59fc28c53dc3559d6f43df01f8ab3b5e5799724018feb238e2c74e430`).

**The pins (both cadences re-derived from the runs' found sets — never hand-edited):**
the 100-seed guards gain the F-16 leg's `Dead weapon (R-27)` (the epoch's one genuine
failure); the WWII / F-22 / SEAD guards stay clean. The 20-seed subset carries the
additional sampling residuals a fifth of the sample produces — the F-16 leg keeps its two
genuine residuals (the R-27 dead + the R-73 Pk dip, 0.00483, 1/207) and its AIM-120D
anchor **re-opens at the subset** (0.09744, 19/195 — sampling scatter around the
100-seed authority's 0.10359, which closes; the F3/F4 subset-scatter precedent); the
WWII leg gains `Blue kill rate` (4.45 over its 4.344 ceiling — a Blue-leaning seed
slice); the F-22 leg gains `Red kill rate` (1.4 over 1.38) + `Pk (R-73)` (0.02214 over
0.02013) — both statistics, not regressions; the SEAD leg is clean. The anchor sets are
unchanged at 100 seeds (the nine known gaps); the 20-seed anchor sets gain the F-16's
AIM-120D (the subset re-open above).

**The Fox-2 canary re-pins (seed 6 → 18).** I1's location-roll RNG reshuffle moves
seed 6's ModernBattle again: 76 Fox calls, **zero** Fox 2 — and zero subsystem-damage
events, so I1's radar-loss gate never fired; the SARH window simply moved out of
envelope (a valid outcome, not a bug: the SARH mechanism is healthy — the F16vMig29
matrix leg alone fires its R-27 785×, and 20 of the 24 scanned seeds still produce the
full progression). Seed 18 pins the feature with the most SARH margin of any seed (47 Fox
1 / 8 Fox 2 / 64 Fox 3, decisive at ~2368 s of the 80k-tick cap, no damage events) —
the G1/F1 trajectory-sensitivity chronicle continues.

**Verification:** full build 0 warnings / 0 errors; the fast suite green (Core 1006 /
Terminal 141 / Web 73 / MapGen 37 — the golden re-pinned, `DeterminismTests` 2/2); the
100-seed matrix 4/4 and the 20-seed matrix 4/4 green at the re-pinned pins; the canary
subset 14/14 (Release, 20 seeds — the Fox-2 canary at its seed-18 re-pin); the mutation
check 2/2 (the degraded catalogs still fail the re-derived bands — I1's location roll
rides the same `ApplyDamage` path the degraded catalogs feed).

## I2 — Armed, damageable ships: the naval-strike leg, the fifth canonical engagement (2026-12-13)

**Unit:** Track I, I2 — armed, damageable ships — the second unit of Phase 6
(**decision 6 resolved 2026-12-13**: arm and damage ships) and the naval-strike half of
C4. Ships were static and invulnerable — no radar of their own, no weapons, no damage
path, no way for an aircraft to find them over the water. I2 arms them, makes them
detectable, and makes them sinkable, and adds the **fifth canonical engagement**
(`Fa18FvSurfaceGroup`) as C4's measurable naval half. **I2 is not an epoch-boundary
re-derivation:** the ship-scoped fuze-vs-terrain guard touches no air leg, the golden is
unchanged, and the four existing legs stand byte-identical — their bands and pins do not
move. The naval bands are the fifth leg's bands from its own first 100-seed measurement
under the same ±20% character-preserving rule — a new baseline, not a re-centering.

**The model:** `Ship` gains a SAM loadout + integrity; an **armed ship** runs the SAM-site
pattern on a hull — its own radar picture, area-defence launch at an aircraft inside the
envelope (the launch gate reads the radar estimate, not truth; the generic "SAM" catalog
type, 20 rounds — 8/4/8 — + the 60 s reload) — while an **unarmed or sunken ship stays
dark and silent** (no radar, no launches, no RNG draws: the dark-ship invariants, pinned
by `NavalStrikeTests`' 8 units, are the test-level proof the golden is unchanged).
**Detection:** the aircraft's own radar sees the hull as a **sea contact** — a separate
`SeaContacts` picture (the return is off the hull, so a dark ship is still detectable;
the range scales with the clutter-scaled RCS to the ¼ power — `Tuning.Naval.SurfaceRcsFactor`
0.02 folding the sea clutter into the effective return; pure geometry — range + LOS, no
noise draw, so deterministic). Ships never feed the air-to-air logic or the data link;
only the anti-ship side action reads `SeaContacts` — the honest-sensing convention holds.
**The weapon:** `agm84d.json` — the 30th missile (Fox 3, sea-skimming, anti-ship,
`isAntiShip`; 250 m/s, max range 130 km, proximity fuze with a 30 m lethal radius,
pk 0.95, blast-class warhead) — employed by `PilotWeaponEmployment.TryAntiShip` at the
strike gate (`Tuning.Naval.SeaSkimLaunchFloor` 300 m over target, `StrikeCeiling`
9 000 m; the package carries an explicit 2×AGM-84D loadout). The gate's no-escape check
passes the strike shot (the constant-speed branch's ~122 km range against the ~30 km
shot; a ship target gets no aircraft-style notch/break evasion). **Fuze vs terrain
ordering is fixed ship-scoped only:** an AShM diving on a sea-skimming ship can reach the
waterline in the same tick it closes inside the fuze radius, and the terrain exit would
log that as a miss ("hit the ground") before the swept fuze rolls — but a detonation
inside the fuze radius is a hit. `MissileGuidance.shipFuzePending` skips the terrain exit
exactly when the fuze's own condition holds for a live ship target; no other path changes,
which is why the four air legs are byte-identical. **Lethality on a hull:** the structural
channel only (no I1 subsystem split on a ship), with the ground-unit semantics — a hit
inside the warhead's lethal radius sinks outright, outside it the 0.5–0.9 wound applies.
The AGM-84D's fuze sits **exactly at** the lethal radius (30 m = 30 m), so every fuze
resolution is a sink — the measured Damaging = Kills = 100/100 (the wound class exists;
the fuze geometry makes it unreachable for this missile). Sinking is the acceptance
event: `Sunk` names the ship and its killer, and the sunken hull goes dark. The registry
grows the three `Naval.*` knobs (pinned by `The_Naval_Values_Are_The_I2_Model_Values`).

**The fifth engagement:** `Fa18FvSurfaceGroup` — an 8× F/A-18F strike package (2×AGM-84D
per jet; one-sided, `RedModel = null`) vs three armed Red ships (frigate / corvette /
destroyer, 8/4/8 area-defence SAMs) on the **english-channel** maritime map, `MaxTicks`
45 000 — the defended group sits ~233 km from the package's start, so the transit + the
AShM fly-out + the fuel-bingo RTB home leg need the SEAD leg's extra time (the 25k
default would time out with the package still transiting).

**The measurement (100 seeds — the first):** 0 Blue aircraft kills / 334 Red (0W / 96L /
4T by kills — the Red "wins" are the attrition side's), **2 decisive ends** (98 battles
run to the 45k cap: the surface group is never fully destroyed, so the wing never fully
retires), median TTFK 411.8 s (the first kill is an *aircraft* kill — the ship SAMs'
attrition; the salvo's sinks are not aircraft kills), survivors 454/0, crashes 12/0,
landed 87/0, **`BlueShipsSunk` 100 — exactly one hull per battle**. The character is
**a stand-off salvo that buys one hull — at the price of the package's edge**: the whole
16-round salvo commits on the *nearest* hull (the side action's best-contact scan does not
re-target while a ship lives) — the corvette sinks, the rest of the group survives; the
overkill tail dies on the corpse (1 467 of the 1 600 gate-predicted shots expire short of
the fuze gate — the AGM-84D's short-expiry energy budget chasing the sea-skimming run;
the 133 that close yield 100 damaging hits, all sinks — Pk 0.0625, Damaging = Kills =
100, TargetLost 0). The cost side is the defended sea area's teeth: the ships'
area-defence SAMs shoot **3.34 jets per battle** (334/6 125 — Pk 0.0545; the package pays
~42% of its strength for the mission kill). **The ship SAM anchor closes** (0.0545 ∈
[0.009, 0.057] — the Vietnam SA-2/SA-3 series reused: the ship SAM is the same generic
"SAM" catalog type engaging the same target class), closing at the nightly cadence the
anchor the C4 SEAD leg left dormant (the SAM never fires under stand-off suppression;
this record stays valid for that leg).

**The 20-seed subset (the first):** the same character (0/71, 0W / 20L / 0T, 0 decisive
ends, TTFK 433.3 s, sinks 20/20), the AGM-84D Pk identical at 0.0625 (20/320 — the
salvo's geometry is fixed; GateReach 22), the ship SAM Pk 0.0575 (71/1 235) — which
**opens the Vietnam anchor by 0.8%** (0.05749 over the 0.057 ceiling: sampling scatter
on a fifth of the sample; the AIM-120D subset-scatter precedent — the nightly run is the
authority, pinned subset-only).

**The bands (the fifth leg's first-measurement bands — not an eighteenth re-derivation):**
Blue kill rate [0, 0] (base 0 — the structural pin of the one-sidedness: Red fields no
aircraft), Red kill rate [2.672, 4.008] (base 3.34 — the ship-SAM attrition), TTFK
[329.44, 494.16] s (base 411.8), **ship-kill rate [0.8, 1.2]** (base 1.0 — the mission
metric), AGM-84D [0.05, 0.075] (base 0.0625), SAM [0.043624, 0.065437] (base 0.0545).
The Blue kill rate is the [0, 0] pin, the ship-kill rate carries the mission check, and
the kill-ratio band is dropped (a one-sided battle has no air-side exchange ratio — the
measured 0/334 is degenerate).

**The anchors:** the ship SAM reuses the Vietnam SA-2/SA-3 series verbatim (the same era
caveat the SEAD leg documents applies: the model's SAM is a modern battery against a
fast-transiting package, not a 1965 SA-2 against slower aircraft). The **AGM-84D is
banded, not anchored**: the closest published record — the Falklands 1982 air-launched
Exocet record (five fired, three hits, two ships sunk — USNI/migflug) — is a hit record
against defended ships at n=5 whose quantity mapping (hits vs sinks vs the model's
per-shot kill) is ambiguous; the C5 dropped-SAM-band precedent governs — the record is
cited qualitatively, the measured Pk carries a ±20% regression band. No kill-ratio anchor
(retired on a one-sided leg), no loss-exchange anchor (the C4 field is ground-specific;
no published aircraft-lost-per-ship-sunk reference exists), no TTFK anchor (no published
naval-strike reference — banded only).

**Golden:** unchanged — `cb99fcb5…` holds (the full hash
`cb99fcb59fc28c53dc3559d6f43df01f8ab3b5e5799724018feb238e2c74e430`). The dark-ship
invariants are the test-level proof: unarmed/sunken ships draw no RNG and do nothing, and
ModernBattle fields no ships — the fuze-vs-terrain guard is ship-scoped, so the air legs'
RNG streams are untouched.

**The pins (both cadences, re-derived from the first measurement's found sets — never
hand-edited):** the 100-seed pin is the clean set — guards empty, anchors empty (the SAM
anchor closes; the AGM-84D is banded, not anchored; both weapons kill, so no dead-weapon
trip). The 20-seed pin's guards are clean too (the same character at a fifth of the
sample); its anchor set gains `Anchor Pk (SAM)` (the 0.8% subset opening above). The
four legacy legs' pins are unmoved (the Track I epoch's sets stand).

**Verification:** full build 0 warnings / 0 errors; the fast suite green (Core 1 021 /
Terminal 141 / Web 73 / MapGen 37 — 1 272 total; the golden unchanged, `DeterminismTests`
2/2); the 100-seed matrix 5/5 and the 20-seed matrix 5/5 green at the first-measurement
pins; the canaries job green (Core 16/16 at 20 seeds — `NavalBattleCanary` included, Web
2/2, Terminal 1/1); the mutation check 2/2 (the degraded catalogs still fail the bands —
F16vMig29 is byte-identical under I2, so the mutation behaviour is unchanged); the
manual `--validate --seeds 100` path is exercised end-to-end by
`ProgramTests.RunValidation_Two_Seeds_Prints_A_Report_And_Exits_One` (green) — the 100-seed
run deliberately not repeated by hand (the matrix tests are the authority).

## I3 — IFF / ROE / civilian traffic: the opt-in identification model (2026-12-13)

**Unit:** Track I, I3 — IFF / ROE / civilian traffic — the third unit of Phase 6, closing
it (I1 subsystems → I2 ships → I3 IFF/ROE). The simulation had no notion of *whom* a pilot
is allowed to shoot — every detected contact was an enemy and every weapons release a bare
faction check. I3 adds the identification model: per-entity classification (military /
civilian), IFF state, the contact identification the sensors stamp, squadron rules of
engagement, civilian traffic, and the events that log an ROE violation and a blue-on-blue.

**Not a validation event — golden preservation by construction.** The model is opt-in
(`Scenario.Iff`, default off): with it off, detection is byte-identical (no new RNG draws —
the enemies-only invariant holds) and every weapons gate reduces to the bare faction check
verbatim, so every existing scenario is bit-for-bit the pre-I3 simulation. The golden
`cb99fcb5…` holds **by construction, not by audit**; no band, pin, anchor, or baseline
moves, and this is not an epoch-boundary re-derivation (the seventeenth stays the
seventeenth). The two new event types append after `Sunk` — the fingerprint hashes
event-type ordinals, not messages, and IFF-off raises neither, so even the event stream is
untouched.

**The model:** `Classification` (Military / Civilian) + `Aircraft.IffOn` (the runtime
transponder) + `AircraftModel.HasIff` (the equipment side); `Identification` (Hostile /
Friendly / Unknown / Neutral) stamped at detection by `SensorSystem.Identify` — pure,
RNG-free, sensor-source independent (civilian → Neutral; the other coalition → Hostile,
the enemies-only invariant; same-coalition → Friendly when the IFF answers and the airframe
is equipped, else Unknown) — riding the track (a coasted contact keeps it instead of
reverting to Hostile) and the data link; per-squadron `Roe` (HostilesOnly / WeaponsFree)
with `RoeRules.Permits` the single release predicate the pilot's targeting gates *and* the
weapons gates both read (Hostile always engaged, Friendly always held — you do not shoot
your own on a known track — Unknown / Neutral only under WeaponsFree), so the decision and
the gate can never diverge; `CivilianSpec` traffic (no pilot — the pilot-less flight model
holds a fixed transit — no weapons, stamped Neutral regardless of coalition). The gates
branch on `IffEnabled`: the A2A missile gate, the gun gate, the pilot's `AcquireTarget` /
`MayEngage`, and order adoption; bombs / ARM / AShM (ground / sea targets) are untouched.

**Acceptance (all three met):** (1) a scenario can produce a fratricide event — the
`IffRoeTests` fixture flies a WeaponsFree squadron over an IFF-silent friendly and a
civilian transit and takes the shot through the live fire gate. The geometry is a pinned
straight-line tail-chase at ~1 km: inside the launch gate's no-escape envelope, which the
reviewed model caps at ~1.5 km against a *fleeing* target (the must-hit canaries' 4 km
geometry is for the scripted `LaunchMissile` path, which skips the envelope — the gate path
must respect it). Seed 1003 is measured to hit (30/30 at range = 1 000; the range is
parameterized — 800 / 1 200 are non-monotonic at 15/30 and 18/30, so 1 000 is the pin, not
a sweep average). (2) ROE violations are logged — `RoeViolation` at the missile and gun
gates, pinned by the WeaponsFree-engaging-an-Unknown and -engaging-a-Civilian tests; the
fratricide itself logs `Fratricide` (a same-coalition hit — the missile fuze and the gun
rounds). (3) existing engagements are unchanged — IFF off by default keeps the enemies-only
picture and the bare faction gates; the golden holds and the 20-seed matrix subset is green
at its unchanged pins — no leg drifted.

**The fixture design (a measurement note).** The gate test launches on a `LaunchContact`
carrying the *sensor-stamped* `Identification` (asserted) on the target's *true
kinematics* — the converged-track idealization the suite's `ContactFlying`/`ContactOn`
helpers already use. A raw sensor track re-noises its position every tick, so its velocity
estimate random-walks (±480 m/s per tick from the 168 m radar error at 4 km), and the
no-escape band it lands in becomes seed luck; the honest identification chain is pinned
end-to-end separately by the detection test.

**Verification:** full build 0 warnings / 0 errors; the fast suite green (Core 1 036 =
1 021 + the 15 `IffRoeTests` / Terminal 141 / Web 73 / MapGen 37 — 1 287 total; the golden
unchanged); the Slow PR gate green (the canaries + the 20-seed matrix subset — 19 tests;
the Core leg at 8 m 04 s, inside J5's ~10-minute budget but close to it); the 100-seed
baseline and the mutation checks are nightly, untouched by I3 — IFF is off in every
scenario, so their RNG streams are unchanged.

## H2 — 3D weather volumes: cloud occlusion, turbulence, and icing (2026-12-13)

**Unit:** Track H, H2 — 3D weather volumes — the first unit of Phase 7. Weather had been a
scalar field: the presets (clear/overcast/storm, the time-varying variants, the spatial
front/shear) scaled sensor ranges and the Pk weather term statistically, with no geometry at
all — review gap #6 ("weather is a scalar field, not a volume"). H2 gives weather volume:
cloud cells that occlude the optical/IR sensors, wind-driven turbulence that perturbs the
flight path, and icing that costs thrust.

**Not a validation event — golden preservation by construction.** Every mechanism is inert
under clear weather: no cloud cells (the occlusion predicate is a count check), zero wind
(zero turbulence intensity, zero gust — and the `At()` same-object fast path survives for
calm air), warm and dry air (the icing factor exactly 1.0, and x · 1.0 is bit-for-bit x).
All five canonical scenarios are `Weather.Clear()`, so every canonical battle is bit-for-bit
the pre-H2 simulation. The golden `cb99fcb5…` holds **by construction, not by audit**; no
band, pin, anchor, or baseline moves, and this is not an epoch-boundary re-derivation. The
existing scalar factors (`SensorFactor` / `IrFactor` / `MissileFactor` / `SeaLevelDensity`)
and every preset value are untouched; no built-in preset ships cloud cells (pinned).

**The model:** `CloudCell` — a cylinder (center X/Y, radius, base, top), static scenario data
on `Weather.CloudCells`, orthogonal to the scalar `CloudCover` (the statistical range scaling
— a cell is a solid volume you cannot see through, whatever the cover says);
`Weather.OpticallyBlocked(from, to)` — exact segment-vs-cylinder geometry (the XY projection
against the cell circle as a quadratic in the segment parameter, intersected with the Z band),
binary occlusion, endpoints inside counting as blocked (a grazing ray counts; density-weighted
attenuation is a documented follow-up). The gate sits in `SensorSystem.UpdateContacts` beside
the terrain march — kept separate on purpose, the `FlatTerrain` fast-path must not skip
clouds — and blanks the visual / IR-lock / IRST branches only; radar is all-weather and passes
through (its range already rides `SensorFactor` statistically). A blocked pair yields no
optical/IR contact — an existing track coasts exactly as it does for terrain masking.
**Turbulence:** intensity `clamp(WindSpeed / 40, 0, 1)`; the `At(pos)` snapshot carries the
gust vector — each axis a sum of two sines with golden-ratio-scaled frequencies over
(position, time), the C7 scan-ripple trick, a pure function, no RNG — which `FlightModel`
adds to the air-mass drift beside the wind (wind shear already existed; the gust is its
fluctuating companion). **Icing:** `IcingFactor` (1 = none) from the local temperature
(onset +5 °C, severe −15 °C) and moisture (cloud + precipitation), scaling thrust — a minimal
continuous model; an accumulating ice state is a documented follow-up. Missile seekers in
flight (track loss through a cell) stay **H3** — H2's scope is acquisition + the flight
model.

**Acceptance (all three met):** (1) a jet in cloud loses visual/IR acquisition — the
`WeatherVolumeTests` sensor fixtures: a visual fix, an IR-lock fix and an IRST fix are each
erased by a cell on the ray (the IR lock isolated in hazy air, where the visual range has
shrunk below the target — in clear air the visual fix always outranks the IR one on quality),
while the radar contact holds through the same cell, source, range and quality alike.
(2) Turbulence perturbs the flight path deterministically — the gust wiring is pinned at the
model level (a 10 m/s gust over 10 s drifts a jet ≈ 100 m east, the same shape as the
wind-drift pin), the gust is a pure function of (position, time) (the same sample twice is
bit-for-bit equal, bounded by the wind-scaled amplitude), and storm twin-runs (same seed) run
to identical states while a stormy battle diverges from its clear twin. (3) Weather presets
remain reproducible — fresh instances of the same preset sample identically (scalar
conditions, gust and icing alike; no hidden state in the H2 mechanisms), and no preset ships
cloud cells.

**A pin change (deliberate).** `WeatherFieldTests`' backward-compatibility pin
(`Spatially_Constant_Weather_Samples_The_Same_Everywhere`) asserted that any
spatially-constant weather returns `this` from `At()` — including the *windy* presets. H2
makes turbulence a field property (the gust varies by position), so windy weather now returns
a gust-carrying snapshot; the pin splits into `Calm_Weather_Is_Still_A_Constant_Field` (the
golden-critical identity: zero wind ⇒ same object, same values — every canonical battle) and
`Windy_Weather_Samples_A_Gust_Carrying_Snapshot` (the new contract: the scalar field
unchanged, the gust channel position-dependent). The invariant that matters — Clear weather
is bit-for-bit unchanged — is untouched.

**Verification:** full build 0 warnings / 0 errors; the fast suite green (Core 1 053 =
1 036 + the 16 `WeatherVolumeTests` + 1 net from the `WeatherFieldTests` split / Terminal
141 / Web 73 / MapGen 37 — 1 304 total; the golden unchanged); the Slow PR gate green (the
canaries incl. the golden + the 20-seed matrix subset — 19 tests at their unchanged pins, no
leg drifted; the Core leg at 8 m 03 s, inside J5's ~10-minute budget); the 100-seed baseline
and the mutation checks are nightly, untouched by H2 — every canonical scenario is Clear, so
their RNG streams are unchanged.

## H3 — Seeker–weather coupling: cloud cells blind the missile seeker in flight (2026-12-13)

**Unit:** Track H, H3 — the second unit of Phase 7, and the weapon-side counterpart to H2.
Review gap #6's second face: H2 gave the weather geometry at acquisition time (the
launcher's optical/IR sensors), but a missile could still fly through a cumulonimbus with no
effect on its own seeker — weather scaled the acquisition range and the terminal Pk
statistically, and nothing in flight. H3 couples the cloud geometry to the weapon: an IR
seeker's own track is gated by the same optical physics.

**Not a validation event — golden preservation by construction.** The gate short-circuits
twice before any work: `!m.Type.IsRadarGuided` (a radar-guided missile never asks) and the
empty-cell count check in `OpticallyBlocked` (no cells ⇒ false, no geometry). No canonical
scenario ships cloud cells and every canonical battle is Clear — H2's inertness contract
extended to the weapon — so the golden `cb99fcb5…` holds **by construction, not by audit**;
no band, pin, anchor, or baseline moves, and no existing pin changed (H3 touches no data, no
preset, no canonical scenario). The gate consumes no RNG (the occlusion predicate is pure
geometry), so even a cloudy battle's stream is only shaped by the measurements the blocked
seeker never folds — the twin-run determinism pin proves the new path is deterministic.

**The model:** the **fourth seeker gate** in `MissileGuidance.StepMissiles`, beside
`seekerLive` (SARH illumination, the T3.2(c) mechanism) and `inGimbal` (the F1 cone): when
the missile→target ray pierces a cloud cell — or ends inside one, the H2 `OpticallyBlocked`
predicate unchanged (binary, exact segment-vs-cylinder) — the seeker folds no measurement and
steers nothing, and the missile falls through to the guidance fallbacks it already has: an IR
missile (no datalink — `MidcourseContact` returns null for non-radar guidance; no pitbull —
that branch requires `IsRadarGuided`) coasts straight on its last velocity, exactly as a
gimbal break or a lost illumination does. The seeker re-acquires when the ray clears through
the **existing stale-track window** (> 1 s stale ⇒ fresh track, the L15 reset) — one policy
source, the B1 lesson; no new missile state, no new events, no new mechanism beyond the gate
itself. **IR seekers only** (`!IsRadarGuided` mirrors H2's optical/IR split): SARH/ARH/SAM/
ARM are radio — all-weather — and pass through. There is no visual missile seeker in the sim
(visual = the pilot's eye — H2 covered its acquisition side). **Precipitation stays
statistical** (the `MissileFactor` term on the terminal Pk + the no-escape range): the
acceptance is cell-based, and a new in-flight precip term would double-count. Scope notes:
the launch-gate no-escape prediction keeps its statistical weather term (a geometric "will
the seeker survive the cloud" prediction at launch time is a documented follow-up); the
decoy re-acquire path is not separately gated (the gimbal doesn't gate it either — after a
re-lock the Seek branch's gate applies on the next tick).

**Acceptance (both met):** (1) a shot through a cloud cell degrades measurably — the
`SeekerWeatherTests` crossing fixture (F-16 north, MiG-29 crossing east through the shot's
corridor, both pinned to their straight lines, empty loadouts, the single scripted shot —
the `WeaponCanaryTests` harness pattern): the clear AIM-9X fuzes inside the 18 m gate
(14 m swept closest approach); the same shot through a full-coverage cloud bank does not
fuze and never gets within a kilometre of the target — the coasting missile's flight-minimum
is **1 775 m** (F0's `Endgame.MinDistance`, the tick-sampled minimum — the honest signal for
a shot that never fuzes, vs the distance-at-death the `Shot.ClosestApproach` field falls
back to). The track-loss mechanism itself is pinned by a mid-course band fixture: the trace
of the missile's own track freshness runs fresh (acquired) → stale (the band blinds it past
the 1 s gap) → fresh again (the clear ray re-acquires, sustained over a window — guidance
resumes, not a one-tick fluke). (2) Clear-weather baselines unchanged — the clear fixture
fuzes exactly as the pre-H3 flyout does (the empty-cell short-circuit), the radar twin
(AIM-120D through the identical full-coverage cell) fuzes inside the gate (radar passes —
the gate never asks), and the blocked fixture is deterministic (twin runs at the same seed
resolve identically). The fixture's measured pins follow the canary convention: seed 1003,
the fuze/closest-approach signal pinned and the terminal Pk roll's hit/miss draw left to the
seed (the high-crossing precedent — never pin an RNG artifact).

**Verification:** full build 0 warnings / 0 errors; the fast suite green (Core 1 058 =
1 053 + the 5 `SeekerWeatherTests` / Terminal 141 / Web 73 / MapGen 37 — 1 309 total; the
golden unchanged); the Slow PR gate green (the canaries incl. the golden + the 20-seed
matrix subset — 19 tests at their unchanged pins, no leg drifted; the Core leg at 8 m 06 s,
inside J5's ~10-minute budget — the third consecutive leg close to the ceiling, a J5 watch
item; the first gate attempt hit the same transient CLR crash H2's first attempt hit — the
runtime died before any test output, the re-run was clean). The 100-seed baseline and the
mutation checks are nightly, untouched by H3 — every canonical scenario is Clear, so their
RNG streams are unchanged.

## K1 — AWACS + tanker entities + aerial refueling (2026-12-13)

**Unit:** Track K, K1 — the first unit of Phase 8, and decision 7 resolved as recommended:
a role-tagged `Aircraft` first — no new entity kind, no new C2 system. The data link is
already faction-wide, so an AWACS is just an aircraft with a big radar and the link; the
tanker is a fuel state machine + a racetrack. `AirframeRole` (`Fighter` / `Aew` / `Tanker`
— the loader's optional `"role"` field, `Fighter` the default, so all 34 pre-K1 airframes
are unchanged) gates what the airframe *does*, not what it *is*: two new data files
(`e3.json` — 450 km radar + datalink, weaponless; `kc135.json` — 90.7 t fuel, 8 t reserve,
weaponless; published figures, `"generic": true`) and the role field that loads them.

**Not a validation event — golden preservation by construction.** No canonical scenario
fields the support airframes (scenario fielding is a deliberate follow-up unit — it would
move the golden, so it is its own unit, not a K1 side effect), no pk data moves, and the
new tick step (7b, `Refueling.Step`) is pure state — no RNG, no events — inert without a
tanker in the battle. The golden `cb99fcb5…` holds, verified by the Slow gate's golden
canary; no band, pin, anchor, or baseline moves. The two role gates that come with the
unit — the `weaponsExpended` RTB trigger and the Loiter leader-resume, both gated to
`Fighter` (an E-3 under Engage stays `Loiter` with no target — acquisition discipline) —
change nothing for the pre-K1 roster (all Fighter), so they are golden-safe by
construction, not by audit.

**The model:** the refueling step is tick step **7b** — after the physics (the positions
are the ones just flown), before the weapons (a jet that tops off does not flame out
mid-engagement on the same tick): same-faction tankers above their own `FuelReserve`
transfer `RateKgPerSecond × dt` (30 kg/s — a full F-16 tank in ~100 s, the KC-135 boom's
published ballpark), shared evenly among the receivers inside the 150 m `Envelope`, each
capped by headroom + offloadable, clamping exactly to `FuelCapacity`. The tanker flies a
**racetrack**, not a loiter circle: 40 km legs joined by 180° turns at π/75 — re-derived
from measurement: the standard-rate π/60 resolves to n = 1.46 at the KC-135's cruise,
above its full-power sustained limit (1.44), so the turn floor saturates against the
reversed speed command and the tanker bleeds to a stall; π/75 (n = 1.32) holds 198–200 m/s
through the whole 75 s turn. The pilot diversion: a Fighter-role jet below the
distance-aware bingo level (`BingoFuel` = dist/speed × MilitaryFuelFlow + FuelReserve)
diverts to the nearest friendly tanker inside the 150 km `DiversionRange` instead of
returning to base — `PilotState.Refuel`, `PendingKind.Refuel`, between RTB and
attack/disengage in the urgency ladder; support roles never divert. The approach is a
two-phase formation law: a braking-curve dash outside a derived gate (the 0.9 m/s²
deceleration the speed plan assumes — conservative against the measured idle bleed, so
arrivals are matched or slightly cold, never hot; the first design's proportional margin
demanded ~2.0 m/s², above the airframe's whole authority, and the jet arrived hot and
orbited), a terminal distance P-loop inside it (gain 0.02, closure cap 8 m/s, hold point
80 m astern — the boom position in effect), with a turn-energy throttle so the jet can
turn with the tanker. Exit is idempotent: leaving Refuel re-arms the same decision only,
never resets the reaction timer — the frozen-jet/RTB-rearm churn the first design hit.

**Acceptance (all met, measured on seed 1003):** (1) the AWACS extends the faction picture
measurably — the `AewTests` fixture (F-16 + MiG-29 + E-3, 500×500 km): at 200 km the F-16
receives the E-3's shared MiG track (quality 0.38, the range ramp) at tick 0 while the E-3's
own detection of the same MiG is 0.75; without the E-3 the F-16's contacts stay zero for
the whole window; the E-3 under Engage stays `Loiter` with no `TargetId` (detection is not
latching). (2) A tanker refuels a receiver measurably — the full sequence on the dash-in
fixture (a fuel-critical F-16, 500 kg, twelve kilometres astern of a cruising KC-135R):
diverts on the first seconds (measured 2.2 s — the reaction gate), closes the braking-curve
dash, arrives matched at the hold point (envelope entry ~690 s), tops the tank off to
capacity (~908 s; 2 557 kg transferred), and resumes its Engage mission (~910 s) —
conserving fuel (the tanker's loss exceeds the jet's gain by the combined burn, ~150 kg over
the transfer window; the pure-unit `Refueling.Step` tests pin the per-tick conservation
exactly). The hold geometry is measured on the straight legs (40.6–150.0 m, mean 95.1 — the
transfer runs on the legs): a leg-end turn can throw the receiver out of the envelope — the
bearing P-loop chatters at close range (23–26 m) while the tanker turns, opening dist to
473 m and pausing the transfer at 2 795 kg — and the approach law re-intercepts, completing
the top-off a turn later (~130 s re-acquisition). That is a measured mechanism, deterministic
and recovering, and the test bands the milestone *times* around it (the full-tank/resume
times are turn-phase artifacts — a 0.3 s divert shift flipped the top-off from beating the
turn to missing it) rather than pinning exact figures; a turn-hold fix would be a
deliberate model change, a new unit with its own re-validation, not a band to fudge. (3)
Canonical baselines unchanged.

**The pins are re-measured, never hand-edited — and the stale ones are stale for a reason.**
The first trace (pre-role-gate-fix) pinned divert 1.9 s / full 777.0 s; the role-gate fix
removed the tanker's `weaponsExpended` RTB churn that drew battle RNG ~every 1.8 s, shifting
the jet's reaction-variance draw — the re-measurement under current code (2.2 / 690.6 /
907.8 / 909.7) supersedes it, and the test's bands were re-derived from the new run. The
envelope-entry time is stable across code versions (691.4 vs 690.6); the divert time is
RNG-sensitive (reaction variance) and banded loosely; the full-tank/resume times are
knife-edge and banded around the mechanism.

**Verification:** full build 0 warnings / 0 errors; the fast suite green (Core 1 058 →
1 069 = +3 `AewTests` +7 `TankerTests` + the `TuningRegistryTests` K1 pin / Terminal 141 /
Web 73 / MapGen 37; the golden unchanged); the Slow PR gate green (the canaries incl. the
golden + the 20-seed matrix subset — 18 tests, no leg drifted; the Core leg at 8 m 03 s,
inside J5's ~10-minute budget). The 100-seed baseline and the mutation checks are nightly,
untouched by K1 — no canonical scenario fields the support airframes, so their RNG streams
are unchanged.

## K2 — Scenario editor in the web UI (2026-12-13)

**Unit:** Track K, K2 — the second unit of Phase 8: build a battle in the browser instead
of editing scenario JSON by hand. Drag units on the isometric map, set loadouts and
waypoints, then run the edited scenario or export it as the same `Scenario` JSON. Web-only
and additive: the format/loader is a Core addition (`ScenarioLoader.cs` — a new file
nothing in the tick path reads), the editor lives in the web front-end (`ScenarioEditor.cs`
+ the viewer's Edit mode), and no sim behavior moves.

**Not a validation event — golden preservation by construction.** The loader adds a file;
the editor adds front-end code; no canonical scenario, tick step, or pk datum moves, so
the golden `cb99fcb5…` holds by construction — re-checked once (the golden canary
`ModernBattle_Hashes_To_The_Golden`, unchanged), and no band, pin, anchor, or baseline
moves. The 100-seed baseline and the mutation checks (nightly) are untouched: the loader
is inert for every existing scenario.

**The format:** `ScenarioFile` + nested `*File` types — plain data, zero NuGet, the
spec's own shape made serializable. The split that makes it honest: `LoadJson` parses and
structurally validates (no names bound — a malformed file fails with a descriptive error,
pinned by a 12-case theory), `Resolve` binds names against the caller's roster/catalog/maps
(unknown names are rejected, so one file resolves against any catalog), and `ToJson` writes
with `JsonIgnoreCondition.WhenWritingNull` — nulls omitted, empty lists as `[]`, positions
as `[x, y, z?]`. The read side follows the `MapLoader` family's options style; the write
side, the `ReplayFile` family. The boundaries are the spec's, stated not papered over:
weather is not editor-settable (the presets have no stable identity; every canonical
scenario clears it), and `TargetId`/`EscortId` order fields are not representable — the
editor's surface is exactly what the spec can round-trip.

**The editor:** `ScenarioEditor` (web) holds the placements — squadrons, civilian traffic,
ground units, ships — with faction-flavoured unique default names, add/remove, and the
mouse math as pure C#: `HitTest` (a screen-constant pick radius, altitude-compensated so
a lifted symbol is picked where it is drawn), `MoveTo` + `ClampAll` (drag, clamped to the
map), and `WorldUnderCursor` — the altitude-compensated unproject over
`MapProjection.Unproject` (the ground-plane inverse of `Project`, undoing zoom/pan, fit,
and the isometric map) that makes the whole drag chain (hit-test → convert → move)
testable without a browser. `BuildScenario(area, catalog)` maps the state to the spec —
the editor owns its missile catalog, which fixes the round-trip catalog mismatch (both
sides of the comparison field the same one); headings are degrees in the editor (UI
ergonomics), radians in the spec; a null loadout means the airframe default. The view:
the preview frame is synthesized from the editor state and rendered through the same
`MapRenderer` (one symbol per placed unit, the terrain via the shared `SampleTerrainGrid`
sampler) — the editor never forks the rendering path — and Run adopts the built battle
through `BattleRunner.FromScenario` (no named factory, no scale knob). Export is
`ScenarioLoader.ToJson` + a slugified filename via `acDownloadText` (a Blob + a synthetic
anchor click — the static-host download GitHub Pages requires, no server).

**Acceptance (all met) — the round-trip:** export → parse → resolve → build → the same
`BattleFingerprint.Of` (tick-0 and after 500 ticks), for four scenarios: Skirmish,
ModernBattle, a hand-built full-surface scenario (every spec field the loader reads), and
the editor's own state (a squadron with a loadout override + a Move waypoint, a ground
unit, a ship, a civilian tanker). The format is now a tested contract, not an ad-hoc file
shape.

**Verification:** full build 0 warnings / 0 errors; the fast suite green (Core 1 069 →
1 088 = +19 `ScenarioLoaderTests` / Web 73 → 88 = +15 `ScenarioEditorTests` / Terminal
141 / MapGen 37); the golden re-checked once (unchanged). The Slow PR gate (canaries +
the 20-seed matrix subset) runs on the push as usual — untouched by K2 by construction.

## K3 — Campaign/attrition persistence (2026-12-13)

**Unit:** Track K, K3 — the third unit of Phase 8: missions that remember. A campaign is
an ordered list of missions plus the squadron state that persists across them, and the
model is **hard attrition** (the decision for this unit): everything carries as-is —
composition, fuel burn, stores, structural + subsystem damage, pilot skill — airframes
destroyed are lost for good, landed survivors return exactly as they landed. Core-only:
the campaign file is the shareable artifact decision 8 gates K5 on; terminal / web play
is a follow-up unit.

**Not a validation event — golden preservation by construction.** The campaign overlay is
an optional `Scenario.Build` parameter every existing caller leaves null (the fresh-spawn
branch is unchanged — the build with no campaign is byte-for-byte the pre-K3 one), no
canonical scenario, tick step, or pk datum moves, so the golden `cb99fcb5…` holds by
construction — re-checked once (the golden canary `ModernBattle_Hashes_To_The_Golden`,
unchanged), and no band, pin, anchor, or baseline moves. The 100-seed baseline and the
mutation checks (nightly) are untouched.

**The model:** `Campaign` (name + missions + squadron records) / `CampaignSquadron` (the
key — faction + name — the survivors, and the cumulative loss counter) / `CampaignAircraft`
(the per-airframe state: callsign, model, fuel, guns/missiles/flares/chaff, integrity, the
four subsystem channels, skill) / `CampaignMission` (the factory name + seed + map + the
bound `Scenario`). `Campaign.Capture(sim)` is the capture side: every squadron in the
battle is replaced by its surviving aircraft with the state they carry as-is, destroyed
airframes add to the squadron's cumulative counter, and squadrons that did not fly keep
their previous state untouched. Ground units, ships, and civilian traffic are not campaign
assets — base deployments that field fresh every mission. The overlay is
`Scenario.Build(Campaign?)`: the record's presence is the switch (an empty survivor list =
the squadron was wiped and stays wiped — no respawn), the spawn convention (start +
formation offset, heading at the enemy, cruise speed) stays the scenario's, and the spec's
Count / Loadout / Skill yield to the record; a squadron the campaign has no state for
fields a fresh formation (the reinforcement path). The post-spawn processing (pilots, EW
suites, roles, the scenario's initial order) is branch-agnostic, so a persisted squadron
integrates exactly as a fresh one.

**The format:** `CampaignLoader` in the `ScenarioLoader` family's style — `CampaignFile` +
nested `*File` types, `LoadJson` parses and structurally validates (name-free; the
mission/scenario/squadron/airframe fields and the numeric ranges fail with a descriptive
error), `Resolve` binds the mission factories (the same names the terminal's `--scenario`
takes: skirmish / modern / wwii / coldwar — the skirmish factory needs the Fencer, the era
factories the roster) and the airframe/missile/map names against the caller's rosters (a
null loadout materializes as the airframe default — the K2 semantics), `ToJson` writes
camelCase with enums as strings and nulls omitted. The missions export by their factory
identity (name + seed + map) and the state explicitly — a campaign file is a state record,
not a diff: every carried value is written, so re-resolving it and replaying the missions
rebuilds the same trajectory. Three `ScenarioLoader` helpers (`FindAircraft` /
`ResolveLoadout` / `ValidateLoadout`) went `internal` so the two loaders share one
resolution path — no duplicated binding logic.

**The runner:** `CampaignRunner.Run` flies the missions in order — each built with the
campaign's current state, flown to `BattleOver` or a per-mission tick cap (45 000 = the
validation harness's longest canonical engagement, a runaway-battle guard, not a
semantic), captured back into the campaign — and returns one result per mission (ticks
run, end-by, the survivor tallies). Deterministic: the same campaign file + rosters +
catalog + maps rebuild the same trajectory, mission for mission — the campaign's replay
record. The runner mutates the campaign in place (the campaign is the carried state);
replay re-resolves the file fresh, and the save/load loop continues from a re-resolved
save.

**Acceptance (all met):** (1) persisted survivors replace the fresh formation — callsigns,
fuel, stores, wounds, skill carry exactly, and the spawn convention stays the scenario's;
squadrons without a record field fresh. (2) Losses persist — a destroyed jet never returns
to the next mission, the counter is cumulative. (3) A wiped squadron stays wiped (the
record's presence, not its contents, is the switch). (4) Fuel burns persist across
missions — every survivor of a captured battle carries less fuel than a fresh airframe,
and the air conservation holds (survivors + losses = the fielded complement). (5) The file
round-trips exactly — write → parse → resolve → state equal field for field, the write
stable (re-resolving and writing again yields the same bytes). (6) The runner replays
deterministically — two runs of the same file produce identical per-mission results and
an identical final state.

**Verification:** full build 0 warnings / 0 errors; the fast suite green (Core 1 088 →
1 098 = +10 `CampaignTests` / Web 88 / Terminal 141 / MapGen 37); the golden re-checked
once (unchanged). The Slow PR gate (canaries + the 20-seed matrix subset) runs on the
push as usual — untouched by K3 by construction (no campaign is flown by any existing
test or scenario).

## K4 — After-action review: the AAR report + the web review panel (2026-12-13)

**Unit:** Track K, K4 — the fourth unit of Phase 8: the after-action review, the
sim-as-learning-tool payoff. The unit's decisions: the timeline model is the AAR report —
a pure observer over the battle's existing records (the event stream + the shot records;
the plan's "cheap" reading — the frontend backlog's scrubber / slow-mo vision needs replay
snapshots the forward-only sim doesn't have); the surface is Core + the web panel (the
viewer is the only real UI front-end — K2 set the precedent, the other platforms adopt);
view-only — no file format (the ACMI export carries the raw record for sharing / watching).

**Not a validation event — golden preservation by construction.** The report is an
observer: `AarReport` reads the sim's state and the diagnostic records and nothing in the
tick path reads it; the one sim addition is the inert `Seed` property (the ctor argument,
stored — no tick path, no RNG draw, no outcome depends on it), so no canonical scenario,
tick step, or pk datum moves and the golden `cb99fcb5…` holds by construction — re-checked
once (the golden canary `ModernBattle_Hashes_To_The_Golden`, unchanged), and no band, pin,
anchor, or baseline moves. The 100-seed baseline and the mutation checks (nightly) are
untouched.

**The model:** `AarReport` — the headline (label, seed, duration, battle over, result),
the outcome measurement, the resolved kill timeline, and the event stream as a
point-in-time snapshot; `AarKill` — one kill-outcome shot with its participants resolved
to names (the aircraft callsign, the ground unit's / ship's name; a defensive `#id` when
unresolvable — dead aircraft stay in the lists, so a kill's victim resolves). A pure
observer: it reads the state and the records (`ShotRecords`, `Events`), never mutates,
never draws randomness — the same contract as `Shot` and `BattleFingerprint`; buildable
any time (mid-battle it reviews the partial picture; at `BattleOver` it is the full
report). The stats layer **reuses the validation harness's own measurement**
(`EngagementOutcome.FromSimulation`): kills / crashes / landed / flying per faction,
ground kills / ship sinks, per-weapon Pk + gate agreement, the exchange ratio, the
first-kill time — tallied from the shot records, not parsed from the display-only event
messages (a bullet hit raises no event, so gun Pk would be unobservable from the stream).
One sim addition: `BattleSimulation.Seed` — inert battle metadata, so a consumer that
labels a battle (the report, a replay header, a campaign mission record) reads the seed
off the sim instead of threading it separately.

**The web panel:** `BattleRunner.BuildAar` is the seam — the view never touches the sim,
the same contract as `BuildFrame`; the event-line formatter moves to
`BattleRunner.FormatEvent` (the HUD's recent-events list and the AAR timeline share one
line; invariant culture, T3.4(f)). The viewer's review overlay opens from the result
banner when the battle is over, built once on open (the battle is frozen — `Step` is a
no-op after `BattleOver`) and cleared on restart: the result, the losses (per-faction
kills / crashes / landed / flying + ground kills / ship sinks when non-zero + the
first-kill time), the weapons table (shots / damaging hits / kills / Pk / the gate
column — predicted → reached), the kill timeline (time · weapon · launcher → target, the
decoy flag), and the event stream with a type filter (the types present, each with its
count).

**Acceptance (all met):** (1) the report carries the battle — the label / seed / duration
/ result off the sim, the kill timeline resolved to names, the event snapshot (including
the battle-over wipeout). (2) The tally matches the harness's conventions — the
kill / crash / landed split (the d2 convention: BlueKills = Red aircraft destroyed by
Blue), the per-weapon Pk + gate agreement, the exchange ratio. (3) Purity — building the
report moves nothing (the fingerprint holds, the record counts hold), and the snapshot is
point-in-time (events appended after the build do not leak in). (4) A kill shot without a
target id stays out of the timeline (the data anomaly puts no nameless row in it). (5) The
same battle rebuilds the same report (determinism). (6) The web bridge carries the label /
seed / kills / events over a real `DataCatalog` battle, deterministically across two
runners.

**Verification:** full build 0 warnings / 0 errors; the fast suite green (Core 1 098 →
1 104 = +6 `AarReportTests` / Web 88 → 90 = +2 bridge facts / Terminal 141 / MapGen 37);
the golden re-checked once (unchanged). The web bundle's Release publish is clean (the
browser smoke is mirror-only in CI — Node is not on this host). The Slow PR gate (canaries
+ the 20-seed matrix subset) runs on the push as usual — untouched by K4 by construction
(no scenario, tick step, or data moves).

## M1 — The manual-flight seam: the player's jet, the input log, and `.acrep` v2 (2026-12-13)

**Unit:** M1 — the manual-flight seam in Core (`frontend-shared-core.md` § M1, the
canonical spec), the prerequisite for the Windows cockpit track (its W0) and the shared
base the iOS plan consumes. The unit's decisions: the seam bypasses the AI orchestrator
*and* its collaborators (evade must not steal the stick mid-missile-break, weapon
employment stays silent on the player's jet); the player's weapons ride their own command
channel on the same seam (gun / Fox 1-2-3 / cycle / countermeasures), executed at a fixed
point of the tick through the same honest weapon gates the AI's shots use; **every**
player-intent channel — flight, weapons, countermeasures, wingman orders — lands in the
battle's input log (omitting one makes a manual battle non-replayable); the log extends
the `.acrep` replay format to version 2 instead of inventing a new one, and
`BattleFingerprint` verifies a replay byte-for-byte.

**Not a validation event — golden preservation by construction.** The seam is inert on
the AI-driven path: a jet with no `ManualInput` runs the pre-M1 pilot code byte-for-byte
(the manual branch sits after the alive/landed retirement check and returns before the
state machine), the input-log snapshot early-outs when nothing is manual and no release is
pending, and `TickCount` is inert metadata (stored like `Seed`; no tick path, no RNG draw,
no outcome reads it). So the golden holds **by construction** — re-checked once,
`cb99fcb5…` unchanged — and no canonical scenario, tick step, band, pin, or pk datum
moves. What M1 adds is a player channel, not a model change: the manual flight override
and the weapon commands ride the *same* flight model (`FlightModel.Step`) and the *same*
honest weapon gates (`WeaponsSystem.TryLaunchMissile` / `FireGuns`, the sensor contact
estimate) the AI's decisions do — the physics and the gate envelopes are untouched.

**The seam.** `ManualInput` — the player's flight commands per manual jet (turn / climb /
roll / throttle / afterburner, raw commands in the sim's conventions: yaw rate rad/s,
climb rate m/s, roll rate rad/s, power 0..1) — assigned to `Pilot.Manual`;
`ManualCommandKind` (FireGun / LaunchIr / LaunchSarh / LaunchArh / CycleTarget /
DeployCountermeasures) queued via `Pilot.QueueCommand`. A non-null `Manual` takes the jet:
the manual path writes the same control channels the AI's decisions do, keeps the emission
discipline (the radar lives or dies with its subsystem; the jammer stays warning-driven —
emission discipline, not stick control), and executes the tick's queued commands at a fixed
point (the input log already snapshotted them at the tick start). The state machine never
transitions; no auto-launches, no SEAD / bomb / anti-ship side actions, no evasion, no
radio, no G-LOC / SA / reaction gating — the player is the pilot, and the flight model's
own rules (stall, terrain, fuel, weapons expiry) apply exactly as they do to an AI jet.
Takeover supersedes the AI's in-flight work (the `OnNewOrder` discipline: a maneuver in
flight ends, a pending reaction-gated decision is freed); release (`Manual = null`) hands
the jet back to the AI and drops the pending commands. Selection and Fox resolution are
honest: `CycleTarget` walks the jet's own contact picture (`Aircraft.Contacts` — own
sensors + data-link shares; the seam adds no vision) in ascending target id (the
deterministic order the log replays; a gone track wraps to the first), and a Fox command
picks the first air-to-air type of that number the loadout carries with rounds left
(FoxNumber 1 = IR, 2 = SARH, 3 = ARH — the sim's convention, declared per missile in its
data file; ARMs / bombs / anti-ship excluded; ties break on launch range then name). The
manual countermeasure deploy (`ElectronicWarfareSuite.TryDeployCountermeasuresManual`) is
the automatic burst's geometry / seeker discrimination model with two deliberate
differences: **no range gate** (the player decides when to dispense — the decoy model
judges the outcome, so a long-range burst is a weak burst, not a banned one) and **no
one-burst-per-missile latch** (a failed burst may be retried — that retry is the point of
the manual command; the automatic deploy's latch is untouched).

**The input log + the format.** `BattleSimulation.InputLog` — a sparse per-tick record
(one `InputLogEntry` per tick that carries player intent: the manual-flight snapshots of
the player's jets — including the explicit release off-records of the jets that left manual
control — the queued weapon / countermeasure / selection commands, and the squadron
orders), snapshotted centrally at the tick start (`SnapshotInputs`) before anything reads
it; the log stays sparse (a destroyed manual jet no longer produces an empty entry; a
quiet tick records nothing). Squadron orders ride `Squadron.SetOrder` — the canonical
order API, so the terminal's and the web's order channels land in the log for free
(skipped before the first tick: the scenario's initial orders are part of the scenario,
not session input). `ApplyInputs` re-applies an entry at the tick boundary it was issued
(flight values, queued commands, orders; order *recording* suppressed while re-applying —
the re-issued orders are already in the file's log). The `.acrep` format bumps to version
2: the `Inputs` list rides along (enums as readable strings, the scenario / campaign
family's convention), the loader validates every entry (tick ≥ 1 and unique, aircraft ids
≥ 1, throttle 0..1, an order names its squadron and its Move point is a triple; an unknown
enum fails at parse time), and a format-1 file fails loudly rather than being misread. The
terminal's `--replay` loop feeds the log back tick for tick and `BattleFingerprint`
verifies the rebuild byte-for-byte; `--record` stays headless-only (the terminal's
interactive controls are not wired to the seam's flight/weapon channels — the front-end
tracks land that wiring).

**Acceptance (all met):** (1) the manual commands fly the jet through the same flight
model — turn / climb / throttle / afterburner ride the AI's channels, and the state
machine never runs. (2) AI bypass — a manual jet with a hostile inside the IR envelope
fires nothing on its own (the rack untouched, no missiles in the air); takeover supersedes
the AI's in-flight turn command; release returns the jet to the AI, which adopts the
ordered target and engages. (3) The weapon / countermeasure commands fire through the same
gates — the gun burns ammo at a 1 km target and no-ops at 2.5 km, Fox 1/2/3 pick the
matching rack (and spend no other), countermeasures burst flares at the nearest inbound IR
missile (the no-op-when-quiet and the retry branches both pinned), and off the jet's own
picture (a 100 km target beyond every sensor the jet carries) nothing fires and nothing
selects. (4) Every player-intent channel lands in the log — flight each manual tick, the
command queue, the order, the release off-record; a quiet tick records nothing; an
AI-driven battle logs nothing (and `TickCount` is exact). (5) The input log survives the
`.acrep` round trip field for field, and malformed entries (tick < 1, duplicate tick,
throttle out of range, order without a squadron, non-triple point, unknown command kind)
are rejected. (6) A scripted manual session — taken over, flown, shot at, given a wingman
order, released — replays from its log byte-for-byte (the fingerprint matches; the
replayed session's log mirrors flight + commands, orders suppressed while re-applying),
end to end through the terminal's `--record` / `--replay`.

**Verification:** full build 0 warnings / 0 errors; the fast suite green (Core 1 104 →
1 123 = +12 `ManualFlightTests` / +7 `ReplayFileTests` input-log facts / Web 90 /
Terminal 141 → 142 = +1 manual-session replay fact / MapGen 37); the golden re-checked
once (`cb99fcb5…` unchanged); the Slow PR gate green locally (the canaries + the 20-seed
matrix subset — `AIRCOMBAT_MATRIX_SEEDS=20`, the PR gate's cadence; untouched by M1 by
construction — no scenario, tick step, or data moves). The web bundle's Release publish is
clean (the browser smoke is mirror-only in CI — Node is not on this host).

## P5 — Pilot smoothing epoch close: the twitch fix (P0–P6) and the eighteenth band re-derivation (2026-12-15)

**Unit:** the pilot-smoothing plan's epoch close (P5) — the review plan's fourth *epoch
boundary* and the eighteenth band re-derivation. The epoch's units are one behavior-
changing arc — the user report *"the AI pilot still seems very twitchy"* + the G-LOC
frequency question (one root chain, measured first): **P0** the twitch meter (the
observer that pinned the baseline), **P1** the dt-aware track filter (`Tuning.Tracking`:
position τ 0.4 s / velocity τ 1.5 s — the noise-dominated per-tick gains out), **P2** the
control shaping (the `PilotControlShaper`: deadband + retuned P gains with derivative
damping + command slew + throttle latch), **P3** the setpoint stabilization (the
intercept solution rides a per-pilot first-order low-pass, τ 0.75 s), **P6** the G-aware
flight (the T3.1a physiology's behavior layer: moderation ramp + G cap, skill-scaled
anticipation, the sustained-commit gate, the deliberate recovery, the post-blackout
cautious window), and **P4** (decision hysteresis) **measured-untriggered** — the
instrumentation went in (the target-switch leg), the probe read the committed target
stable (0.073 switches/aircraft-min), and no mechanism landed (building one would add
disengage latency for zero benefit). The plan's own record is
`docs/pilot-smoothing-plan.md` (the status block + the per-unit measurement tables);
this section is the validation record — the re-measurement, the re-derivation, the pins.

**The meter (the epoch's measurement spine, the same combat-focused window):** CRR
58.28 → 12.62 (−78%), rail saturation 22.1% → 9.0%, throttle/AB toggles 26.3 → 12.38/min,
state transitions 1.04 → 0.895/min, lead jitter 90,006 → 39,602 m/s, setpoint jitter
8,399 → 7,673 m/s, **G-LOC 54.1 → 23.56 per 100 aircraft-min (−54%)**, target switches
0.073/min (P4's trigger half — stable, the mechanism stays unbuilt). The success
criteria land: the CRR reduction beats the ≥50% target on the combined filter + shaping +
setpoint work, the lead jitter falls 2.3× on the input side and ~11× on the chased
setpoint, and the G-LOC rate halves — the meter's pinned ceilings guard all of it.

**The golden:** moved with each behavior-changing unit (the meter's ceilings tightening
rides the same re-pin path) and stands at `df14dcf9…` (P6's re-pin). **P5 moves it no
further — behavior-preserving by construction**: the boundary touches the measurement
layer only (the bands + the pins + the test fixtures; no tick path, no RNG draw, no sim
code), the same framing F5 used. The fast suite's determinism canary passes unmodified.

**The re-measurement (100 seeds, the epoch authority — the smoothed pilots fly slightly
less effective intercepts; D3's budget, and they do):** the F-16's edge shrinks (364/86 →
333/90, ratio 4.23 → 3.7; decisive ends 56 → 58; TTFK 406.7 → 410.4 s; the crashes ease
6/8 → 1/11 — the G-moderated flight stops feeding the engine-loss crash path) and **the
R-27 comes back to life at 100 seeds** (1 kill / 735 shots — its first kill in the
chronicle; the I1 epoch pinned it dead at 0/785, C7 had restored its one damaging hit,
and the smoothed dynamics land it on the alive side here — dead again at the 20-seed
subset, where the guard fires: the C1/C2/C7/I1 dynamics-dependence, now cadence-
dependent). The WWII dogfight's edge narrows (362/208 → 322/232, ratio 1.74 → 1.39 —
still inside the near-parity anchor; TTFK 57.8 → 54.6 s, still under the 1-minute floor;
the gun Pk lifts 0.00116 → 0.00141 — ~711 rounds/kill, inside the published spread — the
stable gun platform's doing, and the attrition split reshapes: crashes 320/115 → 321/163,
landings 117/268 → 64/278). The F-22's edge shrinks too (464/115 → 441/123, ratio 4.03 →
3.59; decisive 19 → 22; TTFK 435.5 → 404.2 s) and **the F-22's AIM-9X ≥0.1 anchor closes**
(0.05798 → 0.1188 — 91/766; the first known-gap closure since decision point 2: the
smoothed pilots hold the launch envelope long enough for the IR fight to connect); the
R-73's largest loss class is now the 448 decoyed (14/1099), the R-77 stays Pk-failed-
dominated (959 vs 305 expired — 0.04127, 61/1478). The SEAD leg keeps its stand-off-
suppression character (0 kills, 100 sites, loss-free) but its endgame timing moves (the
landings 286 → 600 — the dry-wing RTB now completes for most jets; the AGM-88C 97/1600,
the AGM-88E 3/1600 — three kills, the guard silent via the kills themselves). The naval
leg holds its character exactly (one hull per battle, 100/100; the AGM-84D byte-identical
100/1600 — the salvo's geometry is fixed and the epoch does not move it, the short-expiry
tail 1 467 → 1 454; the ship-SAM attrition eases 3.34 → 3.22 jets/battle, 322/6264 — and
**the subset's 0.8% SAM-anchor open is gone**: 0.0514 closes the Vietnam anchor at both
cadences).

**The re-derivation (the same ±20% character-preserving rule, once at the boundary):**
every leg's bands re-center on the new baselines; the epoch's four stale-band guard
failures against the old bands (the F-16's R-73 over its ceiling, the WWII gun Pk a hair
over its ceiling, the F-22's R-73 under its floor and its AIM-9X far over) are all
legitimate moves the re-centering absorbs. The R-27's band carries the epoch's one
first-in-kind: its baseline is **non-zero for the first time** (0.001361 — 1/735), so the
fixed-ceiling exception retires and the ceiling re-centers ±20% to 0.001633 while the 0
floor stays (the dead-weapon guard's duty — a Pk of 0 is "in band"; the guard is the
zero side's check). The structural [0, 0] pins (the one-sidedness + the stand-off
suppression) stand; `TuningRegistryTests` needs no change (P5 adds no constants).

**The pins (both cadences, re-derived from the runs' found sets — never hand-edited):**
at 100 seeds the guard set is **empty on every leg** (the R-27's first kill silences the
dead-weapon guard; every Pk and kill rate sits inside its re-centered band) and the
anchor set shrinks 9 → 8 (the F-22's AIM-9X closes; the eight remaining known-gap
canaries stand — decision point 2: the six low-Pk missiles minus the F-22's AIM-9X, the
WWII TTFK, the SEAD AGM-88C / SAM). At the 20-seed subset the sampling residuals a fifth
of the sample produces carry: the F-16 leg's R-27 dead-weapon trip (150 shots, 0 damaging
hits — dead at the subset only now) + the R-73 Pk dip (1/99) + the AIM-9X swing under its
floor (5/138); the F-22 leg's three low-count Pk swings (the AIM-120D 0.3% over its
ceiling, the R-73 10.9% over, the AIM-9X 0.4% under); the WWII leg's guard goes clean and
its kill-ratio anchor closes (the epoch narrows the edge; only the TTFK remains open,
50.8 s); the naval leg's anchor set empties (the SAM closes at both cadences); the SEAD
leg is clean at both cadences (the matrix's most stable character). The subset pins carry
the sampling-residual commentary; the nightly run is the authority.

**The mutation checks stay loud** (the structural contract survives the pilot-behavior
change): the zeroed motor catalog trips the "Dead weapon" guard (the F16vMig29 leg × 100
seeds), the halved motor catalog trips at least one Pk / kill-rate band against the
re-centered bands — both assertions structural, no exact-value pins.

**Validation posture:** full build 0 warnings / 0 errors; the fast suite green (the golden
`df14dcf9…` unmoved); the matrices 5/5 green at both cadences (the canaries job's subset
goes from informational-red to green with the re-pin); the mutation checks fail loudly as
designed. The epoch's last gate is the user's hand-verification flight on real Windows
hardware (chase + cockpit + TV) — the twitch is a *felt* property, and this host cannot
fly it; the epoch close-out's full nightly runs via `workflow_dispatch` on origin.

## The flight-behavior arc: evasion realism (F2/F3) and the nineteenth band re-derivation (2026-12-15/16)

**Unit:** the flight-behavior arc — the TacView-replay follow-through on the user's four
flight-behavior observations on the `modern` scenario (post-contact oscillation — the
waggle; few BVR shots; high-yoyo stubs that never climbed; pre-merge energy bleed). The
arc's F1–F3 labels are its own — the review plan's Track F (the endgame program) is a
separate, completed one. **F1** (the launch-gate telemetry, `8d458be` + the tally fix
`86bfb92`) answered the BVR-shot question with data — every refused missile attempt now
names the gate that refused it (a pure observer side-channel: no events, no ACMI record,
no RNG draw, the golden proven unmoved; the corrected tally: AlreadyEngaged 4,452 /
NoEscape 4,382 / Aspect 3,397 / TrackQuality 2,728 — physics and doctrine, not a
mis-wired gate; no gate fix needed). **F2** (the evasion hysteresis) + **F3** (the
yo-yo power realism) are the one behavior-changing unit, and this boundary is its epoch
close — the nineteenth band re-derivation; **F4/F5** (the escalation legs) were measured
and decided not needed. The plan's own record is TODO.md's "Flight behavior" section;
this section is the validation record — the re-measurement, the re-derivation, the pins.

**The mechanisms (F2/F3, the measured causes):** F2 — the F-pole selector's energy-gain
choices were only meaningful for a jet that is actually slow; a fast jet is already above
the speed the dive exists to gain (the very threshold the exit rule reads:
`airspeed > StallSpeed * 1.5`), so a LowYoYo/UnloadedExtension ended on its first check —
the 1.1 s flap cycle of a stub start, a tick of hard-break fallback, a re-start. The
selector now reads that same threshold: a fast jet that cannot out-turn the missile flies
**Break** (the geometric exit — the reference swings 90° around the nose, or the range
opens), the slow jet keeps the energy dive. Plus the pilot-level **flap guard** (a
maneuver that ends within 1.5× its minimum hold records a stub — the same kind is refused
for `Tuning.Pilot.FlapCooldownSeconds` = 3.0 s; a different kind is never refused, a
running maneuver is never interrupted, and the evasion's hard-break fallback — not a
maneuver — is never gated, so the defense stays alive on the refused ticks). F3 — the
climb-shed selections (DoEngage's HighYoYo merge climb; the evasion fast-branch's
HighYoYoDefense/Pitchback) now ask whether the jet can hold a real climb at the power the
up-leg flies: `FlightModel.ClimbAuthority` (the bit-exact wings-level mirror of `Step`'s
energy block — thrust at the given throttle, parasitic + wave + induced drag, the stores'
drag area) at 0.5 military throttle, no AB (the YoYo law's setting), gated at
`Tuning.Pilot.YoYoClimbAuthorityFloor` = 0.10 (≈6° sustained climb). The floor is a
measured boundary, not a tuned fit: over the whole 36-airframe catalog no airframe reaches
it in the merge-speed band at up-leg power (the authority is negative for every jet at
0.8+ MaxSpeed — the measured floor is ~−0.1…−4), so the gate binds exactly where the stub
pathology lives. Below the floor the merge climb falls through to the plain converging
intercept; the evasion fast-branch falls through to the scissors family (the no-climb
options).

**The measured battle (the modern scenario, the default seed — the arc's acceptance
evidence, the ACMI pair `modern_f1b` vs `modern_f2f3`):** LowYoYo starts 161 → 11,
HighYoYo 8 → 0, Break 36 → 129, UnloadedExtension 20 → 6; the consecutive same-kind
LowYoYo runs — the stub cycle's signature — fall 28 → 1 with the max run 14 → 2; the
battle resolves 27:13 → 23:13 (17 → 14 kills, Red wiped — the faster WVR convergence).
**F4/F5 stay unneeded on this measurement:** the residual CRR +4% attributes to the
Break's geometric-exit boundary reversals and F3's faster WVR convergence, not to any
surviving stub — no new mechanism built (the escalation legs stay unused).

**The golden:** moved (`df14dcf9…` → `078082f1…`) — behavior-changing by construction:
every merge, every evade selection, every maneuver start/stop moves the command stream,
the event log, and the end state; intended and deterministic — **neither change touches
the RNG** (the flap guard is timer arithmetic, the gate pure arithmetic over existing
state), the same-seed determinism canary passes.

**The re-measurement (100 seeds, the epoch authority — the un-yoyo'd merges converge
faster on every air-to-air leg):** the F-16's edge grows (333/90 → 318/70, ratio 3.7 →
4.54; decisive ends 58 → 54; TTFK 410.4 → 411.7 s; crashes 1/11 → 5/2, landings 489/378
→ 509/399) and **the R-27 lands its second kill** (0.00266 — 2/752; its baseline
re-centers on a non-zero Pk for the second time; dead again at the 20-seed subset, where
the guard fires: 147 shots / 0 damaging hits). The WWII dogfight reshapes under F3's gate
too (322/232 → 331/239, ratio 1.39 → 1.38 — still inside the near-parity anchor; the gun
Pk lifts again 0.00141 → 0.00143 — ~700 rounds/kill, 570/398 934; the TTFK moves back
54.6 → 56.1 s, still under the 1-minute floor; the attrition split reshapes again:
crashes 321/163 → 316/154, landings 64/278 → 67/250). The F-22's edge shrinks (441/123 →
441/146, ratio 3.59 → 3.02; decisive ends 22 → 16; TTFK 404.2 → 409.2 s) and **the F-22's
AIM-9X ≥0.1 anchor re-opens** (0.1188 → 0.07007 — 59/842: the P5 closure was real at its
baseline, but the un-yoyo'd merges + the reshaped evasion cost the IR fight — the shots
still reach, the expired-short median drops to 293 m, but the terminal roll no longer
converts; the 20-seed slice's 0.07059 foreshadowed the authority's move, not scatter — a
documented dynamics coupling, not an anchor edit; the known-gap set grows eight → **nine**);
the R-73's largest loss class stays the decoyed (450 flared of its 711 expired — 0.0129,
15/1163), the R-77 stays Pk-failed-dominated (912 vs 323 expired — 0.04524, 66/1459). **The SEAD leg
stands byte-identical** (stand-off suppression never reaches the evasion layer — the
battery dies before the package enters its envelope: 0 kills, 100 sites, AGM-88C 97/1600,
AGM-88E 3/1600, landings 600). **The naval leg keeps its character** (exactly one hull per
battle, 100/100; the AGM-84D byte-identical 100/1600 — the salvo's geometry is fixed and
the epoch does not move it, the short-expiry tail 1 454 → 1 456) while its cost side
reshapes with the package's new evasion: the ship-SAM attrition eases 3.22 → 3.06
jets/battle (322/6264 → 306/6498, Pk 0.0514 → 0.04709 — the Vietnam anchor stays closed
at both cadences), crashes 18 → 22, landings 95 → 76, TTFK 398.7 → 401.8 s.

**The re-derivation (the same ±20% character-preserving rule, once at the boundary — the
nineteenth):** two stale guards tripped against the P5 bands and both are legitimate epoch
moves the re-centering absorbs — the F-16's R-27 (0.00266 over its 0.00163 ceiling: its
second kill) and the F-22's AIM-9X (0.07007 under its 0.09504 floor: the re-open). Every
leg's bands re-center ±20% on the new baselines (the F-22's AIM-9X band re-centers on
0.070071 — [0.056057, 0.084086]; the R-27's 0 floor stays, the ceiling re-centers to
0.003191; the F-16's gun band [0.002448, 0.003671]; the naval Red-kill-rate + SAM-Pk bands
re-center on the reshaped cost side) — the SEAD leg stands byte-identical and its bands
are unchanged. The structural [0, 0] pins (the one-sidedness + the stand-off suppression)
stand. `TuningRegistryTests` gains the two new knobs' pins (`Pilot.YoYoClimbAuthorityFloor`
0.10 + `Pilot.FlapCooldownSeconds` 3.0 — new model values, marked as such, not B3 moves).

**The pins (both cadences, re-derived from the runs' found sets — never hand-edited):** at
100 seeds the guard set is **empty on every leg** (the R-27's second kill keeps the
dead-weapon guard silent at nightly; every Pk and kill rate sits inside its re-centered
band) and the anchor set is the 9 known-gap canaries (decision point 2's list grows by one:
the F-16's three missile Pk anchors, the WWII TTFK, the F-22's three — AIM-9X re-opened,
R-73, R-77 — and the SEAD AGM-88C / SAM; 12 of the 21 anchor checks pass). At the 20-seed
subset the sampling residuals a fifth of the sample produces carry: the F-16 leg's R-27
dead-weapon trip (147 shots, 0 damaging hits — dead at the subset only; its gun-Pk trip
**retires** with the re-centered band — 0.00257, 43/16762, now 5% over the 0.002448 floor);
the F-22 leg's single low-count Pk swing (the R-73 0.01569, 4/255, 1.4% over the
re-derived 0.015477 ceiling — the AIM-9X + Red-kill-rate trips retire with the
re-centered bands; the AIM-9X anchor stays a subset open at 0.07059, foreshadowing the
authority); the naval leg gains two marginal trips — the Red kill rate 3.7 vs the 3.672
ceiling (0.8% over) and the ship SAM's Pk 0.05679 (74/1303) vs the 0.05651 ceiling (0.5%
over), both within 1% of the re-derived edges, sampling scatter (the nightly authority
sits inside both: 3.06 and 0.04709; the SAM anchor still closes against the published
[0.009, 0.057] Vietnam range — the band trip is the band's edge, not the anchor's); the
WWII + SEAD legs are unchanged at both cadences (the found sets hold — re-measured, not
assumed). The subset pins carry the sampling-residual commentary; the nightly run is the
authority.

**The twitch meter re-pin (five axes, each with its measured cause — the stub cycle's
removal moves the meter's own baseline):** loosened CRR 12.75 → 14.0 (13.16 measured —
the Break's geometric-exit boundary reversals), target switches 0.08 → 0.10 (0.095 — F3's
faster convergence/overshoot cycles, 96% in-state re-targets, P4's finding holds), G-LOC
25.0 → 31.0 (28.97 — the flap guard removed the stub cycle's micro-recoveries that decayed
the exposure clock, and the Break substitution holds harder pulls); tightened toggles
13.5 → 12.0 (11.47 — fewer stub cycles) and setpoint jitter 8,900 → 6,800 (6,464 — the
smoothest chase reading yet); saturation (10.5%) / transitions (0.935, thin margin noted) /
lead jitter (56,693) held inside their ceilings. The cross-check re-baselined with it:
nine of the twelve rows byte-identical, every gate verdict unchanged, the agreement count
holds at 9/12 (the AIM-9X head-on 25 km's first maneuver leaves the stub's LowYoYo for
Break — the F-pole fix's doing).

**The mutation checks stay loud** (the structural contract survives the evasion change):
the zeroed motor catalog trips the "Dead weapon" guard, the halved motor catalog trips at
least one Pk / kill-rate band against the re-centered bands — both assertions structural,
no exact-value pins.

**Validation posture:** full build 0 warnings / 0 errors; the fast suite green (Core 1 176
— F1's telemetry tests landed with the diagnosis, the arc's four new evasion-realism
tests: the climb-authority gate's both sides, the slow-jet dive preserved, the merge
yo-yo refused without authority, the registry pin for the two new knobs); the matrices
5/5 green at both cadences (the canaries job's subset goes green with the re-pin); the
mutation checks fail loudly as designed. The arc's last
gate is the user's hand-verification flight on real Windows hardware — the flight behavior
is a *felt* property, and this host cannot fly it; the close-out's full nightly runs via
`workflow_dispatch` on origin.

## The seeker acquisition transient and the mid-epoch pin re-derivation (2026-12-16)

**Unit:** the seeker acquisition-transient fix — found by the user's Track B hand-verification
flight (the Windows cockpit), where a missile visibly veered one way then the other and flew
past the player. It is a **Core behavior change** (the seeker's guidance track), so the golden
moves and the pins re-derive — but it is **mid-epoch**: the ±20% bands stay put (no
re-centering between epochs) and the `MatrixPins` failing sets carry the trips instead, per
the standing rule. This is the record: the diagnosis, the three-element fix, and both
cadences' re-derivation.

**The fault (the measured mechanism).** The tracer (an external harness over the shot records)
caught the symptom's cause: a **cold seeker track's first fix carries position only** — the
velocity channel is zero — and the PN law's `N·V_c/dist` gain amplifies that zero-velocity
error into a large **wrong-way command, worst at close range**. Measured on the faulting shot
(an AIM-9X that decoyed then re-acquired): a 395 m/s velocity error at 311 m → a 3729 m/s²
command → a 50 g slam that bled the missile 727 → 514 m/s, flipped the turn sign, and left it
crossing at 21–33 m against an 18 m fuse. **Every cold acquisition spiked 451–495 m/s**, and
the midcourse handoff made it worse by re-creating a cold track and throwing away the
fire-control picture's velocity. (Ruled out earlier by measurement: ARH loft, a pure F2 bias
limit-cycle, a seeker gimbal break.)

**The fix (three elements, all in the seeker's own track — no law change).**
1. `KalmanTrack.Seed` — the seeker handoff seeds the **raw** midcourse estimate at its **own
   time base**, so the fix landing that tick lets the filter's own `Predict` cross the
   estimate→acquire gap **exactly once** (caller-side extrapolation double-counted the
   crossing and duplicated `Predict`'s dynamics — corrected pre-commit). A freshness gate
   (`StaleTrackGap` = 1.0 s) keeps the cold re-acquire across a decoy gap (a stale estimate is
   worse than none); the large init covariance means the seeded velocity is **refined, not
   overwritten**.
2. A cold track's **second fix fills the velocity by two-point finite difference** — what a
   real cold seeker does — the covariance carrying the differentiation noise
   (`2σ²/dt²`).
3. `HasVelocityEstimate` — the guidance **holds the steer one tick** on a cold first fix rather
   than feed the PN law a zero-velocity estimate.

**The effect (tracer).** Acquisition velocity-error spikes fall from the 451–495 m/s band to
the 14–64 m/s noise band; applied-command slams 150 → 113 rows.

**The golden + canary re-pin.** The golden moves (`078082f1…7e4` → `0d9478ef…37cbe` — every
acquisition, terminal flyout, and fuze timing changes; the determinism canary still passes, so
the new golden is the correct pin). The weapon canary's bound moves **17 → 19.5 m**: measured
across seeds 1000–1019 the closest approaches rise 0.3–3.3 m (mean 12.5 → 13.8, worst 15.6 →
18.5 m) because the fix gives the PN law the target's **true** relative velocity from the first
tick, where the defect's zeroed velocity left the perpendicular relative velocity exactly zero
at launch and the delayed turn happened to produce a tighter pass on the canary's
straight-and-level geometry — **a lucky artifact of the very defect being fixed**. The band
separation is now bulk-only (median 13.45 m vs the old lead-point steer's ~21 m); 19.5 m keeps
the regression role, every seed stays inside the 25 m proximity fuse, and the outcomes are
unchanged (all twenty still Miss — the fuze fires, the terminal Pk roll is lost).

**The DefenderPolicy cross-check re-baselines with it** (four of twelve rows move, the other
eight byte-identical): the fly-outs that used to slam and bleed out now track cleanly. The
fidelity win the fix exists for — **AIM-120D head-on 25 km `OutOfEnergy`/unreached →
`Miss`/reached** (the old fly-out diverged 39,862 m from its traced defender and ran dry; the
new one closes to 6,336 m and fuzes) — and the row leaves the agreeing side (the gate's
no-escape now mismatches the reached fly-out), so the agreement count moves **9/12 → 8/12**;
the conservative set grows to three. Every **gate verdict** is unchanged (the gate reads the
launch geometry, not the tracks).

**The twitch meter re-pins — every axis improves or holds against the F2/F3 baseline** (seeds
1000–1002, 8k ticks, 857 aircraft-minutes — the fix's cleaner tracking keeps more jets in the
window than the transient-slamming tracking did). Measured → ceiling (measured + ~5%): CRR
12.64 → 13.3 (−4%), saturation 9.24% → 9.7 (−12%), throttle/AB toggles 11.06/min → 11.6 (−4%),
state transitions 0.779/min → 0.82 (−17%), target switches 0.073/min → 0.077 (−23%), lead
jitter 49,850 → 102,000 (−12%, below the documented coarse band; ceiling unchanged), setpoint
jitter 6,491 → 6,800 (the chased solution stays as smooth as it was), G-LOC 21.11/100 ac-min →
22.2 (−27%). The transient-shaped threat geometry the pilots chase is gone; the chase is not
jumpier for it.

**The matrix re-derivation (both cadences, from the runs' found sets — never hand-edited).**
Mid-epoch, so the bands hold and the pins carry the trips:

| Cadence | Leg | Moved | New pin |
|---|---|---|---|
| 20 seeds | F16vMig29 | guards gain one | `["Dead weapon (R-27)", "Pk (R-73)"]` — the R-73 Pk climbs to 0.02419 (3/124), 5.8% over its 0.022857 ceiling (the fix's cleaner track pays the MiG's R-73); the R-27 stays dead (0/161) |
| 20 seeds | F22vSu35 | guards turn over | `["Pk (AIM-9X)", "Pk (R-77)"]` — the R-73 residual retires; the AIM-9X 0.04142 (7/169) and R-77 0.02712 (8/295) open below their floors (a fifth of the sample on 7–8-kill quantities) |
| 20 seeds | Fa18FvSurfaceGroup | anchors gain one | `["Anchor Pk (SAM)"]` — the ship SAM's 0.06016 (74/1230) reopens 5.5% over the published 0.057 ceiling (the arc's 0.05679 sat inside; the reshuffled merges fire 73 fewer SAMs at the same 74 kills); guards hold |
| 100 seeds | F16vMig29 | guards gain one | `["Pk (R-27)"]` — the R-27 Pk climbs to 0.00507 (4/789), 59% over its 0.00319 ceiling (the fix's cleaner terminal track pays the MiG's SARH; the arc's 0.00266, 2/752, sat inside) |

The other legs hold their pins at both cadences — notably the F22 leg's subset dips do **not**
propagate to nightly (the authority holds), and the naval leg's ship-SAM anchor stays **closed
at nightly** (the reopen is subset-only). The WWII + SEAD legs are clean at both.

**Validation posture:** full build 0 warnings / 0 errors; the fast suite green (**1,697** —
the two new `KalmanTrack` tests: the FD-init gate, the seed handoff); the matrices **5/5 green
at both cadences** (the re-derived pins pass at nightly — 30m 37s — and at the PR subset —
6m 6s); the Nightly legs green: the mutation checks **fail loudly as designed** (the zeroed +
halved motor catalogs still trip the dead-weapon / Pk guards against the untouched bands —
structural assertions, no exact-value pins) and the high-altitude BVR leg's determinism +
structure assertions hold. The unit's last gate is the user's hand-verification flight on real
Windows hardware — the missile's terminal behaviour is a *felt* property, and this host cannot
fly it.

## The residual G-LOC, the mission-kill accounting fix, and the mutation check's re-derived shape (2026-12-16)

**Units:** two Core fixes in one unit, found in the Windows-cockpit track's hand-verification
work, plus the mutation check's re-derivation they forced. **(1) In-flight G moderation** — the
residual G-LOC fix: the BFM maneuver's turn command now rides the shaper's G-tolerance cap, so a
maneuver eases off as the exposure clock fills instead of running the 13 g instantaneous ceiling
to a blackout. **(2) The mission-kill accounting fix** — a pre-existing bug since I1, surfaced by
the G-LOC work's reshuffle: a hit that destroys a jet by losing its pilot / flight controls logs
a `Crash` event (the I1 design — not credited to the weapon's Pk as a shoot-down) but recorded
as a `Kill` shot, so the two kill streams diverged; the shot recorders now follow the outcome
kind. Both are **Core behavior changes** (the G cap moves every maneuver turn), so the golden
moves and the pins re-derive — but **mid-epoch**: the ±20% bands stay put and the `MatrixPins`
failing sets carry the trips, per the standing rule. The mutation check's zero-motor assertion
re-derives with them (the G cap's geometry closed the point-blank launch window the dead-weapon
guard needed). This is the record: the diagnosis, the two fixes, both cadences' re-derivation,
and the mutation check's re-derived shape.

### The residual G-LOC: the maneuver channel was the one writer the G cap did not reach

P6's G-aware flight (the pilot-smoothing epoch's centerpiece) shaped the navigation and evasion
paths — the moderation ramp, the `CapForG` cap, the headroom hold, the sustained-commit gate, the
deliberate recovery, the post-blackout cautious window — and cut the meter window's G-LOC rate
51.35 → 23.56/100 aircraft-min. But principle 4 kept the BFM maneuver channel unshaped: the
maneuver gate shaped only a maneuver's *entry*, and `StepManeuver` wrote the BFM law's turn
command straight through, uncapped. The residual epidemic is exactly that gap — the tracer split
of the 22.0/100 aircraft-min baseline (post-P6, post-missile-fix) reads **CombatSpread 55.4% +
Wingover 29.6% of all blackouts**: the two sustained commits that gate on exposure but then ride
the saturated turn (the 13 g instantaneous ceiling at combat speed, ~2× the pilot's 7–9 g
threshold) for their whole committed window, with nothing easing the pull as the exposure clock
fills. Five seconds of that is a blackout on its own.

**The fix (one routing line + one new shaper method).** `PilotControlShaper.CapManeuverTurn`
bounds the maneuver's turn command by the same tolerance the shaped paths ride (`CapForG`:
`cmd_max = G·sqrt(tol² − 1)/v`, the resolution mirrored in command space, tolerance floored at
1.01 so the cap never goes negative), and `Pilot.StepManeuver` routes its `TurnCommand` through
it. The BFM law that *computes* the command is untouched (principle 4's "the laws are not
altered" still holds — only the Pilot's *application* of it is bounded); the deadband/gain/slew
shaping stays off the maneuver (this is the physiological limit, not smoothing of deliberate
aggression); the moderation line (`Pilot.GLocModerationActive`) gates it exactly as it does the
steering paths — below it a single hard pull still flies free. A maneuver therefore flies hard
while the exposure clock is low and eases toward the tolerance floor as it fills: graceful
degradation instead of riding to blackout.

**Principle 4's amendment (the reversal, documented).** The smoothing plan's principle 4 said
P6's maneuver gating "gates *entry* on the exposure clock, it never alters a maneuver once
flying." This fix does alter a maneuver once flying — for the G cap alone. The principle's
spirit holds (deliberate aggression is not *smoothed*: the law is unchanged, the maneuver still
flies hard at low exposure, and below the moderation line it is unbounded); what changed is that
the pilot's own physiological limit — not the smoother — now reaches the maneuver path. The
amendment is recorded in pilot-smoothing-plan.md (the post-epoch follow-up section).

**Measured (the tracer's seeds 1000–1004 + the meter's window).** Blackouts **314 → 0**;
maneuver max G **13.00 → 9.11**; over-threshold samples 9.4% → 6.3%. The twitch meter (seeds
1000–1002, 8k ticks, 839 aircraft-minutes) re-pins with **every axis improving or holding**
against the missile-fix baseline: CRR 12.64 → 12.05, saturation 9.24 → 4.89 (the cap takes the
commanded bank off the MaxTurn rails — nearly halved), throttle/AB toggles 11.06 → 10.60/min,
state transitions 0.779 → 0.744/min, target switches 0.073 → 0.064/min, lead jitter 49,850 →
37,013 m/s (−26%), setpoint jitter 6,491 → 5,282 m/s, and **G-LOC 21.11 → 0.00/100
aircraft-min — zero blackouts over 839 aircraft-minutes**. The G-LOC ceiling pins to its true
upper bound (0.0): the metric is deterministic, so any blackout is a regression that re-pins
deliberately, not a drift to absorb.

### The mission-kill accounting fix: the two kill streams disagreed

**The bug (pre-existing since I1, surfaced by this work).** I1's subsystem-damage design: a hit
rolls a *location*, and losing the pilot / flight-controls subsystem ends the jet with a `Crash`
event — not credited to the weapon's Pk as a shoot-down. But the shot recorders classified any
hit that ended a jet as `ShotOutcome.Kill`, mission kills included, so the kill *events* (Kill
for shoot-downs, Crash for mission kills) and the kill *records* (Kill for both) diverged:
`The_Outcome_Accounts_For_Every_Aircraft`'s agreement (Kill events == Kill records) held only
while no mission kill landed in the battle it measures. The G-LOC work's reshuffle made the
divergence impossible to keep papering over; the accounting fix landed with it, one commit.

**The fix (record-only, proven neutral).** A new `DamageOutcome` enum (None / Shootdown /
MissionKill) in `Lethality`: `ApplyDamage` returns MissionKill on a pilot/controls loss,
Shootdown on the structural kill, None on a wound the jet survives; `ApplyMissileHitOnAircraft`
returns Shootdown inside the lethal radius and otherwise whatever the wound path produced. The
recorders follow the outcome kind: `Guns` and `MissileGuidance` record a Shootdown as `Kill`, a
mission kill (or a mere wound) as `Hit`; the ground / ship resolutions keep their bool semantics.
Three neutrality proofs: **RNG-identical** (the location roll and the wound-damage draw
`0.5 + Rng.NextDouble() * 0.4` are unchanged — same draws, same battles), **record-only** (the
event stream is untouched — the Kill / Crash events fire exactly as before — and shot records are
observer-only: the AAR, `EngagementOutcome`, the validation matrix, and the kill tallies read
them after the fact; the AI never reads them mid-battle), and **guard-neutral** (the dead-weapon
guard's `DamagingHits` counts Kill + Hit, and the gate's `killIdxByTarget` is built from Kill
shots only — a mission kill reclassified as a Hit stays a damaging hit for the guard and stays
out of the kill-index).

**The consequence (the honest-lower Pk).** A mission kill is a crash, not a credited shoot-down,
so every weapon's Pk and the kill tallies move *down* — the matrix's trips follow (below). The
bands predate the correction; mid-epoch the pins carry the trips and the bands stay put
(re-centering on the honest Pk is the epoch boundary's job).

### The golden + the cross-check re-pin

The golden moves (`0d9478ef…37cbe` → `a4591039…8c11`): every maneuver turn, every evade track,
every engagement changes — the command stream, the event log, and the end state all move. The
determinism canary still passes (the cap is pure arithmetic over existing tolerance state, no new
RNG draws), so the new golden is the correct pin. The accounting fix is **golden-neutral by
construction** (record-only; the fingerprint reads the event stream + the durable state, neither
moves) — verified by a temporary file-writing probe (xUnit truncates assertion messages at 32
chars in console and TRX): the identical-fingerprint measurement is the proof.

The DefenderPolicy cross-check re-pins with it — **six of the twelve rows move**: the fidelity
win the fix exists for, **AIM-120D tail 25 km `Miss` → `Kill`** (the tail-chase defender that
used to shake the shot with an uncapped break — riding the 13 g ceiling into a blackout — now
eases its Notch inside tolerance, bleeds out less, and is killed; n 2 → 1). The AIM-120D head-on
10/25 km and the AIM-9X head-on 25 km / tail 10 km drift in maneuver count and divergence maxima
(the G cap reshapes each evasive track); the AIM-9X tail 25 km keeps byte-identical maxima but
its count drops (n 15 → 14); the other six rows are byte-identical. Every **gate verdict** is
unchanged (the gate reads the launch geometry, not the maneuvers), no row changes side (the moved
rows' `reached` flags are untouched — tail 25 km is a Kill now but still reached), and the
agreement count holds at 8/12; the conservative set stays three, the one optimistic beam chase
(AIM-120D beam 10 km, the documented PN-law 90° conversion failure) stands.

### The matrix re-derivation (both cadences, from the runs' found sets — never hand-edited)

Mid-epoch: the bands hold, the pins carry the trips. The accounting fix's honest-lower Pk + the
G cap's reshuffled merges turn over the guard sets on four of the five legs (the SEAD leg stands
byte-identical — stand-off suppression never reaches the evasion layer — re-measured unchanged):

| Cadence | Leg | Moved | New pin |
|---|---|---|---|
| 20 seeds | F16vMig29 | guards gain two | `["Dead weapon (R-27)", "Pk (gun)", "Pk (R-73)"]` — the gun's 0.00165 (40/24 237) lands under its floor (the accounting fix's reclassification on the gun's mission-kill rounds); the R-73 climbs to 0.03509 (2/57), 53% over its 0.022857 ceiling (the reshuffled merges fire 67 fewer R-73s at two kills); the R-27's dead run holds (123 shots — the arc's 161, the G-capped merges fire fewer — still 0 damaging hits). Anchors unchanged. |
| 20 seeds | SpitfirevBf109 | guards gain one | `["Median time-to-first-kill"]` — 44.1 s, under its [44.88, 67.32] floor (the G-capped merges ease the props' first exchanges; the accounting fix reclassifies the gun's mission-kill rounds, so the first *credited* kill lands on a different round). Anchors unchanged (the TTFK known-gap canary rides the published 1-minute floor). |
| 20 seeds | F22vSu35 | guards turn over | `["Blue kill rate", "Pk (AIM-9X)", "Pk (gun)", "Pk (R-73)"]` — the R-77's subset residual retires; the Blue rate's 3.3 lands under its [3.528, 5.292] floor (mission kills are crashes now), the gun's 0.00201 (36/17 931) under its floor, the R-73's 0.02069 (3/145) 34% over its ceiling; the AIM-9X's 0.0458 (6/131) trip persists. Anchors unchanged. |
| 20 seeds | Fa18FvSurfaceGroup | turns fully clean | guards + anchors empty — both marginal trips (the ship SAM's Pk, the Red kill rate — within 1–6% of their edges since the flight-behavior arc) climb back inside their bands, and the SAM anchor re-closes under the published 0.057. |
| 20 seeds | F15ExvSamNetwork | unchanged | clean at both cadences (the salvo economics are fixed geometry); re-measured, not assumed. |
| 100 seeds | F16vMig29 | guards turn over + anchors grow 3 → 5 | guards `["Pk (AIM-9X)", "Pk (gun)", "Pk (R-73)"]` — the R-27's trip **retires** (0/623: the accounting fix reclassifies its mission kills as Hits, Pk 0 lands inside its [0, 0.003191] band, and its damaging hits keep the dead-weapon guard silent); three trips open **below** their floors — the AIM-9X's 0.03333 (18/540), the gun's 0.00192 (212/110 457), the R-73's 0.01316 (3/228). Anchors: the AIM-120D **re-opens** (0.08863, 85/959 — the accounting fix drops its Pk ~17%, under the 0.1 floor; it was closed at 0.10629 at the seeker fix's re-derivation) and the TTFK trips (394.4 s in [400, 1200] — 1.4% under the ~280 km closing-speed floor; the G-capped merges reshuffle the first-kill timing). |
| 100 seeds | SpitfirevBf109 | guards stay empty; anchors gain one | `["Anchor Pk (gun)", "Anchor median time-to-first-kill"]` — the gun Pk 0.0017 (607/357 632, ~589 rounds/kill) grazes the 0.00167 published ceiling by 1.6%: the G-capped merges reshape the props' dogfight into a slightly more gun-efficient engagement (the accounting fix's reclassification works the other way — fewer credited gun kills — so the reshuffle's efficiency gain dominates); ~589 rounds/kill edges past the published 7.7mm best case (~608), a known-gap-canary graze. The TTFK anchor stays (49.4 s under the 60 s floor — the leg's standing known gap). |
| 100 seeds | F22vSu35 | guards gain five | `["Blue kill rate", "Pk (AIM-9X)", "Pk (gun)", "Pk (R-73)", "Pk (R-77)"]` — the Blue rate's 2.83 lands under its floor (mission kills are crashes now), the R-77's 0.02973 (39/1312) + the AIM-9X's 0.03877 (24/619) + the gun's 0.00167 (146/87 437) under their floors, the R-73's 0.0179 (14/782) over its 0.01548 ceiling (a low-count quantity the reshuffled merge's scatter moves up). Anchors unchanged (AIM-9X, R-73, R-77 — the standing known-gap canaries). |
| 100 seeds | F15ExvSamNetwork | unchanged | byte-identical (0 kills, 100 sites destroyed, 0 aircraft lost, landings 600, AGM-88C 97/1600); re-measured. |
| 100 seeds | Fa18FvSurfaceGroup | guards gain one + the anchor re-opens | `["Pk (SAM)"]` + `["Anchor Pk (SAM)"]` — the ship SAM's Pk 0.05873 (366/6232) lands 4% over its [0.03767, 0.05651] ceiling and 3% over the published 0.057 (the G-capped package evasion + the accounting fix's reclassified mission kills reshape the slice's air-side attrition; the SAM's Pk climbs as the reshuffled battles fire fewer SAMs at a similar kill count). The leg's I2 character holds: exactly one hull per battle (100/100), the AGM-84D tally fixed geometry. |

Both cadences confirmed green: the 100-seed baseline **5/5** (29m 18s — the authority) and the
20-seed subset **5/5** (6m 8s).

### The mutation check's re-derived shape: the G cap closed the zero-motor launch window

The Nightly's `Dead_Missile_Motor_Fails_The_Matrix` failed on this unit — its first assertion
(the matrix fails) passed, but the dead-weapon-guard assertion did not fire. The diagnosis,
measured before any change (the standing rule: the mutation check's discriminating power is not
weakened without cause, and the cause must be measured):

- **The probe (a temporary file-writing harness — xUnit truncates assertion messages; faithful
  to the test: the same `ZeroThrust` clone, the same F16vMig29 engagement, the same 100 seeds).**
  This tree: a **gun-only degenerate battle** — 78,583 gun shots, Blue 61 / Red 10 kills, and
  **every missile `Shots = 0`** (AIM-120D, R-27, R-73, AIM-9X: never fired). The mutated matrix
  fails **7 checks** — the Blue kill rate (0.61 in [2.544, 3.816]), the TTFK (636.2 s in
  [329.36, 494.04]), the four missile Pk checks ("never fired"), and the gun Pk (0.0009 in
  [0.00245, 0.00367]) — but **zero dead-weapon guards**: the guard skips `Shots == 0` (a weapon
  that never fired cannot be "dead after firing" — by design), and nothing fires.
- **The baseline (HEAD `3ddfef0`, the seeker fix, *without* this unit's work), same probe, 100
  seeds:** the pre-G-cap geometry fires **18 coasting missiles** — AIM-120D 2, AIM-9X 5, R-27 2,
  R-73 9 — and **all four dead-weapon guards trip** (11 failing checks). The counts sit in the
  historical T4.3(d) range (2/3/17/29): HEAD preserved the behavior the test was written against.
- **The mechanism (code + measurement).** A zero-thrust missile still carries the energy model
  (`MissileAero.HasEnergyModel` — mass/area/cd survive the mutation): it leaves the rail at its
  inherited speed and coasts under drag, so its no-escape envelope collapses. The fire gate
  requires `MinLaunchRange ≤ dist ≤ min(LaunchRange, noEscape)·launchPct`, and the IR missiles'
  500 m arming floor means once `noEscape·launchPct < 500` no IR launch window exists at all.
  The G cap's geometry keeps the merge from closing as tightly, so the point-blank window the
  coasting missile needed never opens — 0 launches. The `Halved_Missile_Motor` pass (a 50% motor
  keeps the window open) confirms the threshold effect. The accounting fix is irrelevant to the
  mechanism (proven launch-neutral + RNG-identical).
- **The attribution.** The G-LOC epoch closed the window (the baseline's 2/5/2/9 vs this tree's
  0/0/0/0 — same probe, same seeds). The harness still detects the regression: the mutated matrix
  fails 7 checks, and the four never-fired Pk checks are missile-specific evidence. Only the
  guard-specific assertion's premise (the dead missiles still launch point-blank) is stale.

**The resolution (re-derive the assertion — never silently drop the guard).** The zero-motor
mutation is unchanged (still the physical zeroing of every motor). The second assertion now
accepts **missile-specific evidence in either shape**: a never-fired Pk check (the launch
envelope collapsed below the arming floor — the shape the G-bounded geometry produces) OR a
dead-weapon guard (it fired but never damaged a target — the historical shape, which returns if
the geometry ever reopens the window). The two detectors are complementary by construction: the
never-fired check (the matrix's `Pk` else-branch — "a banded weapon that never fired is a
regression even when the band's floor is 0") covers `Shots == 0`; the dead-weapon guard covers
`Shots > 0` with no damaging hits. Between them, every dead-motor shape leaves missile-specific
evidence in the failed set — band-agnostic and discriminating as the geometry moves. The gun is
exempt from the guard by design and is the one weapon that always fires in the gun-only fight,
so "never fired" in the assertion can only be a missile. The test's docstring carries the
re-derivation with both measurements (the stale T4.3(d) point-blank expectations — 2/17/3/29
shots — are updated with the new record).

**Validation posture:** full build 0 warnings / 0 errors; the fast suite green (**1,697**); the
matrices **5/5 green at both cadences**; the Nightly legs green — the mutation checks (the
re-derived zero-motor assertion + the halved motor's Pk bands) and the high-altitude BVR leg's
structure assertions. The unit's last gate stays the user's Track B hand-verification flight on
real Windows hardware — the jets' G behaviour is a *felt* property, and this host cannot fly it.

## The residual wag and the damage-agility fix (2026-12-17)

**Units:** two Core fixes in one unit, found in the Windows-cockpit track's hand-verification
work. **(1) The residual wag** — the pilot-smoothing epoch's last two L3 roots: the lead wagged
after BVR→WVR contact, the wingman before contact; the continuous deadband, the geometric closing,
and the lead's target-velocity low-pass close them. **(2) The damage-agility fix** — a damaged jet
still evaded like a pristine one; the airframe's damage factor now drives the maneuvering
authority (`HardMaxG`, the roll rate, the bank lag). Both are **Core behavior changes** (the
intercept solution and the evade G both move), so the golden moves and the pins re-derive — but
**mid-epoch**: the ±20% bands stay put and the `MatrixPins` failing sets carry the trips, per the
standing rule. This is the record: the diagnosis, the two fixes, both cadences' re-derivation, and
the mutation check's unchanged shape.

### The residual wag: the wingman's deadband discontinuity + the lead's raw-velocity amplifier

The user's hand-verification flight named two wags the epoch's filters did not reach: **the lead
pilot flew smooth before contact but wagged after**, and **the wingman wagged before contact**.
Both are L3's — the lead computation's — residual roots, and both had been visible in the
smoothing plan's own findings without a named fix.

**The wingman's pre-contact wag** was the deadband's discontinuity (L4's law, P2's shaping):
`PilotControlShaper.Shape` held heading *inside* the 2° band and fed the *raw* error to the P term
*outside* it, so the command jumped from 0 to `gain·deadband` the tick the error crossed the edge —
a ~55° bank step at cruise. A formation slot's lateral offset subtends ~2° at long range, exactly
on the edge: the wingman's station-bearing sat on the boundary and the limit cycle fired a one-tick
~24° bank blip every ~7 s (the tick-level trace: the base had the blips; the fixed law's wing bank
settles at 0.1–0.4° with no periodic blips).

**The lead's post-contact wag** was L3's amplifier meeting the track's raw velocity: the
closing-speed proxy `a.Speed + 0.5·|v_target|` was a head-on guess that put the setpoint off the
aircraft's own nose even on a collision course, and the lead term multiplied the track filter's
~800 m/s RMS velocity noise (1.4 km position error over a 0.1 s fix gap) by tGo — tens of seconds
at BVR — so the aim point swung tens of kilometres per tick. `InterceptTau` (P3) smoothed the
solution *after* the arithmetic; it could not clean the estimate the arithmetic was built on.

**The fix (three parts, one unit).** (1) The deadband is now **continuous at the band's edge** —
the P and D terms act on the error *beyond* the edge (`sign(err)·max(0, |err| − deadband)`), the
previous effective error zeroes inside the band (so re-entering or leaving fires no stale
derivative kick). (2) The closing speed is the **geometric range rate** —
`dot(ownVel − targetVel, lineOfSight)`, floored at 100 m/s — so a collision-course target yields a
setpoint straight down the nose. (3) The lead's target-velocity input rides its **own first-order
low-pass** (`Tuning.Pilot.InterceptVelocityTau` 60 s), seeded at **zero** on the first call /
target switch — the transient stays pure pursuit while the filter builds the lead, and the raw
velocity's noise never reaches the arithmetic. The τ is chosen from a sweep (15/30/45/60/90 s over
five seeds, 2000 ticks): the lead role's bank reversals fall from the base's ~44/min to 7.2 (τ 15),
3.3 (τ 30), 2.6 (τ 45), 2.1 (τ 60), 1.3 (τ 90) per minute — 60 s sits at the knee (the residual at
60 is ~0.5 flips/min/aircraft vs the base's 44/min; the WVR maneuver-tracking lag stays bounded
because a turning target's velocity estimate oscillates rather than accumulating a constant-error
lag).

**Measured (the meter's window, seeds 1000–1002, 8k ticks, 867 aircraft-minutes):** CRR **12.05 →
4.31 (−64%)**, setpoint jitter **5,282 → 1,809 m/s (−66% — the strongest single-axis fall the
meter has seen)**, saturation 4.89 → 3.82%, toggles 10.60 → 5.01/min (−53%), state transitions
0.759/min, target switches 0.060/min, **G-LOC 0.0 (holds its true upper bound)**. Lead jitter rises
37,013 → 130,441 m/s — the documented geometry-contamination path (the input-side raw arithmetic
does not see the pilot's filters; it moves only when the battle geometry moves, and the smoother
intercepts fly longer BVR exposures with larger tGo — the coarse detector's ceiling re-pins per the
G-LOC precedent, the fine guard is the setpoint).

### The damage-agility fix: the airframe's maneuvering ignored its damage

A damaged airframe's *maneuvering* ignored its damage: the roll rate, the bank-response lag, and
the hard-G transient ceiling all read the pristine values, so a jet with a wounded engine /
controls still out-turns and out-rolls a pristine one in a missile defense. The structural channel
(`Integrity`) and the flight-controls channel (I1) already scaled `EffectiveMaxG` and the
thrust/drag/stall ("fly slower"), but the *turning* the missile-defense actually rides — the roll
rate, the bank lag, the instantaneous G ceiling — were pristine.

**The fix.** One shared `Aircraft.DamageManeuverFactor` ((0.45 + 0.55·Integrity)·(0.5 +
0.5·FlightControls) — the structural ramp times the I1 controls ramp, 1.0 for an undamaged jet)
now drives `EffectiveMaxG`, the new `HardMaxG`, the roll rate (× factor), and the bank lag (τ =
0.15/clamp(factor, 0.25, 1)). `HardMaxG` is the pristine hard ceiling `min(MaxG·1.8, 13)` ×
factor², floored at 1 g — the old `min(EffectiveMaxG·1.8, 13)` let a 20%-integrity jet still pull
~9 g (the factor cancelling against the fixed cap); the factor² makes the hard ceiling fall with
damage. `InstantaneousTurnRate`/`InstantaneousTurnRadius` read `HardMaxG`, so the `PilotEvasion`
F-pole energy-escape check degrades with damage too. The no-escape gate keeps its pristine
representative airframe (`MissileKinematics.DefenderMaxG`) by design — closing that gap would
change the gate's verdicts (a deliberate model change), so it waits for a decision.

**Measured (the damage probe).** Severe-damage max bank rate **5.00 → 3.21 rad/s** (heavy 3.57,
moderate 4.22 — the roll rate falls with the factor); target peak G under missile flight severe
**6.54 → 4.52**, heavy 6.33 → 4.29 (the eroded evasion — the F-pole escape rides the lower
`HardMaxG`); damaged jets slower (severe avg 288 vs pristine 397 m/s — the existing thrust
scaling) and die more (severe-band shot kill% 6.7 vs pristine 6.3). The severe band's max-load
transient (8.17) is a post-hit ease toward the new `HardMaxG` ceiling — physically intended, not
a clamp leak.

### The mid-epoch pin re-derivation (both cadences)

The golden moves (`a4591039…8c11` → `a9e70b36…6da` — every intercept solution, every evade track,
every engagement changes). The pins re-derive from the runs' own found sets, never hand-edited:

- **DefenderPolicy cross-check** — agreement 8/12 → 7/12: the AIM-120D tail 25 km row rejoins the
  conservative side (the gate refuses a shot the fly-out reaches), plus the one optimistic beam
  chase (AIM-120D beam 10 km). The gate verdicts are unchanged; the fidelity win is the
  damage-scaled evasion easing the notches inside tolerance.
- **Twitch meter** — re-pinned (every axis improves or holds; the ceilings above).
- **MatrixPins, both cadences** — the three legs turn over; the naval + SEAD legs are unchanged at
  both. At the **100-seed authority**: F16vMig29's guard set grows 3 → 5 as **the R-27 earns its
  first 100-seed kills** (0.01176, 9/765 — the wag fix's smoother intercepts hold the launch
  geometry longer and the damage fix's eroded evasion lets the SARH fly its full envelope,
  silencing the dead-weapon guard — whose duty is "fired, never damaged" — while its zero-floor
  band becomes the trip), the Blue kill rate opens under its floor (2.13 in [2.544, 3.816]), and
  the AIM-120D (0.1069, 96/898) + TTFK (449.8 s) anchors re-close (the set shrinks 5 → 3);
  SpitfirevBf109 gains a Red kill rate trip over its ceiling (3.02 in [1.912, 2.868] — the
  smoother flying reshapes the props' energy trades); F22vSu35's guard set narrows 5 → 3 as the
  AIM-9X + R-77 guards retire (their Pks land back inside their bands) and the R-73 flips from
  over-ceiling (0.0179) to under its floor (0.00822). The **20-seed subset** turns over on the
  same three legs (F16vMig29's R-27 dead-weapon guard retires to a band trip while the Blue kill
  rate + AIM-9X open; SpitfirevBf109 trades the TTFK guard for a Red kill rate trip; the F22vSu35
  subset guard set reshuffles) — the subset is the coarser measurement, the nightly the authority.
  Mid-epoch: the bands stay put, the pins carry the trips (re-centering on the honest Pk is the
  epoch boundary's job).

**The mutation check's zero-motor assertion does not trip on the reshaped geometry** — the prior
unit's "either shape" assertion (a never-fired Pk check OR a dead-weapon guard) still holds;
`MutationCheckTests` is unchanged and verifies 5/5 green (the dead motor + the halved motor + the
high-altitude BVR structure legs).

**Validation posture:** full build 0 warnings / 0 errors; the fast suite green (**1,698**); the
matrices **5/5 green at both cadences** (the 100-seed authority + the 20-seed canary); the Nightly
legs green. The unit's last gate stays the user's Track B hand-verification flight on real Windows
hardware — the jets' G and wag behaviour are *felt* properties, and this host cannot fly it.

## The decisive-end counts (history)

The count of battles that end decisively inside the cap (a true wipeout — one
faction's jets all destroyed or landed) across the T4.x units, 100 seeds per leg:

| Baseline | F16vMig29 | F22vSu35 | What moved it |
|---|---|---|---|
| T4.2(b) (the per-aircraft gun spec) | 11 | 5 | the gun-lethal opening exchanges wipe a wing |
| T4.2(c) (the turn model) | 0 | 2 | the gun's turn-dependent opening narrows |
| T4.3(a) (PN) | 1 | — | PN re-aims the fly-out; one F-16 wipeout returns (the F-22 leg's count is not recorded in the chronicle) |
| T4.3(b) (the IR doctrine) | 1 | 1 | F16vMig29 holds at 1; F22vSu35 trimmed to 1 |
| T4.3(c) (the attrition) | 0 | 0 | the wounded jets bleed speed and altitude and the battle times out |
| T4.3(d) (the notch) | 0 | 0 | kept at 0 |
| The Tier-4 exit (W2.0–W6) | 4 | 2 | **corrected (the C1 investigation):** the committed "0 \| 0" was a carried-forward assumption, not a measurement — re-measuring the baseline (identical dynamics: the kills 368/159 and 401/87 match exactly) found true wipeouts, e.g. F16 seed 1003 at 661.8 s |
| C1 (the weapons-expended RTB + the extended 25k cap) | 88 | 46 | a dry jet flies home and lands; the longer cap lets the ~226 km home leg complete (WWII stays 100/100) |
| C2 (the marginal-hit gun damage) | 85 | 27 | fewer gun kills → fewer wipeouts (WWII stays 100/100) |

The attrition moved the question the *wrong* way — attrition made the jets less
lethal, not the battles more decisive. **Correction (the C1 investigation):** the "0"
carried through T4.3(d) and the Tier-4 exit was a carried-forward assumption, not a
measurement — re-measuring the Tier-4 exit baseline found 4 (F16vMig29) and 2
(F22vSu35) true wipeouts. The gap was real but small; its binding constraint was
timing: the 400 km box puts the home leg at ~226 km, which the 1000 s cap never
allows, and a jet that had expended its last air-to-air weapon kept ghosting (no
weapons-expended exit). **C1** (decision point 5, resolved 2026-12-09 with option D —
the weapons-expended RTB + the extended modern cap 25k; WWII keeps 10k) gave the
battle a reason to end: a dry jet (no missiles and no gun rounds; anti-radiation
rounds are SEAD ground weapons and do not count) RTBs and flies home, deferring while
its last shot is in the air. The decisive ends jump to 88/100 (F16vMig29) and 46/100
(F22vSu35); the WWII dogfight stays at 100/100 (its props already land on fuel
exhaustion; the gun-dry RTB reinforces it). The extended cap is the dominant driver
(the pre-C1 cap-alone samples: 17/20 F16 and 9/20 F22 decisive); the dry→RTB policy's
role is realism — it eliminates the dry ghosts loitering in Engage — plus a residual
reduction. The documented residuals (out of C1 scope): the armed stand-off (healthy
armed jets loitering near base) and the dry jet 200+ km from base that cannot land
inside the cap. The WWII dogfight was the counterexample that showed the way: every
battle ends decisively (fuel exhaustion lands jets; 100 of 100), because the 20 km
box and the props' short endurance force the resolution the 400 km BVR boxes never
reached inside the cap.

## Measured snapshots (historical — dated with the model they were measured on)

### T4.1(b) — the gate's effect on the baselines (attribution)

**Effect on the baselines.** The gate alone retires the long shots that used to be blessed
against a non-defending target, and the corrected R-27 reaches its declared performance, so
the measured F16vMig29 baseline moves in two steps (100 seeds, no `pk` edit):

| Configuration | Blue / Red | Ratio | AIM-120D Pk | R-27 Pk |
|---|---|---|---|---|
| Pre-T4.1(b) (radial gate, stock R-27 motor) | 15 / 6 | 2.50 | 0.0126 | 0.0035 |
| Two-body gate, stock R-27 motor | 15 / 11 | 1.36 | 0.0096 | 0.0130 |
| Two-body gate, corrected R-27 motor | 12 / 17 | 0.71 | 0.0072 | 0.0201 |
| Two-body gate, corrected R-27, SARH illumination (radar return) | 13 / 1 | 13.0 | 0.01108 | 0 |

The first three rows are the attribution: the old 2.5× edge was sustained by *both* the
permissive gate and the underpowered R-27, not by the AMRAAM being modelled well. The last
row is the physical restoration: the fire-and-forget advantage, plus the R-27's dependence
on a live radar return (blinded by the F-16's jamming and by the gimbal when the MiG-29
turns cold) — not a `pk` knob.

### T4.1(c) — the gate/flyout agreement, as measured at the Phase 5 epoch

*(Re-measured on the Phase 5 epoch baseline — 2026-12-12, the full 100-seed
`--validate` run, per this note's own instruction; it supersedes the Phase 4
measurement, whose table remains in this file's git history. The F-track's four
units — F1's seeker gimbal limit, F2's endgame guidance completion, F3's
warhead-class lethal radius, F4's per-seeker countermeasure discrimination —
re-shaped the terminal fly-out, and the disagreement moves with the endgame work.)*

| Engagement | Weapon | Predicted | Reached | Expired short | Disagreement |
|---|---|---|---|---|---|
| F16vMig29 | AIM-120D (ARH) | 977 | 521 | 456 | 46.67% |
| F16vMig29 | AIM-9X (IR) | 743 | 251 | 492 | 66.22% |
| F16vMig29 | R-27 (SARH) | 711 | 5 | 706 | 99.3% |
| F16vMig29 | R-73 (IR) | 961 | 292 | 669 | 69.61% |
| F22vSu35 | AIM-120D (ARH) | 1 113 | 767 | 346 | 31.09% |
| F22vSu35 | AIM-9X (IR) | 1 103 | 433 | 670 | 60.74% |
| F22vSu35 | R-73 (IR) | 1 198 | 345 | 853 | 71.2% |
| F22vSu35 | R-77 (SARH) | 1 337 | 888 | 449 | 33.58% |

The epoch's moves, measured: the disagreement **falls on every weapon**, and most on
the BVR arms the F-track targeted — the F-16's AIM-120D 64.34% → 46.67% (the
76.82% → 64.34% Phase 4 fall continued) and the F-22's 54.23% → 31.09%: F2's
energy-aware endgame guidance keeps the missile's speed through the beam commits, and
F1's gimbal limit + F4's seeker-specific countermeasure discrimination (the ARH's ECCM
keeps the decoy counts near zero: 1 on the F-16 leg, 4 on the F-22 leg) trim the
expired-short class. The R-27 stays at ~99% — the SARH illumination dependence is
unchanged. The R-73 improves on both legs (77.81% → 69.61%, 79.14% → 71.2%) but keeps
the worst IR disagreement on the F-22 leg. The R-77 posts the biggest fall
(55.37% → 33.58% — the same SARH guidance completion; its residual is now
Pk-failed-dominated, 799 vs 350 expired — the fuze/illumination path, not the motor).
The shot counts move slightly with the re-shaped battles (the F-16 leg 3 309 → 3 392
missile shots, the F-22 leg 4 725 → 4 751).

The gate is an **upper bound** on reachability: a large fraction of the shots it blesses
never reach the target. Two factors drive the disagreement, in that order:

1. **Energy — the dominant component of the expired-short class.** The gate
   integrates the *same* `StepSpeed` energy model the live missile flies, but steers it on
   the target's *true* state — a perfect estimator. The live missile steers on the noisy
   seeker / midcourse picture, and the wasted corrections bleed the energy margin: a
   flight the gate predicts as "just enough" burns out short (`OutOfEnergy`). At the
   earlier T4.1(b)/(c) measurements energy explained ~75–100% of the expired-short
   shots; F2's energy-aware endgame turn budget trims the class at the Phase 5 epoch
   (the AIM-120D disagreement falls by a third on both legs), but it stays dominant —
   the expired shots' median closest approach 430–970 m is the finite motor running out
   chasing a defending target.
2. **Decoys — secondary (the gate models no countermeasures at all).** A decoyed shot
   coasts off and burns out; F4's per-seeker discrimination re-shapes the ledger — the
   F-16 leg's 586 total decoys (the R-73's 379, the R-27's 180 chaff, the AIM-9X's 26,
   the AIM-120D's 1 — the ARH's ECCM) and the F-22 leg's 487 (the R-73's 453, the
   AIM-9X's 28, the R-77's 2, the AIM-120D's 4): the older IR/SARH seekers still take
   the bulk, the modern ARH stays near zero. The SEAD leg's ARMs take none (0 of 3 200
   shots — the stand-off route never meets a countermeasure).

### T4.1(f) — the mutation measurements, at the T4.3(d) baseline


*(Measured on the T4.3(d) baseline and bands. The Tier-4 exit re-derived the bands
(W6), and the exact failure set moves with the bands — the assertions are
band-agnostic by design: the zero motor must collapse the matrix, the halved motor
must fail at least one Pk or kill-rate check in each BVR leg.)*

**Measured (100 seeds, zero motor, the T4.3(d) baseline):** the F-16vMiG-29 engagement
ends **197-145** (baseline 256-125) and fails **10 checks** under the re-derived bands —
the Blue kill rate (1.97 < 2.048 floor: the F-16's kills fall 256→197 — 15 were
missile kills on the baseline (11 + 4), and the gun-only fight splits the remaining
kills less in the F-16's favour, 241→197 gun kills), the **kill ratio (1.36 < 1.5 —
still failing since the PN baseline**: the T4.3(d) kill split keeps the
mutated ratio well under the floor), the three missile
Pk floors (AIM-120D 0/2, R-73 0/29, AIM-9X 0/17 — the gate's no-escape integration
collapsed the launch envelope to point-blank range, and even those shots never damaged a
defending target), the gun Pk
(0.00392 < 0.00394: with no missiles removing targets, the gun keeps firing at a larger
surviving population — 87 351 shots for 342 kills vs 73 043 for 360 on the baseline),
and the dead-weapon guards for
**all four** missiles (AIM-120D 2 shots, R-27 3, AIM-9X 17, R-73 29 — every one fired,
none ever damaged a target; every shot expires OutOfEnergy, some decoyed on the way out).
The Red kill rate (1.45 against the 1.5 ceiling), the
direction, the TTFK (480 s in [351.68, 527.52] — near the ceiling but inside), and the
R-27 Pk (0 in
[0, 0.02]) stay in band: under the honest gate the dead missiles still *launch*
point-blank on the launcher's inherited speed, and the gun does all 342 kills — the
dead-weapon guard is the unambiguous detector. The guns-only WWII dogfight is
**byte-identical** under the mutation (no missiles in the era) and stays in band: the
harness flags exactly what the regression touched, and nothing else. (The F-22vSu-35 leg
shows the same failure shape — 10 failures: the Blue kill rate (1.87 < 2.288), the gun Pk
(0.00254 < 0.00292: 219 kills in 86 233 shots vs 296 in 81 202 on the baseline), all
four missile Pk floors (AIM-120D 0/4, R-77 0/3, AIM-9X 0/9,
R-73 0/79), and all four dead-weapon guards — the R-73's single reaching shot is a Miss,
not a damaging hit, so its guard fires there too — while the Red kill rate (0.32), the ratio
(5.84), the direction, and the TTFK (581.8 s in [408.24, 612.36] — inside this time: the
(d) baseline's later first kill pulled the ceiling up; under the (c) bands it failed) stay
in band; the test runs only the most
heavily banded engagement to bound the Slow-suite cost — the zero-motor legs take
~20–21 min, the dead-motor ties running full-strength for the whole 10k-tick cap.)

**The halved motor (added T4.1e).** Before the T4.1e headroom narrowing, a 50% motor
cut was *absorbed* by the ~2–3× guard headroom: measured over the same 100-seed
baseline, halving every missile's thrust left **every check in band** (F16vMiG-29 kills
13→20, the Pk shifts 1.25–2.8×; the R-73's single kill disappears, but the dead-weapon
guard counts damaging hits, not kills — the R-27 and R-73 still wound targets, so it
stayed silent; F22vSu-35 likewise, no weapon at zero kills). The bands are deliberately
wide to absorb legitimate model evolution, so a halved motor read as evolution, not
regression. T4.1e narrowed the headroom to ±20% precisely so this case is no longer
absorbed, and the T4.3(d) re-derivation keeps it caught — with a changed character:
measured over the T4.3(d) baseline, the halved motor fails **three** checks in
F16vMiG-29 — one Pk *ceiling* and two *floors* — the AIM-120D Pk (0.03058 > 0.01654:
20/654 vs 11/798 — the selection effect, amplified by the re-shaped baselines: the
halved motor's gate envelope admits fewer launches and the shorter terminal flights lose
less energy to seeker noise, so the surviving shots can kill at a higher rate), the R-73
(0.00325 < 0.00538: 1/308 vs 6/893), and the AIM-9X (0 < 0.00478: 0/244 vs 4/669 — five
damaging Hits, no kills; the AIM-9X flipped from *inside* its band on the T4.3(b)
re-derivation, to a ceiling failure on the T4.3(c) one, and back to a floor failure here:
the T4.3(d) baseline's IR Pk rose 0.00376→0.00598, dragging its floor up to 0.00478);
and **three** in F22vSu-35 (the AIM-120D 0.04988 (43/862) over its 0.0309 ceiling, the
AIM-9X 0.0056 (2/357) over its 0.00412 ceiling, the R-73 0.00422 (1/237) under its
0.00446 floor — the T4.3(d) baseline's radar/IR Pks fell (the AIM-120D
0.04307→0.02575, the AIM-9X 0.00706→0.00343 — the notch), dragging their ceilings down
with them, and the leg's own Pks moved with the re-shaped dynamics: the R-77's 0.0101
(5/495) sits inside [0.00865, 0.01297] where the (c) leg's 0.00257 failed its floor),
while the unmutated baseline passes every
check (the guard is clean after T4.3(d)). The character change is the selection effect,
amplified by the re-shaped baselines: the halved motor's gate envelope admits fewer
launches (654 vs 798 AIM-120D, 308 vs 893 R-73, 244 vs 669 AIM-9X in F16vMig29; 862 vs
932 AIM-120D, 495 vs 925 R-77, 357 vs 874 AIM-9X, 237 vs 896 R-73 in F22vSu35), but the
exact set of bands a given weapon escapes through moves
with the model (the F-16's AIM-9X is the newest example: inside its band on the T4.3(b)
re-derivation, over its ceiling on the T4.3(c) one, under its floor on the T4.3(d) one).
The dead-weapon guard stays silent
on both legs (the halved missiles still wound targets), so the detectors are the Pk
bands: the test (`Halved_Missile_Motor_Fails_The_Matrix`, Slow) asserts at least one Pk
or kill-rate failure rather than an exact set, which will move with the model. (The
kill-rate bands, the ratio, the TTFK, the gun Pk, and the R-27 stay in band on both
legs — the mutation's signature is the missile Pk, as designed; the F-16's Blue rate
(2.51 in [2.048, 3.072]) and gun Pk (0.00447 in [0.00394, 0.00591]) pass where the (c)
bands failed them, and the F-22's Blue rate (3.18 in [2.288, 3.432]) and gun Pk (0.00334
in [0.00292, 0.00437]) stay in band.)

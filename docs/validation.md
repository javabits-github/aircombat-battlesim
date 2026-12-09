# Validation harness (T3.5)

The validation harness answers one question: **do the canonical engagements play out
the way the airframes should?** It runs each defined matchup over 100 seeds, measures
the outcome distribution (kill rates, exchange ratio, time-to-kill, per-weapon Pk), and
compares it against two references (T4.1e split them): the **external anchors** —
published/historical ranges that define where realism says the numbers should be (the
*primary* reference; a value outside one is a model gap to close, the Tier 4 exit
criterion) — and the **regression guard bands** — headroom around the measured baseline
(the *secondary* reference; a value outside one is a regression against the current
baseline). A model change that erases or flips an expected advantage fails the guard;
legitimate evolution inside it does not.

## The canonical engagements

| Name | Era | Blue | Red | Geometry | Character |
|---|---|---|---|---|---|
| `F16vMig29` | Modern | F-16 Fighting Falcon | MiG-29 Fulcrum | 8v8, 400 km box, both engaging the center | BVR: radar range, data link, active vs semi-active missiles |
| `SpitfirevBf109` | WWII | Spitfire Mk IX | Bf 109 G-6 | 8v8, 20 km box, both engaging the center | Guns-only dogfight: no radar, no missiles, no countermeasures |
| `F22vSu35` | Modern | F-22 Raptor | Su-35S Flanker-E | 8v8, 400 km box, both engaging the center | Stealth BVR: ~90× RCS asymmetry, fire-and-forget active |

All three are pure air combat (no ground units or ships) so the matchup isolates the two
airframes and their weapons. Definitions: `src/AirCombat.Core/Validation/CanonicalEngagements.cs`.

## Method

- **Seeds.** Each engagement is run over 100 seeds (1000–1099); every battle is capped
  at the engagement's 10k-tick limit (1000 s at the 0.1 s tick).
- **Determinism ⇒ fixed aggregates.** Each seed's battle is deterministic (the
  determinism canaries pin same-seed ⇒ same battle, across platforms), so the 100-seed
  aggregate is a *fixed* number. Neither reference is a statistical tolerance: the
  anchors are published ranges, and the guard bands are **regression headroom around
  the measured baseline** — wide enough to absorb legitimate model evolution, tight
  enough to catch the balance erasing or flipping.
- **Metrics.** Per battle (`EngagementOutcome`): kills per faction (attributed from the
  diagnostic `Shot` records to the *killer* — the event stream cannot see gun hits), the
  exchange ratio (the d2 convention: 1.0 for 0-0, +∞ for one-sided), time-to-first-kill,
  per-weapon Pk (kills per shot), and the final state (flying / landed / crashed — a dead
  jet no kill shot names is a crash; a landed jet is safe, not a loss). The aggregate
  (`ValidationMatrix`) reduces them over the seeds: kill rates, the aggregate ratio, the
  win/loss/tie distribution (by kills), decisive ends, the median time-to-first-kill
  (over the battles that had kills), and the per-weapon Pk.
- **Decisive ends.** A battle ends early when one faction has no jets *flying* (all
  destroyed or all landed at base). The modern BVR engagements rarely land (the T4.3(c)
  damage abort can fly a wounded jet home, but none lands inside the cap in the
  measurement), so a decisive
  end there is usually a true wipeout (rare before T4.2(b) — BVR kills were too sparse to wipe
  8 jets; the gun-lethal opening exchanges of T4.2(b) wiped a wing in 11 of 100
  F16vMig29 battles and 5 of 100 F22vSu35 battles; the T4.2(c) turn model narrowed the
  gun's turn-dependent opening and the counts fell to 0 and 2; T4.3(a)'s PN re-aimed the
  fly-out and one F16vMig29 wipeout returned; T4.3(b)'s IR doctrine left F16vMig29 at 1
  and trimmed F22vSu35 to 1; T4.3(c)'s attrition dropped both jet legs back to 0 (T4.3(d)
   kept them there) — the
  wounded jets bleed speed and altitude and the battle times out instead of resolving
  (the Tier-4 decisive-end gap, documented, not tuned away)); in the WWII dogfight,
  fuel exhaustion lands jets, so a decisive end usually means one side's air force
  retired to base while the other kept flying.
- **Runners.** `ValidationMatrix` (Core) runs the matrix, `Check`s the aggregate
  against the guard bands, and `CheckAnchors` compares it against the external anchors;
  the Slow tests (unit e) and the terminal's `--validate` mode (unit d) both drive it.
  `ValidationBands` and `ExternalAnchorCatalog` are the single sources of truth for the
  two references.

## Historical expectations

Each baseline is checked against what the matchup *should* do historically — a measured
number that contradicts the expectation is a model question to investigate, not a new
baseline to bless. T4.1e formalized these expectations as the **external anchors**
([below](#external-anchors-t41e)): the qualitative reasoning stays here, the ranges are
pinned in `ExternalAnchorCatalog`.

- **F-16 vs MiG-29 (BVR): a decisive F-16 edge.** The F-16's documented advantages —
  longer radar (120 vs 70 km), the data link, and a fire-and-forget active (AIM-120D)
  against the MiG-29's illumination-dependent semi-active R-27 — should translate into a
  clear lethality edge: the F-16 destroys at least twice as many as the MiG-29, and
  never loses the matchup. (This is the matchup T3.4(d1) corrected; the d2 baseline:
  11 vs 3, ratio 3.67.)
- **Spitfire vs Bf 109 (WWII dogfight): near-even.** The classic balanced air-superiority
  duel: the Bf 109 was faster and climbed harder, the Spitfire turned flatter. Energy
  analyses of the classic matchup find neither side decisive in a balanced engagement —
  exchange ratios cluster near 1:1. Expectation: the ratio stays inside a near-parity
  band, and neither side erases the other.
- **F-22 vs Su-35S (stealth BVR): a decisive F-22 edge.** The F-22's ~90× smaller RCS
  (0.01 vs 0.9 m²) widens its detection range by (0.9/0.01)^¼ ≈ 3.1× (radar range
  scales with RCS to the ¼ power) — it sees and shoots first, with a fire-and-forget
  active, against the Su-35's comparable raw performance. Expectation: a decisive F-22
  lethality edge, in the same shape as the F-16's.

## External anchors (T4.1e)

The anchors are the harness's **primary** reference: published/historical ranges for the
quantities the matrix measures, in `src/AirCombat.Core/Validation/ExternalAnchors.cs`
(`ExternalAnchorCatalog`, one `ExternalAnchors` per engagement). They answer "is the
model realistic?"; the regression guard bands ([below](#the-bands)) answer "did the
model change?" — a measured value outside an anchor is a **model gap to close** (the
Tier 4 exit criterion), while a value outside a guard band is a **regression against the
current baseline**. `ValidationMatrix.CheckAnchors` compares the aggregate against the
anchors: one check per anchored quantity — each anchored weapon's Pk (a weapon that
never fired fails a positive-floor anchor and passes a 0-floor one), the historical
exchange ratio, and the expected time-to-first-kill.

| Engagement | Pk anchors | Ratio anchor | TTFK anchor |
|---|---|---|---|
| `F16vMig29` | AIM-120D, AIM-9X, R-27, R-73: [0.1, 0.8] each; gun [0, 1/200] | ≥ 2.0 (no ceiling) | [400, 1200] s |
| `SpitfirevBf109` | gun [1/4500, 1/600] | [0.8, 2.0] | [60, 300] s |
| `F22vSu35` | AIM-120D, AIM-9X, R-77, R-73: [0.1, 0.8] each; gun [0, 1/200] | ≥ 1.5 (no ceiling) | [400, 1200] s |

The sources:

- **Modern missiles [0.1, 0.8].** Published single-shot kill probabilities: the AMRAAM
  combat record runs ~0.6 (10 BVR kills from 17 shots; later production lots estimated
  above 0.7), the modern IR is modelled at ~0.5 in the ETH *Trends in Air-to-Air Combat*
  report (the AIM-9L), and the Russian missiles (R-27, R-73, R-77) are estimated at
  30–48% against an unengaged fighter (FAS Military Analysis Network). The floor is 0.1 —
  a contested-engagement discount of the published figures (jamming, evasion,
  unfavorable aspect mix), which doubles as the T4.1 acceptance target for the AIM-120D;
  the ceiling is the published high end. A modern missile that kills fewer than 1 in 10
  of its shots in the canonical engagement is below every published reference; one that
  kills more than 4 in 5 is above them.
- **Guns.** The WWII per-round references: ~608 rounds per kill (the Japanese 7.7mm,
  Japanese Army data — the best case; the US survey of the same gun gives 800) to
  ~4,500 (30-caliber combat reports). The modern gun is anchored at [0, 1/200] — *at
  most* as lethal per round as the published Vietnam-era 20 mm references (202 rounds
  for Priester/Pankhurst 1967, F-4C + SUU-16 pod; 300 rounds for Handley 2 Jun 1972,
  F-4E M61A1 against a MiG-19 — the more generous bound), no floor (it is a fallback
  weapon in a BVR engagement; the dead-weapon guard covers the zero-damage side). The
  WWII dogfight's gun is anchored at the full published spread, [1/4500, 1/600].
- **Exchange ratios.** F-16 vs MiG-29: the documented records are lopsided (F-16: 73–81
  confirmed kills for 1–2 losses; MiG-29: 0 kills for 15 losses — migflug; in Kosovo 1999
  F-16/F-15 pilots killed nine MiG-29s, mostly with the AIM-120, and the MiG-29s returned
  no air-to-air kills — AF Historical Studies), so the anchor is ≥ 2.0 with no ceiling
  (a more lopsided win is not a regression). F-22 vs Su-35S has no published combat data
  (the F-22 has no air-to-air combat history); the anchor derives from the documented
  signature physics — the F-22's ~0.01 m² RCS vs the Su-35's ~0.9 m² widens its
  detection range by (0.9/0.01)^¼ ≈ 3.1×, so it sees and shoots first with a
  fire-and-forget active — and the design intent (4th-generation air superiority):
  ≥ 1.5. Spitfire vs Bf 109: the Battle of Britain's claimed ratio was ~1.8:1, postwar
  analysis puts the actual near-parity (~1:1–1.2:1), so the anchor is the near-parity
  band [0.8, 2.0].
- **Time-to-first-kill.** The BVR engagements are convergence-bound (the sides start
  ~280 km apart and close at ~600 m/s combined): the first kill cannot happen before
  ~7 minutes, and a BVR engagement resolves within ~20 minutes (fuel/weapon
  constraints) — [400, 1200] s. The WWII dogfight kills within 1–5 minutes — [60, 300] s.

**Status against the measured baseline** (the 100-seed numbers in
[Measured baselines](#measured-baselines-100-seeds-measured-2026-12-08-after-t43d)):

| Engagement | Failing anchors | Passing anchors |
|---|---|---|
| `F16vMig29` | 5 — all five Pk anchors: the four modern missiles (AIM-120D 0.01378, AIM-9X 0.00598, R-27 0, R-73 0.00672: below the 0.1 floor) and the gun (0.00493 > 1/600 ceiling) | **ratio (2.05 ≥ 2.0 floor — closed by T4.3(d), see below)**, TTFK (439.6 s) |
| `SpitfirevBf109` | 2 — the gun Pk (0.00214 > 1/600 ceiling: the rate-weighted representative round is ~1.3× more lethal per round than the best published WWII figure — new in T4.2(d)) and the TTFK (56.2 s < 60 s floor: the gun-lethal opening exchanges) | ratio (1.34 in [0.8, 2.0]) |
| `F22vSu35` | 5 — all five Pk anchors: the four modern missiles (AIM-120D 0.02575, AIM-9X 0.00343, R-77 0.01081, R-73 0.00558: below the 0.1 floor) and the gun (0.00365 > 1/600 ceiling) | ratio (5.5 ≥ 1.5), TTFK (510.3 s) |

The failing set is the **known gap** (T4.3(d) moved its values but not its shape — and
closed one: the F-16's kill ratio, noted after the list):

- **The eight modern-missile Pk anchors** — unchanged in kind from T4.1/T4.2(a): the
  model's per-shot Pk (0–0.026) still sits an order of magnitude or more below the
  published single-shot Pk (0.3–0.8). T4.3(a) (proportional navigation in the live
  `Steer`) improved the *fly-out* — a high-crossing shot's miss distance falls (~21.5 m →
  ~12.5 m across 20 seeds) — and T4.3(b) (the IR launch doctrine) improved the *IR shot
  selection* — the refused long-range head-on shots were the ones the seeker could not
  have locked, and the surviving IR shots are the better aspects; T4.3(c) (damage and
  attrition) moved the values without the shape — the radar Pk rose (the wounded
  defenders are harder to shake: F-16 AIM-120D 0.00999→0.01864, F-22 0.02146→0.04307)
  while the IR Pk fell (the wounded launchers lose lock aspect and the serviceability
  gate grounds the worst-wounded: F-16 AIM-9X 0.00784→0.00376, F-22 0.02092→0.00706);
  T4.3(d) (beam/notch evasion) beat the radar Pks down on both sides — a defender
  notching a PN missile collapses the radial velocity its seeker needs (F-16 AIM-120D
  0.01864→0.01378, F-22 0.04307→0.02575) — while the IR Pks moved only with the
  re-shaped dynamics, in opposite directions on the two jets (F-16 AIM-9X
  0.00376→0.00598; F-22 AIM-9X 0.00706→0.00343, R-73 0.01086→0.00558) — but the per-shot
  Pk still sits far below the published
  floor: the terminal Pk roll (the stochastic fuze draw) still fails on most shots that
  reach the fuze, and the dominant limiter is the terminal turn budget against a
  defending target, not the guidance law or the launch discipline alone. The R-27 also
  has zero kills (its gate-reach shots wound targets, so it is no longer a dead weapon —
  the T4.2(b) shape of this gap — but it still finishes none). This is the Tier-4 exit
  work: T4.3 is delivered in full ((a)–(d): PN, IR doctrine, attrition, notch) — each
  unit moved the values, not the shape; the terminal Pk roll against a defending target
  is the limiter, and no guidance or evasion unit so far closes it.
- **The two modern gun Pk anchors** — new in T4.2(b): the modelled 20/30 mm rounds
  (0.00493 in F16vMig29, 0.00365 in F22vSu35) are ~2.2–3.0× more lethal *per round* than the
  best published WWII figure that bounds them (1/600). The anchor's "at most as lethal
  per round as the best published figure" premise predates the per-aircraft gun spec —
  a 20 mm round is, historically, far more lethal per round than a 7.7 mm one — so the
  model now honestly exceeds the bound. The anchor is kept (the tier rule: failures are
  documented model gaps, not anchor edits); the question it raises — what a modern gun's
  per-round lethality *should* be anchored to — is a Tier-4 question.
- **The WWII dogfight's TTFK anchor** — new in T4.2(b): 56.2 s (51.1 → 56.1 → 56.2 across
  the baselines) is below the
  1-minute floor ("a dogfight's first kill typically comes within 1–5 minutes"). The
  gun-lethal opening exchanges kill faster than the published norm; this is one of the
  engagement's two residual gaps.
- **The WWII dogfight's gun Pk anchor** — new in T4.2(d): 0.00214 is above the 1/600
  ceiling of the published rounds-per-kill spread — the rate-weighted representative
  round (the T4.2(d) convention: per-pass energy ÷ rounds-per-pass, at the
  largest-caliber barrel's muzzle) is ~1.3× more lethal per round than the best
  published WWII figure (the 7.7 mm at ~608 rounds per kill; the model: ~467). The
  suspect is the crude
  dispersion model (a fixed cone that does not degrade with range the way real gunnery
  does) — a Tier-4 question, like the modern gun anchors above; the anchor is kept (the
  tier rule: failures are documented model gaps, not anchor edits).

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

This is an honest signal, not a defect of the harness — the anchors are informational
until the Tier 4 exit: `--validate` prints them but exits on the guard only, and the
Slow canary (`OutcomeDistributionTests`) asserts the guard — clean after T4.3(d) (the
R-27, the T4.2(b) dead weapon, is live again, below) — while pinning this exact
failing-anchor set, so the moment a future unit closes a
gap the pin fails on purpose and the docs get updated. The Tier 4 exit (roadmap) asks
for the IR/BVR Pk inside these externally anchored bands, with the gate/flyout
disagreement small and reported (unit c delivered the measurement).

## Measured baselines (100 seeds, measured 2026-12-08 after T4.3(d))

| Engagement | Blue kills | Red kills | Kill ratio | Battles W/L/T | Decisive ends | Median TTK¹ | Survivors B/R | Crashes B/R | Landed B/R |
|---|---|---|---|---|---|---|---|---|---|
| `F16vMig29` | 256 | 125 | 2.05 | 68/12/20 | 0 | 439.6 s² | 675 / 544 | 0 / 0 | 0 / 0 |
| `SpitfirevBf109` | 420 | 314 | 1.34 | 59/25/16 | 100 | 56.2 s² | 336 / 369 | 150 / 11 | 171 / 318 |
| `F22vSu35` | 286 | 52 | 5.5 | 83/4/13 | 0 | 510.3 s² | 748 / 514 | 0 / 0 | 0 / 0 |

¹ Median over the battles that had kills.
² The first kill is convergence-bound in the BVR engagements: the sides start ~280 km
apart and close on the center before any shot is possible.

Per-weapon Pk (kills per shot, aggregated over the 100 seeds):

| Engagement | Weapon | Shots | Kills | Pk |
|---|---|---|---|---|
| `F16vMig29` | AIM-120D | 798 | 11 | 0.01378 |
| | AIM-9X | 669 | 4 | 0.00598 |
| | gun | 73 043 | 360 | 0.00493 |
| | R-27 | 602 | 0 | 0 |
| | R-73 | 893 | 6 | 0.00672 |
| `SpitfirevBf109` | gun | 342 830 | 734 | 0.00214 |
| `F22vSu35` | AIM-120D | 932 | 24 | 0.02575 |
| | AIM-9X | 874 | 3 | 0.00343 |
| | gun | 81 202 | 296 | 0.00365 |
| | R-73 | 896 | 5 | 0.00558 |
| | R-77 | 925 | 10 | 0.01081 |

### Reading the baselines

- **F16vMig29 — the edge crosses 2: the notch beat down the radar missiles on both sides.**
  The F-16 edge (ratio 2.05) is still decisive (256 vs 125; 68 of 100 battles won,
  12 lost, 20 tied — it never loses the aggregate) and grew from the T4.3(c) 1.96,
  crossing the documented ≥2× expectation for the first time since T4.2(c) opened the gap
  (the anchor now passes). The notch is the driver: a defender evading a radar-guided
  missile flies its line of sight perpendicular, the radial velocity the PN seeker needs
  collapses, and the radar-missile Pk fell on both sides (the AIM-120D 0.01864→0.01378,
  17/912→11/798) — so the battles lean on the guns and the total kills fell on both sides
  (327/167 → 256/125). The IR Pk is untouched by the mechanism (a defender does not notch
  a heat seeker) and moves with the re-shaped dynamics: the AIM-9X rose (0.00376→0.00598,
  3/797→4/669 — a chaotic downstream effect of the fewer radar kills), the R-73 held
  (0.00667→0.00672, 7/1 049→6/893), and the R-27 is still not a dead weapon (0 kills in
  602 shots, but its gate-reach shots wound a target — the dead-weapon guard stays
  silent). The gun Pk dipped (0.00577→0.00493: 467→360 kills in 80 872→73 043 shots —
  fewer gun duels end in kills with the radar missiles defeated, a chaotic downstream
  effect). The first kill came later (median 439.6 s, was 403.6), and *no* battle ends
  decisively inside the cap (the Tier-4 decisive-end gap, documented).
- **F22vSu35 — the F-22's edge grew to 5.5: the Su-35's radar missiles are notched just
  as hard.** The F-22 still wins decisively (286 vs 52; 83 of 100 battles, never loses
  the aggregate), and its edge *grew* from the T4.3(c) 4.82. The notch re-shaped the
  radar-missile battle on both sides: the AIM-120D Pk fell 0.04307→0.02575 (41/952→24/932)
  while the Su-35's own radar missile barely moved (the R-77 0.01098→0.01081, 12/1 093→
  10/925 — the SARH R-77 keeps its *indirect* notch path: the launcher's own look-down
  notch breaks the illumination → pitbull), and the Su-35's IR shot fell with the
  re-shaped dynamics (the R-73 0.01086→0.00558, 11/1 013→5/896 — the mechanism does not
  notch an IR missile; a chaotic downstream effect), as did the F-22's own AIM-9X
  (0.00706→0.00343, 7/992→3/874). The total kills fell on both sides (342/71 → 286/52)
  and the gun Pk dipped (0.00401→0.00365: 342→296 kills in 85 302→81 202 shots). The
  first kill came later (median 510.3 s, was 464.4), and *no* battle ends decisively
  inside the cap (the Tier-4 decisive-end gap, documented).
- **SpitfirevBf109 — the edge settled at a slight Spitfire edge (1.34), and the dogfight
  moved for the first time since T4.2(d); T4.3(d) leaves it byte-identical (guns-only
  era — no radar missiles to notch).** The measured kill ratio (1.34) sits inside the
  near-parity expectation (Battle of Britain claimed ~1.8:1; postwar analysis ~1:1–1.2:1 —
  the edge sits just above that range; the anchor band [0.8, 2] passes). The T4.3(c)
  attrition is the driver: the gun rate now degrades with integrity, so the damaged guns
  fire slower and the wounded pilots abort — both sides kill slightly less (430/353 →
  420/314) and the gun Pk dipped 0.00218→0.00214 (734 kills in 342 830 shots — fewer
  rounds fly per kill). That Pk still sits *above* the best published WWII
  rounds-per-kill figure (~467 vs 608 rounds/kill) — a known anchor gap, alongside the
  TTFK (56.2 s, was 56.1 — still below the 1-minute floor). Every battle still ends
  decisively, and the attrition shows on the ground: 171 Blue / 318 Red jets land (the
  damage aborts fly them home — was 79 / 329 on fuel alone) and 150 Blue / 11 Red crash
  (was 143 / 8). The picture is two-sided: the Spitfire wins 59 of 100 battles (the
  Bf 109 25, 16 ties) and edges the kills (420 vs 314) — the Bf 109's shorter fuel
  endurance (680 s vs 850 s usable) still lands its wing earliest, and the Spitfire still
  bleeds altitude in the small 20 km box. The bands below pin this *measured* baseline
  (regression detection). The near-parity direction pin stays retired (the engagement
  has no banded side — the edge has now flipped on both sides across the baselines:
  1.71→0.92→1.16→1.22→1.34 — and the kill-rate bands, ±20% each, bound the ratio); a
  deliberate balance change updates the bands consciously.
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

## The bands

`src/AirCombat.Core/Validation/ValidationBands.cs` — the single source of truth shared
by the Slow tests and `--validate`. These are the harness's **secondary** reference —
the regression guard: the ranges the measured aggregate (100 seeds) must stay inside,
i.e. headroom around the *current* baseline. The **primary** reference — where realism
says the numbers should be — is the external anchor catalog
([External anchors](#external-anchors-t41e)): a value outside these bands is a
regression against the baseline, a value outside an anchor is a model gap to close.

Per engagement: the kill-rate bands, the minimum kill ratio (the "decisive" threshold;
no upper bound — a more lopsided win for the banded side is not a regression, because
the kill-rate bands bound it from above), the direction pin (where the expectation is
one-sided), the median time-to-first-kill band, and per-weapon Pk bands — **every
weapon that fires in the baseline gets a band** (T4.1(d); the old "skip weapons with
fewer than 3 kills" rule is retired, so a low-kill weapon like the F-16's AIM-9X is
pinned too). A band with a 0 floor pins the Pk's upper side; its zero-kill side is
covered by the **dead-weapon guard** in `ValidationMatrix.Check`: a catalog weapon (a
missile) that fired but never *damaged* a target (no `Kill` and no `Hit`) fails the
check, banded or not. The guard counts damaging hits, not only kills: one hit deals
0.5–0.9 of a target's 1.0 integrity, so a weapon that wounds repeatedly but never lands
the finishing blow is live, not dead. `"gun"` is exempt from the guard: it is a
fallback weapon, not a catalog entry, and a gun that fires without killing is a balance
issue the gun's Pk band catches (0 is below its floor), not a dead weapon.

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
([below](#mutation-check-t41f)) re-measures the halved motor against the re-derived bands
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

| Engagement | Blue kill rate | Red kill rate | Min ratio | Direction | Median TTFK | Pk bands |
|---|---|---|---|---|---|---|
| `F16vMig29` | [2.048, 3.072] (base 2.56) | [0, 1.5] (base 1.25) | ≥ 1.5 (base 2.05) | Blue never loses | [351.68, 527.52] s (base 439.6) | AIM-120D [0.01103, 0.01654]; R-27 [0, 0.02]; R-73 [0.00538, 0.00806]; AIM-9X [0.00478, 0.00717]; gun [0.00394, 0.00591] |
| `SpitfirevBf109` | [3.36, 5.04] (base 4.20) | [2.512, 3.768] (base 3.14) | — (base 1.34; near-parity, no requirement) | — (near-parity; no banded side) | [44.96, 67.44] s (base 56.2) | gun [0.00171, 0.00257] |
| `F22vSu35` | [2.288, 3.432] (base 2.86) | [0, 0.624] (base 0.52) | ≥ 1.5 (base 5.5) | Blue never loses | [408.24, 612.36] s (base 510.3) | AIM-120D [0.0206, 0.0309]; R-77 [0.00865, 0.01297]; R-73 [0.00446, 0.0067]; AIM-9X [0.00275, 0.00412]; gun [0.00292, 0.00437] |

The per-weapon Pk bands carry a specific duty beyond the aggregate ratio: a
guidance-model regression that *preserves* the aggregate ratio (the T3.4(d1) failure
mode — the R-27 behaving like the fire-and-forget AIM-120D) would still swap the two
sides' missile Pk and fail these.

> **The AIM-120D Pk is still below the T4.1 tier target.** The bands above are
> regression headroom around the *measured* baseline (0.01378 in F16vMig29), not an
> assertion that the baseline is realistic — the external anchors say the same from the
> other side: 0.01378 is still an order of magnitude below the published 0.1 floor
> ([External anchors](#external-anchors-t41e)). The T4.1 acceptance asks for the
> AIM-120D Pk to rise into a defensible range (target ≥ 0.1 in F16vMig29) *without
> editing any `pk` value* — the shortfall is kinematic, not a Pk calibration. T4.1(a)
> moved it 0.010→0.0126; T4.1(b) settled it at 0.01108 (the honest gate retires the
> longest shots that used to connect against a non-defending target while the defender
> now turns cold and the surviving shots are closer); T4.2(a) moved it to 0.00691 —
> the F-16 itself now flies its slower wave-drag equilibrium, which changes its launch
> geometry and the terminal approach (the shot count rose 812→868, the kills fell
> 9→6); T4.2(b) moved it to 0.01949 (the shot count rose 868→1 180, the kills 6→23 —
> the gun-reshaped engagement dynamics: the gun wounds targets deeply, so a missile hit
> on a gun-wounded target finishes it); T4.2(c) moved it to 0.02277 (the shot count
> fell 1 180→1 054 — the gate's shrunken envelope launches from closer range — and the
> kills held at 24: the turn model weakens the MiG-29's evasive authority at altitude,
> so the terminal closes better and the per-reach Pk rose 6.7%→8.4%); T4.3(a) moved it to
> 0.01424 (the shot count fell 1 054→983 and the kills fell 24→14: PN's gentler fly-out
> burns less energy, so more shots reach the fuze, but the terminal Pk roll still fails on
> most — the per-reach Pk fell 8.4%→6.6%); T4.3(b) moved it to 0.00999 (the shot count
> rose 983→1 001 and the kills fell 14→10: the IR doctrine re-shaped the engagement
> timing — a chaotic downstream effect on the radar-missile exchange, not a direct IR
> one); T4.3(c) moved it to 0.01864 (the shot count fell 1 001→912 and the kills rose
> 10→17: the attrition degrades the defenders — wounded MiG-29s see less, turn worse (the
> integrity G ramp), and abort — so the surviving shots land against a weaker picture; a
> chaotic downstream effect on the per-shot roll); T4.3(d) moved it to 0.01378 (the shot
> count fell 912→798 and the kills fell 17→11: the defender now *notches* — flies its line
> of sight perpendicular to the missile and holds it — the radial velocity the PN seeker
> needs collapses toward zero and the PN command dies with it; the gate's no-escape
> integration says only 185 of the 798 launches reach, so the per-reach Pk is 11/185 ≈
> 5.9%). The F-16's
> *edge* is held by the SARH illumination asymmetry and the gun (the fire-and-forget
> advantage, the R-27's dependence on a live radar return, and the M61A1 vs GSh-30-1
> gun duel): 256/125 (2.05×) after T4.3(d) — over the documented ≥2× anchor floor for the
> first time since T4.2(c) opened the gap. The remaining gap to 0.1 is Tier-4 exit work
> (the terminal Pk roll, not the guidance law, is the limiter) — the anchors pin it as a
> known gap — not a reason to widen the gate or edit a `pk`.

## The no-escape gate (T4.1b)

The fire gate (`Pilot.InEnvelope`, `WeaponsSystem.TryLaunchMissile`) decides whether a
launch is worth firing: it computes the **no-escape range** — the range within which the
missile can intercept the target before it runs out of energy — and refuses launches
beyond it. T4.1b replaced the old radial-only model (the target flees directly away;
`MaxRange · (1 − radial/Speed)`) with a full two-body defender model in
`MissileKinematics.NoEscapeRange`:

- **The defender** flies straight on its current velocity during the evade reflex (T1.4),
  then runs the live `DoEvade` profile: against a **radar-guided** threat it *notches* first
  (T4.3(d), mirroring the live `BfmController.Notch` law) — a defender that can out-turn
  the missile (the F-pole check) holds the beam **level** (an aspect maneuver, not an
  energy trade) for the notch's safety cap (`notchEnd = reactionTime + 6.0` s), then runs
  the escape phase; an IR threat gets the plain break phase. If it cannot out-turn, it
  turns **cold directly away from the missile** — the live `DoEvade` fallback,
  `away = HeadingOf(a.Pos − threatPos)` — with a full-rate dive and the afterburner (the
  out-turn escape branches break with a shallow dive above their threshold, a climb below
  it). Both
  branches hold level below the combat-altitude floor and are capped at the representative
  max speed. Its radial escape is not the whole story. (An earlier draft flew the
  no-out-turn branch straight on its current heading, which for a head-on target flew
  *into* the missile and produced 76–86 km no-escape ranges — the escape direction is the
  fix that makes the gate conservative.)
- **The missile** flies the gate's own two-body `MissileKinematics` mirror: the `Intercept`
  guidance (a lead point on the target's predicted position — a coarser predictor than the
  live PN fly-out, a deliberate T4.3(a) boundary: the gate is a launch filter, not the
  fly-out — the turn capped by the aero-g limit, the load factor feeding the induced drag),
  stepped by the energy model from the live missile's initial state (`BuildAndLaunch`), so
  the gate and the fly-out agree.
  The kill test is the live **swept** proximity fuze (the four endpoint-to-segment
  distances — tunnel-safe at a coarse step); a missile that hits the ground is destroyed.
- **Memoized per (missile type, geometry class).** The gate runs for every missile ×
  contact every tick, so the two-body integration is memoized on a quantized key (launch
  altitude, target aspect, launch aspect, the speeds, air density, reflex length). The
  integration runs on the *canonical* inputs of the class (a level engagement on a flat
  line of sight, a 1 km reference range), so the cached value is a pure function of the key
  and the sim's determinism never depends on which caller computed a class first. The
  search is an 8-point scan plus 3 bisections; the step is 0.25 s (0.5 s once the missile
  is coasting more than 1 km out), with an early exit when a coasting missile's speed is no
  longer above the target's radial recede speed (it can no longer close). The coarse bands
  are deliberate: the estimate is a launch gate, not a fire-control solution.

### The SARH illumination gate (T4.1b)

The two-body gate exposed a second asymmetry. The sim's R-27 is semi-active: it homes on
the *reflection* of its launcher's radar, so the launcher must keep that radar transmitting
with the target inside the antenna's gimbal. The sim only checked that the launcher still
had a *contact* — and the contact list includes the faction data link, so a MiG-29 that
cranked or turned cold to defend kept guiding a missile it was no longer illuminating.
That erased the AIM-120D's core fire-and-forget advantage and, once the R-27 motor was
corrected, made the canonical matchup Red-favoring.

`WeaponsSystem.MidcourseContact` now applies the physical cost: for a semi-active
(`FoxNumber == 2`) shot it requires the launcher's radar on, the target within ±60°
(`IlluminationGimbal`) of the launcher's nose, and — because a semi-active missile homes on
the *reflection* of the radar — a **radar-sourced** contact on the target in the launcher's
own sensor picture (`OwnContacts`). A passive (visual/IR/IRST) track does not illuminate, so
a launcher whose radar is jammed or notched (no radar return) goes blind even with the
antenna on-point. An active (`FoxNumber == 3`) shot keeps the data-linked `Contacts`, so it
can be supported by a wingman and never pays the gimbal. The gate binds exactly when a SARH
shooter breaks to defend — the moment the AMRAAM is already fire-and-forget.

**The R-27 motor.** The stock data (60 kN boost / 15 kN sustain) delivered only ~195 kN·s
and a ~673 m/s peak, far below the R-27's declared 1400 m/s. Corrected to 100/25 kN
(325 kN·s, ~1120 m/s measured Δv) — the same "reach the declared speed" standard every
other catalog missile meets. This is a *data* fix, not a `pk` edit.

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

**Honest residual.** Even with the gate and the SARH model, short-range arrival is only
~23–49% (100 seeds, the [gate/flyout agreement table](#measured-100-seeds-the-post-t43d-model):
AIM-120D 23.2% in F16vMig29, 48.8% in F22vSu35). The dominant limiter is the terminal
guidance/turn budget against a defending target at close range, not the gate: the
majority of shots are already inside any no-escape range, so the gate cannot move the
shot count much. That residual is now measured per weapon by the [gate/flyout agreement](#gate-flyout-agreement-t41c)
diagnostic (unit c), and the Pk gap it leaves is tracked by the external anchors
(unit e). Neither is a reason to widen the gate.

**Live-vs-gate coarseness (known, accepted).** The gate integration uses the target's
*true* state (a deterministic stand-in for the live, noisy CA-Kalman estimate) and ignores
the seeker's range/reacquire — so it is a near-perfect predictor in a tail-chase and
optimistic in a crossing. The measured optimism is large, not slight: ~54–99% of the
shots the gate blesses expire short of the target (the [gate/flyout agreement
diagnostic](#gate-flyout-agreement-t41c) below quantifies it per weapon). The canonical
geometry is level (a flat line of sight, a level defender): the altitude differential and
a target's vertical component are coarseness the gate deliberately absorbs. The coarse
step and the early exit (a coasting missile slower than a receding target can never close
the gap) are conservative — they can only shrink the no-escape range, never grow it, so
the gate stays sound. The gate also has no map access: its terrain kill is the flat
`z = 0` datum, not `Terrain.HeightAt`, so on a real-elevation map it can bless a shot the
live sim would fly into a ridge. The canonical validation maps are flat; a terrain-aware
gate is future work.

## Gate/flyout agreement (T4.1c)

The no-escape gate answers one question — *should this shot be launched?* — with a
two-body integration that predicts the missile will reach the target. The agreement
diagnostic measures how well that prediction holds against the *live* flyout. Each shot's
`Shot` record carries the gate flag (launched through the gate), and the validation
harness tallies per weapon:

- **predicted** — shots the gate's two-body intercept predicted would reach the target;
- **reached** — of those, the shots that actually closed to the proximity fuze gate
  (`Hit` / `Kill` / `Miss` — a `Miss` is a reached shot whose terminal Pk roll failed;
  the gate predicts an intercept, not a Pk);
- **expired short** — the difference (`Expired` / `OutOfEnergy` / `TerrainImpact` /
  `LeftArea`). The **disagreement** is this fraction of the gate's predictions.

`--validate` prints one line per weapon that made gate predictions (the gun fallback and
force-launched canary shots make none, so they get no line). The diagnostic is
report-only: it bands nothing and changes no behaviour — it makes the disagreement
visible and measurable, so a gate calibration (or a regression in one) shows up in the
report instead of hiding in the Pk.

### Measured (100 seeds, the post-T4.3(d) model — the WWII engagement makes no gate predictions: guns only)

| Engagement | Weapon | Predicted | Reached | Expired short | Disagreement |
|---|---|---|---|---|---|
| F16vMig29 | AIM-120D (ARH) | 798 | 185 | 613 | 76.82% |
| F16vMig29 | AIM-9X (IR) | 669 | 214 | 455 | 68.01% |
| F16vMig29 | R-27 (SARH) | 602 | 6 | 596 | 99.00% |
| F16vMig29 | R-73 (IR) | 893 | 235 | 658 | 73.68% |
| F22vSu35 | AIM-120D (ARH) | 932 | 455 | 477 | 51.18% |
| F22vSu35 | AIM-9X (IR) | 874 | 313 | 561 | 64.19% |
| F22vSu35 | R-73 (IR) | 896 | 206 | 690 | 77.01% |
| F22vSu35 | R-77 (SARH) | 925 | 450 | 475 | 51.35% |

The gate is an **upper bound** on reachability: a large fraction of the shots it blesses
never reach the target. Two factors drive the disagreement, in that order:

1. **Energy — dominant (~75–100% of the expired-short shots in every case).** The gate
   integrates the *same* `StepSpeed` energy model the live missile flies, but steers it on
   the target's *true* state — a perfect estimator. The live missile steers on the noisy
   seeker / midcourse picture, and the wasted corrections bleed the energy margin: a
   flight the gate predicts as "just enough" burns out short (`OutOfEnergy`).
2. **Decoys — secondary (the gate models no countermeasures).** A decoyed shot coasts
   off and burns out. Older seekers (the R-27, the R-73) lock onto the decoy
   permanently — at the T4.1(b) measurement, 16% and 52% of their F16vMig29
   expired-short shots, 39% for the R-73 in F22vSu35; modern seekers (the AIM-120D, the
   AIM-9X, the R-77) re-acquire once the decoy burns out (the flag clears), so their
   disagreement is pure energy.

The disagreement is the **calibration target** for the gate: a calibrated gate would
discount its prediction for the estimator noise (and, eventually, for countermeasures).
That work is deferred — it was none of T4.3(a)–(d) (guidance, doctrine, attrition,
evasion); unit (c) delivers the measurement that drives it. It is
*not* a reason to widen the gate (the [honest residual](#the-sarh-illumination-gate-t41b)
above) — the gate is a fire-discipline gate, and its current error is in the permissive
direction.

## Running the matrix

```
dotnet run --project src/AirCombat.Terminal -- --validate              # 100 seeds per engagement
dotnet run --project src/AirCombat.Terminal -- --validate --seeds 10   # a quick sanity pass
```

`--validate` runs the matrix instead of a battle: each canonical engagement over the
seed count (100 by default — the documented baseline; `--seeds <n>` overrides it,
positive integers only), then prints a per-engagement report: the measured aggregate
(kills, ratio, W/L/T, decisive ends, survivors / crashes / landed, median
time-to-first-kill, per-weapon Pk, and per-weapon gate agreement — T4.1c,
[above](#gate-flyout-agreement-t41c)) followed by two check groups (T4.1e): one
`PASS` / `FAIL` line per external anchor first (the published references —
informational, with each anchor's source rendered), then one per regression-guard band.
It exits **0** when every engagement is inside the *guard* bands and **1** otherwise,
so it can gate a pre-merge check or a CI job; the anchors are printed and summarized
(`External anchors: N/M checks in range`) but do not affect the exit code until the
Tier 4 exit. The roster and missile catalog are loaded from the repo's `data/`
directory (the airframes fight with their real named weapons); a missing missile
directory falls back to the built-in catalog with a warning, a missing aircraft
directory is a hard error.

The same matrix runs as the Slow test category in Core (unit e), so a band violation
fails `dotnet test` as well: the `OutcomeDistributionTests` canary runs the three
100-seed matrices and asserts the guard passes — clean after T4.3(d): the R-27, the
T4.2(b) dead weapon, is live again (its gate-reach shots wound a target), so no guard
check fails on the unmutated model — while pinning the current failing-anchor set, and
`MutationCheckTests` runs the degraded-catalog mutations ([below](#mutation-check-t41f)). Timing on a dev machine: the full 100-seed matrix
takes ~33 min (the two BVR engagements dominate; the WWII dogfight is fast), the
zero-motor mutation ~20 min (F16vMig29) to ~23 min (F22vSu35) — a dead missile can
never end a battle, so the ties run full-strength for the whole 10k-tick cap — and
the halved-motor mutations ~20 min (F16vMig29) to ~24 min (F22vSu35).

## Scripted must-hit canaries (T4.1d)

The matrix measures *aggregates* over 100 seeds; the canaries pin *individual shots*.
`tests/AirCombat.Core.Tests/WeaponCanaryTests.cs` runs the two T4.1 acceptance shots as
fixed-seed 1v1 battles (seed 1002 — the pin is intentionally stochastic because the
terminal Pk roll is part of the flyout; the T4.1(b) R-27 motor and SARH illumination
changes shifted the RNG stream, and the T4.3(a) proportional-navigation guidance re-aimed
every fly-out and moved the Pk roll's draw again, so the seed was re-pinned; quick tests,
a few seconds each):

| Canary | Geometry | Shot |
|---|---|---|
| `TailChase_Aim9x_From_4km_Hits_A_NonManeuvering_Target` | F-16 4 km directly behind a MiG-29, both level at 250 m/s (constant range) | force-launched AIM-9X |
| `HeadOn_Aim120d_From_40km_Hits_A_NonManeuvering_Target` | F-16 and MiG-29 40 km apart, facing each other, both level at 250 m/s | force-launched AIM-120D |
| `HighCrossing_Aim120d_MissDistance_Falls_With_Pn` | F-16 and MiG-29 12 km apart, both level at 9 km, Blue north / Red crossing east at 250 m/s (the high-crossing aspect) | force-launched AIM-120D × 20 seeds |

The setup isolates the **flyout** — unit (b)'s gate decides *whether* a shot is
launched, and the canary must hold no matter what the gate does, so the shot is
force-launched at t=0 via `WeaponsSystem.LaunchMissile` (the gate's own post-check
construction, minus the gate and the loadout spend). The target is **non-maneuvering**
(pinned to its straight line every tick) and carries **no countermeasures** (zero
flares/chaff, so the seeker is never decoyed); the launcher carries an empty loadout
(its pilot cannot fire, so the canary shot is the only one it makes) but keeps its
sensors. The target keeps its weapons — in the head-on geometry it fires back and the
battle can end when its missiles kill the pinned launcher; at the fixed seed the whole
sequence is deterministic, and the canary shot resolves first. If a model change ever
ends the battle before the canary shot, the canary fails and is re-pinned, like the
determinism golden.

The assertion is a **hit** (the proximity fuse fired and the terminal Pk roll
succeeded: `ShotOutcome.Kill` or `ShotOutcome.Hit`), matching the acceptance wording
("…hits"). A single hit deals 0.5–0.9 integrity damage, so one shot against a
full-integrity target wounds rather than destroys — the canary pins that the shot
*reaches* its target inside the proximity fuse gate, not the damage model. Both
canaries currently end `Hit` at seed 1002 (closest approach ≈ 3 m and ≈ 2 m).

The T4.3(a) **high-crossing canary is different**: it asserts the **miss distance**
falls (a 20-seed sweep, seeds 1000–1019, bound 17 m), not a hit. The terminal Pk roll's
draw ramps almost linearly across consecutive seeds at the fuze's stream position (a .NET
`Random` property), so a hit-based crossing canary would pin an RNG artifact rather than
the guidance; the miss distance is recorded regardless of the Pk roll and is exactly the
roadmap's acceptance wording ("a high-crossing shot's miss distance falls with PN"). Measured
across the 20 seeds: PN 9.3–15.6 m vs the old lead-point steer's 17.9–24.9 m — a clean
separation, so the bound is 17 m (margin on both sides).

Together with the dead-weapon guard (the aggregate side: a catalog weapon that fires
across the matrix and never damages a target fails `ValidationMatrix.Check`), the canaries
implement the tier acceptance: **a weapon that cannot kill fails a test** — either its
scripted shot misses, or it fires across the matrix without a single damaging hit.

## Mutation check (T4.1f)

The bands and canaries prove the harness *reports* the baseline; the mutation check
proves it *detects* regressions. `tests/AirCombat.Core.Tests/MutationCheckTests.cs`
(Slow) degrades the model deliberately, via a mutated copy of the catalog (no production
code, no JSON file, no `pk` edit), and runs the F-16vMiG-29 engagement over the
documented 100-seed baseline against it. Two mutations, in order of severity: a
**missile with no motor** (`BoostThrust` + `SustainThrust` zeroed on every catalog
missile) and a **halved motor** (both at 50%; added T4.1e). Both are physical, not
band-width exercises: the energy model stays active (mass/area/cd unchanged), so each
missile leaves the rail at its inherited speed and then flies the modified thrust
profile under drag — the zero motor is a catastrophic range collapse, the halved motor
a 50% regression in missile performance; both propagate through both halves of the T4.1
unification (the gate's no-escape integration and the flyout share the same
`MissileKinematics` energy model — T4.3(a) diverged their guidance laws, the gate keeping
its lead-point mirror as a launch filter, but the motor feeds both).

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

Two design points: the run is **100 seeds** because at fewer seeds the *unmutated*
matrix can fail on sampling noise (a low-kill weapon dropping to zero kills trips the
dead-weapon guard), so "the matrix fails" would not discriminate; at 100 seeds the
unmutated matrix passes every check (the guard is clean after T4.3(d) — the R-27, the
T4.2(b) dead weapon, is live again — and the `OutcomeDistributionTests` canary pins
that), so a failure of the mutated run is attributable to the mutation. And the
mutation is **data-level** through the same catalog seam `--validate` uses, so the
check exercises the real runner end to end.

## Eyeball checks (TacView)

The three engagements are registered as terminal scenarios (matched
case-insensitively), so a single canonical battle can be exported for the free
[TacView](https://www.tacview.net) 3D viewer and replayed:

```
dotnet run --project src/AirCombat.Terminal -- --scenario f16vmig29     --non-interactive --ticks 10000 --tacview f16.acmi
dotnet run --project src/AirCombat.Terminal -- --scenario spitfirevbf109 --non-interactive --tacview spitfire.acmi
dotnet run --project src/AirCombat.Terminal -- --scenario f22vsu35       --non-interactive --ticks 10000 --tacview f22.acmi
```

- **The tick cap.** The modern BVR engagements don't end on their own — a battle ends
  only when one faction has no jets *flying* (all 8 destroyed, or all landed at base
  after a T4.3(c) damage abort — but no BVR jet lands inside the cap in the measurement),
  and after T4.3(c) that happens in 0 of 100 F16vMig29 and F22vSu35 battles (the
  attrition made the wipeout rarer, not more common: the wounded jets bleed speed and
  altitude and the battle times out — the Tier-4 decisive-end gap, documented) — so
  `--ticks 10000` is required to
  export the battles that don't end: that is the engagement's canonical 1000 s cap,
  and the export is the full canonical battle. The WWII dogfight ends on its own
  (fuel exhaustion lands jets, and a faction is done when it has no jets flying), so
  the cap is optional there. `--seed <n>` re-runs any other seed; the
  battle is deterministic, so the export is reproducible. The roster and missile
  catalog come from the repo's `data/` directory, so the airframes fly with their real
  named weapons. (`--scale` / `--launch-pct` / `--sensor-pct` / `--weather` do not
  apply: the canonical geometry, altitudes, and clear weather are fixed by the
  engagement definition.)
- **What to look for.**
  - *Geometry.* The BVR wings start ~280 km apart on opposite corners of the 400 km
    box and close on the center; the first shots fall once they are inside radar
    range. The WWII wings meet inside the 20 km box: a tight, low-altitude energy
    battle.
  - *Energy.* Sustained high-g turns bleed altitude; watch for post-break climbs and,
    in the WWII fight, the fuel-driven RTB/landings — the Spitfire crash differential
    in the baselines above should be visible as jets hitting the ground.
  - *Missile behavior.* Active missiles (AIM-120D) keep homing after the shooter
    breaks; the semi-active R-27 dies when its shooter jams and leaves the
    illumination (the T3.4(d1) correction, visible as the seeker going dark).

The eyeball check complements the numeric bands: a battle can be in band and still
look wrong (a turn that violates energy, a missile that flies through its target).
If an eyeball check finds a problem, fix the model, re-run the matrix, and update the
bands only if the measured baseline legitimately moved.

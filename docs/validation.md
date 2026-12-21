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

The per-unit chronicles — what each T4.x unit changed in the baselines, the band
re-derivation history, and the dated measured snapshots — are in
[validation-history.md](validation-history.md). This file is the live reference.

## The canonical engagements

| Name | Era | Blue | Red | Geometry | Character |
|---|---|---|---|---|---|
| `F16vMig29` | Modern | F-16 Fighting Falcon | MiG-29 Fulcrum | 8v8, 400 km box, both engaging the center | BVR: radar range, data link, active vs semi-active missiles |
| `SpitfirevBf109` | WWII | Spitfire Mk IX | Bf 109 G-6 | 8v8, 20 km box, both engaging the center | Guns-only dogfight: no radar, no missiles, no countermeasures |
| `F22vSu35` | Modern | F-22 Raptor | Su-35S Flanker-E | 8v8, 400 km box, both engaging the center | Stealth BVR: ~90× RCS asymmetry, fire-and-forget active |
| `F15ExvSamNetwork` | Modern | F-15EX Eagle II (SEAD load: 2×AGM-88C + 2×AGM-88E + 2×CBU-87 + 2×Mk-82) | — ground units only: EW radar + fixed SAM battery + mobile SAM truck | 8v0, 400 km box, the package engages the ground deployment's centroid (~390 km in) | Combined arms (C4/C5): SEAD strike against a ground-based IADS — the one-sided leg; C5's named HARM content turns it into stand-off suppression |
| `Fa18FvSurfaceGroup` | Modern | F/A-18F Super Hornet (strike load: 2×AGM-84D per jet) | — ships only: frigate / corvette / destroyer, 8/4/8 area-defence SAMs | 8v0, english-channel maritime map, the package engages the surface group's centroid (~233 km in) | Combined arms (C4's naval half, I2): anti-ship strike against a defended sea area — the one-sided leg; the ships' area defence is the exchange's Red half |

The first three are pure air combat (no ground units or ships) so the matchup isolates
the two airframes and their weapons; the fourth (C4) is the combined-arms leg — a
one-sided SEAD engagement (the harness gained an optional `RedModel` + `GroundUnits`;
the defending side fields ground units only, so the battle's only air-side loss
mechanism is SAM attrition on the package); the fifth (I2) is C4's **naval half** —
a one-sided anti-ship strike (the harness gained an optional `Ships` + `Loadout` +
`Map`; the defending side fields armed ships only, so the battle's only Blue-side
loss mechanism is the ships' area-defence SAMs, and the mission metric is the
ships-sunk rate). Definitions:
`src/AirCombat.Core/Validation/CanonicalEngagements.cs`.

> **Beyond the matrix:** the BVR legs deploy at 8,000/10,000 m (~26,000-33,000 ft) with a
> 9,000 m engage point — the FL350-450 band is *not* what the matrix measures. A
> non-canonical measurement leg does (`HighAltitudeBvrTests`, 2026-12-14: the F-16 vs
> MiG-29 matchup at 11,000/13,000 m deployment + a 12,000 m engage point, Slow+Nightly,
> structure-asserting + measuring, no bands/pins — a sixth matrix leg would be an
> epoch-boundary re-derivation). Its first read and the F-22 extension are in TODO.md.

## Method

- **Seeds.** Each engagement is run over 100 seeds (1000–1099); every battle is capped
  at the engagement's tick limit — the two modern BVR engagements at 25k ticks (2500 s),
  the WWII dogfight at 10k ticks (1000 s), the C4 SEAD engagement and the C4 naval
  engagement at 45k ticks (4500 s — both defended areas sit far from the package's start
  (SEAD ~390 km, naval ~233 km), so the transit + the weapon fly-out + the fuel-bingo RTB
  home leg need the extra time; the 25k default left the SEAD package loitering at battle
  end and would time out the naval battle with the package still transiting), at the 0.1 s tick.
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
  jet no kill shot names is a crash; a landed jet is safe, not a loss). On the combined-arms
  legs three more quantities join, two per leg: on the SEAD leg (C4) the **ground kills**
  (sites destroyed — a SAM-site kill is not an aircraft loss, and the two tallies stay
  separate) and the **loss exchange** (attacker aircraft lost per defender site destroyed,
  +∞ when no site was destroyed — every loss bought nothing, the worst exchange); on the
  naval leg (I2) the **ships sunk** (`BlueShipsSunk` / `RedShipsSunk` — a ship sink is not
  an aircraft kill, and the tallies stay separate; ships do not shoot at ships, so the
  Red-side sink count is always 0 on this leg). The aggregate (`ValidationMatrix`) reduces
  them over the seeds: kill rates, the aggregate ratio, the win/loss/tie distribution (by
  kills), decisive ends, the median time-to-first-kill (over the battles that had kills),
  the per-weapon Pk, and — per leg — the ground-kill rate + loss exchange (C4) or the
  ship-kill rate (I2).
- **Decisive ends.** A battle ends early when one faction has no jets *flying* (all
  destroyed or all landed at base). C1 (the weapons-expended RTB + the extended 25k cap)
  gave the modern BVR engagements a reason to end: a jet that has expended its last
  air-to-air weapon flies home and lands, and the longer cap lets the ~226 km home leg
  complete — so **58 of 100** F16vMig29 and **22 of 100** F22vSu35 battles end
  decisively at the pilot-smoothing baseline (the count moves with each epoch's re-shape —
  the Phase 5 baseline carried 56 and 27, C1's
  own measurement was 88 and 46, and the re-measured pre-C1 truth was 4 and 2: true
  wipeouts, not the 0 the docs carried forward; the full count history is in
  [validation-history.md](validation-history.md)). The battles that do not resolve are a
  dry jet still 200+ km from base when the cap hits (it cannot land in time) plus the
  armed stand-off residual (healthy armed jets loitering near base) — both documented. In
  the WWII dogfight, fuel exhaustion lands jets (the gun-dry RTB reinforces it), so a
  decisive end usually means one side's air force retired to base while the other kept
  flying (100 of 100 battles end decisively).
- **One-sided ends (C4 + I2).** Both combined-arms legs' defending sides field no aircraft,
  so neither can ever be wiped out (the L5 rule): the battle ends when the *strike package's*
  wing is gone — all destroyed or all landed — or at the cap. The end label follows the d2
  kill convention: a wing that lost a jet to the defence loses outright ("Red wins"); a wing
  that came home with no losses stands down on the 0-0 kill tie ("Blue stands down"). The two
  legs measure very differently. **C4 (SEAD):** 0 of 100 decisive — every battle runs to
  the 45k cap: at least one jet is always still on station when the cap hits, so the wing
  never fully retires; the C5 stand-off character holds untouched — the fixed battery dies
  to the first AGM-88C before the package ever enters the SAM envelope and the package
  loses no jet (800/800 survive; 600 fly home and land, the rest stay on station); the C4
  baseline's 29 cap time-outs and 11 "Red wins" are long gone — the C4 character (penetrate, trade
  attrition for the kill) was replaced by the stand-off character (kill from outside the
  envelope, lose nothing). **I2 (naval):** 0W / 98L / 2T by kills — the Red "wins" are the
  attrition side's (the ships' SAMs killed at least one jet), and only **2 of 100 decisive
  ends**: in the other 98 battles the package is still on the station at the 45k cap, two of
  the three defended ships surviving (the salvo buys exactly one hull per battle, so the
  surface group is never fully destroyed and the wing never fully retires). The 2 ties are
  0-0 kill ties (the ships' SAMs killed no jet in those battles).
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
- **F-22 vs Su-35S (stealth BVR): a decisive F-22 edge.** The contrast is aspect-dependent
  (G1): the F-22's anchored 0.0025/0.025/0.02 m² against the Su-35's modelled
  0.45/1.35/0.72 m² is a 180× nose-on, 54× broadside, 36× rearward RCS contrast, widening
  the F-22's detection range by (contrast)^¼ ≈ 3.66× / 2.71× / 2.45× from those aspects
  (radar range scales with RCS to the ¼ power) — it sees and shoots first from every
  aspect, with a fire-and-forget active, against the Su-35's comparable raw performance.
  Expectation: a decisive F-22 lethality edge, in the same shape as the F-16's. The ratio
  anchor (≥ 1.5) still passes under G1 — measured over the 20-seed subset, 2026-12-12:
  the ratio is not in the leg's failing set.
- **F-15EX strike package vs SAM network (SEAD, C4/C5): suppress the network at a thin cost.**
  The published SEAD record is an *at-most* loss exchange: Desert Storm lost ~10 coalition
  aircraft to SAMs for ~200+ sites destroyed (≈0.05 per site); Bekaa Valley 1982 destroyed
  19 batteries loss-free on the strike day and 29–30 over the campaign with 2 aircraft lost
  (≈0.07). Expectation: the package penetrates, kills the radiating emitters it can reach
  (ARM vs radar), and takes only thin SAM attrition in return — a loss exchange at or below
  ~0.1 aircraft per site, with the SAM Pk inside the published Vietnam SA-2 band. C5's named
  HARM content (AGM-88C/E, seeker range = launch range at Mach 2.5) closes the placeholder
  ARM's reachability gap, and the measured leg now *over*-performs the expectation: the
  stand-off salvo kills the fixed battery at 110–148 km, before the package enters the SAM
  envelope, so the loss exchange is 0.0 (loss-free) and the SAM never fires. The remaining
  documented deviations are *model gaps*, not regressions: the EW radar + mobile SAM survive
  (the strike kills one site per battle — the mission metric is unchanged), the SAM Pk anchor
  is now unmeasurable (the SAM never fires, so its Vietnam band cannot be exercised), and the
  IADS's undiminished lethality (no suppression or radar-shutdown dynamics) is no longer
  *exercised* on this leg — a future penetration of the envelope would still measure it.
- **F/A-18F strike package vs surface group (naval strike, I2): buy one hull, pay in attrition.**
  The character expectation is the exchange's shape, not a number: a stand-off salvo against a
  defended sea area should buy the mission kill (a ship sunk) at a price in package attrition
  (the defended area's teeth), and the measured leg does exactly that — one hull per battle,
  ~42% of the package lost to the ships' area-defence SAMs. The one anchored quantity is the
  **ship SAM**: the same generic "SAM" catalog type the ground sites carry, engaging the same
  target class (aircraft), so the published Vietnam SA-2/SA-3 effectiveness spread [0.009,
  0.057] applies verbatim (the SEAD leg's era caveat applies with it) — and the leg lands
  inside it at 100 seeds (0.04709 — 306/6 498), closing the anchor the C4 leg left dormant;
  the pilot-smoothing epoch pulls the 20-seed slice inside too (the I1-era 0.8% subset open
  is gone) and the flight-behavior arc's reshaped package evasion keeps it inside (the slice
  runs 0.05679, a hair under the ceiling), so the anchor closes at **both cadences**. The **AGM-84D is
  banded, not anchored**: the closest published record — the Falklands 1982 air-launched
  Exocet record (five fired, three hits, two ships sunk: hit rate 0.6, sink rate 0.4, ~1.8
  hits per sink — USNI/migflug) — is a hit record against defended ships at n=5, and its
  quantity mapping (hits vs sinks vs the model's per-shot kill) is ambiguous; the dropped-SAM-
  band precedent (C5) governs — the record is cited qualitatively here, and the measured Pk
  carries a ±20% regression band instead of a fabricated anchor. The AShM's dilution (the
  expired-short tail chasing the sea-skimming run) is the same common limiter the known-gap
  records below name for the IR/SARH residuals — an honest energy-budget signal, not a defect.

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
exchange ratio, the C4 combined-arms loss exchange (aircraft lost per site destroyed),
and the expected time-to-first-kill.

| Engagement | Pk anchors | Ratio anchor | Loss-exchange anchor | TTFK anchor |
|---|---|---|---|---|
| `F16vMig29` | AIM-120D, AIM-9X, R-27, R-73: [0.1, 0.8] each; gun [0, 1/200] | ≥ 2.0 (no ceiling) | — | [400, 1200] s |
| `SpitfirevBf109` | gun [1/4500, 1/600] | [0.8, 2.0] | — | [60, 300] s |
| `F22vSu35` | AIM-120D, AIM-9X, R-77, R-73: [0.1, 0.8] each; gun [0, 1/200] | ≥ 1.5 (no ceiling) | — | [400, 1200] s |
| `F15ExvSamNetwork` | AGM-88C [0.2, 0.4]; SAM [0.009, 0.057] | — (retired: a one-sided battle has no air-side exchange ratio) | [0, 0.1] aircraft lost per site destroyed | — (no published SEAD TTFK reference — banded only) |
| `Fa18FvSurfaceGroup` | SAM [0.009, 0.057] (the Vietnam SA-2/SA-3 series reused — the ship SAM is the same generic type); AGM-84D banded, not anchored (the Falklands n=5 quantity ambiguity — the C5 dropped-SAM-band precedent) | — (retired: a one-sided battle has no air-side exchange ratio) | — (the C4 field is ground-specific; no published aircraft-lost-per-ship-sunk reference) | — (no published naval-strike TTFK reference — banded only) |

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
  signature physics — the F-22's anchored 0.0025/0.025/0.02 m² against the Su-35's
  modelled 0.45/1.35/0.72 m² (G1) widens its detection range by (contrast)^¼ ≈ 2.45–3.66×
  depending on aspect, so it sees and shoots first from every aspect with a fire-and-forget
  active — and the design intent (4th-generation air superiority):
  ≥ 1.5. Spitfire vs Bf 109: the Battle of Britain's claimed ratio was ~1.8:1, postwar
  analysis puts the actual near-parity (~1:1–1.2:1), so the anchor is the near-parity
  band [0.8, 2.0].
- **Time-to-first-kill.** The BVR engagements are convergence-bound (the sides start
  ~280 km apart and close at ~600 m/s combined): the first kill cannot happen before
  ~7 minutes, and a BVR engagement resolves within ~20 minutes (fuel/weapon
  constraints) — [400, 1200] s. The WWII dogfight kills within 1–5 minutes — [60, 300] s.
  The SEAD leg has no published time-to-first-kill reference (the first kill is a SAM
  shootdown deep inside a penetration, not a merge) — it is banded, not anchored.
- **Combined-arms (C4).** The SAM Pk is anchored at the only published per-missile SAM
  kill-probability series — Vietnam-era: Momyer's *Air Power in Three Wars* table (via
  the Air Force Magazine Vietnam almanac) puts SA-2/SA-3 effectiveness at 5.7% (1965,
  194 launches / 11 losses), 2.8% (1966), 1.75% (1967), 0.9% (1968), and 1.15% (Linebacker
  II 1972) — the band is the published spread's two ends, [0.009, 0.057]. The era caveat
  is documented: the model's SAM is a modern battery against a fast-transiting package
  (short exposure), not a 1965 SA-2 against slower aircraft — but the published band is
  the best available reference. The AGM-88C Pk is anchored at the Desert Storm HARM record —
  [0.2, 0.4]: the F-4Gs (35th + 52nd TFW) fired 1,000 air-to-ground missiles and destroyed
  200 Iraqi missile sites (0.20; official history via Defense Media Network); the 35th TFW
  alone fired 905 and recorded 254 radars destroyed, a 28% success rate (CSIS/GWAPS); the
  ceiling 0.4 discounts the F/A-18's ~50%-of-75 hit rate. The loss exchange is an *at-most*
  bound — [0, 0.1] aircraft lost per site destroyed: Desert Storm lost only ~10 coalition
  aircraft to SAMs for the whole war against ~200+ sites destroyed (≈0.05); Bekaa Valley
  1982 destroyed 19 batteries loss-free on the strike day and 29–30 over the campaign with
  2 aircraft lost (both to ground fire, none to SAMs — ≈0.07). The kill-ratio anchor is
  retired on this leg (a one-sided battle has no air-side exchange ratio to anchor) — the
  loss exchange replaces it.
- **Naval strike (I2).** The ship SAM reuses the Vietnam SA-2/SA-3 series verbatim — the ship
  SAM *is* the same generic "SAM" catalog type the ground sites carry, engaging the same target
  class (aircraft), so the Momyer spread [0.009, 0.057] applies with the same era caveat (the
  SEAD leg's record above). The AGM-84D carries **no anchor**: the Falklands 1982 air-launched
  Exocet record (five fired, three hits, two ships sunk — USNI/migflug) is a hit record at n=5
  whose quantity mapping (hits vs sinks vs the model's per-shot kill) is ambiguous, so the C5
  dropped-SAM-band precedent governs — cited qualitatively in the historical expectations above,
  carried as a ±20% regression band. The kill-ratio anchor is retired (a one-sided battle has no
  air-side exchange ratio); there is no loss-exchange anchor (the C4 field is ground-specific,
  and no published aircraft-lost-per-ship-sunk reference exists); no TTFK anchor (no published
  naval-strike reference — banded only).

**Status against the measured baseline** (the 100-seed numbers in
[Measured baselines](#measured-baselines-100-seeds-flight-behavior-arc)):

| Engagement | Failing anchors | Passing anchors |
|---|---|---|
| `F16vMig29` | 3 — the three missile Pk anchors: AIM-9X (0.05469), R-73 (0.01905), R-27 (0.00266 — 2 kills / 752 shots) below the 0.1 floor — decision-2 known-gap canaries | **AIM-120D (0.10629 ≥ 0.1 — closed at the Phase 5 epoch; the arc's reshuffle thins the margin but it stays over the floor)**, gun (0.00306 ≤ 1/200 — closed by C2), ratio (4.54 ≥ 2.0), TTFK (411.7 s) |
| `SpitfirevBf109` | 1 — the TTFK (56.1 s < 60 s floor: the first kill is pass-geometry limited, not damage limited — the C2 design-space sweep measured it) — decision-2 known-gap canary | gun (0.00143 in [1/4500, 1/600] — closed by C2), ratio (1.38 in [0.8, 2.0]) |
| `F22vSu35` | 3 — the three missile Pk anchors: **AIM-9X (0.07007 — RE-OPENED at the flight-behavior arc: the P5 closure was real at its baseline, but the un-yoyo'd merges + the reshaped evasion cost the IR fight)**, R-73 (0.0129), R-77 (0.04524): below the 0.1 floor — decision-2 known-gap canaries | **AIM-120D (0.1366 ≥ 0.1 — closed at the Phase 5 epoch)**, gun (0.00284 ≤ 1/200), ratio (3.02 ≥ 1.5), TTFK (409.2 s) |
| `F15ExvSamNetwork` | 2 — the AGM-88C Pk (0.06063, below the Desert Storm HARM floor of 0.2 — the per-shot dilution gap: salvo overkill on the re-targeted follow-ons) and the SAM Pk (never fired — stand-off suppression keeps the package outside the SAM envelope; the anchor's positive floor cannot be exercised) — decision-2 known-gap canaries | loss exchange (0.0 aircraft per site destroyed — inside [0, 0.1]; the C4 gap closed: stand-off suppression is loss-free) |
| `Fa18FvSurfaceGroup` | 0 — none: the leg's single anchor, the ship SAM's Vietnam band, **closes at 0.04709 at both cadences** (I2 re-enabled the anchor the C4 SEAD leg left dormant; the pilot-smoothing epoch pulls the 20-seed slice inside too, and the flight-behavior arc's reshaped package evasion keeps it inside) | SAM (0.04709 ∈ [0.009, 0.057] — closed); the AGM-84D is banded, not anchored (the Falklands n=5 quantity ambiguity — the C5 dropped-SAM-band precedent) |

**Decision point 2 (F5, 2026-12-12 — approved): every remaining anchor gap stays a
dated, sourced known-gap canary.** The Phase 5 epoch boundary re-measured the matrix
with the whole F-track (F1 the seeker gimbal limit, F2 the endgame guidance completion,
F3 the warhead-class lethal radius, F4 the per-seeker countermeasure discrimination)
landed. **Both AIM-120D ≥ 0.1 anchors closed by meeting the floor** (F-16 0.0897 →
0.12897, F-22 0.09652 → 0.15633 — the cumulative endgame work lifts them over; F3's
F-16 carry-over, 0.10089 → 0.09645, resolved). **The pilot-smoothing epoch (P5,
2026-12-15) closes one more: the F-22's AIM-9X (0.05798 → 0.1188 — 91/766, over the
0.1 floor; the first closure since decision point 2** — the smoothed pilots hold the
launch envelope long enough for the IR fight to connect; the mechanism the record below
names as the limiter — the expired-short energy budget against a defending target —
loosens when the chase stops whipping). **The flight-behavior arc (F2/F3, 2026-12-15)
re-opens it**: the un-yoyo'd merges + the reshaped evasion cost the F-22's IR fight
(0.1188 → 0.07007 — 59/842; the shots still reach — the expired-short median drops to
293 m — but the terminal roll no longer converts; the 20-seed slice's 0.07059 foreshadowed
the authority's move, not scatter). A documented dynamics coupling, not an anchor edit:
the set grows back to **nine** — the six low-Pk missiles (AIM-9X / R-27 / R-73 on the
F-16 leg; AIM-9X / R-73 / R-77 on the F-22 leg), the WWII TTFK, and the SEAD AGM-88C /
SAM — **kept at their published floors** (no anchor
range moves): re-anchoring them to a lower sourced range would bless the honest
energy/semantics gap, which the standing rules forbid ("no anchor edit that merely
blesses a failure"). The acceptance is met in its second form — the gate is green, and
every remaining red is an explicitly approved, dated, sourced decision — recorded here
per anchor with its physics argument and loss-class breakdown. The common thread is the
**expired-short energy budget** (the finite motor running out chasing a defending target
— the median closest approach of the expired shots sits at 430–970 m, outside the fuze's
reach) plus the **terminal Pk roll** for the shots that do arrive: the kinematic limiter
F0 named that Track F (F1–F4) did not own — a missile motor/energy unit is the candidate
follow-up that would, the per-anchor records below say which gaps it would move.

The failing set is the **known gap**, anchor by anchor:

- **The three F-16vMig29 missile Pk anchors** (AIM-9X 0.05469, R-73 0.01905, R-27
  0.00266 — 2 kills / 752 shots) — below the 0.1 floor. The loss-class breakdown (the
  endgame report, 100 seeds): the AIM-9X expires short on 374 of 640 shots (median
  closest approach 346 m — the IR seeker's finite motor outlived only inside ~350 m of
  a defending MiG-29) and the shots that arrive roll the fuze at a median Pk of 0.174
  (23 decoyed by flares); the R-73 expires on 318 of 525 (median 942 m — the
  shortest-range missile in the catalogue still expires the most, its 3.3 m lethal
  radius the thinnest fuze target: median Pk 0.014, 212 decoyed by flares); the R-27
  expires on 650 of 752 (median 959 m) and loses 260 more to pitbull — the SARH
  guidance cut when the target leaves the seeker's gimbal — plus 219 chaff decoys and
  91 terrain impacts, leaving 8 fuze outcomes (median Pk 0.285: the shots that *do*
  arrive are lethal — they just don't arrive; its 98.9% gate disagreement is the
  highest in the catalogue). The terminal turn budget against a defending target is the
  shared limiter, not the guidance law or the launch discipline alone. The R-27's
  chronicle is the leg's dynamics-dependence again: its **second kill lands at 100
  seeds** (2/752 — P5's first kill survived the arc's reshuffle; dead again at the
  20-seed subset, 147 shots / 0 damaging hits — the guard fires there and the subset's
  pins carry it). C2 closed the leg's fifth anchor: the gun (0.00518 → 0.00317 at C2,
  0.00306 at the epoch baseline — inside the 1/200 ceiling).
- **The three F-22vSu35 missile Pk anchors** (AIM-9X 0.07007, R-73 0.0129, R-77
  0.04524) — below the 0.1 floor. Same expired-short + terminal-roll structure, with
  one exception that names the mechanism: the R-73 expires on 711 of 1 163 shots
  (median 977 m, 450 flared — now its largest loss class, fuze median Pk 0.017 — the
  same thin-rod geometry as the F-16 leg's); but the **R-77 is Pk-failed-dominated
  (912 vs 323 expired** — the only weapon of the nine whose residual is not the energy
  budget): its 1 024 fuze outcomes roll a median Pk of 0.032 — the SARH
  illumination-loss path (the indirect notch defeats it before the terminal phase) and
  the fuze lethality, not the motor. **The leg's third anchor re-opens at the
  flight-behavior arc**: the AIM-9X closed at the pilot-smoothing epoch (0.05798 →
  0.1188 — 91/766; the first closure since decision point 2) and re-opens with the arc
  (0.1188 → 0.07007 — 59/842): the un-yoyo'd merges + the reshaped evasion cost the IR
  fight — the shots still reach (the 457 expired shots' median closest approach drops
  to 293 m, its fuze median Pk 0.176) but the terminal roll no longer converts; the
  20-seed slice's 0.07059 foreshadowed the authority's move, not scatter. A documented
  dynamics coupling, not an anchor edit. The AIM-120D's chronicle is the leg's dynamics
  coupling in miniature: closed by the Tier-4 exit (0.10009), re-opened by C2's
  re-shaped dynamics (0.09109), held open under C7 (0.09381), closed at the 20-seed
  subset by G1's aspect-aware RCS — re-opened by G3's re-shuffle at the Phase 4
  baseline (0.09652), and **closed at the Phase 5 epoch** (0.15633 — the F1/F2/F4
  cumulative endgame work; the F-16 leg's parallel closure at 0.12897 resolves F3's
  carry-over); it holds through the pilot-smoothing (0.1488 — 168/1129) and the arc
  (0.1366 — 159/1164) baselines. The R-73's gap is the seeker-precision residual (its
  3.3 m lethal radius is corroborated by missilery.info's ~3.5 m figure); the R-77's is
  the SARH illumination-loss path.
- **The WWII dogfight's TTFK anchor** — 56.1 s is below the
  1-minute floor ("a dogfight's first kill typically comes within 1–5 minutes"). The
  first kill is **pass-geometry limited, not damage limited**: W5's range-degraded
  dispersion did not move it (the WWII dogfight is arc-crossing dominated — in a sustained
  turning fight the target sweeps a long arc during the round's flight time, so even a
  widely scattered chord still crosses the arc), and C2's design-space sweep confirmed it
  from the damage side — a 5 m lethal radius moved the median 56.2 → 58.1 s, a quadratic
  taper 58.4 s (and broke the exchange-ratio anchor, 2.15), and a hard within-8 m cutoff
  75.9 s only by gutting the lethality spread (Pk 0.00033 near the anchor floor, ratio
  2.85, 11/100 kill-less battles). The measured first-kill miss distances cluster around the
  lethal radius (p50 ≈ 11.1 m; 33/100 inside 8 m), but the opening burst that scores the
  first kill lands enough hits — even at reduced per-round damage — within the first
  sustained pass, so the timing is the merge dance's, not the damage grind's. The
  Phase 5 epoch leaves the leg byte-identical (guns-only — the F-track has no missile
  model for the props to move); the pilot-smoothing epoch couples it through the gun's
  stable platform (the gun Pk lifts 0.00116 → 0.00141 — ~711 rounds/kill, inside the
  published spread) and the opening exchanges tighten (the TTFK eases 57.8 → 54.6 s —
  still under the floor; the pass-geometry story holds, the timing just moves a little
  earlier); the flight-behavior arc's F3 gate reshapes the props' merges too (the gun Pk
  lifts again 0.00141 → 0.00143 — ~700 rounds/kill, 570 of 398 934 rounds, and the TTFK
  moves back 54.6 → 56.1 s — still under the floor; the reshaped merges delay the first
  pass by ~1.5 s; the pass-geometry story holds); a known-gap canary by decision 2.
- **The AGM-88C Pk anchor** (0.06063 — 97 of 1600 at the epoch baseline) — below the Desert
  Storm HARM floor of 0.2. C4's
  **reachability gap is closed** by the named HARM content (seeker range = launch range,
  Mach 2.5): the resolved shots reach the emitter (median miss 1.4 m, median fuze Pk
  0.948 — 97 of the C's 105 fuze draws kill), so in-envelope guidance is not the limiter. The residual Pk gap
  is **flyout attrition on re-targeted follow-ons**: the fixed battery dies to the first
  ARM of the salvo, so the follow-on ARMs re-target the distant mobile SAM
  (20 m/s) and either run out of motor budget en route or terrain-impact — the C's 1 186
  expired shots have a median closest approach of 35 085 m (309 more terrain-impact), the
  E's 1 373 expired shots 22 603 m (224 terrain) — salvo overkill by
  design, not a guidance defect. At the epoch baseline the salvo economics shift three
  shots: in three of the 100 battles the battery does not die to a C's first, and a
  re-targeted E finds the still-live emitter and kills it (the AGM-88E's 3 kills of 1600 —
  the 97 + 3 = 100 ground kills, one site per battle either way; the Track I baseline's
  single E kill was one shot of the same cascade). The Desert Storm record (0.20–0.28
  sites/missile) reflects
  WILD WEASEL tactics (multiple ARMs per active emitter, hits that often disable rather than
  destroy); the model's one-site-per-battle, first-shot-kill semantics make every follow-on
  a wasted one. A documented model gap (a tactic/semantics gap, not the reachability gap),
  not a regression — a known-gap canary by decision 2.
- **The SAM Pk anchor** — unmeasurable: the SAM never fires (0 of 8 missiles at the epoch
  baseline) — the stand-off suppression kills the fixed battery before the package enters
  its envelope, so the Vietnam SA-2 band [0.009, 0.057] cannot be exercised (a positive
  floor against a zero-shot weapon). A documented gap, not a regression — a known-gap
  canary by decision 2. **I2 re-enables the anchor on another leg:** the naval leg's ship
  SAM *is* the same generic "SAM" type engaging the same target class, and it fires — the
  band is measured there and **closes at 0.04709** (100 seeds — and at both cadences:
  the pilot-smoothing epoch pulled the 20-seed slice inside, the I1-era 0.8% subset open
  is gone, and the flight-behavior arc's reshaped package evasion keeps it inside —
  306/6498), so the anchor is no longer
  globally dormant; this record stays valid for the C4 leg (the SAM still never fires under
  stand-off suppression).
- **The loss-exchange anchor** (0.0 aircraft per site destroyed) — **closed by C5** (was
  0.14 at C4). Stand-off suppression is loss-free: the fixed battery dies to the first
  AGM-88C before the package enters the SAM envelope, so no aircraft is lost — the
  exchange 0.0 sits inside the published SEAD ceiling [0, 0.1]. The underlying model gap — the IADS's undiminished lethality (no
  suppression or radar-shutdown dynamics) — is no longer *exercised* on this leg (the
  stand-off route avoids the envelope entirely); a future penetration of the envelope would
  still measure it. The published exchanges (~0.05–0.07) come from campaigns where
  suppression and multi-site kills both applied; the model's stand-off semantics reach the
  low exchange by never entering the envelope.

A scoping note across the IR anchors — **IIR/IRCCM flare discrimination** (measured
2026-12-20; deferred behind decision 10 (a); decision point 11 in the plan). F4's
seduction keys on `IsRadarGuided` only: every IR seeker — the AIM-9X's imaging-IR
(IIR/IRCCM) seeker included — shares one flare-seduction physics, while the radar side
already discriminates (the ARH's chaff ×0.25). The scope probe measured what imaging-IR
discrimination would buy: a factor scaling the seduction of the five FPA seekers (AIM-9X,
ASRAAM, IRIS-T, MICA-IR, PL-10 — the would-be `imagingIR` set), the legacy IR (R-73 and
friends) untouched as the control. The probe loop is `ValidationMatrix.Run` — its 20-seed
found set matches the `MatrixPins` PrSubset pins bit-for-bit (AIM-9X 0.01587, 2/126) —
and factor 1.0 is bit-identical to the baseline (the hook is a no-op when it should be).

The loss-class picture (100 seeds, the probe's own baseline at the current HEAD — the
recorded anchor values above predate lever 3 + 10 (c) and re-derive at the epoch
boundary): the harm is **re-lock energy cost, not missile loss**. The AIM-9X's 2 s
`reacquireDelay` re-acquires 93–95% of its decoys (F-16 leg 215/226 events, F-22 leg
285/306); each event is a 2 s straight coast on a boost-only motor (the AIM-9X and the
R-73: `boostTime` 2.0, `sustainTime` 0.0) — drag bleeds the speed the terminal engagement
needs, and the re-locked missile expires short (AIM-9X's largest loss class: 424 of 581
expired on the F-16 leg, 465 of 725 on the F-22 leg). The stuck remainder (4.9–6.9%) is
the smaller loss — those missiles die where they coast (flight minimum median 888 m /
868 m). The R-73's decoys never re-acquire (100% stuck on the F-16 leg, 99.3% on the
F-22 leg) — its JSON omits `reacquireDelay`, the loader default 0 = "cannot re-acquire"
(the side-finding: a data-level question of its own, decision point 11).

The dose-response (20 seeds/leg — AIM-9X Pk against the seduction factor):

| factor | 1.0 | 0.5 | 0.3 | 0.15 | 0.0 |
|--------|-----|-----|-----|------|-----|
| F-16 leg | 0.016 | 0.041 | 0.049 | 0.065 | 0.074 |
| F-22 leg | 0.050 | 0.030 | 0.045 | 0.049 | 0.045 |

The comparison is internal to the probe — same seeds, same harness, only the factor
varies. The F-16 leg is monotonic (the AIM-9X decoy events 47 → 26 → 18 → 7 → 0); the
F-22 leg is flat/noisy — its IR residual isn't decoy-driven. The control confirms the
hook's selectivity: the R-73's decoy events sit at 41–43 (F-16) / 56–75 (F-22) at every
factor, including 0.0 — a legacy type the factor must not touch. The decisive 100-seed
pair (baseline vs 0.3): the F-16 leg's AIM-9X 0.017 → 0.049 (10 → 29 kills of 581/589
shots — +19 kills, the kill ratio 3.25 → 4.76), the expired-short class shrinking 424 →
349; the F-22 leg 0.040 → 0.042 (29 → 30 — noise); pooled 0.030 → 0.046 (+52%). The
radar side moves only by reshuffle (the AIM-120D 0.114 → 0.103 / 0.130 → 0.129 — the
factor never touches it).

The verdict: **a fidelity fix + partial closure, not an anchor closure** — even at factor
0 (perfect flare discrimination) the F-16 leg's AIM-9X Pk is 0.074 at 20 seeds, under the
0.1 floor: the expired-short energy budget (decision 10 (a), the motor/energy unit) is the
anchor-closer, so the discrimination unit sequences *after* (a) and re-pins on top of it.

C2 closed the two gun anchors it was scoped for: the **WWII gun Pk** (0.00201 → 0.00125 —
inside the 1/600 ceiling; ~800 rounds/kill, inside the published spread of 7.7 mm ~608
best case to 30 cal ~4500) and the **F-16 gun** (0.00518 → 0.00317 — inside the 1/200
ceiling); the F-22 gun (0.0023) stays inside too. The mechanism is the marginal-hit damage
semantics: a round's damage scales with how close its path actually came — full inside the
8 m lethal radius, tapering linearly to zero at the 20 m sweep edge — the gun-side analogue
of the missile's T2.2 miss-distance lethality.

The kill-ratio chronicle — how the F-16's edge crossed the documented ≥2× floor across
the units — is in [validation-history.md](validation-history.md).

This is an honest signal, not a defect of the harness — the anchors are informational:
`--validate` prints them but exits on the guard only, and the Slow canary
(`OutcomeDistributionTests`) asserts the guard while pinning this exact failing-anchor
set, so the moment a future unit closes a gap the pin fails on purpose and the docs get
updated: **the pilot-smoothing epoch is exactly that moment** — the F-22's AIM-9X closes
(0.05798 → 0.1188), the pin fails on purpose, and this record gets updated (the epoch's
first known-gap closure since decision point 2) — and **the flight-behavior arc is the
reverse moment**: the same anchor re-opens (0.1188 → 0.07007), the pin fails on purpose
again, and the record gets updated again (nine gaps; a dynamics coupling, not an anchor
edit). The Tier 4 exit asked for the IR/BVR Pk inside these externally anchored bands —
delivered as far as the model allows: C2 closed both gun anchors it was scoped for (the
WWII gun and the F-16 gun) and the F-22 gun stays closed; **F1–F4 closed both AIM-120D
anchors** (the F-16's at 0.12897, the F-22's at 0.15633 — the first BVR anchors the
F-track closed, and the F-22's chronicle — Tier-4 exit closed, C2 re-opened, C7 held
open, G1 closed at the subset, G3 re-opened, F1/F2/F4 closed for good — is the leg's
dynamics coupling in miniature); and **decision point 2 (F5, 2026-12-12) resolved the
residual failing set** — the six low-Pk missiles, the WWII TTFK, and the SEAD AGM-88C /
SAM — as dated known-gap canaries at their published floors (no anchor moves; the
physics arguments above are the record), **the pilot-smoothing epoch (P5,
2026-12-15) closes one of the six** (the F-22's AIM-9X — the smoothed pilots hold the
launch envelope; eight gaps remain), and **the flight-behavior arc (2026-12-15) re-opens
it** (the reshaped evasion costs the IR fight; nine gaps remain). C4 added the combined-arms leg's two failing
anchors; C5
**closes the loss-exchange one** (stand-off suppression is loss-free: 0.0 per site, inside
[0, 0.1]) and re-keys the ARM anchor to the named AGM-88C — which **still fails** (0.06063 <
0.2), on flyout attrition on re-targeted follow-ons (salvo overkill) rather than the
placeholder's reachability gap (which the named content closes). C5 also makes the SAM anchor
**unmeasurable** (the SAM never fires under stand-off suppression — a documented gap, not a
regression; the naval leg's ship SAM closes the same band at both cadences — 0.04709). The
SEAD leg's failing set is these two anchors, both pinned as known gaps by
decision 2, neither a regression. What would move the nine: the expired-short energy
budget is the common limiter — a missile motor/energy unit (the kinematic gap F0 named
that Track F did not own) is the candidate that would close the IR/SARH residuals (the
F-22's AIM-9X chronicle — closed at P5, re-opened by the arc — is the evidence the chain
moves when the pilot's chase changes); the R-77's is fuze/illumination physics; the
AGM-88C's is salvo semantics; the SAM anchor needs a penetration of the envelope to
measure at all.

## Measured baselines (100 seeds, flight-behavior arc)

| Engagement | Blue kills | Red kills | Kill ratio | Battles W/L/T | Decisive ends | Median TTK¹ | Survivors B/R | Crashes B/R | Landed B/R |
|---|---|---|---|---|---|---|---|---|---|
| `F16vMig29` | 318 | 70 | 4.54 | 86/3/11 | 54 | 411.7 s² | 725 / 480 | 5 / 2 | 509 / 399 |
| `SpitfirevBf109` | 331 | 239 | 1.38 | 54/19/27 | 100 | 56.1 s² | 245 / 315 | 316 / 154 | 67 / 250 |
| `F22vSu35` | 441 | 146 | 3.02 | 91/3/6 | 16 | 409.2 s² | 640 / 353 | 14 / 6 | 377 / 191 |
| `F15ExvSamNetwork` | 0 | 0 | 1.00 | 0/0/100 | 0 | — | 800 / 0 | 0 / 0 | 600 / 0 |
| `Fa18FvSurfaceGroup` | 0 | 306 | 0.00⁴ | 0/98/2 | 2 | 401.8 s⁴ | 472 / 0 | 22 / 0 | 76 / 0 |

¹ Median over the battles that had kills.
² The first kill is convergence-bound in the BVR engagements: the sides start ~280 km
apart and close on the center before any shot is possible.
³ The SEAD leg has no TTFK under C5: stand-off suppression kills no aircraft (the fixed
battery dies before the package enters its SAM envelope), so the median is over zero
battles — the quantity is dropped, not zero.
⁴ The naval leg (I2, measured 2026-12-13; re-measured at the flight-behavior arc):
the kill ratio 0.00 is degenerate — Blue's strike package fields no air-to-air weapons
(2×AGM-84D per jet) and Red fields no aircraft, so the air-side exchange is 0 Blue /
306 Red kills; the mission metric is the **ship-kill rate** (1.0 hull per battle — the
salvo buys exactly one). The median TTFK 401.8 s counts *aircraft* kills (the ship-SAM
attrition), not ship sinks. (SEAD's 1.00 is a 0-0 kill tie by the d2 convention; naval is
0-306.) Survivors 472 = 800 − 306 (killed by the ships' SAMs) − 22 (crashed); of those,
76 landed and the rest were still on station at the 45k cap (only 2 of 100 battles end
decisively — the surface group is never fully destroyed, so the wing never fully retires).

The epoch's moves, leg by leg (the chronicle is in
[validation-history.md](validation-history.md)): **the flight-behavior arc (F2/F3) changes
how the AI pilots defend and merge** — the F-pole selector's fast-jet escape becomes the
geometric Break, the pilot-level flap guard kills the 1.1 s stub cycle, and the merge
yo-yo is gated on climb authority at the up-leg's half throttle — and the un-yoyo'd
merges converge faster on every air-to-air leg. The F-16's edge grows (333/90 → 318/70,
ratio 3.7 → 4.54 — decisive ends 58 → 54) and **the R-27's second kill lands** (2/752 —
its baseline re-centers on a non-zero Pk for the second time); the WWII dogfight reshapes
under F3's gate too (322/232 → 331/239, ratio 1.39 → 1.38 — still near-parity; the
attrition split reshapes again: crashes 321/163 → 316/154, landings 64/278 → 67/250); the
F-22's edge shrinks (441/123 → 441/146, ratio 3.59 → 3.02 — the Su-35's kills rise as the
reshaped evasion pays; decisive ends 22 → 16) and **its AIM-9X anchor re-opens** (0.1188 →
0.07007 — the P5 closure was real at its baseline, but the un-yoyo'd merges + the reshaped
evasion cost the IR fight). **The SEAD leg stands byte-identical** (stand-off suppression
never reaches the evasion layer — the battery dies before the package enters its envelope;
the AGM-88C/E tallies hold exactly: 97 / 3, the landings 600) and **the naval leg keeps its
character** (exactly one hull per battle, 100/100; the AGM-84D byte-identical 100/1600 —
the salvo's geometry is fixed) while its cost side reshapes with the package's new evasion:
the ship SAM eases 3.22 → 3.06 jets/battle (322/6264 → 306/6498, Pk 0.0514 → 0.04709 —
the Vietnam anchor stays closed at both cadences), crashes 18 → 22, landings 95 → 76. The
golden moves (`df14dcf9…` → `078082f1…`) — behavior-changing by construction: every evade
selection and maneuver start/stop moves the command stream; neither change touches the RNG
(the flap guard is timer arithmetic, the gate pure arithmetic over existing state).

The SEAD leg's mission metric is the ground-kill rate: **100 sites destroyed / 100 battles
= 1.0 per battle** — exactly the fixed SAM battery every battle, now killed at stand-off
range (the first AGM-88C destroys it while the package is still outside its envelope — the
C5 measurement put the kill at 110–148 km, the package ~40 km out; the EW radar and the
roaming mobile SAM stay out of reach) — for a combined-arms loss
exchange of **0.0 aircraft lost per site destroyed** (stand-off suppression is loss-free;
the C4 baseline's 0.14 is gone). Red fields no aircraft, so the Red-side
survivor/crash/landed columns are zero (aircraft-only statistics; the ground tallies are
separate). The bombs are a separate, unexercised quantity: 0 released across the 100 seeds
(the battle-level geometry is the binding constraint — the 9 km-altitude ballistic solution
drifts ~13 km downrange and the route passes 4.5–46.6 km from the targets); the drop
mechanism is pinned by the unit canaries (`BombTests`), not the matrix.

The naval leg's mission metric is the ship-kill rate: **1.0 ship sunk per battle (100/100)** — exactly one hull, the corvette (the nearest to the strike package; the whole 16-round salvo commits on it, the side action's best-contact scan does not re-target while a ship lives, and the rest of the defended group survives every battle) — against an attrition side of **3.06 jets lost per battle** (the ships' area-defence SAMs: 306 of 6 498 shots, Pk 0.04709, inside the Vietnam anchor at **both cadences**). The overkill tail is the dilution story: 1 456 of the 1 600 AShMs the gate predicted to hit expire short of the fuze gate (the AGM-84D's short-expiry energy budget chasing the sea-skimming run), and the 144 that close yield 100 damaging hits — every one a sink, the lethal radius equal to the 30 m proximity fuze (Damaging = Kills = 100; no AShM wound class exists at this fuze geometry). Red fields no aircraft, and ships do not shoot at ships, so the Red-side survivor/crash/landed columns are zero (aircraft-only statistics; the ship tally is separate — `BlueShipsSunk` 100, `RedShipsSunk` 0).

Per-weapon Pk (kills per shot, aggregated over the 100 seeds):

| Engagement | Weapon | Shots | Kills | Pk |
|---|---|---|---|---|
| `F16vMig29` | AIM-120D | 922 | 98 | 0.10629 |
| | AIM-9X | 640 | 35 | 0.05469 |
| | gun | 79 426 | 243 | 0.00306 |
| | R-27 | 752 | 2 | 0.00266 (its second kill — the dead-weapon guard stays quiet at 100 seeds; it re-fires at the 20-seed subset, 147 shots / 0 damaging hits) |
| | R-73 | 525 | 10 | 0.01905 |
| `SpitfirevBf109` | gun | 398 934 | 570 | 0.00143 |
| `F22vSu35` | AIM-120D | 1 164 | 159 | 0.1366 |
| | AIM-9X | 842 | 59 | 0.07007 (the ≥0.1 anchor RE-OPENS — the P5 closure re-opens with the arc's reshaped evasion; the known-gap set grows 8 → 9) |
| | gun | 101 456 | 288 | 0.00284 |
| | R-73 | 1 163 | 15 | 0.0129 |
| | R-77 | 1 459 | 66 | 0.04524 |
| `F15ExvSamNetwork` | AGM-88C | 1 600 | 97 | 0.06063 |
| | AGM-88E | 1 600 | 3 | 0.001875 |
| | SAM | 0 | — | — (never fired: stand-off suppression) |
| `Fa18FvSurfaceGroup` | AGM-84D | 1 600 | 100 | 0.0625 (every damaging hit sinks — the lethal radius equals the 30 m proximity fuze, Damaging = Kills = 100; the dilution is the 1 456/1 600 short-expiry tail chasing the sea-skimming run) |
| | SAM | 6 498 | 306 | 0.04709 (the ship area-defence; inside the Vietnam anchor [0.009, 0.057] at **both cadences**) |

### Reading the baselines

- **F16vMig29 — the F-16 edge is decisive (4.54); the flight-behavior arc grows it and the
  R-27 lands its second kill.** The F-16 destroys 318 vs 70 (86 of 100 battles won, 3 lost,
  11 tied — it never loses the aggregate). The un-yoyo'd merges (F2's geometric Break + the
  flap guard, F3's climb-authority gate) converge faster on every exchange: the edge grows
  (333/90 → 318/70, ratio 3.7 → 4.54 — the ≥2× ratio anchor still passes), the decisive ends
  nudge down (58 → 54), and the median TTFK lifts 410.4 → 411.7 s (the first kill is
  closure-limited, not sensor-limited). **The crash path reshapes**: crashes 1/11 → 5/2 —
  the Break's geometric exit and the faster convergence change who runs out of energy vs who
  goes in (landings 489/378 → 509/399). The missile Pks move with the reshaped fight: the
  AIM-120D 0.11371 → 0.10629 (98 of 922 — **the ≥0.1 anchor holds, with a thinner margin**),
  the AIM-9X 0.05488 → 0.05469 (35/640), the R-73 0.01604 → 0.01905 (10/525); and **the
  R-27 lands its second kill** (2/752 — 0.00266): P5's first kill survived the arc's
  reshuffle, and the baseline re-centers on a non-zero Pk for the second time (dead again at
  the 20-seed subset — 147 shots / 0 damaging hits — the guard fires there and the subset's
  pins carry it). The gun Pk holds (0.00328 → 0.00306, 243 of 79 426 rounds, inside the
  1/200 ceiling). **Three Pk anchors still fail** (the AIM-9X, R-73, R-27 below the 0.1
  floor) — decision-2 known-gap canaries: the expired-short energy budget + the terminal Pk
  roll.
- **F22vSu35 — the F-22 wins decisively (3.02); the flight-behavior arc shrinks the edge
  and re-opens the leg's AIM-9X anchor.** The F-22 destroys 441 vs 146 (91 of 100 battles
  won, 3 lost, 6 tied — it never loses the aggregate). The leg is built on the detection gap
  (the anchored 0.0025/0.025/0.02 m² against the Su-35's modelled 0.45/1.35/0.72 — a
  2.45–3.66× range advantage by aspect), and the arc's reshaped evasion pays on both sides:
  the Su-35's kills rise as its Break-based defense lands (123 → 146), the edge shrinks
  (441/123 → 441/146, ratio 3.59 → 3.02 — the ≥1.5× anchor still passes), the decisive ends
  nudge down (22 → 16 — the reshaped merges kill sooner), the median TTFK lifts 404.2 →
  409.2 s, and the crashes hold their mission-kill character (13/7 → 14/6). The AIM-120D
  0.1488 → 0.1366 (**the ≥0.1 anchor holds** — 159/1164), the gun holds (0.00244 → 0.00284,
  288 of 101 456 rounds — inside the ≤1/200 anchor), and **the leg's AIM-9X anchor re-opens**:
  it closed at the pilot-smoothing epoch (0.05798 → 0.1188 — the first known-gap closure
  since decision point 2) and re-opens with the arc (0.1188 → 0.07007 — 59/842): the
  un-yoyo'd merges + the reshaped evasion cost the IR fight — the shots still reach (the
  expired-short median drops to 293 m) but the terminal roll no longer converts; the 20-seed
  slice's 0.07059 foreshadowed the authority's move, not scatter. A documented dynamics
  coupling, not an anchor edit — **the known-gap set grows back to nine**. The R-73 0.01274
  → 0.0129 (15/1163 — its 450 flared shots are now its largest loss class), the R-77 0.04127
  → 0.04524 (66/1459 — still Pk-failed-dominated, 912 vs 323 expired). **Three missile Pk
  anchors fail** (the AIM-9X, R-73, R-77 below the 0.1 floor) — decision-2 known-gap
  canaries: the expired-short energy budget (the R-73's — median closest approach 977 m on
  its 711 expired shots) and, for the R-77, the Pk-failed-dominated fuze/illumination
  physics (the one weapon whose residual is not the motor).
- **SpitfirevBf109 — the flight-behavior arc's F3 gate reshapes the props' merges; the
  near-parity edge holds and the TTFK residual stays pass-geometry limited.** The leg was
  guns-only through the F-track; the arc couples it through the pilot's merge behavior: F3's
  climb-authority gate refuses the props' merge yo-yos (no airframe holds a real climb at
  merge speed on half throttle), so the opening exchanges reshape. The edge stays near-parity
  (322/232 → 331/239, ratio 1.39 → 1.38 — still inside the near-parity expectation: Battle
  of Britain claimed ~1.8:1; postwar analysis ~1:1–1.2:1 — the anchor band [0.8, 2] passes),
  the gun Pk lifts again (0.00141 → 0.00143 — 570 kills on 398 934 rounds, ~700 rounds/kill,
  inside the 1/600 ceiling and the published spread: 7.7 mm ~608 best case, 30 cal ~4500),
  and the **attrition split reshapes again**: crashes 321/163 → 316/154, landings 64/278 →
  67/250 — the reshaped merges change who runs out of fuel vs who goes in, while every battle
  still ends decisively (100/100). The TTFK moves back 54.6 → 56.1 s (still below the
  1-minute floor: the reshaped merges delay the first pass by ~1.5 s; the C2 design-space
  sweep showed the first kill is pass-geometry limited, not damage limited — the arc-crossing
  geometry lands enough hits in the opening sustained pass regardless of per-round damage;
  the timing just moves a little later) — the leg's one failing anchor, a decision-2 known-gap
  canary. The picture is two-sided: the Spitfire wins 54 of 100 battles (the Bf 109 19, 27
  ties) and edges the kills (331 vs 239). The bands below pin this *measured* baseline
  (regression detection). The near-parity direction pin stays retired (the engagement has no
  banded side — the edge has now flipped on both sides across the baselines:
  1.71→0.92→1.16→1.22→1.34→1.48→1.69→1.75→1.74→1.39→1.38 — and the kill-rate bands, ±20%
  each, bound the ratio); a deliberate balance change updates the bands consciously.
- **F15ExvSamNetwork — stand-off suppression holds untouched; the flight-behavior arc never
  reaches this leg.** The character is unchanged from C5 — and the arc confirms it is
  untouched: the salvo goes out at stand-off range (the AGM-88's seeker range equals its
  launch range, Mach 2.5), the first AGM-88C kills the fixed battery while the package is
  still outside its envelope — before the battery ever fires (0 of 8 missiles; the SAM anchor
  still reads "never fired") — loss exchange 0.0 per site destroyed, the ground-kill rate
  1.0 (the EW radar and the mobile SAM survive). All 100 battles are 0-0 ties (0W/0L/100T),
  0 decisive ends (every battle runs to the 45 000-tick cap; the package loses no jet,
  800/800 survive, 600 fly home and land). **The leg stands byte-identical to the
  pilot-smoothing baseline**: stand-off suppression never reaches the evasion layer — the
  battery dies before the package enters its envelope, so F2/F3's reshaped defense and merge
  behavior have nothing to touch. The weapon tallies hold exactly: the AGM-88C 97 of 1600
  (0.06063 — the C4 band's effectiveness holds) and the AGM-88E 3 of 1600 (97 + 3 = 100
  ground kills, one site per battle). The bombs never release (the battle-level geometry is
  binding: the 9 km-altitude ballistic solution drifts ~13 km downrange and the route passes
  4.5–46.6 km from the targets) — the mechanism is pinned by the unit canaries (`BombTests`),
  not the matrix. The leg is the matrix's most stable character: its guards are clean at both
  cadences; its two failing anchors (the AGM-88C's effectiveness, the SAM's unmeasurability)
  are the standing decision-2 known gaps.
- **Fa18FvSurfaceGroup — a stand-off salvo buys one hull and pays in attrition; the arc
  reshapes the package's evasion and eases the SAM attrition.** The character is the
  air-vs-surface exchange (C4's naval half): the package launches its AShMs from stand-off
  (the 120 km envelope) and the whole 16-round salvo commits on the *nearest* hull (the side
  action's best-contact scan does not re-target while a ship lives) — the corvette sinks,
  **exactly one ship per battle at both cadences** (100/100, 20/20), while the rest of the
  defended group survives. **The AGM-84D's kill record is byte-identical to the previous
  epoch** (100 kills / 1600, Pk 0.0625 — the salvo's geometry is fixed and the epoch does not
  move it): 1 456 of the 1 600 shots the gate predicted to hit expire short of the fuze gate
  (the short-expiry energy budget tail — the same common limiter the IR/SARH residuals carry;
  1 454 → 1 456), and the 144 that close yield 100 damaging hits — all inside the lethal
  radius, which equals the 30 m proximity fuze, so every fuze success is a sink and no AShM
  wound class exists (Damaging = Kills = 100). The cost side is the defended sea area's
  teeth: the ships' area-defence SAMs shoot **3.06 jets per battle** (306/6 498, Pk 0.04709 —
  the previous epoch's 3.22 / 322 / 0.0514; the arc's reshaped package evasion — the
  geometric Break and the flap guard — gives the SAM slightly less to chew on), and **the
  ship SAM's Pk lands inside the published Vietnam SA-2/SA-3 spread [0.009, 0.057] at both
  cadences** (0.04709 at 100 seeds; the 20-seed slice's 0.05679 stays a hair under the
  ceiling): this is the anchor the C4 SEAD leg left dormant (the SAM never fires under
  stand-off suppression) that I2 re-enables. The Blue kill rate is the structural [0, 0] pin
  of the one-sidedness (Red fields no aircraft); the ship-kill rate (1.0/battle) is the
  mission metric. The AGM-84D is banded, not anchored (the Falklands n=5 quantity ambiguity —
  the C5 dropped-SAM-band precedent). 0W / 98L / 2T by kills (the Red "wins" are the
  attrition side's), 2 decisive ends (the surface group is never fully destroyed, so the wing
  never fully retires — 98 battles run to the 45k cap), 22 crashes / 76 landings. The leg's
  character is the epoch's control: the mission — one hull, one way — is untouched by the
  arc; only the attrition margin moves.

The per-unit chronicles — what each unit and each epoch boundary changed in these
baselines — are in [validation-history.md](validation-history.md).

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
one-sided), the median time-to-first-kill band, — per leg — the ground-kill
rate (the C4 SEAD mission metric) or the ship-kill rate (the I2 naval mission metric), — and per-weapon Pk bands — **every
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
0-baseline Pk keeps its fixed ceiling. The bands have been re-derived nineteen times as the
measured baseline moved — T4.2(a) through T4.3(d) (eight times), the Tier-4 exit (W6,
the ninth), C1 (the tenth — the first to change *how the battle ends*), C2 (the
eleventh — the gun-lethality re-derivation; the WWII dogfight's baseline moves for the
first time since T4.3(c)), C4 (the twelfth — the combined-arms SEAD leg's first
measurement; the first to band a ground-kill quantity and the first whose baseline is
structurally lopsided, so the Blue kill-rate band is the [0, 0] pin of the one-sidedness
rather than a ±20% widening of a positive baseline), C5 (the thirteenth — the named
HARM content + bombs; the first to rewrite an engagement's *character*: the SEAD leg becomes
stand-off suppression, so the Red kill-rate band drops to the [0, 0] pin of a 0 baseline,
the TTFK band drops (no aircraft kill in any battle), the SAM Pk band drops (the SAM never
fires), and the AGM-88E's 0-kill baseline is pinned by the guard's TargetLost exemption
instead of a Pk band), C7 (the fourteenth — the radar track quality: the scan ripple +
the track confirmation ride the reported fire-control quality; both BVR legs reshape — each
side's edge grows — while the WWII dogfight and the SEAD leg stand byte-identical, and the
F-16's R-27 lands its one damaging hit of 584 shots, so the dead-weapon guard goes quiet),
and the Phase 4 epoch (the fifteenth — the first *epoch-boundary* re-derivation: the
cadence decision groups the behavior-changing units — G1's aspect RCS, G3's mass as state,
H1's latent horizon — and re-derives once for all three; the F-16's edge shrinks (4.23 →
3.27), the F-22's grows (4.69 → 6.0), the WWII dogfight moves for the first time since C2
(G3's prop burn re-shapes the attrition split), the SEAD leg keeps its character but its
ending moves (decisive ends 100 → 0), and the two stale guards the re-shuffle produced —
the F-16's AIM-9X 1% under its C7 floor, the F-22's R-73 12% under its — are absorbed),
and the Phase 5 epoch (the sixteenth — the second *epoch-boundary* re-derivation, carrying
the whole F-track at once: F1's seeker gimbal, F2's endgame guidance completion, F3's
warhead-class lethal radius, F4's countermeasure discrimination; the F-16's edge grows
(3.27 → 3.63), the F-22's shrinks (6.0 → 4.23 — the Su-35's kills rise as the endgame
work lands its missiles too), the WWII dogfight stands byte-identical (guns-only), the
SEAD leg shifts one landing (287 → 286 — an F1/F2 flyout-timing cascade), both AIM-120D
≥ 0.1 anchors close (0.12897 / 0.15633 — decision point 2 keeps the nine remaining gaps
as known-gap canaries), and the Phase 4 era's over-ceiling guards — all improvements —
are absorbed: green at both cadences, the dead-weapon guard silent everywhere), and the
Track I epoch (the seventeenth — the first Phase 6 unit to move the damage model, I1's
subsystem damage: every damaging aircraft hit now rolls a subsystem location (engine /
radar / controls / pilot) on top of the structural channel, and subsystem loss fires its
mission effect — so every air-to-air leg reshapes: the F-16's edge grows (3.63 → 4.23)
and its mission kills appear (crashes 0/2 → 6/8), the F-22's holds (4.23 → 4.03 — its
decisive ends ease 27 → 19 as the mission kills appear: crashes 0/0 → 12/9), the WWII
dogfight moves by one kill and reshapes its attrition split systematically (crashes
346/130 → 320/115, landings 98/233 → 117/268 — the fuel burn rides the live thrust, so a
gun-wounded engine sips less), and the SEAD leg stands byte-identical (stand-off
suppression kills no aircraft — the location model never reaches it); the epoch's one
genuine guard failure is the R-27's dead-weapon trip at both cadences (its one F5
damaging hit did not survive the I1 RNG reshuffle — the C1/C2/C7 dynamics-dependence),
and the F-16's AIM-120D band floor moves **below** the 0.1 anchor floor — a documented
choice, the measured Pk 0.10359 clears both), and the pilot-smoothing epoch (the
eighteenth — the review plan's fourth *epoch boundary*: the twitch-fix arc P1–P6 + P4's
measured-untriggered close; the
smoothed pilots fly slightly less effective intercepts, so every air-to-air leg shrinks —
the F-16's edge 4.23 → 3.7, the F-22's 4.03 → 3.59, the WWII dogfight's 1.74 → 1.39 —
while the SEAD and naval legs keep their characters; the epoch's headline is **the R-27's
first kill** (1/735 — its baseline goes non-zero for the first time, retiring the
0-baseline fixed-ceiling exception: the 0 floor stays, the ceiling re-centers to
0.001633) and **the F-22's AIM-9X anchor closing** (0.05798 → 0.1188 — the first
known-gap closure since decision point 2); the four stale-band guard failures against the
old bands — the F-16's R-73 over its ceiling, the WWII gun Pk a hair over, the F-22's
R-73 under its floor and its AIM-9X far over — are all legitimate moves the re-centering
absorbed), and the flight-behavior arc (the nineteenth — the TacView-replay follow-through:
the evasion-realism units F2 (the F-pole selector's fast-jet escape becomes the geometric
Break + the pilot-level flap guard kills the stub cycle) and F3 (the merge yo-yo gated on
climb authority at the up-leg's half throttle — measured over the 36-airframe catalog: no
airframe holds a meaningful climb at merge speed on half throttle); the un-yoyo'd merges
converge faster on every air-to-air leg — the F-16's edge grows (3.7 → 4.54) and the R-27
lands its second kill (2/752), the F-22's shrinks (3.59 → 3.02) and its AIM-9X anchor
re-opens (0.1188 → 0.07007 — the known-gap set grows eight → nine), the WWII dogfight
reshapes under F3's gate too (1.39 → 1.38 — still near-parity), the SEAD leg stands
byte-identical (stand-off suppression never reaches the evasion layer) and the naval leg
keeps its character (one hull per battle; the AGM-84D byte-identical) while its cost side
reshapes with the package's new evasion (3.22 → 3.06 jets/battle); the two stale guards the
re-shuffle produced — the F-16's R-27 over its ceiling, the F-22's AIM-9X under its floor —
are absorbed) —
each time the same ±20% rule, the same character (the two 0-baseline
pins excepted), new baselines; the re-derivation chronicle is in
[validation-history.md](validation-history.md).

**I2 is not a re-derivation.** The ship-scoped fuze/terrain guard touches no air
leg, the golden is unchanged, and the four existing legs are byte-identical — their bands do
not move. What I2 adds is the **fifth leg** (`Fa18FvSurfaceGroup`), whose bands are that leg's
own first-measurement 100-seed bands under the same ±20% character-preserving rule (a new
baseline, not a re-centering of an existing one).

| Engagement | Blue kill rate | Red kill rate | Min ratio | Direction | Median TTFK | Ground / ship kills | Pk bands |
|---|---|---|---|---|---|---|---|
| `F16vMig29` | [2.544, 3.816] (base 3.18) | [0, 0.84] (base 0.7) | ≥ 1.5 (base 4.54) | Blue never loses | [329.36, 494.04] s (base 411.7) | — | AIM-120D [0.085033, 0.127549]; R-27 [0, 0.003191]; R-73 [0.015238, 0.022857]; AIM-9X [0.04375, 0.065625]; gun [0.002448, 0.003671] |
| `SpitfirevBf109` | [2.648, 3.972] (base 3.31) | [1.912, 2.868] (base 2.39) | — (base 1.38; near-parity, no requirement) | — (near-parity; no banded side) | [44.88, 67.32] s (base 56.1) | — | gun [0.001143, 0.001715] |
| `F22vSu35` | [3.528, 5.292] (base 4.41 — unchanged: the F-22's 441 kills hold exactly) | [0, 1.752] (base 1.46) | ≥ 1.5 (base 3.02) | Blue never loses | [327.36, 491.04] s (base 409.2) | — | AIM-120D [0.109278, 0.163918]; R-77 [0.036189, 0.054284]; R-73 [0.010318, 0.015477]; AIM-9X [0.056057, 0.084086]; gun [0.002271, 0.003406] |
| `F15ExvSamNetwork` | [0, 0] (base 0 — structural: Red fields no aircraft, so Blue can never kill one — the one-sidedness pin) | [0, 0] (base 0 — stand-off suppression: the battery dies before the package enters its SAM envelope; the C5 character pin, holds at the epoch boundary) | — (no requirement — one-sided; the loss-exchange anchor carries the realism check) | — (the strike mission is not a dominance pin) | — (no aircraft kill in any battle — dropped, C5) | [0.8, 1.2] (base 1.0) | AGM-88C [0.0485, 0.07275] |
| `Fa18FvSurfaceGroup` | [0, 0] (base 0 — structural: Red fields no aircraft, so Blue can never kill one — the one-sidedness pin) | [2.448, 3.672] (base 3.06 — the ship-SAM attrition, the leg's cost side; the epoch's reshaped evasion reshapes it: 322 → 306) | — (no requirement — one-sided; the ship-kill rate carries the mission check) | — (the strike mission is not a dominance pin) | [321.44, 482.16] s (base 401.8 — the first kill is an *aircraft* kill: the ship SAMs' attrition; the salvo's sinks are not aircraft kills) | [0.8, 1.2] (base 1.0 — the ship-kill rate, the mission metric: the salvo buys exactly one hull per battle, deterministic at both cadences) | AGM-84D [0.05, 0.075]; SAM [0.037673, 0.05651] |

The per-weapon Pk bands carry a specific duty beyond the aggregate ratio: a
guidance-model regression that *preserves* the aggregate ratio (the T3.4(d1) failure
mode — the R-27 behaving like the fire-and-forget AIM-120D) would still swap the two
sides' missile Pk and fail these.

The SEAD leg's AGM-88C Pk band ([0.0485, 0.07275]) pins the same effectiveness the placeholder
ARM carried under C4 (0.06063 — 97/1600 at the epoch baseline; the C4 band survives the re-key
and every epoch since: the same effectiveness under its real name); its anchor — the Desert Storm HARM
floor of 0.2 — still fails, now on flyout attrition
(the re-targeted follow-ons expire short on motor budget) rather than the C4 seeker-reachability
gap (see [External anchors](#external-anchors-t41e)). The AGM-88E carries no Pk band: its
baseline Pk is negligible (3 kills of 1600 at the epoch baseline — the salvo overkill shifted
two shots: in three battles now the battery does not die to a C's first, and a re-targeted E
finds the still-live emitter; the C5 0-kill baseline is pinned by the dead-weapon guard's
TargetLost exemption — every shot overkill → exempt — and at the epoch baseline the three
kills keep the guard silent either way; any shot that faced a surviving target still trips
the guard). The SAM Pk band is dropped (the SAM never fires under stand-off suppression —
there is nothing to band); its anchor (the Vietnam SA-2 band [0.009, 0.057]) is unmeasurable
— a documented gap, not a regression.

The F22vSu35 AIM-120D Pk anchor was closed by the Tier-4 exit work (the beam-authority
floor, the lethal-radius kill semantics, and the PN closing-clamp floor — 0.10491 →
0.10009 ≥ 0.1), but it re-opened on the C2 re-shaped dynamics (0.09109 — 9% below the
floor; the gun-damage taper reshapes every merge and the missile Pks move with them — a
documented dynamics coupling, not an anchor edit), stayed open under C7 (0.09381), was
closed at the 20-seed subset by G1's aspect-aware RCS, re-opened on the Phase 4 epoch
baseline's G3 re-shuffle (0.09652 — 3% below the floor), and **closed for good at the
Phase 5 epoch** (0.15633 — the F1/F2/F4 cumulative endgame work lifts it well over the
floor; the F16vMig29 one closes in the same epoch, 0.0897 → 0.12897, resolving F3's
carry-over — the F-track's first two BVR anchor closures). **Both hold under the I1
reshuffle**: the F-22's 0.15324 (barely touched) and the F-16's 0.10359 (cost ~20% by
the location-roll RNG reshuffle, still over the floor — marginally, and its band floor
now sits *below* the anchor floor, a documented choice); the F-16's re-opens at the
20-seed subset (0.09744 — sampling scatter around the nightly authority's 0.10359, the
F3/F4 subset-scatter precedent). **Both hold under the pilot-smoothing epoch too**: the
F-22's 0.1488 and the F-16's 0.11371 — the epoch's reshuffle lifts the F-16's back over
the floor with real margin (I1's marginal 0.10359 → 0.11371); the F-16's stays in band at
both cadences, the F-22's 20-seed slice runs 0.3% over its re-centered ceiling (sampling
residual, pinned as such — the nightly run is the authority). **The flight-behavior arc
thins both margins but both hold**: the F-16's 0.11371 → 0.10629 (the reshaped fight costs
it ~7%, still over the floor, and its band floor already sits below the anchor floor) and
the F-22's 0.1488 → 0.1366 (still over; the 20-seed slice holds inside the band). The per-tier
trajectory — how the Pk moved unit by unit, and what each move meant — is in
[validation-history.md](validation-history.md).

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
  max speed. The evasion *policy* — the phase timing (the Break/Notch safety caps), the
  climb rules (±80 m/s around 3 km, the −150 m/s extension), the altitude floor, and the
  hard-bank turn skeleton — is read from the shared `AI.DefenderProfile` card (B1): the
  same card the live BFM flies, so the two sides cannot drift by a one-sided edit (see
  [the defender policy card](#the-defender-policy-card-b1) below). Its radial escape is
  not the whole story. (An earlier draft flew the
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

The measured attribution — the pre/post-gate baselines that isolate the gate's effect
from the R-27 motor's and the SARH model's — is in
[validation-history.md](validation-history.md).

**Honest residual.** Even with the gate and the SARH model, short-range arrival is only a
minority of gate-blessed shots (the T4.3(d) measurement: AIM-120D 23.2% in F16vMig29,
48.8% in F22vSu35 — the [gate/flyout agreement](#gateflyout-agreement-t41c) diagnostic;
the Tier-4 exit changed the missile dynamics, so those numbers predate the current model —
the snapshot is in [validation-history.md](validation-history.md)). The dominant limiter
is the terminal guidance/turn budget against a defending target at close range, not the
gate: the majority of shots are already inside any no-escape range, so the gate cannot
move the shot count much. That residual is measured per weapon by the gate/flyout
agreement diagnostic (unit c), and the Pk gap it leaves is tracked by the external anchors
(unit e). Neither is a reason to widen the gate.

**Live-vs-gate coarseness (known, accepted).** The gate integration uses the target's
*true* state (a deterministic stand-in for the live, noisy CA-Kalman estimate) and ignores
the seeker's range/reacquire — so it is a near-perfect predictor in a tail-chase and
optimistic in a crossing. The measured optimism is large, not slight: ~54–99% of the
shots the gate blesses expire short of the target (the [gate/flyout agreement
diagnostic](#gateflyout-agreement-t41c) below quantifies it per weapon). The canonical
geometry is level (a flat line of sight, a level defender): the altitude differential and
a target's vertical component are coarseness the gate deliberately absorbs. The coarse
step and the early exit (a coasting missile slower than a receding target can never close
the gap) are conservative — they can only shrink the no-escape range, never grow it, so
the gate stays sound. The gate also has no map access: its terrain kill is the flat
`z = 0` datum, not `Terrain.HeightAt`, so on a real-elevation map it can bless a shot the
live sim would fly into a ridge. The canonical validation maps are flat; a terrain-aware
gate is future work.

### The defender policy card (B1)

The gate's defender model and the live `BfmController` used to each carry their own copy
of the same evasion numbers — the break/notch phase caps, the climb rules, the altitude
floor, the hard-bank turn skeleton — and the sync was enforced by comments only (T4.3(d)
had to update both sides by hand). B1 extracted the policy into one card,
`AI.DefenderProfile`, consumed by both sides; each side's *integration fidelity* stays
separate and deliberate (live: the full flight model with the real airframe and a
skill-scaled 1–3 s reaction; gate: a representative airframe in the two-body model with
the fixed 0.5 s reflex — it reacts *faster* than any live pilot, the safe direction for a
launch filter). The live `Aircraft.InstantaneousTurnRate` and the gate's
`MissileKinematics.DefenderTurnRate` are now the same `acos(1/n)` skeleton; the flight
model's own bank resolution is the *realization* side and stays in `FlightModel`.

The extraction was **measurement-first**: `DefenderPolicyCrossCheckTests` runs a
12-geometry sweep (AIM-120D/AIM-9X × head-on/tail/beam × 10/25 km) with both sides on
the same launch state — the live battle (launcher pinned straight, defender free to fly
its own evasion policy) against the traced two-body `Intercept` — and pins the measured
agreement (verdict, first live maneuver, divergence maxima). The extraction was then
verified **pure**: all 12 pinned lines and the golden came out byte-identical, so the
card is a faithful de-duplication — the drift the cross-check measures is *within* the
policy, not in the constants:

- **Verdict agreement 8/12.** The gate is *conservative* on three head-on shots it would
  refuse that the fly-out reaches (AIM-120D head-on 25 km, AIM-9X head-on 10/25 km — the
  AIM-9X head-on 10 km `Miss` is a reached shot whose Pk roll failed): safe for the fire
  gate. It is *optimistic* on one (AIM-120D beam 10 km: the gate says intercept, the live
  PN fly-out cannot convert a 90° beam aspect — the missile overshoots, spirals, and ends
  `OutOfEnergy` at ~305 s; a guidance-law divergence, secondary to defender policy). F2
  flagged the 8/12 ceiling as an F5 known-gap-canary candidate; F5's decision-2 review
  (2026-12-12) leaves it a **documented known gap** — the honest limit of the two-body
  gate model (the abort clause's own parenthetical anticipated it), pinned by
  `DefenderPolicyCrossCheckTests`, not a validation-matrix anchor; a future gate-fidelity
  unit owns it, not a tuning target.
- **Policy subset.** The gate models notch/break/extension; the live pilot flies a much
  larger set — `LagDisplacementRoll` on tail chases, `DefensiveSpiral`, `LowYoYo` cycles
  under the F-pole override, `DefensiveSplit`, `Scissors`. Radar head-on → notch matches
  the gate; the rest is gate-unmodelled.
- **MAW timing.** The gate's defender evades from launch + 0.5 s; the live MAW only warns
  inside 7 km — for shots launched beyond that band the gate's defender is manoeuvring
  while the live one still flies straight (the dominant early divergence).
- **Trajectory divergence is verdict-level, not trajectory-level** (the 12 pinned
  geometries' divergence maxima run up to 48.2 km position / 129 m/s speed / 1127 m
  altitude between the two defender models; C7's scan ripple moved the two beam-25 km rows
  ~5%: AIM-120D 51 231 → 48 203 m, AIM-9X 18 681 → 17 887 m — every verdict, outcome, and
  maneuver count unchanged).

**Decision points the card leaves open** (each a deliberate model change — re-pin the
cross-check, re-run the validation matrix):

1. **The lift-cap gap.** The live `InstantaneousTurnRate` caps the hard bank at the wing's
   lift capacity (the AoA limit, T4.2c); the gate's `DefenderTurnRate` does not (the gate
   does not know the target's wing), so its defender turn is slightly optimistic at low
   dynamic pressure.
2. **The policy subset.** Extending the gate's defender to the live maneuver set (lag
   rolls, yo-yos, spirals) would change its verdicts.
3. **The MAW band.** Making the gate's defender respect the 7 km warning band would make
   it *less* conservative on distant shots (blessing more) — the current from-launch
   assumption is the safe one and stays until a decision says otherwise.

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

**Last measured (100 seeds, the Phase 5 epoch model — the WWII engagement makes no gate
predictions: guns only):** the gate is an **upper bound** on reachability — 31–99% of the
shots it blesses expire short (AIM-120D 46.7% in F16vMig29, 31.1% in F22vSu35; R-27
99.3% — the illumination dependence). Two factors drive the disagreement, in that order:
**energy** (dominant — the gate steers
on the target's *true* state, a perfect estimator, while the live missile burns its energy
margin on noisy corrections; the F-track's endgame work shows up here: F2's energy-aware
turn budget keeps the missile's speed through the beam commits, so the expired-short
fraction falls on the AIM-120D in both legs — 64.3% → 46.7% and 54.2% → 31.1% against the
Phase 4 measurement) and **decoys** (secondary — the gate models no countermeasures at
all, so every decoy outcome lands on this side of the ledger; across F1–F4 the net count
falls — the F-16 leg's R-73 takes 475 → 379, its AIM-9X 26, the R-27's chaff 180 — while
the ARH's ECCM keeps the AIM-120D's near zero: 1 in F16vMig29, 4 in F22vSu35). The full
per-weapon table is in [validation-history.md](validation-history.md) — re-measured on the
Phase 5 epoch boundary's full validation run, superseding the Phase 4 numbers (the
R-27's ~99% illumination dependence is unchanged).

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
[above](#gateflyout-agreement-t41c)) followed by two check groups (T4.1e): one
`PASS` / `FAIL` line per external anchor first (the published references —
informational, with each anchor's source rendered), then one per regression-guard band.
It exits **0** when every engagement is inside the *guard* bands and **1** otherwise,
so it can gate a pre-merge check or a CI job; the anchors are printed and summarized
(`External anchors: N/M checks in range`) but do not affect the exit code — a failing
anchor is a documented model gap, not a harness failure (the tier rule). The roster and
missile catalog are loaded from the repo's `data/`
directory (the airframes fight with their real named weapons); a missing missile
directory falls back to the built-in catalog with a warning, a missing aircraft
directory is a hard error.

The same matrix runs as the Slow test category in Core (unit e), so a band violation
fails `dotnet test` as well: the `OutcomeDistributionTests` canary runs the five
matrices and asserts the failing check sets *exactly* — the guard sets (at the 100-seed
epoch baseline **empty on all five legs** — the R-27's dead-weapon trip stays retired on
its second kill (2/752) at this cadence; the 20-seed subset carries the trip again — 147
shots, 0 damaging hits, dead at the subset only, the dynamics-dependence now
cadence-dependent — plus the sampling residuals a fifth of the sample produces: the F-22
leg's single low-count Pk swing (the R-73 4/255, 0.01569, 1.4% over its re-derived
0.015477 ceiling — the AIM-9X + Red-kill-rate trips retire with the re-centered bands)
and the naval leg's two marginal trips (the Red kill rate 3.7 vs the 3.672 ceiling, 0.8%
over, and the ship SAM's Pk 0.05679 — 74/1303 — vs the 0.05651 ceiling, 0.5% over; both
within 1% of the re-derived edges, sampling scatter — the nightly authority sits inside
both: 3.06 and 0.04709), while the F-16 leg's gun-Pk subset trip retires with the
re-centered band (0.00257, 43/16762, now inside it) and the WWII + SEAD legs are clean at
both cadences — the SEAD leg's AGM-88E salvo overkill stays exempt (the C5 TargetLost
evidence + the three E kills)) and the current failing-anchor set (the **nine** known-gap
canaries of decision point 2: the F-16's three missile Pks — AIM-9X 0.05469, R-27 0.00266,
R-73 0.01905 — the F-22's three — AIM-9X 0.07007, R-73 0.0129, R-77 0.04524 — the WWII
TTFK (56.1 s), and the SEAD leg's two: the AGM-88C Pk (0.06063) and the never-fired SAM.
**The epoch re-opens one**: the F-22's AIM-9X anchor (0.1188 → 0.07007 — the reshaped
evasion costs the IR fight; a documented dynamics coupling, not an anchor edit — the set
grows back from eight to nine). The naval leg adds none: its ship SAM anchor **closes at
both cadences** (0.04709 ∈ [0.009, 0.057] at the nightly; the subset's 0.05679 stays a
hair under the 0.057 ceiling). The subset's failing anchors are exactly the known-gap set
— no subset-only scatters ride on top (the F-16's AIM-120D stays over the floor at the
subset; the F-22's AIM-9X is open at both cadences as a genuine known gap) — so the moment
the model changes either set, the pin fails on purpose. **J5 gives the canary two cadences**, both pinned in `MatrixPins`: the nightly
100-seed baseline (unset `AIRCOMBAT_MATRIX_SEEDS`) is the authority, and the PR gate's
20-seed slice (seeds 1000–1019) pins the coarser measurement too — at 20 seeds the
F-16vMig29 and F22vSu35 guard sets carry sampling trips the 100-seed run
does not (the WWII leg's slice trip retires at the epoch's re-centered bands), which is why the nightly baseline, not the subset, decides the epoch boundary. Both tables are
re-derived from the run's own failure message, never edited by hand. And
`MutationCheckTests` runs the degraded-catalog mutations
([below](#mutation-check-t41f)) at the 100-seed baseline, on the nightly cadence.

*(2026-12-16, mid-epoch update: the seeker acquisition-transient fix — a Core behavior change
found by the Track B hand-verification flight — re-derived both cadences' pins. The 100-seed
guard set is **no longer empty on all five legs**: F16vMig29 gains the R-27 Pk trip (0.00507,
4/789 — the fix's cleaner terminal track pays the MiG's SARH — 59% over its 0.00319 ceiling).
The 20-seed subset **re-opens the ship-SAM anchor** (0.06016, 74/1230, 5.5% over the published
0.057 ceiling; the nightly stays closed) and **turns over the F-22 leg's guard set** (the
AIM-9X + R-77 open below their floors, the R-73 residual retires). The bands hold — mid-epoch,
the pins carry the trips. The measured figures above are the flight-behavior arc's epoch
baseline; the full mid-epoch record is in [validation-history.md](validation-history.md)'s
acquisition-transient section.)*

*(2026-12-16, mid-epoch update, second unit: the residual G-LOC fix (in-flight G moderation —
the BFM maneuver's turn command now rides the shaper's G-tolerance cap) + the mission-kill
accounting fix (a pilot/flight-controls loss records as a Hit, not a credited Kill shoot-down —
the I1 design the shot records now keep; pre-existing since I1, surfaced by the G-LOC work's
reshuffle) — re-derived both cadences' pins again. The guard sets turn over on four of the five
legs: F16vMig29's R-27 trip **retires** (the accounting fix reclassifies its mission kills as
Hits — Pk 0/623 lands inside its [0, 0.003191] band) while three trips open **below** their
floors (AIM-9X 0.03333, gun 0.00192, R-73 0.01316 — the honest-lower Pk: a mission kill is a
crash, not a shoot-down); F22vSu35 opens **five** trips (the Blue kill rate included — the
credited tally drops); the naval leg turns **fully clean at the subset** (both marginal trips
retire, the SAM anchor re-closes) but gains the ship SAM's Pk trip at nightly (0.05873, 4% over
its ceiling) with the anchor re-opening there too (3% over the published 0.057); the WWII leg's
guards stay empty but the gun Pk anchor grazes the published ceiling by 1.6% (~589 rounds/kill —
the G-capped merges make the props fight gun-efficient). The F-16's AIM-120D anchor **re-opens**
(0.08863 — the accounting fix drops its Pk ~17%) and its TTFK anchor trips (394.4 s, 1.4% under
the closing-speed floor — the G-capped merges reshuffle the first-kill timing). The SEAD leg is
byte-identical at both cadences. The bands hold — mid-epoch, the pins carry the trips. **The
mutation check's zero-motor assertion re-derives with the unit**: the G-capped geometry closes
the point-blank launch window the dead-weapon guard needs (measured: HEAD fires 18 coasting
missiles at 100 seeds and all four guards trip; this tree fires none — the envelope collapses
below the 500 m arming floor), so the assertion now accepts missile-specific evidence in either
shape (a never-fired Pk check or a dead-weapon guard); the mutated matrix still fails 7 checks,
so the harness still detects the regression. The full mid-epoch record is in
[validation-history.md](validation-history.md)'s residual-G-LOC section.)*

*(2026-12-17, mid-epoch update, third unit: the residual wag fix — the continuous deadband + the
geometric closing + the lead's target-velocity low-pass (`Tuning.Pilot.InterceptVelocityTau` 60 s,
seeded zero) — + the damage-agility fix (the airframe's `DamageManeuverFactor` now drives
`EffectiveMaxG`, the new `HardMaxG`, the roll rate, and the bank lag, so a damaged jet no longer
evades like a pristine one; two user reports from the Track B hand-verification flight, landed as
one unit) — re-derived both cadences' pins a third time. The three legs turn over at both cadences;
the naval + SEAD legs are unchanged. At the 100-seed authority F16vMig29's guard set grows 3 → 5
as **the R-27 earns its first 100-seed kills** (0.01176, 9/765 — the smoother intercepts hold the
launch geometry longer and the eroded evasion lets the SARH fly its full envelope, silencing the
dead-weapon guard while its zero-floor band becomes the trip) and the Blue kill rate opens under
its floor, while the AIM-120D (0.1069) + TTFK (449.8 s) anchors re-close (the set shrinks 5 → 3);
SpitfirevBf109 gains a Red kill rate trip over its ceiling (3.02 in [1.912, 2.868]); F22vSu35's
guard set narrows 5 → 3 as the AIM-9X + R-77 guards retire. The golden moves (`a4591039…` →
`a9e70b36…`). The bands hold — mid-epoch, the pins carry the trips (re-centering on the honest Pk
is the epoch boundary's job). **The mutation check's zero-motor assertion does not trip on the
reshaped geometry** (`MutationCheckTests` unchanged; 5/5 green). The full mid-epoch record is in
[validation-history.md](validation-history.md)'s wag-and-damage section.)*

Timing on a dev machine (re-measured 2026-12-15 at the pilot-smoothing epoch): the five
100-seed matrices take 29m 7s serial in test mode (the I2-era figure: 32m 26s), and the
`--validate` fast path runs the same five in 5m 36s — the naval leg 2m 18s, the F-22 leg
1m 18s, the F-16 leg 1m 13s, the SEAD leg 41s, the WWII dogfight 6s. The naval leg
dominates either way (the 45k cap binds in 98 of the 100 battles, and every tick carries
the hull work: three ship radars, the sea-contact picture, the ship SAMs' guided flights);
under C1 the spent wings fly home and land, so even the ties end early — and the smoothed
flight's fuel economy completes more of the dry-wing RTBs (the SEAD landings 286 → 600).
The 20-seed PR subset is 6m 14s (was 6m 19s); the mutation checks 13m 34s together — the
zeroed motor and the halved motor, both F16vMig29 × 100 seeds (was 11m 5s and 9m 12s).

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

**The measured failure sets are historical** (zero motor and halved motor, measured at
the T4.3(d) baseline and bands — the full tables are in
[validation-history.md](validation-history.md)). The Tier-4 exit re-derived the bands
(W6), and the exact failure set moves with the bands — the assertions are band-agnostic
by design: the zero motor must collapse the matrix and leave **missile-specific evidence**
in the failed set, in either of two shapes (re-derived 2026-12-16, the residual-G-LOC
epoch): a **never-fired Pk check** (the launch envelope collapsed below the warhead-arming
floor — the shape the G-bounded maneuver geometry produces; at that epoch's measurement the
zero-motor run launches nothing and fails 7 checks, four of them never-fired Pks) or a
**dead-weapon guard** (it fired but never damaged a target — the historical T4.3(d) shape:
all four catalog missiles fired point-blank shots, none ever damaged, at that baseline).
Between them every dead-motor shape is caught, as the geometry moves. The halved
motor must fail at least one Pk or kill-rate check in each leg (the test asserts the
failure *shape*, not an exact set, so it tracks the re-derivation). The guns-only WWII
dogfight stays byte-identical under both mutations (no missiles fly there).

Two design points: the run is **100 seeds** because at fewer seeds the *unmutated*
matrix can fail on sampling noise (a low-kill weapon dropping to zero kills trips the
dead-weapon guard), so "the matrix fails" would not discriminate; at 100 seeds the
unmutated matrix's failing set is measured and pinned (`MatrixPins`, both cadences —
mid-epoch it is no longer empty on all legs, but this check's own engagement at this
cadence carries no dead-weapon guard and no never-fired Pk in its pinned set), so a
mutated run's missile-specific evidence is attributable to the mutation. And the mutation
is **data-level** through the same catalog
seam `--validate` uses, so the check exercises the real runner end to end.

## Eyeball checks (TacView)

The three engagements are registered as terminal scenarios (matched
case-insensitively), so a single canonical battle can be exported for the free
[TacView](https://www.tacview.net) 3D viewer and replayed:

```
dotnet run --project src/AirCombat.Terminal -- --scenario f16vmig29     --non-interactive --ticks 25000 --tacview f16.acmi
dotnet run --project src/AirCombat.Terminal -- --scenario spitfirevbf109 --non-interactive --ticks 10000 --tacview spitfire.acmi
dotnet run --project src/AirCombat.Terminal -- --scenario f22vsu35       --non-interactive --ticks 25000 --tacview f22.acmi
```

- **The tick cap.** A battle ends only when one faction has no jets *flying* (all 8
  destroyed, or all landed at base). Since C1 the modern BVR engagements end on their
  own most of the time — a jet that has expended its last air-to-air weapon flies home
  and lands (deferring while its last shot is in the air), and the 25k-tick (2500 s) cap
  lets the ~226 km home leg complete — so 56 of 100 F16vMig29 and 27 of 100 F22vSu35
  battles end decisively at the Phase 5 baseline (the re-measured pre-C1 truth was 4 and
  2; C1's own measurement was 88 and 46). The battles that do
  not resolve are a dry jet still 200+ km from base when the cap hits plus the armed
  stand-off residual (documented). `--ticks 25000` runs the full canonical 2500 s cap
  either way: that is the export of the full canonical battle. The WWII dogfight ends on
  its own (fuel exhaustion lands jets — the gun-dry RTB reinforces it — and a faction is
  done when it has no jets flying), so the cap is optional there. `--seed <n>` re-runs
  any other seed; the battle is deterministic, so the export is reproducible. The roster
  and missile catalog come from the repo's `data/` directory, so the airframes fly with
  their real named weapons. (`--scale` / `--launch-pct` / `--sensor-pct` / `--weather` do
  not apply: the canonical geometry, altitudes, and clear weather are fixed by the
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

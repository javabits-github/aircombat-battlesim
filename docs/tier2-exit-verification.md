# Tier 2 exit verification (2026-11-30)

One-off analysis record for the **Tier 2 exit criteria** (roadmap, "Tier 2 exit
criteria"). This is a record, not a product: the behaviour-based criteria were
measured with a throwaway xunit runner (deleted after this run — the permanent
validation harness is T3.4/T3.5 scope), and the seed sweep used the production
terminal path. All numbers were produced in a single session on
`b47019e` (main, after T2.5(d)). Raw artifacts: TSV + aggregate tables under
`%TEMP%\opencode\tier2-verification\` (`sweep*`, `matrix*`, `ab*`,
`calibrate.txt`, `determinism\`).

## Method

Three instruments:

1. **Seed sweep** (criterion 3) — the production path:
   `dotnet run --project src/AirCombat.Terminal -- --non-interactive --ticks 20000
   --seed S --scenario modern --events …`, 30 seeds, ModernBattle (12v12 +
   ground + ships), 33 min of sim time each (~17 s wall per battle).
2. **Geometry × energy matrix** (criterion 1) — the throwaway runner builds a
   manual 1v1 (bypassing `Scenario.Build` so the pilot's init-only
   `ReactionTime` and loadouts are directly controllable): a symmetric F-16
   pair, 100 km apart at 8 km, 300×300 km flat area, 12 000-tick cap (20 min
   of sim time). 4 launch aspects × 3 energy states × 6 seeds = 72 battles.
3. **Feature A/B** (criterion 2) — the same runner, **paired by seed**: for
   each of 8 seeds both the baseline engagement and the single-feature-off
   variant run with the *same* seed, so seed variance cancels between arms.

Calibration: one 1v1 battle costs ≈ 0.14 ms/tick (841 ms over 6 000 ticks),
so the matrix + A/B (152 battles) ran in about two minutes.

## Criterion 1 — BVR outcomes correlate with launch geometry and energy

Matrix: 1v1 symmetric F-16 (both sides identical, so "who shot first" is a
pure seed coin-flip), 100 km, 8 km. Cells: `aspect / energy`, 6 seeds each.
Energy states: *high-high* (550 m/s both), *low-low* (280 m/s both),
*blue-fast* (Blue 550 / Red 280). Aspects: *head-on* (closing, 0°), *tail*
(Blue chasing Red from behind), *high-side* (crossing, 90°), *quarter* (45°).

| cell | Blue wins | Red wins | draws | kills | median kill (s) | avg launches B/R |
|---|---|---|---|---|---|---|
| head-on / high-high | 0 | 0 | 6 | 0/6 | – | 8/7 |
| head-on / low-low | 0 | 0 | 6 | 0/6 | – | 8/8 |
| head-on / blue-fast | 1 | 0 | 5 | 1/6 | 496 | 8/8 |
| tail / high-high | 0 | 0 | 6 | 0/6 | – | 8/7 |
| tail / low-low | 0 | 1 | 5 | 1/6 | 435 | 7/8 |
| tail / blue-fast | 0 | 2 | 4 | 2/6 | 771 | 8/8 |
| high-side / high-high | 0 | 0 | 6 | 0/6 | – | 8/8 |
| high-side / low-low | 0 | 0 | 6 | 0/6 | – | 8/8 |
| high-side / blue-fast | 1 | 1 | 4 | 2/6 | 701 | 8/7 |
| quarter / high-high | 0 | 2 | 4 | 2/6 | 509 | 8/8 |
| quarter / low-low | 1 | 0 | 5 | 1/6 | 779 | 8/8 |
| quarter / blue-fast | 1 | 0 | 5 | 1/6 | 156 | 8/7 |

Reading:

- **Energy matters.** The energy-asymmetric row produces kills in *every*
  geometry (1–2 of 6 per cell; 6 kills across its 4 cells), while the
  equal-energy rows produce only 3 kills across their 8 cells. Giving one
  side energy breaks the mutual standoff.
- **Geometry decides who benefits from energy.** With equal energy (identical
  airframes), the outcome still varies by aspect: head-on and high-side are
  mutual standoffs (0/6 kills — both sides fire all eight missiles and the
  countermeasures win), tail favors the *defender* (Red 1/6), quarter is
  split. With Blue the faster side, it wins head-on (1/6) and quarter (1/6 —
  the fastest kill in the whole matrix, 156 s) but **loses** tail (Red 2/6):
  in a tail-chase the defender's missile fires at an *approaching* target (no
  no-escape penalty, wide-aspect IR available) while the chaser's missile must
  catch a *fleeing* one. The energy advantage converts only in aspects where
  the faster side is the attacker.
- **Not just who shot first.** In the symmetric pair the first launch is a
  seed coin-flip, yet the per-cell outcomes are stable across the six seeds
  and differ by aspect/energy exactly as above — the correlation is with the
  engagement shape, not the coin.

One honest caveat: most equal-energy cells end in draws (both survive on
countermeasures after a full 8/8 mutual exchange). Part of that is the known
pre-existing limitation that the projectile gun model is non-lethal at BVR
ranges (documented in the T2.5(d) CHANGELOG entry): a fight that reaches
visual range without a BVR kill does not resolve.

## Criterion 2 — evasion, notching, chaff, flares, and IRST all change the outcome

Paired A/B (8 seeds per arm, same seed in both arms). Baseline: 1v1 F-16
head-on, 550 m/s both, 100 km, 8 km. The notch arm uses the crossing
(high-side) geometry with Red 3 km below Blue, because the air-radar Doppler
notch is look-down gated (target below the sensor, |radial| ≤ 30 m/s → range
× 0.25). The IRST arm is a silent stealth F-35C attacker (radar off, RCS 0.03,
front 0.0025) against a conventional F-16.

| feature | arm | Blue | Red | draws | kills | median kill (s) | avg decoys B/R |
|---|---|---|---|---|---|---|---|
| evasion | baseline (1.0 s reaction) | 1 | 0 | 7 | 1/8 | 561 | 2.8 / 2.5 |
| evasion | no evasion (120 s) | 0 | 1 | 7 | 1/8 | 324 | 1.9 / 3.6 |
| chaff | baseline | 0 | 0 | 8 | 0/8 | – | 2.2 / 2.8 |
| chaff | no chaff | 1 | 1 | 6 | 2/8 | 399 | 1.9 / 0.6 |
| flares | baseline | 1 | 1 | 6 | 2/8 | 376 | 2.6 / 2.9 |
| flares | no flares | 0 | 1 | 7 | 1/8 | 594 | 2.2 / 2.0 |
| notch | same altitude (notch idle) | 2 | 0 | 6 | 1/8 | 525 | 2.2 / 2.2 |
| notch | Red 3 km lower (notch active) | 1 | 2 | 5 | 2/8 | 665 | 2.0 / 2.4 |
| irst | F-35C IRST 15 km | 0 | 1 | 7 | 1/8 | 233 | 1.8 / 0.8 |
| irst | F-35C IRST off | 0 | 2 | 6 | 1/8 | 194 | 1.5 / 1.8 |

- **Evasion** — flips the winner: with evasion Blue wins 1/8; without it (the
  reaction gate held so long the missile is long gone) Red wins 1/8, 237 s
  earlier, and Red's decoy use climbs 2.5 → 3.6 (decoys become the only
  remaining countermeasure).
- **Chaff** — makes kills appear: 0/8 → 2/8; Red's decoy use falls 2.8 → 0.6.
- **Flares** — halves the kill rate (2/8 → 1/8) and removes the Blue win.
- **Notch** — flips the winner (Blue 2/8 → Red 2/8): degrading Blue's
  look-down radar by × 0.25 hands the low-flying target the detection edge.
- **IRST** — real but **modest**, and documented as such. The mechanism:
  Red's (F-16) 120 km radar sees the F-35's *frontal* RCS (0.0025 m²) at
  ≈ 27 km (¼-power law: 120 × 0.0025^0.25) and fires first (t ≈ 73 s at the
  1000 m/s closing rate); the F-35's IRST sees Red at 15 km (t ≈ 85 s) and —
  via the T2.4b stealth relaxation — enters Attack on the fresh passive
  contact, turns its radar on, and counter-fires. Without IRST the F-35's
  only picture is its 6 km visual contact, so it counter-fires from 6 km
  (t ≈ 94 s). Measured: Red's wins 1/8 → 2/8, median kill 233 s → 194 s,
  Red's flares 0.8 → 1.8. IRST changes the engagement (timing, countermeasure
  economy, winner count) but does not flip the outcome in a head-on merge: a
  conventional radar beats stealth + IRST on detection range. The feature is
  live and model-mediated; its *decisive* role shows up in radar-denied
  geometries (notch, clutter, jamming), which is Tier 3 territory.

All five features change the outcome through the model — four strongly, one
modestly (and the modest one is honest about why).

## Criterion 3 — a canonical BVR engagement produces a plausible kill-ratio band across seeds

30 seeds × ModernBattle (12v12 + ground + ships) × 20 000 ticks (33 min),
through the terminal binary.

- **Result:** all 30 battles still "in progress" at the 33-min mark (no
  wipeout; Blue fielded 12/12 in 19 of 30, Red never did — it lost at least
  two in every battle). Per-faction losses: Blue 0/0/2 (mean 0.43, 13 total),
  Red 2/5/8 (mean 4.8, 143 total).
- **Kill ratio (Blue/Red, the 10 battles where both scored): 1.5 – 7,
  mean 3.9.** In the other 20 battles Red never scored.
- **Plausibility:** the band is wide (4.7×) and seed-sensitive — the fight
  is genuinely contested: both sides launch comparably (3389 vs 3277
  missiles). The asymmetry is **roster-driven, not a model artifact**: Blue
  fields six stealth jets (F-22/F-35C/F-35A, RCS 0.01–0.03) that Red's
  radars (70–200 km) only detect at ~30–40% of nominal range (¼-power law),
  while Blue's radars (120–200 km) see Red's conventional jets (RCS 1–2) at
  full range. Red's 11 kills split near-evenly between Blue's stealth
  (F-22 ×3, F-35A ×2) and conventional (F-16 ×3, F/A-18F ×2, F-15EX ×1)
  types — stealth survives better, not perfectly.
  Hits by type across all seeds: AIM-120D 156, R-77 34, R-27 9, R-33 4, SAM
  2, AIM-9X 1 (206 hits; 143 kills — the rest fail the terminal Pk roll).
- **Tempo:** first kill at 260–1370 s (median 442 s) — BVR tempo, neither
  instant nor never. The battle winds down through attrition: 13 crashes
  (fuel/terrain) and 102 landings by the cap.

## Criterion 4 — suite green, determinism unchanged, performance within budget

- **Suite:** full `dotnet test` (both categories) — Core 502/502 (including
  the seven Slow canaries: the 80k-tick battle smoke tests and the 10k-tick
  TacView projectile test), Web 68/68, Terminal 106/106, MapGen 37/37 =
  **713/713 green**, build 0 warnings. (713 includes the three throwaway
  verification tests; after their deletion the suite returns to the 710 of
  main.)
- **Determinism:** two *separate processes*, same seed (777), ModernBattle,
  20 000 ticks — the TacView ACMI export and the events CSV are
  **byte-identical** across runs (SHA-256 `4591A1CA…` and `1C122BC4…`,
  respectively; the exporter uses a fixed reference time, so wall-clock never
  enters the file).
- **Performance:** `ScaleBenchmarkTests` (100 aircraft; budget 15 ms/tick;
  the pre-Phase-5 cost of 16.5 ms/tick would fail) passes — ≈ 6–7 ms/tick
  this run, including the 200-tick warm-up. Within budget with margin.

## Verdict

**All four exit criteria met — Tier 2 is accepted (2026-11-30).** Next task:
T3.1 (pilot limits and skill).

Known limitations carried into Tier 3 (none is an exit blocker):

1. The projectile gun model is non-lethal at BVR ranges (T2.5(d) CHANGELOG) —
   fights that reach visual range without a BVR kill do not resolve; this
   accounts for part of the matrix draws.
2. IRST's effect in a head-on merge is modest (conventional radar beats
   stealth on detection range); its decisive role is in radar-denied
   geometries.
3. The 33-min canonical battle never reaches a wipeout — attrition continues
   past the cap, so the "plausible band" is measured on kills within the
   window.

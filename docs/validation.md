# Validation harness (T3.5)

The validation harness answers one question: **do the canonical engagements play out
the way the airframes should?** It runs each defined matchup over 100 seeds, measures
the outcome distribution (kill rates, exchange ratio, time-to-kill, per-weapon Pk), and
compares it against documented bands. A model change that erases or flips an expected
advantage fails the harness; legitimate evolution inside the bands does not.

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
  aggregate is a *fixed* number. The bands are therefore **regression headroom around
  the measured baseline, not statistical tolerances** — wide enough to absorb legitimate
  model evolution, tight enough to catch the balance erasing or flipping.
- **Metrics.** Per battle (`EngagementOutcome`): kills per faction (attributed from the
  diagnostic `Shot` records to the *killer* — the event stream cannot see gun hits), the
  exchange ratio (the d2 convention: 1.0 for 0-0, +∞ for one-sided), time-to-first-kill,
  per-weapon Pk (kills per shot), and the final state (flying / landed / crashed — a dead
  jet no kill shot names is a crash; a landed jet is safe, not a loss). The aggregate
  (`ValidationMatrix`) reduces them over the seeds: kill rates, the aggregate ratio, the
  win/loss/tie distribution (by kills), decisive ends, the median time-to-first-kill
  (over the battles that had kills), and the per-weapon Pk.
- **Decisive ends.** A battle ends early when one faction has no jets *flying* (all
  destroyed or all landed at base). The modern BVR engagements never land, so a decisive
  end there is a true wipeout (and in practice never happens — BVR kills are too sparse
  to wipe 8 jets); in the WWII dogfight, fuel exhaustion lands jets, so a decisive end
  usually means one side's air force retired to base while the other kept flying.
- **Runners.** `ValidationMatrix` (Core) runs the matrix and `Check`s the aggregate
  against the bands; the Slow tests (unit e) and the terminal's `--validate` mode (unit
  d) both drive it. `ValidationBands` is the single source of truth for the bands.

## Historical expectations

The bands are built around the measured baselines, but each baseline is checked against
what the matchup *should* do historically — a measured number that contradicts the
expectation is a model question to investigate, not a new baseline to bless.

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

## Measured baselines (100 seeds, measured 2026-12-03 after T4.1(a))

| Engagement | Blue kills | Red kills | Kill ratio | Battles W/L/T | Decisive ends | Median TTK¹ | Survivors B/R | Crashes B/R | Landed B/R |
|---|---|---|---|---|---|---|---|---|---|
| `F16vMig29` | 15 | 6 | 2.50 | 15/6/79 | 0 | 469.3 s² | 794 / 785 | 0 / 0 | 0 / 0 |
| `SpitfirevBf109` | 170 | 92 | 1.85 | 51/18/31 | 100 | 117.8 s² | 544 / 624 | 164 / 6 | 217 / 590 |
| `F22vSu35` | 50 | 23 | 2.17 | 35/13/52 | 0 | 405.7 s² | 774 / 748 | 3 / 2 | 0 / 0 |

¹ Median over the battles that had kills (21, 92, and 56 of the 100 respectively).
² The first kill is convergence-bound in the BVR engagements: the sides start ~280 km
apart and close on the center before any shot is possible.

Per-weapon Pk (kills per shot, aggregated over the 100 seeds):

| Engagement | Weapon | Shots | Kills | Pk |
|---|---|---|---|---|
| `F16vMig29` | AIM-120D | 873 | 11 | 0.0126 |
| | AIM-9X | 1 072 | 1 | 0.00093 |
| | gun | 42 700 | 3 | 0.00007 |
| | R-27 | 866 | 3 | 0.0035 |
| | R-73 | 1 315 | 3 | 0.0023 |
| `SpitfirevBf109` | gun | 278 170 | 262 | 0.00094 |
| `F22vSu35` | AIM-120D | 926 | 31 | 0.0335 |
| | AIM-9X | 1 406 | 3 | 0.0021 |
| | gun | 65 665 | 20 | 0.0003 |
| | R-73 | 1 662 | 13 | 0.0078 |
| | R-77 | 926 | 6 | 0.0065 |

### Reading the baselines

- **F16vMig29 — still matches the historical expectation.** The F-16 edge (ratio 2.50)
  holds the documented ≥2× threshold and never loses the aggregate (15 vs 6; 15 of 100
  battles). The F-16's kills split 11×AIM-120D + 3×gun + 1×AIM-9X: the edge is still
  missile-driven (first shot at ~120 km radar range, and a fire-and-forget active that
  keeps homing while the MiG-29's R-27 goes blind when the F-16 jams and breaks
  illumination). The MiG-29's 6 split 3×R-27 + 3×R-73 — it fights back harder than the
  T3.5 baseline (which scored 3, all R-27) because the IR R-73 now kills. BVR
  engagements still kill few (21 across 1600 aircraft), so the edge shows in lethality,
  not a wipe (0 decisive ends).
- **F22vSu35 — the F-22 still wins, but the edge shrank.** The F-22 edge (ratio 2.17)
  is down from the T3.5 baseline of 12.25. The F-22 still wins decisively (50 vs 23;
  35 of 100 battles, never loses the aggregate) — the stealth asymmetry (0.01 vs 0.9 m²
  RCS, ~3× detection range) still lets it see and shoot first. But the Su-35 now fights
  back far harder: its kills rose 4→23, driven by the IR R-73 (0→13) and the radar R-77
  (4→6). The F-22's kills split 31×AIM-120D + 20×gun. Fewer total kills than T3.5 (73 vs
  53 across 1600 aircraft — the Su-35's extra kills offset the F-22's), 0 decisive ends.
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
- **SpitfirevBf109 — diverges from the historical expectation; documented, not blessed
  as "historical".** The measured kill ratio (1.85, Spitfire-favoring) is more
  lopsided than the near-parity expectation, and the picture is two-sided: the
  Spitfire wins the *kill count* (170 vs 92; 51 of 100 battles) but loses the
  *survival count* (544 vs 624 airframes — it trades at a net loss: 170 killed +
  164 crashed vs the Bf 109's 92 + 6). The drivers, in order of weight:
  1. **Gun ammo.** The Spitfire carries 2400 rounds, the Bf 109 410 — a 6× sustained
     gun platform. The single-caliber gun model scores every round the same, so the
     ammo count dominates; historically the Bf 109's edge was *per-round* lethality
     (20 mm cannon vs the Spitfire's .303 Brownings), which this model does not
     capture. (The gun Pk of ~0.09% is in the right historical order of magnitude for
     a guns-only fight.)
  2. **Fuel endurance.** Usable fuel (capacity − reserve, at burn 1.0) is 850 s for
     the Spitfire, 740 s for the Bf 109 — so the Bf 109s land earlier (590 vs 217
     landings) and stop fighting.
  3. **Energy.** The Bf 109's speed advantage (210 vs 182 m/s) lets it disengage and
     land safely; the slower Spitfire bleeds altitude in the small 20 km box and
     crashes (164 vs 6).
  
  The bands below pin this *measured* baseline (regression detection). The divergence
  from historical near-parity is an open model question — the single-caliber gun model
  and the ammo data are the likely levers — and is flagged for a future realism pass
  rather than tuned away here: the harness records what the model does, and a
  deliberate balance change updates the bands consciously.

## The bands

`src/AirCombat.Core/Validation/ValidationBands.cs` — the single source of truth shared
by the Slow tests and `--validate`. Per engagement: the kill-rate bands, the minimum
kill ratio (the "decisive" threshold; no upper bound — a more lopsided win for the
banded side is not a regression, because the kill-rate bands bound it from above), the
direction pin (where the expectation is one-sided), the median time-to-first-kill
band, and per-weapon Pk bands — **every weapon that fires in the baseline gets a band**
(T4.1(d); the old "skip weapons with fewer than 3 kills" rule is retired, so a
low-kill weapon like the F-16's AIM-9X is pinned too). A band with a 0 floor pins the
Pk's upper side; its zero-kill side is covered by the **dead-weapon guard** in
`ValidationMatrix.Check`: a catalog weapon (a missile) that fired but never killed
fails the check, banded or not. `"gun"` is exempt from the guard: it is a fallback
weapon, not a catalog entry, and a gun that fires without killing is a balance issue
the gun's Pk band catches (0 is below its floor), not a dead weapon. Headroom is
~2–3× each way on rates and Pk — enough to absorb legitimate model evolution, tight
enough that an erased or flipped advantage fails.

| Engagement | Blue kill rate | Red kill rate | Min ratio | Direction | Median TTK | Pk bands |
|---|---|---|---|---|---|---|
| `F16vMig29` | [0.05, 0.35] (base 0.15) | [0, 0.15] (base 0.06) | ≥ 2.0 (base 2.50) | Blue never loses | [300, 700] s (base 469.3) | AIM-120D [0.004, 0.03]; R-27 [0, 0.01]; R-73 [0, 0.01]; AIM-9X [0, 0.01]; gun [0.00002, 0.0002] |
| `SpitfirevBf109` | [1.0, 2.5] (base 1.70) | [0.5, 1.4] (base 0.92) | ≥ 1.2 (base 1.85) | — (ratio band pins it) | [60, 200] s (base 117.8) | gun [0.0005, 0.002] |
| `F22vSu35` | [0.20, 0.80] (base 0.50) | [0, 0.40] (base 0.23) | ≥ 1.5 (base 2.17) | Blue never loses | [300, 650] s (base 405.7) | AIM-120D [0.008, 0.06]; R-77 [0, 0.012]; R-73 [0, 0.02]; AIM-9X [0, 0.01]; gun [0.0001, 0.001] |

The per-weapon Pk bands carry a specific duty beyond the aggregate ratio: a
guidance-model regression that *preserves* the aggregate ratio (the T3.4(d1) failure
mode — the R-27 behaving like the fire-and-forget AIM-120D) would still swap the two
sides' missile Pk and fail these.

> **The AIM-120D Pk is still below the T4.1 tier target.** The bands above are
> regression headroom around the *measured* baseline (0.0126 in F16vMig29), not an
> assertion that the baseline is realistic. The T4.1 acceptance asks for the AIM-120D
> Pk to rise into a defensible range (target ≥ 0.1 in F16vMig29) *without editing any
> `pk` value* — the shortfall is kinematic, not a Pk calibration. The T4.1(a) flyout
> fidelity moved it 0.010→0.0126 (a 26% rise) and got the scripted canaries hitting
> (the 40 km head-on AIM-120D now arrives inside the lethal radius; its misses are pk
> rolls, not trajectory failures). The remaining gap to 0.1 is expected to come from
> the rest of the tier — chiefly unit (b), the beam/notch-aware gate, which decides
> *which* shots are fired and can retire the shots that expire short — and will be
> re-anchored here as each unit lands.

## Running the matrix

```
dotnet run --project src/AirCombat.Terminal -- --validate              # 100 seeds per engagement
dotnet run --project src/AirCombat.Terminal -- --validate --seeds 10   # a quick sanity pass
```

`--validate` runs the matrix instead of a battle: each canonical engagement over the
seed count (100 by default — the documented baseline; `--seeds <n>` overrides it,
positive integers only), then prints a per-engagement report: the measured aggregate
(kills, ratio, W/L/T, decisive ends, survivors / crashes / landed, median
time-to-first-kill, per-weapon Pk) followed by one `PASS` / `FAIL` line per band. It
exits **0** when every engagement is in band and **1** otherwise, so it can gate a
pre-merge check or a CI job. The roster and missile catalog are loaded from the repo's
`data/` directory (the airframes fight with their real named weapons); a missing
missile directory falls back to the built-in catalog with a warning, a missing aircraft
directory is a hard error.

The same matrix runs as the Slow test category in Core (unit e), so a band violation
fails `dotnet test` as well. Timing on a dev machine: the full 100-seed matrix takes
~19 min (the two BVR engagements dominate; the WWII dogfight is fast).

## Scripted must-hit canaries (T4.1d)

The matrix measures *aggregates* over 100 seeds; the canaries pin *individual shots*.
`tests/AirCombat.Core.Tests/WeaponCanaryTests.cs` runs the two T4.1 acceptance shots as
fixed-seed 1v1 battles (seed 1000, the matrix's base seed; quick tests, a few seconds
each):

| Canary | Geometry | Shot |
|---|---|---|
| `TailChase_Aim9x_From_4km_Hits_A_NonManeuvering_Target` | F-16 4 km directly behind a MiG-29, both level at 250 m/s (constant range) | force-launched AIM-9X |
| `HeadOn_Aim120d_From_40km_Hits_A_NonManeuvering_Target` | F-16 and MiG-29 40 km apart, facing each other, both level at 250 m/s | force-launched AIM-120D |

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
canaries currently end `Hit` at seed 1000 (closest approach ≈ 9 m and ≈ 7 m).

Together with the dead-weapon guard (the aggregate side: a catalog weapon that fires
across the matrix and never kills fails `ValidationMatrix.Check`), the canaries
implement the tier acceptance: **a weapon that cannot kill fails a test** — either its
scripted shot misses, or it fires across the matrix without a single kill.

## Mutation check (T4.1f)

The bands and canaries prove the harness *reports* the baseline; the mutation check
proves it *detects* regressions. `tests/AirCombat.Core.Tests/MutationCheckTests.cs`
(Slow) degrades the model deliberately — a **missile with no motor**: `BoostThrust` +
`SustainThrust` zeroed on every catalog missile, via a mutated copy of the catalog (no
production code, no JSON file, no `pk` edit) — runs the F-16vMiG-29 engagement over the
documented 100-seed baseline against it, and asserts the matrix FAILS. The mutation is
physical, not a band-width exercise: the energy model stays active (mass/area/cd
unchanged), so each missile leaves the rail at its inherited speed and then decays under
drag — a catastrophic range collapse that propagates through both halves of the T4.1
unification (the gate's no-escape integration and the flyout use the same
`MissileKinematics`).

**Measured (100 seeds, zero motor):** the F-16vMiG-29 engagement ends **1-0** (baseline
15-6; the single kill is a gun round) and fails **8 checks** — the blue kill-rate band
(0.01 < 0.05 floor), the AIM-120D Pk band (0 < 0.004 floor), the gun Pk band (0.00001 <
0.00002 floor — the missile-less battles merge longer, 82k rounds, and dilute per-round
lethality), and all four dead-weapon guards (686 + 552 + 719 + 641 missile shots, zero
kills). The guns-only WWII dogfight is **byte-identical** under the mutation (no
missiles in the era) and stays in band: the harness flags exactly what the regression
touched, and nothing else. (The F-22vSu-35 leg shows the same failure shape at 10 seeds;
the test runs only the most heavily banded engagement to bound the Slow-suite cost —
the dead-motor battles run full-strength for the whole 10k-tick cap, ~27 min.)

**Why a zero motor, not a halved one.** A 50% motor cut is *absorbed* by the current
band headroom: measured over the same 100-seed baseline, halving every missile's thrust
leaves **every check in band** (F16vMiG-29 kills 21→20, ratio 2.5→4.0, the Pk shifts
stay within the ~2–3× headroom, no weapon drops to zero kills; F22vSu-35 likewise). The
bands are deliberately wide to absorb legitimate model evolution, so a halved motor
reads as evolution, not regression. Narrowing the headroom so that even a 50% cut fails
is unit (e)'s external-anchor work — the mutation check pins the catastrophic case for
now, and the halved-motor measurement above is the baseline for that comparison.

Two design points: the run is **100 seeds** because at fewer seeds the *unmutated*
matrix can fail on sampling noise (a low-kill weapon dropping to zero kills trips the
dead-weapon guard), so "the matrix fails" would not discriminate; at 100 seeds the
unmutated matrix passes every check (the `OutcomeDistributionTests` canary), so a
failure of the mutated run is attributable to the mutation. And the mutation is
**data-level** through the same catalog seam `--validate` uses, so the check exercises
the real runner end to end.

## Eyeball checks (TacView)

The three engagements are registered as terminal scenarios (matched
case-insensitively), so a single canonical battle can be exported for the free
[TacView](https://www.tacview.net) 3D viewer and replayed:

```
dotnet run --project src/AirCombat.Terminal -- --scenario f16vmig29     --non-interactive --ticks 10000 --tacview f16.acmi
dotnet run --project src/AirCombat.Terminal -- --scenario spitfirevbf109 --non-interactive --tacview spitfire.acmi
dotnet run --project src/AirCombat.Terminal -- --scenario f22vsu35       --non-interactive --ticks 10000 --tacview f22.acmi
```

- **The tick cap.** The modern BVR engagements never end on their own (a battle ends
  only on a wipeout; BVR kills are too sparse to wipe 8 jets, and modern jets never
  land), so `--ticks 10000` is required for them: that is the engagement's canonical
  1000 s cap, and the export is the full canonical battle. The WWII dogfight ends on
  its own (fuel exhaustion lands jets, and a faction is done when it has no jets
  flying), so the cap is optional there. `--seed <n>` re-runs any other seed; the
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

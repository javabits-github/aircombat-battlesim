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

## Measured baselines (100 seeds, measured 2026-12-02)

| Engagement | Blue kills | Red kills | Kill ratio | Battles W/L/T | Decisive ends | Median TTK¹ | Survivors B/R | Crashes B/R | Landed B/R |
|---|---|---|---|---|---|---|---|---|---|
| `F16vMig29` | 11 | 3 | 3.67 | 9/1/90 | 0 | 524.6 s² | 797 / 789 | 0 / 0 | 0 / 0 |
| `SpitfirevBf109` | 170 | 92 | 1.85 | 51/18/31 | 100 | 117.8 s² | 544 / 624 | 164 / 6 | 217 / 590 |
| `F22vSu35` | 49 | 4 | 12.25 | 38/3/59 | 0 | 480.1 s² | 796 / 751 | 0 / 0 | 0 / 0 |

¹ Median over the battles that had kills (12, 92, and 42 of the 100 respectively).
² The first kill is convergence-bound in the BVR engagements: the sides start ~280 km
apart and close on the center before any shot is possible.

Per-weapon Pk (kills per shot, aggregated over the 100 seeds):

| Engagement | Weapon | Shots | Kills | Pk |
|---|---|---|---|---|
| `F16vMig29` | AIM-120D | 824 | 8 | 0.010 |
| | AIM-9X | 832 | 0 | 0 |
| | gun | 41 170 | 3 | 0.00007 |
| | R-27 | 858 | 3 | 0.003 |
| | R-73 | 1 245 | 0 | 0 |
| `SpitfirevBf109` | gun | 278 170 | 262 | 0.0009 |
| `F22vSu35` | AIM-120D | 988 | 25 | 0.025 |
| | AIM-9X | 1 367 | 0 | 0 |
| | gun | 80 920 | 24 | 0.0003 |
| | R-73 | 1 468 | 0 | 0 |
| | R-77 | 939 | 4 | 0.004 |

### Reading the baselines

- **F16vMig29 — matches the historical expectation.** The decisive F-16 edge (ratio
  3.67) reproduces the T3.4(d2) baseline exactly (11 vs 3, survivors 797/789 — the
  merged canary's numbers). The F-16's kills split 8×AIM-120D + 3×gun: the edge is
  missile-driven, as the theory predicts (first shot at ~120 km radar range, and a
  fire-and-forget active that keeps homing while the MiG-29's R-27 goes blind when the
  F-16 jams and breaks illumination). The MiG-29's 3 kills are all R-27 — it fights
  back, but at a third of the F-16's rate. BVR engagements kill few (14 across 1600
  aircraft), so the edge shows in lethality, not a wipe (0 decisive ends).
- **F22vSu35 — matches the historical expectation, more strongly.** The decisive F-22
  edge (ratio 12.25) is the shape the stealth asymmetry predicts — and stronger than
  the F-16's, consistent with the ~3× detection-range advantage (0.01 vs 0.9 m² RCS).
  The F-22's kills split 25×AIM-120D + 24×gun; the Su-35's 4 are all R-77 — it sees
  and shoots (its own 200 km radar, an active seeker), just later. Again few total
  kills (53 across 1600 aircraft), 0 decisive ends.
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
band, and per-weapon Pk bands (every weapon that scored ≥ 3 kills in the baseline;
sparser weapons are too noisy to pin). Headroom is ~2–3× each way on rates and Pk —
enough to absorb legitimate model evolution, tight enough that an erased or flipped
advantage fails.

| Engagement | Blue kill rate | Red kill rate | Min ratio | Direction | Median TTK | Pk bands |
|---|---|---|---|---|---|---|
| `F16vMig29` | [0.04, 0.30] (base 0.11) | [0, 0.15] (base 0.03) | ≥ 2.0 (base 3.67) | Blue never loses | [300, 700] s (base 524.6) | AIM-120D [0.003, 0.03]; R-27 [0, 0.01]; gun [0.00002, 0.0002] |
| `SpitfirevBf109` | [1.0, 2.5] (base 1.70) | [0.5, 1.4] (base 0.92) | ≥ 1.2 (base 1.85) | — (ratio band pins it) | [60, 200] s (base 117.8) | gun [0.0005, 0.002] |
| `F22vSu35` | [0.20, 0.80] (base 0.49) | [0, 0.12] (base 0.04) | ≥ 3.0 (base 12.25) | Blue never loses | [300, 650] s (base 480.1) | AIM-120D [0.008, 0.06]; R-77 [0, 0.012]; gun [0.0001, 0.001] |

The per-weapon Pk bands carry a specific duty beyond the aggregate ratio: a
guidance-model regression that *preserves* the aggregate ratio (the T3.4(d1) failure
mode — the R-27 behaving like the fire-and-forget AIM-120D) would still swap the two
sides' missile Pk and fail these.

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

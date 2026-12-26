# Missile TVC plan — the HOBS authority gap (2026-12-19)

The user questions (2026-12-19): *what about thrust vectoring for missiles like the
AIM-9?* — following the aircraft-TVC assessment, which concluded the airframe side
needs a new post-stall regime (a project), while the missile side is mostly already
modeled **as data**. This plan scopes what is actually missing: the **low-q authority
floor** (nozzle momentum, q-independent) and **body-pointing** (the nose decoupled from
the flight path). Units V1–V3, one parked sibling. **The 2026-12-21 update lands only
the boost-phase course-adjustment drag exclusion and its `thrustVectoring` data flag;
V1's low-q authority floor and V2/V3 remain proposals.** Q1–Q3 are open; Q4 is superseded.
The 2026-12-23 companion lands the separate oriented true-airframe terminal-envelope
geometry; it does not extend TVC, guidance, speed, the launch gate, guns, or the earlier
9–12 m kill / 15 m severe-damage experiment.

## What is already modeled (the baseline)

The catalog's capability figures for the vectoring airframes are published figures —
they *include* thrust vectoring without the model knowing it:

| type | maxTurnG | gimbal/aspect cone | seeker range | motor |
|---|---|---|---|---|
| AIM-9X (TVC) | **50 g** | **1.6 rad ≈ 92°** | 6 km | boost-only, 5 s |
| R-73 (TVC) | 40 g | 1.31 rad ≈ 75° | 5 km | boost-only, 2 s |
| IRIS-T (TVC) | 60 g | 1.8 rad ≈ 103° | 6 km | boost-only, 2 s |
| PL-10 (TVC) | 60 g | 1.5 rad ≈ 86° | 5 km | boost-only, 2 s |
| AIM-9B (fins) | 11 g | 1.2 rad ≈ 69° | 3 km | — |

Three seams already carry the effect:

1. **`maxTurnG`** — the design cap, applied by `MissileGuidance.Steer`'s
   `min(MaxTurnG, AeroG)` (MissileGuidance.cs:684-686).
2. **`gimbalLimit` + `maxAspect`** — the HOBS launch cone: the gate's aspect test
   already allows a 92° off-axis shot on the AIM-9X (IHS-cued 90°+ geometry).
3. **`MissileAero.AeroG`** — the q-scaling authority curve `q·S·ClMax/(m·g)`: the
   boost-phase missile bends weakly (low q), the terminal missile pulls the design G.

Carrier facts (loadout data): AIM-9X on six Blue types (F-15EX, F-16, F-22, F-35A/C,
FA-18F); R-73 on six Red types (MiG-29, MiG-35, Su-27, Su-30SM, Su-34, Su-35); IRIS-T
on Gripen; PL-10 on J-10C/J-20 (the last two not fielded in `ModernBattle`). All four
TVC types declare the energy-model fields (`HasEnergyModel` true) and all are
boost-only motors (`sustainThrust: 0`): AIM-9X has a 5 s boost, the other three 2 s.
MICA-IR, ASRAAM and AIM-9B are
fin-only — the flag stays false for them.

## The two gaps (the physics)

**Gap 1 — the low-q floor.** Real TVC authority is nozzle momentum:
`thrust × sin(deflection)`, **q-independent**. `AeroG`'s pure-q curve under-models
exactly the window where that matters. Measured shape (AIM-9X, 15° deflection): at a
12 km / 250 m/s launch the fin curve gives `q·S·ClMax/(m·g) ≈ 1.0 g` of authority while
the nozzles give `24 kN × sin 15° / (85 kg · g) ≈ 7.4 g` — a 7× difference in the first
seconds, which is precisely the extreme-HOBS bend window (a 92° launch must bend ~90°
right after boost). The honest shape is **burn-gated**: after burnout (age > total burn
time) thrust is zero, so there is no vectoring authority — fins only, and the model's
coast regime (the 1 g sustained floor + the instantaneous aero cap) is already correct
for that. **Not landed:** the AeroG floor and the gate propagation described here are
future V1 work. The 2026-12-21 landing changes only `SustainedLoadFactor`'s boost-phase
course-adjustment budget; it does not add an AeroG floor or alter the launch gate.
The floor therefore would live in exactly one place — `MissileAero.AeroG` — and propagate
to its three consumers: `Steer`'s turn cap (MissileGuidance.cs:685), the gate's two-body
check (MissileIntercept.cs:147) and the gate's scan (MissileIntercept.cs:262).

**Gap 2 — body-pointing.** The seeker's gimbal test rides the **velocity axis** (the
flight path). A real TVC missile points its *nose* at the target independently of its
flight path (the in-flight 360° capability): it can hold seeker lock through a hard
bend where the flight path swings away. The model cannot — a hard bend that swings the
velocity axis out of the cone loses the seeker and falls through to pitbull/coast.
This binds only at large slip angles (the early HOBS bend, or a post-launch
hard-maneuvering target); terminal PN convergence keeps the missile roughly aligned
anyway. A cheap approximation exists (for TVC types the cone rides the LOS during the
initial bend), but it is a guidance-law change — gated on measurement (V3, Q3).

## Units

### V1 — the vectoring authority floor. Size S.

- `thrustVectoring` (bool, default false) on `MissileTypeFile`/`MissileType`, loaded by
  `MissileTypeLoader` — the `isBomb`/`isAntiRadiation` precedent (optional bool,
  exempt-field style). **The flag landed 2026-12-21** on exactly four files: `aim9x`,
  `r73`, `iris-t`, `pl10`; the low-q authority floor below remains open.
- One constant: the nozzle deflection. **Q1 (shape):** (a) a bool flag + one
  `Tuning.Guidance.TvcDeflectionDeg` constant — recommended, because the deflection is
  a vendor-claim band (~10–20°, never published per type), so one honest knob beats
  four false-precision numbers; or (b) a per-type numeric authority field.
- The floor term, in g (matching `AeroG`'s unit):
  `ThrustAt(t, age) × sin(δ) / (mass(age) × g₀)`, zero when the flag is false, when
  age ≥ total burn time (no thrust, no vectoring), and the legacy path untouched
  (`HasEnergyModel` false returns `MaxTurnG` directly). `AeroG` returns
  `max(q-curve, vectoring)` for flagged types. **Q2 (value):** ~15° — the mid-band of
  the vendor claims. Label it honestly: *reasoned, not measured* (there is no
  published per-type figure to anchor; the lever-3 precedent — constants confirmed by
  measurement — has nothing to confirm here).
- `SustainedLoadFactor`: **landed 2026-12-21** — for a `thrustVectoring` type during
  boost only, `drag0` is zero in the course-adjustment balance. Sustain/coast keep the
  thrust-drag balance, and `StepSpeed` is unchanged. This supersedes the original Q4
  assumption that the balance needed no change.
- No RNG, no state — deterministic by construction. The TVC unit alone leaves unflagged
  types' steering and energy behavior byte-identical; the separate 2026-12-23
  oriented-envelope companion still changes terminal geometry for every shipped airframe.
- **Future V1 tests (not yet implemented):** the `AeroG` floor facts (flagged/unflagged ×
  in-burn/out-of-burn × the altitude/speed shape — the floor binds only at low q) and the
  gate propagation (a HOBS two-body check would see the higher authority). The landed
  2026-12-21 tests cover the sustained-budget exclusion, loader round-trip, and data-file
  pins. Cross-ref: `SeekerLock.cs`'s header calls AeroG's q-scaling "already
  honest" — V1 revisits exactly that sentence (lever 3 deliberately left authority
  alone; this is the authority-side sibling, and decision point 9 is not re-opened:
  the Doppler gate is orthogonal to propulsion).

### V3 — the measurement probe. Size S, no shipped code.

The lever-3 probe pattern (`Lever3ProbeTests`, deleted before commit). Before/after V1,
over the canonical legs plus a WVR-heavy probe scenario: (a) the IR kill share, (b)
HOBS-shot lethality (launch aspect > 45°), (c) the IR closest-approach / miss-distance
distribution, (d) the gate pass-rate change (does the floor let more extreme-HOBS shots
through the two-body check?). This is the evidence for Q3 and the honest report: if the
matrix-visible effect is reshuffle-scale, the plan says so and V2 stays parked.

### V2 — body-pointing. Size M, gated on V3.

For flagged types, the seeker's cone test rides the LOS during the initial bend instead
of the velocity axis (the nose points independently of the flight path). A
`MissileGuidance` seeker-branch change plus the `Steer` alignment; needs its own anchor
argument (the published in-flight HOBS capability) and a V3 measurement showing the
slip-angle seeker loss is real. **No measurement → V2 stays parked** (the dead-code
discipline: a mechanism no shot exercises does not ship).

### V4 — pilot IHS discipline. Parked.

The gate already allows 92° shots (the `maxAspect` data); what is missing is the
pilot's *discipline* — IHS cueing, aspect-aware IR employment, the WVR BFM law that
exploits vectoring. That is a maneuver-plan sibling (its decision-layer track), not a
weapons unit: parked until WVR becomes the validation target.

## Validation economics

- **WWII leg: byte-identical** (guns only, no missiles, and gun geometry is unchanged).
  **The TVC flag alone leaves the Cold-War legs byte-identical** (AIM-9B/AIM-7B/AIM-4C/
  R-3/R-5 — none flagged); the oriented-envelope companion is measured separately rather
  than assumed neutral.
- **Golden moves** (`DeterminismTests.RunCanonical` runs `Scenarios.ModernBattle`,
  which fields AIM-9X on six Blue types and R-73 on six Red; the 2026-12-19 run fired
  14 AIM-9X + 12 R-73 shots) → re-pin from measurement, never hand-blessed.
- **Matrix legs:** F16vMig29 (both sides TVC IR) and F22vSu35 (AIM-9X vs R-73) are the
  air-to-air legs that move; F15ExvSamNetwork and Fa18FvSurfaceGroup carry AIM-9X in
  the loadout but fight ground targets, where IR employment is marginal — V3 measures
  which legs actually move. SpitfirevBf109 unchanged. The FL350 BVR leg is
  structure-asserting (no bands/pins) and expected unchanged.
- **The matrix-visible effect is reshuffle-scale, honestly:** the legs are BVR-
  dominated; IR kills are a thin slice (the 2026-12-19 modern run: AIM-9X 0/14, R-73
  0/12; the F16 leg's R-73 1/144). The payoff is **WVR fidelity** — extreme-HOBS shots
  becoming genuinely lethal in the merge — which is precisely the regime the canonical
  matrix under-represents. The honest report is the N5/lever-3 pattern ("the mechanism
  moves, the aggregate is reshuffle-dominated") with a bigger golden move.
- **Future V1 coupling (not current behavior):** the gate's two-body check would see the
  higher authority (more extreme-HOBS launches could pass — to be measured in V3). The
  landed drag-budget change leaves the gate untouched; lever 3's notch is untouched
  (orthogonal: the Doppler gate is the seeker's *radar* physics, TVC is propulsion); the
  T4.3(a) launch-gate boundary is untouched.
- **Re-pin discipline:** mid-epoch → the 20-seed subset pins re-derive for the units
  that move the model; the nightly 100-seed pins wait for the epoch boundary.
  `docs/status.md` updates in the same commit as the landing unit (the knob entry +
  the WVR bullet).

## Open decisions

- **Q1 — constant shape.** (a) bool flag + one `Tuning.Guidance` deflection constant
  (recommended) vs (b) per-type numeric authority field.
- **Q2 — deflection value.** ~15°, mid-band of the vendor claims, labeled *reasoned,
  not measured*.
- **Q3 — V2 go/no-go.** After V3: does slip-angle seeker loss actually show up on
  measured HOBS shots? No measurement → V2 parked.
- **Q4 — superseded by the 2026-12-21 landing.** Boost-phase TVC course adjustments
  now exclude zero-lift drag from `SustainedLoadFactor`; sustain/coast and `StepSpeed`
  are unchanged. Q1–Q3 remain the open V1/V2 decisions.

## Sequencing

V1 (code + tests + re-pins, the two-commit pattern) → V3 probe (measurement, deleted
before commit) → Q3 decision → V2 only if measured. V4 parked with the maneuver track.
Nothing here blocks the live plan (`review-2026-12-10-plan.md`); this is a candidate
unit for the next epoch — unless WVR fidelity is declared the target, in which case
V1 + V3 land first and V2 follows the measurement.
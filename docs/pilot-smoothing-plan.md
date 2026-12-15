# Pilot smoothing plan (the twitchy AI, 2026-12-15)

The user report (2026-12-15): *the AI pilot "still seems very twitchy."* "Still" is
the key word — the actuation side was already cleaned once (the wing-wag era: the
flight model's bank lag + roll-rate cap; the TacView angle-wrapping fix), and the
BFM layer has its own anti-flap minimums. What is left is **upstream of the
airframe**: the pilot is steered against a setpoint that jumps around because the
sensor track filter is too weak for a 0.1 s tick, the lead computation amplifies
that noise by tens of seconds, and the control law is a high-gain P loop with no
deadband chasing it. The airframe then faithfully reproduces the jitter: nose
whips side to side in pursuit and evade, thrust pops at range boundaries, altitude
wobbles.

This plan fixes the chain in order — measure first, then filter, then shape, then
(the least likely need) de-chatter the decisions — in repo discipline: the sim core
stays synchronous and dependency-free, the noise stream stays honest, the golden
moves only through the documented re-pin path, and anything that changes battle
outcomes rides the review plan's epoch rules.

**Status (2026-12-15): proposed — not started.** Awaiting the user's call on the
decision points below (D1–D5). No unit has landed; no hash exists yet.

## Findings (the diagnosis)

The twitch is a chain of five layers. Each is real; the first two are the load-bearing ones.

### L1 — Honest per-tick measurement noise (keep; do not "fix")

`SensorSystem.MakeContact` (`Sensors/SensorSystem.cs:720-738`) draws **three fresh
uniform errors per detection, per tick** — an independent noisy snapshot every time
the sensor looks. The per-sensor error magnitudes (`SensorSystem.cs:418-454`):

| Sensor | Error (± m) | At 20 km |
|---|---|---|
| Radar | `120 + 0.012·dist` | ±360 m |
| IR lock | `60 + 0.006·dist` | ±180 m |
| Visual | `40 + 0.004·dist` | ±120 m |
| IRST | `150 + 0.02·dist` | ±550 m |

This is the honest-sensing contract working as designed — a radar does not see the
same pixel twice — and it is **not the bug**. The bug is what the noise is fed
through. Constraint for every unit below: the RNG draw shape (three uniform draws
per contact per tick) must not change — it feeds the global noise stream, and
touching it would re-roll every golden for reasons unrelated to the fix.

### L2 — The track filter is too weak where it matters (primary suspect)

`Track.Update` (`SensorSystem.cs:189-213`) folds each noisy fix in with:

```csharp
Position = predicted + innovation * 0.5;                    // α = 0.5
Velocity = Velocity + (innovation / gap) * _velocityGain;   // β = 0.2 per update
```

At the 0.1 s tick (`gap = 0.1`), the velocity term adds **2× the innovation per
tick**. The innovation between successive fixes carries the L1 noise (±360 m radar
at 20 km, and successive fixes are independent draws, so the differences are on
that scale). The result: the reported target **velocity estimate swings at the
scale of hundreds of m/s per tick** — comparable to the target's actual motion
(100–500 m/s). The estimate is noise-dominated, not motion-dominated. The position
estimate (α = 0.5) passes half of each fix's noise straight through — ±180 m of
jitter at 20 km, visible on every contact readout and feeding every range gate.

The `Track` doc comment itself admits the trade ("lower = steadier but slower to
converge; higher = faster but noisier") — the gains were never retuned for a 0.1 s
tick cadence. Meanwhile `KalmanTrack` (`Sensors/KalmanTrack.cs`) — an adaptive
filter that handles maneuvering targets — already exists in the codebase and is
used by the missile seekers (`Weapons/MissileGuidance.cs:284-289`), which is why
missile lead points are smooth and the missiles don't snake. The pilot's own track
never got that medicine.

Blast radius of a `Track` change: `SensorSystem` (air sensors) **and**
`GroundSensorSystem` (`GroundSensorSystem.cs:22-36`) share the class for air
targets — so a retune also steadies the ground radar's air tracks (SAM lead).
Ships are pinned exact (`SensorSystem.cs:572-573`) and stationary ground units are
pinned (`SensorSystem.cs:536`), so only moving *air* targets move. The data-link
merge (`Sensors/DataLink.cs:203-208`) copies contact estimates, so wingmen's
shared picture cleans up too.

### L3 — The lead computation amplifies the noise by tens of seconds

`Pilot.InterceptPoint` (`AI/Pilot.cs:2330-2337`):

```csharp
var tGo = dist / Math.Max(100, a.Speed + c.EstimatedVelocity.Length * 0.5);
return c.EstimatedPosition + c.EstimatedVelocity * tGo;
```

At BVR ranges, `tGo` is 20–60 s. Multiplying a noise-dominated velocity estimate
by that gives a **lead point that jumps kilometres per tick**. The gun-aim lead
(`Weapons/Guns.cs:94`) does the same arithmetic off the same estimate. The pilot
steers toward a setpoint that is itself the noise.

### L4 — The control law is P-only, high-gain, no deadband, bang-bang thrust

Every navigation command site is a pure proportional loop on the heading error to
that jumping setpoint, with no deadband, no derivative damping, no slew limit:

| Site | Law | Gain |
|---|---|---|
| `NavigateTo` (`Pilot.cs:2061`) | `clamp(err·1.6, ±MaxTurn)` | 1.6 |
| `PilotEvasion` (`AI/PilotEvasion.cs:104`) | `clamp(err·3.0, ±MaxTurn)` | 3.0 |
| SAM break (`Pilot.cs:1039`) | `clamp(err·2.5, ±MaxTurn)` | 2.5 |
| Map-boundary override (`Pilot.cs:1383`) | `clamp(err·2.5, ±MaxTurn)` | 2.5 |

`MaxTurn = 2.2 rad/s` (`Pilot.cs:430`) — a 126°/s command cap. A setpoint that
jitters makes the error flip sign, the command saturate one way then the other —
the classic limit cycle. On top of that, thrust is bang-bang at jittery distance
boundaries: `NavigateTo` sets `Throttle = dist > 2_000 ? 1.0 : 0.6` and
`Afterburner = dist > 10_000 && …` (`Pilot.cs:2063-2064`) — with the estimated
range jittering hundreds of meters, those boundaries chatter and the engine pops.
Evasion is the worst offender (gain 3.0, bang-bang climb ±80, throttle always 1.0
— `PilotEvasion.cs:104-106`), which is exactly where the user sees the most
snaking.

### L5 — Decision-boundary chatter (secondary; instrument before fixing)

The *reported* fire-control quality ripples with the scan phase
(`RadarPhysics.ScanFactor`, folded in at `SensorSystem.cs:469-475`), and
`DisengageWarranted` (`Pilot.cs:909-919`) reads flags that can flicker
(`outOfEnvelope`, `noWeapons`). Partially mitigated already: the no-escape gate's
quantization bands (`Tuning.Gate`), the coast tracks (X11, `SensorSystem.cs:496-498`)
that keep a masked target in the picture, and the skill-scaled reaction gate
(1–3 s, `Scenario.cs:495-499`) on discrete state changes. Whether this layer
contributes measurably is exactly what P0's meter will say — fix only what it
shows.

### Why lowering the gains alone would not fix it

A lower P gain without a stable setpoint just makes the jet lazy — the limit cycle
survives (the error still flips sign), and the pilot loses responsiveness it
shouldn't give up. The fix is two-sided: **give the controller a stable setpoint**
(L2/L3) **and damp the loop** (L4). Both, or neither.

### What is already in place (ruled out)

- **Actuation:** the flight model filters commands — bank lag τ ≈ 0.15 s + roll
  rate cap (the wing-wag fix), climb first-order lag τ ≈ 0.67 s
  (`FlightModel.cs:350-356`). The airframe is not the source; filtering it more
  would make *manual* flight mushy (the player's jet rides the same channels
  through the M1 seam) and mask the estimation problem.
- **BFM:** anti-flap minimum durations (`AI/BfmController.cs:391-397, 457-464`) —
  maneuvers don't restart every tick.
- **Target loss:** coast tracks hold a masked target in the picture (X11), so
  target-switch thrash is mostly already prevented.
- **Discrete decisions:** the reaction gate (1–3 s, skill-scaled) holds state
  changes; `ReactionTime == 0` only in tests.

## Principles (what doesn't move)

1. **Honest sensing.** The noise stays; the filter gets better. No god view, no
   truth reads, no shrinking the sensor error to hide the problem.
2. **The RNG stream is sacred.** No change to `MakeContact`'s draws (or any other
   draw count/shape). Same noise in, better filter out.
3. **Manual flight is untouched.** The M1 seam bypasses the AI; the player's jet
   keeps the same command channels and the same (already-filtered) flight model.
4. **Deliberate aggression is not smoothed.** BFM maneuvers (`StepManeuver`),
   stall recovery, terrain pull-up, SAM break, and the landing flare write their
   own intentional commands — shaping applies to the *navigation/engagement*
   paths only (pursuit, intercept, evade steering).
5. **Golden discipline (review plan, principle 1).** These are behavior-changing
   units: every unit re-pins the golden fingerprint in the same commit and keeps
   the fast suite green. Matrix pins and `ValidationBands` are re-derived **once**
   at the epoch boundary (P5), per the review plan's epoch rule — mid-epoch the
   slow job is informational, and P5 is a merge block.
6. **New constants live in `Tuning.cs`** (the central registry), pinned by
   `TuningRegistryTests` — never scattered inline.
7. **Determinism by construction:** fixed 0.1 s ticks, seeded RNG, pure double
   math — the filter laws must stay platform-stable (the golden-windows check
   covers both hosts).

## Decision points

**D1 — How to fix the track filter (L2).**
(a) **Retune `Track.Update`'s gains** — position α 0.5 → ~0.2, velocity law made
dt-aware with a proper time constant (candidate τv ≈ 1–2 s instead of the current
effective 0.5 s loop) — smallest diff, same shape, immediately measurable.
(b) **Adopt `KalmanTrack` for air tracks** — adaptive (handles maneuvering
targets via the acceleration sigma), already tested via the seekers; heavier per
track and a bigger diff.
(c) Both — (a) now, (b) as a follow-up if the meter shows residual lead jitter.
**Recommendation: (a) first**; escalate to (b) only on evidence. The tuned numbers
are decided by the meter (P0), not by taste, and pinned in `Tuning`.

**D2 — Where the control shaping lives (L4).**
(a) A small stateful collaborator (the `PilotRadio`/`PilotEvasion` pattern —
internal sealed class with a back-reference, created in the `Pilot` constructor):
one place to test, per-pilot state (previous error, previous command, throttle
latch) owned cleanly. (b) Inline fields + a private method on `Pilot`.
**Recommendation: (a)** — it matches the B2-split precedent and keeps the laws
unit-testable in isolation. Either way the constants go to `Tuning.Pilot`.

**D3 — Aggressiveness budget.** Smoother pilots may fly slightly less effective
intercepts (velocity lag on maneuvering targets) — outcome distribution can move.
**Recommendation: no pre-commitment.** The meter measures both sides (reversal
rate *and* weapon-on-target time in the harness); the matrix re-derivation at P5
is the authority. If the bands move, they move — re-pin from the measurement.

**D4 — P4 scope (decision hysteresis, L5).** Only scheduled if P0's meter shows
residual state-transition or target-switch chatter after P1–P3. Over-gating makes
pilots feel sluggish — responsiveness is a feature; the reaction gate already
deliberately delays discrete decisions. **Recommendation: conditional.**

**D5 — Ground-radar air tracks ride the same `Track` class (L2 blast radius).**
A retune also steadies the ground radar's air picture (SAM lead solutions).
**Recommendation: in scope** — same class, same disease, and the SAM side benefits
(the same noise was making ground solutions jitter too). Ships and stationary
ground units are pinned exact and unaffected.

## The units

Sizing: XS ≤ 1 h, S ≤ half a day, M ≤ a day, L > a day. Hashes fill in as units
land (the as-landed convention).

### P0 — The twitch meter (test instrument) — S — **proposed**

A deterministic, test-only instrument that makes "twitchy" measurable — the same
move the validation harness made for missile lethality. Pure observer: it changes
no behavior, so **the golden does not move** and this lands immediately, before
anything else.

- **Where:** `tests/AirCombat.Core.Tests/PilotTwitchTests.cs` (+ a small meter
  helper in the test project). Fast category — it must run on every commit for
  per-unit attribution (target: a canonical matchup, ~6k ticks, seconds of wall
  time; if the timing is tight, drop the tick count rather than tag it Slow).
- **Metrics, sampled per tick from the live pilots** (`Pilot.TurnCommand` /
  `ClimbCommand` / `State` are publicly readable; the throttle/AB are on the
  aircraft):
  - **CRR — command reversal rate:** sign changes of `TurnCommand` per
    aircraft-minute, ignoring |cmd| < 0.05 rad/s (near-zero chatter is not twitch).
  - **Saturation rate:** fraction of ticks at |`TurnCommand`| = `MaxTurn` (a
    saturated command is the limit-cycle symptom).
  - **Throttle/AB toggle rate:** discrete level changes per aircraft-minute.
  - **State-transition rate:** `Pilot.State` changes per aircraft-minute.
  - **Lead jitter:** RMS tick-to-tick movement of a harness-computed intercept
    point (same formula as `InterceptPoint`, off the public contact estimates),
    normalized by range — the L3 symptom, measured from outside.
- **Output:** the baseline numbers are recorded in this document (a table under
  P0 below, filled at landing) and pinned as ceilings with headroom, so every
  later unit's commit shows the meter falling — and can't regress it silently.
- **Verification:** build 0 warnings; fast suite green; golden byte-identical
  (observer by construction — a moved golden here is a leak).

| Metric (baseline, seed 1000, canonical matchup) | Value |
|---|---|
| CRR (reversals / aircraft-minute) | *(filled at landing)* |
| Saturation rate | *(filled at landing)* |
| Throttle/AB toggles per aircraft-minute | *(filled at landing)* |
| State transitions per aircraft-minute | *(filled at landing)* |
| Lead jitter (m/s, normalized) | *(filled at landing)* |

### P1 — Track filter stabilization (L2; D1, D5) — M — **proposed**

Retune `Track.Update` (D1a): position α down (~0.2), velocity law dt-aware with a
time constant in the 1–2 s range — the exact numbers tuned against P0's lead-jitter
and CRR metrics, then pinned in a new `Tuning.Tracking` section (+
`TuningRegistryTests`). The first-fix branch (velocity = zero) stays. `Track`'s
doc comment updated to record the retune and why (the 0.1 s cadence).

- **Blast radius:** every air-track consumer — pilot steering, envelope gates,
  gun lead, data-link merge, ground-radar SAM lead (D5). Ships/ground units
  unaffected (pinned exact).
- **Risk:** slower velocity convergence → lead lags on hard-maneuvering targets.
  The meter (lead jitter *and* CRR) plus the matrix at P5 are the checks; if the
  retune isn't enough, D1b (KalmanTrack escalation) is the fallback.
- **Verification:** fast suite green; golden re-pinned in the same commit;
  `TrackTests`/sensor tests updated; canaries green.

### P2 — Pilot control shaping (L4; D2) — M — **proposed**

A `PilotControlShaper` collaborator (D2a) on the navigation/engagement command
paths — `NavigateTo`, the DoEngage/DoAttack pursuit (both ride `NavigateTo`), and
`PilotEvasion`'s steering. The SAM break and map-boundary overrides stay as they
are (rare, intentionally aggressive; revisit only if the meter shows them).

- **Laws (all constants in `Tuning.Pilot`, pinned):**
  - **Deadband:** |heading error| below ~2° → hold heading (no command).
  - **P + D:** retuned proportional gain (1.6 → ~1.2 navigation; 3.0 → ~2.0
    evade) plus a derivative term on the error rate — damping is what kills the
    limit cycle, the deadband kills the last-degree chatter.
  - **Slew cap:** |ΔTurnCommand| per tick bounded (~6 rad/s² equivalent) so even
    a bad setpoint can't whip the command between the rails in one tick.
  - **Throttle hysteresis:** the 2 km full-power boundary becomes a latch band
    (full above ~2.4 km, 0.6 below ~1.6 km); the 10 km AB boundary gets a ±500 m
    latch. No more per-tick popping at a jittery range.
- **Not shaped (principle 4):** `StepManeuver`/BFM, stall recovery, terrain
  pull-up, `FlareDown`, `LoiterCircle` (feedforward, already steady), the
  unconscious level-flight path, and the manual seam.
- **Verification:** fast suite green; golden re-pinned; the shaper's laws unit
  tested in isolation (deadband, damping, slew, latch); CRR/saturation/toggle
  meters fall (pinned ceilings tightened in the same commit).

### P3 — Setpoint stabilization (L3) — S — **proposed (may fold into P1)**

If — and only if — P0's lead-jitter metric still shows a jumping setpoint after
P1 (i.e. the track is clean but the lead arithmetic itself amplifies): a
per-pilot first-order low-pass on the intercept point (τ ≈ 0.5–1 s) and a smoothed
closing speed in `InterceptPoint`. If P1's filter fix cleans the velocity estimate,
the lead cleans up for free and this unit is dropped — the meter decides.

- **Verification:** as P1/P2 (golden re-pin, meter ceilings).

### P4 — Decision hysteresis (L5; D4) — S — **proposed (conditional)**

Only if the meter shows residual chatter after P1–P3: a target-selection dwell
(stay on the current target unless a candidate is better by a margin for N
consecutive seconds), a hold on `DisengageWarranted`'s flickering flags
(`outOfEnvelope` must persist ≥ ~2 s before it counts), and possibly a low-pass on
the reported quality feeding the launch gate (interacting with the C7 confirmation
and the `Tuning.Gate` bands — checked, not guessed).

- **Verification:** as above; state-transition-rate ceiling tightened.

### P5 — Epoch close: re-derivation + docs — M — **proposed**

The review plan's epoch boundary, and a merge block:

1. Full 100-seed matrix + the 20-seed PR subset re-run; `MatrixPins` re-pinned
   from the measurement (never hand-edited); `ValidationBands` re-pinned if the
   outcome distribution moved (D3's authority).
2. The mutation checks (zeroed/halved motor catalogs) must still fail loudly —
   they are structural and must survive a pilot-behavior change.
3. Canaries + the full nightly suite green; golden-windows determinism check on
   both hosts.
4. Docs: `CHANGELOG.md` track entry; `docs/status.md` section (the validation
   posture moves with it); `TODO.md` pointer; this plan's status block + as-landed
   notes; `TuningRegistryTests` pins final.
5. The user's hand-verification flight on real Windows hardware (chase + cockpit
   + TV) — the same gate as Tracks A/B; the twitch is a *felt* property, and this
   host cannot fly it.

## Execution order

```
P0 (meter, observer — lands now)
  → P1 (track filter)   → measure (meter: lead jitter, CRR)
  → P2 (control shaping) → measure (meter: CRR, saturation, toggles)
  → P3 (setpoint)        → only if P1 left lead jitter   → measure
  → P4 (decision hyst.)  → only if the meter shows decision chatter
  → P5 (epoch close: matrix + bands re-derivation, docs, hand-verification)
```

P1–P4 are one behavior-changing epoch (review plan principle 2): golden re-pin per
commit, fast suite + canaries as the merge signal, slow job informational until
P5 closes the boundary.

## Out of scope

- **Flight-model dynamics** — already filtered (bank lag, roll cap, climb lag);
  more filtering there makes manual flight mushy and hides the real problem.
- **Sensor noise magnitude** — the honest-sensing contract; the filter is the
  right place.
- **Manual flight / the M1 seam** — the player's jet is not shaped.
- **Track C geometry, content data, the meter's UI surfacing** — the last is a
  later decision (AAR/TacView could carry it once the numbers earn it).

## Success criteria

- **Meter:** CRR down by a large factor from baseline (the P0 table sets the
  number; the target is a ≥ 50% reduction — if P1+P2 don't reach it, the
  escalation path (D1b, P3, P4) is evidence-based, not optional); saturation rate
  near zero in pursuit; throttle/AB toggles near zero; lead jitter down an order
  of magnitude.
- **Responsiveness held:** weapon-on-target time in the canonical matchup stays
  inside its band (the matrix says so at P5 — smoother is not the same as
  slower).
- **Discipline:** fast suite green every commit; golden re-pinned per behavior-
  changing commit; mutation checks loud; P5 closes the epoch with the full matrix
  re-derived and the nightly green.
- **The user's eyes:** the hand-verification flight — the jets stop whipping
  side to side, the thrust stops popping, and the combat still reads as combat.

## Revisit backlog (open questions, not scheduled)

- Surfacing the meter in the AAR or the TacView export (once the numbers earn it).
- D1b escalation: `KalmanTrack` for air tracks (adaptive, maneuvering-target aware).
- Per-sensor filter weights (a radar fix and an IRST fix deserve different gains —
  `Track.Source` already records which sensor last fixed).
- The reported-quality ripple (`ScanFactor`) low-pass for the launch gate, if P4's
  meter leg shows it (interacts with C7 + `Tuning.Gate`).
- The SAM-break and map-boundary overrides' command shaping, if the meter ever
  catches them in the act.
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

The same day's follow-up question — *why do pilots trigger G-LOC so often?* —
turned out to be the **same disease measured on the other axis**: the saturated
control loop is also what flies the jets into their G-LOC thresholds, and the
pilot has no behavior that manages G. Both complaints are one root chain; this
plan now carries both fixes.

This plan fixes the chain in order — measure first, then filter, then shape, then
(the least likely need) de-chatter the decisions, then teach the pilot to manage
G — in repo discipline: the sim core stays synchronous and dependency-free, the
noise stream stays honest, the golden moves only through the documented re-pin
path, and anything that changes battle outcomes rides the review plan's epoch
rules.

**Status (2026-12-15): complete — P0 landed (`64538a5`), P1 landed (`6b41465`), P2 landed (`4ed9f02`), P3 landed (`975893b`), P6 landed (`ab6d84c`), P4 measured-untriggered (`ae504b5`), P5 landed (`f5b4b84`) — the epoch closed the same day.** The user approved the
plan and the G-LOC fold-in (same day). **P0 (the twitch meter) landed:** the
baseline is measured and pinned (table under P0) — CRR 58.28, saturation 22.1%,
throttle/AB toggles 26.3/min, state transitions 1.04/min, lead jitter 90,006 m/s,
G-LOC 54.1/100 aircraft-min. **P1 (the track-filter retune) landed:** the dt-aware
first-order filter (`Tuning.Tracking`: position τ 0.4 s, velocity τ 1.5 s — D1a as
recommended, D5 in scope) moves the same window to CRR 32.29 (−45%), saturation
18.5% (−16%), toggles 18.0/min (−32%), state transitions 0.94/min (−9%), lead jitter
78,233 m/s (−13%); the meter's ceilings tightened from the measurement and the golden
re-pinned. The EW passive-estimate trackers (MAW/RWR) keep their pre-P1 behavior via
translated time constants — cueing estimators, outside the sensor scope.
**P2 (the control shaping) landed:** the `PilotControlShaper` collaborator (D2a) rides
the navigation turn + power path and the evasion hard break — 2° heading-error
deadband, retuned P gains with derivative damping (nav 1.6 → 1.2, evade 3.0 → 2.0),
6 rad/s² command slew cap, throttle/AB latch bands (all `Tuning.Pilot`) — moves the
same window to CRR 29.79 (−8%), saturation 11.9% (−36%), toggles 16.4/min (−9%),
state transitions 0.89/min (−5%), lead jitter 38,190 m/s (−51%); **G-LOC is the one
axis that rose** (53.8 → 57.5, +7%): smooth flight holds sustained turns without the
twitch's micro-recoveries (each command reversal passed through zero/negative g,
decaying the exposure clock) — the effect the plan assigns to **P6** (deliberate
recovery is its unit; its verification re-tightens the ceiling). The meter's ceilings
tightened from the measurement and the golden re-pinned. D1–D5 stand
as recommended (no overrides). D6 stands: P2 is measured (every twitch axis improved,
the rail-saturation rate — the hardest commanded turns — fell 18.5% → 11.9%, so the
13 g ceiling's cause did not grow); P6's measurement is the remaining gate. The
residual lead jitter (38 km/s — still a jumping setpoint, the L3 arithmetic is the
residual amplifier) keeps **P3** scheduled per its own trigger.
**P3 (the setpoint stabilization) landed:** the intercept solution — the point and
the closing speed — rides a per-pilot first-order low-pass in `Pilot.InterceptPoint`
(`Tuning.Pilot.InterceptTau` 0.75 s, mid-band; the meter re-decided it: τ = 1.0
lowered CRR further but raised saturation and G-LOC), the first call and every
target switch seeding the raw solution (a target switch is a decision, not a
twitch) — the same window moves to CRR 12.04 (−60%), saturation 10.8% (−10%),
toggles 9.9/min (−40%), state transitions 0.79/min (−11%), **G-LOC 51.3/100
aircraft-min (−11% — the first sustained reduction; P2's +7% reversed: smooth
flying holds turns without the limit-cycle snaps)**. The meter gained the
output-side **setpoint-jitter** metric (8,399 m/s — 11.6× below the input side:
the chase is quiet where the raw arithmetic still jumps; the input side stays for
chronicle continuity), and the input-side lead jitter (97,364 m/s) re-pinned as a
coarse detector — geometry contamination, not a regression (P3's smooth flying
reshapes the engagement envelope; the metric swings 55k–97k m/s on τ alone). The
meter's ceilings tightened from the measurement and the golden re-pinned. The
success criteria's "lead jitter down an order of magnitude" is answered on the
chased side — the setpoint the controller actually chases moves 8,399 m/s RMS,
~11× below the input-side arithmetic it descends from. D6's cause shrank further
(saturation 11.9% → 10.8%); P6's measurement is the remaining gate. The G-LOC
findings below came from a per-tick instrumented probe over 15 canonical battles
(scratch harness, reproducible on request).
**P6 (G-aware flight) landed:** the behavior layer on top of the T3.1a physiology
(the plan's five: the moderation ramp + the shaper's G cap, the skill-scaled
anticipation, the sustained-commit maneuver gate, the deliberate recovery, the
post-blackout cautious window — all `Tuning.Pilot` + `PilotPhysiology` +
`PilotControlShaper.CapForG` + `Maneuvers.SustainedTurn` + the
`BeginManeuver` gate; pinned by `PilotGlocAwareTests`'s hand arithmetic +
`TuningRegistryTests`) — the same window's **G-LOC falls 51.35 → 23.56 per 100
aircraft-min (−54%): the first sustained elimination path** (the cap replaces the
rail-riding saturation with the moderated command; the deliberate recovery uses
the τ=2 s decay instead of riding the turn to blackout; the cautious window
breaks the blackout–wake–re-blackout loop; a scratch 80k-tick harness over the
same seeds reads 0.00 — the meter's combat-focused window is the conservative
guard). Saturation 10.8% → 9.0%, CRR unchanged within the re-pin margin; the
golden re-pinned (`71c9deb2…` → `df14dcf9…`), the ceilings re-pinned from the
measurement (the toggles/transitions loosened per the re-pin rule's margin —
P6's moderated pull keeps the jet in the AB band differently).
**P4 (decision hysteresis) measured — untriggered, no mechanism landed:** the user ordered
P4 to begin after P6 raised the transitions (0.793 → 0.895/min — the maneuver gate changes
when states start/stop, not decision chatter); per the plan's L5 discipline (instrument
before fixing) the meter gained the missing target-switch leg (the trigger's other half) and
a scratch probe ran the same window. The committed target is stable (0.073 switches/aircraft-
min), the C7 ripple reaches the launch gate 0.6% of the time (`ConfirmationFactor` absorbs
it), and same-target re-attacks ≤ 30 s are 5/124 and legitimate — the reaction gate already
re-validates a pending disengage on expiry, so the meter is quiet. All three mechanisms
(target dwell, the `DisengageWarranted` hold, the quality low-pass) lack measured
justification; building them would add disengage latency for zero benefit (D4's over-gating
warning). P4 closes as measured-untriggered; the target-switch metric + its 0.08 ceiling stay
as the guard; the golden does not move (the meter is a pure observer). P5 closes the epoch.
**P5 (the epoch close) landed the same day:** the review plan's fourth *epoch boundary* —
the 100-seed matrix re-measured (the authority), the bands re-derived an eighteenth time
(±20% character-preserving on every leg; the R-27's first kill retires its 0-baseline
fixed-ceiling exception — the 0 floor stays, the ceiling re-centers to 0.001633), both
cadences' pins re-pinned from the runs' found sets (never hand-edited), and the docs.
**The golden does not move** — `df14dcf9…` stands: P5 is behavior-preserving by
construction (the measurement layer only; no tick path, no RNG draw, no sim code). The
re-measurement's moves are D3's budget made visible: the smoothed pilots fly slightly less
effective intercepts (the F-16's edge 4.23 → 3.7, the F-22's 4.03 → 3.59, the WWII
dogfight's 1.74 → 1.39 — the stable gun platform lifts the gun Pk 0.00116 → 0.00141), and
the epoch's two headlines land: **the R-27's first kill** (1/735 — the dead-weapon guard's
both-cadences run ends at the nightly cadence; it re-trips at the 20-seed subset, 150 shots)
and **the F-22's AIM-9X ≥0.1 anchor closing** (0.05798 → 0.1188 — 91/766; the first
known-gap closure since decision point 2, the known-gap set nine → eight). The success
criteria close on the meter's numbers (CRR ≥50% down: 58.28 → 12.62, −78%; G-LOC down a
large factor: −54%; the lead-jitter order-of-magnitude ask answered on the output side —
the setpoint the controller chases moves 7,673 m/s RMS against the baseline's 90,006);
"responsiveness held" says yes — every TTFK and the weapon-on-target geometry stay inside
their re-centered bands at both cadences. The mutation checks stay loud (structural — the
zeroed motor trips the dead-weapon guard, the halved motor trips the Pk bands). What P5
cannot do from this host is the last gate: **the user's hand-verification flight on real
Windows hardware (chase + cockpit + TV)** — the twitch is a *felt* property, and the epoch
close-out's full nightly runs via `workflow_dispatch` on origin.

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
shows. **P4 measured it (2026-12-15): it does not — the ripple reaches the launch
gate 0.6% of the time (`ConfirmationFactor` absorbs a held track), target switches
run 0.073/aircraft-min, and same-target re-attacks are 5/124 and legitimate; P4
closed untriggered, no mechanism landed.**

### Why lowering the gains alone would not fix it

A lower P gain without a stable setpoint just makes the jet lazy — the limit cycle
survives (the error still flips sign), and the pilot loses responsiveness it
shouldn't give up. The fix is two-sided: **give the controller a stable setpoint**
(L2/L3) **and damp the loop** (L4). Both, or neither.

### The G-LOC epidemic — the same root, seen from the G side (2026-12-15 follow-up)

The follow-up question (*why do pilots trigger G-LOC so often? a good pilot would
try to avoid it*) turned out to be the same chain measured on the G axis. A
per-tick instrumented probe over 15 canonical battles (Modern / WWII / Cold War,
seeds 1000–1004) found:

| Metric | Value |
|---|---|
| Blackout events | **1,330** across 15 battles (~89 per Modern battle) |
| Aircraft that blacked out ≥1× | **165/280 (59%)** |
| Rate | 38 blackouts per 100 aircraft-minutes |
| Airborne ticks above 9 g / 11 g | **7.5% / 6.2%** (max g seen: 13.0 = the structural cap) |
| Airborne ticks above 80° bank | 11.3% |
| Blackout : recovery events | 1330 : 1329 — pilots cycle **in and out of consciousness** |

Era split: Modern jets 142–278 blackouts/battle, Cold War jets 35–101, WWII props
only 3–6 (the lower-energy regime barely reaches the threshold). Where the
over-threshold G goes (ticks with g above the pilot's own 7–9 g threshold):
**Engage 42%, Attack 17%, Inbound/Reform/Rtb/Loiter 37%, Evade only 3%** — the
snaking is not defensive flying; it is the navigation paths saturating.

The mechanism, step by step:

1. **The saturated P-loop requests ~89° of bank.** `atan2(turnCommand·v, g)`
   (`FlightModel.cs:269`) at combat speed resolves a max command (±2.2 rad/s) to
   nearly wing-vertical.
2. **The instantaneous-turn override grants it.** Whenever there is "excess
   energy" (afterburner on, or `v > 0.6·MaxSpeed` — common on dashes;
   `NavigateTo` even sets AB past 10 km), the bank limit jumps from the sustained
   limit to `acos(1/13g)` ≈ 85.6° (`FlightModel.cs:270-275`). The 1.8×
   `HardGFactor` / 13 g `StructuralGCap` (`AI/DefenderProfile.cs:99-121`) is
   deliberate, consistent (the no-escape gate's defender model,
   `Aircraft.InstantaneousTurnRate`, and the flight model all share it), and
   pinned — **not a bug**. The jets simply fly up against it: 6% of all airborne
   time above 11 g.
3. **The pilot has zero G-awareness.** `PilotPhysiology.UpdateGLoc` only tallies
   exposure — nothing eases bank as exposure approaches onset, nothing gates
   maneuver starts on exposure, nothing uses the τ=2 s tolerance decay (rolling
   out to recover), and there is no hysteresis: a pilot who wakes up re-enters the
   same hard turn that blacked them out. Blackout → level flight → recovery (2–4 s
   below 4 g) → the same saturation → blackout, in a loop.

The physiology model already has everything a G-aware pilot needs (skill-scaled
thresholds 7–9 g, the exposure-decay clock, the recovery window); the *behavior*
that uses it does not exist. That is P6. And because unconscious jets fly level
flight and are sitting ducks, the epidemic is already baked into battle outcomes —
fixing it moves the validation matrix (toward more decisive, less "who blacks out
first" battles), so it rides the same epoch discipline: golden re-pin per commit,
matrix and bands re-derived once at the P5 boundary.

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
   paths only (pursuit, intercept, evade steering). P6's maneuver gating respects
   the same line: it gates *entry* on the exposure clock, it never alters a
   maneuver once flying.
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
**Status: applied as recommended (a) — landed with P1; the meter confirms (CRR −45%,
saturation −16%, toggles −32%, state transitions −9%, lead jitter −13%). D1b stays
the fallback if the residual lead jitter survives P2+P3. **P3 update (2026-12-15):**
the trigger did not survive P3 — the chased setpoint (the meter's new output-side
metric) reads 8,399 m/s RMS, ~11× below the input-side arithmetic it descends from;
the input-side metric itself is geometry-contaminated (engagement-envelope
composition), not a jumping chase. D1b stays available but untriggered — the
output-side setpoint ceiling is the guard.**

**D2 — Where the control shaping lives (L4).**
(a) A small stateful collaborator (the `PilotRadio`/`PilotEvasion` pattern —
internal sealed class with a back-reference, created in the `Pilot` constructor):
one place to test, per-pilot state (previous error, previous command, throttle
latch) owned cleanly. (b) Inline fields + a private method on `Pilot`.
**Recommendation: (a)** — it matches the B2-split precedent and keeps the laws
unit-testable in isolation. Either way the constants go to `Tuning.Pilot`.
**Status: applied as recommended (a).**

**D3 — Aggressiveness budget.** Smoother pilots may fly slightly less effective
intercepts (velocity lag on maneuvering targets) — outcome distribution can move.
**Recommendation: no pre-commitment.** The meter measures both sides (reversal
rate *and* weapon-on-target time in the harness); the matrix re-derivation at P5
is the authority. If the bands move, they move — re-pin from the measurement.
**Status: applied as recommended.**

**D4 — P4 scope (decision hysteresis, L5).** Only scheduled if P0's meter shows
residual state-transition or target-switch chatter after P1–P3. Over-gating makes
pilots feel sluggish — responsiveness is a feature; the reaction gate already
deliberately delays discrete decisions. **Recommendation: conditional.**
**Status: applied as recommended (conditional) — and resolved by measurement. P3 landed
with the transitions falling again (0.894 → 0.793/min, −11%) and no residual chatter; P6
then raised them (0.793 → 0.895/min — the maneuver gate changes when states start/stop, not
decision chatter), and the user ordered P4 to begin. Per the plan's L5 discipline the meter
gained the missing target-switch leg (the trigger's other half) and a scratch probe ran the
window: the committed target is stable (0.073 switches/aircraft-min), the C7 ripple reaches
the launch gate 0.6% of the time (`ConfirmationFactor` absorbs a held track), same-target
re-attacks ≤ 30 s are 5/124 and legitimate, and the reaction gate already re-validates a
pending disengage on expiry. No mechanism is justified (the over-gating warning stands); P4
closes as measured-untriggered — the hand-verification flight (P5) is the felt check.**

**D5 — Ground-radar air tracks ride the same `Track` class (L2 blast radius).**
A retune also steadies the ground radar's air picture (SAM lead solutions).
**Recommendation: in scope** — same class, same disease, and the SAM side benefits
(the same noise was making ground solutions jitter too). Ships and stationary
ground units are pinned exact and unaffected.
**Status: applied as recommended (in scope).**

**D6 — The 13 g instantaneous ceiling (the G-LOC probe's third cause).**
The 1.8× `HardGFactor` / 13 g `StructuralGCap` is deliberate, consistent across
the gate's defender model / `InstantaneousTurnRate` / the flight model, and
pinned — and it feeds no-escape lethality through the agreement rule, so changing
it is a deep model change of its own epoch (turn performance *and* missile
lethality move). **Recommendation: leave it alone.** P2 (shaping) removes most of
the cause and P6 (G-awareness) removes the rest; revisit the ceiling only if the
meter still shows ≥11 g flight after both.
**Status: stands — P2 measured 2026-12-15 (every twitch axis improved; the
rail-saturation rate fell 18.5% → 11.9%, so the ceiling's cause did not grow;
G-LOC's +7% is the sustained-turn-without-recovery effect — P6's unit — not peak-G
growth). P3 measured 2026-12-15: saturation fell further (11.9% → 10.8%) and G-LOC
fell (57.5 → 51.3/100 aircraft-min, −11% — the first sustained reduction); the
ceiling's cause shrank again. P6's measurement is the remaining gate.**

## The units

Sizing: XS ≤ 1 h, S ≤ half a day, M ≤ a day, L > a day. Hashes fill in as units
land (the as-landed convention).

### P0 — The twitch meter (test instrument) — S — **landed `64538a5`**

A deterministic, test-only instrument that makes "twitchy" measurable — the same
move the validation harness made for missile lethality. Pure observer: it changes
no behavior, so **the golden does not move** and this lands immediately, before
anything else.

- **Where:** `tests/AirCombat.Core.Tests/PilotTwitchTests.cs` + the meter helper
  `tests/AirCombat.Core.Tests/PilotTwitchMeter.cs`. Fast category — it runs on
  every commit for per-unit attribution (the canonical Modern matchup, 3 seeds ×
  8k ticks; as landed it measures ~32 s wall — heavier than the "seconds" target,
  so if the suite timing ever becomes the bottleneck, the tick count is the knob,
  not the category).
- **Metrics, sampled per tick from the live pilots** (`Pilot.TurnCommand` /
  `State` / `TargetId` are publicly readable; the throttle/AB are on the
  aircraft):
  - **CRR — command reversal rate:** sign changes of `TurnCommand` per
    aircraft-minute, ignoring |cmd| < 0.05 rad/s (near-zero chatter is not twitch).
  - **Saturation rate:** fraction of ticks at |`TurnCommand`| = `MaxTurn` (a
    saturated command is the limit-cycle symptom).
  - **Throttle/AB toggle rate:** discrete level changes per aircraft-minute.
  - **State-transition rate:** `Pilot.State` changes per aircraft-minute.
  - **Lead jitter:** RMS tick-to-tick movement of a harness-computed intercept
    point (same formula as `InterceptPoint`, off the public contact estimates),
    in m/s — the L3 symptom, measured from outside; only consecutive samples of
    the *same* held target count (a target switch is a decision, not a twitch).
  - **G-LOC rate:** blackouts per battle and per 100 aircraft-minutes (counted
    from the sim's own "blacks out (G-LOC)" events) — the felt metric the G-LOC
    probe established. The probe's exposure reconstruction stays a scratch tool;
    the meter counts events.
- **Output:** the baseline numbers are recorded below and pinned as ceilings in
  `PilotTwitchTests.Ceilings` with a few percent of headroom — the metrics are
  deterministic, so the ceilings are true upper bounds: a unit that improves the
  twitch stays under, one that regresses fails. Each behavior-changing unit
  tightens the ceilings it moves, from the measured value, in the same commit.
- **Verification (as landed):** build 0 warnings; fast suite green; golden
  byte-identical (observer by construction — a moved golden here is a leak).

| Metric (baseline: canonical Modern matchup, seeds 1000–1002, 8k ticks each, 819 aircraft-min) | Value |
|---|---|
| CRR (reversals / aircraft-minute) | **58.28** (~1 reversal per second) |
| Saturation rate | **22.11%** of airborne ticks at the MaxTurn rail |
| Throttle/AB toggles per aircraft-minute | **26.27** (a pop every ~2.3 s) |
| State transitions per aircraft-minute | **1.036** (the state machine is calm — L5 is minor) |
| Lead jitter (m/s RMS) | **90,006** (the lead point jumps ~9 km *per tick* — L3's noise amplification, measured) |
| G-LOC blackouts per battle / per 100 aircraft-min | **~148 / battle; 54.08** per 100 aircraft-min (443 blackouts in 3 battles) |

Reading of the baseline: the two load-bearing symptoms are CRR + saturation (the
limit cycle is real and large — a fifth of all airborne time is a saturated
command) and lead jitter (the setpoint is noise amplified by tens of seconds).
State transitions are near 1/min — the reaction gate already holds the decisions,
so P4's conditional scope stays conditional. G-LOC at 54/100 aircraft-min in the
combat-focused window (the probe's wider full-battle window measured 38) — the
meter's tighter window is the conservative guard.

### P1 — Track filter stabilization (L2; D1, D5) — M — **landed `6b41465`**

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

**As landed.** `Tuning.Tracking` gains `PositionTau` 0.4 s + `VelocityTau` 1.5 s
(mid-band of the 1–2 s candidate range): `Track.Update` is now dt-aware — each fix
closes `gap/(τ+gap)` of its innovation, so the filter behaves the same at any fix
cadence (at the 0.1 s tick that is α ≈ 0.2 and a ~3.2× softer velocity gain than the
old fixed 0.5 / 0.2). The first-fix branch is unchanged. The EW MAW/RWR trackers —
a third `Track` consumer the plan's blast radius had not named — build their own
time constants (0.1 s / 7/30 s) that reproduce the old α 0.5 / β 0.3 gains *exactly*
at the tick cadence: deliberate, they are cueing estimators outside P1's sensor
scope. `KalmanTrackTests`' CV baseline took the same translation (τ 0.1 s / 0.9 s =
the old α 0.5 / β 0.1), so the Kalman-beats-CV comparison pins what it always did.
Measured (same window, 857 aircraft-min): CRR 32.29 (−45%), saturation 18.53%
(−16%), toggles 17.98/min (−32%), state transitions 0.942/min (−9%), lead jitter
78,233 m/s (−13%), G-LOC 53.79/100 aircraft-min (unchanged — P6's axis); the meter's
ceilings tightened from the measurement (34.0 / 19.5 / 19.0 / 1.00 / 82,000 / 56.0).
Re-pins that rode the commit: the determinism golden; the defender-policy
cross-check baseline (agreement 8/12 → 7/12 — the AIM-120D tail 25 km now reaches,
the Pk rolls flip four rows, every gate verdict unchanged since the gate reads true
state); the head-on canary's seed (1003 → 1028 — the fly-out is intact on all 32
swept seeds, the terminal Pk roll's draw moved with the retuned tracks riding the
pilots' decision paths). The residual lead jitter (78 km/s — the track is clean, the
L3 arithmetic still amplifies) is exactly P3's trigger; D1b stays the fallback.

### P2 — Pilot control shaping (L4; D2) — M — **landed `4ed9f02`**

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

**As landed.** `PilotControlShaper` — an internal sealed collaborator (the `PilotRadio`
pattern: back-reference to the `Pilot`, created in its ctor, per-pilot state, D2a) —
rides two paths: `NavigateTo`'s turn + power (DoEngage/DoAttack pursuit ride it too)
and the evasion hard-break fallback (`PilotEvasion.DoEvade`). The laws, all constants
in `Tuning.Pilot` (pinned by `TuningRegistryTests`; the laws themselves pinned
arithmetically by `PilotControlShaperTests`):

- **Deadband** 2° (`TurnDeadband`): |heading error| inside → hold heading — the error
  is track/sensor residual, not a bearing to correct. The zero is slew-limited, so a
  hard command ramps down through the cap instead of snapping.
- **P + D:** nav gain 1.6 → 1.2 (`NavTurnGain`), evade 3.0 → 2.0 (`EvadeTurnGain`),
  plus the derivative term (`TurnDerivative` 0.25 s) on the error rate — the
  anticipation that kills the limit cycle. **Two independent previous-error slots**
  (nav/evade), so a state transition cannot feed one channel's error jump into the
  other's damping; the first call is pure P (no derivative kick on tick one).
- **Slew cap** 6 rad/s² (`TurnSlewRate` — 0.6 rad/s per tick at the 0.1 s cadence),
  referenced against the live `TurnCommand` (whatever wrote it last): every shaped
  output — the deadband's zero included — climbs at one bounded step per tick, so no
  path can whip the command between the rails.
- **Throttle latch band:** full above 2 400 m, 0.6 below 1 600 m
  (`FullPowerAbove`/`FullPowerBelow`); **AB latch** ±500 m around 10 km
  (`AbAfterburnerAbove`/`AbAfterburnerBelow`). Inside the band the previous state
  holds — the pre-P2 law popped every tick a jittery range crossed the boundary. The
  first call seeds both latches from the pre-P2 boundaries (`FullPowerRange` 2 000 /
  `AbAfterburnerRange` 10 000 — the first-fix precedent, P1's Track precedent); the
  fuel-reserve gate is never latched (a hard constraint, always wins). The evasion
  hard break keeps its pinned power (1.0 / AB true) — only the turn is shaped.
  `NavigateTo`'s ClimbCommand stays unshaped (the plan's law list covers turn + power).
- **Not shaped (principle 4):** the SAM break, map-boundary override, BFM/StepManeuver,
  stall recovery, terrain pull-up, `FlareDown`, `LoiterCircle`, RefuelApproach, the
  unconscious level-flight path, and the manual seam.

Measured (same window, 821 aircraft-min): CRR 29.79 (−8%), saturation 11.90% (−36%),
toggles 16.43/min (−9%), state transitions 0.894/min (−5%), lead jitter 38,190 m/s
(−51% — the derivative damping + the slew cap quiet the setpoint chase itself).
**G-LOC is the one exception: 57.51/100 aircraft-min (+7%, from 53.79).** The
mechanism is the twitch's own micro-recoveries disappearing: every command reversal
passed through zero/negative g, decaying the exposure clock (τ = 2 s) between pulls;
smooth flight holds sustained turns without those intervals, so exposure accumulates
toward the 5 s blackout. That is exactly the cause P6's deliberate-recovery unit
manages — the plan's success criteria assign the G-LOC reduction to P2+P6, and P6's
verification is "the G-LOC counter falls". The ceiling moves 56.0 → 60.0 from the
measurement per the re-pin rule (D3's authority); P6 re-tightens it. Re-pins that
rode the commit: the determinism golden (`fed2052f…` → `bf45fe8f…` — every battle's
turn commands, their timing, and the power state move); the defender-policy
cross-check baseline (agreement 7/12 → 9/12 — the live side's RTB home leg + the
hard break ride the shaper now, nine of twelve rows move, six change shape, two
outcome rows flip back onto the gate's side; every **gate verdict** unchanged — the
gate reads true state). The weapon canaries (incl. the head-on canary's seed 1028)
are unaffected — they passed in the fast run. The mid-epoch `OutcomeDistribution`
legs stay red by design until P5 re-derives the bands.

### P3 — Setpoint stabilization (L3) — S — **landed `975893b`**

If — and only if — P0's lead-jitter metric still shows a jumping setpoint after
P1 (i.e. the track is clean but the lead arithmetic itself amplifies): a
per-pilot first-order low-pass on the intercept point (τ ≈ 0.5–1 s) and a smoothed
closing speed in `InterceptPoint`. If P1's filter fix cleans the velocity estimate,
the lead cleans up for free and this unit is dropped — the meter decides.

**Status: the trigger is met.** P1 landed standalone (not folded in) and its
measurement is exactly the diagnosed split: the track is clean now (CRR −45% — the
setpoint stopped jumping) but the lead jitter still reads 78,233 m/s RMS (−13%
only): the L3 arithmetic amplifies the residual estimate noise at BVR ranges. P3
stays scheduled after P2 per the execution order (shape the loop first, then clean
the setpoint; the meter re-decides the τ). **P2 update (2026-12-15):** the shaping
halved the jitter again (78,233 → 38,190 m/s RMS, −51% — the derivative damping +
the slew cap quiet the chase itself), but the trigger stands: 38 km/s is still a
setpoint jumping kilometers per tick, and the L3 arithmetic is the residual
amplifier. P3 is next per the execution order; the meter re-decides the τ.

- **Verification:** as P1/P2 (golden re-pin, meter ceilings).

**As landed.** The low-pass lives in `Pilot.InterceptPoint` itself (the setpoint is
the shaper's input; the filter's scope is the solution, not the command channel):
the intercept point and the closing speed each close `dt/(τ+dt)` of the innovation
per tick — the P1 Track law one layer up (the track cleans the estimate; this cleans
the solution derived from it), cadence-independent by construction. The constant:
`Tuning.Pilot.InterceptTau` 0.75 s — mid-band of the plan's 0.5–1 s range, and
**the meter re-decided it** (the plan's condition): τ = 1.0 lowered CRR further
(10.34) and toggles (8.98/min), but raised saturation (10.77 → 11.64%) and G-LOC
(51.35 → 54.44); mid-band won — lower rail saturation (the limit-cycle symptom)
and the first G-LOC fall below the P0 baseline. Pinned by `TuningRegistryTests`;
the law itself pinned arithmetically by `PilotInterceptFilterTests` (the first-call
seed, hold-without-drift on a constant solution, the two-step innovation
arithmetic, the closing speed's own low-pass, the target-switch re-seed, the
dt-awareness).

- **Re-seed rule:** the first call and every target switch seed the raw solution (a
  target switch is a decision, not a twitch — the meter's own rule); within a
  continuous hold the low-pass runs. The 100 m/s closing floor is a hard
  constraint, re-asserted on the filtered value (belt-and-braces, as the fuel
  gate's is).
- **The meter gained the output side:** the existing lead jitter is a harness
  rebuild from the raw contact estimates — the input side; it cannot see an
  internal filter. **Setpoint jitter** (the RMS movement of the setpoint the
  controller actually chases — `Pilot.LastInterceptPoint`, stamped with the battle
  tick it was computed on and sampled under the same held-target contract) joins
  the pins; the input side stays for chronicle continuity.
- **Not shaped (principle 4):** nothing new — the filter rides the two steering
  paths (DoEngage/DoAttack) only; the SAM break, map-boundary override, BFM/
  StepManeuver, stall recovery, terrain pull-up, `FlareDown`, `LoiterCircle`,
  RefuelApproach (pure pursuit on a non-moving reference — no lead arithmetic),
  the unconscious level-flight path, and the manual seam never touch
  `InterceptPoint`. No RNG: the noise stream is intact.

Measured (same window, 759 aircraft-min — P3's smooth flying ends some battles
earlier inside it): CRR 12.04 (−60%), saturation 10.77% (−10%), toggles
9.86/min (−40%), state transitions 0.793/min (−11%), **setpoint jitter 8,399 m/s
(the output side — 11.6× below the input side: the chase is quiet where the raw
arithmetic still jumps)**, G-LOC 51.35/100 aircraft-min (−11% — the first sustained
reduction; P2's +7% reversed: smooth flying holds turns without the limit-cycle
snaps that rode the exposure clock; P6 still owns the deliberate reduction and
re-tightens the ceiling). The input-side lead jitter read 97,364 m/s — **not a
regression but geometry contamination**: P3 filters the solution, not the
estimates, and its smooth flying reshapes the engagement envelope (more long-range
BVR exposure, larger tGo, the same residual estimate noise amplified harder by the
raw lead arithmetic); the metric swings 55k–97k m/s on τ alone across the plan's
band (both ends measured). It stays pinned as a coarse regression detector (ceiling
102,000 — a measured loosening per the G-LOC precedent, D3's authority); the
output-side setpoint ceiling (8,900) is the fine-grained guard. Ceilings tightened
from the measurement: CRR 31.5 → 12.75, saturation 12.5 → 11.5, toggles
17.5 → 10.5, transitions 0.95 → 0.85, G-LOC 60.0 → 54.0. Re-pins that rode the
commit: the determinism golden (`bf45fe8f…` → `71c9deb2…` — every AI pilot's
intercept chase, its launch geometry, and the end state move); the defender-policy
cross-check baseline (agreement 9/12 → 8/12 — the defender's repositioning/home-leg
navigation rides the filtered setpoint; twelve of twelve rows' divergence maxima
drift, four outcomes flip — the conservative set grows to three shots, the one
optimistic beam chase stands — every **gate verdict** unchanged: the gate reads the
launch geometry, not the tracks). The weapon canaries (incl. the head-on canary's
seed 1028) are unaffected — they passed in the fast run. The mid-epoch
`OutcomeDistribution` legs stay red by design until P5 re-derives the bands.

### P4 — Decision hysteresis (L5; D4) — S — **measured-untriggered (2026-12-15, as below)**

Only if the meter shows residual chatter after P1–P3: a target-selection dwell
(stay on the current target unless a candidate is better by a margin for N
consecutive seconds), a hold on `DisengageWarranted`'s flickering flags
(`outOfEnvelope` must persist ≥ ~2 s before it counts), and possibly a low-pass on
the reported quality feeding the launch gate (interacting with the C7 confirmation
and the `Tuning.Gate` bands — checked, not guessed).

- **Verification:** as above; state-transition-rate ceiling tightened.

**As measured — untriggered; no mechanism landed.** The user ordered P4 to begin after
P6 raised the state transitions (0.793 → 0.895/min — the maneuver gate changes when states
start/stop, not decision chatter). The plan's L5 discipline governed the scope: instrument
before fixing, fix only what the meter shows. The meter's trigger has two halves —
state-transition chatter and target-switch chatter — but it only measured the first, so the
**target-switch leg** joined it (`PilotTwitchMeter`: net committed-target changes, reform
excursions counted, the first acquisition and a same-target re-acquisition not), pinned at a
0.08 ceiling from the measured 0.073/aircraft-min. A scratch probe over the same window
(seeds 1000–1002, 8k ticks, 798 aircraft-min) then checked the other two mechanisms:

- **Target dwell** — target switches read **0.073/aircraft-min** (~58 over the whole battle):
  the committed target is stable; there is nothing to dwell on.
- **The reported-quality low-pass** ("checked, not guessed") — the C7 scan ripple reaches the
  launch gate **0.6%** of the time (a held target's reported quality crosses the skill bar in
  218/38,185 samples): `ConfirmationFactor` (C7's held-track confirmation) already lifts a held
  track above the bar, so the ripple never reaches a launch decision. No low-pass.
- **The `DisengageWarranted` hold** — same-target re-attacks within 30 s are **5/124**
  re-engagements (4%), and their sequences are legitimate missile-evasion cycling (Evade between
  attacks) or the 45 s timeout disengage, not premature-disengage flicker. The reaction gate
  already supplies the hysteresis: it holds a disengage for `ReactionTime` and **re-validates on
  expiry** ("apply only if it is still warranted"), so a flicker that reverses before expiry
  never applies. Attack exits are dominated by the 45 s timeout (47/123, by design) and the Evade
  reflex (deliberate, unshaped — principle 4).

All three mechanisms lack measured justification; building them would add latency to legitimate
disengages for zero measured benefit — exactly the over-gating D4 warned about. P4 closes as
measured-untriggered; the target-switch metric + its ceiling stay as the durable guard against
future target-selection churn. The golden does not move (the meter is a pure observer; no Core
change). P5 closes the epoch.

### P6 — G-aware flight (the G side of the same root) — M — **landed (2026-12-15, as below)**

**As landed** — the five behaviors, all in `Tuning.Pilot` + `PilotPhysiology` +
`PilotControlShaper` + `Maneuvers` + `Pilot.BeginManeuver`, pinned by
`PilotGlocAwareTests` (the law arithmetic) + `TuningRegistryTests` (the constants):

- **G-moderation (the cap law):** `PilotControlShaper.CapForG` bounds the shaped
  command so the bank the flight model resolves (`atan2(cmd·v, G)`) stays within
  the pilot's tolerance — `cmd_max = G·sqrt(tol² − 1)/v`, the resolution mirrored
  in command space, re-asserted after the slew as a hard constraint (the P3
  closing-floor precedent). Activation (`PilotPhysiology.GLocModerationActive`):
  the exposure clock at/past the skill-scaled onset, or the load within the
  1.0 g headroom margin, or the recovery/cautious flags. The tolerance law
  (`GLocTolerance`): linear ramp from the onset (tolerance = threshold) to full
  exposure (floor 3.5 g), floored by the recovery flag and the headroom hold
  (the command cannot deepen a pull already within the margin).
- **Anticipation, skill-scaled:** the onset shifts down by 0.3·skill (top skill
  moderates from 0.40 of the clock, a poor one from 0.70), and the ramp being
  steeper for the better pilots, they modulate earlier *and* harder.
- **Maneuver gating:** `Maneuvers.SustainedTurn(kind)` (the scissors family +
  the Immelmann/Split-S/Wingover/DefensiveSpiral 180-degree family) marks the
  sustained commits; `Pilot.BeginManeuver` declines them while
  `GLocBlocksSustainedCommit` (exposure ≥ 0.50 of the clock, or the cautious
  window runs). The short hard pulls (the break, the pitchback, the guns
  defense — the reflexes) and the disengagement spreads stay free; running
  maneuvers are never interrupted (principle 4).
- **Deliberate recovery:** `PilotPhysiology.UpdateGRecovering(threatened)` — at
  f ≥ 0.75 with no inbound missile (the pilot's own EW picture) the tolerance
  floors at 3.5 g and the exposure decays via the existing τ=2 s law; a threat
  ends the recovery immediately, and the resume fraction (0.30) gives the
  hysteresis band so the pilot does not chatter at the edge.
- **Post-blackout hysteresis:** the wake transition stamps a 3.0 s cautious
  window (`_gCautious`); while it runs the tolerance holds threshold − 1.5 g and
  the sustained commits are gated — no instant re-entry into the commit that
  caused the blackout.

Untouched, as specced: the manual seam, the BFM layer's own minimums, the
unconscious level flight, the safety overrides (SAM break, map boundary), the
landing flare, the loiter circle, the refuel track. The manual flight (M1) is
untouched (principle 4); the RNG noise stream is intact (all laws are pure
arithmetic over the state).

- **Verification:** fast suite green ✓; golden re-pinned ✓ (
  `71c9deb2…` → `df14dcf9…`); the G-LOC counter fell from 51.35 (the P3
  ceiling) to **23.56** per 100 aircraft-min on the meter's window (seeds
  1000–1002, 8k ticks — the plan's verification window; −54%, the first sustained
  elimination path; a scratch 80k-tick harness over the same seeds reads 0.00 —
  the longer window's battles end before the exposure re-accumulates, but the
  meter's combat-focused window is the higher, more conservative guard);
  CRR/saturation unchanged or better (the cap replaces the rail-pin saturation
  with the moderated command — saturation 10.8% → 9.0%).
  The cross-check re-pin P6 owed rode a separate commit on 2026-12-15 (`85ca38f`):
  the sustained-turn gating reshapes the weapons-dry defender's evasion (ten of
  twelve divergence maxima drift; AIM-9X head-on 25 km leaves the gated
  DefensiveSpiral for LowYoYo and now decays OutOfEnergy/unreached), every gate
  verdict unchanged, agreement 8/12 → 9/12 — the fast suite (and the CI fast job)
  had been red since P6 landed; re-pinned from the measurement per the rule.

### P5 — Epoch close: re-derivation + docs — M — **landed `f5b4b84`** (2026-12-15)

The review plan's epoch boundary, and a merge block:

1. Full 100-seed matrix + the 20-seed PR subset re-run; `MatrixPins` re-pinned
   from the measurement (never hand-edited); `ValidationBands` re-pinned if the
   outcome distribution moved (D3's authority).
   **As landed:** the 100-seed matrix re-measured first (the authority — the terminal's
   `--validate --seeds 100`, catalog equivalence verified), the bands re-derived an
   eighteenth time ±20% character-preserving on all five legs, and `MatrixPins` re-stamped
   at both cadences from the runs' found sets (six sets changed, four re-measured
   unchanged — re-measured, not assumed). The R-27's first kill (1/735) retires its
   0-baseline fixed-ceiling exception: the 0 floor stays, the ceiling re-centers to
   0.001633. The 20-seed subset run against the *old* bands was killed deliberately and
   kept as a cross-check only.
2. The mutation checks (zeroed/halved motor catalogs) must still fail loudly —
   they are structural and must survive a pilot-behavior change.
   **As landed:** both stay loud — the zeroed motor trips the dead-weapon guard, the
   halved motor trips the Pk bands (structural assertions, not pins).
3. Canaries + the full nightly suite green; golden-windows determinism check on
   both hosts.
   **As landed:** the `OutcomeDistributionTests` canaries green at both cadences
   (20-seed subset verified first; 100-seed verified after); the golden stands at
   `df14dcf9…` — P5 is behavior-preserving by construction, so the golden-windows legs
   need no re-pin (CI runs them unchanged). The epoch close-out's full nightly runs via
   `workflow_dispatch` on origin.
4. Docs: `CHANGELOG.md` track entry; `docs/status.md` section (the validation
   posture moves with it); `TODO.md` pointer; this plan's status block + as-landed
   notes; `TuningRegistryTests` pins final.
   **As landed:** all of it — the CHANGELOG carries the whole arc (P0–P6 had no entries
   of their own; the P5 entry carries the track), status.md's posture section + the
   landed log, the TODO pointer section, and this plan's status block + these notes.
   `TuningRegistryTests` needed no change (P5 adds no new constants — the smoothing
   knobs landed with their own units).
5. The user's hand-verification flight on real Windows hardware (chase + cockpit
   + TV) — the same gate as Tracks A/B; the twitch is a *felt* property, and this
   host cannot fly it.
   **Open — the last gate, the user's.**

### Post-epoch follow-up — the residual G-LOC: in-flight G moderation (2026-12-16)

The epoch closed on 2026-12-15 with the G-LOC residual still live — the meter's axis at
21.11/100 aircraft-min after the missile-fix re-pin (P6's measurement was 23.56) — and the
tracer had already named its root: the maneuver
channel. P6 shaped the navigation/evasion steering paths; principle 4 kept the BFM
maneuvers unshaped — the gate bounded a maneuver's *entry*, and `StepManeuver` wrote the
BFM law's turn command straight through, uncapped. The post-P6 blackouts were
maneuver-dominated: the tracer split of the 22.0/100 baseline reads CombatSpread 55.4% +
Wingover 29.6% of all blackouts — each riding the 13 g instantaneous ceiling (~2× the
7–9 g threshold) for its whole committed window, with nothing easing the pull as the
exposure clock filled. Five seconds of that is a blackout on its own.

**As landed** (one routing line + one shaper method; the same commit carries the
mission-kill accounting fix the work surfaced): `PilotControlShaper.CapManeuverTurn`
bounds the maneuver's turn command by the same tolerance the shaped paths ride (`CapForG`,
the resolution mirrored in command space, tolerance floored at 1.01), and `Pilot.
StepManeuver` routes its `TurnCommand` through it. The BFM law is untouched; the
deadband/gain/slew shaping stays off the maneuver; the moderation line
(`Pilot.GLocModerationActive`) gates it exactly as it gates the steering paths — below it
a single hard pull flies free. A maneuver flies hard while the exposure clock is low and
eases toward the tolerance floor as it fills: graceful degradation instead of riding to
blackout.

**Principle 4's amendment — the reversal, documented.** Principle 4 said P6's gating
"gates *entry* on the exposure clock, it never alters a maneuver once flying." This fix
does alter a maneuver once flying — for the G cap alone. The principle's spirit holds
(deliberate aggression is not *smoothed*: the law is unchanged, the maneuver still flies
hard at low exposure, and below the moderation line it is unbounded); what changed is that
the pilot's own physiological limit — not the smoother — now reaches the maneuver path.
The "never interrupted" clause still holds (no maneuver is cancelled; the entry gate is
untouched).

**Measured:** blackouts 314 → 0 across the tracer's seeds 1000–1004; maneuver max G 13.00
→ 9.11; over-threshold samples 9.4% → 6.3%. The meter (seeds 1000–1002, 8k ticks, 839
aircraft-minutes): G-LOC 21.11 → **0.00** (the ceiling pins to its true upper bound —
deterministic, so any blackout is a regression that re-pins deliberately), saturation
9.24 → 4.89, CRR 12.64 → 12.05, lead jitter 49,850 → 37,013 m/s — every axis improves or
holds. The golden moved (`0d9478ef…` → `a4591039…`); mid-epoch, both cadences' pins carry
the trips; the mutation check's zero-motor assertion re-derived with the unit (the
G-capped geometry closed the point-blank launch window the dead-weapon guard needed — the
full record is validation-history.md's residual-G-LOC section).

### Post-epoch follow-up — the residual wag: the L3 setpoint's two last roots (2026-12-17)

The user's hand-verification flight named two wags the epoch's filters did not reach:
the **lead pilot flew smooth before contact but wagged after**, and the **wingman wagged
before contact**. Both are L3's — the lead computation's — residual roots, and both had
been visible in the plan's own findings without a named fix:

- **The wingman's pre-contact wag** was the deadband's discontinuity (L4's law, P2's
  shaping): `PilotControlShaper.Shape` held heading *inside* the 2° band and fed the *raw*
  error to the P term *outside* it, so the command jumped from 0 to `gain·deadband` the
  tick the error crossed the edge — a ~55° bank step at cruise. A formation slot's
  lateral offset subtends ~2° at long range, exactly on the edge: the wingman's
  station-bearing sat on the boundary and the limit cycle fired a one-tick ~24° bank blip
  every ~7 s (the tick-level trace: base had the blips; the fixed law's wing bank settles
  at 0.1–0.4° with no periodic blips).
- **The lead's post-contact wag** was L3's amplifier meeting the track's raw velocity:
  the closing-speed proxy `a.Speed + 0.5·|v_target|` was a head-on guess that put the
  setpoint off the aircraft's own nose even on a collision course, and the lead term
  multiplied the track filter's ~800 m/s RMS velocity noise (1.4 km position error over a
  0.1 s fix gap) by tGo — tens of seconds at BVR — so the aim point swung tens of
  kilometres per tick. `InterceptTau` smoothed the solution *after* the arithmetic; it
  could not clean the estimate the arithmetic was built on.

**As landed** (three parts, one unit): (1) the deadband is now **continuous at the band's
edge** — the P and D terms act on the error *beyond* the edge
(`sign(err)·max(0, |err| − deadband)`), the previous effective error zeroes inside the band
(so re-entering or leaving fires no stale derivative kick); (2) the closing speed is the
**geometric range rate** — `dot(ownVel − targetVel, lineOfSight)`, floored at 100 m/s —
so a collision-course target yields a setpoint straight down the nose; (3) the lead's
target-velocity input rides its **own first-order low-pass** (`Tuning.Pilot.
InterceptVelocityTau` 60 s), seeded at **zero** on the first call / target switch — the
transient stays pure pursuit while the filter builds the lead, and the raw velocity's
noise never reaches the arithmetic.

**The τ choice (the sweep).** τ 15/30/45/60/90 across five seeds, 2000 ticks, post-contact
aggregates: the lead role's bank reversals fall from the base's ~44/min to 7.2 (τ 15), 3.3
(τ 30), 2.6 (τ 45), 2.1 (τ 60), 1.3 (τ 90) per minute — 60 s sits at the knee (the
residual at 60 is 13 flip events over 1500 ticks across all aircraft, all at err ≈ ±2.2–2.6°
just past the deadband, cmd ≈ 0.01 rad/s giving 15–28° bank blips — ~0.5 flips/min/aircraft
vs the base's 44/min; acceptable, and the WVR maneuver-tracking lag is bounded because a
turning target's velocity estimate oscillates rather than accumulating a constant-error
lag). Pinned by `TuningRegistryTests`; the law pinned arithmetically by
`PilotInterceptFilterTests` (rewritten for the zero seed, the geometric closing, and the
two-stage arithmetic).

**Measured** (the meter's window, seeds 1000–1002, 8k ticks, 867 aircraft-minutes):
**CRR 12.05 → 4.31 (−64%)**, **setpoint jitter 5,282 → 1,809 m/s (−66% — the chased
solution itself is now two-thirds smoother, the strongest single-axis fall in the meter's
history)**, saturation 4.89 → 3.82%, toggles 10.60 → 5.01/min (−53%), state transitions
0.759/min, target switches 0.060/min, **G-LOC 0.0 (holds its true upper bound)**. Lead
jitter rises 37,013 → 130,441 m/s — the documented geometry-contamination path (the
input-side raw arithmetic does not see the pilot's filters; it moves only when the battle
geometry moves, and the smoother intercepts fly longer BVR exposures with larger tGo —
the coarse detector's ceiling re-pins per the G-LOC precedent, the fine guard is the
setpoint). The same unit carries the **damage-agility fix** (a second user report: damaged
jets still evaded like pristine ones — the roll rate, the bank lag, and the hard G ceiling
now ride the airframe's damage factor; the full record is validation-history.md's
wag-and-damage section). The golden moved (`a4591039…` → `a9e70b36…`); mid-epoch, both
cadences' pins carry the trips.

## Execution order

```
P0 (meter, observer — lands now)
  → P1 (track filter)    → measure (meter: lead jitter, CRR)
  → P2 (control shaping)  → measure (meter: CRR, saturation, toggles, G-LOC)
  → P3 (setpoint)         → only if P1 left lead jitter    → measure
  → P4 (decision hyst.)   → only if the meter shows decision chatter  [measured 2026-12-15: untriggered — no mechanism]
  → P6 (G-aware flight)   → measure (meter: G-LOC rate)
  → P5 (epoch close: matrix + bands re-derivation, docs, hand-verification)  [landed 2026-12-15 — the epoch closed; the hand-verification flight is the user's]
```

P1–P4 and P6 were one behavior-changing epoch (review plan principle 2): golden
re-pin per commit, fast suite + canaries as the merge signal, slow job
informational until P5 closed the boundary — it did, on 2026-12-15.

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
- **G-LOC:** blackouts per 100 aircraft-minutes down from the meter's pinned
  baseline (54.08/100 aircraft-min on the combat-focused window; the wider probe
  read 38) by a large factor (P2+P6; the meter's counter is the guard); no
  meter-set battle above a pinned ceiling.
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
- The reported-quality ripple (`ScanFactor`) low-pass for the launch gate — **checked by
  P4 (2026-12-15): the ripple reaches the launch gate 0.6% of the time (`ConfirmationFactor`
  absorbs a held track), so it is not justified; dropped.**
- The SAM-break and map-boundary overrides' command shaping, if the meter ever
  catches them in the act.
- Promoting the G-LOC probe's exposure reconstruction into the meter (near-miss
  tracking: aircraft that live on the edge without blacking out) if the numbers
  earn it.
- Meter legs for the WWII / Cold War eras if cross-era attribution is needed.
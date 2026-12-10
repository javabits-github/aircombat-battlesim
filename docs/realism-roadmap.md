# AirCombat realism roadmap — tier plans

Status: **Tiers 1–3 complete** (2026-12-03, tree `8213700`; 942 tests green, 0 build
warnings). The completed tier plans are kept below for the record. **Tier 4
(combat-model calibration) is the active plan**, derived from the 2026-12-03 review
(`docs/review-2026-12-03.md`).

The tiers are deliberately sequenced: **Tier 1 makes the existing model self-consistent
and cheaply more honest; Tier 2 replaces the approximations that cap realism; Tier 3 adds
depth and the validation loop that tells you whether realism actually improved; Tier 4
turns that loop into a validator and closes the combat-model gaps it exposed.**

Guiding rule for every task: the sim stays deterministic, synchronous, dependency-free
in Core, and honest-sensing (no god view). Every task lands with tests, a CHANGELOG
entry, and doc updates where behaviour changes.

---

## Tier 1 — stop the visible wrongness (≈1–2 weeks)

**Goal:** no physically absurd numbers, no dead WIP, no unrepresentable BVR, and a
build/test baseline that Tier 2 can trust. Everything here is small, local, and
independently shippable.

### T1.1 — Fix the map / weapon scale mismatch — ✅ DONE (2026-11-27, modern 400×400 per user decision)

**Problem:** `Era.Modern` is 40×40 km (`BattleArea.SizeForEra`), while the AIM-120D
has `launchRange 90 km`, `maxRange 150 km`, and the F-22 radar is 200 km. Missiles
that leave the box are deleted (`WeaponsSystem.StepMissiles`), so the long-range
weapons are unusable and BVR is fought in a phone booth.

**Changes**
- `src/AirCombat.Core/BattleArea.cs`: enlarge `SizeForEra` — Modern ~200×200 km
  (or 160×160), ColdWar ~60×60 km, WWII ~20×20 km. Keep the airfields at 10%/90%.
- Verify `MapLoader.ForEra` and `MapFile` terrain resolution: a 200 km map on the
  current grid may need a larger grid or an explicit "coarse terrain" note.
- `src/AirCombat.Core/Scenario.cs`: `WithArea`/`EraBattle` already scale placements
  proportionally; confirm the modern `centerAltitude`/start geometry still makes
  sense (merge may take longer).
- Terminal/web renderers: check the isometric fit at 5× the extent. The web already
  has zoom/pan; the terminal may need a view-scale command or an automatic fit.
- Add a `ScenarioValidation` helper (or a test) that asserts for each era:
  `max(missile.LaunchRange) <= area.Width * 0.6` and `max(radarRange) <= area.Width`.
- Update `docs/architecture.md`, `README`, `AGENTS.md` size numbers.

**Acceptance**
- A modern battle can employ an AIM-120D at 90 km without the missile leaving the map.
- Full-battle tests still produce kills; slow tests still pass within their tick caps.
- New test: `Modern_Map_Fits_Its_Weapons` (data-driven over the catalog).

**Risk:** bigger map → longer time-to-merge and slower tests. Mitigate by starting
squadrons closer (the scenario already scales) and keeping the 80k-tick cap.

---

### T1.2 — Fix missile turn-rate units and values — ✅ DONE (2026-11-27)

**Problem:** `MissileType.TurnRate` is documented and used as rad/s, with values
8–28. At 850 m/s, 22 rad/s is ~1,900 g; the code comment even says so. Guidance
authority is effectively infinite, so kinematic evasion almost never works.

The values 8–28 look like **g**, not rad/s — treat them that way.

**Changes**
- `src/AirCombat.Core/Weapons/Missile.cs`: rename the concept to `MaxTurnG`
  (keep a `TurnRate` alias in the JSON loader for backward compatibility). Update
  the XML docs and the four built-ins.
- `src/AirCombat.Core/Weapons/MissileTypeLoader.cs`: accept `maxTurnG` and
  `turnRate`; convert legacy `turnRate` as g.
- `src/AirCombat.Core/Weapons/WeaponsSystem.Steer`: compute
  `maxOmega = MaxTurnG * G / max(1, m.Speed)`; clamp `t = min(1, maxOmega*dt/angle)`.
  `LoadFactor` is then the achieved g (≤ `MaxTurnG`), and the existing energy bleed
  uses it.
- Migrate `data/missiles/*.json` (24 files) to `maxTurnG` with plausible values:
  early IR/SARH 10–20 g, modern IR 40–60 g, modern ARH 30–40 g, SAM 20–30 g.
- `data/missiles` doc example in `MissileTypeLoader` updated.

**Acceptance**
- Test: implied turn rate at design speed is within the physical band
  (`MaxTurnG ± 5%`), and never exceeds ~60 g.
- Test: a hard-turning target at 6–7 g defeats a 15 g missile more often than a 50 g one.
- Battle outcomes shift (expected); smoke tests assert kills, not exact scores.

**Risk:** lethality drops sharply until Tier 2 rebalances Pk. That is the point:
today's lethality is a dice roll, not kinematics.

---

### T1.3 — Correct the data errors and add a plausibility gate — ✅ DONE (2026-11-27)

**Problem:** several airframes are off by large factors, and props use the jet model.
Verified examples: MiG-15bis 55 kN / 480 m/s (real ~26.5 kN / ~Mach 0.92), F-86F
60 kN / 500 m/s (real ~26 kN / ~Mach 0.95), WWII top speeds 30–55% high (Zero 230 vs
~148 m/s, Spitfire 230 vs ~182, P-51D 250 vs ~195).

**Changes**
- `data/aircraft/mig15.json`, `f86f.json`: correct thrust and `maxSpeed`.
- WWII files: correct `maxSpeed` to realistic values. Leave thrust for Tier 2's prop
  model, but add a `propeller` flag now so the model can branch later.
- Add `tests/AirCombat.Core.Tests/AircraftDataTests.cs`: a table of reference values
  (top speed, T/W, wing loading) with tolerance bands (±15% speed, ±20% T/W), and an
  explicit exemption list for fictional types (`Fencer`).
- Add a loader-level sanity check: reject non-positive mass/area/thrust/speed, and
  warn on `stallSpeed >= maxSpeed` or `maxAltitude <= 0`.

**Acceptance**
- The plausibility test passes for all non-exempt airframes.
- Cold-war and WWII battles no longer invert the era (a MiG-15 does not out-accelerate
  an F-16).

**Risk:** correcting data changes every era's balance. Do it before Tier 2 calibration
so you calibrate against correct airframes.

---

### T1.4 — Finish (or revert) the reaction-time gate — ✅ DONE (2026-11-27)

**Outcome:** implemented in `f145f6b` ("Add skill-scaled 1-3 s reaction delay to
edge-triggered pilot decisions"), reviewed, and finished with the review's follow-ups
(suite 545 → 554; warning-free; full suite green).

- The gate holds only edge-triggered discrete decisions (`Evade`, `SamBreak`, `Rtb`,
  `EnterAttack`, `Disengage`, generic resume, maneuver starts). Continuous safety
  (terrain/stall/altitude/map-boundary) and navigation are never gated.
- `ReactionTime = clamp(3 − 2·skill, 1, 3)` is derived in `Scenario.Build` (no RNG);
  defaults to 0 for directly-constructed pilots.
- **Per-kind scaling** (the review's main realism fix): `Evade` uses 25% of
  `ReactionTime` (0.25–0.75 s), `SamBreak` 35% (0.35–1.05 s), everything else the full
  value. A 1–3 s reaction to an inbound missile is 250–750 m of fly-out at 250 m/s
  closure — physically implausible and would fight T2.2's lethality calibration.
- On expiry the decision is re-validated (a dead missile / a silent RWR drops it) and
  applied; a pending decision is replaced only by a more urgent one (evade > SAM break >
  RTB > attack/disengage > resume > maneuver). `OnNewOrder` clears the gate.
- `Revalidate` for a resume transition requires `State == d.FromState && State != d.ToState`.
- The old `_reaction` launch cooldown was renamed `_launchCooldown` to stop it being
  confused with `_reactionGate`.
- Tests (4 → 8 in `PilotTests`): the reflex-vs-tactical timing, a destroyed missile and a
  quiet RWR during the window, the radio call on the applied evade, a positive SAM break
  at the reflex delay, terrain safety ungated at `ReactionTime = 3`, evade preempting a
  pending RTB, and a gated combat spread starting after the full delay.

**Carried forward:** T2.1's launch-envelope/pilot tactics must respect the short evade
reflex (a shot taken inside ~1 s of fly-out leaves no time to react), and T3.1's skill
model should keep the reflex/tactical split rather than scaling a single number.

---

### T1.5 — Gate launches on track quality — ✅ DONE (2026-11-27)

**Problem:** `Contact.Quality` is computed but barely used. A coasted, stale, or
jammed track can still produce a launch.

**Changes**
- Add `Contact.IsCoasted` (set in `SensorSystem.CoastTracks`) or derive it from
  `Quality`.
- `WeaponsSystem.TryLaunchMissile` and `Pilot`'s `InEnvelope`: require
  `Quality >= 0.45` and a non-coasted source, or a fresh IR/visual lock.
- Expose the threshold as a pilot/skill parameter (better pilots shoot on worse tracks).

**Acceptance**
- Test: a coasted/low-quality contact does not launch; a fresh radar contact does.
- Test: a high-skill pilot launches on a lower-quality track than a low-skill one.

---

### Tier 1 exit criteria

- `dotnet build` is warning-free; the WIP is committed or reverted.
- `dotnet test --filter "Category!=Slow"` is green and still fast (<30 s).
- Full suite green; the modern map fits its weapons; missile turn rates are physical.
- Docs and `CHANGELOG.md` updated for each change.

---

## Tier 2 — the realism core (≈6–10 weeks)

**Goal:** replace the constants-and-dice approximations that cap realism: missile
energy, lethality, radar geometry, IRST/emission control, and a closed-loop BFM.
This is where the sim stops being a plausible game and starts being a model.

**Dependency order:** T2.1 → T2.2 (calibrate lethality on real kinematics);
T2.3 → T2.4 (aspect RCS enables IRST/emission tactics); T2.5 can run in parallel but
benefits from T2.2.

### T2.1 — Missile energy model (the highest-leverage task) — ✅ DONE (2026-11-28)

**Problem:** missiles have no boost/sustain/coast, no drag, no mass, and `MaxRange` is
a timer. Speed is reset to the design value every tick.

**Changes**
- Extend `MissileType` (and the JSON schema) with:
  `LaunchMass`, `PropellantMass`, `BoostThrust`, `BoostTime`, `SustainThrust`,
  `SustainTime`, `ReferenceArea`, `Cd0`, `ClMax`, `MaxTurnG`, `LoftAngle`.
- New `MissileKinematics` (pure, static, testable) or a rewrite of `Steer`:
  integrate mass flow, thrust, drag (`q·S·Cd0`, with a Mach factor), gravity, and
  available aero g (`q·S·ClMax/m`). Clamp turn to `min(MaxTurnG, aeroG)`.
- Replace the `Travelled > MaxRange` timer with a physical end condition:
  propellant exhausted **and** speed below a floor (or time-of-flight cap).
- Compute `Rmax`/`Rne` from launch altitude, speed, and target aspect (a small
  precomputed table or an on-the-fly energy estimate). Gate `TryLaunchMissile` on
  that instead of the scalar `LaunchRange` (keep `LaunchRange` as a hard cap).
- Add loft: fly a climb profile during boost for long shots.
- `Pilot`: crank after launch, turn away at pitbull, respect the F-pole.
- Respect the T1.4 evade reflex: the pilot breaks 0.25–0.75 s after the missile-approach
  warning, so a shot whose fly-out is under ~1 s is effectively unavoidable. Model that
  honestly in the envelope (time-to-impact vs reaction + turn) instead of retuning the
  reflex to make shots survivable.

**Acceptance**
- Speed decays after burnout; a lofted long shot out-ranges a direct one.
- A tail-chase at `Rmax` misses; a hot shot at the same range hits.
- `Rmax` decreases with target altitude and increases with launch speed.
- Determinism preserved (pure functions + existing RNG only).

**Risk:** this is the largest single change; split into (a) kinematics, (b) launch
envelope, (c) loft/pilot tactics, (d) data + calibration.

---

### T2.2 — Miss-distance lethality instead of a Pk coin flip — ✅ DONE (2026-11-29)

**Problem:** terminal Pk is `Type.Pk × EvasionFactor × weather`, and
`EvasionFactor` returns 1.0 for every radar missile. Geometry and energy do not
affect the kill.

**Changes**
- At the swept fuse, compute the closest-approach distance (the code already computes
  `fuseDist`). Derive `Pk` from miss distance and a lethal radius:
  `Pk = LethalRadius² / (LethalRadius² + missDistance²)`, scaled by a warhead/fragility
  factor and (for IR) a rear-hemisphere factor.
- Delete or demote `EvasionFactor`; evasion now acts through kinematics (T2.1) and
  track quality (T1.5).
- Make chaff/flare decoy probability a function of angle-off, range, and aspect, not a
  flat `0.30 + 0.45·skill` roll.
- Calibrate `Pk` bands: e.g. AIM-120D vs a non-maneuvering target 0.7–0.9, vs a
  hard-maneuvering/notching target 0.2–0.4; AIM-9X rear-aspect 0.6–0.8.

**Acceptance**
- Pk is monotonic in miss distance and in target g.
- A 0 m miss is a near-certain kill; a 25 m miss with a 15 m lethal radius is a miss.
- A notching target produces larger miss distances (once T2.3 lands).

---

### T2.3 — Aspect-dependent RCS + Doppler notch / look-down clutter — ✅ DONE (2026-11-29)

**Problem:** RCS is one scalar, and radar detection is a range bubble with no
Doppler/notch or look-down effect. This removes the main driver of BVR geometry.

**Changes**
- `AircraftModel`: replace/augment `Rcs` with `RcsFront`, `RcsSide`, `RcsRear`
  (scalar fallback for old data). Fill modern types from public approximations.
- `SensorSystem`: compute the observer→target aspect, interpolate RCS, and apply
  `range × RCS^0.25` as today.
- Add a Doppler notch: if the target's radial velocity relative to the observer is
  within ±notch (e.g. 30–60 m/s) **and** the target is below the observer (look-down),
  multiply detection range by a small factor (e.g. 0.15–0.3). Add a low-altitude
  clutter term.
- `GroundSensorSystem`: keep the radar horizon, add the same notch for consistency.

**Acceptance**
- A beam-on target is detected later than a hot target of the same RCS.
- A notching target escapes a look-down radar at a range where a hot target is seen.
- Stealth front-aspect detection is much shorter than side-aspect.
- Existing sensor tests updated with the new geometry.

---

### T2.4 — IRST and emission control — ✅ DONE (2026-11-29)

**Problem:** radar is always on; there is no IRST, so stealth is only a range
multiplier and "silent" tactics do not exist.

**Changes**
- Add `SensorType.InfraredSearch` (IRST): range depends on target aspect (rear hot),
  altitude, and cloud/weather; **no RCS dependence**; does not trigger RWR.
- Add `RadarOn`/emission state to `Aircraft` (or a pilot flag). When off: no radar
  contacts, no RWR alert from this aircraft, datalink still works.
- AI emission discipline: stealth types run silent until launch; non-stealth types
  radiate. RWR only alerts on emitters.
- `ElectronicWarfareSuite`: RWR checks the emitter's radar state; jammer logic respects
  emission control.

**Acceptance**
- An F-22 with radar off does not appear on an enemy RWR, but IRST can still detect it
  at range.
- Turning the radar on produces an RWR alert on the enemy.
- A silent intercept still receives datalink tracks.

---

### T2.5 — Closed-loop BFM (replace open-loop maneuver profiles) — ✅ DONE (2026-11-30)

**Problem:** the 24 maneuvers are fixed timed command profiles. They do not close the
loop on angle-off, range, closure, or specific energy, so "high yo-yo" fires
regardless of whether it is the right move.

**Changes**
- Add a `BfmController` that computes desired turn/climb from:
  angle-off, range, closure rate, aspect, and specific energy (Ps).
- Implement pursuit/lead/lag, high/low yo-yo triggers (too fast + too close → high
  yo-yo; too slow + too far → low yo-yo), scissors as an energy/angle trade, and
  guns tracking with lead.
- Add corner speed and energy-managed turn (sustained vs instantaneous).
- Keep `ManeuverKind` as a label for events/TacView, but drive commands from the
  controller. Retire or parameterize the fixed-duration profiles.

**Acceptance**
- A faster fighter with an angles advantage converts to a gun solution; a slower
  fighter with an energy advantage extends and re-engages.
- Scissors emerges from geometry, not a script.
- No maneuver fires when its trigger condition is false.

**Risk:** the biggest AI change; split into (a) geometry/energy state, (b) pursuit
controllers, (c) maneuver triggers, (d) regression battles.

---

### Tier 2 exit criteria — ✅ ACCEPTED (2026-11-30, `docs/tier2-exit-verification.md`)

- BVR outcomes correlate with launch geometry and energy, not just who shot first.
  ✅ 1v1 matrix (4 aspects × 3 energies × 6 seeds): energy asymmetry kills in every
  geometry; the aspect decides who benefits (faster side wins head-on/quarter, loses tail).
- Evasion, notching, chaff, and IRST all change the outcome through the model.
  ✅ Paired A/B: evasion flips the winner; chaff makes kills appear (0/8 → 2/8);
  flares halve the kill rate; notch flips the winner; IRST real-but-modest (documented).
- A canonical BVR engagement produces a plausible kill-ratio band across seeds.
  ✅ 30 seeds: Blue/Red kill ratio 1.5–7 (mean 3.9); roster-driven, both sides
  launch comparably.
- Full suite green; determinism hash unchanged across runs; performance still within
  the existing benchmark.
  ✅ 713/713 incl. 7 Slow canaries; cross-process TacView/events hashes identical;
  100-aircraft benchmark ≈ 6–7 ms/tick vs 15 ms budget.

---

## Tier 3 — depth and validation (ongoing)

**Goal:** add the texture that makes the sim feel alive, and build the loop that
proves realism improved instead of merely changed.

### T3.1 — Pilot limits and skill — ✅ DONE (2026-11-30)

- G-LOC/blackout above sustained 7–9 g (loss of control for a few seconds).
- Situational-awareness decay under high workload; the reaction gate (T1.4) already
  splits a trained reflex (25–35% of `ReactionTime` for missile/SAM breaks) from
  deliberate tactical latency — extend that per-kind model rather than scaling one number.
- Skill affects track quality, shot discipline, and reaction variance.
- Tests: a pilot held at 9 g blacks out; a low-skill pilot shoots on a poor track.

### T3.2 — EW depth — ✅ DONE (2026-12-01)

- Emission control from T2.4 extended to jammer scheduling.
- Burn-through range, home-on-jam, ARM/SEAD.
- Datalink latency and quality loss with range; degraded picture under jamming.
- Tests: burn-through at the predicted range; an ARM homes on a radiating SAM.

### T3.3 — Spatial weather — ✅ DONE (2026-12-02)

- A coarse 2D cloud/precip grid advected by wind, deterministic.
- Affects visual/IR/IRST range and contrails; cloud cover changes the BVR timeline.
- Tests: a cloud bank hides a target from visual/IR; advection is deterministic.

### T3.4 — Engineering hardening — ✅ DONE (2026-12-02)

- Make `DataLink`'s merge order explicit (sort by target id) so determinism does not
  rest on `Dictionary` enumeration.
- Cross-platform golden-hash determinism test in CI (Windows + Linux).
- Performance benchmark: 100 aircraft × 10k ticks under a budget.
- Outcome-distribution tests: 100 seeds per canonical matchup, assert kill ratio in a
  band.
- Fuzz the JSON loaders (missing/negative/huge fields).
- Remove the CI PAT URL rewrite for public repos; fix the ICU issue instead of
  masking it with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT`.

### T3.5 — Validation harness — ✅ DONE (2026-12-03)

- Define canonical engagements: F-16 vs MiG-29 BVR, Spitfire vs Bf 109, F-22 vs Su-35.
- Compare outcome distributions (Pk, exchange ratio, time-to-kill) to published or
  historical bands; record the bands in `docs/`.
- Add a `--validate` mode or a test category that runs the matrix and reports deltas.
- Use TacView exports for eyeball checks of geometry and energy.

---

## Tier 4 — combat-model calibration (≈4–7 weeks)

**Goal:** close the gap between "the system is right" and "the combat is right." The
2026-12-03 review (`docs/review-2026-12-03.md`) found three structural problems: IR
missiles never kill, BVR Pk is ~1–3%, and the validation bands were fitted to the
measured output rather than to reality. T4.1 makes the launch gate honest and the harness
a validator; T4.2 fixes era-appropriate flight and guns; T4.3 deepens the missile
guidance and engagement model.

**Dependency order:** T4.1 → T4.2 (the harness must be a validator before any era is
re-tuned) → T4.3 (PN and mass depletion change the flyout the gate integrates).

### T4.1 — Gate/flyout unification and a validating harness (the highest-leverage task) — ✅ DONE (a 2026-12-03, b 2026-12-05, c 2026-12-06, d 2026-12-04, e 2026-12-06, f 2026-12-04)


**Problem:** `Pilot.InEnvelope` computes a no-escape range from the target's *radial*
velocity only, then integrates a simplified model (`MissileKinematics.NoEscapeRange`)
that holds launch-altitude density and launch mass for the whole flight. The missile then
flies a different model (`WeaponsSystem.Steer` + `StepSpeed`), so the gate blesses shots
that expire. Measured (10 seeds): AIM-9X 0/81 and R-73 0/125 kills in F16vMig29; at
100 seeds, 832 and 1245 shots, zero kills. AIM-120D Pk 0.010–0.025. The harness cannot
catch it: `ValidationBands` skips any weapon with fewer than 3 kills, and the bands are
measured-baseline headroom.

**Changes**
- (a) **Flyout fidelity** — ✅ DONE (2026-12-03). `MissileKinematics`: burn propellant
  mass through the flight (so `Drag`/`AeroG` use the current mass, not the launch mass),
  and integrate range/no-escape in steps that read `FlightModel.AirDensity(z)` at the
  current altitude instead of the launch altitude. Bundled into the unit: the L2 launch
  model (energy-model missiles inherit the launcher's airspeed; legacy constant-speed
  missiles fly at their design max), the real wave-drag shape, the 0.25·max-range loft
  threshold, and the Steer S2 guidance. Measured effect: the IR missiles kill for the
  first time, the AIM-120D Pk rises (0.010→0.0126 in F16vMig29), and the kill-ratio
  edges shrink as the defenders fight back with faithful missiles (see
  `docs/validation.md`).
- (b) **Beam/notch-aware no-escape + SARH illumination** — ✅ DONE (2026-12-05).
  `MissileKinematics.NoEscapeRange` is now a two-body model: the target flies straight
  through the evade reflex (T1.4), then runs the live `DoEvade` profile — a break to the
  beam with a shallow dive when it can out-turn the missile, or (the F-pole check) a turn
  **cold directly away from the missile**, a full-rate dive and the afterburner. The
  missile flies the *same* `Steer` + `StepSpeed` model from the live initial state, with
  the swept proximity fuze and a terrain kill, so the gate and the fly-out agree. Memoized
  per (type, geometry class) on the canonical inputs, with an 8-point scan + 3 bisections.
  The unit also closed the SARH illumination gap the corrected gate exposed:
  `WeaponsSystem.MidcourseContact` requires a semi-active (`Fox 2`) shot's launcher to
  keep its radar on and the target inside a ±60° gimbal, and a radar-sourced own-contact (a jammed/notched radar goes blind), while an
  active (`Fox 3`) shot keeps the data-linked `Contacts` — the physical fire-and-forget
  advantage. The R-27 motor data was corrected from 60/15 kN to 100/25 kN so it reaches
  its declared 1400 m/s (a data fix, no `pk` edit). Measured effect (100 seeds, F16vMig29,
  no `pk` edit): the old radial gate + stock R-27 gave 2.50; the two-body gate alone 1.36;
  the corrected R-27 alone 0.71; the SARH illumination model widens the Blue edge
  (13/1, 13.0 — see `docs/validation.md` for the measured table). The other matchups were
  re-measured: F22vSu35 31/6 (5.17, was 2.17 — the honest NEZ retires the Su-35's long
  shots first), SpitfirevBf109 unchanged (170/92). The dead-weapon guard now counts
  damaging hits (Kill or Hit), not only kills, so a weapon that wounds repeatedly is not
  mislabelled dead. The scripted canaries were re-pinned to seed 1004 (the RNG stream
  shifted; both still hit). A post-baseline review pass fixed three real issues (the memo
   key omitted `Proximity`; the coasting early-exit truncated crossing-target intercepts; the
   SARH gimbal accepted a passive track) — the numbers above are the post-review baseline,
   which re-widened the F-16 edge to 13.
- (c) **Gate/flyout agreement diagnostic** — ✅ DONE (2026-12-06). Each shot's
   `Shot` record now carries the gate flag (launched through the no-escape gate), and
   `WeaponOutcome` tallies per weapon the shots the gate predicted would hit
   (`GatePredicted`), the ones that actually reached the target (`GateReached`:
   `Hit` / `Kill` / `Miss` — the proximity fuze gate, whether or not the terminal Pk
   roll succeeded), and the expired-short difference; `--validate` prints one line per
   weapon (predicted / reached / expired short / disagreement %). The measured
   disagreement is large — 62–99% of gate-blessed shots expire short, dominated by
   `OutOfEnergy` (the gate steers on the target's *true* state, a perfect estimator;
   the live missile steers on the noisy seeker picture and bleeds the energy margin),
   with decoys as the secondary factor (the gate models no countermeasures). The gate is
   an upper bound on reachability; the diagnostic is the calibration target (deferred to
   T4.3) and a regression detector. See `docs/validation.md`.
- (d) **Dead-weapon guard** — ✅ DONE (2026-12-04). `ValidationBands` now bands every
  weapon that fires (the `<3 kills` skip is retired; the F-16's AIM-9X — 1 kill in 1072
  shots — gets its 0-floor band), and `ValidationMatrix.Check` fails any catalog weapon
  that fired but never *damaged* a target (a `Kill` or a `Hit`; banded or not; `"gun"`
  exempt as a fallback). Counting damaging hits, not only kills, is honest under the
  1.0-integrity multi-hit damage model: a weapon that wounds repeatedly but never lands
  the finishing blow is live, not dead. The scripted must-hit canaries
  (`WeaponCanaryTests`, force-launched via the new `WeaponsSystem.LaunchMissile`): a
  tail-chase AIM-9X at 4 km and a head-on AIM-120D at 40 km, each against a
  non-maneuvering, no-countermeasure target — both hit (seed 1004 after the T4.1(b) model
  changes). A weapon that cannot kill fails a test (see `docs/validation.md`).
- (e) **External anchors** — ✅ DONE (2026-12-06). `ExternalAnchorCatalog`
  (`src/AirCombat.Core/Validation/ExternalAnchors.cs`): the published/historical
  references — per-weapon Pk ranges (all four modern missiles [0.1, 0.8]: the AMRAAM
  combat record ~0.6, the ETH air-combat report's ~0.5 IR, FAS 30–48% for the Russian
  missiles; modern gun [0, 1/600] at-most; WWII gun the documented rounds-per-kill
  spread [1/4500, 1/600]), the historical exchange ratios (F16vMig29 ≥ 2.0, F22vSu35
  ≥ 1.5, SpitfirevBf109 [0.8, 2.0]), and the expected time-to-first-kill (BVR
  [400, 1200] s convergence-bound, dogfight [60, 300] s) — the harness's *primary*
  reference. `ValidationMatrix.CheckAnchors` compares the aggregate against them; the
  measured-baseline bands are relabelled the *secondary* regression guard and narrowed
  to ±20% headroom (1.2× ceiling, 0.8× floor where one existed; 0 floors and the
  0-baseline R-27 ceiling kept) so the 50% motor cut is no longer absorbed. `--validate`
  prints both groups (anchors first) and exits on the guard only; the Slow canary
  (`OutcomeDistributionTests`) asserts the guard passes and pins the current failing
  set — all eight modern-missile Pk anchors (the model sits an order of magnitude or
  more below the published single-shot Pk: the Tier 4 exit, T4.3's work). Status,
  sources, and the ±20% rule: `docs/validation.md`.
- (f) **Mutation check** — ✅ DONE (2026-12-04). `MutationCheckTests` (Core, Slow):
  zeroes `BoostThrust` + `SustainThrust` on every catalog missile (a mutated catalog
  copy — no production code, no JSON, no `pk` edit), runs the F-16vMiG-29 engagement
  over the documented 100-seed baseline against it, and asserts the matrix FAILS. The
  run is 100 seeds because at fewer seeds the *unmutated* matrix can fail on sampling
  noise (a low-kill weapon dropping to zero kills trips the dead-weapon guard), so
  "the matrix fails" would not discriminate; at 100 seeds the unmutated matrix passes
  every check (the `OutcomeDistributionTests` canary), so the failure is attributable
  to the mutation. The guns-only WWII dogfight is byte-identical under the mutation, so
  the harness flags exactly what the regression touched, and nothing else. A *halved*
  motor was absorbed by the pre-e band headroom (measured: every check in band); unit
  (e) narrowed the headroom to ±20% so it is no longer absorbed, and added a
  `Halved_Missile_Motor_Fails_The_Matrix` Slow test pinning the 50% case (see
  `docs/validation.md`).

**Acceptance**
- A scripted tail-chase IR shot inside 5 km hits; a scripted 40 km BVR shot against a
  non-maneuvering target hits.
- No catalog weapon can be fired across the matrix and produce zero *damaging hits*
  without a failing test.
- IR Pk in the canonical matchups is > 0 and in a plausible band; AIM-120D Pk rises into
  a defensible range (target ≥ 0.1 in F16vMig29) **without editing any `pk` value** — the
  shortfall is kinematic, not a Pk calibration.
- `--validate` reports gate-vs-flyout disagreement per weapon, and it trends down.
- The mutation check fails as designed.
- Determinism preserved.

**Risk:** the gate integration is the hot path. Mitigate with a coarse geometry table,
memoization, and the existing `dist >= LaunchRange` pre-check. If needed, keep the radial
term as a cheap pre-filter and run the full integration only near the boundary.

---

### T4.2 — Era-appropriate flight and guns — ✅ DONE (a 2026-12-06; b–d 2026-12-07; merged 2026-12-08, PR #13)

**Problem:** `AircraftModel.Propeller` is set on the eight WWII props and read by
nothing; `FlightModel` has no propeller branch and no Mach/wave-drag term. A Spitfire gets
a jet-style 10 kN constant thrust plus a hard `MaxSpeed` clamp, so its envelope is a
plateau at the clamp. Guns are one hard-coded 1200 rpm, 0.02-damage bullet for every
aircraft; the only per-aircraft difference is ammo count, so the WWII 1.85 ratio is
driven by the Spitfire's 2400 rounds versus the Bf 109's 410, not by firepower.

**Changes**
- (a) **Propeller branch** — ✅ DONE (2026-12-06). `FlightModel` gains the constant-power
  branch: a propeller (`propeller: true`) gets T = throttle·damage·min(peak, P·η/v) from
  its rated shaft power (`propPower`, kW; η = 0.85, the peak of a constant-speed metal
  prop), with **no density falloff** — a supercharged piston engine holds its power with
  altitude, while the jet branch keeps the √(ρ/ρ₀) turbine falloff. `maxThrust` is
  reinterpreted for props as the *peak* (static) thrust, P·η/design speed. Drag carries a
  wave-drag rise past the airframe's `criticalMach` (the shared `FlightModel.WaveDragFraction`
  shape, also used by the missile energy model), and the `MaxSpeed` upper clamp is deleted:
  a full-throttle airframe settles at its thrust = drag equilibrium, so top speeds are
  physical, not plateaus (`maxSpeed` stays the published figure pilots reference). All 34
  aircraft files updated (8 props gain `propPower` + the reinterpreted peak + `criticalMach`;
  26 jets gain `criticalMach`), with published-figure fixes for the Zero (mass 2400→3000,
  wing area 18→19.5) and the Bf 110 (mass 5000→7400, wing area 38→52.3, cd0 0.028→0.015,
  maxSpeed 210→183, stall 85→35). The plausibility gate now compares props on
  power-to-weight (W/kg) against published figures, jets on thrust-to-weight as before.
   Measured effect (100 seeds): F16vMig29 13/1 → 62/5 (12.4) and F22vSu35 31/6 → 125/7
   (17.86) — the red jets now fly their thrust = drag equilibrium (wave drag past their
   0.8 critical Mach, no clamp), which is *slower* than the old clamped plateau, so they
   are easier to intercept and easier to gun (the gun Pk rose ~10× in both BVR
   engagements); SpitfirevBf109 170/92 → 181/106 (ratio 1.85 → 1.71, toward the
   historical near-parity; first kill 117.8 → 72.4 s). Sanity: the Spitfire's
   sea-level equilibrium settles below its published max (the clamp is inert) and its
   rated-altitude equilibrium reaches it; the residual sea-level shortfall (20–35%) is
   the drag re-calibration (d) will take up. The external-anchor failing set is unchanged
   (all eight modern-missile Pk anchors still fail; guns, ratios, TTFKs pass) — the known
   gap to T4.3 is the same gap. See `docs/validation.md` for the re-anchored tables.
- (b) **Per-aircraft guns** — ✅ DONE (2026-12-07). `AircraftModel` gains a five-field
  gun spec (`gunCaliber` mm, `roundsPerMinute`, `muzzleVelocity` m/s, `burstMass` kg,
  `gunMounting` nose/wing); the loader takes it all-or-nothing with plausibility
  ranges, and a mixed installation (cannon + machine guns) uses a single
  representative round — the largest caliber. `WeaponsSystem` is spec-driven: the fire
  rate from `roundsPerMinute`, round damage from the round's kinetic energy
  (½·mass·v², scaled against the 7.7 mm reference round the generic gun deals 0.02
  for), and dispersion from muzzle velocity and mounting (a wing mount scatters 25%
  wider). Airframes with no spec fight with the generic gun (every derived value
  exactly the legacy constant). 31 of 34 airframes get real specs (the F-4C, J-20, and
  Fencer keep the generic gun); the WWII pair: Spitfire .50 Brownings (12.7 mm,
  823 m/s) vs Bf 109 G-6 20 mm MK 108 (830 m/s). Measured effect (100 seeds): the gun
  Pk rose ~7–9× in both BVR engagements (0.00068→0.00633, 0.00069→0.00488) and the gun
  now does most of the killing (94% / 89% of kills); the edges shrank to a
  still-decisive 2.23 and 3.12, the first kills came faster (607.7→419.8 s,
  560.3→459.1 s), and decisive ends appeared for the first time (11 / 5 of 100 battles
  — a wing wiped out by guns). The WWII edge flipped (1.71→0.92, a slight Bf 109 edge
  inside the near-parity band): the Bf 109's 20 mm per-round lethality (~4× the
  Spitfire's .50) outweighs the Spitfire's 5.9× ammo count, so the ratio is near-even
  for the right reasons (firepower/energy — the acceptance). Two new known gaps
  (documented model gaps, not anchor edits): the R-27 is a dead weapon on the
  F16vMig29 baseline (828 shots, zero damaging hits — the gun kills first; the
  dead-weapon guard now fires on the unmutated model and the canary pins it), and the
  modern gun Pk anchors + the WWII TTFK anchor now fail. See `docs/validation.md` for
  the re-anchored tables.
- (c) **Turn model** — ✅ DONE (2026-12-07). `FlightModel` gains the lift ceiling:
  `ClMax(m)` (ClAlpha·StallAoA, default 2.1), `LiftLimit(m, q)` (ClMax·qS/(mg) — the
  load factor the wing can actually produce at dynamic pressure q), and
  `SustainedLoadFactor(a, q, thrust, drag0)` (min(EffectiveMaxG, max(1, min(n, lift))),
  n = √(max(0, T−D0)·qS/(k·(mg)²)) — the thrust-sustained load factor, altitude-dependent
  through q). `Step` computes the shared q/Mach/thrust once; the sustained maxBank comes
  from nSust and the instantaneous bank is min(hardG, LiftLimit) — the current bank law
  is kept as the low-AoA regime (the acceptance: sustained turn rate falls with altitude,
  instantaneous turn is AoA-limited). Measured effect (100 seeds): the red jets'
  (MiG-29, Su-35) turn authority weakens at altitude, which narrowed the gun's
  turn-dependent opening (gun kills 638→439 in F16vMig29, 518→386 in F22vSu35) and
  weakened the defenders' evasive authority against the missiles' terminal (the
  AIM-120D Pk rose in both engagements, 0.01949→0.02277 and 0.02318→0.02955).
  F16vMig29 467/209 → **314/164** (ratio 2.23 → **1.91 — just under the documented 2×
  anchor floor, now a known gap**; TTFK 419.8 → 437.2 s; decisive ends 11 → 0 — the
  wings no longer get wiped out). F22vSu35 440/141 → **350/110** (ratio 3.12 → 3.18 —
  the edge held: the F-22's afterburning thrust sustains its turn; TTFK 459.1 → 481.2 s;
  decisive ends 5 → 2). SpitfirevBf109 356/388 → **334/288** (ratio 0.92 → **1.16 — the
  edge flipped back to a slight Spitfire edge**, inside the near-parity band: in denser
  low air the better-turning prop outweighs the Bf 109's speed/altitude advantage; gun
  Pk 0.0015→0.00113, still inside the WWII rounds-per-kill anchor; TTFK 51.8 → 51.1 s).
  The R-27 is no longer a dead weapon (its gate-reach shots wound targets — the MiG-29's
  turn is weaker at altitude, so it actually catches up), so the dead-weapon guard is
  clean again. See `docs/validation.md` for the re-anchored tables.
- (d) **Re-calibrate the WWII data** (thrust, drag, guns) and re-derive the bands from the
  physical model — ✅ DONE (2026-12-07). Unit (a)'s prop data was a patchwork of published
  figures whose sea-level equilibria were arbitrary: each airframe matched its field max at
  a different altitude, or never (the F4U-4's equilibrium sat 42% below its published max at
  sea level and still only 66% of it at 7.6 km; the A6M5 ran 94% at sea level and 128% at
  7.6 km — the Zero faster than the Mustang). This unit re-derives all eight prop files from
  the physical model under one convention: the sea-level full-throttle thrust = drag
  equilibrium equals the published max speed — `maxThrust = P·η/v*` (η = 0.85, the power
  curve's kink at the published speed) and `cd0 = P·η/(v*·qS) − k·cl²` (qS = ½ρ₀v*²S,
  cl = mg/qS), over published mass/wing area/power/speed (combat weights: P-51D 3900 kg /
  21.65 m², F4U-4 31.8 m², A6M5 2733 kg / 21.34 m², Bf 110 5800 kg). All eight verify at
  eqSL/v* = 1.000; the accepted consequence is that the equilibrium climbs *above* the
  published figure with altitude (+12–17% at 3–4 km, +22–34% at 7.6 km) because the model's
  supercharged engine holds power with altitude while drag falls — a documented gap
  (`adding-content.md`), not a data error. One sourcing quirk: the published figures sit at
  different altitudes (the Spitfire's 182.5 m/s is its altitude figure, the Bf 109's
  177.8 m/s its sea-level figure), so the model now has the Spitfire marginally faster at
  sea level — historically the 109 was; the measured near-parity kill ratio matches the
  historical expectation anyway. Guns: the representative round of a mixed fit is
  now the *rate-weighted* average energy per round (per-pass energy ÷ rounds-per-pass — a
  gun that fires faster contributes more rounds) fired at the largest-caliber barrel's
  muzzle velocity, with `gunAmmo` the sum of all barrels' magazines (unit (b)'s draft was
  count-weighted); the Bf 110 C-4's armament is corrected to what it actually carried
  (3× MG 17 + 2× MG FF/M — the file had inherited the Bf 109's MG 151/20 + MG 131 mix),
  and the MG 131 barrels in the Bf 109 G-6 and Fw 190 A-8 fits are modelled as the 13 mm
  gun they are (the unit-(b) draft had them at 20 mm, and the Fw 190 carried six barrels
  where the A-8 carried four) — the rate-weighted representative round falls with them
  (Bf 109 burst mass 0.0898 → 0.0631 kg; Fw 190 rate 4180 → 2740 rpm, burst 0.0961 →
  0.0733 kg).
  Measured effect (100 seeds): the SpitfirevBf109 baseline moves to 430/353 kills
  (ratio 1.22 — up from 1.16, a slight Spitfire edge inside the historical near-parity
  band); the gun Pk rises 0.00113 → 0.00218 (783 kills in 359 890 shots — still above
  the best published WWII rounds-per-kill figure, ~460 vs 608 rounds/kill: a new
  documented anchor gap, alongside the TTFK 56.1 s < 60 s floor); the first kill creeps
  later (51.1 → 56.1 s) and the battles shorten, so fewer rounds fly (359 890 vs
  551 137). F16vMig29 and F22vSu35 are untouched (jet-only engagements — the
  re-calibration touches only the eight prop files), so their baselines and bands stand;
  only the SpitfirevBf109 bands, the WWII pins in `AircraftDataTests`/
  `JsonLoadingTests`/`FlightModelTests`, and the WWII rows of `docs/validation.md`
  re-derive.

**Acceptance**
- A prop's top speed emerges from thrust = drag; deleting the `MaxSpeed` clamp changes
  nothing.
- The Spitfire and Bf 109 differ in firepower (burst mass) as well as ammo.
- Sustained turn rate falls with altitude; instantaneous turn is AoA-limited.
- The WWII ratio stays near-even for the right reasons (firepower/energy), not ammo count.

**Risk:** changes every battle's baseline. Land it after T4.1 so the regression signal is
meaningful, and update `docs/validation.md` in the same change.

---

### T4.3 — Missile guidance and engagement depth — ✅ DONE (a–d 2026-12-08; merged 2026-12-09, PR #14)

**Problem:** guidance is pursuit-like with a constant-acceleration seeker track — no
proportional navigation. IR employment has no aspect/range doctrine (the gate fires at up
to `LaunchRange`). Battles rarely reach a decision (0 decisive ends in 10 BVR seeds; the
canonical 33-minute battle never wipes out).

**Changes**
- (a) **Proportional navigation** — ✅ DONE (2026-12-08). `GuidanceLaw.PnAcceleration`
  (`a = N·V_c·λ̇`, N = 4, the closing speed clamped at zero so a non-closing aspect gets no
  command instead of a reversed one) replaces the lead-point extrapolation in all three
  `Steer` call sites (terminal seeker, midcourse datalink, pitbull); the CA acceleration
  estimate stays part of the seeker model (recorded for the pitbull) but is no longer
  extrapolated into an intercept point. A high-crossing shot's miss distance falls (~21.5 m
  → ~12.5 m across 20 seeds; the acceptance pin). The launch gate's two-body mirror keeps
  its coarser lead-point predictor — a deliberate T4.3(a) boundary: the gate is a launch
  filter, and leaving it on the old law keeps the AI's fire decisions (and the validation
  baseline) untouched while the live fly-out gets the real law.
- (b) **IR launch doctrine** — ✅ DONE (2026-12-08). The IR seeker now acquires on the
  target's *signature aspect*: `IrPhysics.SignatureAspect` (the angle between the target's
  heading and the bearing from the target to the observer — 0 = the cold nose faces the
  observer, ±π = the exhaust plume does) scales the lock range through the reviewed
  `IrPhysics.AspectFactor` (front 0.4× / side 0.7× / rear 1.0×, linear ramp) and the
  weather factor (`IrPhysics.SeekerLockRange`). `WeaponsSystem.TryLaunchMissile` refuses an
  IR shot beyond that aspect-scaled lock — the seeker could not acquire it at launch — and
  the pilot's `InEnvelope` carries the same check (the decision/gate agreement rule). The
  gate reads the contact's estimated position + velocity (honest sensing); a zero-velocity
  estimate resolves the unknown aspect to the side anchor (0.7×, the mean of the front→rear
  ramp — the same convention as `MissileKinematics.RadialAspect`). No new lock-range
  numbers: the gate reuses each type's `LockRange` data. A new optional `minLaunchRange`
  field (default 0 → the universal 100 m floor) carries the warhead-arming +
  seeker-acquisition distance — 500 m on the 8 IR data files and the built-in IR, a
  representative value with no published anchor (the representative-data convention); the
  radar files leave it absent. The rear-aspect Pk boost needs no new mechanism: the gate
  and the T2.2b flare model (`DecoyProbability`) read the *same* signature geometry with
  the same sign convention — the exhaust side is the hot side for the seeker lock, the
  rear-hemisphere Pk boost, and the flare effectiveness alike — pinned by a consistency
  test. Flare susceptibility is unchanged (the T2.2b model is already aspect-scaled; no
  IRCCM/flare-rejection numbers invented). Long-range IR shots are now refused by the
  gate; the rear-aspect hit-rate half of the acceptance is T4.3(c)–(d) territory (the
  gate only decides *which* shots are taken, not how they end).
- (c) **Wipeout/attrition** — ✅ DONE (2026-12-08). Damage now degrades the whole jet, not
  just its g: `Aircraft.EffectiveSensorFactor` (0.5 + 0.5·Integrity, the `EffectiveMaxG`
  doctrine) shrinks the radar/IRST/IR-seeker reach in `SensorSystem` and the pilot's
  sensor-range fire-control term alike (decision/gate agreement; visual range is the
  pilot's eyes and is not damageable), and `EffectiveGunRate` (the same ramp) slows a
  jammed gun mount. Missiles are binary — `MissilesServiceable` (Integrity ≥ 0.5): a jet
  hit by a missile (fuze damage 0.5–0.9) that survives takes its launch/arming systems with
  it, so `TryLaunchMissile`/`TryLaunchArm` refuse every missile and the pilot's envelope
  agrees. And the mission-level end condition: below `Pilot.AbortIntegrity` (0.35) a pilot
  aborts the sortie exactly like a fuel emergency (same discrete decision, same reaction
  gate, cause named in the event), flies home, and lands — the battle-end check reads a
  landed jet as out of the fight, so a wing that bleeds damage runs out of fighters
  without a total wipeout. At full integrity every factor is 1.0: undamaged battles are
  bit-for-bit unchanged (only the damage path and the golden move). Known gaps: a damaged
  jammer is not yet modelled (the EW side reads the pristine `JammerPower`), and
  ground units/ships keep their own simpler damage rules.
- (d) **Beam/notch evasion** — ✅ DONE (2026-12-08). A pilot evading a **radar-guided**
  missile now flies its line of sight perpendicular and holds it — the classic counter to a
  Doppler/PN seeker. New `ManeuverKind.Notch` (defensive, solo, a 6 s safety cap between
  the break's 3 s and the defensive spiral's 8 s — the live loop re-selects it while the
  missile lives, so the total hold can exceed the cap) + the `BfmController.Notch` law:
  turn toward the away-side beam proportional to how far the aspect still is from it
  (saturating at max turn — a head-on start turns as hard as a break), then hold wings
  straight through the notch (never turning back toward the missile if the aspect
  overshoots), level flight, full afterburner. The exit is the defensive family's
  (the reference has swung ≥ 90° around the nose — the missile is behind); a transient
  range opening does *not* end it. Selection (`SelectEvadeManeuver`): the notch sits after
  the committed-missile branches (one behind has already been notched or passed — the lag
  roll; one within 2 km is committed — the break) and before the fast/slow energy bands,
  and the F-pole override still wins (a jet that cannot out-turn the missile escapes with
  energy). The honest basis is the RWR threat library's seeker-type read — the same one the
  pitbull state and the radio call use; an IR missile gets no notch (a heat seeker is not a
  Doppler seeker — the beam break and the energy maneuvers remain its counters). The
  physical mechanism needs no seeker-level blind: the PN closing-speed clamp (T4.3(a)) is
  it — at the beam the radial velocity the seeker sees collapses toward zero and the PN
  command (clamped at zero) dies with it, for any PN-guided missile, radar or IR alike
  (geometrically honest: a perpendicular flyer also zeroes the range rate). A seeker-level
  track-blind was deliberately *not* added: it would break the high-crossing acceptance pin
  (a crossing target has radial ≈ 0 but is being engaged) and contradict ARH
  notch-resistance reality; SARH keeps its existing indirect path (launcher look-down
  notch → illumination loss → pitbull). The gate's defender mirrors the phase
  (`MissileKinematics.Intercept`): a radar-guided type holds the beam level for the notch
  duration before the same escape phase, an IR type keeps the plain 3 s break — otherwise
  the gate would bless shots the fly-out defeats. The memo's type hash now includes the
  guidance flag (the defender profile reads it; a collision would let the first caller's
  profile win — regression-pinned), and the stale "guided exactly as the live Steer"
  remark (left over from T4.3(a)) is corrected: the gate keeps its coarser lead-point
  predictor as a launch filter. Known simplification: no seeker-level notch resistance for
  ARH — documented, the PN clamp defeats them anyway.

**Acceptance**
- A high-crossing shot's miss distance falls with PN versus the current steer.
- IR shots inside 5 km rear-aspect hit at a plausible rate; long-range IR shots are not
  taken.
- A canonical BVR battle can reach a decisive end within the tick cap.
  - *Progress (2026-12-08, T4.3(b)):* "long-range IR shots are not taken" is enforced —
    the aspect-scaled seeker lock gate refuses an IR shot beyond the range the seeker can
    acquire at that aspect (pinned: a 4 km head-on shot against an AIM-9X — beyond its
    3.2 km front-aspect lock — is refused; a 3 km head-on shot inside the front lock is
    taken). The tail-chase half settles at 1 km in the acceptance test: at 5 km the
    *pre-existing* no-escape envelope (T2.1b) binds first (measured no-escape 1519 m
    against a 300 m/s fleeing target — the boost-only AIM-9X cannot intercept a running
    target at that range), not the new gate; the refusal side proves the gate's aspect
    contribution. The rear-aspect *hit rate* is the remaining half: the gate decides which
    shots are taken, and the outcome distribution decides how they end (T4.3(c)–(d),
    delivered — see the (d) progress note below: the hit-rate half stays open). Measured:
    the refused shots were the long-range head-on ones, and the surviving IR shots are
    the better aspects — the IR Pk rose on both sides of both engagements (T4.3(b)
    baseline).
  - *Progress (2026-12-08, T4.3(c)):* The mission-level end condition exists and is
    pinned: a badly damaged pilot (integrity < 0.35) aborts the sortie exactly like a
    fuel emergency, flies home, and lands — and the battle-end check reads a landed jet
    as out of the fight, so a wing that bleeds damage runs out of fighters without a
    total wipeout (`AttritionTests.Attrition_Decides_The_Battle_With_Zero_Kills`). But
    the canonical BVR battle still does not reach a decisive end within the tick cap —
    and T4.3(c) moved it the *wrong* way: the decisive ends fell to **0/100** on both
    F16vMig29 and F22vSu35 (each was 1 after T4.3(b)) — the wounded jets bleed speed and
    altitude and the battle times out instead of resolving; attrition made the jets less
    lethal, not the battles more decisive. Documented as the Tier-4 gap, not hand-tuned
    (the tier rule: a failure is a documented model gap, not an anchor/band edit). The
    attrition shows where battles *do* end: the WWII dogfight's 171 Blue / 318 Red landings
    (the damage aborts fly them home) where the T4.3(b) baseline had 79 / 329 on fuel
    alone.
  - *Progress (2026-12-08, T4.3(d)):* the notch is implemented and pinned — a pilot
    evading a radar-guided missile flies its line of sight perpendicular and holds it
    (the `Notch` law; the gate's defender mirrors the phase). The hit-rate half stays
    open as a documented gap: the mechanism does not touch the IR missile (a heat seeker
    is not a Doppler seeker) and the IR Pks moved only with the re-shaped dynamics
    (F-16 AIM-9X 0.00376→0.00598; F-22 AIM-9X 0.00706→0.00343) — what the notch beat
    down was the radar missiles' Pk (F-16 AIM-120D 0.01864→0.01378, F-22 0.04307→0.02575).
    The decisive-end criterion stays open too: T4.3(d) keeps both jet legs at 0/100
    (the Tier-4 gap, unchanged). The unit's headline: the F-16's kill ratio crossed the
    documented ≥2× anchor floor (1.96→2.05) — the first non-Pk anchor gap the BVR legs
    close.
  - *Progress (2026-12-09, C1):* the criterion is closed — and the "0/100" carried
    through T4.3(c)–(d) and the Tier-4 exit is corrected: the C1 investigation
    re-measured the Tier-4 exit baseline and found the truth — 4/100 (F16vMig29) and
    2/100 (F22vSu35) true wipeouts, not 0 (the "kept at 0" rows were carried-forward
    assumptions, not measurements; evidence: F16 seed 1003, a Red wipeout at 661.8 s).
    C1 (the plan's decision 5, option D) gave the battle a reason to end: the
    weapons-expended RTB (a jet with no air-to-air weapons left — missiles *and* gun
    rounds; ARMs are SEAD ground weapons — flies home, deferring while its last shot is
    in the air) + the modern cap 10k → 25k ticks (2500 s) so the ~226 km home leg
    completes. Decisive ends: 4 → **88/100** (F16vMig29), 2 → **46/100** (F22vSu35);
    WWII stays 100/100 (fuel exhaustion + the gun-dry RTB). The extended cap is the
    dominant driver (the pre-C1 cap-alone samples: 17/20 and 9/20); the dry→RTB policy's
    role is realism — it eliminates the dry ghosts loitering in Engage — plus a residual
    reduction. The bands were re-derived a tenth time (±20%, character-preserving); the
    anchor-gap set is unchanged. Documented residuals (out of C1 scope): the armed
    stand-off (healthy armed jets loitering near base) and the dry jet 200+ km from base
    that cannot land inside the cap.
  - *Progress (2026-12-10, C2):* the gun anchor the unit was scoped for closes — the
    marginal-hit gun damage (a round's damage scales with how close its path actually came:
    full inside the 8 m lethal radius, tapering linearly to zero at the 20 m sweep edge;
    the gun-side analogue of T2.2's miss-distance lethality) pulls gun Pk down 38–44% on
    all three legs: WWII 0.00201 → 0.00125 (inside 1/600 — the long-standing WWII gap
    closes, ~800 rounds/kill inside the published spread), F-16 0.00518 → 0.00317 (inside
    1/200 — the F-16 leg's fifth anchor), F-22 0.00409 → 0.0023 (stays inside). The WWII
    TTFK anchor stays open as a documented residual (56.2 → 57.7 s, still < 60 s): the
    design-space sweep shows the first kill is pass-geometry limited, not damage limited.
    The re-shaped dynamics move the rest: the decisive-end counts slip (F16 88 → 85, F22
    46 → 27; WWII stays 100/100), the F-22's AIM-120D anchor re-opens at 0.09109
    (dynamics coupling), and the F-16's R-27 is a dead weapon again (641 shots, 0 damaging
    hits). The bands were re-derived an eleventh time (±20%, character-preserving); the
    golden was re-pinned (the 5k window contains merge-phase gun fights).

**Risk:** PN changes every missile outcome; land it after T4.1 so the harness can tell an
improvement from a regression.

---

### Tier 4 exit criteria

- IR and BVR Pk in the canonical matchups sit inside externally anchored bands, and the
  gate/flyout disagreement is small and reported.
  - *Progress (2026-12-08, T4.3(a)–(d)):* PN is in the live `Steer` (the high-crossing
    miss distance falls, ~21.5 m → ~12.5 m across 20 seeds), the IR launch doctrine is
    in the gate (the long-range head-on IR shots are refused; the surviving IR shots are
    the better aspects — the IR Pk rose on both sides of both engagements), damage
    now degrades the whole jet — sensor reach, gun rate, missile serviceability — with a
    damage abort that decides battles by attrition (T4.3(c)), and a pilot evading a
    radar-guided missile notches it (T4.3(d) — the beam hold collapses the PN seeker's
    radial velocity; the radar Pks fell on both sides of both jets). T4.3 closed one
    anchor: the F-16's kill ratio crossed the documented ≥2× floor (2.05). The eight
    modern-missile Pk anchors (0–0.026 measured vs a 0.1 floor) are the remaining gap —
    every T4.3 unit moved their values, not their shape; the terminal Pk roll against a
    defending target is the limiter, and the Tier-4 exit work owns it. The gate/flyout
    disagreement is deliberate and reported (the gate keeps its coarser
    lead-point predictor as a launch filter).
- The harness fails on a deliberate regression (mutation check) and on a dead weapon.
- A prop's speed and a fighter's turn are physical (no clamp plateau, no lumped
  sustained/instantaneous conflation).
- `dotnet build` warning-free; full suite green; determinism preserved.

**Status (2026-12-09, Tier-4 exit complete; corrected by the C1 investigation; updated
by C2):** the externally anchored bands exist (T4.1e) and now carry real weight. The
Tier-4 exit work (W2.0–W6 + the IR re-data) closed the F-22's AIM-120D (0.10491 ≥ 0.1)
and gun (0.00382 ≤ 1/200 — re-anchored with citation to the Vietnam-era 20 mm kills), and
lifted the IR Pks 10–18× (the AIM-9X/AIM-9B lethal radius re-sourced to the cited 9 m).
**Correction (the C1 investigation):** this status previously claimed the exit work closed
the *entire F-16 leg* ("all five anchors") — that was wrong; the anchor-gap pins
contradict it (F16vMig29's five Pk anchors failed then and fail now). The remaining
failures are **documented model gaps** — the exit criterion's honest path, not anchor
edits: the four F16vMig29 missile Pk anchors (AIM-120D 0.06485, AIM-9X 0.06133, R-73
0.02505, R-27 zero kills — below the 0.1 floor), the four F-22vSu35 missile Pk anchors
(AIM-120D 0.09109, AIM-9X 0.05779, R-73 0.0064, R-77 0.03585 — the terminal Pk roll
against a defending target is the limiter; the F-22's AIM-120D re-opened on the C2
re-shaped dynamics), and the one WWII anchor (TTFK 57.7 s < 60 s — pass-geometry limited,
not damage limited; the values are the C2 baseline). C1 (the post-review Track C) closed
the decisive-end gap, and C2 closed the WWII gun-Pk anchor (0.00201 → 0.00125, inside
1/600) and the F-16 gun anchor (0.00518 → 0.00317, inside 1/200) — see the acceptance
progress entry above. The mutation check and the dead-weapon guard fail as
designed (T4.1d/f, extended T4.1e; under C2 the R-27 is a dead weapon on the unmutated
F16vMig29 baseline — 641 shots, 0 damaging hits — and the canary pins it); the
gate/flyout disagreement is measured and reported
(T4.1c); the build/suite/determinism criteria hold. The post-review follow-up plan
([review-followup-plan.md](review-followup-plan.md)) tracks what remains.

---

## Sequencing summary

| Order | Task | Size | Depends on |
|---|---|---|---|
| 1 | T1.4 reaction gate (or revert) — ✅ done | S | — |
| 2 | T1.2 missile turn units — ✅ done | S | — |
| 3 | T1.1 map/weapon scale — ✅ done | M | — |
| 4 | T1.3 data corrections + plausibility test — ✅ done | M | — |
| 5 | T1.5 track-quality gate — ✅ done | S | T1.4 |
| 6 | T2.1 missile energy model — ✅ done | L | T1.2 |
| 7 | T2.2 miss-distance lethality — ✅ done | M | T2.1 |
| 8 | T2.3 aspect RCS + notch — ✅ done | M | T1.1 |
| 9 | T2.4 IRST + emission control — ✅ done | M | T2.3 |
| 10 | T2.5 closed-loop BFM — ✅ done | L | T2.2 (parallel ok) |
| 11 | T3.1 pilot limits — ✅ done | S | T1.4 |
| 12 | T3.2 EW depth — ✅ done | M | T2.4 |
| 13 | T3.3 spatial weather — ✅ done | M | — |
| 14 | T3.4 engineering hardening — ✅ done | M | — |
| 15 | T3.5 validation harness — ✅ done (2026-12-03, branch t3.5-validation-harness) | M | T2.2, T2.5 |
| 16 | T4.1 gate/flyout unification + validating harness — ✅ done (2026-12-06, branch t4.1-gate-flyout) | L | T3.5 |
| 17 | T4.2 era-appropriate flight and guns — ✅ done (2026-12-08, PR #13) | M–L | T4.1 |
| 18 | T4.3 missile guidance and engagement depth — ✅ done (2026-12-09, PR #14) | M | T4.1 |
| 19 | Tier-4 exit — Pk-anchor calibration (W2.0–W6 + the IR re-data) — ✅ done (2026-12-09) | M | T4.3 |

**Definition of done (every task):** code + tests + docs + CHANGELOG; `dotnet build`
warning-free; `dotnet test --filter "Category!=Slow"` green; full suite green before
merge; determinism preserved.

**What to measure after each tier**
- Tier 1: no absurd kinematics; modern BVR is representable; zero warnings.
- Tier 2: outcome sensitivity to geometry/energy (a seed sweep should show launch
  geometry and aspect explaining most of the variance).
- Tier 3: outcome distributions inside the documented bands; stable cross-platform
  determinism; performance budget met.
- Tier 4: outcome distributions inside *externally anchored* bands; the gate and the
  flyout agree; every catalog weapon can kill; props and jets obey their own physics.

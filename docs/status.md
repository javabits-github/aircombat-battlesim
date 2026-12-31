# AirCombat — current state

> **The current-state one-pager.** What the simulation *is* right now — the model, the
> validation posture, the tuning knobs, the open decisions — so a newcomer can answer
> "what is the missile model now?" without reading the chronology. The full history lives
> in [CHANGELOG.md](../CHANGELOG.md); the live work plan is
> [review-2026-12-10-plan.md](review-2026-12-10-plan.md); commands and conventions are in
> [AGENTS.md](../AGENTS.md); terminology is in [GLOSSARY.md](../GLOSSARY.md).
>
> **Update rule (the plan's definition of done):** a unit that moves the model, an anchor,
> a knob, or a decision updates this page in the same commit.
> Last updated: 2026-12-31 — created by J3; updated by E4 (versioning), E1 (release
> binaries + tool), J5 (CI cadences), J4 (CI legs; decision 3 adopted), F5 (the
> Phase 5 epoch boundary; decision 2 resolved), I1 (subsystem damage — the Track I
> epoch), I2 (armed, damageable ships; decision 6 resolved), I3 (IFF / ROE /
> civilian traffic — the opt-in identification model), H2/H3 (3D weather + the
> seeker–weather coupling — Phase 7), K1 (AWACS + tanker + aerial refueling —
> decision 7 resolved, Phase 8 opens), K2 (scenario editor in the web UI —
> `ScenarioLoader` + the editor; additive, golden safe by construction), K3
> (campaign/attrition persistence — hard attrition across missions; the campaign
> file is decision 8's shareable artifact), K4 (after-action review — the AAR
> report in Core + the review panel in the web viewer; an observer, golden safe by
> construction), M1 (the manual-flight seam — `ManualInput` / `ManualCommandKind` on
> `Pilot`, the per-tick input log, `.acrep` format 2; the Windows W0 prerequisite, golden
> safe by construction), W1 (the Windows cockpit skeleton — the `Frontend.Shared`
> library + the MonoGame app with HUD v1; front-end only, no Core code touched, golden
> safe by construction), W2 (the Windows cockpit controls — the shared input mapper +
> the XInput gamepad + the remap screen; front-end only, golden safe by construction),
> and W3 (the Windows cockpit sound — the shared `WaveformSynth` + the canonical
> `CockpitCues`/`CockpitCueMapper` event→cue mapping + the XAudio2 bridge; front-end
> only, golden safe by construction) and W4 (the Windows cockpit 3D chase view —
> the shared 3D-view kit + the MonoGame renderer; front-end only, golden safe by
> construction), and W5 (the Windows cockpit second screen — the shared `TvLayout` /
> `TvMode` split + the borderless spanning window: 3D on the TV, HUD on the desktop;
> front-end only, golden safe by construction) and W6 (the Windows cockpit interior —
> the shared `JetAttitude` / `CockpitCamera` + the first-person view, chase ↔ cockpit
> switchable; front-end only, golden safe by construction), and P5 (the pilot-smoothing
> epoch boundary — the twitch-fix arc P0–P6's close: the eighteenth band re-derivation +
> the both-cadences pin re-pin; behavior-preserving by construction, the golden holds at
> P6's `df14dcf9…`), and the flight-behavior arc's close (F2/F3 — evasion realism: the
> F-pole selector reads the stub's own exit threshold + the pilot-level flap guard + the
> climb-authority gate on the energy-climb selections; behavior-changing — the golden
> re-pinned to `078082f1…` and both cadences' pins re-derived from measurement), and the
> residual G-LOC fix + the mission-kill accounting fix (2026-12-16 — in-flight G moderation:
> the BFM maneuver's turn command rides the G-tolerance cap; the mission-kill record follows
> the outcome kind — a pilot/flight-controls loss is a Hit, not a credited Kill;
> behavior-changing — the golden re-pinned to `a4591039…` and both cadences' pins re-derived
> mid-epoch from measurement), and the TVC + oriented-envelope batch (boost-phase TVC drag
> exclusion on the four IR types, oriented airframe envelopes for missile fuze/Pk/closest-
> approach geometry, and the airframe dimension data corrections; golden measured at
> `b615bb52…` — the re-pin pending Windows verification), and the RTB approach-profile
> observation **parked** (2026-12-26 — measurement only, no code change; see Parked
> under Open decisions), and U5 (the attack-selection unit — code `8426b3a` — a live
> guns-cone solution is held instead of thrown away by a committed maneuver; off-cone, an
> energy/aspect-aware commit behind a 1.0 s hysteresis; behavior-changing — the golden moves
> off `b615bb52…` and the `SpitfirevBf109` matrix leg flips stale-red (20-seed: Blue kill
> rate 4.15 [band 2.648–3.972], median first-kill 58.3 s [band 60–300] — holding the live
> solution makes the WWII merge more decisive); both re-derivations pending Windows
> verification, pins untouched), and U12 (the state-scaled-laws unit — code `a34a53d` — the
> open-loop templates' climb/dive, throttle and afterburner scale from the live energy state:
> the YoYo legs, the Reposition family behind the new `RepositionVertical` enum (the two
> TacView shape defects fixed — the wingover is a true climb→apex→descend arc and the
> climb-carrying kinds fly wings level), the Scissors/Break afterburner couple to
> `PsMargin < 0`; new `Tuning.Bfm` registry section, decision D7). Behavior-changing — the
> golden measures `62f9f0d8…` off the `b6824b9b…` pin, the 20-seed matrix holds the five
> stale reds and flips `NavalBattleCanary` green (the seed-pinned stochastic canary's
> documented RNG-stream sensitivity; the assertion holds, no re-pin); the `BfmRegressionTests`
> scissors setup is re-derived (Blue 300 → 250 m/s — U12's AB coupling lets an energy-rich
> defender out-run the attack, so the pinned premise needs the slower defender); all
> re-derivations pending Windows verification, pins untouched), and the maneuver gallery
> (a new tool — code `e911f23` — `tools/AirCombat.ManeuverDemo`: a pure BFM harness flying
> one airframe through all 25 cataloged `ManeuverKind` maneuvers end-to-end —
> `BfmController.Commands` → `FlightModel.Step`, no AI/sensors/weapons — console gallery +
> TacView `.acmi` export; purely additive, golden safe by construction; its entry design
> measured two model-geometry findings, both harness-side: the aspect sign-branch chatter
> (a reference exactly dead ahead/astern sits on the laws' direction branch — entries keep
> it off-axis, placed per the cut geometry) and the part-power scissors' energy-gate
> collapse (from 420 m/s the saturated turn bleeds below the 0.6·MaxSpeed turn-unlock line
> in ~1.4 s — the 560 m/s energy-rich entry keeps the trade alive to the pair-separating
> exit)), and the zoom-climb fix (2026-12-27 — the flight model's climb channel now funds
> climbs beyond the sustained surplus by converting kinetic energy — the KE→PE zoom bound
> the wingover/immelmann/yo-yo family needs; the gallery's wingover went from a flat banked
> turn (+13 m) to a climb→apex→descend arc (+284 m); behavior-changing — the golden re-pin
> `b6824b9b…` → `2c210f35…` + the matrix/defender/twitch re-derivations pending Windows
> verification, pins untouched), and the maneuver commitment fix (2026-12-28 — the safety
> cap is restored as a backstop, not the terminator: `BfmController.CommitBackstop` gives
> the live pilot/gallery measured room above the historical profile times while
> `Durations`/`DefenderProfile` stay pinned to the launch-filter gate's phase timings;
> direction-from-aspect laws hold their committed entry side across a nose crossing;
> `Aircraft.RollAccum` lets the roll-based kinds exit on a completed 360° roll;
> behavior-changing — the golden/matrix/twitch/defender re-derivations stay blocked on
> Windows `golden-windows`, pins untouched), and iOS M2 (the iOS cockpit skeleton —
> `src/AirCombat.iOS`: landscape UIKit app, menu + the Modern roster battle + the canonical
> tick loop + HUD v1 mirrored from the Windows renderer + take/release over the M1 seam,
> touch-only per scope; `TiltSource` — the tilt→stick source — landed in `Frontend.Shared`
> first; front-end only, no Core code touched, golden safe by construction; the project
> lives outside `AirCombat.slnx` — its own `src/AirCombat.iOS/AirCombat.iOS.slnx`,
> Mac-built). It adopts the UIKit scene life cycle up front (TN3187 — an iOS 27 SDK
> build requirement: MT7199 rejects a manifest-less Info.plist, iOS 27 traps
> scene-less apps at launch) — `SceneDelegate` owns the window via the
> `SceneManifest.plist` partial manifest merged into the generated Info.plist.
> Mac-verified (2026-12-31): the SDK 27.3 build surfaced the nullable bundle
> path + the obsoleted `UIScreen.MainScreen` (fixed) and the ILLink/trimming
> incompatibility with Core's reflection-based JSON (`MtouchLink=None` —
> trimming off); the first simulator launch caught the `WillConnect` base-call
> trap (the generated base binding throws — optional protocol methods have
> nothing to inherit). The app builds and runs in the simulator (iPhone 18 Pro,
> iOS 27.3 runtime, unsigned); device verification folds into M3 (CoreMotion
> tilt needs real hardware). And iOS M3 (the flight controls — code landed
> 2026-12-31): CoreMotion tilt steering via a gravity decomposition (the plan's
> attitude roll/pitch mapping inverts in landscape — the attitude is fixed to
> the device's portrait axes; gravity + a calibrated-neutral screen-up axis
> decomposes bank/pitch for any grip orientation), the on-screen stick fallback
> (the simulator's source), and the weapon touch row (AB/gun holds through the
> mapper; Fox/cycle/CM presses straight onto `Pilot.QueueCommand`) — all through
> the M1 seam, input-logged and replayable; the pump rides the Windows pattern
> line for line; `MotionInput` + `IosBindings` stay iOS-local (nothing added to
> `Frontend.Shared`); compile-verified on the Linux probe (0 warnings / 0
> errors) — the simulator run + the device's tilt tuning remain.

## What this is

A headless air-combat battle simulation in plain .NET 10 (C# 14) with **zero NuGet
dependencies in the core**: deterministic 0.1 s ticks from a seeded RNG, data-driven
entities (37 aircraft across three eras + the K1 support class, 30 missile types, 9 maps), honest sensing —
pilots act only on what their own sensors and the data link give them — and three front-ends
(an isometric ASCII terminal, a Blazor WASM web viewer, and the MonoGame Windows cockpit —
W6, gamepad-flyable with HUD v1 + the 3D chase view + the first-person cockpit + the TV second
screen) over one shared core. No game engine and no async in the core, no
god view anywhere.

## The missile model

The question a newcomer asks first. The short answer: **a data-driven catalog, proportional
navigation, miss-distance terminal Pk — and an endgame that closed both BVR anchors at
the Phase 5 epoch, with the IR/SARH residuals kept as dated known-gap canaries** (Track F
complete; decision 2 — no anchor moved, every remaining red is an approved, sourced
decision).

- **Catalog.** 30 missile types are JSON in `data/missiles/` — four generic families (IR,
  SARH, ARH, SAM) plus twenty-six named real-world weapons (the cold-war AIM-9B/AIM-7B/
  AIM-4C/R-3/R-5, the C5 named ARM family AGM-88C/AGM-88E/Kh-31P, the I2 anti-ship
  AGM-84D, and the `isBomb`-flagged CBU-87/Mk-82). A missile is self-describing — its own
  Fox number, radar-vs-IR flag, motor, seeker; airframes *name* their missiles in JSON,
  resolved against the `MissileCatalog` at load time. A new missile is a new file, not a
  new class.
- **Guidance (T4.3(a)).** Proportional navigation — `a = N·V_c·λ̇`, N = 4
  (`GuidanceLaw.NavigationGain`) — with the LOS rate taken from the seeker's relative-motion
  estimate, not an extrapolated lead point. The closing-speed clamp is floored at 5% of the
  missile's speed (`BeamAuthorityFloor`), scaled by the seeker's **lock efficiency** (lever 3,
  decision point 9): a non-closing aspect degrades authority instead of reversing the command —
  and since lever 3 the degradation is the seeker's own lock problem, not a uniform residual
  applied to every seeker. A **radar** seeker's Doppler gate loses the target when the range
  rate falls into the clutter notch: a held break collapses the lock to zero and both the PN
  residual and the F2 lead bias starve with it (the notch defeats the missile — the right
  outcome for the right mechanism; a scattered notch — N5's ±15° reference error, ≈250 m/s
  residual closing — holds lock and the PN works). An **IR** seeker has no Doppler gate and is
  notch-resistant, degrading only to 85% at the beam (`SeekerLock.Efficiency`, keyed on
  |range rate| against `Tuning.Guidance.NotchClosing`, floor `IrLockFloor`). The lock is read
  on the *true* geometry at the terminal-seeker step — a capability limit of the seeker set by
  the actual kinematics, the gimbal's basis — and midcourse datalink and pitbull pass full lock
  (the missile's own seeker is not tracking there). An overshooting missile still dies in the
  engagement area (the range rate stays large, the lock holds). The Kalman-tracked seeker
  supplies the target estimate; midcourse datalink and pitbull share the same law. The launch gate's two-body mirror
  (`MissileKinematics.Intercept`) flies the coarser lead-point predictor, now **loft-aware**
  (decision 10 (c)): a shot beyond 0.25 × MaxRange integrates the climb at `LoftAngle` through the
  burn — the profile the fly-out actually flies — so the gate and the fly-out agree on the
  trajectory, and the loft-and-miss false positive retires. A consistency fix, not an envelope
  extension: measured through the real gate, the loft-aware envelope is neutral against the
  evading geometries and shorter against a near-stationary one (the gate's representative
  defender evades; the loft's reach gain exists only against a never-reacting target). Still a
  launch filter, not the fly-out: a deliberate boundary. Since F1 the seeker
  is **gimbal-limited**: it tracks only while the target stays within its field-of-regard
  cone (`gimbalLimit`, rad) around the missile's axis — lock loss (a hard break, an
  overshoot) falls through to the midcourse/pitbull/coast fallbacks and re-acquires on
  the stale-track window, and the gate's two-body mirror reads the same cone (one policy
  source, `WeaponsGeometry.SeekerInGimbal`). Since F2 the law is **completed** with a
  lead bias on a starved aspect: pure PN's gain scales with the closing speed, so a real
  seeker's lead computation — flying to the predicted intercept point when the aspect
  stops closing — joins the law, starved-weighted (zero on every closing aspect; the
  head-on/tail wins bit-identical) and bounded by the missile's **energy-aware turn
  budget** (the thrust-drag balance g, `MissileAero.SustainedLoadFactor` — a sustained
  commitment the energy state can pay for; the PN terminal dash keeps the instantaneous
  aero-g cap). For TVC types (`thrustVectoring`: AIM-9X, R-73, IRIS-T, PL-10), boost-phase
  course adjustments exclude zero-lift drag from this turn-budget balance; sustain/coast
  retain the drag balance and `StepSpeed` keeps its physical drag integration. The three
  bias constants are new model values in `Tuning.Guidance`
  (pinned; editing one re-runs the validation matrix + re-pins the golden). Since the
  acquisition-transient fix the seeker's track **never starts cold when the fire-control
  picture can seed it**: the midcourse handoff seeds the reacquired track from the last fresh
  guidance estimate (`KalmanTrack.Seed` — the estimate's own time base, crossed exactly once
  by the filter's own prediction, a freshness gate keeping the cold re-acquire across a decoy
  gap), a cold track's second fix fills the velocity by two-point finite difference, and the
  guidance holds its steer on a cold track's first fix (`HasVelocityEstimate`) rather than
  let the PN law's gain amplify the zero-velocity error into a wrong-way command — the
  acquisition transient that made a re-acquired missile slam, bleed energy, and zigzag past
  the fuse (a 395 m/s velocity error at 311 m → a 3729 m/s² command, a 50 g slam).
- **Terminal lethality (T2.2/W3(b), F3).** Miss-distance geometry `Lⁿ/(Lⁿ + dⁿ)`, the
  exponent set by the warhead class — fragmentation n = 3 (a finite frag cloud, denser
  inside one lethal radius, collapsing beyond it), continuous-rod + blast n = 2 (the
  historical `L²/(L² + d²)`, bit-identical); 1.0 at a 0 m miss, 0.5 at one lethal radius
  (L keeps its half-Pk meaning for every class) — times the type's base Pk times weather;
  the defender's effort acts through its peak G since launch
  (`exp(−0.14·max(0, g − 2))` — 1.0 at ≤ 2 g, 0.57 at 6 g, 0.38 at 9 g); a fuze draw
  inside the lethal radius is a kill, not a wound; IR gets a rear-aspect boost; the
  proximity-fuze arming delay (`fuzeArmTime`, default 0 = armed at launch) gates the fuze
  draw. Missile fuze, Pk, and closest-approach geometry uses each shipped airframe's
  oriented `length` × `wingspan` × `height` envelope at the true `Aircraft.Pos`/`PrevPos`,
  swept over the tick. Synthetic models without the complete dimension triple retain the
  legacy center-point path; guidance estimates and the launch gate do not change. Guns use
  marginal-hit damage: full inside the 8 m lethal radius, tapering linearly to zero at the
  20 m sweep edge, with their existing center-point `PointToSegment` geometry unchanged.
- **Countermeasures.** Consumable flares/chaff per loadout, dispensed by the EW suite.
  Since F4 a burst is **per-seeker-type discrimination**, not a flat probability: an IR
  seeker (Fox 1) is seduced by flares — aspect (flares favor the rear hemisphere) ×
  altitude (a cold sky background) × thrust (an afterburning plume outshines the flare) ×
  burst count (more competing sources; depletion weakens the burst) — and a radar seeker
  (Fox 2/3/0) faces the chaff-cloud centroid competition (the cloud's RCS share against
  the target's own aspect-aware RCS, with the active seeker's ECCM discriminating the
  cloud); notch/beam evasion is live (T4.3(d)).
  **Known gap, scoped + measured (2026-12-20), deferred behind decision 10 (a): the IR
  side seduces every seeker identically.** F4's discrimination branch keys on
  `IsRadarGuided` alone — a first-gen seeker and an imaging-IR (IIR/IRCCM) seeker with
  flare-pattern discrimination share one seduction physics, while the radar side already
  discriminates (the ARH's chaff ×0.25). Measured (the IIR scope probe — a dose-response
  factor on the five FPA seekers' seduction, the legacy IR the control; the probe loop is
  `ValidationMatrix.Run`, its 20-seed found set matching the `MatrixPins` PrSubset pins
  bit-for-bit): the harm is **re-lock energy cost, not missile loss** — 93–95% of AIM-9X
  decoys re-acquire after the 2 s `reacquireDelay`, each event a 2 s straight coast on a
  boost-only motor (the AIM-9X and the R-73: boost 2.0 s, sustain 0) that bleeds the
  terminal budget and feeds AIM-9X's largest loss class, expired-short. Seduction scaled
  1.0 → 0.0 lifts the F-16 leg's AIM-9X Pk monotonically 0.016 → 0.074 (20 seeds); at 100
  seeds 0.017 → 0.049 (+19 kills, the kill ratio 3.25 → 4.76); the F-22 leg is flat (its
  IR residual isn't decoy-driven); pooled +52%. Even at factor 0 the 0.1 Pk anchors stay
  open — expired-short dominates, and decision 10 (a) (motor/energy) is the anchor-closer
  — so the unit is a fidelity fix + partial closure, sequenced after (a). The landing
  schema (`imagingIR` bool + `Tuning.Countermeasures.IirFlareDiscrimination`, 0.3 tested)
  + the R-73 `reacquireDelay: 0` side-finding: decision point 11 in the plan; the full
  record in validation.md.

## Sensing, EW, weather, damage

- **Honest sensing, end to end.** Pilots act only on `Aircraft.Contacts` (own sensors +
  data-link shares); RWR reads `OwnContacts`. Air radars (`Sensors/RadarPhysics`) and IR
  (`Sensors/IrPhysics`) with Kalman tracking (`Sensors/KalmanTrack`); the squadron data
  link shares tracks. No god view anywhere. The shared `Sensors.Track` (the air + the
  ground-radar air tracks) is a dt-aware first-order filter — position/velocity time
  constants 0.4 s / 1.5 s (`Tuning.Tracking`, pilot smoothing P1) — motion-dominated
  estimates where the pre-P1 fixed per-tick gains were noise-dominated (the twitch
  meter: CRR −45%, lead jitter −13% on the same window).
- **Pilot control shaping (pilot smoothing P2, landed).** The other half of the same
  twitch chain: the AI pilot's steering and power commands ride the
  `PilotControlShaper` collaborator on the navigation path and the evasion hard
  break — a 2° heading-error deadband, retuned proportional gains with derivative
  damping (nav 1.6 → 1.2, evade 3.0 → 2.0), a command slew cap (6 rad/s²), and
  throttle/afterburner latch bands (`Tuning.Pilot`); the bare high-gain P loop +
  per-tick range comparisons the meter measured (CRR 58 reversals/aircraft-min, 22%
  of airborne ticks saturated) are gone from those paths. The same window measures
  CRR 29.79, saturation 11.9%, toggles 16.4/min, lead jitter 38,190 m/s (−51% from
  P1); **G-LOC rose +7%** (53.8 → 57.5/100 aircraft-min) — smooth flight holds
  sustained turns without the twitch's micro-recoveries (each command reversal
  passed through zero/negative g, decaying the exposure clock) — the effect the
  smoothing plan assigns to its G-aware-flight unit (deliberate recovery). The
  deliberately aggressive overrides (SAM break, map boundary), the BFM maneuvers,
  the stall/terrain safety pull-ups, the landing flare, the loiter circle, the
  unconscious level flight, and the manual seam stay unshaped.
- **Pilot setpoint stabilization (pilot smoothing P3, landed).** The solution layer
  of the same twitch chain: the AI pilot's intercept point and closing speed ride a
  per-pilot first-order low-pass (`Pilot.InterceptPoint`, `Tuning.Pilot.InterceptTau`
  0.75 s — mid-band; the meter re-decided it: τ = 1.0 lowered CRR further but raised
  saturation and G-LOC), the first call and every target switch resetting the point
  and its velocity input to pure pursuit (the wag fix's zero-velocity seed,
  superseding the original raw-solution seed) — the P1 track-filter law one layer up
  (the track cleans the estimate; this cleans the solution derived from it). The same
  window measures CRR 12.04
  (−60% from P2; −79% from the P0 baseline), saturation 10.8%, toggles 9.9/min,
  state transitions 0.79/min; the meter's new output-side setpoint-jitter metric
  reads 8,399 m/s — 11.6× below the input-side lead jitter (97,364 m/s,
  geometry-contaminated: P3's smooth flying reshapes the engagement envelope), so
  the chase is quiet where the raw arithmetic still jumps. **G-LOC fell −11%**
  (57.5 → 51.3/100 aircraft-min — the first sustained reduction; P2's +7%
  reversed). The deliberately aggressive overrides, the BFM maneuvers, the
  stall/terrain safety, the landing flare, the loiter, the refuel track, the
  unconscious level flight, and the manual seam never touch the filter; no RNG.
- **G-aware flight (pilot smoothing P6, landed).** The behavior layer on top of the
  T3.1a G-LOC physiology (the plan's five, all pure arithmetic over the state — no
  RNG): the **moderation ramp** (the pilot's G tolerance eases from the
  skill-scaled onset — 0.70 − 0.3·skill of the blackout clock, so a top-skill pilot
  starts moderating at 0.40 — linearly down to the 3.5 g floor at full exposure),
  the **G cap** (`PilotControlShaper.CapForG`: the shaped command is bounded so the
  bank the flight model resolves stays within the tolerance — the same
  `atan2(cmd·v, G)` resolution mirrored in command space, re-asserted after the
  slew), the **headroom hold** (within 1.0 g of the threshold the command cannot
  deepen the pull), the **sustained-commit maneuver gate**
  (`Maneuvers.SustainedTurn`: the scissors family + the 180-degree reposition
  family do not start while exposure ≥ 0.50 of the clock; the short reflexes —
  the break, the pitchback, the guns defense — stay free), the **deliberate
  recovery** (exposure ≥ 0.75 with no inbound missile floors the tolerance and
  lets the τ = 2 s decay do the rest; a threat ends it; the 0.30 resume gives the
  hysteresis), and the **post-blackout cautious window** (3.0 s of reduced
  tolerance, threshold − 1.5 g, and no sustained commits — no instant re-entry
  into the commit that caused the blackout). The same window's **G-LOC falls
  51.35 → 23.56 per 100 aircraft-min (−54% — the first sustained elimination
  path**; saturation 10.8% → 9.0%, CRR unchanged within the re-pin margin);
  the ceilings re-pinned from the measurement. All constants in
  `Tuning.Pilot` (the P6 block), pinned by `PilotGlocAwareTests` (the law
  arithmetic, hand-computed) + `TuningRegistryTests`. The manual seam, the BFM
  layer's minimums, the safety overrides, the landing flare, the loiter, the
  refuel track, and the unconscious level flight are untouched (principle 4).
- **In-flight G moderation (the residual G-LOC fix, landed 2026-12-16).** P6's G cap
  governed the shaped command paths, but the BFM maneuver channel was the one writer
  that bypassed it (principle 4: the gate shaped a maneuver's *entry*; `StepManeuver`
  wrote the BFM law's turn command straight through) — and the residual epidemic lived
  there: post-P6 blackouts were maneuver-dominated (the tracer split of the
  22.0/100 aircraft-min baseline: CombatSpread 55.4% + Wingover 29.6% of all
  blackouts), each maneuver riding the 13 g instantaneous ceiling (~2× the 7–9 g
  threshold) for its whole committed window. The fix: `PilotControlShaper.CapManeuverTurn`
  bounds the maneuver's turn command by the same G-tolerance cap (`CapForG`), gated by
  the same moderation line — the BFM law is untouched, the deadband/gain/slew shaping
  stays off (a physiological limit, not smoothing), and below the line a single hard pull
  still flies free. Measured: blackouts **314 → 0** (the tracer's seeds 1000–1004),
  maneuver max G 13.00 → 9.11, the twitch meter's G-LOC axis 21.11 → **0.00**/100
  aircraft-min with saturation 9.24 → 4.89 — every axis improved or holding; the G-LOC
  ceiling pins to its true upper bound (0.0 — deterministic, so any blackout is a
  regression). **Principle 4's amendment:** the G cap now reaches the maneuver's *output*
  command (the "never alters a maneuver once flying" clause reverses for this cap alone —
  the law and the entry gating are untouched); documented as the post-epoch follow-up in
  pilot-smoothing-plan.md. The golden moves (`0d9478ef…` → `a4591039…`); mid-epoch, both
  cadences' pins carry the trips (the mission-kill accounting fix below rides the same
  commit).
- **The mission-kill accounting fix (landed 2026-12-16 — pre-existing since I1).** A hit
  that destroys a jet by losing its pilot / flight controls logs a `Crash` event (the I1
  design — not credited to the weapon's Pk as a shoot-down), but the shot recorders
  classified any jet-ending hit as a `Kill`, so the kill events and the kill records
  diverged. The fix: `DamageOutcome` (None / Shootdown / MissionKill) — `Lethality`
  returns the outcome kind and `Guns` / `MissileGuidance` record a Shootdown as `Kill`, a
  mission kill or a wound as `Hit` (the ground / ship resolutions keep their bool
  semantics). Record-only and proven neutral: the RNG draws are identical, the event
  stream is untouched, shot records are observer-only, and the validation harness's
  dead-weapon guard counts Kill + Hit alike (a reclassified mission kill stays a damaging
  hit). The consequence is the honest-lower Pk — a mission kill is a crash, not a
  credited shoot-down — which the mid-epoch pins carry.
- **The residual wag fix (landed 2026-12-17 — the pilot-smoothing epoch's last two
  L3 roots, found by hand-verification).** Two wags the epoch's filters did not
  reach: the **lead wagged after contact** and the **wingman wagged before contact**.
  The wingman's was the **deadband's discontinuity** (L4's law, P2's shaping):
  `PilotControlShaper.Shape` held heading *inside* the 2° band and fed the *raw*
  error to the P term *outside* it, so the command jumped 0 → `gain·deadband` the
  tick the error crossed the edge — a ~55° bank step at cruise; a formation slot's
  lateral offset subtends ~2° at range, so the wingman's station-bearing sat on the
  edge and limit-cycled a one-tick bank blip every ~7 s. The lead's was **L3's
  amplifier meeting the track's raw velocity**: the closing-speed proxy
  `a.Speed + 0.5·|v_target|` was a head-on guess that put the setpoint off the
  aircraft's own nose even on a collision course, and the lead term multiplied the
  track filter's ~800 m/s RMS velocity noise by tGo — tens of seconds at BVR — so the
  aim point swung tens of kilometres per tick. The fix (three parts, one unit): (1)
  the deadband is **continuous at the edge** — P and D act on `sign(err)·max(0,|err|−
  deadband)`, the previous effective error zeroing inside the band (no stale derivative
  kick); (2) the closing speed is the **geometric range rate** `dot(ownVel−targetVel,
  lineOfSight)` floored at 100 m/s (a collision-course target yields a setpoint straight
  down the nose); (3) the lead's target-velocity input rides its **own first-order
  low-pass** (`Tuning.Pilot.InterceptVelocityTau` 60 s, seeded **zero** on the first
  call / target switch — pure pursuit while the filter builds the lead), chosen from a
  τ sweep (lead bank reversals ~44/min → 1.3–7.2/min; 60 s at the knee). Measured (the
  meter's window, seeds 1000–1002, 867 aircraft-min): **CRR 12.05 → 4.31 (−64%)**,
  **setpoint jitter 5,282 → 1,809 m/s (−66% — the strongest single-axis fall the meter
  has seen)**, saturation 3.82%, toggles 5.01/min (−53%), G-LOC **0.0 holds**; lead
  jitter rises 37,013 → 130,441 m/s — the documented geometry-contamination path (the
  smoother intercepts fly longer BVR exposures with larger tGo; the coarse detector's
  ceiling re-pins, the fine guard is the setpoint). The golden moves (`a4591039…` →
  `a9e70b36…`); mid-epoch, both cadences' pins carry the trips. The same unit carries
  the damage-agility fix below (a second user report).
- **The damage-agility fix (landed 2026-12-17 — damaged jets evaded like pristine
  ones).** A damaged airframe's *maneuvering* ignored its damage: the roll rate, the
  bank-response lag, and the hard-G transient ceiling all read the pristine values, so
  a jet with a wounded engine / controls still out-turns and out-rolls a pristine one
  in a missile defense. The fix: one shared `Aircraft.DamageManeuverFactor`
  ((0.45 + 0.55·Integrity)·(0.5 + 0.5·FlightControls) — the structural ramp times the
  I1 controls ramp, 1.0 pristine) now drives `EffectiveMaxG`, the new `HardMaxG`
  (the pristine hard ceiling `min(MaxG·1.8, 13)` × factor², floored at 1 g — the
  old `min(EffectiveMaxG·1.8, 13)` let a 20%-integrity jet still pull ~9 g, the factor
  cancelling against the fixed cap), the roll rate (× factor), and the bank lag
  (τ = 0.15/clamp(factor, 0.25, 1)); `InstantaneousTurnRate`/`InstantaneousTurnRadius`
  read `HardMaxG`, so the `PilotEvasion` F-pole energy-escape check degrades with damage
  too. The existing thrust/drag/stall scaling already covers "fly slower". Measured
  (the damage probe): severe-damage max bank rate 5.00 → 3.21 rad/s, heavy → 3.57,
  moderate → 4.22; target peak G under missile flight severe 6.54 → 4.52, heavy 6.33 →
  4.29; damaged jets slower (severe avg 288 vs pristine 397 m/s) and die more (severe-band
  shot kill% 6.7 vs pristine 6.3). The golden moves with the wag fix (one combined
  unit — the matrix re-derivation is shared).
- **Su-27 Flanker — the 37th airframe, and the modern roster's new sixth Red type
  (landed 2026-12-18 — the user's request: the classic Flanker swaps in for the
  MiG-35).** `data/aircraft/su27.json` fields the 1980s baseline interceptor honestly:
  17 t over 62 m² (the Flanker family's wing, ~274 kg/m²), 2×AL-31F at the published
  afterburner figure (245 kN, T/W 1.47), 700 m/s, 18 km ceiling, 8.5 t of internal
  fuel, the N001-family radar at 100 km (between the roster's base-N001 MiG-29 at 70
  and the N001VE Su-30SM at 150), the OLS-27 at 10 km (the MiG-29's fit), the GSh-30-1,
  and the classic loadout — 6×R-73 + 4×R-27, the SARH BVR one generation behind the
  R-77 the Su-30SM/Su-35 field. Red's roster now spans the 70–200 km radar band with
  the Su-27 as the older-generation slot (the MiG-35's data stays in the roster — the
  hand-built fixtures still field it). The roster swap reshuffles the canonical battle:
  the golden moves (`0573163b…` → `56d1a500…`), the twitch window re-measures (CRR
  5.06 — ceiling 5.3; toggles 3.84 / transitions 0.786 — ceilings tightened to 4.05 /
  0.83; G-LOC holds at 0.0 — the FL400 fix carries over to the new roster), and both
  seed-pinned canaries survive un-repinned (SEAD 1006's kill chain, the three-Fox 18 —
  the Su-27's R-27 keeps Fox 2 in the field). The matrix legs are hand-built canonical
  engagements — untouched. The four gate tables take the entry (References / IrstData /
  GunData / ConventionalJets → 19) and the roster-count pins move 36→37; adding-content.
  md's aspect paragraph (stale at 34) comes current (37 = 7 anchored + 19 modelled +
  11 generic).
- **FL400 G-moderation extension (landed 2026-12-18 — the modern scenario's
  12,000/13,000 m deployment blacked pilots out).** The scenario altitude bump
  (baseAltitude 8,000 → 12,000 m, centerAltitude 9,000 → 13,000 m — ≈39,400 ft)
  exposed the two writer gaps the P2/P6 caps left open: the **saturated override
  writers** (the SAM break, the map boundary — `err * 2.5` straight to the rails,
  uncapped by the P2 design: "the deliberately aggressive overrides stay as they
  are") resolved against the instantaneous ceiling at deployment altitude — above
  a low-skill pilot's 7–9 g tolerance — and rode it until the exposure clock
  filled (probe: **13/13 blackouts**, seeds 1000–1002), and the **no-write state
  transitions** (a Reform wingman reaching its slot, the Loiter/Escort resumes,
  the JoinMateElement hand-off) froze the last hard pull on its old, higher
  tolerance while the tolerance decayed (the 13th: a frozen 0.171 command at tol
  8.10 while tol decayed to the 3.50 floor, g pinned 8.11 for ~4 s into a 5 s
  episode). The fix is behavioral only — `GLocThreshold` and the physiology
  untouched: `PilotControlShaper.CapOverrideTurn` bounds both saturated writers by
  the same G-tolerance cap (12/13 blackouts), and the `CapOutputTurn` output
  chokepoint re-asserts the cap on the live command once per tick after every
  writer has run (the stale-command case; the manual seam returns before it).
  Measured: blackouts **13 → 0** (seeds 1000–1002), the twitch meter's G-LOC axis
  **0.00**/100 aircraft-min, the ceilings re-pinned from the measurement (CRR 4.9,
  saturation 5.25%, toggles 6.15/min, transitions 0.91/min, setpoint 3,250 m/s).
  The cap is **not** a no-op at the matrix's 8–10 km deployments — the ~6 g
  lift-limit figure is the corner-speed one; at engagement speed q rises and the
  hard ceiling binds above the tolerance there too — so the 20-seed attribution
  (chokepoint disabled) splits the matrix shift cleanly: F22vSu35 +
  Fa18FvSurfaceGroup move on the chokepoint (both recover in band without it),
  F16vMig29 + SpitfirevBf109 on `CapOverrideTurn` (both stay out with it off) —
  all four canonical legs' subset pins re-derived from measurement (the nightly
  100-seed pins wait for the epoch boundary). The golden moves (`a9e70b36…` →
  `0573163b…`); the BFM regression test 2 is re-scoped (its old pass rode a
  boundary-ride G-LOC artifact — a 200 km box + a closure-based re-engagement
  assertion now); the SEAD canary re-pins to seed 1006 (a clean Blue-only kill
  chain — the documented RNG-stream re-pin policy).
- **The imperfect defender (N5, landed 2026-12-18 — the BVR realism fix: the
  defender's response was too clean and too perfect).** The endgame diagnosis
  (the BVR warning-window trace, F16vMig29 seed 1000): the realized BVR Pk was
  dominated by terminal-phase losses — on a beam aspect the missile's PN authority
  collapses to the `BeamAuthorityFloor` residual (~3 g at ~500 m) — but the warned
  defender entered Evade ~0.5 s after the cue and then flew a textbook-perfect break
  (a full-authority notch held at the exact beam, 8 g, sustained), starving the
  missile's guidance so it expired or missed close. Two levers, both measured re-pins:
  **(1) the seeker-active MAW gate** — `IncomingMissileOn` cued only a missile whose
  seeker is on (`MissileState.Seek`; N4's emission half): the launch-aim coast (1.2 s)
  is silent, so the warning starts at seeker activation, not at launch (trace: the
  merge-shot R-27s cue +1.3 s from launch now, +0.1 s before; BVR shots were already
  past activation at the band crossing, their cue time unchanged). **(2) the break
  scatter** — one seeded draw per inbound missile (`BreakScatter`; drawn by the
  `Pilot` from the battle RNG — the evasion layer stays RNG-free — skill-scaled by
  (1 − skill), the T3.1c precedent, skill ≥ 1 draws nothing): a **commit latency**
  (uniform [0, 1.5 s] × (1 − skill); the general hard-break defense flies meanwhile)
  and a **reference error** (uniform ±15° × (1 − skill); the threat reference is
  rotated about the aircraft before selection/step/fallback, so the flown aspect
  rides off the true line of sight — the notch holds its beam on the rotated
  reference, the residual closing speed keeps the PN law working). `Tuning.Evasion`
  holds the two new model values. Measured, honestly: the mechanism moves — the
  gate-vs-live cross-check's two AIM-120D head-on rows flip Miss → Hit / Kill at the
  merge geometries (the beam rows byte-identical: the defender never evades there, no
  draw, the stream intact) — but the 20-seed aggregate is reshuffle-dominated: the
  F-16 leg's AIM-120D Pk holds flat (0.117 → 0.118, 24/205 → 21/178), the F-22 leg's
  drops (0.168 → 0.097 — the stream shift + the commit-phase fallback's peak-G
  side effect — mean peak G 6.8 → 7.1, the effort term's input — + the low-count
  scatter); lever 3 (N5's label for it: raise beam authority) stays in reserve — and
  lands below as the seeker-lock model (decision point 9's refined form). The golden moves
  (`56d1a500…` → `d842147a…`); the twitch window re-measures (seeds 1000–1002, 891
  aircraft-min — CRR 5.82 / saturation 5.78 / toggles 4.52 / setpoint 3,352: the
  two-phase break adds a fallback→maneuver reversal and a sustained hard-break phase
  per engagement, all four ceilings loosened per the F2/F3 precedent; transitions
  0.777 + target switches 0.058 held; **G-LOC holds at 0.0** — the scatter does not
  reintroduce the blackouts); the head-on AIM-120D canary re-pins to seed 1032
  (mid-run of seven consecutive hitting seeds — the fly-out never moved, every
  swept seed's shot still fuzes inside the gate); both BVR legs' subset pins
  re-derived from measurement (F-16: the Blue kill rate + AIM-9X trips join; F-22:
  the TTFK trip returns, the AIM-120D flips under its floor and its anchor opens
  with it; the nightly 100-seed pins wait for the epoch boundary).
- **The seeker-lock model (lever 3, landed 2026-12-19 — decision point 9's terminal-
  guidance realism fix: the seeker's own lock problem replaces the uniform beam
  starvation).** N5's diagnosis had separated the two conflated halves: the ~3 g beam
  figure is *guidance* starvation, not airframe authority (the `maxTurnG` /
  dynamic-pressure channel was already honest and aspect-independent) — and the real
  mechanism behind the starvation is the seeker **losing lock**, not a uniform
  residual: a Doppler seeker discriminates the target on its range rate, and a held
  break drops the range rate into the clutter notch. `SeekerLock.Efficiency` models
  it: the lock ramps linearly on |range rate| against `NotchClosing` (120 m/s — the
  absolute-m/s band the ground radar's MTI notch precedent (`RadarPhysics.NotchWidth`)
  sets, widened for the missile's own terminal seeker). A **radar** seeker collapses
  to zero at the beam — a held perfect notch defeats the missile (the PN residual
  *and* the F2 lead bias starve together: `closing = max(lockEff × floor, −radial)`
  is effectively N × lockEff in the starved regime); an **IR** seeker has no Doppler
  gate and is notch-resistant, degrading only to `IrLockFloor` (0.85 — the T4.3(d)
  anchor: a defender does not notch a heat seeker). The lock is read on the **true**
  geometry at the terminal-seeker step (the capability limit the seeker set is set by
  the actual kinematics — the F1 gimbal's basis; deterministic, no noise flicker),
  midcourse datalink and pitbull pass full lock (the missile's own seeker is not
  tracking there), and the launch gate is untouched (T4.3(a)'s boundary — the gate's
  two-body check is the launch decision, not the seeker's problem). The model is pure
  arithmetic and consumes **no RNG** — every move is the changed fly-outs. Measured,
  honestly: the mechanism fires — the golden moves (`d842147a…` → `b6824b9b…`) — and
  the calibration was measured, not hand-set: N5's scatter notches (±15° reference
  error, ≈250 m/s residual closing) sit over the 120 m/s scale and **hold lock**,
  converting as before; only the perfectly-notched tail starves. The cross-check
  agrees: all six AIM-120D rows byte-identical (closing aspects hold lock; the beam
  rows were already OutOfEnergy — the missile expires on energy before lock is the
  discriminator), the three AIM-9X rows drift slightly (the 0.85 floor reshapes the
  close interactions when evasion swings the aspect toward the beam), no outcome
  flips, agreement holds 8/12. The 20-seed aggregate is reshuffle-dominated, as N5's
  was (F-16 leg: AIM-120D Pk 0.118 → 0.123 — the same 21 kills on 7 fewer shots;
  R-27 4/168 → 2/167; R-73 0 → 1/144; the guard set holds on all five entries, the
  anchor set grows three → four — the convergence-bound TTFK anchor opens at 375.4 s
  against its 400 s floor). Everything re-pinned from measurement: the golden, the
  F-16 subset pin, the cross-check baseline; the canaries survive un-repinned (the
  head-on AIM-120D seed 1032 + the SEAD seed 1006 canaries both still pass — the
  fly-outs they pin never moved); the nightly 100-seed pins wait for the epoch
  boundary.
- **Gate/fly-out loft consistency (decision 10 (c), landed 2026-12-20) — the no-escape
  two-body check now models the loft climb the fly-out actually flies.** The fly-out lofts
  (T2.1c: beyond 0.25 × MaxRange it climbs at `LoftAngle` through the burn, coasts in thin
  air, then dives onto the target), but the no-escape envelope did not model the climb — it
  integrated a direct lead-point flight the missile never flies, and it refused shots below
  the 37.5 km loft threshold, so in a gated battle the loft could never fire (gate and
  fly-out disagreed about loft; the gate won by refusing). `MissileIntercept.Intercept` is
  now loft-aware — the launch decision's own predicate and the live guidance block's climb
  override (`MissileGuidance`) — so the gate and the fly-out agree on the profile, and the
  gate no longer blesses a loft shot whose lofted fly-out overshoots: the loft-and-miss
  false positive retires. **Measured, honestly: a consistency fix, not an envelope
  extension.** The A/B probe through the real memoized gate (bvr-launch-profile-analysis
  §8) refutes the reach premise — the loft-aware envelope is neutral against the evading
  geometries (head-on 22.3 = 22.3 km, tail-chase 18.9 = 18.9, crossing 0.7 = 0.7) and
  *shorter* against a near-stationary one (88.9 → 70.7, −18.2 km): the gate's
  representative defender evades, where the loft's reach gain (§8's 60–75 km) exists only
  against a never-reacting target. The defender model stays conservative (evasion from a
  fixed reaction time); detection-gated defender evasion is a documented follow-up
  (decision 10), measurement-first. The gate consumes **no RNG** — every move is the
  changed shot set (the loft-consistent gate refuses some long shots the direct model
  blessed). The golden is unchanged (the loft-consistent gate flips no launch decision in
  the canonical battle). The subset pins re-derive from the 20-seed found set (F-22: the
  AIM-120D guard + anchor and the R-77 guard re-close — refusing the overshooting loft
  shots lifts the survivors' Pk — five standing trips hold; F-16: guards hold, the
  convergence-bound TTFK anchor re-closes; the nightly 100-seed pins wait for the epoch
  boundary). The memo key now mixes `LoftAngle` + `MaxRange` (the T4.1(f) stale-entry
  rule — a loft-only mutation must hash differently). Test fixes: the stealth fixture
  moves under the built-in ARH's 7.5 km loft threshold, and the twitch window re-pins
  (lead jitter 137,000 → 192,000, setpoint 3,520 → 3,820 — the geometry-contamination
  loosening, the wag-fix precedent; measured lead jitter 182,667, setpoint 3,638 on seeds
  1000–1002).
- **Decision hysteresis (pilot smoothing P4) — measured, untriggered.** The plan's
  last conditional unit: a target-selection dwell, a `DisengageWarranted` hold, and
  a launch-gate quality low-pass, each gated on the meter showing decision chatter.
  P6 raised the state transitions (0.793 → 0.895/min — the maneuver gate changes
  when states start/stop, not decision chatter), so the meter gained the trigger's
  missing half — a target-switch leg (net committed-target changes; reform excursions
  counted, the first acquisition and a same-target re-acquisition not; ceiling 0.08
  from the measured 0.073/aircraft-min) — and a scratch probe measured the other two
  mechanisms: the C7 scan ripple reaches the launch gate 0.6% of the time
  (`ConfirmationFactor` already absorbs a held track), same-target re-attacks ≤ 30 s
  are 5/124 and legitimate (missile-evasion cycling or the 45 s timeout), and the
  reaction gate already re-validates a pending disengage on expiry. No mechanism
  landed — building all three would add disengage latency for zero measured benefit
  (D4's over-gating warning); the target-switch metric + its ceiling stay as the
  durable guard. Test-side only: no Core change, golden unmoved.
- **Identification & ROE (I3, landed — opt-in).** With the IFF model on (`Scenario.Iff`,
  default off), every contact also carries the **identification** the observer derives —
  `SensorSystem.Identify`, a pure, RNG-free, sensor-source-independent function of the
  target's `Classification` (Military / Civilian), faction, and IFF state (`Aircraft.IffOn`
  + `AircraftModel.HasIff`): civilian traffic is `Neutral`, the other coalition is `Hostile`
  (the enemies-only invariant), a same-coalition airframe is `Friendly` when its IFF answers
  and it is equipped, else `Unknown`. It rides the track (a coasted contact keeps it) and the
  data link. The squadron's `Roe` (HostilesOnly / WeaponsFree) decides — on that identification,
  via `RoeRules.Permits`, the single predicate both the pilot's targeting gates and the weapons
  release gates read — which contacts may be engaged: Hostile always, Friendly never (you do not
  shoot your own on a known track), Unknown / Neutral only under WeaponsFree. `CivilianSpec`
  fields the traffic (no pilot — a fixed transit — no weapons). A release at a non-hostile logs
  `RoeViolation`; a same-coalition hit logs `Fratricide` (both appended after `Sunk`). **Off
  (the default — every existing battle) the picture stays enemies-only and the gates are the
  bare faction checks, so the golden is unchanged by construction.**
- **Horizons.** Ground radars have a radar horizon (`GroundSensorSystem.RadarHorizon`),
  and since H1 so does air-to-air: the air sensors gate every line-of-sight sensor (radar,
  visual, IR lock, IRST) on the same curvature geometry — horizontal distance (X4), MSL
  altitudes — beside the terrain march (kept separate: the horizon is the global limit, the
  march is local obstruction). In the current battles the air-to-air horizon never binds —
  the AI's 500 m floor keeps it ≥ 184 km, above every radar range but the Su-35/Typhoon
  (185–200 km), which never held a low-altitude geometry — so it is latent fidelity, pinned
  by test (the golden is unchanged; all four canonical scenarios byte-identical pre/post).
  Missile-approach warning is a 7 km true-range
  band (`Tuning.Ew.MawDetectionRange`) — a sensor model, not a leak — **and, since N5, a
  seeker-active gate**: `IncomingMissileOn` cued only a missile whose seeker is on
  (`MissileState.Seek`), so the warning starts at seeker activation (the launch aim's 1.2 s
  coast is silent — a coasting missile emits nothing a passive MAW can hear), not at launch.
  Bombs — which never leave Coast — are consequently never MAW-cued (an unpowered weapon
  emits nothing; a falling bomb is an RWR/pilot cue, not a missile-approach warning). The
  band still does not vary by missile type, weather, or the airframe's own sensors (TODO
  N4's remaining realism half).
- **Weather is a volume too (H2, landed).** On top of the scalar presets (clear/overcast/
  storm, the time-varying variants, the spatial front/shear — which scale sensor ranges and
  the Pk weather term statistically), `Weather.CloudCells` are discrete cloud volumes
  (cylinders: center, radius, base, top) that **occlude** the optical/IR sensors —
  `OpticallyBlocked` is exact segment-vs-cylinder geometry, a visual/IR-lock/IRST ray through
  a cell (or ending inside one) yields no contact, radar is all-weather and passes through;
  an existing track coasts as it does for terrain masking. The wind drives **turbulence**:
  the sampled snapshot carries a deterministic gust vector (pseudo-noise over position and
  time — the C7 golden-ratio trick, no RNG) that rides the flight model's air-mass drift.
  Cold, moist air **icings** the airframe (`IcingFactor` scales thrust — a minimal continuous
  model; an accumulating ice state is a documented follow-up). Every mechanism is inert under
  clear weather (no cells, zero wind, warm and dry): the canonical battles (all Clear) are
  bit-for-bit the pre-H2 simulation, the golden unchanged by construction, and no built-in
  preset ships cells. The weapon rides the same geometry (H3, landed): an IR missile's own
  seeker is gated by `OpticallyBlocked` on the missile→target ray — a cell on the ray blinds
  the seeker, the missile coasts on its last velocity through the existing fallback, and the
  clear ray re-acquires it through the stale-track reset; radar seekers are all-weather and
  pass through. A shot through cloud degrades measurably; clear-weather baselines are
  unchanged.
- **Damage** is `Integrity` + subsystem health (I1, landed): every damaging aircraft hit
  rolls a **location** (engine / radar / controls / pilot, `Tuning.Subsystems` weights) —
  the struck subsystem takes the damage on top of the structural channel, and subsystem
  loss fires its mission effect (radar kill → dark + no radar-guided shots; engine loss →
  glide-home or eject; controls/pilot loss → crash; pilot injury → G/SA penalty), with
  subsystem-named `Damage`/`Ejected` events. A mission kill (the controls/pilot loss)
  records as a `Hit` in the shot records, not a credited `Kill` shoot-down
  (`DamageOutcome` — the record follows the outcome kind; the 2026-12-16 accounting fix
  made the two kill streams agree — see the bullet above). Partial damage is a ramp (a
  wounded engine makes its share of thrust, a wounded radar sees less). Ships are armed and damageable
  (I2, landed — decision 6 resolved): hull `Integrity` + area-defence SAMs (the SAM-site
  pattern on a hull — own radar picture, launch gate reads the estimate), detectable as
  sea contacts off the aircraft's own radar, and sinkable by an anti-ship warhead inside
  its lethal radius — an unarmed or sunken ship stays dark and silent (no RNG draws, so
  the golden is unchanged).
  Per-airframe subsystem vulnerability is a documented follow-up (a data unit, not the
  model).
- **Flight** is an energy model in `FlightModel.cs` (sustained/instantaneous turn,
  excess-power + zoom climb, roll channel, stall, fuel, terrain). The climb resolves
  against two bounds (the 2026-12-27 zoom-climb fix): the sustained surplus `(T−D)·v/(m·g)`
  *and* a zoom bound — kinetic energy converted to altitude, `C ≤ v·[(T−D)/m +
  (v−stall)/dt]/g`, limited so the bleed never drops below the stall floor. In a G-limited
  turn the sustained surplus is ~0 and only the zoom bound carries the climb (the
  wingover/immelmann/yo-yo family's KE→PE funding; the integration charges the climb its
  gravity cost, so the funding is exact, not a gift). Mass is a state (G3): derived
  from the baseline minus burnt fuel minus spent stores, TSFC-driven burn, stores add drag
  area — a jet turns better as it burns down; airframe RCS is aspect-aware across the fleet
  — 25/34 carry front/side/rear anchors (the 7 sourced stealth/semi-stealth sets + the 18
  conventional jets' 0.5/1.5/0.8 model) and 9/34 (the WWII props + the fictional Fencer) are
  explicitly `generic` (G1); 17/34 define IRST range (G2).

## Support aircraft: AWACS & aerial refueling (K1, landed)

The first Phase 8 unit — airborne C2 and logistics, modeled the way decision 7 said: a
**role-tagged `Aircraft` first**, no new entity kind, no new C2 system. `AirframeRole`
(`Fighter` / `Aew` / `Tanker` — the loader's optional `"role"` field, `Fighter` the
default, so all 34 pre-K1 airframes are unchanged) gates what the airframe *does*, not
what it *is*. Two new data files, published figures, `"generic": true`: the **E-3 Sentry**
(450 km radar + the faction data link, weaponless) and the **KC-135R Stratotanker**
(90.7 t fuel, 8 t reserve, weaponless).

- **AWACS = a big radar + the link that already exists.** The data link is faction-wide,
  so an E-3's tracks ride the same share path as any fighter's — no C2 entity, no new
  system. Measured (seed 1003): at 200 km an F-16 receives the E-3's shared MiG track
  (quality 0.38, the range ramp) at tick 0 while the E-3's own detection is 0.75;
  without the E-3 the F-16's contacts stay zero all window. The E-3 under Engage stays
  `Loiter` with no target — detection is not latching (the acquisition discipline gate);
  its `weaponsExpended` RTB trigger and leader-resume are Fighter-only role gates.
- **Refueling is pure state.** `Refueling.Step` is tick step **7b** — after the physics
  (the positions are the ones just flown), before the weapons (a jet that tops off does
  not flame out mid-engagement on the same tick): same-faction tankers above their own
  `FuelReserve` transfer `RateKgPerSecond × dt` (30 kg/s — a full F-16 tank in ~100 s,
  a real commitment), shared evenly among the receivers inside the 150 m `Envelope`,
  each capped by headroom + offloadable, clamping exactly to `FuelCapacity`. No RNG, no
  events — the transfer conserves fuel exactly (the tanker's loss exceeds the jet's gain
  by the combined burn).
- **The tanker flies a racetrack**, not a loiter circle: 40 km legs joined by 180° turns
  at π/75 (2.4°/s) — re-derived from measurement: the standard-rate π/60 saturates the
  KC-135's sustained-turn floor at cruise (n = 1.46 > 1.44) and bleeds it to a stall;
  π/75 (n = 1.32) holds 198–200 m/s through the whole 75 s turn.
- **The diversion is a formation act.** A Fighter-role jet below the distance-aware bingo
  level (`BingoFuel` = dist/speed × MilitaryFuelFlow + FuelReserve) diverts to the
  nearest friendly tanker inside the 150 km `DiversionRange` instead of returning to base
  (`PilotState.Refuel`, between RTB and attack in the urgency ladder; support roles never
  divert). The approach is a two-phase law: a braking-curve dash outside a derived gate
  (the 0.9 m/s² deceleration the speed plan assumes — conservative against the measured
  idle bleed, so the jet arrives matched or slightly cold, never hot), a terminal distance
  P-loop inside it (80 m hold point astern — the boom position in effect), with a
  turn-energy throttle so the jet can turn with the tanker. Exit is idempotent (re-arms
  the same decision only, never resets the reaction timer). The 150 m envelope is a
  **documented playability divergence** — a real boom connection is a ~10–30 m formation
  act, but in-sim aircraft fly at combat speeds.
- **Golden preserved by construction:** no canonical scenario fields support airframes,
  no pk data moves, the tick step is inert without a tanker — `cb99fcb5…` holds. Scenario
  fielding of the E-3 / KC-135R is a deliberate follow-up unit (it would move the golden).
  Measured end to end (the `TankerTests` dash-in fixture): a fuel-critical F-16 (500 kg)
  12 km astern diverts in ~2 s, arrives matched at ~690 s, tops off (~2 557 kg) by ~908 s,
  and resumes Engage by ~910 s; a leg-end turn can throw the receiver out of the envelope
  (the approach law re-intercepts and the top-off completes a turn later — a measured
  behavior, banded in the test, not a defect to chase here).

## Scenario editor (K2, landed)

The second Phase 8 unit — build a battle in the browser instead of editing JSON by hand.
**The format** is `ScenarioLoader` in Core: `ScenarioFile` + nested `*File` types (plain
data, zero NuGet), split into `LoadJson` (parse + structural validation), `Resolve` (bind
names against the caller's roster/catalog/maps — the parse is name-free, so one file
resolves against any catalog), and `ToJson` (write with nulls omitted, empty lists as
`[]`, positions as `[x, y, z?]`). The read side follows the `MapLoader` family's options
style, the write side the `ReplayFile` family. **The editor** is web-only: `ScenarioEditor`
(squadrons / civilian traffic / ground units / ships, add/remove, screen-constant
altitude-compensated hit-test, drag clamped to the map) + `MapProjection.Unproject` (the
ground-plane inverse of the projection) + the viewer's Edit mode (drag units on the
isometric map, per-unit property panels including the loadout override, waypoint placement,
Run / Export / Delete). The editor owns its missile catalog (`BuildScenario(area,
catalog)` — both sides of a round-trip field the same one); headings are degrees in the
editor, radians in the spec. **The boundaries are the spec's:** weather is not
editor-settable (the presets have no stable identity), and `TargetId`/`EscortId` order
fields are not representable. **Acceptance — the round-trip:** export → parse → resolve →
build → the same `BattleFingerprint.Of` (tick-0 and after 500 ticks) for Skirmish,
ModernBattle, a hand-built full-surface scenario, and the editor's own state; an exported
scenario runs in the viewer through the same `BattleRunner`/`MapRenderer` path (the
preview frame is synthesized from the editor state, never a second rendering path).

## Campaign persistence (K3, landed)

The third Phase 8 unit — missions that remember. A **campaign** is an ordered list of
missions plus the squadron state that persists across them, and the model is **hard
attrition** (the decision for this unit): everything carries as-is — composition, fuel
burn, stores, structural + subsystem damage, pilot skill — airframes destroyed are lost
for good, landed survivors return exactly as they landed; squadrons with no record field
fresh (the reinforcement path), and ground units / ships / civilians are base deployments
that field fresh every mission. **The model** is `Campaign` (name + missions + squadron
records) / `CampaignSquadron` (the key — faction + name — the survivors + the cumulative
loss counter) / `CampaignAircraft` (the per-airframe state) / `CampaignMission` (the
factory name + seed + map + the bound `Scenario`); `Campaign.Capture(sim)` replaces every
squadron in the battle with its survivors. The overlay is `Scenario.Build`'s optional
campaign parameter: the record's presence is the switch (an empty survivor list = wiped,
stays wiped), the spawn convention (start + formation offset, heading at the enemy, cruise
speed) stays the scenario's, and the spec's Count / Loadout / Skill yield to the record —
with no campaign the build is byte-for-byte the pre-K3 one. **The format** is
`CampaignLoader` in the `ScenarioLoader` family's style (LoadJson / Resolve / ToJson; the
mission factories are the same names the terminal's `--scenario` takes; a null loadout
materializes as the airframe default — the K2 semantics). **The runner** is
`CampaignRunner.Run`: missions flown in order, each built with the campaign's current
state, flown to `BattleOver` or a 45 000-tick cap (the validation harness's longest),
captured back into the campaign — deterministic: the same file + rosters + catalog + maps
rebuild the same trajectory, mission for mission (the campaign's replay record). Core-only
this unit: the campaign file is the shareable artifact decision 8 gates K5 on; terminal /
web play is a follow-up.

## After-action review (K4, landed)

The fourth Phase 8 unit — what happened, and why. The **after-action report** (`AarReport`
in Core) is a pure observer over the battle: the headline (label, seed, duration, battle
over, result), the outcome measurement, the resolved kill timeline (`AarKill` — every
kill-outcome shot, its participants resolved to names — the callsign / unit name, a
defensive `#id` when unresolvable), and the event stream as a point-in-time snapshot. It
reads the state and the diagnostic records (`ShotRecords`, `Events`), never mutates, never
draws randomness — the same contract as `Shot` and `BattleFingerprint` — and its stats
layer **reuses the validation harness's own measurement** (`EngagementOutcome.FromSimulation`):
kills / crashes / landed / flying per faction, ground kills / ship sinks, per-weapon Pk +
gate agreement, the exchange ratio, the first-kill time — tallied from the shot records,
not parsed from the display-only event messages (a bullet hit raises no event, so gun Pk
would be unobservable from the stream). The unit's decisions: the timeline model is this
report (the plan's "cheap" reading — the frontend backlog's scrubber / slow-mo vision needs
replay snapshots the forward-only sim doesn't have); the surface is Core + the web panel
(the viewer is the only real UI front-end — K2 set the precedent); view-only — no file
format (the ACMI export carries the raw record for sharing / watching). **The web panel:**
`BattleRunner.BuildAar` is the seam (the view never touches the sim — the same contract as
`BuildFrame`), and the event-line formatter is `BattleRunner.FormatEvent` (the HUD log and
the AAR timeline share one line, invariant culture). The viewer's review overlay opens from
the result banner when the battle is over, built once on open (the battle is frozen),
cleared on restart: the result, the losses, the weapons table (shots / damaging hits /
kills / Pk / the gate column), the kill timeline (time · weapon · launcher → target, the
decoy flag), and the event stream with a type filter. One sim addition:
`BattleSimulation.Seed` — inert battle metadata (the ctor argument, stored; no tick path,
no RNG draw, no outcome reads it).

## Manual flight seam (M1, landed)

The manual-flight seam — the prerequisite for the Windows cockpit track (its W0) and the
shared base the iOS plan consumes (`frontend-shared-core.md` § M1, the canonical spec).
**A jet under player control flies on the player's commands through the same flight model
and the same honest weapon gates as an AI jet, while the AI state machine and its
collaborators stay silent on it.** **The seam:** `ManualInput` (the player's flight
commands per manual jet — turn / climb / roll / throttle / afterburner, raw commands in
the sim's conventions) assigned to `Pilot.Manual`; `ManualCommandKind` (FireGun /
LaunchIr / LaunchSarh / LaunchArh / CycleTarget / DeployCountermeasures) queued via
`Pilot.QueueCommand`. A non-null `Manual` takes the jet after the alive/landed retirement
check: the manual path writes the same control channels the AI's decisions do (so
`FlightModel.Step` flies the jet through the identical physics path — weather, terrain,
stall, fuel), keeps the emission discipline, and executes the tick's queued commands; the
state machine never transitions, no auto-launches, no evasion, no radio, no G-LOC / SA /
reaction gating. Takeover supersedes the AI's in-flight work (the `OnNewOrder` discipline);
release hands the jet back and drops the pending commands. Selection and Fox resolution
are honest: `CycleTarget` walks the jet's own contact picture (ascending id — the
deterministic order the log replays), a Fox command picks the first air-to-air type of
that number the loadout carries (FoxNumber 1 = IR, 2 = SARH, 3 = ARH; ARMs / bombs /
anti-ship excluded; ties break on launch range then name). The manual countermeasure
deploy is the automatic burst's geometry / seeker model with two deliberate differences:
no range gate (the player decides when to dispense) and no one-burst-per-missile latch (a
failed burst may be retried). **The input log:** `BattleSimulation.InputLog` — a sparse
per-tick record (one entry per tick that carries player intent: flight snapshots of the
manual jets including the explicit release off-records, the queued commands, the squadron
orders), snapshotted centrally at the tick start before anything reads it; squadron orders
ride `Squadron.SetOrder` (the canonical order API — the terminal's and the web's order
channels land in it for free; skipped before the first tick, the scenario's initial orders
are part of the scenario). `ApplyInputs` re-applies an entry at the tick boundary it was
issued; the terminal's `--replay` loop feeds the log back tick for tick and the
fingerprint verifies the rebuild. **The format:** `.acrep` bumps to version 2 — the
`Inputs` list rides along (enums as readable strings), the loader validates every entry
(tick ≥ 1 and unique, ids ≥ 1, throttle 0..1, order squadron + point triple), and a
format-1 file fails loudly rather than being misread. AI-driven battles never write to
the log — the snapshot early-outs, `TickCount` is inert metadata — so the golden holds by
construction. The front-end tracks build on the landed seam: the cockpit writes
`ManualInput` + queues commands; the recording / replay plumbing already exists.

## Windows cockpit skeleton (W1, landed)

The first unit of the Windows cockpit track (`windows-cockpit-takeover.md`) — the app
skeleton on the canonical tick loop, the Modern roster battle with the seed + full-roster
airframe pickers, take-controls on one jet, and HUD v1. **The shared library landed
first** (`src/AirCombat.Frontend.Shared`, plain `net10.0`, the contract in
`frontend-shared-core.md`): `TickLoop` (the fixed 0.1 s display-link accumulator — the
interpolation factor, the backlog-drop death-spiral guard), `HudMath` (the heading/scope/
tape geometry), `HudModel` + `HudFrame` (the per-render-frame snapshot — a pure observer:
honest contacts only, the ascending-id order the log replays, display units, stores with
Fox numbers, EW warnings, the event ticker), and `GlyphFont` (the procedural 5×7 HUD face
— no asset pipeline). **The app** (`src/AirCombat.Windows`, MonoGame WindowsDX,
`net10.0-windows` with `EnableWindowsTargeting`): the menu (seed picker, airframe picker
over every type in `data/aircraft`), the flying state (T take / Y release / P pause over
the M1 seam), the thin W1 keyboard mapping (W2 replaces it with the shared gamepad
mapper), and the HUD v1 renderer — horizon + tapes, honest scope, gunsight, stores/fuel,
RWR/MAW lamps, ticker. **The decisions:** the picker fields the picked airframe as an
extra Blue squadron on `Scenarios.ModernBattle`'s mutable spec list (no Core changes);
no `.acrep` export UI in W1 (the terminal replayer can't rebuild the cockpit's scenario —
the M1 input log records automatically; the export/verify UI is a later milestone).
**Honest verification limit:** the app is compile-verified on Linux (reference
assemblies, 0 warnings); its runtime — the window, the DirectX backend, the pixels — is
a Windows-host concern. No Core code touched: the golden holds by construction.

## Windows cockpit controls (W2, landed)

The second unit of the Windows cockpit track (`windows-cockpit-takeover.md`) — the shared
input mapper, the XInput gamepad, and the remap screen, in three commits. **The shared
mapper** (`src/AirCombat.Frontend.Shared`, 58 new tests): `ControlSlot` (the device-neutral
slot vocabulary — no MonoGame/UIKit/key types), `InputSample`, `ManualAction` (+ the
axis/hold/press/rate kind helpers), `InputBinding` / `BindingProfile` (the binding model,
the `XInputDefault` preset, the strict hand-editable JSON round-trip — malformed or unknown
names throw), `AxisFilter` (center/gain/clamp/dead-zone/smoothing shaping — stateful,
dt-aware), and `InputMapper`: the source-agnostic `ManualInput` producer the two-consumer
rule names (gamepad first, CoreMotion tilt later — iOS adopts the same slots). The mapper
is pure — it never touches the sim or `Pilot`, producing `ManualInput` + command/app edges
per frame for the front-end to apply. **Axis full-scale is the sim's own constants**
(`BfmController.MaxTurn` / `MaxClimb` / `MaxRoll` — one source of truth; W1's keyboard
values stay as the digital fallback's conservative deflections), and calibration scales the
command, not the ceilings. **The Windows glue:** `GamepadInput` (the thin XInput polling —
the only place a MonoGame input type is touched; MonoGame's sticks are already +1 = up/
right, matching the slot convention, so the raw values pass through with no inversion),
`CockpitGame` with gamepad-priority / keyboard-fallback source selection (both routes ride
the same M1 seam; the attached `ManualInput` follows the active source, so an unplugged pad
hands the jet to the keyboard rather than flying it hands-off), and `VibrationController`
(gun rumble, launch transient, directional MAW buzz off the HUD's honest EW bearing,
kill/crash confirmation — provisional platform-side; W3 canonicalized the event→cue mapping
into the shared library, `859d193`). **The remap screen** (`RemapState` + `RemapStore`): the editable
binding-profile settings screen — a cancel-safe working clone of the live profile, the
"press any control" capture, reset-to-defaults, and the per-user JSON in
`%LOCALAPPDATA%\AirCombat` (the read-only asset tree stays discovered beside the exe; a
broken file fails loudly on the screen instead of silently dropping bindings). **The
decisions:** keyboard stays platform-side (the mapper targets the rule's named sources);
the sign convention is platform-glue-normalized with the binding's `Invert` flag owning any
flip. Same honest verification limit as W1: compile-verified on Linux (0 warnings); the
runtime — window, XInput, motors, settings file — is a Windows-host concern. No Core code
touched: the golden holds by construction.

## Windows cockpit sound (W3, landed)

The third unit of the Windows cockpit track (`windows-cockpit-takeover.md`, 2026-12-14,
`859d193`) — the shared audio synthesis + the canonical event→cue mapping, and the XAudio2
playback bridge. **The shared library** (20 new tests, 132 project total): `WaveformSynth`
(procedural 16-bit mono PCM — engine, wind, guns, whoosh, explosions, warning tones;
deterministic per sample rate + parameters, platform-agnostic), `CockpitCues` (the per-frame
cue frame — motor drive + audio cue state; every field an honest observer of the player's own
picture: own command edges, the held trigger, the HUD frame's EW warnings, the sim's event
log), and `CockpitCueMapper` (the single source of truth for battle condition → cue — audio
and haptics consume the one frame, so they stay in lockstep and the mapping is tested once).
**The Windows glue:** `CockpitAudio` — the thin MonoGame/XAudio2 bridge (looped engine/wind/
RWR-warning layers driven by throttle/airspeed/EW state, the gun burst cadence, launch/hit/
kill/radio one-shots), and `VibrationController` reduced to a consumer of the cue frame — W2's
provisional event→cue mapping canonicalized, as W2's decisions promised. **The decision:**
endpoint selection (the plan's decision #6) deferred to a spike — playback rides MonoGame's
default device, which follows the OS default (so W5's TV/HDMI route works out of the box);
NAudio vs hand-rolled enumeration tracked in TODO.md. Radio chatter stays the W1 ticker + a
blip cue; TTS is backlog. Same honest verification limit as W1/W2: compile-verified; the
runtime (XAudio2 playback, devices) is a Windows-host concern. No Core code touched: the
golden holds by construction.

**The follow-up (landed 2026-12-14): endpoint selection (decision #6) wired.** The spike's
verdict (NAudio 2.4.0; runtime-verified on the dev host — 3 endpoints enumerated, per-endpoint
+ simultaneous dual-endpoint playback all PASS) became the backend: `CockpitAudio` now plays
through one NAudio WASAPI output on the user's chosen render endpoint. The mix DSP moved to the
shared library too — `CockpitMixer` (looped layers with resampling + one-shots with the
dogpile guard + the clamped sum; 19 tests) — and the choice + fallback rule with it
(`AudioEndpointSettings`: the saved endpoint, else the system default; 11 tests). The settings
screen grew an audio output picker (menu `O` / gamepad `B`; `audio.json` beside `bindings.json`);
a device that dies mid-flight is rebuilt chosen→default, and no endpoint at all = a silent
flight, not a crash. Fast suite 1,554 green; build 0 warnings; no Core code touched.

**The revoice (landed 2026-12-14 — Track A of the cockpit-realism plan): the engine bed.** The
WWII feel had a precise diagnosis: the single `WaveformSynth.Engine` bed was a pure 110 Hz
triangle+saw hum with ±0.5-semitone pitch across the whole throttle — no spool, nothing above
~500 Hz. It's retired for three shared synths: `EngineRoar` (low-passed noise rumble + an
aperiodic amplitude wander, crossfade-looped), `EngineWhine` (~2 kHz blade-passing stack — the
turbine character; the tests pin its dominant frequency > 1 kHz, the explicit "not a WWII hum"
pin), and `EngineProp` (the old hum's descendant: a 100 Hz drone + a baked-in ~12 Hz prop chop —
D3's era-correct bed). `CockpitAudioLayer` splits `Engine` into the three; the bridge picks per
airframe off the existing `AircraftModel.Propeller` field at battle start (8 props / 28 jets —
zero new data, zero Core changes); jets spool the whine steeper than the roar (rate 0.7→1.6 vs
0.85→1.25) with a gain-only AB roar boost (D2), props ride one RPM curve (no AB branch).
Frontend.Shared 241 → 247; build 0 warnings; no Core code touched — the golden holds by
construction.

**The de-chug (landed 2026-12-14 — hand-verification iteration 1).** The first flight caught two
faults: a "choo choo train" rhythm and a high pitch that didn't belong. The chug was structural:
the wind layer still looped with W3's fade-to-zero edges — a ~2 Hz dropout toward silence every
loop (measured: quietest 10 ms window at 54% of the middle's level) — and the shared `LoopedNoise`
crossfade halved the power at its midpoint (blending two independent noise realizations), putting
a once-per-loop dip in every noise bed. Fixes: a **power-preserving crossfade** in `LoopedNoise`
(the blend divided by its own RMS factor), `Wind` rebuilt on it (RC-derived cutoff), the roar's
periodic 4 Hz sine undulation replaced by an **aperiodic noise wander** (±6%), the roar's two
cascaded poles actually applied, and the whine demoted (gain 0.03→0.22, base 1.6 kHz — the "high
pitch" was a co-lead tone where a turbine character belongs). `ApplyEdgeFade` is deleted (a
demonstrated loop defect — the iOS bridge shouldn't inherit it); the wind test's edge-fade
assertion becomes a no-seam-dropout pin (old buffer 0.54, new 0.91, threshold 0.7). Frontend.Shared
247 green; the Core/MapGen/Terminal/Web legs are host-blocked here (SAC, assemblies untouched by
the fix) — CI is the gate.

**The throaty prop (landed 2026-12-14 — hand-verification feedback).** The props read too clean.
Throatiness lives in the exhaust's low-mids: a **200/300 Hz throat** (2nd/3rd harmonics — whole
cycles per second, so the loop + chop envelope stay untouched) joins the 100 Hz body (rebalanced:
sub 0.28, saw 0.40, triangle 0.24, throat 0.18 + 0.10); the **exhaust rasp doubles** (weight
0.10→0.20) with its low-pass dropped 900→600 Hz (rasp, not hiss); the chop noise rides 0.35→0.40.
The 12 Hz putt-putt is unchanged. Pins re-measured: chop swing 4.87→4.96×, low-band 0.90→0.89
(far above the 0.6 pin). Frontend.Shared 247 green; build 0 warnings.

**The slower chug (landed 2026-12-14 — hand-verification feedback).** The prop noise cycle read
too fast: the chop was baked at 12 Hz and the bridge's rate scaling (0.85→1.35) put the perceived
chug at 10.2→16.2 Hz — a fast flutter. `PropChopHz` 12→8 (whole cycles per second — loop + envelope
stay seamless; perceived range 6.8→10.8 Hz). The chop pin's shape is unchanged (20 ms window still
inside one ~125 ms period); swing 4.96→5.00×. Frontend.Shared 247 green.

## Windows cockpit 3D chase view (W4, landed)

The fourth unit of the Windows cockpit track (`windows-cockpit-takeover.md`, 2026-12-14) —
phase 1 of the shared 3D-view concept (`frontend-shared-core.md`), the shared library first
per the two-consumer rule. **The shared library** (39 new tests, 162 → 201 project total):
`TerrainSampler` (the web viewer's bilinear `HeightAt` lifted byte-for-byte — the square-grid
assumption is the original contract), `TerrainPalette` (the elevation ramp as RGB bytes,
byte-identical to the web's `TerrainColor`), `ChaseCamera` (exponential smooth-follow with
speed-scaled back-off/height/look-ahead + `ClampAbove`/`Snap`), and `ViewFrame`/
`ViewFrameBuilder` — the honest 3D picture: the player jet blends the sim's `PrevPos`/`Pos`
by the tick loop's `Alpha` (the factor was carried for exactly this), contacts keep two
time-stamped generations of sensor estimates with a freshness rule (a generation rolls over
only if observed within 1.5 ticks — dropout/reacquisition snaps to the fresh fix instead of
sliding from a stale estimate). **The Web switch-over:** Web references Frontend.Shared, its
local `TerrainSampler` deleted, `TerrainSurface.TerrainColor` now formats from the shared
palette — byte-identical output, pinned by the existing Web tests. **The Windows glue:**
`View3D` (MonoGame `BasicEffect`, no content builds — vertex colors only, the
no-asset-pipeline rule holds in 3D too): the camera-snapped world-anchored terrain patch
sampled from the sim's own `ITerrain` + the shared palette, the procedural jet (diamond
fuselage, swept wings, canopy), contact darts colored by the track's `Identification`, and
tracer/missile streaks within visual range of the player (a physical-visibility convention,
not a track feed — the tactical picture stays strictly the sensor's). Wired into
`CockpitGame`: **V** / **DPadLeft** toggles the view mid-flight (both free in the XInput
default profile), the camera snaps on toggle/launch and clamps above the sim's terrain, and
the HUD stays the default view (phase 1 is pure 3D — no overlay). Honest sensing holds at
the pixel level: the camera rides the player's own jet, the darts are the jet's own picture.
**Terrain reality check:** `Scenarios.ModernBattle` maps to `FlatTerrain`, so the cockpit's
battle is flat until a map with elevation loads — the machinery + tests cover the
loaded-map path; the map picker stays backlog. Fast suite 1,593 green; build 0 warnings;
runtime verification = compile-verify (the host's Smart App Control blocks freshly built
exes — the W1–W3 precedent); no Core code touched: the golden holds by construction.

## Windows cockpit second screen (W5, landed)

The fifth unit of the Windows cockpit track (`windows-cockpit-takeover.md`, 2026-12-14) —
decision #5's mechanism: one **borderless window spanning desktop+TV** with two viewports,
the HUD on the desktop monitor, the 3D chase view on the TV, both rendering every frame side
by side (no either/or, no `RenderTarget2D`, no encode pipeline). **The shared library** went
first per the two-consumer rule (27 new tests, 201 → 228 project total): `DisplayInfo` /
`LayoutRect` / `CockpitLayout` + `TvLayout.Plan` — the split's planning rule (the HUD takes
the **primary** display, the 3D view the **largest non-primary**; ties fall to list order;
fewer than two displays plans nothing: the single-monitor fallback keeps the W1–W4 layout) —
and `TvMode`, the state machine (activation needs a plannable topology; a topology poll
re-plans in place when the desktop moves, auto-deactivates with a one-shot notice when the TV
goes away, never re-activates on its own); `AudioEndpointSettings.Resolve` gained the
optional TV-fallback step — saved choice → TV hint → system default (decision #6: the sound
follows the picture, an explicit settings-screen choice always wins). **The Windows glue**
(thin, compile-verified per the W1–W4 precedent): `MonitorSource` (WinForms
`Screen.AllScreens` → the shared vocabulary; the WinForms flag's injected
`System.Drawing`/`System.Windows.Forms` usings are removed from the implicit set — they
collide with MonoGame's `Color`/`Keys`), `AudioEndpointSource.FindTvEndpointHint` (the
best-effort name-marker match for the TV's audio endpoint — the OS exposes no
display→endpoint mapping, and a wrong guess only ever affects the no-explicit-choice case),
`CockpitAudio.SetTvFallback` + a re-`Start` on toggle. **The wiring:** **M** / **DPadRight**
toggles TV mode in-flight (both free — the flight d-pad uses are Up/Down/Left), a ~4 Hz
topology poll keeps the split honest, windowed-mode `ApplyChanges` only (the swap chain
resizes, the device-resident resources survive — no fullscreen transitions). **The draw
routing:** the spanning buffer clears to sky; the 3D view takes the TV region via the device
viewport (the D3D11 rasterizer's viewport transform clips every draw — a guaranteed contract),
with the region's own aspect for the projection; the HUD takes the desktop region via the
SpriteBatch transform matrix (the batch source confirms `Begin` never reads the viewport — the
matrix rides the sprite effect's pixel space; the region path scales the 1600×900 design
picture into the rectangle over its own black backing). Miracast (Win+K) rides the same path —
the wireless TV is just another display. Fast suite 1,620 green; build 0 warnings;
multi-monitor behavior is the plan's hand-verification (a test TV — HDMI/Miracast both
covered) — not runnable on this host (SAC blocks freshly built exes), so the platform glue
stands compile-verified like W1–W4; no Core code touched: the golden holds by construction.

## Windows cockpit interior (W6, landed)

The sixth unit of the Windows cockpit track (`windows-cockpit-takeover.md`, 2026-12-14) —
the M5b analogue, phase 2 of the shared 3D-view concept, shared library first per the
two-consumer rule (13 new tests, 228 → 241 project total): `JetBasis` + `JetAttitude.
FromAngles` — the jet's attitude basis lifted out of the W4 renderer (one derivation both
views ride, and iOS M5a/M5b will need the identical basis) — and `CockpitPose` +
`CockpitCamera.Pose`, the rigid first-person attachment (the eye rides the jet's basis:
sight line = the nose, up axis = the canopy, so the view rolls with the jet — the
difference from the chase camera's world-up design; the shared `EyeOffsetLocal`
(0, 0.8, 3.0) is the one constant both frontends frame their interior around). **The
latent W4 bug found + fixed** while lifting the math: `ChaseCamera.ForwardFrom` (and the
renderer's local copy) had the forward vector's Y and Z components **swapped** — level
north flight pointed the nose straight *up* (`Aircraft.Velocity` is the ground truth:
`FromHeading(heading) * speed + (0, 0, climb)`, so level north is +Y). The view had never
been runtime-verified (SAC), so nothing else rode the wrong numbers; the corrected formula
now lives at the single source both the basis and the chase camera ride, pinned by the
shared tests. **The renderer:** `View3D.DrawCockpit` — the eye + rolled sight line + a
0.3 m near plane (the chase view's 2 m would clip the interior), the procedural cockpit
interior (instrument panel with three MFD screens + the HUD combing glass, glareshield,
canopy bow + side rails, consoles, stick + throttle, floor — open quads in a fixed
palette, built once in jet-local space, placed by the jet's world matrix; the
no-asset-pipeline convention holds: no textures, no 3D text), the terrain patch + contact
darts + streaks unchanged, and the exterior jet model dropped (the camera is inside it).
`RasterizerState` is now explicitly `CullMode.None` — the W4 "both sides read" comment
was never real (MonoGame culls back faces by default) and the open-quads interior needs
it. **The wiring:** **F** / **Select** toggles chase ↔ cockpit in-flight (both free —
Select is unbound in the XInput default profile); like TV mode it forces the 3D view on,
**V** still toggles the whole view, and the mode is **not** gated on TV mode — the TV
picture is switchable chase ↔ cockpit (the plan's "W5's TV view becomes switchable"; the
second-screen plumbing is untouched). Fast suite 1,633 green; build 0 warnings; the
cockpit framing + the corrected basis are the hand-verification (launch, press **F**,
roll) — not runnable on this host (SAC blocks freshly built exes), so the platform glue
stands compile-verified like W1–W5; no Core code touched: the golden holds by
construction.

## Windows cockpit 3D picture (Track B, landed 2026-12-15)

The cockpit-realism plan's graphics track (`docs/cockpit-realism-plan.md`, B1–B5
landed `9fe5ed2` / `1cc2369` / `ed3e75e` / `831cae1` / `7412905`): the 3D picture
read flat — unlit vertex colors, hard edges, no atmosphere. All of it is
renderer-internal (`View3D` + the MSAA handler in `CockpitGame`; the shared
library, the sim, the HUD, and the web viewer are untouched):

- **Lighting (B1):** the buffers carry real normals (`VertexPositionColorNormal`)
  under one `DirectionalLight0` sun + a sky ambient — BasicEffect carries only
  directional lights (no point light; verified against the shipped assembly), so
  the cockpit's "light at the eye" is the ambient fill. Tracers / missile streaks /
  the MFD screens / the HUD combing glass stay self-lit on a second unlit effect.
  Knobs: `SunDirection` / `SunColor` / `AmbientColor` / `Sheen`.
- **MSAA (B2, D4):** 4× on the back buffer through the manager's
  `PreparingDeviceSettings` override; the device clamps to the adapter's max.
  Size-aware since the M-press crash hunt (2026-12-16): 4× while both
  dimensions stay under 4096, 0 beyond — the TV span rides single-sampled;
  iteration 4 below carries the story.
- **Fog (B3):** baked into the vertex colors (BasicEffect has no fog stage),
  anchored on the viewer's eye — the squared knee completes at the patch's
  half-extent (24 km), so the hard patch edge stays hidden. It fixed an inherited
  W4 fault honestly: the old edge fade measured from the patch center while the
  camera rides the patch corner — inverted fog. Knob: `FogFarM`.
- **Sky (B4):** a gradient dome (UV sphere around the camera) + a two-ring sun
  disk; the fog targets the dome's own color at each object's elevation
  (`SkyAt`), so a fully hazed object matches the sky behind it. Knobs:
  `SkyZenith` / `SunCore` / `SunGlow` / `SunDiskAngularRadiusDeg` / `SkyDomeRadius`.
- **Terrain character (B5, D5(a)):** water (h ≤ 0: shallow → deep blue) + snow
  (above `SnowLineM` = 1500 m over a `SnowFadeM` = 800 m knee) modulated
  Windows-side over the shared palette — `TerrainPalette` + the web viewer are
  untouched (byte-identical, pins intact). Knobs: `WaterShallow` / `WaterDeep` /
  `WaterFullDepthM` / `SnowLineM` / `SnowFadeM` / `SnowColor`.

Hand-verification iteration 1 (2026-12-15) caught a real fault: B4's sky draws
were the only ones that never applied their effect's pass — the device kept the
previous frame's shader bound, and the sky buffers carry no normals, so the
input-layout match failed and the app crashed on the first 3D frame in either
view (fixed `bcba061` — every draw applies its pass; even without the crash the
missing Apply would have drawn the dome under stale matrices). The full picture
grading (the knobs by eye, the MSAA + TV-toggle interaction, the terrain
character on a heightmap map) is the user's — D6 (Track C geometry vs. knob
tuning) is decided after that flight.

Hand-verification iteration 2 (2026-12-16) named a fault that turned out to be
the map, not the renderer: the flight over the default Modern battle showed sky
and no terrain — because the Modern scenario's area is the flat prototype
terrain (`FlatTerrain` — every cell at sea level), which B5's water rule (h ≤ 0
→ water) paints as one uniform sheet with no relief to see. The cockpit had no
map loading at all, though B6's checklist names a heightmap map. `CockpitScenario`
now loads `data/maps/venice-lagoon.json` (the B5 showcase: lagoon water under the
Alps' snow caps) and applies it with `Scenario.WithArea` — the terminal's `--map`
call (placements scale proportionally; the map is 400×400, the era box's own
size, so the battle's geometry is unchanged 1:1; the missile catalog rides
through `WithArea`). Windows-side only — no Core code moves, the golden holds by
construction; the combination smoke-ran end-to-end (modern × venice-lagoon,
2,000 ticks). The clouds the flight also missed are by design — the sky is the
gradient dome + the sun disk; no cloud system exists in any track.

Hand-verification iteration 3 (2026-12-16) reported the terrain **black** over
venice-lagoon (the sky "just blue"). The CPU-side chain verifies clean twice
over — an offline repro of the terrain vertex math + the BasicEffect lighting
math computes all 2,401 patch vertices sun-lit (dotL 0.71–0.80, zero black);
the decompiled 3.8.6.1 confirms the ambient fold (ambient → `EmissiveColor` =
ambient × materialDiffuse) and the light convention (`dotL = -Direction · N`,
flat ground +0.77). The fault, if any, lives GPU-side — unobservable from this
host. The diagnostic build (`6a54086`) ships the measurement and the dominant
fix candidate together: the rig's sun + ambient **bake into the terrain's
vertex colors** (the shader's own math) and the terrain draws on the unlit
effect in both views — device-independent; if the rig was healthy the picture
is visually identical (the jet/darts/interior stay lit) — plus
`view3d-diag.txt` beside the exe (per view, first frame: terrain type, patch
heights, device + MSAA, both effects as configured, eight spread vertices with
the shader's dotL), removed once the fault is diagnosed.

The file that came back settled it — CPU-side, not GPU-side: **every sampled
terrain vertex read color `(0,0,0)`** while its normal + the sun term verified
healthy. Two bugs in `View3D` (`2507d3b`): (1) `LerpColor` lerped through
`Vector3` (0–1) and cast back to byte — every call truncated to `(0,0,0)`, so
the terrain's water/snow, the fog's sky target, and the dome gradient were all
black (fixed to a byte-space lerp; the bake came out with it — the jet rides the
same lit rig and was never reported black, so the rig is healthy and B1's design
stands); (2) the sky dome + sun disk buffers were never uploaded (`SetData`
missing — zeroed buffers, degenerate triangles): the "sky" of every flight since
B4 was the flat clear color, exactly what the reports described. Both builders
now upload; the diagnostics stay for one confirmation flight, then come out.

Iteration 4 (2026-12-16) graded the next screenshot — "everything seems to be a
shade of blue": the renderer working (dome + terrain on screen), the picture
washed. A tuning fault, the first eye-grading of B3's knob: at 8 km altitude
the visible ground is 20–30+ km away while the fog completed at 24 km — every
visible vertex 70–100% sky. Fixed (`7333f81`): `PatchCells` 48 → 80 (half-extent
= `FogFarM` = 40 km = the far plane; 8–25 km reads at fog 0.04–0.39, the rim
sits exactly at the clip plane — fully hazed, never a seam), and the patch
centers on the camera (the corner anchor left the south-west quadrant empty).
The spawn sits deep in the lagoon (nearest ≥ 1500 m terrain 95.7 km off) — the
snow knob grades on the flight toward the Alps, not from the ramp. And "the
jet is barely visible" in chase view graded next: at cruise the slot (~100 m
astern) and the follow's steady-state lag (v/stiffness ≈ 83 m at 3/s) stack
to ~180 m — a ~4° dot. The shared `ChaseCamera` tightens (stiffness 6/s,
back-off 20 + 0.055·v, up 6.5 + 0.016·v, lead 0.15·v): the effective cruise
gap ~75 m, the jet ~2.4× larger on screen; the five constants are the whole
knob (`95dc391`). And "the windows ui is crashing when I press M" (the TV
toggle): no crash capture existed — now `cockpit-crash.txt` (exception +
stack + a per-frame state snapshot) via both escape routes, plus guards on
every fragile site the M path exposed (the span, the window-geometry
surface, the split draw, the unguarded audio enumeration the TV hint rides,
`WasapiOut.Play`, the display enumeration). The guards downgrade to a
notice, not a fix — the next press survives or leaves the file (`ff9696d`).
The file then named the fault: `E_INVALIDARG` from `ResizeBuffers` on the span —
the dual-4K back buffer (7680×2160 physical; ~4388×1234 virtualized at 175%)
exceeds the driver's 4096-per-side MSAA ceiling. The MSAA override is now
size-aware (4× under the ceiling, 0 beyond; MonoGame rebuilds the swap chain
when the sample description changes — verified in source), so the span comes
up single-sampled and the way back restores 4×. Trade-off: no MSAA on the TV
picture (`36a7dff`). The rebuild failed too — and that was the answer: the
second capture arrived at `CreateSwapChain`, `E_INVALIDARG` again, even at 1×.
One wall, two API calls — the back buffer's *width*, not the sample count.
MonoGame's default **Reach** profile builds the device at feature level 9_3,
whose 4096-per-side 2D-texture ceiling the back buffer (a texture) inherits:
the single screen fits, the span does not, at any sample count (the community's
"crashes over 4096px" thread, same fault, same fix). `GraphicsProfile.HiDef`
lifts the ceiling to 16384 (FL 11_0); the renderer is profile-agnostic, so this
only raises the ceiling, and the size-aware MSAA stays as insurance.
`tv-span-diag.txt` is written before `ApplyChanges` on every span attempt,
never on the catch path (`2f7bfb3`). And the span hand-verifies — the second
4K carries the 3D picture beside the HUD — so the crash hunt's scaffolding
comes out per the plan's removal condition: `CrashCapture` + hooks, the
TV-path guards (back to the direct calls; the motivating fault is fixed at
the root), `WriteTvSpanDiag`, and `View3D`'s diagnostics writer. One flagged
deviation: the two *audio* guards stay — they keep the class's documented
"quiet by contract" that the pre-hunt code did not keep (`847c3c3`). That
unblocks the rest of the B6 checklist — the knobs by eye, the MSAA/TV
interaction, the snow knob on the Alps flight — the user's.

## Validation posture

Five canonical engagements — `F16vMig29`, `SpitfirevBf109`, `F22vSu35`,
`F15ExvSamNetwork`, `Fa18FvSurfaceGroup` — over 100 seeds each. Bands and sources:
[validation.md](validation.md); dated measured snapshots:
[validation-history.md](validation-history.md). Current baseline: 100 seeds, the
flight-behavior arc (measured 2026-12-15/16 — the TacView-replay follow-through on the
user's four flight-behavior observations; its F1–F3 labels are the arc's own, not the
review plan's completed Track F's): F1's gate telemetry measures first (the "few BVR
shots" is physics + doctrine, not a gate fault), F2 kills the evasion stub cycle (the
F-pole selector's fast-jet escape becomes the geometric Break + a pilot-level flap guard),
F3 gates the merge yo-yo on climb authority (`FlightModel.ClimbAuthority` at the up-leg's
half throttle — the 0.10 floor ≈ 6° sustained climb, measured over the 36-airframe
catalog), and F4/F5 stay unneeded (the waggle's stub mechanism is measurably dead —
consecutive same-kind LowYoYo runs 28 → 1, max run 14 → 2). The bands re-derived a
**nineteenth** time (two stale guards tripped against the P5 bands — the F-16's R-27 over
its ceiling, the F-22's AIM-9X under its floor — both legitimate epoch moves the ±20% rule
re-centers), both cadences' pins re-pinned from the measurement, the golden moved
(`df14dcf9…` → `078082f1…` — behavior-changing: every evade selection and maneuver
start/stop moves the command stream; neither change touches the RNG), **the F-22's AIM-9X
≥0.1 anchor re-opens** (0.1188 → 0.07007 — the P5 closure was real at its baseline, but
the un-yoyo'd merges + the reshaped evasion cost the IR fight; the known-gap set grows
eight → **nine**), and **the R-27 lands its second kill** (2/752). The epoch before that
was the pilot-smoothing epoch (P5, measured 2026-12-15) — the review plan's fourth *epoch
boundary*, closing the twitch-fix arc (P0–P6 + P4's measured-untriggered close): the
bands re-derived an eighteenth time, both cadences' pins re-pinned from the measurement,
**the F-22's AIM-9X ≥0.1 anchor closes** (0.05798 → 0.1188 — the first known-gap closure
since decision 2), **the R-27 lands its first kill** (1/735 — its 0 baseline goes
non-zero, the dead-weapon guard's both-cadences run ends at the nightly cadence), and
the known-gap set drops nine → eight. The golden stood at P6's `df14dcf9…` — P5 is
behavior-preserving by construction (the measurement layer only). The epoch before that
was Track I (I1, subsystem damage — 2026-12-12/13): the first Phase 6 unit to move the damage
model: every damaging aircraft hit rolls a
subsystem location (engine / radar / controls / pilot) on top of the structural channel,
and subsystem loss fires its mission effect. Behavior-changing — the golden moved
(`32977596…` → `cb99fcb5…`) and the bands + pins re-derived from measurement at both
cadences (the seventeenth re-derivation; the chronicle is the I1 entry in
validation-history.md). Track I's measured moves: the F-16's edge grows (3.63 → 4.23)
and its mission kills appear (crashes 0/2 → 6/8 — the engine-loss glide/eject + the
controls/pilot crashes); the WWII dogfight moves by one kill and reshapes its attrition
split **systematically** (crashes 346/130 → 320/115, landings 98/233 → 117/268 — the
fuel burn rides the live thrust, so a gun-wounded engine sips less fuel and more aircraft
reach base to land); the F-22's edge holds (4.23 → 4.03 — its decisive ends ease 27 → 19
as the mission kills appear: crashes 0/0 → 12/9); and the SEAD leg is byte-identical
(stand-off suppression kills no aircraft — the location model never reaches it). Both
AIM-120D ≥ 0.1 anchors hold (F-16 marginally: 0.10359 — the I1 reshuffle costs it ~20%
but it stays over the floor; F-22: 0.15324), and **decision 2 (2026-12-12, approved) keeps
the nine remaining gaps as dated known-gap canaries at their published floors** — no
anchor range moves. The epoch's one genuine guard failure: the R-27 is a dead weapon at
both cadences (785 shots, 0 damaging hits — its one F5 damaging hit did not survive the
I1 RNG reshuffle; the C1/C2/C7 dynamics-dependence).

The epoch continues with I2 (armed, damageable ships — decision 6 resolved, 2026-12-13):
the fifth engagement `Fa18FvSurfaceGroup` (F/A-18F strike package vs a defended surface
group on the english-channel map) is measured for the first time. **Not** an
epoch-boundary re-derivation: the ship-scoped fuze/terrain guard touches no air leg, the
golden is unchanged (`cb99fcb5…` holds — ModernBattle fields no ships, and the dark-ship
invariants draw no RNG), the four baselines stand as I1 measured them, and the naval
bands are the fifth leg's own first-measurement ±20% bands. The measured character:
**a stand-off salvo that buys one hull — at the price of the package's edge** — exactly
one ship sunk per battle (100/100; the corvette, the nearest hull — the overkill tail
dies on the corpse: 1 467 of the 1 600 gate-predicted AShMs expire short, the 133 that
close yield 100 damaging hits, all sinks), 3.34 jets lost per battle to the ships'
area-defence SAMs (6 125 shots, Pk 0.0545 — the package pays ~42% of its strength for
the mission kill), and **the ship SAM's Pk lands inside the published Vietnam SA-2/SA-3
spread [0.009, 0.057] — closing the anchor the C4 SEAD leg left dormant** (the ship SAM
is the same generic type firing; it opens by 0.8% on the 20-seed slice — sampling
scatter, the nightly run is the authority). The AGM-84D is banded, not anchored (the
Falklands 1982 Exocet record — five fired, three hits, two sunk — is n=5 with an
ambiguous quantity mapping; the C5 dropped-SAM-band precedent governs).

The epoch closes with I3 (IFF / ROE / civilian traffic, 2026-12-13) — and it is **not a
validation event at all**: the identification model is opt-in (`Scenario.Iff`, default
off), so every existing scenario keeps the enemies-only picture and the bare faction
gates — the golden holds **by construction, not by audit**, and no band, pin, anchor, or
baseline moves (no re-derivation; the matrix is untouched). What I3 adds is a capability
the scenarios can turn on: same-coalition / civilian detection, the contact
identification, the squadron ROE gates, and the `RoeViolation` / `Fratricide` events —
pinned by `IffRoeTests` (15 units, including the acceptance fixture: a WeaponsFree
squadron producing a measured fratricide on seed 1003).

K1 (AWACS + tanker + aerial refueling, 2026-12-13) is likewise **not a validation
event**: no canonical scenario fields the support airframes, the refueling tick step
is inert without a tanker in the battle, and no pk data moves — the golden holds
**by construction** (`cb99fcb5…`, verified by the Slow gate's golden canary), and no
band, pin, anchor, or baseline moves. What K1 adds is capability the scenarios can
field: the E-3's shared picture (measured: an F-16 at 200 km receives the E-3's track
at tick 0; without it, zero contacts), and the tanker/refueling sequence (measured end
to end on the `TankerTests` dash-in fixture: divert → matched arrival → full tank →
resume, conserving fuel). Scenario fielding of either is a deliberate follow-up unit —
it would move the golden, so it is its own unit, not a K1 side effect.

K2 (scenario editor, 2026-12-13) is **not a validation event either**: the unit is
additive — `ScenarioLoader` is a new Core file nothing in the tick path reads, and the
editor lives in the web front-end — so no sim behavior moves and the golden holds
**by construction** (re-checked once: unchanged). What K2 adds is an authoring surface:
the `Scenario` JSON gains a round-trip guarantee (export → parse → resolve → build →
the same `BattleFingerprint.Of`, pinned for Skirmish, ModernBattle, a hand-built
full-surface scenario, and the editor's own state) — the format is now a tested
contract, not an ad-hoc file shape.

K3 (campaign/attrition persistence, 2026-12-13) is **not a validation event either**:
the campaign overlay is an optional `Scenario.Build` parameter every existing caller
leaves null (the fresh-spawn branch is unchanged, so the golden holds **by
construction** — re-checked once: unchanged), and no canonical scenario, tick step, or
pk datum moves. What K3 adds is persistence: squadron state (composition, fuel, stores,
wounds, skill), losses, and fuel burn carry across missions (hard attrition), the
campaign file round-trips exactly (write → parse → resolve → state equal), and the
runner's trajectory is deterministic (the same file + rosters rebuild it, mission for
mission). The air conservation invariant (survivors + losses = the fielded complement)
is pinned by the tests.

K4 (after-action review, 2026-12-13) is **not a validation event either**: the unit is an
observer — `AarReport` reads the sim's state and the diagnostic records and nothing in the
tick path reads it, and the one sim addition is the inert `Seed` property (the ctor
argument, stored; no tick path, no RNG draw, no outcome depends on it), so the golden holds
**by construction** (re-checked once: unchanged) and no canonical scenario, tick step, or
pk datum moves. What K4 adds is a review surface: the structured after-action report over
the existing records — its stats layer is the validation harness's own measurement
(`EngagementOutcome`), the same source the bands are derived from — plus the resolved kill
timeline and the web viewer's review panel.

M1 (the manual-flight seam, 2026-12-13) is **not a validation event either**: the seam is
inert on the AI-driven path — a jet with no `ManualInput` runs the pre-M1 pilot code
byte-for-byte, the input-log snapshot early-outs when nothing is manual, and `TickCount` is
inert metadata (no tick path, no RNG draw, no outcome reads it) — so the golden holds
**by construction** (re-checked once: unchanged) and no canonical scenario, tick step, or pk
datum moves. What M1 adds is a player channel, not a model change: the manual flight
override + weapon/command seam ride the *same* flight model and the *same* honest weapon
gates the AI's decisions do (the physics and the gate envelopes are untouched), and the
input log + `.acrep` format 2 make a session with a player jet replayable from
scenario + seed + the log.

W1 (the Windows cockpit skeleton, 2026-12-13) is likewise **not a validation event**: the
unit touches no Core code at all — the shared library and the MonoGame app are new
front-end projects reading Core's public surface (the golden holds **by construction**,
re-checked once: unchanged) — so no canonical scenario, tick step, or pk datum moves.
What W1 adds is a front-end: the `Frontend.Shared` library (the tick accumulator, the HUD
math, the frame builder, the procedural font — 54 tests) and the first playable cockpit
(app skeleton + HUD v1 on the M1 seam).

W2 (the Windows cockpit controls, 2026-12-13) is **not a validation event either**: the
unit touches no Core code — the input mapper is new `Frontend.Shared` code (58 tests) and
the gamepad / remap glue is new `AirCombat.Windows` code, both reading Core's public
surface (the golden holds **by construction**, re-checked before push: unchanged). The one
Core constant the mapper *reads* (`BfmController.MaxTurn` / `MaxClimb` / `MaxRoll` as the
axis full-scale) is read, not moved. What W2 adds is a player channel: the gamepad flies
through the same M1 seam and the same honest weapon gates as the keyboard (and the AI's
shots) did.

**The gate is red by design, and that is the honest signal.** The failing set is pinned as
the known gap — the Slow `OutcomeDistributionTests` fails on purpose the moment a gap
closes, so the docs get updated instead of the anchor:

| Engagement | Failing anchors (flight-behavior arc baseline — decision 2's known-gap canaries) |
|---|---|
| `F16vMig29` | 3 missile Pk below the 0.1 floor: AIM-9X 0.05469, R-73 0.01905, R-27 0.00266 (2 kills / 752 shots — the anchor still sees a near-dead weapon; the expired-short energy budget + the terminal Pk roll). The R-27's dead-weapon guard failure **retires at 100 seeds** (its second kill — the C1/C2/C7/I1/P5 run ends at the nightly cadence; it re-trips at the 20-seed subset, 147 shots / 0 damaging hits) |
| `SpitfirevBf109` | TTFK 56.1 s < 60 s floor — pass-geometry limited, not damage limited |
| `F22vSu35` | 3 missile Pk below the 0.1 floor: **AIM-9X 0.07007 — RE-OPENED** (0.1188 → 0.07007 — the P5 closure was real at its baseline, but the un-yoyo'd merges + the reshaped evasion cost the IR fight; a documented dynamics coupling, not an anchor edit), R-73 0.0129, R-77 0.04524 (the R-77 is Pk-failed-dominated — the fuze/illumination path, not the motor) |
| `F15ExvSamNetwork` | AGM-88C Pk 0.06063 < 0.2 (salvo overkill on re-targeted follow-ons); SAM Pk unmeasurable (never fires under stand-off suppression) |
| `Fa18FvSurfaceGroup` | 0 — none: the ship SAM's Vietnam anchor **closes at both cadences** (0.04709 ∈ [0.009, 0.057] — the arc's reshaped package evasion keeps it inside; the AGM-84D is banded, not anchored — the Falklands n=5 quantity ambiguity) |

Everything else passes — **both AIM-120D anchors hold** (F-16 0.10629 — the arc's
reshuffle thins the margin but it stays over the floor; F-22 0.1366),
the guns, the ratios, the other TTFKs, the loss exchange, and the naval leg's SAM anchor.
`--validate` prints the anchors but exits on the guard
only. The residual is the **expired-short energy budget** — the finite motor running out
chasing a defending target (the expired shots' median closest approach 293–977 m) — plus
the terminal Pk roll for the shots that do arrive: the kinematic limiter F0 named that
Track F did not own; a missile motor/energy unit is the candidate follow-up that would
close the IR/SARH residuals — and the F-22 AIM-9X chronicle (closed at P5, re-opened by
the arc) is the evidence the chain moves when the pilot's chase changes. **Decision 2
(2026-12-12, approved): the remaining nine stay
known-gap canaries** at their published floors — re-anchoring them to a lower sourced
range would bless the honest gap, which the standing rules forbid ("no anchor edit that
merely blesses a failure"); each gap's physics argument + loss-class breakdown is
recorded per anchor in [validation.md](validation.md). F0 (the endgame instrumentation,
`8382e59`) is the measurement source: the per-shot `Endgame` capture (closest approach,
target peak G, aspect/closing/LOS geometry, the Pk the fuze roll was tested against,
pitbull) and the `--validate` endgame report (per-weapon loss classes + fuze/expired
geometry; `--endgame <file>` dumps the per-shot CSV).

F1 (the seeker gimbal, `ab0ebcc`) has landed — the per-missile field-of-regard cone the
live seeker and the gate both read; the F0 report shifted measurably (the expired-short
medians moved on every weapon the cone binds; the loss classes re-organized where it
bites), the golden re-pinned (`1950d2a7…`), and the 20-seed pins re-derived mid-epoch —
the 100-seed guards moved on both BVR legs (known-red nightly until the Phase 5 epoch
boundary re-derives the bands; the anchor set is unmoved, 9/20).

F2 (the endgame guidance completion, `d5cc5ec`) has landed — the PN law completed with a
starved-weighted lead bias + the energy-aware turn budget; the abort clause does not
fire: the F-16's AIM-120D aggregate Pk 0.06358 → 0.15625 (20 seeds) — over the 0.1
floor, **the first BVR anchor the F-track closes** — and the F-22's AIM-9X triples
(0.03046 → 0.09259); the cross-check stays 8/12 (the two AIM-9X tail rows relabel
Expired → OutOfEnergy, non-reached — the 8/12 ceiling is the honest two-body limit the
abort clause anticipated; an F5 known-gap-canary candidate), the golden re-pinned
(`d60bc153…`), and the 20-seed pins re-derived mid-epoch (the F-16 leg's AIM-9X / R-27 /
R-73 anchors stay open, the AIM-120D closes; the F-22 leg's three anchors hold; the
100-seed table above is the epoch baseline — untouched until the Phase 5 boundary
re-derives it, known-red nightly).

F3 (the warhead-class lethality, `5efe9a7`) has landed — the miss-distance geometry is
class-aware (`Lⁿ/(Lⁿ + dⁿ)`, `Tuning.Warhead`) and all 29 missile types declare a warhead
class (22 frag / 1 rod — the AIM-120D / 6 blast); the abort clause does not fire: the frag
cubic is pinned denser inside one lethal radius and thinner beyond it than the rod/blast
inverse-square, and the battle-level frag fuze Pk dips (F-16 AIM-9X 0.236 → 0.182, R-73
0.045 → 0.012 median) while the rod geometry stays bit-identical; one anchor regression —
the F-16's AIM-120D 100-seed Pk 0.10089 → 0.09645, pure coupled dynamics on an anchor
perched barely above the floor — accepted and flagged for F5 (decision 2); the golden is
unchanged (`d60bc153…` — the canonical ModernBattle flips no frag outcome at its seed),
and the 20-seed pins re-derived mid-epoch (the F-16 leg gains the AIM-9X Pk guard; the
F-22 leg's AIM-9X anchor closes at the subset only — 0.1055 vs the 100-seed authority's
0.079, sampling scatter, documented).

F4 (the countermeasure discrimination, `a47451b`) has landed — the flat burst roll is
replaced by per-seeker-type discrimination (an IR seeker seduced by flares — aspect ×
altitude × thrust × burst count; a radar seeker facing the chaff-cloud centroid
competition, with the active seeker's ECCM discriminating the cloud); the abort clause
does not fire: the IR decoy probability responds to aspect/altitude/thrust/flare count and
the radar decoy to chaff count + cloud-vs-target RCS (ARH < SARH), and every IR/SARH/ARH
decoy outcome shifts in the battle; the WWII + SEAD legs stay byte-identical; the golden
re-pinned (`d60bc153…` → `32977596…`) and the 20-seed pins re-derived mid-epoch (the F-16
leg gains the R-73 Pk guard + the Red kill rate; the F-22 leg swaps the AIM-9X guard for
the AIM-120D and re-opens the AIM-9X anchor).

F5 (the Phase 5 epoch boundary, `a23589f`) has landed — the sixteenth band re-derivation
(the F-16 + F-22 bands re-center on the new baselines, absorbing the Phase 4 era's
over-ceiling guards, all improvements; the Spitfire + SEAD bands stand unchanged), the
pins re-pinned at both cadences from the runs' found sets, and **decision 2 resolved:
known-gap canaries — all nine.** Both AIM-120D anchors close by meeting the floor (F-16
0.0897 → 0.12897, F-22 0.09652 → 0.15633); the nine remaining gaps — the six low-Pk
missiles, the WWII TTFK, the SEAD AGM-88C / SAM — stay at their published floors as dated,
sourced known gaps, each with its physics argument + loss-class breakdown in
validation.md. Behavior-preserving by construction — no sim code moves, the golden is
unchanged (`32977596…`). F2's 8/12 gate cross-check carry-over resolves as a documented
known gap (the two-body gate's honest limit, pinned by `DefenderPolicyCrossCheckTests` —
a future gate-fidelity unit owns it, not a tuning target). **Track F is complete.**

I1 (subsystem damage, `2a496f1`) has landed — the first unit of Phase 6 and the opener
of the Track I epoch. The model: every damaging aircraft hit rolls a **location**
(`Tuning.Subsystems` weights — engine 0.30, radar 0.20, controls 0.25, pilot 0.25); the
struck subsystem takes the damage on top of the structural channel (kill/abort semantics
preserved), and subsystem loss fires its mission effect — engine loss → thrust out +
glide-home (base within `GlideRatio` 10 × AGL) or eject; radar loss → dark + radar-guided
shots refused at both gates (the SARH illumination coupling strands in-flight SARH);
controls/pilot loss → crash; pilot injury → G-LOC/SA ramps. Partial damage is a ramp
(a wounded engine makes its share of thrust; the fuel burn rides the live thrust). The
events name the subsystem (`Damage` / `Ejected` — new `SimEventType`s; the Terminal
summary gains an `Ejected` counter). **Acceptance met:** the mission kills occur and are
measurable (crashes 0/2 → 6/8 on the F-16 leg, 0/0 → 12/9 on the F-22 leg), the event log
names the subsystem (`Damage Su-35S 1 lost engine power` in the canonical battle), and the
gun/IR Pk anchors shift only where the model says they should (the WWII leg's systematic
attrition split — crashes 346/130 → 320/115, landings 98/233 → 117/268). Behavior-
changing: the golden re-pinned (`32977596…` → `cb99fcb5…`), the seventeenth band
re-derivation + both cadences' pins re-derived from measurement (the epoch's one genuine
guard failure: the R-27 dead at both cadences — 785 shots, 0 damaging hits), the Fox-2
canary re-pinned (seed 6 → 18 — I1's RNG reshuffle moves seed 6 out of the SARH window
with zero damage events; the mechanism is healthy), 19 new tests (`SubsystemDamageTests`
+ the registry pin; Core 987 → 1006). Per-airframe subsystem vulnerability is a documented
follow-up (a data unit).

I2 (armed, damageable ships, `6ad85c3`) has landed — the naval-strike half of C4 and
decision 6 resolved (2026-12-13). The model: `Ship` gains a SAM loadout + integrity; an
armed ship runs the SAM-site pattern on a hull (own radar picture, area-defence launch at
an aircraft inside the envelope; the generic "SAM" type, 20 rounds — 8/4/8 — + the 60 s
reload), while an unarmed or sunken ship stays dark and silent (no radar, no launches, no
RNG draws — the dark-ship invariants that keep the golden unchanged). The aircraft's own
radar sees the hull as a **sea contact** (a separate `SeaContacts` picture; the range
scales with the clutter-scaled RCS to the ¼ power — `Tuning.Naval.SurfaceRcsFactor` 0.02;
pure geometry, no noise draw); ships never feed the air-to-air logic or the data link —
only the anti-ship side action reads `SeaContacts` (the honest-sensing convention holds).
The weapon: `agm84d.json` (the 30th missile — Fox 3, sea-skimming, `isAntiShip`; 250 m/s,
130 km range, 30 m proximity fuze = lethal radius, pk 0.95, blast-class) employed by
`TryAntiShip` at the strike gate (`SeaSkimLaunchFloor` 300 m over target, `StrikeCeiling`
9 000 m; the package carries an explicit 2×AGM-84D loadout). Fuze-vs-terrain ordering is
fixed **ship-scoped only** (an AShM diving on a sea-skimming ship that reaches the
waterline inside the fuze radius must not log a terrain miss before the fuze rolls — a
detonation inside the fuze radius is a hit); hull lethality uses the ground-unit
semantics (inside the lethal radius sinks outright, outside the 0.5–0.9 wound — the
AGM-84D's fuze sits exactly at the lethal radius, so every fuze resolution is a sink).
**Acceptance met:** an anti-ship strike sinks a ship (measured: exactly one hull per
battle, 100/100), C4's naval leg is a measurable fifth canonical engagement
(`Fa18FvSurfaceGroup`, english-channel), and the maritime maps matter (the first
map-named engagement). The golden is unchanged (`cb99fcb5…` — ModernBattle fields no
ships); the naval bands are the fifth leg's own first-measurement bands (not an
eighteenth re-derivation); the ship SAM's Pk (0.0545) closes the Vietnam anchor the C4
leg left dormant. The fast suite grows Core 1006 → 1021 (`NavalStrikeTests`' 8 units +
`NavalBattleCanary` + the engagement/lethality/catalog coverage; the registry pins the
three `Naval.*` knobs).

P5 (the pilot-smoothing epoch boundary, the twitch-fix arc's close) has landed — the
review plan's fourth *epoch boundary* and the eighteenth band re-derivation. The arc it
closes: the user report *"the AI pilot still seems very twitchy"* + the G-LOC frequency
question — one root chain, measured first (**P0**, the twitch meter: the observer that
pinned the baseline), then **P1** the dt-aware track filter (`Tuning.Tracking` — position
τ 0.4 s / velocity τ 1.5 s), **P2** the control shaping (`PilotControlShaper` — deadband
+ retuned P gains with derivative damping + command slew + throttle latch), **P3** the
setpoint stabilization (the intercept solution rides a per-pilot first-order low-pass,
τ 0.75 s), **P6** the G-aware flight (the T3.1a physiology's behavior layer — moderation
ramp + G cap, skill-scaled anticipation, the sustained-commit gate, the deliberate
recovery, the post-blackout cautious window), and **P4** (decision hysteresis)
**measured-untriggered** — the instrumentation went in (the target-switch leg), the probe
read the committed target stable (0.073 switches/aircraft-min), and no mechanism landed.
The meter's spine (the same combat-focused window): CRR 58.28 → 12.62 (−78%), rail
saturation 22.1% → 9.0%, G-LOC 54.1 → 23.56 per 100 aircraft-min (−54%), lead jitter
90,006 → 39,602 m/s. The golden moved with each behavior-changing unit and stands at
P6's `df14dcf9…`; **P5 moves it no further — behavior-preserving by construction** (the
boundary touches the measurement layer only: the bands + the pins + the test fixtures; no
tick path, no RNG draw, no sim code). The re-measurement (100 seeds — the smoothed pilots
fly slightly less effective intercepts; D3's budget): the F-16's edge 4.23 → 3.7, the
F-22's 4.03 → 3.59, the WWII dogfight's 1.74 → 1.39 (the stable gun platform lifts the
gun Pk 0.00116 → 0.00141), the SEAD + naval legs keep their characters (the endgame
timing moves: the SEAD landings 286 → 600). The epoch's two headlines: **the R-27's first
kill** (1/735 — its 0 baseline goes non-zero for the first time, the 0-baseline
fixed-ceiling exception retires: the 0 floor stays, the ceiling re-centers to 0.001633)
and **the F-22's AIM-9X ≥0.1 anchor closing** (0.05798 → 0.1188 — 91/766; the first
known-gap closure since decision point 2). The known-gap set drops nine → **eight**. The
bands re-center ±20% character-preserving on every leg (the four stale-band guard
failures against the old bands are all legitimate moves the re-centering absorbs); both
cadences' pins re-pin from the runs' found sets (never hand-edited — at 100 seeds the
guard set is empty on every leg; the 20-seed subset carries the sampling residuals,
commentary included). The mutation checks stay loud (the zeroed motor trips the
dead-weapon guard, the halved motor trips the Pk bands — structural assertions). The
epoch's last gate is the user's hand-verification flight on real Windows hardware
(chase + cockpit + TV) — the twitch is a *felt* property; the epoch close-out's full
nightly runs via `workflow_dispatch` on origin.

The flight-behavior arc has landed — the TacView-replay follow-through on the user's four
symptoms, carried through to its own epoch close (the nineteenth band re-derivation). The
user's replay of the `modern` scenario named four flight behaviors that did not read right:
post-contact oscillation (the waggle), few BVR shots, high-yoyo stubs that never climbed,
and pre-merge energy bleed. L5 discipline throughout: instrument first, measure, then fix —
and **F4/F5** (the escalation legs) were decided *not needed*, on measurement. **F1** (the
launch-gate telemetry, `8d458be` + the tally fix `86bfb92`) answered "few BVR shots" with
data: every refused missile attempt now names the gate that refused it (a pure observer
side-channel — no events, no ACMI record, no RNG draw; the golden proven unmoved), and the
corrected tally reads AlreadyEngaged 4,452 / NoEscape 4,382 / Aspect 3,397 / TrackQuality
2,728 — physics + doctrine, not a mis-wired gate. (Follow-up 2026-12-17: the "few BVR
shots" was also a gate-search defect — the coarse 8-point no-escape scan could step over
the non-monotone intercept's hit bands and collapse the envelope to sub-kilometre; when no
coarse sample hits beyond r = 0, the scan now rescans the first half of the range at 1 km,
restoring the modern battle's 15–32 km launches.) **F2** (the evasion hysteresis) kills the
waggle at its source: the F-pole selector now reads the stub's own exit threshold (a fast
jet that cannot out-turn the missile flies Break — the geometric exit — instead of a stub
that ends on its first check) plus the pilot-level flap guard (a same-kind restart is
refused for 3.0 s after a stub; the hard-break fallback is never gated). **F3** (the yo-yo
power realism) gates the climb-shed selections on climb authority at the up-leg power
setting — `FlightModel.ClimbAuthority` at 0.5 throttle, floor 0.10 ≈ 6° sustained climb;
measured over the whole 36-airframe catalog: no airframe holds a meaningful climb in the
merge-speed band at half throttle, so the gate binds exactly where the stub pathology
lives. The measured battle (the modern scenario, the default seed): LowYoYo starts 161 →
11, HighYoYo 8 → 0, Break 36 → 129; the consecutive same-kind LowYoYo runs — the stub
cycle's signature — fall 28 → 1 with the max run 14 → 2; the battle resolves 27:13 → 23:13
(Red wiped). **The epoch close:** the golden re-pinned (`df14dcf9…` → `078082f1…` — every
merge, every evade selection moves; intended and deterministic, neither change touches the
RNG: the flap guard is timer arithmetic, the gate pure arithmetic over existing state), the
matrix pins re-derived at both cadences from the runs' found sets (at 100 seeds the guard
sets are empty on all five legs; the 20-seed subset carries the sampling residuals,
commentary included), the bands re-centered ±20% character-preserving (the SEAD leg's stand
byte-identical — the arc never reaches stand-off suppression), the twitch meter re-pinned on
five axes with each move's measured cause (the residual +4% CRR attributes to
Break-boundary reversals + faster WVR convergence — no surviving stub). Two headlines:
**the F-22's AIM-9X anchor re-opens** (0.1188 → 0.07007 — the reshaped evasion costs the IR
fight; a documented dynamics coupling, the known-gap set grows back eight → nine) and
**the R-27 lands its second kill** (2/752 — dead at the 20-seed subset only); the naval
leg's ship SAM closes at both cadences (0.04709). The manual seam untouched, the deliberate
aggression unshaped, the RNG stream sacred. The arc's last gate is the user's: the
hand-verification flight on real Windows hardware (chase + cockpit + TV).

The residual G-LOC fix + the mission-kill accounting fix (2026-12-16) re-derived both
cadences' pins **mid-epoch** — the bands hold, the pins carry the trips. In-flight G
moderation (`PilotControlShaper.CapManeuverTurn` bounds the BFM maneuver's turn command by
the pilot's G-tolerance cap — the residual epidemic was maneuver-dominated: the tracer split
of the 22.0/100 baseline reads CombatSpread 55.4% + Wingover 29.6% of all blackouts, each
riding the 13 g instantaneous ceiling) + the record follows the outcome kind (`DamageOutcome`
— a pilot/flight-controls loss records as a `Hit`, not a credited `Kill` shoot-down: the I1
design the shot records now keep; pre-existing since I1, surfaced by the G-LOC work's
reshuffle). The golden moved (`0d9478ef…` → `a4591039…` — every maneuver turn moves the
battle; the accounting fix is golden-neutral by construction), the twitch meter re-pinned
with **every axis improving or holding** (G-LOC 21.11 → **0.00**/100 aircraft-min — the
ceiling pins to its true upper bound), and the pins re-derived at both cadences: the guard
sets turn over on four of five legs (the honest-lower Pk — a mission kill is a crash, not a
shoot-down; F16vMig29's R-27 trip retires as its mission kills reclassify to Hits while
three trips open below their floors; F22vSu35 opens five; the naval leg turns fully clean at
the subset and gains the ship SAM's trip at nightly; the F-16's AIM-120D anchor re-opens at
0.08863 and its TTFK anchor trips at 394.4 s). **The mutation check's zero-motor assertion
re-derives with the unit** — measured, not assumed: the G-capped geometry closes the
point-blank launch window the dead-weapon guard needs (the probe fires 0 missiles at 100
seeds where HEAD fired 18 — the no-escape envelope collapses below the 500 m arming floor),
so the assertion now accepts missile-specific evidence in either shape (a never-fired Pk
check or a dead-weapon guard); the mutated matrix still fails 7 checks, so the harness still
detects the regression. The full record: validation-history.md's residual-G-LOC section.

The airframe envelope data corrections (2026-12-26) complete the TVC + oriented-envelope
batch: nine dimension fixes across eight airframe JSONs, each measured against the
published specs — E-3 length 55.5 → 46.6 (the 8.9 m over-long), F-35A height 5.4 → 4.4,
F-35C length 17.7 → 15.7 + height 5.4 → 4.5, F/A-18F wingspan 11.4 → 13.62, Bf 110
wingspan 18.0 → 16.25, Su-27 height 6.4 → 5.92, Su-35 height 6.4 → 5.9, MiG-31 length
21.82 → 22.69 (the file's own wingspan 13.43 + height 6.15 already matched the 22.6
cluster's sources — a transcription slip). They feed the oriented-envelope fuze/Pk/
closest-approach geometry, so the model moves — and the shipped catalog reloads clean
(`AircraftDataTests` + `JsonLoadingTests`, 91/91). **The post-fix canary subset (20 seeds):
the same five documented reds, no new failures.** The golden's measured hash stands
(`b615bb52…` — ModernBattle fields the F-35C/A + F/A-18F, yet no shot outcome flips in that
battle), and the F22vSu35 (the Su-35 height), F16vMig29, and naval-canary legs are
byte-identical pre/post (seed 1000 still yields 0 Blue losses — the corrected envelope buys
no genuine kill there). One leg moved: **Fa18FvSurfaceGroup**, on the wingspan fix — the
wider Super Hornet box gives the ship SAMs more to hit: Red kill rate 0.75 → 0.9
kills/battle, median TTFK 875.4 → 817.1 s, ship SAM Pk 0.01027 → 0.01279 (15/1460 →
18/1407 shots) — the leg was already red pre-fix and all three values stay out of band
([2.448, 3.672] / [321.44, 482.16] / [0.03767, 0.05651]): the fix deepens an existing red,
it opens no new one. The E-3 fix is a no-op for the canonical scenarios (support airframes
are not fielded — the standing golden-preserving argument holds); the Bf 110 fix is a no-op
for the WWII leg (guns-only — the guns keep the center-point geometry the unit deliberately
left alone). The fast suite is unchanged (Core 1268/1271 — the same three known stale reds;
the new interior-face regression test lifts the total to 1271). **The golden re-pin + the
matrix/defender/twitch re-derivations stay blocked on the Windows cross-platform check (the
golden-windows leg); the pins stand untouched.**

The zoom-climb fix (2026-12-27) is a validation event — the climb channel moved, so every
battle's trajectory shifts. The pins stand untouched; every re-derivation stays blocked on
the Windows cross-platform check (the golden-windows leg), as the envelope-correction batch
above. **Golden:** the pin `b6824b9b…` is unchanged; the measured hash is now `2c210f35…`.
**20-seed matrix:** the legs the zooming defender escapes fall out of band — F22vSu35 (Red
kill 2.55 [band max 1.752]; R-77 Pk 0.1215 [0.036–0.054]; AIM-9X Pk 0.028, under the 0.1
anchor floor), Fa18FvSurfaceGroup (Red kill 0.95 [2.448–3.672]; median TTFK 785 s
[321–482]; SAM Pk 0.0148 [0.038–0.057]), F16vMig29 (AIM-120D Pk 0.151 [band max 0.128];
Red kill 0.85 vs 0.84) — while SpitfirevBf109 holds in band. **Twitch:** saturation
6.07% → 7.54% (the ceiling re-derivation is blocked); **G-LOC holds at 0.0** (the protected
blackout pin — the zoom fix reintroduces no blackouts). **Defender:** gate-vs-live agreement
8/12 → 7/12 (the baseline re-derivation is blocked). The fast suite's Core leg reads
1277/1279 — its two failures are exactly the protected twitch + defender reds; the zoom fix's
two behavior-test shifts (`BfmRegressionTests`' energy-advantage re-engage + the
`FlightModelTests` climb-contract pair) are re-derived/rewritten to the new contract and pass.

The maneuver-commitment fix (2026-12-28) is a further validation event — the live BFM laws
and exit conditions moved, so every battle's trajectory shifts again. **No pins were edited**
and every re-derivation stays blocked on the Windows cross-platform check (`golden-windows`).
The historical `Maneuvers.Duration` / `BfmController.Durations` values are unchanged, so the
defender gate's phase timings and every no-escape-range pin hold; only the live pilot's
commitment backstop (`BfmController.CommitBackstop`), the committed entry direction of the
aspect-branch laws, and the new geometric exits (`ShouldExit` heading-turn / roll-completion
disjuncts, fed by `Aircraft.RollAccum`) changed. **Measured:** the gallery's 25 leaders all
exit by condition (was 12/25 cap-hits; 2 wingmen flying non-converging element geometry still
hit their backstop), the live ModernBattle (6000 ticks) extends Split S commitments from
4.6 s mean / 5 s cap to 18.9 s mean / 23.9 s max and gives LagDisplacementRoll /
HighGBarrelRoll a real 360° roll exit, and the fast suite reads 1282/1284 Core — its two
failures remain exactly the protected twitch + defender reds (plus 5 new passing tests for
the exit contracts).

## Tuning knobs (`Tuning.cs`)

The central registry (B3) holds the review-named scattered constants, moved
**same-valued** — a *move*, never a *change* — and, since F2, new model values too,
each marked as such; `TuningRegistryTests` pins the values:

- `Ew.MawDetectionRange` — 7 000 m, the MAW detection band. Since N5 the cue also requires
  the missile's seeker to be **active** (`MissileState.Seek` — the emission gate: a coasting
  missile emits nothing); the band itself is unchanged.
- `Evasion.*` — the defender-break imperfection constants (N5; **new model values**, not B3
  moves): `BreakCommitLatencyMax` 1.5 s + `BreakReferenceErrorMax` 15° — the seeded,
  skill-scaled scatter (`BreakScatter`, drawn once per inbound missile by the `Pilot` from
  the battle RNG) that makes a warned pilot's break imperfect: the committed maneuver starts
  late (the general hard-break defense flies meanwhile) and is aimed off the true line of
  sight (the flown aspect rides the rotated reference, keeping the missile's PN law working
  where a perfect notch starved it). Skill ≥ 1 draws nothing — the perfect break. Editing one
  re-runs the validation matrix and re-pins the golden.
- `Gate.*` — the no-escape gate's approximation constants: the geometry-class
  quantization bands (altitude 1 km, target aspect ~11°, launch aspect ~17°, speed
  100 m/s, density 1 g/m³, reflex 0.25 s, canonical range 1 km), the integration steps
  (`InterceptDt` 0.25 s, `CoastDt` 0.5 s), and the boundary search (`ScanPoints` 8).
  They shape the gate's *fidelity*, not its policy — the defender's evasion policy is
  `AI/DefenderProfile`'s (B1's single-source card).
- `Pilot.PostLaunchCrankDuration` — 15 s, the post-launch afterburner window (T2.1c).
- `Guidance.*` — the augmented PN law's lead-bias constants (F2; **new model values**,
  not B3 moves): `LeadBlendClosing` 0.5 (the starve ramp's start — the gate's own
  "not usefully closing" boundary), `LeadClosingFloor` 1.0 (the lead point's
  time-to-go floor), `LeadGain` 0.25 1/s (the uncapped commitment rate) — and, since
  lever 3, the seeker-lock constants: `NotchClosing` 120 m/s (the lock ramp's
  radial-velocity scale — the radar Doppler notch's threshold; the absolute-m/s band
  the ground radar's MTI notch precedent (`RadarPhysics.NotchWidth`) sets) and
  `IrLockFloor` 0.85 (the IR seeker's beam-aspect lock residual — notch-resistant,
  never zero). Editing one re-runs the validation matrix and re-pins the golden.
- `Warhead.*` — the warhead-class geometry exponents (F3; **new model values**, not B3
  moves): `FragmentationExponent` 3.0 (cubic — the finite frag cloud),
  `ContinuousRodExponent` 2.0 + `BlastExponent` 2.0 (the historical inverse-square).
  Editing one re-runs the validation matrix and re-pins the golden.
- `Countermeasures.*` — the per-seeker-type countermeasure-discrimination constants (F4;
  **new model values**, not B3 moves): `FlareAltitudeGain` 0.25 + `FlareAltRefAlt` 10 000
  (the flare-seduction altitude ramp), `FlareAfterburnerMask` 0.65 (the afterburning
  plume), `FlareBurstFloor` 0.70 (the flare burst-count ramp), `ChaffCloudRcsPerStrip`
  8.0 (the chaff cloud's RCS per countermeasure), `ArhChaffDiscrimination` 0.25 (the
  active seeker's ECCM). Editing one re-runs the validation matrix and re-pins the
  golden.
- `Subsystems.*` — the I1 location-roll weights + the engine-loss decision criterion
  (**new model values**, not B3 moves): `EngineLocationWeight` 0.30,
  `RadarLocationWeight` 0.20, `FlightControlsLocationWeight` 0.25,
  `PilotLocationWeight` 0.25 (the location roll's shares — one RNG draw per damaging
  hit), `GlideRatio` 10.0 (the conservative end of the clean-fighter 10–20:1 best-glide
  band — the engine-loss glide-home decision heuristic, "is base inside glideRatio ×
  AGL?"). A per-airframe vulnerability table is a documented follow-up (a data unit, not
   this one). Editing one re-runs the validation matrix and re-pins the golden.
- `Naval.*` — the I2 naval-strike knobs (**new model values**, not B3 moves):
  `SurfaceRcsFactor` 0.02 (folds the sea clutter into the effective surface return — a
  frigate's raw ~5 000 m² would hand a surface searcher an unphysically long reach; the
  detection range scales with RCS to the ¼ power), `SeaSkimLaunchFloor` 300.0 (the AShM
  launch floor, m over target — the strike discipline's floor, not the missile's own
  minimum launch range), `StrikeCeiling` 9 000.0 (the strike package's preferred
  altitude band, m — the dive to a sea-skimmer stays within its energy budget). Editing
  one re-runs the validation matrix; the golden is unaffected (ModernBattle fields no
  ships).
- `Refueling.*` — the K1 aerial-refueling knobs (**new model values**, not B3 moves):
  `Envelope` 150.0 (the station-keeping radius — a **documented playability divergence**
  from the real ~10–30 m boom connection: in-sim aircraft fly at combat speeds and the
  nav granularity is hundreds of metres), `RateKgPerSecond` 30.0 (the shared pump — a
  full F-16 tank in ~100 s, the KC-135 boom's published ballpark), `DiversionRange`
  150 000.0 (the doctrine range within which a fuel-critical fighter diverts instead of
  RTB), `BrakeDecel` 0.9 (the braking-curve deceleration the approach's speed plan
  assumes — conservative against the measured idle bleed, so arrivals are matched or
  slightly cold, never hot), `StationKeepSpeed` 40.0 (the dash-margin cap over the
  tanker's speed), `StationKeepClosure` 8.0 (the terminal closure cap — the join's
  closing figure) + `StationKeepGain` 0.02 (the terminal range P-loop), `HoldDistance`
  80.0 (the boom position astern, inside the envelope with 70 m of margin),
  `TrackLegLength` 40 000.0 (the racetrack leg — a full top-off fits inside one leg) +
  `TrackTurnRate` π/75 (the turn rate, **re-derived from measurement**: the standard-rate
  π/60 saturates the KC-135's sustained-turn floor at cruise and bleeds it to a stall;
  π/75 needs n = 1.32 and holds 198–200 m/s through the whole 75 s turn). Editing one
  re-runs the validation matrix if the scenarios field tankers; the golden is unaffected
  today (no canonical scenario fields them).
- `Tracking.*` — the air-track filter's time constants (pilot smoothing P1; **new model
  values**, not B3 moves): `PositionTau` 0.4 s + `VelocityTau` 1.5 s — the dt-aware
  first-order gains of `Sensors.Track` (each fix closes `gap/(τ+gap)` of its innovation,
  so convergence is cadence-independent) replace the fixed per-update gains (α 0.5 /
  β 0.2) that were noise-dominated at the 0.1 s tick. The EW passive-estimate trackers
  (MAW/RWR) pass their own translated constants and keep the pre-P1 behavior. Editing one
  re-runs the validation matrix and re-pins the golden.
- `Pilot.*` (the shaping block) — the pilot control laws (pilot smoothing P2; **new model
  values**): `NavTurnGain` 1.2 / `EvadeTurnGain` 2.0 (the retuned proportional gains —
  were the inline 1.6 / 3.0), `TurnDeadband` 2°, `TurnDerivative` 0.25 s, `TurnSlewRate`
  6 rad/s² (the `PilotControlShaper`'s turn laws on the navigation + evasion-hard-break
  paths), and the throttle/AB latch bands (`FullPowerAbove` 2 400 / `FullPowerBelow`
  1 600 m; `AbAfterburnerAbove` 10 500 / `AbAfterburnerBelow` 9 500 m — the `*Range`
  constants 2 000 / 10 000 m seed the first call from the pre-P2 boundary). Editing one
  re-runs the validation matrix and re-pins the golden; `PilotControlShaperTests` pin the
  laws arithmetically, the twitch meter's ceilings guard the behavior.
- `Pilot.InterceptTau` — the intercept solution's low-pass time constant (pilot
  smoothing P3; **new model value**): 0.75 s — the intercept point and the closing
  speed each close `dt/(τ+dt)` of the innovation per tick (`Pilot.InterceptPoint`;
  the first call and every target switch reset the point and its velocity input to
  pure pursuit (the wag fix's zero-velocity seed, superseding the original
  raw-solution seed; a target switch is a decision, not a twitch). The pre-P3
  solution was the raw lead arithmetic,
  recomputed from the noisy estimates every tick. Editing it re-runs the validation
  matrix and re-pins the golden; `PilotInterceptFilterTests` pin the law
  arithmetically, the twitch meter's setpoint-jitter ceiling guards the behavior.
- `Pilot.InterceptVelocityTau` — the lead's target-velocity low-pass time
  constant (the residual wag fix; **new model value**): 60 s — the target velocity
  the lead arithmetic reads rides its own first-order low-pass before the
  solution low-pass sees it (`Pilot.InterceptPoint`), because the lead term
  multiplies it by tGo and the track filter's fresh-acquisition velocity is
  noise-dominated (~800 m/s RMS at BVR). Chosen from a τ sweep (15/30/45/60/90 s
  over five seeds): the lead role's bank reversals fall ~44/min → 1.3–7.2/min, 60 s
  at the knee (the WVR turning-target lag stays bounded — a turning target's
  velocity estimate oscillates rather than accumulating). Seeded **zero** on the
  first call / target switch (pure pursuit while the filter builds the lead).
  Editing it re-runs the validation matrix and re-pins the golden;
  `TuningRegistryTests` pins the value, `PilotInterceptFilterTests` pin the law
  arithmetically.
- `Pilot.Gloc*` (the G-awareness block) — the behavior constants on top of the
  T3.1a G-LOC physiology (pilot smoothing P6; **new model values**):
  `GlocModerateOnset` 0.70 / `GlocModerateOnsetShift` 0.30 (the moderation ramp's
  onset — the fraction of the blackout clock where the tolerance starts easing,
  shifted down by 0.3·skill so a top-skill pilot moderates from 0.40),
  `GlocToleranceFloorG` 3.5 (the ramp's floor at full exposure), `GlocHeadroomMarginG`
  1.0 (the headroom hold's margin — within it the command cannot deepen the pull),
  `GlocManeuverGate` 0.50 (the sustained-commit gate — the scissors family + the
  180-degree reposition family do not start at/above this exposure fraction),
  `GlocRecoveryOnset` 0.75 / `GlocRecoveryResume` 0.30 (the deliberate recovery's
  trigger/resume — the hysteresis band), `GlocCautiousWindow` 3.0 s (the
  post-blackout cautious window), `GlocCautiousMarginG` 1.5 (the window's tolerance
  reduction). Editing one re-runs the validation matrix and re-pins the golden;
  `PilotGlocAwareTests` pin the laws arithmetically, the twitch meter's G-LOC
  ceiling guards the behavior.
- `Pilot.YoYoClimbAuthorityFloor` + `Pilot.FlapCooldownSeconds` (the flight-behavior
  arc's F2/F3 — evasion realism; **new model values**): the climb-authority floor 0.10
  (the minimum wings-level `(T − D)/(m·g)` — ≈ 6° sustained climb — **at the climb the
  maneuver actually flies at**, 0.5 military throttle, no AB — the yo-yo family's up-leg)
  below which the pilot refuses an energy-climb selection (HighYoYo / HighYoYoDefense /
  Pitchback) and falls through — measured over the whole 36-airframe catalog the floor is
  never reached below the merge-speed band at up-leg power, so the gate binds exactly
  where the stub pathology lives; a documented boundary, not a tuned fit. The flap
  cooldown 3.0 s (after a defensive maneuver ends within 1.5× its minimum hold — it never
  got past the stub phase — the same kind is refused this long; a different kind is never
  refused and the evasion's hard-break fallback is never gated). Editing either re-runs
  the validation matrix and re-pins the golden; `TuningRegistryTests` pin the values,
  `PilotEvasionTests` pin the selection gates, the twitch meter's ceilings guard the
  behavior.
- `Bfm.*` — the BFM law scaling constants (U12; the registry section `docs/maneuver-plan.md`
  U12's decision D7 asked for): `PartPowerThrottle` 0.5 / `MergeSpeedFraction` 0.8 /
  `GainSpeedFraction` 1.5 — the **same-valued moves** of the laws' inline throttle and the
  high-yo-yo trigger / energy-family exit conventions into one source (the B3 rule: a move,
  never a change) — plus `EnergyIntensityFloor` 0.25 (**new model value**), the floor of the
  energy-above-corner intensity that scales the yo-yo up-leg's climb and the reposition
  family's climb/dive, so two jets at different energies fly different command signatures.
  Editing a value re-runs the validation matrix and re-pins the golden; `TuningRegistryTests`
  pins all four explicitly (no reflection), `BfmControllerTests` pin the scaling per state.

Constants that live with one mechanism stay there, documented in place: the flight
model's, `GuidanceLaw`'s (N = 4, floor 0.05), the B2-era pilot collaborators'.

## Open decisions

Eight decision points in the plan — resolve before the unit that needs them:

1. **Matrix cadence** — per commit or per epoch? *Per epoch*: golden + fast pins per
   commit, the 100-seed matrix and bands once per epoch. **Adopted in the plan text.**
2. **F5 re-anchor policy** — a two-outcome exit (meet the floor, or replace with a
   sourced range + a published physics argument; never a silent edit). **Resolved
   2026-12-12 (approved): known-gap canaries — all nine.** Both AIM-120D anchors closed
   by meeting the floor at the Phase 5 epoch; the nine remaining gaps stay at their
   published floors as dated, sourced known gaps (re-anchoring them would bless the
   honest energy/semantics gap), recorded per anchor with physics arguments in
   validation.md. Landed in F5 (`a23589f`); Track F complete.
3. **CI platform for the browser/Windows legs** — GitHub Actions on the mirror.
   **Adopted 2026-12-12; landed in J4** (`dbaf533`, `5673a60`, `2fba61f`): the Windows
   golden leg runs on both hosts (the origin got its own Windows runner); the browser
   smoke stays mirror-only.
4. **Release form** — both self-contained binaries for players and a `dotnet tool` for
   developers. **Adopted 2026-12-10 (both forms); landed in E1** (`17cfab0`).
5. **Mirror destination** — GitHub recommended (Codeberg fallback; a backup-only remote
   is the minimum). **Adopted 2026-12-11 (GitHub); landed in E3** (`0f4d7a4`) — sync via
   `scripts/mirror.sh`, restore procedure in `docs/restore.md`.
6. **Ships** — arm and damage them (the only way "combined arms" is true).
   **Resolved 2026-12-13 (approved): arm and damage.** Landed in I2 (`6ad85c3`): hull
   integrity + area-defence SAMs + sea-contact detection + the AGM-84D anti-ship weapon;
   the fifth canonical engagement (`Fa18FvSurfaceGroup`) measures the naval strike.
7. **AWACS/tanker modeling** — a role-tagged `Aircraft` first.
   **Resolved 2026-12-13 (approved): a role-tagged `Aircraft` — no split needed.**
   `AirframeRole` (Fighter / Aew / Tanker) gates what the airframe does, not what it
   is; the data link is already faction-wide, so the AWACS is a big radar + the link.
   Landed in K1 (`c60f30e`).
8. **Multiplayer timing** — after K3 (a campaign is the thing worth sharing).
   **K3 ✅ (`3643106`) delivered the shareable campaign file** (the
   `CampaignLoader` JSON round-trip + the deterministic runner); K5 itself stays open.

### Parked

- **RTB approach-profile uniformity** — observed 2026-12-26 (five aircraft at 2625 ft
  during a ModernBattle run), **parked by the owner the same day**. Measured on the
  default-seed 80k-tick ModernBattle: the RTB approach altitude is base terrain + 800 m
  (`Pilot.cs`), and both modern bases sit on 0 m terrain, so every returning jet converges
  on exactly 800.0 m = 2625 ft and cruises there the whole way home — up to **eight**
  aircraft on the band at once (t ≈ 2570 s, both factions, 92–310 km from base), 269 of
  800 samples non-empty, seven landed by battle's end. Multiple RTB triggers (bingo fuel,
  damage abort, engine loss, weapons expended) converge on the same profile, so the
  cluster is sustained, not a one-off. The profile is a deliberate safety-hold
  simplification (its comment records that a naive dive to the sea-level base was the
  dominant crash cause in large battles) and predates the TVC batch — no code moved
  here. It is coarse in three known ways (no graduated descent from the 12–13 km
  deployment, no altitude separation between returning jets, a high holding altitude for
  a real traffic pattern), but any change is behavior-changing (flight paths → landings
  → outcomes → golden re-pin + both cadences' pins), so it stays parked unless the
  uniformity bothers anyone in play.

## Where the work is

The live plan: [review-2026-12-10-plan.md](review-2026-12-10-plan.md) — Tracks E–K,
phases 0–8, measurement epochs, the mid-epoch CI policy. **Phase 0 (credibility):**
J3 (this page) ✅ → E4 versioning ✅ → E1 release binaries ✅ → E3 mirror ✅ (GitHub)
→ E2 hosted viewer ✅ (live at https://javabits-github.github.io/aircombat-battlesim/).
Phase 0 is complete; live status in the plan's unit headings. CI is three
tiers as of J5 (`69401bd`): `fast` + `canaries` (the Slow canaries and the
deterministic 20-seed matrix subset) on every push/PR, and `full` (the 100-seed
baseline + mutation checks) nightly and on dispatch. The PR gate measured
1m 02s locally against the old every-push full job's ~10 min. J4 (`dbaf533`,
`5673a60`, `2fba61f`) adds two legs: the Windows golden fingerprint (`golden-windows`,
on both hosts — the origin's own Windows runner on its pre-installed .NET SDK, first green
in 49 s, now 20 s) and the in-browser
smoke (`browser.yml` + `tests/browser`, E5 — C8's residual; mirror-only). The
release machinery is ready — the first `v0.1.0` tag is the act (cutting the page needs
the `GITEA_TOKEN` secret; without it, `scripts/create-release.sh` by hand). The repo is
off-site: the GitHub mirror carries the full history (`docs/restore.md`). **Phase 1 is
complete too:** J1 split `WeaponsSystem.cs` (1,454 → 128 lines) into nine collaborators
with the public surface preserved and the golden byte-identical (`35748f5`). **Phase 2 is
under way:** J2 split `MissileKinematics.cs` (1,048 → 82-line facade + `MissileAero`,
`MissileEnvelope`, `MissileIntercept`) with the gate-vs-live PIN lines untouched
(`c03faa3`); J5 moved the 100-seed matrix and the mutation checks to a nightly baseline and
made the PR gate a 20-seed subset plus the canaries (`69401bd`); J4 added the Windows
golden leg (both hosts — the origin's own runner) and the mirror-only in-browser smoke —
C8's residual, closed (`dbaf533`, `2fba61f`); G5 pinned the G1–G3 data invariants before the
fidelity work (`a2d0c76`) — G1 (aspect RCS) and G3 (`tsfc`) were red-and-skipped until
their units land, G2 (IRST) is green. **Phase 2 is complete; Phase 3 is complete:** G1
landed (`23e8678`) — all 34 airframes now carry aspect anchors or an explicit `generic`
rationale (the 18 conventional jets' 0.5/1.5/0.8 model; the golden re-pinned; the
AIM-120D anchor closes on both BVR legs; the 20-seed drift measured and the pins left
stale by design until the Phase 4 epoch boundary). G2 (IRST completeness) landed as a
verification unit (no data/code change): the data was already complete — 17/34 modern jets
carry `irstRange`, the 17 pre-IRST airframes correctly omit it, and the `PreIrstEra` roster
pins the decision. G4 (EM-diagram validation) landed test-only (`e60230d`): every airframe's
sustained and instantaneous turn at 5/10 km sits inside a physics-anchored era envelope (the
dated exception list is empty) and turn rate falls with altitude across the roster — the
golden byte-identical. **Phase 4 is complete:** G3 (mass as state) landed (`7f72d16`) —
fuel is weight, not a timer: TSFC burn (pacing-preserving derivation from the old flat
rate), derived mass (baseline − burnt fuel − spent stores), stores weight and drag; the
bingo-fuel jet out-turns the full-fuel one, the G4 envelopes hold via the t=0 identity, the
golden re-pinned, and the 20-seed drift measured (3 legs; pins stale by design until the
epoch boundary) → H1 (air-to-air horizon) landed (`0734f98`) — the curvature LOS gate on
the air sensors, latent fidelity: the golden and all four canonical scenarios
byte-identical pre/post → the epoch re-measure + bands re-derivation closed (`7aedc66`,
the fifteenth re-derivation: both cadences green, the anchors unmoved, the golden
unchanged). **Phase 5 is under way:** F0 (endgame instrumentation) landed (`8382e59`) —
the per-shot `Endgame` capture + the `--validate` endgame report + the `--endgame`
per-shot CSV, no behavior change (the golden unchanged: no events, no RNG, no feedback);
the report is F1–F4's decision input. F1 (the seeker gimbal + look-angle limits) landed
(`ab0ebcc`) — the per-missile field-of-regard cone (`gimbalLimit`, sourced FOV floored by
`maxAspect`) read by both the live seeker (lock loss → midcourse/pitbull/coast
fall-through + stale-track re-acquire) and the gate (one policy source); the F0 report
shifted measurably (expired-short medians moved on every weapon the cone binds; the R-27's
pitbull count and the R-73's decoy count moved with it) but the expired-short class stays
dominant (~72%, ~0.9–1 km) — the gimbal is a fidelity layer, not the dominant lever;
golden re-pinned (`1950d2a7…`), the cross-check re-baselined (the overshoot row reshapes;
8/12 agreement stands), the 20-seed pins re-derived mid-epoch (the PR gate stays green as
the merge signal) with the 100-seed table + bands deferred to the Phase 5 boundary
(known-red nightly), the Fox-2 canary moved to seed 6 → F2 (endgame guidance completion)
landed (`d5cc5ec`) — the PN law completed with a starved-weighted lead bias + the
energy-aware turn budget (the missile analogue of the aircraft's sustained bank): the
abort clause does not fire — the F-16's AIM-120D aggregate Pk 0.06358 → 0.15625 (20
seeds), the first BVR anchor the F-track closes, and the F-22's AIM-9X triples (0.03046
→ 0.09259); the cross-check stays 8/12 (the honest two-body limit the abort clause
anticipated — an F5 known-gap-canary candidate), the golden re-pinned (`d60bc153…`),
the 20-seed pins re-derived mid-epoch → F3 (warhead-class lethality) landed (`5efe9a7`) —
the miss-distance geometry is class-aware (`Lⁿ/(Lⁿ + dⁿ)`, all 29 types declare a warhead
class); one anchor regression (the F-16's AIM-120D 0.10089 → 0.09645) flagged for F5 →
F4 (countermeasure discrimination) landed (`a47451b`) — per-seeker-type decoy
discrimination; the golden re-pinned (`32977596…`) → F5 (the Phase 5 epoch boundary)
landed (`a23589f`) — the sixteenth band re-derivation at both cadences, decision 2
resolved (**known-gap canaries, all nine**; both AIM-120D anchors close by meeting the
floor), the golden unchanged, the gate green at the boundary. **Phase 5 is complete;
Track F is complete.** → I1 (subsystem damage) landed (`2a496f1`) — the damage model
moves: every damaging hit rolls a subsystem location (engine / radar / controls / pilot)
on top of the structural channel; subsystem loss fires its mission effect (radar kill →
no shots; engine loss → glide/eject; controls/pilot loss → crash; pilot injury → G/SA
penalty); the golden re-pinned (`cb99fcb5…`); the seventeenth band re-derivation + both
cadences' pins re-derived from measurement (the epoch's one guard failure: the R-27 dead
at both cadences); the Fox-2 canary re-pinned (seed 6 → 18) → I2 (armed, damageable
ships) landed (`6ad85c3`) — decision 6 resolved: hull integrity + area-defence SAMs +
sea-contact detection + the AGM-84D anti-ship weapon (the 30th missile); the ship-scoped
fuze-vs-terrain guard keeps the four air legs byte-identical (the golden unchanged,
`cb99fcb5…`); the fifth canonical engagement `Fa18FvSurfaceGroup` measured for the first
time — a stand-off salvo buys one hull at the price of the package's edge, and the ship
SAM's Pk (0.0545) closes the Vietnam anchor the C4 leg left dormant → I3 (IFF / ROE /
civilian traffic) landed (`b9df731`) — the opt-in identification model: `Classification` +
`IffOn`/`HasIff`, the sensor-stamped `Identification`, the squadron ROE gates on one shared
predicate (`RoeRules.Permits`), civilian traffic, and the `RoeViolation`/`Fratricide`
events; IFF off by default, so the golden holds by construction (no band, pin, anchor, or
baseline moves). **Phase 6 is complete (I1 + I2 + I3).** → H2 (3D weather volumes) landed
(`22621ba`) — cloud cells that occlude the optical/IR sensors, wind-driven turbulence gusts
riding the flight model's drift, and icing that costs thrust; every mechanism inert under
clear weather, so the golden holds by construction. → H3 (seeker–weather coupling) landed
(`8b37de9`) — the cloud geometry reaches the weapon: an IR seeker's own track is gated by
the same `OpticallyBlocked` predicate, a cloud-blocked missile coasts through the existing
fallback and re-acquires when the ray clears, radar seekers pass through; the golden holds
by construction again. **Phase 7 is complete (H2 + H3).** → K1 (AWACS + tanker + aerial
refueling) landed (`c60f30e`) — decision 7 resolved: a role-tagged `Aircraft`
(`AirframeRole` — Fighter / Aew / Tanker, the loader's optional `"role"` field), no new
entity kind; the E-3's big radar rides the faction data link that already exists (an F-16
at 200 km receives its track at tick 0; without it, zero contacts), and `Refueling.Step`
(tick 7b, pure state — no RNG) offloads fuel to the receivers holding station inside the
envelope while a fuel-critical fighter diverts to a tanker instead of RTB, tops off, and
resumes its mission (measured end to end on the `TankerTests` dash-in fixture); the golden
holds by construction (no canonical scenario fields the support airframes). → K2 (scenario
editor) landed (`1e8c20e`) — drag units on the isometric map, set loadouts/waypoints, and
run or export the edited scenario as the same `Scenario` JSON (`ScenarioLoader` in Core:
parse/resolve/write split; the round-trip → the same `BattleFingerprint` pinned for
Skirmish, ModernBattle, a hand-built full-surface scenario, and the editor's own state);
web-only and additive, the golden holds by construction.
**Phase 8's plan-scoped features are complete (K1 + K2 + K3 + K4).** K5 (multiplayer
lockstep) and K6 (3D cockpit) are under their own plans (`frontend-shared-core.md`,
`windows-cockpit-takeover.md` / `ios-cockpit-takeover.md`). The first unit of those
frontend plans has landed: **M1, the manual-flight seam** (`270cdfe`) — `ManualInput` /
`ManualCommandKind` on `Pilot` (the AI orchestrator *and* its collaborators bypassed while
manual), the per-tick input log recording every player-intent channel (flight, weapons,
countermeasures, wingman orders), and `.acrep` format 2 with `ApplyInputs` +
`BattleFingerprint` verifying a manual session byte-for-byte — the Windows W0 prerequisite
and the shared base both cockpit tracks build on. Golden safe by construction (the AI path
is byte-identical); the Slow PR gate (canaries + the 20-seed matrix) green.
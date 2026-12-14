# Architecture

The canonical description of how AirCombat is built. The root [`README`](../README.md),
[`AGENTS.md`](../AGENTS.md) and [`STACK.md`](../STACK.md) carry short summaries and link
here; when they disagree with this file, **this file wins**.

AirCombat is a **headless, deterministic air-combat battle simulation** in plain .NET 10
(C# 14). The simulation core is a dependency-free class library; front-ends (a terminal
app, a Blazor web viewer, a TacView exporter) consume it without touching the sim.

## The big picture

```
                 ┌─────────────────────────────────────────────┐
                 │              AirCombat.Core                 │
                 │   (plain .NET classlib — zero NuGet deps,   │
                 │    no async, no game engine, no DI)         │
                 │                                             │
                 │   BattleSimulation  ←  the authoritative    │
                 │        │                  state + loop      │
                 │   ┌────┴──────────────────────────────┐     │
                 │   │ FlightModel · AI/Pilot · Sensors  │     │
                 │   │ EW · Weapons · Ground · Ships ·   │     │
                 │   │ Squadrons · Terrain · Weather ·   │     │
                 │   │ Geo · Vectors · Entities(IEntity) │     │
                 │   └───────────────────────────────────┘     │
                 └───────────────┬─────────────────────────────┘
                                 │  references Core only
            ┌────────────────────┼─────────────────────┐
            ▼                    ▼                     ▼
   AirCombat.Terminal     AirCombat.Web        TacViewExporter
   (isometric ASCII,      (Blazor WASM —       (a pure *observer*
    keyboard, game loop)   runs the sim in      that reads state and
                           the browser, SVG)    writes an ACMI file)
```

The core is the single source of truth. Every front-end does exactly three things:

1. **Build** a `BattleSimulation` from a `Scenario` (plus a `MissileCatalog` and a map;
   optionally a `Campaign` — K3's attrition overlay, where persisted squadron survivors
   replace the fresh spawn).
2. **Advance** it one fixed step at a time with `Tick(dt)` (0.1 s).
3. **Read** its state (`Aircraft`, `Missiles`, `GroundUnits`, `Ships`, `AllEntities`,
   `Events`) to render a frame.

No front-end mutates the sim, and no front-end may add dependencies to the core. The
terminal and web front-ends are the only places in the solution allowed to take NuGet
packages (the web viewer takes exactly one: the Blazor WASM SDK). The web front-end's
*published artifact* is smoke-tested, not just its logic (C8 — `WebBundleSmokeTests`:
publish integrity + dev-server serving, including the SPA deep-link fallback), and since
J4/E5 it is also executed end-to-end in a browser: `tests/browser`'s Playwright smoke boots
the published bundle in headless Chromium — the HUD frame advances and the console stays
clean (mirror-only in CI; opt-in locally).

## The simulation loop

`BattleSimulation` owns all state and advances it on a **fixed 0.1 s timestep** with a
**seeded RNG**. There is no wall clock, no `async`, and no concurrency — the only thing
that advances time is an explicit `Tick(dt)` call. This is what makes a battle
**deterministic**: the same scenario + seed always plays out identically, byte for byte
(see the [determinism contract](#the-determinism-contract)).

Each `Tick` runs the subsystems in a **fixed order**. The order matters for both
correctness (a pilot must decide on *this* tick's sensor picture, not last tick's) and
determinism (a stable order is a stable result):

| # | Step | What it does |
|---|------|--------------|
| 0 | **Clock + weather** | `Time += dt`, then `Weather.Advance(dt)` — the weather clock tracks the sim clock, so every consumer below reads the same current conditions this tick (a no-op on the values for static weather). Consumers that need *local* conditions (physics, sensors, missiles) sample the spatial field at their own position via `sim.WeatherAt(pos)` (T3.3). |
| 1 | **Air sensors** | `Sensors.UpdateContacts()` — each aircraft's radar/visual/IR-lock/IRST sensors build its contact picture. Every line-of-sight sensor is gated on Earth curvature (H1 — the same `RadarHorizon` geometry ground radars use; a horizontal distance, X4) and on terrain (the ray-march, kept separate: the horizon is the global limit, the march is local obstruction). An aircraft with its radar off (a silent stealth jet, T2.4b) makes no radar fixes and reports `RadarState.Off`; its passive sensors are unaffected. |
| 2 | **Ground sensors** | `GroundSensors.Update()` — ground radars and SAM fire-control radars update their tracks. |
| 3 | **Data link** | `DataLink.Update()` — aircraft share contacts with same-faction peers (independent of the sharer's own radar state). The link is not ideal (T3.2(e)): a receiver merges the faction's picture from `DatalinkPhysics.Latency` (1 s) ago, each shared contact's quality falls with the receiver→target range, and enemy jamming near the receiver loads the link (degrading the whole shared picture). The engagement picture is shared without delay. |
| 3b | **RWR pictures** | `BuildRwrPictures()` — an inverted sensor scan so EW suites can read "who is tracking me" in O(1). A radar-off aircraft is skipped entirely: it is not an emitter, and the skip also drops its *coasted* radar contacts (which would otherwise keep the RWR alerting for the 3 s coast window after the radar went quiet). |
| 4 | **EW / self-protection** | Each `ElectronicWarfareSuite.Update()` — RWR/MAW warnings, flares, chaff, jamming. The jammer transmits while the pilot's `Aircraft.JammerOn` is set (T3.2(b) scheduling, step 6 — read with a one-tick lag, as `RadarOn` is) and respects emission control: a silent stealth jet (radar off) keeps its jammer dark, except when a missile is inbound (self-protection beats stealth). Its *effect* on enemy radars is the range-dependent burn-through model (T3.2(a), below). |
| 5 | **Ground AI + movement** | Mobile ground units drive; SAM sites run fire control. |
| 5b | **Ships** | Surface ships steam. |
| 6 | **Pilots decide** | Each `Pilot.Update()` — the AI state machine picks a maneuver and issues turn/climb/roll/launch commands, and sets `Aircraft.RadarOn` (a stealth airframe flies silent — radar off — except in `Attack`; non-stealth keeps it on) and `Aircraft.JammerOn` (T3.2(b): jam while a radar threat is present, plus a quiet window after the last warning). Discrete decisions are held for a skill-scaled reaction time before they apply (see below). |
| 7 | **Physics** | `FlightModel.Step()` per aircraft — integrates the energy model (speed, turn, climb, roll, stall, fuel) against weather + terrain. A terrain impact kills here. |
| 7b | **Aerial refueling** | `Refueling.Step()` (K1) — same-faction tankers above their own fuel reserve offload `RateKgPerSecond × dt`, shared evenly among the receivers holding station inside the envelope, each capped by its headroom + the tanker's offloadable fuel. After the physics (the positions are the ones just flown) and before the weapons (a jet that tops off does not flame out mid-engagement on the same tick). Pure state — no RNG, no events; inert without a tanker in the battle. |
| 8 | **Weapons** | `Weapons.StepMissiles()` then `StepBullets()` — missiles fly, seekers track, fuses arm, hits are resolved. |
| 9 | **Wipeouts / battle end** | Reports squadron wipeouts; a faction is done when it has no jets flying. |

The ordering principle: **sense → decide → move → fire**. Sensors run before pilots so a
pilot reacts to the current picture; pilots run before physics so their commands move the
aircraft this tick; physics runs before weapons so missiles and aircraft are in their new
positions when hits are checked — and before the refueling step (K1), which reads the
positions just flown and hands the topped-off jet to the weapons step still in the fight.

**Reaction delay.** A pilot does not snap to a new threat the same tick it appears. Discrete,
edge-triggered decisions (an inbound missile → evade, a tracking SAM → break away, a target
entering the weapon envelope → attack, a head-on aircraft → Thach weave, low fuel → RTB,
low fuel with a tanker in diversion range → Refuel (K1), …)
are held for a skill-scaled reaction time (`Pilot.ReactionTime`, 1–3 s: a top-skill pilot
reacts in ~1 s, a poor one in ~3 s) before they apply. The delay is **scaled per decision
kind**: a missile-approach warning to break is a trained reflex (25% of the reaction time →
0.25–0.75 s) and a SAM break-away is 35% (→ 0.35–1.05 s), while deliberate tactical decisions
(attack entry/disengage, RTB, a new maneuver) use the full value. A 1–3 s reaction to an
inbound missile would be hundreds of metres of fly-out and is physically implausible. While
the gate is armed the pilot keeps
flying its current plan; on expiry the pending decision is re-validated and applied only if it
is still warranted (it will not evade a missile that was destroyed during the window, nor break
from a radar that stopped tracking). A pending decision is replaced only by a more urgent one
(evade > SAM break > RTB > refuel > attack/disengage > resume > maneuver). Continuous safety responses
(terrain-avoidance pull-up,
stall recovery, altitude hold, map-boundary) and navigation are never gated, so no new crash
risk is introduced. The reaction time is a pure function of skill (no RNG), so the battle stays
deterministic.

**G-LOC (T3.1a).** A pilot is a human, not a machine: sustained high load blacks them out.
Above the pilot's (skill-scaled) G-LOC threshold — 9 g for a top-skill pilot, 7 g for a poor
one (`Pilot.GLocThreshold`) — an exposure clock accumulates; after 5 s of sustained
over-threshold load the pilot loses consciousness and is **out of control**: they fly level
flight only (no tactics, no reaction gate — a pending decision waits for the pilot to wake —
and no safety overrides; an unconscious pilot does not pull up, so a G-LOC at low altitude
can still end in a crash via the flight model's own stall dive and terrain rules). While
unconscious the pilot recovers only while the load is comfortably low (< 4 g) for the
recovery time (4 s for a poor pilot, 2 s for a top-skill one, `Pilot.GLocRecoveryTime`);
pulling up again before the recovery completes restarts it. The exposure decays (rather than
resetting) when the load drops, so a pilot who has been pulling hard is closer to the edge
when the next turn comes. The whole model is a pure function of the load history and dt (no
RNG), so the battle stays deterministic.

**SA / workload (T3.1b).** A pilot who has been evading inbound missiles for a while loses
the picture: their situational awareness (`Pilot.SituationalAwareness`, 0..1) decays under
high workload — flying an evade of an inbound missile — fully over 45 s, and recovers over
15 s once the threat is gone. (The physiological cost of sustained load is the G-LOC
model's; SA is the *cognitive* cost of threat overload.) A degraded SA stretches the
reaction gate's delay (above) **per kind**: trained reflexes (evade, SAM break) degrade only
mildly (×1.5 at zero SA) while deliberate decisions (attack entry/disengage, RTB, a state
change, a new maneuver) degrade more strongly (×2) — a fatigued pilot thinks about tactics
about twice as slowly, but the trained missile-break reflex stays mostly sharp. The SA at
the moment a decision is *armed* sets its delay (a pending decision keeps the fatigued
delay even if SA recovers while it waits). At full SA every factor is 1 (the T1.4
behaviour, unchanged), and an unconscious (G-LOC) pilot is out of control — not working —
so their SA recovers while they are out. The whole model is a pure function of the workload
history and dt (no RNG), so the battle stays deterministic.

**Skill effects (T3.1c).** Skill shapes how a pilot works the fight, in three places:
*Track quality* — a better pilot gets a better track out of the same sensor: the observer's
skill scales their radar contact quality (×0.85 at skill 0 .. ×1.15 at skill 1, 1.0 at the
default 0.5, so a default-skill pilot is unchanged); the quality is the observer's
*effective* track quality (sensor × pilot), which is what the launch gate, the per-target
best-contact selection, and the data-link merge consume. *Shot discipline* — the T1.5
quality bar is inverted per skill: `MinQualityForSkill = 0.35 + 0.20·skill`, so a poor
pilot fires on whatever track it has (0.35 at skill 0) while a top-skill pilot holds fire
until the track is good (0.55 at skill 1; 0.45 at the default 0.5 — the same bar as
before). Unjammed radar tracks are always ≥ 0.6, so the bar only really bites on jammed
tracks: under the burn-through model (T3.2(a)) a jammed track's quality is typically well
below the bar, so a radar missile on a jamming target is a rare, long-range shot rather
than the norm. *Reaction variance* — a poor pilot is not only slow but inconsistent:
when the reaction gate arms a decision it stretches the delay by a uniform draw from the
battle RNG, ±30% on a deliberate decision and ±15% on a trained reflex at skill 0,
shrinking linearly to zero at skill 1 (a top-skill pilot is exactly on time). The draw
happens once per armed decision (a re-trigger of what is already pending consumes none),
so same seed ⇒ same draws ⇒ same battle.

**Damage and attrition (T4.3(c)).** Damage degrades the whole jet, not just its g: the
`EffectiveMaxG` precedent (linear damage ramps with a floor) extends to the sensor suite
and the weapons. `EffectiveSensorFactor` (0.5 + 0.5·Integrity) shrinks the radar, IRST,
and IR-seeker reach — the sensors run earlier in the tick and read the observer's own
integrity, and the pilot's sensor-range fire-control term carries the same factor
(decision/gate agreement); visual range is the pilot's eyes and is not damageable.
`EffectiveGunRate` (the same ramp) slows a jammed gun mount. Missiles are binary —
`MissilesServiceable` (Integrity ≥ 0.5): a jet hit by a missile (fuze damage 0.5–0.9)
that survives takes its launch/arming systems with it, so the fire gate (`TryLaunchMissile`,
`TryLaunchArm`) refuses every missile and the pilot's envelope decision agrees. And a
badly damaged pilot aborts the mission: below `AbortIntegrity` (0.35) the RTB trigger
fires exactly like a fuel emergency (same discrete decision, same reaction gate, cause
named in the event), the jet flies home and lands — a landed jet is safe but no longer
flying, so the battle-end check (the flying count) reads it as out of the fight. That is
the attrition end condition: a wing that bleeds damage runs out of fighters without a
total wipeout — its jets abort one by one, land, and when the last one is down or home
the battle is decided. (A jet flying home still counts until it lands or is shot down:
a wounded jet on its way home is a real target.) The thresholds are representative doctrine
values, no published anchor (the representative-data convention); at full integrity every
factor is 1.0, so undamaged battles are bit-for-bit unchanged. Known gaps: a damaged
jammer is not yet modelled (the EW side reads the pristine `JammerPower`), and ground
units/ships keep their own simpler damage rules.

## Data-driven design

The core has **no per-type classes**. Aircraft, missiles, maps and weather are plain data;
a new type is a new data file (or a new in-memory object), never a new subclass. This is
the single most important design rule in the project.

- **`AircraftModel` vs `Aircraft`.** `AircraftModel` is the *static definition* (mass,
  wing area, drag, thrust, ceiling, sensor ranges, default weapons) — loaded from
  `data/aircraft/*.json`. `Aircraft` is the *runtime state* of one jet (position,
  velocity, fuel, loadout, contacts, pilot). Many `Aircraft` instances share one
  `AircraftModel`.
  Propulsion is era-appropriate (T4.2a): a jet's `maxThrust`/`militaryThrust` are
  constant-N figures with the √(ρ/ρ₀) turbine falloff, while a propeller (`propeller:
  true`) declares its rated shaft power (`propPower`, kW) and the flight model turns it
  into thrust as T = P·η/v (η = 0.85, the peak of a constant-speed metal prop), capped
  at `maxThrust` (reinterpreted for props as the *peak* thrust, P·η/design speed). A
  supercharged piston engine holds power with altitude (no density falloff); a
  turbine does not. Drag carries a wave-drag rise past the airframe's `criticalMach`
  (the shared `FlightModel.WaveDragFraction` shape, also used by the missile energy
  model), and there is **no top-speed clamp**: a full-throttle airframe settles at its
  thrust = drag equilibrium, so a prop's and a jet's top speeds are physical, not
  plateaus (`maxSpeed` remains the published figure the pilots use as their "fast"
  reference).
   Turning is era-appropriate too (T4.2c): the requested yaw rate resolves against two
   physical limits. The *sustained* bank is the G limit further limited by what level
   flight can hold at this (speed, altitude) — the largest load whose induced drag the
   thrust balances (`FlightModel.SustainedLoadFactor`) — so the sustained turn rate falls
   with altitude (thin air raises the induced cost while thrust falls off; a prop loses
   it fast, a thrust-rich jet keeps it). The *instantaneous* bank (beyond the sustained
   limit, trading excess energy) is capped at the hard G limit *and* the wing's lift
   capacity (ClMax·qS/(mg) — the AoA limit): below the corner speed for that load the
   wing cannot hold it and the turn stalls out. Where neither new limit binds (low AoA:
   dense air, speed above corner) the bank law is exactly the pre-T4.2c one.
   Guns are per-airframe data too (T4.2b): `gunCaliber` / `roundsPerMinute` /
   `muzzleVelocity` / `burstMass` (plus a nose-vs-wing `gunMounting`) describe one
   *representative round* of the installation — a mixed gun/cannon fit is modelled by
   a single round whose energy is the fit's rate-weighted average per round (per-pass
   energy ÷ rounds-per-pass: a gun that fires faster contributes more rounds) and whose
   muzzle velocity is the largest-caliber barrel's. The physics
   derives from it: fire rate from rpm, bullet speed and lead from muzzle velocity,
   per-round damage from the round's kinetic energy (scaled against a .303 reference
   round), and aim dispersion from muzzle velocity and mounting (wing guns scatter
   wider). An airframe with no spec (all zero) keeps the generic gun — 1200 rpm,
   1000 m/s, 0.02 damage — so spec-less files fight exactly as they did pre-T4.2b.
- **`MissileType` + `MissileCatalog`.** A missile is *self-describing*: its own Fox number
  and radar-vs-IR flag, plus its flight/guidance tuning. The Fox number also encodes the
  seeker's guidance mode (T3.4): a **semi-active** seeker (Fox 2, SARH) is a passive
  receiver that can only track while the *launcher's* radar keeps illuminating the target
  — a shot whose illumination is lost (the target leaves the radar's range/aspect, is
  jammed past burn-through, or the launcher turns away) goes blind and flies pitbull to
  its last intercept solution, while an **active** seeker (Fox 3, ARH) homes
  autonomously, fire-and-forget. T4.1(b) applies the illumination geometry: the launcher's
  radar must be on and the target inside a ±60° antenna gimbal (`MidcourseContact`), read
  from the launcher's *own* picture — a semi-active shooter that turns cold to defend
  loses its shot, while the active missile keeps the data-linked picture. That asymmetry
  is why the F-16's fire-and-forget AIM-120 outperforms the MiG-29's lock-dependent R-27
  against a maneuvering, jamming defender. Types live in a `MissileCatalog` held by the
  battle (defaulting to the built-ins, or loaded from `data/missiles/*.json`).
  An airframe *names* its missiles in its JSON; the names are resolved against the
  catalog at load time, so each airframe (in any era) fields its own realistic load.
  The flight model is a **boost/sustain/coast energy model** (T2.1): the type declares a
  mass, a propellant, a thrust profile, and an aerodynamic drag/lift, and
  `MissileKinematics` integrates the speed (thrust − drag − gravity) and bounds the turn
  by the available aero g (`q·S·ClMax/m`). A type without those fields falls back to the
  legacy constant-speed model, so old data keeps working. The **guidance law** (T4.3(a)) is
  **proportional navigation** (`GuidanceLaw.PnAcceleration`): the commanded acceleration is
  `N·V_c·λ̇` (N = 4) — the LOS rate taken directly from the guidance estimate's relative
  motion, scaled by the closing speed — so the missile nulls the line of sight (a
  collision-course fly-out) instead of chasing an extrapolated intercept point; the closing
  speed is clamped at zero, so a non-closing aspect gets no command instead of a reversed
  one (the honest PN beam weakness that the T4.3(d) notch evasion exploits). The launch gate's
  two-body mirror keeps its coarser lead-point predictor — a deliberate boundary: the gate
  is a launch filter, not the fly-out. The same model is integrated over
  a straight flight to estimate the **launch envelope** (T2.1b): the maximum range and the
  *no-escape range* (the range within which the missile can still close on a fleeing
  target), both as a function of launch altitude/speed and target altitude. The launch gate
  and the pilot's weapon selection use that estimate (see [Honest sensing](#honest-sensing)).
   The **IR launch doctrine** (T4.3(b)) adds an aspect term: an IR seeker acquires on the
   target's heat signature, so its lock range scales with the *signature aspect* — the angle
   between the target's heading and the bearing from the target to the observer
   (`IrPhysics.SignatureAspect`; 0 = the cold nose faces the observer, ±π = the exhaust
   plume does) — through the reviewed aspect factor (front 0.4× / side 0.7× / rear 1.0×)
   and the weather factor (`IrPhysics.SeekerLockRange`). A shot beyond that aspect-scaled
   lock is refused (`TryLaunchMissile`, IR types only — a radar seeker's lock does not
   scale with the heat signature), and the pilot's envelope decision carries the same check
   so decision and gate agree. The gate reads the contact's estimated position + velocity
   (honest sensing); a zero-velocity estimate resolves the unknown aspect to the side
   anchor. A new optional `minLaunchRange` field (default 0) carries the warhead-arming +
   seeker-acquisition distance (500 m on the IR data — a representative value, no published
   anchor). The rear-aspect Pk boost and the flare model read the *same* signature
   geometry: the exhaust side is the hot side for the lock, the Pk boost, and the flare
   effectiveness alike — one convention, pinned by a consistency test.
- **Maneuvers.** Combat maneuvers are data too: a `ManeuverKind` plus its metadata in
  `Maneuvers` (25 named CFMs — combat spread, break, notch, scissors, yo-yos, immelmann, split
  S, lag displacement roll, … — each with a scope, purpose, and duration). There is no
  per-maneuver class, and the fixed-duration profiles are retired (T2.5d): the duration
  survives only as a safety cap. The closed-loop BFM (T2.5) decides *when* and *how
  hard*: `BfmState` (`AI/BfmState.cs`) is a pure snapshot of the engagement between a jet
  and a target *estimate* — angle-off, range, closing/cross-track rates, aspect,
  elevation, specific energy (Ps), corner speed, and the energy margin above the corner
  state — and `BfmController` (`AI/BfmController.cs`) maps each maneuver onto a guidance
  law (pursuit/lead/lag aim, break, notch, scissors, yo-yo, roll, reposition) that computes its
  commands from that state each tick, so the turn effort and the afterburner follow the
  geometry and energy instead of a clock. Each maneuver has a trigger (it fires only when
  its geometry/energy condition holds — including the defensive trigger, which makes a
  chased jet run break/scissors/extension by energy instead of orbiting its pursuer) and
  an exit condition (the maneuver ends once that condition no longer holds — a yo-yo ends
  when its speed goal is met, a scissors when the reference has swung around or the
  defensive trigger no longer holds, a guns pass when the pass is flown through); the old
  fixed duration is kept only as a safety cap, and a 1 s minimum commitment keeps a
  just-started maneuver from flapping. `ManeuverKind` stays the label for events and
  TacView; the commands come from the controller.
- **`MapFile` and `Weather`** are plain data as well (see
  [`adding-content.md`](adding-content.md)). `Weather` is also *time-varying*: each parameter
  is a base value that can oscillate over the battle clock (`base + amplitude·sin(2π·t/period +
  phase)`); a zero amplitude is static, so the historical fixed weather is unchanged. The
  oscillation is a pure function of the sim clock (no RNG, no wall clock) → deterministic.
  It is also a *spatial field* (T3.3): conditions can vary by location and altitude through
  two mechanisms, both pure functions of (position, time) — a **wind shear** (the wind
  veers and strengthens with altitude, building over its scale height: 0 at the surface,
  → full at altitude) and a **moving front** (a line of bad weather — extra cloud, rain,
  cooler air, a wind shift — that sweeps across the map at its speed; the transition is a
  linear blend over the front's width, and the t = 0 anchor is a fraction of the map).
  Consumers that need local conditions sample the field at the entity's position
  (`sim.WeatherAt(pos)` → `Weather.At`); with every spatial parameter at zero (the default)
  the field is constant and `At` returns the weather itself, so existing battles are
  bit-for-bit unchanged. The global `Weather` properties (the HUD summary, the TacView
  line, the battle-start event) keep reporting the reference conditions.

The payoff: adding a new airframe, missile, or map is a **data change**, not a code
change, and it needs no per-type special cases anywhere in the sim.

## Honest sensing

There is **no god view anywhere**. A pilot acts only on what its own sensors and its
faction's data link tell it:

- `Aircraft.Contacts` — the pilot's contact picture: its own radar/IR/visual detections
  **plus** contacts shared by same-faction aircraft over the data link.
- `Aircraft.OwnContacts` — only its own sensors (used by the RWR/MAW logic).
- `Aircraft.GroundContacts` — ground emitters (radiating SAM sites / radars) the aircraft's
  own radar detects (T3.2(c), SEAD). Kept *separate* from `Contacts`/`OwnContacts` on
  purpose: those hold aircraft and feed the air-to-air logic + the data link, which must not
  see ground units. Only the SEAD trigger reads this list.
- `BattleSimulation.GroundPicture(faction)` — the faction's combined ground-radar picture
  (best contact per target), used by SAM sites for target selection and shared with
  friendly aircraft.

Sensors are range-limited, aspect-limited, and weather-degraded; terrain blocks line of
sight — and so do **cloud volumes** (H2): `Weather.CloudCells` are discrete occluders for
the optical/IR sensors (`OpticallyBlocked` — exact segment-vs-cylinder geometry; a
visual/IR-lock/IRST ray through a cell, or ending inside one, yields no contact, while
radar is all-weather and passes through). The gate sits beside the terrain march, a blocked
pair leaving an existing track coasting exactly as it does for terrain masking. The same
optical physics reaches the weapon (H3): an IR missile's own seeker is gated by
`OpticallyBlocked` on the missile→target ray — a cloud-blocked seeker folds no measurement
and the missile coasts on its last velocity (the existing guidance fallback), re-acquiring
through the stale-track reset when the ray clears; radar seekers (SARH/ARH) are all-weather
and pass through. The wind
also drives turbulence — a deterministic gust (pseudo-noise over position and time, no RNG)
that `FlightModel` adds to the air-mass drift — and icing (cold, moist air costs thrust via
`IcingFactor`); both are inert under clear weather. A contact is a *track* (position +
estimated velocity + quality), not the target object — a pilot never holds a reference to an
enemy `Aircraft`.

A pilot also acts only on **trustworthy** tracks. A contact carries a `Quality` (0..1) and
an `IsCoasted` flag: a *coasted* contact is a pure extrapolation of the last track (emitted
while the target is temporarily masked), and a *jammed* or far radar track has a low
quality. The launch gate (`Contact.IsLaunchWorthy`) refuses to fire a weapon on a coasted
track or on a radar track below a quality bar, so a stale or jammed picture cannot waste a
missile; a fresh IR or visual lock is always launch-worthy (short-range, high confidence).
The quality bar scales with skill (`Contact.MinQualityForSkill`: 0.55 at skill 0 → 0.35 at
skill 1, 0.45 at the default 0.5) — a better pilot will shoot on a worse track. The gate
lives in both the pilot's `InEnvelope` (weapon selection) and `WeaponsSystem.TryLaunchMissile`
(the fire gate), so the decision and the gate agree.

**Track quality over time (C7).** Radar tracks vary in time too. `RadarPhysics` carries two
quality-only terms — the **scan ripple** (`ScanFactor`: a 4 s-period, 0.25-depth cosine in
the beam-to-target azimuth difference, quality 1.0 when the beam dwells on the target and
0.75 on the far side, each observer's phase offset by a golden-ratio fraction of its id so
no two radars sweep in lockstep) and the **track confirmation** (`ConfirmationFactor`:
quality rises toward a +30% maximum as the track is held, 6 s time constant, restarting
after a fix gap over 0.5 s — a re-acquired track is re-confirmed from scratch). Both ride
the air *and* ground radar paths and multiply the *reported* fire-control quality — the
freshness the launch gate, the data-link merge, and the target selection read — *after* the
per-target best-sensor selection, which still reads the base quality (which sensor sees the
target best is a stable physical fact — range and precision — not something the beam's phase
should flip tick to tick). Detection *membership* is untouched: the range / LOS / clutter /
notch gates still decide whether a target is in the picture at all — a radar holds its track
file across scans, it does not blink the target out of sight. Coasted tracks (the pure
staleness estimate) skip the fold — the launch gate already refuses them — and the SEAD
ground-emitter picture (which emitters are radiating) is likewise untouched. Neither term
draws RNG — both are pure functions of geometry, the scan clock, and the track's history —
so the determinism contract holds.

**The data link is not ideal (T3.2(e)).** The shared picture a receiver merges is not the
sharer's *current* picture: it is the faction's picture from `DatalinkPhysics.Latency` (1 s)
ago — the link's one-way latency — so a shared track's position is stale by that much (a
target has moved on by v·Latency since the snapshot was taken). Each shared contact's
quality also falls with the range from the *receiver* to the target
(`DatalinkPhysics.QualityFactor`, ≈ ×0.5 at 200 km) — a far track is a faint one — and enemy
jamming near the receiver loads the link (the sum of the loads of every transmitting enemy
jammer inside its own envelope, mapped through `JammingPhysics.QualityFactor`), degrading the
whole shared picture: in the merge zone, where the nearest enemy is jamming, a receiver's
shared picture can fall far below the launch bar even though the sharer's own picture is
fine. A receiver's *own* sensor contacts never cross the link, so they are untouched by it;
the degradation applies only to what arrives over the link. The engagement picture (who has
a live long-range missile on whom) is shared *without* delay: it is a coarse coordination
signal, and a missile's flight time dwarfs the link latency. None of this draws RNG — the
latency, the range falloff, and the jamming load are pure functions of the geometry — so the
determinism contract holds.

**The picture order is explicit (T3.4).** The merge itself is an order-independent "best
quality per target" reduction, so *which* contact a target has does not depend on merge
order. But the *order of the resulting list* is a contract: consumers break ties by list
position (a pilot's "first head-on threat", a SAM's nearest-target tie, the squadron's
nearest-contact point). That order used to be whatever the backing `Dictionary` happened to
enumerate — an implementation detail, not a guarantee. Every contact list the link (and the
ground picture it draws on) now emits is **sorted by target id**, a total, stable,
platform-independent order.

**Jamming and burn-through (T3.2(a)).** A jamming target degrades a radar's picture in a
*range-dependent* way, modeled by `JammingPhysics` (pure functions — no RNG, so the
determinism contract holds). The jammer sits on the target, so its noise and the target's
radar return arrive at the radar together: the return decays as 1/R⁴, the jamming as 1/R²,
and the radar's noise floor is range-independent. Detection requires the return to beat the
*combined* floor (noise + jamming), which yields a single **burn-through radius**: the radar
sees the jamming target only inside it — the return "burns through" the jamming as the
target closes. The radius is `R₀/√x`, where `R₀` is the radar's unjammed range against that
target (RCS aspect, clutter, notch, and weather already folded in) and `x` is the positive
root of `x² = 1 + c·x`, with `c` the jamming load at `R₀`. Without a jammer it is the
identity; in the strong-jamming limit it approaches `R₀/√c`. Track *quality* degrades with
the jamming load at the contact's range — `1/√(1+load)`, where the square root reflects
the radar's clutter/MTI processing resisting the jamming (confidence falls slower than the
raw SNR) — and the base quality ramp is normalized by the burn-through radius, so a jammed
track is worst close in, exactly where the jammer's signal is strongest. The jammer's
*power* (watts, `AircraftModel.JammerPower`) sets the load; its `JammerRange` is the
envelope within which it transmits. **The pilot schedules the jammer (T3.2(b))**: it
transmits while a radar threat is present (an RWR alert, a ground-RWR alert, or an inbound
missile) and keeps transmitting for a 5 s quiet window after the last warning, then goes
dark. The window bridges the 3 s coast gap of the RWR picture (a track coasts for up to 3 s
after its last fix): without it the jammer would blink off in the coast gap and let the
enemy radar re-acquire the jet unjammed. Ground radars are twice as jamming-sensitive as
air radars (a large dish gathers more of the noise), so the same jammer burns through a
ground picture more deeply. The practical consequence: a jamming target's radar track sits
below the launch bar at close range, so radar-guided missiles rarely fire on it — the
jammer defends the close-in fight (and motivates the SEAD response, T3.2(c)).

**Anti-radiation seeking (T3.2(c)).** A missile whose `MissileType.IsAntiRadiation` is set
homes on *radiation* rather than an RCS/IR return, in two roles that share the flag.
**Home-on-jam**: a ground-launched anti-radiation missile (the generic SAM) locks onto its
target's *jammer* while it transmits — a bright beacon that gives the seeker a tighter,
range-independent lock than the noisy RCS return. This is the double-edged sword of
jamming made concrete: jamming blinds the enemy's sensors (above) but beacons the jet to
the enemy's anti-radiation missiles; a non-jamming target gives no beacon, so the quiet
window (T3.2(b)) is what keeps the jet's missiles from getting that bright lock.
**ARM/SEAD**: an air-launched anti-radiation missile (the ARM) selects and homes on the
best *radiating* emitter — a ground SAM site, or a radiating aircraft — SAM-priority, then
nearest, and re-selects (or goes dark) if its target stops radiating. The missile's target
resolves to an aircraft **or** a ground unit, with a ground-aware proximity fuse and a
static-target terminal Pk; a fixed ground asset does not maneuver, so the seeker applies no
velocity/acceleration lead to it. The pilot's `TrySead` fires the ARM when its own radar
detects an enemy ground emitter inside the ARM's launch envelope (the picture is
`GroundContacts`, above) — which works even while the jet is jamming, because its jamming
blinds the *ground* radar to it, not the reverse. The air-to-air weapon selection
(`ChooseWeapon`/`InEnvelope`) excludes anti-radiation missiles: the ARM is a SEAD/ground
weapon, not an air-to-air candidate.

The launch gate also enforces the **launch envelope** (T2.1b/T4.1b): a missile is only fired
if the target is within its *no-escape range* — the range within which the missile can still
intercept the target before it runs out of energy. T4.1(b) made that estimate a full
two-body integration: the defender flies straight through the evade reflex (the T1.4
0.5 s representative), then runs the live `DoEvade` profile — T4.3(d): a **radar-guided**
missile is *notched* first (the beam held level for the `Notch` safety cap, the live
`Notch` law), an IR missile gets the plain break to the beam with a shallow dive when the
defender can out-turn the missile, or a turn cold directly away from the missile (the live
fallback) — and a full-rate dive and the afterburner when it cannot. The defender's
evasion *policy* — the phase timing (the Break/Notch safety caps), the climb rules, the
altitude floor, the hard-bank turn skeleton — is one shared card, `AI.DefenderProfile`
(B1), that the live `BfmController` reads too; each side keeps its own integration
fidelity (the gate: a representative airframe in the two-body model, a 0.5 s reflex). And
the
missile flies the gate's own two-body `Intercept` — a coarser lead-point predictor, a
deliberate T4.3(a) boundary: the gate is a launch filter, not the fly-out, which now flies
proportional navigation — plus the `StepSpeed` energy model, from the live
missile's initial state (the L2 inherited launch velocity), with the swept proximity fuze
and a terrain kill. The design `LaunchRange` is kept as a hard cap on top. The estimate is
memoized per (type, geometry class) on the canonical inputs, so the gate runs for every
missile × contact every tick without a per-call integration. The gate's approximation
constants — the quantization bands (shared by the memo key and the canonical inputs), the
two-body integration steps, the boundary search's resolution — live in the central tuning
registry, `Tuning.Gate` (B3). The pilot's `InEnvelope` and
the fire gate use the same estimate, so the decision and the gate agree; the pilot's launch
aggressiveness (`LaunchRangePct`) scales the usable range so a conservative pilot waits
until the target is closer than the full envelope.

Countermeasures are deployed on the MAW's *estimated* range (a passive bearing+range
measurement, not the missile's true position), one burst per missile. The burst's decoy
probability (T2.2b) is a function of the engagement **geometry**, not a flat skill roll:
the aspect (flares work best from *behind* — the seeker sees the bright flare ahead of the
target's engines; chaff works best from *ahead* — the cloud sits between the seeker and the
target), the angle-off (a head-on closing missile leaves less time for the decoy to
separate), and the range (the closer the missile, the less time the seeker has to re-lock
onto the decoy). Skill is a modest multiplier on top — a good pilot times the burst better,
but geometry dominates.

**Emission control.** A true-stealth airframe (`AircraftModel.Stealth` — the F-22, F-35C,
F-35A, and J-20) flies silent: the pilot keeps its radar **off** except while in `Attack`,
when it turns it on to get a fire-control fix and launch. The runtime states are
`Aircraft.RadarOn` and `Aircraft.JammerOn` (T3.2(b): the pilot schedules the jammer — on
while a radar threat is present, plus a quiet window after the last warning), both set by
the pilot at the end of each tick; the sensors, the RWR picture, and the jammer gate read
them with a **one-tick lag** (they run earlier in the tick), the same deliberate-lag
pattern as the jammer read. The consequence is the roadmap's headline: a stealth jet with
its radar off makes no radar fixes, is absent from the enemy's RWR (a radar that is off
emits nothing — including its *coasted* tracks, which the RWR picture skips), and keeps
its jammer dark — the jammer gate applies the same discipline to the pilot's scheduling
intent, so a silent jet does not switch on a louder transmitter (the one exception is an
inbound missile: self-protection beats stealth); yet it still detects the target with its
passive IRST and still receives its allies' tracks over the data link. The launch stays strict: a stealth jet may *enter* `Attack` on a fresh passive
picture (the in-envelope gate is relaxed for fresh, non-coasted contacts on stealth
airframes only — otherwise a silent jet could never attack a BVR target at all), but it
*fires* only on a live radar/IR/visual fix, so it turns the radar on and launches on
the next tick. Silent until launch. For non-stealth airframes every one of these terms
is a no-op (their radar is always on), so their behaviour is exactly the pre-T2.4 one.

**Identification and ROE (I3 — opt-in).** With the IFF model on (`Scenario.Iff`, default
off), every contact also carries an `Identification` — what the observer *knows*, stamped
at detection by `SensorSystem.Identify` (a pure, RNG-free, sensor-source-independent
function): a civilian airframe → `Neutral`, the other coalition → `Hostile` (the
enemies-only invariant), a same-coalition airframe → `Friendly` when its transponder
answers (`Aircraft.IffOn`) and the airframe is equipped (`AircraftModel.HasIff`), else
`Unknown`. It rides the track (a coasted contact keeps it instead of reverting to
Hostile) and the data link. The squadron's `Roe` (`HostilesOnly` / `WeaponsFree`) decides
on that identification which contacts may be engaged — `RoeRules.Permits` is the *single*
predicate the pilot's targeting gates (`AcquireTarget` / `MayEngage`, order adoption) and
the weapons release gates (the A2A missile gate, the gun gate) both read, so the decision
and the gate can never diverge: Hostile is always engaged, Friendly is always held (you do
not shoot your own on a known track), Unknown / Neutral only under `WeaponsFree`. A
release at a non-hostile logs `RoeViolation`; a same-coalition hit logs `Fratricide`
(both appended to `SimEventType` after `Sunk` — golden-safe: the fingerprint hashes
ordinals, not messages). `CivilianSpec` fields the traffic: `Classification.Civilian`, no
pilot (the pilot-less flight model holds a fixed transit), no weapons. With the model off
(the default — every existing battle) the picture stays enemies-only and the gates are the
bare faction checks, so the simulation is bit-for-bit the pre-I3 one; bombs / ARM / AShM
target ground and sea and carry no ROE gate in either mode.

Every dynamic object — aircraft, missiles, ground units (stations + vehicles), ships, and
bullets — implements `IEntity` (`src/AirCombat.Core/Entities/IEntity.cs`):

> id, name, faction, kind, position, velocity, roll/pitch/yaw/heading, airspeed, g, angle
> of attack, fuel, radar state, integrity, alive, and `ToGeo`.

`BattleSimulation.AllEntities` is the combined view over all of them. This one interface
is what lets a front-end (the terminal HUD, the web SVG map, the TacView exporter) iterate
a single collection and render *everything* without special-casing each kind. `GeoTransform`
(on `BattleArea`) converts local meters ↔ WGS84 for any `IEntity` via `ToGeo`.

## The determinism contract

A battle is a pure function of its **scenario + seed**. The guarantees, and what upholds
them:

- **Campaign state (K3).** A campaign battle is a pure function of **scenario + seed +
  campaign state** — the attrition overlay is a build-time input (`Scenario.Build`'s
  optional parameter), and a build without one is byte-for-byte identical (the golden
  holds by construction). A campaign replay is deterministic: the same campaign file +
  rosters + catalog + maps rebuild the same trajectory, mission for mission.

- **Seeded RNG.** One `System.Random` per battle, seeded from the scenario. Every
  stochastic decision (sensor noise, seeker error, Pk rolls, per-pilot skill spread) draws
  from it in a fixed order.
- **Fixed timestep.** 0.1 s ticks; no variable `dt`, no wall clock.
- **Fixed tick order.** The sense → decide → move → fire order above, over stably-ordered
  collections.
- **Explicit collection order (T3.4).** Where a consumer reads a list in an order-sensitive
  way (tie-breaks), the list's order is set by an explicit sort (e.g. contact pictures are
  sorted by target id), never left to a `Dictionary`'s enumeration — an implementation
  detail that is not part of the contract.
- **No async, no concurrency, no DI.** Nothing can introduce a non-deterministic ordering.
- **Observers are read-only.** The TacView exporter (and any future front-end) reads sim
  state and never mutates it or touches the RNG, so observing a battle cannot change it.
  The same contract covers the *diagnostic records* the sim appends as it runs — the
  datalink lock losses (`LockLoss`) and the weapon shot records (`Shot`, T3.5): they are
  written by the weapons system at each resolution, but no sim logic reads them back and
  they never touch the RNG, so recording them cannot change the battle. They are the data
  source of the validation harness (which would otherwise have to parse display-only
  event messages — and gun hits raise no events at all).

The contract is pinned by tests: `BattleSmokeTests` runs full battles twice with the same
seed and asserts the trajectories, events, and outcomes are identical (the 80k-tick
canaries are tagged `[Trait("Category", "Slow")]`).

**Cross-platform (T3.4).** Determinism is not only *within* a platform — the same seed
must give the same battle on Windows and Linux. `BattleFingerprint` (Core) reduces a
battle to a stable SHA-256: the sequence of event types (exact enums) plus the durable
final state (every aircraft / ground / ship, sorted by id, positions rounded to 1 m,
invariant culture) plus the result. The coarse, culture-invariant serialization is immune
to ulp-level floating-point drift and to the machine's culture, so the same battle hashes
identically on every platform. `DeterminismTests` asserts a fixed-seed modern battle
hashes to a committed golden constant (computed on Windows) — run in CI, it fails if any
platform diverges — and that the fingerprint is stable for a fixed seed and distinct
across seeds.

**Replay (C6, extended by M1).** The same fingerprint doubles as a replay check:
`ReplayFile` (Core) is a versioned JSON record of a battle's *inputs* (scenario, seed,
map, weather, the tuning knobs — and, from format 2, the per-tick player-input log: the
manual-flight values, weapon / countermeasure / selection commands, and squadron orders a
session with a player jet carried) plus the recorded fingerprint — under the determinism
contract the inputs fully determine the session, so there is no need to record the battle
itself. The terminal's `--record`/`--replay` write and verify those files: a replay
rebuilds the battle from the file, re-applies the recorded inputs tick for tick
(`BattleSimulation.ApplyInputs`), re-runs it, and the reproduced hash *is* the reproduced
battle — any drift (edited inputs, changed data, a behaviour-changing edit) flips it.
Format 1 files (the pre-M1 headless record) fail to load with the format message rather
than being misread. Recording stays headless-only: the terminal's interactive controls are
not wired to the manual-flight seam's flight/weapon channels (the front-end tracks land
that wiring), so an interactive session is not yet a seam-driven one — its orders ride the
log via `Squadron.SetOrder`, but the recording feature waits for the cockpit tracks.

**Culture independence (T3.4(f)).** The same discipline extends to *every* string the
product emits: numeric formatting and parsing in Core (`Weather.Summary`, `Vec3.ToString`),
the web viewer's SVG (`MapSvg`, `MapProjection`, `MapRenderer`, `ScaleBar`,
`TerrainSurface`, `BattleRunner`), and the terminal (CLI parsing, the rendered frame,
the display dumps) all use `CultureInfo.InvariantCulture` explicitly. A comma-decimal
machine (de-DE, fr-FR, …) renders and parses byte-identical output — in the web viewer
this is a correctness requirement, since "123,4" inside an SVG coordinate would parse as
two numbers. `CultureRobustnessTests` (in the Core, Web, and Terminal test projects)
pin the contract by producing each output under both the invariant and a de-DE culture
and asserting byte-identity; CI runs with real ICU (the old
`DOTNET_SYSTEM_GLOBALIZATION_INVARIANT` mask is gone — it hid exactly this class of bug).

## The front-ends

- **`AirCombat.Terminal`** — an isometric ASCII renderer + keyboard commands + game loop.
  You are a general: pick a squadron, issue a general order; the AI pilots execute it.
  Also hosts the `--tacview` export and `--map`/`--scenario`/`--seed` options.
- **`AirCombat.Web`** — a Blazor WebAssembly app that runs the **same** `BattleSimulation`
  *in the browser* and renders an isometric SVG map (diamond ground plane, altitude
  drop-lines) + HUD. The `data/` JSON ships as embedded resources (a browser has no
  filesystem). Because it runs the identical core, the web viewer shows the exact same
  battle the terminal would for a given seed. K2 adds the scenario editor: drag units on
  the map, set loadouts/waypoints, then run or export the edited scenario as the same
  `Scenario` JSON (`ScenarioLoader` in Core — the round-trip rebuilds the same battle).
  K4 adds the after-action review: when the battle ends, the viewer opens the AAR panel —
  Core's `AarReport` (a pure observer over the `Shot` records + the event stream, its
  stats layer the validation harness's own `EngagementOutcome`) rendered as the result,
  the losses, the weapons table, the kill timeline, and the filtered event stream.
- **`TacViewExporter`** — a pure observer in Core that writes the battle to the TacView
  ACMI format for 3D replay. See [`tacview.md`](tacview.md).

## Where things live

| Area | Location |
|---|---|
| Simulation loop + state | `src/AirCombat.Core/BattleSimulation.cs` |
| Flight physics | `src/AirCombat.Core/FlightModel.cs` |
| AI pilots | `src/AirCombat.Core/AI/Pilot.cs` (the tactics state machine — the orchestrator), its collaborators: `AI/PilotPhysiology.cs` (G-LOC, SA, reaction gate), `AI/PilotWeaponEmployment.cs` (launch envelope, missile choice, cooldowns, SEAD), `AI/PilotEvasion.cs` (missile evade, head-on defense), `AI/PilotRadio.cs` (radio calls); `AI/Maneuvers.cs` (maneuver metadata — durations are safety caps), `AI/BfmState.cs` + `AI/BfmController.cs` (closed-loop BFM: laws, triggers, exits), `AI/Radio.cs` (radio phrases) |
| Manual flight (M1) | `src/AirCombat.Core/AI/ManualInput.cs` (`ManualInput` — the player's flight commands per manual jet; `ManualCommandKind` — the gun / Fox 1-3 / cycle / countermeasures commands), `ManualInputLog.cs` (`InputLogEntry` / `ManualFlightRecord` / `ManualCommandRecord` / `OrderInputRecord`). The seam: `Pilot.Manual` non-null bypasses the AI state machine *and* its collaborators (the manual path rides the same command channels + the same honest weapon gates); `BattleSimulation.InputLog` records every player-intent channel per tick and `ApplyInputs` re-applies it; `ReplayFile` format 2 carries the log |
| Sensors / EW | `src/AirCombat.Core/Sensors/` (air), `GroundSensorSystem.cs` (ground), `EW/ElectronicWarfareSuite.cs` |
| Weapons | `src/AirCombat.Core/Weapons/` (`WeaponsSystem`, `Missile` + `MissileType`/`MissileCatalog`, `MissileTypeLoader`, `Bullet`, `GunPhysics` + `GunMounting`, `GuidanceLaw` — the proportional-navigation law the live `Steer` flies) |
| Ground / naval | `src/AirCombat.Core/Ground/` (`GroundUnit`, `GroundRadar`, `SamSite`, `GroundVehicle`), `Ship.cs` |
| Aircraft | `src/AirCombat.Core/Aircraft/` (`Aircraft`, `AircraftModel`, `Loadout`, `AircraftModelLoader`, `Refueling` — the K1 transfer step) |
| Setup / maps | `src/AirCombat.Core/Scenario.cs`, `BattleArea.cs`, `MapLoader.cs`, `ScenarioLoader.cs` (K2 — the scenario JSON format: parse / resolve / write, round-trip to the same battle), `Terrain.cs`, `Weather.cs` |
| Unified entity / geo / math | `Entities/IEntity.cs`, `Geo/GeoTransform.cs`, `Vectors/Vec3.cs` + `MathUtil.cs` |
| TacView export | `src/AirCombat.Core/TacView/TacViewExporter.cs` |
| After-action review (K4) | `src/AirCombat.Core/AarReport.cs` (`AarReport` / `AarKill` — a pure observer over a battle: the headline, the outcome measurement (reuses the Validation harness's `EngagementOutcome`), the kill timeline resolved to names, the event snapshot; `BattleSimulation.Seed` is the one inert sim addition. The web viewer's review panel is the surface) |
| Determinism fingerprint | `src/AirCombat.Core/BattleFingerprint.cs` (a stable, culture-invariant SHA-256 of a battle's outcome; the cross-platform canary + T3.5 validation harness) |
| Validation harness (T3.5) | `src/AirCombat.Core/Validation/` (`CanonicalEngagement` + `CanonicalEngagements` — the defined matchups; `EngagementOutcome` — kills / Pk / time-to-kill per battle; `ValidationMatrix` — the N-seed runner + band checks; `ValidationBands` — the regression bands, the single source of truth shared by the Slow tests and the terminal's `--validate`), `Shot.cs` (the per-shot diagnostic record); `docs/validation.md` (setup, measured baselines, historical expectations, bands) |
| Central tuning registry | `src/AirCombat.Core/Tuning.cs` (B3 — the review-named scattered constants moved **same-valued**: `Ew.MawDetectionRange` (the MAW band, TODO N4's constant half), `Gate.*` (the no-escape gate's quantization bands / integration steps / scan resolution), `Pilot.PostLaunchCrankDuration`. A *move*, never a *change* — editing a value is a deliberate model change (validation matrix + golden re-pin); `TuningRegistryTests` pins the values) |
| Data | `data/aircraft/` (36: modern + WWII + cold war + the K1 support class — E-3, KC-135R), `data/missiles/` (30), `data/maps/` (9) |

For the contributor's conventions and gotchas (namespaces, `init`-property timing, the
heading/roll conventions), see [`AGENTS.md`](../AGENTS.md). For the terminology, see
[`GLOSSARY.md`](../GLOSSARY.md).

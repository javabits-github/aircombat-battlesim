# Glossary

A reference for the acronyms, definitions, and technical terms used throughout AirCombat.
Each entry is grounded in how the term is actually used in this codebase.

## Aviation & military acronyms

| Acronym | Stands for | Meaning here |
|---|---|---|
| **BVR** | Beyond Visual Range | Combat at ranges pilots can't see each other (the *Modern* era, a ~40×40 km area). |
| **VVR** | Visual Range | Combat within what pilots can see (WWI/WWII dogfights, a small area). |
| **SAM** | Surface-to-Air Missile | A ground-based missile that shoots down aircraft. |
| **RWR** | Radar Warning Receiver | Passive warning that an enemy radar currently has a track on us. |
| **MAW** | Missile Approach Warning | Passive warning of an inbound missile (bearing + rough range, not its true position). |
| **EW** | Electronic Warfare | The suite of RWR, MAW, countermeasures, and jamming on each aircraft. |
| **RCS** | Radar Cross Section | How "big" an aircraft appears to radar; stealth coatings lower it, shrinking radar range. |
| **AGL** | Above Ground Level | Altitude measured from the terrain surface, not sea level (used for radar clutter). |
| **RTB** | Return To Base | A pilot state: flying home (pilots never land; they circle the base). |
| **ARH / AARAM** | (Air-Launched) Advanced Radar Homing | An air-launched radar-guided missile — a "Later" feature, not in the air path yet. |
| **IR** | Infrared | Heat-based sensing and missiles (the prototype's air-to-air weapon). |
| **SEAD** | Suppression of Enemy Air Defenses | Attacking enemy SAM sites / radars — a "Later" feature. |
| **Pk** | Probability of Kill | The chance a launched missile actually hits its target. |
| **LOS** | Line of Sight | Whether a sensor can "see" a target; terrain can block it. |
| **WGS84** | World Geodetic System 1984 | The geographic coordinate system (degrees lat/lon + altitude) used for TacView export. |
| **ACMI** | Air Combat Modeling Interface | The TacView replay file format (`text/acmi/tacview` v2.2). |
| **C2** | Command and Control | The player-as-general model: you issue general orders; AI pilots execute. |

## Flight & aerodynamics

- **Energy model** — The flight model is an *energy* model: it trades speed and altitude
  against each other. Thrust adds energy, drag removes it; the surplus sets the climb rate.
- **Excess power** — Thrust power minus drag power. Positive excess power climbs; the model
  converts it into a climb rate, capped by the service ceiling.
- **Service ceiling** — The maximum altitude an aircraft can sustain (where excess power → 0).
- **Stall** — Below *stall speed* the wing can no longer hold the required load factor; lift
  (and induced drag) saturate. Damage raises the stall speed.
- **Load factor** — The g-load, derived from bank angle (`1 / cos(bank)`). A level flight is
  1 g; a 60° bank is 2 g.
- **Angle of attack** — The angle between the wing chord and the oncoming air; it sets lift
  and induced drag (the lift curve is linear, capped at the stall angle).
- **Bank** — The roll angle in radians; positive = turning right.
- **Heading** — Direction of travel in radians; **0 = north (+Y), increasing clockwise**.
  Implemented by `Vec3.FromHeading` / `Vec3.HeadingOf`.
- **Airspeed** — Total speed, combining horizontal speed and climb rate.
- **Ground speed** — The horizontal speed (m/s); the component that moves the aircraft over the map.

## Sensing & tracking

- **Contact** — A single detected target in a sensor picture: an *estimated* position, range,
  quality (0..1), and source (radar / visual / IR). Pilots act only on contacts.
- **Track** — A smoothed, persistent estimate of a target's position and velocity (a
  constant-velocity Kalman filter). A new raw measurement is folded in by predict-then-smooth.
- **Coasting** — Continuing to emit a *predicted* contact for a target that was briefly lost
  (e.g. masked by terrain) before its track is dropped. Keeps the picture stable.
- **Honest sensing** — The core principle: pilots act only on their own sensor picture (own
  sensors + data-link shares). Estimates carry sensor error; there is **no god view** anywhere.
- **God view** — Acting on a target's *true* state (position, speed, heading). Forbidden in the
  sim; a recurring review finding was to remove leaks of it into aim/fire.
- **Data link** — Shares sensor contacts between allied aircraft (and ground units) in a faction,
  so a data-linked fighter sees what its wingmen and ground radars see.
- **Radar horizon** — The maximum range a *ground* radar can see, limited by Earth curvature and
  the antenna height (a low target disappears over the horizon sooner).
- **Doppler** — A radar's velocity measurement; used as the contact velocity (coarse but stable).
- **Stealth** — A low RCS that shrinks an aircraft's effective radar range against enemy sensors.
- **Sensor types** — `Radar` (long range, coarser), `Visual` (short range, sharp; barely
  affected by stealth), `Infrared` (heat; range scales with the target's size/heat).

## Weapons & electronic warfare

- **Seeker** — A missile's onboard guidance sensor that steers it onto the target once active.
  The IR seeker uses a maneuvering-aware Kalman filter to predict a turning target.
- **Proximity fuse** — Detonates when the missile comes within a radius of the target. It is
  *swept* (tested against the segment from last tick to now) so a fast missile can't tunnel
  through the target between ticks.
- **Lead point** — The point *ahead* of a moving target that a missile or gun aims at, so the
  intercept meets the target where it will be.
- **Flares** — IR countermeasures: hot decoys that trick an inbound IR missile's seeker.
- **Chaff** — Radar countermeasures: reflective decoys that trick an inbound radar missile.
- **Decoy** — A countermeasure (flare or chaff) that diverts a missile's seeker from the real target.
- **Jammer** — Emits noise to degrade an enemy radar's effective range (and thus its track quality).
- **Countermeasures** — Flares and chaff, deployed automatically when a missile is inbound.
- **Engagement envelope** — The range/aspect conditions under which a weapon may be launched
  (gated on the *estimated* target, not its true state).

## Simulation & architecture

- **Determinism** — The same seed + input sequence produces a byte-identical battle. This makes
  battles replayable and unit-testable (the determinism test re-runs a battle and compares state).
- **Seeded RNG** — A single `System.Random` created per battle from the seed; *all* randomness
  draws from it, so nothing else can break determinism.
- **Fixed timestep** — The simulation advances in fixed **0.1 s** steps. No variable dt, no async.
- **Tick** — One 0.1 s step of the simulation. The tick order (sensors → data link → EW → ground
  → ships → pilots → physics → weapons) matters and is fixed.
- **Data-driven** — Aircraft, missiles, maps, and weather are plain data (or JSON files), not
  per-type subclasses. New types are added as data, not code.
- **Entity** — Any dynamic object in the battle: aircraft, missiles, ground units, ships, bullets.
- **`IEntity`** — The unified interface every entity implements: id, name, faction, kind,
  position, velocity, roll/pitch/yaw/heading, airspeed, g, angle of attack, fuel, radar state,
  integrity, alive, and `ToGeo`. `BattleSimulation.AllEntities` is the combined view.
- **Faction** — `Blue` or `Red`.
- **Era** — `WorldWarTwo` / `ColdWar` / `Modern`; sets the default battle-area size (engagement
  ranges scale with era).
- **Battle area** — The rectangular combat space: width, depth, two airfields (bases), a terrain
  model, and a `GeoTransform`. This is the loadable "map".
- **Scenario** — A declarative battle setup (map, weather, squadrons, ground units, ships, seed)
  whose `Build()` produces a runnable `BattleSimulation`.
- **Observer** — A component (e.g. the TacView exporter) that only *reads* sim state and never
  mutates it or touches the sim's RNG, so it cannot affect determinism.
- **Squadron** — A group of aircraft flying a formation under one leader, controlled by general orders.
- **Leader** — The first surviving member of a squadron; it executes the order and the wingmen follow.
- **Wingman** — A non-leader member of a squadron.
- **Callsign** — An aircraft's name (e.g. "Viper 1").
- **Loadout** — An aircraft's weapons: gun ammo, IR missiles, ARH missiles.
- **Formation** — The relative positions of squadron members. The default is *finger-four*.
- **Finger-four** — The standard 4-ship formation: leader, two wingmen abreast-and-low, one trailing low.
- **Task point** — The point a squadron is ordered to fly to / engage at.
- **Order** — A general command issued to a squadron: `Engage` / `Move` / `Escort` / `Hold` / `Rtb`.

## Rendering (terminal)

- **Isometric projection** — Projecting a world position (x, y, z) to a character cell with a
  2:1 transform: `ix = x − y`, `iy = (x + y) / 2`, with altitude lifting the symbol up the screen.
  The rectangular map becomes a diamond, auto-fitted to the map size.
- **Character grid** — The 2D array of characters the map is drawn on (e.g. 110 × 24).
- **Depth sort** — Drawing nearer objects (larger `x + y`) last so they overdraw farther ones.
- **Frame** — A full screen: header (map name, clock, weather), the map, squadron status, event
  log, and the controls line.

## Estimation (Kalman filter)

- **Kalman filter** — A recursive estimator that fuses noisy measurements with a motion model to
  produce a smooth, optimal state estimate. Used by the sensors (CV) and the IR seeker (CA).
- **CV (constant-velocity)** — A motion model with state `[position, velocity]`; used by the radar
  sensors. Cannot represent a turn, so it lags a maneuvering target.
- **CA (constant-acceleration)** — A motion model with state `[position, velocity, acceleration]`;
  used by the IR seeker. It predicts a turn, and its *adaptive* process noise raises the gain on a
  hard turn and lowers it on a steady target.
- **Innovation** — The difference between a measurement and the predicted measurement.
- **NIS (normalized innovation squared)** — A normalized measure of how surprising a measurement
  is; a large NIS means the target is maneuvering, which drives the adaptive process noise.
- **Process noise** — The uncertainty in the motion model (how much the target may maneuver).
- **Gain** — How much a new measurement updates the estimate: high gain trusts the measurement,
  low gain trusts the model.
- **State** — The vector of estimated quantities (position, velocity, and for CA, acceleration).

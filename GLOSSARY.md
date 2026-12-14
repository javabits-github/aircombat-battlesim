# Glossary

A reference for the acronyms, definitions, and technical terms used throughout AirCombat.
Each entry is grounded in how the term is actually used in this codebase.
Entries are alphabetical within each section.

## Aviation & military acronyms

| Acronym | Stands for | Meaning here |
|---|---|---|
| **ACMI** | Air Combat Modeling Interface | The TacView replay file format (`text/acmi/tacview` v2.2). |
| **AGL** | Above Ground Level | Altitude measured from the terrain surface, not sea level (used for radar clutter and terrain avoidance). |
| **ARH** | Active Radar Homing | An air-launched missile that homes on its own radar (fire-and-forget) — Fox 3. |
| **BVR** | Beyond Visual Range | Combat at ranges pilots can't see each other (the *Modern* era, a ~400×400 km area). |
| **C2** | Command and Control | The player-as-general model: you issue general orders; AI pilots execute. |
| **EW** | Electronic Warfare | The suite of RWR, MAW, countermeasures, and jamming on each aircraft. |
| **Fox** | (launch call) | The radio call for a missile launch: **Fox 1** = IR, **Fox 2** = SARH, **Fox 3** = ARH (SAMs make no Fox call). |
| **HUD** | Head-Up Display | The on-screen display: the terminal's frame and the web viewer's side panel (clock, strength, events). |
| **IR** | Infrared | Heat-based sensing and missiles — one of the three AAM guidance types (Fox 1). |
| **LOS** | Line of Sight | Whether a sensor can "see" a target; terrain can block it. |
| **MAW** | Missile Approach Warning | Passive warning of an inbound missile (bearing + rough range, not its true position). |
| **MSL** | Mean Sea Level | Altitude measured from the z=0 plane (as opposed to AGL). |
| **Pk** | Probability of Kill | The chance a launched missile actually hits its target. |
| **RCS** | Radar Cross Section | How "big" an aircraft appears to radar; stealth coatings lower it, shrinking radar range. |
| **RTB** | Return To Base | A pilot state: flying home; the jet circles the base, flares down, and **lands** (a landed jet is retired, still alive). |
| **RWR** | Radar Warning Receiver | Passive warning that an enemy radar currently has a track on us. |
| **SAM** | Surface-to-Air Missile | A ground-based missile that shoots down aircraft. |
| **SARH** | Semi-Active Radar Homing | An air-launched missile that needs the launcher's radar illuminated until its seeker activates — Fox 2. |
| **SEAD** | Suppression of Enemy Air Defenses | Attacking enemy SAM sites / radars — a "Later" feature. |
| **WGS84** | World Geodetic System 1984 | The geographic coordinate system (degrees lat/lon + altitude) used for TacView export. |
| **WVR** | Within Visual Range | Combat within what pilots can see (WWI/WWII dogfights, a small area). BFM (close-in turns, rolls, pursuit) is gated on WVR: at BVR the pilot flies a plain intercept. |

## Flight & aerodynamics

- **Afterburner** — A pilot command that boosts thrust above the dry value (and burns fuel ~2.2×
  faster). Used for hard turns and closing on a target; the pilot sheds it when fuel is low.
- **Airspeed** — Total speed, combining horizontal speed and climb rate.
- **Angle of attack** — The angle between the wing chord and the oncoming air; it sets lift
  and induced drag (the lift curve is linear, capped at the stall angle).
- **Bank** — The coordinated-turn roll angle in radians; positive = turning right. (A separate
  *roll attitude* axis exists for roll-based combat maneuvers.)
- **Climb rate** — The vertical speed (m/s), derived from excess power and scaled by the roll
  attitude (inverted flight flips the climb command).
- **Crash** — Any terrain contact destroys the aircraft (a hard rule). The terrain-avoidance
  *pull-up* exists to keep ordinary flight from doing this.
- **Energy model** — The flight model is an *energy* model: it trades speed and altitude
  against each other. Thrust adds energy, drag removes it; the surplus sets the climb rate.
- **Excess power** — Thrust power minus drag power. Positive excess power climbs; the model
  converts it into a climb rate, capped by the service ceiling.
- **Fuel** — Fuel remaining (kg), burned by throttle and afterburner. Below the airframe's
  *reserve* the pilot enters `Rtb`.
- **Ground speed** — The horizontal speed (m/s); the component that moves the aircraft over the map.
- **Heading** — Direction of travel in radians; **0 = north (+Y), increasing clockwise**.
  Implemented by `Vec3.FromHeading` / `Vec3.HeadingOf`.
- **Integrity** — Structural health (1.0 = undamaged). Damage lowers the effective max G and
  performance; at 0 the aircraft is destroyed.
- **Landing** — The controlled flare-down at the base (slow descent, military power, wings
  level). On touchdown the jet is retired as *landed* (a survivor, not a loss).
- **Load factor** — The g-load, derived from bank angle (`1 / cos(bank)`). A level flight is
  1 g; a 60° bank is 2 g.
- **Pull-up (terrain avoidance)** — A safety override: a descending aircraft below the minimum
  safe altitude (500 m AGL) pulls up hard, levels its roll, and lights full power. Applied on
  every path out of the pilot's state logic, so no maneuver can carry it into the ground.
- **Roll attitude** — A roll axis separate from the coordinated-turn *bank*, integrated from
  the pilot's roll command (used by roll-based combat maneuvers). The flight model self-rights
  it when the pilot stops rolling, and scales climb authority by `cos(roll)`.
- **Service ceiling** — The maximum altitude an aircraft can sustain (where excess power → 0).
- **Stall** — Below *stall speed* the wing can no longer hold the required load factor; lift
  (and induced drag) saturate. Damage raises the stall speed.
- **Sustained / instantaneous turn** — The two turn regimes: a *sustained* turn holds the
  G-limited bank (bleeding energy via induced drag); an *instantaneous* turn turns faster than
  that, trading speed for turn rate.
- **Throttle** — The engine power setting (0..1) the pilot commands; it sets thrust and fuel burn.
- **Wind** — The weather's wind vector; it drifts aircraft (and is part of the scenario's weather).

## Sensing & tracking

- **Coasting** — Continuing to emit a *predicted* contact for a target that was briefly lost
  (e.g. masked by terrain) before its track is dropped. Keeps the picture stable.
- **Contact** — A single detected target in a sensor picture: an *estimated* position, range,
  quality (0..1), and source (radar / visual / IR). Pilots act only on contacts.
- **Data link** — Shares sensor contacts between allied aircraft (and ground units) in a faction,
  so a data-linked fighter sees what its wingmen and ground radars see.
- **Doppler** — A radar's velocity measurement; the ground radar reports only the *radial*
  (line-of-sight) component (a real Doppler cannot see cross-track motion).
- **Effective range** — A radar's true detection range against a specific target:
  `radarRange × targetRCS^0.25` (the data's `radarRange` is against a 1 m² reference).
  Stealth shrinks it; weather and jamming shrink it further.
- **God view** — Acting on a target's *true* state (position, speed, heading). Forbidden in the
  sim; a recurring review finding was to remove leaks of it into aim/fire.
- **Honest sensing** — The core principle: pilots act only on their own sensor picture (own
  sensors + data-link shares). Estimates carry sensor error; there is **no god view** anywhere.
- **Launch gate** — A pilot will not fire a radar-guided missile until the contact is within
  `SensorRangePct` of its own weather-adjusted radar range, so the target is well inside the
  sensor picture. `Pilot.SensorRangePct` defaults to 1.0 (no gate); the built-in scenarios
  set a base of 0.95 with a small per-pilot spread. IR missiles are exempt.
- **Radar horizon** — The maximum range a *ground* radar can see, limited by Earth curvature and
  the antenna height (a low target disappears over the horizon sooner).
- **Sensor types** — `Radar` (long range, coarser), `Visual` (short range, sharp; barely
  affected by stealth), `Infrared` (heat; range scales with the target's size/heat).
- **Stealth** — A low RCS that shrinks an aircraft's effective radar range against enemy sensors.
- **Track** — A smoothed, persistent estimate of a target's position and velocity (a
  constant-velocity Kalman filter). A new raw measurement is folded in by predict-then-smooth.

## Weapons & electronic warfare

- **Burst** — Countermeasures are deployed as a single burst (3 decoys) the first time a missile
  enters the shell — not a per-tick stream, and at most once per missile.
- **Chaff** — Radar countermeasures: reflective decoys that trick an inbound radar missile.
- **Countermeasures** — Flares and chaff, deployed automatically (as a *burst*) when a missile
  is inbound.
- **Decoy** — A countermeasure (flare or chaff) that diverts a missile's seeker from the real
  target; a decoyed missile coasts off, or re-locks after its *re-acquire* delay.
- **Engagement envelope** — The range/aspect conditions under which a weapon may be launched
  (gated on the *estimated* target, not its true state).
- **Flares** — IR countermeasures: hot decoys that trick an inbound IR missile's seeker.
- **Guns** — The cannon: a fire-rate-limited stream of bullets with swept hit detection. A pilot
  in a guns attack makes a "Guns guns guns" call once per episode.
- **Jammer** — Emits noise to degrade an enemy radar's effective range (and thus its track quality).
- **Lead point** — The point *ahead* of a moving target that a missile or gun aims at, so the
  intercept meets the target where it will be.
- **Lock loss** — A radar-guided missile losing its datalink picture of the target; recorded in
  a `LockLoss` diagnostic (range, stealth, jamming, who else held the target) and the missile
  goes *pitbull*.
- **Midcourse guidance** — A radar-guided missile is steered by the launcher's radar contact
  (via datalink) until its own seeker activates — the same sensor error as the launcher's radar,
  never truth.
- **Missile catalog** — The set of missile types available in a battle: data-driven (JSON files),
  each self-describing (name, Fox number, radar-vs-IR flag, tuning).
- **Pitbull** — A missile that has lost its datalink picture flies to a fixed intercept point
  (the last guidance estimate extrapolated *once*) until its seeker activates.
- **Proximity fuse** — Detonates when the missile comes within a radius of the target. It is
  *swept* (tested against the segment from last tick to now) so a fast missile can't tunnel
  through the target between ticks.
- **Range budget** — A missile's total range (`MaxRange`); it expires when the distance
  *travelled* exceeds it.
- **Re-acquire** — A decoyed missile re-locks its original target after its type's
  `ReacquireDelay` (0 = cannot re-acquire; the decoy is permanent).
- **Seeker** — A missile's onboard guidance sensor that steers it onto the target once active
  (within the seeker range). It uses a maneuvering-aware (CA) Kalman filter to predict a
  turning target.
- **Turn energy bleed** — A missile bleeds speed in a sustained turn
  (`speed = Type.Speed / (1 + 0.0005·excessLoad)`) and recovers when it flies straight — a
  hard-turning missile slows, like a real one.

## Simulation & architecture

- **Base** — A faction's airfield (a position in the battle area); the destination of an `Rtb`
  order.
- **Battle area** — The rectangular combat space: width, depth, two airfields (bases), a terrain
  model, and a `GeoTransform`. This is the loadable "map".
- **BattleSimulation** — The authoritative battle state and the fixed-timestep loop: it owns the
  entities, squadrons, sensors, and the tick order, and raises events.
- **Callsign** — An aircraft's name (e.g. "Viper 1").
- **Data-driven** — Aircraft, missiles, maps, and weather are plain data (or JSON files), not
  per-type subclasses. New types are added as data, not code.
- **Determinism** — The same seed + input sequence produces a byte-identical battle. This makes
  battles replayable and unit-testable (the determinism test re-runs a battle and compares state).
- **Entity** — Any dynamic object in the battle: aircraft, missiles, ground units, ships, bullets.
- **Era** — `WorldWarTwo` / `ColdWar` / `Modern`; sets the default battle-area size (engagement
  ranges scale with era).
- **Event** — A timestamped battle occurrence (a `SimEventType` + message): orders, kills,
  crashes, launches, maneuver starts, radio calls. The event log is the most recent of these.
- **Faction** — `Blue` or `Red`.
- **Finger-four** — The standard 4-ship formation: leader, two wingmen abreast-and-low, one
  trailing low.
- **Fixed timestep** — The simulation advances in fixed **0.1 s** steps. No variable dt, no async.
- **Formation** — The relative positions of squadron members, each holding a slot offset from the
  leader. The default is *finger-four*.
- **Ground radar** — A ground sensor with a *radar horizon*; it reports contacts into the
  faction's shared picture.
- **Ground unit** — A ground-based object: a station (radar or SAM site) or a vehicle.
- **Heightmap** — A terrain model: an elevation grid (`[y][x]`) over the battle area;
  `HeightAt` bilinearly interpolates it.
- **`IEntity`** — The unified interface every entity implements: id, name, faction, kind,
  position, velocity, roll/pitch/yaw/heading, airspeed, g, angle of attack, fuel, radar state,
  integrity, alive, and `ToGeo`. `BattleSimulation.AllEntities` is the combined view.
- **Input log** — The battle's per-tick record of player intent (M1): the manual-flight
  values of the player's jets, their weapon / countermeasure / selection commands, and any
  squadron orders (`BattleSimulation.InputLog`, a sparse `InputLogEntry` per tick that
  carries intent). A replay file (format 2) captures it and `ApplyInputs` re-applies it, so
  a battle with a player jet replays from scenario + seed + the log. AI-driven battles never
  write to it.
- **Kill** — An aircraft destroyed by a weapon (as opposed to a *crash* into terrain).
- **Landed** — A jet that has landed at the base: retired from the fight but still alive (a
  survivor, not a loss). A faction is done when it has no jets *in the air*.
- **Leader** — The first surviving member of a squadron; it executes the order and the wingmen
  follow the formation.
- **Loadout** — An aircraft's weapons and countermeasures: gun ammo, flares + chaff, and a list
  of missile types (each with its remaining count). Resolved from the airframe's defaults at load.
- **Map** — A loadable battle area (a JSON file: size, bases, terrain, WGS84 origin). The
  terminal's `--map` and the web's "Map" selector choose one.
- **Manual flight (M1)** — A jet under player control: `Pilot.Manual` holds a `ManualInput`
  (the player's turn / climb / roll / throttle / afterburner commands), which bypasses the AI
  state machine *and* its collaborators and rides the same control channels the AI's commands
  do — the jet flies the identical physics path. The player's weapons (gun / Fox 1-2-3 / cycle
  / countermeasures) ride the `ManualCommandKind` command channel through the same honest
  weapon gates. `Manual = null` releases the jet to the AI. The front-end cockpit tracks
  (Windows W1+, iOS) build on this seam.
- **Observer** — A component (e.g. the TacView exporter) that only *reads* sim state and never
  mutates it or touches the sim's RNG, so it cannot affect determinism.
- **Order** — A general command issued to a squadron: `Engage` / `Move` / `Escort` / `Hold` / `Rtb`.
- **Pilot** — The AI decision-maker for one aircraft: a state machine that decides tactics and
  writes control commands the flight model resolves against physical limits. It knows the world
  only through its *contacts*.
- **Pilot states** — `Inbound` (flying to the task point), `Engage` (searching / intercepting),
  `Attack` (weapons free), `Evade` (missile inbound), `Reform` (returning to formation),
  `Loiter` (holding station), `Escort`, `Rtb` (returning to base), `Dead`.
- **Radio** — Pilot chatter: data-driven call phrases ("bandit bandit", "Fox 2", "Guns guns
  guns") emitted as sim events, keyed to the pilot's state and contact picture.
- **Replay file** — The `.acrep` record (M1, format 2): a versioned JSON capture of a
  battle's inputs (scenario, seed, map, weather, the tuning knobs, and the per-tick
  player-input log) plus the `BattleFingerprint`. The terminal's `--record` writes one and
  `--replay` verifies a rebuild byte-for-byte; a replay re-applies the recorded inputs tick
  for tick. Headless-only (the terminal's interactive controls are not wired to the
  manual-flight seam). Format-1 files fail loudly rather than being misread.
- **Result** — The decisive outcome of a battle ("Blue wins", …); the battle ends when a
  faction has no jets in the air.
- **Scenario** — A declarative battle setup (map, weather, squadrons, ground units, ships, seed)
  whose `Build()` produces a runnable `BattleSimulation`.
- **Seeded RNG** — A single `System.Random` created per battle from the seed; *all* randomness
  draws from it, so nothing else can break determinism.
- **Ship** — A surface ship that steams across the map at a constant speed, turning around at
  the map edge. Invincible in the current model (resolving weapons against ships is a "Later"
  feature).
- **Skill** — A per-squadron pilot skill (0..1) that shapes reaction time, aim, evasion, and
  countermeasure timing.
- **Squadron** — A group of aircraft flying a formation under one leader, controlled by general
  orders.
- **Task point** — The point a squadron is ordered to fly to / engage at.
- **Terrain** — The battle area's ground model (`ITerrain`): *flat* (height 0 everywhere) or a
  *heightmap*. It gates sensor line-of-sight, causes crashes on contact, and is what the
  pilot's terrain avoidance and the web's terrain surface render.
- **Tick** — One 0.1 s step of the simulation. The tick order (sensors → data link → EW → ground
  → ships → pilots → physics → weapons) matters and is fixed.
- **Weather** — The scenario's atmospheric conditions: wind, visibility, cloud cover,
  precipitation, temperature. It degrades sensor ranges and missile reliability. Each
  parameter is a base value that can optionally oscillate over the battle clock (a zero
  amplitude = static, the historical behaviour), so the same engagement plays out differently
  as the weather evolves — deterministically, a pure function of the sim clock. *Spatial*
  weather (conditions varying by location/altitude) is a "Later" item.
- **Wingman** — A non-leader member of a squadron.

## Rendering (terminal)

- **Alternate screen buffer** — The terminal enters the console's alternate screen buffer at
  start (and restores it on exit), so the full-screen redraw never touches the shell's scrollback.
- **Character grid** — The 2D array of characters the map is drawn on (e.g. 110 × 24).
- **Depth sort** — Drawing nearer objects (larger `x + y`) last so they overdraw farther ones.
- **Frame** — A full screen: header (map name, clock, weather), the map, squadron status, event
  log, and the controls line.
- **Frame fitting** — The frame is sized to the console window (width-capped, height-fitted for
  any squadron count) and re-fits on resize, so no line wraps and the screen never scrolls.
- **Isometric projection** — Projecting a world position (x, y, z) to a character cell with a
  2:1 transform: `ix = x − y`, `iy = (x + y) / 2`, with altitude lifting the symbol up the screen.
  The rectangular map becomes a diamond, auto-fitted to the map size.
- **Zoom / pan** — `z`/`x` zoom the map (1×–16×) and `w`/`a`/`s`/`d` pan it, so a large battle
  is inspectable; the pan step scales with the zoom.

## Rendering (web)

- **Data catalog** — The web front-end's data source: the same aircraft/missile/map JSON the
  terminal reads from `data/` ships inside the Blazor assembly as embedded resources (a browser
  has no filesystem) and loads via the Core loaders.
- **Drop line** — A dashed line from an aircraft to its ground point (on the terrain surface),
  showing its altitude.
- **FrameData** — The sim→frame bridge: a plain-data snapshot of the battle (map, bases,
  entities, squadrons, events, terrain) that the view renders from. The view never touches the
  sim directly, so the rendering logic is unit-testable.
- **Isometric SVG** — The web's map: a true isometric (√3:1) projection rendered as SVG, with
  altitude lifting entities straight up on screen and the whole battle volume fitted into the view.
- **Playback** — The viewer's playback controls: play/pause and 1×/2×/4× speed. The display rate
  is constant (10 Hz); the sim speed scales with the setting.
- **Squadron panel** — The interactivity seam: a list of every squadron (faction, current order,
  strength) the player selects, plus Engage / Move / Hold / RTB order buttons that issue orders
  into the sim.
- **Terrain surface** — The map's heightmap rendered as elevation-shaded quads (one per grid
  cell, colored by an absolute sea→snow ramp), built once per battle.

## Estimation (Kalman filter)

- **CA (constant-acceleration)** — A motion model with state `[position, velocity, acceleration]`;
  used by the missile seeker. It predicts a turn, and its *adaptive* process noise raises the
  gain on a hard turn and lowers it on a steady target.
- **CV (constant-velocity)** — A motion model with state `[position, velocity]`; used by the
  radar sensors. Cannot represent a turn, so it lags a maneuvering target.
- **Gain** — How much a new measurement updates the estimate: high gain trusts the measurement,
  low gain trusts the model.
- **Innovation** — The difference between a measurement and the predicted measurement.
- **Kalman filter** — A recursive estimator that fuses noisy measurements with a motion model to
  produce a smooth, optimal state estimate. Used by the sensors (CV) and the missile seeker (CA).
- **Measurement** — A single noisy sensor reading of the target's position (the sensor error);
  folded into the track by predict-then-smooth.
- **NIS (normalized innovation squared)** — A normalized measure of how surprising a measurement
  is; a large NIS means the target is maneuvering, which drives the adaptive process noise.
- **Process noise** — The uncertainty in the motion model (how much the target may maneuver).
- **State** — The vector of estimated quantities (position, velocity, and for CA, acceleration).

# Adding content

AirCombat is **data-driven**: a new aircraft, missile, or map is a new **file**, not new
code. There are no per-type classes and no per-type special cases in the sim, so adding a
type is (1) write a JSON file in the right `data/` directory, (2) make sure it loads,
(3) field it in a scenario if you want it to fight. This page is the how-to for each.

The loaders are lenient on purpose: they accept comments, trailing commas, and
case-insensitive property names, so data files stay human-editable.

## Adding an aircraft

**Where:** `data/aircraft/<name>.json` — one file per airframe, a single JSON object.
The roster is built with `AircraftModelLoader.LoadDirectory("data/aircraft")`, which keys
every `*.json` file by its `name` field.

### The schema

| Field | Type | Meaning |
|---|---|---|
| `name` | string | Display name (also the roster key). |
| `mass` | number | Baseline mass in kg — airframe + crew + **full fuel** + the default loadout (G3). The live mass is derived from it and only ever falls: baseline − burnt fuel − spent stores, and every turn limit reads the live mass, so a jet turns better as its sortie burns down. |
| `wingArea` | number | Wing reference area, m². |
| `cd0` | number | Parasitic drag coefficient. For a propeller (T4.2d), derive it so the sea-level full-throttle thrust = drag equilibrium equals `maxSpeed`: `cd0 = propPower·1000·0.85/(maxSpeed·qS) − kInduced·cl²` (qS = ½ρ₀·maxSpeed²·wingArea, cl = mass·g/qS). |
| `kInduced` | number | Induced-drag factor k (drag = q·S·(Cd0 + k·n²)). |
| `clAlpha` | number | Lift-curve slope per radian (default 6.0). |
| `stallAoA` | number | Stall angle of attack, rad (default 0.35). |
| `maxThrust` | number | Max thrust, N, sea level. For a jet: the afterburner figure. For a propeller: the **peak** (static) thrust — the cap on the constant-power curve; set it to `propPower · 1000 · 0.85 / maxSpeed` (the loader warns if the two disagree by more than 25%). |
| `militaryThrust` | number | Military (dry) thrust, N, sea level. Must be ≤ `maxThrust` (equal for a prop — no afterburner, so the pilot's AB logic is a no-op). |
| `propeller` | bool | `true` = propeller-driven, `false` (default) = jet. The flight model branches on it (T4.2a): a jet gets constant-N thrust with the √(ρ/ρ₀) turbine falloff; a prop gets the constant-power branch T = P·η/v (η = 0.85) from `propPower`, capped at `maxThrust` — a supercharged piston engine holds power with altitude, a turbine does not. |
| `propPower` | number | Rated shaft power, kW (propeller aircraft only; 0 for jets). **Required** for a propeller (the loader rejects a prop without it — the constant-power branch would be zero thrust). |
| `criticalMach` | number | Critical Mach number — the start of the wave-drag rise in `cd0` (the shared `FlightModel.WaveDragFraction` shape). Default 0.8 = a generic jet; modern jets ~0.85, early jets 0.72–0.8, WWII props ~0.68–0.74 (for a prop the rise sits far outside its envelope and costs nothing). Must be in [0.3, 1.2]. |
| `maxG` | number | Sustained max load factor, g. |
| `maxSpeed` | number | Published top speed, m/s. The flight model no longer clamps to it (T4.2a: the top speed emerges from thrust = drag); pilots and the BFM still use it as their reference for "fast". For a propeller (T4.2d) this is the sea-level calibration target: `maxThrust` and `cd0` are derived so the sea-level full-throttle equilibrium equals it (the accepted cost: the engine holds power with altitude while drag falls, so the equilibrium climbs above it at altitude). |
| `stallSpeed` | number | Stall speed, m/s. Must be < `maxSpeed`. |
| `fuelCapacity` | number | Fuel capacity, kg. |
| `tsfc` | number | Thrust-specific fuel consumption — **required** (the loader rejects ≤ 0): kg per kgf·h for jets, kg per kW·h for propellers. Replaces the old flat `fuelBurn` (G3): the burn follows the live thrust/power instead of a fixed rate. See the realism guidance for the pacing-preserving derivation. |
| `fuelReserve` | number | Below this (kg) the pilot declares emergency and heads home. Must be < `fuelCapacity`. |
| `maxAltitude` | number | Max service ceiling, m. |
| `radarRange` | number | Radar detection range, m (for a conventional, non-stealth target). |
| `visualRange` | number | Visual detection range, m. |
| `irstRange` | number | Infrared search (IRST) detection range, m. `0` = no IRST fitted (the pre-IRST eras). The effective range is scaled by the target's aspect (rear = exhaust plume, hottest), altitude, and weather; it is independent of RCS, so a stealth target is visible to it. |
| `rcs` | number | Nominal relative radar cross-section (1.0 = conventional; stealth < 1). The fallback for any aspect value that is not set. |
| `rcsFront` | number | Relative RCS from the front (0° off the nose). Optional — falls back to `rcs`. |
| `rcsSide` | number | Relative RCS from the side (90° off the nose). Optional — falls back to `rcs`. |
| `rcsRear` | number | Relative RCS from the rear (180° off the nose). Optional — falls back to `rcs`. |
| `jammerRange` | number | ECM jammer range, m (0 = no jammer) — the envelope within which the jammer transmits. The jammer is pilot-scheduled (T3.2(b)): it transmits while a radar threat is present plus a quiet window after the last warning, then goes dark — a new airframe with a jammer gets that behaviour automatically. |
| `jammerPower` | number | ECM jammer radiated power, W (T3.2(a)). Unset (0) with a jammer declared falls back to the standard airborne noise jammer (3000 W); without a jammer it stays 0. The power sets how hard the jammer loads enemy radars — the burn-through range and the track-quality degradation (see the "Jamming and burn-through" section in `architecture.md`). |
| `hasDataLink` | bool | Whether the airframe has a tactical data link. The link's latency (1 s), its range quality-falloff, and the jamming degradation of the shared picture (T3.2(e)) are **code constants** in `DatalinkPhysics` / `JammingPhysics`, not per-airframe data — a new airframe with `hasDataLink: true` gets that behaviour automatically. |
| `stealth` | bool | Whether the airframe is a true-stealth design that flies under **emission control** (T2.4b): its pilot keeps the radar off (silent running) except while actually attacking, so it is absent from the enemy's RWR until it commits. `false` (default) = radar on at all times. This is the emission discipline, distinct from `rcs` (which governs how hard the airframe is to *see* when something does emit at it) — see the "Emission control" section below. |
| `gunAmmo` | int | Default gun rounds: the real total capacity, all barrels combined (a mixed fit sums its magazines — e.g. the Spitfire C wing's 2×120 Hispano + 4×350 .303 = 1640). `0` if the airframe has no gun (e.g. the J-20). |
| `gunCaliber` | number | Gun barrel diameter, mm (a mixed fit uses one representative barrel). `0` = no gun spec — the four gun fields are **all-or-nothing** (see below); the airframe keeps the generic gun. |
| `roundsPerMinute` | number | Cyclic rate, rounds/minute, all barrels combined. `0` = no gun spec. |
| `muzzleVelocity` | number | Muzzle velocity, m/s, of the representative round. `0` = no gun spec. |
| `burstMass` | number | Mass, kg, of the representative round. `0` = no gun spec. |
| `gunMounting` | string | `"nose"` (default) or `"wing"` (case-insensitive). Wing-mounted guns scatter ~25% wider. |
| `missiles` | array | Default missiles: `[{ "name": …, "count": … }]`, names resolved against the battle's `MissileCatalog`. |
| `flares` | int | Default flares (counter IR missiles). Default 200. |
| `chaff` | int | Default chaff (counter radar missiles). Default 200. |

### Example

```json
{
  "name": "F-16 Fighting Falcon",
  "mass": 10000, "wingArea": 28.0, "cd0": 0.020, "kInduced": 0.11,
  "maxThrust": 147000, "militaryThrust": 85000, "maxG": 9.0,
  "maxSpeed": 680, "criticalMach": 0.85, "stallSpeed": 140,
  "fuelCapacity": 3000, "tsfc": 0.3739, "fuelReserve": 400,
  "maxAltitude": 18000, "radarRange": 120000, "visualRange": 6000, "irstRange": 12000,
  "rcs": 0.9, "jammerRange": 25000, "jammerPower": 3000, "hasDataLink": true, "stealth": false,
  "gunAmmo": 480,
  "gunCaliber": 20, "roundsPerMinute": 6000, "muzzleVelocity": 1020, "burstMass": 0.13, "gunMounting": "nose",
  "missiles": [
    { "name": "AIM-9X", "count": 4 },
    { "name": "AIM-120D", "count": 4 }
  ]
}
```

### Realism guidance

- Use the airframe's **real** published figures where they exist (the shipped files do).
  The test suite range-checks every field, so a wildly wrong value fails the build — and
  the plausibility gate (below) compares top speed, the engine figure (thrust-to-weight
  for jets, power-to-weight for props), and wing loading against the real airframe, so a
  value that is *in range* but far from reality also fails.
- `gunAmmo` is the real cannon capacity for the real cannon (20 mm M61 ≈ 480–920,
  25 mm GAU-22/A ≈ 200, 27 mm ≈ 100–120, 30 mm ≈ 120–150, 23 mm ≈ 200–260). A gunless
  airframe is `0` — it simply can't do gun attacks but still fights with missiles.
- The gun spec (`gunCaliber` / `roundsPerMinute` / `muzzleVelocity` / `burstMass`,
  optional `gunMounting`) is **all-or-nothing**: the loader rejects a partial spec (it
  would mix one gun's rate with another gun's round) and range-checks a complete one
  (5–40 mm, 100–10 000 rpm, 400–1500 m/s, 5 g–0.5 kg). A single-cannon fit uses the
  real barrel's figures; a mixed gun/cannon fit uses one *representative round* — the
  barrel whose energy is the fit's rate-weighted average per round (per-pass energy ÷
  rounds-per-pass — a gun that fires faster contributes more rounds), fired at the
  largest-caliber barrel's muzzle velocity, at the fit's total cyclic rate (the shipped
  WWII files do: the Spitfire
  uses its 20 mm Hispano, the Bf 110 its 20 mm MG FF/M). Omit all four and the airframe keeps the
  generic gun (1200 rpm, 1000 m/s, 0.02 damage per round).
- `missiles` must name missiles that exist in `data/missiles/` (or the built-in catalog),
  or the load won't resolve.
- **Aspect RCS:** every airframe declares a complete `rcsFront`/`rcsSide`/`rcsRear` anchor
  set **or** an explicit `"generic": true` rationale (the G5 completeness invariant, green
  since G1). Stealth and semi-stealth types carry sourced anchors (their published RCS
  varies a lot with aspect — an F-35C is ~30× smaller nose-on than broadside). The 18
  conventional jets carry the documented aspect model — front 0.5×, side 1.5×, rear 0.8×
  the scalar `rcs` (engineering estimates of the published shape, not sourced numbers).
  The 8 WWII props and the fictional Fencer declare `"generic": true`: their RCS is
  roughly aspect-independent at these scales, and a sourced aspect set would be
  fabricated precision. `generic` is loader-inert (the loader's default JSON options
  ignore unknown properties) — it is the explicit rationale the invariant requires.
- **IRST:** set `irstRange` for every airframe that carries an infrared search sensor —
  all modern fighters do; the pre-IRST eras (WWII props, early cold-war jets) are `0`.
  Real IRSTs detect fighter-sized targets at roughly 10–20 km depending on the IR band,
  the target, and conditions; the shipped modern types declare 10–18 km. The effective
  range is further scaled by the target's aspect (rear = plume, × 1.0; nose-on, × 0.4),
  altitude (× 0.6 near the ground), and weather (× 0.1 in a full storm) — see the
  "IRST" section below.
- **TSFC (`tsfc`):** required on every airframe (G3 replaced the flat `fuelBurn` rate).
  The shipped figures are **derived, game-pacing** numbers, not published engine data:
  each airframe's `tsfc` comes from its established flat `fuelBurn` figure — jets
  `fuelBurn·9.81·3600/militaryThrust` (kg per kgf·h), props `fuelBurn·3600/propPower`
  (kg per kW·h) — so the reference condition (full throttle at military power, sea level;
  props: full shaft power) reproduces the old rate for all 34 airframes. The jet figures
  sit below the published dry TSFC (~0.75–1.2 1/h) and the prop figures well above piston
  bsfc; re-calibration against published data is a separate future unit. The range check
  branches on engine type (jets 0.1–5.0, props 0.5–10.0 — different unit bases).
- **Emission control:** set `stealth: true` for the four true-stealth designs (F-22,
  F-35C, F-35A, J-20) and leave it `false` for everything else — including the
  semi-stealth Rafale / Gripen / J-10C, which are shaped but not low-observable and
  would not fly silent in practice. `AircraftDataTests` pins the exact set, so a data
  edit that adds or drops the flag fails the gate.

### Fielding it

A new aircraft is loaded into the roster automatically. To make it *fight*, add its `name`
to a scenario's squadron list (see `Scenarios.ModernBattle` / `Scenarios.WWII` /
`Scenarios.ColdWar` for the pattern — each fields a balanced Blue/Red split of the roster
in its era's area, all built on the shared `EraBattle` helper). The `skirmish` scenario is
fixed to the fictional Fencer and does not pick up new types.

### What guards it

Three layers, from loose to strict:

1. **Loader sanity checks** (`AircraftModelFile.ToModel`): non-positive mass, wing
   area, thrust, or speed are rejected with an `InvalidDataException` (the airframe would
   be non-physical); a propeller without `propPower` is rejected too (the constant-power
   branch would be zero thrust — an airframe that can never fly), and a `criticalMach`
   outside [0.3, 1.2] is rejected (the wave-drag rise would sit in nonsense territory);
   every other magnitude is checked as well — a zero keeps its documented meaning (no
   radar / no jammer / no IRST / no gun / no countermeasures), but a *negative* value is
   rejected (the flight model would otherwise integrate it: negative drag accelerates,
   a negative ceiling traps the jet at the ground); `tsfc` is stricter — it must be
   *positive*, not merely non-negative (a zero fuel flow would leave the tanks full
   forever, G3). A stall
   speed at or above the max speed, a zero ceiling, a military thrust above the max, a
   `propPower` on a jet, or a prop whose `maxThrust` disagrees with P·η/design speed by
   more than 25% is reported as a warning (on `AircraftModelLoader.Warning`, default
   `Console.Error`) but still loads. Malformed JSON throws a `JsonException`; a huge
   (but finite) value loads — the gate rejects non-physical data, it does not cap it.
   The whole matrix is pinned by `LoaderFuzzTests` (missing / negative / huge / malformed
   fields for every field of the three loaders).
2. **Range checks** (`JsonLoadingTests`): every shipped file loads and each field sits in
   a sane band; the airframe carries gun rounds **or** at least one air-to-air missile
   (a weaponless airframe fails); the file count is pinned, so a dropped file is caught.
3. **Plausibility gate** (`AircraftDataTests`): every real airframe is compared against a
   reference table of published top speed, engine figure, and wing loading, with
   tolerance bands (±15% speed, ±20% engine figure, ±25% wing loading). The engine figure
   is thrust-to-weight for jets and power-to-weight (W/kg) for propellers — a piston
   engine's published rating is its shaft power, not its thrust. A new *real* airframe
   must get a row in that table (or be added to the exemption list, like the fictional
   Fencer) or the gate fails — so a data file that drifts far from the real type can't
   ship.

> **Note for the web viewer:** `AirCombat.Web` embeds `data/aircraft`, `data/missiles` and
> `data/maps` as resources. A new/changed file shows up in the browser only after a web
> rebuild (`dotnet run --project src/AirCombat.Web`). The terminal and tests pick it up
> directly from disk.

### Aspect-dependent RCS (how detection uses it)

Radar detection range scales with the target's RCS to the ¼ power. Since T2.3 the RCS is
**aspect-dependent**: the sensor computes the angle between the target's nose and the line
from the target to the radar, and interpolates linearly between the three anchors
(front 0°, side 90°, rear 180°). A stealth airframe is therefore detected much closer
nose-on than broadside — the ¼-power law turns a ~30× RCS contrast into a ~1.8× range
contrast. The aspect uses the target's true geometry (RCS is a physical property, like
the jammer read); the reported position stays an honest noisy estimate. Air and ground
radars both apply it; the LockLoss analysis records the aspect-based value.

Detection also applies two clutter/MTI terms (T2.3(b)), both pure geometry: a
**Doppler notch** (a target crossing the beam, |radial| ≤ 30 m/s, is rejected — × 0.25
range for a look-down air radar; AGL-scaled for a ground radar, so a high crossing
target is still seen) and **ground clutter** (a range factor that falls to × 0.3 at the
surface and ≈ 1 above ~1 km AGL).

**Shipped types with aspect data (G1, 2026-12-12):** all 37 airframes now carry aspect
data. The seven stealth/semi-stealth types keep their sourced anchors — true stealth
(F-22, F-35C, F-35A, J-20: nose-on is an order of magnitude smaller than broadside) and
semi-stealth (Rafale, Gripen, J-10C: a few times). The 19 conventional jets (cold-war +
modern) carry the documented aspect model — front 0.5×, side 1.5×, rear 0.8× the scalar
`rcs`: standard planform ratios for a conventional fighter (nose-on lobe smallest,
broadside largest), recorded as an engineering estimate because no published
aspect-resolved RCS exists for conventional fighters — the model adds the aspect
structure honestly rather than inventing per-airframe numbers. The 8 WWII props, the
fictional Fencer, and the two K1 support airframes declare `"generic": true`: their RCS
is roughly aspect-independent (a prop's signature is different physics again), so the
scalar from every aspect stays the honest approximation. `AircraftDataTests` pins the
partition (7 anchored + 19 modelled + 11 generic = 37), the exact 0.5/1.5/0.8 ratios,
and the stealth ordering (front < side; ≥ 5× for true stealth).

### IRST (how detection uses it)

IRST is a passive infrared search sensor (T2.4). It detects the engine exhaust plume,
not the radar cross-section, so **stealth does not hide from it** — this is the sensor
that "sees through" stealth. The effective range is the airframe's `irstRange` scaled
by three target/condition factors:

- **Aspect** — the angle between the target's nose and the line from the target to the
  observer, interpolated between the front (× 0.4), side (× 0.7), and rear (× 1.0)
  anchors. The plume points astern, so a target is hottest from behind and coolest
  nose-on — the mirror image of stealth shaping.
- **Altitude** — a target near the ground blends into the warm ground background
  (× 0.6 at the surface, ≈ 1 above ~10 km).
- **Weather** — clouds and precipitation absorb infrared (`Weather.IrFactor`: × 1 clear,
  × 0.1 in a fully overcast, precipitating storm).

Like radar, IRST is line-of-sight (terrain blocks it) and reports a noisy position
estimate (no god-view). Unlike radar, it is **passive**: it never appears on the
target's RWR. It is also coarser and lower-quality than radar, so where both reach the
same target the radar contact wins the per-target best — IRST fills the gaps (stealth,
jamming, beyond radar range). And an IRST contact is **not launch-worthy**: it tells
the pilot a target is out there, but the pilot launches on its radar/IR/visual fix.
`AircraftDataTests` pins the eighteen modern IRST ranges (10–18 km) and checks that
the pre-IRST eras declare 0.

### Emission control (how `stealth` is used)

A `stealth: true` airframe flies under **emission control** (T2.4b): its pilot keeps
the radar **off** (silent running) at all times except while in `Attack`, when it turns
the radar on to get a fire-control fix and launch. The runtime states are
`Aircraft.RadarOn` and `Aircraft.JammerOn` (T3.2(b): the pilot also schedules the
jammer — on while a radar threat is present, plus a quiet window after the last
warning), both set by the pilot each tick; the sensors, the RWR picture, and the jammer
gate read them with a one-tick lag (they run earlier in the tick). The effects:

- **No radar fixes while silent** — the sensor system makes no radar contacts for an
  aircraft with the radar off, and reports `RadarState.Off`. Its passive sensors
  (visual, IR, IRST) are unaffected: a silent stealth jet is blind at long range but
  not at close range.
- **Absent from the enemy's RWR** — the RWR picture skips a radar-off airframe
  entirely, so a silent stealth jet is invisible to the target's RWR (the roadmap's
  headline). The moment it turns the radar on, the RWR alerts. This also covers
  *coasted* contacts: a track last updated by the radar coasts (still labelled
  `Source = Radar`) for up to 3 s after the radar switches off, but the RWR drops it
  immediately rather than alerting for the whole coast window.
- **Jammer stays dark while silent** — the pilot *schedules* the jammer (T3.2(b): it
  turns on while a radar threat is present and holds for a quiet window after the last
  warning), but the suite applies the discipline on top: jamming is an active emission,
  so a silent stealth jet keeps the jammer dark even when the pilot has it scheduled on.
  The one exception is an inbound missile: self-protection beats stealth, so a silent
  jet still jams when attacked. For non-stealth airframes (radar always on) the extra
  gate term is a no-op — their jammer simply follows the pilot's schedule.
- **The launch stays strict** — a stealth jet may *enter* `Attack` on a fresh passive
  (IRST) picture, but it cannot *launch* on one: the launch gate re-applies the full
  quality gate, so the jet enters Attack, turns its radar on, and fires on the live
  radar fix that appears the next tick. Silent until launch.
- **Data link is unaffected** — a silent jet still receives its allies' tracks over
  the data link (the datalink is independent of its own radar), so networked fire
  control works even while flying silent.

The emission discipline is a property of the airframe (`AircraftModel.Stealth`), not
of the RCS: a stealth target is *hard to see* (RCS, aspect) and *silent* (emission
control) — the two are independent, which is why IRST is the sensor that "sees
through" stealth. `AircraftDataTests` pins the exact four-airframe stealth set.

## Adding a missile

**Where:** `data/missiles/<name>.json` — one file per type. The catalog is built with
`MissileTypeLoader.LoadDirectory("data/missiles")`.

### The schema

| Field | Type | Meaning |
|---|---|---|
| `name` | string | Display name (also the catalog key). |
| `foxNumber` | int | The Fox call number: **1** = IR, **2** = SARH, **3** = ARH. `0` = no Fox call (a SAM). |
| `isRadarGuided` | bool | `true` = radar-guided (SARH/ARH/SAM), `false` = IR/heat-seeking. |
| `isAntiRadiation` | bool | `true` = an anti-radiation seeker that homes on *radiation* (T3.2(c)). Two roles share the flag: a ground-launched one (the generic SAM) **home-ons-jam** — it locks onto its target's jammer while it transmits, a tighter beacon than the RCS return; an air-launched one (the ARM) is a **SEAD** weapon — it selects and homes on the best radiating emitter (a ground SAM site, or a radiating aircraft), SAM-priority then nearest, and re-selects/goes-dark if the target stops radiating. It is excluded from the air-to-air weapon selection (it is a ground/SEAD weapon, not an air-to-air candidate). Optional, default `false`. |
| `speed` | number | Design **maximum** flight speed, m/s. With the energy model (below) this is a cap: the missile accelerates under thrust and bleeds speed to drag, so its actual speed is usually below it. |
| `maxRange` | number | Maximum range, m (energy-limited). |
| `launchRange` | number | Maximum launch range, m — a hard cap. With the energy model the launch gate also enforces the *no-escape range* (the range within which the missile can still close on a fleeing target, estimated from the energy model); the usable range is the lesser of the two. |
| `lockRange` | number | Maximum lock range, m. For IR types the *effective* lock range scales with the target's signature aspect (T4.3(b): front 0.4× / side 0.7× / rear 1.0× of this value — `IrPhysics.SeekerLockRange`); a radar seeker's lock does not. |
| `maxAspect` | number | Maximum aspect for lock, rad. |
| `maxTurnG` | number | Maximum guidance load factor, g. The turn rate follows from this and the current speed (ω = `maxTurnG · g / speed`), so a fast missile turns through fewer degrees per second than a slow one at the same limit. Real values: ~10–20 g early IR/SARH, 40–60 g modern imaging-IR, 20–40 g modern radar. (The legacy `turnRate` field is still accepted and read as g — its old values were load factors, not rad/s — but new files should use `maxTurnG`.) |
| `pk` | number | Base hit probability, 0..1: the *maximum* Pk (at a 0 m miss). A warhead that detonates against the airframe is a near-certain kill, so every shipped missile is calibrated to 0.95 (T2.2(c)). The terminal Pk is this scaled down by the miss distance relative to `lethalRadius`, the target's peak load factor, the weather, and — for IR — the approach aspect (see below). |
| `proximity` | number | Proximity fuse radius, m: the distance within which the fuze detonates. |
| `lethalRadius` | number | The warhead's lethal radius, m: the miss distance at which the geometry term is halved (0.5). **Optional** — if 0, it defaults to 70% of `proximity` (the blast is lethal well inside the fuze's detonation radius) — but every shipped missile declares one, calibrated to its measured miss distance (below). |
| `seekerRange` | number | Seeker acquisition range, m. |
| `seekerError` | number | Base seeker position error, m. |
| `minLaunchRange` | number | Minimum launch range, m: inside it the shot is refused (the warhead has not armed and the seeker has not acquired). Optional, default 0 (the universal 100 m physical floor still applies). The IR types declare a representative arming + acquisition distance (500 m — no published anchor; the representative-data convention); radar types leave it absent. |
| `reacquireDelay` | number | Seconds after a decoy before the seeker re-acquires the true target; `0` = a decoy is permanent. Optional, default 0. |
| `launchMass` | number | Total mass at launch, propellant included, kg. **Optional** — the energy model (below) and, since G3, the store weight: an airframe carrying this type sheds its `launchMass` when it fires one (a type without it falls back to a 150 kg defensive default). |
| `propellantMass` | number | Propellant mass, kg; burns at a constant rate over `boostTime` + `sustainTime`. |
| `boostThrust` | number | Thrust during the boost phase, N. |
| `boostTime` | number | Boost-phase duration, s. |
| `sustainThrust` | number | Thrust during the sustain phase, N. |
| `sustainTime` | number | Sustain-phase duration, s. |
| `referenceArea` | number | Reference area for the drag calculation, m². |
| `cd0` | number | Zero-lift drag coefficient (dimensionless). |
| `clMax` | number | Maximum lift coefficient (dimensionless); bounds the available aero g. |
| `loftAngle` | number | Loft climb angle, rad, for long shots; `0` = fly level. |

The ten energy fields (`launchMass` … `loftAngle`) are all **optional and default to 0**.
A file that sets `launchMass`, `propellantMass`, `referenceArea`, and `cd0` (all > 0)
gets the physical **boost/sustain/coast energy model** (`MissileKinematics`): the missile
accelerates under boost, sustains, then coasts on — its speed is integrated from thrust
and drag each tick, its turn is capped by the lower of `maxTurnG` and the available
aero g, and it exhausts when the propellant is gone *and* it has bled below the speed
floor (or when it passes `maxRange`). A file without them (or with any of those four
zero) falls back to the legacy constant-speed / range-timer model, so old files keep
working unchanged.

### Terminal Pk (miss-distance lethality)

When the proximity fuze fires, the kill probability is derived from the **miss
distance** — the closest-approach distance between the missile and the target at that
instant — the warhead's lethal radius, and the target's defensive effort:

`Pk = pk × L² / (L² + d²) × exp(−0.14 · max(0, g − 2)) × weather`   (× 1.25 for an IR rear-aspect approach)

where `L` is the lethal radius, `d` the miss distance, and `g` the **peak load factor**
the target has pulled since launch (tracked on the missile by the weapons system, capped
at 10 g).

- **The geometry term** `L²/(L² + d²)` is 1.0 at a 0 m miss, 0.5 at one lethal radius,
  and 0.2 at two — monotonic in the miss distance. A near hit is a good kill; a wide
  miss (two lethal radii off) is a miss.
- **The g-factor** `exp(−0.14·max(0, g−2))` is 1.0 at ≤ 2 g (a gentle turn is not a
  defensive maneuver), 0.57 at 6 g, and 0.38 at 9 g — monotonic in the target's g. This
  is the demoted `EvasionFactor` (deleted in T2.2(a), which had returned 1.0 for every
  radar missile): a hard-maneuvering target is a harder kill even when the miss distance
  barely widens, because a radar seeker's CA track follows a smooth turn well.
- **`pk`** is the max Pk at a 0 m miss — a warhead that detonates against the airframe
  is a near-certain kill, so every shipped missile is calibrated to 0.95.
- **Weather** multiplies on top (`Weather.MissileFactor`).
- For **IR**, a rear-aspect (tail-chase) approach gets a 1.25× boost — the seeker has a
  clear view of the target's high-IR-signature tail. The launch gate reads the *same*
  signature geometry (T4.3(b)): the aspect-scaled seeker lock range decides which IR shots
  are taken, and the exhaust side is the hot side for the lock, this boost, and the flare
  effectiveness alike — one convention end to end.

The Pk is a pure function of the fuze-time state (miss distance, peak g, aspect,
weather) — it draws no RNG; the kill/miss roll against it uses the battle's seeded RNG
exactly as before, so the determinism contract is untouched.

#### Why peak g, not the g at the fuze

A pilot's defensive burst (a 2–3 s hard turn — a break or scissors) usually *ends
before the intercept*: at the moment the fuze fires the target is often flying straight
again, so the instantaneous g at the fuze would read ~1 g and see no evasion at all. A
short endgame window would have the same problem, just less of it. The **peak over the
missile's flight** captures the defensive effort wherever it happened. It cannot be
gamed by a sub-second spike: the flight model rate-limits bank (`maxBankStep`), so the
peak is always a *sustained* pull — which is what a defensive maneuver is.

#### Calibration

The lethal radius is calibrated per missile from the seeker: `L = d_s·√(Pk_m/(0.95−Pk_m))`,
where `d_s` is the miss distance a tail-chase shot at a fleeing 300 m/s target measures
and `Pk_m` the Pk that should result at that miss distance (the roadmap band's
non-maneuvering value). This preserves the measured Pk at the measured miss distance
while giving the warhead a physically sensible lethal radius. Missiles whose seeker
never converged in the test (a 0 m miss distance) get a physical warhead radius instead
(15 m for a modern BVR warhead, 10 m for a SARH). Every resulting `L` fits inside its
proximity fuse, so no caps were needed.

The calibrated roadmap bands (clear sky, a 300 m/s tail-chase target):

| Shot | Pk | Roadmap band |
|---|---|---|
| AIM-120D vs non-maneuvering (5.2 m miss, 1 g) | 0.85 | 0.7–0.9 ✓ |
| AIM-120D vs hard-maneuvering (5.2 m miss, 9 g peak) | 0.32 | 0.2–0.4 ✓ |
| AIM-9X from the rear (2.5 m miss, 1 g) | 0.70 | 0.6–0.8 ✓ |

The two loss terms are tuned **together**, not independently: for a radar missile the CA
track follows a smooth turn well, so the g-factor carries the band and the miss distance
barely widens; for an IR missile both terms act (the seeker lags a turning target, so
the geometry widens *and* the g-factor drops). In a compressed engagement where the
target turns 9 g for the *entire* terminal phase, both terms act at once and the Pk
drops below the band — a harder case than the roadmap's burst, and a better one for the
defender. The g-sensitivity (0.14 per g above 2 g) is a single **global** constant in
v1; if a specific missile's band drifts, the natural next step is to make it (or the
2 g threshold) a per-missile parameter.

### Example

```json
{
  "name": "AIM-120D", "foxNumber": 3, "isRadarGuided": true,
  "speed": 1372, "maxRange": 150000, "launchRange": 90000, "lockRange": 60000,
  "maxAspect": 1.0, "maxTurnG": 40, "pk": 0.95, "proximity": 25, "lethalRadius": 15.2,
  "seekerRange": 40000, "seekerError": 8, "reacquireDelay": 3.0,
  "launchMass": 161, "propellantMass": 55, "boostThrust": 86000, "boostTime": 2.0,
  "sustainThrust": 22000, "sustainTime": 6.0, "referenceArea": 0.032, "cd0": 0.2,
  "clMax": 4.0, "loftAngle": 0.6
}
```

The ten bundled missile families are calibrated to realistic per-missile values (T2.1d):
a real total mass, a real frontal area from the real body diameter, a propellant fraction
of roughly 30–55% of the total mass, and `clMax` 4.0 (a realistic available aero-g).
The boost/sustain structure, the design max-speed cap, and the loft angle are the
per-missile *design* choices that set the speed profile. When you add a new missile,
start from a real spec sheet: measure the body diameter for `referenceArea`
(π/4·d²), take the total mass and a propellant fraction, and keep `clMax` near 4.0.

The four guidance categories map onto `foxNumber` + `isRadarGuided`: **IR** (Fox 1,
`isRadarGuided: false`), **SARH** (Fox 2, `true`), **ARH** (Fox 3, `true`), and **SAM**
(Fox 0, `true`). A new missile — even a new guidance category — is a file, not code.

### What guards it

The loader (`MissileTypeFile.ToType`) rejects a missing guidance limit (a missile that
cannot turn cannot intercept) and the non-physical values: a zero or negative speed (a
missile that never flies), a Pk outside [0, 1], a zero `maxRange`/`launchRange`/
`proximity` (the missile ends at launch / can never launch / never detonates), and any
negative range, aspect, error, delay, loft angle, or energy-model field (a zero in an
energy field means "absent" — the documented legacy-model sentinel). `JsonLoadingTests`
loads every file in `data/missiles` and checks the name, Fox number,
radar-vs-IR flag, and plausible ranges — including that the guidance limit implies a
physical turn rate at the missile's design speed (0.05–1.2 rad/s) and never exceeds
60 g, that every shipped missile is calibrated to a near-certain kill at a 0 m miss
(pk 0.9–1.0; T2.2(c)) and declares a lethal radius that does not exceed the proximity
fuse radius, and that the energy fields (when present) are physically plausible (mass
50–400 kg, propellant a positive fraction of the mass, area 0.01–0.1 m², Cd0 0.05–0.5,
ClMax 1–8). `PkModelTests` pins the Pk model itself: monotonic in the miss distance and
the target's peak g, a 0 m miss ≈ 0.95, a wide miss < 0.5, the calibrated roadmap
bands, and the peak-g tracking in `StepMissiles`. `LoaderFuzzTests` pins the loader's
adversarial-input contract (missing / negative / huge / malformed). A file that sets the
energy fields gets the physical energy model; one that omits them keeps the legacy
constant-speed model.

## Adding a map

**Where:** `data/maps/<name>.json`. Maps are loaded with `MapLoader.Load(path)`.

You have two ways to make one: **write the JSON by hand** (small/flat maps) or **generate
it with the map tool** (real elevation). The generated route is the one to use for
real-world coastlines.

### The schema

| Field | Type | Meaning |
|---|---|---|
| `name` | string | Display name. |
| `era` | string | `WorldWarTwo` \| `ColdWar` \| `Modern` (sets the expected size). |
| `width` | number | Map width along X, meters. |
| `depth` | number | Map depth along Y, meters. |
| `blueBase` | [x, y, z] | Blue airfield position, meters. |
| `redBase` | [x, y, z] | Red airfield position, meters. |
| `originLat` | number | WGS84 latitude (deg) of the local (0,0) corner. |
| `originLon` | number | WGS84 longitude (deg). |
| `originAlt` | number | Origin altitude (m) of the local Z=0 plane. |
| `terrain` | object | `{ "type": "flat" }` or a heightmap (below). |

A heightmap `terrain` adds:

| Field | Type | Meaning |
|---|---|---|
| `type` | string | `"heightmap"`. |
| `grid` | number[][] | Elevation in meters, indexed `[y][x]` (each outer array is a row). All rows the same length. |
| `originX` / `originY` | number | World position of grid cell (0,0), meters. |
| `cellSize` | number | Square cell size, meters (default 1000). |

### Generating with the map tool

`tools/AirCombat.MapGen` builds a `data/maps/*.json` map (with real elevation) from a
location, plus an elevation-shaded SVG preview:

```
dotnet run --project tools/AirCombat.MapGen -- \
    --name "My Map" --lat 37.5 --lon 26.7 [options]
```

| Option | Meaning |
|---|---|
| `--name <text>` | Map display name (required). |
| `--lat <deg>` / `--lon <deg>` | The map's **south-west** corner (the local (0,0) point) (required). |
| `--size <meters>` | Map size, square (default 400000 = the modern 400×400 km box). |
| `--cells <n>` | Elevation grid resolution, cells per side (default 80; 2..512). |
| `--alt <meters>` | Origin altitude of the local Z=0 plane (default 0). |
| `--era <era>` | `WorldWarTwo` \| `ColdWar` \| `Modern` (default Modern). |
| `--source <api\|file>` | Elevation source (default `api` = OpenTopoData SRTM 90 m). |
| `--grid-file <path>` | For `--source file`: a CSV or JSON `[[…],[…]]` elevation grid. |
| `--out <path>` | Output map JSON (default `data/maps/{name}.json`, kebab-cased). |
| `--preview <path>` | Preview SVG (default: the output path with a `.svg` extension). |

The `api` source fetches real SRTM elevation from OpenTopoData (needs network); `file`
reads a local grid (offline). The tool writes the map JSON and an SVG preview you can open
to sanity-check the terrain before using it.

### Using a map

- **Terminal:** `dotnet run --project src/AirCombat.Terminal -- --map <name-or-path>`.
  A bare name (`gulf-of-corinth`) resolves against `data/maps`.
- **Web viewer:** pick it from the map list (the `data/maps` JSON is embedded).

When a scenario is applied to a loaded map, its unit placements are **scaled
proportionally** to the map's size (see `Scenario.WithArea`), so a 400×400 km map spreads
the battle to opposite corners instead of clustering both teams in one.

### What guards it

The loader (`MapFile.ToBattleArea`) rejects a short base array, a non-positive width or
depth, an out-of-range WGS84 origin (|lat| > 90, |lon| > 180), a zero-column or ragged
heightmap grid, and a non-positive heightmap cell size (it would divide by zero in the
bilinear sampler); below-sea-level elevations are legitimate and load. `MapGen.Tests`
covers the generator's pure logic (CLI parsing, cell geometry, grid→JSON
round-trip, elevation sources, preview); `TerrainTests` loads the shipped sample maps and
checks their heightmaps; `JsonLoadingTests` round-trips the map format; `LoaderFuzzTests`
pins the loader's adversarial-input contract (missing / negative / huge / malformed).

## Adding weather

Weather is plain data (`Weather`, a `Scenario` property) — a new weather is a new preset
method on `Weather` (or a `new Weather { … }` in a scenario), not a new type. The
parameters are base values, each of which can oscillate over the battle clock
(`<base> + <amplitude>·sin(2π·t/period + phase)`; a zero amplitude is static), and the
derived factors (`SensorFactor`, `MissileFactor`, `IrFactor`, `WindVector`,
`SeaLevelDensity`) follow from them:

- **Static presets** — `Clear()`, `Overcast()`, `Storm()` (the historical fixed
  conditions).
- **Time-varying presets** — `ClearVarying()`, `OvercastVarying()`, `StormVarying()`
  (D1: the conditions oscillate over the battle clock, e.g. a storm that surges and
  lulls).
- **Spatial presets (T3.3)** — `FrontalPassage(mapWidth?)` (mostly clear air + a cold
  front sweeping east across the map: extra cloud/rain, reduced visibility, cooler air,
  a wind shift; the band scales to 10% of the theater, minimum 10 km) and `Shear()`
  (calm clear air whose wind veers and strengthens with altitude — a low-level jet).

The spatial presets make the weather a **field**: conditions vary by *location* (the
front) and *altitude* (the wind shear), so every consumer (sensors, flight model,
missiles, pilots) samples the field at its own position via `sim.WeatherAt(pos)` — a
jet inside the front's band has shorter sensor ranges and a shifted wind, and pilots at
different altitudes fly in different winds. With every spatial parameter at zero the
field is constant and `WeatherAt` returns the weather itself, so a battle without
spatial parameters is bit-for-bit the historical single-condition behaviour.

The global `Weather` properties keep reporting the **reference conditions** (the HUD
header and the TacView weather line show them, annotated with a `+ front` / `+ shear`
marker when present); the local effects are per-position and not part of the summary.

### Using it

- **Terminal:** `dotnet run --project src/AirCombat.Terminal -- --scenario modern
  --weather front` (or `shear`; the historical names: `clear`, `overcast`, `storm`,
  `clear-varying`, `overcast-varying`, `storm-varying`). The front's band scales to the
  scenario's map (or the `--map` override, if given).

### What guards it

`WeatherTests` pins the time-varying contract (static = historical values, oscillation
bounded, determinism); `WeatherFieldTests` pins the spatial contract (constant field =
the weather itself, shear profile with altitude, front sweep over time, blend bounds,
clamping, determinism); `SpatialWeatherSimTests` pins the sim-level wiring (a fronted
battle diverges from its no-front twin, spatial battles are deterministic);
`ProgramTests` covers the CLI presets.

## Verification checklist

After adding any content:

```
dotnet build                                   # does it compile / load?
dotnet test --filter "Category!=Slow"          # fast: the JSON-loading + range tests
dotnet test --filter "Category=Slow"           # the full-battle canaries (if you fielded it)
dotnet run --project src/AirCombat.Terminal -- --non-interactive --ticks 2000   # eyeball it
```

And if you touched `data/`, rebuild the web viewer to see it in the browser.

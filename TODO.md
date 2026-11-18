# TODO

## Next: TacView export
- [ ] **TacView telemetry export** (see "Later") — the entity model + `GeoTransform` are now in place to feed it. **One review finding still blocks it:** `ForEra` never setting a `Geo` origin (M10) — era maps would be placed in the Gulf of Guinea. (The entity-ID collision, H1, is now fixed, so the export will no longer merge distinct objects.)

## Code review findings (2026-11-17)
> Full-project review (physics, AI, sensors, EW, ground, weapons, battle core, terminal, tests, data). Work top-down by severity. Labels: **H** = high, **M** = medium, **L** = low, **X** = latent (only bites on a non-shipping config, e.g. a heightmap map — the prototype ships a flat map), **D** = design.

### High — fix before trusting the sim
- [x] **H1 — Entity-ID collision across all kinds.** `IEntity.Id` is documented "unique within the battle" (`IEntity.cs:46`) but `WeaponsSystem._nextId` (`WeaponsSystem.cs:15`) restarts at 1, as do aircraft (`Scenario.cs:95`), ground units (`:133`) and ships (`:153`) — so aircraft #1, ground #1, ship #1 and the first missile/bullet all have `Id == 1`. Internal lookups are per-list so the sim runs, but any consumer keying on `Id` (TacView, HUD selection) silently merges distinct objects. **Done:** single battle-wide counter `BattleSimulation.NextId()`; `Scenario` (aircraft/ground/ships) and `WeaponsSystem` (missiles/bullets) all draw from it. New test `Entity_Ids_Are_Unique_Across_Kinds`.
- [x] **H2 — Missile proximity fuse tunnels.** `WeaponsSystem.cs:221` checks `dist < Proximity` on the *post-tick* position only. A SAM at 1400 m/s moves 140 m per 0.1 s tick against a 30 m fuse (`Missile.cs:63`); the IR moves 42 m/tick against 18 m (`Missile.cs:44`). A missile that passes within the fuse mid-tick but ends outside it never detonates. Bullets already use a swept `PointToSegment` (`:166`). **Done:** `StepMissiles` now captures `prev` and tests `PointToSegment(target.Pos, prev, m.Pos) < Proximity` (swept), matching the bullet model.
- [x] **H3 — God-view leak in aim/fire.** The pilot *decides* from contacts but the weapons *aim on truth*: `InterceptPoint` reads the target's true `Speed`/`Heading`/`ClimbRate` (`Pilot.cs:529-535`); `TryLaunchMissile` re-gates the envelope against the true position/aspect (`WeaponsSystem.cs:31-33`); `SpawnBullet` leads from the true `target.Pos` (`:123-124`). This violates the stated "no god view anywhere" principle (`AGENTS.md`). **Done:** added `Contact.EstimatedVelocity` + a constant-velocity `Track` (in `SensorSystem` and `GroundSensorSystem`) that smooths position/velocity; `InterceptPoint` leads from the contact's estimated position+velocity; `TryLaunchMissile`/`FireGuns`/`SpawnBullet` take the `Contact` and gate/aim on the estimate. Sensor error now propagates into aim error. (Residual: the missile's own `Steer` guidance still reads the true target — see M11.)

### Medium
- [ ] **M1 — Ground-radar contacts are error-free and flow into the data link.** `GroundSensorSystem.cs:74` sets `EstimatedPosition = a.Pos` (true); `DataLink.cs:43` merges the ground picture into every networked airframe's `Contacts`. A data-linked fighter therefore gets the *exact* position of anything a ground radar sees — the strongest erosion of honest sensing. **Fix:** add a small position error to ground contacts (or document the "near-true" decision).
- [ ] **M2 — One-sided altitude estimate.** `SensorSystem.cs:122` clamps `errZ` to `≥ 0`, so `EstimatedPosition.Z` is always ≥ true altitude (≈ +60 m mean bias at 10 km). The pilot intercepts toward `EstimatedPosition` (`Pilot.cs:535`), so low targets are over-estimated. **Affects the default flat map.** **Fix:** make the Z error symmetric, or clamp against `Terrain.HeightAt` instead of the target's own Z.
- [x] **M3 — `FireGuns` has no faction check.** `WeaponsSystem.cs:92` checks alive/ammo but not `shooter.Faction == target.Faction` (unlike `TryLaunchMissile:25`). Current call sites are faction-filtered so no friendly fire today, but the public API is one future caller from shooting wingmen. **Done:** added the faction check (landed together with H3, which rewrote `FireGuns`).
- [ ] **M4 — `_pilots[a.Id]` throws for a pilot-less aircraft.** `BattleSimulation.cs:209` (physics) and `GetPilot` (`:85`) index the dictionary directly; `Squadron.SetOrder` (`Squadron.cs:52`) calls it. `BattleSimulation.Aircraft` is a public list, so a user-added aircraft without a pilot crashes the whole tick with `KeyNotFoundException`. **Fix:** `TryGetValue` + null-safe `GetPilot`.
- [ ] **M5 — ARH missiles are dead weight / `HasAirToAirWeapons` inconsistency.** `ChooseWeaponKind`/`InWeaponEnvelope` only ever test `IrMissiles` (`Pilot.cs:416,427`); `TryLaunchMissile` only maps `IrMissile` (`WeaponsSystem.cs:27-28`); yet `HasAirToAirWeapons` counts `ArhMissiles > 0` (`Loadout.cs:23`). An ARH-only loadout reports "has weapons" so the pilot chases a target it can never shoot until the 45 s timeout. **Fix:** implement an air-launched AARAM (see "Later") *or* drop `ArhMissiles` from the air path.
- [ ] **M6 — Ground "zombie" aircraft.** `FlightModel.cs:99` pins `Pos.Z` to the ground on contact, but the kill test (`:115`) only fires when `ClimbRate < -5 || Speed < 60`. A slow descent (`-5 ≤ ClimbRate < 0`) at `Speed ≥ 60` is neither killed nor lifted: the aircraft slides along the terrain forever, still alive, still in `AliveCount`. **Fix:** kill on any terrain contact, or add a minimal landed state (engine off, no slide, excluded from `AliveCount`).
- [ ] **M7 — `Console.SetCursorPosition` throws on redirected output.** `Program.cs:86` is unguarded (color *is* guarded at `:58`), so a piped interactive run (`… | tee log`) crashes on the first frame. **Fix:** only reposition/redraw when `!Console.IsOutputRedirected`.
- [ ] **M8 — `int.Parse` throws on bad CLI args.** `Program.cs:31,34` — `--ticks abc` / `--seed xyz` crash with a raw stack trace. **Fix:** `int.TryParse` + usage message to stderr + non-zero exit.
- [ ] **M9 — Ships are invincible.** Both weapons resolvers only look up `GetAircraft` (`WeaponsSystem.cs:162,193`), so `Ship.Integrity`/`Alive` (`Ship.cs:29-32`) are dead state implying a health bar that can never drop; ships also ignore terrain. **Fix:** resolve missiles/bullets against ships, or drop the health fields so the model doesn't over-promise.
- [ ] **M10 — `ForEra` never sets a `Geo` origin.** `BattleArea.cs:69-82` leaves `Geo` at the default (0,0,0), so every era map silently anchors at the Gulf of Guinea and TacView output for era maps is geographically meaningless. **Fix:** set an explicit, documented origin per era (or document that era maps are unanchored).
- [ ] **M11 — Missile `Steer` guidance reads the true target.** `WeaponsSystem.Steer` (`WeaponsSystem.cs:252-277`) homes the missile on the target's true `Pos`/`Heading`/`Speed`/`ClimbRate`, so the missile's seeker has perfect knowledge (a residual god-view left when H3 made the *pilot's* aim honest). Because the guidance re-converges on truth, the honest launch aim doesn't actually cause a miss. **Fix:** give the missile a seeker model — steer on the launcher's contact estimate (or a per-missile track) so sensor error propagates through the whole shot, not just the launch.

### Low / hardening
- [ ] **L1 — Dangling `--ticks`/`--seed` silently ignored** (`Program.cs:30,33`) — the `when i+1 < args.Length` guard drops the flag with no warning, so the battle runs to completion instead of the requested cap.
- [ ] **L2 — `FrameWidth` and the renderer `cols` are independently hardcoded to 110** (`Program.cs:15` vs `:59`) — change one, not the other, and lines mis-pad. Single source of truth.
- [ ] **L3 — Rendered frame overflows small terminals** (`Program.cs:59`, `IsoRenderer`) — ~33 lines vs a 25-row console scrolls every frame. Derive `mapRows` from `Console.WindowHeight`.
- [ ] **L4 — `SpeedChange` is set, not accumulated** (`CommandHandler.cs:41,44`) — a held key steps speed once per poll instead of accumulating.
- [ ] **L5 — Battle ends instantly if a faction fields no aircraft** (`BattleSimulation.cs:230-232`) — a ground/ship-only faction ends on tick 1 with "Mutual destruction". Record each faction's starting aircraft count in `Build` and only end for factions that had aircraft.
- [ ] **L6 — `SquadronOrder.TargetId` is never read** (`Pilot.cs:53-61`) — a player-issued "engage target X" order is silently dropped. Honor it in `OnNewOrder` (adopt if detected, else fall back to `AcquireTarget`).
- [ ] **L7 — Determinism rests on `Dictionary` enumeration order** (`BattleSimulation.cs:190,201`) — `_ewSuites.Values`/`_pilots.Values` are stable in practice (insertion order, no removals) but not spec-guaranteed; `Random` reproducibility is also per-runtime-version. Iterate snapshots/ordered lists.
- [ ] **L8 — `AllEntities` is a lazy iterator over mutable lists** (`BattleSimulation.cs:47-57`) — iterating it mid-tick throws `InvalidOperationException`. Materialize or document the constraint.
- [ ] **L9 — Duplicated edge-reversal logic** in `Ship.cs:73-80` and `GroundUnit.cs:82-89` (identical margin/reverse blocks) — extract a shared helper.
- [ ] **L10 — Stall-recovery comment contradicts the model** — `Pilot.cs:139` says "pull up hard" but `FlightModel.cs:77` forces `ClimbRate ≤ -20` (a dive) on a stall. Net behavior recovers (smoothing pulls it back), but the comment misleads. Fix the comment or the logic.
- [ ] **L11 — Induced drag uses the uncapped `cl` past stall** (`FlightModel.cs:64`) — the *displayed* AoA is capped at `StallAoA` (`:63`) but drag uses the uncapped `cl`, so a deep stall over-counts induced drag. Use `clDrag = min(cl, ClAlpha·StallAoA)`.
- [ ] **L12 — Speed clamp can invert** (`FlightModel.cs:80`) — `Clamp(newV, 40, MaxSpeed)` degenerates if a model had `MaxSpeed < 40`. Use `Math.Min(40, MaxSpeed)` as the lower bound.
- [ ] **L13 — `LoadFactor` divides by `dt`** (`WeaponsSystem.cs:276`) — safe at the fixed 0.1 s step but unguarded if ever called with `dt = 0`.
- [ ] **L14 — Air-launched missile coast burns budget faster than the data implies** (`WeaponsSystem.cs:45,273`) — initial speed is `type.Speed + launcher.Speed + climb`, then `Steer` snaps to exactly `type.Speed`; `Travelled` accumulates the real (higher) speed.

### Latent (heightmap / edge data — fire once real terrain or bad data is loaded)
- [ ] **X1 — Heightmap is transposed (x↔y).** `Terrain.cs:45-56` maps world x→`GetLength(0)`, y→`GetLength(1)`, but `MapLoader.cs:76-79` fills `heights[r,c] = Grid[r][c]` (rows=y, cols=x). A `[y][x]` grid (the normal convention) is read transposed. Pick one convention and enforce it.
- [ ] **X2 — Ground units never sync Z to terrain** (`GroundUnit.cs:89`) — a unit placed at Z=0 stays at sea level over a mountain, so `GroundSensorSystem` LOS starts inside the ground (`:64`) and the radar sees nothing; horizon/clutter also use MSL not AGL (`:58,61`). Snap `Position.Z` to `Terrain.HeightAt` + antenna height each tick.
- [ ] **X3 — Low-altitude clutter gate uses MSL, not AGL** (`GroundSensorSystem.cs:61`) — a target at 1030 m MSL over a 1000 m ridge (30 m AGL) is not cluttered. Compare against `Pos.Z - Terrain.HeightAt`.
- [ ] **X4 — `RadarHorizon` returns horizontal distance but is compared to 3-D slant** (`GroundSensorSystem.cs:58`) — slightly conservative for high targets. Add a comment (or convert).
- [ ] **X5 — `Weather` density divides by zero at −273.15 °C** (`Weather.cs:58`) — guard the denominator.
- [ ] **X6 — `HeightmapTerrain` divides by `cellSize`** (`Terrain.cs:45`) — a hand-written JSON with `cellSize = 0` → NaN/Infinity. Validate `cellSize > 0`.
- [ ] **X7 — `Math.Pow(Rcs, 0.25)` is NaN for a negative `Rcs`** (`SensorSystem.cs:70`, `GroundSensorSystem.cs:54`) — degrades to "not detected" rather than crashing, but validate the data.
- [ ] **X8 — `GeoTransform` → ±Infinity/NaN at latitude ±90°** (`GeoTransform.cs:44`) — guard the denominator or validate `|lat| < 90` in the ctor.
- [ ] **X9 — `MapLoader` base/heightmap validation** — `BlueBase[0]/[1]` throw `IndexOutOfRangeException` on a short array (`:65-66`); a ragged heightmap row throws (`:74-79`). Validate and throw a descriptive `InvalidDataException`.
- [ ] **X10 — MAW hands the pilot the missile's true position** (`ElectronicWarfareSuite.cs:56`, `Pilot.cs:399`) and **SAM-avoidance uses the site's true position** (`Pilot.cs:155`) — both mild god-view reads (the SAM one is documented as a prototype simplification). Report an estimated position / bearing+rough-range instead.
- [ ] **X11 — No track persistence / coasting** — all three sensor systems rebuild contacts from scratch each tick, so a target masked for one tick vanishes and reappears next (contacts flicker; no coasted extrapolation).
- [ ] **X12 — Jamming has a one-tick lag** (sensors step 1 → EW step 4) — acceptable for a fixed-step sim; add a comment so it isn't "fixed" into a feedback loop.
- [ ] **X13 — Missiles/bullets ignore terrain and map bounds** — they fly through mountains and outside the area until fuel/lifetime expires (aircraft get terrain checks; projectiles get none).

### Design & architecture (broader)
- [ ] **D1 — Static weather** — set once per scenario, never varies (the "Later" dynamic-weather item is the real fix; even a slowly-varying wind would add realism).
- [ ] **D2 — O(n²) ray-marched line-of-sight** (`SensorSystem.cs:144`, `GroundSensorSystem.cs:110`) — fixed 500 m step, ≈90 samples at 45 km, so O(N²·range) per tick. Fine at 16 aircraft; the main performance/accuracy risk for the "100+ aircraft" goal. Consider spatial partitioning / an adaptive step.

## Tests (not yet written)
> The suite is 3 files / 21 tests, all concentrated in `GeoTransform`, the `IEntity` model, and full-battle smoke. The subsystems below have **no direct unit tests** — a regression in any of them only surfaces as a weak signal in the full-battle smoke test.
- [ ] **Flight model (biggest gap):** speed equilibrium (thrust vs drag), sustained-vs-instantaneous turn + induced-drag energy bleed, stall + low-alt pull-out, fuel burn / engine-off, excess-power climb limit, service ceiling, terrain-impact crash
- [ ] **Sensors + DataLink + EW (the "honest sensing" headline):** assert there is *no god-view*; range/stealth/jamming/weather/terrain-LOS gating; per-target best-quality merge; faction-wide data-link sharing; countermeasure decoys; jammer degrades radar
- [ ] **Ground:** radar horizon vs altitude; SAM target-select / launch / reload / kill
- [ ] **Pilot:** state transitions (inbound→engage→attack→evade→reform), low-fuel RTB, SAM avoidance
- [ ] **Squadron:** formation slots, order propagation, leader replacement on kill
- [ ] **Weapons:** missile launch envelope, guidance/turn, proximity fuse + Pk, gun fire-rate accumulator, swept bullet hit
- [ ] **JSON loading:** `AircraftModelLoader` + `MapLoader` round-trip (see also the dead-data note below)
- [ ] **`Vec3`/`MathUtil`:** `FromHeading`/`HeadingOf` round-trip, `WrapAngle`, `Clamp`
- [ ] **Extend the determinism test** (`BattleSmokeTests.cs:24`) beyond aircraft to also compare missiles, ground units, ships, bullets, and the event list — so non-determinism in any subsystem is caught
- [ ] **Terminal has no test project** — CLI arg parsing and the renderer projection are untested (the arg-parsing bugs above would be caught by one)
- [ ] **The 8 `data/aircraft/*.json` files are dead data** — nothing loads them (`Scenarios.Skirmish` hardcodes `AircraftModels.Fencer`; the terminal never calls `AircraftModelLoader`). Add a test that loads all 8 and asserts schema/units, or wire them into a multi-type scenario (see "Later")

## Later (post-prototype)
- [ ] **TacView telemetry export** — write a `TacViewExporter` that emits the [TacView](https://www.tacview.net/) log format (`tacview.log`) so battles can be replayed in the free 3D TacView viewer:
  - `frame` records (sim time), `aircraft` records (WGS84 lat/lon/alt, velocity, attitude, fuel, weapons), `missile` records, `ground` records (radars/SAM sites), `event` records (launch/hit/kill), `weather`, `map`.
  - Coordinate transform: **done** — `GeoTransform` (local meters ↔ WGS84) is on `BattleArea`/`MapFile`; each `IEntity.ToGeo` uses it.
  - Hook into `BattleSimulation` as an observer (no coupling into the sim core); `--tacview <file>` flag in the terminal app.
  - Validate against a known-good TacView sample; add a test that the output parses.
- [ ] Multiple aircraft types per era (WWII prop, cold-war, modern) — data-driven, just add data
- [ ] Air-to-air ARH missiles for fighters (true BVR duels)
- [ ] SEAD: attack SAM sites/radars (anti-radiation missiles, bombs)
- [ ] Radar sweeps/flicker and track quality over time
- [ ] Dynamic weather (moving fronts, wind shear)
- [ ] Sample heightmap terrain maps
- [ ] Replay files (seed + input log)
- [ ] Unity / web frontend consuming AirCombat.Core
- [ ] Scale pass: 100+ aircraft performance

## Housekeeping
- [x] Fixed all three High review findings (H1 entity-ID collision, H2 missile-fuse tunneling, H3 god-view aim/fire) + M3 (gun faction check). See "Done (this session)".
- [x] Full-project code review (2026-11-17) — findings captured in the "Code review findings" section above (3 High, 11 Medium, 14 Low, 13 Latent, 2 design).
- [x] Updated `AGENTS.md` to describe the real project (layout, architecture, conventions, gotchas).

---

## Done (this session)
- [x] **Fixed the three High review findings (+ M3).** **H1:** single battle-wide id counter `BattleSimulation.NextId()` — aircraft/ground/ships (`Scenario`) and missiles/bullets (`WeaponsSystem`) all draw from it, so `IEntity.Id` is unique across kinds (new test `Entity_Ids_Are_Unique_Across_Kinds`). **H2:** swept proximity fuse — `StepMissiles` tests the missile's path segment (`PointToSegment`) against the target so a fast missile can't tunnel through between ticks. **H3:** honest aim/fire — added `Contact.EstimatedVelocity` + a constant-velocity `Track` (in `SensorSystem` and `GroundSensorSystem`); `InterceptPoint` leads from the contact's estimated position+velocity, and `TryLaunchMissile`/`FireGuns`/`SpawnBullet` gate/aim on the sensor estimate instead of the true target. **M3:** added the missing faction check to `FireGuns`. All 21 tests green; a full Skirmish still converges with kills.
- [x] **Tests for the entity model + battle.** `GeoTransformTests` (origin, N/E axes, alt offset, round-trip, 1 km ≈ 9e-3°), `EntityModelTests` (`IEntity` coverage per kind: aircraft/missile/ground/ship/bullet, attitude mapping, fuel fraction, `ToGeo`), `BattleSmokeTests` (determinism: same seed ⇒ identical positions; different seed ⇒ divergence; full Skirmish fights to a winner with kills; `AllEntities` population + valid geo). 20 tests, all green in ~12 s.
- [x] **Unified dynamic-object (entity) model.** `IEntity` contract (id, name, faction, kind, pos, velocity, roll/pitch/yaw/heading, airspeed, g, AoA, fuel, radar state, integrity, alive, `ToGeo`) implemented on **aircraft, missiles, ground units, ships and bullets**. `GeoTransform` (local meters ↔ WGS84) on `BattleArea`/`MapFile`. New types `Ship`, `Bullet` (real gun projectiles, swept hit), `GroundVehicle` (mobile ground unit). `BattleSimulation.AllEntities` view; terminal renders all kinds + prints the entity model. Fixed AoA units (CLα per radian) + stall-recovery to cut crash rate.
- [x] Engagement bug: leaders now intercept (Reform/Loiter → Engage for the leader), loiter/search fly a circle (jets can't hover), map-boundary check steers back to the area center, terrain crashes raise a `Crash` event. A full Skirmish now converges and produces kills + crashes.
- [x] Core wiring: `BattleSimulation` tick order (sensors → ground sensors → data link → EW → ground AI → pilots → physics → weapons); `SensorSystem` (stealth/jamming/weather/terrain-LOS); `DataLink` (faction-wide sharing); EW suite per aircraft (RWR air + ground, MAW, countermeasures, jammer); `Pilot` reads MAW from the EW suite + SAM-site avoidance.
- [x] Ground defenses: `GroundUnit`/`GroundRadar`/`SamSite`, `GroundSensorSystem` (radar horizon, terrain LOS, RCS, weather, jamming), SAM AI (target select, launch envelope, reload), `MissileTypes.Sam`, scenario deploys radars + SAM batteries.
- [x] Terminal app: `IsoRenderer` (auto-fit isometric, bases, ground units, SAM envelopes, aircraft, missiles, HUD, event log), `CommandHandler` (select/engage/move/hold/rtb/pause/speed), non-interactive mode with summary.
- [x] Flight model: sustained + instantaneous turn (rate/radius exposed, energy bleed), excess-power rate of climb, service ceiling.
- [x] 8 aircraft JSON files (F-35C, F-22, F-15EX, F-16, F/A-18F, Typhoon, Su-35, J-20) + `AircraftModelLoader`.
- [x] First full `dotnet build` passes (fixed namespace/type collisions, `Vec3` operators, `Weather` factories, `required`-property null bug).

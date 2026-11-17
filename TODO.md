# TODO

## Next: TacView export
- [ ] **TacView telemetry export** (see "Later") — the entity model + `GeoTransform` are now in place to feed it.

## Tests (not yet written)
- [ ] Flight model: speed equilibrium, sustained vs instantaneous turn (energy bleed), stall, fuel burn + engine-off, terrain crash, excess-power climb limit
- [ ] Sensors: range/stealth/jamming/weather/terrain-LOS gating; data-link sharing; RWR from air + ground radar
- [ ] EW: countermeasure decoys; jammer degrades enemy radar contact
- [ ] Ground: radar horizon vs altitude; SAM launch, reload, kill
- [ ] Pilot: state transitions (inbound→engage→attack→evade→reform), low-fuel RTB, SAM avoidance
- [ ] Squadron: formation slots, order propagation, leader replacement on kill
- [ ] JSON loading: map file, aircraft model file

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
- [x] Updated `AGENTS.md` to describe the real project (layout, architecture, conventions, gotchas).

---

## Done (this session)
- [x] **Tests for the entity model + battle.** `GeoTransformTests` (origin, N/E axes, alt offset, round-trip, 1 km ≈ 9e-3°), `EntityModelTests` (`IEntity` coverage per kind: aircraft/missile/ground/ship/bullet, attitude mapping, fuel fraction, `ToGeo`), `BattleSmokeTests` (determinism: same seed ⇒ identical positions; different seed ⇒ divergence; full Skirmish fights to a winner with kills; `AllEntities` population + valid geo). 20 tests, all green in ~12 s.
- [x] **Unified dynamic-object (entity) model.** `IEntity` contract (id, name, faction, kind, pos, velocity, roll/pitch/yaw/heading, airspeed, g, AoA, fuel, radar state, integrity, alive, `ToGeo`) implemented on **aircraft, missiles, ground units, ships and bullets**. `GeoTransform` (local meters ↔ WGS84) on `BattleArea`/`MapFile`. New types `Ship`, `Bullet` (real gun projectiles, swept hit), `GroundVehicle` (mobile ground unit). `BattleSimulation.AllEntities` view; terminal renders all kinds + prints the entity model. Fixed AoA units (CLα per radian) + stall-recovery to cut crash rate.
- [x] Engagement bug: leaders now intercept (Reform/Loiter → Engage for the leader), loiter/search fly a circle (jets can't hover), map-boundary check steers back to the area center, terrain crashes raise a `Crash` event. A full Skirmish now converges and produces kills + crashes.
- [x] Core wiring: `BattleSimulation` tick order (sensors → ground sensors → data link → EW → ground AI → pilots → physics → weapons); `SensorSystem` (stealth/jamming/weather/terrain-LOS); `DataLink` (faction-wide sharing); EW suite per aircraft (RWR air + ground, MAW, countermeasures, jammer); `Pilot` reads MAW from the EW suite + SAM-site avoidance.
- [x] Ground defenses: `GroundUnit`/`GroundRadar`/`SamSite`, `GroundSensorSystem` (radar horizon, terrain LOS, RCS, weather, jamming), SAM AI (target select, launch envelope, reload), `MissileTypes.Sam`, scenario deploys radars + SAM batteries.
- [x] Terminal app: `IsoRenderer` (auto-fit isometric, bases, ground units, SAM envelopes, aircraft, missiles, HUD, event log), `CommandHandler` (select/engage/move/hold/rtb/pause/speed), non-interactive mode with summary.
- [x] Flight model: sustained + instantaneous turn (rate/radius exposed, energy bleed), excess-power rate of climb, service ceiling.
- [x] 8 aircraft JSON files (F-35C, F-22, F-15EX, F-16, F/A-18F, Typhoon, Su-35, J-20) + `AircraftModelLoader`.
- [x] First full `dotnet build` passes (fixed namespace/type collisions, `Vec3` operators, `Weather` factories, `required`-property null bug).

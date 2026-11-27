# TacView export

AirCombat can export a battle to the **TacView ACMI** format (`text/acmi/tacview`,
v2.2) so it can be replayed in the free [TacView](https://www.tacview.net/) 3D viewer.
The exporter is `TacViewExporter` in `src/AirCombat.Core/TacView/`.

## Using it

From the terminal:

```
dotnet run --project src/AirCombat.Terminal -- --tacview battle.acmi [other options]
```

The battle plays out (interactively, or `--non-interactive --ticks <n>` for a fixed
length) and is written to `battle.acmi`. Open that file in TacView to fly through the
battle in 3D. Combine it with `--map`, `--scenario`, and `--seed` to export any battle.

## Design: an observer, not a participant

The exporter **only reads** `BattleSimulation` state and writes records to a `TextWriter`.
It never mutates the sim and never touches the sim's RNG, so it **cannot affect
determinism** — exporting a battle changes nothing about how it plays out. (This is the
same read-only contract every front-end follows; see
[`architecture.md`](architecture.md#the-determinism-contract).)

The usage is:

1. `new TacViewExporter(sim, writer, ownsWriter, referenceTime)` — writes the file header.
2. `Update()` — once per tick, **after** `BattleSimulation.Tick(dt)`.
3. `Close()` (or `Dispose()`) — writes the final frame, flushes, and disposes the writer
   if it owns it.

## What it writes

**Header** (once): `FileType`, `FileVersion=2.2`, `ReferenceTime`, `RecordingTime`,
`Title`, `DataSource=AirCombat`, and `Theater` (the map name).

**Each frame** (`Update()`):

- A `#<time>` marker (the sim clock, seconds).
- A position record for **every live entity**, plus the final position of anything that
  was alive last frame but died this one (so TacView sees where it ended).
- An end-of-life event for each object that died this frame (see below).
- Any new sim events as `Message` events (the radio calls, kills, crashes, …).
- The weather summary, once, in the first frame.

**Entity records** use the ACMI `<hexId>,T=…` form, where `T` is
`Longitude|Latitude|Altitude|Roll|Pitch|Yaw` in **degrees** (longitude first, per the
ACMI spec). Position is converted from local meters to WGS84 via the map's `GeoTransform`.
Each kind adds its own properties:

| Kind | ACMI `Type` | Extra properties |
|---|---|---|
| Aircraft | `Air+FixedWing` | `Name` (airframe), `CallSign` (radio callsign), `Throttle`, `Afterburner`, `Fuel`, `AOA`, `RadarMode`, `IAS` |
| Missile | `Medium+Weapon+Missile` | `Name`, `Parent` (launcher id), `Fuel`, `RadarMode` |
| Ground radar | `Ground+Sensor` | `Name`, `RadarMode` |
| SAM site | `Ground+AntiAircraft` | `Name`, `RadarMode` |
| Ground vehicle | `Ground+Vehicle` | `Name`, `RadarMode`, `Fuel` |
| Ship | `Heavy+Sea+Watercraft` | `Name`, `Fuel` |
| Bullet | `Light+Weapon+Projectile` | `Name` |

Every record also carries `Color` (Blue/Red) and `Coalition` (Allies/Enemies) from the
entity's faction.

## The non-obvious parts

These are the details that make a replay look right, and the reason the exporter exists as
a dedicated component rather than a few `WriteLine`s:

- **`LeftArea` vs `Destroyed`.** The ACMI spec has no "end of life" event. The clean
  removal construct is **`LeftArea`** ("an object cleared the area") plus a `-<id>`
  removal line — that line is what actually makes TacView *drop* the object from the 3D
  view. A `Destroyed` event renders the object as a **frozen wreck**, which is right for a
  killed or crashed *platform* (aircraft, ground, ship) but wrong for a *projectile*
  (missile, bullet): TacView has no wreck model for a missile, so a `Destroyed` missile
  just hangs in the air where it expired. The exporter therefore picks by kind —
  **projectiles get `LeftArea` + a removal line; platforms get `Destroyed`.**
- **Angle unwrapping.** The sim wraps all angles to (-180°, 180°]. Exported raw, an object
  crossing true north (yaw) or inverting (roll) would jump 360° between samples, and
  TacView — which interpolates between samples — would animate that as a full spin (the
  "wobble and sudden movement" in a naive replay). The exporter keeps, per object, both the
  last *raw* and last *unwrapped* angle: each new raw sample is compared to the last raw
  sample, the step is folded into (-180°, 180°] (any real per-tick turn is far below 180°,
  so a larger step is a wrap), and the folded step is added to the accumulated unwrapped
  value. Comparing raw-to-raw (not raw-to-unwrapped) keeps the step on one scale so the
  accumulation stays correct past 360°. This is observer-side state only.
- **Degrees, not radians.** ACMI angles are in degrees; the sim uses radians. The exporter
  converts. The sign conventions match the sim exactly (roll + = right wing down, pitch +
  = nose up, yaw + = clockwise from true north), so only the unit changes.
- **Velocity is derived, not exported.** The exporter writes attitude and position; TacView
  derives ground-relative speed from the position samples. (The sim's air-relative velocity
  is available on `IEntity` if a future format needs it.)
- **Deterministic output.** The reference time is fixed by default, so the same seed yields
  a **byte-identical** file. Pass a real `DateTime` to anchor the replay to a wall-clock
  time instead.

## What guards it

`TacViewExporterTests` parses the exporter's output and checks the header, the per-kind
records, the `LeftArea`/`Destroyed` end-of-life handling, and the angle unwrapping. A
10k-tick full-battle export test (tagged `[Trait("Category", "Slow")]`) confirms that every
ended projectile gets a removal line and no platform does. The final confirmation — that
SAMs and bullets actually vanish in the 3D view — requires opening a `.acmi` in TacView.

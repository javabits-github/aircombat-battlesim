# Stack

## Runtime
- **.NET 10 (LTS)**, C# 14 — SDK 10.0.202
- **No Unity.** The simulation core is plain .NET so it compiles, runs and tests headless. A Unity or web frontend can consume `AirCombat.Core` later without touching the sim.

## Solution layout

| Project | Type | Role |
|---|---|---|
| `src/AirCombat.Core` | classlib | Headless battle simulation: flight physics, AI pilots, sensors, EW, squadrons, weapons, maps, weather, ground defenses |
| `src/AirCombat.Terminal` | console | Isometric ASCII renderer + keyboard command input + game loop |
| `tests/AirCombat.Core.Tests` | xunit | Unit + integration tests |

## Dependencies
- **AirCombat.Core: zero NuGet dependencies.** BCL only — `System.Text.Json` (maps, aircraft models), `System.Random` (determinism).
- **AirCombat.Terminal:** references Core only.
- **Tests:** xunit + Microsoft.NET.Test.Sdk.

## Key technical choices
- **Deterministic fixed-timestep simulation** (seeded RNG, 0.1 s ticks) → battles are replayable and unit-testable.
- **Data-driven definitions, no per-type classes.** `AircraftModel`, `MissileType`, `Map`, `Weather` are plain data; new types are added as data (or JSON files), not subclasses.
- **Honest sensing.** Pilots act only on their sensor picture (`Contacts` = own sensors + data-link shares). No god view.
- **Isometric ASCII rendering** — world (x, y, z) projected to a character grid, auto-fitted to the map size. No graphics dependencies.
- **No async, no game engine, no DI container** in the sim core. Keep it that way.

## Commands
```
dotnet build            # build everything
dotnet test             # run the test suite
dotnet run --project src/AirCombat.Terminal   # play (interactive)
```

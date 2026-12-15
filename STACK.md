# Stack

## Runtime
- **.NET 10 (LTS)**, C# 14 — SDK 10.0.202
- **No Unity, no game engine.** The simulation core is plain .NET so it compiles, runs and tests headless. Two frontends consume `AirCombat.Core` without touching the sim: a terminal app (isometric ASCII) and a Blazor WebAssembly web viewer (isometric SVG).

## Solution layout

| Project | Type | Role |
|---|---|---|
| `src/AirCombat.Core` | classlib | Headless battle simulation: flight physics, AI pilots, sensors, EW, squadrons, weapons, maps, weather, ground defenses, ships |
| `src/AirCombat.Frontend.Shared` | classlib | The shared front-end library (W1–W4): the tick loop, HUD math + frame, glyph font, input mapping, `WaveformSynth` + cue mapping + `CockpitMixer`, the audio endpoint choice, the 3D-view kit (`TerrainSampler`, `TerrainPalette`, `ChaseCamera`, `ViewFrame`/`ViewFrameBuilder`) — plain `net10.0`, both frontends build on it |
| `src/AirCombat.Terminal` | console | Isometric ASCII renderer + keyboard command input + game loop |
| `src/AirCombat.Web` | Blazor WASM | In-browser sim + isometric SVG map (diamond ground plane, altitude drop-lines) + HUD |
| `src/AirCombat.Windows` | WinExe | The Windows cockpit (W1–W4 + the endpoint follow-up): MonoGame window + HUD v1 + the 3D chase view, XInput gamepad + remap screen, NAudio WASAPI audio + the endpoint picker — runs on Windows, builds anywhere |
| `tools/AirCombat.MapGen` | console | Map generator: real SRTM elevation (OpenTopoData) or a local grid file → `data/maps/*.json` + elevation-shaded SVG preview |
| `tests/AirCombat.Core.Tests` | xunit | Unit + integration tests (incl. full-battle determinism/smoke) |
| `tests/AirCombat.Frontend.Shared.Tests` | xunit | The shared front-end library's contract tests (tick loop, HUD, font, input mapping, synth, mix, endpoint choice, the 3D-view kit) |
| `tests/AirCombat.Terminal.Tests` | xunit | Terminal renderer + game-loop tests |
| `tests/AirCombat.Web.Tests` | xunit | Web front-end C# logic (embedded data loading, projection, rendering rules, sim→frame bridge) |
| `tests/AirCombat.MapGen.Tests` | xunit | Map generator pure logic (CLI parsing, cell geometry, grid→JSON round-trip, elevation sources, preview) |
| `tests/browser` | Playwright (Node) | E5/J4: boots the **published** WASM viewer in headless Chromium — HUD frame advances, console clean. Opt-in, mirror-only in CI; not a .NET project |

## Dependencies
- **AirCombat.Core: zero NuGet dependencies.** BCL only — `System.Text.Json` (maps, aircraft models), `System.Random` (determinism).
- **AirCombat.Frontend.Shared: zero NuGet dependencies.** Plain `net10.0`, no platform types — the two-consumer library (W1–W4).
- **AirCombat.Terminal:** references Core only.
- **AirCombat.Web:** references Core + `AirCombat.Frontend.Shared` (the shared terrain sampler/palette — W4's switch-over) + `Microsoft.AspNetCore.Components.WebAssembly`. The `data/aircraft`, `data/missiles` and `data/maps` JSON ship as embedded resources — a browser has no filesystem.
- **AirCombat.Windows:** references Core + `AirCombat.Frontend.Shared` + `MonoGame.Framework.WindowsDX` (the window / HUD / XInput glue) + `NAudio` 2.4.0 (the WASAPI audio backend + render-endpoint enumeration — W3's endpoint-selection follow-up, decision #6). Front-end dependencies are allowed; the zero-NuGet rule is Core-only.
- **AirCombat.MapGen:** references Core only; no NuGet dependencies.
- **Tests:** xunit + Microsoft.NET.Test.Sdk.
- **Browser smoke (E5/J4):** `tests/browser` — Playwright (`@playwright/test` pinned,
  lockfile committed). CI-only/opt-in: not part of `AirCombat.slnx`, so the zero-NuGet /
  no-toolchain convention for the .NET build is untouched.

## Key technical choices
- **Deterministic fixed-timestep simulation** (seeded RNG, 0.1 s ticks) → battles are replayable and unit-testable.
- **Data-driven definitions, no per-type classes.** `AircraftModel`, `MissileType`, `MapFile`, `Weather` are plain data; new types are added as data (or JSON files), not subclasses.
- **Honest sensing.** Pilots act only on their sensor picture (`Contacts` = own sensors + data-link shares). No god view.
- **Isometric rendering** — world (x, y, z) projected to a character grid (terminal) or an SVG diamond ground plane with altitude drop-lines (web). No graphics dependencies in the sim core.
- **No async, no game engine, no DI container** in the sim core. Keep it that way; only the frontends may add dependencies.

The full rationale and the tick order / determinism contract are in [`docs/architecture.md`](docs/architecture.md).

## Commands
```
dotnet build            # build everything (AirCombat.slnx)
dotnet test             # run the full test suite
dotnet test --filter "Category!=Slow"   # quick loop: skip the full-battle tests (80k/10k-tick ones)
dotnet run --project src/AirCombat.Terminal                 # play (interactive)
dotnet run --project src/AirCombat.Terminal -- --non-interactive --ticks 20000   # headless battle + summary
dotnet run --project src/AirCombat.Web                      # web viewer (open the printed http://localhost:… URL)
dotnet run --project tools/AirCombat.MapGen -- --name "My Map" --lat 37.5 --lon 26.7   # generate a map (real SRTM elevation) + SVG preview
dotnet publish src/AirCombat.Web -c Release -o bundle && (cd tests/browser && npm ci && npx playwright install chromium && npm test)   # opt-in in-browser smoke (E5/J4)
```

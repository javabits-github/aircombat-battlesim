# AirCombat

A **headless, deterministic air-combat battle simulation** in plain .NET 10 (C# 14). The
simulation core has no game engine, no async, and no NuGet dependencies; a terminal app
renders the battle as an **isometric ASCII picture** and lets you command squadrons from
the keyboard.

Battles are **replayable** (seeded RNG, fixed 0.1 s timestep) and **unit-testable** — the
same core runs headless in CI, in the terminal, and (later) behind any other front-end.

The repository lives on Gitea and is mirrored to
[GitHub](https://github.com/javabits-github/aircombat-battlesim) (full history; see
[`docs/restore.md`](docs/restore.md) for the restore procedure).

## What it simulates

- **Flight physics** — an energy model: speed equilibrium, turn/energy bleed, stall, fuel
  burn, service ceiling, and terrain impact.
- **AI pilots** — a state machine (inbound → engage → attack → evade → reform, plus
  loiter / escort / RTB) that flies the squadron and fights, executing 24 named combat
  flight maneuvers (combat spread, break, scissors, yo-yos, immelmann, split S, lag
  displacement roll, and the rest) as data-driven timed profiles.
- **Honest sensing** — radar, IR and visual sensors plus a faction data link. Pilots act
  only on their own contact picture; there is no god view anywhere.
- **Electronic warfare** — RWR, missile approach warning, countermeasures (flares), and
  jamming that degrades enemy radar.
- **Weapons** — fully data-driven missiles (IR, semi-active radar, active radar, and
  ground SAMs are JSON files in `data/missiles/`) with a maneuvering-aware
  Kalman-guided seeker, guns, and swept proximity fuses. A new missile — even a new
  guidance category — is a JSON file, not code.
- **Ground defenses** — early-warning radars, SAM batteries, and mobile truck-mounted SAMs.
- **Ships, squadrons, terrain, weather** — surface ships, formation flying with orders and
  leader replacement, flat or heightmap terrain, and a weather model that can vary over the
  battle (gusting wind, building cloud, swinging visibility) — deterministic, a pure function
  of the sim clock.
- **Campaigns** — missions that remember: an ordered mission list plus the squadron state
  that persists across it under **hard attrition** (composition, fuel burn, stores, wounds,
  pilot skill carry as-is; destroyed airframes are lost for good; squadrons with no record
  field fresh). The campaign is a JSON file — a shareable, deterministically replayable
  record (K3).
- **After-action review** — the battle, reviewed: when a battle ends, the web viewer's
  after-action report shows the result, the losses per side, the per-weapon performance
  (shots, hits, kills, Pk, gate agreement), the kill timeline with every participant by
  name, and the full event stream with a type filter (K4).

## Quick start

Prerequisite: the [.NET 10 SDK](https://dotnet.microsoft.com/download).

**No install? Try it in a browser:** https://javabits-github.github.io/aircombat-battlesim/ —
the simulation runs entirely client-side (the same deterministic core, compiled to
WebAssembly).

```bash
git clone https://gitea.javabits.dedyn.io/javabits/aircombat-battlesim.git
cd aircombat-battlesim

dotnet build
dotnet run --project src/AirCombat.Terminal
```

That launches the interactive battle: an isometric map with your squadrons, the enemy,
ground defenses and ships, plus a squadron status panel and an event log (pilot radio
calls — "bandit bandit", "Maverick inbound", "contact at 6 o'clock" — are highlighted).

No SDK? Download a self-contained binary for your platform from the
[releases page](https://gitea.javabits.dedyn.io/javabits/aircombat-battlesim/releases) —
unpack it and run `./AirCombat.Terminal` (keep the `data/` folder beside the executable;
on Windows 10+ extract the `tar.gz` with `tar -xzf` or 7-Zip). Developers with the SDK
can also install the terminal as a .NET tool — `dotnet tool install -g AirCombat.Terminal`
puts the `aircombat` command on your PATH.

### Playing

You are a general: pick a squadron and issue a general order; the AI pilots execute it.

| Key | Action |
|---|---|
| `1`–`9` | Select a squadron |
| `e` | Engage (attack the nearest detected contact) |
| `m` | Move (to the area center) |
| `h` | Hold position |
| `r` | Return to base |
| `p` | Pause / resume |
| `+` / `-` | Speed up / slow down the sim |
| `q` | Quit |

### Command-line options

```
AirCombat.Terminal [--non-interactive] [--ticks <n>] [--seed <n>]
                   [--tacview <file>] [--record <file>] [--replay <file>]
                   [--map <file>] [--scenario <name>]
                   [--version]
```

| Option | Meaning |
|---|---|
| `--non-interactive` | Play the battle out headless and print a summary — the result, strengths, and the weapon summary (per-weapon performance, the missile shot log with launch range and outcome, the gun-fire aggregate, kills by launcher) (for CI / verification). |
| `--ticks <n>` | Cap on the number of ticks in non-interactive mode. |
| `--seed <n>` | The battle seed (determinism). Default `20261116`. |
| `--tacview <file>` | Export the battle to a [TacView](https://www.tacview.net/) ACMI file for 3D replay. |
| `--record <file>` | Record a replay file (the seed + scenario inputs + the per-tick player-input log + the outcome fingerprint) for the headless battle. |
| `--replay <file>` | Replay a recorded battle and verify it reproduced byte-for-byte (exit 0 verified / 1 mismatch). |
| `--map <file>` | Use a map file — a bare name (`ridge`) or a path. |
| `--scenario <name>` | `skirmish` (default), `modern`, `wwii`, or `coldwar`. |
| `--version` | Print the build version and exit. |

A quick headless battle with a summary:

```bash
dotnet run --project src/AirCombat.Terminal -- --non-interactive --ticks 20000
```

### Scenarios

- **`skirmish`** (default) — two squadrons per faction of the *Fencer* type (loaded from
  `data/aircraft/fencer.json`) in a 40×40 km WVR box, with ground defenses and ships.
- **`modern`** — twelve of the data-driven aircraft (loaded from `data/aircraft/*.json`)
  in a balanced Blue/Red split (the Fencer is the skirmish default and is not fielded here)
  in the 400×400 km BVR box, sized so the era's longest weapons (90–110 km launches,
  200 km radars) are representable. New types are added as JSON and fielded here with no
  per-type code.
- **`wwii`** — eight propeller fighters (P-51D, Spitfire, Corsair, Yak-9 vs Bf 109,
  Fw 190, Zero, Bf 110) in the 20×20 km WWII area. Pure air combat: guns-only,
  no radar, no data link, no countermeasures, no ground defenses or ships.
- **`coldwar`** — eight early jets (F-86F, F-4C, F-5E, F-104S vs MiG-15, MiG-21, Su-15,
  MiG-23) in the 60×60 km cold-war area, with the era's early missiles (AIM-9B, AIM-7B,
  AIM-4C, R-3, R-5) and the standard ground defenses and ships.

## Data files

- `data/aircraft/*.json` — thirty-seven aircraft models across four classes: the fictional
  Fencer plus eighteen modern airframes (F-35C/A, F-22, F-15EX, F-16, F/A-18F, Typhoon,
  Rafale, Gripen, Su-27, Su-35, Su-30SM, Su-34, MiG-29, MiG-31, MiG-35, J-20, J-10C), eight WWII
  props (P-51D, Spitfire, Corsair, Yak-9, Bf 109, Fw 190, Zero, Bf 110), eight cold-war
  jets (F-86F, F-4C, F-5E, F-104S, MiG-15, MiG-21, Su-15, MiG-23), and the two K1 support
  airframes — the E-3 Sentry (AWACS: the big radar + the faction data link) and the KC-135R
  Stratotanker (aerial refueling) — role-tagged and weaponless by design. Fighters name
  their default missiles (resolved against the missile catalog).
- `data/missiles/*.json` — thirty missile types (four generics — IR, SARH, ARH, SAM — +
  twenty-six named real-world weapons, incl. the cold-war AIM-9B, AIM-7B, AIM-4C, R-3, R-5
  and the C5 named ARM family AGM-88C/AGM-88E/Kh-31P + the CBU-87/Mk-82 bombs): name, Fox
  number, radar-vs-IR guidance, and tuning. A new missile is a new file here.
- `data/maps/*.json` — nine maps (flat + heightmap) with bases and a WGS84 origin.

How to add a new aircraft, missile, or map is in
[`docs/adding-content.md`](docs/adding-content.md).

## Architecture

| Project | Type | Role |
|---|---|---|
| `src/AirCombat.Core` | classlib | The simulation: flight physics, AI pilots, sensors, EW, squadrons, weapons, ground defenses, ships, maps, weather. **Zero NuGet dependencies.** |
| `src/AirCombat.Terminal` | console | Isometric ASCII renderer + keyboard commands + game loop. References Core only. |
| `src/AirCombat.Web` | Blazor WASM | In-browser sim + isometric SVG map + HUD + scenario editor (K2). References Core; the `data/` JSON ships as embedded resources. |
| `tools/AirCombat.MapGen` | console | Map generator: real SRTM elevation (OpenTopoData) or a local grid → `data/maps/*.json` + SVG preview. |
| `tests/AirCombat.Core.Tests` | xunit | Unit + integration tests (341, incl. the full-battle determinism canaries). |
| `tests/AirCombat.Terminal.Tests` | xunit | CLI parsing, renderer projection, frame-fitting, command-handling, frame-formatting, the game loop + summary/CSV writers, and the console screen/input (99). |
| `tests/AirCombat.Web.Tests` | xunit | Web front-end C# logic (embedded data, projection, rendering rules, sim→frame bridge, the SVG shapes + zoom/pan view) (68). |
| `tests/AirCombat.MapGen.Tests` | xunit | Map generator pure logic (CLI, cell geometry, grid→JSON, elevation sources + the OpenTopoData retry, preview) (37). |

The full architecture — the tick order, the data-driven design, honest sensing, the
unified entity model, and the determinism contract — is in
[`docs/architecture.md`](docs/architecture.md). Key design choices (see
[`STACK.md`](STACK.md) for the full stack):

- **Deterministic fixed-timestep simulation** — seeded RNG and 0.1 s ticks make battles
  replayable and unit-testable.
- **Data-driven, no per-type classes** — `AircraftModel`, `MissileType`, `Map` and
  `Weather` are plain data; new types are added as data or JSON, not subclasses. Missiles
  are self-describing (their own Fox number and radar-vs-IR flag) and live in a
  `MissileCatalog` the battle holds; each airframe names its default missiles in its JSON,
  so the twelve modern types fight with distinct, realistic loads.
- **Honest sensing** — pilots act only on their sensor picture (own sensors + data-link
  shares). No god view.
- **Unified entity model** — every dynamic object (aircraft, missiles, ground units,
  ships, bullets) implements `IEntity`, giving one combined view for the HUD, the TacView
  exporter and any future front-end.
- **No async, no game engine, no DI container** in the sim core.

## Testing

```bash
dotnet test
```

The suite (1182 tests) covers the flight model (including the roll channel), sensors +
data link + EW, weapons (all three AAM guidance types), the Kalman seeker,
pilot/squadron/ground AI, the combat-maneuver library, the radio phrase system (including
the Fox launch and Guns calls), per-airframe weapons, JSON loading, terrain, the unified
entity model, the TacView exporter, and full-battle determinism — plus the terminal's CLI
parsing, isometric projection, frame fitting, command handling, frame formatting, game loop,
and console screen/input, the web front-end's data loading, projection, sim→frame bridge, SVG
shapes, and zoom/pan view, and the map generator's OpenTopoData retry. The full-battle
canaries (the 80k/10k-tick ones) and the validation matrix are tagged `[Trait("Category",
"Slow")]`; `dotnet test --filter "Category!=Slow"` skips them for a fast iteration loop.
CI (`.github/workflows/ci.yml`) is three tiers: `fast` and `canaries` — the Slow tests plus
the deterministic 20-seed validation subset — on every push to `main` and on PRs, and
`full` (the 100-seed matrix + mutation checks) nightly and before a release. The published
viewer is also executed in a browser on the mirror (`tests/browser`, J4/E5 — opt-in
locally; see its README).

## Documentation

- [`docs/status.md`](docs/status.md) — **the current-state one-pager** (start here): the
  model as it is now — the missile model, sensing/EW/weather/damage, the validation
  posture and the known gap, the tuning knobs, the open decisions.
- [`docs/architecture.md`](docs/architecture.md) — the canonical architecture: the
  headless-core + swappable-front-ends split, the tick order, the data-driven design,
  honest sensing, the unified entity model, and the determinism contract.
- [`docs/adding-content.md`](docs/adding-content.md) — how to add an aircraft, missile,
  or map (the JSON schemas, the map tool, and what tests guard each).
- [`docs/tacview.md`](docs/tacview.md) — the TacView ACMI export and its non-obvious
  semantics (`LeftArea` vs `Destroyed`, angle unwrapping).
- [`docs/validation.md`](docs/validation.md) — the canonical engagements, the validation
  matrix, and the measured bands (the live reference).
- [`docs/validation-history.md`](docs/validation-history.md) — the chronicles moved out
  of validation.md: what each T4.x unit changed, the band re-derivations, the dated
  measured snapshots.
- [`docs/realism-roadmap.md`](docs/realism-roadmap.md) — the tier plans (T1–T4 done).
- [`docs/review-2026-12-03.md`](docs/review-2026-12-03.md) — the T1–T3 whole-project
  review (findings, evidence, and realism recommendations).
- [`docs/review-2026-12-10.md`](docs/review-2026-12-10.md) — the current whole-project
  review (post-Track-C: the red Pk gate, the data calibration, adoption).
- [`docs/review-2026-12-10-plan.md`](docs/review-2026-12-10-plan.md) — **the live work
  plan**: Tracks E–K, decision points, execution order (absorbs C3/D1/D2).
- [`docs/review-followup-plan.md`](docs/review-followup-plan.md) — the completed
  2026-12-09 plan (Tracks A–C, all units done).
- [`docs/restore.md`](docs/restore.md) — the off-site mirror (GitHub) and the restore
  procedure: sync, drill, and the four restore scenarios.
- [`AGENTS.md`](AGENTS.md) — the contributor guide (commands, conventions, gotchas).
- [`GLOSSARY.md`](GLOSSARY.md) — the acronyms and terms as used in this codebase.
- [`TODO.md`](TODO.md) — the current task breakdown and review findings.
- [`CHANGELOG.md`](CHANGELOG.md) — the completed-work log (moved out of `TODO.md`).
- [`CONTRIBUTING.md`](CONTRIBUTING.md) — how to contribute (definition of done, golden discipline).

## Repository layout

```
.
├── AirCombat.slnx
├── AGENTS.md            # contributor guide (commands, conventions, gotchas)
├── STACK.md             # the full stack and key technical choices
├── GLOSSARY.md          # acronyms and terms as used in this codebase
├── TODO.md             # current task breakdown and review findings
├── CHANGELOG.md         # completed-work log (moved out of TODO.md)
├── LICENSE              # Apache-2.0
├── CONTRIBUTING.md      # how to contribute (definition of done, golden discipline)
├── docs/
│   ├── architecture.md  # the canonical architecture (tick order, data-driven, determinism)
│   ├── adding-content.md# how to add an aircraft / missile / map
│   ├── tacview.md       # the TacView ACMI export
│   ├── validation.md    # the canonical engagements and validation bands (live reference)
│   ├── validation-history.md # the chronicles moved out of validation.md
│   ├── realism-roadmap.md # the tier plans (T1-T4 done)
│   ├── review-2026-12-03.md # the fresh review findings and recommendations
│   └── review-followup-plan.md # the post-review implementation plan (tracks A-D)
├── data/
│   ├── aircraft/        # 37 aircraft model JSON files (modern + WWII + cold war + K1 support)
│   ├── missiles/        # 30 missile type JSON files
│   └── maps/            # 9 map JSON files (flat + heightmap)
├── src/
│   ├── AirCombat.Core/  # the simulation (zero NuGet deps)
│   │   ├── AI/          # Pilot (AI state machine), Maneuvers (combat-maneuver library), Radio
│   │   ├── Aircraft/    # Aircraft, AircraftModel, Loadout, JSON loader
│   │   ├── EW/          # ElectronicWarfareSuite (RWR, MAW, countermeasures, jammer)
│   │   ├── Entities/    # IEntity (the unified entity model)
│   │   ├── Geo/         # GeoTransform (local meters ↔ WGS84)
│   │   ├── Ground/      # GroundUnit, GroundRadar, SamSite, GroundVehicle
│   │   ├── Sensors/     # SensorSystem, DataLink, KalmanTrack
│   │   ├── Squadron/    # Squadron, SquadronOrder
│   │   ├── TacView/     # TacViewExporter (ACMI)
│   │   ├── Vectors/     # Vec3, MathUtil
│   │   ├── Weapons/     # WeaponsSystem, Missile, MissileTypeLoader, Bullet
│   │   └── …            # BattleSimulation, FlightModel, Scenario, MapLoader, …
│   ├── AirCombat.Terminal/  # isometric ASCII renderer + game loop
│   │   ├── Cli.cs       # command-line parsing
│   │   ├── CommandHandler.cs  # keyboard input → squadron orders
│   │   ├── IsoRenderer.cs     # the isometric projection + frame
│   │   ├── FrameFitter.cs     # frame width/height fitting
│   │   ├── Screen.cs          # the IScreen/IInput console seam
│   │   └── Program.cs   # the game loop
│   └── AirCombat.Web/   # Blazor WASM viewer (in-browser sim + SVG map + HUD + scenario editor)
├── tools/
│   └── AirCombat.MapGen/  # map generator (real SRTM elevation → data/maps + SVG preview)
└── tests/
    ├── AirCombat.Core.Tests/
    ├── AirCombat.Terminal.Tests/
    ├── AirCombat.Web.Tests/
    └── AirCombat.MapGen.Tests/
```

See [`AGENTS.md`](AGENTS.md) for the contributor guide, [`docs/`](docs/) for the
architecture and how-to docs, and [`TODO.md`](TODO.md) for the current task breakdown.

Licensed under the **Apache License 2.0** — see [`LICENSE`](LICENSE).

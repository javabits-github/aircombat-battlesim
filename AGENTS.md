# AGENTS.md

AirCombat is a **headless air-combat battle simulation** in plain .NET 10 (C# 14). A
terminal app renders it as an isometric ASCII picture; the core is a deterministic,
data-driven simulation with no game engine, no async, and no NuGet dependencies.

See `STACK.md` for the full stack, `TODO.md` for the current task breakdown, and `CHANGELOG.md` for the completed-work log.

## Commands

```
dotnet build            # build the whole solution (AirCombat.slnx)
dotnet test             # run the xunit suite (tests/AirCombat.Core.Tests)
dotnet test --filter "Category!=Slow"   # quick run: skip the full-battle tests (the 80k/10k-tick ones)
AIRCOMBAT_MATRIX_SEEDS=20 dotnet test --filter "Category=Slow&Category!=Nightly"   # what CI's PR gate runs (canaries + 20-seed matrix subset)
dotnet run --project src/AirCombat.Terminal                 # play (interactive)
dotnet run --project src/AirCombat.Terminal -- --non-interactive --ticks 20000   # headless battle + summary
dotnet run --project src/AirCombat.Terminal -- --non-interactive --record battle.acrep  # record a replay file
dotnet run --project src/AirCombat.Terminal -- --replay battle.acrep                     # replay + verify byte-identity
dotnet run --project src/AirCombat.Web                      # web viewer (Blazor WASM; open the printed http://localhost:… URL)
dotnet run --project src/AirCombat.Windows                  # Windows cockpit (MonoGame; runs on a Windows host only — builds anywhere, see W1)
dotnet build src/AirCombat.iOS/AirCombat.iOS.csproj -t:Run  # iOS cockpit (Mac only — needs the `ios` workload; the simulator runs unsigned, a device needs CodesignKey + ProvisioningProfile; outside AirCombat.slnx, see M2+M3)
dotnet publish src/AirCombat.Web -c Release -o bundle && (cd tests/browser && npm ci && npx playwright install chromium && npm test)   # E5 in-browser smoke (opt-in; see tests/browser/README.md)
https://javabits-github.github.io/aircombat-battlesim/      # the deployed viewer (E2: GitHub Pages, via .github/workflows/pages.yml)
dotnet run --project tools/AirCombat.MapGen -- --name "My Map" --lat 37.5 --lon 26.7   # generate a map (real SRTM elevation) + SVG preview
dotnet run --project tools/AirCombat.ManeuverDemo [-- --airframe f16]                   # the maneuver gallery: all 25 cataloged BFM maneuvers, one airframe (console gallery + ACMI export; the six element tactics fly as two ships — a wingman joins)
dotnet pack src/AirCombat.Terminal -c Release               # the dotnet tool package (E1; command: `aircombat`)
scripts/publish-release.sh                                  # the E1 release artifacts (binaries + tool + checksums + acceptance battle)
GITEA_TOKEN=<pat> scripts/create-release.sh v0.1.0          # cut the release page on the host (E1; the tag workflow does it when GITEA_TOKEN is set)
scripts/mirror.sh                                           # push main + tags to the GitHub mirror (E3)
scripts/restore-drill.sh                                    # verify the mirror can stand in for the origin (E3)
```

The full-battle tests — the 80k-tick `BattleSmokeTests` canaries, the 10k-tick `TacViewExporterTests` projectile test, the `SeadBattleTests` canary, the scale benchmark, the T3.5 validation-matrix canaries (`OutcomeDistributionTests`: the four canonical matchups at the cadence's seed count), and the T4.1(f/e) mutation checks (`MutationCheckTests`: one canonical matchup (F16vMig29) × 100 seeds against two deliberately degraded missile catalogs — a zeroed motor and a halved motor) — are tagged `[Trait("Category", "Slow")]`. The two mutation checks also carry `Category=Nightly` (J5), as does the FL350-450 BVR measurement leg (`HighAltitudeBvrTests`: the F-16 vs MiG-29 matchup at 11,000/13,000 m deployment — a structure-asserting measurement, not a canonical-matrix leg; no bands/pins). Also Slow: the two C8 web-bundle smoke tests (`WebBundleSmokeTests` — publish integrity + dev-server serving of the web front-end; ~10 s, no battle ticks). E5/J4 closed C8's residual (nothing *executes* the WASM in CI): `tests/browser`'s Playwright smoke boots the published bundle in headless Chromium — HUD frame advances, console clean. It is a Node project, not a .NET one (`dotnet test` never touches it), and runs mirror-only in CI; opt-in locally per its README.

CI is three tiers (J5): the `fast` job (`--filter "Category!=Slow"`, ~1 min) and the `canaries` job (`Category=Slow&Category!=Nightly` + `AIRCOMBAT_MATRIX_SEEDS=20` — the deterministic 20-seed PR subset of the validation matrix) on every push/PR; the `full` job (no filter — the 100-seed baseline and the mutation checks) nightly at 03:17 UTC and on `workflow_dispatch`, which is also the epoch boundary's close-out run and the pre-release gate in `release.yml`. `AIRCOMBAT_MATRIX_SEEDS` selects the matrix cadence (unset = 100); the pins for both live in `MatrixPins`. Two more legs (J4): `golden-windows` runs the cross-platform determinism check on Windows on **both hosts** (the origin's self-hosted runner registers as `windows-latest`; the job uses the runner's pre-installed .NET 10 SDK, pinned by a job-local `global.json` — `setup-dotnet` is only a fallback, and its `DOTNET_INSTALL_DIR` covers the origin's unwritable default install root), and `.github/workflows/browser.yml` runs the E5 in-browser smoke — mirror-only (the Chromium deps are a Linux concern).

The repo lives on Gitea (`origin`), mirrored to GitHub (`github` remote — `scripts/mirror.sh`
pushes `main` + tags; the restore procedure is `docs/restore.md`); CI (`.github/workflows/ci.yml`)
runs the fast suite + the canaries and the 20-seed matrix subset on every push to `main`
and on PRs, and the full 100-seed baseline nightly; `golden-windows` runs on both hosts
and the browser smoke (`browser.yml`, E5) is mirror-only (J4). `dotnet build` is the
source of truth for "does it compile".

## Solution layout

| Project | Role |
|---|---|
| `src/AirCombat.Core` | The simulation: flight physics, AI pilots, sensors, EW, squadrons, weapons, ground defenses, ships, maps, weather. **Zero NuGet deps.** |
| `src/AirCombat.Frontend.Shared` | The shared frontend library (W1–W6 — the two-consumer rule, `frontend-shared-core.md`): `TickLoop` (the canonical tick accumulator), `HudMath` + `HudModel`/`HudFrame` (the HUD v1 frame builder — a pure observer; the frame stays SI, `HudUnits` converts to feet/knots at the display boundary — the US/NATO convention), `GlyphFont` (the procedural 5×7 HUD face), `InputMapper` + `BindingProfile`/`AxisFilter`/`ControlSlot` (the source-agnostic input mapping — `ManualInput` + command edges per frame, the XInput default preset, strict JSON round-trip), `TiltSource` (the aircraft-frame attitude → raw stick slots — the iOS tilt source, M2; `Calibrate` neutral pose, clamped full-scale angle, non-finite reads neutral; the shaping stays in the mapper), `WaveformSynth` + `CockpitCues`/`CockpitCueMapper` + `CockpitMixer` (the synthesis + the canonical event→cue mapping + the mix DSP), `AudioEndpointSettings` (the audio output choice + the saved→default fallback rule + the W5 TV-fallback step), the 3D-view kit — `TerrainSampler` + `TerrainPalette` (the web viewer's terrain math, lifted byte-identical), `ChaseCamera` (smooth-follow + clamp; `ForwardFrom` is the single source for "where the nose points"), `JetAttitude`/`JetBasis` (the jet's attitude basis — one derivation both views ride, W6), `CockpitCamera`/`CockpitPose` (the rigid first-person attachment — the eye rides the jet's basis, W6), `ViewFrame`/`ViewFrameBuilder` (the honest 3D picture with sub-tick interpolation), the second-screen kit — `TvLayout` (the split's planning rule: HUD on the primary, 3D on the largest non-primary display) + `TvMode` (the state machine: re-plan on a topology change, auto-off with a notice when the TV goes away). Plain `net10.0`, no platform types; both frontends build on it. |
| `src/AirCombat.Terminal` | Isometric ASCII renderer + keyboard commands + game loop. References Core only. |
| `src/AirCombat.Web` | Blazor WebAssembly front-end: runs the sim **in the browser** and renders an isometric SVG map (diamond ground plane, altitude drop-lines) + HUD; K2 adds the scenario editor (drag units, loadouts/waypoints, export the `Scenario` JSON via Core's `ScenarioLoader`). References Core + Frontend.Shared (the shared terrain sampler/palette — W4's switch-over); the data JSON ships as embedded resources. Deployed to GitHub Pages by `.github/workflows/pages.yml` (E2). |
| `src/AirCombat.Windows` | The Windows cockpit (W1–W6 + the endpoint follow-up + the cockpit-realism tracks A/B): MonoGame (WindowsDX) app — menu (seed + full-roster airframe pickers), take-controls on one jet over the M1 seam, the XInput gamepad as the primary input (the shared `InputMapper`; the keyboard mapping is the fallback), the controls remap screen (editable binding profile, per-user JSON), gamepad haptics, the NAudio WASAPI audio bridge + the audio endpoint picker (`audio.json`, decision #6), HUD v1 renderer, the 3D chase view (`View3D` — W4 + Track B: `BasicEffect` lighting — one sun + ambient over normal-carrying vertex colors — 4× MSAA, camera-anchored vertex-color fog, gradient sky dome + sun disk, water/snow terrain character; no content builds; procedural jet + terrain patch + contact darts + tracer/missile streaks; V/DPadLeft toggle, the HUD stays the default view), the first-person cockpit view (W6 — F/Select toggles chase ↔ cockpit; the procedural interior — panel + MFDs + combing glass, canopy bow + rails, consoles, stick/throttle — placed by the jet's world matrix; the TV picture is switchable too), and the TV second screen (W5 — decision #5: M/DPadRight toggles TV mode, a borderless window spanning desktop+TV — the HUD in the desktop region via the batch transform, the 3D view in the TV region via the device viewport; `MonitorSource` enumerates displays, the audio chain follows the picture to the TV). WinExe `net10.0-windows` with `EnableWindowsTargeting` + `UseWindowsForms` (builds on any host; runs on Windows); references Core + Frontend.Shared + MonoGame + NAudio; no MGCB content builds — the data JSON ships beside the exe. |
| `src/AirCombat.iOS` | The iOS cockpit (M2+M3 — `docs/ios-cockpit-takeover.md`): landscape UIKit app (`net10.0-ios`) — menu (seed + full-roster airframe pickers), the Modern roster battle over venice-lagoon, the canonical `TickLoop` + HUD v1 (the Windows renderer's 1600×900 layout mirrored in CoreGraphics — same palette/constants/`GlyphFont`/`HudFrame`), take/release controls over the M1 seam, pause, battle-over overlay. M3 adds the flight controls: CoreMotion tilt (a gravity decomposition — the attitude's roll/pitch are fixed to the device's portrait axes and invert in landscape, so `MotionInput` decomposes `CMDeviceMotion.Gravity` against a calibrated-neutral screen-up axis; bank/pitch hold for any grip orientation), the CAL neutral-pose tap, the on-screen stick fallback (the simulator's source — CoreMotion has no simulator support), and the weapon touch row (AB toggle + gun hold through the mapper's sample; Fox 1/2/3 + cycle + CM presses straight onto `Pilot.QueueCommand`) — all through the M1 seam, input-logged and replayable; the pump rides the Windows pattern line for line. Data JSON ships as BundleResources (37 airframes + 30 missiles + 9 maps, discovered via `NSBundle`). **Outside `AirCombat.slnx`** (Linux CI can't build `net10.0-ios`): its own `src/AirCombat.iOS/AirCombat.iOS.slnx`, built on a Mac (simulator unsigned; device needs CodesignKey/ProvisioningProfile). Thin assembly (UIKit/CoreGraphics/CoreAnimation/CoreMotion bridges only; `MotionInput` + `IosBindings` stay iOS-local — the shared `TiltSource`/`AxisFilter`/`InputMapper` are consumed as-is). Scene-based life cycle (TN3187 — an iOS 27 SDK build requirement): `SceneDelegate` owns the window via the `SceneManifest.plist` partial manifest merged into the generated Info.plist; the `AppDelegate` is the bootstrap only. Simulator-verified 2026-12-31 (SDK 27.3); trimming off (`MtouchLink=None` — ILLink vs Core's reflection-based JSON). M3 compile-verified on the Linux probe (0 warnings / 0 errors); the simulator run + the device's tilt tuning remain. |
| `tests/AirCombat.Core.Tests` | xunit tests: `GeoTransform`, the `IEntity` model per kind, and full-battle determinism/smoke. |
| `tests/AirCombat.Terminal.Tests` | xunit tests for the terminal front-end (projection, frame structure, command handling, frame fitting, CLI). |
| `tests/AirCombat.Web.Tests` | xunit tests for the web front-end's C# logic (embedded data loading, projection, rendering rules, sim→frame bridge, determinism) + the C8 published-bundle smoke tests (publish integrity, dev-server serving). |
| `tests/AirCombat.Frontend.Shared.Tests` | xunit tests for the shared frontend library (W1–W3): the tick-loop accumulator contract, the HUD geometry, the frame builder's readings, the glyph font's shape + vocabulary, the input mapper's contract (slots, shaping, edges, the binding profile's JSON), the synth + the mix DSP, the audio endpoint choice's JSON + resolve rule. |
| `tests/AirCombat.MapGen.Tests` | xunit tests for the map generator's pure logic (CLI parsing, cell geometry, grid→JSON round-trip, elevation sources, preview). |
| `tests/browser` | Node/Playwright smoke (E5/J4, opt-in): boots the **published** WASM viewer in headless Chromium — HUD frame advances, console clean. Not a .NET project; `dotnet test` never touches it. Runs mirror-only in CI. |
| `tools/AirCombat.MapGen` | Console tool: generate a `data/maps/*.json` map (real SRTM elevation via OpenTopoData, or a local grid file) + an elevation-shaded SVG preview. References Core; no NuGet deps. |
| `tools/AirCombat.ManeuverDemo` | Console tool: the maneuver gallery — a pure BFM harness flying one airframe through all 25 cataloged `ManeuverKind` maneuvers (`BfmController.Commands` → `FlightModel.Step`; no AI/sensors/weapons, the pilot's G-cap shaper bypassed): console gallery (commands, deltas, classified exits, commanded-vs-flown climb) + TacView `.acmi` export. The six element tactics fly as two ships: a wingman joins in formation (trail or echelon per the tactic) and each jet flies its own element side's law against the same reference bandit until both have exited (`ManeuverCatalog.Wingman` + `ManeuverFlight.RunElement`; the leader's trajectory is the solo one — the wingman changes no law's inputs). The entry design is measured work: references sit off the aspect's sign branches (the branch-cut chatter) with cut geometry per family, and the part-power scissors enters energy-rich (the 0.6·MaxSpeed turn-unlock gate). References Core; no NuGet deps. |
| `data/aircraft/` | 37 aircraft model JSON files across four classes: the Fencer + 18 modern (F-35C/A, F-22, F-15EX, F-16, F/A-18F, Typhoon, Rafale, Gripen, Su-27, Su-35, Su-30SM, Su-34, MiG-29, MiG-31, MiG-35, J-20, J-10C), 8 WWII props (P-51D, Spitfire, Corsair, Yak-9, Bf 109, Fw 190, Zero, Bf 110), 8 cold-war jets (F-86F, F-4C, F-5E, F-104S, MiG-15, MiG-21, Su-15, MiG-23), + the 2 K1 support airframes (E-3 Sentry AWACS, KC-135R Stratotanker tanker — role-tagged, weaponless). Fighters name their default missiles. |
| `data/missiles/` | 30 missile type JSON files (four generics — IR, SARH, ARH, SAM — + twenty-six named real-world weapons, incl. the cold-war AIM-9B/AIM-7B/AIM-4C/R-3/R-5, the C5 named ARM family AGM-88C/AGM-88E/Kh-31P + the CBU-87/Mk-82 bombs, `isBomb`-flagged, and the I2 AGM-84D anti-ship missile, `isAntiShip`-flagged). A new missile is a new file here. |

## Core architecture

The full architecture (tick order, data-driven design, honest sensing, the unified entity
model, the determinism contract, and the front-end contract) is in
[`docs/architecture.md`](docs/architecture.md); the summary below is the quick reference.

- **`BattleSimulation`** is the authoritative state + fixed-timestep loop (0.1 s ticks,
  seeded RNG → deterministic). Tick order matters: air sensors → ground sensors → data
  link → EW → ground AI/movement → ships → pilots → physics → refueling (K1) → weapons
  (missiles + bullets).
- **Data-driven, no per-type classes.** `AircraftModel`, `MissileType`, `MapFile`,
  `Weather` are plain data. New aircraft/weapons/maps are added as data or JSON, not
  subclasses. `Aircraft` is runtime state; `AircraftModel` is the static definition.
  Combat maneuvers are the same: `ManeuverKind` + metadata in `Maneuvers`, the commands
  from the closed-loop `BfmController` — not per-maneuver classes. Missiles are
  self-describing (their own Fox number + radar-vs-IR flag) and
  live in a `MissileCatalog` held by the battle (`BattleSimulation.MissileCatalog`,
  defaulting to the four built-ins); airframes *name* their missiles in JSON, resolved
  against the catalog at load time.
- **Honest sensing.** Pilots act only on `Aircraft.Contacts` (own sensors + data-link
  shares). RWR uses `OwnContacts`. No god view anywhere.
- **Unified entity model.** Every dynamic object — aircraft, missiles, ground units
  (stations + vehicles), ships, bullets — implements `IEntity`
  (`src/AirCombat.Core/Entities/IEntity.cs`): id, name, faction, kind, position,
  velocity, roll/pitch/yaw/heading, airspeed, g, angle of attack, fuel, radar state,
  integrity, alive, and `ToGeo`. `BattleSimulation.AllEntities` is the combined view;
  `GeoTransform` (on `BattleArea`) converts local meters ↔ WGS84.

## Conventions & gotchas

- **Namespaces** (renamed to avoid type/namespace collisions): `AirCombat.Core.Air`
  (aircraft), `AirCombat.Core.Squadrons` (squadron), `AirCombat.Core.Vectors` (math).
  `Faction` lives in `AirCombat.Core.Air`.
- **`init`/`required` properties are assigned *after* the constructor body runs.** Never
  read an `init` property inside a constructor — set the dependent value in the object
  initializer instead (this bit us with `Aircraft.Fuel` and `GroundUnit.Fuel`).
- **Heading convention:** 0 = north (+Y), increasing clockwise. `Vec3.FromHeading` /
  `Vec3.HeadingOf` implement it. X = east, Y = north, Z = up. **The nose vector is
  `(sin h·cos p, cos h·cos p, sin p)`** — the horizontal part rides `FromHeading` (the XY
  plane), the vertical part is `sin(pitch)`; `Aircraft.Velocity` (`FromHeading(heading) *
  speed + (0, 0, climb)`) is the ground truth it must match. W4's 3D view shipped a copy with
  Y and Z swapped (level north pointed the nose straight up) — the shared `ChaseCamera.
  ForwardFrom` / `JetAttitude` now own the single source (W6 fixed it; the frontend tests pin
  it). Roll: + = right wing down (`Bank + RollAttitude`).
- **Roll is two things:** `Aircraft.Bank` is the coordinated-turn bank; `RollAttitude`
  is a separate roll axis integrated from `Pilot.RollCommand` (used by the roll-based
  combat maneuvers). `IEntity.Roll` is `WrapAngle(Bank + RollAttitude)`. The flight
  model self-rights `RollAttitude` when the pilot stops rolling, and scales climb
  authority by `cos(RollAttitude)` (inverted flight flips the climb command).
- Keep the sim core synchronous and dependency-free. The terminal and any future
  frontend are the only things that may add dependencies.
- **Warnings are errors.** `Directory.Build.props` sets `TreatWarningsAsErrors`
  repo-wide — a new warning fails `dotnet build`. Fix it or suppress it consciously
  (a documented `#pragma`); never widen the setting. `.editorconfig` matches the
  existing style (file-scoped namespaces, 4-space C#, no trailing whitespace) and is
  IDE-level only — the mechanical bar is the build.

## Where things live

- Flight physics: `FlightModel.cs` (energy model, sustained/instantaneous turn, excess-power climb, roll channel, stall, fuel, terrain).
- AI: `AI/Pilot.cs` (tactics state machine — the orchestrator: Inbound/Engage/Attack/Evade/Reform/Loiter/Escort/Rtb), its collaborators (the `PilotRadio` pattern — internal sealed class with a back-reference): `AI/PilotPhysiology.cs` (G-LOC, SA, reaction gate), `AI/PilotWeaponEmployment.cs` (launch envelope, missile choice, cooldowns, SEAD), `AI/PilotEvasion.cs` (missile evade, head-on defense), `AI/PilotRadio.cs` (radio calls); `AI/Maneuvers.cs` (maneuver metadata — durations are safety caps), `AI/BfmState.cs` + `AI/BfmController.cs` (closed-loop BFM: laws, triggers, exits).
- Manual flight (M1): `AI/ManualInput.cs` (`ManualInput` — the player's flight commands per manual jet; `ManualCommandKind` — the gun / Fox 1-3 / cycle / countermeasures commands), `ManualInputLog.cs` (`InputLogEntry` / `ManualFlightRecord` / `ManualCommandRecord` / `OrderInputRecord` — the per-tick player-input log). The seam: `Pilot.Manual` non-null bypasses the AI state machine *and* its collaborators (the manual path rides the same command channels + the same honest weapon gates); `BattleSimulation.InputLog` records every player-intent channel per tick and `ApplyInputs` re-applies it; the `.acrep` replay format is 2 (the log rides along; format-1 files fail loudly). The front-end tracks (Windows W0 / iOS) build on this seam.
- Sensors/EW: `Sensors/` (air), `GroundSensorSystem.cs` (ground), `EW/ElectronicWarfareSuite.cs`.
- Weapons: `Weapons/` — `WeaponsSystem` is the coordinator (the public surface); its
  collaborators are `MissileEmployment`, `MissileGuidance`, `Guns`, `Bombs`,
  `AntiRadiation`, `Lethality`, `ShotRecorder`, `MissileTargets`, `WeaponsGeometry`
  (J1). `MissileKinematics` is the missile-model facade (J2) over `MissileAero` (energy/
  drag), `MissileEnvelope` (the launch gate + memo) and `MissileIntercept` (the gate's
  two-body check). Plus `Missile` + `MissileType`/`MissileCatalog`, `MissileTypeLoader`,
  `Bullet`.
- Ground/naval: `Ground/` (`GroundUnit`, `GroundRadar`, `SamSite`, `GroundVehicle`), `Ship.cs`.
- Setup: `Scenario.cs` (`Scenario.Build` — the optional `Campaign` overlay is K3's attrition persistence — `Scenarios.Skirmish`/`ModernBattle`/`WWII`/`ColdWar`), `BattleArea.cs`, `MapLoader.cs`.
- Campaign (K3): `Campaign.cs` (`Campaign` / `CampaignSquadron` / `CampaignAircraft` / `CampaignMission` + `Capture` — hard attrition: state, losses, and fuel across missions; the record's presence is the switch, an empty survivor list stays wiped), `CampaignLoader.cs` (the JSON format in the `ScenarioLoader` family's style — LoadJson / Resolve / ToJson; missions by factory identity, state written explicitly), `CampaignRunner.cs` (the headless mission loop — deterministic replay: the same file + rosters rebuild the same trajectory). The campaign file is decision 8's shareable artifact.
- After-action review (K4): `AarReport.cs` (`AarReport` / `AarKill` — a pure observer over a battle: the headline, the outcome measurement (reuses the validation harness's `EngagementOutcome` — the shot records, never the display-only event strings), the kill timeline with its participants resolved to names, the event snapshot; the one sim addition is the inert `BattleSimulation.Seed`). The web viewer's review panel is the surface: `BattleRunner.BuildAar` (the seam) + `FormatEvent` (the shared log line) + the overlay (result, losses, weapons table, kill timeline, filtered event stream). View-only — the ACMI export carries the raw record.
- Central tuning registry: `Tuning.cs` (B3 — the review-named scattered constants moved **same-valued**: `Ew.MawDetectionRange` (the MAW band, TODO N4's constant half), `Gate.*` (the no-escape gate's quantization bands / integration steps / scan resolution), `Pilot.PostLaunchCrankDuration`. A *move*, never a *change* — editing a value is a deliberate model change (validation matrix + golden re-pin); `TuningRegistryTests` pins the values).
- Map generation: `tools/AirCombat.MapGen/` (`MapGenCli` options, `MapGeometry` cell math, `ElevationSource` OpenTopoData/file, `MapGenerator` grid→JSON, `PreviewRenderer` SVG).
- Maneuver gallery: `tools/AirCombat.ManeuverDemo/` (`ManeuverCatalog` — the per-kind entry design: speed/placement/cut geometry/side/defense, the measured findings documented in place, + `Wingman(kind)` — the element tactics' wingman placement/role; `ManeuverFlight` — the harness loop (the `Pilot.StepManeuver` ordering mirrored exactly) + `RunElement` (the two-ship element flight: both jets in lockstep on complementary sides against the same reference, each on its own exit, the early-exit jet flying a neutral tail to the segment's end) + the exit classifier + the samples; `AcmiWriter` — the self-contained ACMI export (the `TacViewExporter` conventions; the wingman is its own object, id 2, joining/removing per element segment); `GalleryReport` — the console rendering; `Cli`/`Program`/`DemoDefaults` — the options, the orchestration, the stage constants).
- Frontend plans: `docs/frontend-shared-core.md` (canonical for anything both frontends build — M1 seam, shared library contract, HUD/tick-loop/3D specs, shared backlog), `docs/windows-cockpit-takeover.md`, `docs/ios-cockpit-takeover.md`. Sequencing: Windows/MonoGame lands first, iOS adopts.
- Current state: `docs/status.md` — the living one-pager (the missile model, sensing/EW/weather/damage, the validation posture + the pinned failing set, the `Tuning.cs` knobs, the open decisions). Updated by the definition of done: a unit that moves the model, an anchor, a knob, or a decision updates it in the same commit.
- Review + plan: `docs/review-2026-12-10.md` is the current whole-project review;
  `docs/review-2026-12-10-plan.md` is **the live work plan** (Tracks E–K, decision points,
  execution order). `docs/review-followup-plan.md` is the completed 2026-12-09 plan.


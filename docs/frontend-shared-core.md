# Plan: AirCombat Frontend Shared Core — M1 seam, Frontend.Shared contract, shared specs

> Promoted from the plan drafts on 2026-12-10 — this repo copy is the canonical source for future plan edits.

Status: extracted 2026-12-10 from the two approved frontend plans
(`ios-cockpit-takeover.md`, `windows-cockpit-takeover.md`). This is the
**canonical home for everything both frontends build on**: the manual-flight
seam (M1), the `Frontend.Shared` library contract + two-consumer rule, the
HUD v1 spec, the tick-loop contract, the 3D-view concept, the shared
conventions, and the shared backlog. Platform plans **reference** this
document; they do not restate it — a change to a shared spec lands here
first, then applies to both frontends. Amended 2026-12-10 after the
three-plan review: the M1 weapon/command seam, the event→cue payload
convention, the canonical score, the settings convention, spectator camera
modes, and the backlog additions (quick-start, mods, METAR weather,
time-of-day, remapping, AAR timeline, leaderboards, video export, AI skill,
WSO, lockstep).

## Sequencing chain (decided 2026-12-10)

Windows lands first; iOS adopts what Windows builds:

```
M1 (Core seam — this document) → Windows W1–W3 (v1) → W4/W5
→ iOS M2–M4 → iOS M5a → M6 (AirPlay) → M5b
```

- **Built once here, consumed by both:** M1 + `.acrep` v2 input recording;
  the `Frontend.Shared` library; the HUD v1 spec; the tick-loop contract;
  the 3D-view concept; the shared backlog.
- **Platform-only:** iOS = CoreMotion tilt, `AVAudioEngine`/`CHHapticEngine`,
  SceneKit, the AirPlay encode pipeline; Windows = XInput, XAudio2 endpoint
  routing, MonoGame 3D, multi-monitor viewports.

## M1 — Manual-flight seam in Core (~1 day) — ✅ LANDED 2026-12-13 (`270cdfe`)

> **Landed (2026-12-13, `270cdfe`).** The seam is in Core exactly as
> specified below: `ManualInput` on `Pilot.Manual` bypassing the
> orchestrator *and* its collaborators; the weapon/command channel
> (`ManualCommandKind` — gun / Fox 1-2-3 / cycle / countermeasures) at a
> fixed execution point of the tick through the same honest gates; every
> player-intent channel (flight, weapons, countermeasures, wingman
> orders via `Squadron.SetOrder`) landing in the per-tick input log
> (`BattleSimulation.InputLog`); `.acrep` bumped to format 2 with the
> log riding along (`ReplayFile.Inputs`, validated; format-1 files fail
> loudly); `ApplyInputs` + `BattleFingerprint` verifying a manual
> session byte-for-byte (the terminal's `--record` / `--replay` carries
> it end to end). The spec below is kept as written — the record of what
> was built; the tests are `ManualFlightTests` + the `ReplayFileTests`
> input-log facts. The front-end tracks (Windows W1+, iOS) build on the
> landed seam.

(Canonical spec — moved here from the iOS plan on 2026-12-10. Platform-agnostic
Core work, built first on the Windows track (its W0); the iOS plan consumes it.)

- A `ManualInput` override on `Pilot` (turn/climb/roll/throttle/afterburner):
  when set, the AI state machine is bypassed and the player's commands feed
  `FlightModel.Step` through the same path AI commands take. (Repo drift,
  2026-12-10: `Pilot` has since been split into collaborators —
  `PilotPhysiology`/`PilotWeaponEmployment`/`PilotEvasion`/`PilotRadio`; the
  seam must bypass the orchestrator *and* its collaborators, e.g. evade must
  not steal the stick mid-missile-break.)
- **Weapon/command seam (added 2026-12-10 review).** `ManualInput` covers
  flight only; the player's weapons need their own command channel on the
  same seam: fire gun at the selected contact, launch Fox 1/2/3 at the
  selected contact, cycle targets, deploy countermeasures (chaff/flares —
  `ElectronicWarfareSuite.DeployCountermeasures` exists; without this the
  player has no defensive suite). The APIs are already honest-sensing
  (`WeaponsSystem.TryLaunchMissile`/`FireGuns` take a `Contact` estimate),
  so the seam is thin — but `PilotWeaponEmployment` must stay silent on the
  player's jet while manual (no AI-style auto-launches mid-takeover).
  **Every** player-intent channel (flight, weapons, countermeasures,
  wingman orders) lands in the input log — omitting one makes replays
  non-deterministic.
- **Input recording**: every tick's player commands are appended to an input
  log (with the scenario + seed), making any battle fully replayable. Closes
  the "Replay files" TODO; the log is the seed for the ghost/replay/async-
  multiplayer backlog features. **Repo alignment (2026-12-10):** the terminal
  now ships `.acrep` replay files (C6 — seed + scenario inputs +
  `BattleFingerprint`; headless-only, and it explicitly refuses interactive
  sessions because keyboard input wasn't a determinable input). M1 is exactly
  that missing piece: extend the format (bump to 2) with the per-tick input
  log instead of inventing a new one, and reuse `BattleFingerprint` to verify
  a replay byte-for-byte on-device.
- Takeover semantics: the player's jet goes manual; its squadron-mates keep
  flying AI; the battle, SAMs, EW, and enemies are unaffected. Crash/landing/
  weapon-expiry rules apply to the player exactly as they do to AI.
- Tests in the existing suite: manual commands actually fly the jet, AI
  bypass, contact picture still honest, weapon commands fire/launch/decoy
  exactly as scripted (and `PilotWeaponEmployment` stays silent on the
  manual jet), determinism given a scripted input sequence covering flight
  *and* weapons (input log replay reproduces the battle byte-for-byte).

## The `Frontend.Shared` library contract

> **Landed (2026-12-13, `dc82361` — Windows W1).** The library exists in
> `src/AirCombat.Frontend.Shared` exactly per this contract — plain `net10.0`,
> in `AirCombat.slnx`, Linux-CI-covered, warnings-as-errors, tests in
> `tests/AirCombat.Frontend.Shared.Tests` (54 units). What v1 shipped:
> `TickLoop` (the tick-loop contract below), `HudMath` + `HudModel`/`HudFrame`
> (the HUD v1 spec below — the frame builder is a pure observer, the
> TacView-exporter pattern), and `GlyphFont` (the procedural 5×7 HUD face —
> no asset pipeline; the glyph data + layout math shared, each platform
> rasterizes with its own primitives).
>
> **Landed (2026-12-13, `c1bc1b1` — Windows W2): the input mapping.** The
> source-agnostic `ManualInput` producer below now exists: `ControlSlot`
> (the device-neutral slot vocabulary — no MonoGame/UIKit/key types),
> `InputSample` (the per-frame snapshot), `ManualAction` (the action
> vocabulary + axis/hold/press/rate kind helpers), `InputBinding` /
> `BindingProfile` (the binding model, the `XInputDefault` preset, the
> strict hand-editable JSON round-trip), `AxisFilter` (the
> center/gain/clamp/dead-zone/smoothing shaping — stateful, dt-aware), and
> `InputMapper` (pure: `ManualInput` + command/app edges per frame; never
> touches the sim or `Pilot` — the front-end applies the edges). Axis
> full-scale is the sim's own `BfmController` constants (one source of
> truth); calibration scales the command, not the ceilings. 58 tests pin
> the contract both front-ends build on (iOS adopts: CoreMotion tilt fills
> the same slots). **Landed (2026-12-14, `859d193` — Windows W3): the synthesis + the
> cue mapping.** `WaveformSynth` (procedural 16-bit mono PCM — engine, wind, guns,
> whoosh, explosions, warning tones; deterministic, platform-agnostic) + `CockpitCues` /
> `CockpitCueMapper` (the canonical event→cue mapping — one frame feeds the haptic motors
> and the audio bridge, so they stay in lockstep; 20 tests). **Landed (2026-12-14 — the
> W3 endpoint-selection follow-up): the mix + the endpoint choice.** `CockpitMixer`
> (the looped/one-shot mix DSP — resampling loops, the dogpile guard, the clamped 16-bit
> sum; 19 tests) + `AudioEndpointSettings` / `AudioEndpointInfo` (the output choice + the
> resolve/fallback rule, strict JSON in the `BindingProfile` family; 11 tests) — the Windows
> bridge plays through them (NAudio WASAPI); an iOS bridge would ride the same core.
> **Landed (2026-12-14 — Windows W5): the second-screen split.** `DisplayInfo` /
> `LayoutRect` / `CockpitLayout` + `TvLayout.Plan` — the split's planning rule (the HUD takes the
> **primary** display, the 3D view the **largest non-primary**; fewer than two displays plans
> nothing: the single-monitor fallback) — plus `TvMode`, the state machine (the toggle is the
> user's; a topology poll re-plans in place when the desktop moves, auto-deactivates with a
> one-shot notice when the TV goes away, and never re-activates on its own), and
> `AudioEndpointSettings.Resolve` gained the optional TV-fallback step (saved choice → TV hint →
> system default — decision #6; 27 tests, 201 → 228). The Windows glue applies the plan (one
> borderless window spanning desktop+TV, two viewports — decision #5's mechanism); an iOS bridge
> would ride the same core (M6's AirPlay route is the remaining second-screen milestone).
> **Landed (2026-12-14 — Windows W6): the 3D kit's camera pair.** `JetBasis` + `JetAttitude.
> FromAngles` — the jet's attitude basis lifted out of the W4 renderer (one derivation both views
> ride; it carries the corrected forward formula — the W4 local copy had its Y and Z components
> swapped, level north flight pointed the nose straight up; `ChaseCamera.ForwardFrom` is fixed to
> match `Aircraft.Velocity`) — and `CockpitPose` + `CockpitCamera.Pose`, the rigid first-person
> attachment (the eye rides the jet's basis, so the view rolls with the jet; the shared
> `EyeOffsetLocal` is the one constant both frontends frame their interior around; 13 tests,
> 228 → 241). Windows renders the interior (`View3D.DrawCockpit`, **F** / **Select** toggles
> chase ↔ cockpit); iOS M5b rides the same basis + eye offset (the 3D-view concept section above
> carries the full record).
> **Landed (2026-12-14 — Track A of the cockpit-realism plan): the engine bed revoice.** The
> single `WaveformSynth.Engine` hum (a pure 110 Hz tone, ±0.5 semitones of pitch — the WWII feel's
> whole diagnosis) is retired for three beds: `EngineRoar` (low-passed noise rumble + an aperiodic
> amplitude wander, looped via a power-preserving tail-into-head crossfade) + `EngineWhine` (~2 kHz
> blade-passing stack, zero-phase harmonics so the one-cycle buffer closes on zero — the tests pin
> its dominant frequency > 1 kHz, the "not a WWII hum" pin) for jets, and `EngineProp` (a 100 Hz
> drone + a baked-in prop chop (slowed 12→8 Hz on hand-verification feedback), re-voiced throaty — 200/300 Hz throat harmonics +
> a doubled, darker exhaust rasp (hand-verification) — the era-correct bed, D3) for props; the noise beds
> peak-normalize, so the bed balance is the mix weights' job. `CockpitAudioLayer` splits `Engine`
> into the three (all looped; the mixer's machinery is generic and untouched); the Windows bridge
> picks per airframe off the existing `AircraftModel.Propeller` field at battle start (zero new
> data); iOS adopts the same selection (6 tests, 241 → 247).
> **Landed (2026-12-14 — hand-verification iteration 1): the de-chug.** The first flight caught a
> "choo choo train" rhythm + a too-prominent whine. Root causes: the wind layer still looped with
> W3's fade-to-zero edges (a ~2 Hz dropout toward silence every loop — measured quietest window at
> 54% of the middle's level), and the shared `LoopedNoise` crossfade halved the power at its
> midpoint (two independent noise realizations blended), putting a once-per-loop dip in every noise
> bed. Fixes: the crossfade is now **power-preserving** (the blend divided by its own RMS factor);
> `Wind` is rebuilt on it (RC-derived cutoff — sample-rate-consistent); the roar's periodic 4 Hz
> sine undulation becomes an **aperiodic noise wander** (±6%) with its two cascaded poles actually
> applied; `ApplyEdgeFade` is deleted (a demonstrated loop defect — the iOS bridge must not
> inherit it; the wind test's edge-fade assertion becomes a no-seam-dropout pin, 0.54 → 0.91 vs a
> 0.7 threshold). The whine's demotion (gain 0.03→0.22, base 1.6 kHz) is Windows-side tuning.
> **Landed (2026-12-30 — iOS M2): the tilt source.** `TiltSource` — the
> aircraft-frame attitude (roll + = right wing down, pitch + = nose up — the
> sim's conventions) → raw `InputSample` slots (`LeftStickX` = turn,
> `LeftStickY` = climb): `Calibrate(roll, pitch)` captures the neutral pose
> (uncalibrated = level flight), the full-scale angle is settable (default 30°,
> clamped to 1–90° on set, a NaN write ignored), each delta wraps to
> [-180, 180) — the +180° tie folds to -180° so the range stays half-open —
> and clamps to ±1; `Fill` writes **only** the two tilt slots (the front-end's
> other slots survive), and a non-finite attitude reads as neutral per axis (a
> sensor glitch must not poison the sample). No dead zone / gain / smoothing /
> sign flip — those stay the `InputMapper`/`AxisFilter` job, so tilt is a
> *second source* on the gamepad's validated slots and the two cannot drift
> (the two-consumer rule's "gamepad first, CoreMotion tilt second"); 12 tests.
> iOS M3's CoreMotion glue feeds it; the M2 skeleton it lands for ships in
> `src/AirCombat.iOS` — outside `AirCombat.slnx` (`net10.0-ios`, Mac-built;
> `ios-cockpit-takeover.md` M2).

- **Location:** `src/AirCombat.Frontend.Shared` — a plain `net10.0` library,
  in `AirCombat.slnx`, Linux-CI-covered, built under `TreatWarningsAsErrors`
  (fix or consciously suppress; never widen). Tests in
  `tests/AirCombat.Frontend.Shared.Tests`.
- **Ownership:** introduced by the Windows plan (Windows lands first); the
  iOS plan adopts. Anything either platform needs that isn't shared yet goes
  **here**, never in a platform assembly.
- **Two-consumer rule:** every shared abstraction is designed for *both*
  frontends from day one. Concretely: the input mapping is a source-agnostic
  `ManualInput` producer (gamepad first, CoreMotion tilt second); HUD math,
  synthesis, and cue mapping stay platform-agnostic; no `UIKit`/`MonoGame`/
  `System.Windows` types leak into the library. The same trick the web
  front-end used with `MapSvg`/`MapView`.
- **Abstractions vs. pure logic:** the two-consumer rule governs
  dual-use *abstractions* (input mapping, HUD math, synthesis, cue mapping
  — designed for both frontends). Platform-specific *pure logic* — e.g.
  the iOS AirPlay route state machine or the Windows viewport placement —
  also lives here for CI coverage (the `MapSvg`/`MapView` precedent:
  testable logic, a single consumer, no platform types); the mechanisms
  themselves diverge per "Divergences" below.
- **Contents (v1):** input mapping (dead zones, smoothing, calibration), HUD
  math, `WaveformSynth` (procedural PCM — the engine beds (the jet's
  roar + whine pair, the prop bed), wind, guns, whoosh, explosions, warning
  tones; deterministic, unit-testable), event→cue
  mapping, the audio mix (`CockpitMixer`), the audio endpoint choice
  (`AudioEndpointSettings`), input-log format (`.acrep` v2).
- **Contents (second-screen milestones):** the iOS AirPlay route state
  machine + TV-mode layout decisions (M6 — pending) and the Windows viewport
  placement + mode decisions (W5 — landed 2026-12-14: `TvLayout` / `TvMode`,
  see the Shared-library note above) — pure logic, CI-covered; the mechanisms
  diverge (AirPlay video-out vs. monitor viewports — see "Divergences").
- **Contents (as the shared backlog grows):** replay/ghost playback logic,
  encyclopedia data assembly, ACMI parse + frame interpolation, engagement
  outcome scoring, mission/objective definitions, squadron order-policy
  adapter, validation-matrix data assembly, heightmap rendering math
  (`TerrainSurface` lifted out of `AirCombat.Web`).
- **Platform assemblies stay thin:** iOS = UIKit/CoreMotion/CoreHaptics/
  AVFoundation/SceneKit bridges; Windows = MonoGame views/XAudio2 bridges/
  monitor placement.

## HUD v1 spec (canonical — both frontends render exactly this)

> **Implemented (2026-12-13, `dc82361` — Windows W1).** The reference
> implementation: `HudModel.Build` assembles the `HudFrame` per render frame
> (honest contacts only, the ascending-id order the log replays, display
> units), and the Windows renderer draws exactly the list below — horizon +
> heading/speed/altitude tapes, the scope with identification symbols +
> selection bracket + rim tick for out-of-range tracks, the gunsight with
> the selected pip, stores/fuel, RWR/MAW/GND lamps, the event ticker. The
> iOS M2 adopts this implementation as its reference.

- Artificial horizon + heading/speed/altitude tapes
- Radar scope (honest contacts only)
- Gunsight
- Weapon/fuel state
- RWR + MAW warnings
- Event ticker

Display units: **feet + knots** (the US/NATO cockpit convention) — the `HudFrame`
stays SI (degrees, m/s, m), and the conversion rides the shared `HudUnits` (the exact
definitions, the instrument readouts' rounding — 10 ft, whole knots — and the Mach
derivation from the flight model's own speed of sound, not drawn by HUD v1). The
terminal renders ASCII without the shared library (it references Core only) and keeps
its own copy of the two constants.

Platform notes: iOS = landscape orientation; Windows = windowed 16:9+,
borderless-fullscreen ready. Windows W1 is built first and its implementation
is the reference; a change to this list applies to both frontends.

## Tick-loop contract (canonical)

> **Implemented (2026-12-13, `dc82361` — Windows W1).** `TickLoop` in the
> shared library: the fixed 0.1 s accumulator with the sub-tick interpolation
> factor (`Alpha` — carried for W4's 3D position interpolation, and now
> consumed there: `ViewFrameBuilder` blends the player's position by it; the
> HUD
> instruments render at tick resolution), the backlog-drop death-spiral
> guard (a stalled window must not fast-forward the battle into a freeze),
> and the NaN/negative/zero guards. The Windows app drives it per render
> frame; the sim stays deterministic and independent of the render rate.

- Fixed 0.1 s `BattleSimulation.Tick` steps driven by a display-link
  accumulator — rendering never drives the sim.
- 60 fps rendering with position interpolation between ticks.
- Both frontends implement this identically; the sim stays deterministic and
  independent of the render rate.

## 3D-view concept (canonical)

- **Phase 1 (the streamable minimum):** external chase camera on the player's
  jet, jet models (procedural primitives first, real meshes later), heightmap
  terrain (the web viewer's `TerrainSurface` math lifted into
  `Frontend.Shared`), tracers/missiles. **Landed 2026-12-14 (Windows W4):**
  the shared side is `TerrainSampler` (the web's bilinear `HeightAt`,
  lifted byte-for-byte — the square-grid assumption is the original
  contract), `TerrainPalette` (the elevation ramp, byte-identical to the
  web's `TerrainColor`), `ChaseCamera` (smooth-follow + `ClampAbove`/`Snap`),
  and `ViewFrame`/`ViewFrameBuilder` — the honest picture with sub-tick
  interpolation (the player blends the sim's `PrevPos`/`Pos` by `Alpha`;
  contacts keep two generations of sensor estimates with a freshness rule —
  a stale generation snaps to the fresh fix instead of sliding). The web
  viewer was switched onto the shared sampler/palette in the same unit
  (byte-identical output, pinned by its existing tests). Windows renders it
  with `BasicEffect` vertex colors — no content builds, no textures (the
  no-asset-pipeline rule holds in 3D too).
- **Phase 2:** cockpit interior (canopy/instruments, first-person). The view
  becomes switchable (chase ↔ cockpit); nothing downstream — the iOS stream
  pipeline or the Windows second-screen plumbing — cares which camera feeds
  it. **Landed 2026-12-14 (Windows W6):** the shared side is `JetBasis` +
  `JetAttitude.FromAngles` — the jet's attitude basis lifted out of the W4
  renderer (one derivation both views ride; it also carries the corrected
  forward formula — the W4 local copy had its Y and Z components swapped, so
  level north flight pointed the nose straight up; `ChaseCamera.ForwardFrom`,
  the single source for "where the nose points", is fixed to match
  `Aircraft.Velocity`) — and `CockpitPose` + `CockpitCamera.Pose`, the rigid
  first-person attachment (the eye rides the jet's basis: sight line = the
  nose, up = the canopy, so the view rolls with the jet; the shared
  `EyeOffsetLocal` is the one constant both frontends frame their interior
  around). Windows renders it with `View3D.DrawCockpit` — the procedural
  interior (panel + MFD screens + combing glass, canopy bow + rails,
  consoles, stick + throttle), placed by the jet's world matrix, near plane
  0.3 m; **F** / **Select** toggles chase ↔ cockpit (the mode is not gated
  on TV mode — the TV picture is switchable too).
- **Camera modes beyond the two phases (added 2026-12-10 review):** orbit,
  tower, and cinematic-slew spectator modes come cheap once the view exists
  and feed the kill cam + battle-video export; the camera math (smooth
  follow, look-ahead, slew) is shared pure logic. Honest sensing still
  holds: in live play the free camera only roams where the player's own
  picture already reaches (or follows the player's jet); full spectator
  freedom is a replay/kill-cam feature, where the whole battle is
  legitimately visible.
- Honest sensing: the camera is always on the player's own jet — the view
  leaks nothing the cockpit doesn't already show.
- Platform implementations: Windows W4/W6 (MonoGame); iOS M5a/M5b (SceneKit).

## Shared conventions (both frontends)

- **Honest sensing:** the player sees only what that jet's sensors/data-link
  show; audio/haptics/vibration trigger off the same `SimEvent` feed. No
  god-view HUD.
- **No asset pipeline:** sounds are synthesized PCM; graphics are procedural;
  data ships as the existing JSON (`data/aircraft`, `data/missiles`,
  `data/maps`) beside the app (iOS bundle; Windows exe directory — the
  terminal's `LocateDataSubDir` discovery pattern applies).
- **Audio/haptics are pure observers** (the TacView-exporter pattern): they
  read sim state/events, never mutate, never touch the sim RNG → determinism
  intact.
- **Inputs recorded from day one** (M1's input log): seed + inputs =
  deterministic replay; `.acrep` verification on both frontends.
- **Event→cue contract (added 2026-12-10 review):** `SimEvent` is
  `(Time, Type, Message)` with a free-text message; matching cues on message
  strings would be fragile (weapon names embedded in prose). Add an
  *optional* structured payload to `SimEvent` for cue-relevant fields
  (weapon type, target, bearing) and match cues on `(Type, payload)`; keep
  the message strings byte-identical — they feed TacView `Message` events
  and terminal output, so the change is golden-safe (additive field only).
- **Canonical score (added 2026-12-10 review):** one formula, computed from
  existing records (`Shot` log T3.5b, kill tally, loss exchange,
  `EngagementOutcome`): kills score, losses cost, exchange ratio and
  objective state adjust. The same score feeds the kill-cam recap,
  leaderboards, and async-multiplayer score comparison — define it once
  here, never per frontend.
- **Settings are rendering/audio-only (added 2026-12-10 review):** settings
  (volume, quality presets, audio endpoint, tilt calibration) persist as
  JSON in the app data dir; they never feed the sim — determinism and
  replay byte-stability are untouched by any setting.
- **Warnings are errors** repo-wide (`Directory.Build.props`).

## Shared backlog (canonical entries — shared logic here, platform UI there)

### Tier A — cheap wins (data/events already exist in Core)

- **Encyclopedia browser** — spec sheets for the 36 aircraft + 29 missiles
  (speed, thrust, RCS, missile ranges/Pk) over `AircraftModelLoader`/
  `MissileTypeLoader`. Shared: data assembly. Platform: display UI.
- **Map browser + picker** — real SRTM maps (Samos Strait, ridge, hills);
  heightmap rendering via the `TerrainSurface` math (→ `Frontend.Shared`).
  Shared: picker + terrain math. Platform: UI.
- **Weather picker** — `Clear/Overcast/Storm/FrontalPassage/Shear` presets +
  spatial weather (T3.3) already exist in Core. Shared: wiring. Platform: UI.
- **ACMI share** — `TacViewExporter` already produces replayable ACMI files.
  Shared: export orchestration. Platform: share UI (iOS AirDrop/Mail/Files;
  Windows share dialog/Files).
- **Kill cam / battle recap** — post-battle summary from the existing `Shot`
  records (T3.5b) + event log: kills, exchange ratio, Pk per weapon,
  radio-call timeline. Shared: summary computation. Platform: display.
- **TTS radio chatter** — over the existing `Radio` events ("Bandit, six
  o'clock!"). Shared: event→phrase mapping. Platform: TTS API (iOS
  `AVSpeechSynthesizer`; Windows System.Speech/SAPI).
- **Quick-start generator** — one button rolls a random skirmish (seed +
  roster + map + weather + objective); every input already exists, this is
  assembly only. Shared: roll logic. Platform: one button.
- **Mod folder + validator** — drop-in JSON aircraft/missiles/maps in a
  `mods/` dir beside the data; the encyclopedia auto-lists whatever loads,
  and loader validation (the X6–X9-style guards) gives instant error
  reports. Shared: discovery + validation. Platform: list UI.
- **Live weather hook (METAR)** — the map picker's real lat/lon (MapGen/
  SRTM origins) fetches current conditions at scenario creation and
  snapshots them into the scenario — the fetch is scenario input (like the
  seed), so replays stay deterministic. Shared: fetch + mapping (CI-
  testable with canned METAR). Platform: picker option.
- **Time-of-day slider (rendering-only)** — sun position/sky for the 3D
  view. Cosmetic first: if lighting ever feeds sensors, that's a Core model
  change with validation-matrix implications — document the boundary.
  Shared: sun-position math. Platform: render.
- **Controller remapping UI** — editable binding profiles on top of the
  shared input mapping. **Landed (2026-12-13, `c1bc1b1` + `0f8df96`):**
  the shared half is the binding model + presets (`InputBinding` /
  `BindingProfile` with the `XInputDefault` preset and the strict JSON
  round-trip — Windows W2), and the first platform UI shipped with it
  (the Windows cockpit's controls screen: a cancel-safe working clone,
  "press any control" capture, per-user JSON persistence). M3's iOS
  settings UI adopts the same model.

### Tier B — medium (new features, small Core touch)

- **Replay & ghost mode** — play back M1's input logs: watch, pause, scrub,
  share ghosts; enables **async multiplayer with no server** (send a friend
  the seed + input log; same battle, compare scores). Shared: playback/scrub
  logic + the shareable file format. Platform: UI + share mechanism. Depends
  on M1 (designed in from day one).
- **Loadout editor** — airframes name their missiles in JSON and resolve
  against the catalog; swap guns/missiles per jet (e.g. HARMs on the Su-30SM
  for a SEAD sortie). **Landed web-side (K2, `1e8c20e`):** the scenario's
  squadron spec already carries the optional loadout override (null = the
  airframe default); the web editor's property panel edits gun/ammo/flares/
  chaff + per-missile counts, and the JSON round-trip carries it. Remaining:
  the other platforms adopt the same spec field through the shared seam.
- **Mission/objective mode** — wrap scenarios in objectives: CAP, SEAD escort
  (the ARM mechanism exists, T3.2c), ground attack with guns, wingman
  rescue. Shared: objective definitions + scoring from `EngagementOutcome`.
  Platform: UI.
- **Squadron command layer** — "commander mode": fly *and* task wingmen,
  reusing the web front-end's order policy (Engage/Move/Hold/RTB). Shared:
  order-policy adapter. Platform: UI.
- **ACMI player** — play back exported ACMI files *without* running the sim;
  shared battles become instantly watchable. Shared: ACMI parse + frame
  interpolation. Platform: renderer.
- **After-action review (AAR) timeline** — a scrubber over the replay with
  event markers (lock/launch/hit/kill/radio) from the `SimEvent` log +
  `Shot` records, slow-mo, and camera switching; the sim-as-learning-tool
  payoff. Shared: timeline model. Platform: UI. **Landed web-side (K4,
  `a27f633`):** the shared timeline model is Core's `AarReport` — a pure
  observer over the `Shot` records + the event stream (the stats layer
  reuses the validation harness's `EngagementOutcome`), with the kill
  timeline's participants resolved to names; the web viewer's review panel
  presents it (result, losses, weapons table, kill timeline, filtered event
  stream). Remaining: the scrubber / slow-mo / camera-switching vision needs
  the replay snapshots (the ACMI-player item above); the other platforms
  adopt the report through the shared seam.
- **Leaderboards** — per scenario/seed/airframe: best score, fewest losses,
  longest survival; built on the canonical score + provable replays.
  Shared: score + table logic. Platform: Windows local file/Steam; iOS
  Game Center.
- **Battle video export** — save the session as video, not just ACMI data.
  Per-platform (no shared logic): iOS reuses the M6 `AVAssetWriter`
  pipeline; Windows captures the 3D viewport (MediaFoundation).
- **AI skill option** — expose `PilotPhysiology` knobs (SA, reaction gate,
  G-tolerance) + aggression as scenario options; scenario input → recorded,
  determinism-safe. Small Core addition (scenario param). Shared: option
  model. Platform: picker UI.
- **Two-seat WSO mode** — a second player on the weapons seat: sensor
  management, weapon employment, wingman orders via the existing
  `Squadron.SetOrder`/`SquadronOrder.TargetId` (L6) — Core needs nothing
  new. Windows-first (couch co-op: WSO on the desktop monitor, 3D on the
  TV); iOS stays single-seat. Shared: seat/command logic.

### Tier C — big tracks

- **3D view** — see "3D-view concept" above (Windows W4/W6; iOS M5a/M5b).
- **Validation viewer** — surface the `--validate` matrix (Pk bands, exchange
  ratios) as a "balance lab" screen for tuning data files; reduced seed count
  on-device. Shared: matrix data assembly. Platform: UI.
- **Lockstep multiplayer** — deliberately deferred (2026-12-10 review): the
  determinism contract (seed + per-tick inputs + `BattleFingerprint`
  checksums) is already ~90% of a lockstep foundation; what's missing is a
  small netcode/relay layer. Async ghosts cover most of the fun meanwhile.

Platform-only backlog (lives in the platform plans): iOS = GCController
support, ARKit canopy view, accessibility pass; Windows = HOTAS/DirectInput,
multi-monitor arrangements, mouse-as-stick, borderless niceties, Steam
integration.

## Divergences (not shared — by design)

| Concern | iOS | Windows |
|---|---|---|
| Controls | CoreMotion tilt (+ touch fallback) | XInput gamepad (+ keyboard fallback) |
| Second screen | AirPlay video out (`AVPlayer` + encode pipeline); mirroring fallback | Multi-monitor viewports (no encode pipeline); Miracast fallback |
| Audio out | `AVAudioEngine`; mix muxed into the AirPlay stream | XAudio2 endpoint selection (TV / desktop / both) |
| Haptics | `CHHapticEngine` (directional) | `GamePad.SetVibration` |
| 3D | SceneKit | MonoGame (D3D11) |
| Distribution | App Store/TestFlight; own sln (Mac-only) | Direct download (Steam optional); main sln if Linux-buildable |
| Crew | Single-seat | Single-seat + two-seat WSO couch co-op (Tier B entry) |
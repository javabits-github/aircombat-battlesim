# Plan: AirCombat iOS — cockpit takeover with tilt steering

> Promoted from the plan drafts on 2026-12-10 — this repo copy is the canonical source for future plan edits.

Status: approved 2026-12-08 (plan mode). Decisions locked with the user:
Mac + Xcode available · HUD first, 3D later · phone-as-stick controls · modern
scenario with any of the 34 airframes · sound/haptics included · full feature
backlog folded in (2026-12-08) · AirPlay second screen folded in 2026-12-09
(M6): cockpit view streamed to the TV, HUD + controls stay on the phone.
Updated 2026-12-10 with the user's M6 answers: the chase camera ships first so
AirPlay lands before the full cockpit interior (M5a → M6 → M5b) · audio
follows the picture to the TV (muxed, A/V-synced) · a test TV is available.
Sequencing (2026-12-10): the **Windows/MonoGame frontend lands first**
(`windows-cockpit-takeover.md`) — M1 + `Frontend.Shared` are built on the
Windows side under a two-consumer rule, and this plan adopts them; M2–M4 get
cheaper accordingly (see "Relationship to the Windows plan").
Shared core (extracted 2026-12-10): the canonical specs both plans build on —
M1, the `Frontend.Shared` contract, the HUD v1 spec, the tick-loop contract,
the 3D-view concept, and the shared backlog — live in
`frontend-shared-core.md`; this plan references rather than restates them.
Amended 2026-12-10 (review pass): M3's touch controls route through the
canonical weapon/command seam (incl. countermeasures); backlog gains Game
Center leaderboards + battle video export.

## Architecture (one sentence)

A native **`net10.0-ios` C# app referencing `AirCombat.Core` directly** — the
deterministic sim runs on-device, the player takes over one jet's pilot, and
`CMMotionManager` attitude drives the flight commands. No rewrite, no server.

Rejected alternatives:
- Rewriting the sim in Swift — massive effort, breaks the determinism contract.
- Server-backed app — unnecessary; the sim runs locally (zero-dep core).

## Key design decisions

1. **Pure logic stays out of the iOS assembly.** Tilt→control mapping,
   calibration, interpolation, HUD math, and audio synthesis live in a plain
   `net10.0` shared library (`src/AirCombat.Frontend.Shared`) so they build,
   test, and run in the existing Linux CI — the same trick the web front-end used
   with `MapSvg`/`MapView`. The iOS assembly is thin: UIKit, CoreMotion,
   CoreHaptics, AVFoundation, rendering. The library's contract + the
   **two-consumer rule** are canonical in `frontend-shared-core.md` (the
   library is introduced by the Windows plan — it lands first); tilt mapping
   joins the gamepad mapping as a second source-agnostic `ManualInput`
   producer, and anything iOS needs that isn't shared yet goes into the same
   library, not the iOS assembly.
2. **The iOS project stays out of `AirCombat.slnx`** (Linux CI can't build
   `net10.0-ios`). It gets its own solution file built on the Mac; CI is
   untouched. `AGENTS.md` documents the Mac-only build.
3. **Honest sensing carries into the cockpit**: the player sees only what that
   jet's sensors/data-link show — radar/IRST contacts, RWR/MAW warnings, radio
   chatter. No god-view HUD. Audio/haptics trigger off the same event feed
   (`SimEvent`s), so the soundscape is honest by construction.
4. **Data ships in the app bundle** (`data/aircraft`, `data/missiles`,
   `data/maps`) and loads via the existing loaders — no embedded-resource
   machinery needed (unlike WASM, iOS has a filesystem).
5. **Audio/haptics are pure observers** (the TacView-exporter pattern): they read
   sim state/events, never mutate, never touch the sim RNG → determinism intact.
6. **Inputs are recorded from day one.** The manual-flight seam is the single
   place player intent enters the sim, so M1 records every input per tick into
   an input log. Seed + input log = a complete, deterministic replay — this is
   the open "Replay files (seed + input log)" TODO, and it's nearly free to do
   now (replay/ghost mode, sharing, and async multiplayer all depend on it
   later).
7. **AirPlay: video out for the split, mirroring as the free fallback.** iOS
   can mirror the whole screen or stream a chosen video to the TV — there is
   no extended-desktop mode — so the HUD-on-phone / cockpit-on-TV split (M6)
   rides `AVPlayer` + `AVRoutePickerView` (the YouTube pattern), while plain
   mirroring keeps working for free from M2. **Audio follows the picture to
   the TV** (user decision, 2026-12-10): the mix is muxed into the stream so
   sound and vision stay in sync at the TV — session-level routing alone
   would let engine audio lead the ~0.2–0.5 s video. The phone goes quiet
   while routed and stays the HUD + controls.

## The path (M1–M6)

### M1 — Manual-flight seam in Core (~1 day)

**Canonical spec moved to `frontend-shared-core.md` § M1** (extracted
2026-12-10): it is platform-agnostic Core work, built first on the Windows
track (its W0 references the same spec). This plan consumes it — the seam +
`.acrep` v2 input recording arrive ready-made.

### M2 — App skeleton + playable HUD (~2–4 days) — ✅ LANDED 2026-12-30

> **Landed (2026-12-30).** `src/AirCombat.iOS` — the landscape UIKit skeleton:
> menu (seed + full-roster picker), the Modern roster battle over
> venice-lagoon, the canonical tick loop + HUD v1 (the Windows renderer's
> 1600×900 layout mirrored in CoreGraphics — adopt, don't re-derive), and
> take/release over the M1 seam, touch-only per scope (flight input is M3;
> the taken jet flies neutral until then). The plan's "34 airframes" is now
> dynamic — the roster loads from the bundle's `data/aircraft` (37 types
> ship). `TiltSource` — the tilt→stick source M3's CoreMotion glue feeds —
> landed in `Frontend.Shared` first (the two-consumer rule; 12 tests, Linux
> CI). The project stays outside `AirCombat.slnx` (Linux CI can't build
> `net10.0-ios`): its own `src/AirCombat.iOS/AirCombat.iOS.slnx`. The app
> adopts the UIKit scene life cycle up front (TN3187 — required when building
> against the iOS 27 SDK: the workload's MT7199 check rejects a manifest-less
> Info.plist, and iOS 27 traps scene-less apps at launch): `SceneManifest.plist`
> (a `PartialAppManifest` merged into the generated Info.plist) + `SceneDelegate`
> owns the window; the `AppDelegate` is the process bootstrap only.
> Compile-verified on Linux against the iOS reference pack under
> warnings-as-errors, then **Mac-verified (2026-12-31)**: the app builds on
> the SDK 27.3 pack and runs in the simulator (iPhone 18 Pro, iOS 27.3
> runtime, unsigned — `dotnet build src/AirCombat.iOS/AirCombat.iOS.csproj
> -t:Run`). The verification loop's fixes: the nullable `NSBundle.ResourcePath`
> + the obsoleted `UIScreen.MainScreen` (SDK 27.3), `MtouchLink=None` (ILLink
> vs Core's reflection-based JSON — trimming off), and the `WillConnect`
> base-call trap (the generated base binding throws; optional protocol methods
> have nothing to inherit). Device verification (CodesignKey + Provisioning-
> Profile) folds into M3 — CoreMotion tilt needs real hardware anyway.

- Modern scenario (400×400 km roster battle), seed picker, aircraft picker over
  the 34 airframes, "Take controls" on one jet.
- Tick loop + **HUD v1**: both contracts are canonical in
  `frontend-shared-core.md` (the tick-loop accumulator; the HUD content list)
  — adopt, don't re-derive. iOS-specific: landscape orientation. (Windows-first:
  the Windows frontend's W1 builds these first; its implementation is the
  reference this plan adopts.)

### M3 — Core Motion controls + combat (~2–3 days, needs the physical device) — ✅ CODE LANDED 2026-12-31

> **Landed (2026-12-31, code `ec2329b`).** `MotionInput` + `IosBindings`
> (both iOS-local — the two-consumer rule honored: the shared `TiltSource` /
> `AxisFilter` / `InputMapper` are consumed as-is, nothing added to
> `Frontend.Shared`) + the `CockpitView` flight-controls layer. **The plan's
> `CMDeviceMotion.Attitude` mapping did not survive landscape**: the attitude's
> roll/pitch/yaw are fixed to the device's *portrait* axes, so held landscape
> the pilot's bank gesture reads as CoreMotion yaw and the pitch gesture as
> roll — tilt fwd would turn and tilt sideways would climb. The glue decomposes
> the gravity vector instead (`CMDeviceMotion.Gravity` — always provided, no
> reference frame needed): the screen-up axis comes from the calibrated neutral
> (s = round(−g) to the nearest lateral axis; r = s × z), and
> bank = asin(Δg·r), pitch = asin(−Δg.z) hold for *any* grip orientation
> (landscape-left, landscape-right, portrait). The first snapshot takes an
> implicit neutral (the launch pose — the stick flies out of the box); the CAL
> tap re-captures and re-derives the axis. Poll, never push: the motion queue
> swaps one immutable snapshot, the pump reads it per frame — the sim's
> determinism is untouched (the applied values ride the per-tick input log).
> The plan's "±120 m/s" became the mapper's `BfmController.MaxClimb` (150 —
> one source of truth, no forked number); "dead zones + low-pass smoothing in
> the testable shared lib" rides the binding's shaping fields through the
> shared `AxisFilter` (the iOS profile's first guesses: 0.05 dead zone,
> 0.10 s tau — device tuning pending). Touch: the on-screen stick (the
> simulator's source; it overrides the tilt's slots while claimed), the weapon
> row (the AB toggle + the gun hold through the mapper's sample; the Fox
> 1/2/3 + cycle + CM presses straight onto `Pilot.QueueCommand` — the
> keyboard path's parity, self-guarded on an AI-driven jet), and CAL; the
> presses are paused-gated, the holds release on Ended/Cancelled (a system
> gesture must not leave the jet banked or the gun hot). The pump rides
> `CockpitGame.UpdateFlying` line for line (mapper.Update every frame, pause
> included; take attaches `mapper.Manual`; one `FireGun` per tick the trigger
> stays held, after the pause + battle-over gates) — every command lands in
> the input log, so the session replays. Probe-pinned binding facts: the
> binding's `TouchesCancelled` keeps Apple's double-L spelling; every UIKit
> screen-orientation API is `ObsoletedOSPlatform` in SDK 27.3 — the gravity
> approach sidesteps the whole family (no new CA1422 pragma). Compile-verified
> on the Linux probe under warnings-as-errors (0 warnings / 0 errors).
> **Remaining**: the simulator run + the physical device's tilt tuning
> (CoreMotion has no simulator support — the stick fallback keeps the app
> simulator-playable; the device verification M2 deferred folds in here).

- `CMDeviceMotion.Attitude` (gyro+accel fused) at ~60 Hz → **phone-as-stick**:
  tilt fwd/back = climb/dive (±120 m/s like the AI's range), tilt left/right =
  coordinated turn; tap-to-calibrate neutral pose; dead zones + low-pass
  smoothing (all in the testable shared lib). Windows-first (2026-12-10): the
  `ManualInput` seam already carries the gamepad source, so tilt is a *second
  source* on a validated abstraction — the seam is battle-tested before the
  harder calibration work begins.
- Touch controls for the rest: afterburner toggle, gun/missile fire
  (Fox 1/2/3), target cycle, countermeasure deployment, pause — all through
  the M1 weapon/command seam (canonical in `frontend-shared-core.md` § M1,
  added by the 2026-12-10 review; every weapon command lands in the input
  log). On-screen stick fallback for the Simulator (no motion data there) —
  also makes the app playable before Core Motion is tuned.
- `CMMotionManager` bindings ship with the .NET iOS workload; if anything's
  missing, a ~20-line Swift/ObjC wrapper fills the gap.

### M4 — Sound & haptics (~2 days)

**Audio — procedural synthesis, not asset files:**
- A `WaveformSynth` in the shared `net10.0` library generates all sounds as PCM
  buffers at startup (engine rumble, wind, guns, missile whoosh, explosions,
  warning tones) — pure C# math, deterministic, and unit-testable in the
  existing Linux CI. No licensing, no asset pipeline.
- **Reactive layers** driven by live jet state each frame: engine/wind pitch and
  volume track throttle/afterburner/airspeed; gun audio tracks the actual
  fire-rate accumulator; radar-lock tone repeats faster as an inbound missile
  closes.
- Radio chatter stays text-ticker + subtle blip for v1 (TTS is a backlog item).
- Audio session set to `.playback` so the battle is audible with the silent
  switch on (standard for games); master volume + mute in settings.

**Haptics — `CoreHaptics` (CHHapticEngine), mapped to the same events:**
- Takeover confirm tick; gun-fire rumble synced to the fire-rate;
  missile-launch transient; kill/crash confirmation patterns.
- **Directional threat cues**: MAW/inbound-missile alerts buzz stronger on the
  side the threat bears from (CHHaptic directional events) — eyes-free
  "6 o'clock" awareness.
- RWR lock warning as a repeating heartbeat pattern; GPWS-style rumble on high
  AoA/stall or terrain proximity.

**Testing:** synth math + event→cue mapping in the shared library (CI-covered);
the `AVAudioEngine`/`CHHapticEngine` playback bridges are thin iOS-only code,
verified by hand on device. (Windows-first, 2026-12-10: the synth + event→cue
mapping ship with the Windows frontend — M4 adds the `AVAudioEngine` playback
bridge and the iOS-only directional haptics, not the synthesis itself.)

### M5 — 3D view via SceneKit (later, separate plan) — ordered M5a → M6 → M5b

Confirmed ordering (2026-12-10): the cheapest streamable view ships first so
the AirPlay split lands before the big 3D chunk. The canonical 3D-view concept
is in `frontend-shared-core.md`; M5 is its SceneKit implementation.

- **M5a — chase camera + terrain (the streamable minimum):** external chase
  camera on the player's jet, jet models, heightmap terrain, tracers/missiles.
  Scoped small and fast — this is what M6 streams first.
- **M5b — cockpit interior:** real cockpit view, canopy/instruments, the
  first-person view. When it lands the TV view becomes switchable
  (chase ↔ cockpit); the stream pipeline doesn't care which camera feeds it.
- Biggest chunk overall — deferred until the HUD version is fun; only M5a
  gates M6.

### M6 — AirPlay second screen: cockpit/chase view on the TV, HUD on the phone (~3–5 days, needs M5a; test TV confirmed available 2026-12-10)

Two deliberate tiers of AirPlay:

1. **Mirroring — free, works from M2.** System mirroring (Control Center →
   Apple TV) shows the phone screen on the TV; zero app code, and the testing
   baseline. But the TV gets *everything* the phone shows (HUD overlay and
   all) — it is not the split.
2. **Video out — the real split.** The only supported way on iOS to show
   *different* content on each screen: the player's 3D view (chase camera
   first, cockpit interior later) is streamed as video the TV plays, while
   the phone keeps the HUD, tapes, and tilt controls. The YouTube/Netflix
   pattern — an `AVRoutePickerView` ("Cast") button + `AVPlayer` with
   `allowsExternalPlayback`.

Pipeline (thin iOS-only glue over AVFoundation — the layout sketch already
lists AVFoundation in the iOS assembly):

- SceneKit camera (chase first, cockpit interior when M5b lands) → Metal
  texture → `CVPixelBuffer` → `AVAssetWriter` (hardware H.264/HEVC, no
  B-frames for low latency) → `AVPlayer` fed through a custom
  `AVAssetResourceLoader` (no local HTTP server) → the Apple TV.
- Route state is observed; when routed, the app switches to **TV mode**: the
  phone layout becomes control-centric (bigger fire / calibrate / pause
  buttons — the player may be watching the TV while holding the phone as a
  stick), and the player view hides locally so the phone is pure HUD +
  controls.
- **Audio follows the picture to the TV (user decision, 2026-12-10).** The M4
  mix (engine / guns / warnings / radio) is tapped from `AVAudioEngine` and
  muxed into the stream (AAC), so sound and vision arrive in sync at the TV —
  routing video alone would leave engine audio leading the picture by the
  AirPlay latency. While routed the phone goes quiet and is pure HUD +
  controls; an optional "keep phone audio" settings toggle keeps a local
  monitor for players who want it. Unrouted, everything stays on the phone
  exactly as in M4.
- Quality presets: 720p / 1080p × low-latency (no B-frames, ~8–12 Mbps) /
  smooth. Hardware encode is real-time 1080p60 on any A-series chip.

Honest sensing holds: the TV camera is the player's own jet — the split view
leaks nothing the cockpit doesn't already show (decision #3).

Tests: the route state machine + TV-mode layout decisions live in the shared
`net10.0` library (CI-covered — the `MapSvg`/`MapView` trick again); the
encode pipeline and the actual AirPlay handoff are verified on-device.

Cost & dependency: ~3–5 days **on top of M5a** (the chase-camera view). The
cockpit interior (M5b) follows without touching the pipeline — it just feeds
a different camera. Encode + AirPlay adds ~0.2–0.5 s of TV latency; controls
are local, so the phone stays the source of truth for flying and the TV is a
slightly lagging spectator view. Same-Wi-Fi required.

## Post-v1 feature backlog

### Tier A — cheap wins (data/events already exist in Core)

Canonical entries for the shared Tier A items — encyclopedia browser, map
browser + picker (incl. the METAR live-weather hook), weather picker, ACMI
share, kill cam / battle recap, TTS radio chatter, quick-start generator,
mod folder + validator, time-of-day slider, controller remapping — are in
`frontend-shared-core.md`: the data assembly/logic is built once in
`Frontend.Shared`; iOS wires the UIKit UI (share via AirDrop/Mail/Files;
TTS via `AVSpeechSynthesizer`).

### Tier B — medium (new app features, small Core touch)

Canonical entries for the shared Tier B items — replay & ghost mode, AAR
timeline, leaderboards, battle video export, loadout editor, mission/
objective mode, squadron command layer, ACMI player, AI skill option, WSO
(Windows-first; iOS stays single-seat) — are in `frontend-shared-core.md`:
shared logic first, iOS UI second. iOS-specific:

- **Game controller support** — `GCController` (MFi/Bluetooth sticks) as an
  alternative to tilt; same command interface as the input-mapping lib, so
  it's a thin adapter.
- **Game Center leaderboards** — the canonical score + table logic (shared,
  `frontend-shared-core.md`); iOS wires Game Center.
- **Battle video export** — a file sink on the M6 `AVAssetWriter` pipeline
  (canonical shared entry): record the session, not just stream it.

### Tier C — big tracks

- **3D cockpit/chase view** — M5 above (SceneKit); the canonical view concept
  is in `frontend-shared-core.md`.
- **ACMI player** — shared entry in `frontend-shared-core.md` (ACMI parse +
  frame interpolation built once; iOS renders).
- **ARKit "canopy view"** — iOS-only novelty: the jet in the player's room
  through the camera.
- **Accessibility pass** — iOS-only: VoiceOver HUD labels, colorblind-safe
  threat palette, haptic alternatives for color-coded warnings; App Store
  hygiene.
- **On-device validation viewer** — shared matrix-data assembly
  (`frontend-shared-core.md`); iOS "balance lab" screen, reduced seed count.
- **Lockstep multiplayer** — shared Tier C entry in
  `frontend-shared-core.md` (deliberately deferred; async ghosts first).

### Recommended backlog order (after v1)

(Windows-first, 2026-12-10: the shared backlog items land on the Windows
frontend first — canonical entries in `frontend-shared-core.md`; iOS adopts
rather than rebuilds. The order below then applies to whatever iOS still
needs.)

1. **Replay & ghost mode** — highest leverage: unlocks sharing, async
   multiplayer, and kill cam; the input-log foundation is already in M1.
2. **Tier A bundle** (encyclopedia, map/weather pickers, ACMI share, recap,
   TTS) — cheap, high polish-per-hour.
3. **Tier B** (loadout editor, missions, commander mode, game controller).
4. **Tier C** as appetite allows; once the HUD version is fun: M5a (chase
   view) → M6 (AirPlay) → M5b (cockpit interior).

## Risks & notes

- **Signing**: free Apple ID provisioning works for device testing (7-day
  certs); a paid developer account only matters for TestFlight/App Store later.
- **Core Motion needs a physical device** — the Simulator has no motion data;
  the touch fallback covers Simulator play.
- **Async multiplayer is peer-shared files, not netcode** — the deterministic
  sim means no server is needed for "same seed + same inputs = same battle";
  a real online leaderboard would be the first feature needing a backend.
- **AirPlay needs Wi-Fi + a real TV** — same network as the phone; no
  Simulator testing (a test TV is confirmed available, 2026-12-10). Encode
  adds ~0.2–0.5 s of TV latency (the low-latency preset helps but can't
  remove it) — fly by the phone, watch the TV. Background playback (phone
  locked → stream keeps going) is unverified; likely needs the `audio`
  background mode + AVPlayer continuation — backlog until proven on-device.
- **AVFoundation/VideoToolbox bindings** — `AVPlayer`/`AVAssetWriter`/
  `AVRoutePickerView` ship with the .NET iOS workload, but the Metal →
  `CVPixelBuffer` blit glue may need a small Swift/ObjC shim (the same
  pattern as the M3 CoreMotion note). Spike it for a day before committing
  to the M6 estimate.
- **Warnings are errors repo-wide** (`Directory.Build.props`, 2026-12-10):
  the shared library and its tests must build warning-clean for Linux CI —
  fix or consciously suppress, never widen the setting.
- Rough total to a fun playable v1 (M1–M4): **about 1.5–2 weeks of focused
  work** standing alone — **~1–1.5 weeks** once the Windows frontend has
  landed first (M1 + the shared library's HUD math, synth, and cue mapping
  already exist; see `frontend-shared-core.md`). M5a (chase view) +
  M6 (AirPlay) + M5b (cockpit interior) are a separate track after v1; M6
  itself is ~3–5 days once M5a exists.

## Relationship to the Windows plan (sequencing, 2026-12-10)

The Windows/MonoGame frontend (`windows-cockpit-takeover.md`) lands **first**;
the canonical sequencing chain and all shared specs (M1, the `Frontend.Shared`
contract, HUD v1, tick loop, 3D concept, shared backlog) live in
`frontend-shared-core.md`.

- **Adopted from the shared core:** M1 + `.acrep` v2 input recording; the
  `Frontend.Shared` library (input mapping, HUD math, `WaveformSynth`,
  event→cue mapping, input-log format); the HUD v1 spec; the tick-loop
  contract; the shared backlog.
- **iOS-only additions:** CoreMotion tilt as a second `ManualInput` source,
  `AVAudioEngine`/`CHHapticEngine` playback bridges (incl. directional
  haptics), SceneKit 3D, and the AirPlay encode pipeline (M6 — the Windows
  monitor-viewports approach does *not* transfer; iOS still needs `AVPlayer`
  + `AVRoutePickerView`).
- **Two-consumer rule:** anything iOS adds to the shared library is designed
  for both frontends (contract in `frontend-shared-core.md`).

## Repo layout sketch

```
src/AirCombat.Frontend.Shared/   # net10.0 pure logic — contract + two-consumer
                                 #   rule canonical in frontend-shared-core.md;
                                 #   introduced by the Windows plan, adopted here
src/AirCombat.iOS/               # net10.0-ios thin app (UIKit, CoreMotion,
                                 #   CoreHaptics, AVFoundation/AVPlayer for
                                 #   AirPlay video out, SceneKit) — own sln,
                                 #   Mac-only
tests/AirCombat.Frontend.Shared.Tests/  # CI-covered unit tests for the above
```
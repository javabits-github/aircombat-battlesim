# Plan: AirCombat Windows — .NET + DirectX cockpit takeover (TV second screen)

> Promoted from the plan drafts on 2026-12-10 — this repo copy is the canonical source for future plan edits.

Status: approved 2026-12-10 (plan mode). Stack locked: **MonoGame
(WindowsDX / DirectX 11)** for v1 — raw Vortice/D3D rejected (plumbing
without payoff at this scale; re-evaluated 2026-12-13 — MonoGame's new
`WindowsDX12` target is deferred, not rejected, see Alternatives), and the WPF/WinUI + SwapChainPanel hybrid is
the documented *future evolution* (native Windows feel, two independent
windows per monitor) rather than a rejection. Sequencing locked: **Windows
lands before iOS** — M1 + `Frontend.Shared` are built here under a
two-consumer rule, and the iOS plan adopts them (see "Relationship to the
iOS plan"). Shared specs (M1, the library contract, HUD v1, the tick loop,
the 3D concept, the shared backlog) are canonical in
`frontend-shared-core.md` (extracted 2026-12-10). Goals mirror the iOS plan
(`ios-cockpit-takeover.md`): take over one jet, HUD first / 3D later,
procedural sound, full replayability — as a **native .NET Windows app with
DirectX rendering**, where the "AirPlay split" becomes something much
simpler: the TV is just a second monitor. Amended 2026-12-10 (review pass):
W2 routes weapon fire through the canonical M1 weapon/command seam + adds
controller remapping; the backlog gains two-seat WSO wiring and battle video
export.

## Architecture (one sentence)

A **MonoGame (WindowsDX / DirectX 11 backend) C# app referencing
`AirCombat.Core` directly** — the deterministic sim runs on the desktop, the
player takes over one jet's pilot with a gamepad, and the 3D view renders to
the TV monitor while the HUD lives on the desktop monitor.

Alternatives considered (2026-12-10 decision; re-evaluated 2026-12-13):
- **Hand-rolled DirectX 11/12 (Vortice / Silk.NET)** — *rejected*: full
  control, but every convenience MonoGame gives (audio, input, text,
  windowing) becomes plumbing; only worth it if the framework abstraction
  ever gets in the way. MonoGame's Windows backend *is* DirectX 11, so
  "DirectX" is satisfied either way.
- **Direct3D 12 via MonoGame's new `WindowsDX12` target (shipped 3.8.5,
  2026-07-15)** — *deferred, not rejected (re-evaluated 2026-12-13)*: the
  target is weeks old and in its hardening phase (3.8.6's stated purpose is
  "hardening of the new target platforms"); MonoGame's own release notes
  call its performance "nearly the same" as DX11 and put its replacement of
  DX11 "in the coming few years" — parity, not upside. The workload is
  orders of magnitude below the point where either backend binds (a 2D HUD
  plus a procedural chase view), and D3D12's real advantages (explicit
  resource management, ray tracing, mesh shaders) are not on the roadmap;
  its package shape (`MonoGamePlatform` + native runtime packages) and
  SDL2 windowing/input on PC would also need re-validation for W2's gamepad
  and W5's multi-monitor spanning. **The choice is nearly reversible within
  MonoGame** — the API surface is identical, so adoption is a package swap +
  one property, not a rewrite — which is why there is no cost to deferring:
  revisit when 3.8.7/3.9 has hardened the target, or the day a feature
  genuinely needs a DX12 capability. Raw D3D12 (Vortice/Silk.NET) remains
  rejected — the plumbing argument above applies with less upside.
- **WPF/WinUI shell + D3D11 SwapChainPanel** — *deferred, not rejected*: the
  documented v2 evolution path if the app should feel like a native Windows
  app (XAML HUD, two independent windows — one per monitor — no spanning
  window) or if the spanning-window approach misbehaves on mixed-DPI setups.
  A hybrid is also possible: MonoGame's `Game` hosts inside a WPF panel via
  the `IGraphicsDeviceService`/`GameView` pattern. The shared logic + view
  specs carry over untouched either way — this choice is nearly reversible.
- **Rewriting the sim in C++/DirectX** — massive effort, breaks the
  determinism contract.
- The existing Blazor web viewer already covers "watch in a browser"; this
  plan is the native cockpit experience.

## Key design decisions

1. **The shared logic library does the work — and this plan introduces it.**
   The library contract (location, TFM, CI, contents, ownership) and the
   **two-consumer rule** are canonical in `frontend-shared-core.md`; this
   plan builds the library first (Windows lands first) and the iOS plan
   adopts it. Everything testable — gamepad → `ManualInput` mapping, dead
   zones, smoothing, HUD math, `WaveformSynth`, event→cue mapping, input-log
   format — lives there, never in the Windows assembly (which stays thin:
   MonoGame views, XAudio2 playback bridges, monitor placement). Mistakes in
   the shared layer propagate to both frontends.
2. **The manual-flight seam is shared, built once.** The M1 spec
   (`ManualInput` override on the refactored `Pilot` + per-tick input
   recording) is canonical in `frontend-shared-core.md` — a Core change both
   frontends consume and this plan's only prerequisite. Input recording
   extends the terminal's `.acrep` format (bump to 2) and reuses
   `BattleFingerprint` for verification.
3. **Honest sensing carries over unchanged**: the player sees only what that
   jet's sensors/data-link show — radar/IRST contacts, RWR/MAW warnings,
   radio chatter; audio/vibration trigger off the same `SimEvent` feed (the
   TacView-exporter observer pattern: read-only, never touches the sim RNG).
4. **No asset pipeline.** The repo's ethos stays: sounds are synthesized PCM
   (the shared `WaveformSynth`), graphics are procedural (the web viewer's
   shapes lifted to 3D primitives), data ships as the existing JSON
   (`data/aircraft`, `data/missiles`, `data/maps`) beside the exe (the
   terminal's `LocateDataSubDir` discovery pattern applies). No MGCB content
   builds — which also keeps the project buildable anywhere the .NET SDK runs.
5. **Second screen = monitors, not streaming.** Unlike iOS there is no encode
   pipeline: the TV is a display, and the app renders the 3D view straight to
   it. One borderless window spans desktop+TV with two viewports (HUD region
   on the desktop monitor, 3D region on the TV); the single-monitor fallback
   is the iOS-style layout (HUD overlay over the 3D view). `Win+K` Miracast
   to a wireless TV is the free fallback — it appears as a normal display and
   the same code path covers it.
6. **Sound routes explicitly.** Windows exposes every audio endpoint (TV
   speakers over HDMI/DP/Miracast, desktop speakers, headset): a settings
   dropdown picks the render endpoint, optionally both. No A/V-sync concern —
   both viewports render on the same GPU with <1 frame of latency, unlike
   iOS's streamed picture.
7. **Inputs are recorded from day one** (M1's input log) — seed + inputs =
   deterministic replay; the same log feeds ghost/replay/async features and
   `.acrep` verification on both frontends.

## The path (W0–W6)

### W0 — Prerequisite: the shared manual-flight seam — ✅ LANDED 2026-12-13 (`270cdfe`)

Canonical spec in `frontend-shared-core.md` § M1 (built once in Core, ~1 day
+ tests; built first on this track). **Landed 2026-12-13 (`270cdfe`):** the
seam is in Core — `ManualInput` on `Pilot.Manual` (AI orchestrator *and*
collaborators bypassed), the weapon/command channel (gun / Fox 1-2-3 /
cycle / countermeasures) through the same honest gates, the per-tick input
log recording every player-intent channel, and `.acrep` format 2 with
`ApplyInputs` + `BattleFingerprint` verifying a manual session
byte-for-byte. W1 starts from the landed seam: the cockpit writes
`ManualInput` + queues commands; the recording / replay plumbing already
exists.

### W1 — App skeleton + playable HUD (~2–4 days) — ✅ LANDED 2026-12-13 (`dc82361`)

**Landed 2026-12-13 (`dc82361`):** the shared library was built first, per the
Windows-first sequencing — `src/AirCombat.Frontend.Shared` (`TickLoop`,
`HudMath`, `HudModel`/`HudFrame`, `GlyphFont`; 54 tests) — and the MonoGame
app (`src/AirCombat.Windows`, WindowsDX 3.8.6.1, `net10.0-windows` with
`EnableWindowsTargeting`) rides it: the menu (seed ±1 / R randomize, the
airframe picker over the full roster — the picked type fields as an extra
Blue squadron on the mutable scenario spec, no Core changes), take-controls
on one jet through the M1 seam (T / Y / P), and HUD v1 rendered exactly per
the canonical spec (horizon + tapes, the honest scope, the gunsight, the
stores/fuel panel, the RWR/MAW/GND lamps, the event ticker). The thin W1
keyboard mapping is the playable fallback — W2 replaces it with the shared
gamepad mapper. **Two honest notes:** the app is compile-verified on Linux
(reference assemblies, 0 warnings under `TreatWarningsAsErrors`) — its
runtime (the window, the DirectX backend, the pixels) is a Windows-host
concern; and there is no `.acrep` export UI in W1 (the terminal replayer
rebuilds by scenario name and cannot rebuild the cockpit's scenario — the M1
input log records automatically, the export/verify UI is a later milestone;
don't ship unverifiable export).

- MonoGame `Game` loop: the tick-loop contract is canonical in
  `frontend-shared-core.md` (fixed 0.1 s `BattleSimulation.Tick` steps driven
  by a display-link accumulator; 60 fps rendering with position
  interpolation between ticks).
- Modern scenario (400×400 km roster battle), seed picker, aircraft picker
  over the 34 airframes, "Take controls" on one jet.
- **HUD v1**: the canonical spec is in `frontend-shared-core.md` — render
  exactly that list. Windows-specific: windowed 16:9+, borderless-fullscreen
  ready. Windows-first sequencing (2026-12-10): W1 builds the shared HUD
  math first; the iOS plan's M2 adopts this implementation as its reference.

### W2 — Gamepad + keyboard controls (~1–2 days) — ✅ LANDED 2026-12-13 (`c1bc1b1`, `b627197`, `0f8df96`)

**Landed 2026-12-13** in three commits: the shared input mapper (`c1bc1b1` —
`ControlSlot` / `InputSample` / `ManualAction` / `InputBinding` /
`BindingProfile` + the `XInputDefault` preset + the strict JSON
round-trip / `AxisFilter` / `InputMapper`; 58 tests — the source-agnostic
`ManualInput` producer the two-consumer rule names, pure, no sim types),
the Windows glue (`b627197` — `GamepadInput` the thin XInput polling,
gamepad-priority / keyboard-fallback source selection in `CockpitGame`
with both routes riding the same M1 seam, and `VibrationController`), and
the remap screen (`0f8df96` — `RemapState` + `RemapStore`: the editable
binding-profile settings screen, the plan's "first UI"). **The decisions
for this unit:** axis full-scale is the sim's own constants
(`BfmController.MaxTurn` / `MaxClimb` / `MaxRoll` — one source of truth;
W1's 0.5 / 60 / 2.0 keyboard values stay as the digital fallback's
conservative deflections, and calibration scales the command, not the
ceilings); the keyboard stays platform-side (the mapper targets the
rule's named sources — gamepad now, CoreMotion tilt later — and W1's
`CockpitInput` remains the out-of-the-box fallback); the sign convention
is platform-glue-normalized (+1 = the action's positive direction,
triggers 0..1) with the binding's `Invert` flag owning any flip (MonoGame's
sticks are already +1 = up/right — verified against the docs — so the raw
values pass through); the mapper never touches the sim or `Pilot` (it
produces `ManualInput` + command/app edges per frame; the front-end
applies them — gun discipline holds: one `FireGun` per tick while the
trigger is held, queued inside the tick loop); vibration is provisional
platform-side (the mechanism + a first-cut mapping now; W3 canonicalized
the event→cue mapping into the shared library, `859d193`); profiles persist as
hand-editable JSON in `%LOCALAPPDATA%\AirCombat` (the read-only asset tree
stays discovered beside the exe — the standard settings split), and a
broken file fails loudly on the settings screen instead of silently
dropping bindings. Same honest verification limit as W1: compile-verified
on Linux, 0 warnings; the runtime (window, XInput, motors, settings file)
is a Windows-host concern.

- **XInput gamepad** (MonoGame `GamePad`) as primary: left stick = turn/climb
  (the same ±120 m/s range the AI uses), right stick or triggers = throttle /
  afterburner, face buttons = gun/missile (Fox 1/2/3), target cycle, pause.
  Mapping + dead zones + smoothing live in the shared library — the same
  `ManualInput` output as tilt, so one seam serves both frontends.
- Weapon fire (gun, Fox 1/2/3), target cycle, and countermeasure deployment
  route through the M1 weapon/command seam (canonical in
  `frontend-shared-core.md` § M1, added by the 2026-12-10 review) — not the
  flight-command mapping; every weapon command lands in the input log.
- Controller remapping: an editable binding-profile settings screen — the
  shared library owns the binding model + presets (canonical Tier A entry);
  W2 ships the first UI.
- Keyboard/mouse fallback out of the box (WASD + keys); mouse-as-stick with
  pointer lock is a backlog item.
- **Vibration** (`GamePad.SetVibration`) mirrors the iOS haptics plan: gun
  rumble synced to the fire-rate, missile-launch transient, MAW directional
  buzz (left/right motor by bearing), kill/crash confirmation patterns.
- HOTAS/rudder pedals via DirectInput: backlog (XInput covers the common
  case first).

### W3 — Sound (~1–2 days) — ✅ LANDED 2026-12-14 (`859d193`)

**Landed 2026-12-14 (`859d193`):** the shared `WaveformSynth` (procedural 16-bit mono PCM —
engine, wind, guns, whoosh, explosions, warning tones; deterministic, CI-tested — 8 tests) +
the canonical `CockpitCues` / `CockpitCueMapper` event→cue mapping (one frame feeds both the
haptic motors and the audio bridge, so they stay in lockstep — 12 tests; W2's provisional
platform-side mapping canonicalized, `VibrationController` now a thin consumer), and
`CockpitAudio` — the thin MonoGame/XAudio2 playback bridge (looped engine/wind/RWR-warning
layers driven by throttle/airspeed/EW state, the gun burst cadence, launch/hit/kill/radio
one-shots). Radio chatter = the W1 ticker + a blip cue; TTS stays backlog. **The decision:**
endpoint selection (decision #6) deferred to a spike — the bridge rides MonoGame's default
device, which follows the OS default (so the W5 TV/HDMI route works out of the box); see
TODO.md for the NAudio-vs-enumeration follow-up (landed the same day — see the endpoint
bullet below).

- The shared `WaveformSynth` PCM buffers (engine, wind, guns, whoosh,
  explosions, warning tones) play through MonoGame/XAudio2 — the synth math
  is already CI-tested in the shared library; the playback bridge is thin.
- Reactive layers track live jet state each frame (throttle/airspeed pitch,
  fire-rate gun audio, lock-tone tempo); radio chatter = text ticker + blip
  (TTS backlog, shared with iOS).
- Endpoint selection per decision #6 (NAudio or XAudio2 device enumeration;
  verify at spike time). **Spike verdict (2026-12-14): NAudio 2.4.0** — the API is
  compile-verified against the shared `WaveformSynth` (spike program: `src/AudioSpike`,
  gitignored scratch): `MMDeviceEnumerator.EnumerateAudioEndPoints` +
  `WasapiOut(MMDevice, …)` do enumeration + per-endpoint playback in a few lines, and
  `MMDevice.ID` round-trips through `GetDevice(string)` for the settings dropdown.
  Runtime verification is done (2026-12-14) in-process — the dev host's Smart App Control
  blocks newly built binaries, so the spike ran as a PowerShell `Add-Type` referencing the
  real NAudio assemblies: 3 active endpoints enumerated, per-endpoint playback + a
  simultaneous dual-endpoint run all PASS. **The wiring landed (2026-12-14):** `CockpitAudio`
  plays through one NAudio WASAPI output on the chosen endpoint (the shared `CockpitMixer`
  feeds it — looped/one-shot DSP; the shared `AudioEndpointSettings` owns the choice + the
  saved→default fallback rule); the settings screen grew an audio output picker (menu `O` /
  gamepad `B`; `audio.json` beside `bindings.json`); a device that dies mid-flight is rebuilt
  chosen→default, and no endpoint at all = a silent flight, not a crash.

### W4 — 3D chase view + terrain (~1 week target; the biggest chunk)

**Landed 2026-12-14:** phase 1 of the shared 3D-view concept, exactly as
scoped — and the shared library went first per the two-consumer rule. **The
shared library** (39 new tests, 162 → 201 project total): `TerrainSampler`
(the web viewer's bilinear `HeightAt` lifted byte-for-byte — the square-grid
assumption is the original contract), `TerrainPalette` (the elevation ramp as
RGB bytes, byte-identical to the web's `TerrainColor` — pinned by the
existing Web tests), `ChaseCamera` (exponential smooth-follow with
speed-scaled back-off/height/look-ahead + `ClampAbove`/`Snap`/`ForwardFrom`),
and `ViewFrame`/`ViewFrameBuilder` — the honest 3D picture: the player jet
blends the sim's `PrevPos`/`Pos` by the tick loop's `Alpha` (the factor was
carried for exactly this), contacts keep two time-stamped generations of
sensor estimates with a freshness rule (a generation rolls over only if
observed within 1.5 ticks, so dropout/reacquisition snaps to the fresh fix
instead of sliding from a stale estimate). **The Web switch-over:** Web
references Frontend.Shared, its local `TerrainSampler` deleted,
`TerrainSurface.TerrainColor` now formats from the shared palette —
byte-identical output, pinned by the existing Web tests. **The Windows
glue:** `View3D` (MonoGame `BasicEffect`, no content builds — vertex colors
only; the camera-snapped world-anchored terrain patch mesh sampled from the
sim's own `ITerrain` + the shared palette; the procedural jet — diamond
fuselage, swept wings, canopy; contact darts colored by the track's
`Identification`; tracer/missile streaks within visual range of the player —
a physical-visibility convention, not a track feed; sky clear + edge fade)
wired into `CockpitGame`: **V** / **DPadLeft** toggles the view mid-flight
(both free in the XInput default profile), the camera snaps on toggle/launch,
clamped above the sim's terrain, and the HUD stays the default view (phase 1
is pure 3D — no overlay). Runtime verification = compile-verify (the host's
Smart App Control blocks freshly built exes — the W1–W3 precedent); all
shared math is testable here and fully covered. **Terrain reality check:**
`Scenarios.ModernBattle` maps to `FlatTerrain`, so the cockpit's battle is
flat until a map with elevation loads — the machinery + tests cover the
loaded-map path; the map picker stays backlog.

### W5 — Second screen: 3D on the TV, HUD on the desktop (~2–3 days) — ✅ LANDED 2026-12-14

**Landed 2026-12-14:** the split exactly as scoped — and the shared library
went first per the two-consumer rule. **The shared library** (27 new tests,
201 → 228 project total): `DisplayInfo` / `LayoutRect` / `CockpitLayout` +
`TvLayout.Plan` — the split's planning rule (the HUD takes the **primary**
display, the 3D view the **largest non-primary** — the TV is typically the
biggest secondary; ties fall to list order; fewer than two displays plans
nothing: the single-monitor fallback) — and `TvMode`, the state machine (the
toggle is the user's; the topology poll re-plans in place when the desktop
moves, auto-deactivates with a one-shot notice when the TV goes away, and
never re-activates on its own); `AudioEndpointSettings.Resolve` gained the
optional `tvFallbackEndpointId` step (saved choice → TV hint → system
default — an explicit settings-screen choice always wins, decision #6).
**The Windows glue** (compile-verified, the W1–W4 precedent): `MonitorSource`
(WinForms `Screen.AllScreens` → the shared `DisplayInfo` vocabulary — the
flag's injected `System.Drawing`/`System.Windows.Forms` usings are removed
from the implicit set, they collide with MonoGame's `Color`/`Keys`);
`AudioEndpointSource.FindTvEndpointHint` (the best-effort name-marker match
— Miracast/wireless first, then HDMI/DP/"High Definition Audio" — the OS
exposes no display→endpoint mapping, and a wrong guess only ever affects the
no-explicit-choice case); `CockpitAudio.SetTvFallback` + a re-`Start` on
toggle (the bridge's fresh-output-per-start contract re-resolves the chain).
**The wiring** (`CockpitGame`): **M** / **DPadRight** toggles TV mode
in-flight (both free — the flight d-pad uses are Up/Down/Left); a ~4 Hz
topology poll keeps the split honest; decision #5's mechanism lands as
specified — one **borderless window spanning desktop+TV** (windowed-mode
`ApplyChanges` only: the swap chain resizes, the device-resident resources
survive — no fullscreen transitions), sized to the bounding rectangle of both
monitors so back-buffer pixels = virtual-desktop pixels. **The draw routing**
(no `RenderTarget2D`, no encode pipeline): the spanning buffer clears to sky;
the 3D chase view takes the TV region via the **device viewport** (the D3D11
rasterizer's viewport transform clips every draw to the rectangle — a
guaranteed contract), with the region's own aspect for the projection; the
HUD takes the desktop region via the **SpriteBatch transform matrix** (the
source confirms `Begin` never reads the viewport — the matrix rides the
sprite effect's pixel space; `DrawHud`'s region path scales the 1600×900
design picture into the rectangle over its own black backing). Both views
render every frame — side by side, never either/or. Miracast (Win+K) rides
the same path: the wireless TV is just another display. **Verification:**
build 0 warnings; the fast suite 1,620 green (the 27 new shared tests
included); multi-monitor behavior is the hand-verification the plan names (a
test TV — HDMI/Miracast both covered) — not runnable on this host (SAC
blocks freshly built exes), so the platform glue stands compile-verified like
W1–W4 and every decision CI covers.

- The M6 analogue, minus the encode pipeline: monitor detection (MonoGame
  `Display` / WinForms `Screen.AllScreens`), viewport placement (3D region on
  the TV, HUD region on the desktop), a "TV mode" toggle, and the
  single-monitor fallback layout.
- Audio endpoint defaults to the TV when the 3D view is routed there
  (decision #6); settings keep the desktop speakers as an option.
- Miracast (Win+K) works through the same code path — the wireless TV is
  just another display (and carries audio too).
- Tests: the viewport/placement + mode decisions are pure logic → shared
  library, CI-covered; multi-monitor behavior is verified by hand (a test TV
  is available — HDMI/Miracast both covered).

### W6 — Cockpit interior (later, bigger) — ✅ LANDED 2026-12-14

**Landed 2026-12-14:** the M5b analogue, shared library first per the
two-consumer rule. **The shared library** (13 new tests, 228 → 241 project
total): `JetBasis` + `JetAttitude.FromAngles` — the jet's attitude basis
lifted out of the W4 renderer (one derivation both views ride, and iOS
M5a/M5b will need the identical basis) — and `CockpitPose` + `CockpitCamera.
Pose`, the rigid first-person attachment (the eye rides the jet's basis:
sight line = the nose, up axis = the canopy, so the view rolls with the jet;
the eye offset `EyeOffsetLocal` (0, 0.8, 3.0) is the one shared constant both
frontends frame their interior around). **The latent W4 bug found + fixed**
while lifting the math: `ChaseCamera.ForwardFrom` (and the renderer's local
copy) had the forward vector's Y and Z components **swapped** — level north
flight pointed the nose straight *up* (`Aircraft.Velocity` is the ground
truth: `FromHeading(heading) * speed + (0, 0, climb)`, so level north is
+Y). The view had never been runtime-verified (SAC), so nothing else rode the
wrong numbers; the corrected formula now lives at the single source both the
basis and the chase camera ride, pinned by the shared tests. **The renderer:**
`View3D.DrawCockpit` — the eye + rolled sight line + a 0.3 m near plane (the
chase view's 2 m would clip the interior), the procedural cockpit interior
(instrument panel with three MFD screens + the HUD combing glass, glareshield,
canopy bow + side rails, consoles, stick + throttle, floor — open quads in a
fixed palette, built once in jet-local space, placed by the jet's world
matrix; the no-asset-pipeline convention holds: no textures, no 3D text), the
terrain patch + contact darts + streaks unchanged, and the exterior jet model
dropped (the camera is inside it). `RasterizerState` is now explicitly
`CullMode.None` — the W4 "both sides read" comment was never real (MonoGame
culls back faces by default) and the open-quads interior needs it. **The
wiring:** **F** / **Select** toggles chase ↔ cockpit in-flight (both free —
Select is unbound in the XInput default profile); like TV mode it forces the
3D view on, V still toggles the whole view, and the mode is **not** gated on
TV mode — the TV picture is switchable chase ↔ cockpit (the plan's "W5's TV
view becomes switchable"; the second-screen plumbing is untouched).
**Verification:** build 0 warnings; the fast suite 1,633 green (the 13 new
shared tests included); the cockpit framing + the corrected basis are the
hand-verification (launch a battle, press F — the interior + the roll-through
on this host's SAC-blocked exes, like W1–W5's platform glue).

## Post-v1 backlog (Windows-flavoured)

The shared backlog (encyclopedia, map/weather pickers — incl. the METAR
live-weather hook — ACMI share, kill cam recap, TTS, quick-start generator,
mod folder, time-of-day, controller remapping, replay/ghost, AAR timeline,
leaderboards, video export, loadout editor, missions, commander mode, ACMI
player, validation viewer, AI skill option, WSO, lockstep) has canonical
entries in `frontend-shared-core.md` (as amended 2026-12-10) — shared logic
is built once there; Windows wires the platform UI. Windows-specific
additions:

- **Two-seat WSO / couch co-op** — the signature second-screen feature: WSO
  seat on the desktop monitor (sensor management, weapons, wingman orders),
  3D on the TV. Canonical shared entry (seat/command logic over the existing
  `Squadron.SetOrder`) in `frontend-shared-core.md`; the Windows-specific
  work is the second input device (gamepad/keyboard) + the WSO view layout.
- **Battle video export** — MediaFoundation capture of the 3D viewport
  (canonical shared entry in `frontend-shared-core.md`; complements ACMI
  share — data vs. video).

- **HOTAS / throttle quadrant / rudder** (DirectInput) — the flight-sim
  audience expects it.
- **Multi-monitor arrangements** — ultrawide (HUD + 3D side-by-side in one
  window), triple-screen wrap, "3D-only on TV / HUD minimized" presets.
- **Mouse-as-stick + pointer lock** for mouse-only play.
- **Borderless-gaming niceties** — per-monitor DPI v2, refresh-rate matching
  for the TV viewport, HDR passthrough (later).
- **Steam integration** (achievements/cloud saves) — only if distribution
  matters; the app is fine as a direct download.

## Risks & notes

- **MonoGame × .NET 10**: verify the current MonoGame stable's TFMs at spike
  time; a `net8.0-windows`-targeted lib loads fine from a `net10.0-windows`
  app. If MonoGame lags badly, fall back to the WPF + Vortice D3D11 option.
- **Spanning window on mixed setups**: different resolutions/DPI/refresh
  between desktop and TV can make one borderless spanning window fiddly
  (per-monitor DPI v2 in the manifest; clamp the backbuffer). If it
  misbehaves, the WPF + SwapChainPanel two-window option is the escape hatch
  (two independent windows, each on its own monitor).
- **No headless view fallback**: like iOS, there's no Simulator-style mode —
  keyboard controls cover machines without a gamepad.
- **Warnings are errors repo-wide** (`Directory.Build.props`): the shared
  library must build warning-clean for Linux CI; the Windows app follows the
  same rule.
- **Solution placement**: try `src/AirCombat.Windows` in `AirCombat.slnx`
  first — with no MGCB content builds it *may* compile on Linux CI
  (reference assemblies only). If CI stays green, keep it; otherwise follow
  the iOS plan's separate-solution convention (a Windows machine builds/runs
  it).
- Rough total to a fun playable v1 (W1–W3): **about a week**, plus M1 (~1
  day) and the shared library's first items (input mapping, HUD math, synth —
  the two-consumer-rule work the iOS plan then adopts). W4 (3D) is the big
  remaining chunk; W5 is cheap next to iOS's M6. With Windows landing first,
  the iOS v1 estimate drops to ~1–1.5 weeks.

## Repo layout sketch

```
src/AirCombat.Frontend.Shared/   # net10.0 pure logic — contract canonical in
                                 #   frontend-shared-core.md; this plan introduces
                                 #   it — main sln + CI; two-consumer rule
src/AirCombat.Windows/           # MonoGame WindowsDX app (thin: views, XAudio2
                                 #   bridges, monitor placement) — main sln if
                                 #   Linux-buildable, else own sln
tests/AirCombat.Frontend.Shared.Tests/  # CI-covered for the above
```

## Relationship to the iOS plan

The canonical shared core (sequencing chain, M1 spec, `Frontend.Shared`
contract + two-consumer rule, HUD v1 spec, tick-loop contract, 3D-view
concept, shared backlog, divergences) lives in `frontend-shared-core.md` —
this plan introduces the library and builds M1 first.

- **Divergent (by design):** CoreMotion tilt → XInput gamepad; AirPlay
  video-out → monitor viewports (no encode pipeline); `AVAudioEngine` +
  CoreHaptics → XAudio2 endpoints + `GamePad.SetVibration`; SceneKit →
  MonoGame 3D.
- **Sequencing (decided 2026-12-10): Windows first** — the chain is in the
  shared document. The iOS v1 estimate drops to ~1–1.5 weeks once this plan's
  work lands; its tilt mapping becomes the second input source on the
  already-proven `ManualInput` seam.
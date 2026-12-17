# Cockpit realism plan (graphics + audio, 2026-12-14)

The first flight of the W1–W6 cockpit surfaced two felt gaps: the 3D picture
reads **flat** (unlit vertex colors, no anti-aliasing, no atmosphere), and the
audio reads **WWII-era** in a modern jet. This plan closes both, in repo
discipline: frontend-only (the golden holds by construction), no new
dependencies, no content builds, shared-first where the math is shared, and
hand-verification on real hardware for anything a host can't run (SAC).

The tracks are independent and touch disjoint files; Track A lands first (it's
the active complaint, it's contained, and it's CI-coverable), Track B second,
Track C gated on flying Track B.

**Status (2026-12-15): Tracks A + B landed; the hand-verification is the user's.**
Track A: A1 `40766f3`, A2 `8b8cc2c`, A3 `826a10f`; A4's docs landed with the same
day's edits. Hand-verification iteration 1 ran (two faults: the "choo choo" chug +
a too-prominent whine — both fixed, see the de-chug amendment under A1); iteration
2 is the user's. Track B: B1 `9fe5ed2`, B2 `1cc2369`, B3 `ed3e75e`, B4 `831cae1`,
B5 `7412905`, B6 = these docs; D4–D5 applied as recommended. Hand-verification
iteration 1 ran the same day: switching to the 3D view (or the cockpit) crashed
the app — B4's sky draws never applied their effect's pass (fixed `bcba061`, see
B6). A subsequent hand-flight surfaced a Core fault outside the plan's tracks — the
missile acquisition transient (a re-acquired missile veered one way then the other and
flew past the player; the cold seeker track's zero-velocity first fix, the PN law's
gain amplifying it into a wrong-way command) — fixed under its own unit `3f71dd2`
(CHANGELOG + validation-history); the plan's tracks are unaffected. The same
hand-verification work then surfaced two more Core fixes, also outside the tracks: the
**residual G-LOC** (the BFM maneuver channel was the one writer the G cap did not reach —
post-P6 blackouts were CombatSpread/Wingover-dominated, each riding the 13 g ceiling to a
blackout) — fixed as in-flight G moderation (`CapManeuverTurn` bounds the maneuver's turn
command by the pilot's G tolerance) — and the **mission-kill accounting bug** the reshuffle
surfaced (pre-existing since I1: a pilot/flight-controls loss recorded as a credited Kill
shoot-down while the event stream logged a Crash). Both re-derived the golden + both
cadences' pins mid-epoch, and re-derived the mutation check's zero-motor assertion (the
G-capped geometry closed the point-blank launch window the dead-weapon guard needed — the
matrix still fails 7 checks under the mutation, so the harness still detects the
regression). The full picture
grading — the knobs by eye, the MSAA + TV-toggle interaction,
the terrain character on a heightmap map — is the user's; D6 (Track C geometry vs.
knob tuning) is decided after that flight.

## Findings (the diagnosis)

### Audio — why it sounds WWII

The engine bed is the whole story; every other cue is era-neutral:

- **`WaveformSynth.Engine` is a pure 110 Hz triangle+saw "warm hum"** — one
  clean low harmonic series, no noise component, nothing above ~500 Hz. That
  timbre is a piston/radial drone. A modern turbofan is a **broadband low roar**
  (combustion + exhaust noise, ~50–250 Hz) **plus a high turbine whine**
  (blade-passing frequency, ~1–4 kHz). The current bed has neither character.
- **The pitch range is ±0.5 semitones across full throttle**
  (`CockpitAudio.MinEnginePitch`/`MaxEnginePitch`) — the bed is effectively
  constant-pitched. A real spool-up is a several-fold frequency rise, and the
  whine's *prominence* grows with power (compressor tip speed drives both the
  blade-passing frequency and its amplitude).
- **Afterburner is +0.12 gain** — barely audible. A real AB is a dramatic deep
  roar + crackle.
- The wind hiss, gun crack, explosion, launch whoosh, and radio blip all read
  fine for any era — **the engine bed is the sole culprit**.

### Graphics — why it reads flat

- **Unlit:** `BasicEffect` runs `LightingEnabled = false`; every surface is one
  baked `Scale(color, shade)` float. No light direction → no volume; terrain
  slopes and jet panels read as paper cutouts.
- **No MSAA:** no anti-aliasing anywhere — every terrain edge, jet silhouette,
  and canopy strut is a staircase. Usually the loudest "unfinished" cue.
- **No atmospheric depth cueing:** only the terrain patch's outer ring fades
  into haze; jets at 10 km render at full contrast against the sky.
- **Flat sky:** a single `SkyColor` clear, no gradient, no horizon band.
- **Boxy geometry:** the player jet is ~48 vertices of boxes; the cockpit is 18
  flat quads (Track C's territory — not this plan's first pass).

## Principles (what doesn't move)

- **No Core code touched** — both tracks are frontend-only; the golden is
  byte-identical by construction, no re-pin.
- **No new NuGet dependencies** — MonoGame + NAudio already ship in the
  Windows project; everything below builds on what's there.
- **No content builds, no textures** — `BasicEffect` stays. Custom HLSL
  shaders and real textures are **explicitly out of scope** (they break the
  no-asset-pipeline convention the W4/W6 renderer was scoped under — a separate
  decision, see Track C's footer).
- **Shared-first, two-consumer rule** — the audio work lands in
  `AirCombat.Frontend.Shared` (synth + mixer contract, CI-tested once); the
  Windows bridge stays thin glue. The graphics work is renderer-internal
  (`View3D` is Windows-only; the web viewer's SVG renderer is untouched).
- **Honest sensing holds at the pixel level** — lighting and fog are physical
  effects, not information; contact darts and labels stay strictly the
  sensor's picture.
- **Verification precedent (W1–W6):** build 0 warnings + fast suite green +
  hand-verification on real hardware (this host's SAC blocks freshly built
  exes — the platform half is compile-verified, the feel is yours to judge).

## Decision points

- **D1 — Engine-bed shape.** (a) Rebuild the single `Engine` buffer as a
  multi-component timbre (roar + whine baked together), pitched on the one
  rate axis; (b) split into **two loop layers** — `EngineRoar` (low-passed
  noise) + `EngineWhine` (blade-passing tone) — each with its own rate + gain
  curve. (a) cannot vary the components' relative prominence: resampling
  scales the whole spectrum proportionally. (b) is the only way to get a real
  spool-up feel (the whine scales ~linearly with RPM while the roar scales
  less; the whine fades in with power). The mixer already models looped layers
  generically (per-layer rate + gain), so (b) costs an enum extension + bridge
  curves, nothing structural. **Recommend (b).** *Applied as recommended —
  landed (A1/A3): two loop layers, independent rate + gain curves.*
- **D2 — Afterburner treatment.** Gain-only boost on the roar (+ a slight rate
  deepening) vs a third "AB crackle" layer. **Recommend gain-only first; add a
  crackle layer only if the AB feels flat by ear** (one more loop buffer + one
  more enum member if so). *Applied as recommended — landed (A3): a gain-only
  roar boost (+0.25, clamped); no rate deepening in the first pass — if the AB
  feels flat by ear, the crackle layer (or a rate dip) is the follow-up.*
- **D3 — A prop bed for WWII airframes.** The roster spans 8 WWII props + 8
  cold-war jets + 20 modern; a jet bed under a Zero is as anachronistic as a
  prop bed under an F-16. **Resolved 2026-12-14 (user: yes) — and better than
  any sketch option: the field already exists.** `AircraftModel.Propeller`
  (bool, added with T4.2a for the constant-power thrust branch) already marks
  the airframe propeller- vs jet-driven, and the roster splits perfectly on it:
  **8 props (all WWII) / 28 jets** — verified across `data/aircraft`. The
  bridge reads the player's airframe's existing field at battle start: zero new
  data, zero name tables, zero Core changes (the no-Core-code principle
  survives — it only reads what the sim already carries). Props fold into
  Track A as A2/A3; the old 110 Hz `Engine` buffer turns out to have been a
  prop timbre all along — the new prop bed is its rightful descendant.
- **D4 — MSAA + device reset.** 4× via `PresentationParameters.MultiSampleCount`;
  W5's `ApplyChanges` (TV toggle, menu↔flight) recreates the back buffer — GPU
  buffers may be invalidated on a device reset. **Recommend: implement, then
  hand-verify the TV toggle with MSAA on; fall back to `PreferMultiSampling`
  or drop MSAA if the reset interaction is unstable.** (`View3D` may gain a
  rebuild hook — the buffers are already all rebuildable from their source
  data.) *Applied as recommended — landed (B2): 4× through the manager's
  `PreparingDeviceSettings` override (`PreferMultiSampling` would ask for the
  platform maximum, not 4×); the device clamps the request to the adapter's
  supported count. The source (GraphicsDevice.DirectX) shows the reset
  interaction is safe — the swap chain resizes in place while the sample
  description is constant and the D3D device is never recreated on a reset —
  so no rebuild hook was needed; the TV-toggle hand-verification stays (B6).*
- **D5 — Terrain water/snow placement.** `TerrainPalette` is **shared** — the
  web viewer rides it byte-identical and its tests pin the output. (a)
  Windows-side modulation in `View3D` on top of the sampled palette color — no
  shared change, web untouched; (b) a shared palette change (the web viewer
  changes too + its pins re-pinned). **Recommend (a)** — the web viewer is a
  stylized isometric map; water/snow there is a separate conversation.
  *Applied as recommended — landed (B5): the water/snow modulation lives in
  `View3D` (`TerrainCharacter`); the shared palette is untouched.*
- **D6 — Track C now or after hand-verification.** **Recommend after:** fly
  Track B first, then decide whether the geometry work is wanted (or whether
  different knobs — sun angle, fog density, palette — get most of the way).

## Track A — Audio: the engine bed — modern jet + era-correct props (shared-first; M, low risk)

### A1 — The synth: jet roar + whine (`WaveformSynth`) — S — **landed 2026-12-14 (`40766f3`)**

Two new loop buffers replacing `Engine` (retired as the *jet* bed — both
callers are in-repo; its timbre lives on in the prop bed, A2):

- **`EngineRoar(sampleRate, seed)`** — the low body: deterministic LCG white
  noise (the `Wind` pattern) low-passed into a ~50–250 Hz rumble, with a slow
  amplitude undulation (combustion instability texture, a few Hz). Loopable via
  the existing edge-fade helper.
- **`EngineWhine(sampleRate, frequencyHz ≈ 2000)`** the turbine character:
  the blade-passing tone — fundamental + a quiet higher harmonic, slight
  amplitude modulation for the "buzz". One loopable cycle (the `Engine`
  pattern's mechanics, different timbre).
- **Tests (`WaveformSynthTests`):** determinism, non-silence, loop lengths,
  bounded samples — plus the **spectral-character pins** that keep this from
  regressing back to a hum: the roar is low-frequency-dominant (low
  zero-crossing rate), the whine's energy concentrates near its native
  frequency (zero-crossing rate ≈ 2·f/sampleRate), and the whine's dominant
  frequency is **> 1 kHz** — the explicit "not a WWII hum" pin.

*As landed:* the noise beds loop via a **tail-into-head crossfade** (generate
count+fade samples, crossfade the extra tail into the head) rather than the
edge-fade helper — a fade-to-zero edge throbs once per loop on a loud bed. And
the roar's spectral pin is a one-pole analysis filter's **low-band energy
fraction** (≥ 75% below 500 Hz), not a zero-crossing rate: ZCR is a tone proxy
only — on filtered noise the residual ripple (loud after peak-normalization)
overstates it (the measured "equivalent tone" read ~1.5 kHz on a 140 Hz bed).
The whine's pin stays ZCR-based (a clean tone's crossings are exact): looped
16×, the dominant frequency reads ≈ 1.9 kHz, pinned to > 1 kHz. Both beds
peak-normalize, so the bed balance is the mix weights' job, not the filters'.

*De-chug amendment (hand-verification iteration 1, 2026-12-14):* the first
flight heard a "choo choo train" rhythm in the jet bed. Two structural causes,
both fixed: the roar's **periodic 4 Hz sine undulation (±18%)** is replaced by
an **aperiodic noise-driven wander** (2 Hz-lowpassed noise min/max-mapped to
±6% — nothing regular for the ear to lock onto), and the shared crossfade is
now **power-preserving** (blending two independent noise realizations halves
the power at w=0.5 — every noise bed carried a once-per-loop dip; the blend is
divided by its own RMS factor). The roar's low-pass now actually applies the
two cascaded poles its constant's comment always promised. The bigger chuff
source was **Wind**: W3's fade-to-zero edges looped it with a ~2 Hz dropout
toward silence (measured: quietest 10 ms window at 54% of the middle's level)
— Wind is rebuilt on the power-preserving crossfade (RC-derived cutoff),
`ApplyEdgeFade` is deleted (a demonstrated loop defect — the iOS bridge must
not inherit it), and the wind test's edge-fade assertion becomes a
no-seam-dropout pin (old buffer 0.54, new 0.91, threshold 0.7). The whine's
"high pitch that didn't belong" is the Windows-side demotion (gain 0.03→0.22,
base 1.6 kHz — a co-lead tone where a faint character belongs).

### A2 — The synth: the prop bed (`WaveformSynth`) — S — **landed 2026-12-14 (`8b8cc2c`)**

- **`EngineProp(sampleRate, seed)`** — the WWII piston + prop character, baked
  into one loop buffer (the chop is timbre, not a playback parameter): the
  low drone lineage of the old `Engine` buffer (a ~100 Hz saw/triangle body)
  **plus** amplitude-modulated propeller chop (a ~10–20 Hz envelope over a
  band-limited noise component — the piston-firing/blade-passing "putt-putt")
  and a touch of exhaust roughness. One loopable buffer, edge-faded.
- **Tests:** determinism, non-silence, loopable length, bounded samples — plus
  the **chop pin**: a slow amplitude envelope of the buffer varies measurably
  across its length (the AM is really in there), and the spectrum stays
  low-dominant (a prop, not a whine).

*As landed:* the chop envelope is a sin-squared at 12 Hz spanning 0.2..1.0 (a
deep putt-putt; whole chop cycles per second, so the loop stays seamless), and
the chop pin's analysis window is **20 ms — well inside one ~83 ms chop
period** (a 40 ms window would average half the envelope away and read no
chop); the low-dominance pin is the A1 low-band energy fraction, ≥ 60%.

*Throatiness amendment (hand-verification, 2026-12-14):* the bed read too
clean — "more throaty" asked. Throatiness lives in the exhaust's low-mids:
a **200/300 Hz throat** (2nd/3rd harmonics, whole cycles per second so the
loop + chop stay untouched) joins the body (rebalanced: sub 0.28, saw 0.40,
triangle 0.24, throat 0.18 + 0.10, body weight 0.6→0.55); the **exhaust rasp
doubles** (weight 0.10→0.20) with its low-pass dropped 900→600 Hz (rasp, not
hiss); the chop noise rides 0.35→0.40. Pins re-measured: chop swing 4.87→
4.96×, low-band fraction 0.90→0.89 (still far above the 0.6 pin — the rasp's
weight is the point).

*Slow-chug amendment (hand-verification, 2026-12-14):* the chop read too fast —
baked at 12 Hz, the bridge's rate scaling (0.85→1.35) put the perceived chug at
10.2→16.2 Hz, a flutter where a piston's putt-putt reads slower and heavier.
`PropChopHz` 12→8 (whole cycles per second — loop + envelope stay seamless;
perceived range 6.8→10.8 Hz). The chop pin's shape is unchanged (the 20 ms
window still sits inside one ~125 ms period); swing 4.96→5.00×.

### A3 — The layers + per-airframe selection (`CockpitAudioLayer`, `CockpitAudio`) — S–M — **landed 2026-12-14 (`826a10f`)**

- **`CockpitAudioLayer.Engine` splits into `EngineRoar` + `EngineWhine` +
  `EngineProp`** (all looped; `IsLoopLayer` updated; `CockpitMixer` itself is
  unchanged — the loop machinery is generic). `CockpitCues` /
  `CockpitCueMapper`: unchanged — `EngineThrottle` + `Afterburner` already
  carry everything the curves need (props never light the AB cue — no AB in
  the era-appropriate flight model).
- **Selection (D3's payoff):** the bridge loads all three buffers at ctor; a
  battle-start hook sets the engine class from the player's airframe's
  **existing** `AircraftModel.Propeller` field (`CockpitGame` passes it where
  it already calls `CockpitAudio.Start`). Zero new data, zero Core changes.
- **`ApplyEngine` drives two curve sets:** jets — roar: rate ≈ 0.85 → 1.25,
  gain 0.15 → 0.9 (+ the AB boost, D2); whine: rate ≈ 0.7 → 1.6 (the steeper
  curve — the whine scales with RPM while the roar doesn't), gain faint at
  idle → prominent at power. Props — the single bed: rate ≈ 0.85 → 1.35 (RPM),
  gain 0.2 → 0.95, no AB branch. The exact constants are tuning knobs,
  finalized by ear on real hardware (the plan's hand-verification step).
- **Tests (`CockpitMixerTests`):** the new layers enforce the loop kind; the
  existing loop/one-shot contract is unchanged.

*As landed:* the selection hook is `CockpitAudio.SetEngineClass`, called from
`CockpitGame.LaunchBattle` with `_battle.PlayerJet.Model.Propeller`; the AB
boost is the +0.25 gain constant (D2); the curve constants are named consts in
`CockpitAudio` (the tuning knobs the hand-verification finalizes by ear).

### A4 — Docs + hand-verification — XS — **docs landed; hand-verification iteration 1 done (2026-12-14), iteration 2 is the user's**

CHANGELOG, `docs/status.md`, `frontend-shared-core.md` (the audio section),
AGENTS.md (the shared-library row's synth description), this plan marked.
**Hand-verification (yours), both eras:** (1) a modern jet — idle → takeoff →
AB sweep on the throttle: the spool should be audible (whine rising and
growing), the AB should land as a deeper roar, and the RWR/wind layers should
still sit correctly on top; (2) a WWII scenario (the Zero or Bf 109) — the
chug should read as a prop, distinct from the jet bed.

*As landed:* AGENTS.md needed no change — its shared-library row describes the
synth era-neutrally ("synthesis"), still accurate.

*Hand-verification iteration 1 (2026-12-14, the user's first flight):* two
faults reported — the jet bed "sounds like a choo choo train" + "a high pitch
that didn't seem to belong". Both diagnosed and fixed the same day (the
de-chug amendment under A1 above; the whine's Windows-side demotion): the
chug was the wind layer's fade-to-zero loop seam (~2 Hz dropout) + the shared
crossfade's midpoint power dip + the roar's periodic 4 Hz sine; the high pitch
was the whine spooling to ~3.2 kHz as a co-lead. **Iteration 2 (yours):** the
same two-era sweep on the de-chugged bed — the throttle spool + AB depth in a
modern jet, the chug in a Zero/Bf 109.

**Verification (as landed):** build 0 warnings; **+6 tests** (Frontend.Shared
241 → 247 — the character pins came out leaner than the estimate: determinism
+ length + spectral character per bed, one loop-kind test for the trio); Core
1,123 + MapGen 37 green; the Terminal + Web test legs are **host-blocked**
(Smart App Control `0x800711C7` on freshly rebuilt unsigned assemblies —
environmental, fails identically on the clean tree; CI's clean runner is the
gate). No Core code touched — the golden holds by construction.

## Revisit backlog (open questions, not scheduled)

- **Real engine sound samples (2026-12-14, the user's question).** Could the
  beds be actual recordings instead of synthesis? Technically yes with no code
  surgery — `CockpitMixer.LoadLoop` takes any `short[]`, and the synth beds are
  just one source among equals. Three gates decide whether it's worth it:
  **(1) Licensing — the hard gate.** Recordings are copyrighted; only
  CC0/public-domain sources (some Freesound engine/propeller recordings) or
  self-made recordings qualify. CC-BY works with a credits line; the BBC
  sound-effects library's non-commercial term does not. **(2) Delivery.**
  Windows: files beside the exe (the data-JSON pattern — raw PCM or WAV, no
  MGCB content builds needed); Web: embedded resources against the Pages
  bundle budget (~176 KB per second of mono 44.1 kHz 16-bit per bed). The
  loader itself could live in the shared library (pure net10.0 over byte
  arrays); only the byte source differs per frontend. Determinism is safe —
  samples are static data, so the golden contract is untouched.
  **(3) The rate-scaling timbre.** The spool/AB ride playback rate; resampling
  a recording shifts its timbre (chipmunk at high rates). Realistic options:
  narrow the rate range, layer several samples per RPM band with crossfades,
  or a **hybrid** — a sample base bed for character + the synth layers for the
  spool/AB transitions (the likely landing spot: the synth earns its keep
  exactly where recordings can't follow). Size the effort as a Track-A-scale
  unit once the licensing question is answered.
- **Per-airframe (really: per-engine) samples (2026-12-14, the user's
  follow-up).** Today one bed fits a whole class: all 8 props share `EngineProp`,
  all 28 jets the roar + whine pair — selected off the existing `Propeller`
  field. Per-airframe sound is feasible and cheap at runtime (the cockpit
  voices exactly one jet: load that airframe's bed(s) at battle start, class
  default stays the fallback — no all-fleet layering, memory is trivial). The
  refinement: the honest unit is the **engine type**, not the airframe — an
  F4U and an F6F share one R-2800 and should sound alike, so the catalog is
  per-engine (a `data/sounds/` family in the missiles'-as-data spirit) and
  airframes *name* their engine's sound, the way they name their missiles.
  Two delivery shapes: (a) an optional `EngineSound` field on `AircraftModel`
  (the consistent data-driven home — but a Core touch; the field is audio-inert
  and null-defaults, so the golden holds by construction, yet it crosses the
  "frontend-only" line this track has kept); (b) a frontend-side airframe→sound
  catalog (zero Core changes, but the mapping lives away from the airframe
  data). The asset math improves with the engine grouping (distinct engines
  ≪ 36 airframes); the Web bundle concern stays (ship a subset, or skip
  samples on the web front-end). The rate-scaling gate applies per bed as
  before — the hybrid shape survives intact.

## Track B — Graphics tier 1: lighting + atmosphere (renderer-internal; M, medium risk)

All of it lives in `View3D.cs` + a line or two in `CockpitGame.cs`. The shared
library, the sim, the HUD, and the web viewer are untouched.

### B1 — Normals + the sun (`BasicEffect` lighting) — M — **landed 2026-12-14 (`9fe5ed2`)**

- Terrain normals from finite differences of `HeightAt` (the same bilinear
  math the physics rides); jet + cockpit face normals (flat quads — trivial).
- Buffers move `VertexPositionColor` → `VertexPositionNormalColor`;
  `EnableDefaultLighting()` + one `DirectionalLight0` (a fixed sun — direction
  and color are named constants, the tuning knobs) + `AmbientLightColor`.
- **Cockpit mode:** a point light at the eye (BasicEffect carries one) — the
  interior reads without the sun; the sun still shapes the terrain through the
  canopy.
- Result: slopes catch light and shadow, jets get volume, the scene stops
  reading as cutouts. This is the biggest single realism jump available.

*As landed (2026-12-14):* the rig is one `DirectionalLight0` sun + a sky
ambient, but the plan's two load-bearing assumptions did not survive
MonoGame 3.8.6 (verified by reflection against the shipped assembly + the
`BasicEffect` shader source):

- **There is no point light.** `BasicEffect` carries exactly three *directional*
  lights (`DirectionalLight0/1/2` — no point/spot in the type or the shaders),
  so the cockpit's "point light at the eye" is impossible. The substitute is the
  ambient: `AmbientLightColor` a cool sky blue that keeps the interior and
  shadowed faces readable; the sun still shapes the terrain through the canopy.
  Interior readability becomes an eye judgment — B6's hand-verification grades
  the ambient value.
- **The vertex type is `VertexPositionColorNormal`** (position + color + normal,
  28 B) — the plan's `VertexPositionNormalColor` does not exist.

The lit+vertex-color shader multiplies the computed light by the vertex color
(albedo), so the jet's baked fake shade is retired (`Scale` deleted): vertex
colors are pure albedo, real normals do the shading. `EnableDefaultLighting()`
is skipped — it installs a three-light key/fill/back rig to narrow back down;
the properties are set directly and lights 1/2 stay off, pinning the cheap
`oneLight` shader path. `DirectionalLight.Direction` points *from the light
toward the scene* (the shader computes `dot(-Direction, N)`), so the rig feeds
it `-SunDirection`.

Normals: terrain = central finite differences of `HeightAt` over one cell (the
bilinear ground the physics rides); jet / darts / cockpit = flat face normals.
The jet model's winding is arbitrary (authored culling-off), so its face normals
are flipped to face outward (radially off the fuselage axis for the diamond, up
for the panels); the dart octahedron likewise flips outward off its center; the
cockpit quads flip toward the eye (`CockpitCamera.EyeOffsetLocal`) — every
surface the pilot sees is the side that gets lit.

**The emissive path** (not in the plan): tracers / missile streaks *and* the
cockpit's MFD screens + HUD combing glass are self-lit and draw unlit on a
second `BasicEffect` (lighting off) — the lit rig's input layout needs normals
the line buffers don't carry, and under the lights the screens would read as
muddy ambient-only albedo. The screens keep their exact W6 look on the unlit
path (a small `_cockpitGlowBuffer`, drawn under the same jet world matrix). The
named knobs: `SunDirection` / `SunColor` / `AmbientColor` / `Sheen` — B6's
hand-verification grades them by eye.

### B2 — MSAA (D4) — XS — **landed 2026-12-14 (`1cc2369`)**

`PresentationParameters.MultiSampleCount = 4` (the supported count falls back
gracefully), applied through the existing `ApplyChanges` paths. The
device-reset interaction (W5's TV toggle) is the risk — `View3D` gains a
rebuild hook if needed (all its buffers are rebuildable from source data).

*As landed (2026-12-14):* the count rides the manager's documented override
path — a `PreparingDeviceSettings` handler sets
`GraphicsDeviceInformation.PresentationParameters.MultiSampleCount = 4`
(`MsaaSampleCount`), and the event fires at device creation *and* on every
`ApplyChanges`, so the existing W5 paths carry it with no new plumbing.
`PreferMultiSampling` is the wrong knob for the plan's 4×: the manager source
shows it asks for the **platform maximum** (32 at creation, clamped later),
not a fixed count. The graceful fallback is the device's own:
`CreateSizeDependentResources` clamps through `GetClampedMultisampleCount`
(power-of-two round-down, capped at `CheckMultisampleQualityLevels`' max) —
an adapter that cannot do 4× gets the highest count it supports.

The D4 device-reset risk resolves from the WindowsDX source
(`GraphicsDevice.DirectX.cs`): `ApplyChanges` → `GraphicsDevice.Reset` →
`CreateSizeDependentResources` rebuilds the swap chain **only when the sample
description changes** — otherwise `ResizeBuffers` runs in place — and the D3D11
device itself is never recreated on a reset, so device-resident resources
(View3D's buffers + effects, the HUD batch) survive either branch. MSAA is
constant across resets (the handler re-asks for 4 every time; the clamp is
idempotent), so the TV toggle always takes the in-place branch — **no rebuild
hook needed**. Nothing in the app creates render targets (the HUD is a
SpriteBatch, View3D draws direct), so the MSAA back buffer is transparent to
both. Hand-verification of the TV toggle with MSAA on stays the user's (D4 +
B6).

### B3 — Fog baked into vertex colors — S — **landed 2026-12-14 (`ed3e75e`)**

Distance → `SkyColor` lerp in every per-frame builder (terrain patch, jet +
darts, streaks): the patch's existing rim-haze extends to everything, so
distant jets melt into the horizon instead of popping at full contrast.
Caveat noted honestly: BasicEffect has no fog stage, so fog is modulated by
the lighting — with a gentle sun that's invisible. The cockpit interior is
exempt (it sits < 2 m from the eye).

*As landed (2026-12-14):* two helpers carry the haze — `FogFactor` (the
squared knee of distance over `FogFarM`, clamped; `FogFarM` = the patch's
half-extent, 24 km — tied to the geometry because that is where the rim must
be fully sky for the hard patch edge to stay hidden) and `Fogged` (the albedo
lerped toward `SkyColor`). Every per-frame builder rides it: the terrain patch
per vertex, the jet + each dart one factor per object (they are ~15–18 m —
the haze is uniform over them), the streaks per vertex. The cockpit interior
+ its emissive screens stay exempt, per the plan.

The anchor is the **viewer's eye**, not the player: the chase view fogs from
the chase camera, the cockpit view from the eye (`CockpitCamera`'s
`pose.Position`); the streaks' *draw gate* stays player-anchored (physical
visibility from the jet — a rendering convention from W4, unchanged).

One correction rides along, honestly: the W4 edge fade measured Chebyshev
distance from the **patch center** — but the patch origin snaps to the
camera's cell, so the camera rides the patch's **corner**, and the old fade
hazed the ground near the camera while clearing the mid-distance, inverted
from real fog. Camera-anchored, the knee points the right way (sharp near,
hazy far) and the rim — ≥ 48 km out from the corner — clamps to fully fogged
everywhere, so the seam stays hidden exactly as W4 intended.

The plan's caveat stands and grades B6's hand-verification: with no fog stage
in `BasicEffect` the haze modulates the albedo and the lit result inherits the
light rig — on flat ground B1's rig sums to ≈ white (ambient 0.28–0.40 + sun
diffuse ≈ 1.0), so a fully hazed rim reads ≈ the clear sky; on sloped faces
the haze picks up the face's shading. Darts past the reach melt fully out —
the HUD keeps the tactical picture (fog is a rendering convention; the frame
it reads is untouched, so honest sensing holds by construction).

### B4 — Sky gradient + sun disk — S — **landed 2026-12-14 (`831cae1`)**

A zenith→horizon gradient dome (a few triangles, vertex colors, drawn first)
replaces the flat clear; an optional sun disk aligned with B1's sun direction.
The horizon line finally reads.

*As landed (2026-12-14):* both pieces ride existing machinery — no blend
states, no shaders, `BasicEffect` stays. The dome is a UV sphere around the
camera (35 km radius, inside the 40 km far plane so it never clips; 32×16
segments, 561 vertices), vertex colors the gradient, drawn first on the
unlit effect under a per-frame translation world matrix (built once, local
space). The sun disk is a two-ring fan (hot core → warm glow → the dome's own
color at the sun's elevation — a seamless rim) in the plane perpendicular to
B1's fixed `SunDirection`, at 0.9 × the dome radius — inside the shell, so
the depth test keeps it in front with no blend state. Angular radius 1.5°
(`SunDiskAngularRadiusDeg`); the horizon stays `SkyColor` and the gradient
deepens to `SkyZenith` — both named knobs, B6 grades them by eye.

One coupling B4 forced, honestly: with a gradient sky, B3's flat-`SkyColor`
fog target would leave fully-fogged darts as visible pale blobs against the
deeper blue behind them. `Fogged` now takes the object's direction and targets
`SkyAt(direction)` — the dome's own color at that elevation — so a fully hazed
object matches the sky behind it exactly. At the horizon `SkyAt` is
`SkyColor`, so B3's picture and the terrain/sky seam are unchanged; the fog's
shape (the squared knee, the camera anchor) is untouched.

The cockpit view rides the same dome from the eye (`CockpitCamera`'s pose),
so the horizon rolls and pitches with the jet; the interior + its emissive
screens draw over it by depth, exactly as W6 had them. The clear color stays
as a guard under the dome (and the menu's picture is untouched).

*Amendment (2026-12-15):* the dome + disk draws as landed never applied their
effect's pass — the first flight crashed the app on either view's first 3D frame
(the device kept the previous frame's shader bound; the sky buffers carry no
normals, so the input-layout match failed). Fixed `bcba061` — see B6's
iteration-1 note.

### B5 — Terrain character (D5) — S — **landed 2026-12-15 (`7412905`)**

Windows-side modulation in `View3D` on top of the sampled `TerrainPalette`
color: water tint below sea level, snow desaturation at high elevation.
Islands read as islands, mountains read as mountains — with the shared palette
(and the web viewer) untouched.

*As landed (2026-12-15):* D5(a) applied as recommended — `TerrainCharacter`
modulates the sampled ramp inside `View3D`; `TerrainPalette` and the web viewer
are untouched (byte-identical, pins intact). Order in the builder: ramp →
character → fog (the fog rides the modulated albedo); normals unchanged, so
snow slopes still catch the sun and the flat seabed reads as a flat water
sheet.

**Water** (h ≤ 0): the ramp's near-black navy sea stop (the web viewer's
stylization) reads as a void from the air — the 3D view paints water its own
blue instead: `WaterShallow` (58, 116, 156) → `WaterDeep` (24, 68, 108) over
`WaterFullDepthM` (100 m). The real maps' seas are 0 to −9 m deep (SRTM clamps
the seabed), so they read near-uniform shallow — the depth ramp is for
robustness on deeper generated maps. The h = 0 shoreline cells (Stockholm /
Incheon clamp the sea to exactly 0) get water too; the palette's sharp 0→1 m
coastline step survives as the land/water boundary.

**Snow** (h ≥ `SnowLineM` = 1500 — the palette's own peak stop): a knee over
`SnowFadeM` (800 m — full snow at 2300 m) blends the peak gray toward a cool
snow white (236, 240, 246). The plan's "desaturation" lands as that blend —
brightening + desaturating the peak gray, the standard snow read. The
0 < h < 1500 band is the shared ramp, untouched (the palette's own mountain
transition stays). What lights up on the data: venice-lagoon (1,107 cells over
1500, max 3,506 — a full white cap), gibraltar-strait (69 cells, max 3,218),
gulf-of-corinth (42 cells, max 2,102 — ~75% snow); english-channel / incheon /
stockholm / hills / samos have no snow band, and ridge touches exactly 1500
(t = 0 — no visible change). Float-elevation maps (samos) ride the same path —
no integer assumption anywhere.

Named knobs for B6's eye: `SnowLineM`, `SnowFadeM`, `WaterFullDepthM`,
`WaterShallow`/`WaterDeep`/`SnowColor`.

### B6 — Docs + hand-verification — XS — **docs landed 2026-12-15; the whole-track hand-verification is the user's**

Same doc set as A3. **Hand-verification (yours):** chase + cockpit + TV split
(MSAA + the reset interaction), terrain character visible on a heightmap map,
the sun angle/fog density/sky gradient + sun disk/terrain water + snow judged
by eye (they're named constants).

*Hand-verification iteration 1 (2026-12-15):* the first flight crashed the app —
switching to the 3D view (V) or the cockpit (F) died immediately, on both. B4's
fault: the sky dome + sun disk were the only draws in `View3D` that set the
effect's matrices without calling `pass.Apply()` — and `Apply()` is what binds
the effect's shaders (BasicEffect pushes its matrices there too). The device kept
the previous frame's shader bound — the HUD's sprite shader on the first 3D frame,
B1's lit rig from the second on — while the sky buffers carry no normals: MonoGame
derives the D3D11 input layout at draw time from (current vertex shader, current
vertex buffer), the signature mismatch fails `D3D11CreateInputLayout`, and the
resulting `InvalidOperationException` was unhandled. Fixed `bcba061`: every draw
applies its effect's pass (the sun re-applies after its World change, the W6
pattern). Even without the crash, the missing Apply would have drawn the dome +
disk under stale matrices. The rest of the checklist is the user's.

*Hand-verification iteration 2 (2026-12-16):* the crash-free flight over the
default Modern battle showed sky and no terrain — and no clouds. Neither is a
renderer fault. The terrain: the Modern scenario's area is the flat prototype
terrain (`FlatTerrain` — every cell at sea level), which B5's water rule paints
as one uniform sheet — no relief, no coast, nothing to see — and the cockpit had
no map loading at all, though this checklist names a heightmap map. The fix
(`7484146`): `CockpitScenario` loads `data/maps/venice-lagoon.json` with
`Scenario.WithArea` — the terminal's `--map` call; the map is 400×400, the era
box's own size, so the placements scale 1:1 and the battle's geometry is
unchanged. The clouds: the sky is the gradient dome + sun disk by design — no
cloud system exists in any track (a revisit candidate, not a fault). The rest of
the checklist — terrain character on venice-lagoon (the lagoon's water, the
Alps' snow caps), the knobs by eye, the MSAA + TV-toggle interaction — is the
user's, now over real terrain.

*Hand-verification iteration 3 (2026-12-16):* the flight over venice-lagoon (code
`7484146`) showed the terrain **black** — the sky "just blue". Every CPU-side link
of the chain verifies clean, twice over: an offline repro of `EnsureTerrain`'s
vertex math plus BasicEffect's lighting math over the real map computes all 2,401
patch vertices sun-lit (dotL 0.71–0.80, luminance 130–200/255, zero black
vertices); the decompiled 3.8.6.1 confirms the ambient fold (`AmbientLightColor`
reaches the shader via `EmissiveColor` = ambient × materialDiffuse — not a
standalone constant) and the light convention (`dotL = -Direction · N`,
`Direction` = light→scene = `-SunDirection`, so flat ground reads +0.77);
`EffectPass.Apply()` self-heals the technique redirect; and the D3D11 input
layout is derived purely from the vertex buffer's declaration — a
NORMAL-carrying buffer under an unlit effect is safe (the extra element is
simply ignored). The fault, if any, lives GPU-side — unobservable from this
host. The diagnostic build (`6a54086`) ships the measurement and the dominant
fix candidate together: (1) **the bake** — `EnsureTerrain` folds the rig's sun +
ambient into the terrain's vertex colors (albedo × clamp(ambient + sun ×
max(0, N·sun), 0, 1) — the shader's own math; the faint sheen drops) and the
terrain draws on the unlit effect in both views — device-independent; if the rig
was healthy the picture is visually identical (the same numbers). The jet,
darts, and cockpit interior stay on the lit rig. (2) **The diagnostics** —
`view3d-diag.txt` beside the exe, one block per view on its first frame: the
terrain type (FlatTerrain = the pre-venice-lagoon build, HeightmapTerrain = the
current one), the patch's height range, the device + MSAA, both effects as
configured (technique, flags, material, ambient, lights, matrices), the draw
counts, and eight spread terrain vertices with the shader's own dotL — the exact
data the GPU receives. The file is the next flight's first read. The rest of the
checklist — the knobs by eye, the MSAA + TV-toggle interaction — is the user's.

*Hand-verification iteration 3, resolved (2026-12-16):* the diagnostic build's
file came back and overturned the GPU-side theory — **every sampled terrain
vertex read color `(0,0,0)`** while its normal and the sun term (dotL 0.77)
verified healthy. The GPU was faithfully drawing black data; the fault was
CPU-side after all, in two bugs: (1) **`LerpColor` truncated its own result** —
it lerped through `Vector3` (`Color.ToVector3` normalizes to 0–1) and cast the
0–1 components back to byte, so every call truncated to `(0,0,0)`. Everything
downstream of that first lerp was black: the terrain's water + snow (B5), the
fog's sky target (`SkyAt`), the dome's own gradient. Fixed to a byte-space lerp
(the shared palette's truncating arithmetic); the iteration-3 bake comes out
with it — the fault was never GPU-side (the jet/darts/interior ride the same lit
rig in the same flight and were never reported black), so B1's design stands:
the terrain draws on the lit rig again. (2) **The sky dome + sun disk buffers
were never uploaded** — `BuildSkyDome`/`BuildSunDisk` fill the CPU arrays, but
no `SetData` reached the GPU buffers: zeroed buffers, every vertex at the
origin, degenerate triangles, nothing drawn. The "sky" of every flight since B4
was the flat clear color — which is exactly what both reports described ("sky
and no terrain", "sky is just blue": flat, no gradient, no sun disk). Both
builders now `SetData` (`2507d3b`). The diagnostics stay for one confirmation
flight (the vertex samples should now read colored), then come out; the rest of
the checklist — the knobs by eye, the MSAA + TV-toggle interaction, the terrain
character (now that it can be seen: water blue, snow white) — is the user's.

*Hand-verification iteration 4 (2026-12-16):* the screenshot after the fix
showed the renderer working — the gradient dome on screen at last, the terrain
drawing — but "everything seems to be a shade of blue". Not a rendering fault:
a **tuning** fault, and the first true eye-grading of B3's knob. The jet spawns
at 8 km altitude and the camera looks near-horizontal, so the ground the frame
shows is 20–30+ km away — while the fog completed at the patch's half-extent
(24 km): every visible vertex came out 70–100% sky color. The olive lowland
(72.8% of the spawn patch) and the lagoon's blue blended into the sky before
reaching the eye; the lagoon is flat (−6.7 .. 232.5 m over the patch), no
relief to punch through the haze. Fixed (`7333f81`): `PatchCells` 48 → 80 (the
patch is 80 km wide, its half-extent — and the derived `FogFarM` — 40 km,
exactly the far plane; the squared knee stays, so 8–25 km reads at fog
0.04–0.39, the horizon stays hazy, and the rim sits exactly at the clip plane:
fully hazed, never a seam, in any direction), and the patch **centers on the
camera** (the corner anchor left the south-west quadrant empty — flying that
way the ground vanished at the camera). The diagnostics' vertex samples derive
from `PatchCells` now. What the eye should grade next flight: the lagoon's
water blue near the coast, the olive lowland reading as land, the horizon
hazing into the dome — and note the spawn sits deep in the lagoon: the nearest
≥ 1500 m terrain is 95.7 km off (and the nearest > 300 m terrain 48 km), so
the patch at the spawn carries water + lowland only; the snow knob grades on
the flight toward the Alps, not from the ramp.

*Chase framing (2026-12-16):* "the jet is barely visible" — and the math
showed why: at cruise the slot (~100 m astern) **and** the exponential
follow's steady-state lag (v/stiffness ≈ 83 m at 3/s) stack to ~180 m, where
the 13.6 m wingspan is a ~4° dot (~5% of frame). The shared `ChaseCamera`
tightens: stiffness 3 → 6/s (lag ~42 m), back-off → 20 + 0.055·v, up →
6.5 + 0.016·v, lead → 0.15·v — effective cruise gap ~75 m, the jet ~2.4×
larger on screen. Tests re-pinned (the qualitative contract unchanged). The
eye grades the framing next flight; if it reads too tight or loose, these
five constants are the whole knob (`95dc391`).

*The M-press crash (2026-12-16):* "the windows ui is crashing when I press
M" — the TV-mode toggle with no crash capture anywhere. The diag pattern
again: `cockpit-crash.txt` (exception + full stack + a per-frame state
snapshot: TV state, layout, window position, back-buffer size) via both
escape routes, plus guards on every fragile site the M path exposed — the
span itself (roll back + notice on refusal), the window-geometry surface in
deactivate + the topology poll, `DrawSplitView` (no crash-loop: capture,
drop the mode), the **unguarded** audio enumeration the TV endpoint hint
rides (the class doc's "quiet by contract" now kept), `WasapiOut.Play`
outside its guarded region, and the display enumeration. The guards
downgrade to a notice, not a fix — the next press survives (HUD explaining)
or leaves the file for the diagnosis (`ff9696d`).

*The diagnosis (same day):* `cockpit-crash.txt` pinned the fault — `E_INVALIDARG` from
`SwapChain.ResizeBuffers` on the span. Verified against the MonoGame source: MSAA rides the swap
chain's sample description, the clamp is quality-level only (no size protection), and the dual-4K
span (7680×2160 physical; ~4388×1234 virtualized at 175% — MonoGame's WinForms platform sets no
DPI awareness, nor does the app) exceeds the driver's 4096-per-side MSAA ceiling. The fix keys the
existing `PreparingDeviceSettings` override on size: 4× under 4096 per side, 0 beyond — when the
description changes, MonoGame rebuilds the swap chain (verified in source), so the span comes up
single-sampled and the way back restores 4×; the device-resident resources survive both ways.
Trade-off: no MSAA on the TV picture — the alternative is no span at all. The capture + guards stay
for one confirmation flight (`36a7dff`).

*The root cause (same day):* the second capture moved the failure — and that was the answer. It
arrived at `Factory.CreateSwapChain` (the rebuild path) instead of `ResizeBuffers`: the MSAA fix
worked mechanically (the description dropped to 1×, the chain was disposed and rebuilt) — and the
rebuild was refused too. One wall, two API calls: the back buffer's *width*, not the sample count.
MonoGame's `GraphicsDeviceManager` defaults to `GraphicsProfile.Reach` (the app never set one),
and Reach builds the D3D11 device at feature level 9_3 — whose 4096-per-side 2D-texture ceiling
the back buffer (a texture) inherits. The single screen 1600×900 fits; the span (4388×1234
virtualized / 7680×2160 physical) does not, at any sample count — the community's "crashes over
4096px" thread is the same `E_INVALIDARG`, fixed the same way. `GraphicsProfile.HiDef` → FL 11_0
→ 16384 ceiling; the renderer is profile-agnostic (BasicEffect + vertex buffers), so this only
raises the ceiling. The size-aware MSAA stays as insurance; the span rides single-sampled (AA-on-
span is a one-constant follow-up once the span is verified up). `tv-span-diag.txt` is written
before `ApplyChanges` on every span attempt, never on the catch path — the last capture's state
line was stale-format and carried a value no code path sets, so the next flight's data is made
trustworthy regardless (`2f7bfb3`).

*The span verified, the scaffolding out (same day):* the dual-4K span hand-verifies — the second
4K display carries the 3D picture beside the HUD. Per the plan's removal condition, the crash
hunt's scaffolding comes out: `CrashCapture` + the `Program.cs` hooks + the per-frame state line,
the TV-path guards (the span rollback, `RestoreSingleScreenQuiet`, the poll's catch, the split
draw's crash-loop guard — back to the direct calls; the motivating fault is fixed at the root by
HiDef), `WriteTvSpanDiag`, and `View3D`'s diagnostics writer. One flagged deviation: the two
*audio* guards stay — they keep the class's own documented "quiet by contract" that the pre-hunt
code did not keep (a device-manager/WASAPI refusal would take the flight down); their comments
are cleaned to plain contract language. `MonitorSource`'s guard (no contract behind it) goes.
What stays: HiDef, the size-aware MSAA insurance, the TV-mode machine (`847c3c3`). The B6
hand-verification checklist (chase framing, MSAA/TV interaction, the snow knob on the Alps
flight) is the user's — the span's arrival unblocks it.

**Verification:** build 0 warnings; fast suite green; the renderer stands
compile-verified per the W1–W6 precedent (no Windows test project exists —
pure helpers like normal-from-heights could gain a test home if one ever
wants it, but the precedent is compile + hand). Honest sensing untouched.

## Track C — Graphics tier 2: geometry (deferred; L, optional — gated on B + hand-verification, D6)

- **C1 — Sculpted player jet:** tapered fuselage cross-sections, swept
  dihedral wings, twin tails, canopy bubble. Cheap in practice — only the
  *player* jet gets the full model (contacts stay 18 m darts), and only in
  chase view.
- **C2 — Cockpit detail:** thicker canopy frame, throttle quadrant, instrument
  bezels, a faint MFD glow pulse.
- **C3 — Plumes:** afterburner quads behind the player jet + a contrail ribbon
  from renderer-local position history.

**Out of scope (a separate decision, not this plan):** custom HLSL shaders
(per-pixel lighting, atmospheric scattering) and textures (real aircraft /
terrain imagery) — both break the no-content-builds convention and would need
a deliberate scope change. The one texture-adjacent idea that stays
convention-clean is **code-generated procedural textures** (noise-based detail
generated at startup — deterministic, no pipeline, no assets); revisit only if
tiers 1+2 prove insufficient. Photorealism (DCS-class) is not this
codebase's shape — the honest ceiling here is "good stylized".

## Execution order

**A1 → A2 → A3 → A4** (audio first — the active complaint, contained,
CI-coverable; the hand-verification flies both eras)
**→ B1 → B2 → B3 → B4 → B5 → B6** (graphics) **→ hand-verify → C?** (D6).

A and B touch disjoint files and could land in either order or in parallel;
sequential keeps the hand-verification attributable — change the audio, fly;
change the graphics, fly. Each unit lands with its docs in the same commit
(the repo's done criterion), and the golden holds by construction throughout
(no Core code in any unit).
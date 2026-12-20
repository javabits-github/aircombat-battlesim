# TODO

## Phase plan
The whole-project review (2026-11-17) recommended **tests before TacView**: the headline features
had no direct unit tests, and TacView is a *consumer* of the sim — building it first would lock in
and display whatever physics we currently have. **Phase 1 is done** (12 files / 120 tests; see
"Tests" and "Phase 1 discoveries"), so the behavior is now pinned and TacView can proceed as a
debugging aid to *see* the battle. The order is:

- [x] **Phase 1 — subsystem unit tests** (the real risk reducer; see "Recommended plan"). Order:
      flight model → sensors + DataLink + EW → weapons → pilot/squadron/ground → JSON loading (kills
      the dead-data note) → `Vec3`/`MathUtil`. **Done 2026-11-17:** 12 files / 120 tests, all green;
      surfaced + fixed P1 (pilot `DoEngage`) and P2 (`MapLoader` enum); documented P3 (IR seeker
      convergence).
- [x] **Phase 2 — TacView export** (see "Later"). **Done 2026-11-18:** `TacViewExporter` (ACMI
      `text/acmi/tacview` v2.2) in Core as a pure observer + `--tacview <file>` in the terminal + 6
      parse tests. Emits frames, aircraft/missile/ground/ship/bullet records (WGS84 + attitude in
      degrees + fuel/radar/throttle), `Destroyed`/`Message` events, weather, and the map
      (`Theater`). See [CHANGELOG.md](CHANGELOG.md).
- [x] **Phase 3 — batch the Low items (L1–L19).** **Done 2026-11-18:** all 18 remaining (L1–L17,
      L19; L18 was already done in Phase 1) — see each item and [CHANGELOG.md](CHANGELOG.md).
- [x] **Phase 4 — data-driven breadth** (wire the 8 aircraft JSONs into a multi-type /
      era-appropriate scenario). **Done 2026-11-18:** `AircraftModelLoader.LoadDirectory` +
      `Scenarios.ModernBattle` (all 8 types, balanced 8/8) + `--scenario <name>` in the terminal + 3
      tests. See [CHANGELOG.md](CHANGELOG.md).
- [x] **Phase 5 — scale pass** (D2 + D3 + D4 + L7 together, with a 100-aircraft benchmark test).
      **Done 2026-11-18:** L7 was already done in Phase 3, so this was D2 (LOS fast path + step cap)
      + D3 (RWR inversion) + D4 (id indexes) + the DataLink faction precompute, with a 100-aircraft
      benchmark test. 100-aircraft tick: **16.55 → 3.61 ms/tick (~4.6×)**; all 131 tests green. See
      [CHANGELOG.md](CHANGELOG.md).
- [x] **Phase 6 — terrain** (X1–X4 + sample heightmap maps, together; the cheap data guards X5–X9
      came along — X10–X13 stayed open until Phase 7). **Done 2026-11-18:** X1 (heightmap `[y][x]`
      convention) + X2 (ground Z-sync to terrain + antenna) + X3 (AGL clutter) + X4 (horizontal
      radar horizon) + sample heightmap maps (`data/maps/ridge.json`, `hills.json`) + `--map` flag
      in the terminal + 10 tests. All 141 tests green. See [CHANGELOG.md](CHANGELOG.md).
- [x] **Phase 7 — close the Latent section (X10–X13).** **Done 2026-11-18:** X10 (honest MAW/RWR
      estimated positions) + X11 (track persistence / coasting) + X12 (one-tick jamming-lag comment)
      + X13 (projectile terrain + map bounds). All 143 tests green (141 + 2 new), including the
      Skirmish canary + determinism. See [CHANGELOG.md](CHANGELOG.md).
- [x] **Phase 8 — quick wins** (from the 2026-11-18 second review). **Done 2026-11-18:** SAM
      god-view fix (honest fire gate on the contact estimate) + 4 no-god-view tests +
      determinism-test extension (all entity kinds + event log) + CI workflow + `AGENTS.md` update +
      removed dead `ThreateningSam`. All 147 tests green (143 + 4 new). See
      [CHANGELOG.md](CHANGELOG.md).
- **Next — Tier 4: combat-model calibration** (the active plan, from the 2026-12-03 review). See
  [`docs/realism-roadmap.md`](docs/realism-roadmap.md) § Tier 4 and
  [`docs/review-2026-12-03.md`](docs/review-2026-12-03.md). **T4.1** (gate/flyout unification + a
  validating harness) and **T4.2** (era-appropriate flight and guns) are complete; **T4.3** (missile
  guidance and engagement depth) is complete — units (a) (proportional navigation in the live
  `Steer`), (b) (IR launch doctrine: the aspect-scaled seeker lock gate + the minimum launch range),
  (c) (wipeout/attrition: damage degrades sensors/weapons, missiles go inoperable, badly damaged
  pilots abort and land), and (d) (beam/notch evasion: a radar-guided missile is notched — flown
  perpendicular to its line of sight and held, the PN command dying with the closing speed; the
  gate's defender mirrors the phase). **Refined (lever 3, 2026-12-19 — decision point 9):** the
  command now dies through the seeker's own **lock loss** — `SeekerLock`'s Doppler notch (radar:
  hard collapse at the beam; IR: notch-resistant floor) — not a uniform authority floor; a
  scattered notch (N5's break scatter) holds lock and converts. See `docs/status.md` + the plan's
  decision point 9. The Tier-4 exit's remaining half is the Pk-anchor calibration:
  the eight modern-missile Pk anchors still fail against the 0.1 floor (a documented model gap — the
  terminal turn budget against a defending target dominates, not the guidance law alone).

### Recommended plan (2026-11-17 whole-project review)
> Overall: a well-architected, honest, deterministic core that is **under-tested and unproven at
scale**. The design is sound and well-documented; the risk is concentrated in (1) test coverage and
(2) performance. Work the phases in order; each is self-contained.
- **Phase 1 — Subsystem unit tests** (do first). Flight model (speed equilibrium, turn/energy bleed,
  stall, fuel, ceiling, terrain crash) → sensors + DataLink + EW (assert *no god-view*;
  range/stealth/jamming/weather/LOS gating; decoys) → weapons (launch envelope, guidance, swept
  fuse, gun fire-rate) → pilot/squadron/ground (state transitions, formation, SAM
  select/launch/reload) → JSON loading (round-trip + load all 8 aircraft files) → `Vec3`/`MathUtil`.
  ~10 test files; closes the biggest gap.
- **Phase 2 — TacView export.** Observer (no coupling into the core) + `--tacview <file>` + validate
  against a known-good sample + a parse test.
- **Phase 3 — Low items (L1–L19).** One focused session; most are 5–30 min each.
- **Phase 4 — Data-driven breadth.** Wire the 8 aircraft JSONs into a multi-type scenario; add
  `clAlpha`/`stallAoA` to the JSON schema (L17).
- **Phase 5 — Scale pass.** D2 (spatial partitioning / adaptive LOS step) + D3 (EW O(n²)) + D4
  (lookup dictionaries) + L7 (deterministic iteration), together, with a 100-aircraft benchmark.
- **Phase 6 — Terrain.** X1 (heightmap transposition) + X2 (ground Z-sync) + X3 (AGL clutter) + X4
  (horizon) + sample heightmap maps, together. Cheap data guards (X5–X9) anytime.
- **Deferred:** SEAD (content: named ARMs + bombs — the mechanism is done in T3.2(c)), air-launched
  ARH, replay files, Unity/web frontend. (Spatial weather was the next deferred item and is **done
  as T3.3** — see the "Later" section.)

## Post-review follow-up (2026-12-09)

The whole-project review's findings are tracked in
[`docs/review-followup-plan.md`](docs/review-followup-plan.md) — tracks A (hygiene), B (structural
refactors), C (realism/coverage), D (resilience), each with the repo's done criteria and the golden
discipline (behavior-preserving units leave the golden byte-identical; behavior-changing ones re-pin
it per the W6 convention).

- [x] **A2 — warnings are errors** (`Directory.Build.props` + `.editorconfig`, 2026-12-09)
- [x] **A3 — CI fast/slow split** (`.github/workflows/ci.yml`, 2026-12-09)
- [x] **A4 — doc drift fixes + `ContentCountTests`** (2026-12-09)
- [x] **A1 — license** (Apache-2.0, 2026-12-09 — LICENSE + CONTRIBUTING + issue/PR templates)
- [x] **D1 — mirror off the dedyn Gitea** — done 2026-12-11 via E3 (`0f4d7a4`; decision 5
      adopted GitHub): the `github` mirror carries the full history (`scripts/mirror.sh` +
      the restore drill, `docs/restore.md`). The 2026-12-09 deferral ("skip for now") is
      superseded — the 2026-12-10 review absorbed this item into the plan as E3.
- [x] **A5 — doc taming** (`7979116` + `5d57086`, 2026-12-09 — validation.md's chronicles moved
      to `validation-history.md`, the stale bands table fixed, TODO/CHANGELOG wrapped at 100 cols)
- [x] **B1 — gate↔flyout defender-policy extraction** (the keystone; measurement-first; high risk —
      done 2026-12-09: baseline `34dee49` (12-geometry cross-check, verdict agreement 8/12) + the
      `AI.DefenderProfile` card extraction — *pure*: every PIN line and the golden byte-identical,
      fast suite green. Findings + three decision points (lift-cap gap, policy subset, MAW band)
      in validation.md's gate section)
- [x] **B2 — split `Pilot.cs`** (done 2026-12-09: `9e3e4a4` + `553cf50` + `5f4d3cc` + the test
       split — the physiology / weapon-employment / evasion collaborators extracted (the `PilotRadio`
       pattern), `Pilot.cs` 2,242 → 1,637 lines, `PilotTests.cs` (2,774) split by behaviour-under-test
       into five files; golden byte-identical at every step, no re-pin; the residual orchestrator size
       documented honestly in the plan's B2 section)
- [x] **B3 — central tuning registry** (done 2026-12-09: `a9605f3` — `Tuning.cs`, the
       review-named scattered constants moved same-valued (the MAW band, the gate's bands / steps /
       scan, the crank window); the notch cap was already centralized by B1 (`DefenderProfile`);
       golden byte-identical, `TuningRegistryTests` pins the values)
- [x] **C1 — the decisive-end gap** (done 2026-12-09: `9ef881b` — the weapons-expended RTB
      policy + the extended modern cap 25k (WWII keeps 10k) + the one-sided-end label fixed
      to the kill tally; decisive ends 4 → 88/100 F16vMig29, 2 → 46/100 F22vSu35, WWII
      100/100; bands re-derived a tenth time; golden unchanged; the docs corrected the
      carried-forward "0/100" assumption — the true pre-C1 counts were 4/2)
- [x] **C2 — WWII gun lethality: the marginal-hit gun damage** (done 2026-12-10:
      `eaa3b62` — round damage scales with path miss-distance: full inside the 8 m
      lethal radius, tapering linear to 0 at the 20 m sweep edge; gun Pk −38…−44% on
      all three legs — WWII 0.00201 → 0.00125 (the 1/600 anchor closes), F-16
      0.00518 → 0.00317 (the 1/200 anchor closes), F-22 0.00409 → 0.0023 (stays
      inside); the WWII TTFK stays open as a documented residual — 56.2 → 57.7 s,
      pass-geometry limited, measured by a design-space sweep; the F-22's AIM-120D
      re-opens at 0.09109 (dynamics coupling) and the F-16's R-27 is a dead weapon
      again (641 shots, 0 damaging hits); bands re-derived an eleventh time; golden
      re-pinned; anchor-gap set 10 → 9)
- [x] **C4 — combined-arms validation: the SEAD engagement** (done 2026-12-10:
       `1d68af6` — `F15ExvSamNetwork`, the fourth canonical engagement: 8× F-15EX strike
       package vs the standard Red ground footprint scaled ×10, one-sided (Red fields no
       aircraft); the harness gains an optional `RedModel` + `GroundUnits`, ground-kill
       tallies + the loss-exchange metric. Baseline: exactly 1 site/battle (the fixed
       battery — the only emitter in the placeholder ARM's reach) at 0.14 aircraft
       lost/site; guard clean; two anchors fail as documented gaps (ARM Pk 0.0625 vs the
       Desert Storm HARM floor 0.2 — the reachability gap, C5; loss exchange 0.14 vs the
       published ceiling 0.1 — the undiminished IADS); the SAM Pk anchor passes (0.0127
       inside the Vietnam SA-2 band); bands re-derived a twelfth time; golden byte-
       identical. Naval strike deferred (ships invincible by design — M9; no anti-ship
       weapons until C5+))
- [x] **C5 — named ARM content + bombs: stand-off suppression** (done 2026-12-10:
       `e71d8eb` — `arm.json` deleted; AGM-88C/E (F-15EX) + Kh-31P (Su-30SM) + CBU-87/
       Mk-82 bombs (`IsBomb`, ballistic release + CCIP gate) added. The ARMs carry the C4
       reachability fix (seeker = launch range, 148 km at Mach 2.5), closing the gap C4
       pinned. Re-measurement rewrites the leg: **stand-off suppression** — the first
       AGM-88C kills the fixed battery at 110–148 km before the package enters the SAM
       envelope (0 of 8 SAM missiles fired), loss-exchange anchor **closes** (0.0 vs
       [0, 0.1] — the C4 0.14 gap closed), 100/100 loss-free stand-downs, 8/8 land.
       AGM-88C Pk anchor still fails (0.0625 < 0.2 — flyout attrition on re-targeted
       follow-ons, not reachability); SAM anchor unmeasurable (the SAM never fires); the
       AGM-88E's 0-kill baseline is exempted by the guard's new `TargetLost` evidence
       (salvo overkill ≠ dead weapon; ARM-only by construction, so a dead weapon stays
       detectable). Bands re-derived a thirteenth time; golden re-pinned (`dd67b55d…`).
       Determinism fixes: `FindIr()` excludes bombs + `LoadDirectory` sorts ordinal (pure-
       air legs untouched — the IR lock range is unchanged). Naval strike stays deferred
       (bombs are air-to-ground, not anti-ship))
- [x] **C6 — replay files** (done 2026-12-10, code `9aa055b`): seed + input log →
      byte-identical playback — `ReplayFile` (Core) + `--record`/`--replay` (terminal);
      see the CHANGELOG entry.
- [x] **C7 — radar sweeps/flicker + track quality** (done 2026-12-10, code `5374f14`):
      the last open sensor TODO — the scan ripple (4 s rotation, ×0.75–1.0, per-observer
      golden-ratio phase) + the track confirmation (+30% held, 0.5 s fix-gap reset) ride
      the *reported* radar quality on both radar paths (selection/membership/coast/SEAD-
      emitter untouched; no new RNG). Both BVR legs reshape (318/102 → 338/80 ratio 4.23;
      379/94 → 394/84 ratio 4.69); the F-16's R-27 guard goes quiet (1 damaging hit of
      584); WWII + SEAD byte-identical. Bands re-derived a fourteenth time; golden
      re-pinned (`dd67b55d…` → `50f5a2f1…`); GateVsLive's beam-25 km lines re-pinned with
      rationale. See the CHANGELOG entry.
- [x] **C8 — WASM bundle smoke** (done 2026-12-10, code `6e22601`):
      the last substantive Track-C unit — `WebBundleSmokeTests` (Slow, zero new deps)
      pins the *published* artifact, not just its logic: `dotnet publish` must produce the
      complete .NET 10 WASM bundle (fingerprinted assemblies incl. Core + the Mono runtime
      wasm, the JS host, gz/br siblings, the embedded data byte-scannable in the app wasm)
      and the real dev server must serve it (app shell, bootstrap script, runtime wasm,
      SPA deep-link fallback). Residual (closed by J4/E5, code `dbaf533`): in-browser WASM
      execution now runs in CI — `tests/browser` (Playwright, mirror-only) boots the
      published viewer in headless Chromium.
      See the CHANGELOG entry.
- [ ] **The 2026-12-10 review's plan** — `docs/review-2026-12-10-plan.md` (Tracks E–K +
      decision points + execution order). It absorbs the three units left open here: **C3 →
      F1–F5** (the endgame program — close the Pk or re-anchor with a published rationale),
      **D2 → E1** (release binaries + a `dotnet tool`), **D1 → E3** (the mirror, destination
      decision). First is the behavior-preserving credibility phase — J3 (`docs/status.md`
      one-pager), E1, E2 (a hosted viewer), E4 — none of which re-pins the golden; then J1
      (`WeaponsSystem` split) before the fidelity work. Start at the plan's decision points.
- [x] **Backfill the Tier-4 exit CHANGELOG entries** (`bb98279`–`5119c3a` — done 2026-12-09: one
      backfilled entry, per-commit sub-bullets from the commit log + the W6 baseline summary)

## Cockpit realism (2026-12-14)

- [x] **Track A — the engine bed revoice** (landed 2026-12-14: `40766f3` + `8b8cc2c` + `826a10f`):
      `EngineRoar` + `EngineWhine` (the jet pair — the whine's dominant frequency > 1 kHz is the
      "not a WWII hum" pin) + `EngineProp` (the era-correct bed, selected off the airframe's
      existing `Propeller` field — D3), per-airframe at battle start; the old 110 Hz `Engine` hum
      is retired. Frontend.Shared 241 → 247. **Hand-verification iteration 1 landed the same day:**
      the "choo choo" chug (wind's fade-to-zero loop seam + the crossfade's power dip + the roar's
      periodic sine → power-preserving crossfade, aperiodic wander, `ApplyEdgeFade` deleted) + the
      whine's demotion (gain 0.03→0.22, base 1.6 kHz) + the **throaty prop** (200/300 Hz throat
      harmonics + a doubled, darker exhaust rasp) + the **slower chug** (PropChopHz 12→8 — the
      bridge's rate scaling had put the perceived chug at 10-16 Hz, a flutter).
      **Hand-verification iteration 2 is the
      user's:** the throttle sweep in a modern jet (spool audible, AB lands as a deeper roar) + the
      chug in a Zero/Bf 109 (now with throat). "It will do for now."
- [ ] **Revisit — real engine sound samples** (2026-12-14, user's question). The mixer is generic
      (`LoadLoop` takes any `short[]`), so recorded beds slot in without code surgery — but three
      gates come first: **(1) licensing** (recordings are copyrighted; only CC0/public-domain
      sources or self-made recordings qualify — the BBC library's non-commercial term does not);
      **(2) delivery** (Windows: files beside the exe like the data JSON; Web: embedded resources —
      ~176 KB per second of mono 44.1 kHz per bed against the Pages bundle budget); **(3) the
      rate-scaling timbre** (the spool rides playback rate, which chipmunks a recording at high
      rates — likely need narrow rate ranges, per-RPM-band layers, or a hybrid: sample base bed +
      synth spool/AB transitions). Determinism is safe (static data). **Follow-up (same day):**
      per-airframe samples are feasible and cheap at runtime (the cockpit voices one jet — load
      that airframe's bed at battle start); the honest unit is the *engine type* (F4U + F6F share
      an R-2800), so the catalog is per-engine and airframes name their sound like they name their
      missiles — open question is whether the mapping lives in `AircraftModel` (a Core touch,
      audio-inert + null-defaulting) or frontend-side. See the plan's revisit backlog for the
      full note.
- [x] **Track B — graphics tier 1** (B1 — sun + per-vertex normals — landed 2026-12-14;
      B2 — MSAA — landed 2026-12-14; B3 — vertex-color fog — landed 2026-12-14;
      B4 — sky gradient + sun disk — landed 2026-12-14; B5 — terrain water/snow —
      landed 2026-12-15; B6 — docs landed 2026-12-15): D4–D5 applied as recommended.
      The hand-verification's first flight caught B4's sky-draw crash (the draws never
      applied their effect's pass — fixed `bcba061`); **the whole-track hand-verification
      is the user's** (the knobs by eye, the MSAA + TV-toggle interaction, the terrain
      character). D6 (Track C geometry vs. knob tuning) is decided after that flight.

## Pilot smoothing (2026-12-15)

- [x] **The twitch-fix arc — P0–P6 + P5's epoch close** (landed 2026-12-15: P0 `64538a5`,
      P1 `6b41465`, P2 `4ed9f02`, P3 `975893b`, P6 `ab6d84c`, P4's measured-untriggered close
      `ae504b5` + its fast-suite re-pin `85ca38f`, P5's boundary + docs): the user's report
      *"the AI pilot still seems very twitchy"* + the G-LOC frequency question — one root chain,
      measured first (the twitch meter, P0), then fixed layer by layer (the dt-aware track
      filter, the control shaping, the setpoint stabilization, the G-aware flight); P4 (decision
      hysteresis) **measured-untriggered** — the instrumentation went in, the probe read the
      committed target stable, no mechanism landed. The meter's spine: CRR 58.28 → 12.62
      (−78%), saturation 22.1% → 9.0%, G-LOC 54.1 → 23.56/100 aircraft-min (−54%). P5 closed
      the epoch — the eighteenth band re-derivation, both cadences' pins re-pinned from the
      measurement, **the F-22's AIM-9X ≥0.1 anchor closing** (0.05798 → 0.1188) and **the
      R-27's first kill** (1/735); the known-gap set nine → eight. The golden stands at P6's
      `df14dcf9…` — P5 behavior-preserving by construction (the measurement layer only).
      **The last gate is the user's:** the hand-verification flight on real Windows hardware
      (chase + cockpit + TV). Plan: [`docs/pilot-smoothing-plan.md`](docs/pilot-smoothing-plan.md);
      chronicle: the CHANGELOG's P5 entry.

## Flight behavior (2026-12-15/16)

- [x] **The TacView flight-behavior arc — F1–F3 + the epoch close** (landed 2026-12-15/16:
      F1 `8d458be` + the tally fix `86bfb92`; F2 + F3 + the close `bbc9e98`): the user's
      `modern` TacView replay named four flight behaviors that did not read right —
      post-contact oscillation (the waggle), few BVR shots, high-yoyo stubs that never
      climbed, and pre-merge energy bleed. L5 discipline throughout: instrument first,
      measure, then fix. **F1 (the launch-gate telemetry):** every refused missile attempt
      now names the gate that refused it (a pure observer side-channel — no events, no ACMI
      record, no RNG draw, the golden proven unmoved; the empty-rack entries that masked the
      distribution fixed — the tally names the loaded weapon's first fail). Verdict: physics
      + doctrine, not a mis-wired gate (AlreadyEngaged 4,452 / NoEscape 4,382 / Aspect 3,397
      / TrackQuality 2,728 / IrLockRange 1,614 / NotCarried 900) — no gate fix needed.
      **F2 (the evasion hysteresis):** the F-pole selector reads the stub's own exit
      threshold (a fast jet that cannot out-turn the missile flies Break — the geometric
      exit; a slow jet keeps the energy dive) + the pilot-level flap guard (a maneuver
      ending within 1.5× its minimum hold is a stub — the same kind is refused for 3.0 s;
      the hard-break fallback is never gated). **F3 (the yo-yo power realism):** the
      climb-shed selections are gated on climb authority at the up-leg power setting
      (`FlightModel.ClimbAuthority` at 0.5 throttle, floor 0.10 ≈ 6° sustained climb) —
      measured over the whole 36-airframe catalog: no airframe holds a meaningful climb in
      the merge-speed band at half throttle, so the gate binds exactly where the stub
      pathology lives (DoEngage's HighYoYo falls through to the plain intercept; the
      evasion fast-branch falls through to the scissors family). **F4/F5 decided not
      needed:** the stub mechanism is measurably dead (consecutive same-kind LowYoYo runs
      28 → 1, max run 14 → 2); the twitch meter's residual (+4% CRR) attributes to
      Break-boundary reversals + faster WVR convergence. The measured battle: LowYoYo
      starts 161 → 11, HighYoYo 8 → 0, Break 36 → 129; the battle resolves 27:13 → 23:13
      (Red wiped). **The epoch close:** the golden re-pinned (`df14dcf9…` → `078082f1…`),
      the matrix pins re-derived at both cadences from the runs' found sets, the bands
      re-center ±20% character-preserving on all five legs for the nineteenth time (the two
      stale-band guards that tripped — the F-16's R-27 over its ceiling, the F-22's AIM-9X
      under its floor — are legitimate moves the re-centering absorbs; SEAD stands
      byte-identical), the twitch meter re-pinned on five axes with each move's measured
      cause. **The last gate is the user's:** the hand-verification flight on real Windows
      hardware. Chronicle: the CHANGELOG entry + the validation-history chronicle.

## Code review findings (2026-11-17)
> Full-project review (physics, AI, sensors, EW, ground, weapons, battle core, terminal, tests,
data). Work top-down by severity. Labels: **H** = high, **M** = medium, **L** = low, **X** = latent
(only bites on a non-shipping config, e.g. a heightmap map — the prototype ships a flat map), **D**
= design.

### High — fix before trusting the sim
- [x] **H1 — Entity-ID collision across all kinds.** `IEntity.Id` is documented "unique within the
      battle" (`IEntity.cs:46`) but `WeaponsSystem._nextId` (`WeaponsSystem.cs:15`) restarts at 1,
      as do aircraft (`Scenario.cs:95`), ground units (`:133`) and ships (`:153`) — so aircraft #1,
      ground #1, ship #1 and the first missile/bullet all have `Id == 1`. Internal lookups are
      per-list so the sim runs, but any consumer keying on `Id` (TacView, HUD selection) silently
      merges distinct objects. **Done:** single battle-wide counter `BattleSimulation.NextId()`;
      `Scenario` (aircraft/ground/ships) and `WeaponsSystem` (missiles/bullets) all draw from it.
      New test `Entity_Ids_Are_Unique_Across_Kinds`.
- [x] **H2 — Missile proximity fuse tunnels.** `WeaponsSystem.cs:221` checks `dist < Proximity` on
      the *post-tick* position only. A SAM at 1400 m/s moves 140 m per 0.1 s tick against a 30 m
      fuse (`Missile.cs:63`); the IR moves 42 m/tick against 18 m (`Missile.cs:44`). A missile that
      passes within the fuse mid-tick but ends outside it never detonates. Bullets already use a
      swept `PointToSegment` (`:166`). **Done:** `StepMissiles` now captures `prev` and tests
      `PointToSegment(target.Pos, prev, m.Pos) < Proximity` (swept), matching the bullet model.
- [x] **H3 — God-view leak in aim/fire.** The pilot *decides* from contacts but the weapons *aim on
      truth*: `InterceptPoint` reads the target's true `Speed`/`Heading`/`ClimbRate`
      (`Pilot.cs:529-535`); `TryLaunchMissile` re-gates the envelope against the true
      position/aspect (`WeaponsSystem.cs:31-33`); `SpawnBullet` leads from the true `target.Pos`
      (`:123-124`). This violates the stated "no god view anywhere" principle (`AGENTS.md`).
      **Done:** added `Contact.EstimatedVelocity` + a constant-velocity `Track` (in `SensorSystem`
      and `GroundSensorSystem`) that smooths position/velocity; `InterceptPoint` leads from the
      contact's estimated position+velocity; `TryLaunchMissile`/`FireGuns`/`SpawnBullet` take the
      `Contact` and gate/aim on the estimate. Sensor error now propagates into aim error. (Residual:
      the missile's own `Steer` guidance still reads the true target — see M11.)

### Medium
- [x] **M1 — Ground-radar contacts are error-free and flow into the data link.**
      `GroundSensorSystem.cs:74` sets `EstimatedPosition = a.Pos` (true); `DataLink.cs:43` merges
      the ground picture into every networked airframe's `Contacts`. A data-linked fighter therefore
      gets the *exact* position of anything a ground radar sees — the strongest erosion of honest
      sensing. **Done:** ground contacts now carry a range-scaled position error (`120 + dist·0.012`
      m) smoothed into a track, and the contact velocity is the radar's Doppler measurement
      (`a.Velocity`) rather than the noisy position track — so the shared picture is coarse but
      stable, and the pilot's intercept stays sane.
- [x] **M2 — One-sided altitude estimate.** `SensorSystem.cs:122` clamps `errZ` to `≥ 0`, so
      `EstimatedPosition.Z` is always ≥ true altitude (≈ +60 m mean bias at 10 km). The pilot
      intercepts toward `EstimatedPosition` (`Pilot.cs:535`), so low targets are over-estimated.
      **Affects the default flat map.** **Done:** the Z error is now symmetric (no `Math.Max(0, …)`
      clamp), so the altitude estimate has no one-sided bias.
- [x] **M3 — `FireGuns` has no faction check.** `WeaponsSystem.cs:92` checks alive/ammo but not
      `shooter.Faction == target.Faction` (unlike `TryLaunchMissile:25`). Current call sites are
      faction-filtered so no friendly fire today, but the public API is one future caller from
      shooting wingmen. **Done:** added the faction check (landed together with H3, which rewrote
      `FireGuns`).
- [x] **M4 — `_pilots[a.Id]` throws for a pilot-less aircraft.** `BattleSimulation.cs:209` (physics)
      and `GetPilot` (`:85`) index the dictionary directly; `Squadron.SetOrder` (`Squadron.cs:52`)
      calls it. `BattleSimulation.Aircraft` is a public list, so a user-added aircraft without a
      pilot crashes the whole tick with `KeyNotFoundException`. **Done:** `GetPilot` now returns
      `Pilot?` via `TryGetValue`; the physics step, `Squadron.SetOrder`, `Pilot.AcquireTarget` and
      the terminal summary are all null-safe (a pilot-less aircraft flies wings-level).
- [x] **M5 — ARH missiles are dead weight / `HasAirToAirWeapons` inconsistency.**
      `ChooseWeaponKind`/`InWeaponEnvelope` only ever test `IrMissiles` (`Pilot.cs:416,427`);
      `TryLaunchMissile` only maps `IrMissile` (`WeaponsSystem.cs:27-28`); yet `HasAirToAirWeapons`
      counts `ArhMissiles > 0` (`Loadout.cs:23`). An ARH-only loadout reports "has weapons" so the
      pilot chases a target it can never shoot until the 45 s timeout. **Done:**
      `HasAirToAirWeapons` is now `GunAmmo > 0 || IrMissiles > 0` (ARH dropped from the air path),
      so an ARH-only loadout disengages at close range instead of chasing until the 45 s timeout.
      (An air-launched AARAM remains a "Later" feature.)
- [x] **M6 — Ground "zombie" aircraft.** `FlightModel.cs:99` pins `Pos.Z` to the ground on contact,
      but the kill test (`:115`) only fires when `ClimbRate < -5 || Speed < 60`. A slow descent (`-5
      ≤ ClimbRate < 0`) at `Speed ≥ 60` is neither killed nor lifted: the aircraft slides along the
      terrain forever, still alive, still in `AliveCount`. **Done:** the kill test now fires on
      *any* terrain contact (`Pos.Z ≤ ground + 0.5 m`) — a pilot never lands (RTB circles the base),
      so touching ground = crashed. No more zombies.
- [x] **M7 — `Console.SetCursorPosition` throws on redirected output.** `Program.cs:86` is unguarded
      (color *is* guarded at `:58`), so a piped interactive run (`… | tee log`) crashes on the first
      frame. **Done:** the full-screen redraw (`SetCursorPosition` + `Write`) is now guarded by
      `!Console.IsOutputRedirected`; the frame-rate `Sleep` still runs so a piped run paces itself.
- [x] **M8 — `int.Parse` throws on bad CLI args.** `Program.cs:31,34` — `--ticks abc` / `--seed xyz`
      crash with a raw stack trace. **Done:** `--ticks`/`--seed` now use `int.TryParse`; a bad value
      prints a usage error to stderr and exits non-zero (new `Fail` helper).
- [x] **M9 — Ships are invincible.** Both weapons resolvers only look up `GetAircraft`
      (`WeaponsSystem.cs:162,193`), so `Ship.Integrity`/`Alive` (`Ship.cs:29-32`) are dead state
      implying a health bar that can never drop; ships also ignore terrain. **Done:**
      `Ship.Alive`/`Integrity` are now get-only constants (`true`/`1.0`) — nothing can damage a
      ship, so the model no longer over-promises a health bar. (Resolving weapons against ships
      remains a "Later" feature.)
- [x] **M10 — `ForEra` never sets a `Geo` origin.** `BattleArea.cs:69-82` leaves `Geo` at the
      default (0,0,0), so every era map silently anchors at the Gulf of Guinea and TacView output
      for era maps is geographically meaningless. **Done:** `ForEra` now sets a documented,
      plausible maritime origin per era (WWII → North Atlantic, Cold War → North Sea, Modern → South
      China Sea). Loaded maps (`MapLoader`) carry their own explicit origin.
- [x] **M11 — Missile `Steer` guidance reads the true target.** `WeaponsSystem.Steer`
      (`WeaponsSystem.cs:252-277`) homes the missile on the target's true
      `Pos`/`Heading`/`Speed`/`ClimbRate`, so the missile's seeker has perfect knowledge (a residual
      god-view left when H3 made the *pilot's* aim honest). Because the guidance re-converges on
      truth, the honest launch aim doesn't actually cause a miss. **Done:** the missile now has a
      per-missile seeker — a constant-velocity `Track` (`Missile.SeekerTrack`) built from noisy
      seeker measurements, gated by a new `MissileType.SeekerRange` (IR 4 km / SAM 20 km). Inside
      that range the seeker steers on its own estimate; beyond it the missile coasts straight, so
      sensor error propagates through the whole shot. Hit resolution keeps the true position (the
      proximity fuse is a physical, short-range sensor).

### Low / hardening
- [x] **L1 — Dangling `--ticks`/`--seed` silently ignored** (`Program.cs:30,33`) — the `when i+1 <
      args.Length` guard drops the flag with no warning, so the battle runs to completion instead of
      the requested cap. **Done:** a flag with no value now fails loudly
      (`--ticks`/`--seed`/`--tacview`), and unknown args fail too.
- [x] **L2 — `FrameWidth` and the renderer `cols` are independently hardcoded to 110**
      (`Program.cs:15` vs `:59`) — change one, not the other, and lines mis-pad. Single source of
      truth. **Done:** the renderer now takes `cols: FrameWidth`.
- [x] **L3 — Rendered frame overflows small terminals** (`Program.cs:59`, `IsoRenderer`) — ~33 lines
      vs a 25-row console scrolls every frame. Derive `mapRows` from `Console.WindowHeight`.
      **Done:** `mapRows` is derived from the window height (`SafeWindowHeight`, with a fallback
      when output is redirected), so a small console gets a small map.
- [x] **L4 — `SpeedChange` is set, not accumulated** (`CommandHandler.cs:41,44`) — a held key steps
      speed once per poll instead of accumulating. **Done:** `SpeedChange` accumulates from held
      keys; the loop applies it as capped ×2/×0.5 steps so a long-held key can't jump the speed by
      orders of magnitude.
- [x] **L5 — Battle ends instantly if a faction fields no aircraft** (`BattleSimulation.cs:230-232`)
      — a ground/ship-only faction ends on tick 1 with "Mutual destruction". Record each faction's
      starting aircraft count in `Build` and only end for factions that had aircraft. **Done:**
      `RecordStartingAircraft()` (called at the end of `Scenario.Build`) records each faction's
      starting strength; a faction that started with zero aircraft can never be "wiped out", so a
      one-sided battle ends only when the side that had aircraft is destroyed.
- [x] **L6 — `SquadronOrder.TargetId` is never read** (`Pilot.cs:53-61`) — a player-issued "engage
      target X" order is silently dropped. Honor it in `OnNewOrder` (adopt if detected, else fall
      back to `AcquireTarget`). **Done:** `EnterEngage` (called from `OnNewOrder`) now adopts the
      ordered target if it is a live enemy we can detect (Attack if in envelope, else Engage), else
      falls back to the usual acquisition.
- [x] **L7 — Determinism rests on `Dictionary` enumeration order** (`BattleSimulation.cs:190,201`) —
      `_ewSuites.Values`/`_pilots.Values` are stable in practice (insertion order, no removals) but
      not spec-guaranteed; `Random` reproducibility is also per-runtime-version. Iterate
      snapshots/ordered lists. **Done:** insertion-ordered `_pilotOrder`/`_ewOrder` lists
      (maintained in `AddPilot`/`AddEwSuite`) are what the tick iterates, so determinism no longer
      rests on `Dictionary` enumeration order. (The `Random`-per-runtime-version note is a .NET
      platform property, not something the sim can fix.)
- [x] **L8 — `AllEntities` is a lazy iterator over mutable lists** (`BattleSimulation.cs:47-57`) —
      iterating it mid-tick throws `InvalidOperationException`. Materialize or document the
      constraint. **Done:** the getter now returns a materialized `List<IEntity>` snapshot (declared
      type stays `IEnumerable<IEntity>`), so mid-tick mutation can't break enumeration.
- [x] **L9 — Duplicated edge-reversal logic** in `Ship.cs:73-80` and `GroundUnit.cs:82-89`
      (identical margin/reverse blocks) — extract a shared helper. **Done:** new
      `Movement.StepWithEdgeReversal` helper (`src/AirCombat.Core/Movement.cs`); both `Ship` and
      `GroundUnit` call it.
- [x] **L10 — Stall-recovery comment contradicts the model** — `Pilot.cs:139` says "pull up hard"
      but `FlightModel.cs:77` forces `ClimbRate ≤ -20` (a dive) on a stall. Net behavior recovers
      (smoothing pulls it back), but the comment misleads. Fix the comment or the logic. **Done:**
      fixed the comment — it now explains that the model forces the dive and the pilot sets up the
      recovery (wings level + full throttle); the pull-up only takes effect through the climb
      smoothing once the stall clears.
- [x] **L11 — Induced drag uses the uncapped `cl` past stall** (`FlightModel.cs:64`) — the
      *displayed* AoA is capped at `StallAoA` (`:63`) but drag uses the uncapped `cl`, so a deep
      stall over-counts induced drag. Use `clDrag = min(cl, ClAlpha·StallAoA)`. **Done:** induced
      drag now uses `clDrag = min(cl, ClAlpha·StallAoA)`.
- [x] **L12 — Speed clamp can invert** (`FlightModel.cs:80`) — `Clamp(newV, 40, MaxSpeed)`
      degenerates if a model had `MaxSpeed < 40`. Use `Math.Min(40, MaxSpeed)` as the lower bound.
      **Done:** the lower bound is now `Math.Min(40, MaxSpeed)`.
- [x] **L13 — `LoadFactor` divides by `dt`** (`WeaponsSystem.cs:276`) — safe at the fixed 0.1 s step
      but unguarded if ever called with `dt = 0`. **Done:** the load-factor update is guarded by `dt
      > 0`.
- [x] **L14 — Air-launched missile coast burns budget faster than the data implies**
      (`WeaponsSystem.cs:45,273`) — initial speed is `type.Speed + launcher.Speed + climb`, then
      `Steer` snaps to exactly `type.Speed`; `Travelled` accumulates the real (higher) speed.
      **Done:** `Travelled` now accumulates at the *design* speed (`Type.Speed`), so the energy
      budget burns at the rate the data implies and the flight lasts `MaxRange/Speed` instead of
      ending early.
- [x] **L15 — Missile `SeekerTrack` goes stale after a long coast** (`WeaponsSystem.cs:225`,
      `Missile.SeekerTrack`) — the track keeps its `LastTime` from the last in-range fix; if the
      missile coasts a long time (target beyond `SeekerRange`) and the target *re-enters* range,
      `Track.Update` predicts over a large gap → a wild steer on re-acquisition. Cap the gap or
      reset the track on re-acquire. **Done:** if the target has been out of range for more than
      `StaleTrackGap` (1 s), the track is reset and re-acquired from the fresh measurement on
      re-entry.
- [x] **L16 — Proximity fuse tests against the target's current position, not its swept path**
      (`WeaponsSystem.cs:253`) — the missile's swept segment is tested against the target's
      *post-physics* position, but the target also moved this tick; a missile crossing the target's
      swept path (not its endpoint) can miss. Very minor at 0.1 s. **Done:** the fuse now tests the
      missile's segment against the target's *swept path* (`Aircraft.PrevPos`→`Pos`, set in the
      flight model) via four endpoint-to-segment distances.
- [x] **L17 — `AircraftModelFile` has no `clAlpha`/`stallAoA`** (`AircraftModelLoader.cs`) — the
      JSON schema can't tune the lift curve; both are stuck at the `AircraftModel` defaults (6.0 /
      0.35). Add the fields. **Done:** `clAlpha`/`stallAoA` are now in the JSON schema (defaulting
      to 6.0 / 0.35, so existing files load unchanged) and map through `ToModel`.
- [x] **L18 — `AircraftModelLoader.LoadRoster` expects a JSON array; the 8 data files are single
      objects** (`AircraftModelLoader.cs:85`) — `LoadRoster` can't load the existing files as-is.
      **Done (Phase 1):** the `JsonLoadingTests` dead-data test uses `Load` per file (all 8 load
      with plausible values), exactly as this note suggested. (`LoadRoster` remains for a future
      array-format roster file.)
- [x] **L19 — `Aircraft.Velocity` (IEntity) is air-relative (no wind)** (`Aircraft.cs:63`) —
      `FlightModel` integrates wind into `Pos`, but the reported `Velocity` omits it. For TacView,
      decide whether reported velocity is air- or ground-relative and document it. **Done:**
      documented on `Aircraft.Velocity` that it is air-relative (no wind); the TacView exporter
      reports this air-relative velocity.

### Latent (heightmap / edge data — fire once real terrain or bad data is loaded)
- [x] **X1 — Heightmap is transposed (x↔y).** `Terrain.cs:45-56` maps world x→`GetLength(0)`,
      y→`GetLength(1)`, but `MapLoader.cs:76-79` fills `heights[r,c] = Grid[r][c]` (rows=y, cols=x).
      A `[y][x]` grid (the normal convention) is read transposed. Pick one convention and enforce
      it. **Done (Phase 6):** the convention is `[y][x]` (first index = row = y, second = column =
      x) — `HeightmapTerrain.HeightAt` now indexes `[y][x]` to match `MapLoader`'s fill, and the
      convention is documented on both `HeightmapTerrain` and `MapFile.TerrainFile.Grid`.
- [x] **X2 — Ground units never sync Z to terrain** (`GroundUnit.cs:89`) — a unit placed at Z=0
      stays at sea level over a mountain, so `GroundSensorSystem` LOS starts inside the ground
      (`:64`) and the radar sees nothing; horizon/clutter also use MSL not AGL (`:58,61`). Snap
      `Position.Z` to `Terrain.HeightAt` + antenna height each tick. **Done (Phase 6):**
      `GroundUnit.SyncToTerrain(sim)` snaps Z to `Terrain.HeightAt + AntennaHeight` (a new virtual
      property; `GroundRadar`/`SamSite` override it to their `Height`), called every tick for all
      live units (mobile or fixed) and at `Scenario.Build` so the Z is correct from the first sensor
      pass.
- [x] **X3 — Low-altitude clutter gate uses MSL, not AGL** (`GroundSensorSystem.cs:61`) — a target
      at 1030 m MSL over a 1000 m ridge (30 m AGL) is not cluttered. Compare against `Pos.Z -
      Terrain.HeightAt`. **Done (Phase 6):** the clutter gate now compares `a.Altitude -
      Terrain.HeightAt(a.Pos)` (AGL) against 30 m.
- [x] **X4 — `RadarHorizon` returns horizontal distance but is compared to 3-D slant**
      (`GroundSensorSystem.cs:58`) — slightly conservative for high targets. Add a comment (or
      convert). **Done (Phase 6):** the horizon is now compared against the horizontal (X-Y) range,
      and `RadarHorizon` is documented as a horizontal distance. (Residual: a radar on a mountain
      uses its antenna height, not MSL, for the horizon — conservative, pre-existing.)
- [x] **X5 — `Weather` density divides by zero at −273.15 °C** (`Weather.cs:58`) — guard the
      denominator. **Done (Phase 6):** the kelvin denominator is clamped to ≥ 1e-6, so a degenerate
      temperature yields a large but finite density.
- [x] **X6 — `HeightmapTerrain` divides by `cellSize`** (`Terrain.cs:45`) — a hand-written JSON with
      `cellSize = 0` → NaN/Infinity. Validate `cellSize > 0`. **Done (Phase 6):** the ctor throws
      `ArgumentException` for an empty grid or `cellSize ≤ 0`.
- [x] **X7 — `Math.Pow(Rcs, 0.25)` is NaN for a negative `Rcs`** (`SensorSystem.cs:70`,
      `GroundSensorSystem.cs:54`) — degrades to "not detected" rather than crashing, but validate
      the data. **Done (Phase 6):** both clamp `Rcs` to ≥ 0 before the ¼-power.
- [x] **X8 — `GeoTransform` → ±Infinity/NaN at latitude ±90°** (`GeoTransform.cs:44`) — guard the
      denominator or validate `|lat| < 90` in the ctor. **Done (Phase 6):** the ctor throws
      `ArgumentException` for `|originLat| ≥ 90°` (fail-fast at map load).
- [x] **X9 — `MapLoader` base/heightmap validation** — `BlueBase[0]/[1]` throw
      `IndexOutOfRangeException` on a short array (`:65-66`); a ragged heightmap row throws
      (`:74-79`). Validate and throw a descriptive `InvalidDataException`. **Done (Phase 6):**
      `ToBattleArea` throws for bases with < 2 elements; `BuildHeightmap` throws for zero columns or
      ragged rows (naming the row).
- [x] **X10 — MAW hands the pilot the missile's true position** (`ElectronicWarfareSuite.cs:56`,
      `Pilot.cs:399`) and **SAM-avoidance uses the site's true position** (`Pilot.cs:155`) — both
      mild god-view reads (the SAM one is documented as a prototype simplification). Report an
      estimated position / bearing+rough-range instead. **Done (Phase 7):** `ElectronicWarfareSuite`
      now computes an *estimated* position for the inbound missile (`InboundMissileEstimate`) and
      the tracking ground emitter (`GroundRwrEstimate`) — a bearing + rough-range measurement with
      sensor error, smoothed into a `Track` (reset when the tracked object disappears). The pilot's
      `DoEvade` evades on the MAW estimate (not the missile's true position) and SAM-avoidance uses
      the RWR estimate (not the site's true position; only the missile's launch range comes from
      intel). The `ew?.InboundMissileEstimate ?? threat.Pos` fallback only hits aircraft without an
      EW suite, which the built-in scenarios never create.
- [x] **X11 — No track persistence / coasting** — all three sensor systems rebuild contacts from
      scratch each tick, so a target masked for one tick vanishes and reappears next (contacts
      flicker; no coasted extrapolation). **Done (Phase 7):** `Track` gains a `Source` field;
      `SensorSystem` and `GroundSensorSystem` now coast tracks that were not updated this tick — a
      temporarily-masked target stays in the contact list for a 3 s window, predicted forward on its
      last velocity (quality decaying with age), then dropped. A destroyed target's track is dropped
      immediately (no ghost contact). Coasting is pure prediction (no RNG), so determinism is
      preserved. 2 new tests.
- [x] **X12 — Jamming has a one-tick lag** (sensors step 1 → EW step 4) — acceptable for a
      fixed-step sim; add a comment so it isn't "fixed" into a feedback loop. **Done (Phase 7):** a
      comment in `BattleSimulation.Tick`'s tick-order note + at the jamming read sites in
      `SensorSystem`/`GroundSensorSystem` explains the deliberate one-tick lag and why it must not
      be "fixed" by reordering the EW suites before the sensors (that would close an RWR↔jamming
      feedback loop). No behavior change.
- [x] **X13 — Missiles/bullets ignore terrain and map bounds** — they fly through mountains and
      outside the area until fuel/lifetime expires (aircraft get terrain checks; projectiles get
      none). **Done (Phase 7):** `StepMissiles` and `StepBullets` now check terrain (`Pos.Z ≤
      Terrain.HeightAt` → destroyed) and map bounds (outside the area → destroyed), matching the
      aircraft's terrain handling (single endpoint `HeightAt`, not a ray-march).

### Design & architecture (broader)
- [x] **D1 — Static weather** — set once per scenario, never varies. **Done (2026-11-26):**
      `Weather` is now time-varying. Each parameter is a *base* value (the existing property
      setters) that optionally oscillates over the battle clock: `current = base +
      amplitude·sin(2π·Time/period + phase)`. A **zero amplitude = static** (skips the trig, returns
      the base exactly), so the historical fixed weather — and every existing battle/test — is
      bit-for-bit unchanged. Fixed, desynchronized periods/phases (wind 60 s, heading 120 s,
      visibility/cloud 1200 s, precip 900 s, temp 3600 s) keep the trajectory deterministic (a pure
      function of the sim clock — no RNG, no wall clock) and non-lockstep. `BattleSimulation.Tick`
      calls `Weather.Advance(dt)` in lockstep with the clock, so every consumer (sensors, the flight
      model, missiles, the HUD, TacView) reads the current conditions. New
      `ClearVarying`/`OvercastVarying`/`StormVarying` presets + a `--weather <name>` terminal option
      (`Scenario.WithWeather`). The built-in scenarios stay on static `Clear()`. **Remaining:** the
      *spatial* part (moving fronts / wind shear) is the "Later" dynamic-weather item below.
- [x] **D2 — O(n²) ray-marched line-of-sight** (`SensorSystem.cs:144`, `GroundSensorSystem.cs:110`)
      — fixed 500 m step, ≈90 samples at 45 km, so O(N²·range) per tick. Fine at 16 aircraft; the
      main performance/accuracy risk for the "100+ aircraft" goal. Consider spatial partitioning /
      an adaptive step. **Done (Phase 5):** a `FlatTerrain` fast path (exact — on a flat map a line
      between two airborne points is never occluded, so no marching) + a 128-sample cap on the
      ray-march so a distant pair on a heightmap map can't force an unbounded number of samples. The
      O(N²) *pair* loop remains (it's the honest-sensing cost), but each pair is now O(1) instead of
      O(range/500 m).
- [x] **D3 — EW RWR scan is O(N²) per tick** (`ElectronicWarfareSuite.Update`) — for *each* aircraft
      it loops all aircraft (air RWR) + all ground units (ground RWR) + all missiles
      (countermeasures) → O(N² + N·G + N·M). A second O(n²) term alongside D2. Fine at 16 aircraft;
      fold into the scale pass (Phase 5). **Done (Phase 5):** the RWR is inverted into two "tracked
      id → first tracker" maps (air + ground) built once per tick after the sensors
      (`BattleSimulation.BuildRwrPictures`, tick step 3b); each suite's RWR is an O(1) lookup. A
      sensor-generation counter (`BumpSensorGeneration` at the end of each sensor update) makes the
      suite rebuild lazily when the sensors have run, so direct `ew.Update(sim)` calls (as in the
      unit tests) stay correct. (The countermeasures missile loop stays O(N·M) — missiles are few.)
- [x] **D4 — `GetAircraft`/`GetGroundUnit`/`GetShip` are linear scans**
      (`BattleSimulation.cs:113-117`, `FirstOrDefault`) — each is O(N) and is called O(N)× per tick
      (pilot target lookup, weapons target lookup, EW RWR) → O(N²). Make them dictionaries (Phase
      5). **Done (Phase 5):** lazily-rebuilt `Dictionary<int, T>` indexes, rebuilt only when the
      list count changes (aircraft/ground/ships are added in setup and never removed — they die in
      place with `Alive=false` — so the count check is a safe invalidation).

## Code review findings (2026-11-18, second review)
> A fresh whole-project review (all ~3,500 lines of core + terminal source and all 16 test files).
The 2026-11-17 H/M/L/X/D findings are all genuinely fixed and well-documented. These are the **new**
issues found. Labels: **N** = new.
- [x] **N1 (Medium) — SAM fire-control leaks god-view.** The air-to-air path was made honest in H3
      (`TryLaunchMissile` gates on `Contact.EstimatedPosition`), but the **SAM path still read the
      target's true state**: `SamSite.InEnvelope` gated on the true `Pos`/`Altitude`; `SelectTarget`
      re-checked `InEnvelope(t)` against the true aircraft; `TryLaunchSam` gated on true
      `Pos`/`Altitude` **and** aimed the missile's initial velocity at the true position. This
      violated the stated "no god view anywhere" principle and was inconsistent with the air path.
      Practical impact was small (the ground-radar estimate is within ~100–200 m of truth and the 25
      km / 50–25 000 m envelope is coarse, so the gate rarely flipped) — but it was a real
      inconsistency. **Done (Phase 8):** `InEnvelope` now takes a `Vec3` estimate;
      `SelectTarget`/`Update`/`TryLaunchSam` gate/aim on `Contact.EstimatedPosition`, mirroring the
      honest air path.
- [x] **N2 (Medium) — Honest sensing not pinned by tests for weapons / pilot / ground.** The
      `ContactOn` test helper set `EstimatedPosition = target.Pos` (the **true** position) in
      `PilotTests`/`WeaponsSystemTests`/`GroundTests`, so those tests passed **whether the code read
      the contact estimate or the true state**. A regression back to god-view (the exact thing
      H3/X10 fixed) in the weapons, pilot, or SAM layers would **not** have been caught — only the
      *sensor* layer had a no-god-view test. **Done (Phase 8):** 4 new tests build a contact with an
      *offset* estimate (true target out of envelope, estimate in envelope) and assert the code acts
      on the estimate — `TryLaunchMissile`, `FireGuns`, `TryLaunchSam`, and the pilot's aim. The SAM
      one was verified to fail when the true-position gate is temporarily reintroduced.
- [x] **N3 (Low) — Dead code: `BattleSimulation.ThreateningSam`.** Defined but had **no callers** —
      the pilot uses `ew.GroundRwrTrackerId` instead (since X10). **Done (Phase 8):** removed.
- [ ] **N4 (note, not a bug) — MAW detection range is a hardcoded constant.** `IncomingMissileOn`
      uses a fixed **7 km** true-range gate as the MAW's detection range. This is a *reasonable*
      sensor model (a real MAW has a detection range) and **not** a god-view leak — X10 already made
      the *position* honest. It's just a magic constant that doesn't vary by missile type, weather,
      or the airframe's own sensor. Minor realism opportunity; left open (not part of Phase 8).
      **Partial (B3, 2026-12-09):** the constant half is resolved — the band is now
      `Tuning.Ew.MawDetectionRange`, documented, central, tunable (`Tuning.cs` +
      `TuningRegistryTests`). The
      realism half stays open: making the band vary by missile type / weather / the airframe's own
      sensors is a *model change* (Track-C territory — validation matrix + golden re-pin), not a
      constant move.
      **Partial (N5, 2026-12-18):** the emission half is resolved — `IncomingMissileOn` now also
      requires the missile's seeker to be **active** (`MissileState.Seek`): a missile coasting on
      the launch aim (the first 1.2 s) emits nothing a passive MAW can hear, so the warning starts
      at seeker activation, not at launch. (Bombs — which never leave Coast — are consequently
      never MAW-cued; an unpowered weapon emits nothing.) The range band's variation by missile
      type / weather / the airframe's own sensors stays open.

## Code review findings (2026-11-25, third review)
> A fresh whole-project review (all ~5,000 lines of core + terminal source, the full test suite, and
all data files), grounded in the source rather than the TODO's self-assessment. The 2026-11-17 and
2026-11-18 findings are all genuinely fixed. These are the **new** issues found. Labels: **R** =
third review. Work top-down by severity.
>
> **Overall:** the core is the strong part — honest sensing end-to-end, determinism as a first-class
invariant, consistent data-driven design, a credible missile guidance chain, and a real pilot state
machine. The remaining risk concentrates in (1) the **terminal presentation layer** (four real bugs,
the worst of which ghosts the map's right edge every frame) and (2) **test coverage of the newer
EW/decoy feature**. None of the core findings are simulation-correctness bugs — the determinism and
honest-sensing guarantees hold.

### Terminal (presentation layer)
- [x] **R1 (High) — `FormatFrame` measures line width *including* ANSI escape sequences.**
      `IsoRenderer.RenderMap` emits a color escape before a cell whenever the color changes, and
      every map row *begins* with a reset (`lastColor` starts at −1, `IsoRenderer.cs:138`), so a
      row's string length is `cols + (escape count)` > `cols`. `FormatFrame` (`Program.cs:508-509`)
      then truncates back to `width` *string chars*, removing the rightmost **visible** cells — the
      map's right edge is never overwritten and **ghosts every frame** (a plane that moved leaves a
      stale copy; a new plane near the right edge can be clipped). The 2026-11-19 trailing-newline
      fix solved the *top* ghost; this is a separate, deeper *right-edge* ghost. **Fix:** compute
      *visible* length (strip `\x1b[...m` sequences) before padding/truncating.
- [x] **R2 (Medium) — Commands are case-sensitive, so Caps Lock / Shift breaks every command.**
      `CommandHandler.HandleKey` (`:57-86`) switches on the raw `KeyChar` and matches only lowercase
      `'q' 'p' 'e' 'm' 'h' 'r'`; `Console.ReadKey().KeyChar` returns uppercase when Shift is held or
      Caps Lock is on, so none match and the key is silently dropped — a player with Caps Lock on
      cannot quit, pause, or issue any order. **Fix:** lowercase the key first
      (`char.ToLowerInvariant`).
- [x] **R3 (Medium) — CSV output uses the current culture's decimal separator.** `WriteLockLosses`
      (`Program.cs:80-84`) and `WriteEvents` (`:100`) format with `:F1`/`:F0`/`:F4`/`:F2`, which use
      `CultureInfo.CurrentCulture`; in a comma-decimal culture (de, fr, …) `1234.5` is written
      `1234,5`, which a CSV reader splits into two fields — **corrupting the analysis files**.
      **Fix:** `CultureInfo.InvariantCulture` for the CSV writers.
- [x] **R4 (Medium) — Ctrl+C leaves the user on the alternate screen (blank).** The app enters the
      alt screen at `Program.cs:391` and restores it only in the `finally` at `:479`; Ctrl+C
      terminates the process **without running `finally`** (no `Console.CancelKeyPress` handler is
      registered), leaving the player on a blank screen. **Fix:** register a
      `Console.CancelKeyPress` handler (restore the screen, then exit).

### Core (simulation)
- [x] **R5 (Medium) — Ground-radar "Doppler" is the true velocity.** `GroundSensorSystem.cs:182`
      sets `EstimatedVelocity = a.Velocity` — the target's *full true velocity vector*. A real
      Doppler measures only the *radial* (line-of-sight) component, not the full vector. This is the
      **one remaining true-state read in the contact pipeline** (air radars derive velocity from the
      noisy position track; the ground path uses truth) — a deliberate M1 design choice with small
      practical impact (the coarse position error dominates the intercept), but a genuine honesty
      residual and an inconsistency with the air path. **Done (2026-11-25):** the ground radar now
      reports the *radial* (line-of-sight) component — `losDir * Dot(a.Velocity, losDir)` — so the
      shared picture carries what a real Doppler can actually see (the closing rate), not the full
      vector. This closes the last true-state read in the contact pipeline and matches the air path.
      The tangential (cross-track) component is invisible to a single stationary radar.
      `A_Ground_Radar_Reports_Only_The_Radial_Velocity_Component` pins it (a target flying due north
      across the radar's line of sight reports ~0 m/s, not its full 300 m/s).
- [x] **R6 (Medium) — Missile turns don't bleed energy.** `Missile.LoadFactor` is *written*
      (`WeaponsSystem.cs:570,581`) but **never read in the dynamics** — the missile steers at a
      constant `Type.Speed` with no energy bleed from turning, so it can sustain a turn indefinitely
      at full speed until the range budget (`Travelled`) runs out. A real missile (especially an IR
      chasing a high-G evader) slows in a sustained turn. **Done (2026-11-25):** `Steer` now reads
      the load factor and bleeds energy: the missile's speed is `Type.Speed / (1 +
      0.0005·excessLoad)`, where `excessLoad = max(0, LoadFactor − 1)`. A missile sustaining a hard
      turn slows below its cruise speed and recovers toward it when it flies straight. The bleed is
      *linear* in the excess load factor (not quadratic): a full-rate IR turn is ~1900 g, so a
      quadratic (`0.01·LF²`) collapses the speed to ~0 and breaks the `tGo`-based prediction (the
      missile turned the wrong way in `Missile_Guidance_Turns_Toward_The_Target` and the IR couldn't
      close on a turning target). The linear form is bounded (a real rocket motor still has thrust,
      so the speed never collapses to zero) and the load factor is computed from the *current*
      speed, so a missile that has already bled turns at a lower G and the bleed eases — a stable
      equilibrium, not a collapse. The coefficient (0.0005) is tuned so the battle dynamics stay
      close to the pre-bleed baseline (the Skirmish still produces its gun calls);
      `A_Missile_Bleeds_Energy_In_A_Hard_Turn_And_Recovers_When_Straight` pins the behaviour. (T1.2,
      2026-11-27: the load factor is now a physical g (≤ ~60), so the bleed is gentle — a few
      percent of speed at a full-rate turn — rather than the ~50% the old ~1 900 g interpretation
      produced; the linear form and coefficient are unchanged.)

### Tests
- [x] **R7 (Medium) — Decoy → re-acquire loop: zero direct coverage.** The *headline*
      self-protection feature (2026-11-24): `ElectronicWarfareSuite.DeployCountermeasures` pops a
      burst and sets `m.Decoyed`/`m.TargetId=null`; `WeaponsSystem` then re-acquires after
      `ReacquireDelay`. The `_bursted` set exists *specifically* to prevent an endless
      decoy→re-acquire→re-decoy loop — and **no test exercises that loop or the re-acquire branch**
      (`ElectronicWarfareTests` only asserts the flare *inventory* drops). The `ReacquireDelay==0`
      (permanent decoy) vs `>0` (re-lock) distinction is untested. **The single most valuable test
      to add.**
- [x] **R8 (Low) — MAW / RWR estimates (X10) never directly asserted** — only their downstream
      effect. These are the honest estimates the pilot's evade and SAM-avoidance actually steer on.
      **Done (2026-11-25):** `The_Maw_Estimate_Is_Close_To_The_Missiles_True_Position` and
      `The_GroundRwr_Estimate_Is_Close_To_The_Sites_True_Position` pin that both estimates are
      populated and close to the true positions (the passive bearing+range measurement, not the
      exact position).
- [x] **R9 (Low) — `LockLoss` record (17 fields) never asserted anywhere** — populated at
      `WeaponsSystem.cs:140/436`, exposed at `BattleSimulation.cs:65`, but no test. **Done
      (2026-11-25):** `A_Radar_Missile_Records_A_LockLoss_When_The_Datalink_Picture_Is_Lost` pins
      that the record is populated with the correct cause factors (ids, names, launcher-alive,
      jamming, allied-holding) when a radar-guided missile's midcourse datalink picture is lost and
      it goes pitbull.
- [x] **R10 (Low) — Test infrastructure:** the near-identical
      `ConvModel()/NewSim()/NewAircraft()/ContactOn()` helper quartet is **duplicated across ~9
      files** (~400 lines) — a single `SimFixture` would collapse it and stop the helpers drifting
      apart. And there's **no fast/slow split** (no `[Trait]`/category) — the 80k-tick / 10k-tick
      full-battle runs dominate wall-clock and tax every `dotnet test`. **Done (2026-11-25):** (1)
      created `tests/AirCombat.Core.Tests/SimFixture.cs` — one shared `ConvModel(radarRange, rcs,
      jammerRange, dataLink)` / `NewSim(width, depth, weather, terrain)` / `NewAircraft(sim,
      faction, pos, loadout, model, heading, fuel, skill)` / `ContactOn(target, from, source)` — and
      migrated all nine duplicating files (`WeaponsSystemTests`, `ElectronicWarfareTests`,
      `PilotTests`, `GroundTests`, `SquadronTests`, `SensorSystemTests`, `TerrainTests`,
      `IsoRendererTests`, `FitFrameTests`) to `using static SimFixture;`, deleting their local
      copies. The unified signatures are a superset of the per-file variants (the proportional base
      positions equal the fixed ones at 40 km; `Skill` defaults to the `Aircraft` default of 0.5, so
      it's a no-op where it was never tuned), so only the call sites that passed
      `model`/`heading`/`radarRange`/`hasDataLink` positionally needed a named-arg update (~36
      sites). `FlightModelTests`/`ManeuverTests`/`CommandHandlerTests` keep their own helpers (they
      use the real `Fencer` model / a squadron-count sim, not the Conv quartet).
      `AirCombat.Terminal.Tests` now references `AirCombat.Core.Tests` to share the fixture
      (verified it does not double-run the core tests). (2) tagged the five full-battle tests
      (`BattleSmokeTests`' four 80k-tick canaries + `TacViewExporterTests`' 10k-tick projectile
      test) with `[Trait("Category", "Slow")]`; `dotnet test --filter "Category!=Slow"` is now the
      quick iteration loop (documented in AGENTS.md), CI runs the full suite. All 370 tests still
      green.
- [x] **R11 (Low) — Brittle exact-count / exact-string pins** (`JsonLoadingTests` file counts,
      `BattleSmokeTests` post-battle entity counts, `TacViewExporterTests` frame count, `RadioTests`
      verbatim phrases) churn on every retune. The directional assertions in
      `FlightModelTests`/`WeaponsSystemTests` are the pattern to follow. **Done (2026-11-25):**
      audited all four areas. The one genuinely retune-brittle pin was
      `TacViewExporterTests.One_Frame_Marker_Per_Tick` (`Assert.Equal(ticks + 1, frames)` assumed
      the battle never ended within `ticks`); it now counts the ticks that actually ran from the sim
      clock (`(int)Math.Round(sim.Time / Tick)`) and asserts `frames == ticksRan + 1`, so a more
      decisive retune that ends the battle early can't break it. The other three are **deliberate
      pins, not brittle** (they don't depend on the battle outcome, so a retune can't churn them):
      the `JsonLoadingTests` file count (`== 18`) only changes when a data file is added/removed
      (it's there to catch a dropped file); the `BattleSmokeTests` exact counts are all *deployment*
      checks at t=0 (16/6/2, 24/12/12) or two-run comparisons / directional (`kills+crashes >= 1`,
      `guns > 0`), none are post-battle outcome pins; and the `RadioTests` verbatim phrases pin the
      static phrase table + clock math, which a retune never touches. Left as-is.

### Terminal design / UX / robustness
- [x] **R12 (Low) — `Program` is a god class** (CLI, sim construction, data-dir discovery, TacView
      export, two CSV writers, summary printing, frame fitting, the game loop, console I/O,
      diagnostics, alt-screen management); `RunInteractive` is ~135 lines. No `IScreen`/`IInput`
      seam (the prerequisite for a second frontend). `IsoRenderer` is coupled to the concrete
      per-kind collections, not the unified `IEntity` view (a new `EntityKind` requires a new
      branch). Per-frame `char[]`/`int[]` allocation. **Fix:** extract `ConsoleScreen`/`IInput` +
      `FrameFitter`; iterate `AllEntities` by `Kind`; reuse buffers. **Done (2026-11-25):** all four
      sub-fixes. (1) `FrameFitter` (`src/AirCombat.Terminal/FrameFitter.cs`) holds the pure
      `FitFrame`/`FormatFrame`/`FitLine`/`IsDefaultSgr` (the `FitFrameTests`/`FormatFrameTests` now
      target it). (2) `Screen.cs` adds the `IScreen`/`IInput` seam + `internal`
      `ConsoleScreen`/`ConsoleInput`; `RunInteractive` and `CommandHandler.Process` now depend on
      the seam, not `Console` (the `AIRCOMBAT_DIAG` diagnostics stay console-specific — a debugging
      aid). (3) `IsoRenderer.RenderMap` iterates `sim.AllEntities` and dispatches by `EntityKind` in
      a new `DrawableFor` (a new kind = a new case, not a new per-collection loop); the SAM-envelope
      loop also uses the unified view. (4) the per-frame `char[,]`/`int[,]` grid, the drawable list,
      and the line builder are now reused fields. `Program.cs` is 555 lines (was 699 after R13/R14;
      the 583 in the original review predates R13/R14). Two new `CommandHandlerTests` drive
      `Process` through a scripted `IInput` (the previously-untested console-reading path). All 372
      tests green.
- [x] **R13 (Low) — Terminal UX:** no speed / pause indicator (the only feedback is the picture
      freezing/moving); `m` (move) only goes to the area center (`CommandHandler.cs:136` hard-codes
      `sim.Area.Center`); no zoom / pan (a 12-squadron battle over 40 km is a handful of glyphs);
      event log is last-5 only (no scroll-back). **Done (2026-11-25):** (1) the header now shows the
      playback state — `[PAUSED]` or `[2×]` (the speed, `0.#`-formatted) — so pause/speed changes
      have explicit feedback; (2) `m` (move) now targets the nearest detected contact (reposition
      toward the action) and falls back to the area center only when the leader sees nothing; (3)
      zoom/pan: `z`/`x` zoom in/out (1×–16×) and `w`/`a`/`s`/`d` pan (a step of 5% of the visible
      area, so it scales with the zoom) — `IsoRenderer.SetView(zoom, panX, panY)` re-derives the
      projection so the pan point lands on the frame center, making a 40 km battle inspectable
      (pinned by `Zoom_Magnifies_The_Map_And_Pan_Shifts_The_View`); (4) `k`/`l` scroll the event log
      back/forward through the history (the renderer clamps to the available events). All four are
      documented in the controls line.
- [x] **R14 (Low) — Terminal robustness:** `Console.OutputEncoding` is never set (the `·`/`°`/`—`
      glyphs render as `?` on a legacy cp437 console); data-dir discovery walks *up* from
      `AppContext.BaseDirectory` (a published / single-file build has no `data/` ancestor and fails
      — not self-contained); a 4-row map gives `_scaleY = 0` (the diamond collapses onto one row);
      `Environment.TickCount64` can go backwards (a brief sim "rewind"). **Done (2026-11-25):** (1)
      `Main` now sets `Console.OutputEncoding = UTF8` (guarded by try/catch — it can throw on a
      redirected pipe / some emulators, in which case the console default is kept); (2) data-dir
      discovery (`LocateDataSubDir`, now shared by the aircraft/missiles locators and
      `ResolveMapPath`) searches from *two* roots — the executable's directory **and** the current
      working directory — walking up from each, so a published / single-file build (no repo
      ancestor) finds `data/` beside the exe or in the launch directory; (3) `IsoRenderer` clamps
      the usable map span to ≥1 cell so a degenerate `mapRows ≤ 2·margin` window gives a 1-cell
      (degenerate but non-zero) scale instead of collapsing the diamond onto one row — pinned by
      `A_Very_Short_Map_Does_Not_Collapse_To_One_Row`; (4) the game loop clamps the frame `elapsed`
      to ≥0 so a backwards `TickCount64` (a clock adjustment / suspend-resume) is a no-op frame, not
      a sim rewind.

### Data files
- [x] **R15 (Low) — Minor values slightly off vs. real specs** (none clearly wrong):
      `f22.json`/`f35a.json`/`f35c.json` `maxG: 8.0` vs the real **9G**; `j20.json` `maxThrust:
      390000` N (most powerful engine in the fleet, above the F-22's 312 kN); `mig31.json`
      `maxSpeed: 760` m/s vs the real Mach 2.83 (~950 m/s); `aim7.json` `speed: 1200` m/s (Mach 3.5)
      vs the real ~Mach 2.5 (~850 m/s); `arh.json` `lockRange == launchRange` (the only missile
      where the two are equal). **Done (2026-11-25):** `f35a`/`f35c` `maxG` → 9.0 (the F-22 was
      already 9.0 — the TODO's claim for it was stale); `j20` `maxThrust` → 270000 N (2×135 kN
      WS-10C, below the F-22's 312 kN as it should be); `mig31` `maxSpeed` → 950 m/s (Mach 2.83, the
      fastest air-breathing fighter); `aim7` `speed` → 850 m/s (Mach 2.5); `arh` `lockRange` → 15000
      (now < `launchRange` 18000, matching every other missile). The `JsonLoadingTests` max-speed
      plausibility cap was raised 900 → 1000 m/s to accommodate the MiG-31 (the bound was too tight
      for the fastest fighter). The built-in prototype `Arh` in `Missile.cs` keeps `lockRange ==
      launchRange` (it's the Fencer's prototype load and changing it would shift the Skirmish
      canary).

### Recommended order (2026-11-25)
1. ~~**R1** (ANSI width) + **R2** (case-sensitive keys) + **R4** (Ctrl+C) + **R3** (CSV culture)~~ —
   **done** (terminal-hardening commit).
2. ~~**R7** (decoy → re-acquire test)~~ — **done** (3 tests pin the headline self-protection
   feature).
3. ~~**Rtb→crash** (see "Later")~~ — **done** (`Rtb` now lands: flare-down + touchdown retires the
   jet alive; 0 crashes in the modern battle).
4. ~~**R5** (ground-radar Doppler honesty) + **R6** (missile turn energy bleed)~~ — **done** (ground
   radar reports the radial component; missiles bleed energy in a hard turn and recover when
   straight).
5. ~~**R8/R9** (test coverage)~~ — **done** (MAW/RWR estimates + the `LockLoss` record now directly
   asserted). ~~**R15** (data values)~~ — **done** (six data files corrected to real specs).
6. ~~**R14** (terminal robustness)~~ — **done** (UTF-8 output, two-root data-dir discovery, no
   zero-scale map, no clock-rewind).
7. ~~**R11** (brittle pins)~~ — **done** (the one retune-brittle pin, the TacView frame count, is
   now robust; the other three are deliberate pins).
8. ~~**R13** (terminal UX)~~ — **done** (speed/pause indicator, `m` targets the nearest contact,
   zoom/pan, event-log scroll-back).
9. ~~**R10** (test infra dedup + fast/slow split)~~ — **done** (shared `SimFixture` collapses the
   nine-file helper quartet; the five full-battle tests are `[Trait("Category", "Slow")]` so
   `--filter "Category!=Slow"` is the quick loop).
10. ~~**R12** (terminal god-class refactor)~~ — **done** (`FrameFitter` + the `IScreen`/`IInput`
    seam extracted; `IsoRenderer` iterates `AllEntities` by `Kind` and reuses its buffers;
    `Program.cs` 699 → 555 lines). **All R-items complete.**

## Code review findings (2026-11-27, fourth review)
> A fresh whole-project review (core, front-ends, MapGen, data files, and all docs), grounded in the
source. The 2026-11-17/18/25 findings all remain fixed. These are the **new** issues. Labels: **Q**
= fourth review. Work top-down by severity.
>
> **Overall:** the core is the strong part — determinism and honest sensing hold end to end, the
data-driven design is consistent, and the docs are thorough. The new findings are (1) one latent
determinism edge, (2) a few minor honest-sensing residuals, (3) code smells (a god-class pilot, dead
code, copy-paste), and (4) doc drift (stale counts). None break the sim today.

### Correctness (latent)
- [x] **Q1 (Medium) — Coast-track enumeration order rested on a `Dictionary` that has removals.**
      `SensorSystem.cs` and `GroundSensorSystem.cs` iterated `byTarget` (a persistent
      `Dictionary<int,Track>`) and appended coasted contacts in that order; entries are removed each
      tick. .NET `Dictionary` order is insertion-order *only with no removals* — after a
      remove+re-add, slot reuse can reorder enumeration. That order fed order-dependent pilot
      decisions (first-match head-on, quality ties, first-new contact). Reproducible on a fixed
      runtime, but a spec-level gap that contradicted the codebase's own L7 ordered-list discipline.
      **Done 2026-11-27:** both `CoastTracks` now collect the coasting tracks, sort by `TargetId`
      (unique per track → a total order), then emit — the picture is now a pure function of the set
      of coasting targets, independent of slot history or runtime. Pinned by two new regression
      tests (`Coasted_Contacts_Are_Emitted_In_Stable_TargetId_Order` in `SensorSystemTests` +
      `Coasted_Ground_Contacts_Are_Emitted_In_Stable_TargetId_Order` in `GroundTests`), each
      verified to fail if the sort is removed.

### Honest-sensing residuals (minor)
- [x] **Q2 (Low) — EW countermeasure trigger reads the missile's true position.**
      `ElectronicWarfareSuite.cs:172` deploys when `(m.Pos - a.Pos).Length > 1_000` — the missile's
      *true* position, not the MAW estimate the rest of the suite (X10) uses. The decoy roll is
      stochastic, but the *trigger* is a truth read. **Done:** the trigger now gates on the MAW's
      *estimated* range (`EstimateInboundMissile`), so the burst timing is honest (the
      ±(100+dist·0.05) m range error stochastically shifts it, consistent with the rest of the
      suite).
- [x] **Q3 (Low) — Ground-radar Doppler uses the exact true velocity (no noise).**
      `GroundSensorSystem.cs:186` computes the radial component from the target's true `a.Velocity`.
      R5 made it report only the radial component (good), but that's still derived from truth,
      inconsistent with the noisy air path. Add measurement noise or derive from the track.
      **Done:** the radial component now carries a constant ±3 m/s measurement noise (the Doppler's
      noise floor); the R5 test bound was loosened from `< 1` to `< 3.5` (still ≪ the 300 m/s true
      speed, so the R5 guard is intact).
- [x] **Q4 (Low) — A few truth reads in the pilot/sensor/seeker gates.** `Pilot.cs:188,292,780,855`
      gate on the target's true `Alive`; `SensorSystem.cs:186` (IR aspect gate on true `AspectTo`);
      `WeaponsSystem.cs:354,372` (seeker range/reacquire gate on true distance). All harmless in
      practice (the contact also disappears), but god-view shortcuts a purist would close. **Done:**
      all seven closed on contact/estimate reads — the four pilot gates
      (`EnterEngage`/`stillThreat`/`DoEngage`/`DoAttack`) now key off `ContactFor` (a dead or lost
      target has no contact, so a lost contact means re-acquire/reform); the IR aspect gate uses the
      track's *estimated* position (new non-creating `PeekTrack` + `Aircraft.AspectToPosition`,
      permissive on the first tick); the seeker range/reacquire gates use the (coasted) track
      estimate with a true-position bootstrap. (The reacquire `Alive` check stays: a dead, grounded
      target is not a valid lock.)

### Code smells
- [x] **Q5 (Low) — `Pilot.cs` is a ~1,400-line god class.** One class owns the state machine,
      radio/comm, maneuver selection+execution, navigation, bingo fuel, terrain avoidance, target
      acquisition, and weapon selection, with heavy magic-number density. Method-organized and
      documented, but should be split (e.g. `Radio`, `ManeuverExecutor`, `Navigator`). **Done (first
      split):** the radio/comm step is extracted into `PilotRadio` (a collaborator holding the pilot
      reference + the radio edge state; `BingoFuel` stays in `Pilot` as it is shared with the RTB
      decision) — `Pilot.cs` drops from ~1,400 to ~1,275 lines. The remaining concerns (maneuver
      execution, navigation, target/weapon selection) stay in `Pilot`; a full split
      (`ManeuverExecutor`, `Navigator`) is a larger, higher-risk project and remains open.
- [x] **Q6 (Low) — Dead code.** `BattleSimulation.cs:406` `var wasAlive = a.Alive;` is immediately
      after `if (!a.Alive) continue;` — always true. Web's `SquadronData.LeaderCallsign`
      (`FrameData.cs:86`) is set but never rendered. **Done:** the always-true `wasAlive` read is
      removed; `LeaderCallsign` is now rendered in the web HUD (`.squadron-leader` badge) so the
      field is no longer dead.
- [x] **Q7 (Low) — Copy-paste.** `NearestContactPoint` is duplicated verbatim between
      `CommandHandler.cs:217` and `BattleRunner.cs:143`; the elevation color ramp is duplicated
      between `TerrainSurface.cs` and `PreviewRenderer.cs` (acknowledged); a `CountOccurrences`
      helper is duplicated across test files. **Done (main item):** `NearestContactPoint` is deduped
      into a shared `Squadron.NearestContactPoint()` used by both `CommandHandler` and
      `BattleRunner`. The elevation color ramp (an acknowledged duplication) and the test-only
      `CountOccurrences` helper are left as separate, lower-value items.
- [x] **Q8 (Low) — Web contract violation.** `BattleViewer.razor:417` (`RunLoopAsync`) reads
      `_runner.Sim.BattleOver` directly instead of the `_frame` snapshot — the stated contract is
      "the view renders only from `FrameData`." **Done:** `RunLoopAsync` now reads
      `_frame.BattleOver` from the snapshot, restoring the "the view renders only from `FrameData`"
      contract.
- [x] **Q9 (Low) — Misleading comment.** `WeaponsSystem.cs:586` claims a "stable equilibrium" for
      the missile speed-bleed, but the speed snaps back toward design each straight tick; the
      comment overstates it. **Done:** the comment now states the speed is recomputed from the
      *design* speed each tick (a straight missile snaps straight back to full speed; a bled missile
      turns at lower G so the bleed eases — bounded, not a collapse).

### Documentation drift (stale numbers / omissions)
- [x] **Q10 — Test counts were stale and mutually inconsistent.** `README.md:124` said "323" core /
      `:154` "473" suite; the old `TODO.md` self-reported "332/482". Actual (by execution, what CI
      runs): **339 core / 482 suite** (`--list-tests` reports 334/477 — a `[Theory]`-row counting
      quirk). **Done:** README updated to 339/482. (Since: Q1 added 2 tests → **341 core / 484
      suite**; README re-updated.)
- [x] **Q11 — Maneuver count stale.** `README.md:16`, `AGENTS.md:86`, `architecture.md:97` all said
      "21" but `ManeuverKind` has **24** named members (25 incl. `None`). **Done:** all three
      updated to 24.
- [x] **Q12 — `STACK.md:40` said "5 full-battle tests"** but there are **7** Slow tests (README +
      AGENTS correctly say seven). **Done:** updated to 7.
- [x] **Q13 — `GLOSSARY.md` "Launch gate" said `SensorRangePct` (default 0.95)** but
      `Pilot.SensorRangePct` defaults to **1.0** (0.95 is the *Scenario* default). **Done:**
      clarified.
- [x] **Q14 — Omitted files in the docs.** `README.md` dir tree omitted `FrameFitter.cs` +
      `Screen.cs` from the Terminal section; `AGENTS.md` layout table omitted
      `tests/AirCombat.Terminal.Tests`. **Done:** both added.
- [x] **Q15 — `TODO.md` was bloating** (438 lines; the "Done (this session)" section was a growing
      changelog). **Done:** the completed-work log moved to `CHANGELOG.md`; `TODO.md` is now a lean
      working file (open work + recent findings) with a pointer.

### Test-coverage gaps (presentation/tooling layer, not the sim)
- [x] **Q16 (Low) — Terminal `Program.cs` game loop untested** (`RunInteractive`, `PrintSummary`,
      the two CSV writers, `CreateSim`, data-dir discovery) + `ConsoleScreen`/`ConsoleInput`
      (`Screen.cs`). Console I/O — the largest untested surface. **Done (2026-11-27):** 12
      `Program.cs` methods made `internal static` (avoids CS1591; `Main`/the scenario builders stay
      private); added `ProgramTests.cs` (30 — the CSV writers' headers + row shape,
      `CreateSim`/`ResolveWeather`/`ResolveMapPath`/`LocateDataSubDir` resolution, `SafeInt`,
      `Fail`, `OpenDiagnostics`, and `RunInteractive` driving a `FakeInput('q')` to one frame +
      summary) and `ScreenTests.cs` (7 — the `ConsoleScreen` window-size/alt-screen/output
      passthrough, and `ConsoleInput.KeyAvailable`'s throw-when-redirected). `ReadKeyChar` is
      deliberately untested (it blocks). A `CollectionBehavior(DisableTestParallelization)`
      `AssemblyInfo.cs` guards the tests that redirect the global `Console.Out`/`Error`.
      Terminal.Tests: 62 → **99**.
- [x] **Q17 (Low) — Web `BattleViewer.razor` + `wwwroot/js/view.js` untested** (the C# logic behind
      them is well covered). **Done (2026-11-27):** extracted the razor's pure logic into two
      testable classes — `MapSvg` (the SVG string helpers: the dart/wreck shapes, the ground diamond
      + grid, the base placement, the scale bar, the callsign labels) and `MapView` (the zoom/pan
      state + the button-zoom / wheel-zoom-about-cursor / drag-pan / reset math) — and the razor now
      delegates to them. Added `MapSvgTests.cs` (12) + `MapViewTests.cs` (8, incl. the "the point
      under the cursor stays put" invariant). `view.js` is a thin browser-only DOM bridge
      (`getScreenCTM`/`matrixTransform`) that can't be unit-tested in xunit (no DOM); the zoom/pan
      *math* consuming its output is covered by `MapView`, and the C# `ToSvgPoint`/`GetSvgScale` are
      a thin JS-interop passthrough (documented in `view.js`). Web.Tests: 48 → **68**.
- [x] **Q18 (Low) — MapGen live OpenTopoData fetch + retry untested** (needs network — reasonable to
      skip). **Done (2026-11-27):** the live fetch is skipped (it needs network), but the **retry
      logic** is now tested offline: `OpenTopoDataSource` takes an injectable `HttpClient` + retry
      base delay (defaults unchanged: 1 s base, 2 s/4 s/8 s backoff), and 4 tests drive a fake
      `HttpMessageHandler` (429-then-200 = 3 requests, 5xx-then-200 = 2, give-up after the max = 9 →
      `InvalidDataException`, other-4xx = 1 → `HttpRequestException`) with zero backoff.
      MapGen.Tests: 33 → **37**.

## Tests
> Phase 1 (2026-11-17) closed the biggest gap: the suite grew from 3 files / 21 tests to **12 files
/ 120 tests**, with direct unit tests for every headline subsystem. Assertions are
directional/bounded (not brittle exact-values) so they pin *intended* behavior while tolerating the
lumped coefficients.
- [x] **Flight model** (`FlightModelTests`, 17): speed equilibrium, turn/energy bleed, stall +
      low-alt pull-out, fuel burn / engine-off, excess-power climb, service ceiling, terrain-impact
      crash, wind drift
- [x] **Sensors + DataLink + EW** (`SensorSystemTests` 12, `ElectronicWarfareTests` 4): no god-view;
      range/stealth/jamming/weather/terrain-LOS gating; best-quality merge; faction-wide data-link
      sharing; countermeasure decoys; jammer degrades radar; track coasting (X11)
- [x] **Ground** (`GroundTests`, 8): radar horizon vs altitude; SAM target-select / launch / reload
      / kill
- [x] **Pilot** (`PilotTests`, 36): state transitions (inbound→engage→attack→evade→reform), low-fuel
      RTB, SAM avoidance, the full combat-maneuver selection (every one of the 21 `ManeuverKind`s
      pinned to the tactical situation that triggers it), the Fox launch calls (each AAM kind → its
      Fox number; a Fox call is made in addition to the tactical call), and the "Guns guns guns"
      call (made once per gun-attack episode, not once per firing tick)
- [x] **Squadron** (`SquadronTests`, 7): formation slots, order propagation, leader replacement on
      kill
- [x] **Weapons** (`WeaponsSystemTests`, 15): missile launch envelope (all three AAM kinds),
      guidance/turn, proximity fuse + Pk, gun fire-rate accumulator (reports whether rounds were
      actually fired), swept bullet hit, radar-guided missile reports `Track` while seeking, **IR
      closes on a turning target (P3)**
- [x] **Seeker tracker** (`KalmanTrackTests`, 2): the maneuvering-aware CA Kalman filter tracks a
      turning target's velocity better than the old CV `Track`, and stays smooth on a steady target
      (P3)
- [x] **JSON loading** (`JsonLoadingTests`): `AircraftModelLoader` + `MissileTypeLoader` +
      `MapLoader` round-trip; loads all 8 `data/aircraft/*.json` via `Load` per file (resolves L18 +
      the dead-data note) + all four `data/missiles/*.json` (the catalog: name/Fox/radar-guided +
      tuning, plausible ranges)
- [x] **`Vec3`/`MathUtil`** (`Vec3MathUtilTests`): `FromHeading`/`HeadingOf` round-trip, vector
      algebra, `WrapAngle`, `Clamp`, `Lerp`
- [x] **Extend the determinism test** (`BattleSmokeTests.cs`) beyond aircraft to also compare
      missiles, ground units, ships, bullets, and the event list — so non-determinism in any
      subsystem is caught. **Done (Phase 8):** `Same_Seed_Produces_Identical_Aircraft_Positions` →
      `Same_Seed_Produces_Identical_Battle_State` (all entity kinds + the full event log); the
      100-aircraft `ScaleBenchmarkTests` determinism check extended the same way
      (missiles/bullets/events).
- [x] **Scenario / per-airframe weapons** (`ScenarioTests`, 4): `AircraftModel.CreateLoadout()`
      builds a loadout from the airframe's default weapons; `Scenario.Build` derives each aircraft's
      loadout from its airframe when the squadron doesn't override it (and honours the override when
      it does); the modern battle's aircraft carry their own airframes' distinct loads (F-35 ≠
      F-15).
- [x] **Terminal has no test project** — **Done (2026-11-18):** new `tests/AirCombat.Terminal.Tests`
      (xunit, mirrors the Core.Tests csproj) added to the solution. To make the two untested
      surfaces reachable: (1) the CLI arg parsing was extracted from `Main` into a public
      `Cli.Parse(string[]) → (CliOptions?, error)` in `src/AirCombat.Terminal/Cli.cs` (`Main` now
      calls it); (2) `IsoRenderer.Project` was made `internal` with an `InternalsVisibleTo` in the
      Terminal csproj (keeps the public API clean). **24 tests:** `CliParseTests` (17 — defaults,
      each flag, missing values, non-integers, unknown arg, bad-value-then-flag, combined args) and
      `IsoRendererTests` (7 — the square-map corners form a symmetric diamond, the center lands
      mid-grid, corners stay in-bounds, altitude lifts up the screen, `RenderMap` draws
      bases/aircraft and skips the dead, `RenderFrame` has the header/squadrons/events/controls
      sections). The renderer assertions use ordering/symmetry (not brittle exact cells) so they're
      robust to float truncation. `CommandHandler` was deliberately untested (console
      `ReadKey`-dependent; not named in this item). Since then: `FitFrameTests` (8 — the frame fits
      the window for any squadron count, the skirmish display is unchanged, `RenderFrame` honors
      `maxEvents`) and `CommandHandlerTests` (8 — multi-digit squadron selection: single/two-digit
      select, number-then-order, out-of-range ignored, the commit pause, bounded by the squadron
      count; the key logic was made `internal` so it is testable without the console), and
      `FormatFrameTests` (3 — every line becomes exactly the frame width, so no line wraps and no
      residue is left), bringing the project to 44.

### Phase 1 discoveries (2026-11-17)
> Writing the subsystem tests surfaced three real bugs the full-battle smoke test had masked. All
fixed; the canary (`Full_Skirmish_Fights_To_A_Winner_With_Casualties`) is now robust to the RNG
reshuffle any behavior change causes.
- [x] **P1 — Pilot `DoEngage` dropped the target on re-acquisition.** `Pilot.DoEngage` set `TargetId
      = null` then `target = AcquireTarget(sim)`, but `AcquireTarget` returns the aircraft *without*
      setting `TargetId`. So in the in-envelope branch `DoAttack` read a null `TargetId` → reverted
      to `Reform` every tick: a leader in `Engage` bounced `Engage→Attack→Reform` and **never
      fired**. **Done:** `DoEngage` now sets `TargetId = target.Id` in the in-envelope branch
      (matches Loiter/Escort).
- [x] **P2 — `MapLoader` couldn't parse its own documented example.** The type-docs show `"era":
      "Modern"` (a string), but the loader's `JsonSerializerOptions` had no
      `JsonStringEnumConverter`, so `System.Text.Json` only accepted the numeric enum value and the
      example threw. **Done:** added `JsonStringEnumConverter` to the map loader's options.
- [x] **P3 — IR missiles have a ~0% hit rate (seeker convergence).** The seeker only activates
      within `SeekerRange` (IR 4 km) and steered on a constant-velocity `Track` (`velocityGain
      0.1`); against an *evading* (turning) target the low-gain velocity estimate lags, so the lead
      point is systematically off and the closest approach is ~300 m — far outside the 18 m
      proximity fuse. Raising `MaxRange` (9→15 km) or the gain (0.1→0.3) each produced the
      occasional hit but the gain change made guidance noisier (a unit test caught a missile turning
      the *wrong* way). **Done (Phase 9):** two-part fix. (1) **Maneuvering-aware seeker** — new
      `Sensors/KalmanTrack.cs`, a 9-state constant-acceleration Kalman filter (`[pos, vel, acc]`)
      whose acceleration process noise *adapts* to the target's turn via the
      normalized-innovation-squared (raise gain on a hard turn, lower it on a steady target);
      `Missile.SeekerTrack` is now a `KalmanTrack` and `Steer` aims at the full CA lead point (`pos
      + vel·tGo + acc·tGo²/2`). (2) **Speed/range** — the deeper root cause was that the IR missile
      (420 m/s) was *slower* than a fleeing target's afterburner (590 m/s), so it could never close
      and expired a few km off; raised to 850 m/s (~Mach 2.5, faster than the target) with a 28 km
      range budget so it has the energy to close from launch range. The seeker's time base is the
      missile's own age (`m.Age`) so the velocity estimate stays well-defined whether the sim is
      driven by `Tick` or stepped directly. Verified: `Ir_Missile_Closes_On_A_Turning_Target` (a
      hard ~3 g circular evade) now converges to < 100 m, and the full Skirmish canary still
      converges to a decisive outcome (the EW flares now defeat most inbound IR — a realistic
      trade-off).

## Later (post-prototype)
- [x] **TacView telemetry export** — **done 2026-11-18**
      (`src/AirCombat.Core/TacView/TacViewExporter.cs`). Emits the
      [TacView](https://www.tacview.net/) **ACMI** format (`text/acmi/tacview` v2.2) so battles can
      be replayed in the free 3D TacView viewer:
  - `frame` → `#time` markers; `aircraft`/`missile`/`ground`/`ship`/`bullet` → object records (hex
    id + `T` + `Type` + properties); `event` → `0,Event=…` (`Destroyed` + `Message`); `weather` → a
    `Message` event; `map` → `0,Theater=…`.
  - **Format note:** the TODO's "tacview.log" was a loose reference — the real `tacview.log` is
    TacView's *app* debug log, not a telemetry format. ACMI is the only format TacView reads for
    replay, so that's what we emit. The conceptual record names map onto ACMI constructs as above.
  - Coordinate transform: `GeoTransform` (local meters ↔ WGS84) on `BattleArea`; each
    `IEntity.ToGeo` uses it. **Angles are converted radians → degrees** (ACMI uses degrees; sign
    conventions already match).
  - Hooked into `BattleSimulation` as a pure observer (reads state, never mutates, never touches the
    sim RNG → determinism preserved); `--tacview <file>` flag in the terminal app.
  - Validated against the official ACMI spec; 6 parse tests in `TacViewExporterTests` (header, one
    frame per tick, valid geo/attitude, missile/ground/ship records, events, byte-identical
    determinism).
  - **Known trade-off:** writes every live entity every tick (10 Hz), so a full battle is a large
    file (~80 MB). ACMI delta-encoding (omit unchanged properties) would shrink it; deferred.
- [x] **Rtb→crash: "returning to base" is a death sentence.** When a jet's fuel drops below reserve
      the pilot enters `Rtb` and `NavigateTo`s its airfield — which sits at **sea level**
      (`BattleArea` bases are at Z=0). `NavigateTo` then commands a descent *toward that sea-level
      point*, and since a pilot never lands (any terrain contact = crash, per M6), the jet glides
      down and strikes the ground ~15 km into its return leg instead of landing. In a small (40×40)
      area this is a minor contributor, but in a large area it becomes the **dominant** cause of
      death: the 400×400 experiment (2026-11-23) ended **3 kills / 20 crashes** with 15 of 24 jets
      at zero fuel — a "fuel war", not an air fight. **Done (2026-11-25):** `Rtb` now actually
      lands. `Aircraft` gains `Landing` (in a controlled flare-down) + `Landed` (retired at base,
      still `Alive` — a survivor, not a loss). The pilot's `Rtb` state approaches the base at a safe
      altitude, circles it, then begins a controlled **flare-down** (slow descent, military power,
      wings level); the terrain-avoidance pull-up is suppressed *only while in `Rtb`* (restored the
      instant the jet leaves `Rtb`, e.g. an inbound missile triggers an evade). On touchdown the
      flight model retires the jet as `Landed` (a safe landing) instead of a crash; any *other*
      terrain contact still crashes (M6 stands). `BattleSimulation` raises a `Landed` event and the
      battle-end check uses a new `FlyingCount` (a landed jet is safe but no longer fighting, so a
      faction is done when it has no jets in the air — both-sides-landed with no kills is a "Mutual
      stand-down", not a destruction). The terminal summary shows `Landed` and a landed count.
      **Canary:** the modern battle now ends **14 kills / 0 crashes / 1 landed** (was the
      crash-dominated "fuel war"); the `Rtb_Jet_Lands_At_The_Base_Instead_Of_Crashing` test pins it.
- [x] **Multiple aircraft types per era (WWII prop, cold-war, modern) — data-driven, just add data**
      — **Done 2026-11-26:** sixteen new aircraft + five new missiles as JSON (no per-type code):
      **WWII** (8 props: P-51D, Spitfire Mk IX, F4U-4, Yak-9 vs Bf 109 G-6, Fw 190 A-8, A6M5 Zero,
      Bf 110 C-4 — guns-only, `radarRange: 0`, no data link, no countermeasures, `maxThrust ==
      militaryThrust` so the pilot's afterburner logic is a no-op) and **cold war** (8 early jets:
      F-86F, F-4C, F-5E, F-104S vs MiG-15bis, MiG-21bis, Su-15, MiG-23ML — radar but no data link,
      carrying the era's early missiles AIM-9B/AIM-7B/AIM-4C/R-3/R-5, all `reacquireDelay: 0`; the
      F-4C is gunless). New `Scenarios.WWII` (10×10 km, pure air battle — no ground units/ships) and
      `Scenarios.ColdWar` (20×20 km, standard ground/ship deployment) built on a shared `EraBattle`
      helper (the 40×40 placement geometry scales to the era box; `ModernBattle` refactored onto it,
      behavior-identical). Terminal: `--scenario wwii` / `--scenario coldwar`. Tests:
      `JsonLoadingTests` counts/ranges widened for the new eras (34 aircraft / 24 missiles; the
      "must carry ≥1 AAM" assertion relaxed to the documented guns-OR-missiles rule),
      `ScenarioTests` era fielding/loadouts, two new Slow full-battle canaries, `CliParseTests`
      scenario names. Determinism: purely additive — the existing ModernBattle/Skirmish canaries are
      unchanged (the new types sit in the data directory but are not fielded by the modern battle).
- [x] **Gun ammo data is a uniform placeholder** — all 18 `data/aircraft/*.json` files carried
      `gunAmmo: 600` regardless of the airframe's real cannon. **Done 2026-11-26:** each of the 17
      real airframes now carries its real cannon capacity — F-15EX 920 (M61A1 20 mm) · F-22 / F-16 /
      F/A-18F 480 (M61) · F-35C / F-35A 200 (GAU-22/A 25 mm) · J-10C 200 (23 mm Type 23-3) · MiG-31
      260 (GSh-6-23 23 mm) · Gripen 120 (BK-27 27 mm) · MiG-29 / MiG-35 / Su-35 / Su-30SM 150
      (GSh-30-1 30 mm) · Rafale 120 (M631 30 mm) · Su-34 200 (GSh-6-23 23 mm) · Typhoon 100 (MA13 27
      mm) · **J-20 0 — it has no cannon** (the only 5th-gen fighter without a gun; it still fights
      with IR missiles, so `HasAirToAirWeapons` stays true). The fictional Fencer stays at 600
      (prototype skirmish load). `JsonLoadingTests` now asserts "gun rounds *or* at least one AAM"
      (a weaponless airframe still fails) instead of "must carry gun rounds".
- [x] Air-to-air ARH missiles for fighters (true BVR duels) — **done 2026-11-18**: all three AAM
      guidance types (IR / SARH / ARH) are now data-driven `MissileType`s the pilot can fire, with
      the matching Fox 1/2/3 launch calls. See [CHANGELOG.md](CHANGELOG.md).
- [x] SEAD: attack SAM sites/radars (anti-radiation missiles, bombs) — **done 2026-12-10**:
      the *mechanism* landed in T3.2(c) (`MissileType.IsAntiRadiation` home-on-jam + ARM/SEAD
      seeking, the pilot's `TrySead` trigger, the anti-radiation exclusion from air-to-air weapon
      selection); the *content* landed in C5 (code `e71d8eb`): the generic `arm.json` stand-in
      replaced by the named AGM-88C/AGM-88E (F-15EX) + Kh-31P (Su-30SM) and the CBU-87/Mk-82
      bombs. The measured stand-off-suppression baseline is in the CHANGELOG (C5) +
      `docs/validation.md`. Naval strike stays deferred (ships are invincible by design until
      ship damageability exists).
- [x] **Radar sweeps/flicker and track quality over time** — **done 2026-12-10 (C7, code
      `5374f14`)**: the scan ripple (a 4 s rotation, ×0.75–1.0, per-observer golden-ratio
      phase) and the track confirmation (+30% on a held track, resetting after a 0.5 s fix
      gap) ride the *reported* radar quality on both the air and ground radar paths — the
      detection membership, the sensor selection, and the SEAD emitter picture are untouched.
      The two BVR legs reshaped (both edges grew); the WWII and SEAD legs stand
      byte-identical. See the CHANGELOG entry.
- [x] **Spatial weather** (moving fronts, wind shear) — the *time-varying global* weather was done
      in D1 (2026-11-26); this is the *spatial* part: conditions that vary by **location** and/or
      **altitude** (a front sweeping across the map, wind shearing with height). `Weather` is a
      field sampled per-entity (position/altitude-aware), and every consumer (sensors, flight model,
      missiles, pilots) uses a position-aware lookup instead of the single global `sim.Weather`.
      **Done 2026-12-02 as T3.3** (see [CHANGELOG.md](CHANGELOG.md)): **(a)** the field itself —
      `Weather.At(pos, mapWidth, mapDepth)` (wind shear with altitude + a moving front, both pure
      functions of (position, time); zero spatial parameters = constant field = bit-for-bit the
      historical behaviour) + the `FrontalPassage`/`Shear` presets; **(b)** every consumer samples
      at its own position via `sim.WeatherAt(pos)` (the modern battle's event stream is
      byte-identical to the T3.2 baseline for spatially-constant weather); **(c)** terminal
      `--weather front`/`shear` (the front's band scales to the map) + docs.
- [x] **T3.4 — Engineering hardening** (Tier 3 roadmap). Six sub-parts, in order — **all done
      2026-12-02** (a `7089692`, b `20b1f45`, c `b24d6c5`, d1 `9a2686a`, d2 `ab477e7`, e `db968d9`,
      f final commit of this branch).
  - [x] **(a) Explicit `DataLink` merge order** — **done 2026-12-02.** The link's per-aircraft and
        faction-shared contact pictures (and `BattleSimulation.GroundPicture`, which feeds them) are
        now **sorted by target id** instead of resting on `Dictionary` enumeration order — the same
        discipline as Q1 (coast tracks, 2026-11-27). The merge *values* are unchanged (an
        order-independent best-quality reduction); only the list order is now a total, stable,
        platform-independent sort. Consumers break ties by list position (a pilot's first head-on
        threat, a SAM's nearest-target tie), so this is a determinism contract, not a cosmetic.
        Outcome shifts slightly (modern battle 1 → 3 kills) but stays deterministic. Pinned by
        `DataLinkTests.Contact_Pictures_Are_Sorted_By_Target_Id` (fails on the pre-change code). See
        [CHANGELOG.md](CHANGELOG.md).
  - [x] **(b) Cross-platform golden-hash determinism canary** — **done 2026-12-02.** New
        `BattleFingerprint` (Core, dependency-free) reduces a battle to a stable, culture-invariant
        SHA-256 (event-type sequence + durable final state at 1 m + result). `DeterminismTests`
        asserts a fixed-seed modern battle hashes to a committed golden (computed on Windows; run in
        CI on Linux ⇒ verifies Linux-matches-Windows) and that the fingerprint is seed-stable /
        seed-distinct. `ci.yml` documents the future `windows-latest` matrix leg (added once that
        runner exists — the setup has only a Linux runner for now). See
        [CHANGELOG.md](CHANGELOG.md).
  - [x] **(c) Performance benchmark: 100 aircraft × 10k ticks under a budget** — **done
        2026-12-02.** `ScaleBenchmarkTests` gains a Slow sustained run: the 100-Fencer scenario (no
        ground/ships — isolates the air-to-air O(N²) sensor pass) for 10k ticks (1000 s) after a
        500-tick warm-up, under a 15 ms/tick average budget (measures ~4.7 ms/tick on the dev
        machine, a ~3× margin; fails on a regression to the pre-Phase-5 16.5 ms/tick). Catches a
        long-run slowdown (memory growth / GC) that the 2000-tick per-tick benchmark misses. See
        [CHANGELOG.md](CHANGELOG.md).
  - [x] **(d) Outcome-distribution tests: 100 seeds per canonical matchup, kill ratio in a band.** —
        **done 2026-12-02 (d1 + d2).** **(d1)** the model fix: no active-vs-semi-active distinction
        existed (`IsRadarGuided` was one boolean, so the MiG-29's semi-active R-27 modeled exactly
        like the F-16's active AIM-120D). New `MissileType.IsSemiActive` (derived from the Fox
        convention: 2 = SARH) + a `WeaponsSystem` gate: a semi-active seeker tracks only while the
        launcher holds a live contact; illumination lost ⇒ blind ⇒ pitbull to the stale intercept
        solution. Measured (8v8, 100 seeds): kill ratio F-16/MiG-29 = **3.67** (11 vs 3); survivors
        797/789 (BVR engagements produce few total kills, so the edge shows in lethality, the
        standard metric). **(d2)** `OutcomeDistributionTests` (Slow): 100 seeds of that matchup
        (10k-tick cap) with the bands as regression headroom around the fixed (deterministic)
        aggregate — F-16 kill rate [0.04, 0.30], MiG-29 [0, 0.15], the F-16 never loses or ties,
        kill ratio ≥ 2.0 (the "decisive" threshold). The other canonical matchups (Spitfire vs Bf
        109, F-22 vs Su-35) follow with the T3.5 validation harness. See
        [CHANGELOG.md](CHANGELOG.md).
  - [x] **(e) Fuzz the JSON loaders** (missing / negative / huge fields) — **done 2026-12-02.** The
        three data loaders are the gate between untrusted data files and the sim. Extended their
        validation to every field (aircraft: 23 new checks; missile: speed / pk / ranges / fuse /
        seeker / energy fields; map: size / geo origin / heightmap cell size) — non-physical values
        are rejected with a descriptive `InvalidDataException` naming the JSON field; documented
        sentinels (0 = none / legacy) and huge-but-finite values still load. Pinned by
        `LoaderFuzzTests` (112 cases: missing / negative / huge / malformed for every field of all
        three loaders). All shipped data still loads; no battle changes (golden canary verifies).
        See [CHANGELOG.md](CHANGELOG.md).
  - [x] **(f) CI: remove the PAT URL rewrite for public repos; fix the ICU issue instead of masking
        it with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT`.** — **done 2026-12-02.** The invariant flag
        (added 2026-11-27, no stated reason) masked culture-dependent code. The audit found real
        dependencies in product output: the web viewer's SVG (a comma-decimal browser would parse
        "123,4" as two numbers and break the geometry), `Weather.Summary` / `Vec3.ToString`, the
        terminal CLI parsing (`--scale 0.5` rejected on a comma-decimal machine) and the rendered
        frame. Every numeric format/parse in product code is now culture-explicit (invariant),
        pinned by new `CultureRobustnessTests` in all three test projects (9 cases: invariant vs
        de-DE, byte-identical). `ci.yml` drops the invariant env and the PAT `insteadOf` rewrite
        (checkout uses the built-in `GITHUB_TOKEN`). See [CHANGELOG.md](CHANGELOG.md).
- [x] **T3.5 — Validation harness** (Tier 3 roadmap) — **complete 2026-12-03** (all six sub-parts
      done; the unit-(f) commit closes it). Defined the canonical engagements, validated their
      outcome distributions (Pk, exchange ratio, time-to-kill) against documented bands, and exposed
      the matrix via `--validate` + a Slow test category. Six sub-parts, in order:
  - [x] **(a) Canonical engagement definitions** — **done 2026-12-02.** New
        `Validation/CanonicalEngagement` (Core): a declarative matchup (era, the two airframes, 8v8
        symmetric deployment, skill, altitudes, 10k-tick cap) whose `CreateScenario(roster, catalog,
        seed)` produces the battle `Scenario`, generalizing the T3.4(d2) inline builder (the
        F-16vMiG-29 geometry stays bit-identical to it — the merged d2 canary passes unchanged). The
        three canonical matchups: F-16 vs MiG-29 (BVR), Spitfire Mk IX vs Bf 109 G-6 (WWII
        dogfight), F-22 vs Su-35S (stealth BVR). See [CHANGELOG.md](CHANGELOG.md).
  - [x] **(b) Outcome metrics** — **done 2026-12-02.** New `Shot` record +
        `BattleSimulation.ShotRecords` (diagnostic-only, the `LockLosses` pattern): every missile's
        and gun round's terminal resolution (hit / kill / miss / expired / out-of-energy / terrain /
        left-area + closest approach + decoyed flag), recorded by `WeaponsSystem`. New
        `Validation/EngagementOutcome`: kills per faction, exchange ratio, Pk per weapon,
        time-to-first-kill, survivors / crashes / landed. See [CHANGELOG.md](CHANGELOG.md).
  - [x] **(c) Validation matrix + bands** — **done 2026-12-02.** New `Validation/ValidationMatrix`
        (runs N seeds of each engagement, aggregates the outcomes, compares them to the bands) +
        `Validation/ValidationBands` (per-engagement regression bands around the measured 100-seed
        baselines). All three matchups measured (100 seeds each); the setup, the measured baselines,
        the historical expectations, and the bands are in `docs/validation.md`. See
        [CHANGELOG.md](CHANGELOG.md).
  - [x] **(d) `--validate` CLI mode** — **done 2026-12-02.** The terminal runs the matrix
        (`--validate`, 100 seeds by default, `--seeds <n>` to override), prints a per-engagement
        report (measured aggregate + one PASS/FAIL line per band), and exits non-zero if any band is
        violated. See [CHANGELOG.md](CHANGELOG.md).
  - [x] **(e) Slow test category** — **done 2026-12-02.** `OutcomeDistributionTests` becomes the
        matrix canary: the three canonical matchups × 100 seeds, each aggregate checked against the
        shared `ValidationBands` (the d2 F-16vMiG-29 bands moved into `ValidationBands` in (c); the
        two new matchups get their bands from the same measurement). See
        [CHANGELOG.md](CHANGELOG.md).
  - [x] **(f) TacView eyeball checks** — **done 2026-12-03.** The three engagements are registered
        as terminal scenarios (`--scenario f16vmig29` / `spitfirevbf109` / `f22vsu35`) so a single
        canonical battle can be exported (`--tacview`) and eyeballed for geometry and energy; the
        eyeball workflow (incl. the tick-cap requirement for the BVR fights) is documented in
        `docs/validation.md`. See [CHANGELOG.md](CHANGELOG.md).
- [x] Pilot chatter / communications — radio calls between pilots (e.g. "bandit bandit", "Maverick
      inbound", "break break break", "contact at 6 o'clock") emitted as sim events. Data-driven call
      phrases keyed to pilot state / maneuver / contact picture (honest sensing: a pilot only
      reports what its own sensors + data link show); surfaced in the terminal HUD and as TacView
      `Message` events. **Done 2026-11-18** (see [CHANGELOG.md](CHANGELOG.md)).
- [x] **Bingo fuel / Winchester status calls** — the pilot calls its own fuel and weapons state over
      the net, so the net (and the HUD / TacView) knows when a jet is at bingo fuel or out of
      weapons. **Done 2026-11-26** (see [CHANGELOG.md](CHANGELOG.md)). Two new data-driven
      `RadioCallKind`s (a new enum value + a phrase entry each, per the no-per-type-classes
      convention):
  - **Bingo fuel** — called once when the jet's fuel crosses below `Model.FuelReserve` (the "bingo"
    point: must return to base now to arrive with reserve). This is the honest *fuel-state* call,
    distinct from the existing `Rtb` ("RTB, RTB") transition call — "Bingo" announces the fuel
    situation, "RTB" announces the decision to return. Both fire on the same reserve threshold;
    "Bingo fuel" is a *status* call made in addition to the tactical call (like Fox/Guns), gated on
    the rising edge (a `_wasBelowReserve` flag) so it is called once, not every tick. (Alternative:
    fold it into a single "Bingo fuel, RTB" transition call.)
  - **Distance-aware bingo (refinement)** — the fixed `FuelReserve` is a fraction of capacity, so it
    triggers the same regardless of how far the jet is from base. A realistic *bingo* =
    `distanceToBase / speed × burnRate + FuelReserve` (fuel to reach base + the reserve to hold on
    arrival) — all honest (own position, own speed, own burn model; the base is public map info).
    Computing it this way makes both the RTB trigger and the "Bingo fuel" call honest to the
    situation: a jet deep in the map RTBs earlier than one near base. This changes the RTB *trigger*
    (not just the radio call), so it shifts battle dynamics — verify the canaries.
  - **Winchester** — called once when the jet runs out of all air-to-air weapons
    (`!Loadout.HasAirToAirWeapons`: no missiles *and* no gun ammo). The pilot detects the
    *transition* from armed to unarmed (a `_hadWeaponsLastTick` edge, mirroring the Guns-call
    `_firingGuns`/`_firingGunsLastTick` pattern) so it is called once, not every tick it is unarmed.
  - Both are honest (fuel + weapon state are the pilot's own state, no god view) and deterministic
    (no RNG). The plain fixed-threshold calls don't shift the battle dynamics; only the
    distance-aware refinement above does. Surfaced in the terminal HUD (cyan, like every radio call)
    and as TacView `Message` events automatically (the exporter already emits all `Radio` events).
  - **Tests:** `RadioTests` (the two static phrases) + `PilotTests` (Bingo on the reserve crossing,
    once not every tick; Winchester on the last-weapon-expended edge, once not every tick; and that
    neither shifts the battle outcome).
- [x] Sample heightmap terrain maps — **done 2026-11-18** (Phase 6): `data/maps/ridge.json` (a
      north-south ridge, 10×10 grid @ 4 km cells, peak 1500 m) and `data/maps/hills.json` (an
      asymmetric hill, peak 1000 m); both load via `MapLoader` and are selectable with the
      terminal's `--map <name|path>` flag.
- [x] Replay files (seed + input log) — **done 2026-12-10** (C6, code `9aa055b`):
      `ReplayFile` records the inputs + the outcome fingerprint; `--record`/`--replay`
      rebuild, re-run, and verify the battle reproduced byte-for-byte.
- [x] **Web frontend (Blazor WebAssembly) — read-only viewer** — **done 2026-11-25** (milestone 1):
      `src/AirCombat.Web` runs the deterministic `AirCombat.Core` sim **in the browser** via .NET
      WebAssembly and renders the battle as an **isometric SVG** map (the ground plane as a diamond
      with a grid; aircraft as heading-oriented darts lying on the tilted plane, sized by altitude,
      labeled with their callsigns (toggleable) and a hover tooltip, with dashed drop-lines to the
      ground; missiles/bullets as dots; ground/ship as shapes; "×" crash markers for downed jets) +
      a HUD (clock, per-faction strength, result, event log) + playback controls (scenario, seed,
      play/pause, 1×/2×/4× speed). The data-driven aircraft/missile JSON ships as **embedded
      resources** (a browser has no filesystem) and loads via the Core loaders' `LoadJson` — no Core
      change. All rendering logic is C# (Blazor render tree → SVG) and unit-tested in
      `tests/AirCombat.Web.Tests` (26 tests: embedded data loading, isometric projection, rendering
      rules, sim→frame bridge, determinism, terrain). Since the terrain work (2026-11-25) it also
      renders the map's heightmap as an elevation-shaded 3D surface (with a "Map" selector: default
      flat + the embedded maps, including the real-world Samos Strait) and places bases/drop-lines
      on the terrain. Since the interactivity work (2026-11-25, milestone 2) the player is a
      general: a "Squadrons" panel in the HUD lists every squadron (faction, current order,
      strength) and the player selects one and issues Engage / Move / Hold / RTB orders into the sim
      (the same policy as the terminal's command handler). Serves with `dotnet run --project
      src/AirCombat.Web`.
- [x] Web frontend **interactivity** — send squadron orders (select + engage/hold/rtb) back into the
      sim from the browser. **Done 2026-11-25** (milestone 2; see [CHANGELOG.md](CHANGELOG.md)).
- [x] **Audio endpoint selection (decision #6) — NAudio WASAPI backend + endpoint picker
      (W3 follow-up; landed 2026-12-14).** The spike (2026-12-14) verdict: **NAudio 2.4.0**,
      API compile-verified against the shared `WaveformSynth` (spike program: `src/AudioSpike`,
      gitignored scratch — enumerates the active render endpoints, plays a synth buffer to the
      default device, to each endpoint, and to two at once — decision #6's "optionally both",
      the W5 TV + desktop case): `MMDeviceEnumerator.EnumerateAudioEndPoints(DataFlow.Render,
      DeviceState.Active)` + `WasapiOut(MMDevice, AudioClientShareMode.Shared, false, 200)` do
      enumeration + per-endpoint playback in a few lines; `MMDevice.ID` (a GUID string)
      round-trips through `MMDeviceEnumerator.GetDevice(string)`, so the settings dropdown
      persists the choice. Hand-rolled COM (`IMMDeviceEnumerator` + a WASAPI client) is ~200+
      lines of interop for the same result — and the front-end dependency rule allows NAudio
      (zero-NuGet is Core-only). Runtime verification is done (2026-12-14): the dev host's
      Smart App Control blocks newly built binaries, so the spike ran in-process instead — a
      PowerShell `Add-Type` compilation referencing the real NAudio 2.4.0 assemblies
      (known-reputation files; only freshly built binaries are blocked;
      `src/AudioSpike/EndpointSpike.ps1`) — on the dev host's three active endpoints
      (2× HDMI-to-LG + Realtek digital): enumeration + default-endpoint resolution +
      per-endpoint playback + simultaneous dual-endpoint playback — 5/5 checks PASS.
      **Landed:** `CockpitAudio` plays through one NAudio WASAPI output on the chosen endpoint
      (the shared `CockpitMixer` — looped/one-shot DSP, 19 tests — feeds it; the shared
      `AudioEndpointSettings` owns the choice + the saved→default fallback rule, 11 tests); the
      settings screen grew an audio output picker (menu `O` / gamepad `B`, `audio.json` beside
      `bindings.json`); a device that dies mid-flight is rebuilt chosen→default, and no
      endpoint at all = a silent flight, not a crash. Fast suite 1,554 green; build 0 warnings.
- [ ] **FL350-450 BVR measurement legs** — the F-16 vs MiG-29 leg landed 2026-12-14
      (`HighAltitudeBvrTests`: 11,000/13,000 m deployment, 12,000 m engage point, Slow+Nightly —
      the canonical matrix deploys at 8-10 km, ~26-33k ft, so the FL350-450 band was unmeasured).
      First read (5 seeds): the F-16's edge reads 5.33 vs the canonical leg's 4.23 (n=5 scatter —
      a band needs the nightly seed count), gun kills still dominate, the R-27 is dead at the band.
      Natural extension: the F-22 vs Su-35 stealth-BVR leg at the same band (same shape, airframes
      swap); then, if the character holds at the full seed count, derive bands and decide whether
      it graduates into the matrix (a sixth leg = an epoch-boundary re-derivation).
- [ ] **Unity 3D front-end** consuming AirCombat.Core (a separate effort from the web one; the
      terminal's `IScreen`/`IInput` seam from R12 is console-specific — a second front-end consumes
      the unified `AllEntities` view directly, as the web viewer does).
- [x] Scale pass: 100+ aircraft performance — **done 2026-11-18** (Phase 5: D2/D3/D4 + DataLink
      precompute + 100-aircraft benchmark test; 16.55 → 3.61 ms/tick, ~4.6×)

## Housekeeping
- [x] **`AGENTS.md` "no git repo yet and no CI" is stale** — there is now a git repo + a Gitea
      remote (`origin`). **Done (Phase 8):** updated the line (repo on Gitea + CI) and added a CI
      workflow (`.github/workflows/ci.yml`, `dotnet build` + `dotnet test` on push to `main` + PRs)
      so the 147-test suite runs on every push.
- [x] Fixed all eleven Medium review findings (M1–M11): honest ground-radar contacts + Doppler
      velocity (M1), symmetric altitude error (M2), null-safe pilots (M4), consistent
      `HasAirToAirWeapons` (M5), kill-on-terrain-contact (M6), redirected-output guard (M7), robust
      CLI parsing (M8), honest ship health (M9), per-era `Geo` origin (M10), and a per-missile
      seeker (M11). All 21 tests green; a full Skirmish still converges with kills.
- [x] Fixed all three High review findings (H1 entity-ID collision, H2 missile-fuse tunneling, H3
      god-view aim/fire) + M3 (gun faction check). See [CHANGELOG.md](CHANGELOG.md).
- [x] Full-project code review (2026-11-17) — findings captured in the "Code review findings"
      section above (3 High, 11 Medium, 14 Low, 13 Latent, 2 design).
- [x] Updated `AGENTS.md` to describe the real project (layout, architecture, conventions, gotchas).

---

## Done

Completed work is logged in [`CHANGELOG.md`](CHANGELOG.md) (moved out of this file
2026-11-27 to keep `TODO.md` a lean working file).

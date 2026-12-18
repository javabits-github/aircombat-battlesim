# Passive-sensing plan — the ESM/DLR first-look gap (2026-12-18)

The user question (2026-12-18): *why does it seem like the Russian aircraft in
`modern` detect the US aircraft first — is that accurate and realistic?* The
measurement below says the observation is **real, systematic, and by design** —
the sim's stealth model has the **RCS half** of the real airframe's advantage
(low cross-section shrinks the enemy's radar range) but not the **sensing half**
(passive ESM/DLR that sees emitters without emitting, LPI radar modes, AEW +
Link-16 fusion). The result inverts the real-world dynamic: the *emitting* side
wins first look, because the *silent* side has no long-range passive sensor.
This plan scopes the fix: an **ESM passive-detection channel** (S1–S3), the two
adjacent levers (S4 LPI, S5 AEW fielding), and what stays parked (S6,
triangulation). **It is a proposal — no unit is started. Decisions Q1–Q7 are
open** (the S1-scope question Q3 and the S3 go/no-go Q4 gate the rest).

## The measured baseline (2026-12-18)

A probe replicating the terminal's `modern` battle exactly (roster + missile
catalog + seed; per-tick sampling of each aircraft's `OwnContacts` and full
`Contacts` picture) over four seeds:

| seed | Blue first own-sensor fix | Red first own-sensor fix |
|---|---|---|
| 20261116 (default) | T+01:34.6 (F/A-18F, radar, 109.3 km → MiG-35) | **T+01:19.6** (MiG-31, radar, 163.7 km → F/A-18F) |
| 1 / 2 / 3 | T+01:33.5–34.8 | **T+01:19.6** (identical — the opening geometry is RNG-free) |

Red wins first look by ~14 s in 4/4 seeds. The first-shot race is seed-dependent
(Red first on 20261116/3 at T+02:42–43; Blue first on seeds 1/2 at T+02:52–53)
— but the first *detection* never is.

### The three mechanisms (all deliberate, none a bug)

1. **EMCON (T2.4b)** — `Pilot.Update` sets
   `RadarOn = RadarServiceable && (!Model.Stealth || State == Attack)`: the
   F-22/F-35A/F-35C (`"stealth": true`) fly **radar-off in every state except
   Attack**. They make zero radar fixes for the first ~5 minutes; their first
   contact of any kind is **IRST at 9–12 km** (T+05:08+, the merge), then radar
   fixes at 16–74 km once Attack turns the radar on.
2. **Geometry + radar data** — Blue's forward slots carry its shortest-radar
   jets (F/A-18F 130 km, F-16 120 km); its long-radar carriers sit *behind*
   them (F-15EX 180 km, slot 3) or are silent anyway (F-22 200 km, slot 0).
   Red fields the MiG-31 (200 km radar) one slot behind its forward pair:
   200 km × 0.45^0.25 × 0.95 sensor gate ≈ **164 km** reach against Blue's
   forward jets, versus Blue's ~109 km the other way.
3. **No passive channel** — the RWR picture (`BuildRwrPictures`) is a *warning*
   ("an enemy radar is tracking me"), never a track; IRST (15–18 km) is the
   only long-range passive sensor, and it needs a heat signature. There is no
   ESM/DLR. So the silent side literally has nothing to see with at range.

### What the sim already gets right (the baseline to keep)

- **The RCS^0.25 physics work.** Red's radars see the F-22 at **17–50 km** and
  the F-35s at **15–79 km** (aspect-dependent lobes via `RcsAt`), against
  **98–170 km** on non-stealth Blue. Stealth shrinks detection range exactly as
  the radar equation says; once the stealth jets merge they are near-invisible.
- **Silent jets make no radar fixes** — the `RadarOn` gate in both
  `SensorSystem.UpdateContacts` (range → 0) and `BuildRwrPictures` (a silent
  jet is not an emitter; no phantom RWR track during the coast window).
- **The F-35 already fights like an F-35** — at T+05:42 the F-35C fires an
  AIM-120D on a *datalink-shared* track with no own-sensor track at all (the
  ARH fire-and-forget exemption). Silent, networked, cooperative engagement —
  real doctrine, already in.
- **The T2.4b Attack-decision relaxation exists** (`PilotWeaponEmployment`,
  the `TrackQuality` rejection carve-out): a stealth jet holding a *fresh
  passive* contact may enter Attack, then turn the radar on and fire on the
  live fix. The seam this plan extends is already designed and tested.

### The realism gap

In the real world the US side would **still detect first** — not with its
radar, but with the sensing half of the stealth advantage that this sim does
not model:

- **ESM/DLR**: the F-35's ASQ-42 and the RWR arrays on every modern jet
  geolocate emitting radars (Su-35's N011M, MiG-31's Zaslon) at ranges
  *beyond* the emitter's own detection range, without emitting. The emitting
  side is the exposed side.
- **LPI radar modes**: APG-77/81 track while degrading the enemy's RWR picture;
  here `RadarOn` is binary (silent or full illumination).
- **AEW + Link-16 fusion**: the E-3/E-2D picture (K1 already models
  `AirframeRole.Aew` — "a big radar + the link") extends first look past 400 km;
  the `modern` scenario fields no AEW on either side.
- (Minor, the other direction: Red radiates constantly with no emission
  discipline, and the sim gives the F-22 an IRST it does not really carry —
  G2 verified the IRST field set as-is; noted, not chased here.)

## Design principles

- **ESM is a sensor like the others.** A pure function of geometry + data, no
  RNG — the same determinism contract as RCS, clutter, the notch, and the
  jammer load ("pure geometry in, honest noisy estimate out"). It rides the
  existing Track filter, the X11 coast, and the datalink merge for free.
- **It detects emitters, not aircraft.** A radar-off jet is invisible to enemy
  ESM. That single property is what flips the first look: the silent side sees
  the emitting side; the emitting side sees nothing new.
- **Honest sensing.** ESM gives a *coarse* picture: bearing is good, range
  (amplitude-comparison) is poor; quality sits below IRST's floor, and the
  track is never fire-control quality in S1/S2. No god view: the ESM branch
  reads the target's true geometry exactly like the RCS/jammer reads do, and
  what it *reports* is the noisy estimate.
- **Data-driven.** One optional per-airframe JSON field; absent = no channel
  (WWII and cold-war battles are bit-identical unless data opts them in).
- **Central knobs.** New constants live in `Tuning` (a documented `Tuning.Esm`
  class beside `Ew`/`Gate`/`Guidance`), registry-tested like the rest of B3.

## Units

### S1 — The ESM passive-detection channel (M) — the core unit

**Sensor.** New `SensorType.Esm` member ("Electronic support measures — passive
detection of emitting radars"). A new branch in `SensorSystem.UpdateContacts`,
beside the IRST branch, per observer–target pair:

- **Emitter gate**: the target must be radiating — `e.RadarOn` (airborne radar)
  or its EW suite jamming (`GetEwSuite(e.Id).Jamming`, the same predicate
  `AntiRadiation` already uses for emitter selection). A silent jet yields no
  ESM contact, ever. S1 is **air-to-air only**; ground emitters are S6 (parked).
- **Range**: `esmGain(observer) × emitter.Model.RadarRange × EsmPhysics`
  `× jammer boost`. A new `EsmPhysics` static class (the `IrPhysics`
  precedent — pure, RNG-free):
  - `AspectFactor` — an RF lobe shape, the mirror image of the stealth logic:
    an emitter's main beam is loudest ahead of it, sidelobes aft. Observer
    inside the main lobe (emitter pointing at the observer): 1.0; broadside
    ~0.6; aft ~0.35 (proposed anchors, calibration-settled). This makes
    first look geometry-dependent — a jet turning its nose away shrinks its own
    passive signature — exactly like the RCS lobes do for radar.
  - **Jammer boost**: a jamming target is *louder* — × `JammerBoost` (proposed
    1.5, `Tuning.Esm`; Q5). Consistent with home-on-jam: the AGM-88 already
    treats a jammer as the best emitter in the sky.
  - **Weather**: none (RF passes; unlike IR, no cloud/precipitation factor).
    Documented, deliberate.
  - The linear scaling in the emitter's `RadarRange` is an **empirical
    simplification**, not the naive radar equation: the free-space comparison
    (passive range ∝ √P, active ∝ P^0.25 ⇒ r_esm ∝ r_emitter²) overestimates by
    orders of magnitude, because real emitters buy range with processing gain,
    not raw power. The per-airframe gain absorbs the ratio; values are sourced
    and plausibility-gated per the Track G discipline (G4/G5), proposed band
    **1.0–1.6** for modern airframes (F-35/F-22/J-20 at the top — the ASQ-42 /
    ALR-94-class receivers; 4th-gen mid; the MiG-29's passive suite at the
    bottom). At the top of the band the F-35 sees the MiG-31's Zaslon at
    ~260–320 km — first look flips inside the opening minute, which is the
    point; the calibration unit owns the exact numbers.
- **Quality / error**: `quality = 0.35 + 0.25·(1 − dist/range)` (below IRST's
  0.5 floor — the coarsest picture in the fleet), `error = 300 + dist·0.04`
  (versus radar's `120 + 0.012·d` and IRST's `150 + 0.02·d` — amplitude
  ranging is weak). `Better()` is a best-quality reduction, so ESM loses to
  every live sensor automatically and only wins where nothing else sees — no
  selection changes needed.
- **Never launch-worthy (S1/S2)**: `Contact.IsLaunchWorthy` excludes
  `InfraredSearch` today; `Esm` joins the exclusion. The passive picture is
  awareness, not fire control — the same honesty rule IRST carries.
- **The Attack-relaxation exclusion (Q3)**: the T2.4b carve-out in
  `PilotWeaponEmployment.InEnvelopeReason` counts any *fresh* passive contact
  toward a stealth jet's Attack **decision**. Without an explicit exclusion, S1
  would silently hand the F-22/F-35 Attack entry (and then illumination, and
  then shots) on a 200+ km ESM cue — a behavior change masquerading as an
  awareness unit. **Recommendation: exclude `Esm` from the relaxation in S1**
  (awareness only; the pure first-look flip is measurable on its own), and let
  S3 own ESM-cued attack with its own envelope gates.
- **No other consumer changes**: `BuildRwrPictures` reads `Source == Radar`
  only (ESM neither warns nor is warned — detecting passively is silent);
  `RadarState` is the own-radar's state (unchanged); ARM re-selection reads
  emitters directly (unchanged — ESM is awareness, the ARM is the weapon);
  the shot records, `AarReport`, `EngagementOutcome`, and the new
  `BattleSummary` are all shot-record-based (unchanged). The `SensorType`
  switch sites (TacView exporter, any renderer label) get the new member —
  the build catches every exhaustive switch.

**Data.** `AircraftModel` gains an optional `esmGain` (double, 0/absent = no
channel); `AircraftModelLoader` parses it; the 18 modern airframes get values
in the 1.0–1.6 band (calibration unit sources them). Fencer, the WWII props,
the cold-war jets, and the K1 support airframes get none → those battles are
**bit-identical** (the E3 is S5's business, and it radiates like any big radar).

**Tests.** `EsmPhysics` unit tests (lobe anchors, linear emitter scaling,
jammer boost, weather-independence); `SensorSystem` integration on the
`SimFixture` quartet (a radiating target is detected at gain × range; a silent
target never is; ESM quality < IRST quality; ESM is never launch-worthy; the
coast behaves like the other passive sources); the G5-style data-completeness
extension (modern airframes carry a plausibility-gated `esmGain`); a **fast
first-look canary** (two radiating + one silent fixture jet: the silent jet's
first fix is ESM, earlier than any active fix) and a **Slow measurement leg** on
the `modern` seeds pinning the battle-level flip (Blue's fleet-first own-sensor
detection ≤ Red's, source `Esm`) — the `HighAltitudeBvrTests` structure-assert
pattern, not a band.

**Validation.** The golden **moves** (ESM tracks fire the radio calls at S2's
semantics — and even bare `Bandit` calls at S1 if Q2 lands later: the
fingerprint hashes the event-type sequence). Re-pin per the T4.1(a)/T4.3(a)/(b)
precedent — re-derive, never hand-edit. The matrix bands should **hold** at
S1/S2 (Q3-excluded: no launch dynamics change; the canonical F16vMig29 and
F22vSu35 matchups see no firing-behavior change — F-22 is silent and invisible
to ESM, Su-35's ESM picture changes nothing the AI acts on). Verify, don't
assume: the 20-seed subset before the re-pin.

**Definition of done.** The `modern` first-look flip measured on the seed
subset (Blue first, ESM-sourced, inside the opening minute); the F-22/F-35
first contact is an ESM track at 150–300+ km instead of IRST at 9 km; silent
jets still invisible to enemy ESM (the canary); golden re-pinned; fast suite +
canary subset green; `docs/status.md` updated in the same commit.

### S2 — Fleet picture + radio semantics (S)

- **Datalink: free, verify only.** ESM contacts live in `OwnContacts` →
  `BuildFactionPicture` shares them like any contact (latency, range quality
  falloff, jammer-degraded picture all apply). The effect is the real one: an
  F-16's picture carries the F-35's passive track on a MiG-31 300 km away —
  Link-16 DLAR sharing, no new machinery. Verify the shared-ESM-track merge
  (best-quality reduction, no double counting) in a test.
- **Radio (Q2).** `PilotRadio.UpdateReportedContacts` calls a *new* enemy
  contact in `a.Contacts` — today any ESM track would raise "Bandit" at
  300 km, which overstates a passive suspect as a fire-control-grade report.
  Options: **(a) a new `RadioCallKind.Suspect`** ("suspect bandit, passive
  track" — proposed; honest phrasing, squadron dedup unchanged, one phrase in
  `AI/Radio.cs`); (b) ESM-only pictures stay silent (loses the log signal);
  (c) treat as `Bandit` (inflates the calls). Recommendation: (a).
- **Display.** Sensor labels where contacts render (terminal log lines, web
  viewer if it surfaces sources); the HUD is unaffected (it reads the HUD
  frame, not contacts).

**Tests.** The shared-ESM merge; the Suspect call (kind, dedup across sources —
a radar fix on an already-called target stays silent); the guns-only/WWII
bit-identity. **Validation.** Golden moves again (the call sequence); re-pin.

### S3 — The silent shot: ARH on ESM cue (M–L, gated on Q4)

The behavior unit — what makes the passive picture *tactical*, and the F-35's
real doctrine ("silent warrior": ESM-cue, launch, stay dark).

- **The shot.** A stealth airframe holding a fresh ESM track may launch an
  **ARH** (fire-and-forget only — SARH needs illumination it refuses to emit,
  IR needs a heat fix) within a **reduced envelope**: `dist ≤ EsmLaunchPct ×
  type.MaxRange` (proposed 0.65, `Tuning.Esm` — committing on a coarse track
  before the seeker owns it), with the existing aspect and no-escape gates
  evaluated on the ESM *estimate* (coarse in → honest misses out; the Pk
  degradation is the physics, not a penalty).
- **Decision/gate agreement** per the T4.3(c) precedent: the pilot plans it
  (`PilotWeaponEmployment`) and `WeaponsSystem.TryLaunchMissile` re-applies the
  same predicate — one source, two readers.
- **Midcourse rides the network.** The ARH keeps the launcher's `Contacts`
  (datalink included — `MissileGuidance`'s ARH path already does this): allied
  radar tracks feed the updates, the launcher's own ESM track feeds the coarse
  ones, and if the picture is lost the missile goes pitbull / coasts on its
  last fix — the existing `LockLoss` record and pitbull logic already capture
  that failure honestly. No new guidance machinery.
- **The launcher stays silent**: `RadarOn` false through the shot — no fire-
  control emission, no RWR warning. The defender's first cue is the missile's
  MAW at close range. That asymmetry *is* the realism.
- **Scope (recommendation)**: stealth airframes only — a radiating jet already
  has radar tracks and needs no ESM cue; limiting to stealth also bounds the
  band movement.

**Validation.** This is where the bands move for real (F22vSu35: silent long
shots; `modern`: Blue shoots first, from beyond Red's look). Full matrix
re-derivation (character-preserving, ±20% discipline), golden re-pin, the
20-seed subset + nightly before/after. New tests: the envelope gate (ARH-only,
within pct, aspect/no-escape on the estimate), the gate/pilot mirror, the
midcourse update paths (ally-holding updates the silent shot; lost picture →
the existing LockLoss/pitbull behavior), and the RWR silence (no warning raised
on the defender by the launch itself).

### S4 — LPI emission modes for the AESA jets (L, parked)

`RadarOn` is binary today: silent or full illumination. Real APG-77/81 have
low-probability-of-intercept modes — the jet gets a fix while the enemy's RWR
picture degrades. The honest model touches a lot of semantics: `RadarState`
gains a level (or an `EmissionLevel`), `BuildRwrPictures` reads emission level
(not a boolean), the jammer gate, SARH illumination (is LPI illumination?),
and ARM home-on-jam. Parked behind S3's measurement — if the silent shot
already delivers the doctrine, LPI is the refinement, not the fix.

### S5 — Fielding AEW in `modern` (S, independent — K1 already built it)

Status decision #7 resolved the modeling (`AirframeRole.Aew` — "an AWACS is a
big radar + the link"); the E-3 exists in `data/aircraft` and is simply not
fielded in `ModernBattle`. Fielding it (Q6: Blue only first, proposed — the
real asymmetry; both sides is the balanced alternative) changes scenario data:
golden moves, the picture extends past 400 km, and the E-3 itself becomes an
ESM target (S1 synergy — the big radar emits, so the enemy's passive suite
sees it). Independent of S1–S3; can land in any order (coordinate the re-pins).

### S6 — Ground-emitter ESM / SEAD awareness (M, parked)

The `GroundContacts` picture already exists (own radar sees ground emitters —
the SEAD/ARM picture). Passive ESM on *ground* radars would give SEAD awareness
without emitting. Redundant with the existing picture at current scales;
parked until the air-to-air channel lands and is measured.

### Parked — networked passive geolocation (triangulation)

Single-platform ESM here carries an amplitude-comparison range estimate. The
deeper model — two or more platforms' bearings intersecting into a range fix
via the datalink — is a bigger physics lift (and the datalink merge would need
source-tagged bearing tracks, not positions). Parked; noted so the simplification
is on the record. (TODO R8's "passive bearing+range" is the MAW/RWR estimate
tests — a different surface.)

## Decisions (open)

1. **Q1 — Data shape**: per-airframe `esmGain` (multiplier on the emitter's
   radar range — **proposed**: scales naturally with emitter power, one number
   per airframe) vs an absolute `esmRange` against a reference emitter
   (more physical, needs the reference documented).
2. **Q2 — Radio semantics** for an ESM-only picture: a new `Suspect` call
   kind (**proposed**) vs silence vs `Bandit`.
3. **Q3 — S1 scope**: ESM excluded from the T2.4b Attack-decision relaxation
   (**proposed** — awareness only, the first-look flip measured clean) vs
   included (stealth jets Attack on an ESM cue immediately — a behavior change
   this plan deliberately defers to S3, with envelope gates).
4. **Q4 — S3 go/no-go and timing**: build the silent shot after S1/S2 measure
   (**proposed** — same discipline as Track B→C: hand-verification/measurement
   before the behavior unit).
5. **Q5 — Jammer boost**: ×1.5 on a jamming target's ESM range (**proposed**,
   `Tuning.Esm`, home-on-jam consistency) vs no boost.
6. **Q6 — AEW fielding** (S5): Blue only (**proposed** first) vs both sides vs
   none.
7. **Q7 — Era data scope**: modern airframes only (**proposed** — the first
   look gap is a modern problem; cold-war jets had RWRs and can opt in later
   with data) vs all jet eras now.

## Validation plan (the whole plan)

- **Determinism**: the ESM branch adds no RNG — detection is pure geometry +
  data; the noisy estimate rides the existing seeded `MakeContact` draw. Same
  seed ⇒ same picture, by construction (the burn-through precedent).
- **Golden**: moves at S1 (event sequence — radio calls) and again at S2/S3;
  each re-pin re-derived per precedent, never hand-edited. The WWII, cold-war,
  and skirmish battles are **bit-identical** through S1/S2 (no `esmGain`
  data) — the fast suite's determinism canaries on those scenarios prove it.
- **Matrix**: S1/S2 bands expected to hold (verify on the 20-seed subset
  before re-pinning); S3 re-derives the bands (character-preserving ±20%, the
  epoch policy) with the canonical matchups as the measurement anchors.
- **New permanent checks**: the fast first-look canary (mechanism), the Slow
  modern-seed flip leg (battle outcome), the G5 data-completeness extension
  (plausibility-gated gains), and the `TuningRegistryTests` extension for the
  new `Tuning.Esm` knobs.

## Out of scope

SIGINT language/protocol modeling; per-airframe RWR *sensitivity* beyond the
gain (warning semantics unchanged); IRST upgrades (DAS/EOTS fidelity — G2
closed the field set); the F-22's anachronistic IRST field (noted, not chased);
ground ESM (S6, parked); triangulation (parked); multiplayer; the web/Windows
front-ends (the summary and HUD read records, not sources).

## Sequencing & sizing

```
S1 (M) ──measure + re-pin──▶ S2 (S) ──measure + re-pin──▶ [Q4 gate] ──▶ S3 (M–L) ──bands re-derived
S5 (S, independent — scenario data only; can land in any order, coordinate re-pins)
S4 (L, parked) · S6 (M, parked) · triangulation (parked)
```

S1 is the whole point of the plan — the first-look flip, measured and pinned —
and it is behavior-light by construction (Q3-proposed): after S1+S2 the
`modern` story reads *Blue sees first, passive, at 200+ km; Red's radars still
detect Blue's non-stealth jets at 100–170 km; the stealth jets stay invisible
to them and fight off the networked picture* — which is the real-world story,
told by the sim's own records. S3 then makes the passive picture lethal
(without it, the flip is informational); S4/S5 refine; S6 and triangulation
wait.

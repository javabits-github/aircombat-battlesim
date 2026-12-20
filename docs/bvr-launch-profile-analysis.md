# BVR launch-profile analysis — why the modern battle shoots at 6 km, not 90 (2026-12-20)

The user question (2026-12-20): *why do the modern scenario's jets go into the merge
without firing missiles at BVR range — it almost seems like they wait until WVR?* The
measurement below says the observation is **real, systematic, and by design**: the launch
gate **physically refuses BVR shots**, because the two-body no-escape envelope against a
maneuvering defender collapses to **13–22 km head-on, 8–19 km fleeing, and under 1 km on
a pure beam**, far inside the 60–100 km design launch range — and on top of that the
networked fire-control deconfliction (`AlreadyEngaged`, the top refusal — the
`NotCarried` counts are a late-battle spent-rack artifact, §4) lets only **one missile per
target** be in flight at a time, so a BVR shot blocks every other jet's shot on that
target for the missile's whole 30–60 s flight. **Physics + doctrine, not a mis-wired
gate** — the same conclusion the F1 launch-gate telemetry reached (2026-12-15), re-confirmed
here under the current model with a fresh probe. **This is a measurement doc — no model
change is made here.** The two candidate fixes (a missile motor/energy unit, a salvo
doctrine) are opened as decision point 10 in the live plan; the gate itself must **not**
be widened (the standing rule, §7).

Companion docs: [`stealth-loss-analysis.md`](stealth-loss-analysis.md) owns the *kill
mechanism* (the seeker is RCS-blind — the endgame half); this doc owns the *launch profile*
(the gate's refusal half). Both trace to the same root: the flyout expires short, so the
gate is conservative and the terminal Pk is low. The validation baseline that pins the
residual is [`validation.md`](validation.md)'s no-escape-gate + gate/flyout sections.

## 1. The measurement setup

The instrument already existed: **F1's launch-gate telemetry** (`LaunchGateStats`, the
flight-behavior arc's first unit, 2026-12-15) — a pure observer side-channel that names
the first gate that refuses *every* refused launch attempt, built for exactly this
question (*"why does the battle shoot at 6 km when the catalog says 90?"*, quoted in
`LaunchGateRejection`'s own header). This doc re-measures it under the current model
(post-flight-behavior-arc) with a temporary probe (deleted before commit): three full
`ModernBattle` runs (seeds 1/2/3, 25 000 ticks) dumping the gate tally + the per-missile
launch-range distribution, plus a pure geometry probe of the no-escape envelope at the
modern battle's deployment. The documented F1 baseline (pre-arc) is cited alongside.

## 2. The deployment does create a real BVR phase

The modern area is **400×400 km** (`BattleArea.cs:77`), so the placement geometry scales
10×: Blue squadrons start at 50–125 km, Red at 275–350 km (both on the x = y diagonal),
at 12–14 km altitude, every squadron on an `Engage` order toward the center (200, 200).
The head-to-head separation is therefore **212–424 km** — a genuine BVR battlefield, and
the question is legitimate. Detection lands at ~160 km (the passive-sensing probe's
MiG-31 first look, 163.7 km). So there *is* a long BVR window in which to shoot — and the
jets do not use it.

## 3. The decisive numbers — the no-escape envelope

The fire gate (`PilotWeaponEmployment.cs:456`) launches only inside
`maxLaunch = min(LaunchRange, noEscape) × LaunchRangePct`. The **design** launch range is
60–100 km, but the **no-escape range** (`MissileEnvelope.NoEscapeRange`, a two-body
defender model: the target notches/escapes after its evade reflex, the missile flies the
live energy model) collapses against a maneuvering defender. Measured at the modern
battle's geometry (FL350 = 10 670 m, 400 m/s, the gate's reaction default):

| missile | design launch | head-on | fleeing | **pure beam** |
|---|---|---|---|---|
| AIM-120D (ARH) | 90 km | **22.3 km** | 18.9 km | **0.7 km** |
| R-77 (ARH) | 65 | 13.3 | 7.6 | 0.7 |
| R-27 (SARH) | 60 | 14.7 | 8.2 | 0.8 |
| R-33 (ARH) | 100 | 15.8 | 9.2 | 0.8 |

So beyond 8–22 km (aspect-dependent) the gate refuses on physics grounds — *the missile
would expire short
of a defender that is still alive*. The **pure-beam** column (a target 30 km off, flying
parallel — the worst case for the missile's lead angle) collapses to **under 1 km**: the
sim effectively forbids beam-aspect BVR shots. (Honest caveat: that is the extreme parallel
geometry; a crossing shot with a closing velocity component has a wider envelope — but the
direction is unambiguous, the gate is brutally conservative at beam aspect, which is why
the sim's BVR is head-on-dominated.)

This envelope is the dominant BVR-range limiter, and it is **conservative by design**
(validation.md's standing rule: the gate's coarse scan and early-exit "can only shrink the
no-escape range, never grow it").

## 4. The gate tally — every refusal names its gate

Fresh probe (current model), three seeds. The profile is consistent; the counts move with
the seed's engagement shape:

| gate | seed 1 | seed 2 | seed 3 | what it means |
|---|---|---|---|---|
| **AlreadyEngaged** | 8 183 | 8 863 | 6 848 | networked deconfliction — one missile per target at a time |
| NotCarried | 9 533 | 16 068 | — | spent-rack artifact (late battle; absent in seed 3) |
| **NoEscape** | 4 927 | 2 614 | 500 | the physics gate (§3) |
| **Aspect** | 3 799 | 3 305 | 2 586 | the jet is not pointed at the target |
| **TrackQuality** | 3 791 | 2 767 | 2 173 | weak long-range track below the skill bar |
| **IrLockRange** | 1 271 | 1 350 | 2 926 | IR missile outside its aspect-scaled lock range (T4.3(b)) |
| Cooldown / TargetUnavailable / SystemsDead / MinLaunchRange | ≤ 91 each | ≤ 147 | ≤ 63 | noise |

(The documented pre-arc F1 baseline — AlreadyEngaged 4 452 / NoEscape 4 382 / Aspect 3 397
/ TrackQuality 2 728 — is the same profile. `NotCarried` is a late-battle spent-rack
artifact of the candidate walk, not a range effect, and is excluded from the reading.)

Three facts sharpen the picture:

1. **`AlreadyEngaged` is the top refusal, and it is doctrine, not physics.** A radar-guided
   shot is held while the target already carries a live long-range missile
   (`AlliedEngagedTargets`, `PilotWeaponEmployment.cs:429`); with a datalink that is every
   ally's shot, so *a wingman's engagement blocks us*. The engagement clears only when the
   missile resolves (hit/miss/expired) — a 30–60 s window at BVR ranges. One jet fires,
   and the rest of the flight is locked out of that target until the merge.
2. **`TrackQuality` does not bind the ARH.** The quality bar is `0.35 + 0.20 × skill`
   (= 0.46 at the scenario's 0.55 skill), but **fire-and-forget ARH is exempt** — a fresh
   radar fix suffices (`Contact.IsLaunchWorthy`). So the track-quality refusals are the
   R-27 (SARH) and the IR types; the AIM-120D/R-77/R-35 are held by `NoEscape`/`Aspect`/
   `AlreadyEngaged`, not by track quality.
3. **`IrLockRange` is the IR missiles' own gate** — they are held outside the aspect-scaled
   seeker lock range (T4.3(b)), which is why the IR shots land at 2–4 km.

## 5. The measured launch ranges confirm it

From the same probe (the shots that resolved):

| missile | n (s1/s2/s3) | median launch | range | notes |
|---|---|---|---|---|
| AIM-120D | 30/37/36 | 5.5–15.0 km | 0.6–29.4 | the BVR weapon, fired at merge range |
| R-77 | 15/17/11 | 9.8–15.5 | 1.1–28.7 | |
| R-27 | 5/8/6 | 3.6–11.4 | 0.9–37.0 | SARH; the 37 km outlier is a clean head-on |
| R-33 | 4/4/5 | 7.4–22.0 | 4.2–25.1 | the MiG-31's long arm, used at its envelope edge |
| AIM-9X | 17/23/6 | 1.7–2.3 | 0.7–5.9 | WVR |
| R-73 | 23/16/2 | 3.5–4.0 | 1.0–5.3 | WVR |

(AGM-88C/E anti-radiation shots sit at 130–148 km — stand-off, a different job, not BVR
air-to-air.) The shape is exactly the user's observation: **BVR weapons fire at 5–22 km,
IR weapons at 2–4 km, and nothing fires beyond ~29 km.** The tail out to 25–37 km is the
clean head-on shots that pass the gate; the median at 5–15 km is the merge.

## 6. Verdict — physics + doctrine, not a gate fault

The gate is **not** mis-wired and the jets are **not** holding fire for no reason. The
WVR-heavy launch profile is the honest consequence of three working mechanisms:

1. **The no-escape gate refuses BVR shots on physics grounds** — the envelope is 13–22 km
   head-on, 8–19 km fleeing, <1 km beam (§3). This is the dominant limiter.
2. **Networked deconfliction suppresses BVR salvos** — one missile per target, blocked for
   the missile's whole flight (§4, `AlreadyEngaged` the top refusal).
3. **Aspect / track-quality / IR-lock gates** narrow the firing window further (§4).

And the gate is conservative **precisely because the flyout expires short**: the documented
gate/flyout agreement is **31–99% of gate-blessed shots expire short of the target**
(validation.md) — the known "expired-short energy budget" gap, the same residual behind the
failing Pk anchors (the nine known-gap canaries, decision 2). Widening the gate would waste
missiles, not add kills. This is F1's conclusion (2026-12-15: *"physics and doctrine, not a
gate fault; no gate fix needed"*), re-confirmed under the current model.

**Is it realistic?** Partly. Real BVR no-escape zones against maneuvering targets are wider
than the 13–22 km head-on / 8–19 km fleeing this sim produces, and real flights salvo
2–4 AMRAAMs per target rather than one. The sim is conservative in a defensible way (its
flyout model genuinely expires short), but it under-represents BVR — and that
under-representation is the *symptom* of the motor/energy gap, not an independent bug.

## 7. What would change it — decision point 10 (opened)

Two candidate units, opened as **decision point 10** in the live plan
(`review-2026-12-10-plan.md`). Neither is a gate widening — the standing rule forbids it
until the flyout reaches:

1. **A missile motor/energy unit — the real lever.** Make the flyout actually reach a
   maneuvering target (close the expired-short residual). This is the *named candidate
   follow-up* in `docs/status.md` (the terminal turn budget against a defending target). Once
   the flyout reaches, the no-escape gate can open honestly and BVR shots convert — the gate's
   conservatism becomes justified rather than crippling. Moves every radar missile; re-pins
   the golden + the matrix; the nine known-gap Pk canaries are the evidence the chain moves.
2. **A salvo doctrine — the volume multiplier.** Relax `AlreadyEngaged` for fire-and-forget
   ARH so a flight can salvo 2–4 rounds per target (real BVR practice). A *doctrine* change
   (the `Pilot` employment policy), not a model change; it raises BVR shot volume immediately
   but does little for lethality until the motor/energy fix lands (the extra shots would still
   mostly expire short).

**Sequencing recommendation:** motor/energy first (the real lever), salvo doctrine second
(the volume multiplier). The crossing/beam envelope (<1 km) is worth a second look once the
motor/energy fix lands — but it is conservative by design and is **not** a reason to widen
the gate now.

A third option — gate/flyout loft consistency — was measured as a follow-up and added to
decision 10; §8 records it.

## 8. Follow-up — does loft extend the gate's reach? (measured 2026-12-20)

Decision 10's motor/energy option prompted a narrower question first. The sim **already
models a loft trajectory** (T2.1c — `MissileGuidance.cs:403`: a long shot climbs at
`LoftAngle` through the whole burn, coasts in thin air — less drag — then dives onto the
target once the motor burns out), and the AIM-120D's `LoftAngle` is 0.6 rad (~34°). But the
launch gate's no-escape envelope (`MissileEnvelope.NoEscapeRange`) does **not** model the
loft climb, and it refuses shots beyond ~22 km head-on — *below* the 37.5 km loft threshold
(`0.25 × MaxRange`). So in a gated battle the loft can never fire: the gate refuses the
shots that would loft, using a model that gives the loft no credit. Is the gate over-refusing?

**Measurement** (a force-launch probe — `LaunchMissile` bypasses the gate — temporary test
deleted before commit; report in `/tmp/opencode/loft-probe/report.txt`): the AIM-120D is
launched at a hand-driven target at an identical geometry/seed for loft and direct (the
launcher's datalink track injected as a perfect contact, so the only variable is the
`lofting` flag), straight and against a 4 g sustained-break defender, from 30–75 km. The
fly-out is measured by closest approach against the 25 m swept proximity fuse:

| target | range | direct | loft |
|---|---|---|---|
| straight head-on | 40 km | **reaches** (10 m) | overshoots + crashes (1.5 km) |
| straight head-on | 60 km | misses (50 m) | **reaches** (20 m) |
| straight head-on | 75 km | misses (30 m) | **reaches** (10 m) |
| 4 g break | 40 km | near-miss (30 m) | overshoots, fuel exhaustion (3.9 km) |
| 4 g break | 50 km | misses (2.5 km) | misses (2.2 km) |
| 4 g break | 60 km | misses (0.37 km) | misses (2.7 km) |

**Findings.**

1. **The loft physics is real.** Against a *non-maneuvering* target a lofted shot
   out-ranges a direct one — it reaches at 60–75 km where the direct shot misses by 30–60 m.
   The thin-air climb + terminal dive genuinely stretches the fly-out, exactly as the model
   intends.
2. **The loft is blunt, and its threshold looks low.** Forced below ~50 km the loft
   overshoots and crashes — the missile climbs above the target and cannot come back down
   onto it in the remaining range. Loft needs vertical room to trade altitude for speed, so
   it only works from ~60 km out; the natural `0.25 × MaxRange` (37.5 km) threshold is
   arguably below where loft actually pays. (A tuning observation in its own right.)
3. **Against a maneuvering defender the loft does not help.** At 40–60 km against the 4 g
   breaker *both* shots expire short — the direct expires at 30 m–2.5 km, the loft at
   2.2–3.9 km — and at 50–60 km both sit at the 120 m/s coast floor (fuel exhaustion). Only
   at 50 km does the loft end up marginally closer than the direct (2.19 vs 2.46 km). The
   breaker defeats both: the expired-short energy budget (§6's residual) is the binding
   constraint, not the trajectory shape.

**Verdict — a real but narrow lever, ranked below (a) and (b).** The gate/flyout loft gap is
genuine (the envelope ignores the climb the fly-out uses), and closing it would let the gate
bless lofted shots at 60 km+ that reach a *non-maneuvering* target — the "surprise window"
BVR case (shooting a defender that has not yet reacted). But it does **not** touch the
expired-short residual that binds against real (maneuvering) defenders: the motor/energy
unit (a) remains the lever that closes that. So "gate/flyout loft consistency" joins decision
10 as option (c), ranked below (a) motor/energy and (b) salvo doctrine — it extends reach in
one specific case and is orthogonal to, not a substitute for, the energy fix. Its value also
hinges on how often targets are non-maneuvering when shot, which this probe does not settle;
a battle-level measurement would.

**Addendum (2026-12-20, same day — the landing, and the battle-level measurement this
section left open).** Decision 10 (c) landed as a consistency fix, and the A/B probe through
the real memoized gate settled the question the verdict above left open. The gate computes
the no-escape envelope against the defender's *actual* velocity — its representative
defender evades from a fixed reaction time (`EvadeReactionTime`) — so the loft's reach gain
(against non-maneuvering targets, above) does not translate into an envelope extension in a
gated battle. A/B, direct vs loft (`MissileEnvelope.NoEscapeRange`, AIM-120D): head-on
(closing 400) 22.3 = 22.3 km, tail-chase (fleeing 400) 18.9 = 18.9, crossing 0.7 = 0.7 —
neutral; near-stationary 88.9 → 70.7 (−18.2 km) — the loft-aware envelope is *shorter* (the
climb bleeds speed through the gravity term; the energy budget binds). The loft's reach gain
exists only against a never-reacting target, and the gate never computes the envelope
against one. So the landing is the gate's two-body check now modeling the loft climb the
fly-out actually flies — retiring the loft-and-miss false positive (the gate no longer
blesses a loft shot whose lofted fly-out overshoots) — not an envelope extension. The
defender model stays conservative; making the gate's representative defender detection-gated
(evading only after it detects the missile going active) is the natural follow-up, and
ideally a measurement-first one.

## Reproduction notes

- Fresh probe: three `ModernBattle` runs (seeds 1/2/3, 25 000 ticks) — gate tally
  (`sim.LaunchGate.Counts`) + per-missile launch-range distribution (`ShotRecords`) + the
  no-escape envelope at FL350/400 m/s for the four radar missiles. The probe test
  (`BvrGateProbeTests`) is temporary and deleted before commit — the repo carries no probe
  code. Report: `/tmp/opencode/bvr-probe/report.txt`.
- Documented baselines: F1's corrected tally (validation-history.md, the flight-behavior
  arc entry, 2026-12-15/16); the gate/flyout agreement (validation.md, 31–99% expire
  short); the deployment geometry (`Scenario.cs` `ModernBattle`/`EraBattle`/
  `AddTypeSquadrons`, `BattleArea.cs:77`).
- Every code reference re-verified against the tree at `c98fb5c`:
  `PilotWeaponEmployment.cs:429/456`, `MissileEnvelope.cs:193`, `LaunchGateStats.cs`,
  `Contact.IsLaunchWorthy`/`MinQualityForSkill` (`SensorSystem.cs:116/129`).
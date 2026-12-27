# Maneuver & pilot-realism plan (repertoire + decision layer + the realism surfaces, 2026-12-18)

The user questions (2026-12-18): *what other basic flight maneuvers can the
pilot add to their skills?* — *is there a maneuver called a reversal?* —
*can we improve the logic for choosing a maneuver (including a "no maneuver"
option), and would it help to give the pilot goals (engage / chase / help
wingman / RTB)?* — and *how can we make the pilot fly more realistically?*
This plan scopes the whole surface: **what** the pilot can fly (U1–U4), **how**
the pilot picks (U5–U7), and the **realism surfaces** the review surfaced —
execution quality, perception timing, and communication (U8–U11). The
candidates, how each fits the closed-loop BFM architecture, the sizing, the
sequencing, and the validation discipline each unit rides. **It is a proposal
— no unit is started. Decided (2026-12-18): D1 decision layer first, D4 U5 +
U6 in scope (U7 parked), D5 the realism units U8 + U9 + U10 folded in (U11
parked). D2/D3 remain open.**

**The user observations (2026-12-26) — the plan starts here, with two
refinements:**

1. *"Pilots also seem to just choose maneuvers when they already have a better
   position behind a target. Pilots should be able to use speed and altitude
   for a better position."* — the attack-selection half of U5, confirmed in
   code: `DoAttack` always commits at guns range (`_maneuver == None &&
   dist < 1_500` → `SelectAttackManeuver`), and that selector reads only the
   altitude comparison, one airspeed threshold (`> 0.7 MaxSpeed`), and the
   wingman state — it never builds a `BfmState`, so it cannot see angle-off
   (already on the tail = the best guns position), the energy margin
   (`PsMargin`), or closure. A pilot on the target's tail is ordered into a
   barrel-roll / high-side pass that breaks the solution, and a low-energy jet
   commits to the same sustained-turn attacks as an energy-rich one. U5's
   first slice is scoped to this selector (below); the *use of speed and
   altitude for position* is the commit branch's energy read.
2. *"Maneuvers that climb and bank also should vary in intensity, altitude,
   speed instead of being a replay of the same maneuver."* — a new unit,
   **U12** (below): the law set is two-mode. `Aim`/`Notch` are genuinely
   closed-loop (commands follow the state); the climbing/banking families —
   `YoYo` (±`MaxClimb` fixed, throttle fixed, zero turn), `Reposition`
   (saturated `±MaxTurn` + fixed `±MaxClimb` + always AB), `BreakAway`,
   `ScissorsTurn`, `Roll` — are open-loop **templates**: T2.5b replaced the
   open-loop *duration* (the exit conditions) but not the *commands*, so every
   HighYoYo climbs at the same rate at the same throttle whether the jet is
   Mach 0.9 at 10 km or 300 m/s at 2 km. The fix scales each law's intensity
   from the live energy state — the variation is state-driven (deterministic,
   honest, no RNG: principle 2 holds); per-pilot execution personality
   (skill-scaled intensity) stays deferred to U9/AGSM.

## The current repertoire (the baseline)

The pilot flies 25 named CFMs (`Maneuvers.cs`; 26 enum values incl. `None`),
grouped by `ManeuverPurpose`:

- **Offensive (6):** CombatSpread, BarrelRollAttack, HighSideGunsPass,
  Sandwich, OffensiveSplit, Pincer.
- **Defensive (11):** DefensiveSplit, ThachWeave, Break, Pitchback,
  GunsDefense, DefensiveSpiral, Scissors, FlatScissors, RollingScissors,
  LagDisplacementRoll, Notch.
- **Energy (4):** LowYoYo, HighYoYo, HighYoYoDefense, UnloadedExtension.
- **Repositioning (4):** Immelmann, SplitS, Wingover, HighGBarrelRoll.

Each is a `ManeuverKind` value + a guidance law in `BfmController.Commands`
(the law set: `Aim` pursuit/lead/lag, `BreakAway`, `Notch`, `ScissorsTurn`,
`YoYo`, `Roll`, `Reposition`, `BarrelRollAttack`, `RollingScissors`) +
metadata (`Maneuvers.Duration` safety cap, `Scope` solo/element, `Purpose`,
`SustainedTurn`) + a trigger in `Pilot.cs` (`SelectAttackManeuver`,
`SelectReformManeuver`, the defensive triggers). The docstring states the
cost plainly: *"a new maneuver is a new `ManeuverKind` plus a guidance law in
the controller"* — the set is data-driven and cheap to extend. The test
surface is already in place (`ManeuverTests`, `BfmControllerTests`,
`BfmRegressionTests`, `BfmStateTests`, `PilotGlocAwareTests`).

## The "reversal" question

There is **no maneuver named `Reversal`** in the `ManeuverKind` enum. The
*concept* of a reversal — a 180° heading change — is exactly the
**Repositioning** family the sim already flies, all three keyed on altitude
(`Pilot.SelectReformManeuver`):

- **Split-S** — a 180° reversal *while diving* (high altitude).
- **Immelmann** — a 180° reversal *while climbing* (low altitude).
- **Wingover** — a 180° reversal flown as a climbing arc: the jet pulls up,
  climbs steeply, crosses the apex, and descends through the reversal, ending
  at roughly the entry altitude flying the other way (mid altitude).
  **Implementation defect (2026-12-26, TacView observation):** the current
  `Reposition(toward: true, climb: 0)` commands *zero climb* — a flat rolling
  turn, not a climbing arc. It is byte-identical to `HighGBarrelRoll` (same
  law, same parameters). The user saw this in TacView: *"it actually didn't
  look like a wingover where plane climbs up and comes back down then turns in
  the other direction."* Fixed by U12 (the `Reposition` law rewrite).

The word "reversal" does appear in the codebase, but only in two unrelated
senses: the twitch meter's **bank/command reversal rate** (CRR — sign changes
of the turn command) and the map-boundary **edge reversals**
(`Movement.StepWithEdgeReversal`, ships/ground). Neither is a flight maneuver.

So the reversal repertoire exists; what is *missing* is a reversal flown as a
**defensive reflex keyed on the threat aspect** rather than a repositioning
keyed on altitude — the **deke** (U3 below).

## The decision layer (how the pilot picks today)

The pilot decides on **two layers**, and the goals the user asked about
already live on the first one:

- **The goal layer — `PilotState` (the FSM).** `Inbound / Engage / Attack /
  Evade / Reform / Loiter / Escort / Rtb / Refuel / Dead`. This *is* the goal
  set: Engage/Attack ≈ engage/chase the target, Rtb ≈ return to base,
  Reform/Loiter ≈ formation/station, Escort ≈ protect. So "give the pilot
  goals" is largely **already built** — the pilot is not a reflex arc. Goals
  move via **discrete `PendingDecision`s** (Evade / SamBreak / Rtb / Refuel /
  EnterAttack / Disengage / StateChange / Maneuver): edge-triggered, held by
  the reaction gate (`PilotPhysiology`), and re-validated on expiry. They are
  **condition-driven, never scored against alternatives** — a missile or a
  fuel call fires, not "the best of several options."
- **The tactic layer — `_maneuver`.** Within a state, a maneuver is picked by
  a heuristic: `SelectAttackManeuver` (altitude / airspeed / wingman-side
  comparisons), `SelectReformManeuver` (altitude bands — and the **only**
  place "no maneuver" is a deliberate outcome: *"the slot is not behind; just
  fly to it"*), `DoEvade` (a missile-vs-guns / F-pole / altitude decision
  tree). The lifecycle is `StartManeuver` → reaction gate → `BeginManeuver`
  (the G-LOC sustained-commit gate + the F2 flap guard) → `StepManeuver` (the
  BFM laws, exit condition or safety cap) → `ClearManeuver`.

**Element coordination exists, but only symmetric:** both evading →
DefensiveSplit in opposite directions; head-on → ThachWeave (one breaks, one
flies on); attacking a shared target → Pincer / Sandwich / OffensiveSplit.
There is **no asymmetric rescue** — a free pilot never breaks off to help a
wingman who is being attacked.

**Scoring exists in exactly one place:** `PilotWeaponEmployment`'s `bestScore`
(SAM priority + nearest for the SEAD target, dive-friendly + nearest for the
naval strike). It picks the *target*, not the *maneuver* or the *goal*. The
maneuver/goal selection has no scoring at all.

**The four gaps this tracks close:** (1) selection is **energy- and
aspect-blind** (it never reads the `BfmState` energy/margin or the threat
aspect); (2) **"no maneuver" is a rest state, never a chosen option** (the
pilot always commits once in range); (3) **no mutual-support goal** (no
wingman-rescue reflex); (4) **no option scoring** (heuristics, not expected
value). U5–U7 address these in order of cost.

## What's already strong (the realism baseline)

The review's first finding: most of the pilot's realism layers are **already
mature** — the wins are specific gaps, not wholesale rebuilds. Verified in
code, so nobody re-invents them:

- **Honest sensing is deep** (`SensorSystem.cs`): radar with scan ripple,
  aspect RCS + the stealth ¼-power law, jamming burn-through, low-altitude
  clutter + the Doppler notch, terrain line-of-sight + the radar horizon,
  range-scaled sensor error, skill-scaled track quality; IRST with aspect +
  altitude signatures; visual with cloud block; Kalman tracks; the MAW/RWR
  *estimated* pictures. The airborne radar already gets horizon + terrain LOS.
- **Human factors** (`PilotPhysiology.cs`): G-LOC (exposure clock, skill +
  injury-scaled tolerance, moderation, deliberate recovery, the post-blackout
  cautious window), situational awareness, and the reaction gate (per-kind
  reflex fractions, the SA workload factor, the skill-scaled reaction
  variance).
- **Countermeasures** (`ElectronicWarfareSuite.cs`): a full geometry +
  seeker-type decoy model (flare seduction vs chaff centroid competition,
  aspect / angle-off / range / altitude / afterburner-mask / burst factors),
  with depletion — deployed automatically (the 1 km shell, one burst per
  missile) and manually (the M1 command).
- **Communication** (`PilotRadio.cs`): 13 standard calls (Bandit, Contact
  with clock, MissileInbound, Fox N, Guns, Break, WeaponsFree/Held, Rtb,
  Reform, Bingo, Winchester, Refuel), honest (own sensors + data link only),
  squadron-deduped, no RNG (never shifts the battle).
- **The rest:** fuel / bingo / RTB / tanker diversion (K1), the damage model
  (thrust / drag / stall / sensor / agility), weather on sensors + flight, the
  M1 manual seam.

The gaps the realism units close are therefore narrow: **AGSM** (execution),
**lookout-scan acquisition + SA scope** (perception), **the radio vocabulary**
(communication), and **fatigue** (mission arc). Carrier ops, the config model,
and terrain-masking exploitation are out of scope (below).

## Principles (what doesn't move)

1. **Data, not classes.** A maneuver is a `ManeuverKind` value + a law +
   metadata; no per-type classes, no NuGet deps, the core stays synchronous.
2. **The loop stays honest.** Laws are pure functions of `BfmState` (the
   caller's *estimates*, never truth); no RNG, no sim access in the controller.
3. **Reuse the law set.** A new `ManeuverKind` that maps onto an existing law
   (`Aim`/`BreakAway`/`ScissorsTurn`/`YoYo`/`Roll`/`Reposition`) is the
   cheapest unit; a new law is justified only when no existing law flies the
   shape.
4. **Element tactics ride the side roles.** `ManeuverScope.Element` + the
   `side` mechanism (Sandwich/Pincer/OffensiveSplit/ThachWeave) — formation
   tactics extend it, they don't invent a new coordination path.
5. **Measure first, re-derive after.** Any maneuver that gets *triggered in a
   battle* moves the trajectories: the golden re-pins and both cadences'
   `MatrixPins` re-derive from the run's found set (mid-epoch discipline —
   the bands stay put, the pins carry the trips). A maneuver that never
   triggers is golden-neutral (verified by identical fingerprint, per the
   accounting-fix precedent).
6. **The gates stay.** A new sustained-turn commit joins the P6 G-LOC gate's
   set (`Maneuvers.SustainedTurn`); a short reflex stays free, per principle
   4's precedent.
7. **The M1 seam stays AI-side.** Every unit here changes the *AI* pilot — the
   player's command channel (`ManualInput`, the manual seam) is untouched, and
   the shared frontends only *observe* the result (TacView / AAR). No unit
   wires a new pick into manual flight.

## The backlog (sized)

U1–U4 extend *what* the pilot can fly; U5–U7 improve *how* the pilot picks
(the selection logic, the "no maneuver" option, and the goal layer); U8–U11
are the realism surfaces the review surfaced (communication, execution
quality, perception timing). U8–U10 are in scope (D5); U7 and U11 are parked.

### U1 — The lead/lag turn family — S, reuses `Aim`

The fundamental turn fight. `BfmController.Aim` already computes the aim
point led (`leadFactor: +1`) or lagged (`leadFactor: -1`) by the intercept
angle (the `Aim` law's docstring) — but **lag is never used**, and lead only
appears *inside* the attack patterns. There is no standalone turn-chase CFM.

- **Lag turn / lag chase** — full lag (`leadFactor: -1`): stay on the tail
  "in the turn," the classic sustained turn-fight.
- **Lead turn / lead chase** — full lead: get the guns solution ahead of a
  crossing target.
- **Beam turn** — aspect control, holding the target on the beam.

Cost: enum values + law mapping (no new law — `Aim` exists) + a WVR
turn-fight trigger in `Pilot.cs`. The cheapest unit in the plan. It *will*
move the trajectories (a different attack geometry), so it rides the matrix +
golden.

### U2 — The formation family — M, fills the documented gap

`ManeuverPurpose.Formation` already exists and its doc **names the
maneuvers** — *"dig/pinch, cross turn, pump, hook turn"* (`Maneuvers.cs`'s
`ManeuverPurpose` doc) — but **zero `ManeuverKind` uses it**. This unit
fills the code's own empty slot.

- **Dig / pinch** — the element tightens or opens around a reference.
- **Cross turn** — the element crosses turns around a pivot.
- **Hook turn** — leader turns, wingman hooks on.
- **Pump** — a coordinated turn/roll drill.

Cost: element-scoped (`ManeuverScope.Element` + `side` roles — the mechanism
exists), a formation/station-keeping trigger, and a law per shape (some may
reuse `Aim`/`Reposition`; cross-turn may need a new law). The largest unit.

### U3 — The defensive reversal (deke) + the hammerhead — S–M

- **Deke** — a sudden defensive 180° reversal *with a roll*, keyed on the
  **threat aspect** (the guns/missile solution is about to cross), not on
  altitude. Distinct from the Repositioning family's altitude-keyed
  reversals; reuses `Reposition`/`Roll` but with a defensive trigger. **S.**
- **Hammerhead / stall turn** — a classic 180° pivot (vertical climb to a
  stall, then a rudder pivot). Near the stall model's edge — the flight model
  has stall/AoA limits but no post-stall regime, so a clean hammerhead needs
  care (it may degrade into a soft pivot). **M**, and it may park if the
  stall model can't fly it honestly.

### U4 — Basic airmanship — backlog, low priority

Chandelle (a subsonic Immelmann variant), lazy eight (a `Reposition` chain),
loop, slow/aileron roll (the `Roll` law exists). Less relevant to air
combat; parked unless the user wants the airmanship surface. **Out of scope
by design:** spins (the sim has no spin dynamics — `AircraftSubsystems.cs`'s
`FlightControls` doc) and post-stall supermaneuverability (no post-stall
lift model).

### U5 — Energy/aspect-aware selection + the explicit "no maneuver" option — S–M

The highest-value, most contained improvement, and the direct answer to
*"one option would be to do no maneuver."* Today `SelectAttackManeuver` /
`SelectReformManeuver` / `DoEvade` compare altitude, airspeed, and side, and
once in range the pilot **always commits** to a maneuver. Two changes:

- **Read the energy/geometry.** Let the selections consult the `BfmState`
  they already build for the laws — specific energy, turn margin, closure,
  aspect — so the pick follows the fight's energy, not just an altitude band
  (a jet low on energy should not commit to the sustained turn; a jet with
  the margin should). Honest sensing: the `BfmState` is built from the
  caller's *estimates*, never truth.
- **Make "no maneuver" a chosen outcome.** Give the selection an explicit
  **hold** branch — *conserve energy / hold station / don't over-commit* —
  scored against maneuvering, instead of `None` being only a rest state.
  This is the energy-management and anti-over-commit behaviour the current
  always-commit logic lacks (the BVR "don't bleed energy for a turn you can't
  win" case, the losing turn-fight where holding is better than breaking).
- **The hold branch needs hysteresis.** The BFM layer has a minimum-duration
  anti-flap; the *selection* layer needs the same, or commit/hold oscillates
  at the boundary (the pilot flickers between flying the maneuver and
  holding). A hold/commit hysteresis band — once committed, a minimum window
  before the hold branch can win; once holding, a minimum before re-committing
  — the selection-layer mirror of the F2 flap guard.

**Scope (2026-12-26, the user's observation 1): the first slice is the attack
selection** — `DoAttack`'s guns-range commit and `SelectAttackManeuver`, the
one place that *always* commits (the plan's "no maneuver is a rest state,
never a chosen option" gap). `SelectReformManeuver` already carries the
deliberate no-maneuver branch (*"the slot is not behind; just fly to it"*)
and `DoEvade` already has an energy/altitude tree, so they are verified and
left unless the observation re-surfaces there. The slice, in code terms:

- `SelectAttackManeuver` builds the `BfmState` (from the contact's estimates)
  and splits on **position first**: the target inside the forward guns cone
  (small `Aspect`, target in the forward hemisphere, not a rear-hemisphere
  threat) is a *live solution* — sustaining the pursuit
  (`NavigateTo(InterceptPoint)` + guns, the existing no-maneuver path) keeps
  it; committing an attack maneuver throws it away. That is the **hold**
  branch, chosen, not absent.
- No solution → the **commit** branch reads the energy: at/below the corner
  (`PsMargin < 0`) the jet cannot buy position with a sustained turn — it
  trades altitude for speed instead (`HighYoYo` where there is room below,
  `UnloadedExtension` where there is not) and re-positions with the speed it
  gains; with the margin it flies the existing family (high-side pass when
  the target is above, the high-G/regular barrel roll by energy). A
  rear-hemisphere threat at guns range routes to the existing energy-aware
  `DefensiveManeuver` (the T2.5d law) rather than an offensive pick — the
  pilot gains position *defensively* with speed and altitude.
- The wingman branches (sandwich/pincer/offensive split) stay element
  coordination — unchanged by this slice (a deeper "who keeps the solution"
  arbiter is U6/U7 territory).
- Hysteresis: an off-solution accumulator — a commit requires the geometry to
  have been off the solution cone for a minimum window (the flicker guard),
  and the existing minimum-duration + F2 stub cooldown keep the committed
  side from re-starting flapping.

Cost: S–M — it rewrites the *selection* functions, not the laws or the
lifecycle. It **will** move the trajectories (a different pick per situation),
so it rides the matrix + golden re-derivation. No new `ManeuverKind` (the
"hold" is the absence of one), unless a dedicated energy-hold CFM is wanted
later.

### U6 — The mutual-support goal ("help wingman") — M

The missing goal. Element coordination is symmetric (both evade →
DefensiveSplit; ThachWeave; attack convergence); there is **no asymmetric
rescue**. Add a mutual-support reflex: when a squadron member is evading or
under attack and this pilot is *free* (no target in envelope, energy adequate,
not itself committed), transition to help — intercept the attacker / cover the
wingman. This is a new goal path, but it **rides the existing machinery**: the
`PendingDecision` + reaction-gate + re-validation flow, the squadron `Members`
/ `RoleOf` / `side` coordination, and the honest-sensing contact picture (it
acts only on what it detects). It extends `ManeuverPurpose.Formation`'s
"shape the element" intent toward *support* — or sits beside it as a goal,
not a maneuver.

**The "who helps" arbiter.** "This pilot is free" doesn't settle the case
where *both* wingmen are free — without a rule, two jets chase the same
rescue (or neither does). The unit needs an explicit, deterministic arbiter:
first-come (the nearest free jet commits, the other stands down) or role-based
(the `RoleOf`/`side` mechanism already assigns who covers whom). Whichever
rule lands, it must re-validate — a stale support decision drops when the
wingman recovers or the helper is itself committed.

Cost: M — a new transition trigger + its re-validation, on top of the existing
element-coordination plumbing. It moves the trajectories (a free pilot now
breaks off to help), so it rides the matrix + golden.

### U7 — The goal/utility scoring layer — L, parked

The full version of the user's intuition. Replace/augment the heuristic
selections and the condition-driven transitions with a **lightweight utility
layer**: score the candidate goals/actions (engage, chase, help wingman, RTB,
conserve energy, hold) by expected value — kill probability, energy kept,
threat reduced, wingman supported, fuel left — and pick the best. The seed
already exists in embryo: `PilotWeaponEmployment.bestScore` scores targets;
this generalises the pattern to goals and maneuvers.

Cost: **L** — it rewrites the decision core, so it moves **every** battle
outcome (full matrix re-derivation at both cadences, the golden, and the
mutation checks' resolutions). It is also the riskiest: a mis-weighted utility
can make pilots behave *worse* than the honest heuristics, and the weights
would need their own validation. **Parked by default** — U5 + U6 capture most
of the value at contained cost; U7 only if the user wants the architectural
change and accepts the re-derivation burden.

### U8 — The radio vocabulary expansion — S, mostly golden-neutral

The cheapest, most *visible* realism win. The radio has 13 calls; the gaps
are conspicuous to anyone watching TacView or the AAR:

- **No kill report** — a missile hit or a gun kill is never announced
  ("Splash"). The sim raises a kill event, but no pilot *calls* it.
- **No "Tally" / "Visual"** — a WVR merge has no visual-acquisition call.
- **No Bogey-vs-Bandit** — everything detected is called "Bandit"/"Contact"
  regardless of IFF status; a real crew distinguishes an unknown (Bogey) from
  an identified hostile (Bandit), and the sim already has the IFF/ROE model.
- **Break has no direction** — "Break left/right" is the standard call; the
  sim calls a generic "Break".
- **No CM-deploy call** — dispensing flares/chaff is silent.

**The golden precision (verified):** `BattleFingerprint` hashes the *event-type
sequence* (`BattleFingerprint.cs`), so **text-only** changes (break direction,
Bogey/Bandit phrasing) are **golden-neutral** — same event count and types.
**New call sites** (Splash, Tally, CM) add `SimEventType.Radio` events, so
they **move the golden** — cheaply and deterministically (re-pin from the
run). The trajectories never move either way (the radio uses no RNG and
changes no control). The calls surface in TacView/AAR on **both** frontends,
so the realism is visible without flying.

Cost: S — `PilotRadio.cs` call sites + the `RadioCallKind`/`Phrase`
vocabulary; `PilotRadioTests` covers the edges. The one unit that is almost
free on the golden and the most noticeable in the log.

### U9 — AGSM (anti-G straining) — S–M

The execution-quality gap. A real pilot **strains** (the M-1/L-1 hook
breathing) to buy ~1.5–2 g of G-tolerance; the sim's `GLocThreshold` is skill
+ injury only (`PilotPhysiology.cs`), so a top-skill pilot blacks out at 9 g
whether or not they're straining. P6's moderation is the *ease-off* half of
real G management; **AGSM is the *strain-through* half** — both are real, and
the sim has only the first.

Model: while the load is high and the pilot is conscious, a strain state
engages (a skill/training-scaled tolerance bonus that raises the effective
`GLocThreshold`), at a **stamina cost** (a straining pilot fatigues — the
bonus decays with sustained strain, and over-straining risks the
breath-hold blackout real AGSM carries). It composes with the existing
moderation / recovery / cautious-window behavior (straining delays the
moderation onset; it does not bypass the gates). Honest + deterministic: a
pure function of the load / skill / strain history, no RNG.

Cost: S–M — `PilotPhysiology.cs` (the strain state + the tolerance law) +
`Tuning.cs` (the bonus / stamina constants) + the G-LOC gate test extension.
It moves the G-LOC statistics (fewer blackouts under strain), so it rides the
matrix + golden re-derivation.

### U10 — SA scope + mission fatigue — S–M

The perception-timing and mission-arc gaps. Two related human-factor
widening:

- **SA beyond Evade.** `UpdateSa` decays awareness only in the `Evade` state
  (`PilotPhysiology.cs`). Real workload is broader: a SAM alert (`SamBreak`),
  battle damage, and a multi-threat BVR picture all load a pilot. Extend the
  SA decay to those states (with their own decay/recovery timescales), so the
  reaction gate degrades a *busy* pilot, not just an evading one.
- **Mission fatigue (optional).** A long CAP patrol never degrades — no
  fatigue/mission-time model exists. Optionally add a slow fatigue clock
  (mission elapsed time → reaction time + SA recovery stretch), reset by
  landing/refuel. Parked within the unit if the battles are too short for it
  to bite (the 20k-tick matrix may not show it; the campaign missions would).

Cost: S–M — `PilotPhysiology.cs` (the SA state set + the fatigue clock) +
`Tuning.cs`. It moves the reaction statistics, so it rides the matrix +
golden. The fatigue half may be golden-neutral on the short matrix (verify by
fingerprint) and only bite on the campaign.

### U11 — Lookout-scan acquisition — M–L, parked

The deepest perception-timing gap. Visual and IRST acquisition is
**instantaneous in range** (`SensorSystem.cs` — a range gate, no scan, no
latency, no probabilistic pick-up); the radar has a scan ripple for *quality*
but acquisition is range-gated too. A real merge is *scanning* — you find the
bandit over seconds, not at a range threshold. Model a lookout scan (head
movement → a scan-limited, probabilistic visual/IRST acquisition, with the
"Tally" call from U8 on the acquisition edge).

Cost: **M–L** — it touches the sensor core, so it moves **every** battle (full
matrix re-derivation, the golden, the mutation checks' resolutions).
**Parked** — it's the biggest realism-per-battle change and the widest
re-derivation; U8's Tally call gives the *flavor* of WVR acquisition cheaply,
and the scan model is a separate conversation.

### U12 — State-scaled laws (execution variety) — M, in scope (2026-12-26)

The user's observation 2: *climb-and-bank maneuvers should vary in intensity,
altitude, speed instead of replaying the same shape.* The law set is two-mode:

- **Closed-loop already:** `Aim` (turn ∝ aim error, climb follows elevation,
  AB only below corner) and `Notch` (aspect-proportional). These need no work.
- **Open-loop templates:** `YoYo` (climb = ±`MaxClimb` always, throttle fixed
  0.5/1.0, zero turn), `Reposition` (saturated `±MaxTurn`, fixed `±MaxClimb`
  for the Immelmann/Split-S, always AB), `BreakAway` (saturated turn, fixed
  climb bias, always AB), `ScissorsTurn` (saturated turn, throttle fixed 0.5
  even below corner), `Roll` (fixed rate). T2.5b closed the loop on the
 *duration* (the exit conditions) but not on the *commands* — so two jets at
 different speeds/altitudes/energies flying the same kind broadcast an
 identical command signature and, at similar combat states, an identical
 path.

The unit scales each template's **intensity** (climb rate, throttle, AB),
**altitude profile** (the climb the energy can actually support), and **speed
outcome** from the live `BfmState` — all pure functions of the state
(principle 2 holds: no RNG, no sim access; the variation is the fight's, not
a seed's):

- `YoYo` up: the climb scales with the energy above corner (a fast jet pulls
  a hard climb; a jet near the corner climbs softer — the F3 `CanClimbShed`
  entry guard stays, the law shapes the intensity); the throttle sheds only
  what the margin can afford (part power when `PsMargin ≥ 0`, full when the
  jet is already in trouble). Down: the dive deepens with the speed deficit;
  AB only below corner.
- `Reposition`: the loop's climb rate scales with excess power (a slow jet's
  Immelmann is a soft arc, a fast jet's a tight loop — the vertical extent,
  i.e. the altitude the maneuver reaches, varies with entry energy); AB only
  when the margin needs it; the turn stays saturated (the 180° is the point —
  the G-cap and the flight model resolve it against tolerance). **Shape
  defects this unit must fix (2026-12-26, TacView observation):**
  (a) `Wingover` commands `climb = 0` — a flat rolling turn, not the
  climb→apex→descend arc a wingover is; it is byte-identical to
  `HighGBarrelRoll` (same law, same parameters). (b) The continuous roll
  (`Roll = dir * MaxRoll`, 2.0 rad/s ≈ 115°/s) tumbles `RollAttitude` past
  90°, where `rollFactor = cos(RollAttitude)` collapses climb authority to
  zero and then *inverts* it — so even Immelmann's `+MaxClimb` fights the
  roll tumble mid-maneuver. The law rewrite must either time the roll (only
  through the apex/bottom) or decouple climb from roll attitude.
- `ScissorsTurn`/`BreakAway`: the throttle couples to the energy state (a jet
  below corner in a scissors stalls itself — full power there, part power
  when the margin can pay for the bleed).
- `Roll`: rate may scale mildly with dynamic pressure; lowest priority.

Per-pilot execution personality (skill-scaled intensity, the AGSM strain) is
**U9's**, not this unit's — U12 makes the *fight* vary the maneuver; U9 makes
the *pilot* vary it.

Cost: M — `BfmController.cs` laws (the templates above) + the `Tuning.cs`
scaling constants if they land as knobs + `BfmControllerTests`/
`BfmRegressionTests` extensions (the scaling pinned per state: same kind at
two energy states must produce different commands; the closed-loop laws'
existing pins must not move). It **will** move the trajectories (the command
signature changes), so it rides the matrix + golden re-derivation — same
discipline as U5. Sequenced right after U5 (2026-12-26: the user paired the
two observations — pick better *and* fly better).

## Out of scope / future tracks

Recorded so they aren't re-litigated, but **not units here** (each is a larger
or separate effort):

- **Carrier operations + a landing pattern.** F-35C / F/A-18F operate from
  land; there is no CATBAR launch or arrested recovery, and landing is a
  simplified flare-down (`Pilot.FlareDown`), not a traffic pattern. A real
  carrier deck + pattern is a large separate track with low combat value.
- **The aircraft config model** (speed brakes, gear, flaps). No config exists
  (the only `LandingGear` reference is a TacView export line); adding one is a
  flight-model change with low combat payoff.
- **Compressor stall / engine surge.** Exotic; the flight model has stall/AoA
  limits but no engine-surge regime.
- **Terrain-masking exploitation (a DSM track).** The sensors already model
  terrain LOS + horizon; pilots don't yet *exploit* masking offensively or
  defensively. A defensive-systems-management track (terrain masking, speed /
  altitude management against SAM envelopes) is a coherent future unit.

## Decision points

**Decided (2026-12-18, the user confirmed the recommendation):**

- **D1 — Repertoire or decision layer first? → DECIDED: decision layer
  first.** U5 → U6 land before the repertoire units. The selection + "no
  maneuver" work improves *how all 25 existing maneuvers are picked*, so it
  multiplies the value of what's already there; the repertoire units (U1–U4)
  follow. U1 (lead/lag) remains the cheapest pure-repertoire unit for when
  that track opens.
- **D4 — Decision-layer scope? → DECIDED: U5 + U6.** U5 (energy/aspect-aware
  selection + the explicit "no maneuver" option) and U6 (the mutual-support
  goal) are in scope. U7 (the utility scoring layer) stays **parked** — it
  moves every battle outcome and a mis-weighted utility needs its own
  validation; U5 + U6 capture most of the value at contained cost.
- **D5 — The realism surfaces? → DECIDED: U8 + U9 + U10 folded in (2026-12-18,
  the user confirmed).** The radio vocabulary (U8), AGSM (U9), and the SA /
  fatigue widening (U10) are in scope; U11 (lookout-scan acquisition) stays
  **parked** — it touches the sensor core and moves every battle. Carrier ops,
  the config model, and terrain-masking exploitation are out of scope (future
  tracks).

**Still open:**

- **D2 — U3 scope:** deke only, or deke + hammerhead? (Hammerhead may park
  if the stall model can't fly it honestly.)
- **D3 — Is U4 (airmanship) in scope,** or parked?

## Execution order

(D1 decided: decision layer first. D4 decided: U5 + U6 in scope, U7 parked.
D5 decided: U8 + U9 + U10 in scope, U11 parked.)

1. **Measure the baseline** — the twitch meter (the control side) + a
   battle-outcome snapshot (the matrix's current pins), so each unit's move
   is attributable.
2. **U8 (radio vocabulary)** — the cheapest, most visible win; lands first to
   de-risk the event stream (text-only is golden-neutral; new call sites
   re-pin cheaply). Orthogonal to the decision layer (it changes no control),
   so front-loading it doesn't disturb D1's "decision layer before repertoire"
   ordering — U5/U6 still precede U1–U3.
3. **U5 (energy/aspect-aware selection + "no maneuver")** — implement →
   measure → re-derive both cadences' pins + golden → docs.
4. **U6 (mutual support)** — the same discipline.
5. **U9 (AGSM)** — the same discipline.
6. **U10 (SA scope + fatigue)** — the same discipline.
7. **U1 (lead/lag)** — the same discipline.
8. **U2 (formation)** — the same discipline.
9. **U3 (deke; hammerhead if it flies — scope per D2)** — the same discipline.
10. **Parked:** U11 (lookout scan, per D5), U7 (utility layer, per D4),
    U4 (airmanship, unless D3 opens it).

The discipline is identical for each unit.

Each unit is one code commit + one docs commit (the repo rhythm), the fast
suite green before each commit, and the matrices re-derived at both cadences
before the commit lands.

## Validation

- **The laws + triggers:** `ManeuverTests`, `BfmControllerTests`,
  `BfmRegressionTests`, `BfmStateTests` (the existing maneuver surface) —
  each new law mapping + trigger gets a test; the G-LOC gate test
  (`PilotGlocAwareTests`) covers any new sustained commit.
- **The decision layer (U5–U7):** the selection functions get unit tests that
  pin the *pick* per situation (energy state, aspect, wingman context, the
  "hold" branch — including its hysteresis band), and the mutual-support
  trigger (U6) gets a re-validation test (a stale support decision drops when
  the wingman recovers or the helper is itself committed) and an arbiter test
  (two free jets don't both chase the same rescue). The honesty invariant
  holds: selection reads only `BfmState`/contact *estimates*, never truth.
  U7, if opened, needs its utility weights validated as their own matrix leg.
- **The realism units (U8–U11):** U8's new call sites get `PilotRadioTests`
  edges (the call fires on the right transition, the squadron dedup holds, no
  RNG shifts the battle); the text-only changes are golden-neutral, the new
  call sites re-pin the golden from the run (the trajectories never move).
  U9's AGSM extends the G-LOC gate test (`PilotGlocAwareTests`,
  `PilotPhysiologyTests`) — the strain tolerance, the stamina decay, and the
  no-bypass-of-gates invariant; it moves the G-LOC statistics, so it rides the
  matrix. U10's SA scope gets a decay/recovery test per new state; the
  fatigue clock, if it bites, gets a mission-time test (and may be
  golden-neutral on the short matrix). U11, if opened, gets a sensor-
  acquisition test (the scan latency + probability) and a full matrix
  re-derivation.
- **The control side:** the twitch meter (`PilotTwitchMeter`) — a new
  maneuver that flies hard must not reintroduce the twitch; the ceilings
  guard it. U5's "hold" branch must not flap (the F2 flap guard + the reaction
  gate already cover the start; a hold/commit oscillation would be a new
  twitch axis to meter).
- **The battle outcomes:** the validation matrix (both cadences) + the
  golden — re-derived from each run's found set, never hand-edited. U5/U6 move
  the trajectories (a different pick / a rescue break-off), so they ride the
  re-derivation; a maneuver that never triggers in a battle is golden-neutral
  (verified by identical fingerprint). U7 moves *every* outcome — full
  re-derivation at both cadences, the golden, and the mutation checks'
  resolutions.
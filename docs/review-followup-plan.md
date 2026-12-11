# Post-review implementation plan (2026-12-09 whole-project review)

Status: **A1 ✅, A2 ✅ `98c8084`, A3 ✅ `aef953e`, A4 ✅ `cc4b801`, A5 ✅ `7979116` +
`5d57086`** (2026-12-09 — the quick wins, all five; the plan itself landed as
`df5a3b1`). **B1 ✅ `34dee49` + the card extraction** (2026-12-09 — the keystone: the
12-geometry cross-check baseline, then the `AI.DefenderProfile` card — a *pure*
extraction, every pinned line and the golden byte-identical; findings + decision points
in validation.md's gate section). **B2 ✅ `9e3e4a4` + `553cf50` + `5f4d3cc` + the test
split** (2026-12-09 — `Pilot.cs` 2,242 → 1,637 lines: the physiology / weapon-employment
/ evasion collaborators extracted, the test file split to match; golden byte-identical at
every step; the residual orchestrator size documented in the B2 section below).
**B3 ✅ `a9605f3`** (2026-12-09 — the central tuning registry: the review-named scattered
constants moved same-valued to `Tuning.cs`; TODO N4's constant half resolved, its realism
half explicitly deferred; golden byte-identical). **D1 (mirror) deferred by user decision
2026-12-09** (single-host risk accepted for now). **Track C ✅ complete**
(C1–C8, 2026-12-09/10 — the decisive ends, the WWII gun damage, the combined-arms
validation + the named ARM content, the replay files, the radar track quality, the WASM
bundle smoke — the per-unit hashes in the sections + the CHANGELOG; C3 stays optional,
gated on decision point 4).

**Superseded 2026-12-10** by [`review-2026-12-10-plan.md`](review-2026-12-10-plan.md),
which absorbs the three units still open here: **C3 → F1–F5**, **D2 → E1**, **D1 → E3**.
This file stays as the record of the completed Tracks A–C.

The 2026-12-09 whole-project review's findings, turned into commit-able work units in
the repo's established style (exit criteria, S/M/L sizing, measurement-first, decision
points resolved before implementation). The review's verdict: *the engineering culture
is genuinely good — deterministic, honest, tested, self-critical — but it carries three
structural debts (the gate↔flyout mirror duplication, the god files, the doc sprawl)
and one legal gap (no license) that compound the longer they sit.*

## Findings (summary)

**Bad, in severity order:** (1) no license — the repo is public and legally unusable by
anyone else; (2) the gate↔flyout defender-policy duplication — `MissileKinematics`'
no-escape gate re-implements the live `BfmController` evasion laws, synced by comments
only, and drift would silently invalidate the validation harness; (3) god files
(`Pilot.cs` 2,242 lines / 57 methods, `WeaponsSystem.cs` 1,298, `MissileKinematics.cs`
1,128, `PilotTests.cs` 2,774); (4) doc bloat + drift (`CHANGELOG.md` 345 KB at ~440
chars/line, `validation.md` 994 lines, stale counts and status markers); (5) CI is
single-platform and all-or-nothing (no fast/slow split; the cross-platform golden check
is half-done); (6) validation covers only three pure air-to-air matchups, the BVR
decisive-end gap is structural (0/100 decisive), and the two WWII anchors fail;
(7) the residual missile Pk gaps sit an order of magnitude below the published floor
(F22vSu35 AIM-9X/R-73/R-77; F16vMig29 R-27 zero kills); (8) magic constants scattered
with prose-only documentation; (9) no replay/persistence; (10) solo-bus risk — one
author, history on a Gitea host behind dynamic DNS; (11) no style/warning enforcement
("warning-free" is a manual discipline).

**Good (keep and protect):** enforced determinism (golden fingerprint, zero async,
culture-robustness tests); zero-dependency core; honest sensing end-to-end; a validation
harness with cited external anchors, mutation checks and dead-weapon guards; data-driven
content with validating loaders; excellent commit hygiene; coherent sim depth (closed-loop
BFM, PN + notch defense, two-body gate, per-aircraft guns, G-LOC/SA, EW depth).

## The organizing principle — golden discipline

The determinism contract makes a clean dividing line, and this plan is built on it:

- **Behavior-preserving units (Tracks A + B).** No sim behavior changes, so the golden
  fingerprint (`ModernBattle_Hashes_To_The_Golden`) must stay **byte-identical** — no
  re-pin. A moved golden inside a B unit means the refactor *leaked* behavior: fix it
  until it doesn't (or stop and reclassify the change as Track C).
- **Behavior-changing units (Track C).** The W6 convention exactly: re-measure the
  100-seed matrix, re-derive `ValidationBands` ±20%, **re-pin the golden in the same
  commit** as the change, update the `OutcomeDistributionTests` pins (they fail on
  purpose when a gap closes), and update `docs/validation.md` + CHANGELOG + TODO.

No `pk` data edits and no anchor edits that merely bless a failure (the standing caution).

## Track A — sustainability & hygiene (behavior-preserving; golden unchanged)

### A1 — License + community files — XS, no risk — ✅ 2026-12-09 (decision 1: Apache-2.0)
`LICENSE` (Apache-2.0, copyright line filled), `CONTRIBUTING.md` (the definition of
done, the golden discipline, the core rules), issue templates (bug/feature) + a PR
template carrying the definition-of-done checklist; `README.md` links the license and
the new files. Root files only; no code.

### A2 — Warning/style enforcement — S, low risk — ✅ 2026-12-09
`Directory.Build.props` with `TreatWarningsAsErrors` + a minimal `.editorconfig`
matching the existing style. No analyzer packages (the zero-dependency convention
extends to the build tooling). Landed **before** the Track-B refactors so they are held
to the same bar. Acceptance: warning-free build with the gate on; fast suite green.

### A3 — CI reshape — S–M, low risk — ✅ 2026-12-09 (matrix leg pending decision 2)
The single all-or-nothing job splits into **fast** (build + `Category!=Slow`, ~2 min —
the signal) and **slow** (the full suite incl. the golden fingerprint, the 100-seed
matrix, the mutation checks), in parallel on every push/PR. The Windows leg of the
bidirectional golden check stays a documented TODO until Gitea Actions' `matrix:`
support on this host (Gitea 1.26.1) is verified — or until a GitHub mirror (D1) exists.
No caching actions: the core has zero NuGet dependencies, so restore is already trivial
and `actions/cache` depends on GitHub's cache backend.

### A4 — Doc drift + a consistency test — S, no risk — ✅ 2026-12-09
The missile count was stale everywhere (24 documented vs **25** on disk — `arm.json`,
the generic ARM, makes five generics + twenty named); fixed in `AGENTS.md`/`README.md`.
The roadmap's status markers caught up (T4.2/T4.3 ✅, the Tier-4 exit status written,
sequencing rows 17–19). New `ContentCountTests` parses the numeric content claims out
of the current-state docs and asserts them against `data/` — a content addition that
forgets the docs now fails CI instead of drifting silently.

### A5 — Doc taming — M, no risk (docs only) — ✅ 2026-12-09 (`7979116` + `5d57086`)
Move the per-unit "what T4.x changed" chronicles out of `docs/validation.md` (994
lines) into a `docs/validation-history.md` appendix or the CHANGELOG; keep validation.md
as the *live* reference (anchors, bands, baselines, current gaps/status). Wrap the
~400-char lines in `TODO.md`/`CHANGELOG.md`. **Move, don't delete** — no factual loss.
Acceptance: validation.md is a scannable reference (target < 400 lines).

Landed: the chronicles (the per-unit "what T4.x changed" bullets, the band
re-derivation narrative, the AIM-120D Pk trajectory, the dated measured snapshots)
moved **verbatim** to the new `docs/validation-history.md`, with new framing — the
Tier-4 exit chronicle (W2.0–W6, from the commit log + the `ValidationBands.cs`
baseline comments) and the decisive-end count history. **The < 400-line target is
missed honestly**: 639 lines — the file is scannable and the chronicles (the actual
bloat) are gone, but getting under 400 would mean cutting live-reference facts.
Fixed en route: the **stale bands table** (it still showed the T4.3(d) bands after
W6 re-derived the code — verified programmatically against `ValidationBands.cs`),
three **pre-existing broken anchors** (`#gate-flyout-agreement-t41c` — GitHub strips
the `/` from the heading), and a stale "until the Tier 4 exit" tense (verified
against `Program.cs`'s exit-code logic). TODO/CHANGELOG wrapped at 100 columns,
content-preserving by construction + a whitespace-strip equality check.

## Track B — structural refactors (behavior-preserving; golden must stay identical)

**Rule for every B unit:** full suite green **and** golden byte-identical (no re-pin).

### B1 — De-duplicate the gate↔flyout defender policy (the keystone) — M–L, HIGH risk — ✅ DONE 2026-12-09 (`34dee49` + the card extraction)
The gate (`MissileKinematics.NoEscapeRange`/`SearchNoEscape`) re-implements the defender
evasion *policy* the live `BfmController` flies (break-vs-dive F-pole decision, notch
hold, phase timing); sync is enforced by comments only, and T4.3(d) had to update both
sides by hand. Drift is silent and invalidates the gate — and therefore the whole
validation harness. Extract the defender *policy* into a shared, testable **defender
profile** consumed by both sides, keeping each side's *integration fidelity* separate
(live = full flight model; gate = two-body approximation — that split is deliberate and
stays). **Measurement-first:** (1) a cross-check test quantifying current gate-vs-live
defender agreement across a geometry sweep (baseline it); (2) extract; (3) confirm the
cross-check still passes **and** the golden is byte-identical. Seams:
`BfmController.BreakAway/Notch/YoYo` (179/205/246); gate constants `BreakClimb` (291),
`BreakClimbAltitude` (297), `BreakDuration` (342), `NotchDuration` (355);
`NoEscapeRange` (509), `SearchNoEscape` (566). **If a pure extraction proves impossible
without a behavior change, that is a finding** (the two have drifted) — document and
escalate as a decision point.

**Landed as** `34dee49` (the measurement baseline) + the card extraction. Measurement-first
as specified: an inert trace hook on `MissileKinematics.Intercept` (the gate records its
defender's age/pos/speed/climb per step only when traced — the simulation never traces,
the golden untouched) + `DefenderPolicyCrossCheckTests`, a 12-geometry sweep (AIM-120D/
AIM-9X × head-on/tail/beam × 10/25 km) pinning the measured gate-vs-live agreement:
**verdict agreement 8/12** — the gate is conservative on three head-on shots it would
refuse that the fly-out reaches, and optimistic on one (a guidance-law divergence — the
PN law cannot convert a 90° beam); the divergence is verdict-level, not trajectory-level.
Then the extraction: the new `AI.DefenderProfile` policy card (phase timing from
`Maneuvers.Duration` — single source; the climb rules; the combat-altitude floor; the
`acos(1/n)` hard-bank skeleton) consumed by both sides — the gate drops its six private
constants, the live `BfmController`/`Aircraft` read the card; `FlightModel`'s own bank
resolution stays (the *realization* side, not a policy consumer), and the
integration-fidelity split (live: full flight model + skill-scaled reaction; gate: the
two-body model + the fixed 0.5 s reflex) is deliberate and kept. The escalation clause
did **not** fire: all 12 pinned lines and the golden came out byte-identical — a pure
extraction (the drift the cross-check measures is *within* the policy: the maneuver
subset, the MAW timing, not the constants) — plus 6 new `DefenderProfileTests`. Findings
+ three decision points (the lift-cap gap, the policy subset, the MAW band — each a
deliberate model change: re-pin the cross-check, re-run the matrix) are in validation.md's
gate section.

### B2 — Split `Pilot.cs` — M, medium risk — ✅ DONE 2026-12-09
2,242 lines / 57 methods, no regions. Split along existing seams into collaborators:
**physiology** (G-LOC `_gloc`/`_gExposure`/`_glocRecovery`, SA `_sa`, reaction gate),
**weapon employment** (`DoAttack`, `TryLaunch`, `TrySead`, `_postLaunchCrank`),
**evasion selection** (`DoEvade`), with the **tactics state machine** (Inbound/Engage/
Attack/Evade/Reform/Loiter/Escort/Rtb) staying as the orchestrator. Target: orchestrator
~600 lines + each collaborator 400–600. Split `PilotTests.cs` (2,774 lines) to match.
Acceptance: same public surface (or a thin façade); golden unchanged; each collaborator
individually testable.

**Landed as** `9e3e4a4` (physiology) + `553cf50` (weapon employment) + `5f4d3cc`
(evasion) + the test split. Each collaborator follows the `PilotRadio` pattern (internal
sealed class, back-reference, created in the ctor, reads the pilot's live state at call
time); the pilot keeps its exact public surface. Actual sizes: orchestrator `Pilot.cs`
**1,637**, `PilotPhysiology` **357**, `PilotWeaponEmployment` **314**, `PilotEvasion`
**222** (plus the pre-existing `PilotRadio` 195). The tests split by behaviour-under-test
into `PilotTests` (tactics) + `PilotEvasionTests` + `PilotWeaponEmploymentTests` +
`PilotRadioTests` + `PilotPhysiologyTests`; the shared `RadioCalls` helper moved to
`SimFixture`. Golden byte-identical after every step (no re-pin); the 12 B1 cross-check
PIN lines unchanged.

**Honest deviation from the target sizes:** the orchestrator landed at ~1,637 lines, not
~600, and the collaborators below the 400–600 band. The three *named* seams are exactly
what the spec lists, and that is what was extracted — the residual orchestrator is the
genuine tactics core: the state machine's order handling, `UpdateBody`'s per-tick
orchestration (~355 lines: the missile-inbound / SAM-break / state branches), maneuver
*execution* (`StepManeuver`, the BFM joins), navigation, altitude safety, and the RTB
landing. Cutting those further would mean inventing seams the spec did not name (a
fourth "maneuver execution / navigation" collaborator is the obvious candidate) for the
sake of hitting a number — left as an optional follow-up rather than forced. The
acceptance criteria that matter (same public surface, golden unchanged, each collaborator
individually testable) are met.

### B3 — Central tuning registry — S–M, low risk — ✅ DONE 2026-12-09 (`a9605f3`)
Magic constants (MAW 7 km detection — TODO N4; the gate's quantization bands / 0.25 s
step / 8-point scan; `reactionTime + 6.0` notch cap; 15 s post-launch crank; …) are
documented in prose but scattered. Move the **same-valued** constants into a central,
documented registry referenced from the code. Values unchanged; golden unchanged.
Resolves or explicitly defers N4.

**Landed as** `a9605f3`: `src/AirCombat.Core/Tuning.cs` (the `DefenderProfile` precedent —
a public static class, same-valued move, the golden untouched), referenced from
`BattleSimulation` (the MAW band), `MissileKinematics` (the gate's bands / steps / scan —
the private consts are gone; every site references the registry), and
`PilotWeaponEmployment` (the crank window). The plan's `reactionTime + 6.0` notch cap is
**already centralized** — B1 moved it to `DefenderProfile`'s policy card after the plan
was written — so the registry documents that rather than duplicating it; constants that
live with one mechanism and are documented in place (the flight model's, the B2-era
collaborators') stay there — the registry holds the review-named scattered set, not every
constant in the sim. New `TuningRegistryTests` pins the pre-B3 values (the same-valued
contract directly; the golden is the end-to-end net).

**N4: resolved in its constant half, explicitly deferred in its realism half.** The 7 km
MAW band is now documented, central, and tunable (the "magic constant" complaint); making
it vary by missile type / weather / the airframe's sensors is a *model change* (Track-C
territory: re-run the validation matrix, re-pin the golden), so it stays open as a
realism opportunity — documented in the registry's own doc.

## Track C — realism & coverage (behavior-changing; golden re-pinned, bands re-derived)

**Rule for every C unit:** the W6 convention (re-measure, re-derive bands ±20%, re-pin
golden in the same commit, update the pins + `docs/validation.md` + CHANGELOG + TODO).

### C1 — Decisive-end gap (the biggest battle-arc hole) — M–L, medium risk — decision 5 — ✅ DONE 2026-12-09
*(The "0/100" premise below was a carried-forward assumption — the C1 investigation
re-measured the Tier-4 exit baseline and found 4/100 (F16vMig29) and 2/100
(F22vSu35) true wipeouts; the correction is in `validation-history.md`.)*
0/100 BVR battles end decisively — wounded jets bleed and the battle times out. Give
the battle a reason to end: weapons/fuel expended → RTB → (optionally) a second
engagement wave; or a scenario re-attack; or an extended cap with disengage-and-re-engage.
**Mechanism is a decision point.** Acceptance: decisive ends in a meaningful fraction of
BVR seeds; bands re-derived; golden re-pinned; documented.

**Resolved 2026-12-09 — implemented as option D** (decision 5): the dry→RTB pilot
policy (a jet that has expended all its air-to-air weapons — missiles *and* gun rounds;
ARMs are SEAD ground weapons and do not count — RTBs and flies home, deferring while
its last outgoing missile is still in the air, preserving the post-launch-crank
doctrine) + the extended modern cap 10k → 25k ticks (2500 s) so the ~226 km home leg
completes (WWII keeps 10k) + the one-sided-end winner label fixed to the kill tally
(display-only). Decisive ends: 4 → **88/100** (F16vMig29), 2 → **46/100**
(F22vSu35); WWII stays 100/100. The extended cap is the dominant driver (the
pre-C1 cap-alone samples: 17/20 and 9/20 decisive); the dry→RTB policy's role is
realism — it eliminates the dry ghosts loitering in Engage — plus a residual
reduction. Bands re-derived (the tenth re-derivation, ±20%, character-preserving);
the golden is unchanged (the 5k window is unaffected — no re-pin needed); the
anchor-gap set is unchanged (F16 5, F22 3, WWII 2); documented (`validation.md`,
`validation-history.md`, CHANGELOG, TODO). Documented residuals (out of C1 scope):
the armed stand-off (healthy armed jets loitering near base) and the dry jet 200+ km
from base that cannot land inside the cap.

### C2 — WWII gun lethality (close the two WWII anchors) — M, medium risk — ✅ DONE 2026-12-10
Implement **marginal-hit damage semantics** (the documented next lever) to bring gun Pk
≤ 1/600 and TTFK ≥ 60 s (current: 0.00200 / 56.2 s; the residual is arc-crossing
dominated). Caution (from W5): the dispersion model is shared with the modern guns —
verify the direction so they stay inside their re-anchored [0, 1/200] bands.

**Resolved 2026-12-10 — implemented: the marginal-hit damage semantics** (`StepBullets`:
a round's damage scales with how close its path came — full inside the 8 m
`GunPhysics.LethalRadius`, tapering linearly to zero at the 20 m `GunPhysics.SweepRadius`;
deterministic, no new RNG draws; the gun-side analogue of the missile's T2.2
miss-distance lethality, with a weapon-appropriate shape — the missile's `L²/(L²+d²)`
form was measured to break the exchange-ratio anchor). The W5 caution verified: the gun
direction is a uniform −38…−44% Pk fall on all three legs, and both modern guns stay
inside [0, 1/200] (F16 0.00518 → 0.00317 — **the 1/200 anchor closes**; F22 0.00409 →
0.0023 — stays inside). **The WWII gun-Pk anchor closes: 0.00201 → 0.00125** (inside
1/600; ~800 rounds/kill, inside the published spread). **The TTFK anchor stays open as a
documented residual** (56.2 → 57.7 s, still < 60): the design-space sweep (5 m lethal
radius / quadratic taper / hard cutoff — measured, `validation-history.md`) shows the
first kill is pass-geometry limited, not damage limited; every steeper variant buys the
median only by breaking the exchange-ratio anchor (hard cutoff: ratio 2.85, Pk 0.00033,
11/100 kill-less battles). The failing-anchor set: WWII 2 → 1, F16 5 → 4 (gun closed),
F22 3 → 4 (the AIM-120D re-opens at 0.09109 — dynamics coupling, documented); the
F-16's R-27 is a dead weapon again (641 shots, 0 damaging hits — the first guard-state
change since T4.2(b), pinned). Bands re-derived (the eleventh re-derivation, ±20%,
character-preserving); the golden re-pinned (the 5k window contains merge-phase gun
fights); documented (`validation.md`, `validation-history.md`, CHANGELOG, TODO).

### C3 — Residual Pk gaps — L, high risk — decision 4 (optional)
F22vSu35 AIM-120D 0.09109 / AIM-9X 0.05779 / R-73 0.0064 / R-77 0.03585 vs the 0.1
floor; F16vMig29's four missile Pk anchors (AIM-120D 0.06485, AIM-9X 0.06133, R-73
0.02505, R-27 0 kills / 641 shots below the 0.1 floor) — the C1 investigation corrected
the earlier "F-16 leg closed" claim (the pins never supported it; see
`validation-history.md`), and C2's re-shaped dynamics moved the values again (the F-22's
AIM-120D re-opened at 0.09109 — dynamics coupling; the F-16's gun anchor closed). The
terminal Pk roll vs a defending target is the limiter. **The Tier-4 exit criterion was
already met** via its "documented model gap" clause, so this is stretch work — and W2.3's
measured finding (the defender's superhumanity may be the honest floor) says diminishing
returns are likely. Recommendation: accept/document unless a specific new lever emerges.

### C4 — Combined-arms validation — M–L, low risk (additive) — ✅ DONE 2026-12-10
Canonical **SEAD** (F-15EX vs SAM sites) and **naval-strike** engagements + external
anchors (published loss-exchange ratios where they exist). Today only three pure
air-to-air matchups are anchor-validated.

**Done:** the SEAD leg ships — `F15ExvSamNetwork`, a one-sided engagement (the harness
gains an optional `RedModel` + `GroundUnits`; the defending side fields ground units
only). The 8× F-15EX strike package flies into the standard Red ground footprint scaled
×10 (EW radar + fixed SAM battery + mobile SAM truck), engaging the deployment's
centroid. New banded/anchored quantities: the ground-kill rate (the SEAD mission metric)
and the combined-arms loss exchange (attacker aircraft lost per site destroyed). Three
published anchors (Vietnam SA-2 Pk via Momyer; Desert Storm HARM Pk; Bekaa/Desert Storm
loss exchange). The guard is clean; **two anchors fail as documented model gaps** — the
ARM Pk (0.0625, below the Desert Storm HARM floor: the reachability gap) and the loss
exchange (0.14, above the published SEAD ceiling: the undiminished IADS). The golden is
byte-identical (the extension is additive — the three pure-air legs are unchanged).

**Naval-strike deferred (scope deviation, user-confirmed 2026-12-10):** there is nothing
for a naval-strike engagement to strike today — ships are invincible *by design* (TODO M9:
`Ship.Alive`/`Integrity` are get-only constants; "resolving weapons against ships remains
a Later feature") and no anti-ship weapons exist (bombs are C5). A naval-strike leg would
measure all zeros. It lands when ship damageability + anti-ship munitions exist (C5+).

### C5 — Named ARM content + bombs — M, low risk (data-driven) — ✅ DONE 2026-12-10
Named AGM-88 HARM-family missiles + bombs (unguided/cluster) for DEAD, replacing the
generic `arm.json` placeholder (whose 150 km range is a stand-in). The open SEAD TODO.

**Done:** `arm.json` deleted; five named JSONs added — AGM-88C + AGM-88E (2× each, F-15EX),
Kh-31P (2×, Su-30SM), and the CBU-87 + Mk-82 bombs (2× each, F-15EX, `IsBomb`-flagged with a
ballistic gravity-only release solution + a CCIP-style drop gate). The ARMs carry the C4
reachability fix (seeker range = launch range, 148 km at Mach 2.5), closing the gap C4 pinned.
The re-measurement rewrites the leg's character: **stand-off suppression** — the first AGM-88C
kills the fixed battery at 110–148 km before the package enters the SAM envelope (0 of 8 SAM
missiles fired), so the loss-exchange anchor **closes** (0.0 vs [0, 0.1]; the C4 0.14 gap is
closed), 100/100 battles are loss-free stand-downs, and all 8 jets land. The AGM-88C Pk anchor
still fails (0.0625 < 0.2) — now on flyout attrition on re-targeted follow-ons (salvo overkill)
rather than reachability; the SAM anchor is unmeasurable (the SAM never fires). The AGM-88E's
0-kill baseline is exempted from the dead-weapon guard by the new `TargetLost` evidence (salvo
overkill ≠ dead weapon; the exemption is ARM-only by construction, so a genuinely dead weapon
stays detectable). Bands re-derived a thirteenth time; the golden re-pinned (`dd67b55d…`). Two
determinism fixes ride along: `FindIr()` excludes bombs and `LoadDirectory` sorts ordinal (the
pure-air legs are untouched — the IR lock range is unchanged). Naval strike stays deferred
(bombs are air-to-ground, not anti-ship).

### C6 — Replay files — M, low risk — ✅ done 2026-12-10 (code `9aa055b`)
Seed + input log → replayable session (cheap under determinism). Acceptance: record +
playback reproduces the battle byte-for-byte.

**Done:** `ReplayFile` (Core) — versioned camelCase JSON recording the inputs (scenario,
seed, map, weather, the tuning knobs) + the recorded `BattleFingerprint` (the repo's
canonical byte-identity hash — the same one the golden canary pins), the loader validating
every field against the CLI's ranges. The terminal's `--record <file>` (headless only — an
interactive session's keyboard input is not replayable) writes the file after the run;
`--replay <file>` rebuilds through the same `CreateSim` path, re-runs, and verifies: exit 0
when the recomputed fingerprint equals the recorded one, 1 on mismatch — a reproduced hash
*is* the reproduced battle. Additive: no sim behaviour change, golden unmoved
(`dd67b55d…`), no band changes.

### C7 — Radar sweeps/flicker + track quality over time — M, low risk — ✅ done 2026-12-10 (code `5374f14`)
The last open sensor TODO. Landed as two quality-only mechanisms on the radar paths
(`RadarPhysics`): the **scan ripple** (a 4 s rotation cosine, depth 0.25, per-observer
golden-ratio phase — quality 1.0 on dwell, 0.75 opposite) and the **track confirmation**
(+30% as a track is held, 6 s time constant, resetting after a 0.5 s fix gap). Both ride
the *reported* fire-control quality, applied after the per-target best-sensor selection
(selection reads the base quality — which sensor sees the target best is a stable physical
fact; the fold lands on the reported winner only): the detection membership (range / LOS /
clutter / notch), the coasted-track path, and the SEAD ground-emitter picture are untouched,
and no new RNG draws. Detections and launch timing moved, so the Track C rules applied: the
golden re-pinned (`dd67b55d…` → `50f5a2f1…`), the bands re-derived a fourteenth time (both
BVR legs reshape — each side's edge grows, the F-16's R-27 guard goes quiet; the WWII and
SEAD legs stand byte-identical), and the GateVsLive beam-25 km lines re-pinned with their
measured rationale (the ripple rides the data-link coasting merge; every verdict unchanged).

### C8 — WASM bundle smoke test — M, low risk — ✅ done 2026-12-10 (code `6e22601`)
A headless smoke test of the *published* Blazor WASM bundle (not just the C# logic),
so the deployed web artifact is exercised.

**Done:** `WebBundleSmokeTests` (Slow, zero new deps — Process + HttpClient + a byte
scan). (1) *Publish integrity:* the full .NET 10 WASM artifact inventory (fingerprinted
`.wasm` assemblies incl. Core + CoreLib + the full framework set + `dotnet.native.*.wasm`
the Mono runtime, the JS host, `.gz`/`.br` siblings for every served asset, ICU data, a
valid `runtimeconfig`) + index.html wiring resolved (no fingerprint placeholders, SRI on
the host script) + the embedded data byte-scanned inside the published app assembly (the
published assemblies are true wasm binaries, not loadable PEs — the resource names are
plain UTF-8, the lowercase data/ file names per the LogicalName convention). (2)
*Dev-server serving:* the real `dotnet run` (no launch profile — random port, so it never
collides with a developer's own dev server) serves the app shell, the fingerprinted
bootstrap script, the app's assets, the runtime wasm (HEAD), and the SPA deep-link
fallback, then the tree is torn down. **Residual (documented):** nothing *executes* the
WASM in a browser — no browser tooling in this environment or CI, and the plan sized C8
low-risk; a Playwright headless-browser test is the follow-up if in-browser execution
ever needs pinning. Found on the way: the WebAssembly package needed a security bump to
10.0.16 (CVE-2026-136568 — the audit's NU1903 under warnings-are-errors had broken the
build; see the CHANGELOG).

## Track D — community & resilience

### D1 — Mirror off the dedyn Gitea — XS, no risk — **deferred 2026-12-09 (decision 6: skip for now)**
The remote is Gitea on `dedyn.io` (dynamic DNS) — a single point of failure for 188+
commits of history. The user deferred the mirror; the single-host risk is accepted for
now. **Revisit before the Track-B refactors land** — history backup is cheap insurance
once the refactors start moving the tree, and a GitHub mirror would also unblock the
A3 Windows matrix leg.

### D2 — Release binaries + templates — S–M, low risk
A self-contained terminal binary release (so non-.NET users can play without building);
issue/PR templates (overlaps A1).

## Definition of done (repo's, plus this plan's)

- Code + tests + docs + CHANGELOG; `dotnet build` warning-free; `dotnet test --filter
  "Category!=Slow"` green; full suite green before merge; determinism preserved.
- **Track A + B units:** golden byte-identical (no re-pin). A moved golden in a B unit
  is a bug.
- **Track C units:** golden re-pinned in the same commit; bands re-derived ±20%;
  `OutcomeDistribution` pins updated; `docs/validation.md` + CHANGELOG + TODO updated.
- No `pk` data edits; no anchor edits that merely bless a failure.

## Recommended execution order

1. **D1** mirror (back up history first) → 2. **A1** ✅ license → 3. **A2** ✅ → 4. **A3** ✅
→ 5. **A4** ✅ → 6. **B1** ✅ mirror extraction (keystone, measurement-first) → 7. **B2** ✅
Pilot split → 8. **B3** ✅ constants registry → 9. **A5** ✅ doc taming (parallelizable) →
10. **C1** ✅ decisive-end → 11. **C2** ✅ WWII guns → 12. **C4** ✅ combined-arms validation
(SEAD leg done; naval-strike deferred to C5+) → 13. **C5** ✅ ARM content → 14. **C6** ✅
replay → 15. **C7** ✅ radar sweeps → 16. **C8** ✅ WASM smoke → 17. **C3** residual Pk
(optional) → 18. **D2** release binaries.

Rationale: back up history, make the warnings/CI gates mechanical, pay down the
structural debt (B) *before* adding behavior-changing realism (C) so the realism work
lands in clean code. A5 is docs-only and parallelizable. C3 is last/optional pending
decision 4.

## Decision points

1. **License (A1):** ✅ **RESOLVED 2026-12-09 — Apache-2.0** (A1 done).
2. **CI matrix on Gitea (A3):** partially resolved by decision 6 — with no GitHub
   mirror for now, the matrix stays a documented TODO (single-OS CI; the manual
   Windows check noted in `ci.yml`). Revisit if a mirror appears or Gitea's `matrix:`
   support is verified on this host.
3. **Track-B refactors now or defer?** ✅ **RESOLVED 2026-12-09 — done, not deferred**
   (B1 + B2 landed; B3 is the remainder).
4. **C3 residual Pk — invest or accept/document?** *Read: accept/document (the exit
   criterion is already met; W2.3 found the defender may be the honest floor).* **Open.**
5. **Decisive-end mechanism (C1):** ✅ **RESOLVED 2026-12-09 — option D implemented**
   (the dry→RTB pilot policy + the extended modern cap 25k; WWII keeps 10k). Decisive
   ends 4 → 88/100 and 2 → 46/100; bands re-derived; documented. See the C1 section
   above and `validation-history.md`.
6. **Mirror destination (D1):** ✅ **RESOLVED 2026-12-09 — skip for now** (D1 deferred;
   revisit before Track B lands).
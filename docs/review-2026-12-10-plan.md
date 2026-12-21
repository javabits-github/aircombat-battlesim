# Post-review implementation plan (2026-12-10 whole-project review)

Status: **proposed 2026-12-10.** Derived from [`review-2026-12-10.md`](review-2026-12-10.md).
It absorbs the three units left open by the 2026-12-09 plan (`review-followup-plan.md`):
**C3 → Track F**, **D1 → E3**, **D2 → E1**. Everything else there is ✅ done.
**Phase 0 complete:** J3 ✅ 2026-12-10, E4 ✅ `31f1e9b`, E1 ✅ `17cfab0`, E3 ✅ `0f4d7a4`.
**Phase 1 complete:** J1 ✅ `35748f5` (the `WeaponsSystem` split).

The review's verdict: *the engineering is A− and the culture is excellent — deterministic,
honest-sensing, self-critical — but the missile endgame is red, the airframe data is coarse,
and nobody can play it without an SDK.* This plan is ordered to fix the cheapest
high-leverage things first and to make the expensive fidelity work affordable.

## Findings (summary)

**Bad, in severity order:** (1) the validation gate is permanently red by design — eight
missile Pk anchors below the published floor, one unmeasurable; (2) IR missiles remain
near-non-lethal (R-73 ~1.3%, R-27 zero kills in 584 shots) — the residual is endgame
kinematics, not the guidance law; (3) the airframe data is coarse where it matters — 19/34
generic RCS, 7/34 aspect anchors, 17/34 IRST, static mass, no stores drag/TSFC;
(4) no air-to-air radar horizon (ground radars have it); (5) weather is a scalar field, not
a volume; (6) ships are invincible and unarmed; (7) damage is a single scalar (no
subsystems); (8) no IFF/ROE/civilians; (9) `WeaponsSystem.cs` (1 454) is the remaining god
file; (10) docs are excellent but chronology-first (no current-state one-pager);
(11) the full suite is 34–36 min on every push; (12) adoption (no binaries, no hosted URL,
single-host history, Linux-only CI, no in-browser execution test); (13) the terminal is
keyboard-only and flag-driven.

**Good (keep and protect):** enforced determinism + golden fingerprint + cross-platform
checks; zero-dependency Core; honest sensing end to end; a validation harness with
external anchors, mutation checks and a dead-weapon guard; data-driven content with
validating loaders; the decision-point/doc culture that states gaps instead of hiding them;
warnings-as-errors; the C8 published-artifact smoke test.

## The organizing principles

**1. Golden discipline (unchanged).**
- *Behavior-preserving units* (Tracks E, J): the golden fingerprint must stay
  **byte-identical** — no re-pin. A moved golden here is a leak; fix the unit.
- *Behavior-changing units* (Tracks F, G, H, I): re-pin the golden in the same commit and
  update the `OutcomeDistribution` pins.

**2. Measurement epochs (new).**
The 100-seed matrix and the band re-derivation cost ~15–30 min per leg; paying that per
commit makes the fidelity work unaffordable. Behavior-changing units are therefore grouped
into **epochs** (defined below). Every commit still re-pins the golden and keeps the *fast*
suite green; the matrix pins and `ValidationBands` are re-derived **once per epoch**, with
the epoch's measured snapshot written to `docs/validation-history.md`. This is a deviation
from the 2026-12-09 plan's "same commit" rule and is **decision point 1**.

**Mid-epoch CI policy.** Between epoch boundaries the `OutcomeDistribution` pins are stale
by construction (the matrix is Slow and CI's slow job runs on every push), so the slow job
*will* be red mid-epoch — that is expected, not a regression. The merge signal for a
mid-epoch behavior-changing commit is the **fast suite + golden + canaries**; the slow job
is informational until the epoch boundary re-derives the pins. **The epoch boundary is a
merge block:** nothing else lands between an epoch's last behavior-changing commit and its
re-derivation, and the boundary closes with a full-suite green. J5 (PR subset gate +
nightly full) institutionalizes this once it lands.

**3. Adoption work is independent.**
Track E and J3 change no simulation behavior, so they can land in any order, in parallel
with the fidelity work, and they unlock feedback (players, issues, a demo URL). Do them
first — they are the cheapest morale and credibility win in the plan.

**4. No anchor edits that merely bless a failure (unchanged).**
F5 is the *single* place an anchor may move, and only with a published physics rationale
and an explicit decision (decision point 2).

**5. The plan stays scannable.**
The review's own criticism of doc bloat applies here: each landed unit gets a short ✅ line
plus the CHANGELOG link — not a chronicle. Chronicles go to the CHANGELOG /
`validation-history.md` as usual.

## Overlap with the 2026-12-09 plan

| Old unit | New home | Note |
|---|---|---|
| C3 — residual Pk gaps | **F1–F5** | Expanded from "close the Pk" to the full endgame program. |
| D2 — release binaries | **E1** | Plus versioning (E4) and a tool package. |
| D1 — mirror | **E3** | ✅ Done 2026-12-11 — GitHub mirror, drill passed. |

---

## Track E — delivery & adoption (behavior-preserving; golden unchanged)

**Rule:** no simulation behavior changes; the golden is untouched.

### E1 — Release binaries + a `dotnet tool` (D2) — S–M, low risk — ✅ DONE 2026-12-10 (`17cfab0`)
**Why:** "play" currently means "install a .NET 10 SDK". **What:** self-contained,
single-file terminal builds for `linux-x64`, `win-x64`, `osx-arm64` (and `osx-x64` if
cheap), published by a release workflow on tag; plus `dotnet tool install` packaging of the
terminal. **Acceptance:** a downloaded binary runs the canonical `--non-interactive
--ticks` battle on a machine with no .NET installed; `--version` prints the tag; the
release page carries the three artifacts and the checksums. **Deps:** E4 (versioning).

**Done:** the terminal packs as a .NET tool (command `aircombat`, data inside the
package); `scripts/publish-release.sh` produces the four self-contained builds +
checksums and runs the acceptance battle with no .NET on PATH (passed — osx-x64 was
cheap, so it ships too); `scripts/create-release.sh` cuts the page via the Gitea API
(needs `GITEA_TOKEN`; the tag workflow runs it when the secret is set). The first cut
is the `v0.1.0` act. Code `17cfab0`; see the CHANGELOG.

### E2 — Host the WASM viewer — XS–S, low risk — ✅ DONE 2026-12-11 (`f1162ef`)
**Why:** the viewer is already a static bundle; a URL is worth more than any feature for
discovery. **What:** publish `src/AirCombat.Web` and deploy `wwwroot` to the chosen static
host; add the demo link to the README; add a deploy smoke (curl the shell + one
`_framework` asset) to CI. **Acceptance:** the public URL loads the app shell with SRI
intact and the runtime wasm resolves; the README links it. **Deps:** E3 (host choice),
C8 (the bundle is already verified locally).

**Done:** live at `https://javabits-github.github.io/aircombat-battlesim/` (GitHub Pages on
the mirror; `configure-pages` turned Pages on). `.github/workflows/pages.yml` publishes,
uploads `bundle/wwwroot`, deploys, then runs the acceptance against the live URL (shell +
SRI + fingerprinted bootstrap + runtime wasm). The shell's `<base>` is relative now — Pages
serves the site on a subpath. The job is guarded to the mirror (verified skipped on Gitea).
Code `f1162ef`; see the CHANGELOG.

### E3 — Mirror off the single dynamic-DNS host (D1) — XS, decision-gated — ✅ DONE 2026-12-11 (`0f4d7a4`)
**Why:** 227 commits, one host, one author, no off-site copy. **What:** push the full
history to the chosen mirror and keep it in sync (a scheduled push or a second remote);
document the restore procedure. **Acceptance:** a fresh clone from the mirror builds and
tests green; `git log` is complete; a written restore drill passes. **Deps:** decision
point 5.

**Done:** the mirror is GitHub (decision 5) — `github.com/javabits-github/aircombat-
battlesim`, full history pushed. `scripts/mirror.sh` is the sync mechanism (main + tags,
credential-helper auth); `scripts/restore-drill.sh` + `docs/restore.md` are the written,
runnable drill — passed 2026-12-11: fresh clone, same HEAD + 236 commits, build clean,
fast suite 1,149/0 from the clone. Code `0f4d7a4`; see the CHANGELOG.

### E4 — Versioning + release notes — S, low risk — ✅ DONE 2026-12-10 (`31f1e9b`)
**Why:** no release metadata exists; binaries without versions are not supportable.
**What:** a single version source (`Directory.Build.props` or a `VERSION` file) surfaced in
`--version` and the web HUD; a `CHANGELOG`-derived release-notes step in the tag workflow.
**Acceptance:** tag → binaries with a matching version string; release notes generated from
the CHANGELOG section. **Deps:** none.

**Done:** `<Version>` in `Directory.Build.props` (the single source) → `BuildInfo` →
terminal `--version` + the web HUD chip; `scripts/release-notes.sh` + `release.yml`
(tag → build → version-match verify → CHANGELOG-delta notes to the job summary). The
release *page* (binaries + checksums + the tool) is E1's, on top of the workflow. Code
`31f1e9b`; see the CHANGELOG.

### E5 — In-browser smoke test (C8's residual) — M, medium risk — ✅ DONE 2026-12-12 (`dbaf533`)
**Why:** nothing executes the WASM in a browser; a runtime break ships silently. **What:** a
Playwright headless test (CI-only job, opt-in locally) that loads the published viewer, waits
for the first rendered frame/HUD value, and asserts no console errors. **Acceptance:** the
test fails on a deliberately broken bundle and passes on `main`; documented as an optional
job so the local fast loop stays dependency-free. **Deps:** E2, decision point 3.

**Done:** landed with J4 (`dbaf533`): `tests/browser` (Playwright, Node) + `browser.yml` —
see J4's Done block. The residual is closed: the published WASM now executes in a browser in
CI (mirror-only; locally opt-in, so the .NET loop stays dependency-free).

---

## Track F — endgame fidelity (the Pk gap; behavior-changing)

**Goal:** the pure-air Pk anchors are met, or the anchor is replaced with a sourced range
and a published physics argument. **Rule:** measurement-first — F0 lands before any model
change, and every F unit re-pins the golden and updates the fast pins.

### F0 — Endgame instrumentation — S, no behavior change — ✅ DONE 2026-12-12 (`8382e59`)
Capture, per shot: miss distance at closest approach, seeker LOS rate at the endgame,
target G and aspect, fuze state, and the loss reason. Emit as a deterministic aggregate
(reused by tests; never in the sim loop). **Acceptance:** a report that explains, per
weapon, *why* shots miss (the review's claim is kinematics, not guidance — prove or
disprove it before changing anything).

**Done:** `Shot` carries a trailing `Endgame` record — closest approach over the flight
(`Missile.MinDistToTarget`, a pure per-tick accumulator in the guidance loop), target
peak G, true-state endgame geometry (aspect/closing/LOS rate — the spec's "seeker LOS
rate" taken from the truth: the seeker's noisy estimate is not the endgame the target
experienced), the exact Pk the fuze roll was tested against (passed from the fuze site),
and the pitbull flag — captured at resolution by the shot recorder; guns/bombs carry
none. `EndgameReport` (`Validation/`) aggregates it per weapon (loss classes + fuze/
expired geometry) into the `--validate` report; `--endgame <file>` dumps the per-shot
CSV. **Acceptance:** the report is F1–F4's decision input (100 seeds, value-identical to
the epoch baseline — zero drift, the golden unchanged): expired-short dominates every
weapon (median closest approach ~0.5–1 km — kinematics confirmed as the dominant loss
class), countermeasures are the big secondary class for the IR/legacy weapons (R-73
50–52% decoyed; R-27 58% decoyed+pitbull — F4's territory), fuze failures ride honest
low Pk at closed geometry, and SEAD is delivery not lethality (the AGM-88s die 21–34 km
short of stationary sites but kill 99/106 at the gate). The review's claim stands,
refined. Details: the CHANGELOG entry.

### F1 — Seeker gimbal + look-angle limits — M, medium risk — ✅ DONE 2026-12-12 (`ab0ebcc`)
**Why:** a real seeker loses lock when the target leaves its gimbal; today it does not.
**What:** per-missile `GimbalLimit`/`LookAngle` data, lock-loss → re-acquire window →
miss, applied in the live flyout **and** the gate (one policy source, per B1's lesson).
**Acceptance:** F0 shows a measurable, physically-motivated miss-distance shift; golden
re-pinned; gate-vs-live cross-check re-baselined.
**Abort/escalate:** if the gimbal model does not measurably shift miss distance in F0's
report, stop — the endgame limiter is elsewhere (probably F2/F3), and a lock-loss mechanism
that changes nothing is dead weight.

**Done:** `gimbalLimit` (rad, half-angle) on `MissileType`/`MissileTypeFile`/JSON — all
27 non-bomb data files + the 4 built-ins (the bombs exempt; 0 = the unlimited sentinel),
values the wider of a sourced field-of-regard (AMRAAM ±60°, R-73 ±75°, HOBS IIRs 90°+)
and the `maxAspect` floor (the invariant `GimbalLimit ≥ MaxAspect`, pinned by the data
tests — the launch gate permits up to that aspect, so a narrower seeker would waste legal
launches; shipped band 1.047–1.8 rad). One policy source (the B1 lesson):
`WeaponsGeometry.SeekerInGimbal`, read by both the live seeker branch (on the *true*
target direction — the gimbal is a mechanical field-of-regard limit, not a measurement;
the range gate stays estimate-based) and the gate's two-body fly-out. Live: lock loss
outside the cone falls through to the midcourse/pitbull/coast fallbacks, re-acquisition
rides the existing stale-track machinery; gate: blind IR flies straight (the coast's
stand-in), radar-guided keeps the steer (the midcourse picture's stand-in). The limit
joins the no-escape memo's type hash (the T4.1(f) rule). **Acceptance met:** the F0
report shifts measurably and physically-motivated — the expired-short medians move on
every weapon the cone binds (AIM-9X 500→533 / 430→379 m; AIM-120D 943→923 / 955→929 m;
R-77 900→915 m), the loss classes re-organize (R-27 pitbull 204→223; R-73 decoys
475→455), and the cross-check's tail-25 overshoot case is the signature (55 m at 180°,
lock lost, midcourse fall-through, OutOfEnergy instead of terrain) — but honestly
secondary: expired-short stays ~72% at ~0.9–1 km, so the gimbal is a fidelity layer, not
the dominant lever (F2/F3 own that). The abort clause does not fire. Golden re-pinned
(`3f7c2f1f…` → `1950d2a7…`); cross-check re-baselined (the tail-25 row reshapes, the two
beam rows drift ≤ ~1% — beam shots start ~90° off-axis, outside the cone, and now begin
on the midcourse solution; 8/12 agreement unchanged); the 20-seed pins re-derived
mid-epoch (the F-track cadence keeps the PR gate green as the merge signal — a deviation
from G1's stale-by-design, documented in MatrixPins; the F-22 leg's AIM-120D anchor
closes at 20 seeds, 0.12105); the Fox-2 canary moves to seed 6 (seed 1 — G1's re-pin —
closes without an IR shot; 23/24 seeds produce the progression). The 100-seed guards
moved on both BVR legs (the R-27 dead again at 100 seeds; the AIM-9X/R-73/R-77/kill-rate
guards over their stale ceilings) — known-red nightly until the Phase 5 epoch; the
anchor set is unmoved (9/20). Details: the CHANGELOG entry + the validation-history
chronicle.

### F2 — Endgame guidance completion — M, medium risk — ✅ DONE 2026-12-12 (`d5cc5ec`)
**Why:** the PN law cannot convert a hard beam (B1's cross-check found exactly this).
**What:** augmented PN with lead bias / a terminal lead-pursuit blend near the fuze, plus
the energy-aware turn budget the current law ignores. Keep it a completion of the existing
law, not a new model. **Acceptance:** beam-geometry Pk rises without breaking the head-on
anchors; cross-check verdict agreement improves (8/12 is the baseline to beat).
**Abort/escalate:** if augmented PN does not move beam-geometry Pk toward the floor, stop
rather than tune constants — escalate as a decision point; the 8/12 gate divergence may be
the honest limit of the two-body model.

**Done:** the PN law completed with a starved-weighted **lead bias** — zero on every
closing aspect (the T4.3(a) head-on/tail wins bit-identical, pinned), ramping in as the
closing starves toward the beam (`Tuning.Guidance.LeadBlendClosing` 0.5 — the gate's own
"not usefully closing" boundary; the lead point extrapolated by a closing-floored tGo +
the near-fuze target acceleration; `LeadGain` 0.25 1/s) — bounded by the **energy-aware
turn budget** (`MissileAero.SustainedLoadFactor`: the thrust-drag balance g, the missile
analogue of the aircraft's sustained bank; fully data-derived, capped MaxTurnG / floored
1g, legacy → the design limit). The bias is a sustained commitment: measured, the
uncapped 90° beam commit bled 1372 → 124 m/s and expired 7 km short (the death spiral);
under the budget the missile holds speed through it. The PN terminal dash is untouched
(the instantaneous aero-g cap). **Acceptance #1 met — beam Pk rises, head-on anchors
unbroken** (the abort clause does not fire): the F-16's AIM-120D aggregate Pk 0.06358 →
0.15625 (30/192, 20 seeds) — over the 0.1 floor, **the first BVR anchor the F-track
closes**; the F-22's AIM-9X triples (0.03046 → 0.09259 — the tail-chase conversion win
0.078 → 0.182); per-aspect beam 0.108 per-shot (0.407 per-fuze); the WWII + SEAD legs
byte-identical. **Acceptance #2 not met — the cross-check stays 8/12** (the two AIM-9X
tail rows relabel Expired → OutOfEnergy, non-reached; the AIM-120D divergence rows drift;
the beam-10km optimistic chase resolves 41 → 142 s — no verdict, reached flag, or
agreement count moves); the 8/12 ceiling is the honest limit of the two-body model the
abort clause's own parenthetical anticipated — an F5 known-gap-canary candidate / a
future gate-fidelity unit, not a tuning target. Golden re-pinned (`1950d2a7…` →
`d60bc153…`); the 20-seed pins re-derived mid-epoch (the F-16 leg's AIM-120D anchor
closes, the stale ±20% bands fire on the improvement — Blue kill rate 3.95 + Pk 0.15625
guards; the F-22 leg's AIM-9X climbs over its ceiling, the R-73 dips under its floor,
the AIM-120D anchor holds closed); the 100-seed table + bands stay deferred to the
Phase 5 boundary (known-red nightly). Details: the CHANGELOG entry + the
validation-history chronicle.

### F3 — Warhead/fuze lethality — S–M, medium risk — ✅ DONE 2026-12-12 (`5efe9a7`)
**Why:** base Pk 0.95 × a single lethal radius is too coarse; fragmentation vs blast vs
continuous-rod differ. **What:** per-warhead-class lethal-radius/fuze-arm model (proximity
fuze arming delay, blast vs fragmentation falloff), wired through `MissileType` data.
**Acceptance:** Pk is sensitive to warhead class in the expected direction; no anchor
regression.
**Abort/escalate:** if warhead-class sensitivity does not appear in the expected direction,
revert — the coarse 0.95 base model may be the honest abstraction, and a finer one that
changes nothing is complexity without fidelity.

**Done:** the miss-distance geometry became class-aware — `Lⁿ/(Lⁿ + dⁿ)` with the exponent
from the warhead class (`Tuning.Warhead`: fragmentation 3, continuous-rod 2, blast 2); the
rod/blast term keeps the historical product form, so their Pk — and the closed AIM-120D
anchor, the SEAD leg — are bit-identical to pre-F3, and L keeps its half-Pk meaning for
every class. The class is data: all 29 missile files declare `warheadClass` (22 frag / 1
rod — the AIM-120D / 6 blast), resolved against the catalog at load; the built-ins mirror
it. The proximity-fuze arming delay (`fuzeArmTime`) lands as data + a gate + loader
validation + tests, gate-redundant as shipped (every file omits it — default 0 = armed at
launch; the launch envelope already carries arming and no sourced per-type setback numbers
exist — the mechanism stays for a future sourced type, documented, not invented).
**Acceptance #1 met** (the abort clause does not fire): the frag cubic is pinned denser
inside one lethal radius and thinner beyond it than the rod/blast inverse-square (1/28 vs
1/10 of base at d = 3L), and the battle-level frag fuze Pk dips (F-16 AIM-9X 0.236 →
0.182, R-73 0.045 → 0.012 median) while the rod geometry stays bit-identical; the WWII +
SEAD legs are byte-identical. **Acceptance #2 — one anchor regression, accepted and
flagged for F5:** the F-16's AIM-120D 100-seed Pk fell 0.10089 → 0.09645 under the 0.1
floor — pure coupled dynamics on a borderline anchor (the rod geometry is bit-identical,
same 902 shots; 91 → 87 kills), 100-seed only, the 20-seed gate unaffected (0.13472
closed); F5 (decision 2) is the designated place to close or re-anchor. Golden unchanged
(`d60bc153…` — the canonical ModernBattle flips no frag outcome at its seed); the 20-seed
pins re-derived mid-epoch (the F-16 leg gains the AIM-9X Pk guard; the F-22 leg gains the
Red kill rate + R-77 guards, its AIM-9X anchor closing at the subset only — 0.1055 vs the
100-seed authority's 0.079, sampling scatter documented); the 100-seed table + bands stay
deferred to the Phase 5 boundary (known-red nightly). Details: the CHANGELOG entry + the
validation-history chronicle.

### F4 — Countermeasure discrimination — M, medium risk — ✅ DONE 2026-12-12 (`a47451b`)
**Why:** flares/chaff currently work as a single probability, not as physics. **What:**
flare seduction as a function of aspect/altitude/thrust; chaff as a centroid vs range-gate
competition; both per seeker type. **Acceptance:** the IR Pk responds to aspect and flare
count; the SARH Pk responds to chaff and geometry; the WWII/SEAD legs stay byte-identical.
**Abort/escalate:** if countermeasure discrimination does not change IR/SARH Pk in the
expected direction, stop — and never paper over the residual with a global Pk edit (the
standing rule: no `pk` data edits).

**Done:** the single flat burst roll became per-seeker-type discrimination —
`DecoyProbability(m, a, est, burstCount)` keeps the T2.2b geometry terms (aspect,
angle-off, range, skill) and adds a seeker-type term. The IR seeker (Fox 1) is seduced
by flares: an altitude factor (a cold sky background lets the flare stand out;
`FlareAltitudeGain` 0.25 ramping to `FlareAltRefAlt` 10 km), a thrust factor (an
afterburning plume outshines the flare; `FlareAfterburnerMask` 0.65), and a burst-count
factor (more competing IR sources; `FlareBurstFloor` 0.70 → 1.0 at a full burst — and
how depletion bites: a depleted loadout presents a weaker burst). The radar seeker
(Fox 2/3/0) faces the chaff-cloud centroid competition: the cloud's effective RCS
(`ChaffCloudRcsPerStrip` 8.0 m² per countermeasure) competes with the target's
aspect-aware RCS (G1) — the share `σ_cloud/(σ_cloud + σ_target)` pulls the seeker's
centroid off the target — with an active-seeker ECCM (`ArhChaffDiscrimination` 0.25 for
fire-and-forget Fox 3; SARH Fox 2 + command SAM Fox 0 fully pulled ×1.0). The six
constants are new model values in `Tuning.Countermeasures` (pinned); no new `MissileType`
data (the taxonomy derives from the existing `FoxNumber`/`IsRadarGuided`/
`IsFireAndForget` flags); `DecoyProbability` stays pure (the single success roll stays in
`DeployCountermeasures`), so the determinism contract holds. **Acceptance #1 met** (the
abort clause does not fire): the IR decoy probability responds to aspect (rear ×1.5 /
front ×0.5), altitude, thrust, and flare count; the radar decoy probability responds to
chaff count and the cloud-vs-target RCS geometry, with the active seeker discriminating
the cloud (ARH < SARH); at the battle level every IR/SARH/ARH decoy outcome shifts. The
WWII (guns-only) + SEAD (ARMs target ground emitters — no aircraft-decoy path) legs are
byte-identical — the 20-seed matrix passes both (pins unchanged). Golden re-pinned
(`d60bc153…` → `32977596…` — the intended, deterministic event-sequence move); the
20-seed pins re-derived mid-epoch (the F-16 leg gains the R-73 Pk guard + the Red kill
rate; the F-22 leg swaps the AIM-9X guard for the AIM-120D and re-opens the AIM-9X
anchor); the 100-seed table + bands stay deferred to the Phase 5 boundary (known-red
nightly). Details: the CHANGELOG entry + the validation-history chronicle.

### F5 — Close or re-anchor (decision point 2) — S, docs + a decision — ✅ DONE 2026-12-12 (`a23589f`)
**What:** with F1–F4 landed, re-measure. For each anchor: met → mark closed; still short →
replace the floor with a sourced range (cited) and write the physics argument in
`validation.md`; or move the anchor to a separate "known-gap canary" that is expected-red.
**Acceptance:** the validation gate is green, or every remaining red is an explicitly
approved, dated, sourced decision. **No anchor moves without decision 2.**

**Done:** the Phase 5 epoch boundary — the second *epoch-boundary* re-derivation, carrying
the whole F-track at once. **Decision 2 approved (2026-12-12): known-gap canaries, all
nine** — the 100-seed re-measurement closes **both AIM-120D ≥ 0.1 anchors by meeting the
floor** (F-16 0.0897 → 0.12897, resolving F3's carry-over; F-22 0.09652 → 0.15633,
closing the leg's dynamics-coupling chronicle — Tier-4 exit closed, C2 re-opened, C7 held
open, G1 closed at the subset, G3 re-opened, the F1/F2/F4 cumulative endgame work closes
for good), and the nine remaining gaps — the six low-Pk missiles (AIM-9X / R-27 / R-73 on
each BVR leg), the WWII TTFK, and the SEAD AGM-88C / SAM — **stay at their published
floors** as dated, sourced known-gap canaries (re-anchoring them to a lower sourced range
would bless the honest energy/semantics gap, which the standing rules forbid — "no anchor
edit that merely blesses a failure"). The acceptance is met in its second form: the gate is
green and every remaining red is an explicitly approved, dated, sourced decision — each
recorded in `validation.md` with its physics argument + loss-class breakdown. The common
limiter, from the endgame report: the **expired-short energy budget** (the expired shots'
median closest approach 430–970 m — the finite motor running out chasing a defending
target) plus the **terminal Pk roll** for the shots that do arrive; the R-77 is the named
exception (Pk-failed-dominated, 799 vs 350 expired — the SARH illumination-loss/fuze
path, not the motor). A missile motor/energy unit is the candidate follow-up that would
close the IR/SARH residuals — the kinematic limiter F0 named that Track F did not own.
The bands re-derived a **sixteenth time** (the F-16 + F-22 bands re-center on the new
baselines — absorbing the Phase 4 era's over-ceiling guards, all improvements; the
Spitfire + SEAD bands stand unchanged — byte-identical / identical-lethality baselines);
the pins re-pinned at **both cadences** from the runs' found sets, never hand-edited (the
100-seed guards clean on all four legs — the R-27's one damaging hit of 711 shots keeps
the dead-weapon guard silent; the 20-seed subset keeps the F-16 leg's two genuine
sampling trips — the R-27 dead-weapon re-trip at 145 shots and the low-count R-73 Pk
dip). F2's 8/12 gate cross-check carry-over resolves as a **documented known gap** (the
two-body gate's honest limit the abort clause anticipated, pinned by
`DefenderPolicyCrossCheckTests` — a future gate-fidelity unit owns it, not a tuning
target). Behavior-preserving by construction: **golden unchanged** (`32977596…` — no sim
code moves). Verified: full build 0 warnings / 0 errors; the fast suite green (Core 987 /
Terminal 141 / Web 73 / MapGen 37); the 100-seed + 20-seed matrices 4/4; the canary
subset 14/14 (Release, 20 seeds); the mutation check 2/2 (the degraded catalogs stay
physical-only against the re-derived bands). Details: the validation.md epoch update +
the validation-history chronicle + the CHANGELOG entry.

---

## Track G — data calibration (mostly data; behavior-changing when it moves detection)

### G1 — Aspect RCS across all 34 airframes — M, low risk — ✅ DONE 2026-12-12 (`23e8678`)
**What:** front/side/rear anchors (or a documented single-value rationale) for every jet,
sourced where possible. **Acceptance:** a data test requires aspect anchors or an explicit
`generic: true` rationale; the F-22/Su-35 asymmetry stays inside its measured band.

**Done:** all 34 airframes carry a complete anchor set or an explicit `generic:true`
rationale — the G5 invariant, un-skipped and green. The 7 sourced stealth/semi-stealth
anchor sets are untouched; the 18 conventional jets get the documented aspect model
(front 0.5×, side 1.5×, rear 0.8× the scalar — standard planform ratios, engineering
estimates: the sourcing dead-end this plan anticipated for Soviet-era and conventional
types, resolved as written — an honest model plus a written rationale, never fabricated
per-airframe numbers); the 8 WWII props + the Fencer are `generic:true` (loader-inert).
Both acceptance criteria met: the data test (`AircraftDataTests`' 7 + 18 + 9 = 34
partition + the exact ratios; `DataCompletenessTests`' invariant) and the F-22/Su-35
ratio anchor (≥ 1.5), which passes under G1 — measured over the 20-seed subset. Golden
re-pinned (`50f5a2f1…` → `8a3a9120…`); the 20-seed matrix drift is measured (the AIM-120D
anchor closes on both BVR legs; a new TTFK floor miss on F16vMig29 by 0.8%) and the pins
stay stale by design until the Phase 4 epoch boundary — the found-sets are that
re-derivation's measurement. The Fox-2 canary moves to seed 1 (the canonical seed's
trajectory now merges to guns without an IR shot — a valid outcome; IR still fires in the
ColdWar/Skirmish legs and 4 of 5 modern seeds). Chronicle: `docs/validation-history.md`.

### G2 — IRST completeness — S, low risk — ✅ DONE 2026-12-12 (verification; no code change)
**What:** `irstRange` for every airframe that carries one historically, and `0`/omitted for
those that do not. **Acceptance:** the data test distinguishes "no IRST" from "forgot the
field".

**Done:** the data was already complete — G5's pre-written completeness test found it
historically correct when it pinned the invariant, so this unit is the verification +
record, landed with no data/code change (nothing moved: no golden re-pin, no matrix
drift). Measured 2026-12-12: **17/34** airframes carry `irstRange` — exactly the seventeen
modern jets, pinned per-value by `AircraftDataTests.IrstData` (10–18 km, the plausible
band) — and the other **17/34** (the 8 WWII props, the 8 early cold-war jets, and the
fictional Fencer) correctly omit it: none of those eras fitted an IRST, and the Fencer's
absence is an explicit design choice (it fields IR missiles but no search set; IR
employment still works via the seeker/radar cue — the Skirmish leg fires Fox 2 without
one). The roster — `DataCompletenessTests`'s `PreIrstEra` list and its
`Irst_Status_Matches_The_Documented_Pre_IRST_Eras` test — is what turns "no IRST" from a
forgotten field into an explicit decision: a modern jet that omits `irstRange` fails the
test instead of silently defaulting to 0, and a pre-IRST airframe that grows one fails the
other half. Both halves green (26 tests). The sensor model consumes the data (`SensorSystem`
scales `IrstRange` by weather × aspect × altitude), so the completeness has real effect. The
per-value sourcing is bounded — no public aspect-resolved IRST numbers exist for most of
these types — so the honest band plus the explicit roster is the outcome, the same principle
G1 applied to aspect RCS.

### G3 — Mass as state — M–L, medium risk — ✅ DONE 2026-12-12 (`7f72d16`)
**What:** fuel burns → mass falls; stores weight and stores drag; TSFC in place of a flat
`fuelBurn`. Touches `FlightModel`, `Aircraft`, the loadout model, and the golden.
**Acceptance:** a bingo-fuel jet turns measurably better; the matrix re-derives within the
epoch; no airframe violates its EM sanity check (G4).

**Done:** fuel stops being a timer. `Aircraft.Mass` is now derived — baseline mass (full
fuel + default loadout) minus burnt fuel minus spent stores — and every turn limit reads
the live mass: `LiftLimit`, `SustainedLoadFactor`, the Step energy integration, and the
corner speed all take `a.Mass` instead of the model constant. The flat `FuelBurn` is gone
(model, loader, all 34 data files); `AircraftModel.Tsfc` is required and the loader rejects
`≤ 0`. **Calibration is pacing-preserving by derivation:** each airframe's `tsfc` comes from
the established `fuelBurn` figure — jets `fuelBurn·9.81·3600/militaryThrust` (kg per kgf·h),
props `fuelBurn·3600/propPower` (kg per kW·h) — so the reference condition (full throttle at
military power, sea level; props: full shaft power) burns *exactly* the old rate for all 34
airframes (verified per-file, and pinned by
`Reference_Condition_Burn_Matches_The_Established_Rate`). The provenance is documented as
derived/game-pacing, not published engine data: the jet figures sit below the published dry
TSFC (~0.75–1.2 1/h for modern types) and the prop figures above piston bsfc — re-calibration
against published data is a separate future unit, recorded as such. **Burn shape:** jets ride
the live `EffectiveThrust` (throttle, √ρ falloff, damage, AB) times the new
`FlightModel.AfterburnerTsfcFactor` (1.3 — chosen so the AB's total burn stays close to the
old flat 2.2× at the typical thrust ratio ~1.7, so the AB dashes do not silently re-time);
props burn shaft power × throttle with no altitude factor (a supercharged engine holds rated
power — the documented divergence from the old blanket 0.55+0.45ρ factor). **Stores:**
`Loadout.Consume` tracks `SpentStoreMass` (the 5 C5 missiles gain sourced `launchMass` —
AGM-88C/E 360, CBU-87 430, Mk-82 227, Kh-31P 600), and `Loadout.StoreDragArea` adds the
carried stores' drag area (declared `cd0 × referenceArea`, else a 0.06 m² fallback) to both
the live integration and the sustained-turn limit; gun ammo stays in the baseline (rounds are
a few kg). **Acceptance:** (1) the bingo-fuel jet — `Bingo_Fuel_Jet_Turns_Measurably_Better_
Than_The_Full_Fuel_One`: a half-tank Fencer out-turns the full one (sustained rate +~19% at
200 m/s where both sit under the G cap, instantaneous +~20% below corner speed where the wing
is lift-limited, and a deeper sustained bank under the same command); (2) the matrix
re-derives *at the epoch boundary* per the cadence decision — the 20-seed found-sets are
captured in the validation-history G3 chronicle for that re-derivation (3 legs drift:
F16vMig29, F22vSu35, SpitfirevBf109; F15ExvSamNetwork green); (3) no airframe violates its
EM sanity check — `EmEnvelopeTests` 3/3 green, because the t=0 identity (full tank ⇒
`Mass == Model.Mass` exactly) keeps the battle-start physics the envelopes were calibrated
against. `MassAsStateTests` (new, 7 tests) pins the identity, the pacing anchors, the burn
shape, and the store ledger; the G5 `tsfc` invariant un-skips green. Golden re-pinned
(`8a3a9120…` → `3f7c2f1f…`) — every jet grows lighter as it burns, moving the launch timing,
the merge geometry, and the end state; intended and deterministic. `DefenderPolicyCrossCheck`
re-pinned from measurement (all 12 verdicts and the 8/12 agreement intact; one row's maneuver
count moves 7 → 6, the rest ≤ ~1%). Pacing measured across the four canonical scenarios
(pre → post): Skirmish 75.2 → 59.9 min (8 → 2 engine-offs), ModernBattle 58.7 → 14.4 (11 → 0),
WWII 12.0 → 12.5 (4 → 2), ColdWar 26.6 → 31.2 (5 → 5) — the *rates* are preserved by
construction; the battle-length spread is the deterministic-battle chaos any physics re-model
moves, recorded as measurement, not chased as a regression.

### G4 — EM-diagram validation — M, medium risk — ✅ DONE 2026-12-12 (`e60230d`; test-only)
**What:** a data test (not a battle test) comparing each airframe's sustained and
instantaneous turn at 5 000/10 000 m against a published EM envelope, with a documented
tolerance. **Acceptance:** every airframe either passes or is on a short, dated exception
list.

**Done:** `EmEnvelopeTests` (three tests over the 33 real airframes, the fictional Fencer
exempt). **Sustained** turn is the peak of `Aircraft.SustainedTurnRate` over a military-
power speed sweep (the strict "sustained" reading — afterburner off, the turn the airframe
holds indefinitely). **Instantaneous** turn is `Aircraft.InstantaneousTurnRate` evaluated
**at corner speed**: there the wing's lift capacity exactly equals the structural G-limit,
so the evasion card's 1.8× transient factor (`DefenderProfile.HardGFactor`) is nulled by the
lift cap and the property returns the airframe's *physical* max-G turn — the
published-EM-comparable number, not the policy-inflated sweep peak the F-pole gate uses. A
third test applies the T4.2c invariant to the whole roster: turn rate falls with altitude.
**Sourcing honesty:** a true per-type EM diagram is published for only a handful of types;
for the other ~25 there is none, and inventing per-type turn references would be exactly the
fabricated precision G1 (aspect RCS) and G2 (IRST) refused — so the envelope is a
*physics-anchored plausibility band* per era (bounds argued from thrust-limited sustained
turn, G-limit/wing-loading-limited instantaneous turn, and the few historically known
extremes: the Zero's ~35°/s corner-speed peak sets the prop ceiling), with the margins as
the documented tolerance. **Acceptance met:** every airframe sits inside its era envelope at
both altitudes; the dated `EmExceptions` list is empty. Test-only — no sim/data change, so
the golden is byte-identical (`8a3a9120…`, no re-pin, no matrix drift) and the fast suite is
green (922 passed, 1 skipped = the G3 gap). This is the check G3's acceptance ("no airframe
violates its EM sanity check") points at. One observation carried forward, not fixed here:
the Bf 110's wing area (52.3 m²) gives it a wing loading (111 kg/m²) below the Zero's
(128) — anomalous for a heavy twin, but the published figure is ambiguous (its declared
stall speed is only self-consistent with the larger area, and its ~6 aspect ratio implies
nearer 44 m²), so it is not asserted as an error; a data-review unit with a sourced figure
is the place to settle it.

### G5 — Data-completeness tests — S, low risk — ✅ DONE 2026-12-12 (`a2d0c76`)
**Why:** lock the gaps before filling them. **What:** extend `ContentCountTests` (or a new
`DataCompletenessTests`) to assert the invariants G1–G3 will establish. **Acceptance:** the
current gaps fail the test; the test is added as `Skip`/documented until its unit lands, or
lands with the first fix. **Do first** so the work is pinned.

**Done:** `tests/AirCombat.Core.Tests/DataCompletenessTests.cs` reads the raw
`data/aircraft/*.json` — so it sees fields the loader does not parse yet (G1's `generic`,
G3's `tsfc`), which is the point of pinning first. G1 (aspect RCS: every airframe carries a
complete front/side/rear anchor set or an explicit `generic:true` rationale) is **red** —
27/34 declare neither — and `Skip`-ped with a dated reason; G3 (mass-as-state: every
airframe declares the `tsfc` that replaces flat `fuelBurn`) is **red** — none does — and
`Skip`-ped; both un-skip in the commit that fills the gap. G2 (IRST) is **green**: the data
is already historically correct — all 17 modern jets carry `irstRange`, the pre-IRST-era
roster (WWII props + early cold-war jets) must not — so the test pins that state and turns
"no IRST" from a forgotten field into an explicit decision. Fast suite green (917 passed,
2 skipped); build warning-free. See the CHANGELOG.

---

## Track H — sensing & environment (behavior-changing)

### H1 — Air-to-air radar horizon — S, low risk — ✅ DONE 2026-12-12 (`0734f98`)
**What:** apply Earth-curvature horizon to air-to-air radar/visual LOS (the same
`RadarHorizon` geometry ground radars use); keep terrain masking. **Acceptance:** a
low-altitude target at long range drops out and re-appears with altitude; flat-map
engagements change only where the horizon actually binds; golden re-pinned.

**Done:** the air sensor system applies `GroundSensorSystem.RadarHorizon` — the same
geometry, the same MSL-altitude convention, the same horizontal-distance semantics (X4:
compare against the X-Y range, not the 3-D slant) — as a gate beside the terrain march in
`SensorSystem.UpdateContacts` (kept separate: the horizon is the global curvature limit,
the ray-march is local obstruction). The gate sits on the shared LOS path, so every
line-of-sight sensor rides it — radar, visual, IR lock, IRST; at the IR/IRST ranges (a few
km) the horizon can never bind, but they are LOS sensors too, so they share the honest
gate. **Acceptance:** (1) the drop-out/re-appearance is pinned by three new sensor tests —
a 100 m/100 km low pair drops out (`A_Low_Target_Beyond_The_Radar_Horizon_Drops_Out`; it
*would* have been detected before H1: the clutter-shrunk ~115 km effective range exceeds
the 100 km slant), the same pair re-appears when the target climbs to 5 km (horizon 333
km), and an 8 km cruise pair at 100 km is unchanged (horizon 738 km — the gate binds only
where it binds); (2) flat-map engagements change only where the horizon binds — and in the
current canonical battles it never binds: the AI's 500 m minimum safe altitude keeps the
mutual horizon ≥ 184 km (4124·(√500+√500)), above every radar range in the fleet except
the Su-35 (200 km) and the Typhoon (185 km), and neither held a low-altitude geometry —
all four canonical scenarios run byte-identical pre/post (Skirmish/WWII confirmed by
stash-compare at HEAD; ModernBattle/ColdWar match the G3 chronicle's post-G3 numbers),
and the F22vSu35 found-set — the one matchup carrying a 200 km radar — is byte-identical
to G3's; (3) the golden is therefore *unchanged* — `3f7c2f1f…` stands, no re-pin needed;
the "golden re-pinned" acceptance criterion is met vacuously and honestly: nothing moved
to re-pin. The horizon is latent fidelity — a real mechanism, pinned by test, whose first
bite awaits a low-altitude roster/geometry. Scope note: the air→ground-emitter (SEAD) path
keeps its pre-H1 behavior — air-to-ground is outside H1's declared air-to-air scope (a low
jet vs a long-range ground radar has a ~92 km curvature band at 500 m; no current battle
reaches it — recorded as a candidate follow-up, not a gap in any measured battle).

### H2 — 3D weather volumes — L, high risk — ✅ DONE 2026-12-13 (`22621ba`)
**What:** cloud base/top cells with horizontal extent; ray-occlusion for visual/IR;
turbulence, wind shear, icing as flight-model effects. **Acceptance:** a jet in cloud loses
visual/IR acquisition; turbulence perturbs the flight path deterministically; weather
presets remain reproducible.

**Done:** `CloudCell` — a cylinder (center X/Y, radius, base, top) on `Weather.CloudCells`,
static scenario data, orthogonal to the scalar `CloudCover` (no built-in preset ships cells;
they are scenario data a battle opts into). `Weather.OpticallyBlocked(from, to)` — exact
segment-vs-cylinder geometry (the XY projection against the cell circle as a quadratic in
the segment parameter, intersected with the Z band), binary occlusion, endpoints inside
counting as blocked. The gate sits in `SensorSystem.UpdateContacts` beside the terrain march
(kept separate: the `FlatTerrain` fast-path must not skip clouds) and blanks the visual /
IR-lock / IRST branches only — radar is all-weather and passes through (its range already
rides `SensorFactor` statistically); a blocked pair yields no optical/IR contact, an existing
track coasting exactly as it does for terrain masking. **Turbulence:** intensity
`clamp(WindSpeed / 40, 0, 1)`; the `At(pos)` snapshot carries a deterministic gust vector —
each axis a sum of two sines with golden-ratio-scaled frequencies over (position, time), the
C7 scan-ripple trick, a pure function, no RNG — which `FlightModel` adds to the air-mass
drift beside the wind (wind shear already existed; the gust is its fluctuating companion).
**Icing:** `IcingFactor` (1 = none) from the local temperature (onset +5 °C, severe
−15 °C) and moisture (cloud + precipitation), scaling thrust — a minimal continuous model;
an accumulating ice state is a documented follow-up. **Acceptance:** (1) a jet in cloud loses
visual/IR acquisition — the `WeatherVolumeTests` sensor fixtures: a visual, an IR-lock and an
IRST fix each erased by a cell on the ray (the IR lock isolated in hazy air, where the visual
range has shrunk below the target), the radar contact holding through the same cell, source,
range and quality alike; (2) turbulence perturbs the flight path deterministically — the gust
wiring pinned at the model level (a 10 m/s gust over 10 s drifts a jet ≈ 100 m east), the
gust a pure function of (position, time), bounded by the wind-scaled amplitude, and storm
twin-runs identical while a stormy battle diverges from its clear twin; (3) weather presets
remain reproducible — fresh instances of the same preset sample identically, no hidden state
in the H2 mechanisms. **Golden preservation by construction:** every mechanism is inert under
clear weather (no cells — the occlusion predicate is a count check; zero wind — zero intensity,
zero gust, and the `At()` same-object fast path survives for calm air; warm and dry — the
icing factor exactly 1.0, and x · 1.0 is bit-for-bit x); all five canonical scenarios are
`Weather.Clear()`, so the golden `cb99fcb5…` holds without a re-pin and the 20-seed matrix
subset is green at its unchanged pins. The one deliberate pin change: the `WeatherFieldTests`
constant-field pin splits into the calm-field identity and the new gust-carrying snapshot
(a windy preset is no longer spatially constant — the gust varies by position). Scope note:
missile seekers in flight (track loss through a cell) stay **H3** — H2's scope is acquisition
+ the flight model. Tests: `WeatherVolumeTests` (16); Core 1036 → 1053; the Slow PR gate green
(Core leg 8 m 03 s).

### H3 — Seeker–weather coupling — M, medium risk — ✅ DONE 2026-12-13 (`8b37de9`)
**What:** IR/visual seeker acquisition **and** track loss in cloud/precip (today weather
scales acquisition range only). **Acceptance:** a shot through a cloud cell degrades
measurably; clear-weather baselines unchanged.

**Done:** the fourth seeker gate in `MissileGuidance.StepMissiles`, beside `seekerLive`
(SARH illumination) and `inGimbal` (the F1 cone): when the missile→target ray pierces a
cloud cell — or ends inside one — H2's `OpticallyBlocked` predicate (unchanged: binary,
exact segment-vs-cylinder), the seeker folds no measurement and steers nothing, and the
missile falls through to the guidance fallbacks it already has — an IR missile (no
datalink, no pitbull) coasts straight on its last velocity, exactly as a gimbal break or
a lost illumination does. The seeker re-acquires when the ray clears through the existing
stale-track window (> 1 s stale ⇒ fresh track, the L15 reset) — one policy source, the B1
lesson; no new missile state, no new events. **IR seekers only** (`!IsRadarGuided`
mirrors H2's optical/IR split): SARH/ARH/SAM/ARM are radio — all-weather, and the check
short-circuits before the cell geometry, so a radar-guided missile never pays for the
cells. There is no visual missile seeker in the sim (visual = the pilot's eye — H2
covered its acquisition side). **Precipitation stays statistical** (the `MissileFactor`
term on the terminal Pk + the no-escape range): the acceptance is cell-based, and a new
in-flight precip term would double-count. **Golden preserved by construction:** no
canonical scenario ships cloud cells, the gate short-circuits on the empty-cell count
check, and every canonical battle is clear — H2's inertness contract extended to the
weapon; `cb99fcb5…` holds and the matrix pins are unmoved. **Acceptance:** (1) a shot
through a cloud cell degrades measurably — the `SeekerWeatherTests` crossing fixture
(F-16 north, MiG-29 crossing east, both pinned, the single scripted shot): the clear AIM-9X
fuzes inside the 18 m gate (14 m) while the same shot through a full-coverage cloud bank
does not fuze and never gets within a kilometre of the target — measured flight-min
1 775 m (F0's `Endgame.MinDistance`, the honest signal for a shot that never fuzes); the
mid-course band fixture pins the track-loss mechanism itself (fresh → stale past the 1 s
gap → fresh again, sustained — the L15 re-acquire); (2) clear-weather baselines unchanged
— the clear fixture fuzes exactly as the pre-H3 flyout does, the radar twin (AIM-120D
through the identical cell) fuzes inside the gate (radar passes), and the blocked fixture
is deterministic (twin runs identical — the gate consumes no RNG). Scope notes: the
launch-gate no-escape prediction keeps its statistical weather term (a geometric
"will the seeker survive the cloud" prediction at launch time is a documented follow-up);
the decoy re-acquire path is not separately gated (the gimbal doesn't gate it either —
after a re-lock the Seek branch's gate applies on the next tick). Tests:
`SeekerWeatherTests` (5); Core 1053 → 1058.

---

## Track I — damage & combined arms (behavior-changing)

### I1 — Subsystem damage — L, high risk — ✅ DONE 2026-12-12 (`2a496f1`)
**What:** engine, radar, flight controls, and pilot as damageable subsystems; hits roll
against a location model; subsystem loss maps to mission effects (radar kill → no shots;
engine loss → RTB/eject; pilot injury → G/SA penalty). **Acceptance:** mission kills occur
and are measurable; the gun/IR Pk anchors shift only where the model says they should; the
event log names the subsystem.

**Done:** `AircraftSubsystems` on `Aircraft` (engine / radar / controls / pilot, each
0..1, zeroed with the airframe in `FlightModel.Destroy`); `Lethality.RollLocation` — one
RNG draw per damaging hit, weighted by `Tuning.Subsystems` (engine 0.30, radar 0.20,
controls 0.25, pilot 0.25) — the struck subsystem takes the damage **on top of** the
structural channel (kill/abort semantics preserved); the mission effects: engine loss →
thrust factor 0 + the glide-home decision (base within `GlideRatio` 10 × AGL, else eject
+ an `Ejected` event); radar loss → `RadarServiceable` false (dark immediately — the
SARH illumination coupling reads it) + radar-guided shots refused at both gates +
`EffectiveRadarFactor` on the sensor ranges; controls/pilot loss → crash; pilot injury →
the G-LOC/SA/recovery ramps. Partial damage is a ramp (a wounded engine makes its share
of thrust; the fuel burn rides the live thrust). The events name the subsystem:
`Damage`/`Ejected` (new `SimEventType`s; the Terminal summary gains an `Ejected`
counter; TacView serializes events as `Message` lines, so the recorders flow through
unchanged). **Acceptance met:** the mission kills occur and are measurable (crashes
0/2 → 6/8 on the F-16 leg, 0/0 → 12/9 on the F-22 leg), the event log names the subsystem
(`Damage Su-35S 1 lost engine power` in the canonical ModernBattle), and the gun/IR Pk
anchors shift only where the model says they should (the WWII leg's systematic attrition
split — crashes 346/130 → 320/115, landings 98/233 → 117/268: the fuel burn rides the
live thrust, so a gun-wounded engine sips less). A documented design characteristic
(not fixed): every damaging hit damages `Integrity` by the full amount while only one
subsystem takes damage — subsystem health ≥ Integrity always, so full subsystem loss
essentially never occurs on a surviving jet; **partial** subsystem damage is the common
mission effect, and the full-loss branches are exercised deterministically by
`SubsystemDamageTests` (18 tests + the `TuningRegistryTests` pin; Core 987 → 1006).
Behavior-changing: the golden re-pinned (`32977596…` → `cb99fcb5…`), the seventeenth band
re-derivation + both cadences' pins re-derived from measurement (the epoch's one genuine
guard failure: the R-27 dead at both cadences — 785 shots, 0 damaging hits, its one F5
damaging hit not surviving the I1 RNG reshuffle), the Fox-2 canary re-pinned (seed 6 →
18 — seed 6's reshuffle loses its SARH window with zero damage events; the mechanism is
healthy, 20/24 seeds still pin the progression). Per-airframe subsystem vulnerability is
a documented follow-up (a data unit). Details: the CHANGELOG entry + the
validation-history chronicle.

### I2 — Armed, damageable ships — M, medium risk — ✅ DONE 2026-12-13 (`6ad85c3`)
**What:** ship integrity/damage, point-defence and anti-ship weapons, and the naval-strike
half of C4. **Acceptance:** an anti-ship strike can sink a ship; the C4 naval leg becomes a
measurable canonical engagement (or a documented second leg); the maritime maps matter.

**Done:** ships are damageable and armed. The structural channel: `Integrity` with the
ground-unit wound semantics — a hit inside the warhead's lethal radius sinks outright (the
anti-ship effect the warhead class implies), outside it a 0.5–0.9 wound — and the `Sunk`
event names the ship and its killer. The area defence: an armed ship runs the SAM-site
pattern on a hull (its own radar feeds its own contacts; the launch gate reads the radar
estimate, not truth), while an unarmed or sunken ship stays dark and silent — no radar, no
launches, no RNG draws (the dark-ship invariants are the test-level proof the golden is
unchanged: `cb99fcb5…` holds; ModernBattle fields no ships). Detection: the aircraft's own
radar sees the hull as a separate `SeaContacts` picture (ships never feed the air-to-air
logic or the data link; the clutter-scaled RCS folds into the range's ¼-power scaling,
`Tuning.Naval.SurfaceRcsFactor` 0.02; pure geometry, no noise draw). Blue's weapon: the
AGM-84D (the 30th catalog entry) — Fox 3 fire-and-forget, sea-skimming strike gate
(`SeaSkimLaunchFloor` 300 m, `StrikeCeiling` 9 000 m), 2× per strike jet; the fuze-vs-terrain
ordering is fixed ship-scoped only (an AShM reaching the waterline inside its own armed fuze
radius resolves as a hit, not a terrain impact), which keeps the four air legs byte-identical.
The C4 naval half is the **fifth canonical engagement**: `Fa18FvSurfaceGroup` — an 8× F/A-18F
strike package (one-sided) vs three armed Red ships (frigate/corvette/destroyer, 8/4/8 SAMs)
on the english-channel map. **Acceptance met:** an anti-ship strike sinks a ship (100/100
battles, exactly one sink each — the salvo economics: the whole 16-round package commits on
the nearest hull, the rest overkills the wreck); the naval leg is measurable (bands + pins at
both cadences, re-derived from measurement — never hand-edited); the maritime maps matter
(english-channel hosts the leg). **Not an eighteenth re-derivation:** the golden is unchanged
and the four existing legs are byte-identical — the naval bands are the fifth leg's bands from
its own first 100-seed measurement, the same ±20% rule. The SAM Vietnam anchor `[0.009, 0.057]`
is re-enabled by this leg (the C4 SEAD leg's stand-off suppression left it dormant) and closes
at 0.0545; the AGM-84D is banded, not anchored — the Falklands 1982 Exocet record (5 fired / 3
hits / 2 sunk) is an n=5 hit record with ambiguous quantity mapping, so the C5 dropped-SAM-band
precedent governs. Tests: `NavalStrikeTests` (8 unit tests + the `NavalBattleCanary`),
`WeaponsLethalityTests` +4, `CanonicalEngagementTests` +2, the `TuningRegistryTests` naval pin;
Core 1006 → 1021. Details: the CHANGELOG entry + the validation-history chronicle.

### I3 — IFF / ROE / civilian traffic — M–L, high risk — ✅ DONE 2026-12-13 (`b9df731`)
**What:** an IFF state per entity, ROE gates on weapons release, neutral/civilian traffic,
and a blue-on-blue event. **Acceptance:** a scenario can produce a fratricide event; ROE
violations are logged; existing engagements are unchanged (all-friendly IFF).

**Done:** landed (`b9df731`). The IFF model is **opt-in** (`Scenario.Iff`, default off), so
the golden (`cb99fcb5…`) holds **by construction, not by audit** — every existing scenario
keeps the enemies-only detection invariant and the bare faction gates. The model:
`Classification` (Military / Civilian) + `Aircraft.IffOn` (runtime transponder) +
`AircraftModel.HasIff` (equipment); `Identification` (Hostile / Friendly / Unknown / Neutral)
stamped at detection by the pure, RNG-free, sensor-source-independent `SensorSystem.Identify`
and riding the track (a coasted contact keeps it) + the data link; per-squadron `Roe`
(HostilesOnly / WeaponsFree) with `RoeRules.Permits` the single release predicate the pilot's
targeting gates *and* the weapons gates both read (Hostile always engaged, Friendly always
held, Unknown / Neutral only under WeaponsFree — decision and gate can never diverge);
`CivilianSpec` traffic (no pilot, no weapons, Neutral). Events: `RoeViolation` (a release at a
non-hostile, missile + gun gates) + `Fratricide` (a same-coalition hit, missile fuze + gun
rounds), appended after `Sunk` — golden-safe (the fingerprint hashes ordinals; IFF-off raises
neither). The gates branch on `IffEnabled` (the A2A missile gate, the gun gate, the pilot's
`AcquireTarget` / `MayEngage`, order adoption); bombs / ARM / AShM (ground / sea targets) are
untouched. **Acceptance met:** a WeaponsFree squadron engaging an IFF-silent friendly produces
a fratricide — the `IffRoeTests` fixture flies a pinned straight-line tail-chase (inside the
launch gate's ~1.5 km no-escape envelope against a fleeing target) and takes the shot through
the live fire gate on the sensor-stamped identification; seed 1003 is measured to hit. ROE
violations are logged at the missile and gun gates. Existing engagements are unchanged (IFF off
— the golden holds, the four canonical legs byte-identical). Tests: `IffRoeTests` (15 — the
release-predicate truth table, the detection stamping, the enemies-only invariant, the ROE
gates, the fratricide fixture); Core 1021 → 1036. Details: the CHANGELOG entry + the
validation-history chronicle.

---

## Track J — structure & operations (behavior-preserving; golden unchanged)

### J1 — Split `WeaponsSystem.cs` — L, medium risk — ✅ DONE 2026-12-12 (`35748f5`)
**Why:** 1 454 lines mixing missiles, bullets, bombs, ARMs, terminal Pk, and damage.
**What:** the B2/PilotRadio pattern — collaborators for missile employment, guns, bombs,
ARM/SEAD, and lethality/damage, with the existing public surface preserved. **Acceptance:**
golden byte-identical; each collaborator individually testable; `WeaponsSystemTests`
(1 959 lines) split to match. **Do before Track F** so the endgame changes land in smaller
files.

**Done:** four behavior-preserving commits (`5927c6c`, `19bb486`, `08a7852`, `35748f5`).
`WeaponsSystem` is a 128-line coordinator (injected collaborators + the unchanged public
surface + `LauncherName`); the collaborators are `Lethality`, `ShotRecorder`,
`MissileTargets`, `WeaponsGeometry`, `Guns`, `Bombs`, `AntiRadiation`, `MissileEmployment`,
`MissileGuidance`. The test file became five classes, one per collaborator (62 tests, no
assertion moved). Golden byte-identical, fast suite 1,149/0, build warning-free. See the
CHANGELOG.

### J2 — Split `MissileKinematics.cs` — M, low risk — ✅ DONE 2026-12-12 (`c03faa3`)
**What:** separate the gate, the flyout, and the aero/drag helpers; keep the shared
defender policy as the single source (B1's invariant). **Acceptance:** golden byte-identical;
the gate-vs-live cross-check PIN lines unchanged.

**Done:** three commits (`d6b3e09`, `c705241`, `c03faa3`). `MissileKinematics` is an
82-line facade; `MissileAero` (the pure energy/drag model), `MissileEnvelope` (the gate and
its memo) and `MissileIntercept` (the two-body check) hold the code. The gate classes now
share `WeaponsGeometry.PointToSegment`/`AngleBetween`; the defender policy is still
`AI/DefenderProfile`. Tests: `MissileAeroTests` (41) + `MissileEnvelopeTests` (16) from the
old 57. Golden and the cross-check's PIN lines unchanged.

### J3 — `docs/status.md`: the current-state one-pager — S, no risk — ✅ DONE 2026-12-10
**Why:** the chronology is the primary source today. **What:** a living summary — current
model (guidance, Pk, sensing, weather, damage), current anchors and known gaps, current
tuning knobs (`Tuning.cs`), and the open decisions. Link it from the README and AGENTS.md.
**Acceptance:** a newcomer can answer "what is the missile model now?" in one page; it is
updated by the definition of done.

**Done:** `docs/status.md` lands with the model / validation-posture / tuning-knobs / open-
decisions sections and the DoD update rule; linked from the README (first in the doc
index) and AGENTS.md. See the CHANGELOG.

### J4 — CI: Windows golden leg + the Playwright job — M, medium risk — ✅ DONE 2026-12-12 (`dbaf533`)
**What:** add the Windows runner (matrix) for the golden check, and E5's browser job as an
opt-in workflow. **Acceptance:** both legs green; the fast job stays under ~3 min.
**Deps:** E3 (host with matrix support), decision 3.

**Done:** two legs. The Windows golden check is a `golden-windows` job in `ci.yml` (the
platform that produced the golden still produces it; the matrix is split across workflow
jobs — only the golden runs on Windows). It runs on **both hosts**: the origin got its own
Windows runner (`windows-latest` label), and the first real Windows run went green in 49 s
(`2fba61f`) — after two runner-proved fixes (the runner user cannot write to
`C:\Program Files\dotnet`, and `dotnet-root` is not a setup-dotnet input; `DOTNET_INSTALL_DIR`
is the knob that works) — and now uses the runner's **pre-installed** .NET 10 SDK, pinned by
a job-local `global.json` (`e3b9a03`; the pin keeps the CLI off the origin's preview 11.x,
which `AnalysisLevel=latest` + `TreatWarningsAsErrors` could fail on); 49 s → 20 s.
E5's browser job is a separate `browser.yml` workflow, mirror-only
(the Chromium deps are a Linux concern): it publishes the same bundle E2 deploys, serves it
with a MIME-correct static host (`tests/browser/serve.mjs`), and boots it in headless
Chromium — the HUD clock advances, the map/squadron panels render, and the console stays
clean; failure artifacts upload on red. Measured: the browser test passes on the published
bundle (3.0 s) and fails on a deliberately broken copy (runtime wasm removed — the app never
boots); the golden facts 2/2; the fast job stays ~1 min (untouched). See the CHANGELOG.

### J5 — Suite runtime: PR subset + nightly full — S–M, low risk — ✅ DONE 2026-12-12 (`69401bd`)
**What:** per-PR runs a fixed 20-seed subset per engagement (deterministic, same ratio
signal) + the fast suite and all canaries; the full 100-seed matrix and mutation checks run
nightly and before a release. **Acceptance:** PR gate < ~10 min; nightly catches a
deliberately broken model. **Deps:** decision 1 (epoch cadence).

**Done:** `MatrixPins` (the pinned failing sets per cadence — 20 and 100 seeds) +
`AIRCOMBAT_MATRIX_SEEDS` (default 100) let the same `OutcomeDistributionTests` serve both
jobs; the mutation checks are `Category=Nightly` and keep the 100-seed baseline. CI is
`fast` + `canaries` (the Slow canaries and the 20-seed subset, measured 1m 02s locally)
on every push/PR, and `full` (the 100-seed matrix + mutation checks) nightly at 03:17 UTC
and on `workflow_dispatch` — the epoch boundary's close-out run; `release.yml` runs the
full suite before packaging. The 20-seed set is the coarser instrument (its F-16vMig29 and
F22vSu35 guards pin 20-battle sampling trips that the 100-seed baseline does not), which is
why the nightly baseline stays the merge authority. Both sets are measured, never edited;
the 100-seed sets are unchanged. See the CHANGELOG.

---

## Track K — features (post-fidelity; separate plans where noted)

| Unit | Feature | Size | Note |
|---|---|---|---|
| K1 | AWACS + tanker entities + aerial refueling | L | ✅ DONE 2026-12-13 (`c60f30e`) — role-tagged `Aircraft` (decision 7), no new entity kind; `Refueling.Step` tick 7b + the pilot diversion; golden preserved by construction. |
| K2 | Scenario editor in the web UI | M | ✅ DONE 2026-12-13 (`1e8c20e`) — drag units, loadouts/waypoints, export the same `Scenario` JSON; `ScenarioLoader` in Core (parse/resolve/write split), round-trip → the same `BattleFingerprint`; web-only, golden safe by construction. |
| K3 | Campaign/attrition persistence | M | ✅ DONE 2026-12-13 (`3643106`) — hard attrition: squadron state, losses, fuel across missions; `Campaign` + `CampaignLoader` + `CampaignRunner` in Core (the campaign file is decision 8's shareable artifact); golden safe by construction. |
| K4 | After-action review timeline | M | ✅ DONE 2026-12-13 (`a27f633`) — the AAR report in Core (a pure observer over the event stream + shot records; the stats layer reuses `EngagementOutcome`), the review panel in the web viewer (result, losses, weapons table, kill timeline, filtered event stream); view-only, golden safe by construction. |
| K5 | Multiplayer lockstep | XL | Already scoped in `frontend-shared-core.md`; after K3 (decision 8). |
| K6 | 3D cockpit (Windows/MonoGame, then iOS) | XL | Not this plan — `windows-cockpit-takeover.md` / `ios-cockpit-takeover.md`. |

---

## Non-goals

- No engine/physics rewrite beyond what a unit names — the energy-model flight core stays;
  G3 makes mass a state, it does not rebuild the model.
- No new eras or content verticals: the 34-aircraft / 29-missile baseline is *calibrated*
  (G1–G2), not extended. New content is `adding-content.md` territory, not this plan.
- No networking in Core (multiplayer is K5, frontend-scoped); no GUI in the terminal
  (K2's editor is web-scoped).
- No anchor edits outside F5 (the standing rule); no `pk` data edits, ever.
- K5/K6 are out of scope here — they have their own plans
  (`frontend-shared-core.md`, `windows-cockpit-takeover.md`).

## Risks

- **Re-anchor controversy (F5).** Moving a published floor is exactly the move the repo's
  culture forbids without ceremony. Mitigation: decision 2's two-outcome exit, a cited
  source per moved anchor, and the physics argument written into `validation.md` *before*
  the pin changes.
- **Golden churn across epochs.** Every epoch boundary re-pins once; mid-epoch commits keep
  the fast suite green, so churn is bounded to epoch edges, not per commit.
- **G1 sourcing dead-ends.** Public aspect-RCS numbers for some airframes (especially
  Soviet-era) are estimates at best. The `generic: true` + written rationale is the
  documented outcome, not a failure — a sourced-looking number is worse than an honest
  placeholder.
- **Epoch scope creep.** A unit's measurement can invalidate an earlier unit's assumption
  (F0's report is the check). Mitigation: the epoch boundary is a merge block, and any
  invalidated assumption re-opens the unit that made it.
- **Solo-bus risk.** ~~One author, one host until E3 lands.~~ Mitigated: E3 landed
  2026-12-11 — the GitHub mirror carries the full history; restore procedure in
  `docs/restore.md`.

## Decision points (resolve before the unit that needs them)

1. **Matrix cadence: per commit or per epoch?** *Recommend per epoch* (golden per commit,
   bands + pins at the epoch boundary, snapshot in validation-history). Per commit is the
   current convention but makes F/G/H unaffordable. Affects F, G, H, I, J5.
2. **F5 re-anchor policy.** *Recommend a two-outcome exit:* meet the floor, or replace it
   with a sourced range + a written physics argument (never a silent edit). Affects F.
   **Resolved 2026-12-12 (decision 2, approved): known-gap canaries — all nine.** Both
   AIM-120D anchors closed by meeting the floor at the Phase 5 epoch; the nine remaining
   gaps stay at their published floors as dated, sourced known-gap canaries (re-anchoring
   them would bless the honest energy/semantics gap — "no anchor edit that merely blesses
   a failure"), recorded per-anchor in `validation.md` with physics arguments +
   loss-class breakdowns. Landed in F5 (`a23589f`).
3. **CI platform for the browser/Windows legs.** *Recommend GitHub Actions on the mirror*
   (Pages + matrix support are exactly what E2/E5/J4 need); stays Linux-only if the mirror
   is not GitHub. Affects E3, E5, J4. **Unblocked 2026-12-11** — the mirror *is* GitHub
   (decision 5), so the recommendation stands; decide at E5/J4. **Adopted 2026-12-12;
   landed in J4** (`dbaf533`, `5673a60`, `2fba61f`) — the Windows golden leg runs on both
   hosts (the origin got its own Windows runner); the browser smoke stays mirror-only.
4. **Release form.** *Recommend both*: self-contained binaries for players, a `dotnet tool`
   for developers. Affects E1. **Adopted 2026-12-10 (both forms); landed in E1.**
5. **Mirror destination.** *Recommend GitHub* (community + Pages + Actions); Codeberg is the
   fallback; a backup-only remote is the minimum. Affects E2, E3, J4. **Adopted 2026-12-11
   (GitHub); landed in E3** (`0f4d7a4`).
6. **Ships.** *Recommend arm and damage them* — it is the only way "combined arms" is true.
   Affects I2. **Resolved 2026-12-13 (decision 6, approved): arm and damage them.** Ships
   carry structural integrity (the ground-unit wound semantics — inside the lethal radius
   sinks, outside it wounds) + area-defence SAMs (the SAM-site pattern on a hull); aircraft
   radar sees the hull as a `SeaContacts` picture; the AGM-84D (Fox 3, sea-skimming, the 30th
   catalog entry) sinks them. The C4 naval half lands as the fifth canonical engagement
   (`Fa18FvSurfaceGroup`, english-channel). Landed in I2 (`6ad85c3`).
7. **AWACS/tanker modeling.** *Recommend a role-tagged `Aircraft` first* (data-driven, no
   new entity kind), then split only if the model demands it. Affects K1.
   **Resolved 2026-12-13 (decision 7, approved): a role-tagged `Aircraft` — no split
   needed.** `AirframeRole` (Fighter / Aew / Tanker, the loader's optional `"role"`
   field, Fighter the default) gates what the airframe does, not what it is: the data
   link is already faction-wide, so an AWACS is just a big radar + the link, and a
   tanker is a fuel state machine + a racetrack. Landed in K1 (`c60f30e`).
8. **Multiplayer timing.** *Recommend after K3* (a campaign is the thing worth sharing).
   Affects K5. **K3 ✅ (`3643106`) delivered the shareable campaign file** (the
   `CampaignLoader` JSON round-trip + the deterministic runner); K5 itself stays open.
 9. **Seeker-lock model — lever 3's refined form (beam authority).** *Recommend: split the
    two channels before touching any constant, and do not "raise the floor".* N5's diagnosis
    (2026-12-18, the BVR warning-window trace) separated what the model conflates: the ~3 g
    beam figure is **guidance** starvation, not airframe authority. The airframe channel is
    already honest and aspect-independent — the catalog's `maxTurnG` (AIM-9B 11 g … R-27 25 /
    R-77 35 / AIM-120D 40 / Meteor 40 / AIM-9X 50 / IRIS-T + PL-10 60 g), `MissileAero.AeroG`'s
    dynamic-pressure scaling (low q̄ at boost → the design max in the terminal), and
    `MissileGuidance.Steer`'s `min(MaxTurnG, AeroG)` cap with no aspect term. The ~3 g comes
    from `GuidanceLaw`'s `BeamAuthorityFloor` (5% of the missile's speed) starving the PN gain
    `N·V_c·λ̇` on a held perfect notch — a stand-in for the real notch mechanism, which is
    **seeker lock loss** (radar Doppler notch: the target's radial velocity falls below the
    seeker's gate threshold, the track drops), not "the airframe can't pull g" — and it
    applies the same floor to every seeker, flattening the radar-vs-IR difference (the notch
    is a radar-seeker phenomenon; IR is notch-resistant). The refined lever 3: keep the
    airframe cap as-is; replace the uniform floor with a **lock-efficiency model** — lock as a
    function of geometry (radial velocity vs. a notch threshold) and seeker type (radar: hard
    notch; IR: gentle beam degradation) — with the effective PN gain = N × lock efficiency.
    The outcome then falls out physically: a perfect notch → lock loss → the command starves →
    miss (right outcome, right mechanism); a scattered notch (N5's ±15° reference error ≈
    250 m/s residual closing) → lock holds → PN works → hit. Raising the floor instead would
    make perfect notches stop working — contradicting reality and unanchoring T4.3(d)'s
    evasion mechanism. Cost: new constants, per-seeker-type behavior, the full matrix re-pin —
    and the current lumping produces anchored, validated outcomes (N5 measured the 20-seed
    aggregate as reshuffle-dominated), so this waits for a decision, not an impulse; it is
    F2's abort clause's "future gate-fidelity unit" sibling. Affects: any future
    guidance-fidelity unit. **Resolved 2026-12-19 (decision 9, approved): land the
    lock-efficiency model.** `SeekerLock.Efficiency` ramps the lock on |range rate| vs
    `Tuning.Guidance.NotchClosing` (120 m/s — the `RadarPhysics.NotchWidth` precedent's
    absolute-m/s band, widened for the missile's terminal seeker): radar collapses to 0
    at the beam (the Doppler gate loses the target — a held perfect notch defeats the
    missile, the PN residual *and* the F2 lead bias starving together, effectively
    N × lockEff), IR floors at `IrLockFloor` (0.85 — no Doppler gate, notch-resistant;
    the T4.3(d) anchor holds). Read on the true geometry at the terminal-seeker step
    (the F1 gimbal's capability-limit basis); midcourse datalink + pitbull pass full
    lock; the launch gate untouched (T4.3(a)'s boundary). No RNG — pure arithmetic,
    every move the changed fly-outs. The outcome falls out physically, as recommended:
    N5's scatter notches (≈250 m/s residual closing) sit over the scale and hold lock,
    converting as before; only the perfectly-notched tail starves (the golden moves
    `d842147a…` → `b6824b9b…`; the cross-check's six AIM-120D rows byte-identical,
    the three AIM-9X rows drifting slightly, no outcome flips, agreement 8/12; the
    20-seed aggregate reshuffle-dominated, as N5's was — the nightly 100-seed
    baseline re-confirms at the epoch boundary). Landed in lever 3 (CHANGELOG entry
    follows).
  10. **BVR launch profile: motor/energy unit, salvo doctrine, or loft consistency?**
     *Recommend: motor/energy first, salvo doctrine second, loft-consistency third;
     never widen the gate.* The user's observation (2026-12-20: the modern jets go into
     the merge without firing BVR missiles — it seems like they wait until WVR) is
     measured, real, and systematic
     (docs/bvr-launch-profile-analysis.md — a fresh 3-seed `ModernBattle` probe + the
     no-escape envelope probe, re-measured under the current model): the two-body
     no-escape envelope collapses to **13–22 km head-on, 8–19 km fleeing, and under 1 km
     on a pure beam** against the 60–100 km design launch range, so the gate physically
     refuses BVR shots against a maneuvering defender; `AlreadyEngaged` (the networked
     deconfliction — one missile per target at a time, `PilotWeaponEmployment.cs:429`)
     is the largest refusal (the seeds 1–2 `NotCarried` counts are a late-battle
     spent-rack artifact), suppressing salvos for the missile's whole 30–60 s flight;
     the measured launch medians are 5–15 km (AIM-120D 5.5–15.0, R-77 9.8–15.5, R-33
     7.4–22.0, IR 1.7–4.0 km; the ≤37 km tail is the clean head-ons). This re-confirms
     F1's verdict — *"physics and doctrine, not a gate fault"* (2026-12-15) — under the
     current model. Three candidate units, none a gate widening (the standing rule: the
     gate's coarse scan + early exit "can only shrink the no-escape range, never grow
     it"; widening wastes missiles, not adds kills):
     (a) **Missile motor/energy unit — the real lever.** Close the expired-short
     residual: **31–99% of gate-blessed shots expire short** (the gate/flyout agreement,
     validation.md; the expired shots' median closest approach 293–977 m) — the same
     residual behind the nine known-gap canaries (decision 2) that status.md names as
     "the candidate follow-up that would close the IR/SARH residuals". Once the flyout
     reaches a maneuvering target, the no-escape gate opens honestly and BVR shots
     convert — the gate's conservatism becomes justified rather than crippling. Moves
     every radar missile; re-pins the golden + the matrix; the known-gap set is the
     evidence the chain moves (the F-22 AIM-9X chronicle — closed at P5, re-opened by
     the flight-behavior arc — is the precedent).
     (b) **Salvo doctrine — the volume multiplier.** Relax `AlreadyEngaged` for
     fire-and-forget ARH so a flight can salvo 2–4 rounds per target (real BVR practice;
     today one jet fires and the datalinked flight is locked out of that target until
     the missile resolves). A `Pilot` employment-policy change, not a model change; it
     raises BVR shot volume immediately, but until (a) lands the extra shots would
     mostly expire short — so it sequences **after** (a), not instead of it.
     (c) **Gate/flyout loft consistency — the narrow reach extension.** The flyout
     lofts (T2.1c: climbs at `LoftAngle` through the burn, coasts in thin air, then
     dives onto the target) but the no-escape envelope does not model the climb — and
     it refuses everything below the 37.5 km loft threshold, so the loft can never
     fire in a gated battle (gate and flyout disagree about loft; the gate wins by
     refusing). Measured — force-launch probe, analysis §8: a lofted AIM-120D
     out-ranges a direct one against a *non-maneuvering* target (reaches at 60–75 km
     where direct misses by 30–60 m), but against a 4 g breaker both expire short —
     the energy budget binds, not the trajectory. So (c) is orthogonal to (a): it
     opens the surprise window — shooting a defender that has not yet reacted — and
     is not a substitute for the energy fix; it sequences **last**. Nor is it a gate
     widening in the standing-rule sense: the envelope *under*-predicts a reach the
     flyout genuinely has, so the fix is to make the two-body check model what the
     missile actually does. (The probe also suggests the 0.25 × MaxRange loft
     threshold sits below where loft pays — forced below ~50 km it overshoots and
     crashes.)
     **Landed 2026-12-20 (decision 10 (c), Option A — the consistency fix, not the reach
     extension).** The gate's two-body check now models the loft climb the fly-out flies —
     the launch decision's own 0.25 × MaxRange predicate + the live guidance block's
     `LoftAngle` climb override — so the gate and the fly-out agree on the profile and the
     loft-and-miss false positive retires. The A/B probe through the real memoized gate
     refutes the reach premise this option was scoped on: the loft-aware envelope is
     neutral against the evading geometries (head-on 22.3 = 22.3 km, tail-chase 18.9 =
     18.9, crossing 0.7 = 0.7) and shorter against a near-stationary one (88.9 → 70.7,
     -18.2 km) — the gate's representative defender evades, where §8's 60–75 km reach gain
     exists only against a never-reacting target. So the "surprise window" does not
     materialize as an envelope extension in a gated battle; the landing is the
     consistency fix + the false-positive retirement, and the defender model stays
     conservative (evasion from a fixed reaction time). The memo key now mixes `LoftAngle`
     + `MaxRange` (the T4.1(f) stale-entry rule). Golden unchanged; the subset pins
     re-derive from the 20-seed found set (the nightly 100-seed pins wait for the epoch
     boundary). **Follow-up (not this landing): detection-gated defender evasion** — a
     target at BVR range should not evade until it detects the missile going active (N5
     already re-timed the live pilot's cue to the seeker turn-on; the gate's
     *representative* defender still evades from a fixed reaction time, which keeps the
     envelope conservative). A measurement probe should precede any model change: how
     often does the representative defender's early evasion bind, and what does gating it
     on detection do to the envelope + the BVR shot volume?
     The <1 km pure-beam envelope is worth a second look after (a), but it is
     conservative by design and is not a reason to widen the gate now. Affects: the
     missile energy model (a) + the pilot's employment policy (b) — both still open, and
     either moves the golden; the envelope's loft accounting (c) landed 2026-12-20 without
     moving it. Opened 2026-12-20 with the launch-profile measurement
     (docs/bvr-launch-profile-analysis.md); the loft follow-up measured the same day (§8)
     and landed the same day (decision 10 (c)); nothing blocks the live plan; (a) + (b)
     remain candidate units for the next epoch.
  11. **IIR/IRCCM flare discrimination — the imaging-IR seduction gap (scoped +
      measured 2026-12-20; deferred behind 10 (a)).** *Recommend: land after the
      motor/energy unit — the two are complements, not substitutes.* F4's countermeasure
      discrimination keys on `IsRadarGuided` alone (`ElectronicWarfareSuite.DecoyProbability`):
      every IR seeker — the AIM-9X's imaging-IR (IIR/IRCCM) seeker included — shares one
      flare-seduction physics, while the radar side already discriminates (the ARH's chaff
      ×0.25). Measured (the IIR scope probe — a dose-response factor on the five FPA
      seekers' seduction, the legacy IR the control; the probe loop ≡ `ValidationMatrix.Run`,
      its 20-seed found set matching the `MatrixPins` PrSubset pins bit-for-bit; factor 1.0
      bit-identical to baseline; the full record in validation.md): the harm is **re-lock
      energy cost, not missile loss** — 93–95% of AIM-9X decoys re-acquire after the 2 s
      `reacquireDelay`, each a 2 s straight coast on a boost-only motor that bleeds the
      terminal budget and feeds the expired-short class (AIM-9X's largest loss class).
      Seduction scaled 1.0 → 0.0: the F-16 leg's AIM-9X Pk 0.016 → 0.074 monotonic (20
      seeds); at 100 seeds 0.017 → 0.049 (+19 kills, the kill ratio 3.25 → 4.76); the
      F-22 leg flat (its IR residual isn't decoy-driven); pooled +52%. **The verdict,
      honestly: a fidelity fix + partial closure, not an anchor closure** — at factor 0 the
      AIM-9X is still 0.074 < 0.1: the expired-short budget (10 (a)) is the anchor-closer,
      so this unit sequences *after* (a) and re-pins on top of it. The landing schema, if
      green-lit: an `imagingIR` bool on `MissileType` + the loader (default false — every
      unflagged type byte-identical), `Tuning.Countermeasures.IirFlareDiscrimination` (0.3
      tested — the seduction factor the probe ran) applied to the flagged types' flare
      branch, `"imagingIR": true` on the five FPA seekers (aim9x, asraam, iris-t, mica-ir,
      pl10; the legacy aim9b/ir/r3/r35/r73 stay false), the `TuningRegistryTests` pin + an
      EW-suite unit test, and the full matrix/golden/subset re-derivation (the imaging-IR
      decoy rolls change — the golden + both cadences re-pin). **The side-finding — a
      separate data-level decision, not folded into this unit**: the R-73's JSON omits
      `reacquireDelay` — the loader default 0 = "cannot re-acquire", so every successful
      R-73 decoy is permanent (the probe: 100% stuck, F-16 leg; 99.3%, F-22 leg — the
      AIM-9B/R-3 carry the same explicit 0, ASRAAM the same implicit one). Whether the
      R-73 should re-acquire (and after what delay) is a data question to decide on its own
      evidence, not a model change. Affects: the EW suite's IR branch + five missile JSONs
      + the tuning registry; nothing else. Opened 2026-12-20 (the scoping probe, the same
      day as decision 10's loft follow-up); deferred behind 10 (a); nothing blocks the live
      plan.

## Recommended execution order

**Phase 0 — credibility (week 1):** J3 status page ✅ → E4 versioning ✅ → E1 binaries
✅ → E3 mirror ✅ (decision 5: GitHub) → E2 hosted viewer ✅. The order is not cosmetic:
E1's acceptance needs E4's `--version`, and E2 needs E3's host — both now in place.
**Phase 1 — the WeaponsSystem split (weeks 2–4):** J1 ✅ `35748f5` — it was an L and
owned its phase (four careful commits, like B2). Next: Phase 2.
**Phase 2 — operations (weeks 4–5):** J2 `MissileKinematics` split ✅ `c03faa3` → J5 PR
subset + nightly full ✅ `69401bd` → J4 Windows golden leg + Playwright ✅ `dbaf533` → G5
data-completeness tests ✅ `a2d0c76`. **Phase 2 is complete.**
**Phase 3 — data first (weeks 5–7):** G1 aspect RCS ✅ `23e8678` → G2 IRST ✅ (verification;
the data was already complete) → G4 EM validation ✅ `e60230d` (test-only; physics-anchored
envelope, the exception list empty). **Phase 3 is complete.**
**Phase 4 — the flight model (weeks 7–9):** G3 mass-as-state ✅ `7f72d16` → H1 air-to-air
horizon ✅ `0734f98` → epoch re-measure ✅ `7aedc66` → bands re-derived (the fifteenth
re-derivation, 2026-12-12: both cadences green, anchors unmoved, golden unchanged; the
chronicle is the Phase 4 epoch entry in `validation-history.md`). **Phase 4 is complete.**
**Phase 5 — the endgame (weeks 10–14):** F0 instrumentation → F1 gimbal → F2 guidance →
F3 lethality → F4 countermeasures → epoch re-measure → **F5 close-or-re-anchor**
(decision 2).
**Phase 6 — depth (weeks 15–18):** I1 subsystems → I2 ships → I3 IFF/ROE.
**Phase 7 — environment (weeks 19–23):** H2 3D weather ✅ `22621ba` → H3 seeker coupling ✅ `8b37de9`. **Phase 7 is complete.**
**Phase 8 — features:** K1 AWACS + tanker + refueling ✅ `c60f30e` → K2 scenario editor ✅ `1e8c20e` → K3 campaign/attrition persistence ✅ `3643106` → K4 after-action review ✅ `a27f633`; K5/K6 under their own plans.

Sizes are estimates, not commitments; the ordering is the actual recommendation. Phases 0
and 1 are behavior-preserving, so they can interleave with anything and should not wait.

## Definition of done (repo's, plus this plan's)

- Code + tests + docs + CHANGELOG; `dotnet build` warning-free; `dotnet test --filter
  "Category!=Slow"` green; the PR gate (`fast` + the canaries and the 20-seed subset) green
  before merge; the full 100-seed baseline green nightly and at the epoch boundary (J5);
  determinism preserved.
- **Behavior-preserving units (E, J):** golden byte-identical (no re-pin). A moved golden is
  a bug in the unit, not a reason to re-pin.
- **Behavior-changing units (F, G, H, I):** golden re-pinned in the same commit; fast pins
  updated; the epoch's matrix + bands re-derived at the epoch boundary; measured snapshot in
  `validation-history.md`; `validation.md` + TODO updated. Mid-epoch, the slow job's matrix
  pins are stale by design — see the mid-epoch CI policy under organizing principle 2; the
  epoch boundary closes with a full-suite green.
- **No `pk` data edits and no anchor edits that merely bless a failure.** The only anchor
  movements allowed are F5's, with decision 2's approval and a cited rationale.
- New content or data ships with its completeness test (G5) and the `ContentCountTests`
  update.

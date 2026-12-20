# Stealth-loss analysis — why the F-35A and F-22 die in `ModernBattle` (2026-12-20)

The user question (2026-12-20): *why are the stealth jets — the F-35A and the F-22 —
getting shot down in the modern scenario?* The measurement below says the stealth model
is **working as designed on its half of the equation** (the RCS^0.25 detection discount)
but the **kill mechanism has no RCS term at all**: the AI's launch doctrine collapses
the fight into the 3–15 km band where the detection discount no longer binds, and the
terminal seeker acquires any target inside its gate regardless of cross-section. They
are *seen* at 42–103 km; they are *shot* at 5 km; and once the missile is in the air,
stealth is worth nothing. **A measured property of the model, not a bug** — confirmed
with 15 seeded battles (1 598 missile shots, 134 kills) and a controlled RCS-swap
probe that isolates RCS from squadron placement. **This is a measurement doc — no model
change is made here.** The two candidate fixes are scoped in §8; one of them (a
seeker-side RCS term) is a decision point for the next epoch, not an impulse.

Companion docs: [`passive-sensing-plan.md`](passive-sensing-plan.md) owns the *first-look*
half (why the stealth jets don't see first — the missing ESM/AEW channel);
[`missile-tvc-plan.md`](missile-tvc-plan.md) owns the *endgame-authority* half. This doc
owns the *kill mechanism*: detection happens, and it still doesn't save them.

## 1. The measurement setup

Fifteen runs of the terminal's modern battle, 25 000 ticks each:

```
dotnet run --project src/AirCombat.Terminal -- --non-interactive --scenario modern \
    --ticks 25000 --seed {20261116,1..14}     # outputs in /tmp/opencode/tvc/
```

Totals across the 15 battles: **1 598 missile shots, 134 kills** (guns are in the
summary's separate table and are excluded — each gun round is its own record).

The controlled probe (§6) re-runs `Scenarios.ModernBattle` from a test harness over six
fixed seeds with only the RCS *data* varied (the roster is copied to a temp dir, the
`rcs*` fields patched, reloaded via `AircraftModelLoader`); the probe test is temporary
and deleted before commit (the lever-3 / TVC-V3 pattern). Report:
`/tmp/opencode/stealth-probe2/report.txt`.

## 2. The detection half works — and it is a discount, not invisibility

The sensor model scales detection range by `RCS^0.25`
(`SensorSystem.cs:385` — `stealthFactor = Math.Pow(e.Model.RcsAt(aspect), 0.25)`),
with `RcsAt` (`AircraftModel.cs:200`) linearly interpolating the front/side/rear lobes.
Against a 200 km radar (the Red MiG-31 / Su-35S class):

| type | front (m²) | side (m²) | rear (m²) | detected nose-on | side-on | from behind |
|---|---|---|---|---|---|---|
| F-22 | 0.0025 | 0.025 | 0.02 | **45 km** | 80 km | 75 km |
| F-35A | 0.002 | 0.07 | 0.02 | **42 km** | **103 km** | 75 km |
| F-35C | 0.0025 | 0.075 | 0.025 | 45 km | 105 km | 80 km |
| Red jets (contrast) | 0.45–1.0 | 1.35–3.0 | 0.64–1.6 | 164–200 km | 215–235 km | 170–200 km |

A 100× RCS reduction buys only a **~3.2×** range reduction — that is the radar
equation, and the model applies it honestly. Measured in the passive-sensing probe
(4 seeds, cited there): Red's radars fix the F-22 at **17–50 km** and the F-35s at
**15–79 km**, against **98–170 km** on non-stealth Blue. Three facts stack on top:

1. **The aspect swings.** In a turning fight the lobe the attacker sees is not the
   nose lobe — the F-35A's side lobe (0.07 m²) alone puts it at 103 km against a
   200 km radar.
2. **The picture is shared.** `DataLink.cs:205` shares contacts quality-scaled with
   the source preserved, and the faction picture includes ground radars
   (`DataLink.cs:243-261`). Any Red sensor that fixes a stealth jet can cue any Red
   shooter; the passive-sensing probe already measured an F-35C firing an AIM-120D on
   a *datalink-shared* track with no own-sensor track at all.
3. **They fly radar-off until Attack** (EMCON, T2.4b — `Pilot.Update`'s
   `RadarOn = RadarServiceable && (!Model.Stealth || State == Attack)`). That is
   correct doctrine and it protects them early — but it also means their first own
   fix is IRST at 9–12 km, deep inside the merge, and they contribute nothing to
   Blue's long-range picture while silent.

## 3. The launch band never touches the detection band

The launch gate fires only inside the no-escape zone
(`PilotWeaponEmployment.cs:456` —
`maxLaunch = Math.Min(type.LaunchRange, Math.Max(0.0, noEscape)) * LaunchRangePct`).
Measured launch ranges over the 15 battles:

| missile | n | min | median | max | design envelope |
|---|---|---|---|---|---|
| AIM-120D | 529 | 0.5 | **6.0** | 36.2 | launch range 74 km¹ |
| R-77 | 215 | 0.2 | **6.9** | 33.7 | launch 65 / lock 50 / seeker 35 km |
| R-33 | 63 | 0.4 | **10.8** | 32.8 | — |
| R-27 | 105 | 0.4 | **5.0** | 37.0 | — |
| AIM-9X | 255 | 0.5 | 2.3 | 5.9 | seeker 6 km |
| R-73 | 200 | 0.6 | 3.4 | 6.8 | seeker 5 km |

¹ the AIM-120D's design launch range; the measured max (36 km) is the no-escape gate
binding, not the missile's envelope.

So the 42–103 km detection band is **never used for a shot by anyone**. By the time
the gate opens, the stealth jet has been tracked for tens of seconds and sits at
3–15 km, where the RCS factor is long gone — at 5 km even a non-stealth target is a
near-perfect track, and the gate's two-body check
(`MissileIntercept.cs:147/262`) is geometry, not cross-section.

## 4. The seeker never reads RCS

The terminal acquisition test is
(`MissileGuidance.cs:265` —
`dist <= SeekerRange && seekerLive && inGimbal && !seekerBlocked`): **zero RCS
references in the entire guidance path.** A grep of `Weapons/` for RCS finds exactly
one consumer — the diagnostic `ShotRecorder.cs:60-61`, which records the factor for
the validation harness and touches nothing in the simulation.

The data confirms it. Over the 15 battles, of the **20 kills of the stealth trio**:

| weapon | shots at trio | kills | launch range |
|---|---|---|---|
| R-77 (ARH) | 116 | 9 | 0.2–33.7 km |
| R-27 (SARH) | 54 | 6 | 0.9–20.8 km |
| R-33 (ARH) | 34 | 3 | 2.2–25.1 km |
| R-35 | 13 | 0 | 0.3–5.9 km |
| R-73 (IR) | 185 | 1 | 0.6–6.8 km |
| SAM (ground) | 13 | 1 | 18.5–25.8 km |

- **Radar-guided Pk at the trio: 18/217 = 8.3%.** Radar-guided Pk across *all*
  targets: 92/928 = 9.9%. The stealth jets are not killed *worse* than average —
  they are killed *exactly as if they had no RCS discount at all*.
- **The IR side works** (198 IR shots, 1 kill): flares do their job; the gap is
  radar-specific.
- One ground SAM kill at 18.5–25.8 km: the 60 km ground radars fix the trio inside
  their own envelope and the shared picture carries the cue.

## 5. The measured pattern (15 seeds)

**Loss census — the trio absorbs 20 of Blue's 25 air losses (80%):**

| Blue type | losses | kills by that type | BVR magazine |
|---|---|---|---|
| F-35A | 10 | 16 | 4 × AIM-120D |
| F-35C | 6 | 15 | 4 × AIM-120D |
| F-22 | 4 | 11 | 4 × AIM-120D |
| F-15EX | 2 | **36** | **8 × AIM-120D** |
| F-16 | 2 | 12 | — |
| F/A-18F | 1 | 15 | — |

Red losses over the same 15 battles: 86 aircraft + 20 ground sites. The trio trades
42 kills for 20 deaths; the forward non-stealth jets trade 63 kills for 5 deaths.
That is scenario geometry plus doctrine, and three mechanisms feed it:

1. **Placement.** The F-22 sits in the farthest-back squadron slot; the F-35 pair
   sits forward of it but behind the F-15EX/F-16/F-A-18F screen. The stealth jets
   arrive into the close fight the survivors leave behind — the fight they are
   *designed* to start never happens, because (per §2) they fly radar-off until
   Attack and their first fix is IRST at 9–12 km.
2. **Magazine.** 4 AIM-120D + 6 AIM-9X per stealth jet vs the F-15EX's 8 AIM-120D.
   The stealth jets spend their BVR shots first and are left in the WVR bucket the
   same as everyone else.
3. **No stand-off discipline.** Everyone gets the same "engage at the center" order —
   there is no first-shot doctrine that exploits the detection asymmetry (§2 gives
   the *Red* radars a 42–103 km window on the trio; nothing in the AI converts it
   into a launch advantage for Blue's stealth jets, because their own radar is off
   and their IRST is 9–12 km).

## 6. The controlled probe — RCS vs placement

The loss census above invites the hypothesis "the F-35A's larger side lobe (0.07 m²,
2.8× the F-22's 0.025) is why it dies more." The probe tests it: same seeds, same
placements, **only the RCS data varied** (6 seeds, missile shots only — gun rounds
excluded, they swamp the exposure count):

| variant | F-22 shots / kills | F-35A shots / kills | F-35C shots / kills |
|---|---|---|---|
| baseline | 39 / 1 | 75 / 6 | 81 / 2 |
| F-22 ↔ F-35A RCS swapped | 35 / 0 | 75 / 2 | 35 / 2 |
| all three on an F-16's RCS | 36 / 0 | 65 / 2 | 73 / 3 |

**The RCS swap does not move the exposure.** The F-22 given the F-35A's worse RCS
still takes ~35 shots; even a full F-16's RCS (36–73 shots) does not raise the
trio's exposure above baseline. The kill counts are small-sample noise (the shot
counts are the robust signal), but the direction is unambiguous:

- **Exposure is governed by the launch doctrine and the squadron placement, not by
  RCS** — because RCS decides *when you are seen* (42–103 km) and the NEZ gate
  decides *when you are shot* (3–15 km), and the two bands do not overlap (§3).
- The F-22's lower loss count tracks its **farthest-back slot**, not its smaller side
  lobe. The side-lobe hypothesis is **disproved by the control** — worth stating
  plainly, because the baseline numbers (F-35A 10 losses vs F-22 4) read like an RCS
  story until you run the swap.

An earlier 8-seed probe variant that counted gun rounds as shots (522 "shots" on the
F-22) was superseded by this missile-only version; the gun-round count was an
artifact of the record format, not exposure.

## 7. Verdict — is the stealth model broken?

**No. It is internally consistent and it does exactly what the radar equation says.**
The three gaps against the real world are all *missing pieces*, not wrong pieces:

1. **The sensing half** (the passive-sensing plan's domain): the real F-35 sees
   first with ESM/DLR + AEW fusion, not radar. The sim's stealth jets get the RCS
   half of their advantage and none of the first-look half — so the fight starts in
   the merge, where RCS is worthless (§3, §5).
2. **The seeker-side RCS term** (this doc's candidate, §8.1): a real ARH seeker's
   acquisition/lock probability is a function of the target's RCS — the sim's seeker
   is range-gated only. This is the mirror image of lever 3's geometry term (the
   Doppler notch): lever 3 made the *midcourse* picture honest; the seeker RCS term
   would make the *terminal* picture honest.
3. **The doctrine half**: no stand-off/first-shot discipline for stealth airframes,
   so the detection asymmetry the model *does* have is never converted into an
   engagement advantage.

The honest one-liner for the validation record: **the model gives stealth its
detection discount and charges full price for everything after the first fix.**

## 8. What would change it

1. **A seeker-side RCS term — candidate decision point, next epoch.** Scale the
   terminal seeker's acquisition/lock by target RCS (the mirror of lever 3's geometry
   term). It needs an anchor first (published ARH Pk against a low-observable target —
   the lever-3/TVC precedent: constants confirmed by measurement, never hand-blessed),
   it moves *every* radar missile in every leg, and it re-pins the golden + the matrix.
   A decision point, not an impulse — this doc is the measurement that motivates it.
2. **The passive-sensing plan's ESM/AEW units (S1–S3)** — give stealth its first-look
   half so the fight starts outside the NEZ band, where the RCS discount still binds.
   Already scoped; this doc adds the kill-side evidence for why first look matters.
3. **A stand-off launch doctrine for stealth airframes** — an AI-discipline change
   (the `Pilot` state machine's engagement geometry), not a model change. Parked
   until 1–2 land: a doctrine that exploits an advantage the sensing model doesn't
   have yet would be theater.

None of these block the live plan (`review-2026-12-10-plan.md`); item 1 is the
candidate unit if the epoch opens a weapons-fidelity track.

## Reproduction notes

- Battle outputs: `/tmp/opencode/tvc/modern-{20261116,1..14}.txt` (terminal
  `--non-interactive`, 25 000 ticks, per-battle shot tables).
- Probe report: `/tmp/opencode/stealth-probe2/report.txt` (the 6-seed missile-only
  variants; the 8-seed all-shots variant at `/tmp/opencode/stealth-probe/` is
  superseded). The probe test (`StealthProbeTests`) is temporary and deleted before
  commit — the repo tree carries no probe code.
- Every code reference above was re-verified against the tree at
  `cb79cf8` (the lever-3 landing): `SensorSystem.cs:385`, `AircraftModel.cs:200`,
  `PilotWeaponEmployment.cs:456`, `MissileGuidance.cs:265`, `ShotRecorder.cs:60-61`,
  `DataLink.cs:205/243-261`.
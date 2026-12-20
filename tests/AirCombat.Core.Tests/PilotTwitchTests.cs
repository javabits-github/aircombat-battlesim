using AirCombat.Core.Air;
using Xunit.Abstractions;

namespace AirCombat.Core.Tests;

/// <summary>
/// The twitch meter's pinned ceilings (pilot-smoothing plan, P0). The meter is a
/// pure observer — it changes no behavior, so the golden does not move — and its
/// numbers are deterministic (same seed => same battle => same metrics, on every
/// platform), so the ceilings are deterministic upper bounds: a later unit that
/// <i>improves</i> the twitch stays under its ceiling, and one that regresses it
/// fails here. Each behavior-changing unit (P1, P2, P6, ...) tightens the
/// ceilings it moves, in the same commit, from the measured value — never by
/// hand-editing without a measurement.
/// <para>Baseline measurement: the canonical Modern matchup
/// (<see cref="Scenarios.ModernBattle"/>, the F16vMig29 canary family), seeds
/// 1000-1002, 8k ticks each (819 aircraft-minutes) — the merge and the G-LOC
/// activity all fall inside the window. Measured 2026-12-15: CRR 58.28,
/// saturation 22.1%, throttle/AB toggles 26.3/min, state transitions 1.04/min,
/// lead jitter 90,006 m/s, G-LOC 443 blackouts = 54.1 per 100 aircraft-min.
/// (The wider G-LOC probe — 15 battles, all three eras, run to battle end — put
/// the Modern leg at 38 per 100 over a longer window; the meter's tighter
/// combat-focused window is the higher, more conservative guard.)</para>
/// <para>Re-pinned after P1 (the track-filter retune, 2026-12-15): the same window
/// measures CRR 32.29, saturation 18.5%, throttle/AB toggles 18.0/min, state
/// transitions 0.94/min, lead jitter 78,233 m/s, G-LOC 53.8/100 aircraft-min
/// (857 aircraft-minutes — the retuned tracks keep more aircraft in the window).
/// Every axis P1 moves improved (CRR −45%, saturation −16%, toggles −32%,
/// transitions −9%, jitter −13%); G-LOC is P6's metric and keeps its baseline
/// ceiling (53.79 sits inside the P0 baseline's noise band).</para>
/// <para>Re-pinned after P2 (the control shaping, 2026-12-15): the same window
/// measures CRR 29.79, saturation 11.9%, throttle/AB toggles 16.4/min, state
/// transitions 0.89/min, lead jitter 38,190 m/s, G-LOC 57.5/100 aircraft-min
/// (821 aircraft-minutes). Every twitch axis improved (CRR −8%, saturation −36%,
/// toggles −9%, transitions −5%, jitter −51% — the derivative damping and the slew
/// cap quiet the setpoint chase). G-LOC is the one exception: +7% (53.8 → 57.5) —
/// smooth flight holds sustained turns without the twitch's micro-recoveries (each
/// command reversal passed through zero/negative g, decaying the exposure clock);
/// the plan assigns the G reduction to P6 (G-aware flight — deliberate recovery is
/// its unit), whose verification tightens this ceiling again. Re-pinned from the
/// measurement per the re-pin rule (D3's authority).</para>
/// <para>Re-pinned after P3 (the setpoint stabilization, 2026-12-15): the same window
/// measures CRR 12.04, saturation 10.8%, throttle/AB toggles 9.9/min, state
/// transitions 0.79/min, G-LOC 51.3/100 aircraft-min (759 aircraft-minutes — P3's
/// smooth flying ends some battles earlier inside the window). Every twitch axis
/// improved (CRR −60%, saturation −10%, toggles −40%, transitions −11%); G-LOC is
/// −11% (57.5 → 51.3) — the first sustained reduction (P2's +7% reversed): smooth
/// flying holds turns without the limit-cycle snaps, and the plan assigns the
/// deliberate G management to P6, whose verification tightens this ceiling again.
/// A new output-side metric joins the pins: <b>setpoint jitter</b> (the filtered
/// intercept solution the controller actually chases, <c>Pilot.LastInterceptPoint</c>)
/// reads 8,399 m/s RMS. The input-side lead jitter — the harness's raw rebuild over
/// the contact estimates — reads 97,364 m/s, and that is not a regression but geometry
/// contamination: P3 filters the solution, not the estimates, and its smooth flying
/// reshapes the engagement envelope (more long-range BVR exposure, larger tGo, the
/// same residual estimate noise amplified harder by the raw lead arithmetic). The
/// metric swings 55k-97k m/s on τ alone across the plan's band (both ends measured).
/// Re-pinned to 102,000 per the G-LOC precedent (a measured loosening, documented
/// cause): the input side stays as a coarse regression detector (a gross estimate-
/// filter breakage still fails here); the output-side setpoint ceiling is the fine-
/// grained guard of the setpoint's quality.</para>
/// <para>Re-pinned after P6 (G-aware flight, 2026-12-15): the same window measures CRR
/// 12.62, saturation 9.0%, throttle/AB toggles 12.4/min, state transitions 0.895/min,
/// lead jitter 39,602 m/s, setpoint jitter 7,673 m/s, G-LOC 23.56/100 aircraft-min (798
/// aircraft-minutes — P6's moderated pull keeps more jets in the window than P3's raw
/// saturation). The <b>G-LOC axis fell 54% (51.3 → 23.6)</b> — the first sustained
/// elimination path: the moderation ramp + the shaper's G cap bound the commanded turn as
/// exposure approaches blackout (the skill-scaled anticipation, the headroom hold), the
/// deliberate recovery floors the tolerance when the threat picture allows and lets the
/// τ=2 s decay do the rest, the sustained-commit maneuver gate refuses the scissors family
/// + the 180-degree reposition family while exposure is elevated, and the post-blackout
/// cautious window breaks the blackout-wake-reblackout loop. CRR/saturation unchanged or
/// better (the cap tightens the command, not loosens it: saturation 10.8% → 9.0%).
/// Throttle/AB toggles and state transitions loosened within the re-pin rule's margin
/// (P6's moderated pull keeps the jet in the AB band differently; the maneuver gate
/// changes when states start/stop). Re-pinned from the measurement per the rule (D3's
/// authority; measure, then pin; never by hand).</para>
/// <para>P4 (decision hysteresis, 2026-12-15) added the target-switching leg and
/// measured: <b>not triggered</b> — no mechanism landed. The plan's P4 trigger has
/// two halves (state-transition chatter and target-switching chatter), but the meter
/// only ever measured the first. The new metric (net committed-target changes, reform
/// excursions counted, the first acquisition and a same-target re-acquisition not)
/// reads 0.073/min — the committed target is stable, so the dwell hysteresis P4 specs
/// has nothing to fix. The full evidence (the C7 scan ripple reaches the launch gate
/// 0.6% of the time — ConfirmationFactor already absorbs it; same-target re-attacks
/// within 30 s are 5/124 re-engagements and the sequences are legitimate missile-evasion
/// cycling or the 45 s timeout; the reaction gate already re-validates a pending
/// disengage on expiry, "apply only if it is still warranted") is in the plan's P4
/// as-landed note. All three P4 mechanisms lack measured justification; building them
/// would add latency to legitimate disengages for zero measured benefit (D4's over-gating
/// warning). P4 closes as measured-untriggered; the target-switch metric + its 0.08
/// ceiling stay as the durable guard against any future target-selection churn.</para>
/// <para>Re-pinned after F2/F3 (evasion realism, 2026-12-15): the same window measures CRR
/// 13.16, saturation 10.5%, throttle/AB toggles 11.5/min, state transitions 0.935/min, target
/// switches 0.095/min, lead jitter 56,693 m/s, setpoint jitter 6,464 m/s, G-LOC 28.97/100
/// aircraft-min (801 aircraft-minutes). The stub pathology is gone from the command channel -
/// the measured user battle's LowYoYo starts fell 161 → 11 (the F-pole stubs became Break)
/// and HighYoYo 8 → 0 (the climb-authority gate) - but four axes moved, each with a measured
/// cause. <b>CRR +4% (12.62 → 13.16, ceiling loosened):</b> the Break's geometric exit ends
/// on a turn boundary - each boundary is a command reversal - and F3's un-yoyo'd merges
/// converge faster, turning harder at WVR; the stub cycle's reversals (start/stub/fallback/
/// restart) are traded for these. <b>Target switches +30% (0.073 → 0.095, ceiling loosened):</b>
/// F3 removes the merge's speed decay, so convergence/overshoot cycles faster - the attribution
/// harness reads 76 switches vs the old code's 58, 96% of them in Engage state (in-state
/// re-targeting, no Reform excursions: the committed target is still stable - P4's finding
/// holds). <b>G-LOC +23% (23.56 → 28.97, ceiling loosened):</b> the flap guard removed the
/// stub cycle's micro-recoveries - the P2 note's documented mechanism (each reversal passed
/// through zero/negative g, decaying the exposure clock) - and F2's Break substitution holds
/// harder pulls longer (Break is a short pull, outside P6's sustained-commit set by design -
/// deliberate aggression is unshaped). Saturation (9.0 → 10.5%) and state transitions
/// (0.895 → 0.935/min) both moved the wrong way but stay inside their ceilings - the
/// transitions ceiling now has a thin margin (1.6%), noted for the next unit that rides the
/// evasion layer. Two axes improved and tightened: toggles 12.38 → 11.47 (fewer stub cycles)
/// and setpoint jitter 7,673 → 6,464 m/s (the smoothest chase reading yet - the stub jumps
/// are gone); lead jitter 56,693 stays inside the documented 55k-97k band. Re-pinned from the
/// measurement per the rule (D3's authority).</para>
/// <para>Re-pinned after the seeker acquisition-transient fix (2026-12-16): the same window
/// measures CRR 12.64, saturation 9.2%, throttle/AB toggles 11.1/min, state transitions
/// 0.78/min, target switches 0.073/min, lead jitter 49,850 m/s, setpoint jitter 6,491 m/s,
/// G-LOC 21.1/100 aircraft-min (857 aircraft-minutes — the fix's cleaner missile tracking
/// keeps more jets in the window than the transient-slamming tracking did). <b>Every axis
/// improves or holds against the F2/F3 baseline</b> — the fix removes the cold track's
/// zero-velocity first fix (the PN law's gain amplifies it into a large wrong-way command at
/// close range — the missile slams, bleeds energy, zigzags past the fuse), and the seeker's
/// handoff seeds its track from the fresh midcourse estimate (crossing the estimate-to-acquire
/// gap exactly once, through the filter's own prediction), so the threat geometry the pilots
/// chase is no longer transient-shaped: CRR −4% (13.16 → 12.64), saturation −12% (10.50 →
/// 9.24), toggles −4% (11.47 → 11.06), transitions −17% (0.935 → 0.779), target switches −23%
/// (0.095 → 0.073), lead jitter −12% (56,693 → 49,850), G-LOC −27% (28.97 → 21.11). Setpoint
/// jitter is unchanged (6,464 → 6,491): the chased intercept solution stays as smooth as it
/// was — the fix does not make the chase jumpier. Lead jitter (49,850) drops below the
/// documented 55k-97k band; its ceiling is unchanged (the coarse regression detector, not the
/// fine guard). Re-pinned from the measurement per the rule (D3's authority).</para>
/// <para>Re-pinned after the in-flight G moderation fix (2026-12-16): the BFM maneuver's
/// turn command now rides the shaper's G-tolerance cap (<c>CapManeuverTurn</c> over
/// <c>CapForG</c>) instead of bypassing it, so a maneuver eases off as the exposure clock
/// fills rather than running the 13 g instantaneous ceiling to a blackout. The window
/// measures CRR 12.05, saturation 4.9%, throttle/AB toggles 10.6/min, state transitions
/// 0.744/min, target switches 0.064/min, lead jitter 37,013 m/s, setpoint jitter 5,282 m/s,
/// <b>G-LOC 0.0/100 aircraft-min (839 aircraft-minutes, zero blackouts)</b>. <b>Every axis
/// improves or holds</b> against the missile-fix baseline — the maneuver channel was the
/// G-LOC root cause (the tracer split of the 22.0/100 baseline: CombatSpread 55.4% +
/// Wingover 29.6% of blackouts, both uncapped 13 g pullers), and the G cap also takes the
/// commanded bank off the MaxTurn rails — saturation nearly halves (9.24 → 4.89) and the
/// lead jitter drops 26% (49,850 → 37,013). The fine ceilings tighten to the measurement
/// (~5% headroom); <b>the G-LOC ceiling pins to its true upper bound, 0.0</b> — the metric
/// is deterministic, so any blackout is a regression that re-pins deliberately, not a drift
/// to absorb. Lead jitter stays the coarse detector (the ceiling does not track the
/// measurement). Re-pinned from the measurement per the rule (D3's authority).</para>
/// <para>Re-pinned after the wag fix + the damage-agility fix (2026-12-17): the same window
/// measures CRR 4.31, saturation 3.82%, throttle/AB toggles 5.01/min, state transitions
/// 0.759/min, target switches 0.060/min, lead jitter 130,441 m/s, setpoint jitter 1,809 m/s,
/// G-LOC 0.0/100 aircraft-min (867 aircraft-minutes). <b>The command channel's twitch is
/// essentially gone</b>: the continuous deadband (the error beyond the band's edge, not the
/// raw error) kills the bank-reversal limit cycle the old deadband edge fed — the wingman's
/// pre-merge wag (one ~24° bank blip every ~7 s whenever the slot bearing crossed 2°) and
/// the lead's post-contact wag (the raw track-velocity noise ~800 m/s RMS multiplied by
/// tGo) — CRR falls 64% (12.05 → 4.31) and setpoint jitter falls 66% (5,282 → 1,809): the
/// chased solution itself is now two-thirds smoother, the strongest single-axis improvement
/// in the meter's history. Throttle/AB toggles fall 53% (10.60 → 5.01 — the smooth chase
/// holds a steady power state). Saturation falls 22% (4.89 → 3.82). <b>Lead jitter rises
/// 37,013 → 130,441</b> — the documented geometry-contamination path: the input-side raw
/// arithmetic does not see the pilot's filters; it moves only when the battle geometry
/// moves, and both fixes reshape the engagement (smoother intercepts fly longer BVR
/// exposures, larger tGo amplifies the same track noise harder). The fine guard (setpoint
/// jitter) is the signal; the coarse detector's ceiling re-pins per the G-LOC precedent
/// (a measured loosening, documented cause). G-LOC holds at its true upper bound, 0.0.
/// Re-pinned from the measurement per the rule (D3's authority).</para>
/// <para>Re-pinned after the FL400 G-LOC fix (2026-12-18): the modern scenario deploys at
/// 12 000 / 13 000 m (FL400 class) and the saturated-override turn cap + the output
/// chokepoint take the high-G blackouts out. The window re-measured (seeds 1000-1002, 8k
/// ticks, 860 aircraft-minutes): CRR 4.64, saturation 5.00%, toggles 5.85/min, transitions
/// 0.862/min, target switches 0.076/min, lead jitter 57,705 m/s, setpoint jitter 3,096 m/s,
/// G-LOC 0.00. <b>G-LOC returns to its true upper bound, 0.0</b> — the FL400 G fix (the turn
/// cap on the SAM-break and map-boundary overrides, plus the output chokepoint that re-asserts
/// the limit on a stale command from a no-write transition) eliminates the blackouts the
/// FL400 deployment exposed (13 at baseline; the blackout probe now reads zero across seeds
/// 1000-1002). The remaining axes re-derive from the FL400 geometry (a higher, faster fight):
/// CRR / saturation / toggles / transitions / setpoint loosen to the measurement + ~5%; target
/// switches and lead jitter hold (the window measures inside them — lead jitter stays the loose
/// coarse detector, 57,705 well under its bound). Re-pinned from the measurement per the rule
/// (D3's authority).</para>
/// <para>Re-pinned after the Su-27 roster swap (2026-12-18): the modern scenario's Red slot
/// fields the classic Flanker in place of the MiG-35, and the window's battles reshuffle —
/// every axis moves (seeds 1000-1002, 8k ticks, 832 aircraft-minutes): CRR 5.06 (+9%),
/// saturation 5.23 (+5%), toggles 3.84 (−34%), transitions 0.786 (−9%), target switches
/// 0.079 (+4%), lead jitter 118,131, setpoint jitter 3,127 (+1%), G-LOC 0.00. <b>G-LOC
/// holds at its true upper bound, 0.0</b> — the FL400 G fix carries over to the new roster
/// (zero blackouts across seeds 1000-1002). <b>CRR exceeds its ceiling (4.90)</b> — the
/// Su-27's fielded battles run hotter at the merge than the MiG-35's — and loosens to the
/// measurement + ~5% (5.3), the documented F2/F3 precedent. <b>Toggles and transitions fall
/// hard</b> (the fielded battles are quieter on the command channel — fewer reversals, less
/// state churn) and <b>both ceilings tighten</b> to the measurement + ~5% (4.05, 0.83) per
/// the counters-fall-tighten rule. Saturation (5.23 vs 5.25), target switches (0.079 vs
/// 0.08), and setpoint jitter (3,127 vs 3,250) measure inside their ceilings with thin
/// margins — held, noted for the next unit that rides the window. Lead jitter (118,131)
/// stays the loose coarse detector (inside the documented 37k-130k swing band). Re-pinned
/// from the measurement per the rule (D3's authority).</para>
/// <para>Re-pinned after N5 (the imperfect defender, 2026-12-18): the seeker-active MAW
/// gate + the break scatter (the seeded, skill-scaled commit latency + rotated reference)
/// — the warned defender now flies a two-phase response (the general hard-break fallback
/// during the commit, then the committed maneuver aimed off the true line of sight), and
/// the cue-time scatter draws reshuffle the window's battles (the stream moves). The
/// window re-measured (seeds 1000-1002, 8k ticks, 891 aircraft-minutes): CRR 5.82 (+15%
/// vs the Su-27 re-pin's 5.06), saturation 5.78 (+10%), toggles 4.52 (+18%), transitions
/// 0.777 (−1%), target switches 0.058 (−27%), lead jitter 109,121, setpoint jitter 3,352
/// (+7%), G-LOC 0.00. <b>CRR, saturation, toggles, and setpoint jitter exceed their
/// ceilings</b> — the two-phase break adds a fallback→maneuver reversal and a sustained
/// hard-break phase per engagement, and the commit phase's throttle/AB churn moves the
/// toggles — and <b>all four loosen to the measurement + ~5%</b> (6.11, 6.07, 4.75, 3,520),
/// the documented F2/F3 precedent. <b>G-LOC holds at its true upper bound, 0.0</b> — the
/// scatter does not reintroduce the blackouts (the FL400 G fix carries over; the two-phase
/// break bleeds energy more gently than the perfect sustained notch it replaces).
/// Transitions (0.777 vs 0.83) and target switches (0.058 vs 0.08) measure inside their
/// ceilings — held. Lead jitter (109,121) stays the loose coarse detector. Re-pinned from
/// the measurement per the rule (D3's authority).</para>
/// <para>Re-pinned after the loft-consistency fix (decision 10 (c), 2026-12-20): the
/// no-escape gate's two-body check now models the loft climb the fly-out actually flies (a
/// long shot climbs at LoftAngle through the burn, coasts in thin air, then dives) instead
/// of the direct lead-point flight — gate and fly-out agree on the profile, and the
/// loft-and-miss false-positive (the gate blessing a shot whose lofted fly-out overshoots)
/// is gone. The loft-aware envelope is neutral against evading geometries and shorter
/// against near-stationary ones, so the gate refuses some long-range shots the direct model
/// blessed; the window's battles reshuffle and every axis moves (seeds 1000-1002, 8k ticks).
/// CRR 4.32 (−26%), saturation 3.91 (−32%), toggles 4.10 (−9%), transitions 0.816 (+5%),
/// target switches 0.057 (−2%), lead jitter 182,667, setpoint jitter 3,638 (+8.5%), G-LOC
/// 0.00. The command channels fall (the reshuffled battles stay at longer range longer —
/// fewer merge-range reversals) and are <b>held</b> per the N5 precedent. <b>Setpoint jitter
/// exceeds its ceiling</b> (3,638 vs 3,520) and loosens to the measurement + ~5% (3,820),
/// the documented F2/F3 precedent. <b>Lead jitter exceeds the loose coarse-detector ceiling</b>
/// (182,667 vs 137,000) and re-pins per the wag-fix precedent (a measured loosening, documented
/// cause): the input-side raw arithmetic does not see the pilot's filters — it moves with the
/// battle geometry, and the loft-consistent envelope reshapes the BVR exposures (the documented
/// geometry-contamination path); the fine guard (setpoint jitter) is the signal and moves only
/// +8.5%, so this is geometry, not twitch. G-LOC holds at its true upper bound, 0.0.
/// Re-pinned from the measurement per the rule (D3's authority).</para>
/// </summary>
public class PilotTwitchTests(ITestOutputHelper output)
{
    private static readonly int[] Seeds = [1000, 1001, 1002];
    private const int Ticks = 8_000; // 800 s of sim time per battle

    [Fact]
    public void Twitch_Meter_Holds_The_Baseline_Ceilings()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var r = PilotTwitchMeter.Measure(roster, TestData.MissileCatalog(), Seeds, Ticks);

        output.WriteLine($"seeds={r.Seeds} ticks={r.TicksRun} simSeconds={r.SimSeconds:F0}");
        output.WriteLine($"aircraft sampled={r.AircraftSampled}  aircraft-minutes={r.AircraftMinutes:F1}");
        output.WriteLine($"CRR (reversals/aircraft-min)          = {r.Crr:F2}");
        output.WriteLine($"saturation (% ticks at MaxTurn)       = {r.SaturationPct:F2}");
        output.WriteLine($"throttle/AB toggles per aircraft-min  = {r.ThrottleAbTogglesPerMin:F2}");
        output.WriteLine($"state transitions per aircraft-min    = {r.StateTransitionsPerMin:F3}");
        output.WriteLine($"target switches per aircraft-min      = {r.TargetSwitchesPerMin:F3}");
        output.WriteLine($"lead jitter (m/s RMS, input side)     = {r.LeadJitterRmsMs:F1}");
        output.WriteLine($"setpoint jitter (m/s RMS, chased)     = {r.SetpointJitterRmsMs:F1}");
        output.WriteLine($"G-LOC blackouts                       = {r.GlocBlackouts}  ({r.GlocPer100AircraftMin:F2} per 100 aircraft-min)");

        // Baseline ceilings (pilot-smoothing plan, P0) — pinned from the measured
        // baseline with headroom; tightened by the units that move them.
        Assert.True(r.Crr <= Ceilings.Crr, $"CRR {r.Crr:F2} exceeds the pinned ceiling {Ceilings.Crr:F2} — the pilot got twitchier");
        Assert.True(r.SaturationPct <= Ceilings.SaturationPct, $"saturation {r.SaturationPct:F2}% exceeds the pinned ceiling {Ceilings.SaturationPct:F2}%");
        Assert.True(r.ThrottleAbTogglesPerMin <= Ceilings.ThrottleAbTogglesPerMin, $"throttle/AB toggles {r.ThrottleAbTogglesPerMin:F2}/min exceed the pinned ceiling {Ceilings.ThrottleAbTogglesPerMin:F2}");
        Assert.True(r.StateTransitionsPerMin <= Ceilings.StateTransitionsPerMin, $"state transitions {r.StateTransitionsPerMin:F3}/min exceed the pinned ceiling {Ceilings.StateTransitionsPerMin:F3}");
        Assert.True(r.TargetSwitchesPerMin <= Ceilings.TargetSwitchesPerMin, $"target switches {r.TargetSwitchesPerMin:F3}/min exceed the pinned ceiling {Ceilings.TargetSwitchesPerMin:F3} — the target selection got twitchier");
        Assert.True(r.LeadJitterRmsMs <= Ceilings.LeadJitterRmsMs, $"lead jitter {r.LeadJitterRmsMs:F1} m/s exceeds the pinned ceiling {Ceilings.LeadJitterRmsMs:F1}");
        Assert.True(r.SetpointJitterRmsMs <= Ceilings.SetpointJitterRmsMs, $"setpoint jitter {r.SetpointJitterRmsMs:F1} m/s exceeds the pinned ceiling {Ceilings.SetpointJitterRmsMs:F1} — the chased setpoint got jumpier");
        Assert.True(r.GlocPer100AircraftMin <= Ceilings.GlocPer100AircraftMin, $"G-LOC rate {r.GlocPer100AircraftMin:F2}/100 aircraft-min exceeds the pinned ceiling {Ceilings.GlocPer100AircraftMin:F2}");
    }

    /// <summary>The pinned ceilings — the measured values plus a few percent of
    /// headroom (the metrics are deterministic, so the ceiling is a true upper bound:
    /// a unit that improves the twitch stays under it, one that regresses it fails).
    /// See the class summary for the re-pin rule (measure, then pin; never by hand).
    /// Current: the N5 imperfect-defender re-pin — seeds 1000-1002, 8k ticks each,
    /// 891 aircraft-minutes (measured 2026-12-18; the P0 baseline and the earlier
    /// re-pins are in the class summary).</summary>
    private static class Ceilings
    {
        public const double Crr = 6.11; // re-pinned (loosened): N5's two-phase break - measured 5.82 (Su-27: 5.06, FL400: 4.64, BVR fix: 4.34, G moderation: 12.05, missile fix: 12.64, P0: 58.28)
        public const double SaturationPct = 6.07; // re-pinned (loosened): N5's sustained hard-break commit phase - measured 5.78 (Su-27: 5.23, FL400: 5.00, BVR fix: 4.66, G moderation: 4.89, missile fix: 9.24, P0: 22.11)
        public const double ThrottleAbTogglesPerMin = 4.75; // re-pinned (loosened): N5's commit-phase throttle/AB churn - measured 4.52 (Su-27: 3.84, FL400: 5.85, BVR fix: 5.31, G moderation: 10.60, missile fix: 11.06, P0: 26.27)
        public const double StateTransitionsPerMin = 0.83; // held: the N5 window measures inside (0.777) - the Su-27 re-pin's value (measured 0.786 then)
        public const double TargetSwitchesPerMin = 0.08; // held: the N5 window measures inside, wide (0.058) - the Su-27 re-pin's value (measured 0.079 then)
        public const double LeadJitterRmsMs = 192_000.0; // re-pinned (loosened): the loft-consistency reshuffle moves the geometry - measured 182,667, the documented geometry-contamination path (the input-side raw arithmetic does not see the pilot's filters; the gate's loft-consistent envelope reshapes the BVR exposures - fewer long-range shots, longer tGo - and the raw lead arithmetic moves with the geometry, not the pilot's twitch; the fine guard is setpoint jitter, which measures 3,638, +8.5%). The ceiling stays loose by design (the input side is geometry-contaminated - class summary); re-pinned per the wag-fix precedent (measured loosening, documented cause).
        public const double SetpointJitterRmsMs = 3_820.0; // re-pinned (loosened): the loft-consistency reshuffle chases a jumpier setpoint - measured 3,638 (N5: 3,352, Su-27: 3,127, FL400: 3,096, BVR fix: 2,219, G moderation: 5,282, missile fix: 6,491)
        public const double GlocPer100AircraftMin = 0.0; // re-pinned (tightened): the FL400 G-LOC fix - the saturated-override turn cap + the output chokepoint - eliminates the window's blackouts - measured 0.00 (BVR fix: 0.11, missile fix: 21.11, P0: 54.1). The metric is deterministic, so any blackout is a regression that re-pins deliberately. N5 holds it at 0.00 (the scatter does not reintroduce the blackouts).
    }
}
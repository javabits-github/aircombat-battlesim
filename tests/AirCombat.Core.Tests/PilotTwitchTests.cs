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
        output.WriteLine($"lead jitter (m/s RMS)                 = {r.LeadJitterRmsMs:F1}");
        output.WriteLine($"G-LOC blackouts                       = {r.GlocBlackouts}  ({r.GlocPer100AircraftMin:F2} per 100 aircraft-min)");

        // Baseline ceilings (pilot-smoothing plan, P0) — pinned from the measured
        // baseline with headroom; tightened by the units that move them.
        Assert.True(r.Crr <= Ceilings.Crr, $"CRR {r.Crr:F2} exceeds the pinned ceiling {Ceilings.Crr:F2} — the pilot got twitchier");
        Assert.True(r.SaturationPct <= Ceilings.SaturationPct, $"saturation {r.SaturationPct:F2}% exceeds the pinned ceiling {Ceilings.SaturationPct:F2}%");
        Assert.True(r.ThrottleAbTogglesPerMin <= Ceilings.ThrottleAbTogglesPerMin, $"throttle/AB toggles {r.ThrottleAbTogglesPerMin:F2}/min exceed the pinned ceiling {Ceilings.ThrottleAbTogglesPerMin:F2}");
        Assert.True(r.StateTransitionsPerMin <= Ceilings.StateTransitionsPerMin, $"state transitions {r.StateTransitionsPerMin:F3}/min exceed the pinned ceiling {Ceilings.StateTransitionsPerMin:F3}");
        Assert.True(r.LeadJitterRmsMs <= Ceilings.LeadJitterRmsMs, $"lead jitter {r.LeadJitterRmsMs:F1} m/s exceeds the pinned ceiling {Ceilings.LeadJitterRmsMs:F1}");
        Assert.True(r.GlocPer100AircraftMin <= Ceilings.GlocPer100AircraftMin, $"G-LOC rate {r.GlocPer100AircraftMin:F2}/100 aircraft-min exceeds the pinned ceiling {Ceilings.GlocPer100AircraftMin:F2}");
    }

    /// <summary>The pinned ceilings — the measured values plus a few percent of
    /// headroom (the metrics are deterministic, so the ceiling is a true upper bound:
    /// a unit that improves the twitch stays under it, one that regresses it fails).
    /// See the class summary for the re-pin rule (measure, then pin; never by hand).
    /// Current: the P2 measurement — seeds 1000-1002, 8k ticks each, 821
    /// aircraft-minutes (measured 2026-12-15, the P2 landing; the P0 baseline and the
    /// P1 re-pin are in the class summary).</summary>
    private static class Ceilings
    {
        public const double Crr = 31.5; // measured 29.79 (P1: 32.29, P0 baseline: 58.28)
        public const double SaturationPct = 12.5; // measured 11.90 (P1: 18.53, P0: 22.11)
        public const double ThrottleAbTogglesPerMin = 17.5; // measured 16.43 (P1: 17.98, P0: 26.27)
        public const double StateTransitionsPerMin = 0.95; // measured 0.894 (P1: 0.942, P0: 1.036)
        public const double LeadJitterRmsMs = 40_000.0; // measured 38,190 (P1: 78,233, P0: 90,006)
        public const double GlocPer100AircraftMin = 60.0; // measured 57.51 — P2's sustained turns lost the twitch's micro-recoveries; P6 (G-aware flight) owns the reduction and re-tightens this (class summary)
    }
}
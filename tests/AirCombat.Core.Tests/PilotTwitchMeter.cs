using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.AI;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// The twitch meter (pilot-smoothing plan, P0): a deterministic instrument that
/// turns "the AI pilot feels twitchy" into numbers, so the fix chain (P1-P6) is
/// measured instead of eyeballed. A <b>pure observer</b> — it runs battles and
/// samples the pilots' command channels, it changes nothing, so the golden
/// fingerprint does not move (a moved golden here is a leak).
/// <para>The metrics (per the plan): CRR (TurnCommand sign reversals per
/// aircraft-minute), saturation rate (ticks at the |MaxTurn| rail — the
/// limit-cycle symptom), throttle/AB toggle rate, state-transition rate, two
/// jitter metrics — <b>lead jitter</b> (RMS tick-to-tick movement of a
/// harness-computed intercept point, the raw lead arithmetic off the public
/// contact estimates — the <i>input</i>-side symptom, the L3 noise amplification
/// made visible) and, since P3, <b>setpoint jitter</b> (the same RMS over the
/// <i>filtered</i> setpoint the pilot actually chases — <c>Pilot.LastInterceptPoint</c>,
/// sampled on the tick it was computed) — and the G-LOC rate (blackouts per battle /
/// per 100 aircraft-minutes, counted from the sim's own events — the felt metric the
/// G-LOC probe established). Everything is a pure function of the seeded battle: same
/// seed => same numbers, on every platform.</para>
/// </summary>
internal static class PilotTwitchMeter
{
    private const double Tick = 0.1; // sim seconds per tick, matches the terminal
    private const double ReversalEpsilon = 0.05; // rad/s — near-zero chatter is not twitch
    private const double ThrottleJump = 0.1; // a throttle change this large is a "toggle"

    /// <summary>One aircraft's sampled twitch state across a battle.</summary>
    private sealed class AcSample
    {
        public long Ticks;
        public double? PrevCmd;
        public double? PrevThrottle;
        public bool PrevAb;
        public PilotState? PrevState;
        public Vec3? PrevLead;
        public int? PrevTargetId;
        // P3: the output-side pair - the pilot's actual chased setpoint (the filtered
        // intercept solution) and the target it belonged to; a skipped tick (no
        // computation: evade, maneuver, RTB) resets both, so only consecutive
        // samples of a continuous hold count - the same contract as the lead pair.
        public Vec3? PrevSetpoint;
        public int? PrevSetpointTargetId;
        public long Reversals;
        public long Saturated;
        public long Toggles;
        public long StateChanges;
        // P4 instrumentation: the target-churn leg - the last non-null TargetId the pilot
        // held and the count of net changes away from it (a direct X->Y swap, or a reform
        // excursion X->null->Y; an acquisition from nothing is the first target, not a
        // switch). The decision-boundary chatter's other half: the state-transition metric
        // sees the Attack<->Reform flips, this sees whether the pilot commits to a
        // *different* target each time.
        public int? LastTargetId;
        public long TargetSwitches;
        public double LeadSumSq;
        public long LeadSamples;
        public double SetpointSumSq;
        public long SetpointSamples;
    }

    /// <summary>The meter's output: one row of numbers per measurement run.</summary>
    internal sealed record Report(
        int Seeds,
        int TicksRun,
        double SimSeconds,
        int AircraftSampled,
        double AircraftMinutes,
        double Crr,
        double SaturationPct,
        double ThrottleAbTogglesPerMin,
        double StateTransitionsPerMin,
        double TargetSwitchesPerMin,
        double LeadJitterRmsMs,
        double SetpointJitterRmsMs,
        int GlocBlackouts,
        double GlocPer100AircraftMin);

    /// <summary>
    /// Measure the twitch across <paramref name="seeds"/> battles of the canonical
    /// Modern matchup (<see cref="Scenarios.ModernBattle"/>, the F16vMig29 canary
    /// family), each up to <paramref name="ticks"/> ticks.
    /// </summary>
    internal static Report Measure(
        IReadOnlyDictionary<string, AircraftModel> roster,
        MissileCatalog missiles,
        int[] seeds,
        int ticks)
    {
        var totals = new AcSample();
        var aircraftSeen = 0;
        var gloc = 0;
        var ticksRun = 0;

        foreach (var seed in seeds)
        {
            var sim = Scenarios.ModernBattle(roster, seed)
                .WithMissileCatalog(missiles)
                .Build();

            var perAc = new Dictionary<int, AcSample>();
            for (var t = 0; t < ticks && !sim.BattleOver; t++)
            {
                sim.Tick(Tick);
                ticksRun++;

                foreach (var a in sim.Aircraft)
                {
                    if (!a.Alive || a.Landed) continue;
                    var p = sim.GetPilot(a.Id);
                    if (p is null) continue;
                    if (!perAc.TryGetValue(a.Id, out var s))
                    {
                        s = new AcSample();
                        perAc[a.Id] = s;
                    }

                    s.Ticks++;

                    // CRR + saturation: the command channel itself.
                    var cmd = p.TurnCommand;
                    if (Math.Abs(cmd) >= Pilot.MaxTurn * 0.999) s.Saturated++;
                    if (s.PrevCmd is double pc &&
                        Math.Abs(pc) >= ReversalEpsilon && Math.Abs(cmd) >= ReversalEpsilon &&
                        Math.Sign(pc) != Math.Sign(cmd))
                        s.Reversals++;
                    s.PrevCmd = cmd;

                    // Throttle/AB toggles: the bang-bang boundaries, counted.
                    if (s.PrevThrottle is double pt &&
                        (Math.Abs(a.Throttle - pt) >= ThrottleJump || a.Afterburner != s.PrevAb))
                        s.Toggles++;
                    s.PrevThrottle = a.Throttle;
                    s.PrevAb = a.Afterburner;

                    // State transitions.
                    if (s.PrevState is PilotState ps && ps != p.State) s.StateChanges++;
                    s.PrevState = p.State;

                    // Target switches (P4): net changes of the committed target.
                    if (p.TargetId is int ttid)
                    {
                        if (s.LastTargetId is int last && last != ttid) s.TargetSwitches++;
                        s.LastTargetId = ttid;
                    }

                    // Lead jitter: the harness-side raw lead arithmetic (the pre-P3
                    // solution, own speed + half target speed, off the public contact
                    // estimates), sampled while the target is held continuously. It
                    // measures the input-side noise, not the pilot's filtered chase.
                    if (p.TargetId is int tid)
                    {
                        var contact = a.Contacts.FirstOrDefault(c => c.TargetId == tid);
                        if (contact is not null)
                        {
                            var lead = LeadPoint(contact, a);
                            if (s.PrevLead is Vec3 pl && s.PrevTargetId == tid)
                            {
                                var moveMs = (lead - pl).Length / Tick; // m per tick -> m/s
                                s.LeadSumSq += moveMs * moveMs;
                                s.LeadSamples++;
                            }
                            s.PrevLead = lead;
                            s.PrevTargetId = tid;
                        }
                        else
                        {
                            s.PrevLead = null;
                            s.PrevTargetId = null;
                        }
                    }
                    else
                    {
                        s.PrevLead = null;
                        s.PrevTargetId = null;
                    }

                    // Setpoint jitter (P3): the pilot's actual chased setpoint - the
                    // filtered intercept solution (Pilot.LastInterceptPoint), sampled
                    // only on the tick it was computed (the stamp), while the target is
                    // held continuously. The lead metric above measures the input side
                    // (the raw lead arithmetic over the track); this measures the output
                    // side - what the controller actually chases after the low-pass.
                    if (p.TargetId is int sid &&
                        p.LastInterceptTick == sim.TickCount &&
                        p.LastInterceptPoint is Vec3 sp)
                    {
                        if (s.PrevSetpoint is Vec3 prevSp && s.PrevSetpointTargetId == sid)
                        {
                            var moveMs = (sp - prevSp).Length / Tick; // m per tick -> m/s
                            s.SetpointSumSq += moveMs * moveMs;
                            s.SetpointSamples++;
                        }
                        s.PrevSetpoint = sp;
                        s.PrevSetpointTargetId = sid;
                    }
                    else
                    {
                        s.PrevSetpoint = null;
                        s.PrevSetpointTargetId = null;
                    }
                }
            }

            foreach (var s in perAc.Values)
            {
                totals.Ticks += s.Ticks;
                totals.Reversals += s.Reversals;
                totals.Saturated += s.Saturated;
                totals.Toggles += s.Toggles;
                totals.StateChanges += s.StateChanges;
                totals.TargetSwitches += s.TargetSwitches;
                totals.LeadSumSq += s.LeadSumSq;
                totals.LeadSamples += s.LeadSamples;
                totals.SetpointSumSq += s.SetpointSumSq;
                totals.SetpointSamples += s.SetpointSamples;
            }
            aircraftSeen += perAc.Count;

            gloc += sim.Events.Count(e => e.Message.Contains("blacks out (G-LOC)", StringComparison.Ordinal));
        }

        var aircraftMinutes = totals.Ticks * Tick / 60.0;
        var leadRms = totals.LeadSamples > 0 ? Math.Sqrt(totals.LeadSumSq / totals.LeadSamples) : 0.0;
        var setpointRms = totals.SetpointSamples > 0
            ? Math.Sqrt(totals.SetpointSumSq / totals.SetpointSamples)
            : 0.0;
        return new Report(
            Seeds: seeds.Length,
            TicksRun: ticksRun,
            SimSeconds: ticksRun * Tick,
            AircraftSampled: aircraftSeen,
            AircraftMinutes: aircraftMinutes,
            Crr: aircraftMinutes > 0 ? totals.Reversals / aircraftMinutes : 0.0,
            SaturationPct: totals.Ticks > 0 ? 100.0 * totals.Saturated / totals.Ticks : 0.0,
            ThrottleAbTogglesPerMin: aircraftMinutes > 0 ? totals.Toggles / aircraftMinutes : 0.0,
            StateTransitionsPerMin: aircraftMinutes > 0 ? totals.StateChanges / aircraftMinutes : 0.0,
            TargetSwitchesPerMin: aircraftMinutes > 0 ? totals.TargetSwitches / aircraftMinutes : 0.0,
            LeadJitterRmsMs: leadRms,
            SetpointJitterRmsMs: setpointRms,
            GlocBlackouts: gloc,
            GlocPer100AircraftMin: aircraftMinutes > 0 ? 100.0 * gloc / aircraftMinutes : 0.0);
    }

    /// <summary>The harness-side raw lead arithmetic (the pre-P3
    /// <c>Pilot.InterceptPoint</c> solution) rebuilt from the public contact estimates:
    /// the <i>input</i>-side symptom — how much the raw lead computation amplifies the
    /// track's residual noise. The pilot's low-passes (solution and target velocity) live
    /// in the pilot, so this reconstruction does not see them; the setpoint-jitter metric
    /// below measures the <i>output</i> side (the setpoint the controller actually
    /// chases).</summary>
    private static Vec3 LeadPoint(Contact c, Aircraft a)
    {
        var dist = (c.EstimatedPosition - a.Pos).Length;
        var closing = Math.Max(100, a.Speed + c.EstimatedVelocity.Length * 0.5);
        var tGo = dist / closing;
        return c.EstimatedPosition + c.EstimatedVelocity * tGo;
    }
}
using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// Scale guard for the 100-aircraft battle (Phase 5): a per-tick time budget and a
/// determinism check at scale. The scenario is 25 Fencer squadrons of four (13 Blue /
/// 12 Red) spread along a diagonal on the 40 km modern map, all engaging the center -
/// no ground units or ships, so the cost is purely the air-to-air O(N^2) sensor pass
/// that the scale pass targeted.
/// </summary>
public class ScaleBenchmarkTests
{
    private const double Tick = 0.1; // sim seconds per tick, matches the terminal

    /// <summary>
    /// 100 Fencers (25 squadrons x 4, 13 Blue / 12 Red) on a diagonal, all engaging the
    /// center. No ground/ship deployment: the benchmark isolates the air-to-air scale.
    /// </summary>
    private static Scenario Hundred(int seed)
    {
        var center = new Vec3(20_000, 20_000, 9_000);
        var squadrons = new List<SquadronSpec>();
        for (var i = 0; i < 25; i++)
        {
            var blue = i < 13; // 13 Blue + 12 Red squadrons of four = 52 / 48 = 100
            var faction = blue ? Faction.Blue : Faction.Red;
            var idx = blue ? i : i - 13;
            var x = faction == Faction.Blue ? 3_000 + idx * 400 : 37_000 - idx * 400;
            var y = faction == Faction.Blue ? 3_000 + idx * 400 : 37_000 - idx * 400;
            squadrons.Add(new SquadronSpec
            {
                Name = $"{(blue ? "B" : "R")}{i}",
                Faction = faction,
                Model = TestData.Fencer(),
                Loadout = new Loadout(gunAmmo: 600).WithMissile(MissileTypes.Ir, 4),
                Start = new Vec3(x, y, 8_000 + (i % 3) * 1_000),
                Order = new SquadronOrder { Kind = OrderKind.Engage, Point = center },
                Skill = 0.55,
                Count = 4,
            });
        }
        return new Scenario
        {
            Name = "Hundred",
            Era = Era.Modern,
            Weather = Weather.Clear(),
            Seed = seed,
            Squadrons = squadrons,
        };
    }

    [Fact]
    public void Hundred_Aircraft_Stays_Within_The_Per_Tick_Time_Budget()
    {
        var sim = Hundred(42).Build();
        Assert.Equal(100, sim.Aircraft.Count);

        // Warm up (JIT, dictionary growth, first-contact track convergence) so the
        // budget measures steady-state cost, not one-time setup.
        for (var i = 0; i < 200; i++)
            sim.Tick(Tick);

        const int measured = 2_000; // 200 s of sim time
        // The full suite runs the CPU-bound 100-seed matrices in parallel with this
        // class, so a single wall-clock sample can be inflated by contention (a clean
        // ~8 ms/tick reading became 15.6 ms/tick under a busy scheduler). Retry up to
        // three times and use the *best* sample: wall-clock only overestimates, so the
        // minimum is the honest cost - a genuine regression (16.5 ms/tick) fails every
        // run, while a transient spike does not. Uncontended, the first run passes and
        // the loop exits.
        const int maxRuns = 3;
        var best = double.MaxValue;
        for (var run = 0; run < maxRuns; run++)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < measured; i++)
                sim.Tick(Tick);
            sw.Stop();
            best = Math.Min(best, sw.Elapsed.TotalMilliseconds / measured);
            if (best < 15.0) break;
        }

        // Budget: 15 ms/tick. The optimized tick measures ~8 ms/tick on the dev machine
        // (the T2/T3 sensor and EW depth grew the Phase-5 baseline of 3.6, and the T4.1(b)
        // gate's memoized two-body integration adds ~0.5 ms/tick - the search runs on a
        // coarse step and only on a cache miss, ~5% of calls). This is a ~1.8x margin
        // against the current implementation - enough to absorb a slower box, tight enough
        // to catch a regression to the pre-Phase-5 cost (16.5 ms/tick, which would fail).
        var perTick = best;
        Assert.True(perTick < 15.0,
            $"100-aircraft tick took {perTick:F2} ms; budget is 15 ms/tick " +
            "(the pre-Phase-5 scale pass measured 16.5 ms/tick on this scenario)");
    }

    /// <summary>
    /// The roadmap's sustained scale run (T3.4(c)): 100 aircraft x 10k ticks under a
    /// per-tick budget. Longer than the 2000-tick benchmark above, so it is a Slow test
    /// (full suite / CI only). It catches what the short run can't: a *sustained*
    /// slowdown over 1000 s of sim time - e.g. memory growth or GC pressure that creeps
    /// the per-tick cost up as tracks and projectiles accumulate. The scenario is a
    /// dense stalemate (98 of 100 still flying at the cap), so all 10k ticks are real
    /// work, not post-battle no-ops.
    /// </summary>
    [Fact]
    [Trait("Category", "Slow")]
    public void Hundred_Aircraft_Ten_Thousand_Ticks_Stays_Within_The_Budget()
    {
        var sim = Hundred(42).Build();
        Assert.Equal(100, sim.Aircraft.Count);

        // Warm up (JIT, dictionary growth, first-contact track convergence) so the budget
        // measures steady-state cost, not one-time setup.
        for (var i = 0; i < 500; i++)
            sim.Tick(Tick);

        const int measured = 10_000; // 1000 s of sim time
        // As in the short benchmark: the full suite runs this alongside the CPU-bound
        // matrices, so retry once on an over-budget sample and use the best (a sustained
        // regression fails both runs; a scheduling spike does not). Uncontended, the first
        // run passes and the loop exits.
        const int maxRuns = 2;
        var best = double.MaxValue;
        for (var run = 0; run < maxRuns; run++)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < measured; i++)
                sim.Tick(Tick);
            sw.Stop();
            best = Math.Min(best, sw.Elapsed.TotalMilliseconds / measured);
            if (best < 15.0) break;
        }

        // Budget: 15 ms/tick average (consistent with the per-tick benchmark above). The
        // sustained 10k-tick run measures ~8.5 ms/tick on the dev machine (a little above
        // the short run's ~8 - more missiles in flight and longer track history), so this
        // is a ~1.7x margin: enough to absorb a slow CI box, tight enough to catch a
        // regression to the pre-Phase-5 cost (16.5 ms/tick) or a long-run slowdown.
        var perTick = best;
        Assert.True(perTick < 15.0,
            $"100-aircraft 10k-tick run averaged {perTick:F2} ms/tick " +
            $"(total {best * measured / 1000.0:F0} s); budget is 15 ms/tick " +
            "(the pre-Phase-5 scale pass measured 16.5 ms/tick, which would fail)");
    }

    [Fact]
    public void Hundred_Aircraft_Is_Deterministic()
    {
        const int seed = 42;
        const int ticks = 500; // 50 s of sim time

        var a = Hundred(seed).Build();
        var b = Hundred(seed).Build();
        for (var i = 0; i < ticks; i++)
        {
            a.Tick(Tick);
            b.Tick(Tick);
        }

        Assert.Equal(a.Aircraft.Count, b.Aircraft.Count);
        for (var i = 0; i < a.Aircraft.Count; i++)
        {
            var pa = a.Aircraft[i].Pos;
            var pb = b.Aircraft[i].Pos;
            Assert.Equal(pa.X, pb.X, 9);
            Assert.Equal(pa.Y, pb.Y, 9);
            Assert.Equal(pa.Z, pb.Z, 9);
            Assert.Equal(a.Aircraft[i].Alive, b.Aircraft[i].Alive);
        }

        // Also compare the weapon path and event log at scale (no ground/ships in this
        // scenario, so missiles + bullets + events are the non-trivial extra state).
        Assert.Equal(a.Missiles.Count, b.Missiles.Count);
        for (var i = 0; i < a.Missiles.Count; i++)
        {
            Assert.Equal(a.Missiles[i].Pos.X, b.Missiles[i].Pos.X, 9);
            Assert.Equal(a.Missiles[i].State, b.Missiles[i].State);
        }
        Assert.Equal(a.Bullets.Count, b.Bullets.Count);
        for (var i = 0; i < a.Bullets.Count; i++)
            Assert.Equal(a.Bullets[i].Pos.X, b.Bullets[i].Pos.X, 9);
        Assert.Equal(a.Events.Count, b.Events.Count);
        for (var i = 0; i < a.Events.Count; i++)
        {
            Assert.Equal(a.Events[i].Type, b.Events[i].Type);
            Assert.Equal(a.Events[i].Message, b.Events[i].Message);
        }
    }
}

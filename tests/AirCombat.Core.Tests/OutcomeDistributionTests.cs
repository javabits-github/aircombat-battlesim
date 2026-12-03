using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Validation;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.4(d): outcome-distribution canaries for the canonical matchups — 100 seeds each,
/// kill ratio in a band. The F-16 vs MiG-29 is the first (the matchup corrected by
/// T3.4(d1)); the other canonical matchups (Spitfire vs Bf 109, F-22 vs Su-35) follow
/// with the T3.5 validation harness. Each seed's outcome is deterministic (the unit-(b)
/// golden pins same-seed ⇒ same battle, across platforms), so the 100-seed aggregate is
/// a *fixed* number: the bands are not statistical tolerances but regression headroom
/// around the measured baseline — wide enough to absorb legitimate model evolution,
/// tight enough to catch the balance erasing or flipping.
/// </summary>
public class OutcomeDistributionTests
{
    private const double Tick = 0.1;

    [Fact, Trait("Category", "Slow")]
    public void F16_Vs_Mig29_The_F16_Has_A_Decisive_Lethality_Edge()
    {
        // The canonical modern matchup: F-16 (Blue) vs MiG-29 (Red), 8v8 on the modern
        // 400 km box, both sides engaging the center. The F-16's advantages: longer radar
        // range (first shot), data link, and a fire-and-forget active (AIM-120D) against
        // the MiG-29's lock-dependent semi-active R-27 (T3.4(d1): the R-27's seeker goes
        // blind when the F-16 jams/leaves the illumination). Measured baseline (100 seeds,
        // 10k-tick cap): the F-16 destroys 11 and loses 3 (kill ratio 3.67) — a decisive
        // lethality edge; survivors 797/789, near parity because BVR engagements produce
        // few total kills (14 across 1600 aircraft), so the edge shows in lethality —
        // the standard air-combat metric — rather than a wipe.
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();

        const int seeds = 100;
        var maxTicks = CanonicalEngagements.F16vMig29.MaxTicks;

        var blueKills = 0;
        var redKills = 0;
        for (var seed = 0; seed < seeds; seed++)
        {
            // The shared canonical definition (T3.5a) reproduces this test's former inline
            // builder exactly, so the 100-seed baseline is unchanged.
            var sim = CanonicalEngagements.F16vMig29.CreateScenario(roster, catalog, 1000 + seed).Build();
            for (var i = 0; i < maxTicks && !sim.BattleOver; i++)
                sim.Tick(Tick);
            blueKills += sim.Aircraft.Count(a => a.Faction == Faction.Red && !a.Alive);   // destroyed by Blue
            redKills += sim.Aircraft.Count(a => a.Faction == Faction.Blue && !a.Alive);   // destroyed by Red
        }

        var blueRate = blueKills / (double)seeds;
        var redRate = redKills / (double)seeds;

        // The F-16 stays lethal (baseline 0.11 kills/battle; ~2.7× headroom each way)…
        Assert.True(blueRate >= 0.04 && blueRate <= 0.30,
            $"the F-16's kill rate moved out of band: {blueRate:F3} kills/battle (baseline 0.11)");
        // …the MiG-29 stays the weaker shooter (baseline 0.03; 5× headroom)…
        Assert.True(redRate >= 0.0 && redRate <= 0.15,
            $"the MiG-29's kill rate moved out of band: {redRate:F3} kills/battle (baseline 0.03)");
        // …and the edge is decisive and directional: the F-16 destroys at least as many
        // as the MiG-29 (never loses the matchup), and the kill ratio stays in its band.
        Assert.True(blueKills >= redKills,
            $"the F-16 must not lose the matchup (F-16 destroyed {blueKills}, MiG-29 destroyed {redKills})");
        // The kill ratio (F-16 kills / MiG-29 kills) is the decisive-edge metric. Baseline
        // 3.67; the lower bound of 2.0 is the "decisive" threshold — a ratio below it means
        // the F-16's edge has eroded to a coin-flip. (No upper bound: a more lopsided F-16
        // win is not a regression. When the MiG-29 scores zero the ratio is unbounded and
        // trivially in band; the >= check above still pins the direction.)
        var killRatio = redKills == 0
            ? (blueKills > 0 ? double.PositiveInfinity : 1.0)
            : blueKills / (double)redKills;
        Assert.True(killRatio >= 2.0,
            $"the F-16/MiG-29 kill ratio fell below the decisive threshold of 2.0: {killRatio:F2} " +
            $"(F-16 destroyed {blueKills}, MiG-29 destroyed {redKills}; baseline 3.67)");
    }
}

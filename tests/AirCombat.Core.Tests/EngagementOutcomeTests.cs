using AirCombat.Core.Air;
using AirCombat.Core.Validation;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.5(c): the per-battle outcome metric (<see cref="EngagementOutcome"/>). The first
/// draft of the file had two bugs the 100-seed measurement exposed: the victims were
/// tallied as the killer's side (a faction swap — F-16vMiG-29 came back 3/11 instead of
/// the d2 baseline's 11/3), and the per-weapon tuples were mutated as local copies and
/// never written back to the dictionary (every Pk read zero). These pin the accounting
/// invariants on the fast WWII engagement.
/// </summary>
public class EngagementOutcomeTests
{
    private const double Tick = 0.1;

    /// <summary>Run one WWII dogfight (the fast 20 km box) to completion and compute its outcome.</summary>
    private static EngagementOutcome RunOne(int seed)
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();
        var sim = CanonicalEngagements.SpitfirevBf109.CreateScenario(roster, catalog, seed).Build();
        for (var i = 0; i < CanonicalEngagements.SpitfirevBf109.MaxTicks && !sim.BattleOver; i++)
            sim.Tick(Tick);
        return EngagementOutcome.FromSimulation(CanonicalEngagements.SpitfirevBf109.Name, seed, sim);
    }

    [Fact]
    public void The_Loss_Accounting_Balances_Per_Faction()
    {
        // Every aircraft ends up flying, landed, or lost; a loss is either destroyed by
        // the other side or a crash (terrain). The identity per faction:
        //   perSide - flying - landed == enemyKills + ownCrashes
        // The faction swap violated exactly this (it put the victims on the killer's side).
        var perSide = CanonicalEngagements.SpitfirevBf109.AircraftPerSide;
        for (var seed = 1000; seed < 1003; seed++)
        {
            var o = RunOne(seed);
            Assert.True(perSide - o.BlueFlying - o.BlueLanded == o.RedKills + o.BlueCrashes,
                $"seed {seed}: Blue accounting — {perSide} - {o.BlueFlying} flying - {o.BlueLanded} landed " +
                $"!= {o.RedKills} kills by Red + {o.BlueCrashes} crashes");
            Assert.True(perSide - o.RedFlying - o.RedLanded == o.BlueKills + o.RedCrashes,
                $"seed {seed}: Red accounting — {perSide} - {o.RedFlying} flying - {o.RedLanded} landed " +
                $"!= {o.BlueKills} kills by Blue + {o.RedCrashes} crashes");
        }
    }

    [Fact]
    public void The_Weapon_Tallies_Come_From_The_Shot_Records()
    {
        var o = RunOne(1000);

        // A guns-only WWII dogfight (both sides converge on the center) always fires gun
        // rounds — and the tallies must come from the shot records, not from the loadout.
        Assert.True(o.Weapons.TryGetValue("gun", out var gun) && gun.Shots > 0,
            "a guns-only dogfight must have fired gun rounds (the shot records feed the Pk)");

        foreach (var (name, w) in o.Weapons)
        {
            Assert.True(w.Kills <= w.Shots, $"{name}: more kills ({w.Kills}) than shots ({w.Shots})");
            Assert.InRange(w.Pk, 0.0, 1.0);
        }

        // Every kill shot names a victim, so the per-weapon kill total covers every
        // (unique-victim) kill at least once (overkill can only widen the gap).
        Assert.True(o.Weapons.Values.Sum(w => w.Kills) >= o.TotalKills,
            $"per-weapon kills ({o.Weapons.Values.Sum(w => w.Kills)}) < total kills ({o.TotalKills})");
    }
}

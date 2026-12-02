using AirCombat.Core.Air;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.2(c): SEAD actually happens in the modern canary battle. The F-15EX (the natural SEAD
/// platform) detects the enemy's radiating ground emitters with its own radar — which works
/// even while it jams, because its jamming blinds the <i>ground</i> radar to it, not the
/// reverse — and fires anti-radiation missiles at them, suppressing the enemy's air defenses.
///
/// This is a Slow full-battle canary (it runs the whole 10k-tick battle) that pins the
/// headline feature: at least one ARM is launched and at least one ground emitter is
/// destroyed. In the modern battle the only weapons that target ground units are ARMs (the
/// air-to-air missiles and guns target aircraft), so a destroyed ground unit is an ARM kill.
/// </summary>
public class SeadBattleTests
{
    private const double Tick = 0.1;

    [Fact, Trait("Category", "Slow")]
    public void Sead_Happens_In_The_Modern_Battle()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var sim = Scenarios.ModernBattle(roster).WithMissileCatalog(TestData.MissileCatalog()).Build();

        for (var i = 0; i < 10_000 && !sim.BattleOver; i++)
            sim.Tick(Tick);

        var armLaunches = sim.Events.Count(e => e.Type == SimEventType.Launch && e.Message.Contains("launches ARM"));
        var armGroundHits = sim.Events.Count(e => e.Type == SimEventType.Hit && e.Message.StartsWith("ARM hit"));
        var groundUnitsDestroyed = sim.GroundUnits.Count(g => !g.Alive);

        Assert.True(armLaunches > 0,
            $"SEAD: expected at least one ARM launch in the modern battle (got {armLaunches})");
        Assert.True(armGroundHits > 0,
            $"SEAD: expected at least one ARM to hit a ground emitter (got {armGroundHits})");
        Assert.True(groundUnitsDestroyed > 0,
            $"SEAD: expected at least one ground emitter destroyed (got {groundUnitsDestroyed})");
    }
}

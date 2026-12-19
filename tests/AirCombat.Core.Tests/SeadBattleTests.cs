using AirCombat.Core.Air;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.2(c): SEAD actually happens in the modern canary battle. The F-15EX (the natural SEAD
/// platform) detects the enemy's radiating ground emitters with its own radar - which works
/// even while it jams, because its jamming blinds the <i>ground</i> radar to it, not the
/// reverse - and fires anti-radiation missiles at them, suppressing the enemy's air defenses.
///
/// This is a Slow full-battle canary (it runs the whole 10k-tick battle) that pins the
/// headline feature: at least one ARM is launched and at least one ground emitter is
/// destroyed. In the modern battle the only weapons that target ground units are ARMs (the
/// air-to-air missiles and guns target aircraft), so a destroyed ground unit is an ARM kill.
/// The seeker mechanism itself (emitter selection, home-on-radiation, re-selection) is
/// pinned in isolation by <see cref="AntiRadiationTests"/>; this canary pins the
/// battle-level end-to-end chain - detect -> launch -> seek -> fuze -> damage -> destroy.
///
/// <para>The seed is intentionally pinned (like <c>WeaponCanaryTests</c> and the
/// determinism golden), because a SEAD <i>kill</i> is a stochastic stack: a battle fields
/// only the F-15EX/Su-30SM loadouts' ARMs (4 + 4 = 8), each ARM's terminal Pk roll is a
/// draw, and destroying an emitter takes two hits on it (the fuze damage 0.5-0.9 against
/// integrity 1.0), so whether a given battle completes a kill rides on the seed's draws.
/// Re-pinned 2026-12-08 for T4.3(d): the notch reshaped the canonical default-seed battle
/// - the Su-30SMs die in the merged fight still carrying their ARMs (under T4.3(c) they
/// fired at ~452-493 s and survived), and the F-15EXs' ARM hits on the default seed fell
/// 2->1 - so the default seed no longer destroys an emitter (it still launches and hits:
/// the Red SAM Battery is left at integrity 0.116). Seed 1002 is a battle where the full
/// chain resolves on both sides (all 8 ARMs launch, 4 hit, both SAM batteries destroyed).
/// The mechanism is unchanged; a model change that moves the RNG stream can re-pin this
/// seed again (re-pin on a failure, like the determinism golden).</para>
///
/// <para>Re-pinned 2026-12-18 for the FL400 G-LOC fix: the modern scenario now deploys at
/// 12,000/13,000 m, and the saturated-override turn cap + the output chokepoint bound the
/// high-G regime the 8-10 km fight never reached - wherever they bind, the trajectory moves
/// and the RNG stream with it (this remark's documented case). Seed 1002's battle reshuffled
/// to 8 ARM launches but 0 ground hits: a tail draw, not a broken chain (the per-shot
/// terminal Pk is low - most seeds land ~1 hit per 8 launches - so 0/8 is within normal
/// scatter; a 9-seed probe reads 7/9 completing the kill). Seed 1006 is the re-pin: the
/// chain resolves on the Blue side (all 6 launches are F-15EX AGM-88s, 2 hit, the Red SAM
/// Battery and Red Early Warning destroyed). The mechanism is unchanged.</para>
/// </summary>
public class SeadBattleTests
{
    private const double Tick = 0.1;

    /// <summary>The pinned battle seed - see the class remark for the T4.3(d) and the
    /// FL400 G-LOC re-pins.</summary>
    private const int Seed = 1006;

    [Fact, Trait("Category", "Slow")]
    public void Sead_Happens_In_The_Modern_Battle()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var sim = Scenarios.ModernBattle(roster, Seed).WithMissileCatalog(TestData.MissileCatalog()).Build();

        for (var i = 0; i < 10_000 && !sim.BattleOver; i++)
            sim.Tick(Tick);

        var armLaunches = sim.Events.Count(e => e.Type == SimEventType.Launch
            && (e.Message.Contains("launches AGM-88") || e.Message.Contains("launches Kh-31P")));
        var armGroundHits = sim.Events.Count(e => e.Type == SimEventType.Hit
            && (e.Message.StartsWith("AGM-88") || e.Message.StartsWith("Kh-31P"))
            && e.Message.Contains(" hit "));
        var groundUnitsDestroyed = sim.GroundUnits.Count(g => !g.Alive);

        Assert.True(armLaunches > 0,
            $"SEAD: expected at least one ARM launch in the modern battle (got {armLaunches})");
        Assert.True(armGroundHits > 0,
            $"SEAD: expected at least one ARM to hit a ground emitter (got {armGroundHits})");
        Assert.True(groundUnitsDestroyed > 0,
            $"SEAD: expected at least one ground emitter destroyed (got {groundUnitsDestroyed})");
    }
}

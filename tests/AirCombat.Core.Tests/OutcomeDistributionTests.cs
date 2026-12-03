using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Validation;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.5(e): the validation matrix as a Slow canary — the three canonical matchups, 100
/// seeds each (base 1000 — the T3.4(d2) canary's seed range), the aggregate checked
/// against the shared <see cref="ValidationBands"/> (the single source of truth, also
/// used by the terminal's <c>--validate</c>). The d2 canary's F-16vMiG-29 bands moved
/// into <c>ValidationBands</c> in unit (c); the other two matchups get their bands from
/// the same 100-seed measurement. Each seed's battle is deterministic (the unit-(b)
/// golden pins same-seed ⇒ same battle, across platforms), so the 100-seed aggregate is
/// a *fixed* number: the bands are regression headroom around the measured baseline, not
/// statistical tolerances. Setup, baselines, historical expectations, and bands:
/// <c>docs/validation.md</c>.
/// </summary>
public class OutcomeDistributionTests
{
    [Fact, Trait("Category", "Slow")]
    public void F16_Vs_Mig29_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.F16vMig29);

    [Fact, Trait("Category", "Slow")]
    public void Spitfire_Vs_Bf109_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.SpitfirevBf109);

    [Fact, Trait("Category", "Slow")]
    public void F22_Vs_Su35_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.F22vSu35);

    /// <summary>
    /// Run the engagement over the documented 100-seed baseline and assert the aggregate
    /// is inside every one of its bands. The failure message reports each violated band
    /// (the "deltas" of the roadmap spec) so a regression names itself.
    /// </summary>
    private static void Assert_InBand(CanonicalEngagement engagement)
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();

        var aggregate = ValidationMatrix.Run(engagement, roster, catalog, ValidationMatrix.DefaultSeeds);
        var failed = ValidationMatrix.Check(aggregate).Where(c => !c.Pass).Select(c => c.Describe()).ToList();

        Assert.True(failed.Count == 0,
            $"{engagement.Name} ({aggregate.Seeds} seeds) is out of band — kills {aggregate.BlueKills} vs " +
            $"{aggregate.RedKills}, ratio {aggregate.KillRatio:0.##}: " + string.Join("; ", failed));
    }
}

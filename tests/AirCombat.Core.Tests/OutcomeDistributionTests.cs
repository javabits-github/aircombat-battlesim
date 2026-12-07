using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Validation;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.5(e): the validation matrix as a Slow canary — the three canonical matchups, 100
/// seeds each (base 1000 — the T3.4(d2) canary's seed range). Each seed's battle is
/// deterministic (the unit-(b) golden pins same-seed ⇒ same battle, across platforms), so
/// the 100-seed aggregate is a *fixed* number. Two references are checked against it
/// (T4.1e split them): the <b>regression guard</b> (<see cref="ValidationBands"/> — the
/// measured-baseline bands; a value outside one is a regression against the current
/// baseline) and the <b>external anchors</b> (<see cref="ExternalAnchorCatalog"/> — the
/// published/historical ranges; a value outside one is a model gap to close, the Tier 4
/// exit criterion). The canary asserts the guard passes and pins the *current* anchor
/// gap exactly: the modern-missile Pk anchors fail (the measured per-shot Pk,
/// 0–0.033 after T4.2(a), sit an order of magnitude or more below the published
/// 0.3–0.8, and the R-27 / the F16vMig29 R-73 / the F22vSu35 R-73 have zero kills —
/// the T4.3 work), and every other anchor passes. If T4.3 closes the gap, the pin
/// fails on purpose: update the expected set and the docs.
/// Setup, baselines, anchors, and citations: <c>docs/validation.md</c>.
/// </summary>
public class OutcomeDistributionTests
{
    [Fact, Trait("Category", "Slow")]
    public void F16_Vs_Mig29_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.F16vMig29,
            ["Anchor Pk (AIM-120D)", "Anchor Pk (AIM-9X)", "Anchor Pk (R-27)", "Anchor Pk (R-73)"]);

    [Fact, Trait("Category", "Slow")]
    public void Spitfire_Vs_Bf109_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.SpitfirevBf109, []);

    [Fact, Trait("Category", "Slow")]
    public void F22_Vs_Su35_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.F22vSu35,
            ["Anchor Pk (AIM-120D)", "Anchor Pk (AIM-9X)", "Anchor Pk (R-77)", "Anchor Pk (R-73)"]);

    /// <summary>
    /// Run the engagement over the documented 100-seed baseline and assert: (1) the
    /// aggregate is inside every regression-guard band (the pre-merge gate — a violation
    /// names itself in the failure message), and (2) the set of failing external anchors
    /// is exactly <paramref name="expectedFailingAnchors"/> (the pinned known gap).
    /// </summary>
    private static void Assert_InBand(CanonicalEngagement engagement, string[] expectedFailingAnchors)
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();

        var aggregate = ValidationMatrix.Run(engagement, roster, catalog, ValidationMatrix.DefaultSeeds);
        var failed = ValidationMatrix.Check(aggregate).Where(c => !c.Pass).Select(c => c.Describe()).ToList();

        Assert.True(failed.Count == 0,
            $"{engagement.Name} ({aggregate.Seeds} seeds) is out of band — kills {aggregate.BlueKills} vs " +
            $"{aggregate.RedKills}, ratio {aggregate.KillRatio:0.##}: " + string.Join("; ", failed));

        var anchorChecks = ValidationMatrix.CheckAnchors(aggregate);
        var failingAnchors = anchorChecks.Where(c => !c.Pass).Select(c => c.Check).OrderBy(n => n).ToArray();
        Assert.True(Enumerable.SequenceEqual(expectedFailingAnchors.OrderBy(n => n), failingAnchors),
            $"the anchor gap changed — expected [{string.Join(", ", expectedFailingAnchors.OrderBy(n => n))}] but " +
            $"found [{string.Join(", ", failingAnchors)}]: if T4.3 closed the gap, update the expected set " +
            $"and docs/validation.md — " + string.Join("; ", anchorChecks.Where(c => !c.Pass).Select(c => c.Describe())));
    }
}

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
/// exit criterion). The canary asserts the guard matches the pinned set and pins the
/// *current* anchor gap exactly.
///
/// <para>After C1 (the weapons-expended RTB + the extended modern cap), the known gaps are:
/// the five F-16vMig29 Pk anchors (AIM-120D 0.05666, AIM-9X 0.06226, R-73 0.02052 — all
/// below the 0.1 floor; R-27 0 kills — below the 0.1 floor; and the gun 0.00518, above the
/// 1/200 ceiling: the F-16's gun is marginally more lethal per round than the published
/// Vietnam-era 20 mm references), the three F-22vSu35 missile Pk anchors (AIM-9X 0.06715,
/// R-73 0.01124, R-77 0.02655 — below the 0.1 floor; the terminal Pk roll against a
/// defending target is the limiter), and the two WWII anchors (the gun Pk 0.00201, above the
/// 1/600 ceiling — the rate-weighted representative round is ~1.2× more lethal per round than
/// the best published WWII figure, arc-crossing dominated; C2 owns it — and the TTFK 56.2 s,
/// below the 1-minute floor, the gun-lethal opening exchanges). Closed: the F-22vSu35
/// AIM-120D anchor (0.10009 ≥ 0.1) and gun anchor (0.00409 ≤ 1/200), and the F-16's
/// kill-ratio anchor (2.46 ≥ 2.0). The guard is clean: the R-27, a dead weapon on the
/// T4.2(b) baseline (828 shots, zero damaging hits), is live — 0 kills in 618 shots, but its
/// gate-reach shots wound a target (the MiG-29's turn is weaker at altitude, so the R-27
/// actually catches up) — so no guard check fails on the unmutated model. The decisive-end
/// gap is closed: C1's weapons-expended RTB + the extended cap end 88/100 F16vMig29 and
/// 46/100 F22vSu35 battles decisively (the re-measured pre-C1 truth was 4/100 and 2/100 —
/// true wipeouts, not the 0 the docs carried forward), and the WWII dogfight stays at
/// 100/100 (not banded — decisive ends are documented in validation.md and the roadmap).
/// If a future unit closes any of these gaps, the pin fails on purpose: update the expected
/// sets and the docs.</para>
/// Setup, baselines, anchors, and citations: <c>docs/validation.md</c>.
/// </summary>
public class OutcomeDistributionTests
{
    [Fact, Trait("Category", "Slow")]
    public void F16_Vs_Mig29_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.F16vMig29,
            ["Anchor Pk (AIM-120D)", "Anchor Pk (AIM-9X)", "Anchor Pk (R-27)", "Anchor Pk (R-73)", "Anchor Pk (gun)"]);

    [Fact, Trait("Category", "Slow")]
    public void Spitfire_Vs_Bf109_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.SpitfirevBf109,
            ["Anchor Pk (gun)", "Anchor median time-to-first-kill"]);

    [Fact, Trait("Category", "Slow")]
    public void F22_Vs_Su35_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.F22vSu35,
            ["Anchor Pk (AIM-9X)", "Anchor Pk (R-73)", "Anchor Pk (R-77)"]);

    /// <summary>
    /// Run the engagement over the documented 100-seed baseline and assert: (1) the set
    /// of failing regression-guard checks is exactly <paramref name="expectedFailingGuards"/>
    /// (the pinned known gaps — empty for a clean baseline), and (2) the set of failing
    /// external anchors is exactly <paramref name="expectedFailingAnchors"/> (the pinned
    /// known gap). A failure names itself in the message.
    /// </summary>
    private static void Assert_InBand(
        CanonicalEngagement engagement,
        string[] expectedFailingAnchors,
        string[]? expectedFailingGuards = null)
    {
        expectedFailingGuards ??= [];

        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();

        var aggregate = ValidationMatrix.Run(engagement, roster, catalog, ValidationMatrix.DefaultSeeds);

        var failedGuardNames = ValidationMatrix.Check(aggregate).Where(c => !c.Pass).Select(c => c.Check).OrderBy(n => n).ToArray();

        Assert.True(Enumerable.SequenceEqual(expectedFailingGuards.OrderBy(n => n), failedGuardNames),
            $"{engagement.Name} ({aggregate.Seeds} seeds) guard set changed — kills {aggregate.BlueKills} vs " +
            $"{aggregate.RedKills}, ratio {aggregate.KillRatio:0.##}: expected [{string.Join(", ", expectedFailingGuards.OrderBy(n => n))}] " +
            $"but found [{string.Join("; ", ValidationMatrix.Check(aggregate).Where(c => !c.Pass).Select(c => c.Describe()))}]: " +
            "if the model legitimately changed, re-derive the bands and update this pin");

        var anchorChecks = ValidationMatrix.CheckAnchors(aggregate);
        var failingAnchors = anchorChecks.Where(c => !c.Pass).Select(c => c.Check).OrderBy(n => n).ToArray();
        Assert.True(Enumerable.SequenceEqual(expectedFailingAnchors.OrderBy(n => n), failingAnchors),
            $"the anchor gap changed — expected [{string.Join(", ", expectedFailingAnchors.OrderBy(n => n))}] but " +
            $"found [{string.Join(", ", failingAnchors)}]: if T4.3 closed the gap, update the expected set " +
            $"and docs/validation.md — " + string.Join("; ", anchorChecks.Where(c => !c.Pass).Select(c => c.Describe())));
    }
}

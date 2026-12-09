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
/// <para>After T4.3(d) (beam/notch evasion — a pilot evading a radar-guided missile
/// flies its line of sight perpendicular and holds it; the gate's defender mirrors the
/// phase) the known gaps are: the eight modern-missile Pk anchors (the measured
/// per-shot Pk, 0–0.026, still sits an order of magnitude below the published
/// 0.3–0.8 — the notch lowered the radar Pk further on both jets, but the terminal Pk
/// roll still fails on most shots), the two modern gun Pk anchors (the modelled 20/30 mm
/// rounds are ~2.2–3× more lethal per round than the best published WWII figure —
/// the anchor's "at most as lethal" premise
/// predates the gun spec), the WWII dogfight's time-to-first-kill anchor
/// (56.2 s, below the 1-minute floor — the gun-lethal opening exchanges), and the WWII
/// dogfight's gun Pk anchor (0.00214, above the 1/600 ceiling: the rate-weighted
/// representative round is ~1.3× more lethal per round than the best published WWII
/// figure — the crude dispersion model is the suspect; Tier-4 territory). The F-16's
/// kill-ratio anchor — the last non-Pk anchor gap of the BVR legs — is *closed*: the
/// notch lowered both sides' radar-missile Pk, the battles leaned on the guns, and the
/// exchange ratio reached 2.05 (was 1.96), over the documented ≥2.0 floor for the first
/// time since T4.2(c) opened the gap. The guard is
/// clean: the R-27, a dead weapon on the T4.2(b) baseline (828 shots, zero damaging
/// hits), is live on the T4.3(d) baseline — 0 kills in 602 shots, but its gate-reach
/// shots wound a target (the MiG-29's turn is weaker at altitude, so the R-27 actually
/// catches up) — so no guard check fails on the unmutated model. Neither jet leg ends a
/// battle decisively inside the cap any more (the Tier-4 decisive-end gap — not banded,
/// documented in validation.md and the roadmap). If a future unit closes any of these
/// gaps, the pin fails on purpose: update the expected sets and the docs.</para>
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
            ["Anchor Pk (AIM-120D)", "Anchor Pk (AIM-9X)", "Anchor Pk (R-77)", "Anchor Pk (R-73)", "Anchor Pk (gun)"]);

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

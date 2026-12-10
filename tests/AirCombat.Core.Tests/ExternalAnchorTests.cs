using AirCombat.Core.Validation;

namespace AirCombat.Core.Tests;

/// <summary>
/// T4.1e: the external anchors — the validation harness's *primary* reference (the
/// published/historical ranges: combat Pk, exchange ratios, time-to-first-kill), against
/// which the measured aggregate is compared by <see cref="ValidationMatrix.CheckAnchors"/>.
/// The check logic is tested against synthetic aggregates (no battle needed); the Slow
/// canary (<c>OutcomeDistributionTests</c>) runs the real 100-seed matrix through both
/// the anchors and the regression guard. The anchor values and their citations are in
/// <c>docs/validation.md</c>.
/// </summary>
public class ExternalAnchorTests
{
    // --- the catalog ------------------------------------------------------------

    [Fact]
    public void The_Catalog_Covers_The_Canonical_Engagements()
    {
        Assert.Equal(CanonicalEngagements.All.Count, ExternalAnchorCatalog.All.Count);
        for (var i = 0; i < CanonicalEngagements.All.Count; i++)
            Assert.Equal(CanonicalEngagements.All[i].Name, ExternalAnchorCatalog.All[i].Engagement);
    }

    [Fact]
    public void Every_Anchor_Is_Well_Formed()
    {
        foreach (var catalog in ExternalAnchorCatalog.All)
        {
            foreach (var (weapon, anchor) in catalog.WeaponPk)
                Assert.True(AnchorIsWellFormed(weapon, anchor), $"{catalog.Engagement} {weapon}");
            if (catalog.KillRatio is { } ratio)
                Assert.True(AnchorIsWellFormed("kill ratio", ratio), $"{catalog.Engagement} kill ratio");
            if (catalog.TimeToFirstKill is { } ttf)
                Assert.True(AnchorIsWellFormed("time-to-first-kill", ttf), $"{catalog.Engagement} ttfk");
        }

        static bool AnchorIsWellFormed(string quantity, Anchor a) =>
            a.Range.Min <= a.Range.Max && !string.IsNullOrWhiteSpace(a.Source);
    }

    // --- the anchor checks --------------------------------------------------------

    private static ExternalAnchors TestAnchors => new()
    {
        Engagement = "F16vMig29",
        WeaponPk = new Dictionary<string, Anchor>
        {
            ["AIM-120D"] = new(new Band { Min = 0.1, Max = 0.8 }, "published SSPK"),
            ["gun"] = new(new Band { Min = 0, Max = 0.002 }, "published rounds-per-kill"),
        },
        KillRatio = new(new Band { Min = 2.0, Max = double.PositiveInfinity }, "documented records"),
        TimeToFirstKill = new(new Band { Min = 400, Max = 1200 }, "convergence bound"),
    };

    [Fact]
    public void A_Pk_Inside_The_Anchor_Passes_And_Outside_Fails()
    {
        var inRange = Aggregate(13, 1) with
        {
            Weapons = new Dictionary<string, WeaponOutcome>
            {
                ["AIM-120D"] = new(812, 90),   // Pk 0.111 — inside [0.1, 0.8]
                ["gun"] = new(43_367, 3),      // Pk 0.00007 — inside [0, 1/200]
            },
        };
        Assert.True(CheckAnchors(inRange, "Anchor Pk (AIM-120D)").Pass);
        Assert.True(CheckAnchors(inRange, "Anchor Pk (gun)").Pass);

        var belowFloor = Aggregate(13, 1) with
        {
            Weapons = new Dictionary<string, WeaponOutcome>
            {
                ["AIM-120D"] = new(1180, 23),  // Pk 0.0195 — the T4.2(b) measured baseline: below the published floor
                ["gun"] = new(89_902, 61),     // Pk 0.00068 — inside [0, 1/200]
            },
        };
        Assert.False(CheckAnchors(belowFloor, "Anchor Pk (AIM-120D)").Pass);
        Assert.True(CheckAnchors(belowFloor, "Anchor Pk (gun)").Pass); // the 0-floor anchor is an at-most bound

        var aboveCeiling = Aggregate(13, 1) with
        {
            Weapons = new Dictionary<string, WeaponOutcome>
            {
                ["AIM-120D"] = new(100, 95),   // Pk 0.95 — above the published ceiling
                ["gun"] = new(43_367, 3),
            },
        };
        Assert.False(CheckAnchors(aboveCeiling, "Anchor Pk (AIM-120D)").Pass);
    }

    [Fact]
    public void A_Never_Fired_Weapon_Fails_A_Positive_Floor_And_Passes_A_Zero_Floor()
    {
        var a = Aggregate(13, 1) with { Weapons = new Dictionary<string, WeaponOutcome>() };
        // The published reference says the missile should kill: a positive floor fails.
        Assert.False(CheckAnchors(a, "Anchor Pk (AIM-120D)").Pass);
        // The gun anchor is an at-most bound (0 floor): nothing fired, nothing to bound.
        Assert.True(CheckAnchors(a, "Anchor Pk (gun)").Pass);
    }

    [Fact]
    public void The_Ratio_Anchor_Bounds_The_Historical_Exchange()
    {
        // Inside: a decisive 13:1 edge for the banded side.
        var inRange = Aggregate(13, 1);
        Assert.True(CheckAnchors(inRange, "Anchor kill ratio").Pass);

        // An unbounded win (Red never killed) is inside a [2, +∞) anchor: the anchor has
        // no ceiling, so a more lopsided win is not a regression.
        var oneSided = Aggregate(13, 0);
        Assert.Equal(double.PositiveInfinity, oneSided.KillRatio);
        Assert.True(CheckAnchors(oneSided, "Anchor kill ratio").Pass);

        // Below the documented floor: the edge has eroded.
        var eroded = Aggregate(4, 3);   // ratio 1.33 < 2.0
        Assert.False(CheckAnchors(eroded, "Anchor kill ratio").Pass);
    }

    [Fact]
    public void The_Time_To_Kill_Anchor_Bounds_The_Median_And_Fails_On_No_Kills()
    {
        var inRange = Aggregate(13, 1) with { MedianTimeToFirstKill = 419.8 };
        Assert.True(CheckAnchors(inRange, "Anchor median time-to-first-kill").Pass);

        var tooLate = Aggregate(13, 1) with { MedianTimeToFirstKill = 1500 };
        Assert.False(CheckAnchors(tooLate, "Anchor median time-to-first-kill").Pass);

        var noKills = Aggregate(0, 0) with { MedianTimeToFirstKill = null };
        Assert.False(CheckAnchors(noKills, "Anchor median time-to-first-kill").Pass);
    }

    [Fact]
    public void The_Loss_Exchange_Anchor_Bounds_The_Combined_Arms_Exchange()
    {
        // C4's combined-arms anchor: attacker aircraft lost per defender site destroyed.
        // The published SEAD exchanges are at-most bounds (Desert Storm ~0.05, Bekaa ~0.07),
        // so the anchor is a ceiling: a thinner exchange passes, a fatter one fails, and
        // losses that bought no site at all (+∞) are the worst exchange and fail.
        var anchors = ExternalAnchorCatalog.F15ExvSamNetwork;

        var inRange = Aggregate(0, 5) with { BlueGroundKills = 100 };   // 5/100 = 0.05
        Assert.True(CheckLossExchange(inRange, anchors).Pass);

        var tooCostly = Aggregate(0, 14) with { BlueGroundKills = 100 }; // 14/100 = 0.14 — the model's measured exchange
        Assert.False(CheckLossExchange(tooCostly, anchors).Pass);

        var nothingBought = Aggregate(0, 7) with { BlueGroundKills = 0 };
        Assert.Equal(double.PositiveInfinity, nothingBought.LossPerGroundKill);
        Assert.False(CheckLossExchange(nothingBought, anchors).Pass);
    }

    private static BandCheck CheckLossExchange(EngagementAggregate a, ExternalAnchors anchors) =>
        ValidationMatrix.CheckAnchors(a, anchors).Single(c => c.Check == "Anchor loss per ground kill");

    // --- the measured baseline against the catalog --------------------------------

    [Fact]
    public void The_Measured_Baseline_Passes_Only_The_Wwii_Ratio_Anchor()
    {
        // The Spitfire dogfight's measured numbers (the T4.3(c) baseline: 420 vs 314,
        // ratio 1.34): the ratio sits inside the near-parity band [0.8, 2] (a slight
        // Spitfire edge, just above the postwar ~1:1–1.2:1 analysis) and is the only
        // passing anchor. The gun Pk (0.00214) is above the 1/600 ceiling of the WWII
        // rounds-per-kill spread [1/4500, 1/600] — the rate-weighted representative
        // round is ~1.3× more lethal per round than the best published figure (~467 vs
        // 608 rounds/kill; new in T4.2(d), the crude dispersion model is the suspect) —
        // and the time-to-first-kill (56.2 s) is below the 1-minute floor: the
        // gun-lethal opening exchanges (both are the known gaps the
        // OutcomeDistributionTests canary pins for this leg). The synthetic
        // representative aggregate (the canary's shape) pins all three without a battle.
        var a = Aggregate(420, 314) with
        {
            MedianTimeToFirstKill = 56.2,
            Weapons = new Dictionary<string, WeaponOutcome>
            {
                ["gun"] = new(342_830, 734),   // Pk 0.00214
            },
        };
        var anchors = ExternalAnchorCatalog.SpitfirevBf109;
        var checks = ValidationMatrix.CheckAnchors(a, anchors).ToList();
        Assert.False(checks.Single(c => c.Check == "Anchor Pk (gun)").Pass,
            checks.Single(c => c.Check == "Anchor Pk (gun)").Detail);
        Assert.True(checks.Single(c => c.Check == "Anchor kill ratio").Pass,
            checks.Single(c => c.Check == "Anchor kill ratio").Detail);
        Assert.False(checks.Single(c => c.Check == "Anchor median time-to-first-kill").Pass,
            checks.Single(c => c.Check == "Anchor median time-to-first-kill").Detail);
    }

    private static EngagementAggregate Aggregate(int blueKills, int redKills, int seeds = 100) => new()
    {
        Engagement = "F16vMig29",
        Seeds = seeds,
        BlueKills = blueKills,
        RedKills = redKills,
        BlueWins = blueKills > redKills ? seeds : 0,
        RedWins = redKills > blueKills ? seeds : 0,
        DecisiveEnds = 0,
        BattlesWithKills = blueKills + redKills > 0 ? seeds / 2 : 0,
        TotalDuration = seeds * 900,
        MedianTimeToFirstKill = null,
        BlueSurvivors = 0,
        RedSurvivors = 0,
        BlueCrashes = 0,
        RedCrashes = 0,
        BlueLanded = 0,
        RedLanded = 0,
        Weapons = new Dictionary<string, WeaponOutcome>(),
    };

    private static BandCheck CheckAnchors(EngagementAggregate a, string name) =>
        ValidationMatrix.CheckAnchors(a, TestAnchors).Single(c => c.Check == name);
}

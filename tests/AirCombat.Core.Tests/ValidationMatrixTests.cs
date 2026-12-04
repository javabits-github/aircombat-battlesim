using AirCombat.Core.Air;
using AirCombat.Core.Validation;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.5(c): the validation matrix runner and the band checks. The check logic is tested
/// against synthetic aggregates (no battle needed); the one end-to-end test runs a few
/// real seeds to pin the aggregate's consistency with the per-seed outcomes. The full
/// 100-seed matrix against the measured bands is the Slow canary (unit e).
/// </summary>
public class ValidationMatrixTests
{
    // --- the bands catalog ----------------------------------------------------

    [Fact]
    public void The_Bands_Cover_The_Three_Canonical_Engagements()
    {
        Assert.Equal(CanonicalEngagements.All.Count, ValidationBands.All.Count);
        for (var i = 0; i < CanonicalEngagements.All.Count; i++)
            Assert.Equal(CanonicalEngagements.All[i].Name, ValidationBands.All[i].Engagement);

        Assert.Same(ValidationBands.F16vMig29, ValidationBands.For("F16vMig29"));
        Assert.Throws<InvalidOperationException>(() => ValidationBands.For("not-an-engagement"));
    }

    // --- the check logic (synthetic aggregates) --------------------------------

    /// <summary>
    /// A synthetic F-16vMiG-29 aggregate: the given kill counts, with the other banded
    /// dimensions at the measured (in-band) baseline — the median TTK and the per-weapon
    /// tallies — so each test isolates a single failing dimension. The TTK and the
    /// per-weapon tallies are the T4.1(a) measured baseline (in band for the re-anchored
    /// <see cref="ValidationBands.F16vMig29"/>); every weapon the bands pin is present, so
    /// a test that varies only the kill counts keeps the other dimensions in band.
    /// </summary>
    private static EngagementAggregate Aggregate(int blueKills, int redKills, int seeds = 100) => new()
    {
        Engagement = "F16vMig29",
        Seeds = seeds,
        BlueKills = blueKills,
        RedKills = redKills,
        BlueWins = blueKills > redKills ? seeds : 0,
        RedWins = redKills > blueKills ? seeds : 0,
        DecisiveEnds = 0,
        BattlesWithKills = Math.Max(blueKills, redKills),
        TotalDuration = seeds * 1000.0,
        MedianTimeToFirstKill = 469.3,   // the T4.1(a) measured baseline (in band)
        BlueSurvivors = seeds * 8 - blueKills,
        RedSurvivors = seeds * 8 - redKills,
        BlueCrashes = 0,
        RedCrashes = 0,
        BlueLanded = 0,
        RedLanded = 0,
        Weapons = new Dictionary<string, WeaponOutcome>   // the T4.1(a) measured baseline (in band)
        {
            ["AIM-120D"] = new(873, 11),
            ["R-27"] = new(866, 3),
            ["R-73"] = new(1315, 3),
            ["gun"] = new(42_700, 3),
        },
    };

    private static BandCheck Check(EngagementAggregate a, string name) =>
        ValidationMatrix.Check(a).Single(c => c.Check == name);

    [Fact]
    public void The_D2_Baseline_Is_In_Band()
    {
        // The measured 100-seed baseline (11 vs 3, ratio 3.67): every check passes.
        var a = Aggregate(11, 3);
        Assert.True(ValidationMatrix.AllPass(a),
            string.Join("; ", ValidationMatrix.Check(a).Select(c => c.Describe())));
    }

    [Fact]
    public void An_Eroded_F16_Edge_Fails_The_Ratio_Band()
    {
        // 4 vs 3: both kill rates in band, direction holds, but the ratio (1.33) is
        // below the 2.0 "decisive" threshold — the edge eroded to a coin-flip.
        var a = Aggregate(4, 3);
        var ratio = Check(a, "Kill ratio");
        Assert.False(ratio.Pass);
        Assert.True(Check(a, "Direction").Pass);
        Assert.False(ValidationMatrix.AllPass(a));
    }

    [Fact]
    public void A_Flipped_Matchup_Fails_The_Direction_Pin()
    {
        // 3 vs 11: the MiG-29 out-kills the F-16 — the direction pin and the ratio fail,
        // and the F-16's kill rate (0.03) falls below its band floor; the MiG-29's rate
        // (0.11) is still inside its wide [0, 0.15] band.
        var a = Aggregate(3, 11);
        Assert.False(Check(a, "Direction").Pass);
        Assert.False(Check(a, "Kill ratio").Pass);
        Assert.False(Check(a, "Blue kill rate").Pass);
        Assert.True(Check(a, "Red kill rate").Pass);
    }

    [Fact]
    public void A_Sterile_Battle_Fails_The_Decisiveness_Requirement()
    {
        // 0 vs 0: the ratio convention gives 1.0 (parity), which is below the 2.0
        // threshold — and the F-16's kill rate (0) is below its band floor.
        var a = Aggregate(0, 0);
        Assert.Equal(1.0, a.KillRatio);
        Assert.False(Check(a, "Kill ratio").Pass);
        Assert.False(Check(a, "Blue kill rate").Pass);
        Assert.True(Check(a, "Direction").Pass); // a tie is not a loss
    }

    [Fact]
    public void A_One_Sided_Win_Is_Unbounded_Above()
    {
        // 5 vs 0: the ratio is +∞ — above any threshold, and the direction holds; with
        // the other dimensions at their in-band baseline values the aggregate passes.
        var a = Aggregate(5, 0);
        Assert.Equal(double.PositiveInfinity, a.KillRatio);
        Assert.True(Check(a, "Kill ratio").Pass);
        Assert.True(Check(a, "Direction").Pass);
        Assert.True(ValidationMatrix.AllPass(a));
    }

    [Fact]
    public void The_Time_To_Kill_Band_Checks_The_Median()
    {
        // A synthetic bands object (injected, not the catalog's): the median must land
        // inside the band; a null median (no kills anywhere) cannot be verified.
        var bands = new EngagementBands
        {
            Engagement = "F16vMig29",
            BlueKillRate = new Band { Min = 0, Max = 1 },
            RedKillRate = new Band { Min = 0, Max = 1 },
            TimeToFirstKill = new Band { Min = 100, Max = 300 },
        };
        var inBand = Aggregate(11, 3) with { MedianTimeToFirstKill = 200.0 };
        Assert.True(ValidationMatrix.AllPass(inBand, bands));

        var outOfBand = inBand with { MedianTimeToFirstKill = 500.0 };
        Assert.False(ValidationMatrix.AllPass(outOfBand, bands));

        var noKills = inBand with { MedianTimeToFirstKill = null };
        Assert.False(ValidationMatrix.AllPass(noKills, bands));
    }

    [Fact]
    public void The_Weapon_Pk_Bands_Check_Each_Banded_Weapon()
    {
        var bands = new EngagementBands
        {
            Engagement = "F16vMig29",
            BlueKillRate = new Band { Min = 0, Max = 1 },
            RedKillRate = new Band { Min = 0, Max = 1 },
            WeaponPk = new Dictionary<string, Band>
            {
                ["AIM-120D"] = new Band { Min = 0.05, Max = 0.30 },
                ["R-27"] = new Band { Min = 0.01, Max = 0.20 },
            },
        };
        var a = Aggregate(11, 3) with
        {
            Weapons = new Dictionary<string, WeaponOutcome>
            {
                ["AIM-120D"] = new(200, 12),  // Pk 0.06 — in band
                ["R-27"] = new(150, 40),      // Pk 0.27 — above the 0.20 cap
            },
        };

        var checks = ValidationMatrix.Check(a, bands);
        Assert.True(checks.Single(c => c.Check == "Pk (AIM-120D)").Pass);
        Assert.False(checks.Single(c => c.Check == "Pk (R-27)").Pass);
        Assert.False(ValidationMatrix.AllPass(a, bands));
    }

    [Fact]
    public void A_Never_Fired_Banded_Weapon_Fails_Its_Band()
    {
        // A banded weapon that never fired fails the check — even when the band's floor
        // is 0 (Pk 0 would be "in range", but a weapon that stops firing altogether is
        // a regression the aggregate kill-rate bands cannot see).
        var positiveFloor = new EngagementBands
        {
            Engagement = "F16vMig29",
            BlueKillRate = new Band { Min = 0, Max = 1 },
            RedKillRate = new Band { Min = 0, Max = 1 },
            WeaponPk = new Dictionary<string, Band>
            {
                ["AIM-120D"] = new Band { Min = 0.05, Max = 0.30 },
            },
        };
        var zeroFloor = new EngagementBands
        {
            Engagement = "F16vMig29",
            BlueKillRate = new Band { Min = 0, Max = 1 },
            RedKillRate = new Band { Min = 0, Max = 1 },
            WeaponPk = new Dictionary<string, Band>
            {
                ["R-27"] = new Band { Min = 0, Max = 0.01 },
            },
        };
        var a = Aggregate(11, 3) with { Weapons = new Dictionary<string, WeaponOutcome>() }; // no weapons at all
        Assert.False(ValidationMatrix.AllPass(a, positiveFloor));
        Assert.False(ValidationMatrix.AllPass(a, zeroFloor));
    }

    // --- end-to-end consistency -------------------------------------------------

    [Fact]
    public void The_Aggregate_Matches_The_Per_Seed_Outcomes()
    {
        // Three real battles (the WWII dogfight — fast on the 20 km box): every
        // aggregate field is a plain reduction of the per-seed outcomes.
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();
        const int seeds = 3;

        var a = ValidationMatrix.Run(CanonicalEngagements.SpitfirevBf109, roster, catalog, seeds);

        Assert.Equal(seeds, a.Seeds);
        int blueKills = 0, redKills = 0;
        var firstKills = new List<double>();
        var expectedWeapons = new Dictionary<string, (int Shots, int Kills)>();
        for (var seed = 0; seed < seeds; seed++)
        {
            var sim = CanonicalEngagements.SpitfirevBf109.CreateScenario(roster, catalog, 1000 + seed).Build();
            for (var i = 0; i < CanonicalEngagements.SpitfirevBf109.MaxTicks && !sim.BattleOver; i++)
                sim.Tick(ValidationMatrix.Tick);
            var o = EngagementOutcome.FromSimulation("SpitfirevBf109", 1000 + seed, sim);
            blueKills += o.BlueKills;
            redKills += o.RedKills;
            if (o.TimeToFirstKill is { } t) firstKills.Add(t);
            foreach (var (name, w) in o.Weapons)
            {
                var acc = expectedWeapons.TryGetValue(name, out var existing) ? existing : (Shots: 0, Kills: 0);
                acc.Shots += w.Shots;
                acc.Kills += w.Kills;
                expectedWeapons[name] = acc;
            }
        }

        Assert.Equal(blueKills, a.BlueKills);
        Assert.Equal(redKills, a.RedKills);
        Assert.Equal(firstKills.Count, a.BattlesWithKills);

        // The per-weapon tallies aggregate across seeds (the value-type write-back the
        // first draft of the matrix skipped — every Pk read zero).
        Assert.Equal(expectedWeapons.Count, a.Weapons.Count);
        foreach (var (name, (shots, kills)) in expectedWeapons)
        {
            Assert.True(a.Weapons.TryGetValue(name, out var w), $"missing weapon '{name}' in the aggregate");
            Assert.Equal(shots, w.Shots);
            Assert.Equal(kills, w.Kills);
        }
        if (firstKills.Count > 0)
        {
            firstKills.Sort();
            var mid = firstKills.Count / 2;
            var expected = firstKills.Count % 2 == 1 ? firstKills[mid] : (firstKills[mid - 1] + firstKills[mid]) / 2.0;
            Assert.NotNull(a.MedianTimeToFirstKill);
            Assert.Equal(expected, a.MedianTimeToFirstKill.Value, 9);
        }
    }
}

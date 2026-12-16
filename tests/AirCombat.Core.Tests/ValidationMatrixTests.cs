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
    /// dimensions at the measured 100-seed baseline (the median TTFK and the per-weapon
    /// tallies) so each test isolates a single failing dimension. The per-weapon tallies
    /// are the flight-behavior arc epoch measured baseline (the authoritative aggregate is
    /// the <c>OutcomeDistributionTests</c> canary); every banded quantity sits in band for
    /// the re-derived <see cref="ValidationBands.F16vMig29"/> - and every weapon kills on
    /// this baseline (the R-27's second kill, 2 of 752 - the C1/C2/C7/I1 dynamics-dependence
    /// landing on the alive side at 100 seeds; it is dead again at the 20-seed subset -
    /// 0 damaging hits of 147 shots - where the dead-weapon guard fires and the subset's
    /// pins carry it), so the guard is silent and the fixture is fully green at this
    /// cadence. Every weapon the bands pin is
    /// present (the T4.1(d) convention bands every weapon that fires, so the AIM-9X is
    /// here too).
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
        MedianTimeToFirstKill = 411.7,   // the measured epoch 100-seed baseline (in band)
        BlueSurvivors = seeds * 8 - redKills,    // survivors = not shot down by the enemy
        RedSurvivors = seeds * 8 - blueKills,
        BlueCrashes = 0,
        RedCrashes = 0,
        BlueLanded = 0,
        RedLanded = 0,
        Weapons = new Dictionary<string, WeaponOutcome>   // the measured epoch 100-seed baseline
        {
            ["AIM-120D"] = new(922, 98),
            // The R-27 fires 752 times and kills twice on the epoch baseline (2 kills - its
            // second at 100 seeds; the dead-weapon guard is silent, a kill is a damaging
            // hit; dead again at the 20-seed subset - 0 damaging hits of 147 shots - where
            // the guard fires and the subset's pins carry it). The R-73 / AIM-9X / gun each
            // killed, so the guard is silent for them too.
            ["R-27"] = new(752, 2),
            ["R-73"] = new(525, 10),
            ["AIM-9X"] = new(640, 35),
            ["gun"] = new(79_426, 243),
        },
    };

    private static BandCheck Check(EngagementAggregate a, string name) =>
        ValidationMatrix.Check(a).Single(c => c.Check == name);

    [Fact]
    public void The_Measured_Baseline_Is_In_Band()
    {
        // The measured 100-seed baseline at the flight-behavior arc epoch (318 vs 70, ratio
        // 4.54): every check passes - the epoch's re-derivation re-centers every band on the
        // new baseline, and the R-27's second kill (2/752) silences the dead-weapon guard at
        // this cadence (it is dead again at the 20-seed subset - 0 damaging hits of 147
        // shots - the C1/C2/C7/I1 dynamics-dependence; the subset's guard set carries it).
        // The matrix pins the same state (the MatrixPins full-baseline entry's empty guard
        // set); if the R-27 dies again at 100 seeds, both sets change together.
        var a = Aggregate(318, 70);
        var failed = ValidationMatrix.Check(a).Where(c => !c.Pass).Select(c => c.Check).ToArray();
        Assert.Equal([], failed);
    }

    [Fact]
    public void An_Eroded_F16_Edge_Fails_The_Ratio_Band()
    {
        // 4 vs 3: the ratio (1.33) is below the 1.5 "decisive" threshold - the edge
        // eroded to a coin-flip - and the F-16's kill rate (0.04) falls below its band
        // floor (2.544); the MiG-29's rate (0.03) is still inside its 0-floor band, and
        // the direction pin holds - but the aggregate fails on the ratio and the Blue rate.
        var a = Aggregate(4, 3);
        var ratio = Check(a, "Kill ratio");
        Assert.False(ratio.Pass);
        Assert.True(Check(a, "Direction").Pass);
        Assert.False(ValidationMatrix.AllPass(a));
    }

    [Fact]
    public void A_Flipped_Matchup_Fails_The_Direction_Pin()
    {
        // 3 vs 260: the MiG-29 out-kills the F-16 - the direction pin and the ratio fail,
        // the F-16's kill rate (0.03) falls below its band floor (2.544), and the
        // MiG-29's rate (2.6) exceeds its band's ceiling (0.84 - the 1.2x of the 0.7 baseline).
        var a = Aggregate(3, 260);
        Assert.False(Check(a, "Direction").Pass);
        Assert.False(Check(a, "Kill ratio").Pass);
        Assert.False(Check(a, "Blue kill rate").Pass);
        Assert.False(Check(a, "Red kill rate").Pass);
    }

    [Fact]
    public void A_Sterile_Battle_Fails_The_Decisiveness_Requirement()
    {
        // 0 vs 0: the ratio convention gives 1.0 (parity), which is below the 1.5
        // threshold - and the F-16's kill rate (0) is below its band floor.
        var a = Aggregate(0, 0);
        Assert.Equal(1.0, a.KillRatio);
        Assert.False(Check(a, "Kill ratio").Pass);
        Assert.False(Check(a, "Blue kill rate").Pass);
        Assert.True(Check(a, "Direction").Pass); // a tie is not a loss
    }

    [Fact]
    public void A_One_Sided_Win_Is_Unbounded_Above()
    {
        // 370 vs 0: the ratio is +∞ - above any threshold, and the direction holds; with
        // the other dimensions at their in-band baseline values (the Blue kill rate 3.7 is
        // inside the +/-20% band around the epoch baseline 3.18) every banded check passes.
        // The fixture carries the measured baseline's R-27 - alive at this epoch (its second
        // kill, 2/752) - so the dead-weapon guard is silent and the aggregate is fully
        // green (as The_Measured_Baseline_Is_In_Band asserts).
        var a = Aggregate(370, 0);
        Assert.Equal(double.PositiveInfinity, a.KillRatio);
        Assert.True(Check(a, "Kill ratio").Pass);
        Assert.True(Check(a, "Direction").Pass);
        var failed = ValidationMatrix.Check(a).Where(c => !c.Pass).Select(c => c.Check).ToArray();
        Assert.Equal([], failed);
    }

    [Fact]
    public void The_Time_To_Kill_Band_Checks_The_Median()
    {
        // A synthetic bands object (injected, not the catalog's): the median must land
        // inside the band; a null median (no kills anywhere) cannot be verified. Asserted
        // on the TTFK check itself rather than AllPass: the aggregate's kill counts (11 vs
        // 3) put the Blue kill rate below its band floor, which is orthogonal to this check.
        var bands = new EngagementBands
        {
            Engagement = "F16vMig29",
            BlueKillRate = new Band { Min = 0, Max = 1 },
            RedKillRate = new Band { Min = 0, Max = 1 },
            TimeToFirstKill = new Band { Min = 100, Max = 300 },
        };
        var inBand = Aggregate(11, 3) with { MedianTimeToFirstKill = 200.0 };
        Assert.True(ValidationMatrix.Check(inBand, bands).Single(c => c.Check == "Median time-to-first-kill").Pass);

        var outOfBand = inBand with { MedianTimeToFirstKill = 500.0 };
        Assert.False(ValidationMatrix.Check(outOfBand, bands).Single(c => c.Check == "Median time-to-first-kill").Pass);

        var noKills = inBand with { MedianTimeToFirstKill = null };
        Assert.False(ValidationMatrix.Check(noKills, bands).Single(c => c.Check == "Median time-to-first-kill").Pass);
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
                ["AIM-120D"] = new(200, 12),  // Pk 0.06 - in band
                ["R-27"] = new(150, 40),      // Pk 0.27 - above the 0.20 cap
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
        // A banded weapon that never fired fails the check - even when the band's floor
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

    // --- the dead-weapon guard (T4.1d) --------------------------------------------

    [Fact]
    public void A_Dead_Banded_Weapon_Fails_Even_When_Its_Band_Allows_Zero()
    {
        // The R-27 is banded [0, 0.003191]: a Pk of 0 is "in band", so the Pk check passes -
        // but a weapon that fired 866 times and never killed is a regression the Pk band
        // cannot see. The guard fails the check (the acceptance: no catalog weapon can be
        // fired across the matrix and produce zero kills without a failing test).
        var a = Aggregate(11, 3) with
        {
            Weapons = new Dictionary<string, WeaponOutcome>
            {
                ["AIM-120D"] = new(873, 11),
                ["R-27"] = new(866, 0),   // fired, never killed
                ["R-73"] = new(1315, 3),
                ["AIM-9X"] = new(1072, 1),
                ["gun"] = new(42_700, 3),
            },
        };
        Assert.True(Check(a, "Pk (R-27)").Pass);        // 0 is inside [0, 0.003191] - the band passes
        var dead = Check(a, "Dead weapon (R-27)");     // ...but the guard does not
        Assert.False(dead.Pass);
        Assert.Contains("0 damaging hits", dead.Detail);
        Assert.False(ValidationMatrix.AllPass(a));
    }

    [Fact]
    public void A_Dead_Unbanded_Missile_Fails_The_Guard()
    {
        // The guard covers catalog weapons whether or not they are banded: a missile
        // that fires across the matrix and never kills fails the check even though no
        // band pins it (a new weapon added to a roster is caught, not skipped).
        var a = Aggregate(11, 3) with
        {
            Weapons = new Dictionary<string, WeaponOutcome>
            {
                ["AIM-120D"] = new(873, 11),
                ["R-27"] = new(866, 3),
                ["R-73"] = new(1315, 3),
                ["AIM-9X"] = new(1072, 1),
                ["R-77"] = new(400, 0),   // not banded in F16vMig29 - the guard still catches it
                ["gun"] = new(42_700, 3),
            },
        };
        var dead = Check(a, "Dead weapon (R-77)");
        Assert.False(dead.Pass);
        Assert.False(ValidationMatrix.AllPass(a));
    }

    [Fact]
    public void A_Gun_That_Fires_Without_Killing_Does_Not_Trip_The_Guard()
    {
        // "gun" is a fallback, not a catalog weapon: a gun that fires without killing is
        // a balance issue (its Pk band catches it - 0 is below the floor), not a dead
        // weapon, so the guard stays silent and does not double-report it.
        var a = Aggregate(11, 3) with
        {
            Weapons = new Dictionary<string, WeaponOutcome>
            {
                ["AIM-120D"] = new(873, 11),
                ["R-27"] = new(866, 3),
                ["R-73"] = new(1315, 3),
                ["AIM-9X"] = new(1072, 1),
                ["gun"] = new(42_700, 0),
            },
        };
        var checks = ValidationMatrix.Check(a);
        Assert.DoesNotContain(checks, c => c.Check.StartsWith("Dead weapon"));
        Assert.False(Check(a, "Pk (gun)").Pass);   // the gun band catches the drought instead
    }

    [Fact]
    public void An_All_Overkill_Weapon_Is_Exempted_From_The_Guard()
    {
        // C5: the AGM-88E case. Every shot lost its launch designation to a sibling kill
        // (the salvo killed the designated battery before the follow-ons could reach it -
        // they re-target a distant emitter and attrite): that is overkill, not a dead
        // flyout, so the guard stays silent and the leg's guard stays clean. (The counting
        // rule is pinned by ShotRecordTests' TargetLost test; the end-to-end evidence is
        // the 100-seed canary. The epoch baseline's E kills three times - 3/1600 - so the
        // real guard is silent via the kills themselves; the exemption mechanism stays
        // pinned here, at the C5 shape it was derived on.)
        var a = Aggregate(318, 70) with
        {
            Weapons = new Dictionary<string, WeaponOutcome>
            {
                ["AIM-120D"] = new(922, 98),
                // The fixture carries the measured baseline's R-27 - alive at this epoch
                // (its second kill, 2/752; the guard is silent via the kill itself) - so the
                // AGM-88E exemption is what this test isolates.
                ["R-27"] = new(752, 2),
                ["R-73"] = new(525, 10),
                ["AIM-9X"] = new(640, 35),
                ["AGM-88E"] = new(1600, 0, 0, 0, 0, 1600),  // fired, 0 damaging - every shot overkill
                ["gun"] = new(79_426, 243),
            },
        };
        Assert.True(ValidationMatrix.AllPass(a));   // the exemption keeps the guard clean
    }

    [Fact]
    public void One_Shot_That_Faced_A_Surviving_Target_Trips_The_Guard()
    {
        // The exemption is all-or-nothing: a weapon that ever faced a live target still
        // carries the dead-weapon evidence. 1599 of 1600 shots overkill, one shot expired
        // short of a surviving emitter - that one shot is the T4.1d regression, and the
        // guard fires (a zeroed-motor weapon - every shot faces a surviving target - is
        // the extreme case: TargetLost stays 0 and the mutation canary detects it).
        var a = Aggregate(318, 70) with
        {
            Weapons = new Dictionary<string, WeaponOutcome>
            {
                ["AIM-120D"] = new(922, 98),
                ["R-27"] = new(752, 2),   // the measured baseline's R-27 (alive - its second kill at this epoch)
                ["R-73"] = new(525, 10),
                ["AIM-9X"] = new(640, 35),
                ["AGM-88E"] = new(1600, 0, 0, 0, 0, 1599),  // one shot faced a surviving target
                ["gun"] = new(79_426, 243),
            },
        };
        var dead = Check(a, "Dead weapon (AGM-88E)");
        Assert.False(dead.Pass);
        Assert.Contains("0 damaging hits", dead.Detail);
        Assert.False(ValidationMatrix.AllPass(a));
    }

    // The old "The_Baseline_Aggregate_Does_Not_Trip_The_Guard" (T4.3(d)-era) is retired:
    // its premise - a guard-clean unmutated baseline - was overturned by C2 (the R-27 was
    // a dead weapon on those dynamics), restored by C7 (the R-27's confirmation-boosted
    // shots landed one damaging hit), kept through the Phase 5 epoch (the hit persisted at
    // 100 seeds), overturned again by I1 (the Track I location roll's RNG reshuffle did not
    // keep the R-27's damaging hit - dead at both cadences), and landed on the alive side
    // by the pilot-smoothing epoch: the R-27's first kill at 100 seeds (1/735 - the guard
    // is silent at the nightly cadence) while it stays dead at the 20-seed subset (the
    // C1/C2/C7/I1 dynamics-dependence, now cadence-dependent). The flight-behavior arc kept
    // both states: the second kill at 100 seeds (2/752 - the guard silent at the nightly
    // cadence) and the dead subset (0 damaging hits of 147 shots). Its
    // successor is pinned by The_Measured_Baseline_Is_In_Band above: the epoch baseline
    // aggregate is fully green at 100 seeds (every banded check passes and the guard is
    // silent - the R-27's kill silences it); the MatrixPins full-baseline entry pins the
    // same state (the empty guard set) and the subset entry carries the R-27's dead-weapon
    // trip (the ValidationBands chronicle documents the dynamics-dependence behind it).

    // --- gate/flyout agreement (T4.1c) ----------------------------------------------

    [Fact]
    public void Gate_Agreement_Computes_Expired_Short_And_Disagreement()
    {
        // 80 shots the gate predicted would hit; 76 reached the target (Hit / Kill /
        // Miss - the proximity fuze gate); 4 expired short: a 5% disagreement.
        var w = new WeaponOutcome(Shots: 100, Kills: 5, DamagingHits: 9, GatePredicted: 80, GateReached: 76);
        Assert.Equal(4, w.GateExpiredShort);
        Assert.Equal(0.05, w.GateDisagreement!.Value, 9);

        // A gate that is always right: zero disagreement (the calibration target).
        var perfect = new WeaponOutcome(Shots: 10, Kills: 2, GatePredicted: 10, GateReached: 10);
        Assert.Equal(0.0, perfect.GateDisagreement!.Value, 9);

        // No gate prediction (the gun fallback, force-launched canary shots): there is
        // nothing to agree or disagree with - null, not 0/0.
        var gun = new WeaponOutcome(Shots: 40_000, Kills: 3);
        Assert.Equal(0, gun.GateExpiredShort);
        Assert.Null(gun.GateDisagreement);
    }

    // --- end-to-end consistency -------------------------------------------------

    [Fact]
    public void The_Aggregate_Matches_The_Per_Seed_Outcomes()
    {
        // Three real battles (the WWII dogfight - fast on the 20 km box): every
        // aggregate field is a plain reduction of the per-seed outcomes.
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();
        const int seeds = 3;

        var a = ValidationMatrix.Run(CanonicalEngagements.SpitfirevBf109, roster, catalog, seeds);

        Assert.Equal(seeds, a.Seeds);
        int blueKills = 0, redKills = 0;
        var firstKills = new List<double>();
        var expectedWeapons = new Dictionary<string, (int Shots, int Kills, int GatePredicted, int GateReached)>();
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
                var acc = expectedWeapons.TryGetValue(name, out var existing)
                    ? existing
                    : (Shots: 0, Kills: 0, GatePredicted: 0, GateReached: 0);
                acc.Shots += w.Shots;
                acc.Kills += w.Kills;
                acc.GatePredicted += w.GatePredicted;
                acc.GateReached += w.GateReached;
                expectedWeapons[name] = acc;
            }
        }

        Assert.Equal(blueKills, a.BlueKills);
        Assert.Equal(redKills, a.RedKills);
        Assert.Equal(firstKills.Count, a.BattlesWithKills);

        // The per-weapon tallies aggregate across seeds (the value-type write-back the
        // first draft of the matrix skipped - every Pk read zero).
        Assert.Equal(expectedWeapons.Count, a.Weapons.Count);
        foreach (var (name, (shots, kills, gatePredicted, gateReached)) in expectedWeapons)
        {
            Assert.True(a.Weapons.TryGetValue(name, out var w), $"missing weapon '{name}' in the aggregate");
            Assert.Equal(shots, w.Shots);
            Assert.Equal(kills, w.Kills);
            Assert.Equal(gatePredicted, w.GatePredicted);
            Assert.Equal(gateReached, w.GateReached);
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

using AirCombat.Core.Air;
using AirCombat.Core.Validation;
using AirCombat.Core.Weapons;
using Xunit.Abstractions;

namespace AirCombat.Core.Tests;

/// <summary>
/// The exploratory measurement leg (2026-12-14): the F-16 vs MiG-29 BVR matchup inside
/// FL350-450. The question that named it - "did the BVR tests run at 35,000-45,000
/// feet?" - has the answer <b>no</b>: the canonical matrix deploys at 8,000/10,000 m with
/// a 9,000 m engage point (<see cref="CanonicalEngagement"/>'s defaults), ~26,000-33,000
/// ft. This leg re-runs the same matchup inside the requested band - 11,000 m (FL361) /
/// 13,000 m (FL427) deployment, 12,000 m (FL394) engage point, all inside the
/// 10,668-13,716 m band - and measures what the altitude moves.
///
/// <para><b>Why it is not a canonical-matrix leg.</b> The matrix's five legs are pinned
/// (bands + anchor gaps + <see cref="MatrixPins"/> at both cadences); adding a sixth
/// would re-derive every pin for a measurement question, not a model change. This leg is
/// deliberately outside that machinery: it asserts structure (the exchange happens from an
/// altitude deployment, the battle stays deterministic, altitude still moves the battle), records
/// the measured character in the test output, and carries the same Slow + Nightly cadence
/// as the mutation checks - the PR gate stays lean, the nightly run is the measurement
/// loop. (The F-22 vs Su-35 stealth-BVR leg at the same band is the obvious extension;
/// the shape is identical, only the airframes change.)</para>
///
/// <para>The physics this probes: thinner air lengthens the radar horizon (the H1
/// air-to-air radar model), cuts missile drag (the missile-aero model's altitude drag,
/// pinned by MissileAeroTests - the motor's energy budget stretches) - and moves
/// the jets' own drag/thrust balance, so the engagement should open at longer range and
/// resolve differently than the 8-10 km baseline. The altitude-sensitivity canary is the
/// guard that these couplings stay live at battle level: if the two bands ever fingerprint
/// identical, an altitude coupling broke.</para>
/// </summary>
public class HighAltitudeBvrTests(ITestOutputHelper output)
{
    private const double Tick = 0.1; // sim seconds per tick, matches ValidationMatrix

    /// <summary>The canary seed (the matrix's base: seeds 1000+).</summary>
    private const int SeedBase = 1000;

    /// <summary>
    /// The seeds for the aggregate leg - a measurement, not a band: five battles show the
    /// character (the 25k-tick battles are seconds each; the nightly cadence pays for it).
    /// </summary>
    private const int Seeds = 5;

    /// <summary>
    /// The high-band engagement: the F16vMig29 shape (8v8, the modern 400 km box, skill
    /// 0.55, the C1 25k cap) with the deployment/engage geometry inside FL350-450:
    /// 11,000 m (FL361) slot-0 squadrons, +2,000 m step (slot 1 at 13,000 m = FL427),
    /// 12,000 m (FL394) engage point.
    /// </summary>
    private static CanonicalEngagement HighBvr => new()
    {
        Name = "F16vMig29High",
        DisplayName = "F-16 vs MiG-29 (BVR, FL350-450)",
        Era = Era.Modern,
        BlueModel = "F-16 Fighting Falcon",
        RedModel = "MiG-29 Fulcrum",
        BaseAltitude = 11_000,
        AltitudeStep = 2_000,
        CenterAltitude = 12_000,
        MaxTicks = 25_000,
    };

    /// <summary>
    /// The determinism canary at the new band: the same seed run twice fingerprints
    /// identically - the altitude change rides no new nondeterminism (the same contract
    /// the canonical matrix's per-seed determinism rests on).
    /// </summary>
    [Fact, Trait("Category", "Slow"), Trait("Category", "Nightly")]
    public void Same_Seed_Runs_Twice_The_Battle_Is_Identical()
    {
        var (roster, catalog) = Load();
        var first = RunBattle(roster, catalog, HighBvr, SeedBase);
        var second = RunBattle(roster, catalog, HighBvr, SeedBase);
        Assert.Equal(BattleFingerprint.Of(first), BattleFingerprint.Of(second));
    }

    /// <summary>
    /// The altitude-sensitivity canary: the same seed, the same matchup, two altitude
    /// bands - the 8-10 km canonical baseline (<see cref="CanonicalEngagements.F16vMig29"/>;
    /// the geometry is identical except the three altitude numbers) vs the FL350-450 leg.
    /// The radar-horizon / missile-energy / jet-drag couplings to altitude must make these
    /// different battles from the first tick.
    /// </summary>
    [Fact, Trait("Category", "Slow"), Trait("Category", "Nightly")]
    public void The_Altitude_Band_Moves_The_Battle()
    {
        var (roster, catalog) = Load();
        var standard = RunBattle(roster, catalog, CanonicalEngagements.F16vMig29, SeedBase);
        var high = RunBattle(roster, catalog, HighBvr, SeedBase);
        Assert.NotEqual(BattleFingerprint.Of(standard), BattleFingerprint.Of(high));
    }

    /// <summary>
    /// The exchange measurement: the deployment altitudes at t=0, the launcher altitude at
    /// the first missile launch, and the five-seed aggregate - Blue's ARH fires, missiles
    /// fly, the battle resolves with kills. The numbers land in the test output (the
    /// nightly run is the measurement loop; there is no band to pin yet - this leg measures,
    /// it does not gate).
    ///
    /// <para><b>Measured (2026-12-14, seed 1000 + the five-seed aggregate):</b> the jets do
    /// <i>not</i> hold the band to the first shot - the launcher sits at 8,441 m (~27,700
    /// ft) at the first launch, below both deployment altitudes (the jets trade height for
    /// the launch geometry; the engagement still opens from an FL350-450 deployment). The
    /// aggregate: Blue 16 / Red 3 kills (ratio 5.33, 5W/0L/0T), 2/5 decisive ends, median
    /// time-to-first-kill 348.3 s, gun kills dominate (12 of the 16 Blue kills - the merge
    /// still decides). Per-weapon Pk: AIM-120D 0.09615 (52 shots, 5 kills - just under the
    /// 0.1 floor the canonical F-16 leg closes at 100 seeds), AIM-9X 0.0625 (32 shots, 2
    /// kills), R-27 dead at this band (37 shots, 0 damaging - the C1/C2/C7
    /// dynamics-dependence again), R-73 1 damaging of 40 (no kill), gun 0.00266 (4,519
    /// shots, 12 kills). The read on the edge: 5.33 at n=5 vs the canonical leg's 4.23 at
    /// n=100 - the F-16's edge reads larger at altitude (the thinner air stretches the
    /// ARH's flyout and the F-16's radar horizon; the MiG-29's SARH stays dead), but n=5
    /// is sampling scatter territory - a band would need the nightly cadence's full seed
    /// count before it could pin anything.</para>
    /// </summary>
    [Fact, Trait("Category", "Slow"), Trait("Category", "Nightly")]
    public void The_Exchange_Happens_At_Altitude_And_Resolves()
    {
        var (roster, catalog) = Load();

        // The direct battle: the deployment band at t=0 and the first launch's altitude.
        var sim = HighBvr.CreateScenario(roster, catalog, SeedBase).Build();
        Assert.All(sim.Aircraft, a => Assert.True(
            a.Altitude is >= 10_999.0 and <= 13_001.0,
            $"aircraft {a.Id} deploys at {a.Altitude:F0} m - outside the FL350-450 band " +
            $"(11,000/13,000 m expected)"));

        double? firstLaunchAltitude = null;
        for (var i = 0; i < HighBvr.MaxTicks && !sim.BattleOver && firstLaunchAltitude is null; i++)
        {
            sim.Tick(Tick);
            var launch = sim.Missiles.FirstOrDefault(m => m.Alive);
            if (launch is not null)
            {
                // The launcher is an aircraft in this pure-air matchup; GetAircraft is
                // null only for ground ids (none here).
                firstLaunchAltitude = sim.GetAircraft(launch.LauncherId)?.Altitude;
            }
        }

        Assert.NotNull(firstLaunchAltitude);
        output.WriteLine($"first launch at {firstLaunchAltitude:F0} m " +
            $"({firstLaunchAltitude * 3.28084:F0} ft) - deployment 11,000/13,000 m");

        // The five-seed aggregate.
        var aggregate = ValidationMatrix.Run(HighBvr, roster, catalog, Seeds, SeedBase);
        Dump(aggregate);

        Assert.True(aggregate.Weapons.TryGetValue("AIM-120D", out var amraa) && amraa.Shots > 0,
            "the Blue ARH never fired - the high-band engagement did not open a BVR exchange");
        Assert.True(aggregate.Weapons.Any(kv => kv.Key != "gun" && kv.Value.Shots > 0),
            "no missile ever fired - the exchange was guns-only");
        Assert.True(aggregate.BlueKills + aggregate.RedKills > 0,
            "no kills in five high-band battles - the exchange never resolved");
    }

    /// <summary>Runs one seed's battle to the cap (or the decisive end).</summary>
    private static BattleSimulation RunBattle(
        IReadOnlyDictionary<string, AircraftModel> roster, MissileCatalog catalog,
        CanonicalEngagement engagement, int seed)
    {
        var sim = engagement.CreateScenario(roster, catalog, seed).Build();
        for (var i = 0; i < engagement.MaxTicks && !sim.BattleOver; i++)
            sim.Tick(Tick);
        return sim;
    }

    private static (IReadOnlyDictionary<string, AircraftModel> Roster, MissileCatalog Catalog) Load() =>
        (AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir()), TestData.MissileCatalog());

    /// <summary>The measured character, in the run's output (the measurement loop's record).</summary>
    private void Dump(EngagementAggregate a)
    {
        output.WriteLine($"{a.Engagement}: {a.Seeds} seeds - Blue {a.BlueKills} / Red {a.RedKills} kills " +
            $"(ratio {(double.IsInfinity(a.KillRatio) ? "+inf" : a.KillRatio.ToString("0.##"))}), " +
            $"{a.BlueWins}W/{a.RedWins}L/{a.Ties}T, {a.DecisiveEnds} decisive ends, " +
            $"median TTFK {(a.MedianTimeToFirstKill is { } t ? $"{t:0.#} s" : "n/a")}, " +
            $"crashes {a.BlueCrashes}/{a.RedCrashes}, landings {a.BlueLanded}/{a.RedLanded}, " +
            $"avg duration {a.AvgDuration:0.#} s");
        foreach (var (name, w) in a.Weapons.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            output.WriteLine($"  {name}: {w.Shots} shots, {w.Kills} kills, {w.DamagingHits} damaging, " +
                $"Pk {w.Pk.ToString("0.#####")}");
        }
    }
}
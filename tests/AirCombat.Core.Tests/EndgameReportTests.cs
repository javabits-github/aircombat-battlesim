using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Validation;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// F0 (Track F): the endgame instrumentation and its report. Pins the capture contract on
/// a real battle (every guided-missile resolution carries an <see cref="Endgame"/>; gun
/// rounds carry none; the fuze outcomes carry the Pk the roll was tested against; the
/// aspect is in [0, π]) and the aggregate's job on synthetic records: classify every loss
/// reason, summarise the fuze-class geometry (median miss / Pk / peak G, aspect split) and
/// the expired-class closest approach - the evidence F1-F4's abort clauses are keyed to
/// (the review's claim is kinematics, not guidance; this is what proves or disproves it).
/// The report is a pure function of the shot records: deterministic, never in the sim loop.
/// </summary>
public class EndgameReportTests
{
    private const double Tick = 0.1;

    private static readonly IReadOnlyDictionary<string, AircraftModel> Roster =
        AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

    private static readonly Weapons.MissileCatalog Catalog = TestData.MissileCatalog();

    // --- the capture contract (a real battle) --------------------------------

    [Fact]
    public void Guided_Missile_Shots_Carry_Endgame_Gun_Rounds_Do_Not()
    {
        var sim = Run(CanonicalEngagements.F16vMig29, seed: 11, ticks: CanonicalEngagements.F16vMig29.MaxTicks);

        var missiles = sim.ShotRecords.Where(s => s.WeaponName != "gun").ToList();
        var guns = sim.ShotRecords.Where(s => s.WeaponName == "gun").ToList();
        Assert.NotEmpty(missiles);
        Assert.NotEmpty(guns);

        // Every guided-missile resolution carries the instrumentation; gun rounds
        // (a different hit model, no seeker) carry none.
        Assert.All(missiles, s => Assert.NotNull(s.Endgame));
        Assert.All(guns, s => Assert.Null(s.Endgame));

        // The fuze outcomes carry the Pk and the exact fuze distance the roll consumed;
        // the outcomes that never fuze carry neither.
        Assert.All(
            missiles.Where(s => s.Outcome is ShotOutcome.Hit or ShotOutcome.Kill or ShotOutcome.Miss),
            s =>
            {
                Assert.NotNull(s.Endgame!.PkAtFuze);
                Assert.NotNull(s.Endgame.MissDistanceAtFuze);
            });
        Assert.All(
            missiles.Where(s => s.Outcome is ShotOutcome.Expired or ShotOutcome.OutOfEnergy
                                        or ShotOutcome.LeftArea or ShotOutcome.TerrainImpact),
            s =>
            {
                Assert.Null(s.Endgame!.PkAtFuze);
                Assert.Null(s.Endgame.MissDistanceAtFuze);
            });

        // A fuze outcome closed to a live target: it has a closest approach to report.
        Assert.All(
            missiles.Where(s => s.Outcome is ShotOutcome.Hit or ShotOutcome.Kill or ShotOutcome.Miss),
            s => Assert.NotNull(s.Endgame!.MinDistance));

        // The geometry is honest: the aspect is an angle in [0, π], and the geometry
        // fields are null together (no target resolved at resolution => none of them).
        Assert.All(missiles, s =>
        {
            if (s.Endgame!.Aspect is { } a)
                Assert.InRange(a, 0.0, Math.PI + 1e-9);
            if (s.Endgame.Aspect is null)
            {
                Assert.Null(s.Endgame.ClosingSpeed);
                Assert.Null(s.Endgame.LosRate);
            }
        });
    }

    [Fact]
    public void The_Endgame_Aggregate_Is_A_Pure_Function_Of_The_Battle()
    {
        // The report is a deterministic function of the shot records (same seed => same
        // records => same aggregate => same rendered lines).
        var a = EndgameReport.From(Run(CanonicalEngagements.F16vMig29, seed: 77, ticks: CanonicalEngagements.F16vMig29.MaxTicks).ShotRecords);
        var b = EndgameReport.From(Run(CanonicalEngagements.F16vMig29, seed: 77, ticks: CanonicalEngagements.F16vMig29.MaxTicks).ShotRecords);

        Assert.Equal(a.TotalShots, b.TotalShots);
        Assert.Equal(a.TotalPkFailures, b.TotalPkFailures);
        Assert.Equal(EndgameReport.Render(a), EndgameReport.Render(b));
        Assert.Equal(a.TotalShots, a.Weapons.Sum(w => w.Shots));
    }

    [Fact]
    public void The_Matrix_Pools_The_Shot_Records_For_The_Report()
    {
        // The validation matrix pools the battles' shot records into the aggregate (the
        // medians need the pooled samples): the report computed from the pool covers
        // exactly the missile records in it.
        var aggregate = ValidationMatrix.Run(CanonicalEngagements.F16vMig29, Roster, Catalog, seeds: 2);

        Assert.NotEmpty(aggregate.ShotRecords);
        var report = EndgameReport.From(aggregate.ShotRecords);
        Assert.Equal(aggregate.ShotRecords.Count(s => s.Endgame is not null), report.TotalShots);
        Assert.Equal(0, aggregate.ShotRecords.Count(s => s.WeaponName != "gun" && s.Endgame is null));
    }

    // --- the classification (synthetic records - the report needs no sim) -----

    [Fact]
    public void Synthetic_Shots_Classify_Every_Loss_Reason_And_Summarise_The_Geometry()
    {
        // One record per loss mode, hand-built (the report is a pure function of the
        // records - no battle needed). The geometry is chosen so every median / mean /
        // aspect bin below is exactly derivable by hand.
        var shots = new List<Shot>
        {
            // AIM-120D: the fuze class (a kill, a wound, two Pk failures - one pitbull).
            new(10, "AIM-120D", 1, Faction.Blue, 50, Faction.Red, ShotOutcome.Kill, false, true, 12, null,
                new Endgame(30, 4.0, 0.5, 600, 0.02, 0.55, false)),
            new(20, "AIM-120D", 1, Faction.Blue, 50, Faction.Red, ShotOutcome.Hit, false, true, 8, null,
                new Endgame(25, 3.0, 1.0, 400, 0.03, 0.70, false)),
            new(30, "AIM-120D", 1, Faction.Blue, 50, Faction.Red, ShotOutcome.Miss, false, true, 25, null,
                new Endgame(40, 6.0, 2.8, 200, 0.05, 0.15, false)),
            new(40, "AIM-120D", 1, Faction.Blue, 50, Faction.Red, ShotOutcome.Miss, false, true, 35, null,
                new Endgame(50, 5.0, 3.0, 150, 0.06, 0.25, true)),
            // AIM-120D: the never-reached classes.
            new(50, "AIM-120D", 1, Faction.Blue, 50, Faction.Red, ShotOutcome.Expired, false, true, null, null,
                new Endgame(1200, 2.0, null, null, null, null, false)),
            new(60, "AIM-120D", 1, Faction.Blue, 50, Faction.Red, ShotOutcome.OutOfEnergy, false, true, null, null,
                new Endgame(800, 1.0, null, null, null, null, true)),
            new(70, "AIM-120D", 1, Faction.Blue, 50, Faction.Red, ShotOutcome.LeftArea, false, true, null, null,
                new Endgame(3000, 1.0, null, null, null, null, false)),
            new(80, "AIM-120D", 1, Faction.Blue, 50, Faction.Red, ShotOutcome.TerrainImpact, false, true, null, null,
                new Endgame(50, 1.0, null, null, null, null, false)),
            // AIM-9X: a decoyed Pk failure.
            new(90, "AIM-9X", 2, Faction.Blue, 51, Faction.Red, ShotOutcome.Miss, true, true, 18, null,
                new Endgame(20, 7.0, 0.3, 500, 0.01, 0.30, false)),
            // A gun round: no endgame model - out of the report's scope.
            new(100, "gun", 1, Faction.Blue, 50, Faction.Red, ShotOutcome.Hit, false, false, 5, null),
        };

        var report = EndgameReport.From(shots);

        // AIM-120D: 8 shots - 1 kill, 1 wound, 2 Pk failures, 2 expired (Expired +
        // OutOfEnergy), 1 left-area, 1 terrain; 2 pitbull (the two flags are orthogonal
        // to the loss classes).
        var d = report.Weapons.Single(w => w.Weapon == "AIM-120D");
        Assert.Equal(8, d.Shots);
        Assert.Equal(1, d.Kills);
        Assert.Equal(1, d.Wounds);
        Assert.Equal(2, d.PkFailures);
        Assert.Equal(2, d.Expired);
        Assert.Equal(1, d.LeftArea);
        Assert.Equal(1, d.TerrainImpacts);
        Assert.Equal(0, d.Decoyed);
        Assert.Equal(2, d.Pitbull);

        // The fuze class (the 4 shots that closed to the gate): miss 12/8/25/35 ->
        // median 18.5; Pk 0.55/0.70/0.15/0.25 -> median 0.40; G 4.0/3.0/6.0/5.0 ->
        // mean 4.5; aspect 0.5 head-on, 1.0 beam, 2.8 + 3.0 tail.
        Assert.Equal(18.5, d.MedianMissAtFuze!.Value, 9);
        Assert.Equal(0.40, d.MedianPkAtFuze!.Value, 9);
        Assert.Equal(4.5, d.MeanPeakG!.Value, 9);
        Assert.Equal(1, d.HeadOnAspect);
        Assert.Equal(1, d.BeamAspect);
        Assert.Equal(2, d.TailAspect);

        // The expired class: closest approaches 1200/800 -> median 1000.
        Assert.Equal(1000.0, d.MedianClosestApproach!.Value, 9);

        // AIM-9X: the decoyed failure - decoy counted, head-on fuze geometry.
        var x = report.Weapons.Single(w => w.Weapon == "AIM-9X");
        Assert.Equal(1, x.Shots);
        Assert.Equal(1, x.PkFailures);
        Assert.Equal(1, x.Decoyed);
        Assert.Equal(18.0, x.MedianMissAtFuze!.Value, 9);
        Assert.Equal(1, x.HeadOnAspect);

        // The gun round is out of scope; the totals cover the missiles only.
        Assert.DoesNotContain(report.Weapons, w => w.Weapon == "gun");
        Assert.Equal(9, report.TotalShots);
        Assert.Equal(1, report.TotalKills);
        Assert.Equal(1, report.TotalWounds);
        Assert.Equal(3, report.TotalPkFailures);
        Assert.Equal(2, report.TotalExpired);
        Assert.Equal(1, report.TotalDecoyed);

        // The rendered lines carry the numbers, in a stable weapon order, with the
        // fuze-class and expired-class detail under each weapon.
        var rendered = string.Join("\n", EndgameReport.Render(report));
        Assert.Contains("AIM-120D: 8 shots — 1 kill, 1 wound, 2 Pk-failed, 2 expired, 1 left-area, 1 terrain, 0 decoyed, 2 pitbull", rendered);
        Assert.Contains("median miss 18.5 m, median Pk 0.4, mean peak G 4.5 — aspect 1 head-on / 1 beam / 2 tail", rendered);
        Assert.Contains("expired short (2): median closest approach 1000 m", rendered);
        Assert.Contains("AIM-9X: 1 shot — 0 kill, 0 wound, 1 Pk-failed", rendered);
        Assert.Contains("Total: 9 shots — 1 kill, 1 wound, 3 Pk-failed, 2 expired, 1 decoyed", rendered);
        Assert.True(rendered.IndexOf("AIM-120D", StringComparison.Ordinal) < rendered.IndexOf("AIM-9X", StringComparison.Ordinal));
    }

    [Fact]
    public void Fuze_Miss_And_Expiry_Use_Different_Distance_Contracts()
    {
        // A Pk-failed fuze outcome reports the exact terminal distance, while an
        // OutOfEnergy outcome reports the whole-flight approach. In particular, the
        // whole-flight minimum (2 m) must not replace the fuze distance (12 m).
        var shots = new List<Shot>
        {
            new(10, "AIM-9X", 1, Faction.Blue, 50, Faction.Red, ShotOutcome.Miss, false, true, 5, null,
                new Endgame(MinDistance: 2, TargetPeakG: 1.0, Aspect: null, ClosingSpeed: null,
                    LosRate: null, PkAtFuze: 0.25, WentPitbull: false, MissDistanceAtFuze: 12)),
            new(20, "AIM-9X", 1, Faction.Blue, 50, Faction.Red, ShotOutcome.OutOfEnergy, false, true, null, null,
                new Endgame(MinDistance: 2, TargetPeakG: 1.0, Aspect: null, ClosingSpeed: null,
                    LosRate: null, PkAtFuze: null, WentPitbull: false)),
        };

        var report = EndgameReport.From(shots);
        var weapon = report.Weapons.Single(w => w.Weapon == "AIM-9X");

        Assert.Equal(1, weapon.PkFailures);
        Assert.Equal(1, weapon.Expired);
        Assert.Equal(12.0, weapon.MedianMissAtFuze!.Value, 9);
        Assert.Equal(2.0, weapon.MedianClosestApproach!.Value, 9);
    }

    [Fact]
    public void An_Aggregate_With_No_Missile_Shots_Says_So()
    {
        // The WWII leg is guns only: there is no endgame model to report, and the honest
        // output is the explanatory line - not a table of zeros.
        var report = EndgameReport.From([]);
        Assert.Equal(0, report.TotalShots);
        var lines = EndgameReport.Render(report);
        Assert.Single(lines);
        Assert.Contains("no guided-missile shots", lines[0]);
    }

    private static BattleSimulation Run(CanonicalEngagement engagement, int seed, int ticks)
    {
        var sim = engagement.CreateScenario(Roster, Catalog, seed).Build();
        for (var i = 0; i < ticks && !sim.BattleOver; i++)
            sim.Tick(Tick);
        return sim;
    }
}

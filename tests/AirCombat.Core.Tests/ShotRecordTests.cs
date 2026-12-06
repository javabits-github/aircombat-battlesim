using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Validation;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.5(b): the shot records and the engagement outcome. Pins the recording contract
/// (every weapon resolution ends in exactly one <see cref="Shot"/> record, with a valid
/// shape) and the outcome contract (the tallies account for every aircraft; kills agree
/// with the independent event stream; the records are a pure function of the battle).
/// The no-perturbation half of the diagnostic contract (the records never touch the RNG)
/// is pinned by the Slow golden-fingerprint canary and the 100-seed d2 canary.
/// </summary>
public class ShotRecordTests
{
    private const double Tick = 0.1;

    private static readonly IReadOnlyDictionary<string, AircraftModel> Roster =
        AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

    private static readonly Weapons.MissileCatalog Catalog = TestData.MissileCatalog();

    // --- the recording contract -------------------------------------------

    [Fact]
    public void Every_Missile_Resolution_Is_Recorded_With_A_Valid_Shape()
    {
        // The full cap: the sides converge on the center from opposite corners (~280 km
        // apart at 300 m/s each), so BVR missiles first resolve only after ~400 s — a
        // shorter window sees no shots at all.
        var sim = Run(CanonicalEngagements.F16vMig29, seed: 11, ticks: CanonicalEngagements.F16vMig29.MaxTicks);

        Assert.NotEmpty(sim.ShotRecords);
        foreach (var s in sim.ShotRecords)
        {
            Assert.False(string.IsNullOrEmpty(s.WeaponName));
            Assert.True(s.Time >= 0 && s.Time <= sim.Time + 1e-9, $"shot at {s.Time} outside the battle");
            if (s.TargetId is { } id)
            {
                var t = (IEntity?)sim.GetAircraft(id) ?? (IEntity?)sim.GetGroundUnit(id);
                if (t is not null)
                    Assert.Equal(t.Faction, s.TargetFaction); // the record agrees with the target
                else
                    Assert.Null(s.TargetFaction); // a stale id reports no faction
            }
            else
            {
                Assert.Null(s.TargetFaction);
            }
        }
    }

    [Fact]
    public void Kill_Records_Match_The_Kill_Events()
    {
        // Two independent sources of the same truth: the shot records (unit b) and the
        // event stream (display-only). A kill is exactly a kill shot.
        var sim = Run(CanonicalEngagements.F16vMig29, seed: 11, ticks: CanonicalEngagements.F16vMig29.MaxTicks);

        var killShots = sim.ShotRecords.Count(s => s.Outcome == ShotOutcome.Kill);
        var killEvents = sim.Events.Count(e => e.Type == SimEventType.Kill);
        Assert.Equal(killEvents, killShots);
    }

    [Fact]
    public void Gun_Shots_Are_Recorded_With_Their_Outcomes()
    {
        // WWII: guns only. Bullet hits raise no events (a silent ApplyDamage), so the
        // shot records are the *only* observation of gun Pk — the reason unit (b) exists.
        var sim = Run(CanonicalEngagements.SpitfirevBf109, seed: 5, ticks: 2000);

        var guns = sim.ShotRecords.Where(s => s.WeaponName == "gun").ToList();
        Assert.NotEmpty(guns);
        Assert.All(guns, s => Assert.False(s.Decoyed)); // countermeasures do not affect guns
        // A hit / kill is a round that closed to within the 20 m swept gate.
        Assert.All(
            guns.Where(s => s.Outcome is ShotOutcome.Hit or ShotOutcome.Kill),
            s => Assert.True(s.ClosestApproach is { } d && d < 20,
                $"a {s.Outcome} at {s.ClosestApproach} m is outside the 20 m gate"));
    }

    [Fact]
    public void Decoyed_Missiles_Are_Flagged_In_Their_Records()
    {
        // A successful decoy burst raises one event and sets the flag; a seeker that
        // re-acquires clears it, so at most as many records are flagged as events.
        var sim = Run(CanonicalEngagements.F16vMig29, seed: 11, ticks: CanonicalEngagements.F16vMig29.MaxTicks);

        var flagged = sim.ShotRecords.Count(s => s.Decoyed);
        var decoyEvents = sim.Events.Count(e => e.Type == SimEventType.Decoy);
        Assert.True(flagged <= decoyEvents, $"{flagged} flagged records for {decoyEvents} decoy events");
    }

    // --- the outcome contract ----------------------------------------------

    [Fact]
    public void The_Outcome_Accounts_For_Every_Aircraft()
    {
        var sim = Run(CanonicalEngagements.F16vMig29, seed: 23, ticks: CanonicalEngagements.F16vMig29.MaxTicks);
        var o = EngagementOutcome.FromSimulation(CanonicalEngagements.F16vMig29.Name, 23, sim);

        // Every jet ends up exactly one way: killed, crashed, landed, or still flying.
        // (The d2 convention: BlueKills = Red aircraft destroyed *by Blue*, so a faction's
        // own losses are the *other* side's kill tally.)
        Assert.Equal(8, o.RedKills + o.BlueCrashes + o.BlueFlying + o.BlueLanded); // every Blue jet
        Assert.Equal(8, o.BlueKills + o.RedCrashes + o.RedFlying + o.RedLanded);   // every Red jet
        // The kill attribution agrees with the independent event stream.
        Assert.Equal(sim.Events.Count(e => e.Type == SimEventType.Kill), o.TotalKills);
        // The first kill is the earliest kill shot (or there were none).
        var kills = sim.ShotRecords.Where(s => s.Outcome == ShotOutcome.Kill).ToList();
        if (o.TimeToFirstKill is { } t)
            Assert.Equal(kills.Min(s => s.Time), t, 9);
        else
            Assert.DoesNotContain(sim.ShotRecords, s => s.Outcome == ShotOutcome.Kill);
    }

    [Fact]
    public void The_Same_Seed_Gives_The_Same_Shot_Records()
    {
        // The records are a pure function of the battle: same seed ⇒ same records.
        var a = Run(CanonicalEngagements.F16vMig29, seed: 77, ticks: CanonicalEngagements.F16vMig29.MaxTicks);
        var b = Run(CanonicalEngagements.F16vMig29, seed: 77, ticks: CanonicalEngagements.F16vMig29.MaxTicks);

        Assert.Equal(a.ShotRecords.Count, b.ShotRecords.Count);
        for (var i = 0; i < a.ShotRecords.Count; i++)
        {
            var sa = a.ShotRecords[i];
            var sb = b.ShotRecords[i];
            Assert.Equal(sa.WeaponName, sb.WeaponName);
            Assert.Equal(sa.Outcome, sb.Outcome);
            Assert.Equal(sa.LauncherId, sb.LauncherId);
            Assert.Equal(sa.TargetId, sb.TargetId);
            Assert.Equal(sa.Decoyed, sb.Decoyed);
            Assert.Equal(sa.Time, sb.Time, 9);
        }
    }

    [Fact]
    public void The_Kill_Ratio_Follows_The_D2_Convention()
    {
        double Ratio(int blue, int red) => new EngagementOutcome
        {
            Engagement = "test", Seed = 0, Duration = 0, DecisiveEnd = false,
            BlueKills = blue, RedKills = red,
            BlueCrashes = 0, RedCrashes = 0, BlueFlying = 0, RedFlying = 0,
            BlueLanded = 0, RedLanded = 0,
        }.KillRatio;

        Assert.Equal(1.0, Ratio(0, 0)); // nobody killed: parity
        Assert.Equal(double.PositiveInfinity, Ratio(5, 0)); // one-sided: unbounded
        Assert.Equal(11.0 / 3.0, Ratio(11, 3), 9); // the d2 baseline
    }

    private static BattleSimulation Run(CanonicalEngagement engagement, int seed, int ticks)
    {
        var sim = engagement.CreateScenario(Roster, Catalog, seed).Build();
        for (var i = 0; i < ticks && !sim.BattleOver; i++)
            sim.Tick(Tick);
        return sim;
    }
}

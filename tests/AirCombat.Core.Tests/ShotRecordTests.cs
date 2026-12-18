using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Validation;
using AirCombat.Core.Weapons;
using AirCombat.Core.Vectors;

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
        // apart at 300 m/s each), so BVR missiles first resolve only after ~400 s - a
        // shorter window sees no shots at all.
        var sim = Run(CanonicalEngagements.F16vMig29, seed: 11, ticks: CanonicalEngagements.F16vMig29.MaxTicks);

        Assert.NotEmpty(sim.ShotRecords);
        foreach (var s in sim.ShotRecords)
        {
            Assert.False(string.IsNullOrEmpty(s.WeaponName));
            Assert.True(s.Time >= 0 && s.Time <= sim.Time + 1e-9, $"shot at {s.Time} outside the battle");
            // Every missile shot was fired from a launch path, so the record carries the
            // launcher-to-target range at launch; a gun round has no launch range.
            if (s.WeaponName == "gun")
                Assert.Null(s.LaunchRange);
            else
                Assert.NotNull(s.LaunchRange);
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
        // shot records are the *only* observation of gun Pk - the reason unit (b) exists.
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

    [Fact]
    public void Damage_Is_Recorded_For_What_The_Hit_Hurt_And_Nothing_Else()
    {
        // The Damage field's honesty contract: the structural Integrity delta the target
        // actually absorbed, measured at resolution around the lethality call. A damaging
        // outcome (Hit / Kill) carries it in (0, 1] - a wound's 0.5-0.9 integrity, a kill's
        // full remaining integrity (a mission kill destroys through the structural channel
        // too, and records as a Hit carrying the full delta). Everything that damaged
        // nothing - a miss, a flyout failure - and every gun round carries null.
        var sim = Run(CanonicalEngagements.F16vMig29, seed: 11, ticks: CanonicalEngagements.F16vMig29.MaxTicks);

        var damaging = sim.ShotRecords
            .Where(s => s.WeaponName != "gun" && s.Outcome is ShotOutcome.Hit or ShotOutcome.Kill)
            .ToList();
        Assert.NotEmpty(damaging); // the canonical matchup does hurt somebody
        foreach (var s in damaging)
            Assert.InRange(s.Damage ?? double.NaN, 1e-9, 1.0);

        foreach (var s in sim.ShotRecords)
        {
            if (s.WeaponName == "gun")
                Assert.Null(s.Damage); // guns keep their own damage model; the field stays null
            else if (s.Outcome is not (ShotOutcome.Hit or ShotOutcome.Kill))
                Assert.Null(s.Damage); // a miss / flyout failure damaged nothing
        }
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
        // The records are a pure function of the battle: same seed => same records.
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

    [Fact]
    public void TargetLost_Counts_Overkill_Shots_By_Launch_Designation()
    {
        // C5: the dead-weapon guard's exemption evidence, at the source. A shot counts as
        // TargetLost when (1) it no longer pursues its *launch* designation (an ARM
        // re-selected away or went dark when the designated emitter died) and (2) a
        // different shot destroyed that designation at or before its own resolution. A
        // shot still locked on its launch target never counts - a non-ARM missile (the
        // mutated-R-27 case) cannot diverge from its designation, so a genuinely dead
        // weapon stays detectable. A same-weapon sibling counts as evidence (salvo
        // overkill is overkill), and a kill at the very tick of resolution counts (the
        // boundary is inclusive). The battle is built but never ticked - the records are
        // synthetic (ids 50/77 name no entity; the kill tallies ignore them).
        var sim = CanonicalEngagements.F16vMig29.CreateScenario(Roster, Catalog, 1005).Build();

        // The designated battery (id 50) dies to the C's salvo at t=100; the E's
        // follow-ons re-select a surviving emitter (77), go dark, or stay locked on 50.
        sim.ShotRecords.Add(new Shot(100, "AGM-88C", 1, Faction.Blue, 50, Faction.Red, ShotOutcome.Kill, false, false, 2, 50));
        sim.ShotRecords.Add(new Shot(120, "AGM-88E", 2, Faction.Blue, 77, Faction.Red, ShotOutcome.Expired, false, false, 40_000, 50));
        sim.ShotRecords.Add(new Shot(130, "AGM-88E", 2, Faction.Blue, 50, Faction.Red, ShotOutcome.Expired, false, false, 30_000, 50));
        sim.ShotRecords.Add(new Shot(140, "AGM-88E", 2, Faction.Blue, null, null, ShotOutcome.Expired, false, false, null, 50));
        sim.ShotRecords.Add(new Shot(150, "AGM-88C", 1, Faction.Blue, 77, Faction.Red, ShotOutcome.Expired, false, false, 50_000, 50));
        sim.ShotRecords.Add(new Shot(100, "AGM-88E", 2, Faction.Blue, 77, Faction.Red, ShotOutcome.Expired, false, false, 45_000, 50));

        var o = EngagementOutcome.FromSimulation("F16vMig29", 1005, sim);

        // E: 4 shots - re-selected (120), dark (140), and same-tick-as-the-kill (100) are
        // overkill; the one still locked on 50 (130) is not.
        var e = o.Weapons["AGM-88E"];
        Assert.Equal(4, e.Shots);
        Assert.Equal(3, e.TargetLost);

        // C: the killing shot (100) is damaging; the later sibling (150) lost its
        // designation to a same-weapon sibling kill - evidence is "a different shot",
        // not "a different weapon".
        var c = o.Weapons["AGM-88C"];
        Assert.Equal(2, c.Shots);
        Assert.Equal(1, c.Kills);
        Assert.Equal(1, c.DamagingHits);
        Assert.Equal(1, c.TargetLost);
    }

    // --- the gate/flyout agreement flag (T4.1c) -----------------------------------

    [Fact]
    public void Gate_Launched_Missile_Shots_Are_Flagged_And_Gun_Rounds_Are_Not()
    {
        var sim = Run(CanonicalEngagements.F16vMig29, seed: 11, ticks: CanonicalEngagements.F16vMig29.MaxTicks);

        var missiles = sim.ShotRecords.Where(s => s.WeaponName != "gun").ToList();
        var guns = sim.ShotRecords.Where(s => s.WeaponName == "gun").ToList();
        Assert.NotEmpty(missiles);
        // A normal battle has no canary / SAM / ARM shots: every missile was launched
        // through the no-escape gate, so every missile record carries the flag.
        Assert.All(missiles, s => Assert.True(s.GatePredictedHit,
            $"{s.WeaponName} at {s.Time:0}s was not gate-launched"));
        Assert.All(guns, s => Assert.False(s.GatePredictedHit)); // guns are the fallback: no gate

        // The outcome's per-weapon tallies agree with the records.
        var o = EngagementOutcome.FromSimulation(CanonicalEngagements.F16vMig29.Name, 11, sim);
        foreach (var (name, w) in o.Weapons)
        {
            if (name == "gun")
            {
                Assert.Equal(0, w.GatePredicted);
                continue;
            }
            Assert.Equal(w.Shots, w.GatePredicted); // every missile shot was gate-launched
            Assert.InRange(w.GateReached, 0, w.GatePredicted);
            Assert.Equal(w.GatePredicted - w.GateReached, w.GateExpiredShort);
        }
    }

    [Fact]
    public void Force_Launched_Shots_Are_Not_Gate_Predicted()
    {
        // The canary path (LaunchMissile, no gate) must not count as a gate prediction:
        // the same tail-chase geometry as the must-hit canary, force-launched. The
        // launcher carries an empty loadout (its pilot cannot fire), so the force-launched
        // shot is the only one it makes; the target keeps its weapons but, in tail-chase
        // aspect, cannot fire back - the battle cannot end before the shot resolves.
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();
        var f16 = roster["F-16 Fighting Falcon"];
        var mig = roster["MiG-29 Fulcrum"];
        var type = catalog.Find("AIM-9X") ?? throw new InvalidOperationException("AIM-9X not in the catalog");

        var scenario = new Scenario
        {
            Name = "gate-flag-canary",
            Era = Era.Modern,
            Weather = Weather.Clear(),
            Seed = 1004,
            Squadrons = new List<SquadronSpec>
            {
                new()
                {
                    Name = "Blue", Faction = Faction.Blue, Model = f16,
                    Start = new Vec3(200_000, 190_000, 6_000),
                    Order = new SquadronOrder { Kind = OrderKind.Engage,
                        Point = new Vec3(200_000, 290_000, 6_000) },
                    Skill = 0.55, Count = 1,
                    Loadout = new Loadout(0, 0, 0),
                },
                new()
                {
                    Name = "Red", Faction = Faction.Red, Model = mig,
                    Start = new Vec3(200_000, 194_000, 6_000),
                    Order = new SquadronOrder { Kind = OrderKind.Engage,
                        Point = new Vec3(200_000, 294_000, 6_000) },
                    Skill = 0.55, Count = 1,
                },
            },
        }.WithMissileCatalog(catalog);

        var sim = scenario.Build();
        var blue = sim.Aircraft.Single(a => a.Faction == Faction.Blue);
        var red = sim.Aircraft.Single(a => a.Faction == Faction.Red);
        Assert.True(sim.Weapons.LaunchMissile(blue, red, type));

        // The PN-guided fly-out is gentler than the old lead-point steer: the missile
        // chases the crossing target at high energy for ~110 s before it runs dry, so the
        // window is longer than the 60 s the old (energy-bleeding) steer needed.
        for (var i = 0; i < 1300 && !sim.BattleOver; i++)
            sim.Tick(Tick);

        var shot = sim.ShotRecords.Single(s => s.LauncherId == blue.Id && s.WeaponName == type.Name);
        Assert.False(shot.GatePredictedHit,
            "a force-launched (no-gate) shot must not count as a gate prediction");
    }

    private static BattleSimulation Run(CanonicalEngagement engagement, int seed, int ticks)
    {
        var sim = engagement.CreateScenario(Roster, Catalog, seed).Build();
        for (var i = 0; i < ticks && !sim.BattleOver; i++)
            sim.Tick(Tick);
        return sim;
    }
}

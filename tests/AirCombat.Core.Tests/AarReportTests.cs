using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Validation;
using AirCombat.Core.Vectors;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for K4 - the after-action report. The AAR is a pure observer over the battle's
/// diagnostic records (<see cref="BattleSimulation.ShotRecords"/>,
/// <see cref="BattleSimulation.Events"/>): the stats layer reuses the validation
/// harness's own measurement (<see cref="EngagementOutcome.FromSimulation"/> - kills /
/// crashes / landed, per-weapon Pk, gate agreement, the exchange ratio), and the
/// player-facing layer resolves the kill timeline's participants to names and snapshots
/// the event stream. These tests pin the contract on synthesized fixtures (a kill shot +
/// one tick - the end-to-end result) and on the measurement's tallies, and the purity
/// (no mutation, no RNG draw, point-in-time snapshot).
/// </summary>
public class AarReportTests
{
    // --- The end-to-end fixture: a synthesized kill, one tick, the full report ---------

    [Fact]
    public void The_Report_Carries_The_Result_The_Kill_Timeline_And_The_Tally()
    {
        var sim = NewSim();
        var blue = NewAircraft(sim, Faction.Blue, new Vec3(1_000, 1_000, 8_000));
        var red = NewAircraft(sim, Faction.Red, new Vec3(2_000, 2_000, 8_000));
        sim.Aircraft.Add(blue);
        sim.Aircraft.Add(red);

        // A synthesized kill: Blue's AIM-120D destroys Red at t = 5.0 s - through the
        // no-escape gate (GatePredictedHit), so the gate/flyout agreement is exercised too.
        sim.ShotRecords.Add(new Shot(
            Time: 5.0, WeaponName: "AIM-120D",
            LauncherId: blue.Id, LauncherFaction: Faction.Blue,
            TargetId: red.Id, TargetFaction: Faction.Red,
            Outcome: ShotOutcome.Kill, Decoyed: false, GatePredictedHit: true,
            ClosestApproach: 2.0));
        FlightModel.Destroy(red, "test");
        sim.RaiseEvent(SimEventType.Radio, "Bandit, six o'clock!");

        // One tick: the battle-end check sees Red wiped (no jets flying) and labels the
        // end by the kill convention - Blue wins.
        sim.Tick(0.1);
        Assert.True(sim.BattleOver);

        var aar = AarReport.Of(sim, "Fixture");

        // The headline.
        Assert.Equal("Fixture", aar.Label);
        Assert.Equal(1234, aar.Seed); // NewSim's seed, read off the sim
        Assert.Equal(0.1, aar.Duration, 6);
        Assert.True(aar.BattleOver);
        Assert.Equal("Blue wins", aar.Result);

        // The kill timeline - participants resolved to names (the fixture callsigns are
        // the faction names).
        var kill = Assert.Single(aar.Kills);
        Assert.Equal(5.0, kill.Time, 6);
        Assert.Equal("AIM-120D", kill.Weapon);
        Assert.Equal(blue.Id, kill.LauncherId);
        Assert.Equal("Blue", kill.Launcher);
        Assert.Equal(Faction.Blue, kill.LauncherFaction);
        Assert.Equal(red.Id, kill.TargetId);
        Assert.Equal("Red", kill.Target);
        Assert.Equal(Faction.Red, kill.TargetFaction);
        Assert.False(kill.Decoyed);

        // The tally - the validation harness's measurement, reused (the d2 convention:
        // BlueKills = Red aircraft destroyed by Blue).
        Assert.Equal(1, aar.Outcome.BlueKills);
        Assert.Equal(0, aar.Outcome.RedKills);
        Assert.Equal(double.PositiveInfinity, aar.Outcome.KillRatio);
        Assert.Equal(5.0, aar.Outcome.TimeToFirstKill!.Value, 6);
        var weapon = aar.Outcome.Weapons["AIM-120D"];
        Assert.Equal(1, weapon.Shots);
        Assert.Equal(1, weapon.Kills);
        Assert.Equal(1, weapon.DamagingHits);
        Assert.Equal(1, weapon.GatePredicted);
        Assert.Equal(1, weapon.GateReached); // a kill reached the gate
        Assert.Equal(1.0, weapon.Pk, 6);

        // The event stream - a point-in-time snapshot: the radio call raised before the
        // tick and the battle-over wipeout the tick raised.
        Assert.Equal(sim.Events.Count, aar.Events.Count);
        Assert.Contains(aar.Events, e => e.Type == SimEventType.Radio && e.Message == "Bandit, six o'clock!");
        Assert.Contains(aar.Events, e => e.Type == SimEventType.Wipeout);
        Assert.Single(aar.EventsOf(SimEventType.Radio));
        Assert.Equal(aar.EventsOf(SimEventType.Radio), aar.RadioCalls);
    }

    [Fact]
    public void The_Report_Is_A_Pure_Observer()
    {
        var sim = NewSim();
        var blue = NewAircraft(sim, Faction.Blue, new Vec3(1_000, 1_000, 8_000));
        sim.Aircraft.Add(blue);
        sim.RaiseEvent(SimEventType.Info, "battle start");

        // The state before: fingerprint (the battle's shape + durable outcome) and the
        // record counts - none of it may move when the report is built.
        var before = BattleFingerprint.Of(sim);
        var shotsBefore = sim.ShotRecords.Count;
        var eventsBefore = sim.Events.Count;

        var aar = AarReport.Of(sim);
        Assert.Equal(shotsBefore, sim.ShotRecords.Count);
        Assert.Equal(eventsBefore, sim.Events.Count);
        Assert.Equal(before, BattleFingerprint.Of(sim)); // the battle did not move

        // The snapshot is point-in-time: events appended after the build do not leak in.
        sim.RaiseEvent(SimEventType.Info, "after the report");
        Assert.Equal(eventsBefore, aar.Events.Count);
        Assert.Equal(eventsBefore + 1, sim.Events.Count);
    }

    // --- The measurement tallies (synthesized shots, no battle) -------------------------

    [Fact]
    public void The_Tally_Splits_Kills_Crashes_And_Landed_The_Way_The_Harness_Does()
    {
        var sim = NewSim();
        var blue = NewAircraft(sim, Faction.Blue, new Vec3(1_000, 1_000, 8_000));
        var redVictim = NewAircraft(sim, Faction.Red, new Vec3(2_000, 2_000, 8_000));
        var blueCrash = NewAircraft(sim, Faction.Blue, new Vec3(3_000, 3_000, 8_000));
        var redLanded = NewAircraft(sim, Faction.Red, new Vec3(4_000, 4_000, 8_000));
        foreach (var a in new[] { blue, redVictim, blueCrash, redLanded })
            sim.Aircraft.Add(a);

        // One kill (Blue's missile on Red), one damaging hit that wounds and survives
        // (Red's gun on Blue - a hit, not a kill), and one fuze miss. The crash is a dead
        // jet no kill shot names; the landed jet is alive and landed (safe, not a loss).
        sim.ShotRecords.Add(new Shot(5.0, "AIM-120D", blue.Id, Faction.Blue, redVictim.Id, Faction.Red,
            ShotOutcome.Kill, Decoyed: false, GatePredictedHit: false, ClosestApproach: 1.0));
        sim.ShotRecords.Add(new Shot(6.0, "gun", redLanded.Id, Faction.Red, blue.Id, Faction.Blue,
            ShotOutcome.Hit, Decoyed: false, GatePredictedHit: false, ClosestApproach: 0.5));
        sim.ShotRecords.Add(new Shot(7.0, "AIM-120D", blue.Id, Faction.Blue, redVictim.Id, Faction.Red,
            ShotOutcome.Miss, Decoyed: true, GatePredictedHit: false, ClosestApproach: 30.0));
        FlightModel.Destroy(redVictim, "test"); // the kill shot's victim - the entity follows the record
        FlightModel.Destroy(blueCrash, "terrain");
        redLanded.Landed = true;

        var aar = AarReport.Of(sim);

        // The aircraft tallies.
        Assert.Equal(1, aar.Outcome.BlueKills);  // Red victim, by Blue
        Assert.Equal(0, aar.Outcome.RedKills);   // the gun hit wounded, it did not kill
        Assert.Equal(1, aar.Outcome.BlueCrashes); // the dead jet no kill shot names
        Assert.Equal(0, aar.Outcome.RedCrashes);
        Assert.Equal(1, aar.Outcome.RedLanded);   // alive + landed = safe
        Assert.Equal(1, aar.Outcome.BlueFlying);  // blue (the shooter) still flies
        Assert.Equal(0, aar.Outcome.RedFlying);   // the victim is dead, the other is landed
        Assert.Equal(double.PositiveInfinity, aar.Outcome.KillRatio); // BlueKills > 0, RedKills == 0

        // Per-weapon performance.
        var missile = aar.Outcome.Weapons["AIM-120D"];
        Assert.Equal(2, missile.Shots);
        Assert.Equal(1, missile.Kills);
        Assert.Equal(1, missile.DamagingHits); // the kill (a hit wounds too)
        var gun = aar.Outcome.Weapons["gun"];
        Assert.Equal(1, gun.Shots);
        Assert.Equal(0, gun.Kills);
        Assert.Equal(1, gun.DamagingHits);     // the wounding hit - live, not dead

        // The kill timeline: only the kill shot (the hit and the miss are not kills).
        var kill = Assert.Single(aar.Kills);
        Assert.Equal("AIM-120D", kill.Weapon);
        Assert.Equal("Blue", kill.Launcher);
        Assert.Equal("Red", kill.Target);
    }

    [Fact]
    public void A_Kill_Shot_Without_A_Target_Id_Stays_Out_Of_The_Timeline()
    {
        var sim = NewSim();
        var blue = NewAircraft(sim, Faction.Blue, new Vec3(1_000, 1_000, 8_000));
        sim.Aircraft.Add(blue);

        // Defensive: a kill-outcome shot that carries no target id (a data anomaly - the
        // tally skips it) must not put a nameless row in the timeline.
        sim.ShotRecords.Add(new Shot(5.0, "AIM-120D", blue.Id, Faction.Blue,
            TargetId: null, TargetFaction: null, Outcome: ShotOutcome.Kill,
            Decoyed: false, GatePredictedHit: false, ClosestApproach: null));

        var aar = AarReport.Of(sim);
        Assert.Empty(aar.Kills);
    }

    [Fact]
    public void The_Same_Battle_Rebuilds_The_Same_Report()
    {
        // Determinism: the AAR inherits the battle's determinism - the same seed and the
        // same inputs rebuild the same report (the kills, the tally, the stream).
        AarReport Build()
        {
            var sim = NewSim();
            var blue = NewAircraft(sim, Faction.Blue, new Vec3(1_000, 1_000, 8_000));
            var red = NewAircraft(sim, Faction.Red, new Vec3(2_000, 2_000, 8_000));
            sim.Aircraft.Add(blue);
            sim.Aircraft.Add(red);
            sim.ShotRecords.Add(new Shot(5.0, "AIM-120D", blue.Id, Faction.Blue, red.Id, Faction.Red,
                ShotOutcome.Kill, Decoyed: false, GatePredictedHit: true, ClosestApproach: 2.0));
            FlightModel.Destroy(red, "test");
            sim.RaiseEvent(SimEventType.Radio, "Bandit, six o'clock!");
            sim.Tick(0.1);
            return AarReport.Of(sim, "Determinism");
        }

        var a = Build();
        var b = Build();
        Assert.Equal(a.Seed, b.Seed);
        Assert.Equal(a.Duration, b.Duration, 9);
        Assert.Equal(a.Result, b.Result);
        Assert.Equal(a.Kills.Count, b.Kills.Count);
        Assert.Equal(a.Kills, b.Kills); // records compare by value
        Assert.Equal(a.Events.Count, b.Events.Count);
        Assert.Equal(a.Events, b.Events);
        Assert.Equal(a.Outcome.BlueKills, b.Outcome.BlueKills);
        Assert.Equal(a.Outcome.Weapons.Count, b.Outcome.Weapons.Count);
    }

    [Fact]
    public void The_Seed_Is_Battle_Metadata_Read_Off_The_Sim()
    {
        // K4's one sim addition: the seed is stored inert (it seeds the RNG and nothing
        // else reads it) - the report reads it off the sim instead of threading it.
        Assert.Equal(42, new BattleSimulation(42) { Area = BattleArea.ForEra(Era.Modern) }.Seed);
        Assert.Equal(1234, NewSim().Seed);
    }
}